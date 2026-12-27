using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Journals;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shared;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Journals;

// The Journals page's view model (#431) over a library held in memory: the
// list, the search, the panel's fields, Save's checks and what it writes,
// Cancel, Delete, the links, the leave guard, and what a library that
// cannot be written now does to each.
[TestClass]
public sealed class JournalsViewModelTests : StorageCheckedTests
{
    // The list as today's: favourites, then the watch list, then by name;
    // the count, and nothing selected as the visit begins.
    [TestMethod]
    public void TheListBeginsWithFavouritesThenTheWatchListThenByName()
    {
        var harness = new JournalsHarness(JournalBooks.Library(out _).Writable());

        CollectionAssert.AreEqual(new[] { "★ Beta Journal", "[Watch list] Alpha Review", "Delta Letters", "Gamma Quarterly" }, harness.Names);
        Assert.AreEqual("4 reusable journals.", harness.Page.CountLine);
        Assert.IsNull(harness.Page.SelectedRow);
        Assert.IsFalse(harness.Page.IsDetailOpen);
        Assert.AreEqual(JournalsViewModel.NothingSelected, harness.Page.NothingLine);
        Assert.AreEqual(string.Empty, harness.Page.WhyNotLine);
        Assert.AreEqual("Journals", harness.Page.Title);
    }

    // An empty library: today's hint over the list and in the panel.
    [TestMethod]
    public void AnEmptyLibrarySaysHowToAddAJournal()
    {
        var harness = new JournalsHarness(new MemorySession([], Papers.Today, authorLibrary: new AuthorLibraryData()).Writable());

        Assert.IsEmpty(harness.Page.Rows);
        Assert.AreEqual(JournalsViewModel.EmptyHint, harness.Page.ListLine);
        Assert.AreEqual(JournalsViewModel.NothingInLibrary, harness.Page.NothingLine);
        Assert.AreEqual("0 reusable journals.", harness.Page.CountLine);
    }

    // The search finds by name, publisher or ISSN, and says when nothing
    // matches; the list and the Overview's chooser agree on the order.
    [TestMethod]
    public void TheSearchFindsAsTheChooserDoes()
    {
        var harness = new JournalsHarness(JournalBooks.Library(out AuthorLibraryData library).Writable());

        harness.Page.SearchText = "press";
        CollectionAssert.AreEqual(new[] { "[Watch list] Alpha Review", "Delta Letters" }, harness.Names);
        harness.Page.SearchText = "1932-6203";
        CollectionAssert.AreEqual(new[] { "★ Beta Journal" }, harness.Names);
        harness.Page.SearchText = "nothing like it";
        Assert.IsEmpty(harness.Page.Rows);
        Assert.AreEqual(JournalsViewModel.NoMatch, harness.Page.ListLine);

        var copy = new ManuscriptWorkingCopyStandIn(library);
        CollectionAssert.AreEqual(
            JournalRules.Ordered(library.Journals).Select(journal => journal.Id).ToList(),
            copy.ChooserOrder(),
            "The chooser lists the library in the page's order.");
    }

    // Selecting a journal shows its fields in the panel, with the usage line.
    [TestMethod]
    public void SelectingAJournalShowsItsFields()
    {
        var harness = new JournalsHarness(JournalBooks.Library(out _).Writable());

        harness.Select("Beta Journal");

        Assert.IsTrue(harness.Page.IsDetailOpen);
        Assert.AreEqual(JournalsViewModel.EditHeading, harness.Page.DetailHeading);
        Assert.AreEqual("Beta Journal", harness.Page.Editor.Name);
        Assert.AreEqual("Beta Society", harness.Page.Editor.Publisher);
        Assert.AreEqual("1932-6203", harness.Page.Editor.Issns);
        Assert.IsTrue(harness.Page.Editor.IsFavorite);
        Assert.IsFalse(harness.Page.Editor.IsEdited);
        StringAssert.StartsWith(harness.Page.UsageLine, "Target of 1 manuscript · ");
    }

    // Save's checks, in today's order and words; the first stops it under
    // its field, and nothing is saved.
    [TestMethod]
    [DataRow("", "", "", "", JournalRules.NameField, "Enter a journal name.", DisplayName = "no name")]
    [DataRow("A", "1234-5678", "", "", JournalRules.IssnsField, "\"1234-5678\" isn't a valid ISSN. An ISSN has eight characters, such as 1932-6203, and the last one can be X.", DisplayName = "a bad ISSN")]
    [DataRow("A", "1932-6203, 0028-0836, 1095-9203, 0036-8075, 1476-4687", "", "", JournalRules.IssnsField, "A journal can have at most 4 ISSNs.", DisplayName = "five ISSNs")]
    [DataRow("A", "", "ftp://x", "ftp://y", JournalRules.HomepageField, "Journal homepage must be a valid http:// or https:// address.", DisplayName = "a bad homepage first")]
    [DataRow("A", "", "", "portal", JournalRules.PortalField, "Submission portal must be a valid http:// or https:// address.", DisplayName = "a bad portal")]
    public void SaveStopsOnTheFirstProblem(string name, string issns, string homepage, string portal, string field, string message)
    {
        MemorySession session = JournalBooks.Library(out _).Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new JournalsHarness(session);
        string? focused = null;
        harness.Page.ProblemShown += (_, shown) => focused = shown;

        harness.Page.AddCommand.Execute(null);
        harness.Page.Editor.Name = name;
        harness.Page.Editor.Issns = issns;
        harness.Page.Editor.HomepageUrl = homepage;
        harness.Page.Editor.SubmissionPortalUrl = portal;
        harness.Save();

        Assert.AreEqual(field, focused);
        Assert.AreEqual(message, harness.Page.Editor.Problem?.Message);
        Assert.AreEqual(0, session.AuthorLibrarySavesAsked);
        Assert.HasCount(4, session.AuthorLibrary!.Journals);
    }

    // The other three links are checked after the portal, in today's order.
    [TestMethod]
    public void TheLinksAreCheckedInTodaysOrder()
    {
        var fields = new JournalFields { Name = "A", AimsScopeUrl = "x", AuthorInstructionsUrl = "y", EditorialBoardUrl = "z" };
        Assert.AreEqual("Aims and scope must be a valid http:// or https:// address.", JournalRules.Check(fields)?.Message);
        Assert.AreEqual("Author instructions must be a valid http:// or https:// address.", JournalRules.Check(fields with { AimsScopeUrl = "" })?.Message);
        Assert.AreEqual("Editorial board must be a valid http:// or https:// address.", JournalRules.Check(fields with { AimsScopeUrl = "", AuthorInstructionsUrl = "" })?.Message);
        Assert.IsNull(JournalRules.Check(new JournalFields { Name = "A", HomepageUrl = " https://a.example " }));
    }

    // Add: a new record with every field trimmed goes into the library, the
    // library is saved once, and the new journal is selected, unedited.
    [TestMethod]
    public void AddingAJournalSavesItAndSelectsIt()
    {
        MemorySession session = JournalBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new JournalsHarness(session);

        harness.Page.AddCommand.Execute(null);
        Assert.AreEqual(JournalsViewModel.AddHeading, harness.Page.DetailHeading);
        harness.Page.Editor.Name = "  Epsilon Methods ";
        harness.Page.Editor.Publisher = " Epsilon Press";
        harness.Page.Editor.Issns = "0028-0836";
        harness.Page.Editor.HomepageUrl = " https://epsilon.example ";
        harness.Page.Editor.SubmissionPortalUrl = "https://epsilon.example/submit";
        harness.Page.Editor.AimsScopeUrl = "https://epsilon.example/aims";
        harness.Page.Editor.AuthorInstructionsUrl = "https://epsilon.example/guide";
        harness.Page.Editor.EditorialBoardUrl = "https://epsilon.example/board";
        harness.Page.Editor.IsWatchList = true;
        harness.Page.Editor.Notes = " Fast decisions. ";
        Assert.IsTrue(harness.Page.Editor.IsEdited);
        Assert.IsFalse(harness.Page.IsListEnabled, "The list waits while the panel holds edits.");
        harness.Save();

        Assert.AreEqual(1, session.AuthorLibrarySavesAsked);
        JournalRecord added = library.Journals.Single(journal => journal.Name == "Epsilon Methods");
        Assert.AreEqual("Epsilon Press", added.Publisher);
        CollectionAssert.AreEqual(new[] { "0028-0836" }, added.Issns);
        Assert.AreEqual("https://epsilon.example", added.HomepageUrl);
        Assert.AreEqual("https://epsilon.example/submit", added.SubmissionPortalUrl);
        Assert.AreEqual("https://epsilon.example/aims", added.AimsScopeUrl);
        Assert.AreEqual("https://epsilon.example/guide", added.AuthorInstructionsUrl);
        Assert.AreEqual("https://epsilon.example/board", added.EditorialBoardUrl);
        Assert.IsTrue(added.IsShortlisted);
        Assert.IsFalse(added.IsFavorite);
        Assert.AreEqual("Fast decisions.", added.Notes);
        Assert.AreEqual(added.Id, harness.Page.SelectedRow?.Id);
        Assert.IsFalse(harness.Page.IsAdding);
        Assert.IsFalse(harness.Page.Editor.IsEdited);
        Assert.AreEqual("5 reusable journals.", harness.Page.CountLine);
        Assert.HasCount(1, harness.Notices.Notices);
        StringAssert.StartsWith(harness.Notices.Notices[0], "Saved locally - ");
    }

    // A name the library already holds is no problem, as in today's Edit
    // journal and in the Overview's chooser.
    [TestMethod]
    public void ANameTheLibraryHoldsMayBeAddedAgainAsTheChooserAllows()
    {
        MemorySession session = JournalBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new JournalsHarness(session);

        harness.Page.AddCommand.Execute(null);
        harness.Page.Editor.Name = "Beta Journal";
        harness.Save();

        Assert.AreEqual(2, library.Journals.Count(journal => journal.Name == "Beta Journal"));
        Assert.IsNull(JournalRules.Check(new JournalFields { Name = "Beta Journal" }));
    }

    // Edit keeps what the panel does not show; new ISSNs drop the indexes' ids.
    [TestMethod]
    public void EditingKeepsWhatThePanelDoesNotShow()
    {
        MemorySession session = JournalBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        JournalRecord beta = library.Journals[3];
        beta.OpenAlexId = "S123";
        beta.DoajId = "D456";
        beta.ReadinessChecklistTemplate.Add(new JournalChecklistTemplateItem { Title = "Cover letter" });
        var harness = new JournalsHarness(session);

        harness.Select("Beta Journal");
        harness.Page.Editor.Publisher = "Beta Society Press";
        harness.Save();

        JournalRecord saved = library.Journals.Single(journal => journal.Id == beta.Id);
        Assert.AreEqual("Beta Society Press", saved.Publisher);
        Assert.AreEqual("S123", saved.OpenAlexId, "Same ISSNs: the ids stay.");
        Assert.HasCount(1, saved.ReadinessChecklistTemplate);
        Assert.AreEqual(3, library.Journals.IndexOf(saved), "The record keeps its place.");

        harness.Page.Editor.Issns = "0028-0836";
        harness.Save();
        saved = library.Journals.Single(journal => journal.Id == beta.Id);
        Assert.AreEqual(string.Empty, saved.OpenAlexId);
        Assert.AreEqual(string.Empty, saved.DoajId);
        Assert.AreEqual(1, library.Authors.Count, "The people are left as they were.");
    }

    // Cancel drops the edits; on a new journal it closes the panel.
    [TestMethod]
    public void CancelDropsTheEdits()
    {
        MemorySession session = JournalBooks.Library(out _).Writable();
        var harness = new JournalsHarness(session);

        harness.Select("Delta Letters");
        harness.Page.Editor.Name = "Changed";
        harness.Page.CancelCommand.Execute(null);
        Assert.AreEqual("Delta Letters", harness.Page.Editor.Name);
        Assert.IsFalse(harness.Page.Editor.IsEdited);

        harness.Page.AddCommand.Execute(null);
        harness.Page.Editor.Name = "New";
        harness.Page.CancelCommand.Execute(null);
        Assert.IsFalse(harness.Page.IsAdding);
        Assert.AreEqual(0, session.AuthorLibrarySavesAsked);
    }

    // A save refused or failed takes the change back and keeps the edits;
    // a failure says so in the save's line.
    [TestMethod]
    [DataRow(false, DisplayName = "refused")]
    [DataRow(true, DisplayName = "failed")]
    public void ASaveThatDidNotGoThroughTakesTheChangeBack(bool failed)
    {
        MemorySession session = JournalBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = failed ? SaveOutcome.Failed("The disk is full.") : SaveOutcome.Refused;
        var harness = new JournalsHarness(session);

        harness.Select("Delta Letters");
        harness.Page.Editor.Name = "Delta Letters Renamed";
        harness.Save();
        harness.Page.AddCommand.CanExecute(null);

        Assert.AreEqual("Delta Letters", library.Journals[0].Name);
        Assert.AreEqual("Delta Letters Renamed", harness.Page.Editor.Name, "The panel keeps what was typed.");
        Assert.IsTrue(harness.Page.Editor.IsEdited);
        CollectionAssert.AreEqual(failed ? new[] { "PaperRoute could not save your data: The disk is full." } : Array.Empty<string>(), harness.Notices.Notices);

        harness.Page.CancelCommand.Execute(null);
        harness.Page.AddCommand.Execute(null);
        harness.Page.Editor.Name = "Never Kept";
        harness.Save();
        Assert.HasCount(4, library.Journals);
    }

    // Delete: No (the default) keeps the journal; Yes deletes it and saves.
    [TestMethod]
    public void DeleteAsksFirstAndSavesOnYes()
    {
        MemorySession session = JournalBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new JournalsHarness(session);

        harness.Select("Delta Letters");
        harness.Delete();
        Assert.HasCount(1, harness.Notices.Asked);
        WindowQuestion asked = harness.Notices.Asked[0];
        Assert.AreEqual("Delete Journal", asked.Caption);
        Assert.AreEqual("Delete the reusable journal 'Delta Letters'?", asked.Text);
        Assert.AreEqual(1, asked.DefaultChoice, "No is the default.");
        Assert.HasCount(4, library.Journals);
        Assert.AreEqual(0, session.AuthorLibrarySavesAsked);

        harness.Notices.Answer = 0;
        harness.Delete();
        Assert.HasCount(3, library.Journals);
        Assert.IsFalse(library.Journals.Any(journal => journal.Name == "Delta Letters"));
        Assert.AreEqual(1, session.AuthorLibrarySavesAsked);
        Assert.IsNull(harness.Page.SelectedRow);
        Assert.AreEqual("3 reusable journals.", harness.Page.CountLine);
    }

    // A journal a manuscript targets, or a submission went to, is not
    // deleted; the line says why, and nothing is asked.
    [TestMethod]
    [DataRow("Beta Journal", DisplayName = "a target")]
    [DataRow("Gamma Quarterly", DisplayName = "a submission's")]
    public void AJournalInUseIsNotDeleted(string name)
    {
        MemorySession session = JournalBooks.Library(out AuthorLibraryData library).Writable();
        var harness = new JournalsHarness(session);
        harness.Notices.Answer = 0;

        harness.Select(name);
        harness.Delete();

        CollectionAssert.AreEqual(new[] { JournalsViewModel.InUseText }, harness.Notices.Notices);
        Assert.IsEmpty(harness.Notices.Asked);
        Assert.HasCount(4, library.Journals);
    }

    // A delete whose save did not go through puts the journal back in place.
    [TestMethod]
    public void ADeleteThatWasNotSavedPutsTheJournalBack()
    {
        MemorySession session = JournalBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Failed("No room.");
        var harness = new JournalsHarness(session);
        harness.Notices.Answer = 0;

        harness.Select("Delta Letters");
        harness.Delete();

        Assert.AreEqual("Delta Letters", library.Journals[0].Name);
        Assert.HasCount(4, library.Journals);
        Assert.AreEqual("Delta Letters", harness.Page.SelectedRow?.Text);
    }

    // Leaving with unsaved edits is refused and offers Save and Discard;
    // Discard drops them and withdraws the notice.
    [TestMethod]
    public void LeavingWithUnsavedEditsAsksForSaveOrDiscard()
    {
        var harness = new JournalsHarness(JournalBooks.Library(out _).Writable());

        Assert.IsTrue(harness.Page.CanLeaveAsync().AsTask().GetAwaiter().GetResult());
        harness.Select("Alpha Review");
        harness.Page.Editor.Notes = "Unsaved";
        Assert.IsFalse(harness.Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult());
        Assert.AreSame(harness.Page, harness.Navigator.CurrentPage);
        Assert.HasCount(1, harness.Notices.Shown);
        Assert.AreEqual(JournalsViewModel.UnsavedNotice, harness.Notices.Shown[0].Text);
        CollectionAssert.AreEqual(new[] { "Save", "Discard" }, harness.Notices.Shown[0].Actions.Select(action => action.Label).ToList());

        harness.Notices.Shown[0].Actions[1].Command.Execute(null);
        Assert.IsFalse(harness.Page.Editor.IsEdited);
        CollectionAssert.Contains(harness.Notices.Withdrawn, JournalsViewModel.UnsavedNoticeKey);
        Assert.IsTrue(harness.Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult());
    }

    // Ctrl+S: the page is a saving page, and its Save is Save's.
    [TestMethod]
    public void TheWindowsSaveKeySavesTheJournal()
    {
        MemorySession session = JournalBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new JournalsHarness(session);
        var saving = (ISavingPage)harness.Page;

        Assert.IsFalse(saving.CanSave, "Nothing is open to save.");
        harness.Select("Gamma Quarterly");
        Assert.IsTrue(saving.CanSave);
        harness.Page.Editor.Publisher = "Gamma House";
        saving.SaveAsync().GetAwaiter().GetResult();

        Assert.AreEqual("Gamma House", library.Journals[2].Publisher);
    }

    // The links open the saved address through the window's launcher; one
    // missing is off with today's words; one the system refuses says so.
    [TestMethod]
    public void TheLinksOpenThroughTheLauncher()
    {
        MemorySession session = JournalBooks.Library(out AuthorLibraryData library).Writable();
        library.Journals[1].HomepageUrl = "https://alpha.example";
        var harness = new JournalsHarness(session);

        harness.Select("Alpha Review");
        Assert.IsTrue(harness.Page.OpenHomepageCommand.CanExecute(null));
        Assert.IsFalse(harness.Page.OpenPortalCommand.CanExecute(null));
        Assert.AreEqual(JournalsViewModel.NoPortal, harness.Page.PortalReason);
        harness.Page.OpenHomepageCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        CollectionAssert.AreEqual(new[] { new Uri("https://alpha.example") }, harness.Launcher.Opened);
        Assert.AreEqual(string.Empty, harness.Page.LinkMessage);

        harness.Launcher.Answer = false;
        harness.Page.OpenHomepageCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Assert.AreEqual(JournalsViewModel.CouldNotOpenLink, harness.Page.LinkMessage);

        harness.Select("Delta Letters");
        Assert.AreEqual(JournalsViewModel.NoHomepage, harness.Page.HomepageReason);
    }

    // The facts card's other links: only those the journal has and that may
    // be opened, in the card's order; the sharing policy a search by ISSN
    // when DOAJ gave no record of its own; each opens the saved address
    // through the launcher, and one the system refuses says so. A refresh
    // keeps the same links, so the one with the keyboard stays.
    [TestMethod]
    public void TheJournalsOtherLinksShowOnlyWhenItHasThem()
    {
        MemorySession session = JournalBooks.Library(out AuthorLibraryData library).Writable();
        JournalRecord beta = library.Journals[3];
        beta.AimsScopeUrl = " https://beta.example/aims ";
        beta.AuthorInstructionsUrl = "file:///c:/authors.html";
        beta.EditorialBoardUrl = "https://beta.example/board";
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new JournalsHarness(session);
        Assert.IsFalse(harness.Page.HasMoreLinks, "No journal is selected.");

        harness.Select("Beta Journal");
        Assert.IsTrue(harness.Page.HasMoreLinks);
        CollectionAssert.AreEqual(
            new[] { "Open aims and scope", "Open editorial board", "Open sharing policy (Open Policy Finder)" },
            harness.Page.MoreLinks.Select(link => link.Text).ToArray());
        Assert.AreEqual(JournalFactCatalog.SharingSearchBase + "1932-6203", harness.Page.MoreLinks[2].Address);
        harness.Page.MoreLinks[0].OpenCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        CollectionAssert.AreEqual(new[] { new Uri("https://beta.example/aims") }, harness.Launcher.Opened);
        Assert.AreEqual(string.Empty, harness.Page.LinkMessage);

        IReadOnlyList<JournalLink> shown = harness.Page.MoreLinks;
        harness.Page.Editor.Notes = "Typed.";
        Assert.AreSame(shown, harness.Page.MoreLinks, "Typing in the panel built the links anew.");
        harness.Launcher.Answer = false;
        harness.Page.MoreLinks[1].OpenCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Assert.AreEqual(JournalsViewModel.CouldNotOpenLink, harness.Page.LinkMessage);

        harness.Page.Editor.AimsScopeUrl = "https://beta.example/scope";
        harness.Page.Editor.AuthorInstructionsUrl = string.Empty;
        harness.Save();
        Assert.AreEqual("https://beta.example/scope", harness.Page.MoreLinks[0].Address, "A saved address is the one that opens.");

        harness.Select("Delta Letters");
        Assert.IsFalse(harness.Page.HasMoreLinks, "This journal has none.");
        harness.Select("Beta Journal");
        harness.Page.AddCommand.Execute(null);
        Assert.IsFalse(harness.Page.HasMoreLinks, "A journal being added has none yet.");
    }

    // A library that cannot be saved: every field read-only, Add, Save and
    // Delete off, and the line says why, for a snapshot (and for a person's
    // own library until 1.1.0-preview.1, which saves since).
    [TestMethod]
    [DataRow(LibraryKind.Snapshot, LibraryWrites.ReadOnlyLine, DisplayName = "a snapshot")]
    public void ALibraryThatCannotBeSavedOnlyShowsItsJournals(LibraryKind kind, string line)
    {
        MemorySession session = JournalBooks.Library(out _).Writable(false);
        session.Kind = kind;
        var harness = new JournalsHarness(session);

        harness.Select("Alpha Review");
        Assert.AreEqual(line, harness.Page.WhyNotLine);
        Assert.IsTrue(harness.Page.Editor.IsReadOnly);
        Assert.IsFalse(harness.Page.AddCommand.CanExecute(null));
        Assert.IsFalse(harness.Page.SaveJournalCommand.CanExecute(null));
        Assert.IsFalse(harness.Page.DeleteCommand.CanExecute(null));
        Assert.IsFalse(((ISavingPage)harness.Page).CanSave);
        Assert.HasCount(4, harness.Page.Rows, "The journals are still listed.");
        harness.Save();
        Assert.AreEqual(0, session.AuthorLibrarySavesAsked);
    }

    // While library work runs nothing is written and the line says so; the
    // list is read again when it ends.
    [TestMethod]
    public void WhileTheLibraryIsBusyNothingIsWritten()
    {
        MemorySession session = JournalBooks.Library(out AuthorLibraryData library).Writable();
        var harness = new JournalsHarness(session);
        harness.Select("Alpha Review");

        session.SetWorking(true);
        Assert.AreEqual(LibrarySaveReport.SavingText, harness.Page.WhyNotLine);
        Assert.IsFalse(harness.Page.SaveJournalCommand.CanExecute(null));
        Assert.IsFalse(harness.Page.AddCommand.CanExecute(null));
        library.Journals.Add(JournalBooks.Journal("Added Elsewhere"));
        session.RaiseChanged();
        Assert.HasCount(4, harness.Page.Rows, "Nothing is read while the library works.");

        session.SetWorking(false);
        Assert.HasCount(5, harness.Page.Rows);
        Assert.AreEqual("Alpha Review", harness.Page.Editor.Name, "The selection is kept.");
        Assert.IsTrue(harness.Page.SaveJournalCommand.CanExecute(null));
    }

    // An author library the load could not read is never written over.
    [TestMethod]
    public void AnUnreadableJournalLibraryCannotBeChanged()
    {
        var harness = new JournalsHarness(new MemorySession([], Papers.Today).Writable());

        Assert.AreEqual(JournalsViewModel.UnreadableLine, harness.Page.WhyNotLine);
        Assert.IsFalse(harness.Page.AddCommand.CanExecute(null));
        Assert.IsEmpty(harness.Page.Rows);
    }

    // The page listens to the library only while shown.
    [TestMethod]
    public void ALeftPageHoldsNoHandler()
    {
        MemorySession session = JournalBooks.Library(out _).Writable();
        var harness = new JournalsHarness(session);
        int shown = session.ChangedHandlers;

        Assert.IsTrue(harness.Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult());
        Assert.IsLessThan(shown, session.ChangedHandlers);
    }
}

// The Overview's chooser over a library, for the order the page shares.
internal sealed class ManuscriptWorkingCopyStandIn(AuthorLibraryData library)
{
    public List<Guid> ChooserOrder()
    {
        var copy = new PaperRoute.ViewModels.ManuscriptPage.WorkingCopy();
        copy.Load(new Manuscript { Title = "Any" }, library);
        JournalChooserViewModel chooser = JournalChooserViewModel.Over(copy, () => string.Empty, _ => false);
        chooser.OpenCommand.Execute(null);
        return [.. chooser.Matches.Select(match => match.Id)];
    }
}
