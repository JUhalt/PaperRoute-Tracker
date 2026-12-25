using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Journals;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Journals;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Journals;

// The journal's Readiness Checklist and Facts and Metrics in the app's own
// window (#431, JOURNALROWS), shown headless on the example written to the
// test's own folder: both sections and their rows named for a screen reader
// in Light and in Dark, each metric's definition as its description; and the
// keyboard: Add Requirement and Add Metric put it in the new row, Enter keeps
// a row, Esc drops what was typed in it, and Save writes the checklist and the
// metric to the journal library on disk, read back by a fresh session.
[TestClass]
public sealed class JournalRowsViewTests : StorageCheckedTests
{
    private const string Letters = "Fictional Psychological Letters";
    private const string OpenPsychology = "Fictional Open Psychology";

    // The core's clock on the example's day, so its facts read as checked
    // 12 days ago and a new metric's year is the example's last year.
    private static readonly DateTimeOffset Noon = new(LargeLibraryFixture.Today.AddHours(12), TimeSpan.Zero);

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialJournalRows-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Left for the system's temporary-file clean-up.
        }
        catch (UnauthorizedAccessException)
        {
            // Left for the system's temporary-file clean-up.
        }
    }

    // The example's Letters: the two sections under level-3 headings, the
    // checklist's intro, count and three rows (each named with its line and
    // details, its buttons named with the requirement), the facts in their
    // groups; Open Psychology's metrics with their definitions as their
    // screen-reader descriptions, and the example's sources line.
    [TestMethod]
    public void TheSectionsAndTheirRowsAreNamedInLightAndDark()
    {
        using var clock = new FixedClock(Noon);
        foreach (ThemeVariant variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            using DiskLibrarySession session = OpenExample();
            Headless.Run(() =>
            {
                using BoardWindow window = BoardWindow.Show(session, variant);
                JournalsView view = ShowJournals(window);
                var page = (JournalsViewModel)view.DataContext!;
                Select(page, Letters);

                TextBlock checklist = Find<TextBlock>(view, "ChecklistHeading");
                Assert.AreEqual("Readiness Checklist", checklist.Text);
                Assert.AreEqual(3, AutomationProperties.GetHeadingLevel(checklist));
                Assert.AreEqual(RequirementsEditor.Intro, Find<TextBlock>(view, "ChecklistIntro").Text);
                Assert.AreEqual("3 reusable requirements.", Find<TextBlock>(view, "ChecklistCount").Text);
                ItemsControl list = Find<ItemsControl>(view, "RequirementList");
                Assert.AreEqual("Checklist requirements", AutomationProperties.GetName(list));
                List<TextBlock> lines = Named<TextBlock>(list, "RequirementLine");
                CollectionAssert.AreEqual(
                    new[] { "Required  •  General  —  Cover letter", "Required  •  General  —  Word count under 5,000", "Required  •  General  —  Data availability statement" },
                    lines.Select(line => line.Text).ToArray());
                CollectionAssert.AreEqual(
                    new[] { "Edit Cover letter", "Edit Word count under 5,000", "Edit Data availability statement" },
                    Named<Button>(list, "EditRequirement").Select(button => AutomationProperties.GetName(button)).ToArray());
                Assert.AreEqual("Move Cover letter up", AutomationProperties.GetName(Named<Button>(list, "MoveRequirementUp")[0]));
                Assert.IsFalse(Named<Button>(list, "MoveRequirementUp")[0].IsEffectivelyEnabled, "The first requirement does not move up.");
                Assert.IsTrue(Find<Button>(view, "AddRequirement").IsEffectivelyEnabled);

                TextBlock facts = Find<TextBlock>(view, "FactsHeading");
                Assert.AreEqual("Facts and Metrics", facts.Text);
                Assert.AreEqual(3, AutomationProperties.GetHeadingLevel(facts));
                Assert.IsTrue(Find<TextBlock>(view, "OpenFactsGroup").IsEffectivelyVisible);
                Assert.AreEqual("From open indexes", Find<TextBlock>(view, "OpenFactsGroup").Text);
                Assert.AreEqual("Entered by you", Find<TextBlock>(view, "YourFactsGroup").Text);
                Assert.AreEqual("Fictional facts for the example library.", Find<TextBlock>(view, "FactsSources").Text);
                Assert.IsFalse(Find<TextBlock>(view, "FactsStale").IsEffectivelyVisible, "The example's facts were checked 12 days ago.");
                Assert.AreEqual(JournalFactCatalog.DoraNote, Find<TextBlock>(view, "DoraNote").Text);
                Assert.IsTrue(Find<Button>(view, "AddMetric").IsEffectivelyEnabled);

                Select(page, OpenPsychology);
                ItemsControl yours = Find<ItemsControl>(view, "YourFactList");
                List<TextBlock> values = Named<TextBlock>(yours, "FactValue");
                CollectionAssert.AreEqual(new[] { "3.1", "About 30%" }, values.Select(value => value.Text).ToArray());
                Assert.AreEqual("CiteScore, 3.1, Example, " + (LargeLibraryFixture.Today.Year - 1), AutomationProperties.GetName(values[0]));
                Assert.AreEqual(JournalFactCatalog.Find(JournalFactCatalog.CiteScore)!.Definition, AutomationProperties.GetHelpText(values[0]), "The definition is the screen reader's description.");
                Assert.AreEqual(JournalFactCatalog.Find(JournalFactCatalog.CiteScore)!.Definition, ToolTip.GetTip(values[0]), "And the tooltip.");

                // What a screen reader is given (the controls' own peers): the
                // value is read as its text, with the definition as its
                // description; so are the metric's Edit and Remove.
                AutomationPeer valuePeer = ControlAutomationPeer.CreatePeerForElement(values[0]);
                Assert.IsTrue(valuePeer.IsControlElement(), "The value is an element a screen reader reaches.");
                Assert.AreEqual("3.1", valuePeer.GetName());
                Assert.AreEqual(JournalFactCatalog.Find(JournalFactCatalog.CiteScore)!.Definition, valuePeer.GetHelpText());
                AutomationPeer editPeer = ControlAutomationPeer.CreatePeerForElement(Named<Button>(yours, "EditMetric")[0]);
                Assert.AreEqual("Edit CiteScore", editPeer.GetName());
                Assert.AreEqual(JournalFactCatalog.Find(JournalFactCatalog.CiteScore)!.Definition, editPeer.GetHelpText());

                // Today's list's column names, over the rows.
                Grid columns = Find<Grid>(view, "FactsColumns");
                Assert.IsTrue(columns.IsEffectivelyVisible);
                CollectionAssert.AreEqual(
                    new[] { "Fact", "Value", "Source", "Year or checked" },
                    columns.Children.OfType<TextBlock>().Select(name => name.Text).ToArray());
                Assert.AreEqual("Edit CiteScore", AutomationProperties.GetName(Named<Button>(yours, "EditMetric")[0]));
                Assert.HasCount(6, Named<TextBlock>(Find<ItemsControl>(view, "OpenFactList"), "FactValue"));
                return true;
            });
        }
    }

    // The journal's links under its name and a fact's value that opens its
    // page: buttons the keyboard reaches and Enter opens, each with its
    // address as its tooltip; a fact without an address stays text.
    [TestMethod]
    public void TheLinksOpenFromTheKeyboard()
    {
        MemorySession session = JournalRowBooks.Library(out JournalRecord delta);
        delta.AimsScopeUrl = "https://delta.example/aims";
        delta.EditorialBoardUrl = "https://delta.example/board";
        delta.Facts.Single(fact => fact.Year == 2025).Url = "https://scores.example/delta";
        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            JournalsView view = ShowJournals(window);
            var page = (JournalsViewModel)view.DataContext!;
            var launcher = new RecordingLauncher();
            page.Platform = launcher;
            Select(page, "Delta Letters");

            ItemsControl links = Find<ItemsControl>(view, "MoreLinks");
            Assert.IsTrue(links.IsEffectivelyVisible);
            Assert.AreEqual("The journal's links", AutomationProperties.GetName(links));
            List<Button> buttons = Named<Button>(links, "OpenJournalLink");
            CollectionAssert.AreEqual(
                new[] { "Open aims and scope", "Open editorial board" },
                buttons.Select(button => ControlAutomationPeer.CreatePeerForElement(button).GetName()).ToArray());
            Assert.AreEqual("https://delta.example/board", ToolTip.GetTip(buttons[1]));

            ItemsControl yours = Find<ItemsControl>(view, "YourFactList");
            List<Button> facts = Named<Button>(yours, "OpenFact");
            CollectionAssert.AreEqual(new[] { true, false }, facts.Select(button => button.IsEffectivelyVisible).ToArray());
            CollectionAssert.AreEqual(new[] { false, true }, Named<TextBlock>(yours, "FactValue").Select(value => value.IsEffectivelyVisible).ToArray());
            Assert.AreEqual("Open CiteScore, 3.1, Scopus (Elsevier), 2025", ControlAutomationPeer.CreatePeerForElement(facts[0]).GetName());
            Assert.AreEqual("https://scores.example/delta", ToolTip.GetTip(facts[0]));

            foreach (Button button in new[] { buttons[1], facts[0] })
            {
                button.Focus(NavigationMethod.Tab);
                Assert.AreSame(button, window.Focused());
                Keyboard.Press(window.Window, Key.Enter);
                Dispatcher.UIThread.RunJobs();
            }

            CollectionAssert.AreEqual(new[] { new Uri("https://delta.example/board"), new Uri("https://scores.example/delta") }, launcher.Opened);
            return true;
        });
    }
    // The keyboard, then the disk: Add Requirement opens a row with the
    // keyboard in its title; Enter with no title keeps it open with today's
    // words; Enter keeps it once typed; Esc drops an edit; Add Metric opens a
    // row on its metric, Enter in the value keeps it; Save writes both, and a
    // fresh session reads them back from authors.json.
    [TestMethod]
    public void TheKeyboardEditsTheRowsAndSaveWritesThemToDisk()
    {
        using var clock = new FixedClock(Noon);
        string root = WriteExample();
        using DiskLibrarySession session = Open(root);
        Guid lettersId = session.AuthorLibrary!.Journals.Single(journal => journal.Name == Letters).Id;
        int people = session.AuthorLibrary.Authors.Count;

        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            JournalsView view = ShowJournals(window);
            var page = (JournalsViewModel)view.DataContext!;
            Select(page, Letters);
            ItemsControl list = Find<ItemsControl>(view, "RequirementList");

            ClickInView(window, Find<Button>(view, "AddRequirement"));
            Dispatcher.UIThread.RunJobs();
            TextBox title = Named<TextBox>(list, "RequirementTitleBox").Single(box => box.IsEffectivelyVisible);
            Assert.AreSame(title, window.Focused(), "Add Requirement puts the keyboard in the new row's title.");
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(RequirementsEditor.TitleRequired, Named<TextBlock>(list, "RequirementProblem").Single(line => line.IsEffectivelyVisible).Text);
            Assert.AreSame(title, window.Focused(), "The keyboard stays in the title.");
            Keyboard.Type(window.Window, "Ethics statement");
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.IsNull(page.Editor.Requirements.Open, "Enter kept the requirement.");
            Assert.AreEqual("Required  •  General  —  Ethics statement", Named<TextBlock>(list, "RequirementLine")[^1].Text);
            Assert.AreSame(Named<Button>(list, "EditRequirement")[^1], window.Focused(), "The keyboard is on the kept row.");
            Assert.AreEqual("4 reusable requirements.", Find<TextBlock>(view, "ChecklistCount").Text);

            ClickInView(window, Named<Button>(list, "EditRequirement")[0]);
            Dispatcher.UIThread.RunJobs();
            Keyboard.Type(window.Window, " (signed)");
            window.Press(Key.Escape);
            Dispatcher.UIThread.RunJobs();
            Assert.IsNull(page.Editor.Requirements.Open, "Esc closed the row.");
            Assert.AreEqual("Required  •  General  —  Cover letter", Named<TextBlock>(list, "RequirementLine")[0].Text, "Esc dropped what was typed.");
            Assert.IsTrue(page.Editor.IsEdited, "Esc in a row keeps the journal's other edits.");

            ClickInView(window, Find<Button>(view, "AddMetric"));
            Dispatcher.UIThread.RunJobs();
            ItemsControl yours = Find<ItemsControl>(view, "YourFactList");
            Assert.AreSame(Named<ComboBox>(yours, "MetricBox").Single(box => box.IsEffectivelyVisible), window.Focused(), "Add Metric puts the keyboard on the metric.");
            TextBox value = Named<TextBox>(yours, "MetricValueBox").Single(box => box.IsEffectivelyVisible);
            value.Focus(NavigationMethod.Tab);
            Keyboard.Type(window.Window, "2.5");

            // The Year: last year at first, as today's metric window starts;
            // the number box's own text box is named Year, and a year typed
            // into it is kept by Enter there.
            Assert.AreEqual(LargeLibraryFixture.Today.Year - 1, (int)page.Editor.Metrics.OpenRow!.Year!.Value);
            TextBox year = Named<NumericUpDown>(yours, "MetricYearBox").Single(box => box.IsEffectivelyVisible).GetVisualDescendants().OfType<TextBox>().First();
            Assert.AreEqual("Year", AutomationProperties.GetName(year));
            year.Focus(NavigationMethod.Tab);
            year.SelectAll();
            Dispatcher.UIThread.RunJobs();
            Keyboard.Type(window.Window, (LargeLibraryFixture.Today.Year - 2).ToString(System.Globalization.CultureInfo.InvariantCulture));
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.IsNull(page.Editor.Metrics.OpenRow, "Enter kept the metric.");

            ClickInView(window, Find<Button>(view, "SaveJournal"));
            Assert.IsTrue(BoardWindow.WaitFor(() => !session.IsWorking && !page.IsSaving && !page.Editor.IsEdited, TimeSpan.FromSeconds(30)), "Save wrote the journal.");
            return true;
        });

        using DiskLibrarySession again = Open(root);
        JournalRecord read = again.AuthorLibrary!.Journals.Single(journal => journal.Id == lettersId);
        CollectionAssert.AreEqual(
            new[] { "Cover letter", "Word count under 5,000", "Data availability statement", "Ethics statement" },
            read.ReadinessChecklistTemplate.Select(item => item.Title).ToArray());
        CollectionAssert.AreEqual(new[] { 10, 20, 30, 40 }, read.ReadinessChecklistTemplate.Select(item => item.SortOrder).ToArray());
        Assert.IsTrue(read.ReadinessChecklistTemplate[^1].IsRequired);
        JournalFact metric = read.Facts.Single(fact => fact.Key == JournalFactCatalog.Jif);
        Assert.AreEqual("2.5", metric.Value);
        Assert.AreEqual("Clarivate Journal Citation Reports", metric.Source);
        Assert.AreEqual(LargeLibraryFixture.Today.Year - 2, metric.Year, "The year typed.");
        Assert.IsTrue(metric.EnteredByYou);
        Assert.HasCount(4, read.Facts, "The example's three facts and the new metric.");
        Assert.HasCount(people, again.AuthorLibrary.Authors, "The people are kept.");
    }

    // The keys of an open metric row stay the row's. Esc with the metric list
    // dropped down closes only the list, as today's metric window's did: the
    // row and what was typed in it stay. Esc in the Year's own text box drops
    // the row and nothing else of the journal's edits. A year typed outside
    // the box's range is brought into it. And a year typed and not yet
    // entered is the year the journal's Save writes (the Save key leaves the
    // keyboard where it is), read back from disk.
    [TestMethod]
    public void KeysInAnOpenMetricRowStayTheRows()
    {
        using var clock = new FixedClock(Noon);
        string root = WriteExample();
        using DiskLibrarySession session = Open(root);
        Guid lettersId = session.AuthorLibrary!.Journals.Single(journal => journal.Name == Letters).Id;
        int typedYear = LargeLibraryFixture.Today.Year - 3;

        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            JournalsView view = ShowJournals(window);
            var page = (JournalsViewModel)view.DataContext!;
            Select(page, Letters);
            page.Editor.Notes = "A note typed before the metric.";
            ItemsControl yours = Find<ItemsControl>(view, "YourFactList");

            ClickInView(window, Find<Button>(view, "AddMetric"));
            Dispatcher.UIThread.RunJobs();
            ComboBox metric = Named<ComboBox>(yours, "MetricBox").Single(box => box.IsEffectivelyVisible);
            Named<TextBox>(yours, "MetricValueBox").Single(box => box.IsEffectivelyVisible).Focus(NavigationMethod.Tab);
            Keyboard.Type(window.Window, "2.5");
            metric.Focus(NavigationMethod.Tab);
            window.Press(Key.Down, RawInputModifiers.Alt);
            Assert.IsTrue(metric.IsDropDownOpen, "Alt+Down dropped the metric list down.");
            window.Press(Key.Down);
            window.Press(Key.Escape);
            Assert.IsFalse(metric.IsDropDownOpen, "Esc closed the list.");
            Assert.IsNotNull(page.Editor.Metrics.OpenRow, "Esc in the dropped-down list keeps the row open.");
            Assert.AreEqual("2.5", page.Editor.Metrics.OpenRow!.Value, "And what was typed in it.");
            Assert.AreEqual(JournalFactCatalog.Jif, page.Editor.Metrics.OpenRow.Choice!.Key, "The list closed on the metric it opened on.");

            TextBox year = Named<NumericUpDown>(yours, "MetricYearBox").Single(box => box.IsEffectivelyVisible).GetVisualDescendants().OfType<TextBox>().First();
            year.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Escape);
            Assert.IsNull(page.Editor.Metrics.OpenRow, "Esc in the Year dropped the row.");
            Assert.AreEqual("A note typed before the metric.", page.Editor.Notes, "Esc in a row drops only the row.");
            Assert.IsTrue(page.Editor.IsEdited);

            ClickInView(window, Find<Button>(view, "AddMetric"));
            Dispatcher.UIThread.RunJobs();
            Named<TextBox>(yours, "MetricValueBox").Single(box => box.IsEffectivelyVisible).Focus(NavigationMethod.Tab);
            Keyboard.Type(window.Window, "2.5");
            year = Named<NumericUpDown>(yours, "MetricYearBox").Single(box => box.IsEffectivelyVisible).GetVisualDescendants().OfType<TextBox>().First();
            year.Focus(NavigationMethod.Tab);
            year.SelectAll();
            Dispatcher.UIThread.RunJobs();
            Keyboard.Type(window.Window, "1850");
            Assert.AreEqual(1900m, page.Editor.Metrics.OpenRow!.Year, "A year before 1900 is brought to 1900, as today's year box did.");
            year.SelectAll();
            Dispatcher.UIThread.RunJobs();
            Keyboard.Type(window.Window, typedYear.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.AreSame(year, window.Focused(), "The keyboard is still in the Year.");
            Task save = ((ISavingPage)page).SaveAsync();
            Assert.IsTrue(BoardWindow.WaitFor(() => save.IsCompleted && !session.IsWorking && !page.IsSaving && !page.Editor.IsEdited, TimeSpan.FromSeconds(30)), "Save wrote the journal.");
            return true;
        });

        using DiskLibrarySession again = Open(root);
        JournalRecord read = again.AuthorLibrary!.Journals.Single(journal => journal.Id == lettersId);
        Assert.AreEqual(typedYear, read.Facts.Single(fact => fact.Key == JournalFactCatalog.Jif).Year, "The year typed, not the year the row opened on.");
        Assert.AreEqual("A note typed before the metric.", read.Notes);
    }

    // Esc after a kept metric (#587): the first Esc a person presses to be
    // done with the row must not take the metric, and the journal's other
    // edits, with it. It asks; Discard drops them, and the keyboard stays on
    // the page.
    [TestMethod]
    public void EscAfterAKeptMetricAsksBeforeItDropsTheEdit()
    {
        using var clock = new FixedClock(Noon);
        using DiskLibrarySession session = OpenExample();

        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            JournalsView view = ShowJournals(window);
            var page = (JournalsViewModel)view.DataContext!;
            Select(page, Letters);
            page.Editor.Notes = "A note typed before the metric.";
            ItemsControl yours = Find<ItemsControl>(view, "YourFactList");
            int saved = yours.ItemCount;

            ClickInView(window, Find<Button>(view, "AddMetric"));
            Dispatcher.UIThread.RunJobs();
            Named<TextBox>(yours, "MetricValueBox").Single(box => box.IsEffectivelyVisible).Focus(NavigationMethod.Tab);
            Keyboard.Type(window.Window, "2.5");
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.IsNull(page.Editor.Metrics.OpenRow, "Enter kept the metric.");
            Assert.AreEqual(saved + 1, yours.ItemCount);
            Control? before = window.Focused() as Control;
            Assert.IsTrue(before is not null && view.IsVisualAncestorOf(before), "The keyboard is on the page.");

            window.Press(Key.Escape);
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(saved + 1, yours.ItemCount, "Esc keeps the metric.");
            Assert.AreEqual("A note typed before the metric.", page.Editor.Notes, "And the journal's other edits.");
            Assert.IsTrue(page.Editor.IsEdited);
            Assert.AreSame(before, window.Focused(), "The keyboard stays where it was.");

            JournalsViewTests.DiscardInNotice(window);
            Assert.IsFalse(page.Editor.IsEdited, "Discard drops the edits.");
            Assert.AreEqual(saved, yours.ItemCount);
            Assert.IsTrue(window.Focused() is Control after && view.IsVisualAncestorOf(after), $"The keyboard is on the page after Discard (it is on {window.Focused()}).");
            return true;
        });
    }

    // Cancel drops the edits at once, as its name says, and the keyboard
    // stays on it.
    [TestMethod]
    public void CancelDropsTheEditWithoutAsking()
    {
        using var clock = new FixedClock(Noon);
        using DiskLibrarySession session = OpenExample();

        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            JournalsView view = ShowJournals(window);
            var page = (JournalsViewModel)view.DataContext!;
            Select(page, Letters);
            page.Editor.Notes = "A note nobody wants.";
            Button cancel = Find<Button>(view, "CancelJournal");
            cancel.Focus(NavigationMethod.Tab);
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.IsFalse(page.Editor.IsEdited, "Cancel dropped the edits.");
            Assert.AreSame(cancel, window.Focused());
            return true;
        });
    }

    // A metric that cannot be kept puts the keyboard in the box to correct:
    // the link refused, as today's metric window did; and at the journal's
    // Save the first box left empty.
    [TestMethod]
    public void AMetricThatCannotBeKeptPutsTheKeyboardInTheBoxToCorrect()
    {
        using var clock = new FixedClock(Noon);
        using DiskLibrarySession session = OpenExample();

        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            JournalsView view = ShowJournals(window);
            var page = (JournalsViewModel)view.DataContext!;
            Select(page, Letters);
            ItemsControl yours = Find<ItemsControl>(view, "YourFactList");
            ClickInView(window, Find<Button>(view, "AddMetric"));
            Dispatcher.UIThread.RunJobs();
            TextBox value = Named<TextBox>(yours, "MetricValueBox").Single(box => box.IsEffectivelyVisible);
            TextBox link = Named<TextBox>(yours, "MetricUrlBox").Single(box => box.IsEffectivelyVisible);

            ClickInView(window, Find<Button>(view, "SaveJournal"));
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(MetricsEditor.MetricIncomplete, page.Editor.Metrics.OpenRow!.Problem);
            Assert.AreSame(value, window.Focused(), "Save stopped on the empty Value.");
            Keyboard.Type(window.Window, "2.5");

            link.Focus(NavigationMethod.Tab);
            Keyboard.Type(window.Window, "ftp://example.org");
            value.Focus(NavigationMethod.Tab);
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual("Where you found it must be a valid http:// or https:// address.", page.Editor.Metrics.OpenRow!.Problem);
            Assert.AreSame(link, window.Focused(), "The keyboard is in the link refused.");
            return true;
        });
    }

    // A text box's own menu (cut, copy, paste) keeps its keys too: Esc in it
    // closes the menu, and neither the open row nor the journal's other edits
    // are dropped.
    [TestMethod]
    public void EscInABoxsOwnMenuClosesOnlyTheMenu()
    {
        using var clock = new FixedClock(Noon);
        using DiskLibrarySession session = OpenExample();

        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            JournalsView view = ShowJournals(window);
            var page = (JournalsViewModel)view.DataContext!;
            Select(page, Letters);
            page.Editor.Notes = "A note typed before the metric.";
            ItemsControl yours = Find<ItemsControl>(view, "YourFactList");

            ClickInView(window, Find<Button>(view, "AddMetric"));
            Dispatcher.UIThread.RunJobs();
            TextBox value = Named<TextBox>(yours, "MetricValueBox").Single(box => box.IsEffectivelyVisible);
            value.Focus(NavigationMethod.Tab);
            Keyboard.Type(window.Window, "2.5");
            Assert.IsNotNull(value.ContextFlyout, "A text box has its own menu.");
            value.ContextFlyout!.ShowAt(value);
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(value.ContextFlyout.IsOpen, "The box's menu opened.");
            if (!InAPopup(window.Focused()))
            {
                window.Press(Key.Down);
            }

            if (!InAPopup(window.Focused()))
            {
                MenuFlyoutPresenter menu = window.Window.GetVisualDescendants().OfType<MenuFlyoutPresenter>().Single();
                (menu.GetVisualDescendants().OfType<MenuItem>().FirstOrDefault(item => item.IsEffectivelyEnabled) ?? (Control)menu).Focus(NavigationMethod.Directional);
                Dispatcher.UIThread.RunJobs();
            }

            Assert.IsTrue(InAPopup(window.Focused()), $"The keyboard is in the menu (it is on {window.Focused()}).");
            window.Press(Key.Escape);
            Assert.IsFalse(value.ContextFlyout.IsOpen, "Esc closed the menu.");
            Assert.IsNotNull(page.Editor.Metrics.OpenRow, "Esc in a box's menu keeps the row open.");
            Assert.AreEqual("2.5", page.Editor.Metrics.OpenRow!.Value);
            Assert.AreEqual("A note typed before the metric.", page.Editor.Notes, "And the journal's other edits.");
            return true;
        });
    }

    private static bool InAPopup(object? focused) =>
        focused is Avalonia.Visual visual &&
        visual.GetSelfAndVisualAncestors().Any(ancestor => ancestor is Avalonia.Controls.Primitives.PopupRoot or Avalonia.Controls.Primitives.OverlayPopupHost);

    // A click on a control the panel may have scrolled out of view: shown
    // first, as a person scrolls to it.
    private static void ClickInView(BoardWindow window, Control control)
    {
        control.BringIntoView();
        window.Window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.Click(control);
    }

    // The example written to this test's folder.
    private string WriteExample()
    {
        string root = Path.Combine(_root, "example-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        LargeLibraryFixture.WriteExample(root);
        return root;
    }

    // The trial's session over that folder, read on the test thread before
    // any window is made.
    private static DiskLibrarySession Open(string root)
    {
        var session = new DiskLibrarySession(
            Path.Combine(root, "data"),
            Path.Combine(root, "library"),
            root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    private DiskLibrarySession OpenExample() => Open(WriteExample());

    private static void Select(JournalsViewModel page, string name)
    {
        page.SelectedRow = page.Rows.Single(row => row.Text.EndsWith(name, StringComparison.Ordinal));
        Dispatcher.UIThread.RunJobs();
    }

    // The Journals page, opened as the rail opens it.
    private static JournalsView ShowJournals(BoardWindow window)
    {
        Task<bool> go = window.Shell.Navigator.GoAsync(PageRequest.ForPage(PageKey.Journals));
        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(go.IsCompletedSuccessfully && go.Result, "The navigator showed the Journals page.");
        return window.Window.GetVisualDescendants().OfType<JournalsView>().Single(view => view.IsEffectivelyVisible);
    }

    private static T Find<T>(JournalsView view, string name)
        where T : Control =>
        view.FindControl<T>(name) ?? throw new AssertFailedException($"The Journals page has no {typeof(T).Name} named {name}.");

    // The controls of one name in a list's rows, in the rows' order.
    private static List<T> Named<T>(ItemsControl list, string name)
        where T : Control =>
        [.. list.GetVisualDescendants().OfType<T>().Where(control => control.Name == name)];
}
