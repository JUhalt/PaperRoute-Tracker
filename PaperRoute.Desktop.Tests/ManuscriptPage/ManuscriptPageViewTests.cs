using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// Build 9's V1a and V1b in the window (the design's tests V-1 to V-16 but
// V-6c, which moved to the library save's SV3e): the manuscript page shown
// by the app's own shell over the example library, written to a folder of
// the test's own and read through the session (DiskLibrarySession), with a
// real title box, the window's keys and the owned question window. A save
// writes that folder only, under the assembly's storage guard.
[TestClass]
public sealed class ManuscriptPageViewTests : StorageCheckedTests
{
    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialManuscriptPage-" + Guid.NewGuid().ToString("N"));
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
            // Left for Windows' temporary-file clean-up.
        }
        catch (UnauthorizedAccessException)
        {
            // Left for Windows' temporary-file clean-up.
        }
    }

    // ---- V1a ----

    // V-1: a card's title opens its manuscript on the page.
    [TestMethod]
    public void OpeningACardShowsItsManuscriptPage()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);

        (string page, string title, string section) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            window.Click(window.Board.Card("PipelineShelf", paper.Title).Part<Button>("Title"));
            return (window.Board.Shell.Navigator.Current?.Page.ToString() ?? "nothing", window.Part<TextBlock>("PageTitle").Text ?? string.Empty, AutomationProperties.GetName(window.SelectedTab()) ?? string.Empty);
        });

        Assert.AreEqual(("Manuscript", paper.Title, "Overview"), (page, title, section));
    }

    // No dead button (the design's D13): of the More button's three items
    // (Form1.ManuscriptPage.vb:815-828) Route Report (#433, build 18) and
    // Delete Manuscript are built, so the button shows while either can act:
    // both on the example, and Route Report alone on a library in memory,
    // which saves nothing (a report writes no record). With all three off it
    // hides (a new manuscript: ReportPanelTests.ANewManuscriptHasNoRouteReport).
    [TestMethod]
    public void TheMoreButtonShowsOnlyWhileAnItemCanAct()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);
        using var readOnly = new MemorySession([Papers.Paper("A Study Read Only")], Papers.Today);

        (bool shown, bool modelShows, bool copyShown, bool shownReadOnly, bool deleteReadOnly) = Headless.Run(() =>
        {
            bool readOnlyShown;
            bool readOnlyDelete;
            using (PageWindow other = PageWindow.Show(readOnly, readOnly.Manuscripts[0].Id))
            {
                readOnlyShown = other.Part<Button>("More").IsEffectivelyVisible && other.Page.ShowsMoreActions && other.Page.CanRouteReport;
                readOnlyDelete = other.Page.CanDeleteManuscript;
            }

            using PageWindow window = PageWindow.Show(session);
            window.Click(window.Board.Card("PipelineShelf", paper.Title).Part<Button>("Title"));
            return (window.Part<Button>("More").IsEffectivelyVisible, window.Page.ShowsMoreActions, window.Part<Button>("CopyCitation").IsEffectivelyVisible, readOnlyShown, readOnlyDelete);
        });

        Assert.IsTrue(copyShown, "The page's actions are not shown at all.");
        Assert.IsTrue(modelShows, "Delete Manuscript can act on the example.");
        Assert.IsTrue(shown, "The More button is hidden while Delete Manuscript can act.");
        Assert.IsTrue(shownReadOnly, "The More button is hidden while Route Report can act.");
        Assert.IsFalse(deleteReadOnly, "Delete Manuscript is on for a library that saves nothing.");
        Assert.IsFalse(ManuscriptEditorViewModel.AnyMoreAction(false, false, false));
        Assert.IsTrue(ManuscriptEditorViewModel.AnyMoreAction(true, false, false), "Route Report alone shows the button.");
        Assert.IsTrue(ManuscriptEditorViewModel.AnyMoreAction(false, true, false), "Check for Publication alone shows the button.");
        Assert.IsTrue(ManuscriptEditorViewModel.AnyMoreAction(false, false, true), "Delete Manuscript alone shows the button.");
    }

    // V-2: the saved title, the shelf, the stage pill and the meta line.
    [TestMethod]
    public void ThePageShowsTheSavedTitleShelfStagePillAndMetaLine()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = session.Manuscripts.First(manuscript => !string.IsNullOrWhiteSpace(manuscript.TargetJournal));

        string[] shown = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            Border pill = window.Part<Border>("StagePill");
            return new[]
            {
                window.Part<Button>("BackLink").Content as string ?? string.Empty,
                AutomationProperties.GetName(window.Part<Button>("BackLink")) ?? string.Empty,
                window.Part<TextBlock>("Shelf").Text ?? string.Empty,
                window.Part<TextBlock>("PageTitle").Text ?? string.Empty,
                AutomationProperties.GetHeadingLevel(window.Part<TextBlock>("PageTitle")).ToString(System.Globalization.CultureInfo.InvariantCulture),
                window.Part<TextBlock>("StageText").Text ?? string.Empty,
                AutomationProperties.GetName(pill) ?? string.Empty,
                string.Join(" ", pill.Classes.Where(name => name.StartsWith("stage-", StringComparison.Ordinal))),
                window.Part<TextBlock>("Meta").Text ?? string.Empty,
            };
        });

        string stage = StageName(paper.CurrentStage);
        CollectionAssert.AreEqual(
            new[]
            {
                "← Board", "Back to Board (Alt+Left)", "/  " + ShelfName(paper.Location), paper.Title, "1",
                stage.ToUpperInvariant(), "Stage: " + stage, StageClass(paper.CurrentStage),
                paper.TargetJournal + "  ·  " + RouteSummaryService.Describe(paper).Text,
            },
            shown);
    }

    // A manuscript with no target journal, held in memory (the example's
    // manuscripts may all have one).
    [TestMethod]
    public void TheMetaLineSaysNoTargetJournalWhenThereIsNone()
    {
        Manuscript paper = Papers.Paper("A Study of Tests", journal: string.Empty);
        using var session = new MemorySession([paper], Papers.Today);

        string meta = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            return window.Part<TextBlock>("Meta").Text ?? string.Empty;
        });

        Assert.AreEqual("No target journal  ·  " + RouteSummaryService.Describe(paper).Text, meta);
    }

    // V-3: only built sections are in the strip, which is one Tab stop.
    [TestMethod]
    public void OnlyBuiltSectionsAreInTheStrip()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);

        (string[] tabs, string stripName, KeyboardNavigationMode mode) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            TabStrip strip = window.Part<TabStrip>("SectionTabs");
            return (strip.GetVisualDescendants().OfType<TabStripItem>().Select(item => AutomationProperties.GetName(item) ?? string.Empty).ToArray(),
                AutomationProperties.GetName(strip) ?? string.Empty,
                KeyboardNavigation.GetTabNavigation(strip));
        });

        CollectionAssert.AreEqual(new[] { "Overview", "Authors", "Versions", "Submissions", "Readiness & Packets", "Route" }, tabs);
        Assert.AreEqual("Manuscript sections", stripName);
        Assert.AreEqual(KeyboardNavigationMode.Once, mode);
    }

    // The strip's arrows move between sections (A8), shown here over a
    // frame with two sections of the test's own, as later builds add them.
    [TestMethod]
    public void ArrowKeysMoveBetweenSections()
    {
        Manuscript paper = Papers.Paper("A Study of Tests");
        var store = new FakeManuscriptStore([paper]);
        var frame = new ManuscriptEditorViewModel(store, new NoticeLog(), new ScriptedInteractions(), new ManualDebouncer(), [new StandInSection("Overview"), new StandInSection("Authors")]);
        Assert.IsTrue(frame.Open(paper.Id));

        List<string> steps = Headless.Run(() =>
        {
            var view = new ManuscriptPageView { DataContext = frame };
            var window = new Window { Content = view, Width = 1280, Height = 800 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var steps = new List<string>();
            try
            {
                view.SelectedTab()!.Focus(NavigationMethod.Tab);
                Dispatcher.UIThread.RunJobs();
                steps.Add(frame.SelectedSection!.Key);
                Keyboard.Press(window, Key.Right);
                Dispatcher.UIThread.RunJobs();
                steps.Add(frame.SelectedSection!.Key + " " + PageWindow.Id(FocusWalk.Focused(window) as Control));
                Keyboard.Press(window, Key.Left);
                Dispatcher.UIThread.RunJobs();
                steps.Add(frame.SelectedSection!.Key + " " + PageWindow.Id(FocusWalk.Focused(window) as Control));
            }
            finally
            {
                window.Close();
            }

            return steps;
        });

        CollectionAssert.AreEqual(new[] { "Overview", "Authors Manuscript.Section.Authors", "Overview Manuscript.Section.Overview" }, steps);
    }

    // V-4: typing in Title shows the bar, as each keystroke reaches the
    // working copy; typing the old title back hides it.
    [TestMethod]
    public void TypingTheTitleShowsTheBar()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);

        List<string> steps = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            Border bar = window.Part<Border>("SaveBar");
            var steps = new List<string> { "shown: bar " + bar.IsVisible };
            window.TypeInTitle("X");
            steps.Add($"typed X: bar {bar.IsVisible}, hint \"{window.Part<TextBlock>("SaveHint").Text}\", working \"{window.Page.Copy.Working.Title}\"");
            window.Press(Key.Back);
            steps.Add("Backspace: bar " + bar.IsVisible);
            return steps;
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "shown: bar False",
                $"typed X: bar True, hint \"{ManuscriptEditorViewModel.EditedHint}\", working \"{paper.Title}X\"",
                "Backspace: bar False",
            },
            steps);
    }

    // Ctrl+S saves through the shell's key (ShellKeys, ISavingPage).
    [TestMethod]
    public void CtrlSSaves()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);
        string title = paper.Title;

        (string saved, bool bar, string notice) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.TypeInTitle(" (revised)");
            Keyboard.Chord(window.Window, "Ctrl+S");
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return (session.Manuscripts.Single(manuscript => manuscript.Id == paper.Id).Title, window.Part<Border>("SaveBar").IsVisible, window.Board.Shell.Notice);
        });

        Assert.AreEqual(title + " (revised)", saved);
        Assert.IsFalse(bar, "The bar stayed after the save.");
        Assert.StartsWith("Saved locally - ", notice);
    }

    // The saved title reaches the disk, the header and the Board.
    [TestMethod]
    public void SavedTitleReachesTheDiskAndTheBoard()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);
        string title = paper.Title + " (revised)";

        (string header, bool onBoard) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            window.Click(window.Board.Card("PipelineShelf", paper.Title).Part<Button>("Title"));
            window.TypeInTitle(" (revised)");
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            string shownTitle = window.Part<TextBlock>("PageTitle").Text ?? string.Empty;
            window.Press(Key.Left, RawInputModifiers.Alt);
            return (shownTitle, window.Board.Cards("PipelineShelf").Any(card => (card.DataContext as ViewModels.Board.CardViewModel)?.Title == title));
        });

        Assert.AreEqual(title, header);
        Assert.IsTrue(onBoard, "The Board does not show the saved title.");
        Assert.AreEqual(title, ReadBack(paper.Id).Title, "The disk does not hold the saved title.");
    }

    // The disk round trip of the Overview's two fields: a title and a stage
    // saved, read back by a new session over the same folder.
    [TestMethod]
    public void TitleAndStageMakeTheRoundTripToDisk()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);
        string title = paper.Title;
        PaperStage stage = paper.CurrentStage == PaperStage.Idea ? PaperStage.Draft : PaperStage.Idea;

        Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.TypeInTitle(" round trip");
            ComboBox box = window.Part<ComboBox>("StageBox");
            box.SelectedItem = ((OverviewSection)window.Page.SelectedSection!).Stages.Single(choice => choice.Stage == stage);
            Dispatcher.UIThread.RunJobs();
            Keyboard.Chord(window.Window, "Ctrl+S");
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            Assert.IsFalse(window.Page.HasUnsavedWork, "Something stayed unsaved.");
        });

        Manuscript read = ReadBack(paper.Id);
        Assert.AreEqual((title + " round trip", stage), (read.Title, read.CurrentStage));
    }

    // V-6a: closing with unsaved work asks; Cancel keeps the window open.
    [TestMethod]
    public void ClosingAsksAndCancelKeepsItOpen()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);

        (string caption, bool open, string working) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.TypeInTitle(" edited");
            window.Window.Close();
            Window question = window.WaitForQuestion() ?? throw new AssertFailedException("Closing did not ask.");
            string caption = question.Title ?? string.Empty;
            window.Answer(Key.C);
            return (caption, window.Window.IsVisible, window.Page.Copy.Working.Title);
        });

        Assert.AreEqual("Unsaved Changes", caption);
        Assert.IsTrue(open, "Cancel closed the window.");
        Assert.AreEqual(paper.Title + " edited", working, "Cancel dropped the edits.");
    }

    // V-6b: No to the close question closes, writing nothing.
    [TestMethod]
    public void ClosingAfterNoCloses()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);
        string before = File.ReadAllText(Path.Combine(_root, "data", "manuscripts.json"));

        bool closed = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            bool wasClosed = false;
            window.Window.Closed += (_, _) => wasClosed = true;
            window.TypeInTitle(" edited");
            window.Window.Close();
            window.Answer(Key.N);
            BoardWindow.WaitFor(() => wasClosed, PageWindow.Limit);
            return wasClosed;
        });

        Assert.IsTrue(closed, "No did not close the window.");
        Assert.AreEqual(before, File.ReadAllText(Path.Combine(_root, "data", "manuscripts.json")), "Closing after No wrote the library.");
    }

    // Leaving by the rail asks; Cancel stays, Yes saves and goes.
    [TestMethod]
    public void LeavingByTheRailAsks()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);

        string title = paper.Title;

        (string afterCancel, string afterYes, string text) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.TypeInTitle(" edited");
            Control rail = window.Window.GetVisualDescendants().OfType<Control>()
                .First(control => AutomationProperties.GetAutomationId(control) == "Rail.Library");
            window.Click(rail);
            Window question = window.WaitForQuestion() ?? throw new AssertFailedException("The rail did not ask.");
            string text = ((TextBlock)question.FindControl<TextBlock>("Message")!).Text ?? string.Empty;
            window.Answer(Key.C);
            string afterCancel = window.Board.Shell.Navigator.Current?.Page.ToString() ?? "nothing";
            window.Click(rail);
            window.Answer(Key.Y);
            BoardWindow.WaitFor(() => window.Board.Shell.Navigator.Current?.Page == PageKey.Library, PageWindow.Limit);
            return (afterCancel, window.Board.Shell.Navigator.Current?.Page.ToString() ?? "nothing", text);
        });

        Assert.AreEqual(("Manuscript", "Library"), (afterCancel, afterYes));
        Assert.AreEqual($"Save your changes to '{title}'?{Environment.NewLine}{Environment.NewLine}Choose No to discard them.", text);
        Assert.AreEqual(title + " edited", ReadBack(paper.Id).Title, "Yes did not save.");
    }

    // V-8: the missing manuscript's text, and nothing else.
    [TestMethod]
    public void TheMissingManuscriptShowsItsText()
    {
        using DiskLibrarySession session = OpenExample();

        (string text, bool header, bool back, bool shelf, bool strip, bool bar) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, Guid.NewGuid());
            return (window.Part<TextBlock>("LoadProblem").Text ?? string.Empty, window.Part<Grid>("Header").IsVisible,
                window.Part<Button>("BackLink").IsEffectivelyVisible, window.Part<TextBlock>("Shelf").IsVisible,
                window.Part<Grid>("SectionBar").IsVisible, window.Part<Border>("SaveBar").IsVisible);
        });

        Assert.AreEqual(("This manuscript is no longer in the library.", false, true, false, false, false), (text, header, back, shelf, strip, bar));
    }

    // The author file that cannot be read: the header stays, so the page can
    // be left, and the page says why nothing can be edited.
    [TestMethod]
    public void TheAuthorFileErrorStateShowsItsText()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);
        File.WriteAllText(Path.Combine(_root, "data", "authors.json"), "{ not json");
        File.Delete(Path.Combine(_root, "data", "authors.bak"));

        (string text, bool header, bool strip, string live) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            TextBlock problem = window.Part<TextBlock>("LoadProblem");
            return (problem.Text ?? string.Empty, window.Part<Grid>("Header").IsVisible, window.Part<Grid>("SectionBar").IsVisible,
                AutomationProperties.GetLiveSetting(problem).ToString());
        });

        Assert.StartsWith(ManuscriptEditorViewModel.UnreadableAuthorLibrary + " ", text);
        Assert.AreEqual((true, false, "Assertive"), (header, strip, live));
    }

    // V-9: after a save from the bar, the keyboard lands on a control shown
    // (the bar went with the Save button that had it): the selected tab.
    [TestMethod]
    public void AfterSavingFocusLandsOnAShownControl()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);

        (string fromTitle, string fromSave) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.TypeInTitle(" a");
            Keyboard.Chord(window.Window, "Ctrl+S");
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            string fromTitle = window.FocusedId;
            window.TypeInTitle(" b");
            window.Part<Button>("Save").Focus(NavigationMethod.Tab);
            window.Press(Key.Enter);
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return (fromTitle, window.FocusedId);
        });

        Assert.AreEqual(("Manuscript.Title", "Manuscript.Section.Overview"), (fromTitle, fromSave));
    }

    // Entering the page from the Board lands on the selected section tab.
    [TestMethod]
    public void EnteringThePageLandsOnTheSelectedTab()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);

        string focused = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            Button title = window.Board.Card("PipelineShelf", paper.Title).Part<Button>("Title");
            title.Focus(NavigationMethod.Tab);
            window.Press(Key.Enter);
            return window.FocusedId;
        });

        Assert.AreEqual("Manuscript.Section.Overview", focused);
    }

    // V-10: while the save writes, Save and Discard are off, and typing
    // reaches nothing while the keyboard stays where it was.
    [TestMethod]
    public void SaveAndDiscardAreDisabledWhileSaving()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);
        using var gate = new ManualResetEventSlim(false);
        session.WorkerStarting = () => gate.Wait(PageWindow.Limit);

        (bool save, bool discard, bool blocked) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.TypeInTitle(" held");
            Keyboard.Chord(window.Window, "Ctrl+S");
            BoardWindow.WaitFor(() => window.Page.IsSaving, PageWindow.Limit);
            (bool, bool, bool) during = (window.Part<Button>("Save").IsEffectivelyEnabled, window.Part<Button>("Discard").IsEffectivelyEnabled, window.Part<Border>("InputBlock").IsVisible);
            gate.Set();
            window.WaitForSave();
            return during;
        });

        Assert.AreEqual((false, false, true), (save, discard, blocked));
    }

    [TestMethod]
    public void TypingDuringASaveReachesNothingAndFocusStays()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);
        using var gate = new ManualResetEventSlim(false);
        session.WorkerStarting = () => gate.Wait(PageWindow.Limit);

        string title = paper.Title;

        (string focused, string boxText, string working, string saved) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.TypeInTitle(" held");
            Keyboard.Chord(window.Window, "Ctrl+S");
            BoardWindow.WaitFor(() => window.Page.IsSaving, PageWindow.Limit);
            Keyboard.Type(window.Window, "zz");
            window.Press(Key.Back);
            Dispatcher.UIThread.RunJobs();
            (string, string, string) during = (window.FocusedId, window.TitleBox.Text ?? string.Empty, window.Page.Copy.Working.Title);
            gate.Set();
            window.WaitForSave();
            return (during.Item1, during.Item2, during.Item3, session.Manuscripts.Single(manuscript => manuscript.Id == paper.Id).Title);
        });

        Assert.AreEqual(("Manuscript.Title", title + " held", title + " held", title + " held"), (focused, boxText, working, saved));
    }

    // V-11: Copy Citation puts the saved citation on the window's clipboard.
    [TestMethod]
    public void CopyCitationCopiesTheSavedCitation()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);
        string expected = PublicationExportService.FormatCitation(paper, session.AuthorLibrary ?? new AuthorLibraryData());

        (string? copied, string notice) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.TypeInTitle(" not saved");
            window.Click(window.Part<Button>("CopyCitation"));
            Task<string?> text = window.Window.Clipboard!.TryGetTextAsync();
            BoardWindow.WaitFor(() => text.IsCompleted, PageWindow.Limit);
            return (text.Result, window.Board.Shell.Notice);
        });

        Assert.AreEqual(expected, copied);
        Assert.AreEqual("Citation copied.", notice);
    }

    [TestMethod]
    public void CopyCitationSaysWhenTheClipboardIsBusy()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);

        string notice = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.Page.CopyText = _ => Task.FromResult(false);
            window.Click(window.Part<Button>("CopyCitation"));
            return window.Board.Shell.Notice;
        });

        Assert.AreEqual("The clipboard is busy; try Copy Citation again.", notice);
    }

    // V-12, the working-copy spike's three tests on the page itself.
    [TestMethod]
    public void TypingTheTitleChangesTheWorkingCopyAndNotTheSessionsRecord()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);
        string recordBefore = JsonSerializer.Serialize(paper);

        (string boxText, string working, bool clone) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.TypeInTitle(" (second draft)");
            return (window.TitleBox.Text ?? string.Empty, window.Page.Copy.Working.Title, !ReferenceEquals(window.Page.Copy.Working, paper));
        });

        Assert.AreEqual(paper.Title + " (second draft)", boxText);
        Assert.AreEqual(boxText, working, "The typed text is not the working copy's title.");
        Assert.IsTrue(clone, "The working copy is the session's record.");
        Assert.AreEqual(recordBefore, JsonSerializer.Serialize(paper), "The session's record changed.");
    }

    [TestMethod]
    public void UnsavedGoesTrueOnAnEditAndFalseWhenTheOldTitleIsTypedBack()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);
        string oldTitle = paper.Title;

        List<string> steps = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            var steps = new List<string>();
            void Record(string step) => steps.Add($"{step}: unsaved {window.Page.HasUnsavedWork}, bar {window.Part<Border>("SaveBar").IsVisible}");
            Record("shown");
            window.TypeInTitle("X");
            Record("typed X");
            window.Press(Key.Back);
            Record("Backspace");
            window.TitleBox.SelectAll();
            Keyboard.Type(window.Window, "Another title");
            Dispatcher.UIThread.RunJobs();
            Record("a new title");
            window.TitleBox.SelectAll();
            Keyboard.Type(window.Window, oldTitle);
            Dispatcher.UIThread.RunJobs();
            Record("the old title typed back");
            return steps;
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "shown: unsaved False, bar False", "typed X: unsaved True, bar True", "Backspace: unsaved False, bar False",
                "a new title: unsaved True, bar True", "the old title typed back: unsaved False, bar False",
            },
            steps);
    }

    [TestMethod]
    public void NothingIsSavedWithoutSave()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);
        string[] before = Files();

        bool unsaved = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.TypeInTitle(" edited");
            return window.Page.HasUnsavedWork;
        });

        Assert.IsTrue(unsaved, "The edit is not held as unsaved.");
        CollectionAssert.AreEqual(before, Files(), "A file changed without Save.");
        Assert.AreEqual(0, StorageEnvironment.DefaultRootUses, "A default storage root was resolved.");
    }

    // ---- V1b ----

    // V-5: every keyboard route off the page meets the question; Cancel
    // stays on the page with the edits.
    [TestMethod]
    [DataRow("Ctrl+1", Key.D1, RawInputModifiers.Control, DisplayName = "Ctrl+1")]
    [DataRow("Ctrl+2", Key.D2, RawInputModifiers.Control, DisplayName = "Ctrl+2")]
    [DataRow("Ctrl+3", Key.D3, RawInputModifiers.Control, DisplayName = "Ctrl+3")]
    [DataRow("Ctrl+4", Key.D4, RawInputModifiers.Control, DisplayName = "Ctrl+4")]
    [DataRow("Ctrl+5", Key.D5, RawInputModifiers.Control, DisplayName = "Ctrl+5")]
    [DataRow("Ctrl+6", Key.D6, RawInputModifiers.Control, DisplayName = "Ctrl+6")]
    [DataRow("Ctrl+NumPad2", Key.NumPad2, RawInputModifiers.Control, DisplayName = "Ctrl+NumPad2")]
    [DataRow("Ctrl+F", Key.F, RawInputModifiers.Control, DisplayName = "Ctrl+F")]
    [DataRow("Alt+Left", Key.Left, RawInputModifiers.Alt, DisplayName = "Alt+Left")]
    [DataRow("Alt+Right", Key.Right, RawInputModifiers.Alt, DisplayName = "Alt+Right")]
    [DataRow("Browser Back", Key.BrowserBack, RawInputModifiers.None, DisplayName = "Browser Back")]
    [DataRow("Browser Forward", Key.BrowserForward, RawInputModifiers.None, DisplayName = "Browser Forward")]
    public void LeavingWithUnsavedChangesAsks(string route, Key key, RawInputModifiers modifiers)
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);

        (bool asked, string page, string working) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            window.Go(new PageRequest(PageKey.Manuscript, paper.Id));
            if (key is Key.Right or Key.BrowserForward)
            {
                // A page ahead in history: Library, then back to the manuscript.
                window.Go(new PageRequest(PageKey.Library));
                Task<bool> back = window.Board.Shell.Navigator.GoBackAsync();
                BoardWindow.WaitFor(() => back.IsCompleted, PageWindow.Limit);
                Dispatcher.UIThread.RunJobs();
            }

            window.TypeInTitle(" edited");
            window.Press(key, modifiers);
            bool asked = window.WaitForQuestion() is not null;
            if (asked)
            {
                window.Answer(Key.Escape);
            }

            return (asked, window.Board.Shell.Navigator.Current?.Page.ToString() ?? "nothing", window.Page.Copy.Working.Title);
        });

        Assert.IsTrue(asked, $"{route} left without the question.");
        Assert.AreEqual(("Manuscript", paper.Title + " edited"), (page, working), $"{route}: Cancel did not keep the page and its edits.");
    }

    // V-7: the question window defaults to Yes (Enter) and Esc is Cancel.
    [TestMethod]
    public void TheQuestionWindowDefaultsToYesAndEscIsCancel()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);

        string title = paper.Title;

        (string focused, string afterEsc, string afterEnter) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.TypeInTitle(" edited");
            window.Press(Key.D2, RawInputModifiers.Control);
            Window question = window.WaitForQuestion()!;
            string focused = PageWindow.Id(FocusWalk.Focused(question) as Control);
            window.Answer(Key.Escape);
            string afterEsc = window.Board.Shell.Navigator.Current?.Page.ToString() ?? "nothing";
            window.Press(Key.D2, RawInputModifiers.Control);
            window.Answer(Key.Enter);
            BoardWindow.WaitFor(() => window.Board.Shell.Navigator.Current?.Page == PageKey.Library, PageWindow.Limit);
            return (focused, afterEsc, window.Board.Shell.Navigator.Current?.Page.ToString() ?? "nothing");
        });

        Assert.AreEqual(("Question.Yes", "Manuscript", "Library"), (focused, afterEsc, afterEnter));
        Assert.AreEqual(title + " edited", ReadBack(paper.Id).Title, "Enter did not save.");
    }

    // V-13: the question is the default button's help text (critique S6).
    [TestMethod]
    public void TheQuestionTextIsInTheDefaultButtonsHelpText()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);

        (string name, string help, string[] buttons) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.TypeInTitle(" edited");
            window.Press(Key.D2, RawInputModifiers.Control);
            Window question = window.WaitForQuestion()!;
            Button yes = question.GetVisualDescendants().OfType<Button>().Single(button => button.IsDefault);
            var result = (AutomationProperties.GetName(question) ?? string.Empty, AutomationProperties.GetHelpText(yes) ?? string.Empty,
                question.GetVisualDescendants().OfType<Button>().Select(button => $"{button.Content} {AutomationProperties.GetName(button)}").ToArray());
            window.Answer(Key.Escape);
            return result;
        });

        Assert.AreEqual("Unsaved Changes", name);
        Assert.AreEqual($"Save your changes to '{paper.Title}'?{Environment.NewLine}{Environment.NewLine}Choose No to discard them.", help);
        CollectionAssert.AreEqual(new[] { "_Yes Yes", "_No No", "_Cancel Cancel" }, buttons);
    }

    // V-14: Alt with Y, N or C answers, as the access keys do.
    [TestMethod]
    [DataRow(Key.Y, PhysicalKey.Y, "y", "Library", DisplayName = "Alt+Y")]
    [DataRow(Key.N, PhysicalKey.N, "n", "Library", DisplayName = "Alt+N")]
    [DataRow(Key.C, PhysicalKey.C, "c", "Manuscript", DisplayName = "Alt+C")]
    public void AltYNAndCAnswer(Key key, PhysicalKey physical, string symbol, string expected)
    {
        Assert.AreEqual(expected, AnswerWith(question =>
        {
            question.KeyPress(Key.LeftAlt, RawInputModifiers.Alt, PhysicalKey.AltLeft, null);
            question.KeyPress(key, RawInputModifiers.Alt, physical, symbol);
        }));
    }

    // Plain Y, N and C answer too (today's message box).
    [TestMethod]
    [DataRow(Key.Y, "Library", DisplayName = "Y")]
    [DataRow(Key.N, "Library", DisplayName = "N")]
    [DataRow(Key.C, "Manuscript", DisplayName = "C")]
    public void PlainYNAndCAnswer(Key key, string expected)
    {
        Assert.AreEqual(expected, AnswerWith(question => PageWindow.KeyDown(question, key)));
    }

    // V-15: Cancel puts the keyboard back on the control that had it.
    [TestMethod]
    public void CancelPutsFocusBack()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);

        string focused = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.TypeInTitle(" edited");
            window.Press(Key.D2, RawInputModifiers.Control);
            window.Answer(Key.C);
            return window.FocusedId;
        });

        Assert.AreEqual("Manuscript.Title", focused);
    }

    // V-16: a second close while the question shows is ignored: one
    // question, and Cancel keeps the window.
    [TestMethod]
    public void ASecondCloseWhileTheQuestionShowsIsIgnored()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);

        (int questions, bool open) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.TypeInTitle(" edited");
            window.Window.Close();
            window.WaitForQuestion();
            window.Window.Close();
            Dispatcher.UIThread.RunJobs();
            int count = window.Window.OwnedWindows.Count;
            window.Answer(Key.C);
            return (count, window.Window.IsVisible);
        });

        Assert.AreEqual((1, true), (questions, open));
    }

    // ---- Pictures for people to look at ----

    [TestMethod]
    public void TheEditedPageIsSavedInLight() => SavePage(ThemeVariant.Light, "light");

    [TestMethod]
    public void TheEditedPageIsSavedInDark() => SavePage(ThemeVariant.Dark, "dark");

    private void SavePage(ThemeVariant variant, string theme)
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);

        List<string> paths = Headless.Run(() =>
        {
            var paths = new List<string>();
            using (PageWindow window = PageWindow.Show(session, paper.Id, variant))
            {
                window.TypeInTitle(" (revised)");
                Easing.WaitUntilSteady(window.Window);
                paths.Add(Pictures.Save(window.Window, "manuscript-page-edited-" + theme, TestContext));
            }

            using (PageWindow window = PageWindow.Show(session, Guid.NewGuid(), variant))
            {
                Easing.WaitUntilSteady(window.Window);
                paths.Add(Pictures.Save(window.Window, "manuscript-page-missing-" + theme, TestContext));
            }

            return paths;
        });

        foreach (string path in paths)
        {
            Assert.IsTrue(File.Exists(path), $"No picture at {path}.");
            TestContext.WriteLine(path);
        }
    }

    // Leaves for Library with unsaved work and answers the question as the
    // test says; the page shown after.
    private string AnswerWith(Action<Window> answer)
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);
        return Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.TypeInTitle(" edited");
            window.Press(Key.D2, RawInputModifiers.Control);
            answer(window.WaitForQuestion() ?? throw new AssertFailedException("No question showed."));
            window.Settle();
            BoardWindow.WaitFor(() => window.Board.Shell.Navigator.Current?.Page == PageKey.Library, TimeSpan.FromSeconds(2));
            return window.Board.Shell.Navigator.Current?.Page.ToString() ?? "nothing";
        });
    }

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

    // A Pipeline manuscript whose stage needs no step, so Idea and Draft
    // can be chosen and saved.
    private static Manuscript Editable(DiskLibrarySession session) =>
        session.Manuscripts.FirstOrDefault(manuscript =>
            manuscript.Location == ManuscriptLocation.Pipeline && manuscript.CurrentStage is PaperStage.Idea or PaperStage.Draft && !string.IsNullOrWhiteSpace(manuscript.Title))
        ?? throw new AssertFailedException("The example has no Pipeline manuscript at Idea or Draft.");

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

    private string[] Files() =>
        [.. Directory.GetFiles(_root, "*", SearchOption.AllDirectories)
            .Select(path => path + "|" + new FileInfo(path).Length + "|" + File.GetLastWriteTimeUtc(path).Ticks)
            .Order(StringComparer.Ordinal)];

    private static string StageName(PaperStage stage) => stage switch
    {
        PaperStage.UnderReview => "Under Review",
        PaperStage.InPress => "In Press",
        _ => stage.ToString(),
    };

    private static string StageClass(PaperStage stage) => stage switch
    {
        PaperStage.UnderReview => "stage-under-review",
        PaperStage.InPress => "stage-in-press",
        _ => "stage-" + stage.ToString().ToLowerInvariant(),
    };

    private static string ShelfName(ManuscriptLocation location) => location switch
    {
        ManuscriptLocation.FileDrawer => "File Drawer",
        _ => location.ToString(),
    };
}
