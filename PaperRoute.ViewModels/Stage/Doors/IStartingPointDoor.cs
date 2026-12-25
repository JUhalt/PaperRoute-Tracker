namespace PaperRoute.ViewModels.Stage.Doors;

// What of a reviewer comment is sent for a starting point, as it is typed in
// its editor: the reviewer, the comment and the planned action, and nothing
// else (ReviewerResponseItemForm.vb:252).
public sealed record StartingPointComment(string Reviewer, string Comment, string Action)
{
    public bool IsEmpty => string.IsNullOrWhiteSpace(Comment) && string.IsNullOrWhiteSpace(Action);
}

// The starting point as the person accepted it: its text, whether it takes
// the place of the response there is (chosen as Replace Draft) or goes below
// it, and where it came from.
public sealed record AcceptedStartingPoint(string Text, bool Replaces, AssistantSuggestion Suggestion);

// Where Suggest a Starting Point (#422, build 7, ASSISTLETTERS; target map
// row 94) reads the comment and puts what is accepted: the open reviewer
// comment editor, whose Save Comment and the page's Save keep it.
public interface IStartingPointDoor
{
    StartingPointComment Comment { get; }

    // The response field has text now.
    bool HasDraft { get; }

    StageOutcome Use(AcceptedStartingPoint accepted);
}
