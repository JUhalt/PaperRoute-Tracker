using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings.About;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions.Responses;

// Today's Export Reviewer Responses window (ReviewerResponseExportForm.vb)
// as a panel in place of the Reviewer Responses list (target map row 93,
// "an export preview replacing the list until closed"): today's line, the
// Markdown the core writes (ReviewerResponseExportService.ExportMarkdown)
// in a box the person may edit, opened with the caret at its start, then
// Save Markdown... and Close. Save Markdown... asks the system's save
// picker with today's title, filters and name (IWindowDialogs), writes the
// box's text as UTF-8 without a byte order mark, and the heading says
// Saved, as today's window title did; a file that could not be written is
// said in the panel, in today's words. Edits here are the export's alone:
// they never change the matrix, and the matrix's later changes never change
// this text.
public sealed partial class ResponseExport : ObservableObject
{
    private readonly Func<IWindowDialogs> _dialogs;
    private readonly Action<ResponseExport> _close;

    // The text as it was opened, or as it was written to a file last.
    private string _kept;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private string _markdown;

    [ObservableProperty]
    private string _heading = ResponseTexts.ExportHeading;

    // Under the box: the file could not be written, or the picker failed.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string _message = string.Empty;

    internal ResponseExport(Guid submissionId, string markdown, Func<IWindowDialogs> dialogs, Action<ResponseExport> close)
    {
        SubmissionId = submissionId;
        _markdown = markdown ?? string.Empty;
        _kept = _markdown;
        _dialogs = dialogs;
        _close = close;
    }

    // The keyboard goes to the box when the panel opens; the view takes it.
    public event EventHandler? FocusRequested;

    public Guid SubmissionId { get; }

    public bool HasMessage => Message.Length > 0;

    // The person changed the text and has not saved it to a file: Save and
    // leaving the page stop on it, as they do on an editor's typed values.
    public bool HasInput => !string.Equals(Markdown ?? string.Empty, _kept, StringComparison.Ordinal);

    // The path written last, for the tests; null before a save.
    public string? SavedPath { get; private set; }

    // The page's Save stopped on the text.
    internal void ShowUnfinished() => Message = HasInput ? ResponseTexts.ExportUnfinished : string.Empty;

    internal void RequestFocus() => FocusRequested?.Invoke(this, EventArgs.Empty);

    // Save Markdown... (SaveMarkdown, :55-70).
    [RelayCommand]
    private async Task SaveMarkdown()
    {
        Message = string.Empty;
        string? path;
        try
        {
            path = await _dialogs().ChooseReviewerResponsesFileAsync(ResponseTexts.SuggestedFileName);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Message = ResponseTexts.CouldNotSave + Environment.NewLine + ex.Message;
            return;
        }

        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        string text = Markdown ?? string.Empty;
        try
        {
            await File.WriteAllTextAsync(path, text, new UTF8Encoding(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            Message = ResponseTexts.CouldNotSave + Environment.NewLine + DiagnosticsSectionViewModel.WriteFailureText(path, ex);
            return;
        }

        SavedPath = path;
        _kept = text;
        OnPropertyChanged(nameof(HasInput));
        Heading = ResponseTexts.ExportSavedHeading;
    }

    // Close (today's Cancel button): the list comes back.
    [RelayCommand]
    private void Close() => _close(this);
}
