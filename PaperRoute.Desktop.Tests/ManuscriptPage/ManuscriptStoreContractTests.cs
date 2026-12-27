using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using static PaperRoute.Desktop.Tests.LibrarySaveTests;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// One contract for both stores (build 9's design 2.5; SV2): the page's tests
// run on FakeManuscriptStore, the app on DiskLibrarySession, so wherever their
// rules could differ, the same test runs over each ("fake", and "disk": the
// session over the example library in a temporary folder). A failure is
// scripted in the fake and made on disk by a folder where the core writes its
// temporary file (PageSaveOnDiskTests). Each test checks what the page reads
// afterwards: the outcome, the session's record, the author file, IsBusy,
// LastLibrarySaveFailed, and the events (every write that ran raises
// SaveStateChanged as it starts and once it has ended, then LibraryChanged;
// a refused one raises nothing).
[TestClass]
public sealed class ManuscriptStoreContractTests : StorageCheckedTests
{
    private const string DiskFull = "The disk is full.";

    // A library that may not save refuses the page's save (its author write
    // included), the retry and the delete, and changes nothing.
    [TestMethod]
    [DataRow("fake")]
    [DataRow("disk")]
    public async Task AStoreThatCannotSaveRefusesEveryWrite(string kind)
    {
        using StoreUnderTest under = await StoreUnderTest.Make(kind, canSave: false);
        IManuscriptStore store = under.Store;
        Manuscript saved = store.Manuscripts[0];
        string title = saved.Title;
        (WorkingCopy copy, Manuscript candidate) = Retitled(store, saved, "Saved where nothing may be");
        AuthorRecord person = AddPerson(copy, ref candidate);
        Events events = Events.Of(store);

        Assert.IsFalse(store.CanSave);
        Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await store.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None)).Outcome, "The save was not refused.");
        Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await store.RetryLibrarySaveAsync(CancellationToken.None)).Outcome, "The retry was not refused.");
        Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await store.DeleteManuscriptAsync(saved.Id, CancellationToken.None)).Outcome, "The delete was not refused.");

        Assert.AreSame(saved, store.Find(saved.Id), "A refused delete removed the record.");
        Assert.AreEqual(title, saved.Title, "A refused save reached the record.");
        Assert.IsFalse(under.AuthorFile().Authors.Any(author => author.Id == person.Id), "A refused save wrote the page's person.");
        events.AreNone();
    }

    // While a page save runs, the store is busy and refuses a second save, a
    // retry and a delete; the first then ends as usual.
    [TestMethod]
    [DataRow("fake")]
    [DataRow("disk")]
    public async Task AStoreRefusesEveryWriteWhileASaveRuns(string kind)
    {
        using StoreUnderTest under = await StoreUnderTest.Make(kind);
        IManuscriptStore store = under.Store;
        (WorkingCopy first, Manuscript firstCandidate) = Retitled(store, store.Manuscripts[0], "Saved while others waited");
        Manuscript other = store.Manuscripts[1];
        string otherTitle = other.Title;
        (WorkingCopy second, Manuscript secondCandidate) = Retitled(store, other, "Refused while a save ran");

        Task<ManuscriptSaveResult> save = under.HeldSave(firstCandidate, first.Delta);

        Assert.IsTrue(store.IsBusy, "The store is not busy while a save runs.");
        Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await store.SaveManuscriptAsync(secondCandidate, second.Delta, CancellationToken.None)).Outcome, "A second save was not refused.");
        Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await store.RetryLibrarySaveAsync(CancellationToken.None)).Outcome, "A retry was not refused.");
        Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await store.DeleteManuscriptAsync(other.Id, CancellationToken.None)).Outcome, "A delete was not refused.");
        under.Release();

        Assert.AreEqual(ManuscriptSaveOutcome.Saved, (await save).Outcome);
        Assert.IsFalse(store.IsBusy);
        Assert.AreEqual("Saved while others waited", store.Manuscripts[0].Title);
        Assert.AreEqual(otherTitle, other.Title, "A refused save reached its record.");
        Assert.AreSame(other, store.Find(other.Id), "A refused delete removed its record.");
    }

    // A save that wrote: the candidate is copied into the store's own record
    // (the same object), the page's person is in the author file, and the
    // library's failed-save flag clears.
    [TestMethod]
    [DataRow("fake")]
    [DataRow("disk")]
    public async Task ASavedCandidateReachesTheRecordTheAuthorFileAndTheFlag(string kind)
    {
        using StoreUnderTest under = await StoreUnderTest.Make(kind);
        IManuscriptStore store = under.Store;
        await under.MakeTheLibrarySaveFail();
        Manuscript saved = store.Manuscripts[0];
        (WorkingCopy copy, Manuscript candidate) = Retitled(store, saved, "Saved through the store");
        AuthorRecord person = AddPerson(copy, ref candidate);
        Events events = Events.Of(store);

        ManuscriptSaveResult result = await store.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None);

        Assert.AreEqual(ManuscriptSaveOutcome.Saved, result.Outcome, result.Message);
        Assert.AreSame(saved, store.Find(saved.Id), "The store replaced its record; a save copies the candidate into it.");
        Assert.AreEqual("Saved through the store", saved.Title);
        Assert.IsTrue(saved.Authors.Any(author => author.AuthorId == person.Id), "The record does not name the page's person.");
        Assert.IsTrue(under.AuthorFile().Authors.Any(author => author.Id == person.Id), "The page's person is not in the author file.");
        Assert.IsFalse(store.LastLibrarySaveFailed, "A save that wrote did not clear the library's failed-save flag.");
        Assert.IsFalse(store.IsBusy);
        events.AreOneWrite();
    }

    // A candidate whose record the store lacks is added after the last record
    // (the design's 2.7 gives unit 4's new manuscript "SaveManuscriptAsync
    // appends a record not in the list"); every record the store held stays
    // where it was, the same object.
    [TestMethod]
    [DataRow("fake")]
    [DataRow("disk")]
    public async Task ASaveOfARecordTheStoreLacksAddsItAtTheEnd(string kind)
    {
        using StoreUnderTest under = await StoreUnderTest.Make(kind);
        IManuscriptStore store = under.Store;
        Manuscript[] held = [.. store.Manuscripts];
        var fresh = new Manuscript
        {
            Id = Guid.NewGuid(),
            Title = "Not in the library",
            CurrentStage = PaperStage.Draft,
            StageEnteredDate = new DateTime(2026, 3, 2),
        };
        (WorkingCopy copy, Manuscript candidate) = Retitled(store, fresh, "Added by its first save");
        Events events = Events.Of(store);

        ManuscriptSaveResult result = await store.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None);

        Assert.AreEqual(ManuscriptSaveOutcome.Saved, result.Outcome, result.Message);
        Assert.HasCount(held.Length + 1, store.Manuscripts);
        for (int at = 0; at < held.Length; at++)
        {
            Assert.AreSame(held[at], store.Manuscripts[at], $"The save moved or replaced record {at} the store held.");
        }

        Assert.AreEqual(fresh.Id, store.Manuscripts[^1].Id, "The new record is not after the last one.");
        Assert.AreEqual("Added by its first save", store.Find(fresh.Id)?.Title);
        events.AreOneWrite();
    }

    // The library write fails after the author write: Failed, saying the
    // author file was written, which holds the person; the record is as it
    // was, and so is the library's flag.
    [TestMethod]
    [DataRow("fake", false)]
    [DataRow("fake", true)]
    [DataRow("disk", false)]
    [DataRow("disk", true)]
    public async Task AFailureAfterTheAuthorWriteKeepsTheRecordAndTheFlag(string kind, bool failedBefore)
    {
        using StoreUnderTest under = await StoreUnderTest.Make(kind);
        IManuscriptStore store = under.Store;
        if (failedBefore)
        {
            await under.MakeTheLibrarySaveFail();
        }

        Manuscript saved = store.Manuscripts[0];
        string title = saved.Title;
        (WorkingCopy copy, Manuscript candidate) = Retitled(store, saved, "Not saved");
        AuthorRecord person = AddPerson(copy, ref candidate);
        under.FailNextLibraryWrite(authorsWritten: true);
        Events events = Events.Of(store);

        ManuscriptSaveResult result = await store.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None);

        Assert.AreEqual(ManuscriptSaveOutcome.Failed, result.Outcome);
        Assert.IsTrue(result.AuthorLibraryWritten, "The failure does not say that the author file was written.");
        Assert.IsTrue(under.AuthorFile().Authors.Any(author => author.Id == person.Id), "The author file does not hold the page's person.");
        Assert.AreSame(saved, store.Find(saved.Id));
        Assert.AreEqual(title, saved.Title, "A failed save reached the record.");
        Assert.IsFalse(saved.Authors.Any(author => author.AuthorId == person.Id), "A failed save named the person in the record.");
        Assert.AreEqual(failedBefore, store.LastLibrarySaveFailed, "A failed page save changed the library's failed-save flag.");
        Assert.IsFalse(store.IsBusy);
        events.AreOneWrite();
    }

    // The author write fails: Failed, with nothing written and nothing changed.
    [TestMethod]
    [DataRow("fake")]
    [DataRow("disk")]
    public async Task AFailedAuthorWriteWritesNothing(string kind)
    {
        using StoreUnderTest under = await StoreUnderTest.Make(kind);
        IManuscriptStore store = under.Store;
        Manuscript saved = store.Manuscripts[0];
        string title = saved.Title;
        (WorkingCopy copy, Manuscript candidate) = Retitled(store, saved, "Not saved");
        AuthorRecord person = AddPerson(copy, ref candidate);
        under.FailNextAuthorWrite();
        Events events = Events.Of(store);

        ManuscriptSaveResult result = await store.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None);

        Assert.AreEqual(ManuscriptSaveOutcome.Failed, result.Outcome);
        Assert.IsFalse(result.AuthorLibraryWritten);
        Assert.IsFalse(under.AuthorFile().Authors.Any(author => author.Id == person.Id), "A failed author write wrote the person.");
        Assert.AreEqual(title, saved.Title);
        Assert.IsFalse(store.LastLibrarySaveFailed);
        events.AreOneWrite();
    }

    // D6: a delete that fails keeps the record; one that writes removes it
    // and clears the flag; a record the library lacks is refused.
    [TestMethod]
    [DataRow("fake")]
    [DataRow("disk")]
    public async Task ADeleteChangesMemoryOnlyWhenItSucceeds(string kind)
    {
        using StoreUnderTest under = await StoreUnderTest.Make(kind);
        IManuscriptStore store = under.Store;
        Manuscript doomed = store.Manuscripts[1];
        int count = store.Manuscripts.Count;
        under.FailNextLibraryWrite(authorsWritten: false);
        Events failing = Events.Of(store);

        ManuscriptSaveResult failed = await store.DeleteManuscriptAsync(doomed.Id, CancellationToken.None);

        Assert.AreEqual(ManuscriptSaveOutcome.Failed, failed.Outcome);
        Assert.AreSame(doomed, store.Find(doomed.Id), "A failed delete removed the record.");
        Assert.HasCount(count, store.Manuscripts);
        failing.AreOneWrite();

        under.Unblock();
        await under.MakeTheLibrarySaveFail();
        Assert.AreEqual(ManuscriptSaveOutcome.Saved, (await store.DeleteManuscriptAsync(doomed.Id, CancellationToken.None)).Outcome);
        Assert.IsNull(store.Find(doomed.Id), "A delete that wrote kept the record.");
        Assert.HasCount(count - 1, store.Manuscripts);
        Assert.IsFalse(store.LastLibrarySaveFailed, "A delete that wrote the library did not clear the flag.");

        Events refused = Events.Of(store);
        Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await store.DeleteManuscriptAsync(doomed.Id, CancellationToken.None)).Outcome,
            "A delete of a record the library lacks was not refused.");
        refused.AreNone();
    }

    // "Save tries again" is the library's own save: a failure keeps the flag
    // set, a good one clears it.
    [TestMethod]
    [DataRow("fake")]
    [DataRow("disk")]
    public async Task ARetryKeepsTheFlagUntilItSucceeds(string kind)
    {
        using StoreUnderTest under = await StoreUnderTest.Make(kind);
        IManuscriptStore store = under.Store;
        await under.MakeTheLibrarySaveFail();
        under.FailNextLibraryWrite(authorsWritten: false);
        Events events = Events.Of(store);

        ManuscriptSaveResult failed = await store.RetryLibrarySaveAsync(CancellationToken.None);

        Assert.AreEqual(ManuscriptSaveOutcome.Failed, failed.Outcome);
        Assert.IsFalse(failed.AuthorLibraryWritten);
        Assert.IsTrue(store.LastLibrarySaveFailed, "A failed retry cleared the flag.");
        events.AreOneWrite();

        under.Unblock();
        Assert.AreEqual(ManuscriptSaveOutcome.Saved, (await store.RetryLibrarySaveAsync(CancellationToken.None)).Outcome);
        Assert.IsFalse(store.LastLibrarySaveFailed, "A retry that wrote did not clear the flag.");
    }

    private static (WorkingCopy Copy, Manuscript Candidate) Retitled(IManuscriptStore store, Manuscript saved, string title)
    {
        var copy = new WorkingCopy();
        copy.Load(saved, store.ReadAuthorLibrary());
        copy.Edit(working => working.Title = title);
        return (copy, Candidate(copy));
    }

    private static AuthorRecord AddPerson(WorkingCopy copy, ref Manuscript candidate)
    {
        var person = new AuthorRecord { Id = Guid.NewGuid(), GivenName = "Contract", FamilyName = "Person" };
        copy.EditLibrary(delta => delta.Authors.Add(person));
        copy.Edit(working => working.Authors.Add(new ManuscriptAuthor { AuthorId = person.Id }));
        candidate = Candidate(copy);
        return person;
    }

    private static Manuscript Candidate(WorkingCopy copy)
    {
        SaveAttempt attempt = copy.BuildCandidate(CoreClock.Now);
        Assert.IsTrue(attempt.IsReady, $"The page would not save: {attempt.Refusal} {attempt.Requirement}");
        Assert.IsNotNull(attempt.Candidate);
        return attempt.Candidate;
    }

    // The events a store raises from now on.
    private sealed class Events
    {
        private int _states;
        private int _changes;

        public static Events Of(IManuscriptStore store)
        {
            var events = new Events();
            store.SaveStateChanged += (_, _) => events._states++;
            store.LibraryChanged += (_, _) => events._changes++;
            return events;
        }

        public void AreOneWrite()
        {
            Assert.AreEqual(2, _states, "SaveStateChanged is raised as a write starts and once it has ended.");
            Assert.AreEqual(1, _changes, "LibraryChanged is raised once after a write that ran, whatever it ended in.");
        }

        public void AreNone() => Assert.AreEqual(0, _states + _changes, "A refused write raised an event.");
    }

    // One store under the contract, over the example library, and the ways
    // a test makes it fail or hold.
    private abstract class StoreUnderTest : IDisposable
    {
        public abstract IManuscriptStore Store { get; }

        public static async Task<StoreUnderTest> Make(string kind, bool canSave = true) => kind switch
        {
            "fake" => new FakeUnderTest(canSave),
            "disk" => await DiskUnderTest.Open(canSave),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "A store is \"fake\" or \"disk\"."),
        };

        // What the author file holds now.
        public abstract AuthorLibraryData AuthorFile();

        // The next write of the library fails (after the author write, when
        // the save has page-made records to write first).
        public abstract void FailNextLibraryWrite(bool authorsWritten);

        // The next write of the author file fails.
        public abstract void FailNextAuthorWrite();

        // Writes succeed again.
        public abstract void Unblock();

        // The library's own save fails once, setting its flag.
        public abstract Task MakeTheLibrarySaveFail();

        // A page save, caught while it runs, until Release.
        public abstract Task<ManuscriptSaveResult> HeldSave(Manuscript candidate, LibraryChanges delta);

        public abstract void Release();

        public abstract void Dispose();
    }

    private sealed class FakeUnderTest : StoreUnderTest
    {
        private readonly FakeManuscriptStore _store;

        public FakeUnderTest(bool canSave)
        {
            var example = ExampleLibraryService.Create(LargeLibraryFixture.Today);
            _store = new FakeManuscriptStore(example.Manuscripts, example.Library) { CanSave = canSave };
        }

        public override IManuscriptStore Store => _store;

        public override AuthorLibraryData AuthorFile() => _store.AuthorFile;

        public override void FailNextLibraryWrite(bool authorsWritten) =>
            _store.Results.Enqueue(ManuscriptSaveResult.Failed(DiskFull, authorsWritten));

        public override void FailNextAuthorWrite() =>
            _store.Results.Enqueue(ManuscriptSaveResult.Failed(DiskFull, authorLibraryWritten: false));

        public override void Unblock() => _store.Results.Clear();

        public override Task MakeTheLibrarySaveFail()
        {
            _store.LastLibrarySaveFailed = true;
            return Task.CompletedTask;
        }

        public override Task<ManuscriptSaveResult> HeldSave(Manuscript candidate, LibraryChanges delta)
        {
            _store.HoldNextSave = true;
            return _store.SaveManuscriptAsync(candidate, delta, CancellationToken.None);
        }

        public override void Release() => _store.Release();

        public override void Dispose()
        {
        }
    }

    private sealed class DiskUnderTest : StoreUnderTest
    {
        private readonly string _root;
        private readonly string _data;
        private readonly DiskLibrarySession _session;
        private readonly List<string> _blockers = [];
        private HeldWork? _held;

        private DiskUnderTest(string root, string data, DiskLibrarySession session)
        {
            _root = root;
            _data = data;
            _session = session;
        }

        public override IManuscriptStore Store => _session;

        // The example, written by the fixture; for a store that cannot save,
        // a read-only snapshot of it.
        public static async Task<DiskUnderTest> Open(bool canSave)
        {
            string root = Path.Combine(Path.GetTempPath(), "PaperRoute-StoreContract-" + Guid.NewGuid().ToString("N"));
            DiskLibrarySession session;
            string data;
            if (canSave)
            {
                LargeLibraryFixture.WriteExample(root);
                data = Path.Combine(root, "data");
                session = new DiskLibrarySession(data, Path.Combine(root, "library"), root, LibraryKind.Example, LargeLibraryFixture.Today);
            }
            else
            {
                string source = Path.Combine(root, "source");
                string sessionFolder = Path.Combine(root, "session");
                LargeLibraryFixture.WriteExample(source);
                SnapshotCopy copy = ReadOnlySnapshot.Copy(source, Path.Combine(sessionFolder, "current-data"), sessionFolder);
                data = Path.Combine(copy.DestinationFolder, ReadOnlySnapshot.DataFolderName);
                session = new DiskLibrarySession(copy, Path.Combine(sessionFolder, "managed-library"), LargeLibraryFixture.Today);
            }

            Assert.IsTrue(await session.LoadAsync(CancellationToken.None), "The load was refused.");
            Assert.IsNotEmpty(session.Manuscripts, "The library did not load.");
            return new DiskUnderTest(root, data, session);
        }

        public override AuthorLibraryData AuthorFile() => new AuthorLibraryRepository(_data).Load();

        public override void FailNextLibraryWrite(bool authorsWritten) => Block(PageSaveOnDiskTests.LibraryTemporaryFile);

        public override void FailNextAuthorWrite() => Block(PageSaveOnDiskTests.AuthorTemporaryFile);

        public override void Unblock()
        {
            foreach (string blocker in _blockers)
            {
                Directory.Delete(blocker);
            }

            _blockers.Clear();
        }

        public override async Task MakeTheLibrarySaveFail()
        {
            Block(PageSaveOnDiskTests.LibraryTemporaryFile);
            Assert.AreEqual(SaveOutcomeKind.Failed, (await _session.SaveAsync(CancellationToken.None)).Kind, "The blocked library save did not fail.");
            Unblock();
        }

        public override Task<ManuscriptSaveResult> HeldSave(Manuscript candidate, LibraryChanges delta)
        {
            _held = new HeldWork(_session);
            Task<ManuscriptSaveResult> save = _session.SaveManuscriptAsync(candidate, delta, CancellationToken.None);
            _held.WaitUntilHeld();
            return save;
        }

        public override void Release() => _held?.Release();

        public override void Dispose()
        {
            _held?.Dispose();
            _session.Dispose();
            try
            {
                Directory.Delete(_root, recursive: true);
            }
            catch (IOException)
            {
                // Left for the system's temporary-file clean-up.
            }
        }

        private void Block(string temporaryFile)
        {
            string blocker = Path.Combine(_data, temporaryFile);
            Directory.CreateDirectory(blocker);
            _blockers.Add(blocker);
        }
    }
}
