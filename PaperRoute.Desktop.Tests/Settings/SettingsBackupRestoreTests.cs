using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ImportExport;
using PaperRoute.Desktop.Tests.Platform;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ImportExport;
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

    // While Settings shows, the two rows follow library work and the library
    // as on Import & Export, which is not shown and does not listen: off
    // while work runs, with the busy line, on again after it; Backup off in a
    // library with no manuscripts; Restore off in a snapshot, saying why.
    [TestMethod]
    public async Task TheRowsFollowLibraryWorkAndTheLibraryWhileSettingsShows()
    {
        using var session = new ArchiveSession(LibraryKind.Own);
        Opened opened = await Opened.SettingsAsync(session);
        ImportExportViewModel importExport = opened.Settings.ImportExport!;
        var seen = new List<(bool, bool, string, string)>();
        void Read() => seen.Add((
            importExport.BackupRow.Command.CanExecute(null),
            importExport.RestoreRow.Command.CanExecute(null),
            importExport.BackupRow.WhyOff,
            importExport.RestoreRow.WhyOff));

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
                (true, true, string.Empty, string.Empty),
                (false, false, LibrarySaveReport.SavingText, LibrarySaveReport.SavingText),
                (true, true, string.Empty, string.Empty),
                (false, true, ImportExportViewModel.NothingToBackUp, string.Empty),
            },
            seen);

        using var snapshot = new ArchiveSession(LibraryKind.Snapshot);
        ImportExportViewModel fromSnapshot = (await Opened.SettingsAsync(snapshot)).Settings.ImportExport!;
        Assert.IsTrue(fromSnapshot.BackupRow.Command.CanExecute(null), "A snapshot may be backed up.");
        Assert.IsFalse(fromSnapshot.RestoreRow.Command.CanExecute(null), "A snapshot was offered a restore.");
        Assert.AreEqual(LibraryWrites.WhyReadOnly(snapshot) is { Length: > 0 } line ? line : LibraryWrites.ReadOnlyLine, fromSnapshot.RestoreRow.WhyOff);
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
