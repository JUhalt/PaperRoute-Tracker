using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using PaperRoute.Desktop.Modal.Question;
using PaperRoute.ViewModels.ManuscriptPage;

namespace PaperRoute.Desktop.ManuscriptPage;

// The save question in the page's window (build 9's design 3.3): the owned
// question window, with today's caption, text, choices and default
// (LeaveQuestion; Form1.ManuscriptPage.vb:1261-1291). Cancel puts the
// keyboard back on the control that had it (design 6). With no window
// shown, the answer is Cancel: the page stays and nothing is lost.
internal sealed class WindowQuestions(Control view) : IPageInteractions
{
    public async Task<SaveChoice> AskToSaveAsync(string title, string hint)
    {
        if (TopLevel.GetTopLevel(view) is not Window { IsVisible: true } owner)
        {
            return SaveChoice.Cancel;
        }

        IInputElement? focused = owner.FocusManager?.GetFocusedElement();
        bool showedFocus = focused is StyledElement element && element.Classes.Contains(":focus-visible");
        IReadOnlyList<SaveChoice> choices = LeaveQuestion.Choices;
        var question = new AskedQuestion(
            LeaveQuestion.Caption,
            LeaveQuestion.Text(title, hint),
            [.. choices.Select(choice => new QuestionChoice("_" + choice))],
            DefaultChoice: IndexOf(choices, LeaveQuestion.DefaultChoice),
            CancelChoice: IndexOf(choices, SaveChoice.Cancel));
        SaveChoice answer = choices[await QuestionWindow.AskAsync(owner, question)];
        if (answer == SaveChoice.Cancel && focused is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true })
        {
            focused.Focus(showedFocus ? NavigationMethod.Tab : NavigationMethod.Unspecified);
        }

        return answer;
    }

    // == Opening a journal's homepage or portal (#424, build 9, OVERVIEW; J1) ==
    // The system's launcher of the page's window; false with no window shown
    // or when the system refuses the address.
    public async Task<bool> OpenLinkAsync(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (TopLevel.GetTopLevel(view) is not Window { IsVisible: true } owner)
        {
            return false;
        }

        try
        {
            return await owner.Launcher.LaunchUriAsync(address);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // == Delete Manuscript from the More menu (#423, build 8, CARDMENU; X1) ==
    // The card's typed-word window, owned by the page's window; false with no
    // window shown.
    public Task<bool> ConfirmDeleteManuscriptAsync(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        return TopLevel.GetTopLevel(view) is Window { IsVisible: true } owner
            ? Modal.DeleteManuscript.DeleteManuscriptWindow.ConfirmAsync(owner, title)
            : Task.FromResult(false);
    }

    // == Versions: Browse... and Open file (#426, build 11, VERSIONS) ==

    // == Submissions: its questions and file choosers (#427, build 12, SUBMISSIONS) ==

    private static int IndexOf(IReadOnlyList<SaveChoice> choices, SaveChoice choice)
    {
        for (int index = 0; index < choices.Count; index++)
        {
            if (choices[index] == choice)
            {
                return index;
            }
        }

        throw new InvalidOperationException($"The question has no {choice}.");
    }
}
