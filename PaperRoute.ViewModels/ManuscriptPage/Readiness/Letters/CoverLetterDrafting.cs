using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.ManuscriptPage.Overview.Shortlist;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.ViewModels.ManuscriptPage.Readiness.Letters;

// Draft Cover Letter... on the Readiness & Packets tab's first card (#422,
// build 7, ASSISTCOVER; target map row 89): 1.0.x's button
// (EditManuscriptForm.Readiness.vb:62-85, 184-240) as a Stage panel under
// it. As in 1.0.x it shows only while the AI assistant is turned on and set
// up, and the panel starts from the page's values as they are now, typed and
// not saved ones too. It only reads them: it stays on beside an open editor
// and in a library that cannot be saved.
//
// Another manuscript shown, or none, abandons the panel unsaid. A letter the
// person has changed and neither copied nor saved is typed text of the page,
// as the reviewer responses' export is (ResponseExport): the page's Save
// stops on it and leaving asks, because either could drop it; 1.0.x's window
// was modal, so neither could happen there. Close drops it, as in 1.0.x.
public sealed partial class CoverLetterDrafting : ObservableObject
{
    public const string OpenText = "Draft Cover Letter...";

    // The button's name for the view, which gives the keyboard back to it.
    public const string Opener = "Manuscript.Readiness.DraftCoverLetter";

    // Save stops on a changed letter (IManuscriptSection.Problems).
    public const string LetterField = "Letter.Cover";

    private readonly ManuscriptEditorViewModel _frame;
    private StageViewModel? _panel;
    private CoverLetterDraft? _letter;
    private Guid _openedFor;
    private bool _unkeptSaid;

    internal CoverLetterDrafting(ManuscriptEditorViewModel frame)
    {
        _frame = frame;
        if (frame.LookupServices is { } services)
        {
            Slot = new StageSlot(services, ManuscriptEditorViewModel.PageTitle);
            Slot.PropertyChanged += OnSlotChanged;
            Slot.Online.Changed += OnOnlineChanged;
            if (frame.IsPageShown)
            {
                Slot.Shown();
            }
        }

        frame.PropertyChanged += OnFrameChanged;
        frame.Copy.Changed += (_, _) => FollowTheCopy();
    }

    // The view puts the keyboard into the open panel.
    public event EventHandler? PanelFocusRequested;

    // HasUnkeptLetter began or ended.
    public event EventHandler? UnkeptChanged;

    // A panel that closes gives the keyboard back to the button; not one that
    // went because the page shows something else.
    public bool GivesTheKeyboardBack { get; private set; } = true;

    // The panel's place; null for a frame with no shell, which has no assistant.
    public StageSlot? Slot { get; }

    // Who answers, the core's provider unless a test gives another.
    public Func<IAssistantProvider?>? AssistantSource { get; set; }

    // The gate, the app's own unless a test gives another.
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
            Notify();
        }
    }

    public StageViewModel? Panel => Slot?.Panel;

    public bool IsOpen => Panel is not null;

    // The button shows while the assistant is on, and while its panel is open.
    public bool IsShown => _frame.IsLoaded && (IsOpen || Slot?.Online.CurrentAssistant is not null);

    // Why the button is off, under it; empty while it may be pressed. An open
    // panel says it itself.
    public string WhyOff =>
        !IsOpen && Slot?.Online is { CurrentAssistant: { } assistant } online ? online.BlockReason(assistant.ServiceId) ?? string.Empty : string.Empty;

    public bool HasWhyOff => IsShown && WhyOff.Length > 0;

    // A letter changed since it was drafted, copied or saved.
    public bool HasUnkeptLetter => _letter is { HasUnkeptChanges: true };

    // The page was shown or hidden (the frame tells): a run goes on while
    // the page is away, and the window says when it has ended.
    internal void PageShown() => Slot?.Shown();

    internal void PageHidden() => Slot?.Hidden();

    // The page's Save stopped on the letter.
    internal void ShowUnkept()
    {
        if (HasUnkeptLetter)
        {
            _letter!.SayNotKept();
        }
    }

    internal void RequestFocus() => PanelFocusRequested?.Invoke(this, EventArgs.Empty);

    // Discard, or No on leaving: a changed letter goes with the page's other
    // typed text; a panel with none of its own stays.
    internal void DropUnkept()
    {
        if (HasUnkeptLetter)
        {
            Abandon();
        }
    }

    // While its panel is open the button puts the keyboard into it.
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private void Open()
    {
        if (IsOpen)
        {
            RequestFocus();
            return;
        }

        if (!CanOpen() || Slot is null)
        {
            return;
        }

        var adapter = new CoverLetterStage(
            Slot.Online,
            new CoverLetterInput(PageValues(), JournalFacts),
            text => _frame.CopyText?.Invoke(text) ?? Task.FromResult(false),
            name => _frame.Dialogs.ChooseCoverLetterFileAsync(name),
            AssistantSource);
        if (Slot.Open(adapter, Opener) && Slot.Panel is { } panel)
        {
            adapter.Attach(panel);
            _openedFor = _frame.Copy.Working.Id;
        }
    }

    private bool CanOpen() => IsShown && WhyOff.Length == 0;

    // The page's values as they are now (OpenCoverLetter, :184-216).
    private CoverLetterPage PageValues()
    {
        Manuscript working = _frame.Copy.Working;
        return new(
            working.Title ?? string.Empty,
            working.TargetJournal ?? string.Empty,
            working.WorkType == WorkType.Unspecified ? string.Empty : WorkTypeService.DisplayName(working.WorkType),
            [.. working.Metadata?.Keywords ?? []],
            working.Metadata?.AbstractText ?? string.Empty);
    }

    // One line of facts for a journal of the Journal Library: the
    // manuscript's linked journal while the name typed is still its own, else
    // the first of that name (CoverLetterJournalFacts, :219-240).
    private string JournalFacts(string journalName)
    {
        if (ShortlistTexts.NameKey(journalName).Length == 0)
        {
            return string.Empty;
        }

        List<JournalRecord> named = [.. (_frame.Copy.Library.Journals ?? []).Where(journal => journal is not null && ShortlistTexts.SameJournal(journal.Name, journalName))];
        JournalRecord? record = named.FirstOrDefault(journal => journal.Id == _frame.Copy.Working.TargetJournalId) ?? named.FirstOrDefault();
        return record is null ? string.Empty : JournalFactsService.OneLine(record);
    }

    private void Abandon()
    {
        GivesTheKeyboardBack = false;
        Slot?.Abandon();
        GivesTheKeyboardBack = true;
    }

    // Another manuscript, or none: the panel was opened for the one before.
    private void FollowTheCopy()
    {
        if (IsOpen && (!_frame.IsLoaded || _frame.Copy.Working.Id != _openedFor))
        {
            Abandon();
        }
    }

    private void OnSlotChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(StageSlot.Panel))
        {
            return;
        }

        if (_panel is not null)
        {
            _panel.PropertyChanged -= OnPanelChanged;
        }

        _panel = Slot?.Panel;
        if (_panel is not null)
        {
            _panel.PropertyChanged += OnPanelChanged;
        }

        FollowTheLetter();
        Notify();
    }

    private void OnPanelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StageViewModel.Review))
        {
            FollowTheLetter();
        }
    }

    // The letter of the review shown, if any.
    private void FollowTheLetter()
    {
        var letter = _panel?.Review?.ExtraPart as CoverLetterDraft;
        if (!ReferenceEquals(letter, _letter))
        {
            if (_letter is not null)
            {
                _letter.PropertyChanged -= OnLetterChanged;
            }

            _letter = letter;
            if (letter is not null)
            {
                letter.PropertyChanged += OnLetterChanged;
            }
        }

        SayUnkept();
    }

    private void OnLetterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CoverLetterDraft.HasUnkeptChanges))
        {
            SayUnkept();
        }
    }

    private void SayUnkept()
    {
        if (HasUnkeptLetter != _unkeptSaid)
        {
            _unkeptSaid = HasUnkeptLetter;
            OnPropertyChanged(nameof(HasUnkeptLetter));
            UnkeptChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnFrameChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ManuscriptEditorViewModel.IsLoaded))
        {
            FollowTheCopy();
            Notify();
        }
    }

    private void OnOnlineChanged(object? sender, EventArgs e) => Notify();

    private void Notify()
    {
        foreach (string name in (string[])[nameof(Panel), nameof(IsOpen), nameof(IsShown), nameof(WhyOff), nameof(HasWhyOff)])
        {
            OnPropertyChanged(name);
        }

        OpenCommand.NotifyCanExecuteChanged();
    }
}
