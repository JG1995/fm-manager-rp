using FmManagerRp.Core.Selection;

namespace FmManagerRp.Adapter.Selection;

public interface IExistingPersonSelectorView
{
    void Render(SelectorSnapshot snapshot);

    void Close(ExistingPersonSelectionResult result);
}
