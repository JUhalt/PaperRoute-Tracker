using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Assistant;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions.Responses;

// Suggest a Starting Point... (#422, build 7, ASSISTLETTERS; target map row
// 94) under the comment editor's response field, there only while the AI
// assistant is turned on (ReviewerResponseItemForm.vb:159-262). It works
// inside this open editor, so the page's one-editor rule does not hold it:
// it changes the response being typed here and nothing else. It opens its
// panel under the button and asks at once; what the person accepts goes into
// the field, and Save Comment and then the page's Save keep it. The panel
// goes with the editor, so a suggestion the person has rewritten and not used
// yet counts as typed in the editor: the page's Save and leaving stop on it,
// and Save Comment asks for it to be used or closed first.
public sealed partial class ResponseEditor
{
    public const string SuggestText = "Suggest a Starting Point...";
    public const string SuggestionWaits = "You changed the AI suggestion above. Use it or close it first, then choose Save Comment.";

    private AssistantSuggestion? _pendingSuggestion;

    public AssistantPlace StartingPoint => _host.StartingPoint;

    public bool IsSuggestShown => StartingPoint.IsTurnedOn;

    // What the button sends, and to whom (:191).
    public string SuggestNote => StartingPoint.Online?.CurrentAssistant is { } assistant ? StartingPointStage.NoteFor(assistant.Recipient) : string.Empty;

    // Why the button is off; empty when it may be pressed. Pressed while its
    // panel shows, it puts the keyboard there.
    public string WhyNoSuggestion => StartingPoint.IsOpen ? string.Empty : StartingPoint.WhyBlocked;

    public bool HasWhyNoSuggestion => IsSuggestShown && WhyNoSuggestion.Length > 0;

    // Where the response began, while it has text (RefreshAssistantRow, :217).
    public string ResponseOrigin =>
        string.IsNullOrWhiteSpace(ResponseText) ? string.Empty : AssistantSuggestionService.Describe(_pendingSuggestion ?? Existing?.ResponseSuggestion);

    public bool HasResponseOrigin => ResponseOrigin.Length > 0;

    // The open panel holds a suggestion the person rewrote.
    private bool HasEditedSuggestion => _host.StartingPointIfMade?.Panel?.Adapter is StartingPointStage { HasEditedDraft: true };

    // A suggestion was used here, so where the response began is to be kept,
    // also where its text is the one the editor opened with.
    private bool HasNewOrigin => _pendingSuggestion is not null && !string.IsNullOrWhiteSpace(ResponseText);

    // Where the caret goes as the response takes the keyboard: the beginning
    // of a starting point used.
    public int ResponseCaret { get; private set; }

    internal void NotifyStartingPoint()
    {
        OnPropertyChanged(nameof(IsSuggestShown));
        OnPropertyChanged(nameof(SuggestNote));
        OnPropertyChanged(nameof(WhyNoSuggestion));
        OnPropertyChanged(nameof(HasWhyNoSuggestion));
        SuggestStartingPointCommand.NotifyCanExecuteChanged();
        if (CheckText == SuggestionWaits && !StartingPoint.IsOpen)
        {
            CheckText = string.Empty;
        }
    }

    // Save Comment closes this editor and the panel with it: it stops on a
    // suggestion the person rewrote, and the keyboard goes there.
    internal bool StopsOnTheSuggestion()
    {
        if (!HasEditedSuggestion)
        {
            return false;
        }

        ClearChecks();
        CheckText = SuggestionWaits;
        StartingPoint.FocusThePanel();
        return true;
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        switch (e.PropertyName)
        {
            case nameof(ResponseText):
                OnPropertyChanged(nameof(ResponseOrigin));
                OnPropertyChanged(nameof(HasResponseOrigin));
                break;

            case nameof(ReviewerLabel) or nameof(CommentText) or nameof(ActionText):
                (_host.StartingPointIfMade?.Panel?.Adapter as StartingPointStage)?.FollowTheComment();
                break;
        }
    }

    [RelayCommand(CanExecute = nameof(CanSuggestStartingPoint))]
    private void SuggestStartingPoint()
    {
        if (!CanSuggestStartingPoint())
        {
            return;
        }

        if (StartingPoint.IsOpen)
        {
            StartingPoint.FocusThePanel();
            return;
        }

        var door = new ResponseDoor(this);
        if (door.Comment.IsEmpty)
        {
            CommentProblem = StartingPointStage.CommentNeeded;
            RequestFocus(ResponseEditorFocus.Comment);
            return;
        }

        // It asks as it opens (AssistantDraftForm.OnShown); Before Sending
        // still shows what would go first, wherever it is asked for.
        var adapter = new StartingPointStage(StartingPoint.Online!, door, StartingPoint.Source);
        if (StartingPoint.Open(adapter) is not { } panel)
        {
            return;
        }

        adapter.Attach(panel);
        adapter.DraftChanged += (_, _) => OnPropertyChanged(nameof(HasInput));
        if (panel.RunCommand.CanExecute(null))
        {
            panel.RunCommand.Execute(null);
        }
    }

    private bool CanSuggestStartingPoint() => IsSuggestShown && WhyNoSuggestion.Length == 0;

    // UseStartingPoint (:264-282): in the field's place only where the person
    // chose that, else below what is there; the caret at its beginning.
    private StageOutcome Use(AcceptedStartingPoint accepted)
    {
        string kept = accepted.Replaces || string.IsNullOrWhiteSpace(ResponseText)
            ? string.Empty
            : ResponseText.TrimEnd() + Environment.NewLine + Environment.NewLine;
        _pendingSuggestion = accepted.Suggestion;
        ResponseCaret = kept.Length;
        ResponseText = kept + accepted.Text;
        OnPropertyChanged(nameof(ResponseOrigin));
        OnPropertyChanged(nameof(HasResponseOrigin));
        OnPropertyChanged(nameof(HasInput));
        StartingPoint.GivesTheKeyboardBack = false;
        RequestFocus(ResponseEditorFocus.Response);
        return StageOutcome.Done(null);
    }

    private sealed class ResponseDoor(ResponseEditor editor) : IStartingPointDoor
    {
        public StartingPointComment Comment => new(editor.ReviewerLabel ?? string.Empty, editor.CommentText ?? string.Empty, editor.ActionText ?? string.Empty);

        public bool HasDraft => !string.IsNullOrWhiteSpace(editor.ResponseText);

        public StageOutcome Use(AcceptedStartingPoint accepted) => editor.Use(accepted);
    }
}
