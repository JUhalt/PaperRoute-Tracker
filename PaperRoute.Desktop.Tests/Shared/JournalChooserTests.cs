using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Shared;

namespace PaperRoute.Desktop.Tests.Shared;

// The Journal Library chooser (build 9's design J1; target map rows 72 and
// 73) over a working copy, as any page gives it one: today's list order and
// search (JournalPickerForm.vb:194-260, with an ISSN), its empty states, the
// inline Add a journal with today's checks (JournalEditForm.vb:1073-1144),
// the delta an added journal joins, and the host's line that turns writing
// off. No window: the view's keys are JournalChooserViewTests'.
[TestClass]
public sealed class JournalChooserTests
{
    // Favourites first, then the watch list, then by name, each written as
    // today's list writes it (JournalRecord.DisplayName).
    [TestMethod]
    public void FavouritesAndWatchListComeFirst()
    {
        (_, JournalChooserViewModel chooser, _) = Over(
            Journal("Zeta Letters", favourite: true),
            Journal("Beta Review", watch: true),
            Journal("alpha Reports"),
            Journal("Gamma Quarterly", favourite: true, watch: true));

        chooser.OpenCommand.Execute(null);

        CollectionAssert.AreEqual(
            new[] { "★ [Watch list] Gamma Quarterly", "★ Zeta Letters", "[Watch list] Beta Review", "alpha Reports" },
            chooser.Matches.Select(match => match.Name).ToArray());
        Assert.IsTrue(chooser.IsOpen);
        Assert.IsFalse(chooser.IsAdding);
        Assert.IsNull(chooser.SelectedMatch, "The chooser opened with a journal selected.");
        Assert.AreEqual(JournalChooserViewModel.SelectFirst, chooser.ChooseHint);
        Assert.IsFalse(chooser.ChooseCommand.CanExecute(null), "Choose was on with nothing selected.");
    }

    // The search finds a journal by its name or its publisher, as today, and
    // by an ISSN; nothing found says so.
    [TestMethod]
    public void SearchFindsByNamePublisherAndIssn()
    {
        (_, JournalChooserViewModel chooser, _) = Over(
            Journal("Journal of Tests", publisher: "Fictional Press"),
            Journal("Methods Letters", issns: ["1932-6203"]),
            Journal("Other Review"));
        chooser.OpenCommand.Execute(null);

        chooser.SearchText = "tests";
        string[] byName = Names(chooser);
        chooser.SearchText = "fictional";
        string[] byPublisher = Names(chooser);
        chooser.SearchText = "1932";
        string[] byIssn = Names(chooser);
        chooser.SearchText = "nothing like it";

        CollectionAssert.AreEqual(new[] { "Journal of Tests" }, byName);
        CollectionAssert.AreEqual(new[] { "Journal of Tests" }, byPublisher);
        CollectionAssert.AreEqual(new[] { "Methods Letters" }, byIssn);
        Assert.IsEmpty(chooser.Matches);
        Assert.AreEqual(JournalChooserViewModel.NoMatchLine, chooser.ListLine);
        Assert.AreEqual("Journal of Tests, Fictional Press", new JournalChoice(Guid.Empty, "Journal of Tests", "Fictional Press").AccessibleName);
    }

    // Choosing writes what the host says and closes the chooser; Closed is
    // raised, so the view gives the keyboard back to the field's button.
    [TestMethod]
    public void ChoosingWritesTheJournalAndCloses()
    {
        JournalRecord tests = Journal("Journal of Tests");
        (WorkingCopy copy, JournalChooserViewModel chooser, List<JournalRecord> chosen) = Over(tests, Journal("Other Review"));
        int closed = 0;
        chooser.Closed += (_, _) => closed++;
        chooser.OpenCommand.Execute(null);

        chooser.SelectedMatch = chooser.Matches.Single(match => match.Id == tests.Id);
        Assert.IsTrue(chooser.ChooseCommand.CanExecute(null));
        chooser.ChooseCommand.Execute(null);

        Assert.AreEqual(tests.Id, chosen.Single().Id);
        Assert.IsFalse(chooser.IsOpen);
        Assert.AreEqual(1, closed);
        Assert.AreEqual("Journal of Tests", copy.Working.TargetJournal);
        Assert.AreEqual(tests.Id, copy.Working.TargetJournalId);
    }

    // Add a journal stops on today's checks, in today's order, one at a
    // time under its field, with the keyboard sent there; nothing joins the
    // delta until every check passes.
    [TestMethod]
    public void AddAJournalNeedsANameAndAValidIssn()
    {
        (WorkingCopy copy, JournalChooserViewModel chooser, List<JournalRecord> chosen) = Over(Journal("Journal of Tests"));
        var focused = new List<string>();
        chooser.ProblemFocusRequested += (_, problem) => focused.Add(problem.Field);
        chooser.OpenCommand.Execute(null);
        chooser.StartAddingCommand.Execute(null);

        chooser.NewName = "   ";
        chooser.AddCommand.Execute(null);
        string name = chooser.NameProblem;
        chooser.NewName = "A New Review";
        chooser.NewIssns = "1932-6203, 1234-5678";
        chooser.AddCommand.Execute(null);
        string issn = chooser.IssnsProblem;
        chooser.NewIssns = "0028-0836 1932-6203 0036-8075 1476-4687 0092-8674";
        chooser.AddCommand.Execute(null);
        string many = chooser.IssnsProblem;
        chooser.NewIssns = "19326203";
        chooser.NewPortal = "ftp://example.org/submit";
        chooser.AddCommand.Execute(null);
        string portal = chooser.PortalProblem;
        (bool nameShown, bool issnShown, bool portalShown) = (chooser.HasNameProblem, chooser.HasIssnsProblem, chooser.HasPortalProblem);

        Assert.AreEqual(JournalChooserViewModel.NameRequired, name);
        Assert.AreEqual("\"1234-5678\" isn't a valid ISSN. An ISSN has eight characters, such as 1932-6203, and the last one can be X.", issn);
        Assert.AreEqual("A journal can have at most 4 ISSNs.", many);
        Assert.AreEqual(JournalChooserViewModel.PortalInvalid, portal);
        Assert.AreEqual((false, false, true), (nameShown, issnShown, portalShown), "Only the problem found shows.");
        CollectionAssert.AreEqual(
            new[] { JournalChooserViewModel.NameField, JournalChooserViewModel.IssnsField, JournalChooserViewModel.IssnsField, JournalChooserViewModel.PortalField },
            focused);
        Assert.IsTrue(copy.Delta.IsEmpty, "A journal that failed a check joined the delta.");
        Assert.IsEmpty(chosen);
        Assert.IsTrue(chooser.IsAdding, "A check that failed closed the form.");
    }

    // A journal that passes joins the delta and the library the page reads,
    // its fields trimmed and its ISSNs written as the core writes them, and
    // is chosen at once; the chooser closes.
    [TestMethod]
    public void AnAddedJournalJoinsTheDeltaAndIsChosen()
    {
        (WorkingCopy copy, JournalChooserViewModel chooser, List<JournalRecord> chosen) = Over(Journal("Journal of Tests"));
        chooser.OpenCommand.Execute(null);
        chooser.SearchText = "  A New Review ";
        chooser.StartAddingCommand.Execute(null);
        string named = chooser.NewName;

        chooser.NewIssns = "19326203";
        chooser.NewPortal = " https://example.org/submit ";
        chooser.AddCommand.Execute(null);

        Assert.AreEqual("A New Review", named, "The form did not take its name from the search.");
        JournalRecord added = copy.Delta.Journals.Single();
        Assert.AreEqual(("A New Review", "1932-6203", "https://example.org/submit"), (added.Name, added.Issns.Single(), added.SubmissionPortalUrl));
        Assert.AreNotEqual(Guid.Empty, added.Id);
        Assert.IsTrue(copy.Library.Journals.Any(journal => journal.Id == added.Id), "The library the page reads lacks the journal added.");
        Assert.AreSame(added, chosen.Single());
        Assert.AreEqual(added.Id, copy.Working.TargetJournalId);
        Assert.IsFalse(chooser.IsOpen);
        Assert.IsTrue(copy.HasUnsavedChanges());
    }

    // An empty Journal Library opens at the form, under today's empty line,
    // where today's window opened Manage Journals (ManuscriptLinksForm.vb:
    // 628-633); its Cancel closes the chooser. Over a library with journals,
    // the form's Cancel goes back to the list.
    [TestMethod]
    public void AnEmptyLibraryOpensAtTheForm()
    {
        (_, JournalChooserViewModel empty, _) = Over();
        (_, JournalChooserViewModel full, _) = Over(Journal("Journal of Tests"));

        empty.OpenCommand.Execute(null);
        (bool adding, bool isEmpty, string line) = (empty.IsAdding, empty.IsLibraryEmpty, empty.ListLine);
        empty.CancelAddingCommand.Execute(null);
        full.OpenCommand.Execute(null);
        full.StartAddingCommand.Execute(null);
        full.CancelAddingCommand.Execute(null);

        Assert.AreEqual((true, true, JournalChooserViewModel.EmptyLibraryLine), (adding, isEmpty, line));
        Assert.IsFalse(empty.IsOpen, "Cancel over an empty library left the chooser open.");
        Assert.AreEqual((true, false), (full.IsOpen, full.IsAdding));
        Assert.AreEqual(string.Empty, full.ListLine);
    }

    // While the host says why writing is off, Open, Choose and Add are off
    // and say why, and refuse when run anyway.
    [TestMethod]
    public void TheHostsLineTurnsEveryWriteOff()
    {
        string why = string.Empty;
        JournalRecord tests = Journal("Journal of Tests");
        var copy = Loaded(tests);
        var chosen = new List<JournalRecord>();
        JournalChooserViewModel chooser = JournalChooserViewModel.Over(copy, () => why, journal =>
        {
            chosen.Add(journal);
            return copy.ChooseTargetJournal(journal);
        });
        chooser.OpenCommand.Execute(null);
        chooser.SelectedMatch = chooser.Matches.Single();

        why = "Writing is off here.";
        chooser.Refresh();
        (bool open, bool choose, bool add, bool startAdding) = (chooser.OpenCommand.CanExecute(null), chooser.ChooseCommand.CanExecute(null), chooser.AddCommand.CanExecute(null), chooser.StartAddingCommand.CanExecute(null));
        chooser.ChooseCommand.Execute(null);
        chooser.IsAdding = true;
        chooser.NewName = "Refused Review";
        chooser.AddCommand.Execute(null);
        chooser.CloseCommand.Execute(null);
        chooser.OpenCommand.Execute(null);

        Assert.AreEqual((false, false, false, false), (open, choose, add, startAdding));
        Assert.AreEqual(("Writing is off here.", "Writing is off here.", false), (chooser.WhyOff, chooser.ChooseHint, chooser.MayWrite));
        Assert.IsEmpty(chosen, "A choice was written while writing was off.");
        Assert.IsTrue(copy.Delta.IsEmpty, "A journal was added while writing was off.");
        Assert.IsFalse(chooser.IsOpen, "The chooser opened while writing was off.");
    }

    // A load, a discard or a save of the working copy closes the chooser, as
    // every editor of the page (the design's rule 2); a journal added and
    // then discarded is no longer listed.
    [TestMethod]
    public void ALoadOrADiscardClosesTheChooser()
    {
        (WorkingCopy copy, JournalChooserViewModel chooser, _) = Over(Journal("Journal of Tests"));
        chooser.OpenCommand.Execute(null);
        chooser.StartAddingCommand.Execute(null);
        chooser.NewName = "Held Review";
        chooser.AddCommand.Execute(null);
        chooser.OpenCommand.Execute(null);
        int listed = chooser.Matches.Count;

        Assert.IsTrue(copy.Discard(copy.Original!, Library(Journal("Journal of Tests"))));
        (bool afterDiscard, int listedAfter) = (chooser.IsOpen, chooser.Matches.Count);
        chooser.OpenCommand.Execute(null);
        copy.Load(copy.Original!, Library(Journal("Journal of Tests")));

        Assert.AreEqual(2, listed);
        Assert.AreEqual((false, 1), (afterDiscard, listedAfter));
        Assert.IsFalse(chooser.IsOpen, "A load left the chooser open.");
    }

    private static (WorkingCopy Copy, JournalChooserViewModel Chooser, List<JournalRecord> Chosen) Over(params JournalRecord[] journals)
    {
        WorkingCopy copy = Loaded(journals);
        var chosen = new List<JournalRecord>();
        JournalChooserViewModel chooser = JournalChooserViewModel.Over(copy, () => string.Empty, journal =>
        {
            chosen.Add(journal);
            return copy.ChooseTargetJournal(journal);
        });
        return (copy, chooser, chosen);
    }

    private static WorkingCopy Loaded(params JournalRecord[] journals)
    {
        var copy = new WorkingCopy();
        copy.Load(Papers.Paper("A Study of Tests"), Library(journals));
        return copy;
    }

    private static AuthorLibraryData Library(params JournalRecord[] journals)
    {
        var library = new AuthorLibraryData();
        library.Journals.AddRange(journals);
        return library;
    }

    private static string[] Names(JournalChooserViewModel chooser) => [.. chooser.Matches.Select(match => match.Name)];

    internal static JournalRecord Journal(string name, string publisher = "", bool favourite = false, bool watch = false, string[]? issns = null) => new()
    {
        Name = name,
        Publisher = publisher,
        IsFavorite = favourite,
        IsShortlisted = watch,
        Issns = [.. issns ?? []],
    };
}
