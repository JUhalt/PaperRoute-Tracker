using System.Security.Cryptography;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.Desktop.Tests.ImportExport;

// Import BibTeX / RIS through the session, on a library in this test's own
// folder in the temporary folder (#434, build 19, IMPORTBIB): a real .bib
// and a real .ris file read from that folder, reviewed, imported, and read
// back from the disk by a second session; the copy 1.0.x keeps before an
// import, with its names and its place; a write that fails; and a file with
// nothing in it. The machine is the app's, on the test's interface thread.
[TestClass]
public sealed class ImportBibliographyDiskTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialImportBib-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "in"));
        LargeLibraryFixture.Create(_root, 4);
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

    // A person's own library: the two new records of a .bib file are
    // imported, the one whose title the library holds stays out, and a
    // second session reads them from the disk with their people. The copy
    // kept before the import is the library's two files as they were before
    // the first record was written, named as 1.0.x names them, in the data
    // folder's backups folder.
    [TestMethod]
    public void ABibTeXFileIsImportedSavedAndReadBack()
    {
        using DiskLibrarySession session = Open(LibraryKind.Own);
        string held = session.Manuscripts[0].Title;
        int count = session.Manuscripts.Count;
        string file = Write("refs.bib", ImportSamples.Bib.Replace("Another Name for It", held, StringComparison.Ordinal));
        string manuscriptsBefore = Hash(DataFile("manuscripts.json"));
        string? authorsBefore = File.Exists(DataFile("authors.json")) ? Hash(DataFile("authors.json")) : null;
        var flow = new Flow(session, file);

        flow.RunToReview();
        CollectionAssert.AreEqual(new[] { true, false, true }, flow.Machine.Review!.Rows.Select(row => row.IsChecked).ToArray());
        Assert.StartsWith("DUPLICATE: Title already exists in PaperRoute.", flow.Machine.Review.Rows[1].Note);
        Assert.AreEqual(manuscriptsBefore, Hash(DataFile("manuscripts.json")), "Reading the file wrote the library.");
        Assert.IsFalse(Directory.Exists(DataFile("backups")) && Directory.GetFiles(DataFile("backups"), "*pre-import*").Length > 0, "A copy was kept before anything was to be imported.");

        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Closed is not null, "The import did not close its panel: " + flow.Machine.StatusLine);
        string backups = DataFile("backups");
        Assert.StartsWith("Bibliography import complete. Imported: 2. Duplicates skipped: 0. Reusable authors created: ", flow.Closed!.Notice);
        Assert.EndsWith(" A copy of your library from before this import is in: " + backups, flow.Closed.Notice);
        Assert.HasCount(count + 2, session.Manuscripts);
        Assert.IsFalse(session.SaveFailed);

        // The copy: made before the first record was written.
        string copy = Directory.GetFiles(backups, "manuscripts_pre-import_*.json").Single();
        Assert.MatchesRegex(@"^manuscripts_pre-import_\d{8}_\d{6}\.json$", Path.GetFileName(copy));
        Assert.AreEqual(manuscriptsBefore, Hash(copy), "The copy is not the library as it was before the import.");
        Assert.AreNotEqual(manuscriptsBefore, Hash(DataFile("manuscripts.json")));
        if (authorsBefore is not null)
        {
            string people = Directory.GetFiles(backups, "authors_pre-import_*.json").Single();
            Assert.AreEqual(authorsBefore, Hash(people), "The copy is not the author library as it was before the import.");
            Assert.AreEqual(Path.GetFileName(copy).Replace("manuscripts", "authors", StringComparison.Ordinal), Path.GetFileName(people), "The two copies do not share their time.");
        }

        using DiskLibrarySession again = Open(LibraryKind.Own);
        Assert.HasCount(count + 2, again.Manuscripts);
        Assert.AreEqual(1, again.Manuscripts.Count(record => record.Title == held), "The likely duplicate was imported unchecked.");
        Manuscript found = again.Manuscripts.Single(record => record.Title == "A New Finding");
        Assert.AreEqual(
            (PaperStage.Published, ManuscriptLocation.Published, "10.1000/new", "Journal of Tests", "4", new DateTime(2021, 1, 1)),
            (found.CurrentStage, found.Location, found.Metadata.Doi, found.Metadata.PublicationJournal, found.Metadata.Volume, found.Metadata.PublishedDate!.Value));
        Assert.AreEqual("new2021", found.Metadata.ExternalIdentifiers["bibtex:citation-key"]);
        CollectionAssert.AreEqual(
            new[] { "Jane Smith", "John Doe" },
            found.Authors.Select(link => again.AuthorLibrary!.Authors.Single(person => person.Id == link.AuthorId).DisplayName).ToArray(),
            "The manuscript's people are not in the author library on disk, in the file's order.");
        Manuscript working = again.Manuscripts.Single(record => record.Title == "A Working Paper");
        Assert.AreEqual((PaperStage.Idea, ManuscriptLocation.Pipeline), (working.CurrentStage, working.Location));
        Assert.AreEqual(found.Authors[0].AuthorId, working.Authors.Single().AuthorId, "The same person was made twice.");
    }

    // The example library and a .ris file: one record left out by the
    // person, and the likely duplicate checked by them, which is then
    // imported.
    [TestMethod]
    public void ARisFileIsImportedSavedAndReadBack()
    {
        using DiskLibrarySession session = Open(LibraryKind.Example);
        string held = session.Manuscripts[0].Title;
        int count = session.Manuscripts.Count;
        string file = Write("refs.ris", ImportSamples.Ris.Replace(ImportSamples.HeldTitle, held, StringComparison.Ordinal));
        var flow = new Flow(session, file);

        flow.RunToReview();
        Assert.AreEqual("Import RIS", flow.Machine.Texts.Title);
        IReadOnlyList<UseRow> rows = flow.Machine.Review!.Rows;
        CollectionAssert.AreEqual(new[] { true, false, true }, rows.Select(row => row.IsChecked).ToArray());
        rows[1].IsChecked = true;
        rows[2].IsChecked = false;
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Closed is not null, "The import did not close its panel: " + flow.Machine.StatusLine);
        Assert.StartsWith("Bibliography import complete. Imported: 2. Duplicates skipped: 0.", flow.Closed!.Notice);

        using DiskLibrarySession again = Open(LibraryKind.Example);
        Assert.HasCount(count + 2, again.Manuscripts);
        Assert.AreEqual(2, again.Manuscripts.Count(record => record.Title == held), "The duplicate the person checked was left out.");
        Assert.IsFalse(again.Manuscripts.Any(record => record.Title == "A RIS Chapter"), "A record the person cleared was imported.");
        Manuscript found = again.Manuscripts.Single(record => record.Title == "A RIS Finding");
        Assert.AreEqual(
            (PaperStage.Published, ManuscriptLocation.Published, "10.1000/ris", "Journal of Tests"),
            (found.CurrentStage, found.Location, found.Metadata.Doi, found.Metadata.PublicationJournal));
        Assert.AreEqual("ris", found.Metadata.ExternalIdentifiers["bibliography:source-format"]);
        CollectionAssert.AreEqual(
            new[] { "Jane Smith", "Edgar Poe" },
            found.Authors.Select(link => again.AuthorLibrary!.Authors.Single(person => person.Id == link.AuthorId).DisplayName).ToArray());
    }

    // A write that cannot go through: the panel says so and waits, the
    // library on disk and in memory is as it was, and the next try imports
    // the records once.
    [TestMethod]
    public void AFailedSaveSaysSoAndLeavesTheLibraryAsItWas()
    {
        // The clock is the test's: the copy kept before each try is named by
        // the second, and the second try comes a minute after the first.
        var instant = new DateTimeOffset(2026, 10, 16, 14, 5, 9, TimeSpan.Zero);
        var first = new FixedClock(instant);
        FixedClock? second = null;
        try
        {
            FailThenImport(() =>
            {
                first.Dispose();
                second = new FixedClock(instant.AddMinutes(1));
            });
        }
        finally
        {
            // Each puts back the clock it found: the real one, in this order.
            second?.Dispose();
            first.Dispose();
        }
    }

    private void FailThenImport(Action aMinuteLater)
    {
        using DiskLibrarySession session = Open(LibraryKind.Own);
        int count = session.Manuscripts.Count;
        string before = Hash(DataFile("manuscripts.json"));
        var flow = new Flow(session, Write("refs.bib", ImportSamples.Bib));
        flow.RunToReview();

        string blocker = DataFile("manuscripts.tmp");
        Directory.CreateDirectory(blocker);
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Machine.Step == StageStep.Review && !flow.Machine.IsInputBlocked && flow.Machine.StatusLine.Length > 0, "The failed import said nothing.");
        Assert.Contains("Nothing was imported.", flow.Machine.StatusLine);
        Assert.IsNull(flow.Closed, "A failed import closed its panel.");
        Assert.HasCount(count, session.Manuscripts);
        Assert.IsFalse(session.Manuscripts.Any(record => record.Title == "A New Finding"), "The library holds a record that was not saved.");
        Assert.AreEqual(before, Hash(DataFile("manuscripts.json")), "The disk holds an import that failed.");

        Directory.Delete(blocker);
        aMinuteLater();
        using (DiskLibrarySession onDisk = Open(LibraryKind.Own))
        {
            Assert.HasCount(count, onDisk.Manuscripts);
        }

        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Closed is not null, flow.Machine.StatusLine);
        using DiskLibrarySession again = Open(LibraryKind.Own);
        Assert.HasCount(count + 3, again.Manuscripts);
        Assert.AreEqual(1, again.Manuscripts.Count(record => record.Title == "A New Finding"));
        Assert.IsTrue(again.Manuscripts.SelectMany(record => record.Authors).All(link => again.AuthorLibrary!.Authors.Any(person => person.Id == link.AuthorId)), "A manuscript names a person the author library lacks.");
    }

    // The copy comes first: when it cannot be made, nothing is written, the
    // author file, which an import writes before the library, included.
    [TestMethod]
    public void ACopyThatCannotBeMadeImportsNothing()
    {
        using DiskLibrarySession session = Open(LibraryKind.Example);
        int count = session.Manuscripts.Count;
        string file = Write("refs.bib", ImportSamples.Bib);
        File.WriteAllText(DataFile("backups"), "A file where the copies' folder would be.");
        Dictionary<string, string> before = Hashes();
        var flow = new Flow(session, file);
        flow.RunToReview();
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Machine.Step == StageStep.Review && !flow.Machine.IsInputBlocked && flow.Machine.StatusLine.Length > 0, "The failed import said nothing.");

        Assert.EndsWith(" Nothing was imported.", flow.Machine.StatusLine);
        Assert.IsNull(flow.Closed, "An import with no copy closed its panel.");
        Assert.HasCount(count, session.Manuscripts);
        CollectionAssert.AreEquivalent(before.ToList(), Hashes().ToList(), "Something was written without the copy.");
    }

    // The people of an import are written before its records, so an author
    // file that cannot be written, or that was damaged since the library was
    // opened with no previous save to read instead, stops the import: both
    // files stay as they are byte for byte, the damaged one is not replaced
    // by the copy held in memory, and the open library is as it was. (The
    // library is saved once before, so that this version's one backup of it
    // is made and only the author file can fail.)
    [TestMethod]
    [DataRow(false, DisplayName = "An author file that cannot be written")]
    [DataRow(true, DisplayName = "An author file that can no longer be read")]
    public void AnImportWhoseAuthorFileFailsImportsNothing(bool damaged)
    {
        using DiskLibrarySession session = Open(LibraryKind.Own);
        SaveOutcome first = Task.Run(() => session.SaveAsync(CancellationToken.None)).GetAwaiter().GetResult();
        Assert.AreEqual(SaveOutcomeKind.Saved, first.Kind, first.Message);
        int count = session.Manuscripts.Count;
        int people = session.AuthorLibrary!.Authors.Count;
        byte[] whole = File.ReadAllBytes(DataFile("authors.json"));
        string blocker = DataFile("authors.json.tmp");
        if (damaged)
        {
            File.WriteAllText(DataFile("authors.json"), "{ not an author library");
            File.Delete(DataFile("authors.bak"));
        }
        else
        {
            // A folder where the new file is written first.
            Directory.CreateDirectory(blocker);
        }

        string authors = Hash(DataFile("authors.json"));
        string manuscripts = Hash(DataFile("manuscripts.json"));
        var flow = new Flow(session, Write("refs.bib", ImportSamples.Bib));
        flow.RunToReview();
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Machine.Step == StageStep.Review && !flow.Machine.IsInputBlocked && flow.Machine.StatusLine.Length > 0, "The failed import said nothing.");

        Assert.EndsWith(" Nothing was imported.", flow.Machine.StatusLine);
        Assert.IsNull(flow.Closed, "An import that failed closed its panel.");
        Assert.AreEqual(authors, Hash(DataFile("authors.json")), "The import wrote the author file.");
        Assert.AreEqual(manuscripts, Hash(DataFile("manuscripts.json")), "The import wrote the library without its people.");
        Assert.HasCount(count, session.Manuscripts);
        Assert.HasCount(people, session.AuthorLibrary!.Authors);

        // With the author file whole again, the library opens as it was.
        if (damaged)
        {
            File.WriteAllBytes(DataFile("authors.json"), whole);
        }
        else
        {
            Directory.Delete(blocker);
        }

        using DiskLibrarySession again = Open(LibraryKind.Own);
        Assert.HasCount(count, again.Manuscripts);
        Assert.HasCount(people, again.AuthorLibrary!.Authors);
    }
    // A file with nothing in it, and one that is no bibliography: the panel
    // says so, offers no import, and nothing in the test's folder but the
    // file itself is added or changed.
    [TestMethod]
    [DataRow("empty.bib", "", "The BibTeX file was empty.")]
    [DataRow("empty.ris", "", "The RIS file was empty.")]
    [DataRow("notes.txt", "Dear all, the meeting is on Tuesday.", "PaperRoute could not determine whether this file is BibTeX or RIS.")]
    public void AnEmptyOrMalformedFileSaysSoAndChangesNothing(string name, string content, string line)
    {
        using DiskLibrarySession session = Open(LibraryKind.Own);
        int count = session.Manuscripts.Count;
        string file = Write(name, content);
        Dictionary<string, string> before = Hashes();
        var flow = new Flow(session, file);
        flow.RunToReview();

        Assert.Contains(line, flow.Machine.StatusLine);
        Assert.IsFalse(flow.Machine.HasRows);
        Assert.IsFalse(flow.Machine.ApplyCommand.CanExecute(null));
        flow.Press(flow.Machine.CloseCommand);
        Assert.IsNull(flow.Closed!.Notice);
        Assert.HasCount(count, session.Manuscripts);
        CollectionAssert.AreEquivalent(before.ToList(), Hashes().ToList(), "Something was written.");
    }

    // The session's own answers: nothing to add, and other library work
    // running, are refused with nothing written.
    [TestMethod]
    public async Task AnImportOfNothingIsRefusedAndWritesNothing()
    {
        using DiskLibrarySession session = Open(LibraryKind.Own);
        Dictionary<string, string> before = Hashes();
        ImportOutcome outcome = await session.ImportAsync([], new LibraryChanges(), CancellationToken.None);
        Assert.AreEqual((SaveOutcomeKind.Refused, string.Empty), (outcome.Write.Kind, outcome.CopiesFolder));
        CollectionAssert.AreEquivalent(before.ToList(), Hashes().ToList(), "Something was written.");

        using var unloaded = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), Path.Combine(_root, "settings"), LibraryKind.Own, LargeLibraryFixture.Today, prepare: null, snapshot: null);
        outcome = await unloaded.ImportAsync([Papers.Paper("Before the load")], new LibraryChanges(), CancellationToken.None);
        Assert.AreEqual(SaveOutcomeKind.Refused, outcome.Write.Kind, "A library not read yet was written.");
        CollectionAssert.AreEquivalent(before.ToList(), Hashes().ToList(), "Something was written.");
    }

    private string DataFile(string name) => Path.Combine(_root, "data", name);

    private string Write(string name, string content)
    {
        string path = Path.Combine(_root, "in", name);
        File.WriteAllText(path, content);
        return path;
    }

    private Dictionary<string, string> Hashes() =>
        Directory.GetFiles(_root, "*", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(_root, path).Replace('\\', '/'), Hash, StringComparer.Ordinal);

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private DiskLibrarySession Open(LibraryKind kind)
    {
        // A person's own library as the tests open one: held to the temporary folder.
        DiskLibrarySession session = kind == LibraryKind.Own
            ? new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), Path.Combine(_root, "settings"), kind, LargeLibraryFixture.Today, prepare: null, snapshot: null)
            : new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), Path.Combine(_root, "settings"), kind, LargeLibraryFixture.Today);

        // Off the interface thread: waiting there for a load that comes
        // back there would never end.
        Assert.IsTrue(Task.Run(() => session.LoadAsync(CancellationToken.None)).GetAwaiter().GetResult(), "The library did not load.");
        return session;
    }

    // One panel of the import over the session on disk, reading the real file.
    private sealed class Flow
    {
        public Flow(DiskLibrarySession session, string file)
        {
            var adapter = new ImportReviewStage(session, new BibliographyImportSource(file), new LibraryImportDoor(session));
            Machine = Ui.Enter(() => new StageViewModel(adapter, new FakeOnlineServices(), new ManualTicker(), new ManualDebouncer()));
            Machine.Closed += (_, e) => Closed = e;
        }

        public InterfaceThread Ui { get; } = new();

        public StageViewModel Machine { get; }

        public StageClosedEventArgs? Closed { get; private set; }

        public void Press(System.Windows.Input.ICommand command) => Ui.Do(() => command.Execute(null));

        public void WaitFor(Func<bool> state, string what) => Assert.IsTrue(Ui.RunUntil(state, StageMachineTests.Limit), what);

        public void RunToReview()
        {
            Press(Machine.RunCommand);
            WaitFor(() => Machine.Step == StageStep.Review, "The file's read did not reach its review: " + Machine.StatusLine);
        }
    }
}
