using System.Globalization;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.Stage.Adapters;

// Look Up Facts (#87; build issue #431, build 16, JOURNALFACTS; target map
// row 77): looks one journal up in OpenAlex and DOAJ, shows what was found
// beside what its record holds, and saves what the person keeps. Today's
// window (Forms\JournalFactsForm.vb), in today's words, order and rules, as a
// stage: a journal with an ISSN is looked up by it; one without is first
// found in OpenAlex by name, and the journal picked is looked up; every
// change is a row, checked as today (a value the person typed is shown and
// never replaced); and Save applies the checked rows, stamps the facts found
// again as checked now, and saves the journal library at once.
//
// What is new: the box that says what will be sent; and the changes are
// planned again from the record as it is when Save is pressed.
public sealed class LookUpFactsStage : StageAdapter<LookUpFactsRequest, LookUpFactsFound>
{
    // The window's title and buttons (JournalFactsForm.vb:54, 257, 259, 409).
    public const string Title = "Look Up Journal Facts";
    public const string RunText = "Look Up";
    public const string SaveText = "Save";
    public const string CancelText = "Cancel";

    // Its introductions (:236-251), after the journal's name.
    public const string NoName = "this journal";
    public const string SeeFirst = "You'll see what was found before anything is saved. Empty fields are filled; nothing you entered is replaced.";
    public const string NoIssnYet = " has no ISSN yet, so first find it in OpenAlex by name. PaperRoute sends only the name you type, and then the ISSNs, or the OpenAlex id, of the journal you pick.";
    public const string PickThenLookUp = "Pick the journal from the list, then choose Look Up. You'll see what was found before anything is saved.";

    // The search by name (:253, 274-316). There is no Edit... button now:
    // the ISSNs are a box of the journal's panel.
    public const string ChooseFind = "Choose Find to search OpenAlex.";
    public const string TypeTheName = "Type the journal's name, then choose Find.";
    public const string Searching = "Searching OpenAlex...";
    public const string NoneFound = "OpenAlex found no journal by that name. Check the spelling, or add the journal's ISSN in its ISSNs box and look it up by ISSN.";
    public const string PickOne = "Pick the journal, then choose Look Up. Journals with the same name are told apart by publisher and ISSN.";
    public const string NonePicked = "No journal is picked.";
    public const string SearchStopped = "The search was stopped.";

    // The lookup (:340-372).
    public const string LookingUp = "Looking up in OpenAlex and DOAJ...";
    public const string LookupStopped = "The lookup was stopped. Nothing was changed.";
    public const string NothingWasChanged = " Nothing was changed.";
    public const string IndexesName = "the journal indexes";
    public const string SearchName = "OpenAlex";

    // The preview (:375-411, 216-222).
    public const string AllMatches = "Everything found matches what's saved. Save marks the facts as checked today.";
    public const string CheckedRowsFill = "Checked rows fill empty fields and refresh looked-up facts. Nothing you entered is replaced.";
    public const string YoursIsKept = "Your own value is kept. To use the one found, change it in the journal's fields.";

    // The record left the library while the panel was open.
    public const string Gone = "This journal is no longer in the journal library.";

    // The longest value a row shows whole: as long as a fact the library keeps
    // (JournalFactsService.Normalize). Today's list showed the whole value in
    // the row's tooltip (:388), and a person sees what Save would keep.
    private const int LongestValue = 500;

    private readonly ILibrarySession _session;
    private readonly JournalSaveDoor _door;
    private readonly Func<IJournalFactsSource> _source;
    private readonly Guid _journalId;
    private readonly StageTexts _texts;
    private readonly StageTexts _searchTexts;
    private StageViewModel? _machine;
    private bool _searching;

    // source gives where a lookup asks: OpenAlex and DOAJ through the core's
    // guarded client, as today (JournalLibraryForm.vb:717); tests give a
    // source of their own.
    public LookUpFactsStage(ILibrarySession session, Guid journalId, JournalSaveDoor door, Func<IJournalFactsSource>? source = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(door);
        _session = session;
        _journalId = journalId;
        _door = door;
        _source = source ?? (static () => new OnlineJournalFactsSource());

        JournalRecord? journal = Current();
        string name = journal?.Name is { } given && !string.IsNullOrWhiteSpace(given) ? given.Trim() : NoName;
        IReadOnlyList<string> issns = IssnsOf(journal);
        if (issns.Count == 0)
        {
            Search = new LookUpFactsSearch(journal?.Name?.Trim() ?? string.Empty, FindAsync);
            Search.Changed += (_, _) => OnInputChanged();
        }

        string lead = issns.Count > 0
            ? "PaperRoute will look up " + name + " in OpenAlex and DOAJ, two open indexes, and send them only its ISSN (" + string.Join(", ", issns.Take(2)) + "), and any other ISSN OpenAlex lists for it."
                + Environment.NewLine + Environment.NewLine + SeeFirst
            : name + NoIssnYet + Environment.NewLine + Environment.NewLine + PickThenLookUp;
        _texts = TextsWith(lead, LookupStopped);
        _searchTexts = TextsWith(lead, SearchStopped);
    }

    // The name search of a journal without an ISSN; null for one that has one.
    public LookUpFactsSearch? Search { get; }

    // While a search runs, Stop says that the search was stopped (:306).
    public override StageTexts Texts => _searching ? _searchTexts : _texts;

    public override string? ServiceId => OnlineServiceCatalog.JournalFacts;

    public override object? InputPart => Search;

    // The machine of the panel this adapter is shown in: the search by name
    // is its side run. Given by the place that opens the panel.
    public void Attach(StageViewModel machine)
    {
        ArgumentNullException.ThrowIfNull(machine);
        _machine = machine;
    }

    public override IReadOnlyList<FieldProblem> CheckInput() =>
        Current() is null ? [new FieldProblem(Title, Gone)]
        : Search is null || Search.Picked is not null ? []
        : [new FieldProblem(LookUpFactsSearch.ListName, Search.HasMatches ? NonePicked : ChooseFind)];

    // Exactly what goes out (JournalFactsClients.vb: OpenAlex by ISSN or id,
    // then DOAJ by ISSN; a search by the name typed), with the gate's user
    // agent and, to OpenAlex only, the person's OpenAlex key when one is
    // stored. The key is not read here: reading it is the worker's.
    public override string WhatIsSent()
    {
        const string With = " With each request goes PaperRoute's name, version, and web address, and to OpenAlex your OpenAlex key if you added one in Settings. Nothing else about you, and nothing else from your library, is sent.";
        const string To = "To OpenAlex (api.openalex.org) and DOAJ (doaj.org): ";
        if (Search is null)
        {
            IReadOnlyList<string> issns = IssnsOf(Current());
            return To + "this journal's ISSN (" + string.Join(", ", issns.Take(2)) + "), and any other ISSN OpenAlex lists for it." + With;
        }

        const string Find = "Find sends only the journal name you type, to OpenAlex (api.openalex.org). ";
        if (Search.Picked is not { } picked)
        {
            return Find + "Look Up then sends the ISSNs, or the OpenAlex id, of the journal you pick, to OpenAlex and DOAJ (doaj.org)." + With;
        }

        return Find + "Look Up sends, to OpenAlex and DOAJ (doaj.org), "
            + (picked.Issns.Count > 0
                ? "the ISSN of the journal you picked (" + string.Join(", ", picked.Issns.Take(2)) + "), and any other ISSN OpenAlex lists for it."
                : "the OpenAlex id of the journal you picked (" + picked.Id + ") to OpenAlex, and to DOAJ any ISSN OpenAlex lists for it.")
            + With;
    }

    // LookUpAsync's arguments (:332-338): the journal's own ISSNs, else the
    // picked journal's; the picked journal's OpenAlex id, else the record's.
    public override LookUpFactsRequest TakeSnapshot()
    {
        JournalRecord journal = Current() ?? throw new InvalidOperationException(Gone);
        LookUpFactsMatch? picked = Search?.Picked;
        return new LookUpFactsRequest(
            JournalFactsService.Clone(journal),
            Search is null ? IssnsOf(journal) : [.. picked?.Issns ?? []],
            picked?.Id ?? journal.OpenAlexId ?? string.Empty);
    }

    // On the worker, from the copy alone. One index failing leaves the
    // other's facts, with why in the plan's notes; a lookup that fails whole
    // says today's sentence and that nothing was changed (:363-371).
    public override async Task<LookUpFactsFound> RunAsync(LookUpFactsRequest snapshot, StageRunContext run)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(run);
        run.Progress(LookingUp);
        JournalFactsLookup lookup;
        try
        {
            lookup = await _source().LookupAsync(snapshot.Issns, snapshot.OpenAlexId, run.Cancel).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (run.Cancel.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new InvalidOperationException((FailureWords.For(ex, IndexesName) ?? ex.Message) + NothingWasChanged);
        }

        return new LookUpFactsFound(lookup, JournalFactsService.Plan(snapshot.Copy, lookup));
    }

    // ShowPreview (:375-411).
    public override StageReview ReviewOf(LookUpFactsFound result)
    {
        ArgumentNullException.ThrowIfNull(result);
        JournalFactsPlan plan = result.Plan;
        List<UseRow> rows =
        [
            .. plan.Changes.Select(change => new UseRow(
                LookUpFactsChange.Of(change),
                change.Field,
                canUse: change.CanApply,
                reason: change.CanApply ? string.Empty : YoursIsKept,
                startsChecked: change.Selected && change.CanApply,
                facts:
                [
                    new RowFact("Found", Shown(change.Found, "none")),
                    new RowFact("Now", Shown(change.Current, "empty")),
                    new RowFact("Source", change.Source),
                    new RowFact("What happens", change.WhatHappens),
                ])),
        ];

        bool answered = result.Lookup.DoajChecked || result.Lookup.OpenAlexChecked;
        string checkedOn = JournalFactCatalog.Attribution + " Checked " + result.Lookup.CheckedUtc.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.CurrentCulture) + ".";
        var said = new List<string>();
        if (rows.Count == 0 && answered)
        {
            said.Add(AllMatches);
        }

        said.AddRange(plan.Notes);
        if (plan.Unchanged > 0)
        {
            said.Add(plan.Unchanged.ToString(CultureInfo.CurrentCulture) + (plan.Unchanged == 1 ? " fact is unchanged." : " facts are unchanged."));
        }

        // Under the rows as today's footer; with no row, at the line's end.
        if (rows.Count == 0 && answered)
        {
            said.Add(checkedOn);
        }

        return new StageReview(result, rows, summary: _ => checkedOn)
        {
            Line = string.Join(" ", said),
            EndedEarly = !answered,
            AppliesWithNothingChecked = answered,
        };
    }

    // SaveChecked (:429-441) and the Journals window's save of what it
    // returned (JournalLibraryForm.vb:720-727), through the door.
    public override Task<StageOutcome> ApplyAsync(StageReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        var found = (LookUpFactsFound)review.Result;
        HashSet<LookUpFactsChange> chosen = [.. review.CheckedRows.Select(row => (LookUpFactsChange)row.Id)];
        return _door.ApplyAsync(_journalId, record =>
        {
            // Planned again from the record as it is now, so a value typed
            // since the lookup is shown the same care as one typed before it.
            JournalFactsPlan plan = JournalFactsService.Plan(record, found.Lookup);
            foreach (JournalFactChange change in plan.Changes)
            {
                change.Selected = change.CanApply && chosen.Contains(LookUpFactsChange.Of(change));
            }

            JournalFactsService.Apply(record, plan);
        });
    }

    // FindAsync (:271-316), as a side run of the machine: the name is taken
    // here and the journals of the search before are dropped (:286-287), so
    // that a search that fails or is stopped leaves none of them to pick; the
    // search runs on a worker and its failure is put into words there, and
    // what it found is shown here. The panel's one line says how
    // it went, as today's status line did.
    private async Task FindAsync()
    {
        if (_machine is not { } machine || Search is not { } search || search.IsSearching)
        {
            return;
        }

        string name = search.Name.Trim();
        if (name.Length == 0)
        {
            machine.StatusLine = TypeTheName;
            return;
        }

        Func<IJournalFactsSource> source = _source;
        _searching = true;
        search.IsSearching = true;
        search.Picked = null;
        search.Matches = [];
        try
        {
            await machine.SideRunAsync<IReadOnlyList<LookUpFactsMatch>>(
                name,
                async run =>
                {
                    run.Progress(Searching);
                    try
                    {
                        List<OpenAlexSourceMatch> matches = await source().SearchAsync((string)run.Snapshot, run.Cancel).ConfigureAwait(false);
                        return [.. (matches ?? []).Where(match => match is not null).Select(match => new LookUpFactsMatch(match))];
                    }
                    catch (OperationCanceledException) when (run.Cancel.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex) when (ex is not OutOfMemoryException)
                    {
                        throw new InvalidOperationException(FailureWords.For(ex, SearchName) ?? ex.Message);
                    }
                },
                matches =>
                {
                    search.Picked = null;
                    search.Matches = matches;
                    machine.StatusLine = matches.Count == 0 ? NoneFound : PickOne;
                });
        }
        finally
        {
            _searching = false;
            search.IsSearching = false;
        }
    }

    private StageTexts TextsWith(string lead, string stopped) => new(
        title: Title,
        runLabel: RunText,
        stopped: stopped,
        stoppedEarly: StageViewModel.StoppedEarlyStart + stopped,
        nothingFound: string.Empty,
        applyLabel: _ => SaveText,
        backLabel: "Back")
    {
        Lead = lead,
        ReviewLead = CheckedRowsFill,
        CloseLabel = CancelText,
    };

    // The journal as the session's library holds it now.
    private JournalRecord? Current() =>
        (_session.AuthorLibrary?.Journals ?? []).FirstOrDefault(journal => journal is not null && journal.Id == _journalId);

    private static IReadOnlyList<string> IssnsOf(JournalRecord? journal) =>
        journal is null ? [] : IssnService.NormalizeList(journal.Issns ?? []);

    private static string Shown(string? value, string none) =>
        string.IsNullOrEmpty(value) ? none
        : value.Length > LongestValue ? string.Concat(value.AsSpan(0, LongestValue - 3), "...")
        : value;
}

// What a lookup sends and plans from: a copy of the journal, the ISSNs to
// look up and the OpenAlex id to use when there is none.
public sealed record LookUpFactsRequest(JournalRecord Copy, IReadOnlyList<string> Issns, string OpenAlexId);

// What a lookup found, and what it would change in the copy.
public sealed record LookUpFactsFound(JournalFactsLookup Lookup, JournalFactsPlan Plan);

// One row of the review: a change, named by what tells it from the others.
public sealed record LookUpFactsChange(string Field, string Source, JournalFactChangeKind Kind, string Found)
{
    public static LookUpFactsChange Of(JournalFactChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        return new(change.Field ?? string.Empty, change.Source ?? string.Empty, change.Kind, change.Found ?? string.Empty);
    }
}
