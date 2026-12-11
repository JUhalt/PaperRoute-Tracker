using System.Text.Json;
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
// schema, and refusing every save until its guard is lifted; its save shown
// to work over a copy in the temporary folder. Every library here is an
// OwnLibraryFolder in the temporary folder: no default root is resolved.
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

    // Guard 3: an own session refuses every save, the library, a page, a
    // delete and the settings, and writes nothing, while the guard is down.
    [TestMethod]
    public void AnOwnSessionRefusesToSave()
    {
        Assert.IsFalse(OwnLibraryGuard.SavesThePersonsLibrary, "The guard is lifted before the Preview (PREVIEW1).");
        Assert.IsTrue(DiskLibrarySession.IsReadOnlyKind(LibraryKind.Own), "An own library may be saved while its guard is down.");

        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        using DiskLibrarySession session = folder.Open(folder.Ready());
        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult());
        SortedDictionary<string, string> before = folder.Hashes();
        Manuscript first = session.Manuscripts[0];
        first.Title = "Saved by an own session";
        session.Settings.NavigationCollapsed = !session.Settings.NavigationCollapsed;

        Assert.IsTrue(session.IsReadOnly, "The own session can save.");
        Assert.IsFalse(session.CanSave, "The own session offers its save.");
        Assert.AreEqual(SaveOutcomeKind.Refused, session.SaveAsync(CancellationToken.None).GetAwaiter().GetResult().Kind, "The own library was saved.");
        Assert.IsFalse(session.SaveSettingsAsync().GetAwaiter().GetResult(), "The own library's settings were saved.");
        Assert.AreEqual(ManuscriptSaveOutcome.Refused, session.RetryLibrarySaveAsync(CancellationToken.None).GetAwaiter().GetResult().Outcome, "The own library's retry saved.");
        Assert.AreEqual(ManuscriptSaveOutcome.Refused, session.DeleteManuscriptAsync(first.Id, CancellationToken.None).GetAwaiter().GetResult().Outcome, "A manuscript of the own library was deleted.");
        StorageFixture.AssertSame(before, folder.Hashes(), "A refused save of the own library wrote a file.");
    }

    // An own session that cannot save traps no one: one standing line says
    // the library is opened to look at; the manuscript page's fields cannot
    // be edited and its Save is off; the Settings page's fields cannot be
    // edited and its Save is off; and either page may be left. The example
    // keeps saving, with no such line.
    [TestMethod]
    public async Task AnOwnSessionsPagesSayTheyCannotSaveAndLetThePersonLeave()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        using DiskLibrarySession session = folder.Open(folder.Ready());
        Assert.IsTrue(await session.LoadAsync(CancellationToken.None), "The own library did not load.");
        ShellViewModel shell = LibrarySessionTests.ShellOver(session);

        CollectionAssert.AreEqual(new[] { ShellViewModel.LookOnlyNotice }, shell.NoticeStrip.StandingNotices.Select(notice => notice.Text).ToArray(), "Not one standing line.");

        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, session.Manuscripts[0].Id)), "The manuscript page did not show.");
        var page = (ManuscriptEditorViewModel)shell.CurrentPage;
        Assert.IsTrue(page.IsLoaded);
        Assert.IsTrue(page.IsReadOnly && ((OverviewSection)page.SelectedSection!).IsReadOnly, "The manuscript page's fields can be edited.");
        Assert.IsFalse(page.CanSave, "The manuscript page offers Save.");
        Assert.IsFalse(await page.SaveAsync(), "The manuscript page saved.");
        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Settings)), "The manuscript page could not be left.");

        var settings = (SettingsPageViewModel)shell.CurrentPage;
        Assert.IsTrue(settings.IsLoaded);
        Assert.IsFalse(settings.IsEditable, "The Settings page's fields can be edited.");
        Assert.IsFalse(settings.CanSave, "The Settings page offers Save.");
        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Board)), "The Settings page could not be left.");
        CollectionAssert.AreEqual(new[] { ShellViewModel.LookOnlyNotice }, shell.NoticeStrip.StandingNotices.Select(notice => notice.Text).ToArray(), "The standing line did not stay, alone.");

        var example = new MemorySession([], LargeLibraryFixture.Today);
        Assert.IsEmpty(LibrarySessionTests.ShellOver(example).NoticeStrip.StandingNotices, "The example says it cannot save.");
        Assert.IsTrue(new SettingsPageViewModel(new Navigator(PageCatalog.Standard, example, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer()).Services).IsEditable,
            "The example's Settings cannot be edited.");
    }

    // The own session's save works today, shown over a copy in the temporary
    // folder with the guard lifted for the test alone: the Preview lifts the
    // switch, not a save path still to be written. The lift holds the
    // session to the temporary folder.
    [TestMethod]
    public void AnOwnSessionWhoseGuardATestLiftedSavesItsCopy()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        using (DiskLibrarySession session = folder.Open(folder.Ready(), liftGuardForTest: true))
        {
            Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult());
            Assert.IsFalse(session.IsReadOnly, "The test's lift did not reach the session.");
            session.Manuscripts[0].Title = "Saved through the own session";

            SaveOutcome outcome = session.SaveAsync(CancellationToken.None).GetAwaiter().GetResult();
            Assert.AreEqual(SaveOutcomeKind.Saved, outcome.Kind, outcome.Message);
        }

        List<Manuscript> read = new ManuscriptRepository(folder.DataFolder, folder.ManagedLibraryRoot).Load();
        CollectionAssert.Contains(read.Select(manuscript => manuscript.Title).ToArray(), "Saved through the own session", "The save did not reach the library file.");

        string outside = Path.Combine(Path.GetPathRoot(Path.GetTempPath())!, "PaperRoute-not-made-" + Guid.NewGuid().ToString("N"));
        Assert.ThrowsExactly<ArgumentException>(
            () => DiskLibrarySession.OpenOwn(folder.Hold, folder.Ready(), outside, folder.ManagedLibraryRoot, LargeLibraryFixture.Today, liftGuardInTemporaryFolder: true),
            "An own session that may save was opened outside the temporary folder.");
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
            () => DiskLibrarySession.OpenOwn(other, ready, folder.DataRoot, folder.ManagedLibraryRoot, LargeLibraryFixture.Today, liftGuardInTemporaryFolder: false),
            "The own library opened with a hold on another library.");
        Assert.ThrowsExactly<ArgumentNullException>(
            () => DiskLibrarySession.OpenOwn(folder.Hold, null!, folder.DataRoot, folder.ManagedLibraryRoot, LargeLibraryFixture.Today, liftGuardInTemporaryFolder: false),
            "The own library opened without a storage step that passed.");
        Assert.ThrowsExactly<ArgumentNullException>(
            () => DiskLibrarySession.OpenOwn(null!, ready, folder.DataRoot, folder.ManagedLibraryRoot, LargeLibraryFixture.Today, liftGuardInTemporaryFolder: false),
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
