using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.Settings.OnlineAndAssistant;

namespace PaperRoute.ViewModels.Online;

// The gate as the Stage machine sees it, for the app (build 7's design, 2.6,
// ST7a): OnlineGate's reasons and changes, and FailureWords' sentences. It
// sends nothing. An adapter that puts one lookup's failure into words itself
// (Fill Blanks lists each manuscript's) uses FailureWords, too.
public sealed class CoreOnlineServices : IOnlineServices
{
    private readonly OnlineGate _gate;

    public CoreOnlineServices(OnlineGate gate)
    {
        ArgumentNullException.ThrowIfNull(gate);
        _gate = gate;
    }

    public event EventHandler? Changed
    {
        add => _gate.Changed += value;
        remove => _gate.Changed -= value;
    }

    // An assistant's sentence names this interface's Settings tab (ASSISTBASE).
    public string? BlockReason(string serviceId)
    {
        string? blocked = _gate.BlockedMessage(serviceId);
        return blocked is not null && AssistantWords.IsAssistant(serviceId) ? SettingsWords.Here(blocked) : blocked;
    }

    // == The AI assistant (#422, build 7, ASSISTBASE) ==
    public AssistantSetup? CurrentAssistant => AssistantWords.CurrentSetup();

    public Task<string?> WhyAssistantNotReadyAsync() => AssistantWords.WhyNotReadyAsync();

    public bool NeedsBeforeSending(string feature) => OnlineAccess.NeedsConfirmation(feature);

    // "Don't ask again" for the feature and the service it is sent to now, as
    // the gate remembers it (OnlineAccess.vb:255-273): kept in the settings,
    // which the gate then follows.
    public async Task KeepDontAskAgainAsync(string feature)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(feature);
        if (OnlineAccess.CurrentAssistant() is not { } assistant)
        {
            return;
        }

        await _gate.KeepConfirmedUseAsync(feature + "|" + OnlineAccess.OriginOf(assistant.Origin));
    }

    // The service's short name in a failure's sentence, as each of today's
    // windows gives it to OnlineAccess.Describe.
    public string DescribeFailure(string? serviceId, Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (AssistantWords.IsAssistant(serviceId))
        {
            return AssistantWords.Describe(error);
        }

        string name = serviceId switch
        {
            OnlineServiceCatalog.Crossref or OnlineServiceCatalog.PublicationCheck => "Crossref",
            OnlineServiceCatalog.OrcidImport => "ORCID",
            OnlineServiceCatalog.JournalFacts => "the journal indexes",
            OnlineServiceCatalog.JournalSuggestions => "OpenAlex",
            OnlineServiceCatalog.Citations => error is OnlineServiceBusyException ? "OpenAlex" : "ORCID or OpenAlex",
            _ => "the service",
        };
        return (serviceId is null ? null : FailureWords.For(error, name)) ?? error.Message;
    }
}
