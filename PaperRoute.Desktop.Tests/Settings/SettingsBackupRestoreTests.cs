using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ImportExport;
using PaperRoute.Desktop.Tests.Platform;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Settings;

// Backup Library... and Restore Backup... on Settings' General tab (#435,
// build 20), where 1.0.x's Settings menu held them (Form1.Shell.vb:376-377):
// the Import & Export page's own two rows, of the page the navigator keeps,
// so the two pages run the same commands, with the same questions, the same
// confirmation and the same rules. Over a library in memory whose archive
// work answers as each test says (ArchiveSession), with the pickers and the
// Restore confirmation answered by the test (ScriptedDialogs). Nothing is
// written.
[TestClass]
public sealed class SettingsBackupRestoreTests : StorageCheckedTests
{
    // Settings holds the Import & Export page the navigator keeps, not one of
    // its own, and the two rows are that page's, with its commands and words;
    // Import & Export, visited after, is that same page.
    [TestMethod]
    public async Task SettingsShowsTheKeptImportAndExportPagesOwnRows()
    {
        using var session = new ArchiveSession(LibraryKind.Own);
        Opened opened = await Opened.SettingsAsync(session);
        ImportExportViewModel importExport = opened.Settings.ImportExport
            ?? throw new AssertFailedException("Settings shows no Backup and Restore.");

        Assert.AreSame(opened.Navigator.KeptPage(PageKey.ImportExport), importExport, "Settings made an Import & Export page of its own.");
        Assert.IsNull(opened.Navigator.KeptPage(PageKey.Settings), "Settings, made afresh on each visit, was given as a kept page.");
        Assert.AreSame(importExport.BackupCommand, importExport.BackupRow.Command);
        Assert.AreSame(importExport.RestoreCommand, importExport.RestoreRow.Command);
        Assert.AreEqual(
            (ImportExportViewModel.BackupText, ImportExportViewModel.BackupDescription, ImportExportViewModel.RestoreText, ImportExportViewModel.RestoreDescription),
            (importExport.BackupRow.Text, importExport.BackupRow.Description, importExport.RestoreRow.Text, importExport.RestoreRow.Description));

        Assert.IsTrue(await opened.Navigator.GoAsync(new PageRequest(PageKey.ImportExport)), "Import & Export did not show.");
        Assert.AreSame(importExport, opened.Navigator.CurrentPage, "Import & Export is not the page whose rows Settings showed.");
    }

    // Run from Settings, Backup saves first and writes the chosen ZIP, and
    // Restore reads the backup, asks the one confirmation with RESTORE
    // typed, restores and restarts, as from Import & Export.
    [TestMethod]
    public async Task BackupAndRestoreFromSettingsRunAsOnImportAndExport()
    {
        using var session = new ArchiveSession(LibraryKind.Example) { IsReadOnly = false };
        Opened opened = await Opened.SettingsAsync(session);
        ImportExportViewModel importExport = opened.Settings.ImportExport!;
        var relauncher = new FakeRelauncher();
        int shutdowns = 0;
        importExport.Restart = new RestoreRestart(new HandOver(relauncher), [], () => shutdowns++);

        await Run(importExport.BackupRow.Command);
        CollectionAssert.AreEqual(new[] { "save", "backup backups/chosen.zip" }, session.Calls);
        StringAssert.StartsWith(opened.Log.Last, ImportExportViewModel.BackedUpLead);

        await Run(importExport.RestoreRow.Command);
        opened.Dispatcher.RunAll();
        CollectionAssert.AreEqual(
            new[] { "save", "backup backups/chosen.zip", "inspect backups/chosen.zip", "restore backups/chosen.zip" },
            session.Calls);
        RestoreConfirmationViewModel asked = opened.Dialogs.Confirmations.Single();
        Assert.IsTrue(asked.RequiresTypedWord && asked.IsConfirmed, "The restore went on without its confirmation.");
        Assert.AreEqual("replacement", relauncher.Calls.Single().Call);
        Assert.AreEqual(1, shutdowns, "This copy did not shut down after its replacement started.");
    }

    // A restore restarts PaperRoute without asking the page shown, so run
    // from Settings with changes not saved it would drop them: it stops
    // before its picker, Settings stays, and Settings' notice offers Save
    // and Discard, as when Settings is left another way. Once the changes
    // are discarded, the restore runs.
    [TestMethod]
    public async Task ARestoreFromSettingsWithUnsavedChangesWaitsForSaveOrDiscard()
    {
        using var session = new ArchiveSession(LibraryKind.Example) { IsReadOnly = false };
        Opened opened = await Opened.SettingsAsync(session);
        ImportExportViewModel importExport = opened.Settings.ImportExport!;
        opened.Settings.IsDark = true;
        Assert.IsTrue(opened.Settings.IsEdited, "Choosing Dark left nothing unsaved.");

        await Run(importExport.RestoreRow.Command);
        Assert.AreEqual(0, opened.Dialogs.RestorePicks, "The restore asked for a backup over unsaved settings.");
        Assert.IsEmpty(session.Calls, "The restore read or restored a backup over unsaved settings.");
        Assert.AreSame(opened.Settings, opened.Navigator.CurrentPage, "Settings did not stay.");
        StandingNotice unsaved = opened.Log.Shown.Single();
        Assert.AreEqual(SettingsPageViewModel.UnsavedNoticeKey, unsaved.Key);
        CollectionAssert.AreEqual(
            new[] { SettingsPageViewModel.SaveActionLabel, SettingsPageViewModel.DiscardActionLabel },
            unsaved.Actions.Select(action => action.Label).ToArray());

        unsaved.Actions.Single(action => action.Label == SettingsPageViewModel.DiscardActionLabel).Command.Execute(null);
        Assert.IsFalse(opened.Settings.IsEdited, "Discard left the change unsaved.");
        await Run(importExport.RestoreRow.Command);
        opened.Dispatcher.RunAll();
        CollectionAssert.AreEqual(new[] { "inspect backups/chosen.zip", "restore backups/chosen.zip" }, session.Calls);
    }

    // While Settings shows, the two rows follow library work and the library
    // as on Import & Export, which is not shown and does not listen: off
    // while work runs, with the busy line, on again after it; Backup off in a
    // library with no manuscripts; Restore off in a snapshot, saying why.
    // Settings' one line under the buttons gives each reason once.
    [TestMethod]
    public async Task TheRowsFollowLibraryWorkAndTheLibraryWhileSettingsShows()
    {
        using var session = new ArchiveSession(LibraryKind.Own);
        Opened opened = await Opened.SettingsAsync(session);
        ImportExportViewModel importExport = opened.Settings.ImportExport!;
        var seen = new List<(bool, bool, string, string, string)>();
        void Read() => seen.Add((
            importExport.BackupRow.Command.CanExecute(null),
            importExport.RestoreRow.Command.CanExecute(null),
            importExport.BackupRow.WhyOff,
            importExport.RestoreRow.WhyOff,
            importExport.KeepItSafeWhyOff));

        Read();
        session.SetWorking(true);
        Read();
        session.SetWorking(false);
        Read();
        session.Library.Clear();
        session.RaiseChanged();
        Read();

        CollectionAssert.AreEqual(
            new[]
            {
                (true, true, string.Empty, string.Empty, string.Empty),
                (false, false, LibrarySaveReport.SavingText, LibrarySaveReport.SavingText, LibrarySaveReport.SavingText),
                (true, true, string.Empty, string.Empty, string.Empty),
                (false, true, ImportExportViewModel.NothingToBackUp, string.Empty, ImportExportViewModel.NothingToBackUp),
            },
            seen);

        using var snapshot = new ArchiveSession(LibraryKind.Snapshot);
        ImportExportViewModel fromSnapshot = (await Opened.SettingsAsync(snapshot)).Settings.ImportExport!;
        string whyNoRestore = LibraryWrites.WhyReadOnly(snapshot) is { Length: > 0 } line ? line : LibraryWrites.ReadOnlyLine;
        Assert.IsTrue(fromSnapshot.BackupRow.Command.CanExecute(null), "A snapshot may be backed up.");
        Assert.IsFalse(fromSnapshot.RestoreRow.Command.CanExecute(null), "A snapshot was offered a restore.");
        Assert.AreEqual(whyNoRestore, fromSnapshot.RestoreRow.WhyOff);
        Assert.AreEqual(whyNoRestore, fromSnapshot.KeepItSafeWhyOff);

        // An empty snapshot: both reasons, one after the other.
        using var emptySnapshot = new ArchiveSession(LibraryKind.Snapshot, manuscripts: 0);
        ImportExportViewModel fromEmpty = (await Opened.SettingsAsync(emptySnapshot)).Settings.ImportExport!;
        Assert.AreEqual(ImportExportViewModel.NothingToBackUp + " " + whyNoRestore, fromEmpty.KeepItSafeWhyOff);
    }

    private static Task Run(ICommand command) => ((IAsyncRelayCommand)command).ExecuteAsync(null);

    // Settings as the shell shows it: through a navigator over the library,
    // after the Board, with the window's dialogs answered by the test.
    private sealed class Opened
    {
        private Opened(ArchiveSession session)
        {
            Log = new DialogLog(Dialogs);
            Navigator = new Navigator(PageCatalog.Standard, session, Log, Dispatcher, new ManualDebouncer());
        }

        public ScriptedDialogs Dialogs { get; } = new();

        public DialogLog Log { get; }

        public QueuedUiDispatcher Dispatcher { get; } = new();

        public Navigator Navigator { get; }

        public SettingsPageViewModel Settings { get; private set; } = null!;

        public static async Task<Opened> SettingsAsync(ArchiveSession session)
        {
            var opened = new Opened(session);
            Assert.IsTrue(await opened.Navigator.GoAsync(new PageRequest(PageKey.Board)), "The Board did not show.");
            Assert.IsTrue(await opened.Navigator.GoAsync(new PageRequest(PageKey.Settings)), "Settings did not show.");
            opened.Settings = opened.Navigator.CurrentPage as SettingsPageViewModel
                ?? throw new AssertFailedException($"The catalog made {opened.Navigator.CurrentPage?.GetType().Name}, not the Settings page.");
            return opened;
        }
    }
}
