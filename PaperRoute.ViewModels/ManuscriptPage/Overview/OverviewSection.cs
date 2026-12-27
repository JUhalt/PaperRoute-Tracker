using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using PaperRoute.ViewModels.Board;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview;

// One stage in the stage list: its name as the Board writes it.
public sealed record StageChoice(PaperStage Stage, string Name)
{
    public override string ToString() => Name;
}

// The Overview section (build 9's design, 2.2; V1a): the Manuscript card's
// Title and Current stage (EditManuscriptForm.vb:1167-1220), over the
// frame's working copy. The title is typed text (TypedText, the #358
// outcome: what is typed is the working copy's title, trimmed for the
// unsaved check); a stage chosen is held until Save (D3), and what a held
// stage needs first shows under the list (the frame's StageMessage). The
// title's problem is the frame's (Save step 5), shown under the box.
//
// The section has no pending input of its own: every keystroke reaches the
// working copy. The other cards come with their own builds (O1 to O4; see
// the anchors in OverviewView.axaml).
public sealed partial class OverviewSection : ObservableObject, IManuscriptSection
{
    public const string SectionKey = "Overview";

    private readonly ManuscriptEditorViewModel _frame;

    public OverviewSection(ManuscriptEditorViewModel frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        _frame = frame;
        TitleText = new TypedText(frame.Copy, TypedField.Title);
        frame.Copy.Changed += OnCopyChanged;
        frame.PropertyChanged += OnFrameChanged;
    }

    // Raised by a card's part (RaisePendingChanged) when its pending input
    // begins or ends; the Manuscript card itself has none.
    public event EventHandler? PendingChanged;

    public string Key => SectionKey;

    public string Title => SectionKey;

    // The Title box's text.
    public TypedText TitleText { get; }

    // Every stage, in the enum's order, as today's list (EditManuscriptForm.vb:1204-1208).
    public IReadOnlyList<StageChoice> Stages { get; } =
        [.. Enum.GetValues<PaperStage>().Select(stage => new StageChoice(stage, BoardRules.FormatStage(stage)))];

    // The stage held for Save, else the working copy's. Choosing one holds
    // it (WorkingCopy.HoldStage); a choice refused while a save writes is
    // put back.
    public StageChoice? SelectedStage
    {
        get
        {
            PaperStage stage = _frame.Copy.HeldStage ?? _frame.Copy.Working.CurrentStage;
            return Stages.FirstOrDefault(choice => choice.Stage == stage);
        }

        set
        {
            if (value is null || value == SelectedStage)
            {
                return;
            }

            if (!_frame.Copy.HoldStage(value.Stage))
            {
                OnPropertyChanged();
            }
        }
    }

    // Under the stage list: what a held stage needs first (D3).
    public string StageMessage => _frame.StageMessage;

    public bool HasStageMessage => StageMessage.Length > 0;

    // Under the Title box: why Save stopped on it.
    public string TitleProblem => _frame.Problems.FirstOrDefault(problem => problem.Field == ManuscriptEditorViewModel.TitleField)?.Message ?? string.Empty;

    public bool HasTitleProblem => TitleProblem.Length > 0;

    // The fields of a library that cannot be saved are read-only.
    public bool IsReadOnly => _frame.IsReadOnly;

    public bool IsEditable => !IsReadOnly;

    // The other cards come in parts of this class, each in its build's own
    // file (Overview/TargetJournal*, FileDrawer*, JournalNotes*; NEWMS's
    // NewManuscript/), never in the lines above: each part implements only
    // its own partial methods below, and a method no part implements is left
    // out. A part's fields read the frame's working copy and change it only
    // through its edit door (frame.Copy.Edit, EditLibrary).
    //
    // == Target journal, revision deadline, File Drawer and journal notes cards (#424, build 9, OVERVIEW) ==
    partial void RefreshOverviewCards();

    partial void FrameChangedForOverviewCards(string? property);

    partial void HasPendingInOverviewCards(ref bool pending);

    partial void ApplyPendingOfOverviewCards(Manuscript target, PendingUse use);

    partial void ClearPendingOfOverviewCards();

    partial void ProblemsOfOverviewCards(List<FieldProblem> found);

    // == New manuscript: the starting stage, Idea or Draft only, and the first deadline (#425, build 10, NEWMS) ==
    partial void RefreshNewManuscript();

    partial void FrameChangedForNewManuscript(string? property);

    partial void HasPendingInNewManuscript(ref bool pending);

    partial void ApplyPendingOfNewManuscript(Manuscript target, PendingUse use);

    partial void ClearPendingOfNewManuscript();

    partial void ProblemsOfNewManuscript(List<FieldProblem> found);

    // == Revision deadline: Set / Edit... and the decision editor in place (#427, build 12, DECISIONS) ==
    partial void RefreshRevisionDeadlineEditing();

    partial void HasPendingInRevisionDeadline(ref bool pending);

    partial void ApplyPendingOfRevisionDeadline(PendingUse use);

    partial void ClearPendingOfRevisionDeadline();

    partial void ProblemsOfRevisionDeadline(List<FieldProblem> found);

    // == New manuscript: the open Paste a Title Page panel's text is pending input (#425, build 10, TITLEPAGE) ==
    partial void HasPendingInTitlePage(ref bool pending);

    partial void ApplyPendingOfTitlePage(PendingUse use);

    partial void ClearPendingOfTitlePage();

    partial void ProblemsOfTitlePage(List<FieldProblem> found);

    // == Journal shortlist card: the shortlist, its offer and the candidate editor in place (#424, build 9, SHORTLIST) ==
    partial void RefreshShortlist();

    partial void HasPendingInShortlist(ref bool pending);

    partial void ApplyPendingOfShortlist(PendingUse use);

    partial void ClearPendingOfShortlist();

    partial void ProblemsOfShortlist(List<FieldProblem> found);

    // == Type and tags card and Links card: the type, the tags, the manuscript and preprint links and the related links edited in place (#424, build 9, TAGSLINKS) ==
    partial void RefreshTagsLinks();

    partial void HasPendingInTagsLinks(ref bool pending);

    partial void ApplyPendingOfTagsLinks(Manuscript target, PendingUse use);

    partial void ClearPendingOfTagsLinks();

    partial void ProblemsOfTagsLinks(List<FieldProblem> found);

    // The working copy itself is the frame's; the section reads it. A new
    // record, a discard or a save closes the deadline's editor.
    public void Attach(WorkingCopy copy)
    {
        ClearPendingOfRevisionDeadline();
        ClearPendingOfShortlist();
        ClearPendingOfTagsLinks();
        Refresh();
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(SelectedStage));
        RefreshOverviewCards();
        RefreshNewManuscript();
        RefreshRevisionDeadlineEditing();
        RefreshShortlist();
        RefreshTagsLinks();
    }

    public bool HasPendingInput()
    {
        bool pending = false;
        HasPendingInOverviewCards(ref pending);
        HasPendingInNewManuscript(ref pending);
        HasPendingInRevisionDeadline(ref pending);
        HasPendingInTitlePage(ref pending);
        HasPendingInShortlist(ref pending);
        HasPendingInTagsLinks(ref pending);
        return pending;
    }

    // The editors and forms Save stops at; a typed tag and the card's own links join it.
    public bool HasUnkeptInput() =>
        _chooser?.HasFormInput == true
        || _revisionDeadline?.HasPendingInput() == true
        || _titlePage?.HasInput == true
        || _shortlist?.HasPendingInput() == true
        || _links?.Editor?.HasInput == true;

    public void ApplyPending(Manuscript target, PendingUse use)
    {
        ApplyPendingOfOverviewCards(target, use);
        ApplyPendingOfNewManuscript(target, use);
        ApplyPendingOfRevisionDeadline(use);
        ApplyPendingOfTitlePage(use);
        ApplyPendingOfShortlist(use);
        ApplyPendingOfTagsLinks(target, use);
    }

    public void ClearPending()
    {
        ClearPendingOfOverviewCards();
        ClearPendingOfNewManuscript();
        ClearPendingOfRevisionDeadline();
        ClearPendingOfTitlePage();
        ClearPendingOfShortlist();
        ClearPendingOfTagsLinks();
    }

    public IReadOnlyList<FieldProblem> Problems()
    {
        List<FieldProblem> found = [];
        ProblemsOfOverviewCards(found);
        ProblemsOfNewManuscript(found);
        ProblemsOfRevisionDeadline(found);
        ProblemsOfTitlePage(found);
        ProblemsOfShortlist(found);
        ProblemsOfTagsLinks(found);
        return found;
    }

    // For a card's part: its pending input began or ended.
    private void RaisePendingChanged() => PendingChanged?.Invoke(this, EventArgs.Empty);

    private void OnCopyChanged(object? sender, EventArgs e) => Refresh();

    private void OnFrameChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ManuscriptEditorViewModel.StageMessage):
                OnPropertyChanged(nameof(StageMessage));
                OnPropertyChanged(nameof(HasStageMessage));
                break;

            case nameof(ManuscriptEditorViewModel.Problems):
                OnPropertyChanged(nameof(TitleProblem));
                OnPropertyChanged(nameof(HasTitleProblem));
                break;

            case nameof(ManuscriptEditorViewModel.IsLoaded):
                OnPropertyChanged(nameof(IsReadOnly));
                OnPropertyChanged(nameof(IsEditable));
                break;
        }

        FrameChangedForOverviewCards(e.PropertyName);
        FrameChangedForNewManuscript(e.PropertyName);
    }
}
