using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.ManuscriptPage.Overview.Shortlist;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview.TagsLinks;

// Where the view puts the keyboard when the card asks.
public enum LinksFocus
{
    // The card's three boxes.
    ManuscriptUrl,
    PreprintDoi,
    PreprintUrl,

    // Add Link, and a row's Edit.
    Add,
    Edit,

    // The open editor's label box, its address box, and its Done.
    EditorLabel,
    EditorUrl,
    EditorDone,
}

// A request for the keyboard: a part of a row (RowId), or of the card.
public sealed record LinksFocusRequest(Guid? RowId, LinksFocus Part);

// The Overview's Links card (#424, build 9, TAGSLINKS; target map 5c row 62
// and 5b row 63): what is left of 1.0.x's Journal, Preprint & Links window
// (ManuscriptLinksForm.vb) once its target journal part is the Manuscript
// card's Target journal row. The manuscript's own address with Open
// Manuscript URL; the preprint's DOI and address with Open Preprint, which
// opens the address or, with none, the DOI at doi.org; and the related web
// links, one row each in the list's words, with Open, Edit (or a
// double-click) and Delete, and Add Link under them. Add Link and Edit open
// the link editor in place (LinkEditor), under the list or under the row,
// where today's window was modal. 1.0.x's list has no Move Up or Move Down,
// and its Delete asks nothing; neither does this card.
//
// The window's Save & Close is gone: the three boxes wait for the page's
// Save, which runs the window's checks (LinkField); a link kept in the editor
// and a link deleted go into the frame's working copy through its edit door
// and wait for Save too; Discard drops all of it.
//
// One editor is open at a time, as today's window was modal: while the link
// editor is open, and while the Overview's revision deadline editor, the
// shortlist's editor or an editor of the Submissions or Readiness & Packets
// section is open, Add Link, Edit and Delete are off; while the link editor
// is open, the deadline's, the shortlist's and the Readiness & Packets
// section's are (OverviewSection.IsEditingLink). While the library cannot be written now
// (read-only, a save writes, library work runs) they are off and the line
// under the buttons says why (LibraryWrites, the section's WhyNoWrite). Open
// writes nothing and stays on.
//
// Nothing here looks a link's facts up online: no title or DOI is fetched for
// an address. Those lookups are #422's Stage panels (DOI & Crossref
// Metadata), which bring their own buttons.
public sealed partial class ManuscriptLinks : ObservableObject
{
    // Save stopped on the open editor's typed values, under this name.
    public const string EditorField = "Overview.Links.Editor";

    private readonly ManuscriptEditorViewModel _frame;
    private readonly OverviewSection _section;
    private readonly Dictionary<Guid, LinkRow> _rows = [];
    private LinkEditor? _editor;
    private string _linkMessage = string.Empty;
    private SubmissionsSection? _submissions;
    private JournalShortlist? _shortlist;
    private bool _listening;
    private int _token = -1;
    private bool _pendingSaid;

    internal ManuscriptLinks(ManuscriptEditorViewModel frame, OverviewSection section)
    {
        _frame = frame;
        _section = section;
        ManuscriptUrl = new LinkField(this, LinkFieldKind.ManuscriptUrl);
        PreprintDoi = new LinkField(this, LinkFieldKind.PreprintDoi);
        PreprintUrl = new LinkField(this, LinkFieldKind.PreprintUrl);
        Fields = [ManuscriptUrl, PreprintDoi, PreprintUrl];
        frame.PropertyChanged += OnFrameChanged;
        frame.ProblemFocusRequested += OnProblemFocusRequested;

        // The library became read-only or writable again.
        frame.CanSaveChanged += (_, _) => NotifyCommands();
        Refresh();
    }

    // Typed text began or ended, or the editor opened or closed.
    public event EventHandler? PendingChanged;

    // The view moves the keyboard as asked, once the rows are laid out.
    public event EventHandler<LinksFocusRequest>? FocusRequested;

    // The manuscript's own address (ManuscriptLinksForm.vb:296).
    public LinkField ManuscriptUrl { get; }

    // The preprint's DOI and address (:305-369).
    public LinkField PreprintDoi { get; }

    public LinkField PreprintUrl { get; }

    // The related links, in the manuscript's order.
    public SyncedCollection<LinkRow> Rows { get; } = [];

    public bool HasRows => Rows.Count > 0;

    // The editor open, if any; Add Link's shows under the list.
    public LinkEditor? Editor
    {
        get => _editor;
        private set
        {
            if (SetProperty(ref _editor, value))
            {
                OnPropertyChanged(nameof(NewEditor));
                OnPropertyChanged(nameof(IsAdding));
                OnPropertyChanged(nameof(IsEditing));
            }
        }
    }

    public LinkEditor? NewEditor => Editor is { IsNew: true } editor ? editor : null;

    public bool IsAdding => NewEditor is not null;

    public bool IsEditing => Editor is not null;

    // The boxes take no typing in a library that cannot be saved.
    public bool IsReadOnly => _frame.IsReadOnly;

    // The library may be written now: a record is loaded, the library can
    // be saved, no save writes and no library work runs.
    public bool CanWrite =>
        _frame.IsLoaded && !_frame.IsReadOnly && !_frame.IsInputBlocked && !_frame.IsSaving && !_frame.IsLibraryBusy;

    // Add Link, Edit and Delete may run: the library may be written and no
    // editor is open here or elsewhere on the page.
    public bool CanAct => CanWrite && Editor is null && !OtherEditorOpen;

    // Why they are off: the read-only line, or the saving line.
    public string WhyOff => CanWrite ? string.Empty : _section.WhyNoWrite is { Length: > 0 } line ? line : LibrarySaveReport.SavingText;

    public bool HasWhyOff => WhyOff.Length > 0;

    // Why Open Manuscript URL is off: today's messages (:782-794), here the
    // off button's reason, as the target journal's Open Homepage has them.
    public string ManuscriptUrlHint => HintFor(ManuscriptUrl.Text, TagsLinksTexts.NoManuscriptUrl);

    // Why Open Preprint is off (:819-858).
    public string PreprintHint => HintFor(PreprintAddress(), TagsLinksTexts.NoPreprintLink);

    // Under the buttons: an address the system would not open.
    public string LinkMessage
    {
        get => _linkMessage;
        private set
        {
            if (SetProperty(ref _linkMessage, value))
            {
                OnPropertyChanged(nameof(HasLinkMessage));
            }
        }
    }

    public bool HasLinkMessage => LinkMessage.Length > 0;

    private IReadOnlyList<LinkField> Fields { get; }

    // Another editor of the page is open: the Overview's revision deadline
    // editor or its shortlist's, one of the Submissions section's (its list
    // is off then), or one of the Readiness & Packets section's: a
    // requirement's notes, a packet's or a packet file's (PACKETS). The
    // Submissions section says when one of those opens or closes too.
    private bool OtherEditorOpen =>
        _section.IsEditingRevisionDeadline || _shortlist is { IsEditing: true } || _submissions is { IsListEnabled: false } || _frame.IsReadinessEditing;

    // After the copy's Changed, a load, a discard or a save: the boxes, and
    // the rows by id.
    internal void Refresh()
    {
        Listen();
        Manuscript working = _frame.Copy.Working;
        bool reset = _token != _frame.Copy.Token;
        _token = _frame.Copy.Token;
        foreach (LinkField field in Fields)
        {
            field.Show(field.Read(working), reset);
        }

        List<ManuscriptExternalLink> list = [.. (working.RelatedLinks ?? []).OfType<ManuscriptExternalLink>()];
        var wanted = new List<LinkRow>(list.Count);
        var kept = new HashSet<Guid>();
        foreach (ManuscriptExternalLink link in list)
        {
            if (!kept.Add(link.Id))
            {
                continue;
            }

            if (!_rows.TryGetValue(link.Id, out LinkRow? row))
            {
                row = new LinkRow(this, link.Id);
                _rows[link.Id] = row;
            }

            row.Show(link);
            wanted.Add(row);
        }

        foreach (Guid gone in _rows.Keys.Where(id => !kept.Contains(id)).ToList())
        {
            if (Editor is { LinkId: Guid editing } && editing == gone)
            {
                CloseEditor();
            }

            _rows.Remove(gone);
        }

        Rows.SyncInto(wanted, int.MaxValue);
        OnPropertyChanged(nameof(HasRows));
        NotifyCommands();
        SayPending();
    }

    internal bool HasPendingInput() => Fields.Any(field => field.IsPending) || Editor?.HasInput == true;

    // Save (step 3, inside the edit door): each box's typed text that passes
    // its check joins the record, and an editor with nothing changed closes.
    // A draft takes the same checked text and nothing of an open editor,
    // whose values are not kept until Done; nothing on the page changes.
    internal void ApplyPending(Manuscript target, PendingUse use)
    {
        foreach (LinkField field in Fields)
        {
            if (!field.IsPending || !field.TryRead(out string value, out _))
            {
                continue;
            }

            field.Write(target, value);
            if (use == PendingUse.Save)
            {
                field.Joined(value);
            }
        }

        if (use == PendingUse.Save)
        {
            if (Editor is { HasInput: false } editor)
            {
                CloseEditor();
                FocusAfter(editor);
            }

            FieldsChanged();
        }
    }

    // Save's step 5: a box whose text does not pass its check, in the
    // window's order, then an editor that holds typed values.
    internal void AddProblems(List<FieldProblem> found)
    {
        foreach (LinkField field in Fields)
        {
            if (field.IsPending && !field.TryRead(out _, out string message))
            {
                found.Add(new FieldProblem(field.Field, message));
            }
        }

        if (Editor is { HasInput: true })
        {
            found.Add(new FieldProblem(EditorField, TagsLinksTexts.EditorUnfinished));
        }
    }

    // A new record, a discard, a save, or a No on leaving: what was typed in
    // the boxes goes, and the editor closes.
    internal void Clear()
    {
        foreach (LinkField field in Fields)
        {
            field.Reset();
        }

        CloseEditor();
        LinkMessage = string.Empty;
        FieldsChanged();
    }

    // A box's text changed: its Open button and the pending state follow.
    internal void FieldTyped()
    {
        LinkMessage = string.Empty;
        FieldsChanged();
    }

    // The trimmed address through the page's window (IPageInteractions); the
    // line under the buttons says when it did not open.
    internal async Task OpenAsync(string? address)
    {
        LinkMessage = string.Empty;
        if (address is null || !UrlSafetyService.IsSafeHttpUrl(address))
        {
            LinkMessage = OverviewSection.UnsafeLink;
            return;
        }

        if (!await _frame.PageInteractions.OpenLinkAsync(new Uri(address.Trim(), UriKind.Absolute)))
        {
            LinkMessage = OverviewSection.CouldNotOpenLink;
        }
    }

    // Edit on a row: the editor opens under it with the link's values.
    internal void OpenEditor(LinkRow row)
    {
        if (CanAct)
        {
            OpenEditorFor(row.Id);
        }
    }

    // Done (AddLink and EditLink, :907-992): after the editor's checks, a new
    // link joins at the end and an edited one keeps its place and its id.
    internal void Commit(LinkEditor editor)
    {
        if (!CanWrite || !ReferenceEquals(editor, Editor))
        {
            return;
        }

        if (!editor.TryRead(out string label, out string url, out string notes, out LinksFocus failed))
        {
            RequestFocus(editor.LinkId, failed);
            return;
        }

        Guid? kept = null;
        bool done = _frame.Copy.Edit(working =>
        {
            working.RelatedLinks ??= [];
            ManuscriptExternalLink? link;
            if (editor.LinkId is Guid id)
            {
                link = working.RelatedLinks.FirstOrDefault(item => item is not null && item.Id == id);
                if (link is null)
                {
                    return;
                }
            }
            else
            {
                link = new ManuscriptExternalLink();
                working.RelatedLinks.Add(link);
            }

            link.Label = label;
            link.Url = url;
            link.Notes = notes;
            kept = link.Id;
        });
        if (done)
        {
            CloseEditor();
            RequestFocus(kept, kept is null ? LinksFocus.Add : LinksFocus.Edit);
        }
    }

    // Cancel, and Esc in the editor: nothing is kept.
    internal void CancelEditor(LinkEditor editor)
    {
        if (!ReferenceEquals(editor, Editor))
        {
            return;
        }

        CloseEditor();
        FocusAfter(editor);
    }

    // Delete: the link goes at once; the keyboard goes to the next row's
    // Edit, or the last row's, or to Add Link when none is left.
    internal void Delete(LinkRow row)
    {
        if (!CanAct)
        {
            return;
        }

        Guid id = row.Id;
        int at = Rows.IndexOf(row);
        if (!_frame.Copy.Edit(working => working.RelatedLinks?.RemoveAll(item => item is not null && item.Id == id)))
        {
            return;
        }

        RequestFocus(Rows.Count == 0 ? null : Rows[Math.Clamp(at, 0, Rows.Count - 1)].Id, Rows.Count == 0 ? LinksFocus.Add : LinksFocus.Edit);
    }

    private static string HintFor(string address, string none) =>
        string.IsNullOrWhiteSpace(address) ? none
        : !UrlSafetyService.IsSafeHttpUrl(address) ? OverviewSection.UnsafeLink
        : string.Empty;

    // Open Manuscript URL (:777-816): the box's text.
    [RelayCommand(CanExecute = nameof(CanOpenManuscriptUrl))]
    private Task OpenManuscriptUrl() => OpenAsync(ManuscriptUrl.Text);

    private bool CanOpenManuscriptUrl() => ManuscriptUrlHint.Length == 0;

    // Open Preprint (:819-858).
    [RelayCommand(CanExecute = nameof(CanOpenPreprint))]
    private Task OpenPreprint() => OpenAsync(PreprintAddress());

    private bool CanOpenPreprint() => PreprintHint.Length == 0;

    // Add Link: the editor opens under the list, empty.
    [RelayCommand(CanExecute = nameof(CanAct))]
    private void Add()
    {
        if (CanAct)
        {
            OpenEditorFor(null);
        }
    }

    // The preprint's address, else its DOI at doi.org when the DOI is one
    // (:826-840); empty when there is neither.
    private string PreprintAddress()
    {
        string url = PreprintUrl.Text.Trim();
        if (url.Length > 0)
        {
            return url;
        }

        string doi = DoiNormalizer.Normalize(PreprintDoi.Text) ?? string.Empty;
        return DoiNormalizer.IsValid(doi) ? TagsLinksTexts.DoiResolver + doi : string.Empty;
    }

    private void OpenEditorFor(Guid? id)
    {
        ManuscriptExternalLink? link = id is Guid wanted
            ? (_frame.Copy.Working.RelatedLinks ?? []).FirstOrDefault(item => item is not null && item.Id == wanted)
            : null;
        if (id is not null && link is null)
        {
            return;
        }

        var editor = new LinkEditor(this, link);
        editor.InputStateChanged += (_, _) =>
        {
            // Raised though a link of the card is pending too: Save keeps that one, not this.
            _pendingSaid = HasPendingInput();
            PendingChanged?.Invoke(this, EventArgs.Empty);
        };
        Editor = editor;
        if (link is not null && _rows.TryGetValue(link.Id, out LinkRow? row))
        {
            row.Editor = editor;
        }

        NotifyCommands();
        PendingChanged?.Invoke(this, EventArgs.Empty);
        RequestFocus(id, LinksFocus.EditorLabel);
    }

    private void CloseEditor()
    {
        if (Editor is not { } editor)
        {
            return;
        }

        if (editor.LinkId is Guid id && _rows.TryGetValue(id, out LinkRow? row))
        {
            row.Editor = null;
        }

        Editor = null;
        NotifyCommands();
        _pendingSaid = HasPendingInput();
        PendingChanged?.Invoke(this, EventArgs.Empty);
    }

    // The keyboard back where the editor was opened from.
    private void FocusAfter(LinkEditor editor) =>
        RequestFocus(editor.LinkId, editor.LinkId is null ? LinksFocus.Add : LinksFocus.Edit);

    private void RequestFocus(Guid? rowId, LinksFocus part) => FocusRequested?.Invoke(this, new LinksFocusRequest(rowId, part));

    private void FieldsChanged()
    {
        OnPropertyChanged(nameof(ManuscriptUrlHint));
        OnPropertyChanged(nameof(PreprintHint));
        OpenManuscriptUrlCommand.NotifyCanExecuteChanged();
        OpenPreprintCommand.NotifyCanExecuteChanged();
        SayPending();
    }

    private void SayPending()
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
        OnPropertyChanged(nameof(IsReadOnly));
        OnPropertyChanged(nameof(CanWrite));
        OnPropertyChanged(nameof(CanAct));
        OnPropertyChanged(nameof(WhyOff));
        OnPropertyChanged(nameof(HasWhyOff));
        OnPropertyChanged(nameof(ManuscriptUrlHint));
        OnPropertyChanged(nameof(PreprintHint));
        AddCommand.NotifyCanExecuteChanged();
        OpenManuscriptUrlCommand.NotifyCanExecuteChanged();
        OpenPreprintCommand.NotifyCanExecuteChanged();
        foreach (LinkRow row in Rows)
        {
            row.NotifyCommands();
        }

        Editor?.NotifyCommands();
    }

    // The other editors of the page, heard once the frame's sections exist.
    private void Listen()
    {
        if (_listening || _frame.Sections is null)
        {
            return;
        }

        _listening = true;
        _section.RevisionDeadline.PropertyChanged += OnOtherEditorChanged;
        _shortlist = _section.Shortlist;
        _shortlist.PropertyChanged += OnOtherEditorChanged;
        _submissions = _frame.Sections.OfType<SubmissionsSection>().FirstOrDefault();
        if (_submissions is not null)
        {
            _submissions.PropertyChanged += OnOtherEditorChanged;
        }
    }

    private void OnOtherEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        // The deadline editor's and the shortlist's IsEditing, the section's IsListEnabled.
        if (e.PropertyName is nameof(SubmissionsSection.IsListEnabled) or nameof(IsEditing))
        {
            NotifyCommands();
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

            case nameof(ManuscriptEditorViewModel.Problems):
                foreach (LinkField field in Fields)
                {
                    field.Problem = _frame.Problems.FirstOrDefault(problem => problem.Field == field.Field)?.Message ?? string.Empty;
                }

                Editor?.ShowUnfinished();
                break;
        }
    }

    // Save stopped on a box or on the editor's typed values: the Overview is
    // shown, and the keyboard goes to that box, or to the editor's Done with
    // its line under it.
    private void OnProblemFocusRequested(object? sender, FieldProblem problem)
    {
        if (problem.Field == EditorField && Editor is { } editor)
        {
            _frame.ShowSection(OverviewSection.SectionKey);
            editor.ShowUnfinished();
            RequestFocus(editor.LinkId, LinksFocus.EditorDone);
            return;
        }

        LinkField? stopped = Fields.FirstOrDefault(field => field.Field == problem.Field);
        if (stopped is not null)
        {
            _frame.ShowSection(OverviewSection.SectionKey);
            RequestFocus(null, stopped.Kind switch
            {
                LinkFieldKind.ManuscriptUrl => LinksFocus.ManuscriptUrl,
                LinkFieldKind.PreprintDoi => LinksFocus.PreprintDoi,
                _ => LinksFocus.PreprintUrl,
            });
        }
    }
}
