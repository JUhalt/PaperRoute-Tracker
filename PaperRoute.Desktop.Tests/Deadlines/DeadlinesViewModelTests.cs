using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Deadlines;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using static PaperRoute.Desktop.Tests.Board.Papers;

namespace PaperRoute.Desktop.Tests.Deadlines;

// The Deadlines page without a window (#432): each test names the Windows
// Forms code it pins, in ManuscriptPipeline\Form1.Deadlines.vb unless it says
// otherwise. The page is made over the tests' navigator (TestPages: a library
// held in memory, fake pages), under the fixed day Papers.Today (Friday,
// October 16, 2026), which is the session's Today.
[TestClass]
public sealed class DeadlinesViewModelTests : StorageCheckedTests
{
    // One item of each dated group and of No date, and one reminder done
    // yesterday: a follow-up four days overdue, a reminder due today, a
    // reminder in three days, a revision due in ten days with comments, and a
    // revision with no deadline.
    private static Manuscript[] Library()
    {
        Manuscript waiting = Waiting("Waiting paper", 60);
        waiting.Submissions[0].JournalName = "Journal of Tests";
        waiting.Submissions[0].FollowUpDate = Today.AddDays(-4);

        Manuscript letter = Paper("Letter paper");
        letter.Reminders.Add(new ManuscriptReminder { Title = "Draft the cover letter", DueDate = Today });
        letter.Reminders.Add(new ManuscriptReminder { Title = "Thank the reviewers", DueDate = Today.AddDays(-20), IsCompleted = true, CompletedDate = Today.AddDays(-1) });

        Manuscript pilot = Paper("Pilot paper");
        pilot.Reminders.Add(new ManuscriptReminder { Title = "Outline the pilot study", DueDate = Today.AddDays(3) });

        Manuscript revision = Revision("Revision paper", 10);
        EditorialDecisionEvent decision = revision.Submissions[0].Decisions[0];
        revision.Submissions[0].ReviewerResponses.Add(new ReviewerResponseItem { DecisionId = decision.Id, Status = ReviewerResponseStatus.Addressed });
        revision.Submissions[0].ReviewerResponses.Add(new ReviewerResponseItem { DecisionId = decision.Id, Status = ReviewerResponseStatus.InProgress });
        revision.Submissions[0].ReviewerResponses.Add(new ReviewerResponseItem { DecisionId = decision.Id, Status = ReviewerResponseStatus.Unresolved });

        Manuscript undated = Paper("Undated paper", PaperStage.Revision).With(Submission(60, (EditorialDecision.MajorRevision, 30, null)));
        return [waiting, letter, pilot, revision, undated];
    }

    private sealed class Harness
    {
        public Harness(params Manuscript[] manuscripts)
            : this(null, manuscripts)
        {
        }

        public Harness(IWindowDialogs? dialogs, params Manuscript[] manuscripts)
        {
            Session = new MemorySession(manuscripts, Today);
            Catalog = new PageCatalog(PageCatalog.Standard.Rows.Select(row => row.Key == PageKey.Deadlines ? row : row with { Make = _ => Make(row.Key) }));
            Log = new AnsweringLog(dialogs ?? NoWindowDialogs.Instance);
            Navigator = new Navigator(Catalog, Session, Log, new QueuedUiDispatcher(), new ManualDebouncer());
            Page = new DeadlinesViewModel(Navigator.Services);
        }

        public MemorySession Session { get; }

        public PageCatalog Catalog { get; }

        public AnsweringLog Log { get; }

        public Navigator Navigator { get; }

        public DeadlinesViewModel Page { get; }

        public List<FakePage> Made { get; } = [];

        public List<string> Lines => [.. Page.Entries.Select(Line)];

        public void Show() => Page.Shown(PageRequest.ForPage(PageKey.Deadlines));

        public DeadlineRowViewModel Row(string title) => Page.Rows.Single(row => row.Title == title);

        public DeadlineChipViewModel Chip(string label) => Page.Chips.Single(chip => chip.Label == label);

        public void Run(string title, DeadlineActionKind kind) =>
            Row(title).Action(kind).RunCommand.ExecuteAsync(null).GetAwaiter().GetResult();

        // A writable library whose saves answer as given.
        public Harness Saving(SaveOutcome answer)
        {
            Session.Writable();
            Session.SaveAnswer = answer;
            return this;
        }

        private static string Line(DeadlineEntryViewModel entry) => entry switch
        {
            DeadlineHeadingViewModel heading => "# " + heading.Text,
            DeadlineRowViewModel row => row.Title,
            DeadlineMessageViewModel message => "! " + message.Text,
            DeadlineDoneLineViewModel done => done.Text + done.LinkText,
            _ => entry.ToString() ?? string.Empty,
        };

        private FakePage Make(PageKey key)
        {
            var page = new FakePage(key);
            Made.Add(page);
            return page;
        }
    }

    // Notices, and the window's questions as a test answers them.
    private sealed class AnsweringLog(IWindowDialogs dialogs) : IInteractions
    {
        public List<string> Notices { get; } = [];

        public IWindowDialogs Dialogs { get; } = dialogs;

        public string Last => Notices.Count > 0 ? Notices[^1] : string.Empty;

        // A line that faults as it is shown, as a listener of the window may.
        public Predicate<string>? Faults { get; set; }

        public void Notice(string text)
        {
            if (Faults?.Invoke(text) == true)
            {
                throw new InvalidOperationException("The line could not be shown.");
            }

            Notices.Add(text);
        }

        public void Show(StandingNotice notice)
        {
        }

        public void Withdraw(string key)
        {
        }
    }

    // Answers every question with one choice, and keeps the questions.
    private sealed class Answering(int answer) : IWindowDialogs
    {
        public List<WindowQuestion> Asked { get; } = [];

        public Task<int> AskAsync(WindowQuestion question)
        {
            Asked.Add(question);
            return Task.FromResult(answer);
        }
    }

    private static Manuscript Find(Harness harness, string title) => harness.Session.Library.Single(manuscript => manuscript.Title == title);

    // The page's own texts (BuildDeadlinesPage, :67-152; DeadlineGlance.vb:17), word for word.
    [TestMethod]
    public void ThePageKeepsTodaysWords()
    {
        var harness = new Harness(Library());
        DeadlinesViewModel page = harness.Page;
        harness.Show();

        Assert.AreEqual("Deadlines", page.Title);
        Assert.AreEqual(
            Today.ToString("dddd, MMMM d, yyyy", System.Globalization.CultureInfo.CurrentCulture)
            + ". Revision deadlines, journal follow-ups, your reminders, unfinished preparation, and possible publications.",
            page.Description,
            "The session's day, then the page's line.");
        Assert.AreEqual("Filter by manuscript or journal", page.FilterPlaceholder);
        Assert.AreEqual("Filter deadlines", page.FilterName);
        Assert.AreEqual("Export Calendar...", page.ExportCalendarText);
        Assert.AreEqual("Saves the dated items as an .ics file for Outlook, Google Calendar, or Apple Calendar.", page.ExportCalendarHelp);
        Assert.AreEqual("+ Add Reminder", page.AddReminderText);
        Assert.AreEqual("Add Reminder", page.AddReminderName);
        Assert.AreEqual("At a glance", page.GlanceName);
        Assert.AreEqual("Show", page.ChipsName);
        CollectionAssert.AreEqual(
            new[] { "1 overdue", "1 due today", "1 in the next 7 days", "1 without a date" },
            page.Glance.Select(tile => tile.Text).ToArray(),
            "The four counts of open items.");
    }

    // FillDeadlines (:197-285) under the fixed day: the groups in order, each
    // heading with its count, the rows soonest first, then the Done line.
    [TestMethod]
    public void TheListIsGroupedUnderTheSessionsDay()
    {
        var harness = new Harness(Library());
        harness.Show();

        CollectionAssert.AreEqual(
            new[]
            {
                "# OVERDUE  1", "Follow up with Journal of Tests",
                "# TODAY  1", "Draft the cover letter",
                "# NEXT 7 DAYS  1", "Outline the pilot study",
                "# LATER  1", "Revision due",
                "# NO DATE  1", "Revision has no deadline",
                "Done in the last 30 days: 1  ·  Show",
            },
            harness.Lines);
        Assert.AreSame(harness.Page.Rows.First(), harness.Page.Current, "The first row is the list's one stop as a visit begins.");
        Assert.IsTrue(harness.Page.Rows.First().IsCurrent);
        Assert.AreEqual(1, harness.Page.Entries.Count(entry => entry.IsCurrent), "One stop at a time.");
    }

    // DeadlineRow.vb:193-245: when, how far away, the names a screen reader reads.
    [TestMethod]
    public void EachRowKeepsTodaysTexts()
    {
        var harness = new Harness(Library());
        harness.Show();

        DeadlineRowViewModel overdue = harness.Row("Follow up with Journal of Tests");
        Assert.AreEqual("OCT", overdue.MonthText);
        Assert.AreEqual("12", overdue.DayText);
        Assert.AreEqual("4 days ago", overdue.WhenText);
        Assert.AreEqual("Waiting paper", overdue.Context, "The journal is in the title, so it is not repeated.");
        Assert.AreEqual("Overdue, 4 days ago, Follow up with Journal of Tests, Waiting paper", overdue.AccessibleName);
        Assert.AreEqual("More actions for Follow up with Journal of Tests", overdue.MoreName);
        Assert.IsTrue(overdue.HasStripe && overdue.IsOverdue);
        Assert.AreEqual("stage-submitted", overdue.KindClass);

        DeadlineRowViewModel today = harness.Row("Draft the cover letter");
        Assert.AreEqual("today", today.WhenText);
        Assert.AreEqual("Today, today, Draft the cover letter, Letter paper", today.AccessibleName);
        Assert.IsTrue(today.HasStripe && today.IsDueToday);
        Assert.AreEqual("stage-draft", today.KindClass);

        Assert.AreEqual("in 3 days", harness.Row("Outline the pilot study").WhenText);
        Assert.IsTrue(harness.Row("Outline the pilot study").DayIsPrimary);

        DeadlineRowViewModel later = harness.Row("Revision due");
        Assert.AreEqual("in 10 days", later.WhenText);
        Assert.AreEqual("Revision paper  ·  Journal", later.Context, "The journal follows when the title does not name it.");
        Assert.AreEqual("1 of 3 comments addressed · 1 in progress", later.ProgressText);
        Assert.AreEqual(40, later.ProgressDoneWidth, 0.001);
        Assert.AreEqual(40, later.ProgressActiveWidth, 0.001);
        Assert.AreEqual("in 10 days, Revision due, Revision paper, Journal, 1 of 3 comments addressed · 1 in progress", later.AccessibleName);
        Assert.AreEqual("stage-revision", later.KindClass);

        DeadlineRowViewModel undated = harness.Row("Revision has no deadline");
        Assert.AreEqual("no date", undated.WhenText);
        Assert.AreEqual("—", undated.DayText);
        Assert.IsFalse(undated.HasDate);
        Assert.IsFalse(undated.HasStripe);
    }

    // CreateDeadlineRow (:370-405): each kind's actions in order, the first
    // button Enter's, the rest in the menu only.
    [TestMethod]
    public void EachKindHasTodaysActions()
    {
        var harness = new Harness(Library());
        harness.Show();
        harness.Page.ToggleDoneCommand.Execute(null);

        static string Describe(DeadlineRowViewModel row) =>
            string.Join(", ", row.Actions.Select(action => action.Text + (action.MenuOnly ? " (menu)" : string.Empty)));

        Assert.AreEqual("Open, Postpone..., Clear Follow-up... (menu)", Describe(harness.Row("Follow up with Journal of Tests")));
        Assert.AreEqual("Done, Postpone..., Edit Reminder... (menu), Delete Reminder... (menu), Open Manuscript (menu)", Describe(harness.Row("Draft the cover letter")));
        Assert.AreEqual("Open, Postpone...", Describe(harness.Row("Revision due")));
        Assert.AreEqual("Set Deadline..., Open", Describe(harness.Row("Revision has no deadline")));
        Assert.AreEqual("Open Manuscript (menu)", Describe(harness.Row("Thank the reviewers")));

        Assert.AreEqual(DeadlineActionKind.Done, harness.Row("Draft the cover letter").Primary?.Kind, "The first button is Enter's.");
        Assert.AreEqual(DeadlineActionKind.Done, harness.Row("Draft the cover letter").DoneAction?.Kind, "Space's.");
        Assert.IsNull(harness.Row("Revision due").DoneAction, "Only a reminder is marked done.");
        Assert.IsTrue(harness.Row("Follow up with Journal of Tests").HasMore);
        Assert.IsFalse(harness.Row("Revision due").HasMore, "No menu-only action: no ⋯.");
        Assert.AreEqual(DeadlineActionKind.OpenManuscript, harness.Row("Thank the reviewers").Primary?.Kind, "A done row's one action is Enter's.");

        DeadlineActionViewModel edit = harness.Row("Draft the cover letter").Action(DeadlineActionKind.EditReminder);
        Assert.IsFalse(edit.IsEnabled, "Edit Reminder writes, and this library is read-only.");
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, edit.WhyOff);
    }

    // RefreshDeadlineChips (:220-240) and the chips' clicks (:183-187): each
    // chip counts its kind's open items; a chip filters, a second press
    // shows every kind; Publications shows only while there is one.
    [TestMethod]
    public void TheChipsCountAndFilterByKind()
    {
        var harness = new Harness(Library());
        harness.Show();

        CollectionAssert.AreEqual(
            new[] { "All  5", "Revisions  2", "Follow-ups  1", "Reminders  2", "Preparation  0", "Publications  0" },
            harness.Page.Chips.Select(chip => chip.Text).ToArray());
        Assert.IsTrue(harness.Chip("All").IsActive);
        Assert.IsFalse(harness.Chip("Publications").IsShown, "No possible publication: no chip.");
        Assert.IsTrue(harness.Chip("Preparation").IsShown);

        harness.Chip("Reminders").ToggleCommand.Execute(harness.Chip("Reminders"));
        Assert.IsTrue(harness.Chip("Reminders").IsActive);
        Assert.IsFalse(harness.Chip("All").IsActive);
        CollectionAssert.AreEqual(
            new[] { "# TODAY  1", "Draft the cover letter", "# NEXT 7 DAYS  1", "Outline the pilot study", "Done in the last 30 days: 1  ·  Show" },
            harness.Lines);
        Assert.AreEqual("1 overdue", harness.Page.Glance[0].Text, "The counts ignore the chips.");

        harness.Chip("Reminders").ToggleCommand.Execute(harness.Chip("Reminders"));
        Assert.IsTrue(harness.Chip("All").IsActive, "A second press shows every kind again.");
        Assert.AreEqual(5, harness.Page.Rows.Count());

        harness.Chip("Preparation").ToggleCommand.Execute(harness.Chip("Preparation"));
        CollectionAssert.AreEqual(new[] { "! Nothing matches this filter." }, harness.Lines, "Nothing of that kind; no done reminder is preparation.");
    }

    // The filter (:85-88, 242-247): each change at once, manuscript, journal
    // or title, ignoring case; the counts ignore it.
    [TestMethod]
    public void TheFilterMatchesManuscriptJournalOrTitle()
    {
        var harness = new Harness(Library());
        harness.Show();

        harness.Page.FilterText = "pilot";
        CollectionAssert.AreEqual(new[] { "# NEXT 7 DAYS  1", "Outline the pilot study" }, harness.Lines);
        harness.Page.FilterText = "journal of tests";
        CollectionAssert.AreEqual(new[] { "# OVERDUE  1", "Follow up with Journal of Tests" }, harness.Lines);
        harness.Page.FilterText = "LETTER";
        CollectionAssert.AreEqual(new[] { "# TODAY  1", "Draft the cover letter", "Done in the last 30 days: 1  ·  Show" }, harness.Lines, "The done reminder's manuscript matches too.");
        harness.Page.FilterText = "zzqx";
        CollectionAssert.AreEqual(new[] { "! Nothing matches this filter." }, harness.Lines);
        Assert.AreEqual("1 due today", harness.Page.Glance[1].Text, "The counts ignore the filter.");
    }

    // A library with nothing open says what the page lists (:256-262).
    [TestMethod]
    public void NothingOpenSaysWhatThePageLists()
    {
        var harness = new Harness(Paper("Quiet paper"));
        harness.Show();

        CollectionAssert.AreEqual(
            new[] { "! Nothing needs action right now. Revision deadlines, journal follow-ups, your reminders, and unfinished submission preparation appear here." },
            harness.Lines);
        Assert.IsNull(harness.Page.Current, "No stop.");
        Assert.IsTrue(harness.Page.Glance.All(tile => tile.Count == 0));
    }

    // The Done line (:264-281): Show lists the done rows under it, Hide hides them.
    [TestMethod]
    public void TheDoneLineShowsAndHidesWhatWasDone()
    {
        var harness = new Harness(Library());
        harness.Show();
        DeadlineDoneLineViewModel line = harness.Page.Entries.OfType<DeadlineDoneLineViewModel>().Single();
        Assert.AreEqual("Show done items", line.LinkName);

        line.ToggleCommand.Execute(null);
        DeadlineDoneLineViewModel shown = harness.Page.Entries.OfType<DeadlineDoneLineViewModel>().Single();
        Assert.AreEqual("Done in the last 30 days: 1  ·  Hide", shown.Text + shown.LinkText);
        Assert.AreEqual("Hide done items", shown.LinkName);
        Assert.AreEqual("Thank the reviewers", harness.Lines[^1]);
        DeadlineRowViewModel done = harness.Row("Thank the reviewers");
        Assert.AreEqual("done Oct 15", done.WhenText);
        Assert.IsTrue(done.IsDone);
        Assert.AreEqual("Done, done Oct 15, Thank the reviewers, Letter paper", done.AccessibleName);

        shown.ToggleCommand.Execute(null);
        Assert.IsFalse(harness.Page.Rows.Any(row => row.IsDone));
    }

    // OpenDeadlinesPage (:44-64): each visit clears the filter; the chip
    // chosen and whether Done shows carry over. Hidden stops listening.
    [TestMethod]
    public void AVisitClearsTheFilterAndKeepsTheChipAndDone()
    {
        var harness = new Harness(Library());
        int others = harness.Session.ChangedHandlers;
        harness.Show();
        Assert.AreEqual(others + 1, harness.Session.ChangedHandlers, "The page listens while it shows.");
        harness.Page.FilterText = "pilot";
        harness.Chip("Reminders").ToggleCommand.Execute(harness.Chip("Reminders"));
        harness.Page.ToggleDoneCommand.Execute(null);

        harness.Page.Hidden();
        Assert.AreEqual(others, harness.Session.ChangedHandlers, "A hidden page stops listening.");
        harness.Show();

        Assert.AreEqual(string.Empty, harness.Page.FilterText);
        Assert.AreEqual(DeadlineKind.Reminder, harness.Page.KindShown);
        Assert.IsTrue(harness.Page.ShowsDone);
        Assert.IsTrue(harness.Page.Rows.Any(row => row.IsDone));
        Assert.AreEqual(others + 1, harness.Session.ChangedHandlers, "One subscription per visit.");
    }

    // A change of the library fills the page again; while library work runs
    // it waits for the change after the work.
    [TestMethod]
    public void AChangeFillsAgainAfterLibraryWork()
    {
        var harness = new Harness(Library());
        harness.Show();
        harness.Session.Writable();
        harness.Session.SetWorking(true);
        Find(harness, "Pilot paper").Reminders.Add(new ManuscriptReminder { Title = "Book the lab", DueDate = Today });
        harness.Session.RaiseChanged();
        Assert.IsTrue(harness.Page.IsFillWaiting, "Nothing is read while library work runs.");
        Assert.IsFalse(harness.Page.Rows.Any(row => row.Title == "Book the lab"));
        Assert.AreEqual(LibrarySaveReport.SavingText, harness.Row("Draft the cover letter").Action(DeadlineActionKind.Done).WhyOff, "Writes are off while the work runs.");
        Assert.AreEqual(LibrarySaveReport.SavingText, harness.Row("Draft the cover letter").Action(DeadlineActionKind.OpenManuscript).WhyOff, "The navigator moves nowhere while it runs.");

        harness.Session.SetWorking(false);
        harness.Session.RaiseChanged();
        Assert.IsFalse(harness.Page.IsFillWaiting);
        Assert.IsTrue(harness.Page.Rows.Any(row => row.Title == "Book the lab"));
        Assert.IsTrue(harness.Row("Draft the cover letter").Action(DeadlineActionKind.Done).IsEnabled);
        Assert.AreEqual("2 due today", harness.Page.Glance[1].Text);
    }

    // The date choices (DeadlineDateForm.vb; :394-428): heading, note, verb,
    // three near dates and Pick a date, the default by the current date, and
    // the button saying what will happen.
    [TestMethod]
    public void TheDateChoicesKeepTodaysWordsAndDefaults()
    {
        var harness = new Harness(Library()).Saving(SaveOutcome.Saved(null));
        harness.Show();

        harness.Run("Draft the cover letter", DeadlineActionKind.Postpone);
        DeadlinePostponeViewModel reminder = harness.Row("Draft the cover letter").Postpone!;
        Assert.IsNotNull(reminder);
        Assert.AreEqual("Postpone the reminder", reminder.Heading);
        Assert.AreEqual("Draft the cover letter  ·  Letter paper", reminder.Context);
        Assert.AreEqual("This changes the reminder's date.", reminder.Note);
        Assert.AreEqual("New date", reminder.NewDateName);
        CollectionAssert.AreEqual(
            new[] { "Tomorrow  ·  Sat, Oct 17", "In 1 week  ·  Fri, Oct 23", "In 2 weeks  ·  Fri, Oct 30" },
            reminder.Choices.Select(choice => choice.Text).ToArray());
        Assert.IsTrue(reminder.Choices[1].IsChecked, "A date not past: a week (DeadlineDateForm.vb:101-104).");
        Assert.AreEqual("Postpone to Oct 23", reminder.ApplyText);
        Assert.AreEqual(Today.AddDays(7), reminder.PickedDate, "The field starts a week out when the date is not after today.");

        reminder.Choices[0].IsChecked = true;
        Assert.IsFalse(reminder.Choices[1].IsChecked, "One choice at a time.");
        Assert.AreEqual("Postpone to Oct 17", reminder.ApplyText);
        reminder.PickedDate = new DateTime(2026, 12, 1);
        Assert.IsTrue(reminder.IsPickChosen, "A date in the field chooses it.");
        Assert.IsFalse(reminder.Choices.Any(choice => choice.IsChecked));
        Assert.AreEqual("Postpone to Dec 1", reminder.ApplyText);
        reminder.PickedDate = null;
        Assert.IsFalse(reminder.CanApply, "An empty field has no date to apply.");

        harness.Run("Follow up with Journal of Tests", DeadlineActionKind.Postpone);
        Assert.IsNull(harness.Row("Draft the cover letter").Postpone, "One row's choices at a time.");
        DeadlinePostponeViewModel followUp = harness.Row("Follow up with Journal of Tests").Postpone!;
        Assert.AreEqual("Postpone the follow-up", followUp.Heading);
        Assert.AreEqual("This changes the follow-up date on the Journal of Tests submission. The manuscript page shows the same date.", followUp.Note);
        Assert.IsTrue(followUp.Choices[0].IsChecked, "An overdue date: tomorrow.");

        harness.Run("Revision due", DeadlineActionKind.Postpone);
        DeadlinePostponeViewModel revision = harness.Row("Revision due").Postpone!;
        Assert.AreEqual("Postpone the revision deadline", revision.Heading);
        Assert.AreEqual("This changes the revision deadline on the editorial decision. The manuscript page shows the same date.", revision.Note);
        Assert.AreEqual(Today.AddDays(10), revision.PickedDate, "A later date starts the field.");

        harness.Run("Revision has no deadline", DeadlineActionKind.SetDeadline);
        DeadlinePostponeViewModel undated = harness.Row("Revision has no deadline").Postpone!;
        Assert.AreEqual("Set the revision deadline", undated.Heading);
        Assert.AreEqual("The deadline is saved on the latest editorial decision, as if you had entered it there.", undated.Note);
        Assert.AreEqual("Set to Oct 17", undated.ApplyText);

        undated.CancelCommand.Execute(null);
        Assert.IsFalse(harness.Page.Rows.Any(row => row.IsPostponing), "Cancel closes the choices.");
        Assert.AreEqual(0, harness.Session.SavesAsked, "And changes nothing.");
    }

    // PostponeDeadline and ChangeDeadlineDate (:381-391, 431-456): the date
    // written to the reminder, the library saved, the line, the list again.
    [TestMethod]
    public void PostponeWritesTheReminderAndSaves()
    {
        var harness = new Harness(Library()).Saving(SaveOutcome.Saved(null));
        harness.Show();
        ManuscriptReminder reminder = Find(harness, "Letter paper").Reminders[0];

        harness.Run("Draft the cover letter", DeadlineActionKind.Postpone);
        harness.Row("Draft the cover letter").Postpone!.ApplyCommand.ExecuteAsync(null).GetAwaiter().GetResult();

        Assert.AreEqual(Today.AddDays(7), reminder.DueDate);
        Assert.AreEqual(1, harness.Session.SavesAsked);
        Assert.AreEqual("Moved \"Draft the cover letter\" to Oct 23.", harness.Log.Last);
        Assert.IsFalse(harness.Page.Rows.Any(row => row.IsPostponing));
        Assert.AreEqual("in 7 days", harness.Row("Draft the cover letter").WhenText, "The list is filled again.");
        Assert.AreEqual("0 due today", harness.Page.Glance[1].Text);
    }

    // A save's warning follows the action's line (LibrarySaveReport.WithWarning).
    [TestMethod]
    public void ASavesWarningFollowsTheLine()
    {
        var harness = new Harness(Library()).Saving(SaveOutcome.Saved("A file was in use."));
        harness.Show();

        harness.Run("Draft the cover letter", DeadlineActionKind.Done);

        Assert.AreEqual(LibrarySaveReport.WithWarning("Marked \"Draft the cover letter\" done.", "A file was in use."), harness.Log.Last);
    }

    // A refused save takes the change back: the row stays as it was.
    [TestMethod]
    public void ARefusedSaveLeavesTheRowAsItWas()
    {
        var harness = new Harness(Library()).Saving(SaveOutcome.Refused);
        harness.Show();
        ManuscriptReminder reminder = Find(harness, "Letter paper").Reminders[0];

        harness.Run("Draft the cover letter", DeadlineActionKind.Postpone);
        harness.Row("Draft the cover letter").Postpone!.ApplyCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Assert.AreEqual(Today, reminder.DueDate, "The date is put back.");
        Assert.AreEqual("today", harness.Row("Draft the cover letter").WhenText);
        Assert.AreEqual(BoardViewModel.BusyTryAgain, harness.Log.Last);

        harness.Run("Draft the cover letter", DeadlineActionKind.Done);
        Assert.IsFalse(reminder.IsCompleted, "Done is taken back.");
        Assert.IsNull(reminder.CompletedDate);
        Assert.AreEqual(2, harness.Session.SavesAsked);
    }

    // A failed save keeps the change and the failure line (LibrarySaveReport's rule).
    [TestMethod]
    public void AFailedSaveKeepsTheChangeAndSaysSo()
    {
        var harness = new Harness(Library()).Saving(SaveOutcome.Failed("The disk is full."));
        harness.Show();

        harness.Run("Draft the cover letter", DeadlineActionKind.Done);

        Assert.IsTrue(Find(harness, "Letter paper").Reminders[0].IsCompleted);
        Assert.AreEqual(LibrarySaveReport.CouldNotSave("The disk is full."), harness.Log.Last);
    }

    // A reminder gone from its record since the list was filled: the core's
    // refusal is an in-window notice (map rows 10 and 12), nothing is saved.
    // A fault after the save is no refusal: it goes on to the error path
    // (LibrarySaveReport), and the saved change stays.
    [TestMethod]
    public void OnlyTheChangesOwnRefusalIsANotice()
    {
        var harness = new Harness(Library()).Saving(SaveOutcome.Saved(null));
        harness.Show();
        DeadlineActionViewModel done = harness.Row("Draft the cover letter").Action(DeadlineActionKind.Done);
        Find(harness, "Letter paper").Reminders.RemoveAt(0);
        harness.Page.RunAsync(done).GetAwaiter().GetResult();
        Assert.AreEqual("This reminder no longer exists.", harness.Log.Last);
        Assert.AreEqual(0, harness.Session.SavesAsked);

        harness.Log.Faults = text => text.StartsWith("Saved locally", StringComparison.Ordinal);
        DeadlineActionViewModel pilot = harness.Row("Outline the pilot study").Action(DeadlineActionKind.Done);
        Assert.ThrowsExactly<InvalidOperationException>(() => harness.Page.RunAsync(pilot).GetAwaiter().GetResult());
        Assert.AreEqual(1, harness.Session.SavesAsked);
        Assert.IsTrue(Find(harness, "Pilot paper").Reminders[0].IsCompleted, "The saved change stays.");
        Assert.IsFalse(harness.Log.Notices.Contains("The line could not be shown."), "The fault is not shown as a refusal.");
    }

    // Set Deadline on a revision with no date writes the latest decision's deadline.
    [TestMethod]
    public void SetDeadlineWritesTheLatestDecision()
    {
        var harness = new Harness(Library()).Saving(SaveOutcome.Saved(null));
        harness.Show();
        EditorialDecisionEvent decision = Find(harness, "Undated paper").Submissions[0].Decisions[0];

        harness.Run("Revision has no deadline", DeadlineActionKind.SetDeadline);
        harness.Row("Revision has no deadline").Postpone!.ApplyCommand.ExecuteAsync(null).GetAwaiter().GetResult();

        Assert.AreEqual(Today.AddDays(1), decision.RevisionDeadline);
        Assert.AreEqual("Set the revision deadline to Oct 17.", harness.Log.Last);
        Assert.IsTrue(harness.Page.Rows.Any(row => row.Title == "Revision due" && row.WhenText == "tomorrow"));
    }

    // CompleteDeadlineReminder (:478-502): done on the session's day.
    [TestMethod]
    public void DoneMarksTheReminderDoneOnTheSessionsDay()
    {
        var harness = new Harness(Library()).Saving(SaveOutcome.Saved(null));
        harness.Show();

        harness.Run("Draft the cover letter", DeadlineActionKind.Done);

        ManuscriptReminder reminder = Find(harness, "Letter paper").Reminders[0];
        Assert.IsTrue(reminder.IsCompleted);
        Assert.AreEqual(Today, reminder.CompletedDate);
        Assert.AreEqual("Marked \"Draft the cover letter\" done.", harness.Log.Last);
        Assert.AreEqual("Done in the last 30 days: 2  ·  Show", harness.Lines[^1]);
    }

    // ClearDeadlineFollowUp (:459-475): the question, No first; Yes clears the date.
    [TestMethod]
    public void ClearFollowUpAsksAndClearsOnYes()
    {
        var no = new Harness(Library());
        no.Saving(SaveOutcome.Saved(null)).Show();
        no.Run("Follow up with Journal of Tests", DeadlineActionKind.ClearFollowUp);
        Assert.AreEqual(Today.AddDays(-4), Find(no, "Waiting paper").Submissions[0].FollowUpDate, "The default answer, No, changes nothing.");
        Assert.AreEqual(0, no.Session.SavesAsked);

        var yes = new Answering(0);
        var harness = new Harness(yes, Library()).Saving(SaveOutcome.Saved(null));
        harness.Show();
        harness.Run("Follow up with Journal of Tests", DeadlineActionKind.ClearFollowUp);

        WindowQuestion question = yes.Asked.Single();
        Assert.AreEqual("Clear Follow-up", question.Caption);
        Assert.AreEqual(
            "Clear the follow-up date for Journal of Tests?" + Environment.NewLine + Environment.NewLine + "The submission stays as it is; only its follow-up date is removed.",
            question.Text);
        CollectionAssert.AreEqual(new[] { "_Yes", "_No" }, question.Choices.ToArray());
        Assert.AreEqual(1, question.DefaultChoice, "No is the default (MessageBoxDefaultButton.Button2).");
        Assert.IsNull(Find(harness, "Waiting paper").Submissions[0].FollowUpDate);
        Assert.AreEqual("Cleared the follow-up for Journal of Tests.", harness.Log.Last);
        Assert.IsFalse(harness.Page.Rows.Any(row => row.Kind == DeadlineKind.FollowUp));
    }

    // On a library that cannot be saved the actions that write are off and
    // say why with the read-only rule's line; Open stays on.
    [TestMethod]
    public void AReadOnlyLibraryTurnsTheWritesOffWithItsLine()
    {
        foreach ((LibraryKind kind, string line) in new[] { (LibraryKind.Example, LibraryWrites.ReadOnlyLine), (LibraryKind.Snapshot, LibraryWrites.ReadOnlyLine) })
        {
            var harness = new Harness(Library());
            harness.Session.Kind = kind;
            harness.Show();

            foreach ((string title, DeadlineActionKind action) in new[]
            {
                ("Draft the cover letter", DeadlineActionKind.Done),
                ("Draft the cover letter", DeadlineActionKind.Postpone),
                ("Follow up with Journal of Tests", DeadlineActionKind.ClearFollowUp),
                ("Revision has no deadline", DeadlineActionKind.SetDeadline),
            })
            {
                DeadlineActionViewModel off = harness.Row(title).Action(action);
                Assert.IsFalse(off.IsEnabled, $"{kind}: {off.Text} is off.");
                Assert.IsFalse(off.RunCommand.CanExecute(null));
                Assert.AreEqual(line, off.WhyOff, $"{kind}: {off.Text} says why.");
                Assert.AreEqual(line, off.HelpText);
            }

            Assert.IsTrue(harness.Row("Follow up with Journal of Tests").Action(DeadlineActionKind.Open).IsEnabled, "Open writes nothing.");
            harness.Run("Draft the cover letter", DeadlineActionKind.Done);
            Assert.IsFalse(Find(harness, "Letter paper").Reminders[0].IsCompleted, "An off action does nothing.");
            Assert.AreEqual(0, harness.Session.SavesAsked);

            // Choices opened before the library turned read-only cannot apply.
            harness.Page.OpenPostpone(harness.Row("Outline the pilot study"));
            DeadlinePostponeViewModel choices = harness.Row("Outline the pilot study").Postpone!;
            Assert.AreEqual(line, choices.WhyOff);
            Assert.IsFalse(choices.ApplyCommand.CanExecute(null));
        }
    }

    // OpenDeadline (:356-378): the manuscript through the navigator.
    [TestMethod]
    public void OpenGoesToTheManuscriptThroughTheNavigator()
    {
        var harness = new Harness(Library());
        harness.Navigator.GoAsync(PageRequest.ForPage(PageKey.Deadlines)).GetAwaiter().GetResult();
        Assert.IsInstanceOfType<DeadlinesViewModel>(harness.Navigator.CurrentPage);
        var page = (DeadlinesViewModel)harness.Navigator.CurrentPage!;

        page.Rows.Single(row => row.Title == "Follow up with Journal of Tests").Action(DeadlineActionKind.Open).RunCommand.ExecuteAsync(null).GetAwaiter().GetResult();

        Assert.AreEqual(PageRequest.ManuscriptAt(Find(harness, "Waiting paper").Id), harness.Navigator.Current);
        Assert.AreEqual(PageKey.Manuscript, harness.Made.Last().Key);
    }

    // OpenDeadline (:367-371): a follow-up opens the real manuscript page at
    // its Submissions section (ShowSubmission).
    [TestMethod]
    public void OpenAFollowUpLandsOnTheSubmissionsSection()
    {
        var harness = new Harness(Library());
        var catalog = new PageCatalog(PageCatalog.Standard.Rows.Select(row => row.Key == PageKey.Deadlines || row.Key == PageKey.Manuscript ? row : row with { Make = _ => new FakePage(row.Key) }));
        var navigator = new Navigator(catalog, harness.Session, harness.Log, new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(navigator.GoAsync(PageRequest.ForPage(PageKey.Deadlines)).GetAwaiter().GetResult());
        var page = (DeadlinesViewModel)navigator.CurrentPage!;

        page.Rows.Single(row => row.Title == "Follow up with Journal of Tests").Action(DeadlineActionKind.Open).RunCommand.ExecuteAsync(null).GetAwaiter().GetResult();

        var manuscript = (PaperRoute.ViewModels.ManuscriptPage.ManuscriptEditorViewModel)navigator.CurrentPage!;
        Assert.AreEqual(Find(harness, "Waiting paper").Id, navigator.Current?.ManuscriptId);
        Assert.AreEqual(PaperRoute.ViewModels.ManuscriptPage.ManuscriptSectionKeys.Submissions, manuscript.SelectedSection?.Key);
    }

    // OpenDeadline (:367-371) and ShowSubmission (EditManuscriptForm.vb:721-733):
    // a follow-up on an older submission lands on the Submissions section with
    // that submission selected, not the most recent one the list starts on.
    [TestMethod]
    public void OpenAFollowUpSelectsItsSubmission()
    {
        Manuscript paper = Waiting("Two journals paper", 30).With(Submission(200, (EditorialDecision.Rejected, 150, null)));
        JournalSubmission older = paper.Submissions[1];
        older.JournalName = "Older Journal";
        older.FollowUpDate = Today.AddDays(-2);
        JournalSubmission newer = paper.Submissions[0];
        newer.JournalName = "Newer Journal";
        var harness = new Harness(paper);
        var catalog = new PageCatalog(PageCatalog.Standard.Rows.Select(row => row.Key == PageKey.Deadlines || row.Key == PageKey.Manuscript ? row : row with { Make = _ => new FakePage(row.Key) }));
        var navigator = new Navigator(catalog, harness.Session, harness.Log, new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(navigator.GoAsync(PageRequest.ForPage(PageKey.Deadlines)).GetAwaiter().GetResult());
        var page = (DeadlinesViewModel)navigator.CurrentPage!;

        page.Rows.Single(row => row.Title == "Follow up with Older Journal").Action(DeadlineActionKind.Open).RunCommand.ExecuteAsync(null).GetAwaiter().GetResult();

        var manuscript = (PaperRoute.ViewModels.ManuscriptPage.ManuscriptEditorViewModel)navigator.CurrentPage!;
        var submissions = manuscript.Sections.OfType<PaperRoute.ViewModels.ManuscriptPage.Submissions.SubmissionsSection>().Single();
        Assert.AreSame(submissions, manuscript.SelectedSection);
        Assert.AreEqual(older.Id, submissions.SelectedRow?.Id, "Open did not select the follow-up's submission.");
        Assert.AreEqual("Older Journal", submissions.DetailJournal);
    }

    // The list's stops (DeadlineList.vb:772-793): Up and Down between rows,
    // stopping at the ends; Left and Right through the Done line too, wrapping.
    [TestMethod]
    public void TheStopsMoveAsTodaysList()
    {
        var harness = new Harness(Library());
        harness.Show();
        DeadlinesViewModel page = harness.Page;
        List<DeadlineRowViewModel> rows = [.. page.Rows];
        DeadlineDoneLineViewModel line = page.Entries.OfType<DeadlineDoneLineViewModel>().Single();

        Assert.AreSame(rows[1], page.NextRow(rows[0], forward: true));
        Assert.IsNull(page.NextRow(rows[0], forward: false), "Up stops at the first row.");
        Assert.IsNull(page.NextRow(rows[^1], forward: true), "Down stops at the last row, before the Done line.");
        Assert.AreSame(rows[^1], page.NextRow(line, forward: false), "Up from the Done line: the last row.");
        Assert.AreSame(line, page.NextStop(rows[^1], forward: true));
        Assert.AreSame(rows[0], page.NextStop(line, forward: true), "Right wraps.");
        Assert.AreSame(line, page.NextStop(rows[0], forward: false), "Left wraps.");
        Assert.AreSame(rows[0], page.FirstStop);
        Assert.AreSame(line, page.LastStop);

        page.MakeCurrent(rows[2]);
        Assert.AreSame(rows[2], page.Current);
        Assert.AreEqual(1, page.Entries.Count(entry => entry.IsCurrent));
        page.FilterText = string.Empty + " ";
        Assert.AreEqual(rows[2].Title, page.Current is DeadlineRowViewModel current ? current.Title : null, "A refill keeps the stop by its place.");
    }
}
