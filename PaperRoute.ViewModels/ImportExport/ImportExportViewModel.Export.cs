using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings.About;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ImportExport;

// The exports of the Import & Export page (#434, build 19, EXPORT; target
// map rows 41 and 43): Get Import Template... and Export Library to Excel...
// as today's (Form1.vb:3947-4109), the system's save picker and then the
// core's workbook; Export Library as BibTeX... and as RIS... and Publication &
// CV Export... open the page's one Export panel (ExportPanelViewModel) in
// place of its list of commands, and the list comes back when it closes.
//
// Nothing here changes the library. A command that reads it is off while
// library work runs, and after a restore that went through (the library in
// memory is the one replaced); Export Library to Excel is off, too, in a
// library with no manuscripts, in today's words. The template reads nothing
// and is always on.
public sealed partial class ImportExportViewModel
{
    // Today's rows (Form1.Shell.vb:1983, 1987-1990).
    public const string TemplateText = "Get Import Template...";
    public const string TemplateDescription = "A blank workbook with the standard columns, ready to fill in.";
    public const string ExcelText = "Export Library to Excel...";
    public const string ExcelDescription = "A readable workbook of the library. It is a partial format; a backup keeps everything.";
    public const string BibTeXText = "Export Library as BibTeX...";
    public const string BibTeXDescription = "Your manuscripts as references for a reference manager.";
    public const string RisText = "Export Library as RIS...";
    public const string RisDescription = "The same, in RIS format.";
    public const string PublicationText = "Publication & CV Export...";
    public const string PublicationDescription = "Formatted lists of your work for a CV or report.";

    // The command whose panel is open, so the keyboard goes back to it.
    private ImportExportRow? _exportOpenedBy;

    // The Export panel while it is open; null shows the list of commands.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsExportPanelOpen), nameof(AreCommandsShown))]
    private ExportPanelViewModel? _exportPanel;

    // After the Export panel closed, with the command that opened it (the
    // view puts the keyboard back on that command's button).
    public event EventHandler<ImportExportRow>? ExportPanelClosed;

    public bool IsExportPanelOpen => ExportPanel is not null;

    public bool AreCommandsShown => ExportPanel is null && !Stage.IsOpen;

    public ImportExportRow TemplateRow { get; private set; } = null!;

    public ImportExportRow ExcelRow { get; private set; } = null!;

    public ImportExportRow BibTeXRow { get; private set; } = null!;

    public ImportExportRow RisRow { get; private set; } = null!;

    public ImportExportRow PublicationRow { get; private set; } = null!;

    // Today's window was disabled for the whole of each piece of library
    // work, so none began while another ran (Form1.LibraryWork.vb:58-66).
    internal static async Task WhenNoLibraryWorkRunsAsync(ILibrarySession session)
    {
        while (session.IsWorking)
        {
            await LibraryWork.WhenIdleAsync(session);
        }
    }

    private void CreateExportRows()
    {
        TemplateRow = new ImportExportRow(TemplateText, TemplateDescription, "ImportExport.ImportTemplate", TemplateCommand);
        ExcelRow = new ImportExportRow(ExcelText, ExcelDescription, "ImportExport.ExportExcel", ExcelCommand);
        BibTeXRow = new ImportExportRow(BibTeXText, BibTeXDescription, "ImportExport.ExportBibTeX", OpenBibTeXCommand);
        RisRow = new ImportExportRow(RisText, RisDescription, "ImportExport.ExportRis", OpenRisCommand);
        PublicationRow = new ImportExportRow(PublicationText, PublicationDescription, "ImportExport.PublicationExport", OpenPublicationCommand);
    }

    // Get Import Template... (Form1.vb:3947-4012): the picker, then the
    // core's blank workbook at the place chosen.
    [RelayCommand]
    private async Task TemplateAsync()
    {
        string? path = await ChooseExportFileAsync(ExportPicker.ForTemplate(), ExportWords.CouldNotCreateTemplate);
        if (path is null)
        {
            return;
        }

        try
        {
            ExportFile.Write(path, partial => new StandardTemplateGenerator().Generate(partial));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _services.Interactions.Notice(ExportWords.With(ExportWords.CouldNotCreateTemplate, DiagnosticsSectionViewModel.WriteFailureText(path, ex)));
            return;
        }

        _services.Interactions.Notice(ExportWords.TemplateCreated + " " + path);
    }

    // Long enough for a frame or two.
    private static readonly TimeSpan DrawPause = TimeSpan.FromMilliseconds(50);

    // Export Library to Excel... (Form1.vb:4019-4109): every manuscript of
    // the library in the core's workbook, at the place chosen.
    [RelayCommand(CanExecute = nameof(CanExportWorkbook))]
    private async Task ExcelAsync()
    {
        if (!CanExportWorkbook())
        {
            return;
        }

        if (_services.Session.Manuscripts.Count == 0)
        {
            _services.Interactions.Notice(ExportWords.NothingToExport);
            return;
        }

        string? path = await ChooseExportFileAsync(ExportPicker.ForWorkbook(CoreClock.Now), ExportWords.CouldNotExportLibrary);
        if (path is null)
        {
            return;
        }

        // The workbook is written on the window's own thread, which reads the
        // records it shows, and a large library takes seconds: the line says so
        // first, and the pause lets the window draw it (#602).
        _services.Interactions.Notice(ExportWords.ExportingLibrary);
        await Task.Delay(DrawPause);

        // A save begun while the picker showed ends before the records are read.
        await WhenNoLibraryWorkRunsAsync(_services.Session);
        IReadOnlyList<ManuscriptPipeline.Models.Manuscript> library = _services.Session.Manuscripts;
        try
        {
            ExportFile.Write(path, partial => new LibraryExcelExporter().Export(partial, library));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _services.Interactions.Notice(ExportWords.With(ExportWords.CouldNotExportLibrary, DiagnosticsSectionViewModel.WriteFailureText(path, ex)));
            return;
        }

        _services.Interactions.Notice(ExportWords.LibraryExported(library.Count, path));
    }

    private bool CanExportWorkbook() => !_restored && !_services.Busy.IsLibraryBusy && _hasManuscripts;

    // Export Library as BibTeX... and as RIS... (Form1.Bibliography.vb:258-270).
    [RelayCommand(CanExecute = nameof(CanOpenExport))]
    private void OpenBibTeX() => OpenExport(ExportPanelKind.BibTeX, BibTeXRow);

    [RelayCommand(CanExecute = nameof(CanOpenExport))]
    private void OpenRis() => OpenExport(ExportPanelKind.Ris, RisRow);

    // Publication & CV Export... (Form1.JournalsExports.vb:19-27).
    [RelayCommand(CanExecute = nameof(CanOpenExport))]
    private void OpenPublication() => OpenExport(ExportPanelKind.Publication, PublicationRow);

    private bool CanOpenExport() => !_restored && !_services.Busy.IsLibraryBusy;

    private void OpenExport(ExportPanelKind kind, ImportExportRow row)
    {
        if (!CanOpenExport())
        {
            return;
        }

        _exportOpenedBy = row;
        ExportPanel = new ExportPanelViewModel(_services, kind, CloseExportPanel);
    }

    // The panel's Close or Cancel, a finished BibTeX or RIS export, or the
    // page hidden: the list of commands again.
    private void CloseExportPanel()
    {
        if (ExportPanel is null)
        {
            return;
        }

        ImportExportRow? openedBy = _exportOpenedBy;
        _exportOpenedBy = null;
        ExportPanel = null;
        if (openedBy is not null)
        {
            ExportPanelClosed?.Invoke(this, openedBy);
        }
    }

    // The exports' half of ReadLibrary: what each may do now, and why not.
    private void ReadExports(bool busy)
    {
        string whyOff = _restored ? HandOver.CouldNotRestartText : busy ? LibrarySaveReport.SavingText : string.Empty;
        ExcelRow.WhyOff = whyOff.Length > 0 ? whyOff : _hasManuscripts ? string.Empty : ExportWords.NothingToExport;
        BibTeXRow.WhyOff = whyOff;
        RisRow.WhyOff = whyOff;
        PublicationRow.WhyOff = whyOff;
        ExcelCommand.NotifyCanExecuteChanged();
        OpenBibTeXCommand.NotifyCanExecuteChanged();
        OpenRisCommand.NotifyCanExecuteChanged();
        OpenPublicationCommand.NotifyCanExecuteChanged();
    }

    // The system's save picker: the path, or null when none was chosen or
    // the picker could not open, which says why.
    private async Task<string?> ChooseExportFileAsync(ExportPicker picker, string couldNot)
    {
        try
        {
            string? path = await _services.Interactions.Dialogs.ChooseExportFileAsync(picker);
            return string.IsNullOrWhiteSpace(path) ? null : path;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _services.Interactions.Notice(ExportWords.With(couldNot, ex.Message));
            return null;
        }
    }
}
