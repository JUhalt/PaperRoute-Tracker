using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Shared;
using PaperRoute.Desktop.Shell;
using PaperRoute.ViewModels.Insights;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Insights;

// The Insights page's view (#433). Everything it shows is bound to the
// InsightsViewModel; the code here is the view's own: Enter and a
// double-click on a table's row (:496-503, 547-554), a click on a route of
// the Route Map or Enter on the one selected (RouteMapChart.OnMouseClick and
// OnKeyDown), Left and Right along a table's headings, the keyboard on the
// view an action shows, the page back at its top as each visit begins, and
// the keyboard back on Pipeline Report... when its panel closes. Your
// Citations (CITATIONS, #433 build 18) adds Enter and a double-click on its
// table, and the keyboard's way into Update from OpenAlex and back to the
// button that opened it (IKeyboardReturn while the panel is open).
public partial class InsightsView : UserControl, IKeyboardReturn
{
    // The tables' columns (InsightsRowPanel). The name or title shares the
    // width, never under today's least, and Your Routes' Route shares it too
    // (:463, 516, 518). Every other column is fitted as the grid's AllCells
    // columns were (:467, 470, 517-523): as wide as its heading needs on two
    // lines with no word broken, or as its widest value. The fit is made once
    // the page's font is known (FitColumns); these are where it starts from.
    // Where the window is too narrow for every column the table scrolls
    // sideways, as the Library's does (SidewaysTable).
    public static readonly StyledProperty<string> JournalWidthsProperty =
        AvaloniaProperty.Register<InsightsView, string>(nameof(JournalWidths), "200*,112,92,92,116,92,128,112,104");

    public static readonly StyledProperty<string> RouteWidthsProperty =
        AvaloniaProperty.Register<InsightsView, string>(nameof(RouteWidths), "220*,112,80*,92,92,104,112,104");

    // Your Citations' table (CreateCitationsGrid, Form1.Citations.vb:255-263):
    // the title and the journal share the width as 220 to 110, the title
    // never under 200; the rest are fitted.
    public static readonly StyledProperty<string> CitedWidthsProperty =
        AvaloniaProperty.Register<InsightsView, string>(nameof(CitedWidths), "220*,110*,104,92,128,128,92");

    // The Route Map's columns: the titles, the routes on their scale, the days.
    public const string MapWidths = "260,200*,72";

    // A cell's text sits 6 px in from each side; a heading's too, with its
    // sort glyph and the gap before it (Styles\Insights.axaml).
    private const double CellInset = 12;
    private const double GlyphRoom = 14;

    private readonly TextBlock _probe = new();
    private readonly SidewaysTable _journalsSideways;
    private readonly SidewaysTable _routesSideways;
    private readonly SidewaysTable _citedSideways;
    private InsightsViewModel? _page;

    public InsightsView()
    {
        InitializeComponent();
        MacScreenReader.MarkHeading(PageTitle, MacScreenReader.Applies);
        DataContextChanged += (_, _) => Follow(DataContext as InsightsViewModel);
        JournalTable.AddHandler(KeyDownEvent, OnJournalKeyDown, RoutingStrategies.Tunnel);
        JournalTable.AddHandler(PointerPressedEvent, OnJournalPressed, RoutingStrategies.Tunnel);
        RouteTable.AddHandler(KeyDownEvent, OnRouteKeyDown, RoutingStrategies.Tunnel);
        RouteTable.AddHandler(PointerPressedEvent, OnRoutePressed, RoutingStrategies.Tunnel);
        MapChart.AddHandler(KeyDownEvent, OnMapKeyDown, RoutingStrategies.Tunnel);
        MapChart.AddHandler(PointerReleasedEvent, OnMapReleased, RoutingStrategies.Tunnel);
        JournalHeadings.AddHandler(KeyDownEvent, OnHeadingsKeyDown, RoutingStrategies.Bubble);
        RouteHeadings.AddHandler(KeyDownEvent, OnHeadingsKeyDown, RoutingStrategies.Bubble);
        ShowAll.Click += OnShowAllClick;
        _journalsSideways = new SidewaysTable(JournalTable, JournalHeadings, JournalHeadingScroller);
        _routesSideways = new SidewaysTable(RouteTable, RouteHeadings, RouteHeadingScroller);
        PipelineReport.Click += OnPipelineReportClick; // REPORT (#433)

        // == Your Citations (#433, build 18, CITATIONS) ==
        CitedTable.AddHandler(KeyDownEvent, OnCitedKeyDown, RoutingStrategies.Tunnel);
        CitedTable.AddHandler(PointerPressedEvent, OnCitedPressed, RoutingStrategies.Tunnel);
        CitedHeadings.AddHandler(KeyDownEvent, OnHeadingsKeyDown, RoutingStrategies.Bubble);
        _citedSideways = new SidewaysTable(CitedTable, CitedHeadings, CitedHeadingScroller);
        CitationsStageHost.AddHandler(KeyDownEvent, OnStageKeyDown, RoutingStrategies.Tunnel);
    }

    public string CitedWidths
    {
        get => GetValue(CitedWidthsProperty);
        set => SetValue(CitedWidthsProperty, value);
    }

    // While Update from OpenAlex is open on the view shown, the keyboard
    // belongs where its step names (IKeyboardReturn).
    public Control? KeyboardPlace => _page is { IsCitationsStageShown: true } ? StagePanel.KeyboardPlace : null;

    public string JournalWidths
    {
        get => GetValue(JournalWidthsProperty);
        set => SetValue(JournalWidthsProperty, value);
    }

    public string RouteWidths
    {
        get => GetValue(RouteWidthsProperty);
        set => SetValue(RouteWidthsProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        FitColumns();
    }

    // The fitted columns' widths in the page's font: the same on every
    // system the font is, and right where it is not.
    private void FitColumns()
    {
        string[] none = [];
        string[] dates = [InsightsWords.Date(new DateTime(2028, 12, 28))];
        string[] stages = [.. InsightsTables.StageNames];

        IReadOnlyList<string> journals = InsightsTables.JournalHeaders;
        var journalWidths = new List<string>();
        for (int index = 0; index < journals.Count; index++)
        {
            journalWidths.Add(index == 0 ? "200*" : Fitted(journals[index], index == journals.Count - 1 ? dates : none));
        }

        IReadOnlyList<string> routes = InsightsTables.RouteHeaders;
        var routeWidths = new List<string>();
        for (int index = 0; index < routes.Count; index++)
        {
            routeWidths.Add(index == 0 ? "220*"
                : index == 2 ? "80*"
                : Fitted(routes[index], index == 1 ? stages : index == routes.Count - 1 ? dates : none));
        }

        // Your Citations: FWCI and Percentile as wide as the core's widest texts.
        IReadOnlyList<string> cited = InsightsTables.CitationHeaders;
        string[] fwci = ["Not available", 0.ToString("N2", CultureInfo.CurrentCulture) + " (provisional)"];
        string[] percentile = ["Not available", "100th (top 10%)"];
        var citedWidths = new List<string>();
        for (int index = 0; index < cited.Count; index++)
        {
            citedWidths.Add(index == 0 ? "220*"
                : index == 1 ? "110*"
                : Fitted(cited[index], index == 2 ? dates : index == 4 ? fwci : index == 5 ? percentile : none));
        }

        SetCurrentValue(JournalWidthsProperty, string.Join(",", journalWidths));
        SetCurrentValue(RouteWidthsProperty, string.Join(",", routeWidths));
        SetCurrentValue(CitedWidthsProperty, string.Join(",", citedWidths));
        _journalsSideways.LeastWidth = InsightsRowPanel.LeastWidth(JournalWidths);
        _routesSideways.LeastWidth = InsightsRowPanel.LeastWidth(RouteWidths);
        _citedSideways.LeastWidth = InsightsRowPanel.LeastWidth(CitedWidths);
    }

    // A fitted column: its heading with its glyph, or its widest value.
    private string Fitted(string header, string[] values)
    {
        double width = HeadingWidth(header) + CellInset + GlyphRoom;
        foreach (string value in values)
        {
            width = Math.Max(width, Measure(value, FontWeight.Normal) + CellInset);
        }

        return (Math.Ceiling(width) + 1).ToString(CultureInfo.InvariantCulture);
    }

    // The least width a heading's words need on two lines, no word broken.
    private double HeadingWidth(string header)
    {
        string[] words = header.Split(' ');
        double best = Measure(header, FontWeight.Bold);
        for (int cut = 1; cut < words.Length; cut++)
        {
            double first = Measure(string.Join(' ', words, 0, cut), FontWeight.Bold);
            double second = Measure(string.Join(' ', words, cut, words.Length - cut), FontWeight.Bold);
            best = Math.Min(best, Math.Max(first, second));
        }

        return best;
    }

    // A text's width in the page's font, at the tables' size.
    private double Measure(string text, FontWeight weight)
    {
        _probe.Text = text;
        _probe.FontFamily = FontFamily;
        _probe.FontWeight = weight;
        _probe.FontSize = this.TryFindResource("BodyFontSize", ActualThemeVariant, out object? size) && size is double body ? body : FontSize;
        _probe.Measure(Size.Infinity);
        return _probe.DesiredSize.Width;
    }

    private void Follow(InsightsViewModel? page)
    {
        if (_page is not null)
        {
            _page.VisitStarted -= OnVisitStarted;
            _page.ReportClosing -= OnReportClosing; // REPORT (#433)
            _page.Stage.PropertyChanged -= OnStageChanged; // CITATIONS (#433 build 18)
            _page.UpdateClosed -= OnUpdateClosed;
        }

        _page = page;
        if (_page is not null)
        {
            _page.VisitStarted += OnVisitStarted;
            _page.ReportClosing += OnReportClosing; // REPORT (#433)
            _page.Stage.PropertyChanged += OnStageChanged; // CITATIONS (#433 build 18)
            _page.UpdateClosed += OnUpdateClosed;
            _page.CopyText = text => WindowClipboard.CopyAsync(this, text); // INSIGHTSCOPY (#433 build 18)
        }

        BindCopy(WindowClipboard.CopyKeys);
    }

    // The system's copy keys copy the selected row of the table the keyboard
    // is in, as they do in the Library's (INSIGHTSCOPY, #433 build 18). The
    // tests give a Mac's key on any system.
    public void BindCopy(IEnumerable<KeyGesture> gestures)
    {
        KeyGesture[] keys = [.. gestures];
        WindowClipboard.BindCopy(JournalTable, keys, _page?.CopyRowCommand, _page?.Journals);
        WindowClipboard.BindCopy(RouteTable, keys, _page?.CopyRowCommand, _page?.Routes);
        WindowClipboard.BindCopy(CitedTable, keys, _page?.CopyRowCommand, _page?.Cited);
    }

    // == Your Citations (#433, build 18, CITATIONS) ==
    // Update from OpenAlex opened: the keyboard goes into its panel, as it
    // went into today's window.
    private void OnStageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StageSlot.Panel) && _page?.Stage.Panel is not null)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (_page is { IsCitationsStageShown: true })
                {
                    CitationsStageHost.Offset = default;
                    StagePanel.TakeTheKeyboard();
                }
            });
        }
    }

    // The panel closed: the keyboard is back on the button that opened it,
    // as it was when today's window closed. A panel closed while another
    // view or page shows is out of sight, and the keyboard stays where it is.
    private void OnUpdateClosed(object? sender, StageSlotClosedEventArgs e) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (!IsEffectivelyVisible || _page is not { IsCitationsCardShown: true })
            {
                return;
            }

            Button? opener = new[] { UpdateCitations, OpenAuthors }
                .FirstOrDefault(button => AutomationProperties.GetAutomationId(button) == e.OpenedBy && button.IsEffectivelyVisible);
            if (opener is { IsEffectivelyEnabled: true })
            {
                opener.BringIntoView();
                opener.Focus(NavigationMethod.Tab);
            }
            else
            {
                ViewTabs.ContainerFromIndex(InsightsViewModel.CitationsIndex)?.Focus(NavigationMethod.Tab);
            }
        });

    // Enter on the option's box presses Look Up, the window's default
    // button today (a check box here would take Enter as a click on itself).
    private void OnStageKeyDown(object? sender, KeyEventArgs e)
    {
        if (IsPlainEnter(e)
            && e.Source is CheckBox box
            && AutomationProperties.GetAutomationId(box) == "Insights.Citations.IncludeLinked"
            && _page?.Stage.Panel is { Step: StageStep.Input } panel
            && panel.RunCommand.CanExecute(null))
        {
            e.Handled = true;
            panel.RunCommand.Execute(null);
        }
    }

    // Enter on Your Citations' table opens the selected manuscript (:314-320).
    private void OnCitedKeyDown(object? sender, KeyEventArgs e)
    {
        if (IsPlainEnter(e) && _page is { } page && page.Cited.SelectedRow is not null)
        {
            e.Handled = true;
            page.OpenSelectedCitedManuscriptCommand.Execute(null);
        }
    }

    private void OnCitedPressed(object? sender, PointerPressedEventArgs e)
    {
        if (RowDoubleClicked(CitedTable, e) is InsightsCitationRow row && _page is { } page)
        {
            e.Handled = true;
            page.OpenCitedManuscriptCommand.Execute(row);
        }
    }

    // Pipeline Report... was pressed (REPORT, #433 build 18): the panel it
    // opens hides the button, so whether the keyboard pressed it is told to
    // the panel now (Click comes before the command), and the keyboard shows
    // its ring in the panel exactly when it did on the button.
    private void OnPipelineReportClick(object? sender, RoutedEventArgs e) =>
        ReportView.OpenedBy = PipelineReport.Classes.Contains(":focus-visible") ? NavigationMethod.Tab : NavigationMethod.Unspecified;

    // The Pipeline Report's panel closes: once it has gone the keyboard is
    // back on the button that opened it, as it was when today's window
    // closed, with its ring when the panel was left by the keyboard.
    private void OnReportClosing(object? sender, EventArgs e)
    {
        NavigationMethod method = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Control from && from.Classes.Contains(":focus-visible")
            ? NavigationMethod.Tab
            : NavigationMethod.Unspecified;
        Dispatcher.UIThread.Post(
            () =>
            {
                if (_page is { HasReport: false } && PipelineReport.IsEffectivelyVisible)
                {
                    PipelineReport.Focus(method);
                }
            },
            DispatcherPriority.Loaded);
    }

    // A visit begins at the top of each view.
    private void OnVisitStarted(object? sender, EventArgs e)
    {
        foreach (Control view in new Control[] { JournalTable, RouteTable, MapView, CitationsView })
        {
            ScrollViewer? scroller = view as ScrollViewer ?? view.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
            if (scroller is not null)
            {
                scroller.Offset = default;
            }
        }
    }

    // Enter on Your Journals shows the selected journal's manuscripts.
    private void OnJournalKeyDown(object? sender, KeyEventArgs e)
    {
        if (IsPlainEnter(e) && _page is { } page && page.Journals.SelectedRow is not null)
        {
            e.Handled = true;
            page.ChooseSelectedJournalCommand.Execute(null);
            KeyboardToTheViewShown(NavigationMethod.Directional);
        }
    }

    // Show all hides its own line, so the keyboard goes on to the view it
    // filled. The click is heard before the command runs.
    private void OnShowAllClick(object? sender, RoutedEventArgs e) =>
        KeyboardToTheViewShown(ShowAll.Classes.Contains(":focus-visible") ? NavigationMethod.Directional : NavigationMethod.Unspecified);

    // The keyboard follows what an action shows, as it went to the grid
    // today's page makes anew: to the selected row of the table shown, or the
    // selected route, or, with nothing listed, to the view's tab.
    private void KeyboardToTheViewShown(NavigationMethod method) =>
        Dispatcher.UIThread.Post(
            () =>
            {
                if (_page is not { } page || !IsEffectivelyVisible)
                {
                    return;
                }

                ListBox list = JournalTable;
                object? row = page.Journals.SelectedRow;
                if (page.IsMapView)
                {
                    list = MapChart;
                    row = page.SelectedMapRow;
                }
                else if (page.IsRoutesView)
                {
                    list = RouteTable;
                    row = page.Routes.SelectedRow;
                }

                if (row is not null && list.IsEffectivelyVisible)
                {
                    list.UpdateLayout();
                    list.ScrollIntoView(row);
                    if (list.ContainerFromItem(row) is { } container && container.Focus(method))
                    {
                        return;
                    }
                }

                ViewTabs.ContainerFromIndex(page.SelectedViewIndex)?.Focus(method);
            },
            DispatcherPriority.Loaded);

    // A double-click on a journal: the second press of the left button.
    private void OnJournalPressed(object? sender, PointerPressedEventArgs e)
    {
        if (RowDoubleClicked(JournalTable, e) is InsightsJournalRow row && _page is { } page)
        {
            e.Handled = true;
            page.ChooseJournalCommand.Execute(row);
            KeyboardToTheViewShown(NavigationMethod.Unspecified);
        }
    }

    // Enter on Your Routes opens the selected manuscript.
    private void OnRouteKeyDown(object? sender, KeyEventArgs e)
    {
        if (IsPlainEnter(e) && _page is { } page && page.Routes.SelectedRow is not null)
        {
            e.Handled = true;
            page.OpenSelectedManuscriptCommand.Execute(null);
        }
    }

    private void OnRoutePressed(object? sender, PointerPressedEventArgs e)
    {
        if (RowDoubleClicked(RouteTable, e) is InsightsRouteRow row && _page is { } page)
        {
            e.Handled = true;
            page.OpenManuscriptCommand.Execute(row);
        }
    }

    // Enter on the Route Map opens the selected route's map.
    private void OnMapKeyDown(object? sender, KeyEventArgs e)
    {
        if (IsPlainEnter(e) && _page is { } page && page.SelectedMapRow is not null)
        {
            e.Handled = true;
            page.OpenSelectedRouteCommand.Execute(null);
        }
    }

    // A click on a route selects it and opens its map (OnMouseClick).
    private void OnMapReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Left
            && (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { DataContext: InsightsMapRow row }
            && _page is { } page)
        {
            page.SelectedMapRow = row;
            page.OpenRouteCommand.Execute(row);
        }
    }

    // Left and Right move along a table's headings, which Tab enters once.
    private void OnHeadingsKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || e.Key is not (Key.Left or Key.Right) || sender is not ItemsControl headings)
        {
            return;
        }

        List<Button> buttons = [.. headings.GetVisualDescendants().OfType<Button>()];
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

    private static bool IsPlainEnter(KeyEventArgs e) => e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None;

    private static InsightsRow? RowDoubleClicked(ListBox table, PointerPressedEventArgs e) =>
        e.ClickCount % 2 == 0 && e.GetCurrentPoint(table).Properties.IsLeftButtonPressed
            ? (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext as InsightsRow
            : null;
}
