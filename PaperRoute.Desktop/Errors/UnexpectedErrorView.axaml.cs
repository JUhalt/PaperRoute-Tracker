using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using PaperRoute.Desktop.Startup;
using PaperRoute.ViewModels.Errors;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Errors;

// "PaperRoute ran into a problem" as content (build 6 E1). Its data context
// is the error's UnexpectedErrorViewModel, which does the work; the view
// hands it the window's clipboard and what opens folders (OpenActions, the
// window's own launcher unless one is given). Keep Working and Close
// PaperRoute answer the model, and its window closes with the answer.
public partial class UnexpectedErrorView : UserControl
{
    public UnexpectedErrorView()
    {
        InitializeComponent();
    }

    // What Open Log Folder opens through: given by the window (the tests give
    // a recording one); when none is given, the launcher of the window the
    // view is in.
    public IOpenActions? OpenActions { get; set; }

    private UnexpectedErrorViewModel? Model => DataContext as UnexpectedErrorViewModel;

    // The first focus (start-up design 6): Keep Working, shown focused; Close
    // when there is no window to keep working in.
    public void FocusFirst()
    {
        Button first = Model is { CanKeepWorking: false } ? ClosePaperRoute : KeepWorking;
        first.Focus(NavigationMethod.Tab);
    }

    private IOpenActions Opener() =>
        OpenActions
        ?? (TopLevel.GetTopLevel(this) is { } topLevel
            ? new LauncherOpenActions(topLevel)
            : throw new InvalidOperationException("The error view is not in a window, so it has nothing to open folders with."));

    private void OnKeepWorking(object? sender, RoutedEventArgs e) => Model?.KeepWorking();

    private void OnClosePaperRoute(object? sender, RoutedEventArgs e) => Model?.ClosePaperRoute();

    private async void OnCopyDetails(object? sender, RoutedEventArgs e)
    {
        if (Model is { } model)
        {
            await model.CopyDetailsAsync(text =>
                (TopLevel.GetTopLevel(this)?.Clipboard ?? throw new InvalidOperationException("This window has no clipboard.")).SetTextAsync(text));
        }
    }

    private async void OnOpenLogFolder(object? sender, RoutedEventArgs e)
    {
        if (Model is { } model)
        {
            await model.OpenLogFolderAsync(Opener());
        }
    }
}
