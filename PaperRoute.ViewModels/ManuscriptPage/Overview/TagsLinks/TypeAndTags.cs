using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview.TagsLinks;

// One work type in the Type list, named as the core names it.
public sealed record WorkTypeChoice(WorkType Type, string Name)
{
    public override string ToString() => Name;
}

// The Overview's Type and tags card (#424, build 9, TAGSLINKS; target map 5a
// row 15), as 1.0.x has it (EditManuscriptForm.vb:2245-2292,
// Controls\TagChips.vb): the kind of work, chosen from the core's nine types,
// and the manuscript's tags as chips with a box that adds one. Enter, a comma,
// a semicolon and leaving the box add what is typed, in the core's normal form
// (trimmed, no leading #, single spaces, 40 characters at most); a tag the
// manuscript already has in any capitalization is not added twice; Backspace
// in the empty box removes the last tag. The box suggests the library's tags,
// the most used first. A chip is removed with Delete or Backspace, its x or
// its menu, which also sets its colour; a colour is the author library's and
// is saved with the page.
//
// Every change goes into the frame's working copy through its edit door and
// waits for the page's Save; Discard drops it. Text still in the box is the
// section's pending input: Save adds it as a tag first, a recovery draft
// carries it, and Discard and a No on leaving clear it. While the library
// cannot be written now (read-only, a save writes, library work runs) the
// card is off and the line under it says why.
//
// Nothing here looks a tag or a type up online; the lookups of a
// manuscript's facts are #422's Stage panels.
public sealed partial class TypeAndTags : ObservableObject
{
    private readonly ManuscriptEditorViewModel _frame;
    private readonly OverviewSection _section;
    private readonly Dictionary<string, TagChip> _chips = new(StringComparer.Ordinal);
    private IReadOnlyList<string> _suggestions = [];
    private int _suggestionsToken = -1;
    private bool _pendingSaid;

    [ObservableProperty]
    private string _tagText = string.Empty;

    internal TypeAndTags(ManuscriptEditorViewModel frame, OverviewSection section)
    {
        _frame = frame;
        _section = section;
        frame.PropertyChanged += OnFrameChanged;

        // The library became read-only or writable again.
        frame.CanSaveChanged += (_, _) => NotifyCommands();
        Refresh();
    }

    // Text in the box began or ended.
    public event EventHandler? PendingChanged;

    // The view puts the keyboard in the box: a chip that held it is gone.
    public event EventHandler? BoxFocusRequested;

    // Every type in the enum's order (EditManuscriptForm.vb:2263-2265).
    public static IReadOnlyList<WorkTypeChoice> Types { get; } =
        [.. Enum.GetValues<WorkType>().Select(type => new WorkTypeChoice(type, WorkTypeService.DisplayName(type)))];

    // The working copy's type. Choosing one writes it at once; a choice
    // refused (the library cannot be written now) is put back.
    public WorkTypeChoice? SelectedType
    {
        get
        {
            WorkType type = _frame.Copy.Working.WorkType;
            return Types.FirstOrDefault(choice => choice.Type == type);
        }

        set
        {
            if (value is null || value == SelectedType)
            {
                return;
            }

            WorkType type = value.Type;
            if (!CanEdit || !_frame.Copy.Edit(working => working.WorkType = type))
            {
                OnPropertyChanged();
            }
        }
    }

    // The tags, in the manuscript's order.
    public SyncedCollection<TagChip> Tags { get; } = [];

    public bool HasTags => Tags.Count > 0;

    // The library's tags, the most used first (WorkTypeService.AllTags).
    public IReadOnlyList<string> Suggestions
    {
        get => _suggestions;
        private set => SetProperty(ref _suggestions, value);
    }

    // The library may be written now: a record is loaded, the library can
    // be saved, no save writes and no library work runs.
    public bool CanEdit =>
        _frame.IsLoaded && !_frame.IsReadOnly && !_frame.IsInputBlocked && !_frame.IsSaving && !_frame.IsLibraryBusy;

    // The type list and the box take input: the library can be saved. They
    // stay on while a save writes or library work runs, when the page stops
    // input itself and the keyboard stays where it is.
    public bool IsEditable => !_frame.IsReadOnly;

    // Why the card is off: the read-only line, or the saving line.
    public string WhyOff => CanEdit ? string.Empty : _section.WhyNoWrite is { Length: > 0 } line ? line : LibrarySaveReport.SavingText;

    public bool HasWhyOff => WhyOff.Length > 0;

    // What the box would add: the text in the core's normal form.
    private string Typed => WorkTypeService.NormalizeTag(TagText);

    // Enter, a comma, a semicolon, or leaving the box (TagEditor.Commit,
    // TagChips.vb:262-270): the text joins the tags unless it is empty or
    // already there, and the box is cleared. False, and the text stays, while
    // the library cannot be written.
    public bool AddTypedTag()
    {
        if (!CanEdit)
        {
            return false;
        }

        string tag = Typed;
        if (tag.Length > 0 && !Has(_frame.Copy.Working, tag) && !_frame.Copy.Edit(working => AddTo(working, tag)))
        {
            return false;
        }

        TagText = string.Empty;
        return true;
    }

    // Backspace in the empty box (TagChips.vb:195-199): the last tag goes.
    public void RemoveLastTag()
    {
        if (CanEdit && Tags.Count > 0 && string.IsNullOrEmpty(TagText))
        {
            RemoveTag(Tags[^1].Text);
        }
    }

    // After the copy's Changed, a load, a discard or a save: the chips by
    // their text, each in its colour, the type, and the suggestions.
    internal void Refresh()
    {
        Manuscript working = _frame.Copy.Working;
        AuthorLibraryData library = _frame.Copy.Library;
        var wanted = new List<TagChip>();
        var kept = new HashSet<string>(StringComparer.Ordinal);
        foreach (string tag in (working.Tags ?? []).Where(tag => !string.IsNullOrEmpty(tag)))
        {
            if (!kept.Add(tag))
            {
                continue;
            }

            if (!_chips.TryGetValue(tag, out TagChip? chip))
            {
                chip = new TagChip(this, tag);
                _chips[tag] = chip;
            }

            chip.Show(WorkTypeService.ColorOf(tag, library));
            wanted.Add(chip);
        }

        foreach (string gone in _chips.Keys.Where(tag => !kept.Contains(tag)).ToList())
        {
            _chips.Remove(gone);
        }

        Tags.SyncInto(wanted, int.MaxValue);
        OnPropertyChanged(nameof(HasTags));
        OnPropertyChanged(nameof(SelectedType));
        if (_suggestionsToken != _frame.Copy.Token)
        {
            _suggestionsToken = _frame.Copy.Token;
            Suggestions = WorkTypeService.AllTags(_frame.LibraryManuscripts.OfType<Manuscript>());
        }

        NotifyCommands();
    }

    internal bool HasPendingInput() => Typed.Length > 0;

    // Save (step 3, inside the edit door): the text in the box joins the
    // tags and the box is cleared. A draft carries it and the box keeps it.
    internal void ApplyPending(Manuscript target, PendingUse use)
    {
        string tag = Typed;
        if (tag.Length > 0)
        {
            AddTo(target, tag);
        }

        if (use == PendingUse.Save)
        {
            TagText = string.Empty;
        }
    }

    // A new record, a discard, a save, or a No on leaving.
    internal void Clear() => TagText = string.Empty;

    // A chip's Delete, Backspace, x or Remove Tag (TagEditor.RemoveTag,
    // TagChips.vb:273-281): every tag of that text in any capitalization
    // goes, and the keyboard goes to the box.
    internal void Remove(TagChip chip)
    {
        if (CanEdit && RemoveTag(chip.Text))
        {
            BoxFocusRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    // A colour chosen in a chip's menu (TagChips.vb:343-347): the author
    // library's colour for that tag, which Save writes with the page.
    internal void SetColor(TagChip chip, TagPalette color)
    {
        if (!CanEdit)
        {
            return;
        }

        string tag = chip.Text;
        _frame.Copy.EditLibrary(delta =>
        {
            delta.TagColors.RemoveAll(entry => entry is null || string.Equals(entry.Tag, tag, StringComparison.CurrentCultureIgnoreCase));
            delta.TagColors.Add(new TagColor { Tag = tag, Color = color });
        });
    }

    private static bool Has(Manuscript manuscript, string tag) =>
        (manuscript.Tags ?? []).Contains(tag, StringComparer.CurrentCultureIgnoreCase);

    private static void AddTo(Manuscript manuscript, string tag)
    {
        manuscript.Tags ??= [];
        if (!Has(manuscript, tag))
        {
            manuscript.Tags.Add(tag);
        }
    }

    private bool RemoveTag(string tag) =>
        _frame.Copy.Edit(working => working.Tags?.RemoveAll(item => string.Equals(item, tag, StringComparison.CurrentCultureIgnoreCase)));

    partial void OnTagTextChanged(string value)
    {
        bool now = HasPendingInput();
        if (now != _pendingSaid)
        {
            _pendingSaid = now;
            PendingChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void NotifyCommands()
    {
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(IsEditable));
        OnPropertyChanged(nameof(WhyOff));
        OnPropertyChanged(nameof(HasWhyOff));
        foreach (TagChip chip in Tags)
        {
            chip.NotifyCommands();
        }
    }

    private void OnFrameChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ManuscriptEditorViewModel.IsLoaded):
            case nameof(ManuscriptEditorViewModel.IsReadOnly):
            case nameof(ManuscriptEditorViewModel.WhyReadOnly):
            case nameof(ManuscriptEditorViewModel.IsInputBlocked):
            case nameof(ManuscriptEditorViewModel.IsSaving):
            case nameof(ManuscriptEditorViewModel.IsLibraryBusy):
                NotifyCommands();
                break;
        }
    }
}
