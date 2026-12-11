using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.Shell;

// The question a close asks after a failed library save (library save window
// design W-13; build issue #422), as today's message box asks it
// (ConfirmCloseUnsavedLibrary, Form1.ManuscriptPage.vb:1382-1410): its
// words, caption, buttons and default, kept as LeaveQuestion keeps the
// page's. The window's owned question window shows it
// (services.Interactions.Dialogs.AskAsync); a close of that window with no
// answer, and no window to ask in, answer Cancel. Today's box shows a
// warning icon; the owned question window shows none, as for the page's
// question.
public static class SaveAgainQuestion
{
    public const string Caption = "Unsaved Changes";

    // The buttons, in order (MessageBoxButtons.YesNoCancel), each with its
    // access key marked as the page's question marks them, and the one Enter
    // presses (today's first button) and the one Esc and a close mean.
    public static IReadOnlyList<SaveChoice> Choices { get; } = [SaveChoice.Yes, SaveChoice.No, SaveChoice.Cancel];

    public static SaveChoice DefaultChoice => SaveChoice.Yes;

    public static SaveChoice CancelChoice => SaveChoice.Cancel;

    // Today's text: the first line, a blank line, and the question.
    public static string Text { get; } =
        "Your latest changes have not been saved." + Environment.NewLine + Environment.NewLine +
        "Save again before closing? Choose No to close without saving.";

    // The question for the window's owned question window.
    public static WindowQuestion Question { get; } = new(
        Caption,
        Text,
        [.. Choices.Select(choice => "_" + choice)],
        IndexOf(DefaultChoice),
        IndexOf(CancelChoice));

    // The choice an answer of the question window names; Cancel for any
    // index the question does not have.
    public static SaveChoice ChoiceOf(int answer) =>
        answer >= 0 && answer < Choices.Count ? Choices[answer] : SaveChoice.Cancel;

    private static int IndexOf(SaveChoice choice)
    {
        for (int index = 0; index < Choices.Count; index++)
        {
            if (Choices[index] == choice)
            {
                return index;
            }
        }

        throw new InvalidOperationException($"The question has no {choice}.");
    }
}
