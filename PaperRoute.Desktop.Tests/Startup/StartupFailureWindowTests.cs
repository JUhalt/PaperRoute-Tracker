using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Startup;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Startup;

// "PaperRoute could not start" and the one Restore confirmation as windows
// (start-up design 3.2 rows 20 to 31, 5.2, 5.4 and 6; build 6 F2), headless:
// today's words, keys, focus and Tab order; the status line; the window
// usable while the picker waits; and folders and links opened through the
// window's own launcher, never the core's. The model under the windows is
// F1's (StartupFailureModelTests). The recovery, the picker and what opens
// folders and links are stand-ins: no file of a library is touched, and no
// picker, folder or browser is opened.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed partial class StartupFailureWindowTests : StorageCheckedTests
{
    // A bound on a wait that only a failure reaches.
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(30);

    // The window's buttons, by name, in the Tab order of start-up design 6.
    private static readonly string[] s_buttons = ["UsePreviousSave", "RestoreFromBackup", "CopyDetails", "OpenDataFolder", "CloseButton"];

    public TestContext TestContext { get; set; } = null!;

    // Every fixed text the two windows show, and the words of the status
    // lines, against the string literals of today's StartupFailureForm.vb
    // (and DiagnosticsForm.vb, whose OpenFolder said that the data folder did
    // not open), copied to the test output as text. The failure's own words
    // (its heading, explanation and details) are the model's, which
    // StartupFailureTextsMatchTodays compares; a backup's facts are the
    // core's (DescribeOrigin) after today's labels. Only the words listed as
    // new may differ, and each of them must really be new.
    [TestMethod]
    public void TheWindowsWordsAreTodays()
    {
        string[] today = Literals("StartupFailureForm.vb");
        string[] diagnostics = Literals("DiagnosticsForm.vb");

        // New, with why: the picker no longer holds the window (design 3.2
        // row 28); today a failed link showed only the error's own message;
        // today's question was a message box, whose Yes and No were the system's.
        string[] newWords = [StartupFailureViewModel.ChoosingABackup, StartupFailureViewModel.CouldNotOpenTheGuideLink, "Yes", "No"];

        using var recovery = new FakeStartupRecovery();
        (List<string> failureTexts, List<string> confirmationTexts) = Headless.Run(() =>
        {
            StartupFailureWindow window = Show(recovery);
            var model = (StartupFailureViewModel)window.DataContext!;
            List<string> shown = [window.Title ?? string.Empty, .. Texts(window), AutomationProperties.GetName(Part<TextBox>(window, "Details")) ?? string.Empty];
            shown.RemoveAll(text => text == model.Heading || text == model.Explanation || text == model.Details);
            window.Close();

            var confirmation = new RestoreConfirmationWindow(new RestoreConfirmationViewModel(StartupFailureSurfaces.ExampleBackup()));
            confirmation.Show();
            Dispatcher.UIThread.RunJobs();
            var asked = (RestoreConfirmationViewModel)confirmation.DataContext!;
            List<string> question = [confirmation.Title ?? string.Empty, .. Texts(confirmation)];
            question.Remove(asked.Origin);
            confirmation.Close();
            return (shown, question.Select(LabelOf).ToList());
        });

        foreach (string expected in new[] { "PaperRoute could not start", "Recovering your library (User Guide)", "Technical details", "Use the Previous Save", "Restore From Backup...", "Copy Details", "Open Data Folder", "Close" })
        {
            CollectionAssert.Contains(failureTexts, expected, $"The failure window shows \"{expected}\".");
        }

        foreach (string expected in new[] { "Restore this backup?", "Manuscripts: ", "Submissions: ", "Managed files: ", RestoreConfirmationViewModel.WhatARestoreReplaces, "Yes", "No" })
        {
            CollectionAssert.Contains(confirmationTexts, expected, $"The confirmation shows \"{expected}\".");
        }

        var problems = new List<string>();
        foreach (string text in failureTexts.Concat(confirmationTexts).Distinct(StringComparer.Ordinal))
        {
            if (!today.Contains(text, StringComparer.Ordinal) && !newWords.Contains(text, StringComparer.Ordinal))
            {
                problems.Add($"\"{text}\" is shown, and is neither one of today's texts in StartupFailureForm.vb nor a word listed as new.");
            }
        }

        foreach ((string name, string text, string[] source, string file) in new[]
        {
            (nameof(StartupFailureViewModel.GuideLinkText), StartupFailureViewModel.GuideLinkText, today, "StartupFailureForm.vb"),
            (nameof(StartupFailureViewModel.DetailsCopied), StartupFailureViewModel.DetailsCopied, today, "StartupFailureForm.vb"),
            (nameof(StartupFailureViewModel.CouldNotCopy), StartupFailureViewModel.CouldNotCopy, today, "StartupFailureForm.vb"),
            (nameof(StartupFailureViewModel.CouldNotOpenTheDataFolder), StartupFailureViewModel.CouldNotOpenTheDataFolder, diagnostics, "DiagnosticsForm.vb"),
        })
        {
            if (!source.Contains(text, StringComparer.Ordinal))
            {
                problems.Add($"{name} is \"{text}\", which is not one of today's texts in {file}.");
            }
        }

        foreach (string word in newWords.Where(word => today.Contains(word, StringComparer.Ordinal)))
        {
            problems.Add($"\"{word}\" is listed as new, but StartupFailureForm.vb has it today.");
        }

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // Start-up design 6: the explanation has the keyboard first, and shows
    // it, so a screen reader hears the window, the heading and the
    // explanation before any button. Today's window gave it to Technical
    // details (StartupFailureForm.vb:358-361).
    [TestMethod]
    public void TheFailureWindowOpensWithFocusOnTheExplanation()
    {
        using var recovery = new FakeStartupRecovery();
        (string focused, bool visible, bool tabStop, int headingLevel, AccessibilityView titleView) = Headless.Run(() =>
        {
            StartupFailureWindow window = Show(recovery);
            SelectableTextBlock explanation = Part<SelectableTextBlock>(window, "Explanation");
            string name = NameOf(FocusWalk.Focused(window));
            bool shown = explanation.Classes.Contains(":focus-visible");
            bool stop = explanation.Focusable && KeyboardNavigation.GetIsTabStop(explanation);
            int level = AutomationProperties.GetHeadingLevel(Part<TextBlock>(window, "Heading"));
            AccessibilityView view = AutomationProperties.GetAccessibilityView(Part<TextBlock>(window, "TitleText"));
            window.Close();
            return (name, shown, stop, level, view);
        });

        Assert.AreEqual("Explanation", focused, "The keyboard is first on the explanation.");
        Assert.IsTrue(visible, "The explanation shows that it has the keyboard.");
        Assert.IsTrue(tabStop, "Tab comes back to the explanation.");
        Assert.AreEqual(1, headingLevel, "What failed is a heading at level 1.");
        Assert.AreEqual(AccessibilityView.Raw, titleView, "The title, which repeats the window's name, is left out of a screen reader's view, so the heading comes first.");
    }

    // Close is the window's Enter and Esc, as today's AcceptButton and
    // CancelButton (StartupFailureForm.vb:458-459), from the first focus and
    // from Technical details; each closes without recovering.
    [TestMethod]
    public void EnterClosesAndEscCloses()
    {
        foreach ((Key key, string from) in new[] { (Key.Enter, "Explanation"), (Key.Escape, "Explanation"), (Key.Enter, "Details"), (Key.Escape, "Details") })
        {
            using var recovery = new FakeStartupRecovery();
            (bool closed, bool answered, bool recovered) = Headless.Run(() =>
            {
                StartupFailureWindow window = Show(recovery);
                bool closed = false;
                window.Closed += (_, _) => closed = true;
                if (from == "Details")
                {
                    Assert.IsTrue(Part<TextBox>(window, "Details").Focus(NavigationMethod.Tab), "Technical details takes the keyboard.");
                    Dispatcher.UIThread.RunJobs();
                }

                Assert.AreEqual(from, NameOf(FocusWalk.Focused(window)), "The keyboard is where the case starts.");
                KeyDown(window, key);
                return (closed, window.Answer.IsCompleted, window.Answer.IsCompleted && window.Answer.Result);
            });

            Assert.IsTrue(closed, $"{key} from {from} closes the window.");
            Assert.IsTrue(answered, $"{key} from {from}: the window answers once closed.");
            Assert.IsFalse(recovered, $"{key} from {from}: closed without recovering.");
            Assert.IsEmpty(recovery.Log.Names, $"{key} from {from} recovers nothing.");
        }
    }

    // Tab visits the explanation, Technical details, the guide link, the
    // offers when shown, Copy Details, Open Data Folder and Close, in that
    // order, and comes round to the explanation (start-up design 6). Today's
    // order was Technical details, the link, then Close, Copy Details, Open
    // Data Folder, Restore From Backup... and Use the Previous Save, right to
    // left across the buttons (StartupFailureForm.vb:415-446).
    [TestMethod]
    public void TabVisitsEveryActionInOrder()
    {
        string[] withOffers = ["Details", "GuideLink", "UsePreviousSave", "RestoreFromBackup", "CopyDetails", "OpenDataFolder", "CloseButton", "Explanation"];
        string[] withoutOffers = ["Details", "GuideLink", "CopyDetails", "OpenDataFolder", "CloseButton", "Explanation"];

        foreach ((string state, FakeStartupRecovery recovery, StartupFailure failure, string[] expected) in new[]
        {
            ("both offers", new FakeStartupRecovery(), StartupFailureSurfaces.DamagedMarker(), withOffers),
            ("a newer library", new FakeStartupRecovery { PreviousSaveValid = false, FromANewerPaperRoute = true }, StartupFailureSurfaces.NewerMarker(), withoutOffers),
        })
        {
            using (recovery)
            {
                string[] stops = Headless.Run(() =>
                {
                    StartupFailureWindow window = Show(recovery, failure: failure);
                    string[] names = [.. FocusWalk.Tab(window, 20).Select(stop => stop.Name ?? stop.GetType().Name)];
                    window.Close();
                    return names;
                });

                CollectionAssert.AreEqual(expected, stops, $"{state}: Tab visited {string.Join(", ", stops)}.");
            }
        }
    }

    // The status line is read out as it changes, without taking the
    // keyboard (LiveSetting Polite, start-up design 6), and it is hidden
    // while it has nothing to say. It says what Copy Details did (and the
    // details are on the clipboard), that the window waits for the picker,
    // and that the backup is being read.
    [TestMethod]
    public void StatusLinesArePolite()
    {
        using var recovery = new FakeStartupRecovery();
        recovery.HoldInspection();
        var picker = new TaskCompletionSource<string?>();
        var said = new List<(string Text, bool Shown, AutomationLiveSetting Live)>();
        (bool hiddenAtFirst, string? copied, string expectedCopy) = Headless.Run(() =>
        {
            StartupFailureWindow window = Show(recovery, _ => picker.Task);
            var model = (StartupFailureViewModel)window.DataContext!;
            TextBlock status = Part<TextBlock>(window, "Status");
            bool hidden = !status.IsEffectivelyVisible;
            void Read() => said.Add((status.Text ?? string.Empty, status.IsEffectivelyVisible, AutomationProperties.GetLiveSetting(status)));

            Click(Part<Button>(window, "CopyDetails"));
            Assert.IsTrue(BoardWindow.WaitFor(() => model.Status.Length > 0, s_limit), "Copy Details said what it did.");
            Read();
            Task<string?> clipboard = (window.Clipboard ?? throw new AssertFailedException("The window has no clipboard.")).TryGetTextAsync();
            Assert.IsTrue(BoardWindow.WaitFor(() => clipboard.IsCompleted, s_limit), "The clipboard answered.");

            Click(Part<Button>(window, "RestoreFromBackup"));
            Read();
            picker.SetResult("backup.zip");
            Assert.IsTrue(BoardWindow.WaitFor(() => model.IsWorking, s_limit), "The backup is being read.");
            Read();
            recovery.ReleaseInspection();
            Assert.IsTrue(BoardWindow.WaitFor(() => window.OwnedWindows.Count == 1, s_limit), "The confirmation was asked.");
            KeyDown(window.OwnedWindows[0], Key.Escape);
            Assert.IsTrue(BoardWindow.WaitFor(() => window.OwnedWindows.Count == 0 && !model.IsWorking, s_limit), "No changed nothing.");
            window.Close();
            return (hidden, clipboard.Result, model.CopyText());
        });

        Assert.IsTrue(hiddenAtFirst, "With nothing to say, the status line is hidden.");
        Assert.AreEqual(expectedCopy, copied, "Copy Details put the model's copy text on the clipboard.");
        string[] expected = [StartupFailureViewModel.DetailsCopied, StartupFailureViewModel.ChoosingABackup, StartupFailureViewModel.ReadingTheBackup];
        CollectionAssert.AreEqual(expected, said.Select(line => line.Text).ToList(), "What the status line said, in order.");
        foreach ((string text, bool shown, AutomationLiveSetting live) in said)
        {
            Assert.IsTrue(shown, $"\"{text}\" is shown.");
            Assert.AreEqual(AutomationLiveSetting.Polite, live, $"\"{text}\" is read out politely.");
        }
    }

    // Enter cannot recover by habit (start-up design 6): Use the Previous
    // Save is shown but never has the keyboard first, so Enter closes and
    // puts nothing in place.
    [TestMethod]
    public void UsePreviousSaveIsNeverFirstFocus()
    {
        using var recovery = new FakeStartupRecovery();
        (bool offered, string focused, bool closed, bool recovered) = Headless.Run(() =>
        {
            StartupFailureWindow window = Show(recovery);
            bool shown = Part<Button>(window, "UsePreviousSave").IsEffectivelyVisible;
            string name = NameOf(FocusWalk.Focused(window));
            KeyDown(window, Key.Enter);
            return (shown, name, window.Answer.IsCompleted, window.Answer.IsCompleted && window.Answer.Result);
        });

        Assert.IsTrue(offered, "The previous save is offered.");
        Assert.AreNotEqual("UsePreviousSave", focused, "Use the Previous Save does not have the keyboard first.");
        Assert.IsTrue(closed, "Enter closed the window.");
        Assert.IsFalse(recovered, "Enter recovered nothing.");
        Assert.IsEmpty(recovery.Log.Names, "The previous save was not put in place.");
    }

    // The working state (start-up design 3.2 row 29; StartupFailureForm.vb:
    // 706-773): while the backup is read every button is off, and a close is
    // refused, the window's own (the title bar's) and Enter's and Esc's;
    // once the work ends the offer has the keyboard back and Close works.
    [TestMethod]
    public void CloseIsRefusedWhileTheWindowWorks()
    {
        using var recovery = new FakeStartupRecovery();
        recovery.HoldInspection();
        (string[] onWhileWorking, bool openAfterCloses, bool answeredWhileWorking, string focusAfter, bool closedAtLast, bool recovered) = Headless.Run(() =>
        {
            StartupFailureWindow window = Show(recovery, _ => Task.FromResult<string?>("backup.zip"));
            var model = (StartupFailureViewModel)window.DataContext!;
            Click(Part<Button>(window, "RestoreFromBackup"));
            Assert.IsTrue(model.IsWorking, "The backup is being read.");
            Assert.IsTrue(recovery.InspectionStarted.Wait(s_limit), "The reading began on its worker.");

            string[] on = [.. s_buttons.Where(name => Part<Button>(window, name).IsEffectivelyEnabled)];
            window.Close();
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(window.IsVisible, "The window's own close was refused while the backup was read.");
            Keyboard.Press(window, Key.Escape);
            Keyboard.Press(window, Key.Enter);
            bool open = window.IsVisible;
            bool answered = window.Answer.IsCompleted;

            recovery.ReleaseInspection();
            Assert.IsTrue(BoardWindow.WaitFor(() => window.OwnedWindows.Count == 1, s_limit), "The confirmation was asked.");
            KeyDown(window.OwnedWindows[0], Key.Escape);
            Assert.IsTrue(BoardWindow.WaitFor(() => window.OwnedWindows.Count == 0 && !model.IsWorking, s_limit), "No changed nothing, and the work is over.");
            string focus = NameOf(FocusWalk.Focused(window));

            window.Close();
            Dispatcher.UIThread.RunJobs();
            return (on, open, answered, focus, !window.IsVisible && window.Answer.IsCompleted, window.Answer.IsCompleted && window.Answer.Result);
        });

        Assert.IsEmpty(onWhileWorking, "Every button is off while the backup is read: " + string.Join(", ", onWhileWorking));
        Assert.IsTrue(openAfterCloses, "A close, Esc and Enter were refused while the backup was read.");
        Assert.IsFalse(answeredWhileWorking, "The window did not answer while it worked.");
        Assert.AreEqual("RestoreFromBackup", focusAfter, "Restore From Backup... has the keyboard back once the work ends.");
        Assert.IsTrue(closedAtLast, "Close works once the work ends.");
        Assert.IsFalse(recovered, "Nothing was recovered.");
        CollectionAssert.AreEqual(new[] { "inspect backup.zip" }, recovery.Log.Names, "The backup was read, and not restored.");
    }

    // The one Restore confirmation has No first (start-up design 6; a change
    // the maintainer accepted: today's box had Yes, StartupFailureForm.vb:
    // 801-807), so Enter restores nothing. Yes, chosen on purpose, restores:
    // the window says so, and Close has the keyboard to go on.
    [TestMethod]
    public void TheRestoreConfirmationFocusesNo()
    {
        using var refused = new FakeStartupRecovery();
        (string focused, bool shownFocused, string? title, bool recoveredByEnter) = Headless.Run(() =>
        {
            StartupFailureWindow window = Show(refused, _ => Task.FromResult<string?>("backup.zip"));
            var model = (StartupFailureViewModel)window.DataContext!;
            Click(Part<Button>(window, "RestoreFromBackup"));
            Assert.IsTrue(BoardWindow.WaitFor(() => window.OwnedWindows.Count == 1, s_limit), "The confirmation was asked.");
            Window confirmation = window.OwnedWindows[0];
            Assert.IsInstanceOfType<RestoreConfirmationWindow>(confirmation, "The confirmation is the one Restore confirmation.");
            object? first = FocusWalk.Focused(confirmation);
            bool shown = first is Control { Classes: var classes } && classes.Contains(":focus-visible");
            string? name = confirmation.Title;
            KeyDown(confirmation, Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => window.OwnedWindows.Count == 0 && !model.IsWorking, s_limit), "Enter answered the confirmation.");
            bool recovered = model.Recovered;
            window.Close();
            return (NameOf(first), shown, name, recovered);
        });

        Assert.AreEqual("No", focused, "No has the keyboard when the confirmation opens.");
        Assert.IsTrue(shownFocused, "No shows that it has the keyboard.");
        Assert.AreEqual(RestoreConfirmationViewModel.Question, title, "The confirmation's window is named by its question.");
        Assert.IsFalse(recoveredByEnter, "Enter on the confirmation restored nothing.");
        CollectionAssert.AreEqual(new[] { "inspect backup.zip" }, refused.Log.Names, "Enter pressed No: the backup was read and not restored.");

        using var confirmed = new FakeStartupRecovery();
        (bool recovered, string status, string focusAfter) = Headless.Run(() =>
        {
            StartupFailureWindow window = Show(confirmed, _ => Task.FromResult<string?>("backup.zip"));
            var model = (StartupFailureViewModel)window.DataContext!;
            Click(Part<Button>(window, "RestoreFromBackup"));
            Assert.IsTrue(BoardWindow.WaitFor(() => window.OwnedWindows.Count == 1, s_limit), "The confirmation was asked.");
            Window confirmation = window.OwnedWindows[0];
            Keyboard.Press(confirmation, Key.Tab, RawInputModifiers.Shift);
            Assert.AreEqual("Yes", NameOf(FocusWalk.Focused(confirmation)), "Shift+Tab reaches Yes.");
            KeyDown(confirmation, Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => model.Recovered, s_limit), "Yes restored the backup.");
            Dispatcher.UIThread.RunJobs();
            string focus = NameOf(FocusWalk.Focused(window));
            string line = Part<TextBlock>(window, "Status").Text ?? string.Empty;
            window.Close();
            return (model.Recovered, line, focus);
        });

        Assert.IsTrue(recovered, "Yes restored the backup.");
        Assert.AreEqual("PaperRoute restored 3 manuscripts from the backup.", status, "The status line says what was put in place.");
        Assert.AreEqual("CloseButton", focusAfter, "Close has the keyboard, to go on with the recovered library.");
        CollectionAssert.AreEqual(new[] { "inspect backup.zip", "restore backup.zip" }, confirmed.Log.Names);
    }

    // The confirmation's content is today's question, line for line
    // (StartupFailureForm.vb:782-795; start-up design 3.2 row 27): the
    // question, the backup's origin (its date and the PaperRoute that made
    // it, #115), its counts of manuscripts, submissions and managed files,
    // and what a restore replaces; then Yes and No. Its help text is the
    // same below the question, for a screen reader.
    [TestMethod]
    public void TheRestoreConfirmationShowsOriginAndCounts()
    {
        var backup = new BackupInspection
        {
            ManuscriptCount = 3,
            SubmissionCount = 5,
            ManagedFileCount = 2,
            DecisionCount = 4,
            CreatedUtc = new DateTime(2026, 11, 14, 15, 30, 0, DateTimeKind.Utc),
            AppVersion = "1.0.1",
        };
        (string[] shown, string? help) = Headless.Run(() =>
        {
            var confirmation = new RestoreConfirmationWindow(new RestoreConfirmationViewModel(backup));
            confirmation.Show();
            Dispatcher.UIThread.RunJobs();
            string[] texts = [.. Texts(confirmation)];
            string? described = AutomationProperties.GetHelpText(confirmation);
            confirmation.Close();
            return (texts, described);
        });

        // Today's question, built as StartupFailureForm.ConfirmRestore builds it, without its blank lines.
        string question =
            "Restore this backup?" + Environment.NewLine + Environment.NewLine +
            backup.DescribeOrigin() + Environment.NewLine +
            "Manuscripts: " + backup.ManuscriptCount.ToString(CultureInfo.CurrentCulture) + Environment.NewLine +
            "Submissions: " + backup.SubmissionCount.ToString(CultureInfo.CurrentCulture) + Environment.NewLine +
            "Managed files: " + backup.ManagedFileCount.ToString(CultureInfo.CurrentCulture) + Environment.NewLine + Environment.NewLine +
            "This replaces your library files and the PaperRoute Library folder. A ZIP of them as they are now goes into the backups folder first.";
        string[] todays = question.Split(Environment.NewLine).Where(line => line.Length > 0).ToArray();
        string[] lines = shown.Take(shown.Length - 2).SelectMany(text => text.Split(Environment.NewLine)).ToArray();
        CollectionAssert.AreEqual(todays, lines, "The confirmation says today's question, line for line:" + Environment.NewLine + string.Join(Environment.NewLine, lines));
        CollectionAssert.AreEqual(new[] { "Yes", "No" }, shown.Skip(shown.Length - 2).ToArray(), "Then Yes and No, in that order.");
        StringAssert.Contains(string.Join(Environment.NewLine, lines), "Created: ", "The origin gives the backup's date.");
        StringAssert.Contains(string.Join(Environment.NewLine, lines), "PaperRoute version: 1.0.1", "The origin gives the PaperRoute that made it.");
        Assert.AreEqual(string.Join(Environment.NewLine, todays.Skip(1)), help, "The window's help text is what it says below the question.");
    }

    // Today's frames (StartupFailureForm.vb:294-297 and its message box):
    // the failure window may be resized but has neither a minimize nor a
    // maximize button; the confirmation, a message box's frame, has neither
    // and is not resized.
    [TestMethod]
    public void TheWindowsHaveTodaysFrames()
    {
        using var recovery = new FakeStartupRecovery();
        ((bool Resize, bool Minimize, bool Maximize) failure, (bool Resize, bool Minimize, bool Maximize) confirmation) = Headless.Run(() =>
        {
            StartupFailureWindow window = Show(recovery);
            var failureFrame = (window.CanResize, window.CanMinimize, window.CanMaximize);
            window.Close();
            var restore = new RestoreConfirmationWindow(new RestoreConfirmationViewModel(recovery.Inspection));
            restore.Show();
            Dispatcher.UIThread.RunJobs();
            var confirmationFrame = (restore.CanResize, restore.CanMinimize, restore.CanMaximize);
            restore.Close();
            return (failureFrame, confirmationFrame);
        });

        Assert.AreEqual((true, false, false), failure, "The failure window: resizable, no minimize, no maximize.");
        Assert.AreEqual((false, false, false), confirmation, "The confirmation: not resizable, no minimize, no maximize.");
    }

    // Yes and No have access keys (start-up design 5.4 and 6): Alt+Y
    // restores and Alt+N restores nothing, wherever the keyboard is. The
    // key's symbol goes with it, as a real keyboard sends it, since the
    // access keys are matched by symbol.
    [TestMethod]
    public void TheRestoreConfirmationAnswersItsAccessKeys()
    {
        foreach ((Key key, PhysicalKey physical, string symbol, bool restores) in new[]
        {
            (Key.Y, PhysicalKey.Y, "y", true),
            (Key.N, PhysicalKey.N, "n", false),
        })
        {
            using var recovery = new FakeStartupRecovery();
            (bool answered, bool recovered) = Headless.Run(() =>
            {
                StartupFailureWindow window = Show(recovery, _ => Task.FromResult<string?>("backup.zip"));
                var model = (StartupFailureViewModel)window.DataContext!;
                Click(Part<Button>(window, "RestoreFromBackup"));
                Assert.IsTrue(BoardWindow.WaitFor(() => window.OwnedWindows.Count == 1, s_limit), "The confirmation was asked.");
                Window confirmation = window.OwnedWindows[0];
                confirmation.KeyPress(Key.LeftAlt, RawInputModifiers.Alt, PhysicalKey.AltLeft, null);
                confirmation.KeyPress(key, RawInputModifiers.Alt, physical, symbol);
                Dispatcher.UIThread.RunJobs();
                bool closedByKey = window.OwnedWindows.Count == 0;
                if (closedByKey)
                {
                    Assert.IsTrue(BoardWindow.WaitFor(() => !model.IsWorking && (model.Recovered || model.CanRecover), s_limit), "The answer's work ended.");
                }
                else
                {
                    KeyDown(confirmation, Key.Escape);
                }

                bool result = model.Recovered;
                window.Close();
                return (closedByKey, result);
            });

            Assert.IsTrue(answered, $"Alt+{symbol.ToUpperInvariant()} answered the confirmation.");
            Assert.AreEqual(restores, recovered, $"Alt+{symbol.ToUpperInvariant()} {(restores ? "restored" : "restored nothing")}.");
            string[] expected = restores ? ["inspect backup.zip", "restore backup.zip"] : ["inspect backup.zip"];
            CollectionAssert.AreEqual(expected, recovery.Log.Names, $"Alt+{symbol.ToUpperInvariant()}: what was read and restored.");
        }
    }

    // Use the Previous Save through the window (start-up design 3.2 row 26):
    // once it succeeds the status line says what it put in place, the offers
    // are off, Close has the keyboard and Enter goes on with the recovered
    // library; one that fails says why, and the offer keeps the keyboard.
    [TestMethod]
    public void UsePreviousSaveSaysWhatItPutInPlace()
    {
        using var succeeds = new FakeStartupRecovery();
        (string status, string focus, bool offerOn, bool closed, bool answer) = Headless.Run(() =>
        {
            StartupFailureWindow window = Show(succeeds);
            Click(Part<Button>(window, "UsePreviousSave"));
            string line = Part<TextBlock>(window, "Status").Text ?? string.Empty;
            string focused = NameOf(FocusWalk.Focused(window));
            bool on = Part<Button>(window, "UsePreviousSave").IsEffectivelyEnabled;
            KeyDown(window, Key.Enter);
            return (line, focused, on, !window.IsVisible, window.Answer.IsCompleted && window.Answer.Result);
        });

        Assert.AreEqual(StartupFailureViewModel.PreviousSaveInPlace + ".", status, "The status line says what was put in place.");
        Assert.AreEqual("CloseButton", focus, "Close has the keyboard, to go on with the recovered library.");
        Assert.IsFalse(offerOn, "Use the Previous Save is off once it succeeded.");
        Assert.IsTrue(closed, "Enter closed the window.");
        Assert.IsTrue(answer, "The window answered that the library was recovered.");
        CollectionAssert.AreEqual(new[] { "use-previous-save" }, succeeds.Log.Names);

        const string because = "The file is in use by another program.";
        using var fails = new FakeStartupRecovery { UsePreviousSaveThrows = new IOException(because) };
        (string failedStatus, string failedFocus, bool stillOn, bool recovered) = Headless.Run(() =>
        {
            StartupFailureWindow window = Show(fails);
            var model = (StartupFailureViewModel)window.DataContext!;
            Click(Part<Button>(window, "UsePreviousSave"));
            var result = (Part<TextBlock>(window, "Status").Text ?? string.Empty, NameOf(FocusWalk.Focused(window)),
                Part<Button>(window, "UsePreviousSave").IsEffectivelyEnabled, model.Recovered);
            window.Close();
            return result;
        });

        Assert.AreEqual(because, failedStatus, "The status line says why the previous save was not put in place.");
        Assert.AreEqual("UsePreviousSave", failedFocus, "The offer keeps the keyboard.");
        Assert.IsTrue(stillOn, "The offer is still on.");
        Assert.IsFalse(recovered, "Nothing was recovered.");
    }

    // Start-up design 3.2 row 28: on the Intel runner such a picker never
    // returned (#451), so while the picker waits the window stays usable:
    // the status line says so, the offers are off, Copy Details works, and
    // Close closes. A picker that answers after the window closed reads
    // nothing. The picker here is a stand-in that never returns.
    [TestMethod]
    public void TheWindowStaysUsableWhileThePickerWaits()
    {
        using var recovery = new FakeStartupRecovery();

        // Held, so a late answer that went on would still be reading when
        // the test looks: the working state then shows it on this thread,
        // whenever the worker runs.
        recovery.HoldInspection();
        var never = new TaskCompletionSource<string?>();
        (string waiting, string[] on, string copied, bool closed, bool recovered, bool workingAfterLate, string statusAfterLate) = Headless.Run(() =>
        {
            StartupFailureWindow window = Show(recovery, _ => never.Task);
            var model = (StartupFailureViewModel)window.DataContext!;
            Click(Part<Button>(window, "RestoreFromBackup"));
            string status = model.Status;
            string[] enabled = [.. s_buttons.Where(name => Part<Button>(window, name).IsEffectivelyEnabled)];

            Click(Part<Button>(window, "CopyDetails"));
            Assert.IsTrue(BoardWindow.WaitFor(() => model.Status != status, s_limit), "Copy Details answered while the picker waits.");
            string afterCopy = model.Status;

            Click(Part<Button>(window, "CloseButton"));
            Dispatcher.UIThread.RunJobs();
            bool shut = !window.IsVisible && window.Answer.IsCompleted;

            // The picker answers late: nothing is read.
            never.SetResult("late.zip");
            Dispatcher.UIThread.RunJobs();
            return (status, enabled, afterCopy, shut, window.Answer.IsCompleted && window.Answer.Result, model.IsWorking, model.Status);
        });

        Assert.AreEqual(StartupFailureViewModel.ChoosingABackup, waiting, "The status line says the window waits for the picker.");
        CollectionAssert.AreEqual(new[] { "CopyDetails", "OpenDataFolder", "CloseButton" }, on, "While the picker waits, the offers are off and the rest are on.");
        Assert.AreEqual(StartupFailureViewModel.DetailsCopied, copied, "Copy Details worked while the picker waits.");
        Assert.IsTrue(closed, "Close closed the window while the picker waits.");
        Assert.IsFalse(recovered, "Nothing was recovered.");
        Assert.IsFalse(workingAfterLate, "The late answer started no reading.");
        Assert.AreNotEqual(StartupFailureViewModel.ReadingTheBackup, statusAfterLate, "The late answer said nothing of a reading.");
        Assert.IsEmpty(recovery.Log.Names, "Nothing was read, the late answer included.");
    }

    // A picker that fails (on Linux a missing portal, say, or a window it
    // cannot be asked over) does not end the process: the status line says
    // the failure's own message, as today's boxes did, the offer is on again
    // and has the keyboard back, the window stays open, and nothing is read.
    // Both ways a picker fails are tried: it throws when asked, and it
    // answers with a fault.
    [TestMethod]
    public void APickerThatFailsSaysWhyAndTheWindowStaysOpen()
    {
        const string because = "No file chooser portal is running.";
        foreach ((string way, Func<TopLevel, Task<string?>> picker) in new (string, Func<TopLevel, Task<string?>>)[]
        {
            ("throws", _ => throw new InvalidOperationException(because)),
            ("faults", _ => Task.FromException<string?>(new InvalidOperationException(because))),
        })
        {
            using var recovery = new FakeStartupRecovery();
            (bool open, string status, bool offerOn, string focus, bool working) = Headless.Run(() =>
            {
                StartupFailureWindow window = Show(recovery, picker);
                var model = (StartupFailureViewModel)window.DataContext!;
                Click(Part<Button>(window, "RestoreFromBackup"));
                Dispatcher.UIThread.RunJobs();
                var result = (window.IsVisible && !window.Answer.IsCompleted, model.Status,
                    Part<Button>(window, "RestoreFromBackup").IsEffectivelyEnabled, NameOf(FocusWalk.Focused(window)), model.IsWorking);
                window.Close();
                return result;
            });

            Assert.IsTrue(open, $"A picker that {way}: the window stays open.");
            Assert.AreEqual(because, status, $"A picker that {way}: the status line says why.");
            Assert.IsTrue(offerOn, $"A picker that {way}: Restore From Backup... is on again.");
            Assert.AreEqual("RestoreFromBackup", focus, $"A picker that {way}: the offer has the keyboard back.");
            Assert.IsFalse(working, $"A picker that {way}: nothing is being read.");
            Assert.IsEmpty(recovery.Log.Names, $"A picker that {way}: nothing was read or restored.");
        }
    }

    // Start-up design 2.3 (M4) and 5.2: Open Data Folder and the guide link
    // go through IOpenActions, never the core's launcher (which off Windows
    // only throws), with the failure's folder and master's guide at
    // "Recovering your library"; an answer of false, or a throw, puts a
    // sentence in the status line and throws nothing. The window's own
    // implementation, LauncherOpenActions, goes through the window's
    // launcher: a headless window has none of its own, so it answers false
    // and opens nothing (TopLevel.cs:535 at Avalonia 12.1.6), after making
    // the folder as today does.
    [TestMethod]
    public void EachOpenButtonCallsTheLauncherAndAFailureShowsTheStatusLine()
    {
        StartupFailure failure = StartupFailureSurfaces.DamagedMarker();
        string because = "Access to the path is denied.";
        (string Name, bool Opens, Exception? Throws, string Folder, string Link)[] cases =
        [
            ("opened", true, null, string.Empty, string.Empty),
            ("not opened", false, null, StartupFailureViewModel.CouldNotOpenTheDataFolder, StartupFailureViewModel.CouldNotOpenTheGuideLink),
            ("a throw", true, new UnauthorizedAccessException(because), StartupFailureViewModel.CouldNotOpenTheDataFolder + " " + because, StartupFailureViewModel.CouldNotOpenTheGuideLink + " " + because),
        ];

        ILauncher before = PlatformServices.Launcher;
        var core = new RecordingCoreLauncher();
        PlatformServices.Launcher = core;
        try
        {
            foreach ((string name, bool opens, Exception? throws, string folderSays, string linkSays) in cases)
            {
                var open = new RecordingOpenActions { Opens = opens, Throws = throws };
                using var recovery = new FakeStartupRecovery();
                (string folder, bool folderShown, string link, bool linkShown) = Headless.Run(() =>
                {
                    StartupFailureWindow window = Show(recovery, open: open, failure: failure);
                    TextBlock status = Part<TextBlock>(window, "Status");
                    Click(Part<Button>(window, "OpenDataFolder"));
                    (string text, bool shown) folderLine = (status.Text ?? string.Empty, status.IsEffectivelyVisible);
                    Click(Part<Button>(window, "GuideLink"));
                    (string text, bool shown) linkLine = (status.Text ?? string.Empty, status.IsEffectivelyVisible);
                    window.Close();
                    return (folderLine.text, folderLine.shown, linkLine.text, linkLine.shown);
                });

                CollectionAssert.AreEqual(new[] { "folder " + failure.FolderPath, "link " + StartupFailureViewModel.GuideAddress.AbsoluteUri }, open.Calls.ToList(), $"{name}: each button asked to open its own.");
                Assert.AreEqual(folderSays, folder, $"{name}: what Open Data Folder said.");
                Assert.AreEqual(folderSays.Length > 0, folderShown, $"{name}: the status line shows only what is said.");
                Assert.AreEqual(linkSays, link, $"{name}: what the guide link said.");
                Assert.AreEqual(linkSays.Length > 0, linkShown, $"{name}: the status line shows only what is said.");
            }
        }
        finally
        {
            PlatformServices.Launcher = before;
        }

        Assert.IsEmpty(core.Calls, "The core's launcher was never asked: " + string.Join(", ", core.Calls));

        // The guide's address: master's guide (a copy Setup did not install), at its "Recovering your library" heading.
        Uri address = StartupFailureViewModel.GuideAddress;
        Assert.AreEqual(UserGuideService.GitHubGuideUrlFor(string.Empty, developmentBuild: true) + "#recovering-your-library", address.AbsoluteUri);
        string guide = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Input", "USER_GUIDE.md"));
        Assert.IsTrue(
            guide.Split('\n').Any(line => line.TrimEnd('\r').TrimStart('#').Trim() is { } heading && line.StartsWith('#') && Slug(heading) == address.Fragment.TrimStart('#')),
            $"The User Guide has a heading whose anchor is {address.Fragment}.");

        // LauncherOpenActions over a headless window: the window's launcher, which here opens nothing.
        string made = Path.Combine(AssemblySetup.StorageRoot, "open-data-folder-" + Guid.NewGuid().ToString("N"));
        (string launcher, bool folderOpened, bool linkOpened) = Headless.Run(() =>
        {
            var window = new Window();
            window.Show();
            string kind = window.Launcher.GetType().Name;
            Assert.AreEqual("NoopLauncher", kind, "The headless window's launcher opens nothing; nothing else may be asked here.");
            var actions = new LauncherOpenActions(window);
            Task<bool> folderTask = actions.OpenFolderAsync(made);
            Task<bool> linkTask = actions.OpenLinkAsync(address);
            Assert.IsTrue(BoardWindow.WaitFor(() => folderTask.IsCompleted && linkTask.IsCompleted, s_limit), "The launcher answered.");
            window.Close();
            return (kind, folderTask.Result, linkTask.Result);
        });

        Assert.IsTrue(Directory.Exists(made), "The folder was made first, as today.");
        Assert.IsFalse(folderOpened, $"The {launcher} answered false for the folder.");
        Assert.IsFalse(linkOpened, $"The {launcher} answered false for the link.");
        Assert.IsEmpty(core.Calls, "The core's launcher was never asked.");
    }

    // What a screen reader meets in the failure window (both offers), held to
    // a checked-in text in AccessibilityTreeTests' form: the tree as shown,
    // then the Tab order. When it differs, what was found is written beside
    // the pictures (startup-failure-tree.actual.txt).
    [TestMethod]
    public void TheFailureWindowsTreeIsUnchanged()
    {
        using var recovery = new FakeStartupRecovery();
        string text = Headless.Run(() =>
        {
            StartupFailureWindow window = Show(recovery);
            string described = Describe(window, 20);
            window.Close();
            return described;
        });

        AccessibilityTreeTests.Compare("startup-failure-tree", text);
    }

    // The same for the Restore confirmation, over a backup with no recorded
    // date (so the text is the same in every time zone and language).
    [TestMethod]
    public void TheRestoreConfirmationsTreeIsUnchanged()
    {
        var backup = new BackupInspection { ManuscriptCount = 7, SubmissionCount = 12, ManagedFileCount = 9, AppVersion = "1.0.1" };
        string text = Headless.Run(() =>
        {
            var confirmation = new RestoreConfirmationWindow(new RestoreConfirmationViewModel(backup));
            confirmation.Show();
            Dispatcher.UIThread.RunJobs();
            string described = Describe(confirmation, 10);
            confirmation.Close();
            return described;
        });

        AccessibilityTreeTests.Compare("restore-confirmation-tree", text);
    }

    // The maintainer asked for a picture of each change of behaviour: the
    // failure window (its first focus on the explanation) and the
    // confirmation (its first focus on No), each in Light and in Dark, as
    // the windows open, the confirmation over the failure window.
    [TestMethod]
    public void TheWindowsArePicturedInLightAndDark()
    {
        foreach (ThemeCase theme in new[] { ThemeCase.Light, ThemeCase.Dark })
        {
            using var recovery = new FakeStartupRecovery();
            string[] paths = Headless.Run(() =>
            {
                theme.Apply(Application.Current!);
                StartupFailureWindow window = Show(recovery);
                Easing.WaitUntilSteady(window);
                string failurePicture = Pictures.Save(window, "startup-failure-" + theme.Name.ToLowerInvariant(), TestContext);

                var confirmation = new RestoreConfirmationWindow(new RestoreConfirmationViewModel(StartupFailureSurfaces.ExampleBackup()));
                Task<bool> answer = confirmation.ShowDialog<bool>(window);
                Dispatcher.UIThread.RunJobs();
                Assert.AreEqual("No", NameOf(FocusWalk.Focused(confirmation)), "No has the keyboard in the picture.");
                Easing.WaitUntilSteady(confirmation);
                string confirmationPicture = Pictures.Save(confirmation, "restore-confirmation-" + theme.Name.ToLowerInvariant(), TestContext);
                confirmation.Close();
                Dispatcher.UIThread.RunJobs();
                Assert.IsTrue(answer.IsCompleted && !answer.Result, "Closing the confirmation answers no.");
                window.Close();
                return new[] { failurePicture, confirmationPicture };
            });

            foreach (string path in paths)
            {
                Assert.IsTrue(File.Exists(path), $"No picture at {path}.");
            }
        }
    }

    // The failure window over a recovery stand-in, shown, with its questions
    // asked over it through the picker stand-in given (by default one that
    // chooses nothing), and what it opens recorded.
    private static StartupFailureWindow Show(FakeStartupRecovery recovery, Func<TopLevel, Task<string?>>? picker = null, IOpenActions? open = null, StartupFailure? failure = null)
    {
        StartupFailureWindow window = StartupFailureWindow.For(
            failure ?? StartupFailureSurfaces.DamagedMarker(),
            () => recovery,
            new WindowStartupQuestions(picker ?? (_ => Task.FromResult<string?>(null))),
            open ?? new RecordingOpenActions());
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static T Part<T>(Window window, string name)
        where T : Control =>
        window.GetVisualDescendants().OfType<T>().SingleOrDefault(control => control.Name == name)
        ?? throw new AssertFailedException($"The window has no {typeof(T).Name} named {name}.");

    // A click on a button that is on: it takes the keyboard, as a pointer's
    // press gives it, then clicks.
    private static void Click(Button button)
    {
        Assert.IsTrue(button.IsEffectivelyEnabled, $"{button.Name} is on.");
        button.Focus(NavigationMethod.Pointer);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    // A key that may close its window (Enter, Esc): only its press is sent,
    // since a window the press closed takes no release (Keyboard.Press sends
    // both), then the dispatcher's jobs.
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

    // Every text a window shows, in the tree's order: each visible text
    // block's (an access text's without its access-key mark).
    private static IEnumerable<string> Texts(Window window) =>
        window.GetVisualDescendants().OfType<TextBlock>()
            .Where(block => block.IsEffectivelyVisible && !string.IsNullOrEmpty(block.Text))
            .Select(block => block is AccessText ? block.Text!.Replace("_", string.Empty, StringComparison.Ordinal) : block.Text!);

    // A count after one of today's labels, read as the label.
    private static string LabelOf(string text)
    {
        foreach (string label in new[] { RestoreConfirmationViewModel.ManuscriptsLabel, RestoreConfirmationViewModel.SubmissionsLabel, RestoreConfirmationViewModel.ManagedFilesLabel })
        {
            if (text.StartsWith(label, StringComparison.Ordinal) && int.TryParse(text.AsSpan(label.Length), NumberStyles.Integer, CultureInfo.CurrentCulture, out _))
            {
                return label;
            }
        }

        return text;
    }

    // GitHub's anchor for a heading: lower case, spaces as hyphens, other
    // punctuation dropped.
    private static string Slug(string heading) =>
        new string([.. heading.ToLowerInvariant().Where(character => char.IsLetterOrDigit(character) || character is ' ' or '-')]).Replace(' ', '-');

    // The string literals of one of today's forms, copied to the test output as text.
    private static string[] Literals(string file)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Startup", file);
        Assert.IsTrue(File.Exists(path), $"{path} was not copied to the test output.");
        return [.. VbLiteral().Matches(File.ReadAllText(path)).Select(match => match.Value[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal))];
    }

    // A window's automation tree and Tab order as text, in the form of
    // AccessibilityTreeTests.AccessibilityTree (which reads the Board's), as
    // a screen reader's control view has it: an element left out of that
    // view (AccessibilityView Raw) is not written, its children are. A line
    // break is written as \n and a path's separator as '/', so the text is
    // the same on every system.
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

    // The core's launcher, recording: the failure window must never ask it.
    private sealed class RecordingCoreLauncher : ILauncher
    {
        public List<string> Calls { get; } = [];

        public void OpenLink(string address) => Calls.Add("link " + address);

        public void OpenFile(string filePath) => Calls.Add("file " + filePath);
    }
}
