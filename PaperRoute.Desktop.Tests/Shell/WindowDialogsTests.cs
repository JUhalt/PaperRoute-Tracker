using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Startup.OwnLibrary;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Startup.OwnLibrary;

namespace PaperRoute.Desktop.Tests.Shell;

// The window's own dialogs (IWindowDialogs), which every page reaches as
// services.Interactions.Dialogs: with no window each answers as its Cancel
// does, and the main window gives the shell its own. And the window's Tab
// order, which ends at the example's "Return to My Library" as today's does
// (Form1.vb:673 adds the banner after the shell).
[TestClass]
public sealed class WindowDialogsTests
{
    private static readonly WindowQuestion s_question =
        new("PaperRoute Tracker", "Save again before closing?", ["_Yes", "_No", "Cancel"], defaultChoice: 0, cancelChoice: 2);

    [TestMethod]
    public async Task WithNoWindowEveryQuestionIsAnsweredAsItsCancel()
    {
        IWindowDialogs dialogs = ((IInteractions)new NoticeLog()).Dialogs;

        Assert.AreSame(NoWindowDialogs.Instance, dialogs, "An interactions with no window has the dialogs of none.");
        Assert.AreEqual(2, await dialogs.AskAsync(s_question));
    }

    [TestMethod]
    public void AQuestionNeedsItsDefaultAndItsCancelAmongItsChoices()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new WindowQuestion("Caption", "Text", ["_Yes", "_No"], defaultChoice: 0, cancelChoice: 2));
        Assert.ThrowsExactly<ArgumentException>(() => new WindowQuestion("Caption", "Text", [], defaultChoice: 0, cancelChoice: 0));
    }

    [TestMethod]
    public void TheMainWindowGivesTheShellItsOwnDialogs()
    {
        var session = new MemorySession([], Papers.Today);

        (bool given, bool owned, bool same, int hiddenAnswer) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            IWindowDialogs dialogs = ((IInteractions)board.Shell).Dialogs;
            int hidden = new WindowDialogs(new Window()).AskAsync(s_question).GetAwaiter().GetResult();
            return (dialogs is WindowDialogs, dialogs is WindowDialogs own && ReferenceEquals(own.Owner, board.Window),
                ReferenceEquals(dialogs, board.Shell.WindowDialogs), hidden);
        });

        Assert.IsTrue(given, "The shell's dialogs are the window's.");
        Assert.IsTrue(owned, "The dialogs are owned by the main window.");
        Assert.IsTrue(same, "Interactions.Dialogs is the shell's WindowDialogs.");
        Assert.AreEqual(2, hiddenAnswer, "A window not shown asks nothing: the answer is Cancel.");
    }

    [TestMethod]
    public void ReturnToMyLibraryIsTheExampleWindowsLastTabStop()
    {
        var session = new MemorySession([], Papers.Today);
        ICommand nothing = new RelayCommand(() => { });

        (string order, string last) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            LibraryWindowDressing.Apply(board.Window, LibraryWindowIdentity.For(LibraryKind.Example, () => false));
            ((IInteractions)board.Shell).Show(new StandingNotice("settings-unreadable", "Your settings could not be read; PaperRoute started with its defaults.", NoticeKind.Warning,
                [new NoticeAction("Open the settings folder", nothing)]));
            Dispatcher.UIThread.RunJobs();

            Control rail = Part(board.Window, "Rail");
            Control host = Part(board.Window, "PageHost");
            Control strip = Part(board.Window, "NoticeStrip");
            Control banner = Part(board.Window, "Banner");
            IReadOnlyList<Control> walk = FocusWalk.Tab(board.Window, AccessibilityTreeTests.ExampleTabLimit);
            var regions = new List<string>();
            foreach (Control stop in walk)
            {
                string region = Within(stop, rail) ? "rail" : Within(stop, host) ? "page" : Within(stop, strip) ? "strip" : Within(stop, banner) ? "banner" : "elsewhere: " + stop.Name;
                if (regions.Count == 0 || regions[^1] != region)
                {
                    regions.Add(region);
                }
            }

            return (string.Join(", ", regions), walk.Count > 0 ? walk[^1].Name ?? string.Empty : string.Empty);
        });

        Assert.AreEqual("rail, page, strip, banner", order, "The regions Tab goes through, in order: the banner last, as today's window.");
        Assert.AreEqual(LibraryWindowDressing.ReturnButtonName, last, "Return to My Library is the last stop, never the first.");
    }

    private static Control Part(Window window, string name) =>
        window.GetVisualDescendants().OfType<Control>().FirstOrDefault(control => control.Name == name)
        ?? throw new AssertFailedException($"The window has no {name}.");

    private static bool Within(Control control, Control region) =>
        ReferenceEquals(control, region) || control.GetVisualAncestors().Contains(region);
}
