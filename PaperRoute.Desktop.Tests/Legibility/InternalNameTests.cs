using System.Text.RegularExpressions;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Threading;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests.Legibility;

// No screen reader is given a name from the code (#442, #478): NVDA and
// VoiceOver said "WindowChrome" first in every window, the name Avalonia
// gives an empty group of its own. On every built target surface, in the main
// window and in each of the app's windows, no element's name, value or help
// text is a type's, a control's or a resource's name, and on Linux, where an
// element without a name is given its class's, no control has a class name.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed partial class InternalNameTests : StorageCheckedTests
{
    // Names of products, formats and metrics that are written as code is.
    private static readonly HashSet<string> s_words = new(StringComparer.Ordinal)
    {
        "PaperRoute",
        "OpenAlex",
        "PubMed",
        "BibTeX",
        "GitHub",
        "CiteScore",
    };

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void NoElementIsNamedByTheCode()
    {
        var faults = new List<string>();
        int read = 0;
        foreach (SweepSubject subject in Sweep.Subjects.Where(subject => subject.Name != "Styles/Gallery"))
        {
            read += Sweep.Show(subject, ThemeCase.Light, (_, view) => Read(subject.Name, ControlAutomationPeer.CreatePeerForElement(view), faults));
        }

        MemorySession session = new([Papers.Paper("First paper"), Papers.Paper("Second paper")], Papers.Today);
        read += Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            return Read("MainWindow", ControlAutomationPeer.CreatePeerForElement(board.Window), faults);
        });

        TestContext.WriteLine($"{read} elements read.");
        Assert.IsGreaterThan(5000, read, "The surfaces' elements are found.");
        Assert.IsEmpty(faults, $"{faults.Count} named by the code:" + Environment.NewLine + string.Join(Environment.NewLine, faults.Distinct()));
    }

    // Every window class of the app leaves Avalonia's empty group out, and a
    // window that does not still has it, so the group this looks for exists.
    [TestMethod]
    public void NoWindowOfTheAppBeginsWithTheNameOfItsChrome()
    {
        List<string> found = Headless.Run(() =>
        {
            var lines = new List<string>();
            var plain = new Window();
            lines.Add($"a plain window: {FirstNames(plain)}");
            foreach (Type type in typeof(App).Assembly.GetTypes()
                .Where(type => typeof(Window).IsAssignableFrom(type) && !type.IsAbstract)
                .OrderBy(type => type.Name, StringComparer.Ordinal))
            {
                lines.Add($"{type.Name}: {FirstNames((Window)Activator.CreateInstance(type)!)}");
            }

            return lines;
        });

        Assert.AreEqual("a plain window: chrome True", found[0]);
        Assert.IsGreaterThan(6, found.Count, "The app's windows are found.");
        Assert.IsEmpty(found.Skip(1).Where(line => !line.EndsWith(": chrome False", StringComparison.Ordinal)), string.Join(Environment.NewLine, found));
    }

    // The rule finds what it is for, and lets a person's words by.
    [TestMethod]
    [DataRow("WindowChrome", true, DisplayName = "AClassNameIsInternal")]
    [DataRow("PaperRoute.ViewModels.Board.ChipViewModel", true, DisplayName = "ATypesFullNameIsInternal")]
    [DataRow("PART_Popup", true, DisplayName = "ATemplatePartIsInternal")]
    [DataRow("RecentRejection, Avalonia.Controls.Grid", true, DisplayName = "ATypeInAListIsInternal")]
    [DataRow("Journal", false, DisplayName = "AWordIsNotInternal")]
    [DataRow("PaperRoute", false, DisplayName = "TheProductsNameIsNotInternal")]
    [DataRow("1 revision due soon", false, DisplayName = "ASentenceIsNotInternal")]
    public void TheRuleTellsTheCodesNamesFromWords(string name, bool isInternal) =>
        Assert.AreEqual(isInternal, IsInternal(name));

    // Linux gives an element with no name its class's name; the app leaves
    // every class name blank there and nowhere else (LinuxScreenReader). The
    // way it does so is tried on a control of the test's own on any system.
    [TestMethod]
    public void OnLinuxNoClassNameIsLeftToBeReadAsAName()
    {
        (string probe, string grid) = Headless.Run(() =>
        {
            LinuxScreenReader.GiveNoClassName<Probe>();
            return (
                ControlAutomationPeer.CreatePeerForElement(new Probe()).GetClassName(),
                ControlAutomationPeer.CreatePeerForElement(new Grid()).GetClassName());
        });

        Assert.AreEqual(" ", probe);
        Assert.AreEqual(OperatingSystem.IsLinux() ? " " : "Grid", grid);
    }

    private static string FirstNames(Window window)
    {
        window.Show();
        Dispatcher.UIThread.RunJobs();
        IReadOnlyList<AutomationPeer> children = ControlAutomationPeer.CreatePeerForElement(window).GetChildren();
        bool chrome = children.Any(child => child.GetName() == AppWindowAutomationPeer.ChromeClass);
        window.Close();
        return children.Count == 0 ? "empty" : $"chrome {chrome}";
    }

    private static int Read(string surface, AutomationPeer peer, List<string> faults)
    {
        int read = 1;
        string[] said = [peer.GetName(), peer.GetHelpText(), peer.GetProvider<IValueProvider>()?.Value ?? string.Empty];
        faults.AddRange(said.Where(IsInternal).Select(text => $"{surface}: {peer.GetAutomationControlType()} {peer.GetAutomationId()} says \"{text}\""));
        foreach (AutomationPeer child in peer.GetChildren())
        {
            read += Read(surface, child, faults);
        }

        return read;
    }

    private static bool IsInternal(string said) =>
        !s_words.Contains(said.Trim()) && (CodeWord().IsMatch(said.Trim()) || CodePath().IsMatch(said));

    // One word with capitals inside it, as a class or a control is named.
    [GeneratedRegex("^[A-Z][a-z0-9]+(?:[A-Z][a-z0-9]*)+$", RegexOptions.CultureInvariant)]
    private static partial Regex CodeWord();

    [GeneratedRegex(@"\bPART_|\b(?:Avalonia|PaperRoute|ManuscriptPipeline|System)\.[A-Z][A-Za-z]+\b", RegexOptions.CultureInvariant)]
    private static partial Regex CodePath();

    private sealed class Probe : Control;
}
