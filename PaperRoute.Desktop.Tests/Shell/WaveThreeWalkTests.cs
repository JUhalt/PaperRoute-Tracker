using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Startup.OwnLibrary;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Fixtures.Recovery;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.Settings;
using PaperRoute.Desktop.Tests.Startup.OwnLibrary;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Deadlines;
using PaperRoute.ViewModels.Journals;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Route;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Versions;
using PaperRoute.ViewModels.Recovery;
using PaperRoute.ViewModels.Recovery.Notices;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings;
using PaperRoute.ViewModels.Settings.About;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup;
using PaperRoute.ViewModels.Startup.OwnLibrary;

namespace PaperRoute.Desktop.Tests.Shell;

// A walk through the third wave's joined app, the way a person goes through
// it, across the pieces: a card moved to the File Drawer with a reason and
// restored; on one manuscript a version with its file, a new submission and
// the revision deadline, saved; the Route of that manuscript and a waypoint
// that opens its submission over an unsaved title; Go to Journals asking
// first, a journal added on the Journals page and offered by the manuscript
// page's chooser; the Deadlines page listing that deadline, Postpone and
// Open; an unsaved title kept at a shutdown and offered, opened and saved by
// the next session; About and Diagnostics in Settings; and a person's own
// library, which writes nothing. Headless, in the app's own window, over the
// example library written to a folder of the test's own in the temporary
// folder (a person's own library in a temporary profile); what was saved is
// read back from the disk by a new session. The file pickers are the tests'
// stand-ins.
[TestClass]
public sealed class WaveThreeWalkTests : StorageCheckedTests
{
    private const string Pilot = "Example: pilot notes on reading fluency";
    private const string Revising = "Example: retrieval practice in an introductory statistics course";
    private const string WalkedJournal = "Fictional Journal of Walked Studies";

    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(30);

    private string _root = string.Empty;

    private string DataFolder => Path.Combine(_root, "data");

    private string ManagedFolder => Path.Combine(_root, "library");

    private string DraftFile => Path.Combine(DataFolder, "recovery", RecoveryDraftStore.FileName);

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-WaveThreeWalk-" + Guid.NewGuid().ToString("N"));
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

    // (a) Move to File Drawer... from a Pipeline card's ⋯, a reason typed in
    // the panel and Enter: the card is on the File Drawer shelf and the
    // record a new session reads from the disk is filed with the reason.
    // Then Restore to Pipeline from that card's ⋯: it is back in the
    // Pipeline, on the Board and on disk.
    [TestMethod]
    public void ACardGoesToTheFileDrawerWithItsReasonAndComesBack()
    {
        const string Reason = "Set aside after the pilot";
        using DiskLibrarySession session = OpenExample();
        Guid id = session.Manuscripts.Single(manuscript => manuscript.Title == Pilot).Id;

        string[] moved = Headless.Run(() =>
        {
            var facts = new List<string>();
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            CardView card = board.Card("PipelineShelf", Pilot);
            card.Part<Button>("More").Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            Choose(board, card, "Move to File Drawer...");
            Assert.IsTrue(BoardWindow.WaitFor(() => card.FilingPanel is not null && card.FilingPanel.IsKeyboardFocusWithin, s_limit), "The panel did not open with the keyboard in it.");
            Keyboard.Type(board.Window, Reason);
            board.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => board.Shell.Notice == "Moved \"" + Pilot + "\" to the File Drawer." && !session.IsWorking, s_limit), "The move did not end with its line.");
            Dispatcher.UIThread.RunJobs();
            facts.Add($"moved: Pipeline {Holds(board, "Pipeline", id)}, File Drawer {Holds(board, "File Drawer", id)}");
            return facts.ToArray();
        });

        CollectionAssert.AreEqual(new[] { "moved: Pipeline False, File Drawer True" }, moved, string.Join(Environment.NewLine, moved));
        using (DiskLibrarySession filed = ReadBack())
        {
            Manuscript record = filed.Manuscripts.Single(manuscript => manuscript.Id == id);
            Assert.AreEqual((ManuscriptLocation.FileDrawer, Reason), (record.Location, record.FileDrawerReason), "The record on disk is not filed with its reason.");
        }

        string[] restored = Headless.Run(() =>
        {
            var facts = new List<string>();
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            board.Board.SelectedShelfIndex = board.Board.Shelves.ToList().FindIndex(shelf => shelf.Name == "File Drawer");
            Dispatcher.UIThread.RunJobs();
            CardView card = board.Card("FileDrawerShelf", Pilot);
            card.Part<Button>("More").Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            Choose(board, card, "Restore to Pipeline");
            Assert.IsTrue(BoardWindow.WaitFor(() => board.Shell.Notice == "Restored \"" + Pilot + "\" to the Pipeline." && !session.IsWorking, s_limit), "The restore did not end with its line.");
            Dispatcher.UIThread.RunJobs();
            facts.Add($"restored: Pipeline {Holds(board, "Pipeline", id)}, File Drawer {Holds(board, "File Drawer", id)}");
            return facts.ToArray();
        });

        CollectionAssert.AreEqual(new[] { "restored: Pipeline True, File Drawer False" }, restored, string.Join(Environment.NewLine, restored));
        using DiskLibrarySession back = ReadBack();
        Assert.AreEqual(ManuscriptLocation.Pipeline, back.Manuscripts.Single(manuscript => manuscript.Id == id).Location, "The record on disk is not back in the Pipeline.");
    }

    // (b) to (e), on the manuscript in revision. (b) Add Version with a file
    // Browse... chose, marked for the PaperRoute Library, and Save: the
    // record and the managed copy are on disk. The revision deadline edited
    // and a submission recorded, and Save: both are on disk. (c) Its Route
    // shows waypoints for the version and the submission; with a title typed
    // and not saved, the submission's waypoint opens the Submissions section
    // with that submission selected, and the title stays typed. (d) Go to
    // Journals from the Overview's chooser asks the leave question first; a
    // journal added and saved on the Journals page is in the author and
    // journal file on disk, and the manuscript page's chooser offers it. (e)
    // The Deadlines page lists the revision deadline; Postpone writes the new
    // date to disk; Open shows the manuscript at Submissions with the
    // revision's submission selected.
    [TestMethod]
    public void AVersionASubmissionAndADeadlineAreFollowedByTheRouteJournalsAndDeadlines()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = session.Manuscripts.Single(manuscript => manuscript.Title == Revising);
        JournalSubmission revision = paper.Submissions.Single();
        Guid decisionId = revision.Decisions.Single().Id;
        HashSet<Guid> versionsBefore = [.. paper.Versions.Select(version => version.Id)];
        DateTime today = LargeLibraryFixture.Today;
        DateTime deadline = today.AddDays(21);
        string source = Path.Combine(_root, "sources", "Revised manuscript.docx");
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        File.WriteAllText(source, "The revision as sent.");

        // (b)
        string[] added = Headless.Run(() =>
        {
            var facts = new List<string>();
            using PageWindow window = PageWindow.Show(session, variant: ThemeVariant.Light);
            window.Go(PageRequest.ManuscriptAt(paper.Id, ManuscriptSectionKeys.Versions));
            window.Page.PageInteractions = new FileChooser(window.Page.PageInteractions, source);
            VersionsSection versions = window.Page.Sections.OfType<VersionsSection>().Single();
            window.Click(window.Part<Button>("AddVersion"));
            window.Settle();
            versions.Editor!.BrowseCommand.Execute(null);
            window.Settle();
            facts.Add($"version: file {versions.Editor?.FilePath == source}, Library copy {versions.Editor?.IsManagedCopyChosen}");
            versions.Editor!.FinishCommand.Execute(null);
            window.Settle();
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            facts.Add("version saved, unsaved " + window.Page.HasUnsavedWork);

            window.Go(PageRequest.ManuscriptAt(paper.Id, ManuscriptSectionKeys.Submissions));
            SubmissionsSection submissions = window.Page.Sections.OfType<SubmissionsSection>().Single();
            submissions.EditDeadlineCommand.Execute(null);
            DeadlineEditor editor = submissions.Deadline ?? throw new AssertFailedException("The deadline editor did not open.");
            editor.Date = deadline;
            editor.SaveCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            window.Click(window.Part<Button>("RecordButton"));
            Dispatcher.UIThread.RunJobs();
            window.Part<TextBox>("JournalBox").Text = "Annals of Walked Studies";
            window.Part<TextBox>("IdBox").Text = "WALK-2026-3";
            submissions.Editor!.SubmittedDate = today.AddDays(-90);
            Dispatcher.UIThread.RunJobs();
            window.Click(window.Part<Button>("EditorSave"));
            Dispatcher.UIThread.RunJobs();
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            facts.Add($"submission saved, unsaved {window.Page.HasUnsavedWork}, stage {window.Page.Copy.Working.CurrentStage}");
            return facts.ToArray();
        });

        CollectionAssert.AreEqual(
            new[] { "version: file True, Library copy True", "version saved, unsaved False", "submission saved, unsaved False, stage Revision" },
            added,
            string.Join(Environment.NewLine, added));
        Guid versionId;
        Guid submissionId;
        using (DiskLibrarySession saved = ReadBack())
        {
            Manuscript record = saved.Manuscripts.Single(manuscript => manuscript.Id == paper.Id);
            ManuscriptVersion version = record.Versions.Single(item => !versionsBefore.Contains(item.Id));
            versionId = version.Id;
            Assert.IsTrue(version.IsManagedCopy, "The version on disk is not a Library copy.");
            Assert.AreEqual(
                Path.GetFullPath(Path.Combine(ManagedFolder, paper.Id.ToString("N"), "versions", version.Id.ToString("N"))),
                Path.GetDirectoryName(Path.GetFullPath(version.LocalFilePath)),
                "The copy is not in the version's Library folder.");
            Assert.AreEqual("The revision as sent.", File.ReadAllText(version.LocalFilePath), "The managed copy does not hold the file's text.");
            Assert.AreEqual("The revision as sent.", File.ReadAllText(source), "The source changed.");
            JournalSubmission submission = record.Submissions.Single(item => item.Id != revision.Id);
            submissionId = submission.Id;
            Assert.AreEqual(("Annals of Walked Studies", "WALK-2026-3", today.AddDays(-90)), (submission.JournalName, submission.ManuscriptNumber, submission.SubmittedDate.Date));
            EditorialDecisionEvent decision = record.Submissions.Single(item => item.Id == revision.Id).Decisions.Single();
            Assert.AreEqual(deadline, decision.RevisionDeadline, "The revision deadline on disk is not the one set.");
            Assert.AreEqual(PaperStage.Revision, record.CurrentStage);
        }

        // (c), (d) and (e)
        string[] followed = Headless.Run(() =>
        {
            var facts = new List<string>();
            using PageWindow window = PageWindow.Show(session, variant: ThemeVariant.Light);
            ShellViewModel shell = window.Board.Shell;

            // (c)
            window.Go(PageRequest.ManuscriptAt(paper.Id, ManuscriptSectionKeys.Route));
            RouteSection route = window.Page.Sections.OfType<RouteSection>().Single();
            facts.Add($"route: version {route.Waypoints.Any(row => row.Kind == ManuscriptRouteWaypointKind.Version && row.Waypoint.VersionId == versionId)}, submission {route.Waypoints.Any(row => row.Kind == ManuscriptRouteWaypointKind.Submission && row.Waypoint.SubmissionId == submissionId)}");
            OverviewSection overview = window.Page.Sections.OfType<OverviewSection>().Single();
            overview.TitleText.Text = Revising + " (typed on the walk)";
            WaypointRow waypoint = route.Waypoints.First(row => row.Kind == ManuscriptRouteWaypointKind.Submission && row.Waypoint.SubmissionId == submissionId);
            Run(waypoint.OpenCommand.ExecuteAsync(null));
            SubmissionsSection submissions = window.Page.Sections.OfType<SubmissionsSection>().Single();
            facts.Add($"waypoint: section {window.Page.SelectedSection?.Key}, its submission {submissions.SelectedRow?.Id == submissionId}, title kept {window.Page.Copy.Working.Title == Revising + " (typed on the walk)"}, unsaved {window.Page.HasUnsavedWork}");

            // (d)
            Assert.IsTrue(window.Page.ShowSection(ManuscriptSectionKeys.Overview), "The Overview did not show.");
            Dispatcher.UIThread.RunJobs();
            overview.Chooser.OpenCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.Click(Visible<Button>(window, "GoToJournals"));
            Window? question = window.WaitForQuestion();
            facts.Add("Go to Journals asked " + question?.Title);
            window.Answer(Key.N);
            Assert.IsTrue(BoardWindow.WaitFor(() => shell.Navigator.CurrentPage is JournalsViewModel, s_limit), "No did not open the Journals page.");
            Dispatcher.UIThread.RunJobs();
            var journals = (JournalsViewModel)shell.Navigator.CurrentPage!;
            window.Click(Visible<Button>(window, "AddJournal"));
            Dispatcher.UIThread.RunJobs();
            Keyboard.Type(window.Window, WalkedJournal);
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(WalkedJournal, journals.Editor.Name, "The name typed is not the new journal's: the keyboard is on " + PageWindow.Id(window.Focused as Control) + ".");
            window.Press(Key.Enter);
            Assert.IsTrue(
                BoardWindow.WaitFor(() => !session.IsWorking && !journals.IsSaving && !journals.Editor.IsEdited, s_limit),
                $"The journal's save did not end: working {session.IsWorking}, saving {journals.IsSaving}, edited {journals.Editor.IsEdited}, adding {journals.IsAdding}, line \"{shell.Notice}\", why not \"{journals.WhyNotLine}\".");
            Dispatcher.UIThread.RunJobs();
            facts.Add($"journal saved: listed {journals.Rows.Any(row => row.Text.EndsWith(WalkedJournal, StringComparison.Ordinal))}, line {shell.Notice.StartsWith("Saved locally - ", StringComparison.Ordinal)}");

            window.Go(PageRequest.ManuscriptAt(paper.Id));
            OverviewSection again = window.Page.Sections.OfType<OverviewSection>().Single();
            again.Chooser.OpenCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            facts.Add($"chooser: offers it {again.Chooser.Matches.Any(choice => choice.Name == WalkedJournal)}, title as saved {window.Page.Copy.Working.Title == Revising}");
            again.Chooser.CloseCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            // (e)
            window.Go(PageRequest.ForPage(PageKey.Deadlines));
            var deadlines = (DeadlinesViewModel)shell.Navigator.CurrentPage!;
            DeadlineRowViewModel row = deadlines.Rows.Single(item => item.Kind == DeadlineKind.Revision && item.Item.DecisionId == decisionId);
            facts.Add($"deadlines: revision due {row.Item.DueDate == deadline}");
            Run(row.Action(DeadlineActionKind.Postpone).RunCommand.ExecuteAsync(null));
            DeadlinePostponeViewModel choices = deadlines.Rows.Single(item => item.Key == row.Key).Postpone
                ?? throw new AssertFailedException("Postpone's choices did not open.");
            choices.Choices[2].IsChecked = true;
            Run(choices.ApplyCommand.ExecuteAsync(null));
            Assert.IsTrue(BoardWindow.WaitFor(() => !session.IsWorking, s_limit), "The postpone's save did not end.");
            facts.Add($"postponed: line {shell.Notice.StartsWith("Moved \"", StringComparison.Ordinal)}");
            DeadlineRowViewModel moved = deadlines.Rows.Single(item => item.Kind == DeadlineKind.Revision && item.Item.DecisionId == decisionId);
            Run(moved.Action(DeadlineActionKind.Open).RunCommand.ExecuteAsync(null));
            Assert.IsTrue(BoardWindow.WaitFor(() => shell.Navigator.CurrentPage is ManuscriptEditorViewModel, s_limit), "Open did not show the manuscript.");
            Dispatcher.UIThread.RunJobs();
            facts.Add($"open: section {window.Page.SelectedSection?.Key}, the revision's submission {window.Page.Sections.OfType<SubmissionsSection>().Single().SelectedRow?.Id == revision.Id}");
            return facts.ToArray();
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "route: version True, submission True",
                $"waypoint: section {ManuscriptSectionKeys.Submissions}, its submission True, title kept True, unsaved True",
                "Go to Journals asked " + LeaveQuestion.Caption,
                "journal saved: listed True, line True",
                "chooser: offers it True, title as saved True",
                "deadlines: revision due True",
                "postponed: line True",
                $"open: section {ManuscriptSectionKeys.Submissions}, the revision's submission True",
            },
            followed,
            string.Join(Environment.NewLine, followed));
        AuthorLibraryData authors = new AuthorLibraryRepository(DataFolder).Load();
        Assert.IsTrue(authors.Journals.Any(journal => journal.Name == WalkedJournal), "The journal is not in the author and journal file.");
        Assert.IsNotEmpty(authors.Authors, "The people were lost from the author and journal file.");
        using DiskLibrarySession back = ReadBack();
        Manuscript after = back.Manuscripts.Single(manuscript => manuscript.Id == paper.Id);
        Assert.AreEqual(Revising, after.Title, "The title typed and answered No was saved.");
        Assert.AreEqual(
            today.AddDays(14),
            after.Submissions.Single(item => item.Id == revision.Id).Decisions.Single().RevisionDeadline,
            "The postponed deadline is not on disk.");
    }

    // (f) A title typed and not saved, then the system's shutdown: the
    // window's close asks nothing and the draft is on disk. A new session
    // over the same folder offers it in the kept-changes notice, its Open
    // named for the title; Open shows the typed title as unsaved; Save
    // writes it to disk and deletes the draft.
    [TestMethod]
    public void AShutdownKeepsATitleAndTheNextSessionOffersOpensAndSavesIt()
    {
        Guid id;
        string original;
        string typed;
        using (DiskLibrarySession session = OpenExample())
        {
            Manuscript paper = session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.Pipeline);
            id = paper.Id;
            original = paper.Title;
            typed = paper.Title + " (kept at the shutdown)";
            bool written = Headless.Run(() =>
            {
                using PageWindow window = PageWindow.Show(session, id, ThemeVariant.Light);
                window.TypeInTitle(" (kept at the shutdown)");
                ShellViewModel shell = window.Board.Shell;
                Assert.IsTrue(shell.CloseAsync(CloseKind.Shutdown).IsCompletedSuccessfully, "The shutdown's close waited for an answer.");
                shell.DraftsAtWindowClosed();
                return File.Exists(DraftFile);
            });
            Assert.IsTrue(written, "The shutdown wrote no draft.");
        }

        RecoveryDraft? kept = new RecoveryDraftStore(DataFolder).Read();
        Assert.AreEqual((typed, RecoveryReasons.Shutdown), (kept?.Manuscript.Title, kept?.Reason), "The draft on disk is not the typed title with the shutdown's reason.");

        using DiskLibrarySession next = ReadBack();
        Assert.AreEqual(original, next.Manuscripts.Single(manuscript => manuscript.Id == id).Title, "The shutdown saved the title.");
        string[] seen = Headless.Run(() =>
        {
            var found = new List<string>();
            using PageWindow window = PageWindow.Show(next, null, ThemeVariant.Light);
            window.Board.Shell.OfferRecoveryDrafts();
            Dispatcher.UIThread.RunJobs();
            Button open = NoticeStripViewTests.Buttons(window.Window).Single(button => button.Content is DraftNotices.OpenText);
            found.Add("offered: " + AutomationProperties.GetName(open));
            window.Click(open);
            Assert.IsTrue(BoardWindow.WaitFor(() => window.Board.Shell.Navigator.Current?.Page == PageKey.Manuscript, PageWindow.Limit), "Open did not show the page.");
            Dispatcher.UIThread.RunJobs();
            found.Add($"opened: title box {window.TitleBox.Text == typed}, unsaved {window.Page.HasUnsavedWork}");
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            found.Add($"saved: unsaved {window.Page.HasUnsavedWork}, draft {File.Exists(DraftFile)}");
            return found.ToArray();
        });

        CollectionAssert.AreEqual(
            new[] { "offered: Open the kept changes to '" + original + "'", "opened: title box True, unsaved True", "saved: unsaved False, draft False" },
            seen,
            string.Join(Environment.NewLine, seen));
        using DiskLibrarySession reread = ReadBack();
        Assert.AreEqual(typed, reread.Manuscripts.Single(manuscript => manuscript.Id == id).Title, "The kept title is not on disk.");
    }

    // (g) Settings: the rail's way to About (the request that names About)
    // shows Settings with About open and the program's version; Diagnostics
    // opened by its request writes its report to the file the picker gave;
    // and after About was closed by hand and the Board shown, the request
    // that names About opens it again.
    [TestMethod]
    public void SettingsShowsAboutAndWritesTheDiagnosticsReport()
    {
        using DiskLibrarySession session = OpenExample();
        string report = Path.Combine(_root, "out", "walk-diagnostics.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(report)!);

        (string[] facts, string written) = Headless.Run(() =>
        {
            var facts = new List<string>();
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            ShellViewModel shell = board.Shell;
            Run(shell.OpenAboutCommand.ExecuteAsync(null));
            var settings = (SettingsPageViewModel)shell.Navigator.CurrentPage!;
            facts.Add($"about: page {shell.Navigator.Current?.Page}, open {settings.About.IsOpen}, version {settings.About.VersionText == AboutSectionViewModel.ProgramVersion()}");

            Go(shell, new PageRequest(PageKey.Settings, Section: SettingsPageViewModel.DiagnosticsSection));
            settings = (SettingsPageViewModel)shell.Navigator.CurrentPage!;
            settings.Diagnostics.Platform = new RecordingAboutPlatform { Chosen = report };
            Run(settings.Diagnostics.SaveReportCommand.ExecuteAsync(null));
            facts.Add($"diagnostics: open {settings.Diagnostics.IsOpen}, note {settings.Diagnostics.Note}");
            string text = settings.Diagnostics.ReportText;

            settings.About.ToggleCommand.Execute(null);
            Go(shell, new PageRequest(PageKey.Board));
            Run(shell.OpenAboutCommand.ExecuteAsync(null));
            settings = (SettingsPageViewModel)shell.Navigator.CurrentPage!;
            facts.Add($"about again: open {settings.About.IsOpen}");
            return (facts.ToArray(), text);
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "about: page Settings, open True, version True",
                "diagnostics: open True, note " + DiagnosticsSectionViewModel.SavedText,
                "about again: open True",
            },
            facts,
            string.Join(Environment.NewLine, facts));
        Assert.AreEqual(written, File.ReadAllText(report), "The report on disk is not the one shown.");
        StringAssert.Contains(written, "PaperRoute");
    }

    // (h) A person's own library, a copy of the example's files in a
    // temporary profile, opened by a person's start: every writing control
    // of this wave is off with the look-only line (Move to File Drawer and
    // Restore on the cards, the Versions and Submissions sections, the
    // Journals page, the Deadlines page's writing actions); an edit made
    // anyway is kept in no draft at a shutdown; and the profile's files are
    // unchanged, byte for byte, with none added.
    [TestMethod]
    public void APersonsOwnLibraryRefusesEveryWriteOfTheThirdWave()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.Empty();
        folder.Ready();
        string source = Path.Combine(_root, "example");
        LargeLibraryFixture.WriteExample(source);
        foreach (string file in Directory.GetFiles(Path.Combine(source, "data")))
        {
            File.Copy(file, Path.Combine(folder.DataFolder, Path.GetFileName(file)));
        }

        SortedDictionary<string, string> before = folder.Hashes();
        ILibrarySession? opened = null;
        string[] found;
        try
        {
            found = Headless.Run(() =>
            {
                var steps = new DesktopWindowStartup(new LightHost(), folder.Hold, ready => folder.Open(ready), folder.Step(),
                    failure => throw new AssertFailedException(failure.Heading), () => false);
                Task<bool> run = WindowStartup.RunAsync(steps, false);
                Assert.IsTrue(BoardWindow.WaitFor(() => run.IsCompleted, s_limit), "Start-up did not end.");
                Assert.IsTrue(run.Result, "Start-up ended without its main window.");
                opened = steps.Session;
                MainWindow window = steps.Window ?? throw new AssertFailedException("No main window was shown.");
                ShellViewModel shell = steps.Shell!;
                ILibrarySession session = steps.Session!;
                Dispatcher.UIThread.RunJobs();
                string look = LibraryWrites.LookOnlyLine;
                var rows = new List<string>();
                try
                {
                    Assert.IsTrue(session.IsReadOnly, "The person's own library could be saved.");
                    List<CardViewModel> cards = [.. shell.Board.Shelves.SelectMany(shelf => shelf.Cards)];
                    CardViewModel pipeline = cards.First(card => card.Location == ManuscriptLocation.Pipeline);
                    CardViewModel drawer = cards.First(card => card.Location == ManuscriptLocation.FileDrawer);
                    Off(rows, "card Move to File Drawer", pipeline.CanAct(CardAction.MoveToFileDrawer), pipeline.OffReason(CardAction.MoveToFileDrawer), look);
                    Off(rows, "card Restore to Pipeline", drawer.CanAct(CardAction.RestoreToPipeline), drawer.OffReason(CardAction.RestoreToPipeline), look);

                    Manuscript paper = session.Manuscripts.Single(manuscript => manuscript.Title == Revising);
                    Go(shell, PageRequest.ManuscriptAt(paper.Id, ManuscriptSectionKeys.Versions));
                    var page = (ManuscriptEditorViewModel)shell.CurrentPage;
                    VersionsSection versions = page.Sections.OfType<VersionsSection>().Single();
                    Off(rows, "Versions Add Version", versions.AddVersionCommand.CanExecute(null), versions.ReadOnlyLine, look);
                    Buttons(rows, window, ["AddVersion", "EditDetails", "SetCurrent", "DeleteVersion"], look);

                    Go(shell, PageRequest.ManuscriptAt(paper.Id, ManuscriptSectionKeys.Submissions));
                    SubmissionsSection submissions = page.Sections.OfType<SubmissionsSection>().Single();
                    Off(rows, "Submissions Record", submissions.RecordCommand.CanExecute(null), submissions.WhyNoWrite, look);
                    Off(rows, "Submissions Revision deadline", submissions.EditDeadlineCommand.CanExecute(null), submissions.ReadOnlyLine, look);
                    Buttons(rows, window, ["RecordButton", "EditButton", "DeleteButton"], look);

                    Go(shell, PageRequest.ForPage(PageKey.Journals));
                    var journals = (JournalsViewModel)shell.CurrentPage;
                    Off(rows, "Journals Add Journal", journals.AddCommand.CanExecute(null), journals.WhyNotLine, look);

                    Go(shell, PageRequest.ForPage(PageKey.Deadlines));
                    var deadlines = (DeadlinesViewModel)shell.CurrentPage;
                    List<DeadlineActionViewModel> writes = [.. deadlines.Rows.SelectMany(row => row.Actions).Where(action => action.Writes && action.IsBuilt)];
                    rows.Add("Deadlines writing actions " + (writes.Count > 0));
                    foreach (DeadlineActionViewModel action in writes)
                    {
                        Off(rows, "Deadlines " + action.Text, action.IsEnabled || action.RunCommand.CanExecute(null), action.WhyOff, look);
                    }

                    Go(shell, PageRequest.ManuscriptAt(paper.Id));
                    var edited = (ManuscriptEditorViewModel)shell.CurrentPage;
                    edited.Copy.Edit(working => working.Title = "Typed on a library that saves nothing");
                    Assert.IsTrue(shell.CloseAsync(CloseKind.Shutdown).IsCompletedSuccessfully, "The shutdown's close waited for an answer.");
                    shell.DraftsAtWindowClosed();
                    edited.Abandon();
                }
                finally
                {
                    window.Close();
                    Dispatcher.UIThread.RunJobs();
                }

                return rows.ToArray();
            });
        }
        finally
        {
            SessionStart.EndLibrary(opened);
        }

        CollectionAssert.AreEqual(new[] { "Deadlines writing actions True" }, found, string.Join(Environment.NewLine, found));
        SortedDictionary<string, string> after = folder.Hashes();
        Assert.IsFalse(after.Keys.Any(path => path.Contains("recovery", StringComparison.OrdinalIgnoreCase)), "A recovery draft was written: " + string.Join(", ", after.Keys));
        StorageFixture.AssertSame(before, after, "The own library's files changed.");
    }

    // The example as the trial writes it, in this test's folder, loaded.
    private DiskLibrarySession OpenExample()
    {
        LargeLibraryFixture.WriteExample(_root);
        DiskLibrarySession session = Example();
        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult(), "The example could not be read.");
        Assert.HasCount(7, session.Manuscripts);
        return session;
    }

    private DiskLibrarySession Example() =>
        new(DataFolder, ManagedFolder, _root, LibraryKind.Example, LargeLibraryFixture.Today);

    // The example as a new session reads it from the disk.
    private DiskLibrarySession ReadBack()
    {
        DiskLibrarySession session = Example();
        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult(), "The example could not be read back.");
        return session;
    }

    // Whether the Board's shelf of that name holds the card.
    private static bool Holds(BoardWindow board, string shelf, Guid id) =>
        board.Board.Shelves.Single(item => item.Name == shelf).Cards.Any(card => card.Id == id);

    // An item of the card's ⋯ menu, chosen by the keyboard.
    private static void Choose(BoardWindow board, CardView card, string header)
    {
        card.OpenMoreMenu();
        Dispatcher.UIThread.RunJobs();
        MenuItem item = card.MoreMenu.Items.OfType<MenuItem>().Single(entry => (string?)entry.Header == header);
        Assert.IsTrue(item.IsEnabled, $"{header} is off: {ToolTip.GetTip(item)}");
        item.Focus(NavigationMethod.Directional);
        board.Press(Key.Enter);
        Dispatcher.UIThread.RunJobs();
    }

    private static T Visible<T>(PageWindow window, string name)
        where T : Control =>
        window.Window.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name && control.IsEffectivelyVisible)
        ?? throw new AssertFailedException($"The window shows no {typeof(T).Name} named {name}.");

    // A command's run, waited for on the interface thread.
    private static void Run(Task work)
    {
        Assert.IsTrue(BoardWindow.WaitFor(() => work.IsCompleted, s_limit), "The command did not end.");
        work.GetAwaiter().GetResult();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Go(ShellViewModel shell, PageRequest request)
    {
        Task<bool> moved = shell.Navigator.GoAsync(request);
        Assert.IsTrue(BoardWindow.WaitFor(() => moved.IsCompleted, s_limit), $"The navigator did not finish showing {request}.");
        Assert.IsTrue(moved.Result, $"The navigator did not show {request}.");
        Dispatcher.UIThread.RunJobs();
    }

    // A control that writes: off, and saying the line; a row only when not.
    private static void Off(List<string> rows, string what, bool on, string said, string line)
    {
        if (on || said != line)
        {
            rows.Add($"{what}: on {on}, says \"{said}\"");
        }
    }

    // Each button shown and off, its description the line.
    private static void Buttons(List<string> rows, Window window, IEnumerable<string> names, string line)
    {
        Dispatcher.UIThread.RunJobs();
        foreach (string name in names)
        {
            Button? button = window.GetVisualDescendants().OfType<Button>().FirstOrDefault(item => item.Name == name && item.IsEffectivelyVisible);
            if (button is null)
            {
                rows.Add($"{name}: not shown");
                continue;
            }

            Off(rows, name, button.IsEffectivelyEnabled, AutomationProperties.GetHelpText(button) ?? string.Empty, line);
        }
    }

    // The page's questions as the window asks them, but Browse... in a
    // version's edit mode gets the file the test chose.
    private sealed class FileChooser(IPageInteractions window, string file) : IPageInteractions
    {
        public Task<SaveChoice> AskToSaveAsync(string title, string hint) => window.AskToSaveAsync(title, hint);

        public Task<bool> OpenLinkAsync(Uri address) => window.OpenLinkAsync(address);

        public Task<bool> ConfirmDeleteManuscriptAsync(string title) => window.ConfirmDeleteManuscriptAsync(title);

        public Task<string?> ChooseVersionFileAsync() => Task.FromResult<string?>(file);

        public Task<bool> OpenVersionFileAsync(string path) => window.OpenVersionFileAsync(path);

        public Task<bool> ConfirmDeleteVersionAsync(string question) => window.ConfirmDeleteVersionAsync(question);

        public Task<bool> ConfirmOpenProgramAsync(string path) => window.ConfirmOpenProgramAsync(path);

        public Task<bool> ConfirmDeleteSubmissionAsync(string question) => window.ConfirmDeleteSubmissionAsync(question);
    }

    // The app's lifetime as a stand-in: the main window is shown in Light,
    // and an end is not made.
    private sealed class LightHost : IWindowStartupHost
    {
        public void ShowMainWindow(Window window)
        {
            window.RequestedThemeVariant = ThemeVariant.Light;
            window.Show();
        }

        public void Shutdown(int exitCode)
        {
        }
    }
}
