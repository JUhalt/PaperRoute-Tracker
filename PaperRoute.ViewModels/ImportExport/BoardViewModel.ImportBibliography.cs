using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Board;

// The welcome's "BibTeX or RIS" chip (#434, build 19, IMPORTBIB;
// Form1.Welcome.vb:126): 1.0.x's chip started Import BibTeX / RIS at once.
// Here the import lives on the Import & Export page, so the chip opens that
// page and runs its command there: the open picker, then the review in the
// page. Where the import may not run (a library that cannot be saved, or
// library work running), the page shows, and its row says why.
public sealed partial class BoardViewModel
{
    [RelayCommand]
    private async Task ImportBibliographyAsync()
    {
        if (Navigator is not { } navigator || !await navigator.GoAsync(PageRequest.ForPage(PageKey.ImportExport)))
        {
            return;
        }

        if (navigator.CurrentPage is ImportExportViewModel page && page.ImportBibliographyCommand.CanExecute(null))
        {
            await page.ImportBibliographyCommand.ExecuteAsync(null);
        }
    }
}
