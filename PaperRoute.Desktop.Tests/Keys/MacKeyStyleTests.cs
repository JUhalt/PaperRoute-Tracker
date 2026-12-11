using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Keys;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Keys;

// The two key styles of the window (macOS design MC4b, #439). Windows and
// Linux keep today's Ctrl and Alt keys (Form1.ProcessCmdKey,
// Form1.vb:2539-2600); on macOS the window binds the Command key for every
// one of the key map's 13 rows, and every tooltip and screen-reader name in
// the window says the Command key. Option with an arrow, Command with an
// arrow and the Command editing keys are left to the text box that has the
// keyboard.
//
// The headless platform is the same on every system, so each test makes the
// style it checks explicitly (App.CreateShell with a KeyStyle) and presses
// the Command key as Avalonia reports it, Meta. The test-facing shells stay
// in the PC style, so the other key tests and the checked-in trees keep
// their meaning; the Mac's tree is held here to the PC's with the Mac's
// names.
[TestClass]
public sealed partial class MacKeyStyleTests : StorageCheckedTests
{
    private const string PcNames =
        "Ctrl+1 | Ctrl+2 | Ctrl+3 | Ctrl+4 | Ctrl+5 | Ctrl+6 | Ctrl+F | Ctrl+S | Alt+Left | Alt+Right | Browser Back | Browser Forward | F1";

    private const string MacNames =
        "Command-1 | Command-2 | Command-3 | Command-4 | Command-5 | Command-6 | Command-F | Command-S | Command-[ | Command-] | Browser Back | Browser Forward | F1";

    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-MacKeys-" + Guid.NewGuid().ToString("N"));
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

    // The key map keeps its 13 rows, in the User Guide's order. Each row has
    // a PC name, today's, and a Mac name, both from the one table
    // (ShortcutNames) wherever it has one, and each name is read back as the
    // first key of its own row in its own style.
    [TestMethod]
    public void EveryRowHasAPcAndAMacName()
    {
        IReadOnlyList<ShellKey> rows = ShellKeys.Table;
        Assert.HasCount(13, rows, "The key map has the guide's 13 rows.");
        Assert.AreEqual(PcNames, string.Join(" | ", rows.Select(row => row.NameIn(KeyStyle.Pc))));
        Assert.AreEqual(MacNames, string.Join(" | ", rows.Select(row => row.NameIn(KeyStyle.Mac))));

        var problems = new List<string>();
        foreach (ShellKey row in rows)
        {
            KeyGesture pc = ParsePc(row.GuideName);
            KeyGesture mac = ParseMac(row.MacName);
            if (!pc.Equals(row.Gestures[0]))
            {
                problems.Add($"{row.GuideName} reads as {Describe(pc)}, but the row's first PC key is {Describe(row.Gestures[0])}");
            }

            if (!mac.Equals(row.MacGestures[0]))
            {
                problems.Add($"{row.MacName} reads as {Describe(mac)}, but the row's first Mac key is {Describe(row.MacGestures[0])}");
            }
        }

        ShortcutNames pcTable = ShortcutNames.Pc;
        ShortcutNames macTable = ShortcutNames.Mac;
        string[] fromTable =
        [
            .. Enumerable.Range(1, 6).Select(pcTable.Page), pcTable.Search, pcTable.Save, pcTable.Back, pcTable.Forward, pcTable.Help,
            .. Enumerable.Range(1, 6).Select(macTable.Page), macTable.Search, macTable.Save, macTable.Back, macTable.Forward, macTable.Help,
        ];
        string[] fromMap =
        [
            .. rows.Where(row => row.GuideName != "Browser Back" && row.GuideName != "Browser Forward").Select(row => row.GuideName),
            .. rows.Where(row => row.MacName != "Browser Back" && row.MacName != "Browser Forward").Select(row => row.MacName),
        ];
        CollectionAssert.AreEqual(fromTable, fromMap, "The key map's names are not the one table's.");
        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // Windows and Linux keep today's keys exactly: Ctrl+1 to Ctrl+6 on the
    // top row and the number pad, Ctrl+F, Ctrl+S, Alt+Left, Alt+Right, the
    // Browser keys and F1 (Form1.vb:2539-2600).
    [TestMethod]
    public void TheWindowsAndLinuxKeysAreUnchanged() =>
        Assert.AreEqual(
            "Ctrl+1: Control+D1, Control+NumPad1 | Ctrl+2: Control+D2, Control+NumPad2 | Ctrl+3: Control+D3, Control+NumPad3 | " +
            "Ctrl+4: Control+D4, Control+NumPad4 | Ctrl+5: Control+D5, Control+NumPad5 | Ctrl+6: Control+D6, Control+NumPad6 | " +
            "Ctrl+F: Control+F | Ctrl+S: Control+S | Alt+Left: Alt+Left | Alt+Right: Alt+Right | " +
            "Browser Back: BrowserBack | Browser Forward: BrowserForward | F1: F1",
            KeysOf(KeyStyle.Pc));

    // The Mac's keys (MC4b's table): Command-1 to Command-6 on the top row
    // and the number pad, Command-F, Command-S, Command-[ and Command-] for
    // Back and Forward, the Browser keys, and F1 with Command-?.
    [TestMethod]
    public void TheMacKeysAreTheCommandKeys() =>
        Assert.AreEqual(
            "Command-1: Meta+D1, Meta+NumPad1 | Command-2: Meta+D2, Meta+NumPad2 | Command-3: Meta+D3, Meta+NumPad3 | " +
            "Command-4: Meta+D4, Meta+NumPad4 | Command-5: Meta+D5, Meta+NumPad5 | Command-6: Meta+D6, Meta+NumPad6 | " +
            "Command-F: Meta+F | Command-S: Meta+S | Command-[: Meta+[ | Command-]: Meta+] | " +
            "Browser Back: BrowserBack | Browser Forward: BrowserForward | F1: F1, Shift+Meta+/",
            KeysOf(KeyStyle.Mac));

    // The PC style binds no Command key, and the Mac style no Control or
    // Option key (Apple: avoid Control as a modifier; Option is the text
    // box's). The tooth: a planted Mac row on Control+1 and a planted PC row
    // on Command-1 are both reported.
    [TestMethod]
    public void PcStyleBindsNoCommandKeyAndMacStyleNoControlOrAltKey()
    {
        Assert.IsEmpty(StyleFaults(ShellKeys.Table), string.Join(Environment.NewLine, StyleFaults(ShellKeys.Table)));

        ShellKey planted = ShellKeys.Table[0] with
        {
            Gestures = [new KeyGesture(Key.D1, KeyModifiers.Meta)],
            MacGestures = [new KeyGesture(Key.D1, KeyModifiers.Control)],
        };
        Assert.AreEqual(
            "Ctrl+1 binds Meta+D1 in the PC style | Command-1 binds Control+D1 in the Mac style",
            string.Join(" | ", StyleFaults([planted])),
            "The planted rows are not reported (the tooth).");
    }

    // No Mac key of the window takes a key a Mac text box uses: Command with
    // C, X, V, Z, Y, A, an arrow (Command-Up and Command-Down go to the ends
    // of the text), Home, End or Backspace; Option with an arrow (by word),
    // Backspace or Delete; and each with Shift (Avalonia's Apple keys,
    // PlatformHotkeyConfiguration, written out because that configuration is
    // internal). The tooth: a planted Command-C row is reported.
    [TestMethod]
    public void NoMacShortcutTakesATextBoxKey()
    {
        HashSet<KeyGesture> textKeys = TextBoxMacKeys();
        List<string> taken = TakenTextKeys(ShellKeys.Table, textKeys);
        Assert.IsEmpty(taken, string.Join(Environment.NewLine, taken));

        ShellKey planted = ShellKeys.Table[6] with { MacGestures = [new KeyGesture(Key.C, KeyModifiers.Meta)] };
        Assert.AreEqual("Command-F takes the text box's Meta+C", string.Join(" | ", TakenTextKeys([planted], textKeys)), "The planted Command-C row is not reported (the tooth).");
    }

    // The app's shell factories: the two the tests use stay in the PC style;
    // the one the running app calls takes a style, and the shell's window
    // binds exactly that style's keys, every gesture of every row.
    [TestMethod]
    public void TheShellBindsTheKeysOfItsStyle()
    {
        using DiskLibrarySession session = OpenSession();

        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            if (!ReferenceEquals(ShortcutNames.Pc, App.CreateShell(session).ShortcutNames)
                || !ReferenceEquals(ShortcutNames.Pc, App.CreateShell(session, PageCatalog.Standard).ShortcutNames))
            {
                found.Add("A test-facing shell is not in the PC style");
            }

            foreach (KeyStyle style in new[] { KeyStyle.Pc, KeyStyle.Mac })
            {
                ShellViewModel shell = App.CreateShell(session, PageCatalog.Standard, style);
                if (!ReferenceEquals(ShortcutNames.For(style), shell.ShortcutNames))
                {
                    found.Add($"The {style} shell names its keys in the {shell.ShortcutNames.Style} style");
                }

                string bound = string.Join(", ", ShellKeys.BindingsFor(shell).Select(binding => Describe(binding.Gesture!)));
                string expected = string.Join(", ", ShellKeys.Table.SelectMany(row => row.GesturesIn(style)).Select(Describe));
                if (bound != expected)
                {
                    found.Add($"The {style} shell binds {bound}, not {expected}");
                }
            }

            return found;
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // The six page rows (Form1.vb:2562-2580): each key of the style, above
    // the letters and on the number pad, opens its page from the Board's
    // search box (from Library's rail item for the Board), checks its rail
    // item and is consumed.
    [TestMethod]
    [DataRow(KeyStyle.Pc)]
    [DataRow(KeyStyle.Mac)]
    public void PageKeysOpenTheirPages(KeyStyle style)
    {
        using DiskLibrarySession session = OpenSession();

        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            MainWindow window = ShowShell(App.CreateShell(session, PageCatalog.Standard, style));
            try
            {
                var shell = (ShellViewModel)window.DataContext!;
                for (int digit = 1; digit <= 6; digit++)
                {
                    ShellKey row = ShellKeys.Table[digit - 1];
                    PageCatalogRow page = PageCatalog.Standard.Rows.Single(candidate => candidate.Digit == digit);
                    foreach (KeyGesture gesture in row.GesturesIn(style))
                    {
                        PageKey start = page.Key == PageKey.Board ? PageKey.Library : PageKey.Board;
                        Go(shell, start);
                        Control at = start == PageKey.Board ? InTheSearchBox(window, 2) : OnTheCheckedRailItem(window);
                        bool handled = WindowKeyTests.HandledOnArrival(at, gesture.Key, () => Press(window, gesture));
                        string got = $"{shell.Navigator.Current?.Page.Name}, rail {CheckedItems(window)}, consumed {handled}";
                        string want = $"{page.Key.Name}, rail {page.Label}, consumed True";
                        if (got != want)
                        {
                            found.Add($"{row.NameIn(style)} ({Describe(gesture)}): {got}, not {want}");
                        }
                    }
                }
            }
            finally
            {
                window.Close();
            }

            return found;
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // The search row (Form1.vb:2553-2560): from Library's and Journals' rail
    // items the style's key shows the Board and puts the keyboard in its
    // search box with the text selected.
    [TestMethod]
    [DataRow(KeyStyle.Pc)]
    [DataRow(KeyStyle.Mac)]
    public void SearchOpensTheBoardAndSelectsTheSearch(KeyStyle style)
    {
        using DiskLibrarySession session = OpenSession();
        KeyGesture search = ShellKeys.Table[6].GesturesIn(style)[0];

        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            MainWindow window = ShowShell(App.CreateShell(session, PageCatalog.Standard, style));
            try
            {
                var shell = (ShellViewModel)window.DataContext!;
                shell.Board.SearchText = "memory";
                Dispatcher.UIThread.RunJobs();
                TextBox box = SearchBox(window);
                foreach (PageKey from in new[] { PageKey.Library, PageKey.Journals })
                {
                    Go(shell, from);
                    Control at = OnTheCheckedRailItem(window);
                    bool handled = WindowKeyTests.HandledOnArrival(at, search.Key, () => Press(window, search));
                    if (!handled || !ReferenceEquals(shell.CurrentPage, shell.Board) || CheckedItems(window) != "Board")
                    {
                        found.Add($"From {from.Name}: consumed {handled}, the page shown {shell.Navigator.Current}, the rail checks \"{CheckedItems(window)}\"");
                    }

                    if (!ReferenceEquals(Focused(window), box) || box.SelectedText != "memory")
                    {
                        found.Add($"From {from.Name}: the keyboard is on {Focused(window)} with \"{box.SelectedText}\" selected");
                    }
                }
            }
            finally
            {
                window.Close();
            }

            return found;
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // The save row (Form1.vb:2546-2551): the style's key saves a page that
    // can save now, once, and is consumed; on the Board and on a saving page
    // that cannot save it passes on to the control that has the keyboard.
    [TestMethod]
    [DataRow(KeyStyle.Pc)]
    [DataRow(KeyStyle.Mac)]
    public void SaveSavesOnlyAPageThatCanSave(KeyStyle style)
    {
        using DiskLibrarySession session = OpenSession();
        var page = new SavingPage();
        KeyGesture save = ShellKeys.Table[7].GesturesIn(style)[0];

        (List<string> problems, int saves) = Headless.Run(() =>
        {
            var found = new List<string>();
            var catalog = new PageCatalog(PageCatalog.Standard.Rows.Select(row => row.Key == PageKey.Library ? row with { Make = _ => page } : row));
            MainWindow window = ShowShell(App.CreateShell(session, catalog, style));
            try
            {
                var shell = (ShellViewModel)window.DataContext!;
                if (WindowKeyTests.HandledOnArrival(InTheSearchBox(window, 0), save.Key, () => Press(window, save)))
                {
                    found.Add("On the Board, the key did not reach the search box");
                }

                Go(shell, PageKey.Library);
                if (WindowKeyTests.HandledOnArrival(OnTheCheckedRailItem(window), save.Key, () => Press(window, save)) || page.Saves != 0)
                {
                    found.Add("On a page that cannot save now, the key did not reach the rail item, or saved");
                }

                page.CanSave = true;
                if (!WindowKeyTests.HandledOnArrival(OnTheCheckedRailItem(window), save.Key, () => Press(window, save)))
                {
                    found.Add("On a page that can save, the key reached the rail item");
                }
            }
            finally
            {
                window.Close();
            }

            return (found, page.Saves);
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
        Assert.AreEqual(1, saves, $"{ShellKeys.Table[7].NameIn(style)} did not save the page once.");
    }

    // The Back and Forward rows (Form1.vb:2582-2587): the style's keys walk
    // the history through Board, Library and Deadlines, the keys pressed from
    // the Board's search box whenever the Board shows, and are consumed.
    [TestMethod]
    [DataRow(KeyStyle.Pc)]
    [DataRow(KeyStyle.Mac)]
    public void BackAndForwardWalkTheHistory(KeyStyle style) =>
        Assert.AreEqual(ExpectedWalk, Walk(style, ShellKeys.Table[8].GesturesIn(style)[0], ShellKeys.Table[9].GesturesIn(style)[0]));

    // The keyboard's Back and Forward keys do the same in both styles.
    [TestMethod]
    [DataRow(KeyStyle.Pc)]
    [DataRow(KeyStyle.Mac)]
    public void BrowserKeysWalkTheHistory(KeyStyle style) =>
        Assert.AreEqual(ExpectedWalk, Walk(style, ShellKeys.Table[10].GesturesIn(style)[0], ShellKeys.Table[11].GesturesIn(style)[0]));

    // The help row (Form1.vb:2589-2591): F1 in both styles, and Command-? on
    // a Mac, give the guide's notice (the trial's, until B9), consumed.
    [TestMethod]
    [DataRow(KeyStyle.Pc)]
    [DataRow(KeyStyle.Mac)]
    public void HelpKeysGiveTheGuide(KeyStyle style)
    {
        using DiskLibrarySession session = OpenSession();

        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            MainWindow window = ShowShell(App.CreateShell(session, PageCatalog.Standard, style));
            try
            {
                var shell = (ShellViewModel)window.DataContext!;
                foreach (KeyGesture gesture in ShellKeys.Table[12].GesturesIn(style))
                {
                    ((IInteractions)shell).Notice("Before the key.");
                    bool handled = WindowKeyTests.HandledOnArrival(InTheSearchBox(window, 0), gesture.Key, () => Press(window, gesture));
                    if (!handled || shell.Notice != ShellViewModel.HelpNotice)
                    {
                        found.Add($"{Describe(gesture)}: consumed {handled}, the notice \"{shell.Notice}\"");
                    }
                }
            }
            finally
            {
                window.Close();
            }

            return found;
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // The other style's keys do nothing: in the Mac's window, Control-1 to
    // Control-6, Control-F, Control-S and Option-Left and Option-Right; in the
    // PC's, every Command key. Pressed on Library's rail item, each leaves the
    // page, the history and the notice as they were and reaches the item.
    [TestMethod]
    [DataRow(KeyStyle.Pc)]
    [DataRow(KeyStyle.Mac)]
    public void TheOtherStylesKeysDoNothing(KeyStyle style)
    {
        using DiskLibrarySession session = OpenSession();
        KeyStyle other = style == KeyStyle.Mac ? KeyStyle.Pc : KeyStyle.Mac;
        var own = ShellKeys.Table.SelectMany(row => row.GesturesIn(style)).ToHashSet();
        List<KeyGesture> foreign = [.. ShellKeys.Table.SelectMany(row => row.GesturesIn(other)).Where(gesture => !own.Contains(gesture))];

        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            MainWindow window = ShowShell(App.CreateShell(session, PageCatalog.Standard, style));
            try
            {
                var shell = (ShellViewModel)window.DataContext!;
                Go(shell, PageKey.Library);
                foreach (KeyGesture gesture in foreign)
                {
                    ((IInteractions)shell).Notice("Before the key.");
                    int back = shell.Navigator.BackHistory.Count;
                    int forward = shell.Navigator.ForwardHistory.Count;
                    bool handled = WindowKeyTests.HandledOnArrival(OnTheCheckedRailItem(window), gesture.Key, () => Press(window, gesture));
                    if (handled || shell.Navigator.Current?.Page != PageKey.Library || shell.Notice != "Before the key."
                        || shell.Navigator.BackHistory.Count != back || shell.Navigator.ForwardHistory.Count != forward)
                    {
                        found.Add($"{Describe(gesture)}: consumed {handled}, the page shown {shell.Navigator.Current}, the notice \"{shell.Notice}\"");
                    }
                }
            }
            finally
            {
                window.Close();
            }

            return found;
        });

        Assert.HasCount(style == KeyStyle.Mac ? 16 : 17, foreign, "The other style's keys.");
        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // Option with Left or Right moves by word in a Mac text box, and the Mac
    // window leaves those keys to it: in the Board's search box, with the
    // running configuration moving by word with Option (as Avalonia's Apple
    // keys do), Option-Left arrives unhandled, the caret goes one word back,
    // Option-Right one word on, and the Board stays, its history empty. The
    // tooth: in the PC style the window takes Alt+Left as Back, and the caret
    // stays.
    [TestMethod]
    [DataRow(KeyStyle.Pc)]
    [DataRow(KeyStyle.Mac)]
    public void OptionArrowsAreLeftToTheTextBoxOnAMac(KeyStyle style)
    {
        using DiskLibrarySession session = OpenSession();

        string walk = Headless.Run(() =>
        {
            MainWindow window = ShowShell(App.CreateShell(session, PageCatalog.Standard, style));
            List<(PlatformHotkeyConfiguration Configuration, KeyModifiers Was)> changed = [];
            try
            {
                if (Application.Current?.PlatformSettings?.HotkeyConfiguration is { } configuration)
                {
                    changed.Add((configuration, configuration.WholeWordTextActionModifiers));
                    configuration.WholeWordTextActionModifiers = KeyModifiers.Alt;
                }

                Assert.AreNotEqual(0, changed.Count, "The running configuration has no hotkey configuration.");
                var shell = (ShellViewModel)window.DataContext!;
                shell.Board.SearchText = "teaching memory";
                Dispatcher.UIThread.RunJobs();
                var box = (TextBox)InTheSearchBox(window, 15);
                var steps = new List<string>();
                foreach (Key key in new[] { Key.Left, Key.Right })
                {
                    bool handled = WindowKeyTests.HandledOnArrival(box, key, () => Keyboard.Press(window, key, RawInputModifiers.Alt));
                    steps.Add($"{key}: consumed {handled}, caret {box.CaretIndex}, page {shell.Navigator.Current?.Page.Name}, history {shell.Navigator.BackHistory.Count + shell.Navigator.ForwardHistory.Count}");
                }

                return string.Join(" | ", steps);
            }
            finally
            {
                foreach ((PlatformHotkeyConfiguration configuration, KeyModifiers was) in changed)
                {
                    configuration.WholeWordTextActionModifiers = was;
                }

                window.Close();
            }
        });

        Assert.AreEqual(
            style == KeyStyle.Mac
                ? "Left: consumed False, caret 9, page Board, history 0 | Right: consumed False, caret 15, page Board, history 0"
                : "Left: consumed True, caret 15, page Board, history 0 | Right: consumed True, caret 15, page Board, history 0",
            walk);
    }

    // Every shortcut a tooltip, a description or a screen-reader name in the
    // window names is in the window's own style and is one of its key
    // bindings, each page of the catalog visited in turn: "Board (Command-1)",
    // "Search the board (Command-F)" and "Opens the Deadlines page
    // (Command-4)." on a Mac, and no "Ctrl+" or "Alt+"; and no Mac name in the
    // PC's window. The tooth: a planted "Opens Reports (Command-7)." is
    // reported as unbound in the Mac's window.
    [TestMethod]
    [DataRow(KeyStyle.Pc)]
    [DataRow(KeyStyle.Mac)]
    public void TheWindowNamesOnlyTheKeysOfItsStyle(KeyStyle style)
    {
        using DiskLibrarySession session = OpenSession();
        string[] foreignWords = style == KeyStyle.Mac ? ["Ctrl+", "Alt+"] : ["Command-", "Option-", "Control-"];

        (List<string> problems, List<string> named, List<string> planted) = Headless.Run(() =>
        {
            var found = new List<string>();
            MainWindow window = ShowShell(App.CreateShell(session, PageCatalog.Standard, style));
            try
            {
                var shell = (ShellViewModel)window.DataContext!;
                var texts = new List<(string Where, string Text)>();
                foreach (PageCatalogRow row in PageCatalog.Standard.Rows)
                {
                    Go(shell, row.Key);
                    texts.AddRange(TextsOf(window));
                }

                foreach ((string where, string text) in texts.Distinct())
                {
                    if (foreignWords.FirstOrDefault(word => text.Contains(word, StringComparison.Ordinal)) is { } word)
                    {
                        found.Add($"{where} says {word} in the {style} style: \"{text}\"");
                    }
                }

                List<KeyGesture> bound = [.. window.KeyBindings.Select(binding => binding.Gesture!)];
                found.AddRange(UnboundNames(texts, bound, style));
                return (found, texts.SelectMany(text => NamedKeys(text.Text, style)).Distinct().ToList(),
                        UnboundNames([("a planted tooltip", "Opens Reports (Command-7).")], bound, KeyStyle.Mac));
            }
            finally
            {
                window.Close();
            }
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
        ShortcutNames names = ShortcutNames.For(style);
        foreach (string name in new[] { names.Page(1), names.Page(2), names.Page(4), names.Page(6), names.Search, names.Help })
        {
            CollectionAssert.Contains(named, name, $"The window's texts do not name {name}: the scan misses them.");
        }

        Assert.AreEqual(
            "a planted tooltip names Command-7: \"Opens Reports (Command-7).\"",
            string.Join(" | ", planted),
            "The planted unbound key is not reported (the tooth).");
    }

    // What a screen reader and the keyboard meet on the shown Board, in the
    // Mac's window, is the PC's, line for line and stop for stop, with the
    // Mac's names in place of the PC's ("Board (Command-1)", "Search the
    // board (Command-F)", "Opens the Deadlines page (Command-4)."). The PC's
    // is the checked-in tree (AccessibilityTreeTests, Expected
    // board-tree-example.txt), so this holds the Mac's to it too.
    [TestMethod]
    public void TheMacTreeIsThePcTreeWithTheMacNames()
    {
        using DiskLibrarySession session = OpenSession();

        (string pc, string mac, string picture) = Headless.Run(() =>
        {
            string Read(KeyStyle style, bool picture, out string file)
            {
                MainWindow window = ShowShell(App.CreateShell(session, PageCatalog.Standard, style), ThemeVariant.Light);
                try
                {
                    file = string.Empty;
                    if (picture)
                    {
                        Easing.WaitUntilSteady(window);
                        file = Pictures.Save(window, "mackeys-board-mac-light", TestContext);
                    }

                    return TreeOf(window);
                }
                finally
                {
                    window.Close();
                }
            }

            string pcTree = Read(KeyStyle.Pc, picture: false, out _);
            string macTree = Read(KeyStyle.Mac, picture: true, out string saved);
            return (pcTree, macTree, saved);
        });

        TestContext.WriteLine("Picture: " + picture);
        string expected = pc;
        int renamed = 0;
        foreach (ShellKey row in ShellKeys.Table.Where(row => row.GuideName != row.MacName).OrderByDescending(row => row.GuideName.Length))
        {
            renamed += Regex.Matches(expected, Regex.Escape(row.GuideName)).Count;
            expected = expected.Replace(row.GuideName, row.MacName, StringComparison.Ordinal);
        }

        Assert.IsGreaterThanOrEqualTo(9, renamed, "The PC's tree names fewer keys than the rail and the Board do: the comparison checks nothing.");
        Assert.DoesNotContain("Ctrl+", mac, "The Mac's tree names a Ctrl key.");
        if (expected != mac)
        {
            string[] want = expected.Split('\n');
            string[] got = mac.Split('\n');
            int line = 0;
            while (line < want.Length && line < got.Length && want[line] == got[line])
            {
                line++;
            }

            Assert.Fail($"The Mac's tree differs from the PC's with the Mac's names at line {line + 1}:\n" +
                $"  expected: {(line < want.Length ? want[line] : "(end)")}\n" +
                $"  found:    {(line < got.Length ? got[line] : "(end)")}");
        }
    }

    // The running system's style is the Mac's exactly on macOS (MC4b), and
    // its names are that style's: on the Mac runners this shows that a Mac
    // picks the Command keys, elsewhere that Windows and Linux keep Ctrl.
    [TestMethod]
    public void TheSystemsKeyStyleIsMacOnlyOnMacOS()
    {
        KeyStyle expected = OperatingSystem.IsMacOS() ? KeyStyle.Mac : KeyStyle.Pc;
        Assert.AreEqual(expected, KeyStyles.ForThisSystem());
        Assert.AreSame(ShortcutNames.For(expected), ShortcutNames.ForThisSystem());
        Assert.AreEqual(KeyStyle.Pc, ShortcutNames.Pc.Style);
        Assert.AreEqual(KeyStyle.Mac, ShortcutNames.Mac.Style);
    }

    // Back and Forward are consumed whatever history holds (Form1.vb:2582-2587
    // returns True): in each style, with the keyboard in the Board's search
    // box and history empty, the style's Back and Forward keys never reach the
    // box, so its caret and text stay, and the page and the notice stay.
    [TestMethod]
    [DataRow(KeyStyle.Pc)]
    [DataRow(KeyStyle.Mac)]
    public void BackWithNoHistoryIsConsumed(KeyStyle style)
    {
        using DiskLibrarySession session = OpenSession();

        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            MainWindow window = ShowShell(App.CreateShell(session, PageCatalog.Standard, style));
            try
            {
                var shell = (ShellViewModel)window.DataContext!;
                shell.Board.SearchText = "memory";
                Dispatcher.UIThread.RunJobs();
                string notice = shell.Notice;
                foreach (ShellKey row in new[] { ShellKeys.Table[8], ShellKeys.Table[9] })
                {
                    KeyGesture gesture = row.GesturesIn(style)[0];
                    var search = (TextBox)InTheSearchBox(window, 3);
                    bool handled = WindowKeyTests.HandledOnArrival(search, gesture.Key, () => Press(window, gesture));
                    if (!handled || search.CaretIndex != 3 || !string.IsNullOrEmpty(search.SelectedText))
                    {
                        found.Add($"{row.NameIn(style)}: consumed {handled}, caret {search.CaretIndex}, selected \"{search.SelectedText}\"");
                    }

                    if (!ReferenceEquals(shell.CurrentPage, shell.Board) || shell.Notice != notice || shell.Board.SearchText != "memory"
                        || shell.Navigator.BackHistory.Count + shell.Navigator.ForwardHistory.Count != 0)
                    {
                        found.Add($"{row.NameIn(style)} changed the page ({shell.Navigator.Current}), the notice (\"{shell.Notice}\"), the search or the history");
                    }
                }
            }
            finally
            {
                window.Close();
            }

            return found;
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // While a card's menu is open the style's keys do nothing (the window's
    // hold, MainWindow.BindKeys): page 2, page 4 on the number pad, Search,
    // Forward, Browser Forward and Help leave the Board shown, the notice as
    // it was and the keyboard out of the search box. The tooth: once the menu
    // is closed, the style's Forward key goes to Library, which history still
    // holds only if no key moved the page under the menu.
    [TestMethod]
    [DataRow(KeyStyle.Pc)]
    [DataRow(KeyStyle.Mac)]
    public void ShortcutsDoNotActWhileTheCardMenuIsOpen(KeyStyle style)
    {
        using DiskLibrarySession session = OpenSession();

        (List<string> problems, string afterClose) = Headless.Run(() =>
        {
            var found = new List<string>();
            MainWindow window = ShowShell(App.CreateShell(session, PageCatalog.Standard, style));
            try
            {
                var shell = (ShellViewModel)window.DataContext!;
                Go(shell, PageKey.Library);
                Assert.IsTrue(shell.Navigator.GoBackAsync().GetAwaiter().GetResult(), "Back did not return to the Board.");
                Dispatcher.UIThread.RunJobs();

                CardView card = window.GetVisualDescendants().OfType<CardView>().FirstOrDefault()
                    ?? throw new AssertFailedException("The Board shows no card.");
                Button more = card.FindControl<Button>("More") ?? throw new AssertFailedException("The card has no More button.");
                TextBox search = SearchBox(window);
                KeyGesture[] keys =
                [
                    ShellKeys.Table[1].GesturesIn(style)[0],
                    ShellKeys.Table[3].GesturesIn(style)[1],
                    ShellKeys.Table[6].GesturesIn(style)[0],
                    ShellKeys.Table[9].GesturesIn(style)[0],
                    ShellKeys.Table[11].GesturesIn(style)[0],
                    .. ShellKeys.Table[12].GesturesIn(style),
                ];
                foreach (KeyGesture gesture in keys)
                {
                    string notice = shell.Notice;
                    card.MoreMenu.ShowAt(more);
                    Dispatcher.UIThread.RunJobs();
                    if (!card.MoreMenu.IsOpen)
                    {
                        found.Add("The card's menu did not open");
                        continue;
                    }

                    Press(window, gesture);
                    if (!ReferenceEquals(shell.CurrentPage, shell.Board) || shell.Notice != notice || ReferenceEquals(Focused(window), search))
                    {
                        found.Add($"{Describe(gesture)} under the menu: the page shown {shell.Navigator.Current}, the notice \"{shell.Notice}\", the keyboard on {Focused(window)}");
                    }

                    card.MoreMenu.Hide();
                    Dispatcher.UIThread.RunJobs();
                    if (!ReferenceEquals(shell.CurrentPage, shell.Board))
                    {
                        Go(shell, PageKey.Board);
                    }
                }

                KeyGesture forward = ShellKeys.Table[9].GesturesIn(style)[0];
                _ = OnTheCheckedRailItem(window);
                Press(window, forward);
                return (found, shell.Navigator.Current?.Page.Name ?? "nothing");
            }
            finally
            {
                window.Close();
            }
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
        Assert.AreEqual(PageKey.Library.Name, afterClose, "Forward with the menu closed did not go to Library (the tooth).");
    }

    // No key binding a page or a view of the Mac's window declares takes a key
    // a Mac text box uses (the same list as NoMacShortcutTakesATextBoxKey),
    // each page of the catalog shown in turn. The tooth: a planted Command-C
    // binding on the Board's search box is reported.
    [TestMethod]
    public void NoPageBindingTakesATextBoxsMacKey()
    {
        using DiskLibrarySession session = OpenSession();
        HashSet<KeyGesture> textKeys = TextBoxMacKeys();

        (List<string> taken, List<string> planted) = Headless.Run(() =>
        {
            MainWindow window = ShowShell(App.CreateShell(session, PageCatalog.Standard, KeyStyle.Mac));
            try
            {
                var shell = (ShellViewModel)window.DataContext!;
                var found = new List<string>();
                foreach (PageCatalogRow row in PageCatalog.Standard.Rows)
                {
                    Go(shell, row.Key);
                    found.AddRange(TextKeyBindings(window, textKeys, row.Label));
                }

                Go(shell, PageKey.Board);
                TextBox search = SearchBox(window);
                var plant = new KeyBinding { Gesture = new KeyGesture(Key.C, KeyModifiers.Meta), Command = shell.GoBackCommand };
                search.KeyBindings.Add(plant);
                try
                {
                    return (found.Distinct().ToList(), TextKeyBindings(window, textKeys, "Board"));
                }
                finally
                {
                    search.KeyBindings.Remove(plant);
                }
            }
            finally
            {
                window.Close();
            }
        });

        Assert.IsEmpty(taken, string.Join(Environment.NewLine, taken));
        Assert.AreEqual("On Board, BoardSearch binds the text box's Meta+C", string.Join(" | ", planted), "The planted Command-C binding is not reported (the tooth).");
    }

    // Each key binding of the window or a control in it that takes a Mac
    // text box's key, with the page shown and where it is.
    private static List<string> TextKeyBindings(Window window, HashSet<KeyGesture> textKeys, string page) =>
        [.. window.GetVisualDescendants().OfType<Control>().Prepend(window)
            .SelectMany(control => control.KeyBindings
                .Where(binding => binding.Gesture is { } gesture && textKeys.Contains(gesture))
                .Select(binding => $"On {page}, {(AutomationProperties.GetAutomationId(control) is { Length: > 0 } id ? id : control.Name ?? control.GetType().Name)} binds the text box's {Describe(binding.Gesture!)}"))];

    private const string ExpectedWalk =
        "Page 2: Library | Page 4: Deadlines | Back: Library | Back: Board | Forward: Library | Forward: Deadlines | Forward: Deadlines | Back: Library | back history: Board | forward history: Deadlines";

    // Board, the style's page 2 and page 4 keys, then Back, Back, Forward,
    // Forward, Forward, Back with the keys given: the page shown after each,
    // then the two history stacks. The keyboard is in the Board's search box
    // whenever the Board shows, else on the checked rail item.
    private string Walk(KeyStyle style, KeyGesture back, KeyGesture forward)
    {
        using DiskLibrarySession session = OpenSession();
        return Headless.Run(() =>
        {
            MainWindow window = ShowShell(App.CreateShell(session, PageCatalog.Standard, style));
            try
            {
                var shell = (ShellViewModel)window.DataContext!;
                var steps = new List<string>();
                void Step(string name, KeyGesture gesture)
                {
                    Control at = ReferenceEquals(shell.CurrentPage, shell.Board) ? InTheSearchBox(window, 1) : OnTheCheckedRailItem(window);
                    bool handled = WindowKeyTests.HandledOnArrival(at, gesture.Key, () => Press(window, gesture));
                    steps.Add($"{name}: {shell.Navigator.Current?.Page.Name}" + (handled ? string.Empty : " (not consumed)"));
                }

                Step("Page 2", ShellKeys.Table[1].GesturesIn(style)[0]);
                Step("Page 4", ShellKeys.Table[3].GesturesIn(style)[0]);
                Step("Back", back);
                Step("Back", back);
                Step("Forward", forward);
                Step("Forward", forward);
                Step("Forward", forward);
                Step("Back", back);
                steps.Add("back history: " + string.Join(", ", shell.Navigator.BackHistory.Select(entry => entry.Page.Name)));
                steps.Add("forward history: " + string.Join(", ", shell.Navigator.ForwardHistory.Select(entry => entry.Page.Name)));
                return string.Join(" | ", steps);
            }
            finally
            {
                window.Close();
            }
        });
    }

    // Each row's keys in a style: "name: key, key".
    private static string KeysOf(KeyStyle style) =>
        string.Join(" | ", ShellKeys.Table.Select(row => row.NameIn(style) + ": " + string.Join(", ", row.GesturesIn(style).Select(Describe))));

    // A key of the wrong style in a row: Command in the PC's, Control or
    // Option in the Mac's.
    private static List<string> StyleFaults(IEnumerable<ShellKey> rows)
    {
        var found = new List<string>();
        foreach (ShellKey row in rows)
        {
            found.AddRange(row.Gestures.Where(gesture => gesture.KeyModifiers.HasFlag(KeyModifiers.Meta))
                .Select(gesture => $"{row.GuideName} binds {Describe(gesture)} in the PC style"));
            found.AddRange(row.MacGestures.Where(gesture => (gesture.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt)) != 0)
                .Select(gesture => $"{row.MacName} binds {Describe(gesture)} in the Mac style"));
        }

        return found;
    }

    private static List<string> TakenTextKeys(IEnumerable<ShellKey> rows, HashSet<KeyGesture> textKeys) =>
        [.. rows.SelectMany(row => row.MacGestures.Where(textKeys.Contains).Select(gesture => $"{row.MacName} takes the text box's {Describe(gesture)}"))];

    // The keys a Mac text box uses, with and without Shift.
    private static HashSet<KeyGesture> TextBoxMacKeys()
    {
        var keys = new HashSet<KeyGesture>();
        void Add(KeyModifiers modifiers, params Key[] list)
        {
            foreach (Key key in list)
            {
                keys.Add(new KeyGesture(key, modifiers));
                keys.Add(new KeyGesture(key, modifiers | KeyModifiers.Shift));
            }
        }

        Add(KeyModifiers.Meta, Key.C, Key.X, Key.V, Key.Z, Key.Y, Key.A, Key.Left, Key.Right, Key.Up, Key.Down, Key.Home, Key.End, Key.Back);
        Add(KeyModifiers.Alt, Key.Left, Key.Right, Key.Up, Key.Down, Key.Back, Key.Delete);
        return keys;
    }

    // A gesture as "Control+D1", "Shift+Meta+/".
    private static string Describe(KeyGesture gesture)
    {
        var parts = new List<string>();
        foreach ((KeyModifiers modifier, string name) in new[] { (KeyModifiers.Control, "Control"), (KeyModifiers.Alt, "Alt"), (KeyModifiers.Shift, "Shift"), (KeyModifiers.Meta, "Meta") })
        {
            if (gesture.KeyModifiers.HasFlag(modifier))
            {
                parts.Add(name);
            }
        }

        parts.Add(gesture.Key switch
        {
            Key.OemOpenBrackets => "[",
            Key.OemCloseBrackets => "]",
            Key.OemQuestion => "/",
            Key key => key.ToString(),
        });
        return string.Join("+", parts);
    }

    // A PC name as the User Guide writes it ("Ctrl+1", "Browser Back").
    private static KeyGesture ParsePc(string name)
    {
        (Key key, RawInputModifiers modifiers) = Keyboard.Parse(name);
        return new KeyGesture(key, ToKeyModifiers(modifiers));
    }

    // A Mac name in Apple's spelling: modifiers joined by "-" before one key
    // ("Command-1", "Command-[", "Shift-Command-/"), "Command-?" for
    // Shift-Command-/, or a key alone ("F1", "Browser Back"). A "+" between
    // names (the PC's spelling) is not a Mac name.
    private static KeyGesture ParseMac(string name)
    {
        if (name.Contains('+', StringComparison.Ordinal))
        {
            throw new ArgumentException($"\"{name}\" is not in Apple's spelling.", nameof(name));
        }

        if (name is "Browser Back" or "Browser Forward")
        {
            return new KeyGesture(name == "Browser Back" ? Key.BrowserBack : Key.BrowserForward);
        }

        string[] parts = name.Split('-');
        KeyModifiers modifiers = KeyModifiers.None;
        foreach (string part in parts[..^1])
        {
            modifiers |= part switch
            {
                "Command" => KeyModifiers.Meta,
                "Option" => KeyModifiers.Alt,
                "Control" => KeyModifiers.Control,
                "Shift" => KeyModifiers.Shift,
                _ => throw new ArgumentException($"\"{part}\" in \"{name}\" is not a Mac modifier.", nameof(name)),
            };
        }

        string last = parts[^1];
        Key key;
        switch (last)
        {
            case "[":
                key = Key.OemOpenBrackets;
                break;
            case "]":
                key = Key.OemCloseBrackets;
                break;
            case "/":
                key = Key.OemQuestion;
                break;
            case "?":
                key = Key.OemQuestion;
                modifiers |= KeyModifiers.Shift;
                break;
            case "Left" or "Right" or "Up" or "Down":
                key = Enum.Parse<Key>(last);
                break;
            default:
                (key, RawInputModifiers raw) = Keyboard.Parse(last);
                if (raw != RawInputModifiers.None)
                {
                    throw new ArgumentException($"\"{name}\" is not a Mac name.", nameof(name));
                }

                break;
        }

        return new KeyGesture(key, modifiers);
    }

    // The shortcut names in a text, in a style's spelling: "Ctrl+2",
    // "Alt+Left", "F1" and the Browser keys in the PC's; "Command-2",
    // "Command-[", "Shift-Command-/", "F1" and the Browser keys in the Mac's.
    private static List<string> NamedKeys(string text, KeyStyle style) =>
        [.. (style == KeyStyle.Mac ? MacNamePattern() : PcNamePattern()).Matches(text).Select(match => match.Value)];

    // Each named shortcut no binding has, with where it was and its text.
    private static List<string> UnboundNames(IEnumerable<(string Where, string Text)> texts, IReadOnlyList<KeyGesture> bound, KeyStyle style)
    {
        var found = new List<string>();
        foreach ((string where, string text) in texts)
        {
            foreach (string name in NamedKeys(text, style))
            {
                KeyGesture gesture;
                try
                {
                    gesture = style == KeyStyle.Mac ? ParseMac(name) : ParsePc(name);
                }
                catch (ArgumentException e)
                {
                    found.Add($"{where} names {name}, which is not a key name: {e.Message}");
                    continue;
                }

                if (!bound.Contains(gesture))
                {
                    found.Add($"{where} names {name}: \"{text}\"");
                }
            }
        }

        return [.. found.Distinct()];
    }

    [GeneratedRegex(@"(?<![\w+])(?:(?:(?:Ctrl|Alt|Shift)\+)+(?:Browser Back|Browser Forward|[A-Za-z0-9]+)|F(?:1[0-2]|[1-9])\b|Browser Back|Browser Forward)", RegexOptions.CultureInvariant)]
    private static partial Regex PcNamePattern();

    [GeneratedRegex(@"(?<![\w-])(?:(?:(?:Shift|Control|Option|Command)-)+(?:Left|Right|Up|Down|[A-Z0-9\[\]/?])|F(?:1[0-2]|[1-9])\b|Browser Back|Browser Forward)", RegexOptions.CultureInvariant)]
    private static partial Regex MacNamePattern();

    private static KeyModifiers ToKeyModifiers(RawInputModifiers modifiers) =>
        (modifiers.HasFlag(RawInputModifiers.Control) ? KeyModifiers.Control : KeyModifiers.None)
        | (modifiers.HasFlag(RawInputModifiers.Alt) ? KeyModifiers.Alt : KeyModifiers.None)
        | (modifiers.HasFlag(RawInputModifiers.Shift) ? KeyModifiers.Shift : KeyModifiers.None)
        | (modifiers.HasFlag(RawInputModifiers.Meta) ? KeyModifiers.Meta : KeyModifiers.None);

    private static RawInputModifiers ToRaw(KeyModifiers modifiers) =>
        (modifiers.HasFlag(KeyModifiers.Control) ? RawInputModifiers.Control : RawInputModifiers.None)
        | (modifiers.HasFlag(KeyModifiers.Alt) ? RawInputModifiers.Alt : RawInputModifiers.None)
        | (modifiers.HasFlag(KeyModifiers.Shift) ? RawInputModifiers.Shift : RawInputModifiers.None)
        | (modifiers.HasFlag(KeyModifiers.Meta) ? RawInputModifiers.Meta : RawInputModifiers.None);

    // A gesture pressed as a keyboard sends it, with its physical key; the
    // Command key arrives as Meta, as Avalonia reports it on a Mac. The
    // bracket keys, which the shared helper has no physical key for, are
    // sent here.
    private static void Press(Window window, KeyGesture gesture)
    {
        RawInputModifiers modifiers = ToRaw(gesture.KeyModifiers);
        PhysicalKey? bracket = gesture.Key switch
        {
            Key.OemOpenBrackets => PhysicalKey.BracketLeft,
            Key.OemCloseBrackets => PhysicalKey.BracketRight,
            _ => null,
        };
        if (bracket is { } physical)
        {
            window.KeyPress(gesture.Key, modifiers, physical, null);
            window.KeyRelease(gesture.Key, modifiers, physical, null);
            Dispatcher.UIThread.RunJobs();
        }
        else
        {
            Keyboard.Press(window, gesture.Key, modifiers);
        }
    }

    // The window over a shell whose library is loaded already, as the
    // Board's tests make it.
    private static MainWindow ShowShell(ShellViewModel shell, ThemeVariant? variant = null)
    {
        shell.Board.Render();
        var window = new MainWindow { DataContext = shell, MinWidth = 0, MinHeight = 0, Width = 1280, Height = 800 };
        if (variant is not null)
        {
            window.RequestedThemeVariant = variant;
        }

        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static void Go(ShellViewModel shell, PageKey key)
    {
        Task<bool> go = shell.Navigator.GoAsync(new PageRequest(key));
        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(go.IsCompletedSuccessfully && go.Result, $"The navigator did not show {key.Name}.");
    }

    private static TextBox SearchBox(Window window) =>
        window.FindControl<BoardView>("BoardView")?.FindControl<TextBox>("SearchBox") ?? throw new AssertFailedException("The window has no Board search box.");

    // The keyboard in the Board's search box, its caret where given and
    // nothing selected.
    private static Control InTheSearchBox(Window window, int caret)
    {
        TextBox search = SearchBox(window);
        search.Focus(NavigationMethod.Pointer);
        search.ClearSelection();
        search.CaretIndex = Math.Min(caret, search.Text?.Length ?? 0);
        Dispatcher.UIThread.RunJobs();
        Assert.AreSame(search, Focused(window), "The search box did not take the keyboard.");
        return search;
    }

    // The keyboard on the rail item of the page shown.
    private static Control OnTheCheckedRailItem(Window window)
    {
        RadioButton item = RailPages(window).Single(radio => radio.IsChecked == true);
        item.Focus(NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();
        Assert.AreSame(item, Focused(window), $"The rail item {AutomationProperties.GetName(item)} did not take the keyboard.");
        return item;
    }

    private static object? Focused(Window window) => window.FocusManager?.GetFocusedElement();

    private static string CheckedItems(Window window) =>
        string.Join(", ", RailPages(window).Where(radio => radio.IsChecked == true).Select(AutomationProperties.GetName));

    private static IReadOnlyList<RadioButton> RailPages(Window window) =>
        (window.FindControl<ItemsControl>("RailPages") ?? throw new AssertFailedException("The window has no rail pages."))
            .GetVisualDescendants().OfType<RadioButton>().ToList();

    // Every tooltip, description and screen-reader name in the window, shown
    // or hidden, with the control's automation id or type.
    private static IEnumerable<(string Where, string Text)> TextsOf(Window window)
    {
        foreach (Control control in window.GetVisualDescendants().OfType<Control>().Prepend(window))
        {
            string where = AutomationProperties.GetAutomationId(control) is { Length: > 0 } id ? id : control.GetType().Name;
            if (ToolTip.GetTip(control) is string tip && tip.Length > 0)
            {
                yield return (where + "'s tooltip", tip);
            }

            if (AutomationProperties.GetHelpText(control) is { Length: > 0 } help)
            {
                yield return (where + "'s description", help);
            }

            if (AutomationProperties.GetName(control) is { Length: > 0 } name)
            {
                yield return (where + "'s name", name);
            }
        }
    }

    // The window's automation tree as a screen reader walks it (control type,
    // name, help text, automation id, one line each), then its Tab order.
    private static string TreeOf(MainWindow window)
    {
        var text = new StringBuilder();
        void Visit(AutomationPeer peer, int depth)
        {
            text.Append(new string(' ', depth * 2))
                .Append(peer.GetAutomationControlType())
                .Append(" | name=\"").Append(peer.GetName()).Append('"')
                .Append(" | help=\"").Append(peer.GetHelpText()).Append('"')
                .Append(" | id=\"").Append(peer.GetAutomationId()).Append('"')
                .Append('\n');
            foreach (AutomationPeer child in peer.GetChildren())
            {
                Visit(child, depth + 1);
            }
        }

        Visit(ControlAutomationPeer.CreatePeerForElement(window), 0);
        text.Append("# tab order\n");
        IReadOnlyList<Control> stops = FocusWalk.Tab(window, 120);
        for (int index = 0; index < stops.Count; index++)
        {
            AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(stops[index]);
            text.Append(CultureInfo.InvariantCulture, $"{index + 1} | {stops[index].GetType().Name} | name=\"{peer.GetName()}\" | id=\"{peer.GetAutomationId()}\"\n");
        }

        return text.ToString();
    }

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

    // A page that saves, standing for the manuscript page in the save row.
    // It has no view, so the host shows nothing for it.
    private sealed class SavingPage : IPage, ISavingPage
    {
        private bool _canSave;

        public event EventHandler? CanSaveChanged;

        public string Title => PageKey.Library.Name;

        public bool CanSave
        {
            get => _canSave;
            set
            {
                if (_canSave != value)
                {
                    _canSave = value;
                    CanSaveChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public int Saves { get; private set; }

        public Task SaveAsync()
        {
            Saves++;
            return Task.CompletedTask;
        }
    }
}
