using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Errors;
using PaperRoute.Desktop.Library;
using PaperRoute.Desktop.Modal.DeleteManuscript;
using PaperRoute.Desktop.Startup.OwnLibrary;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Fixtures.Recovery;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.Platform;
using PaperRoute.Desktop.Tests.Startup;
using PaperRoute.Desktop.Tests.Startup.OwnLibrary;
using PaperRoute.Desktop.Tests.Updates;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Authors;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup;
using PaperRoute.ViewModels.Startup.OwnLibrary;
using PaperRoute.ViewModels.Updates;

namespace PaperRoute.Desktop.Tests.Shell;

// A walk through the second wave's joined app, the way a person goes through
// it, across the pieces: Add Manuscript with a journal from the chooser and a
// new author; Delete from a card and from the page's More menu after the typed
// word; Backup, a change, and Restore with the typed word; a failed save and
// the close; an error on the interface thread and Keep Working; the update
// offer, its close step and the held window; and a person's own library, which
// writes nothing. Headless, in the app's own window, over the example library
// written to a folder of the test's own in the temporary folder (a person's
// own library in a temporary profile); what was saved is read back from the
// disk. The pickers, the relauncher and the updater are the tests' stand-ins.
[TestClass]
public sealed class WaveTwoWalkTests : StorageCheckedTests
{
    private const string Methods = "Fictional Journal of Research Methods";

    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(30);

    private string _root = string.Empty;

    private string DataFolder => Path.Combine(_root, "data");

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-WaveTwoWalk-" + Guid.NewGuid().ToString("N"));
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

    // (a) and (b) The example: + Add Manuscript on the Board opens the new
    // page; a title is typed and a journal chosen through the chooser; Save
    // puts the card on the Board's Pipeline shelf and the row in the Library
    // table, and the record with its journal link in the file on disk. Then,
    // on that manuscript, a new person is added in the Authors section and
    // saved: the manuscript and the author file read back from the disk hold
    // them.
    [TestMethod]
    public void AManuscriptAddedOnTheBoardGetsAJournalAndANewAuthorOnDisk()
    {
        const string Title = "A Walked Study of Coastal Fog";
        using DiskLibrarySession session = OpenExample();
        Guid methods = session.ReadAuthorLibrary().Journals.Single(journal => journal.Name == Methods).Id;
        int authorsBefore = session.ReadAuthorLibrary().Authors.Count;

        (string[] facts, Guid id) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, variant: ThemeVariant.Light);
            var facts = new List<string>();
            window.Click(window.Board.Find<Button>("AddButton"));
            Assert.IsTrue(BoardWindow.WaitFor(() => window.Board.Shell.Navigator.CurrentPage is ManuscriptEditorViewModel { IsNewManuscript: true }, s_limit),
                "+ Add Manuscript did not open the new page.");
            Dispatcher.UIThread.RunJobs();
            Guid made = window.Page.Copy.Working.Id;
            facts.Add("new page " + window.Page.IsNewManuscript);

            window.TypeInTitle(Title);
            window.Click(window.Part<Button>("NewChooseFromLibrary"));
            Dispatcher.UIThread.RunJobs();
            OverviewSection overview = (OverviewSection)window.Page.SelectedSection!;
            overview.Chooser.SelectedMatch = overview.Chooser.Matches.Single(choice => choice.Id == methods);
            window.Click(In<Button>(window, "NewChooserHost", "ChooseJournal"));
            Dispatcher.UIThread.RunJobs();
            facts.Add("journal box " + window.Part<TextBox>("NewJournalBox").Text);
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            facts.Add($"saved: new {window.Page.IsNewManuscript}, unsaved {window.Page.HasUnsavedWork}, in the library {session.Find(made) is not null}");

            window.Go(new PageRequest(PageKey.Board));
            CardViewModel card = window.Board.Board.Shelves.SelectMany(shelf => shelf.Cards).Single(item => item.Id == made);
            bool shown = window.Window.GetVisualDescendants().OfType<ShelfView>().Where(shelf => shelf.IsEffectivelyVisible)
                .SelectMany(shelf => shelf.CardViews()).Any(view => (view.DataContext as CardViewModel)?.Id == made);
            facts.Add($"card {card.Title} on {card.Location}, shown {shown}");

            window.Go(new PageRequest(PageKey.Library));
            var library = (LibraryViewModel)window.Window.GetVisualDescendants().OfType<LibraryView>().Single(view => view.IsEffectivelyVisible).DataContext!;
            Assert.IsTrue(BoardWindow.WaitFor(() => library.Rows.Any(row => row.Title == Title), s_limit), "The Library table does not list the new manuscript.");
            facts.Add("library rows " + library.Rows.Count);

            // (b) A new person in the Authors section, by the keys a person uses.
            window.Go(new PageRequest(PageKey.Manuscript, made, AuthorsSection.SectionKey));
            window.Click(window.Part<Button>("AddAuthor"));
            window.Click(window.Part<Button>("NewPersonButton"));
            Dispatcher.UIThread.RunJobs();
            Keyboard.Type(window.Window, "Casey");
            window.Press(Key.Enter);
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            facts.Add("authors saved, unsaved " + window.Page.HasUnsavedWork);
            return (facts.ToArray(), made);
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "new page True",
                "journal box " + Methods,
                "saved: new False, unsaved False, in the library True",
                $"card {Title} on Pipeline, shown True",
                "library rows 8",
                "authors saved, unsaved False",
            },
            facts,
            string.Join(Environment.NewLine, facts));
        using DiskLibrarySession reread = ReadBack();
        Manuscript saved = reread.Manuscripts.Single(manuscript => manuscript.Id == id);
        Assert.AreEqual((Title, Methods, (Guid?)methods), (saved.Title, saved.TargetJournal, saved.TargetJournalId), "The record on disk lacks its title or its journal link.");
        AuthorLibraryData authors = new AuthorLibraryRepository(DataFolder).Load();
        Assert.HasCount(authorsBefore + 1, authors.Authors, "The author file does not hold exactly one more person.");
        AuthorRecord person = authors.Authors.Single(author => author.GivenName == "Casey");
        Assert.AreEqual(person.Id, saved.Authors.Last().AuthorId, "The manuscript on disk does not name the new person last.");
    }

    // (c) Delete... on a card's menu, after DELETE is typed in its window: the
    // card and its record go, on disk too; then Delete Manuscript... in another
    // manuscript's More menu, after the typed word, goes back to the Board.
    // Every other record is still in the file.
    [TestMethod]
    public void DeleteFromACardAndFromThePageRemovesOnlyThoseTwoRecords()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript[] pipeline = [.. session.Manuscripts.Where(manuscript => manuscript.Location == ManuscriptLocation.Pipeline).Take(2)];
        Guid[] kept = [.. session.Manuscripts.Select(manuscript => manuscript.Id).Where(id => id != pipeline[0].Id && id != pipeline[1].Id)];

        string[] facts = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, variant: ThemeVariant.Light);
            var facts = new List<string>();
            CardView card = window.Board.Card("PipelineShelf", pipeline[0].Title);
            card.OpenMoreMenu();
            Dispatcher.UIThread.RunJobs();
            MenuItem delete = card.MoreMenu.Items.OfType<MenuItem>().Single(item => (string?)item.Header == "Delete...");
            delete.Focus(NavigationMethod.Directional);
            window.Board.Press(Key.Enter);
            DeleteManuscriptWindow asked = TypedWordWindow(window);
            Button confirm = Part<Button>(asked, "Delete");
            facts.Add("card: Delete Manuscript before the word " + confirm.IsEffectivelyEnabled);
            Keyboard.Type(asked, "DELETE");
            Dispatcher.UIThread.RunJobs();
            confirm.Focus(NavigationMethod.Tab);
            PageWindow.KeyDown(asked, Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => session.Find(pipeline[0].Id) is null, s_limit), "The card's record was not deleted.");
            Dispatcher.UIThread.RunJobs();
            facts.Add($"card: gone {window.Board.Board.Shelves.SelectMany(shelf => shelf.Cards).All(item => item.Id != pipeline[0].Id)}, notice {window.Board.Shell.Notice}");

            window.Go(new PageRequest(PageKey.Manuscript, pipeline[1].Id));
            Button more = window.Part<Button>("More");
            window.Click(more);
            Dispatcher.UIThread.RunJobs();
            MenuItem pageDelete = ((MenuFlyout)more.Flyout!).Items.OfType<MenuItem>().Single(item => item.Name == "DeleteManuscript");
            facts.Add("page: Delete Manuscript... on " + pageDelete.IsEffectivelyEnabled);
            pageDelete.Command!.Execute(null);
            DeleteManuscriptWindow second = TypedWordWindow(window);
            Part<TextBox>(second, "Confirm").Text = "DELETE";
            Dispatcher.UIThread.RunJobs();
            Part<Button>(second, "Delete").Focus(NavigationMethod.Tab);
            PageWindow.KeyDown(second, Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => window.Board.Shell.Navigator.Current?.Page == PageKey.Board, s_limit), "The Board did not show after the page's delete.");
            Dispatcher.UIThread.RunJobs();
            facts.Add($"page: on {window.Board.Shell.Navigator.Current?.Page}, notice {window.Board.Shell.Notice}");
            return facts.ToArray();
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "card: Delete Manuscript before the word False",
                $"card: gone True, notice Deleted \"{pipeline[0].Title}\".",
                "page: Delete Manuscript... on True",
                $"page: on Board, notice Deleted \"{pipeline[1].Title}\".",
            },
            facts,
            string.Join(Environment.NewLine, facts));
        using DiskLibrarySession reread = ReadBack();
        CollectionAssert.AreEquivalent(kept, reread.Manuscripts.Select(manuscript => manuscript.Id).ToArray(), "The file does not hold exactly the other records.");
    }

    // (d) Backup Library... to a file; a title changed and saved; Restore
    // Backup... with RESTORE typed: the restart is asked of the relauncher and
    // this copy ends; the library's files are the backup's again; the
    // emergency ZIP of the library replaced is in the data folder's backups;
    // and the window then closes asking nothing. The clock and the ids are
    // fixed, as ImportExportDiskTests fixes them, so the bytes compare.
    [TestMethod]
    public void BackupThenAChangeThenRestoreGivesBackTheBackedUpLibrary()
    {
        using var clock = new FixedClock(new DateTimeOffset(2026, 12, 11, 10, 15, 0, TimeSpan.Zero));
        Func<Guid> ids = PlatformServices.NewId;
        int next = 0;
        PlatformServices.NewId = () => new Guid(Interlocked.Increment(ref next), 0, 0, new byte[8]);
        try
        {
            using DiskLibrarySession session = OpenExample();
            Manuscript paper = session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.Pipeline);
            string zip = Path.Combine(_root, "out", "walk-backup.zip");
            Directory.CreateDirectory(Path.GetDirectoryName(zip)!);
            string backups = Path.Combine(DataFolder, "backups");
            var dialogs = new PaperRoute.Desktop.Tests.ImportExport.ScriptedDialogs { Destination = zip, BackupToRestore = zip, Typed = "RESTORE" };
            var relauncher = new FakeRelauncher();
            Dictionary<string, string>? atBackup = null;
            Dictionary<string, string>? changed = null;
            string[] emergencyBefore = Directory.Exists(backups) ? Directory.GetFiles(backups) : [];

            (string[] facts, int ends, bool closedAtOnce) = Headless.Run(() =>
            {
                using PageWindow window = PageWindow.Show(session, variant: ThemeVariant.Light);
                ShellViewModel shell = window.Board.Shell;
                shell.WindowDialogs = dialogs;
                var facts = new List<string>();

                window.Go(new PageRequest(PageKey.ImportExport));
                var importExport = (ImportExportViewModel)shell.CurrentPage;
                Run(importExport.BackupCommand.ExecuteAsync(null));
                facts.Add($"backup: file {File.Exists(zip)}, line {shell.Notice.StartsWith(ImportExportViewModel.BackedUpLead, StringComparison.Ordinal)}");
                atBackup = LibraryHashes();

                window.Go(new PageRequest(PageKey.Manuscript, paper.Id));
                window.TypeInTitle(" (changed after the backup)");
                window.Click(window.Part<Button>("Save"));
                window.WaitForSave();
                changed = LibraryHashes();

                window.Go(new PageRequest(PageKey.ImportExport));
                int ended = 0;
                importExport.Restart = new RestoreRestart(new HandOver(relauncher), [], () => ended++);
                Run(importExport.RestoreCommand.ExecuteAsync(null));
                Assert.IsTrue(BoardWindow.WaitFor(() => ended > 0, s_limit), "The restart did not end this copy.");
                facts.Add($"restore: confirmed {dialogs.Confirmations.Single().IsConfirmed}, handing over {shell.IsHandingOver}, restart asked {string.Join(" ", relauncher.Calls.Select(call => call.Call))}");
                ValueTask<bool> close = shell.CloseAsync(CloseKind.Ordinary);
                return (facts.ToArray(), ended, close.IsCompletedSuccessfully && close.Result);
            });

            CollectionAssert.AreEqual(
                new[] { "backup: file True, line True", "restore: confirmed True, handing over True, restart asked replacement" },
                facts,
                string.Join(Environment.NewLine, facts));
            Assert.AreEqual(1, ends, "This copy was not ended once.");
            Assert.IsTrue(closedAtOnce, "The close after the restore did not go through at once.");
            Assert.AreNotEqual(Describe(atBackup!), Describe(changed!), "The change after the backup did not reach the disk.");
            Assert.AreEqual(Describe(atBackup!), Describe(LibraryHashes()), "The restored library is not the one backed up.");
            Assert.IsTrue(
                Directory.GetFiles(backups, "*.zip").Except(emergencyBefore).Any(),
                "No emergency ZIP of the library replaced was kept.");
        }
        finally
        {
            PlatformServices.NewId = ids;
        }
    }

    // (e) A save that fails (a folder in the way of the save's temporary
    // file): the page keeps its edits and says it could not save. Then the
    // window's close: the question shows; with the way cleared, Yes saves
    // and the window closes; the title is on disk.
    [TestMethod]
    public void AFailedSaveThenACloseAsksSavesAndCloses()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.Pipeline);
        string title = paper.Title + " (saved at the close)";
        string blocker = Path.Combine(DataFolder, "manuscripts.tmp");

        string[] facts = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id, ThemeVariant.Light);
            var facts = new List<string>();
            bool closed = false;
            window.Window.Closed += (_, _) => closed = true;
            window.TypeInTitle(" (saved at the close)");
            Directory.CreateDirectory(blocker);
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            facts.Add($"failed: unsaved {window.Page.HasUnsavedWork}, line {window.Board.Shell.Notice.StartsWith(LibrarySaveReport.CouldNotSaveText.TrimEnd('.'), StringComparison.Ordinal)}");

            Directory.Delete(blocker);
            window.Window.Close();
            Window question = window.WaitForQuestion() ?? throw new AssertFailedException("The close did not ask.");
            facts.Add("asked " + question.Title);
            window.Answer(Key.Y);
            BoardWindow.WaitFor(() => closed, s_limit);
            facts.Add("closed " + closed);
            return facts.ToArray();
        });

        CollectionAssert.AreEqual(new[] { "failed: unsaved True, line True", "asked Unsaved Changes", "closed True" }, facts, string.Join(Environment.NewLine, facts));
        using DiskLibrarySession reread = ReadBack();
        Assert.AreEqual(title, reread.Manuscripts.Single(manuscript => manuscript.Id == paper.Id).Title, "The title saved at the close is not on disk.");
    }

    // (f) An error thrown on the interface thread while a manuscript shows:
    // the problem window opens over the main window, a report is written
    // under the test's own folder, and Keep Working (Enter) leaves the page
    // usable: a title typed afterwards is saved to disk.
    [TestMethod]
    public void AnErrorShowsTheProblemWindowAndKeepWorkingLeavesThePageUsable()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.Pipeline);
        string title = paper.Title + " (after the problem)";
        string reportRoot = Path.Combine(_root, "profile");
        Directory.CreateDirectory(reportRoot);
        string? rootBefore = StorageEnvironment.RootOverride;
        var ended = new List<int>();
        string[] facts;
        StorageEnvironment.RootOverride = reportRoot;
        try
        {
            facts = Headless.Run(() =>
            {
                using PageWindow window = PageWindow.Show(session, paper.Id, ThemeVariant.Light);
                var facts = new List<string>();
                using var errors = new InterfaceErrors(() => window.Window, ended.Add) { OpenActions = new RecordingOpenActions() };
                errors.HookOn(new ErrorReports(() => reportRoot), () => InterfaceErrors.SceneOf(window.Board.Shell, session, reportRoot));
                Dispatcher.UIThread.Post(() => throw new InvalidOperationException("The walk's probe broke."));
                Assert.IsTrue(BoardWindow.WaitFor(() => window.Window.OwnedWindows.OfType<UnexpectedErrorWindow>().Any(), s_limit), "The problem window did not open.");
                Dispatcher.UIThread.RunJobs();
                UnexpectedErrorWindow problem = window.Window.OwnedWindows.OfType<UnexpectedErrorWindow>().Single();
                facts.Add("problem window " + problem.IsVisible);
                PageWindow.KeyDown(problem, Key.Enter);
                Assert.IsTrue(BoardWindow.WaitFor(() => errors.Handling is { IsShowing: false }, s_limit), "Keep Working did not end the problem window.");
                Dispatcher.UIThread.RunJobs();

                window.TypeInTitle(" (after the problem)");
                window.Click(window.Part<Button>("Save"));
                window.WaitForSave();
                facts.Add($"after: page {window.Board.Shell.Navigator.Current?.Page}, unsaved {window.Page.HasUnsavedWork}");
                return facts.ToArray();
            });
        }
        finally
        {
            StorageEnvironment.RootOverride = rootBefore;
        }

        CollectionAssert.AreEqual(new[] { "problem window True", "after: page Manuscript, unsaved False" }, facts, string.Join(Environment.NewLine, facts));
        Assert.IsEmpty(ended, "The error ended the app.");
        string[] reports = [.. Directory.GetFiles(reportRoot, "*", SearchOption.AllDirectories)
            .Where(path => string.Equals(Path.GetFileName(Path.GetDirectoryName(path)), "logs", StringComparison.Ordinal))];
        Assert.HasCount(1, reports, "One report under the test's folder.");
        StringAssert.Contains(File.ReadAllText(reports[0]), "The walk's probe broke.");
        using DiskLibrarySession reread = ReadBack();
        Assert.AreEqual(title, reread.Manuscripts.Single(manuscript => manuscript.Id == paper.Id).Title, "The title typed after Keep Working is not on disk.");
    }

    // (g) A newer version from the stand-in updater: the offer shows; Update
    // now runs the close step, which asks about the page's unsaved title (Yes
    // saves it); while the download runs the window is held (a typed letter,
    // a move and a close do nothing); then the release is applied and this
    // copy ends once, handing over, so the window's close asks nothing.
    [TestMethod]
    public void AnUpdateAsksItsCloseStepHoldsTheWindowAndRestarts()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.Pipeline);
        string title = paper.Title + " (saved for the update)";

        (string[] facts, string[] steps, int ends) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id, ThemeVariant.Light);
            ShellViewModel shell = window.Board.Shell;
            var facts = new List<string>();
            var held = new TaskCompletionSource();
            var updates = new FakeUpdates { HeldDownload = held };
            int ended = 0;
            UpdateOfferViewModel offer = shell.OfferUpdatesFrom(updates, () => ended++);
            Run(offer.CheckAsync(interactive: false));
            facts.Add("offer shown " + shell.NoticeStrip.StandingNotices.Any(notice => notice.Key == UpdateOfferViewModel.NoticeKey));

            window.TypeInTitle(" (saved for the update)");
            Task update = shell.UpdateCommand.ExecuteAsync(null);
            Window question = window.WaitForQuestion() ?? throw new AssertFailedException("The update's close step did not ask about the page.");
            facts.Add("asked " + question.Title);
            window.Answer(Key.Y);
            Assert.IsTrue(BoardWindow.WaitFor(() => updates.Steps.Contains("download"), s_limit), "The download did not start.");
            Dispatcher.UIThread.RunJobs();

            string before = window.Page.Copy.Working.Title ?? string.Empty;
            Keyboard.Type(window.Window, "q");
            Task<bool> move = shell.Navigator.GoAsync(new PageRequest(PageKey.Library));
            ValueTask<bool> close = shell.CloseAsync(CloseKind.Ordinary);
            Dispatcher.UIThread.RunJobs();
            facts.Add($"held {shell.IsWindowHeld}: typed {window.Page.Copy.Working.Title != before}, moved {move.IsCompleted && move.Result}, closes {close.IsCompleted && close.Result}");

            held.SetResult();
            Assert.IsTrue(BoardWindow.WaitFor(() => update.IsCompleted, s_limit), "The update did not end.");
            Dispatcher.UIThread.RunJobs();
            ValueTask<bool> last = shell.CloseAsync(CloseKind.Ordinary);
            facts.Add($"after: handing over {shell.IsHandingOver}, close at once {last.IsCompletedSuccessfully && last.Result}");
            return (facts.ToArray(), updates.Steps.ToArray(), ended);
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "offer shown True",
                "asked Unsaved Changes",
                "held True: typed False, moved False, closes False",
                "after: handing over True, close at once True",
            },
            facts,
            string.Join(Environment.NewLine, facts));
        CollectionAssert.AreEqual(new[] { "check", "download", "apply" }, steps);
        Assert.AreEqual(1, ends, "This copy was not ended once.");
        using DiskLibrarySession reread = ReadBack();
        Assert.AreEqual(title, reread.Manuscripts.Single(manuscript => manuscript.Id == paper.Id).Title, "The close step's save is not on disk.");
    }

    // (h) A person's own library, a copy of the example's files in a
    // temporary profile, opened by a person's start: every writing control of
    // this wave is off with the look-only line; Restore Backup... is on (not
    // run); Backup Library... writes its archive outside the profile; and the
    // profile's files are unchanged, byte for byte.
    [TestMethod]
    public void APersonsOwnLibraryRefusesEveryWriteOfTheWaveAndKeepsItsFiles()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.Empty();
        folder.Ready();
        string source = Path.Combine(_root, "example");
        LargeLibraryFixture.WriteExample(source);
        foreach (string file in Directory.GetFiles(Path.Combine(source, "data")))
        {
            File.Copy(file, Path.Combine(folder.DataFolder, Path.GetFileName(file)));
        }

        string zip = Path.Combine(_root, "out", "own.zip");
        Directory.CreateDirectory(Path.GetDirectoryName(zip)!);
        SortedDictionary<string, string> before = folder.Hashes();
        ILibrarySession? opened = null;
        string[] off;
        string[] on;
        try
        {
            (off, on) = Headless.Run(() =>
            {
                var steps = new DesktopWindowStartup(new RecordingHost(), folder.Hold, ready => folder.Open(ready), folder.Step(),
                    failure => throw new AssertFailedException(failure.Heading), () => false);
                Task<bool> run = WindowStartup.RunAsync(steps, false);
                Assert.IsTrue(BoardWindow.WaitFor(() => run.IsCompleted, s_limit), "Start-up did not end.");
                Assert.IsTrue(run.Result, "Start-up ended without its main window.");
                opened = steps.Session;
                MainWindow window = steps.Window ?? throw new AssertFailedException("No main window was shown.");
                ShellViewModel shell = steps.Shell!;
                ILibrarySession session = steps.Session!;
                Dispatcher.UIThread.RunJobs();
                shell.WindowDialogs = new PaperRoute.Desktop.Tests.ImportExport.ScriptedDialogs { Destination = zip };
                var offRows = new List<string>();
                var onRows = new List<string>();
                try
                {
                    Button add = window.FindControl<BoardView>("BoardView")!.FindControl<Button>("AddButton")!;
                    offRows.Add($"Board Add Manuscript: {add.IsEffectivelyEnabled} {ToolTip.GetTip(add)}");
                    Manuscript pipeline = session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.Pipeline);
                    CardViewModel card = shell.Board.Shelves.SelectMany(shelf => shelf.Cards).First(item => item.Id == pipeline.Id);
                    offRows.Add($"card Delete: {card.CanAct(CardAction.Delete)} {card.OffReason(CardAction.Delete)}");
                    offRows.Add($"card Move to File Drawer: {card.CanAct(CardAction.MoveToFileDrawer)} {card.OffReason(CardAction.MoveToFileDrawer)}");

                    Go(shell, new PageRequest(PageKey.Manuscript, pipeline.Id));
                    var page = (ManuscriptEditorViewModel)shell.CurrentPage;
                    offRows.Add($"page Delete: {page.CanDeleteManuscript} {page.WhyNoDelete}");
                    OverviewSection overview = page.Sections.OfType<OverviewSection>().Single();
                    offRows.Add($"Overview journal chooser: {overview.Chooser.WhyOff.Length == 0} {overview.WhyNoWrite}");
                    Go(shell, new PageRequest(PageKey.Manuscript, pipeline.Id, AuthorsSection.SectionKey));
                    Button addAuthor = window.GetVisualDescendants().OfType<Button>().First(button => button.Name == "AddAuthor" && button.IsEffectivelyVisible);
                    offRows.Add($"Authors Add Author: {addAuthor.IsEffectivelyEnabled} {page.Sections.OfType<AuthorsSection>().Single().ReadOnlyLine}");

                    Go(shell, new PageRequest(PageKey.ImportExport));
                    var importExport = (ImportExportViewModel)shell.CurrentPage;
                    offRows.Add($"Import & Export Add Manuscript: {importExport.AddManuscriptCommand.CanExecute(null)} {importExport.AddManuscriptRow.WhyOff}");
                    onRows.Add($"Restore Backup: {importExport.RestoreCommand.CanExecute(null)}");
                    Run(importExport.BackupCommand.ExecuteAsync(null));
                    onRows.Add($"Backup: {File.Exists(zip)} {shell.Notice.StartsWith(ImportExportViewModel.BackedUpLead, StringComparison.Ordinal)}");
                    onRows.Add("standing " + string.Join(" | ", shell.NoticeStrip.StandingNotices.Select(notice => notice.Text)));
                }
                finally
                {
                    window.Close();
                    Dispatcher.UIThread.RunJobs();
                }

                return (offRows.ToArray(), onRows.ToArray());
            });
        }
        finally
        {
            SessionStart.EndLibrary(opened);
        }

        string look = LibraryWrites.LookOnlyLine;
        CollectionAssert.AreEqual(
            new[]
            {
                $"Board Add Manuscript: False {look}",
                $"card Delete: False {look}",
                $"card Move to File Drawer: False {look}",
                $"page Delete: False {look}",
                $"Overview journal chooser: False {look}",
                $"Authors Add Author: False {look}",
                $"Import & Export Add Manuscript: False {look}",
            },
            off,
            string.Join(Environment.NewLine, off));
        CollectionAssert.AreEqual(new[] { "Restore Backup: True", "Backup: True True", "standing " + look }, on, string.Join(Environment.NewLine, on));
        StorageFixture.AssertSame(before, folder.Hashes(), "The own library's files changed.");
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
        new(DataFolder, Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);

    // The example as a new session reads it from the disk.
    private DiskLibrarySession ReadBack()
    {
        DiskLibrarySession session = Example();
        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult(), "The example could not be read back.");
        return session;
    }

    // The library's files, as ImportExportDiskTests compares them: the data
    // folder's library files (not the safety copies or the backups) and every
    // managed file, with their SHA-256.
    private Dictionary<string, string> LibraryHashes()
    {
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string name in new[] { "manuscripts.json", "authors.json", "citations.json" })
        {
            string path = Path.Combine(DataFolder, name);
            if (File.Exists(path))
            {
                hashes["data/" + name] = Hash(path);
            }
        }

        string managed = Path.Combine(_root, "library");
        if (Directory.Exists(managed))
        {
            foreach (string path in Directory.GetFiles(managed, "*", SearchOption.AllDirectories))
            {
                hashes["library/" + Path.GetRelativePath(managed, path).Replace('\\', '/')] = Hash(path);
            }
        }

        return hashes;
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private static string Describe(Dictionary<string, string> hashes) =>
        string.Join(Environment.NewLine, hashes.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Key + " " + pair.Value));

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

    // The typed-word window the main window owns, once it shows.
    private static DeleteManuscriptWindow TypedWordWindow(PageWindow window)
    {
        Assert.IsTrue(BoardWindow.WaitFor(() => window.Window.OwnedWindows.OfType<DeleteManuscriptWindow>().Any(), s_limit), "The typed-word window did not open.");
        Dispatcher.UIThread.RunJobs();
        return window.Window.OwnedWindows.OfType<DeleteManuscriptWindow>().Single();
    }

    private static T Part<T>(Window window, string name)
        where T : Control =>
        window.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name)
        ?? throw new AssertFailedException($"The window has no {typeof(T).Name} named {name}.");

    // A part of the chooser under one host on the new page.
    private static T In<T>(PageWindow window, string host, string name)
        where T : Control =>
        window.Part<Panel>(host).GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name)
        ?? throw new AssertFailedException($"{host} has no {typeof(T).Name} named {name}.");

    // The app's lifetime as a recording stand-in: the main window is shown in
    // Light, and an end is recorded, not made.
    private sealed class RecordingHost : IWindowStartupHost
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
