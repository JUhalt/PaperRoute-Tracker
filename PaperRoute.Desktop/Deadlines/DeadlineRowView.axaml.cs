using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.Deadlines;

namespace PaperRoute.Desktop.Deadlines;

// One row of the Deadlines page. The row is the list's stop; its menu holds
// every action of the row (DeadlineList.vb:1034-1070), each off with its
// reason as tooltip and help text while it cannot act. ⋯ opens it below ⋯;
// a right-click at the pointer; the menu key (on its release) and Shift+F10
// below ⋯, or at the row when it has no ⋯. An item runs once the menu has
// closed and given the keyboard back to the row, as the Board's card menus
// do (CardView). A click focuses the row; a double-click runs its first
// action (DeadlineList.vb:883-893).
public partial class DeadlineRowView : UserControl
{
    private static readonly string[] s_kindClasses =
        ["stage-revision", "stage-submitted", "stage-under-review", "stage-published", "stage-draft"];

    private bool _giveKeyboardBack;

    public DeadlineRowView()
    {
        InitializeComponent();
        Menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        Menu.Opening += (_, _) => Fill();
        Menu.Opened += (_, _) => OnMenuOpened();
        Menu.Closing += (_, _) => _giveKeyboardBack = KeyboardIsInOrNowhere();
        Menu.Closed += (_, _) => OnMenuClosed();
        More.Click += (_, e) =>
        {
            e.Handled = true;
            OpenMenu(fromKeyboard: false);
        };
        AddHandler(KeyDownEvent, OnRowKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnRowKeyUp, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnRowPointerPressed, RoutingStrategies.Bubble, handledEventsToo: true);
        ContextRequested += OnContextRequested;
        DoubleTapped += OnDoubleTapped;
        DataContextChanged += (_, _) => ShowKind();
    }

    // The row's menu: every action.
    public MenuFlyout Menu { get; }

    public DeadlineRowViewModel? Row => DataContext as DeadlineRowViewModel;

    // The menu, below ⋯ when the row has it, else at the row.
    public void OpenMenu(bool fromKeyboard)
    {
        if (Menu.IsOpen)
        {
            return;
        }

        Menu.Placement = PlacementMode.BottomEdgeAlignedRight;
        Menu.ShowAt(More.IsEffectivelyVisible ? More : (Control)Card, showAtPointer: !fromKeyboard && !More.IsEffectivelyVisible);
    }

    private void ShowKind()
    {
        KindBadge.Classes.RemoveAll(s_kindClasses);
        if (Row is { } row)
        {
            KindBadge.Classes.Add(row.KindClass);
        }
    }

    private void Fill()
    {
        Menu.Items.Clear();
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
            Menu.Items.Add(item);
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
    private void OnMenuOpened()
    {
        foreach (DeadlineActionViewModel action in Row?.Actions ?? [])
        {
            action.PropertyChanged += OnActionChanged;
        }

        if (!FocusFirstItem())
        {
            Dispatcher.UIThread.Post(() => FocusFirstItem(), DispatcherPriority.Loaded);
        }
    }

    private void OnMenuClosed()
    {
        foreach (DeadlineActionViewModel action in Row?.Actions ?? [])
        {
            action.PropertyChanged -= OnActionChanged;
        }

        bool giveBack = _giveKeyboardBack;
        _giveKeyboardBack = false;
        if (!giveBack)
        {
            return;
        }

        Dispatcher.UIThread.Post(
            () =>
            {
                if (!Menu.IsOpen && this.IsAttachedToVisualTree() && IsEffectivelyVisible && KeyboardIsInOrNowhere())
                {
                    Focus(NavigationMethod.Directional);
                }
            },
            DispatcherPriority.Input);
    }

    private void OnActionChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        foreach (MenuItem item in Menu.Items.OfType<MenuItem>())
        {
            if (item.Tag is DeadlineActionViewModel action)
            {
                Show(item, action);
            }
        }
    }

    private bool FocusFirstItem() =>
        Menu.Items.OfType<MenuItem>().FirstOrDefault(item => item.IsEffectivelyEnabled && item.IsEffectivelyVisible) is { } first
        && first.Focus(NavigationMethod.Directional);

    private bool KeyboardIsInOrNowhere()
    {
        object? focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        return focused switch
        {
            null => true,
            MenuItem item => Menu.Items.Contains(item),
            Visual visual => ReferenceEquals(visual, this) || !visual.IsAttachedToVisualTree() || visual.FindAncestorOfType<MenuFlyoutPresenter>() is not null,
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
            OpenMenu(fromKeyboard: true);
        }
    }

    private void OnRowKeyUp(object? sender, KeyEventArgs e)
    {
        if (!e.Handled && ReferenceEquals(e.Source, this) && e.Key == Key.Apps && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            OpenMenu(fromKeyboard: true);
        }
    }

    // A right-click opens the menu at the pointer; outside the date choices.
    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (e.Handled || IsInChoices(e.Source))
        {
            return;
        }

        e.Handled = true;
        Focus(NavigationMethod.Pointer);
        if (!Menu.IsOpen)
        {
            Menu.Placement = PlacementMode.Pointer;
            Menu.ShowAt(this, showAtPointer: true);
        }
    }

    private void OnRowPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!IsInChoices(e.Source) && !IsFocused)
        {
            Focus(NavigationMethod.Pointer);
        }
    }

    private void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (IsInChoices(e.Source) || (e.Source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) is not null)
        {
            return;
        }

        if (Row?.Primary is { } primary && primary.RunCommand.CanExecute(null))
        {
            e.Handled = true;
            primary.RunCommand.Execute(null);
        }
    }

    private static bool IsInChoices(object? source) =>
        source is Visual visual && visual.FindAncestorOfType<DeadlinePostponeView>(includeSelf: true) is not null;
}
