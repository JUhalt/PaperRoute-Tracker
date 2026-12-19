using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;

namespace PaperRoute.Desktop.RouteMap;

// The route map card (RouteMapView.axaml). Its numbered key runs in two
// columns from 620 units wide, in one below that, as today's key does.
public partial class RouteMapView : UserControl
{
    public const double TwoColumnsFrom = 620;

    public RouteMapView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => FitKey();
    }

    private void FitKey()
    {
        if (KeyList.GetVisualDescendants().OfType<UniformGrid>().FirstOrDefault() is { } columns)
        {
            columns.Columns = Bounds.Width >= TwoColumnsFrom ? 2 : 1;
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        FitKey();
    }
}
