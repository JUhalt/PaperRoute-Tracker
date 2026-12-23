using PaperRoute.ViewModels.Library;

namespace PaperRoute.Desktop.Library;

// The widths of the Library table's eight columns, shared by its heading row
// and every row (LibraryRowPanel). As today's grid sizes them
// (ShowLibraryManuscripts and FitLibraryColumns, Form1.Shell.vb:1694-1717,
// 1855-1889), Stage, Shelf, Type and Days in stage are as wide as their
// widest text or their heading, fitted on every fill, and Title, Target
// journal, Route and Tags share the width left over 220 : 55 : 70 : 45,
// Title never under 220. Today's shares cut the heading Target journal and
// most titles in a window of 1208, so (#587) the sharing goes in this order:
// each heading whole and each share's own number of pixels; the titles, up
// to TitleFirstWidth; the rest by the shares, no column past its widest
// text; and what is then left, to Title. Where the window is too narrow for
// the first step, the columns stay as wide as they are at LeastTotal, and
// the table scrolls sideways (SidewaysTable), as today's grid does.
public sealed class LibraryColumnWidths
{
    private static readonly LibraryColumn[] s_columns = [.. LibraryColumns.All];

    private readonly double[] _headings = new double[s_columns.Length];
    private readonly double[] _texts = new double[s_columns.Length];
    private readonly double[] _widths = new double[s_columns.Length];
    private double _available;

    // Raised when a width changed: the rows lay themselves out again.
    public event EventHandler? Changed;

    public int Count => s_columns.Length;

    // A column's width, by its place in the table.
    public double this[int index] => _widths[index];

    // The room the table has.
    public double Available => _available;

    // The width under which the table scrolls: each fitted column's, each
    // heading whole, and Title's 220.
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

    // What each column needs, by place: for its heading, and for its widest
    // text.
    public void SetNeeds(IReadOnlyList<double> headings, IReadOnlyList<double> texts)
    {
        ArgumentNullException.ThrowIfNull(headings);
        ArgumentNullException.ThrowIfNull(texts);
        for (int index = 0; index < s_columns.Length; index++)
        {
            _headings[index] = Math.Max(0, headings[index]);
            _texts[index] = Math.Max(0, texts[index]);
        }

        Compute();
    }

    // A column's least width: a fitted column's own, and for one that shares
    // its heading's, its share's number of pixels, and Title's 220.
    private double Least(int index)
    {
        LibraryColumn column = s_columns[index];
        if (LibraryColumns.IsFitted(column))
        {
            return Math.Max(_headings[index], _texts[index]);
        }

        double least = Math.Max(LibraryColumns.FillWeight(column), _headings[index]);
        return column == LibraryColumn.Title ? Math.Max(least, LibraryColumns.TitleMinimumWidth) : least;
    }

    // The widths before they are rounded down to whole pixels.
    private double[] Share()
    {
        double[] widths = [.. Enumerable.Range(0, s_columns.Length).Select(Least)];
        LeastTotal = Math.Ceiling(widths.Sum());
        double rest = Math.Max(0, _available - LeastTotal);
        int title = Array.IndexOf(s_columns, LibraryColumn.Title);
        double first = Math.Clamp(Math.Min(_texts[title], LibraryColumns.TitleFirstWidth) - widths[title], 0, rest);
        widths[title] += first;
        rest -= first;

        // Round by round, as a column that has its widest text leaves its
        // share to the others.
        int[] growing = [.. Enumerable.Range(0, s_columns.Length).Where(index => !LibraryColumns.IsFitted(s_columns[index]) && widths[index] < _texts[index])];
        while (rest > 0.5 && growing.Length > 0)
        {
            double weights = growing.Sum(index => LibraryColumns.FillWeight(s_columns[index]));
            double shared = 0;
            foreach (int index in growing)
            {
                double more = Math.Min(rest * LibraryColumns.FillWeight(s_columns[index]) / weights, _texts[index] - widths[index]);
                widths[index] += more;
                shared += more;
            }

            rest -= shared;
            growing = [.. growing.Where(index => _texts[index] - widths[index] > 0.01)];
        }

        widths[title] += Math.Max(0, rest);
        return widths;
    }

    private void Compute()
    {
        double[] shared = Share();
        bool changed = false;
        for (int index = 0; index < s_columns.Length; index++)
        {
            double width = Math.Floor(shared[index] + 0.001);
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
