using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;

namespace PaperRoute.ViewModels.ManuscriptPage.Versions;

// Submission Packets..., the first of the version's buttons in 1.0.x
// (ManuscriptVersionHistoryControl.vb:123-131, #428, build 13, PACKETS): the
// Readiness & Packets section with the packets of the selected version. It
// changes nothing, so it stays on a library that cannot be saved.
public sealed partial class VersionsSection
{
    [RelayCommand(CanExecute = nameof(CanShowPackets))]
    private void ShowPackets()
    {
        if (CanShowPackets() && _selectedId is Guid id)
        {
            _frame.ShowPackets(new PacketScope(VersionId: id));
        }
    }

    private bool CanShowPackets() => _frame.IsLoaded && Editor is null && Selected is not null;

    // One version selected, for a packet's Exact Version; an open edit mode
    // keeps its own.
    internal void ShowVersion(Guid id)
    {
        if (Editor is null && _rows.TryGetValue(id, out VersionRow? row))
        {
            SelectedRow = row;
            FocusRequested?.Invoke(this, "Manuscript.Versions.List");
        }
    }
}
