using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Keys;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Keys;

// Shortcut names from one table (macOS design MC4a): the table writes
// today's names on Windows and Linux, letter for letter; the shell, the rail,
// the Board and every page take their names from it; and no view or view
// model writes one itself. Binding the Command keys on the Mac is MC4b's.
[TestClass]
public sealed class KeyNameTests
{
    public TestContext TestContext { get; set; } = null!;

    // No view or view model of the two interface projects writes "Ctrl+",
    // "Alt+", "Command-", "Option-" or "Control-" in a string or a markup
    // value of its own (KeyNameScan): each asks ShortcutNames. A key name
    // fails here by file, line and literal. The scan must have read both
    // projects' code and the app's markup, and each exempt file must still
    // exist and still write a key name.
    [TestMethod]
    public void NoViewOrViewModelWritesAKeyName()
    {
        IReadOnlyList<(string Path, string Text)> files = KeyNameScan.InterfaceFiles();
        (List<string> findings, Dictionary<string, int> exempt) = KeyNameScan.Scan(files);
        TestContext.WriteLine($"Scanned {files.Count} files. Exempt: " +
            string.Join("; ", KeyNameScan.ExemptFiles.Select(file => $"{file.Key} ({exempt.GetValueOrDefault(file.Key)} names), {file.Value}")));

        foreach (string path in new[] { "PaperRoute.ViewModels/ShellViewModel.cs", "PaperRoute.Desktop/BoardView.axaml", "PaperRoute.Desktop/App.axaml.cs" })
        {
            Assert.IsTrue(files.Any(file => file.Path == path), $"The scan did not read {path}.");
        }

        foreach (string path in KeyNameScan.ExemptFiles.Keys)
        {
            Assert.IsTrue(files.Any(file => file.Path == path), $"The exemption names {path}, which the projects no longer have.");
            Assert.IsGreaterThan(0, exempt.GetValueOrDefault(path), $"The exemption of {path} exempts nothing: the file writes no key name, so the exemption is stale; remove it.");
        }

        Assert.IsEmpty(findings, "Views or view models write a key name; take it from ShortcutNames (the shell's, ShellServices.ShortcutNames):" + Environment.NewLine + string.Join(Environment.NewLine, findings));
    }

    // The scan's teeth. A key name in a string is found, in each of C#'s
    // string forms and inside an interpolation's hole, and in a markup
    // attribute or text; the same words in a comment of either kind, a
    // string's "//", a character literal and a markup comment are not. The
    // real BoardView.axaml with its search box's name written back as it
    // was before MC4a is found once.
    [TestMethod]
    public void TheKeyNameScanFindsANamePutBackAndSkipsAComment()
    {
        string code = string.Join('\n',
            "// Ctrl+F does this.",
            "/* Alt+Left does that,",
            "   Command-S too. */",
            "var a = \"Search (Ctrl+F)\";",
            "var b = $\"Open {name} (Command-{digit})\";",
            "var c = @\"Option-x \"\"quoted\"\"\";",
            "var d = '\"'; var e = \"a // Ctrl+S in a string\";",
            "var f = $\"{(flag ? \"Control-F\" : \"none\")} done\";",
            "var g = \"\"\"raw Ctrl+R\"\"\";",
            "var h = \"Ctrl\"; // Ctrl+H after code",
            "var i = \"Ctrl+\" + digit;");
        string markup = string.Join('\n',
            "<StackPanel>",
            "  <!-- ToolTip.Tip=\"Search (Ctrl+F)\" in a comment -->",
            "  <TextBlock ToolTip.Tip=\"Open Deadlines (Ctrl+4)\" />",
            "  <TextBlock>Press Alt+Left</TextBlock>",
            "  <TextBlock Text=\"{Binding SearchName}\" />",
            "</StackPanel>");

        (List<string> findings, _) = KeyNameScan.Scan([("PaperRoute.ViewModels/Teeth.cs", code), ("PaperRoute.Desktop/Teeth.axaml", markup)]);

        CollectionAssert.AreEqual(
            new[]
            {
                "PaperRoute.ViewModels/Teeth.cs:4: \"Search (Ctrl+F)\"",
                "PaperRoute.ViewModels/Teeth.cs:5: \"Open {…} (Command-{…})\"",
                "PaperRoute.ViewModels/Teeth.cs:6: \"Option-x \"quoted\"\"",
                "PaperRoute.ViewModels/Teeth.cs:7: \"a // Ctrl+S in a string\"",
                "PaperRoute.ViewModels/Teeth.cs:8: \"Control-F\"",
                "PaperRoute.ViewModels/Teeth.cs:9: \"raw Ctrl+R\"",
                "PaperRoute.ViewModels/Teeth.cs:11: \"Ctrl+\"",
                "PaperRoute.Desktop/Teeth.axaml:3: \"Open Deadlines (Ctrl+4)\"",
                "PaperRoute.Desktop/Teeth.axaml:4: \"Press Alt+Left\"",
            },
            findings,
            "Found:" + Environment.NewLine + string.Join(Environment.NewLine, findings));

        (string path, string board) = KeyNameScan.InterfaceFiles().Single(file => file.Path == "PaperRoute.Desktop/BoardView.axaml");
        const string Bound = "AutomationProperties.Name=\"{Binding SearchName}\"";
        Assert.AreEqual(2, board.Split(Bound).Length, $"{path} must name its search box through SearchName exactly once.");
        (List<string> putBack, _) = KeyNameScan.Scan([(path, board.Replace(Bound, "AutomationProperties.Name=\"Search the board (Ctrl+F)\"", StringComparison.Ordinal))]);
        Assert.HasCount(1, putBack, "BoardView.axaml with its search box's name written back: " + string.Join("; ", putBack));
        StringAssert.EndsWith(putBack[0], ": \"Search the board (Ctrl+F)\"");
    }

    // The PC's names are today's strings (Form1.Shell.vb:249, 293; the User
    // Guide's table), and the Mac's are Apple's spelling (MC4b's table).
    [TestMethod]
    public void ThePcNamesAreTodaysStrings()
    {
        static string Names(ShortcutNames names) => string.Join(" | ",
            Enumerable.Range(1, 6).Select(names.Page).Concat([names.Search, names.Save, names.Back, names.Forward, names.Help]));

        Assert.AreEqual("Ctrl+1 | Ctrl+2 | Ctrl+3 | Ctrl+4 | Ctrl+5 | Ctrl+6 | Ctrl+F | Ctrl+S | Alt+Left | Alt+Right | F1", Names(ShortcutNames.Pc));
        Assert.AreEqual("Command-1 | Command-2 | Command-3 | Command-4 | Command-5 | Command-6 | Command-F | Command-S | Command-[ | Command-] | F1", Names(ShortcutNames.Mac));
        Assert.AreEqual(KeyStyle.Pc, ShortcutNames.Pc.Style);
        Assert.AreEqual(KeyStyle.Mac, ShortcutNames.Mac.Style);
        Assert.AreSame(ShortcutNames.Pc, ShortcutNames.For(KeyStyle.Pc));
        Assert.AreSame(ShortcutNames.Mac, ShortcutNames.For(KeyStyle.Mac));
    }

    // The running system's style is the Mac's exactly on macOS: on the Mac
    // runners this shows a Mac picks the Mac's names.
    [TestMethod]
    public void TheSystemsKeyStyleIsMacOnlyOnMacOS()
    {
        KeyStyle expected = OperatingSystem.IsMacOS() ? KeyStyle.Mac : KeyStyle.Pc;
        TestContext.WriteLine($"This system's key style: {KeyStyles.ForThisSystem()}");
        Assert.AreEqual(expected, KeyStyles.ForThisSystem());
        Assert.AreEqual(expected, ShortcutNames.ForThisSystem().Style);
    }

    // What a screen reader hears after a rail item's name (its help text, or
    // its tooltip when it has none, as the accessibility tree reads it) names
    // the item's key in the shell's style, with a count or without one, and
    // keeps today's "N due" (RailItems.vb:265) after it. A Mac once heard
    // only "2 due" on Deadlines.
    [TestMethod]
    [DataRow("Pc")]
    [DataRow("Mac")]
    public void EveryRailItemsHelpNamesItsKey(string style)
    {
        ShortcutNames names = style == "Mac" ? ShortcutNames.Mac : ShortcutNames.Pc;
        var session = new MemorySession([], Papers.Today);
        var board = new BoardViewModel(session, new ManualDebouncer(), new QueuedUiDispatcher());
        var shell = new ShellViewModel(session, board, PageCatalog.Standard, new QueuedUiDispatcher(), new ManualDebouncer(), names);
        List<RailItemViewModel> items = [.. shell.RailPages.Concat(shell.RailCommands)];
        Assert.AreEqual(7, items.Count(item => item.Shortcut is not null), "The rail's six pages and Help have keys.");

        var found = new List<string>();
        foreach (RailItemViewModel item in items)
        {
            foreach (int count in new[] { 0, 2 })
            {
                item.Count = count;
                string heard = item.HelpText.Length > 0 ? item.HelpText : item.ToolTip;
                if (item.Shortcut is { } key && !heard.Contains(key, StringComparison.Ordinal))
                {
                    found.Add($"{item.Label} with {count}: \"{heard}\" does not name {key}");
                }

                if (count > 0 && !heard.EndsWith(", 2 due", StringComparison.Ordinal))
                {
                    found.Add($"{item.Label} with {count}: \"{heard}\" does not end with today's \"2 due\"");
                }
            }
        }

        shell.DeadlinesItem.Count = 2;
        Assert.AreEqual("Deadlines (" + names.Page(4) + "), 2 due", shell.DeadlinesItem.HelpText);
        Assert.IsEmpty(found, string.Join(Environment.NewLine, found));
    }

    // The Online button's tooltip names no key: today's state and what a
    // press does (Form1.Online.vb:56-72; #420, build 5, RAILLOOK).
    private const string OnlineToolTip =
        "Online: PaperRoute goes online for the features listed in Online services. Choose to work offline or review Online services.";

    // The shell shows the PC's names unless it is given others, on every
    // system (the Command keys are bound with MC4b), and hands the same to
    // the rail, the Board and every page (ShellServices.ShortcutNames): with
    // the Mac's given, the rail says "Library (Command-2)" and the Board
    // "Search the board (Command-F)".
    [TestMethod]
    public void TheShellGivesItsNamesToTheRailTheBoardAndThePages()
    {
        static (string Rail, string Board, ShortcutNames Pages) Shown(ShortcutNames? names)
        {
            var session = new MemorySession([], Papers.Today);
            var board = new BoardViewModel(session, new ManualDebouncer(), new QueuedUiDispatcher());
            var shell = new ShellViewModel(session, board, PageCatalog.Standard, new QueuedUiDispatcher(), new ManualDebouncer(), names);
            string rail = string.Join(" | ", shell.RailPages.Concat(shell.RailCommands).Select(item => item.ToolTip));
            return (rail, shell.Board.SearchName + " | " + shell.Board.ViewDeadlinesToolTip + " | " + shell.Board.ViewDeadlinesHelp,
                    ((Navigator)shell.Navigator).Services.ShortcutNames);
        }

        (string rail, string boardTexts, ShortcutNames pages) = Shown(null);
        Assert.AreEqual("Board (Ctrl+1) | Library (Ctrl+2) | Journals (Ctrl+3) | Deadlines (Ctrl+4) | Insights (Ctrl+5) | Import & Export (Ctrl+6) | " + OnlineToolTip + " | Settings | User Guide (F1)", rail);
        Assert.AreEqual("Search the board (Ctrl+F) | Open Deadlines (Ctrl+4) | Opens the Deadlines page (Ctrl+4).", boardTexts);
        Assert.AreSame(ShortcutNames.Pc, pages, "The pages are not given the shell's names.");

        (rail, boardTexts, pages) = Shown(ShortcutNames.Mac);
        Assert.AreEqual("Board (Command-1) | Library (Command-2) | Journals (Command-3) | Deadlines (Command-4) | Insights (Command-5) | Import & Export (Command-6) | " + OnlineToolTip + " | Settings | User Guide (F1)", rail);
        Assert.AreEqual("Search the board (Command-F) | Open Deadlines (Command-4) | Opens the Deadlines page (Command-4).", boardTexts);
        Assert.AreSame(ShortcutNames.Mac, pages, "The pages are not given the shell's names.");
    }
}
