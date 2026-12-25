using PaperRoute.ViewModels.ManuscriptPage;

namespace PaperRoute.ViewModels.Stage;

// The small class that makes the one machine one surface (build 7's design,
// 2.3): its words, input, call to the core, review rows and apply. Adapters
// derive from StageAdapter<TSnapshot, TResult>, so none casts.
//
// An adapter may not own a step, a running flag, a timer, a Stop or a
// cancellation source; start work anywhere but RunAsync and the machine's
// SideRunAsync; read the session or a working copy inside RunAsync (rule 12);
// ask before sending or name the gate; write anything outside ApplyAsync,
// RecordOnArrivalAsync and its row and review actions, each through its door;
// or open a window. AdaptersKeepToTheirRules scans Stage/Adapters/ for the
// uses a line of code shows: Task.Run, the gate's name (OnlineAccess), the
// dispatcher, HttpClient, a message box, ShowDialog and a pragma that turns
// off every warning or the banned-API check. The rest (a session read in RunAsync, a timer or
// a cancellation source of its own) is for review and the machine's tests.
public interface IStageAdapter
{
    StageTexts Texts { get; }

    // The gate's service id ("crossref"); null for a stage that uses no
    // network (the imports).
    string? ServiceId { get; }

    // Set for the four assistant features, whose sends may ask Before
    // Sending first; null for every other stage.
    string? AssistantFeature { get; }

    StopKind Stop { get; }

    // Suggest a Starting Point: no Input step of its own (TS 19). Read by the
    // panel that hosts it (ST10).
    bool RunsOnOpen { get; }

    // Check for Publications only: it records its matches when its run ends,
    // also after a Stop, as today (PublicationCheckForm.vb:363-381). Rule 5;
    // OnlyCheckForPublicationsRecordsOnArrival fails for any other adapter.
    bool RecordsOnArrival { get; }

    // False for ORCID's review, which has no default button today (read by
    // the panel, ST5).
    bool HasDefaultButton { get; }

    // == Import Spreadsheet (#434, build 19, IMPORTSHEET) ==
    // Whether Enter in the Input step runs. The spreadsheet's column mapping
    // has no default button (ExcelMappingForm.vb), and the review after it has one.
    bool InputHasDefaultButton => HasDefaultButton;

    // == Find Journals (#422, build 7, FINDDOI) ==
    // True for Find Journals alone: Add to Shortlist stays on while a
    // journal's examples are read, as today (RefreshAddButton,
    // JournalSuggestionsForm.vb:563-569), and pressing it gives them up.
    bool AppliesDuringSideRun => false;

    // Null, or the select-all and select-none labels and filter (rule 14).
    SelectAction? Select { get; }

    // The adapter's input part, for its view (a StageListInput, or a part of
    // its own with a data template); null for none.
    object? InputPart { get; }

    // Run's label for the input as it is now ("Look Up 3 Manuscripts"); the
    // texts' own unless the adapter counts. Read again on InputChanged.
    string RunLabel { get; }

    // Raised on the interface thread when the input changed, so the machine
    // checks it again.
    event EventHandler? InputChanged;

    // What stops Run, each shown beside its field. FieldProblem is the frame's.
    IReadOnlyList<FieldProblem> CheckInput();

    // "What <Run label> will send": read only, shown in Input.
    string WhatIsSent();

    // == Before Sending (#422, build 7, ASSISTBASE) ==
    // Exactly what the run of this snapshot sends, for Before Sending: read
    // from the snapshot, so nothing changed since can differ from it.
    string WhatIsSent(object snapshot) => WhatIsSent();

    // On the interface thread when Run is pressed: copies of everything the
    // run needs (records through ManuscriptCloneService.CloneManuscript,
    // plain values for the rest). Rule 12.
    object TakeSnapshot();

    // On a worker, with run.Snapshot, run.Cancel and run.Progress only.
    Task<object> RunAsync(StageRunContext run);

    // On the interface thread, with the result RunAsync returned.
    StageReview ReviewOf(object result);

    // == Import Spreadsheet (#434, build 19, IMPORTSHEET) ==
    // On the interface thread, before ReviewOf: the panel's line when the run
    // found that it needs something from the person first, which the adapter's
    // input part now asks for (a workbook whose columns must be mapped); the
    // panel then goes to Input, not to a review. Null for every other run.
    string? InputNeeded(object result) => null;

    // On the interface thread, through its door only; only when the person
    // presses Apply (rule 5).
    Task<StageOutcome> ApplyAsync(StageReview review);

    // On the interface thread, through its door only, when a run of an
    // adapter that RecordsOnArrival has ended (rule 5's one exception).
    Task<StageOutcome> RecordOnArrivalAsync(StageReview review);
}
