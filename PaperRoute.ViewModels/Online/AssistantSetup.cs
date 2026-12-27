namespace PaperRoute.ViewModels.Online;

// The AI assistant as the person has it set up now, in the words and values a
// panel shows (#422, build 7, ASSISTBASE): who is sent to, as 1.0.x names it
// ("Claude at api.anthropic.com", "the server at localhost:11434 (on this
// computer)", AssistantConnection.Recipient), and what Before Sending says of
// it. It holds no key. Two setups are equal when a send would go to the same
// place and model.
public sealed record AssistantSetup(string ServiceId, string Recipient, string Host, string Address, string Model, bool IsClaude, bool IsOnThisComputer);
