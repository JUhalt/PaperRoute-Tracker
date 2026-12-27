using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.Stage;

// Before Sending (#422, build 7, ASSISTBASE; AssistantConsentForm.vb), the
// step any assistant's adapter has: its words, that it shows what the run
// would send and to whom, and that nothing goes out without Send.
public sealed partial class StageMachineTests
{
    private const string Letter = "decision-letter";

    [TestMethod]
    public void BeforeSendingSaysToWhomAndOnWhatTermsAsIn10()
    {
        BeforeSending claude = BeforeSending.For(Letter, "The text.", FakeOnlineServices.Claude);
        Assert.AreEqual("PaperRoute will send this to Claude at api.anthropic.com, using your Anthropic key:", claude.Intro);
        Assert.AreEqual("The text.", claude.SentText);
        Assert.AreEqual("Anthropic handles it under your account's terms. Nothing changes in PaperRoute until you accept a suggestion.", claude.Note);
        Assert.AreEqual("Don't ask again before Read Decision Letter sends to api.anthropic.com", claude.RememberText);

        BeforeSending server = BeforeSending.For("cover-letter", "The text.", FakeOnlineServices.Server);
        Assert.AreEqual("PaperRoute will send this to the server at models.example:", server.Intro);
        Assert.AreEqual("That service handles it under its own terms. Nothing changes in PaperRoute until you accept a suggestion.", server.Note);
        Assert.AreEqual("Don't ask again before Draft Cover Letter sends to models.example", server.RememberText);

        BeforeSending none = BeforeSending.For("draft-response", "The text.", null);
        Assert.AreEqual("PaperRoute will send this to the AI assistant:", none.Intro);
        Assert.AreEqual("Don't ask again before Suggest a Starting Point sends to this service", none.RememberText);
    }

    // The text shown is the run's own copy, not the input typed since.
    [TestMethod]
    public void BeforeSendingShowsWhatTheRunWouldSend()
    {
        Panel panel = Asking();
        panel.Press(panel.Machine.RunCommand);
        Assert.AreEqual(StageStep.Consent, panel.Machine.Step);
        Assert.AreEqual("The DOI 10.1000/example", panel.Machine.Asked!.SentText);
        Assert.AreEqual(panel.Machine.Asked.Intro, panel.Machine.StatusLine, "The panel's line does not say who is sent to.");
        Assert.AreEqual(string.Empty, panel.Machine.Lead);

        panel.Ui.Do(() => panel.Adapter.Input = "something else");
        Assert.AreEqual("The DOI 10.1000/example", panel.Machine.Asked.SentText);
        panel.Press(panel.Machine.SendCommand);
        Assert.AreEqual("10.1000/example", panel.Adapter.NextRun().Snapshot.Input, "What was sent is not what was shown.");
        Assert.IsNull(panel.Machine.Asked, "The text stayed after Send.");
    }

    [TestMethod]
    public void CancelSaysThatNothingWasSentAndKeepsTheInput()
    {
        Panel panel = Asking();
        panel.Press(panel.Machine.RunCommand);
        panel.Press(panel.Machine.CancelBeforeSendingCommand);
        Assert.AreEqual((StageStep.Input, "Nothing was sent.", 0), (panel.Machine.Step, panel.Machine.StatusLine, panel.Adapter.RunCalls));
        Assert.AreEqual("10.1000/example", panel.Adapter.Input);
        Assert.IsFalse(panel.Machine.SendCommand.CanExecute(null));

        panel.Press(panel.Machine.RunCommand);
        Assert.AreEqual(StageStep.Consent, panel.Machine.Step, "Run does not ask again after Cancel.");
    }

    // Work offline, the assistant turned off, or another service chosen while
    // Before Sending asks: what was asked about is not sent.
    [TestMethod]
    public void AChangeOfTheAssistantEndsTheQuestionUnsent()
    {
        Panel panel = Asking();
        panel.Press(panel.Machine.RunCommand);
        panel.Ui.Do(() => panel.Services.Change(services => services.Blocked[FakeStageAdapter.ServiceName] = Offline));
        Assert.AreEqual((StageStep.Input, "Nothing was sent.", Offline), (panel.Machine.Step, panel.Machine.StatusLine, panel.Machine.BlockReason));
        Assert.IsFalse(panel.Machine.RunCommand.CanExecute(null));

        panel.Ui.Do(() => panel.Services.Change(services => services.Blocked.Clear()));
        panel.Press(panel.Machine.RunCommand);
        panel.Ui.Do(() => panel.Services.Change(services => services.CurrentAssistant = FakeOnlineServices.Server));
        Assert.AreEqual((StageStep.Input, "Nothing was sent."), (panel.Machine.Step, panel.Machine.StatusLine));

        // A change that leaves the assistant as it was asks on.
        panel.Press(panel.Machine.RunCommand);
        panel.Ui.Do(() => panel.Services.Change(services => services.Blocked["another-service"] = Offline));
        Assert.AreEqual(StageStep.Consent, panel.Machine.Step);
        Assert.Contains("models.example", panel.Machine.Asked!.Intro);
        Assert.AreEqual(0, panel.Adapter.RunCalls);
    }

    [TestMethod]
    public void AMissingKeyStopsBeforeBeforeSending()
    {
        Panel panel = Asking(services => services.NotReady = AssistantWords.AddKeyFirst);
        Assert.AreEqual("Add your Claude key in Settings > AI assistant first.", panel.Machine.StatusLine, "The missing key is not said as the panel opens.");
        Assert.IsTrue(panel.Machine.CanRun, "The text cannot be typed and tried while the key is missing.");

        panel.Press(panel.Machine.RunCommand);
        Assert.AreEqual((StageStep.Input, AssistantWords.AddKeyFirst, 0), (panel.Machine.Step, panel.Machine.StatusLine, panel.Adapter.SnapshotCalls));

        panel.Services.NotReady = null;
        panel.Press(panel.Machine.RunCommand);
        Assert.AreEqual(StageStep.Consent, panel.Machine.Step, "Run did not go on once the key was added.");
    }

    // The key store answers on a worker: Run pressed twice asks once, and a
    // panel closed or blocked meanwhile sends nothing.
    [TestMethod]
    public void ReadinessIsAskedOnceAndThePanelIsReadAfterIt()
    {
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Panel panel = Asking(services => services.Asked = asked.Task);
        panel.Press(panel.Machine.RunCommand);
        panel.Press(panel.Machine.RunCommand);
        Assert.AreEqual(StageStep.Input, panel.Machine.Step);
        asked.SetResult();
        panel.WaitFor(() => panel.Machine.Step == StageStep.Consent, "The question did not come once the key store had answered.");
        Assert.AreEqual(1, panel.Adapter.SnapshotCalls);

        var closing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Panel closed = Asking(services => services.Asked = closing.Task);
        closed.Press(closed.Machine.RunCommand);
        closed.Press(closed.Machine.CloseCommand);
        closing.SetResult();
        closed.Ui.RunPosted(TimeSpan.FromSeconds(5));
        Assert.AreEqual((0, 0), (closed.Adapter.SnapshotCalls, closed.Adapter.RunCalls), "A closed panel went on.");
    }

    // An assistant on this computer, or one told not to ask, is not asked about.
    [TestMethod]
    public void AServiceThatNeedsNoAskingRunsAtOnce()
    {
        var panel = new Panel((adapter, services) =>
        {
            adapter.Feature = Letter;
            services.CurrentAssistant = FakeOnlineServices.Server;
        });
        panel.Press(panel.Machine.RunCommand);
        Assert.AreEqual(StageStep.Running, panel.Machine.Step);
        _ = panel.Adapter.NextRun();
    }

    private static Panel Asking(Action<FakeOnlineServices>? set = null) => new((adapter, services) =>
    {
        adapter.Feature = Letter;
        services.CurrentAssistant = FakeOnlineServices.Claude;
        services.AsksBeforeSending.Add(Letter);
        set?.Invoke(services);
    });
}
