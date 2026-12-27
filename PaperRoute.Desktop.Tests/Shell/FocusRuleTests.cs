using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shell;

// Where the keyboard lands (shell design B8, 3.2, 3.1 row 9, 5.1): after a
// shortcut from inside a page, after a move along the rail and after going
// back, as today's SwitchPage does (Form1.Shell.vb:577-774; #213, #276), and
// the arrow keys along the rail. Today's rows are KeyboardAccessTests.vb's
// EnteringAPageExpected (:1586-1616).
//
// The tests run over pages of their own (StandInPages), so building a page
// changes none of them: every page but the Board is a page being built, with
// no stop, and so that the rules are also shown on pages that have stops,
// most tests swap Library, Journals and Insights for test pages whose views
// (a button, then a text box) the test puts in the page host, which shows a
// page's view when it has one (PageHost).
//
// The last three tests settle what a hands-on pass in a GNOME session (an
// Ubuntu guest) found on 2026-11-28: a card's menu left drawn over the next
// page, Space on the rail's foot buttons, and where Shift+Tab goes from the
// rail.
[TestClass]
public sealed class FocusRuleTests : StorageCheckedTests
{
    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-FocusRules-" + Guid.NewGuid().ToString("N"));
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

    // A shortcut pressed while the keyboard is in the page shown puts it on
    // the page arrived at's first stop (today's rows "Ctrl+2 from the search
    // box" and on, KeyboardAccessTests.vb:1521, 1595-1604; Form1.Shell.vb
    // FocusPageShown): the Board's search box from a test page, and each test
    // page's first control from the Board's card title or another test page.
    // Each page is arrived at with nothing of it remembered: the Board was
    // left from the rail, and the test pages are visited once.
    [TestMethod]
    public void AShortcutFromInsideAPageLandsOnTheNextPagesFirstStop()
    {
        using DiskLibrarySession session = OpenSession();

        List<string> rows = Headless.Run(() =>
        {
            using ShellWindow window = ShellWindow.WithTestPages(session);
            window.FocusOn("Rail.Board");
            window.Press(Key.D2, RawInputModifiers.Control);
            var found = new List<string>();
            window.FocusOn("Library.Second", NavigationMethod.Pointer);
            found.Add(window.Row("Ctrl+1", Key.D1, RawInputModifiers.Control));
            string title = window.FirstCardTitle();
            window.FocusOn(title, NavigationMethod.Pointer);
            found.Add(window.Row("Ctrl+3", Key.D3, RawInputModifiers.Control).Replace(title, "a card's title", StringComparison.Ordinal));
            window.FocusOn("Journals.Second", NavigationMethod.Pointer);
            found.Add(window.Row("Ctrl+5", Key.D5, RawInputModifiers.Control));
            return found;
        });

        AssertRows(
            [
                "Ctrl+1 from Library.Second: page Board, keyboard on BoardSearch",
                "Ctrl+3 from a card's title: page Journals, keyboard on Journals.First",
                "Ctrl+5 from Journals.Second: page Insights, keyboard on Insights.First",
            ],
            rows);
    }

    // The first shortcut after a start, before any key or click has given a
    // control the keyboard, puts it on the page's first stop, and the next
    // letter arrives there (#629, heard with NVDA and Orca on 2026-12-26).
    [TestMethod]
    public void TheFirstShortcutAfterAStartPutsTheKeyboardInThePage()
    {
        using DiskLibrarySession session = OpenSession();

        List<string> rows = Headless.Run(() =>
        {
            var found = new List<string>();
            foreach ((string name, Key key) in new[] { ("Ctrl+2", Key.D2), ("Ctrl+3", Key.D3), ("Ctrl+4", Key.D4) })
            {
                using ShellWindow window = ShellWindow.WithTestPages(session);
                window.Window.FocusManager!.Focus(null);
                string before = Id(window.Window.FocusManager.GetFocusedElement() as Control);
                window.Press(key, RawInputModifiers.Control);
                var after = window.Window.FocusManager.GetFocusedElement() as Control;
                found.Add($"{name} from {before}: keyboard on {Id(after)}, ring {after?.Classes.Contains(":focus-visible")}");
            }

            return found;
        });

        AssertRows(
            [
                "Ctrl+2 from nothing: keyboard on Library.First, ring True",
                "Ctrl+3 from nothing: keyboard on Journals.First, ring True",
                "Ctrl+4 from nothing: keyboard on Rail.Deadlines, ring True",
            ],
            rows);
    }

    // A shortcut pressed while the keyboard is on the rail leaves it there
    // (Form1.Shell.vb:649: the keyboard moves only if the page left had it):
    // on the Board's item while pages with stops come and go, on Settings at
    // the rail's foot, and on a checked item. Moving it into the page would
    // put it on Library's or Journals' first control.
    [TestMethod]
    public void AShortcutFromTheRailLeavesTheKeyboardOnTheRail()
    {
        using DiskLibrarySession session = OpenSession();

        List<string> rows = Headless.Run(() =>
        {
            using ShellWindow window = ShellWindow.WithTestPages(session);
            var found = new List<string>();
            window.FocusOn("Rail.Board");
            found.Add(window.Row("Ctrl+2", Key.D2, RawInputModifiers.Control));
            found.Add(window.Row("Ctrl+5", Key.D5, RawInputModifiers.Control));
            found.Add(window.Row("Alt+Left", Key.Left, RawInputModifiers.Alt));
            found.Add(window.Row("Ctrl+1", Key.D1, RawInputModifiers.Control));
            window.Click("Rail.Settings");
            window.FocusOn("Rail.Settings");
            found.Add(window.Row("Ctrl+3", Key.D3, RawInputModifiers.Control));
            window.FocusOn("Rail.Journals");
            found.Add(window.Row("Ctrl+NumPad2", Key.NumPad2, RawInputModifiers.Control));
            return found;
        });

        AssertRows(
            [
                "Ctrl+2 from Rail.Board: page Library, keyboard on Rail.Board",
                "Ctrl+5 from Rail.Board: page Insights, keyboard on Rail.Board",
                "Alt+Left from Rail.Board: page Library, keyboard on Rail.Board",
                "Ctrl+1 from Rail.Board: page Board, keyboard on Rail.Board",
                "Ctrl+3 from Rail.Settings: page Journals, keyboard on Rail.Settings",
                "Ctrl+NumPad2 from Rail.Journals: page Library, keyboard on Rail.Journals",
            ],
            rows);
    }

    // Down and Up along the rail open each page and keep the keyboard on the
    // rail (today's ten rows, KeyboardAccessTests.vb:1528-1538, 1605-1614);
    // Left and Right do the same, as today's radio group does
    // (ContainerControl.ProcessArrowKey), and the ends wrap (3.1 row 9). An
    // arrow with Ctrl held is not a move. Library, Journals and Insights have
    // stops, which the keyboard must not go to.
    [TestMethod]
    public void ArrowsAlongTheRailOpenEachPageAndKeepTheKeyboardOnTheRail()
    {
        using DiskLibrarySession session = OpenSession();

        List<string> rows = Headless.Run(() =>
        {
            using ShellWindow window = ShellWindow.WithTestPages(session);
            window.FocusOn("Rail.Board");
            var found = new List<string>();
            foreach (Key key in new[] { Key.Down, Key.Down, Key.Down, Key.Down, Key.Down, Key.Up, Key.Up, Key.Up, Key.Up, Key.Up, Key.Up, Key.Down, Key.Right, Key.Left, Key.Left, Key.Right })
            {
                found.Add(window.Row(key.ToString(), key, RawInputModifiers.None) + ", checked " + window.Checked);
            }

            found.Add(window.Row("Ctrl+Down", Key.Down, RawInputModifiers.Control) + ", checked " + window.Checked);
            return found;
        });

        AssertRows(
            [
                "Down from Rail.Board: page Library, keyboard on Rail.Library, checked Library",
                "Down from Rail.Library: page Journals, keyboard on Rail.Journals, checked Journals",
                "Down from Rail.Journals: page Deadlines, keyboard on Rail.Deadlines, checked Deadlines",
                "Down from Rail.Deadlines: page Insights, keyboard on Rail.Insights, checked Insights",
                "Down from Rail.Insights: page ImportExport, keyboard on Rail.ImportExport, checked Import & Export",
                "Up from Rail.ImportExport: page Insights, keyboard on Rail.Insights, checked Insights",
                "Up from Rail.Insights: page Deadlines, keyboard on Rail.Deadlines, checked Deadlines",
                "Up from Rail.Deadlines: page Journals, keyboard on Rail.Journals, checked Journals",
                "Up from Rail.Journals: page Library, keyboard on Rail.Library, checked Library",
                "Up from Rail.Library: page Board, keyboard on Rail.Board, checked Board",
                "Up from Rail.Board: page ImportExport, keyboard on Rail.ImportExport, checked Import & Export",
                "Down from Rail.ImportExport: page Board, keyboard on Rail.Board, checked Board",
                "Right from Rail.Board: page Library, keyboard on Rail.Library, checked Library",
                "Left from Rail.Library: page Board, keyboard on Rail.Board, checked Board",
                "Left from Rail.Board: page ImportExport, keyboard on Rail.ImportExport, checked Import & Export",
                "Right from Rail.ImportExport: page Board, keyboard on Rail.Board, checked Board",
                "Ctrl+Down from Rail.Board: page Board, keyboard on Rail.Board, checked Board",
            ],
            rows);
    }

    // Back on the Board, the control that opened the page has the keyboard
    // again (#213, #276; today's rows "Ctrl+N, then Alt+Left",
    // KeyboardAccessTests.vb:1595-1604): the search box after each of Ctrl+2
    // to Ctrl+6, whether the page arrived at had stops (the test pages) or
    // gave the keyboard to the rail (pages being built), and the "View in
    // Deadlines" link after Enter on it. Back to any kept page returns the
    // keyboard where it was (shell design 3.2, OWN): Library's second stop.
    // A control that can no longer take the keyboard when its page comes
    // back (disabled, or gone from the page, as a card a save rebuilt will
    // be) is not given it: the page's first stop is.
    [TestMethod]
    public void BackToTheBoardPutsTheKeyboardOnTheControlThatOpenedThePage()
    {
        using DiskLibrarySession session = OpenSession();

        List<string> rows = Headless.Run(() =>
        {
            using ShellWindow window = ShellWindow.WithTestPages(session);
            var found = new List<string>();
            foreach ((string name, Key key) in new[] { ("Ctrl+2", Key.D2), ("Ctrl+3", Key.D3), ("Ctrl+4", Key.D4), ("Ctrl+5", Key.D5), ("Ctrl+6", Key.D6) })
            {
                window.FocusOn("BoardSearch", NavigationMethod.Pointer);
                found.Add(window.Row(name, key, RawInputModifiers.Control));
                found.Add(window.Row("Alt+Left", Key.Left, RawInputModifiers.Alt));
            }

            window.FocusOn("ViewInDeadlines");
            found.Add(window.Row("Enter", Key.Enter, RawInputModifiers.None));
            found.Add(window.Row("Alt+Left", Key.Left, RawInputModifiers.Alt));

            window.FocusOn("Library.Second", NavigationMethod.Pointer, open: PageKey.Library);
            found.Add(window.Row("Ctrl+3", Key.D3, RawInputModifiers.Control));
            found.Add(window.Row("Alt+Left", Key.Left, RawInputModifiers.Alt));

            Control second = ById(window.Window, "Library.Second");
            found.Add(window.Row("Ctrl+3", Key.D3, RawInputModifiers.Control));
            second.IsEnabled = false;
            found.Add(window.Row("Alt+Left, Library.Second disabled meanwhile,", Key.Left, RawInputModifiers.Alt));
            second.IsEnabled = true;
            window.FocusOn("Library.Second", NavigationMethod.Pointer);
            found.Add(window.Row("Ctrl+3", Key.D3, RawInputModifiers.Control));
            ((Panel)second.GetVisualParent()!).Children.Remove(second);
            found.Add(window.Row("Alt+Left, Library.Second removed meanwhile,", Key.Left, RawInputModifiers.Alt));
            return found;
        });

        AssertRows(
            [
                "Ctrl+2 from BoardSearch: page Library, keyboard on Library.First",
                "Alt+Left from Library.First: page Board, keyboard on BoardSearch",
                "Ctrl+3 from BoardSearch: page Journals, keyboard on Journals.First",
                "Alt+Left from Journals.First: page Board, keyboard on BoardSearch",
                "Ctrl+4 from BoardSearch: page Deadlines, keyboard on Rail.Deadlines",
                "Alt+Left from Rail.Deadlines: page Board, keyboard on BoardSearch",
                "Ctrl+5 from BoardSearch: page Insights, keyboard on Insights.First",
                "Alt+Left from Insights.First: page Board, keyboard on BoardSearch",
                "Ctrl+6 from BoardSearch: page ImportExport, keyboard on Rail.ImportExport",
                "Alt+Left from Rail.ImportExport: page Board, keyboard on BoardSearch",
                "Enter from ViewInDeadlines: page Deadlines, keyboard on Rail.Deadlines",
                "Alt+Left from Rail.Deadlines: page Board, keyboard on ViewInDeadlines",
                "Ctrl+3 from Library.Second: page Journals, keyboard on Journals.First",
                "Alt+Left from Journals.First: page Library, keyboard on Library.Second",
                "Ctrl+3 from Library.Second: page Journals, keyboard on Journals.First",
                "Alt+Left, Library.Second disabled meanwhile, from Journals.First: page Library, keyboard on Library.First",
                "Ctrl+3 from Library.Second: page Journals, keyboard on Journals.First",
                "Alt+Left, Library.Second removed meanwhile, from Journals.First: page Library, keyboard on Library.First",
            ],
            rows);
    }

    // A page with no stop (a page being built, Settings) gives the keyboard
    // to the rail's checked item, or to its one page stop, the Board's item,
    // while none of the six is checked (shell design 3.2, OWN: today it went
    // to the window's first stop, Collapse navigation, KeyboardAccessTests.vb:1980,
    // which #276 removed as a resting place). While the keyboard stays where
    // that move put it, a switch still gives back the control the page
    // arrived at had (as today's boardFocusLanded lets the Board take its
    // control back, Form1.Shell.vb:697, 744-755), and from one page with no
    // stop to another it moves to the new page's rail item, as today it
    // stayed on the window's first stop, which was both pages' resting place.
    // It never goes into a page's first stop from there: today a page's
    // first stop takes the keyboard only from the page left
    // (Form1.Shell.vb:649). Once the person moves the keyboard, even away and
    // back, it is on the rail like any other (shell design 3.2).
    [TestMethod]
    public void APageWithNoStopGivesTheKeyboardToTheRail()
    {
        using DiskLibrarySession session = OpenSession();

        List<string> rows = Headless.Run(() =>
        {
            using ShellWindow window = ShellWindow.WithTestPages(session);
            var found = new List<string>();
            window.FocusOn("BoardSearch", NavigationMethod.Pointer);
            found.Add(window.Row("Ctrl+4", Key.D4, RawInputModifiers.Control));
            found.Add(window.Row("Ctrl+6", Key.D6, RawInputModifiers.Control));
            found.Add(window.Row("Ctrl+2", Key.D2, RawInputModifiers.Control));
            found.Add(window.Row("Ctrl+4", Key.D4, RawInputModifiers.Control));
            found.Add(window.Row("Ctrl+1", Key.D1, RawInputModifiers.Control));
            string from = window.KeyboardOn;
            window.Go(new PageRequest(PageKey.Settings));
            found.Add($"a link to Settings from {from}: page {window.Page}, keyboard on {window.KeyboardOn}");
            found.Add(window.Row("Ctrl+1", Key.D1, RawInputModifiers.Control));
            found.Add(window.Row("Ctrl+4", Key.D4, RawInputModifiers.Control));
            window.FocusOn("Rail.Online");
            window.FocusOn("Rail.Deadlines");
            found.Add(window.Row("Ctrl+1, the keyboard moved away and back,", Key.D1, RawInputModifiers.Control));
            return found;
        });

        AssertRows(
            [
                "Ctrl+4 from BoardSearch: page Deadlines, keyboard on Rail.Deadlines",
                "Ctrl+6 from Rail.Deadlines: page ImportExport, keyboard on Rail.ImportExport",
                "Ctrl+2 from Rail.ImportExport: page Library, keyboard on Rail.ImportExport",
                "Ctrl+4 from Rail.ImportExport: page Deadlines, keyboard on Rail.Deadlines",
                "Ctrl+1 from Rail.Deadlines: page Board, keyboard on BoardSearch",
                "a link to Settings from BoardSearch: page Settings, keyboard on Rail.Board",
                "Ctrl+1 from Rail.Board: page Board, keyboard on BoardSearch",
                "Ctrl+4 from BoardSearch: page Deadlines, keyboard on Rail.Deadlines",
                "Ctrl+1, the keyboard moved away and back, from Rail.Deadlines: page Board, keyboard on Rail.Deadlines",
            ],
            rows);
    }

    // The first stop the switch gives a page (FocusManager.FindFirstFocusableElement
    // over its view) is the first control Tab reaches in that page from the
    // rail, as today's first stop is the page's first control in Tab order
    // (Form1.Shell.vb FocusFirstStop, SelectNextControl): the Board's search
    // box, whose TabIndex is 0 today (Form1.vb:442), and a test page's button.
    [TestMethod]
    public void TheFirstStopIsTheFirstTabStop()
    {
        using DiskLibrarySession session = OpenSession();

        List<string> rows = Headless.Run(() =>
        {
            using ShellWindow window = ShellWindow.WithTestPages(session);
            var found = new List<string>();
            foreach ((PageKey page, string rail) in new[] { (PageKey.Board, "Rail.Board"), (PageKey.Library, "Rail.Library") })
            {
                window.Go(new PageRequest(page));
                Control view = window.Host.Children.Single(child => child.IsVisible);
                window.FocusOn(rail);
                Control? tabbed = FocusWalk.Tab(window.Window, AccessibilityTreeTests.ExampleTabLimit).FirstOrDefault(stop => view.IsVisualAncestorOf(stop));
                IInputElement? first = FocusManager.FindFirstFocusableElement(view);
                found.Add($"{page.Name}: Tab reaches {Id(tabbed)}, the first stop is {Id(first as Control)}");
            }

            return found;
        });

        AssertRows(
            [
                "Board: Tab reaches BoardSearch, the first stop is BoardSearch",
                "Library: Tab reaches Library.First, the first stop is Library.First",
            ],
            rows);
    }

    // A switch moves the keyboard once, straight into the page arrived at
    // (or to the rail for a page with no stop), never by way of another
    // control (#276: until then it stopped on Collapse navigation as the page
    // was left), and never into a page hidden: each switch gives exactly one
    // control the keyboard, and afterwards no hidden view holds it.
    [TestMethod]
    public void ASwitchMovesFocusOnlyIntoThePageArrivedAt()
    {
        using DiskLibrarySession session = OpenSession();

        List<string> rows = Headless.Run(() =>
        {
            using ShellWindow window = ShellWindow.WithTestPages(session);
            var found = new List<string>();
            var given = new List<string>();
            window.Window.AddHandler(InputElement.GotFocusEvent, (_, e) => given.Add(Id(e.Source as Control)), RoutingStrategies.Bubble, handledEventsToo: true);
            void Switch(string name, Key key, RawInputModifiers modifiers)
            {
                given.Clear();
                window.Press(key, modifiers);
                string hiddenHolders = string.Join(", ", window.Host.Children.Where(child => !child.IsVisible && child.IsKeyboardFocusWithin).Select(child => child.DataContext));
                found.Add($"{name}: given to {string.Join(" then ", given)}" + (hiddenHolders.Length == 0 ? string.Empty : $", held by hidden {hiddenHolders}"));
            }

            window.FocusOn("BoardSearch", NavigationMethod.Pointer);
            Switch("Ctrl+2", Key.D2, RawInputModifiers.Control);
            Switch("Alt+Left", Key.Left, RawInputModifiers.Alt);
            Switch("Ctrl+4", Key.D4, RawInputModifiers.Control);
            Switch("Alt+Left", Key.Left, RawInputModifiers.Alt);
            window.FocusOn("Rail.Board");
            Switch("Down", Key.Down, RawInputModifiers.None);
            return found;
        });

        AssertRows(
            [
                "Ctrl+2: given to Library.First",
                "Alt+Left: given to BoardSearch",
                "Ctrl+4: given to Rail.Deadlines",
                "Alt+Left: given to BoardSearch",
                "Down: given to Rail.Library",
            ],
            rows);
    }

    // The focus ring (:focus-visible) goes with the keyboard: where a switch
    // puts it, the ring shows if the control it left showed one. A keyboard
    // user who reached the search box with Tab sees the ring on a page's
    // first stop, on the control given back and on the rail for a page with
    // no stop; a person who clicked into a page sees none on the next page.
    // Avalonia shows no ring on a control focused with no method named, so
    // without the host's carrying it over the first rows would show none.
    // How the ring looks on GNOME and macOS is for the hands-on pass.
    [TestMethod]
    public void TheFocusRingGoesWithTheKeyboardOnASwitch()
    {
        using DiskLibrarySession session = OpenSession();

        List<string> rows = Headless.Run(() =>
        {
            using ShellWindow window = ShellWindow.WithTestPages(session);
            var found = new List<string>();
            void Switch(string name, Key key, RawInputModifiers modifiers)
            {
                string from = $"{window.KeyboardOn} ({(window.ShowsRing ? "ring" : "no ring")})";
                window.Press(key, modifiers);
                found.Add($"{name} from {from}: page {window.Page}, keyboard on {window.KeyboardOn}, {(window.ShowsRing ? "ring" : "no ring")}");
            }

            window.FocusOn("BoardSearch");
            Switch("Ctrl+2", Key.D2, RawInputModifiers.Control);
            Switch("Alt+Left", Key.Left, RawInputModifiers.Alt);
            Switch("Ctrl+4", Key.D4, RawInputModifiers.Control);
            window.Go(new PageRequest(PageKey.Library));
            window.Click("Library.Second");
            Switch("Ctrl+3", Key.D3, RawInputModifiers.Control);
            return found;
        });

        AssertRows(
            [
                "Ctrl+2 from BoardSearch (ring): page Library, keyboard on Library.First, ring",
                "Alt+Left from Library.First (ring): page Board, keyboard on BoardSearch, ring",
                "Ctrl+4 from BoardSearch (ring): page Deadlines, keyboard on Rail.Deadlines, ring",
                "Ctrl+3 from Library.Second (no ring): page Journals, keyboard on Journals.First, no ring",
            ],
            rows);
    }

    // A menu that belongs to a page closes when the page is left, however it
    // is left (the GNOME pass of 2026-11-28 saw a card's More menu, opened
    // with Enter, stay drawn over Settings, in Light and in Dark). Headless,
    // while the menu is open the main window's keyboard rests on its first
    // stop, the rail's page stop, not on More, and stays on the rail once
    // the menu closes with its page (where it rests on GNOME and macOS is
    // for the hands-on pass). So the rail can be reached: Enter on Settings,
    // Down on the Board's rail item, and a move the page itself asks for (a
    // link, the navigator) each leave the Board with the menu open. The
    // window's own shortcuts cannot leave it
    // then (WindowKeyTests.ShortcutsDoNotActWhileTheCardMenuIsOpen), and a
    // click outside closes the menu by itself. After each, the menu is closed
    // and Ctrl+1 works again, which it does not while the window counts a
    // menu open.
    [TestMethod]
    [DataRow("Light")]
    [DataRow("Dark")]
    public void APagesMenuClosesWhenThePageIsLeft(string theme)
    {
        using DiskLibrarySession session = OpenSession();
        ThemeVariant variant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;

        List<string> rows = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, variant, catalog: StandInPages.Catalog());
            var found = new List<string>();
            var leaves = new (string Name, Action Leave)[]
            {
                ("Enter on Settings", () =>
                {
                    ById(board.Window, "Rail.Settings").Focus(NavigationMethod.Tab);
                    board.Press(Key.Enter);
                }),
                ("Down on the Board's rail item", () =>
                {
                    ById(board.Window, "Rail.Board").Focus(NavigationMethod.Tab);
                    board.Press(Key.Down);
                }),
                ("a move the page asks for", () =>
                {
                    Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Deadlines)).GetAwaiter().GetResult(), "The navigator did not show Deadlines.");
                    Dispatcher.UIThread.RunJobs();
                }),
            };
            foreach ((string name, Action leave) in leaves)
            {
                CardView card = board.Cards("PipelineShelf")[0];
                Button more = card.Part<Button>("More");
                more.Focus(NavigationMethod.Tab);
                Dispatcher.UIThread.RunJobs();
                board.Press(Key.Enter);
                if (!card.MoreMenu.IsOpen)
                {
                    found.Add($"{name}: Enter on More did not open the menu");
                    continue;
                }

                leave();
                string left = board.Shell.Navigator.Current?.Page.Name ?? "nothing";
                bool open = card.MoreMenu.IsOpen;
                board.Press(Key.D1, RawInputModifiers.Control);
                found.Add($"{name}: page {left}, menu {(open ? "open" : "closed")}, Ctrl+1 shows {board.Shell.Navigator.Current?.Page.Name}");
            }

            return found;
        });

        AssertRows(
            [
                "Enter on Settings: page Settings, menu closed, Ctrl+1 shows Board",
                "Down on the Board's rail item: page Library, menu closed, Ctrl+1 shows Board",
                "a move the page asks for: page Deadlines, menu closed, Ctrl+1 shows Board",
            ],
            rows);
    }

    // Space and Enter each open a rail page from its item, and each press a
    // button at the rail's foot (shell design 6: "Space or Enter opens"), once
    // per press. Today a rail page is a radio button, which Space checks, and
    // the foot's are buttons, which Space and Enter press. The GNOME pass of
    // 2026-11-28 thought Space did not press the foot's buttons; it was made
    // blind through a virtual machine's keyboard. Each item is pressed while
    // another page shows, so that its press shows. Online's press opens its
    // menu, and no page; Esc gives the keyboard back (OnlineMenuTests).
    [TestMethod]
    public void SpaceAndEnterOpenARailPageAndPressAFootButton()
    {
        using DiskLibrarySession session = OpenSession();

        List<string> rows = Headless.Run(() =>
        {
            using ShellWindow window = ShellWindow.Show(session, StandInPages.Catalog(), []);
            var found = new List<string>();
            foreach ((string name, Key key) in new[] { ("Space", Key.Space), ("Enter", Key.Enter) })
            {
                foreach (string item in new[] { "Rail.Board", "Rail.Library", "Rail.Journals", "Rail.Deadlines", "Rail.Insights", "Rail.ImportExport", "Rail.Online", "Rail.Settings", "Rail.Help" })
                {
                    window.Go(new PageRequest(item == "Rail.Board" ? PageKey.Library : PageKey.Board));
                    ((IInteractions)window.Shell).Notice("Before the press.");
                    window.FocusOn(item);
                    int recorded = window.Shell.Navigator.BackHistory.Count;
                    window.Press(key);
                    PageRequest? shown = window.Shell.Navigator.Current;
                    found.Add($"{name} on {item}: page {shown?.Page.Name}{(shown?.Section is { } section ? " at " + section : string.Empty)}, " +
                              $"{window.Shell.Navigator.BackHistory.Count - recorded} recorded, notice \"{window.Shell.Notice}\"" +
                              (item is "Rail.Online" or "Rail.Help" ? ", keyboard on " + window.KeyboardOn : string.Empty));
                    if (item == "Rail.Online")
                    {
                        window.Press(Key.Escape);
                        found.Add($"Esc after {name}: keyboard on {window.KeyboardOn}");
                    }

                    // Help opens beside the page (#435); Esc closes it and gives the keyboard back.
                    if (item == "Rail.Help")
                    {
                        window.Press(Key.Escape);
                        found.Add($"Esc after {name}: Help open {window.Shell.Help.IsOpen}, keyboard on {window.KeyboardOn}");
                    }
                }
            }

            return found;
        });

        var expected = new List<string>();
        foreach (string name in new[] { "Space", "Enter" })
        {
            expected.Add($"{name} on Rail.Board: page Board, 1 recorded, notice \"Before the press.\"");
            foreach (string page in new[] { "Library", "Journals", "Deadlines", "Insights", "ImportExport" })
            {
                expected.Add($"{name} on Rail.{page}: page {page}, 1 recorded, notice \"Before the press.\"");
            }

            expected.Add($"{name} on Rail.Online: page Board, 0 recorded, notice \"Before the press.\", keyboard on Rail.Online.WorkOffline");
            expected.Add($"Esc after {name}: keyboard on Rail.Online");
            expected.Add($"{name} on Rail.Settings: page Settings, 1 recorded, notice \"Before the press.\"");
            expected.Add($"{name} on Rail.Help: page Board, 0 recorded, notice \"Before the press.\", keyboard on Help.Reading");
            expected.Add($"Esc after {name}: Help open False, keyboard on Rail.Help");
        }

        AssertRows(expected, rows);
    }

    // Shift+Tab from the rail's page stop goes to the rail's Collapse
    // navigation, which comes before its pages as today's
    // (Form1.Shell.vb:206-208, 303-305; #420, build 5, RAILLOOK), and Shift+Tab
    // from it goes to the window's last stop, the last one Tab reaches in the
    // Board (the GNOME pass of 2026-11-28 saw the last card's More button).
    // That is today's order with one of its parts not built yet: the example
    // banner's "Return to My Library" is the window's last stop
    // (Form1.vb:666-673), which comes with #421.
    [TestMethod]
    public void ShiftTabFromTheRailsPageStopGoesToTheWindowsLastStop()
    {
        using DiskLibrarySession session = OpenSession();

        (string last, string fromPages, string shiftTab, bool inBoard) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            Control toggle = ById(board.Window, "Rail.Toggle");
            Control rail = ById(board.Window, "Rail.Board");
            toggle.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            IReadOnlyList<Control> stops = FocusWalk.Tab(board.Window, AccessibilityTreeTests.ExampleTabLimit);
            int toggleAt = stops.ToList().IndexOf(toggle);
            Assert.IsGreaterThan(0, toggleAt, $"Tab did not come round to the rail's first stop within {AccessibilityTreeTests.ExampleTabLimit} stops.");
            Control lastStop = stops[toggleAt - 1];
            rail.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            board.Press(Key.Tab, RawInputModifiers.Shift);
            string fromRail = Id(board.Focused() as Control);
            board.Press(Key.Tab, RawInputModifiers.Shift);
            return (Id(lastStop), fromRail, Id(board.Focused() as Control), board.View.IsVisualAncestorOf(lastStop));
        });

        TestContext.WriteLine($"The window's last stop: {last}");
        Assert.AreEqual("Rail.Toggle", fromPages, "Shift+Tab from the rail's page stop.");
        Assert.IsTrue(inBoard, $"The window's last stop, {last}, is not in the Board.");
        Assert.AreEqual(last, shiftTab, "Shift+Tab from the rail's Collapse navigation.");
    }

    private static void AssertRows(IReadOnlyList<string> expected, IReadOnlyList<string> actual) =>
        Assert.AreEqual(string.Join(Environment.NewLine, expected), string.Join(Environment.NewLine, actual));

    // A control's name in the rows: its automation id, else its name or type.
    private static string Id(Control? control) =>
        control is null ? "nothing"
        : AutomationProperties.GetAutomationId(control) is { Length: > 0 } id ? id
        : control.Name ?? control.GetType().Name;

    private static Control ById(Visual root, string id) =>
        root.GetVisualDescendants().OfType<Control>().FirstOrDefault(control => AutomationProperties.GetAutomationId(control) == id)
        ?? throw new AssertFailedException($"Nothing in the window has the automation id {id}.");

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

    // The main window over a loaded library, as BoardWindow.Show makes it,
    // over a catalog of the test's: its test pages' views are put in the page
    // host, hidden, before the window is shown.
    private sealed class ShellWindow : IDisposable
    {
        private ShellWindow(MainWindow window, ShellViewModel shell)
        {
            Window = window;
            Shell = shell;
            Host = window.FindControl<PageHost>("PageHost") ?? throw new AssertFailedException("The window has no page host.");
        }

        public MainWindow Window { get; }

        public ShellViewModel Shell { get; }

        public PageHost Host { get; }

        public string Page => Shell.Navigator.Current?.Page.Name ?? "nothing";

        public string KeyboardOn => Id(FocusWalk.Focused(Window) as Control);

        // Whether the control with the keyboard shows its focus ring.
        public bool ShowsRing => FocusWalk.Focused(Window) is StyledElement focused && focused.Classes.Contains(":focus-visible");

        public string Checked => string.Join(", ", Shell.RailPages.Where(item => item.IsSelected).Select(item => item.Label));

        // The tests' stand-ins with Library, Journals and Insights as test
        // pages, each with two stops: "<page>.First", a button, then
        // "<page>.Second", a text box; the other pages have no stop.
        public static ShellWindow WithTestPages(ILibrarySession session)
        {
            Dictionary<PageKey, FakePage> pages = new[] { PageKey.Library, PageKey.Journals, PageKey.Insights }.ToDictionary(key => key, key => new FakePage(key));
            PageCatalog catalog = StandInPages.With(pages.ToDictionary(page => page.Key, page => (IPage)page.Value));
            return Show(session, catalog, pages.Values);
        }

        public static ShellWindow Show(ILibrarySession session, PageCatalog catalog, IEnumerable<FakePage> pages)
        {
            ShellViewModel shell = App.CreateShell(session, catalog);
            shell.Board.Render();
            ((IInteractions)shell).Notice(session.StartupNotice);
            var window = new MainWindow { DataContext = shell, Width = 1280, Height = 800 };
            PageHost host = window.FindControl<PageHost>("PageHost") ?? throw new AssertFailedException("The window has no page host.");
            foreach (FakePage page in pages)
            {
                host.Children.Add(TestView(page));
            }

            window.Show();
            Dispatcher.UIThread.RunJobs();
            return new ShellWindow(window, shell);
        }

        // The automation id of the Board's first card's title.
        public string FirstCardTitle() =>
            Id(Window.FindControl<BoardView>("BoardView")!.GetVisualDescendants().OfType<Button>()
                .First(button => button.IsEffectivelyVisible && (AutomationProperties.GetAutomationId(button) ?? string.Empty).EndsWith(".Title", StringComparison.Ordinal)));

        // The keyboard on the control with that automation id, the page asked
        // for shown first.
        public void FocusOn(string id, NavigationMethod method = NavigationMethod.Tab, PageKey? open = null)
        {
            if (open is { } page)
            {
                Go(new PageRequest(page));
            }

            Control control = ById(Window, id);
            control.Focus(method);
            Dispatcher.UIThread.RunJobs();
            Assert.AreSame(control, FocusWalk.Focused(Window), $"{id} did not take the keyboard.");
        }

        public void Press(Key key, RawInputModifiers modifiers = RawInputModifiers.None) => Input.Keyboard.Press(Window, key, modifiers);

        // One row: the key, where the keyboard was, the page shown after it
        // and where the keyboard is then.
        public string Row(string name, Key key, RawInputModifiers modifiers)
        {
            string from = KeyboardOn;
            Press(key, modifiers);
            return $"{name} from {from}: page {Page}, keyboard on {KeyboardOn}";
        }

        public void Go(PageRequest request)
        {
            Assert.IsTrue(Shell.Navigator.GoAsync(request).GetAwaiter().GetResult(), $"The navigator did not show {request}.");
            Dispatcher.UIThread.RunJobs();
        }

        public void Click(string id)
        {
            Control control = ById(Window, id);
            Point centre = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window)
                ?? throw new AssertFailedException($"{id} is not in the window.");
            Window.MouseMove(centre, RawInputModifiers.None);
            Window.MouseDown(centre, MouseButton.Left, RawInputModifiers.None);
            Window.MouseUp(centre, MouseButton.Left, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose() => Window.Close();

        // A test page's view: a button, then a text box.
        private static StackPanel TestView(FakePage page)
        {
            var first = new Button { Content = "First" };
            AutomationProperties.SetAutomationId(first, page.Key.Name + ".First");
            var second = new TextBox();
            AutomationProperties.SetAutomationId(second, page.Key.Name + ".Second");
            return new StackPanel { DataContext = page, IsVisible = false, Children = { first, second } };
        }
    }
}
