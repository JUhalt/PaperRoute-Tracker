using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.ManuscriptPage.Route;

namespace PaperRoute.Desktop.ManuscriptPage.Route;

// The Route section's view (RouteView.axaml), its data context the section
// (ManuscriptSectionViews). Besides its bindings it takes a double-click on
// a waypoint's card as its Open in Manuscript, as today's double-click on a
// route card did (ManuscriptRouteViewForm.vb:913-960): the second press of
// the left button, as the Authors rows take it; one on the card's link is
// the link's.
//
// Opening a waypoint replaces this view with its section's, which takes the
// keyboard from the control that had it and gives it to nothing; the page's
// rule on arrival (design 6) gives it to the shown section's tab instead, as
// today's Route window gave it back to the page when it closed.
//
// The Route Report (REPORT, #433 build 18): its panel is as tall as the
// section's room in the page, so its preview scrolls and its buttons stay in
// sight; when it closes the keyboard is back on the page's More button,
// which opened it, or on the section's tab.
public partial class RouteView : UserControl
{
    // The least height the report's panel is given, in a very short window.
    private const double LeastReportHeight = 320;

    private RouteSection? _section;
    private ScrollViewer? _scroller;
    private IDisposable? _viewport;

    public RouteView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Follow(DataContext as RouteSection);
        AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Bubble, handledEventsToo: false);
        AddHandler(Button.ClickEvent, OnOpenClicked, RoutingStrategies.Bubble, handledEventsToo: false);
    }

    // Enter, Space or a click on Open in Manuscript: opened here, so the
    // keyboard can follow (the button's own command is not run as well).
    private void OnOpenClicked(object? sender, RoutedEventArgs e)
    {
        if (e.Source is Button { Name: "OpenButton", DataContext: WaypointRow row })
        {
            e.Handled = true;
            Open(row);
        }
    }

    // Async void as an event's end: a fault in the move reaches the
    // dispatcher's handler, as the command's would.
    private async void Open(WaypointRow row)
    {
        if (!row.OpenCommand.CanExecute(null))
        {
            return;
        }

        ManuscriptPageView? page = this.FindAncestorOfType<ManuscriptPageView>();
        TopLevel? top = TopLevel.GetTopLevel(this);
        bool hadKeyboard = top?.FocusManager?.GetFocusedElement() is Visual focused && (ReferenceEquals(focused, this) || this.IsVisualAncestorOf(focused));
        await row.OpenCommand.ExecuteAsync(null);
        // Nothing moved (library work runs), or no page holds the view.
        if (page is null || TopLevel.GetTopLevel(this) is not null)
        {
            return;
        }

        if (top?.FocusManager?.GetFocusedElement() is not Visual { IsEffectivelyVisible: true } now || this.IsVisualAncestorOf(now))
        {
            page.UpdateLayout();
            page.SelectedTab()?.Focus(hadKeyboard ? NavigationMethod.Tab : NavigationMethod.Pointer);
        }
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount % 2 != 0
            || e.Source is not Visual source
            || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        for (Visual? at = source; at is not null && !ReferenceEquals(at, this); at = at.GetVisualParent())
        {
            if (at is Button)
            {
                return;
            }

            if (at is Border { DataContext: WaypointRow row } card && card.Classes.Contains("route-card"))
            {
                Open(row);
                e.Handled = true;
                return;
            }
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _scroller = this.FindAncestorOfType<ScrollViewer>();
        _viewport = _scroller?.GetObservable(ScrollViewer.ViewportProperty).Subscribe(new ViewportObserver(this));
        FitReport();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _viewport?.Dispose();
        _viewport = null;
        _scroller = null;
    }

    private void Follow(RouteSection? section)
    {
        if (_section is not null)
        {
            _section.ReportClosing -= OnReportClosing;
            _section.PropertyChanged -= OnSectionChanged;
        }

        _section = section;
        if (_section is not null)
        {
            _section.ReportClosing += OnReportClosing;
            _section.PropertyChanged += OnSectionChanged;
        }

        FitReport();
    }

    private void OnSectionChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RouteSection.HasReport))
        {
            FitReport();
        }
    }

    // The report's panel takes the section's room in the page, from the top.
    private void FitReport()
    {
        if (_section is not { HasReport: true } || _scroller is null)
        {
            ReportHost.ClearValue(HeightProperty);
            return;
        }

        _scroller.Offset = default;
        double room = _scroller.Viewport.Height;
        ReportHost.Height = double.IsFinite(room) && room > LeastReportHeight ? room : LeastReportHeight;
    }

    // The report closes: once it has gone the keyboard goes back to the More
    // button, with its ring when the panel was left by the keyboard.
    private void OnReportClosing(object? sender, EventArgs e)
    {
        NavigationMethod method = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Control from && from.Classes.Contains(":focus-visible")
            ? NavigationMethod.Tab
            : NavigationMethod.Unspecified;
        Dispatcher.UIThread.Post(
            () =>
            {
                if (_section is not { HasReport: false } || this.FindAncestorOfType<ManuscriptPageView>() is not { IsEffectivelyVisible: true } page)
                {
                    return;
                }

                page.UpdateLayout();
                if (page.FindControl<Button>("More") is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } more && more.Focus(method))
                {
                    return;
                }

                page.SelectedTab()?.Focus(method);
            },
            DispatcherPriority.Loaded);
    }

    private sealed class ViewportObserver(RouteView view) : IObserver<Size>
    {
        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }

        public void OnNext(Size value) => view.FitReport();
    }
}
