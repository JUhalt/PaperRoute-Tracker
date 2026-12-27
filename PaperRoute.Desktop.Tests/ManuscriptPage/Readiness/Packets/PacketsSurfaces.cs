using ManuscriptPipeline.Models;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Readiness;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Readiness.Packets;

// The packets half's target surfaces (TargetSurfaceCatalog), made as the
// shell makes the page (the catalog's row over the shell's services) and
// shown at the example's manuscript with a packet: the packet's editor with
// its submission and round (82), and Add File... with the core's refusal of
// a linked file with no path under it (83).
internal static class PacketsSurfaces
{
    public static ManuscriptPageView EditingPacket(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, PacketsList list) = Open(session);
        list.EditPacketCommand.Execute(null);
        return list.Editor is null
            ? throw new InvalidOperationException("Page/Manuscript/ReadinessPackets/PacketDetail: the packet editor did not open.")
            : new ManuscriptPageView { DataContext = page };
    }

    public static ManuscriptPageView EditingFile(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, PacketsList list) = Open(session);
        list.AddFileCommand.Execute(null);
        PacketFileEditor editor = list.FileEditor ?? throw new InvalidOperationException("Page/Manuscript/ReadinessPackets/PacketDetail: the file editor did not open.");
        editor.SelectedStorage = PacketTexts.Storages.Single(choice => choice.Mode == SubmissionPacketFileStorageMode.LinkedExternal);
        editor.SaveCommand.Execute(null);
        return editor.HasFileProblem
            ? new ManuscriptPageView { DataContext = page }
            : throw new InvalidOperationException("Page/Manuscript/ReadinessPackets/PacketDetail: the file editor's line did not show.");
    }

    // Check Files over the example's packet and a file that is not there.
    public static ManuscriptPageView Checked(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, PacketsList list) = OpenWithMissingFile(session);
        list.CheckFilesCommand.Execute(null);
        WaitForReading(list);
        return list.SummaryText.StartsWith("Last observation: 4 metadata only", StringComparison.Ordinal)
            ? new ManuscriptPageView { DataContext = page }
            : throw new InvalidOperationException("Page/Manuscript/ReadinessPackets: the check did not end: " + list.SummaryText);
    }

    // Export Packet... over the same, once its files were checked.
    public static ManuscriptPageView Exporting(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, PacketsList list) = OpenWithMissingFile(session);
        list.ExportPacketCommand.Execute(null);
        WaitForReading(list);
        return list.Export is { IsIdle: true } export && export.Files.Any(file => file.IsLost)
            ? new ManuscriptPageView { DataContext = page }
            : throw new InvalidOperationException("Page/Manuscript/ReadinessPackets/PacketExport: the export panel did not check its files.");
    }

    private static (ManuscriptEditorViewModel Page, PacketsList List) OpenWithMissingFile(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, PacketsList list) = Open(session);
        Guid packet = list.SelectedRow?.Id ?? throw new InvalidOperationException("The example's packet is not selected.");
        page.Copy.Edit(working => working.SubmissionPackets.Single(item => item.Id == packet).Files.Add(new SubmissionPacketFile
        {
            Role = SubmissionPacketFileRole.Figure,
            StorageMode = SubmissionPacketFileStorageMode.LinkedExternal,
            Label = "Figure 1",
            OriginalFileName = "figure 1.png",
            LocalFilePath = Path.Combine("a folder that is not there", "figure 1.png"),
        }));
        return (page, list);
    }

    // The files are read on a worker, which gives its answer through the dispatcher.
    private static void WaitForReading(PacketsList list)
    {
        if (!BoardWindow.WaitFor(() => !list.IsWorking, TimeSpan.FromSeconds(30)))
        {
            throw new InvalidOperationException("The packet's files were not read in 30 seconds.");
        }
    }

    // The example's manuscript with a packet.
    public static Manuscript WithPacket(ILibrarySession session) =>
        session.Manuscripts.FirstOrDefault(item => item.SubmissionPackets.Count > 0)
        ?? throw new InvalidOperationException("The example has no manuscript with a submission packet.");

    private static (ManuscriptEditorViewModel Page, PacketsList List) Open(ILibrarySession? session)
    {
        ShellViewModel shell = App.CreateShell(session ?? throw new InvalidOperationException("The manuscript page needs a library."));
        Manuscript paper = WithPacket(session);
        ManuscriptEditorViewModel page = ManuscriptEditorViewModel.ForShell(
            (shell.Navigator as Navigator ?? throw new InvalidOperationException("The shell's navigator is not the app's.")).Services);
        page.Shown(new PageRequest(PageKey.Manuscript, paper.Id, ReadinessSection.SectionKey));
        return (page, page.Sections.OfType<ReadinessSection>().Single().Packets);
    }
}
