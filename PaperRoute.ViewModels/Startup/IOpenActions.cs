namespace PaperRoute.ViewModels.Startup;

// What the failure window asks the system to open (start-up design 2.3,
// "Opening folders and links"; build 6 F2): a folder in the system's file
// manager and a link in the browser. The windows of start-up and of errors
// open these through the window's own launcher on every system
// (LauncherOpenActions), never through the core's launcher, which off
// Windows only says "PaperRoute can't open links or files here.". The tests
// answer with RecordingOpenActions. Called on the window's thread.
public interface IOpenActions
{
    // Opens the folder; false when the system could not.
    Task<bool> OpenFolderAsync(string path);

    // Opens the address in the browser; false when the system could not.
    Task<bool> OpenLinkAsync(Uri address);
}
