using System.Text.Json;
using ClosedXML.Excel;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.ImportExport;

// Import Spreadsheet... on the Import & Export page (#434, build 19,
// IMPORTSHEET; target map row 42), beside 1.0.x's command (Form1.vb,
// ImportExcelHistory) and its mapping window (Forms\ExcelMappingForm.vb):
// the three kinds of workbook, the mapping's every choice and check, the
// review, the import, and each way it can end. The library is in memory; the
// workbooks are real files the test writes.
[TestClass]
public sealed class ImportSpreadsheetModelTests : StorageCheckedTests
{
    private readonly SpreadsheetFolder _folder = new();

    [TestCleanup]
    public void DeleteFolder() => _folder.Dispose();

    [TestMethod]
    public void TheRowAndThePickerHaveTodaysWords()
    {
        using MemorySession session = ImportBibliographyHarness.Library();
        ImportExportViewModel page = new ImportSpreadsheetHarness(session, null).Page;
        ImportExportRow row = page.ImportSpreadsheetRow;
        Assert.AreEqual("Import Spreadsheet...", row.Text);
        Assert.AreEqual("A PaperRoute template, a legacy tracker, or any workbook through column mapping. You see a preview, including likely duplicates, before anything is added.", row.Description);
        Assert.IsTrue(row.IsBuilt && row.WhyOff.Length == 0 && row.Command.CanExecute(null), row.WhyOff);
        Assert.AreSame(row, page.Sections[0].Rows[0], "The command is not the page's first.");
        Assert.AreEqual("Import Spreadsheet into PaperRoute", SpreadsheetImportSource.PickerTitle);
        CollectionAssert.AreEqual(
            new[] { "Excel workbooks: *.xlsx *.xlsm", "All files: *.* *" },
            SpreadsheetImportSource.PickerTypes.Select(type => type.Name + ": " + string.Join(" ", type.Patterns)).ToArray());
    }

    // The template goes to the review at once: its manuscripts, the held one
    // unchecked, the counts and the format of 1.0.x's preview, the warning,
    // and one import that keeps what the sheets say.
    [TestMethod]
    public void ATemplateIsReviewedAndImported()
    {
        using MemorySession session = ImportBibliographyHarness.Library();
        var harness = new ImportSpreadsheetHarness(session, _folder.Template());
        StageViewModel panel = harness.Open();
        Assert.AreEqual(StageStep.Review, panel.Step, panel.StatusLine);
        Assert.IsFalse(harness.Page.AreCommandsShown);
        Assert.AreEqual("Import Spreadsheet", panel.Texts.Title);
        Assert.AreEqual("Manuscripts to import", panel.Texts.ReviewListName);
        Assert.IsFalse(harness.Mapping.IsShown);
        CollectionAssert.AreEqual(new[] { "A Sheet Finding", "[Duplicate] Held Already", "A Sheet Draft" }, panel.Review!.Rows.Select(row => row.Text).ToArray());
        CollectionAssert.AreEqual(new[] { true, false, true }, panel.Review.Rows.Select(row => row.IsChecked).ToArray());
        Assert.AreEqual("DUPLICATE: Title already exists in PaperRoute.", panel.Review.Rows[1].Note);
        Assert.AreEqual("Stage: Revision  ·  Journal submissions: 1  ·  Editorial decisions: 1  ·  Correspondence/files: 1", panel.Review.Rows[0].FactsLine);
        Assert.AreEqual(
            "Detected format: Standard PaperRoute template. Manuscripts to add: 2. Journal submissions: 1. Editorial decisions: 1. Correspondence/files: 1. Existing manuscript titles skipped: 1.",
            panel.SummaryLine);
        Assert.AreEqual("Import warnings: 1", harness.Part.WarningsHeading);
        Assert.Contains("unrecognized CurrentStage 'Someday'", harness.Part.WarningsText);
        Assert.IsFalse(harness.Part.HasOption);
        Assert.Contains("Author names are not imported", panel.Lead);
        Assert.Contains("Rows without a title, and dates PaperRoute cannot read, are left out.", panel.Lead);
        Assert.HasCount(2, session.Library, "Reading the workbook changed the library.");

        string line = harness.Apply();
        Assert.AreEqual("2 manuscripts were imported successfully. Format: Standard PaperRoute template. A copy of your library from before this import is in: data/backups", line);
        Assert.IsEmpty(session.ImportsAsked.Single().People, "A spreadsheet brought a person.");
        Manuscript found = session.Library.Single(record => record.Title == "A Sheet Finding");
        Assert.AreEqual((PaperStage.Revision, "Journal of Tests", new DateTime(2026, 2, 1)), (found.CurrentStage, found.TargetJournal, found.StageEnteredDate));
        JournalSubmission submission = found.Submissions.Single();
        Assert.AreEqual(("Journal of Tests", "JT-7", new DateTime(2026, 1, 10)), (submission.JournalName, submission.ManuscriptNumber, submission.SubmittedDate));
        Assert.AreEqual((EditorialDecision.MajorRevision, new DateTime(2026, 5, 1)), (submission.Decisions.Single().Decision, submission.Decisions[0].RevisionDeadline!.Value));
        Assert.AreEqual("The editor's letter", submission.Correspondence.Single().Title);
        Assert.AreEqual(1, session.Library.Count(record => record.Title == ImportSamples.HeldTitle));
    }

    // PaperRoute's own Excel export is the template's shape: it comes in as one.
    [TestMethod]
    public void AnExportOfPaperRouteComesBackIn()
    {
        string path = _folder.File("export.xlsx");
        using MemorySession exported = ExportLibrary.Session();
        new LibraryExcelExporter().Export(path, exported.Library);
        using MemorySession session = ImportBibliographyHarness.Library();
        var harness = new ImportSpreadsheetHarness(session, path);
        StageViewModel panel = harness.Open();
        Assert.StartsWith("Detected format: Standard PaperRoute template. Manuscripts to add: 6.", panel.SummaryLine);
        harness.Apply();
        CollectionAssert.IsSubsetOf(exported.Library.Select(record => record.Title).ToArray(), session.Library.Select(record => record.Title).ToArray());
    }

    [TestMethod]
    public void ALegacyTrackerIsReviewedAndImported()
    {
        using MemorySession session = ImportBibliographyHarness.Library();
        var harness = new ImportSpreadsheetHarness(session, _folder.Legacy());
        StageViewModel panel = harness.Open();
        Assert.AreEqual(StageStep.Review, panel.Step, panel.StatusLine);
        Assert.AreEqual(
            "Detected format: Legacy tracker. Manuscripts to add: 1. Journal submissions: 2. Editorial decisions: 1. Correspondence/files: 0. Existing manuscript titles skipped: 1.",
            panel.SummaryLine);

        // The likely duplicate, checked by the person, is counted and imported.
        harness.Ui.Do(() => harness.Row(ImportSamples.HeldTitle).IsChecked = true);
        Assert.StartsWith("Detected format: Legacy tracker. Manuscripts to add: 2. Journal submissions: 3.", panel.SummaryLine);
        Assert.DoesNotContain("skipped", panel.SummaryLine);
        Assert.StartsWith("2 manuscripts were imported successfully. Format: Legacy tracker.", harness.Apply());
        Assert.AreEqual(2, session.Library.Count(record => record.Title == ImportSamples.HeldTitle));
        Assert.HasCount(2, session.Library.Single(record => record.Title == "An Old Tracker Paper").Submissions);
    }

    // Any other workbook: the mapping first, with 1.0.x's words, the first
    // worksheet and row 1, the columns with their examples, and each field
    // suggested from its heading; a change of either reads the columns again.
    [TestMethod]
    public void AnotherWorkbookIsMappedReviewedAndImported()
    {
        using MemorySession session = ImportBibliographyHarness.Library();
        var harness = new ImportSpreadsheetHarness(session, _folder.Own());
        StageViewModel panel = harness.OpenToMapping();
        SpreadsheetMapping mapping = harness.Mapping;
        Assert.IsTrue(panel.AsksForInput, "The keyboard does not go to the mapping.");
        Assert.AreEqual("Map your spreadsheet", panel.StatusLine);
        Assert.AreEqual("PaperRoute could not identify this workbook as the standard template or legacy tracker. Match your columns below; Title is the only required field.", panel.Lead);
        Assert.AreEqual(("Import Mapped Data", "Cancel"), (panel.RunLabel, panel.CloseLabel));
        Assert.IsFalse(panel.Adapter.InputHasDefaultButton, "Enter imports from the mapping.");
        CollectionAssert.AreEqual(new[] { "Notes", "Papers" }, mapping.Worksheets.ToArray());
        Assert.AreEqual(("Notes", 1m), (mapping.Worksheet, mapping.HeaderRow));
        CollectionAssert.AreEqual(new[] { "Topic", "Remark" }, mapping.Columns.Select(column => column.Name).ToArray());
        Assert.AreEqual("own.xlsx  •  0 columns mapped  •  Title still needs to be mapped", mapping.SummaryLine);
        Assert.IsFalse(panel.RunCommand.CanExecute(null));

        harness.Choose(() => mapping.Worksheet = "Papers");
        Assert.AreEqual("Everything I am working on", mapping.Columns.Single().Name);
        harness.Choose(() => mapping.HeaderRow = 3);
        CollectionAssert.AreEqual(
            new[]
            {
                "Paper: Title", "Authors: Ignore this column", "Status: Current stage", "Submitted to: Submission journal",
                "Sent: Ignore this column", "Outcome: Editorial decision", "Outcome date: Decision date", "Keywords: Ignore this column",
            },
            mapping.Columns.Select(column => column.Name + ": " + column.Field).ToArray());
        Assert.AreEqual("A Mapped Paper  •  Held Already  •  A Rejected Paper", mapping.Columns[0].Examples);
        Assert.AreEqual("Map to PaperRoute: Paper", mapping.Columns[0].FieldName);
        Assert.AreEqual("own.xlsx  •  5 columns mapped  •  Ready to import", mapping.SummaryLine);
        Assert.IsTrue(panel.RunCommand.CanExecute(null));

        harness.Ui.Do(() => mapping.Columns[4].Field = "Submitted date");
        Assert.StartsWith("own.xlsx  •  6 columns mapped", mapping.SummaryLine);
        harness.RunToReview();
        Assert.StartsWith("Detected format: Mapped spreadsheet. Manuscripts to add: 2. Journal submissions: 2. Editorial decisions: 1.", panel.SummaryLine);
        Assert.Contains("Only the worksheet Papers is read. Columns left out: Authors, Keywords.", panel.Lead);

        // Back leads to the mapping as it was left; the next run reads with what it says then.
        harness.Press(panel.BackCommand);
        Assert.IsTrue(panel.IsInput && mapping.IsShown);
        Assert.AreEqual("Submitted date", mapping.Columns[4].Field);
        harness.Ui.Do(() => mapping.Columns[7].Field = "Notes");
        harness.RunToReview();
        Assert.Contains("Columns left out: Authors.", panel.Lead);

        Assert.StartsWith("2 manuscripts were imported successfully. Format: Mapped spreadsheet.", harness.Apply());
        Manuscript paper = session.Library.Single(record => record.Title == "A Mapped Paper");
        Assert.AreEqual((PaperStage.UnderReview, "Journal of Maps", new DateTime(2026, 1, 20)), (paper.CurrentStage, paper.Submissions.Single().JournalName, paper.Submissions[0].SubmittedDate));
        Assert.AreEqual(new DateTime(2025, 12, 1), session.Library.Single(record => record.Title == "A Rejected Paper").Submissions.Single().Decisions.Single().DecisionDate);
    }

    // Auto-map, Clear mappings and the window's two refusals.
    [TestMethod]
    public void TheMappingChecksItsFieldsAsTheOldWindowDid()
    {
        using MemorySession session = ImportBibliographyHarness.Library();
        var harness = new ImportSpreadsheetHarness(session, _folder.Own());
        StageViewModel panel = harness.OpenToPapers();
        SpreadsheetMapping mapping = harness.Mapping;
        Assert.HasCount(16, SpreadsheetMapping.FieldNames);
        Assert.AreEqual("Ignore this column", SpreadsheetMapping.FieldNames[0]);
        CollectionAssert.DoesNotContain(SpreadsheetMapping.FieldNames.ToArray(), "Co-authors");

        harness.Press(mapping.ClearMappingsCommand);
        Assert.IsTrue(mapping.Columns.All(column => !column.IsMapped));
        CollectionAssert.AreEqual(new[] { "Map exactly one spreadsheet column to Title before importing." }, panel.InputProblems.Select(problem => problem.Message).ToArray());
        Assert.IsFalse(panel.RunCommand.CanExecute(null));

        harness.Press(mapping.AutoMapCommand);
        Assert.AreEqual("Title", mapping.Columns[0].Field);
        Assert.IsEmpty(panel.InputProblems);

        harness.Ui.Do(() => mapping.Columns[7].Field = "Title");
        CollectionAssert.AreEqual(new[] { "Only one spreadsheet column can be mapped to 'Title'." }, panel.InputProblems.Select(problem => problem.Message).ToArray());
        Assert.IsFalse(panel.RunCommand.CanExecute(null), "Two titles may be imported.");
        harness.Ui.Do(() => mapping.Columns[7].Field = null);
        Assert.AreEqual("Title", mapping.Columns[7].Field, "A box with no choice changed the mapping.");
        harness.Ui.Do(() => mapping.Columns[7].Field = "Ignore this column");
        Assert.IsTrue(panel.RunCommand.CanExecute(null));
    }

    // An empty row number, an empty row, and choices made faster than the
    // columns are read: the last choice is what is shown.
    [TestMethod]
    public void TheWorksheetAndRowReadTheColumnsAgain()
    {
        using MemorySession session = ImportBibliographyHarness.Library();
        var harness = new ImportSpreadsheetHarness(session, _folder.Own());
        StageViewModel panel = harness.OpenToMapping();
        SpreadsheetMapping mapping = harness.Mapping;
        harness.Ui.Do(() =>
        {
            mapping.Worksheet = "Papers";
            Assert.IsTrue(mapping.IsReading);
            Assert.AreEqual("Reading the columns...", mapping.SummaryLine);
            Assert.IsFalse(panel.RunCommand.CanExecute(null), "The import may run on columns not read yet.");
            mapping.HeaderRow = 2;
            mapping.HeaderRow = 3;
        });
        harness.WaitFor(() => !mapping.IsReading, "The columns' read did not end.");
        Assert.AreEqual(new SpreadsheetPlace("Papers", 3), mapping.Shown);
        Assert.HasCount(8, mapping.Columns);

        harness.Ui.Do(() => mapping.HeaderRow = null);
        Assert.AreEqual("Enter the header row, a number from 1 to 100.", panel.InputProblems.Single().Message);
        harness.Choose(() => mapping.HeaderRow = 2);
        Assert.IsTrue(mapping.HasNoColumns);
        Assert.AreEqual("Row 2 of Papers is empty.", mapping.NoColumnsLine);
        Assert.IsFalse(panel.RunCommand.CanExecute(null));

        // Stopped: the choice goes back to the columns shown, or stays where the read had ended first.
        harness.Ui.Do(() => mapping.HeaderRow = 3);
        harness.Press(panel.StopCommand);
        harness.WaitFor(() => !mapping.IsReading, "The stopped read did not end.");
        Assert.AreEqual(mapping.Shown, mapping.Wanted);
        Assert.AreEqual("The columns were not read again.", panel.StatusLine);
    }

    // A read stopped before it ended: until it has, the boxes name one place
    // and the columns are another's, so nothing is imported from either.
    [TestMethod]
    public void AStoppedReadHoldsTheImportUntilTheBoxesAndColumnsAgree()
    {
        using MemorySession session = ImportBibliographyHarness.Library();
        var harness = new ImportSpreadsheetHarness(session, _folder.Own());
        StageViewModel panel = harness.OpenToPapers();
        SpreadsheetMapping mapping = harness.Mapping;

        // All in one turn of the interface thread, so the read's end cannot arrive between.
        harness.Ui.Do(() =>
        {
            mapping.HeaderRow = 1;
            panel.StopCommand.Execute(null);
            Assert.AreEqual(3, mapping.Shown.HeaderRow);
            panel.RunCommand.Execute(null);
            Assert.AreEqual(StageStep.Input, panel.Step, "Row 3's columns are imported while the box says row 1.");
            Assert.AreEqual("Reading the columns...", panel.InputProblems.Single().Message);
        });
        harness.WaitFor(() => !mapping.IsReading, "The stopped read did not end.");
        Assert.AreEqual(3m, mapping.HeaderRow);
        Assert.IsEmpty(panel.InputProblems);
        harness.RunToReview();
        Assert.StartsWith("Detected format: Mapped spreadsheet. Manuscripts to add: 2.", panel.SummaryLine);
    }

    // The workbook gone while it is mapped: the panel says so, the import is
    // off, and a choice made once it is back reads it.
    [TestMethod]
    public void AWorkbookThatGoesAwayDuringTheMappingSaysSo()
    {
        using MemorySession session = ImportBibliographyHarness.Library();
        string path = _folder.Own();
        var harness = new ImportSpreadsheetHarness(session, path);
        StageViewModel panel = harness.OpenToMapping();
        File.Move(path, path + ".away");
        harness.Choose(() => harness.Mapping.Worksheet = "Papers");
        Assert.StartsWith("PaperRoute could not read this workbook. ", panel.InputProblems.Single().Message);
        Assert.IsFalse(panel.RunCommand.CanExecute(null));

        File.Move(path + ".away", path);
        harness.Choose(() => harness.Mapping.HeaderRow = 3);
        Assert.IsEmpty(panel.InputProblems);

        // Gone as it is imported: the line says so, and Back leads to the mapping.
        File.Move(path, path + ".away");
        harness.RunToReview();
        Assert.StartsWith("PaperRoute could not read this workbook. ", panel.StatusLine);
        Assert.IsTrue(panel.CanGoBack);
        harness.Press(panel.BackCommand);
        Assert.IsTrue(harness.Mapping.IsShown && panel.RunCommand.CanExecute(null));
        Assert.IsEmpty(session.ImportsAsked);
    }

    // 1.0.x's "Excel Import Error" for each file that cannot be read; the
    // library is as it was, and the file can be read again.
    [TestMethod]
    [DataRow("not a workbook")]
    [DataRow("empty")]
    [DataRow("damaged")]
    [DataRow("encrypted")]
    [DataRow("gone")]
    [DataRow("open elsewhere")]
    public void AWorkbookThatCannotBeReadSaysSoAndChangesNothing(string kind)
    {
        string path = _folder.File("broken.xlsx");
        switch (kind)
        {
            case "not a workbook":
                File.WriteAllText(path, "Dear all, the meeting is on Tuesday.");
                break;
            case "empty":
                File.WriteAllBytes(path, []);
                break;
            case "damaged":
                byte[] whole = File.ReadAllBytes(_folder.Own());
                File.WriteAllBytes(path, whole[..(whole.Length / 2)]);
                break;
            case "encrypted":
                // A workbook with a password is an OLE file, not a ZIP: its first bytes.
                File.WriteAllBytes(path, [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, .. new byte[2048]]);
                break;
            case "open elsewhere":
                File.Copy(_folder.Own(), path);
                break;
        }

        using FileStream? holder = kind == "open elsewhere" ? new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None) : null;
        using MemorySession session = ImportBibliographyHarness.Library();
        string before = JsonSerializer.Serialize(session.Library);
        var harness = new ImportSpreadsheetHarness(session, path);
        StageViewModel panel = harness.Open();
        Assert.StartsWith("PaperRoute could not read this workbook. ", panel.StatusLine);
        Assert.IsFalse(panel.HasRows);
        Assert.IsFalse(panel.ApplyCommand.CanExecute(null));
        Assert.IsTrue(panel.CanGoBack, "The file cannot be read again.");
        harness.Press(panel.BackCommand);
        Assert.AreEqual("Read the File Again", panel.RunLabel);
        Assert.IsFalse(harness.Mapping.IsShown);
        harness.Press(panel.CloseCommand);
        Assert.AreEqual(before, JsonSerializer.Serialize(session.Library));
        Assert.IsEmpty(session.ImportsAsked);
    }

    // A workbook of titles the library holds all of, and a mapped sheet with
    // no title in it: 1.0.x's "Nothing to Import".
    [TestMethod]
    public void NothingNewSaysSo()
    {
        using var held = new MemorySession([Papers.Paper("an old tracker paper"), Papers.Paper(" Held Already ")], Papers.Today, authorLibrary: new AuthorLibraryData()) { SaveAnswer = SaveOutcome.Saved(null), Kind = LibraryKind.Own };
        held.Writable();
        var harness = new ImportSpreadsheetHarness(held, _folder.Legacy());
        StageViewModel panel = harness.Open();
        Assert.AreEqual("No new manuscripts are available to import. 2 manuscripts matched titles already in PaperRoute.", panel.StatusLine);
        Assert.IsFalse(panel.Review!.CheckedRows.Any());
        Assert.IsFalse(panel.ApplyCommand.CanExecute(null));
        harness.Press(panel.CloseCommand);

        string path = _folder.File("no-rows.xlsx");
        using (var workbook = new XLWorkbook())
        {
            workbook.AddWorksheet("Sheet1").Cell(1, 1).Value = "Title";
            workbook.SaveAs(path);
        }

        harness.Dialogs.Chosen = path;
        panel = harness.OpenToMapping();
        harness.RunToReview();
        Assert.AreEqual("No new manuscripts are available to import.", panel.StatusLine);
        Assert.IsTrue(panel.CanGoBack, "The mapping cannot be changed.");
    }

    // A title added to the library during the review is left out and counted.
    [TestMethod]
    public void ATitleTheLibraryHoldsByNowIsSkippedAndCounted()
    {
        using MemorySession session = ImportBibliographyHarness.Library();
        var harness = new ImportSpreadsheetHarness(session, _folder.Template());
        harness.Open();
        session.Library.Add(Papers.Paper("A SHEET DRAFT "));
        Assert.AreEqual(
            "1 manuscript was imported successfully. Format: Standard PaperRoute template. Existing manuscript titles skipped: 1. A copy of your library from before this import is in: data/backups",
            harness.Apply());
        Assert.HasCount(4, session.Library);
    }

    // The write that fails is given objects of its own: whatever it did to
    // them, the next try adds the workbook's records, once.
    [TestMethod]
    public void ASecondTryAddsFreshCopies()
    {
        using MemorySession session = ImportBibliographyHarness.Library();
        session.ImportAnswer = SaveOutcome.Failed("The disk is full.");
        var harness = new ImportSpreadsheetHarness(session, _folder.Template());
        harness.Open();
        Assert.AreEqual(LibrarySaveReport.CouldNotSave("The disk is full.") + " Nothing was imported.", harness.Applied());
        Assert.HasCount(2, session.Library);
        foreach (Manuscript tried in session.ImportsAsked.Single().Manuscripts)
        {
            tried.Title = "Changed by the first try";
            tried.Submissions.Clear();
        }

        session.ImportAnswer = null;
        harness.Apply();
        CollectionAssert.AreEquivalent(
            new[] { "Something Else", ImportSamples.HeldTitle, "A Sheet Finding", "A Sheet Draft" },
            session.Library.Select(record => record.Title).ToArray());
        Assert.HasCount(1, session.Library.Single(record => record.Title == "A Sheet Finding").Submissions);
    }

    // 1.0.x's import did not read the author library, so one that cannot be
    // read does not stop it (Import BibTeX, which adds people, does stop).
    [TestMethod]
    public void AnAuthorLibraryThatCannotBeReadDoesNotStopTheImport()
    {
        using MemorySession session = new MemorySession(ImportSamples.Library(), Papers.Today) { SaveAnswer = SaveOutcome.Saved(null), Kind = LibraryKind.Own }.Writable();
        Assert.IsNull(session.AuthorLibrary);
        var harness = new ImportSpreadsheetHarness(session, _folder.Template());
        harness.Open();
        Assert.StartsWith("2 manuscripts were imported successfully.", harness.Apply());
        Assert.HasCount(4, session.Library);
    }

    [TestMethod]
    public void AReadOnlyLibraryAndABusyOneSayWhy()
    {
        using MemorySession readOnly = ImportBibliographyHarness.Library(writable: false);
        var harness = new ImportSpreadsheetHarness(readOnly, "never.xlsx");
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, harness.Page.ImportSpreadsheetRow.WhyOff);
        harness.Press(harness.Page.ImportSpreadsheetCommand);
        Assert.AreEqual(0, harness.Dialogs.Asked, "A library that cannot be saved asked for a file.");

        // Work that begins during the mapping holds the import, and lets it go.
        using MemorySession session = ImportBibliographyHarness.Library();
        harness = new ImportSpreadsheetHarness(session, _folder.Own());
        StageViewModel panel = harness.OpenToPapers();
        session.SetWorking(true);
        harness.Dispatcher.RunAll();
        Assert.AreEqual(LibrarySaveReport.SavingText, harness.Page.ImportSpreadsheetRow.WhyOff);
        Assert.AreEqual(LibrarySaveReport.SavingText, panel.InputProblems.Single().Message);
        Assert.IsFalse(panel.RunCommand.CanExecute(null));
        session.SetWorking(false);
        harness.Dispatcher.RunAll();
        Assert.IsTrue(panel.RunCommand.CanExecute(null), "The mapping stayed held after the work.");

        // Work that began at the review refuses the write.
        harness.RunToReview();
        session.IsWorking = true;
        Assert.AreEqual(LibrarySaveReport.SavingText, harness.Applied());
        Assert.IsEmpty(session.ImportsAsked);
        session.IsWorking = false;
        session.Writable(false);
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, harness.Applied());
        Assert.HasCount(2, session.Library);
    }

    // Cancel in the picker, in the mapping and in the review; work that began
    // while the picker was open; and a review that waits.
    [TestMethod]
    public void CancelAndAnInterruptionImportNothing()
    {
        using MemorySession session = ImportBibliographyHarness.Library();
        var harness = new ImportSpreadsheetHarness(session, null);
        harness.Press(harness.Page.ImportSpreadsheetCommand);
        Assert.AreEqual(1, harness.Dialogs.Asked);
        Assert.IsFalse(harness.Page.Stage.IsOpen);

        harness.Dialogs.Chosen = _folder.Own();
        harness.OpenToMapping();
        harness.Press(harness.Panel.CloseCommand);
        Assert.IsFalse(harness.Page.Stage.IsOpen);

        harness.Dialogs.Chosen = _folder.Template();
        harness.Open();
        int asked = harness.Dialogs.Asked;
        harness.Press(harness.Page.ImportSpreadsheetCommand);
        Assert.AreEqual(asked, harness.Dialogs.Asked, "A file was asked for that the page could not take.");
        Assert.AreEqual(ImportExportViewModel.StillOpen("Import Spreadsheet"), harness.Log.Last);
        harness.Press(harness.Panel.CloseCommand);

        harness.Dialogs.WhileOpen = () => session.IsWorking = true;
        harness.Press(harness.Page.ImportSpreadsheetCommand);
        Assert.IsFalse(harness.Page.Stage.IsOpen);
        Assert.AreEqual(LibrarySaveReport.SavingText, harness.Log.Last);
        Assert.IsEmpty(session.ImportsAsked);
        Assert.HasCount(2, session.Library);
    }

    // The welcome's chip (Form1.Welcome.vb:127): the page, then the command.
    [TestMethod]
    public void TheWelcomesSpreadsheetChipStartsTheImport()
    {
        using var session = new MemorySession([], Papers.Today, authorLibrary: new AuthorLibraryData()) { SaveAnswer = SaveOutcome.Saved(null), Kind = LibraryKind.Own };
        session.Writable();
        var harness = new ImportSpreadsheetHarness(session, _folder.Template());
        Assert.IsTrue(harness.Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult());
        harness.Press(((BoardViewModel)harness.Navigator.CurrentPage!).ImportSpreadsheetCommand);
        Assert.AreSame(harness.Page, harness.Navigator.CurrentPage);
        harness.WaitFor(() => harness.Panel.Step == StageStep.Review, "The chip did not lead to the review: " + harness.Panel.StatusLine);
        Assert.StartsWith("3 manuscripts were imported successfully.", harness.Apply());
        Assert.HasCount(3, session.Library);
    }
}
