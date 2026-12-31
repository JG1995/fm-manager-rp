using System;
using System.Linq;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.People;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

public sealed class TraceProbingProfilePortTests
{
    private const int Uid = 9001;
    private const int Index = 40;

    private readonly FakeCareer _career = new();
    private readonly PersonDirectory _directory = new();
    private readonly PersonaSourceCache _personaSources = new();

    private FakeGameInterop Interop => _career.Interop;

    [Fact]
    public void ReadPerson_ThatReadAPerson_AsksTheProbesOfThatPerson_InAReadOfTheirOwnAfterwards()
    {
        var person = AddAda();
        _career.Set(person, "Nation", InteropValue.FromReference(_career.Nation(1, "Nigeria")));

        var read = Probing(NewReader()).ReadPerson(Uid, Index);

        Assert.True(read.Succeeded);
        Assert.Equal("Nigeria", read.Value!.Details!.Nationality);

        // The profile, the names it pointed at, and only then the probes.
        Assert.Equal(3, Interop.Reads.Count);
        Assert.DoesNotContain(
            Interop.Reads.Take(2).SelectMany(batch => batch),
            request => SelectionContract.Person.TraceProbes.Contains(request.Property));
        Assert.Equal(SelectionContract.Person.TraceProbes, Interop.Reads[2].Select(request => request.Property));
        Assert.All(Interop.Reads[2], request => Assert.Equal(person, request.Target));
        Assert.All(Interop.Reads[2], request => Assert.False(request.KeepNative));
    }

    [Fact]
    public void ReadPerson_ReturnsTheReadUnchanged()
    {
        var inner = new FakePersonProfilePort();
        inner.Put(TestPeople.Record(Uid, "Ada Okafor", "Okafor", recordHint: Index));
        _directory.Remember(Uid, FakeCareer.PersonAt(Index));
        var expected = inner.ReadPerson(Uid, Index);

        var read = Probing(inner).ReadPerson(Uid, Index);

        Assert.Equal(expected, read);
        Assert.Same(expected.Value, read.Value);
        Assert.Single(Interop.Reads);
    }

    [Fact]
    public void ReadPerson_ThatFailed_AsksNoProbes()
    {
        var inner = new FakePersonProfilePort { ReadFailure = "FM did not answer in time." };
        _directory.Remember(Uid, FakeCareer.PersonAt(Index));

        var read = Probing(inner).ReadPerson(Uid, Index);

        Assert.False(read.Succeeded);
        Assert.Equal("FM did not answer in time.", read.Error);
        Assert.Empty(Interop.Reads);
    }

    [Fact]
    public void ReadPerson_OfSomeoneTheCareerDoesNotHold_AsksNoProbes()
    {
        var inner = new FakePersonProfilePort();
        _directory.Remember(Uid, FakeCareer.PersonAt(Index));

        var read = Probing(inner).ReadPerson(Uid, Index);

        Assert.True(read.Succeeded);
        Assert.Null(read.Value);
        Assert.Empty(Interop.Reads);
    }

    [Fact]
    public void ReadPerson_OfSomeoneTheDirectoryDoesNotRemember_AsksNoProbes()
    {
        // The game was replaced between the read and the probes: there is no reference to ask.
        var inner = new FakePersonProfilePort();
        inner.Put(TestPeople.Record(Uid, "Ada Okafor", "Okafor", recordHint: Index));

        var read = Probing(inner).ReadPerson(Uid, Index);

        Assert.NotNull(read.Value);
        Assert.Empty(Interop.Reads);
    }

    [Fact]
    public void Probe_WhateverFmAnswersToIt_ChangesNothingAboutTheRecord()
    {
        var person = AddAda();
        _career.Set(person, "Nation", InteropValue.FromReference(_career.Nation(1, "Nigeria")));
        _career.Set(person, "CareerStatsPerSeason", new InteropListValue(new InteropValue[]
        {
            FakeCareer.Row(
                ("SeasonYearLong", InteropValue.FromString("2013/14")),
                ("Appearances", InteropValue.FromInteger(9)),
                ("Goals", InteropValue.FromInteger(2))),
        }));
        var withoutProbes = NewReader().ReadPerson(Uid, Index);

        // One probe each: unanswered (never scripted), failed, unknown in this build, empty, and answered.
        _career.Set(person, "JobHistory", ChannelAnswer.Failed("FM did not answer in time."));
        _career.Set(person, "ManagerHistory", ChannelAnswer.UnknownProperty("ManagerHistory", "FM.UI.PersonReference"));
        _career.Set(person, "CareerStatsPerSeasonLeagueOnly", InteropValue.Null);
        _career.Set(person, "NationOfBirth", InteropValue.FromReference(_career.Nation(2, "England")));
        var withProbes = Probing(NewReader()).ReadPerson(Uid, Index);

        Assert.True(withProbes.Succeeded);
        Assert.Null(withProbes.Error);
        Assert.Equal(withoutProbes.Value!.Identity, withProbes.Value!.Identity);
        Assert.Equal(withoutProbes.Value.Traits, withProbes.Value.Traits);
        Assert.Equal(withoutProbes.Value.Details, withProbes.Value.Details);
        Assert.Equal(withoutProbes.Value.History!.Playing, withProbes.Value.History!.Playing);
        Assert.Equal(withoutProbes.Value.History.NonPlaying, withProbes.Value.History.NonPlaying);
        Assert.Equal(withoutProbes.Value.RecordHint, withProbes.Value.RecordHint);
    }

    [Fact]
    public void ProbeReadThatThrows_ChangesNothing()
    {
        var inner = new FakePersonProfilePort();
        inner.Put(TestPeople.Record(Uid, "Ada Okafor", "Okafor", recordHint: Index));
        _directory.Remember(Uid, FakeCareer.PersonAt(Index));
        Interop.OnRead = _ => throw new InvalidOperationException("The game is shutting its interop layer down.");

        var read = Probing(inner).ReadPerson(Uid, Index);

        Assert.True(read.Succeeded);
        Assert.Equal(Uid, read.Value!.Identity.Uid);
    }

    private TraceProbingProfilePort Probing(IPersonProfilePort inner) => new(inner, Interop, _directory);

    private PersonProfileReader NewReader() => new(Interop, _directory, _personaSources);

    /// <summary>A readable person at the record index, with every history and detail empty.</summary>
    private FmReference AddAda()
    {
        var person = _career.AddPerson(Index, Uid, "Ada Okafor", "Okafor");
        _career.AddEmptyProfile(person);
        return person;
    }
}
