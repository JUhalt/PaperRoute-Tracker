using System.Globalization;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.Stage.Adapters;

// The input part of Read Author Instructions (#422, build 7, ASSISTBASE):
// 1.0.x's paste step (AuthorInstructionsForm.vb:262-338, 505-590) in its
// order: the journal's own page to copy from, the article type, the text and
// its count. What is typed here stays through a run that failed, was stopped
// or was not sent.
public sealed partial class AuthorInstructionsInput : ObservableObject
{
    public const string ArticleTypeLabel = "Article _type (optional)";
    public const string ArticleTypeName = "Article type";
    public const string ArticleTypePlaceholder = "e.g., Research article";
    public const int LongestArticleType = 80;
    public const string TextLabel = "_Paste the author instructions";
    public const string TextName = "Paste the author instructions";
    public const string OpenLinkText = "Open the author instructions";
    public const string CouldNotOpen = "PaperRoute could not open the link.";

    public const string Empty = "Copy the part of the journal's instructions for authors that lists what to prepare, and paste it here.";
    public const string TooLong = "The text is longer than PaperRoute sends at once. Paste one section at a time.";

    private readonly string _link;
    private readonly Func<string, Task<bool>>? _open;

    [ObservableProperty]
    private string _articleType = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CountLine))]
    private string _text = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLinkProblem))]
    private string _linkProblem = string.Empty;

    // link is the journal's page as typed; only a web address is offered, and
    // it is only ever opened, never read.
    public AuthorInstructionsInput(string journalName, string link, Func<string, Task<bool>>? open)
    {
        ArgumentNullException.ThrowIfNull(journalName);
        ArgumentNullException.ThrowIfNull(link);
        _link = UrlSafetyService.IsSafeHttpUrl(link.Trim()) ? link.Trim() : string.Empty;
        _open = open;
        string name = journalName.Trim();
        LinkText = OpenLinkText + (name.Length > 0 ? " for " + name : string.Empty);
    }

    public event EventHandler? Changed;

    public string LinkText { get; }

    public bool HasLink => _link.Length > 0;

    public bool HasLinkProblem => LinkProblem.Length > 0;

    // The text as it is sent and checked: trimmed, and its line breaks made
    // one kind on every system, so the places the answer gives are places in
    // the text shown for review (PastedText, :562).
    public string Pasted => Lines(Text).Trim();

    // "120 of 20,000 characters. Paste one section at a time."
    public string CountLine =>
        Pasted.Length.ToString("N0", CultureInfo.CurrentCulture) + " of " +
        AssistantService.MaximumInstructionsLength.ToString("N0", CultureInfo.CurrentCulture) +
        " characters. Paste one section at a time.";

    // Why Read Instructions is off; null when it may be pressed.
    public string? Problem => Pasted.Length switch
    {
        0 => Empty,
        > AssistantService.MaximumInstructionsLength => TooLong,
        _ => null,
    };

    internal static string Lines(string? value) => LineBreaks().Replace(value ?? string.Empty, "\r\n");

    [RelayCommand]
    private async Task OpenLinkAsync()
    {
        LinkProblem = string.Empty;
        if (HasLink && (_open is null || !await _open(_link)))
        {
            LinkProblem = CouldNotOpen;
        }
    }

    partial void OnArticleTypeChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);

    partial void OnTextChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);

    [GeneratedRegex("\r\n|\r|\n")]
    private static partial Regex LineBreaks();
}
