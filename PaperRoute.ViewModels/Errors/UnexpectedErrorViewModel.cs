using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.ViewModels.Errors;

// What the person chose in "PaperRoute ran into a problem": Keep Working
// (also Enter, Esc and the window's own close), or Close PaperRoute.
public enum ErrorChoice
{
    KeepWorking,
    ClosePaperRoute,
}

// "PaperRoute ran into a problem" (start-up design 3.2 rows 36 to 39; build 6
// E1), Modal/UnexpectedError: today's UnexpectedErrorForm (#121) as a model.
// One plain window that says what happened and whether there are unsaved
// changes, with a way back to the window. Its words are today's
// (UnexpectedErrorForm.vb; UnexpectedErrorWindowTests compares them): the
// heading, the error's message, the unsaved line, the note line under it,
// and four buttons, Copy Details and Open Log Folder at the left, Keep
// Working (Enter and Esc) and Close PaperRoute at the right.
//
// With no main window to go back to (an error before the window shows, or
// after it closed) there is nothing to keep working in: the heading is
// today's no-window sentence, "PaperRoute ran into a problem and has to
// close." (ApplicationEvents.vb:70-78), Keep Working is not offered, and the
// one way out is Close (design 3.2 row 39). What Copy Details and Open Log
// Folder did is said on the note line, as today.
public sealed class UnexpectedErrorViewModel : ObservableObject
{
    // Today's words (UnexpectedErrorForm.vb:45-146, 234-253; ApplicationEvents.vb:71).
    public const string WindowTitle = "PaperRoute";
    public const string HeadingText = "PaperRoute ran into a problem";
    public const string HasToCloseText = "PaperRoute ran into a problem and has to close.";
    public const string NoMessageText = "An unexpected error occurred.";
    public const string UnsavedText = "There are unsaved changes. Keep Working returns to the window so you can save them.";
    public const string NothingUnsavedText = "Nothing is waiting to be saved.";
    public const string CopyDetailsText = "Copy Details";
    public const string OpenLogFolderText = "Open Log Folder";
    public const string KeepWorkingText = "Keep Working";
    public const string ClosePaperRouteText = "Close PaperRoute";
    public const string DetailsCopiedText = "Details copied.";
    public const string ClipboardBusyText = "The clipboard is busy; try Copy Details again.";
    public const string CouldNotOpenText = "PaperRoute could not open ";

    // New (design 3.2 row 39): the one way out when there is no window to go back to.
    public const string CloseText = "Close";

    // The first line of Copy Details, before the version (UnexpectedErrorForm.vb:206-207).
    public const string ProductLine = "PaperRoute Tracker ";
    public const string ReportedLine = "Reported ";

    private readonly Exception? _failure;
    private string _note = string.Empty;

    // failure: the error; unsavedChanges: the page has unsaved edits, or a
    // library save failed since the last good one (Form1.ManuscriptPage.vb:1315);
    // logFolder: where the reports are written (<data root>/logs); canKeepWorking:
    // there is a main window to go back to; versionText and reportedAt: what
    // Copy Details names.
    public UnexpectedErrorViewModel(Exception? failure, bool unsavedChanges, string logFolder, bool canKeepWorking, string versionText, DateTime reportedAt)
    {
        _failure = failure;
        HasUnsavedChanges = unsavedChanges;
        LogFolder = logFolder ?? string.Empty;
        CanKeepWorking = canKeepWorking;
        VersionText = versionText ?? string.Empty;
        ReportedAt = reportedAt;
    }

    // Keep Working or Close PaperRoute (Close) was pressed: the window closes with it.
    public event EventHandler<ErrorChoice>? Answered;

    public string Title => WindowTitle;

    public string Heading => CanKeepWorking ? HeadingText : HasToCloseText;

    public string Message => MessageOf(_failure);

    public bool HasUnsavedChanges { get; }

    // The one thing the person needs to decide on (UnexpectedErrorForm.vb:90-97).
    public string UnsavedLine => HasUnsavedChanges ? UnsavedText : NothingUnsavedText;

    public bool CanKeepWorking { get; }

    // Close PaperRoute; "Close" when there is no window to keep working in.
    public string CloseButtonText => CanKeepWorking ? ClosePaperRouteText : CloseText;

    public string LogFolder { get; }

    public string VersionText { get; }

    public DateTime ReportedAt { get; }

    // What the last Copy Details or Open Log Folder said; empty until then.
    public string Note
    {
        get => _note;
        private set => SetProperty(ref _note, value);
    }

    // The heading and the message, the window's help text, which a screen
    // reader reads as the window opens (start-up design 6).
    public string Description => Heading + Environment.NewLine + Message;

    // The answer given, once given.
    public ErrorChoice? Choice { get; private set; }

    // The error's message, or today's words for an error with none (UnexpectedErrorForm.vb:83).
    public static string MessageOf(Exception? failure) =>
        failure?.Message is { } message && !string.IsNullOrWhiteSpace(message) ? message : NoMessageText;

    // What a bug report needs: the version, when, and the error itself
    // (UnexpectedErrorForm.Details, :200-213).
    public static string Details(Exception? failure, string versionText, DateTime reportedAt)
    {
        var builder = new StringBuilder();
        builder.AppendLine(ProductLine + versionText);
        builder.AppendLine(ReportedLine + reportedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        builder.AppendLine();
        builder.Append(failure is null ? NoMessageText : failure.ToString());
        return builder.ToString();
    }

    public string CopyText() => Details(_failure, VersionText, ReportedAt);

    // Copy Details: the details go to the window's clipboard; a clipboard
    // that refuses says so on the note line, as today. Never throws.
    public async Task CopyDetailsAsync(Func<string, Task> putOnClipboard)
    {
        ArgumentNullException.ThrowIfNull(putOnClipboard);
        try
        {
            await putOnClipboard(CopyText());
        }
        catch (Exception)
        {
            Note = ClipboardBusyText;
            return;
        }

        Note = DetailsCopiedText;
    }

    // Open Log Folder, through the window's own launcher on every system
    // (IOpenActions). A folder that did not open is said on the note line,
    // as today; one that opened changes nothing. Never throws.
    public async Task OpenLogFolderAsync(IOpenActions open)
    {
        ArgumentNullException.ThrowIfNull(open);
        bool opened;
        try
        {
            opened = await open.OpenFolderAsync(LogFolder);
        }
        catch (Exception)
        {
            opened = false;
        }

        if (!opened)
        {
            Note = CouldNotOpenText + LogFolder;
        }
    }

    // Keep Working, Enter and Esc: the safe way back to the window. With no
    // window to go back to it is not offered, and the answer is Close.
    public void KeepWorking() => Answer(CanKeepWorking ? ErrorChoice.KeepWorking : ErrorChoice.ClosePaperRoute);

    // Close PaperRoute (or Close).
    public void ClosePaperRoute() => Answer(ErrorChoice.ClosePaperRoute);

    private void Answer(ErrorChoice choice)
    {
        Choice ??= choice;
        Answered?.Invoke(this, choice);
    }
}
