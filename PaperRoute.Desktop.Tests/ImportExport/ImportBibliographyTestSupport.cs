using Avalonia.Controls;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.ImportExport;

// The system's open picker of Import BibTeX / RIS..., answered as a test
// says (#434, build 19, IMPORTBIB): the path chosen (null: Cancel); how
// often it was asked for; and what happens while it is open.
internal sealed class BibliographyDialogs : IWindowDialogs
{
    public string? Chosen { get; set; }

    public int Asked { get; private set; }

    public Action? WhileOpen { get; set; }

    public Task<string?> ChooseBibliographyFileAsync()
    {
        Asked++;
        WhileOpen?.Invoke();
        return Task.FromResult(Chosen);
    }
}

// The Import & Export page over a library in memory, as the shell makes it
// (from the standard catalog's row, through a navigator, after the Board),
// with the picker answered by the test, the file's text the test's own, and
// an interface thread for the panel's run.
internal sealed class ImportBibliographyHarness
{
    public ImportBibliographyHarness(MemorySession session, string? chosen = "refs.bib", string content = ImportSamples.Bib)
    {
        Session = session;
        Dialogs = new BibliographyDialogs { Chosen = chosen };
        Log = new DialogLog(Dialogs);
        Navigator = new Navigator(PageCatalog.Standard, session, Log, Dispatcher, new ManualDebouncer());
        Assert.IsTrue(Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult(), "The Board did not show.");
        Assert.IsTrue(Navigator.GoAsync(new PageRequest(PageKey.ImportExport)).GetAwaiter().GetResult(), "Import & Export did not show.");
        Page = Navigator.CurrentPage as ImportExportViewModel
            ?? throw new AssertFailedException($"The catalog made {Navigator.CurrentPage?.GetType().Name}, not the Import & Export page.");
        Page.BibliographyReader = _ => content;
    }

    public MemorySession Session { get; }

    public BibliographyDialogs Dialogs { get; }

    public DialogLog Log { get; }

    public QueuedUiDispatcher Dispatcher { get; } = new();

    public Navigator Navigator { get; }

    public ImportExportViewModel Page { get; }

    public InterfaceThread Ui { get; } = new();

    public StageViewModel Panel => Page.Stage.Panel ?? throw new AssertFailedException("The import's panel is not open: " + Page.ImportBibliographyRow.WhyOff);

    public void Press(System.Windows.Input.ICommand command) => Ui.Do(() => command.Execute(null));

    public void WaitFor(Func<bool> state, string what) => Assert.IsTrue(Ui.RunUntil(state, StageMachineTests.Limit), what);

    // The command pressed, a file chosen, and its records read.
    public StageViewModel OpenToReview()
    {
        Press(Page.ImportBibliographyCommand);
        StageViewModel panel = Panel;
        WaitFor(() => panel.Step == StageStep.Review, "The file's read did not reach its review: " + panel.StatusLine);
        return panel;
    }

    public static MemorySession Library(bool writable = true) =>
        new MemorySession(ImportSamples.Library(), Papers.Today, authorLibrary: ImportSamples.Authors()) { SaveAnswer = SaveOutcome.Saved(null), Kind = LibraryKind.Own }.Writable(writable);
}

// The page with the import's review open, as the surface catalog makes it:
// the example library, a BibTeX file of three records read, one of them a
// title the example holds.
internal static class ImportBibliographySurfaces
{
    public static Control Review(ILibrarySession? session)
    {
        ILibrarySession library = session ?? throw new InvalidOperationException("The import's review needs a library.");
        ImportExportViewModel page = ImportExportSurfaces.Model(library);
        string held = library.Manuscripts.Select(record => record.Title).FirstOrDefault(title => !string.IsNullOrWhiteSpace(title) && !title.Contains('{') && !title.Contains('}')) ?? ImportSamples.HeldTitle;
        string content = ImportSamples.Bib.Replace("Another Name for It", held, StringComparison.Ordinal);
        var source = new BibliographyImportSource("references.bib", _ => content);
        var adapter = new ViewModels.Stage.Adapters.ImportReviewStage(library, source, new ViewModels.Stage.Doors.LibraryImportDoor(library));
        if (!page.Stage.Open(adapter, page.ImportBibliographyRow.AutomationId))
        {
            throw new InvalidOperationException("The import's panel did not open.");
        }

        StageViewModel panel = page.Stage.Panel!;
        panel.RunCommand.Execute(null);
        if (!BoardWindow.WaitFor(() => panel is { Step: StageStep.Review, HasRows: true }, StageMachineTests.Limit))
        {
            throw new InvalidOperationException("The catalog's import did not reach its review: " + panel.StatusLine);
        }

        return new Desktop.ImportExport.ImportExportView { DataContext = page };
    }
}
