namespace PaperRoute.ViewModels.Shell;

// The words of a Mac's menu bar (#439, build 24, MACMENU). 1.0.x has no menu
// bar, so each item says what the window's own control for the same command
// says: the pages by the rail's labels (the catalog's), Save as a page's Save
// button, the rail's Collapse navigation and Expand navigation, Work Offline
// and Online Services... (RailWords), About and Settings... (ShellViewModel).
// What has no control with words in the window takes macOS's own words: the
// menus' names, the Edit menu's items, Close Window, Minimize and Zoom (the
// title bar's three buttons), Back and Forward.
public static class MenuWords
{
    // The menus, in the order a Mac shows them after the application's own.
    public const string File = "File";
    public const string Edit = "Edit";
    public const string View = "View";
    public const string Go = "Go";
    public const string Window = "Window";
    public const string Help = "Help";

    // File. Save is the Save button of the page shown.
    public const string Save = "Save";
    public const string CloseWindow = "Close Window";

    // Edit, on the text box that has the keyboard.
    public const string Undo = "Undo";
    public const string Redo = "Redo";
    public const string Cut = "Cut";
    public const string Copy = "Copy";
    public const string Paste = "Paste";
    public const string SelectAll = "Select All";

    // The Board's search box, by its name without the key (BoardViewModel.SearchName).
    public const string Search = "Search the board";

    // Go, before the rail's pages.
    public const string Back = "Back";
    public const string Forward = "Forward";

    // Window: the title bar's buttons, in macOS's words.
    public const string Minimize = "Minimize";
    public const string Zoom = "Zoom";

    // Help: the guide's page of shortcuts, by its title in the Help panel's
    // list of topics.
    public const string KeyboardShortcuts = "Keyboard shortcuts";
}
