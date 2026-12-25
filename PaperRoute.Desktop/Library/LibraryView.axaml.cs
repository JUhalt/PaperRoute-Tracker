using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Shared;
using PaperRoute.Desktop.Shell;
using PaperRoute.ViewModels.Library;

namespace PaperRoute.Desktop.Library;

// The Library page's view (#430). Everything it shows is bound to the
// LibraryViewModel; the code here is the view's own: the table's column
// widths (fitted to the texts shown on every fill, as FitLibraryColumns does,
// Form1.Shell.vb:1855-1889), the filter box's width (:1512), Enter and a
// double-click on a row (:1724-1735), the first row taking the selection
// when Tab brings the keyboard to a table with none (DataGridView makes its
// first cell current on entry), Left and Right along the headings, the
// keyboard kept on the selected row when a fill replaces the rows under it
// (:1815-1817), and the table back at its top as each visit begins
// (:1463-1469).
//
// Where the window is too narrow for every column, the table scrolls
// sideways as today's grid does, its headings with it (SidewaysTable,
// LibraryColumnWidths.LeastTotal).
//
// The Authors & Affiliations view's ORCID panel (LIBORCID) stays open while
// another page shows, so the view also says where the keyboard belongs when
// the page comes back (IKeyboardReturn).
public partial class LibraryView : UserControl, IKeyboardReturn
{
    public Control? KeyboardPlace => AuthorsAffiliations.KeyboardPlace;

    // The filter box is at least this wide, or as wide as its placeholder
    // and 16 px more (:1512).
    public const double FilterLeastWidth = 260;

    // A cell's text sits 6 px in from each side (CreatePageGrid, :1681); a
    // heading's, 6 px all round (:1686); its sort glyph and its gap besides
    // (LibraryColumnWidths says when a heading has room for them).
    private const double CellInset = 12;
    private const double GlyphRoom = 14;

    // How many of a shared column's texts are measured for its widest one.
    private const int LongestMeasured = 4;

    private readonly TextBlock _probe = new();
    private readonly SidewaysTable _sideways;

    // The width of each column's widest text, by place, at the last fill that had a row.
    private double[] _texts = [];
    private LibraryViewModel? _page;

    // Whether the keyboard was in the table as its rows were replaced, and
    // whether its focus ring showed: the rows' containers go with the rows,
    // and the keyboard with them.
    private bool _keyboardWasInTable;
    private bool _ringShowed;

    public LibraryView()
    {
        InitializeComponent();
        MacScreenReader.MarkHeading(PageTitle, MacScreenReader.Applies);
        DataContextChanged += (_, _) => Follow(DataContext as LibraryViewModel);
        _sideways = new SidewaysTable(ManuscriptTable, Headings, HeadingScroller);
        ManuscriptsView.SizeChanged += (_, e) =>
        {
            ColumnWidths.SetAvailable(e.NewSize.Width);
            _sideways.LeastWidth = ColumnWidths.LeastTotal;
        };
        // Both on the way down, before the list box takes the key or the
        // press, and never for input the window holds while the library is
        // busy (the library save's wait marks it handled first).
        ManuscriptTable.AddHandler(KeyDownEvent, OnTableKeyDown, RoutingStrategies.Tunnel);
        ManuscriptTable.AddHandler(PointerPressedEvent, OnTablePressed, RoutingStrategies.Tunnel);
        ManuscriptTable.AddHandler(GotFocusEvent, OnTableGotFocus, RoutingStrategies.Bubble);
        Headings.AddHandler(KeyDownEvent, OnHeadingsKeyDown, RoutingStrategies.Bubble);
    }

    // The widths every row of the table is laid out at.
    public LibraryColumnWidths ColumnWidths { get; } = new();

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        FitFilter();
        FitColumns();
    }

    private void Follow(LibraryViewModel? page)
    {
        if (_page is not null)
        {
            _page.PropertyChanging -= OnPagePropertyChanging;
            _page.PropertyChanged -= OnPagePropertyChanged;
            _page.VisitStarted -= OnVisitStarted;
        }

        _page = page;
        if (_page is not null)
        {
            _page.PropertyChanging += OnPagePropertyChanging;
            _page.PropertyChanged += OnPagePropertyChanged;
            _page.VisitStarted += OnVisitStarted;
            _page.CopyText = text => WindowClipboard.CopyAsync(this, text);
        }

        BindCopy(Application.Current?.PlatformSettings?.HotkeyConfiguration.Copy ?? []);
        FitColumns();
    }

    // The system's copy keys (Ctrl+C and Ctrl+Insert, Command-C on a Mac)
    // copy the selected row while the keyboard is in the table, and only
    // there: the filter box keeps its own copy. They are bindings, so that
    // Copy in a Mac's Edit menu finds them (MacMenuBar.PageBinding). The
    // tests give a Mac's key on any system.
    public void BindCopy(IEnumerable<KeyGesture> gestures)
    {
        ManuscriptTable.KeyBindings.Clear();
        if (_page is { } page)
        {
            ManuscriptTable.KeyBindings.AddRange(gestures.Select(gesture => new KeyBinding { Gesture = gesture, Command = page.CopySelectedCommand }));
        }
    }

    private void OnPagePropertyChanging(object? sender, PropertyChangingEventArgs e)
    {
        if (e.PropertyName == nameof(LibraryViewModel.Rows) && !_keyboardWasInTable && ManuscriptTable.IsKeyboardFocusWithin)
        {
            _keyboardWasInTable = true;
            _ringShowed = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is StyledElement focused
                && focused.Classes.Contains(":focus-visible");
        }
    }

    private void OnPagePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LibraryViewModel.SortColumn))
        {
            FitColumns();
        }
        else if (e.PropertyName == nameof(LibraryViewModel.Rows))
        {
            FitColumns();
            if (_keyboardWasInTable)
            {
                // After the fill has selected its row again.
                Avalonia.Threading.Dispatcher.UIThread.Post(KeepKeyboardInTable);
            }
        }
    }

    // A fill keeps the keyboard in the table, on the selected manuscript's
    // row, shown, as the grid kept its focus and made that row's cell current
    // again (FillLibraryGrid, Form1.Shell.vb:1815-1817); with no row selected,
    // on the table.
    private void KeepKeyboardInTable()
    {
        if (!_keyboardWasInTable)
        {
            return;
        }

        _keyboardWasInTable = false;
        if (!ManuscriptTable.IsEffectivelyVisible)
        {
            return;
        }

        NavigationMethod method = _ringShowed ? NavigationMethod.Directional : NavigationMethod.Unspecified;
        if (_page is { SelectedRow: { } row } page && page.Rows.Contains(row))
        {
            ManuscriptTable.ScrollIntoView(row);
            if (ManuscriptTable.ContainerFromItem(row) is { } container && !container.IsFocused)
            {
                container.Focus(method);
            }
        }
        else if (!ManuscriptTable.IsKeyboardFocusWithin)
        {
            ManuscriptTable.Focus(method);
        }
    }

    // A visit begins at the table's top, and at its left; after a manuscript
    // was opened from the table, at that manuscript's row. The page host then
    // gives the keyboard back to the control that had it, a row's container
    // that by now shows another manuscript, so the keyboard goes on to the
    // selected row, or to the first one where none is selected (#602).
    private void OnVisitStarted(object? sender, EventArgs e)
    {
        if (ManuscriptTable.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault() is { } scroller)
        {
            scroller.Offset = default;
        }

        Avalonia.Threading.Dispatcher.UIThread.Post(PlaceTheVisit, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    private void PlaceTheVisit()
    {
        if (_page is not { } page || !ManuscriptTable.IsEffectivelyVisible)
        {
            return;
        }

        // Read first: the selection and the scrolling below can reuse the
        // container that has the keyboard.
        bool keyboard = ManuscriptTable.IsKeyboardFocusWithin;
        bool ring = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is StyledElement focused
            && focused.Classes.Contains(":focus-visible");
        if (keyboard && page.SelectedRow is null && page.Rows.Count > 0)
        {
            page.SelectedRow = page.Rows[0];
        }

        if (page.SelectedRow is not { } row)
        {
            return;
        }

        ManuscriptTable.ScrollIntoView(row);
        ManuscriptTable.UpdateLayout();
        if (keyboard && ManuscriptTable.ContainerFromItem(row) is { } container)
        {
            container.Focus(ring ? NavigationMethod.Directional : NavigationMethod.Unspecified);
        }
    }

    // Enter opens the manuscript of the row that has the keyboard, else of the
    // selected one, before the list box takes the key. The arrows select as
    // they move; a screen reader can put the keyboard on a row that is not
    // selected (#602).
    private void OnTableKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || _page is not { } page)
        {
            return;
        }

        var focused = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext as LibraryRowViewModel;
        if (focused is not null && !ReferenceEquals(focused, page.SelectedRow))
        {
            page.SelectedRow = focused;
        }

        if (page.SelectedRow is not null)
        {
            e.Handled = true;
            page.OpenSelectedCommand.Execute(null);
        }
    }

    // A double-click on a row opens its manuscript: the second press of the
    // left button, where the toolkit would raise its double tap.
    private void OnTablePressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount % 2 == 0
            && e.GetCurrentPoint(ManuscriptTable).Properties.IsLeftButtonPressed
            && (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { DataContext: LibraryRowViewModel row }
            && _page is { } page)
        {
            e.Handled = true;
            page.OpenCommand.Execute(row);
        }
    }

    // Tab into a table with no row selected selects the row it lands on.
    private void OnTableGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (e.NavigationMethod == NavigationMethod.Tab
            && ManuscriptTable.SelectedItem is null
            && (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { DataContext: LibraryRowViewModel row })
        {
            ManuscriptTable.SelectedItem = row;
        }
    }

    // Left and Right move along the headings, which Tab enters once.
    private void OnHeadingsKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || e.Key is not (Key.Left or Key.Right))
        {
            return;
        }

        List<Button> buttons = [.. Headings.GetVisualDescendants().OfType<Button>()];
        int at = buttons.FindIndex(button => button.IsFocused);
        if (at < 0)
        {
            return;
        }

        int next = at + (e.Key == Key.Right ? 1 : -1);
        if (next >= 0 && next < buttons.Count)
        {
            buttons[next].Focus(NavigationMethod.Directional);
        }

        e.Handled = true;
    }

    // The text area as today's (:1512): its placeholder and 16 px, at least
    // 260; and around it the box's own padding, border and search glyph.
    private void FitFilter()
    {
        if (!double.IsNaN(LibraryFilter.Width))
        {
            return;
        }

        double text = Math.Max(FilterLeastWidth, Measure(LibraryViewModel.FilterPlaceholderText, FontWeight.Normal, LibraryFilter.FontSize) + 16);
        double glyph = LibraryFilter.InnerLeftContent is Control left ? left.Width + left.Margin.Left + left.Margin.Right : 0;
        Thickness padding = LibraryFilter.Padding;
        Thickness border = LibraryFilter.BorderThickness;
        LibraryFilter.Width = Math.Ceiling(text + glyph + padding.Left + padding.Right + border.Left + border.Right);
    }

    // FitLibraryColumns (:1862-1889): each fitted column as wide as its
    // heading or the widest text its rows show, measured once per distinct
    // text (per length, for a number), in the page's font. The others are
    // told their heading's width and their widest text's, which is looked for
    // among the few longest, so that a large library measures no more. A
    // fill with no row keeps the widths the rows had: a filter that finds
    // nothing moves no heading, and no table that is scrolled sideways.
    private void FitColumns()
    {
        if (_page is not { } page || TopLevel.GetTopLevel(this) is null)
        {
            return;
        }

        var headings = new double[page.Columns.Count];
        var texts = new double[page.Columns.Count];
        int sorted = -1;
        for (int index = 0; index < page.Columns.Count; index++)
        {
            LibraryColumnViewModel heading = page.Columns[index];
            LibraryColumn column = heading.Column;
            headings[index] = Math.Ceiling(Measure(heading.Header, FontWeight.Bold, BodySize()) + CellInset);
            sorted = heading.IsSorted ? index : sorted;
            IEnumerable<string> shown = page.Rows.Select(row => row.Text(column));
            shown = LibraryColumns.IsFitted(column)
                ? shown.DistinctBy(text => column == LibraryColumn.Days ? "#" + text.Length.ToString(CultureInfo.InvariantCulture) : text, StringComparer.Ordinal)
                : shown.OrderByDescending(text => text.Length).Take(LongestMeasured);
            double widest = 0;
            foreach (string text in shown)
            {
                widest = Math.Max(widest, Measure(text, FontWeight.Normal, BodySize()) + CellInset);
            }

            texts[index] = Math.Ceiling(widest);
        }

        if (page.Rows.Count > 0 || _texts.Length != texts.Length)
        {
            _texts = texts;
        }

        ColumnWidths.SetNeeds(headings, _texts, GlyphRoom, sorted);
        _sideways.LeastWidth = ColumnWidths.LeastTotal;
    }

    // The table's text size.
    private double BodySize() =>
        this.TryFindResource("BodyFontSize", ActualThemeVariant, out object? size) && size is double body ? body : FontSize;

    // A text's width in the page's font.
    private double Measure(string text, FontWeight weight, double fontSize)
    {
        _probe.Text = text;
        _probe.FontFamily = FontFamily;
        _probe.FontWeight = weight;
        _probe.FontSize = fontSize;
        _probe.Measure(Size.Infinity);
        return _probe.DesiredSize.Width;
    }
}
