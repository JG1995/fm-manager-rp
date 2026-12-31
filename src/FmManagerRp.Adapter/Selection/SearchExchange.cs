using System;
using System.Collections.Generic;
using FmManagerRp.Adapter.Interop;

namespace FmManagerRp.Adapter.Selection;

/// <summary>The channels a search watches, in the order they are opened.</summary>
internal enum SearchChannel
{
    Name = 0,
    PersonList = 1,
    SearchIsFinished = 2,
}

/// <summary>What FM answered a search with: the rows of its people list, or why there is none.</summary>
/// <param name="Items">The rows that were copied: the first of FM's list, which can be far longer.</param>
/// <param name="ChannelFailed">True when a channel itself failed, so the watch is of no further use.</param>
/// <param name="TotalCount">How many rows FM's list has.</param>
internal sealed record SearchAnswer(IReadOnlyList<InteropValue>? Items, string? Error, bool ChannelFailed, int TotalCount)
{
    public static SearchAnswer Found(IReadOnlyList<InteropValue> items, int totalCount) => new(items, null, false, totalCount);

    public static SearchAnswer Failed(string error, bool channelFailed = false) => new(null, error, channelFailed, 0);
}

/// <summary>
/// Decides when FM has answered a search text. FM answers through two bound properties and says
/// neither "this is for that text" nor "this is the last update", so the exchange counts only what
/// FM sent after the text was written and takes the answer once FM has gone quiet. Silence is an
/// answer only from an FM that has answered before: a search that never answers has failed, and
/// is never shown as a search that found nobody.
/// </summary>
/// <remarks>
/// <see cref="Report"/> is called on the game's main thread, <see cref="Begin"/> and
/// <see cref="Poll"/> on the worker that waits; nothing here blocks or calls FM.
/// </remarks>
internal sealed class SearchExchange
{
    /// <summary>Silence after FM sent a list and then said the search has finished.</summary>
    public static readonly TimeSpan FinishedQuiet = TimeSpan.FromMilliseconds(150);

    /// <summary>
    /// Silence after a new list when FM did not say afterwards that it has finished, or after it
    /// said so without a new list: FM may not repeat a flag that did not change, and a list may
    /// still follow the flag.
    /// </summary>
    public static readonly TimeSpan ListQuiet = TimeSpan.FromMilliseconds(700);

    /// <summary>Silence after the write before FM is taken to have nothing to say to it.</summary>
    public static readonly TimeSpan SilencePatience = TimeSpan.FromMilliseconds(1500);

    /// <summary>How long a search may take at all.</summary>
    public static readonly TimeSpan Longest = TimeSpan.FromSeconds(8);

    /// <summary>How long FM is given to answer the opening of the channels before the first text is written.</summary>
    public static readonly TimeSpan OpeningPatience = TimeSpan.FromMilliseconds(600);

    private readonly Func<TimeSpan> _clock;
    private readonly object _gate = new();
    private TimeSpan _openedAt;
    private InteropValue? _list;
    private string? _channelFailure;
    private TimeSpan _writtenAt;
    private TimeSpan? _changedAt;
    private bool _listSinceWrite;
    private bool _finishedSinceWrite;
    private bool _finishedAfterList;
    private bool _hasAnsweredAWrite;

    public SearchExchange(Func<TimeSpan> clock)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _openedAt = _clock();
    }

    /// <summary>
    /// Starts over as after opening the channels, once FM's search was reset: FM answers the reset
    /// with its emptied list, which <see cref="HasSettledAfterOpening"/> waits out again, and which
    /// answers no text. So an FM that then stays silent on a write has failed to search, whatever
    /// it answered before the reset.
    /// </summary>
    public void StartOver()
    {
        lock (_gate)
        {
            _openedAt = _clock();
            _changedAt = null;
            _hasAnsweredAWrite = false;
        }
    }

    /// <summary>
    /// True once FM has answered the opening of the channels and gone quiet, or has had time to.
    /// FM answers a freshly opened channel with what it still holds from an earlier search; a text
    /// written before that has arrived would take it for its own answer.
    /// </summary>
    public bool HasSettledAfterOpening()
    {
        lock (_gate)
        {
            if (_channelFailure is not null)
            {
                return true;
            }

            var now = _clock();
            return _changedAt is { } changedAt
                ? now - changedAt >= FinishedQuiet
                : now - _openedAt >= OpeningPatience;
        }
    }

    /// <summary>Marks the write of a search text. Only what FM sends from here on answers it.</summary>
    public void Begin()
    {
        lock (_gate)
        {
            _writtenAt = _clock();
            _changedAt = null;
            _listSinceWrite = false;
            _finishedSinceWrite = false;
            _finishedAfterList = false;
        }
    }

    /// <summary>Takes what FM sent on a channel, or the reason the channel failed.</summary>
    public void Report(SearchChannel channel, ChannelAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        lock (_gate)
        {
            if (answer.Status is not (ChannelAnswerStatus.Value or ChannelAnswerStatus.Null))
            {
                _channelFailure ??= answer.Error ?? "FM's search could not be watched.";
                return;
            }

            switch (channel)
            {
                case SearchChannel.PersonList:
                    _list = answer.Value ?? InteropValue.Null;
                    _listSinceWrite = true;
                    _changedAt = _clock();
                    break;
                case SearchChannel.SearchIsFinished:
                    _finishedSinceWrite = answer.Value is InteropBooleanValue { Value: true };
                    _finishedAfterList = _finishedSinceWrite && _listSinceWrite;
                    _changedAt = _clock();
                    break;
                default:
                    // FM echoes the text it was given; that says nothing about the results.
                    break;
            }
        }
    }

    /// <summary>The answer, once FM has given one or the search has failed; null while it is still open.</summary>
    public SearchAnswer? Poll()
    {
        lock (_gate)
        {
            if (_channelFailure is not null)
            {
                return SearchAnswer.Failed(_channelFailure, channelFailed: true);
            }

            var now = _clock();
            if (_changedAt is { } changedAt)
            {
                if (_list is not null && HasAnswered(now - changedAt))
                {
                    _hasAnsweredAWrite = true;
                    return Answer(_list);
                }
            }
            else if (now - _writtenAt >= SilencePatience)
            {
                // FM said nothing to this text. From an FM that answered an earlier one, the text
                // changed nothing and the list it holds stands. From one that never answered, the
                // search is not working, and what it sent when the channels opened answers no text.
                return _hasAnsweredAWrite && _list is not null
                    ? Answer(_list)
                    : SearchAnswer.Failed(
                        "FM's search did not answer. It may not be available at this stage of career creation.");
            }

            return now - _writtenAt >= Longest ? SearchAnswer.Failed("FM's search did not finish.") : null;
        }
    }

    /// <summary>Whether what FM sent since the write is its answer, after <paramref name="quiet"/> of silence.</summary>
    private bool HasAnswered(TimeSpan quiet)
    {
        if (_listSinceWrite)
        {
            // A new list: sooner when FM said afterwards that it has finished.
            return quiet >= (_finishedAfterList ? FinishedQuiet : ListQuiet);
        }

        // Finished without a new list: FM worked and its list did not change.
        return _finishedSinceWrite && quiet >= ListQuiet;
    }

    // A list FM could not hand over is unknown, and unknown is never shown as "nobody found".
    private static SearchAnswer Answer(InteropValue list) =>
        list switch
        {
            InteropNullValue => SearchAnswer.Found(Array.Empty<InteropValue>(), 0),
            InteropListValue found => SearchAnswer.Found(found.Items, found.TotalCount),
            InteropInvalidValue invalid => SearchAnswer.Failed($"FM's people list could not be read: {invalid.Error}"),
            _ => SearchAnswer.Failed("FM's people list is not a list."),
        };
}
