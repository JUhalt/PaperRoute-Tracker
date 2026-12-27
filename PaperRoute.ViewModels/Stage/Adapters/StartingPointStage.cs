using System.ComponentModel;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.Stage.Adapters;

// What a run of Suggest a Starting Point found: the answer and its text, the
// comment it answers, and what was sent.
public sealed record StartingPointFound(AssistantReply Reply, string Text, string Comment, string Sent);

// Suggest a Starting Point (#84; build issue #422, build 7, ASSISTLETTERS;
// target map row 94): the assistant drafts a reply to one reviewer comment,
// for the person to rewrite. 1.0.x's window (Forms\AssistantDraftForm.vb,
// opened by ReviewerResponseItemForm.vb:241-262) in its words and rules, as a
// stage under the response field. It asks as soon as it opens; only the
// reviewer, the comment and the planned action are sent; and nothing changes
// until the person uses the suggestion, edited as they like.
//
// What is new: the comment and the response can be typed in while the panel
// is open. A run sends the comment as it was when it was asked for, and a
// response begun meanwhile is kept: the suggestion then goes below it.
public sealed class StartingPointStage(IOnlineServices services, IStartingPointDoor door, Func<IAssistantProvider?>? provider = null)
    : AssistantStage<StartingPointComment, StartingPointFound>(services, provider)
{
    // The feature's name (AssistantService.FeatureName), and the window's
    // buttons and lines (:176, 215-266).
    public const string Title = "Suggest a Starting Point";
    public const string RunText = "Suggest";
    public const string TryAgainText = "Try Again";
    public const string UseText = "Use as Draft";
    public const string ReplaceText = "Replace Draft";
    public const string BelowText = "Add Below";
    public const string CancelText = "Cancel";
    public const string Stopped = "Stopped. Nothing was changed.";
    public const string CutShort = "The answer was cut short.";
    public const string CommentNeeded = "Write the comment first.";
    public const string CommentName = "Reviewer / editor comment";

    // 1.0.x turned its buttons off while the box was blank (:275-280).
    public const string TextNeeded = "The suggestion is empty. Write the text to use first.";

    private StageViewModel? _machine;
    private bool _hasAsked;
    private bool _replaces;

    // Whether the review holds words of the person's own may have changed.
    public event EventHandler? DraftChanged;

    // The suggestion shown was changed by the person and is not used yet.
    public bool HasEditedDraft => _machine is { IsOpen: true, Review.ExtraPart: StartingPointDraft { IsEdited: true } };

    public override bool RunsOnOpen => true;

    // After a first try, 1.0.x's word for another (:262).
    public override string RunLabel => _hasAsked ? TryAgainText : RunText;

    public override StageTexts Texts => new(Title, RunText, Stopped, Stopped, string.Empty, _ => _replaces ? ReplaceText : UseText, TryAgainText)
    {
        Lead = NoteFor(Recipient) + " Nothing changes until you use the suggestion.",
        CloseLabel = CancelText,
        BackName = "Ask for another suggestion",
    };

    protected override string Feature => AssistantService.DraftResponseFeature;

    protected override string RunningLine => "Asking " + Recipient + " for a starting point...";

    // The line beside the button (ReviewerResponseItemForm.vb:191).
    public static string NoteFor(string recipient) =>
        "Sends only the reviewer, comment, and planned action to " + recipient + ", never your notes or draft.";

    // The machine of the panel, given by the place that opens it.
    public void Attach(StageViewModel machine)
    {
        ArgumentNullException.ThrowIfNull(machine);
        _machine = machine;
        machine.PropertyChanged += OnMachineChanged;
    }

    // The comment changed in its editor: what would be sent follows it.
    public void FollowTheComment() => OnInputChanged();

    public override IReadOnlyList<FieldProblem> CheckInput() =>
        door.Comment.IsEmpty ? [new FieldProblem(CommentName, CommentNeeded)] : [];

    protected override StartingPointComment CopyInput() => door.Comment;

    protected override AssistantRequest RequestFor(StartingPointComment input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return AssistantService.BuildResponseRequest(input.Reviewer, input.Comment, input.Action);
    }

    protected override StartingPointFound Read(AssistantReply reply, StartingPointComment input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return new(reply, AssistantService.TextOf(reply), input.Comment, AssistantService.WhatIsSent(RequestFor(input)));
    }

    // ShowResult (:228-252): Replace Draft and Add Below when the response
    // has text, else Use as Draft.
    public override StageReview ReviewOf(StartingPointFound result)
    {
        ArgumentNullException.ThrowIfNull(result);
        _replaces = door.HasDraft;
        string model = (result.Reply.Model ?? string.Empty).Trim();
        string origin = "AI suggestion from " + (string.IsNullOrEmpty(result.Reply.ProviderName) ? AssistantWords.NoRecipient : result.Reply.ProviderName)
            + (model.Length > 0 ? " (" + model + ")" : string.Empty) + ": a draft for you to rewrite.";
        ReviewAction[] actions = _replaces ? [new ReviewAction(BelowText, review => Use(review, replaces: false), closesWhenDone: true)] : [];
        var draft = new StartingPointDraft(origin, LetterWords.OwnLines(result.Text), result.Sent);
        draft.PropertyChanged += (_, _) => DraftChanged?.Invoke(this, EventArgs.Empty);
        return new StageReview(result, [], draft, actions: actions)
        {
            Line = result.Reply.Truncated ? CutShort : string.Empty,
            AppliesWithNothingChecked = true,
        };
    }

    public override Task<StageOutcome> ApplyAsync(StageReview review) => Use(review, _replaces);

    private void OnMachineChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StageViewModel.Step) && _machine is { Step: StageStep.Running } && !_hasAsked)
        {
            // From the first send on, after a failure and a stop too.
            _hasAsked = true;
            OnInputChanged();
        }
        else if (e.PropertyName is nameof(StageViewModel.Review) or nameof(StageViewModel.IsOpen))
        {
            DraftChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private Task<StageOutcome> Use(StageReview review, bool replaces)
    {
        var found = (StartingPointFound)review.Result;
        string text = LetterWords.OwnLines(((StartingPointDraft)review.ExtraPart!).Text).Trim();
        return Task.FromResult(text.Length == 0
            ? StageOutcome.Refused(TextNeeded)
            : door.Use(new AcceptedStartingPoint(
                text,
                replaces,
                AssistantService.SuggestionFor(AssistantService.DraftResponseFeature, found.Reply, found.Comment, ManuscriptPipeline.CoreClock.UtcNow))));
    }
}
