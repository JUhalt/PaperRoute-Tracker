using Avalonia.Controls;
using Avalonia.Threading;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.ManuscriptPage.Submissions.Decisions;
using PaperRoute.Desktop.Shared;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;
using PaperRoute.ViewModels.Shared;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Assistant;

// The dates and the notes of Read Decision Letter's decision step (#422,
// build 7, ASSISTLETTERS; DecisionEditor.Letter.cs), as 1.0.x's Add Decision
// window took them from a letter (AddDecisionForm.UseProposal and
// DecisionDateChanged): a deadline given as a period follows a corrected
// decision date until the person sets the deadline, one given as a date never
// moves, a date at an end of the calendar neither fails nor changes, and the
// letter is kept whole. The core reads each answer; no page is opened.
[TestClass]
public sealed class DecisionStepTests
{
    private static readonly DateTime s_today = LetterText.Now.Date;

    // An email's text with no date: the period is counted from today, then
    // from each decision date the person gives, also while the deadline is
    // not set. The last day of the calendar is taken, and left again.
    [TestMethod]
    public void APeriodDeadlineFollowsACorrectedDecisionDateUntilItIsSet()
    {
        DecisionEditor editor = Step(Answer(days: 60, quote: LetterText.DeadlineQuote));
        Assert.AreEqual((s_today, true, s_today.AddDays(60)), (editor.DecisionDate, editor.IsDeadlineSet, editor.DeadlineDate));
        Assert.Contains("Decision date: not found in the letter; today's date is filled in.", editor.Banner);
        Assert.EndsWith("Revision deadline: 60 days after Oct 1, 2026 (today), from \u201c" + LetterText.DeadlineQuote + "\u201d", editor.Banner);

        foreach (int back in new[] { 17, 12 })
        {
            editor.DecisionDate = s_today.AddDays(-back);
            Assert.AreEqual(s_today.AddDays(60 - back), editor.DeadlineDate, $"It is not counted from the decision date {back} days ago.");
        }

        Assert.EndsWith("Revision deadline: 60 days after Sep 19, 2026 (the decision date), from \u201c" + LetterText.DeadlineQuote + "\u201d", editor.Banner);

        editor.IsDeadlineSet = false;
        editor.DecisionDate = s_today.AddDays(-10);
        editor.IsDeadlineSet = true;
        Assert.AreEqual(s_today.AddDays(50), editor.DeadlineDate, "It did not follow while the deadline was not set.");
        Assert.Contains("60 days after Sep 21, 2026 (the decision date)", editor.Banner);

        editor.DecisionDate = DateTime.MaxValue;
        Assert.AreEqual(DateTime.MaxValue.Date, editor.DeadlineDate);
        editor.DecisionDate = s_today.AddDays(-12);
        Assert.AreEqual(s_today.AddDays(48), editor.DeadlineDate, "It did not come back from the last day of the calendar.");

        // The deadline set by the person is theirs, and the banner says no other.
        string said = editor.Banner;
        editor.DeadlineDate = s_today.AddDays(90);
        editor.DecisionDate = s_today.AddDays(-20);
        Assert.AreEqual((s_today.AddDays(90), said), (editor.DeadlineDate, editor.Banner), "The deadline the person set moved.");
        EditorialDecisionEvent built = editor.Build()!;
        Assert.AreEqual((s_today.AddDays(-20), (DateTime?)s_today.AddDays(90)), (built.DecisionDate, built.RevisionDeadline));
    }

    // Typed and kept with the keyboard still in the box: a deadline typed is
    // the person's as one chosen is, and one worked out follows a decision
    // date typed.
    [TestMethod]
    public void ADateStillBeingTypedCountsToo()
    {
        DecisionEditor editor = Step(LetterText.Answer);
        editor.DeadlineTyped.Type(DateRule.Write(new DateTime(2026, 12, 24)));
        editor.DecisionDate = new DateTime(2026, 9, 20);
        Assert.AreEqual(new DateTime(2026, 11, 14), editor.DeadlineDate, "Another date was put in the box that is typed in.");
        EditorialDecisionEvent built = editor.Build()!;
        Assert.AreEqual((new DateTime(2026, 9, 20), (DateTime?)new DateTime(2026, 12, 24)), (built.DecisionDate, built.RevisionDeadline), "The deadline typed is lost.");

        editor = Step(LetterText.Answer);
        editor.DecisionDateTyped.Type(DateRule.Write(new DateTime(2026, 9, 20)));
        built = editor.Build()!;
        Assert.AreEqual((new DateTime(2026, 9, 20), (DateTime?)new DateTime(2026, 11, 19)), (built.DecisionDate, built.RevisionDeadline), "The deadline does not follow the decision date typed.");
    }

    // A deadline the letter states as a date stays; with a letter's date far
    // from today none is filled in, and none that comes later is worked out;
    // and a letter that gives no deadline is not said to have one.
    [TestMethod]
    public void OnlyAPeriodIsWorkedOut()
    {
        DecisionEditor stated = Step(Answer(date: "2026-09-15", deadline: "2026-11-30"));
        string said = stated.Banner;
        Assert.EndsWith("Revision deadline: Stated in the letter", said);
        stated.DecisionDate = new DateTime(2026, 9, 1);
        Assert.AreEqual((true, new DateTime(2026, 11, 30), said), (stated.IsDeadlineSet, stated.DeadlineDate, stated.Banner));

        DecisionEditor far = Step(Answer(date: "2022-03-03", days: 60, quote: LetterText.DeadlineQuote));
        Assert.AreEqual((s_today, false), (far.DecisionDate, far.IsDeadlineSet));
        Assert.EndsWith(
            string.Join(Environment.NewLine,
                "Decision date: the letter's date, Mar 3, 2022, is far from today, so today's date is filled in. Check it.",
                "Revision deadline: not filled in, because the letter's date needs checking; the letter says \u201c" + LetterText.DeadlineQuote + "\u201d. Set it below."),
            far.Banner);
        far.DecisionDate = new DateTime(2026, 9, 10);
        Assert.AreEqual((false, s_today.AddDays(DecisionTexts.DeadlineDays)), (far.IsDeadlineSet, far.DeadlineDate));

        Assert.EndsWith("Revision deadline: none found in the letter.", Step(Answer(date: "2022-03-03")).Banner);
    }

    // The core gives none of these today: it holds a letter's dates against
    // today's. The step takes them all the same, and keeps what it shows.
    [TestMethod]
    public void ProposedDatesStayWithinTheCalendar()
    {
        DecisionEditor early = Step(new DecisionLetterProposal
        {
            Decision = EditorialDecision.MinorRevision,
            DecisionDate = new DateTime(2026, 9, 15),
            RevisionDeadline = new DateTime(2026, 9, 1),
            DeadlineBasis = "Stated in the letter",
        });
        Assert.AreEqual((EditorialDecision.MinorRevision, true, new DateTime(2026, 9, 15)), (early.SelectedChoice?.Decision, early.IsDeadlineSet, early.DeadlineDate), "The deadline stands before the decision.");
        Assert.Contains("Revision deadline: Stated in the letter", early.Banner);
        Assert.AreEqual((DateTime?)new DateTime(2026, 9, 15), early.Build()!.RevisionDeadline);

        EditorialDecisionEvent built = Step(EndsOfTheCalendar()).Build()!;
        Assert.AreEqual((new DateTime(1700, 1, 1), (DateTime?)new DateTime(9999, 12, 31), string.Empty), (built.DecisionDate, built.RevisionDeadline, built.Notes));

        // A period that would end after the last day ends on it.
        DecisionEditor last = Step(new DecisionLetterProposal
        {
            Decision = EditorialDecision.MajorRevision,
            DecisionDate = new DateTime(9999, 12, 1),
            RevisionDeadline = new DateTime(9999, 12, 31),
            DeadlineDays = 730,
        });
        last.DecisionDate = new DateTime(9999, 12, 2);
        Assert.AreEqual(new DateTime(9999, 12, 31), last.DeadlineDate);
    }

    // The boxes show the ends of the calendar, their month opens there, and
    // they give back the dates they were given.
    [TestMethod]
    public void TheDateBoxesTakeTheEndsOfTheCalendar() => Headless.Run(() =>
    {
        DecisionEditor editor = Step(EndsOfTheCalendar());
        Window window = Show(editor, out DecisionEditorView view);
        foreach ((string name, DateTime date) in new[] { ("DecisionDateBox", new DateTime(1700, 1, 1)), ("DecisionDeadlineBox", new DateTime(9999, 12, 31)) })
        {
            TypedDateBox box = view.FindControl<TypedDateBox>(name)!;
            Assert.AreEqual(DateRule.Write(date), box.Text, name);
            box.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();
            box.IsDropDownOpen = false;
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(date, box.SelectedDate, name + " changed its date.");
        }

        EditorialDecisionEvent built = editor.Build()!;
        Assert.AreEqual((new DateTime(1700, 1, 1), (DateTime?)new DateTime(9999, 12, 31)), (built.DecisionDate, built.RevisionDeadline));
        window.Close();
        Dispatcher.UIThread.RunJobs();
    });

    // The notes are the whole letter, longer than the old box's usual limit,
    // and it can still be typed in; so can a long note that was kept before.
    [TestMethod]
    public void ALongLetterIsKeptWholeInTheNotes() => Headless.Run(() =>
    {
        string letter = string.Join(Environment.NewLine, Enumerable.Repeat("The reviewers ask for a longer account of the method.", 800));
        Assert.IsGreaterThan(40000, letter.Length);
        var kept = new EditorialDecisionEvent { Decision = EditorialDecision.MajorRevision, DecisionDate = s_today, Notes = letter };
        foreach (DecisionEditor editor in new[] { Step(EndsOfTheCalendar(), letter), DecisionEditor.ForEdit(new Host(), Guid.NewGuid(), kept, s_today, "Field") })
        {
            Window window = Show(editor, out DecisionEditorView view);
            TextBox notes = view.FindControl<TextBox>("DecisionNotesBox")!;
            Assert.AreEqual((letter, 0), (notes.Text, notes.MaxLength), "The notes are cut, or can be typed in only up to a limit.");
            Assert.AreEqual(letter, editor.Build()!.Notes);
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    });

    private static DecisionLetterProposal EndsOfTheCalendar() => new()
    {
        Decision = EditorialDecision.Accepted,
        DecisionDate = new DateTime(1700, 1, 1),
        RevisionDeadline = new DateTime(9999, 12, 31),
    };

    private static string Answer(string date = "", string deadline = "", int days = 0, string quote = "") =>
        $$"""{"decision":"major_revision","decision_quote":"","decision_date":"{{date}}","deadline_date":"{{deadline}}","deadline_days":{{days}},"deadline_quote":"{{quote}}","comments":[]}""";

    // The step as it opens from an answer the core read today.
    private static DecisionEditor Step(string answer) =>
        Step(AssistantService.ReadLetterReply(new AssistantReply { Text = answer, ProviderName = "Claude", Model = "claude-opus-5-5" }, LetterText.Letter, s_today), LetterText.Letter);

    private static DecisionEditor Step(DecisionLetterProposal proposal, string letter = "") =>
        DecisionEditor.ForLetter(new Host(), Guid.NewGuid(), s_today, new AcceptedLetter(proposal, letter, null, 1, []), "Field");

    private static Window Show(DecisionEditor editor, out DecisionEditorView view)
    {
        view = new DecisionEditorView { DataContext = editor };
        var window = new Window { Content = view, Width = 700, Height = 700 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    // The place the step is open in; nothing is kept in it here.
    private sealed class Host : IDecisionHost
    {
        public bool CanChange => true;

        public Task CommitAsync(DecisionEditor editor) => Task.CompletedTask;

        public void Cancel(DecisionEditor editor)
        {
        }
    }
}
