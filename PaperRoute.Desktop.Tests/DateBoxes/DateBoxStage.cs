using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Deadlines;
using PaperRoute.Desktop.Deadlines.Reminders;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Deadlines;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Versions;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.DateBoxes;

// Every place a person types a date.
public enum DateBoxPlace
{
    Correspondence,
    DecisionDate,
    DecisionDeadline,
    OverviewDecisionDeadline,
    SubmissionDeadline,
    Submitted,
    FollowUp,
    VersionDate,
    NewDeadline,
    Reminder,
    Postpone,
}

// The app's window open at one of its date boxes, over a library the test
// wrote and loaded: the box, the keyboard in its text field, the editor's
// own button, the page's Save, and the date as the library holds it. Made
// and closed inside Headless.Run.
internal sealed class DateBoxStage : IDisposable
{
    public const string NewTitle = "A Study With a First Deadline";

    // The date each box opens with, and a date whose day and month could be
    // taken for each other.
    public static readonly DateTime Opened = new(2026, 11, 20);

    public static readonly DateTime Wanted = new(2027, 3, 5);

    private static readonly Guid s_reminder = new("5f5b2f0e-64f4-4c6b-9f0e-8f3a5f0c2d11");

    private readonly PageWindow _window;

    private readonly ILibrarySession _session;

    private DateBoxStage(PageWindow window, ILibrarySession session, DateBoxPlace place)
    {
        _window = window;
        _session = session;
        Place = place;
    }

    public DateBoxPlace Place { get; }

    public PageWindow Window => _window;

    public ShellViewModel Shell => _window.Board.Shell;

    public bool IsOnDeadlines => Place is DateBoxPlace.Reminder or DateBoxPlace.Postpone;

    // The paper the boxes are opened on: in Revision, its latest submission
    // with a follow-up, a decision with a deadline and a correspondence item,
    // a version and a reminder, each dated Opened.
    public static Guid Prepare(ILibrarySession session)
    {
        Manuscript paper = Paper(session.Manuscripts);
        JournalSubmission latest = Latest(paper);
        latest.SubmittedDate = Opened;
        latest.FollowUpDate = Opened;
        EditorialDecisionEvent decision = latest.Decisions.OrderBy(item => item.DecisionDate).Last();
        decision.DecisionDate = Opened;
        decision.RevisionDeadline = Opened;
        latest.Correspondence.Clear();
        latest.Correspondence.Add(new CorrespondenceItem { Title = "The editor's letter", ItemDate = Opened });
        paper.Versions.Clear();
        paper.Versions.Add(new ManuscriptVersion { Label = "Working draft", CreatedDate = Opened });
        paper.Reminders.Add(new ManuscriptReminder { Id = s_reminder, Title = "Check the date box", DueDate = Opened });
        return paper.Id;
    }

    // The date the library holds for the box.
    public static DateTime? Read(IEnumerable<Manuscript> library, DateBoxPlace place)
    {
        if (place == DateBoxPlace.NewDeadline)
        {
            return library.SingleOrDefault(item => item.Title == NewTitle)?.Reminders.SingleOrDefault()?.DueDate;
        }

        Manuscript paper = library.Single(item => item.Reminders.Any(reminder => reminder.Id == s_reminder));
        JournalSubmission latest = Latest(paper);
        return place switch
        {
            DateBoxPlace.Correspondence => latest.Correspondence.Single().ItemDate,
            DateBoxPlace.DecisionDate => latest.Decisions.OrderBy(item => item.DecisionDate).Last().DecisionDate,
            DateBoxPlace.DecisionDeadline or DateBoxPlace.OverviewDecisionDeadline or DateBoxPlace.SubmissionDeadline =>
                latest.Decisions.OrderBy(item => item.DecisionDate).Last().RevisionDeadline,
            DateBoxPlace.Submitted => latest.SubmittedDate,
            DateBoxPlace.FollowUp => latest.FollowUpDate,
            DateBoxPlace.VersionDate => paper.Versions.Single().CreatedDate,
            _ => paper.Reminders.Single(reminder => reminder.Id == s_reminder).DueDate,
        };
    }

    // The window at the box's place, its editor open; with the keys of a Mac
    // besides, taken from the shell's own table, when asked.
    public static DateBoxStage Open(ILibrarySession session, DateBoxPlace place, bool macKeys = false)
    {
        PageWindow window = PageWindow.Show(session);
        if (macKeys)
        {
            foreach (ShellKey row in ShellKeys.Table)
            {
                if (row.Command(window.Board.Shell) is { } command)
                {
                    foreach (KeyGesture gesture in row.MacGestures)
                    {
                        window.Window.KeyBindings.Add(new KeyBinding { Gesture = gesture, Command = command });
                    }
                }
            }
        }

        var stage = new DateBoxStage(window, session, place);
        stage.OpenEditor(session);
        stage.Run();
        return stage;
    }

    public CalendarDatePicker Box
    {
        get
        {
            string name = Place switch
            {
                DateBoxPlace.Correspondence => "CorrespondenceDateBox",
                DateBoxPlace.DecisionDate => "DecisionDateBox",
                DateBoxPlace.DecisionDeadline or DateBoxPlace.OverviewDecisionDeadline => "DecisionDeadlineBox",
                DateBoxPlace.SubmissionDeadline or DateBoxPlace.NewDeadline => "DeadlineDateBox",
                DateBoxPlace.Submitted => "SubmittedBox",
                DateBoxPlace.FollowUp => "FollowUpDateBox",
                DateBoxPlace.VersionDate => "DateBox",
                DateBoxPlace.Reminder => "ReminderDueDate",
                _ => "PickedDate",
            };
            return Shown<CalendarDatePicker>(name);
        }
    }

    // The text field a person types in.
    public TextBox Field => Box.GetVisualDescendants().OfType<TextBox>().First();

    // The keyboard is in the box.
    public bool HasKeyboard => Box.IsKeyboardFocusWithin;

    // The date the editor, or the page, holds behind the box.
    public DateTime? Held => Box.SelectedDate;

    // The editor the box is in is open; the new manuscript's fields always are.
    public bool IsEditorOpen => Place switch
    {
        DateBoxPlace.Reminder => Deadlines.Rows.Any(row => row.IsEditing),
        DateBoxPlace.Postpone => Deadlines.Rows.Any(row => row.IsPostponing),
        DateBoxPlace.NewDeadline => true,
        DateBoxPlace.VersionDate => Section<VersionsSection>().Editor is not null,
        DateBoxPlace.OverviewDecisionDeadline => Section<OverviewSection>().RevisionDeadline.Editor is not null,
        DateBoxPlace.Correspondence => Section<SubmissionsSection>().Correspondence.Editor is not null,
        DateBoxPlace.DecisionDate or DateBoxPlace.DecisionDeadline => Section<SubmissionsSection>().Decisions.Editor is not null,
        DateBoxPlace.SubmissionDeadline => Section<SubmissionsSection>().Deadline is not null,
        _ => Section<SubmissionsSection>().Editor is not null,
    };

    public DeadlinesViewModel Deadlines => (DeadlinesViewModel)Shell.Navigator.CurrentPage!;

    // Whether the page or the Deadlines page holds a change not saved.
    public bool HoldsAChange()
    {
        if (!IsOnDeadlines)
        {
            return _window.Page.HasUnsavedWork;
        }

        Task<bool> leave = Deadlines.CanLeaveAsync().AsTask();
        Assert.IsTrue(BoardWindow.WaitFor(() => leave.IsCompleted, PageWindow.Limit), "The leave guard did not answer.");
        return !leave.Result;
    }

    // Types over what the box holds, the keyboard staying in it.
    public void Type(string text)
    {
        TextBox field = Field;
        field.BringIntoView();
        Run();
        Assert.IsTrue(field.Focus(NavigationMethod.Tab), $"{Place}: the date box did not take the keyboard.");
        Run();
        field.SelectAll();
        if (text.Length == 0)
        {
            _window.Press(Key.Delete);
        }
        else
        {
            Input.Keyboard.Type(_window.Window, text);
        }

        Run();
        Assert.AreEqual(text, field.Text ?? string.Empty, $"{Place}: the box does not hold what was typed.");
        Assert.IsTrue(HasKeyboard, $"{Place}: the keyboard left the box.");
    }

    // The editor's own button, as a click presses it.
    public void ClickKeep()
    {
        Button keep = Shown<Button>(Place switch
        {
            DateBoxPlace.Correspondence => "CorrespondenceSave",
            DateBoxPlace.DecisionDate or DateBoxPlace.DecisionDeadline or DateBoxPlace.OverviewDecisionDeadline => "DecisionSave",
            DateBoxPlace.SubmissionDeadline => "DeadlineSave",
            DateBoxPlace.Submitted or DateBoxPlace.FollowUp => "EditorSave",
            DateBoxPlace.VersionDate => "DoneEdit",
            DateBoxPlace.NewDeadline => "Save",
            DateBoxPlace.Reminder => "ReminderSave",
            _ => "PostponeApply",
        });
        keep.BringIntoView();
        Run();
        Assert.IsTrue(keep.IsEffectivelyEnabled, $"{Place}: the button is off.");
        _window.Click(keep);
        Settle();
    }

    // What a person who sees the editor still open does: its button, then Save.
    public void Finish()
    {
        if (IsOnDeadlines)
        {
            if (Shell.Navigator.CurrentPage is DeadlinesViewModel && IsEditorOpen)
            {
                ClickKeep();
            }

            return;
        }

        if (Shell.Navigator.CurrentPage is not ManuscriptEditorViewModel page)
        {
            return;
        }

        if (Place != DateBoxPlace.NewDeadline && IsEditorOpen)
        {
            ClickKeep();
        }

        if (page.HasUnsavedWork)
        {
            _window.Click(_window.Part<Button>("Save"));
            Settle();
        }
    }

    // The editor once more, after it was cancelled.
    public void OpenAgain()
    {
        OpenEditor(_session);
        Run();
    }

    // The page's own tab strip, or a request, shows another section; the
    // editor stays open behind it.
    public void ShowAnotherSection(bool byClick)
    {
        TabStrip strip = _window.Part<TabStrip>("SectionTabs");
        TabStripItem other = strip.GetVisualDescendants().OfType<TabStripItem>().First(item => !item.IsSelected && item.IsEffectivelyVisible);
        if (byClick)
        {
            _window.Click(other);
        }
        else
        {
            string shown = _window.Page.SelectedSection!.Key;
            Assert.IsTrue(_window.Page.ShowSection(_window.Page.Sections.First(section => section.Key != shown).Key));
        }

        Run();
        Assert.AreNotEqual(BoxSection, _window.Page.SelectedSection!.Key, $"{Place}: no other section shows.");
    }

    public void ShowBoxSection()
    {
        Assert.IsTrue(_window.Page.ShowSection(BoxSection));
        Run();
    }

    // Turns the wheel over the box, the pointer being nowhere else. What is
    // under the pointer is read from the picture last drawn, and one frame is
    // not enough: the page's move waits while the frame before it is drawn.
    public void TurnTheWheel()
    {
        Box.BringIntoView();
        Easing.WaitUntilSteady(_window.Window);
        Point over = Box.TranslatePoint(new Point(Box.Bounds.Width / 3, Box.Bounds.Height / 2), _window.Window)
            ?? throw new AssertFailedException($"{Place}: the box is not in the window.");
        var hit = _window.Window.InputHitTest(over) as Visual;
        Assert.IsTrue(hit is not null && (ReferenceEquals(hit, Box) || Box.IsVisualAncestorOf(hit)), $"{Place}: the pointer at {over} is over {hit}, not over the box.");
        _window.Window.MouseWheel(over, new Vector(0, -1));
        Run();
    }

    private string BoxSection => Place switch
    {
        DateBoxPlace.VersionDate => VersionsSection.SectionKey,
        DateBoxPlace.OverviewDecisionDeadline or DateBoxPlace.NewDeadline => OverviewSection.SectionKey,
        _ => SubmissionsSection.SectionKey,
    };

    public void Settle()
    {
        _window.Settle();
        Assert.IsTrue(BoardWindow.WaitFor(() => !_session.IsWorking, PageWindow.Limit), "The library work did not end.");
        Run();
    }

    // The box's message: its own line beside it; empty while it is hidden.
    public string Message
    {
        get
        {
            string name = Place switch
            {
                DateBoxPlace.Correspondence => "CorrespondenceDateProblem",
                DateBoxPlace.DecisionDate => "DecisionDateProblem",
                DateBoxPlace.DecisionDeadline or DateBoxPlace.OverviewDecisionDeadline => "DecisionDeadlineProblem",
                DateBoxPlace.SubmissionDeadline or DateBoxPlace.NewDeadline => "DeadlineDateProblem",
                DateBoxPlace.Submitted => "SubmittedProblem",
                DateBoxPlace.FollowUp => "FollowUpProblem",
                DateBoxPlace.VersionDate => "DateProblem",
                DateBoxPlace.Reminder => "DueDateProblem",
                _ => "PickedDateProblem",
            };
            return _window.Window.GetVisualDescendants().OfType<TextBlock>()
                .FirstOrDefault(block => block.Name == name && block.IsEffectivelyVisible)?.Text ?? string.Empty;
        }
    }

    public T Shown<T>(string name)
        where T : Control =>
        _window.Window.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name && control.IsEffectivelyVisible)
        ?? throw new AssertFailedException($"{Place}: no {typeof(T).Name} named {name} shows.");

    public void Run() => Dispatcher.UIThread.RunJobs();

    public static string Written(DateTime date) => date.ToString("d", CultureInfo.CurrentCulture);

    public void Dispose()
    {
        if (Shell.Navigator.CurrentPage is DeadlinesViewModel page)
        {
            page.ClosePostpone();
            foreach (ReminderEditorView view in _window.Window.GetVisualDescendants().OfType<ReminderEditorView>().ToList())
            {
                (view.DataContext as PaperRoute.ViewModels.Deadlines.Reminders.ReminderEditorViewModel)?.CancelCommand.Execute(null);
            }
        }

        _window.Dispose();
    }

    private T Section<T>() => _window.Page.Sections.OfType<T>().Single();

    private void OpenEditor(ILibrarySession session)
    {
        if (IsOnDeadlines)
        {
            _window.Go(PageRequest.ForPage(PageKey.Deadlines));
            DeadlineRowViewModel row = Deadlines.Rows.Single(candidate => candidate.Title == "Check the date box");
            _ = row.Action(Place == DateBoxPlace.Reminder ? DeadlineActionKind.EditReminder : DeadlineActionKind.Postpone).RunCommand.ExecuteAsync(null);
            return;
        }

        if (Place == DateBoxPlace.NewDeadline)
        {
            _window.Click(_window.Board.Find<Button>("AddButton"));
            Assert.IsTrue(BoardWindow.WaitFor(() => Shell.Navigator.Current?.Page == PageKey.Manuscript, PageWindow.Limit), "Add did not open the new page.");
            Run();
            _window.TypeInTitle(NewTitle);
            CheckBox remind = _window.Part<CheckBox>("RemindMeBox");
            remind.BringIntoView();
            Run();
            _window.Click(remind);
            Assert.IsTrue(remind.IsChecked, "Remind me is not checked.");
            return;
        }

        string key = Place switch
        {
            DateBoxPlace.VersionDate => VersionsSection.SectionKey,
            DateBoxPlace.OverviewDecisionDeadline => OverviewSection.SectionKey,
            _ => SubmissionsSection.SectionKey,
        };
        _window.Go(new PageRequest(PageKey.Manuscript, Paper(session.Manuscripts).Id, key));
        Run();
        switch (Place)
        {
            case DateBoxPlace.VersionDate:
                VersionsSection versions = Section<VersionsSection>();
                versions.SelectedRow = versions.Rows.Single();
                versions.EditDetailsCommand.Execute(null);
                break;
            case DateBoxPlace.OverviewDecisionDeadline:
                Section<OverviewSection>().RevisionDeadline.OpenCommand.Execute(null);
                break;
            case DateBoxPlace.Correspondence:
                SubmissionsSection letters = Section<SubmissionsSection>();
                letters.DetailTab = SubmissionsSection.CorrespondenceTab;
                letters.Correspondence.SelectedRow = letters.Correspondence.Rows.Single();
                letters.Correspondence.EditCommand.Execute(null);
                break;
            case DateBoxPlace.DecisionDate or DateBoxPlace.DecisionDeadline:
                SubmissionsSection history = Section<SubmissionsSection>();
                Guid decision = Latest(Paper(session.Manuscripts)).Decisions.OrderBy(item => item.DecisionDate).Last().Id;
                history.Decisions.SelectedRow = history.Decisions.Rows.Single(row => row.Id == decision);
                history.Decisions.EditCommand.Execute(null);
                break;
            case DateBoxPlace.SubmissionDeadline:
                Section<SubmissionsSection>().EditDeadlineCommand.Execute(null);
                break;
            default:
                Section<SubmissionsSection>().EditCommand.Execute(null);
                break;
        }

        Run();
        Assert.IsTrue(IsEditorOpen, $"{Place}: the editor did not open.");
    }

    private static Manuscript Paper(IEnumerable<Manuscript> library) =>
        library.FirstOrDefault(item => item.Location == ManuscriptLocation.Pipeline && item.CurrentStage == PaperStage.Revision
            && item.Submissions.Count > 0 && Latest(item).Decisions.Count > 0)
        ?? throw new AssertFailedException("The example has no Pipeline manuscript in Revision with a decision.");

    private static JournalSubmission Latest(Manuscript paper) => paper.Submissions.OrderBy(item => item.SubmittedDate).Last();
}
