using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Insights;
using PaperRoute.Desktop.Reports;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.RouteMap;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Insights;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Route;
using PaperRoute.ViewModels.Reports;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Reports;

// Build 18 (#433, REPORT) in the window: the Pipeline Report opened from
// the Insights page and the Route Report from the manuscript page's More
// menu, shown by the app's own shell over the example library, which is
// written to a folder of the test's own and read through the session
// (DiskLibrarySession). Each report in Light, in Dark and in the four
// contrast themes: its parts found and named, the preview's words those of
// the core's page, the keyboard in the panel, and Save Report... writing
// the core's page into the test's folder through the window's picker (a
// stand-in: no system dialog is shown and no browser is started), read back
// from the disk. A save writes that folder only, under the assembly's
// storage guard.
[TestClass]
public sealed class ReportViewTests : StorageCheckedTests
{
    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-ReportView-" + Guid.NewGuid().ToString("N"));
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

    // Pipeline Report... on the Insights page: the panel in place of the
    // figures, with the window's parts (ReportForm.vb:61-132) each named;
    // the keyboard on the list's first manuscript, where Space clears and
    // sets its check and the preview follows; the preview's words the core's
    // page's; and Save Report... writing that page, after which the panel
    // has closed, the page says so and the keyboard is back on the button.
    [TestMethod]
    [DataRow("Light")]
    [DataRow("Dark")]
    [DataRow("hc1")]
    [DataRow("hc2")]
    [DataRow("hcblack")]
    [DataRow("hcwhite")]
    public void ThePipelineReportOpensOnTheInsightsPageAndSaves(string theme)
    {
        ThemeCase themeCase = ThemeCase.All.Single(known => known.Name == theme);
        using DiskLibrarySession session = OpenExample();
        List<Manuscript> listed = [.. session.Manuscripts.OrderBy(item => item.Location).ThenBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase)];
        List<Manuscript> pipeline = [.. listed.Where(item => item.Location == ManuscriptLocation.Pipeline)];
        List<Manuscript> flipped = [.. listed.Where(item => ReferenceEquals(item, listed[0]) != (item.Location == ManuscriptLocation.Pipeline))];
        string preparedBy = (session.AuthorLibrary?.Authors ?? []).FirstOrDefault(author => author.IsMe)?.DisplayName ?? string.Empty;
        string expected = ReportService.PipelineReport(pipeline, LargeLibraryFixture.Today, preparedBy, includeDeadlines: true);
        string target = Path.Combine(_root, "Pipeline in " + theme + ".html");
        var dialogs = new ReportDialogs { Path = target };

        Headless.Run(() =>
        {
            themeCase.Apply(Application.Current!);
            using BoardWindow window = BoardWindow.Show(session);
            window.Shell.WindowDialogs = dialogs;
            InsightsView view = ShowInsights(window);
            var page = (InsightsViewModel)view.DataContext!;
            Button open = Find<Button>(view, "PipelineReport");
            open.Focus(NavigationMethod.Tab);
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            ReportPanelViewModel panel = page.Report ?? throw new AssertFailedException("Pipeline Report... opened no panel.");

            Border host = Find<Border>(view, "ReportPanel");
            Assert.IsTrue(host.IsEffectivelyVisible, "The panel is not shown.");
            Assert.IsFalse(Find<Grid>(view, "Figures").IsEffectivelyVisible, "The figures stayed beside the report.");
            Assert.IsFalse(open.IsEffectivelyVisible, "The button stayed beside its open panel.");
            Assert.IsTrue(Find<TextBlock>(view, "PageTitle").IsEffectivelyVisible, "The page's title went with the figures.");
            Assert.AreEqual("Pipeline Report", AutomationProperties.GetName(host));
            TextBlock title = Find<TextBlock>(view, "ReportTitle");
            Assert.AreEqual(("Pipeline Report", 2), (title.Text, AutomationProperties.GetHeadingLevel(title)));

            Assert.IsTrue(Find<Grid>(view, "ReportSide").IsEffectivelyVisible, "The Pipeline Report has no side.");
            Assert.AreEqual("Include", Find<TextBlock>(view, "IncludeHeading").Text);
            ListBox choices = Find<ListBox>(view, "ReportChoices");
            Assert.AreEqual("Manuscripts in the report", AutomationProperties.GetName(choices));
            List<ListBoxItem> rows = [.. choices.GetVisualDescendants().OfType<ListBoxItem>()];
            CollectionAssert.AreEqual(listed.Select(ReminderService.SafeManuscriptTitle).ToArray(), rows.Select(AutomationProperties.GetName).ToArray());
            CollectionAssert.AreEqual(
                listed.Select(item => (bool?)(item.Location == ManuscriptLocation.Pipeline)).ToArray(),
                rows.Select(row => row.GetVisualDescendants().OfType<CheckBox>().Single().IsChecked).ToArray(),
                "The Pipeline's manuscripts start checked, and no other.");
            CheckBox deadlines = Find<CheckBox>(view, "IncludeDeadlinesBox");
            Assert.AreEqual(("Include the next deadline", "Include the next deadline", (bool?)true), (deadlines.Content as string, AutomationProperties.GetName(deadlines), deadlines.IsChecked));
            Assert.AreEqual(
                "The report never includes notes, correspondence, reviewer comments, files, or contact details. Reminders appear only as \"Reminder\".",
                Find<TextBlock>(view, "PrivacyNote").Text);

            ScrollViewer preview = Find<ScrollViewer>(view, "ReportPreview");
            Assert.AreEqual("Report preview", AutomationProperties.GetName(preview));
            Assert.IsTrue(preview.Focusable && preview.IsTabStop, "The preview is no stop of the keyboard.");
            Assert.AreEqual(ReportPages.BodyText(expected), PreviewText(view), "The preview does not show the words of the core's page.");
            CollectionAssert.AreEqual(
                panel.Document.Blocks.OfType<ReportTable>().SelectMany(table => table.Rows).Select(row => row.Name).ToArray(),
                view.GetVisualDescendants().OfType<Border>().Where(row => row.Classes.Contains("report-row")).Select(AutomationProperties.GetName).ToArray(),
                "Each row of a table is named for a screen reader.");
            CollectionAssert.AreEqual(
                panel.Document.Blocks.OfType<ReportHeading>().Select(heading => heading.Level).ToArray(),
                view.GetVisualDescendants().OfType<TextBlock>().Where(text => text.Classes.Contains("report-heading")).Select(AutomationProperties.GetHeadingLevel).ToArray());
            Assert.IsTrue(view.GetVisualDescendants().OfType<ReportTableView>().All(table => AutomationProperties.GetName(table) is { Length: > 0 }), "A table has no name.");

            CheckBox openAfter = Find<CheckBox>(view, "OpenAfterSavingBox");
            Assert.AreEqual(("Open in my browser after saving, to print or save as PDF", (bool?)true), (openAfter.Content as string, openAfter.IsChecked));
            Button cancel = Find<Button>(view, "ReportCancel");
            Button save = Find<Button>(view, "ReportSave");
            Assert.AreEqual(("Cancel", "Save Report...", true, true), (cancel.Content as string, save.Content as string, save.IsEffectivelyEnabled, save.Classes.Contains("primary")));
            Assert.IsFalse(Find<TextBlock>(view, "ReportMessage").IsVisible || Find<TextBlock>(view, "ReportBusyLine").IsVisible, "A line shows with nothing to say.");

            // The keyboard: on the first manuscript; Space clears and sets
            // its check, and the preview follows after its short wait.
            Assert.AreSame(rows[0], FocusWalk.Focused(window.Window), "The keyboard is not on the list's first manuscript.");
            string withoutTheFirst = ReportService.PipelineReport(flipped, LargeLibraryFixture.Today, preparedBy, includeDeadlines: true);
            window.Press(Key.Space);
            Assert.IsTrue(BoardWindow.WaitFor(() => panel.Html == withoutTheFirst, PageWindow.Limit), "Space did not change the first manuscript's check.");
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(ReportPages.BodyText(panel.Html), PreviewText(view), "The preview did not follow the check.");
            window.Press(Key.Space);
            Assert.IsTrue(BoardWindow.WaitFor(() => panel.Html == expected, PageWindow.Limit), "A second Space did not set the check back.");
            Dispatcher.UIThread.RunJobs();
            IReadOnlyList<Control> stops = FocusWalk.Tab(window.Window, 5);
            CollectionAssert.AreEqual(
                new[] { "Report.IncludeDeadlines", "Report.Preview", "Report.OpenAfterSaving", "Report.Cancel", "Report.Save" },
                stops.Select(PageWindow.Id).ToArray(),
                "Tab does not walk the panel in its order.");

            Easing.WaitUntilSteady(window.Window);
            Pictures.Save(window.Window, "report-pipeline-" + theme, TestContext);

            // Save Report..., the keyboard on it.
            window.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => !page.HasReport, PageWindow.Limit), "Save Report... did not close the panel.");
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual("Saved the pipeline report to Pipeline in " + theme + ".html.", window.Shell.Notice);
            Assert.IsFalse(Find<Panel>(view, "ReportHost").IsEffectivelyVisible, "The panel stayed.");
            Assert.IsTrue(Find<Grid>(view, "Figures").IsEffectivelyVisible, "The figures did not come back.");
            Assert.AreEqual("Insights.PipelineReport", PageWindow.Id(FocusWalk.Focused(window.Window) as Control), "The keyboard is not back on the button.");
        });

        CollectionAssert.AreEqual(new[] { ("Pipeline Report", "PaperRoute-Pipeline-" + LargeLibraryFixture.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + ".html") }, dialogs.Asked);
        CollectionAssert.AreEqual(ReportPages.Bytes(expected), File.ReadAllBytes(target), "The file is not the core's page.");
        CollectionAssert.AreEqual(new[] { target }, dialogs.Opened);
    }

    // Route Report... of the manuscript page's More menu: the page shows its
    // Route section with the panel in place of the route, as tall as the
    // section's room; no list; the preview's words the core's page's, its
    // figures and rows named; Enter saves the core's page; the panel closes,
    // the route shows again, the page says so and the keyboard is on More.
    [TestMethod]
    [DataRow("Light")]
    [DataRow("Dark")]
    [DataRow("hc1")]
    [DataRow("hc2")]
    [DataRow("hcblack")]
    [DataRow("hcwhite")]
    public void TheRouteReportOpensFromTheManuscriptPageAndSaves(string theme)
    {
        ThemeCase themeCase = ThemeCase.All.Single(known => known.Name == theme);
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = RouteSurfaces.Routed(session);
        string expected = ReportService.RouteReport(paper, LargeLibraryFixture.Today);
        string target = Path.Combine(_root, "Route in " + theme + ".html");
        var dialogs = new ReportDialogs { Path = target };

        Headless.Run(() =>
        {
            themeCase.Apply(Application.Current!);
            using PageWindow window = PageWindow.Show(session, paper.Id);
            window.Board.Shell.WindowDialogs = dialogs;
            Assert.AreNotEqual(ManuscriptSectionKeys.Route, window.Page.SelectedSection?.Key, "The page opened on its Route already.");
            Button more = window.Part<Button>("More");
            Assert.IsTrue(more.IsEffectivelyVisible, "The More button is hidden.");
            more.Focus(NavigationMethod.Tab);
            window.Click(more);
            Dispatcher.UIThread.RunJobs();
            var menu = (MenuFlyout)more.Flyout!;
            MenuItem item = menu.Items.OfType<MenuItem>().Single(candidate => candidate.Name == "RouteReport");
            Assert.AreEqual(("Route Report...", true), (item.Header as string, item.IsEffectivelyEnabled));
            Assert.AreSame(window.Page.RouteReportCommand, item.Command, "The item is not the page's command.");
            Assert.AreSame(item, menu.Items.OfType<MenuItem>().First(), "Route Report... is not the menu's first item.");
            item.Command!.Execute(null);
            menu.Hide();
            RouteSection section = window.Page.Sections.OfType<RouteSection>().Single();
            Assert.IsTrue(BoardWindow.WaitFor(() => section.HasReport, PageWindow.Limit), "Route Report... opened no panel.");
            Dispatcher.UIThread.RunJobs();
            ReportPanelViewModel panel = section.Report!;

            Assert.AreEqual(ManuscriptSectionKeys.Route, window.Page.SelectedSection?.Key);
            Assert.IsTrue(window.Part<Panel>("ReportHost").IsEffectivelyVisible, "The panel is not shown.");
            Assert.IsFalse(window.Part<StackPanel>("Cards").IsEffectivelyVisible, "The route stayed beside its report.");
            Assert.AreEqual("Route Report", AutomationProperties.GetName(window.Part<Border>("ReportPanel")));
            TextBlock title = window.Part<TextBlock>("ReportTitle");
            Assert.AreEqual(("Route Report", 2), (title.Text, AutomationProperties.GetHeadingLevel(title)));
            Assert.IsFalse(window.Part<Grid>("ReportSide").IsVisible, "A report of one manuscript has a list.");

            ScrollViewer preview = window.Part<ScrollViewer>("ReportPreview");
            Assert.AreEqual("Report preview", AutomationProperties.GetName(preview));
            Assert.AreEqual(expected, panel.Html);
            Assert.AreEqual(ReportPages.BodyText(expected), PreviewText(window.View), "The preview does not show the words of the core's page.");
            CollectionAssert.AreEqual(
                panel.Document.Blocks.OfType<ReportSummary>().Single().Figures.Select(figure => figure.Name).ToArray(),
                window.View.GetVisualDescendants().OfType<Border>().Where(figure => figure.Classes.Contains("report-figure")).Select(AutomationProperties.GetName).ToArray(),
                "Each figure is named for a screen reader.");
            List<string?> rowNames = [.. window.View.GetVisualDescendants().OfType<Border>().Where(row => row.Classes.Contains("report-row")).Select(AutomationProperties.GetName)];
            Assert.HasCount(paper.Submissions.Count, rowNames, "A row for each submission.");
            CollectionAssert.AreEqual(panel.Document.Blocks.OfType<ReportTable>().Single().Rows.Select(row => row.Name).ToArray(), rowNames);

            // The panel takes the section's room, so its buttons are in sight.
            ScrollViewer scroll = window.Part<ScrollViewer>("SectionScroll");
            Button save = window.Part<Button>("ReportSave");
            Point? saveEnd = save.TranslatePoint(new Point(save.Bounds.Width, save.Bounds.Height), scroll);
            Assert.IsTrue(saveEnd is { } end && end.Y > 0 && end.Y <= scroll.Bounds.Height + 0.5, $"Save Report... is out of sight: its end is at {saveEnd}, the section's room is {scroll.Bounds.Height} high.");
            Assert.AreEqual(("Save Report...", true), (save.Content as string, save.IsEffectivelyEnabled));

            // The keyboard: in the preview, where Enter saves.
            Assert.AreSame(preview, FocusWalk.Focused(window.Window), "The keyboard is not in the preview.");
            Easing.WaitUntilSteady(window.Window);
            Pictures.Save(window.Window, "report-route-" + theme, TestContext);
            window.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => !section.HasReport, PageWindow.Limit), "Enter did not save the report.");
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual("Saved the route report to Route in " + theme + ".html.", window.Board.Shell.Notice);
            Assert.IsTrue(window.Part<StackPanel>("Cards").IsEffectivelyVisible, "The route did not come back.");
            Assert.IsFalse(window.Part<Panel>("ReportHost").IsEffectivelyVisible, "The panel stayed.");
            Assert.AreEqual("Manuscript.More", window.FocusedId, "The keyboard is not back on the More button.");
            Assert.IsFalse(window.Page.HasUnsavedWork, "A report left the page with unsaved work.");
        });

        CollectionAssert.AreEqual(new[] { ("Route Report", ReportWords.RouteFileName(paper)) }, dialogs.Asked);
        CollectionAssert.AreEqual(ReportPages.Bytes(expected), File.ReadAllBytes(target), "The file is not the core's page.");
        CollectionAssert.AreEqual(new[] { target }, dialogs.Opened);
    }

    // A click on a manuscript's row checks and clears it; with none checked
    // Save Report... is off and Enter saves nothing (ReportForm.vb:70, 176);
    // a file that cannot be written is said in the panel, which stays; Esc
    // closes the panel with nothing saved, the keyboard back on the button.
    [TestMethod]
    public void AClickChecksAManuscriptAndEscClosesThePanel()
    {
        using DiskLibrarySession session = OpenExample();
        var dialogs = new ReportDialogs { Path = Path.Combine(_root, "no such folder", "Report.html") };

        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            window.Shell.WindowDialogs = dialogs;
            InsightsView view = ShowInsights(window);
            var page = (InsightsViewModel)view.DataContext!;
            window.Click(Find<Button>(view, "PipelineReport"));
            Dispatcher.UIThread.RunJobs();
            ReportPanelViewModel panel = page.Report ?? throw new AssertFailedException("Pipeline Report... opened no panel.");
            ListBox choices = Find<ListBox>(view, "ReportChoices");
            List<ListBoxItem> rows = [.. choices.GetVisualDescendants().OfType<ListBoxItem>()];
            Button save = Find<Button>(view, "ReportSave");

            bool second = panel.Choices[1].IsChosen;
            window.Click(rows[1]);
            Assert.AreEqual(!second, panel.Choices[1].IsChosen, "A click did not change the manuscript's check.");
            Assert.AreSame(panel.Choices[1], panel.SelectedChoice, "The click did not move the list's row.");
            Assert.AreEqual((bool?)!second, rows[1].GetVisualDescendants().OfType<CheckBox>().Single().IsChecked);
            window.Click(rows[1]);
            Assert.AreEqual(second, panel.Choices[1].IsChosen, "A second click did not set the check back.");

            // The file cannot be written: said in the panel, which stays.
            string noticeBefore = window.Shell.Notice;
            window.Click(save);
            TextBlock message = Find<TextBlock>(view, "ReportMessage");
            Assert.IsTrue(BoardWindow.WaitFor(() => panel.HasMessage, PageWindow.Limit), "A failed write said nothing.");
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(message.IsEffectivelyVisible && page.HasReport, "A failed write closed the panel or hid its line.");
            StringAssert.StartsWith(message.Text, "PaperRoute could not save the report.", StringComparison.Ordinal);
            Assert.AreEqual(AutomationLiveSetting.Assertive, PaperRoute.Desktop.Shared.WindowVoice.LiveSettingOf(message));
            Assert.AreEqual(noticeBefore, window.Shell.Notice, "A failed write said a result.");

            // None checked: Save Report... is off, and Enter saves nothing.
            int asked = dialogs.Asked.Count;
            foreach (ReportChoice choice in panel.Choices)
            {
                choice.IsChosen = false;
            }

            Dispatcher.UIThread.RunJobs();
            Assert.IsFalse(save.IsEffectivelyEnabled, "Save Report... is on with no manuscript checked.");
            Find<ScrollViewer>(view, "ReportPreview").Focus(NavigationMethod.Tab);
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(asked, dialogs.Asked.Count, "Enter asked for a file with no manuscript checked.");
            Assert.IsTrue(page.HasReport);

            window.Press(Key.Escape);
            Dispatcher.UIThread.RunJobs();
            Assert.IsFalse(page.HasReport, "Esc did not close the panel.");
            Assert.IsTrue(Find<Grid>(view, "Figures").IsEffectivelyVisible, "The figures did not come back.");
            Control? focused = FocusWalk.Focused(window.Window) as Control;
            Assert.AreEqual("Insights.PipelineReport", PageWindow.Id(focused), "The keyboard is not back on the button.");
            Assert.IsTrue(focused!.Classes.Contains(":focus-visible"), "The button shows no ring after the panel was left by the keyboard.");
        });

        Assert.IsEmpty(dialogs.Opened);
        Assert.IsEmpty(Directory.GetFiles(_root, "*.html", SearchOption.AllDirectories));
    }

    // A screen reader is told each manuscript as a check box named by its
    // title, on while the report includes it, as today's checked list was
    // (ReportForm.vb:69-83): Space is told as the change it makes, and a
    // press from the reader itself changes the check. The drawn box is not
    // told a second time.
    [TestMethod]
    public void AScreenReaderIsToldWhichManuscriptsAreChecked()
    {
        using var session = new MemorySession([Papers.Paper("Alpha"), Papers.Paper("Beta", location: ManuscriptLocation.FileDrawer)], LargeLibraryFixture.Today);

        (string before, string after, string changes, bool drawnBoxTold, bool pressed) = Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            InsightsView view = ShowInsights(window);
            window.Click(Find<Button>(view, "PipelineReport"));
            Dispatcher.UIThread.RunJobs();
            ReportPanelViewModel panel = ((InsightsViewModel)view.DataContext!).Report!;
            List<ListBoxItem> rows = [.. Find<ListBox>(view, "ReportChoices").GetVisualDescendants().OfType<ListBoxItem>()];
            List<AutomationPeer> peers = [.. rows.Select(ControlAutomationPeer.CreatePeerForElement)];
            var told = new List<string>();
            foreach (AutomationPeer peer in peers)
            {
                peer.PropertyChanged += (_, e) =>
                {
                    if (e.Property == TogglePatternIdentifiers.ToggleStateProperty)
                    {
                        told.Add($"{peer.GetName()} {e.OldValue}->{e.NewValue}");
                    }
                };
            }

            string States() => string.Join(", ", peers.Select(peer => $"{peer.GetAutomationControlType()} {peer.GetName()} {peer.GetProvider<IToggleProvider>()?.ToggleState}"));
            string first = States();
            window.Press(Key.Space);
            Dispatcher.UIThread.RunJobs();
            string second = States();
            peers[1].GetProvider<IToggleProvider>()!.Toggle();
            Dispatcher.UIThread.RunJobs();
            bool drawn = rows.Any(row => ControlAutomationPeer.CreatePeerForElement(row.GetVisualDescendants().OfType<CheckBox>().Single()).IsControlElement());
            return (first, second, string.Join(", ", told), drawn, panel.Choices[1].IsChosen);
        });

        Assert.AreEqual("CheckBox Alpha On, CheckBox Beta Off", before);
        Assert.AreEqual("CheckBox Alpha Off, CheckBox Beta Off", after, "Space did not change what a screen reader is told.");
        Assert.AreEqual("Alpha On->Off, Beta Off->On", changes, "The changes were not told.");
        Assert.IsTrue(pressed, "A screen reader's press did not check the manuscript.");
        Assert.IsFalse(drawnBoxTold, "The drawn box is told beside its row.");
    }

    // Enter in the list of manuscripts, where the keyboard is as the panel
    // opens, saves (the window's AcceptButton, ReportForm.vb:135) and
    // changes no check; a title with an underscore shows it, as today's list
    // did, and marks no access key.
    [TestMethod]
    public void EnterInTheListSavesAndATitleShowsItsUnderscore()
    {
        const string Title = "The snake_case study";
        using var session = new MemorySession([Papers.Paper(Title)], LargeLibraryFixture.Today);
        string expected = ReportService.PipelineReport(session.Manuscripts, LargeLibraryFixture.Today, string.Empty, includeDeadlines: true);
        string target = Path.Combine(_root, "Entered.html");
        var dialogs = new ReportDialogs { Path = target };

        (string[] shown, bool saved) = Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            window.Shell.WindowDialogs = dialogs;
            InsightsView view = ShowInsights(window);
            window.Click(Find<Button>(view, "PipelineReport"));
            Dispatcher.UIThread.RunJobs();
            ListBoxItem row = Find<ListBox>(view, "ReportChoices").GetVisualDescendants().OfType<ListBoxItem>().Single();
            Assert.AreSame(row, FocusWalk.Focused(window.Window), "The keyboard is not on the manuscript.");
            string[] texts = [.. row.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text ?? string.Empty)];

            window.Press(Key.Enter);
            bool closed = BoardWindow.WaitFor(() => !((InsightsViewModel)view.DataContext!).HasReport, PageWindow.Limit);
            return (texts, closed);
        });

        Assert.IsTrue(saved, "Enter in the list did not save the report.");
        CollectionAssert.AreEqual(ReportPages.Bytes(expected), File.ReadAllBytes(target), "Enter changed a check before it saved.");
        CollectionAssert.AreEqual(new[] { Title }, shown, "The list does not show the title as it is.");
    }

    // A library with no manuscript: the button says today's line in the
    // strip and opens nothing (Form1.Reports.vb:24-27).
    [TestMethod]
    public void OnALibraryWithNoManuscriptTheButtonSaysTodaysLine()
    {
        using var session = new MemorySession([], LargeLibraryFixture.Today);

        (string notice, bool hasReport, bool figures) = Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            InsightsView view = ShowInsights(window);
            window.Click(Find<Button>(view, "PipelineReport"));
            Dispatcher.UIThread.RunJobs();
            return (window.Shell.Notice, ((InsightsViewModel)view.DataContext!).HasReport, Find<Grid>(view, "Figures").IsEffectivelyVisible);
        });

        Assert.AreEqual("Add a manuscript before making a pipeline report.", notice);
        Assert.IsFalse(hasReport);
        Assert.IsTrue(figures);
    }

    // 1.0's preview cut its last sentence at the right edge at 125% and 150%,
    // with no scroll bar (issue 334). Here every text of it wraps inside it,
    // the note at its foot included.
    [TestMethod]
    [DataRow(1.0, DisplayName = "NoLineOfThePreviewIsCutAt100Percent")]
    [DataRow(1.25, DisplayName = "NoLineOfThePreviewIsCutAt125Percent")]
    [DataRow(1.5, DisplayName = "NoLineOfThePreviewIsCutAt150Percent")]
    public void NoLineOfThePreviewIsCutAtItsRightEdge(double scaling)
    {
        using DiskLibrarySession session = OpenExample();
        string[] problems = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow window = BoardWindow.Show(session, Avalonia.Styling.ThemeVariant.Light, 960, 680);
            window.Window.SetRenderScaling(scaling);
            InsightsView view = ShowInsights(window);
            Find<Button>(view, "PipelineReport").Focus(NavigationMethod.Tab);
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            window.Window.UpdateLayout();
            ScrollViewer preview = Find<ScrollViewer>(view, "ReportPreview");
            List<TextBlock> texts = [.. preview.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible && TextOf(text).Length > 0)];
            foreach (TextBlock text in texts)
            {
                double end = text.TranslatePoint(new Point(text.TextLayout.Width, 0), preview)?.X ?? double.PositiveInfinity;
                if (end > preview.Viewport.Width + 0.5 || text.TextLayout.Width > text.Bounds.Width + 0.5)
                {
                    found.Add($"\"{TextOf(text)}\" ends at {end:0.#} of {preview.Viewport.Width:0.#}.");
                }
            }

            TextBlock foot = texts.Last(text => text.Classes.Contains("note"));
            if (foot.TextLayout.TextLines.Count < 2)
            {
                found.Add($"The note at the foot is on one line, so nothing shows that it wraps: \"{TextOf(foot)}\".");
            }

            return found.ToArray();
        });

        Assert.IsEmpty(problems, string.Join(" ", problems));
    }

    // What the preview draws, as one line: every text of its blocks in the
    // order they are drawn.
    private static string PreviewText(Control view) =>
        ReportPages.OneLine(string.Join(" ", Find<ItemsControl>(view, "ReportBlocks").GetVisualDescendants().OfType<TextBlock>()
            .Where(text => text.IsEffectivelyVisible)
            .Select(TextOf)));

    private static string TextOf(TextBlock block) =>
        !string.IsNullOrEmpty(block.Text) ? block.Text
        : block.Inlines is { Count: > 0 } inlines ? string.Concat(inlines.OfType<Run>().Select(run => run.Text))
        : string.Empty;

    private static T Find<T>(Control root, string name)
        where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name)
        ?? throw new AssertFailedException($"No {typeof(T).Name} named {name} is shown.");

    private static InsightsView ShowInsights(BoardWindow window)
    {
        Task<bool> go = window.Shell.Navigator.GoAsync(PageRequest.ForPage(PageKey.Insights));
        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(go.IsCompletedSuccessfully && go.Result, "The navigator did not show the Insights page.");
        return window.Window.GetVisualDescendants().OfType<InsightsView>().Single(view => view.IsEffectivelyVisible);
    }

    private DiskLibrarySession OpenExample()
    {
        string root = Path.Combine(_root, "library-" + Guid.NewGuid().ToString("N"));
        LargeLibraryFixture.WriteExample(root);
        var session = new DiskLibrarySession(Path.Combine(root, "data"), Path.Combine(root, "library"), root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }
}
