using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.ViewModels.Settings.OnlineAndAssistant;

// One key's row on the Settings page (#435, build 20, SETTINGSONLINE):
// today's KeyRow (SettingsForm.vb:1692-1740) with today's Add Key window
// (ApiKeyForm.vb, OpenAlexKeyForm.vb) as a panel in the row. The row says
// whether a key is stored, and holds a change that waits for Save: a key to
// add, or a request to remove the stored one. The key typed is held only
// here, in memory, until Save writes it to the key store or the change is
// dropped; the panel's box is cleared the moment it closes, and nothing
// shows a key again once it is added. It is never written to the settings,
// the library, a notice or the Diagnostics report. A text in the box is an
// unsaved change of the page: today's window had to be closed before Save or
// Cancel could be reached, so a key typed was never left behind unseen. Here
// Save takes it as Add Key would (TakeTyped), or names the box.
public sealed partial class KeyRowViewModel : ObservableObject
{
    private string? _pendingKey;
    private bool _hasKey;
    private bool _unread;
    private bool _removeRequested;
    private bool _outdated;
    private bool _mayAdd = true;
    private bool _mayChange = true;
    private IOpenActions? _links;

    // The entry panel is open.
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BeginEntryCommand))]
    private bool _isEntering;

    // The text in the panel's box: masked unless Show is ticked.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Hint))]
    [NotifyPropertyChangedFor(nameof(HasHint))]
    [NotifyCanExecuteChangedFor(nameof(AddEntryCommand))]
    private string _entryText = string.Empty;

    // Today's Show check box (ApiKeyForm.vb:130-133).
    [ObservableProperty]
    private bool _showEntry;

    // What the last try to open the key page said; empty until one fails.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLinkNote))]
    private string _linkNote = string.Empty;

    // name: the key store's name for the key; stem: the start of the row's
    // AutomationIds ("Settings.OpenAlexKey").
    public KeyRowViewModel(string name, KeyWords words, string stem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(words);
        ArgumentException.ThrowIfNullOrWhiteSpace(stem);
        Name = name;
        Words = words;
        Stem = stem;
    }

    // Raised when the person types in the panel's box, adds a key to the row
    // or asks to remove one.
    public event EventHandler? Edited;

    // Raised when the panel opens, for the view to give its box the keyboard.
    public event EventHandler? EntryOpened;

    // Raised when the panel closes, for the view to give the keyboard back
    // to the row's button.
    public event EventHandler? EntryClosed;

    public string Name { get; }

    public KeyWords Words { get; }

    public string Stem { get; }

    public string StatusId => Stem + ".Status";

    public string AddId => Stem + ".Add";

    public string RemoveId => Stem + ".Remove";

    public string BoxId => Stem + ".Box";

    public string ShowId => Stem + ".Show";

    public string ConfirmId => Stem + ".AddKey";

    public string CancelId => Stem + ".Cancel";

    public string LinkId => Stem + ".KeyPage";

    // A key is stored now.
    public bool HasKey => _hasKey;

    // A key is kept that cannot be read now, and nothing asks to change it.
    internal bool StaysUnread => _unread && !_removeRequested && _pendingKey is null;

    // There is a key to remove, readable or not.
    public bool HasKeyToRemove => WillHaveKey || StaysUnread;

    // The key to add on Save, or null. Never bound, never shown.
    internal string? PendingKey => _pendingKey;

    public bool HasPendingKey => _pendingKey is not null;

    // The panel's box holds a text that is not added yet.
    internal bool HasTypedKey => IsEntering && EntryText.Trim().Length > 0;

    public bool RemoveRequested => _removeRequested;

    // A stored server key added for an address other than the one set.
    public bool Outdated => _outdated;

    // How many times the row was changed by the person: a Test Connection
    // result holds only for the keys as they were (TestSetup, :1409-1413).
    public int Edits { get; private set; }

    public bool WillHaveKey => _pendingKey is not null || (_hasKey && !_removeRequested && !_outdated);

    public bool WillRemove => _pendingKey is null && ((_hasKey && (_removeRequested || _outdated)) || (_unread && _removeRequested));

    public string StatusText =>
        _pendingKey is not null ? KeyWords.WillBeAdded
        : (_hasKey || _unread) && _removeRequested ? KeyWords.WillBeRemoved
        : _hasKey && _outdated ? KeyWords.WillBeRemovedOutdated
        : _hasKey ? KeyWords.Added
        : _unread ? KeyWords.CannotBeRead
        : KeyWords.NotAdded;

    public string AddText => HasKeyToRemove ? Words.ReplaceText : Words.AddText;

    public string Hint => KeyWords.HintFor(EntryText, Words.Noun);

    public bool HasHint => Hint.Length > 0;

    public bool HasLinkNote => LinkNote.Length > 0;

    // What opens the key page: the window's launcher (the view gives it;
    // a test gives its own).
    public IOpenActions? Links
    {
        get => _links;
        set
        {
            if (SetProperty(ref _links, value))
            {
                OpenKeyPageCommand.NotifyCanExecuteChanged();
            }
        }
    }

    // What the store holds, as last read.
    internal void ShowStored(bool hasKey, bool unread)
    {
        _hasKey = hasKey;
        _unread = unread && !hasKey;
        Refresh();
    }

    // The change waiting for Save is dropped (Discard, Cancel, a save done).
    internal void DropChange()
    {
        _pendingKey = null;
        _removeRequested = false;
        CloseEntry(raise: false);
        Refresh();
    }

    // The change that Save took is done with: the key store holds it, or the
    // stored key could not be removed. A change the person made to the row
    // since, or a key being typed, stays.
    internal void ChangeDone(int edits)
    {
        if (Edits == edits)
        {
            _pendingKey = null;
            _removeRequested = false;
            Refresh();
        }
    }

    // Save went through: a panel opened and left empty closes.
    internal void CloseEmptyEntry()
    {
        if (!HasTypedKey)
        {
            CloseEntry(raise: false);
        }
    }

    // Save takes a key typed and not added yet, as Add Key would. False: the
    // text is no key, or no key may be added now; nothing changes.
    internal bool TakeTyped()
    {
        if (!CanAddEntry())
        {
            return false;
        }

        AddEntry();
        return true;
    }

    internal bool CanTakeTyped => CanAddEntry();

    // The page's rules for the row (RefreshKeyState, :1340-1361): whether a
    // stored key no longer fits the address set, whether a key may be added
    // now (its service is chosen), and whether the row may change at all (a
    // library that cannot save its settings changes no key). A panel with a
    // text in its box stays open, Add Key off: an address being corrected is
    // no address for a moment, and must not take the key typed with it.
    internal void ShowRules(bool outdated, bool mayAdd, bool mayChange)
    {
        _outdated = outdated;
        _mayAdd = mayAdd;
        _mayChange = mayChange;
        if (!(_mayAdd && _mayChange) && !HasTypedKey)
        {
            CloseEntry(raise: false);
        }

        Refresh();
    }

    [RelayCommand(CanExecute = nameof(CanBeginEntry))]
    private void BeginEntry()
    {
        EntryText = string.Empty;
        ShowEntry = false;
        LinkNote = string.Empty;
        IsEntering = true;
        EntryOpened?.Invoke(this, EventArgs.Empty);
    }

    private bool CanBeginEntry() => _mayAdd && _mayChange && !IsEntering;

    // Add Key (AddKey, :1533-1539): the key typed, trimmed, waits for Save.
    [RelayCommand(CanExecute = nameof(CanAddEntry))]
    private void AddEntry()
    {
        string key = EntryText.Trim();
        if (!StoredKeys.IsPlausible(key))
        {
            return;
        }

        _pendingKey = key;
        _removeRequested = false;
        Edits++;
        CloseEntry(raise: true);
        Refresh();
        Edited?.Invoke(this, EventArgs.Empty);
    }

    private bool CanAddEntry() => _mayAdd && _mayChange && IsEntering && StoredKeys.IsPlausible(EntryText.Trim());

    [RelayCommand]
    private void CancelEntry() => CloseEntry(raise: true);

    // Remove (:1214-1220): a key not yet saved is dropped, a
    // stored one is removed on Save.
    [RelayCommand(CanExecute = nameof(CanRemove))]
    private void Remove()
    {
        _pendingKey = null;
        _removeRequested = _hasKey || _unread;
        Edits++;
        CloseEntry(raise: false);
        Refresh();
        Edited?.Invoke(this, EventArgs.Empty);
    }

    // A stored key can always be removed, whichever service is chosen.
    private bool CanRemove() => HasKeyToRemove && _mayChange;

    // The key page in the browser (today's link, ApiKeyForm.vb). Never throws.
    [RelayCommand(CanExecute = nameof(CanOpenKeyPage))]
    private async Task OpenKeyPageAsync()
    {
        if (Links is not { } links || !Words.HasLink)
        {
            return;
        }

        LinkNote = string.Empty;
        bool opened;
        try
        {
            opened = await links.OpenLinkAsync(new Uri(Words.LinkAddress));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            opened = false;
        }

        if (!opened)
        {
            LinkNote = "PaperRoute could not open " + Words.LinkAddress + ".";
        }
    }

    private bool CanOpenKeyPage() => Links is not null && Words.HasLink;

    private void CloseEntry(bool raise)
    {
        bool was = IsEntering;
        EntryText = string.Empty;
        ShowEntry = false;
        IsEntering = false;
        if (was && raise)
        {
            EntryClosed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Refresh()
    {
        OnPropertyChanged(nameof(HasKey));
        OnPropertyChanged(nameof(HasPendingKey));
        OnPropertyChanged(nameof(RemoveRequested));
        OnPropertyChanged(nameof(Outdated));
        OnPropertyChanged(nameof(WillHaveKey));
        OnPropertyChanged(nameof(WillRemove));
        OnPropertyChanged(nameof(HasKeyToRemove));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(AddText));
        BeginEntryCommand.NotifyCanExecuteChanged();
        AddEntryCommand.NotifyCanExecuteChanged();
        RemoveCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsEnteringChanged(bool value) => AddEntryCommand.NotifyCanExecuteChanged();

    // Typing is a change of the page: a leave asks about it.
    partial void OnEntryTextChanged(string value)
    {
        if (HasTypedKey)
        {
            Edited?.Invoke(this, EventArgs.Empty);
        }
    }
}
