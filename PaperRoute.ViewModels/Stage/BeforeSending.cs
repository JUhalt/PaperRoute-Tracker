using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.Online;

namespace PaperRoute.ViewModels.Stage;

// Before Sending (#84; build issue #422, build 7, ASSISTBASE; target map row
// 95), the first step of every assistant panel: to whom, exactly what, and on
// what terms, in the words of 1.0.x's window (AssistantConsentForm.vb:25-106).
// The machine makes it from the copy the run would send, so what is read here
// is what goes out; nothing is sent unless the person chooses Send.
//
// Any adapter with an AssistantFeature has it: whether it is asked is
// IOnlineServices.NeedsBeforeSending, the recipient is the assistant as set
// up, and the text is the adapter's WhatIsSent for its snapshot.
public sealed record BeforeSending(string Intro, string SentText, string Note, string RememberText)
{
    // The window's title, its box's name and its buttons.
    public const string Heading = "Before Sending";
    public const string BoxName = "What will be sent";
    public const string SendText = "_Send";
    public const string CancelText = "Cancel";

    // The line after Cancel (AuthorInstructionsForm.vb:614).
    public const string NothingWasSent = "Nothing was sent.";

    private const string UntilAccepted = " Nothing changes in PaperRoute until you accept a suggestion.";

    public static BeforeSending For(string feature, string sentText, AssistantSetup? setup)
    {
        ArgumentNullException.ThrowIfNull(feature);
        ArgumentNullException.ThrowIfNull(sentText);
        bool claude = setup is { IsClaude: true };
        return new BeforeSending(
            "PaperRoute will send this to " + (setup?.Recipient ?? AssistantWords.NoRecipient) + (claude ? ", using your Anthropic key" : string.Empty) + ":",
            sentText,
            (claude ? "Anthropic handles it under your account's terms." : "That service handles it under its own terms.") + UntilAccepted,
            "Don't ask again before " + AssistantService.FeatureName(feature) + " sends to " + (setup?.Host ?? "this service"));
    }
}
