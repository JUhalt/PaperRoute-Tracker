using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline.Services;

namespace PaperRoute.ViewModels.Help;

// Where the panel's reading area goes once it shows the topic: a run of text
// (a heading to put at the top, or a match to select, Length above 0), else a
// distance from the topic's top; and whether the keyboard goes there too.
public sealed record HelpArrival(GuideText? Text, int Start, int Length, double Position, bool TakesKeyboard);

// The Help panel (#435, build 20, HELP; target map row 55): 1.0.x's User
// Guide window (HelpForm.vb) as a panel beside the page. It shows one topic
// of the guide at a time, or the list of topics; follows the guide's links
// and goes back; and finds text in the whole guide, Find Next going on from
// match to match and round again, as today's did.
//
// Nothing here goes online by itself: a web link, and Open Guide on GitHub,
// open in the person's browser through the window (openLink), only for an
// http or https address and only when chosen.
public sealed partial class HelpPanelViewModel : ObservableObject
{
    public const string PanelTitle = "Help";
    public const string CloseText = "Close";
    public const string BackText = "Back";
    public const string TopicsText = "Topics";

    // The search bar's words (HelpForm.vb).
    public const string FindLabel = "Find";
    public const string FindPlaceholder = "Feature or task...";
    public const string FindNextText = "Find Next";

    // The footer's (HelpForm.vb:223-275).
    public const string GitHubText = "Open Guide on GitHub";
    public const string ExampleText = "Explore an Example Library...";
    public const string ExampleHelp = "Opens a fictional research group's library in a separate window. Your own library is not changed.";

    public const string CouldNotOpenLink = "PaperRoute could not open the link.";
    public const string CopiedText = "The topic is copied.";
    public const string NotCopiedText = "The clipboard is busy; try again.";

    private readonly Func<Guide> _guide;
    private readonly Func<Uri, Task<bool>> _openLink;

    // The topics left, the last at the top, each with where it was read.
    private readonly Stack<(GuideTopic Topic, double Position)> _left = new();

    // The match shown, for Find Next to go on from; null once the person has
    // gone elsewhere.
    private GuideMatch? _match;

    // Whether the panel is open. The window shows and docks it (MainWindow.Help.cs).
    [ObservableProperty]
    private bool _isOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsTopics))]
    [NotifyCanExecuteChangedFor(nameof(TopicsCommand))]
    private GuideTopic? _topic;

    [ObservableProperty]
    private string _findText = string.Empty;

    // The line under the search bar: which match is shown, that there is
    // none, or that a link did not open.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLine))]
    private string _line = string.Empty;

    public HelpPanelViewModel(Func<Guide> guide, Func<Uri, Task<bool>> openLink, ICommand? openExample = null)
    {
        ArgumentNullException.ThrowIfNull(guide);
        ArgumentNullException.ThrowIfNull(openLink);
        _guide = guide;
        _openLink = openLink;
        OpenExampleCommand = openExample;
    }

    // The panel shows another place: Arrival says where.
    public event EventHandler? Arrived;

    // Find Next with nothing to find: the search box takes the keyboard.
    public event EventHandler? FindRequested;

    // Where the panel went last, for a view made after it.
    public HelpArrival? Arrival { get; private set; }

    // How far down the topic the person has read; the view keeps it, and Back
    // returns to it.
    public double Position { get; set; }

    public bool HasLine => Line.Length > 0;

    // The list of topics is shown.
    public bool ShowsTopics => ReferenceEquals(Topic, _guide().Contents);

    // Opens the example library in a window of its own; null in the example,
    // whose window has no such button today either (Form1.RemindersHelp.vb).
    public ICommand? OpenExampleCommand { get; }

    public bool ShowsExample => OpenExampleCommand is not null;

    // Opens the panel at a place, or takes an open panel there.
    public void Open(HelpPlace place)
    {
        ArgumentNullException.ThrowIfNull(place);
        Guide guide = _guide();
        GuideTopic topic = guide.Topic(place.File) ?? guide.Contents;
        if (IsOpen)
        {
            GoTo(topic, place.Anchor);
            return;
        }

        Show(topic, place.Anchor);
        IsOpen = true;
    }

    // Closes it: the next opening starts afresh, as a new window did.
    [RelayCommand]
    public void Close()
    {
        IsOpen = false;
        _left.Clear();
        BackCommand.NotifyCanExecuteChanged();
        FindText = string.Empty;
        Line = string.Empty;
        _match = null;
    }

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back()
    {
        (GuideTopic topic, double position) = _left.Pop();
        BackCommand.NotifyCanExecuteChanged();
        _match = null;
        Line = string.Empty;
        Topic = topic;
        Arrive(new HelpArrival(null, 0, 0, position, TakesKeyboard: true));
    }

    private bool CanGoBack() => _left.Count > 0;

    // The list of topics.
    [RelayCommand(CanExecute = nameof(CanShowTopics))]
    private void Topics() => GoTo(_guide().Contents, null);

    private bool CanShowTopics() => !ShowsTopics;

    // A link of the guide: another topic, a heading, or a web page.
    [RelayCommand]
    private async Task FollowLinkAsync(string? target)
    {
        Line = string.Empty;
        if (string.IsNullOrWhiteSpace(target))
        {
            return;
        }

        if (target.Contains("://", StringComparison.Ordinal))
        {
            await OpenWebPageAsync(target);
            return;
        }

        string[] parts = target.Split('#', 2);
        GuideTopic? topic = parts[0].Length == 0 ? Topic : _guide().Topic(parts[0]);
        if (topic is not null)
        {
            GoTo(topic, parts.Length > 1 ? parts[1] : null);
        }
    }

    // The next match after the one shown, or the first in the topic shown or
    // after it, going round at the end (HelpForm.FindNext). The keyboard
    // stays in the search box, so Enter goes on.
    [RelayCommand]
    private void FindNext()
    {
        string text = FindText.Trim();
        if (text.Length == 0)
        {
            Line = string.Empty;
            FindRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        Guide guide = _guide();
        IReadOnlyList<GuideMatch> found = guide.Find(text);
        if (found.Count == 0)
        {
            _match = null;
            Line = "PaperRoute could not find '" + text + "' in the local User Guide.";
            return;
        }

        int last = _match is null ? -1 : IndexOf(found, _match);
        int next = last >= 0 ? (last + 1) % found.Count : FirstFrom(guide, found);
        GuideMatch match = found[next];

        // The searched topics are not each a step back: Back returns to where
        // the search began.
        if (_match is null)
        {
            Leave();
        }

        _match = match;
        Topic = match.Topic;
        Arrive(new HelpArrival(match.Text, match.Start, match.Length, 0, TakesKeyboard: false));
        Line = string.Create(CultureInfo.CurrentCulture, $"Match {next + 1} of {found.Count}, in {match.Topic.Title}");
    }

    // This topic's page on GitHub, where the guide of the newest version is
    // (UpdateService.GitHubGuideUrl today). The address is the core's, with
    // the 1.1 guide's file in place of the 1.0 guide's.
    [RelayCommand]
    private Task OpenOnGitHubAsync()
    {
        Line = string.Empty;
        return OpenWebPageAsync(GitHubAddress(Topic?.File ?? Guide.IndexFile));
    }

    internal static string GitHubAddress(string file) =>
        UserGuideService.GitHubGuideUrlFor(string.Empty, developmentBuild: true).Replace("/docs/USER_GUIDE.md", "/docs/guide-v11/" + file, StringComparison.Ordinal);

    // The view copied the whole topic, which shows nowhere else, or could not.
    public void SayCopied(bool copied) => Line = copied ? CopiedText : NotCopiedText;

    partial void OnFindTextChanged(string value) => Line = string.Empty;

    private async Task OpenWebPageAsync(string address)
    {
        if (!UrlSafetyService.IsSafeHttpUrl(address) || !await _openLink(new Uri(address, UriKind.Absolute)))
        {
            Line = CouldNotOpenLink;
        }
    }

    private void GoTo(GuideTopic topic, string? anchor)
    {
        Leave();
        Show(topic, anchor);
    }

    private void Leave()
    {
        if (Topic is { } topic)
        {
            _left.Push((topic, Position));
            BackCommand.NotifyCanExecuteChanged();
        }
    }

    private void Show(GuideTopic topic, string? anchor)
    {
        _match = null;
        Line = string.Empty;
        Topic = topic;
        Arrive(new HelpArrival(anchor is null ? null : topic.Heading(anchor)?.Text, 0, 0, 0, TakesKeyboard: true));
    }

    private void Arrive(HelpArrival arrival)
    {
        Arrival = arrival;
        Arrived?.Invoke(this, EventArgs.Empty);
    }

    // The match shown among those found now, which are new objects each time.
    private static int IndexOf(IReadOnlyList<GuideMatch> found, GuideMatch match) =>
        found.ToList().FindIndex(other => ReferenceEquals(other.Text, match.Text) && other.Start == match.Start && other.Length == match.Length);

    private int FirstFrom(Guide guide, IReadOnlyList<GuideMatch> found)
    {
        var order = guide.Topics.ToList();
        int shown = Topic is null ? -1 : order.IndexOf(Topic);
        return Math.Max(0, found.ToList().FindIndex(match => order.IndexOf(match.Topic) >= shown));
    }
}
