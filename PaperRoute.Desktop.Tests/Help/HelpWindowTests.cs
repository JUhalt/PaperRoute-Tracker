using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Help;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Help;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Help;

// The Help panel in the main window (#435, build 20, HELP): every way in and
// out and where the keyboard is after each, the page beside it still in use,
// the window at its least size, unsaved work left as it was, the search, the
// links, copying, what a screen reader is given, and the looks.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class HelpWindowTests : StorageCheckedTests
{
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(10);

    public TestContext TestContext { get; set; } = null!;

    // Each way in puts the keyboard on the topic, each way out gives it back
    // to the Board's search box, where it was.
    [TestMethod]
    [DataRow("Esc")]
    [DataRow("F1")]
    [DataRow("Close")]
    public void ClosingGivesTheKeyboardBack(string way)
    {
        (string opened, string closed, bool there) = Headless.Run(() =>
        {
            using BoardWindow board = Show();
            board.Find<TextBox>("SearchBox").Focus();
            board.Press(Key.F1);
            string on = Id(board.Focused());
            switch (way)
            {
                case "Esc":
                    board.Press(Key.Escape);
                    break;
                case "F1":
                    board.Press(Key.F1);
                    break;
                default:
                    Part<Button>(board, "HelpClose").Focus(NavigationMethod.Tab);
                    board.Press(Key.Enter);
                    break;
            }

            return (on, (board.Focused() as Control)?.Name ?? "nothing", board.Window.HelpView is not null);
        });

        Assert.AreEqual("Help.Reading", opened, "Opening moves the keyboard into the panel.");
        Assert.AreEqual("SearchBox", closed);
        Assert.IsFalse(there, "The panel still shows.");
    }

    // The rail's Help opens it and closes it, as F1 does.
    [TestMethod]
    public void RailHelpOpensAndCloses()
    {
        Headless.Run(() =>
        {
            using BoardWindow board = Show();
            Button rail = ById<Button>(board.Window, "Rail.Help");
            board.Click(rail);
            Assert.IsNotNull(board.Window.HelpView, "The rail's Help did not open it.");
            Assert.AreEqual("Help.Reading", Id(board.Focused()));
            board.Click(rail);
            Assert.IsNull(board.Window.HelpView, "The rail's Help did not close it.");
        });
    }

    // At 1280 the panel stands beside the page, which keeps the width it has
    // in the least window, and is used as before: typing, Ctrl+2 and a click
    // work, the panel stays at its topic, and closing it from the page leaves
    // the keyboard on the page.
    [TestMethod]
    public void ThePageBesideHelpStaysInUse()
    {
        Headless.Run(() =>
        {
            using BoardWindow board = Show();
            board.Press(Key.F1);
            HelpPanelView help = board.Window.HelpView!;
            Control host = board.Window.FindControl<Control>("PageHost")!;
            Assert.AreEqual(MainWindow.HelpLeastWidth, help.Bounds.Width, 0.5);
            Assert.AreEqual(MainWindow.PageLeastWidth, host.Bounds.Width, 0.5);
            Assert.AreEqual(1280, Left(help, board.Window) + help.Bounds.Width, 0.5, "The panel is at the window's right.");
            Assert.IsLessThanOrEqualTo(Left(help, board.Window) + 0.5, Left(host, board.Window) + host.Bounds.Width, "The panel covers the page.");

            TextBox search = board.Find<TextBox>("SearchBox");
            board.Click(search);
            Keyboard.Type(board.Window, "second");
            Assert.AreEqual("second", board.Board.SearchText, "The page did not take the typing.");
            Assert.IsNotNull(board.Window.HelpView, "A click on the page beside Help closed it.");
            board.Press(Key.D2, RawInputModifiers.Control);
            Assert.AreEqual<PageKey?>(PageKey.Library, board.Shell.Navigator.Current?.Page);
            Assert.AreEqual(HelpPlaces.Board.File, board.Shell.Help.Topic?.File, "Moving to another page moved Help.");
            board.Press(Key.D1, RawInputModifiers.Control);
            search.Focus();
            board.Press(Key.F1);
            Assert.IsNull(board.Window.HelpView);
            Assert.AreSame(search, board.Focused(), "Closing Help from the page moved the keyboard.");

            board.Window.Width = 1500;
            Dispatcher.UIThread.RunJobs();
            board.Press(Key.F1);
            Assert.AreEqual(MainWindow.HelpMostWidth, board.Window.HelpView!.Bounds.Width, 0.5);
        });
    }

    // At the window's least size the panel lies over the right of the page,
    // which is not squeezed; the rail and the notice strip stay clear. A click
    // on the page, or the keyboard going to it, puts the panel away.
    [TestMethod]
    public void AtTheLeastSizeHelpLiesOverThePageAndGoesWhenThePageIsUsed()
    {
        Headless.Run(() =>
        {
            using BoardWindow board = Show(960, 680);
            Control host = board.Window.FindControl<Control>("PageHost")!;
            Rect page = host.Bounds;
            board.Find<TextBox>("SearchBox").Focus();
            board.Press(Key.F1);
            Assert.IsNotNull(board.Window.HelpView, "F1 from the page did not open Help over it.");
            Assert.AreEqual("Help.Reading", Id(board.Focused()));
            HelpPanelView help = board.Window.HelpView!;
            Assert.AreEqual(page, host.Bounds, "Help changed the page's size.");
            Assert.AreEqual(MainWindow.HelpMostWidth, help.Bounds.Width, 0.5);
            Assert.AreEqual(960, Left(help, board.Window) + help.Bounds.Width, 0.5);
            Control strip = board.Window.FindControl<Control>("NoticeStrip")!;
            Assert.IsLessThanOrEqualTo(Top(strip, board.Window) + 0.5, Top(help, board.Window) + help.Bounds.Height, "Help covers the notice strip.");

            TextBox search = board.Find<TextBox>("SearchBox");
            search.Focus();
            Dispatcher.UIThread.RunJobs();
            Assert.IsNull(board.Window.HelpView, "The keyboard went to the page and Help still covers it.");
            Assert.AreSame(search, board.Focused());

            board.Press(Key.F1);
            Assert.IsNotNull(board.Window.HelpView);
            Point clear = board.View.TranslatePoint(new Point(30, 300), board.Window)!.Value;
            Avalonia.Headless.HeadlessWindowExtensions.MouseDown(board.Window, clear, MouseButton.Left, RawInputModifiers.None);
            Avalonia.Headless.HeadlessWindowExtensions.MouseUp(board.Window, clear, MouseButton.Left, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Assert.IsNull(board.Window.HelpView, "A click on the page left Help over it.");
        });
    }

    // A window made narrow while Help stands beside the page: with the
    // keyboard in Help it stays and lies over; with it in the page it closes,
    // so the keyboard is never on a control under it.
    [TestMethod]
    public void ANarrowedWindowNeverHidesTheControlWithTheKeyboard()
    {
        Headless.Run(() =>
        {
            using BoardWindow board = Show();
            board.Press(Key.F1);
            board.Window.Width = 960;
            Dispatcher.UIThread.RunJobs();
            Assert.IsNotNull(board.Window.HelpView, "Help closed under the person reading it.");
            Assert.AreEqual("Help.Reading", Id(board.Focused()));
            board.Window.Width = 1280;
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(MainWindow.HelpLeastWidth, board.Window.HelpView!.Bounds.Width, 0.5, "Help did not go back beside the page.");
            TextBox search = board.Find<TextBox>("SearchBox");
            search.Focus();
            board.Window.Width = 960;
            Dispatcher.UIThread.RunJobs();
            Assert.IsNull(board.Window.HelpView);
            Assert.AreSame(search, board.Focused());
        });
    }

    // Unsaved work on the manuscript page: opening and closing Help, at both
    // sizes, asks nothing, saves nothing and changes nothing.
    [TestMethod]
    public void UnsavedWorkIsLeftAsItWas()
    {
        MemorySession session = Session();
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, session.Manuscripts[0].Id)).GetAwaiter().GetResult());
            Dispatcher.UIThread.RunJobs();
            var page = (ManuscriptEditorViewModel)board.Shell.CurrentPage;
            OverviewSection overview = page.Sections.OfType<OverviewSection>().Single();
            overview.TitleText.Text = "A title not saved";
            Dispatcher.UIThread.RunJobs();
            TextBox title = board.Window.GetVisualDescendants().OfType<TextBox>().First(box => box.IsEffectivelyVisible && box.Text == "A title not saved");
            foreach (double width in new[] { 1280d, 960d })
            {
                board.Window.Width = width;
                Dispatcher.UIThread.RunJobs();
                title.Focus();
                title.CaretIndex = 3;
                board.Press(Key.F1);
                Assert.IsNotNull(board.Window.HelpView, $"Help did not open at {width}.");
                Assert.AreEqual("manuscript-page.md", board.Shell.Help.Topic?.File);
                Assert.IsTrue(page.HasUnsavedWork, "Opening Help dropped the edit.");
                board.Press(Key.Escape);
                Assert.IsNull(board.Window.HelpView);
                Assert.AreSame(page, board.Shell.CurrentPage);
                Assert.IsTrue(page.HasUnsavedWork, "Closing Help dropped the edit.");
                Assert.AreEqual("A title not saved", overview.TitleText.Text);
                Assert.AreSame(title, board.Focused());
                Assert.AreEqual(3, title.CaretIndex);
                Assert.IsEmpty(board.Window.OwnedWindows, "Help asked something.");
            }

            Assert.AreEqual(0, session.SavesAsked);
        });
    }

    // With the keyboard in Help the window's keys act on the page: the save
    // key saves its unsaved work once, and a page key goes to that page, Help
    // staying open with the keyboard; closing it then leaves the keyboard on
    // the page shown.
    [TestMethod]
    [DataRow(1280d)]
    [DataRow(960d)]
    public void TheWindowsKeysWorkFromHelp(double width)
    {
        string root = Path.Combine(Path.GetTempPath(), "PaperRoute-Help-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            LargeLibraryFixture.WriteExample(root);
            using var session = new DiskLibrarySession(Path.Combine(root, "data"), Path.Combine(root, "library"), root, LibraryKind.Example, LargeLibraryFixture.Today);
            session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Guid id = session.Manuscripts[0].Id;
            Headless.Run(() =>
            {
                using BoardWindow board = BoardWindow.Show(session, width: width);
                Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, id)).GetAwaiter().GetResult());
                Dispatcher.UIThread.RunJobs();
                var page = (ManuscriptEditorViewModel)board.Shell.CurrentPage;
                page.Sections.OfType<OverviewSection>().Single().TitleText.Text = "Saved from Help";
                board.Press(Key.F1);
                board.Press(Key.F, RawInputModifiers.Control);
                Assert.AreEqual("Help.Find", Id(board.Focused()));
                Assert.IsTrue(page.HasUnsavedWork);
                board.Press(Key.S, RawInputModifiers.Control);
                Assert.IsTrue(BoardWindow.WaitFor(() => !page.HasUnsavedWork && !session.IsWorking, s_limit), "The save key in Help did not save the page.");
                Assert.AreEqual("Help.Find", Id(board.Focused()), "The save moved the keyboard.");
                Assert.IsNotNull(board.Window.HelpView, "The save closed Help.");

                board.Press(Key.D2, RawInputModifiers.Control);
                Assert.AreEqual<PageKey?>(PageKey.Library, board.Shell.Navigator.Current?.Page);
                Assert.IsNotNull(board.Window.HelpView, "Going to a page from Help closed it.");
                board.Press(Key.Escape);
                Assert.IsNull(board.Window.HelpView);
                Assert.IsTrue(board.Focused() is Control { IsEffectivelyVisible: true }, "The keyboard is on nothing after Help closed over another page.");
            });

            using var again = new DiskLibrarySession(Path.Combine(root, "data"), Path.Combine(root, "library"), root, LibraryKind.Example, LargeLibraryFixture.Today);
            again.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Assert.AreEqual("Saved from Help", again.Manuscripts.Single(manuscript => manuscript.Id == id).Title, "The save key in Help did not reach the disk.");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    // The search with the keyboard alone: the find key in Help goes to its
    // own box, not the Board's; Enter shows the match, marked and in view, and
    // stays in the box.
    [TestMethod]
    public void FindShowsTheMatchAndKeepsTheKeyboard()
    {
        Headless.Run(() =>
        {
            using BoardWindow board = Show();
            board.Press(Key.F1);
            board.Press(Key.F, RawInputModifiers.Control);
            Assert.AreEqual("Help.Find", Id(board.Focused()), "The find key in Help went elsewhere.");
            Keyboard.Type(board.Window, "checklist");
            ScrollViewer reading = Part<ScrollViewer>(board, "HelpReading");
            var seen = new List<string>();
            for (int press = 0; press < 12; press++)
            {
                board.Press(Key.Enter);
                Assert.AreEqual("Help.Find", Id(board.Focused()), "Enter took the keyboard out of the box.");
                GuideTextBlock marked = board.Window.HelpView!.GetVisualDescendants().OfType<GuideTextBlock>().Single(text => text.SelectionStart != text.SelectionEnd);
                Assert.AreEqual("checklist", marked.SelectedGuideText(), ignoreCase: true);
                Rect at = marked.TextLayout.HitTestTextPosition(marked.SelectionStart);
                double y = (marked.TranslatePoint(at.TopLeft, reading) ?? default).Y;
                Assert.IsTrue(y >= -0.5 && y + at.Height <= reading.Viewport.Height + 0.5, $"{board.Shell.Help.Line}: the match is at {y} of {reading.Viewport.Height}, out of view.");
                seen.Add(board.Shell.Help.Line);
            }

            Assert.HasCount(12, seen.Distinct().ToList(), "Enter did not go on: " + string.Join("; ", seen));
        });
    }

    // From the topic Tab reaches its links, Enter follows one, the keyboard
    // goes to the topic it opens with its ring shown, and Back returns: beside
    // the page, and over it, where the keyboard on the page would close Help.
    [TestMethod]
    [DataRow(1280d, 800d)]
    [DataRow(960d, 680d)]
    public void TheKeyboardFollowsALinkAndGoesBack(double width, double height)
    {
        Headless.Run(() =>
        {
            using BoardWindow board = Show(width, height);
            ById<Button>(board.Window, "Rail.Help").Focus(NavigationMethod.Tab);
            board.Press(Key.F1);
            board.Press(Key.Tab);
            Assert.AreEqual("Quick Start", AutomationProperties.GetName((Control)board.Focused()!), "Tab from the topics did not reach the first.");
            board.Press(Key.Enter);
            Assert.AreEqual("quick-start.md", board.Shell.Help.Topic?.File);
            Assert.AreEqual("Help.Reading", Id(board.Focused()));
            Assert.IsTrue(((StyledElement)board.Focused()!).Classes.Contains(":focus-visible"), "The topic does not show that it has the keyboard.");

            ScrollViewer reading = Part<ScrollViewer>(board, "HelpReading");
            board.Press(Key.End);
            Assert.AreEqual(reading.Extent.Height - reading.Viewport.Height, reading.Offset.Y, 0.5, "End did not go to the foot.");
            double left = reading.Offset.Y;
            Assert.IsGreaterThan(0, left);
            Part<Button>(board, "HelpTopics").Focus(NavigationMethod.Tab);
            board.Press(Key.Enter);
            Assert.AreEqual(0, reading.Offset.Y, 0.5, "The list of topics is not at its top.");
            Part<Button>(board, "HelpBack").Focus(NavigationMethod.Tab);
            board.Press(Key.Enter);
            Assert.AreEqual("quick-start.md", board.Shell.Help.Topic?.File);
            Assert.AreEqual(left, reading.Offset.Y, 0.5, "Back lost the place.");
        });
    }

    // The pages' own links to the guide: the shortlist card's and its
    // editor's How to choose a journal, the editor left open with what was
    // typed, and the two of Settings.
    [TestMethod]
    public void ThePagesLinksOpenTheirTopics()
    {
        string root = Path.Combine(Path.GetTempPath(), "PaperRoute-Help-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            LargeLibraryFixture.WriteExample(root);
            using var session = new DiskLibrarySession(Path.Combine(root, "data"), Path.Combine(root, "library"), root, LibraryKind.Example, LargeLibraryFixture.Today);
            session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
            FollowThePagesLinks(session);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void FollowThePagesLinks(DiskLibrarySession session) =>
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, height: 2400);
            HelpPanelViewModel help = board.Shell.Help;
            void Follow(string id, string file)
            {
                Button link = ById<Button>(board.Window, id);
                Assert.IsTrue(link.IsEffectivelyVisible && link.IsEffectivelyEnabled, id + " cannot be used.");
                link.Focus(NavigationMethod.Tab);
                board.Press(Key.Enter);
                Assert.AreEqual(file, help.Topic?.File, id);
                Assert.IsNotNull(board.Window.HelpView, id);
                Assert.AreEqual("Help.Reading", Id(board.Focused()), id);
                board.Press(Key.Escape);
                Assert.AreSame(link, board.Focused(), id + ": the keyboard did not come back.");
            }

            Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, session.Manuscripts[0].Id)).GetAwaiter().GetResult());
            Dispatcher.UIThread.RunJobs();
            Follow("Manuscript.Shortlist.Guide", "choosing-a-journal.md");
            ById<Button>(board.Window, "Manuscript.Shortlist.Add").Focus();
            board.Press(Key.Enter);
            var page = (ManuscriptEditorViewModel)board.Shell.CurrentPage;
            object? editor = page.Sections.OfType<OverviewSection>().Single().Shortlist.Editor;
            Assert.IsNotNull(editor, "Add opened no editor.");
            Follow("Manuscript.Shortlist.EditorGuide", "choosing-a-journal.md");
            Assert.AreSame(editor, page.Sections.OfType<OverviewSection>().Single().Shortlist.Editor, "The editor closed.");
            ById<Button>(board.Window, "Manuscript.Shortlist.Cancel").Focus();
            board.Press(Key.Enter);

            Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Settings)).GetAwaiter().GetResult());
            Dispatcher.UIThread.RunJobs();
            var settings = (PaperRoute.ViewModels.Settings.SettingsPageViewModel)board.Shell.CurrentPage;
            settings.SelectedTabIndex = 2;
            Dispatcher.UIThread.RunJobs();
            Follow("Settings.Online.WhatIsSent", "settings.md");
            Assert.AreEqual("Online services", help.Arrival?.Text?.Text);
            settings.SelectedTabIndex = 3;
            Dispatcher.UIThread.RunJobs();
            Follow("Settings.Assistant.WhatItSends", "settings.md");
            Assert.AreEqual("AI assistant", help.Arrival?.Text?.Text);
        });

    // Tab goes through Help's own controls and on: the page before it and the
    // rail after it, each stop of it named.
    [TestMethod]
    public void TabReachesEverythingInHelpAndLeavesIt()
    {
        string walk = Headless.Run(() =>
        {
            using BoardWindow board = Show();
            board.Shell.Help.Open(HelpPlaces.Contents);
            board.Shell.Help.Open(HelpPlaces.ChoosingAJournal);
            Dispatcher.UIThread.RunJobs();
            Part<Button>(board, "HelpClose").Focus(NavigationMethod.Tab);
            IReadOnlyList<Control> stops = FocusWalk.Tab(board.Window, 60);
            HelpPanelView help = board.Window.HelpView!;
            int links = stops.OfType<GuideLink>().Count();
            Assert.AreEqual(Guide.Shipped.Topic("choosing-a-journal.md")!.Blocks.SelectMany(block => block.Texts).SelectMany(text => text.Spans).Count(span => span.Link is not null), links, "Tab does not reach every link of the topic.");
            Assert.IsTrue(stops.Where(stop => help.IsVisualAncestorOf(stop)).All(stop => !string.IsNullOrEmpty(ControlAutomationPeer.CreatePeerForElement(stop).GetName())), "A stop in Help has no name.");
            return string.Join(" ", stops.Where(stop => stop is not GuideLink).Select(Id).TakeWhile(id => id != "Help.Close"));
        });

        StringAssert.StartsWith(walk, "Help.Back Help.Topics Help.Find Help.FindNext Help.Reading Help.GitHub Rail.Toggle ");
    }

    // The copy key: with nothing selected the whole topic; with a part of a
    // paragraph selected that part, a link's words in it too.
    [TestMethod]
    public void TheGuideCanBeCopied()
    {
        Headless.Run(() =>
        {
            using BoardWindow board = Show();
            board.Shell.Help.Open(HelpPlaces.QuickStart);
            Dispatcher.UIThread.RunJobs();
            board.Press(Key.C, RawInputModifiers.Control);
            Assert.AreEqual(Guide.Shipped.Topic("quick-start.md")!.PlainText(), Clipboard(board));
            Assert.AreEqual(HelpPanelViewModel.CopiedText, board.Shell.Help.Line);

            GuideTextBlock text = board.Window.HelpView!.GetVisualDescendants().OfType<GuideTextBlock>()
                .First(block => block.GuideText.Spans is [{ Link: null }, { Link: not null }, ..]);
            string link = text.GuideText.Spans[1].Text;
            int start = text.GuideText.Text.IndexOf(link, StringComparison.Ordinal);
            text.Focus();
            text.Select(start - 3, link.Length + 3);
            text.Copy();
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(text.GuideText.Text.Substring(start - 3, link.Length + 3), Clipboard(board));

            // The key in a paragraph clicked in, with nothing selected in it:
            // the whole topic, as from anywhere else in the topic.
            text.ClearSelection();
            text.Focus();
            board.Press(Key.C, RawInputModifiers.Control);
            Assert.AreEqual(Guide.Shipped.Topic("quick-start.md")!.PlainText(), Clipboard(board), "The copy key in a paragraph copied nothing.");
            text.Select(start, link.Length);
            board.Press(Key.C, RawInputModifiers.Control);
            Assert.AreEqual(link, Clipboard(board), "The copy key did not copy a link that is selected.");

            // From the topic, the match Find marked.
            board.Shell.Help.FindText = "MANUSCRIPT";
            board.Shell.Help.FindNextCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Part<ScrollViewer>(board, "HelpReading").Focus();
            board.Press(Key.C, RawInputModifiers.Control);
            Assert.AreEqual("manuscript", Clipboard(board), ignoreCase: true, "The copy key did not copy the match.");
        });
    }

    // What a screen reader is given: the panel's name and landmark, the topic
    // as a document by its title, headings of their level, lists with their
    // items, links that can be pressed, and a table's row as one line.
    [TestMethod]
    public void AScreenReaderHearsThePanelItsHeadingsListsAndLinks()
    {
        List<string> lines = Headless.Run(() =>
        {
            using BoardWindow board = Show();
            board.Shell.Help.Open(HelpPlaces.Deadlines);
            Dispatcher.UIThread.RunJobs();
            var found = new List<string>();
            AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(board.Window.HelpView!);
            found.Add($"{peer.GetLandmarkType()} {peer.GetName()}");
            void Walk(AutomationPeer at)
            {
                foreach (AutomationPeer child in at.GetChildren())
                {
                    if (child.IsControlElement())
                    {
                        int level = child.GetHeadingLevel();
                        found.Add($"{child.GetAutomationControlType()}{(level > 0 ? " heading " + level : string.Empty)}: {child.GetName()}" + (child is IInvokeProvider ? " (press)" : string.Empty));
                    }

                    Walk(child);
                }
            }

            Walk(peer);
            return found;
        });

        foreach (string line in lines)
        {
            TestContext.WriteLine(line);
        }

        Assert.AreEqual("Complementary Help", lines[0]);
        foreach (string expected in new[] { "Document: Deadlines", "Button: Close Help (press)", "Edit: Find in the guide", "List: ", "Hyperlink: Open Guide on GitHub (press)" })
        {
            Assert.IsTrue(lines.Any(line => line == expected || (expected == "List: " && line.StartsWith("List:", StringComparison.Ordinal))), "Not heard: " + expected);
        }

        Assert.IsTrue(lines.Any(line => line.EndsWith(" heading 2: Deadlines", StringComparison.Ordinal)), "The topic's title is no heading.");
        Assert.IsTrue(lines.Any(line => line.EndsWith(" heading 3: The list", StringComparison.Ordinal)), "A part's heading is no heading.");
        Assert.IsTrue(lines.Contains("Text: Row: Preparation; Actions: Open Readiness"), "A table's row is not one line.");
        Assert.IsTrue(lines.Any(line => line.StartsWith("ListItem: ", StringComparison.Ordinal)), "No list item is heard.");
    }

    // The panel at both widths in Light, Dark and high contrast, and with
    // larger text: everything of it is inside it and no text is cut.
    [TestMethod]
    [DataRow("Light", 14d)]
    [DataRow("Dark", 14d)]
    [DataRow("hc1", 14d)]
    [DataRow("Light", 21d)]
    public void EverythingFitsInThePanel(string caseName, double textSize)
    {
        List<string> faults = Headless.Run(() =>
        {
            var found = new List<string>();
            ThemeCase theme = ThemeCase.Named(caseName);
            theme.Apply(Application.Current!);
            try
            {
                foreach ((double width, double height) in new[] { (1280d, 800d), (960d, 680d) })
                {
                    using BoardWindow board = Show(width, height);
                    if (textSize > 14)
                    {
                        board.Window.Resources["BodyFontSize"] = textSize;
                    }

                    board.Shell.Help.Open(HelpPlaces.QuickStart);
                    board.Shell.Help.FindText = "journal";
                    board.Shell.Help.FindNextCommand.Execute(null);
                    Dispatcher.UIThread.RunJobs();
                    board.Window.UpdateLayout();
                    HelpPanelView help = board.Window.HelpView!;
                    foreach (Control part in help.GetVisualDescendants().OfType<Control>().Where(part => part.IsEffectivelyVisible && part is Button or TextBox or TextBlock))
                    {
                        double left = Left(part, help);
                        if (left < -0.5 || left + part.Bounds.Width > help.Bounds.Width + 0.5)
                        {
                            found.Add($"{width}: {part.GetType().Name} {part.Name} \"{(part as TextBlock)?.Text}\" from {left} is {part.Bounds.Width} wide in {help.Bounds.Width}");
                        }
                    }

                    ScrollViewer reading = Part<ScrollViewer>(board, "HelpReading");
                    if (reading.Viewport.Height < 200)
                    {
                        found.Add($"{width}: the topic has only {reading.Viewport.Height} of height");
                    }

                    Easing.WaitUntilSteady(board.Window);
                    Pictures.Save(board.Window, $"help-{caseName}-{textSize:0}-{width:0}", TestContext);
                    board.Shell.Help.Open(HelpPlaces.Library);
                    Dispatcher.UIThread.RunJobs();
                    Easing.WaitUntilSteady(board.Window);
                    Pictures.Save(board.Window, $"help-library-{caseName}-{textSize:0}-{width:0}", TestContext);
                }
            }
            finally
            {
                ThemeCase.Light.Apply(Application.Current!);
            }

            return found;
        });

        Assert.IsEmpty(faults, string.Join(Environment.NewLine, faults));
    }

    private static MemorySession Session() => new([Papers.Paper("First paper"), Papers.Paper("Second paper")], Papers.Today);

    private static BoardWindow Show(double width = 1280, double height = 800) => BoardWindow.Show(Session(), width: width, height: height);

    private static T Part<T>(BoardWindow board, string name)
        where T : Control =>
        board.Window.HelpView?.FindControl<T>(name) ?? throw new AssertFailedException($"Help has no {name}.");

    private static T ById<T>(Visual root, string id)
        where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(control => AutomationProperties.GetAutomationId(control) == id);

    private static string Id(object? focused) => focused is Control control ? AutomationProperties.GetAutomationId(control) ?? control.Name ?? control.GetType().Name : "nothing";

    private static double Left(Visual control, Visual root) => (control.TranslatePoint(default, root) ?? default).X;

    private static double Top(Visual control, Visual root) => (control.TranslatePoint(default, root) ?? default).Y;

    private static string? Clipboard(BoardWindow board)
    {
        Task<string?> text = board.Window.Clipboard!.TryGetTextAsync();
        Assert.IsTrue(BoardWindow.WaitFor(() => text.IsCompleted, s_limit), "The clipboard did not answer.");
        return text.Result;
    }
}
