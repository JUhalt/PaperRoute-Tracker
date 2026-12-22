using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Shell;

// A rail item's own menu (#420, build 5, RAILLOOK): the Online button's Work
// Offline, today an item of the rail's Settings menu (Form1.Online.vb:94-106).
// It opens as a context menu: a right-click, Shift+F10 or the menu key on
// the button, so a press keeps opening Online services as today's does. Each
// item is checked while its state is on, named for a screen reader by its
// header, with today's tooltip.
public static class RailMenus
{
    // Binds RailItemViewModel.Menu to a button's ContextMenu; null for an item
    // with no menu.
    public static FuncValueConverter<IReadOnlyList<RailMenuItemViewModel>?, ContextMenu?> ToContextMenu { get; } = new(MenuOf);

    public static ContextMenu? MenuOf(IReadOnlyList<RailMenuItemViewModel>? items)
    {
        if (items is null || items.Count == 0)
        {
            return null;
        }

        var menu = new ContextMenu();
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
            ToggleType = MenuItemToggleType.CheckBox,
            IsChecked = item.IsChecked,
            Command = item.Command,
        };
        ToolTip.SetTip(menuItem, item.ToolTip);
        AutomationProperties.SetName(menuItem, item.Header);
        AutomationProperties.SetAutomationId(menuItem, item.AutomationId);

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
}
