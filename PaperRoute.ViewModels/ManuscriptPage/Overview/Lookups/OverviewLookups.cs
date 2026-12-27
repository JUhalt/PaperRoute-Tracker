using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.ManuscriptPage.Overview.Shortlist;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview.Lookups;

// The Overview's two lookups (#422, build 7, FINDDOI; target map rows 69 and
// 71), each a Stage panel opened in the card where its result lands: DOI &
// Crossref Metadata... in the Manuscript card's Metadata row
// (EditManuscriptForm.vb:1275-1290), and Find Journals... among the Journal
// shortlist card's buttons (:1887-1910). Both apply into the page's working
// copy and wait for its Save; a panel left open, at its input or with what
// it found, is not unsaved work, so the bar, Discard and leaving the page
// ask nothing about it.
//
// One panel is open at a time (one slot): a lookup that is running or holds
// what it found keeps the other's button off, with why; one still at its
// input gives way. A button whose own panel is open puts the keyboard into
// it. Another manuscript shown, or none, abandons the panel unsaid.
//
// DOI & Crossref Metadata... is on while Work offline is on, as today, and
// its panel says why Look Up is off; Find Journals... is off then, with the
// gate's reason under the buttons, as today (RefreshOnlineCommands,
// EditManuscriptForm.vb:1976-1985). Both are off, with the page's line, while
// the library cannot be written now. A frame with no shell has no lookups.
public sealed partial class OverviewLookups : ObservableObject
{
    // The Manuscript card's row label (EditManuscriptForm.vb:1289).
    public const string MetadataLabel = "Metadata";

    // The two buttons' names for the view, which gives the keyboard back to
    // the one that opened the panel.
    public const string CrossrefOpener = "Manuscript.Metadata.Crossref";
    public const string FindJournalsOpener = "Manuscript.Shortlist.FindJournals";

    private readonly ManuscriptEditorViewModel _frame;
    private readonly OverviewSection _section;
    private readonly ShellServices? _services;
    private StageViewModel? _panel;
    private ITicker? _waitTicker;
    private Guid _openedFor;

    internal OverviewLookups(ManuscriptEditorViewModel frame, OverviewSection section)
    {
        _frame = frame;
        _section = section;
        _services = frame.LookupServices;
        if (_services is not null)
        {
            Slot = new StageSlot(_services, ManuscriptEditorViewModel.PageTitle);
            Slot.PropertyChanged += OnSlotChanged;
            Slot.Online.Changed += OnOnlineChanged;
            if (frame.IsPageShown)
            {
                Slot.Shown();
            }
        }

        frame.PropertyChanged += OnFrameChanged;
        frame.CanSaveChanged += (_, _) => Notify();
        frame.Copy.Changed += (_, _) => FollowTheCopy();
        section.Shortlist.PropertyChanged += OnShortlistChanged;
    }

    // The view puts the keyboard into the open panel.
    public event EventHandler? PanelFocusRequested;

    // A panel that closes gives the keyboard back to its button; not one that
    // went because another manuscript is shown, whose own page has it.
    public bool GivesTheKeyboardBack { get; private set; } = true;

    // The page's one place for a lookup's panel; null for a frame with no shell.
    public StageSlot? Slot { get; }

    // Where each lookup asks, the core's guarded clients unless a test gives
    // its own before the panel opens.
    public Func<IPublicationSource>? PublicationSource { get; set; }

    public Func<IJournalSuggestionsSource>? JournalsSource { get; set; }

    // The gate both lookups ask, the app's unless a test gives its own.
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

    // The clock of Search's wait after a busy answer: one tick a second
    // while it waits.
    public ITicker WaitTicker
    {
        get => _waitTicker ??= Listen(new PostedTicker(TimeProvider.System, _services!.Dispatcher));
        set => _waitTicker = Listen(value);
    }

    // The Metadata row shows on a saved manuscript's page, where today's
    // edit form has it; the Add Manuscript dialog has none.
    public bool ShowsMetadata => Slot is not null && !_section.IsNewManuscript;

    public bool ShowsFindJournals => Slot is not null;

    public StageViewModel? CrossrefPanel => Slot?.Panel is { Adapter: CrossrefMetadataStage } panel ? panel : null;

    public StageViewModel? FindJournalsPanel => Slot?.Panel is { Adapter: FindJournalsStage } panel ? panel : null;

    public bool IsCrossrefOpen => CrossrefPanel is not null;

    public bool IsFindJournalsOpen => FindJournalsPanel is not null;

    // Why DOI & Crossref Metadata... is off; empty while it is on.
    public string CrossrefWhyOff => WhyNoWrite() is { Length: > 0 } line ? line : WhyBehind(IsCrossrefOpen);

    public bool HasCrossrefWhyOff => CrossrefWhyOff.Length > 0;

    // Why Find Journals... is off: the page's line, the other lookup, or the
    // gate's reason, as today's label under the buttons.
    public string FindJournalsWhyOff =>
        WhyNoWrite() is { Length: > 0 } line ? line
        : WhyBehind(IsFindJournalsOpen) is { Length: > 0 } other ? other
        : IsFindJournalsOpen ? string.Empty
        : Slot?.Online.BlockReason(OnlineServiceCatalog.JournalSuggestions) ?? string.Empty;

    public bool HasFindJournalsWhyOff => FindJournalsWhyOff.Length > 0;

    // Why the button is off now, for its help text and tooltip: the same, or
    // the editor of the page that is finished first, as the card's own Add
    // Journal... says it.
    public string FindJournalsHelp =>
        HasFindJournalsWhyOff ? FindJournalsWhyOff
        : IsFindJournalsOpen ? string.Empty
        : _frame.Editors.WhyWaits;

    public string FindJournalsTip => FindJournalsHelp is { Length: > 0 } why ? why : FindJournalsStage.OpenTip;

    // The line under the card's buttons: the reason, unless it is the page's
    // own line, which the card shows there itself.
    public string FindJournalsLine => WhyNoWrite().Length > 0 ? string.Empty : FindJournalsWhyOff;

    public bool HasFindJournalsLine => FindJournalsLine.Length > 0;

    // The page was shown or hidden (the frame tells): a run goes on while
    // the page is away, and the window says when it has ended.
    internal void PageShown() => Slot?.Shown();

    internal void PageHidden() => Slot?.Hidden();

    [RelayCommand(CanExecute = nameof(CanOpenCrossref))]
    private void OpenCrossref()
    {
        if (IsCrossrefOpen)
        {
            PanelFocusRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (!CanOpenCrossref() || Slot is null)
        {
            return;
        }

        var door = new ManuscriptCopyDoor(_frame);
        if (Slot.Open(new CrossrefMetadataStage(door, PublicationSource), CrossrefOpener))
        {
            _openedFor = door.ManuscriptId;
        }
    }

    private bool CanOpenCrossref() => ShowsMetadata && CrossrefWhyOff.Length == 0;

    [RelayCommand(CanExecute = nameof(CanOpenFindJournals))]
    private void OpenFindJournals()
    {
        if (IsFindJournalsOpen)
        {
            PanelFocusRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (!CanOpenFindJournals() || Slot is null)
        {
            return;
        }

        var door = new ManuscriptCopyDoor(_frame);
        ITicker clock = WaitTicker;
        var adapter = new FindJournalsStage(door, () => clock.Now, address => _frame.PageInteractions.OpenLinkAsync(address), JournalsSource);
        if (Slot.Open(adapter, FindJournalsOpener))
        {
            _openedFor = door.ManuscriptId;
        }
    }

    // On as the card's own Add Journal... is (no editor open on the page),
    // or while its own panel is open, to reach it.
    private bool CanOpenFindJournals() =>
        ShowsFindJournals && FindJournalsWhyOff.Length == 0 && (IsFindJournalsOpen || _section.Shortlist.CanAct);

    // The page's line while the library cannot be written now.
    private string WhyNoWrite() =>
        _section.WhyNoWrite is { Length: > 0 } line ? line
        : _frame.IsInputBlocked ? LibrarySaveReport.SavingText
        : string.Empty;

    // The other lookup runs or holds what it found: its panel is closed first.
    private string WhyBehind(bool ownIsOpen) =>
        !ownIsOpen && Slot?.Panel is { Step: not StageStep.Input } other ? "Finish or close " + other.Texts.Title + " first." : string.Empty;

    private ITicker Listen(ITicker ticker)
    {
        ticker.Tick += OnWaitTick;
        return ticker;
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
        else
        {
            _waitTicker?.Stop();
        }

        Notify();
    }

    private void OnPanelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not StageViewModel panel || !ReferenceEquals(panel, _panel))
        {
            return;
        }

        switch (e.PropertyName)
        {
            case nameof(StageViewModel.Step):
                // A busy answer brought the panel back to its input: Search
                // counts the wait down.
                if (panel is { Step: StageStep.Input, Adapter: FindJournalsStage { IsWaiting: true } waiting })
                {
                    WaitTicker.Start();
                    waiting.ReadClock();
                }

                Notify();
                break;

            case nameof(StageViewModel.SelectedRow) when panel.Adapter is FindJournalsStage journals:
                _ = journals.ShowExamplesAsync(panel);
                break;
        }
    }

    private void OnWaitTick(object? sender, EventArgs e)
    {
        if (_panel is { IsOpen: true, Adapter: FindJournalsStage journals })
        {
            journals.ReadClock();
            if (journals.IsWaiting)
            {
                return;
            }
        }

        _waitTicker?.Stop();
    }

    // Another manuscript, or none: the panel was opened for the one before.
    // The same one changed: Crossref's review shows it as it is now.
    private void FollowTheCopy()
    {
        if (Slot is not { Panel: { } panel } slot)
        {
            return;
        }

        if (!_frame.IsLoaded || _frame.Copy.Working.Id != _openedFor)
        {
            GivesTheKeyboardBack = false;
            slot.Abandon();
            GivesTheKeyboardBack = true;
        }
        else if (panel is { Step: StageStep.Review, Review: { } review, Adapter: CrossrefMetadataStage crossref })
        {
            crossref.FollowTheManuscript(review);
        }
    }

    private void OnFrameChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ManuscriptEditorViewModel.IsLoaded):
                FollowTheCopy();
                break;

            case nameof(ManuscriptEditorViewModel.IsReadOnly):
            case nameof(ManuscriptEditorViewModel.WhyReadOnly):
            case nameof(ManuscriptEditorViewModel.IsInputBlocked):
            case nameof(ManuscriptEditorViewModel.IsSaving):
            case nameof(ManuscriptEditorViewModel.IsLibraryBusy):
            case nameof(ManuscriptEditorViewModel.IsNewManuscript):
                Notify();
                break;
        }
    }

    private void OnOnlineChanged(object? sender, EventArgs e) => Notify();

    private void OnShortlistChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(JournalShortlist.CanAct))
        {
            OnPropertyChanged(nameof(FindJournalsHelp));
            OnPropertyChanged(nameof(FindJournalsTip));
            OpenFindJournalsCommand.NotifyCanExecuteChanged();
        }
    }

    private void Notify()
    {
        OnPropertyChanged(nameof(ShowsMetadata));
        OnPropertyChanged(nameof(ShowsFindJournals));
        OnPropertyChanged(nameof(CrossrefPanel));
        OnPropertyChanged(nameof(FindJournalsPanel));
        OnPropertyChanged(nameof(IsCrossrefOpen));
        OnPropertyChanged(nameof(IsFindJournalsOpen));
        OnPropertyChanged(nameof(CrossrefWhyOff));
        OnPropertyChanged(nameof(HasCrossrefWhyOff));
        OnPropertyChanged(nameof(FindJournalsWhyOff));
        OnPropertyChanged(nameof(HasFindJournalsWhyOff));
        OnPropertyChanged(nameof(FindJournalsHelp));
        OnPropertyChanged(nameof(FindJournalsTip));
        OnPropertyChanged(nameof(FindJournalsLine));
        OnPropertyChanged(nameof(HasFindJournalsLine));
        OpenCrossrefCommand.NotifyCanExecuteChanged();
        OpenFindJournalsCommand.NotifyCanExecuteChanged();
    }
}
