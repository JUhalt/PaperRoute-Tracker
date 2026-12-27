using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.ImportExport;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ImportExport;

// The exports in the real window, headless (#434, build 19, EXPORT), on the
// example written to the test's own temporary folder: the Export panel
// opened from its command on the Import & Export page with its parts, their
// names for a screen reader and the keyboard on its first control, in Light
// and in Dark; Esc closing it with the keyboard back on the command; and each
// export written through the page into the test's folder and read back
// against the core's own output. The save picker is the test's (no system
// dialog opens).
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class ExportViewTests : StorageCheckedTests
{
    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialExportView-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        LargeLibraryFixture.WriteExample(_root);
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

    // Publication & CV Export from its command: the panel in place of the
    // commands, today's heading (level 2), options, buttons and names, one
    // check box per record of the scope, the core's preview, the keyboard on
    // the scope; Esc closes it and puts the keyboard back on the command.
    [TestMethod]
    public void ThePublicationPanelOpensOnTheExampleWithItsParts()
    {
        using DiskLibrarySession session = OpenSession();
        foreach (ThemeVariant theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            (List<string> problems, string picture) = Headless.Run(() =>
            {
                var found = new List<string>();
                using BoardWindow board = BoardWindow.Show(session, theme, 1280, 840);
                ImportExportView view = Visit(board);
                Button command = Command(view, "ImportExport.PublicationExport");
                board.Click(command);
                Dispatcher.UIThread.RunJobs();

                ExportPanelView panel = view.FindControl<ExportPanelView>("ExportPanel") ?? throw new AssertFailedException("No Export panel.");
                if (!panel.IsEffectivelyVisible || view.FindControl<ItemsControl>("ImportExportSections")!.IsEffectivelyVisible)
                {
                    found.Add("The panel does not show in place of the commands.");
                }

                found.AddRange(Shows(panel, "Publication & CV Export", "Scope", "Style", "Format", "Published only", "CV section", "Plain text",
                    "Group by type", "Select All", "Select None", "Close", "Copy to Clipboard", "Save Export..."));
                TextBlock heading = panel.FindControl<TextBlock>("ExportHeading")!;
                if (AutomationProperties.GetHeadingLevel(heading) != 2)
                {
                    found.Add("The panel's heading is not a level-2 heading.");
                }

                foreach ((string name, string expected) in new[] { ("ScopeBox", "Scope"), ("StyleBox", "Style"), ("FormatBox", "Format"), ("PreviewBox", "Export preview"), ("ExportList", "Manuscripts to export") })
                {
                    if (AutomationProperties.GetName(panel.FindControl<Control>(name)!) != expected)
                    {
                        found.Add($"{name} is not named \"{expected}\".");
                    }
                }

                ExportPanelViewModel model = board.Shell.Navigator.CurrentPage is ImportExportViewModel { ExportPanel: { } open } ? open : throw new AssertFailedException("No panel model.");
                List<CheckBox> boxes = [.. panel.FindControl<ItemsControl>("ExportList")!.GetVisualDescendants().OfType<CheckBox>()];
                if (boxes.Count != model.Items.Count || boxes.Count == 0 || boxes.Any(box => box.IsChecked != true))
                {
                    found.Add($"The list shows {boxes.Count} checked boxes for {model.Items.Count} records.");
                }

                string expectedPreview = PublicationExportService.Export(
                    PublicationExportService.SelectByScope(session.Manuscripts, PublicationExportScope.PublishedOnly), session.AuthorLibrary!, PublicationExportFormat.PlainText, PublicationExportStyle.CvSection);
                if (panel.FindControl<TextBox>("PreviewBox")!.Text != expectedPreview)
                {
                    found.Add("The preview is not the core's export of the scope.");
                }

                if (!ReferenceEquals(board.Focused(), panel.FindControl<ComboBox>("ScopeBox")))
                {
                    found.Add($"The keyboard is on {board.Focused()}, not the scope.");
                }

                Easing.WaitUntilSteady(board.Window);
                string saved = Pictures.Save(board.Window, "export-publication-" + (theme == ThemeVariant.Dark ? "dark" : "light"), TestContext);

                // Esc with a list of choices open is the list's, not the panel's.
                ComboBox scope = panel.FindControl<ComboBox>("ScopeBox")!;
                scope.IsDropDownOpen = true;
                Dispatcher.UIThread.RunJobs();
                board.Press(Key.Escape);
                Dispatcher.UIThread.RunJobs();
                if (!panel.IsEffectivelyVisible)
                {
                    found.Add("Esc in the open list of scopes closed the panel.");
                }

                scope.IsDropDownOpen = false;
                scope.Focus(NavigationMethod.Tab);
                Dispatcher.UIThread.RunJobs();

                board.Press(Key.Escape);
                Dispatcher.UIThread.RunJobs();
                if (panel.IsEffectivelyVisible || !view.FindControl<ItemsControl>("ImportExportSections")!.IsEffectivelyVisible)
                {
                    found.Add("Esc did not bring the commands back.");
                }

                if (!ReferenceEquals(board.Focused(), Command(view, "ImportExport.PublicationExport")))
                {
                    found.Add($"After Esc the keyboard is on {board.Focused()}, not Publication & CV Export....");
                }

                return (found, saved);
            });

            Assert.IsEmpty(problems, theme + ": " + string.Join(Environment.NewLine, problems));
            Assert.IsTrue(File.Exists(picture), $"No picture at {picture}.");
        }
    }

    // BibTeX's panel: today's heading and three selection buttons, a check
    // box per record named by its words, the keyboard on Select All, and
    // Cancel bringing the commands back.
    [TestMethod]
    public void TheBibTeXPanelOffersEveryRecord()
    {
        using DiskLibrarySession session = OpenSession();
        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
            ImportExportView view = Visit(board);
            board.Click(Command(view, "ImportExport.ExportBibTeX"));
            Dispatcher.UIThread.RunJobs();
            ExportPanelView panel = view.FindControl<ExportPanelView>("ExportPanel")!;
            found.AddRange(Shows(panel, "Export BibTeX", "Select All", "Published Only", "Select None", "Cancel", "Export Selected"));
            if (Drawn(panel).Contains("Scope") || panel.FindControl<TextBox>("PreviewBox")!.IsEffectivelyVisible || panel.FindControl<Button>("CopyButton")!.IsEffectivelyVisible)
            {
                found.Add("The BibTeX panel shows the publication options.");
            }

            List<string> boxes = [.. panel.FindControl<ItemsControl>("ExportList")!.GetVisualDescendants().OfType<CheckBox>().Select(box => box.Content as string ?? string.Empty)];
            List<string> expected = [.. session.Manuscripts.OrderBy(record => record.Title, StringComparer.CurrentCultureIgnoreCase)
                .Select(record => record.Title + "  [" + ReportService.ShelfName(record.Location) + "]")];
            if (!boxes.SequenceEqual(expected))
            {
                found.Add("The list is not every record by title with its shelf: " + string.Join(", ", boxes));
            }

            if (!ReferenceEquals(board.Focused(), panel.FindControl<Button>("SelectAllButton")))
            {
                found.Add($"The keyboard is on {board.Focused()}, not Select All.");
            }

            // The list is one stop of the Tab key, as today's checked list
            // was: Tab from Select None reaches its first record, Down, End
            // and Home move along it, and Tab leaves it for Cancel.
            List<CheckBox> records = [.. panel.FindControl<ItemsControl>("ExportList")!.GetVisualDescendants().OfType<CheckBox>()];
            board.Press(Key.Tab);
            board.Press(Key.Tab);
            board.Press(Key.Tab);
            bool first = ReferenceEquals(board.Focused(), records[0]);
            board.Press(Key.Down);
            bool down = ReferenceEquals(board.Focused(), records[1]);
            board.Press(Key.End);
            bool end = ReferenceEquals(board.Focused(), records[^1]);
            board.Press(Key.Home);
            bool home = ReferenceEquals(board.Focused(), records[0]);
            board.Press(Key.Tab);
            if (!(first && down && end && home) || !ReferenceEquals(board.Focused(), panel.FindControl<Button>("CloseButton")))
            {
                found.Add($"The list is not one stop walked by the arrows (Tab to the first record {first}, Down {down}, End {end}, Home {home}); after it the keyboard is on {board.Focused()}.");
            }

            if (records.Any(record => record.IsChecked != true))
            {
                found.Add("Walking the list changed a check.");
            }

            board.Click(panel.FindControl<Button>("CloseButton")!);
            Dispatcher.UIThread.RunJobs();
            if (panel.IsEffectivelyVisible || !ReferenceEquals(board.Focused(), Command(view, "ImportExport.ExportBibTeX")))
            {
                found.Add("Cancel did not bring the commands back with the keyboard on the command.");
            }

            return found;
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // Publication & CV Export opened a second time starts from today's
    // defaults again, in the model and in what its boxes show, whatever the
    // first was left at (today's window was made anew for each opening), and
    // its boxes still drive it; a page left with the panel open closes the
    // panel, the keyboard stays in the page shown, and the page comes back
    // with its commands.
    [TestMethod]
    public void ThePanelOpenedAgainStartsFromTodaysDefaults()
    {
        using DiskLibrarySession session = OpenSession();
        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
            ImportExportView view = Visit(board);
            ImportExportViewModel page = board.Shell.Navigator.CurrentPage as ImportExportViewModel ?? throw new AssertFailedException("No page model.");
            board.Click(Command(view, "ImportExport.PublicationExport"));
            Dispatcher.UIThread.RunJobs();

            ExportPanelView panel = view.FindControl<ExportPanelView>("ExportPanel") ?? throw new AssertFailedException("No Export panel.");
            ComboBox scope = panel.FindControl<ComboBox>("ScopeBox")!;
            ComboBox style = panel.FindControl<ComboBox>("StyleBox")!;
            ComboBox format = panel.FindControl<ComboBox>("FormatBox")!;
            CheckBox grouped = panel.FindControl<CheckBox>("GroupByTypeBox")!;
            ItemsControl list = panel.FindControl<ItemsControl>("ExportList")!;
            TextBox preview = panel.FindControl<TextBox>("PreviewBox")!;
            ExportPanelViewModel first = page.ExportPanel ?? throw new AssertFailedException("No panel model.");

            scope.SelectedIndex = 2;
            style.SelectedIndex = 1;
            format.SelectedIndex = 2;
            grouped.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            if ((first.SelectedScope?.Value, first.SelectedStyle?.Value, first.SelectedFormat?.Value, first.GroupByType)
                != (PublicationExportScope.AllManuscripts, PublicationExportStyle.PublicationList, PublicationExportFormat.Html, true))
            {
                found.Add("The boxes did not reach the first panel.");
            }

            board.Click(panel.FindControl<Button>("CloseButton")!);
            Dispatcher.UIThread.RunJobs();
            board.Click(Command(view, "ImportExport.PublicationExport"));
            Dispatcher.UIThread.RunJobs();

            ExportPanelViewModel again = page.ExportPanel ?? throw new AssertFailedException("The panel did not open again.");
            if (ReferenceEquals(again, first))
            {
                found.Add("The panel opened again is the one that was closed.");
            }

            if ((again.SelectedScope?.Value, again.SelectedStyle?.Value, again.SelectedFormat?.Value, again.GroupByType)
                != (PublicationExportScope.PublishedOnly, PublicationExportStyle.CvSection, PublicationExportFormat.PlainText, false))
            {
                found.Add($"The panel opened again holds {again.SelectedScope?.Text}, {again.SelectedStyle?.Text}, {again.SelectedFormat?.Text}, grouped {again.GroupByType}.");
            }

            if ((scope.SelectedIndex, style.SelectedIndex, format.SelectedIndex, grouped.IsChecked) != (0, 0, 0, false))
            {
                found.Add($"The panel opened again shows choices {scope.SelectedIndex}, {style.SelectedIndex}, {format.SelectedIndex}, grouped {grouped.IsChecked}, not today's first ones.");
            }

            found.AddRange(Shows(panel, "Published only", "CV section", "Plain text"));
            List<Manuscript> published = PublicationExportService.SelectByScope(session.Manuscripts, PublicationExportScope.PublishedOnly);
            int boxes = list.GetVisualDescendants().OfType<CheckBox>().Count(box => box.IsChecked == true);
            if (boxes != published.Count || !again.Items.Select(item => item.Record).SequenceEqual(published))
            {
                found.Add($"The panel opened again lists {boxes} checked records, not the {published.Count} published.");
            }

            if (preview.Text != PublicationExportService.Export(published, session.AuthorLibrary!, PublicationExportFormat.PlainText, PublicationExportStyle.CvSection))
            {
                found.Add("The panel opened again does not preview the core's plain CV section of the published records.");
            }

            // Its boxes still drive it.
            scope.SelectedIndex = 2;
            format.SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            List<Manuscript> all = PublicationExportService.SelectByScope(session.Manuscripts, PublicationExportScope.AllManuscripts);
            boxes = list.GetVisualDescendants().OfType<CheckBox>().Count(box => box.IsChecked == true);
            if (boxes != all.Count || all.Count == published.Count
                || preview.Text != PublicationExportService.Export(all, session.AuthorLibrary!, PublicationExportFormat.Markdown, PublicationExportStyle.CvSection))
            {
                found.Add($"A new scope and format did not reach the panel opened again: {boxes} checked records of {all.Count}.");
            }

            // The page left with the panel open, from the keyboard on a record.
            list.GetVisualDescendants().OfType<CheckBox>().First().Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            if (!board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult())
            {
                found.Add("The Board did not open.");
            }

            Dispatcher.UIThread.RunJobs();
            if (page.ExportPanel is not null)
            {
                found.Add("The panel stayed open on the page that was left.");
            }

            if (view.IsEffectivelyVisible || board.Focused() is not Visual { IsEffectivelyVisible: true } holder || view.IsVisualAncestorOf(holder))
            {
                found.Add($"After the page was left the keyboard is on {board.Focused()}, not in the page shown.");
            }

            ImportExportView back = Visit(board);
            if (!ReferenceEquals(back, view) || panel.IsEffectivelyVisible || !view.FindControl<ItemsControl>("ImportExportSections")!.IsEffectivelyVisible)
            {
                found.Add("The page did not come back with its commands.");
            }

            return found;
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // Each export through the window, written into the test's folder and
    // read back: the publication list as HTML, BibTeX by Enter on a record,
    // RIS by Export Selected, the library workbook and the template, each
    // the core's own; the library on disk is not changed.
    [TestMethod]
    public void EachExportIsWrittenAndReadBack()
    {
        string folder = Path.Combine(_root, "exports");
        Directory.CreateDirectory(folder);
        using DiskLibrarySession session = OpenSession();
        string library = Path.Combine(_root, "data");
        Dictionary<string, byte[]> before = Hashes(library);
        var dialogs = new ExportDialogs();

        List<string> notices = Headless.Run(() =>
        {
            var said = new List<string>();
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
            ImportExportView view = Visit(board);
            board.Shell.WindowDialogs = dialogs;

            board.Click(Command(view, "ImportExport.PublicationExport"));
            ExportPanelView panel = view.FindControl<ExportPanelView>("ExportPanel")!;
            panel.FindControl<ComboBox>("ScopeBox")!.SelectedIndex = 2;
            panel.FindControl<ComboBox>("FormatBox")!.SelectedIndex = 2;
            Dispatcher.UIThread.RunJobs();
            dialogs.Chosen = Path.Combine(folder, "publications.html");
            board.Click(panel.FindControl<Button>("ExportButton")!);
            said.Add(Wait(board, "Publication export saved successfully."));
            board.Click(panel.FindControl<Button>("CloseButton")!);

            board.Click(Command(view, "ImportExport.ExportBibTeX"));
            Dispatcher.UIThread.RunJobs();
            CheckBox first = panel.FindControl<ItemsControl>("ExportList")!.GetVisualDescendants().OfType<CheckBox>().First();
            first.Focus(NavigationMethod.Tab);
            dialogs.Chosen = Path.Combine(folder, "library.bib");
            board.Press(Key.Enter);
            said.Add(Wait(board, "BibTeX export complete."));

            board.Click(Command(view, "ImportExport.ExportRis"));
            Dispatcher.UIThread.RunJobs();
            dialogs.Chosen = Path.Combine(folder, "library.ris");
            board.Click(panel.FindControl<Button>("ExportButton")!);
            said.Add(Wait(board, "RIS export complete."));

            dialogs.Chosen = Path.Combine(folder, "library.xlsx");
            board.Click(Command(view, "ImportExport.ExportExcel"));
            said.Add(Wait(board, "Your PaperRoute library was exported successfully."));

            dialogs.Chosen = Path.Combine(folder, "template.xlsx");
            board.Click(Command(view, "ImportExport.ImportTemplate"));
            said.Add(Wait(board, "The PaperRoute import template was created successfully."));
            return said;
        });

        int count = session.Manuscripts.Count;
        CollectionAssert.AreEqual(
            new[]
            {
                "Publication export saved successfully. " + Path.Combine(folder, "publications.html"),
                "BibTeX export complete. " + count + " manuscripts exported.",
                "RIS export complete. " + count + " manuscripts exported.",
                ExportWords.LibraryExported(count, Path.Combine(folder, "library.xlsx")),
                "The PaperRoute import template was created successfully. " + Path.Combine(folder, "template.xlsx"),
            },
            notices);

        var utf8 = new UTF8Encoding(false);
        AuthorLibraryData authors = session.AuthorLibrary!;
        List<Manuscript> byTitle = [.. session.Manuscripts.OrderBy(record => record.Title, StringComparer.CurrentCultureIgnoreCase)];
        CollectionAssert.AreEqual(
            utf8.GetBytes(PublicationExportService.Export(PublicationExportService.SelectByScope(session.Manuscripts, PublicationExportScope.AllManuscripts), authors, PublicationExportFormat.Html, PublicationExportStyle.CvSection)),
            File.ReadAllBytes(Path.Combine(folder, "publications.html")));
        CollectionAssert.AreEqual(utf8.GetBytes(BibTeXService.Export(byTitle, authors)), File.ReadAllBytes(Path.Combine(folder, "library.bib")));
        CollectionAssert.AreEqual(utf8.GetBytes(RisService.Export(byTitle, authors)), File.ReadAllBytes(Path.Combine(folder, "library.ris")));

        string reference = Path.Combine(_root, "reference");
        Directory.CreateDirectory(reference);
        new LibraryExcelExporter().Export(Path.Combine(reference, "library.xlsx"), session.Manuscripts);
        new StandardTemplateGenerator().Generate(Path.Combine(reference, "template.xlsx"));
        Assert.AreEqual(Workbooks.Read(Path.Combine(reference, "library.xlsx")), Workbooks.Read(Path.Combine(folder, "library.xlsx")));
        Assert.AreEqual(Workbooks.Read(Path.Combine(reference, "template.xlsx")), Workbooks.Read(Path.Combine(folder, "template.xlsx")));
        CollectionAssert.AreEquivalent(new[] { "publications.html", "library.bib", "library.ris", "library.xlsx", "template.xlsx" }, Directory.GetFiles(folder).Select(Path.GetFileName).ToArray());

        Dictionary<string, byte[]> after = Hashes(library);
        CollectionAssert.AreEquivalent(before.Keys, after.Keys, "An export added or removed a library file.");
        foreach ((string file, byte[] hash) in before)
        {
            CollectionAssert.AreEqual(hash, after[file], $"An export changed {file}.");
        }
    }

    private DiskLibrarySession OpenSession()
    {
        var session = new DiskLibrarySession(
            Path.Combine(_root, "data"),
            Path.Combine(_root, "library"),
            _root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    // Each file of a folder by its path within it, with its hash.
    private static Dictionary<string, byte[]> Hashes(string folder) =>
        Directory.GetFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(
            file => Path.GetRelativePath(folder, file),
            file => System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)));

    private static ImportExportView Visit(BoardWindow board)
    {
        Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.ImportExport)).GetAwaiter().GetResult(), "The page did not open.");
        Dispatcher.UIThread.RunJobs();
        return board.Window.GetVisualDescendants().OfType<ImportExportView>().SingleOrDefault(view => view.IsEffectivelyVisible)
            ?? throw new AssertFailedException("The window shows no Import & Export page.");
    }

    // Waits for the window's line to start with these words, and returns it.
    private static string Wait(BoardWindow board, string start)
    {
        Assert.IsTrue(BoardWindow.WaitFor(() => board.Shell.Notice.StartsWith(start, StringComparison.Ordinal), TimeSpan.FromSeconds(30)),
            $"The window says \"{board.Shell.Notice}\", not \"{start}...\".");
        return board.Shell.Notice;
    }

    private static Button Command(Control view, string automationId) =>
        view.GetVisualDescendants().OfType<Button>().FirstOrDefault(button => AutomationProperties.GetAutomationId(button) == automationId)
        ?? throw new AssertFailedException($"The page has no command {automationId}.");

    private static IEnumerable<string> Shows(Visual view, params string[] texts)
    {
        HashSet<string> drawn = Drawn(view);
        return texts.Where(text => !drawn.Contains(text)).Select(text => $"\"{text}\" is not shown");
    }

    private static HashSet<string> Drawn(Visual view)
    {
        Dispatcher.UIThread.RunJobs();
        return [.. view.GetVisualDescendants().Where(visual => visual is Visual { IsEffectivelyVisible: true }).SelectMany(TextsOf)];
    }

    private static IEnumerable<string> TextsOf(Visual visual) => visual switch
    {
        AccessText { Text: { Length: > 0 } text } => [text.Replace("_", string.Empty, StringComparison.Ordinal)],
        TextBlock { Text: { Length: > 0 } text } => [text],
        ContentPresenter { Content: string text } => [text],
        _ => [],
    };
}
