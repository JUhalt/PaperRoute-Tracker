using System.Globalization;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.ViewModels.ImportExport;

// Import BibTeX / RIS (#434, build 19, IMPORTBIB; target map row 40): what
// the import's review-and-import step (ImportReviewStage) reads from, with
// 1.0.x's words (Form1.Bibliography.vb:10-254; Forms\BibliographyImportForm.vb).
// The file is read whole and given to the core's reader, which tells BibTeX
// from RIS by the file's name and then by its text; each record is compared
// with the library by the core's duplicate check (DOI first, then the exact
// title); and the chosen records become manuscripts through the core's
// Apply, unchanged. Nothing here uses the network.
//
// A record's row says what 1.0.x's "Selected record details" box said of it
// (BibliographyImportForm.vb:283-345): its text is the list's own, with the
// year, the title and the DOI; its facts are the authors' number, the
// journal or outlet, the date and the source type; and under them, why it is
// a likely duplicate and each warning.
//
// A likely duplicate starts unchecked, as in 1.0.x. One the person checks is
// imported: 1.0.x's Apply looked each record up again and left such a record
// out without saying which (it counted it under "Duplicates skipped"), so
// its check box did nothing. A record that was no duplicate when the file
// was read still goes through that second look, so a record the file holds
// twice, or one added to the library since, is left out and counted, as in
// 1.0.x.
public sealed class BibliographyImportSource : IImportSource
{
    // The open picker (Form1.Bibliography.vb:14-23).
    public const string PickerTitle = "Import BibTeX or RIS";

    public static IReadOnlyList<(string Name, IReadOnlyList<string> Patterns)> PickerTypes { get; } =
    [
        ("Bibliography files", ["*.bib", "*.ris"]),
        ("BibTeX", ["*.bib"]),
        ("RIS", ["*.ris"]),
        ("All files", ["*.*", "*"]),
    ];

    // The review window's title by the file's kind (BibliographyImportForm.vb:57-63);
    // a file whose name tells neither has the command's own.
    public const string BibTeXTitle = "Import BibTeX";
    public const string RisTitle = "Import RIS";
    public const string EitherTitle = "Import BibTeX / RIS";

    // Its introduction, list, check box and buttons (:84-86, 116, 138-155, 178-189).
    public const string Introduction =
        "Review the parsed bibliography records before importing. Duplicates are left unchecked. Warnings identify fields PaperRoute could not map safely.";
    public const string ListName = "Records to import";
    public const string AsPublishedText = "Import records with publication metadata as Published";
    public const string SelectAllNewText = "Select All New";
    public const string SelectNoneText = "Select None";
    public const string ImportSelectedText = "Import Selected";
    public const string CancelText = "Cancel";

    // A record's row and its details (:283-345, 394-401).
    public const string DuplicateMark = "[Duplicate] ";
    public const string DuplicateStart = "DUPLICATE: ";
    public const string WarningsHeading = "Warnings:";
    public const string FileWarningsText = "File-level warnings:";
    public const string AuthorsFact = "Authors";
    public const string JournalFact = "Journal / outlet";
    public const string PublishedFact = "Published";
    public const string SourceTypeFact = "Source type";
    public const string None = "(none)";

    // A file with no record (:348-350; Form1.Bibliography.vb:51-62), and one
    // that could not be read or imported (:244-253).
    public const string NoRecords = "No records were found.";
    public const string CouldNotImportText = "PaperRoute could not import the bibliography file.";

    // The result (Form1.Bibliography.vb:207-232), its lines as one line.
    public const string Complete = "Bibliography import complete.";
    public const string CopyIsIn = "A copy of your library from before this import is in: ";

    // The panel's own words, which 1.0.x's window had no need of: it was
    // shown only once the file had been read.
    public const string ReadAgainText = "Read the File Again";
    public const string Reading = "Reading the file...";
    public const string NotRead = "The file was not read. Nothing was imported.";

    private readonly string _path;
    private readonly Func<string, string> _read;

    // read gives the file's text; the file itself, read as 1.0.x read it
    // (File.ReadAllText, Form1.Bibliography.vb:42-43), unless a test gives
    // its own.
    public BibliographyImportSource(string path, Func<string, string>? read = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
        _read = read ?? File.ReadAllText;
        string name = Path.GetFileName(path);
        Texts = new StageTexts(
            title: TitleFor(path),
            runLabel: ReadAgainText,
            stopped: NotRead,
            stoppedEarly: NotRead,
            nothingFound: NoRecords,
            applyLabel: _ => ImportSelectedText,
            backLabel: "Back")
        {
            Lead = "PaperRoute reads " + name + " and shows its records before anything is imported.",
            ReviewLead = Introduction,
            CloseLabel = CancelText,
            ReviewListName = ListName,
        };
    }

    public StageTexts Texts { get; }

    public string ReadingText => Reading;

    public string SelectNewLabel => SelectAllNewText;

    public string SelectNoneLabel => SelectNoneText;

    public string OptionLabel => AsPublishedText;

    // 1.0.x's box starts checked (BibliographyImportForm.vb:145).
    public bool OptionStartsChecked => true;

    public string FileWarningsHeading => FileWarningsText;

    public string CouldNotImport => CouldNotImportText;

    public static string TitleFor(string path)
    {
        string extension = Path.GetExtension(path ?? string.Empty);
        return string.Equals(extension, ".bib", StringComparison.OrdinalIgnoreCase) ? BibTeXTitle
            : string.Equals(extension, ".ris", StringComparison.OrdinalIgnoreCase) ? RisTitle
            : EitherTitle;
    }

    public ImportRead Read(IReadOnlyList<Manuscript> library, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(library);
        BibliographyParseResult parsed;
        try
        {
            string content = _read(_path);
            cancel.ThrowIfCancellationRequested();
            parsed = BibliographyExchangeService.Parse(_path, content);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            // 1.0.x's "Bibliography Import Error" box, its two lines as one.
            return ImportRead.Nothing(CouldNotImportText + " " + ex.Message, couldNotRead: true);
        }

        if (parsed.Records.Count == 0)
        {
            // 1.0.x's "No Bibliography Records Found" box: what the reader said of the file.
            return ImportRead.Nothing(parsed.FileWarnings.Count == 0 ? NoRecords : string.Join(" ", parsed.FileWarnings), couldNotRead: false);
        }

        List<ImportRecord> records = [];
        foreach (BibliographyRecord record in parsed.Records)
        {
            cancel.ThrowIfCancellationRequested();
            string duplicate = BibliographyExchangeService.FindDuplicateReason(record, library) ?? string.Empty;
            bool isNew = string.IsNullOrWhiteSpace(duplicate);
            records.Add(new ImportRecord(record, (isNew ? string.Empty : DuplicateMark) + record.DisplayName, FactsOf(record), NoteOf(record, duplicate), isNew));
        }

        return new ImportRead(records, [.. parsed.FileWarnings], string.Empty, CouldNotRead: false);
    }

    public Func<string, string> Add(IReadOnlyList<ImportRecord> chosen, bool option, List<Manuscript> manuscripts, AuthorLibraryData authors)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        ArgumentNullException.ThrowIfNull(manuscripts);
        ArgumentNullException.ThrowIfNull(authors);
        var options = new BibliographyImportOptions { ImportPublishedRecordsAsPublished = option };
        var total = new BibliographyImportResult();
        foreach (ImportRecord item in chosen)
        {
            var record = (BibliographyRecord)item.Record;
            BibliographyImportResult one;
            if (item.IsNew)
            {
                // The core's own second look: a record the library holds by
                // now is left out and counted.
                one = BibliographyExchangeService.Apply([record], manuscripts, authors, options);
            }
            else
            {
                // A likely duplicate the person checked: made by the same
                // Apply, which is given no library to find it in.
                List<Manuscript> alone = [];
                one = BibliographyExchangeService.Apply([record], alone, authors, options);
                manuscripts.AddRange(alone);
            }

            total.ImportedCount += one.ImportedCount;
            total.DuplicateCount += one.DuplicateCount;
            total.AuthorsCreated += one.AuthorsCreated;
            total.WarningCount += one.WarningCount;
        }

        return copiesFolder => CompleteLine(total, copiesFolder);
    }

    // 1.0.x's "Import Complete" box (Form1.Bibliography.vb:207-232), each of
    // its lines a sentence; the folder of the copy kept before the import
    // last, when one was kept (#122).
    public static string CompleteLine(BibliographyImportResult result, string copiesFolder)
    {
        ArgumentNullException.ThrowIfNull(result);
        return Complete
            + " Imported: " + Number(result.ImportedCount)
            + ". Duplicates skipped: " + Number(result.DuplicateCount)
            + ". Reusable authors created: " + Number(result.AuthorsCreated)
            + ". Record warnings reviewed: " + Number(result.WarningCount) + "."
            + (string.IsNullOrEmpty(copiesFolder) ? string.Empty : " " + CopyIsIn + copiesFolder);
    }

    private static string Number(int count) => count.ToString(CultureInfo.CurrentCulture);

    private static List<RowFact> FactsOf(BibliographyRecord record) =>
    [
        new RowFact(AuthorsFact, Number(record.Authors.Count)),
        new RowFact(JournalFact, string.IsNullOrWhiteSpace(record.Journal) ? None : record.Journal),
        new RowFact(PublishedFact, record.PublishedDate is { } date ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : None),
        new RowFact(SourceTypeFact, string.IsNullOrWhiteSpace(record.SourceType) ? None : record.SourceType),
    ];

    private static string NoteOf(BibliographyRecord record, string duplicate)
    {
        List<string> lines = [];
        if (!string.IsNullOrWhiteSpace(duplicate))
        {
            lines.Add(DuplicateStart + duplicate);
        }

        if (record.Warnings.Count > 0)
        {
            lines.Add(WarningsHeading);
            lines.AddRange(record.Warnings.Select(warning => "• " + warning));
        }

        return string.Join(Environment.NewLine, lines);
    }
}
