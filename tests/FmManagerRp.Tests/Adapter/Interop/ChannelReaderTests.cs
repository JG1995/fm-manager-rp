using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Interop;

public sealed class ChannelReaderTests
{
    private static readonly ChannelTiming Timing = new(
        Quiet: TimeSpan.FromMilliseconds(200),
        NullQuiet: TimeSpan.FromMilliseconds(600),
        Patience: TimeSpan.FromSeconds(2),
        Longest: TimeSpan.FromSeconds(6),
        OpensPerTick: 4);

    private static readonly FmReference Person = FmReference.Create("FM.UI.PersonReference", (1, 28), (2, 77));

    private readonly FakeChannelGateway _gateway = new();
    private readonly ManualClock _clock = new();

    [Fact]
    public void Begin_OpensNothingUntilTheGameTicks()
    {
        var reader = NewReader();

        var read = reader.Begin(Requests("Name", "Surname"));

        Assert.Empty(_gateway.Opened);
        Assert.False(read.IsCompleted);

        reader.Tick();

        Assert.Equal(new[] { "Name", "Surname" }, _gateway.Opened.Select(open => open.Property));
        Assert.Equal(2, _gateway.Opened.Select(open => open.Key).Distinct().Count());
        Assert.All(_gateway.Opened, open => Assert.Equal(Person, open.Target));
    }

    [Fact]
    public void Value_SettlesAfterTheQuietPeriod_AndItsChannelIsClosed()
    {
        var reader = NewReader();
        var read = reader.Begin(Requests("Name"));
        reader.Tick();
        var key = _gateway.Opened.Single().Key;

        reader.Deliver(key, InteropValue.FromString("Ada"));
        _clock.Advance(TimeSpan.FromMilliseconds(199));
        reader.Tick();
        Assert.False(read.IsCompleted);

        _clock.Advance(TimeSpan.FromMilliseconds(1));
        reader.Tick();

        Assert.True(read.IsCompleted);
        var answer = Assert.Single(read.Answers);
        Assert.Equal(ChannelAnswerStatus.Value, answer.Status);
        Assert.Equal(InteropValue.FromString("Ada"), answer.Value);
        Assert.Equal(new[] { key }, _gateway.Closed);
    }

    [Fact]
    public void LaterValue_ReplacesAnEarlierOne_AndRestartsTheQuietPeriod()
    {
        var reader = NewReader();
        var read = reader.Begin(Requests("Name"));
        reader.Tick();
        var key = _gateway.Opened.Single().Key;

        reader.Deliver(key, InteropValue.FromString("first"));
        _clock.Advance(TimeSpan.FromMilliseconds(150));
        reader.Deliver(key, InteropValue.FromString("second"));
        _clock.Advance(TimeSpan.FromMilliseconds(150));
        reader.Tick();
        Assert.False(read.IsCompleted);

        _clock.Advance(TimeSpan.FromMilliseconds(50));
        reader.Tick();

        Assert.Equal(InteropValue.FromString("second"), read.Answers.Single().Value);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Null_NeverOverwritesAValue(bool nullFirst)
    {
        var reader = NewReader();
        var read = reader.Begin(Requests("Name"));
        reader.Tick();
        var key = _gateway.Opened.Single().Key;

        reader.Deliver(key, nullFirst ? InteropValue.Null : InteropValue.FromInteger(7));
        reader.Deliver(key, nullFirst ? InteropValue.FromInteger(7) : InteropValue.Null);
        _clock.Advance(Timing.NullQuiet);
        reader.Tick();

        var answer = read.Answers.Single();
        Assert.Equal(ChannelAnswerStatus.Value, answer.Status);
        Assert.Equal(InteropValue.FromInteger(7), answer.Value);
    }

    [Fact]
    public void NullAlone_WaitsTheLongerNullQuiet_ThenAnswersNull()
    {
        var reader = NewReader();
        var read = reader.Begin(Requests("Club"));
        reader.Tick();
        var key = _gateway.Opened.Single().Key;

        reader.Deliver(key, InteropValue.Null);
        _clock.Advance(Timing.Quiet);
        reader.Tick();
        Assert.False(read.IsCompleted);

        _clock.Advance(Timing.NullQuiet - Timing.Quiet);
        reader.Tick();

        var answer = read.Answers.Single();
        Assert.Equal(ChannelAnswerStatus.Null, answer.Status);
        Assert.Equal(InteropValue.Null, answer.Value);
    }

    [Fact]
    public void UnansweredChannel_GivesUpAfterPatience_AndIsStillClosed()
    {
        var reader = NewReader();
        var read = reader.Begin(Requests("Name"));
        reader.Tick();

        _clock.Advance(Timing.Patience - TimeSpan.FromMilliseconds(1));
        reader.Tick();
        Assert.False(read.IsCompleted);

        _clock.Advance(TimeSpan.FromMilliseconds(1));
        reader.Tick();

        var answer = read.Answers.Single();
        Assert.Equal(ChannelAnswerStatus.Unanswered, answer.Status);
        Assert.Null(answer.Value);
        Assert.Single(_gateway.Closed);
    }

    [Fact]
    public void ChannelThatNeverGoesQuiet_SettlesAtTheCapWithItsLastValue()
    {
        var reader = NewReader();
        var read = reader.Begin(Requests("Name"));
        reader.Tick();
        var key = _gateway.Opened.Single().Key;

        var step = TimeSpan.FromMilliseconds(100);
        for (var elapsed = TimeSpan.Zero; elapsed < Timing.Longest; elapsed += step)
        {
            reader.Deliver(key, InteropValue.FromInteger((long)elapsed.TotalMilliseconds));
            _clock.Advance(step);
            reader.Tick();
        }

        Assert.True(read.IsCompleted);
        Assert.Equal(ChannelAnswerStatus.Value, read.Answers.Single().Status);
    }

    [Fact]
    public void UnknownProperty_IsAnsweredWithoutOpeningAChannel()
    {
        _gateway.UnknownProperties.Add("Missing");
        var reader = NewReader();

        var read = reader.Begin(Requests("Missing"));
        reader.Tick();

        Assert.True(read.IsCompleted);
        Assert.Equal(ChannelAnswerStatus.UnknownProperty, read.Answers.Single().Status);
        Assert.Empty(_gateway.Opened);
    }

    [Fact]
    public void FailedOpen_AnswersFailed_AndTheOtherChannelsStillRead()
    {
        _gateway.FailingProperties.Add("Broken");
        var reader = NewReader();
        var read = reader.Begin(Requests("Broken", "Name"));
        reader.Tick();

        reader.Deliver(_gateway.Opened.Single().Key, InteropValue.FromString("Ada"));
        _clock.Advance(Timing.Quiet);
        reader.Tick();

        Assert.True(read.IsCompleted);
        Assert.Equal(ChannelAnswerStatus.Failed, read.Answers[0].Status);
        Assert.Contains("Broken", read.Answers[0].Error, StringComparison.Ordinal);
        Assert.Equal(ChannelAnswerStatus.Value, read.Answers[1].Status);
    }

    [Fact]
    public void FailedOpen_SaysWhyInOneLine_WithoutTheGamesStackTrace()
    {
        _gateway.FailingProperties.Add("Broken");
        _gateway.OpenFailure = new TargetInvocationException(new InvalidOperationException(
            "The game refused the channel.\n--- BEGIN IL2CPP STACK TRACE ---\n  at FM.GamePlugin.GameInteropSubsystem.OpenChannel"));
        var reader = NewReader();
        var read = reader.Begin(Requests("Broken"));

        reader.Tick();

        Assert.Equal("FM could not open 'Broken': The game refused the channel.", read.Answers[0].Error);
    }

    [Fact]
    public void ResolveThatThrows_FailsThatChannelAtOnce_AndTheChannelsQueuedBehindItStillOpen()
    {
        _gateway.ResolveFailures["Broken"] = new TargetInvocationException(new InvalidOperationException(
            "The reference class could not be built.\n--- BEGIN IL2CPP STACK TRACE ---\n  at FM.UI.PersonReference.GetProperties"));
        var reader = NewReader();
        var broken = reader.Begin(Requests("Broken"));
        var behind = reader.Begin(Requests("Name"));

        reader.Tick();

        Assert.True(broken.IsCompleted);
        Assert.Equal(ChannelAnswerStatus.Failed, broken.Answers[0].Status);
        Assert.Equal("FM could not resolve 'Broken': The reference class could not be built.", broken.Answers[0].Error);
        Assert.Equal(new[] { "Name" }, _gateway.Opened.Select(open => open.Property));

        reader.Deliver(_gateway.Opened.Single().Key, InteropValue.FromString("Ada"));
        _clock.Advance(Timing.Quiet);
        reader.Tick();

        Assert.True(behind.IsCompleted);
        Assert.Equal(ChannelAnswerStatus.Value, behind.Answers[0].Status);
    }

    [Fact]
    public void ResolveThatThrows_InTheMiddleOfABatch_LeavesTheRestOfTheBatchToBeRead()
    {
        _gateway.ResolveFailures["Broken"] = new InvalidOperationException("The reference class could not be built.");
        var reader = NewReader();
        var read = reader.Begin(Requests("Name", "Broken", "Surname"));

        reader.Tick();
        foreach (var open in _gateway.Opened)
        {
            reader.Deliver(open.Key, InteropValue.FromString(open.Property));
        }

        _clock.Advance(Timing.Quiet);
        reader.Tick();

        Assert.True(read.IsCompleted);
        Assert.Equal(
            new[] { ChannelAnswerStatus.Value, ChannelAnswerStatus.Failed, ChannelAnswerStatus.Value },
            read.Answers.Select(answer => answer.Status));
    }

    [Fact]
    public void Opens_AreRationedPerTick_InRequestOrder()
    {
        var reader = NewReader();
        var names = Enumerable.Range(0, 10).Select(index => "P" + index).ToArray();
        reader.Begin(Requests(names));

        reader.Tick();
        Assert.Equal(names.Take(4), _gateway.Opened.Select(open => open.Property));

        reader.Tick();
        reader.Tick();
        Assert.Equal(names, _gateway.Opened.Select(open => open.Property));
    }

    [Fact]
    public void Answers_KeepRequestOrder_WhateverOrderTheGameAnswersIn()
    {
        var reader = NewReader();
        var read = reader.Begin(Requests("A", "B", "C"));
        reader.Tick();

        foreach (var open in _gateway.Opened.AsEnumerable().Reverse())
        {
            reader.Deliver(open.Key, InteropValue.FromString(open.Property.ToLowerInvariant()));
        }

        _clock.Advance(Timing.Quiet);
        reader.Tick();

        Assert.Equal(
            new InteropValue[] { InteropValue.FromString("a"), InteropValue.FromString("b"), InteropValue.FromString("c") },
            read.Answers.Select(answer => answer.Value));
    }

    [Fact]
    public void Expects_IsTrueOnlyForKeysOfOpenChannels()
    {
        var reader = NewReader();
        reader.Begin(Requests("Name"));
        reader.Tick();
        var key = _gateway.Opened.Single().Key;

        Assert.True(reader.Expects(key));
        Assert.False(reader.Expects(key + 1));

        reader.Deliver(key + 1, InteropValue.FromString("someone else's"));
        reader.Deliver(key, InteropValue.FromString("ours"));
        _clock.Advance(Timing.Quiet);
        reader.Tick();

        Assert.False(reader.Expects(key));
    }

    [Fact]
    public void Cancel_ClosesOpenChannels_DropsQueuedOnes_AndCompletesAsFailed()
    {
        var reader = NewReader();
        var names = Enumerable.Range(0, 6).Select(index => "P" + index).ToArray();
        var read = reader.Begin(Requests(names));
        reader.Tick();

        read.Cancel();
        reader.Tick();

        Assert.True(read.IsCompleted);
        Assert.All(read.Answers, answer => Assert.Equal(ChannelAnswerStatus.Failed, answer.Status));
        Assert.Equal(4, _gateway.Opened.Count);
        Assert.Equal(_gateway.Opened.Select(open => open.Key), _gateway.Closed);
    }

    [Fact]
    public void Wait_ReturnsOnceTheMainThreadSettlesTheRead()
    {
        var reader = NewReader();
        var read = reader.Begin(Requests("Name"));
        var waited = false;
        var worker = new Thread(() => waited = read.Wait(TimeSpan.FromSeconds(10)));
        worker.Start();

        reader.Tick();
        reader.Deliver(_gateway.Opened.Single().Key, InteropValue.FromString("Ada"));
        _clock.Advance(Timing.Quiet);
        reader.Tick();
        worker.Join();

        Assert.True(waited);
    }

    [Fact]
    public void EmptyRead_CompletesImmediately()
    {
        var read = NewReader().Begin(Array.Empty<ChannelRequest>());

        Assert.True(read.IsCompleted);
        Assert.Empty(read.Answers);
    }

    [Fact]
    public void Abandon_ClosesEveryOpenChannel_AndFailsEveryPendingRead()
    {
        var reader = NewReader();
        var first = reader.Begin(Requests("Name"));
        reader.Tick();
        var second = reader.Begin(Requests("Surname"));

        reader.Abandon(releaseChannels: true);

        Assert.True(first.IsCompleted);
        Assert.True(second.IsCompleted);
        Assert.Equal(ChannelAnswerStatus.Failed, first.Answers.Single().Status);
        Assert.Equal(ChannelAnswerStatus.Failed, second.Answers.Single().Status);
        Assert.Equal(_gateway.Opened.Select(open => open.Key), _gateway.Closed);
    }

    [Fact]
    public void Abandon_AwayFromTheGamesThread_FailsEveryPendingRead_WithoutCallingTheGame()
    {
        var reader = NewReader();
        var first = reader.Begin(Requests("Name"));
        reader.Tick();
        var key = _gateway.Opened.Single().Key;
        var second = reader.Begin(Requests("Surname"));

        reader.Abandon(releaseChannels: false);

        Assert.True(first.IsCompleted);
        Assert.True(second.IsCompleted);
        Assert.Equal(ChannelAnswerStatus.Failed, first.Answers.Single().Status);
        Assert.Equal(ChannelAnswerStatus.Failed, second.Answers.Single().Status);
        Assert.Empty(_gateway.Closed);
        Assert.False(reader.Expects(key));
    }

    [Fact]
    public void Begin_AfterAbandon_IsAnsweredAtOnce_BecauseNoTickWillComeForIt()
    {
        var reader = NewReader();
        reader.Abandon(releaseChannels: true);

        var read = reader.Begin(Requests("Name", "Surname"));

        Assert.True(read.IsCompleted);
        Assert.All(read.Answers, answer => Assert.Equal(ChannelAnswerStatus.Failed, answer.Status));
        Assert.All(
            read.Answers,
            answer => Assert.Equal("The read was abandoned because the plugin is unloading.", answer.Error));
        reader.Tick();
        Assert.Empty(_gateway.Opened);
    }

    [Fact]
    public void CloseFailure_DoesNotStopTheReadFromCompleting()
    {
        _gateway.FailCloses = true;
        var reader = NewReader();
        var read = reader.Begin(Requests("Name"));
        reader.Tick();

        reader.Deliver(_gateway.Opened.Single().Key, InteropValue.FromString("Ada"));
        _clock.Advance(Timing.Quiet);
        reader.Tick();

        Assert.True(read.IsCompleted);
        Assert.Equal(ChannelAnswerStatus.Value, read.Answers.Single().Status);
    }

    [Fact]
    public void NativeCopy_IsKeptOnlyForRequestsThatAskForIt_AndFollowsTheLastValue()
    {
        var reader = NewReader();
        var read = reader.Begin(new[]
        {
            new ChannelRequest(Person, "DateOfBirth", KeepNative: true),
            new ChannelRequest(Person, "Name"),
        });
        reader.Tick();
        var date = _gateway.Opened[0].Key;
        var name = _gateway.Opened[1].Key;

        Assert.True(reader.Expects(date, out var keepDate));
        Assert.True(reader.Expects(name, out var keepName));
        Assert.True(keepDate);
        Assert.False(keepName);

        var first = new object();
        var last = new object();
        reader.Deliver(date, new InteropOpaqueValue("Date", "1.1.1980"), first);
        reader.Deliver(date, new InteropOpaqueValue("Date", "2.1.1980"), last);
        reader.Deliver(name, InteropValue.FromString("Ada"));
        _clock.Advance(Timing.Quiet);
        reader.Tick();

        Assert.Same(last, read.Answers[0].Native);
        Assert.Null(read.Answers[1].Native);
    }

    private ChannelReader NewReader() => new(_gateway, _clock.Read, Timing);

    private static IReadOnlyList<ChannelRequest> Requests(params string[] properties) =>
        properties.Select(property => new ChannelRequest(Person, property)).ToArray();
}
