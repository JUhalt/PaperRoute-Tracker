using System.Collections.Concurrent;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Input;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.Stage;

// The Stage machine with no window (build 7's design, 2.2 and 5.1 ST2). Each
// test drives a fake adapter whose runs wait for the test's orders on their
// workers, over fake online services, a manual ticker and a hand-fired
// "Applying..." wait. The test's thread is the interface thread: what the
// machine posts there waits in a queue (InterfaceThread) until the test runs
// it, so each test can tell the worker's work from the interface thread's.
// Nothing here waits a fixed time: every wait is for a signal or a state,
// and its limit only bounds a failure.
[TestClass]
public sealed partial class StageMachineTests
{
    // The limit of every wait in the Stage tests: it only bounds a failure.
    internal static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    // Rule 5's one exception, by the name its adapter will have (ST8).
    private const string RecordingAdapter = "CheckForPublicationsStage";

    [TestMethod]
    public void TheStepsAreExactlyFive()
    {
        CollectionAssert.AreEqual(
            new[] { "Input", "Consent", "Running", "Review", "Applying" },
            Enum.GetNames<StageStep>(),
            "The machine has five steps in this order; a surface's own steps are its input and review parts.");
    }

    [TestMethod]
    public void OpensInInputWithRunOffUntilTheInputHasNoProblem()
    {
        var panel = new Panel((adapter, _) => adapter.Input = string.Empty);

        Assert.AreEqual(StageStep.Input, panel.Machine.Step);
        Assert.IsFalse(panel.Machine.CanRun, "Run is on while the input has a problem.");
        Assert.IsFalse(panel.Machine.RunCommand.CanExecute(null));
        Assert.HasCount(1, panel.Machine.InputProblems);
        Assert.AreEqual(FakeStageAdapter.InputField, panel.Machine.InputProblems[0].Field);
        Assert.AreEqual(FakeStageAdapter.InputProblem, panel.Machine.InputProblems[0].Message);

        panel.Press(panel.Machine.RunCommand);
        Assert.AreEqual(0, panel.Adapter.SnapshotCalls, "Run took a snapshot of input with a problem.");
        Assert.AreEqual(StageStep.Input, panel.Machine.Step);

        panel.Ui.Do(() => panel.Adapter.Input = "10.1000/example");
        Assert.IsEmpty(panel.Machine.InputProblems, "The problem stayed after the input was mended.");
        Assert.IsTrue(panel.Machine.CanRun, "Run stayed off once the input had no problem.");
        Assert.IsTrue(panel.Machine.RunCommand.CanExecute(null));
    }

    [TestMethod]
    public void ABlockedServiceKeepsRunOffAndSaysWhy()
    {
        const string why = "You're working offline. Turn off Work offline in the Online menu to use Fake Lookup.";
        var panel = new Panel((_, services) => services.Blocked[FakeStageAdapter.ServiceName] = why);

        Assert.AreEqual(why, panel.Machine.BlockReason, "The block's reason is not beside Run.");
        Assert.IsFalse(panel.Machine.CanRun);
        Assert.IsFalse(panel.Machine.RunCommand.CanExecute(null));

        panel.Press(panel.Machine.RunCommand);
        Assert.AreEqual(0, panel.Adapter.SnapshotCalls);
        Assert.AreEqual(0, panel.Adapter.RunCalls, "A blocked service ran.");
        Assert.AreEqual(StageStep.Input, panel.Machine.Step);
    }

    [TestMethod]
    public void RunLightsUpWhenTheGateChanges()
    {
        const string why = "Fake Lookup is turned off in Online Services.";
        var panel = new Panel((_, services) => services.Blocked[FakeStageAdapter.ServiceName] = why);
        int changes = 0;
        panel.Machine.RunCommand.CanExecuteChanged += (_, _) => changes++;

        panel.Ui.Do(() => panel.Services.Change(services => services.Blocked.Clear()));
        Assert.AreEqual(string.Empty, panel.Machine.BlockReason, "The reason stayed after the service was turned on.");
        Assert.IsTrue(panel.Machine.RunCommand.CanExecute(null), "Run stayed off after the gate allowed the service.");
        Assert.IsGreaterThan(0, changes, "Run's button was not told that it can run.");

        panel.Ui.Do(() => panel.Services.Change(services => services.Blocked[FakeStageAdapter.ServiceName] = why));
        Assert.AreEqual(why, panel.Machine.BlockReason);
        Assert.IsFalse(panel.Machine.RunCommand.CanExecute(null), "Run stayed on after the gate blocked the service.");
    }

    [TestMethod]
    public void RunAsksBeforeSendingWhenTheServiceNeedsIt()
    {
        const string feature = "Suggest a Starting Point";
        var panel = new Panel((adapter, services) =>
        {
            adapter.Feature = feature;
            services.AsksBeforeSending.Add(feature);
        });

        panel.Press(panel.Machine.RunCommand);
        Assert.AreEqual(StageStep.Consent, panel.Machine.Step, "Run did not ask before sending.");
        Assert.AreEqual(0, panel.Adapter.RunCalls, "Something was sent before Send.");
        Assert.AreEqual(1, panel.Adapter.SnapshotCalls, "The snapshot is taken when Run is pressed (rule 12).");
        Assert.IsTrue(panel.Machine.SendCommand.CanExecute(null));

        panel.Press(panel.Machine.SendCommand);
        FakeRun run = panel.Adapter.NextRun();
        Assert.AreEqual(StageStep.Running, panel.Machine.Step);
        Assert.AreEqual("10.1000/example", run.Snapshot.Input);

        // Readiness is read before Before Sending (rule 7): a blocked send is
        // not asked about.
        run.Finish(FakeResult.Of(new FakeRowSpec("A row")));
        panel.WaitFor(() => panel.Machine.Step == StageStep.Review, "The run did not reach Review.");
        panel.Press(panel.Machine.BackCommand);
        panel.Services.Blocked[FakeStageAdapter.ServiceName] = "The AI assistant is not set up.";
        panel.Press(panel.Machine.RunCommand);
        Assert.AreEqual(StageStep.Input, panel.Machine.Step, "Before Sending was asked for a send that is blocked.");
        Assert.AreEqual("The AI assistant is not set up.", panel.Machine.BlockReason);
    }

    [TestMethod]
    public void RunSkipsBeforeSendingWhenItNeedsNot()
    {
        var panel = new Panel((adapter, _) => adapter.Feature = "Draft Cover Letter");

        panel.Press(panel.Machine.RunCommand);
        Assert.AreEqual(StageStep.Running, panel.Machine.Step, "Before Sending was asked for a send that needs no asking.");
        FakeRun run = panel.Adapter.NextRun();
        Assert.AreEqual("10.1000/example", run.Snapshot.Input);
    }

    [TestMethod]
    public void CancelInBeforeSendingSendsNothing()
    {
        const string feature = "Read Decision Letter";
        var panel = new Panel((adapter, services) =>
        {
            adapter.Feature = feature;
            services.AsksBeforeSending.Add(feature);
        });

        panel.Press(panel.Machine.RunCommand);
        Assert.AreEqual(StageStep.Consent, panel.Machine.Step);
        panel.Ui.Do(() => panel.Machine.DontAskAgain = true);

        panel.Press(panel.Machine.CancelBeforeSendingCommand);
        Assert.AreEqual(StageStep.Input, panel.Machine.Step, "Cancel did not go back to Input.");
        Assert.AreEqual(0, panel.Adapter.RunCalls, "Cancel sent the request.");
        Assert.IsEmpty(panel.Services.Kept, "Cancel kept \"Don't ask again\".");
        Assert.IsFalse(panel.Machine.SendCommand.CanExecute(null), "Send stayed on after Cancel.");
        Assert.IsTrue(panel.Machine.CanRun, "Run is off after Cancel.");
    }

    [TestMethod]
    public void DontAskAgainIsRememberedOnlyWhenSent()
    {
        const string feature = "Read Author Instructions";
        var panel = new Panel((adapter, services) =>
        {
            adapter.Feature = feature;
            services.AsksBeforeSending.Add(feature);
        });

        // Checked, then Cancel: nothing kept, and the box is clear next time.
        panel.Press(panel.Machine.RunCommand);
        panel.Ui.Do(() => panel.Machine.DontAskAgain = true);
        panel.Press(panel.Machine.CancelBeforeSendingCommand);
        Assert.IsEmpty(panel.Services.Kept);

        // Not checked, then Send: nothing kept.
        panel.Press(panel.Machine.RunCommand);
        Assert.IsFalse(panel.Machine.DontAskAgain, "The box kept its check from a cancelled Before Sending.");
        panel.Press(panel.Machine.SendCommand);
        FakeRun first = panel.Adapter.NextRun();
        Assert.IsEmpty(panel.Services.Kept, "\"Don't ask again\" was kept with its box clear.");
        first.Finish(FakeResult.Of(new FakeRowSpec("A requirement")));
        panel.WaitFor(() => panel.Machine.Step == StageStep.Review, "The run did not reach Review.");
        panel.Press(panel.Machine.BackCommand);

        // Checked, then Send: kept once, then the run starts.
        panel.Press(panel.Machine.RunCommand);
        Assert.AreEqual(StageStep.Consent, panel.Machine.Step, "Before Sending was skipped before it was told not to ask.");
        panel.Ui.Do(() => panel.Machine.DontAskAgain = true);
        panel.Press(panel.Machine.SendCommand);
        panel.WaitFor(() => panel.Machine.Step == StageStep.Running, "Send did not start the run.");
        CollectionAssert.AreEqual(new[] { feature }, panel.Services.Kept, "\"Don't ask again\" was not kept when sent with its box checked.");
        _ = panel.Adapter.NextRun();
    }

    [TestMethod]
    public void TheRunStartsOnAWorkerAndPublishesOnTheInterfaceThread()
    {
        int ui = Environment.CurrentManagedThreadId;
        var panel = new Panel();
        var changedOn = new ConcurrentQueue<int>();
        panel.Machine.PropertyChanged += (_, _) => changedOn.Enqueue(Environment.CurrentManagedThreadId);

        FakeRun run = panel.Run();
        Assert.AreNotEqual(ui, run.Thread, "The adapter's RunAsync began on the interface thread.");
        Assert.IsNotInstanceOfType<InterfaceThread>(run.Context, "The run began on the interface thread's context.");

        Assert.IsTrue(run.Progress("Looking up 1 of 1...").Wait(Limit));
        panel.WaitFor(() => panel.Machine.StatusLine == "Looking up 1 of 1...", "The progress sentence did not reach the panel.");
        run.Finish(FakeResult.Of(new FakeRowSpec("Volume: 12")));
        panel.WaitFor(() => panel.Machine.Step == StageStep.Review, "The result did not reach Review.");

        CollectionAssert.AreEqual(new[] { ui }, panel.Adapter.SnapshotThreads.ToArray(), "The snapshot was not taken on the interface thread.");
        CollectionAssert.AreEqual(new[] { ui }, panel.Adapter.ReviewThreads.ToArray(), "The review was not made on the interface thread.");
        Assert.IsNotEmpty(changedOn);
        Assert.IsTrue(changedOn.All(thread => thread == ui), "The machine changed a property off the interface thread.");
    }

    [TestMethod]
    public void AFailureIsPutIntoWordsOnTheWorker()
    {
        int ui = Environment.CurrentManagedThreadId;
        var panel = new Panel();

        FakeRun run = panel.Run();
        run.Fail(new HttpRequestException("No such host is known."));
        panel.WaitFor(() => panel.Machine.Step == StageStep.Input, "The failure did not end the run.");

        Assert.HasCount(1, panel.Services.WordThreads, "The failure was not put into words once.");
        Assert.AreNotEqual(ui, panel.Services.WordThreads.Single(), "The failure was put into words on the interface thread.");
        Assert.AreEqual(FakeOnlineServices.WordsPrefix + "No such host is known.", panel.Machine.StatusLine);
    }

    [TestMethod]
    public void StopGoesBackToInputAtOnceAndALateResultChangesNothing()
    {
        var panel = new Panel();
        FakeRun run = panel.Run();
        Assert.IsTrue(panel.Machine.StopCommand.CanExecute(null));

        panel.Press(panel.Machine.StopCommand);
        Assert.AreEqual(StageStep.Input, panel.Machine.Step, "Stop did not go back to Input at once.");
        Assert.AreEqual(FakeStageAdapter.FakeTexts.Stopped, panel.Machine.StatusLine);
        Assert.IsTrue(run.Run.Cancel.IsCancellationRequested, "Stop did not cancel the run's token.");
        Assert.IsTrue(panel.Machine.CanRun, "Run is off after Stop.");

        // The run ignores its token and ends with a result: it is dropped.
        run.Finish(FakeResult.Of(new FakeRowSpec("A late row", StartsChecked: true)));
        Assert.IsGreaterThan(0, panel.Ui.RunPosted(Limit), "The late result was not posted back.");
        Assert.AreEqual(StageStep.Input, panel.Machine.Step, "A late result left Input.");
        Assert.IsNull(panel.Machine.Review, "A late result was shown.");
        Assert.IsEmpty(panel.Adapter.ReviewThreads, "A late result was made into a review.");
        Assert.AreEqual(FakeStageAdapter.FakeTexts.Stopped, panel.Machine.StatusLine, "A late result changed the line.");
    }

    [TestMethod]
    public void StopKeepsWhatWasFoundForAKeepFoundStage()
    {
        var panel = new Panel((adapter, _) => adapter.StopWith = StopKind.KeepFound);
        FakeRun run = panel.Run();
        run.FinishWhenStopped(FakeResult.Of(new FakeRowSpec("Found before the Stop", StartsChecked: true)));

        panel.Press(panel.Machine.StopCommand);
        Assert.AreEqual(StageStep.Running, panel.Machine.Step, "A keep-found Stop left Running before the run returned.");
        Assert.IsTrue(panel.Machine.IsStopping);
        Assert.AreEqual(StageViewModel.StoppingText, panel.Machine.StatusLine);
        Assert.IsFalse(panel.Machine.StopCommand.CanExecute(null), "Stop stayed on while stopping.");

        panel.WaitFor(() => panel.Machine.Step == StageStep.Review, "What was found did not reach Review.");
        Assert.IsFalse(panel.Machine.IsStopping);
        Assert.AreEqual(FakeStageAdapter.FakeTexts.StoppedEarly, panel.Machine.StatusLine);
        Assert.HasCount(1, panel.Machine.Review!.Rows);
        Assert.IsTrue(panel.Machine.Review!.Rows[0].IsChecked);
    }

    [TestMethod]
    public void AFailureReturnsToInputWithItsSentenceAndTheInputKept()
    {
        var panel = new Panel((adapter, _) => adapter.Input = "10.1000/kept");
        FakeRun run = panel.Run();
        run.Fail(new InvalidOperationException("Crossref answered 503."));

        panel.WaitFor(() => panel.Machine.Step == StageStep.Input, "The failure did not go back to Input.");
        Assert.AreEqual(FakeOnlineServices.WordsPrefix + "Crossref answered 503.", panel.Machine.StatusLine);
        Assert.AreEqual("10.1000/kept", panel.Adapter.Input, "The input was not kept.");
        Assert.IsNull(panel.Machine.Review);
        Assert.IsTrue(panel.Machine.CanRun, "Run is off after a failure, so the person cannot try again.");
    }

    [TestMethod]
    public void ProgressSentencesReachTheStatusLineInOrder()
    {
        var panel = new Panel();
        var lines = new List<string>();
        panel.Machine.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StageViewModel.StatusLine) && panel.Machine.StatusLine.Length > 0)
            {
                lines.Add(panel.Machine.StatusLine);
            }
        };

        FakeRun run = panel.Run();
        Assert.IsTrue(run.Progress("Looking up 1 of 3...").Wait(Limit));
        Assert.IsTrue(run.Progress("Looking up 2 of 3...").Wait(Limit));
        Assert.IsTrue(run.Progress("Looking up 3 of 3...").Wait(Limit));
        panel.WaitFor(() => panel.Machine.StatusLine == "Looking up 3 of 3...", "The last sentence did not arrive.");

        CollectionAssert.AreEqual(new[] { "Looking up 1 of 3...", "Looking up 2 of 3...", "Looking up 3 of 3..." }, lines);
    }

    [TestMethod]
    public void ProgressFromAnOlderRunIsDropped()
    {
        var panel = new Panel();
        var lines = new List<string>();
        panel.Machine.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StageViewModel.StatusLine))
            {
                lines.Add(panel.Machine.StatusLine);
            }
        };

        FakeRun first = panel.Run();
        panel.Press(panel.Machine.StopCommand);
        FakeRun second = panel.Run();

        Assert.IsTrue(first.Progress("From the stopped run").Wait(Limit));
        Assert.IsTrue(second.Progress("From the new run").Wait(Limit));
        panel.WaitFor(() => panel.Machine.StatusLine == "From the new run", "The new run's sentence did not arrive.");
        CollectionAssert.DoesNotContain(lines, "From the stopped run", "A sentence of a stopped run reached the line.");

        first.Finish(FakeResult.Of(new FakeRowSpec("Stopped run's row")));
        Assert.IsGreaterThan(0, panel.Ui.RunPosted(Limit));
        Assert.AreEqual(StageStep.Running, panel.Machine.Step, "A stopped run's result ended the new run.");
        Assert.AreEqual("From the new run", panel.Machine.StatusLine);
    }

    [TestMethod]
    public void TheApplyLabelCountsTheCheckedRows()
    {
        var panel = new Panel();
        panel.RunToReview(FakeResult.Of(
            new FakeRowSpec("Volume", StartsChecked: true),
            new FakeRowSpec("Issue"),
            new FakeRowSpec("Pages", StartsChecked: true)));

        Assert.AreEqual("Fill 2 Fields", panel.Machine.ApplyLabel);
        Assert.AreEqual("2 of 3 selected", panel.Machine.SelectionLine);

        panel.Ui.Do(() => panel.Machine.Review!.Rows[0].IsChecked = false);
        Assert.AreEqual("Fill 1 Field", panel.Machine.ApplyLabel, "The label did not follow the person's choice.");
        Assert.AreEqual("1 of 3 selected", panel.Machine.SelectionLine);
    }

    [TestMethod]
    public void ARowThatCannotBeUsedCannotBeChecked()
    {
        var panel = new Panel();
        panel.RunToReview(FakeResult.Of(
            new FakeRowSpec("Usable"),
            new FakeRowSpec("Already there", CanUse: false, StartsChecked: true)));
        UseRow muted = panel.Machine.Review!.Rows[1];

        Assert.IsFalse(muted.CanUse);
        Assert.IsFalse(muted.IsChecked, "A row that cannot be used started checked.");
        Assert.AreEqual(FakeStageAdapter.NotUsable, muted.Reason, "A row that cannot be used does not say why.");

        panel.Ui.Do(() => muted.IsChecked = true);
        Assert.IsFalse(muted.IsChecked, "A row that cannot be used was checked.");
        Assert.AreEqual("0 of 1 selected", panel.Machine.SelectionLine);
        Assert.IsFalse(panel.Machine.ApplyCommand.CanExecute(null));
    }

    [TestMethod]
    public void ApplyIsOffWithNothingChecked()
    {
        var panel = new Panel();
        panel.RunToReview(FakeResult.Of(new FakeRowSpec("Volume"), new FakeRowSpec("Issue")));

        Assert.IsFalse(panel.Machine.ApplyCommand.CanExecute(null), "Apply is on with nothing checked.");
        panel.Press(panel.Machine.ApplyCommand);
        Assert.AreEqual(0, panel.Adapter.ApplyCalls, "Apply ran with nothing checked.");

        panel.Ui.Do(() => panel.Machine.Review!.Rows[1].IsChecked = true);
        Assert.IsTrue(panel.Machine.ApplyCommand.CanExecute(null), "Apply stayed off with a row checked.");
    }

    [TestMethod]
    public void AFailedApplyKeepsTheReviewAndEveryChoice()
    {
        const string failure = "PaperRoute could not save your data: the disk is full.";
        var held = new TaskCompletionSource<StageOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        var panel = new Panel((adapter, _) => adapter.Applies = _ => held.Task);
        panel.RunToReview(FakeResult.Of(
            new FakeRowSpec("Volume", StartsChecked: true),
            new FakeRowSpec("Issue"),
            new FakeRowSpec("Pages", StartsChecked: true)));
        StageReview review = panel.Machine.Review!;

        panel.Press(panel.Machine.ApplyCommand);
        Assert.AreEqual(StageStep.Applying, panel.Machine.Step);
        Assert.IsTrue(panel.Machine.IsInputBlocked, "Input did not wait while applying.");
        Assert.AreEqual(TimeSpan.FromMilliseconds(200), StageViewModel.ApplyingHintDelay, "\"Applying...\" shows after 200 ms (rule 9's step table).");
        Assert.AreEqual(StageViewModel.ApplyingHintDelay, panel.Hint.Delay);
        panel.Ui.Do(() => Assert.IsTrue(panel.Hint.Fire()));
        Assert.AreEqual(StageViewModel.ApplyingText, panel.Machine.StatusLine);

        held.SetResult(StageOutcome.Failed(failure));
        panel.WaitFor(() => panel.Machine.Step == StageStep.Review, "A failed apply did not go back to Review.");
        Assert.IsTrue(panel.Machine.IsOpen, "A failed apply closed the panel.");
        Assert.IsFalse(panel.Machine.IsInputBlocked);
        Assert.AreSame(review, panel.Machine.Review, "A failed apply replaced the review.");
        Assert.AreEqual(failure, panel.Machine.StatusLine);
        CollectionAssert.AreEqual(new[] { true, false, true }, review.Rows.Select(row => row.IsChecked).ToArray(), "A failed apply changed a choice.");
        Assert.IsTrue(panel.Machine.ApplyCommand.CanExecute(null), "Apply is off after a failed apply.");
    }

    [TestMethod]
    public void ApplyingGreysNothingAndAPressWaits()
    {
        var held = new TaskCompletionSource<StageOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        var panel = new Panel((adapter, _) =>
        {
            adapter.Applies = _ => held.Task;
            adapter.SelectWith = new SelectAction("Select all", "Select none");
        });
        panel.RunToReview(FakeResult.Of(new FakeRowSpec("Volume", StartsChecked: true), new FakeRowSpec("Issue")));
        StageReview review = panel.Machine.Review!;
        ICommand[] buttons =
        [
            panel.Machine.ApplyCommand,
            panel.Machine.SelectAllCommand,
            panel.Machine.SelectNoneCommand,
            panel.Machine.BackCommand,
            panel.Machine.CloseCommand,
        ];

        // Rule 9: while the apply waits nothing greys, so the button the
        // person pressed keeps the keyboard; each press waits with the input.
        panel.Press(panel.Machine.ApplyCommand);
        Assert.AreEqual(StageStep.Applying, panel.Machine.Step);
        Assert.IsTrue(panel.Machine.IsInputBlocked);
        foreach (ICommand button in buttons)
        {
            Assert.IsTrue(button.CanExecute(null), "A review button greyed while the apply waited (rule 9).");
            panel.Press(button);
        }

        Assert.AreEqual(StageStep.Applying, panel.Machine.Step, "A press while the apply waited moved the panel.");
        Assert.IsTrue(panel.Machine.IsOpen, "Close closed the panel while the apply waited.");
        Assert.AreSame(review, panel.Machine.Review, "Back dropped the review while the apply waited.");
        Assert.AreEqual(1, panel.Adapter.ApplyCalls, "Apply ran again while the first apply waited.");
        CollectionAssert.AreEqual(new[] { true, false }, review.Rows.Select(row => row.IsChecked).ToArray(), "Select all or none acted while the apply waited.");

        held.SetResult(StageOutcome.Failed("PaperRoute could not save your data: the disk is full."));
        panel.WaitFor(() => panel.Machine.Step == StageStep.Review && !panel.Machine.IsInputBlocked, "The refused apply did not go back to Review.");
        Assert.IsTrue(panel.Machine.ApplyCommand.CanExecute(null), "Apply is off after the refused apply.");
    }

    [TestMethod]
    public void ASuccessfulApplyClosesAndGivesItsNotice()
    {
        const string notice = "Filled 2 empty fields from Crossref.";
        var panel = new Panel((adapter, _) => adapter.Applies = _ => Task.FromResult(StageOutcome.Done(notice)));
        var closed = new List<StageClosedEventArgs>();
        panel.Machine.Closed += (_, e) => closed.Add(e);
        panel.RunToReview(FakeResult.Of(new FakeRowSpec("Volume", StartsChecked: true)));

        panel.Press(panel.Machine.ApplyCommand);
        panel.WaitFor(() => !panel.Machine.IsOpen, "A successful apply did not close the panel.");

        Assert.HasCount(1, closed);
        Assert.AreEqual(notice, closed[0].Notice, "The apply's notice was not given to the window.");
        Assert.AreEqual(1, panel.Adapter.ApplyCalls);
        foreach (ICommand command in new ICommand[] { panel.Machine.RunCommand, panel.Machine.ApplyCommand, panel.Machine.BackCommand, panel.Machine.CloseCommand })
        {
            Assert.IsFalse(command.CanExecute(null), "A closed panel still has a button on.");
        }
    }

    [TestMethod]
    public void BackReturnsToInputWithTheInputKept()
    {
        var panel = new Panel((adapter, _) => adapter.Input = "10.1000/kept");
        panel.RunToReview(FakeResult.Of(new FakeRowSpec("Volume", StartsChecked: true)));
        Assert.AreEqual("Back", panel.Machine.Texts.BackLabel);

        panel.Press(panel.Machine.BackCommand);
        Assert.AreEqual(StageStep.Input, panel.Machine.Step);
        Assert.IsNull(panel.Machine.Review, "Back kept the review.");
        Assert.AreEqual("10.1000/kept", panel.Adapter.Input, "Back lost the input.");
        Assert.IsTrue(panel.Machine.CanRun);
        Assert.AreEqual(0, panel.Adapter.ApplyCalls);
    }

    [TestMethod]
    public void AnAdaptersFaultInItsReviewReturnsThePanelToInput()
    {
        var panel = new Panel((adapter, _) =>
        {
            adapter.Input = "10.1000/kept";
            adapter.ReviewFails = new InvalidOperationException("An adapter's fault.");
        });
        FakeRun run = panel.Run();
        Assert.IsTrue(run.Progress("Looking up 1 of 1...").Wait(Limit));

        run.Finish(FakeResult.Of(new FakeRowSpec("Volume")));
        panel.WaitFor(() => panel.Machine.Step == StageStep.Input, "An adapter's fault in its review left the panel in Running.");
        Assert.IsTrue(panel.Machine.IsOpen);
        Assert.IsNull(panel.Machine.Review);
        Assert.AreEqual(string.Empty, panel.Machine.StatusLine, "The run's last progress sentence stayed after the fault.");
        Assert.AreEqual("10.1000/kept", panel.Adapter.Input, "The fault lost the input.");
        Assert.IsTrue(panel.Machine.RunCommand.CanExecute(null), "Run stayed off after the fault.");
        Assert.IsTrue(panel.Machine.CloseCommand.CanExecute(null), "Close stayed off after the fault.");
    }

    [TestMethod]
    public void OneRunAtATime()
    {
        var panel = new Panel();
        FakeRun run = panel.Run();

        Assert.IsFalse(panel.Machine.RunCommand.CanExecute(null), "Run is on while a run goes on.");
        panel.Press(panel.Machine.RunCommand);
        Assert.AreEqual(1, panel.Adapter.SnapshotCalls, "A second run started while one went on.");
        Task<bool> side = panel.Ui.Enter(() => panel.Machine.SideRunAsync("side", _ => Task.FromResult("found"), _ => { }));
        Assert.IsTrue(side.IsCompleted);
        Assert.IsFalse(side.Result, "A side run started while a run went on.");

        run.Finish(FakeResult.Of(new FakeRowSpec("Volume")));
        panel.WaitFor(() => panel.Machine.Step == StageStep.Review, "The run did not end.");
        Assert.AreEqual(1, panel.Adapter.RunCalls);
    }

    [TestMethod]
    public void AbandonStopsTheRunClosesAndSaysNothing()
    {
        var panel = new Panel();
        var closed = new List<StageClosedEventArgs>();
        panel.Machine.Closed += (_, e) => closed.Add(e);
        FakeRun run = panel.Run();
        Assert.IsTrue(run.Progress("Looking up 1 of 2...").Wait(Limit));
        panel.WaitFor(() => panel.Machine.StatusLine == "Looking up 1 of 2...", "The progress did not arrive.");

        panel.Ui.Do(panel.Machine.Abandon);
        Assert.IsTrue(run.Run.Cancel.IsCancellationRequested, "Abandon did not cancel the run.");
        Assert.IsFalse(panel.Machine.IsOpen);
        Assert.HasCount(1, closed);
        Assert.IsNull(closed[0].Notice, "Abandon gave a notice.");
        Assert.IsFalse(panel.Ticker.IsRunning, "Abandon left the ticker going.");

        run.Finish(FakeResult.Of(new FakeRowSpec("A late row", StartsChecked: true)));
        Assert.IsGreaterThan(0, panel.Ui.RunPosted(Limit));
        Assert.IsEmpty(panel.Adapter.ReviewThreads, "An abandoned run's result was shown.");
        Assert.AreEqual(0, panel.Adapter.ApplyCalls, "An abandoned run wrote something.");
        Assert.AreEqual(0, panel.Adapter.RecordCalls);
        Assert.AreEqual("Looking up 1 of 2...", panel.Machine.StatusLine, "Abandon said something.");
        Assert.HasCount(1, closed);
    }

    [TestMethod]
    public void ASideRunHasTheSameStopAndWorker()
    {
        int ui = Environment.CurrentManagedThreadId;
        var panel = new Panel();
        var published = new List<(int Thread, string Value)>();

        // A side run that waits for Stop.
        var began = new TaskCompletionSource<(int Thread, SynchronizationContext? Context, StageRunContext Run)>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<bool> first = panel.Ui.Enter(() => panel.Machine.SideRunAsync(
            "the name typed",
            async run =>
            {
                began.SetResult((Environment.CurrentManagedThreadId, SynchronizationContext.Current, run));
                await Task.Delay(Timeout.Infinite, run.Cancel).ConfigureAwait(false);
                return "never";
            },
            value => published.Add((Environment.CurrentManagedThreadId, value))));
        Assert.IsTrue(began.Task.Wait(Limit), "The side run did not start.");
        (int thread, SynchronizationContext? context, StageRunContext sideRun) = began.Task.Result;
        Assert.AreNotEqual(ui, thread, "The side run's work ran on the interface thread.");
        Assert.IsNotInstanceOfType<InterfaceThread>(context);
        Assert.AreEqual("the name typed", sideRun.Snapshot);
        Assert.IsTrue(panel.Machine.IsSideRunning);
        Assert.IsFalse(panel.Machine.RunCommand.CanExecute(null), "Run is on while a side run goes on.");

        panel.Press(panel.Machine.StopCommand);
        Assert.IsTrue(sideRun.Cancel.IsCancellationRequested, "Stop did not cancel the side run.");
        Assert.IsFalse(panel.Machine.IsSideRunning);
        Assert.AreEqual(FakeStageAdapter.FakeTexts.Stopped, panel.Machine.StatusLine);
        panel.WaitFor(() => first.IsCompleted, "The stopped side run did not end.");
        Assert.IsFalse(first.Result);

        // A side run that fails: its words are made on the worker.
        Task<bool> second = panel.Ui.Enter(() => panel.Machine.SideRunAsync<string>(
            "the name typed",
            _ => throw new HttpRequestException("The request timed out."),
            value => published.Add((Environment.CurrentManagedThreadId, value))));
        panel.WaitFor(() => second.IsCompleted, "The failed side run did not end.");
        Assert.IsFalse(second.Result);
        Assert.AreEqual(FakeOnlineServices.WordsPrefix + "The request timed out.", panel.Machine.StatusLine);
        Assert.HasCount(1, panel.Services.WordThreads);
        Assert.AreNotEqual(ui, panel.Services.WordThreads.Single(), "The side run's failure was put into words on the interface thread.");

        // A side run that finds: published on the interface thread.
        Task<bool> third = panel.Ui.Enter(() => panel.Machine.SideRunAsync(
            "the name typed",
            _ => Task.FromResult("Journal of Examples"),
            value => published.Add((Environment.CurrentManagedThreadId, value))));
        panel.WaitFor(() => third.IsCompleted, "The side run did not end.");
        Assert.IsTrue(third.Result);
        CollectionAssert.AreEqual(new[] { (ui, "Journal of Examples") }, published, "Only the finding side run publishes, on the interface thread.");
    }

    [TestMethod]
    public void NothingIsAppliedWithoutThePerson()
    {
        int rowActs = 0;
        int reviewActs = 0;
        var panel = new Panel((adapter, _) =>
        {
            adapter.StopWith = StopKind.KeepFound;
            adapter.RowActions = () => [new RowAction("Ignore", _ =>
            {
                rowActs++;
                return Task.FromResult(StageOutcome.Done(null));
            })];
            adapter.ReviewActions = [new ReviewAction("Copy", _ =>
            {
                reviewActs++;
                return Task.FromResult(StageOutcome.Done(null));
            }, closesWhenDone: false)];
        });

        // A run that finds, choices changed, Back.
        panel.RunToReview(FakeResult.Of(new FakeRowSpec("Volume", StartsChecked: true), new FakeRowSpec("Issue")));
        panel.Ui.Do(() => panel.Machine.Review!.Rows[1].IsChecked = true);
        panel.Ui.Do(() => panel.Machine.Review!.Rows[0].IsChecked = false);
        panel.Press(panel.Machine.BackCommand);

        // A run stopped early, its review kept, then closed.
        FakeRun stopped = panel.Run();
        stopped.FinishWhenStopped(FakeResult.Of(new FakeRowSpec("Pages", StartsChecked: true)));
        panel.Press(panel.Machine.StopCommand);
        panel.WaitFor(() => panel.Machine.Step == StageStep.Review, "The stopped run did not reach Review.");
        panel.Press(panel.Machine.BackCommand);

        // A run that fails.
        FakeRun failing = panel.Run();
        failing.Fail(new InvalidOperationException("No answer."));
        panel.WaitFor(() => panel.Machine.Step == StageStep.Input, "The failure did not end the run.");

        Assert.AreEqual(0, panel.Adapter.ApplyCalls, "The machine applied without Apply.");
        Assert.AreEqual(0, panel.Adapter.RecordCalls, "An adapter that does not record on arrival recorded.");
        Assert.AreEqual(0, rowActs, "A row action ran without its button.");
        Assert.AreEqual(0, reviewActs, "A review action ran without its button.");

        // Rule 5's exception: an adapter that records on arrival records when
        // its run ends, also after a Stop, and still applies only by Apply.
        var recording = new Panel((adapter, _) =>
        {
            adapter.Records = true;
            adapter.StopWith = StopKind.KeepFound;
        });
        recording.RunToReview(FakeResult.Of(new FakeRowSpec("A match", StartsChecked: true)));
        Assert.AreEqual(1, recording.Adapter.RecordCalls, "The matches were not recorded when the run ended.");
        recording.Press(recording.Machine.BackCommand);
        FakeRun recordingStopped = recording.Run();
        recordingStopped.FinishWhenStopped(FakeResult.Of(new FakeRowSpec("Another match", StartsChecked: true)));
        recording.Press(recording.Machine.StopCommand);
        recording.WaitFor(() => recording.Machine.Step == StageStep.Review && recording.Adapter.RecordCalls == 2, "The matches found before a Stop were not recorded.");
        Assert.AreEqual(0, recording.Adapter.ApplyCalls, "Recording on arrival applied.");

        recording.Press(recording.Machine.ApplyCommand);
        recording.WaitFor(() => !recording.Machine.IsOpen, "Apply did not apply.");
        Assert.AreEqual(1, recording.Adapter.ApplyCalls);
    }

    [TestMethod]
    public void OnlyCheckForPublicationsRecordsOnArrival()
    {
        // Every adapter of the interface (none yet: each adapter's pull
        // request brings its own), by reflection.
        string[] recording = [.. AdaptersThatRecordOnArrival(typeof(StageViewModel).Assembly)];
        Assert.IsEmpty(recording.Where(name => name != RecordingAdapter),
            "Only Check for Publications records on arrival (rule 5): " + string.Join(", ", recording));

        // The check's teeth: the test's fake adapter, which can record on
        // arrival, is found by the same reflection.
        CollectionAssert.Contains(AdaptersThatRecordOnArrival(typeof(StageMachineTests).Assembly).ToArray(), nameof(FakeStageAdapter),
            "The check does not see an adapter that overrides RecordsOnArrival.");
    }

    [TestMethod]
    public void TheElapsedTimeStopsWhileHiddenAndTheRunGoesOn()
    {
        var panel = new Panel();
        FakeRun run = panel.Run();
        Assert.IsTrue(panel.Ticker.IsRunning, "The ticker did not start with the run.");

        panel.Ui.Do(() => panel.Ticker.Advance(TimeSpan.FromSeconds(3)));
        Assert.AreEqual(TimeSpan.FromSeconds(3), panel.Machine.Elapsed);

        panel.Ui.Do(panel.Machine.Hidden);
        Assert.IsFalse(panel.Ticker.IsRunning, "A hidden page's ticker kept going.");
        panel.Ui.Do(() => panel.Ticker.Advance(TimeSpan.FromSeconds(5)));
        Assert.AreEqual(TimeSpan.FromSeconds(3), panel.Machine.Elapsed, "The elapsed time moved while hidden.");

        panel.Ui.Do(panel.Machine.Shown);
        Assert.IsTrue(panel.Ticker.IsRunning, "The ticker did not start again when shown.");
        Assert.AreEqual(TimeSpan.FromSeconds(8), panel.Machine.Elapsed, "The elapsed time is not read from the run's start.");

        // Hidden again, the run goes on to its review, which waits.
        panel.Ui.Do(panel.Machine.Hidden);
        run.Finish(FakeResult.Of(new FakeRowSpec("Volume", StartsChecked: true)));
        panel.WaitFor(() => panel.Machine.Step == StageStep.Review, "The run did not go on while its page was hidden.");
        Assert.AreEqual(0, panel.Adapter.ApplyCalls, "A review that ended while hidden was applied.");

        panel.Ui.Do(panel.Machine.Shown);
        Assert.IsFalse(panel.Ticker.IsRunning, "The ticker started with no run going on.");
        Assert.AreEqual(TimeSpan.FromSeconds(8), panel.Machine.Elapsed);
    }

    [TestMethod]
    public void AdaptersKeepToTheirRules()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "ViewModelSources");
        Assert.IsTrue(File.Exists(Path.Combine(root, "Stage", "StageViewModel.cs")), "The view models' sources were not copied to the test output.");

        // Every adapter's source (none yet: each adapter's pull request
        // brings its own under Stage/Adapters/).
        string adapters = Path.Combine(root, "Stage", "Adapters");
        string[] files = Directory.Exists(adapters) ? Directory.GetFiles(adapters, "*.cs", SearchOption.AllDirectories) : [];
        string[] breaks = [.. files.SelectMany(file => RuleBreaks(File.ReadAllLines(file))
            .Select(found => Path.GetRelativePath(root, file).Replace('\\', '/') + ": " + found))];
        Assert.IsEmpty(breaks, "An adapter does what only the machine or its door may:" + Environment.NewLine + string.Join(Environment.NewLine, breaks));

        // The scan's teeth: each forbidden use in an adapter's code is found,
        // and a comment that names one is not.
        string[] forbidden =
        [
            "        return await Task.Run(() => Lookup(snapshot));",
            "        string why = OnlineAccess.BlockedMessage(\"crossref\");",
            "        string name = nameof(OnlineAccess);",
            "    private readonly OnlineAccess _gate;",
            "        Dispatcher.UIThread.Post(() => Changed());",
            "        using var client = new HttpClient();",
            "        MessageBox.Show(\"Done\");",
            "        await window.ShowDialog(owner);",
            "#pragma warning disable RS0030",
            "#pragma warning disable",
        ];
        foreach (string line in forbidden)
        {
            Assert.HasCount(1, RuleBreaks([line]), "The scan missed: " + line);
        }

        string[] allowed =
        [
            "        // Task.Run and the dispatcher belong to the machine, never here.",
            "        CrossrefWork? found = await source.LookupAsync(snapshot.Doi, run.Cancel);",
            "#pragma warning restore CA1822",
        ];
        Assert.IsEmpty(RuleBreaks(allowed), "The scan found a break in allowed code.");
    }

    [TestMethod]
    public void TheRunReadsOnlyItsSnapshot()
    {
        int ui = Environment.CurrentManagedThreadId;
        var session = new WatchedSession([new Manuscript { Title = "Before the run" }]);
        var panel = new Panel(session: session);

        FakeRun run = panel.Run();

        // The library changes after Run was pressed: the run must not see it.
        panel.Ui.Do(() => session.Manuscripts[0].Title = "Changed after Run");
        CollectionAssert.AreEqual(new[] { "Before the run" }, run.Snapshot.Titles.ToArray(), "The snapshot was not taken when Run was pressed.");
        Assert.AreEqual(1, panel.Adapter.SnapshotCalls);

        run.Finish(new FakeResult([new FakeRowSpec("Before the run")], run.Snapshot.Titles));
        panel.WaitFor(() => panel.Machine.Step == StageStep.Review, "The run did not end.");
        Assert.IsEmpty(session.Violations, "The run read the session: " + string.Join("; ", session.Violations));

        // One snapshot for the whole run, taken on the interface thread when
        // Run was pressed: none was taken again on the worker or at the end.
        CollectionAssert.AreEqual(new[] { ui }, panel.Adapter.SnapshotThreads.ToArray(), "A snapshot was taken off the interface thread or more than once.");

        // The rule's teeth: an adapter whose run reads the session is caught.
        var watched = new WatchedSession([new Manuscript { Title = "Read in the run" }]);
        var broken = new Panel((adapter, _) => adapter.TouchesTheSessionInRun = true, watched);
        broken.RunToReview(FakeResult.Of(new FakeRowSpec("A row")));
        CollectionAssert.Contains(watched.Violations.ToArray(), "Manuscripts was read on a thread other than the interface thread",
            "The watched session did not see a run read it.");
    }

    [TestMethod]
    public void ASaveStartedMidRunIsNeverRead()
    {
        var session = new WatchedSession([new Manuscript { Title = "A paper" }]);
        var panel = new Panel(session: session);
        FakeRun run = panel.Run();

        // Another host's library save starts while the run waits, and
        // normalises the records in place on its worker.
        Task<SaveOutcome> save = panel.Ui.Enter(() => session.SaveAsync(CancellationToken.None));
        Assert.IsTrue(session.WaitUntilNormalised(Limit), "The other host's save did not start.");

        run.Finish(new FakeResult([new FakeRowSpec("A paper")], run.Snapshot.Titles));
        panel.WaitFor(() => panel.Machine.Step == StageStep.Review, "The run did not end.");
        CollectionAssert.AreEqual(new[] { "A paper" }, ((FakeResult)panel.Machine.Review!.Result).Titles.ToArray(), "The run saw the save's half-done records.");

        session.EndSave();
        panel.WaitFor(() => save.IsCompleted, "The other host's save did not end.");
        Assert.IsEmpty(session.Violations, "The run read the session: " + string.Join("; ", session.Violations));

        // The rule's teeth: a run that reads the session while the save runs
        // is caught.
        var watched = new WatchedSession([new Manuscript { Title = "Read during the save" }]);
        var broken = new Panel((adapter, _) => adapter.TouchesTheSessionInRun = true, watched);
        FakeRun brokenRun = broken.Run();
        Task<SaveOutcome> brokenSave = broken.Ui.Enter(() => watched.SaveAsync(CancellationToken.None));
        Assert.IsTrue(watched.WaitUntilNormalised(Limit), "The second save did not start.");
        brokenRun.Finish(FakeResult.Of(new FakeRowSpec("A row")));
        broken.WaitFor(() => broken.Machine.Step == StageStep.Review, "The broken run did not end.");
        CollectionAssert.Contains(watched.Violations.ToArray(), "Manuscripts was read while a library save ran",
            "The watched session did not see a run read it during a save.");
        watched.EndSave();
        broken.WaitFor(() => brokenSave.IsCompleted, "The second save did not end.");
    }

    [TestMethod]
    public void SelectAllChecksOnlyUsableRowsAndSelectNoneClearsAll()
    {
        var panel = new Panel((adapter, _) => adapter.SelectWith = new SelectAction("Select all", "Select none"));
        panel.RunToReview(FakeResult.Of(
            new FakeRowSpec("First"),
            new FakeRowSpec("Already published", CanUse: false),
            new FakeRowSpec("Second", StartsChecked: true),
            new FakeRowSpec("Third")));
        IReadOnlyList<UseRow> rows = panel.Machine.Review!.Rows;

        panel.Press(panel.Machine.SelectAllCommand);
        CollectionAssert.AreEqual(new[] { true, false, true, true }, rows.Select(row => row.IsChecked).ToArray(), "Select all did not check exactly the usable rows.");
        Assert.AreEqual("3 of 3 selected", panel.Machine.SelectionLine);
        Assert.AreEqual("Fill 3 Fields", panel.Machine.ApplyLabel);

        panel.Press(panel.Machine.SelectNoneCommand);
        Assert.IsTrue(rows.All(row => !row.IsChecked), "Select none left a row checked.");
        Assert.AreEqual("0 of 3 selected", panel.Machine.SelectionLine);
        Assert.IsFalse(panel.Machine.ApplyCommand.CanExecute(null));

        var plain = new Panel();
        plain.RunToReview(FakeResult.Of(new FakeRowSpec("First")));
        Assert.IsFalse(plain.Machine.SelectAllCommand.CanExecute(null), "Select all is on for an adapter without it.");
    }

    [TestMethod]
    public void SelectAllNewSkipsTheFilteredRows()
    {
        var panel = new Panel((adapter, _) =>
            adapter.SelectWith = new SelectAction("Select All New", "Select None", row => row.Status != "[Duplicate]"));
        panel.RunToReview(FakeResult.Of(
            new FakeRowSpec("New one"),
            new FakeRowSpec("A duplicate", StartsChecked: true, IsDuplicate: true),
            new FakeRowSpec("New two"),
            new FakeRowSpec("Unreadable", CanUse: false)));
        IReadOnlyList<UseRow> rows = panel.Machine.Review!.Rows;

        panel.Press(panel.Machine.SelectAllCommand);
        CollectionAssert.AreEqual(new[] { true, false, true, false }, rows.Select(row => row.IsChecked).ToArray(),
            "Select All New did not check exactly the usable rows that are not duplicates.");
        Assert.AreEqual("2 of 3 selected", panel.Machine.SelectionLine);
    }

    [TestMethod]
    public void ARowActionWaitsRollsBackAndReturnsToItsRow()
    {
        const string ignored = "Ignored. Later checks will not show this match again.";
        const string failure = "PaperRoute could not save your data: the disk is full.";
        var outcomes = new Queue<TaskCompletionSource<StageOutcome>>();
        var panel = new Panel((adapter, _) => adapter.RowActions = () => [new RowAction("Ignore", row =>
        {
            row.Status = ignored;
            return outcomes.Dequeue().Task;
        })]);
        panel.RunToReview(FakeResult.Of(new FakeRowSpec("A match", StartsChecked: true), new FakeRowSpec("Another match", StartsChecked: true)));
        UseRow row = panel.Machine.Review!.Rows[1];

        // Refused: input waits, then the row comes back as it was.
        var refused = new TaskCompletionSource<StageOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        outcomes.Enqueue(refused);
        Task press = panel.Ui.Enter(() => panel.Machine.PressRowActionAsync(row, row.Actions[0]));
        Assert.AreEqual(StageStep.Applying, panel.Machine.Step, "A row action did not wait as an apply does.");
        Assert.IsTrue(panel.Machine.IsInputBlocked);
        foreach (ICommand button in new ICommand[] { panel.Machine.ApplyCommand, panel.Machine.BackCommand, panel.Machine.CloseCommand })
        {
            Assert.IsTrue(button.CanExecute(null), "A review button greyed while a row action waited (rule 9).");
            panel.Press(button);
        }

        Assert.AreEqual(StageStep.Applying, panel.Machine.Step, "A press while the row action waited moved the panel.");
        Assert.IsTrue(panel.Machine.IsOpen, "Close closed the panel while a row action waited.");
        Assert.AreEqual(0, panel.Adapter.ApplyCalls, "Apply ran while a row action waited.");

        refused.SetResult(StageOutcome.Failed(failure));
        panel.WaitFor(() => press.IsCompleted, "The row action did not end.");
        Assert.AreEqual(StageStep.Review, panel.Machine.Step);
        Assert.IsTrue(panel.Machine.IsOpen, "A row action closed the panel.");
        Assert.IsFalse(panel.Machine.IsInputBlocked);
        Assert.AreEqual(string.Empty, row.Status, "A failed row action left its row changed.");
        Assert.IsTrue(row.IsChecked);
        Assert.AreSame(row, panel.Machine.ReturnRow, "The keyboard does not go back to the row.");
        Assert.AreEqual(failure, panel.Machine.StatusLine);

        // Done: the row keeps its new status and the line says so.
        var done = new TaskCompletionSource<StageOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        outcomes.Enqueue(done);
        press = panel.Ui.Enter(() => panel.Machine.PressRowActionAsync(row, row.Actions[0]));
        done.SetResult(StageOutcome.Done(ignored));
        panel.WaitFor(() => press.IsCompleted, "The row action did not end.");
        Assert.AreEqual(StageStep.Review, panel.Machine.Step);
        Assert.AreEqual(ignored, row.Status);
        Assert.AreEqual(ignored, panel.Machine.StatusLine);
        Assert.AreSame(row, panel.Machine.ReturnRow);
        Assert.AreEqual(0, panel.Adapter.ApplyCalls, "A row action ran Apply.");
    }

    // Each forbidden use in an adapter's code (2.3): the code of each line,
    // comments left out.
    internal static IEnumerable<string> RuleBreaks(IEnumerable<string> lines)
    {
        foreach (string line in lines)
        {
            int comment = line.IndexOf("//", StringComparison.Ordinal);
            string code = comment >= 0 ? line[..comment] : line;
            foreach (Match found in ForbiddenInAnAdapter().Matches(code))
            {
                yield return found.Value.Trim() + " in: " + line.Trim();
            }
        }
    }

    // The adapters that declare RecordsOnArrival themselves, by type name.
    internal static IEnumerable<string> AdaptersThatRecordOnArrival(Assembly assembly)
    {
        MethodInfo getter = typeof(IStageAdapter).GetProperty(nameof(IStageAdapter.RecordsOnArrival))!.GetMethod!;
        foreach (Type type in assembly.GetTypes().Where(type => !type.IsAbstract && typeof(IStageAdapter).IsAssignableFrom(type)))
        {
            InterfaceMapping map = type.GetInterfaceMap(typeof(IStageAdapter));
            MethodInfo target = map.TargetMethods[Array.IndexOf(map.InterfaceMethods, getter)];
            MethodInfo? overridden = type.GetProperty(nameof(IStageAdapter.RecordsOnArrival), BindingFlags.Public | BindingFlags.Instance)?.GetMethod;
            Type? declaring = target.IsVirtual && overridden is not null ? overridden.DeclaringType : target.DeclaringType;
            bool baseDefault = declaring is { IsGenericType: true } && declaring.GetGenericTypeDefinition() == typeof(StageAdapter<,>);
            if (!baseDefault)
            {
                yield return type.Name;
            }
        }
    }

    [GeneratedRegex(@"\bTask\.Run\b|\bOnlineAccess\b|Dispatcher|\bHttpClient\b|\bMessageBox\b|\bShowDialog\b|#pragma\s+warning\s+disable(\s*$|.*\bRS0030\b)", RegexOptions.CultureInvariant)]
    private static partial Regex ForbiddenInAnAdapter();

    // One open panel over the fakes, made on the test's interface thread.
    private sealed class Panel
    {
        public Panel(Action<FakeStageAdapter, FakeOnlineServices>? set = null, WatchedSession? session = null)
        {
            Adapter = new FakeStageAdapter(session);
            set?.Invoke(Adapter, Services);
            Machine = Ui.Enter(() => new StageViewModel(Adapter, Services, Ticker, Hint));
        }

        public InterfaceThread Ui { get; } = new();

        public FakeOnlineServices Services { get; } = new();

        public ManualTicker Ticker { get; } = new();

        public ManualDebouncer Hint { get; } = new();

        public FakeStageAdapter Adapter { get; }

        public StageViewModel Machine { get; }

        public void Press(ICommand command) => Ui.Do(() => command.Execute(null));

        public void WaitFor(Func<bool> state, string what) => Assert.IsTrue(Ui.RunUntil(state, Limit), what);

        // Presses Run and returns the run it started.
        public FakeRun Run()
        {
            Press(Machine.RunCommand);
            return Adapter.NextRun();
        }

        public void RunToReview(FakeResult result)
        {
            FakeRun run = Run();
            run.Finish(result);
            WaitFor(() => Machine.Step == StageStep.Review && !Machine.IsInputBlocked, "The run's result did not reach Review.");
        }
    }
}
