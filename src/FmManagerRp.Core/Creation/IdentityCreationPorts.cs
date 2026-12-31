using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.People;

namespace FmManagerRp.Core.Creation;

// The creation flow calls these ports from a worker thread, because a live read takes several game
// ticks. An implementation marshals its FM calls to the game's thread itself.

public interface IPersonProfilePort
{
    /// <summary>
    /// Reads the person with the unique id <paramref name="uid"/> from the loaded career.
    /// <paramref name="recordHint"/> says where FM kept the record; it is trusted only after the unique id was read there.
    /// </summary>
    CreationReadResult<PersonRecord> ReadPerson(int uid, int? recordHint);
}

public interface IManagerCreationPort
{
    /// <summary>
    /// Carries out <paramref name="plan"/> in FM's manager creation and leaves every field editable. The
    /// two name fields are written together or not at all: on failure the fields hold what they held
    /// before. An optional field FM does not take is reported, and the rest is still filled.
    /// </summary>
    PersonaApplyResult ApplyIdentity(PersonRecord person, ManagerPersona plan);

    /// <summary>Reads the career's human manager back from FM. FM's own UI creates the manager; this never does.</summary>
    CurrentManagerRead ReadCurrentManager();

    /// <summary>
    /// Says why the running game is of a kind the selection does not support, such as a network
    /// game; null when it is supported or no game is open. A kind that cannot be read is not supported.
    /// </summary>
    string? UnsupportedGameReason();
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
