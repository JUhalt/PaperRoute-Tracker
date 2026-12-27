using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;

// One row of the packet list, or of the selected packet's files, as 1.0.x
// wrote it (FormatPacket and FormatFile, SubmissionPacketVaultForm.vb). A
// screen reader reads the same line. It holds the record's id, never the
// record, because the working copy is a new object graph after each load,
// discard and save.
public sealed class PacketRow : ObservableObject
{
    private string _text = string.Empty;

    internal PacketRow(Guid id)
    {
        Id = id;
    }

    public Guid Id { get; }

    public string Text
    {
        get => _text;
        private set => SetProperty(ref _text, value);
    }

    public override string ToString() => Text;

    internal void Show(string text) => Text = text;
}

// Which packets the list shows, and what a new packet starts with: those of
// a version (the Versions section's Submission Packets...), of a readiness
// profile (View Packets) or of a submission (View Submission Packets...), as
// 1.0.x's SubmissionWorkflowRequest gave the vault.
public sealed record PacketScope(Guid? VersionId = null, Guid? ReadinessProfileId = null, Guid? SubmissionId = null)
{
    public bool Matches(SubmissionPacket packet)
    {
        ArgumentNullException.ThrowIfNull(packet);
        return (VersionId is not Guid version || packet.ManuscriptVersionId == version)
            && (ReadinessProfileId is not Guid profile || packet.ReadinessProfileId == profile)
            && (SubmissionId is not Guid submission || packet.SubmissionId == submission);
    }
}

// One entry of the packet editor's version, readiness profile or submission
// list: the record's id, or null for the entry that links to none.
public sealed record PacketLinkChoice(Guid? Id, string Text)
{
    public override string ToString() => Text;
}

// One entry of the file editor's File role list, and of its Storage list.
public sealed record PacketRoleChoice(SubmissionPacketFileRole Role, string Text)
{
    public override string ToString() => Text;
}

public sealed record PacketStorageChoice(SubmissionPacketFileStorageMode Mode, string Text)
{
    public override string ToString() => Text;
}
