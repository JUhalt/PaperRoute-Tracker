using PaperRoute.ViewModels.Library;

namespace PaperRoute.Desktop.Library;

// The widths of the Library table's eight columns, shared by its heading row
// and every row (LibraryRowPanel), as today's grid sizes them
// (ShowLibraryManuscripts and FitLibraryColumns, Form1.Shell.vb:1694-1717,
// 1855-1889): Stage, Shelf, Type and Days in stage as wide as their widest
// text or their heading, fitted on every fill; Title, Target journal, Route
// and Tags share the width left over 220 : 55 : 70 : 45. The shares never
// take a column under its least width: Title's 220, and for the others what
// the first word of their heading needs (LibraryView). Where the window is
// too narrow for that, the columns stay as wide as they are at LeastTotal,
// and the table scrolls sideways (SidewaysTable), as today's grid does.
public sealed class LibraryColumnWidths
{
    private static readonly LibraryColumn[] s_columns = [.. LibraryColumns.All];

    // A fitted column's width, or a shared one's least.
    private readonly double[] _own = new double[s_columns.Length];
    private readonly double[] _widths = new double[s_columns.Length];
    private double _available;

    // Raised when a width changed: the rows lay themselves out again.
    public event EventHandler? Changed;

    public int Count => s_columns.Length;

    // A column's width, by its place in the table.
    public double this[int index] => _widths[index];

    // The room the table has.
    public double Available => _available;

    // The width under which the table scrolls: the least that gives every
    // shared column its least width at its share.
    public double LeastTotal { get; private set; }

    public void SetAvailable(double width)
    {
        width = Math.Max(0, width);
        if (width != _available)
        {
            _available = width;
            Compute();
        }
    }

    // The columns' own widths, by place: a fitted column's width, and the
    // least width of one that shares.
    public void SetOwn(IReadOnlyList<double> widths)
    {
        ArgumentNullException.ThrowIfNull(widths);
        for (int index = 0; index < s_columns.Length; index++)
        {
            _own[index] = Math.Max(0, widths[index]);
        }

        Compute();
    }

    private void Compute()
    {
        double fixedWidth = 0;
        double weights = 0;
        double leastPerWeight = 0;
        for (int index = 0; index < s_columns.Length; index++)
        {
            if (LibraryColumns.IsFitted(s_columns[index]))
            {
                fixedWidth += _own[index];
            }
            else
            {
                double weight = LibraryColumns.FillWeight(s_columns[index]);
                weights += weight;
                leastPerWeight = Math.Max(leastPerWeight, _own[index] / weight);
            }
        }

        // One more, as each width is rounded down.
        LeastTotal = Math.Ceiling(fixedWidth + (leastPerWeight * weights)) + 1;
        double rest = Math.Max(LeastTotal, _available) - fixedWidth;
        double titleWeight = LibraryColumns.FillWeight(LibraryColumn.Title);
        double title = rest * titleWeight / weights;

        bool changed = false;
        for (int index = 0; index < s_columns.Length; index++)
        {
            LibraryColumn column = s_columns[index];
            double width = Math.Floor(LibraryColumns.IsFitted(column)
                ? _own[index]
                : column == LibraryColumn.Title
                    ? title
                    : (rest - title) * LibraryColumns.FillWeight(column) / (weights - titleWeight));
            if (width != _widths[index])
            {
                _widths[index] = width;
                changed = true;
            }
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
