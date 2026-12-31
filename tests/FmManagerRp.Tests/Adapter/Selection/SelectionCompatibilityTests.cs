using System;
using System.Collections.Generic;
using System.Linq;
using FmManagerRp.Adapter.Selection;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

public sealed class SelectionCompatibilityTests
{
    private readonly FakeRuntimeProbe _probe = new();

    [Fact]
    public void Check_SupportedBuildWithEveryTypeAndMember_IsSupported()
    {
        var compatibility = new SelectionCompatibility(_probe);

        Assert.Null(compatibility.Check());
        Assert.Equal("27.2.1+2536568", compatibility.GameBuild);
    }

    [Fact]
    public void Check_AsksTheProbeForEveryRequiredTypeAndMember()
    {
        new SelectionCompatibility(_probe).Check();

        Assert.Equal(SelectionContract.RequiredTypes.OrderBy(type => type), _probe.TypesAsked.Distinct().OrderBy(type => type));
        Assert.Equal(
            SelectionContract.RequiredMembers.OrderBy(member => member.ToString()),
            _probe.MembersAsked.Distinct().OrderBy(member => member.ToString()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("27.2.0+2500000")]
    [InlineData("27.2.1+2536569")]
    public void Check_UnknownBuild_FailsClosedAndNamesTheBuild(string? build)
    {
        _probe.Build = build;

        var error = new SelectionCompatibility(_probe).Check();

        Assert.NotNull(error);
        Assert.Contains($"Unsupported game build '{build ?? "<unknown>"}'", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Check_MissingType_FailsClosedAndNamesTheTypeOnce()
    {
        _probe.MissingTypes.Add("FM.UI.SearchResultReference");

        var error = new SelectionCompatibility(_probe).Check();

        Assert.NotNull(error);
        Assert.Contains("'FM.UI.SearchResultReference'", error, StringComparison.Ordinal);

        // The members of a class that is not there are not listed one by one.
        Assert.DoesNotContain("FM.UI.SearchResultReference.RowData", error, StringComparison.Ordinal);
        Assert.DoesNotContain("FM.UI.PersonReference", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Check_MissingMember_FailsClosedAndNamesTheMember()
    {
        _probe.MissingMembers.Add(new RequiredMember("FM.UI.PersonReference", "StaffHistory"));

        var error = new SelectionCompatibility(_probe).Check();

        Assert.NotNull(error);
        Assert.Contains("'FM.UI.PersonReference.StaffHistory'", error, StringComparison.Ordinal);
        Assert.DoesNotContain("CareerStatsPerSeason", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Check_ListsEverythingThatIsWrongInOneMessage()
    {
        _probe.Build = "28.0.0+1";
        _probe.MissingTypes.Add("FM.UI.JobReference");
        _probe.MissingMembers.Add(new RequiredMember("FM.UI.GameReference", "Search"));

        var error = new SelectionCompatibility(_probe).Check();

        Assert.NotNull(error);
        Assert.Contains("28.0.0+1", error, StringComparison.Ordinal);
        Assert.Contains("'FM.UI.JobReference'", error, StringComparison.Ordinal);
        Assert.Contains("'FM.UI.GameReference.Search'", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Check_AfterAnEarlierFailure_SucceedsOnceTheGameHasLoadedItsTypes()
    {
        // BepInEx can load the plugin before FM's interop assemblies answer.
        _probe.Build = null;
        _probe.MissingTypes.UnionWith(SelectionContract.RequiredTypes);
        var compatibility = new SelectionCompatibility(_probe);
        Assert.NotNull(compatibility.Check());

        _probe.Build = SelectionContract.SupportedGameBuild;
        _probe.MissingTypes.Clear();

        Assert.Null(compatibility.Check());
    }

    [Fact]
    public void Check_SupportedResult_IsCachedAndTheProbeIsNotAskedAgain()
    {
        var compatibility = new SelectionCompatibility(_probe);
        Assert.Null(compatibility.Check());
        var asked = _probe.Calls;

        _probe.Build = "another build";
        _probe.MissingTypes.Add("FM.UI.PersonReference");

        Assert.Null(compatibility.Check());
        Assert.Equal(asked, _probe.Calls);
    }

    [Fact]
    public void Check_UnsupportedResult_IsProbedAgainEveryTime()
    {
        _probe.Build = "another build";
        var compatibility = new SelectionCompatibility(_probe);

        Assert.NotNull(compatibility.Check());
        var asked = _probe.Calls;
        Assert.NotNull(compatibility.Check());

        Assert.True(_probe.Calls > asked);
    }

    private sealed class FakeRuntimeProbe : ISelectionRuntimeProbe
    {
        public string? Build { get; set; } = SelectionContract.SupportedGameBuild;

        public HashSet<string> MissingTypes { get; } = new(StringComparer.Ordinal);

        public HashSet<RequiredMember> MissingMembers { get; } = new();

        public List<string> TypesAsked { get; } = new();

        public List<RequiredMember> MembersAsked { get; } = new();

        public int Calls { get; private set; }

        public string? GameBuild()
        {
            Calls++;
            return Build;
        }

        public bool HasType(string typeName)
        {
            Calls++;
            TypesAsked.Add(typeName);
            return !MissingTypes.Contains(typeName);
        }

        public bool HasMember(string typeName, string member)
        {
            Calls++;
            var asked = new RequiredMember(typeName, member);
            MembersAsked.Add(asked);
            return !MissingTypes.Contains(typeName) && !MissingMembers.Contains(asked);
        }
    }
}
