using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Journals;
using PaperRoute.Desktop.Library;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Correspondence;
using PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Responses;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Journals;
using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shell;

// What the pages look like at the size the window first had on the Mac
// (#587, build 5, MACLOOK): 1208 by 726, on the example. Each check measures
// where a part is, or reads the text it shows, in the app's own window.
[TestClass]
public sealed class PageLookTests : StorageCheckedTests
{
    // The window's first size on the Mac's screen of 1440 by 900.
    private const double FirstWidth = 1208;
    private const double FirstHeight = 726;

    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialPageLook-" + Guid.NewGuid().ToString("N"));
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

    // A status too long for the line is cut on it; its tooltip has the whole
    // of it, and a screen reader is given the whole of it as the line's name.
    [TestMethod]
    public void TheStatusLinesTooltipHasTheWholeStatus()
    {
        using DiskLibrarySession session = OpenExample();
        string status = "Saved the manuscript. " + string.Join(" ", Enumerable.Repeat("The latest backup was written beside the library.", 8));
        Headless.Run(() =>
        {
            using BoardWindow window = Show(session);
            ((IInteractions)window.Shell).Notice(status);
            Dispatcher.UIThread.RunJobs();
            TextBlock line = NoticeStripViewTests.StatusLine(window.Window);
            Assert.IsTrue(Cut(line), "The status is longer than the line.");
            Assert.IsTrue(ToolTip.GetServiceEnabled(line), "The tooltip shows.");
            ToolTip.SetIsOpen(line, true);
            Dispatcher.UIThread.RunJobs();
            var tip = ToolTip.GetTip(line) as TextBlock;
            Assert.IsNotNull(tip, "The line has a tooltip.");
            Assert.AreEqual(status, tip.Text, "The tooltip has the whole status.");
            Assert.IsTrue(tip.IsEffectivelyVisible && !Cut(tip), "It shows whole.");
            ToolTip.SetIsOpen(line, false);
            AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(line);
            Assert.AreEqual(status, peer.GetName(), "A screen reader is given the whole status.");
            Assert.AreEqual(string.Empty, peer.GetHelpText() ?? string.Empty, "It is given it once.");
            return true;
        });
    }

    // The search box over Authors & Affiliations says what it searches: the
    // Manuscripts tab's list, as in 1.0.x; back on that tab, the list's own words.
    [TestMethod]
    public void TheLibrarysSearchBoxSaysWhatItSearchesOnEachTab()
    {
        using DiskLibrarySession session = OpenExample();
        Headless.Run(() =>
        {
            using BoardWindow window = Show(session);
            LibraryView view = ShowPage<LibraryView>(window, PageKey.Library);
            var page = (LibraryViewModel)view.DataContext!;
            TextBox box = Find<TextBox>(view, "LibraryFilter");
            Assert.AreEqual("Filter by title, journal, stage, route, type, or tag", box.PlaceholderText);
            page.SelectedViewIndex = LibraryViewModel.AuthorsView;
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual("Filter the list on the Manuscripts tab", box.PlaceholderText);
            TextBlock shown = box.GetVisualDescendants().OfType<TextBlock>().First(block => block.Name == "PART_Placeholder" && block.Text == box.PlaceholderText);
            Assert.IsFalse(Cut(shown), "The words fit in the box.");
            page.SelectedViewIndex = LibraryViewModel.ManuscriptsView;
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual("Filter by title, journal, stage, route, type, or tag", box.PlaceholderText);
            return true;
        });
    }

    // The author's and the affiliation's panels: each label sits just over
    // its own box, further from the one before; Save and Cancel are in view
    // as the panel opens; and an affiliation's row shows its city.
    [TestMethod]
    public void TheAuthorAndAffiliationPanelsReadInOrderWithSaveInView()
    {
        using DiskLibrarySession session = OpenExample();
        Headless.Run(() =>
        {
            using BoardWindow window = Show(session);
            LibraryView library = ShowPage<LibraryView>(window, PageKey.Library);
            ((LibraryViewModel)library.DataContext!).SelectedViewIndex = LibraryViewModel.AuthorsView;
            Dispatcher.UIThread.RunJobs();
            AuthorsAffiliationsView view = library.GetVisualDescendants().OfType<AuthorsAffiliationsView>().Single();
            var model = (AuthorsAffiliationsViewModel)view.DataContext!;
            var findings = new List<string>();

            model.SelectedAuthor = model.Authors[0];
            model.EditAuthorCommand.Execute(null);
            Settle(window);
            Labels(findings, Find<StackPanel>(view, "AuthorFields"));
            InView(findings, window, Find<Button>(view, "SaveAuthor"));
            InView(findings, window, Find<Button>(view, "CancelAuthor"));
            Pictures.Save(window.Window, "look-author-editor", TestContext);
            model.CancelAuthorCommand.Execute(null);

            model.SelectedTabIndex = AuthorsAffiliationsViewModel.AffiliationsTab;
            model.SelectedAffiliation = model.Affiliations[0];
            Settle(window);
            TextBlock row = Find<ListBox>(view, "AffiliationList").GetVisualDescendants().OfType<TextBlock>().First(block => block.Classes.Contains("authors-row-name"));
            if (Cut(row))
            {
                findings.Add($"The affiliation's row cuts \"{row.Text}\".");
            }

            model.EditAffiliationCommand.Execute(null);
            Settle(window);
            Labels(findings, Find<StackPanel>(view, "AffiliationFields"));
            InView(findings, window, Find<Button>(view, "SaveAffiliation"));
            InView(findings, window, Find<Button>(view, "CancelAffiliation"));
            Pictures.Save(window.Window, "look-affiliation-editor", TestContext);
            Assert.IsEmpty(findings, string.Join(Environment.NewLine, findings));
            return true;
        });
    }

    // A metric's Edit and Remove are level with their row's text, in both
    // groups; and no text names a button the page does not have.
    [TestMethod]
    public void AMetricsButtonsAreLevelWithItsText()
    {
        using DiskLibrarySession session = OpenExample();
        Headless.Run(() =>
        {
            using BoardWindow window = Show(session);
            JournalsView view = ShowPage<JournalsView>(window, PageKey.Journals);
            var page = (JournalsViewModel)view.DataContext!;
            var findings = new List<string>();
            int rows = 0;
            foreach (JournalRow journal in page.Rows.ToList())
            {
                page.SelectedRow = journal;
                Settle(window);
                foreach (Button button in view.GetVisualDescendants().OfType<Button>().Where(button => button.Name is "EditMetric" or "RemoveFact" && button.IsEffectivelyVisible))
                {
                    var row = button.GetVisualAncestors().OfType<Border>().First(border => border.Classes.Contains("journals-row"));
                    TextBlock label = row.GetVisualDescendants().OfType<TextBlock>().First(block => block.Name == "FactLabel");
                    TextBlock words = button.GetVisualDescendants().OfType<TextBlock>().First();
                    if (label.TextLayout.TextLines.Count > 1)
                    {
                        continue;
                    }

                    rows++;
                    double difference = Middle(words, row) - Middle(label, row);
                    if (Math.Abs(difference) > 1)
                    {
                        findings.Add(string.Create(CultureInfo.InvariantCulture, $"{journal.Text}, {label.Text}: {button.Name} is {difference:0.#} lower than the row's text."));
                    }
                }
            }

            Assert.IsGreaterThan(2, rows, "The example's facts have buttons.");
            Assert.IsEmpty(findings, string.Join(Environment.NewLine, findings));

            // The intro names the button under the list, which is there (#431, JOURNALFACTS).
            Button lookUp = Find<Button>(view, "LookUpFacts");
            Assert.IsTrue(lookUp.IsEffectivelyVisible, "The intro names a button the page does not show.");
            Assert.Contains((string)lookUp.Content!, Find<TextBlock>(view, "FactsIntro").Text ?? string.Empty, "The intro names the button by another name.");
            return true;
        });
    }

    // One form everywhere, 1.0.x's (JournalLibraryForm.vb:216, 222;
    // ManuscriptLinksForm.vb:243, 248; SubmissionDetailsForm.vb:757).
    [TestMethod]
    public void OpenHomepageAndOpenPortalAreWrittenOneWay()
    {
        string[] written = [OverviewSection.OpenHomepageText, OverviewSection.OpenPortalText, SubmissionsSection.OpenPortalText];
        CollectionAssert.AreEqual(new[] { "Open Homepage", "Open Portal", "Open Portal" }, written);
    }

    // The shortlist's Add Journal... stands clear of the last row's line, and
    // a row's Edit... and more button are of one height, level.
    [TestMethod]
    public void TheShortlistsButtonsStandClearAndLevel()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = session.Manuscripts.First(item => item.JournalShortlist.Count > 1);
        Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, null, null, FirstWidth, FirstHeight);
            window.Go(PageRequest.ManuscriptAt(paper.Id));
            Settle(window.Board);
            ItemsControl list = window.Part<ItemsControl>("ShortlistRows");
            Border last = list.GetVisualDescendants().OfType<Border>().Last(border => border.Classes.Contains("shortlist-row"));
            Button add = window.Part<Button>("AddJournalButton");
            double gap = add.TranslatePoint(default, window.Window)!.Value.Y - last.TranslatePoint(new Point(0, last.Bounds.Height), window.Window)!.Value.Y;
            Assert.IsGreaterThanOrEqualTo(8, gap, "Add Journal... stands clear of the last row's line.");
            Button edit = last.GetVisualDescendants().OfType<Button>().First(button => button.Name == "EditButton");
            Button more = last.GetVisualDescendants().OfType<Button>().First(button => button.Name == "MoreButton");
            Assert.AreEqual(more.Bounds.Height, edit.Bounds.Height, "Edit... and the more button are of one height.");
            Assert.AreEqual(more.TranslatePoint(default, last)!.Value.Y, edit.TranslatePoint(default, last)!.Value.Y, "They are level.");
            add.BringIntoView();
            Settle(window.Board);
            Pictures.Save(window.Window, "look-shortlist", TestContext);
            return true;
        });
    }

    // Reviewer Responses' commands are over their list, as Editorial History's
    // and Correspondence's are, and in view once the tab is.
    [TestMethod]
    public void ReviewerResponsesCommandsAreOverTheirList()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ResponsesSurfaces.WithComments(session);
        Headless.Run(() =>
        {
            using PageWindow window = ShowSubmissions(session, paper);
            ShowTab(window, "ReviewerResponsesTab");
            var findings = new List<string>();
            double list = window.Part<ListBox>("ResponseList").TranslatePoint(default, window.Window)!.Value.Y;
            foreach (string name in new[] { "AddResponseButton", "EditResponseButton", "RemoveResponseButton", "MoveUpResponseButton", "MoveDownResponseButton" })
            {
                Button button = window.Part<Button>(name);
                double foot = button.TranslatePoint(new Point(0, button.Bounds.Height), window.Window)!.Value.Y;
                if (foot > list)
                {
                    findings.Add(string.Create(CultureInfo.InvariantCulture, $"{name} is {foot - list:0.#} below the list's top."));
                }

                InView(findings, window.Board, button);
            }

            Pictures.Save(window.Window, "look-responses", TestContext);
            Assert.IsEmpty(findings, string.Join(Environment.NewLine, findings));
            return true;
        });
    }

    // Correspondence: Link Files..., Copy to Library... and + Add Item stay
    // where they are when an item with a file and a source is chosen; that
    // item's own commands are on one line of their own, over the list.
    [TestMethod]
    public void CorrespondencesAddCommandsStayWhereTheyAre()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = CorrespondenceSurfaces.WithSubmission(session);
        JournalSubmission latest = CorrespondenceSurfaces.Latest(paper);
        latest.Correspondence.Add(new CorrespondenceItem
        {
            Title = "Decision letter",
            ItemDate = LargeLibraryFixture.Today,
            LocalFilePath = Path.Combine(_root, "letter.txt"),
            SourceUrl = "https://journal.example.org/letters/9",
        });
        Headless.Run(() =>
        {
            using PageWindow window = ShowSubmissions(session, paper);
            ShowTab(window, "CorrespondenceTab");
            var section = (SubmissionsSection)window.Page.SelectedSection!;
            section.Correspondence.SelectedRow = null;
            Settle(window.Board);
            string[] adds = ["LinkCorrespondenceFilesButton", "CopyCorrespondenceFilesButton", "AddCorrespondenceButton"];
            Point[] before = [.. adds.Select(name => Place(window, name))];
            double listBefore = Place(window, "CorrespondenceListBox").Y;
            section.Correspondence.SelectedRow = section.Correspondence.Rows[0];
            Settle(window.Board);
            Assert.AreEqual(listBefore, Place(window, "CorrespondenceListBox").Y, "The list stays under the pointer, for a double-click.");
            Point[] after = [.. adds.Select(name => Place(window, name))];
            CollectionAssert.AreEqual(before, after, "The commands that add stay where they are.");
            Assert.HasCount(1, after.Select(point => point.Y).Distinct().ToList(), "They are on one line.");
            Point[] item = [.. new[] { "OpenCorrespondenceFileButton", "OpenCorrespondenceSourceButton", "EditCorrespondenceButton", "RemoveCorrespondenceButton" }.Select(name => Place(window, name))];
            Assert.HasCount(1, item.Select(point => point.Y).Distinct().ToList(), "The item's commands are on one line.");
            Assert.IsLessThan(Place(window, "CorrespondenceListBox").Y, item[0].Y, "They are over the list.");
            Pictures.Save(window.Window, "look-correspondence", TestContext);
            return true;
        });
    }

    // On every page whose cards scroll, the scroll bar is beside the cards,
    // not over their right edge; it is drawn there and takes the pointer, as
    // a control that clips to its bounds would cut it off outside them.
    [TestMethod]
    public void TheScrollBarIsBesideTheCards()
    {
        using DiskLibrarySession session = OpenExample();
        var findings = new List<string>();
        Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, null, null, 960, 420);
            int looked;
            foreach (PageKey key in new[] { PageKey.Board, PageKey.Deadlines, PageKey.Insights, PageKey.Settings, PageKey.Manuscript })
            {
                // Low, so that the cards scroll; the map stands lower on its page, and at 420 has no room for a thumb.
                window.Window.Height = key == PageKey.Insights ? 600 : 420;
                window.Go(key == PageKey.Manuscript ? PageRequest.ManuscriptAt(session.Manuscripts[0].Id) : PageRequest.ForPage(key));
                Settle(window.Board);
                if (key == PageKey.Insights)
                {
                    TabStripItem map = window.Window.GetVisualDescendants().OfType<TabStripItem>().Last(tab => tab.IsEffectivelyVisible);
                    window.Click(map);
                    Settle(window.Board);
                }

                looked = 0;
                Look(key.ToString());
                if (key == PageKey.Settings)
                {
                    // The window's least width, where a tab's cards are widest against it.
                    TabControl tabs = window.Window.GetVisualDescendants().OfType<TabControl>().Single(control => control.Name == "SettingsTabs");
                    for (int tab = 1; tab < tabs.ItemCount; tab++)
                    {
                        tabs.SelectedIndex = tab;
                        Settle(window.Board);
                        Look($"{key}, tab {tab + 1}");
                    }
                }

                if (looked == 0)
                {
                    findings.Add($"{key}: no scrolling cards were found.");
                }
            }

            return true;

            void Look(string key)
            {
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick(3);
                var frame = FramePixels.Capture(window.Window);
                Assert.IsTrue(window.Window.TryFindResource("BoardBackgroundBrush", window.Window.ActualThemeVariant, out object? page), "The page's fill resolves.");
                Color under = ((ISolidColorBrush)page!).Color;
                foreach (ScrollViewer scroller in window.Window.GetVisualDescendants().OfType<ScrollViewer>()
                    .Where(scroller => scroller.IsEffectivelyVisible && scroller.TemplatedParent is null && scroller.Extent.Height > scroller.Viewport.Height + 1))
                {
                    ScrollBar bar = scroller.GetVisualDescendants().OfType<ScrollBar>().First(found => found.TemplatedParent == scroller && found.Orientation == Avalonia.Layout.Orientation.Vertical);
                    double barLeft = bar.TranslatePoint(default, window.Window)!.Value.X;
                    double cards = scroller.GetVisualDescendants().OfType<Border>()
                        .Where(border => border.Classes.Contains("card") && border.IsEffectivelyVisible)
                        .Select(border => border.TranslatePoint(new Point(border.Bounds.Width, 0), window.Window)!.Value.X)
                        .DefaultIfEmpty(0).Max();
                    if (cards == 0)
                    {
                        continue;
                    }

                    looked++;
                    TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{key} {scroller.Name}: cards end at {cards:0.#}, the bar begins at {barLeft:0.#}, and ends at {barLeft + bar.Bounds.Width:0.#}."));
                    if (cards > barLeft)
                    {
                        findings.Add(string.Create(CultureInfo.InvariantCulture, $"{key}, {scroller.Name}: the bar lies over the last {cards - barLeft:0.#} of the cards."));
                    }

                    if (barLeft + bar.Bounds.Width > window.Window.ClientSize.Width)
                    {
                        findings.Add($"{key}, {scroller.Name}: the bar is past the window's edge.");
                        continue;
                    }

                    Point top = bar.TranslatePoint(default, window.Window)!.Value;
                    var area = new PixelRect((int)Math.Ceiling(top.X), (int)Math.Ceiling(top.Y), (int)bar.Bounds.Width, (int)bar.Bounds.Height - 1);
                    if (frame.StrongestContrast(area, under) < 2)
                    {
                        findings.Add($"{key}, {scroller.Name}: the bar is not drawn.");
                    }

                    var middle = new Point(top.X + (bar.Bounds.Width / 2), top.Y + (bar.Bounds.Height / 2));
                    if (window.Window.InputHitTest(middle) is not Visual hit || (hit != bar && !bar.IsVisualAncestorOf(hit)))
                    {
                        findings.Add($"{key}, {scroller.Name}: the bar does not take the pointer.");
                    }
                }
            }
        });
        Assert.IsEmpty(findings, string.Join(Environment.NewLine, findings));
    }

    // The Library's table at the window's first size: every heading whole,
    // and the room the others do not need given to the titles.
    [TestMethod]
    public void TheLibrarysHeadingsAreWholeAndTitlesHaveTheRoom()
    {
        using DiskLibrarySession session = OpenExample();
        Headless.Run(() =>
        {
            using BoardWindow window = Show(session);
            LibraryView view = ShowPage<LibraryView>(window, PageKey.Library);
            Settle(window);
            LibraryColumnWidths widths = view.ColumnWidths;
            var findings = new List<string>();
            List<TextBlock> headings = [.. view.GetVisualDescendants().OfType<TextBlock>().Where(block => block.Classes.Contains("library-heading-text"))];
            for (int index = 0; index < headings.Count; index++)
            {
                TextBlock heading = headings[index];
                TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{heading.Text}: {widths[index]}, text {heading.TextLayout.WidthIncludingTrailingWhitespace:0.#}{(Cut(heading) ? ", CUT" : string.Empty)}"));
                if (Cut(heading))
                {
                    findings.Add($"The heading {heading.Text} is cut.");
                }
            }

            List<TextBlock> cells = [.. view.GetVisualDescendants().OfType<TextBlock>().Where(block => block.Classes.Contains("library-cell") && block.IsEffectivelyVisible)];
            foreach (IGrouping<int, TextBlock> column in cells.GroupBy(cell => ((Panel)cell.Parent!).Children.IndexOf(cell)).OrderBy(group => group.Key))
            {
                TestContext.WriteLine($"Column {column.Key}: {column.Count(Cut)} of {column.Count()} cut; " + string.Join(" | ", column.Select(cell => string.Create(CultureInfo.InvariantCulture, $"{cell.Text} {Natural(cell):0}"))));
            }

            double total = Enumerable.Range(0, widths.Count).Sum(index => widths[index]);
            Assert.IsLessThanOrEqualTo(widths.Available, total, "The columns fill the table's width and no more.");
            int cut = cells.Count(cell => ((Panel)cell.Parent!).Children.IndexOf(cell) == 0 && Cut(cell));
            if (cut > 4 || widths[0] < 340)
            {
                findings.Add($"{cut} of 7 titles are cut, at a width of {widths[0]}.");
            }

            Pictures.Save(window.Window, "look-library", TestContext);
            Assert.IsEmpty(findings, string.Join(Environment.NewLine, findings));
            return true;
        });
    }

    private static double Natural(TextBlock cell)
    {
        var probe = new TextBlock { Text = cell.Text, FontFamily = cell.FontFamily, FontSize = cell.FontSize, FontWeight = cell.FontWeight };
        probe.Measure(Size.Infinity);
        return probe.DesiredSize.Width;
    }

    // The order the Library shares its width in: headings, titles up to
    // their first width, then the shares, no column past its widest text.
    [TestMethod]
    public void TheLibrarysWidthIsSharedInOrder()
    {
        double[] headings = [41, 50, 45, 104, 50, 44, 43, 98];
        double[] texts = [900, 98, 82, 248, 171, 100, 94, 35];
        var widths = new LibraryColumnWidths();
        widths.SetNeeds(headings, texts, 14, -1);
        double[] At(double available)
        {
            widths.SetAvailable(available);
            return [.. Enumerable.Range(0, widths.Count).Select(index => widths[index])];
        }

        CollectionAssert.AreEqual(new double[] { 358, 98, 82, 104, 70, 100, 45, 98 }, At(955), "The headings are whole, and the titles have the rest.");
        double[] wide = At(1600);
        Assert.IsGreaterThan(400, wide[0], "The titles grow with the window.");
        Assert.IsGreaterThan(104, wide[3], "So does the target journal.");
        Assert.AreEqual(171, wide[4], "The route stops at its widest text.");
        Assert.AreEqual(94, wide[6], "So do the tags.");
        double[] scrolled = [220, 98, 82, 118, 70, 100, 57, 112];
        CollectionAssert.AreEqual(scrolled, At(700), "In a table that scrolls every heading is whole, with room for its arrow.");
        Assert.AreEqual(scrolled.Sum(), widths.LeastTotal, "The table is as wide as its columns while it scrolls.");
        CollectionAssert.AreEqual(scrolled, At(830), "This is the last width it scrolls at.");
        Assert.AreEqual(831, At(831).Sum(), "Here the columns fit.");
        Assert.AreEqual(831, widths.LeastTotal, "Under this width the table scrolls sideways.");

        // A sort: the arrow's room is the titles' where the columns fit, and
        // nobody's where the table scrolls, at the same width for any column.
        widths.SetNeeds(headings, texts, 14, 3);
        CollectionAssert.AreEqual(new double[] { 344, 98, 82, 118, 70, 100, 45, 98 }, At(955), "The sorted heading has its arrow's room.");
        CollectionAssert.AreEqual(scrolled, At(700), "A sort moves no column of a table that scrolls.");
        CollectionAssert.AreEqual(scrolled, At(830), "The sort changed the width it scrolls at.");
        Assert.AreEqual(831, At(831).Sum(), "The columns do not fit with a sorted one.");
        Assert.AreEqual(831, widths.LeastTotal);
        widths.SetNeeds(headings, [200, 98, 82, 90, 60, 100, 40, 35], 14, -1);
        Assert.AreEqual(1600, At(1600).Sum(), "What no text needs goes to the titles.");
    }

    // Each label's space to its box, and to the part before it.
    private static void Labels(List<string> findings, StackPanel fields)
    {
        Control[] parts = [.. fields.Children.Where(child => child.IsVisible)];
        for (int index = 1; index + 1 < parts.Length; index++)
        {
            if (parts[index] is not TextBlock label || parts[index + 1] is not (TextBox or CheckBox) || !(label.Name ?? string.Empty).EndsWith("Label", StringComparison.Ordinal))
            {
                continue;
            }

            double above = label.Bounds.Top - parts[index - 1].Bounds.Bottom;
            double below = parts[index + 1].Bounds.Top - label.Bounds.Bottom;
            if (below > 5 || above < below + 4)
            {
                findings.Add(string.Create(CultureInfo.InvariantCulture, $"{label.Text}: {above:0.#} under the box before it, {below:0.#} over its own."));
            }
        }
    }

    // The control is inside the window and inside every scroller it is in.
    private static void InView(List<string> findings, BoardWindow window, Control control)
    {
        double foot = control.TranslatePoint(new Point(0, control.Bounds.Height), window.Window)!.Value.Y;
        double end = window.Window.ClientSize.Height;
        foreach (ScrollViewer scroller in control.GetVisualAncestors().OfType<ScrollViewer>())
        {
            end = Math.Min(end, scroller.TranslatePoint(new Point(0, scroller.Bounds.Height), window.Window)!.Value.Y);
        }

        if (!control.IsEffectivelyVisible || foot > end)
        {
            findings.Add(string.Create(CultureInfo.InvariantCulture, $"{control.Name} ends {foot - end:0.#} below the visible part."));
        }
    }

    private static double Middle(Control control, Visual over) =>
        control.TranslatePoint(new Point(0, control.Bounds.Height / 2), over)!.Value.Y;

    private static bool Cut(TextBlock text) => text.TextLayout.TextLines.Any(line => line.HasCollapsed);

    private static Point Place(PageWindow window, string name) =>
        window.Part<Control>(name).TranslatePoint(default, window.Part<Control>("Correspondence"))!.Value;

    private static void Settle(BoardWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        window.Window.UpdateLayout();
        Easing.WaitUntilSteady(window.Window);
    }

    private static BoardWindow Show(ILibrarySession session) => BoardWindow.Show(session, null, FirstWidth, FirstHeight);

    private static PageWindow ShowSubmissions(ILibrarySession session, Manuscript paper)
    {
        PageWindow window = PageWindow.Show(session, null, null, FirstWidth, FirstHeight);
        window.Go(new PageRequest(PageKey.Manuscript, paper.Id, SubmissionsSection.SectionKey));
        Settle(window.Board);
        return window;
    }

    // Brings the tab into view and clicks it, as a person does.
    private static void ShowTab(PageWindow window, string name)
    {
        TabStripItem tab = window.Part<TabStripItem>(name);
        tab.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        window.Click(tab);
        Settle(window.Board);
    }

    private static T ShowPage<T>(BoardWindow window, PageKey key)
        where T : Control
    {
        Task<bool> go = window.Shell.Navigator.GoAsync(PageRequest.ForPage(key));
        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(go.IsCompletedSuccessfully && go.Result, $"The navigator showed {key}.");
        return window.Window.GetVisualDescendants().OfType<T>().Single(view => view.IsEffectivelyVisible);
    }

    private static T Find<T>(Control view, string name)
        where T : Control =>
        view.FindControl<T>(name) ?? throw new AssertFailedException($"{view.GetType().Name} has no {typeof(T).Name} named {name}.");

    // The example, written to this test's folder and read before any window is made.
    private DiskLibrarySession OpenExample()
    {
        LargeLibraryFixture.WriteExample(_root);
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }
}
