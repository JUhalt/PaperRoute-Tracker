using System.Globalization;
using ManuscriptPipeline;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.Stage.Adapters;

// Find Journals (#88; build issue #422, build 7, FINDDOI; target map row 71):
// journals that recently published articles mentioning keywords the person
// reviews first, each with its evidence, and a way to add the chosen ones to
// the manuscript's shortlist as Considering. Today's window
// (Forms\JournalSuggestionsForm.vb) and the page's part after it
// (EditManuscriptForm.vb:2143-2196), in today's words and rules, as a stage:
// the keywords of the manuscript checked and phrases of its title unchecked;
// one more keyword added by hand; every or any keyword; three, five or ten
// years; the request in words and its exact web address before anything is
// sent; Search, which after a busy answer waits the time OpenAlex asked for;
// the journals with their matches, share, access and the person's own
// history; up to three example articles of the journal the keyboard is on,
// read when first needed; and Add N to Shortlist, into the working copy,
// where the page's Save keeps it.
//
// What is not carried over: sorting by a column (the stage's list has none);
// the journals come most matches first, as today's list opens.
public sealed class FindJournalsStage : StageAdapter<JournalSuggestionRequest, FoundJournals>
{
    // The window's title, its introduction, its button on the shortlist card
    // and the button's tip (JournalSuggestionsForm.vb:120, 355-356;
    // EditManuscriptForm.vb:1887, 1891).
    public const string Title = "Journals That Publish Work Like This";
    public const string OpenText = "Find Journals...";
    public const string OpenTip = "Find journals that recently published articles mentioning keywords you review, using OpenAlex, an open index.";
    public const string Introduction =
        "PaperRoute looks in OpenAlex, an open index of published research, for recent journal articles that mention the keywords you check, and groups them by journal. " +
        "Only the keywords you check are sent: never the abstract, notes, or files.";

    // The search (:426, 433, 443, 464).
    public const string Searching = "Searching OpenAlex...";
    public const string StoppedText = "The search was stopped. Nothing was changed.";
    public const string NothingChanged = " Nothing was changed.";
    public const string NoKeyword = "Check at least one keyword.";

    // The evidence (:318, 498, 516-518, 537).
    public const string ListName = "Journals that published matching articles";
    public const string NoJournals = "No journals found for these keywords. Try fewer keywords, match any keyword, or search more years.";
    public const string OnShortlist = "On your shortlist";
    public const string InLibrary = "In your Journal Library";
    public const string TotalsNotLoaded = "Totals couldn't be loaded: ";
    public const string DetailsNotLoaded = "Journal details couldn't be loaded: ";
    public const string ExamplesNotLoaded = "Examples couldn't be loaded: ";

    // The examples (:616, 648, 671).
    public const string LoadingExamples = "Loading recent matching articles...";
    public const string NoExamples = "No example articles to show.";

    // Every journal checked is on the shortlist by now: today's window
    // closed without a word then; the panel stays and says so.
    public const string NothingAdded = "Nothing was added: each journal you checked is on the shortlist now.";

    private static readonly StageTexts s_texts = new(
        title: Title,
        runLabel: "Search",
        stopped: StoppedText,
        stoppedEarly: StoppedText,
        nothingFound: NoJournals,
        applyLabel: AddLabel,
        backLabel: "Back")
    {
        Lead = Introduction,
        CloseLabel = "Cancel",
        ReviewListName = ListName,
    };

    private readonly ManuscriptCopyDoor _door;
    private readonly Func<IJournalSuggestionsSource> _source;
    private readonly Func<DateTimeOffset> _now;
    private readonly Func<Uri, Task<bool>> _openLink;
    private StageTexts _texts = s_texts;

    // Until when Search waits after a busy answer, in UTC ticks; 0 for no
    // wait. Written on the worker that got the answer, read on the interface
    // thread once the run has ended.
    private long _waitUntil;
    private bool _loadingExamples;

    // source gives where the search asks: OpenAlex through the core's guarded
    // client under Find journals' own switch, as today
    // (EditManuscriptForm.vb:2174); tests give a source of their own. now is
    // the clock of the wait after a busy answer, and openLink opens an
    // example article as the page opens every link.
    public FindJournalsStage(
        ManuscriptCopyDoor door,
        Func<DateTimeOffset> now,
        Func<Uri, Task<bool>> openLink,
        Func<IJournalSuggestionsSource>? source = null,
        DateTime? today = null)
    {
        ArgumentNullException.ThrowIfNull(door);
        ArgumentNullException.ThrowIfNull(now);
        ArgumentNullException.ThrowIfNull(openLink);
        _door = door;
        _now = now;
        _openLink = openLink;
        _source = source ?? (static () => new OnlineJournalSuggestionsSource());

        // The title as the page has it and the manuscript's keywords
        // (EditManuscriptForm.vb:2174); never the abstract, notes or files.
        Manuscript paper = door.Working;
        Input = new FindJournalsInput(paper.Title ?? string.Empty, paper.Metadata?.Keywords ?? [], today ?? CoreClock.Now.Date);
        Input.Changed += (_, _) => OnInputChanged();
    }

    public FindJournalsInput Input { get; }

    public override StageTexts Texts => _texts;

    public override string? ServiceId => OnlineServiceCatalog.JournalSuggestions;

    public override object? InputPart => Input;

    public override bool AppliesDuringSideRun => true;

    // Search waits after a busy answer (IsWaiting, :454-456).
    public bool IsWaiting => SecondsLeft > 0;

    private int SecondsLeft
    {
        get
        {
            long until = Interlocked.Read(ref _waitUntil);
            return until == 0 ? 0 : Math.Max(0, (int)Math.Ceiling((new DateTimeOffset(until, TimeSpan.Zero) - _now()).TotalSeconds));
        }
    }

    // "Search", or "Search (12)" while it waits (RefreshWait, :459-474).
    public override string RunLabel =>
        SecondsLeft is > 0 and int seconds ? "Search (" + seconds.ToString(CultureInfo.CurrentCulture) + ")" : Texts.RunLabel;

    // The wait's clock moved: the label counts down, and Search comes back
    // when the wait is over.
    public void ReadClock()
    {
        if (Interlocked.Read(ref _waitUntil) != 0 && SecondsLeft == 0)
        {
            Interlocked.Exchange(ref _waitUntil, 0);
        }

        OnInputChanged();
    }

    public override IReadOnlyList<FieldProblem> CheckInput()
    {
        if (JournalSuggestionService.CleanKeywords(Input.Request()).Count == 0)
        {
            return [new FieldProblem(FindJournalsInput.KeywordsName, NoKeyword)];
        }

        // Today the button alone says it ("Search (12)"); here what stops
        // Search is said beside it, as every stage does.
        return SecondsLeft is > 0 and int seconds
            ? [new FieldProblem("Search", "OpenAlex asked PaperRoute to wait: Search is back in "
                + seconds.ToString(CultureInfo.CurrentCulture) + (seconds == 1 ? " second." : " seconds."))]
            : [];
    }

    // RefreshRequest (:389-399): today's request line, and what goes with it.
    public override string WhatIsSent()
    {
        JournalSuggestionRequest request = Input.Request();
        return JournalSuggestionService.CleanKeywords(request).Count == 0
            ? string.Empty
            : Input.RequestLine + Environment.NewLine
                + "With it goes PaperRoute's name, version, and web address, and your OpenAlex key if you added one in Settings. Nothing else from your library is sent.";
    }

    public override JournalSuggestionRequest TakeSnapshot() => Input.Request();

    // SearchAsync (:411-452), on the worker, from the request alone. A
    // failure is put into words here, where the key store may be read, with
    // today's ending; a busy answer that is not the daily allowance starts
    // the wait.
    public override async Task<FoundJournals> RunAsync(JournalSuggestionRequest snapshot, StageRunContext run)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(run);
        run.Progress(Searching);
        try
        {
            IJournalSuggestionsSource source = _source();
            JournalSuggestionsResult result = await source.SearchAsync(snapshot, run.Cancel).ConfigureAwait(false);
            var found = new FoundJournals(result, source);
            if (result.ExamplesBusy is { } busy)
            {
                found.NoteBusy(FailureWords.For(busy, "OpenAlex") ?? busy.Message, WaitAfter(busy));
            }

            return found;
        }
        catch (OperationCanceledException) when (run.Cancel.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is OnlineServiceBlockedException or HttpRequestException or OperationCanceledException or InvalidOperationException or ArgumentException)
        {
            if (ex is OnlineServiceBusyException { DailyAllowanceUsed: false } busy)
            {
                Interlocked.Exchange(ref _waitUntil, (_now() + (busy.RetryAfter ?? TimeSpan.FromMinutes(1))).UtcTicks);
            }

            throw new FindJournalsFailure((FailureWords.For(ex, "OpenAlex") ?? ex.Message) + NothingChanged);
        }
    }

    // NoteExamplesBusy (:652-655): no examples request until OpenAlex's wait
    // is over; a used daily allowance waits for the next day (UTC).
    private DateTimeOffset WaitAfter(OnlineServiceBusyException busy)
    {
        DateTimeOffset now = _now();
        return busy.DailyAllowanceUsed
            ? new DateTimeOffset(now.UtcDateTime.Date.AddDays(1), TimeSpan.Zero)
            : now + (busy.RetryAfter ?? TimeSpan.FromMinutes(1));
    }

    // ShowEvidence (:478-531) and CreateItem (:533-553), with the page's
    // "Yours" column (EditManuscriptForm.vb:2156-2172), from the copy as it is.
    public override StageReview ReviewOf(FoundJournals result)
    {
        ArgumentNullException.ThrowIfNull(result);
        JournalSuggestionsResult found = result.Result;
        Manuscript paper = _door.Working;
        List<JournalRecord> library = [.. (_door.Library.Journals ?? []).Where(journal => journal is not null)];
        LibraryStatistics statistics = RouteAnalyticsService.ForLibrary(_door.LibraryManuscripts, CoreClock.Now.Date, library);
        CultureInfo culture = CultureInfo.CurrentCulture;

        List<UseRow> rows =
        [
            .. from journal in found.Journals.Where(item => item is not null)
                   .OrderByDescending(item => item.MatchingArticles).ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
               let onShortlist = JournalShortlistService.FindFound(paper, journal.Name, journal.Issns, journal.OpenAlexId, library) is not null
               select new UseRow(
                   journal,
                   journal.Name ?? string.Empty,
                   canUse: !onShortlist,
                   reason: onShortlist ? OnShortlist : string.Empty,
                   facts: FactsOf(journal, culture),
                   status: onShortlist ? string.Empty : YoursFor(journal, statistics, library))
               {
                   Detail = ExamplesOf(journal),
               },
        ];

        string since = found.Request.SinceDate.ToString("MMM d, yyyy", culture);
        _texts = s_texts with
        {
            ReviewLead = "Journals that published articles mentioning " + JournalSuggestionService.SearchText(found.Request) + " since " + since
                + ", most matches first. Check the ones to add to the shortlist as Considering.",
        };

        List<string> notes = [];
        if (!string.IsNullOrEmpty(found.TotalsError))
        {
            notes.Add(TotalsNotLoaded + found.TotalsError);
        }

        if (!string.IsNullOrEmpty(found.DetailsError))
        {
            notes.Add(DetailsNotLoaded + found.DetailsError);
        }

        if (!string.IsNullOrEmpty(found.ExamplesError))
        {
            notes.Add(ExamplesNotLoaded + found.ExamplesError);
        }

        string footer = JournalSuggestionService.Footnote + " Data from OpenAlex (CC0), " + found.RetrievedUtc.ToLocalTime().ToString("MMM d, yyyy", culture) + ".";
        return new StageReview(result, rows, notes.Count == 0 ? null : new FindJournalsNotes(string.Join(Environment.NewLine, notes)), _ => footer)
        {
            Line = notes.Count == 0 ? null : string.Join(" ", notes),

            // Back is offered with no journal found, as today, to try other keywords.
            EndedEarly = rows.Count == 0,
        };
    }

    private static List<RowFact> FactsOf(JournalSuggestion journal, CultureInfo culture)
    {
        List<RowFact> facts = [];
        if (!string.IsNullOrWhiteSpace(journal.Publisher))
        {
            facts.Add(new RowFact("Publisher", journal.Publisher.Trim()));
        }

        facts.Add(new RowFact("Matching articles", journal.MatchingArticles.ToString("N0", culture)));
        facts.Add(new RowFact("Of all its articles", JournalSuggestionService.ShareText(journal)));
        facts.Add(new RowFact("Open access and listed fee", JournalSuggestionService.AccessText(journal)));
        return facts;
    }

    // "Submitted 2×, last 2024", else "In your Journal Library", else nothing.
    private static string YoursFor(JournalSuggestion journal, LibraryStatistics statistics, List<JournalRecord> library)
    {
        JournalRecord? record = JournalShortlistService.LibraryRecordFor(journal.Name, journal.Issns, library);
        JournalHistory? history = RouteAnalyticsService.FindHistory(statistics, record?.Name ?? journal.Name, record?.Id);
        return history is { Count: > 0 }
            ? "Submitted " + history.Count.ToString(CultureInfo.CurrentCulture) + "×, last " + history.LastSubmitted.Year.ToString(CultureInfo.InvariantCulture)
            : record is not null ? InLibrary
            : string.Empty;
    }

    private JournalExamples ExamplesOf(JournalSuggestion journal)
    {
        var examples = new JournalExamples(journal.Name ?? string.Empty, _openLink);
        if (journal.ExamplesLoaded)
        {
            examples.Show(journal.Examples);
        }

        return examples;
    }

    // ShowExamplesAsync (:606-649), for the row the keyboard is on: the
    // examples read with the search show at once; the others are asked for
    // as a side run of the panel, one at a time, and none while OpenAlex
    // asked PaperRoute to wait. The place calls this when the row changes.
    public async Task ShowExamplesAsync(StageViewModel panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        if (_loadingExamples)
        {
            // The one being read looks at the row again when it ends.
            if (panel.SelectedRow is { Id: JournalSuggestion { ExamplesLoaded: false }, Detail: JournalExamples waiting })
            {
                waiting.Say(LoadingExamples);
            }

            return;
        }

        _loadingExamples = true;
        try
        {
            while (panel.IsOpen && panel.Review?.Result is FoundJournals found && panel.SelectedRow is { Id: JournalSuggestion journal, Detail: JournalExamples part })
            {
                if (journal.ExamplesLoaded)
                {
                    part.Show(journal.Examples);
                    return;
                }

                if (found.ExamplesBusyUntil > _now())
                {
                    part.Say(ExamplesNotLoaded + found.ExamplesBusyWords);
                    return;
                }

                part.Say(LoadingExamples);
                ExamplesAnswer? answer = null;
                bool ran = await panel.SideRunAsync(
                    new ExamplesAsk(found.Source, found.Result.Request, journal.OpenAlexId),
                    run => LoadExamplesAsync((ExamplesAsk)run.Snapshot, run.Cancel),
                    result => answer = result);
                if (!ran || answer is null)
                {
                    // Stopped, or the gate no longer allows the service: neither
                    // this journal nor the one the keyboard went to meanwhile
                    // is being read any more. After Back and another search the
                    // journal selected now is of the new review, and is read.
                    string why = panel.BlockReason.Length > 0 ? ExamplesNotLoaded + panel.BlockReason : string.Empty;
                    part.Say(why);
                    if (panel.Review is { } review && !ReferenceEquals(review.Result, found))
                    {
                        continue;
                    }

                    if (panel.SelectedRow is { Id: JournalSuggestion { ExamplesLoaded: false }, Detail: JournalExamples waiting })
                    {
                        waiting.Say(why);
                    }

                    return;
                }

                if (answer.Words is null)
                {
                    journal.Examples = [.. answer.Examples];
                    journal.ExamplesLoaded = true;
                    part.Show(journal.Examples);
                }
                else
                {
                    if (answer.BusyUntil is { } until)
                    {
                        found.NoteBusy(answer.Words, until);
                    }

                    part.Say(ExamplesNotLoaded + answer.Words);
                    if (ReferenceEquals(panel.SelectedRow?.Id, journal))
                    {
                        return;
                    }
                }
            }
        }
        finally
        {
            _loadingExamples = false;
        }
    }

    // On the worker: the examples, or why not, in words.
    private async Task<ExamplesAnswer> LoadExamplesAsync(ExamplesAsk ask, CancellationToken cancel)
    {
        try
        {
            List<EvidenceExample> examples = await ask.Source.ExamplesAsync(ask.Request, ask.OpenAlexId, cancel).ConfigureAwait(false);
            return new ExamplesAnswer([.. (examples ?? []).Where(example => example is not null)], null, null);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is OnlineServiceBlockedException or HttpRequestException or OperationCanceledException or InvalidOperationException)
        {
            return new ExamplesAnswer([], FailureWords.For(ex, "OpenAlex") ?? ex.Message, ex is OnlineServiceBusyException busy ? WaitAfter(busy) : null);
        }
    }

    // RefreshAddButton (:563-569).
    private static string AddLabel(int count) =>
        count == 1 ? "Add 1 to Shortlist"
        : count == 0 ? "Add Checked to Shortlist"
        : "Add " + count.ToString(CultureInfo.CurrentCulture) + " to Shortlist";

    // The page's part after the window (EditManuscriptForm.vb:2182-2196):
    // each journal checked joins the shortlist as Considering with its
    // evidence, unless it is on the shortlist by now.
    public override Task<StageOutcome> ApplyAsync(StageReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        var found = (FoundJournals)review.Result;
        List<JournalSuggestion> chosen = [.. review.CheckedRows.Select(row => (JournalSuggestion)row.Id)];
        List<JournalRecord> library = [.. (_door.Library.Journals ?? []).Where(journal => journal is not null)];
        int added = 0;
        string whyNot = _door.Apply(working =>
        {
            foreach (JournalSuggestion journal in chosen)
            {
                (JournalCandidate candidate, bool created) = JournalShortlistService.AddFound(working, journal.Name, journal.Issns, journal.OpenAlexId, library);
                if (created)
                {
                    candidate.Evidence = JournalSuggestionService.EvidenceFor(journal, found.Result);
                    added++;
                }
            }
        });
        return Task.FromResult(
            whyNot.Length > 0 ? StageOutcome.Refused(whyNot)
            : added == 0 ? StageOutcome.Refused(NothingAdded)
            : StageOutcome.Done(Added(added)));
    }

    // Today's line (EditManuscriptForm.vb:2192-2195).
    public static string Added(int count) =>
        (count == 1 ? "Added 1 journal" : "Added " + count.ToString(CultureInfo.CurrentCulture) + " journals")
        + " to the shortlist as Considering. Save the manuscript page to keep " + (count == 1 ? "it." : "them.");

    // A search's failure in today's words, which the machine shows as they are.
    private sealed class FindJournalsFailure(string words) : Exception(words);

    private sealed record ExamplesAsk(IJournalSuggestionsSource Source, JournalSuggestionRequest Request, string OpenAlexId);

    private sealed record ExamplesAnswer(IReadOnlyList<EvidenceExample> Examples, string? Words, DateTimeOffset? BusyUntil);
}

// What a search found: OpenAlex's answer and where it came from, for the
// examples read later; and, once OpenAlex asked PaperRoute to wait before
// more examples, until when and in which words.
public sealed class FoundJournals
{
    public FoundJournals(JournalSuggestionsResult result, IJournalSuggestionsSource source)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(source);
        Result = result;
        Source = source;
    }

    public JournalSuggestionsResult Result { get; }

    public IJournalSuggestionsSource Source { get; }

    public string ExamplesBusyWords { get; private set; } = string.Empty;

    public DateTimeOffset ExamplesBusyUntil { get; private set; } = DateTimeOffset.MinValue;

    internal void NoteBusy(string words, DateTimeOffset until)
    {
        ExamplesBusyWords = words;
        ExamplesBusyUntil = until;
    }
}
