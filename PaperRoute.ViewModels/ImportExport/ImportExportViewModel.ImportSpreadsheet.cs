using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.ImportExport;

// Import Spreadsheet... (#434, build 19, IMPORTSHEET; target map row 42):
// 1.0.x's command (Form1.vb, ImportExcelHistory). The system's open picker
// comes first, as it did; with a workbook chosen, the page's one Stage panel
// opens in place of the list of commands and reads it at once. A PaperRoute
// template and a legacy tracker lead to the review of their manuscripts; any
// other workbook to the mapping of its columns, and then to the review
// (ImportReviewStage over SpreadsheetImportSource). The welcome's
// "Spreadsheet" chip runs the same command (BoardViewModel.ImportSpreadsheet).
//
// It adds manuscripts, so it follows the read-only rule as Import BibTeX /
// RIS does (LibraryWrites): off, saying why, and asked again once the picker
// has closed.
public sealed partial class ImportExportViewModel
{
    // 1.0.x's row (Form1.Shell.vb:1979).
    public const string ImportSpreadsheetText = "Import Spreadsheet...";
    public const string ImportSpreadsheetDescription = "A PaperRoute template, a legacy tracker, or any workbook through column mapping. You see a preview, including likely duplicates, before anything is added.";

    private ImportExportRow? _importSpreadsheetRow;

    public ImportExportRow ImportSpreadsheetRow =>
        _importSpreadsheetRow ??= new ImportExportRow(ImportSpreadsheetText, ImportSpreadsheetDescription, "ImportExport.ImportSpreadsheet", ImportSpreadsheetCommand);

    [RelayCommand(CanExecute = nameof(CanImportSpreadsheet))]
    private async Task ImportSpreadsheetAsync()
    {
        if (!CanImportSpreadsheet())
        {
            return;
        }

        // The welcome's chip leads here while another panel's review still
        // waits: that one shows, and no file is asked for that the page could
        // not take.
        if (Stage.Panel is { } waiting && waiting.Step != StageStep.Input)
        {
            _services.Interactions.Notice(StillOpen(waiting.Texts.Title));
            return;
        }

        string? path = await _services.Interactions.Dialogs.ChooseSpreadsheetFileAsync();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        // Library work may have begun while the picker was open.
        if (WhyNoImportSpreadsheet() is { Length: > 0 } why)
        {
            _services.Interactions.Notice(why);
            return;
        }

        if (!OpenSpreadsheet(path))
        {
            // Another panel began while the picker was open.
            _services.Interactions.Notice(StillOpen(Stage.Panel?.Texts.Title ?? SpreadsheetImportSource.Title));
        }
    }

    // The panel for the workbook at path, which is read as it opens; false
    // when another panel holds the page.
    public bool OpenSpreadsheet(string path)
    {
        var source = new SpreadsheetImportSource(path);
        var adapter = new ImportReviewStage(_services.Session, source, new LibraryImportDoor(_services.Session));
        if (!Stage.Open(adapter, ImportSpreadsheetRow.AutomationId) || Stage.Panel is not { } panel)
        {
            return false;
        }

        source.Attach(panel);
        panel.RunCommand.Execute(null);
        return true;
    }

    private bool CanImportSpreadsheet() => WhyNoImportSpreadsheet().Length == 0;

    private string WhyNoImportSpreadsheet() =>
        _restored ? HandOver.CouldNotRestartText : LibraryWrites.WhyNotNow(_services);

    private void ReadImportSpreadsheet()
    {
        ImportSpreadsheetRow.WhyOff = WhyNoImportSpreadsheet();
        ImportSpreadsheetCommand.NotifyCanExecuteChanged();

        // A mapping waits while library work runs, saying so, and goes on after it.
        if (Stage.Panel?.Adapter is ImportReviewStage import)
        {
            import.CheckAgain();
        }
    }
}
