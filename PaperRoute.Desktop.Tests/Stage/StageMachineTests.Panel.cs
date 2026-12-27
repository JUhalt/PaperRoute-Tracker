using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.Stage;

// What build 7's panel view and its first adapter needed of the machine
// (STAGEFILL): the gate stopping a run, a label that counts, a review's own
// line, and the plain values the view shows.
public sealed partial class StageMachineTests
{
    private const string Offline = "Work offline is on, so PaperRoute didn't go online.";

    // Work offline turned on during a run ends it as Stop does: a stage that
    // keeps what it found shows it, with the gate's reason and not the
    // person's Stop.
    [TestMethod]
    public void TheGateStopsARunAndWhatWasFoundIsKeptWithItsReason()
    {
        var panel = new Panel((adapter, _) => adapter.StopWith = StopKind.KeepFound);
        FakeRun run = panel.Run();
        run.FinishWhenStopped(FakeResult.Of(new FakeRowSpec("Found before", StartsChecked: true)));

        panel.Ui.Do(() => panel.Services.Change(services => services.Blocked[FakeStageAdapter.ServiceName] = Offline));
        Assert.IsTrue(run.Run.Cancel.IsCancellationRequested, "The run went on after the gate was closed.");
        panel.WaitFor(() => panel.Machine.Step == StageStep.Review, "What was found did not reach the review.");

        Assert.AreEqual("Stopped early: " + Offline, panel.Machine.StatusLine);
        Assert.IsTrue(panel.Machine.HasRows);
        panel.Press(panel.Machine.BackCommand);
        Assert.IsFalse(panel.Machine.RunCommand.CanExecute(null), "Run is on while its service is blocked.");
        Assert.AreEqual(Offline, panel.Machine.BlockReason);
    }

    // For a stage that drops what it found, the panel is back at its input,
    // with the reason beside Run; a change that blocks nothing stops nothing.
    [TestMethod]
    public void TheGateStopsARunThatKeepsNothing()
    {
        var panel = new Panel();
        FakeRun run = panel.Run();

        panel.Ui.Do(() => panel.Services.Change(services => services.Blocked["another-service"] = Offline));
        Assert.IsFalse(run.Run.Cancel.IsCancellationRequested, "Another service's switch stopped the run.");

        panel.Ui.Do(() => panel.Services.Change(services => services.Blocked[FakeStageAdapter.ServiceName] = Offline));
        Assert.IsTrue(run.Run.Cancel.IsCancellationRequested);
        Assert.AreEqual(StageStep.Input, panel.Machine.Step);
        Assert.AreEqual(FakeStageAdapter.FakeTexts.Stopped, panel.Machine.StatusLine);
        Assert.AreEqual(Offline, panel.Machine.BlockReason);
        run.Finish(FakeResult.Of(new FakeRowSpec("Too late")));
    }

    // A lookup the gate refused has given its reason in the review's line
    // already: it is said once.
    [TestMethod]
    public void TheGatesReasonIsSaidOnce()
    {
        var panel = new Panel((adapter, _) =>
        {
            adapter.StopWith = StopKind.KeepFound;
            adapter.Line = "Stopped early: " + Offline;
        });
        FakeRun run = panel.Run();
        run.FinishWhenStopped(FakeResult.Of());
        panel.Ui.Do(() => panel.Services.Change(services => services.Blocked[FakeStageAdapter.ServiceName] = Offline));
        panel.WaitFor(() => panel.Machine.Step == StageStep.Review, "The stopped run did not reach the review.");
        Assert.AreEqual("Stopped early: " + Offline, panel.Machine.StatusLine);
    }

    // A review with nothing to use: its own line, or the adapter's
    // "nothing found"; Close is the one button unless a part says why.
    [TestMethod]
    public void AReviewWithNoRowsOffersOnlyClose()
    {
        var panel = new Panel();
        panel.RunToReview(FakeResult.Of());
        Assert.AreEqual(FakeStageAdapter.FakeTexts.NothingFound, panel.Machine.StatusLine);
        Assert.IsFalse(panel.Machine.HasRows);
        Assert.IsFalse(panel.Machine.CanGoBack, "Back is offered with nothing to try again.");
        Assert.AreEqual("Close", panel.Machine.CloseLabel);
        Assert.IsFalse(panel.Machine.ApplyCommand.CanExecute(null));

        var told = new Panel((adapter, _) =>
        {
            adapter.Line = "1 was not looked up.";
            adapter.Extra = new StageNotes("Not looked up:", ["A title: why"]);
        });
        told.RunToReview(FakeResult.Of());
        Assert.AreEqual("1 was not looked up.", told.Machine.StatusLine);
        Assert.IsTrue(told.Machine.CanGoBack, "A run that could not look up offers no way to try again.");
    }

    [TestMethod]
    public void TheElapsedTimeReadsInMinutesThenHours()
    {
        var panel = new Panel();
        FakeRun run = panel.Run();
        panel.Ui.Do(() => panel.Ticker.Advance(TimeSpan.FromSeconds(65)));
        Assert.AreEqual("Elapsed: 1:05", panel.Machine.ElapsedText);
        panel.Ui.Do(() => panel.Ticker.Advance(TimeSpan.FromHours(1)));
        Assert.AreEqual("Elapsed: 1:01:05", panel.Machine.ElapsedText);
        run.Finish(FakeResult.Of());
    }

    // The list part tells its adapter of a box and of new rows, and lets go
    // of the rows it no longer shows.
    [TestMethod]
    public void TheListPartSaysWhenAChoiceChanges()
    {
        var part = new StageListInput("Things to look up");
        int changes = 0;
        part.Changed += (_, _) => changes++;
        var first = new UseRow("1", "One", startsChecked: true);
        part.Rows = [first, new UseRow("2", "Two")];
        first.IsChecked = false;
        Assert.AreEqual(2, changes, "New rows and one box are two changes.");
        Assert.IsEmpty(part.CheckedRows);
        part.Rows = [];
        first.IsChecked = true;
        Assert.AreEqual(3, changes, "A row no longer shown is still listened to.");
    }
}
