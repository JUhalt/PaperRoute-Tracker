using Avalonia.Controls;
using ClosedXML.Excel;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.ImportExport;

// Made-up workbooks in a folder of the test's own in the temporary folder
// (#434, build 19, IMPORTSHEET), one for each way Import Spreadsheet reads:
// PaperRoute's template, written by the core and filled in here; the legacy
// tracker's columns; and a workbook of a person's own headings. Each holds
// "Held Already", which the tests' library holds too.
internal sealed class SpreadsheetFolder : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "PaperRoute-TrialImportSheet-" + Guid.NewGuid().ToString("N"));

    public SpreadsheetFolder() => Directory.CreateDirectory(Path);

    public string File(string name) => System.IO.Path.Combine(Path, name);

    // Get Import Template's own workbook, with three manuscripts, two
    // submissions, a decision and a letter; and a row with an unknown stage,
    // which is a warning.
    public string Template(string held = ImportSamples.HeldTitle)
    {
        string path = File("template.xlsx");
        new StandardTemplateGenerator().Generate(path);
        using var workbook = new XLWorkbook(path);
        Fill(workbook.Worksheet("Manuscripts"), ["ManuscriptID", "Title", "CurrentStage", "Location", "TargetJournal", "StageEnteredDate"],
            ["M1", "A Sheet Finding", "Revision", "Pipeline", "Journal of Tests", new DateTime(2026, 2, 1)],
            ["M2", held, "Draft", "Pipeline", "", new DateTime(2026, 1, 5)],
            ["M3", "A Sheet Draft", "Draft", "Pipeline", "", new DateTime(2026, 1, 6)],
            ["M4", "A Row That Is Not Read", "Someday", "Pipeline", "", new DateTime(2026, 1, 7)]);
        Fill(workbook.Worksheet("Submissions"), ["SubmissionID", "ManuscriptID", "Journal", "SubmittedDate", "ManuscriptNumber"],
            ["S1", "M1", "Journal of Tests", new DateTime(2026, 1, 10), "JT-7"],
            ["S2", "M2", "Old Journal", new DateTime(2025, 6, 1), ""]);
        Fill(workbook.Worksheet("Decisions"), ["DecisionID", "SubmissionID", "DecisionDate", "Decision", "RevisionDeadline"],
            ["D1", "S1", new DateTime(2026, 2, 1), "MajorRevision", new DateTime(2026, 5, 1)]);
        Fill(workbook.Worksheet("Correspondence"), ["CorrespondenceID", "SubmissionID", "Date", "Type", "Title"],
            ["C1", "S1", new DateTime(2026, 2, 1), "DecisionLetter", "The editor's letter"]);
        workbook.Save();
        return path;
    }

    // The legacy tracker: a row for each submission, two of one manuscript.
    public string Legacy()
    {
        using var workbook = new XLWorkbook();
        Fill(workbook.AddWorksheet("Submission Sheet"), ["Submission", "Submitted", "Title", "Journal", "Response", "Status"],
            ["1", new DateTime(2025, 1, 10), "An Old Tracker Paper", "First Journal", new DateTime(2025, 3, 1), "R"],
            ["2", new DateTime(2025, 4, 2), "An Old Tracker Paper", "Second Journal", "", "IP"],
            ["1", new DateTime(2024, 5, 5), ImportSamples.HeldTitle, "Old Journal", new DateTime(2024, 8, 1), "P"]);
        string path = File("legacy.xlsx");
        workbook.SaveAs(path);
        return path;
    }

    // A person's own sheet: a title line first, the headings in row 3, and a
    // second worksheet with other headings in row 1.
    public string Own(string name = "own.xlsx")
    {
        using var workbook = new XLWorkbook();
        IXLWorksheet notes = workbook.AddWorksheet("Notes");
        notes.Cell(1, 1).Value = "Topic";
        notes.Cell(1, 2).Value = "Remark";
        notes.Cell(2, 1).Value = "Grants";
        IXLWorksheet papers = workbook.AddWorksheet("Papers");
        papers.Cell(1, 1).Value = "Everything I am working on";
        Fill(papers, ["Paper", "Authors", "Status", "Submitted to", "Sent", "Outcome", "Outcome date", "Keywords"], 3,
            ["A Mapped Paper", "Smith and Doe", "Under review", "Journal of Maps", new DateTime(2026, 1, 20), "", "", "maps"],
            [ImportSamples.HeldTitle, "Roe", "Draft", "", "", "", "", "old"],
            ["A Rejected Paper", "Poe", "Draft", "Journal of No", new DateTime(2025, 9, 1), "Rejected", new DateTime(2025, 12, 1), "none"]);
        string path = File(name);
        workbook.SaveAs(path);
        return path;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // Left for the system's temporary-file clean-up.
        }
        catch (UnauthorizedAccessException)
        {
            // Left for the system's temporary-file clean-up.
        }
    }

    private static void Fill(IXLWorksheet sheet, string[] headings, params object[][] rows) => Fill(sheet, headings, 1, rows);

    // The rows under their headings: the sheet's own, as the template has
    // them (with a * where required), or written here.
    private static void Fill(IXLWorksheet sheet, string[] headings, int headerRow, params object[][] rows)
    {
        int[] columns = [.. headings.Select((heading, index) =>
        {
            IXLCell? own = sheet.Row(headerRow).CellsUsed().FirstOrDefault(cell => cell.GetString().TrimEnd('*') == heading);
            if (own is null)
            {
                sheet.Cell(headerRow, index + 1).Value = heading;
            }

            return own?.Address.ColumnNumber ?? index + 1;
        })];
        for (int row = 0; row < rows.Length; row++)
        {
            for (int column = 0; column < headings.Length; column++)
            {
                sheet.Cell(headerRow + 1 + row, columns[column]).Value = rows[row][column] is DateTime date ? date : (string)rows[row][column];
            }
        }
    }
}

// The system's open picker of Import Spreadsheet..., answered as a test says.
internal sealed class SpreadsheetDialogs : IWindowDialogs
{
    public string? Chosen { get; set; }

    public int Asked { get; private set; }

    public Action? WhileOpen { get; set; }

    public Task<string?> ChooseSpreadsheetFileAsync()
    {
        Asked++;
        WhileOpen?.Invoke();
        return Task.FromResult(Chosen);
    }
}

// The Import & Export page over a library in memory, as the shell makes it,
// with the picker answered by the test and an interface thread for the
// panel's runs.
internal sealed class ImportSpreadsheetHarness
{
    public ImportSpreadsheetHarness(MemorySession session, string? chosen)
    {
        Session = session;
        Dialogs = new SpreadsheetDialogs { Chosen = chosen };
        Log = new DialogLog(Dialogs);
        Navigator = new Navigator(PageCatalog.Standard, session, Log, Dispatcher, new ManualDebouncer());
        Assert.IsTrue(Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult(), "The Board did not show.");
        Assert.IsTrue(Navigator.GoAsync(new PageRequest(PageKey.ImportExport)).GetAwaiter().GetResult(), "Import & Export did not show.");
        Page = Navigator.CurrentPage as ImportExportViewModel
            ?? throw new AssertFailedException($"The catalog made {Navigator.CurrentPage?.GetType().Name}, not the Import & Export page.");
    }

    public MemorySession Session { get; }

    public SpreadsheetDialogs Dialogs { get; }

    public DialogLog Log { get; }

    public QueuedUiDispatcher Dispatcher { get; } = new();

    public Navigator Navigator { get; }

    public ImportExportViewModel Page { get; }

    public InterfaceThread Ui { get; } = new();

    public StageViewModel Panel => Page.Stage.Panel ?? throw new AssertFailedException("The import's panel is not open: " + Page.ImportSpreadsheetRow.WhyOff);

    public SpreadsheetMapping Mapping => (SpreadsheetMapping)Panel.Adapter.InputPart!;

    public ImportReviewPart Part => (ImportReviewPart)Panel.Review!.ExtraPart!;

    public void Press(System.Windows.Input.ICommand command) => Ui.Do(() => command.Execute(null));

    public void WaitFor(Func<bool> state, string what) => Assert.IsTrue(Ui.RunUntil(state, StageMachineTests.Limit), what);

    // The command pressed, a file chosen, and the workbook read.
    public StageViewModel Open()
    {
        Press(Page.ImportSpreadsheetCommand);
        StageViewModel panel = Panel;
        WaitFor(() => panel.Step != StageStep.Running, "The workbook's read did not end.");
        return panel;
    }

    public StageViewModel OpenToMapping()
    {
        StageViewModel panel = Open();
        Assert.AreEqual(StageStep.Input, panel.Step, panel.StatusLine);
        Assert.IsTrue(Mapping.IsShown, "The columns are not asked for: " + panel.StatusLine);
        return panel;
    }

    // A choice made on the interface thread, and the read it starts waited for.
    public void Choose(Action choice)
    {
        Ui.Do(choice);
        WaitFor(() => !Mapping.IsReading, "The columns' read did not end.");
    }

    // The tests' own sheet, its headings in row 3 of Papers.
    public StageViewModel OpenToPapers()
    {
        StageViewModel panel = OpenToMapping();
        Choose(() => Mapping.Worksheet = "Papers");
        Choose(() => Mapping.HeaderRow = 3);
        return panel;
    }

    public void RunToReview()
    {
        Press(Panel.RunCommand);
        WaitFor(() => Panel.Step == StageStep.Review, "The import did not reach its review: " + Panel.StatusLine);
    }

    public string Apply()
    {
        StageViewModel panel = Panel;
        Press(panel.ApplyCommand);
        WaitFor(() => !Page.Stage.IsOpen, "The import did not close its panel: " + panel.StatusLine);
        return Log.Last;
    }

    public string Applied()
    {
        StageViewModel panel = Panel;
        Press(panel.ApplyCommand);
        WaitFor(() => panel.Step == StageStep.Review && !panel.IsInputBlocked && panel.StatusLine.Length > 0, "The import said nothing.");
        return panel.StatusLine;
    }

    public UseRow Row(string title) => Panel.Review!.Rows.Single(row => row.Text.EndsWith(title, StringComparison.Ordinal));
}

// The page with Import Spreadsheet open, as the surface catalog makes it: at
// the mapping of a workbook's columns, and in the review of a template that
// holds a title the example holds and a row with a warning.
internal static class ImportSpreadsheetSurfaces
{
    public static Control Mapping(ILibrarySession? session)
    {
        using var folder = new SpreadsheetFolder();
        (ImportExportViewModel page, StageViewModel panel) = Opened(session, folder.Own());
        var mapping = (SpreadsheetMapping)panel.Adapter.InputPart!;
        mapping.Worksheet = "Papers";
        Settled(() => !mapping.IsReading, panel);
        mapping.HeaderRow = 3;
        Settled(() => mapping is { IsReading: false, Columns.Count: 8 }, panel);
        return new Desktop.ImportExport.ImportExportView { DataContext = page };
    }

    public static Control Review(ILibrarySession? session)
    {
        using var folder = new SpreadsheetFolder();
        string held = session?.Manuscripts.Select(record => record.Title).FirstOrDefault(title => !string.IsNullOrWhiteSpace(title)) ?? ImportSamples.HeldTitle;
        (ImportExportViewModel page, StageViewModel panel) = Opened(session, folder.Template(held));
        Settled(() => panel is { Step: StageStep.Review, HasRows: true }, panel);
        return new Desktop.ImportExport.ImportExportView { DataContext = page };
    }

    private static (ImportExportViewModel Page, StageViewModel Panel) Opened(ILibrarySession? session, string path)
    {
        ImportExportViewModel page = ImportExportSurfaces.Model(session ?? throw new InvalidOperationException("The import needs a library."));
        if (!page.OpenSpreadsheet(path) || page.Stage.Panel is not { } panel)
        {
            throw new InvalidOperationException("The import's panel did not open.");
        }

        Settled(() => panel.Step is StageStep.Input or StageStep.Review, panel);
        return (page, panel);
    }

    private static void Settled(Func<bool> state, StageViewModel panel)
    {
        if (!BoardWindow.WaitFor(state, StageMachineTests.Limit))
        {
            throw new InvalidOperationException("The catalog's spreadsheet import did not get there: " + panel.StatusLine);
        }
    }
}
