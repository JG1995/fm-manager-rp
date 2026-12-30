using System;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.People;

namespace FmManagerRp.Adapter.Creation;

public sealed class SelectionPersonProfilePort : IPersonProfilePort
{
    private readonly PersonProfileReader _reader;

    public SelectionPersonProfilePort(PersonProfileReader reader)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
    }

    public CreationReadResult<PersonRecord> ReadPerson(int uid)
    {
        var result = _reader.Read(uid);
        return result.Succeeded && result.Value is not null
            ? CreationReadResult<PersonRecord>.Success(result.Value)
            : CreationReadResult<PersonRecord>.Failure(result.Error ?? $"Person {uid} is unreadable.");
    }
}

public sealed class SelectionManagerCreationPort : IManagerCreationPort
{
    private readonly ManagerCreationReader _reader;
    private readonly ManagerCreationWriter _writer;

    public SelectionManagerCreationPort(ManagerCreationReader reader, ManagerCreationWriter writer)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _writer = writer ?? throw new ArgumentNullException(nameof(writer));
    }

    public CreationActionResult WritePersona(ManagerPersona persona)
    {
        var result = _writer.ApplyPersona(persona);
        return result.Succeeded
            ? CreationActionResult.Ok()
            : CreationActionResult.Failed(result.Error ?? "Manager persona could not be updated.");
    }

    public CreationActionResult CommitCreation()
    {
        var result = _writer.CommitCreation();
        return result.Succeeded
            ? CreationActionResult.Ok()
            : CreationActionResult.Failed(result.Error ?? "Manager creation was rejected by FM.");
    }

    public CreationReadResult<ManagerPersona> ReadPersona()
    {
        var result = _reader.ReadPersona();
        return result.Succeeded && result.Value is not null
            ? CreationReadResult<ManagerPersona>.Success(ToPersona(result.Value))
            : CreationReadResult<ManagerPersona>.Failure(result.Error ?? "The manager persona is unavailable.");
    }

    public CreatedManagerUidReadResult ReadCreatedManagerUid() => _reader.ReadCreatedManagerUid();

    private static ManagerPersona ToPersona(ManagerPersonaSnapshot snapshot) =>
        new(
            snapshot.FirstName,
            snapshot.SecondName,
            string.Empty,
            snapshot.Gender,
            snapshot.PastFootballCareer,
            snapshot.PastNonFootballCareerJobArea,
            snapshot.PastNonFootballCareerJobType,
            snapshot.PastNonFootballCareerJobRenown);
}

public sealed class MainThreadDispatchPort : IMainThreadDispatchPort
{
    private readonly IMainThreadDispatcher _dispatcher;

    public MainThreadDispatchPort(IMainThreadDispatcher dispatcher)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
    }

    public T Invoke<T>(Func<T> callback) => _dispatcher.Invoke(callback);
}

public sealed class SelectionCompatibilityGuard : ICompatibilityGuard
{
    private readonly SelectionCompatibility _compatibility;
    private readonly SelectionContract _contract;

    public SelectionCompatibilityGuard(SelectionCompatibility compatibility, SelectionContract contract)
    {
        _compatibility = compatibility ?? throw new ArgumentNullException(nameof(compatibility));
        _contract = contract ?? throw new ArgumentNullException(nameof(contract));
    }

    public string GameBuild => _contract.GameBuild;

    public string? Check() => _compatibility.Check(_contract);
}
