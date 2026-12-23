using System.Text.RegularExpressions;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Insights;
using PaperRoute.Desktop.Reports;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.ManuscriptPage.Authors;
using PaperRoute.Desktop.Tests.Styles;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.Reports;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests;

// What a screen reader is told a control is (#587, MACKEYS 7): every strip of
// tabs says tab, the rows of the Pipeline Report's list are one check box
// each, and the two buttons of a number box have today's names.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed partial class ScreenReaderKindTests : StorageCheckedTests
{
    // Avalonia 12.1.6's TabStrip is a list to every screen reader and its
    // TabStripItem a row of it: a strip of the app is a ShelfTabStrip, whose
    // items say tab, with the override that makes the strip a set of them.
    [TestMethod]
    public void EveryTabStripInTheAppSaysTab()
    {
        var found = new List<string>();
        int strips = 0;
        foreach (string file in Directory.EnumerateFiles(TokenFile.AxamlRoot, "*.axaml", SearchOption.AllDirectories))
        {
            foreach (Match strip in Strips().Matches(File.ReadAllText(file)))
            {
                strips++;
                if (!strip.Value.Contains("ShelfTabStrip", StringComparison.Ordinal) || !strip.Value.Contains("AutomationProperties.ControlTypeOverride=\"Tab\"", StringComparison.Ordinal))
                {
                    found.Add(Path.GetFileName(file) + ": " + strip.Value.ReplaceLineEndings(" "));
                }
            }
        }

        Assert.IsGreaterThanOrEqualTo(5, strips, "The scan found too few strips to be right.");
        Assert.IsEmpty(found, string.Join(Environment.NewLine, found));
    }

    [TestMethod]
    public void ASubmissionsThreeTabsAreTabs()
    {
        using var session = new AuthorsTestSession([OpenEditors.Paper()], OpenEditors.People());
        string found = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            window.Go(new PageRequest(PageKey.Manuscript, session.Manuscripts[0].Id, SubmissionsSection.SectionKey));
            AutomationPeer strip = ControlAutomationPeer.CreatePeerForElement(window.Part<TabStrip>("DetailTabs"));
            return $"{strip.GetAutomationControlType()} \"{strip.GetName()}\": " + string.Join(", ", Within(strip).Where(peer => peer is ListItemAutomationPeer || peer.GetAutomationControlType() == AutomationControlType.TabItem).Select(tab => $"{tab.GetAutomationControlType()} \"{tab.GetName()}\""));
        });

        Assert.AreEqual(
            $"Tab \"{SubmissionsSection.DetailTabsName}\": TabItem \"Editorial History\", TabItem \"Reviewer Responses\", TabItem \"Correspondence & Files\"",
            found);
    }

    // macOS lists every child of a peer, the parts marked Raw too, so a row
    // that is itself the check box has none.
    [TestMethod]
    public void AManuscriptOfThePipelineReportIsOneCheckBox()
    {
        using var session = new MemorySession([Papers.Paper("A Study Shown"), Papers.Paper("A Study Left Out")], Papers.Today);
        string found = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            Assert.IsTrue(board.Shell.Navigator.GoAsync(PageRequest.ForPage(PageKey.Insights)).GetAwaiter().GetResult());
            Dispatcher.UIThread.RunJobs();
            InsightsView view = board.Window.GetVisualDescendants().OfType<InsightsView>().Single(shown => shown.IsEffectivelyVisible);
            board.Click(view.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "PipelineReport"));
            Dispatcher.UIThread.RunJobs();
            ReportChoiceList list = view.GetVisualDescendants().OfType<ReportChoiceList>().Single();
            list.Items.OfType<ReportChoice>().Single(choice => choice.Title == "A Study Left Out").IsChosen = false;
            Dispatcher.UIThread.RunJobs();
            AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(list);
            return string.Join(Environment.NewLine, Within(peer).OfType<ReportChoiceAutomationPeer>().Select(child => $"{child.GetAutomationControlType()} \"{child.GetName()}\" {child.GetProvider<IToggleProvider>()?.ToggleState}, {child.GetChildren().Count} inside"));
        });

        Assert.AreEqual(string.Join(Environment.NewLine, "CheckBox \"A Study Left Out\" Off, 0 inside", "CheckBox \"A Study Shown\" On, 0 inside"), found);
    }

    // The same for every list of the app whose rows are check boxes: the
    // peer that says so also says that nothing is inside it.
    [TestMethod]
    public void EveryRowThatIsACheckBoxHoldsNothing()
    {
        string source = Path.Combine(AppContext.BaseDirectory, "Source");
        string[] peers = [.. Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories).Where(file => CheckBoxPeers().IsMatch(File.ReadAllText(file)))];
        string[] missing =
        [
            .. peers
                .Where(file => CheckBoxPeers().Count(File.ReadAllText(file)) != EmptyPeers().Count(File.ReadAllText(file)))
                .Select(file => Path.GetFileName(file)),
        ];

        Assert.IsGreaterThanOrEqualTo(2, peers.Length, "The report's list and the Stage panel's were not found under " + source + ".");
        Assert.AreEqual(string.Empty, string.Join(", ", missing), "macOS would read these rows twice.");
    }

    // Today's number box names its two buttons Up and Down
    // (NumericUpDown's own names).
    [TestMethod]
    public void TheButtonsOfANumberBoxAreNamedUpAndDown()
    {
        (string[] names, decimal? raised) = Headless.Run(() =>
        {
            var box = new NumericUpDown { Value = 3, Increment = 1 };
            var window = new Window { Content = box, Width = 300, Height = 120 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            RepeatButton[] buttons = [.. box.GetVisualDescendants().OfType<RepeatButton>()];
            string[] read = [.. buttons.Select(button => ControlAutomationPeer.CreatePeerForElement(button).GetName())];
            RepeatButton? up = buttons.FirstOrDefault(button => ControlAutomationPeer.CreatePeerForElement(button).GetName() == "Up");
            up?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            decimal? value = box.Value;
            window.Close();
            return (read, value);
        });

        CollectionAssert.AreEquivalent(new[] { "Up", "Down" }, names);
        Assert.AreEqual(4m, raised, "The button named Up does not raise the number.");
    }

    // Every peer under one, as deep as they go.
    private static IEnumerable<AutomationPeer> Within(AutomationPeer peer) =>
        peer.GetChildren().SelectMany(child => Within(child).Prepend(child));

    [GeneratedRegex(@"GetAutomationControlTypeCore\(\) => AutomationControlType\.CheckBox;", RegexOptions.CultureInvariant)]
    private static partial Regex CheckBoxPeers();

    [GeneratedRegex(@"GetChildrenCore\(\) => \[\];", RegexOptions.CultureInvariant)]
    private static partial Regex EmptyPeers();

    [GeneratedRegex(@"<(?:\w+:)?(?:Shelf)?TabStrip(?:Item)?\s[^>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex Strips();
}
