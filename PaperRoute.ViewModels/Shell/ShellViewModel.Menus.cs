using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Help;

namespace PaperRoute.ViewModels;

// What a Mac's menu bar needs of the shell beyond the window's own commands
// (#439, build 24, MACMENU): the guide's page of keyboard shortcuts, opened in
// the Help panel as a page's link to the guide opens its topic. Every other
// item of the bar runs a command the window already has.
public sealed partial class ShellViewModel
{
    // Help > Keyboard Shortcuts: the Help panel at that page. It opens the
    // panel and never closes it, moves no page and asks nothing.
    [RelayCommand]
    private void ShowKeyboardShortcuts() => Help.Open(HelpPlaces.Keyboard);
}
