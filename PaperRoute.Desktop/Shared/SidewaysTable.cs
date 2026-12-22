using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;

namespace PaperRoute.Desktop.Shared;

// A table that scrolls sideways where its columns do not fit (the Library's
// manuscripts, #430; Your Journals and Your Routes on Insights, #433), as
// 1.0.x's grids do. Such a table is a heading row in a scroll viewer of its
// own over a list box; the headings stay above the rows, and this moves the
// two as one.
//
// Wide enough for LeastWidth, the table is as it would be without this: both
// scroll viewers' sideways scrolling is off, so the columns are laid out in
// the width there is and no bar shows. Narrower, the headings and the rows
// are both LeastWidth wide, and the list box, which holds the rows' vertical
// bar at its own right edge, has the sideways bar at its foot, with room
// kept under the last row for it. The rows stay virtualized: the list box
// scrolls them itself.
//
// The position is the rows'. A wheel or a drag over the headings, or the
// keyboard coming to a heading out of sight, moves the headings, and the
// rows follow. A row coming into sight (chosen, or reached with the arrows)
// moves the table up or down and never sideways. Left and Right on a row
// move the table by a column.
public sealed class SidewaysTable
{
    // The least a position differs by to be another one, in layout units.
    private const double Near = 0.5;

    private readonly ListBox _rows;
    private readonly ItemsControl _headings;
    private readonly ScrollViewer _headingScroller;
    private ScrollViewer? _rowScroller;
    private ItemsPresenter? _rowPresenter;
    private double _leastWidth;
    private bool _following;

    public SidewaysTable(ListBox rows, ItemsControl headings, ScrollViewer headingScroller)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(headings);
        ArgumentNullException.ThrowIfNull(headingScroller);
        _rows = rows;
        _headings = headings;
        _headingScroller = headingScroller;
        rows.TemplateApplied += (_, e) => Take(e.NameScope);
        rows.SizeChanged += (_, _) => Fit();
        rows.AddHandler(InputElement.KeyDownEvent, OnRowsKeyDown, RoutingStrategies.Tunnel);
        headingScroller.PropertyChanged += OnHeadingScrollerChanged;
    }

    // The width under which the table scrolls: the least that shows every
    // column as its page wants it.
    public double LeastWidth
    {
        get => _leastWidth;
        set
        {
            if (value != _leastWidth)
            {
                _leastWidth = value;
                Fit();
            }
        }
    }

    // Whether the table is wider than the room it has.
    public bool Scrolls { get; private set; }


    private void Take(INameScope template)
    {
        if (_rowScroller is not null)
        {
            _rowScroller.PropertyChanged -= OnRowScrollerChanged;
        }

        _rowPresenter?.RemoveHandler(Control.RequestBringIntoViewEvent, OnRowWanted);
        _rowScroller = template.Find<ScrollViewer>("PART_ScrollViewer");
        _rowPresenter = template.Find<ItemsPresenter>("PART_ItemsPresenter");
        if (_rowScroller is not null)
        {
            _rowScroller.PropertyChanged += OnRowScrollerChanged;
        }

        // Under the scroll viewer's own handler, so that it is given the
        // place without its sideways part.
        _rowPresenter?.AddHandler(Control.RequestBringIntoViewEvent, OnRowWanted);
        Fit();
    }

    private void Fit()
    {
        double room = _rows.Bounds.Width;
        Scrolls = room > 0 && room + Near < _leastWidth;
        if (Scrolls)
        {
            double bar = _rows.TryFindResource("ScrollBarSize", _rows.ActualThemeVariant, out object? size) && size is double thick ? thick : 16;
            _rows.Padding = new Thickness(0, 0, 0, bar);
            _headings.MinWidth = _leastWidth;
            _headingScroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
            ScrollViewer.SetHorizontalScrollBarVisibility(_rows, ScrollBarVisibility.Auto);
        }
        else
        {
            _rows.ClearValue(TemplatedControl.PaddingProperty);
            _headings.ClearValue(Layoutable.MinWidthProperty);
            _headingScroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            ScrollViewer.SetHorizontalScrollBarVisibility(_rows, ScrollBarVisibility.Disabled);
        }

        // The rows too, so that a table with no row can still be moved to its last heading.
        if (_rowPresenter is not null)
        {
            _rowPresenter.MinWidth = Scrolls ? _leastWidth : 0;
        }
    }

    // The rows moved, or their room or width changed: the headings go to their place.
    private void OnRowScrollerChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == ScrollViewer.OffsetProperty)
        {
            HeadingsFollow();
        }
    }

    // The headings' room or width changed: back to the rows' place. The
    // headings moved by themselves (a wheel over them, or the keyboard on one
    // out of sight): the rows go with them.
    private void OnHeadingScrollerChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == ScrollViewer.ExtentProperty || e.Property == ScrollViewer.ViewportProperty)
        {
            HeadingsFollow();
        }
        else if (e.Property == ScrollViewer.OffsetProperty && !_following && _rowScroller is { } rows)
        {
            rows.Offset = rows.Offset.WithX(_headingScroller.Offset.X);
        }
    }

    private void HeadingsFollow()
    {
        if (_rowScroller is not { } rows || _following)
        {
            return;
        }

        _following = true;
        try
        {
            _headingScroller.Offset = new Vector(rows.Offset.X, 0);
        }
        finally
        {
            _following = false;
        }
    }

    // A row to be brought into sight is as wide as the table, so its left or
    // right end would pull the table sideways: it asks for what shows of it.
    private void OnRowWanted(object? sender, RequestBringIntoViewEventArgs e)
    {
        if (Scrolls && _rowScroller is { } rows && e.TargetObject is ListBoxItem)
        {
            e.TargetRect = new Rect(rows.Offset.X, e.TargetRect.Y, rows.Viewport.Width, e.TargetRect.Height);
        }
    }

    // Left and Right on a row move the table to the column before or after
    // the one at its left edge, as 1.0.x's grid moves along a row's cells.
    private void OnRowsKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || !Scrolls || e.KeyModifiers != KeyModifiers.None || e.Key is not (Key.Left or Key.Right) || _rowScroller is not { } rows)
        {
            return;
        }

        double at = rows.Offset.X;
        double[] columns = [.. _headings.GetRealizedContainers().Select(heading => heading.Bounds.X).Order()];
        double to = e.Key == Key.Right
            ? columns.FirstOrDefault(left => left > at + Near, at)
            : columns.LastOrDefault(left => left < at - Near, 0);
        rows.Offset = rows.Offset.WithX(to);
        e.Handled = true;
    }
}
