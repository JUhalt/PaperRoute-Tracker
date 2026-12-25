using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Stage;

// The place of one Stage panel on a page (build 7's design, 2.4): it makes
// the machine for an adapter with the app's gate, ticker and "Applying..."
// wait, remembers which command opened it, and says in the window what
// outlives the panel. A page needs one slot, a StagePanel bound to Panel, and
// its Shown and Hidden told to the slot; an opener needs only its adapter.
//
// A run goes on while its page is hidden and its review waits there; the
// window's line says so when the run ends, because the panel is then out of
// sight. A panel left at its input, or with a review, waits as it was.
// Closing the window asks nothing: a run writes nothing, and a review not
// applied is not unsaved work.
public sealed partial class StageSlot : ObservableObject
{
    private readonly ShellServices _services;
    private readonly string _pageTitle;
    private IOnlineServices? _online;
    private ITicker? _ticker;
    private string _openedBy = string.Empty;
    private bool _shown;
    private StageStep _step;

    // A run ended while its page was hidden, and what it found may still be
    // recorded (IStageAdapter.RecordsOnArrival).
    private bool _endedUnseen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpen))]
    private StageViewModel? _panel;

    public StageSlot(ShellServices services, string pageTitle)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(pageTitle);
        _services = services;
        _pageTitle = pageTitle;
    }

    // After the panel closed, with the name its opener gave (Open), so that
    // the page's view gives the keyboard back to that command.
    public event EventHandler<StageSlotClosedEventArgs>? Closed;

    public bool IsOpen => Panel is not null;

    // The gate and the ticker, the app's own unless a test gives others
    // before the panel opens.
    public IOnlineServices Online
    {
        get => _online ??= new CoreOnlineServices(_services.Online);
        set => _online = value;
    }

    public ITicker Ticker
    {
        get => _ticker ??= new PostedTicker(TimeProvider.System, _services.Dispatcher);
        set => _ticker = value;
    }

    // Opens a panel for the adapter; openedBy names its command. One panel
    // per slot: while one runs or holds a review, another does not open, and
    // one still at its input gives way.
    public bool Open(IStageAdapter adapter, string openedBy)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        ArgumentNullException.ThrowIfNull(openedBy);
        if (Panel is { } open)
        {
            if (open.Step != StageStep.Input)
            {
                return false;
            }

            open.Abandon();
        }

        _openedBy = openedBy;
        var panel = new StageViewModel(adapter, Online, Ticker, new PostedDebouncer(TimeProvider.System, _services.Dispatcher));
        _step = panel.Step;
        panel.PropertyChanged += OnPanelChanged;
        panel.Closed += OnPanelClosed;
        if (!_shown)
        {
            panel.Hidden();
        }

        Panel = panel;
        return true;
    }

    public void Shown()
    {
        _shown = true;
        _endedUnseen = false;
        Panel?.Shown();
    }

    public void Hidden()
    {
        _shown = false;
        Panel?.Hidden();
    }

    // The library was replaced (a restore): any run is dropped, unsaid.
    public void Abandon() => Panel?.Abandon();

    // The window's line for a run that ended while its page was hidden.
    public static string FinishedLine(string title, string page) => title + " has finished. Its results are on " + page + ".";

    public static string DidNotFinishLine(string title, string page) => title + " did not finish. " + page + " says why.";

    private void OnPanelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(StageViewModel.Step) || sender is not StageViewModel panel)
        {
            return;
        }

        StageStep before = _step;
        _step = panel.Step;
        bool ended = before == StageStep.Running;

        // The save of what the run found says its own line in the window's
        // ("Saved locally"), so where the results are is said again after it;
        // not after a save that failed, whose line stands (PUBCHECK).
        bool recorded = _endedUnseen && before == StageStep.Applying && !_services.Session.SaveFailed;
        if (before != StageStep.Review)
        {
            _endedUnseen = ended;
        }

        if ((ended || recorded) && !_shown && panel.IsOpen)
        {
            _services.Interactions.Notice(_step == StageStep.Input
                ? DidNotFinishLine(panel.Texts.Title, _pageTitle)
                : FinishedLine(panel.Texts.Title, _pageTitle));
        }
    }

    private void OnPanelClosed(object? sender, StageClosedEventArgs e)
    {
        if (Panel is not { } panel)
        {
            return;
        }

        panel.PropertyChanged -= OnPanelChanged;
        panel.Closed -= OnPanelClosed;
        Panel = null;

        // What the panel ended in outlives it, in the window's line.
        if (!string.IsNullOrEmpty(e.Notice))
        {
            _services.Interactions.Notice(e.Notice);
        }

        Closed?.Invoke(this, new StageSlotClosedEventArgs(_openedBy));
    }
}

// The slot's panel closed; OpenedBy is the name its opener gave.
public sealed class StageSlotClosedEventArgs(string openedBy) : EventArgs
{
    public string OpenedBy { get; } = openedBy;
}
