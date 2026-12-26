using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.ManuscriptPage.NewManuscript;
using PaperRoute.Desktop.Tests.Platform;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.ImportExport;

// The Import & Export page's model (#434, build 19): today's sections and
// words (Form1.Shell.vb:1936-2010), and Backup, Restore and Explore an
// Example Library as Form1.vb:4115-4577 and Form1.Example.vb run them, over a
// library in memory whose archive work answers as each test says
// (ArchiveSession), with the window's pickers and the Restore confirmation
// answered by the test (ScriptedDialogs). Nothing is written.
[TestClass]
public sealed class ImportExportModelTests : StorageCheckedTests
{
    // The page's frame and its five sections in today's order and words,
    // headings upper-case; the example leaves out Learn and teach.
    [TestMethod]
    public void ThePageHasTodaysSectionsInTodaysWords()
    {
        using var own = new ArchiveSession(LibraryKind.Own);
        ImportExportViewModel page = new ImportExportHarness(own).Page;

        Assert.AreEqual("Import & Export", page.Title);
        Assert.AreEqual("Every way of bringing work into PaperRoute or taking it out, and what each one keeps.", page.Description);
        CollectionAssert.AreEqual(
            new[] { "BRING WORK IN", "TAKE WORK OUT", "KEEP RECORDS CURRENT", "LEARN AND TEACH", "KEEP IT SAFE" },
            page.Sections.Select(section => section.Heading).ToArray());
        CollectionAssert.AreEqual(
            new[]
            {
                "Import Spreadsheet...", "Import BibTeX / RIS...", "ORCID Works...", "Add Manuscript...", "Get Import Template...",
                "Export Library to Excel...", "Export Library as BibTeX...", "Export Library as RIS...", "Publication & CV Export...",
                "Check for Publications...", "Fill Blanks from Crossref...",
                "Explore an Example Library...",
                "Backup Library...", "Restore Backup...",
            },
            page.Sections.SelectMany(section => section.Rows).Select(row => row.Text).ToArray());
        Assert.AreEqual("A ZIP of the complete library, including files PaperRoute manages. The only format that keeps everything.", page.BackupRow.Description);
        Assert.AreEqual("Replaces the current library with a backup after showing what it contains. A safety backup of the current library is made first.", page.RestoreRow.Description);

        using var example = new ArchiveSession(LibraryKind.Example);
        CollectionAssert.DoesNotContain(new ImportExportHarness(example).Page.Sections.Select(section => section.Heading).ToList(), "LEARN AND TEACH",
            "The example's own window offers the example, as today's does not.");
    }

    // A command a later build brings would be in its place, off, naming its
    // issue. None is left: the last was Import Spreadsheet (IMPORTSHEET).
    [TestMethod]
    public void NoCommandWaitsForALaterBuild()
    {
        using var session = new ArchiveSession();
        ImportExportViewModel page = new ImportExportHarness(session).Page;

        ImportExportRow[] later = [.. page.Sections.SelectMany(section => section.Rows).Where(row => !row.IsBuilt)];
        Assert.IsEmpty(later, string.Join(", ", later.Select(row => row.Text)));
        Assert.IsTrue(page.ImportSpreadsheetRow.IsBuilt, "Import Spreadsheet... is still waiting for its build."); // IMPORTSHEET
        Assert.IsTrue(page.PublicationCheckRow.IsBuilt, "Check for Publications... is still waiting for its build."); // PUBCHECK
        Assert.IsTrue(page.AddManuscriptRow.IsBuilt, "Add Manuscript... is still waiting for its build.");
        Assert.IsTrue(page.OrcidWorksRow.IsBuilt && page.OrcidWorksRow.Command.CanExecute(null), "ORCID Works... is still waiting for its build.");
    }

    // Add Manuscript... (Form1.Shell.vb:1982) opens the manuscript page in its
    // new state, as the Board's + Add Manuscript does, through the navigator.
    [TestMethod]
    public async Task AddManuscriptOpensTheNewManuscriptPage()
    {
        var session = new NewPageSession(Papers.Paper("A Study Already Here"));
        var navigator = new Navigator(PageCatalog.Standard, session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(await navigator.GoAsync(new PageRequest(PageKey.Board)));
        Assert.IsTrue(await navigator.GoAsync(new PageRequest(PageKey.ImportExport)));
        var page = (ImportExportViewModel)navigator.CurrentPage!;
        ImportExportRow row = page.Sections.SelectMany(section => section.Rows).Single(item => item.Text == "Add Manuscript...");
        (bool on, string why) = (row.Command.CanExecute(null), row.WhyOff);

        await page.AddManuscriptCommand.ExecuteAsync(null);

        Assert.AreSame(page.AddManuscriptRow, row);
        Assert.AreEqual((true, string.Empty), (on, why));
        Assert.AreEqual(PageKey.Manuscript, navigator.Current?.Page);
        Assert.IsTrue(navigator.Current?.IsNew == true, "Add Manuscript... did not ask for a new manuscript.");
        Assert.IsTrue(navigator.CurrentPage is ManuscriptEditorViewModel { IsNewManuscript: true }, "The page is not in its new state.");
        Assert.HasCount(1, session.Store.Manuscripts, "Opening the new page wrote a record.");
    }

    // Off where the library cannot be written, saying why: the read-only line
    // on a snapshot, the busy line while library work runs; on a person's own
    // library, which saves since 1.1.0-preview.1, it is on.
    [TestMethod]
    public void AddManuscriptIsOffWhereTheLibraryCannotBeWritten()
    {
        using var own = new ArchiveSession(LibraryKind.Own) { IsReadOnly = false };
        using var snapshot = new ArchiveSession(LibraryKind.Snapshot);
        var rows = new List<(bool, string)>();
        foreach (ArchiveSession session in new[] { own, snapshot })
        {
            ImportExportViewModel page = new ImportExportHarness(session).Page;
            rows.Add((page.AddManuscriptCommand.CanExecute(null), page.AddManuscriptRow.WhyOff));
        }

        var busy = new NewPageSession(Papers.Paper("A Study Already Here"));
        var navigator = new Navigator(PageCatalog.Standard, busy, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(navigator.GoAsync(new PageRequest(PageKey.ImportExport)).GetAwaiter().GetResult());
        var shown = (ImportExportViewModel)navigator.CurrentPage!;
        busy.Store.SetBusy(true);
        rows.Add((shown.AddManuscriptCommand.CanExecute(null), shown.AddManuscriptRow.WhyOff));
        busy.Store.SetBusy(false);
        rows.Add((shown.AddManuscriptCommand.CanExecute(null), shown.AddManuscriptRow.WhyOff));

        CollectionAssert.AreEqual(
            new[] { (true, string.Empty), (false, LibraryWrites.ReadOnlyLine), (false, LibrarySaveReport.SavingText), (true, string.Empty) },
            rows);
    }

    // Backup (Form1.vb:4115-4198): the save picker with today's name by the
    // core's clock, the library saved first where it may be, the ZIP
    // written as library work, and today's line after it.
    [TestMethod]
    public async Task BackupSavesFirstThenWritesTheChosenZip()
    {
        using var clock = new FixedClock(new DateTimeOffset(2026, 10, 16, 14, 5, 9, TimeSpan.Zero));
        using var session = new ArchiveSession(LibraryKind.Example) { IsReadOnly = false };
        var dialogs = new ScriptedDialogs();
        var harness = new ImportExportHarness(session, dialogs);

        Assert.IsTrue(harness.Page.BackupCommand.CanExecute(null));
        await harness.Page.BackupCommand.ExecuteAsync(null);

        CollectionAssert.AreEqual(new[] { "PaperRoute_Backup_" + clock.Local.ToString("yyyy-MM-dd_HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".zip" }, dialogs.SuggestedNames);
        CollectionAssert.AreEqual(new[] { "save", "backup backups/chosen.zip" }, session.Calls);
        Assert.AreEqual(
            "Your PaperRoute library was backed up successfully. backups/chosen.zip. The backup contains: native PaperRoute data, Excel library export, managed document files.",
            harness.Log.Last);
        CollectionAssert.Contains(harness.Log.Notices, ImportExportViewModel.BackingUp);
    }

    // A read-only library has nothing unsaved: it is backed up as it is, with
    // no save. A save that fails stops the backup, as today's does.
    [TestMethod]
    public async Task BackupOfAReadOnlyLibrarySavesNothingAndAFailedSaveStopsIt()
    {
        using var readOnly = new ArchiveSession(LibraryKind.Snapshot) { IsReadOnly = true };
        var plain = new ImportExportHarness(readOnly);
        await plain.Page.BackupCommand.ExecuteAsync(null);
        CollectionAssert.AreEqual(new[] { "backup backups/chosen.zip" }, readOnly.Calls);

        using var failing = new ArchiveSession(LibraryKind.Example) { IsReadOnly = false, SaveAnswer = SaveOutcome.Failed("The disk is full.") };
        var harness = new ImportExportHarness(failing);
        await harness.Page.BackupCommand.ExecuteAsync(null);
        CollectionAssert.AreEqual(new[] { "save" }, failing.Calls, "A failed save went on to the backup.");
        Assert.AreEqual(0, ((ScriptedDialogs)harness.Dialogs).SuggestedNames.Count, "The picker opened after a failed save.");
    }

    // No destination chosen (Cancel, or no window): nothing is written. A
    // failure says today's words and the reason.
    [TestMethod]
    public async Task BackupCancelledWritesNothingAndAFailureSaysWhy()
    {
        using var session = new ArchiveSession(LibraryKind.Own);
        var cancelled = new ImportExportHarness(session, new ScriptedDialogs { Destination = null });
        await cancelled.Page.BackupCommand.ExecuteAsync(null);
        Assert.IsEmpty(session.Calls);

        var noWindow = new ImportExportHarness(session, NoWindowDialogs.Instance);
        await noWindow.Page.BackupCommand.ExecuteAsync(null);
        Assert.IsEmpty(session.Calls, "With no window, the picker answered as its Cancel does.");

        session.BackupAnswer = ArchiveOutcome<string>.Failed("Access to the path is denied.");
        var failed = new ImportExportHarness(session);
        await failed.Page.BackupCommand.ExecuteAsync(null);
        Assert.AreEqual("PaperRoute could not create the backup. Access to the path is denied.", failed.Log.Last);
    }

    // Off with no manuscripts (today's "There are no manuscripts to back
    // up."), and while library work runs, saying the busy line; on again
    // when the work ends.
    [TestMethod]
    public void BackupIsOffWithNoManuscriptsAndWhileLibraryWorkRuns()
    {
        using var empty = new ArchiveSession(manuscripts: 0);
        ImportExportViewModel page = new ImportExportHarness(empty).Page;
        Assert.IsFalse(page.BackupCommand.CanExecute(null));
        Assert.AreEqual("There are no manuscripts to back up.", page.BackupRow.WhyOff);

        using var session = new ArchiveSession();
        page = new ImportExportHarness(session).Page;
        session.SetWorking(true);
        (bool backup, bool restore, string why) = (page.BackupCommand.CanExecute(null), page.RestoreCommand.CanExecute(null), page.BackupRow.WhyOff);
        session.SetWorking(false);

        Assert.AreEqual((false, false, LibrarySaveReport.SavingText), (backup, restore, why));
        Assert.IsTrue(page.BackupCommand.CanExecute(null) && page.RestoreCommand.CanExecute(null), "The commands stayed off after the work ended.");
        Assert.IsFalse(page.BackupRow.HasWhyOff);
    }

    // Restore (Form1.vb:4249-4535): the open picker, the backup read, the one
    // confirmation with the preview and the library it replaces, RESTORE
    // typed, then the restore; the line after it, and the restart through the
    // relauncher, whose replacement waits before this copy shuts down.
    [TestMethod]
    public async Task RestoreConfirmsWithTheTypedWordThenRestartsThroughTheRelauncher()
    {
        using var session = new ArchiveSession(LibraryKind.Own, manuscripts: 3);
        var dialogs = new ScriptedDialogs();
        var harness = new ImportExportHarness(session, dialogs);
        var relauncher = new FakeRelauncher();
        int shutdowns = 0;
        harness.Page.Restart = new RestoreRestart(new HandOver(relauncher), ["--example"], () => shutdowns++);

        await harness.Page.RestoreCommand.ExecuteAsync(null);
        Assert.AreEqual(0, shutdowns, "The shutdown ran before the interface thread took it.");
        harness.Dispatcher.RunAll();

        CollectionAssert.AreEqual(new[] { "inspect backups/chosen.zip", "restore backups/chosen.zip" }, session.Calls);
        RestoreConfirmationViewModel asked = dialogs.Confirmations.Single();
        Assert.IsTrue(asked.RequiresTypedWord && asked.IsConfirmed);
        Assert.AreEqual("Your library now: 3 manuscripts." + Environment.NewLine + "This backup has 1 fewer manuscript than your library now.", asked.CurrentLibrary);
        Assert.AreEqual("replacement", relauncher.Calls.Single().Call);
        CollectionAssert.AreEqual(new[] { "--example" }, relauncher.Calls.Single().Arguments);
        Assert.AreEqual(1, shutdowns, "This copy did not shut down after its replacement started.");
        Assert.AreEqual(
            "Restored 2 manuscripts. PaperRoute will now restart to open the restored library. Your library from before the restore is at: backups/PaperRoute_PreRestore.zip",
            harness.Log.Last);
    }

    // A restart that cannot start its replacement says so after the
    // restored line; with no restart given at all, the same words.
    [TestMethod]
    public async Task ARestartThatCannotHappenSaysSo()
    {
        using var session = new ArchiveSession(LibraryKind.Example);
        var harness = new ImportExportHarness(session);
        int shutdowns = 0;
        harness.Page.Restart = new RestoreRestart(new HandOver(new FakeRelauncher { Refuse = "No program." }), [], () => shutdowns++);
        await harness.Page.RestoreCommand.ExecuteAsync(null);
        harness.Dispatcher.RunAll();
        Assert.AreEqual(0, shutdowns);
        StringAssert.EndsWith(harness.Log.Last, HandOver.CouldNotRestartText + " No program.");

        // The library on disk is the restored one and the session writes
        // nothing more: Backup and Restore stay off and say so, rather than
        // run into the session's silent refusal.
        Assert.IsFalse(harness.Page.BackupCommand.CanExecute(null), "Backup stayed on after a restore that could not restart.");
        Assert.IsFalse(harness.Page.RestoreCommand.CanExecute(null), "Restore stayed on after a restore that could not restart.");
        Assert.AreEqual(HandOver.CouldNotRestartText, harness.Page.BackupRow.WhyOff);
        Assert.AreEqual(HandOver.CouldNotRestartText, harness.Page.RestoreRow.WhyOff);
        int calls = session.Calls.Count;
        await harness.Page.RestoreCommand.ExecuteAsync(null);
        await harness.Page.BackupCommand.ExecuteAsync(null);
        Assert.AreEqual(calls, session.Calls.Count, "A command ran after the restore.");

        var none = new ImportExportHarness(session);
        await none.Page.RestoreCommand.ExecuteAsync(null);
        StringAssert.EndsWith(none.Log.Last, " " + HandOver.CouldNotRestartText);
    }

    // The hand-over each kind restarts through: a person's own library waits
    // for its replacement to say that it waits for the hold, and stays when
    // none says so; the example's replacement holds a root of its own, so
    // the example restarts with nothing to wait for and this copy ends, as
    // 1.0.x's Application.Restart did, instead of staying beside it.
    [TestMethod]
    public async Task TheExampleRestartsWithoutWaitingForAHoldItsReplacementNeverTakes()
    {
        var instances = new SilentReplacement();
        var dispatcher = new QueuedUiDispatcher();

        int ownShutdowns = 0;
        var own = new RestoreRestart(RestoreRestart.HandOverFor(isExample: false, new FakeRelauncher(), instances, "own-root"), [], () => ownShutdowns++);
        HandOverOutcome stayed = await own.RunAsync(dispatcher);
        dispatcher.RunAll();
        Assert.IsFalse(stayed.HandedOver, "The own library ended without its replacement's word.");
        Assert.AreEqual(0, ownShutdowns);
        CollectionAssert.AreEqual(new[] { "own-root" }, instances.Watched);

        int exampleShutdowns = 0;
        var relauncher = new FakeRelauncher();
        var example = new RestoreRestart(RestoreRestart.HandOverFor(isExample: true, relauncher, instances, "example-root"), ["--example"], () => exampleShutdowns++);
        HandOverOutcome ended = await example.RunAsync(dispatcher);
        dispatcher.RunAll();
        Assert.IsTrue(ended.HandedOver, ended.Notice + " " + ended.WhyNot);
        Assert.AreEqual(1, exampleShutdowns, "The example stayed beside its replacement.");
        Assert.AreEqual("replacement", relauncher.Calls.Single().Call);
        CollectionAssert.AreEqual(new[] { "own-root" }, instances.Watched, "The example waited for a hold its replacement never takes.");
    }

    // The typed word (Form1.vb:4329-4347): anything but RESTORE, spaces
    // around it aside, in capitals, restores nothing; No restores nothing.
    [TestMethod]
    [DataRow("restore", false, DisplayName = "Lower case is refused")]
    [DataRow("RESTOR", false, DisplayName = "A word short is refused")]
    [DataRow("", false, DisplayName = "Nothing typed is refused")]
    [DataRow("  RESTORE  ", true, DisplayName = "Spaces around RESTORE are allowed")]
    [DataRow("RESTORE", true, DisplayName = "RESTORE restores")]
    public async Task OnlyTheTypedWordRestores(string typed, bool restores)
    {
        using var session = new ArchiveSession(LibraryKind.Own);
        var dialogs = new ScriptedDialogs { Typed = typed };
        var harness = new ImportExportHarness(session, dialogs);
        await harness.Page.RestoreCommand.ExecuteAsync(null);

        Assert.AreEqual(restores, session.Calls.Contains("restore backups/chosen.zip"));
        if (!restores)
        {
            Assert.AreEqual("The confirmation text did not match RESTORE.", dialogs.Confirmations.Single().Mismatch);
        }

        using var declined = new ArchiveSession(LibraryKind.Own);
        await new ImportExportHarness(declined, new ScriptedDialogs { Typed = null }).Page.RestoreCommand.ExecuteAsync(null);
        CollectionAssert.AreEqual(new[] { "inspect backups/chosen.zip" }, declined.Calls, "No restored the backup.");
    }

    // The library a restore replaces, in the question before it (#226): how
    // many manuscripts it holds, and how many fewer the backup holds, so an
    // older backup is not restored over newer work unnoticed. A backup with
    // as many or more says nothing of the kind.
    [TestMethod]
    [DataRow(5, "Your library now: 5 manuscripts.", "This backup has 2 fewer manuscripts than your library now.")]
    [DataRow(4, "Your library now: 4 manuscripts.", "This backup has 1 fewer manuscript than your library now.")]
    [DataRow(3, "Your library now: 3 manuscripts.", "")]
    [DataRow(1, "Your library now: 1 manuscript.", "")]
    [DataRow(0, "Your library now: 0 manuscripts.", "")]
    public void TheRestoreQuestionSaysWhenTheBackupHoldsFewerManuscripts(int now, string held, string fewer)
    {
        var question = new RestoreConfirmationViewModel(new BackupInspection { ManuscriptCount = 3 }, now);
        Assert.AreEqual(fewer.Length == 0 ? held : held + Environment.NewLine + fewer, question.CurrentLibrary);
    }
    // A backup that cannot be read says today's words; a failure before the
    // swap says the library was not changed; one during the swap keeps the
    // core's own account (RestoreFailedException).
    [TestMethod]
    public async Task RestoreFailuresSayTodaysWords()
    {
        using var session = new ArchiveSession(LibraryKind.Own) { InspectAnswer = ArchiveOutcome<BackupInspection>.Failed("The backup is not a PaperRoute backup.") };
        var harness = new ImportExportHarness(session);
        await harness.Page.RestoreCommand.ExecuteAsync(null);
        Assert.AreEqual("This backup could not be validated. The backup is not a PaperRoute backup.", harness.Log.Last);
        Assert.IsFalse(session.Calls.Any(call => call.StartsWith("restore", StringComparison.Ordinal)));

        using var before = new ArchiveSession(LibraryKind.Own) { RestoreAnswer = ArchiveOutcome<RestoreResult>.Failed("The disk is full.") };
        harness = new ImportExportHarness(before);
        await harness.Page.RestoreCommand.ExecuteAsync(null);
        Assert.AreEqual("PaperRoute could not restore the backup. The disk is full. Your library was not changed.", harness.Log.Last);

        using var during = new ArchiveSession(LibraryKind.Own) { RestoreAnswer = ArchiveOutcome<RestoreResult>.Failed("The restore was undone.", explained: true) };
        harness = new ImportExportHarness(during);
        await harness.Page.RestoreCommand.ExecuteAsync(null);
        Assert.AreEqual("The restore was undone.", harness.Log.Last);
    }

    // A snapshot never changes: Restore is off and says why; Backup, which
    // only reads, stays on.
    [TestMethod]
    public void RestoreIsOffInASnapshotAndBackupIsNot()
    {
        using var snapshot = new ArchiveSession(LibraryKind.Snapshot);
        ImportExportViewModel page = new ImportExportHarness(snapshot).Page;

        Assert.IsFalse(page.RestoreCommand.CanExecute(null));
        Assert.IsTrue(page.RestoreRow.HasWhyOff);
        Assert.AreEqual(LibraryWrites.WhyReadOnly(snapshot) is { Length: > 0 } line ? line : LibraryWrites.ReadOnlyLine, page.RestoreRow.WhyOff);
        Assert.IsTrue(page.BackupCommand.CanExecute(null));
    }

    // Library work that began while the confirmation showed ends before the
    // restore starts (the first wave's wait): the restore never runs inside
    // another piece of library work.
    [TestMethod]
    public async Task RestoreWaitsForLibraryWorkThatBeganMeanwhile()
    {
        using var session = new ArchiveSession(LibraryKind.Own);
        var dialogs = new ScriptedDialogs();
        dialogs.WhileConfirming = () => session.SetWorking(true);
        var harness = new ImportExportHarness(session, dialogs);

        Task restoring = harness.Page.RestoreCommand.ExecuteAsync(null);
        Assert.IsFalse(session.Calls.Any(call => call.StartsWith("restore", StringComparison.Ordinal)), "The restore started while library work ran.");
        session.SetWorking(false);
        await restoring;

        Assert.AreEqual("restore backups/chosen.zip", session.Calls[^1], "The restore ran inside other library work, or not at all.");
    }

    // The manuscript page's save question (#112) before Backup: No backs up
    // the last saved version, Cancel stops (CallSiteTests' row "Backup").
    [TestMethod]
    public async Task BackupAsksAboutUnsavedChanges()
    {
        (ImportExportViewModel page, ScriptedInteractions questions, MemorySession session, ScriptedDialogs dialogs) = await PageOverUnsavedManuscript();
        questions.Answers.Enqueue(SaveChoice.Cancel);
        await page.BackupCommand.ExecuteAsync(null);
        Assert.AreEqual(new SaveQuestion(session.Library[0].Title, "Choose No to back up the last saved version."), questions.Questions.Single());
        Assert.IsEmpty(dialogs.SuggestedNames, "Cancel went on to the picker.");

        questions.Answers.Enqueue(SaveChoice.No);
        await page.BackupCommand.ExecuteAsync(null);
        Assert.HasCount(1, dialogs.SuggestedNames, "No did not back up the last saved version.");
    }

    // The same before Restore, which replaces unsaved work (CallSiteTests'
    // row "Restore"): Cancel stops before the picker.
    [TestMethod]
    public async Task RestoreAsksAboutUnsavedChanges()
    {
        (ImportExportViewModel page, ScriptedInteractions questions, MemorySession session, ScriptedDialogs dialogs) = await PageOverUnsavedManuscript();
        questions.Answers.Enqueue(SaveChoice.Cancel);
        await page.RestoreCommand.ExecuteAsync(null);

        Assert.AreEqual(new SaveQuestion(session.Library[0].Title, "Choose No to discard them."), questions.Questions.Single());
        Assert.AreEqual(0, dialogs.RestorePicks, "Cancel went on to the picker.");
    }

    // Explore an Example Library (Form1.Example.vb:17-31): the example opens
    // beside this window through the relauncher, and the line says so; with
    // no relauncher, the line says it could not.
    [TestMethod]
    public void TheExampleOpensThroughTheRelauncher()
    {
        using var session = new ArchiveSession(LibraryKind.Own);
        var harness = new ImportExportHarness(session);
        var relauncher = new FakeRelauncher();
        harness.Page.Relauncher = relauncher;
        harness.Page.ExploreExampleCommand.Execute(null);

        Assert.AreEqual("another", relauncher.Calls.Single().Call);
        Assert.AreEqual(ExampleLaunch.OpensText, harness.Log.Last);

        var none = new ImportExportHarness(session);
        none.Page.ExploreExampleCommand.Execute(null);
        Assert.AreEqual(ExampleLaunch.CouldNotOpenText, none.Log.Last);
    }

    // A replacement that never says it waits: each watch answers at once
    // that no word came, and records the root it watched.
    private sealed class SilentReplacement : ISingleInstance
    {
        public List<string> Watched { get; } = [];

        public IInstanceHold? TryHold(string dataRoot) => null;

        public bool AskToComeForward(string dataRoot, TimeSpan limit) => false;

        public IReplacementWatch WatchForReplacement(string dataRoot, int processId)
        {
            Watched.Add(dataRoot);
            return new NoWord();
        }

        private sealed class NoWord : IReplacementWatch
        {
            public bool Wait(TimeSpan limit) => false;

            public void Dispose()
            {
            }
        }
    }

    // The page over a manuscript page with unsaved work: the navigator shows
    // the manuscript page, the person types in it, and the Import & Export
    // page is made over the same services, as the rail or a key reaches it
    // while that page shows.
    private static async Task<(ImportExportViewModel Page, ScriptedInteractions Questions, MemorySession Session, ScriptedDialogs Dialogs)> PageOverUnsavedManuscript()
    {
        var session = new MemorySession([Papers.Paper("A Study of Tests")], Papers.Today);
        var dialogs = new ScriptedDialogs();
        var navigator = new Navigator(PageCatalog.Standard, session, new DialogLog(dialogs), new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(await navigator.GoAsync(new PageRequest(PageKey.Manuscript, session.Library[0].Id)), "The manuscript page did not show.");
        var manuscript = (ManuscriptEditorViewModel)navigator.CurrentPage!;
        var questions = new ScriptedInteractions();
        manuscript.PageInteractions = questions;
        manuscript.Sections.OfType<OverviewSection>().Single().TitleText.Text = "Typed";
        Assert.IsTrue(manuscript.HasUnsavedWork);
        return (new ImportExportViewModel(navigator.Services), questions, session, dialogs);
    }
}
