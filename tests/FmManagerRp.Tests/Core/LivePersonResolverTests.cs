using System.Collections.Generic;
using FmManagerRp.Core.People;
using Xunit;

namespace FmManagerRp.Tests.Core;

public sealed class LivePersonResolverTests
{
    [Fact]
    public void Resolve_ReturnsLivePerson()
    {
        var live = new FakeSource(new PersonRecord(new PersonIdentity(10, "Alex", "Morgan", "Al")));
        var resolver = new LivePersonResolver(live);

        var result = resolver.Resolve(10);

        Assert.True(result.IsResolved);
        Assert.NotNull(result.Person);
        Assert.Equal(new PersonIdentity(10, "Alex", "Morgan", "Al"), result.Person!.Identity);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Resolve_RejectsUidAbsentFromLiveSourceEvenWhenSupplementHasIt()
    {
        var live = new FakeSource();
        var supplement = new FakeSupplement(new PersonRecord(new PersonIdentity(99, "Offline", "Only", string.Empty)));
        var resolver = new LivePersonResolver(live, supplement);

        var result = resolver.Resolve(99);

        Assert.False(result.IsResolved);
        Assert.Null(result.Person);
        Assert.Contains("live", result.Error, System.StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Resolve_UsesLiveValuesOverSupplement()
    {
        var live = new FakeSource(new PersonRecord(new PersonIdentity(10, "Alex", "Morgan", "Al")));
        var supplement = new FakeSupplement(new PersonRecord(new PersonIdentity(10, "Wrong", "Name", "Alt")));
        var resolver = new LivePersonResolver(live, supplement);

        var result = resolver.Resolve(10);

        Assert.True(result.IsResolved);
        Assert.Equal(new PersonIdentity(10, "Alex", "Morgan", "Al"), result.Person!.Identity);
    }

    [Fact]
    public void Resolve_SupplementFillsMissingLiveFieldsOnly()
    {
        var live = new FakeSource(new PersonRecord(new PersonIdentity(10, "Alex", string.Empty, string.Empty)));
        var supplement = new FakeSupplement(new PersonRecord(new PersonIdentity(10, "Wrong", "Morgan", "Al")));
        var resolver = new LivePersonResolver(live, supplement);

        var result = resolver.Resolve(10);

        Assert.True(result.IsResolved);
        Assert.Equal(new PersonIdentity(10, "Alex", "Morgan", "Al"), result.Person!.Identity);
    }

    [Fact]
    public void Resolve_SameNamePeople_UsesRequestedUid()
    {
        var first = new PersonRecord(new PersonIdentity(10, "Alex", "Morgan", "Al"));
        var second = new PersonRecord(new PersonIdentity(20, "Alex", "Morgan", "Al"));
        var resolver = new LivePersonResolver(new FakeSource(first, second));

        var result = resolver.Resolve(20);

        Assert.True(result.IsResolved);
        Assert.Equal(20, result.Person!.Identity.Uid);
    }

    [Fact]
    public void Resolve_InvalidUid_Rejects()
    {
        var resolver = new LivePersonResolver(new FakeSource());

        var result = resolver.Resolve(0);

        Assert.False(result.IsResolved);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public void Resolve_PreservesUnicodeText()
    {
        var identity = new PersonIdentity(10, "José", "Müller", "若");
        var resolver = new LivePersonResolver(new FakeSource(new PersonRecord(identity)));

        var result = resolver.Resolve(10);

        Assert.True(result.IsResolved);
        Assert.Equal(identity, result.Person!.Identity);
    }

    private sealed class FakeSource : IPersonSource
    {
        private readonly Dictionary<int, PersonRecord> _people = new();

        public FakeSource(params PersonRecord[] people)
        {
            foreach (var person in people)
            {
                _people[person.Identity.Uid] = person;
            }
        }

        public bool TryRead(int uid, out PersonRecord? person)
        {
            if (_people.TryGetValue(uid, out var found))
            {
                person = found;
                return true;
            }

            person = null;
            return false;
        }
    }

    private sealed class FakeSupplement : IPersonSupplement
    {
        private readonly Dictionary<int, PersonRecord> _people = new();

        public FakeSupplement(params PersonRecord[] people)
        {
            foreach (var person in people)
            {
                _people[person.Identity.Uid] = person;
            }
        }

        public bool TryRead(int uid, out PersonRecord? person)
        {
            if (_people.TryGetValue(uid, out var found))
            {
                person = found;
                return true;
            }

            person = null;
            return false;
        }
    }
}
