using Avalonia.Controls;
using Avalonia.Threading;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.Updates;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.ManuscriptPage.Authors;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Updates;

namespace PaperRoute.Desktop.Tests.Shell;

// The second wave's read-only sweep: a library that cannot be saved, a
// snapshot of the example's files, opened in the app's own window over a
// folder of the test's own (until 1.1.0-preview.1 this swept a person's own
// library, which saves now and is shown saving in OwnSessionTests and the
// wave walks). Every control of the wave that writes is on screen and off,
// with LibraryWrites' line; Backup runs, Restore is off (a snapshot is never
// replaced), the update offer and its Download & Restart are on; and the
// library's files are the same, byte for byte, at the end. The welcome's
// chips, shown only over an empty library, are NewManuscriptViewTests'.
[TestClass]
public sealed class WaveTwoReadOnlySweepTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialOwnSweep-" + Guid.NewGuid().ToString("N"));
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

    [TestMethod]
    public void EveryWriteIsOffBackupRunsAndTheLibraryIsUnchanged()
    {
        using DiskLibrarySession session = ReadOnlyLibraries.Snapshot(_root);
        string data = Path.Combine(_root, "session");
        string library = Path.Combine(_root, "source");
        IReadOnlyDictionary<string, string> dataBefore = LibrarySaveTests.FileState(data);
        IReadOnlyDictionary<string, string> libraryBefore = LibrarySaveTests.FileState(library);
        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult());
        Assert.IsTrue(session.IsReadOnly, "The snapshot could be saved.");
        Manuscript pipeline = session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.Pipeline);
        Manuscript drawer = session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.FileDrawer);
        string zip = Path.Combine(_root, "out", "sweep.zip");
        Directory.CreateDirectory(Path.GetDirectoryName(zip)!);

        (string[] off, string[] on) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            ShellViewModel shell = window.Board.Shell;
            shell.WindowDialogs = new PaperRoute.Desktop.Tests.ImportExport.ScriptedDialogs { Destination = zip };
            var offRows = new List<string>();
            var onRows = new List<string>();

            Button add = window.Board.Find<Button>("AddButton");
            offRows.Add($"Board Add Manuscript: {add.IsEffectivelyEnabled} {ToolTip.GetTip(add)}");
            CardViewModel card = Card(window, pipeline.Id);
            CardViewModel filed = Card(window, drawer.Id);
            offRows.Add($"card Delete: {card.CanAct(CardAction.Delete)} {card.OffReason(CardAction.Delete)}");
            offRows.Add($"card Move to File Drawer: {card.CanAct(CardAction.MoveToFileDrawer)} {card.OffReason(CardAction.MoveToFileDrawer)}");
            offRows.Add($"card Restore to Pipeline: {filed.CanAct(CardAction.RestoreToPipeline)} {filed.OffReason(CardAction.RestoreToPipeline)}");

            window.Go(new PageRequest(PageKey.Manuscript, pipeline.Id));
            offRows.Add($"page Delete: {window.Page.CanDeleteManuscript} {window.Page.WhyNoDelete}");
            OverviewSection overview = window.Page.Sections.OfType<OverviewSection>().Single();
            offRows.Add($"Overview cards: {overview.Chooser.WhyOff.Length == 0} {overview.WhyNoWrite}");
            window.Go(new PageRequest(PageKey.Manuscript, pipeline.Id, AuthorsSection.SectionKey));
            Button addAuthor = window.Part<Button>("AddAuthor");
            offRows.Add($"Authors: {addAuthor.IsEffectivelyEnabled} {window.Page.Sections.OfType<AuthorsSection>().Single().ReadOnlyLine}");

            window.Go(new PageRequest(PageKey.ImportExport));
            var importExport = (ImportExportViewModel)shell.CurrentPage;
            offRows.Add($"Import & Export Add Manuscript: {importExport.AddManuscriptCommand.CanExecute(null)} {importExport.AddManuscriptRow.WhyOff}");
            onRows.Add($"Restore Backup: {importExport.RestoreCommand.CanExecute(null)}");
            Task backup = importExport.BackupCommand.ExecuteAsync(null);
            Assert.IsTrue(BoardWindow.WaitFor(() => backup.IsCompleted, PageWindow.Limit), "The backup did not end.");
            Dispatcher.UIThread.RunJobs();
            onRows.Add($"Backup: {File.Exists(zip)} {shell.Notice.StartsWith(ImportExportViewModel.BackedUpLead, StringComparison.Ordinal)}");

            UpdateOfferViewModel offer = shell.OfferUpdatesFrom(new FakeUpdates(), () => { });
            Task check = offer.CheckAsync(interactive: true);
            Assert.IsTrue(BoardWindow.WaitFor(() => check.IsCompleted, PageWindow.Limit), "The check did not end.");
            onRows.Add($"Download & Restart: {shell.UpdateCommand.CanExecute(null)}");
            return (offRows.ToArray(), onRows.ToArray());
        });

        string look = LibraryWrites.ReadOnlyLine;
        CollectionAssert.AreEqual(
            new[]
            {
                $"Board Add Manuscript: False {look}",
                $"card Delete: False {look}",
                $"card Move to File Drawer: False {look}",
                $"card Restore to Pipeline: False {look}",
                $"page Delete: False {look}",
                $"Overview cards: False {look}",
                $"Authors: False {look}",
                $"Import & Export Add Manuscript: False {look}",
            },
            off);
        CollectionAssert.AreEqual(new[] { "Restore Backup: False", "Backup: True True", "Download & Restart: True" }, on);
        CollectionAssert.AreEqual(Array.Empty<string>(), LibrarySaveTests.Changed(dataBefore, LibrarySaveTests.FileState(data)), "The sweep changed the snapshot's copy.");
        CollectionAssert.AreEqual(Array.Empty<string>(), LibrarySaveTests.Changed(libraryBefore, LibrarySaveTests.FileState(library)), "The sweep changed the folder the snapshot was copied from.");
    }

    private static CardViewModel Card(PageWindow window, Guid id) =>
        window.Board.Board.Shelves.SelectMany(shelf => shelf.Cards).First(card => card.Id == id);
}
