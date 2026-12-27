using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Journals;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Journals;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Journals;

// The Journals page in the app's own window (#431), shown headless on the
// example written to the test's own folder: every part named for a screen
// reader in Light and in Dark, the panel's fields in today's order, the
// keyboard (Add Journal, Enter saves, Esc cancels), and Go to Journals from
// the Overview's chooser.
[TestClass]
public sealed class JournalsViewTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialJournalsView-" + Guid.NewGuid().ToString("N"));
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

    // The page on the example: its title (a level-1 heading), lines, search,
    // the four journals named for a screen reader, and, once one is
    // selected, the panel's fields in today's order with their names.
    [TestMethod]
    public void TheExampleShowsItsJournalsInLightAndDark()
    {
        foreach (ThemeVariant variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            using DiskLibrarySession session = OpenExample();
            Headless.Run(() =>
            {
                using BoardWindow window = BoardWindow.Show(session, variant);
                JournalsView view = ShowJournals(window);
                var page = (JournalsViewModel)view.DataContext!;

                Assert.AreEqual("Journals", Find<TextBlock>(view, "PageTitle").Text);
                Assert.AreEqual(1, AutomationProperties.GetHeadingLevel(Find<TextBlock>(view, "PageTitle")));
                Assert.AreEqual(JournalsViewModel.Intro, Find<TextBlock>(view, "IntroLine").Text);
                Assert.AreEqual("4 reusable journals.", Find<TextBlock>(view, "CountLine").Text);
                Assert.AreEqual(JournalsViewModel.SearchName, AutomationProperties.GetName(Find<TextBox>(view, "JournalSearch")));
                ListBox list = Find<ListBox>(view, "JournalList");
                Assert.AreEqual("Journals", AutomationProperties.GetName(list));
                List<ListBoxItem> rows = [.. list.GetVisualDescendants().OfType<ListBoxItem>()];
                Assert.HasCount(4, rows);
                StringAssert.StartsWith(AutomationProperties.GetName(rows[0]), "[Watch list] Fictional Open Psychology");
                Assert.IsTrue(Find<TextBlock>(view, "NothingLine").IsEffectivelyVisible);
                Assert.AreEqual(JournalsViewModel.NothingSelected, Find<TextBlock>(view, "NothingLine").Text);

                page.SelectedRow = page.Rows[0];
                Dispatcher.UIThread.RunJobs();
                Assert.IsTrue(Find<StackPanel>(view, "DetailFields").IsEffectivelyVisible);
                Assert.AreEqual(2, AutomationProperties.GetHeadingLevel(Find<TextBlock>(view, "DetailHeading")));
                Assert.AreEqual(JournalsViewModel.EditHeading, Find<TextBlock>(view, "DetailHeading").Text);
                Assert.AreEqual("Fictional Open Psychology", Find<TextBox>(view, "NameBox").Text);
                // The journal's own boxes: a requirement's or a metric's boxes
                // show only while its row is open (JournalRowsViewTests).
                List<string> order = [.. Find<StackPanel>(view, "DetailFields").GetVisualDescendants().OfType<TextBox>().Where(box => box.IsEffectivelyVisible).Select(box => AutomationProperties.GetName(box) ?? string.Empty)];
                CollectionAssert.AreEqual(
                    new[] { "Journal name", "Publisher", "ISSNs", "Homepage URL", "Aims and scope", "Author instructions", "Editorial board", "Submission portal", "Notes" },
                    order);
                Assert.IsTrue(Find<CheckBox>(view, "WatchListBox").IsChecked == true);
                Assert.IsTrue(Find<Button>(view, "SaveJournal").IsEffectivelyEnabled);
                Assert.IsTrue(Find<Button>(view, "AddJournal").IsEffectivelyEnabled);
                return true;
            });
        }
    }

    // The keyboard: Add Journal puts it in the name; Enter in a one-line box
    // saves, and a missing name keeps it there with today's words; Esc closes
    // a new journal nothing was entered in, and asks before it drops one.
    [TestMethod]
    public void TheKeyboardAddsSavesAndCancels()
    {
        using DiskLibrarySession session = OpenExample();
        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            JournalsView view = ShowJournals(window);
            var page = (JournalsViewModel)view.DataContext!;

            window.Click(Find<Button>(view, "AddJournal"));
            Dispatcher.UIThread.RunJobs();
            TextBox name = Find<TextBox>(view, "NameBox");
            Assert.AreSame(name, window.Focused(), "Add Journal puts the keyboard in the name.");
            Assert.AreEqual(JournalsViewModel.AddHeading, Find<TextBlock>(view, "DetailHeading").Text);

            Find<TextBox>(view, "PublisherBox").Focus(NavigationMethod.Tab);
            Keyboard.Type(window.Window, "A Press");
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual("Enter a journal name.", Find<TextBlock>(view, "NameProblem").Text);
            Assert.IsTrue(Find<TextBlock>(view, "NameProblem").IsEffectivelyVisible);
            Assert.AreSame(name, window.Focused(), "Save gives the keyboard to the field it stopped on.");
            Assert.IsFalse(Find<ListBox>(view, "JournalList").IsEffectivelyEnabled, "The list waits while the panel holds edits.");

            window.Press(Key.Escape);
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(page.IsAdding, "Esc keeps a new journal that holds something.");
            Assert.AreEqual("A Press", Find<TextBox>(view, "PublisherBox").Text);
            Assert.AreSame(name, window.Focused(), "Esc leaves the keyboard where it was.");
            DiscardInNotice(window);
            Assert.IsFalse(page.IsAdding, "Discard drops it.");
            Assert.IsTrue(Find<ListBox>(view, "JournalList").IsEffectivelyEnabled);
            Assert.AreSame(Find<Button>(view, "AddJournal"), window.Focused(), "The panel closed, so the keyboard is on Add Journal.");

            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(page.IsAdding);
            Assert.AreSame(name, window.Focused());
            window.Press(Key.Escape);
            Dispatcher.UIThread.RunJobs();
            Assert.IsFalse(page.IsAdding, "Esc closes a new journal nothing was entered in.");
            Assert.AreSame(Find<Button>(view, "AddJournal"), window.Focused());

            page.SelectedRow = page.Rows.Single(row => row.Text == "Fictional Assessment Quarterly");
            Dispatcher.UIThread.RunJobs();
            TextBox notes = Find<TextBox>(view, "PublisherBox");
            notes.Focus(NavigationMethod.Tab);
            notes.SelectAll();
            Keyboard.Type(window.Window, "Society Two");
            window.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => !session.IsWorking && !page.IsSaving && !page.Editor.IsEdited, TimeSpan.FromSeconds(30)), "Enter saved the journal.");
            Assert.AreEqual("Society Two", session.AuthorLibrary!.Journals.Single(journal => journal.Name == "Fictional Assessment Quarterly").Publisher);
            return true;
        });
    }

    // The notice's Discard, with the keyboard.
    internal static void DiscardInNotice(BoardWindow window)
    {
        Control notice = window.Window.GetVisualDescendants().OfType<Control>().Single(control =>
            control.IsEffectivelyVisible && AutomationProperties.GetAutomationId(control) == "Notice." + JournalsViewModel.UnsavedNoticeKey);
        notice.GetVisualDescendants().OfType<Button>().Single(button => AutomationProperties.GetName(button) == JournalsViewModel.DiscardActionLabel).Focus(NavigationMethod.Tab);
        window.Press(Key.Enter);
        Dispatcher.UIThread.RunJobs();
    }

    // Go to Journals under the Overview's open chooser opens the Journals
    // page through the frame, as Manage Journals... opened today's window.
    [TestMethod]
    public void GoToJournalsOpensTheJournalsPage()
    {
        using DiskLibrarySession session = OpenExample();
        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            Task<bool> go = window.Shell.Navigator.GoAsync(PageRequest.ManuscriptAt(session.Manuscripts[0].Id));
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(go.IsCompletedSuccessfully && go.Result, "The manuscript page showed.");
            var manuscript = (PaperRoute.ViewModels.ManuscriptPage.ManuscriptEditorViewModel)window.Shell.CurrentPage!;
            PaperRoute.ViewModels.ManuscriptPage.Overview.OverviewSection overview = manuscript.Sections.OfType<PaperRoute.ViewModels.ManuscriptPage.Overview.OverviewSection>().Single();

            overview.Chooser.OpenCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Button button = window.Window.GetVisualDescendants().OfType<Button>().Single(candidate => candidate.Name == "GoToJournals" && candidate.IsEffectivelyVisible);
            Assert.AreEqual(PaperRoute.ViewModels.ManuscriptPage.Overview.OverviewSection.GoToJournalsText, button.Content);
            window.Click(button);
            Assert.IsTrue(BoardWindow.WaitFor(() => window.Shell.CurrentPage is JournalsViewModel, TimeSpan.FromSeconds(10)), "Go to Journals opened the page.");
            return true;
        });
    }

    // Go to Journals with an unsaved edit on the manuscript: the page's leave
    // question asks first, as today's Manage Journals... never left the
    // manuscript unasked; Cancel keeps the manuscript and its edit, No drops
    // the edit and opens the Journals page.
    [TestMethod]
    public void GoToJournalsAsksFirstWhenTheManuscriptHasUnsavedEdits()
    {
        using DiskLibrarySession session = OpenExample();
        ManuscriptPipeline.Models.Manuscript paper = session.Manuscripts.FirstOrDefault(manuscript =>
            manuscript.Location == ManuscriptPipeline.Models.ManuscriptLocation.Pipeline &&
            manuscript.CurrentStage is ManuscriptPipeline.Models.PaperStage.Idea or ManuscriptPipeline.Models.PaperStage.Draft &&
            !string.IsNullOrWhiteSpace(manuscript.Title))
            ?? throw new AssertFailedException("The example has no Pipeline manuscript at Idea or Draft.");
        string title = paper.Title;

        (string afterCancel, bool editKept, bool asked, string afterNo) = Headless.Run(() =>
        {
            using ManuscriptPage.PageWindow window = ManuscriptPage.PageWindow.Show(session, paper.Id);
            window.TypeInTitle(" edited");
            PaperRoute.ViewModels.ManuscriptPage.Overview.OverviewSection overview = window.Page.Sections.OfType<PaperRoute.ViewModels.ManuscriptPage.Overview.OverviewSection>().Single();

            Button GoToJournals()
            {
                if (!overview.Chooser.IsOpen)
                {
                    overview.Chooser.OpenCommand.Execute(null);
                    Dispatcher.UIThread.RunJobs();
                }

                return window.Window.GetVisualDescendants().OfType<Button>().Single(candidate => candidate.Name == "GoToJournals" && candidate.IsEffectivelyVisible);
            }

            window.Click(GoToJournals());
            bool asked = window.WaitForQuestion() is not null;
            window.Answer(Key.C);
            string afterCancel = window.Board.Shell.Navigator.Current?.Page.ToString() ?? "nothing";
            bool editKept = window.Page.HasUnsavedWork && (window.TitleBox.Text ?? string.Empty).EndsWith(" edited", StringComparison.Ordinal);

            window.Click(GoToJournals());
            window.Answer(Key.N);
            BoardWindow.WaitFor(() => window.Board.Shell.Navigator.CurrentPage is JournalsViewModel, ManuscriptPage.PageWindow.Limit);
            return (afterCancel, editKept, asked, window.Board.Shell.Navigator.Current?.Page.ToString() ?? "nothing");
        });

        Assert.IsTrue(asked, "Go to Journals left the manuscript without asking.");
        Assert.AreEqual("Manuscript", afterCancel, "Cancel left the manuscript.");
        Assert.IsTrue(editKept, "Cancel lost the edit.");
        Assert.AreEqual("Journals", afterNo, "No did not open the Journals page.");
        Assert.AreEqual(title, session.Manuscripts.Single(manuscript => manuscript.Id == paper.Id).Title, "No saved the edit.");
    }

    // The example, written to this test's folder and read through the
    // trial's session on the test thread, before any window is made.
    private DiskLibrarySession OpenExample()
    {
        string root = Path.Combine(_root, "example-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        LargeLibraryFixture.WriteExample(root);
        var session = new DiskLibrarySession(
            Path.Combine(root, "data"),
            Path.Combine(root, "library"),
            root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    // The Journals page, opened as the rail opens it.
    private static JournalsView ShowJournals(BoardWindow window)
    {
        Task<bool> go = window.Shell.Navigator.GoAsync(PageRequest.ForPage(PageKey.Journals));
        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(go.IsCompletedSuccessfully && go.Result, "The navigator showed the Journals page.");
        return window.Window.GetVisualDescendants().OfType<JournalsView>().Single(view => view.IsEffectivelyVisible);
    }

    private static T Find<T>(JournalsView view, string name)
        where T : Control =>
        view.FindControl<T>(name) ?? throw new AssertFailedException($"The Journals page has no {typeof(T).Name} named {name}.");
}
