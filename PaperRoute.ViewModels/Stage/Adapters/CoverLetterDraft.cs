using System.Security;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings.About;

namespace PaperRoute.ViewModels.Stage.Adapters;

// The letter the assistant drafted, in the review of Draft Cover Letter
// (#422, build 7, ASSISTCOVER): 1.0.x's letter step (Forms\CoverLetterForm.vb).
// It is a starting point the person rewrites here, then copies, or saves as
// a file of its own. PaperRoute keeps it nowhere: not in the manuscript, and
// not in the library. What Copy and Save As... did is said between the letter
// and its buttons, as in 1.0.x, so that it is in sight where they are
// pressed; one that fails leaves the letter as it is.
public sealed partial class CoverLetterDraft : ObservableObject
{
    public const string BoxName = "Cover letter to edit";
    public const string CopyLabel = "_Copy";
    public const string CopyName = "Copy";
    public const string SaveLabel = "_Save As...";
    public const string SaveName = "Save As...";

    public const string Copied = "Copied.";
    public const string ClipboardBusy = "The clipboard is busy; try Copy again.";
    public const string CouldNotSave = "The letter couldn't be saved. ";

    // The save picker's title, types and name.
    public const string PickerTitle = "Save Cover Letter";
    public const string SuggestedFileName = "Cover letter.txt";
    public const string TextType = "Text (*.txt)";
    public const string MarkdownType = "Markdown (*.md)";

    private readonly Func<string, Task<bool>> _copy;
    private readonly Func<string, Task<string?>> _choose;

    // The letter as it was drafted, or as it was copied or saved last.
    private string _kept;
    private bool _working;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnkeptChanges))]
    [NotifyCanExecuteChangedFor(nameof(CopyCommand), nameof(SaveCommand))]
    private string _text;

    // What Copy or Save As... did, or why the letter was not closed.
    [ObservableProperty]
    private string _line = string.Empty;

    // copy puts a text on the clipboard; choose asks for a file with a name
    // to suggest, null for none chosen.
    public CoverLetterDraft(string intro, string text, Func<string, Task<bool>> copy, Func<string, Task<string?>> choose)
    {
        ArgumentNullException.ThrowIfNull(intro);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(copy);
        ArgumentNullException.ThrowIfNull(choose);
        Intro = intro;
        _text = text.ReplaceLineEndings();
        _kept = _text;
        _copy = copy;
        _choose = choose;
    }

    // Who drafted it, and that it is to be rewritten.
    public string Intro { get; }

    // The person changed the letter and has neither copied nor saved it since.
    public bool HasUnkeptChanges => !string.Equals(Text ?? string.Empty, _kept, StringComparison.Ordinal);

    // Why the letter was not closed, or the page not saved.
    public void SayNotKept()
    {
        Line = string.Empty; // said again is read again
        Line = CoverLetterStage.NotKept;
    }

    // Both stay on while one works, so the button pressed keeps the keyboard.
    [RelayCommand(CanExecute = nameof(HasText), AllowConcurrentExecutions = true)]
    private Task CopyAsync() => OneAtATimeAsync(async () =>
    {
        // The line is cleared first, so the same one said twice is read twice.
        Line = string.Empty;
        string text = Text;
        if (await _copy(text))
        {
            Keep(text);
            Line = Copied;
        }
        else
        {
            Line = ClipboardBusy;
        }
    });

    [RelayCommand(CanExecute = nameof(HasText), AllowConcurrentExecutions = true)]
    private Task SaveAsync() => OneAtATimeAsync(async () =>
    {
        string? path;
        try
        {
            path = await _choose(SuggestedFileName);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Line = CouldNotSave + ex.Message;
            return;
        }

        // None chosen: what was said last stays, as in 1.0.x.
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        Line = string.Empty;
        string text = Text;
        try
        {
            await File.WriteAllTextAsync(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or NotSupportedException)
        {
            Line = CouldNotSave + DiagnosticsSectionViewModel.WriteFailureText(path, ex);
            return;
        }

        Keep(text);
        Line = "Saved as " + Path.GetFileName(path) + ".";
    });

    private bool HasText() => !string.IsNullOrWhiteSpace(Text);

    private async Task OneAtATimeAsync(Func<Task> work)
    {
        if (_working || !HasText())
        {
            return;
        }

        _working = true;
        try
        {
            await work();
        }
        finally
        {
            _working = false;
        }
    }

    private void Keep(string text)
    {
        _kept = text;
        OnPropertyChanged(nameof(HasUnkeptChanges));
    }
}
