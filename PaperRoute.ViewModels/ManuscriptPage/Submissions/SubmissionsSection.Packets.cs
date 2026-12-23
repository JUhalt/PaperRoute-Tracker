using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.ManuscriptPage.Readiness;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions;

// What joins the Submissions section to the submission packets (#428, build
// 13, PACKETS): the selected submission's View Submission Packets...
// (SubmissionDetailsForm.vb:501-520), and the submission recorded from a
// packet that has none (SubmissionPacketVaultForm.Workflow.vb's Record
// Submission..., EditManuscriptForm.Workflow.vb's RecordPreparedPacketSubmission).
public sealed partial class SubmissionsSection
{
    // The button's text, and what a screen reader reads for it.
    public const string ViewPacketsText = "View Submission Packets...";

    public const string ViewPacketsName = "View packets for this submission";

    // The Readiness & Packets section with the selected submission's
    // packets. It changes nothing, so it stays on a library that cannot be saved.
    [RelayCommand(CanExecute = nameof(CanViewPackets))]
    private void ViewPackets()
    {
        if (CanViewPackets() && SelectedRow is { } row)
        {
            _frame.ShowPackets(new PacketScope(SubmissionId: row.Id));
        }
    }

    private bool CanViewPackets() => _frame.IsLoaded && IsListEnabled && SelectedRow is not null;

    // The new-submission editor at the packet's journal, its Journal Library
    // link and that journal's portal: its Add Submission records the
    // submission and joins the packet to it.
    internal void RecordForPacket(SubmissionPacket packet)
    {
        ArgumentNullException.ThrowIfNull(packet);
        if (!CanOpenEditor())
        {
            return;
        }

        CloseDeadline();
        Message = string.Empty;
        string portal = packet.JournalId is Guid linked && JournalById(linked) is { } journal ? journal.SubmissionPortalUrl ?? string.Empty : string.Empty;
        SubmissionEditor editor = SubmissionEditor.ForNew(this, packet.JournalName ?? string.Empty, packet.JournalId, portal, Today, requestedStage: null);
        editor.PacketId = packet.Id;
        Editor = editor;
        Editor.Chooser.CloseCommand.Execute(null);
        NotifyCommands();
        RequestFocus(SubmissionFocus.Journal);
    }

    // The submission built from a packet's editor recorded through the core,
    // which checks the whole record before it changes any of it
    // (SubmissionPacketWorkflowService): its refusal, or null.
    private static string? RecordOnPacket(Manuscript working, Guid packetId, JournalSubmission built)
    {
        try
        {
            SubmissionPacketWorkflowService.RecordSubmissionForPacket(working, packetId, built);
            return null;
        }
        catch (Exception refused) when (refused is InvalidOperationException or InvalidDataException or ArgumentException)
        {
            return PacketTexts.Refusal(refused);
        }
    }

    // Cancel on a packet's record goes back to the packet, as in 1.0.x.
    private void ReturnToPacket(Guid packetId)
    {
        _frame.ShowSection(ManuscriptSectionKeys.Readiness);
        _frame.Sections.OfType<ReadinessSection>().FirstOrDefault()?.Packets.Return(packetId);
    }
}
