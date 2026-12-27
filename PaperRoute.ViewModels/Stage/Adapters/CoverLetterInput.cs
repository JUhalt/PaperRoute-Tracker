using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.Stage.Adapters;

// The manuscript page's values a cover letter starts from, as they are when
// the panel opens, saved or not (EditManuscriptForm.Readiness.vb:184-216).
// Never its notes, and never an author's name.
public sealed record CoverLetterPage(string Title, string Journal, string WorkType, IReadOnlyList<string> Keywords, string Abstract);

// What a run of Draft Cover Letter is given: the details as they are in the
// panel, and the journal's facts for the journal typed there.
public sealed record CoverLetterSent(string Title, string Journal, string WorkType, IReadOnlyList<string> Keywords, string Abstract, string Facts);

// The input part of Draft Cover Letter (#422, build 7, ASSISTCOVER): 1.0.x's
// details step (Forms\CoverLetterForm.vb) in its order: the journal with its
// facts, the title, the keywords, the type of work, and the abstract. They
// start as the page has them; a change here stays here, through a run that
// failed, was stopped or was not sent, and never reaches the page.
public sealed partial class CoverLetterInput : ObservableObject
{
    public const string JournalLabel = "_Journal";
    public const string JournalName = "Journal";
    public const string TitleLabel = "_Title";
    public const string TitleName = "Title";
    public const string KeywordsLabel = "_Keywords (comma-separated)";
    public const string KeywordsName = "Keywords (comma-separated)";
    public const string WorkTypeLabel = "Type of work";
    public const string AbstractLabel = "_Abstract";
    public const string AbstractName = "Abstract";
    public const string AbstractNote = "Used only for this request; PaperRoute doesn't save it.";
    public const string NotSpecified = "Not specified";
    public const string FactsStart = "From your Journal Library: ";
    public const string TitleNeeded = "Enter the title first.";

    private readonly string _workType;
    private readonly Func<string, string> _factsFor;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FactsLine), nameof(HasFacts))]
    private string _journal;

    [ObservableProperty]
    private string _title;

    [ObservableProperty]
    private string _keywords;

    [ObservableProperty]
    private string _abstract;

    // factsFor gives one line of a journal's facts from the Journal Library
    // for the name typed, or "" when it has none of that name.
    public CoverLetterInput(CoverLetterPage page, Func<string, string> factsFor)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(factsFor);
        _factsFor = factsFor;
        _workType = page.WorkType.Trim();
        _journal = page.Journal.Trim();
        _title = page.Title.Trim();
        _keywords = string.Join(", ", page.Keywords.Where(word => !string.IsNullOrWhiteSpace(word)).Select(word => word.Trim()));
        _abstract = page.Abstract.Trim().ReplaceLineEndings();
    }

    public event EventHandler? Changed;

    public string WorkType => _workType.Length > 0 ? _workType : NotSpecified;

    // "From your Journal Library: Open access · double-anonymous review".
    public string FactsLine => Facts is { Length: > 0 } facts ? FactsStart + facts : string.Empty;

    public bool HasFacts => Facts.Length > 0;

    // Why Draft is off; null when it may be pressed.
    public string? Problem => string.IsNullOrWhiteSpace(Title) ? TitleNeeded : null;

    // The details as they are now, for the request.
    public CoverLetterSent Sent => new(Title, Journal, _workType, KeywordsOf(Keywords), Abstract, Facts);

    private string Facts => _factsFor(Journal).Trim();

    // The keywords typed: split at commas, semicolons and line breaks, blanks
    // and repeats left out (KeywordsOf).
    internal static IReadOnlyList<string> KeywordsOf(string? text) =>
    [
        .. (text ?? string.Empty)
            .Split([',', ';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase),
    ];

    partial void OnJournalChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);

    partial void OnTitleChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);

    partial void OnKeywordsChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);

    partial void OnAbstractChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
}
