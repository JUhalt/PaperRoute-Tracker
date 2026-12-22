using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.Insights;

namespace PaperRoute.Desktop.Insights;

// The Insights page's view (#433). Everything it shows is bound to the
// InsightsViewModel; the code here is the view's own: Enter and a
// double-click on a table's row (:496-503, 547-554), a click on a route of
// the Route Map or Enter on the one selected (RouteMapChart.OnMouseClick and
// OnKeyDown), Left and Right along a table's headings, the keyboard on the
// view an action shows, and the page back at its top as each visit begins.
public partial class InsightsView : UserControl
{
    // The tables' and the map's columns (InsightsRowPanel): the name or title
    // shares the width, never under today's least (:463, 516); the figures
    // are as wide as their headings need, two lines at most.
    public const string JournalWidths = "200*,96,84,92,96,84,116,104,104";
    public const string RouteWidths = "220*,112,80*,76,84,96,104,104";
    public const string MapWidths = "260,200*,72";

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
    }

    private void Follow(InsightsViewModel? page)
    {
        if (_page is not null)
        {
            _page.VisitStarted -= OnVisitStarted;
        }

        _page = page;
        if (_page is not null)
        {
            _page.VisitStarted += OnVisitStarted;
        }
    }

    // A visit begins at the top of each view.
    private void OnVisitStarted(object? sender, EventArgs e)
    {
        foreach (Control view in new Control[] { JournalTable, RouteTable, MapView })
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
