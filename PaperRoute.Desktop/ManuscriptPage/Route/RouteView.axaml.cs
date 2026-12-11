using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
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
public partial class RouteView : UserControl
{
    public RouteView()
    {
        InitializeComponent();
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
}
