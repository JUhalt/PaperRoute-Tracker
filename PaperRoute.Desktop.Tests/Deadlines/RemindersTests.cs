using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Journals;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Deadlines;
using PaperRoute.ViewModels.Deadlines.Reminders;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using static PaperRoute.Desktop.Tests.Board.Papers;

namespace PaperRoute.Desktop.Tests.Deadlines;

// The Deadlines page's reminders, calendar export and publication matches
// without a window (#432, build 17, DEADLINEREMIND). Each test names the
// Windows Forms code it pins: Forms\ReminderEditForm.vb, Form1.Deadlines.vb,
// Form1.Publications.vb and Forms\MarkPublishedForm.vb. The page is made over
// the tests' navigator (a library held in memory, fake pages) under the
// fixed day Papers.Today (Friday, October 16, 2026).
[TestClass]
public sealed class RemindersTests : StorageCheckedTests
{
    private static readonly Guid s_reminderId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid s_submissionId = new("22222222-2222-2222-2222-222222222222");
    private static readonly Guid s_matchId = new("33333333-3333-3333-3333-333333333333");
    private static readonly Guid s_pilotId = new("44444444-4444-4444-4444-444444444444");

    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialReminders-" + Guid.NewGuid().ToString("N"));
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

    // A follow-up four days overdue, a reminder due today (fixed Id, notes
    // with a comma), a reminder in three days, a manuscript with no title, a
    // reminder done yesterday, and a possible publication.
    private static Manuscript[] Library()
    {
        Manuscript waiting = Waiting("Waiting paper", 60);
        waiting.Submissions[0].Id = s_submissionId;
        waiting.Submissions[0].JournalName = "Journal of Tests";
        waiting.Submissions[0].FollowUpDate = Today.AddDays(-4);

        Manuscript letter = Paper("Letter paper");
        letter.Reminders.Add(new ManuscriptReminder { Id = s_reminderId, Title = "Draft the cover letter", DueDate = Today, Notes = "Ask Sam, then send" });
        letter.Reminders.Add(new ManuscriptReminder { Title = "Thank the reviewers", DueDate = Today.AddDays(-20), IsCompleted = true, CompletedDate = Today.AddDays(-1) });

        Manuscript pilot = Paper("pilot paper");
        pilot.Reminders.Add(new ManuscriptReminder { Id = s_pilotId, Title = "Outline the pilot study", DueDate = Today.AddDays(3) });

        Manuscript untitled = Paper("   ");

        Manuscript found = Paper("Found paper", PaperStage.Submitted, journal: "Old Journal");
        found.PublicationMatches.Add(new PublicationMatch
        {
            Id = s_matchId,
            Title = "Found paper",
            Journal = "New Journal",
            PublishedDate = Today.AddDays(-30),
            Doi = "10.1234/found",
            Volume = "12",
            Source = PublicationMatchSource.Title,
        });
        return [waiting, letter, pilot, untitled, found];
    }

    private sealed class Harness
    {
        public Harness(params Manuscript[] manuscripts)
        {
            Session = new MemorySession(manuscripts, Today);
            Catalog = new PageCatalog(PageCatalog.Standard.Rows.Select(row => row.Key == PageKey.Deadlines ? row : row with { Make = _ => new FakePage(row.Key) }));
            Log = new NoticeLog(Dialogs);
            Navigator = new Navigator(Catalog, Session, Log, new QueuedUiDispatcher(), new ManualDebouncer());
            Page = new DeadlinesViewModel(Navigator.Services) { Platform = Launcher };
        }

        public MemorySession Session { get; }

        public PageCatalog Catalog { get; }

        public FakeDialogs Dialogs { get; } = new();

        public NoticeLog Log { get; }

        public Navigator Navigator { get; }

        public DeadlinesViewModel Page { get; }

        public RecordingLauncher Launcher { get; } = new();

        public void Show() => Page.Shown(PageRequest.ForPage(PageKey.Deadlines));

        public DeadlineRowViewModel Row(string title) => Page.Rows.Single(row => row.Title == title);

        public Manuscript Manuscript(string title) => Session.Library.Single(manuscript => manuscript.Title == title);

        public void Run(string title, DeadlineActionKind kind) => Wait(Row(title).Action(kind).RunCommand.ExecuteAsync(null));

        // A writable library whose saves answer as given.
        public Harness Saving(SaveOutcome answer)
        {
            Session.Writable();
            Session.SaveAnswer = answer;
            return this;
        }

        public static void Wait(Task task)
        {
            Assert.IsTrue(task.IsCompleted, "The command waited for something no test gives.");
            task.GetAwaiter().GetResult();
        }
    }

    // Notices, and the window's dialogs as a test answers them.
    private sealed class NoticeLog(IWindowDialogs dialogs) : IInteractions
    {
        public List<string> Notices { get; } = [];

        public IWindowDialogs Dialogs { get; } = dialogs;

        public string Last => Notices.Count > 0 ? Notices[^1] : string.Empty;

        public void Notice(string text) => Notices.Add(text);

        // The standing notices in the strip now, by key.
        public Dictionary<string, StandingNotice> Standing { get; } = [];

        public void Show(StandingNotice notice) => Standing[notice.Key] = notice;

        public void Withdraw(string key) => Standing.Remove(key);
    }

    // Answers every question with one choice and the calendar's picker with
    // one path, and keeps what was asked.
    private sealed class FakeDialogs : IWindowDialogs
    {
        public int Answer { get; set; } = 1;

        public string? CalendarPath { get; set; }

        public Exception? PickerFault { get; set; }

        public List<WindowQuestion> Asked { get; } = [];

        public List<string> SuggestedNames { get; } = [];

        public Task<int> AskAsync(WindowQuestion question)
        {
            Asked.Add(question);
            return Task.FromResult(Answer);
        }

        public Task<string?> ChooseCalendarFileAsync(string suggestedName)
        {
            SuggestedNames.Add(suggestedName);
            return PickerFault is { } fault ? Task.FromException<string?>(fault) : Task.FromResult(CalendarPath);
        }
    }

    // ReminderEditForm.BuildInterface and LoadValues (:78-346), as the add
    // row: today's heading, labels and buttons; every manuscript by title,
    // one with no title as "(Untitled manuscript)"; the manuscript of the
    // row the keyboard is on (Form1.Deadlines.vb:512-516), else the first;
    // a week from today; nothing typed.
    [TestMethod]
    public void TheAddRowOpensOnTheKeyboardsRowWithTodaysDefaults()
    {
        var harness = new Harness(Library()).Saving(SaveOutcome.Saved(null));
        harness.Show();
        DeadlinesViewModel page = harness.Page;
        Assert.IsTrue(page.AddReminderCommand.CanExecute(null));

        page.MakeCurrent(harness.Row("Outline the pilot study"));
        page.AddReminderCommand.Execute(null);
        ReminderEditorViewModel adding = page.Adding ?? throw new AssertFailedException("The add row did not open.");
        Assert.IsTrue(page.IsAdding);
        Assert.AreEqual("Add Reminder", adding.Heading);
        CollectionAssert.AreEqual(new[] { "Manuscript", "Due date", "Reminder", "Notes" }, new[] { adding.ManuscriptLabel, adding.DueDateLabel, adding.ReminderLabel, adding.NotesLabel });
        Assert.AreEqual("Add Reminder", adding.SaveText);
        Assert.AreEqual("Cancel", adding.CancelText);
        CollectionAssert.AreEqual(
            new[] { "(Untitled manuscript)", "Found paper", "Letter paper", "pilot paper", "Waiting paper" },
            adding.Manuscripts.Select(option => option.Name).ToArray(),
            "By title, case ignored; blanks first, as today's OrderBy put them.");
        Assert.AreEqual("pilot paper", adding.SelectedManuscript?.Name, "The keyboard's row chooses the manuscript.");
        Assert.IsTrue(adding.CanChooseManuscript);
        Assert.AreEqual(Today.AddDays(7), adding.DueDate);
        Assert.AreEqual(string.Empty, adding.ReminderText);
        Assert.AreEqual(string.Empty, adding.Notes);

        adding.CancelCommand.Execute(null);
        Assert.IsNull(page.Adding, "Cancel closed the add row.");
        var bare = new Harness(Paper("B paper"), Paper("a paper")).Saving(SaveOutcome.Saved(null));
        bare.Show();
        Assert.IsNull(bare.Page.Current, "Nothing is listed.");
        bare.Page.AddReminderCommand.Execute(null);
        Assert.AreEqual("a paper", bare.Page.Adding?.SelectedManuscript?.Name, "With no row chosen, the first.");
        Assert.AreEqual(0, harness.Session.SavesAsked + bare.Session.SavesAsked, "Opening and Cancel save nothing.");
    }

    // SaveReminder (:376-444) with AddDeadlineReminder (Form1.Deadlines.vb:
    // 505-532): the reminder, its description and notes trimmed and its
    // date's day, goes on the chosen manuscript, the library is saved at
    // once and the row shows; the add row closes. The save's line is the one
    // said (today's add left no line of its own).
    [TestMethod]
    public void AddSavesTheReminderOnItsManuscriptAtOnce()
    {
        var harness = new Harness(Library()).Saving(SaveOutcome.Saved(null));
        harness.Show();
        harness.Page.AddReminderCommand.Execute(null);
        ReminderEditorViewModel adding = harness.Page.Adding!;
        adding.SelectedManuscript = adding.Manuscripts.Single(option => option.Name == "Letter paper");
        adding.DueDate = Today.AddDays(2).AddHours(15);
        adding.ReminderText = "  Ask for the proofs  ";
        adding.Notes = "  By phone.  ";

        Harness.Wait(adding.SaveCommand.ExecuteAsync(null));

        ManuscriptReminder added = harness.Manuscript("Letter paper").Reminders[^1];
        Assert.AreEqual("Ask for the proofs", added.Title);
        Assert.AreEqual("By phone.", added.Notes);
        Assert.AreEqual(Today.AddDays(2), added.DueDate, "The date's day.");
        Assert.IsFalse(added.IsCompleted);
        Assert.IsNull(added.CompletedDate);
        Assert.AreNotEqual(Guid.Empty, added.Id);
        Assert.AreEqual(1, harness.Session.SavesAsked, "Saved at once.");
        Assert.IsNull(harness.Page.Adding, "The add row closed.");
        Assert.IsTrue(harness.Page.Rows.Any(row => row.Title == "Ask for the proofs"), "The new reminder is listed.");
        StringAssert.StartsWith(harness.Log.Last, "Saved locally - ");
    }

    // The two checks of SaveReminder (:380-412), now beside their fields (map
    // rows 161, 162): no manuscript, and no description; the keyboard goes to
    // the first field with a problem; nothing is saved. A problem goes as
    // its field is put right.
    [TestMethod]
    public void ProblemsShowBesideTheFieldsAndNothingIsSaved()
    {
        var harness = new Harness(Library()).Saving(SaveOutcome.Saved(null));
        harness.Show();
        harness.Page.AddReminderCommand.Execute(null);
        ReminderEditorViewModel adding = harness.Page.Adding!;
        var shown = new List<string>();
        adding.ProblemShown += (_, field) => shown.Add(field);
        Assert.IsFalse(adding.HasManuscriptProblem || adding.HasReminderProblem, "No problem before Save.");

        adding.SelectedManuscript = null;
        adding.ReminderText = "   ";
        Harness.Wait(adding.SaveCommand.ExecuteAsync(null));
        Assert.AreEqual("Select a manuscript for this reminder.", adding.ManuscriptProblem);
        Assert.AreEqual("Enter a short reminder description.", adding.ReminderProblem);
        CollectionAssert.AreEqual(new[] { "Manuscript" }, shown, "The keyboard goes to the manuscript first.");
        Assert.AreEqual(0, harness.Session.SavesAsked);
        Assert.AreSame(adding, harness.Page.Adding, "The add row stays open.");

        adding.SelectedManuscript = adding.Manuscripts[1];
        Assert.IsFalse(adding.HasManuscriptProblem, "Choosing a manuscript puts it right.");
        Harness.Wait(adding.SaveCommand.ExecuteAsync(null));
        CollectionAssert.AreEqual(new[] { "Manuscript", "Reminder" }, shown, "Then the description.");
        adding.ReminderText = "Something";
        Assert.IsFalse(adding.HasReminderProblem);

        adding.DueDate = null;
        Assert.IsFalse(adding.SaveCommand.CanExecute(null), "An empty date field has no date to save.");
        Assert.AreEqual(0, harness.Session.SavesAsked);
    }

    // Add a manuscript before creating a reminder (Form1.Deadlines.vb:507-510;
    // map row 13, "not needed"): + Add Reminder is off and says so.
    [TestMethod]
    public void AddReminderIsOffWithNoManuscript()
    {
        var harness = new Harness().Saving(SaveOutcome.Saved(null));
        harness.Show();
        Assert.IsFalse(harness.Page.AddReminderCommand.CanExecute(null));
        Assert.AreEqual("Add a manuscript before creating a reminder.", harness.Page.AddReminderWhyOff);
        Assert.AreEqual("Add a manuscript before creating a reminder.", harness.Page.AddReminderTip);
    }

    // EditDeadlineReminder (:535-558) and ReminderEditForm's edit mode: the
    // reminder's values, its manuscript shown but off, "Save Changes"; saved
    // in the old one's place with its Id and done state, at once.
    [TestMethod]
    public void EditSavesTheReminderInItsPlace()
    {
        var harness = new Harness(Library()).Saving(SaveOutcome.Saved(null));
        harness.Show();
        harness.Run("Draft the cover letter", DeadlineActionKind.EditReminder);
        DeadlineRowViewModel row = harness.Row("Draft the cover letter");
        ReminderEditorViewModel editor = row.Editor ?? throw new AssertFailedException("The editor did not open in the row.");
        Assert.IsTrue(row.IsEditing);
        Assert.AreEqual("Edit Reminder", editor.Heading);
        Assert.AreEqual("Save Changes", editor.SaveText);
        Assert.IsFalse(editor.CanChooseManuscript, "A reminder stays with its manuscript.");
        Assert.AreEqual("Letter paper", editor.SelectedManuscript?.Name);
        Assert.AreEqual(Today, editor.DueDate);
        Assert.AreEqual("Draft the cover letter", editor.ReminderText);
        Assert.AreEqual("Ask Sam, then send", editor.Notes);

        editor.DueDate = Today.AddDays(5);
        editor.ReminderText = "Draft the cover letter again ";
        editor.Notes = string.Empty;
        Harness.Wait(editor.SaveCommand.ExecuteAsync(null));

        List<ManuscriptReminder> reminders = harness.Manuscript("Letter paper").Reminders;
        Assert.HasCount(2, reminders);
        Assert.AreEqual(s_reminderId, reminders[0].Id, "In its place, with its Id.");
        Assert.AreEqual("Draft the cover letter again", reminders[0].Title);
        Assert.AreEqual(Today.AddDays(5), reminders[0].DueDate);
        Assert.AreEqual(string.Empty, reminders[0].Notes);
        Assert.AreEqual(1, harness.Session.SavesAsked);
        Assert.IsFalse(harness.Page.Rows.Any(candidate => candidate.IsEditing), "The editor closed.");
    }

    // Cancel and Esc change nothing; another row's editor, Postpone, a visit
    // and leaving the page close an open one.
    [TestMethod]
    public void CancelAndOtherPanelsCloseTheEditorUnchanged()
    {
        var harness = new Harness(Library()).Saving(SaveOutcome.Saved(null));
        harness.Show();
        harness.Run("Draft the cover letter", DeadlineActionKind.EditReminder);
        ReminderEditorViewModel editor = harness.Row("Draft the cover letter").Editor!;
        editor.ReminderText = "Changed";
        editor.CancelCommand.Execute(null);
        Assert.IsFalse(harness.Row("Draft the cover letter").IsEditing);
        Assert.AreEqual("Draft the cover letter", harness.Manuscript("Letter paper").Reminders[0].Title);

        harness.Run("Draft the cover letter", DeadlineActionKind.EditReminder);
        harness.Run("Outline the pilot study", DeadlineActionKind.Postpone);
        Assert.IsFalse(harness.Row("Draft the cover letter").IsEditing, "Postpone closed the editor.");
        Assert.IsTrue(harness.Row("Outline the pilot study").IsPostponing);
        harness.Run("Draft the cover letter", DeadlineActionKind.EditReminder);
        Assert.IsFalse(harness.Row("Outline the pilot study").IsPostponing, "The editor closed Postpone.");

        harness.Session.RaiseChanged();
        Assert.IsTrue(harness.Row("Draft the cover letter").IsEditing, "A fill keeps the editor on its row.");
        harness.Page.Hidden();
        harness.Show();
        Assert.IsFalse(harness.Page.Rows.Any(row => row.IsEditing), "A new visit starts with none open.");
        Assert.AreEqual(0, harness.Session.SavesAsked);
    }

    // Today's reminder window was modal (ReminderEditForm.vb): nothing else
    // could be done while it held a reminder not yet saved. Changes in the
    // add row or a row's editor keep the page (the leave guard) with a notice
    // offering Save and Discard; + Add Reminder again, Postpone and another
    // row's editor wait the same way; a chip that hides the edited row keeps
    // its changes; Done pressed meanwhile stays done when the edit is saved.
    [TestMethod]
    public void UnsavedChangesKeepThePageAndOfferSaveOrDiscard()
    {
        var harness = new Harness(Library()).Saving(SaveOutcome.Saved(null));
        harness.Show();
        DeadlinesViewModel page = harness.Page;
        Assert.IsTrue(LeaveAllowed(page), "Nothing open: the page may be left.");

        page.AddReminderCommand.Execute(null);
        ReminderEditorViewModel adding = page.Adding!;
        Assert.IsTrue(LeaveAllowed(page), "An untouched add row holds nothing.");
        adding.ReminderText = "Typed, not saved";
        Assert.IsFalse(LeaveAllowed(page), "Changes in the add row keep the page.");
        StandingNotice notice = harness.Log.Standing[ReminderEditWords.UnsavedNoticeKey];
        Assert.AreEqual("Your reminder is not saved. Save it, or discard it, before you go on.", notice.Text);
        CollectionAssert.AreEqual(new[] { "Save", "Discard" }, notice.Actions.Select(action => action.Label).ToArray());
        Assert.AreSame(adding.SaveCommand, notice.Actions[0].Command);
        Assert.AreSame(adding.CancelCommand, notice.Actions[1].Command);
        page.AddReminderCommand.Execute(null);
        Assert.AreSame(adding, page.Adding, "+ Add Reminder again keeps what was typed.");
        Harness.Wait(adding.SaveCommand.ExecuteAsync(null));
        Assert.IsNull(page.Adding);
        Assert.IsFalse(harness.Log.Standing.ContainsKey(ReminderEditWords.UnsavedNoticeKey), "Saved: the notice went.");
        Assert.IsTrue(harness.Session.Library.SelectMany(manuscript => manuscript.Reminders).Any(reminder => reminder.Title == "Typed, not saved"));

        harness.Run("Draft the cover letter", DeadlineActionKind.EditReminder);
        ReminderEditorViewModel editor = harness.Row("Draft the cover letter").Editor!;
        editor.Notes = "Changed notes";
        harness.Run("Outline the pilot study", DeadlineActionKind.Postpone);
        Assert.IsFalse(harness.Row("Outline the pilot study").IsPostponing, "Postpone waits for the editor's changes.");
        harness.Run("Outline the pilot study", DeadlineActionKind.EditReminder);
        Assert.IsFalse(harness.Row("Outline the pilot study").IsEditing, "So does another row's editor.");
        Assert.AreSame(editor, harness.Row("Draft the cover letter").Editor);
        Assert.IsTrue(harness.Log.Standing.ContainsKey(ReminderEditWords.UnsavedNoticeKey));
        Assert.IsFalse(LeaveAllowed(page), "Changes in a row's editor keep the page.");

        DeadlineChipViewModel publications = page.Chips.Single(chip => chip.Kind == DeadlineKind.Publication);
        publications.ToggleCommand.Execute(publications);
        Assert.IsFalse(page.Rows.Any(row => row.Title == "Draft the cover letter"), "The chip hid the edited row.");
        publications.ToggleCommand.Execute(publications);
        Assert.AreSame(editor, harness.Row("Draft the cover letter").Editor, "Its changes came back with it.");
        Assert.AreEqual("Changed notes", editor.Notes);

        harness.Run("Draft the cover letter", DeadlineActionKind.Done);
        Assert.IsFalse(page.Rows.Any(row => row.Title == "Draft the cover letter"), "Done moved the row behind Show.");
        Assert.IsFalse(LeaveAllowed(page), "The editor's changes are still kept.");
        Harness.Wait(editor.SaveCommand.ExecuteAsync(null));
        ManuscriptReminder saved = harness.Manuscript("Letter paper").Reminders.Single(reminder => reminder.Id == s_reminderId);
        Assert.AreEqual("Changed notes", saved.Notes);
        Assert.IsTrue(saved.IsCompleted, "Done pressed while the editor was open stays.");
        Assert.AreEqual(Today, saved.CompletedDate);
        Assert.AreEqual(3, harness.Session.SavesAsked, "The add, Done and the edit.");

        harness.Run("Outline the pilot study", DeadlineActionKind.EditReminder);
        ReminderEditorViewModel discarded = harness.Row("Outline the pilot study").Editor!;
        discarded.ReminderText = "Never saved";
        Assert.IsFalse(LeaveAllowed(page));
        harness.Log.Standing[ReminderEditWords.UnsavedNoticeKey].Actions[1].Command.Execute(null);
        Assert.IsFalse(harness.Row("Outline the pilot study").IsEditing, "Discard closed the editor.");
        Assert.IsFalse(harness.Log.Standing.ContainsKey(ReminderEditWords.UnsavedNoticeKey), "Discarded: the notice went.");
        Assert.IsTrue(LeaveAllowed(page));
        Assert.AreEqual("Outline the pilot study", harness.Manuscript("pilot paper").Reminders[0].Title);
        Assert.AreEqual(3, harness.Session.SavesAsked, "Discard saved nothing.");
    }

    private static bool LeaveAllowed(DeadlinesViewModel page)
    {
        Task<bool> leave = page.CanLeaveAsync().AsTask();
        Harness.Wait(leave);
        return leave.Result;
    }

    // The read-only rule (LibraryWrites): on a library that cannot be saved,
    // + Add Reminder, Edit and Delete are off with its line and nothing can
    // be written; Export Calendar... writes no library and stays on.
    [TestMethod]
    public void OnAReadOnlyLibraryTheWritesAreOffWithItsLine()
    {
        var harness = new Harness(Library());
        harness.Show();
        Assert.IsFalse(harness.Page.AddReminderCommand.CanExecute(null));
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, harness.Page.AddReminderWhyOff);
        foreach (DeadlineActionKind kind in new[] { DeadlineActionKind.EditReminder, DeadlineActionKind.DeleteReminder })
        {
            DeadlineActionViewModel action = harness.Row("Draft the cover letter").Action(kind);
            Assert.IsFalse(action.IsEnabled, kind + " is on.");
            Assert.AreEqual(LibraryWrites.ReadOnlyLine, action.WhyOff);
        }

        foreach (DeadlineActionKind kind in new[] { DeadlineActionKind.MarkPublished, DeadlineActionKind.IgnoreMatch })
        {
            Assert.AreEqual(LibraryWrites.ReadOnlyLine, harness.Row("May have been published in New Journal").Action(kind).WhyOff);
        }

        Assert.IsTrue(harness.Row("May have been published in New Journal").Action(DeadlineActionKind.ReviewMatch).IsEnabled, "Review Match writes nothing.");
        Assert.IsTrue(harness.Page.ExportCalendarCommand.CanExecute(null), "Export writes no library.");

        // Opened anyway, the editor cannot save.
        harness.Page.OpenEditReminder(harness.Row("Draft the cover letter"));
        ReminderEditorViewModel editor = harness.Row("Draft the cover letter").Editor!;
        Assert.IsFalse(editor.SaveCommand.CanExecute(null));
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, editor.Tip);
        Harness.Wait(editor.SaveCommand.ExecuteAsync(null));
        Assert.AreEqual(0, harness.Session.SavesAsked);
    }

    // While library work runs (design W-2, W-3): + Add Reminder, the open
    // editors' saves and Export Calendar... are off with the busy line, and
    // on again once it ends.
    [TestMethod]
    public void WhileLibraryWorkRunsTheyWaitWithTheBusyLine()
    {
        var harness = new Harness(Library()).Saving(SaveOutcome.Saved(null));
        harness.Show();
        harness.Page.AddReminderCommand.Execute(null);
        harness.Run("Draft the cover letter", DeadlineActionKind.EditReminder);
        ReminderEditorViewModel adding = harness.Page.Adding!;
        ReminderEditorViewModel editor = harness.Row("Draft the cover letter").Editor!;

        harness.Session.SetWorking(true);
        Assert.AreEqual(LibrarySaveReport.SavingText, harness.Page.AddReminderWhyOff);
        Assert.AreEqual(LibrarySaveReport.SavingText, harness.Page.ExportCalendarWhyOff);
        Assert.IsFalse(harness.Page.ExportCalendarCommand.CanExecute(null));
        Assert.AreEqual(LibrarySaveReport.SavingText, adding.WhyOff);
        Assert.AreEqual(LibrarySaveReport.SavingText, editor.WhyOff);
        Assert.IsFalse(adding.SaveCommand.CanExecute(null));

        harness.Session.SetWorking(false);
        Assert.AreEqual(string.Empty, harness.Page.AddReminderWhyOff);
        Assert.IsTrue(harness.Page.ExportCalendarCommand.CanExecute(null));
        Assert.IsTrue(adding.SaveCommand.CanExecute(null));
        Assert.IsTrue(harness.Row("Draft the cover letter").Editor?.SaveCommand.CanExecute(null) == true, "The editor came back with its row.");
    }

    // A refused save takes the change back: the added reminder leaves its
    // manuscript, the edited one is put back, the deleted one returns; the
    // add row stays open with what was typed.
    [TestMethod]
    public void ARefusedSaveTakesEachChangeBack()
    {
        var harness = new Harness(Library()).Saving(SaveOutcome.Refused);
        harness.Dialogs.Answer = 0;
        harness.Show();
        List<ManuscriptReminder> reminders = harness.Manuscript("Letter paper").Reminders;
        ManuscriptReminder[] before = [.. reminders];

        harness.Page.AddReminderCommand.Execute(null);
        ReminderEditorViewModel adding = harness.Page.Adding!;
        adding.SelectedManuscript = adding.Manuscripts.Single(option => option.Name == "Letter paper");
        adding.ReminderText = "Refused";
        Harness.Wait(adding.SaveCommand.ExecuteAsync(null));
        CollectionAssert.AreEqual(before, reminders, "The added reminder was taken back.");
        Assert.AreSame(adding, harness.Page.Adding, "The add row keeps what was typed.");
        adding.CancelCommand.Execute(null);

        harness.Run("Draft the cover letter", DeadlineActionKind.EditReminder);
        ReminderEditorViewModel editor = harness.Row("Draft the cover letter").Editor!;
        editor.ReminderText = "Refused edit";
        Harness.Wait(editor.SaveCommand.ExecuteAsync(null));
        CollectionAssert.AreEqual(before, reminders, "The edited reminder was put back.");

        harness.Run("Draft the cover letter", DeadlineActionKind.DeleteReminder);
        CollectionAssert.AreEqual(before, reminders, "The deleted reminder returned to its place.");
        Assert.AreEqual(3, harness.Session.SavesAsked, "Each asked once.");
    }

    // Delete Reminder...: its question, No first; No changes nothing; Yes
    // removes the reminder and saves at once.
    [TestMethod]
    public void DeleteAsksAndSavesAtOnce()
    {
        var harness = new Harness(Library()).Saving(SaveOutcome.Saved(null));
        harness.Show();
        CollectionAssert.AreEqual(
            new[] { "Done", "Postpone...", "Edit Reminder...", "Delete Reminder...", "Open Manuscript" },
            harness.Row("Draft the cover letter").Actions.Select(action => action.Text).ToArray());

        harness.Run("Draft the cover letter", DeadlineActionKind.DeleteReminder);
        WindowQuestion asked = harness.Dialogs.Asked.Single();
        Assert.AreEqual("Delete Reminder", asked.Caption);
        Assert.AreEqual("Delete the reminder \"Draft the cover letter\"?" + Environment.NewLine + Environment.NewLine + "The manuscript stays as it is; only this reminder is removed.", asked.Text);
        CollectionAssert.AreEqual(new[] { "_Yes", "_No" }, asked.Choices.ToArray());
        Assert.AreEqual(1, asked.DefaultChoice, "No first.");
        Assert.HasCount(2, harness.Manuscript("Letter paper").Reminders, "No kept it.");
        Assert.AreEqual(0, harness.Session.SavesAsked);

        harness.Dialogs.Answer = 0;
        harness.Run("Draft the cover letter", DeadlineActionKind.DeleteReminder);
        Assert.IsFalse(harness.Manuscript("Letter paper").Reminders.Any(reminder => reminder.Id == s_reminderId));
        Assert.AreEqual(1, harness.Session.SavesAsked);
        Assert.IsFalse(harness.Page.Rows.Any(row => row.Title == "Draft the cover letter"));
    }

    // ExportDeadlineCalendar (:561-593): the dated items as of the session's
    // day, today's picker name, the file compared with the fixture (lines
    // ended CR LF, as RFC 5545 asks), and today's line. The clock stamps
    // DTSTAMP, so it is fixed.
    [TestMethod]
    public void ExportWritesTheCalendarAsTheFixture()
    {
        using var clock = new FixedClock(new DateTimeOffset(2026, 10, 16, 14, 30, 0, TimeSpan.Zero));
        var harness = new Harness(Library());
        string path = Path.Combine(_root, "PaperRoute-Deadlines.ics");
        harness.Dialogs.CalendarPath = path;
        harness.Show();

        Task export = harness.Page.ExportCalendarCommand.ExecuteAsync(null);
        Assert.IsTrue(export.Wait(TimeSpan.FromSeconds(30)), "The file was not written.");

        CollectionAssert.AreEqual(new[] { "PaperRoute-Deadlines.ics" }, harness.Dialogs.SuggestedNames);
        Assert.AreEqual("Exported 3 dated items to PaperRoute-Deadlines.ics.", harness.Log.Last);
        string written = File.ReadAllText(path);
        string expected = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Expected", "deadlines-calendar.txt"));
        TestContext.WriteLine(written);
        Assert.AreEqual(Lines(expected), Lines(written), "The calendar differs from Expected/deadlines-calendar.txt.");
        Assert.IsFalse(written.Replace("\r\n", string.Empty, StringComparison.Ordinal).Contains('\n', StringComparison.Ordinal), "Every line ends CR LF.");
        Assert.IsTrue(written.EndsWith("END:VCALENDAR\r\n", StringComparison.Ordinal));
        Assert.AreNotEqual(0xEF, File.ReadAllBytes(path)[0], "No byte order mark, as File.WriteAllText wrote.");
    }

    // The export's other ends (:563-566, 577, 582-586): nothing dated says
    // so and opens no picker; no file chosen writes nothing and says
    // nothing; a file that cannot be written says today's words.
    [TestMethod]
    public void ExportSaysWhenThereIsNothingOrItFails()
    {
        var empty = new Harness(Paper("Undated"));
        empty.Show();
        Harness.Wait(empty.Page.ExportCalendarCommand.ExecuteAsync(null));
        Assert.AreEqual("There are no dated items to export.", empty.Log.Last);
        Assert.IsEmpty(empty.Dialogs.SuggestedNames, "No picker.");

        var harness = new Harness(Library());
        harness.Show();
        Harness.Wait(harness.Page.ExportCalendarCommand.ExecuteAsync(null));
        Assert.HasCount(1, harness.Dialogs.SuggestedNames);
        Assert.IsEmpty(harness.Log.Notices, "No file chosen: nothing said.");

        harness.Dialogs.CalendarPath = Path.Combine(_root, "missing-folder", "PaperRoute-Deadlines.ics");
        Assert.IsTrue(harness.Page.ExportCalendarCommand.ExecuteAsync(null).Wait(TimeSpan.FromSeconds(30)), "The write did not end.");
        StringAssert.StartsWith(harness.Log.Last, "PaperRoute could not create the calendar file. ");
        Assert.IsFalse(File.Exists(harness.Dialogs.CalendarPath));
    }

    // Review Match (MarkPublishedForm.vb:147-176): the DOI's landing page in
    // the system's browser; a launcher that opens nothing says so; a match
    // with no DOI opens its web address, and one with neither is off and says why.
    [TestMethod]
    public void ReviewMatchOpensTheDoiOrSaysWhy()
    {
        var harness = new Harness(Library());
        harness.Show();
        DeadlineRowViewModel row = harness.Row("May have been published in New Journal");
        CollectionAssert.AreEqual(
            new[] { "Review Match", "Mark Published...", "Ignore Match", "Open Manuscript" },
            row.Actions.Select(action => action.Text).ToArray());
        harness.Run(row.Title, DeadlineActionKind.ReviewMatch);
        CollectionAssert.AreEqual(new[] { new Uri("https://doi.org/10.1234/found") }, harness.Launcher.Opened);
        Assert.IsEmpty(harness.Log.Notices);

        harness.Launcher.Answer = false;
        harness.Run(row.Title, DeadlineActionKind.ReviewMatch);
        Assert.AreEqual("PaperRoute could not open the web page.", harness.Log.Last);

        PublicationMatch match = harness.Manuscript("Found paper").PublicationMatches[0];
        match.Doi = string.Empty;
        match.Url = "https://example.org/found";
        Assert.AreEqual(new Uri("https://example.org/found"), PublicationWords.MatchUri(match));
        match.Url = "ftp://example.org/found";
        harness.Session.RaiseChanged();
        DeadlineActionViewModel review = harness.Row(row.Title).Action(DeadlineActionKind.ReviewMatch);
        Assert.IsFalse(review.IsEnabled);
        Assert.AreEqual("This match has no DOI or web address to open.", review.WhyOff);
    }

    // Mark Published from the row (Form1.Publications.vb:79-104 and
    // MarkPublishedForm): the row expands to today's question, the match,
    // "PaperRoute will:" and each change, and the last line; Mark Published
    // changes the manuscript and saves at once, with today's line.
    [TestMethod]
    public void MarkPublishedListsItsChangesAndSaves()
    {
        using var culture = new TodaysCulture();
        var harness = new Harness(Library()).Saving(SaveOutcome.Saved(null));
        harness.Show();
        harness.Run("May have been published in New Journal", DeadlineActionKind.MarkPublished);
        MarkPublishedViewModel marking = harness.Row("May have been published in New Journal").Marking
            ?? throw new AssertFailedException("Mark Published did not open in the row.");
        Assert.AreEqual("Mark \"Found paper\" as published?", marking.Heading);
        Assert.AreEqual("\"Found paper\"  ·  New Journal  ·  Sep 16, 2026  ·  DOI 10.1234/found", marking.Description);
        Assert.AreEqual("PaperRoute will:", marking.WillChange);
        CollectionAssert.AreEqual(
            new[]
            {
                "Move it to the Published shelf with the stage Published, from September 16, 2026.",
                "Add \"Published in New Journal (DOI 10.1234/found). Marked from a publication check.\" to its history.",
                "Change the journal from Old Journal to New Journal.",
                "Fill empty fields: DOI, Journal, Publication date, Volume. Fields that already have a value are kept.",
            },
            marking.Changes.ToArray());
        Assert.AreEqual("Recorded submissions and decisions are left as they are.", marking.LeftAsRecorded);
        Assert.AreEqual("Mark Published", marking.MarkText);
        Assert.AreEqual("Cancel", marking.CancelText);
        Assert.AreEqual(0, harness.Session.SavesAsked, "Opening saves nothing.");

        Harness.Wait(marking.MarkCommand.ExecuteAsync(null));
        Manuscript found = harness.Manuscript("Found paper");
        Assert.AreEqual(PaperStage.Published, found.CurrentStage);
        Assert.AreEqual(ManuscriptLocation.Published, found.Location);
        Assert.AreEqual("New Journal", found.TargetJournal);
        Assert.AreEqual(PublicationMatchStatus.Confirmed, found.PublicationMatches[0].Status);
        Assert.AreEqual(1, harness.Session.SavesAsked);
        Assert.AreEqual("Marked \"Found paper\" published.", harness.Log.Last);
        Assert.IsFalse(harness.Page.Rows.Any(row => row.Kind == DeadlineKind.Publication), "The match left the list.");
    }

    // Cancel closes Mark Published and changes nothing; a refused save puts
    // the manuscript back exactly as it was (PublicationActions.Commit).
    [TestMethod]
    public void MarkPublishedCancelAndARefusalChangeNothing()
    {
        var harness = new Harness(Library()).Saving(SaveOutcome.Refused);
        harness.Show();
        Manuscript found = harness.Manuscript("Found paper");
        int events = found.History.Count;
        harness.Run("May have been published in New Journal", DeadlineActionKind.MarkPublished);
        harness.Row("May have been published in New Journal").Marking!.CancelCommand.Execute(null);
        Assert.IsFalse(harness.Row("May have been published in New Journal").IsMarking);

        harness.Run("May have been published in New Journal", DeadlineActionKind.MarkPublished);
        Harness.Wait(harness.Row("May have been published in New Journal").Marking!.MarkCommand.ExecuteAsync(null));
        Assert.AreEqual(1, harness.Session.SavesAsked);
        Assert.AreEqual(PaperStage.Submitted, found.CurrentStage);
        Assert.AreEqual(ManuscriptLocation.Pipeline, found.Location);
        Assert.AreEqual("Old Journal", found.TargetJournal);
        Assert.HasCount(events, found.History);
        Assert.AreEqual(string.Empty, found.Metadata.Doi, "The filled field is empty again.");
        Assert.AreEqual(PublicationMatchStatus.Pending, found.PublicationMatches[0].Status);
        Assert.IsNull(found.PublicationMatches[0].ReviewedAtUtc);
        Assert.IsTrue(harness.Page.Rows.Any(row => row.Kind == DeadlineKind.Publication), "The match is still listed.");
    }

    // Ignore Match (Form1.Publications.vb:107-118): saved at once, today's
    // line, and the match is hidden; a refusal shows it again.
    [TestMethod]
    public void IgnoreHidesTheMatch()
    {
        var refused = new Harness(Library()).Saving(SaveOutcome.Refused);
        refused.Show();
        refused.Run("May have been published in New Journal", DeadlineActionKind.IgnoreMatch);
        Assert.AreEqual(PublicationMatchStatus.Pending, refused.Manuscript("Found paper").PublicationMatches[0].Status, "Taken back.");
        Assert.IsTrue(refused.Page.Rows.Any(row => row.Kind == DeadlineKind.Publication));

        var harness = new Harness(Library()).Saving(SaveOutcome.Saved(null));
        harness.Show();
        harness.Run("May have been published in New Journal", DeadlineActionKind.IgnoreMatch);
        PublicationMatch match = harness.Manuscript("Found paper").PublicationMatches[0];
        Assert.AreEqual(PublicationMatchStatus.Ignored, match.Status);
        Assert.IsNotNull(match.ReviewedAtUtc);
        Assert.AreEqual(1, harness.Session.SavesAsked);
        Assert.AreEqual("Ignored the possible publication. Later checks will not show it again.", harness.Log.Last);
        Assert.IsFalse(harness.Page.Rows.Any(row => row.Kind == DeadlineKind.Publication), "Ignore hid the match.");
        Assert.IsFalse(harness.Page.Chips.Single(chip => chip.Label == "Publications").IsShown, "And its chip.");
    }

    // PublicationActions' words (MarkPublishedForm.vb:126-153), shared with PUBCHECK.
    [TestMethod]
    public void ThePublicationWordsAreTodays()
    {
        var match = new PublicationMatch { Title = " A title ", Journal = " A journal ", Doi = "10.1/x" };
        Assert.AreEqual("\"A title\"  ·  A journal  ·  DOI 10.1/x", PublicationWords.Describe(match));
        CollectionAssert.AreEqual(
            new[]
            {
                "The manuscript's DOI now resolves to this article.",
                "The manuscript's preprint links to this published version.",
                "Crossref lists a work with the same title.",
                "The ORCID record lists a work with the same title.",
            },
            new[] { PublicationMatchSource.Doi, PublicationMatchSource.Preprint, PublicationMatchSource.Title, PublicationMatchSource.Orcid }
                .Select(source => PublicationWords.SourceText(new PublicationMatch { Source = source })).ToArray());
        Assert.AreEqual(new Uri("https://doi.org/10.1/x"), PublicationWords.MatchUri(match));
        Assert.IsNull(PublicationWords.MatchUri(new PublicationMatch()));
        Assert.IsNull(PublicationWords.MatchUri(new PublicationMatch { Url = "javascript:alert(1)" }));
        Assert.AreEqual("Mark \"T\" as published?", PublicationWords.MarkQuestion("T"));
        Assert.AreEqual("Marked \"T\" published.", PublicationWords.Marked("T"));
        Assert.AreEqual("(Untitled manuscript)", PublicationWords.TitleOf(new Manuscript { Title = " " }));
    }

    private static string Lines(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    // The culture today's tests are read in, for the dates Mark Published words.
    private sealed class TodaysCulture : IDisposable
    {
        private readonly System.Globalization.CultureInfo _before = System.Globalization.CultureInfo.CurrentCulture;

        public TodaysCulture() => System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");

        public void Dispose() => System.Globalization.CultureInfo.CurrentCulture = _before;
    }
}
