using System;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.People;

namespace FmManagerRp.Core.Creation;

public interface IPersonProfilePort
{
    CreationReadResult<PersonRecord> ReadPerson(int uid);
}

public interface IManagerCreationPort
{
    CreationActionResult WritePersona(ManagerPersona persona);

    CreationActionResult CommitCreation();

    CreationReadResult<ManagerPersona> ReadPersona();

    CreatedManagerUidReadResult ReadCreatedManagerUid();
}

public interface IMainThreadDispatchPort
{
    T Invoke<T>(Func<T> callback);
}

public interface ICompatibilityGuard
{
    string GameBuild { get; }

    string? Check();
}

public sealed class UnsupportedCompatibilityGuard : ICompatibilityGuard
{
    public string GameBuild => string.Empty;

    public string? Check() => "The existing-person operation is not supported by the running game build.";
}
