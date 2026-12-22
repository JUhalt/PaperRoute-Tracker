using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using PaperRoute.Desktop.Modal.Question;
using PaperRoute.ViewModels.ManuscriptPage;

namespace PaperRoute.Desktop.ManuscriptPage;

// The save question in the page's window (build 9's design 3.3): the owned
// question window, with today's caption, text, choices and default
// (LeaveQuestion; Form1.ManuscriptPage.vb:1261-1291). Cancel puts the
// keyboard back on the control that had it (design 6), or, when a click
// outside the section asked (the rail, Back), in the box worked in before
// it: today's menus and buttons never took it from there. With no window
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
        if (answer != SaveChoice.Cancel || (!showedFocus && view is ManuscriptPageView page && page.ReturnToWork(focused)))
        {
            return answer;
        }

        if (focused is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true })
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

    // == Journal shortlist: Remove from Shortlist's question (#424, build 9, SHORTLIST) ==
    // The owned question window: the caption, the question, Yes and No, with
    // No for Enter, Esc and a close; false with no window shown.
    public async Task<bool> ConfirmRemoveFromShortlistAsync(string question)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        if (TopLevel.GetTopLevel(view) is not Window { IsVisible: true } owner)
        {
            return false;
        }

        var asked = new AskedQuestion(
            ViewModels.ManuscriptPage.Overview.Shortlist.ShortlistTexts.RemoveCaption,
            question,
            [new QuestionChoice("_Yes"), new QuestionChoice("_No")],
            DefaultChoice: 1,
            CancelChoice: 1);
        return await QuestionWindow.AskAsync(owner, asked) == 0;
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
    // Browse...: the system's open picker, with today's title and two filters
    // (ManuscriptVersionEditForm.vb:1462-1468); the local path, or null for
    // Cancel, for a file with no local path, or with no window shown.
    public async Task<string?> ChooseVersionFileAsync()
    {
        if (TopLevel.GetTopLevel(view) is not Window { IsVisible: true } owner)
        {
            return null;
        }

        IReadOnlyList<Avalonia.Platform.Storage.IStorageFile> files = await Shell.KeyboardReturn.Of(owner).OpenFilesAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = ViewModels.ManuscriptPage.Versions.VersionTexts.PickerTitle,
            AllowMultiple = false,
            FileTypeFilter =
            [
                new Avalonia.Platform.Storage.FilePickerFileType(ViewModels.ManuscriptPage.Versions.VersionTexts.ManuscriptFiles) { Patterns = [.. ViewModels.ManuscriptPage.Versions.VersionTexts.ManuscriptPatterns] },
                new Avalonia.Platform.Storage.FilePickerFileType(ViewModels.ManuscriptPage.Versions.VersionTexts.AllFiles) { Patterns = ["*.*"] },
            ],
        });
        return files.Count > 0 ? Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(files[0]) : null;
    }

    // Open File: the system's launcher opens the file in its program; false
    // with no window shown or when the system refuses it.
    public async Task<bool> OpenVersionFileAsync(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (TopLevel.GetTopLevel(view) is not Window { IsVisible: true } owner)
        {
            return false;
        }

        try
        {
            return await Avalonia.Platform.Storage.LauncherExtensions.LaunchFileInfoAsync(owner.Launcher, new FileInfo(path));
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    // Delete Version's question: today's caption and text, Yes and No, No by
    // default and for Esc (ManuscriptVersionHistoryControl.vb:1181-1188).
    public async Task<bool> ConfirmDeleteVersionAsync(string question)
    {
        ArgumentNullException.ThrowIfNull(question);
        if (TopLevel.GetTopLevel(view) is not Window { IsVisible: true } owner)
        {
            return false;
        }

        var asked = new AskedQuestion(
            ViewModels.ManuscriptPage.Versions.VersionTexts.DeleteCaption,
            question,
            [new QuestionChoice("_Yes"), new QuestionChoice("_No")],
            DefaultChoice: 1,
            CancelChoice: 1);
        return await QuestionWindow.AskAsync(owner, asked) == 0;
    }

    // Open File on a program or script: today's question, Yes and No, No by
    // default and for Esc (FileOpenService.vb:59-77).
    public async Task<bool> ConfirmOpenProgramAsync(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (TopLevel.GetTopLevel(view) is not Window { IsVisible: true } owner)
        {
            return false;
        }

        var asked = new AskedQuestion(
            ViewModels.ManuscriptPage.Versions.VersionTexts.OpenProgramCaption,
            ViewModels.ManuscriptPage.Versions.VersionTexts.OpenProgramQuestion(path),
            [new QuestionChoice("_Yes"), new QuestionChoice("_No")],
            DefaultChoice: 1,
            CancelChoice: 1);
        return await QuestionWindow.AskAsync(owner, asked) == 0;
    }

    // == Submissions: its questions and file choosers (#427, build 12, SUBMISSIONS) ==
    // Delete Journal Submission in the owned question window: today's
    // caption, the question, Yes and No, with No for Enter, Esc and a close
    // (EditManuscriptForm.vb:4068-4080); false with no window shown.
    public async Task<bool> ConfirmDeleteSubmissionAsync(string question)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        if (TopLevel.GetTopLevel(view) is not Window { IsVisible: true } owner)
        {
            return false;
        }

        var asked = new AskedQuestion(
            ViewModels.ManuscriptPage.Submissions.SubmissionsSection.DeleteCaption,
            question,
            [new QuestionChoice("_Yes"), new QuestionChoice("_No")],
            DefaultChoice: 1,
            CancelChoice: 1);
        return await QuestionWindow.AskAsync(owner, asked) == 0;
    }

    // Delete Editorial Decision in the owned question window: today's
    // caption, the question, Yes and No, with No for Enter, Esc and a close
    // (SubmissionDetailsForm.vb:1459-1475; DECISIONS); false with no window shown.
    public async Task<bool> ConfirmDeleteDecisionAsync(string question)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        if (TopLevel.GetTopLevel(view) is not Window { IsVisible: true } owner)
        {
            return false;
        }

        var asked = new AskedQuestion(
            ViewModels.ManuscriptPage.Submissions.Decisions.DecisionTexts.DeleteCaption,
            question,
            [new QuestionChoice("_Yes"), new QuestionChoice("_No")],
            DefaultChoice: 1,
            CancelChoice: 1);
        return await QuestionWindow.AskAsync(owner, asked) == 0;
    }

    // Remove Reviewer Comment in the owned question window: today's caption,
    // the question, Yes and No, with No for Enter, Esc and a close
    // (ReviewerResponseMatrixForm.vb:428-432; REVIEWS); false with no window shown.
    public async Task<bool> ConfirmRemoveReviewerCommentAsync(string question)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        if (TopLevel.GetTopLevel(view) is not Window { IsVisible: true } owner)
        {
            return false;
        }

        var asked = new AskedQuestion(
            ViewModels.ManuscriptPage.Submissions.Responses.ResponseTexts.RemoveCaption,
            question,
            [new QuestionChoice("_Yes"), new QuestionChoice("_No")],
            DefaultChoice: 1,
            CancelChoice: 1);
        return await QuestionWindow.AskAsync(owner, asked) == 0;
    }

    // == Readiness: Delete Profile's question (#428, build 13, READINESS) ==
    // Delete Profile in the owned question window: today's caption, the
    // question, Yes and No, with No for Enter, Esc and a close
    // (ManuscriptReadinessForm.vb DeleteProfile); false with no window shown.
    public async Task<bool> ConfirmDeleteReadinessProfileAsync(string question)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        if (TopLevel.GetTopLevel(view) is not Window { IsVisible: true } owner)
        {
            return false;
        }

        var asked = new AskedQuestion(
            ViewModels.ManuscriptPage.Readiness.ReadinessTexts.DeleteCaption,
            question,
            [new QuestionChoice("_Yes"), new QuestionChoice("_No")],
            DefaultChoice: 1,
            CancelChoice: 1);
        return await QuestionWindow.AskAsync(owner, asked) == 0;
    }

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
