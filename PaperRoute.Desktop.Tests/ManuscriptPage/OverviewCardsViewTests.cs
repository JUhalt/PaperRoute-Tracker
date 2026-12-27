using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shared;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// Build 9's OVERVIEW cards in the window (#424; design O1-O4 and J1), shown
// by the app's own shell over the example library written to a folder of
// the test's own and read through the session (DiskLibrarySession): the
// example's values on each card, the Journal Library chooser by keyboard
// alone, an edit saved and read back from the disk, a journal added inline
// saved to the author file or dropped by Discard, the read-only snapshot,
// and pictures in Light and Dark.
[TestClass]
public sealed class OverviewCardsViewTests : StorageCheckedTests
{
    private const string OpenPsychology = "Fictional Open Psychology";
    private const string Methods = "Fictional Journal of Research Methods";
    private const string Preprint = "Example: open materials in developmental science, a survey";
    private const string Filed = "Example: a null result on priming and choice";
    private const string Revising = "Example: retrieval practice in an introductory statistics course";
    private const string Idea = "Example: pilot notes on reading fluency";

    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialOverviewCards-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Left for the system's temporary-file clean-up.
        }
        catch (UnauthorizedAccessException)
        {
            // Left for the system's temporary-file clean-up.
        }
    }

    // The example's values: the linked journal, its notes, the deadline
    // line outside and inside Revision, and the File Drawer card only on the
    // filed manuscript.
    [TestMethod]
    public void TheCardsShowTheExamplesValues()
    {
        using DiskLibrarySession session = OpenExample();

        string[] shown = Headless.Run(() =>
        {
            var seen = new List<string>();
            using (PageWindow window = PageWindow.Show(session, Find(session, Preprint).Id))
            {
                seen.Add(window.Part<TextBox>("TargetJournalBox").Text ?? string.Empty);
                seen.Add(window.Part<TextBlock>("LinkLine").Text ?? string.Empty);
                seen.Add(window.Part<TextBlock>("RevisionDeadline").Text ?? string.Empty);
                seen.Add(window.Part<TextBlock>("JournalNotesTitle").Text ?? string.Empty);
                seen.Add(window.Part<TextBlock>("JournalNotes").Text ?? string.Empty);
                seen.Add(Shown(window, "JournalNotesCard") + "|" + Shown(window, "FileDrawerCard") + "|" + Shown(window, "OpenHomepage") + "|" + Shown(window, "ChooserHost"));
            }

            using (PageWindow window = PageWindow.Show(session, Find(session, Revising).Id))
            {
                seen.Add(window.Part<TextBlock>("RevisionDeadline").Text ?? string.Empty);
            }

            using (PageWindow window = PageWindow.Show(session, Find(session, Filed).Id))
            {
                seen.Add(window.Part<TextBlock>("FiledOn").Text ?? string.Empty);
                seen.Add(window.Part<TextBox>("FileDrawerReasonBox").Text ?? string.Empty);
                seen.Add(window.Part<TextBlock>("LinkLine").Text ?? string.Empty);
                seen.Add(Shown(window, "FileDrawerCard") + "|" + Shown(window, "JournalNotesCard") + "|" + Shown(window, "ClearLink"));
            }

            return seen.ToArray();
        });

        CollectionAssert.AreEqual(
            new[]
            {
                OpenPsychology,
                "Linked to " + OpenPsychology + " in the Journal Library",
                OverviewSection.DeadlineOnlyInRevision,
                "Notes for " + OpenPsychology,
                "Fictional open-access journal.",
                "True|False|True|False",
                LargeLibraryFixture.Today.AddDays(10).ToString(OverviewSection.DateFormat, CultureInfo.CurrentCulture),
                LargeLibraryFixture.Today.AddDays(-60).ToString(OverviewSection.DateFormat, CultureInfo.CurrentCulture),
                "Three rejections; revisit with a larger sample.",
                OverviewSection.NotLinked,
                "True|False|False",
            },
            shown);
    }

    // The chooser by keyboard alone: Tab from the box to its button, Enter
    // opens the chooser on its search, typing filters, Down moves into the
    // list, Enter chooses and gives the keyboard back to the button; the
    // save key saves, and the disk holds the name and the link.
    [TestMethod]
    public void TheChooserWorksByKeyboardAlone()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Find(session, Idea);
        Guid methods = session.ReadAuthorLibrary().Journals.Single(journal => journal.Name == Methods).Id;

        string[] steps = Headless.Run(() =>
        {
            var seen = new List<string>();
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.Part<TextBox>("TargetJournalBox").Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Tab);
            seen.Add(window.FocusedId);
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            seen.Add(window.FocusedId + "|" + Shown(window, "ChooserHost"));
            Keyboard.Type(window.Window, "methods");
            Dispatcher.UIThread.RunJobs();
            seen.Add(string.Join(";", window.Part<ListBox>("JournalList").Items.OfType<JournalChoice>().Select(choice => choice.Name)));
            window.Press(Key.Down);
            seen.Add(window.Focused is ListBoxItem { DataContext: JournalChoice choice } ? choice.Name : window.FocusedId);
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            seen.Add(window.FocusedId + "|" + Shown(window, "ChooserHost"));
            seen.Add(window.Part<TextBox>("TargetJournalBox").Text ?? string.Empty);
            window.Press(Key.S, RawInputModifiers.Control);
            window.WaitForSave();
            return seen.ToArray();
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "Manuscript.ChooseJournal",
                "JournalChooser.Search|True",
                Methods,
                Methods,
                "Manuscript.ChooseJournal|False",
                Methods,
            },
            steps);
        Manuscript saved = ReadBack(paper.Id);
        Assert.AreEqual((Methods, (Guid?)methods), (saved.TargetJournal, saved.TargetJournalId));
    }

    // Esc closes the chooser, writes nothing, and gives the keyboard back.
    [TestMethod]
    public void EscClosesTheChooserAndWritesNothing()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Find(session, Idea);

        (string focused, bool open, bool unsaved) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.Part<Button>("ChooseFromLibrary").Focus(NavigationMethod.Tab);
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Keyboard.Type(window.Window, "open");
            window.Press(Key.Escape);
            Dispatcher.UIThread.RunJobs();
            return (window.FocusedId, Shown(window, "ChooserHost"), window.Page.HasUnsavedWork);
        });

        Assert.AreEqual(("Manuscript.ChooseJournal", false, false), (focused, open, unsaved));
    }

    // A journal added inline, by keyboard: Tab to "Add a journal", the form
    // takes the search's text, a bad ISSN stops Add and keeps the keyboard
    // on its field, Enter adds once it is mended; the save key writes the
    // journal to the author file and the link to the manuscript.
    [TestMethod]
    public void AJournalAddedInlineIsSavedOnDisk()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Find(session, Idea);
        int journalsBefore = ReadAuthors().Journals.Count;

        string[] steps = Headless.Run(() =>
        {
            var seen = new List<string>();
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.Part<Button>("ChooseFromLibrary").Focus(NavigationMethod.Tab);
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Keyboard.Type(window.Window, "A Keyboard Review");
            Dispatcher.UIThread.RunJobs();
            for (int tab = 0; tab < 6 && window.FocusedId != "JournalChooser.StartAdding"; tab++)
            {
                window.Press(Key.Tab);
            }

            seen.Add(window.FocusedId);
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            seen.Add(window.FocusedId + "|" + window.Part<TextBox>("NewName").Text);
            window.Press(Key.Tab);
            Keyboard.Type(window.Window, "1234-5678");
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            seen.Add(window.FocusedId + "|" + window.Part<TextBlock>("IssnsProblem").Text);
            window.Press(Key.A, RawInputModifiers.Control);
            Keyboard.Type(window.Window, "1932-6203");
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            seen.Add(window.FocusedId + "|" + Shown(window, "ChooserHost"));
            seen.Add(window.Part<TextBlock>("LinkLine").Text ?? string.Empty);
            seen.Add(ReadAuthors().Journals.Count.ToString(CultureInfo.InvariantCulture));
            window.Press(Key.S, RawInputModifiers.Control);
            window.WaitForSave();
            return seen.ToArray();
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "JournalChooser.StartAdding",
                "JournalChooser.JournalName|A Keyboard Review",
                "JournalChooser.JournalIssns|\"1234-5678\" isn't a valid ISSN. An ISSN has eight characters, such as 1932-6203, and the last one can be X.",
                "Manuscript.ChooseJournal|False",
                "Linked to A Keyboard Review in the Journal Library",
                journalsBefore.ToString(CultureInfo.InvariantCulture),
            },
            steps);
        JournalRecord added = ReadAuthors().Journals.Single(journal => journal.Name == "A Keyboard Review");
        CollectionAssert.AreEqual(new[] { "1932-6203" }, added.Issns);
        Assert.HasCount(journalsBefore + 1, ReadAuthors().Journals);
        Manuscript saved = ReadBack(paper.Id);
        Assert.AreEqual(("A Keyboard Review", (Guid?)added.Id), (saved.TargetJournal, saved.TargetJournalId));
    }

    // Discard drops a journal added inline: the chooser no longer lists it,
    // the box is back, and the disk never held it.
    [TestMethod]
    public void DiscardDropsAJournalAddedInline()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Find(session, Preprint);
        string[] filesBefore = Files();

        (string box, bool listed, bool unsaved) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            OverviewSection overview = (OverviewSection)window.Page.SelectedSection!;
            window.Click(window.Part<Button>("ChooseFromLibrary"));
            window.Click(window.Part<Button>("StartAdding"));
            window.Part<TextBox>("NewName").Text = "A Discarded Review";
            window.Click(window.Part<Button>("AddJournal"));
            window.Page.DiscardCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.Click(window.Part<Button>("ChooseFromLibrary"));
            return (window.Part<TextBox>("TargetJournalBox").Text ?? string.Empty, overview.Chooser.Matches.Any(choice => choice.Name == "A Discarded Review"), window.Page.HasUnsavedWork);
        });

        Assert.AreEqual((OpenPsychology, false, false), (box, listed, unsaved));
        CollectionAssert.AreEqual(filesBefore, Files(), "Discard, or the journal added, wrote to the disk.");
    }

    // A read-only snapshot: the boxes are read-only, and the chooser's
    // button and Clear link are off, shown, and say why.
    [TestMethod]
    public void AReadOnlySnapshotShowsEveryWriteOff()
    {
        string source = Path.Combine(_root, "source");
        string sessionFolder = Path.Combine(_root, "session");
        LargeLibraryFixture.WriteExample(source);
        SnapshotCopy copy = ReadOnlySnapshot.Copy(source, Path.Combine(sessionFolder, "current-data"), sessionFolder);
        using var session = new DiskLibrarySession(copy, Path.Combine(sessionFolder, "managed-library"), LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();

        string[] shown = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, Find(session, Preprint).Id);
            Button choose = window.Part<Button>("ChooseFromLibrary");
            Button clear = window.Part<Button>("ClearLink");
            return new[]
            {
                window.Part<TextBox>("TargetJournalBox").IsReadOnly.ToString(),
                choose.IsEffectivelyVisible + "|" + choose.IsEffectivelyEnabled + "|" + ToolTip.GetTip(choose),
                clear.IsEffectivelyVisible + "|" + clear.IsEffectivelyEnabled + "|" + ToolTip.GetTip(clear),
                AutomationProperties.GetHelpText(choose) ?? string.Empty,
            };
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "True",
                "True|False|" + LibraryWrites.ReadOnlyLine,
                "True|False|" + LibraryWrites.ReadOnlyLine,
                LibraryWrites.ReadOnlyLine,
            },
            shown);
    }

    // ---- Pictures for people to look at ----

    [TestMethod]
    public void TheOverviewCardsAreSavedInLight() => SaveCards(ThemeVariant.Light, "light");

    [TestMethod]
    public void TheOverviewCardsAreSavedInDark() => SaveCards(ThemeVariant.Dark, "dark");

    private void SaveCards(ThemeVariant variant, string theme)
    {
        using DiskLibrarySession session = OpenExample();

        List<string> paths = Headless.Run(() =>
        {
            var paths = new List<string>();
            using (PageWindow window = PageWindow.Show(session, Find(session, Preprint).Id, variant))
            {
                window.Click(window.Part<Button>("ChooseFromLibrary"));
                Dispatcher.UIThread.RunJobs();
                window.Press(Key.Down);
                Easing.WaitUntilSteady(window.Window);
                paths.Add(Pictures.Save(window.Window, "overview-journal-chooser-" + theme, TestContext));
                window.Click(window.Part<Button>("StartAdding"));
                Dispatcher.UIThread.RunJobs();
                window.Click(window.Part<Button>("AddJournal"));
                Dispatcher.UIThread.RunJobs();
                Easing.WaitUntilSteady(window.Window);
                paths.Add(Pictures.Save(window.Window, "overview-add-a-journal-" + theme, TestContext));
            }

            using (PageWindow window = PageWindow.Show(session, Find(session, Filed).Id, variant))
            {
                Easing.WaitUntilSteady(window.Window);
                paths.Add(Pictures.Save(window.Window, "overview-file-drawer-" + theme, TestContext));
            }

            return paths;
        });

        foreach (string path in paths)
        {
            Assert.IsTrue(File.Exists(path), $"No picture at {path}.");
            TestContext.WriteLine(path);
        }
    }

    private static bool Shown(PageWindow window, string name) =>
        window.Part<Control>(name).IsEffectivelyVisible;

    private static Manuscript Find(ILibrarySession session, string title) =>
        session.Manuscripts.Single(manuscript => manuscript.Title == title);

    private DiskLibrarySession OpenExample()
    {
        LargeLibraryFixture.WriteExample(_root);
        var session = new DiskLibrarySession(
            Path.Combine(_root, "data"),
            Path.Combine(_root, "library"),
            _root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Assert.HasCount(7, session.Manuscripts);
        return session;
    }

    // The record as a new session reads it from the disk.
    private Manuscript ReadBack(Guid id)
    {
        using var again = new DiskLibrarySession(
            Path.Combine(_root, "data"),
            Path.Combine(_root, "library"),
            _root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        again.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return again.Manuscripts.Single(manuscript => manuscript.Id == id);
    }

    private AuthorLibraryData ReadAuthors() => new AuthorLibraryRepository(Path.Combine(_root, "data")).Load();

    private string[] Files() =>
        [.. Directory.GetFiles(_root, "*", SearchOption.AllDirectories)
            .Select(path => path + "|" + new FileInfo(path).Length + "|" + File.GetLastWriteTimeUtc(path).Ticks)
            .Order(StringComparer.Ordinal)];
}
