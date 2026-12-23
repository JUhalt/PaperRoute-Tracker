using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Help;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Help;

namespace PaperRoute.Desktop;

// The Help panel in the main window (#435, build 20, HELP). Its view is made
// the first time Help opens, so a start-up that never opens it makes nothing.
//
// Where there is room it stands beside the page, at the window's right, and
// the page keeps at least the width it has in the window at its least size
// with the rail open, which every page is built to be used at. Where there is
// not (the least size itself), it lies over the right of the page instead, so
// the page is not squeezed, and the page is one step away: a click on it, or
// the keyboard going to it, puts the panel away, so the keyboard is never on
// a control under the panel. The rail and the notice strip stay clear of it.
//
// Opening moves the keyboard into the panel; closing gives it back to the
// control that had it last outside the panel, if the keyboard is still in the
// panel then. The page is asked nothing and told nothing.
public partial class MainWindow
{
    // The panel's width beside the page, least and most.
    public const double HelpLeastWidth = 320;
    public const double HelpMostWidth = 400;

    // The rail open (Styles\Rail.axaml), and with it the page's width in the
    // window at its least (MainWindow.axaml, MinWidth 960).
    private const double RailWidth = 208;
    private const double WindowLeastWidth = 960;

    public const double PageLeastWidth = WindowLeastWidth - RailWidth;

    private HelpPanelView? _helpView;
    private HelpPanelViewModel? _helpFollowed;

    // The control outside the panel that had the keyboard last.
    private IInputElement? _outsideHelp;

    // Whether the panel lies over the page.
    private bool _helpOverThePage;

    // The panel as shown, or null while it is closed: for the tests.
    public HelpPanelView? HelpView => _helpView is { IsVisible: true } view ? view : null;

    private void FollowHelp(ShellViewModel? shell)
    {
        if (_helpFollowed is not null)
        {
            _helpFollowed.PropertyChanged -= OnHelpChanged;
        }

        _helpFollowed = shell?.Help;
        if (_helpFollowed is not null)
        {
            _helpFollowed.PropertyChanged += OnHelpChanged;
        }
    }

    private void WatchForHelp()
    {
        AddHandler(GotFocusEvent, OnFocusWhileHelpShows, handledEventsToo: true);
        AddHandler(PointerPressedEvent, OnPressWhileHelpShows, RoutingStrategies.Tunnel);
        SizeChanged += (_, _) => PlaceHelpAgain();
        Rail.SizeChanged += (_, _) => PlaceHelpAgain();
    }

    private void OnHelpChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HelpPanelViewModel.IsOpen) && _helpFollowed is { } help)
        {
            if (help.IsOpen)
            {
                OpenHelp(help);
            }
            else
            {
                CloseHelp();
            }
        }
    }

    private void OpenHelp(HelpPanelViewModel help)
    {
        IInputElement? focused = FocusManager?.GetFocusedElement();
        _outsideHelp = focused;
        if (_helpView is null)
        {
            _helpView = new HelpPanelView();
            Grid.SetRow(_helpView, 1);
            KeyboardNavigation.SetTabNavigation(_helpView, KeyboardNavigationMode.Local);
            KeyboardNavigation.SetTabIndex(_helpView, 1);
            _helpView.IsVisible = false;
            ((Grid)PageHost.Parent!).Children.Add(_helpView);
        }

        _helpView.UseKeys((DataContext as ShellViewModel)?.ShortcutNames.Style ?? ViewModels.Keys.KeyStyle.Pc);
        _helpView.DataContext = help;
        _helpView.IsVisible = true;
        PlaceHelp();
        _helpView.ShowArrival(ShowsFocus(focused));
    }

    // The keyboard moves before the panel is hidden: Avalonia would give it to
    // nothing (PageHost.ShowThePage).
    private void CloseHelp()
    {
        if (_helpView is not { } view)
        {
            return;
        }

        IInputElement? focused = FocusManager?.GetFocusedElement();
        if (Holds(view, focused))
        {
            IInputElement? back = _outsideHelp is { Focusable: true, IsEffectivelyEnabled: true, IsEffectivelyVisible: true } && ReferenceEquals(GetTopLevel(_outsideHelp as Visual), this)
                ? _outsideHelp
                : NoticeStrip.NoStopLeft?.Invoke();
            back?.Focus(ShowsFocus(focused) ? NavigationMethod.Tab : NavigationMethod.Unspecified);
        }

        _outsideHelp = null;
        view.IsVisible = false;
        view.DataContext = null;
    }

    // Beside the page or over it, for the window's width now.
    private void PlaceHelp()
    {
        if (_helpView is not { IsVisible: true } view)
        {
            return;
        }

        double room = ClientSize.Width - Rail.Bounds.Width;
        double spare = room - PageLeastWidth;
        bool over = spare < HelpLeastWidth;
        view.Width = over ? Math.Min(HelpMostWidth, Math.Max(0, room)) : Math.Min(HelpMostWidth, spare);
        Grid.SetColumn(view, over ? 1 : 2);
        view.HorizontalAlignment = over ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
        view.Classes.Set("over", over);
        _helpOverThePage = over;
    }

    // The window or the rail has another width. With the keyboard in the page,
    // a panel that now lies over it would cover the control the person is on,
    // so it closes.
    private void PlaceHelpAgain()
    {
        PlaceHelp();
        PutAwayFor(FocusManager?.GetFocusedElement());
    }

    private void OnFocusWhileHelpShows(object? sender, RoutedEventArgs e)
    {
        if (_helpView is not { IsVisible: true } view || e.Source is not IInputElement focused || Holds(view, focused))
        {
            return;
        }

        _outsideHelp = focused;
        PutAwayFor(focused);
    }

    private void OnPressWhileHelpShows(object? sender, PointerPressedEventArgs e) => PutAwayFor(e.Source);

    private void PutAwayFor(object? source)
    {
        if (_helpOverThePage && HelpView is not null && Holds(PageHost, source))
        {
            _helpFollowed?.Close();
        }
    }

    private static bool Holds(Visual part, object? element) =>
        element is Visual visual && (ReferenceEquals(part, visual) || part.IsVisualAncestorOf(visual));

    private static bool ShowsFocus(IInputElement? focused) =>
        focused is StyledElement element && element.Classes.Contains(":focus-visible");
}
