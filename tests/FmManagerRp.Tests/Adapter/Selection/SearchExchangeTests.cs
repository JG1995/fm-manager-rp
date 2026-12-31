using System;
using System.Linq;
using System.Threading;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

public sealed class SearchExchangeTests
{
    private const string DidNotAnswer =
        "FM's search did not answer. It may not be available at this stage of career creation.";

    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(1);

    private readonly ManualClock _clock = new();

    [Fact]
    public void Poll_BeforeFmSaysAnything_IsNotDone()
    {
        var exchange = NewExchange();
        exchange.Begin();

        Assert.Null(exchange.Poll());
    }

    [Fact]
    public void FinishedAfterTheWrite_IsDoneOnceNothingChangedForTheFinishedQuiet()
    {
        var exchange = NewExchange();
        exchange.Begin();
        exchange.Report(SearchChannel.SearchIsFinished, Value(false));
        exchange.Report(SearchChannel.PersonList, List(1, 2));
        exchange.Report(SearchChannel.SearchIsFinished, Value(true));

        _clock.Advance(SearchExchange.FinishedQuiet - Step);
        Assert.Null(exchange.Poll());

        _clock.Advance(Step);
        var answer = exchange.Poll();

        Assert.NotNull(answer);
        Assert.Null(answer!.Error);
        Assert.Equal(Items(1, 2), answer.Items);
    }

    [Fact]
    public void AnythingFmSends_StartsTheQuietAgain()
    {
        var exchange = NewExchange();
        exchange.Begin();
        exchange.Report(SearchChannel.PersonList, List(1));
        exchange.Report(SearchChannel.SearchIsFinished, Value(true));

        _clock.Advance(SearchExchange.FinishedQuiet - Step);
        exchange.Report(SearchChannel.PersonList, List(1, 2, 3));
        _clock.Advance(SearchExchange.FinishedQuiet - Step);
        Assert.Null(exchange.Poll());

        _clock.Advance(Step);

        Assert.Equal(Items(1, 2, 3), exchange.Poll()!.Items);
    }

    [Fact]
    public void FinishedThatTurnsFalseAgain_IsNotFinished()
    {
        var exchange = NewExchange();
        exchange.Begin();
        exchange.Report(SearchChannel.PersonList, List(1));
        exchange.Report(SearchChannel.SearchIsFinished, Value(true));
        exchange.Report(SearchChannel.SearchIsFinished, Value(false));

        _clock.Advance(SearchExchange.ListQuiet - Step);

        Assert.Null(exchange.Poll());
    }

    [Fact]
    public void ListWithoutTheFlag_IsDoneAfterTheLongerListQuiet()
    {
        // FM may not send the flag again when it did not change.
        var exchange = NewExchange();
        exchange.Begin();
        exchange.Report(SearchChannel.PersonList, List(4));

        _clock.Advance(SearchExchange.ListQuiet - Step);
        Assert.Null(exchange.Poll());

        _clock.Advance(Step);

        Assert.Equal(Items(4), exchange.Poll()!.Items);
    }

    [Fact]
    public void FinishedWithoutANewList_AnswersWithTheListFmLastSent_AfterTheLongerListQuiet()
    {
        // Two texts can find the same people; FM then only reports that it has finished. A list
        // may still follow the flag, so the held one is not taken as quickly as a new one.
        var exchange = NewExchange();
        Complete(exchange, List(7, 8));

        exchange.Begin();
        exchange.Report(SearchChannel.SearchIsFinished, Value(false));
        exchange.Report(SearchChannel.SearchIsFinished, Value(true));
        _clock.Advance(SearchExchange.FinishedQuiet);
        Assert.Null(exchange.Poll());

        _clock.Advance(SearchExchange.ListQuiet - SearchExchange.FinishedQuiet - Step);
        Assert.Null(exchange.Poll());

        _clock.Advance(Step);

        Assert.Equal(Items(7, 8), exchange.Poll()!.Items);
    }

    [Fact]
    public void FinishedAlone_ThenAListShortlyAfter_AnswersWithThatList_NotTheHeldOne()
    {
        var exchange = NewExchange();
        Complete(exchange, List(7, 8));

        exchange.Begin();
        exchange.Report(SearchChannel.SearchIsFinished, Value(true));
        _clock.Advance(TimeSpan.FromMilliseconds(300));
        Assert.Null(exchange.Poll());

        exchange.Report(SearchChannel.PersonList, List(9));
        _clock.Advance(SearchExchange.ListQuiet - Step);
        Assert.Null(exchange.Poll());

        _clock.Advance(Step);

        Assert.Equal(Items(9), exchange.Poll()!.Items);
    }

    [Fact]
    public void FinishedBeforeTheList_DoesNotShortenTheListsQuiet_ButFinishedAfterItDoes()
    {
        var exchange = NewExchange();
        exchange.Begin();
        exchange.Report(SearchChannel.SearchIsFinished, Value(true));
        exchange.Report(SearchChannel.PersonList, List(1));
        _clock.Advance(SearchExchange.FinishedQuiet);
        Assert.Null(exchange.Poll());

        exchange.Report(SearchChannel.SearchIsFinished, Value(true));
        _clock.Advance(SearchExchange.FinishedQuiet);

        Assert.Equal(Items(1), exchange.Poll()!.Items);
    }

    [Fact]
    public void StartedButNeverFinished_WithoutANewList_IsNotAnsweredByTheHeldList()
    {
        var exchange = NewExchange();
        Complete(exchange, List(7, 8));

        exchange.Begin();
        exchange.Report(SearchChannel.SearchIsFinished, Value(false));
        _clock.Advance(SearchExchange.SilencePatience + SearchExchange.ListQuiet);

        Assert.Null(exchange.Poll());

        _clock.Advance(SearchExchange.Longest);

        Assert.Equal("FM's search did not finish.", exchange.Poll()!.Error);
    }

    [Fact]
    public void WhatThePreviousSearchLeft_DoesNotAnswerTheNextOne()
    {
        var exchange = NewExchange();
        Complete(exchange, List(7, 8));

        // The flag is still true and the list is still the old one, but FM has not spoken since the write.
        exchange.Begin();
        _clock.Advance(SearchExchange.ListQuiet);

        Assert.Null(exchange.Poll());
    }

    [Fact]
    public void NewList_ReplacesThePreviousSearchsList()
    {
        var exchange = NewExchange();
        Complete(exchange, List(7, 8));

        exchange.Begin();
        exchange.Report(SearchChannel.SearchIsFinished, Value(false));
        exchange.Report(SearchChannel.PersonList, List(9));
        exchange.Report(SearchChannel.SearchIsFinished, Value(true));
        _clock.Advance(SearchExchange.FinishedQuiet);

        Assert.Equal(Items(9), exchange.Poll()!.Items);
    }

    [Fact]
    public void Silence_AnswersWithTheListFmSentBefore_AfterTheSilencePatience()
    {
        // The same text again changes nothing in FM, so FM may send nothing.
        var exchange = NewExchange();
        Complete(exchange, List(7, 8));

        exchange.Begin();
        _clock.Advance(SearchExchange.SilencePatience - Step);
        Assert.Null(exchange.Poll());

        _clock.Advance(Step);

        Assert.Equal(Items(7, 8), exchange.Poll()!.Items);
    }

    [Fact]
    public void Silence_WhenFmHasNeverAnsweredAWrite_IsAFailure_NotAnEmptyResult()
    {
        var exchange = NewExchange();
        exchange.Begin();

        _clock.Advance(SearchExchange.SilencePatience - Step);
        Assert.Null(exchange.Poll());

        _clock.Advance(Step);
        var answer = exchange.Poll();

        Assert.Equal(DidNotAnswer, answer!.Error);
        Assert.Null(answer.Items);
        Assert.False(answer.ChannelFailed);
    }

    [Fact]
    public void Silence_AfterFmAnsweredOnlyTheOpening_IsAFailure_NotTheListItHeldThen()
    {
        // What FM sends when the channels open is what an earlier search left; it answers no text.
        var exchange = NewExchange();
        exchange.Report(SearchChannel.PersonList, List(7, 8));
        exchange.Report(SearchChannel.SearchIsFinished, Value(true));
        _clock.Advance(SearchExchange.FinishedQuiet);

        exchange.Begin();
        _clock.Advance(SearchExchange.SilencePatience);
        var answer = exchange.Poll();

        Assert.Null(answer!.Items);
        Assert.Equal(DidNotAnswer, answer.Error);
    }

    [Fact]
    public void Silence_AfterFmAnsweredAnEarlierWriteWithFinishedOnly_LetsTheHeldListStand()
    {
        var exchange = NewExchange();
        exchange.Report(SearchChannel.PersonList, List(7, 8));
        exchange.Begin();
        exchange.Report(SearchChannel.SearchIsFinished, Value(true));
        _clock.Advance(SearchExchange.ListQuiet);
        Assert.Equal(Items(7, 8), exchange.Poll()!.Items);

        exchange.Begin();
        _clock.Advance(SearchExchange.SilencePatience);

        Assert.Equal(Items(7, 8), exchange.Poll()!.Items);
    }

    [Fact]
    public void StartOver_WaitsForFmToSettleAgain_AsAfterOpeningTheChannels()
    {
        var exchange = NewExchange();
        Complete(exchange, List(7, 8));
        Assert.True(exchange.HasSettledAfterOpening());

        // FM's search was reset: what it says to that must be over before the next text is written.
        exchange.StartOver();
        Assert.False(exchange.HasSettledAfterOpening());
        _clock.Advance(SearchExchange.OpeningPatience - Step);
        Assert.False(exchange.HasSettledAfterOpening());
        exchange.Report(SearchChannel.PersonList, ChannelAnswer.Null);
        exchange.Report(SearchChannel.SearchIsFinished, Value(true));
        _clock.Advance(SearchExchange.FinishedQuiet - Step);
        Assert.False(exchange.HasSettledAfterOpening());

        _clock.Advance(Step);

        Assert.True(exchange.HasSettledAfterOpening());
    }

    [Fact]
    public void StartOver_WhenFmSaysNothingToIt_HasSettledAfterTheOpeningPatience()
    {
        var exchange = NewExchange();
        Complete(exchange, List(7, 8));
        _clock.Advance(TimeSpan.FromMinutes(1));

        exchange.StartOver();
        _clock.Advance(SearchExchange.OpeningPatience - Step);
        Assert.False(exchange.HasSettledAfterOpening());

        _clock.Advance(Step);

        Assert.True(exchange.HasSettledAfterOpening());
    }

    [Fact]
    public void Silence_AfterStartingOver_IsAFailureAgain_NotTheListFmHeldForTheReset()
    {
        // FM answered an earlier text, then its search was reset and it sent its emptied list.
        // That list answers no text: a write FM then stays silent on has failed.
        var exchange = NewExchange();
        Complete(exchange, List(7, 8));
        exchange.StartOver();
        exchange.Report(SearchChannel.PersonList, ChannelAnswer.Null);
        exchange.Report(SearchChannel.SearchIsFinished, Value(true));
        _clock.Advance(SearchExchange.FinishedQuiet);

        exchange.Begin();
        _clock.Advance(SearchExchange.SilencePatience);
        var answer = exchange.Poll();

        Assert.Null(answer!.Items);
        Assert.Equal(DidNotAnswer, answer.Error);
    }

    [Fact]
    public void SearchThatNeverGoesQuiet_FailsAtTheCap()
    {
        var exchange = NewExchange();
        exchange.Begin();

        var elapsed = TimeSpan.Zero;
        var pace = TimeSpan.FromMilliseconds(100);
        while (elapsed < SearchExchange.Longest - pace)
        {
            exchange.Report(SearchChannel.PersonList, List(1));
            _clock.Advance(pace);
            elapsed += pace;
            Assert.Null(exchange.Poll());
        }

        exchange.Report(SearchChannel.PersonList, List(1));
        _clock.Advance(pace);

        Assert.Equal("FM's search did not finish.", exchange.Poll()!.Error);
    }

    [Fact]
    public void FlagWithoutAnyList_IsNotAnAnswer()
    {
        // Unknown is not empty: a list FM never sent cannot be shown as "no results".
        var exchange = NewExchange();
        exchange.Begin();
        exchange.Report(SearchChannel.SearchIsFinished, Value(true));

        _clock.Advance(SearchExchange.SilencePatience);

        Assert.Null(exchange.Poll());
    }

    [Fact]
    public void NameEcho_IsNeitherAnAnswerNorActivity()
    {
        var exchange = NewExchange();
        Complete(exchange, List(7));

        exchange.Begin();
        exchange.Report(SearchChannel.Name, ChannelAnswer.Of(InteropValue.FromString("ada")));
        _clock.Advance(SearchExchange.SilencePatience);

        Assert.Equal(Items(7), exchange.Poll()!.Items);
    }

    [Fact]
    public void NullList_IsAnEmptyResult()
    {
        var exchange = NewExchange();
        exchange.Begin();
        exchange.Report(SearchChannel.PersonList, ChannelAnswer.Null);
        exchange.Report(SearchChannel.SearchIsFinished, Value(true));
        _clock.Advance(SearchExchange.FinishedQuiet);

        var answer = exchange.Poll();

        Assert.Null(answer!.Error);
        Assert.Empty(answer.Items!);
    }

    [Fact]
    public void EmptyList_IsAnEmptyResult()
    {
        var exchange = NewExchange();
        exchange.Begin();
        exchange.Report(SearchChannel.PersonList, List());
        _clock.Advance(SearchExchange.ListQuiet);

        Assert.Empty(exchange.Poll()!.Items!);
    }

    [Fact]
    public void InvalidList_IsAFailure_NotAnEmptyResult()
    {
        var exchange = NewExchange();
        exchange.Begin();
        exchange.Report(SearchChannel.PersonList, ChannelAnswer.Of(new InteropInvalidValue("FM's value could not be read: boom")));
        exchange.Report(SearchChannel.SearchIsFinished, Value(true));
        _clock.Advance(SearchExchange.FinishedQuiet);

        var answer = exchange.Poll();

        Assert.Null(answer!.Items);
        Assert.Equal("FM's people list could not be read: FM's value could not be read: boom", answer.Error);
        Assert.False(answer.ChannelFailed);
    }

    [Fact]
    public void ListOfWhichOnlyTheFirstItemsWereCopied_IsAnAnswer_ThatSaysHowManyFmFound()
    {
        // A two-letter text can match tens of thousands of people; only a page of them is used.
        var exchange = NewExchange();
        exchange.Begin();
        exchange.Report(SearchChannel.PersonList, ChannelAnswer.Of(new InteropListValue(Items(1, 2, 3), totalCount: 30_000)));
        exchange.Report(SearchChannel.SearchIsFinished, Value(true));
        _clock.Advance(SearchExchange.FinishedQuiet);

        var answer = exchange.Poll();

        Assert.Null(answer!.Error);
        Assert.Equal(Items(1, 2, 3), answer.Items);
        Assert.Equal(30_000, answer.TotalCount);
    }

    [Fact]
    public void CompleteList_HasAsManyItemsAsFmFound()
    {
        var exchange = NewExchange();
        exchange.Begin();
        exchange.Report(SearchChannel.PersonList, List(1, 2));
        _clock.Advance(SearchExchange.ListQuiet);

        Assert.Equal(2, exchange.Poll()!.TotalCount);
    }

    [Fact]
    public void ValueThatIsNotAList_IsAFailure()
    {
        var exchange = NewExchange();
        exchange.Begin();
        exchange.Report(SearchChannel.PersonList, ChannelAnswer.Of(InteropValue.FromInteger(3)));
        _clock.Advance(SearchExchange.ListQuiet);

        var answer = exchange.Poll();

        Assert.Null(answer!.Items);
        Assert.Contains("not a list", answer.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void FlagThatIsNoBoolean_DoesNotFinishTheSearch_ButTheListStillDoes()
    {
        var exchange = NewExchange();
        exchange.Begin();
        exchange.Report(SearchChannel.PersonList, List(5));
        exchange.Report(SearchChannel.SearchIsFinished, ChannelAnswer.Null);

        _clock.Advance(SearchExchange.FinishedQuiet);
        Assert.Null(exchange.Poll());

        _clock.Advance(SearchExchange.ListQuiet);

        Assert.Equal(Items(5), exchange.Poll()!.Items);
    }

    [Theory]
    [InlineData((int)SearchChannel.Name)]
    [InlineData((int)SearchChannel.PersonList)]
    [InlineData((int)SearchChannel.SearchIsFinished)]
    public void ChannelThatFails_FailsTheSearchAtOnceWithItsError(int channel)
    {
        var exchange = NewExchange();
        exchange.Begin();
        exchange.Report((SearchChannel)channel, ChannelAnswer.UnknownProperty("PersonList", "FM.UI.SearchReference"));

        var answer = exchange.Poll();

        Assert.Equal("'PersonList' is not a property of FM.UI.SearchReference in this game build.", answer!.Error);
        Assert.True(answer.ChannelFailed);
    }

    [Fact]
    public void ChannelThatFailedBeforeTheWrite_StillFailsTheSearch()
    {
        var exchange = NewExchange();
        exchange.Report(SearchChannel.Name, ChannelAnswer.Failed("FM could not open 'Name': boom"));
        exchange.Begin();
        exchange.Report(SearchChannel.PersonList, List(1));
        exchange.Report(SearchChannel.SearchIsFinished, Value(true));
        _clock.Advance(SearchExchange.FinishedQuiet);

        var answer = exchange.Poll();

        Assert.Equal("FM could not open 'Name': boom", answer!.Error);
        Assert.True(answer.ChannelFailed);
    }

    [Fact]
    public void ReportsFromTheGameThread_RaceThePollingWorker_WithoutLosingTheLastList()
    {
        // The real clock: the game's thread reports while a worker polls.
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var exchange = new SearchExchange(() => stopwatch.Elapsed);
        exchange.Begin();

        var gameThread = new Thread(() =>
        {
            for (var round = 1; round <= 200; round++)
            {
                exchange.Report(SearchChannel.SearchIsFinished, Value(false));
                exchange.Report(SearchChannel.PersonList, List(Enumerable.Range(0, round).ToArray()));
                exchange.Report(SearchChannel.SearchIsFinished, Value(true));
            }
        });
        gameThread.Start();

        SearchAnswer? answer = null;
        var deadline = TimeSpan.FromSeconds(5);
        while (answer is null && stopwatch.Elapsed < deadline)
        {
            answer = exchange.Poll();
            Thread.Yield();
        }

        gameThread.Join();

        // Whatever the worker saw first was a complete list, and the last one wins in the end.
        Assert.NotNull(answer);
        Assert.Null(answer!.Error);
        Thread.Sleep(SearchExchange.FinishedQuiet + TimeSpan.FromMilliseconds(50));
        Assert.Equal(200, exchange.Poll()!.Items!.Count);
    }

    private SearchExchange NewExchange() => new(_clock.Read);

    /// <summary>Runs one search to its end, so the exchange holds what a finished search leaves.</summary>
    private void Complete(SearchExchange exchange, ChannelAnswer list)
    {
        exchange.Begin();
        exchange.Report(SearchChannel.SearchIsFinished, Value(false));
        exchange.Report(SearchChannel.PersonList, list);
        exchange.Report(SearchChannel.SearchIsFinished, Value(true));
        _clock.Advance(SearchExchange.FinishedQuiet);
        Assert.NotNull(exchange.Poll());
    }

    private static ChannelAnswer Value(bool value) => ChannelAnswer.Of(InteropValue.FromBoolean(value));

    private static ChannelAnswer List(params int[] items) => ChannelAnswer.Of(new InteropListValue(Items(items)));

    private static InteropValue[] Items(params int[] items) =>
        items.Select(item => InteropValue.FromInteger(item)).ToArray();
}
