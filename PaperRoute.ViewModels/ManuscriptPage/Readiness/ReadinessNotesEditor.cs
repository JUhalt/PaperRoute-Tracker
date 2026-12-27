using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.ManuscriptPage.Readiness;

// A requirement's notes, edited in place of the details box: today's
// Readiness Notes window (ReadinessItemNotesForm.vb; target map row 80). The
// requirement and its instructions, read only, then the notes; Save Notes
// keeps them, trimmed, in the working copy (SubmissionReadinessService
// .SetItemNotes), and Cancel leaves the requirement as it was. It holds the
// profile's and the requirement's ids, never the records.
public sealed partial class ReadinessNotesEditor : ObservableObject
{
    private readonly ReadinessSection _section;
    private readonly string _loaded;

    [ObservableProperty]
    private string _notes = string.Empty;

    internal ReadinessNotesEditor(ReadinessSection section, Guid profileId, ReadinessItemState item)
    {
        _section = section;
        ProfileId = profileId;
        ItemId = item.Id;
        Instructions = ReadinessTexts.Instructions(item);
        _loaded = item.UserNotes ?? string.Empty;
        Notes = _loaded;
    }

    public Guid ProfileId { get; }

    public Guid ItemId { get; }

    public string Heading => ReadinessTexts.NotesHeading;

    // The requirement's title and its instructions.
    public string Instructions { get; }

    // The notes typed differ from the notes the requirement has.
    public bool HasChanges => !string.Equals(Notes ?? string.Empty, _loaded, StringComparison.Ordinal);

    // Why Save Notes is off now, or empty.
    public string WhyNoWrite => _section.WhyNoWrite;

    internal string NotesValue => Notes ?? string.Empty;

    internal void NotifyCommands()
    {
        OnPropertyChanged(nameof(WhyNoWrite));
        SaveCommand.NotifyCanExecuteChanged();
    }

    partial void OnNotesChanged(string value) => _section.NoteEditorChanged();

    // Save Notes, and Enter in the notes.
    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save() => _section.KeepNotes(this);

    // Cancel, and Esc.
    [RelayCommand]
    private void Cancel() => _section.CancelNotes(this);

    private bool CanSave() => _section.CanChange;
}
