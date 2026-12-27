using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.ImportExport;

// Map Spreadsheet Columns (#434, build 19, IMPORTSHEET; target map row 42):
// 1.0.x's window (Forms\ExcelMappingForm.vb) as the input part of the import's
// panel, for a workbook that is neither PaperRoute's template nor the legacy
// tracker. The worksheet and the row its headings are in; each column with
// its heading, up to three example values and the field it is mapped to,
// suggested from its heading; Auto-map and Clear mappings; and the line that
// says how many columns are mapped and whether Title is. It holds what is
// shown and chosen; the workbook itself is read by SpreadsheetImportSource.
//
// A change of the worksheet or the row reads the columns again and suggests
// their fields again, as 1.0.x's did.
public sealed partial class SpreadsheetMapping : ObservableObject
{
    // The window's words (ExcelMappingForm.vb).
    public const string Heading = "Map your spreadsheet";
    public const string Help = "PaperRoute could not identify this workbook as the standard template or legacy tracker. Match your columns below; Title is the only required field.";
    public const string WorksheetLabel = "Worksheet";
    public const string HeaderRowLabel = "Header row";
    public const string AutoMapText = "Auto-map";
    public const string ClearText = "Clear mappings";
    public const string ColumnsName = "Column mappings";
    public const string SourceColumnLabel = "Spreadsheet column";
    public const string ExamplesLabel = "Example values";
    public const string MapToLabel = "Map to PaperRoute";
    public const string TitleRequired = "Map exactly one spreadsheet column to Title before importing.";

    // The header row's box: 1 to 100, starting at 1.
    public const int FirstHeaderRow = 1;
    public const int LastHeaderRow = 100;

    // The panel's own words, which the window had no need of: it read the
    // columns on the thread that showed it, and its number box was never empty.
    public const string ReadingColumns = "Reading the columns...";
    public const string HeaderRowNeeded = "Enter the header row, a number from 1 to 100.";

    // An example is a hint, not the cell: a long one is cut.
    public const int LongestExample = 160;

    private static readonly FlexibleExcelImporter s_fields = new();

    private readonly string _fileName;
    private readonly Func<Task> _readColumns;

    // Set by the source as it shows or puts back a choice, which reads nothing.
    private bool _setting;

    // The workbook needs mapping, so the part shows.
    [ObservableProperty]
    private bool _isShown;

    [ObservableProperty]
    private IReadOnlyList<string> _worksheets = [];

    [ObservableProperty]
    private string? _worksheet;

    // Null while its box is empty.
    [ObservableProperty]
    private decimal? _headerRow = FirstHeaderRow;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasColumns), nameof(HasNoColumns))]
    private IReadOnlyList<SpreadsheetColumn> _columns = [];

    [ObservableProperty]
    private string _summaryLine = string.Empty;

    // The columns are being read again: their choices wait for the new ones.
    [ObservableProperty]
    private bool _isReading;

    public SpreadsheetMapping(string fileName, Func<Task> readColumns)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(readColumns);
        _fileName = fileName;
        _readColumns = readColumns;
    }

    // What may be mapped, or whether it may, changed.
    public event EventHandler? Changed;

    // The fields offered, in the importer's order, "Ignore this column" first.
    public static IReadOnlyList<string> FieldNames { get; } = [.. s_fields.GetFieldDisplayNames()];

    public static string IgnoreName { get; } = s_fields.GetFieldDisplayName(ExcelImportField.Ignore);

    // The worksheet and row whose columns are shown.
    public SpreadsheetPlace Shown { get; private set; } = new(string.Empty, FirstHeaderRow);

    // Why the columns of the place chosen could not be read; empty when they were.
    public string ReadProblem { get; private set; } = string.Empty;

    public bool HasColumns => Columns.Count > 0;

    // A row with nothing in it has no columns to map: said, not an empty list.
    public bool HasNoColumns => IsShown && ReadProblem.Length == 0 && Columns.Count == 0;

    public string NoColumnsLine => "Row " + Shown.HeaderRow.ToString(CultureInfo.CurrentCulture) + " of " + Shown.Worksheet + " is empty.";

    // The place chosen now: what is shown, until the row's box holds a number.
    public SpreadsheetPlace Wanted =>
        new(Worksheet ?? Shown.Worksheet, HeaderRow is { } row ? (int)Math.Clamp(decimal.Truncate(row), FirstHeaderRow, LastHeaderRow) : Shown.HeaderRow);

    // The first showing, with the first worksheet's columns.
    public void Show(IReadOnlyList<string> worksheets, SpreadsheetPlace place, IReadOnlyList<ExcelColumnPreview> columns)
    {
        ArgumentNullException.ThrowIfNull(worksheets);
        Worksheets = worksheets;
        IsShown = true;
        ShowColumns(place, columns, string.Empty);
        PutBack();
    }

    // The columns of a place, each with the field its heading suggests; or
    // none, with why.
    public void ShowColumns(SpreadsheetPlace place, IReadOnlyList<ExcelColumnPreview> columns, string problem)
    {
        ArgumentNullException.ThrowIfNull(place);
        ArgumentNullException.ThrowIfNull(columns);
        Shown = place;
        ReadProblem = problem;
        Columns = [.. columns.Select(column => new SpreadsheetColumn(column, FieldChanged))];
        OnPropertyChanged(nameof(HasNoColumns));
        OnPropertyChanged(nameof(NoColumnsLine));
        AutoMap();
    }

    // The worksheet and row back to the ones whose columns are shown.
    public void PutBack()
    {
        _setting = true;
        try
        {
            Worksheet = Shown.Worksheet;
            HeaderRow = Shown.HeaderRow;
        }
        finally
        {
            _setting = false;
        }
    }

    // The columns' fields as the importer takes them, in new objects.
    public IReadOnlyList<ExcelColumnMapping> Mappings() =>
    [
        .. Columns.Select(column => new ExcelColumnMapping
        {
            ColumnNumber = column.Number,
            HeaderName = column.Name,
            Field = s_fields.FieldFromDisplayName(column.Field),
        }),
    ];

    // What stops the import, in the window's words: a field given to two
    // columns, and Title (ConfirmImport).
    public IReadOnlyList<string> Problems()
    {
        if (ReadProblem.Length > 0)
        {
            return [ReadProblem];
        }

        List<string> problems = [];
        if (HeaderRow is null)
        {
            problems.Add(HeaderRowNeeded);
        }

        problems.AddRange(Columns.Where(column => column.IsMapped)
            .GroupBy(column => column.Field, StringComparer.Ordinal)
            .Where(columns => columns.Count() > 1)
            .Select(columns => "Only one spreadsheet column can be mapped to '" + columns.Key + "'."));
        if (!IsTitleMapped)
        {
            problems.Add(TitleRequired);
        }

        return problems;
    }

    private bool IsTitleMapped =>
        Columns.Any(column => s_fields.FieldFromDisplayName(column.Field) == ExcelImportField.Title);

    [RelayCommand]
    private void AutoMap() => SetFields(column => s_fields.GetFieldDisplayName(s_fields.SuggestField(column.Name)));

    [RelayCommand]
    private void ClearMappings() => SetFields(_ => IgnoreName);

    private void SetFields(Func<SpreadsheetColumn, string> field)
    {
        foreach (SpreadsheetColumn column in Columns)
        {
            column.SetQuietly(field(column));
        }

        FieldChanged();
    }

    private void FieldChanged()
    {
        Summarise();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // UpdateSummary's line.
    private void Summarise()
    {
        if (IsReading)
        {
            SummaryLine = ReadingColumns;
            return;
        }

        int mapped = Columns.Count(column => column.IsMapped);
        SummaryLine = _fileName + "  •  " + mapped.ToString(CultureInfo.CurrentCulture) + (mapped == 1 ? " column mapped" : " columns mapped")
            + (IsTitleMapped ? "  •  Ready to import" : "  •  Title still needs to be mapped");
    }

    partial void OnIsReadingChanged(bool value) => Summarise();

    partial void OnWorksheetChanged(string? value) => PlaceChanged(value is not null);

    partial void OnHeaderRowChanged(decimal? value) => PlaceChanged(value is not null);

    private void PlaceChanged(bool reads)
    {
        if (_setting)
        {
            return;
        }

        if (reads)
        {
            _ = _readColumns();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}

// A worksheet and the row its headings are in.
public sealed record SpreadsheetPlace(string Worksheet, int HeaderRow);

// One column of the worksheet as its row shows it, and the field chosen for it.
public sealed class SpreadsheetColumn : ObservableObject
{
    private readonly Action _changed;
    private string _field = SpreadsheetMapping.IgnoreName;

    public SpreadsheetColumn(ExcelColumnPreview column, Action changed)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(changed);
        _changed = changed;
        Number = column.ColumnNumber;
        Name = column.HeaderName ?? string.Empty;
        string examples = column.SampleText ?? string.Empty;
        Examples = examples.Length > SpreadsheetMapping.LongestExample ? examples[..(SpreadsheetMapping.LongestExample - 3)] + "..." : examples;
    }

    public int Number { get; }

    public string Name { get; }

    public string Examples { get; }

    public bool HasExamples => Examples.Length > 0;

    // The box's name for a screen reader, and its help: the examples.
    public string FieldName => SpreadsheetMapping.MapToLabel + ": " + Name;

    public string FieldHelp => HasExamples ? SpreadsheetMapping.ExamplesLabel + ": " + Examples : string.Empty;

    // The field's name; a box with no choice yet says nothing.
    public string? Field
    {
        get => _field;
        set
        {
            if (value is not null && SetProperty(ref _field, value))
            {
                _changed();
            }
        }
    }

    public bool IsMapped => !string.Equals(_field, SpreadsheetMapping.IgnoreName, StringComparison.Ordinal);

    internal void SetQuietly(string field) => SetProperty(ref _field, field, nameof(Field));
}
