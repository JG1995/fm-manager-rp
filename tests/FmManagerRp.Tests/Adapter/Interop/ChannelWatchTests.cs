using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Interop;

public sealed class ChannelWatchTests
{
    private static readonly FmReference Search = FmReference.Create("FM.UI.SearchReference", (1, 98));

    private readonly FakeChannelGateway _gateway = new();
    private readonly ManualClock _clock = new();
    private readonly List<ChannelUpdate> _updates = new();

    [Fact]
    public void Watch_OpensItsChannelsOnTheTick_AndReportsEveryValueWithItsIndex()
    {
        var reader = NewReader();
        reader.Watch(Requests("Name", "PersonList"), _updates.Add);

        Assert.Empty(_gateway.Opened);
        reader.Tick();
        Assert.Equal(new[] { "Name", "PersonList" }, _gateway.Opened.Select(open => open.Property));

        reader.Deliver(KeyOf("PersonList"), InteropValue.Null);
        reader.Deliver(KeyOf("PersonList"), InteropValue.FromInteger(3));
        reader.Deliver(KeyOf("Name"), InteropValue.FromString("ada"));

        Assert.Equal(
            new[]
            {
                new ChannelUpdate(1, ChannelAnswer.Null),
                new ChannelUpdate(1, ChannelAnswer.Of(InteropValue.FromInteger(3))),
                new ChannelUpdate(0, ChannelAnswer.Of(InteropValue.FromString("ada"))),
            },
            _updates);
    }

    [Fact]
    public void WatchedChannels_StayOpenHoweverLongTheyAreQuiet()
    {
        var reader = NewReader();
        reader.Watch(Requests("PersonList"), _updates.Add);
        reader.Tick();
        reader.Deliver(KeyOf("PersonList"), InteropValue.FromInteger(1));

        _clock.Advance(TimeSpan.FromMinutes(5));
        reader.Tick();

        Assert.Empty(_gateway.Closed);
        Assert.True(reader.Expects(KeyOf("PersonList")));
    }

    [Fact]
    public void Write_BeforeTheChannelIsOpen_IsMadeOnceItIs()
    {
        var reader = NewReader();
        var watch = reader.Watch(Requests("Name"), _updates.Add);

        watch.Write(0, InteropValue.FromString("ada"));
        Assert.Empty(_gateway.Written);

        reader.Tick();

        Assert.Equal(new[] { (KeyOf("Name"), InteropValue.FromString("ada")) }, _gateway.Written);
    }

    [Fact]
    public void Writes_AreMadeInOrder_OnTheTickAfterTheyAreAsked()
    {
        var reader = NewReader();
        var watch = reader.Watch(Requests("Name"), _updates.Add);
        reader.Tick();

        watch.Write(0, InteropValue.FromString("a"));
        watch.Write(0, InteropValue.FromString("ad"));
        Assert.Empty(_gateway.Written);
        reader.Tick();

        Assert.Equal(
            new[] { InteropValue.FromString("a"), InteropValue.FromString("ad") },
            _gateway.Written.Select(written => written.Value));
    }

    [Fact]
    public void WriteTheGameRefuses_IsReportedInOneLine_WithoutTheGamesStackTrace()
    {
        _gateway.WriteFailure = new TargetInvocationException(new InvalidOperationException(
            "The game refused the value.\r\n--- BEGIN IL2CPP STACK TRACE ---\r\n  at FM.GamePlugin.GameInteropSubsystem.SetData"));
        var reader = NewReader();
        var watch = reader.Watch(Requests("Name"), _updates.Add);
        reader.Tick();

        watch.Write(0, InteropValue.FromString("ada"));
        reader.Tick();

        var update = Assert.Single(_updates);
        Assert.Equal(ChannelAnswerStatus.Failed, update.Answer.Status);
        Assert.Equal("FM did not take the value for 'Name': The game refused the value.", update.Answer.Error);
    }

    [Fact]
    public void Close_ReleasesTheChannelsOnTheNextTick_AndLaterValuesAndWritesAreDropped()
    {
        var reader = NewReader();
        var watch = reader.Watch(Requests("Name", "PersonList"), _updates.Add);
        reader.Tick();
        var key = KeyOf("PersonList");

        watch.Close();
        watch.Write(0, InteropValue.FromString("late"));
        reader.Tick();
        reader.Deliver(key, InteropValue.FromInteger(9));

        Assert.Equal(_gateway.Opened.Select(open => open.Key), _gateway.Closed);
        Assert.Empty(_gateway.Written);
        Assert.Empty(_updates);
        Assert.False(reader.Expects(key));
    }

    [Fact]
    public void ChannelThatCannotBeOpened_IsReportedOnce_AndTheOthersKeepWorking()
    {
        _gateway.UnknownProperties.Add("Missing");
        _gateway.FailingProperties.Add("Broken");
        var reader = NewReader();
        reader.Watch(Requests("Missing", "Broken", "Name"), _updates.Add);

        reader.Tick();
        reader.Deliver(KeyOf("Name"), InteropValue.FromString("ada"));

        Assert.Equal(ChannelAnswerStatus.UnknownProperty, _updates.Single(update => update.Index == 0).Answer.Status);
        Assert.Equal(ChannelAnswerStatus.Failed, _updates.Single(update => update.Index == 1).Answer.Status);
        Assert.Equal(ChannelAnswerStatus.Value, _updates.Single(update => update.Index == 2).Answer.Status);
    }

    [Fact]
    public void FailingListener_DoesNotStopTheReader()
    {
        var reader = NewReader();
        reader.Watch(Requests("Name"), _ => throw new InvalidOperationException("listener failed"));
        var read = reader.Begin(new[] { new ChannelRequest(Search, "SearchIsFinished") });
        reader.Tick();

        reader.Deliver(KeyOf("Name"), InteropValue.FromString("ada"));
        reader.Deliver(KeyOf("SearchIsFinished"), InteropValue.FromBoolean(true));
        _clock.Advance(ChannelTiming.Default.Quiet);
        reader.Tick();

        Assert.True(read.IsCompleted);
    }

    [Fact]
    public void Abandon_ClosesWatchedChannels()
    {
        var reader = NewReader();
        reader.Watch(Requests("Name"), _updates.Add);
        reader.Tick();

        reader.Abandon(releaseChannels: true);

        Assert.Equal(_gateway.Opened.Select(open => open.Key), _gateway.Closed);
    }

    [Fact]
    public void Watch_AfterAbandon_OpensNothing_AndReportsNothing()
    {
        var reader = NewReader();
        reader.Abandon(releaseChannels: true);

        var watch = reader.Watch(Requests("Name"), _updates.Add);
        watch.Write(0, InteropValue.FromString("al"));
        reader.Tick();

        // A watch is told what FM sends on the game's thread; nothing is told from the thread that asked.
        Assert.Empty(_gateway.Opened);
        Assert.Empty(_gateway.Written);
        Assert.Empty(_updates);
    }

    private ChannelReader NewReader() => new(_gateway, _clock.Read);

    private ulong KeyOf(string property) => _gateway.Opened.Single(open => open.Property == property).Key;

    private static IReadOnlyList<ChannelRequest> Requests(params string[] properties) =>
        properties.Select(property => new ChannelRequest(Search, property)).ToArray();
}
