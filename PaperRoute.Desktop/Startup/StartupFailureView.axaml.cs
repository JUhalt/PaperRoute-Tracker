using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Startup;

// "PaperRoute could not start" as content (build 6 F2). Its data context is
// the failure's StartupFailureViewModel, which does the work; the view hands
// it the window's clipboard and what opens folders and links (OpenActions,
// the window's own launcher unless one is given), and asks its host to close
// (CloseRequested), which a host refuses while the model cannot close.
//
// Focus after an offer's work, as today's (StartupFailureForm.vb:711, 743):
// the offer has the keyboard back while it may still be used; once a
// recovery succeeded it is turned off, and Close takes the keyboard, so
// Enter goes on with the recovered library. A keyboard the person moved
// elsewhere meanwhile stays where it is.
public partial class StartupFailureView : UserControl
{
    public StartupFailureView()
    {
        InitializeComponent();
    }

    // What Open Data Folder and the guide link open through: given by the
    // window (the tests give a recording one); when none is given, the
    // launcher of the window the view is in.
    public IOpenActions? OpenActions { get; set; }

    // Close was pressed (or Enter or Esc): the host closes, or hides the panel.
    public event EventHandler? CloseRequested;

    private StartupFailureViewModel? Model => DataContext as StartupFailureViewModel;

    // The first focus (start-up design 6): the explanation, shown focused.
    public void FocusFirst() => Explanation.Focus(NavigationMethod.Tab);

    private IOpenActions Opener() =>
        OpenActions
        ?? (TopLevel.GetTopLevel(this) is { } topLevel
            ? new LauncherOpenActions(topLevel)
            : throw new InvalidOperationException("The failure view is not in a window, so it has nothing to open folders and links with."));

    private void OnUsePreviousSave(object? sender, RoutedEventArgs e)
    {
        if (Model is { } model)
        {
            model.UsePreviousSave();
            GiveFocusBack(UsePreviousSave);
        }
    }

    private async void OnRestoreFromBackup(object? sender, RoutedEventArgs e)
    {
        if (Model is { } model)
        {
            await model.RestoreFromBackupAsync();
            GiveFocusBack(RestoreFromBackup);
        }
    }

    private async void OnCopyDetails(object? sender, RoutedEventArgs e)
    {
        if (Model is { } model)
        {
            await model.CopyDetailsAsync(text =>
                (TopLevel.GetTopLevel(this)?.Clipboard ?? throw new InvalidOperationException("This window has no clipboard.")).SetTextAsync(text));
        }
    }

    private async void OnOpenDataFolder(object? sender, RoutedEventArgs e)
    {
        if (Model is { } model)
        {
            await model.OpenDataFolderAsync(Opener());
        }
    }

    private async void OnGuideLink(object? sender, RoutedEventArgs e)
    {
        if (Model is { } model)
        {
            await model.OpenGuideAsync(Opener());
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => CloseRequested?.Invoke(this, EventArgs.Empty);

    private void GiveFocusBack(Button offer)
    {
        IInputElement? focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (focused is InputElement { IsEffectivelyEnabled: true } && !ReferenceEquals(focused, offer))
        {
            return;
        }

        if (offer.IsEffectivelyEnabled)
        {
            offer.Focus(NavigationMethod.Tab);
        }
        else
        {
            CloseButton.Focus(NavigationMethod.Tab);
        }
    }
}
