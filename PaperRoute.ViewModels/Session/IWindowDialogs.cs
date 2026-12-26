namespace PaperRoute.ViewModels.Session;

// A question for the window's owned question window (the frame's
// QuestionWindow, Modal/Question): its caption, its text, its choices in order,
// each label with its access key marked ("_Yes"), and the one Enter presses
// and the one Esc and a close of the window mean (indexes into Choices).
public sealed record WindowQuestion
{
    public WindowQuestion(string caption, string text, IReadOnlyList<string> choices, int defaultChoice, int cancelChoice)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caption);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentNullException.ThrowIfNull(choices);
        if (choices.Count == 0 || defaultChoice < 0 || defaultChoice >= choices.Count || cancelChoice < 0 || cancelChoice >= choices.Count)
        {
            throw new ArgumentException("A question needs its choices, a default and a cancel among them.", nameof(choices));
        }

        Caption = caption;
        Text = text;
        Choices = [.. choices];
        DefaultChoice = defaultChoice;
        CancelChoice = cancelChoice;
    }

    public string Caption { get; }

    public string Text { get; }

    public IReadOnlyList<string> Choices { get; }

    public int DefaultChoice { get; }

    public int CancelChoice { get; }
}

// The window's own dialogs (the plan's dialog service, d1 3.1, for the
// windows each build brings), reached from any page as
// services.Interactions.Dialogs and given by the main window
// (Desktop/Shell/WindowDialogs.cs). Each member has a body here that answers
// as the dialog's Cancel does, so a view model made with no window (every
// headless view-model test, NoticeLog included) changes nothing and loses
// nothing, and a build that adds a member changes no other implementation.
//
// A build adds its member only under its own line below, WITH such a body,
// and its window's side under the same line in WindowDialogs; it never
// changes another build's lines. A dialog's own window lives in the build's
// own folder (Desktop/Modal/<Name>/), owned by the main window.
public interface IWindowDialogs
{
    // The owned question window, as the manuscript page's save question asks
    // (WindowQuestions): the index of the choice made, or CancelChoice for
    // Esc, a close of the question's window, or no window shown.
    Task<int> AskAsync(WindowQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);
        return Task.FromResult(question.CancelChoice);
    }

    // == Save again before closing (#422, build 7, SAVEEND): AskAsync above may be all you need ==

    // == Delete Manuscript, the typed-word window (#423, build 8, CARDMENU) ==
    // Delete Manuscript (DeleteManuscriptForm.vb; Modal/DeleteManuscript), for
    // the manuscript with this title: true only when DELETE was typed and
    // Delete Manuscript pressed; Cancel, Esc, a close of the window and no
    // window shown answer false, which changes nothing.
    Task<bool> ConfirmDeleteManuscriptAsync(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        return Task.FromResult(false);
    }

    // == Restore and Backup (#434, build 19, IEBACKUP) ==

    // The system's save picker for a backup, as today's (Form1.vb:4203-4235):
    // "Back Up PaperRoute Library", ZIP archives, the name given, asking
    // before it replaces a file. The path, or null for none chosen.
    Task<string?> ChooseBackupDestinationAsync(string suggestedName) => Task.FromResult<string?>(null);

    // The system's open picker for Restore, as today's (Form1.vb:4260-4276):
    // "Restore PaperRoute Backup", PaperRoute backups and ZIP archives. The
    // path, or null for none chosen.
    Task<string?> ChooseBackupToRestoreAsync() => Task.FromResult<string?>(null);

    // The one Restore confirmation, owned by the main window, with the
    // backup's preview and the typed RESTORE: true only when Yes was pressed
    // with RESTORE typed (confirmation.IsConfirmed); No, Esc and a close of
    // the window change nothing.
    Task<bool> ConfirmRestoreAsync(Startup.RestoreConfirmationViewModel confirmation)
    {
        ArgumentNullException.ThrowIfNull(confirmation);
        return Task.FromResult(false);
    }

    // == Deadlines: Export Calendar's save picker (#432, build 17, DEADLINEREMIND) ==

    // The system's save picker for the calendar, as today's
    // (Form1.Deadlines.vb:568-576): "Export PaperRoute Deadlines", iCalendar
    // files, the name given, asking before it replaces a file. The path, or
    // null for none chosen.
    Task<string?> ChooseCalendarFileAsync(string suggestedName) => Task.FromResult<string?>(null);

    // == Reviewer Responses: Export Markdown's save picker (#427, build 12, REVIEWS) ==

    // The system's save picker for the reviewer responses' Markdown, as
    // today's (ReviewerResponseExportForm.vb:55-62): "Save Reviewer
    // Responses", Markdown and Text files, the name given, asking before it
    // replaces a file. The path, or null for none chosen.
    Task<string?> ChooseReviewerResponsesFileAsync(string suggestedName) => Task.FromResult<string?>(null);

    // == Export: Publication & CV, BibTeX, RIS, Excel and the import template's save picker (#434, build 19, EXPORT) ==

    // The system's save picker for an export, with today's title, name and
    // filter (ImportExport.ExportPicker), asking before it replaces a file.
    // The path, or null for none chosen.
    Task<string?> ChooseExportFileAsync(ImportExport.ExportPicker picker)
    {
        ArgumentNullException.ThrowIfNull(picker);
        return Task.FromResult<string?>(null);
    }

    // == Correspondence & Files: its open pickers (#427, build 12, CORRESPONDENCE) ==

    // The system's open picker of the editor's Browse..., as today's
    // (AddCorrespondenceForm.vb:311-316): "Select correspondence or
    // manuscript file", Common documents and All files, one file. The local
    // path, or null for none chosen.
    Task<string?> ChooseCorrespondenceFileAsync() => Task.FromResult<string?>(null);

    // The system's open picker of Link Files... and Copy to Library..., as
    // today's (SubmissionDetailsForm.vb:2063-2116): the title given, All
    // files, several files. The local paths, or none.
    Task<IReadOnlyList<string>> ChooseCorrespondenceFilesAsync(string title) => Task.FromResult<IReadOnlyList<string>>([]);

    // == Reports: Save Report...'s save picker and the saved page opened (#433, build 18, REPORT) ==

    // The system's save picker for a report, as today's (ReportForm.vb:187-197):
    // the report's own title ("Pipeline Report", "Route Report"), web pages
    // (*.html), the name given, asking before it replaces a file. The path,
    // or null for none chosen.
    Task<string?> ChooseReportPageAsync(string title, string suggestedName) => Task.FromResult<string?>(null);

    // The saved report opened in the program the system opens a web page
    // with, the person's browser, to print it or save it as PDF there
    // (FileOpenService.OpenRecordedFile, ReportForm.vb:211-217): true when
    // the system took it. With no window to open it from, false.
    Task<bool> OpenReportPageAsync(string path) => Task.FromResult(false);

    // == Submission packets: the packet file's open picker (#428, build 13, PACKETS) ==

    // The system's open picker of the packet file editor's Browse..., as
    // 1.0.x's (SubmissionPacketFileEditForm.vb, BrowseForFile): "Choose
    // Submission Packet file", All files, one file. The local path, or null
    // for none chosen.
    Task<string?> ChoosePacketFileAsync() => Task.FromResult<string?>(null);

    // == Submission packets: Export Submission Packet's save picker (#428, build 13, PACKETCHECK) ==

    // The system's save picker for the export, as 1.0.x's (PacketExportForm.vb,
    // ChooseZipPath): "Export Submission Packet", Zip file, the name given,
    // asking before it replaces a file. The path, or null for none chosen.
    Task<string?> ChoosePacketExportFileAsync(string suggestedName) => Task.FromResult<string?>(null);

    // == Help: a web link of the guide (#435, build 20, HELP) ==

    // The address in the person's browser, through the window's launcher, as
    // the pages' links open (IPageInteractions.OpenLinkAsync): true when the
    // system took it. With no window to open it from, false.
    Task<bool> OpenLinkAsync(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        return Task.FromResult(false);
    }

    // == Import BibTeX / RIS: its open picker (#434, build 19, IMPORTBIB) ==

    // The system's open picker of Import BibTeX / RIS..., as 1.0.x's
    // (Form1.Bibliography.vb:14-23): "Import BibTeX or RIS", Bibliography
    // files, BibTeX, RIS and All files, one file
    // (ImportExport.BibliographyImportSource). The local path, or null for
    // none chosen.
    Task<string?> ChooseBibliographyFileAsync() => Task.FromResult<string?>(null);

    // == Import Spreadsheet: its open picker (#434, build 19, IMPORTSHEET) ==

    // The system's open picker of Import Spreadsheet..., as 1.0.x's (Form1.vb,
    // ImportExcelHistory): "Import Spreadsheet into PaperRoute", Excel
    // workbooks and All files, one file (ImportExport.SpreadsheetImportSource).
    // The local path, or null for none chosen.
    Task<string?> ChooseSpreadsheetFileAsync() => Task.FromResult<string?>(null);

    // == Draft Cover Letter: Save As...'s save picker (#422, build 7, ASSISTCOVER) ==

    // The system's save picker for the letter, as 1.0.x's (CoverLetterForm.vb,
    // SaveLetter): "Save Cover Letter", Text and Markdown, the name given,
    // asking before it replaces a file. The path, or null for none chosen.
    Task<string?> ChooseCoverLetterFileAsync(string suggestedName) => Task.FromResult<string?>(null);
}

// The dialogs of no window: every member's body, so every answer is Cancel.
public sealed class NoWindowDialogs : IWindowDialogs
{
    public static IWindowDialogs Instance { get; } = new NoWindowDialogs();

    private NoWindowDialogs()
    {
    }
}
