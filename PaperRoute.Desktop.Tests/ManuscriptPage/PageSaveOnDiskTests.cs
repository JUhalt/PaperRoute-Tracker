using System.Text.Json;
using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using static PaperRoute.Desktop.Tests.LibrarySaveTests;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// The manuscript page's save on disk (build 9's design, section 5, D-1 to
// D-14; SV2): DiskLibrarySession as IManuscriptStore, on a library each test
// writes in a temporary folder of its own. Candidates are built as the page
// builds them, through a WorkingCopy over the session's record. A write is
// made to fail without a seam (the design's 5): a folder where the core puts
// its temporary file, authors.json.tmp (StorageFile.Write) or manuscripts.tmp
// (ManuscriptRepository.Save), which both open with FileMode.Create; the test
// asserts what the failure leaves, never the exception's type, which differs
// by system. Every fault test in this class compares a hash list of every
// file under the library before and after (ManuscriptStoreContractTests
// checks what the page reads, over the fake and this session, and leaves
// the files to this class). A write caught while it runs is held on its
// worker (LibrarySaveTests.HeldWork); nothing waits a fixed time.
[TestClass]
public sealed class PageSaveOnDiskTests : StorageCheckedTests
{
    // Where the core writes before it replaces each file.
    internal const string AuthorTemporaryFile = "authors.json.tmp";
    internal const string LibraryTemporaryFile = "manuscripts.tmp";

    private static readonly DateTimeOffset FirstSave = new(2031, 7, 4, 9, 15, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset SecondSave = new(2031, 7, 5, 16, 40, 0, TimeSpan.Zero);

    private string _root = string.Empty;

    private string DataDirectory => Path.Combine(_root, "data");

    private string ManagedDirectory => Path.Combine(_root, "library");

    private string LibraryFile => Path.Combine(DataDirectory, "manuscripts.json");

    private string AuthorFile => Path.Combine(DataDirectory, "authors.json");

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-PageSave-" + Guid.NewGuid().ToString("N"));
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
    }

    // D-1: the library is written with the edited record in its place, and
    // every other record's text in the file is byte for byte what it was. Only
    // the library file and its backup change; the session's own record is
    // the one the page edited, now holding what was saved.
    [TestMethod]
    public async Task ASaveWritesTheEditedRecordAndEveryOtherIsByteIdentical()
    {
        LargeLibraryFixture.Create(_root, 4);
        using DiskLibrarySession session = await LoadedSession();
        Manuscript saved = session.Manuscripts[1];
        IReadOnlyDictionary<string, string> before = FileState(_root);
        (Guid[] order, Dictionary<Guid, string> records) = Records(LibraryFile);
        (WorkingCopy copy, Manuscript candidate) = Retitled(session, saved, "Saved from the manuscript page");

        ManuscriptSaveResult result = await session.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None);

        Assert.AreEqual(ManuscriptSaveOutcome.Saved, result.Outcome, result.Message);
        string[] changed = Changed(before, FileState(_root));
        CollectionAssert.Contains(changed, "data/manuscripts.json", "The save did not write manuscripts.json.");
        CollectionAssert.IsSubsetOf(changed, new[] { "data/manuscripts.json", "data/manuscripts.bak" },
            "A page save with no page-made records changed other files than the library file and its backup: " + string.Join(", ", changed));
        (Guid[] orderAfter, Dictionary<Guid, string> after) = Records(LibraryFile);
        CollectionAssert.AreEqual(order, orderAfter, "The save changed which records the library holds, or their order.");
        foreach (Guid id in order.Where(id => id != saved.Id))
        {
            Assert.AreEqual(records[id], after[id], $"The save changed the text of record {id}, which the page did not edit.");
        }

        Assert.AreEqual("Saved from the manuscript page", TitleIn(after[saved.Id]), "The edited record on disk does not hold the new title.");
        Assert.AreSame(saved, session.Find(saved.Id), "The session's record was replaced; the save copies into it.");
        Assert.AreEqual("Saved from the manuscript page", saved.Title, "The session's record does not hold what was saved.");
    }

    // The append of the design's 2.7 (unit 4 gets it from unit 3) on disk: a
    // record the library lacks is written after the last one, and every
    // other record's text in the file is byte for byte what it was.
    [TestMethod]
    public async Task ASaveOfARecordTheLibraryLacksAppendsItOnDisk()
    {
        Manuscript first = Paper("A Study Already Saved");
        Manuscript second = Paper("Another Study Already Saved");
        WriteLibrary(first, second);
        using DiskLibrarySession session = await LoadedSession();
        (_, Dictionary<Guid, string> records) = Records(LibraryFile);
        Manuscript fresh = Paper("A Study Not Yet Saved");
        var copy = new WorkingCopy();
        copy.Load(fresh, session.ReadAuthorLibrary());
        copy.Edit(working => working.Title = "A Study Saved Once");

        Assert.AreEqual(ManuscriptSaveOutcome.Saved, (await session.SaveManuscriptAsync(Candidate(copy), copy.Delta, CancellationToken.None)).Outcome);

        (Guid[] order, Dictionary<Guid, string> after) = Records(LibraryFile);
        CollectionAssert.AreEqual(new[] { first.Id, second.Id, fresh.Id }, order, "The new record is not after the last one on disk.");
        Assert.AreEqual(records[first.Id], after[first.Id], "The save changed the text of a record it did not write.");
        Assert.AreEqual(records[second.Id], after[second.Id], "The save changed the text of a record it did not write.");
        Assert.AreEqual("A Study Saved Once", TitleIn(after[fresh.Id]));
    }

    // D-2: the author write fails (a page-made person to write), so nothing is
    // written at all: every file is byte for byte as it was, and memory too.
    [TestMethod]
    public async Task AFailedAuthorWriteLeavesBothFilesByteForByte()
    {
        LargeLibraryFixture.Create(_root, 3);
        using DiskLibrarySession session = await LoadedSession();
        Manuscript saved = session.Manuscripts[0];
        (WorkingCopy copy, Manuscript candidate) = Retitled(session, saved, "Not saved");
        AddPerson(copy, NewPerson("Unwritten"), ref candidate);
        Block(AuthorTemporaryFile);
        IReadOnlyDictionary<string, string> before = FileState(_root);
        string memory = Memory(session);

        ManuscriptSaveResult result = await session.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None);

        Assert.AreEqual(ManuscriptSaveOutcome.Failed, result.Outcome, "The blocked author write did not fail the save.");
        Assert.IsFalse(result.AuthorLibraryWritten, "The save says the author file was written.");
        Assert.IsFalse(string.IsNullOrWhiteSpace(result.Message), "The failure carries no message to show.");
        CollectionAssert.AreEquivalent(before.ToArray(), FileState(_root).ToArray(), "A save whose author write failed changed a file.");
        Assert.AreEqual(memory, Memory(session), "A save whose author write failed changed the session's records or author library.");
        Assert.IsFalse(session.LastLibrarySaveFailed, "A failed page save set the library's failed-save flag.");
        Assert.IsFalse(session.IsBusy);
    }

    // D-3: the library write fails with no page-made records: the library
    // file and every other file stay as they were, and so does memory.
    [TestMethod]
    public async Task AFailedManuscriptWriteLeavesTheFileAndMemoryAsBefore()
    {
        LargeLibraryFixture.Create(_root, 3);
        using DiskLibrarySession session = await LoadedSession();
        Manuscript saved = session.Manuscripts[0];
        string title = saved.Title;
        (WorkingCopy copy, Manuscript candidate) = Retitled(session, saved, "Not saved");
        Block(LibraryTemporaryFile);
        IReadOnlyDictionary<string, string> before = FileState(_root);
        string memory = Memory(session);

        ManuscriptSaveResult result = await session.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None);

        Assert.AreEqual(ManuscriptSaveOutcome.Failed, result.Outcome, "The blocked library write did not fail the save.");
        Assert.IsFalse(result.AuthorLibraryWritten, "With no page-made records, no author file is written.");
        CollectionAssert.AreEquivalent(before.ToArray(), FileState(_root).ToArray(), "A failed library write changed a file.");
        Assert.AreEqual(memory, Memory(session), "A failed library write changed the session's records.");
        Assert.AreEqual(title, saved.Title, "A failed save reached the session's record.");
    }

    // D-4: the author file is written and then the library write fails: the
    // only change on disk is the author file (and its backup), which holds the
    // new person; no manuscript on disk names that person. The session's
    // author library is the one written; its records stay as they were.
    [TestMethod]
    public async Task AFailedManuscriptWriteAfterTheAuthorWriteLeavesOnlyUnreferencedNewPeople()
    {
        LargeLibraryFixture.Create(_root, 3);
        using DiskLibrarySession session = await LoadedSession();
        Manuscript saved = session.Manuscripts[0];
        (WorkingCopy copy, Manuscript candidate) = Retitled(session, saved, "Not saved");
        AuthorRecord person = NewPerson("Written first");
        AddPerson(copy, person, ref candidate);
        Block(LibraryTemporaryFile);
        IReadOnlyDictionary<string, string> before = FileState(_root);
        string records = JsonSerializer.Serialize(session.Manuscripts);
        Guid[] people = [.. ReadAuthors().Authors.Select(author => author.Id)];

        ManuscriptSaveResult result = await session.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None);

        Assert.AreEqual(ManuscriptSaveOutcome.Failed, result.Outcome, "The blocked library write did not fail the save.");
        Assert.IsTrue(result.AuthorLibraryWritten, "The save does not say that the author file was written first.");
        string[] changed = Changed(before, FileState(_root));
        CollectionAssert.Contains(changed, "data/authors.json", "The author file was not written first.");
        CollectionAssert.IsSubsetOf(changed, new[] { "data/authors.json", "data/authors.bak" },
            "A save whose library write failed changed more than the author file: " + string.Join(", ", changed));
        CollectionAssert.AreEquivalent(people.Append(person.Id).ToArray(), ReadAuthors().Authors.Select(author => author.Id).ToArray(),
            "The author file does not hold exactly the people it held and the new one.");
        Assert.IsFalse((await File.ReadAllTextAsync(LibraryFile)).Contains(person.Id.ToString(), StringComparison.OrdinalIgnoreCase),
            "A manuscript on disk names the person whose save failed.");
        Assert.AreEqual(records, JsonSerializer.Serialize(session.Manuscripts), "The failed save changed the session's records.");
        Assert.IsTrue(session.AuthorLibrary?.Authors.Any(author => author.Id == person.Id), "The session's author library is not the one written.");
        Assert.IsFalse(session.LastLibrarySaveFailed, "A failed page save set the library's failed-save flag.");
    }

    // D-5: the page's records are added onto the author file as it is on disk
    // when the save runs, not onto the copy read when the page opened: a
    // person another writer added meanwhile is kept.
    [TestMethod]
    public async Task TheDeltaIsAddedToTheFileOnDisk()
    {
        LargeLibraryFixture.Create(_root, 3);
        using DiskLibrarySession session = await LoadedSession();
        Manuscript saved = session.Manuscripts[0];
        (WorkingCopy copy, Manuscript candidate) = Retitled(session, saved, "Saved with a new person");
        AuthorRecord mine = NewPerson("Made on the page");
        AddPerson(copy, mine, ref candidate);

        var other = new AuthorLibraryRepository(DataDirectory);
        AuthorLibraryData meanwhile = other.Load();
        AuthorRecord theirs = NewPerson("Added elsewhere");
        meanwhile.Authors.Add(theirs);
        other.Save(meanwhile);
        Guid[] onDisk = [.. meanwhile.Authors.Select(author => author.Id)];

        ManuscriptSaveResult result = await session.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None);

        Assert.AreEqual(ManuscriptSaveOutcome.Saved, result.Outcome, result.Message);
        CollectionAssert.AreEquivalent(onDisk.Append(mine.Id).ToArray(), ReadAuthors().Authors.Select(author => author.Id).ToArray(),
            "The author file does not hold what was on disk plus the page's person.");
        Assert.IsTrue(session.AuthorLibrary?.Authors.Any(author => author.Id == theirs.Id), "The session's author library is not the file written.");
    }

    // D-6: a journal added on the page is written (today's page writes the
    // author library through SaveKeepingJournals, which takes the journals
    // from disk and so would drop it), and the journals on disk stay.
    [TestMethod]
    public async Task AnInlineJournalIsSaved()
    {
        LargeLibraryFixture.Create(_root, 3);
        using DiskLibrarySession session = await LoadedSession();
        Guid[] journals = [.. ReadAuthors().Journals.Select(journal => journal.Id)];
        Assert.IsNotEmpty(journals, "The fixture wrote no journals.");
        (WorkingCopy copy, Manuscript candidate) = Retitled(session, session.Manuscripts[0], "Saved with a new journal");
        var journal = new JournalRecord { Id = Guid.NewGuid(), Name = "Journal Added on the Page" };
        copy.EditLibrary(delta => delta.Journals.Add(journal));
        copy.Edit(working =>
        {
            working.TargetJournal = journal.Name;
            working.TargetJournalId = journal.Id;
        });
        candidate = Candidate(copy);

        ManuscriptSaveResult result = await session.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None);

        Assert.AreEqual(ManuscriptSaveOutcome.Saved, result.Outcome, result.Message);
        CollectionAssert.AreEquivalent(journals.Append(journal.Id).ToArray(), ReadAuthors().Journals.Select(item => item.Id).ToArray(),
            "The author file does not hold the journals it held and the one added on the page.");
        Assert.AreEqual("Journal Added on the Page", ReadAuthors().Journals.Single(item => item.Id == journal.Id).Name);
    }

    // The session writes a copy of the page's records, never the page's own
    // objects (the core's save normalises what it writes in place, a null
    // string becoming an empty one), and the copy is whole: the author file a
    // page save writes, with every person, affiliation, journal and tag colour
    // of the example as page-made records, is byte for byte the file the
    // core writes from the same records itself.
    [TestMethod]
    public async Task ThePagesRecordsReachTheAuthorFileWholeAndStayAsThePageMadeThem()
    {
        WriteLibrary(Paper("A Study Saved With Many Records"));
        using DiskLibrarySession session = await LoadedSession();
        (_, Manuscript candidate) = Retitled(session, session.Manuscripts[0], "A Study Saved With Many Records, Retitled");
        AuthorLibraryData example = ExampleLibraryService.Create(LargeLibraryFixture.Today).Library;
        AuthorRecord unnormalised = NewPerson("With no middle name");
        unnormalised.MiddleName = null;
        var delta = new LibraryChanges();
        delta.Authors.AddRange(example.Authors);
        delta.Authors.Add(unnormalised);
        delta.Affiliations.AddRange(example.Affiliations);
        delta.Journals.AddRange(example.Journals);
        delta.TagColors.AddRange(example.TagColors);
        Assert.IsNotEmpty(delta.Affiliations, "The example has no affiliations to copy.");
        Assert.IsNotEmpty(delta.Journals, "The example has no journals to copy.");
        string asMade = JsonSerializer.Serialize(delta);

        Assert.AreEqual(ManuscriptSaveOutcome.Saved, (await session.SaveManuscriptAsync(candidate, delta, CancellationToken.None)).Outcome);

        Assert.AreEqual(asMade, JsonSerializer.Serialize(delta), "The save changed the page's own records: it wrote them, not a copy.");
        Assert.IsNull(unnormalised.MiddleName, "The save normalised the page's own person.");
        string expectedFolder = Path.Combine(_root, "expected");
        var expected = new AuthorLibraryData();
        delta.ApplyTo(expected);
        new AuthorLibraryRepository(expectedFolder).Save(expected);
        Assert.AreEqual(Hash(Path.Combine(expectedFolder, "authors.json")), Hash(AuthorFile),
            "The author file a page save wrote differs from the one the core writes from the same records: the session's copy lost something.");
    }

    // D-7: the record's publication check matches on disk survive a page
    // save, which writes the candidate, not the session's record.
    [TestMethod]
    public async Task ASaveKeepsThePublicationMatchesOnDisk()
    {
        Manuscript paper = Paper("A Study With Matches");
        paper.PublicationMatches.Add(new PublicationMatch { Id = Guid.NewGuid(), Doi = "10.1000/one", Title = "A Study With Matches" });
        paper.PublicationMatches.Add(new PublicationMatch { Id = Guid.NewGuid(), Doi = "10.1000/two", Title = "A Study With Matches, Again" });
        WriteLibrary(paper, Paper("Another Study"));
        using DiskLibrarySession session = await LoadedSession();
        (WorkingCopy copy, Manuscript candidate) = Retitled(session, session.Find(paper.Id)!, "A Study With Matches, Retitled");

        Assert.AreEqual(ManuscriptSaveOutcome.Saved, (await session.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None)).Outcome);

        using DiskLibrarySession again = await LoadedSession();
        Manuscript reread = again.Find(paper.Id)!;
        Assert.AreEqual("A Study With Matches, Retitled", reread.Title);
        CollectionAssert.AreEqual(new[] { "10.1000/one", "10.1000/two" }, reread.PublicationMatches.Select(match => match.Doi).ToArray(),
            "A page save erased or changed the publication matches on disk.");
    }

    // D-8, first half: a page save that writes the library clears the flag a
    // failed library save set (#113).
    [TestMethod]
    public async Task ASuccessfulSaveClearsTheLibraryFailureFlag()
    {
        LargeLibraryFixture.Create(_root, 3);
        using DiskLibrarySession session = await LoadedSession();
        string blocker = Block(LibraryTemporaryFile);
        Assert.AreEqual(SaveOutcomeKind.Failed, (await session.SaveAsync(CancellationToken.None)).Kind);
        Assert.IsTrue(session.LastLibrarySaveFailed, "The failed library save did not set the flag the page reads.");
        Directory.Delete(blocker);
        (WorkingCopy copy, Manuscript candidate) = Retitled(session, session.Manuscripts[0], "Saved after a failure");
        int states = 0;
        session.SaveStateChanged += (_, _) => states++;

        Assert.AreEqual(ManuscriptSaveOutcome.Saved, (await session.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None)).Outcome);

        Assert.IsFalse(session.LastLibrarySaveFailed, "A page save that wrote the library did not clear the flag.");
        Assert.IsFalse(session.SaveFailed);
        Assert.AreEqual(2, states, "SaveStateChanged is raised as the save starts and once it has ended.");
    }

    // D-8, second half (the page design's answer of November 28 for page
    // saves): a failed page save leaves the library's flag as it was, set or
    // not, whether the author write or the library write failed.
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public async Task AFailedPageSaveLeavesTheFlagAsItWas(bool failedBefore, bool authorWriteFails)
    {
        LargeLibraryFixture.Create(_root, 3);
        using DiskLibrarySession session = await LoadedSession();
        Block(LibraryTemporaryFile);
        if (failedBefore)
        {
            Assert.AreEqual(SaveOutcomeKind.Failed, (await session.SaveAsync(CancellationToken.None)).Kind);
        }

        if (authorWriteFails)
        {
            Block(AuthorTemporaryFile);
        }

        (WorkingCopy copy, Manuscript candidate) = Retitled(session, session.Manuscripts[0], "Not saved");
        AddPerson(copy, NewPerson("Maybe written"), ref candidate);
        Assert.AreEqual(failedBefore, session.LastLibrarySaveFailed);
        IReadOnlyDictionary<string, string> before = FileState(_root);

        ManuscriptSaveResult result = await session.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None);

        Assert.AreEqual(ManuscriptSaveOutcome.Failed, result.Outcome);
        Assert.AreEqual(!authorWriteFails, result.AuthorLibraryWritten);
        Assert.AreEqual(failedBefore, session.LastLibrarySaveFailed, "A failed page save changed the library's failed-save flag.");
        string[] changed = Changed(before, FileState(_root));
        if (authorWriteFails)
        {
            Assert.IsEmpty(changed, "A save whose author write failed changed a file: " + string.Join(", ", changed));
        }
        else
        {
            CollectionAssert.Contains(changed, "data/authors.json", "The author file was not written first.");
            CollectionAssert.IsSubsetOf(changed, new[] { "data/authors.json", "data/authors.bak" },
                "A save whose library write failed changed more than the author file: " + string.Join(", ", changed));
        }
    }

    // D-9, second half: while a page save runs (held on its worker before it
    // writes), the store is busy, and a second page save, a retry, a delete,
    // a library save and a load are each refused at once, writing nothing and
    // starting no worker. Once the first ends, only its edit is on disk.
    [TestMethod]
    public async Task TheStoreRefusesASecondSaveWhileOneRuns()
    {
        LargeLibraryFixture.Create(_root, 3);
        using DiskLibrarySession session = await LoadedSession();
        Manuscript first = session.Manuscripts[0];
        Manuscript second = session.Manuscripts[1];
        string secondTitle = second.Title;
        (WorkingCopy firstCopy, Manuscript firstCandidate) = Retitled(session, first, "Saved while others waited");
        (WorkingCopy secondCopy, Manuscript secondCandidate) = Retitled(session, second, "Refused while a save ran");
        IReadOnlyDictionary<string, string> before = FileState(_root);
        using var held = new HeldWork(session);

        Task<ManuscriptSaveResult> save = session.SaveManuscriptAsync(firstCandidate, firstCopy.Delta, CancellationToken.None);
        held.WaitUntilHeld();

        Assert.IsTrue(session.IsBusy, "The store is not busy while a page save runs.");
        Assert.IsTrue(session.IsWorking, "The page save is not library work: the Board would read records the worker normalises.");
        Task<ManuscriptSaveResult> again = session.SaveManuscriptAsync(secondCandidate, secondCopy.Delta, CancellationToken.None);
        Task<ManuscriptSaveResult> retry = session.RetryLibrarySaveAsync(CancellationToken.None);
        Task<ManuscriptSaveResult> delete = session.DeleteManuscriptAsync(second.Id, CancellationToken.None);
        Task<SaveOutcome> library = session.SaveAsync(CancellationToken.None);
        Task<bool> load = session.LoadAsync(CancellationToken.None);
        foreach ((string what, Task task) in new (string, Task)[] { ("a second page save", again), ("a retry", retry), ("a delete", delete), ("a library save", library), ("a load", load) })
        {
            Assert.IsTrue(task.IsCompleted, $"{what} while a page save runs did not return at once.");
        }

        Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await again).Outcome, "A second page save while one runs was not refused.");
        Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await retry).Outcome, "A retry while a page save runs was not refused.");
        Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await delete).Outcome, "A delete while a page save runs was not refused.");
        Assert.AreEqual(SaveOutcomeKind.Refused, (await library).Kind, "A library save while a page save runs was not refused.");
        Assert.IsFalse(await load, "A load while a page save runs was not refused.");
        Assert.AreEqual(1, held.Entries, "A refused write started a worker of its own.");
        CollectionAssert.AreEquivalent(before.ToArray(), FileState(_root).ToArray(), "Something was written while the page save was held before its write.");

        held.Release();
        Assert.AreEqual(ManuscriptSaveOutcome.Saved, (await save).Outcome);
        Assert.IsFalse(session.IsBusy);
        using DiskLibrarySession reread = await LoadedSession();
        Assert.AreEqual("Saved while others waited", reread.Find(first.Id)?.Title);
        Assert.AreEqual(secondTitle, reread.Find(second.Id)?.Title, "The refused page save reached the disk.");
        Assert.AreEqual(secondTitle, second.Title, "The refused page save reached the session's record.");
    }

    // The same rule the other way round: while a load runs, and while the
    // library's own save runs, a page save and a delete are refused at once
    // and write nothing.
    [TestMethod]
    public async Task APageSaveWhileALoadOrALibrarySaveRunsIsRefused()
    {
        LargeLibraryFixture.Create(_root, 3);
        using DiskLibrarySession session = await LoadedSession();
        Guid id = session.Manuscripts[0].Id;
        string title = session.Manuscripts[0].Title;
        (WorkingCopy copy, Manuscript candidate) = Retitled(session, session.Manuscripts[0], "Refused");
        AddPerson(copy, NewPerson("Refused"), ref candidate);
        IReadOnlyDictionary<string, string> before = FileState(_root);

        using (var held = new HeldWork(session))
        {
            Task<bool> load = session.LoadAsync(CancellationToken.None);
            held.WaitUntilHeld();
            Task<ManuscriptSaveResult> save = session.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None);
            Task<ManuscriptSaveResult> delete = session.DeleteManuscriptAsync(id, CancellationToken.None);
            Assert.IsTrue(save.IsCompleted && delete.IsCompleted, "A page save or a delete while a load runs did not return at once.");
            Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await save).Outcome, "A page save while a load runs was not refused.");
            Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await delete).Outcome, "A delete while a load runs was not refused.");
            held.Release();
            Assert.IsTrue(await load);
        }

        CollectionAssert.AreEquivalent(before.ToArray(), FileState(_root).ToArray(), "A page save refused during a load wrote something.");
        using (var held = new HeldWork(session))
        {
            Task<SaveOutcome> library = session.SaveAsync(CancellationToken.None);
            held.WaitUntilHeld();
            Task<ManuscriptSaveResult> save = session.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None);
            Task<ManuscriptSaveResult> delete = session.DeleteManuscriptAsync(id, CancellationToken.None);
            Assert.IsTrue(save.IsCompleted && delete.IsCompleted, "A page save or a delete while the library's save runs did not return at once.");
            Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await save).Outcome, "A page save while the library's save runs was not refused.");
            Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await delete).Outcome, "A delete while the library's save runs was not refused.");
            held.Release();
            Assert.AreEqual(SaveOutcomeKind.Saved, (await library).Kind);
        }

        Assert.AreEqual(before["data/authors.json"], Hash(AuthorFile), "A refused page save wrote the author file.");
        using DiskLibrarySession reread = await LoadedSession();
        Assert.AreEqual(title, reread.Find(id)?.Title, "A refused page save reached the disk.");
    }

    // D-10, first half (D6): a delete whose write fails keeps the record, in
    // memory and on disk.
    [TestMethod]
    public async Task ADeleteThatFailsKeepsTheRecordInMemory()
    {
        LargeLibraryFixture.Create(_root, 3);
        using DiskLibrarySession session = await LoadedSession();
        Manuscript doomed = session.Manuscripts[1];
        int count = session.Manuscripts.Count;
        Block(LibraryTemporaryFile);
        IReadOnlyDictionary<string, string> before = FileState(_root);

        ManuscriptSaveResult result = await session.DeleteManuscriptAsync(doomed.Id, CancellationToken.None);

        Assert.AreEqual(ManuscriptSaveOutcome.Failed, result.Outcome, "The blocked delete did not fail.");
        Assert.IsFalse(result.AuthorLibraryWritten);
        Assert.AreSame(doomed, session.Find(doomed.Id), "A delete that failed removed the record from memory.");
        Assert.HasCount(count, session.Manuscripts);
        CollectionAssert.AreEquivalent(before.ToArray(), FileState(_root).ToArray(), "A delete that failed changed a file.");
        Assert.IsFalse(session.LastLibrarySaveFailed, "A failed delete set the library's failed-save flag.");
    }

    // D-10, second half: a delete removes the record from disk and then from
    // memory, and nothing else.
    [TestMethod]
    public async Task ADeleteRemovesItFromDiskAndMemory()
    {
        LargeLibraryFixture.Create(_root, 3);
        using DiskLibrarySession session = await LoadedSession();
        Manuscript doomed = session.Manuscripts[1];
        Guid[] kept = [.. session.Manuscripts.Where(manuscript => manuscript.Id != doomed.Id).Select(manuscript => manuscript.Id)];
        (_, Dictionary<Guid, string> records) = Records(LibraryFile);
        int changes = 0;
        session.LibraryChanged += (_, _) => changes++;

        ManuscriptSaveResult result = await session.DeleteManuscriptAsync(doomed.Id, CancellationToken.None);

        Assert.AreEqual(ManuscriptSaveOutcome.Saved, result.Outcome, result.Message);
        Assert.IsNull(session.Find(doomed.Id), "The deleted record is still in memory.");
        CollectionAssert.AreEqual(kept, session.Manuscripts.Select(manuscript => manuscript.Id).ToArray(), "The delete changed the other records in memory.");
        (Guid[] orderAfter, Dictionary<Guid, string> after) = Records(LibraryFile);
        CollectionAssert.AreEqual(kept, orderAfter, "The library file does not hold exactly the other records, in order.");
        foreach (Guid id in kept)
        {
            Assert.AreEqual(records[id], after[id], $"The delete changed the text of record {id}.");
        }

        Assert.AreEqual(1, changes, "LibraryChanged is raised once after the delete.");
        Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await session.DeleteManuscriptAsync(doomed.Id, CancellationToken.None)).Outcome,
            "A delete of a record the library no longer holds was not refused.");
    }

    // D-11: a page save writes the candidate, a clone, in the record's place.
    // The repository stages managed folders the library no longer names, by
    // comparing with what its own load or last save named; the candidate names
    // the same versions, so no managed folder moves, on the first page save
    // or the next, nor on the library save after them.
    [TestMethod]
    public async Task APageSaveRemovesNoManagedFolderTheLibraryStillNames()
    {
        LargeLibraryFixture.Create(_root, 4);
        using DiskLibrarySession session = await LoadedSession();
        Manuscript saved = session.Manuscripts.First(manuscript => manuscript.Versions.Any(version => version.IsManagedCopy));
        IReadOnlyDictionary<string, string> managed = FileState(ManagedDirectory);
        Assert.IsNotEmpty(managed, "The fixture wrote no managed files.");
        (WorkingCopy copy, Manuscript candidate) = Retitled(session, saved, "Saved with its versions");

        Assert.AreEqual(ManuscriptSaveOutcome.Saved, (await session.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None)).Outcome);
        CollectionAssert.AreEquivalent(managed.ToArray(), FileState(ManagedDirectory).ToArray(), "The first page save moved or changed a managed file the library still names.");

        copy.AcceptSaved(candidate);
        copy.Edit(working => working.Title = "Saved with its versions again");
        Assert.AreEqual(ManuscriptSaveOutcome.Saved, (await session.SaveManuscriptAsync(Candidate(copy), copy.Delta, CancellationToken.None)).Outcome);
        CollectionAssert.AreEquivalent(managed.ToArray(), FileState(ManagedDirectory).ToArray(), "The second page save moved or changed a managed file the library still names.");

        Assert.AreEqual(SaveOutcomeKind.Saved, (await session.SaveAsync(CancellationToken.None)).Kind);
        CollectionAssert.AreEquivalent(managed.ToArray(), FileState(ManagedDirectory).ToArray(), "The library save after the page saves moved a managed file.");
    }

    // LibrarySaveTests.TheSaveWarningComesBack for the page: a page save that
    // removes a version whose folder a file in use keeps in place goes
    // through, and its result carries the repository's warning naming the
    // folder (2.5 step 5), as a retry does while the folder is still held.
    // The retry after that, once nothing holds the folder, moves it and
    // carries no warning.
    [TestMethod]
    public async Task ThePageSaveWarningComesBack()
    {
        LargeLibraryFixture.Create(_root, 3);
        using DiskLibrarySession session = await LoadedSession();
        (Manuscript saved, ManuscriptVersion draft, string folder) = FirstDraft(session, ManagedDirectory);
        var copy = new WorkingCopy();
        copy.Load(saved, session.ReadAuthorLibrary());
        copy.Edit(working => ManuscriptVersionService.DeleteVersion(working, draft.Id));
        Manuscript candidate = Candidate(copy);

        ManuscriptSaveResult kept;
        ManuscriptSaveResult retried;
        using (HoldInPlace(folder, draft.LocalFilePath))
        {
            kept = await session.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None);
            retried = await session.RetryLibrarySaveAsync(CancellationToken.None);
        }

        Assert.AreEqual(ManuscriptSaveOutcome.Saved, kept.Outcome, kept.Message);
        StringAssert.Contains(kept.Warning, folder, "The page save's result does not carry the warning naming the folder left in place.");
        Assert.AreEqual(ManuscriptSaveOutcome.Saved, retried.Outcome, retried.Message);
        StringAssert.Contains(retried.Warning, folder, "The retry's result does not carry the warning naming the folder still held.");
        Assert.IsFalse(session.LastLibrarySaveFailed, "A save with a warning went through: it is not a failure.");
        Assert.IsTrue(Directory.Exists(folder), "The folder held in place was moved.");

        ManuscriptSaveResult next = await session.RetryLibrarySaveAsync(CancellationToken.None);

        Assert.AreEqual(ManuscriptSaveOutcome.Saved, next.Outcome, next.Message);
        Assert.AreEqual(string.Empty, next.Warning, "The next save still warns.");
        Assert.IsFalse(Directory.Exists(folder), "The next save did not move the folder once nothing held it.");
    }

    // D-12: both files a page save writes end every line in CR LF, as the
    // core stores text on every system (StoredText.NewLine), so a library
    // moved between systems compares byte for byte.
    [TestMethod]
    public async Task StoredFilesUseCRLFOnBothSystems()
    {
        LargeLibraryFixture.Create(_root, 3);
        using DiskLibrarySession session = await LoadedSession();
        (WorkingCopy copy, Manuscript candidate) = Retitled(session, session.Manuscripts[0], "Saved on " + Environment.OSVersion.Platform);
        AddPerson(copy, NewPerson("Line ends"), ref candidate);
        string library = Hash(LibraryFile);
        string authors = Hash(AuthorFile);

        Assert.AreEqual(ManuscriptSaveOutcome.Saved, (await session.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None)).Outcome);

        Assert.AreNotEqual(library, Hash(LibraryFile), "The save did not write the library file.");
        Assert.AreNotEqual(authors, Hash(AuthorFile), "The save did not write the author file.");
        foreach (string file in new[] { LibraryFile, AuthorFile })
        {
            string text = await File.ReadAllTextAsync(file);
            StringAssert.Contains(text, "\r\n", $"{Path.GetFileName(file)} has no CR LF line end.");
            int bare = Enumerable.Range(0, text.Length).Count(at => text[at] == '\n' && (at == 0 || text[at - 1] != '\r'));
            Assert.AreEqual(0, bare, $"{Path.GetFileName(file)} has {bare} line ends without CR on {Environment.OSVersion.Platform}.");
        }
    }

    // D-13 (critique M2), on disk: the second save of the same page keeps
    // the first save's stage change, its date and its one event, because the
    // page starts again from what was written (WorkingCopy.AcceptSaved).
    [TestMethod]
    public async Task ASecondSaveKeepsTheFirstSavesStageChangeOnDisk()
    {
        Manuscript paper = Paper("A Study Submitted Once");
        paper.Submissions.Add(new JournalSubmission { JournalName = "Journal of Tests", SubmittedDate = paper.StageEnteredDate.AddDays(-10) });
        WriteLibrary(paper);
        using DiskLibrarySession session = await LoadedSession();
        var copy = new WorkingCopy();
        copy.Load(session.Find(paper.Id)!, session.ReadAuthorLibrary());
        Assert.AreEqual(PaperStage.Draft, copy.Working.CurrentStage);
        int changesBefore = StageChanges(copy.Working);
        copy.HoldStage(PaperStage.Submitted);

        Manuscript first;
        using (new FixedClock(FirstSave))
        {
            first = Candidate(copy);
            Assert.AreEqual(ManuscriptSaveOutcome.Saved, (await session.SaveManuscriptAsync(first, copy.Delta, CancellationToken.None)).Outcome);
        }

        copy.AcceptSaved(first);
        DateTime entered = first.StageEnteredDate;
        copy.Edit(working => working.Title = "A Study Submitted Once, Retitled");
        using (new FixedClock(SecondSave))
        {
            Assert.AreEqual(ManuscriptSaveOutcome.Saved, (await session.SaveManuscriptAsync(Candidate(copy), copy.Delta, CancellationToken.None)).Outcome);
        }

        using DiskLibrarySession reread = await LoadedSession();
        Manuscript onDisk = reread.Find(paper.Id)!;
        Assert.AreEqual("A Study Submitted Once, Retitled", onDisk.Title);
        Assert.AreEqual(PaperStage.Submitted, onDisk.CurrentStage, "The second save erased the first save's stage change on disk.");
        Assert.AreEqual(entered, onDisk.StageEnteredDate, "The second save moved the first save's stage date.");
        Assert.AreEqual(changesBefore + 1, StageChanges(onDisk), "The disk holds the first save's stage event lost, or a second one.");
    }

    // D-14 (critique S5): every write of authors.json goes through the
    // session's one piece of library work, so while a page save runs, a
    // second one with page-made records of its own is refused and its people
    // never reach the file.
    [TestMethod]
    public async Task AnAuthorFileWriteIsRefusedWhileAPageSaveRuns()
    {
        LargeLibraryFixture.Create(_root, 3);
        using DiskLibrarySession session = await LoadedSession();
        (WorkingCopy firstCopy, Manuscript firstCandidate) = Retitled(session, session.Manuscripts[0], "First, with a person");
        AuthorRecord firstPerson = NewPerson("Held");
        AddPerson(firstCopy, firstPerson, ref firstCandidate);
        (WorkingCopy secondCopy, Manuscript secondCandidate) = Retitled(session, session.Manuscripts[1], "Second, with a person");
        AuthorRecord secondPerson = NewPerson("Refused");
        AddPerson(secondCopy, secondPerson, ref secondCandidate);
        string authors = Hash(AuthorFile);
        using var held = new HeldWork(session);

        Task<ManuscriptSaveResult> save = session.SaveManuscriptAsync(firstCandidate, firstCopy.Delta, CancellationToken.None);
        held.WaitUntilHeld();
        ManuscriptSaveResult refused = await session.SaveManuscriptAsync(secondCandidate, secondCopy.Delta, CancellationToken.None);

        Assert.AreEqual(ManuscriptSaveOutcome.Refused, refused.Outcome, "A second author write while a page save runs was not refused.");
        Assert.AreEqual(authors, Hash(AuthorFile), "The author file was written while the first page save was held before its write.");
        held.Release();
        Assert.AreEqual(ManuscriptSaveOutcome.Saved, (await save).Outcome);
        Guid[] people = [.. ReadAuthors().Authors.Select(author => author.Id)];
        CollectionAssert.Contains(people, firstPerson.Id, "The held save's person is not in the author file.");
        CollectionAssert.DoesNotContain(people, secondPerson.Id, "The refused save's person reached the author file.");
    }

    // #480's rule for a listener that throws, kept for page saves: a
    // subscriber of SaveStateChanged that throws as a page save starts does
    // not end it. The store stays busy until the worker has ended, the save
    // is committed as usual, and only then does the task fault, with that
    // subscriber's own exception.
    [TestMethod]
    public async Task ASubscriberThatThrowsAsAPageSaveStartsDoesNotEndIt()
    {
        LargeLibraryFixture.Create(_root, 3);
        using DiskLibrarySession session = await LoadedSession();
        Manuscript saved = session.Manuscripts[0];
        (WorkingCopy copy, Manuscript candidate) = Retitled(session, saved, "Saved past a subscriber that threw");
        using var held = new HeldWork(session);
        var thrown = new InvalidOperationException("A subscriber of SaveStateChanged threw.");
        int states = 0;
        int changes = 0;
        session.SaveStateChanged += (_, _) =>
        {
            if (++states == 1)
            {
                throw thrown;
            }
        };
        session.LibraryChanged += (_, _) => changes++;

        Task<ManuscriptSaveResult> save = session.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None);
        held.WaitUntilHeld();

        Assert.IsFalse(save.IsCompleted, "The page save ended while its worker was held: the subscriber's exception ended it first.");
        Assert.IsTrue(session.IsBusy, "The store is not busy while the worker runs, though a subscriber threw.");
        Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await session.DeleteManuscriptAsync(saved.Id, CancellationToken.None)).Outcome,
            "A delete while the worker runs was not refused, though a subscriber threw.");

        held.Release();
        InvalidOperationException caught = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => save);

        Assert.AreSame(thrown, caught, "The page save did not fault with the subscriber's own exception.");
        Assert.IsFalse(session.IsBusy, "The store stayed busy after the worker had ended.");
        Assert.AreEqual("Saved past a subscriber that threw", saved.Title, "The save was not committed to the session's record.");
        Assert.AreEqual(2, states, "SaveStateChanged is raised once more as the save ends.");
        Assert.AreEqual(1, changes, "LibraryChanged is raised once as the save ends.");
    }

    // Only a kind allowed on purpose may save (the example, and a person's own
    // since 1.1.0-preview.1; a snapshot never): CanSave is false for a kind
    // added later until it is allowed on purpose. A session of such a
    // kind refuses every write of the page's store, the author write and the
    // delete included, and writes nothing.
    [TestMethod]
    public async Task OnlyAKindAllowedOnPurposeCanSaveAManuscript()
    {
        LibraryKind[] kinds = Enum.GetValues<LibraryKind>();
        var later = (LibraryKind)(kinds.Max(kind => (int)kind) + 1);
        LargeLibraryFixture.WriteExample(_root);
        using (DiskLibrarySession example = await LoadedSession())
        {
            Assert.IsTrue(example.CanSave, "The example cannot save.");
        }

        using var session = new DiskLibrarySession(DataDirectory, ManagedDirectory, _root, later, LargeLibraryFixture.Today);
        Assert.IsTrue(await session.LoadAsync(CancellationToken.None));
        Manuscript saved = session.Manuscripts[0];
        string title = saved.Title;
        (WorkingCopy copy, Manuscript candidate) = Retitled(session, saved, "Saved by a kind that may not save");
        AddPerson(copy, NewPerson("Never written"), ref candidate);
        IReadOnlyDictionary<string, string> before = FileState(_root);
        int events = 0;
        session.SaveStateChanged += (_, _) => events++;
        session.LibraryChanged += (_, _) => events++;

        Assert.IsFalse(session.CanSave, "A kind the session does not know can save.");
        Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await session.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None)).Outcome, "Its page save was not refused.");
        Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await session.RetryLibrarySaveAsync(CancellationToken.None)).Outcome, "Its retry was not refused.");
        Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await session.DeleteManuscriptAsync(saved.Id, CancellationToken.None)).Outcome, "Its delete was not refused.");
        CollectionAssert.AreEquivalent(before.ToArray(), FileState(_root).ToArray(), "A kind that may not save wrote a file.");
        Assert.AreEqual(title, saved.Title);
        Assert.AreSame(saved, session.Find(saved.Id));
        Assert.AreEqual(0, events, "A refused write raised an event.");
    }

    // LibrarySaveTests.ASaveAfterALoadThatFailedIsRefused for the page's
    // writes: a library file the load could not read is never saved over, and
    // the author file is not written ahead of a library write that cannot
    // follow. A page save with a page-made person, a retry and a delete are
    // each refused, raise nothing and change no file, authors.json included.
    // (After a failed load the session holds no record, so the delete would be
    // refused for the missing id as well; the page save is the row a check
    // moved out of the shared start would let through.)
    [TestMethod]
    public async Task APageSaveAfterALoadThatFailedIsRefused()
    {
        Directory.CreateDirectory(DataDirectory);
        new AuthorLibraryRepository(DataDirectory).Save(new AuthorLibraryData());
        await File.WriteAllTextAsync(LibraryFile, "{ this is not a library");
        using DiskLibrarySession session = await LoadedSession();
        Assert.AreEqual("Library could not be loaded safely.", session.StartupNotice);
        Manuscript paper = Paper("Saved over a library that could not be read");
        var copy = new WorkingCopy();
        copy.Load(paper, session.ReadAuthorLibrary());
        copy.Edit(working => working.Title = "Never written");
        Manuscript candidate = Candidate(copy);
        AddPerson(copy, NewPerson("Never written"), ref candidate);
        IReadOnlyDictionary<string, string> before = FileState(_root);
        int events = 0;
        session.SaveStateChanged += (_, _) => events++;
        session.LibraryChanged += (_, _) => events++;

        Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await session.SaveManuscriptAsync(candidate, copy.Delta, CancellationToken.None)).Outcome,
            "A page save after a load that could not read the library was not refused.");
        Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await session.RetryLibrarySaveAsync(CancellationToken.None)).Outcome,
            "A retry after a load that could not read the library was not refused.");
        Assert.AreEqual(ManuscriptSaveOutcome.Refused, (await session.DeleteManuscriptAsync(paper.Id, CancellationToken.None)).Outcome,
            "A delete after a load that could not read the library was not refused.");
        CollectionAssert.AreEquivalent(before.ToArray(), FileState(_root).ToArray(), "A refused page write changed a file.");
        Assert.AreEqual(0, events, "A refused write raised an event.");
        Assert.IsEmpty(session.Manuscripts, "A refused page save reached the session's records.");
        Assert.IsFalse(session.LastLibrarySaveFailed);
    }

    private async Task<DiskLibrarySession> LoadedSession()
    {
        var session = new DiskLibrarySession(DataDirectory, ManagedDirectory, _root, LibraryKind.Example, LargeLibraryFixture.Today);
        Assert.IsTrue(await session.LoadAsync(CancellationToken.None), "The load was refused.");
        return session;
    }

    // A library of the given records and an empty author file, written by the
    // core's own repositories.
    private void WriteLibrary(params Manuscript[] manuscripts)
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(ManagedDirectory);
        new AuthorLibraryRepository(DataDirectory).Save(new AuthorLibraryData());
        new ManuscriptRepository(DataDirectory, ManagedDirectory).Save([.. manuscripts]);
    }

    // A folder where the core writes its temporary file: that write fails
    // before anything is replaced.
    private string Block(string temporaryFile)
    {
        string blocker = Path.Combine(DataDirectory, temporaryFile);
        Directory.CreateDirectory(blocker);
        return blocker;
    }

    private AuthorLibraryData ReadAuthors() => new AuthorLibraryRepository(DataDirectory).Load();

    // The page over the session's record, as the frame opens it, with a new
    // title, and the candidate its Save would write.
    private static (WorkingCopy Copy, Manuscript Candidate) Retitled(DiskLibrarySession session, Manuscript saved, string title)
    {
        var copy = new WorkingCopy();
        copy.Load(saved, session.ReadAuthorLibrary());
        copy.Edit(working => working.Title = title);
        return (copy, Candidate(copy));
    }

    // A person made on the page: into the delta and onto the record as an
    // author, and the candidate built again.
    private static void AddPerson(WorkingCopy copy, AuthorRecord person, ref Manuscript candidate)
    {
        copy.EditLibrary(delta => delta.Authors.Add(person));
        copy.Edit(working => working.Authors.Add(new ManuscriptAuthor { AuthorId = person.Id }));
        candidate = Candidate(copy);
    }

    private static Manuscript Candidate(WorkingCopy copy)
    {
        SaveAttempt attempt = copy.BuildCandidate(CoreClock.Now);
        Assert.IsTrue(attempt.IsReady, $"The page would not save: {attempt.Refusal} {attempt.Requirement}");
        Assert.IsNotNull(attempt.Candidate);
        return attempt.Candidate;
    }

    private static AuthorRecord NewPerson(string familyName) => new()
    {
        Id = Guid.NewGuid(),
        GivenName = "Page",
        FamilyName = familyName,
    };

    // A draft in the Pipeline, with no workflow, so the load's reconcile
    // leaves it as it is.
    private static Manuscript Paper(string title) => new()
    {
        Id = Guid.NewGuid(),
        Title = title,
        CurrentStage = PaperStage.Draft,
        StageEnteredDate = new DateTime(2026, 3, 2),
        TargetJournal = "Journal of Tests",
    };

    private static int StageChanges(Manuscript record) =>
        record.History.Count(item => item.Note.StartsWith("Stage changed from ", StringComparison.Ordinal));

    // The session's records and author library, as JSON.
    private static string Memory(DiskLibrarySession session) =>
        JsonSerializer.Serialize(session.Manuscripts) + JsonSerializer.Serialize(session.AuthorLibrary);

    // The library file's records in order, and each record's own text exactly
    // as the file holds it.
    private static (Guid[] Order, Dictionary<Guid, string> Records) Records(string file)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(file));
        JsonElement[] records = [.. document.RootElement.EnumerateArray()];
        return (
            [.. records.Select(record => record.GetProperty(nameof(Manuscript.Id)).GetGuid())],
            records.ToDictionary(record => record.GetProperty(nameof(Manuscript.Id)).GetGuid(), record => record.GetRawText()));
    }

    private static string TitleIn(string record)
    {
        using JsonDocument document = JsonDocument.Parse(record);
        return document.RootElement.GetProperty(nameof(Manuscript.Title)).GetString() ?? string.Empty;
    }
}
