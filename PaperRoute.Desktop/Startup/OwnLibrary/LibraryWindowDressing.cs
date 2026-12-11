using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Layout;
using PaperRoute.ViewModels.Startup.OwnLibrary;

namespace PaperRoute.Desktop.Startup.OwnLibrary;

// The main window of a person's start, named for its library (build 6 W1b):
// the title names the profile (Form1.vb:294-303), a person's own library has
// no banner, and the example's banner carries "Return to My Library", which
// closes the example's window through its normal close path
// (Form1.Example.vb:36-82). Applied to a new MainWindow before its data
// context is set, so the shell's bindings for the title and the banner,
// which name only the example and a snapshot, never run for an own library.
public static class LibraryWindowDressing
{
    public const string ReturnButtonName = "ReturnToMyLibrary";

    // Today's gap between the banner's text and its button (Form1.Example.vb:62).
    private static readonly Thickness s_returnMargin = new(16, 0, 0, 0);

    public static void Apply(Window window, LibraryWindowIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(identity);

        window.Title = identity.Title;
        Border banner = window.FindControl<Border>("Banner")
            ?? throw new InvalidOperationException("The main window has no banner.");
        if (!identity.ShowsBanner)
        {
            banner.IsVisible = false;
            AutomationProperties.SetName(banner, string.Empty);
            if (banner.Child is TextBlock hiddenText)
            {
                hiddenText.Text = string.Empty;
            }

            return;
        }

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
