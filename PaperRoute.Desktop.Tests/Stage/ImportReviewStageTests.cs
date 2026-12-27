using System.Text.Json;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ImportExport;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.Desktop.Tests.Stage;

// The review-and-import step as a stage (#434, build 19, IMPORTBIB; target
// map row 40), beside 1.0.x's window (BibliographyImportForm.vb) and its
// steps around it (Form1.Bibliography.vb): the file read off the interface
// thread, its records listed with the likely duplicates unchecked, the two
// select buttons, the check box, the one import, and each way it can end.
// The machine is the app's, on the test's interface thread; the library is
// in memory, and the file's text is the test's.
[TestClass]
public sealed class ImportReviewStageTests
{
    [TestMethod]
    public void ThePanelHasTheOldWindowsWords()
    {
        var flow = new Flow("refs.bib", ImportSamples.Bib);
        Assert.AreEqual("Import BibTeX", flow.Machine.Texts.Title);
        Assert.AreEqual("Import RIS", new Flow("refs.RIS", ImportSamples.Ris).Machine.Texts.Title);
        Assert.AreEqual("Import BibTeX / RIS", new Flow("refs.txt", ImportSamples.Ris).Machine.Texts.Title);
        Assert.AreEqual("Records to import", flow.Machine.Texts.ReviewListName);
        Assert.AreEqual("Cancel", flow.Machine.Texts.CloseLabel);
        Assert.AreEqual(("Select All New", "Select None"), (flow.Adapter.Select!.AllLabel, flow.Adapter.Select.NoneLabel));
        Assert.IsNull(flow.Adapter.ServiceId, "An import names an online service.");
        Assert.AreEqual(string.Empty, flow.Machine.WhatIsSent, "An import says something is sent.");
        Assert.IsTrue(flow.Adapter.RunsOnOpen);

        flow.RunToReview();
        Assert.AreEqual("Import Selected", flow.Machine.ApplyLabel);
        Assert.AreEqual(
            "Review the parsed bibliography records before importing. Duplicates are left unchecked. Warnings identify fields PaperRoute could not map safely.",
            flow.Machine.Lead);
    }

    // The file is read on a worker, from copies: the library's own records
    // are not what the duplicate check is given.
    [TestMethod]
    public void TheFileIsReadOffTheInterfaceThread()
    {
        int thread = 0;
        SynchronizationContext? context = null;
        var flow = new Flow("refs.bib", ImportSamples.Bib, read: () =>
        {
            thread = Environment.CurrentManagedThreadId;
            context = SynchronizationContext.Current;
        });
        IReadOnlyList<Manuscript> copies = flow.Ui.Enter(flow.Adapter.TakeSnapshot).Library;
        Assert.HasCount(flow.Session.Library.Count, copies);
        Assert.IsFalse(copies.Any(copy => flow.Session.Library.Any(record => ReferenceEquals(copy, record))), "The worker is given the library's own records.");

        flow.RunToReview();
        Assert.AreNotEqual(Environment.CurrentManagedThreadId, thread, "The file was read on the interface thread.");
        Assert.IsNotInstanceOfType<InterfaceThread>(context);
        Assert.AreEqual(0, flow.Session.ImportsAsked.Count, "Reading the file wrote something.");
    }

    [TestMethod]
    public void ALikelyDuplicateStartsUncheckedAndSaysWhy()
    {
        var flow = new Flow("refs.bib", ImportSamples.Bib);
        flow.RunToReview();
        IReadOnlyList<UseRow> rows = flow.Machine.Review!.Rows;
        Assert.HasCount(3, rows);
        CollectionAssert.AreEqual(new[] { true, false, true }, rows.Select(row => row.IsChecked).ToArray());
        Assert.StartsWith("2021 — A New Finding  [10.1000/new]", rows[0].Text);
        Assert.StartsWith("[Duplicate] 2020 — Another Name for It", rows[1].Text);
        Assert.StartsWith("DUPLICATE: DOI already exists in PaperRoute.", rows[1].Note);
        Assert.IsTrue(rows[1].CanUse, "A likely duplicate cannot be checked.");
        Assert.StartsWith("n.d. — A Working Paper", rows[2].Text);

        // What 1.0.x's details box said of the record.
        CollectionAssert.AreEqual(
            new[] { "Authors: 2", "Journal / outlet: Journal of Tests", "Published: 2021-01-01", "Source type: article" },
            rows[0].Facts.Select(fact => fact.Label + ": " + fact.Value).ToArray());
        Assert.AreEqual("Journal / outlet: (none)", rows[2].Facts[1].Label + ": " + rows[2].Facts[1].Value);
        Assert.AreEqual("Published: (none)", rows[2].Facts[2].Label + ": " + rows[2].Facts[2].Value);

        // A title the library holds, in the RIS file.
        var ris = new Flow("refs.ris", ImportSamples.Ris);
        ris.RunToReview();
        UseRow held = ris.Machine.Review!.Rows[1];
        Assert.IsFalse(held.IsChecked);
        Assert.StartsWith("[Duplicate] 2020 — Held Already", held.Text);
        Assert.StartsWith("DUPLICATE: Title already exists in PaperRoute.", held.Note);
    }

    [TestMethod]
    public void SelectAllNewLeavesTheDuplicatesOut()
    {
        var flow = new Flow("refs.bib", ImportSamples.Bib);
        flow.RunToReview();
        IReadOnlyList<UseRow> rows = flow.Machine.Review!.Rows;
        flow.Press(flow.Machine.SelectNoneCommand);
        Assert.IsFalse(rows.Any(row => row.IsChecked));
        Assert.IsFalse(flow.Machine.ApplyCommand.CanExecute(null), "An import of nothing is offered.");
        rows[1].IsChecked = true;
        flow.Press(flow.Machine.SelectAllCommand);
        CollectionAssert.AreEqual(new[] { true, false, true }, rows.Select(row => row.IsChecked).ToArray());
    }

    // The chosen records become manuscripts as the core makes them, in one
    // piece of library work; the line says what 1.0.x's box said, and where
    // the copy kept before the import is.
    [TestMethod]
    public void TheCheckedRecordsAreImportedInOneWrite()
    {
        var flow = new Flow("refs.bib", ImportSamples.Bib);
        flow.RunToReview();
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Closed is not null, "The import did not close the panel: " + flow.Machine.StatusLine);

        Assert.AreEqual(
            "Bibliography import complete. Imported: 2. Duplicates skipped: 0. Reusable authors created: 1. Record warnings reviewed: "
            + flow.Warnings(0, 2) + ". A copy of your library from before this import is in: data/backups",
            flow.Closed!.Notice);
        (IReadOnlyList<Manuscript> made, IReadOnlyList<AuthorRecord> people) = flow.Session.ImportsAsked.Single();
        CollectionAssert.AreEqual(new[] { "A New Finding", "A Working Paper" }, made.Select(record => record.Title).ToArray());
        Assert.AreEqual(0, flow.Session.SavesAsked, "The import also asked for a plain save.");
        CollectionAssert.AreEqual(new[] { "John Doe" }, people.Select(person => person.DisplayName).ToArray(), "Not only the person the library lacked.");

        Manuscript found = flow.Session.Library.Single(record => record.Title == "A New Finding");
        Assert.AreEqual((PaperStage.Published, ManuscriptLocation.Published, "10.1000/new", "Journal of Tests", "4"),
            (found.CurrentStage, found.Location, found.Metadata.Doi, found.Metadata.PublicationJournal, found.Metadata.Volume));
        Assert.AreEqual("bibtex", found.Metadata.ExternalIdentifiers["bibliography:source-format"]);
        Assert.AreEqual(flow.Session.AuthorLibrary!.Authors.Single(person => person.FamilyName == "Smith").Id, found.Authors[0].AuthorId, "The person the library holds was not reused.");
        Manuscript working = flow.Session.Library.Single(record => record.Title == "A Working Paper");
        Assert.AreEqual((PaperStage.Idea, ManuscriptLocation.Pipeline), (working.CurrentStage, working.Location));
        Assert.HasCount(4, flow.Session.Library);
        Assert.HasCount(2, flow.Session.AuthorLibrary.Authors);
    }

    // 1.0.x's Apply left a checked duplicate out without a word; here the
    // person's check is kept.
    [TestMethod]
    public void ADuplicateThePersonChecksIsImported()
    {
        var flow = new Flow("refs.bib", ImportSamples.Bib);
        flow.RunToReview();
        IReadOnlyList<UseRow> rows = flow.Machine.Review!.Rows;
        rows[0].IsChecked = false;
        rows[2].IsChecked = false;
        rows[1].IsChecked = true;
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Closed is not null, flow.Machine.StatusLine);

        Assert.StartsWith("Bibliography import complete. Imported: 1. Duplicates skipped: 0.", flow.Closed!.Notice);
        Assert.AreEqual(2, flow.Session.Library.Count(record => record.Metadata.Doi == ImportSamples.HeldDoi));
        Assert.HasCount(3, flow.Session.Library);
    }

    // The core's second look: a record added to the library after the file
    // was read is left out and counted, and with nothing made nothing is
    // written.
    [TestMethod]
    public void ARecordTheLibraryHoldsByNowIsSkippedAndCounted()
    {
        var flow = new Flow("refs.bib", ImportSamples.Bib);
        flow.RunToReview();
        flow.Machine.Review!.Rows[2].IsChecked = false;
        Manuscript meanwhile = Papers.Paper("Added Meanwhile");
        meanwhile.Metadata.Doi = "https://doi.org/10.1000/NEW";
        flow.Session.Library.Add(meanwhile);
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Closed is not null, flow.Machine.StatusLine);

        Assert.AreEqual(
            "Bibliography import complete. Imported: 0. Duplicates skipped: 1. Reusable authors created: 0. Record warnings reviewed: " + flow.Warnings(0) + ".",
            flow.Closed!.Notice);
        Assert.IsEmpty(flow.Session.ImportsAsked, "An import of nothing was written.");
        Assert.HasCount(3, flow.Session.Library);
    }

    [TestMethod]
    public void TheCheckBoxDecidesWhetherPublishedRecordsArePublished()
    {
        var flow = new Flow("refs.bib", ImportSamples.Bib);
        flow.RunToReview();
        var part = (ImportReviewPart)flow.Machine.Review!.ExtraPart!;
        Assert.AreEqual("Import records with publication metadata as Published", part.OptionLabel);
        Assert.IsTrue(part.IsOptionChecked, "1.0.x's box starts checked.");
        part.IsOptionChecked = false;
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Closed is not null, flow.Machine.StatusLine);
        Manuscript found = flow.Session.Library.Single(record => record.Title == "A New Finding");
        Assert.AreEqual((PaperStage.Idea, ManuscriptLocation.Pipeline), (found.CurrentStage, found.Location));
    }

    // A write that fails: the line says so, the review waits for another
    // try, and the library and its people are as they were.
    [TestMethod]
    public void AFailedWriteLeavesTheLibraryAsItWas()
    {
        var flow = new Flow("refs.bib", ImportSamples.Bib);
        flow.Session.SaveAnswer = SaveOutcome.Failed("The disk is full.");
        string before = Fingerprint(flow.Session);
        flow.RunToReview();
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Machine.Step == StageStep.Review && flow.Machine.StatusLine.Length > 0, "The failed import said nothing.");

        Assert.IsNull(flow.Closed, "A failed import closed its panel.");
        Assert.AreEqual(LibrarySaveReport.CouldNotSave("The disk is full.") + " Nothing was imported.", flow.Machine.StatusLine);
        Assert.AreEqual(before, Fingerprint(flow.Session));
        CollectionAssert.AreEqual(new[] { true, false, true }, flow.Machine.Review!.Rows.Select(row => row.IsChecked).ToArray(), "The choice was lost.");

        flow.Session.SaveAnswer = SaveOutcome.Saved(null);
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Closed is not null, flow.Machine.StatusLine);
        Assert.HasCount(4, flow.Session.Library);
    }

    // The rule is asked again at the write: a library that became read-only,
    // or is at work, is refused with the rule's own words and nothing asked
    // of the session.
    [TestMethod]
    public void AReadOnlyOrBusyLibraryIsRefusedAtTheWrite()
    {
        var flow = new Flow("refs.bib", ImportSamples.Bib);
        flow.RunToReview();
        string before = Fingerprint(flow.Session);
        flow.Session.Writable(false);
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Machine.StatusLine.Length > 0, "The refused import said nothing.");
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, flow.Machine.StatusLine);

        flow.Session.Writable();
        flow.Session.IsWorking = true;
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Machine.StatusLine == LibrarySaveReport.SavingText, "The busy library was not named: " + flow.Machine.StatusLine);
        Assert.IsEmpty(flow.Session.ImportsAsked);
        Assert.AreEqual(before, Fingerprint(flow.Session));
        Assert.IsNull(flow.Closed);
    }

    // While library work runs the file is not read: the copies are taken
    // from records a writer may be changing.
    [TestMethod]
    public void TheFileIsNotReadWhileLibraryWorkRuns()
    {
        var flow = new Flow("refs.bib", ImportSamples.Bib);
        flow.Session.IsWorking = true;
        flow.Press(flow.Machine.RunCommand);
        Assert.AreEqual(StageStep.Input, flow.Machine.Step);
        Assert.AreEqual(LibrarySaveReport.SavingText, flow.Machine.InputProblems.Single().Message);
    }

    [TestMethod]
    [DataRow("empty.bib", "", "The BibTeX file was empty.", false)]
    [DataRow("empty.ris", "   ", "The RIS file was empty.", false)]
    [DataRow("prose.bib", "Nothing here is a record.", "No BibTeX bibliography records were found.", false)]
    [DataRow("prose.ris", "Nothing here is a record.", "No RIS bibliography records were found.", false)]
    [DataRow("prose.txt", "Nothing here is a record.", "PaperRoute could not import the bibliography file. PaperRoute could not determine whether this file is BibTeX or RIS.", true)]
    public void AFileWithNoRecordSaysSoAndChangesNothing(string name, string content, string line, bool mayReadAgain)
    {
        var flow = new Flow(name, content);
        string before = Fingerprint(flow.Session);
        flow.RunToReview();
        Assert.IsFalse(flow.Machine.HasRows);
        Assert.Contains(line, flow.Machine.StatusLine);
        Assert.IsFalse(flow.Machine.ApplyCommand.CanExecute(null), "A file with no record offers an import.");
        Assert.AreEqual(mayReadAgain, flow.Machine.CanGoBack);
        Assert.AreEqual("Close", flow.Machine.CloseLabel);
        flow.Press(flow.Machine.CloseCommand);
        Assert.IsNull(flow.Closed!.Notice);
        Assert.AreEqual(before, Fingerprint(flow.Session));
        Assert.IsEmpty(flow.Session.ImportsAsked);
    }

    [TestMethod]
    public void AFileThatCannotBeOpenedSaysWhy()
    {
        var flow = new Flow("gone.bib", string.Empty, read: () => throw new FileNotFoundException("The file is gone."));
        flow.RunToReview();
        Assert.Contains("PaperRoute could not import the bibliography file. The file is gone.", flow.Machine.StatusLine);
        Assert.IsTrue(flow.Machine.CanGoBack, "A file that could not be opened cannot be read again.");
        Assert.IsEmpty(flow.Session.ImportsAsked);
    }

    // 1.0.x's box named every failure of the reading so
    // (Form1.Bibliography.vb:244-253), not only a file that cannot be opened.
    [TestMethod]
    public void AnyFailureOfTheReadingSaysWhatCouldNotBeDone()
    {
        var flow = new Flow("odd.bib", string.Empty, read: () => throw new FormatException("A value is not in the correct format."));
        flow.RunToReview();
        Assert.Contains("PaperRoute could not import the bibliography file. A value is not in the correct format.", flow.Machine.StatusLine);
        Assert.IsTrue(flow.Machine.CanGoBack);
        Assert.IsEmpty(flow.Session.ImportsAsked);
    }

    // Back leads to the input, where the file is read again as it is then.
    [TestMethod]
    public void BackReadsTheFileAgain()
    {
        string content = ImportSamples.Bib;
        var flow = new Flow("refs.bib", () => content);
        flow.RunToReview();
        Assert.HasCount(3, flow.Machine.Review!.Rows);
        content = ImportSamples.Bib[..ImportSamples.Bib.IndexOf("@article{held2020", StringComparison.Ordinal)];
        flow.Press(flow.Machine.BackCommand);
        Assert.AreEqual(StageStep.Input, flow.Machine.Step);
        Assert.AreEqual("Read the File Again", flow.Machine.RunLabel);
        flow.RunToReview();
        Assert.HasCount(1, flow.Machine.Review!.Rows);
    }

    // What the file as a whole had to say is above the records, as 1.0.x's
    // details box had it under them.
    [TestMethod]
    public void FileLevelWarningsAreShownAboveTheRecords()
    {
        BibliographyParseResult parsed = BibliographyExchangeService.Parse("refs.bib", ImportSamples.Bib + "\n@article{broken, title = {No End");
        var flow = new Flow("refs.bib", ImportSamples.Bib + "\n@article{broken, title = {No End");
        flow.RunToReview();
        var part = (ImportReviewPart)flow.Machine.Review!.ExtraPart!;
        Assert.AreEqual("File-level warnings:", part.WarningsHeading);
        CollectionAssert.AreEqual(parsed.FileWarnings.ToArray(), part.Warnings.ToArray());
        Assert.AreEqual(parsed.FileWarnings.Count > 0, part.HasWarnings);
        Assert.AreEqual(string.Join(Environment.NewLine, parsed.FileWarnings.Select(warning => "• " + warning)), part.WarningsText);
    }

    private static string Fingerprint(MemorySession session) =>
        JsonSerializer.Serialize(session.Library) + JsonSerializer.Serialize(session.AuthorLibrary);

    // One panel of the adapter over a small library in memory.
    private sealed class Flow
    {
        private readonly string _name;
        private readonly Func<string> _content;

        public Flow(string name, string content, Action? read = null)
            : this(name, () => content, read)
        {
        }

        public Flow(string name, Func<string> content, Action? read = null)
        {
            _name = name;
            _content = content;
            Session = new MemorySession(ImportSamples.Library(), Papers.Today, authorLibrary: ImportSamples.Authors()) { SaveAnswer = SaveOutcome.Saved(null) }.Writable();
            var source = new BibliographyImportSource(name, _ =>
            {
                read?.Invoke();
                return content();
            });
            Adapter = new ImportReviewStage(Session, source, new LibraryImportDoor(Session));
            Machine = Ui.Enter(() => new StageViewModel(Adapter, new FakeOnlineServices(), new ManualTicker(), new ManualDebouncer()));
            Machine.Closed += (_, e) => Closed = e;
        }

        public InterfaceThread Ui { get; } = new();

        public MemorySession Session { get; }

        public ImportReviewStage Adapter { get; }

        public StageViewModel Machine { get; }

        public StageClosedEventArgs? Closed { get; private set; }

        // The warnings of the file's records at these places, as the core counts them.
        public int Warnings(params int[] records)
        {
            BibliographyParseResult parsed = BibliographyExchangeService.Parse(_name, _content());
            return records.Sum(index => parsed.Records[index].Warnings.Count);
        }

        public void Press(System.Windows.Input.ICommand command) => Ui.Do(() => command.Execute(null));

        public void WaitFor(Func<bool> state, string what) => Assert.IsTrue(Ui.RunUntil(state, StageMachineTests.Limit), what);

        public void RunToReview()
        {
            Press(Machine.RunCommand);
            WaitFor(() => Machine.Step == StageStep.Review, "The file's read did not reach its review: " + Machine.StatusLine);
        }
    }
}
