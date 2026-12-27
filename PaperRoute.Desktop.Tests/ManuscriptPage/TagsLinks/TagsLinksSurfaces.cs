using ManuscriptPipeline.Models;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Overview.TagsLinks;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.TagsLinks;

// The TAGSLINKS item's target surfaces (TargetSurfaceCatalog; #424, build 9),
// made as the shell makes the manuscript page and shown at the example
// library's preprint, which has a tag, a preprint DOI and a preprint
// address: the Overview with the Type and tags card holding chips in several
// colours, and the Overview with the Links card holding a manuscript address,
// two related links and the link editor open under the first. Nothing is
// disabled by the library: the example can be saved.
internal static class TagsLinksSurfaces
{
    // Tall enough to draw both cards in full under the Manuscript card and
    // the shortlist; the sweeps read only what is drawn in full.
    public const double Height = 1600;

    public static ManuscriptPageView Tags(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, OverviewSection overview) = Show(session);
        TypeAndTags card = overview.TypeAndTags;
        foreach (string tag in new[] { "registered report", "methods", "teaching" })
        {
            card.TagText = tag;
            if (!card.AddTypedTag())
            {
                throw new InvalidOperationException("Page/Manuscript/Overview/TypeAndTags: the example's preprint took no tag.");
            }
        }

        if (card.Tags.Count < 4)
        {
            throw new InvalidOperationException("Page/Manuscript/Overview/TypeAndTags: the example's preprint shows fewer chips than its tag and the three added.");
        }

        // Four of the eight colours beside the ones the names give.
        card.Tags[0].SetColor(TagPalette.Rose);
        card.Tags[1].SetColor(TagPalette.Amber);
        card.Tags[2].SetColor(TagPalette.Slate);
        card.Tags[3].SetColor(TagPalette.Violet);
        return new ManuscriptPageView { DataContext = page };
    }

    public static ManuscriptPageView Editor(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, OverviewSection overview) = Show(session);
        ManuscriptLinks card = overview.Links;
        card.ManuscriptUrl.Text = "https://example.org/submissions/open-materials";
        Add(card, "OSF Project", "https://example.org/osf/open-materials", "Materials, data and code.");
        Add(card, "Preregistration", "https://example.org/prereg/open-materials", string.Empty);
        if (card.Rows.Count != 2)
        {
            throw new InvalidOperationException("Page/Manuscript/Overview/Links: the two related links were not kept.");
        }

        card.Rows[0].EditCommand.Execute(null);
        if (card.Editor is null)
        {
            throw new InvalidOperationException("Page/Manuscript/Overview/Links: Edit opened no editor.");
        }

        return new ManuscriptPageView { DataContext = page };
    }

    private static void Add(ManuscriptLinks card, string label, string url, string notes)
    {
        card.AddCommand.Execute(null);
        LinkEditor editor = card.Editor ?? throw new InvalidOperationException("Page/Manuscript/Overview/Links: Add Link opened no editor.");
        editor.LabelText = label;
        editor.UrlText = url;
        editor.NotesText = notes;
        editor.DoneCommand.Execute(null);
    }

    private static (ManuscriptEditorViewModel Page, OverviewSection Overview) Show(ILibrarySession? session)
    {
        ShellViewModel shell = App.CreateShell(session ?? throw new InvalidOperationException("The manuscript page needs a library."));
        Manuscript paper = session.Manuscripts.FirstOrDefault(item => item.WorkType == WorkType.Preprint && item.Tags.Count > 0 && !string.IsNullOrWhiteSpace(item.Metadata?.PreprintUrl))
            ?? throw new InvalidOperationException("Page/Manuscript/Overview: the example has no preprint with a tag and a preprint address.");
        ManuscriptEditorViewModel page = ManuscriptEditorViewModel.ForShell(
            (shell.Navigator as Navigator ?? throw new InvalidOperationException("The shell's navigator is not the app's.")).Services);
        page.Shown(new PageRequest(PageKey.Manuscript, paper.Id));
        return (page, page.Sections.OfType<OverviewSection>().Single());
    }
}
