using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.Journals;

// The journal's Readiness Checklist (#431, JOURNALROWS; target map rows 32
// and 75): today's Edit journal window's checklist tab (JournalEditForm.vb:
// 346-529, 644-1065) and its Add / Edit Readiness Requirement window
// (JournalChecklistItemEditForm.vb), as rows of the journal panel edited in
// place: Add Requirement opens a new row at the end, Edit opens a row, Enter
// (or Keep) keeps it and Esc (or Cancel) drops what was typed. As today, the
// rows are a working copy of the journal's template until the journal's Save
// writes it (today's _workingChecklist, kept only when the journal is
// saved); the journal's Cancel drops them.
//
// Read Author Instructions... (today's button while the AI assistant is on,
// :496-511) opens the page's Stage panel (JournalsViewModel.AuthorInstructions,
// ASSISTBASE), which adds its accepted requirements here through Append.
public sealed partial class RequirementsEditor : ObservableObject
{
    // Today's words: the tab (:349), its intro (:374-376), the list's name
    // (:417) and its buttons (:434-479).
    public const string Heading = "Readiness Checklist";
    public const string Intro = "Build the reusable submission-readiness template for this journal. New manuscript readiness profiles copy these requirements as snapshots; later template edits do not silently rewrite existing manuscript records.";
    public const string ListName = "Checklist requirements";
    public const string AddText = "Add Requirement";
    public const string EditText = "Edit";
    public const string RemoveText = "Remove";
    public const string MoveUpText = "↑";
    public const string MoveDownText = "↓";
    public const string MoveUpTip = "Move requirement up";
    public const string MoveDownTip = "Move requirement down";

    // The row's fields, as the requirement window has them
    // (JournalChecklistItemEditForm.vb:102-205): labels, placeholders, the
    // check box's words; Required is checked for a new requirement.
    public const string TitleLabel = "Requirement title";
    public const string CategoryLabel = "Category";
    public const string DetailsLabel = "Instructions / details";
    public const string ImportanceLabel = "Importance";
    public const string RequiredText = "Required (otherwise optional)";
    public const string TitlePlaceholder = "e.g., Anonymous manuscript";
    public const string CategoryPlaceholder = "e.g., Manuscript, Editorial, Compliance";
    public const string DetailsPlaceholder = "Optional journal-specific details or instructions";

    // Keep and Cancel: the window's Save and Cancel, named for a row.
    public const string KeepText = "Keep";
    public const string CancelText = "Cancel";

    // Today's title check (SaveItem, :331-346).
    public const string TitleRequired = "Enter a short requirement title, such as Anonymous manuscript or Cover letter.";

    // Remove's question (RemoveChecklistItem, :972-985), No the default.
    public const string RemoveCaption = "Remove Readiness Requirement";

    // The field a journal's Save names when an open row stopped it.
    public const string ProblemField = "Requirement";

    private string _given = string.Empty;
    private RequirementRow? _open;
    private bool _canChange;

    [ObservableProperty]
    private bool _isEdited;

    public RequirementsEditor()
    {
        Rows.CollectionChanged += (_, _) => Changed();
    }

    // Asks the window's question (Remove); none answers as Cancel does.
    public Func<WindowQuestion, Task<int>>? Ask { get; set; }

    // Raised for the view to move the keyboard: to the row given (its first
    // box when it is open, else its Edit), or to Add Requirement for none.
    public event EventHandler<RequirementRow?>? FocusRequested;

    public ObservableCollection<RequirementRow> Rows { get; } = [];

    // The open row, if any.
    public RequirementRow? Open => _open;

    // "N reusable requirement(s)." (UpdateChecklistInfo, :759-761).
    public string CountLine
    {
        get
        {
            int count = Rows.Count(row => row.Item is not null);
            return count.ToString(CultureInfo.CurrentCulture) + (count == 1 ? " reusable requirement." : " reusable requirements.");
        }
    }

    // The library may be written now and the journal panel is open: rows
    // open, move and go; set by the page with its own state.
    public bool CanChange
    {
        get => _canChange;
        set
        {
            if (SetProperty(ref _canChange, value))
            {
                Commands();
            }
        }
    }

    // Shows the template given, unedited, ordered as today (by SortOrder,
    // then by title, :564-587); each row holds its own copy.
    public void Load(IEnumerable<JournalChecklistTemplateItem>? items)
    {
        _open = null;
        Rows.Clear();
        foreach (JournalChecklistTemplateItem item in (items ?? [])
            .Where(candidate => candidate is not null)
            .OrderBy(candidate => candidate.SortOrder)
            .ThenBy(candidate => candidate.Title ?? string.Empty, StringComparer.CurrentCultureIgnoreCase))
        {
            Rows.Add(new RequirementRow(this, Copy(item)));
        }

        _given = KeyOf(Kept());
        Changed();
    }

    // The template the journal's Save writes: the rows kept, in their order,
    // numbered 10, 20, 30 as today's NormalizeSortOrder (:1054-1065), each a
    // copy.
    public List<JournalChecklistTemplateItem> Result()
    {
        List<JournalChecklistTemplateItem> result = [];
        foreach (JournalChecklistTemplateItem item in Kept())
        {
            JournalChecklistTemplateItem copy = Copy(item);
            copy.SortOrder = (result.Count + 1) * 10;
            result.Add(copy);
        }

        return result;
    }

    // Before the journal's Save: an open row is kept as Enter keeps it; null
    // when nothing is open or it was kept, else the problem that stopped it.
    public string? KeepOpen()
    {
        if (_open is not { } row)
        {
            return null;
        }

        return Keep(row) ? null : row.Problem;
    }

    // Add Requirement: a new row at the end, open, Required checked.
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private void Add()
    {
        if (!CanOpen())
        {
            return;
        }

        var row = new RequirementRow(this, null);
        Rows.Add(row);
        OpenRow(row);
    }

    internal bool CanOpen() => CanChange && _open is null;

    // The requirements accepted in Read Author Instructions (ASSISTBASE), at
    // the end in the order given, as if typed and kept: False, and nothing
    // added, while a row is open or the checklist cannot be changed.
    internal bool Append(IReadOnlyList<JournalChecklistTemplateItem> items)
    {
        if (!CanOpen())
        {
            return false;
        }

        foreach (JournalChecklistTemplateItem item in items)
        {
            JournalChecklistTemplateItem added = Copy(item);
            added.SortOrder = (Rows.Count + 1) * 10;
            Rows.Add(new RequirementRow(this, added));
        }

        return true;
    }

    internal void Edit(RequirementRow row)
    {
        if (CanOpen() && row.Item is not null && Rows.Contains(row))
        {
            OpenRow(row);
        }
    }

    // Keep (Enter): the title is required, with today's words; the
    // requirement keeps its id, its place and where it came from.
    internal bool Keep(RequirementRow row)
    {
        if (!ReferenceEquals(row, _open))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(row.Title))
        {
            row.Problem = TitleRequired;
            FocusRequested?.Invoke(this, row);
            return false;
        }

        JournalChecklistTemplateItem? source = row.Item;
        JournalChecklistTemplateItem kept = source is null
            ? new JournalChecklistTemplateItem { Id = Guid.NewGuid(), SortOrder = (Rows.IndexOf(row) + 1) * 10 }
            : Copy(source);
        kept.Title = row.Title.Trim();
        kept.Description = (row.Description ?? string.Empty).Trim();
        kept.Category = (row.Category ?? string.Empty).Trim();
        kept.IsRequired = row.IsRequired;
        _open = null;
        row.Close(kept);
        Changed();
        FocusRequested?.Invoke(this, row);
        return true;
    }

    // Cancel (Esc): a new row goes; an edited one shows what it held.
    internal void Cancel(RequirementRow row)
    {
        if (!ReferenceEquals(row, _open))
        {
            return;
        }

        _open = null;
        if (row.Item is null)
        {
            Rows.Remove(row);
            FocusRequested?.Invoke(this, null);
        }
        else
        {
            row.Close(row.Item);
            FocusRequested?.Invoke(this, row);
        }

        Changed();
    }

    // Remove: today's Yes/No question, No the default; the keyboard goes to
    // the row now in its place, or to Add Requirement.
    internal async Task RemoveAsync(RequirementRow row)
    {
        if (!CanOpen() || row.Item is not { } item || !Rows.Contains(row))
        {
            return;
        }

        string text = "Remove '" + item.Title + "' from this reusable journal template?" + Environment.NewLine + Environment.NewLine +
            "Existing manuscript readiness profiles keep their saved snapshot of this requirement.";
        int answer = Ask is null ? 1 : await Ask(new WindowQuestion(RemoveCaption, text, [JournalsViewModel.YesChoice, JournalsViewModel.NoChoice], 1, 1));
        int index = Rows.IndexOf(row);
        if (answer != 0 || !CanOpen() || index < 0)
        {
            return;
        }

        Rows.RemoveAt(index);
        FocusRequested?.Invoke(this, Rows.Count == 0 ? null : Rows[Math.Min(index, Rows.Count - 1)]);
    }

    internal void Move(RequirementRow row, int by)
    {
        int index = Rows.IndexOf(row);
        int to = index + by;
        if (!CanOpen() || index < 0 || to < 0 || to >= Rows.Count)
        {
            return;
        }

        Rows.Move(index, to);
        FocusRequested?.Invoke(this, row);
    }

    internal bool CanMove(RequirementRow row, int by)
    {
        int to = Rows.IndexOf(row) + by;
        return CanOpen() && row.Item is not null && to >= 0 && to < Rows.Count && Rows[to].Item is not null;
    }

    internal void Edited() => Changed();

    // A deep copy, so the session's record is never changed in place.
    private static JournalChecklistTemplateItem Copy(JournalChecklistTemplateItem item) =>
        JsonSerializer.Deserialize<JournalChecklistTemplateItem>(JsonSerializer.Serialize(item)) ?? new JournalChecklistTemplateItem { Id = item.Id };

    private static string KeyOf(IEnumerable<JournalChecklistTemplateItem> items) =>
        JsonSerializer.Serialize(items.Select(item => new { item.Id, item.Title, item.Category, item.Description, item.IsRequired }));

    private IEnumerable<JournalChecklistTemplateItem> Kept() => Rows.Select(row => row.Item).OfType<JournalChecklistTemplateItem>();

    private void OpenRow(RequirementRow row)
    {
        _open = row;
        row.Begin();
        Changed();
        FocusRequested?.Invoke(this, row);
    }

    // Edited while a row is open, or while the rows differ from those given.
    private void Changed()
    {
        IsEdited = _open is not null || KeyOf(Kept()) != _given;
        OnPropertyChanged(nameof(CountLine));
        OnPropertyChanged(nameof(Open));
        Commands();
    }

    private void Commands()
    {
        AddCommand.NotifyCanExecuteChanged();
        for (int index = 0; index < Rows.Count; index++)
        {
            Rows[index].Commands(index, Rows.Count);
        }
    }

    // Long instructions on a few lines (ShortText, :793-796).
    internal static string ShortText(string value)
    {
        string text = Regex.Replace(value, "\\s+", " ").Trim();
        return text.Length <= 300 ? text : text[..300].TrimEnd() + "…";
    }
}

// One requirement of the checklist: today's list line (FormatChecklistItem,
// JournalEditForm.vb:692-721) and the details line under it
// (UpdateChecklistInfo, :752-789), with Edit, Remove, Move up and Move down;
// or, while open, the requirement window's four fields in their order.
public sealed partial class RequirementRow : ObservableObject
{
    private readonly RequirementsEditor _editor;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown))]
    private bool _isEditing;

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private string _category = string.Empty;

    [ObservableProperty]
    private string _description = string.Empty;

    [ObservableProperty]
    private bool _isRequired = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    private string _problem = string.Empty;

    [ObservableProperty]
    private string _line = string.Empty;

    [ObservableProperty]
    private string _detail = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOrigin))]
    private string _origin = string.Empty;

    private bool _canUp;
    private bool _canDown;

    internal RequirementRow(RequirementsEditor editor, JournalChecklistTemplateItem? item)
    {
        _editor = editor;
        Item = item;
        if (item is not null)
        {
            Show(item);
        }
    }

    // The requirement as kept; null for a new row not kept yet.
    public JournalChecklistTemplateItem? Item { get; private set; }

    public bool IsShown => !IsEditing;

    public bool HasProblem => Problem.Length > 0;

    public bool HasOrigin => Origin.Length > 0;

    public string AutomationName => Line + "  —  " + Detail;

    public string EditName => RequirementsEditor.EditText + " " + Item?.Title;

    public string RemoveName => RequirementsEditor.RemoveText + " " + Item?.Title;

    public string MoveUpName => "Move " + Item?.Title + " up";

    public string MoveDownName => "Move " + Item?.Title + " down";

    public static string TitleHelp => WorkflowHelpCatalog.ReadinessRequirementTitle;

    public static string CategoryHelp => WorkflowHelpCatalog.ReadinessCategory;

    public static string DetailsHelp => WorkflowHelpCatalog.ReadinessInstructions;

    public static string ImportanceHelp => WorkflowHelpCatalog.ReadinessImportance;

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void Edit() => _editor.Edit(this);

    private bool CanEdit() => Item is not null && _editor.CanOpen();

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private Task RemoveAsync() => _editor.RemoveAsync(this);

    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveUp() => _editor.Move(this, -1);

    private bool CanMoveUp() => _canUp && _editor.CanMove(this, -1);

    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveDown() => _editor.Move(this, 1);

    private bool CanMoveDown() => _canDown && _editor.CanMove(this, 1);

    [RelayCommand]
    private void Keep() => _editor.Keep(this);

    [RelayCommand]
    private void Cancel() => _editor.Cancel(this);

    // The fields as the requirement holds them; a new one is Required.
    internal void Begin()
    {
        Title = Item?.Title ?? string.Empty;
        Category = Item?.Category ?? string.Empty;
        Description = Item?.Description ?? string.Empty;
        IsRequired = Item?.IsRequired ?? true;
        Problem = string.Empty;
        IsEditing = true;
    }

    internal void Close(JournalChecklistTemplateItem item)
    {
        Item = item;
        Problem = string.Empty;
        IsEditing = false;
        Show(item);
    }

    internal void Commands(int index, int count)
    {
        _canUp = index > 0;
        _canDown = index < count - 1;
        EditCommand.NotifyCanExecuteChanged();
        RemoveCommand.NotifyCanExecuteChanged();
        MoveUpCommand.NotifyCanExecuteChanged();
        MoveDownCommand.NotifyCanExecuteChanged();
    }

    partial void OnTitleChanged(string value) => Edited();

    partial void OnCategoryChanged(string value) => Edited();

    partial void OnDescriptionChanged(string value) => Edited();

    partial void OnIsRequiredChanged(bool value) => Edited();

    private void Edited()
    {
        if (IsEditing)
        {
            _editor.Edited();
        }
    }

    // "Required  •  General  —  Cover letter", and "  •  AI suggestion" for
    // one that began as one; the details, or "No additional instructions.";
    // where an AI-found requirement came from.
    private void Show(JournalChecklistTemplateItem item)
    {
        string category = string.IsNullOrWhiteSpace(item.Category) ? "General" : item.Category.Trim();
        Line = (item.IsRequired ? "Required" : "Optional") + "  •  " + category + "  —  " + item.Title + (item.Suggestion is not null ? "  •  AI suggestion" : string.Empty);
        Detail = string.IsNullOrWhiteSpace(item.Description) ? "No additional instructions." : RequirementsEditor.ShortText(item.Description);
        Origin = AssistantSuggestionService.DescribeRequirement(item.Suggestion, ManuscriptPipeline.CoreClock.UtcNow);
        foreach (string name in (string[])[nameof(AutomationName), nameof(EditName), nameof(RemoveName), nameof(MoveUpName), nameof(MoveDownName)])
        {
            OnPropertyChanged(name);
        }
    }
}
