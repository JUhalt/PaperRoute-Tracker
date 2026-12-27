using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Settings;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels;

// The two ways to About and to Settings that come from outside the rail's
// pages: the rail's logo and name, double-clicked, open About as today's did
// (Form1.Shell.vb:164, 177; target map row 34), and on a Mac the application
// menu has About and Settings (the window's AppMenu). Each is a move of the
// navigator, as the rail's items are; About is Settings, tab General, with
// its About section open (SettingsPageViewModel.Shown).
public sealed partial class ShellViewModel
{
    // The application menu's two items of its own on a Mac. macOS's Services,
    // Hide, Hide Others, Show All and Quit follow them, the toolkit's own.
    public const string AboutMenuText = "About " + ProductInfo.ProductName;
    public const string SettingsMenuText = "Settings...";

    // The first item of a Mac's Help menu, in macOS's words for it.
    public const string HelpMenuText = ProductInfo.ProductName + " Help";

    private AsyncRelayCommand? _openAbout;
    private AsyncRelayCommand? _openSettings;

    public IAsyncRelayCommand OpenAboutCommand =>
        _openAbout ??= OpenCommand(new PageRequest(PageKey.Settings, Section: SettingsPageViewModel.AboutSection));

    public IAsyncRelayCommand OpenSettingsCommand =>
        _openSettings ??= OpenCommand(new PageRequest(PageKey.Settings));
}
