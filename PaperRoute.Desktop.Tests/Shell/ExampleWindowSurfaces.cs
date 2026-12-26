using Avalonia.Controls;
using PaperRoute.Desktop.Startup.OwnLibrary;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Startup.OwnLibrary;

namespace PaperRoute.Desktop.Tests.Shell;

// The example library's window as the tests show it (#435): the main window
// over the example in a temporary folder, dressed as start-up dresses it
// (LibraryWindowDressing), so with what sets it apart from a person's own
// window: the title, the banner across the top and its Return to My Library.
// Below them it is the whole window: rail, Board and notice strip.
//
// A window cannot stand inside the sweeps' own window, so its content, one
// grid, is taken out of it; ExampleWindowTests checks the title as well.
internal static class ExampleWindowSurfaces
{
    // The main window's start size (MainWindow.axaml).
    public const double Width = 1280;
    public const double Height = 840;

    public static MainWindow Window(ILibrarySession? session)
    {
        if (session is not { Kind: LibraryKind.Example })
        {
            throw new InvalidOperationException("Window/ExampleLibrary needs the example library, never a person's own.");
        }

        ShellViewModel shell = App.CreateShell(session);
        shell.Board.Render();

        // The session a surface is given has been read already, so the strip
        // says what the shell's own load ends with, not "Loading...".
        shell.NoticeStrip.Notice(session.StartupNotice);
        var main = new MainWindow { DataContext = shell };
        LibraryWindowDressing.Apply(main, LibraryWindowIdentity.For(session.Kind, () => false));
        return main;
    }

    public static Control Content(ILibrarySession? session) => Content(Window(session));

    public static Control Content(MainWindow main)
    {
        var content = (Grid)main.Content!;
        object? shell = main.DataContext;
        main.Content = null;
        content.DataContext = shell;
        return content;
    }
}
