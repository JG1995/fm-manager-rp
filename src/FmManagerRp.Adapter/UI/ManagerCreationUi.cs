using System;
using FmManagerRp.Adapter.Selection;

namespace FmManagerRp.Adapter.UI;

/// <summary>Where FM's manager creation is on screen, found by the names FM gives its elements.</summary>
internal static class ManagerCreationUi
{
    /// <summary>The root of the UI document that shows the Name step, or null while the step is not on screen.</summary>
    public static object? FindNameStepDocument(this IFmUi ui)
    {
        ArgumentNullException.ThrowIfNull(ui);
        foreach (var root in ui.FindDocumentRoots())
        {
            if (ui.Find(root, SelectionContract.ManagerCreation.FirstNameTemplate) is not null)
            {
                return root;
            }
        }

        return null;
    }
}
