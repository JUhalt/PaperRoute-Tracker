using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Startup.MidSession;

// What the recovery panel's tests share (#421, build 6, LOADFAIL): the main
// window over a shell, shown headless in Light, and the panel's parts by
// their names. Nothing here opens a picker, a folder or a browser.
internal static class RecoveryPanelHarness
{
    // A bound on a wait that only a failure reaches.
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    // A manuscripts file that could not be read, as the load names it; the
    // path is only named, never made or opened.
    public static StartupFailure UnreadLibrary() => StartupFailure.ForManuscriptLibrary(
        new InvalidDataException("The manuscript library could not be read."),
        Path.Combine("PaperRoute", "data", "manuscripts.json"));

    // The app's own shell over the session, in the main window, shown.
    public static (MainWindow Window, ShellViewModel Shell) Show(ILibrarySession session, Action<ShellViewModel>? give = null)
    {
        ShellViewModel shell = App.CreateShell(session);
        shell.Board.Render();
        give?.Invoke(shell);
        var window = new MainWindow { DataContext = shell, RequestedThemeVariant = ThemeVariant.Light };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, shell);
    }

    public static T Part<T>(MainWindow window, string name)
        where T : Control =>
        (window.RecoveryPanel ?? throw new AssertFailedException("The window shows no recovery panel."))
            .GetVisualDescendants().OfType<T>().SingleOrDefault(control => control.Name == name)
        ?? throw new AssertFailedException($"The recovery panel has no {typeof(T).Name} named {name}.");

    // A click on a button that is on: it takes the keyboard, as a pointer's
    // press gives it, then clicks.
    public static void Click(Button button)
    {
        Assert.IsTrue(button.IsEffectivelyEnabled, $"{button.Name} is on.");
        button.Focus(NavigationMethod.Pointer);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    // Esc's press alone: a window the press closed takes no release.
    public static void PressEscape(TopLevel topLevel)
    {
        topLevel.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Dispatcher.UIThread.RunJobs();
    }

    public static string NameOf(object? focused) => focused switch
    {
        null => "(nothing)",
        Control { Name: { Length: > 0 } name } => name,
        _ => focused.GetType().Name,
    };

    // Whether the named part of the window's frame can be seen.
    public static bool Shows(MainWindow window, string name) =>
        (window.FindControl<Control>(name) ?? throw new AssertFailedException($"The window has no part named {name}.")).IsEffectivelyVisible;

    // Every element of the window's automation tree a screen reader's control
    // view has, with its owner.
    public static List<(AutomationPeer Peer, Control? Owner)> Tree(Window window)
    {
        var nodes = new List<(AutomationPeer, Control?)>();
        Walk(ControlAutomationPeer.CreatePeerForElement(window), nodes);
        return nodes;
    }

    private static void Walk(AutomationPeer peer, List<(AutomationPeer, Control?)> nodes)
    {
        if (peer.IsControlElement())
        {
            nodes.Add((peer, (peer as ControlAutomationPeer)?.Owner));
        }

        foreach (AutomationPeer child in peer.GetChildren())
        {
            Walk(child, nodes);
        }
    }
}
