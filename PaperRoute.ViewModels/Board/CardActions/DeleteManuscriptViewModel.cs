using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.Board.CardActions;

// Delete Manuscript, the typed-word window (DeleteManuscriptForm.vb;
// Modal/DeleteManuscript; board design BD9a), asked from a card's Delete...
// and, for the manuscript page's More menu, from Delete Manuscript...: today's
// words, and Delete Manuscript on only while the text typed, trimmed, is
// DELETE, compared ordinally (DeleteManuscriptForm.vb:137-152), so "delete"
// and "DELETE." leave it off. Esc and Cancel answer no; Enter in the box
// presses nothing, as today's window has no default button.
public sealed partial class DeleteManuscriptViewModel : ObservableObject
{
    // Today's words (DeleteManuscriptForm.vb:40, 64, 74-77, 83, 99, 105).
    public const string Caption = "Delete Manuscript";
    public const string HeadingText = "Permanently remove this manuscript?";
    public const string WarningEnd = "' will be removed from PaperRoute, including its submission history, editorial decisions, notes, and file references.";
    public const string InstructionText = "Type DELETE to confirm:";
    public const string DeleteText = "Delete Manuscript";
    public const string CancelText = "Cancel";

    // The buttons' labels, their access keys marked.
    public const string DeleteLabel = "_" + DeleteText;
    public const string CancelLabel = "_" + CancelText;

    // The one word that turns Delete Manuscript on.
    public const string Word = "DELETE";

    // The off button's help text (board design 3.2 row 11, OWN): a reader
    // that says "unavailable" says why too (#478).
    public const string TypeTheWord = "Type DELETE to enable.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDelete))]
    [NotifyPropertyChangedFor(nameof(DeleteHelp))]
    private string _typedText = string.Empty;

    // The manuscript's title as the caller has it (today's
    // manuscript.Title, which may be empty).
    public DeleteManuscriptViewModel(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        ManuscriptTitle = title;
        Warning = "'" + title + WarningEnd;
    }

    public string ManuscriptTitle { get; }

    public string Title => Caption;

    public string Heading => HeadingText;

    public string Warning { get; }

    public string Instruction => InstructionText;

    // The window's help text: what it says above the box, for a reader that
    // reads a dialog's description as it opens.
    public string Description => HeadingText + Environment.NewLine + Warning;

    public bool CanDelete => IsTheWord(TypedText);

    public string DeleteHelp => CanDelete ? string.Empty : TypeTheWord;

    // DeleteManuscriptForm.vb ConfirmationChanged (:137-152).
    public static bool IsTheWord(string? text) =>
        string.Equals((text ?? string.Empty).Trim(), Word, StringComparison.Ordinal);
}
