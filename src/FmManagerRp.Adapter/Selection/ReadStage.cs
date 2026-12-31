using System;
using System.Collections.Generic;
using FmManagerRp.Adapter.Interop;

namespace FmManagerRp.Adapter.Selection;

/// <summary>
/// The properties one stage of a live read needs, asked of FM in a single batch. A read waits
/// across game ticks whatever its size, so a stage asks for everything it can name at once and
/// the next stage asks for what the answers named.
/// </summary>
internal sealed class ReadStage
{
    private readonly List<ChannelRequest> _requests = new();
    private readonly Dictionary<(FmReference Target, string Property), int> _positions = new();

    /// <summary>Adds a property to the batch. Asking twice for the same one reads it once.</summary>
    public void Add(FmReference target, string property, bool keepNative = false)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (_positions.TryAdd((target, property), _requests.Count))
        {
            _requests.Add(new ChannelRequest(target, property, keepNative));
        }
    }

    /// <summary>Reads the batch. A stage that asks for nothing does not call FM.</summary>
    public StageAnswers Read(IGameInterop interop)
    {
        ArgumentNullException.ThrowIfNull(interop);
        var answers = _requests.Count == 0 ? Array.Empty<ChannelAnswer>() : interop.Read(_requests);
        return new StageAnswers(_positions, answers);
    }
}

/// <summary>The answers of one stage, by object and property.</summary>
internal sealed class StageAnswers
{
    private readonly IReadOnlyDictionary<(FmReference Target, string Property), int> _positions;
    private readonly IReadOnlyList<ChannelAnswer> _answers;

    public StageAnswers(
        IReadOnlyDictionary<(FmReference Target, string Property), int> positions,
        IReadOnlyList<ChannelAnswer> answers)
    {
        _positions = positions;
        _answers = answers;
    }

    /// <summary>The answer to a property the stage asked for; a failed answer for one it did not.</summary>
    public ChannelAnswer Of(FmReference target, string property) =>
        _positions.TryGetValue((target, property), out var position)
        && position < _answers.Count
        && _answers[position] is { } answer
            ? answer
            : ChannelAnswer.Failed($"'{property}' was not read.");
}
