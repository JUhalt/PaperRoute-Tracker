using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage.Authors;

// Where the view puts the keyboard when the section asks (design 6; D12).
public enum AuthorFocus
{
    // The row's Edit button.
    Edit,

    // Add Author.
    AddAuthor,

    // The editor's person picker, or New person... when there is no one to pick.
    Person,

    // The editor's affiliations list.
    Affiliations,

    // New person's first box, and its ORCID iD box.
    NewPerson,
    NewPersonOrcid,

    // New affiliation's first box.
    NewAffiliation,

    // The buttons that open the two forms.
    NewPersonButton,
    NewAffiliationButton,
}

// A request for the keyboard: a part of a row, or Add Author (Row null).
public sealed record AuthorFocusRequest(AuthorRow? Row, AuthorFocus Part);

// The Authors section (build 9's design 3.4, A1a and A1b; D11, D12), in
// place of today's Authors card (EditManuscriptForm.vb:1393-1516, 2683-3451)
// and its three windows: Add / Edit Author (ManuscriptAuthorForm), and the
// reusable library's Add Author and Add Affiliation (AuthorEditForm,
// AffiliationEditForm), which Manage Library opened. The info line, then one
// row group per author in the manuscript's order, each with Edit and a more
// menu (Move Up, Move Down, Remove), and Add Author, which opens an empty
// row with its editor. Every change goes through the frame's working copy:
// the authors through its edit door (Copy.Edit), people and affiliations
// made in place through its library door (Copy.EditLibrary), where they wait
// for Save, which writes them to the author file first.
//
// Rows hold keys, never objects of the working copy (2.2 rule 1), are
// reconciled by key on every change (rule 3), and Attach closes every editor
// (rule 2). One editor of the page is open at a time (PageEditors): Add
// Author, another row's Edit and the more menu finish this section's own open
// editor as Done does, and wait while it holds something Done would not keep,
// or while an editor of another tab is open (WhyOff). A row added with no person chosen
// yet is the section's pending input: Save drops it while nothing is chosen
// on it, and stops on it, beside its picker, once something is.
//
// While the library is read-only, or a save writes, or library work runs
// (the frame's IsReadOnly and IsInputBlocked), every command is off and
// refuses when it runs anyway (the read-only rule, LibraryWrites).
public sealed partial class AuthorsSection : ObservableObject, IManuscriptSection
{
    public const string SectionKey = "Authors";

    // The info line (EditManuscriptForm.vb:2711-2723).
    public const string NoAuthors = "No authors assigned yet. Use Add Author to build the manuscript author list.";

    // A pending row with something chosen on it and no person (Done, Save).
    public const string PersonField = "Authors.Person";

    public const string PersonRequired = "Choose a person for this author, or choose Cancel.";

    // A New person or New affiliation form with something typed in it and
    // not added yet (Save, the save question on leaving).
    public const string FormField = "Authors.NewRecord";

    private readonly ManuscriptEditorViewModel _frame;
    private readonly Dictionary<AuthorKey, AuthorRow> _rows = [];
    private AuthorRow? _pending;
    private readonly PageEditor _joined;
    private bool _formInputSaid;

    public AuthorsSection(ManuscriptEditorViewModel frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        _frame = frame;
        frame.PropertyChanged += OnFrameChanged;
        frame.ProblemFocusRequested += OnProblemFocusRequested;
        _joined = frame.Editors.Join(this, nameof(Editor), () => Editor is not null, PageEditors.FinishOrCancel(Title));
        frame.Editors.Changed += (_, _) => NotifyCommands();
    }

    public event EventHandler? PendingChanged;

    // The view moves the keyboard as asked, once the rows are laid out.
    public event EventHandler<AuthorFocusRequest>? FocusRequested;

    public string Key => SectionKey;

    public string Title => SectionKey;

    // The row groups, in the manuscript's order, the pending row last.
    public SyncedCollection<AuthorRow> Rows { get; } = [];

    // The editor open, if any.
    public AuthorEditor? Editor { get; private set; }

    public string InfoText
    {
        get
        {
            int count = Authors(_frame.Copy.Working).Count;
            return count == 0
                ? NoAuthors
                : count.ToString(CultureInfo.CurrentCulture) + (count == 1 ? " structured author." : " structured authors.") + " Order is manuscript-specific.";
        }
    }

    // The fields of a library that cannot be saved cannot be changed.
    public bool IsReadOnly => _frame.IsReadOnly;

    public bool IsEditable => !IsReadOnly;

    // What Add Author says while it is off on a library that cannot be
    // saved: the frame's line (ReadOnlyLine on a snapshot).
    public string ReadOnlyLine => _frame.IsLoaded && IsReadOnly ? _frame.WhyReadOnly : string.Empty;

    public bool HasReadOnlyLine => ReadOnlyLine.Length > 0;

    // Save's step 5 stopped on the pending row's person.
    internal bool SaveStoppedOnPerson => _frame.Problems.Any(problem => problem.Field == PersonField);

    // Save's step 5 stopped on a New person or New affiliation form.
    internal bool SaveStoppedOnForm => _frame.Problems.Any(problem => problem.Field == FormField);

    // Something typed in the open editor's New person or New affiliation
    // form and not added yet: today's window for it is modal, so nothing
    // else on the page could be reached while it held typed text.
    private bool HasFormInput => Editor?.HasFormInput == true;

    // A command may change the copy now: a record is loaded, the library can
    // be saved, and no save writes and no library work runs.
    internal bool CanChange => _frame.IsLoaded && !_frame.IsReadOnly && !_frame.IsInputBlocked;

    // Why another row's Edit and the more menus are off now: the library
    // cannot be written, an editor of another tab is open, or this section's
    // own holds something that finishing it would drop.
    public string WhyOff =>
        WhyNoWrite is { Length: > 0 } line ? line
        : HasUnkeptInput() ? _frame.Editors.WhyWaits
        : _frame.Editors.WhyWaitsBeside(_joined);

    // Why Add Author is off: the same, but it always shows a new row that
    // is already open.
    public string AddHint => _pending is not null ? WhyNoWrite : WhyOff;

    private string WhyNoWrite =>
        HasReadOnlyLine ? ReadOnlyLine
        : _frame.IsLoaded && _frame.IsInputBlocked ? LibrarySaveReport.SavingText
        : string.Empty;

    // A row's editor may open, and the row move or go: nothing is dropped by it.
    internal bool CanFinishOpenEditor => CanChange && WhyOff.Length == 0;

    internal AuthorLibraryData Library => _frame.Copy.Library;

    // The working copy itself is the frame's; rows are rebuilt from it by
    // key, so a row that stays keeps its view, and every editor closes.
    public void Attach(WorkingCopy copy)
    {
        CloseEditor();
        DropPending(raise: true);
        Refresh();
    }

    public void Refresh()
    {
        List<ManuscriptAuthor> authors = Authors(_frame.Copy.Working);
        var counts = new Dictionary<Guid, int>();
        var wanted = new List<AuthorRow>(authors.Count + 1);
        var kept = new HashSet<AuthorKey>();
        for (int index = 0; index < authors.Count; index++)
        {
            ManuscriptAuthor author = authors[index];
            int occurrence = counts.TryGetValue(author.AuthorId, out int seen) ? seen : 0;
            counts[author.AuthorId] = occurrence + 1;
            var key = new AuthorKey(author.AuthorId, occurrence);
            if (!_rows.TryGetValue(key, out AuthorRow? row))
            {
                row = new AuthorRow(this);
                _rows[key] = row;
            }

            row.Show(key, index, authors.Count, author, Library);
            kept.Add(key);
            wanted.Add(row);
        }

        foreach (AuthorKey gone in _rows.Keys.Where(key => !kept.Contains(key)).ToList())
        {
            if (Editor is { } open && ReferenceEquals(open.Row, _rows[gone]))
            {
                CloseEditor();
            }

            _rows.Remove(gone);
        }

        if (_pending is not null)
        {
            _pending.ShowPending(authors.Count);
            wanted.Add(_pending);
        }

        Rows.SyncInto(wanted, int.MaxValue);
        Editor?.Refresh();
        OnPropertyChanged(nameof(InfoText));
        NotifyCommands();
    }

    // The pending row, and a New person or New affiliation form with
    // something typed in it (text not in the working copy yet).
    public bool HasPendingInput() => _pending is not null || HasFormInput;

    // A form not added yet, or a new row with something on it and no author;
    // Save drops a new row with nothing on it (ApplyPending).
    public bool HasUnkeptInput() =>
        HasFormInput || (_pending is not null && Editor is { HasContent: true } open && ReferenceEquals(open.Row, _pending));

    // Save (step 3): a pending row with nothing chosen on it is dropped; one
    // with something chosen stays, and is a problem (Problems). An editor on
    // a row of the copy closes, its affiliations written as Done writes them.
    // An editor whose New person or New affiliation form holds typed text
    // stays open, its row with it, and the form is a problem: Save neither
    // drops what was typed nor adds a record no one added.
    // For a draft nothing joins: a row with no person cannot go into one.
    public void ApplyPending(Manuscript target, PendingUse use)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (use != PendingUse.Save || HasFormInput)
        {
            return;
        }

        if (_pending is not null && Editor is { } pending && ReferenceEquals(pending.Row, _pending) && !pending.HasContent)
        {
            DropPending(raise: true);
        }

        if (Editor is { Row.Key: AuthorKey key } open)
        {
            List<ManuscriptAuthor> authors = Authors(target);
            int at = IndexOf(authors, key);
            if (at >= 0)
            {
                authors[at].AffiliationIds = open.CheckedIds();
            }

            AuthorRow row = open.Row;
            CloseEditor();
            RequestFocus(row, AuthorFocus.Edit);
        }
    }

    public void ClearPending()
    {
        CloseEditor();
        DropPending(raise: true);
        Refresh();
    }

    public IReadOnlyList<FieldProblem> Problems()
    {
        List<FieldProblem> found = [];
        if (Editor is { HasFormInput: true } editor)
        {
            found.Add(new FieldProblem(FormField, editor.FormUnfinished));
        }

        if (_pending is not null)
        {
            found.Add(new FieldProblem(PersonField, PersonRequired));
        }

        return found;
    }

    // Typing in a New person or New affiliation form began, or the form
    // emptied or closed: the page's unsaved state follows.
    internal void NotePendingInput()
    {
        bool now = HasFormInput;
        if (now != _formInputSaid)
        {
            _formInputSaid = now;
            PendingChanged?.Invoke(this, EventArgs.Empty);
            NotifyCommands();
        }
    }

    // Add Author (EditManuscriptForm.vb:3189-3269): an empty row at the end
    // with its editor open, the keyboard on its person picker. On an empty
    // library the editor says so and opens New person... at once, as today's
    // Add Author opened Manage Library. A pending row already open is shown
    // again instead of a second one.
    [RelayCommand(CanExecute = nameof(CanAddAuthor))]
    private void AddAuthor()
    {
        if (!CanAddAuthor())
        {
            return;
        }

        if (_pending is not null)
        {
            RequestFocus(_pending, AuthorFocus.Person);
            return;
        }

        FinishOpenEditor();
        var row = new AuthorRow(this);
        _pending = row;
        Refresh();
        OpenEditorOn(row, rowAtOpen: null);
        PendingChanged?.Invoke(this, EventArgs.Empty);
        if (Editor is { HasPeople: false, PeopleMessage: AuthorEditor.EmptyLibrary } editor)
        {
            editor.StartNewPersonCommand.Execute(null);
        }
        else
        {
            RequestFocus(row, AuthorFocus.Person);
        }
    }

    // Edit (and Enter on it, D12): the row's editor opens under it, the one
    // open before closing as Done closes it.
    internal void OpenEditor(AuthorRow row)
    {
        if (!CanChange || row.Key is not AuthorKey key)
        {
            return;
        }

        if (Editor is { } open && ReferenceEquals(open.Row, row))
        {
            RequestFocus(row, AuthorFocus.Person);
            return;
        }

        if (!CanFinishOpenEditor)
        {
            return;
        }

        FinishOpenEditor();
        List<ManuscriptAuthor> authors = Authors(_frame.Copy.Working);
        int at = IndexOf(authors, key);
        if (at < 0)
        {
            return;
        }

        OpenEditorOn(row, Clone(authors[at]));
        RequestFocus(row, AuthorFocus.Person);
    }

    // Move Up and Move Down (EditManuscriptForm.vb:3389-3451), from the menu
    // and with Alt+Up and Alt+Down on the row: the keyboard stays on the
    // moved row's Edit (D12). An editor open closes first, as Done.
    internal void Move(AuthorRow row, int by)
    {
        if (!CanFinishOpenEditor || row.Key is not AuthorKey key)
        {
            return;
        }

        FinishOpenEditor();
        int at = IndexOf(Authors(_frame.Copy.Working), key);
        int to = at + by;
        if (at < 0 || to < 0 || to >= Authors(_frame.Copy.Working).Count)
        {
            return;
        }

        if (_frame.Copy.Edit(working =>
        {
            List<ManuscriptAuthor> authors = Authors(working);
            int from = IndexOf(authors, key);
            ManuscriptAuthor moved = authors[from];
            authors.RemoveAt(from);
            authors.Insert(to, moved);
        }))
        {
            RequestFocus(row, AuthorFocus.Edit);
        }
    }

    // Remove, with no question (EditManuscriptForm.vb:3358-3386): the
    // keyboard goes to the next row's Edit, or the last row's, or to Add
    // Author when none is left.
    internal void Remove(AuthorRow row)
    {
        if (!CanFinishOpenEditor || row.Key is not AuthorKey key)
        {
            return;
        }

        if (Editor is { } open && !ReferenceEquals(open.Row, row))
        {
            FinishOpenEditor();
        }
        else
        {
            CloseEditor();
        }

        int at = IndexOf(Authors(_frame.Copy.Working), key);
        if (at < 0 || !_frame.Copy.Edit(working => Authors(working).RemoveAt(IndexOf(Authors(working), key))))
        {
            return;
        }

        List<AuthorRow> joined = [.. Rows.Where(item => item.IsJoined)];
        RequestFocus(joined.Count == 0 ? null : joined[Math.Min(at, joined.Count - 1)], joined.Count == 0 ? AuthorFocus.AddAuthor : AuthorFocus.Edit);
    }

    // The person chosen in an editor: a pending row joins the copy at the
    // end with what is chosen on it (the corresponding rule applied); a row
    // of the copy takes the new person in its place. The row keeps its view:
    // it is filed under its new key before the copy changes.
    internal bool ChoosePerson(AuthorEditor editor, Guid person)
    {
        if (!CanChange)
        {
            return false;
        }

        AuthorRow row = editor.Row;
        List<ManuscriptAuthor> authors = Authors(_frame.Copy.Working);
        if (row.Key is not AuthorKey key)
        {
            var added = new ManuscriptAuthor
            {
                AuthorId = person,
                AffiliationIds = editor.CheckedIds(),
                IsCorrespondingAuthor = editor.IsCorresponding,
            };
            var joinedKey = new AuthorKey(person, authors.Count(author => author.AuthorId == person));
            _rows[joinedKey] = row;
            row.Key = joinedKey;
            _pending = null;
            bool joined = _frame.Copy.Edit(working =>
            {
                List<ManuscriptAuthor> list = working.Authors ??= [];
                if (added.IsCorrespondingAuthor)
                {
                    list.ForEach(author => author.IsCorrespondingAuthor = false);
                }

                list.Add(added);
            });
            if (!joined)
            {
                _rows.Remove(joinedKey);
                row.Key = null;
                _pending = row;
                return false;
            }

            PendingChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }

        int at = IndexOf(authors, key);
        if (at < 0)
        {
            return false;
        }

        var newKey = new AuthorKey(person, authors.Take(at).Count(author => author.AuthorId == person));
        Rekey(row, key, newKey);
        if (!_frame.Copy.Edit(working => Authors(working)[IndexOf(Authors(working), key)].AuthorId = person))
        {
            Rekey(row, newKey, key);
            return false;
        }

        return true;
    }

    internal bool WriteAffiliations(AuthorEditor editor)
    {
        if (editor.Row.Key is not AuthorKey key)
        {
            PendingChanged?.Invoke(this, EventArgs.Empty);
            NotifyCommands();
            return true;
        }

        if (!CanChange)
        {
            return false;
        }

        List<Guid> ids = editor.CheckedIds();
        return _frame.Copy.Edit(working => Authors(working)[IndexOf(Authors(working), key)].AffiliationIds = ids);
    }

    // At most one corresponding author: ticking one clears the others.
    internal bool WriteCorresponding(AuthorEditor editor)
    {
        if (editor.Row.Key is not AuthorKey key)
        {
            PendingChanged?.Invoke(this, EventArgs.Empty);
            NotifyCommands();
            return true;
        }

        if (!CanChange)
        {
            return false;
        }

        bool value = editor.IsCorresponding;
        return _frame.Copy.Edit(working =>
        {
            List<ManuscriptAuthor> authors = Authors(working);
            ManuscriptAuthor mine = authors[IndexOf(authors, key)];
            if (value)
            {
                authors.ForEach(author => author.IsCorrespondingAuthor = false);
            }

            mine.IsCorrespondingAuthor = value;
        });
    }

    // A person or an affiliation made in place, into the delta (A1b).
    internal bool AddPerson(AuthorRecord person) =>
        CanChange && _frame.Copy.EditLibrary(delta => delta.Authors.Add(person));

    internal bool AddAffiliation(AffiliationRecord affiliation) =>
        CanChange && _frame.Copy.EditLibrary(delta => delta.Affiliations.Add(affiliation));

    // Done: the affiliations written as the list holds them, then the editor
    // closes and the keyboard goes back to the row's Edit.
    internal void Finish(AuthorEditor editor)
    {
        if (!CanChange || editor.Row.Key is null)
        {
            return;
        }

        if (WriteAffiliations(editor))
        {
            CloseEditor();
            RequestFocus(editor.Row, AuthorFocus.Edit);
        }
    }

    // Cancel: every row's flag and the row as they were at opening, a row
    // added in this edit taken out, a pending row dropped.
    internal void CancelEditor(AuthorEditor editor)
    {
        if (!CanChange)
        {
            return;
        }

        AuthorRow row = editor.Row;
        if (row.Key is not AuthorKey key)
        {
            DropPending(raise: true);
            RequestFocus(null, AuthorFocus.AddAuthor);
            return;
        }

        IReadOnlyList<bool> flags = editor.FlagsAtOpen;
        ManuscriptAuthor? before = editor.RowAtOpen;
        if (before is not null && editor.KeyAtOpen is AuthorKey keyAtOpen && keyAtOpen != key)
        {
            Rekey(row, key, keyAtOpen);
        }

        CloseEditor();
        bool restored = _frame.Copy.Edit(working =>
        {
            List<ManuscriptAuthor> authors = Authors(working);
            int at = IndexOf(authors, key);
            if (before is null)
            {
                authors.RemoveAt(at);
            }
            else
            {
                authors[at] = Clone(before);
            }

            for (int index = 0; index < Math.Min(flags.Count, authors.Count); index++)
            {
                authors[index].IsCorrespondingAuthor = flags[index];
            }
        });
        if (restored)
        {
            RequestFocus(before is null ? null : row, before is null ? AuthorFocus.AddAuthor : AuthorFocus.Edit);
        }
    }

    // The ids of the people on the manuscript but the row's own.
    internal HashSet<Guid> PeopleOnTheManuscriptBut(AuthorRow row)
    {
        List<ManuscriptAuthor> authors = Authors(_frame.Copy.Working);
        int own = row.Key is AuthorKey key ? IndexOf(authors, key) : -1;
        return [.. authors.Where((author, index) => index != own).Select(author => author.AuthorId)];
    }

    internal void RequestFocus(AuthorRow? row, AuthorFocus part) => FocusRequested?.Invoke(this, new AuthorFocusRequest(row, part));

    // The authors of a manuscript, an empty list for none (today's page
    // makes the list when it is missing, EditManuscriptForm.vb:2687-2692).
    private static List<ManuscriptAuthor> Authors(Manuscript manuscript) => manuscript.Authors ?? [];

    // A row as it stands, for Cancel to put back: its own list of
    // affiliations, so a later edit of the row does not reach it.
    private static ManuscriptAuthor Clone(ManuscriptAuthor author) => new()
    {
        AuthorId = author.AuthorId,
        AffiliationIds = [.. author.AffiliationIds ?? []],
        IsCorrespondingAuthor = author.IsCorrespondingAuthor,
    };

    // Where the author with that key stands, or -1.
    private static int IndexOf(List<ManuscriptAuthor> authors, AuthorKey key)
    {
        int seen = 0;
        for (int index = 0; index < authors.Count; index++)
        {
            if (authors[index].AuthorId == key.AuthorId)
            {
                if (seen == key.Occurrence)
                {
                    return index;
                }

                seen++;
            }
        }

        return -1;
    }

    private void OpenEditorOn(AuthorRow row, ManuscriptAuthor? rowAtOpen)
    {
        IReadOnlyList<bool> flags = [.. Authors(_frame.Copy.Working).Select(author => author.IsCorrespondingAuthor)];
        Editor = new AuthorEditor(this, row, flags, rowAtOpen);
        row.Editor = Editor;
        OnPropertyChanged(nameof(Editor));
        NotifyCommands();
    }

    // Another row's editor is about to open, or a row moves: the editor open
    // closes as Done closes it, and a pending row with nothing chosen is
    // dropped. One with something chosen, or a form with typed text, is not
    // reached here (CanFinishOpenEditor).
    private void FinishOpenEditor()
    {
        if (Editor is not { } open)
        {
            return;
        }

        if (open.Row.Key is null)
        {
            DropPending(raise: true);
            return;
        }

        WriteAffiliations(open);
        CloseEditor();
    }

    private void CloseEditor()
    {
        if (Editor is not { } open)
        {
            return;
        }

        open.Row.Editor = null;
        Editor = null;
        OnPropertyChanged(nameof(Editor));
        NotePendingInput();
    }

    private void DropPending(bool raise)
    {
        if (_pending is null)
        {
            return;
        }

        if (Editor is { } open && ReferenceEquals(open.Row, _pending))
        {
            CloseEditor();
        }

        _pending = null;
        Refresh();
        if (raise)
        {
            PendingChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Rekey(AuthorRow row, AuthorKey from, AuthorKey to)
    {
        if (_rows.TryGetValue(from, out AuthorRow? filed) && ReferenceEquals(filed, row))
        {
            _rows.Remove(from);
        }

        _rows[to] = row;
        row.Key = to;
    }

    private bool CanAddAuthor() => CanChange && AddHint.Length == 0;

    private void NotifyCommands()
    {
        OnPropertyChanged(nameof(WhyOff));
        OnPropertyChanged(nameof(AddHint));
        AddAuthorCommand.NotifyCanExecuteChanged();
        foreach (AuthorRow row in Rows)
        {
            row.NotifyCommands();
        }

        Editor?.NotifyCommands();
    }

    private void OnFrameChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ManuscriptEditorViewModel.IsLoaded):
            case nameof(ManuscriptEditorViewModel.IsInputBlocked):
            case nameof(ManuscriptEditorViewModel.IsSaving):
                OnPropertyChanged(nameof(IsReadOnly));
                OnPropertyChanged(nameof(IsEditable));
                OnPropertyChanged(nameof(ReadOnlyLine));
                OnPropertyChanged(nameof(HasReadOnlyLine));
                NotifyCommands();
                break;

            case nameof(ManuscriptEditorViewModel.Problems):
                Editor?.RaiseProblem();
                break;
        }
    }

    // Save stopped on the pending row: this section is shown, and the
    // keyboard goes to its picker; on an unfinished form, to its first box.
    private void OnProblemFocusRequested(object? sender, FieldProblem problem)
    {
        if (problem.Field == FormField && Editor is { HasFormInput: true } editor)
        {
            _frame.ShowSection(Key);
            RequestFocus(editor.Row, editor.IsAddingPerson ? AuthorFocus.NewPerson : AuthorFocus.NewAffiliation);
        }
        else if (problem.Field == PersonField && _pending is not null)
        {
            _frame.ShowSection(Key);
            RequestFocus(_pending, AuthorFocus.Person);
        }
    }
}
