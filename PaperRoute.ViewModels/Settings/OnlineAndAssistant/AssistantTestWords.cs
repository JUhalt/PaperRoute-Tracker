using System.Globalization;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;

namespace PaperRoute.ViewModels.Settings.OnlineAndAssistant;

// Why Test Connection failed, in plain words (#435, build 20,
// SETTINGSONLINE): today's AssistantRunner.DescribeTest and the part of
// AssistantRunner.Describe it ends in (AssistantConsentForm.vb:205-285),
// which live in the Windows Forms app and not in the core. The words are
// today's, but for the page's name: today's "Settings > Preferences > AI
// assistant" is "Settings > AI assistant" here, as in the core's sentences
// (PlatformServices.SettingsPath).
internal static class AssistantTestWords
{
    public const string WorkOfflineUntilSaved = "Work offline is on until you save, so PaperRoute didn't go online. Save with Work offline turned off, then test again.";

    // DescribeTest (:256-277): a wrong key, a wrong address, or a server
    // that isn't running; anything else as Describe says it.
    public static string DescribeTest(Exception ex, AssistantConnection connection)
    {
        ArgumentNullException.ThrowIfNull(ex);
        ArgumentNullException.ThrowIfNull(connection);
        bool claude = connection.Provider == AssistantProvider.Claude;
        string server = claude ? "Claude" : "The server at " + connection.Origin.Authority;

        // The box on the page is clear (else the button is off), but the
        // saved choice still holds until Save.
        if (ex is OnlineServiceBlockedException { Reason: OnlineBlockReason.WorkOffline })
        {
            return WorkOfflineUntilSaved;
        }

        if (ex is HttpRequestException { StatusCode: { } status } and not OnlineServiceBusyException)
        {
            int code = (int)status;
            if (code is 401 or 403)
            {
                return claude
                    ? "Claude didn't accept the key. Check that you copied all of it, or add it again."
                    : server + " didn't accept the request. Add its key, or check the one you added.";
            }

            if (code == 404 && !claude && connection.Endpoint is { } endpoint)
            {
                return server + " has no list of models at " + endpoint.AbsolutePath.TrimEnd('/') + "/models. Check the address; it usually ends in /v1.";
            }
        }

        return SettingsWords.Here(Describe(ex, connection));
    }

    // Describe (:205-251) with no ending: a test changes nothing. A panel's
    // failed request ends it with its own (Online/AssistantWords, ASSISTBASE).
    internal static string Describe(Exception ex, AssistantConnection connection)
    {
        bool claude = connection.Provider == AssistantProvider.Claude;
        string name = claude ? "Claude" : "The server";

        if (ex is OnlineServiceBlockedException or AssistantException)
        {
            return ex.Message;
        }

        if (ex is TaskCanceledException { InnerException: TimeoutException })
        {
            return name + " didn't answer in time." +
                (connection.IsOnThisComputer ? " A model on this computer can take a while to load; try again." : " Try again later.");
        }

        if (ex is OperationCanceledException)
        {
            return "Stopped.";
        }

        // Only a wait the service really gave is named; without one, its own
        // reason is shown, since waiting doesn't help a used-up quota.
        if (ex is OnlineServiceBusyException busy)
        {
            if (busy.RetryAfter.HasValue)
            {
                return OnlineAccess.Describe(ex, name);
            }

            string reason = AssistantErrorText.MessageOf(busy);
            return reason.Length > 0
                ? name + " is limiting requests right now. " + ItSaid(reason)
                : name + " is limiting requests right now. Try again in a few minutes.";
        }

        if (ex is HttpRequestException request)
        {
            if (request.StatusCode is not { } status)
            {
                return claude
                    ? "PaperRoute couldn't reach Claude. Check your internet connection, then try again."
                    : "PaperRoute couldn't reach the server at " + connection.Origin.Authority + "." +
                        (connection.IsOnThisComputer ? " Check that it is running." : " Check the address and your internet connection.");
            }

            int code = (int)status;
            string codeText = code.ToString(CultureInfo.InvariantCulture);
            if (code is 401 or 403)
            {
                return name + " didn't accept the key. Check it in Settings > AI assistant.";
            }

            if (code == 404)
            {
                return name + " didn't recognize the model or address. Check them in Settings > AI assistant.";
            }

            if (code is 400 or 413 or 422)
            {
                // The service's own reason, when it gave one: a 400 is as
                // often billing as it is the model or the length.
                string said = AssistantErrorText.MessageOf(request);
                return said.Length > 0
                    ? name + " couldn't accept the request (HTTP " + codeText + "). " + ItSaid(said)
                    : name + " couldn't accept the request (HTTP " + codeText + "). Check the model in Settings > AI assistant, or send less text.";
            }

            if (code == 529)
            {
                return name + " is overloaded right now. Try again in a few minutes.";
            }

            return code >= 500
                ? name + " had a problem on its side (HTTP " + codeText + "). Try again later."
                : name + " answered with an error (HTTP " + codeText + ").";
        }

        return OnlineAccess.Describe(ex, name);
    }

    // "It said: Your credit balance is too low." The service's own words,
    // ending as a sentence.
    private static string ItSaid(string reason) =>
        "It said: " + reason + (".!?".Contains(reason[^1], StringComparison.Ordinal) ? string.Empty : ".");
}

// The online services' descriptions as this page says them: the core's name
// Preferences alone ("Test Connection in Preferences"), which is the Settings
// page here (the page's SavedNotice does the same for "preferences"). A path
// to a tab comes right from the core (PlatformServices.SettingsPath).
internal static class SettingsWords
{
    public static string Here(string? text) =>
        (text ?? string.Empty).Replace("Preferences", "Settings", StringComparison.Ordinal);
}
