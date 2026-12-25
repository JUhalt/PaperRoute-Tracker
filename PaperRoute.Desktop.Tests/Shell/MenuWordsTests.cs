using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Help;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shell;

// The view-model side of a Mac's menu bar (#439, build 24, MACMENU): the
// one command the bar needed, Help > Keyboard shortcuts, and the bar's words
// against the window's own.
[TestClass]
public sealed class MenuWordsTests
{
    // Keyboard shortcuts opens Help at the guide's page of shortcuts, from
    // closed and from another topic, and never closes it (F1 does that).
    [TestMethod]
    public void KeyboardShortcutsOpensTheGuidesPageAndLeavesHelpOpen()
    {
        var session = new MemorySession([Papers.Paper("Only paper")], Papers.Today);
        List<string> steps = Headless.Run(() =>
        {
            var said = new List<string>();
            ShellViewModel shell = App.CreateShell(session);
            string Help() => $"{(shell.Help.IsOpen ? "open" : "closed")} at {shell.Help.Topic?.File ?? "nothing"}";
            said.Add("At the start: " + (shell.Help.IsOpen ? "open" : "closed"));
            shell.ShowKeyboardShortcutsCommand.Execute(null);
            said.Add("Chosen: " + Help());
            shell.ShowKeyboardShortcutsCommand.Execute(null);
            said.Add("Chosen again: " + Help());
            shell.Help.Open(HelpPlaces.QuickStart);
            said.Add("Another topic: " + Help());
            shell.ShowKeyboardShortcutsCommand.Execute(null);
            said.Add("Chosen from it: " + Help());
            return said;
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "At the start: closed",
                "Chosen: open at keyboard.md",
                "Chosen again: open at keyboard.md",
                "Another topic: open at quick-start.md",
                "Chosen from it: open at keyboard.md",
            },
            steps,
            string.Join(Environment.NewLine, steps));
    }

    // The bar's words are the window's: the guide's page by its title, the
    // Board's search by its box's name, and the page of shortcuts is one of
    // Help's places.
    [TestMethod]
    public void TheMenusWordsAreTheWindowsWords()
    {
        Assert.AreEqual(MenuWords.KeyboardShortcuts, Guide.Shipped.Topic(HelpPlaces.Keyboard.File)?.Title);
        CollectionAssert.Contains(HelpPlaces.All.ToList(), HelpPlaces.Keyboard);
        var session = new MemorySession([Papers.Paper("Only paper")], Papers.Today);
        string search = Headless.Run(() => App.CreateShell(session).Board.SearchName);
        Assert.StartsWith(MenuWords.Search + " (", search);
        Assert.AreEqual("Settings...", ShellViewModel.SettingsMenuText);
        Assert.AreEqual("About PaperRoute Tracker", ShellViewModel.AboutMenuText);
        Assert.AreEqual("PaperRoute Tracker Help", ShellViewModel.HelpMenuText);
    }
}
