using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Online;

namespace PaperRoute.ViewModels.Stage;

// The one state machine every Stage panel runs on (build 7's design, 2.2):
// five steps, Stop of two kinds, run numbers, the worker rule, failures put
// into words on the worker, snapshots, side runs, Select all and none, row
// actions as one-row applies, apply only by the person, recording on arrival,
// Abandon and the elapsed time. One per open panel. It never touches the
// network, a file or the gate: it calls its adapter and IOnlineServices only.
//
// Everything here runs on the interface thread except the adapter's RunAsync
// and a side run's work, which run on a worker (Task.Run) and come back
// through the caller's context, as DiskLibrarySession's save does
// (DiskLibrarySession.SaveAsync). Why a worker: the gate reads a stored key
// on the thread that starts a send, and on Linux and macOS the key store must
// not wait on the interface thread (rule 2).
public sealed partial class StageViewModel : ObservableObject
{
    // The machine's own words: the run line while a keep-found Stop waits
    // for what the run found, and the panel's line once an apply has made
    // input wait for ApplyingHintDelay.
    public const string StoppingText = "Stopping...";

    public const string ApplyingText = "Applying...";

    // Before the reason of a run the gate stopped (Work offline turned on, or
    // the service turned off, while it ran) that keeps what it found.
    public const string StoppedEarlyStart = "Stopped early: ";

    // The review's list, as today's windows name it (FillBlanksForm.vb:254).
    public const string ReviewListName = "Changes to make";

    // The close button once a run has found nothing to use.
    public const string CloseText = "Close";

    public static readonly TimeSpan ApplyingHintDelay = TimeSpan.FromMilliseconds(200);

    private readonly IStageAdapter _adapter;
    private readonly IOnlineServices _services;
    private readonly ITicker _ticker;
    private readonly IDebouncer _applyingHint;

    // The last run number given, to a run or a side run (rule 1).
    private int _runs;

    // The number of the run going on, and of the side run going on; 0 for
    // none. A result, sentence or failure of any other number is dropped.
    private int _live;
    private int _sideLive;

    private CancellationTokenSource? _cancel;
    private CancellationTokenSource? _sideCancel;

    // The snapshot taken when Run was pressed, while Before Sending asks.
    private object? _waitingSnapshot;

    // The assistant Before Sending names: asked for one service, a send never
    // goes to another (ASSISTBASE).
    private AssistantSetup? _askedFor;

    // Asking whether the assistant can answer, before Before Sending.
    private bool _isAskingReadiness;

    // Keeping "Don't ask again" before the run starts.
    private bool _sending;

    // Why the gate stopped the run that is stopping; empty when the person did.
    private string _stoppedBecause = string.Empty;

    private DateTimeOffset _startStamp;
    private bool _hidden;

    // The review shown came from a run that was stopped early.
    private bool _reviewStoppedEarly;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsInput), nameof(IsConsent), nameof(IsRunning), nameof(IsReview))]
    private StageStep _step = StageStep.Input;

    [ObservableProperty]
    private bool _isOpen = true;

    // The panel's one polite line: progress, Stop, failures, refusals and a
    // row action's result.
    [ObservableProperty]
    private string _statusLine = string.Empty;

    // Why Run is off for the service; empty when the service may run.
    [ObservableProperty]
    private string _blockReason = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<FieldProblem> _inputProblems = [];

    // A keep-found Stop waits for what the run found.
    [ObservableProperty]
    private bool _isStopping;

    [ObservableProperty]
    private bool _isSideRunning;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRows), nameof(IsApplyShown))]
    private StageReview? _review;

    // "3 of 7 selected": the checked rows of the rows that can be used.
    [ObservableProperty]
    private string _selectionLine = string.Empty;

    [ObservableProperty]
    private string _applyLabel = string.Empty;

    [ObservableProperty]
    private string _summaryLine = string.Empty;

    // Input waits while an apply runs; no control is disabled, so focus does
    // not move (rule 9, as the manuscript page's save does).
    [ObservableProperty]
    private bool _isInputBlocked;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ElapsedText))]
    private TimeSpan _elapsed;

    // Before Sending's "Don't ask again" box.
    [ObservableProperty]
    private bool _dontAskAgain;

    // What Before Sending shows while it asks; null in every other step.
    [ObservableProperty]
    private BeforeSending? _asked;

    // The row a row action came from: the keyboard goes back to it.
    [ObservableProperty]
    private UseRow? _returnRow;

    // The review row the keyboard is on, set by the panel's list: an adapter
    // that shows a row's own part (UseRow.Detail) reads it (#422, FINDDOI).
    [ObservableProperty]
    private UseRow? _selectedRow;

    public StageViewModel(IStageAdapter adapter, IOnlineServices services, ITicker ticker, IDebouncer applyingHint)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(ticker);
        ArgumentNullException.ThrowIfNull(applyingHint);
        _adapter = adapter;
        _services = services;
        _ticker = ticker;
        _applyingHint = applyingHint;

        // Rule 6: the block is read when the panel opens and again when the
        // gate's choices change; the input when it opens and when it changes.
        _services.Changed += OnServicesChanged;
        _adapter.InputChanged += OnInputChanged;
        _ticker.Tick += OnTick;
        ReadBlock();
        ReadInput();
        Refresh();
        if (_adapter.AssistantFeature is not null && BlockReason.Length == 0)
        {
            _ = SayWhyNotReadyAsync();
        }
    }

    // The panel closed: after a successful Apply (with its notice), Close
    // or Abandon.
    public event EventHandler<StageClosedEventArgs>? Closed;

    public IStageAdapter Adapter => _adapter;

    public StageTexts Texts => _adapter.Texts;

    // == What the panel's view shows (StagePanel, ST5) ==
    // Which part of the panel shows. An apply keeps the review in sight.
    public bool IsInput => Step == StageStep.Input;

    public bool IsConsent => Step == StageStep.Consent;

    public bool IsRunning => Step == StageStep.Running;

    public bool IsReview => Step is StageStep.Review or StageStep.Applying;

    // The review has rows: without one there is nothing to select or apply.
    public bool HasRows => Review is { Rows.Count: > 0 };

    // Apply shows: the review has rows, or its apply does something without
    // one (StageReview.AppliesWithNothingChecked).
    public bool IsApplyShown => HasRows || Review is { AppliesWithNothingChecked: true };

    // Back from a review: always while it has rows; with none, only when it
    // says why (its extra part, or a run stopped or ended early), so that the
    // person can try again. With nothing to try again, Close is the one button, as today
    // (FillBlanksForm.vb:263-274).
    public bool CanGoBack => HasRows || Review is { ExtraPart: not null } or { EndedEarly: true } || _reviewStoppedEarly;

    // What the panel does, above its input; the review's own line above its
    // rows; nothing in Before Sending, which says its own.
    public string Lead => IsReview ? (HasRows ? Texts.ReviewLead : string.Empty) : IsConsent ? string.Empty : Texts.Lead;

    // The step Input shows because a run asked the person for something
    // (IStageAdapter.InputNeeded): the keyboard goes to the input, not to Run.
    public bool AsksForInput { get; private set; }

    // Run's label now: some adapters count what is chosen.
    public string RunLabel => _adapter.RunLabel;

    // The close button's: the adapter's, or "Close" when there is nothing to apply.
    public string CloseLabel => IsReview && !IsApplyShown ? CloseText : Texts.CloseLabel;

    // What Run will send, and to whom, for the input as it is now; empty for
    // a stage that sends nothing.
    public string WhatIsSent => _adapter.WhatIsSent();

    public string WhatIsSentName => "What " + Texts.RunLabel + " will send";

    // "Elapsed: 0:05", or with hours "1:02:03".
    public string ElapsedText => "Elapsed: " + Elapsed.ToString(Elapsed.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture);

    public bool CanRun =>
        IsOpen && Step == StageStep.Input && !IsSideRunning && BlockReason.Length == 0 && InputProblems.Count == 0;

    private bool CanSend => IsOpen && Step == StageStep.Consent && Asked is not null && !_sending && BlockReason.Length == 0;

    private bool InConsent => IsOpen && Step == StageStep.Consent && !_sending;

    private bool CanStop => IsOpen && ((Step == StageStep.Running && _live != 0 && !IsStopping) || IsSideRunning);

    // The review's buttons stay on while an apply waits (rule 9: nothing
    // greys, so the button the person pressed keeps the keyboard); each one
    // pressed then does nothing, because it acts only in Review itself.
    private bool InReview => IsOpen && Step == StageStep.Review && Review is not null;

    private bool ReviewShown => IsOpen && Step is StageStep.Review or StageStep.Applying && Review is not null;

    private bool CanApply => ReviewShown && (!IsSideRunning || _adapter.AppliesDuringSideRun)
        && (CheckedCount > 0 || Review is { AppliesWithNothingChecked: true });

    private bool CanSelect => ReviewShown && _adapter.Select is not null;

    private bool CanClose => IsOpen && Step is StageStep.Input or StageStep.Review or StageStep.Applying;

    private int CheckedCount => Review?.Rows.Count(row => row.IsChecked) ?? 0;

    // Run: the input and the block are read again, then the snapshot is
    // taken on this thread (rule 12). An assistant's send that asks first
    // goes to Before Sending; readiness was read before it (rule 7).
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void Run()
    {
        if (_isAskingReadiness || !MayRunNow())
        {
            return;
        }

        if (_adapter.AssistantFeature is { } feature)
        {
            _ = RunAssistantAsync(feature);
            return;
        }

        StartRun(_adapter.TakeSnapshot());
    }

    private bool MayRunNow()
    {
        ReadInput();
        ReadBlock();
        Refresh();
        return CanRun;
    }

    // An assistant's run (ASSISTBASE): a missing key is said now, before
    // anything is asked (AssistantRunner.Unavailable). The key store answers
    // on a worker, so the panel is read again after it.
    private async Task RunAssistantAsync(string feature)
    {
        string? why;
        _isAskingReadiness = true;
        try
        {
            why = await _services.WhyAssistantNotReadyAsync();
        }
        finally
        {
            _isAskingReadiness = false;
        }

        if (!IsOpen || Step != StageStep.Input || !MayRunNow())
        {
            return;
        }

        if (!string.IsNullOrEmpty(why))
        {
            StatusLine = why;
            return;
        }

        object snapshot = _adapter.TakeSnapshot();
        if (!_services.NeedsBeforeSending(feature))
        {
            StartRun(snapshot);
            return;
        }

        _waitingSnapshot = snapshot;
        _askedFor = _services.CurrentAssistant;
        DontAskAgain = false;
        Asked = BeforeSending.For(feature, _adapter.WhatIsSent(snapshot), _askedFor);
        StatusLine = Asked.Intro;
        Step = StageStep.Consent;
        Refresh();
    }

    // As the panel opens: why the assistant could not answer, as 1.0.x said
    // before its window opened (JournalEditForm.vb:866).
    private async Task SayWhyNotReadyAsync()
    {
        string? why = await _services.WhyAssistantNotReadyAsync();
        if (!string.IsNullOrEmpty(why) && IsOpen && Step == StageStep.Input && StatusLine.Length == 0)
        {
            StatusLine = why;
        }
    }

    // Before Sending's Send: "Don't ask again" is kept only now, and only
    // with the box checked (rule 8).
    [RelayCommand(CanExecute = nameof(CanSend))]
    private void Send()
    {
        if (!CanSend || _waitingSnapshot is not { } snapshot)
        {
            return;
        }

        if (DontAskAgain && _adapter.AssistantFeature is { } feature)
        {
            _ = KeepThenRunAsync(feature, snapshot);
            return;
        }

        StopAsking();
        StartRun(snapshot);
    }

    // Before Sending's Cancel: back to Input, nothing sent, nothing kept.
    [RelayCommand(CanExecute = nameof(InConsent))]
    private void CancelBeforeSending()
    {
        if (InConsent)
        {
            LeaveBeforeSending();
        }
    }

    // Back to Input with nothing sent, the input as it was: the person's
    // Cancel, or an assistant blocked, turned off or changed while it asked.
    private void LeaveBeforeSending()
    {
        StopAsking();
        StatusLine = BeforeSending.NothingWasSent;
        Step = StageStep.Input;
        Refresh();
    }

    private void StopAsking()
    {
        _waitingSnapshot = null;
        _askedFor = null;
        Asked = null;
        DontAskAgain = false;
    }

    // Rule 4. A side run stops as a discarding run does.
    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop()
    {
        StopRunning(string.Empty);
    }

    // Stop, pressed by the person (because is empty) or by the gate, whose
    // reason because is.
    private void StopRunning(string because)
    {
        if (IsSideRunning)
        {
            _sideCancel?.Cancel();
            _sideLive = 0;
            IsSideRunning = false;
            StatusLine = Texts.Stopped;
            Refresh();
            return;
        }

        if (Step != StageStep.Running || _live == 0 || IsStopping)
        {
            return;
        }

        _stoppedBecause = because;
        _cancel?.Cancel();
        if (_adapter.Stop == StopKind.KeepFound)
        {
            IsStopping = true;
            StatusLine = StoppingText;
            Refresh();
            return;
        }

        _live = 0;
        StopClock();
        Step = StageStep.Input;
        StatusLine = Texts.Stopped;
        Refresh();
    }

    // The only way an adapter's ApplyAsync is called (rule 5).
    [RelayCommand(CanExecute = nameof(CanApply))]
    private void Apply()
    {
        if (!CanApply || !InReview)
        {
            return;
        }

        CancelSideRun(); // only an adapter that AppliesDuringSideRun has one here
        StageReview review = Review!;
        _ = WaitForChangeAsync(() => _adapter.ApplyAsync(review), closesWhenDone: true, row: null);
    }

    // Back to Input, the input kept.
    [RelayCommand(CanExecute = nameof(ReviewShown))]
    private void Back()
    {
        if (!InReview)
        {
            return;
        }

        CancelSideRun();
        DropReview();
        StatusLine = string.Empty;
        Step = StageStep.Input;
        ReadInput();
        ReadBlock();
        Refresh();
    }

    [RelayCommand(CanExecute = nameof(CanClose))]
    private void Close()
    {
        if (!CanClose || Step == StageStep.Applying)
        {
            return;
        }

        CancelSideRun();
        Shut(null);
    }

    // Rule 14: each row's box becomes whether the row can be used and passes
    // the adapter's filter.
    [RelayCommand(CanExecute = nameof(CanSelect))]
    private void SelectAll()
    {
        if (!CanSelect || !InReview)
        {
            return;
        }

        Func<UseRow, bool>? filter = _adapter.Select?.Filter;
        foreach (UseRow row in InScope(Review!.Rows))
        {
            row.IsChecked = row.CanUse && (filter is null || filter(row));
        }
    }

    // The rows Select all and Select none act on: the adapter's scope, else all (LIBORCID).
    private IEnumerable<UseRow> InScope(IReadOnlyList<UseRow> rows) =>
        _adapter.Select?.Scope is { } scope ? rows.Where(scope) : rows;

    [RelayCommand(CanExecute = nameof(CanSelect))]
    private void SelectNone()
    {
        if (!CanSelect || !InReview)
        {
            return;
        }

        foreach (UseRow row in InScope(Review!.Rows))
        {
            row.IsChecked = false;
        }
    }

    // A row action's button (rule 13): a one-row apply. Input waits; a
    // refused or failed change leaves the row's box and status as they were
    // and shows its sentence; the keyboard goes back to the row.
    public Task PressRowActionAsync(UseRow row, RowAction action)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(action);
        if (!InReview || IsSideRunning || !Review!.Rows.Contains(row) || !row.Actions.Contains(action))
        {
            return Task.CompletedTask;
        }

        return WaitForChangeAsync(() => action.Act(row), closesWhenDone: false, row: row);
    }

    // A review action's button: a second apply closes the panel when it
    // succeeds, as Apply does; the others leave the review with their
    // sentence.
    public Task PressReviewActionAsync(ReviewAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (!InReview || IsSideRunning || !Review!.Actions.Contains(action))
        {
            return Task.CompletedTask;
        }

        StageReview review = Review!;
        return WaitForChangeAsync(() => action.Act(review), action.ClosesWhenDone, row: null);
    }

    // A short network step inside Input or Review (Look Up Facts' name
    // search, Find Journals' examples), with the same rules as a run: the
    // snapshot is taken by the caller on this thread, the work runs on a
    // worker with its own number and token, Stop stops it, a failure is put
    // into words on the worker, and publish runs here. True when publish ran.
    public async Task<bool> SideRunAsync<TResult>(object snapshot, Func<StageRunContext, Task<TResult>> work, Action<TResult> publish)
        where TResult : notnull
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(publish);
        ReadBlock();
        if (!IsOpen || Step is not (StageStep.Input or StageStep.Review) || IsSideRunning || BlockReason.Length > 0)
        {
            Refresh();
            return false;
        }

        SynchronizationContext ui = InterfaceContext();
        int number = ++_runs;
        _sideLive = number;
        var cancel = new CancellationTokenSource();
        _sideCancel = cancel;
        IsSideRunning = true;
        StatusLine = string.Empty;
        Refresh();

        var context = new StageRunContext(snapshot, cancel.Token, sentence => ui.Post(_ => ShowProgress(number, sentence), null));
        RunEnd end = await OnWorker(async run => (object)await work(run).ConfigureAwait(false), context);
        if (number != _sideLive)
        {
            return false;
        }

        _sideLive = 0;
        IsSideRunning = false;
        bool published = false;
        switch (end.Kind)
        {
            case RunEndKind.Found:
                publish((TResult)end.Result!);
                published = true;
                break;
            case RunEndKind.Stopped:
                StatusLine = Texts.Stopped;
                break;
            default:
                StatusLine = end.Words;
                break;
        }

        Refresh();
        return published;
    }

    // Another manuscript opened or the host dropped (rule 10): any run is
    // cancelled and dropped, the panel closes, nothing is said or written.
    public void Abandon()
    {
        _cancel?.Cancel();
        _live = 0;
        CancelSideRun();
        StopAsking();
        if (IsOpen)
        {
            Shut(null);
        }
    }

    // The host's page was hidden (IPage.Hidden): the ticker stops, as a
    // hidden page stops its timers. The run itself goes on, and its review
    // waits (question 2's default; a "no" stops it here with Stop()).
    public void Hidden()
    {
        _hidden = true;
        _ticker.Stop();
    }

    // The host's page shows again: the elapsed time is read from the run's
    // start stamp, and the ticker starts again while a run goes on.
    public void Shown()
    {
        _hidden = false;
        if (IsOpen && _live != 0)
        {
            Elapsed = _ticker.Now - _startStamp;
            _ticker.Start();
        }
    }

    private void StartRun(object snapshot)
    {
        SynchronizationContext ui = InterfaceContext();
        int number = ++_runs;
        _live = number;
        var cancel = new CancellationTokenSource();
        _cancel = cancel;
        IsStopping = false;
        _stoppedBecause = string.Empty;
        AsksForInput = false;
        StatusLine = string.Empty;
        DropReview();
        Step = StageStep.Running;
        _startStamp = _ticker.Now;
        Elapsed = TimeSpan.Zero;
        if (!_hidden)
        {
            _ticker.Start();
        }

        Refresh();
        var context = new StageRunContext(snapshot, cancel.Token, sentence => ui.Post(_ => ShowProgress(number, sentence), null));
        _ = FinishRunAsync(number, context);
    }

    private async Task FinishRunAsync(int number, StageRunContext context)
    {
        RunEnd end = await OnWorker(_adapter.RunAsync, context);

        // Stopped (a discarding Stop), abandoned, or a newer run: dropped.
        if (number != _live)
        {
            return;
        }

        _live = 0;
        StopClock();
        bool stoppedEarly = IsStopping;
        IsStopping = false;
        if (end.Kind != RunEndKind.Found)
        {
            StatusLine = end.Kind == RunEndKind.Stopped ? Texts.Stopped : end.Words;
            Step = StageStep.Input;
            ReadInput();
            ReadBlock();
            Refresh();
            return;
        }

        StageReview review;
        try
        {
            // The run found that it needs something from the person first.
            if (_adapter.InputNeeded(end.Result!) is { } line)
            {
                AsksForInput = true;
                StatusLine = line;
                ReadInput();
                ReadBlock();
                Step = StageStep.Input;
                Refresh();
                return;
            }

            review = _adapter.ReviewOf(end.Result!);
        }
        catch
        {
            // An adapter's fault, not the service's: the panel goes back to
            // Input, its input kept, instead of staying in Running with every
            // button off. The fault goes on into this run's task, which
            // nothing awaits, so the app's report of unobserved faults keeps it.
            StatusLine = string.Empty;
            Step = StageStep.Input;
            ReadInput();
            ReadBlock();
            Refresh();
            throw;
        }

        ShowReview(review, stoppedEarly);
        if (_adapter.RecordsOnArrival)
        {
            await WaitForChangeAsync(() => _adapter.RecordOnArrivalAsync(review), closesWhenDone: false, row: null);
        }
    }

    // On a worker: the work, and its failure put into words there (rule 3).
    // A cancellation that Stop asked for is a Stop, not a failure.
    private Task<RunEnd> OnWorker(Func<StageRunContext, Task<object>> work, StageRunContext context)
    {
        string? serviceId = _adapter.ServiceId;
        IOnlineServices services = _services;
        return Task.Run(async () =>
        {
            try
            {
                return RunEnd.Found(await work(context).ConfigureAwait(false));
            }
            catch (OperationCanceledException) when (context.Cancel.IsCancellationRequested)
            {
                return RunEnd.Stopped;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return RunEnd.Failed(services.DescribeFailure(serviceId, ex));
            }
        });
    }

    // Apply, a row action, a review action or a recording on arrival: input
    // waits, "Applying..." shows after ApplyingHintDelay, and the outcome
    // decides where the panel goes.
    private async Task WaitForChangeAsync(Func<Task<StageOutcome>> change, bool closesWhenDone, UseRow? row)
    {
        string lineBefore = StatusLine;
        bool rowWasChecked = row?.IsChecked ?? false;
        string rowStatus = row?.Status ?? string.Empty;
        Step = StageStep.Applying;
        IsInputBlocked = true;
        ReturnRow = null;
        Refresh();
        _applyingHint.Restart(ApplyingHintDelay, ShowApplying);
        StageOutcome outcome;
        try
        {
            outcome = await change();
        }
        catch
        {
            if (IsOpen)
            {
                Step = StageStep.Review;
            }

            throw;
        }
        finally
        {
            _applyingHint.Stop();
            IsInputBlocked = false;
            Refresh();
        }

        if (!IsOpen)
        {
            return;
        }

        if (outcome.Succeeded && closesWhenDone)
        {
            Shut(outcome.Message);
            return;
        }

        if (!outcome.Succeeded && row is not null)
        {
            row.IsChecked = rowWasChecked;
            row.Status = rowStatus;
        }

        Step = StageStep.Review;
        ReturnRow = row;
        StatusLine = outcome.Message.Length > 0 ? outcome.Message : lineBefore;
        UpdateCounts();
        Refresh();
    }

    private void ShowApplying()
    {
        if (Step == StageStep.Applying)
        {
            StatusLine = ApplyingText;
        }
    }

    private async Task KeepThenRunAsync(string feature, object snapshot)
    {
        _sending = true;
        Refresh();
        try
        {
            await _services.KeepDontAskAgainAsync(feature);
        }
        finally
        {
            _sending = false;
            Refresh();
        }

        if (!IsOpen || Step != StageStep.Consent || !ReferenceEquals(_waitingSnapshot, snapshot))
        {
            Refresh();
            return;
        }

        ReadBlock();
        if (BlockReason.Length > 0 || _services.CurrentAssistant != _askedFor)
        {
            LeaveBeforeSending();
            return;
        }

        StopAsking();
        StartRun(snapshot);
    }

    private void ShowProgress(int number, string sentence)
    {
        bool live = (number == _live && Step == StageStep.Running && !IsStopping) || (number == _sideLive && IsSideRunning);
        if (live && IsOpen)
        {
            StatusLine = sentence;
        }
    }

    private void ShowReview(StageReview review, bool stoppedEarly)
    {
        DropReview();
        foreach (UseRow row in review.Rows)
        {
            row.PropertyChanged += OnRowChanged;
        }

        _reviewStoppedEarly = stoppedEarly;
        Review = review;
        Step = StageStep.Review;
        string line = review.Line ?? (review.Rows.Count == 0 && !stoppedEarly ? Texts.NothingFound : string.Empty);
        string stopped = !stoppedEarly ? string.Empty : _stoppedBecause.Length > 0 ? StoppedEarlyStart + _stoppedBecause : Texts.StoppedEarly;

        // A run refused by the gate just before the gate's own change arrived
        // here has said the same reason in its line already.
        if (_stoppedBecause.Length > 0 && line.Contains(_stoppedBecause, StringComparison.Ordinal))
        {
            stopped = string.Empty;
        }

        review.StoppedLine = stopped;
        StatusLine = string.Join(" ", new[] { stopped, line }.Where(text => text.Length > 0));
        UpdateCounts();
        Refresh();
    }

    private void DropReview()
    {
        if (Review is null)
        {
            return;
        }

        foreach (UseRow row in Review.Rows)
        {
            row.PropertyChanged -= OnRowChanged;
        }

        Review = null;
        ReturnRow = null;
        SelectedRow = null;
        SelectionLine = string.Empty;
        ApplyLabel = string.Empty;
        SummaryLine = string.Empty;
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(UseRow.IsChecked))
        {
            UpdateCounts();
            Refresh();
        }
    }

    private void UpdateCounts()
    {
        if (Review is not { } review)
        {
            return;
        }

        int count = CheckedCount;
        int usable = review.Rows.Count(row => row.CanUse);
        SelectionLine = count.ToString(CultureInfo.CurrentCulture) + " of " + usable.ToString(CultureInfo.CurrentCulture) + " selected";
        ApplyLabel = Texts.ApplyLabel(count);
        SummaryLine = review.Summarise();
    }

    private void CancelSideRun()
    {
        _sideCancel?.Cancel();
        _sideLive = 0;
        IsSideRunning = false;
    }

    private void Shut(string? notice)
    {
        IsOpen = false;
        _ticker.Stop();
        _applyingHint.Stop();
        _services.Changed -= OnServicesChanged;
        _adapter.InputChanged -= OnInputChanged;
        _ticker.Tick -= OnTick;
        Refresh();
        Closed?.Invoke(this, new StageClosedEventArgs(notice));
    }

    private void StopClock()
    {
        Elapsed = _ticker.Now - _startStamp;
        _ticker.Stop();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (IsOpen && _live != 0 && !_hidden)
        {
            Elapsed = _ticker.Now - _startStamp;
        }
    }

    // A gate that no longer allows the service stops the run going on (or the
    // side run), as the person's Stop does: the request on its way is given
    // up, and what was found is kept or dropped by the adapter's rule, with
    // the gate's reason in its place.
    private void OnServicesChanged(object? sender, EventArgs e)
    {
        ReadBlock();
        if (_adapter.AssistantFeature is not null)
        {
            ReadInput(); // it names the service it would send to
        }

        Refresh();
        if (InConsent && (BlockReason.Length > 0 || _services.CurrentAssistant != _askedFor))
        {
            LeaveBeforeSending();
        }
        else if (BlockReason.Length > 0)
        {
            StopRunning(BlockReason);
        }
    }

    private void OnInputChanged(object? sender, EventArgs e)
    {
        ReadInput();
        Refresh();
    }

    private void ReadBlock() =>
        BlockReason = _adapter.ServiceId is { } serviceId ? _services.BlockReason(serviceId) ?? string.Empty : string.Empty;

    private void ReadInput()
    {
        InputProblems = _adapter.CheckInput();
        OnPropertyChanged(nameof(RunLabel));
        OnPropertyChanged(nameof(WhatIsSent));
    }

    private void Refresh()
    {
        OnPropertyChanged(nameof(CanRun));
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(Lead));
        OnPropertyChanged(nameof(CloseLabel));
        RunCommand.NotifyCanExecuteChanged();
        SendCommand.NotifyCanExecuteChanged();
        CancelBeforeSendingCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
        ApplyCommand.NotifyCanExecuteChanged();
        BackCommand.NotifyCanExecuteChanged();
        CloseCommand.NotifyCanExecuteChanged();
        SelectAllCommand.NotifyCanExecuteChanged();
        SelectNoneCommand.NotifyCanExecuteChanged();
    }

    // The interface thread's context, captured when a run starts: the
    // progress sentences and the run's end come back through it.
    private static SynchronizationContext InterfaceContext() =>
        SynchronizationContext.Current
        ?? throw new InvalidOperationException("A Stage runs from the interface thread, whose context brings its results back.");

    private enum RunEndKind
    {
        Found,
        Stopped,
        Failed,
    }

    private readonly record struct RunEnd(RunEndKind Kind, object? Result, string Words)
    {
        public static RunEnd Stopped => new(RunEndKind.Stopped, null, string.Empty);

        public static RunEnd Found(object result) => new(RunEndKind.Found, result, string.Empty);

        public static RunEnd Failed(string words) => new(RunEndKind.Failed, null, words);
    }
}
