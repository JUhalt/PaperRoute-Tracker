using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Shell;

// A rail item's own menu (#420, build 5): the Online button's, with Work
// Offline, today an item of the rail's Settings menu (Form1.Online.vb:94-106),
// and Online Services..., which a press on the button opened before it opened
// this menu (Form1.Online.vb:78-91). RailCommandButton shows it. An item that
// is a choice is checked while its state is on; each is named for a screen
// reader by its header, with its tooltip if it has one.
public static class RailMenus
{
    // The menu of a rail item; null for an item with none. It opens above the
    // button, which stands at the window's foot, over the rail.
    public static MenuFlyout? MenuOf(IReadOnlyList<RailMenuItemViewModel>? items)
    {
        if (items is null || items.Count == 0)
        {
            return null;
        }

        var menu = new MenuFlyout { Placement = PlacementMode.TopEdgeAlignedLeft };
        foreach (RailMenuItemViewModel item in items)
        {
            menu.Items.Add(ItemOf(item));
        }

        return menu;
    }

    private static MenuItem ItemOf(RailMenuItemViewModel item)
    {
        var menuItem = new MenuItem
        {
            Header = item.Header,
            ToggleType = item.IsChoice ? MenuItemToggleType.CheckBox : MenuItemToggleType.None,
            IsChecked = item.IsChecked,
        };
        ToolTip.SetTip(menuItem, item.ToolTip.Length > 0 ? item.ToolTip : null);
        AutomationProperties.SetName(menuItem, item.Header);
        AutomationProperties.SetAutomationId(menuItem, item.AutomationId);

        // Run once the menu has closed and given the keyboard back, as a card's menu does.
        menuItem.Click += (_, _) => Dispatcher.UIThread.Post(() => Run(item), DispatcherPriority.Background);

        // The check follows the state, whatever the menu item did with the click.
        item.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(RailMenuItemViewModel.IsChecked))
            {
                menuItem.SetCurrentValue(MenuItem.IsCheckedProperty, item.IsChecked);
            }
        };
        return menuItem;
    }

    private static void Run(RailMenuItemViewModel item)
    {
        if (item.Command.CanExecute(null))
        {
            item.Command.Execute(null);
        }
    }
}
