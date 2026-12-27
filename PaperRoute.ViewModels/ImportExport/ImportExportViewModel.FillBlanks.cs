using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.ImportExport;

// Fill Blanks from Crossref... (#422, build 7, STAGEFILL; target map row 45):
// today's command (Form1.Publications.vb:50-60) opens the page's one Stage
// panel in place of the list of commands, and the list comes back when it
// closes. The panel is the page's: a run goes on, and a review waits, while
// another page shows. Later Stage openers of this page (Check for
// Publications, the bibliography import) open the same slot with an adapter
// of their own.
//
// The command is off, saying why, where it could not finish: in a library
// that cannot be saved, while library work runs, and while the DOI lookup may
// not go online (Work offline, or turned off in Settings). A library with no
// DOI opens it, as today, and the panel says where to add one.
public sealed partial class ImportExportViewModel
{
    // Today's row (Form1.Shell.vb:1993).
    public const string FillBlanksText = "Fill Blanks from Crossref...";
    public const string FillBlanksDescription = "For manuscripts with a DOI: fills empty fields such as the journal, date, volume, and pages, after showing every change. It never replaces a value.";

    // The adapter of the open panel, which reads the library again with the page.
    private FillBlanksStage? _fillBlanks;

    public ImportExportRow FillBlanksRow { get; private set; } = null!;

    // The page's one Stage panel.
    public StageSlot Stage { get; private set; } = null!;

    // Where a lookup asks and the pause after each, the app's own unless a
    // test gives others (today's Form1.publicationSource and
    // FillBlanksForm.Pause).
    public Func<IPublicationSource>? PublicationSource { get; set; }

    public TimeSpan? LookupPause { get; set; }

    private void CreateFillBlanks()
    {
        FillBlanksRow = new ImportExportRow(FillBlanksText, FillBlanksDescription, "ImportExport.FillBlanks", OpenFillBlanksCommand);
        Stage = new StageSlot(_services, PageTitle);
        Stage.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StageSlot.IsOpen))
            {
                OnPropertyChanged(nameof(AreCommandsShown));
            }
        };
        Stage.Closed += (_, _) => _fillBlanks = null;
    }

    [RelayCommand(CanExecute = nameof(CanOpenFillBlanks))]
    private void OpenFillBlanks()
    {
        if (!CanOpenFillBlanks())
        {
            return;
        }

        var adapter = new FillBlanksStage(_services.Session, new LibrarySaveDoor(_services.Session, _services.Interactions), PublicationSource, LookupPause);
        if (Stage.Open(adapter, FillBlanksRow.AutomationId))
        {
            _fillBlanks = adapter;
        }
    }

    private bool CanOpenFillBlanks() => WhyNoFillBlanks().Length == 0;

    private string WhyNoFillBlanks() =>
        _restored ? HandOver.CouldNotRestartText
        : LibraryWrites.WhyNotNow(_services) is { Length: > 0 } line ? line
        : _services.Online.BlockedMessage(OnlineServiceCatalog.Crossref) ?? string.Empty;

    private void ReadFillBlanks()
    {
        FillBlanksRow.WhyOff = WhyNoFillBlanks();
        OpenFillBlanksCommand.NotifyCanExecuteChanged();
    }

    private void ReadFillBlanksPanel() => _fillBlanks?.ReadLibrary();

    private void OnOnlineChanged(object? sender, EventArgs e) => ReadFillBlanks();
}
