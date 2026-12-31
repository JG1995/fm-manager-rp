using FmManagerRp.Adapter.Interop;

namespace FmManagerRp.Adapter.Selection;

public interface ISelectionLifecycleSignals
{
    void InvalidateLiveReads();

    bool HasObservedCommit();

    void ResetCommitObservation();
}

public interface ISelectionInterop : ISelectionLifecycleSignals
{
    InteropReadResult ReadSearchMember(string member);

    InteropReadResult ReadPersonMember(int uid, string member);

    InteropReadResult ReadManagerPersonaMember(string member);

    InteropReadResult ReadCreatedManagerUid();

    InteropActionResult WriteManagerPersonaMember(string member, InteropValue value);

    InteropCommitResult CommitManagerCreation();
}
