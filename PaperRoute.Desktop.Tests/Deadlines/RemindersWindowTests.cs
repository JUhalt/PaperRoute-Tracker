using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Deadlines;
using PaperRoute.Desktop.Deadlines.Reminders;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Deadlines;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Deadlines;

// The reminders and publication matches in the window, on a copy of the
// example written to the test's own folder (#432, build 17, DEADLINEREMIND):
// the add row and the row's editor by keyboard, in Light and Dark, with
// every field named for a screen reader; and add, edit, delete, Mark
// Published and Ignore Match saved through the trial's session and read
// back by a new session from the folder.
[TestClass]
public sealed class RemindersWindowTests : StorageCheckedTests
{
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(30);

    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialRemindersWindow-" + Guid.NewGuid().ToString("N"));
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

    // + Add Reminder by keyboard: Enter opens the add row with the keyboard
    // on the manuscript; Save with no description shows the problem beside
    // its field and takes the keyboard there; Enter in the description
    // saves, the row closes and the keyboard is back on + Add Reminder. A new
    // session reads the reminder from the folder. Light and Dark pictures.
    [TestMethod]
    public void TheAddRowWorksByKeyboardAndIsSaved()
    {
        foreach ((ThemeVariant variant, string picture) in new[] { (ThemeVariant.Light, "deadlines-add-reminder-light"), (ThemeVariant.Dark, "deadlines-add-reminder-dark") })
        {
            string root = WriteExample();
            using (DiskLibrarySession session = Open(root))
            {
                Headless.Run(() =>
                {
                    using BoardWindow window = BoardWindow.Show(session, variant);
                    DeadlinesView view = ShowDeadlines(window);
                    var page = (DeadlinesViewModel)view.DataContext!;
                    int reminders = session.Manuscripts.Sum(manuscript => manuscript.Reminders.Count);

                    Button add = Find<Button>(view, "AddReminder");
                    Assert.IsTrue(add.IsEffectivelyEnabled);
                    add.Focus(NavigationMethod.Tab);
                    window.Press(Key.Enter);
                    Dispatcher.UIThread.RunJobs();
                    Assert.IsTrue(page.IsAdding, "Enter opened the add row.");
                    ReminderEditorView editor = Find<ReminderEditorView>(view, "AddEditor");
                    Assert.IsTrue(editor.IsEffectivelyVisible);
                    ComboBox manuscript = Part<ComboBox>(editor, "ReminderManuscript");
                    Assert.AreSame(manuscript, window.Focused(), "The keyboard went to the manuscript.");

                    foreach ((string name, string label) in new[] { ("ReminderManuscript", "Manuscript"), ("ReminderDueDate", "Due date"), ("ReminderTitle", "Reminder"), ("ReminderNotes", "Notes"), ("ReminderSave", "Add Reminder") })
                    {
                        Assert.AreEqual(label, AutomationProperties.GetName(Part<Control>(editor, name)), $"{name} has no screen-reader name.");
                    }

                    Button save = Part<Button>(editor, "ReminderSave");
                    save.Focus(NavigationMethod.Tab);
                    window.Press(Key.Enter);
                    Dispatcher.UIThread.RunJobs();
                    TextBlock problem = Part<TextBlock>(editor, "ReminderProblem");
                    Assert.IsTrue(problem.IsEffectivelyVisible);
                    Assert.AreEqual("Enter a short reminder description.", problem.Text);
                    TextBox title = Part<TextBox>(editor, "ReminderTitle");
                    Assert.AreSame(title, window.Focused(), "The keyboard went to the field with the problem.");
                    Assert.AreEqual(reminders, session.Manuscripts.Sum(manuscript => manuscript.Reminders.Count), "Nothing was added.");

                    Easing.WaitUntilSteady(window.Window);
                    Pictures.Save(window.Window, picture, TestContext);

                    title.Text = "Send the proofs back";
                    Part<TextBox>(editor, "ReminderNotes").Text = "Before Friday.";
                    title.Focus(NavigationMethod.Tab);
                    window.Press(Key.Enter);
                    Assert.IsTrue(BoardWindow.WaitFor(() => !page.IsAdding && !session.IsWorking, s_limit), "Enter saved and closed the add row.");
                    Dispatcher.UIThread.RunJobs();
                    StringAssert.StartsWith(window.Shell.Notice, "Saved locally - ");
                    Assert.AreSame(add, window.Focused(), "The keyboard is back on + Add Reminder.");
                    Assert.IsTrue(page.Rows.Any(row => row.Title == "Send the proofs back"));
                    return true;
                });
            }

            using DiskLibrarySession again = Open(root);
            ManuscriptReminder added = again.Manuscripts.SelectMany(manuscript => manuscript.Reminders).Single(reminder => reminder.Title == "Send the proofs back");
            Assert.AreEqual("Before Friday.", added.Notes);
            Assert.AreEqual(LargeLibraryFixture.Today.AddDays(7), added.DueDate, "A week from the session's day.");
        }
    }

    // Edit Reminder... from the row's menu opens the editor inside the row,
    // keyboard on the due date (the manuscript is off); Esc closes it with
    // nothing changed and the keyboard back on the row; edited and saved by
    // Enter in the date field, then Delete Reminder... answered Yes; a new session reads both back.
    [TestMethod]
    public void EditAndDeleteInTheRowAreSavedAndReadBack()
    {
        string root = WriteExample();
        Guid editedId = Guid.Empty;
        Guid deletedId = Guid.Empty;
        using (DiskLibrarySession session = Open(root))
        {
            Headless.Run(() =>
            {
                using BoardWindow window = BoardWindow.Show(session);
                window.Shell.WindowDialogs = new AnswerYes();
                DeadlinesView view = ShowDeadlines(window);
                var page = (DeadlinesViewModel)view.DataContext!;

                DeadlineRowViewModel letter = page.Rows.Single(row => row.Title == "Draft the cover letter");
                editedId = letter.Item.ReminderId!.Value;
                Run(letter.Action(DeadlineActionKind.EditReminder).RunCommand.ExecuteAsync(null));
                Dispatcher.UIThread.RunJobs();
                DeadlineRowView rowView = RowView(view, "Draft the cover letter");
                ReminderEditorView editor = rowView.GetVisualDescendants().OfType<ReminderEditorView>().Single(candidate => candidate.IsEffectivelyVisible);
                Assert.IsFalse(Part<ComboBox>(editor, "ReminderManuscript").IsEffectivelyEnabled, "The manuscript is shown, off.");
                Assert.AreSame(Part<CalendarDatePicker>(editor, "ReminderDueDate"), FocusedPicker(window), "The keyboard went to the due date.");
                window.Press(Key.Escape);
                Dispatcher.UIThread.RunJobs();
                Assert.IsFalse(page.Rows.Single(row => row.Title == "Draft the cover letter").IsEditing, "Esc closed the editor.");
                Assert.IsInstanceOfType<DeadlineRowView>(window.Focused(), "The keyboard is back on the row.");

                Run(page.Rows.Single(row => row.Title == "Draft the cover letter").Action(DeadlineActionKind.EditReminder).RunCommand.ExecuteAsync(null));
                Dispatcher.UIThread.RunJobs();
                editor = RowView(view, "Draft the cover letter").GetVisualDescendants().OfType<ReminderEditorView>().Single(candidate => candidate.IsEffectivelyVisible);
                Part<TextBox>(editor, "ReminderTitle").Text = "Draft the cover letter, second pass";
                TextBox date = Part<CalendarDatePicker>(editor, "ReminderDueDate").GetVisualDescendants().OfType<TextBox>().First();
                Assert.IsTrue(date.Focus(NavigationMethod.Tab), "The date field takes the keyboard.");
                date.Text = "10/19/2026";
                window.Press(Key.Enter);
                Assert.IsTrue(BoardWindow.WaitFor(() => page.Rows.Any(row => row.Title == "Draft the cover letter, second pass") && !session.IsWorking, s_limit), "The edit was saved.");

                DeadlineRowViewModel pilot = page.Rows.Single(row => row.Title == "Outline the pilot study");
                deletedId = pilot.Item.ReminderId!.Value;
                Run(pilot.Action(DeadlineActionKind.DeleteReminder).RunCommand.ExecuteAsync(null));
                Assert.IsTrue(BoardWindow.WaitFor(() => !session.IsWorking, s_limit));
                Dispatcher.UIThread.RunJobs();
                Assert.IsFalse(page.Rows.Any(row => row.Title == "Outline the pilot study"), "The deleted reminder left the list.");
                return true;
            });
        }

        using DiskLibrarySession again = Open(root);
        List<ManuscriptReminder> reminders = [.. again.Manuscripts.SelectMany(manuscript => manuscript.Reminders)];
        ManuscriptReminder edited = reminders.Single(reminder => reminder.Id == editedId);
        Assert.AreEqual("Draft the cover letter, second pass", edited.Title);
        Assert.AreEqual(LargeLibraryFixture.Today.AddDays(3), edited.DueDate);
        Assert.IsFalse(reminders.Any(reminder => reminder.Id == deletedId), "The deletion was written to the disk.");
    }

    // A possible publication on the example (added in memory, as a check
    // would): Mark Published... opens in the row with "PaperRoute will:" and
    // its changes, Mark Published saves, and Ignore Match on a second one
    // hides it; a new session reads both back.
    [TestMethod]
    public void MarkPublishedAndIgnoreAreSavedAndReadBack()
    {
        string root = WriteExample();
        Guid markedId = Guid.Empty;
        Guid ignoredId = Guid.Empty;
        using (DiskLibrarySession session = Open(root))
        {
            List<Manuscript> eligible = [.. session.Manuscripts.Where(manuscript => manuscript.Location == ManuscriptLocation.Pipeline && manuscript.CurrentStage != PaperStage.Published)];
            Assert.IsGreaterThanOrEqualTo(2, eligible.Count, "The example has two manuscripts a match may be offered for.");
            Manuscript marked = eligible[0];
            Manuscript ignored = eligible[1];
            markedId = marked.Id;
            ignoredId = ignored.Id;
            marked.PublicationMatches.Add(new PublicationMatch { Title = marked.Title, Journal = "Journal of Found Papers", Doi = "10.5555/marked", PublishedDate = LargeLibraryFixture.Today.AddDays(-10) });
            ignored.PublicationMatches.Add(new PublicationMatch { Title = ignored.Title, Journal = "Journal of Other Papers", Url = "https://example.org/other" });

            Headless.Run(() =>
            {
                using BoardWindow window = BoardWindow.Show(session, ThemeVariant.Light);
                DeadlinesView view = ShowDeadlines(window);
                var page = (DeadlinesViewModel)view.DataContext!;

                DeadlineRowViewModel found = page.Rows.Single(row => row.Title == "May have been published in Journal of Found Papers");
                Run(found.Action(DeadlineActionKind.MarkPublished).RunCommand.ExecuteAsync(null));
                Dispatcher.UIThread.RunJobs();
                MarkPublishedView marking = RowView(view, found.Title).GetVisualDescendants().OfType<MarkPublishedView>().Single(candidate => candidate.IsEffectivelyVisible);
                Assert.AreEqual("PaperRoute will:", Part<TextBlock>(marking, "MarkWillChange").Text);
                Assert.IsGreaterThan(0, Part<ItemsControl>(marking, "MarkChanges").ItemCount, "Its changes are listed.");
                Button mark = Part<Button>(marking, "MarkPublish");
                Assert.AreSame(mark, window.Focused(), "The keyboard went to Mark Published.");
                Assert.AreEqual("Mark Published", AutomationProperties.GetName(mark));
                Easing.WaitUntilSteady(window.Window);
                Pictures.Save(window.Window, "deadlines-mark-published-light", TestContext);

                window.Press(Key.Enter);
                Assert.IsTrue(BoardWindow.WaitFor(() => !page.Rows.Any(row => row.Title == found.Title) && !session.IsWorking, s_limit), "Mark Published saved and the match left the list.");
                Assert.AreEqual(PublicationWords.Marked(PublicationWords.TitleOf(marked)), window.Shell.Notice);

                DeadlineRowViewModel other = page.Rows.Single(row => row.Title == "May have been published in Journal of Other Papers");
                Run(other.Action(DeadlineActionKind.IgnoreMatch).RunCommand.ExecuteAsync(null));
                Assert.IsTrue(BoardWindow.WaitFor(() => !session.IsWorking, s_limit));
                Dispatcher.UIThread.RunJobs();
                Assert.IsFalse(page.Rows.Any(row => row.Kind == DeadlineKind.Publication), "Ignore hid the match.");
                return true;
            });
        }

        using DiskLibrarySession again = Open(root);
        Manuscript published = again.Manuscripts.Single(manuscript => manuscript.Id == markedId);
        Assert.AreEqual(PaperStage.Published, published.CurrentStage);
        Assert.AreEqual(ManuscriptLocation.Published, published.Location);
        Assert.AreEqual("10.5555/marked", published.Metadata.Doi);
        Assert.AreEqual(PublicationMatchStatus.Confirmed, published.PublicationMatches.Single().Status);
        Assert.AreEqual(PublicationMatchStatus.Ignored, again.Manuscripts.Single(manuscript => manuscript.Id == ignoredId).PublicationMatches.Single().Status);
    }

    // Answers Yes to every question; the calendar's picker is not asked here.
    private sealed class AnswerYes : IWindowDialogs
    {
        public Task<int> AskAsync(WindowQuestion question) => Task.FromResult(0);
    }

    private static void Run(Task task) =>
        Assert.IsTrue(BoardWindow.WaitFor(() => task.IsCompleted, s_limit) && task.IsCompletedSuccessfully, "The action ended.");

    // The date field's own text box takes the keyboard inside the picker.
    private static CalendarDatePicker? FocusedPicker(BoardWindow window) =>
        window.Focused() as CalendarDatePicker
        ?? (window.Focused() as Avalonia.Visual)?.GetVisualAncestors().OfType<CalendarDatePicker>().FirstOrDefault();

    private static DeadlinesView ShowDeadlines(BoardWindow window)
    {
        Task<bool> go = window.Shell.Navigator.GoAsync(PageRequest.ForPage(PageKey.Deadlines));
        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(go.IsCompletedSuccessfully && go.Result, "The navigator showed the Deadlines page.");
        return window.Window.GetVisualDescendants().OfType<DeadlinesView>().Single(view => view.IsEffectivelyVisible);
    }

    private static DeadlineRowView RowView(DeadlinesView view, string title) =>
        Find<ItemsControl>(view, "EntriesList").GetVisualDescendants().OfType<DeadlineRowView>().Single(row => ((DeadlineRowViewModel)row.DataContext!).Title == title);

    private static T Find<T>(DeadlinesView view, string name)
        where T : Control =>
        view.FindControl<T>(name) ?? throw new AssertFailedException($"The Deadlines page has no {typeof(T).Name} named {name}.");

    private static T Part<T>(Control control, string name)
        where T : Control =>
        control.FindControl<T>(name) ?? throw new AssertFailedException($"{control.GetType().Name} has no {typeof(T).Name} named {name}.");

    private string WriteExample()
    {
        string root = Path.Combine(_root, "example-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        LargeLibraryFixture.WriteExample(root);
        return root;
    }

    private static DiskLibrarySession Open(string root)
    {
        var session = new DiskLibrarySession(Path.Combine(root, "data"), Path.Combine(root, "library"), root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Assert.HasCount(7, session.Manuscripts);
        return session;
    }
}
