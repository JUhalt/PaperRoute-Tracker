using PaperRoute.ViewModels.ManuscriptPage;

namespace PaperRoute.ViewModels.Stage;

// The typed base of every adapter (build 7's design, 2.3): the machine sees
// objects, an adapter sees its own snapshot and result types. The defaults
// are those of most surfaces: a network stage, no assistant, Stop discards,
// an Input step, a default button, no Select, no input part and no recording
// on arrival.
public abstract class StageAdapter<TSnapshot, TResult> : IStageAdapter
    where TSnapshot : notnull
    where TResult : notnull
{
    public abstract StageTexts Texts { get; }

    public abstract string? ServiceId { get; }

    public virtual string? AssistantFeature => null;

    public virtual StopKind Stop => StopKind.Discard;

    public virtual bool RunsOnOpen => false;

    public virtual bool RecordsOnArrival => false;

    public virtual bool HasDefaultButton => true;

    public virtual bool InputHasDefaultButton => HasDefaultButton;

    public virtual bool AppliesDuringSideRun => false;

    public virtual SelectAction? Select => null;

    public virtual object? InputPart => null;

    public virtual string RunLabel => Texts.RunLabel;

    public event EventHandler? InputChanged;

    public virtual IReadOnlyList<FieldProblem> CheckInput() => [];

    public abstract string WhatIsSent();

    public virtual string WhatIsSent(TSnapshot snapshot) => WhatIsSent();

    public abstract TSnapshot TakeSnapshot();

    public abstract Task<TResult> RunAsync(TSnapshot snapshot, StageRunContext run);

    public abstract StageReview ReviewOf(TResult result);

    public virtual string? InputNeeded(TResult result) => null;

    public abstract Task<StageOutcome> ApplyAsync(StageReview review);

    public virtual Task<StageOutcome> RecordOnArrivalAsync(StageReview review) =>
        throw new InvalidOperationException($"{GetType().Name} does not record on arrival.");

    object IStageAdapter.TakeSnapshot() => TakeSnapshot();

    string IStageAdapter.WhatIsSent(object snapshot) => WhatIsSent((TSnapshot)snapshot);

    async Task<object> IStageAdapter.RunAsync(StageRunContext run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return await RunAsync((TSnapshot)run.Snapshot, run).ConfigureAwait(false);
    }

    StageReview IStageAdapter.ReviewOf(object result) => ReviewOf((TResult)result);

    string? IStageAdapter.InputNeeded(object result) => InputNeeded((TResult)result);

    // For the input part: the input changed, so the machine checks it again.
    protected void OnInputChanged() => InputChanged?.Invoke(this, EventArgs.Empty);
}
