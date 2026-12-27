using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Help;
using PaperRoute.Desktop.Insights;
using PaperRoute.Desktop.Library;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Insights;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Help;
using PaperRoute.ViewModels.Insights;
using PaperRoute.ViewModels.Keys;
using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shell;

// The Edit menu of a Mac's menu bar (#439, build 24, MACMENU): Undo, Redo,
// Cut, Copy, Paste and Select All act on the text box that has the keyboard,
// through the methods the box's own keys call, and are greyed where the box
// cannot do them; text that can only be read has Copy and Select All; away
// from text all six are greyed, and the key is the control's. Headless, in
// the real window: an item is chosen by running its command, as macOS does.
[TestClass]
public sealed class MacMenuEditTests : StorageCheckedTests
{
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(10);

    // The six items in the Board's search box: what can be chosen follows
    // the box as it is typed in and as its selection changes, with no move
    // of the keyboard; each item does to the box what its key does.
    [TestMethod]
    public void TheEditItemsWorkOnTheTextBoxThatHasTheKeyboard()
    {
        var session = new MemorySession([Papers.Paper("Only paper")], Papers.Today);
        List<string> steps = Headless.Run(() =>
        {
            var said = new List<string>();
            MainWindow window = ShowMac(session);
            try
            {
                MacMenuBar bar = window.MenuBar!;
                TextBox box = SearchBox(window);
                SetClipboard(window, "before");
                said.Add("The keyboard on the rail: " + Edit(bar));

                box.Focus(NavigationMethod.Pointer);
                Dispatcher.UIThread.RunJobs();
                Assert.AreSame(box, window.FocusManager?.GetFocusedElement(), "The search box did not take the keyboard.");
                said.Add("In the empty box: " + Edit(bar));
                Keyboard.Type(window, "memory");
                said.Add($"Typed \"{box.Text}\": {Edit(bar)}");
                box.SelectAll();
                said.Add("Selected by the box itself: " + Edit(bar));
                box.ClearSelection();
                said.Add("The selection dropped: " + Edit(bar));

                Choose(bar, MenuWords.SelectAll);
                said.Add($"Select All: \"{box.SelectedText}\" selected");
                Choose(bar, MenuWords.Copy);
                BoardWindow.WaitFor(() => Clipboard(window) == "memory", s_limit);
                said.Add($"Copy: \"{box.Text}\" in the box, \"{Clipboard(window)}\" on the clipboard");
                SetClipboard(window, "other");
                Choose(bar, MenuWords.Cut);
                BoardWindow.WaitFor(() => string.IsNullOrEmpty(box.Text), s_limit);
                said.Add($"Cut: \"{box.Text}\" in the box, \"{Clipboard(window)}\" on the clipboard");
                Choose(bar, MenuWords.Undo);
                said.Add($"Undo: \"{box.Text}\" in the box");
                Choose(bar, MenuWords.Redo);
                said.Add($"Redo: \"{box.Text}\" in the box");
                Choose(bar, MenuWords.Paste);
                BoardWindow.WaitFor(() => box.Text == "memory", s_limit);
                said.Add($"Paste: \"{box.Text}\" in the box");
            }
            finally
            {
                window.Close();
            }

            return said;
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "The keyboard on the rail: ",
                "In the empty box: Paste",
                "Typed \"memory\": Undo, Paste, Select All",
                "Selected by the box itself: Undo, Cut, Copy, Paste, Select All",
                "The selection dropped: Undo, Paste, Select All",
                "Select All: \"memory\" selected",
                "Copy: \"memory\" in the box, \"memory\" on the clipboard",
                "Cut: \"\" in the box, \"memory\" on the clipboard",
                "Undo: \"memory\" in the box",
                "Redo: \"\" in the box",
                "Paste: \"memory\" in the box",
            },
            steps,
            string.Join(Environment.NewLine, steps));
    }

    // The items follow the keyboard to another box (Help's search), and in
    // the guide's text, which can be read and not changed, Select All and
    // Copy work: Copy there is Help's own copy key, the guide's words, and
    // with nothing selected the whole topic.
    [TestMethod]
    public void TheEditItemsFollowTheKeyboardIntoHelp()
    {
        var session = new MemorySession([Papers.Paper("Only paper")], Papers.Today);
        List<string> steps = Headless.Run(() =>
        {
            var said = new List<string>();
            MainWindow window = ShowMac(session);
            try
            {
                var shell = (ShellViewModel)window.DataContext!;
                MacMenuBar bar = window.MenuBar!;
                TextBox search = SearchBox(window);
                search.Focus(NavigationMethod.Pointer);
                Dispatcher.UIThread.RunJobs();
                Keyboard.Type(window, "board");

                shell.Help.Open(HelpPlaces.Keyboard);
                Dispatcher.UIThread.RunJobs();
                HelpPanelView help = window.HelpView ?? throw new AssertFailedException("Help did not open.");
                TextBox find = help.FindControl<TextBox>("HelpFindBox") ?? throw new AssertFailedException("Help has no search box.");
                find.Focus(NavigationMethod.Pointer);
                Dispatcher.UIThread.RunJobs();
                Assert.AreSame(find, window.FocusManager?.GetFocusedElement(), "Help's search box did not take the keyboard.");
                Keyboard.Type(window, "key");
                Choose(bar, MenuWords.SelectAll);
                said.Add($"Select All in Help's search box: \"{find.SelectedText}\" there, \"{search.SelectedText}\" in the Board's");

                ScrollViewer reading = help.FindControl<ScrollViewer>("HelpReading") ?? throw new AssertFailedException("Help has no topic to read.");
                reading.Focus(NavigationMethod.Tab);
                Dispatcher.UIThread.RunJobs();
                Assert.AreSame(reading, window.FocusManager?.GetFocusedElement(), "The topic did not take the keyboard.");
                said.Add("In the topic: " + Edit(bar));
                SetClipboard(window, "other");
                Choose(bar, MenuWords.Copy);
                BoardWindow.WaitFor(() => Clipboard(window) != "other", s_limit);
                said.Add($"Copy there: the whole topic {Clipboard(window) == shell.Help.Topic!.PlainText()}");

                GuideTextBlock text = help.GetVisualDescendants().OfType<GuideTextBlock>().First(block => block.GuideText.Text.Length > 20);
                text.Focus();
                Dispatcher.UIThread.RunJobs();
                Assert.AreSame(text, window.FocusManager?.GetFocusedElement(), "The guide's paragraph did not take the keyboard.");
                said.Add("In the guide's text: " + Edit(bar));
                Choose(bar, MenuWords.SelectAll);
                said.Add($"Select All there: the whole paragraph {text.SelectedText == text.GuideText.Text}, then {Edit(bar)}");
                SetClipboard(window, "other");
                Choose(bar, MenuWords.Copy);
                BoardWindow.WaitFor(() => Clipboard(window) != "other", s_limit);
                said.Add($"Copy there: the paragraph's words {Clipboard(window) == text.SelectedGuideText()}");
            }
            finally
            {
                window.Close();
            }

            return said;
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "Select All in Help's search box: \"key\" there, \"\" in the Board's",
                "In the topic: Copy",
                "Copy there: the whole topic True",
                "In the guide's text: Copy, Select All",
                "Select All there: the whole paragraph True, then Copy, Select All",
                "Copy there: the paragraph's words True",
            },
            steps,
            string.Join(Environment.NewLine, steps));
    }

    // What the six items can do, asked of the control itself: nothing away
    // from text, nothing in a box that is turned off, and in a box that can
    // only be read no change.
    [TestMethod]
    public void OnlyTextTakesTheEditItems()
    {
        List<string> rows = Headless.Run(() =>
        {
            var button = new Button { Content = "A button" };
            var off = new TextBox { Text = "words", IsEnabled = false };
            var read = new TextBox { Text = "words", IsReadOnly = true };
            var window = new Window { Content = new StackPanel { Children = { button, off, read } } };
            window.Show();
            try
            {
                read.Focus();
                read.SelectAll();
                Dispatcher.UIThread.RunJobs();
                EditAction[] all = Enum.GetValues<EditAction>();
                string Can(IInputElement? at) => string.Join(", ", all.Where(action => TextEditing.Can(at, action)));
                return new List<string>
                {
                    "Nothing has the keyboard: " + Can(null),
                    "A button: " + Can(button),
                    "A box turned off: " + Can(off),
                    "A box to read, all selected: " + Can(read),
                };
            }
            finally
            {
                window.Close();
            }
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "Nothing has the keyboard: ",
                "A button: ",
                "A box turned off: ",
                "A box to read, all selected: Copy, SelectAll",
            },
            rows,
            string.Join(Environment.NewLine, rows));
    }

    // Copy with the keyboard on a row of the Library's table copies that row
    // (#435, build 20, SMALLGAPS): the table binds the Mac's copy key, which
    // the item runs in its place, as for any page's own key.
    [TestMethod]
    public void CopyOnALibraryRowCopiesTheRow()
    {
        var session = new MemorySession([Papers.Paper("First paper"), Papers.Paper("Second paper")], Papers.Today);
        (string before, string after, string? copied, string expected) = Headless.Run(() =>
        {
            MainWindow window = ShowMac(session);
            try
            {
                MacMenuBar bar = window.MenuBar!;
                Task<bool> go = ((ShellViewModel)window.DataContext!).Navigator.GoAsync(new PageRequest(PageKey.Library));
                Assert.IsTrue(BoardWindow.WaitFor(() => go.IsCompleted, s_limit), "The Library did not show.");
                Dispatcher.UIThread.RunJobs();
                LibraryView view = window.GetVisualDescendants().OfType<LibraryView>().Single(shown => shown.IsEffectivelyVisible);
                view.BindCopy([MacMenuBar.CopyGesture]);
                var page = (LibraryViewModel)view.DataContext!;
                ListBox table = view.FindControl<ListBox>("ManuscriptTable")!;
                SetClipboard(window, "other");

                // The Library opened with the keyboard in its filter box (#629).
                string none = Edit(bar);
                page.SelectedRow = page.Rows[1];
                table.ContainerFromIndex(1)!.Focus(NavigationMethod.Tab);
                Dispatcher.UIThread.RunJobs();
                string some = Edit(bar);
                Choose(bar, MenuWords.Copy);
                BoardWindow.WaitFor(() => Clipboard(window) != "other", s_limit);
                return (none, some, Clipboard(window), page.Rows[1].CopyText);
            }
            finally
            {
                window.Close();
            }
        });

        Assert.AreEqual("Paste", before, "In the filter box the clipboard's text can be pasted, and no row can be copied.");
        Assert.AreEqual("Copy", after);
        Assert.AreEqual(expected, copied);
    }

    // And with the keyboard on a row of any of Insights' three tables (#433,
    // build 18, INSIGHTSCOPY).
    [TestMethod]
    public void CopyOnAnInsightsRowCopiesTheRow()
    {
        MemorySession session = CitationsSurfaces.Own(withOrcid: true, saved: true);
        session.Library[0].With(Papers.Submission(700));
        Headless.Run(() =>
        {
            MainWindow window = ShowMac(session);
            try
            {
                MacMenuBar bar = window.MenuBar!;
                Task<bool> go = ((ShellViewModel)window.DataContext!).Navigator.GoAsync(new PageRequest(PageKey.Insights));
                Assert.IsTrue(BoardWindow.WaitFor(() => go.IsCompleted, s_limit), "Insights did not show.");
                Dispatcher.UIThread.RunJobs();
                InsightsView view = window.GetVisualDescendants().OfType<InsightsView>().Single(shown => shown.IsEffectivelyVisible);
                view.BindCopy([MacMenuBar.CopyGesture]);
                var page = (InsightsViewModel)view.DataContext!;
                foreach ((int index, string name, InsightsTable table) in new[]
                {
                    (InsightsViewModel.JournalsIndex, "JournalTable", page.Journals),
                    (InsightsViewModel.RoutesIndex, "RouteTable", page.Routes),
                    (InsightsViewModel.CitationsIndex, "CitedTable", page.Cited),
                })
                {
                    page.SelectedViewIndex = index;
                    Dispatcher.UIThread.RunJobs();
                    SetClipboard(window, "other");
                    Assert.IsTrue(view.FindControl<ShelfTabStrip>("ViewTabs")!.ContainerFromIndex(index)!.Focus(NavigationMethod.Tab));
                    Dispatcher.UIThread.RunJobs();
                    Assert.AreEqual(string.Empty, Edit(bar), "Away from the table nothing can be copied: " + name);
                    Assert.IsTrue(view.FindControl<ListBox>(name)!.ContainerFromIndex(0)!.Focus(NavigationMethod.Tab));
                    Dispatcher.UIThread.RunJobs();
                    Assert.AreEqual("Copy", Edit(bar), name);
                    Choose(bar, MenuWords.Copy);
                    BoardWindow.WaitFor(() => Clipboard(window) != "other", s_limit);
                    Assert.AreEqual(table.Rows[0].CopyText, Clipboard(window), name);
                }

                return true;
            }
            finally
            {
                window.Close();
            }
        });
    }

    // Edit's six items that can be chosen now, by header.
    private static string Edit(MacMenuBar bar) =>
        string.Join(", ", bar.Entries.Where(entry => entry.Menu == MenuWords.Edit && entry.Row is null && entry.Item.IsEnabled).Select(entry => entry.Item.Header));

    private static void Choose(MacMenuBar bar, string header)
    {
        NativeMenuItem item = bar.Entries.Single(entry => entry.Menu == MenuWords.Edit && entry.Item.Header == header).Item;
        Assert.IsTrue(item.IsEnabled && item.Command is not null && item.Command.CanExecute(null), $"Edit > {header} cannot be chosen.");
        item.Command.Execute(null);
        Dispatcher.UIThread.RunJobs();
    }

    private static string? Clipboard(Window window)
    {
        Task<string?> text = window.Clipboard!.TryGetTextAsync();
        Assert.IsTrue(BoardWindow.WaitFor(() => text.IsCompleted, s_limit), "The clipboard did not answer.");
        return text.Result;
    }

    private static void SetClipboard(Window window, string text)
    {
        Task set = window.Clipboard!.SetTextAsync(text);
        Assert.IsTrue(BoardWindow.WaitFor(() => set.IsCompleted, s_limit), "The clipboard did not take the text.");
    }

    // The Mac-style window with the Mac's bar, whatever system the test
    // runs on.
    private static MainWindow ShowMac(MemorySession session)
    {
        ShellViewModel shell = App.CreateShell(session, PageCatalog.Standard, KeyStyle.Mac);
        shell.Board.Render();
        var window = new MainWindow { DataContext = shell, MinWidth = 0, MinHeight = 0, Width = 1280, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.GiveMenuBar(onMac: true);
        Assert.IsNotNull(window.MenuBar, "The window has no bar.");
        return window;
    }

    private static TextBox SearchBox(Window window) =>
        window.FindControl<BoardView>("BoardView")?.FindControl<TextBox>("SearchBox") ?? throw new AssertFailedException("The window has no Board search box.");
}
