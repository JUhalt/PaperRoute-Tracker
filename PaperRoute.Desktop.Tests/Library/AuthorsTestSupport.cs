using Avalonia.Threading;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Library;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Journals;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Library;

// The Library page as the shell makes it, from the standard catalog's row,
// through a navigator over the session, shown after the Board, with its
// Authors & Affiliations view chosen (#430, build 15, LIBAUTHORS).
internal sealed class AuthorsHarness
{
    public AuthorsHarness(ILibrarySession session)
    {
        Session = session;
        Navigator = new Navigator(PageCatalog.Standard, session, Notices, new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult(), "The Board did not show.");
        Assert.IsTrue(Navigator.GoAsync(PageRequest.ForPage(PageKey.Library)).GetAwaiter().GetResult(), "The Library did not show.");
        Library = Navigator.CurrentPage as LibraryViewModel
            ?? throw new AssertFailedException($"The catalog made {Navigator.CurrentPage?.GetType().Name}, not the Library page.");
        Library.SelectedViewIndex = LibraryViewModel.AuthorsView;
    }

    public ILibrarySession Session { get; }

    public JournalNotices Notices { get; } = new();

    public Navigator Navigator { get; }

    public LibraryViewModel Library { get; }

    public AuthorsAffiliationsViewModel View => Library.Authors;

    public List<string> People => [.. View.Authors.Select(row => row.Text)];

    public List<string> Places => [.. View.Affiliations.Select(row => row.Text)];

    public void SelectPerson(string name) => View.SelectedAuthor = View.Authors.Single(row => row.Name == name);

    public void SelectPlace(string text) => View.SelectedAffiliation = View.Affiliations.Single(row => row.Text.Contains(text, StringComparison.Ordinal));

    public void SaveAuthor() => View.SaveAuthorCommand.ExecuteAsync(null).GetAwaiter().GetResult();

    public void SaveAffiliation() => View.SaveAffiliationCommand.ExecuteAsync(null).GetAwaiter().GetResult();

    public void DeleteAuthor() => View.DeleteAuthorCommand.ExecuteAsync(null).GetAwaiter().GetResult();

    public void DeleteAffiliation() => View.DeleteAffiliationCommand.ExecuteAsync(null).GetAwaiter().GetResult();
}

// People, affiliations and manuscripts for the rule tests: three people
// (Avery is me) and three affiliations; the first manuscript names Avery
// and Jordan, Avery at the Lab and the Institute, Jordan at the Lab; the
// second names Avery at the Lab. Casey and the Annex are used by nothing.
internal static class AuthorBooks
{
    public static MemorySession Library(out AuthorLibraryData library)
    {
        library = new AuthorLibraryData();
        var avery = new AuthorRecord { GivenName = "Avery", FamilyName = "Example", IsMe = true, Orcid = "0000-0002-1825-0097", Notes = "Lead." };
        var jordan = new AuthorRecord { GivenName = "Jordan", FamilyName = "Sample" };
        var casey = new AuthorRecord { GivenName = "Casey", FamilyName = "Unused" };
        library.Authors.AddRange([jordan, casey, avery]);
        var lab = new AffiliationRecord { Institution = "Example University", Department = "Psychology", City = "Exampleton" };
        var institute = new AffiliationRecord { Institution = "Fictional Institute", Country = "Exampleland" };
        var annex = new AffiliationRecord { Institution = "Annex College" };
        library.Affiliations.AddRange([lab, institute, annex]);
        Manuscript first = Papers.Paper("Both of them");
        first.Authors.Add(new ManuscriptAuthor { AuthorId = avery.Id, AffiliationIds = [lab.Id, institute.Id], IsCorrespondingAuthor = true });
        first.Authors.Add(new ManuscriptAuthor { AuthorId = jordan.Id, AffiliationIds = [lab.Id] });
        Manuscript second = Papers.Paper("Avery alone");
        second.Authors.Add(new ManuscriptAuthor { AuthorId = avery.Id, AffiliationIds = [lab.Id] });
        return new MemorySession([first, second], Papers.Today, authorLibrary: library);
    }
}

// The view's states in the harness's target catalog (TargetSurfaceCatalog,
// "Page/Library/AuthorsAffiliations" and its "/Detail"): the Library page of
// the app's shell over the session, its Authors & Affiliations view shown,
// with no panel open, with the first person open, or with the first
// affiliation open. Call on the interface thread.
internal static class AuthorsSurfaces
{
    public static LibraryView Lists(ILibrarySession session) => View(Visit(session));

    public static LibraryView Person(ILibrarySession session)
    {
        LibraryViewModel page = Visit(session);
        page.Authors.SelectedAuthor = page.Authors.Authors.FirstOrDefault();
        page.Authors.EditAuthorCommand.Execute(null);
        return View(page);
    }

    public static LibraryView Place(ILibrarySession session)
    {
        LibraryViewModel page = Visit(session);
        page.Authors.SelectedTabIndex = AuthorsAffiliationsViewModel.AffiliationsTab;
        page.Authors.SelectedAffiliation = page.Authors.Affiliations.FirstOrDefault();
        page.Authors.EditAffiliationCommand.Execute(null);
        return View(page);
    }

    private static LibraryViewModel Visit(ILibrarySession session)
    {
        LibraryViewModel page = LibrarySurfaces.Visit(session);
        page.SelectedViewIndex = LibraryViewModel.AuthorsView;
        Dispatcher.UIThread.RunJobs();
        return page;
    }

    private static LibraryView View(LibraryViewModel page) => new() { DataContext = page };
}
