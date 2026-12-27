using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Shared;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.Desktop.Tests.Styles;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Journals;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shared;

// What the window says to a screen reader without moving the keyboard (#442),
// after the checks by ear of 2026-12-25: lines hidden until they have words, a
// refused save each time, why a page was not left, the last status alone, the
// order of a table, the page that opened; and the keyboard that a button gets
// back. Heard here is the name an element's peer tells of, as Windows, macOS
// and the app's own help for Orca read it.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed partial class WindowVoiceTests : StorageCheckedTests
{
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(20);

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-WindowVoice-" + Guid.NewGuid().ToString("N"));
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

    // A line hidden until it has words is said as it comes and at each change
    // after that, once: its own live setting is off by then. A line that is
    // always there keeps its own, and one that is there from the start is not
    // said.
    [TestMethod]
    public void ALineThatComesToShowIsSaidOnce()
    {
        (string[] said, string settings) = Headless.Run(() =>
        {
            var hidden = new TextBlock { IsVisible = false };
            var always = new TextBlock { Text = "Always" };
            AutomationProperties.SetLiveSetting(hidden, AutomationLiveSetting.Assertive);
            AutomationProperties.SetLiveSetting(always, AutomationLiveSetting.Polite);
            var voice = new WindowVoice { SaysLines = true };
            var window = new Window { Width = 300, Height = 200, Content = new StackPanel { Children = { hidden, always, voice } } };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                List<string> heard = Listen(voice);
                always.Text = "Changed";
                Dispatcher.UIThread.RunJobs();
                hidden.Text = "First";
                hidden.IsVisible = true;
                Dispatcher.UIThread.RunJobs();
                hidden.Text = "Second";
                Dispatcher.UIThread.RunJobs();
                hidden.IsVisible = false;
                hidden.Text = string.Empty;
                Dispatcher.UIThread.RunJobs();
                hidden.Text = "Second";
                hidden.IsVisible = true;
                Dispatcher.UIThread.RunJobs();
                voice.SayAgain(hidden);
                Dispatcher.UIThread.RunJobs();
                return (heard.ToArray(), $"{AutomationProperties.GetLiveSetting(hidden)} {AutomationProperties.GetLiveSetting(always)} {AutomationProperties.GetLiveSetting(voice)}");
            }
            finally
            {
                window.Close();
            }
        });

        CollectionAssert.AreEqual(new[] { "First", "Second", "Second", "Second" }, said, string.Join(" | ", said));
        Assert.AreEqual("Off Polite Assertive", settings);
    }

    // The find: every problem line of the views is live, so the voice says it.
    [TestMethod]
    public void EveryProblemLineIsLive()
    {
        var silent = new List<string>();
        int lines = 0;
        foreach (string file in Directory.EnumerateFiles(TokenFile.AxamlRoot, "*.axaml", SearchOption.AllDirectories))
        {
            foreach (Match line in ProblemLines().Matches(File.ReadAllText(file)))
            {
                lines++;
                if (!line.Value.Contains("AutomationProperties.LiveSetting", StringComparison.Ordinal))
                {
                    silent.Add(Path.GetFileName(file) + ": " + line.Value.ReplaceLineEndings(" "));
                }
            }
        }

        Assert.IsGreaterThanOrEqualTo(50, lines, "The scan found too few lines to be right.");
        Assert.IsEmpty(silent, string.Join(Environment.NewLine, silent));
    }

    // Ctrl+S with no title and the keyboard in Title: nothing moves, and the
    // second time nothing on the page changes either. The reason is said both
    // times.
    [TestMethod]
    public void ARefusedSaveIsSaidEachTime()
    {
        using DiskLibrarySession session = OpenExample();
        string[] said = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, Editable(session).Id);
            window.TitleBox.Focus(NavigationMethod.Tab);
            window.TitleBox.Text = string.Empty;
            Dispatcher.UIThread.RunJobs();
            List<string> heard = Listen(Voice(window.Window));
            Keyboard.Chord(window.Window, "Ctrl+S");
            BoardWindow.WaitFor(() => heard.Count == 1, s_limit);
            Keyboard.Chord(window.Window, "Ctrl+S");
            BoardWindow.WaitFor(() => heard.Count == 2, s_limit);
            return heard.ToArray();
        });

        CollectionAssert.AreEqual(new[] { ManuscriptEditorViewModel.TitleRequired, ManuscriptEditorViewModel.TitleRequired }, said, string.Join(" | ", said));
    }

    // Unsaved changes keep Settings and Journals, and the reason is said each
    // time the page is asked to go.
    [TestMethod]
    public void ThePageThatWasNotLeftSaysWhy()
    {
        using DiskLibrarySession session = OpenExample();
        (string[] settings, string[] journals) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            List<string> heard = Listen(Voice(board.Window));
            Go(board, PageKey.Settings);
            var page = (SettingsPageViewModel)board.Shell.Navigator.CurrentPage!;
            page.IsDark = true;
            heard.Clear();
            Refuse(board);
            Refuse(board);
            string[] first = heard.ToArray();
            page.IsFollowSystem = true;
            page.DiscardCommand.Execute(null);
            Go(board, PageKey.Journals);
            var second = (JournalsViewModel)board.Shell.Navigator.CurrentPage!;
            second.SelectedRow = second.Rows[0];
            second.Editor.Name += " edited";
            Dispatcher.UIThread.RunJobs();
            heard.Clear();
            Refuse(board);
            Refuse(board);
            string[] last = heard.ToArray();
            second.CancelCommand.Execute(null);
            return (first, last);
        });

        CollectionAssert.AreEqual(new[] { SettingsPageViewModel.UnsavedNotice, SettingsPageViewModel.UnsavedNotice }, settings, string.Join(" | ", settings));
        CollectionAssert.AreEqual(new[] { JournalsViewModel.UnsavedNotice, JournalsViewModel.UnsavedNotice }, journals, string.Join(" | ", journals));
    }

    // Three results in a moment: a reader is told of the last one, once, and
    // not of an older text with it. The same result again changes nothing on
    // the line, and the voice says it. A second save within the minute gives
    // the same words twice in a moment, and they are said once.
    [TestMethod]
    public void OnlyTheLastStatusIsSaid()
    {
        using DiskLibrarySession session = OpenExample();
        (string[] status, string[] again, string shown, string saves) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            var line = (StatusLine)NoticeStripViewTests.StatusLine(board.Window);
            var told = new List<string>();
            ControlAutomationPeer.CreatePeerForElement(line).PropertyChanged += (_, e) =>
            {
                if (e.Property == AutomationElementIdentifiers.NameProperty)
                {
                    told.Add(e.OldValue is null ? e.NewValue?.ToString() ?? "nothing" : $"{e.NewValue}, and the older {e.OldValue}");
                }
            };
            List<string> heard = Listen(Voice(board.Window));
            var interactions = (IInteractions)board.Shell;
            interactions.Notice("Unsaved changes discarded.");
            interactions.Notice("Saving...");
            interactions.Notice("Saved locally");
            string text = line.Text ?? string.Empty;
            BoardWindow.WaitFor(() => told.Count > 0, s_limit);
            interactions.Notice("Saved locally");
            BoardWindow.WaitFor(() => heard.Count > 0, s_limit);
            (string[] first, string[] second) = (told.ToArray(), heard.ToArray());
            interactions.Notice("Saving...");
            interactions.Notice("Saved locally");
            interactions.Notice("Saved locally");
            BoardWindow.WaitFor(() => told.Count > first.Length, s_limit);
            return (first, second, text, $"the line {told.Count - first.Length}, the voice {heard.Count - second.Length}");
        });

        Assert.AreEqual("Saved locally", shown, "The line shows each result at once.");
        CollectionAssert.AreEqual(new[] { "Saved locally" }, status, string.Join(" | ", status));
        CollectionAssert.AreEqual(new[] { "Saved locally" }, again, string.Join(" | ", again));
        Assert.AreEqual("the line 1, the voice 0", saves, "The second save is said once.");
    }

    // A notice is said as it comes, and a download's next percent is not.
    [TestMethod]
    public void ANoticeIsSaidAndItsNextStepIsNot()
    {
        using DiskLibrarySession session = OpenExample();
        string[] said = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            List<string> heard = Listen(Voice(board.Window));
            var interactions = (IInteractions)board.Shell;
            foreach ((string text, bool next) in new[] { ("Downloading... 0%", false), ("Downloading... 1%", true), ("Restarting...", false) })
            {
                interactions.Show(new StandingNotice("Update", text, NoticeKind.Info, []) { IsNextStep = next });
                Dispatcher.UIThread.RunJobs();
            }

            return heard.ToArray();
        });

        CollectionAssert.AreEqual(new[] { "Downloading... 0%", "Restarting..." }, said, string.Join(" | ", said));
    }

    // Each page says its name as it opens, a manuscript its title, and again
    // the next time; the host's element tells of its new name.
    [TestMethod]
    public void ThePageThatOpensIsSaid()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Editable(session);
        (string[] said, string[] names) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            List<string> heard = Listen(Voice(board.Window));
            List<string> host = Listen(board.Window.FindControl<PageHost>("PageHost")!);
            Go(board, PageKey.Library);
            Go(board, PageKey.Manuscript, paper.Id);
            Go(board, PageKey.Library);
            Go(board, PageKey.Manuscript, paper.Id);
            return (heard.ToArray(), host.ToArray());
        });

        string opened = "Manuscript: " + paper.Title;
        CollectionAssert.AreEqual(new[] { "Library", opened, "Library", opened }, said, string.Join(" | ", said));
        CollectionAssert.AreEqual(new[] { "Library", "Manuscript", "Library", "Manuscript" }, names, string.Join(" | ", names));
    }

    // Enter on a heading says the new order, and the heading's help text
    // begins with it, so it is heard on coming back. A filter that finds
    // nothing, or fewer, says so.
    [TestMethod]
    public void TheLibrarySaysItsOrderAndWhatTheFilterLeft()
    {
        using DiskLibrarySession session = OpenExample();
        (string[] said, string help, string other, string[] filtered) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            Go(board, PageKey.Library);
            Button title = Id<Button>(board.Window, "Column.Title");
            List<string> heard = Listen(Voice(board.Window));
            title.Focus(NavigationMethod.Tab);
            board.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            board.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            List<string> left = Listen(Id<SpokenText>(board.Window, "LibraryFilterAnnouncement"));
            TextBox filter = Id<TextBox>(board.Window, "LibraryFilter");
            filter.Text = "zebra";
            BoardWindow.WaitFor(() => left.Count == 1, s_limit);
            filter.Text = string.Empty;
            BoardWindow.WaitFor(() => left.Count == 2, s_limit);
            return (heard.ToArray(), ControlAutomationPeer.CreatePeerForElement(title).GetHelpText() ?? string.Empty,
                ControlAutomationPeer.CreatePeerForElement(Id<Button>(board.Window, "Column.Shelf")).GetHelpText() ?? string.Empty, left.ToArray());
        });

        CollectionAssert.AreEqual(new[] { "Sorted ascending by Title.", "Sorted descending by Title." }, said, string.Join(" | ", said));
        Assert.AreEqual("Sorted descending. Sorts the table by Title.", help);
        Assert.AreEqual("Sorts the table by Shelf.", other);
        CollectionAssert.AreEqual(new[] { "No manuscripts match \"zebra\".", $"Filter cleared. {session.Manuscripts.Count} manuscripts." }, filtered, string.Join(" | ", filtered));
    }

    // A button that goes off while its work runs has the keyboard again
    // afterwards, unless the keyboard went elsewhere.
    [TestMethod]
    public void AButtonThatWentOffWhileItWorkedGetsTheKeyboardBack()
    {
        (string during, string after, string elsewhere) = Headless.Run(() =>
        {
            TaskCompletionSource work = new();
            var button = new Button { Name = "Works", Content = "Works", Command = new AsyncRelayCommand(() => work.Task) };
            var other = new Button { Name = "Other", Content = "Other" };
            WorkingButton.SetKeepsKeyboard(button, true);
            var window = new Window { Width = 300, Height = 200, Content = new StackPanel { Children = { button, other } } };
            window.Show();
            try
            {
                string Focus() => (FocusWalk.Focused(window) as Control)?.Name ?? "nothing";
                button.Focus(NavigationMethod.Tab);
                Keyboard.Press(window, Key.Enter);
                Dispatcher.UIThread.RunJobs();
                string whileItRuns = Focus();
                work.SetResult();
                BoardWindow.WaitFor(() => Focus() == "Works", s_limit);
                string back = Focus();
                work = new TaskCompletionSource();
                Keyboard.Press(window, Key.Enter);
                Dispatcher.UIThread.RunJobs();
                other.Focus(NavigationMethod.Tab);
                work.SetResult();
                BoardWindow.WaitFor(() => button.IsEffectivelyEnabled, s_limit);
                Dispatcher.UIThread.RunJobs();
                return (whileItRuns, back, Focus());
            }
            finally
            {
                window.Close();
            }
        });

        Assert.AreNotEqual("Works", during, "The button kept the keyboard while it was off; the test shows nothing.");
        Assert.AreEqual("Works", after);
        Assert.AreEqual("Other", elsewhere);
    }

    // Save in Settings, pressed by the keyboard, has it again once the
    // settings are saved; Test Connection is a button of the same kind.
    [TestMethod]
    public void SettingsSaveKeepsTheKeyboard()
    {
        using DiskLibrarySession session = OpenExample();
        (string after, string notice, bool test) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            Go(board, PageKey.Settings);
            BoardWindow.WaitFor(() => Id<Button>(board.Window, "Settings.Save").IsEffectivelyEnabled, s_limit);
            Button save = Id<Button>(board.Window, "Settings.Save");
            save.Focus(NavigationMethod.Tab);
            board.Press(Key.Enter);
            BoardWindow.WaitFor(() => board.Shell.Notice == SettingsPageViewModel.SavedNotice, s_limit);
            BoardWindow.WaitFor(() => board.Focused() is Button, TimeSpan.FromSeconds(5));
            string focus = PageWindow.Id(board.Focused() as Control);
            ((SettingsPageViewModel)board.Shell.Navigator.CurrentPage!).SelectedTabIndex = (int)SettingsTabKey.AiAssistant;
            Dispatcher.UIThread.RunJobs();
            return (focus, board.Shell.Notice, WorkingButton.GetKeepsKeyboard(Id<Button>(board.Window, "Settings.Assistant.TestConnection")));
        });

        Assert.AreEqual(SettingsPageViewModel.SavedNotice, notice);
        Assert.AreEqual("Settings.Save", after);
        Assert.IsTrue(test, "Test Connection does not ask for the keyboard back.");
    }

    // On Linux a drop-down list's name carries its value and tells of each
    // change; a list without a choice, and every list elsewhere, keeps its
    // name. The app asks for it as it starts, so that the names other tests
    // read are the same on every system.
    [TestMethod]
    public void ADropDownListNamesItsValueOnLinux()
    {
        (string none, string first, string[] told, string elsewhere) = Headless.Run(() =>
        {
            ChosenValue.GiveInName<LinuxBox>();
            var box = new LinuxBox { ItemsSource = new[] { "Rejected", "Revision" } };
            var plain = new ComboBox { ItemsSource = new[] { "Rejected", "Revision" }, SelectedIndex = 0 };
            AutomationProperties.SetName(box, "Decision");
            AutomationProperties.SetName(plain, "Decision");
            AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(box);
            string before = peer.GetName();
            box.SelectedIndex = 0;
            string chosen = peer.GetName();
            List<string> heard = Listen(box);
            box.SelectedIndex = 1;
            return (before, chosen, heard.ToArray(), ControlAutomationPeer.CreatePeerForElement(plain).GetName());
        });

        Assert.AreEqual("Decision", none);
        Assert.AreEqual("Decision, Rejected", first);
        CollectionAssert.AreEqual(new[] { "Decision, Revision" }, told, string.Join(" | ", told));
        Assert.AreEqual("Decision", elsewhere);
    }

    // The names an element's peer tells a reader of, blank ones left out.
    private static List<string> Listen(Control control)
    {
        var heard = new List<string>();
        ControlAutomationPeer.CreatePeerForElement(control).PropertyChanged += (_, e) =>
        {
            if (e.Property == AutomationElementIdentifiers.NameProperty && e.NewValue is string { Length: > 0 } said)
            {
                heard.Add(said);
            }
        };
        return heard;
    }

    private static WindowVoice Voice(Window window)
    {
        WindowVoice voice = WindowVoice.For(window) ?? throw new AssertFailedException("The window has no voice.");
        voice.SaysLines = true;
        SayWhatWaits(voice);
        return voice;
    }

    // On macOS the name of the page just opened waits for the control with the
    // keyboard (SaysAfterControl), and what is asked for meanwhile is said with
    // it. A test of the words alone lets it be said first, and waits no more.
    internal static void SayWhatWaits(WindowVoice voice)
    {
        voice.SaysAfterControl = false;
        voice.Say("Ready.");
        Assert.IsTrue(BoardWindow.WaitFor(() => voice.Said.EndsWith("Ready.", StringComparison.Ordinal), s_limit), "The window's voice did not say what it was asked.");
    }

    private static T Id<T>(Window window, string id)
        where T : Control =>
        window.GetVisualDescendants().OfType<T>().FirstOrDefault(control => AutomationProperties.GetAutomationId(control) == id)
        ?? throw new AssertFailedException($"The window has no {typeof(T).Name} {id}.");

    private static void Go(BoardWindow board, PageKey page, Guid? manuscript = null)
    {
        Task<bool> moved = board.Shell.Navigator.GoAsync(new PageRequest(page, manuscript ?? Guid.Empty));
        Assert.IsTrue(BoardWindow.WaitFor(() => moved.IsCompleted, s_limit) && moved.Result, $"{page} was not shown.");
        Dispatcher.UIThread.RunJobs();
    }

    private static void Refuse(BoardWindow board)
    {
        Task<bool> moved = board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Library));
        Assert.IsTrue(BoardWindow.WaitFor(() => moved.IsCompleted, s_limit) && !moved.Result, "The page was left with unsaved changes.");
        Dispatcher.UIThread.RunJobs();
    }

    internal static Manuscript[] LinkedToTwoJournals(DiskLibrarySession session) =>
        [.. session.Manuscripts.Where(manuscript => manuscript.Location == ManuscriptLocation.Pipeline && manuscript.TargetJournalId is not null).DistinctBy(manuscript => manuscript.TargetJournalId).Take(2)];

    internal static string LinkLineOf(Window window) => LinkLine(window).Text ?? string.Empty;

    private static TextBlock LinkLine(Window window) =>
        window.GetVisualDescendants().OfType<TextBlock>().First(line => line.Name == "LinkLine" && line.IsEffectivelyVisible);

    private static Manuscript Editable(DiskLibrarySession session) =>
        session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.Pipeline && manuscript.CurrentStage is PaperStage.Idea or PaperStage.Draft);

    private DiskLibrarySession OpenExample()
    {
        LargeLibraryFixture.WriteExample(_root);
        var session = new DiskLibrarySession(
            Path.Combine(_root, "data"),
            Path.Combine(_root, "library"),
            _root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    [GeneratedRegex("""<TextBlock\b[^>]*\bText="\{Binding [A-Za-z.]*Problem\}"[^>]*>""")]
    private static partial Regex ProblemLines();

    private sealed class LinuxBox : ComboBox
    {
        protected override Type StyleKeyOverride => typeof(ComboBox);
    }
}