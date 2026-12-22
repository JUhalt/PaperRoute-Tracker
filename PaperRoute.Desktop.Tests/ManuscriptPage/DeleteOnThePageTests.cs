using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Modal.DeleteManuscript;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage.NewManuscript;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// The second wave's join (P3): Delete Manuscript... in the manuscript page's
// More menu (X1). Today's page asks the card's typed-DELETE window for the
// working copy's title (EditManuscriptForm.vb:4175-4193), removes the record
// it shows, says 'Deleted "<title>".' and goes back to the page the
// manuscript was opened from with no save question
// (Form1.ManuscriptPage.vb:1218-1246). Here only that one record goes, by
// reference, and only after the library was written; a failed write keeps
// the record and the page. The item is off, saying why, on a person's own
// library and while the library is busy; the More button hides while none of
// its items can act (D13), which since Route Report (#433, build 18) is while
// the library is busy.
[TestClass]
public sealed class DeleteOnThePageTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-DeleteOnThePage-" + Guid.NewGuid().ToString("N"));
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

    // Two records share an Id: the page shows the first, and its delete
    // writes the library without that record only. Edits on the page are
    // dropped without a question, the Board shows again, and the disk holds
    // the other two.
    [TestMethod]
    public async Task ThePagesDeleteRemovesOnlyItsRecordWhenTwoShareAnId()
    {
        Manuscript first = Papers.Paper("First of the Id");
        Manuscript second = Papers.Paper("Second of the Id");
        second.Id = first.Id;
        Manuscript third = Papers.Paper("Another manuscript");
        WriteLibrary(first, second, third);
        using DiskLibrarySession session = await LoadedSession();
        NewPageShell shell = await NewPageShell.Start(session);
        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, first.Id)));
        ManuscriptEditorViewModel page = shell.Page;
        var answers = new DeleteAnswers(confirm: true);
        page.PageInteractions = answers;
        shell.Overview.TitleText.Text = "First of the Id, retitled";
        (bool on, bool more, string why) = (page.CanDeleteManuscript, page.ShowsMoreActions, page.WhyNoDelete);

        await page.DeleteManuscriptCommand.ExecuteAsync(null);

        Assert.AreEqual((true, true, string.Empty), (on, more, why));
        CollectionAssert.AreEqual(new[] { "First of the Id, retitled" }, answers.Asked, "The window was not asked with the working copy's title.");
        Assert.AreEqual("Deleted \"First of the Id\".", shell.Notices.Notices[^1]);
        Assert.AreEqual(PageKey.Board, shell.Navigator.Current?.Page, "The page did not go back to the Board.");
        Assert.IsFalse(page.IsLoaded, "The deleted record's working copy stayed.");
        CollectionAssert.AreEqual(new[] { "Second of the Id", "Another manuscript" }, session.Manuscripts.Select(item => item.Title).ToArray(), "Memory holds the other two.");
        using DiskLibrarySession reread = await LoadedSession();
        CollectionAssert.AreEqual(new[] { "Second of the Id", "Another manuscript" }, reread.Manuscripts.Select(item => item.Title).ToArray(), "The file holds the other two.");
        Assert.AreEqual(first.Id, reread.Manuscripts[0].Id, "The other record of the Id left with it.");
    }

    // A failed write keeps the record, the page and its edits, and says why
    // in the save's failure words; with no window to ask in nothing is
    // deleted at all.
    [TestMethod]
    public async Task AFailedDeleteKeepsTheRecordAndThePage()
    {
        Manuscript paper = Papers.Paper("Not removed");
        var session = new NewPageSession(paper);
        NewPageShell shell = await NewPageShell.Start(session);
        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, paper.Id)));
        ManuscriptEditorViewModel page = shell.Page;
        shell.Overview.TitleText.Text = "Not removed, retitled";

        await page.DeleteManuscriptCommand.ExecuteAsync(null);
        int deletesWithNoWindow = session.Store.Deletes;
        page.PageInteractions = new DeleteAnswers(confirm: true);
        session.Store.Results.Enqueue(ManuscriptSaveResult.Failed("The disk is full.", authorLibraryWritten: false));
        await page.DeleteManuscriptCommand.ExecuteAsync(null);

        Assert.AreEqual(0, deletesWithNoWindow, "A delete with no window to ask in went on.");
        Assert.AreEqual("PaperRoute could not save your data: The disk is full.", shell.Notices.Notices[^1]);
        CollectionAssert.AreEqual(new[] { paper }, session.Store.Manuscripts.ToArray(), "A failed delete removed the record.");
        Assert.AreEqual(PageKey.Manuscript, shell.Navigator.Current?.Page, "A failed delete left the page.");
        Assert.IsTrue(page.IsLoaded && page.HasUnsavedWork, "A failed delete dropped the page's edits.");
        Assert.AreEqual("Not removed, retitled", page.Copy.Working.Title);
        Assert.IsTrue(page.CanDeleteManuscript, "Delete stayed off after the failed write.");
    }

    // A library that cannot be saved, a snapshot (a person's own library was
    // shown here until 1.1.0-preview.1 lifted its guard): the item is off
    // with the read-only line, and running it anyway asks nothing. The More
    // button stays for Route Report (#433, build 18), which writes no record.
    [TestMethod]
    public async Task OnALibraryThatCannotBeSavedDeleteIsOffAndSaysWhy()
    {
        using DiskLibrarySession session = PaperRoute.Desktop.Tests.Shell.ReadOnlyLibraries.Snapshot(_root);
        Assert.IsTrue(await session.LoadAsync(CancellationToken.None));
        NewPageShell shell = await NewPageShell.Start(session);
        Manuscript paper = session.Manuscripts[0];
        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, paper.Id)));
        ManuscriptEditorViewModel page = shell.Page;
        var answers = new DeleteAnswers(confirm: true);
        page.PageInteractions = answers;

        (bool on, bool command, bool more, string why) = (page.CanDeleteManuscript, page.DeleteManuscriptCommand.CanExecute(null), page.ShowsMoreActions, page.WhyNoDelete);
        await page.DeleteManuscriptCommand.ExecuteAsync(null);

        Assert.AreEqual((false, false, true, LibraryWrites.ReadOnlyLine), (on, command, more, why));
        Assert.IsTrue(page.CanRouteReport, "Route Report is off on a library that cannot be saved.");
        Assert.IsEmpty(answers.Asked, "An off item asked the window.");
        Assert.HasCount(7, session.Manuscripts);
    }

    // While the library is busy the item is off with the busy line, and the
    // menu is told as the work begins and as it ends.
    [TestMethod]
    public async Task WhileTheLibraryIsBusyDeleteIsOffAndSaysWhy()
    {
        Manuscript paper = Papers.Paper("Waiting");
        var session = new NewPageSession(paper);
        NewPageShell shell = await NewPageShell.Start(session);
        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, paper.Id)));
        ManuscriptEditorViewModel page = shell.Page;
        var answers = new DeleteAnswers(confirm: true);
        page.PageInteractions = answers;
        var told = new List<string>();
        page.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ManuscriptEditorViewModel.ShowsMoreActions))
            {
                told.Add(page.ShowsMoreActions.ToString());
            }
        };

        session.Store.SetBusy(true);
        (bool on, bool command, string why) = (page.CanDeleteManuscript, page.DeleteManuscriptCommand.CanExecute(null), page.WhyNoDelete);
        await page.DeleteManuscriptCommand.ExecuteAsync(null);
        session.Store.SetBusy(false);

        Assert.AreEqual((false, false, LibrarySaveReport.SavingText), (on, command, why));
        Assert.IsEmpty(answers.Asked, "An off item asked the window.");
        Assert.AreEqual(0, session.Store.Deletes);
        CollectionAssert.AreEqual(new[] { "False", "True" }, told, "The More menu was not told as the work began and ended.");
        Assert.IsTrue(page.DeleteManuscriptCommand.CanExecute(null), "Delete stayed off after the work ended.");
    }

    // In the window, over the example: the More button shows, its Delete
    // item is the page's command and on, the typed-word window asks for
    // DELETE, and the record goes; the Board shows again and says so.
    [TestMethod]
    public void DeleteFromThePagesMoreMenuAfterTheTypedWord()
    {
        LargeLibraryFixture.WriteExample(_root);
        using var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Manuscript paper = session.Manuscripts.First(item => item.Location == ManuscriptLocation.Pipeline);
        string title = paper.Title;

        string[] seen = Headless.Run(() =>
        {
            var found = new List<string>();
            using PageWindow window = PageWindow.Show(session, paper.Id);
            Button more = window.Part<Button>("More");
            found.Add("More shown " + more.IsEffectivelyVisible);
            window.Click(more);
            Dispatcher.UIThread.RunJobs();
            MenuItem delete = ((MenuFlyout)more.Flyout!).Items.OfType<MenuItem>().Single(item => item.Name == "DeleteManuscript");
            found.Add("Delete on " + delete.IsEffectivelyEnabled + ", the page's command " + ReferenceEquals(delete.Command, window.Page.DeleteManuscriptCommand));
            delete.Command!.Execute(null);
            Assert.IsTrue(BoardWindow.WaitFor(() => window.Window.OwnedWindows.OfType<DeleteManuscriptWindow>().Any(), PageWindow.Limit), "The typed-word window did not open.");
            DeleteManuscriptWindow question = window.Window.OwnedWindows.OfType<DeleteManuscriptWindow>().Single();
            Dispatcher.UIThread.RunJobs();
            Button confirm = Part<Button>(question, "Delete");
            found.Add("Window \"" + question.Title + "\", Delete Manuscript on " + confirm.IsEffectivelyEnabled);
            Part<TextBox>(question, "Confirm").Text = "DELETE";
            Dispatcher.UIThread.RunJobs();
            confirm.Focus(NavigationMethod.Tab);
            PageWindow.KeyDown(question, Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => window.Board.Shell.Navigator.Current?.Page == PageKey.Board, PageWindow.Limit), "The Board did not show again.");
            Dispatcher.UIThread.RunJobs();
            found.Add("Window open " + question.IsVisible + ", notice " + window.Board.Shell.Notice);
            return found.ToArray();
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "More shown True",
                "Delete on True, the page's command True",
                "Window \"Delete Manuscript\", Delete Manuscript on False",
                "Window open False, notice Deleted \"" + title + "\".",
            },
            seen,
            string.Join(Environment.NewLine, seen));
        Assert.IsFalse(session.Manuscripts.Any(item => item.Id == paper.Id), "The record is still in the library.");
    }

    private static T Part<T>(Window window, string name)
        where T : Control =>
        window.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name)
        ?? throw new AssertFailedException($"The window has no {typeof(T).Name} named {name}.");

    private void WriteLibrary(params Manuscript[] manuscripts)
    {
        string data = Path.Combine(_root, "data");
        string managed = Path.Combine(_root, "library");
        Directory.CreateDirectory(data);
        Directory.CreateDirectory(managed);
        new AuthorLibraryRepository(data).Save(new AuthorLibraryData());
        new ManuscriptRepository(data, managed).Save([.. manuscripts]);
    }

    private async Task<DiskLibrarySession> LoadedSession()
    {
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, Papers.Today);
        Assert.IsTrue(await session.LoadAsync(CancellationToken.None), "The load was refused.");
        return session;
    }

    // The typed-word window answered by the test; the save question must
    // never be asked on a delete.
    private sealed class DeleteAnswers(bool confirm) : IPageInteractions
    {
        public List<string> Asked { get; } = [];

        public Task<SaveChoice> AskToSaveAsync(string title, string hint) =>
            throw new AssertFailedException($"The page asked to save '{title}' on a delete.");

        public Task<bool> ConfirmDeleteManuscriptAsync(string title)
        {
            Asked.Add(title);
            return Task.FromResult(confirm);
        }
    }
}
