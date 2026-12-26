using System.Net;
using System.Security.Authentication;
using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Settings;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Settings.OnlineAndAssistant;

namespace PaperRoute.Desktop.Tests.Online;

// The assistant as its panels see it (#422, build 7, ASSISTBASE): who it is,
// why it cannot answer, and its failures in 1.0.x's words
// (AssistantRunner, AssistantConsentForm.vb:168-251), over the core's gate
// and a key store of the test's own. No request is made.
[TestClass]
public sealed class AssistantWordsTests : KeyStoreDoubleTests
{
    private const string Server = "https://models.example/v1";
    private const string Local = "http://localhost:11434/v1";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void TheAssistantIsNamedAsItIsSetUp()
    {
        CoreOnlineServices services = Services(assistant => assistant.Enabled = false);
        Assert.IsNull(services.CurrentAssistant, "An assistant that is off is offered.");
        Assert.AreEqual("The AI assistant is off. To use it, turn it on and choose a service in Settings > AI assistant.", services.BlockReason(OnlineServiceCatalog.AssistantClaude));

        AssistantSetup claude = Services(_ => { }).CurrentAssistant!;
        Assert.AreEqual((OnlineServiceCatalog.AssistantClaude, "Claude at api.anthropic.com", "api.anthropic.com", true, false), (claude.ServiceId, claude.Recipient, claude.Host, claude.IsClaude, claude.IsOnThisComputer));

        AssistantSetup server = Services(assistant => Use(assistant, Server)).CurrentAssistant!;
        Assert.AreEqual((OnlineServiceCatalog.AssistantCompatible, "the server at models.example", "models.example", false), (server.ServiceId, server.Recipient, server.Host, server.IsClaude));

        CoreOnlineServices here = Services(assistant => Use(assistant, Local));
        Assert.AreEqual(("the server at localhost:11434 (on this computer)", true), (here.CurrentAssistant!.Recipient, here.CurrentAssistant.IsOnThisComputer));
        Assert.IsFalse(here.NeedsBeforeSending(AssistantService.AuthorInstructionsFeature), "A model on this computer is asked about.");

        // Not set up: turned on, with no address that can be used.
        Assert.IsNull(Services(assistant => Use(assistant, "not an address")).CurrentAssistant);

        CoreOnlineServices offline = Services(_ => { }, offline: true);
        Assert.AreEqual("Work offline is on, so PaperRoute didn't go online. To use AI assistant: Claude (Anthropic), turn off Work offline in Settings > Online services.", offline.BlockReason(OnlineServiceCatalog.AssistantClaude));
        Assert.IsNotNull(offline.CurrentAssistant, "Working offline hides the assistant instead of saying why it is off.");
    }

    [TestMethod]
    public async Task AMissingClaudeKeyIsSaidAndAServerNeedsNone()
    {
        CoreOnlineServices services = Services(_ => { });
        Assert.AreEqual("Add your Claude key in Settings > AI assistant first.", await services.WhyAssistantNotReadyAsync());
        Store().Save(ProtectedKeyStore.Anthropic, MadeUpKeys.Claude);
        Assert.IsNull(await services.WhyAssistantNotReadyAsync());

        // A key that is kept and cannot be opened now (a locked keyring).
        string sealedKey = Directory.EnumerateFiles(Root, ProtectedKeyStore.Anthropic + ".key", SearchOption.AllDirectories).Single();
        await File.WriteAllBytesAsync(sealedKey, [1, 2, 3], TestContext.CancellationToken);
        Assert.AreEqual("PaperRoute can't read your Claude key now. Unlock your computer's key store, or add the key again in Settings > AI assistant.", await services.WhyAssistantNotReadyAsync());

        Assert.IsNull(await Services(assistant => Use(assistant, Server)).WhyAssistantNotReadyAsync());
        Assert.AreEqual("Set up the AI assistant in Settings > AI assistant first.", await Services(assistant => assistant.Enabled = false).WhyAssistantNotReadyAsync());
    }

    [TestMethod]
    public void AFailureReadsAsIn10AndSaysThatNothingWasChanged()
    {
        static HttpRequestException Status(int code) => new("The status.", null, (HttpStatusCode)code);
        static Exception Said(Exception failure, string reason) => AssistantErrorText.Attach(failure, reason);
        var timeout = new TaskCanceledException("Time.", new TimeoutException());
        foreach ((Exception failure, string words) in new (Exception, string)[]
        {
            (Status(401), "Claude didn't accept the key. Check it in Settings > AI assistant. Nothing was changed."),
            (Status(404), "Claude didn't recognize the model or address. Check them in Settings > AI assistant. Nothing was changed."),
            (Status(400), "Claude couldn't accept the request (HTTP 400). Check the model in Settings > AI assistant, or send less text. Nothing was changed."),
            (Status(529), "Claude is overloaded right now. Try again in a few minutes. Nothing was changed."),
            (Status(500), "Claude had a problem on its side (HTTP 500). Try again later. Nothing was changed."),
            (Status(418), "Claude answered with an error (HTTP 418). Nothing was changed."),
            (new HttpRequestException("No such host."), "PaperRoute couldn't reach Claude. Check your internet connection, then try again. Nothing was changed."),
            (timeout, "Claude didn't answer in time. Try again later. Nothing was changed."),
            (new OnlineServiceBusyException("Claude", null, false), "Claude is limiting requests right now. Try again in a few minutes. Nothing was changed."),

            // The service's own reason, where it gave one, instead of a guess;
            // a wait it gave is named alone, and a refused key is a refused key.
            (Said(Status(400), "Your credit balance is too low"), "Claude couldn't accept the request (HTTP 400). It said: Your credit balance is too low. Nothing was changed."),
            (Said(Status(413), "The request is too large!"), "Claude couldn't accept the request (HTTP 413). It said: The request is too large! Nothing was changed."),
            (Said(new OnlineServiceBusyException("Claude", null, false), "You exceeded your current quota."), "Claude is limiting requests right now. It said: You exceeded your current quota. Nothing was changed."),
            (Said(new OnlineServiceBusyException("Claude", TimeSpan.FromSeconds(30), false), "You exceeded your current quota."), OnlineAccess.Describe(new OnlineServiceBusyException("Claude", TimeSpan.FromSeconds(30), false), "Claude") + " Nothing was changed."),
            (Said(Status(401), "invalid x-api-key"), "Claude didn't accept the key. Check it in Settings > AI assistant. Nothing was changed."),
            (new AssistantException("Add your Claude key in " + PlatformServices.SettingsPath + " > AI assistant first. Nothing was sent."), "Add your Claude key in Settings > AI assistant first. Nothing was sent."),
            (new HttpRequestException("PaperRoute couldn't reach Claude.", new HttpRequestException(HttpRequestError.SecureConnectionError, "TLS", new AuthenticationException("The certificate."))),
                "PaperRoute couldn't make a secure connection to Claude. A wrong date or time on this computer, or a network that checks secure connections, can cause this. Nothing was changed."),
        })
        {
            Assert.AreEqual(words, Services(_ => { }).DescribeFailure(OnlineServiceCatalog.AssistantClaude, failure));
        }

        CoreOnlineServices local = Services(assistant => Use(assistant, Local));
        Assert.AreEqual("PaperRoute couldn't reach the server at localhost:11434. Check that it is running. Nothing was changed.", local.DescribeFailure(OnlineServiceCatalog.AssistantCompatible, new HttpRequestException("Refused.")));
        Assert.AreEqual("The server didn't answer in time. A model on this computer can take a while to load; try again. Nothing was changed.", local.DescribeFailure(OnlineServiceCatalog.AssistantCompatible, timeout));

        Assert.AreEqual("The server couldn't accept the request (HTTP 400). It said: model not found. Nothing was changed.", local.DescribeFailure(OnlineServiceCatalog.AssistantCompatible, Said(Status(400), "model not found")));

        // Turned off while a request ran: 1.0.x speaks of Claude then.
        Assert.AreEqual("PaperRoute couldn't reach Claude. Check your internet connection, then try again. Nothing was changed.",
            Services(assistant => assistant.Enabled = false).DescribeFailure(OnlineServiceCatalog.AssistantClaude, new HttpRequestException("Refused.")));
    }

    private static CoreOnlineServices Services(Action<AssistantSettings> set, bool offline = false)
    {
        var session = new MemorySession([], Papers.Today);
        session.Settings.OnlineServices.WorkOffline = offline;
        AssistantSettings assistant = session.Settings.OnlineServices.Assistant;
        assistant.Enabled = true;
        assistant.Provider = AssistantProvider.Claude;
        set(assistant);
        return new CoreOnlineServices(new OnlineGate(session));
    }

    private static void Use(AssistantSettings assistant, string endpoint)
    {
        assistant.Provider = AssistantProvider.Compatible;
        assistant.Endpoint = endpoint;
        assistant.EndpointModel = "example-model";
    }
}
