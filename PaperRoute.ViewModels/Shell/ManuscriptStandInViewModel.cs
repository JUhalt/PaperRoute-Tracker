using CommunityToolkit.Mvvm.ComponentModel;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.Shell;

// The manuscript page until build 9 (shell design 2.1, B10): the place a
// Board card opens, which shows the manuscript's title, the section asked for
// ("Route" from View route) and one sentence naming the issue that builds the
// page; or, for a manuscript the library no longer holds, today's words alone
// (Form1.ManuscriptPage.vb:153-162; 3.1 row 23). Like today's manuscript page
// it is kept (Form1.Shell.vb:992-998): one page shows every manuscript, each
// arriving through Shown with its request.
//
// The seam V1a takes (#424): the catalog's Manuscript row makes the real page
// in place of this one, and that page reads the same PageRequest in Shown, the
// manuscript's id and the section. Besides the catalog's row, only PageViews
// names this class (its view). V1a replaces both: the row's factory makes the
// real page, and PageViews maps that page to its view.
public sealed partial class ManuscriptStandInViewModel : ObservableObject, IPage
{
    // Today's empty page (Form1.ManuscriptPage.vb:157), word for word.
    public const string MissingText = "This manuscript is no longer in the library.";

    private readonly ILibrarySession _session;

    // Whether the page listens to the library: while it is shown only, so a
    // hidden page holds no handler (IPage.Hidden).
    private bool _listening;

    // The manuscript the page shows; empty while it is missing.
    [ObservableProperty]
    private string _manuscriptTitle = string.Empty;

    // The library no longer holds the manuscript asked for.
    [ObservableProperty]
    private bool _isMissing = true;

    // The request that showed the page last: the manuscript and its section.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SectionText))]
    [NotifyPropertyChangedFor(nameof(HasSection))]
    private PageRequest? _request;

    public ManuscriptStandInViewModel(ILibrarySession session, string issue)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentException.ThrowIfNullOrWhiteSpace(issue);
        _session = session;
        Issue = issue;
    }

    // The page host's name: the page, whichever manuscript it shows, since
    // the host takes a page's title when the page changes (PageHost).
    public string Title => "Manuscript";

    // The GitHub issue that builds the page: "#424".
    public string Issue { get; }

    // The sentence under the title, worded as a page being built's.
    public string Sentence => "This page is being built in issue " + Issue + ".";

    // The section asked for, in a line of its own; empty with none.
    public string SectionText => Request?.Section is { Length: > 0 } section ? "Opened at its " + section + " section." : string.Empty;

    public bool HasSection => SectionText.Length > 0;

    public void Shown(PageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        Request = request;
        if (!_listening)
        {
            _session.LibraryChanged += OnLibraryChanged;
            _listening = true;
        }

        Refresh();
    }

    public void Hidden()
    {
        _session.LibraryChanged -= OnLibraryChanged;
        _listening = false;
    }

    // A manuscript deleted or renamed while it shows: the page follows, as
    // today's shows the empty page once the manuscript is gone.
    private void OnLibraryChanged(object? sender, EventArgs e) => Refresh();

    // The manuscript asked for, looked up in the library as the navigator's
    // history does (Navigator.IsHeld). While a library save runs nothing
    // reads the library (shell design 2.6 rule 4); the session raises
    // LibraryChanged once it has ended, and the page looks again then. Until
    // then it shows no manuscript's title and does not call one missing, so a
    // request that arrives during a save never shows the last manuscript's
    // title or the missing words for a manuscript the library holds.
    private void Refresh()
    {
        if (Request is not { } request)
        {
            return;
        }

        if (_session.IsWorking)
        {
            IsMissing = false;
            ManuscriptTitle = string.Empty;
            return;
        }

        Manuscript? manuscript = _session.Manuscripts.FirstOrDefault(candidate => candidate is not null && candidate.Id == request.ManuscriptId);
        IsMissing = manuscript is null;
        ManuscriptTitle = manuscript?.Title ?? string.Empty;
    }
}
