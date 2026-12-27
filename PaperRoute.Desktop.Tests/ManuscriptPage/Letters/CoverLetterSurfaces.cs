using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.Desktop.Stage;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Journals;
using PaperRoute.Desktop.Tests.ManuscriptPage.Readiness;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Readiness;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Letters;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Letters;

// Draft Cover Letter on the manuscript page's Readiness & Packets, as the
// surface catalog makes it (#422, build 7, ASSISTCOVER): before the start,
// Before Sending, and the letter the test's own assistant drafted. The
// assistant is a server at an address of the documentation's own, which
// needs no key, so no key store is read; nothing is sent and nothing is
// saved. The open panel is brought into view once it is shown.
internal static class CoverLetterSurfaces
{
    public static ManuscriptPageView Before(ILibrarySession? session) => View(Opened(session).Page);

    public static ManuscriptPageView Asking(ILibrarySession? session) => View(Asked(session).Page);

    public static ManuscriptPageView Letter(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, StageViewModel panel) = Asked(session);
        panel.SendCommand.Execute(null);
        Wait(panel, StageStep.Review);
        return View(page);
    }

    private static (ManuscriptEditorViewModel Page, StageViewModel Panel) Asked(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, StageViewModel panel) = Opened(session);
        panel.RunCommand.Execute(null);
        Wait(panel, StageStep.Consent);
        return (page, panel);
    }

    private static (ManuscriptEditorViewModel Page, StageViewModel Panel) Opened(ILibrarySession? session)
    {
        ArgumentNullException.ThrowIfNull(session);
        AuthorInstructionsSurfaces.TurnOn(session.Settings);
        ShellViewModel shell = App.CreateShell(session);
        ManuscriptEditorViewModel page = ManuscriptEditorViewModel.ForShell(
            (shell.Navigator as Navigator ?? throw new InvalidOperationException("The shell's navigator is not the app's.")).Services);
        Manuscript paper = ReadinessSurfaces.Paper(session);
        page.Shown(new PageRequest(PageKey.Manuscript, paper.Id, ReadinessSection.SectionKey));
        CoverLetterDrafting drafting = page.Sections.OfType<ReadinessSection>().Single().CoverLetter;
        drafting.AssistantSource = () => new FakeAssistant
        {
            ProviderName = "OpenAI-compatible server",
            Model = "example-model",
            Answer = _ => Task.FromResult(new AssistantReply { Text = CoverLetterStageTests.Letter }),
        };
        drafting.OpenCommand.Execute(null);
        return (page, drafting.Panel ?? throw new InvalidOperationException("Stage/CoverLetter: the panel did not open: " + drafting.WhyOff));
    }

    private static void Wait(StageViewModel panel, StageStep step)
    {
        if (!BoardWindow.WaitFor(() => panel.Step == step, StageMachineTests.Limit))
        {
            throw new InvalidOperationException($"Stage/CoverLetter: the catalog's panel did not reach {step}: {panel.StatusLine}");
        }
    }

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
            view.GetVisualDescendants().OfType<StagePanel>().FirstOrDefault(panel => panel.IsEffectivelyVisible)?.BringIntoView();
        }
    }
}
