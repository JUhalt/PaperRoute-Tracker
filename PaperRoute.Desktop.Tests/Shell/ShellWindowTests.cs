using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shell;

// The live rail (shell design B6b, 5.1): every rail item works, the five
// pages not built and Settings are pages being built naming their issue, a
// refused leave keeps the rail on the page shown, and the Board's links open
// their pages. Each test builds the example in a temporary folder of its
// own, under the assembly's storage guard, and shows the real window.
//
// Stand-ins carry part of the acceptance (the maintainer's answer to the
// shell's question 2): the routes are real and tested here, and each page
// arrives with the issue its stand-in names. EveryRailPageOpensItsPage runs
// over the real catalog, whatever pages are built; the tests of the rail and
// the keys run over the tests' own stand-ins (StandInPages), so building a
// page changes none of them.
[TestClass]
public sealed class ShellWindowTests : StorageCheckedTests
{
    private const int TabLimit = 120;

    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(10);

    private static readonly string[] s_pages = ["Board", "Library", "Journals", "Deadlines", "Insights", "Import & Export"];
    private static readonly string[] s_commands = ["Online", "Settings", "Help"];

    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialRail-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        LargeLibraryFixture.WriteExample(_root);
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

    // The picture is 256 pixels wide and shown at 30: without smoothing it
    // is ragged on an ordinary screen.
    [TestMethod]
    public void TheLogoIsDrawnSmoothly()
    {
        using DiskLibrarySession session = OpenSession();
        Assert.IsTrue(Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            return Avalonia.Media.RenderOptions.GetBitmapInterpolationMode(Find<Image>(board.Window, "RailLogo")) == Avalonia.Media.Imaging.BitmapInterpolationMode.MediumQuality;
        }));
    }

    // The logo in every theme, the window staying open as the theme changes
    // (#507): its darkest large part, the tenth darkest percent of its solid
    // pixels, at 3:1 or more on the rail's ground; Light, and a contrast
    // theme with a light ground, show the original file.
    [TestMethod]
    public void TheLogoStandsOutFromTheRailInEveryTheme()
    {
        using DiskLibrarySession session = OpenSession();
        List<string> findings = Headless.Run(() =>
        {
            var found = new List<string>();
            uint[] original = LogoPixels(new Bitmap(AssetLoader.Open(new Uri("avares://PaperRoute.Desktop/Assets/PaperRoute.png"))));
            using BoardWindow board = BoardWindow.Show(session);
            foreach (ThemeCase themeCase in ThemeCase.All)
            {
                themeCase.Apply(Application.Current!);
                Color ground = ((ISolidColorBrush)Find<Border>(board.Window, "Rail").Background!).Color;
                uint[] pixels = LogoPixels((Bitmap)Find<Image>(board.Window, "RailLogo").Source!);
                Color[] solid = [.. pixels.Where(pixel => pixel >> 24 > 200).Select(Color.FromUInt32).OrderBy(color => Contrast.ContrastRatio(color, Colors.Black))];
                double ratio = Contrast.ContrastRatio(solid[solid.Length / 10], ground);
                if (ratio < 3)
                {
                    found.Add($"{themeCase}: {solid[solid.Length / 10]} on {ground}, {ratio:0.00}:1.");
                }

                bool light = Contrast.ContrastRatio(ground, Colors.Black) > Contrast.ContrastRatio(ground, Colors.White);
                if (pixels.AsSpan().SequenceEqual(original) != light)
                {
                    found.Add($"{themeCase}: the {(light ? "dark ground's" : "original")} logo on {ground}.");
                }
            }

            return found;
        });
        Assert.IsEmpty(findings, string.Join(Environment.NewLine, findings));
    }

    private static uint[] LogoPixels(Bitmap logo)
    {
        var pixels = new uint[logo.PixelSize.Width * logo.PixelSize.Height];
        using var copy = new WriteableBitmap(logo.PixelSize, logo.Dpi, PixelFormat.Bgra8888, AlphaFormat.Unpremul);
        using ILockedFramebuffer frame = copy.Lock();
        logo.CopyPixels(frame);
        for (int row = 0; row < logo.PixelSize.Height; row++)
        {
            for (int column = 0; column < logo.PixelSize.Width; column++)
            {
                pixels[(row * logo.PixelSize.Width) + column] = (uint)Marshal.ReadInt32(frame.Address, (row * frame.RowBytes) + (column * 4));
            }
        }

        return pixels;
    }

    // Was APressOnAnotherRailItemDoesNothing (d1 1.2), the trial's stub.
    // A click on each of the six rail pages shows that page in the page host,
    // and only it, and checks it in the rail, and only it (3.1 rows 6 and
    // 16): the Board's declared view, a page being built showing its title
    // and the issue it names, or a built page's own view. Data-driven: a page
    // once built passes here with no change to this test. Settings, at the foot, shows its
    // stand-in and checks none of the six, and its item says "Current page"
    // and is drawn current while it shows, and neither once left (shell
    // design 6); it is made
    // afresh on each visit, so the host drops its view when it is left.
    // Online's menu opens Settings at its Online section (3.1 row 12), and Settings'
    // item says "Current page" then too; Help gives F1's notice until the Help
    // panel (B9), and the manuscript page, off the rail, has its one view too
    // (ManuscriptRouteTests covers what it shows), so every page of the
    // catalog has one (PageViews).
    [TestMethod]
    public void EveryRailPageOpensItsPage()
    {
        using DiskLibrarySession session = OpenSession();

        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session);
            PageHost host = Find<PageHost>(board.Window, "PageHost");
            IReadOnlyList<RadioButton> items = RailPages(board.Window);
            for (int index = 0; index < items.Count; index++)
            {
                board.Click(items[index]);
                RailItemViewModel item = board.Shell.RailPages[index];
                found.AddRange(Shown(board, host, item.Page!.Value, item.Label));
                string checkedNow = string.Join(", ", items.Where(radio => radio.IsChecked == true).Select(AutomationProperties.GetName));
                if (checkedNow != item.Label)
                {
                    found.Add($"{item.Label}: the rail checks \"{checkedNow}\"");
                }

                string selected = string.Join(", ", board.Shell.RailPages.Where(page => page.IsSelected).Select(page => page.Label));
                if (selected != item.Label)
                {
                    found.Add($"{item.Label}: the rail's model selects \"{selected}\"");
                }
            }

            IReadOnlyList<Button> commands = RailCommands(board.Window);
            board.Click(commands[1]);
            found.AddRange(Shown(board, host, PageKey.Settings, "Settings"));
            if (items.Any(radio => radio.IsChecked == true))
            {
                found.Add("Settings: a rail page is checked while Settings shows");
            }

            found.AddRange(CommandSays(commands[1], RailItemViewModel.CurrentPageHelp, "while Settings shows"));
            found.AddRange(CommandDrawn(commands[1], current: true, "while Settings shows"));

            board.Click(items[1]);
            int settingsViews = host.Children.Count(child => child.DataContext is IPage { Title: "Settings" });
            if (settingsViews != 0)
            {
                found.Add($"After Settings was left the host still holds {settingsViews} of its views");
            }

            found.AddRange(CommandSays(commands[1], string.Empty, "after Settings was left"));
            found.AddRange(CommandDrawn(commands[1], current: false, "after Settings was left"));

            Rail.OnlineMenuTests.Choose(board, commands[0], RailWords.OnlineServices);
            found.AddRange(Shown(board, host, PageKey.Settings, "Settings"));
            if (board.Shell.Navigator.Current != new PageRequest(PageKey.Settings, Section: ShellViewModel.OnlineSection))
            {
                found.Add($"Online opened {board.Shell.Navigator.Current}, not Settings at its Online section");
            }

            found.AddRange(CommandSays(commands[1], RailItemViewModel.CurrentPageHelp, "while Online's Settings shows"));
            found.AddRange(CommandDrawn(commands[1], current: true, "while Online's Settings shows"));
            // == The rail's collapse and Online button (#420, build 5, RAILLOOK): Online says its state, never "Current page" ==
            found.AddRange(CommandSays(commands[0], board.Shell.OnlineItem.Description ?? string.Empty, "on Online while Settings shows"));
            if (!(board.Shell.OnlineItem.Description ?? string.Empty).StartsWith("Online: ", StringComparison.Ordinal))
            {
                found.Add($"Online's description is \"{board.Shell.OnlineItem.Description}\" while Settings shows");
            }
            found.AddRange(CommandDrawn(commands[0], current: false, "on Online while Settings shows"));

            board.Click(commands[2]);
            if (board.Window.HelpView is null || board.Shell.Navigator.Current?.Page != PageKey.Settings)
            {
                found.Add($"Help open {board.Window.HelpView is not null} at {board.Shell.Navigator.Current}, not open beside Settings");
            }

            board.Click(commands[2]);
            if (board.Window.HelpView is not null)
            {
                found.Add("Help pressed again did not close it");
            }

            Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Manuscript)).GetAwaiter().GetResult(), "The navigator did not show the manuscript page.");
            Dispatcher.UIThread.RunJobs();
            List<Control> manuscriptViews = [.. host.Children.Where(child => child.IsVisible)];
            if (board.Shell.Navigator.Current?.Page != PageKey.Manuscript)
            {
                found.Add($"Manuscript: the navigator shows {board.Shell.Navigator.Current}");
            }

            if (manuscriptViews.Count != 1 || !ReferenceEquals(manuscriptViews[0].DataContext, board.Shell.CurrentPage) || AutomationProperties.GetName(host) != "Manuscript")
            {
                found.Add($"Manuscript: the host, named \"{AutomationProperties.GetName(host)}\", shows {string.Join(", ", manuscriptViews.Select(view => view.GetType().Name))}, not the one view of the page shown (ManuscriptRouteTests)");
            }

            return found;
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // Every way to Settings marks the rail alike: the rail's Settings and
    // Online, the Mac menu's Settings... and About (AppMenu), and the logo
    // double-clicked, which opens About. Settings is none of the six pages,
    // so none of them is checked (shell design 6); its item at the foot says
    // "Current page" and is drawn as a checked page is, with the checked face
    // under the pointer too. Back on the Board, the Board is checked and the
    // item is plain again. A Mac check of the Preview found no rail item
    // marked after About; every other way left the rail just as unmarked.
    [TestMethod]
    public void EveryWayToSettingsMarksTheRailAlike()
    {
        using DiskLibrarySession session = OpenSession();
        string[] seen = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session);
            NativeMenu menu = AppMenu.For(onMac: true, () => board.Shell)!;
            IReadOnlyList<Button> commands = RailCommands(board.Window);
            Button settings = commands.Single(command => AutomationProperties.GetAutomationId(command) == "Rail.Settings");
            Button online = commands.Single(command => AutomationProperties.GetAutomationId(command) == "Rail.Online");
            Control logo = Find<Control>(board.Window, "RailLogo");
            var ways = new (string Name, Action Take)[]
            {
                ("the rail's Settings", () => board.Click(settings)),
                ("the rail's Online", () => Rail.OnlineMenuTests.Choose(board, online, RailWords.OnlineServices)),
                ("the menu's Settings...", () => Choose(menu, ShellViewModel.SettingsMenuText)),
                ("the menu's About", () => Choose(menu, ShellViewModel.AboutMenuText)),
                ("the logo, double-clicked", () =>
                {
                    board.Click(logo);
                    board.Click(logo);
                }),
            };
            foreach ((string name, Action take) in ways)
            {
                take();
                BoardWindow.WaitFor(() => board.Shell.Navigator.Current?.Page == PageKey.Settings, s_limit);
                found.Add(name + ": " + RailMark(board.Window, settings, "AccentMutedBackgroundBrush"));
                board.Window.MouseMove(new Point(board.Window.Bounds.Width - 4, board.Window.Bounds.Height / 2), RawInputModifiers.None);
                Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult(), name + ": the Board was not shown again.");
                Dispatcher.UIThread.RunJobs();
                found.Add(name + ", then the Board: " + RailMark(board.Window, settings, "clear"));
            }

            return found.ToArray();
        });

        const string Marked = "checked [], Settings current True, drawn AccentMutedBackgroundBrush, read as \"Current page\"";
        const string Plain = "checked [Board], Settings current False, drawn clear, read as \"\"";
        CollectionAssert.AreEqual(
            new[]
            {
                "the rail's Settings: " + Marked, "the rail's Settings, then the Board: " + Plain,
                "the rail's Online: " + Marked, "the rail's Online, then the Board: " + Plain,
                "the menu's Settings...: " + Marked, "the menu's Settings..., then the Board: " + Plain,
                "the menu's About: " + Marked, "the menu's About, then the Board: " + Plain,
                "the logo, double-clicked: " + Marked, "the logo, double-clicked, then the Board: " + Plain,
            },
            seen,
            string.Join(Environment.NewLine, seen));
    }

    // Was TheRailShowsTodaysDestinationsWithOnlyTheBoardLive (d1 1.2), the
    // trial's stub. The rail shows today's six pages in order, then Online,
    // Settings and Help (Form1.Shell.vb:230-237, 273-297), every item live
    // and none naming the trial; the Board is checked at the start, and the
    // pages are the Navigation landmark "Pages" (Form1.Shell.vb:224).
    [TestMethod]
    public void TheRailShowsTodaysDestinationsAllLive()
    {
        using DiskLibrarySession session = OpenSession();

        (List<RailFacts> pages, List<RailFacts> commands, string landmark, AutomationLandmarkType? landmarkType) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            ItemsControl list = Find<ItemsControl>(board.Window, "RailPages");
            return (RailPages(board.Window).Select(FactsOf).ToList(), RailCommands(board.Window).Select(FactsOf).ToList(),
                    AutomationProperties.GetName(list) ?? string.Empty, AutomationProperties.GetLandmarkType(list));
        });

        Assert.AreEqual(string.Join(" | ", s_pages), string.Join(" | ", pages.Select(page => page.Name)), "The rail's pages, in today's order.");
        Assert.AreEqual(string.Join(" | ", s_commands), string.Join(" | ", commands.Select(command => command.Name)), "The rail's commands, in today's order.");
        Assert.AreEqual("Pages", landmark);
        Assert.AreEqual(AutomationLandmarkType.Navigation, landmarkType);
        Assert.AreEqual("Rail.Board", pages[0].AutomationId);
        Assert.IsTrue(pages[0].Checked, "The Board item is checked at the start.");
        Assert.IsFalse(pages.Skip(1).Any(page => page.Checked), "Another page is checked at the start.");
        foreach (RailFacts item in pages.Concat(commands))
        {
            Assert.IsTrue(item.Enabled, $"{item.Name} is not live.");
            Assert.IsFalse(item.ToolTip.Contains("trial", StringComparison.OrdinalIgnoreCase), $"{item.Name}'s tooltip names the trial: \"{item.ToolTip}\".");
            Assert.IsFalse(item.HelpText.Contains("trial", StringComparison.OrdinalIgnoreCase), $"{item.Name}'s description names the trial: \"{item.HelpText}\".");
        }
    }

    // The six pages are one Tab stop (shell design 6): Tab from the window's
    // start meets exactly one of them, the Board; once Library is open, the
    // one is Library; while Settings shows, none of the six is checked and
    // the one is the Board again.
    [TestMethod]
    public void TheRailHasOneTabStopForItsPages()
    {
        using DiskLibrarySession session = OpenSession();

        (string atStart, string onLibrary, string onSettings) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, catalog: StandInPages.Catalog());
            IReadOnlyList<RadioButton> items = RailPages(board.Window);
            string PageStops() => string.Join(", ", FocusWalk.Tab(board.Window, TabLimit).OfType<RadioButton>().Where(items.Contains).Select(AutomationProperties.GetName));

            string start = PageStops();
            board.Click(items[1]);
            string library = PageStops();
            board.Click(RailCommands(board.Window)[1]);
            return (start, library, PageStops());
        });

        Assert.AreEqual("Board", atStart, "The rail's page stops from the window's start.");
        Assert.AreEqual("Library", onLibrary, "The rail's page stops while Library is open.");
        Assert.AreEqual("Board", onSettings, "The rail's page stops while Settings shows.");
    }

    // Each page's tooltip names its shortcut from its catalog row, "Library
    // (Ctrl+2)", not from its place (3.1 row 7): the standard catalog's in
    // the window, and a catalog that swaps two digits swaps two tooltips.
    [TestMethod]
    public void RailToolTipsNameEachShortcutFromTheCatalog()
    {
        using DiskLibrarySession session = OpenSession();
        string[] expected = [.. PageCatalog.Standard.Rows.Where(row => row.Place == RailPlace.Pages).Select(row => $"{row.Label} (Ctrl+{row.Digit})")];

        (List<string> shown, List<string> swapped) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            List<string> tips = [.. RailPages(board.Window).Select(item => ToolTip.GetTip(item) as string ?? string.Empty)];

            var catalog = new PageCatalog(PageCatalog.Standard.Rows.Select(row =>
                row.Key == PageKey.Library ? row with { Digit = 3 } : row.Key == PageKey.Journals ? row with { Digit = 2 } : row));
            ShellViewModel other = App.CreateShell(session, catalog);
            return (tips, other.RailPages.Select(item => item.ToolTip).ToList());
        });

        Assert.AreEqual(string.Join(" | ", expected), string.Join(" | ", shown), "The rail's tooltips in the window.");
        Assert.AreEqual("Board (Ctrl+1) | Library (Ctrl+3) | Journals (Ctrl+2) | Deadlines (Ctrl+4) | Insights (Ctrl+5) | Import & Export (Ctrl+6)",
            string.Join(" | ", swapped), "The tooltips of a catalog with Library's and Journals' digits swapped.");
    }

    // A page that will not be left (here Library, a test page whose leave
    // guard refuses) keeps the rail on it when another rail page is clicked
    // (3.1 row 18): the clicked radio button checks itself, and the shell
    // puts the rail back. The page shown, the rail's model and its one Tab
    // stop stay on Library.
    [TestMethod]
    public void ARefusedLeaveKeepsTheRailOnThePageShown()
    {
        using DiskLibrarySession session = OpenSession();
        var page = new FakePage(PageKey.Library);

        (string shownPage, string checkedItems, string selected, string tabStops, int asked) = Headless.Run(() =>
        {
            ShellViewModel shell = App.CreateShell(session, StandInPages.With(new Dictionary<PageKey, IPage> { [PageKey.Library] = page }));
            MainWindow window = ShowShell(shell, session);
            try
            {
                IReadOnlyList<RadioButton> items = RailPages(window);
                Click(window, items[1]);
                page.AllowsLeave = false;
                Click(window, items[2]);
                return (shell.Navigator.Current?.Page.Name ?? "nothing",
                        string.Join(", ", items.Where(radio => radio.IsChecked == true).Select(AutomationProperties.GetName)),
                        string.Join(", ", shell.RailPages.Where(item => item.IsSelected).Select(item => item.Label)),
                        string.Join(", ", items.Where(radio => radio.IsTabStop).Select(AutomationProperties.GetName)),
                        page.LeaveQuestions);
            }
            finally
            {
                page.AllowsLeave = true;
                window.Close();
            }
        });

        Assert.AreEqual(1, asked, "The page was not asked once whether it may be left.");
        Assert.AreEqual("Library", shownPage, "The page shown after the refusal.");
        Assert.AreEqual("Library", checkedItems, "The rail's checked items after the refusal.");
        Assert.AreEqual("Library", selected, "The rail's model after the refusal.");
        Assert.AreEqual("Library", tabStops, "The rail's page Tab stops after the refusal.");
    }

    // Ctrl+1, Ctrl+NumPad1 and Ctrl+F show the Board from any page
    // (Form1.vb:2553-2565), now that the rail reaches other pages: from
    // Library, a kept page of the rail, and from Settings, made afresh at its
    // foot, each key shows the Board and checks its rail item, and Ctrl+F then
    // puts the keyboard in the search box, though the Board's view was hidden
    // when the key was pressed.
    [TestMethod]
    public void Ctrl1AndCtrlFReturnToTheBoardFromAnyPage()
    {
        using DiskLibrarySession session = OpenSession();

        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session, catalog: StandInPages.Catalog());
            IReadOnlyList<RadioButton> items = RailPages(board.Window);
            TextBox search = board.Find<TextBox>("SearchBox");
            var starts = new (string Name, Control Item)[] { ("Library", items[1]), ("Settings", RailCommands(board.Window)[1]) };
            var keys = new (string Name, Key Key)[] { ("Ctrl+1", Key.D1), ("Ctrl+NumPad1", Key.NumPad1), ("Ctrl+F", Key.F) };
            foreach ((string from, Control item) in starts)
            {
                foreach ((string name, Key key) in keys)
                {
                    board.Click(item);
                    if (board.Shell.Navigator.Current?.Page.Name != from)
                    {
                        found.Add($"{name} from {from}: the click showed {board.Shell.Navigator.Current}, not {from}");
                        continue;
                    }

                    board.Press(key, RawInputModifiers.Control);
                    string checkedNow = string.Join(", ", items.Where(radio => radio.IsChecked == true).Select(AutomationProperties.GetName));
                    if (!ReferenceEquals(board.Shell.CurrentPage, board.Shell.Board) || checkedNow != "Board")
                    {
                        found.Add($"{name} from {from}: the page shown is {board.Shell.Navigator.Current} and the rail checks \"{checkedNow}\"");
                    }

                    if (key == Key.F && !ReferenceEquals(board.Focused(), search))
                    {
                        found.Add($"{name} from {from}: the keyboard is on {board.Focused()}, not in the search box");
                    }
                }
            }

            return found;
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // The Board's links open their pages (Form1.vb:507; Form1.Welcome.vb:104-107,
    // 241-243): View in Deadlines opens Deadlines; on the empty library's
    // welcome, Import Existing Work opens Import & Export and ORCID works the
    // Library. None gives a notice, and Back returns to the Board each time.
    [TestMethod]
    public void TheBoardsLinksOpenTheirPages()
    {
        using DiskLibrarySession example = OpenSession();
        var empty = new MemorySession([], Papers.Today);

        List<string> opened = Headless.Run(() =>
        {
            var pages = new List<string>();
            void Follow(BoardWindow board, Control link)
            {
                string before = board.Shell.Notice;
                board.Click(link);
                pages.Add(board.Shell.Navigator.Current?.Page.Name + (board.Shell.Notice == before ? string.Empty : $" (notice \"{board.Shell.Notice}\")"));

                // A link that opened nothing leaves the Board shown and no
                // history; the list then names it, and Back is not asked.
                if (board.Shell.Navigator.Current?.Page != PageKey.Board)
                {
                    Assert.IsTrue(board.Shell.Navigator.GoBackAsync().GetAwaiter().GetResult(), "Back did not return to the Board.");
                    Dispatcher.UIThread.RunJobs();
                }
            }

            using (BoardWindow board = BoardWindow.Show(example, catalog: StandInPages.Catalog()))
            {
                Follow(board, board.Find<Button>("ViewDeadlines"));
            }

            using (BoardWindow board = BoardWindow.Show(empty, catalog: StandInPages.Catalog()))
            {
                WelcomeView welcome = board.Find<WelcomeView>("Welcome");
                Follow(board, welcome.FindControl<Button>("WelcomeImport")!);
                Follow(board, welcome.FindControl<Control>("WaysToStart")!.GetVisualDescendants().OfType<Button>()
                    .Single(button => button.Content as string == "ORCID works"));
            }

            return pages;
        });

        Assert.AreEqual("Deadlines | ImportExport | Library", string.Join(" | ", opened));
    }

    // A hidden page is out of the automation tree and out of Tab (real
    // automation peers skip invisible children, ControlAutomationPeer.cs:94):
    // with Library open, the tree the checked-in trees are made from (the
    // harness's walker, AccessibilityTreeTests.AccessibilityTree) holds the
    // stand-in's heading and sentence and nothing of the Board, though the
    // Board's view is kept in the host; back on the Board, nothing of the
    // stand-in.
    [TestMethod]
    public void HiddenPagesAreNotInTheTree()
    {
        using DiskLibrarySession session = OpenSession();

        (string onLibrary, bool boardKept, string onBoard) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, catalog: StandInPages.Catalog());
            Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Library)).GetAwaiter().GetResult(), "The navigator did not show Library.");
            Dispatcher.UIThread.RunJobs();
            string library = AccessibilityTreeTests.AccessibilityTree.Describe(board, TabLimit);
            bool kept = board.View.Parent is PageHost && !board.View.IsVisible;

            Assert.IsTrue(board.Shell.Navigator.GoBackAsync().GetAwaiter().GetResult(), "Back did not return to the Board.");
            Dispatcher.UIThread.RunJobs();
            return (library, kept, AccessibilityTreeTests.AccessibilityTree.Describe(board, TabLimit));
        });

        const string Sentence = "This page is being built in issue #430.";
        StringAssert.Contains(onLibrary, "Text | name=\"Library\" | help=\"\" | id=\"StandInTitle\"", "The stand-in's heading is not in the tree.");
        StringAssert.Contains(onLibrary, "Text | name=\"" + Sentence + "\"", "The stand-in's sentence is not in the tree.");
        foreach (string boardPart in new[] { "id=\"BoardSearch\"", "id=\"ViewInDeadlines\"", "id=\"Shelf.Pipeline\"", "id=\"BoardView\"" })
        {
            Assert.IsFalse(onLibrary.Contains(boardPart, StringComparison.Ordinal), $"The hidden Board's {boardPart} is in the tree or the Tab order.");
        }

        Assert.IsTrue(boardKept, "The Board's view is not kept, hidden, in the page host while Library shows.");
        StringAssert.Contains(onBoard, "id=\"BoardSearch\"", "The Board is not in the tree after Back.");
        Assert.IsFalse(onBoard.Contains(Sentence, StringComparison.Ordinal), "The hidden stand-in is in the tree.");
    }

    // A contrast theme stops motion (Contrast.axaml; UiMotion.vb:49), the
    // rail's pages included: under each of Windows' four contrast themes no
    // rail item's face has a transition, and a click on Library eases
    // nothing on the rail (no brush written at animation priority, which an
    // easing writes the moment its state changes), so the checked brush is
    // drawn at once. In Light the same click eases (the tooth: the watch and
    // the faces are the right ones).
    [TestMethod]
    public void TheRailHasNoMotionUnderAContrastTheme()
    {
        using DiskLibrarySession session = OpenSession();
        var results = new List<(string Case, int Faces, int Moving, List<string> Eased, string Drawn)>();
        foreach (ThemeCase themeCase in ThemeCase.ContrastCases.Prepend(ThemeCase.Light))
        {
            results.Add(Headless.Run(() =>
            {
                themeCase.Apply(Application.Current!);
                using BoardWindow board = BoardWindow.Show(session, catalog: StandInPages.Catalog());
                List<ContentPresenter> faces = [.. RailFaces(board.Window)];
                int moving = faces.Count(face => face.Transitions is { Count: > 0 });
                var eased = new List<string>();
                using IDisposable watch = ContentPresenter.BackgroundProperty.Changed.Subscribe(new Watch(change =>
                {
                    if (change.Priority == BindingPriority.Animation && change.Sender is ContentPresenter face && faces.Contains(face))
                    {
                        eased.Add(AutomationProperties.GetName((Control)face.TemplatedParent!) ?? "?");
                    }
                }));

                RadioButton library = RailPages(board.Window)[1];
                board.Click(library);
                ContentPresenter libraryFace = Face(library);
                string drawn = BoardWindow.TokenOf(libraryFace, libraryFace.Background, "AccentMutedBackgroundBrush");
                return (themeCase.Name, faces.Count, moving, eased.Distinct().ToList(), drawn);
            }));
        }

        foreach ((string name, int faces, int moving, List<string> eased, string drawn) in results)
        {
            TestContext.WriteLine($"{name}: {faces} faces, {moving} with motion, eased [{string.Join(", ", eased)}], Library drawn {drawn}");
            Assert.AreEqual(9, faces, $"{name}: the rail's faces.");
        }

        (_, _, int lightMoving, List<string> lightEased, _) = results[0];
        Assert.AreEqual(9, lightMoving, "In Light every rail face eases its background (the tooth).");
        CollectionAssert.Contains(lightEased, "Library", "In Light the click on Library eased nothing: the watch does not see the rail (the tooth).");
        foreach ((string name, _, int moving, List<string> eased, string drawn) in results.Skip(1))
        {
            Assert.AreEqual(0, moving, $"{name}: rail faces keep their motion under a contrast theme.");
            Assert.IsEmpty(eased, $"{name}: the click on Library eased {string.Join(", ", eased)}.");
            Assert.AreEqual("AccentMutedBackgroundBrush", drawn, $"{name}: Library is not drawn checked at once.");
        }
    }
    // Pictures of the rail with Library open, for people to look at: Light,
    // Dark and Night sky (hc2). The page is opened before the window is
    // shown, so nothing eases when the picture is taken.
    [TestMethod]
    public void TheLiveRailIsSavedInLight() => SaveRail(ThemeCase.Light, "rail-library-light");

    [TestMethod]
    public void TheLiveRailIsSavedInDark() => SaveRail(ThemeCase.Dark, "rail-library-dark");

    [TestMethod]
    public void TheLiveRailIsSavedUnderNightSky() => SaveRail(ThemeCase.Hc2, "rail-library-contrast-night-sky");

    private void SaveRail(ThemeCase themeCase, string name)
    {
        using DiskLibrarySession session = OpenSession();
        string path = Headless.Run(() =>
        {
            themeCase.Apply(Application.Current!);
            ShellViewModel shell = App.CreateShell(session, StandInPages.Catalog());
            Assert.IsTrue(shell.Navigator.GoAsync(new PageRequest(PageKey.Library)).GetAwaiter().GetResult(), "The navigator did not show Library.");
            MainWindow window = ShowShell(shell, session);
            try
            {
                return Pictures.Save(window, name, TestContext);
            }
            finally
            {
                window.Close();
            }
        });

        Assert.IsTrue(File.Exists(path), $"No picture at {path}.");
    }

    // What is wrong with the host's showing of the page: exactly one visible
    // child, holding the page shown; the Board's declared view for the
    // Board; for a page being built, its stand-in with the page's title and
    // the issue it names; a built page's own view is not looked into here.
    private static IEnumerable<string> Shown(BoardWindow board, PageHost host, PageKey key, string title)
    {
        if (board.Shell.Navigator.Current?.Page != key)
        {
            yield return $"{title}: the navigator shows {board.Shell.Navigator.Current}";
        }

        List<Control> visible = [.. host.Children.Where(child => child.IsVisible)];
        if (visible.Count != 1 || !ReferenceEquals(visible[0].DataContext, board.Shell.CurrentPage))
        {
            yield return $"{title}: the host shows {visible.Count} views, not the one of the page shown";
            yield break;
        }

        if (AutomationProperties.GetName(host) != title)
        {
            yield return $"{title}: the host is named \"{AutomationProperties.GetName(host)}\"";
        }

        if (key == PageKey.Board)
        {
            if (!ReferenceEquals(visible[0], board.View))
            {
                yield return "Board: the host does not show the Board's declared view";
            }

            yield break;
        }

        if (StandInPages.IssueOf(board.Shell.CurrentPage) is not { } issue)
        {
            yield break;
        }

        if (visible[0] is not PageBeingBuiltView view)
        {
            yield return $"{title}: the host shows a {visible[0].GetType().Name}, not a page being built";
            yield break;
        }

        string heading = view.FindControl<TextBlock>("StandInTitle")?.Text ?? string.Empty;
        string sentence = view.FindControl<TextBlock>("StandInSentence")?.Text ?? string.Empty;
        string expected = $"This page is being built in issue {issue}.";
        if (heading != title || sentence != expected)
        {
            yield return $"{title}: the stand-in shows \"{heading}\" and \"{sentence}\", not \"{title}\" and \"{expected}\"";
        }
    }

    // What is wrong with a rail command's description: the one the button
    // gives a screen reader, which for Settings is "Current page" while its
    // page shows (shell design 6) and else none.
    private static IEnumerable<string> CommandSays(Button command, string expected, string when)
    {
        string help = AutomationProperties.GetHelpText(command) ?? string.Empty;
        if (help != expected)
        {
            yield return $"{AutomationProperties.GetName(command)} {when}: the description is \"{help}\", not \"{expected}\"";
        }
    }

    // The rail once a way to Settings, or back to the Board, has run, in one
    // line: the pages checked, whether Settings' item is drawn current, its
    // face once its ease has ended (the wait gives up after the limit, and
    // the line then says what it shows), and what a screen reader is told.
    private static string RailMark(Window window, Button settings, string face)
    {
        ContentPresenter presenter = Face(settings);
        BoardWindow.WaitFor(() => Drawn(presenter) == face, s_limit);
        string checkedPages = string.Join(", ", RailPages(window).Where(radio => radio.IsChecked == true).Select(AutomationProperties.GetName));
        return $"checked [{checkedPages}], Settings current {settings.Classes.Contains("current")}, drawn {Drawn(presenter)}, read as \"{AutomationProperties.GetHelpText(settings)}\"";
    }

    // A rail face's background: "clear", or the token it shows.
    private static string Drawn(ContentPresenter face) =>
        face.Background is Avalonia.Media.ISolidColorBrush { Color.A: 0 }
            ? "clear"
            : BoardWindow.TokenOf(face, face.Background, "AccentMutedBackgroundBrush", "HoverBackgroundBrush");

    // Chooses a Mac menu item as the menu bar would: its command, once.
    private static void Choose(NativeMenu menu, string header)
    {
        NativeMenuItem item = menu.Items.OfType<NativeMenuItem>().Single(each => each.Header == header);
        Assert.IsNotNull(item.Command, header + " has no command.");
        item.Command.Execute(null);
        Dispatcher.UIThread.RunJobs();
    }

    // What is wrong with whether a rail command is drawn current (class
    // "current"), which Settings is while its page shows (shell design 6) and
    // no other command ever is.
    private static IEnumerable<string> CommandDrawn(Button command, bool current, string when)
    {
        if (command.Classes.Contains("current") != current)
        {
            yield return $"{AutomationProperties.GetName(command)} {when}: {(current ? "not drawn current" : "drawn current")}";
        }
    }

    // The window over a shell whose library is loaded already, as
    // BoardWindow.Show makes it: the Board rendered once and the load's
    // notice in the strip.
    private static MainWindow ShowShell(ShellViewModel shell, ILibrarySession session)
    {
        shell.Board.Render();
        ((IInteractions)shell).Notice(session.StartupNotice);
        var window = new MainWindow { DataContext = shell, Width = 1280, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static T Find<T>(Window window, string name)
        where T : Control =>
        window.FindControl<T>(name) ?? throw new AssertFailedException($"The window has no {typeof(T).Name} named {name}.");

    private static IReadOnlyList<RadioButton> RailPages(Window window) =>
        Find<ItemsControl>(window, "RailPages").GetVisualDescendants().OfType<RadioButton>().ToList();

    private static IReadOnlyList<Button> RailCommands(Window window) =>
        Find<ItemsControl>(window, "RailCommands").GetVisualDescendants().OfType<Button>().ToList();

    // Every rail item's face, the template part its background is drawn on.
    private static IEnumerable<ContentPresenter> RailFaces(Window window) =>
        RailPages(window).Cast<Control>().Concat(RailCommands(window)).Select(Face);

    private static ContentPresenter Face(Control item) =>
        item.GetVisualDescendants().OfType<ContentPresenter>().First(part => part.Name == "PART_ContentPresenter");

    private static void Click(Window window, Control control)
    {
        Point centre = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)
            ?? throw new AssertFailedException($"{control} is not in the window.");
        window.MouseMove(centre, RawInputModifiers.None);
        window.MouseDown(centre, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(centre, MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    private static RailFacts FactsOf(Control item) => new(
        AutomationProperties.GetName(item) ?? string.Empty,
        AutomationProperties.GetAutomationId(item) ?? string.Empty,
        AutomationProperties.GetHelpText(item) ?? string.Empty,
        ToolTip.GetTip(item) as string ?? string.Empty,
        item.IsEffectivelyEnabled,
        item is RadioButton radio && radio.IsChecked == true);

    private DiskLibrarySession OpenSession()
    {
        var session = new DiskLibrarySession(
            Path.Combine(_root, "data"),
            Path.Combine(_root, "library"),
            _root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    private sealed record RailFacts(string Name, string AutomationId, string HelpText, string ToolTip, bool Enabled, bool Checked);

    // An observer of property changes that hands each to an action.
    private sealed class Watch(Action<AvaloniaPropertyChangedEventArgs> onChange) : IObserver<AvaloniaPropertyChangedEventArgs>
    {
        public void OnNext(AvaloniaPropertyChangedEventArgs value) => onChange(value);

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }
    }
}
