using System.Text.Json;
using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Fixtures.Recovery;
using PaperRoute.Desktop.Tests.Platform;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup;
using PaperRoute.ViewModels.Startup.OwnLibrary;

namespace PaperRoute.Desktop.Tests.Startup.OwnLibrary;

// The person's own library as a session (build 6 W1a): opened only with this
// copy's hold and a storage step that passed, only at PaperRoute 1.0's
// schema, and, since 1.1.0-preview.1 lifted its guard, saving: the library,
// a page, a delete and the settings reach the disk, the core reads them back
// and the storage marker still says 1.0's schema. The writes it refused
// before the Preview are refused, writing nothing, by a snapshot. Every own
// library here is an OwnLibraryFolder in the temporary folder: no default
// root is resolved.
[TestClass]
public sealed class OwnSessionTests : StorageCheckedTests
{
    // Guard 2, the schema pin: the own library opens only while the storage
    // step brings a library to PaperRoute 1.0.x's storage version, so this
    // build can never lock 1.0.x out of the person's library. A library a
    // newer PaperRoute wrote stops at the storage step, before it is opened.
    [TestMethod]
    public void TheOwnLibraryIsOpenedOnlyAtTheSchemaOf1_0()
    {
        // The core's storage version as the built core holds it (a constant is
        // copied into this test when it is compiled, so it is read from the
        // core's own assembly).
        object? coreSchema = typeof(StorageMigrationService).GetField(nameof(StorageMigrationService.CurrentSchemaVersion))?.GetValue(null);
        Assert.AreEqual(OwnLibraryGuard.SchemaOf1_0, coreSchema, OwnLibraryGuard.SchemaPinMessage);

        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        using DiskLibrarySession session = folder.Open(folder.Ready());
        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult(), "The own library did not load.");
        Assert.AreEqual(OwnLibraryGuard.SchemaOf1_0, JsonDocument.Parse(folder.SchemaText()).RootElement.GetProperty("SchemaVersion").GetInt32(), "The storage step left the library at 1.0's storage version.");
        CollectionAssert.AreEquivalent(OwnLibraryFolder.Titles, session.Manuscripts.Select(manuscript => manuscript.Title).ToArray(), "The own library's manuscripts.");

        using OwnLibraryFolder newer = OwnLibraryFolder.WithLibrary();
        File.WriteAllText(newer.SchemaFilePath, "{\"SchemaVersion\":10}");
        SortedDictionary<string, string> before = newer.Hashes();
        var shown = new List<StartupFailure>();
        StorageReady? ready = newer.Step().RunAsync(failure =>
        {
            shown.Add(failure);
            return Task.FromResult(false);
        }).WaitAsync(TimeSpan.FromSeconds(60)).GetAwaiter().GetResult();

        Assert.IsNull(ready, "A library from a newer PaperRoute passed the storage step, so it could be opened.");
        Assert.AreEqual(StartupFailureKind.Storage, shown.Single().Kind, "It is shown as the storage failure, before any window.");
        StorageFixture.AssertSame(before, newer.Hashes(), "A library from a newer PaperRoute was changed.");
    }

    // Guard 3, lifted for 1.1.0-preview.1: an own session saves the library,
    // a page, a delete and the settings; the core reads each back from the
    // disk, and data/schema.json still holds 1.0's storage version.
    [TestMethod]
    public void AnOwnSessionSavesAndTheCoreReadsItBack()
    {
        Assert.IsTrue(OwnLibraryGuard.SavesThePersonsLibrary, "The guard is down in the Preview (PREVIEW1).");
        Assert.IsFalse(DiskLibrarySession.IsReadOnlyKind(LibraryKind.Own), "An own library cannot be saved with its guard lifted.");

        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        string schema = folder.SchemaText();
        bool collapsed;
        Guid deleted;
        using (DiskLibrarySession session = folder.Open(folder.Ready()))
        {
            Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult());
            Assert.IsFalse(session.IsReadOnly, "The own session cannot save.");
            Assert.IsTrue(session.CanSave, "The own session does not offer its save.");

            session.Manuscripts[0].Title = "Saved by the library save";
            SaveOutcome saved = session.SaveAsync(CancellationToken.None).GetAwaiter().GetResult();
            Assert.AreEqual(SaveOutcomeKind.Saved, saved.Kind, saved.Message);

            var copy = new WorkingCopy();
            copy.Load(session.Manuscripts[0], session.ReadAuthorLibrary());
            copy.Edit(working => working.Title = "Saved by the page");
            SaveAttempt attempt = copy.BuildCandidate(CoreClock.Now);
            Assert.IsTrue(attempt.IsReady, $"The page would not save: {attempt.Refusal} {attempt.Requirement}");
            ManuscriptSaveResult page = session.SaveManuscriptAsync(attempt.Candidate!, copy.Delta, CancellationToken.None).GetAwaiter().GetResult();
            Assert.AreEqual(ManuscriptSaveOutcome.Saved, page.Outcome, "The page save of the own library did not go through.");

            deleted = session.Manuscripts[1].Id;
            Assert.AreEqual(ManuscriptSaveOutcome.Saved, session.DeleteManuscriptAsync(deleted, CancellationToken.None).GetAwaiter().GetResult().Outcome, "The delete did not go through.");

            collapsed = !session.Settings.NavigationCollapsed;
            session.Settings.NavigationCollapsed = collapsed;
            Assert.IsTrue(session.SaveSettingsAsync().GetAwaiter().GetResult(), "The own library's settings were not saved.");
        }

        List<Manuscript> read = new ManuscriptRepository(folder.DataFolder, folder.ManagedLibraryRoot).Load();
        CollectionAssert.AreEqual(new[] { "Saved by the page" }, read.Select(manuscript => manuscript.Title).ToArray(), "The core does not read the saves back.");
        Assert.IsFalse(read.Any(manuscript => manuscript.Id == deleted), "The deleted manuscript is still in the library file.");
        Assert.AreEqual(collapsed, new AppSettingsService(folder.DataRoot).Load().NavigationCollapsed, "The core does not read the saved settings back.");
        Assert.AreEqual(schema, folder.SchemaText(), "A save changed the storage marker.");
        Assert.AreEqual(OwnLibraryGuard.SchemaOf1_0, JsonDocument.Parse(folder.SchemaText()).RootElement.GetProperty("SchemaVersion").GetInt32(), "data/schema.json no longer says 1.0's storage version.");
    }

    // The same writes on a library that cannot be saved, a snapshot (an own
    // session refused them until 1.1.0-preview.1): the library, a page's
    // retry, a delete and the settings are refused, and nothing is written.
    [TestMethod]
    public void ASnapshotSessionRefusesToSave()
    {
        using var snapshot = new SnapshotFolder();
        DiskLibrarySession session = snapshot.Session;
        SortedDictionary<string, string> before = snapshot.Hashes();
        Manuscript first = session.Manuscripts[0];
        first.Title = "Saved by a snapshot";
        session.Settings.NavigationCollapsed = !session.Settings.NavigationCollapsed;

        Assert.IsTrue(session.IsReadOnly, "The snapshot can save.");
        Assert.IsFalse(session.CanSave, "The snapshot offers its save.");
        Assert.AreEqual(SaveOutcomeKind.Refused, session.SaveAsync(CancellationToken.None).GetAwaiter().GetResult().Kind, "The snapshot was saved.");
        Assert.IsFalse(session.SaveSettingsAsync().GetAwaiter().GetResult(), "The snapshot's settings were saved.");
        Assert.AreEqual(ManuscriptSaveOutcome.Refused, session.RetryLibrarySaveAsync(CancellationToken.None).GetAwaiter().GetResult().Outcome, "The snapshot's retry saved.");
        Assert.AreEqual(ManuscriptSaveOutcome.Refused, session.DeleteManuscriptAsync(first.Id, CancellationToken.None).GetAwaiter().GetResult().Outcome, "A manuscript of the snapshot was deleted.");
        StorageFixture.AssertSame(before, snapshot.Hashes(), "A refused save of the snapshot wrote a file.");
    }

    // An own session's pages may be edited and saved, with no standing line:
    // the manuscript page's fields are editable, and the Settings page's
    // fields and Save are on. The example is the same.
    [TestMethod]
    public async Task AnOwnSessionsPagesCanBeEditedAndSaved()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        using DiskLibrarySession session = folder.Open(folder.Ready());
        Assert.IsTrue(await session.LoadAsync(CancellationToken.None), "The own library did not load.");
        ShellViewModel shell = LibrarySessionTests.ShellOver(session);

        Assert.IsEmpty(shell.NoticeStrip.StandingNotices, "A standing line stands over the own library.");

        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, session.Manuscripts[0].Id)), "The manuscript page did not show.");
        var page = (ManuscriptEditorViewModel)shell.CurrentPage;
        Assert.IsTrue(page.IsLoaded);
        Assert.IsFalse(page.IsReadOnly || ((OverviewSection)page.SelectedSection!).IsReadOnly, "The manuscript page's fields cannot be edited.");
        Assert.AreEqual(string.Empty, page.WhyReadOnly, "The manuscript page says why it cannot save.");
        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Settings)), "The manuscript page could not be left.");

        var settings = (SettingsPageViewModel)shell.CurrentPage;
        Assert.IsTrue(settings.IsLoaded);
        Assert.IsTrue(settings.IsEditable, "The Settings page's fields cannot be edited.");
        Assert.IsTrue(settings.CanSave, "The Settings page does not offer Save.");
        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Board)), "The Settings page could not be left.");
        Assert.IsEmpty(shell.NoticeStrip.StandingNotices, "A standing line came over the own library.");

        var example = new MemorySession([], LargeLibraryFixture.Today);
        Assert.IsEmpty(LibrarySessionTests.ShellOver(example).NoticeStrip.StandingNotices, "The example says it cannot save.");
        Assert.IsTrue(new SettingsPageViewModel(new Navigator(PageCatalog.Standard, example, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer()).Services).IsEditable,
            "The example's Settings cannot be edited.");
    }

    // A library that cannot be saved traps no one (an own session that could
    // not save was shown so until 1.1.0-preview.1; a snapshot now): the
    // manuscript page's fields cannot be edited and its Save is off, with the
    // read-only line; the page may be left, and the Settings page too.
    [TestMethod]
    public async Task ASnapshotsPagesSayTheyCannotSaveAndLetThePersonLeave()
    {
        using var snapshot = new SnapshotFolder();
        DiskLibrarySession session = snapshot.Session;
        ShellViewModel shell = LibrarySessionTests.ShellOver(session);

        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, session.Manuscripts[0].Id)), "The manuscript page did not show.");
        var page = (ManuscriptEditorViewModel)shell.CurrentPage;
        Assert.IsTrue(page.IsLoaded);
        Assert.IsTrue(page.IsReadOnly && ((OverviewSection)page.SelectedSection!).IsReadOnly, "The manuscript page's fields can be edited.");
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, page.WhyReadOnly);
        Assert.IsFalse(page.CanSave, "The manuscript page offers Save.");
        Assert.IsFalse(await page.SaveAsync(), "The manuscript page saved.");
        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Settings)), "The manuscript page could not be left.");
        Assert.IsTrue(((SettingsPageViewModel)shell.CurrentPage).IsLoaded);
        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Board)), "The Settings page could not be left.");
    }

    // An own session a test opens is held to the temporary folder: opened
    // over a folder outside it, it is refused before any folder is made.
    [TestMethod]
    public void AnOwnSessionATestOpensIsHeldToTheTemporaryFolder()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        string outside = Path.Combine(Path.GetPathRoot(Path.GetTempPath())!, "PaperRoute-not-made-" + Guid.NewGuid().ToString("N"));
        Assert.ThrowsExactly<ArgumentException>(
            () => DiskLibrarySession.OpenOwn(folder.Hold, folder.Ready(), outside, folder.ManagedLibraryRoot, LargeLibraryFixture.Today, confineToTemporaryFolder: true),
            "An own session a test opened was opened outside the temporary folder.");
        Assert.IsFalse(Directory.Exists(outside), "A refused session made its folder.");
    }

    // Guard 1 and the storage step's proof: the own library opens only with
    // this copy's own hold on its data root, and only from OpenOwn.
    [TestMethod]
    public void AnOwnLibraryOpensOnlyWithItsOwnHold()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.Empty();
        StorageReady ready = folder.Ready();
        var instances = new FakeSingleInstance();
        using IInstanceHold other = instances.TryHold(Path.Combine(folder.Root, "another-data-root"))!;

        Assert.ThrowsExactly<ArgumentException>(
            () => DiskLibrarySession.OpenOwn(other, ready, folder.DataRoot, folder.ManagedLibraryRoot, LargeLibraryFixture.Today, confineToTemporaryFolder: true),
            "The own library opened with a hold on another library.");
        Assert.ThrowsExactly<ArgumentNullException>(
            () => DiskLibrarySession.OpenOwn(folder.Hold, null!, folder.DataRoot, folder.ManagedLibraryRoot, LargeLibraryFixture.Today, confineToTemporaryFolder: true),
            "The own library opened without a storage step that passed.");
        Assert.ThrowsExactly<ArgumentNullException>(
            () => DiskLibrarySession.OpenOwn(null!, ready, folder.DataRoot, folder.ManagedLibraryRoot, LargeLibraryFixture.Today, confineToTemporaryFolder: true),
            "The own library opened without a hold.");
        Assert.ThrowsExactly<ArgumentException>(
            () => new DiskLibrarySession(folder.DataFolder, folder.ManagedLibraryRoot, folder.DataRoot, LibraryKind.Own, LargeLibraryFixture.Today),
            "The own library opened through the constructor, past its guards.");
    }

    // A library the load cannot read is kept as the failure the start-up
    // window shows (Form1.vb:1412-1453), with no repository to save through;
    // the example keeps the trial's empty Board and status line.
    [TestMethod]
    public void AnOwnLibraryThatCannotBeReadKeepsItsFailure()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.Damaged();
        using DiskLibrarySession session = folder.Open(folder.Ready());

        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult());

        StartupFailure failure = session.LoadFailure ?? throw new AssertFailedException("The own library's failed load kept no failure.");
        Assert.AreEqual(StartupFailureKind.ManuscriptLibrary, failure.Kind);
        Assert.AreEqual(folder.LibraryFile, failure.FilePath, "The failure names the library file.");
        Assert.IsEmpty(session.Manuscripts, "A library that could not be read shows manuscripts.");

        File.WriteAllBytes(folder.LibraryFile, folder.WholeLibrary);
        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult());
        Assert.IsNull(session.LoadFailure, "A load that read the mended library kept the old failure.");
        Assert.HasCount(OwnLibraryFolder.Titles.Length, session.Manuscripts);
    }

    // The authors' file too: today's start-up ends at an author library it
    // cannot read (Form1.vb:1506-1541), so the own library shows nothing.
    [TestMethod]
    public void AnOwnLibraryWhoseAuthorsCannotBeReadKeepsThatFailure()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        string authors = Path.Combine(folder.DataFolder, "authors.json");
        File.WriteAllText(authors, "{ these are not authors");
        using DiskLibrarySession session = folder.Open(folder.Ready());

        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult());

        StartupFailure failure = session.LoadFailure ?? throw new AssertFailedException("The own library's unreadable authors kept no failure.");
        Assert.AreEqual(StartupFailureKind.AuthorLibrary, failure.Kind);
        Assert.AreEqual(authors, failure.FilePath);
        Assert.IsEmpty(session.Manuscripts, "The Board would show a library whose authors could not be read.");
    }

    // A plain start of a person's opens the own library; "--example", a
    // snapshot, a test root and every check mode do not (start-up design
    // 2.4b: no check opens the person's library).
    [TestMethod]
    [DataRow("", true, DisplayName = "a plain start")]
    [DataRow("--example", false, DisplayName = "--example")]
    [DataRow("--self-check", false, DisplayName = "--self-check")]
    [DataRow("--measure {json}", false, DisplayName = "--measure")]
    [DataRow("--platform-check {json}", false, DisplayName = "--platform-check")]
    [DataRow("--window-check {json} --example", false, DisplayName = "--window-check")]
    [DataRow("--snapshot-from {folder}", false, DisplayName = "--snapshot-from")]
    public void OnlyAPlainStartOpensTheOwnLibrary(string commandLine, bool opensOwn)
    {
        string json = Path.Combine(Path.GetTempPath(), $"PaperRoute-OwnLibrary-{Guid.NewGuid():N}.json");
        string folder = Path.Combine(Path.GetTempPath(), "PaperRoute-OwnLibrary-not-made");
        string[] args = [.. commandLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(argument => argument switch { "{json}" => json, "{folder}" => folder, _ => argument })];
        Assert.IsTrue(TrialOptions.TryParse(args, out TrialOptions? options, out string? error), error);

        Assert.AreEqual(opensOwn, SessionStart.OpensTheOwnLibrary(options), $"\"{commandLine}\"");
    }

    // "--snapshot", the real profile's snapshot that the trial refused by
    // name, is gone with the trial modes W1a replaces: it is a word the
    // trial does not know, left to Avalonia, and opens no snapshot.
    [TestMethod]
    public void TheRealProfilesSnapshotModeIsGone()
    {
        Assert.IsTrue(TrialOptions.TryParse(["--snapshot"], out TrialOptions? options, out string? error), error);
        Assert.IsNull(options.SnapshotFrom);
        Assert.IsTrue(SessionStart.OpensTheOwnLibrary(options), "\"--snapshot\" is read as a mode.");
    }
}
