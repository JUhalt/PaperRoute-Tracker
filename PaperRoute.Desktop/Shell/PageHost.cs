using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Shell;

// The page host (shell design 2.1 and 6; B6a): the part of the window that
// shows the current page, to the right of the rail and above the notice
// strip. It is the window's Main landmark, named by the page it shows
// (IPage.Title), as today's page area is the one place the pages appear
// (Form1.Shell.vb:12-18). The Board's view is declared inside it in
// MainWindow.axaml, so the Board's tests and the measurement still find it
// by name.
//
// The Board is the only page so far, so the host shows what it holds.
// Keeping the other pages' views, showing one and hiding the rest come with
// the live rail (B6b).
public sealed class PageHost : Panel
{
    public static readonly StyledProperty<IPage?> PageProperty =
        AvaloniaProperty.Register<PageHost, IPage?>(nameof(Page));

    public PageHost()
    {
        AutomationProperties.SetLandmarkType(this, AutomationLandmarkType.Main);
    }

    // The page shown, whose title names the host.
    public IPage? Page
    {
        get => GetValue(PageProperty);
        set => SetValue(PageProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);
        base.OnPropertyChanged(change);
        if (change.Property == PageProperty)
        {
            if (Page is { } page)
            {
                AutomationProperties.SetName(this, page.Title);
            }
            else
            {
                ClearValue(AutomationProperties.NameProperty);
            }
        }
    }
}
