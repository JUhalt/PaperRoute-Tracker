using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline.Models;

namespace PaperRoute.ViewModels.Settings.About;

// Settings' Diagnostics section (#435, build 20, ABOUTDIAG): today's
// Diagnostics window (DiagnosticsForm.vb) on the General tab. What a Preview
// tester attaches to a bug report: the safe report (DiagnosticsReport), with
// Copy Report, Save Report... and Open Data Folder, whose results are said
// on the section's note line instead of a message box (the target map's
// "results as inline notes"). The words are today's. None of it writes to
// the library, so every command is on in every library, a read-only one too,
// and while library work runs; Save Report writes only the file the person
// chose. The section opens closed, so the General tab still fits the window
// without a scroll bar (#375); Show opens it, as today's menu item opened the
// window.
public sealed partial class DiagnosticsSectionViewModel : ObservableObject
{
    // Today's words (DiagnosticsForm.vb:62-123, 286-414).
    public const string Title = "Diagnostics";

    // Today's help line (DiagnosticsForm.vb:76) in its two sentences. The
    // first is the section's line under its title (Summary), shown open or
    // closed; the open section shows only the second under it (PrivacyText),
    // so the first is said once, not twice.
    public const string Summary = "Safe technical information for troubleshooting.";
    public const string PrivacyText = "Manuscript titles, notes, reviewer comments, and document contents are not included.";
    public const string ReportName = "Diagnostics report";
    public const string CopyReportText = "Copy Report";
    public const string SaveReportText = "Save Report...";
    public const string OpenDataFolderText = "Open Data Folder";
    public const string CopiedText = "The diagnostic report was copied to the clipboard.";
    public const string CouldNotCopyText = "PaperRoute could not copy the diagnostic report.";
    public const string SavedText = "The diagnostic report was saved successfully.";
    public const string CouldNotSaveText = "PaperRoute could not save the diagnostic report.";
    public const string CouldNotOpenText = "PaperRoute could not open the data folder.";
    public const string HeldText = " is open in another program. Close it there, then try again.";
    public const string PickerTitle = "Save PaperRoute Diagnostic Report";
    public const string FileNameStart = "PaperRoute_Diagnostics_";

    private readonly Func<AppSettings> _settings;
    private readonly Func<DiagnosticsFacts> _readFacts;
    private readonly Func<DateTime> _now;
    private readonly Func<bool>? _workingOffline;
    private DiagnosticsFacts? _facts;
    private string _reportText = string.Empty;
    private string _note = string.Empty;
    private IAboutPlatform? _platform;

    // The section is open: the report and its commands show.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowText))]
    [NotifyPropertyChangedFor(nameof(ShowName))]
    private bool _isOpen;

    // settings: the library's settings as saved (the session's, not the
    // page's unsaved copy, as today's window read appSettings); readFacts:
    // what the report reads of this copy and its system
    // (DiagnosticsFacts.ForThisProcess unless a test gives its own); now: the
    // clock that names a saved report; workingOffline: whether Work offline is
    // on as the online gate holds it now (the page's OnlineGate), today's
    // OnlineAccess.IsWorkingOffline; without it the settings say.
    public DiagnosticsSectionViewModel(Func<AppSettings> settings, Func<DiagnosticsFacts>? readFacts = null, Func<DateTime>? now = null, Func<bool>? workingOffline = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _readFacts = readFacts ?? DiagnosticsFacts.ForThisProcess;
        _now = now ?? (() => DateTime.Now);
        _workingOffline = workingOffline;
        Refresh();
    }

    public string ShowText => IsOpen ? SectionToggle.HideText : SectionToggle.ShowText;

    // The button's name for a screen reader: "Show Diagnostics".
    public string ShowName => ShowText + " " + Title;

    // The report as built last (today's text box, which opens with nothing selected).
    public string ReportText
    {
        get => _reportText;
        private set => SetProperty(ref _reportText, value);
    }

    // What the last Copy, Save or Open Data Folder said; empty until then.
    public string Note
    {
        get => _note;
        private set
        {
            if (SetProperty(ref _note, value))
            {
                OnPropertyChanged(nameof(HasNote));
            }
        }
    }

    public bool HasNote => Note.Length > 0;

    // The folder Open Data Folder opens: the library's data folder (today's
    // Path.GetDirectoryName of the data file).
    public string DataFolder => _facts?.DataFolder ?? string.Empty;

    // The window's clipboard, save picker and launcher (the view gives
    // them; tests give their own).
    public IAboutPlatform? Platform
    {
        get => _platform;
        set
        {
            if (SetProperty(ref _platform, value))
            {
                CopyReportCommand.NotifyCanExecuteChanged();
                SaveReportCommand.NotifyCanExecuteChanged();
                OpenDataFolderCommand.NotifyCanExecuteChanged();
            }
        }
    }

    // Today's file name (DiagnosticsForm.vb:340), at the clock's minute.
    public static string FileNameFor(DateTime now) =>
        FileNameStart + now.ToString("yyyy-MM-dd_HHmm", CultureInfo.InvariantCulture) + ".txt";

    // Builds the report again from the settings saved now and the system as
    // it is now. Never throws: a fact that cannot be read says so.
    public void Refresh()
    {
        _facts = _readFacts();
        ReportText = DiagnosticsReport.Build(_facts, _settings(), _workingOffline?.Invoke());
        OnPropertyChanged(nameof(DataFolder));
    }

    [RelayCommand]
    private void Toggle() => IsOpen = !IsOpen;

    // Copy Report (DiagnosticsForm.vb:286-322). Never throws. Each command
    // first clears what the last one said, as today's message box was gone
    // by then, so an old failure never stands beside a later success.
    [RelayCommand(CanExecute = nameof(HasPlatform))]
    private async Task CopyReportAsync()
    {
        if (Platform is not { } platform)
        {
            return;
        }

        Note = string.Empty;
        try
        {
            await platform.CopyTextAsync(ReportText);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Note = CouldNotCopyText + " " + ex.Message;
            return;
        }

        Note = CopiedText;
    }

    // Save Report... (DiagnosticsForm.vb:325-371): the system's picker, then
    // the report as UTF-8 without a byte order mark. No file chosen changes
    // nothing and says nothing, as today. Never throws.
    [RelayCommand(CanExecute = nameof(HasPlatform))]
    private async Task SaveReportAsync()
    {
        if (Platform is not { } platform)
        {
            return;
        }

        Note = string.Empty;
        string? path;
        try
        {
            path = await platform.ChooseReportFileAsync(FileNameFor(_now()));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Note = CouldNotSaveText + " " + ex.Message;
            return;
        }

        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            await File.WriteAllTextAsync(path, ReportText, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Note = CouldNotSaveText + " " + WriteFailureText(path, ex);
            return;
        }

        Note = SavedText;
    }

    // Open Data Folder (DiagnosticsForm.vb:374-428): a folder the system
    // could not open is said on the note line. Never throws.
    [RelayCommand(CanExecute = nameof(HasPlatform))]
    private async Task OpenDataFolderAsync()
    {
        if (Platform is not { } platform || string.IsNullOrWhiteSpace(DataFolder))
        {
            return;
        }

        Note = string.Empty;
        bool opened;
        try
        {
            opened = await platform.OpenFolderAsync(DataFolder);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Note = CouldNotOpenText + " " + ex.Message;
            return;
        }

        if (!opened)
        {
            Note = CouldNotOpenText;
        }
    }

    // What a save that failed says after "PaperRoute could not save the
    // diagnostic report.", as today's StorageFile.WriteFailureText (a Friend
    // of the core): for a file another program holds, its name and what to
    // do; otherwise the error's own words. Held means the low word 32 or 33
    // on Windows, and elsewhere the system's EWOULDBLOCK (11 on Linux, 35 on
    // macOS), the advisory lock .NET keeps for FileShare there
    // (StorageFile.vb:114-160).
    public static string WriteFailureText(string path, Exception ex)
    {
        ArgumentNullException.ThrowIfNull(ex);
        return IsHeldByAnotherProgram(ex)
            ? Path.GetFileName(path) + HeldText
            : ex.Message;
    }

    private static bool IsHeldByAnotherProgram(Exception ex)
    {
        if (ex is not IOException || ex is FileNotFoundException || ex is DirectoryNotFoundException)
        {
            return false;
        }

        int code = ex.HResult & 0xFFFF;
        if (code is 32 or 33)
        {
            return true;
        }

        return !OperatingSystem.IsWindows() && ex.HResult == (OperatingSystem.IsMacOS() || OperatingSystem.IsFreeBSD() ? 35 : 11);
    }

    private bool HasPlatform() => Platform is not null;
}
