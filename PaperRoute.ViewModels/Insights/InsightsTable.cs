using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Library;

namespace PaperRoute.ViewModels.Insights;

// One column's heading of an Insights table: its text, whether it holds a
// number (drawn at the right of its cells, :468, 521), and whether the table
// is sorted by it. Activating the heading sorts by the column.
public sealed partial class InsightsColumn : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAscending), nameof(IsDescending), nameof(SortStatus), nameof(HelpText))]
    private LibrarySort _sort;

    internal InsightsColumn(string table, string key, string header, int index, bool isNumber)
    {
        Key = key;
        Header = header;
        Index = index;
        IsNumber = isNumber;
        AutomationId = table + ".Column." + key;
    }

    public string Key { get; }

    public string Header { get; }

    // Where its values are in each row's Values.
    public int Index { get; }

    public bool IsNumber { get; }

    public string AutomationId { get; }

    // What the heading's tip says of the column, where today's has one
    // (Your Citations' FWCI and Percentile); empty for none.
    public string Note { get; init; } = string.Empty;

    public bool HasNote => Note.Length > 0;

    // The order the table is in, where it is sorted by the column, then what
    // activating the heading does (#442).
    public string HelpText => (SortStatus.Length > 0 ? SortStatus + ". " : string.Empty) + "Sorts the table by " + Header + "." + (Note.Length > 0 ? " " + Note : string.Empty);

    public bool IsAscending => Sort == LibrarySort.Ascending;

    public bool IsDescending => Sort == LibrarySort.Descending;

    public string SortStatus => Sort switch
    {
        LibrarySort.Ascending => "Sorted ascending",
        LibrarySort.Descending => "Sorted descending",
        _ => string.Empty,
    };
}

// One row of an Insights table: each column's value, as the grid held it (a
// text, a Double, a date, or nothing for a value left out), and its text.
public abstract class InsightsRow
{
    protected InsightsRow(IReadOnlyList<object?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        Values = values;
        Texts = [.. values.Select(TextOf)];
    }

    public IReadOnlyList<object?> Values { get; }

    // The cells' texts, in the columns' order.
    public IReadOnlyList<string> Texts { get; }

    public abstract string AccessibleName { get; }

    public abstract string HelpText { get; }

    // The row as Ctrl+C copies it (#433, build 18, INSIGHTSCOPY): what it
    // shows in every column, as the Library's row is copied.
    public string CopyText => LibraryRowViewModel.CopyOf(Texts.Select((_, index) => ShownText(index)));

    // The text the row shows in a column, by its place.
    protected virtual string ShownText(int index) => Texts[index];

    // This row against another by one column, going up or down. A row whose
    // column has an order of its own says it here (Your Citations' FWCI and
    // Percentile keep "Not available" last either way).
    public virtual int CompareAt(InsightsRow other, int index, bool descending)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Compare(Values[index], other.Values[index]);
    }

    // A cell's text: a number as the grid writes a Double, a date in "d",
    // nothing for a value left out.
    public static string TextOf(object? value) => value switch
    {
        null => string.Empty,
        double number => InsightsWords.Number(number),
        DateTime date => InsightsWords.Date(date),
        _ => Convert.ToString(value, CultureInfo.CurrentCulture) ?? string.Empty,
    };

    // The grid's automatic sort's order of two values (DataGridView's row
    // comparer, which hands a value and an empty cell to Comparer.Default):
    // an empty cell before every value, so first going up and last going
    // down; texts in the current culture's order, numbers and dates by size.
    public static int Compare(object? left, object? right)
    {
        if (left is null)
        {
            return right is null ? 0 : -1;
        }

        if (right is null)
        {
            return 1;
        }

        return left switch
        {
            string text => string.Compare(text, (string)right, StringComparison.CurrentCulture),
            double number => number.CompareTo((double)right),
            DateTime date => date.CompareTo((DateTime)right),
            _ => 0,
        };
    }
}

// One table of the page (Your Journals or Your Routes): its headings, its
// rows in the order shown, the row selected, and the sort. Each fill makes
// the table anew, as today's page makes a new grid each time it shows one
// (:375): unsorted, in the figures' order, the first row selected as a new
// grid makes it current.
public sealed class InsightsTable : ObservableObject
{
    private IReadOnlyList<InsightsRow> _rows = [];
    private InsightsRow? _selectedRow;

    internal InsightsTable(string name, string emptyText, IEnumerable<InsightsColumn> columns)
    {
        Name = name;
        EmptyText = emptyText;
        Columns = [.. columns];
        SortCommand = new RelayCommand<InsightsColumn?>(Sort);
    }

    public string Name { get; }

    public IReadOnlyList<InsightsColumn> Columns { get; }

    public IReadOnlyList<InsightsRow> Rows
    {
        get => _rows;
        private set
        {
            if (SetProperty(ref _rows, value))
            {
                OnPropertyChanged(nameof(EmptyMessage));
                OnPropertyChanged(nameof(HasEmptyMessage));
            }
        }
    }

    public InsightsRow? SelectedRow
    {
        get => _selectedRow;
        set
        {
            if (SetProperty(ref _selectedRow, value))
            {
                OnPropertyChanged(nameof(HasSelectedRow));
            }
        }
    }

    public bool HasSelectedRow => SelectedRow is not null;

    // Today's EmptyHint over a grid with no row.
    public string EmptyText { get; }

    public string EmptyMessage => Rows.Count == 0 ? EmptyText : string.Empty;

    public bool HasEmptyMessage => Rows.Count == 0;

    // The column sorted by, or none.
    public InsightsColumn? SortColumn => Columns.FirstOrDefault(column => column.Sort != LibrarySort.None);

    public IRelayCommand<InsightsColumn?> SortCommand { get; }

    internal void Fill(IEnumerable<InsightsRow> rows)
    {
        foreach (InsightsColumn column in Columns)
        {
            column.Sort = LibrarySort.None;
        }

        OnPropertyChanged(nameof(SortColumn));
        Rows = [.. rows];
        SelectedRow = Rows.Count > 0 ? Rows[0] : null;
    }

    // Sorts by the column, as the grid's automatic sort does: up, and down
    // when it was sorted up by that column already. Rows that compare equal
    // keep the order they were shown in (the grid's own order of equal rows
    // follows no rule a person could rely on, so the page takes the steady
    // one); the selected row stays selected.
    private void Sort(InsightsColumn? column)
    {
        if (column is null || !Columns.Contains(column))
        {
            return;
        }

        LibrarySort next = column.Sort == LibrarySort.Ascending ? LibrarySort.Descending : LibrarySort.Ascending;
        foreach (InsightsColumn other in Columns)
        {
            other.Sort = ReferenceEquals(other, column) ? next : LibrarySort.None;
        }

        OnPropertyChanged(nameof(SortColumn));
        InsightsRow? selected = SelectedRow;
        var comparer = Comparer<InsightsRow>.Create((x, y) => x.CompareAt(y, column.Index, next == LibrarySort.Descending));
        Rows = next == LibrarySort.Descending
            ? [.. Rows.OrderByDescending(row => row, comparer)]
            : [.. Rows.OrderBy(row => row, comparer)];
        SelectedRow = selected;
    }
}
