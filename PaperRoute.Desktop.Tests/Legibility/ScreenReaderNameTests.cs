using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests.Legibility;

// What a screen reader is given to say (#423, BOARDA11Y): on every built
// target surface, and in the main window with its rail, every list it
// reaches and every control the keyboard reaches has a name. A list without
// one is read as "list" alone, and a button without one as "button".
// Reads the controls' own peers; what NVDA, Orca and VoiceOver make of them
// is heard on the systems themselves.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class ScreenReaderNameTests : StorageCheckedTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void EveryListAndEveryControlTheKeyboardReachesHasAName()
    {
        var unnamed = new List<string>();
        int read = 0;
        foreach (SweepSubject subject in Sweep.Subjects.Where(subject => subject.Name != "Styles/Gallery"))
        {
            read += Sweep.Show(subject, ThemeCase.Light, (window, _) => Read(subject.Name, window, unnamed));
        }

        MemorySession session = new([Papers.Paper("First paper"), Papers.Paper("Second paper")], Papers.Today);
        read += Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            return Read("MainWindow", window.Window, unnamed);
        });

        TestContext.WriteLine($"{read} lists and controls read.");
        Assert.IsGreaterThan(500, read, "The surfaces' lists and controls are found.");
        Assert.IsEmpty(unnamed, $"{unnamed.Count} without a name:" + Environment.NewLine + string.Join(Environment.NewLine, unnamed.Distinct()));
    }

    private static int Read(string surface, Window window, List<string> unnamed)
    {
        int read = 0;
        foreach (Control control in window.GetVisualDescendants().OfType<Control>())
        {
            bool reached = control.Focusable && control.IsEffectivelyEnabled && KeyboardNavigation.GetIsTabStop(control);
            if (!control.IsEffectivelyVisible || (control is not ItemsControl && !reached) || control is Window)
            {
                continue;
            }

            AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(control);
            if (!peer.IsControlElement() || peer.IsOffscreen())
            {
                continue;
            }

            read++;
            if (string.IsNullOrWhiteSpace(peer.GetName()))
            {
                unnamed.Add($"{surface}: {control.GetType().Name}#{control.Name ?? "-"} in {control.GetVisualAncestors().OfType<Control>().FirstOrDefault(above => above.Name is { Length: > 0 } && !above.Name.StartsWith("PART_", StringComparison.Ordinal))?.Name ?? "-"}");
            }
        }

        return read;
    }
}
