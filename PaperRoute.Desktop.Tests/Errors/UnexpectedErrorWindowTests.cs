using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Errors;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.Desktop.Tests.Release;
using PaperRoute.Desktop.Tests.Startup;
using PaperRoute.ViewModels.Errors;

namespace PaperRoute.Desktop.Tests.Errors;

// "PaperRoute ran into a problem" as a window (start-up design 3.2 rows 36 to
// 39, 5.4 and 6; build 6 E1), headless: today's words, the first focus, Enter
// and Esc, the Tab order, the answers, the notes of Copy Details and Open Log
// Folder, the tree a screen reader meets, pictures in Light and Dark; and
// the interface thread's error hooked (InterfaceErrors): the app keeps
// running, the window opens once over the main window, and the keyboard goes
// back where it was. Folders open through a recording stand-in; nothing is opened.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed partial class UnexpectedErrorWindowTests : StorageCheckedTests
{
    // A bound on a wait that only a failure reaches.
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(30);

    private static readonly DateTime s_at = new(2026, 12, 11, 9, 30, 0);

    public TestContext TestContext { get; set; } = null!;

    // Every fixed text against the string literals of today's
    // UnexpectedErrorForm.vb and ApplicationEvents.vb. New: "Close", the
    // button of the window with nothing to keep working in, where today a
    // system box had OK.
    [TestMethod]
    public void UnexpectedErrorTextsMatchTodays()
    {
        string[] today = [.. Literals("ManuscriptPipeline/Forms/UnexpectedErrorForm.vb"), .. Literals("ManuscriptPipeline/ApplicationEvents.vb")];
        string[] newWords = [UnexpectedErrorViewModel.CloseText];

        (List<string> withWork, List<string> withNoWindow) = Headless.Run(() =>
        {
            UnexpectedErrorWindow keep = Show(Model(canKeepWorking: true, unsaved: true));
            List<string> shown = [keep.Title ?? string.Empty, .. Texts(keep)];
            keep.Close();
            UnexpectedErrorWindow close = Show(Model(canKeepWorking: false, unsaved: false));
            List<string> alone = [close.Title ?? string.Empty, .. Texts(close)];
            close.Close();
            return (shown, alone);
        });

        withWork.Remove("The probe broke.");
        withNoWindow.Remove("The probe broke.");
        CollectionAssert.AreEqual(
            new[] { "PaperRoute", "PaperRoute ran into a problem", UnexpectedErrorViewModel.UnsavedText, "Keep Working", "Close PaperRoute", "Copy Details", "Open Log Folder" },
            withWork, "The window's texts, in order.");
        CollectionAssert.AreEqual(
            new[] { "PaperRoute", "PaperRoute ran into a problem and has to close.", UnexpectedErrorViewModel.NothingUnsavedText, "Close", "Copy Details", "Open Log Folder" },
            withNoWindow);

        var problems = new List<string>();
        string[] fixedTexts =
        [
            UnexpectedErrorViewModel.WindowTitle, UnexpectedErrorViewModel.HeadingText, UnexpectedErrorViewModel.HasToCloseText, UnexpectedErrorViewModel.NoMessageText,
            UnexpectedErrorViewModel.UnsavedText, UnexpectedErrorViewModel.NothingUnsavedText, UnexpectedErrorViewModel.CopyDetailsText, UnexpectedErrorViewModel.OpenLogFolderText,
            UnexpectedErrorViewModel.KeepWorkingText, UnexpectedErrorViewModel.ClosePaperRouteText, UnexpectedErrorViewModel.DetailsCopiedText, UnexpectedErrorViewModel.ClipboardBusyText,
            UnexpectedErrorViewModel.CouldNotOpenText, UnexpectedErrorViewModel.ProductLine, UnexpectedErrorViewModel.ReportedLine, ErrorHandling.Where,
        ];
        foreach (string text in withWork.Concat(withNoWindow).Concat(fixedTexts).Distinct(StringComparer.Ordinal))
        {
            if (!today.Contains(text, StringComparer.Ordinal) && !newWords.Contains(text, StringComparer.Ordinal))
            {
                problems.Add($"\"{text}\" is neither one of today's texts nor a word listed as new.");
            }
        }

        foreach (string word in newWords.Where(word => today.Contains(word, StringComparer.Ordinal)))
        {
            problems.Add($"\"{word}\" is listed as new, but today's forms have it.");
        }

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
        StringAssert.StartsWith(
            UnexpectedErrorViewModel.Details(new InvalidOperationException("The probe broke."), "9.9.9", s_at),
            "PaperRoute Tracker 9.9.9" + Environment.NewLine + "Reported 2026-12-11 09:30:00" + Environment.NewLine,
            "Copy Details' text is today's (UnexpectedErrorForm.vb:206-211).");
    }

    // Keep Working has the keyboard first, shown, and is Enter and Esc,
    // today's AcceptButton and CancelButton; the title bar's close is Keep Working too.
    [TestMethod]
    [DataRow(Key.Enter, DisplayName = "Enter")]
    [DataRow(Key.Escape, DisplayName = "Esc")]
    public void KeepWorkingHasTheKeyboardAndIsEnterAndEsc(Key key)
    {
        (string focused, bool shown, ErrorChoice answer) = Headless.Run(() =>
        {
            UnexpectedErrorWindow window = Show(Model(canKeepWorking: true, unsaved: true));
            string name = NameOf(FocusWalk.Focused(window));
            bool visible = Part<Button>(window, "KeepWorking").Classes.Contains(":focus-visible");
            KeyDown(window, key);
            Assert.IsTrue(window.Answer.IsCompleted, "The key closed the window.");
            return (name, visible, window.Answer.Result);
        });

        Assert.AreEqual("KeepWorking", focused);
        Assert.IsTrue(shown, "Keep Working shows that it has the keyboard.");
        Assert.AreEqual(ErrorChoice.KeepWorking, answer);

        ErrorChoice titleBar = Headless.Run(() =>
        {
            UnexpectedErrorWindow window = Show(Model(canKeepWorking: true, unsaved: false));
            window.Close();
            Dispatcher.UIThread.RunJobs();
            return window.Answer.Result;
        });
        Assert.AreEqual(ErrorChoice.KeepWorking, titleBar, "The title bar's close keeps working, as today's Cancel.");
    }

    // With no window to keep working in, Keep Working is not shown, and Close
    // has the keyboard and is Enter and Esc.
    [TestMethod]
    public void WithNothingToKeepWorkingInCloseIsEnterAndEsc()
    {
        (string focused, bool keepShown, ErrorChoice byEscape, ErrorChoice byTitleBar) = Headless.Run(() =>
        {
            UnexpectedErrorWindow window = Show(Model(canKeepWorking: false, unsaved: false));
            string name = NameOf(FocusWalk.Focused(window));
            bool keep = Part<Button>(window, "KeepWorking").IsVisible;
            KeyDown(window, Key.Escape);
            ErrorChoice escape = window.Answer.Result;

            UnexpectedErrorWindow second = Show(Model(canKeepWorking: false, unsaved: false));
            second.Close();
            Dispatcher.UIThread.RunJobs();
            return (name, keep, escape, second.Answer.Result);
        });

        Assert.AreEqual("ClosePaperRoute", focused);
        Assert.IsFalse(keepShown);
        Assert.AreEqual(ErrorChoice.ClosePaperRoute, byEscape);
        Assert.AreEqual(ErrorChoice.ClosePaperRoute, byTitleBar);
    }

    // Start-up design 6: Keep Working, Close PaperRoute, Copy Details, Open
    // Log Folder, then round to Keep Working; Shift+Tab goes back.
    [TestMethod]
    public void TheTabOrderIsKeepCloseCopyLog()
    {
        (string[] forward, string back) = Headless.Run(() =>
        {
            UnexpectedErrorWindow window = Show(Model(canKeepWorking: true, unsaved: true));
            string[] stops = [.. FocusWalk.Tab(window, 5).Select(control => NameOf(control))];
            Part<Button>(window, "KeepWorking").Focus(NavigationMethod.Tab);
            Keyboard.Press(window, Key.Tab, RawInputModifiers.Shift);
            string before = NameOf(FocusWalk.Focused(window));
            window.Close();
            return (stops, before);
        });

        CollectionAssert.AreEqual(new[] { "ClosePaperRoute", "CopyDetails", "OpenLogFolder", "KeepWorking" }, forward,
            "Tab from Keep Working: " + string.Join(", ", forward));
        Assert.AreEqual("OpenLogFolder", back);
    }

    [TestMethod]
    public void ClosePaperRouteAnswersClose()
    {
        ErrorChoice answer = Headless.Run(() =>
        {
            UnexpectedErrorWindow window = Show(Model(canKeepWorking: true, unsaved: true));
            Click(Part<Button>(window, "ClosePaperRoute"));
            return window.Answer.Result;
        });

        Assert.AreEqual(ErrorChoice.ClosePaperRoute, answer);
    }

    // Copy Details puts today's details on the clipboard and says so; Open
    // Log Folder asks for the logs folder and, when it cannot open it, says
    // which; a clipboard that fails says it is busy. The window stays open.
    [TestMethod]
    public void CopyDetailsAndOpenLogFolderSayWhatTheyDid()
    {
        var open = new RecordingOpenActions { Opens = false };
        (string copiedNote, string clipboard, string expected, string openNote, bool stillOpen) = Headless.Run(() =>
        {
            UnexpectedErrorViewModel model = Model(canKeepWorking: true, unsaved: true);
            UnexpectedErrorWindow window = Show(model, open);
            Click(Part<Button>(window, "CopyDetails"));
            Assert.IsTrue(BoardWindow.WaitFor(() => model.Note.Length > 0, s_limit), "Copy Details said what it did.");
            string copied = model.Note;
            Task<string?> text = (window.Clipboard ?? throw new AssertFailedException("The window has no clipboard.")).TryGetTextAsync();
            Assert.IsTrue(BoardWindow.WaitFor(() => text.IsCompleted, s_limit), "The clipboard answered.");

            Click(Part<Button>(window, "OpenLogFolder"));
            Assert.IsTrue(BoardWindow.WaitFor(() => model.Note != copied, s_limit), "Open Log Folder said what it did.");
            bool visible = window.IsVisible && Part<TextBlock>(window, "Note").IsVisible;
            string opened = model.Note;
            window.Close();
            return (copied, text.Result ?? string.Empty, model.CopyText(), opened, visible);
        });

        Assert.AreEqual(UnexpectedErrorViewModel.DetailsCopiedText, copiedNote);
        Assert.AreEqual(expected, clipboard);
        CollectionAssert.AreEqual(new[] { "folder " + LogFolder }, open.Calls.ToArray());
        Assert.AreEqual(UnexpectedErrorViewModel.CouldNotOpenText + LogFolder, openNote);
        Assert.IsTrue(stillOpen);

        UnexpectedErrorViewModel busy = Model(canKeepWorking: true, unsaved: false);
        busy.CopyDetailsAsync(_ => throw new InvalidOperationException("busy")).GetAwaiter().GetResult();
        Assert.AreEqual(UnexpectedErrorViewModel.ClipboardBusyText, busy.Note);
    }

    // Done (#421): an error on the interface thread is handled, so the app
    // keeps running; its report is written; the window opens once, over the
    // main window, however many errors come while it shows; and when it
    // closes the keyboard is back where it was.
    [TestMethod]
    public void AHandledInterfaceErrorKeepsTheAppRunning()
    {
        var reports = new RecordingReports();
        var ended = new List<int>();
        (int written, int windowsWhileShown, string where, bool mainStillShown, string focusAfter, int opened) = Headless.Run(() =>
        {
            var main = new Window { Width = 600, Height = 400 };
            var button = new Button { Name = "Probe", Content = "Probe" };
            main.Content = new StackPanel { Children = { new Button { Name = "Other", Content = "Other" }, button } };
            main.Show();
            Dispatcher.UIThread.RunJobs();
            button.Focus(NavigationMethod.Tab);

            using var errors = new InterfaceErrors(() => main, ended.Add) { OpenActions = new RecordingOpenActions() };
            errors.HookOn(reports, () => ErrorScene.None);
            Dispatcher.UIThread.Post(() => throw new InvalidOperationException("The probe broke."));
            Dispatcher.UIThread.Post(() => throw new InvalidOperationException("The probe broke again."));
            Assert.IsTrue(BoardWindow.WaitFor(() => main.OwnedWindows.Count == 1 && reports.Written.Count == 2, s_limit), "The error window opened over the main window.");
            Dispatcher.UIThread.RunJobs();
            int count = main.OwnedWindows.Count;

            KeyDown(main.OwnedWindows[0], Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => errors.Handling is { IsShowing: false }, s_limit), "Keep Working ended the error's window.");
            Dispatcher.UIThread.RunJobs();
            return (reports.Written.Count, count, reports.Written[0].Where, main.IsVisible, NameOf(FocusWalk.Focused(main)), errors.Handling!.WindowsOpened);
        });

        Assert.AreEqual(2, written, "Both errors were reported.");
        Assert.AreEqual(1, windowsWhileShown, "One window for both.");
        Assert.AreEqual(1, opened);
        Assert.AreEqual("main window", where);
        Assert.IsTrue(mainStillShown, "PaperRoute kept running.");
        Assert.IsEmpty(ended, "Nothing ended the app.");
        Assert.AreEqual("Probe", focusAfter, "The keyboard went back where it was.");
    }

    // Once the hook is let go, the interface thread's errors are no longer
    // this path's (a test's own, or a check mode's, as before).
    [TestMethod]
    public void ALetGoHookTakesNoMoreErrors()
    {
        var reports = new RecordingReports();
        int reported = Headless.Run(() =>
        {
            var errors = new InterfaceErrors(() => null, _ => { });
            errors.HookOn(reports, () => ErrorScene.None);
            Assert.ThrowsExactly<InvalidOperationException>(() => errors.HookOn(reports, () => ErrorScene.None), "Hooked once.");
            errors.Dispose();
            var caught = new List<Exception>();
            void Catch(object? sender, DispatcherUnhandledExceptionEventArgs e)
            {
                caught.Add(e.Exception);
                e.Handled = true;
            }

            Dispatcher.UIThread.UnhandledException += Catch;
            try
            {
                Dispatcher.UIThread.Post(() => throw new InvalidOperationException("after"));
                Dispatcher.UIThread.RunJobs();
            }
            finally
            {
                Dispatcher.UIThread.UnhandledException -= Catch;
            }

            Assert.HasCount(1, caught, "The test's own handler had it.");
            return reports.Written.Count;
        });

        Assert.AreEqual(0, reported);
    }

    // What a screen reader meets, held to Expected/unexpected-error-tree.txt:
    // the window's name is its title and its help text the heading and the
    // message; the heading itself is left out (Raw).
    [TestMethod]
    public void TheUnexpectedErrorWindowsTreeIsUnchanged()
    {
        string text = Headless.Run(() =>
        {
            UnexpectedErrorWindow window = Show(Model(canKeepWorking: true, unsaved: true));
            string described = Describe(window, 6);
            window.Close();
            return described;
        });

        AccessibilityTreeTests.Compare("unexpected-error-tree", text);
    }

    [TestMethod]
    public void TheUnexpectedErrorWindowIsPicturedInLightAndDark()
    {
        foreach (ThemeCase theme in new[] { ThemeCase.Light, ThemeCase.Dark })
        {
            string path = Headless.Run(() =>
            {
                theme.Apply(Application.Current!);
                UnexpectedErrorWindow window = Show(Model(canKeepWorking: true, unsaved: true));
                Easing.WaitUntilSteady(window);
                string picture = Pictures.Save(window, "unexpected-error-" + theme.Name.ToLowerInvariant(), TestContext);
                window.Close();
                return picture;
            });

            Assert.IsTrue(File.Exists(path), $"No picture at {path}.");
        }
    }

    private static string LogFolder => Path.Combine("data-root", "logs");

    private static UnexpectedErrorViewModel Model(bool canKeepWorking, bool unsaved) =>
        new(new InvalidOperationException("The probe broke."), unsaved, LogFolder, canKeepWorking, "9.9.9", s_at);

    private static UnexpectedErrorWindow Show(UnexpectedErrorViewModel model, RecordingOpenActions? open = null)
    {
        var window = new UnexpectedErrorWindow(model, open ?? new RecordingOpenActions());
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static T Part<T>(Window window, string name)
        where T : Control =>
        window.GetVisualDescendants().OfType<T>().SingleOrDefault(control => control.Name == name)
        ?? throw new AssertFailedException($"The window has no {typeof(T).Name} named {name}.");

    private static void Click(Button button)
    {
        Assert.IsTrue(button.IsEffectivelyEnabled, $"{button.Name} is on.");
        button.Focus(NavigationMethod.Pointer);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    // Only the press of a key that closes its window (StartupFailureWindowTests.KeyDown).
    private static void KeyDown(TopLevel topLevel, Key key)
    {
        PhysicalKey physical = key switch
        {
            Key.Enter => PhysicalKey.Enter,
            Key.Escape => PhysicalKey.Escape,
            _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Only Enter and Esc close a window here."),
        };
        topLevel.KeyPress(key, RawInputModifiers.None, physical, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static string NameOf(object? focused) => focused switch
    {
        null => "(nothing)",
        Control { Name: { Length: > 0 } name } => name,
        _ => focused.GetType().Name,
    };

    private static IEnumerable<string> Texts(Window window) =>
        window.GetVisualDescendants().OfType<TextBlock>()
            .Where(block => block.IsEffectivelyVisible && !string.IsNullOrEmpty(block.Text))
            .Select(block => block is AccessText ? block.Text!.Replace("_", string.Empty, StringComparison.Ordinal) : block.Text!);

    // The string literals of one of today's files, read from the repository.
    private static string[] Literals(string file)
    {
        string path = Path.Combine(ReleaseMatrix.RepositoryRoot(), file);
        Assert.IsTrue(File.Exists(path), $"{path} was not found.");
        return [.. VbLiteral().Matches(File.ReadAllText(path)).Select(match => match.Value[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal))];
    }

    // StartupFailureWindowTests.Describe's form: the tree as a screen
    // reader's control view has it, then the Tab order.
    private static string Describe(Window window, int limit)
    {
        static string Clean(string? value) => (value ?? string.Empty)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\\', '/')
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

        var nodes = new List<(int Depth, AutomationPeer Peer, Control? Owner)>();
        Walk(ControlAutomationPeer.CreatePeerForElement(window), 0, nodes);
        IReadOnlyList<Control> stops = FocusWalk.Tab(window, limit);
        var places = new Dictionary<Control, int>(ReferenceEqualityComparer.Instance);
        for (int index = 0; index < stops.Count; index++)
        {
            places[stops[index]] = index + 1;
        }

        var text = new StringBuilder();
        text.Append("# tree\n");
        foreach ((int depth, AutomationPeer peer, Control? owner) in nodes)
        {
            bool tabStop = owner is not null && owner.Focusable && owner.IsTabStop;
            string place = owner is not null && places.TryGetValue(owner, out int at) ? at.ToString(CultureInfo.InvariantCulture) : "-";
            text.Append(new string(' ', depth * 2))
                .Append(peer.GetAutomationControlType())
                .Append(" | name=\"").Append(Clean(peer.GetName())).Append('"')
                .Append(" | help=\"").Append(Clean(peer.GetHelpText())).Append('"')
                .Append(" | id=\"").Append(Clean(peer.GetAutomationId())).Append('"')
                .Append(" | tabstop=").Append(tabStop ? "yes" : "no")
                .Append(" | tab=").Append(place)
                .Append('\n');
        }

        text.Append(CultureInfo.InvariantCulture, $"# tab order (up to {limit} stops)\n");
        for (int index = 0; index < stops.Count; index++)
        {
            Control stop = stops[index];
            AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(stop);
            text.Append(CultureInfo.InvariantCulture, $"{index + 1} | {stop.GetType().Name} | {peer.GetAutomationControlType()} | name=\"{Clean(peer.GetName())}\" | id=\"{Clean(peer.GetAutomationId())}\"\n");
        }

        return text.ToString();
    }

    private static void Walk(AutomationPeer peer, int depth, List<(int, AutomationPeer, Control?)> nodes)
    {
        bool shown = peer.IsControlElement();
        if (shown)
        {
            nodes.Add((depth, peer, (peer as ControlAutomationPeer)?.Owner));
        }

        foreach (AutomationPeer child in peer.GetChildren())
        {
            Walk(child, shown ? depth + 1 : depth, nodes);
        }
    }

    [GeneratedRegex("\"(?:[^\"]|\"\")*\"", RegexOptions.CultureInvariant)]
    private static partial Regex VbLiteral();
}
