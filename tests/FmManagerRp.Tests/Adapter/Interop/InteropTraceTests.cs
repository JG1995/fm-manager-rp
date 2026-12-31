using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FmManagerRp.Adapter.Interop;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Interop;

public sealed class InteropTraceTests
{
    [Fact]
    public void Describe_PrintsEachKindOfValue()
    {
        var person = FmReference.Create("FM.UI.PersonReference", (FourCharacterCode.Of("110 "), 28), (FourCharacterCode.Of("dref"), 16777221));

        Assert.Equal("null", InteropText.Describe(InteropValue.Null));
        Assert.Equal("\"Ádám\"", InteropText.Describe(InteropValue.FromString("Ádám")));
        Assert.Equal("42", InteropText.Describe(InteropValue.FromInteger(42)));
        Assert.Equal("true", InteropText.Describe(InteropValue.FromBoolean(true)));
        Assert.Equal("FM.UI.PersonReference[110 :28, dref:16777221]", InteropText.Describe(InteropValue.FromReference(person)));
        Assert.Equal("<Date \"1.1.1980\">", InteropText.Describe(new InteropOpaqueValue("Date", "1.1.1980")));
        Assert.Equal(
            "{Goals: 3, Team: null}",
            InteropText.Describe(new InteropRecordValue(new Dictionary<string, InteropValue>
            {
                ["Goals"] = InteropValue.FromInteger(3),
                ["Team"] = InteropValue.Null,
            })));
    }

    [Fact]
    public void Describe_ShowsAListsSizeAndOnlyItsFirstItems()
    {
        var list = new InteropListValue(Enumerable.Range(0, 500).Select(index => InteropValue.FromInteger(index)).ToArray());

        Assert.Equal("list(500)[0, 1, 2, 3, 4, 5, …]", InteropText.Describe(list));
    }

    [Fact]
    public void Describe_ShowsTheSizeFmsListHas_NotOnlyHowManyItemsWereCopied()
    {
        var copied = Enumerable.Range(0, 256).Select(index => InteropValue.FromInteger(index)).ToArray();

        Assert.Equal("list(30000)[0, 1, 2, 3, 4, 5, …]", InteropText.Describe(new InteropListValue(copied, totalCount: 30_000)));
        Assert.Equal(
            "list(9)[0, 1, …]",
            InteropText.Describe(new InteropListValue(copied.Take(2).ToArray(), totalCount: 9)));
        Assert.Equal("list(2)[0, 1]", InteropText.Describe(new InteropListValue(copied.Take(2).ToArray())));
    }

    [Fact]
    public void Describe_ShortensLongText()
    {
        var described = InteropText.Describe(InteropValue.FromString(new string('x', 500)));

        Assert.True(described.Length < 140);
        Assert.EndsWith("…\"", described, StringComparison.Ordinal);
    }

    [Fact]
    public void Describe_NamesAnAnswerThatIsNotAValue()
    {
        Assert.Equal("<Unanswered: FM did not answer the read of 'Name'.>", InteropText.Describe(ChannelAnswer.Unanswered("Name")));
    }

    [Fact]
    public void FileTrace_AppendsTimestampedLines()
    {
        var path = Path.Combine(Path.GetTempPath(), "fmrp-trace-" + Guid.NewGuid().ToString("N") + ".log");
        try
        {
            using (var trace = new FileInteropTrace(path, () => new DateTimeOffset(2026, 12, 31, 9, 8, 7, 6, TimeSpan.Zero)))
            {
                Assert.True(trace.Enabled);
                trace.Write("READ a");
                trace.Write("READ b");
            }

            Assert.Equal(new[] { "09:08:07.006 READ a", "09:08:07.006 READ b" }, File.ReadAllLines(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void FileTrace_ThatCannotOpenItsFile_IsDisabledAndSilent()
    {
        using var trace = new FileInteropTrace(Path.Combine(Path.GetTempPath(), "fmrp\0bad", "trace.log"));

        Assert.False(trace.Enabled);
        trace.Write("dropped");
    }

    [Fact]
    public void TracingInterop_RecordsReadsWritesAndEvents_AndPassesThemThrough()
    {
        var lines = new List<string>();
        var inner = new ScriptedInterop();
        var traced = new TracingGameInterop(inner, new ListTrace(lines));
        var search = FmReference.Create("FM.UI.SearchReference", (FourCharacterCode.Of("110 "), 98));

        traced.Read(new[] { new ChannelRequest(search, "SearchIsFinished") });
        using (var watch = traced.Watch(new[] { new ChannelRequest(search, "Name") }, _ => { }))
        {
            watch.Write(0, InteropValue.FromString("ada"));
            inner.Push(new ChannelUpdate(0, ChannelAnswer.Of(InteropValue.FromString("ada"))));
        }

        traced.SendEvent(7, search);

        Assert.Equal(
            new[]
            {
                "READ FM.UI.SearchReference[110 :98].SearchIsFinished = true",
                "WATCH FM.UI.SearchReference[110 :98].Name",
                "WRITE Name = \"ada\"",
                "VALUE Name = \"ada\"",
                "UNWATCH Name",
                "SEND 7 to FM.UI.SearchReference[110 :98]",
            },
            lines);
        Assert.Equal(new[] { InteropValue.FromString("ada") }, inner.Written);
    }

    private sealed class ListTrace : IInteropTrace
    {
        private readonly List<string> _lines;

        public ListTrace(List<string> lines) => _lines = lines;

        public bool Enabled => true;

        public void Write(string line) => _lines.Add(line);
    }

    private sealed class ScriptedInterop : IGameInterop, IGameWatch
    {
        private Action<ChannelUpdate>? _onUpdate;

        public List<InteropValue> Written { get; } = new();

        public GameRead ReadGame() => GameRead.Failed("no game");

        public IReadOnlyList<ChannelAnswer> Read(IReadOnlyList<ChannelRequest> requests) =>
            requests.Select(_ => ChannelAnswer.Of(InteropValue.FromBoolean(true))).ToArray();

        public IGameWatch Watch(IReadOnlyList<ChannelRequest> requests, Action<ChannelUpdate> onUpdate)
        {
            _onUpdate = onUpdate;
            return this;
        }

        public InteropResult SendEvent(uint eventId, FmReference target) => InteropResult.Ok;

        public void Push(ChannelUpdate update) => _onUpdate!(update);

        public void Write(int index, InteropValue value) => Written.Add(value);

        public void Dispose()
        {
        }
    }
}
