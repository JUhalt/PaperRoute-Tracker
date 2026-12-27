using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.Board;

namespace PaperRoute.Desktop;

// One card on a shelf (d1 4.1). Its data context is a CardViewModel. The code
// here is the view's own:
// - a left click anywhere on the card opens it, except on a button, a link or
//   the tag strip, which have their own actions (Form1.vb:3352-3357, 3437-3443);
// - Space on the title opens it only bare: with Alt, Ctrl or Shift held it
//   does nothing (Form1.vb:3364-3372);
// - the stage pill's style class follows the stage;
// - the ⋯ menu and the right-click menu are filled each time they open, from
//   the card's menu items, each on or off with its reason as it is then, and
//   an item runs its action once its menu has closed; the menu key and
//   Shift+F10 anywhere on the card open ⋯'s menu below ⋯; an open menu takes
//   the keyboard, and gives it back to the control that had it when it closes
//   (board design BD1, #442).
public partial class CardView : UserControl
{
    private bool _pressed;

    // The control that had the keyboard as a menu opened, and whether the
    // keyboard was still in the menu (or nowhere) as it closed (BD1).
    private IInputElement? _menuOpener;
    private bool _giveKeyboardBack;

    public CardView()
    {
        MadeCount++;
        InitializeComponent();

        Card.AddHandler(PointerPressedEvent, OnCardPressed);
        Card.AddHandler(PointerReleasedEvent, OnCardReleased);
        Title.AddHandler(KeyDownEvent, OnTitleKeyDown, RoutingStrategies.Tunnel);
        MoreMenu = (MenuFlyout)More.Flyout!;
        RightClickMenu = (MenuFlyout)Card.ContextFlyout!;
        MoreMenu.Opening += (_, _) => Fill(MoreMenu);
        RightClickMenu.Opening += (_, _) => Fill(RightClickMenu);
        WatchMenu(MoreMenu);
        WatchMenu(RightClickMenu);
        CardHost.AddHandler(KeyDownEvent, OnHostKeyDown, RoutingStrategies.Tunnel);
        CardHost.AddHandler(KeyUpEvent, OnHostKeyUp, RoutingStrategies.Tunnel);
    }

    // How many card views this process has made (on the interface thread),
    // so a test or a measurement can tell how many a change made (d1 4.4).
    public static int MadeCount { get; private set; }

    // The flyout ⋯ opens, and the one a right-click opens.
    public MenuFlyout MoreMenu { get; }

    public MenuFlyout RightClickMenu { get; }

    protected override AutomationPeer OnCreateAutomationPeer() => new CardViewAutomationPeer(this);

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        StagePill.Classes.RemoveAll(StagePill.Classes.Where(name => name.StartsWith("stage-", StringComparison.Ordinal)).ToList());
        if (DataContext is CardViewModel card)
        {
            StagePill.Classes.Add(card.StageClass);
        }

        MoreMenu.Items.Clear();
        RightClickMenu.Items.Clear();
        FilingCardChanged();
    }

    private void OnCardPressed(object? sender, PointerPressedEventArgs e) =>
        _pressed = e.GetCurrentPoint(Card).Properties.IsLeftButtonPressed && !FromOwnAction(e.Source);

    private void OnCardReleased(object? sender, PointerReleasedEventArgs e)
    {
        bool click = _pressed
            && e.InitialPressMouseButton == MouseButton.Left
            && !FromOwnAction(e.Source)
            && new Rect(Card.Bounds.Size).Contains(e.GetPosition(Card));
        _pressed = false;
        if (click && DataContext is CardViewModel card && card.OpenCommand.CanExecute(null))
        {
            e.Handled = true;
            card.OpenCommand.Execute(null);
        }
    }

    // A press on a button (the title, ⋯, View route) or on the tag strip is
    // theirs, not the card's.
    private bool FromOwnAction(object? source)
    {
        for (Visual? visual = source as Visual; visual is not null && !ReferenceEquals(visual, Card); visual = visual.GetVisualParent())
        {
            if (visual is Button or TagStripPanel || ReferenceEquals(visual, FilingHost))
            {
                return true;
            }
        }

        return false;
    }

    // A Button clicks on Space whatever modifier is held; today's title opens
    // on bare Space only, so a modified Space stops here.
    private void OnTitleKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && e.KeyModifiers != KeyModifiers.None)
        {
            e.Handled = true;
        }
    }

    // The items as they are now (CardViewModel.CanAct, OffReason), built
    // each time the menu opens, so an item's state and reason are current.
    private void Fill(MenuFlyout flyout)
    {
        flyout.Items.Clear();
        if (DataContext is not CardViewModel card)
        {
            return;
        }

        foreach (CardMenuItemViewModel item in card.MenuItems)
        {
            if (item.IsSeparator || item.Action is not { } action)
            {
                flyout.Items.Add(new Separator());
                continue;
            }

            var menuItem = new MenuItem { Header = item.Header, Tag = action };
            Show(menuItem, card, action);
            ToolTip.SetShowOnDisabled(menuItem, true);
            if (item.IsDanger)
            {
                menuItem.Classes.Add("danger");
            }

            menuItem.Click += (_, _) => Act(card, action);
            flyout.Items.Add(menuItem);
        }
    }

    // An item on, or off with its reason as tooltip and help text.
    private static void Show(MenuItem menuItem, CardViewModel card, CardAction action)
    {
        string reason = card.OffReason(action);
        menuItem.IsEnabled = reason.Length == 0;
        ToolTip.SetTip(menuItem, reason.Length == 0 ? null : reason);
        AutomationProperties.SetHelpText(menuItem, reason.Length == 0 ? null : reason);
    }

    // The action runs once the menu has closed and given the keyboard back,
    // so a page it opens or a window it shows takes the keyboard from there.
    // The action is awaited, so a fault in it reaches the dispatcher (and the
    // app's error report) as a command's does, instead of being dropped.
    private static void Act(CardViewModel card, CardAction action) =>
        Dispatcher.UIThread.Post(async () => await card.ActAsync(action), DispatcherPriority.Background);

    private void WatchMenu(MenuFlyout menu)
    {
        menu.Opening += (_, _) => _menuOpener = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        menu.Opened += (_, _) => OnMenuOpened(menu);
        menu.Closing += (_, _) => _giveKeyboardBack = KeyboardIsInOrNowhere(menu);
        menu.Closed += (_, _) => OnMenuClosed(menu);
    }

    // The menu takes the keyboard on its first item that can act (#442: it
    // took none), and follows the card's state while it is open.
    private void OnMenuOpened(MenuFlyout menu)
    {
        if (DataContext is CardViewModel card)
        {
            card.ActionsChanged += OnActionsChanged;
        }

        if (!FocusFirstItem(menu))
        {
            Dispatcher.UIThread.Post(() => FocusFirstItem(menu), DispatcherPriority.Loaded);
        }
    }

    // The keyboard goes back to the control that had it as the menu opened,
    // when the menu closed with the keyboard still in it (Esc, a choice, a
    // click outside), and only while that control is still shown: a page
    // switch that closed the menu keeps the keyboard where the page host put it.
    private void OnMenuClosed(MenuFlyout menu)
    {
        if (DataContext is CardViewModel card)
        {
            card.ActionsChanged -= OnActionsChanged;
        }

        IInputElement? opener = _menuOpener;
        bool giveBack = _giveKeyboardBack;
        _menuOpener = null;
        _giveKeyboardBack = false;
        if (!giveBack || opener is not Control control)
        {
            return;
        }

        Dispatcher.UIThread.Post(
            () =>
            {
                if (!menu.IsOpen && control.IsAttachedToVisualTree() && control.IsEffectivelyVisible && KeyboardIsInOrNowhere(menu))
                {
                    control.Focus(NavigationMethod.Directional);
                }
            },
            DispatcherPriority.Input);
    }

    // Library work began or ended while the menu was open: its items again.
    private void OnActionsChanged(object? sender, EventArgs e)
    {
        if (DataContext is not CardViewModel card)
        {
            return;
        }

        foreach (MenuFlyout menu in new[] { MoreMenu, RightClickMenu })
        {
            foreach (MenuItem item in menu.Items.OfType<MenuItem>())
            {
                if (item.Tag is CardAction action)
                {
                    Show(item, card, action);
                }
            }
        }
    }

    private static bool FocusFirstItem(MenuFlyout menu) =>
        menu.Items.OfType<MenuItem>().FirstOrDefault(item => item.IsEffectivelyEnabled && item.IsEffectivelyVisible) is { } first
        && first.Focus(NavigationMethod.Directional);

    // The keyboard is on an item of this menu, on a control no longer shown,
    // or on nothing.
    private bool KeyboardIsInOrNowhere(MenuFlyout menu)
    {
        object? focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        return focused switch
        {
            null => true,
            MenuItem item => menu.Items.Contains(item),
            Visual visual => !visual.IsAttachedToVisualTree() || visual.FindAncestorOfType<MenuFlyoutPresenter>() is not null,
            _ => false,
        };
    }

    // The menu key (on its release, before Avalonia raises the context
    // request from it) and Shift+F10, anywhere on the card, open ⋯'s menu
    // below ⋯, as a key has no pointer to place the right-click menu at
    // (board design 3.1 row 2, 3.2 row 5). The menu key's press is taken too,
    // so nothing under the card acts on it. A text box keeps its own menu.
    private void OnHostKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.Source is TextBox || IsInFilingPanel(e.Source))
        {
            return;
        }

        if (e.Key == Key.Apps && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
        }
        else if (e.Key == Key.F10 && e.KeyModifiers == KeyModifiers.Shift)
        {
            e.Handled = true;
            OpenMoreMenu();
        }
    }

    private void OnHostKeyUp(object? sender, KeyEventArgs e)
    {
        if (!e.Handled && e.Source is not TextBox && !IsInFilingPanel(e.Source) && e.Key == Key.Apps && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            OpenMoreMenu();
        }
    }

    // ⋯'s menu below ⋯; the right-click menu closes first.
    public void OpenMoreMenu()
    {
        if (RightClickMenu.IsOpen)
        {
            RightClickMenu.Hide();
        }

        if (!MoreMenu.IsOpen)
        {
            MoreMenu.ShowAt(More);
        }
    }
}
