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
