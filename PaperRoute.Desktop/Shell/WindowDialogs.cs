using Avalonia.Controls;
using PaperRoute.Desktop.Modal.Question;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Shell;

// The main window's own dialogs (IWindowDialogs), which the window gives the
// shell when it takes it as its data context (MainWindow): each opens a
// window owned by the main window, as today's dialogs are owned by Form1.
// While the main window is not shown, each answers as its Cancel does.
//
// A build adds its dialog's side only under its own line below, and the
// dialog's member in IWindowDialogs under the same line there.
public sealed class WindowDialogs(Window owner) : IWindowDialogs
{
    public Window Owner { get; } = owner ?? throw new ArgumentNullException(nameof(owner));

    // The owned question window (QuestionWindow), with the question's
    // caption, text, choices, default and cancel.
    public async Task<int> AskAsync(WindowQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);
        if (!Owner.IsVisible)
        {
            return question.CancelChoice;
        }

        var asked = new AskedQuestion(
            question.Caption,
            question.Text,
            [.. question.Choices.Select(choice => new QuestionChoice(choice))],
            question.DefaultChoice,
            question.CancelChoice);
        return await QuestionWindow.AskAsync(Owner, asked);
    }

    // == Save again before closing (#422, build 7, SAVEEND) ==

    // == Delete Manuscript, the typed-word window (#423, build 8, CARDMENU) ==
    // The typed-word window (Modal/DeleteManuscript), owned by the main window.
    public Task<bool> ConfirmDeleteManuscriptAsync(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        return Owner.IsVisible ? Modal.DeleteManuscript.DeleteManuscriptWindow.ConfirmAsync(Owner, title) : Task.FromResult(false);
    }

    // == Restore and Backup (#434, build 19, IEBACKUP) ==
}
