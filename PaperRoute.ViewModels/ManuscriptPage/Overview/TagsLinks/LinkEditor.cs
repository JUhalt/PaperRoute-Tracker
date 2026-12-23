using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview.TagsLinks;

// One related link edited in place (target map 5b, row 63: "each related
// link row (label, URL, notes) edited in place"), today's Add External Link
// and Edit External Link window (ExternalLinkEditForm.vb) in its order: the
// label, the address and the notes. Done runs the window's checks in its
// order (SaveLink, :196-253), each message under its box: a label is
// required; the address must be an http or https one; an address is required.
// What it keeps (label and notes trimmed, the address trimmed) goes into the
// working copy and waits for the page's Save. Cancel keeps nothing.
public sealed partial class LinkEditor : ObservableObject
{
    private readonly ManuscriptLinks _card;
    private readonly string _openedLabel;
    private readonly string _openedUrl;
    private readonly string _openedNotes;
    private bool _inputSaid;

    [ObservableProperty]
    private string _labelText;

    [ObservableProperty]
    private string _urlText;

    [ObservableProperty]
    private string _notesText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLabelProblem))]
    private string _labelProblem = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUrlProblem))]
    private string _urlProblem = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnfinishedProblem))]
    private string _unfinishedProblem = string.Empty;

    internal LinkEditor(ManuscriptLinks card, ManuscriptExternalLink? link)
    {
        _card = card;
        LinkId = link?.Id;
        _openedLabel = link?.Label ?? string.Empty;
        _openedUrl = link?.Url ?? string.Empty;
        _openedNotes = link?.Notes ?? string.Empty;
        _labelText = _openedLabel;
        _urlText = _openedUrl;
        _notesText = _openedNotes;
    }

    // Raised when the typed values begin or end being different from those
    // the editor opened with.
    public event EventHandler? InputStateChanged;

    // Null for Add Link; the link's id for Edit.
    public Guid? LinkId { get; }

    public bool IsNew => LinkId is null;

    public string Heading => IsNew ? TagsLinksTexts.AddHeading : TagsLinksTexts.EditHeading;

    public bool HasLabelProblem => LabelProblem.Length > 0;

    public bool HasUrlProblem => UrlProblem.Length > 0;

    public bool HasUnfinishedProblem => UnfinishedProblem.Length > 0;

    // Something differs from what the editor opened with.
    public bool HasInput =>
        !Same(LabelText, _openedLabel) || !Same(UrlText, _openedUrl) || !Same(NotesText, _openedNotes);

    // The window's checks in its order. False, with the message under its
    // box and that box named, when one fails.
    internal bool TryRead(out string label, out string url, out string notes, out LinksFocus failed)
    {
        label = (LabelText ?? string.Empty).Trim();
        url = (UrlText ?? string.Empty).Trim();
        notes = (NotesText ?? string.Empty).Trim();
        LabelProblem = string.Empty;
        UrlProblem = string.Empty;
        failed = LinksFocus.EditorLabel;
        if (label.Length == 0)
        {
            LabelProblem = TagsLinksTexts.LabelRequired;
            return false;
        }

        failed = LinksFocus.EditorUrl;
        if (url.Length == 0)
        {
            UrlProblem = TagsLinksTexts.UrlRequired;
            return false;
        }

        if (!UrlSafetyService.IsSafeHttpUrl(url))
        {
            UrlProblem = TagsLinksTexts.InvalidExternalLink;
            return false;
        }

        return true;
    }

    // Save stopped on this editor: its line under the buttons.
    internal void ShowUnfinished() => UnfinishedProblem = HasInput ? TagsLinksTexts.EditorUnfinished : string.Empty;

    internal void NotifyCommands() => DoneCommand.NotifyCanExecuteChanged();

    private static bool Same(string? typed, string opened) =>
        string.Equals((typed ?? string.Empty).Trim(), opened.Trim(), StringComparison.Ordinal);

    // Done, and Enter in the editor: the window's Save.
    [RelayCommand(CanExecute = nameof(CanDone))]
    private void Done() => _card.Commit(this);

    private bool CanDone() => _card.CanWrite;

    // Cancel, and Esc in the editor.
    [RelayCommand]
    private void Cancel() => _card.CancelEditor(this);

    partial void OnLabelTextChanged(string value)
    {
        LabelProblem = string.Empty;
        InputChanged();
    }

    partial void OnUrlTextChanged(string value)
    {
        UrlProblem = string.Empty;
        InputChanged();
    }

    partial void OnNotesTextChanged(string value) => InputChanged();

    private void InputChanged()
    {
        bool now = HasInput;
        if (!now)
        {
            UnfinishedProblem = string.Empty;
        }

        if (now != _inputSaid)
        {
            _inputSaid = now;
            OnPropertyChanged(nameof(HasInput));
            InputStateChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
