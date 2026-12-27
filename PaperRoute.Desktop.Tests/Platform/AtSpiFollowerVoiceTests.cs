using System.Diagnostics;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Shared;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Platform;

// What Orca is sent as the app's own window changes (#442): the window's voice
// (WindowVoice), the status line, the notices and the lines each say what they
// say once, through AtSpiFollower. Each test sets the window up as it is on
// Linux, on any system; an announcement is written as it is sent, 1 for polite
// and 2 for assertive.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class AtSpiFollowerVoiceTests : StorageCheckedTests
{
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(20);

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-FollowerVoice-" + Guid.NewGuid().ToString("N"));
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

    // Avalonia has no live regions on Linux, so what the voice says is
    // announced: the page, a table's order, what a filter left, a manuscript.
    [TestMethod]
    public void OrcaHearsThePageTheOrderAndTheFilterOnceEach()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.Pipeline);
        (string[] page, string[] order, string[] filter, string[] opened) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            using var orca = new Orca(board.Window);
            orca.Heard();
            Go(board, PageKey.Library);
            string[] first = orca.Heard(1);
            Id<Button>(board.Window, "Column.Title").Focus(NavigationMethod.Tab);
            board.Press(Key.Enter);
            string[] second = orca.Heard(1);
            Id<TextBox>(board.Window, "LibraryFilter").Text = "zebra";
            string[] third = orca.Heard(1);
            Go(board, PageKey.Manuscript, paper.Id);
            return (first, second, third, orca.Heard(1));
        });

        Same(["1 'Library'"], page);
        Same(["1 'Sorted ascending by Title.'"], order);
        Same(["1 'No manuscripts match \"zebra\".'"], filter);
        Same([$"1 'Manuscript: {paper.Title}'"], opened);
    }

    // The page's lines take the second manuscript's words before the page is
    // shown: they are the page, and only its name is news (#629).
    [TestMethod]
    public void OrcaHearsASecondManuscriptsNameAlone()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript[] papers = Shared.WindowVoiceTests.LinkedToTwoJournals(session);
        (string[] heard, string line) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            using var orca = new Orca(board.Window);
            Go(board, PageKey.Manuscript, papers[0].Id);
            Go(board, PageKey.Library);
            orca.Heard(1);
            Go(board, PageKey.Manuscript, papers[1].Id);
            return (orca.Heard(1), Shared.WindowVoiceTests.LinkLineOf(board.Window));
        });

        Assert.AreEqual($"Linked to {papers[1].TargetJournal} in the Journal Library", line);
        Same([$"1 'Manuscript: {papers[1].Title}'"], heard);
    }

    // The line says the first refusal itself and the voice the next ones, at
    // once each time. A line that changes with the voice asked for the same
    // words is one thing said.
    [TestMethod]
    public void OrcaHearsARefusedSaveOnceEachTime()
    {
        using DiskLibrarySession session = OpenExample();
        Guid paper = session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.Pipeline).Id;
        (string[] first, string[] second, string[] together) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper);
            window.TitleBox.Focus(NavigationMethod.Tab);
            window.TitleBox.Text = string.Empty;
            using var orca = new Orca(window.Window);
            orca.Heard();
            Keyboard.Chord(window.Window, "Ctrl+S");
            string[] once = orca.Heard(1);
            Keyboard.Chord(window.Window, "Ctrl+S");
            string[] twice = orca.Heard(1);
            var line = new TextBlock { IsVisible = false };
            AutomationProperties.SetLiveSetting(line, AutomationLiveSetting.Assertive);
            window.View.FindControl<Panel>("Body")!.Children.Add(line);
            Dispatcher.UIThread.RunJobs();
            line.Text = "Choose a date.";
            line.IsVisible = true;
            orca.Voice.Say("Choose a date.", AutomationLiveSetting.Assertive);
            return (once, twice, orca.Heard(1));
        });

        Same([$"2 '{ManuscriptEditorViewModel.TitleRequired}'"], first);
        Same([$"2 '{ManuscriptEditorViewModel.TitleRequired}'"], second);
        Same(["2 'Choose a date.'"], together);
    }

    // As the voice says them on Windows and macOS: a failure at once, and of a
    // download only that it began and ended.
    [TestMethod]
    public void OrcaHearsANoticeOnceAndNoNextPercent()
    {
        using DiskLibrarySession session = OpenExample();
        string[] heard = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            using var orca = new Orca(board.Window);
            orca.Heard();
            foreach ((string text, NoticeKind kind, bool next) in new[]
            {
                ("Downloading... 0%", NoticeKind.Info, false), ("Downloading... 1%", NoticeKind.Info, true),
                ("Downloading... 2%", NoticeKind.Info, true), ("The download failed.", NoticeKind.Failure, false),
            })
            {
                ((IInteractions)board.Shell).Show(new StandingNotice("Update", text, kind, []) { IsNextStep = next });
                Dispatcher.UIThread.RunJobs();
            }

            return orca.Heard(2);
        });

        Same(["1 'Downloading... 0%'", "2 'The download failed.'"], heard);
    }

    // The last of several results alone, also when the same one is given again
    // before the line is said; and the same result later is said once more. An
    // empty line says nothing.
    [TestMethod]
    public void OrcaHearsTheLastStatusAlone()
    {
        using DiskLibrarySession session = OpenExample();
        (string[] saved, string[] again, string[] cleared) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            var interactions = (IInteractions)board.Shell;
            interactions.Notice(string.Empty);
            using var orca = new Orca(board.Window);
            orca.Heard();
            foreach (string result in new[] { "Unsaved changes discarded.", "Saving...", "Saved locally", "Saved locally" })
            {
                interactions.Notice(result);
                Dispatcher.UIThread.RunJobs();
            }

            string[] first = orca.Heard(1);
            interactions.Notice("Saved locally");
            string[] second = orca.Heard(1);
            interactions.Notice(string.Empty);
            AutomationProperties.SetName(orca.Voice, string.Empty);
            return (first, second, orca.Heard());
        });

        Same(["1 'Saved locally'"], saved);
        Same(["1 'Saved locally'"], again);
        Same([], cleared);
    }

    // What the window shows as the reader first meets it is said once, though
    // the voice said the same words a moment before. The voice waits for a line
    // about to be said also while nobody has read the line yet.
    [TestMethod]
    public void OrcaHearsWhatStandsAtTheStartOnce()
    {
        using DiskLibrarySession session = OpenExample();
        string[] heard = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            var interactions = (IInteractions)board.Shell;
            WindowVoice voice = WindowVoice.For(board.Window)!;
            voice.SaysLines = false;
            interactions.Show(new StandingNotice("Reminder", "One deadline is overdue.", NoticeKind.Warning, []));
            foreach (string said in new[] { string.Empty, "Loaded." })
            {
                interactions.Notice("Loaded.");
                Dispatcher.UIThread.RunJobs();
                interactions.Notice("Loaded.");
                Dispatcher.UIThread.RunJobs();
                Assert.AreEqual(said, voice.Said);
                Orca.LetSettle();
            }

            using var orca = new Orca(board.Window);
            return orca.Heard(2);
        });

        Same(["2 'One deadline is overdue.'", "1 'Loaded.'"], heard);
    }

    // Orca says the box that has the keyboard when its selection changes, by its
    // name, which carries the value; an announcement would say it a second time.
    [TestMethod]
    public void OrcaHearsADropDownListsValueOnce()
    {
        string[] sent = Headless.Run(() =>
        {
            ChosenValue.GiveInName<LinuxBox>();
            var box = new LinuxBox { ItemsSource = new[] { "Rejected", "Revision" }, SelectedIndex = 0 };
            AutomationProperties.SetName(box, "Decision");
            var window = new Window { Title = "The window", Width = 300, Height = 200, Content = new StackPanel { Children = { box, new WindowVoice() } } };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                using var orca = new Orca(window);
                orca.GiveKeyboard(box);
                orca.Heard();
                int before = orca.Signals().Count;
                Keyboard.Press(window, Key.Down);
                Orca.LetSettle();
                return orca.Signals().Skip(before).Where(signal => !signal.StartsWith("BoundsChanged", StringComparison.Ordinal)).ToArray();
            }
            finally
            {
                window.Close();
            }
        });

        Same(["PropertyChange accessible-name 0 'Decision, Revision' of Decision, Revision", "SelectionChanged 0 of Decision, Revision"], sent);
    }

    // The card that comes to the place of one moved to the File Drawer gets the
    // keyboard, and Orca is told so once, by its title. It was heard to say
    // nothing then (#629): if it still does, the cause is not a missing event.
    [TestMethod]
    public void OrcaHearsTheNextCardOnceOneIsFiled()
    {
        using DiskLibrarySession session = OpenExample();
        (string next, string[] sent) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            using var orca = new Orca(board.Window);
            orca.FollowKeyboard(board.Window);
            var cards = board.Board.Shelves[0].Cards;
            string filed = cards[0].Title;
            string second = cards[1].Title;
            CardView card = board.Card("PipelineShelf", filed);
            card.Part<Button>("Title").Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            card.OpenMoreMenu();
            Dispatcher.UIThread.RunJobs();
            MenuItem item = card.MoreMenu.Items.OfType<MenuItem>().Single(entry => ((string?)entry.Header)?.Contains("File Drawer", StringComparison.Ordinal) == true);
            item.Focus(NavigationMethod.Directional);
            board.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => card.FilingPanel is { IsKeyboardFocusWithin: true }, s_limit), "The panel did not open with the keyboard in it.");
            orca.Heard();
            int before = orca.Signals().Count;
            board.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => cards.All(left => left.Title != filed), s_limit), "The card did not leave the Pipeline.");
            Orca.LetSettle();
            string at = ControlAutomationPeer.CreatePeerForElement((Control)board.Focused()!).GetName();
            Assert.AreEqual(second, at);
            return (second, orca.Signals().Skip(before).Where(signal => !signal.StartsWith("BoundsChanged", StringComparison.Ordinal)).ToArray());
        });

        Same(["StateChanged focused 1 of " + next], [.. sent.Where(signal => signal.StartsWith("StateChanged focused", StringComparison.Ordinal))]);
    }

    private static void Same(string[] expected, string[] heard) =>
        CollectionAssert.AreEqual(expected, heard, string.Join(" | ", heard));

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

    private sealed class LinuxBox : ComboBox
    {
        protected override Type StyleKeyOverride => typeof(ComboBox);
    }

    // The follower on a bus that is not there, at a window whose voice leaves
    // the lines to it, as on Linux.
    private sealed class Orca : IDisposable
    {
        private readonly FakeAccessibilityBus _bus = new();
        private readonly AtSpiFollower _follower;
        private readonly IReadOnlyList<IDisposable> _lines;
        private int _heard;

        public Orca(Window window)
        {
            Voice = WindowVoice.For(window) ?? throw new AssertFailedException("The window has no voice.");
            Voice.SaysLines = false;
            Shared.WindowVoiceTests.SayWhatWaits(Voice);
            _follower = new AtSpiFollower(AvaloniaAtSpi.Find(out _)!, _bus.Server);
            _lines = AtSpiFollower.FollowLines(line =>
            {
                if (AutomationProperties.GetLiveSetting(line) != AutomationLiveSetting.Off)
                {
                    _follower.LiveLineChanged(line);
                }
            });
            AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(window);
            FakeAccessibilityBus.Until(_follower.GiveApplicationItsParentAsync());
            Task reported = _follower.ReportFirstActivationAsync(window, peer);
            _bus.AddWindow(peer);
            FakeAccessibilityBus.Until(reported);
        }

        public WindowVoice Voice { get; }

        // Longer than the status line takes to settle.
        public static void LetSettle()
        {
            var clock = Stopwatch.StartNew();
            BoardWindow.WaitFor(() => clock.Elapsed > StatusLine.Settles * 2, s_limit);
            Dispatcher.UIThread.RunJobs();
        }

        public void GiveKeyboard(Control control)
        {
            control.Focus(NavigationMethod.Tab);
            _follower.KeyboardWentTo(control);
        }

        // Each move of the keyboard, as the class handler takes it on Linux.
        public void FollowKeyboard(Window window) =>
            window.AddHandler(InputElement.GotFocusEvent, (_, e) => _follower.KeyboardWentTo((Control)e.Source!), RoutingStrategies.Bubble, handledEventsToo: true);

        public IReadOnlyList<string> Signals() => _bus.Signals();

        // What was announced since the last time: all of it, a second time
        // included, once as many came as are waited for.
        public string[] Heard(int expected = 0)
        {
            var clock = Stopwatch.StartNew();
            string[] news;
            do
            {
                LetSettle();
                news = [.. Signals().Where(signal => signal.StartsWith("Announcement ", StringComparison.Ordinal)).Skip(_heard)
                    .Select(signal => signal["Announcement ".Length..signal.LastIndexOf(" of ", StringComparison.Ordinal)])];
            }
            while (news.Length < expected && clock.Elapsed < s_limit);

            _heard += news.Length;
            return news;
        }

        public void Dispose()
        {
            foreach (IDisposable line in _lines)
            {
                line.Dispose();
            }
        }
    }
}
