using PaperRoute.ViewModels.Library;

namespace PaperRoute.Desktop.Library;

// The widths of the Library table's eight columns, shared by its heading row
// and every row (LibraryRowPanel), as today's grid sizes them
// (ShowLibraryManuscripts and FitLibraryColumns, Form1.Shell.vb:1694-1717,
// 1855-1889): Stage, Shelf, Type and Days in stage as wide as their widest
// text or their heading, fitted on every fill; Title, Target journal, Route
// and Tags share the width left over 220 : 55 : 70 : 45, Title never under
// 220. Where the window is too narrow for that, the shares shrink to the
// grid's least column width and the row is cut at the right, where today's
// grid would scroll across (the view decides this; LibraryView's notes).
public sealed class LibraryColumnWidths
{
    // A column the grid sizes by its share is never narrower than this
    // (DataGridViewColumn.MinimumWidth's default).
    public const double LeastWidth = 5;

    private static readonly LibraryColumn[] s_columns = [.. LibraryColumns.All];

    private readonly double[] _fitted = new double[s_columns.Length];
    private readonly double[] _widths = new double[s_columns.Length];
    private double _available;

    // Raised when a width changed: the rows lay themselves out again.
    public event EventHandler? Changed;

    public int Count => s_columns.Length;

    // A column's width, by its place in the table.
    public double this[int index] => _widths[index];

    // The width the table has to share.
    public double Available => _available;

    public void SetAvailable(double width)
    {
        width = Math.Max(0, width);
        if (width != _available)
        {
            _available = width;
            Compute();
        }
    }

    // The fitted columns' widths, by place; the others' are not read.
    public void SetFitted(IReadOnlyList<double> widths)
    {
        ArgumentNullException.ThrowIfNull(widths);
        for (int index = 0; index < s_columns.Length; index++)
        {
            _fitted[index] = LibraryColumns.IsFitted(s_columns[index]) ? Math.Max(0, widths[index]) : 0;
        }

        Compute();
    }

    private void Compute()
    {
        double fixedWidth = _fitted.Sum();
        double rest = Math.Max(0, _available - fixedWidth);
        double weights = s_columns.Sum(LibraryColumns.FillWeight);
        double title = rest * LibraryColumns.FillWeight(LibraryColumn.Title) / weights;
        double othersRest = rest - title;
        double othersWeights = weights - LibraryColumns.FillWeight(LibraryColumn.Title);
        if (title < LibraryColumns.TitleMinimumWidth)
        {
            title = LibraryColumns.TitleMinimumWidth;
            othersRest = Math.Max(0, rest - title);
        }

        bool changed = false;
        for (int index = 0; index < s_columns.Length; index++)
        {
            LibraryColumn column = s_columns[index];
            double width = LibraryColumns.IsFitted(column)
                ? _fitted[index]
                : column == LibraryColumn.Title
                    ? title
                    : Math.Max(LeastWidth, othersRest * LibraryColumns.FillWeight(column) / othersWeights);
            width = Math.Floor(width);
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
