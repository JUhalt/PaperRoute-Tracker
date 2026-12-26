using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.Journals;

// Read Author Instructions... (#422, build 7, ASSISTBASE; target map row 78):
// 1.0.x's button of the Edit Journal window's checklist
// (JournalEditForm.vb:496-511, 860-925), after Add Requirement, as the page's
// one Stage panel. As in 1.0.x it shows only while the AI assistant is turned
// on and set up, for a journal being added too, and what is accepted joins
// the checklist and waits for the journal's Save.
//
// New: the button is off, with the reason under it, while the assistant is
// blocked, the library cannot be saved, or a requirement's row is open. Other
// than Look Up Facts it may be opened over changes not saved, as 1.0.x did.
public sealed partial class JournalsViewModel
{
    public const string ReadInstructionsText = "Read Author Instructions...";
    public const string ReadInstructionsToolTip = "Paste part of the journal's instructions for authors, and the AI assistant proposes requirements. You check them before any is added.";
    public const string CloseTheRowFirst = "Keep or cancel the open requirement first.";
    public const string CloseThePanelFirst = "Your changes to this journal are not saved. Close Read Author Instructions, then save the journal, or cancel its changes, before you leave Journals.";

    // The button's name for the view, which gives the keyboard back to it.
    public const string ReadInstructionsId = "ReadAuthorInstructions";

    // How many requirements the checklist had when the panel opened.
    private int? _hadRequirements;

    // Who answers, the core's provider unless a test gives another.
    public Func<IAssistantProvider?>? AssistantSource { get; set; }

    public bool IsReadInstructionsShown => IsDetailOpen && Stage.Online.CurrentAssistant is not null;

    // Why the button is off; empty when it may be pressed.
    public string WhyNoReadInstructions =>
        WhyNotLine is { Length: > 0 } line ? line
        : Editor.Requirements.Open is not null ? CloseTheRowFirst
        : Stage.Online.CurrentAssistant is { } assistant ? Stage.Online.BlockReason(assistant.ServiceId) ?? string.Empty
        : string.Empty;

    public string ReadInstructionsHelp => WhyNoReadInstructions is { Length: > 0 } why ? why : ReadInstructionsToolTip;

    // Under the button, unless the page's own line already says it.
    public string ReadInstructionsLine => !IsReadInstructionsShown || WhyNotLine.Length > 0 ? string.Empty : WhyNoReadInstructions;

    public bool HasReadInstructionsLine => ReadInstructionsLine.Length > 0;

    // The first requirement the panel closed now has added, for the view's
    // keyboard; null when it added none.
    public RequirementRow? FirstAdded => _hadRequirements is { } had && Editor.Requirements.Rows.Count > had ? Editor.Requirements.Rows[had] : null;


    [RelayCommand(CanExecute = nameof(CanReadInstructions))]
    private void ReadInstructions()
    {
        if (!CanReadInstructions())
        {
            return;
        }

        WithdrawUnsaved();
        _hadRequirements = Editor.Requirements.Rows.Count;
        var adapter = new AuthorInstructionsStage(
            Stage.Online,
            new ChecklistDoor(Editor.Requirements),
            new AuthorInstructionsInput(Editor.Name, Editor.AuthorInstructionsUrl, LaunchAsync),
            AssistantSource);
        if (Stage.Open(adapter, ReadInstructionsId) && Stage.Panel is { } panel)
        {
            adapter.Attach(panel);
            panel.Closed += (_, _) => WithdrawUnsaved();
        }
    }

    private bool CanReadInstructions() => IsReadInstructionsShown && MayChange && !Stage.IsOpen && WhyNoReadInstructions.Length == 0;

    // The leave guard while the panel is open over changes not saved: the
    // journal's Save waits for the panel, so no Save is offered.
    private void ShowCloseThePanelFirst()
    {
        _services.Interactions.Show(new StandingNotice(UnsavedNoticeKey, CloseThePanelFirst, NoticeKind.Warning, []));
        _unsavedShown = true;
    }

    private void ReadReadInstructions()
    {
        foreach (string name in (string[])[nameof(IsReadInstructionsShown), nameof(WhyNoReadInstructions), nameof(ReadInstructionsHelp), nameof(ReadInstructionsLine), nameof(HasReadInstructionsLine)])
        {
            OnPropertyChanged(name);
        }

        ReadInstructionsCommand.NotifyCanExecuteChanged();
    }
}
