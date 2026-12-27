using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.Settings.OnlineAndAssistant;

namespace PaperRoute.ViewModels.Online;

// What the assistant's panels say when it cannot be used, and when a request
// failed (#422, build 7, ASSISTBASE): 1.0.x's AssistantRunner.Unavailable and
// Describe (AssistantConsentForm.vb:168-251), which live in the Windows Forms
// app and not in the core. The sentences are 1.0.x's; "Settings > Preferences >
// AI assistant" is "Settings > AI assistant" here (PlatformServices.SettingsPath), and a
// connection whose secure handshake failed is named first (FailureWords).
public static class AssistantWords
{
    // The name when no assistant is set up (AuthorInstructionsForm.vb:582).
    public const string NoRecipient = "the AI assistant";

    public const string SetUpFirst = "Set up the AI assistant in Settings > AI assistant first.";
    public const string AddKeyFirst = "Add your Claude key in Settings > AI assistant first.";

    // The key is kept and cannot be read now: 1.0.x says "Add your Claude
    // key", wrong advice for a keyring that is locked (Linux and macOS).
    public const string KeyUnread = "PaperRoute can't read your Claude key now. Unlock your computer's key store, or add the key again in Settings > AI assistant.";

    private const string NothingWasChanged = " Nothing was changed.";

    public static bool IsAssistant(string? serviceId) =>
        serviceId is OnlineServiceCatalog.AssistantClaude or OnlineServiceCatalog.AssistantCompatible;

    // The assistant as set up now, or null while it is off or not set up
    // (whether or not it is blocked right now).
    public static AssistantSetup? CurrentSetup() => OnlineAccess.CurrentAssistant() is { } connection
        ? new AssistantSetup(
            connection.ServiceId,
            connection.Recipient,
            connection.Origin.Host,
            (connection.Endpoint ?? connection.Origin).AbsoluteUri,
            connection.Model,
            connection.Provider == AssistantProvider.Claude,
            connection.IsOnThisComputer)
        : null;

    // Why the assistant that is on cannot answer: a missing Claude key, which
    // the gate's block does not say. The key store is asked on a worker, and
    // only whether it has a key.
    public static async Task<string?> WhyNotReadyAsync()
    {
        if (OnlineAccess.CurrentAssistant() is not { } connection)
        {
            return SetUpFirst;
        }

        if (connection.Provider != AssistantProvider.Claude)
        {
            return null;
        }

        StoredKeyStates keys = await new StoredKeys().ReadAsync();
        return keys.Claude ? null : keys.ClaudeUnread ? KeyUnread : AddKeyFirst;
    }

    // Why a request failed, for the assistant as it is set up now. On the
    // worker that ran it (the machine's rule 3).
    public static string Describe(Exception failure) => Describe(failure, OnlineAccess.CurrentAssistant());

    public static string Describe(Exception failure, AssistantConnection? connection)
    {
        ArgumentNullException.ThrowIfNull(failure);

        // The gate's and the core's own sentences are whole.
        if (failure is OnlineServiceBlockedException or AssistantException)
        {
            return SettingsWords.Here(failure.Message);
        }

        // With no assistant set up any more, 1.0.x speaks of Claude.
        connection ??= OnlineAccess.ConnectionFor(new AssistantSettings { Provider = AssistantProvider.Claude })!;
        string name = connection.Provider == AssistantProvider.Claude ? "Claude" : "the server at " + connection.Origin.Authority;
        return FailureWords.SecureConnectionForAssistant(failure, name)
            ?? SettingsWords.Here(AssistantTestWords.Describe(failure, connection)) + NothingWasChanged;
    }
}
