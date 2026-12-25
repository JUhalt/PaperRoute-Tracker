using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.ImportExport;

// Import BibTeX / RIS... (#434, build 19, IMPORTBIB; target map row 40):
// 1.0.x's command (Form1.Bibliography.vb:10-34). The system's open picker
// comes first, as it did; with a file chosen, the page's one Stage panel
// opens in place of the list of commands and reads the file at once, so the
// person arrives at the review of its records (ImportReviewStage over
// BibliographyImportSource), and the list comes back when the panel closes.
// The welcome's "BibTeX or RIS" chip runs the same command
// (BoardViewModel.ImportBibliography).
//
// It adds manuscripts, so it follows the read-only rule (LibraryWrites): off,
// saying why, in a library that cannot be saved and while library work runs,
// and asked again once the picker has closed.
public sealed partial class ImportExportViewModel
{
    // 1.0.x's row (Form1.Shell.vb:1980).
    public const string ImportBibliographyText = "Import BibTeX / RIS...";
    public const string ImportBibliographyDescription = "Records from a reference manager. You review each record first; likely duplicates start unchecked.";

    // The page's one panel holds a run or a review that waits (StageSlot.Open),
    // which 1.0.x's window, open over the others, could not.
    public static string StillOpen(string title) => title + " is still open on this page. Finish it or close it before you choose another file.";

    private ImportExportRow? _importBibliographyRow;

    public ImportExportRow ImportBibliographyRow =>
        _importBibliographyRow ??= new ImportExportRow(ImportBibliographyText, ImportBibliographyDescription, "ImportExport.ImportBibliography", ImportBibliographyCommand);

    // How the chosen file's text is read: the file itself, unless a test
    // gives its own (BibliographyImportSource).
    public Func<string, string>? BibliographyReader { get; set; }

    [RelayCommand(CanExecute = nameof(CanImportBibliography))]
    private async Task ImportBibliographyAsync()
    {
        if (!CanImportBibliography())
        {
            return;
        }

        // The welcome's chip leads here while a review still waits: that one
        // shows, and no file is asked for that the page could not take.
        if (Stage.Panel is { } waiting && waiting.Step != StageStep.Input)
        {
            _services.Interactions.Notice(StillOpen(waiting.Texts.Title));
            return;
        }

        string? path = await _services.Interactions.Dialogs.ChooseBibliographyFileAsync();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        // Library work may have begun while the picker was open.
        if (WhyNoImportBibliography() is { Length: > 0 } why)
        {
            _services.Interactions.Notice(why);
            return;
        }

        var adapter = new ImportReviewStage(_services.Session, new BibliographyImportSource(path, BibliographyReader), new LibraryImportDoor(_services.Session));
        if (!Stage.Open(adapter, ImportBibliographyRow.AutomationId))
        {
            // Another panel began while the picker was open.
            _services.Interactions.Notice(StillOpen(Stage.Panel?.Texts.Title ?? adapter.Texts.Title));
            return;
        }

        if (adapter.RunsOnOpen)
        {
            // No input of its own: the file is read as the panel opens.
            Stage.Panel?.RunCommand.Execute(null);
        }
    }

    private bool CanImportBibliography() => WhyNoImportBibliography().Length == 0;

    private string WhyNoImportBibliography() =>
        _restored ? HandOver.CouldNotRestartText : LibraryWrites.WhyNotNow(_services);

    private void ReadImportBibliography()
    {
        ImportBibliographyRow.WhyOff = WhyNoImportBibliography();
        ImportBibliographyCommand.NotifyCanExecuteChanged();
    }
}
