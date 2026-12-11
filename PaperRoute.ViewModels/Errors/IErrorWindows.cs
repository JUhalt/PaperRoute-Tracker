namespace PaperRoute.ViewModels.Errors;

// What the error path shows, and what it asks of the app's windows (build 6
// E1): the Desktop's InterfaceErrors over the real windows; a recording
// stand-in in tests. Called on the interface thread.
public interface IErrorWindows
{
    // The main window is open, so there is a window to keep working in.
    bool HasMainWindow { get; }

    // Shows "PaperRoute ran into a problem" (modal over the main window, or a
    // window of its own when there is none) and completes with the answer.
    // Throws, or faults, when the window cannot be shown.
    Task<ErrorChoice> ShowAsync(UnexpectedErrorViewModel model);

    // The fallback when the window cannot show (Form1.ManuscriptPage.vb
    // FallbackErrorChoice, :1349-1376): a plain question, Yes to keep working,
    // No to close. Keep Working when even that fails. Never throws.
    ErrorChoice AskInstead(string question);

    // The fallback when there is no main window: the message alone, as
    // today's system box (ApplicationEvents.vb:70-78). Never throws.
    void Tell(string message);

    // Closes the main window the normal way, through its close step, so the
    // save question still comes (Form1.ManuscriptPage.vb:1335-1341).
    void CloseMainWindow();

    // With no main window: the app ends, as today's did once the box closed.
    void EndApp();
}
