using System.Collections.Concurrent;
using System.Threading.Channels;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.Stage;

// What a fake run copied when Run was pressed: the input as typed, and the
// titles of the session's records, read from clones (rule 12).
internal sealed record FakeSnapshot(string Input, IReadOnlyList<string> Titles);

// One review row a fake run finds.
internal sealed record FakeRowSpec(string Text, bool CanUse = true, bool StartsChecked = false, bool IsDuplicate = false, string Group = "", RowFact[]? Facts = null);

internal sealed record FakeResult(IReadOnlyList<FakeRowSpec> Rows, IReadOnlyList<string> Titles)
{
    public static FakeResult Of(params FakeRowSpec[] rows) => new(rows, []);
}

// An adapter the test drives (build 7's design, 5.1 ST2). Each run is a
// FakeRun that waits for the test's orders on its worker, so a test says
// when a run reports progress, finds, fails or waits for Stop, and nothing
// races the thread pool. It notes the thread of each call the machine makes.
internal sealed class FakeStageAdapter : StageAdapter<FakeSnapshot, FakeResult>
{
    public const string ServiceName = "fake-service";
    public const string InputField = "Input";
    public const string InputProblem = "Enter something to look up.";
    public const string NotUsable = "Already in the library.";

    public static readonly StageTexts FakeTexts = new(
        title: "Fake Lookup",
        runLabel: "Look Up",
        stopped: "The lookup was stopped. Nothing was changed.",
        stoppedEarly: "Stopped early: the lookup was stopped.",
        nothingFound: "Nothing was found.",
        applyLabel: count => count == 1 ? "Fill 1 Field" : $"Fill {count} Fields",
        backLabel: "Back");

    private readonly BlockingCollection<FakeRun> _started = [];
    private readonly ConcurrentQueue<FakeRun> _all = new();
    private readonly WatchedSession? _session;
    private string _input = "10.1000/example";

    public FakeStageAdapter(WatchedSession? session = null)
    {
        _session = session;
    }

    public string Input
    {
        get => _input;
        set
        {
            _input = value;
            OnInputChanged();
        }
    }

    public string? Service { get; set; } = ServiceName;

    public string? Feature { get; set; }

    public StopKind StopWith { get; set; } = StopKind.Discard;

    public bool Records { get; set; }

    public SelectAction? SelectWith { get; set; }

    // For the view's tests: an input part, a review's extra part and its own
    // line, and whether Enter has a button to press.
    public StageListInput? Part { get; set; }

    public object? Extra { get; set; }

    public string? Line { get; set; }

    public bool EnterPresses { get; set; } = true;

    // A broken adapter, for the snapshot rule's teeth: it reads the session
    // inside RunAsync.
    public bool TouchesTheSessionInRun { get; set; }

    // A broken adapter whose ReviewOf throws this.
    public Exception? ReviewFails { get; set; }

    public Func<StageReview, Task<StageOutcome>> Applies { get; set; } = _ => Task.FromResult(StageOutcome.Done("Filled 1 field."));

    public Func<StageReview, Task<StageOutcome>> RecordsWith { get; set; } = _ => Task.FromResult(StageOutcome.Done(null));

    // Row actions given to every row of a review; review actions to each review.
    public Func<IReadOnlyList<RowAction>> RowActions { get; set; } = () => [];

    public IReadOnlyList<ReviewAction> ReviewActions { get; set; } = [];

    public int SnapshotCalls { get; private set; }

    public int ApplyCalls { get; private set; }

    public int RecordCalls { get; private set; }

    public ConcurrentQueue<int> SnapshotThreads { get; } = new();

    public ConcurrentQueue<int> ReviewThreads { get; } = new();

    public int RunCalls => _all.Count;

    public override StageTexts Texts => FakeTexts;

    public override string? ServiceId => Service;

    public override string? AssistantFeature => Feature;

    public override StopKind Stop => StopWith;

    public override bool RecordsOnArrival => Records;

    public override SelectAction? Select => SelectWith;

    public override object? InputPart => Part;

    public override bool HasDefaultButton => EnterPresses;

    public override IReadOnlyList<FieldProblem> CheckInput() =>
        string.IsNullOrWhiteSpace(_input) ? [new FieldProblem(InputField, InputProblem)] : [];

    public override string WhatIsSent() => "The DOI " + _input;

    public override FakeSnapshot TakeSnapshot()
    {
        SnapshotCalls++;
        SnapshotThreads.Enqueue(Environment.CurrentManagedThreadId);
        IReadOnlyList<string> titles = _session is null
            ? []
            : [.. _session.Manuscripts.Select(record => ManuscriptCloneService.CloneManuscript(record).Title)];
        return new FakeSnapshot(_input, titles);
    }

    public override async Task<FakeResult> RunAsync(FakeSnapshot snapshot, StageRunContext run)
    {
        var fake = new FakeRun(snapshot, run, Environment.CurrentManagedThreadId, SynchronizationContext.Current);
        _all.Enqueue(fake);
        _started.Add(fake);
        FakeResult result = await fake.FollowOrdersAsync().ConfigureAwait(false);
        if (TouchesTheSessionInRun && _session is not null)
        {
            _ = _session.Manuscripts.Count;
        }

        return result;
    }

    public override StageReview ReviewOf(FakeResult result)
    {
        ReviewThreads.Enqueue(Environment.CurrentManagedThreadId);
        if (ReviewFails is { } fault)
        {
            throw fault;
        }

        UseRow[] rows = [.. result.Rows.Select(spec => new UseRow(
            id: spec.Text,
            text: spec.Text,
            canUse: spec.CanUse,
            reason: spec.CanUse ? string.Empty : NotUsable,
            startsChecked: spec.StartsChecked,
            facts: spec.Facts ?? [],
            status: spec.IsDuplicate ? "[Duplicate]" : string.Empty,
            group: spec.Group,
            actions: RowActions()))];
        return new StageReview(result, rows, Extra, actions: ReviewActions) { Line = Line };
    }

    public override Task<StageOutcome> ApplyAsync(StageReview review)
    {
        ApplyCalls++;
        return Applies(review);
    }

    public override Task<StageOutcome> RecordOnArrivalAsync(StageReview review)
    {
        RecordCalls++;
        return RecordsWith(review);
    }

    // The next run the machine started, once its RunAsync has begun on the
    // worker; the limit only bounds a failure.
    public FakeRun NextRun()
    {
        Assert.IsTrue(_started.TryTake(out FakeRun? run, StageMachineTests.Limit), "The machine started no run.");
        return run!;
    }
}

// One run of the fake adapter, on its worker. It does nothing until the test
// orders it; each order runs on a worker (the channel never continues on the
// test's thread), and a returned result ends the run.
internal sealed class FakeRun
{
    private readonly Channel<Func<StageRunContext, Task<FakeResult?>>> _orders =
        Channel.CreateUnbounded<Func<StageRunContext, Task<FakeResult?>>>(new UnboundedChannelOptions { SingleReader = true, AllowSynchronousContinuations = false });

    public FakeRun(FakeSnapshot snapshot, StageRunContext run, int thread, SynchronizationContext? context)
    {
        Snapshot = snapshot;
        Run = run;
        Thread = thread;
        Context = context;
    }

    public FakeSnapshot Snapshot { get; }

    public StageRunContext Run { get; }

    // The thread RunAsync began on, and the context it had there.
    public int Thread { get; }

    public SynchronizationContext? Context { get; }

    // Says a progress sentence on the worker; the task ends once it was said.
    public Task Progress(string sentence)
    {
        var said = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Order(run =>
        {
            run.Progress(sentence);
            said.SetResult();
            return Task.FromResult<FakeResult?>(null);
        });
        return said.Task;
    }

    public void Finish(FakeResult result) => Order(_ => Task.FromResult<FakeResult?>(result));

    // The run fails with error, on its worker.
    public void Fail(Exception error) => Order(_ => throw error);

    // Waits for Stop's cancellation; then ends with what was found so far,
    // as a keep-found stage does, or with the cancellation when partial is
    // null.
    public void FinishWhenStopped(FakeResult? partial) => Order(async run =>
    {
        try
        {
            await Task.Delay(Timeout.Infinite, run.Cancel).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (partial is not null)
        {
            return partial;
        }

        return partial;
    });

    internal async Task<FakeResult> FollowOrdersAsync()
    {
        while (true)
        {
            Func<StageRunContext, Task<FakeResult?>> order = await _orders.Reader.ReadAsync().ConfigureAwait(false);
            FakeResult? result = await order(Run).ConfigureAwait(false);
            if (result is not null)
            {
                return result;
            }
        }
    }

    private void Order(Func<StageRunContext, Task<FakeResult?>> order) =>
        Assert.IsTrue(_orders.Writer.TryWrite(order), "The fake run took no order.");
}
