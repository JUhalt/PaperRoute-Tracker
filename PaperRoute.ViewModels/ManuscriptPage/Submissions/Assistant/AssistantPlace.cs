using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions.Assistant;

// The place of one assistant panel of the Submissions section (#422, build 7,
// ASSISTLETTERS): Read Decision Letter in Editorial History, Add from
// Letter in Reviewer Responses, and Suggest a Starting Point in the reviewer
// comment editor. It holds the panel's slot, says whether the assistant is
// turned on and why it cannot answer now, and passes on where the keyboard
// goes. Its owner decides when it opens, and hears of every change.
//
// As the Overview's lookups (OverviewLookups), an open panel is no unsaved
// work: the bar, Save, Discard, a crash draft and leaving the page take no
// notice of it, and it stays as it was. A frame with no shell has no slot,
// and so no assistant.
public sealed class AssistantPlace : ObservableObject
{
    private readonly Action _changed;

    // opener is the automation name of the button that opens the panel.
    internal AssistantPlace(ManuscriptEditorViewModel frame, string opener, Action changed)
    {
        Opener = opener;
        _changed = changed;
        if (frame.LookupServices is not { } services)
        {
            return;
        }

        Slot = new StageSlot(services, ManuscriptEditorViewModel.PageTitle);
        Slot.PropertyChanged += OnSlotChanged;
        Slot.Online.Changed += OnOnlineChanged;
        if (frame.IsPageShown)
        {
            Slot.Shown();
        }
    }

    // The view puts the keyboard into the open panel.
    public event EventHandler? PanelFocusRequested;

    public string Opener { get; }

    public StageSlot? Slot { get; }

    public StageViewModel? Panel => Slot?.Panel;

    public bool IsOpen => Panel is not null;

    // A panel that closes gives the keyboard back to its button; not one
    // whose result took it, nor one that went with its submission or editor.
    public bool GivesTheKeyboardBack { get; internal set; } = true;

    // Who answers, the core's provider unless a test gives another.
    public Func<IAssistantProvider?>? Source { get; set; }

    // The gate, the app's unless a test gives its own.
    public IOnlineServices? Online
    {
        get => Slot?.Online;
        set
        {
            if (Slot is null || value is null)
            {
                return;
            }

            Slot.Online.Changed -= OnOnlineChanged;
            Slot.Online = value;
            value.Changed += OnOnlineChanged;
            _changed();
        }
    }

    // The assistant is on and set up. Until a person turns it on nothing of
    // it shows (AssistantRunner.IsTurnedOn).
    public bool IsTurnedOn => Online?.CurrentAssistant is not null;

    // Why the assistant cannot be asked now, as the gate says it; else empty.
    public string WhyBlocked => Online is { CurrentAssistant: { } assistant } gate ? gate.BlockReason(assistant.ServiceId) ?? string.Empty : string.Empty;

    internal StageViewModel? Open(IStageAdapter adapter)
    {
        GivesTheKeyboardBack = true;
        return Slot is { } slot && slot.Open(adapter, Opener) ? slot.Panel : null;
    }

    internal void FocusThePanel()
    {
        if (IsOpen)
        {
            PanelFocusRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    // What the panel was opened for is gone: it goes too, unsaid.
    internal void Abandon()
    {
        if (IsOpen)
        {
            GivesTheKeyboardBack = false;
            Slot?.Abandon();
        }
    }

    // The page was shown or hidden: a run goes on while the page is away,
    // and the window says when it has ended.
    internal void PageShown() => Slot?.Shown();

    internal void PageHidden() => Slot?.Hidden();

    private void OnSlotChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StageSlot.Panel))
        {
            OnPropertyChanged(nameof(Panel));
            OnPropertyChanged(nameof(IsOpen));
            _changed();
        }
    }

    private void OnOnlineChanged(object? sender, EventArgs e) => _changed();
}
