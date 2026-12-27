using Avalonia.Controls;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.Journals;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.Journals;

// The Journals page with Read Author Instructions open, as the surface
// catalog makes it (#422, build 7, ASSISTBASE): before the start, Before
// Sending, and the review of what the test's own assistant answered. The
// assistant is a server at an address of the documentation's own, which needs
// no key, so no key store is read; nothing is sent and nothing is saved.
internal static class AuthorInstructionsSurfaces
{
    public const string Journal = "Example Instructions Letters";

    // The whole of the review: the rows, the row edited, its text.
    public const double ReviewHeight = 1240;

    public static Control Before(ILibrarySession? session) => View(Opened(session));

    public static Control Asking(ILibrarySession? session) => View(Asked(session));

    public static Control Review(ILibrarySession? session)
    {
        JournalsViewModel page = Asked(session);
        StageViewModel panel = page.Stage.Panel!;
        panel.SendCommand.Execute(null);
        if (!BoardWindow.WaitFor(() => panel is { Step: StageStep.Review, HasRows: true }, StageMachineTests.Limit))
        {
            throw new InvalidOperationException("The catalog's run did not reach its review: " + panel.StatusLine);
        }

        return View(page);
    }

    // The AI assistant turned on in the settings given, as a server.
    public static void TurnOn(AppSettings settings)
    {
        AssistantSettings assistant = settings.OnlineServices.Assistant;
        assistant.Enabled = true;
        assistant.Provider = AssistantProvider.Compatible;
        assistant.Endpoint = "https://models.example/v1";
        assistant.EndpointModel = "example-model";
    }

    private static JournalsViewModel Asked(ILibrarySession? session)
    {
        JournalsViewModel page = Opened(session);
        StageViewModel panel = page.Stage.Panel!;
        ((AuthorInstructionsStage)panel.Adapter).Input.Text = FakeAssistant.Texts.Instructions;
        panel.RunCommand.Execute(null);
        if (!BoardWindow.WaitFor(() => panel.Step == StageStep.Consent, StageMachineTests.Limit))
        {
            throw new InvalidOperationException("The catalog's panel does not ask before it sends: " + panel.StatusLine);
        }

        return page;
    }

    private static JournalsViewModel Opened(ILibrarySession? session)
    {
        AuthorLibraryData library = session?.AuthorLibrary ?? throw new InvalidOperationException("Read Author Instructions needs a journal library.");
        library.Journals.Add(new JournalRecord
        {
            Name = Journal,
            AuthorInstructionsUrl = "https://journals.example.org/authors",
            ReadinessChecklistTemplate = [new JournalChecklistTemplateItem { Title = "Data availability statement", Category = "Compliance", SortOrder = 10 }],
        });
        TurnOn(session.Settings);
        JournalsViewModel page = JournalsSurfaces.Model(session, detail: false);
        page.AssistantSource = () => new FakeAssistant { ProviderName = "OpenAI-compatible server", Model = "example-model" };
        page.SelectedRow = page.Rows.Single(row => row.Text.EndsWith(Journal, StringComparison.Ordinal));
        page.ReadInstructionsCommand.Execute(null);
        return page.Stage.Panel is not null ? page : throw new InvalidOperationException("The catalog's Read Author Instructions panel did not open: " + page.WhyNoReadInstructions);
    }

    private static Desktop.Journals.JournalsView View(JournalsViewModel page) => new() { DataContext = page };
}
