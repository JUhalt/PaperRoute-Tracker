using System.Globalization;
using System.Text.Json;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.Stage.Adapters;

// Fill Blanks from Crossref (#61; build issue #422, build 7, ST7b; target map
// row 45): for manuscripts with a DOI, reads the Crossref record and fills
// only empty fields, after a review of every change. Today's window
// (Forms\FillBlanksForm.vb), in today's words, order and rules, as a stage:
// the manuscripts with a valid DOI by title, those with blanks checked; one
// lookup at a time with a short pause; a rate limit or a refusal ends the run
// and any other failure is listed while the run goes on; Stop keeps what was
// found; and one library save, with every record put back if it fails.
//
// What is new: the button says that it saves the library (the maintainer's
// answer 1(b)); each row says that its field is empty now; and because the
// library can be edited while a run or a review waits, the fields are planned
// again from each record as it is when Fill is pressed, so a field that has a
// value by then is left as it is.
public sealed class FillBlanksStage : StageAdapter<IReadOnlyList<FillBlanksLookup>, FillBlanksFound>
{
    // The window's title and introduction (FillBlanksForm.vb:55, 71-72).
    public const string Title = "Fill Blanks from Crossref";
    public const string Introduction =
        "For manuscripts with a DOI, PaperRoute reads the Crossref record and fills fields that are empty, " +
        "such as the journal, date, volume, issue, pages, and abstract. You see every change first. A field that has a value is never changed.";

    // Its list (:112), and what it says with no manuscript to list (:131).
    public const string ListName = "Manuscripts with a DOI";
    public const string NoDoi = "No manuscript has a DOI yet." + HowToAddOne;

    // 1.0.x says "Add one on a manuscript's Overview tab, or use Check for
    // Publications." (:121). Neither is in 1.1 yet: those words come back with
    // them (#422).
    private const string HowToAddOne = " Adding a DOI and Check for Publications are being built in issue #422.";
    public const string NoneChecked = "Check at least one manuscript to look up.";

    // Beside a manuscript that starts unchecked (HasBlanks, :141-147).
    public const string NoBlanks = "Its journal, date, volume, pages, and abstract are already filled.";

    // The run (:174, 189, 201-216).
    public const string StoppedText = "The lookup was stopped.";
    public const string NoRecord = "Crossref has no record for its DOI.";
    public const string CouldNotRead = "Crossref sent an answer PaperRoute could not read. Try again later.";

    // The preview (:235-242).
    public const string NothingToChange = "Every field Crossref could fill already has a value. Nothing to change.";
    public const string UncheckText = "Uncheck anything you do not want. Only empty fields are listed; nothing else changes.";
    public const string NotLookedUp = "Not looked up:";
    public const string NothingToChangeInTheRest = "Every field Crossref could fill in the manuscripts looked up already has a value.";

    public const string NothingFilled = "Nothing was filled: each field you checked has a value now, or its manuscript has changed or left the library since the lookup.";

    // The pause after each lookup (:49).
    public static readonly TimeSpan DefaultPause = TimeSpan.FromMilliseconds(250);

    // The longest value a row shows whole (:259).
    private const int LongestValue = 160;

    // How many manuscripts whose DOI cannot be read are named.
    private const int MostNamed = 5;

    private static readonly StageTexts s_texts = new(
        title: Title,
        runLabel: "Look Up",
        stopped: StoppedText,
        stoppedEarly: StageViewModel.StoppedEarlyStart + StoppedText,
        nothingFound: NothingToChange,
        applyLabel: count => (count == 1 ? "Fill 1 Field" : "Fill " + count.ToString(CultureInfo.CurrentCulture) + " Fields") + " and Save the Library",
        backLabel: "Back")
    {
        Lead = Introduction,
        ReviewLead = UncheckText,
        CloseLabel = "Cancel",
    };

    private readonly ILibrarySession _session;
    private readonly LibrarySaveDoor _door;
    private readonly Func<IPublicationSource> _source;
    private readonly TimeSpan _pause;

    // The library's manuscripts with a valid DOI, as last read.
    private Dictionary<Guid, string> _dois = [];

    // source gives where a lookup asks: Crossref through the core's guarded
    // client under the DOI lookup's own switch, as today
    // (Form1.Publications.vb:52); tests give a source of their own.
    public FillBlanksStage(ILibrarySession session, LibrarySaveDoor door, Func<IPublicationSource>? source = null, TimeSpan? pause = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(door);
        _session = session;
        _door = door;
        _source = source ?? (static () => new OnlinePublicationSource(OnlineServiceCatalog.Crossref));
        _pause = pause ?? DefaultPause;
        ReadLibrary();
        Input.Changed += (_, _) => OnInputChanged();
    }

    public StageListInput Input { get; } = new(ListName);

    public override StageTexts Texts => s_texts;

    public override string? ServiceId => OnlineServiceCatalog.Crossref;

    public override StopKind Stop => StopKind.KeepFound;

    public override object? InputPart => Input;

    // "Look Up 1 Manuscript", "Look Up 3 Manuscripts" (:155).
    public override string RunLabel
    {
        get
        {
            int count = Input.CheckedRows.Count();
            return count == 1 ? "Look Up 1 Manuscript" : "Look Up " + count.ToString(CultureInfo.CurrentCulture) + " Manuscripts";
        }
    }

    // The manuscripts read again from the library: when the panel opens, and
    // each time the page shows it or the library changes. The person's checks
    // are kept. Not while library work runs, when no reader touches them.
    public void ReadLibrary()
    {
        if (_session.IsWorking)
        {
            return;
        }

        var kept = Input.Rows.ToDictionary(row => (Guid)row.Id, row => row.IsChecked);
        var dois = new Dictionary<Guid, string>();
        var rows = new List<UseRow>();
        int without = 0;
        var unreadable = new List<string>();
        foreach (Manuscript manuscript in _session.Manuscripts
            .Where(item => item is not null)
            .OrderBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase))
        {
            string written = manuscript.Metadata?.Doi ?? string.Empty;
            string doi = DoiNormalizer.Normalize(written);
            if (!DoiNormalizer.IsValid(doi))
            {
                if (string.IsNullOrWhiteSpace(written))
                {
                    without++;
                }
                else
                {
                    unreadable.Add("\"" + PublicationWords.TitleOf(manuscript) + "\"");
                }

                continue;
            }

            // Two records that share an id are one to every save and lookup
            // by id, so the first stands for both.
            if (!dois.TryAdd(manuscript.Id, doi))
            {
                continue;
            }

            bool blanks = HasBlanks(manuscript.Metadata!);
            rows.Add(new UseRow(
                manuscript.Id,
                PublicationWords.TitleOf(manuscript) + "  ·  DOI " + doi,
                startsChecked: kept.TryGetValue(manuscript.Id, out bool isChecked) ? isChecked : blanks,
                status: blanks ? string.Empty : NoBlanks));
        }

        _dois = dois;
        Input.Note = LeftOut(without, unreadable, rows.Count == 0);

        // The same rows stay, so a list the person is in does not lose its place.
        if (rows.Count != Input.Rows.Count
            || !rows.Zip(Input.Rows, (now, then) => now.Id.Equals(then.Id) && now.Text == then.Text && now.Status == then.Status).All(same => same))
        {
            Input.Rows = rows;
        }
    }

    // Why the manuscripts that are not listed are left out, and what to do.
    private static string LeftOut(int without, List<string> unreadable, bool noneListed)
    {
        var lines = new List<string>();
        if (without > 0 && !noneListed)
        {
            lines.Add((without == 1 ? "1 manuscript is not listed because it has no DOI." : without.ToString(CultureInfo.CurrentCulture) + " manuscripts are not listed because they have no DOI.")
                + HowToAddOne);
        }

        if (unreadable.Count > 0)
        {
            string names = string.Join(", ", unreadable.Take(MostNamed));
            int more = unreadable.Count - MostNamed;
            lines.Add("Not listed because the DOI is not a valid one: " + names
                + (more > 0 ? ", and " + more.ToString(CultureInfo.CurrentCulture) + " more" : string.Empty) + ". Correct it first.");
        }

        return string.Join(" ", lines);
    }

    // Today's test of a manuscript worth looking up (:141-147).
    private static bool HasBlanks(ManuscriptMetadata metadata) =>
        string.IsNullOrWhiteSpace(metadata.PublicationJournal) || !metadata.PublishedDate.HasValue
        || string.IsNullOrWhiteSpace(metadata.Volume) || string.IsNullOrWhiteSpace(metadata.Pages)
        || string.IsNullOrWhiteSpace(metadata.AbstractText);

    public override IReadOnlyList<FieldProblem> CheckInput() =>
        !Input.HasRows ? [new FieldProblem(ListName, NoDoi)]
        : Input.CheckedRows.Any() ? []
        : [new FieldProblem(ListName, NoneChecked)];

    // Exactly what a lookup sends (CrossrefClient.LookupAsync): the DOI in
    // the address, and the gate's one user agent, which is the program's
    // name, its version and the address of its page; nothing about the person.
    public override string WhatIsSent()
    {
        List<string> dois = [.. Input.CheckedRows.Select(row => _dois[(Guid)row.Id])];
        return dois.Count == 0
            ? "Nothing: no manuscript is checked."
            : "To Crossref (api.crossref.org), one at a time, " + (dois.Count == 1 ? "this DOI: " : "these DOIs: ") + string.Join(", ", dois)
                + (dois.Count == 1 ? ". With it goes" : ". With each goes") + " PaperRoute's name, version, and web address. Nothing about you, and nothing else from your library, is sent.";
    }

    public override IReadOnlyList<FillBlanksLookup> TakeSnapshot()
    {
        HashSet<Guid> chosen = [.. Input.CheckedRows.Select(row => (Guid)row.Id)];
        var records = _session.Manuscripts.Where(item => item is not null && chosen.Contains(item.Id)).DistinctBy(item => item.Id).ToDictionary(item => item.Id);

        // In the list's order; a record that left the library is not asked about.
        return [.. Input.CheckedRows
            .Where(row => records.ContainsKey((Guid)row.Id))
            .Select(row => records[(Guid)row.Id])
            .Select(record => new FillBlanksLookup(record.Id, PublicationWords.TitleOf(record), _dois[record.Id], ManuscriptCloneService.CloneManuscript(record)))];
    }

    // LookUpAsync (:170-224), on the worker, from the copies alone.
    public override async Task<FillBlanksFound> RunAsync(IReadOnlyList<FillBlanksLookup> snapshot, StageRunContext run)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(run);
        IPublicationSource source = _source();
        var works = new List<FillBlanksWork>();
        var failures = new List<string>();
        string stopped = string.Empty;
        for (int index = 0; index < snapshot.Count && stopped.Length == 0; index++)
        {
            FillBlanksLookup lookup = snapshot[index];
            if (run.Cancel.IsCancellationRequested)
            {
                break;
            }

            run.Progress("Looking up " + (index + 1).ToString(CultureInfo.CurrentCulture) + " of " + snapshot.Count.ToString(CultureInfo.CurrentCulture) + ":  " + lookup.Title);
            try
            {
                CrossrefMetadataSuggestion? work = await source.LookupDoiAsync(lookup.Doi, run.Cancel).ConfigureAwait(false);
                if (work is null)
                {
                    failures.Add(lookup.Title + ": " + NoRecord);
                }
                else
                {
                    works.Add(new FillBlanksWork(lookup.Id, lookup.Title, lookup.Doi, work,
                        [.. PublicationMatchService.PlanFill(lookup.Copy, work).Select(fill => (fill.Field, fill.Value))]));
                }

                if (_pause > TimeSpan.Zero)
                {
                    await Task.Delay(_pause, run.Cancel).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (run.Cancel.IsCancellationRequested)
            {
                // Stop: what was found is kept, and the machine says why.
                break;
            }
            catch (Exception ex) when (ex is CrossrefRateLimitException or OnlineServiceBlockedException)
            {
                stopped = ex.Message;
            }
            catch (Exception ex) when (ex is JsonException || IsWrongShape(ex))
            {
                failures.Add(lookup.Title + ": " + CouldNotRead);
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or OperationCanceledException)
            {
                failures.Add(lookup.Title + ": " + (FailureWords.For(ex, "Crossref") ?? ex.Message));
            }
        }

        return new FillBlanksFound(works, failures, stopped);
    }

    // Well-formed JSON that is not an object, which the core's client reads
    // as one: the reader's own technical sentence is no use to a person.
    private static bool IsWrongShape(Exception failure) =>
        failure is InvalidOperationException && failure.Source?.StartsWith("System.Text.Json", StringComparison.Ordinal) == true;

    // ShowPreview (:227-281).
    public override StageReview ReviewOf(FillBlanksFound result)
    {
        ArgumentNullException.ThrowIfNull(result);
        List<UseRow> rows =
        [
            .. from work in result.Works
               from fill in work.Plan
               select new UseRow(
                   new FillBlanksChange(work.Id, fill.Field),
                   work.Title,
                   startsChecked: true,
                   facts: [new RowFact("Field", fill.Field), new RowFact("Now", "empty"), new RowFact("New value", Shown(fill.Value))]),
        ];
        return new StageReview(result, rows, result.Failures.Count == 0 ? null : new StageNotes(NotLookedUp, result.Failures))
        {
            Line = LineOf(result, rows.Count),
            EndedEarly = result.StoppedReason.Length > 0,
        };
    }

    // What the panel's line says as the review arrives: why a run ended
    // early, what there is to fill when that is nothing, and that some were
    // not looked up, which a person who hears the page would else not know.
    private static string? LineOf(FillBlanksFound result, int rows)
    {
        if (result.Failures.Count == 0 && result.StoppedReason.Length == 0)
        {
            return null;
        }

        var said = new List<string>();
        if (result.StoppedReason.Length > 0)
        {
            said.Add(StageViewModel.StoppedEarlyStart + result.StoppedReason);
        }

        if (rows == 0 && result.Works.Count > 0)
        {
            said.Add(NothingToChangeInTheRest);
        }

        if (result.Failures.Count > 0)
        {
            said.Add(result.Failures.Count == 1
                ? "1 manuscript was not looked up; the list says why."
                : result.Failures.Count.ToString(CultureInfo.CurrentCulture) + " manuscripts were not looked up; the list says why.");
        }

        return string.Join(" ", said);
    }

    // The value on its row: its start when it is long, as an abstract is (:259).
    private static string Shown(string value) =>
        value.Length > LongestValue ? string.Concat(value.AsSpan(0, LongestValue - 3), "...") : value;

    // ApplyChecked (:289-329).
    public override async Task<StageOutcome> ApplyAsync(StageReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        var found = (FillBlanksFound)review.Result;
        ILookup<Guid, string> chosen = review.CheckedRows.Select(row => (FillBlanksChange)row.Id).ToLookup(change => change.Id, change => change.Field);
        Dictionary<Guid, FillBlanksWork> works = found.Works.ToDictionary(work => work.Id);
        int asked = chosen.Sum(fields => fields.Count());
        int filled = 0;

        StageOutcome outcome = await _door.ApplyAsync(
            chosen.Select(fields => fields.Key),
            record =>
            {
                // Checked again against the record as it is now: a DOI changed
                // since names another work, and a field with a value is not
                // in the plan.
                FillBlanksWork work = works[record.Id];
                if (DoiNormalizer.Normalize(record.Metadata?.Doi ?? string.Empty) != work.Doi)
                {
                    return false;
                }

                List<MetadataFill> fills = [.. PublicationMatchService.PlanFill(record, work.Work).Where(fill => chosen[record.Id].Contains(fill.Field))];
                if (fills.Count == 0)
                {
                    return false;
                }

                PublicationMatchService.ApplyFill(record, fills);
                CrossrefApplyService.RecordProvenance(record.Metadata, work.Work);
                filled += fills.Count;
                return true;
            },
            () => Filled(filled, asked - filled),
            NothingFilled);
        if (!outcome.Succeeded)
        {
            // The library's change was said while the records held the fills.
            ReadLibrary();
        }

        return outcome;
    }

    // Today's line (Form1.Publications.vb:53-56), and what was left alone.
    public static string Filled(int count, int left) =>
        "Filled " + count.ToString(CultureInfo.CurrentCulture) + (count == 1 ? " empty field" : " empty fields") + " from Crossref."
        + (left == 0 ? string.Empty
            : left == 1 ? " 1 field was left as it is, because its manuscript changed after the lookup."
            : " " + left.ToString(CultureInfo.CurrentCulture) + " fields were left as they are, because their manuscripts changed after the lookup.");
}

// One manuscript to look up: its id, title and DOI, and a copy to plan from.
public sealed record FillBlanksLookup(Guid Id, string Title, string Doi, Manuscript Copy);

// What Crossref has for one manuscript, and the empty fields it can fill.
public sealed record FillBlanksWork(Guid Id, string Title, string Doi, CrossrefMetadataSuggestion Work, IReadOnlyList<(string Field, string Value)> Plan);

// What a run found: the works, the manuscripts not looked up and why, and
// why it ended early (empty when it did not, or when the person stopped it).
public sealed record FillBlanksFound(IReadOnlyList<FillBlanksWork> Works, IReadOnlyList<string> Failures, string StoppedReason);

// One row of the review: a field of a manuscript.
public sealed record FillBlanksChange(Guid Id, string Field);
