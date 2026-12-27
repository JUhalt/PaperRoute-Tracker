using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.Deadlines;

namespace PaperRoute.Desktop.Deadlines;

// One row of the Deadlines page. The row is the list's stop; its menus hold
// every action of the row (DeadlineList.vb:1034-1070), each off with its
// reason as tooltip and help text while it cannot act: ⋯'s menu below ⋯, and
// the card's at the pointer on a right-click, as the Board's card has them
// (CardView). The menu key (on its release) and Shift+F10 open ⋯'s menu, or
// the card's below the row's right end when the row has no ⋯. An item runs
// once its menu has closed and given the keyboard back to the row. A click
// focuses the row; a double-click runs its first action
// (DeadlineList.vb:883-893).
public partial class DeadlineRowView : UserControl
{
    private static readonly string[] s_kindClasses =
        ["stage-revision", "stage-submitted", "stage-under-review", "stage-published", "stage-draft"];

    private bool _giveKeyboardBack;

    public DeadlineRowView()
    {
        InitializeComponent();
        MoreMenu = (MenuFlyout)More.Flyout!;
        RightClickMenu = (MenuFlyout)Card.ContextFlyout!;
        foreach (MenuFlyout menu in new[] { MoreMenu, RightClickMenu })
        {
            menu.Opening += (_, _) => ShowItems(menu);
            menu.Opened += (_, _) => OnMenuOpened(menu);
            menu.Closing += (_, _) => _giveKeyboardBack = KeyboardIsInOrNowhere(menu);
            menu.Closed += (_, _) => OnMenuClosed(menu);
        }

        AddHandler(KeyDownEvent, OnRowKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnRowKeyUp, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnRowPointerPressed, RoutingStrategies.Bubble);
        DataContextChanged += (_, _) =>
        {
            ShowKind();
            Fill(MoreMenu);
            Fill(RightClickMenu);
        };
    }

    // ⋯'s menu, and the one a right-click opens.
    public MenuFlyout MoreMenu { get; }

    public MenuFlyout RightClickMenu { get; }

    // The menu that is open, if one is.
    public MenuFlyout? OpenMenuFlyout => MoreMenu.IsOpen ? MoreMenu : RightClickMenu.IsOpen ? RightClickMenu : null;

    public DeadlineRowViewModel? Row => DataContext as DeadlineRowViewModel;

    // The keys' menu: ⋯'s below ⋯; on a row with no ⋯, the card's below the
    // row's right end.
    public void OpenMenu()
    {
        if (OpenMenuFlyout is not null)
        {
            return;
        }

        if (More.IsEffectivelyVisible)
        {
            MoreMenu.ShowAt(More);
        }
        else
        {
            RightClickMenu.Placement = PlacementMode.BottomEdgeAlignedRight;
            RightClickMenu.ShowAt(Card);
        }
    }

    private void ShowKind()
    {
        KindBadge.Classes.RemoveAll(s_kindClasses);
        if (Row is { } row)
        {
            KindBadge.Classes.Add(row.KindClass);
        }
    }

    // The row's items, made as the row is: a menu's first showing does not
    // show items added as it opens (seen on Avalonia 12.1.6 headless), so they
    // are there before it. Each opening shows them on or off as they are then.
    private void Fill(MenuFlyout menu)
    {
        menu.Items.Clear();
        if (Row is not { } row)
        {
            return;
        }

        foreach (DeadlineActionViewModel action in row.Actions)
        {
            var item = new MenuItem { Header = action.Text, Tag = action };
            ToolTip.SetShowOnDisabled(item, true);
            Show(item, action);
            AutomationProperties.SetAutomationId(item, action.AutomationId + ".Menu");
            item.Click += (_, _) => Act(action);
            menu.Items.Add(item);
        }
    }

    private static void ShowItems(MenuFlyout menu)
    {
        foreach (MenuItem item in menu.Items.OfType<MenuItem>())
        {
            if (item.Tag is DeadlineActionViewModel action)
            {
                Show(item, action);
            }
        }
    }

    private static void Show(MenuItem item, DeadlineActionViewModel action)
    {
        item.IsEnabled = action.IsEnabled;
        ToolTip.SetTip(item, action.Tip);
        AutomationProperties.SetHelpText(item, action.WhyOff.Length > 0 ? action.WhyOff : null);
    }

    // The action runs once the menu has closed and given the keyboard back.
    private static void Act(DeadlineActionViewModel action) =>
        Dispatcher.UIThread.Post(
            async () =>
            {
                if (action.RunCommand.CanExecute(null))
                {
                    await action.RunCommand.ExecuteAsync(null);
                }
            },
            DispatcherPriority.Background);

    // The menu takes the keyboard on its first item that can act, and
    // follows library work while it is open.
    private void OnMenuOpened(MenuFlyout menu)
    {
        foreach (DeadlineActionViewModel action in Row?.Actions ?? [])
        {
            action.PropertyChanged += OnActionChanged;
        }

        if (!FocusFirstItem(menu))
        {
            Dispatcher.UIThread.Post(() => FocusFirstItem(menu), DispatcherPriority.Loaded);
        }
    }

    private void OnMenuClosed(MenuFlyout menu)
    {
        foreach (DeadlineActionViewModel action in Row?.Actions ?? [])
        {
            action.PropertyChanged -= OnActionChanged;
        }

        RightClickMenu.Placement = PlacementMode.Pointer;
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

    private void OnActionChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        ShowItems(MoreMenu);
        ShowItems(RightClickMenu);
    }

    private static bool FocusFirstItem(MenuFlyout menu) =>
        menu.Items.OfType<MenuItem>().FirstOrDefault(item => item.IsEffectivelyEnabled && item.IsEffectivelyVisible) is { } first
        && first.Focus(NavigationMethod.Directional);

    // The keyboard is on an item of the menu, on the row or ⋯, on a control
    // no longer shown, or on nothing.
    private bool KeyboardIsInOrNowhere(MenuFlyout menu)
    {
        object? focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        return focused switch
        {
            null => true,
            MenuItem item => menu.Items.Contains(item),
            Visual visual => ReferenceEquals(visual, this) || ReferenceEquals(visual, More) || !visual.IsAttachedToVisualTree() || visual.FindAncestorOfType<MenuFlyoutPresenter>() is not null,
            _ => false,
        };
    }

    // The menu key's press is taken, so nothing under the row acts on it;
    // its release opens the menu. Shift+F10 opens it at once. The date
    // choices' own controls keep their keys.
    private void OnRowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || !ReferenceEquals(e.Source, this))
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
            OpenMenu();
        }
    }

    private void OnRowKeyUp(object? sender, KeyEventArgs e)
    {
        if (!e.Handled && ReferenceEquals(e.Source, this) && e.Key == Key.Apps && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            OpenMenu();
        }
    }

    // A press focuses the row; the second press of a double-click runs its
    // first action (DeadlineList.vb:883-893), there rather than on the
    // toolkit's double tap, so that the library save's wait holds it (design
    // W-2). A press on the row's buttons, in its date choices, its reminder's
    // editor or Mark Published is theirs.
    private void OnRowPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (IsInChoices(e.Source) || (e.Source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) is not null)
        {
            return;
        }

        if (!IsFocused)
        {
            Focus(NavigationMethod.Pointer);
        }

        if (e.ClickCount % 2 == 0
            && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
            && Row?.Primary is { } primary
            && primary.RunCommand.CanExecute(null))
        {
            e.Handled = true;
            primary.RunCommand.Execute(null);
        }
    }
    private static bool IsInChoices(object? source) =>
        source is Visual visual
        && (visual.FindAncestorOfType<DeadlinePostponeView>(includeSelf: true) is not null
            || visual.FindAncestorOfType<Reminders.ReminderEditorView>(includeSelf: true) is not null
            || visual.FindAncestorOfType<Reminders.MarkPublishedView>(includeSelf: true) is not null);
}
