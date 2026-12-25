using Avalonia.Controls;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests.Board;

// The Board of an empty library, whose welcome takes the place of the shelves:
// the first page a new user sees (the target map's row 12). The library is a
// person's own, held in memory and one that can be saved, so Add Manuscript is
// on and the welcome offers the example.
internal static class WelcomeSurfaces
{
    public static Control Board()
    {
        ShellViewModel shell = App.CreateShell(new MemorySession([], Papers.Today) { Kind = LibraryKind.Own }.Writable());
        shell.Board.Render();
        return new BoardView { DataContext = shell.Board };
    }
}
