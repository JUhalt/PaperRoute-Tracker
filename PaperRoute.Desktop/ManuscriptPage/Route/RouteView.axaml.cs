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
public partial class RouteView : UserControl
{
    public RouteView()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Bubble, handledEventsToo: false);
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
                if (row.OpenCommand.CanExecute(null))
                {
                    row.OpenCommand.Execute(null);
                }

                e.Handled = true;
                return;
            }
        }
    }
}
