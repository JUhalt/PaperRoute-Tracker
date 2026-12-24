using System.Text;
using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Platform;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ImportExport;

// The exports of the Import & Export page (#434, build 19, EXPORT) as
// today's Publication & CV Export (PublicationExportForm.vb), BibTeX and RIS
// export (BibliographyExportSelectionForm.vb, Form1.Bibliography.vb:272-359),
// Export Library to Excel and Get Import Template (Form1.vb:3947-4109) run
// them, over a library in memory (ExportLibrary) with the save picker
// answered by the test (ExportDialogs). Each file is written into the test's
// own temporary folder and compared with what the core's services make.
[TestClass]
public sealed class ExportPanelModelTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialExport-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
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

    // The five commands are built, on, with today's words; the page's other
    // later commands are the imports and the Stage openers.
    [TestMethod]
    public void TheExportCommandsAreBuiltAndOn()
    {
        using MemorySession session = ExportLibrary.Session();
        ImportExportViewModel page = new ExportHarness(session).Page;

        ImportExportRow[] rows = [page.TemplateRow, page.ExcelRow, page.BibTeXRow, page.RisRow, page.PublicationRow];
        CollectionAssert.AreEqual(
            new[] { "Get Import Template...", "Export Library to Excel...", "Export Library as BibTeX...", "Export Library as RIS...", "Publication & CV Export..." },
            rows.Select(row => row.Text).ToArray());
        foreach (ImportExportRow row in rows)
        {
            Assert.IsTrue(row.IsBuilt && row.Command.CanExecute(null) && row.WhyOff.Length == 0, $"{row.Text} is not on.");
            Assert.IsTrue(page.Sections.SelectMany(section => section.Rows).Contains(row), $"{row.Text} is not on the page.");
        }

        CollectionAssert.AreEqual(
            new[] { "Import Spreadsheet...", "Import BibTeX / RIS...", "ORCID Works...", "Check for Publications..." },
            page.Sections.SelectMany(section => section.Rows).Where(row => !row.IsBuilt).Select(row => row.Text).ToArray());
    }

    // Publication & CV Export opens on the page in place of its commands,
    // with today's heading, choices in today's order and defaults (Published
    // only, CV section, Plain text, not grouped), the scope's records all
    // checked in the core's order with today's words, and the core's export
    // of them as its preview.
    [TestMethod]
    public void PublicationExportOpensWithTodaysDefaults()
    {
        using MemorySession session = ExportLibrary.Session();
        var harness = new ExportHarness(session);
        ExportPanelViewModel panel = harness.Open(ExportPanelKind.Publication);

        Assert.IsTrue(harness.Page.IsExportPanelOpen && !harness.Page.AreCommandsShown, "The panel does not replace the commands.");
        Assert.AreEqual("Publication & CV Export", panel.Heading);
        CollectionAssert.AreEqual(new[] { "Published only", "Accepted / In Press / Published", "All manuscripts" }, panel.Scopes.Select(choice => choice.Text).ToArray());
        CollectionAssert.AreEqual(new[] { "CV section", "Publication list" }, panel.Styles.Select(choice => choice.Text).ToArray());
        CollectionAssert.AreEqual(new[] { "Plain text", "Markdown", "HTML" }, panel.Formats.Select(choice => choice.Text).ToArray());
        Assert.AreEqual((PublicationExportScope.PublishedOnly, PublicationExportStyle.CvSection, PublicationExportFormat.PlainText, false),
            (panel.SelectedScope.Value, panel.SelectedStyle.Value, panel.SelectedFormat.Value, panel.GroupByType));
        CollectionAssert.AreEqual(new[] { "2025 \u2014 Alpha Results  [Published]", "2019 \u2014 Zeta Earlier Work  [Published]" }, panel.Items.Select(item => item.Text).ToArray());
        Assert.IsTrue(panel.Items.All(item => item.IsChecked), "A record of the scope starts unchecked.");
        Assert.AreEqual(Core(session, panel.Items.Select(item => item.Record), PublicationExportFormat.PlainText, PublicationExportStyle.CvSection, false), panel.Preview);
        StringAssert.StartsWith(panel.Preview, "PUBLICATIONS");
        Assert.AreEqual(("Save Export...", "Close"), (panel.ExportText, panel.CloseText));
    }

    // Each scope lists the core's records, all checked anew; each style,
    // format and grouping gives the core's own export of the checked records.
    [TestMethod]
    public void EachScopeStyleFormatAndGroupingIsTheCoresExport()
    {
        using MemorySession session = ExportLibrary.Session();
        ExportPanelViewModel panel = new ExportHarness(session).Open(ExportPanelKind.Publication);

        foreach (ExportChoice<PublicationExportScope> scope in panel.Scopes)
        {
            panel.SelectedScope = scope;
            CollectionAssert.AreEqual(PublicationExportService.SelectByScope(session.Manuscripts, scope.Value), panel.Items.Select(item => item.Record).ToList(), scope.Text);
            Assert.IsTrue(panel.Items.All(item => item.IsChecked), scope.Text + ": a record starts unchecked.");
            panel.Items[0].IsChecked = false;
            foreach (ExportChoice<PublicationExportStyle> style in panel.Styles)
            {
                foreach (ExportChoice<PublicationExportFormat> format in panel.Formats)
                {
                    foreach (bool grouped in new[] { false, true })
                    {
                        (panel.SelectedStyle, panel.SelectedFormat, panel.GroupByType) = (style, format, grouped);
                        Assert.AreEqual(
                            Core(session, panel.Items.Skip(1).Select(item => item.Record), format.Value, style.Value, grouped),
                            panel.Preview,
                            $"{scope.Text}, {style.Text}, {format.Text}, grouped {grouped}");
                    }
                }
            }
        }

        Assert.HasCount(6, panel.Items, "All manuscripts lists every record.");
        CollectionAssert.AreEqual(
            new[] { "2026 \u2014 Epsilon & <In Press>  [InPress]", "2025 \u2014 Alpha Results  [Published]", "2019 \u2014 Zeta Earlier Work  [Published]" },
            panel.Items.Take(3).Select(item => item.Text).ToArray());
        Assert.IsTrue(panel.Items.Any(item => item.Text == "n.d. \u2014 Gamma Draft  [Draft]"), "A record with no date says n.d.");
    }

    // Choosing records: a check rebuilds the preview once; Select All and
    // Select None once for the whole list (today's #232).
    [TestMethod]
    public void ChoosingRecordsRebuildsThePreviewOnce()
    {
        using MemorySession session = ExportLibrary.Session();
        ExportPanelViewModel panel = new ExportHarness(session).Open(ExportPanelKind.Publication);
        panel.SelectedScope = panel.Scopes[2];

        int before = panel.PreviewCount;
        panel.Items[1].IsChecked = false;
        Assert.AreEqual(before + 1, panel.PreviewCount);
        Assert.AreEqual(Core(session, panel.Checked(), PublicationExportFormat.PlainText, PublicationExportStyle.CvSection, false), panel.Preview);
        Assert.IsFalse(panel.Preview.Contains(panel.Items[1].Record.Title, StringComparison.Ordinal), "An unchecked record is in the preview.");

        panel.SelectNoneCommand.Execute(null);
        Assert.AreEqual(before + 2, panel.PreviewCount);
        Assert.IsTrue(panel.Items.All(item => !item.IsChecked));
        Assert.AreEqual("PUBLICATIONS", panel.Preview);

        panel.SelectAllCommand.Execute(null);
        Assert.AreEqual(before + 3, panel.PreviewCount);
        Assert.IsTrue(panel.Items.All(item => item.IsChecked));
    }

    // Save Export... in each format: today's picker (title, name, filter),
    // then the core's text written to the chosen file in UTF-8 without a
    // byte order mark, as File.WriteAllText wrote it, and today's line.
    [TestMethod]
    public async Task SaveExportWritesTheCoresTextInEachFormat()
    {
        using MemorySession session = ExportLibrary.Session();
        var harness = new ExportHarness(session);
        ExportPanelViewModel panel = harness.Open(ExportPanelKind.Publication);
        panel.SelectedScope = panel.Scopes[1];
        string before = ExportLibrary.Fingerprint(session);

        foreach ((ExportChoice<PublicationExportFormat> format, string extension, string type) in panel.Formats.Zip(new[] { ("txt", "Text file"), ("md", "Markdown file"), ("html", "HTML file") }, (format, more) => (format, more.Item1, more.Item2)))
        {
            panel.SelectedFormat = format;
            string path = Path.Combine(_root, "publications." + extension);
            harness.Dialogs.Chosen = path;
            await panel.ExportCommand.ExecuteAsync(null);

            ExportPicker asked = harness.Dialogs.Asked[^1];
            Assert.AreEqual(("Save Publication Export", "PaperRoute-Publications." + extension, extension, type, "*." + extension),
                (asked.Title, asked.SuggestedName, asked.Extension, asked.TypeName, asked.Pattern));
            CollectionAssert.AreEqual(new UTF8Encoding(false).GetBytes(Core(session, panel.Checked(), format.Value, PublicationExportStyle.CvSection, false)), File.ReadAllBytes(path), format.Text);
            Assert.AreEqual("Publication export saved successfully. " + path, harness.Log.Last);
        }

        Assert.IsTrue(harness.Page.IsExportPanelOpen, "Today's window stayed open after a save.");
        Assert.AreEqual(before, ExportLibrary.Fingerprint(session), "An export changed a record.");
        Assert.AreEqual(0, session.SavesAsked, "An export saved the library.");
    }

    // Nothing chosen is refused in today's words, before any picker, in every
    // style and format (today's CV and HTML exports of nothing still saved a
    // heading); so is Copy, and BibTeX and RIS's Export Selected.
    [TestMethod]
    public async Task AnEmptySelectionIsRefusedInTodaysWords()
    {
        using MemorySession session = ExportLibrary.Session();
        var harness = new ExportHarness(session, new ExportDialogs { Chosen = Path.Combine(_root, "never.txt") });
        ExportPanelViewModel panel = harness.Open(ExportPanelKind.Publication);
        string? copied = null;
        panel.PutOnClipboard = text =>
        {
            copied = text;
            return Task.CompletedTask;
        };
        panel.SelectNoneCommand.Execute(null);

        foreach (ExportChoice<PublicationExportFormat> format in panel.Formats)
        {
            panel.SelectedFormat = format;
            await panel.ExportCommand.ExecuteAsync(null);
            Assert.AreEqual("Select at least one manuscript first.", harness.Log.Last, format.Text);
            harness.Log.Notices.Clear();
            await panel.CopyCommand.ExecuteAsync(null);
            Assert.AreEqual("Select at least one manuscript first.", harness.Log.Last, format.Text);
        }

        panel.CloseCommand.Execute(null);
        foreach (ExportPanelKind kind in new[] { ExportPanelKind.BibTeX, ExportPanelKind.Ris })
        {
            ExportPanelViewModel choice = harness.Open(kind);
            choice.SelectNoneCommand.Execute(null);
            await choice.ExportCommand.ExecuteAsync(null);
            Assert.AreEqual("Select at least one manuscript to export.", harness.Log.Last);
            Assert.IsTrue(harness.Page.IsExportPanelOpen, "A refusal closed the panel.");
            choice.CloseCommand.Execute(null);
        }

        Assert.IsEmpty(harness.Dialogs.Asked, "A picker opened for nothing.");
        Assert.IsNull(copied, "Nothing was copied.");
        Assert.IsEmpty(Directory.GetFileSystemEntries(_root));
    }

    // A file that cannot be written says so in today's words with the
    // reason, and leaves the place chosen as it was: a folder in the way
    // stays a folder, a folder that is not there is not made, and no part of
    // the export is left beside it.
    [TestMethod]
    public async Task AFailedSaveSaysSoAndChangesNothing()
    {
        using MemorySession session = ExportLibrary.Session();
        var harness = new ExportHarness(session);
        ExportPanelViewModel panel = harness.Open(ExportPanelKind.Publication);
        string inTheWay = Path.Combine(_root, "taken.txt");
        Directory.CreateDirectory(inTheWay);
        File.WriteAllText(Path.Combine(inTheWay, "kept.txt"), "kept");

        harness.Dialogs.Chosen = inTheWay;
        await panel.ExportCommand.ExecuteAsync(null);
        StringAssert.StartsWith(harness.Log.Last, "PaperRoute could not save the publication export. ");
        Assert.IsTrue(Directory.Exists(inTheWay) && File.ReadAllText(Path.Combine(inTheWay, "kept.txt")) == "kept", "The folder in the way changed.");

        string missing = Path.Combine(_root, "no such folder", "publications.txt");
        harness.Dialogs.Chosen = missing;
        await panel.ExportCommand.ExecuteAsync(null);
        StringAssert.StartsWith(harness.Log.Last, "PaperRoute could not save the publication export. ");
        Assert.IsFalse(Directory.Exists(Path.GetDirectoryName(missing)), "A missing folder was made.");

        panel.CloseCommand.Execute(null);
        ExportPanelViewModel bibTeX = harness.Open(ExportPanelKind.BibTeX);
        harness.Dialogs.Chosen = inTheWay;
        await bibTeX.ExportCommand.ExecuteAsync(null);
        StringAssert.StartsWith(harness.Log.Last, "PaperRoute could not export the bibliography. ");
        Assert.IsTrue(harness.Page.IsExportPanelOpen, "A failed export closed the panel; the choice is kept.");

        harness.Dialogs.Fails = new InvalidOperationException("The picker is not there.");
        await bibTeX.ExportCommand.ExecuteAsync(null);
        Assert.AreEqual("PaperRoute could not export the bibliography. The picker is not there.", harness.Log.Last);

        CollectionAssert.AreEquivalent(new[] { inTheWay }, Directory.GetFileSystemEntries(_root));
        CollectionAssert.AreEquivalent(new[] { Path.Combine(inTheWay, "kept.txt") }, Directory.GetFileSystemEntries(inTheWay));
        Assert.AreEqual(0, session.SavesAsked);
    }

    // A file that is already there, which the picker asked about: an export
    // that fails part way leaves it whole, as it was, with nothing of the
    // unfinished export beside it; an export that goes through replaces it
    // whole, a longer earlier file leaving nothing behind the new text.
    [TestMethod]
    public async Task AFileThatIsThereIsKeptWholeOrReplacedWhole()
    {
        using MemorySession session = ExportLibrary.Session();
        var harness = new ExportHarness(session);
        ExportPanelViewModel panel = harness.Open(ExportPanelKind.Publication);
        string path = Path.Combine(_root, "publications.txt");
        string earlier = "An earlier export. " + new string('x', 20000);
        File.WriteAllText(path, earlier);

        IOException fault = Assert.ThrowsExactly<IOException>(() => ExportFile.Write(path, partial =>
        {
            File.WriteAllText(partial, "half");
            throw new IOException("The disk is full.");
        }));
        Assert.AreEqual("The disk is full.", fault.Message);
        Assert.AreEqual(earlier, File.ReadAllText(path), "A failed export changed the file that was there.");
        CollectionAssert.AreEquivalent(new[] { path }, Directory.GetFileSystemEntries(_root), "A failed export left a file behind.");

        harness.Dialogs.Chosen = path;
        await panel.ExportCommand.ExecuteAsync(null);
        Assert.AreEqual("Publication export saved successfully. " + path, harness.Log.Last);
        Assert.IsTrue(panel.Preview.Length > 0 && panel.Preview.Length < earlier.Length, "The earlier file is not the longer one.");
        CollectionAssert.AreEqual(new UTF8Encoding(false).GetBytes(panel.Preview), File.ReadAllBytes(path));
        CollectionAssert.AreEquivalent(new[] { path }, Directory.GetFileSystemEntries(_root), "A finished export left a file behind.");

        string workbook = Path.Combine(_root, "library.xlsx");
        File.WriteAllText(workbook, earlier);
        harness.Dialogs.Chosen = workbook;
        await harness.Page.ExcelCommand.ExecuteAsync(null);
        Assert.AreEqual("Exporting the library to Excel...", harness.Log.Notices[^2], "The line said that the export was working.");
        StringAssert.StartsWith(harness.Log.Last, "Your PaperRoute library was exported successfully. 6 manuscripts. ");
        StringAssert.Contains(Workbooks.Read(workbook), "Alpha Results");
        CollectionAssert.AreEquivalent(new[] { path, workbook }, Directory.GetFileSystemEntries(_root));
        Assert.AreEqual(0, session.SavesAsked);
    }

    // A Cancel in the picker writes nothing and says nothing, and the panel
    // keeps the choice.
    [TestMethod]
    public async Task ACancelledPickerWritesNothing()
    {
        using MemorySession session = ExportLibrary.Session();
        var harness = new ExportHarness(session, new ExportDialogs { Chosen = null });
        foreach (ExportPanelKind kind in new[] { ExportPanelKind.Publication, ExportPanelKind.BibTeX })
        {
            ExportPanelViewModel panel = harness.Open(kind);
            panel.Items[0].IsChecked = false;
            await panel.ExportCommand.ExecuteAsync(null);
            Assert.AreSame(panel, harness.Page.ExportPanel, kind + ": the panel closed.");
            Assert.IsFalse(panel.Items[0].IsChecked, kind + ": the choice was lost.");
            panel.CloseCommand.Execute(null);
        }

        await harness.Page.ExcelCommand.ExecuteAsync(null);
        await harness.Page.TemplateCommand.ExecuteAsync(null);
        Assert.HasCount(4, harness.Dialogs.Asked);
        Assert.IsEmpty(harness.Log.Notices);
        Assert.IsEmpty(Directory.GetFileSystemEntries(_root));
    }

    // Copy to Clipboard puts the preview's text on the window's clipboard and,
    // as today, says nothing; a clipboard that refuses is said in today's words.
    [TestMethod]
    public async Task CopyPutsTheExportOnTheClipboard()
    {
        using MemorySession session = ExportLibrary.Session();
        var harness = new ExportHarness(session);
        ExportPanelViewModel panel = harness.Open(ExportPanelKind.Publication);
        panel.SelectedFormat = panel.Formats[1];
        string? copied = null;
        panel.PutOnClipboard = text =>
        {
            copied = text;
            return Task.CompletedTask;
        };

        await panel.CopyCommand.ExecuteAsync(null);
        Assert.AreEqual(panel.Preview, copied);
        Assert.AreEqual(Core(session, panel.Checked(), PublicationExportFormat.Markdown, PublicationExportStyle.CvSection, false), copied);
        Assert.IsEmpty(harness.Log.Notices);

        panel.PutOnClipboard = _ => throw new InvalidOperationException("The clipboard is busy.");
        await panel.CopyCommand.ExecuteAsync(null);
        Assert.AreEqual("PaperRoute could not copy the publication export to the clipboard. The clipboard is busy.", harness.Log.Last);
    }

    // Export Library as BibTeX... and as RIS...: today's heading, every record
    // by title with its shelf, all checked; Published Only checks the
    // Published shelf alone; Export Selected asks today's picker, writes the
    // core's file of the checked records, says today's line and closes the
    // panel, the keyboard going back to the command.
    [TestMethod]
    public async Task BibTeXAndRisWriteTheCoresFileOfTheChosenRecords()
    {
        using MemorySession session = ExportLibrary.Session();
        var harness = new ExportHarness(session);
        var closedBy = new List<ImportExportRow>();
        harness.Page.ExportPanelClosed += (_, row) => closedBy.Add(row);

        foreach ((ExportPanelKind kind, string name, string extension) in new[] { (ExportPanelKind.BibTeX, "BibTeX", "bib"), (ExportPanelKind.Ris, "RIS", "ris") })
        {
            ExportPanelViewModel panel = harness.Open(kind);
            Assert.AreEqual(("Export " + name, "Export Selected", "Cancel"), (panel.Heading, panel.ExportText, panel.CloseText));
            CollectionAssert.AreEqual(
                new[]
                {
                    "Alpha Results  [Published]", "beta Accepted  [Pipeline]", "Delta Filed  [File Drawer]", "Epsilon & <In Press>  [Pipeline]",
                    "Gamma Draft  [Pipeline]", "Zeta Earlier Work  [Published]",
                },
                panel.Items.Select(item => item.Text).ToArray());
            Assert.IsTrue(panel.Items.All(item => item.IsChecked));

            panel.SelectPublishedCommand.Execute(null);
            CollectionAssert.AreEqual(new[] { "Alpha Results", "Zeta Earlier Work" }, panel.Checked().Select(record => record.Title).ToArray());
            panel.Items.Single(item => item.Record.Title == "Zeta Earlier Work").IsChecked = false;

            string path = Path.Combine(_root, "library." + extension);
            harness.Dialogs.Chosen = path;
            await panel.ExportCommand.ExecuteAsync(null);

            ExportPicker asked = harness.Dialogs.Asked[^1];
            Assert.AreEqual(("Export " + name, null, extension, name, "*." + extension), (asked.Title, asked.SuggestedName, asked.Extension, asked.TypeName, asked.Pattern));
            List<Manuscript> chosen = [session.Manuscripts.Single(record => record.Title == "Alpha Results")];
            string expected = kind == ExportPanelKind.BibTeX ? BibTeXService.Export(chosen, session.AuthorLibrary!) : RisService.Export(chosen, session.AuthorLibrary!);
            CollectionAssert.AreEqual(new UTF8Encoding(false).GetBytes(expected), File.ReadAllBytes(path), name);
            Assert.AreEqual(name + " export complete. 1 manuscript exported.", harness.Log.Last);
            Assert.IsFalse(harness.Page.IsExportPanelOpen, "Today's export ended there.");
        }

        CollectionAssert.AreEqual(new[] { harness.Page.BibTeXRow, harness.Page.RisRow }, closedBy);
        Assert.AreEqual("RIS export complete. 3 manuscripts exported.", ExportWords.BibliographyExported("RIS", 3));
        Assert.AreEqual(0, session.SavesAsked);
    }

    // Export Library to Excel... and Get Import Template...: today's pickers,
    // then the core's workbooks at the place chosen, read back cell by cell
    // against the core's own, and today's lines.
    [TestMethod]
    public async Task TheWorkbookAndTheTemplateAreTheCoresOwn()
    {
        using MemorySession session = ExportLibrary.Session();
        var harness = new ExportHarness(session);
        string before = ExportLibrary.Fingerprint(session);

        string workbook = Path.Combine(_root, "library.xlsx");
        harness.Dialogs.Chosen = workbook;
        DateTime now = CoreClock.Now;
        await harness.Page.ExcelCommand.ExecuteAsync(null);
        ExportPicker asked = harness.Dialogs.Asked[^1];
        Assert.AreEqual(("Export PaperRoute Library", "xlsx", "Excel workbook", "*.xlsx"), (asked.Title, asked.Extension, asked.TypeName, asked.Pattern));
        CollectionAssert.Contains(new[] { ExportWords.ExcelName(now), ExportWords.ExcelName(CoreClock.Now) }, asked.SuggestedName);
        StringAssert.StartsWith(asked.SuggestedName, "PaperRoute_Export_");
        Assert.AreEqual(
            "Your PaperRoute library was exported successfully. 6 manuscripts. " + workbook + ". Note: The workbook contains correspondence metadata and file paths. It does not embed the actual document files.",
            harness.Log.Last);
        string reference = Path.Combine(_root, "reference", "library.xlsx");
        Directory.CreateDirectory(Path.GetDirectoryName(reference)!);
        new LibraryExcelExporter().Export(reference, session.Manuscripts);
        Assert.AreEqual(Workbooks.Read(reference), Workbooks.Read(workbook));

        string template = Path.Combine(_root, "template.xlsx");
        harness.Dialogs.Chosen = template;
        await harness.Page.TemplateCommand.ExecuteAsync(null);
        asked = harness.Dialogs.Asked[^1];
        Assert.AreEqual(("Save PaperRoute Import Template", "PaperRoute_Import_Template.xlsx", "xlsx"), (asked.Title, asked.SuggestedName, asked.Extension));
        Assert.AreEqual("The PaperRoute import template was created successfully. " + template, harness.Log.Last);
        string blank = Path.Combine(_root, "reference", "template.xlsx");
        new StandardTemplateGenerator().Generate(blank);
        Assert.AreEqual(Workbooks.Read(blank), Workbooks.Read(template));

        string inTheWay = Path.Combine(_root, "taken.xlsx");
        Directory.CreateDirectory(inTheWay);
        harness.Dialogs.Chosen = inTheWay;
        await harness.Page.ExcelCommand.ExecuteAsync(null);
        StringAssert.StartsWith(harness.Log.Last, "PaperRoute could not export the library. ");
        await harness.Page.TemplateCommand.ExecuteAsync(null);
        StringAssert.StartsWith(harness.Log.Last, "PaperRoute could not create the Excel template. ");
        Assert.IsEmpty(Directory.GetFileSystemEntries(inTheWay));
        CollectionAssert.AreEquivalent(new[] { workbook, template, inTheWay, Path.Combine(_root, "reference") }, Directory.GetFileSystemEntries(_root));
        Assert.AreEqual(before, ExportLibrary.Fingerprint(session), "An export changed a record.");
        Assert.AreEqual(0, session.SavesAsked);
    }

    // Export Library to Excel is off in a library with no manuscripts, in
    // today's words; the panels open on an empty list, as today's windows
    // did; the template reads no library and is on.
    [TestMethod]
    public void AnEmptyLibraryHasNothingToExportToExcel()
    {
        using var session = new MemorySession([], Papers.Today);
        ImportExportViewModel page = new ExportHarness(session).Page;

        Assert.AreEqual((false, "There are no manuscripts to export."), (page.ExcelCommand.CanExecute(null), page.ExcelRow.WhyOff));
        Assert.IsTrue(page.TemplateCommand.CanExecute(null) && page.OpenBibTeXCommand.CanExecute(null) && page.OpenPublicationCommand.CanExecute(null));
        page.OpenRisCommand.Execute(null);
        Assert.IsEmpty(page.ExportPanel!.Items);
    }

    // An export only reads the library: every library may export, a
    // read-only snapshot included, and nothing is saved.
    [TestMethod]
    public void EveryKindOfLibraryMayExport()
    {
        foreach (LibraryKind kind in new[] { LibraryKind.Own, LibraryKind.Example, LibraryKind.Snapshot })
        {
            using MemorySession session = ExportLibrary.Session(kind);
            ImportExportViewModel page = new ExportHarness(session).Page;
            ImportExportRow[] rows = [page.TemplateRow, page.ExcelRow, page.BibTeXRow, page.RisRow, page.PublicationRow];
            Assert.IsTrue(rows.All(row => row.Command.CanExecute(null) && row.WhyOff.Length == 0), kind + ": an export is off.");
        }
    }

    // While library work runs, the commands that read the library are off
    // with the busy line, and so is an open panel, which reads nothing until
    // the work ends and then reads the library again, keeping what the
    // person unchecked.
    [TestMethod]
    public void LibraryWorkHoldsTheExports()
    {
        using MemorySession session = ExportLibrary.Session();
        var harness = new ExportHarness(session);
        ImportExportViewModel page = harness.Page;
        ExportPanelViewModel panel = harness.Open(ExportPanelKind.Publication);
        panel.SelectedScope = panel.Scopes[2];
        panel.Items[0].IsChecked = false;
        Manuscript left = panel.Items[0].Record;
        int previews = panel.PreviewCount;

        session.SetWorking(true);
        Assert.AreEqual(LibrarySaveReport.SavingText, panel.WhyOff);
        Assert.IsFalse(panel.ExportCommand.CanExecute(null) || panel.CopyCommand.CanExecute(null) || panel.SelectAllCommand.CanExecute(null) || panel.SelectNoneCommand.CanExecute(null));
        Assert.IsTrue(panel.CloseCommand.CanExecute(null), "Close is held.");
        foreach (ImportExportRow row in new[] { page.ExcelRow, page.BibTeXRow, page.RisRow, page.PublicationRow })
        {
            Assert.AreEqual((false, LibrarySaveReport.SavingText), (row.Command.CanExecute(null), row.WhyOff), row.Text);
        }

        Assert.IsTrue(page.TemplateCommand.CanExecute(null), "The template reads no library.");
        Manuscript added = Papers.Paper("Aardvark Published", PaperStage.Published, ManuscriptLocation.Published);
        session.Library.Add(added);
        session.RaiseChanged();
        Assert.AreEqual(previews, panel.PreviewCount, "The panel read the library while work ran.");

        session.SetWorking(false);
        Assert.IsTrue(panel.IsIdle && panel.ExportCommand.CanExecute(null));
        Assert.IsTrue(panel.Items.Any(item => item.Record == added && item.IsChecked), "The new record is not offered.");
        Assert.IsFalse(panel.Items.Single(item => item.Record == left).IsChecked, "The person's unchecked record came back checked.");
        Assert.AreEqual(Core(session, panel.Checked(), PublicationExportFormat.PlainText, PublicationExportStyle.CvSection, false), panel.Preview);
        Assert.IsTrue(new[] { page.ExcelRow, page.BibTeXRow, page.RisRow, page.PublicationRow }.All(row => row.Command.CanExecute(null)));
    }

    // Close and Cancel bring the commands back, naming the command that
    // opened the panel; leaving the page closes the panel, once the next
    // page shows, so that the keyboard a record held goes to that page first
    // (ExportViewTests.ThePanelOpenedAgainStartsFromTodaysDefaults).
    [TestMethod]
    public async Task ThePanelClosesOnCloseAndWhenThePageIsLeft()
    {
        using MemorySession session = ExportLibrary.Session();
        var harness = new ExportHarness(session);
        var closedBy = new List<ImportExportRow>();
        harness.Page.ExportPanelClosed += (_, row) => closedBy.Add(row);

        harness.Open(ExportPanelKind.Publication).CloseCommand.Execute(null);
        Assert.IsTrue(harness.Page.AreCommandsShown);
        harness.Open(ExportPanelKind.Ris).CloseCommand.Execute(null);
        harness.Open(ExportPanelKind.BibTeX);
        Assert.IsTrue(await harness.Navigator.GoAsync(new PageRequest(PageKey.Board)));
        Assert.IsNotNull(harness.Page.ExportPanel, "The panel closed before the next page showed.");
        harness.Dispatcher.RunAll();
        Assert.IsNull(harness.Page.ExportPanel, "The panel stayed open on a page that was left.");
        CollectionAssert.AreEqual(new[] { harness.Page.PublicationRow, harness.Page.RisRow, harness.Page.BibTeXRow }, closedBy);
        Assert.IsEmpty(harness.Dialogs.Asked);
    }

    // After a restore went through, the library in memory is the one replaced:
    // the exports that read it are off, saying why, as Backup is.
    [TestMethod]
    public async Task AfterARestoreTheExportsAreOff()
    {
        using var session = new ArchiveSession(LibraryKind.Own);
        var harness = new ImportExportHarness(session);
        harness.Page.Restart = new RestoreRestart(new HandOver(new FakeRelauncher { Refuse = "No program." }), [], () => { });
        await harness.Page.RestoreCommand.ExecuteAsync(null);
        harness.Dispatcher.RunAll();

        foreach (ImportExportRow row in new[] { harness.Page.ExcelRow, harness.Page.BibTeXRow, harness.Page.RisRow, harness.Page.PublicationRow })
        {
            Assert.AreEqual((false, HandOver.CouldNotRestartText), (row.Command.CanExecute(null), row.WhyOff), row.Text);
        }
    }

    private static string Core(ILibrarySession session, IEnumerable<Manuscript> records, PublicationExportFormat format, PublicationExportStyle style, bool grouped) =>
        PublicationExportService.Export(records, session.AuthorLibrary ?? new AuthorLibraryData(), format, style, grouped);
}
