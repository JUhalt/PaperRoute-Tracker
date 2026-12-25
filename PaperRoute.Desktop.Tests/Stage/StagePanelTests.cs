using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Stage;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.Stage;

// The one view of every Stage panel, headless, over the fake adapter (build
// 7's design, ST5 and part 6): each step's parts, the keyboard in and out of
// each, Enter and Esc, the lists' one stop with its arrows and Space, what a
// screen reader is told, a narrow window, larger text, and several hundred
// rows. How it is drawn in each theme is the legibility sweeps' (R7 to R9)
// through the target catalog's two states.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class StagePanelTests : StorageCheckedTests
{
    private static readonly TimeSpan s_limit = StageMachineTests.Limit;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void EnterInThePanelPressesItsMainButton() => Headless.Run(() =>
    {
        using var shown = new Shown(adapter => adapter.SelectWith = new SelectAction("Select All", "Select None"));
        shown.Named<TextBox>("SentBox").Focus();
        shown.Press(Key.Enter);
        Assert.AreEqual(StageStep.Running, shown.Machine.Step, "Enter on what will be sent did not press Run.");
        shown.Finish(FakeResult.Of(new FakeRowSpec("One", StartsChecked: true)));
        shown.Press(Key.Enter);
        shown.WaitFor(() => shown.ClosedWith is not null);
        Assert.AreEqual(1, shown.Adapter.ApplyCalls, "Enter in the review did not press Apply.");
        return true;
    });

    [TestMethod]
    public void EnterOutsideThePanelLeavesItAlone() => Headless.Run(() =>
    {
        using var shown = new Shown();
        int pressed = 0;
        shown.Opener.Click += (_, _) => pressed++;
        shown.Opener.Focus();
        shown.Press(Key.Enter);
        Assert.AreEqual((1, StageStep.Input), (pressed, shown.Machine.Step));

        // An adapter whose review has no main button takes no Enter.
        using var without = new Shown(adapter => adapter.EnterPresses = false);
        without.Named<TextBox>("SentBox").Focus();
        without.Press(Key.Enter);
        Assert.AreEqual(StageStep.Input, without.Machine.Step);
        return true;
    });

    [TestMethod]
    public void EnterOnAFocusedButtonPressesThatButton() => Headless.Run(() =>
    {
        using var shown = new Shown();
        shown.Named<Button>("CloseInputButton").Focus();
        shown.Press(Key.Enter);
        Assert.IsTrue(shown.IsClosed, "Enter on Close did not close.");
        Assert.AreEqual(0, shown.Adapter.SnapshotCalls, "Enter on Close started a run.");
        return true;
    });

    [TestMethod]
    public void EscStopsARunAndThePanelStaysOpen() => Headless.Run(() =>
    {
        using var shown = new Shown();
        FakeRun run = shown.Run();
        Assert.AreSame(shown.Named<Button>("StopButton"), shown.Focused(), "The keyboard is not on Stop while a run goes on.");
        shown.Press(Key.Escape);
        shown.Settle();
        Assert.IsTrue(run.Run.Cancel.IsCancellationRequested);
        Assert.AreEqual(StageStep.Input, shown.Machine.Step);
        Assert.IsFalse(shown.IsClosed, "Esc during a run closed the panel.");
        Assert.AreEqual(FakeStageAdapter.FakeTexts.Stopped, shown.Named<TextBlock>("StageStatus").Text);
        Assert.AreSame(shown.Named<Button>("RunButton"), shown.Focused(), "After Stop the keyboard is not on Run.");
        run.Finish(FakeResult.Of());

        shown.Press(Key.Escape);
        Assert.IsTrue(shown.IsClosed, "Esc at the input did not close the panel.");
        return true;
    });

    [TestMethod]
    public void EscInConsentGoesBackToInput() => Headless.Run(() =>
    {
        using var shown = new Shown(adapter => adapter.Feature = "Draft", services => services.AsksBeforeSending.Add("Draft"));
        shown.Machine.RunCommand.Execute(null);
        shown.Settle();
        Assert.IsTrue(shown.Named<StackPanel>("ConsentPart").IsEffectivelyVisible && !shown.Named<StackPanel>("InputPart").IsEffectivelyVisible);
        Assert.AreEqual(shown.Adapter.WhatIsSent(), shown.Named<TextBox>("ConsentBox").Text);
        Assert.AreSame(shown.Named<Button>("CancelSendButton"), shown.Focused(), "Before Sending does not start on Cancel.");
        shown.Press(Key.Escape);
        shown.Settle();
        Assert.AreEqual((StageStep.Input, 0), (shown.Machine.Step, shown.Adapter.RunCalls));
        Assert.IsFalse(shown.IsClosed);
        Assert.AreSame(shown.Named<Button>("RunButton"), shown.Focused());
        return true;
    });

    // == Before Sending (#422, build 7, ASSISTBASE) ==
    // To whom, the whole text in a box that scrolls, the terms and the box
    // that stops the asking, by name; Enter on Cancel, where the keyboard
    // starts, sends nothing; Enter on the text sends it, as 1.0.x's window's
    // default button; and Alt+S is Send's.
    [TestMethod]
    public void BeforeSendingIsReadBeforeItIsSent() => Headless.Run(() =>
    {
        using var shown = new Shown(
            adapter =>
            {
                adapter.Feature = "decision-letter";
                adapter.Input = string.Join("\n", Enumerable.Range(1, 400).Select(line => "Line " + line));
            },
            services =>
            {
                services.CurrentAssistant = FakeOnlineServices.Claude;
                services.AsksBeforeSending.Add("decision-letter");
            }, width: 700, height: 700);
        void Ask()
        {
            shown.Machine.RunCommand.Execute(null);
            shown.Settle();
        }

        Ask();
        List<string> texts = shown.Texts();
        CollectionAssert.IsSubsetOf(
            new[]
            {
                "Before Sending",
                "PaperRoute will send this to Claude at api.anthropic.com, using your Anthropic key:",
                "Anthropic handles it under your account's terms. Nothing changes in PaperRoute until you accept a suggestion.",
                "Don't ask again before Read Decision Letter sends to api.anthropic.com",
            },
            texts);
        TextBox box = shown.Named<TextBox>("ConsentBox");
        Assert.AreEqual(shown.Adapter.WhatIsSent(), box.Text);
        Assert.IsTrue(box.IsReadOnly && box.Focusable, "The text cannot be read by keyboard.");
        ScrollViewer scroller = box.GetVisualDescendants().OfType<ScrollViewer>().First();
        Assert.IsGreaterThan(scroller.Viewport.Height, scroller.Extent.Height, "A long text does not scroll in its box.");
        Assert.AreEqual("What will be sent", AutomationProperties.GetName(box));
        Assert.AreEqual("Don't ask again before Read Decision Letter sends to api.anthropic.com", AutomationProperties.GetName(shown.Named<CheckBox>("DontAskBox")));
        Button cancel = shown.Named<Button>("CancelSendButton");
        Assert.AreSame(cancel, shown.Focused());
        Assert.AreEqual(shown.Machine.Asked!.Intro, AutomationProperties.GetHelpText(cancel), "The keyboard's first place does not say who is sent to.");
        Assert.AreEqual("Send", AutomationProperties.GetName(shown.Named<Button>("SendButton")));
        Assert.IsEmpty(shown.CutAtTheSide(), string.Join("; ", shown.CutAtTheSide()));

        shown.Press(Key.Enter);
        shown.Settle();
        Assert.AreEqual((StageStep.Input, 0, "Nothing was sent."), (shown.Machine.Step, shown.Adapter.RunCalls, shown.Named<TextBlock>("StageStatus").Text));

        Ask();
        shown.Window.KeyPress(Key.S, RawInputModifiers.Alt, PhysicalKey.S, "s");
        shown.Settle();
        Assert.AreEqual(StageStep.Running, shown.Machine.Step, "Alt+S did not press Send.");
        _ = shown.Adapter.NextRun();
        shown.Press(Key.Escape);
        shown.Settle();

        Ask();
        box.Focus();
        shown.Press(Key.Enter);
        shown.Settle();
        Assert.AreEqual(StageStep.Running, shown.Machine.Step, "Enter on the text did not press Send.");
        return true;
    });

    // The first input, Stop, the first row that can be used; Apply after a
    // failed apply; and nowhere when the keyboard is elsewhere.
    [TestMethod]
    public void TheKeyboardLandsWhereEachStepSays() => Headless.Run(() =>
    {
        var part = new StageListInput("Things to look up") { Rows = [new UseRow("a", "A thing", startsChecked: true), new UseRow("b", "Another", startsChecked: true)] };
        using var shown = new Shown(adapter =>
        {
            adapter.Part = part;
            adapter.Applies = _ => Task.FromResult(StageOutcome.Failed("It could not be saved."));
        });
        Assert.AreSame(part.Rows[0], (shown.Focused() as StageUseItem)?.DataContext, "The panel did not open on its first input.");

        FakeRun run = shown.Run();
        run.Finish(FakeResult.Of(new FakeRowSpec("Muted", CanUse: false), new FakeRowSpec("First of use", StartsChecked: true)));
        shown.WaitFor(() => shown.Machine.Step == StageStep.Review);
        Assert.AreEqual("First of use", ((shown.Focused() as StageUseItem)?.DataContext as UseRow)?.Text, "The review did not land on its first row that can be used.");

        shown.Machine.ApplyCommand.Execute(null);
        shown.WaitFor(() => shown.Machine.StatusLine.Length > 0 && !shown.Machine.IsInputBlocked);
        Assert.AreSame(shown.Named<Button>("ApplyButton"), shown.Focused(), "After a failed apply the keyboard is not on Apply.");
        Assert.AreEqual("It could not be saved.", shown.Named<TextBlock>("StageStatus").Text);

        // The person is elsewhere: a run that ends leaves them there.
        shown.Machine.BackCommand.Execute(null);
        shown.Settle();
        FakeRun again = shown.Run();
        shown.Opener.Focus();
        again.Finish(FakeResult.Of(new FakeRowSpec("Found")));
        shown.WaitFor(() => shown.Machine.Step == StageStep.Review);
        Assert.AreSame(shown.Opener, shown.Focused(), "The end of a run took the keyboard.");
        return true;
    });

    [TestMethod]
    public void TheUseListIsOneTabStopAndArrowsMove() => Headless.Run(() =>
    {
        using var shown = new Shown(adapter => adapter.SelectWith = new SelectAction("Select All", "Select None"));
        shown.RunToReview(new FakeRowSpec("One", StartsChecked: true), new FakeRowSpec("Two", StartsChecked: true), new FakeRowSpec("Three"));
        Assert.AreEqual("One", Row(shown)?.Text);
        shown.Press(Key.Down);
        Assert.AreEqual("Two", Row(shown)?.Text);
        shown.Press(Key.End);
        Assert.AreEqual("Three", Row(shown)?.Text);
        shown.Press(Key.Tab);
        Assert.AreSame(shown.Named<Button>("ApplyButton"), shown.Focused(), "The list is more than one stop.");
        Keyboard.Press(shown.Window, Key.Tab, RawInputModifiers.Shift);
        Assert.AreEqual("Three", Row(shown)?.Text, "Shift+Tab does not go back to the row left.");
        Keyboard.Press(shown.Window, Key.Tab, RawInputModifiers.Shift);
        Assert.AreSame(shown.Named<Button>("SelectNoneButton"), shown.Focused());
        shown.Press(Key.Space);
        Assert.IsEmpty(shown.Machine.Review!.CheckedRows);
        return true;
    });

    [TestMethod]
    public void SpaceTogglesTheSelectedRowsBox() => Headless.Run(() =>
    {
        using var shown = new Shown();
        shown.RunToReview(new FakeRowSpec("One", StartsChecked: true), new FakeRowSpec("Muted", CanUse: false));
        UseRow one = shown.Machine.Review!.Rows[0];
        shown.Press(Key.Space);
        Assert.IsFalse(one.IsChecked);
        Assert.AreEqual(false, Boxes(shown)[0].IsChecked, "The box does not show it.");
        shown.Press(Key.Space);
        Assert.IsTrue(one.IsChecked);

        shown.Click(Boxes(shown)[0]);
        Assert.IsFalse(one.IsChecked, "A click on the box did nothing, or turned it twice.");

        shown.Press(Key.Down);
        shown.Press(Key.Space);
        Assert.IsFalse(shown.Machine.Review.Rows[1].IsChecked, "A row that cannot be used was checked.");
        return true;
    });

    [TestMethod]
    public void EnterOnTheUseListPressesApply() => Headless.Run(() =>
    {
        using var shown = new Shown();
        shown.RunToReview(new FakeRowSpec("One", StartsChecked: true));
        Assert.AreEqual("One", Row(shown)?.Text);
        shown.Press(Key.Enter);
        shown.WaitFor(() => shown.ClosedWith is not null);
        Assert.AreEqual("Filled 1 field.", shown.ClosedWith);
        return true;
    });

    // A screen reader hears each row as a check box named by its text and its
    // facts, on or off; a row that cannot be used says why.
    [TestMethod]
    public void EveryUseBoxIsNamedByItsRow() => Headless.Run(() =>
    {
        using var shown = new Shown();
        shown.RunToReview(
            new FakeRowSpec("A Study", StartsChecked: true, Group: "Changes", Facts: [new RowFact("Field", "Volume"), new RowFact("Now", "empty"), new RowFact("New value", "12")]),
            new FakeRowSpec("Another Study", CanUse: false, Group: "Changes"),
            new FakeRowSpec("A Third", Group: "Others"));
        List<StageUseItem> items = [.. shown.Named<StageUseList>("ReviewList").GetVisualDescendants().OfType<StageUseItem>()];
        AutomationPeer first = ControlAutomationPeer.CreatePeerForElement(items[0]);
        Assert.AreEqual((AutomationControlType.CheckBox, "A Study, Field: Volume, Now: empty, New value: 12"), (first.GetAutomationControlType(), first.GetName()));
        Assert.IsEmpty(first.GetChildren(), "macOS lists what is inside a row, so a row that is the check box holds nothing.");
        IToggleProvider toggle = first.GetProvider<IToggleProvider>()!;
        Assert.AreEqual(ToggleState.On, toggle.ToggleState);
        toggle.Toggle();
        Assert.AreEqual((ToggleState.Off, false), (toggle.ToggleState, shown.Machine.Review!.Rows[0].IsChecked));

        AutomationPeer muted = ControlAutomationPeer.CreatePeerForElement(items[1]);
        Assert.AreEqual(("Another Study", FakeStageAdapter.NotUsable), (muted.GetName(), muted.GetHelpText()));
        Assert.IsTrue(Boxes(shown).All(box => AutomationProperties.GetAccessibilityView(box) == AccessibilityView.Raw), "A box is told beside its row.");
        CollectionAssert.IsSubsetOf(new[] { "Changes", "Others", "Field: Volume  ·  Now: empty  ·  New value: 12", FakeStageAdapter.NotUsable }, shown.Texts());
        Assert.HasCount(1, shown.Texts().Where(text => text == "Changes").ToList(), "A group's name is not on its first row alone.");
        return true;
    });

    [TestMethod]
    public void AMutedRowIsReachedAndReadWithItsReason() => Headless.Run(() =>
    {
        using var shown = new Shown();
        shown.RunToReview(new FakeRowSpec("One"), new FakeRowSpec("Muted", CanUse: false));
        shown.Press(Key.Down);
        Assert.AreEqual("Muted", Row(shown)?.Text, "The arrows pass over a row that cannot be used.");
        Assert.AreEqual(FakeStageAdapter.NotUsable, AutomationProperties.GetHelpText((Control)shown.Focused()!));
        return true;
    });

    // One polite line for everything that is said; the time is not live; the
    // panel is a region named by its title, which is a heading.
    [TestMethod]
    public void TheStatusLineIsPoliteAndTheTimerIsNot() => Headless.Run(() =>
    {
        using var shown = new Shown();
        AutomationPeer panel = ControlAutomationPeer.CreatePeerForElement(shown.Panel);
        Assert.AreEqual((AutomationControlType.Group, "Fake Lookup"), (panel.GetAutomationControlType(), panel.GetName()));
        Assert.AreEqual(AutomationLandmarkType.Region, AutomationProperties.GetLandmarkType(shown.Panel));
        Assert.AreEqual(2, AutomationProperties.GetHeadingLevel(shown.Named<TextBlock>("StageHeading")));

        FakeRun run = shown.Run();
        List<TextBlock> live = [.. shown.Panel.GetVisualDescendants().OfType<TextBlock>().Where(text => AutomationProperties.GetLiveSetting(text) != AutomationLiveSetting.Off)];
        Assert.AreSame(shown.Named<TextBlock>("StageStatus"), live.Single());
        Assert.AreEqual(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(live[0]));

        run.Progress("Looking up 1 of 2...").Wait(s_limit);
        shown.WaitFor(() => live[0].Text == "Looking up 1 of 2...");
        shown.Ticker.Advance(TimeSpan.FromSeconds(7));
        Assert.AreEqual("Elapsed: 0:07", shown.Named<TextBlock>("ElapsedLine").Text);
        Assert.AreEqual("Looking up 1 of 2...", live[0].Text, "The time is told in the line.");
        run.Finish(FakeResult.Of());
        shown.WaitFor(() => shown.Machine.Step == StageStep.Review);
        Assert.AreEqual("Nothing was found.", live[0].Text);
        Assert.AreSame(shown.Named<Button>("CloseReviewButton"), shown.Focused(), "With nothing to use the keyboard is not on Close.");
        Assert.IsFalse(shown.Named<Button>("ApplyButton").IsEffectivelyVisible || shown.Named<Button>("BackButton").IsEffectivelyVisible, "Close is not the one button.");
        return true;
    });

    [TestMethod]
    public void ApplyingBlocksInputWithoutMovingTheKeyboard() => Headless.Run(() =>
    {
        var answer = new TaskCompletionSource<StageOutcome>();
        using var shown = new Shown(adapter => adapter.Applies = _ => answer.Task);
        shown.RunToReview(new FakeRowSpec("One", StartsChecked: true));
        object? before = shown.Focused();
        shown.Press(Key.Enter);
        Assert.AreEqual(StageStep.Applying, shown.Machine.Step);
        shown.Press(Key.Space);
        shown.Click(Boxes(shown)[0]);
        shown.Press(Key.Escape);
        shown.Settle();
        Assert.IsTrue(shown.Machine.Review!.Rows[0].IsChecked, "A box changed while the change was saved.");
        Assert.AreSame(before, shown.Focused());
        Assert.IsFalse(shown.IsClosed);
        Assert.IsTrue(shown.Named<Button>("ApplyButton").IsEffectivelyEnabled, "Apply greyed.");
        answer.SetResult(StageOutcome.Done("Done."));
        shown.WaitFor(() => shown.IsClosed);
        return true;
    });

    // A row's own actions show under the list for the row the keyboard is on,
    // and the review's beside Apply.
    [TestMethod]
    public void TheSelectedRowsActionsAndTheReviewsOwnCanBePressed() => Headless.Run(() =>
    {
        int row = 0;
        int review = 0;
        using var shown = new Shown(adapter =>
        {
            adapter.RowActions = () => [new RowAction("Ignore", _ => { row++; return Task.FromResult(StageOutcome.Done("Ignored.")); })];
            adapter.ReviewActions = [new ReviewAction("Clear All", _ => { review++; return Task.FromResult(StageOutcome.Done("Cleared.")); }, closesWhenDone: false)];
        });
        shown.RunToReview(new FakeRowSpec("One"), new FakeRowSpec("Two"));
        shown.Click(shown.ButtonOf("Ignore"));
        shown.WaitFor(() => shown.Machine.StatusLine == "Ignored." && !shown.Machine.IsInputBlocked);
        shown.Click(shown.ButtonOf("Clear All"));
        shown.WaitFor(() => shown.Machine.StatusLine == "Cleared." && !shown.Machine.IsInputBlocked);
        Assert.AreEqual((1, 1), (row, review));
        return true;
    });

    // Several hundred rows: only those in sight are made, and the last is
    // reached at once.
    [TestMethod]
    public void SeveralHundredRowsMakeOnlyThoseInSight() => Headless.Run(() =>
    {
        using var shown = new Shown();
        shown.RunToReview([.. Enumerable.Range(1, 800).Select(number => new FakeRowSpec("Row " + number, StartsChecked: true))]);
        StageUseList list = shown.Named<StageUseList>("ReviewList");
        Assert.IsLessThan(60, list.GetVisualDescendants().OfType<StageUseItem>().Count(), "The list makes rows out of sight.");
        shown.Press(Key.End);
        shown.Settle();
        Assert.AreEqual("Row 800", Row(shown)?.Text);
        Assert.IsLessThan(60, list.GetVisualDescendants().OfType<StageUseItem>().Count());
        Assert.AreEqual("Fill 800 Fields", shown.Machine.ApplyLabel);
        return true;
    });

    // At the smallest window and in larger text nothing is cut at the side,
    // and every button is reached by scrolling down alone.
    [TestMethod]
    public void ASmallWindowAndLargerTextCutNothing() => Headless.Run(() =>
    {
        foreach (double size in new[] { 0d, 21d })
        {
            using var shown = new Shown(adapter =>
            {
                adapter.Part = new StageListInput("Things to look up")
                {
                    Rows = [new UseRow("a", string.Join(" ", Enumerable.Repeat("A very long title of a manuscript", 9)), startsChecked: true)],
                    Note = string.Join(" ", Enumerable.Repeat("Some are not listed, and this says why.", 6)),
                };
                adapter.SelectWith = new SelectAction("Select All", "Select None");
            }, width: 700, height: 680);
            if (size > 0)
            {
                shown.Window.Resources["BodyFontSize"] = size;
            }

            shown.Settle();
            Assert.IsEmpty(shown.CutAtTheSide(), $"Input, text {size}: " + string.Join("; ", shown.CutAtTheSide()));
            shown.RunToReview(new FakeRowSpec(string.Join(" ", Enumerable.Repeat("A very long title of a manuscript", 9)), StartsChecked: true,
                Facts: [new RowFact("Field", "Abstract"), new RowFact("Now", "empty"), new RowFact("New value", string.Join(" ", Enumerable.Repeat("word", 90)))]));
            Assert.IsEmpty(shown.CutAtTheSide(), $"Review, text {size}: " + string.Join("; ", shown.CutAtTheSide()));
        }

        return true;
    });

    private static UseRow? Row(Shown shown) => (shown.Focused() as StageUseItem)?.DataContext as UseRow;

    private static List<CheckBox> Boxes(Shown shown) => [.. shown.Named<StageUseList>("ReviewList").GetVisualDescendants().OfType<CheckBox>()];

    // A window with the button that opened a panel, and the panel under it in
    // a page that scrolls, as its places have it.
    private sealed class Shown : IDisposable
    {
        public Shown(Action<FakeStageAdapter>? set = null, Action<FakeOnlineServices>? online = null, double width = 960, double height = 680)
        {
            ThemeCase.Light.Apply(Application.Current!);
            set?.Invoke(Adapter);
            online?.Invoke(Services);
            Machine = new StageViewModel(Adapter, Services, Ticker, new ManualDebouncer());
            Machine.Closed += (_, e) =>
            {
                IsClosed = true;
                ClosedWith = e.Notice;
            };
            Panel = new StagePanel { DataContext = Machine };
            Window = new Window
            {
                Width = width,
                Height = height,
                Content = new ScrollViewer { Content = new StackPanel { Children = { Opener, Panel } } },
            };
            Window.Show();
            Settle();
            Panel.TakeTheKeyboard();
            Settle();
        }

        public FakeStageAdapter Adapter { get; } = new();

        public FakeOnlineServices Services { get; } = new();

        public ManualTicker Ticker { get; } = new();

        public StageViewModel Machine { get; }

        public Button Opener { get; } = new() { Content = "Open" };

        public StagePanel Panel { get; }

        public Window Window { get; }

        public bool IsClosed { get; private set; }

        public string? ClosedWith { get; private set; }

        public T Named<T>(string name)
            where T : Control =>
            Panel.FindControl<T>(name) ?? throw new AssertFailedException($"The panel has no {typeof(T).Name} named {name}.");

        public Button ButtonOf(string label) =>
            Panel.GetVisualDescendants().OfType<Button>().FirstOrDefault(button => button.IsEffectivelyVisible && Equals(button.Content, label))
            ?? throw new AssertFailedException($"The panel shows no button \"{label}\".");

        public object? Focused() => FocusWalk.Focused(Window);

        public void Press(Key key) => Keyboard.Press(Window, key);

        public void Click(Control control)
        {
            control.BringIntoView();
            Settle();
            Point centre = control.TranslatePoint(new Point(Math.Min(10, control.Bounds.Width / 2), control.Bounds.Height / 2), Window)
                ?? throw new AssertFailedException($"{control} is not in the window.");
            Window.MouseMove(centre, RawInputModifiers.None);
            Window.MouseDown(centre, MouseButton.Left, RawInputModifiers.None);
            Window.MouseUp(centre, MouseButton.Left, RawInputModifiers.None);
            Settle();
        }

        public void Settle()
        {
            Dispatcher.UIThread.RunJobs();
            Window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
        }

        public void WaitFor(Func<bool> state)
        {
            Assert.IsTrue(BoardWindow.WaitFor(state, s_limit), $"The panel stayed at {Machine.Step}: {Machine.StatusLine}");
            Settle();
        }

        public FakeRun Run()
        {
            Machine.RunCommand.Execute(null);
            Settle();
            return Adapter.NextRun();
        }

        public void Finish(FakeResult result)
        {
            Adapter.NextRun().Finish(result);
            WaitFor(() => Machine.Step == StageStep.Review);
        }

        public void RunToReview(params FakeRowSpec[] rows)
        {
            Run().Finish(FakeResult.Of(rows));
            WaitFor(() => Machine.Step == StageStep.Review);
        }

        public List<string> Texts() =>
            [.. Panel.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible && !string.IsNullOrEmpty(text.Text)).Select(text => text.Text!)];

        // The buttons, boxes and texts that reach past the panel's right edge.
        public List<string> CutAtTheSide() =>
            [.. Panel.GetVisualDescendants().OfType<Control>()
                .Where(control => control.IsEffectivelyVisible && control is Button or TextBlock or StageUseItem or TextBox)
                .Where(control => control.TranslatePoint(new Point(control.Bounds.Width, 0), Panel) is { } right && right.X > Panel.Bounds.Width + 0.5)
                .Select(control => $"{control.GetType().Name} {control.Name} {(control as TextBlock)?.Text}")];

        public void Dispose()
        {
            Machine.Abandon();
            Window.Close();
        }
    }
}
