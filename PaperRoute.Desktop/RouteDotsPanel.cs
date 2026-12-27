using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using ManuscriptPipeline.Services;

namespace PaperRoute.Desktop;

// A card's route dots (d1 4.1, row 4): one per submission, oldest first,
// 10 px each and 4 px apart, drawn by their state's class (Ellipse.route-dot,
// Styles/Board.axaml).
//
// The panel keeps the dots it has made. A card view is given card after card
// as a search or a scroll refills its row, and an ItemsControl made every dot
// and its container again each time, about half of what giving a view another
// card took (#634). Here a dot that is there already stays, its class changes
// only when its state does, and one not needed now is hidden for a later card.
public sealed class RouteDotsPanel : StackPanel
{
    public static readonly StyledProperty<IReadOnlyList<RouteDotState>?> DotsProperty =
        AvaloniaProperty.Register<RouteDotsPanel, IReadOnlyList<RouteDotState>?>(nameof(Dots));

    // The state each dot made is drawn in, in the order of Children.
    private readonly List<RouteDotState> _drawn = [];

    public RouteDotsPanel()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 4;
    }

    public IReadOnlyList<RouteDotState>? Dots
    {
        get => GetValue(DotsProperty);
        set => SetValue(DotsProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DotsProperty)
        {
            Draw(Dots ?? []);
        }
    }

    private void Draw(IReadOnlyList<RouteDotState> dots)
    {
        for (int index = 0; index < dots.Count; index++)
        {
            RouteDotState state = dots[index];
            if (index == Children.Count)
            {
                Children.Add(new Ellipse { Classes = { "route-dot", ClassOf(state) } });
                _drawn.Add(state);
                continue;
            }

            Control dot = Children[index];
            if (_drawn[index] != state)
            {
                dot.Classes.Remove(ClassOf(_drawn[index]));
                dot.Classes.Add(ClassOf(state));
                _drawn[index] = state;
            }

            dot.IsVisible = true;
        }

        for (int index = dots.Count; index < Children.Count; index++)
        {
            Children[index].IsVisible = false;
        }
    }

    private static string ClassOf(RouteDotState state) => state switch
    {
        RouteDotState.Accepted => "accepted",
        RouteDotState.Current => "current",
        _ => "closed",
    };
}
