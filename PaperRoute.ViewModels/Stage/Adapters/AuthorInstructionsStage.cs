using System.ComponentModel;
using System.Globalization;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.Stage.Adapters;

// What a run of Read Author Instructions is given: the pasted text, the
// article type, and the categories an answer may take, matched here.
public sealed record AuthorInstructionsText(string Text, string ArticleType, IReadOnlyList<string> Categories);

// What it found: the proposal, and the text it was read from.
public sealed record AuthorInstructionsFound(AuthorInstructionsProposal Proposal, string Text);

// Read Author Instructions (#95; build issue #422, build 7, ASSISTBASE;
// target map row 78): the assistant reads the part of a journal's
// instructions the person pastes, and proposes requirements for the journal's
// Readiness checklist. 1.0.x's window (Forms\AuthorInstructionsForm.vb), in
// its words, order and rules, as a stage: PaperRoute never fetches the page;
// only what is pasted is sent; every proposal is checked against the text on
// this computer; and only the rows checked join the checklist, which the
// journal's own Save keeps.
//
// What is new: what will be sent is always in sight, not behind "Show what
// will be sent"; a requirement is edited under the list instead of in it.
public sealed class AuthorInstructionsStage : AssistantStage<AuthorInstructionsText, AuthorInstructionsFound>
{
    // The window's title and buttons (:176, 513, 226, 868).
    public const string Title = "Read Author Instructions";
    public const string RunText = "Read Instructions";
    public const string AgainText = "Read Again";
    public const string AgainName = "Read the instructions again";
    public const string CancelText = "Cancel";

    public const string Stopped = "Stopped. Nothing was changed.";
    public const string NoneFound = "No requirements were found in the text.";
    public const string CutShort = "The answer was cut short, so some requirements may be missing.";
    public const string ListName = "Requirements the assistant found";
    public const string TitleNeeded = "Enter each requirement you add, or uncheck it.";
    public const string CheckEach = ": check each requirement before adding. The assistant can miss requirements, including ones on other pages, so read the journal's instructions too.";
    public const string JoinTheChecklist = ". They join the checklist, and are kept when you save the journal.";

    private readonly ChecklistDoor _checklist;
    private AuthorInstructionsProposal? _proposal;
    private StageViewModel? _machine;

    public AuthorInstructionsStage(IOnlineServices services, ChecklistDoor checklist, AuthorInstructionsInput input, Func<IAssistantProvider?>? provider = null)
        : base(services, provider)
    {
        ArgumentNullException.ThrowIfNull(checklist);
        ArgumentNullException.ThrowIfNull(input);
        _checklist = checklist;
        Input = input;
        Input.Changed += (_, _) => OnInputChanged();
    }

    public AuthorInstructionsInput Input { get; }

    public override object InputPart => Input;

    // The introductions name who is sent to now (:509, 582), and who answered
    // (:687), so the words are made when they are read.
    public override StageTexts Texts => new(Title, RunText, Stopped, Stopped, NoneFound, ApplyLabel, AgainText)
    {
        Lead = "Read Instructions sends only the text you paste here, and the article type if you give one, to " + Recipient + ", with PaperRoute's instructions. Nothing from your library is sent.",
        ReviewLead = "AI suggestion from " + Origin(_proposal) + CheckEach,
        CloseLabel = CancelText,
        BackName = AgainName,
        ReviewListName = ListName,
    };

    protected override string Feature => AssistantService.AuthorInstructionsFeature;

    protected override string RunningLine => "Reading the instructions with " + Recipient + "...";

    // The machine of the panel: the first row found is the one selected, so
    // its words show at once (:758), and a row without a title is selected
    // when it stops Add. Given by the place that opens the panel.
    public void Attach(StageViewModel machine)
    {
        ArgumentNullException.ThrowIfNull(machine);
        _machine = machine;
        machine.PropertyChanged += OnMachineChanged;
    }

    public override IReadOnlyList<FieldProblem> CheckInput() =>
        Input.Problem is { } problem ? [new FieldProblem(AuthorInstructionsInput.TextName, problem)] : [];

    protected override AuthorInstructionsText CopyInput() =>
        new(Input.Pasted, Input.ArticleType, AssistantService.CategoriesFor(_checklist.Categories));

    protected override AssistantRequest RequestFor(AuthorInstructionsText input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return AssistantService.BuildAuthorInstructionsRequest(input.Text, input.ArticleType);
    }

    protected override AuthorInstructionsFound Read(AssistantReply reply, AuthorInstructionsText input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return new(AssistantService.ReadAuthorInstructionsReply(reply, input.Text, input.Categories), input.Text);
    }

    // ShowReview (:671-717), against the checklist as it is now.
    public override StageReview ReviewOf(AuthorInstructionsFound result)
    {
        ArgumentNullException.ThrowIfNull(result);
        _proposal = result.Proposal;
        IReadOnlyList<string> listed = _checklist.Titles;
        List<UseRow> rows = [.. result.Proposal.Requirements.Select(candidate => new ProposedRequirement(
            candidate, result.Text, title => listed.Any(existing => AssistantService.SameRequirement(existing, title))).Row)];
        string said = string.Join(" ", new[] { rows.Count == 0 ? NoneFound : string.Empty, result.Proposal.Truncated ? CutShort : string.Empty }.Where(line => line.Length > 0));
        return new StageReview(result, rows, summary: review => SummaryOf(review.CheckedRows.Count()))
        {
            Line = said.Length > 0 ? said : null,

            // Read Again is offered with none found, too (:679).
            EndedEarly = rows.Count == 0,
        };
    }

    // AcceptReview (:858-893): each checked row as it was edited, in the
    // list's order, marked as an AI suggestion with the words it came from;
    // only the text's own words are recorded as the source.
    public override Task<StageOutcome> ApplyAsync(StageReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        AuthorInstructionsProposal proposal = ((AuthorInstructionsFound)review.Result).Proposal;
        List<ProposedRequirement> used = [.. review.CheckedRows.Select(row => (ProposedRequirement)row.Detail!)];
        if (used.FirstOrDefault(requirement => requirement.KeptTitle.Length == 0) is { } untitled)
        {
            if (_machine is not null)
            {
                _machine.SelectedRow = untitled.Row;
            }

            return Task.FromResult(StageOutcome.Refused(TitleNeeded));
        }

        var from = new AssistantReply { ProviderName = proposal.ProviderName, Model = proposal.Model };
        return Task.FromResult(_checklist.Add([.. used.Select(requirement => new JournalChecklistTemplateItem
        {
            Id = Guid.NewGuid(),
            Title = requirement.KeptTitle,
            Category = requirement.KeptCategory,
            IsRequired = requirement.IsRequired,
            Description = AssistantService.RequirementDescription(requirement.Candidate),
            Suggestion = AssistantService.SuggestionFor(
                AssistantService.AuthorInstructionsFeature,
                from,
                requirement.Candidate.Found ? requirement.Candidate.Quote : string.Empty,
                proposal.SuggestedUtc),
        })]));
    }

    private void OnMachineChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StageViewModel.Step) && _machine is { Step: StageStep.Review, SelectedRow: null, Review.Rows: [var first, ..] } machine)
        {
            machine.SelectedRow = first;
        }
    }

    private static string Origin(AuthorInstructionsProposal? proposal) =>
        (string.IsNullOrEmpty(proposal?.ProviderName) ? AssistantWords.NoRecipient : proposal.ProviderName)
        + (string.IsNullOrEmpty(proposal?.Model) ? string.Empty : " (" + proposal.Model + ")");

    private static string ApplyLabel(int count) => count switch
    {
        0 => "Add Requirements",
        1 => "Add 1 Requirement",
        _ => "Add " + count.ToString(CultureInfo.CurrentCulture) + " Requirements",
    };

    private static string SummaryOf(int count) => (count switch
    {
        0 => "No requirements to add",
        1 => "1 requirement to add",
        _ => count.ToString(CultureInfo.CurrentCulture) + " requirements to add",
    }) + JoinTheChecklist;
}
