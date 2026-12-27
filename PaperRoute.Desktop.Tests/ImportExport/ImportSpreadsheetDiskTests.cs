using System.Security.Cryptography;
using ClosedXML.Excel;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.Desktop.Tests.ImportExport;

// Import Spreadsheet through the session, on a library in this test's own
// folder in the temporary folder (#434, build 19, IMPORTSHEET): a template
// read, reviewed, imported and read back by a second session, with the copy
// kept before it; a write that fails after it has begun, and the second try;
// a copy that cannot be made; and an author file broken since the start.
[TestClass]
public sealed class ImportSpreadsheetDiskTests : StorageCheckedTests
{
    private readonly SpreadsheetFolder _folder = new();

    [TestInitialize]
    public void CreateLibrary() => LargeLibraryFixture.Create(_folder.Path, 4);

    [TestCleanup]
    public void DeleteFolder() => _folder.Dispose();

    [TestMethod]
    public void ATemplateIsImportedSavedAndReadBack()
    {
        using DiskLibrarySession session = Open();
        string held = session.Manuscripts[0].Title;
        int count = session.Manuscripts.Count;
        string before = Hash("manuscripts.json");
        var flow = new Flow(session, _folder.Template(held));
        flow.RunToReview();
        CollectionAssert.AreEqual(new[] { true, false, true }, flow.Machine.Review!.Rows.Select(row => row.IsChecked).ToArray());
        Assert.AreEqual(before, Hash("manuscripts.json"), "Reading the workbook wrote the library.");
        Assert.IsFalse(Directory.Exists(Data("backups")), "A copy was kept before anything was to be imported.");

        flow.Apply();
        Assert.AreEqual("2 manuscripts were imported successfully. Format: Standard PaperRoute template. A copy of your library from before this import is in: " + Data("backups"), flow.Closed!.Notice);
        Assert.AreEqual(before, Hash(Path.Combine("backups", Path.GetFileName(Directory.GetFiles(Data("backups"), "manuscripts_pre-import_*.json").Single()))), "The copy is not the library as it was.");

        using DiskLibrarySession again = Open();
        Assert.HasCount(count + 2, again.Manuscripts);
        Assert.AreEqual(1, again.Manuscripts.Count(record => record.Title == held));
        Manuscript found = again.Manuscripts.Single(record => record.Title == "A Sheet Finding");
        Assert.AreEqual((PaperStage.Revision, ManuscriptLocation.Pipeline), (found.CurrentStage, found.Location));
        Assert.AreEqual((EditorialDecision.MajorRevision, "The editor's letter"), (found.Submissions.Single().Decisions.Single().Decision, found.Submissions[0].Correspondence.Single().Title));
        Assert.Contains("Imported from standard PaperRoute workbook.", found.History[0].Note);
    }

    // A file the workbook asks PaperRoute to keep a copy of: the save makes
    // the copy and changes the record it was given. A write that fails after
    // that leaves the review's record as the workbook had it, so the second
    // try adds it whole, once.
    [TestMethod]
    public void AFailedWriteThenASecondTryAddsTheWorkbooksRecordsOnce()
    {
        string letter = _folder.File("letter.txt");
        File.WriteAllText(letter, "Dear author");
        string path = _folder.Template();
        using (var workbook = new XLWorkbook(path))
        {
            IXLWorksheet sheet = workbook.Worksheet("Correspondence");
            foreach ((string heading, string value) in new[] { ("FilePath", letter), ("StorageMode", "ManagedCopy") })
            {
                sheet.Cell(2, sheet.Row(1).CellsUsed().Single(cell => cell.GetString().TrimEnd('*') == heading).Address.ColumnNumber).Value = value;
            }

            workbook.Save();
        }

        var instant = new DateTimeOffset(2026, 10, 16, 14, 5, 9, TimeSpan.Zero);
        var first = new FixedClock(instant);
        FixedClock? second = null;
        try
        {
            using DiskLibrarySession session = Open();
            int count = session.Manuscripts.Count;
            string before = Hash("manuscripts.json");
            var flow = new Flow(session, path);
            flow.RunToReview();
            var record = (Manuscript)((ImportRecord)flow.Machine.Review!.Rows[0].Id).Record;

            Directory.CreateDirectory(Data("manuscripts.tmp"));
            flow.Press(flow.Machine.ApplyCommand);
            flow.WaitFor(() => flow.Machine.Step == StageStep.Review && !flow.Machine.IsInputBlocked && flow.Machine.StatusLine.Length > 0, "The failed import said nothing.");
            Assert.EndsWith(" Nothing was imported.", flow.Machine.StatusLine);
            Assert.HasCount(count, session.Manuscripts);
            Assert.AreEqual(before, Hash("manuscripts.json"));
            CorrespondenceItem item = record.Submissions.Single().Correspondence.Single();
            Assert.AreEqual((letter, true), (item.LocalFilePath, item.IsManagedCopy), "The failed write changed the review's own record.");

            Directory.Delete(Data("manuscripts.tmp"));
            second = new FixedClock(instant.AddMinutes(1));
            flow.Apply();
            using DiskLibrarySession again = Open();
            Assert.HasCount(count + 3, again.Manuscripts);
            CorrespondenceItem kept = again.Manuscripts.Single(manuscript => manuscript.Title == "A Sheet Finding").Submissions.Single().Correspondence.Single();
            Assert.IsTrue(kept.IsManagedCopy);
            Assert.AreNotEqual(letter, kept.LocalFilePath, "The library names the workbook's file, not its own copy.");
            Assert.IsTrue(File.Exists(letter), "The person's own file is gone.");
        }
        finally
        {
            // Each puts back the clock it found: the real one, in this order.
            second?.Dispose();
            first.Dispose();
        }
    }

    // 1.0.x's "Backup Error". (This version's first save makes a backup in the
    // same folder: it is made here before the folder is blocked, so that the
    // copy itself is what fails.)
    [TestMethod]
    public void ACopyThatCannotBeMadeImportsNoSpreadsheet()
    {
        using DiskLibrarySession session = Open();
        int count = session.Manuscripts.Count;
        SaveOutcome first = Task.Run(() => session.SaveAsync(CancellationToken.None)).GetAwaiter().GetResult();
        Assert.AreEqual(SaveOutcomeKind.Saved, first.Kind, first.Message);
        if (Directory.Exists(Data("backups")))
        {
            Directory.Delete(Data("backups"), recursive: true);
        }

        string before = Hash("manuscripts.json");
        File.WriteAllText(Data("backups"), "A file where the copies' folder would be.");
        var flow = new Flow(session, _folder.Template());
        flow.RunToReview();
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Machine.Step == StageStep.Review && !flow.Machine.IsInputBlocked && flow.Machine.StatusLine.Length > 0, "The failed import said nothing.");
        Assert.StartsWith("PaperRoute could not create the pre-import backup. ", flow.Machine.StatusLine);
        Assert.EndsWith(" Nothing was imported.", flow.Machine.StatusLine);
        Assert.HasCount(count, session.Manuscripts);
        Assert.AreEqual(before, Hash("manuscripts.json"));
    }

    // An author file that can no longer be read: 1.0.x's spreadsheet import,
    // which brings no person, went on, and so does this one, which leaves the
    // file as it is. (A library whose author file cannot be read at the start
    // does not open, and this version's first save backs up the whole library
    // or saves nothing: it is made here before the file breaks.)
    [TestMethod]
    public void AnUnreadableAuthorFileIsLeftAloneAndTheImportGoesOn()
    {
        using DiskLibrarySession session = Open();
        int count = session.Manuscripts.Count;
        SaveOutcome first = Task.Run(() => session.SaveAsync(CancellationToken.None)).GetAwaiter().GetResult();
        Assert.AreEqual(SaveOutcomeKind.Saved, first.Kind, first.Message);
        string? whole = File.Exists(Data("authors.json")) ? File.ReadAllText(Data("authors.json")) : null;
        File.WriteAllText(Data("authors.json"), "{ not an author library");
        string broken = Hash("authors.json");
        var flow = new Flow(session, _folder.Template());
        flow.RunToReview();
        flow.Apply();
        Assert.StartsWith("3 manuscripts were imported successfully.", flow.Closed!.Notice);
        Assert.AreEqual(broken, Hash("authors.json"), "The import wrote the author file it could not read.");
        File.Delete(Data("authors.json"));
        if (whole is not null)
        {
            File.WriteAllText(Data("authors.json"), whole);
        }

        using DiskLibrarySession again = Open();
        Assert.HasCount(count + 3, again.Manuscripts);
    }

    private string Data(string name) => Path.Combine(_folder.Path, "data", name);

    private string Hash(string name) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Data(name))));

    // A person's own library as the tests open one: held to the temporary folder.
    private DiskLibrarySession Open()
    {
        var session = new DiskLibrarySession(Data(string.Empty).TrimEnd(Path.DirectorySeparatorChar), Path.Combine(_folder.Path, "library"), Path.Combine(_folder.Path, "settings"), LibraryKind.Own, LargeLibraryFixture.Today, prepare: null, snapshot: null);
        Assert.IsTrue(Task.Run(() => session.LoadAsync(CancellationToken.None)).GetAwaiter().GetResult(), "The library did not load.");
        return session;
    }

    // One panel of the import over the session on disk, reading the real file.
    private sealed class Flow
    {
        public Flow(DiskLibrarySession session, string file)
        {
            var adapter = new ImportReviewStage(session, new SpreadsheetImportSource(file), new LibraryImportDoor(session));
            Machine = Ui.Enter(() => new StageViewModel(adapter, new FakeOnlineServices(), new ManualTicker(), new ManualDebouncer()));
            Machine.Closed += (_, e) => Closed = e;
        }

        public InterfaceThread Ui { get; } = new();

        public StageViewModel Machine { get; }

        public StageClosedEventArgs? Closed { get; private set; }

        public void Press(System.Windows.Input.ICommand command) => Ui.Do(() => command.Execute(null));

        public void WaitFor(Func<bool> state, string what)
        {
            bool reached = Ui.RunUntil(state, StageMachineTests.Limit);
            Assert.IsTrue(reached, what + " The panel says: " + Machine.StatusLine);
        }

        public void RunToReview()
        {
            Press(Machine.RunCommand);
            WaitFor(() => Machine.Step == StageStep.Review, "The workbook's read did not reach its review.");
        }

        public void Apply()
        {
            Press(Machine.ApplyCommand);
            WaitFor(() => Closed is not null, "The import did not close its panel.");
        }
    }
}
