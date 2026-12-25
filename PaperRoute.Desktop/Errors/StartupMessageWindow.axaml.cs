using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace PaperRoute.Desktop.Errors;

// The no-window message in a window of its own (build 6 E1; the maintainer's
// answer of December 4, 2026): start-up has stopped before PaperRoute's
// window, so the window shows the one sentence and OK. ShowInItsOwnApp starts
// Avalonia for it alone and returns once it is closed.
public partial class StartupMessageWindow : Window
{
    public StartupMessageWindow()
    {
        InitializeComponent();
        Shell.AccessKeyLetters.Follow(this);
    }

    public StartupMessageWindow(string text)
        : this()
    {
        Text = text ?? string.Empty;
        Sentence.Text = Text;
        AutomationProperties.SetHelpText(this, Text);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new AppWindowAutomationPeer(this);

    public string Text { get; } = string.Empty;

    // Starts Avalonia for this window alone, shows it with the sentence and
    // waits until it is closed. Start-up runs it only before its own app
    // starts (the sequence stops right after), on the thread Main runs on.
    public static void ShowInItsOwnApp(string text)
    {
        Program.Configure(AppBuilder.Configure(() => new App())).SetupWithoutStarting();
        using var closed = new CancellationTokenSource();
        var window = new StartupMessageWindow(text);
        window.Closed += (_, _) => closed.Cancel();
        window.Show();
        Dispatcher.UIThread.MainLoop(closed.Token);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        OkButton.Focus(NavigationMethod.Tab);
    }

    private void OnOk(object? sender, RoutedEventArgs e) => Close();
}
