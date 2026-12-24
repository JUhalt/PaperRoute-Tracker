using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Shell;

// A command at the rail's foot (#420, build 5). Settings and Help are plain
// buttons that run their command. The Online button has a menu of its own
// (RailMenus): a press opens it, by a click, Enter, Space or a screen reader,
// and so do a right-click, the menu key and Shift+F10, always this one menu,
// at the button. The menu takes the keyboard on its first item and gives it
// back to the button as it closes; what was chosen runs after that, so a page
// it opens takes the keyboard from the button, as from any rail command.
public sealed class RailCommandButton : Button
{
    public static readonly StyledProperty<IReadOnlyList<RailMenuItemViewModel>?> MenuProperty =
        AvaloniaProperty.Register<RailCommandButton, IReadOnlyList<RailMenuItemViewModel>?>(nameof(Menu));

    private bool _giveKeyboardBack;

    // Enter opened the menu and is still down. Enter acts as it goes down, and
    // a held key repeats: the next signal reached the menu's first item and
    // switched Work Offline.
    private bool _enterIsHeld;

    public RailCommandButton()
    {
        AddHandler(ContextRequestedEvent, OnMenuAsked);

        // The press has opened the menu (Button.OnClick), whose items hold
        // what the button can do: a click that is handled runs no command.
        Click += (_, e) => e.Handled |= Flyout is not null;
    }

    // The items of the button's own menu; none for a button that has no menu.
    public IReadOnlyList<RailMenuItemViewModel>? Menu
    {
        get => GetValue(MenuProperty);
        set => SetValue(MenuProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(Button);

    protected override AutomationPeer OnCreateAutomationPeer() => new RailCommandButtonAutomationPeer(this);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);
        base.OnPropertyChanged(change);
        if (change.Property == MenuProperty)
        {
            Flyout = RailMenus.MenuOf(Menu);
            if (Flyout is MenuFlyout menu)
            {
                menu.Opened += (_, _) => OnMenuOpened(menu);
                menu.Closing += (_, _) => _giveKeyboardBack = KeyboardIsInOrNowhere(menu);
                menu.Closed += (_, _) => OnMenuClosed(menu);
                foreach (MenuItem item in menu.Items.OfType<MenuItem>())
                {
                    item.AddHandler(KeyDownEvent, OnItemKeyDown, RoutingStrategies.Tunnel);
                    item.AddHandler(KeyUpEvent, (_, e) => LetGo(e.Key), RoutingStrategies.Tunnel, handledEventsToo: true);
                }
            }
        }
    }

    // Shift+F10 on every system: the toolkit makes a context request from it
    // on some only, and a keyboard may have no menu key.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (Flyout is not null && !e.Handled && e.Key == Key.F10 && e.KeyModifiers == KeyModifiers.Shift)
        {
            e.Handled = true;
            OpenMenu();
            return;
        }

        if (Flyout is not null && e.Key == Key.Enter)
        {
            if (_enterIsHeld)
            {
                e.Handled = true;
                return;
            }

            _enterIsHeld = true;
        }

        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        LetGo(e.Key);
        base.OnKeyUp(e);
    }

    private void OnItemKeyDown(object? sender, KeyEventArgs e) => e.Handled |= e.Key == Key.Enter && _enterIsHeld;

    private void LetGo(Key key) => _enterIsHeld &= key != Key.Enter;

    // A right-click or the menu key. The menu is not given to the toolkit as
    // the button's context flyout as well: that closes it again where the
    // release of the key that opened it is a context key too.
    private void OnMenuAsked(object? sender, ContextRequestedEventArgs e)
    {
        if (Flyout is not null && !e.Handled)
        {
            e.Handled = true;
            OpenMenu();
        }
    }

    private void OpenMenu()
    {
        if (Flyout is { IsOpen: false } menu && IsEffectivelyEnabled)
        {
            menu.ShowAt(this);
        }
    }

    private void OnMenuOpened(MenuFlyout menu)
    {
        SayMenu(opened: true);
        if (!FocusFirstItem(menu))
        {
            Dispatcher.UIThread.Post(() => FocusFirstItem(menu), DispatcherPriority.Loaded);
        }
    }

    // The keyboard goes back to the button when the menu closed with the
    // keyboard still in it: Esc, a choice, a click outside.
    private void OnMenuClosed(MenuFlyout menu)
    {
        SayMenu(opened: false);
        _enterIsHeld = false;
        bool giveBack = _giveKeyboardBack;
        _giveKeyboardBack = false;
        if (!giveBack)
        {
            return;
        }

        Dispatcher.UIThread.Post(
            () =>
            {
                if (!menu.IsOpen && this.IsAttachedToVisualTree() && IsEffectivelyVisible && KeyboardIsInOrNowhere(menu))
                {
                    Focus(NavigationMethod.Directional);
                }
            },
            DispatcherPriority.Input);
    }

    private static bool FocusFirstItem(MenuFlyout menu) =>
        menu.Items.OfType<MenuItem>().FirstOrDefault(item => item.IsEffectivelyEnabled && item.IsEffectivelyVisible) is { } first
        && first.Focus(NavigationMethod.Directional);

    // The keyboard is on an item of the menu, on the button, on a control no
    // longer shown, or on nothing.
    private bool KeyboardIsInOrNowhere(MenuFlyout menu)
    {
        object? focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        return focused switch
        {
            null => true,
            MenuItem item => menu.Items.Contains(item),
            Visual visual => ReferenceEquals(visual, this) || !visual.IsAttachedToVisualTree() || visual.FindAncestorOfType<MenuFlyoutPresenter>() is not null,
            _ => false,
        };
    }

    private void SayMenu(bool opened) =>
        (ControlAutomationPeer.FromElement(this) as RailCommandButtonAutomationPeer)?.MenuChanged(opened);
}

// The peer of a rail command: a button, and with a menu one that says so
// (UI Automation's expand and collapse, collapsed or expanded; the other
// systems' back ends read the same provider).
public sealed class RailCommandButtonAutomationPeer(RailCommandButton owner) : ButtonAutomationPeer(owner), IExpandCollapseProvider
{
    public ExpandCollapseState ExpandCollapseState => StateOf(Owner.Flyout is { IsOpen: true });

    public bool ShowsMenu => true;

    public void Expand()
    {
        EnsureEnabled();
        if (Owner.Flyout is { IsOpen: false } menu)
        {
            menu.ShowAt(Owner);
        }
    }

    public void Collapse()
    {
        EnsureEnabled();
        Owner.Flyout?.Hide();
    }

    internal void MenuChanged(bool opened) =>
        RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, StateOf(!opened), StateOf(opened));

    protected override string GetClassNameCore() => nameof(Button);

    protected override object? GetProviderCore(Type providerType) =>
        providerType == typeof(IExpandCollapseProvider) && Owner.Flyout is null ? null : base.GetProviderCore(providerType);

    private static ExpandCollapseState StateOf(bool open) => open ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;
}
