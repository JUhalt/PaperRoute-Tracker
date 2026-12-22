using PaperRoute.ViewModels.ManuscriptPage.Readiness;

namespace PaperRoute.ViewModels.ManuscriptPage;

// The frame's side of the Readiness & Packets section (#428, build 13, READINESS).
public sealed partial class ManuscriptEditorViewModel
{
    // The section's notes editor is open. The Submissions section's editors
    // and the Overview's revision deadline editor ask here before they open.
    internal bool IsReadinessEditing => Sections?.OfType<ReadinessSection>().FirstOrDefault()?.IsEditing == true;

    // The Readiness & Packets section, for a preparation row opened from the
    // Deadlines page (EditManuscriptForm.vb ShowReadinessAndPackets): true
    // when the page has it.
    public bool ShowReadinessAndPackets() => ShowSection(ManuscriptSectionKeys.Readiness);
}
