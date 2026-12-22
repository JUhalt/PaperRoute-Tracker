using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Path = System.IO.Path;
using ShapePath = Avalonia.Controls.Shapes.Path;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shell.Rail;

// The rail's collapse and its Online button in the real window, headless
// (#420, build 5, RAILLOOK; Form1.Shell.vb:101-108, 196-208, 312-361;
// RailItems.vb:40-136): the widths, the names, tooltips and Tab order kept
// when collapsed, the current-page mark, Deadlines' dot, the Online button's
// two looks, Work Offline from its menu, the wait while library work runs,
// the two states the target catalog shows, which the legibility sweeps of
// every surface read, and the same sweeps over the collapsed rail, in Light,
// Dark and the contrast themes.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class RailLookWindowTests : StorageCheckedTests
{
    private const int TabLimit = 120;

    private static readonly string[] s_items =
        ["Rail.Board", "Rail.Library", "Rail.Journals", "Rail.Deadlines", "Rail.Insights", "Rail.ImportExport", "Rail.Online", "Rail.Settings", "Rail.Help"];

    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-RailLookWindow-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        LargeLibraryFixture.WriteExample(_root);
    }

    [TestCleanup]
    public void Clean()
    {
        OnlineAccess.Configure(new OnlineServicesSettings());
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

    // Collapsed in Light and Dark: the rail is 60 wide and each item 40, with
    // no label, the brand's words hidden; every item keeps its name and
    // tooltip, Tab meets the rail's stops in the same order, and the Board is
    // still marked the current page. Expanded again, all is as before.
    [TestMethod]
    public void ACollapsedRailKeepsNamesToolTipsOrderAndTheMarkInLightAndDark()
    {
        using DiskLibrarySession session = OpenSession();
        var rows = new List<string>();
        foreach (ThemeVariant variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            rows.AddRange(Headless.Run(() =>
            {
                using BoardWindow board = BoardWindow.Show(session, variant);
                return Collapse(board, variant.ToString()!);
            }));
        }

        AssertCollapseRows(rows, "Light", "Dark");
    }

    // The same under the four Windows contrast themes (ThemeCases).
    [TestMethod]
    public void ACollapsedRailKeepsNamesToolTipsOrderAndTheMarkUnderContrast()
    {
        using DiskLibrarySession session = OpenSession();
        var rows = new List<string>();
        foreach (ThemeCase themeCase in ThemeCase.ContrastCases)
        {
            rows.AddRange(Headless.Run(() =>
            {
                themeCase.Apply(Application.Current!);
                using BoardWindow board = BoardWindow.Show(session);
                return Collapse(board, themeCase.Name);
            }));
        }

        AssertCollapseRows(rows, [.. ThemeCase.ContrastCases.Select(themeCase => themeCase.Name)]);
    }

    // A count on a collapsed rail is today's dot at the icon's top right, in
    // Warning ink (RailItems.vb:84-90); the number stays in what a screen
    // reader reads. Expanded, the count is its pill again and the dot is gone.
    [TestMethod]
    public void DeadlinesCountIsADotOnACollapsedRail()
    {
        using DiskLibrarySession session = OpenSession();
        string[] seen = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            board.Shell.DeadlinesItem.Count = 3;
            Dispatcher.UIThread.RunJobs();
            RadioButton deadlines = Item<RadioButton>(board.Window, "Rail.Deadlines");
            string expanded = CountLook(deadlines);
            board.Click(Item<Button>(board.Window, "Rail.Toggle"));
            string collapsed = CountLook(deadlines);
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "rail-collapsed-light", TestContext);
            return new[] { expanded, collapsed, AutomationProperties.GetHelpText(deadlines) ?? string.Empty };
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "pill shown True (3), dot shown False",
                "pill shown False (3), dot shown True in WarningBrush",
                "Deadlines (Ctrl+4), 3 due",
            },
            seen,
            string.Join(Environment.NewLine, seen));
    }

    // Online in green ink; Working offline on its blue tint with its icon in
    // blue and its label in the page's ink (RailItems.vb:58-59, 94-97, 133),
    // the cloud struck through; the tint stays under the pointer.
    [TestMethod]
    public void TheOnlineButtonShowsOnlineAndWorkingOfflineAsTodays()
    {
        using DiskLibrarySession session = OpenSession();
        var seen = new List<string>();
        foreach (ThemeVariant variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            seen.AddRange(Headless.Run(() =>
            {
                using BoardWindow board = BoardWindow.Show(session, variant);
                Button online = Item<Button>(board.Window, "Rail.Online");
                string before = OnlineLook(board, online);
                board.Shell.SetWorkOfflineAsync(true).GetAwaiter().GetResult();
                Dispatcher.UIThread.RunJobs();
                Easing.WaitUntilSteady(board.Window);
                string after = OnlineLook(board, online);
                Point centre = online.TranslatePoint(new Point(online.Bounds.Width / 2, online.Bounds.Height / 2), board.Window)!.Value;
                board.Window.MouseMove(centre, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                Easing.WaitUntilSteady(board.Window);
                string hovered = "hovered: " + BoardWindow.TokenOf(online, Face(online).Background, "InfoMutedBackgroundBrush", "HoverBackgroundBrush");
                Pictures.Save(board.Window, "rail-working-offline-" + variant.ToString()!.ToLowerInvariant(), TestContext);
                board.Shell.SetWorkOfflineAsync(false).GetAwaiter().GetResult();
                return new[] { variant + " " + before, variant + " " + after, variant + " " + hovered };
            }));
        }

        CollectionAssert.AreEqual(
            new[]
            {
                "Light \"Online\": face clear, glyph SuccessBrush, label SuccessBrush",
                "Light \"Working offline\": face InfoMutedBackgroundBrush, glyph InfoBrush, label PrimaryTextBrush, struck through True",
                "Light hovered: InfoMutedBackgroundBrush",
                "Dark \"Online\": face clear, glyph SuccessBrush, label SuccessBrush",
                "Dark \"Working offline\": face InfoMutedBackgroundBrush, glyph InfoBrush, label PrimaryTextBrush, struck through True",
                "Dark hovered: InfoMutedBackgroundBrush",
            },
            seen,
            string.Join(Environment.NewLine, seen));
    }

    // Work Offline from the Online button's context menu, opened with
    // Shift+F10 from the keyboard: checked while on, today's tooltip, and a
    // choice that turns the gate offline and back.
    [TestMethod]
    public void WorkOfflineIsTurnedOnAndOffFromTheOnlineButtonsMenu()
    {
        using DiskLibrarySession session = OpenSession();
        string[] seen = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            Button online = Item<Button>(board.Window, "Rail.Online");
            ContextMenu menu = online.ContextMenu ?? throw new AssertFailedException("The Online button has no menu.");
            var found = new List<string>();
            foreach (bool turnOn in new[] { true, false })
            {
                online.Focus(NavigationMethod.Tab);
                board.Press(Key.F10, RawInputModifiers.Shift);
                MenuItem item = menu.Items.OfType<MenuItem>().Single();
                found.Add($"menu open {menu.IsOpen}, \"{AutomationProperties.GetName(item)}\" ({AutomationProperties.GetAutomationId(item)}) checked {item.IsChecked}, tip \"{ToolTip.GetTip(item)}\"");
                item.Command!.Execute(null);
                menu.Close();
                Dispatcher.UIThread.RunJobs();
                BoardWindow.WaitFor(() => OnlineAccess.IsWorkingOffline == turnOn, TimeSpan.FromSeconds(10));
                found.Add($"offline {OnlineAccess.IsWorkingOffline}, button \"{AutomationProperties.GetName(online)}\", checked {item.IsChecked}, notice \"{board.Shell.Notice}\"");
            }

            return found.ToArray();
        });

        const string Tip = "tip \"Stop every online service, update checks included, until you turn this off.\"";
        CollectionAssert.AreEqual(
            new[]
            {
                "menu open True, \"Work Offline\" (Rail.Online.WorkOffline) checked False, " + Tip,
                "offline True, button \"Working offline\", checked True, notice \"" + RailWords.NowOffline + "\"",
                "menu open True, \"Work Offline\" (Rail.Online.WorkOffline) checked True, " + Tip,
                "offline False, button \"Online\", checked False, notice \"" + RailWords.NowOnline + "\"",
            },
            seen,
            string.Join(Environment.NewLine, seen));
    }

    // While library work runs the window holds a click on the toggle, as
    // today's disabled window does (library save window design W-2); once it
    // has ended, the click collapses the rail.
    [TestMethod]
    public void TheToggleWaitsWhileLibraryWorkRuns()
    {
        var session = new MemorySession([], Papers.Today) { SavesSettings = true };
        string[] seen = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            Button toggle = Item<Button>(board.Window, "Rail.Toggle");
            session.SetWorking(true);
            board.Click(toggle);
            string busy = $"while busy: collapsed {board.Shell.IsRailCollapsed}";
            session.SetWorking(false);
            board.Click(toggle);
            return new[] { busy, $"after: collapsed {board.Shell.IsRailCollapsed}, setting {session.Settings.NavigationCollapsed}" };
        });

        CollectionAssert.AreEqual(new[] { "while busy: collapsed False", "after: collapsed True, setting True" }, seen, string.Join(Environment.NewLine, seen));
    }

    // The target catalog shows the rail in two states (Window/Main: "rail"
    // and "rail-working-offline"), which the sweeps of every surface read
    // (R5, R7, R8 and R9 over TargetSurfaceCatalog): with Online, and with
    // Working offline and a count. The second turns the process-wide gate
    // offline; it is online again once the rail has left its window, so no
    // later test meets a gate working offline.
    [TestMethod]
    public void TheCatalogShowsTheRailWithOnlineAndWithWorkingOffline()
    {
        TargetSurface[] surfaces = [.. TargetSurfaceCatalog.Surfaces.Where(surface => surface.Key == "Window/Main")];
        CollectionAssert.AreEqual(new[] { "Window/Main/rail", "Window/Main/rail-working-offline" }, surfaces.Select(surface => surface.Name).ToArray());

        var seen = new List<string>();
        foreach (TargetSurface surface in surfaces)
        {
            using DiskLibrarySession session = OpenSession();
            seen.Add(Headless.Run(() =>
            {
                var rail = (Border)surface.Create(session);
                var window = new Window { Width = surface.Width, Height = surface.Height, Content = rail };
                window.Show();
                Dispatcher.UIThread.RunJobs();
                Button online = Item<Button>(window, "Rail.Online");
                RadioButton deadlines = Item<RadioButton>(window, "Rail.Deadlines");
                string look = $"{surface.State}: rail {rail.Bounds.Width}, \"{AutomationProperties.GetName(online)}\", gate offline {OnlineAccess.IsWorkingOffline}" +
                              (surface.State == "rail-working-offline" ? ", " + CountLook(deadlines) : string.Empty);
                window.Close();
                return look;
            }) + $", afterwards offline {OnlineAccess.IsWorkingOffline}");
        }

        CollectionAssert.AreEqual(
            new[]
            {
                "rail: rail 208, \"Online\", gate offline False, afterwards offline False",
                "rail-working-offline: rail 208, \"Working offline\", gate offline True, pill shown True (3), dot shown False, afterwards offline False",
            },
            seen,
            string.Join(Environment.NewLine, seen));
    }

    // The collapsed rail under the sweeps (the harness design, part 2.1). It
    // draws no text, which the catalog's sweeps ask of every surface, so it
    // is swept here, with Working offline and Deadlines' dot: R5 (light
    // parts) in Dark, R9 (edges and focus) under the contrast themes, and R7
    // and R8 over whatever text it draws, in every theme case.
    [TestMethod]
    public void TheCollapsedRailPassesTheLegibilitySweeps()
    {
        var subject = new SweepSubject("Window/Main/rail-collapsed", TargetSurfaceCatalog.ExampleLibrary, RailSurfaces.Width, 800, RailSurfaces.Collapsed);
        IReadOnlyList<KnownFailure> known = KnownFailures.Load();
        var findings = new List<Finding>();
        int parts = 0;
        int focus = 0;
        foreach (ThemeCase themeCase in ThemeCase.All)
        {
            SweepFrame read = Sweep.Read(subject, themeCase, TestContext);
            parts += read.Parts.Count;
            findings.AddRange(Rules.R7(read.Texts));
            findings.AddRange(Rules.R8(read.DisabledTexts));
            if (themeCase == ThemeCase.Dark)
            {
                findings.AddRange(Rules.R5(themeCase.Name, read.Parts, R5AllowList.Entries));
            }
        }

        foreach (ThemeCase themeCase in (IEnumerable<ThemeCase>)[.. ThemeCase.ContrastCases, ThemeCase.Fallback])
        {
            SweepFrame read = Sweep.Read(subject, themeCase, TestContext, walkFocus: true);
            focus += read.Focus.Count(change => change.NotJudged is null);
            findings.AddRange(Rules.R9Edges(read.Edges));
            findings.AddRange(Rules.R9Focus(read.Focus));
        }

        TestContext.WriteLine($"{parts} painted parts read, {focus} focusable controls judged.");
        Assert.IsFalse(OnlineAccess.IsWorkingOffline, "The sweeps left the gate working offline.");
        Assert.IsGreaterThan(0, parts, "The sweep read no painted part of the collapsed rail.");
        Assert.IsGreaterThan(0, focus, "The sweep judged no focusable control of the collapsed rail.");
        findings = [.. findings.Where(finding => !KnownFailures.Lists(known, finding))];
        Assert.IsEmpty(findings, string.Join(Environment.NewLine, findings));
    }

    // Collapses the rail with its toggle and expands it again, reading the
    // rail at each state.
    private static List<string> Collapse(BoardWindow board, string theme)
    {
        Button toggle = Item<Button>(board.Window, "Rail.Toggle");
        var rows = new List<string> { theme + " expanded: " + RailLook(board) };
        board.Click(toggle);
        rows.Add(theme + " collapsed: " + RailLook(board));
        rows.Add(theme + " collapsed order: " + RailOrder(board));
        board.Click(Item<RadioButton>(board.Window, "Rail.Library"));
        rows.Add(theme + " collapsed, Library: " + Mark(board));
        board.Click(Item<RadioButton>(board.Window, "Rail.Board"));
        board.Click(toggle);
        rows.Add(theme + " expanded again: " + RailLook(board));
        rows.Add(theme + " expanded order: " + RailOrder(board));
        return rows;
    }

    private static void AssertCollapseRows(List<string> rows, params string[] themes)
    {
        string names = string.Join(", ", s_items.Select(id => id switch
        {
            "Rail.Board" => "Board \"Board (Ctrl+1)\"",
            "Rail.Library" => "Library \"Library (Ctrl+2)\"",
            "Rail.Journals" => "Journals \"Journals (Ctrl+3)\"",
            "Rail.Deadlines" => "Deadlines \"Deadlines (Ctrl+4)\"",
            "Rail.Insights" => "Insights \"Insights (Ctrl+5)\"",
            "Rail.ImportExport" => "Import & Export \"Import & Export (Ctrl+6)\"",
            "Rail.Online" => "Online \"Online: PaperRoute goes online for the features listed in Online services. Choose to review Online services.\"",
            "Rail.Settings" => "Settings \"Settings\"",
            _ => "Help \"User Guide (F1)\"",
        }));
        const string Order = "Rail.Toggle, Rail.Board, Rail.Online, Rail.Settings, Rail.Help";
        var expected = new List<string>();
        foreach (string theme in themes)
        {
            expected.Add($"{theme} expanded: rail 208, items 187, labels shown True, brand shown True, toggle \"Collapse navigation\" at row 0 column 2, Board marked AccentMutedBackgroundBrush; {names}");
            expected.Add($"{theme} collapsed: rail 60, items 39, labels shown False, brand shown False, toggle \"Expand navigation\" at row 1 column 0, Board marked AccentMutedBackgroundBrush; {names}");
            expected.Add($"{theme} collapsed order: {Order}");
            expected.Add($"{theme} collapsed, Library: Library checked, face AccentMutedBackgroundBrush");
            expected.Add($"{theme} expanded again: rail 208, items 187, labels shown True, brand shown True, toggle \"Collapse navigation\" at row 0 column 2, Board marked AccentMutedBackgroundBrush; {names}");
            expected.Add($"{theme} expanded order: {Order}");
        }

        Assert.AreEqual(string.Join(Environment.NewLine, expected), string.Join(Environment.NewLine, rows));
    }

    private static string RailLook(BoardWindow board)
    {
        // An item's face fades to its new color, so the colors are read once
        // no fade runs (here, in Mark and in OnlineLook).
        Easing.WaitUntilSteady(board.Window);
        Window window = board.Window;
        Border rail = window.FindControl<Border>("Rail")!;
        Button toggle = Item<Button>(window, "Rail.Toggle");
        IReadOnlyList<Control> items = [.. s_items.Select(id => Item<Control>(window, id))];
        string widths = string.Join("/", items.Select(item => item.Bounds.Width).Distinct());
        bool labels = items.SelectMany(item => item.GetVisualDescendants().OfType<TextBlock>().Where(text => text.Classes.Contains("rail-label"))).All(text => text.IsEffectivelyVisible);
        bool brand = window.FindControl<TextBlock>("RailBrand")!.IsEffectivelyVisible;
        string names = string.Join(", ", items.Select(item => $"{AutomationProperties.GetName(item)} \"{ToolTip.GetTip(item)}\""));
        return $"rail {rail.Bounds.Width}, items {widths}, labels shown {labels}, brand shown {brand}, toggle \"{AutomationProperties.GetName(toggle)}\" at row {Grid.GetRow(toggle)} column {Grid.GetColumn(toggle)}, " +
               $"Board marked {BoardWindow.TokenOf(toggle, Face(Item<RadioButton>(window, "Rail.Board")).Background, "AccentMutedBackgroundBrush")}; {names}";
    }

    // The rail's Tab stops, in the order Tab meets them.
    private static string RailOrder(BoardWindow board)
    {
        Border rail = board.Window.FindControl<Border>("Rail")!;
        List<string> stops = [.. FocusWalk.Tab(board.Window, TabLimit)
            .Where(stop => rail.IsVisualAncestorOf(stop))
            .Select(stop => AutomationProperties.GetAutomationId(stop) ?? stop.GetType().Name)
            .Distinct()];

        // The walk goes on from the control that holds the keyboard (the
        // toggle, just clicked) and comes round to it; the order is told from
        // the rail's first stop (PageHostTests checks that Tab starts there).
        int first = stops.IndexOf("Rail.Toggle");
        return string.Join(", ", first <= 0 ? stops : [.. stops.Skip(first), .. stops.Take(first)]);
    }

    private static string Mark(BoardWindow board)
    {
        Easing.WaitUntilSteady(board.Window);
        string checkedItems = string.Join(", ", s_items.Take(6).Select(id => Item<RadioButton>(board.Window, id)).Where(item => item.IsChecked == true).Select(AutomationProperties.GetName));
        RadioButton library = Item<RadioButton>(board.Window, "Rail.Library");
        return $"{checkedItems} checked, face {BoardWindow.TokenOf(library, Face(library).Background, "AccentMutedBackgroundBrush")}";
    }

    private static string CountLook(RadioButton item)
    {
        Border pill = item.GetVisualDescendants().OfType<Border>().Single(border => border.Classes.Contains("rail-badge"));
        Ellipse dot = item.GetVisualDescendants().OfType<Ellipse>().Single(ellipse => ellipse.Classes.Contains("rail-dot"));
        bool pillShown = pill.IsEffectivelyVisible && pill.Opacity > 0 && pill.Bounds.Width > 0;
        bool dotShown = dot.IsEffectivelyVisible && dot.Opacity > 0 && dot.Bounds.Width > 0;
        string text = pill.GetVisualDescendants().OfType<TextBlock>().Single().Text ?? string.Empty;
        return $"pill shown {pillShown} ({text}), dot shown {dotShown}" + (dotShown ? " in " + BoardWindow.TokenOf(item, dot.Fill, "WarningBrush") : string.Empty);
    }

    private static string OnlineLook(BoardWindow board, Button online)
    {
        Easing.WaitUntilSteady(board.Window);
        ShapePath glyph = online.GetVisualDescendants().OfType<ShapePath>().Single();
        TextBlock label = online.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Classes.Contains("rail-label"));
        IBrush? face = Face(online).Background;
        string faceText = face is null || (face is ISolidColorBrush { Color.A: 0 }) ? "clear" : BoardWindow.TokenOf(online, face, "InfoMutedBackgroundBrush", "HoverBackgroundBrush");
        string look = $"\"{AutomationProperties.GetName(online)}\": face {faceText}, glyph {BoardWindow.TokenOf(online, glyph.Stroke, "SuccessBrush", "InfoBrush", "SecondaryTextBrush")}, " +
                      $"label {BoardWindow.TokenOf(online, label.Foreground, "SuccessBrush", "InfoBrush", "PrimaryTextBrush")}";
        return board.Shell.IsWorkingOffline ? look + $", struck through {glyph.Data?.Bounds.Top < 3}" : look;
    }

    private static ContentPresenter Face(Control item) =>
        item.GetVisualDescendants().OfType<ContentPresenter>().First(part => part.Name == "PART_ContentPresenter");

    private static T Item<T>(Visual root, string id)
        where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(control => AutomationProperties.GetAutomationId(control) == id)
        ?? throw new AssertFailedException($"Nothing in the window is a {typeof(T).Name} with the automation id {id}.");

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
}
