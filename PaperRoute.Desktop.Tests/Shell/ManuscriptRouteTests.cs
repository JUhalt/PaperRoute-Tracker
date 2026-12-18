using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shell;

// A Board card opens its manuscript (shell design B10, 5.1): the card's title
// opens the manuscript page, "View route" opens it at its Route section, the
// rail checks the page it came from, Back and Forward skip a manuscript the
// library no longer holds, a manuscript that is gone shows today's empty
// page, and Back puts the keyboard on the card's title. The manuscript page
// is the real one (#424, ManuscriptEditorViewModel and ManuscriptPageView).
//
// Each test opens a card both ways a person does: Enter on the card's title
// (on View route for View route) with the keyboard there, and a click on it.
// The window is the app's own (BoardWindow.Show) over a library held in
// memory, which a test changes and announces as a load would.
[TestClass]
public sealed class ManuscriptRouteTests : StorageCheckedTests
{
    private const string FirstTitle = "A first paper on retrieval practice";
    private const string SecondTitle = "A second paper on sleep and memory";
    private const string ThirdTitle = "A third paper on reading fluency";

    public TestContext TestContext { get; set; } = null!;

    // Today's OpenManuscript (Form1.ManuscriptPage.vb:96-127): the card's
    // title opens its manuscript as a recorded move from the Board, the card
    // raises OpenRequested once, and no trial notice is given. The manuscript
    // page is kept (Form1.Shell.vb:992-998): Back to the Board hides its view
    // and keeps it in the host, and a second card shows its manuscript on the
    // same page, one view in the host. The page listens to the library only
    // while it is shown (IPage.Hidden): one handler more while it shows, none
    // once it is left.
    [TestMethod]
    [DataRow("Enter")]
    [DataRow("Click")]
    public void ACardsTitleOpensItsManuscript(string how)
    {
        RouteLibrary library = new();

        Dictionary<string, string> facts = Headless.Run(() =>
        {
            using RouteWindow window = RouteWindow.Show(library);
            var opened = new List<string>();
            window.Board.Board.OpenRequested += (_, card) => opened.Add(card.Title);
            string notice = window.Board.Shell.Notice;
            var facts = new Dictionary<string, string>();
            int boardHandlers = library.Session.ChangedHandlers;

            window.OpenByTitle(FirstTitle, how);
            IPage? first = window.Board.Shell.Navigator.CurrentPage;
            int shownHandlers = library.Session.ChangedHandlers;
            facts["Page"] = window.Page;
            facts["Back"] = window.BackHistory;
            facts["Opened"] = string.Join(" | ", opened);
            facts["Notice"] = (window.Board.Shell.Notice == notice).ToString();
            facts["Shown"] = window.PageShows();
            facts["Host"] = AutomationProperties.GetName(window.Host) ?? string.Empty;

            window.Press(Key.Left, RawInputModifiers.Alt);
            int backHandlers = library.Session.ChangedHandlers;
            facts["KeptHidden"] = window.Host.Children.Any(child => child is ManuscriptPageView && !child.IsVisible && ReferenceEquals(child.DataContext, first)).ToString();
            opened.Clear();
            window.OpenByTitle(SecondTitle, how);
            facts["SecondPage"] = window.Page;
            facts["SecondShown"] = window.PageShows();
            facts["Opened2"] = string.Join(" | ", opened);
            facts["SamePage"] = (first is ManuscriptEditorViewModel && ReferenceEquals(first, window.Board.Shell.Navigator.CurrentPage)).ToString();
            facts["Views"] = window.Host.Children.Count(child => child is ManuscriptPageView).ToString(System.Globalization.CultureInfo.InvariantCulture);
            facts["Handlers"] = $"shown {shownHandlers - boardHandlers}, back {backHandlers - boardHandlers}, again {library.Session.ChangedHandlers - boardHandlers}";
            return facts;
        });

        void Expect(string key, string expected) => Assert.AreEqual(expected, facts[key], $"{how}: {key}");
        Expect("Page", "Manuscript " + FirstTitle);
        Expect("Back", "Board");
        Expect("Opened", FirstTitle);
        Expect("Notice", "True");
        Expect("Shown", $"title \"{FirstTitle}\", section \"Overview\"");
        Expect("Host", "Manuscript");
        Expect("KeptHidden", "True");
        Expect("SecondPage", "Manuscript " + SecondTitle);
        Expect("SecondShown", $"title \"{SecondTitle}\", section \"Overview\"");
        Expect("Opened2", SecondTitle);
        Expect("SamePage", "True");
        Expect("Views", "1");
        Expect("Handlers", "shown 1, back 0, again 1");
    }

    // View route opens the card's manuscript at its Route section (shell
    // design B10; today it opens the manuscript at a waypoint picked from its
    // route, Form1.vb OpenRouteView, :3712-3741), a recorded move like an
    // open, without raising OpenRequested. On the manuscript shown it changes
    // only the section, with no new history entry (3.1 row 17). The page shows
    // its Route section (#429), and opening the manuscript again from its
    // title keeps the section shown.
    [TestMethod]
    [DataRow("Enter")]
    [DataRow("Click")]
    public void ViewRouteOpensTheRouteSection(string how)
    {
        RouteLibrary library = new();

        Dictionary<string, string> facts = Headless.Run(() =>
        {
            using RouteWindow window = RouteWindow.Show(library);
            var opened = new List<string>();
            window.Board.Board.OpenRequested += (_, card) => opened.Add(card.Title);
            var facts = new Dictionary<string, string>();

            window.ViewRoute(SecondTitle, how);
            facts["Page"] = window.Page;
            facts["Back"] = window.BackHistory;
            facts["Opened"] = string.Join(" | ", opened);
            facts["Shown"] = window.PageShows();

            window.Press(Key.Left, RawInputModifiers.Alt);
            window.OpenByTitle(SecondTitle, how);
            facts["Plain"] = window.PageShows();
            window.Go(new PageRequest(PageKey.Manuscript, library.Second.Id, BoardViewModel.RouteSection));
            facts["Again"] = window.Page;
            facts["AgainBack"] = window.BackHistory;
            facts["AgainShown"] = window.PageShows();
            return facts;
        });

        void Expect(string key, string expected) => Assert.AreEqual(expected, facts[key], $"{how}: {key}");
        Expect("Page", "Manuscript " + SecondTitle + " at Route");
        Expect("Back", "Board");
        Expect("Opened", string.Empty);
        Expect("Shown", $"title \"{SecondTitle}\", section \"Route\"");
        Expect("Plain", $"title \"{SecondTitle}\", section \"Route\"");
        Expect("Again", "Manuscript " + SecondTitle + " at Route");
        Expect("AgainBack", "Board");
        Expect("AgainShown", $"title \"{SecondTitle}\", section \"Route\"");
    }

    // While a manuscript shows, the rail checks the page it was opened from
    // (the navigator's Origin; 3.1 row 8, Form1.Shell.vb:393-416), and that
    // item is the rail's one page stop; from one manuscript to the next it
    // stays. The Board for a card; Library for a manuscript reached from
    // Library (as its links will, #430; here a request of the test's).
    [TestMethod]
    [DataRow("Enter")]
    [DataRow("Click")]
    public void TheRailChecksTheOriginWhileAManuscriptIsShown(string how)
    {
        RouteLibrary library = new();

        List<string> rows = Headless.Run(() =>
        {
            using RouteWindow window = RouteWindow.Show(library);
            var rows = new List<string>();
            window.OpenByTitle(FirstTitle, how);
            rows.Add(window.RailRow("a card's title"));
            window.Press(Key.D2, RawInputModifiers.Control);
            rows.Add(window.RailRow("Ctrl+2"));
            window.Go(new PageRequest(PageKey.Manuscript, library.First.Id));
            rows.Add(window.RailRow("a link from Library"));
            window.Go(new PageRequest(PageKey.Manuscript, library.Second.Id));
            rows.Add(window.RailRow("a link to another manuscript"));
            window.Press(Key.D1, RawInputModifiers.Control);
            rows.Add(window.RailRow("Ctrl+1"));
            return rows;
        });

        AssertRows(
            [
                $"a card's title: page Manuscript {FirstTitle}, rail checks Board, stop Board",
                "Ctrl+2: page Library, rail checks Library, stop Library",
                $"a link from Library: page Manuscript {FirstTitle}, rail checks Library, stop Library",
                $"a link to another manuscript: page Manuscript {SecondTitle}, rail checks Library, stop Library",
                "Ctrl+1: page Board, rail checks Board, stop Board",
            ],
            rows,
            how);
    }

    // Back and Forward skip a manuscript the library no longer holds and
    // drop it from history (3.1 row 20; Form1.Shell.vb:777-821), in the
    // window with Alt+Left and Alt+Right: the library changes as a load
    // would announce it, while another page shows.
    [TestMethod]
    [DataRow("Enter")]
    [DataRow("Click")]
    public void BackAndForwardSkipAManuscriptTheLibraryNoLongerHolds(string how)
    {
        RouteLibrary library = new();

        List<string> rows = Headless.Run(() =>
        {
            using RouteWindow window = RouteWindow.Show(library);
            var rows = new List<string>();

            // Back: Board, the first manuscript, Library; the manuscript goes.
            window.OpenByTitle(FirstTitle, how);
            window.Press(Key.D2, RawInputModifiers.Control);
            library.Remove(library.First);
            rows.Add(window.HistoryRow("Alt+Left", Key.Left, RawInputModifiers.Alt));

            // Forward: Board, the second manuscript, Library, then Back twice
            // to the Board; the manuscript goes.
            window.OpenByTitle(SecondTitle, how);
            window.Press(Key.D2, RawInputModifiers.Control);
            rows.Add(window.HistoryRow("Alt+Left", Key.Left, RawInputModifiers.Alt));
            rows.Add(window.HistoryRow("Alt+Left", Key.Left, RawInputModifiers.Alt));
            library.Remove(library.Second);
            rows.Add(window.HistoryRow("Alt+Right", Key.Right, RawInputModifiers.Alt));
            rows.Add(window.HistoryRow("Alt+Left", Key.Left, RawInputModifiers.Alt));
            return rows;
        });

        AssertRows(
            [
                "Alt+Left: page Board, back [], forward [Library]",
                $"Alt+Left: page Manuscript {SecondTitle}, back [Board], forward [Library]",
                $"Alt+Left: page Board, back [], forward [Manuscript {SecondTitle}, Library]",
                "Alt+Right: page Library, back [Board], forward []",
                "Alt+Left: page Board, back [], forward [Library]",
            ],
            rows,
            how);
    }

    // A manuscript the library no longer holds shows today's empty page,
    // "This manuscript is no longer in the library." and nothing else
    // (Form1.ManuscriptPage.vb:153-162; 3.1 row 23): when the manuscript
    // shown is deleted (the library announces the change) and when a request
    // names one the library lacks. A manuscript it holds shows again after.
    // A request that arrives while a library save runs is refused (library
    // save window design W-3), so it reads nothing (shell design 2.6 rule 4)
    // and the page shown stays; asked again once the save has ended, it
    // shows the one asked for.
    [TestMethod]
    [DataRow("Enter")]
    [DataRow("Click")]
    public void AMissingManuscriptShowsTodaysEmptyPage(string how)
    {
        RouteLibrary library = new();

        Dictionary<string, string> facts = Headless.Run(() =>
        {
            using RouteWindow window = RouteWindow.Show(library);
            var facts = new Dictionary<string, string>();
            window.OpenByTitle(FirstTitle, how);
            facts["Before"] = window.PageShows();
            library.Remove(library.First);
            facts["Deleted"] = window.PageShows();
            facts["DeletedPage"] = window.Page;

            window.Go(new PageRequest(PageKey.Manuscript, Guid.NewGuid()));
            facts["Unknown"] = window.PageShows();

            window.Go(new PageRequest(PageKey.Manuscript, library.Third.Id));
            facts["Held"] = window.PageShows();

            library.Session.IsWorking = true;
            bool moved = window.Board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, library.Second.Id)).GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();
            facts["DuringSave"] = (moved ? "moved, " : "refused, ") + window.PageShows();
            library.Session.IsWorking = false;
            library.Session.RaiseChanged();
            Dispatcher.UIThread.RunJobs();
            window.Go(new PageRequest(PageKey.Manuscript, library.Second.Id));
            facts["AfterSave"] = window.PageShows();
            return facts;
        });

        void Expect(string key, string expected) => Assert.AreEqual(expected, facts[key], $"{how}: {key}");
        Expect("Before", $"title \"{FirstTitle}\", section \"Overview\"");
        Expect("Deleted", "missing \"This manuscript is no longer in the library.\"");
        Expect("DeletedPage", "Manuscript (not in the library)");
        Expect("Unknown", "missing \"This manuscript is no longer in the library.\"");
        Expect("Held", $"title \"{ThirdTitle}\", section \"Overview\"");
        Expect("DuringSave", $"refused, title \"{ThirdTitle}\", section \"Overview\"");
        Expect("AfterSave", $"title \"{SecondTitle}\", section \"Overview\"");
    }

    // Opening a manuscript from the Board gives the keyboard to the page's
    // selected section tab (build 9's design 6; today Form1.Shell.vb:707-722).
    // Back with Alt+Left or the keyboard's Back key puts it on the card's
    // title that opened the manuscript (today's ReturnFocusToBoard, #213,
    // #276; B8's rule that Back returns the keyboard to the control that
    // opened the page), and after View route on that card's View route link.
    // Since the Route section is built (#429), View route on the third card
    // shows the Route while the page host gives back the tab the page had when
    // it was left (PageHost's remembered control, the Overview tab), not the
    // Route's: written here as it is, and raised with #429 for the frame.
    // The keys are B7's on every system (Alt is Option on a Mac).
    [TestMethod]
    [DataRow("Enter")]
    [DataRow("Click")]
    public void BackFromAManuscriptPutsTheKeyboardOnItsCardsTitle(string how)
    {
        RouteLibrary library = new();

        (List<string> Rows, string FirstId, string SecondId, string ThirdRouteId) found = Headless.Run(() =>
        {
            using RouteWindow window = RouteWindow.Show(library);
            var rows = new List<string>();
            window.OpenByTitle(FirstTitle, how);
            rows.Add($"{how} on the first title: page {window.Page}, keyboard on {window.KeyboardOn}");
            rows.Add(window.KeyRow("Alt+Left", Key.Left, RawInputModifiers.Alt));

            window.OpenByTitle(SecondTitle, how);
            rows.Add($"{how} on the second title: page {window.Page}, keyboard on {window.KeyboardOn}");
            rows.Add(window.KeyRow("Browser Back", Key.BrowserBack, RawInputModifiers.None));

            window.ViewRoute(ThirdTitle, how);
            rows.Add($"{how} on the third View route: page {window.Page}, keyboard on {window.KeyboardOn}");
            rows.Add(window.KeyRow("Alt+Left", Key.Left, RawInputModifiers.Alt));
            return (rows, window.PartId(FirstTitle, "Title"), window.PartId(SecondTitle, "Title"), window.PartId(ThirdTitle, "ViewRoute"));
        });

        AssertRows(
            [
                $"{how} on the first title: page Manuscript {FirstTitle}, keyboard on Manuscript.Section.Overview",
                $"Alt+Left from Manuscript.Section.Overview: page Board, keyboard on {found.FirstId}",
                $"{how} on the second title: page Manuscript {SecondTitle}, keyboard on Manuscript.Section.Overview",
                $"Browser Back from Manuscript.Section.Overview: page Board, keyboard on {found.SecondId}",
                $"{how} on the third View route: page Manuscript {ThirdTitle} at Route, keyboard on Manuscript.Section.Overview",
                $"Alt+Left from Manuscript.Section.Overview: page Board, keyboard on {found.ThirdRouteId}",
            ],
            found.Rows,
            how);
    }

    // Pictures of the page reached by these routes for people to look at: a
    // manuscript opened at its Route section, and the empty page of one the
    // library no longer holds, in Light and in Dark. The page is shown before
    // the window is, and the window is steady when the picture is taken.
    [TestMethod]
    public void TheRoutedManuscriptPageIsSavedInLight() => SaveRoutedPage(ThemeCase.Light, "light");

    [TestMethod]
    public void TheRoutedManuscriptPageIsSavedInDark() => SaveRoutedPage(ThemeCase.Dark, "dark");

    private void SaveRoutedPage(ThemeCase themeCase, string theme)
    {
        RouteLibrary library = new();
        List<string> paths = Headless.Run(() =>
        {
            themeCase.Apply(Application.Current!);
            var paths = new List<string>();
            foreach ((string name, PageRequest request) in new[]
            {
                ("manuscript-route-request-" + theme, new PageRequest(PageKey.Manuscript, library.Second.Id, BoardViewModel.RouteSection)),
                ("manuscript-route-missing-" + theme, new PageRequest(PageKey.Manuscript, Guid.NewGuid())),
            })
            {
                ShellViewModel shell = App.CreateShell(library.Session);
                shell.Board.Render();
                Assert.IsTrue(shell.Navigator.GoAsync(request).GetAwaiter().GetResult(), $"The navigator did not show {request}.");
                var window = new MainWindow { DataContext = shell, Width = 1280, Height = 800 };
                window.Show();
                Dispatcher.UIThread.RunJobs();
                try
                {
                    Easing.WaitUntilSteady(window);
                    paths.Add(Pictures.Save(window, name, TestContext));
                }
                finally
                {
                    window.Close();
                }
            }

            return paths;
        });

        foreach (string path in paths)
        {
            Assert.IsTrue(File.Exists(path), $"No picture at {path}.");
            TestContext.WriteLine(path);
        }
    }

    private static void AssertRows(IReadOnlyList<string> expected, IReadOnlyList<string> actual, string how) =>
        Assert.AreEqual(string.Join(Environment.NewLine, expected), string.Join(Environment.NewLine, actual), how);

    // Three Pipeline manuscripts held in memory. A removal is announced as a
    // load announces a changed library (LibraryChanged).
    private sealed class RouteLibrary
    {
        public RouteLibrary()
        {
            First = Papers.Paper(FirstTitle);
            Second = Papers.Paper(SecondTitle);
            Third = Papers.Paper(ThirdTitle);
            Session = new MemorySession([First, Second, Third], Papers.Today);
        }

        public Manuscript First { get; }

        public Manuscript Second { get; }

        public Manuscript Third { get; }

        public MemorySession Session { get; }

        public string TitleOf(Guid id) => Session.Library.FirstOrDefault(manuscript => manuscript.Id == id)?.Title ?? "(not in the library)";

        public void Remove(Manuscript manuscript)
        {
            Assert.IsTrue(Session.Library.Remove(manuscript), $"{manuscript.Title} was not in the library.");
            Session.RaiseChanged();
            Dispatcher.UIThread.RunJobs();
        }
    }

    // The app's window over the library, with the moves and readings the
    // tests share.
    private sealed class RouteWindow : IDisposable
    {
        private readonly RouteLibrary _library;

        private RouteWindow(BoardWindow board, RouteLibrary library)
        {
            Board = board;
            _library = library;
            Host = board.Window.FindControl<PageHost>("PageHost") ?? throw new AssertFailedException("The window has no page host.");
        }

        public BoardWindow Board { get; }

        public PageHost Host { get; }

        // The page shown: "Board", "Library", or "Manuscript <title>[ at <section>]".
        public string Page => Describe(Board.Shell.Navigator.Current);

        public string BackHistory => string.Join(", ", Board.Shell.Navigator.BackHistory.Select(Describe));

        public string KeyboardOn => Id(FocusWalk.Focused(Board.Window) as Control);

        public static RouteWindow Show(RouteLibrary library) => new(BoardWindow.Show(library.Session), library);

        // The card's title, by the keyboard (Enter with the keyboard on it,
        // put there by Tab) or by a click.
        public void OpenByTitle(string title, string how) => Press(CardPart(title, "Title"), how);

        public void ViewRoute(string title, string how) => Press(CardPart(title, "ViewRoute"), how);

        public void Press(Key key, RawInputModifiers modifiers)
        {
            Input.Keyboard.Press(Board.Window, key, modifiers);
            Dispatcher.UIThread.RunJobs();
        }

        public void Go(PageRequest request)
        {
            Assert.IsTrue(Board.Shell.Navigator.GoAsync(request).GetAwaiter().GetResult(), $"The navigator did not show {request}.");
            Dispatcher.UIThread.RunJobs();
        }

        // The automation id of a part of the card with that title.
        public string PartId(string title, string part) => Id(CardPart(title, part));

        public string KeyRow(string name, Key key, RawInputModifiers modifiers)
        {
            string from = KeyboardOn;
            Press(key, modifiers);
            return $"{name} from {from}: page {Page}, keyboard on {KeyboardOn}";
        }

        public string HistoryRow(string name, Key key, RawInputModifiers modifiers)
        {
            Press(key, modifiers);
            INavigator navigator = Board.Shell.Navigator;
            return $"{name}: page {Page}, back [{string.Join(", ", navigator.BackHistory.Select(Describe))}], forward [{string.Join(", ", navigator.ForwardHistory.Select(Describe))}]";
        }

        // The page shown, the rail page checked (its radio button) and the
        // rail's one page stop.
        public string RailRow(string name)
        {
            List<RadioButton> items = [.. Board.Window.FindControl<ItemsControl>("RailPages")!.GetVisualDescendants().OfType<RadioButton>()];
            string checkedNow = string.Join(", ", items.Where(item => item.IsChecked == true).Select(AutomationProperties.GetName));
            string stop = string.Join(", ", Board.Shell.RailPages.Where(item => item.IsTabStop).Select(item => item.Label));
            return $"{name}: page {Page}, rail checks {checkedNow}, stop {stop}";
        }

        // What the page host shows for the manuscript page: the title in its
        // header, the section selected, or why nothing shows, read from the
        // page's view, which must be the one visible child; "nothing" for none.
        public string PageShows()
        {
            List<Control> visible = [.. Host.Children.Where(child => child.IsVisible)];
            if (visible.Count != 1 || visible[0] is not ManuscriptPageView view)
            {
                return $"the host shows {string.Join(", ", visible.Select(child => child.GetType().Name))}";
            }

            static string? Shown(ManuscriptPageView view, string name) =>
                view.FindControl<TextBlock>(name) is { IsEffectivelyVisible: true } block ? block.Text : null;

            var parts = new List<string>();
            if (Shown(view, "PageTitle") is { } title)
            {
                parts.Add($"title \"{title}\"");
            }

            if (view.FindControl<Control>("SectionTabs") is { IsEffectivelyVisible: true } && view.SelectedTab() is { } tab)
            {
                parts.Add($"section \"{AutomationProperties.GetName(tab)}\"");
            }

            if (Shown(view, "LoadProblem") is { } missing)
            {
                parts.Add($"missing \"{missing}\"");
            }

            return parts.Count == 0 ? "nothing" : string.Join(", ", parts);
        }

        public void Dispose() => Board.Dispose();

        private static string Id(Control? control) =>
            control is null ? "nothing"
            : AutomationProperties.GetAutomationId(control) is { Length: > 0 } id ? id
            : control.Name ?? control.GetType().Name;

        private string Describe(PageRequest? request) =>
            request is null ? "nothing"
            : request.Page != PageKey.Manuscript ? request.Page.Name
            : "Manuscript " + _library.TitleOf(request.ManuscriptId) + (request.Section is { } section ? " at " + section : string.Empty);

        private Button CardPart(string title, string part)
        {
            Assert.AreEqual("Board", Page, $"The Board is not shown to open {title}.");
            return Board.Card("PipelineShelf", title).Part<Button>(part);
        }

        private void Press(Button target, string how)
        {
            if (how == "Enter")
            {
                target.Focus(NavigationMethod.Tab);
                Dispatcher.UIThread.RunJobs();
                Assert.AreSame(target, FocusWalk.Focused(Board.Window), $"{Id(target)} did not take the keyboard.");
                Press(Key.Enter, RawInputModifiers.None);
            }
            else
            {
                Board.Click(target);
            }
        }
    }
}
