using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Tests.Board;

namespace PaperRoute.Desktop.Tests.Shell;

// A hint never lies on the pointer (HintPlacement), so it never takes the
// click meant for its control. A headless window keeps its hints inside the
// window, as a screen keeps those of a window that fills it.
[TestClass]
public sealed class HintPlacementTests
{
    // The rail's Help is at the foot of the window, with no room for its hint
    // below the pointer: twice GitHub's Intel Mac was slow enough for the hint
    // to show between a test's move and its press, and Help did not open.
    [TestMethod]
    public void AClickOnHelpOpensItWhileItsHintShows()
    {
        Headless.Run(() =>
        {
            using BoardWindow board = Show();
            (Control help, Point pointer, Rect hint) = Rest(board, "Rail.Help");
            Assert.IsFalse(hint.Contains(pointer), $"The hint {hint} lies on the pointer {pointer}.");
            Assert.IsLessThan(pointer.Y, hint.Bottom, "With no room below, the hint stands above the pointer.");

            board.Window.MouseDown(pointer, MouseButton.Left, RawInputModifiers.None);
            board.Window.MouseUp(pointer, MouseButton.Left, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Assert.IsNotNull(board.Window.HelpView, "The rail's Help did not open it.");
            Assert.IsFalse(ToolTip.GetIsOpen(help), "The press did not put the hint away.");
        });
    }

    // With room below, a hint is where the toolkit puts it: 20 below the pointer.
    [TestMethod]
    public void AHintWithRoomShowsBelowThePointer()
    {
        Headless.Run(() =>
        {
            using BoardWindow board = Show();
            (_, Point pointer, Rect hint) = Rest(board, "Rail.Library");
            Assert.AreEqual(pointer.Y + 20, hint.Y, 1.0);
            Assert.AreEqual(pointer.X, hint.X, 1.0);
        });
    }

    // Every control of the rail, at the least window too: no hint on the pointer.
    [TestMethod]
    [DataRow(1280d, 800d)]
    [DataRow(960d, 680d)]
    public void NoHintOfTheRailLiesOnThePointer(double width, double height)
    {
        List<string> found = Headless.Run(() =>
        {
            var problems = new List<string>();
            foreach (string id in new[] { "Rail.Toggle", "Rail.Board", "Rail.Library", "Rail.Online", "Rail.Settings", "Rail.Help" })
            {
                using BoardWindow board = Show(width, height);
                (_, Point pointer, Rect hint) = Rest(board, id);
                if (hint.Contains(pointer) || hint.Y < 0 || hint.Bottom > height)
                {
                    problems.Add($"{id}: hint {hint}, pointer {pointer}");
                }
            }

            return problems;
        });

        Assert.IsEmpty(found, string.Join(Environment.NewLine, found));
    }

    private static BoardWindow Show(double width = 1280, double height = 800) =>
        BoardWindow.Show(new MemorySession([Papers.Paper("First paper")], Papers.Today), width: width, height: height);

    // The pointer rests on the control until its hint shows.
    private static (Control Control, Point Pointer, Rect Hint) Rest(BoardWindow board, string id)
    {
        Control control = board.Window.GetVisualDescendants().OfType<Control>().First(part => AutomationProperties.GetAutomationId(part) == id);
        Point pointer = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), board.Window)!.Value;
        board.Window.MouseMove(pointer, RawInputModifiers.None);
        Assert.IsTrue(BoardWindow.WaitFor(() => ToolTip.GetIsOpen(control), TimeSpan.FromSeconds(10)), $"{id} shows no hint.");
        Dispatcher.UIThread.RunJobs();
        Control hint = board.Window.GetVisualDescendants().OfType<ToolTip>().Single();
        return (control, pointer, new Rect(hint.TranslatePoint(default, board.Window)!.Value, hint.Bounds.Size));
    }
}
