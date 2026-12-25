using System.Globalization;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.ViewModels.ImportExport;

// Import Spreadsheet (#434, build 19, IMPORTSHEET; target map row 42): what
// the import's review-and-import step reads from, with 1.0.x's words
// (Form1.vb, ImportExcelHistory; Forms\ExcelMappingForm.vb). The workbook is
// read by the core's three importers, unchanged: one with the sheets
// Manuscripts, Submissions, Decisions and Correspondence as PaperRoute's own
// template; else one the legacy importer knows as the legacy tracker; and any
// other once the person has mapped its columns (SpreadsheetMapping, the
// panel's input). Nothing here uses the network.
//
// 1.0.x then showed a box with the format, the counts and the first five
// warnings, and asked whether to import. Here the manuscripts are listed, the
// format and the counts of those checked stand under them, and every warning
// is above them. A manuscript whose title the library holds, which 1.0.x left
// out, starts unchecked, as the BibTeX import's likely duplicates do; one the
// person checks is imported.
//
// What a workbook brings is manuscripts with their submissions, decisions and
// correspondence: no person, no journal record and no affiliation, as in
// 1.0.x, so the panel says that author names stay in the workbook, and the
// import does not need the author library (AddsPeople).
public sealed class SpreadsheetImportSource : IImportSource
{
    // The open picker (Form1.vb, ImportExcelHistory).
    public const string PickerTitle = "Import Spreadsheet into PaperRoute";

    public static IReadOnlyList<(string Name, IReadOnlyList<string> Patterns)> PickerTypes { get; } =
    [
        ("Excel workbooks", ["*.xlsx", "*.xlsm"]),
        ("All files", ["*.*", "*"]),
    ];

    public const string Title = "Import Spreadsheet";
    public const string ListName = "Manuscripts to import";

    // The formats, as 1.0.x's preview named them.
    public const string TemplateFormat = "Standard PaperRoute template";
    public const string LegacyFormat = "Legacy tracker";
    public const string MappedFormat = "Mapped spreadsheet";

    // 1.0.x's boxes: "Excel Import Error", "Nothing to Import" and "Import Complete".
    public const string CouldNotReadText = "PaperRoute could not read this workbook.";
    public const string NoWorksheets = "The selected workbook contains no worksheets.";
    public const string NothingNew = "No new manuscripts are available to import.";
    public const string CouldNotImportText = "PaperRoute could not import the workbook.";
    public const string HeldNote = "DUPLICATE: Title already exists in PaperRoute.";

    // The review's counts, 1.0.x's preview's.
    public const string StageFact = "Stage";
    public const string SubmissionsFact = "Journal submissions";
    public const string DecisionsFact = "Editorial decisions";
    public const string CorrespondenceFact = "Correspondence/files";

    // The mapping's own button (ExcelMappingForm.vb).
    public const string ImportMappedText = "Import Mapped Data";

    // The panel's own words.
    public const string ReadAgainText = "Read the File Again";
    public const string Reading = "Reading the workbook...";
    public const string NotRead = "The workbook was not read. Nothing was imported.";
    public const string ColumnsNotRead = "The columns were not read again.";
    public const string ReviewWords = "Review the manuscripts before importing. Those whose title is already in PaperRoute are left unchecked.";
    public const string LeftOut = " Author names are not imported: add the authors in PaperRoute.";
    public const string RowsLeftOut = " Rows without a title, and dates PaperRoute cannot read, are left out.";
    public const string OnlyKnownSheets = " Sheets and columns PaperRoute does not know are left out.";
    public const string OnlyWithADecision = " A decision date or revision deadline is read only in a row that has an editorial decision.";

    // The template's sheets, by which 1.0.x knew it.
    private static readonly string[] s_templateSheets = ["MANUSCRIPTS", "SUBMISSIONS", "DECISIONS", "CORRESPONDENCE"];

    // Unread columns named in the review's words; the rest are counted.
    private const int ColumnsNamed = 5;

    private readonly string _path;
    private readonly SpreadsheetMapping _mapping;
    private StageViewModel? _machine;
    private bool _readingColumns;
    private string _reviewLead = ReviewWords;

    // The format of the workbook read last.
    private string _format = string.Empty;

    public SpreadsheetImportSource(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
        _mapping = new SpreadsheetMapping(Path.GetFileName(path), ReadColumnsAsync);
        _mapping.Changed += (_, _) => InputChanged?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? InputChanged;

    public StageTexts Texts => new(
        title: Title,
        runLabel: ReadAgainText,
        stopped: _readingColumns ? ColumnsNotRead : NotRead,
        stoppedEarly: NotRead,
        nothingFound: NothingNew,
        applyLabel: _ => BibliographyImportSource.ImportSelectedText,
        backLabel: "Back")
    {
        Lead = _mapping.IsShown
            ? SpreadsheetMapping.Help
            : "PaperRoute reads " + Path.GetFileName(_path) + " and shows its manuscripts before anything is imported.",
        ReviewLead = _reviewLead,
        CloseLabel = BibliographyImportSource.CancelText,
        ReviewListName = ListName,
    };

    public string ReadingText => Reading;

    public string SelectNewLabel => BibliographyImportSource.SelectAllNewText;

    public string SelectNoneLabel => BibliographyImportSource.SelectNoneText;

    public string OptionLabel => string.Empty;

    public bool OptionStartsChecked => false;

    // "Import warnings: 3", with the count of the file read last.
    public string FileWarningsHeading { get; private set; } = string.Empty;

    public string CouldNotImport => CouldNotImportText;

    public bool AddsPeople => false;

    public object? InputPart => _mapping;

    public string RunLabel => _mapping.IsShown ? ImportMappedText : ReadAgainText;

    // The mapping window had no default button.
    public bool InputHasDefaultButton => !_mapping.IsShown;

    // The panel's machine, whose side runs read the columns of another
    // worksheet or row; given by the page once the panel is open.
    public void Attach(StageViewModel machine)
    {
        ArgumentNullException.ThrowIfNull(machine);
        _machine = machine;
    }

    // After a Stop, the boxes name the place that was asked for until the
    // stopped read ends, while the columns are still the last place's: nothing
    // is imported until the two agree again.
    public IReadOnlyList<FieldProblem> CheckInput()
    {
        if (!_mapping.IsShown)
        {
            return [];
        }

        bool settling = _readingColumns && _machine is { IsSideRunning: false } && _mapping.Wanted != _mapping.Shown;
        IReadOnlyList<string> problems = settling ? [SpreadsheetMapping.ReadingColumns] : _mapping.Problems();
        return [.. problems.Select(problem => new FieldProblem(SpreadsheetMapping.ColumnsName, problem))];
    }

    public object? TakeInput() => _mapping.IsShown ? new Mapped(_mapping.Shown, _mapping.Mappings()) : null;

    public ImportRead Read(IReadOnlyList<Manuscript> library, object? input, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(library);
        try
        {
            if (input is Mapped mapped)
            {
                return Reviewed(new FlexibleExcelImporter().Import(_path, mapped.Place.Worksheet, mapped.Place.HeaderRow, mapped.Columns), MappedFormat, library, cancel);
            }

            var workbook = new FlexibleExcelImporter();
            List<string> sheets = workbook.GetWorksheetNames(_path);
            cancel.ThrowIfCancellationRequested();
            if (s_templateSheets.All(sheet => sheets.Any(name => string.Equals(name.Trim(), sheet, StringComparison.OrdinalIgnoreCase))))
            {
                return Reviewed(new StandardExcelImporter().Import(_path), TemplateFormat, library, cancel);
            }

            var legacy = new LegacyExcelImporter();
            if (legacy.CanImport(_path))
            {
                cancel.ThrowIfCancellationRequested();
                return Reviewed(legacy.Import(_path), LegacyFormat, library, cancel);
            }

            cancel.ThrowIfCancellationRequested();
            if (sheets.Count == 0)
            {
                return ImportRead.Nothing(CouldNotReadText + " " + NoWorksheets, couldNotRead: true);
            }

            var first = new SpreadsheetPlace(sheets[0], SpreadsheetMapping.FirstHeaderRow);
            return ImportRead.Nothing(string.Empty, couldNotRead: false) with
            {
                Asks = new ToMap(sheets, first, workbook.ReadWorksheetColumns(_path, first.Worksheet, first.HeaderRow)),
            };
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            // 1.0.x's "Excel Import Error" box, its two lines as one,
            // whatever the reading failed with.
            return ImportRead.Nothing(CouldNotReadText + " " + ex.Message, couldNotRead: true);
        }
    }

    public string? Arrived(ImportRead read)
    {
        ArgumentNullException.ThrowIfNull(read);
        if (read.Asks is ToMap ask)
        {
            _mapping.Show(ask.Worksheets, ask.Place, ask.Columns);
            return SpreadsheetMapping.Heading;
        }

        _format = read.Format;
        FileWarningsHeading = "Import warnings: " + Number(read.FileWarnings.Count);
        _reviewLead = ReviewWords + LeftOut + RowsLeftOut + (_mapping.IsShown ? Unmapped() : OnlyKnownSheets);
        return null;
    }

    // 1.0.x's preview box, of the manuscripts checked now, as one line.
    public string Summarise(ImportRead read, IReadOnlyList<ImportRecord> chosen)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(chosen);
        List<Manuscript> adding = [.. chosen.Select(item => (Manuscript)item.Record)];
        int skipped = read.Records.Count(item => !item.IsNew) - chosen.Count(item => !item.IsNew);
        return "Detected format: " + read.Format
            + ". Manuscripts to add: " + Number(adding.Count)
            + ". " + SubmissionsFact + ": " + Number(adding.Sum(SubmissionsOf))
            + ". " + DecisionsFact + ": " + Number(adding.Sum(DecisionsOf))
            + ". " + CorrespondenceFact + ": " + Number(adding.Sum(CorrespondenceOf)) + "."
            + (skipped > 0 ? " Existing manuscript titles skipped: " + Number(skipped) + "." : string.Empty);
    }

    // Each try adds copies: the write changes a record's files into library
    // copies where it stands, and one that failed must leave nothing behind
    // for the next. A title the library holds by now is left out and counted;
    // two manuscripts of one title within the workbook are both added, as in
    // 1.0.x.
    public Func<string, string> Add(IReadOnlyList<ImportRecord> chosen, bool option, List<Manuscript> manuscripts, AuthorLibraryData authors)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        ArgumentNullException.ThrowIfNull(manuscripts);
        HashSet<string> held = TitlesOf(manuscripts);
        int added = 0;
        int skipped = 0;
        foreach (ImportRecord item in chosen)
        {
            var record = (Manuscript)item.Record;
            if (item.IsNew && held.Contains(record.Title.Trim()))
            {
                skipped++;
                continue;
            }

            manuscripts.Add(ManuscriptCloneService.CloneManuscript(record));
            added++;
        }

        string format = _format;
        return copiesFolder => added == 0 ? NothingNewLine(skipped) : CompleteLine(added, skipped, format, copiesFolder);
    }

    // "Nothing to Import": how many titles were held already.
    public static string NothingNewLine(int held) =>
        held == 0 ? NothingNew
        : NothingNew + " " + Number(held) + (held == 1 ? " manuscript matched a title already in PaperRoute." : " manuscripts matched titles already in PaperRoute.");

    // "Import Complete", its lines as one, with the titles found held at the write.
    public static string CompleteLine(int added, int skipped, string format, string copiesFolder) =>
        Number(added) + (added == 1 ? " manuscript was imported successfully." : " manuscripts were imported successfully.")
        + " Format: " + format + "."
        + (skipped > 0 ? " Existing manuscript titles skipped: " + Number(skipped) + "." : string.Empty)
        + (string.IsNullOrEmpty(copiesFolder) ? string.Empty : " " + BibliographyImportSource.CopyIsIn + copiesFolder);

    // The columns of the worksheet and row chosen, read as a side run of the
    // panel. One read at a time: a choice made while one runs is read after
    // it. When the read is stopped, the choice goes back to the place shown.
    private async Task ReadColumnsAsync()
    {
        if (_readingColumns || _machine is not { } machine)
        {
            return;
        }

        _readingColumns = true;
        _mapping.IsReading = true;
        try
        {
            while (_mapping.Wanted != _mapping.Shown || _mapping.ReadProblem.Length > 0)
            {
                SpreadsheetPlace wanted = _mapping.Wanted;
                bool read = await machine.SideRunAsync(wanted, _ => Task.FromResult(ColumnsAt(wanted)), found => _mapping.ShowColumns(wanted, found.Columns, found.Problem));
                if (_mapping.Wanted != wanted)
                {
                    continue;
                }

                if (!read)
                {
                    _mapping.PutBack();
                }

                break;
            }
        }
        finally
        {
            _readingColumns = false;
            _mapping.IsReading = false;
            InputChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // On a worker.
    private ColumnsRead ColumnsAt(SpreadsheetPlace place)
    {
        try
        {
            return new ColumnsRead(new FlexibleExcelImporter().ReadWorksheetColumns(_path, place.Worksheet, place.HeaderRow), string.Empty);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return new ColumnsRead([], CouldNotReadText + " " + ex.Message);
        }
    }

    private static ImportRead Reviewed(ExcelImportResult result, string format, IReadOnlyList<Manuscript> library, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        HashSet<string> held = TitlesOf(library);
        List<ImportRecord> records =
        [
            .. result.Manuscripts.Select(record =>
            {
                bool isNew = !held.Contains(record.Title.Trim());
                return new ImportRecord(
                    record,
                    (isNew ? string.Empty : BibliographyImportSource.DuplicateMark) + record.Title,
                    FactsOf(record),
                    isNew ? string.Empty : HeldNote,
                    isNew);
            }),
        ];
        bool none = records.All(record => !record.IsNew);

        // A mapping that found nothing can be changed, so it may be tried again.
        return new ImportRead(records, [.. result.Warnings], none ? NothingNewLine(records.Count) : string.Empty, CouldNotRead: records.Count == 0 && format == MappedFormat)
        {
            Format = format,
            Line = none ? NothingNewLine(records.Count) : string.Empty,
        };
    }

    private static List<RowFact> FactsOf(Manuscript record) =>
    [
        new RowFact(StageFact, BoardRules.FormatStage(record.CurrentStage)),
        new RowFact(SubmissionsFact, Number(SubmissionsOf(record))),
        new RowFact(DecisionsFact, Number(DecisionsOf(record))),
        new RowFact(CorrespondenceFact, Number(CorrespondenceOf(record))),
    ];

    private static int SubmissionsOf(Manuscript record) => record.Submissions.Count;

    private static int DecisionsOf(Manuscript record) => record.Submissions.Sum(submission => submission.Decisions.Count);

    private static int CorrespondenceOf(Manuscript record) => record.Submissions.Sum(submission => submission.Correspondence.Count);

    // The titles a library holds, compared as 1.0.x compared them.
    private static HashSet<string> TitlesOf(IEnumerable<Manuscript> manuscripts) =>
        new(manuscripts.Where(record => !string.IsNullOrWhiteSpace(record?.Title)).Select(record => record.Title.Trim()), StringComparer.OrdinalIgnoreCase);

    private static string Number(int count) => count.ToString(CultureInfo.CurrentCulture);

    // What the mapping leaves in the workbook: the other worksheets, the
    // columns ignored, and what the importer reads only beside a decision.
    private string Unmapped()
    {
        string words = _mapping.Worksheets.Count > 1 ? " Only the worksheet " + _mapping.Shown.Worksheet + " is read." : string.Empty;
        List<string> ignored = [.. _mapping.Columns.Where(column => !column.IsMapped).Select(column => column.Name)];
        if (ignored.Count > 0)
        {
            words += " Columns left out: " + string.Join(", ", ignored.Take(ColumnsNamed))
                + (ignored.Count > ColumnsNamed ? " and " + Number(ignored.Count - ColumnsNamed) + " more" : string.Empty) + ".";
        }

        return _mapping.Mappings().Any(mapping => mapping.Field is ExcelImportField.DecisionDate or ExcelImportField.RevisionDeadline)
            ? words + OnlyWithADecision
            : words;
    }

    // What the person chose in the mapping, as a run is given it.
    private sealed record Mapped(SpreadsheetPlace Place, IReadOnlyList<ExcelColumnMapping> Columns);

    // A workbook to be mapped: its worksheets, and the first one's columns.
    private sealed record ToMap(IReadOnlyList<string> Worksheets, SpreadsheetPlace Place, IReadOnlyList<ExcelColumnPreview> Columns);

    private sealed record ColumnsRead(IReadOnlyList<ExcelColumnPreview> Columns, string Problem);
}
