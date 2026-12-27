using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Errors;
using PaperRoute.ViewModels.Recovery;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Errors;

// Errors on the interface thread, in a person's window (start-up design 2.4
// step 8 and 3.2 rows 35 to 40; build 6 E1): Avalonia's
// Dispatcher.UIThread.UnhandledException, today's VB framework
// UnhandledException (ApplicationEvents.vb:43-87). Each error is marked
// handled, so PaperRoute keeps running, and goes through ErrorHandling: the
// report, the draft, then "PaperRoute ran into a problem", modal over the
// main window. This class is that path's windows (IErrorWindows): the error
// window, owned by the main window, with the keyboard given back where it
// was when it closes (design 6); the fallbacks (ErrorFallback); the main
// window's own close; and the app's end.
//
// The same hook makes a SIGTERM close the window as a shutdown
// (ShutdownSignals): the shell's close step as at the operating system's
// shutdown, which waits for library work and asks nothing, the page's
// recovery draft ("the computer was shutting down"), then the end.
//
// Check modes (the measurement, the platform check, the window check) are
// not hooked: they have no person to answer a window, and an error there
// ends the run with its code, as before.
public sealed class InterfaceErrors : IErrorWindows, IDisposable
{
    // The exit code when PaperRoute ends after an error with no main window.
    public const int EndedExitCode = 1;

    private readonly Func<Window?> _mainWindow;
    private readonly Action<int> _endApp;
    private IDisposable? _sigterm;
    private bool _hooked;

    public InterfaceErrors(Func<Window?> mainWindow, Action<int> endApp)
    {
        _mainWindow = mainWindow ?? throw new ArgumentNullException(nameof(mainWindow));
        _endApp = endApp ?? throw new ArgumentNullException(nameof(endApp));
    }

    // What the error window's Open Log Folder opens through: the window's own
    // launcher unless given (the tests' recording one).
    public IOpenActions? OpenActions { get; init; }

    // Makes the error window; the tests give one that fails.
    public Func<UnexpectedErrorViewModel, UnexpectedErrorWindow>? MakeWindow { get; init; }

    // The fallback question and message; the tests give recording ones.
    public Func<string, ErrorChoice>? Ask { get; init; }

    public Action<string>? TellMessage { get; init; }

    // The order every error goes through, once hooked.
    public ErrorHandling? Handling { get; private set; }

    public bool HasMainWindow => MainWindowShown() is not null;

    // A person's window: the main window, its shell and session, and the data
    // root, each read when an error comes; endApp ends the app with a code.
    public static InterfaceErrors Hook(Func<Window?> mainWindow, Func<ShellViewModel?> shell, Func<ILibrarySession?> session, Func<string?> dataRoot, Action<int> endApp)
    {
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(dataRoot);
        var errors = new InterfaceErrors(mainWindow, endApp);
        errors.HookOn(new ErrorReports(dataRoot), () => SceneOf(shell(), session(), dataRoot()));
        errors._sigterm = ShutdownSignals.CloseWith(() => errors.CloseForSigterm(shell));
        return errors;
    }

    // The data root start-up resolved, read when an error comes (for a start
    // that holds no library of its own, the snapshot's session); null when
    // it cannot be found.
    public static string? CurrentDataRoot()
    {
        try
        {
            return ManuscriptPipeline.Services.StorageMigrationService.CurrentDataRoot();
        }
        catch (Exception)
        {
            return null;
        }
    }

    // What an error finds: the session, the page shown, and the library's
    // data folder, <data root>/data, where today's drafts go
    // (Form1.RecoveryDraft.vb:33-38; DiskLibrarySession's data folder).
    public static ErrorScene SceneOf(ShellViewModel? shell, ILibrarySession? session, string? dataRoot) =>
        new(session, shell?.CurrentPage, string.IsNullOrWhiteSpace(dataRoot) ? null : Path.Combine(dataRoot, "data"), shell?.Services.Recovery);

    // Hooks the interface thread's errors to this path, with these reports
    // and this scene. Once.
    public void HookOn(IErrorReports reports, Func<ErrorScene> scene)
    {
        ArgumentNullException.ThrowIfNull(reports);
        ArgumentNullException.ThrowIfNull(scene);
        if (_hooked)
        {
            throw new InvalidOperationException("The interface thread's errors are hooked once.");
        }

        Handling = new ErrorHandling(reports, this, new UiThreadDispatcher(Dispatcher.UIThread), scene, ErrorReports.VersionText, () => DateTime.Now);
        Dispatcher.UIThread.UnhandledException += OnUnhandledException;
        _hooked = true;
    }

    public void Dispose()
    {
        if (_hooked)
        {
            Dispatcher.UIThread.UnhandledException -= OnUnhandledException;
            _hooked = false;
        }

        _sigterm?.Dispose();
        _sigterm = null;
    }

    public async Task<ErrorChoice> ShowAsync(UnexpectedErrorViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        Window? owner = MainWindowShown();
        IInputElement? focused = owner?.FocusManager?.GetFocusedElement();
        UnexpectedErrorWindow window = MakeWindow?.Invoke(model) ?? new UnexpectedErrorWindow(model, OpenActions);
        if (owner is not null)
        {
            await window.ShowDialog(owner);
        }
        else
        {
            window.Show();
        }

        ErrorChoice choice = await window.Answer;

        // The keyboard goes back where it was in the main window (design 6).
        if (focused is Visual visual && owner is not null && ReferenceEquals(TopLevel.GetTopLevel(visual), owner))
        {
            focused.Focus();
        }

        return choice;
    }

    public ErrorChoice AskInstead(string question)
    {
        try
        {
            return Ask is { } ask ? ask(question) : ErrorFallback.Ask(question, OwnerHandle());
        }
        catch (Exception)
        {
            return ErrorChoice.KeepWorking;
        }
    }

    public void Tell(string message)
    {
        try
        {
            if (TellMessage is { } tell)
            {
                tell(message);
            }
            else
            {
                ErrorFallback.Tell(message);
            }
        }
        catch (Exception)
        {
            // Nothing is left to tell it with.
        }
    }

    // Through the main window's close step, as a person's close: the save
    // question still comes.
    public void CloseMainWindow() => MainWindowShown()?.Close();

    public void EndApp() => _endApp(EndedExitCode);

    // The interface thread's error: handled, so the app keeps running, then
    // the path's order.
    private void OnUnhandledException(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        if (Handling is not { } handling)
        {
            return;
        }

        e.Handled = true;
        handling.Handle(e.Exception);
    }

    // A SIGTERM, on the signal's thread: taken on when the main window shows.
    // The close runs on the interface thread; the ending is held until it
    // ends the app, or the limit passes.
    // An interface thread that does not answer within a second is taken as
    // stuck: the process then ends as it would have.
    private bool CloseForSigterm(Func<ShellViewModel?> shell)
    {
        Task<bool> shown = Dispatcher.UIThread.InvokeAsync(() => HasMainWindow).GetTask();
        if (!shown.Wait(TimeSpan.FromSeconds(1)) || !shown.Result)
        {
            return false;
        }

        Dispatcher.UIThread.Post(() => _ = CloseAsAShutdownAsync(shell()));
        ShutdownSignals.EndAfterLimit(Environment.Exit);
        return true;
    }

    // The close of an operating-system shutdown (MainWindow, CloseKind.Shutdown):
    // the shell waits for running library work and asks nothing; then the
    // page's draft; then the app ends with 0, closing its windows. Never throws.
    public async Task CloseAsAShutdownAsync(ShellViewModel? shell)
    {
        try
        {
            if (shell is not null)
            {
                _ = await shell.CloseAsync(CloseKind.Shutdown);
            }

            _ = Handling?.WriteDraft(RecoveryReasons.Shutdown);
            Console.Error.WriteLine(ShutdownSignals.ClosedLine);
        }
        catch (Exception)
        {
            // The end comes all the same.
        }
        finally
        {
            _endApp(0);
        }
    }

    private Window? MainWindowShown() => _mainWindow() is { IsVisible: true } window ? window : null;

    private IntPtr OwnerHandle()
    {
        try
        {
            return MainWindowShown()?.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        }
        catch (Exception)
        {
            return IntPtr.Zero;
        }
    }
}
