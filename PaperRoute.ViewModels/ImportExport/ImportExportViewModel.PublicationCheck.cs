using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.ImportExport;

// Check for Publications... (#422, build 7, PUBCHECK; target map row 44):
// today's command (Form1.Publications.vb:32-48) opens the page's one Stage
// panel in place of the list of commands, as Fill Blanks from Crossref does,
// and the list comes back when it closes. The manuscript page's More menu
// opens the same panel here for its one manuscript, which is then listed
// first and alone checked (Form1.ManuscriptPage.vb:1196-1215), and that page
// shows again, with the saved record, when the panel closes. Both are moves
// like any other, so Back from the manuscript leads here, as its link says.
//
// The command is off, saying why, where it could not finish: in a library
// that cannot be saved (what it finds is saved at once), while library work
// runs, and while the publication check may not go online (Work offline, or
// turned off in Settings). A library with nothing to check opens it, as
// today, and the panel says why.
public sealed partial class ImportExportViewModel
{
    // Today's row (Form1.Shell.vb:1992).
    public const string PublicationCheckText = "Check for Publications...";
    public const string PublicationCheckDescription = "Asks Crossref, and your ORCID record if you like, whether manuscripts you are tracking have been published. Only when you ask; nothing changes until you choose Mark Published.";

    // The adapter of the open panel, which reads the library again with the page.
    private CheckForPublicationsStage? _publicationCheck;

    // The manuscript whose page opened the panel, until the panel closes or
    // the person comes to this page another way.
    private Guid? _checkedFrom;

    // A panel is being opened: one that gives way to it takes nobody back.
    private bool _openingPublicationCheck;

    public ImportExportRow PublicationCheckRow { get; private set; } = null!;

    // How Review Match opens a match's page in the person's browser: the
    // window's, which the page's view gives, unless a test gives one.
    public IPlatformActions? Platform { get; set; }

    private void CreatePublicationCheck()
    {
        PublicationCheckRow = new ImportExportRow(PublicationCheckText, PublicationCheckDescription, "ImportExport.CheckForPublications", OpenPublicationCheckCommand);
        Stage.Closed += OnPublicationCheckClosed;
    }

    [RelayCommand(CanExecute = nameof(CanOpenPublicationCheck))]
    private void OpenPublicationCheck() => OpenPublicationCheck(null);

    // Why the manuscript page's command cannot open the panel now; empty when
    // it can. Besides the row's own reasons: another panel of this page that
    // runs or holds a review does not give way.
    public string WhyNoPublicationCheckNow() =>
        WhyNoPublicationCheck() is { Length: > 0 } why ? why
        : Stage.Panel is { Step: not StageStep.Input } open ? StillOpen(open.Texts.Title)
        : string.Empty;

    public static string StillOpen(string title) => title + " is open on " + PageTitle + ". Finish or close it there first.";

    // For the manuscript page, once this page shows: the panel for that one
    // manuscript. Returns why it did not open; empty when it did.
    public string OpenPublicationCheckFor(Guid manuscriptId)
    {
        if (WhyNoPublicationCheckNow() is { Length: > 0 } why)
        {
            return why;
        }

        if (!OpenPublicationCheck(manuscriptId))
        {
            return StillOpen(Stage.Panel?.Texts.Title ?? PageTitle);
        }

        _checkedFrom = manuscriptId;
        return string.Empty;
    }

    private bool OpenPublicationCheck(Guid? manuscriptId)
    {
        if (!CanOpenPublicationCheck())
        {
            return false;
        }

        var adapter = new CheckForPublicationsStage(
            _services.Session,
            new LibrarySaveDoor(_services.Session, _services.Interactions),
            manuscriptId is { } id ? [id] : null,
            PublicationSource,
            LookupPause,
            page => Platform is { } platform ? platform.LaunchAsync(page) : Task.FromResult(false));
        _openingPublicationCheck = true;
        try
        {
            if (!Stage.Open(adapter, PublicationCheckRow.AutomationId))
            {
                return false;
            }
        }
        finally
        {
            _openingPublicationCheck = false;
        }

        _publicationCheck = adapter;
        return true;
    }

    private bool CanOpenPublicationCheck() => WhyNoPublicationCheck().Length == 0;

    private string WhyNoPublicationCheck() =>
        _restored ? HandOver.CouldNotRestartText
        : LibraryWrites.WhyNotNow(_services) is { Length: > 0 } line ? line
        : _services.Online.BlockedMessage(OnlineServiceCatalog.PublicationCheck) ?? string.Empty;

    private void ReadPublicationCheck()
    {
        PublicationCheckRow.WhyOff = WhyNoPublicationCheck();
        OpenPublicationCheckCommand.NotifyCanExecuteChanged();
    }

    // Shown's line: the open panel reads the library again, and a person who
    // came to this page themselves is not taken to a manuscript afterwards.
    private void ShowPublicationCheckPanel()
    {
        _checkedFrom = null;
        _publicationCheck?.ReadLibrary();
    }

    private void ReadPublicationCheckPanel() => _publicationCheck?.ReadLibrary();

    private void OnOnlineChangedForPublicationCheck(object? sender, EventArgs e) => ReadPublicationCheck();

    // The panel closed. Opened from a manuscript's page, that page shows
    // again with the record as the library holds it now, as today
    // (Form1.ManuscriptPage.vb:1209-1213), while the library still holds it.
    private void OnPublicationCheckClosed(object? sender, StageSlotClosedEventArgs e)
    {
        Guid? from = _checkedFrom;
        _checkedFrom = null;
        if (_openingPublicationCheck)
        {
            return;
        }

        _publicationCheck = null;
        if (from is { } id)
        {
            // Not in this turn, and not in the next: the window gives the
            // keyboard of the panel just hidden to nothing, and the page's
            // view puts it back on this command in the turn it posts as the
            // panel closes. The manuscript's page shown after that takes the
            // keyboard from there; shown before, it would get none.
            _services.Dispatcher.Post(() => _services.Dispatcher.Post(() => GoBackToManuscript(id)));
        }
    }

    private void GoBackToManuscript(Guid id)
    {
        if (!Stage.IsOpen && _services.Navigator.Current?.Page == PageKey.ImportExport
            && !_services.Session.IsWorking && _services.Session.Manuscripts.Any(item => item is not null && item.Id == id))
        {
            _ = _services.Navigator.GoAsync(PageRequest.ManuscriptAt(id));
        }
    }
}
