using PaperRoute.ViewModels.ManuscriptPage.Readiness;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;

namespace PaperRoute.ViewModels.ManuscriptPage;

// The frame's side of the Readiness & Packets section (#428, build 13, READINESS).
public sealed partial class ManuscriptEditorViewModel
{
    // The section's notes editor, or a packet's or packet file's, is open.
    // The Submissions section's editors and the Overview's revision deadline,
    // shortlist and link editors ask here before they open.
    internal bool IsReadinessEditing => Sections?.OfType<ReadinessSection>().FirstOrDefault()?.IsAnyEditorOpen == true;

    // == Check Files, Record Fingerprint and the packet export (PACKETCHECK) ==

    private PacketsList? PacketsPart => Sections?.OfType<ReadinessSection>().FirstOrDefault()?.Packets;

    // A packet's files are being read, or a packet exported.
    private bool IsReadingPacket => PacketsPart?.IsWorking == true;

    // Before the page is left: that work is stopped and its end waited for,
    // an unfinished .zip deleted, before the page asks anything.
    private async Task<bool> StopPacketAndLeaveAsync()
    {
        await (PacketsPart?.StopWorkAsync() ?? Task.CompletedTask);
        return await CanLeaveAsync();
    }

    // The page was left in a way that asks nothing.
    private void StopPacket() => PacketsPart?.StopWork();

    internal void NotePacketExport(string text) => _interactions.Notice(text);

    // The Overview's shortlist or link editor opened or closed (PACKETS,
    // TAGSLINKS): the section's editors, which wait for both, follow.
    internal void OverviewEditorChanged() => Sections?.OfType<ReadinessSection>().FirstOrDefault()?.OtherEditorChanged();

    // The section shown with the packets of a version, a readiness profile
    // or a submission: the Versions section's Submission Packets... and a
    // submission's View Submission Packets... (SubmissionWorkflowRequest).
    internal void ShowPackets(PacketScope scope)
    {
        if (ShowSection(ManuscriptSectionKeys.Readiness))
        {
            Sections.OfType<ReadinessSection>().First().Packets.Show(scope);
        }
    }

    // The Readiness & Packets section, for a preparation row opened from the
    // Deadlines page (EditManuscriptForm.vb ShowReadinessAndPackets): true
    // when the page has it.
    public bool ShowReadinessAndPackets() => ShowSection(ManuscriptSectionKeys.Readiness);
}
