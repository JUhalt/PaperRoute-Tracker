using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.Stage.Adapters;

// The input part of Read Decision Letter (#422, build 7, ASSISTLETTERS):
// 1.0.x's paste step (DecisionLetterForm.vb:575-618). The letter stays
// through a run that failed, was stopped or was not sent, and through Read
// Again.
public sealed partial class DecisionLetterInput : ObservableObject
{
    public const string LetterLabel = "_Paste the decision letter";
    public const string LetterName = "Paste the decision letter";

    public const string Empty = "Paste the letter from the journal's email or website, with the reviewers' comments.";
    public const string TooLong = "The letter is longer than PaperRoute sends at once. Paste the reviewers' comments in parts.";

    [ObservableProperty]
    private string _text;

    // letter is what to start with, such as a decision's notes, which may
    // already hold it.
    public DecisionLetterInput(string? letter = null)
    {
        _text = string.IsNullOrWhiteSpace(letter) ? string.Empty : AuthorInstructionsInput.Lines(letter).Trim();
    }

    public event EventHandler? Changed;

    // The letter as it is sent and shown for review: trimmed, its line breaks
    // of one kind, so that the places the answer gives are places in it
    // (PastedLetter, :620).
    public string Pasted => AuthorInstructionsInput.Lines(Text).Trim();

    // Why Read Letter is off; null when it may be pressed.
    public string? Problem => Pasted.Length switch
    {
        0 => Empty,
        > AssistantService.MaximumLetterLength => TooLong,
        _ => null,
    };

    partial void OnTextChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
}
