using PaperRoute.ViewModels.Recovery;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Errors;

// The order of an unexpected error on the interface thread (start-up design
// 3.2 rows 35 to 41; build 6 E1), as today's handler
// (ApplicationEvents.vb:43-87) and the main window's ReportUnhandledError
// (Form1.ManuscriptPage.vb:1311-1376) run it:
//   1 the report, "main window", recorded on this computer first (#120);
//     nothing is sent, and a report that cannot be written costs nothing;
//   2 the open page's unsaved edits as a recovery draft (#123), with the
//     reason "an error ended the session", so the next start can offer them
//     however this ends; a draft that cannot be written never stands
//     between the error and its window;
//   3 the caller marks the error handled, so the app keeps running;
//   4 the window, posted to run after the handler: "PaperRoute ran into a
//     problem", modal over the main window. Keep Working goes back to it;
//     Close PaperRoute closes it the normal way, once running library work has
//     ended (today's CloseOnceLibraryWorkHasEnded), so the save question
//     still comes. With no main window the window offers only Close, and the
//     app then ends, as today's after its system box.
// The window cannot show: a plain question instead (Yes keeps working, No
// closes); if that fails too, keep working. With no main window: the
// message alone, then the end.
// A second error while the window shows is reported and its draft written,
// and no second window opens (design 3.2 row 40, OWN: no stack of windows).
// An error in a task nobody awaited, or anywhere off the interface thread, is
// reported only, as today (start-up's step 5; row 41).
public sealed class ErrorHandling
{
    // Where today's handler says the error came from (ApplicationEvents.vb:52).
    public const string Where = "main window";

    // Today's fallback question and no-window message
    // (Form1.ManuscriptPage.vb:1358-1365; ApplicationEvents.vb:71-74).
    public const string FallbackHeading = "PaperRoute ran into a problem.";
    public const string FallbackUnsaved = "There are unsaved changes. ";
    public const string FallbackQuestionText = "Keep working? Choose No to close PaperRoute.";

    private readonly IErrorReports _reports;
    private readonly IErrorWindows _windows;
    private readonly IUiDispatcher _dispatcher;
    private readonly Func<ErrorScene> _scene;
    private readonly Func<string> _versionText;
    private readonly Func<DateTime> _now;

    public ErrorHandling(IErrorReports reports, IErrorWindows windows, IUiDispatcher dispatcher, Func<ErrorScene> scene, Func<string> versionText, Func<DateTime> now)
    {
        _reports = reports ?? throw new ArgumentNullException(nameof(reports));
        _windows = windows ?? throw new ArgumentNullException(nameof(windows));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _scene = scene ?? throw new ArgumentNullException(nameof(scene));
        _versionText = versionText ?? throw new ArgumentNullException(nameof(versionText));
        _now = now ?? throw new ArgumentNullException(nameof(now));
    }

    // The window is posted or shows: a new error then opens none.
    public bool IsShowing { get; private set; }

    // How many windows this handling has opened (the tests' count).
    public int WindowsOpened { get; private set; }

    // The work of the window last posted, once it has started: done when the
    // window has been answered and its answer carried out.
    public Task? Shown { get; private set; }

    // Today's fallback question (FallbackErrorChoice): a message box cannot
    // name its buttons, so the text does.
    public static string FallbackQuestion(Exception? failure, bool unsavedChanges) =>
        FallbackHeading + Environment.NewLine + Environment.NewLine +
        UnexpectedErrorViewModel.MessageOf(failure) + Environment.NewLine + Environment.NewLine +
        (unsavedChanges ? FallbackUnsaved : string.Empty) + FallbackQuestionText;

    // Today's no-window message (ApplicationEvents.vb:71-74).
    public static string HasToCloseMessage(Exception? failure) =>
        UnexpectedErrorViewModel.HasToCloseText + Environment.NewLine + Environment.NewLine + (failure?.Message ?? string.Empty);

    // Steps 1, 2 and 4 for one error, on the interface thread; the caller
    // marks it handled (step 3). Never throws.
    public void Handle(Exception failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        Report(failure);
        ErrorScene scene = SceneNow();
        bool unsaved = UnsavedIn(scene);
        WriteDraft(scene, RecoveryReasons.Error);
        if (IsShowing)
        {
            return;
        }

        IsShowing = true;
        try
        {
            _dispatcher.Post(() => Shown = ShowAsync(failure, unsaved));
        }
        catch (Exception)
        {
            // Nothing could be posted: nothing will show, so a later error may try.
            IsShowing = false;
        }
    }

    // The open page's unsaved edits as a draft, for a reason
    // (RecoveryReasons): true when one was written. Never throws; nothing is
    // written for a library this build may not save (ErrorScene.MayWriteDraft).
    // It goes through the app's one RecoveryDrafts (ErrorScene.Drafts, the
    // shell's Services.Recovery), so the page's save, its discard and a normal
    // close delete it (#424, build 9, DRAFTS); with none, nothing is written.
    public bool WriteDraft(string reason) => WriteDraft(SceneNow(), reason);

    private bool WriteDraft(ErrorScene scene, string reason)
    {
        try
        {
            if (!scene.MayWriteDraft || scene.DraftSource is not { } source || scene.Drafts is not { } drafts)
            {
                return false;
            }

            return drafts.WriteFrom(source, reason);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void Report(Exception failure)
    {
        try
        {
            _ = _reports.Write(failure, Where);
        }
        catch (Exception)
        {
            // A report that cannot be written costs nothing (#120).
        }
    }

    private ErrorScene SceneNow()
    {
        try
        {
            return _scene() ?? ErrorScene.None;
        }
        catch (Exception)
        {
            return ErrorScene.None;
        }
    }

    private static bool UnsavedIn(ErrorScene scene)
    {
        try
        {
            return scene.HasUnsavedChanges;
        }
        catch (Exception)
        {
            return false;
        }
    }

    // Step 4. Nothing escapes from here: this runs where a second failure
    // would end PaperRoute with nothing shown.
    private async Task ShowAsync(Exception failure, bool unsaved)
    {
        bool hasMainWindow = false;
        ErrorChoice choice = ErrorChoice.KeepWorking;
        try
        {
            hasMainWindow = _windows.HasMainWindow;
            try
            {
                var model = new UnexpectedErrorViewModel(failure, unsaved, _reports.LogFolder, hasMainWindow, _versionText(), _now());
                WindowsOpened++;
                choice = await _windows.ShowAsync(model);
            }
            catch (Exception fault)
            {
                // A fault inside the window itself: reported, then the plain fallback.
                Report(fault);
                if (hasMainWindow)
                {
                    choice = _windows.AskInstead(FallbackQuestion(failure, unsaved));
                }
                else
                {
                    _windows.Tell(HasToCloseMessage(failure));
                }
            }
        }
        catch (Exception)
        {
            choice = ErrorChoice.KeepWorking;
        }
        finally
        {
            IsShowing = false;
        }

        try
        {
            if (!hasMainWindow)
            {
                _windows.EndApp();
            }
            else if (choice == ErrorChoice.ClosePaperRoute)
            {
                await CloseOnceLibraryWorkHasEndedAsync();
            }
        }
        catch (Exception fault)
        {
            Report(fault);
        }
    }

    // A close is refused while library work runs (#132): it waits for the
    // work's end first, as today's CloseOnceLibraryWorkHasEnded.
    private async Task CloseOnceLibraryWorkHasEndedAsync()
    {
        while (SceneNow().Session is { IsWorking: true } session)
        {
            await LibraryWork.WhenIdleAsync(session);
        }

        _windows.CloseMainWindow();
    }
}
