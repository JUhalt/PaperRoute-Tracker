namespace PaperRoute.ViewModels.ManuscriptPage;

// The answers to the save question.
public enum SaveChoice
{
    Yes,
    No,
    Cancel,
}

// The manuscript page's questions to the person (build 9's design, 2.2,
// critique S9). The page owns it, so no file of the shell's is edited; its
// window implementation comes with the page's view (V1a), and tests answer
// through a scripted stand-in. Notices still go through the shell's
// IInteractions. Later pull requests add the Delete confirmation (X1) and
// opening a link (J1).
public interface IPageInteractions
{
    // The save question on leaving, worded as LeaveQuestion says, for the
    // saved title and the hint of the leave's kind. Cancel also stands for
    // Esc and for the question's window closed.
    Task<SaveChoice> AskToSaveAsync(string title, string hint);

    // A build that adds a member adds it under its own line, WITH a body
    // here that answers as its Cancel does (the frame's NoWindow and the
    // tests' ScriptedInteractions then need no change), and its window's
    // side under the same line in WindowQuestions. A dialog every page can
    // ask goes to IWindowDialogs (services.Interactions.Dialogs) instead.

    // == Opening a journal's homepage or portal (#424, build 9, OVERVIEW; J1) ==
    // Opens an http or https address in the system's browser: true when the
    // system took it. With no window to open it from, false.
    Task<bool> OpenLinkAsync(Uri address) => Task.FromResult(false);

    // == Journal shortlist: Remove from Shortlist's question (#424, build 9, SHORTLIST) ==
    // The question with the words given (caption ShortlistTexts.RemoveCaption),
    // Yes and No, No the default: true only for Yes. With no window to ask
    // in, false, and the journal stays.
    Task<bool> ConfirmRemoveFromShortlistAsync(string question) => Task.FromResult(false);

    // == Delete Manuscript from the More menu (#423, build 8, CARDMENU; X1) ==
    // The typed-DELETE window the card's Delete asks, for the working copy's
    // title (EditManuscriptForm.vb:4175-4193): true only when DELETE was
    // typed and Delete Manuscript chosen. With no window to ask in, false.
    Task<bool> ConfirmDeleteManuscriptAsync(string title) => Task.FromResult(false);

    // == Versions: Browse... and Open file (#426, build 11, VERSIONS) ==
    // Browse... in a version's edit mode: the system's file picker, titled
    // and filtered as VersionTexts says; the local path chosen, or null for
    // Cancel. With no window to open it from, null.
    Task<string?> ChooseVersionFileAsync() => Task.FromResult<string?>(null);

    // Open File: the file in the program the system opens it with; true when
    // the system took it. With no window to open it from, false.
    Task<bool> OpenVersionFileAsync(string path) => Task.FromResult(false);

    // Delete Version's question (caption VersionTexts.DeleteCaption, Yes and
    // No, No by default): true only for Yes. With no window to ask in, false.
    Task<bool> ConfirmDeleteVersionAsync(string question) => Task.FromResult(false);

    // Open File on a program or script (ProgramFileRule.AsksBeforeOpening): today's question
    // (FileOpenService.AskToOpen; caption VersionTexts.OpenProgramCaption,
    // Yes and No, No by default): true only for Yes. With no window to ask
    // in, false, and the file stays closed.
    Task<bool> ConfirmOpenProgramAsync(string path) => Task.FromResult(false);

    // == Submissions: its questions and file choosers (#427, build 12, SUBMISSIONS) ==
    // Delete Journal Submission (EditManuscriptForm.vb:4068-4080): the
    // destructive confirmation with the question given, Yes and No, No the
    // default: true only for Yes. With no window to ask in, false.
    Task<bool> ConfirmDeleteSubmissionAsync(string question) => Task.FromResult(false);

    // Delete Editorial Decision (SubmissionDetailsForm.vb:1459-1475; DECISIONS):
    // the destructive confirmation with the question given, Yes and No, No
    // the default: true only for Yes. With no window to ask in, false.
    Task<bool> ConfirmDeleteDecisionAsync(string question) => Task.FromResult(false);

    // Remove Reviewer Comment (ReviewerResponseMatrixForm.vb:428-432; REVIEWS):
    // the destructive confirmation with the question given, Yes and No, No
    // the default: true only for Yes. With no window to ask in, false.
    Task<bool> ConfirmRemoveReviewerCommentAsync(string question) => Task.FromResult(false);

    // == Readiness: Delete Profile's question (#428, build 13, READINESS) ==
    // Delete Profile (ManuscriptReadinessForm.vb DeleteProfile): the
    // destructive confirmation with the question given, Yes and No, No the
    // default: true only for Yes. With no window to ask in, false.
    Task<bool> ConfirmDeleteReadinessProfileAsync(string question) => Task.FromResult(false);
}

// The save question as today's message box asks it
// (Form1.ManuscriptPage.vb:1269-1282): its words, caption, buttons and
// default. The window that shows it reads them here.
public static class LeaveQuestion
{
    public const string Caption = "Unsaved Changes";

    // The title named when the library no longer holds the record
    // (Form1.ManuscriptPage.vb:1269).
    public const string UnnamedTitle = "this manuscript";

    // The buttons, in order, and the one Enter presses.
    public static IReadOnlyList<SaveChoice> Choices { get; } = [SaveChoice.Yes, SaveChoice.No, SaveChoice.Cancel];

    public static SaveChoice DefaultChoice => SaveChoice.Yes;

    // The question, a blank line, and the hint.
    public static string Text(string title, string hint) =>
        "Save your changes to '" + title + "'?" + Environment.NewLine + Environment.NewLine + hint;
}
