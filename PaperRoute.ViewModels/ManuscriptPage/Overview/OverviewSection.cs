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

    public event EventHandler? PendingChanged
    {
        add { }
        remove { }
    }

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

    // The working copy itself is the frame's; the section reads it.
    public void Attach(WorkingCopy copy) => Refresh();

    public void Refresh() => OnPropertyChanged(nameof(SelectedStage));

    public bool HasPendingInput() => false;

    public void ApplyPending(Manuscript target, PendingUse use)
    {
    }

    public void ClearPending()
    {
    }

    public IReadOnlyList<FieldProblem> Problems() => [];

    private void OnCopyChanged(object? sender, EventArgs e) => OnPropertyChanged(nameof(SelectedStage));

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
    }
}
