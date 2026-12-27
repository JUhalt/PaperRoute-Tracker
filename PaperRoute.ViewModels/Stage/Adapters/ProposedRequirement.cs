using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.Stage.Adapters;

// One requirement the assistant proposed, as the person reviews and edits it
// (#422, build 7, ASSISTBASE): 1.0.x's RequirementRow and its grid's columns
// (AuthorInstructionsForm.vb:19-45, 430-505, 765-840), with the words of the
// text under it. The review's list shows it as a UseRow; this is the row's
// own part, where the requirement, its category and Required are edited.
public sealed partial class ProposedRequirement : ObservableObject
{
    // The statuses (:97-105), the first that holds.
    public const string AlreadyListed = "Already listed";
    public const string NotInText = "Not in the text";
    public const string NumbersDifferText = "Numbers differ";
    public const string InText = "In the text";

    // The columns' and the boxes' names.
    public const string Heading = "Selected requirement (edit it before adding)";
    public const string TitleLabel = "Requirement";
    public const string CategoryLabel = "Category";
    public const string RequiredText = "Required";
    public const string AppliesToLabel = "Applies to";
    public const int LongestTitle = 200;
    public const int LongestCategory = 80;
    public const string QuoteLabel = "From the text";
    public const string QuoteName = "Where the selected requirement is in the text";
    public const string SourceLabel = "The instructions";
    public const string SourceName = "The author instructions as sent";

    // What a status means (ShowSelectedRequirement, :795-835).
    public const string NumbersDifferHelp = "A number in the requirement isn't in this sentence. Correct the requirement, or uncheck it.";
    public const string NotInTextHelp = "The assistant's quote isn't in the text, so it may be invented. Check the journal's instructions before you add it:";
    public const string AlreadyListedHelp = "The checklist already has a requirement with this title.";

    private readonly Func<string, bool> _isListed;

    [ObservableProperty]
    private string _title;

    [ObservableProperty]
    private string _category;

    [ObservableProperty]
    private bool _isRequired;

    // text is the instructions as sent; isListed says whether the checklist
    // has a requirement of a title.
    internal ProposedRequirement(RequirementCandidate candidate, string text, Func<string, bool> isListed)
    {
        Candidate = candidate;
        Source = text;
        _isListed = isListed;
        _title = candidate.Title;
        _category = candidate.Category;
        _isRequired = candidate.IsRequired;
        IsListed = isListed(KeptTitle);

        // Only what the text plainly supports starts checked (:705).
        Row = new UseRow(
            candidate,
            KeptTitle,
            startsChecked: candidate.Found && !NumbersDiffer && !IsListed,
            facts: Facts(),
            status: Status)
        {
            Detail = this,
        };
    }

    public RequirementCandidate Candidate { get; }

    public UseRow Row { get; }

    // The instructions as sent, and where the requirement is in them; both 0
    // when it is not there.
    public string Source { get; }

    public int SourceStart => IsInSource ? Candidate.SourceStart : 0;

    public int SourceLength => IsInSource ? Candidate.SourceLength : 0;

    // The title and the category as they are added: one line, one space
    // between words (Collapse, :1095).
    public string KeptTitle => OneLine(Title);

    public string KeptCategory => OneLine(Category);

    public bool IsListed { get; private set; }

    // Checked against the requirement as edited, so a corrected title clears
    // the warning.
    public bool NumbersDiffer => Candidate.Found && !AssistantService.NumbersAppearIn(KeptTitle, Candidate.Quote);

    public string Status =>
        IsListed ? AlreadyListed
        : !Candidate.Found ? NotInText
        : NumbersDiffer ? NumbersDifferText
        : InText;

    // The words found, and what the status means.
    public string Quote
    {
        get
        {
            string quote = AuthorInstructionsInput.Lines(Candidate.Quote);
            List<string> lines = Candidate.Found ? [quote] : [NotInTextHelp, quote];
            if (NumbersDiffer)
            {
                lines.AddRange([string.Empty, NumbersDifferHelp]);
            }

            if (IsListed)
            {
                lines.AddRange([string.Empty, AlreadyListedHelp]);
            }

            if (Candidate.AppliesTo.Length > 0)
            {
                lines.AddRange([string.Empty, "Applies to: " + Candidate.AppliesTo + "."]);
            }

            return string.Join(Environment.NewLine, lines);
        }
    }

    private bool IsInSource =>
        Candidate is { Found: true, SourceStart: >= 0, SourceLength: > 0 } && Candidate.SourceStart + Candidate.SourceLength <= Source.Length;

    partial void OnTitleChanged(string value)
    {
        IsListed = _isListed(KeptTitle);
        Show();
    }

    partial void OnCategoryChanged(string value) => Show();

    partial void OnIsRequiredChanged(bool value) => Show();

    // The list's row follows what is edited here; its box is the person's.
    private void Show()
    {
        Row.ShowText(KeptTitle);
        Row.ShowFacts(Facts());
        Row.Status = Status;
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(Quote));
    }

    private List<RowFact> Facts()
    {
        List<RowFact> facts =
        [
            new(CategoryLabel, KeptCategory.Length > 0 ? KeptCategory : "General"),
            new(RequiredText, IsRequired ? "Yes" : "No"),
        ];
        if (Candidate.AppliesTo.Length > 0)
        {
            facts.Add(new(AppliesToLabel, Candidate.AppliesTo));
        }

        return facts;
    }

    private static string OneLine(string? value) => Spaces().Replace(value ?? string.Empty, " ").Trim();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
