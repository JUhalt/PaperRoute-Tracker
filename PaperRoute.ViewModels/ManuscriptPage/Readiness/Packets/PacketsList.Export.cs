using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;

// Export Packet... (#428, build 13, PACKETCHECK; target map row 84), 1.0.x's
// SubmissionPacketVaultForm.Export.vb: the export panel in place of the
// selected packet's files. It is one of the page's inline editors: it waits
// for the others and they for it. It changes nothing in the library, so it
// opens on a library that cannot be saved too.
public sealed partial class PacketsList
{
    private PacketExportPanel? _export;

    // The export panel open in place of the files, if any.
    public PacketExportPanel? Export
    {
        get => _export;
        private set
        {
            if (SetProperty(ref _export, value))
            {
                RaiseEditors();
            }
        }
    }

    public bool IsExporting => Export is not null;

    // The panel's first look at the files, for the tests.
    internal Task ExportChecked { get; private set; } = Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanRead))]
    private void ExportPacket()
    {
        if (!CanRead() || Selected() is not { } packet)
        {
            return;
        }

        Say();
        PacketExportPanel panel = new(this, _frame.Copy.Working, packet, _frame.Copy.Library);
        Export = panel;
        panel.RequestFocus(PacketExportFocus.PackageName);
        ExportChecked = panel.CheckAsync();
    }

    internal bool Shows(PacketExportPanel panel) => ReferenceEquals(panel, Export);

    // The save picker, through the window.
    internal Task<string?> ChooseExportFileAsync(string suggestedName) => _frame.Dialogs.ChoosePacketExportFileAsync(suggestedName);

    // The panel's Cancel, or its Stop: the files are back, and the keyboard
    // on Export Packet....
    internal void CloseExport(PacketExportPanel panel, string message)
    {
        if (!Shows(panel))
        {
            return;
        }

        Export = null;
        Say(fileMessage: message);
        RequestFocus(PacketsFocus.Export);
    }

    // A .zip that was finished just before its panel was closed: a notice says so.
    internal void NoteExported(string message) => _frame.NotePacketExport(message);
}
