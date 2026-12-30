namespace FmManagerRp.Adapter.Selection;

public interface ISelectionInterop
{
    InteropReadResult ReadSearchMember(string member);

    InteropReadResult ReadPersonMember(int uid, string member);

    InteropReadResult ReadManagerPersonaMember(string member);

    InteropReadResult ReadCreatedManagerUid();

    InteropActionResult WriteManagerPersonaMember(string member, InteropValue value);

    InteropActionResult CommitManagerCreation();
}
