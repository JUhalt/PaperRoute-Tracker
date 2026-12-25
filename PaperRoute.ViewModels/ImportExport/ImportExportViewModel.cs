using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.ViewModels.ImportExport;

// The Import & Export page (#434, build 19): today's page
// (Form1.Shell.vb:1936-2010), its title and line, and its five sections in
// today's words and order, each command with what it does and keeps beside
// it; "Learn and teach" is left out of the example, as today's is (:1995).
// This build brings Backup, Restore and Explore an Example Library, and the
// second wave Add Manuscript (#425), and the exports (EXPORT, its own
// partial file ImportExportViewModel.Export.cs), and Fill Blanks from
// Crossref (STAGEFILL, ImportExportViewModel.FillBlanks.cs); every
// other command is in its place, off, naming the issue that builds it, each
// under its own line below so that build changes only its own row.
//
// Backup (Form1.vb:4115-4198): the save question when the manuscript page
// shows unsaved work (No backs up the last saved version), the library saved
// first where it may be, the system's save picker with today's title and
// name, then the ZIP written by the session (ILibrarySession.BackupAsync) as
// library work, which holds the window and every other piece of work. A
// backup only reads the library, so it is on in every library that has
// manuscripts, a person's own and a snapshot included.
//
// Restore (Form1.vb:4249-4577): the save question (No drops the unsaved
// work), the system's open picker, the backup read as library work, the one
// Restore confirmation with its preview and the typed RESTORE, a wait for
// library work still running, then the restore through the session
// (ILibrarySession.RestoreAsync, the core's restore service, as 1.0.x and the
// start-up recovery window do), and the restart through the relauncher
// (RestoreRestart). It is on in a person's own library and the example, and
// off in a snapshot, which never changes.
//
// Today's result boxes are lines in the window (the map's "in-window notice",
// rows 34 to 40): each box's lines as one status line.
//
// Settings' General tab shows the Backup and Restore rows of this page, the
// one the navigator keeps, with the same commands (SettingsPageViewModel.ImportExport).
public sealed partial class ImportExportViewModel : ObservableObject, IPage
{
    // The page's title and line (Form1.Shell.vb:1939-1940).
    public const string PageTitle = "Import & Export";
    public const string PageDescription = "Every way of bringing work into PaperRoute or taking it out, and what each one keeps.";

    // The sections' headings, as written (:1978-2000); the page shows them upper-case.
    public const string BringWorkIn = "Bring work in";
    public const string TakeWorkOut = "Take work out";
    public const string KeepRecordsCurrent = "Keep records current";
    public const string LearnAndTeach = "Learn and teach";
    public const string KeepItSafe = "Keep it safe";

    // This build's three commands (:1997, 2001-2002).
    public const string ExampleText = "Explore an Example Library...";
    public const string ExampleDescription = "A fictional research group's manuscripts, in a separate window: desk rejections and rerouting, revisions, a publication, a preprint, and the File Drawer. Change anything; your own library is never opened.";
    public const string BackupText = "Backup Library...";
    public const string BackupDescription = "A ZIP of the complete library, including files PaperRoute manages. The only format that keeps everything.";
    public const string RestoreText = "Restore Backup...";
    public const string RestoreDescription = "Replaces the current library with a backup after showing what it contains. A safety backup of the current library is made first.";

    // Add Manuscript... (:1982), which opens the new manuscript page (#425).
    public const string AddManuscriptText = "Add Manuscript...";
    public const string AddManuscriptDescription = "Includes Paste a Title Page, which reads a Word or LaTeX title page on this computer.";

    // Today's words around a backup (Form1.vb:4124, 4142-4196; LibraryWork.vb:142).
    public const string NothingToBackUp = "There are no manuscripts to back up.";
    public const string BackingUp = "Backing up your library...";
    public const string BackedUpLead = "Your PaperRoute library was backed up successfully. ";
    public const string BackupContains = " The backup contains: native PaperRoute data, Excel library export, managed document files.";
    public const string CouldNotBackUp = "PaperRoute could not create the backup.";

    // The save picker's name for a backup (Form1.vb:4219-4222).
    public const string BackupNameStart = "PaperRoute_Backup_";

    // Today's words around a restore (Form1.vb:4293, 4462-4529; LibraryWork.vb:159).
    public const string ReadingTheBackup = "Reading the backup...";
    public const string NotValidated = "This backup could not be validated.";
    public const string RestoringTheBackup = "Restoring the backup...";
    public const string CouldNotRestore = "PaperRoute could not restore the backup.";
    public const string LibraryNotChanged = "Your library was not changed.";
    public const string WillRestart = " PaperRoute will now restart to open the restored library.";
    public const string LibraryBeforeRestoreAt = " Your library from before the restore is at: ";

    private readonly ShellServices _services;

    // The page listens to the session and the busy flag while it is shown only.
    private bool _listening;

    // The library holds a manuscript, read while no library work ran.
    private bool _hasManuscripts;

    // A restore went through: the library on disk is the restored one and
    // the session writes nothing more (today's handingOverAfterRestore,
    // Form1.vb:4440), so Backup and Restore stay off until the restart and,
    // should it fail, say why instead of doing nothing.
    private bool _restored;

    // Settings' one line under its Backup and Restore buttons: why each is
    // off, each reason once, as both rows give the same one while library
    // work runs or after a restart that could not happen. Empty while both
    // can run.
    [ObservableProperty]
    private string _keepItSafeWhyOff = string.Empty;

    public ImportExportViewModel(ShellServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _services = services;

        ExampleRow = new ImportExportRow(ExampleText, ExampleDescription, "ImportExport.Example", ExploreExampleCommand);
        BackupRow = new ImportExportRow(BackupText, BackupDescription, "ImportExport.Backup", BackupCommand);
        RestoreRow = new ImportExportRow(RestoreText, RestoreDescription, "ImportExport.Restore", RestoreCommand);
        AddManuscriptRow = new ImportExportRow(AddManuscriptText, AddManuscriptDescription, "ImportExport.AddManuscript", AddManuscriptCommand);
        CreateExportRows();
        CreateFillBlanks();
        CreatePublicationCheck(); // PUBCHECK (#422, build 7)

        List<ImportExportSection> sections =
        [
            new(BringWorkIn,
            [
                // == Import Spreadsheet (#434, the spreadsheet import) ==
                ImportExportRow.Later("Import Spreadsheet...", "A PaperRoute template, a legacy tracker, or any workbook through column mapping. You see a preview, including likely duplicates, before anything is added.", "ImportExport.ImportSpreadsheet", "#434"),

                // == Import BibTeX / RIS, a Stage opener (#422) ==
                ImportExportRow.Later("Import BibTeX / RIS...", "Records from a reference manager. You review each record first; likely duplicates start unchecked.", "ImportExport.ImportBibliography", "#422"),

                // == ORCID Works, a Stage opener (#422) ==
                ImportExportRow.Later("ORCID Works...", "Public works from an author's ORCID record, reviewed before anything is added. Opens Library > Authors & Affiliations: select the author, then choose ORCID...", "ImportExport.OrcidWorks", "#422"),

                // == Add Manuscript (#425, NEWMS) ==
                AddManuscriptRow,

                // == Get Import Template (#434, build 19, EXPORT) ==
                TemplateRow,
            ]),
            new(TakeWorkOut,
            [
                // == Export Library to Excel (#434, build 19, EXPORT) ==
                ExcelRow,

                // == Export Library as BibTeX, RIS, Publication & CV Export (#434, build 19, EXPORT: the Export panel) ==
                BibTeXRow,
                RisRow,
                PublicationRow,
            ]),
            new(KeepRecordsCurrent,
            [
                // == Check for Publications and Fill Blanks from Crossref, Stage openers (#422) ==
                PublicationCheckRow, // PUBCHECK (#422, build 7)
                FillBlanksRow,
            ]),
        ];

        // Not in the example's own window (:1995-1998).
        if (services.Session.Kind != LibraryKind.Example)
        {
            sections.Add(new(LearnAndTeach, [ExampleRow]));
        }

        sections.Add(new(KeepItSafe, [BackupRow, RestoreRow]));
        Sections = sections;
        ReadLibrary();
    }

    public string Title => PageTitle;

    public string Description => PageDescription;

    public IReadOnlyList<ImportExportSection> Sections { get; }

    public ImportExportRow ExampleRow { get; }

    public ImportExportRow BackupRow { get; }

    public ImportExportRow RestoreRow { get; }

    public ImportExportRow AddManuscriptRow { get; }

    // How Explore an Example Library starts the example: the Board's
    // relauncher, which the app sets (App, Prepare), unless a test gives one.
    public IRelauncher? Relauncher { get; set; }

    // How a restore that went through restarts PaperRoute: the shell's, which
    // the app gives (App, Prepare), unless a test gives one.
    public RestoreRestart? Restart { get; set; }

    private ShellViewModel? Shell => _services.Interactions as ShellViewModel;

    public void Shown(PageRequest request)
    {
        if (!_listening)
        {
            _listening = true;
            _services.Session.LibraryChanged += OnLibraryChanged;
            _services.Busy.PropertyChanged += OnBusyChanged;
            _services.Online.Changed += OnOnlineChanged;
            _services.Online.Changed += OnOnlineChangedForPublicationCheck; // PUBCHECK (#422, build 7)
        }

        ReadLibrary();
        ReadFillBlanksPanel();
        ShowPublicationCheckPanel(); // PUBCHECK (#422, build 7)
        Stage.Shown();
    }

    public void Hidden()
    {
        if (_listening)
        {
            _listening = false;
            _services.Session.LibraryChanged -= OnLibraryChanged;
            _services.Busy.PropertyChanged -= OnBusyChanged;
            _services.Online.Changed -= OnOnlineChanged;
            _services.Online.Changed -= OnOnlineChangedForPublicationCheck; // PUBCHECK (#422, build 7)
        }

        // A Stage panel stays as it is: its run goes on (StageSlot).
        Stage.Hidden();

        // The Export panel holds no work: it closes when the page is left
        // (EXPORT), once the window shows the next page. Closed here, before
        // that, it would take the keyboard with it, and the page host gives
        // the keyboard to the page shown only from a control of the page left
        // (shell design 3.2): Ctrl+1 from a record of the panel would leave
        // the keyboard nowhere.
        if (ExportPanel is { } open)
        {
            _services.Dispatcher.Post(() =>
            {
                if (ReferenceEquals(ExportPanel, open))
                {
                    CloseExportPanel();
                }
            });
        }
    }

    // == Backup and Restore on Settings' General tab (#435, build 20), as 1.0.x's Settings menu had them ==
    // Settings shows BackupRow and RestoreRow, with these commands, while this
    // page may be hidden and not listening: Settings, which listens while it
    // shows, has the two rows read the library and the busy flag again here,
    // so they are on and off, and say why, as on this page.
    public void Refresh() => ReadLibrary();

    // The save picker's name: today's, by the core's clock (Form1.vb:4219-4222).
    public static string SuggestedBackupName(DateTime now) =>
        BackupNameStart + now.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture) + ".zip";

    // The line after a backup went through (Form1.vb:4163-4181).
    public static string BackedUp(string path) => BackedUpLead + path + "." + BackupContains;

    // The line after a restore went through (Form1.vb:4512-4529).
    public static string Restored(int count, string? emergencyBackupPath) =>
        "Restored " + count.ToString(CultureInfo.CurrentCulture) + (count == 1 ? " manuscript." : " manuscripts.") + WillRestart +
        (string.IsNullOrWhiteSpace(emergencyBackupPath) ? string.Empty : LibraryBeforeRestoreAt + emergencyBackupPath);

    // Backup Library... (Form1.vb:4115-4198).
    [RelayCommand(CanExecute = nameof(CanBackup))]
    private async Task BackupAsync()
    {
        ILibrarySession session = _services.Session;
        if (!CanBackup())
        {
            return;
        }

        // Unsaved page edits (#112): Yes saves them, No backs up the last
        // saved version and keeps them on the page, Cancel stops.
        if (!await AskAboutTheManuscriptPageAsync(LeaveKind.Backup))
        {
            return;
        }

        // The library saved first, as today's SaveManuscripts (:4140-4143),
        // where it may be saved: a read-only library has nothing unsaved.
        if (LibraryWrites.MayWrite(session))
        {
            await WhenNoLibraryWorkRunsAsync();
            SaveOutcome saved = await LibrarySaveReport.SaveAndReportAsync(session, _services.Interactions, CancellationToken.None);
            if (saved.Kind != SaveOutcomeKind.Saved)
            {
                return;
            }
        }

        string? destination = await _services.Interactions.Dialogs.ChooseBackupDestinationAsync(SuggestedBackupName(CoreClock.Now));
        if (string.IsNullOrWhiteSpace(destination))
        {
            return;
        }

        await WhenNoLibraryWorkRunsAsync();
        Task<ArchiveOutcome<string>> backup = session.BackupAsync(destination, CancellationToken.None);
        _services.Interactions.Notice(BackingUp);
        ArchiveOutcome<string> outcome = await backup;
        switch (outcome.Kind)
        {
            case ArchiveOutcomeKind.Done:
                _services.Interactions.Notice(BackedUp(outcome.Value ?? destination));
                break;
            case ArchiveOutcomeKind.Failed:
                _services.Interactions.Notice(WithMessage(CouldNotBackUp, outcome.Message));
                break;
            default:
                break;
        }
    }

    // Off while library work runs, and in a library with no manuscripts.
    private bool CanBackup() => !_restored && !_services.Busy.IsLibraryBusy && _hasManuscripts;

    // Restore Backup... (Form1.vb:4249-4361, 4449-4577).
    [RelayCommand(CanExecute = nameof(CanRestore))]
    private async Task RestoreAsync()
    {
        ILibrarySession session = _services.Session;
        if (!CanRestore())
        {
            return;
        }

        // Unsaved page edits (#112): Yes saves them, No lets the restore
        // replace them, Cancel stops. Run from Settings, whose unsaved
        // changes the restart would drop, the page stays and its notice
        // offers Save and Discard, as when Settings is left another way.
        if (!await AskAboutTheManuscriptPageAsync(LeaveKind.Leave) || !await MayLeaveThePageShownAsync())
        {
            return;
        }

        string? backupPath = await _services.Interactions.Dialogs.ChooseBackupToRestoreAsync();
        if (string.IsNullOrWhiteSpace(backupPath))
        {
            return;
        }

        await WhenNoLibraryWorkRunsAsync();
        Task<ArchiveOutcome<BackupInspection>> reading = session.InspectBackupAsync(backupPath, CancellationToken.None);
        _services.Interactions.Notice(ReadingTheBackup);
        ArchiveOutcome<BackupInspection> read = await reading;
        if (read.Kind == ArchiveOutcomeKind.Failed)
        {
            _services.Interactions.Notice(WithMessage(NotValidated, read.Message));
            return;
        }

        if (read.Kind != ArchiveOutcomeKind.Done || read.Value is not { } inspection)
        {
            return;
        }

        // The library it would replace, read now: no library work runs.
        _services.Interactions.Notice(string.Empty);
        var confirmation = new RestoreConfirmationViewModel(inspection, session.Manuscripts.Count);
        if (!await _services.Interactions.Dialogs.ConfirmRestoreAsync(confirmation) || !confirmation.IsConfirmed)
        {
            return;
        }

        // A save started while the confirmation showed ends first (the
        // first wave's wait, LibraryWork); nothing else starts meanwhile.
        await WhenNoLibraryWorkRunsAsync();
        Task<ArchiveOutcome<RestoreResult>> restoring = session.RestoreAsync(backupPath, CancellationToken.None);
        _services.Interactions.Notice(RestoringTheBackup);
        ArchiveOutcome<RestoreResult> restored = await restoring;
        switch (restored.Kind)
        {
            case ArchiveOutcomeKind.Failed:
                // A failure during the swap says what was put back and names
                // the emergency ZIP (#116), and a copy that could not be kept
                // first says why in its own sentence; before the swap nothing
                // changed.
                _services.Interactions.Notice(restored.Explained
                    ? restored.Message
                    : WithMessage(CouldNotRestore, restored.Message) + " " + LibraryNotChanged);
                return;
            case ArchiveOutcomeKind.Done when restored.Value is { } result:
                _restored = true;
                Stage.Abandon();

                // What memory holds is the library replaced: the window's
                // close asks nothing from here on, the restart's included
                // (Form1.vb:4475, 4510).
                Shell?.HandOver();
                ReadLibrary();
                await RestartAsync(Restored(result.ManuscriptCount, result.EmergencyBackupPath));
                return;
            default:
                return;
        }
    }

    // Off while library work runs, and where a backup may not replace the
    // library (a snapshot), saying why.
    private bool CanRestore() => !_restored && !_services.Busy.IsLibraryBusy && _services.Session.CanRestore;

    // Add Manuscript... (Form1.Shell.vb:1982, Form1.vb:3627-3700): the manuscript
    // page in its new state, as the Board's + Add Manuscript opens it. It
    // writes, so it follows the read-only rule (LibraryWrites), and is checked
    // again when it runs.
    [RelayCommand(CanExecute = nameof(CanAddManuscript))]
    private async Task AddManuscriptAsync()
    {
        if (!CanAddManuscript())
        {
            return;
        }

        await _services.Navigator.GoAsync(PageRequest.NewManuscript());
    }

    private bool CanAddManuscript() => !_restored && LibraryWrites.MayWriteNow(_services);

    // Explore an Example Library... (Form1.Example.vb:17-31): the example
    // opens beside this window through the relauncher, as the Board's link
    // opens it, and the line says so, or why it could not.
    [RelayCommand]
    private void ExploreExample()
    {
        if ((Relauncher ?? Shell?.Board.Relauncher) is not { } relauncher)
        {
            _services.Interactions.Notice(ExampleLaunch.CouldNotOpenText);
            return;
        }

        _services.Interactions.Notice(ExampleLaunch.Open(relauncher, _services.Session.Settings?.OnlineServices));
    }

    // The restart after a restore: the line that says the library was
    // restored, then the hand-over; a restart that cannot happen says so.
    private async Task RestartAsync(string restoredLine)
    {
        _services.Interactions.Notice(restoredLine);
        if ((Restart ?? Shell?.RestoreRestart) is not { } restart)
        {
            _services.Interactions.Notice(restoredLine + " " + HandOver.CouldNotRestartText);
            return;
        }

        HandOverOutcome outcome = await restart.RunAsync(_services.Dispatcher);
        if (!outcome.HandedOver)
        {
            _services.Interactions.Notice(restoredLine + " " + (outcome.Notice ?? HandOver.CouldNotRestartText) +
                (string.IsNullOrWhiteSpace(outcome.WhyNot) ? string.Empty : " " + outcome.WhyNot));
        }
    }

    // The manuscript page's save question, when that page shows: today's
    // ConfirmUnsavedChanges asked only there (Form1.ManuscriptPage.vb:1296-1303).
    private async Task<bool> AskAboutTheManuscriptPageAsync(LeaveKind kind) =>
        _services.Navigator.CurrentPage is not IPageGuard guard || await guard.ConfirmLeaveAsync(kind);

    // A restore's restart leaves whatever page shows, without its leave
    // guard (ShellViewModel.HandOver), so the page is asked first: Settings
    // with unsaved changes stays (SettingsPageViewModel.CanLeaveAsync). The
    // manuscript page has asked its own question above; this page never
    // refuses.
    private async Task<bool> MayLeaveThePageShownAsync() =>
        _services.Navigator.CurrentPage is not { } shown || shown is IPageGuard || await shown.CanLeaveAsync();

    // Today's window was disabled for the whole of each piece of library
    // work, so none began while another ran (Form1.LibraryWork.vb:58-66).
    private Task WhenNoLibraryWorkRunsAsync() => WhenNoLibraryWorkRunsAsync(_services.Session);

    private static string WithMessage(string line, string? message) =>
        string.IsNullOrWhiteSpace(message) ? line : line + " " + message;

    private void OnLibraryChanged(object? sender, EventArgs e)
    {
        ReadLibrary();
        ExportPanel?.LibraryChanged();
        ReadFillBlanksPanel();
        ReadPublicationCheckPanel(); // PUBCHECK (#422, build 7)
    }

    private void OnBusyChanged(object? sender, PropertyChangedEventArgs e)
    {
        ReadLibrary();
        ExportPanel?.BusyChanged();
    }

    // What the commands may do now, and the line each says when it may not.
    // The library's manuscripts are read only while no library work runs.
    private void ReadLibrary()
    {
        bool busy = _services.Busy.IsLibraryBusy;
        if (!busy)
        {
            _hasManuscripts = _services.Session.Manuscripts.Count > 0;
        }

        BackupRow.WhyOff = _restored ? HandOver.CouldNotRestartText
            : busy ? LibrarySaveReport.SavingText : _hasManuscripts ? string.Empty : NothingToBackUp;
        RestoreRow.WhyOff = _restored ? HandOver.CouldNotRestartText
            : !_services.Session.CanRestore
            ? (LibraryWrites.WhyReadOnly(_services.Session) is { Length: > 0 } line ? line : LibraryWrites.ReadOnlyLine)
            : busy ? LibrarySaveReport.SavingText : string.Empty;
        AddManuscriptRow.WhyOff = _restored ? HandOver.CouldNotRestartText : LibraryWrites.WhyNotNow(_services);
        KeepItSafeWhyOff = string.Join(" ", new[] { BackupRow.WhyOff, RestoreRow.WhyOff }.Where(why => why.Length > 0).Distinct(StringComparer.Ordinal));
        BackupCommand.NotifyCanExecuteChanged();
        RestoreCommand.NotifyCanExecuteChanged();
        AddManuscriptCommand.NotifyCanExecuteChanged();
        ReadExports(busy);
        ReadFillBlanks();
        ReadPublicationCheck(); // PUBCHECK (#422, build 7)
    }
}
