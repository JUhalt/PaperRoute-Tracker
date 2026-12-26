using Avalonia.Controls;
using PaperRoute.Desktop.Errors;
using PaperRoute.Desktop.Modal.Question;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Dialogs;

// The app's two message windows as the sweeps show them. They take the place
// of today's message boxes, which the target map leaves out of its surfaces
// (its section 6), so they are subjects of the sweeps beside the target
// catalog. Each is its window's content, taken out of it.
internal static class MessageSurfaces
{
    // The windows' width (their axaml), and a height that holds the text.
    public const double Width = 460;
    public const double Height = 220;

    // A question with a primary choice and two others.
    public static Control Question() => Content(new QuestionWindow(new AskedQuestion(
        "Unsaved changes", "Save the changes to this manuscript before you leave the page?",
        [new QuestionChoice("_Yes"), new QuestionChoice("_No"), new QuestionChoice("_Cancel")], DefaultChoice: 0, CancelChoice: 2)));

    public static Control StartupMessage() => Content(new StartupMessageWindow(StartupSequence.NoHomeFolderMessage));

    private static Control Content(Window window)
    {
        var content = (Control)window.Content!;
        window.Content = null;
        return content;
    }
}
