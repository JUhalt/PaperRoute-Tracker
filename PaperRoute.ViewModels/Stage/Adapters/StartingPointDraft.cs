using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.Stage.Adapters;

// The assistant's starting point in its review (#422, build 7,
// ASSISTLETTERS; AssistantDraftForm.vb:153-162, 228-252): who wrote it, its
// text to edit before it is used, and what was sent for it.
public sealed partial class StartingPointDraft : ObservableObject
{
    public const string SuggestionLabel = "AI suggestion to _edit";
    public const string SuggestionName = "AI suggestion to edit";
    public const string SentLabel = "What was sent";

    private readonly string _arrived;

    [ObservableProperty]
    private string _text;

    internal StartingPointDraft(string origin, string text, string sent)
    {
        Origin = origin;
        _arrived = text;
        _text = text;
        Sent = sent;
    }

    // "AI suggestion from Claude (model): a draft for you to rewrite."
    public string Origin { get; }

    public string Sent { get; }

    // The person changed the suggestion: their own words are in it now.
    public bool IsEdited => !string.Equals(LetterWords.OwnLines(Text), _arrived, StringComparison.Ordinal);
}
