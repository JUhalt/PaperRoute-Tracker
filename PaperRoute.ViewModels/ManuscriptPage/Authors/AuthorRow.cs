using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.ManuscriptPage.Authors;

// Which author of the working copy a row stands for (build 9's design, 2.2
// rule 1): the person's id and, for a legacy record that names one person
// twice, which time; never the ManuscriptAuthor object, because Working is a
// new object graph after each load, discard and save.
public readonly record struct AuthorKey(Guid AuthorId, int Occurrence);

// One author row group of the Authors section (A1a, D12): today's list line
// (EditManuscriptForm.vb:2730-2804) with its own Edit and more menu (Move Up,
// Move Down, Remove). A row added with Add Author and no person chosen yet is
// the section's pending input: it has no key and no menu, only its editor.
public sealed partial class AuthorRow : ObservableObject
{
    // Today's texts (EditManuscriptForm.vb:2743, 2756, 2763, 2794).
    public const string MissingAuthor = "[Missing author record]";

    public const string NewAuthor = "New author";

    private readonly AuthorsSection _section;

    [ObservableProperty]
    private string _line = string.Empty;

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAffiliations))]
    private string _affiliationsText = string.Empty;

    [ObservableProperty]
    private string _automationName = string.Empty;

    [ObservableProperty]
    private bool _isMe;

    [ObservableProperty]
    private bool _isCorresponding;

    [ObservableProperty]
    private bool _isMissing;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing))]
    private AuthorEditor? _editor;

    private bool _canMoveUp;
    private bool _canMoveDown;

    internal AuthorRow(AuthorsSection section) => _section = section;

    // Null for the pending row, which is not in the working copy yet.
    public AuthorKey? Key { get; internal set; }

    // Added with Add Author, no person chosen yet.
    public bool IsPending => Key is null;

    public bool IsJoined => Key is not null;

    public bool HasAffiliations => AffiliationsText.Length > 0;

    public bool IsEditing => Editor is not null;

    // The row's Edit and more menu, named with the person they act on.
    public string EditName => "Edit " + Name;

    public string MoreName => "More actions for " + Name;

    // The more menu acts while its items can (D13: no dead button is shown,
    // but a control that writes on a read-only library is off, not hidden).
    public bool CanOpenMenu => CanAct();

    // Why Edit and the more menu are off now; Edit on the row whose editor
    // is open gives it the keyboard.
    public string WhyOff => _section.WhyOff;

    public string EditHint => IsEditing ? string.Empty : WhyOff;

    // What the more button says: why it is off, or its name.
    public string MoreTip => WhyOff is { Length: > 0 } why ? why : MoreName;

    // The row as the working copy holds it at index, of count authors.
    internal void Show(AuthorKey key, int index, int count, ManuscriptAuthor author, AuthorLibraryData library)
    {
        Key = key;
        AuthorRecord? person = (library.Authors ?? []).FirstOrDefault(item => item is not null && item.Id == author.AuthorId);
        IsMissing = person is null;
        Name = person?.DisplayName ?? MissingAuthor;
        IsMe = person?.IsMe == true;
        IsCorresponding = author.IsCorrespondingAuthor;
        string affiliations = string.Join("; ", (author.AffiliationIds ?? [])
            .Select(id => (library.Affiliations ?? []).FirstOrDefault(item => item is not null && item.Id == id))
            .OfType<AffiliationRecord>()
            .Select(item => item.DisplayName));
        AffiliationsText = affiliations;

        string line = (index + 1).ToString(System.Globalization.CultureInfo.CurrentCulture) + ". " + Name;
        if (IsMe)
        {
            line += "  •  Me";
        }

        if (IsCorresponding)
        {
            line += "  •  Corresponding";
        }

        Line = line;
        AutomationName = affiliations.Length > 0 ? line + "  —  " + affiliations : line;
        _canMoveUp = index > 0;
        _canMoveDown = index < count - 1;
        OnPropertyChanged(nameof(EditName));
        OnPropertyChanged(nameof(MoreName));
        NotifyCommands();
    }

    // The pending row, after the count authors the working copy holds.
    internal void ShowPending(int count)
    {
        Key = null;
        IsMissing = false;
        Name = NewAuthor;
        IsMe = false;
        IsCorresponding = false;
        AffiliationsText = string.Empty;
        Line = (count + 1).ToString(System.Globalization.CultureInfo.CurrentCulture) + ". " + NewAuthor;
        AutomationName = Line;
        _canMoveUp = false;
        _canMoveDown = false;
        NotifyCommands();
    }

    internal void NotifyCommands()
    {
        OnPropertyChanged(nameof(IsPending));
        OnPropertyChanged(nameof(IsJoined));
        OnPropertyChanged(nameof(CanOpenMenu));
        OnPropertyChanged(nameof(WhyOff));
        OnPropertyChanged(nameof(EditHint));
        OnPropertyChanged(nameof(MoreTip));
        EditCommand.NotifyCanExecuteChanged();
        MoveUpCommand.NotifyCanExecuteChanged();
        MoveDownCommand.NotifyCanExecuteChanged();
        RemoveCommand.NotifyCanExecuteChanged();
    }

    // Opens the row's editor under it (D11); Enter on Edit does the same.
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void Edit() => _section.OpenEditor(this);

    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveUp() => _section.Move(this, -1);

    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveDown() => _section.Move(this, 1);

    // Without a question, as today (EditManuscriptForm.vb:3358-3386).
    [RelayCommand(CanExecute = nameof(CanAct))]
    private void Remove() => _section.Remove(this);

    private bool CanEdit() => IsJoined && _section.CanChange && EditHint.Length == 0;

    private bool CanAct() => IsJoined && _section.CanFinishOpenEditor;

    private bool CanMoveUp() => CanAct() && _canMoveUp;

    private bool CanMoveDown() => CanAct() && _canMoveDown;
}
