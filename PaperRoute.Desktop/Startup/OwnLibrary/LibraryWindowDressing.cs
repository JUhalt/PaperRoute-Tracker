using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Layout;
using PaperRoute.ViewModels.Startup.OwnLibrary;

namespace PaperRoute.Desktop.Startup.OwnLibrary;

// The main window of a person's start (build 6 W1b): the example's banner
// carries "Return to My Library", which closes the example's window through
// its normal close path (Form1.Example.vb:36-82). The title, which names the
// profile (Form1.vb:294-303), and the banner, which a person's own library
// does not have, are the shell's (ShellViewModel.WindowTitle, ShowsBanner).
public static class LibraryWindowDressing
{
    public const string ReturnButtonName = "ReturnToMyLibrary";

    // Today's gap between the banner's text and its button (Form1.Example.vb:62).
    private static readonly Thickness s_returnMargin = new(16, 0, 0, 0);

    public static void Apply(Window window, LibraryWindowIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(identity);

        Border banner = window.FindControl<Border>("Banner")
            ?? throw new InvalidOperationException("The main window has no banner.");
        if (identity.OffersReturn && banner.Child is TextBlock text)
        {
            banner.Child = null;
            var dock = new DockPanel();
            Button back = ReturnButton(window);
            DockPanel.SetDock(back, Dock.Right);
            dock.Children.Add(back);
            dock.Children.Add(text);
            banner.Child = dock;
        }
    }

    // Brings the window forward for a second copy's request (Program.vb:
    // 121-132): back from minimised, then activated. On GNOME a raise with no
    // fresh user timestamp may only flash (start-up design 2.4, guest G1).
    public static void BringForward(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
    }

    // Today's button (Form1.Example.vb:64-72): the primary role, its
    // description for a screen reader, and Close on a click. Its text takes
    // the button's own ink, not the banner's text rule.
    private static Button ReturnButton(Window window)
    {
        var label = new TextBlock { Text = LibraryWindowIdentity.ReturnText };
        var button = new Button
        {
            Name = ReturnButtonName,
            Content = label,
            Margin = s_returnMargin,
            VerticalAlignment = VerticalAlignment.Center,
        };
        button.Classes.Add("primary");
        button.TemplateApplied += (_, e) =>
        {
            if (e.NameScope.Find<ContentPresenter>("PART_ContentPresenter") is { } presenter)
            {
                label.Bind(TextBlock.ForegroundProperty, presenter.GetObservable(ContentPresenter.ForegroundProperty));
            }
        };
        AutomationProperties.SetAutomationId(button, ReturnButtonName);
        AutomationProperties.SetName(button, LibraryWindowIdentity.ReturnText);
        AutomationProperties.SetHelpText(button, LibraryWindowIdentity.ReturnDescription);
        button.Click += (_, _) => window.Close();
        return button;
    }
}
