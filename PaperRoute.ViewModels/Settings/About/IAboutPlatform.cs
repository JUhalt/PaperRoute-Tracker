namespace PaperRoute.ViewModels.Settings.About;

// What About and Diagnostics ask of the window's system (#435, build 20,
// ABOUTDIAG): the clipboard, the save picker for a report, and a folder
// opened in the system's file manager. The window's side is the Desktop's
// WindowAboutPlatform (the window's own Clipboard, StorageProvider and
// Launcher, on Windows, Linux and macOS alike); tests give a recording one,
// so no test opens a dialog or a folder or touches the system's clipboard.
public interface IAboutPlatform
{
    // Puts the text on the clipboard; throws when the clipboard refuses.
    Task CopyTextAsync(string text);

    // The system's save picker for a diagnostic report, as today's
    // (DiagnosticsForm.vb:332-343): its title, text files then all files,
    // the name given, asking before it replaces a file. The path chosen, or
    // null when none was.
    Task<string?> ChooseReportFileAsync(string suggestedName);

    // Opens the folder in the system's file manager, made first if it is
    // missing, as today's OpenFolder does (DiagnosticsForm.vb:416-428);
    // false when the system could not.
    Task<bool> OpenFolderAsync(string folder);
}
