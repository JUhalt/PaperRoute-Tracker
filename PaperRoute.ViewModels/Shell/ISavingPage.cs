namespace PaperRoute.ViewModels.Shell;

// A page Ctrl+S can save (shell design 2.3). Optional: a page that does not
// save does not implement it, and Ctrl+S then passes on, as today's key does
// off the manuscript page (Form1.vb:2546-2551).
public interface ISavingPage
{
    bool CanSave { get; }

    // A saving page raises this whenever CanSave changes, on the UI thread.
    // The shell forwards it to its Save command, so the command's CanExecute
    // follows the page with no change of page; the Mac menu bar's Save item
    // shows the state it was last told (macOS design MC0).
    event EventHandler? CanSaveChanged;

    Task SaveAsync();
}
