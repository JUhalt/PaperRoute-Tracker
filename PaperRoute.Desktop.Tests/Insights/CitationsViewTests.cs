using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Insights;
using PaperRoute.Desktop.Stage;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Settings;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.Desktop.Tests.Startup.OwnLibrary;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Insights;
using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.Insights;

// Your Citations and Update from OpenAlex in the app's own window, headless
// (#433, build 18, CITATIONS; target map rows 14 and 48): the whole update by
// keyboard over the example's records kept as a person's own library on the
// disk, through the core's own client and gate over a handler that answers
// for ORCID and OpenAlex (no request leaves the process), saved and read
// back from the disk; the keyboard into the panel and back to the button
// that opened it, Esc, and Work offline turned on during a run; the view's
// parts named for a screen reader in Light and in Dark; and the table
// reached by keyboard in a 1000 by 700 window. The gate reads a key store
// of the test's own (KeyStoreDoubleTests).
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class CitationsViewTests : KeyStoreDoubleTests
{
    private const string Anchoring = "Example: anchoring effects in clinical risk estimates, a preregistered replication";

    public TestContext TestContext { get; set; } = null!;

    // The done-when, in the window and on the disk: fake answers, one work
    // said not to be the person's, Save; the figures are read back from the
    // disk by another session and the panel shows them with their date.
    [TestMethod]
    public void TheUpdateByKeyboardIsSavedAndReadBackFromTheDisk()
    {
        var handler = new CitationsHandler();
        OnlineAccess.InnerHandlerFactory = () => handler;
        using OwnLibraryFolder folder = ExampleAsOwnLibrary();

        // The storage step and the load run off the interface thread, as a start runs them.
        string shown;
        using (DiskLibrarySession session = Open(folder))
        {
            shown = Headless.Run(() => UpdateByKeyboard(session, folder, handler));
        }

        // Another session reads the same from the disk.
        using DiskLibrarySession again = Open(folder);
        CitationSnapshot saved = again.ReadCitations().Snapshot ?? throw new AssertFailedException("No citations were read back from the disk.");
        CollectionAssert.AreEqual(new[] { "10.5555/example.anchoring" }, saved.Works.Select(work => work.Doi).ToArray(), "Not only the confirmed work was saved.");
        Assert.AreEqual(12, saved.Works[0].CitedByCount);
        CollectionAssert.AreEqual(new[] { "doi:" + CitationAnswers.OtherDoi }, saved.Excluded.ToArray(), "The work that is not the person's is not remembered as left out.");
        Assert.AreEqual((CitationAnswers.Orcid, "OpenAlex"), (saved.Orcid, saved.Source));
        Assert.AreEqual(
            "From OpenAlex on " + saved.RetrievedUtc!.Value.ToLocalTime().ToString("MMM d, yyyy", System.Globalization.CultureInfo.CurrentCulture) + ", for the 1 work you confirmed (ORCID iD " + CitationAnswers.Orcid + ").",
            shown);

        // What left: the iD to ORCID, the two DOIs to OpenAlex, and no key.
        (string Address, string Method, string Headers)[] sent = [.. handler.Requests];
        Assert.HasCount(2, sent);
        Assert.AreEqual("https://pub.orcid.org/v3.0/" + CitationAnswers.Orcid + "/works", sent[0].Address);
        Assert.AreEqual(new Uri(CitationsService.BatchUrl([CitationAnswers.OtherDoi, "10.5555/example.anchoring"])).AbsoluteUri, sent[1].Address);
        Assert.IsFalse(sent.Any(request => request.Headers.Contains("Authorization", StringComparison.OrdinalIgnoreCase)), "A key was sent where none is stored.");
    }

    // The update in the window, by keyboard; gives the card's first line.
    private string UpdateByKeyboard(DiskLibrarySession session, OwnLibraryFolder folder, CitationsHandler handler)
    {
        Assert.AreEqual(LibraryKind.Own, session.Kind);
        using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
        InsightsView view = Citations(board);
        InsightsViewModel page = Page(board);
        Assert.AreSame(SavedCitations.None, session.ReadCitations());
        Assert.StartsWith("See how your published work has been cited, from OpenAlex", page.CitationLines.Single().Text);

        Button update = Find<Button>(view, "UpdateCitations");
        Assert.IsTrue(update.IsEffectivelyVisible && update.IsEffectivelyEnabled, "Update from OpenAlex... is hidden or off: " + page.CitationsWhyOff);
        Assert.IsTrue(update.Focus(NavigationMethod.Tab));
        board.Press(Key.Enter);
        Settle();

        StagePanel panel = Find<StagePanel>(view, "StagePanel");
        StageViewModel model = page.Stage.Panel ?? throw new AssertFailedException("The panel did not open.");
        Assert.IsTrue(panel.IsEffectivelyVisible && !Find<Border>(view, "CitationsCard").IsEffectivelyVisible, "The panel is not in place of the card.");
        Assert.IsTrue(board.Focused() is CheckBox box && AutomationProperties.GetAutomationId(box) == "Insights.Citations.IncludeLinked", "The keyboard is not on the panel's first input: " + board.Focused());
        var option = (CheckBox)board.Focused()!;
        TextBlock words = option.GetVisualDescendants().OfType<TextBlock>().Single();
        Assert.IsTrue(words.TranslatePoint(default, option)!.Value.X + words.TextLayout.WidthIncludingTrailingWhitespace + 2 <= option.Bounds.Width, "The keyboard's ring covers the end of the option's words.");
        Assert.IsTrue(handler.Requests.IsEmpty, "ORCID or OpenAlex was asked before the lookup was started.");
        Easing.WaitUntilSteady(board.Window);
        Pictures.Save(board.Window, "citations-update-before", TestContext);

        // Enter presses Look Up, as it pressed the window's default button.
        board.Press(Key.Enter);
        Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Review, StageMachineTests.Limit), model.StatusLine);
        Settle();
        CollectionAssert.AreEqual(new[] { "Somebody Else's Made-Up Study", Anchoring }, model.Review!.Rows.Select(row => row.Text).ToArray());
        Assert.AreEqual("Works found", AutomationProperties.GetName(Find<Control>(panel, "ReviewList")));
        Assert.AreEqual("Works found", Find<TextBlock>(panel, "ListLabel").Text);
        Easing.WaitUntilSteady(board.Window);
        Pictures.Save(board.Window, "citations-update-review", TestContext);

        // The keyboard is on the first work: not the person's, so cleared.
        Assert.AreEqual("Somebody Else's Made-Up Study", ((board.Focused() as StageUseItem)?.DataContext as UseRow)?.Text, "The keyboard is not on the first work.");
        board.Press(Key.Space);
        Assert.IsFalse(model.Review.Rows[0].IsChecked);
        Assert.IsFalse(File.Exists(Path.Combine(folder.DataFolder, CitationStore.FileName)), "Something was saved before Save.");
        board.Press(Key.Enter);
        Assert.IsTrue(BoardWindow.WaitFor(() => !page.Stage.IsOpen, StageMachineTests.Limit), model.StatusLine);
        Settle();
        Assert.AreSame(update, board.Focused(), "The keyboard is not back on Update from OpenAlex...");
        Assert.AreEqual("Your citations were updated from OpenAlex.", board.Shell.Notice);

        // The panel shows what the disk holds, with the date of the update.
        Assert.IsTrue(Find<Border>(view, "CitationsCard").IsEffectivelyVisible);
        Assert.AreEqual("12 Citations", page.CitationTiles[0].Text);
        Assert.AreEqual(Anchoring, ((InsightsCitationRow)page.Cited.Rows.Single()).Title);
        Assert.AreEqual(string.Empty, page.OtherWorksLine, "The work left out is counted.");
        Easing.WaitUntilSteady(board.Window);
        Pictures.Save(board.Window, "citations-updated", TestContext);
        return page.CitationLines[0].Text;
    }

    // Esc in the panel at rest goes back to the button, and Work offline
    // turned on in Settings during a run stops it and says why.
    [TestMethod]
    public void EscClosesThePanelAndWorkOfflineStopsARun() => Headless.Run(() =>
    {
        using MemorySession session = CitationsSurfaces.Own(withOrcid: true, saved: false);
        session.SavesSettings = true;
        using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Dark, 1280, 840);
        InsightsView view = Citations(board);
        InsightsViewModel page = Page(board);
        var source = new FakeCitationSource().Waits();
        page.CitationSource = () => source;
        Button update = Find<Button>(view, "UpdateCitations");
        board.Click(update);
        Settle();
        Assert.IsTrue(page.Stage.IsOpen);
        board.Press(Key.Escape);
        Settle();
        Assert.IsFalse(page.Stage.IsOpen, "Esc did not close the panel.");
        Assert.AreSame(update, board.Focused(), "The keyboard is not back on the button.");
        Assert.IsTrue(source.Asked.IsEmpty);

        Assert.IsTrue(update.Focus(NavigationMethod.Tab));
        board.Press(Key.Enter);
        Settle();
        StageViewModel panel = page.Stage.Panel!;
        board.Press(Key.Enter);
        Assert.IsTrue(BoardWindow.WaitFor(() => !source.Asked.IsEmpty, StageMachineTests.Limit), "The lookup did not start.");
        Settle();
        Assert.AreEqual(StageStep.Running, panel.Step);
        Easing.WaitUntilSteady(board.Window);
        Pictures.Save(board.Window, "citations-update-running", TestContext);

        session.Settings.OnlineServices.WorkOffline = true;
        Task<bool> saved = board.Shell.Services.Online.SaveSettingsAsync();
        Assert.IsTrue(BoardWindow.WaitFor(() => saved.IsCompleted && panel.Step == StageStep.Input, StageMachineTests.Limit), "Work offline did not stop the run.");
        Settle();
        Assert.AreEqual("The update was stopped. Nothing was changed.", panel.StatusLine);
        Assert.StartsWith("Work offline is on", panel.BlockReason);
        Assert.IsFalse(panel.RunCommand.CanExecute(null));
        source.Release();

        panel.CloseCommand.Execute(null);
        Settle();
        Assert.AreEqual("You're working offline, so updating is off. Turn off Work offline in Settings to update.", page.CitationLines[^1].Text);
        Assert.IsFalse(update.IsEffectivelyEnabled, "Update is on while Work offline is.");
        Assert.IsEmpty(session.CitationSavesAsked);
        return true;
    });

    // Ctrl+C with the keyboard on a row of any of the page's three tables
    // copies that row, by the table's own key alone (INSIGHTSCOPY): on a
    // heading it copies nothing, and the text box in the update's panel
    // copies its own text. The clipboard is the headless window's, never this
    // computer's.
    [TestMethod]
    public void CopyOnARowCopiesItAndLeavesThePanelsTextItsOwn() => Headless.Run(() =>
    {
        using MemorySession session = CitationsSurfaces.Own(withOrcid: true, saved: true);
        session.Library[0].With(Papers.Submission(700, (EditorialDecision.Accepted, 600, null)));
        session.Library[1].With(Papers.Submission(20));
        using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
        InsightsView view = Citations(board);
        InsightsViewModel page = Page(board);
        foreach ((int index, string name, string headings, InsightsTable table) in new[]
        {
            (InsightsViewModel.JournalsIndex, "JournalTable", "JournalHeadings", page.Journals),
            (InsightsViewModel.RoutesIndex, "RouteTable", "RouteHeadings", page.Routes),
            (InsightsViewModel.CitationsIndex, "CitedTable", "CitedHeadings", page.Cited),
        })
        {
            page.SelectedViewIndex = index;
            Settle();
            SetClipboard(board, "before");
            Assert.IsTrue(Find<ItemsControl>(view, headings).GetVisualDescendants().OfType<Button>().First().Focus(NavigationMethod.Tab));
            Keyboard.Chord(board.Window, "Ctrl+C");
            Assert.AreEqual("before", Clipboard(board), "On a heading the key copies nothing: " + name);

            ListBox list = Find<ListBox>(view, name);
            Assert.IsTrue(list.ContainerFromIndex(0)!.Focus(NavigationMethod.Tab));
            Keyboard.Chord(board.Window, "Ctrl+C");
            Assert.AreEqual(table.Rows[0].CopyText, Clipboard(board), name);
            Assert.AreEqual(table.Columns.Count - 1, Clipboard(board)!.Count(character => character == '\t'), "A tab between the columns: " + name);
        }

        // The row the arrows moved to.
        page.SelectedViewIndex = InsightsViewModel.RoutesIndex;
        Settle();
        Assert.IsTrue(Find<ListBox>(view, "RouteTable").ContainerFromIndex(0)!.Focus(NavigationMethod.Tab));
        board.Press(Key.Down);
        Keyboard.Chord(board.Window, "Ctrl+C");
        Assert.AreNotEqual(page.Routes.Rows[0].CopyText, page.Routes.Rows[1].CopyText);
        Assert.AreEqual(page.Routes.Rows[1].CopyText, Clipboard(board));

        // The one text box of the page: what the update will send.
        page.SelectedViewIndex = InsightsViewModel.CitationsIndex;
        page.UpdateCitationsCommand.Execute(null);
        Settle();
        TextBox sent = Find<TextBox>(Find<StagePanel>(view, "StagePanel"), "SentBox");
        Assert.IsTrue(sent.Focus(NavigationMethod.Pointer), "The panel's text did not take the keyboard.");
        sent.SelectAll();
        Keyboard.Chord(board.Window, "Ctrl+C");
        Assert.AreEqual(page.Stage.Panel!.WhatIsSent, Clipboard(board), "The text box copies its own text.");
        sent.ClearSelection();
        SetClipboard(board, "before");
        Keyboard.Chord(board.Window, "Ctrl+C");
        Assert.AreEqual("before", Clipboard(board), "With nothing selected in it the box copies nothing, and no table steps in.");
        return true;
    });

    private static string? Clipboard(BoardWindow board)
    {
        Task<string?> text = board.Window.Clipboard!.TryGetTextAsync();
        Assert.IsTrue(BoardWindow.WaitFor(() => text.IsCompleted, StageMachineTests.Limit), "The clipboard did not answer.");
        return text.Result;
    }

    private static void SetClipboard(BoardWindow board, string text)
    {
        Task set = board.Window.Clipboard!.SetTextAsync(text);
        Assert.IsTrue(BoardWindow.WaitFor(() => set.IsCompleted, StageMachineTests.Limit), "The clipboard did not take the text.");
    }

    // The view's parts, each named for a screen reader, in Light and in Dark.
    [TestMethod]
    public void SavedFiguresShowWithEveryPartNamed()
    {
        foreach ((ThemeVariant variant, string picture) in new[] { (ThemeVariant.Light, "citations-saved-light"), (ThemeVariant.Dark, "citations-saved-dark") })
        {
            Headless.Run(() =>
            {
                using MemorySession session = CitationsSurfaces.Own(withOrcid: true, saved: true);
                using BoardWindow board = BoardWindow.Show(session, variant);
                InsightsView view = Citations(board);
                InsightsViewModel page = Page(board);

                Assert.AreEqual("Your citations", AutomationProperties.GetName(Find<Border>(view, "CitationsCard")));
                List<Border> tiles = [.. Find<ItemsControl>(view, "CitationTiles").GetVisualDescendants().OfType<Border>().Where(tile => tile.Classes.Contains("insights-tile"))];
                CollectionAssert.AreEqual(page.CitationTiles.Select(tile => tile.Text).ToArray(), tiles.Select(AutomationProperties.GetName).ToArray());
                CollectionAssert.AreEqual(page.CitationTiles.Select(tile => tile.Definition).ToArray(), tiles.Select(AutomationProperties.GetHelpText).ToArray(), "A figure does not say what it is.");
                Assert.AreEqual("52 Citations", page.CitationTiles[0].Text);
                CollectionAssert.AreEqual(
                    page.CitationLines.Select(line => line.Text).ToArray(),
                    Find<ItemsControl>(view, "CitationLines").GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text).ToArray());
                Button update = Find<Button>(view, "UpdateCitations");
                Assert.AreEqual("Update from OpenAlex...", AutomationProperties.GetName(update));
                Assert.IsTrue(update.IsEffectivelyVisible && update.IsEffectivelyEnabled);
                Assert.IsFalse(Find<Button>(view, "OpenAuthors").IsVisible);

                Assert.AreEqual("Your manuscripts in PaperRoute", Find<TextBlock>(view, "CitedHeading").Text);
                ListBox table = Find<ListBox>(view, "CitedTable");
                Assert.AreEqual(InsightsWords.CitedTableName, AutomationProperties.GetName(table));
                List<Button> headings = [.. Find<ItemsControl>(view, "CitedHeadings").GetVisualDescendants().OfType<Button>()];
                CollectionAssert.AreEqual(InsightsTables.CitationHeaders.ToArray(), headings.Select(AutomationProperties.GetName).ToArray());
                Assert.Contains("Field-weighted", AutomationProperties.GetHelpText(headings[4]) ?? string.Empty, "The FWCI heading does not say what FWCI is.");
                ListBoxItem row = table.GetVisualDescendants().OfType<ListBoxItem>().Single();
                Assert.AreEqual(page.Cited.Rows[0].AccessibleName, AutomationProperties.GetName(row));
                Assert.StartsWith("A Made-Up Study of Mine. Journal ", AutomationProperties.GetName(row));
                Assert.Contains(", Citations 12, FWCI ", AutomationProperties.GetName(row)!);
                Assert.AreEqual("Press Enter to open this manuscript.", AutomationProperties.GetHelpText(row));
                Assert.AreEqual("Other works on your record: 1 (not tracked in PaperRoute).", Find<TextBlock>(view, "OtherWorks").Text);
                Assert.AreEqual(page.CitationsNotes, Find<TextBlock>(view, "CitationsNotes").Text);
                Assert.IsFalse(Find<TextBlock>(view, "Footnote").IsVisible || Find<StackPanel>(view, "ScopeLine").IsVisible, "The page's footnote or scope line shows on Your Citations.");

                Easing.WaitUntilSteady(board.Window);
                Pictures.Save(board.Window, picture, TestContext);
                return true;
            });
        }
    }

    // The done-when: with nothing saved yet the panel says what to do, and
    // its button leads there.
    [TestMethod]
    public void WithNothingSavedThePanelSaysWhatToDoAndOpensAuthors() => Headless.Run(() =>
    {
        using MemorySession session = CitationsSurfaces.Own(withOrcid: false, saved: false);
        using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
        InsightsView view = Citations(board);
        Assert.AreEqual(
            "See how your published work has been cited, using open data. Mark yourself in Authors & Affiliations (Edit, then This is me) and add your ORCID iD.",
            Find<ItemsControl>(view, "CitationLines").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.IsFalse(Find<Button>(view, "UpdateCitations").IsVisible || Find<Border>(view, "CitedView").IsVisible || Find<ItemsControl>(view, "CitationTiles").IsVisible);
        Easing.WaitUntilSteady(board.Window);
        Pictures.Save(board.Window, "citations-nothing-saved", TestContext);

        Button open = Find<Button>(view, "OpenAuthors");
        Assert.AreEqual("Open Authors & Affiliations", AutomationProperties.GetName(open));
        Assert.IsTrue(open.Focus(NavigationMethod.Tab));
        board.Press(Key.Enter);
        Assert.IsTrue(BoardWindow.WaitFor(() => board.Shell.Navigator.CurrentPage is LibraryViewModel { IsAuthorsView: true }, StageMachineTests.Limit), "Authors & Affiliations did not open.");
        Settle();
        Assert.AreEqual("Select yourself, choose Edit, check This is me, and add your ORCID iD. Then come back to Insights > Your Citations.", board.Shell.Notice);
        return true;
    });

    // The done-when: the table is reachable by keyboard and reads sensibly
    // in a 1000 by 700 window. On the example written to the disk: its
    // fictional figures, and no update.
    [TestMethod]
    public void TheTableIsReachedByKeyboardInASmallWindow()
    {
        // The example's own figures, as its start writes them beside its records (ExampleLibraryService.Seed).
        LargeLibraryFixture.SyntheticLibrary example = LargeLibraryFixture.WriteExample(Root);
        new CitationStore(Path.Combine(Root, "data")).Save(ExampleLibraryService.CreateCitations(LargeLibraryFixture.Today, example.Manuscripts));
        using DiskLibrarySession session = OpenExample();
        Headless.Run(() => InASmallWindow(session));
    }

    private bool InASmallWindow(DiskLibrarySession session)
    {
        using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1000, 700);
        InsightsView view = Citations(board);
        InsightsViewModel page = Page(board);
        Assert.AreEqual("Fictional figures for the example library, for 6 works.", page.CitationLines[0].Text);
        Assert.AreEqual("Updating is off in the example library.", page.CitationLines[^1].Text);
        Button update = Find<Button>(view, "UpdateCitations");
        Assert.IsTrue(update.IsEffectivelyVisible && !update.IsEffectivelyEnabled, "The example can be updated.");

        // From the view's tab, Tab reaches the headings and then the table.
        ShelfTabStrip tabs = Find<ShelfTabStrip>(view, "ViewTabs");
        Assert.IsTrue(tabs.ContainerFromIndex(InsightsViewModel.CitationsIndex)!.Focus(NavigationMethod.Tab));
        ListBox table = Find<ListBox>(view, "CitedTable");
        var stops = new List<Control>();
        while (stops.Count < 6 && !(stops.LastOrDefault() is ListBoxItem item && table.IsVisualAncestorOf(item)))
        {
            board.Press(Key.Tab);
            stops.Add(board.Focused() as Control ?? throw new AssertFailedException("Tab left the keyboard nowhere."));
        }

        int heading = stops.FindIndex(stop => stop is Button button && AutomationProperties.GetAutomationId(button) == "Citations.Column.Title");
        int rowAt = stops.Count - 1;
        Assert.IsTrue(
            heading >= 0 && rowAt > heading && stops[rowAt] is ListBoxItem,
            "Tab does not reach the headings and then the table: " + string.Join(", ", stops.Select(stop => AutomationProperties.GetAutomationId(stop) ?? stop.GetType().Name)));

        // The row shows whole inside the window: no cell cut short but the
        // title, which shares the width with the journal and keeps its 200.
        var row = (ListBoxItem)stops[rowAt];
        Assert.AreSame(row, board.Focused());
        Rect inWindow = new(row.TranslatePoint(default, board.Window)!.Value, row.Bounds.Size);
        Assert.IsTrue(inWindow.Top >= 0 && inWindow.Bottom <= board.Window.ClientSize.Height, $"The row reached by keyboard is out of sight: {inWindow}.");
        List<TextBlock> cells = [.. row.GetVisualDescendants().OfType<TextBlock>().Where(cell => cell.Classes.Contains("insights-cell"))];
        Assert.HasCount(7, cells);
        Assert.IsTrue(cells[0].Bounds.Width >= 200, $"The title's column is {cells[0].Bounds.Width} wide.");

        // Where the columns do not fit the window the table scrolls sideways, as the other two do.
        double least = InsightsRowPanel.LeastWidth(view.CitedWidths);
        Assert.AreEqual(
            table.Bounds.Width + 0.5 < least ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
            ScrollViewer.GetHorizontalScrollBarVisibility(table),
            $"The table is {table.Bounds.Width} wide and its columns need {least}.");
        foreach (TextBlock cell in cells.Skip(2))
        {
            var probe = new TextBlock { Text = cell.Text, FontFamily = cell.FontFamily, FontSize = cell.FontSize, FontWeight = cell.FontWeight };
            probe.Measure(Size.Infinity);
            Assert.IsTrue(probe.DesiredSize.Width <= cell.Bounds.Width + 0.5, $"\"{cell.Text}\" is cut short in a column of {cell.Bounds.Width}.");
        }

        foreach (TextBlock text in Find<ItemsControl>(view, "CitedHeadings").GetVisualDescendants().OfType<TextBlock>().Where(text => text.Classes.Contains("insights-heading-text")))
        {
            foreach (string word in (text.Text ?? string.Empty).Split(' '))
            {
                var probe = new TextBlock { Text = word, FontFamily = text.FontFamily, FontSize = text.FontSize, FontWeight = text.FontWeight };
                probe.Measure(Size.Infinity);
                Assert.IsTrue(probe.DesiredSize.Width <= text.Bounds.Width + 0.5, $"\"{word}\" of the heading \"{text.Text}\" is broken in a column of {text.Bounds.Width}.");
            }
        }

        Easing.WaitUntilSteady(board.Window);
        Pictures.Save(board.Window, "citations-example-1000x700", TestContext);

        // Enter on the row opens its manuscript.
        board.Press(Key.Enter);
        Assert.IsTrue(BoardWindow.WaitFor(() => board.Shell.Navigator.Current?.Page == PageKey.Manuscript, StageMachineTests.Limit), "Enter on the row did not open the manuscript.");
        Assert.AreEqual(session.Manuscripts.Single(item => item.Title == Anchoring).Id, board.Shell.Navigator.Current!.ManuscriptId);
        return true;
    }

    // The example's records as a person's own library on the disk, in the
    // test's temporary folder, with the person's made-up ORCID iD: the
    // example itself never updates (Form1.Citations.vb:104, 165).
    private static OwnLibraryFolder ExampleAsOwnLibrary()
    {
        OwnLibraryFolder folder = OwnLibraryFolder.Empty();
        try
        {
            folder.Ready();
            (List<Manuscript> manuscripts, AuthorLibraryData library) = ExampleLibraryService.Create(LargeLibraryFixture.Today);
            library.Authors.Single(author => author.IsMe).Orcid = CitationAnswers.Orcid;
            new ManuscriptRepository(folder.DataFolder, folder.ManagedLibraryRoot).Save(manuscripts);
            new AuthorLibraryRepository(folder.DataFolder).Save(library);
            return folder;
        }
        catch
        {
            folder.Dispose();
            throw;
        }
    }

    // The own session over the folder, loaded off the interface thread.
    private static DiskLibrarySession Open(OwnLibraryFolder folder)
    {
        DiskLibrarySession session = folder.Open(folder.Ready());
        Task.Run(() => session.LoadAsync(CancellationToken.None)).GetAwaiter().GetResult();
        return session;
    }

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
    }

    private static InsightsViewModel Page(BoardWindow board) =>
        board.Shell.Navigator.CurrentPage as InsightsViewModel ?? throw new AssertFailedException("The window is not on Insights.");

    // The Insights page opened as the rail opens it, on Your Citations.
    private static InsightsView Citations(BoardWindow board)
    {
        Task<bool> going = board.Shell.Navigator.GoAsync(PageRequest.ForPage(PageKey.Insights));
        Assert.IsTrue(BoardWindow.WaitFor(() => going.IsCompleted, StageMachineTests.Limit) && going.Result, "Insights did not open.");
        Settle();
        Page(board).SelectedViewIndex = InsightsViewModel.CitationsIndex;
        Settle();
        return board.Window.GetVisualDescendants().OfType<InsightsView>().Single(view => view.IsEffectivelyVisible);
    }

    private static T Find<T>(Control view, string name)
        where T : Control =>
        view.FindControl<T>(name) ?? throw new AssertFailedException($"{view.GetType().Name} has no {typeof(T).Name} named {name}.");
}
