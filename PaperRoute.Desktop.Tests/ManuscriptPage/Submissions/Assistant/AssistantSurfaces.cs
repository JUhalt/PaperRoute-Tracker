using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.Desktop.ManuscriptPage.Submissions.Assistant;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Journals;
using PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Responses;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Assistant;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Assistant;

// The Submissions section's assistant panels as the surface catalog makes
// them (#422, build 7, ASSISTLETTERS), at the example's first Pipeline
// manuscript whose latest submission has reviewer comments: Read Decision
// Letter before Read Letter, with the letter's proposals, and in its decision
// step; Add from Letter with its proposals; and Suggest a Starting Point in
// the comment editor, before it sends and with its suggestion. The assistant
// is a server at an address of the documentation's own that needs no key, and
// the test's own assistant answers for it: no key store is read, nothing is
// sent and nothing is saved.
internal static class AssistantSurfaces
{
    // The whole of a review: what was read, the rows, the row edited.
    public const double ReviewHeight = 1500;

    public static ManuscriptPageView LetterBefore(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, SubmissionsSection section) = Open(session);
        OpenLetter(section);
        return View(page);
    }

    public static ManuscriptPageView LetterReview(ILibrarySession? session) => View(Reviewed(session).Page);

    // A letter with no comments: the decision, over the letter itself.
    public static ManuscriptPageView LetterWithoutComments(ILibrarySession? session) => View(Reviewed(session, LetterText.NothingFound).Page);

    public static ManuscriptPageView LetterDecision(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, SubmissionsSection section) = Reviewed(session);
        section.Decisions.Letter.Panel!.ApplyCommand.Execute(null);
        return section.Decisions.Editor is { HasBanner: true }
            ? View(page)
            : throw new InvalidOperationException("Stage/DecisionLetter: the decision step did not open.");
    }

    // Add from Letter, for a decision already recorded, with its proposals.
    public static ManuscriptPageView LetterRecorded(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, SubmissionsSection section) = Open(session);
        section.DetailTab = SubmissionsSection.ResponsesTab;
        section.Responses.Letter.Source = () => Answering(LetterText.Answer);
        section.Responses.AddFromLetterCommand.Execute(null);
        if (section.Responses.Letter.Panel is not { Adapter: DecisionLetterStage stage })
        {
            throw new InvalidOperationException("Stage/DecisionLetter: Add from Letter did not open: " + section.Responses.WhyNoAddFromLetter);
        }

        stage.Input.Text = LetterText.Letter;
        Run(section.Responses.Letter, "Stage/DecisionLetter");
        return View(page);
    }

    // Suggest a Starting Point, before it sends.
    public static ManuscriptPageView StartingPointAsks(ILibrarySession? session) => View(Suggested(session).Page);

    // With its suggestion, over a response there is already.
    public static ManuscriptPageView StartingPointReview(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, SubmissionsSection section) = Suggested(session);
        Send(section.Responses.StartingPoint, "Stage/SuggestStartingPoint");
        return View(page);
    }

    private static (ManuscriptEditorViewModel Page, SubmissionsSection Section) Suggested(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, SubmissionsSection section) = Open(session);
        section.DetailTab = SubmissionsSection.ResponsesTab;
        section.Responses.StartingPoint.Source = () => Answering(LetterText.StartingPoint);
        section.Responses.EditCommand.Execute(null);
        if (section.Responses.Editor is not { } editor)
        {
            throw new InvalidOperationException("Stage/SuggestStartingPoint: the comment editor did not open: " + section.Responses.WhyOff);
        }

        editor.ResponseText = "We thank the reviewer for this comment.";
        editor.SuggestStartingPointCommand.Execute(null);
        AskedFirst(section.Responses.StartingPoint, "Stage/SuggestStartingPoint");
        return (page, section);
    }

    private static (ManuscriptEditorViewModel Page, SubmissionsSection Section) Reviewed(ILibrarySession? session, string answer = LetterText.Answer)
    {
        (ManuscriptEditorViewModel page, SubmissionsSection section) = Open(session);
        OpenLetter(section, answer);
        Run(section.Decisions.Letter, "Stage/DecisionLetter");
        return (page, section);
    }

    private static void OpenLetter(SubmissionsSection section, string answer = LetterText.Answer)
    {
        section.Decisions.Letter.Source = () => Answering(answer);
        section.Decisions.ReadLetterCommand.Execute(null);
        if (section.Decisions.Letter.Panel is not { Adapter: DecisionLetterStage stage })
        {
            throw new InvalidOperationException("Stage/DecisionLetter: the panel did not open: " + section.Decisions.WhyNoReadLetter);
        }

        stage.Input.Text = LetterText.Letter;
    }

    // Run to the review, answering Before Sending with Send.
    private static void Run(AssistantPlace place, string surface)
    {
        place.Panel!.RunCommand.Execute(null);
        AskedFirst(place, surface);
        Send(place, surface);
    }

    private static void AskedFirst(AssistantPlace place, string surface)
    {
        StageViewModel panel = place.Panel ?? throw new InvalidOperationException(surface + ": the panel did not open.");
        if (!BoardWindow.WaitFor(() => panel.Step == StageStep.Consent, StageMachineTests.Limit))
        {
            throw new InvalidOperationException(surface + ": the panel does not ask before it sends: " + panel.StatusLine);
        }
    }

    private static void Send(AssistantPlace place, string surface)
    {
        StageViewModel panel = place.Panel!;
        panel.SendCommand.Execute(null);
        if (!BoardWindow.WaitFor(() => panel.Step == StageStep.Review, StageMachineTests.Limit))
        {
            throw new InvalidOperationException(surface + ": the run did not reach its review: " + panel.StatusLine);
        }
    }

    internal static FakeAssistant Answering(string text) => new()
    {
        ProviderName = "OpenAI-compatible server",
        Model = "example-model",
        Answer = _ => Task.FromResult(new AssistantReply { Text = text, ProviderName = "OpenAI-compatible server", Model = "example-model" }),
    };

    // The page, once loaded, with its open panel or editor scrolled into view.
    private static ManuscriptPageView View(ManuscriptEditorViewModel page)
    {
        var view = new ManuscriptPageView { DataContext = page };
        view.Loaded += (_, _) =>
        {
            Dispatcher.UIThread.Post(Scroll, DispatcherPriority.Background);
            Dispatcher.UIThread.Post(Scroll, DispatcherPriority.ContextIdle);
        };
        return view;

        void Scroll()
        {
            view.UpdateLayout();
            view.GetVisualDescendants().OfType<AssistantPanel>().FirstOrDefault(panel => panel.IsEffectivelyVisible)?.BringIntoView();
        }
    }

    private static (ManuscriptEditorViewModel Page, SubmissionsSection Section) Open(ILibrarySession? session)
    {
        AuthorInstructionsSurfaces.TurnOn((session ?? throw new InvalidOperationException("The manuscript page needs a library.")).Settings);
        ShellViewModel shell = App.CreateShell(session);
        Manuscript paper = ResponsesSurfaces.WithComments(session);
        ManuscriptEditorViewModel page = ManuscriptEditorViewModel.ForShell(
            (shell.Navigator as Navigator ?? throw new InvalidOperationException("The shell's navigator is not the app's.")).Services);
        page.Shown(new PageRequest(PageKey.Manuscript, paper.Id, SubmissionsSection.SectionKey));
        return (page, page.Sections.OfType<SubmissionsSection>().Single());
    }
}
