using ManuscriptPipeline.Models;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Readiness;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shared;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Readiness;

// The Readiness & Packets section's target surfaces (TargetSurfaceCatalog),
// each made as the shell makes the page (the catalog's row over the shell's
// services) and shown at a Pipeline manuscript of the example. The example
// has no readiness profile, so each begins one as a person does: New from
// Journal..., and the example's journal with a checklist template chosen in
// the Journal Library chooser. Then the checklist with the first
// requirement's details, and that requirement's notes editor.
internal static class ReadinessSurfaces
{
    public static ManuscriptPageView Checklist(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, _) = Show(session);
        return new ManuscriptPageView { DataContext = page };
    }

    public static ManuscriptPageView Notes(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, ReadinessSection section) = Show(session);
        section.EditNotesCommand.Execute(null);
        if (section.Editor is null)
        {
            throw new InvalidOperationException("Page/Manuscript/ReadinessPackets/Notes: the notes editor did not open.");
        }

        return new ManuscriptPageView { DataContext = page };
    }

    // The example's Pipeline manuscript whose target is the journal with a
    // checklist template, else its first Pipeline manuscript by title.
    internal static Manuscript Paper(ILibrarySession session)
    {
        Guid? journal = (session.AuthorLibrary?.Journals ?? []).FirstOrDefault(HasTemplate)?.Id;
        return session.Manuscripts
            .Where(item => item.Location == ManuscriptLocation.Pipeline)
            .OrderByDescending(item => journal is Guid id && item.TargetJournalId == id)
            .ThenBy(item => item.Title, StringComparer.Ordinal)
            .FirstOrDefault()
            ?? throw new InvalidOperationException("The example has no Pipeline manuscript.");
    }

    // New from Journal..., and the page's journal with a checklist template
    // chosen in the chooser: the journal, its profile made and selected.
    internal static JournalRecord Begin(ManuscriptEditorViewModel page, ReadinessSection section)
    {
        JournalRecord journal = (page.Copy.Library.Journals ?? []).FirstOrDefault(HasTemplate)
            ?? throw new InvalidOperationException("The example has no journal with a checklist template.");
        section.NewFromJournalCommand.Execute(null);
        JournalChooserViewModel chooser = section.Chooser;
        chooser.SelectedMatch = chooser.Matches.FirstOrDefault(match => match.Id == journal.Id);
        chooser.ChooseCommand.Execute(null);
        if (chooser.IsOpen || section.SelectedProfile is null || section.Rows.Count == 0)
        {
            throw new InvalidOperationException("Page/Manuscript/ReadinessPackets: New from Journal... made no profile from " + journal.Name + ".");
        }

        return journal;
    }

    private static bool HasTemplate(JournalRecord journal) =>
        journal is not null && journal.ReadinessChecklistTemplate is { Count: > 0 };

    private static (ManuscriptEditorViewModel Page, ReadinessSection Section) Show(ILibrarySession? session)
    {
        ShellViewModel shell = App.CreateShell(session ?? throw new InvalidOperationException("The manuscript page needs a library."));
        Manuscript paper = Paper(session);
        ManuscriptEditorViewModel page = ManuscriptEditorViewModel.ForShell(
            (shell.Navigator as Navigator ?? throw new InvalidOperationException("The shell's navigator is not the app's.")).Services);
        page.Shown(new PageRequest(PageKey.Manuscript, paper.Id, ReadinessSection.SectionKey));
        ReadinessSection section = page.Sections.OfType<ReadinessSection>().Single();
        Begin(page, section);
        return (page, section);
    }
}
