using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Board;

// The welcome's "Spreadsheet" chip (#434, build 19, IMPORTSHEET;
// Form1.Welcome.vb:127): 1.0.x's chip started Import Spreadsheet at once.
// Here the import lives on the Import & Export page, so the chip opens that
// page and runs its command there: the open picker, then the mapping or the
// review in the page. Where the import may not run (a library that cannot be
// saved, or library work running), the page shows, and its row says why.
public sealed partial class BoardViewModel
{
    [RelayCommand]
    private async Task ImportSpreadsheetAsync()
    {
        if (Navigator is not { } navigator || !await navigator.GoAsync(PageRequest.ForPage(PageKey.ImportExport)))
        {
            return;
        }

        if (navigator.CurrentPage is ImportExportViewModel page && page.ImportSpreadsheetCommand.CanExecute(null))
        {
            await page.ImportSpreadsheetCommand.ExecuteAsync(null);
        }
    }
}
