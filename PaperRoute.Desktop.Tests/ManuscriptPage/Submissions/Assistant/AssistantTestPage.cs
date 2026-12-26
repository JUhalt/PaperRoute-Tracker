using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage.Authors;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Assistant;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Responses;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Assistant;

// The shell's manuscript page at a paper's Submissions with its assistant
// panels (#422, build 7, ASSISTLETTERS), over a library in memory that saves
// through the store in memory, on an interface thread the test drives. The
// assistant is the fake, the gate the fake gate, and the core's clock stands
// on the letter's day: nothing touches a disk, a key store or the network.
internal sealed class AssistantTestPage : IDisposable
{
    private readonly FixedClock _clock = new(LetterText.Now);

    private AssistantTestPage(Manuscript paper, bool canSave, bool isOn)
    {
        Session = new AuthorsTestSession([paper], new AuthorLibraryData());
        Session.Store.CanSave = canSave;
        Navigator = new Navigator(PageCatalog.Standard, Session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
        Task<bool> shown = Ui.Enter(() => Navigator.GoAsync(new PageRequest(PageKey.Manuscript, paper.Id, SubmissionsSection.SectionKey)));
        Assert.IsTrue(Ui.RunUntil(() => shown.IsCompleted, StageMachineTests.Limit) && shown.Result, "The navigator did not show the manuscript page.");
        Frame = (ManuscriptEditorViewModel)Navigator.CurrentPage!;
        Frame.PageInteractions = Questions;
        Online.CurrentAssistant = isOn ? FakeOnlineServices.Claude : null;
        Use(Decisions.Letter);
        Use(Responses.Letter);
        Use(Responses.StartingPoint);
    }

    public InterfaceThread Ui { get; } = new();

    public FakeOnlineServices Online { get; } = new();

    public FakeAssistant Assistant { get; } = new();

    public SubmissionsInteractions Questions { get; } = new();

    public AuthorsTestSession Session { get; }

    public Navigator Navigator { get; }

    public ManuscriptEditorViewModel Frame { get; }

    public SubmissionsSection Section => Frame.Sections.OfType<SubmissionsSection>().Single();

    public DecisionsList Decisions => Section.Decisions;

    public ReviewerResponsesList Responses => Section.Responses;

    public Manuscript Saved => Session.Store.Manuscripts.Single();

    public Manuscript Working => Frame.Copy.Working;

    // The first submission of the working copy.
    public JournalSubmission Submission => Working.Submissions[0];

    public static AssistantTestPage Open(Manuscript paper, bool canSave = true, bool isOn = true) => new(paper, canSave, isOn);

    // A paper with the submissions given, the first selected.
    public static Manuscript Paper(params JournalSubmission[] submissions)
    {
        Manuscript paper = Papers.Paper("A Study of Decision Letters", PaperStage.UnderReview, journal: "Journal of Examples");
        paper.Submissions.AddRange(submissions.Length > 0 ? submissions : [Submitted()]);
        return paper;
    }

    public static JournalSubmission Submitted(params EditorialDecisionEvent[] decisions)
    {
        var submission = new JournalSubmission { JournalName = "Journal of Examples", SubmittedDate = new DateTime(2026, 7, 1) };
        submission.Decisions.AddRange(decisions);
        return submission;
    }

    public void Answers(string text) => Assistant.Answer = _ => Task.FromResult(new AssistantReply { Text = text, ProviderName = "Claude", Model = "claude-opus-5-5" });

    public void Do(Action action) => Ui.Do(action);

    public void Press(System.Windows.Input.ICommand command) => Ui.Do(() =>
    {
        Assert.IsTrue(command.CanExecute(null), "The command pressed is off.");
        command.Execute(null);
    });

    public void WaitFor(Func<bool> state, string what) => Assert.IsTrue(Ui.RunUntil(state, StageMachineTests.Limit), what);

    public static StageViewModel PanelOf(AssistantPlace place) => place.Panel ?? throw new AssertFailedException("The panel is not open.");

    // Run, to its review, answering Before Sending with Send.
    public StageViewModel RunToReview(AssistantPlace place)
    {
        StageViewModel panel = PanelOf(place);
        Press(panel.RunCommand);
        WaitFor(() => panel.Step is StageStep.Review or StageStep.Consent, "The run did not reach its review: " + panel.StatusLine);
        if (panel.Step == StageStep.Consent)
        {
            Press(panel.SendCommand);
            WaitFor(() => panel.Step == StageStep.Review, "The run did not reach its review: " + panel.StatusLine);
        }

        return panel;
    }

    // Apply, to the panel's end or back at its review with a line.
    public void Apply(StageViewModel panel)
    {
        Press(panel.ApplyCommand);
        WaitFor(() => !panel.IsOpen || panel.Step == StageStep.Review, "Apply neither closed the panel nor came back to its review.");
    }

    public bool Save()
    {
        Task<bool> saved = Ui.Enter(() => Frame.SaveAsync());
        WaitFor(() => saved.IsCompleted, "The save did not end.");
        return saved.Result;
    }

    public void Dispose() => _clock.Dispose();

    private void Use(AssistantPlace place)
    {
        Do(() =>
        {
            place.Online = Online;
            place.Source = () => Assistant;
        });
    }
}
