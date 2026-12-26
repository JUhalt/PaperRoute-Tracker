namespace PaperRoute.ViewModels.Online;

// The Stage machine's whole view of the gate (build 7's design, 2.2 rules 3,
// 6, 7 and 8; 2.6). The machine never names the core's OnlineAccess: it asks
// this. The real one wraps the gate the new interface configures (ST7a, over
// ST1's OnlineGate and FailureWords; ST10 adds the assistant's part); tests
// give a fake. Every member but DescribeFailure is used on the interface thread.
public interface IOnlineServices
{
    // Why the service cannot run now, in today's words (Work offline, a
    // service turned off; for an assistant's service also not set up, as
    // today's AssistantRunner.Unavailable says); null when it may run.
    string? BlockReason(string serviceId);

    // Raised on the interface thread when a choice that BlockReason or
    // NeedsBeforeSending reads has changed, so an open panel reads them again.
    event EventHandler? Changed;

    // True when a send of this assistant feature asks Before Sending first:
    // only for a service elsewhere, until "Don't ask again" was kept for it
    // (today's OnlineAccess.NeedsConfirmation).
    bool NeedsBeforeSending(string feature);

    // Keeps "Don't ask again" for the feature. Called only when Send is
    // pressed with the box checked (today's AssistantConsentForm.Confirm).
    Task KeepDontAskAgainAsync(string feature);

    // The words for a run's failure. Called on the worker, before the run
    // returns, because putting a failure into words can read the key store
    // (rule 3). serviceId is null for a stage that uses no network. Not named
    // FailureWords: inside the real services that name would hide ST1's
    // FailureWords class, whose For takes the service's name and gives null
    // for a failure it has no sentence for, so the real one maps both.
    string DescribeFailure(string? serviceId, Exception error);

    // == The AI assistant (#422, build 7, ASSISTBASE) ==
    // The assistant as it is set up now, null while it is off or not set up:
    // its commands show only while there is one, as in 1.0.x.
    AssistantSetup? CurrentAssistant => null;

    // Why the assistant that is on cannot answer now, for a reason the gate
    // does not know: no Claude key was added. Null when it can. Asked when a
    // panel opens and again before Before Sending; the key store is read on a
    // worker, never on the interface thread.
    Task<string?> WhyAssistantNotReadyAsync() => Task.FromResult<string?>(null);
}
