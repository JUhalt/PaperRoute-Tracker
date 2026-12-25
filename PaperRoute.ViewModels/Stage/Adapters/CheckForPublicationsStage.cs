using System.Globalization;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.Stage.Adapters;

// Check for Publications (#61; build issue #422, build 7, PUBCHECK; target
// map row 44): asks Crossref, and an ORCID record if the person likes,
// whether manuscripts they track have been published. Today's window
// (Forms\PublicationCheckForm.vb), in today's words, order and rules, as a
// stage: the manuscripts not yet published, those that have gone to a journal
// checked (or the ones the opener asked for); one question at a time through
// the core's own check (PublicationCheckService.CheckAsync) under the
// publication check's own switch; Stop keeps what was found; and what was
// found is recorded on its manuscripts and saved when the run ends, so that
// what the person leaves waits on the Deadlines page (:363-381).
//
// What a stage changes: today each result has Mark Published..., which shows
// what it will change in a window of its own, and saves at once. Here each
// result is a row that says what Mark Published will change, with a box; the
// rows start unchecked, and "Mark N Published and Save the Library" marks the
// checked ones in one save, with every record put back if that save fails.
// Each is looked up again as the library holds it then, as today's does on
// every press (HeldMatch, :565-575): a manuscript that left the library, was
// published another way, or whose match was answered meanwhile is left as it
// is, and a field filled meanwhile keeps its value. Ignore and Review Match
// are each row's own buttons, Ignore saving at once as today (:496-517).
public sealed class CheckForPublicationsStage : StageAdapter<PublicationCheckSnapshot, PublicationCheckFound>
{
    // The window's title and introduction (PublicationCheckForm.vb:71, 95-97).
    public const string Title = "Check for Publications";
    public const string Introduction =
        "PaperRoute asks Crossref whether the manuscripts you check have been published: by their DOI, " +
        "a preprint's link to its published version, or the same title. Only now, only for these manuscripts. " +
        "Nothing changes until you choose Mark Published.";

    // What it says with nothing to list (:217-222), and with nothing checked,
    // where today's button is only off.
    public const string NoManuscripts = "Add a manuscript first; there is nothing to check yet.";
    public const string AllPublished = "Every manuscript is already on the Published shelf.";
    public const string NoneChecked = "Choose at least one manuscript to check.";

    // The iD's check, in the validator's words without its parameter's name
    // (OrcidIdentifierService.NormalizeAndValidate; box 155).
    public const string InvalidOrcid = "Please enter a valid ORCID iD, such as 0000-0002-1825-0097.";

    // Beside a manuscript that starts unchecked (IsSuggested, :163).
    public const string NotSentYet = "Not checked at first: it has not gone to a journal yet.";
    public const string InFileDrawer = "Not checked at first: it is in the File Drawer.";

    // What leaves the computer (:207).
    public const string WhatLeaves = "Crossref receives the titles and DOIs of the checked manuscripts; ORCID is only read. Nothing else leaves this computer.";
    public const string NothingSent = "Nothing: no manuscript is checked.";

    // The run (:310-333; PublicationCheckService.vb:128).
    public const string Starting = "Starting...";
    public const string Cancelled = "The check was cancelled.";

    // The results (:404, 420, 472-517).
    public const string MayHaveAppeared = "A publication matching each of these manuscripts may have appeared. Check the ones to mark as published; the others stay as they are.";
    public const string PossiblePublications = "Possible publications";
    public const string NotChecked = "Not checked";
    public const string FoundLabel = "May have appeared as";
    public const string WhyLabel = "Why";
    public const string IgnoreText = "Ignore";
    public const string Ignored = "Ignored. Later checks will not show this match again.";

    // A row whose match is not waiting on its manuscript any more.
    public const string NoLongerWaiting = "This possible publication is no longer waiting for an answer: its manuscript or the match was changed elsewhere.";
    public const string NotKeptUnsaved = "Not kept: PaperRoute could not save it. Check again once your library can be saved.";
    public const string NotKeptChanged = "Not kept: its manuscript has changed or left the library since the check.";
    public const string NoneKept = "Nothing that was found was kept: each manuscript has changed or left the library since the check.";
    public const string NothingMarked = "Nothing was marked: each manuscript you checked has changed, or its match was answered, since the check.";

    // The pause after each question (:43).
    public static readonly TimeSpan DefaultPause = TimeSpan.FromMilliseconds(250);

    private static readonly StageTexts s_texts = new(
        title: Title,
        runLabel: "Check",
        stopped: Cancelled,
        stoppedEarly: StageViewModel.StoppedEarlyStart + Cancelled,
        nothingFound: "No new possible publications.",
        applyLabel: count => (count == 1 ? "Mark 1 Published" : "Mark " + count.ToString(CultureInfo.CurrentCulture) + " Published") + " and Save the Library",
        backLabel: "Back")
    {
        Lead = Introduction,
        ReviewLead = MayHaveAppeared,
        ReviewListName = PossiblePublications,
        CloseLabel = PublicationWords.Cancel,
    };

    // Once a run has ended, what it found is kept: the button closes, and
    // cancels nothing (:388-394).
    private static readonly StageTexts s_textsAfterARun = s_texts with { CloseLabel = StageViewModel.CloseText };

    private readonly ILibrarySession _session;
    private readonly LibrarySaveDoor _door;
    private readonly HashSet<Guid> _requested;
    private readonly Func<IPublicationSource> _source;
    private readonly TimeSpan _pause;
    private readonly Func<Uri, Task<bool>>? _open;

    // The DOIs of the manuscripts listed, as last read.
    private Dictionary<Guid, IReadOnlyList<string>> _dois = [];
    private string _empty = NoManuscripts;

    // The rows of the review shown, and whether a run has ended.
    private IReadOnlyList<UseRow> _reviewRows = [];
    private bool _arrived;

    // What the review shows is on its manuscripts, so its rows follow them.
    private bool _recorded;

    // requested: the manuscripts the opener asks about (the manuscript page's
    // one), listed first and alone checked (:63-66). source gives where the
    // check asks: Crossref and ORCID through the core's guarded clients under
    // the publication check's own switch, as today (Form1.Publications.vb:18-21);
    // tests give a source of their own. open opens a match's page in the
    // person's browser (Review Match).
    public CheckForPublicationsStage(
        ILibrarySession session,
        LibrarySaveDoor door,
        IEnumerable<Guid>? requested = null,
        Func<IPublicationSource>? source = null,
        TimeSpan? pause = null,
        Func<Uri, Task<bool>>? open = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(door);
        _session = session;
        _door = door;
        _requested = [.. requested ?? []];
        _source = source ?? (static () => new OnlinePublicationSource(OnlineServiceCatalog.PublicationCheck));
        _pause = pause ?? DefaultPause;
        _open = open;
        Input = new PublicationCheckInput(OwnOrcid(session));
        ReadLibrary();
        Input.Changed += (_, _) => OnInputChanged();
    }

    public PublicationCheckInput Input { get; }

    public override StageTexts Texts => _arrived ? s_textsAfterARun : s_texts;

    public override string? ServiceId => OnlineServiceCatalog.PublicationCheck;

    public override StopKind Stop => StopKind.KeepFound;

    public override bool RecordsOnArrival => true;

    public override object? InputPart => Input;

    // "Check 1 Manuscript", "Check 3 Manuscripts" (:255).
    public override string RunLabel
    {
        get
        {
            int count = Input.List.CheckedRows.Count();
            return count == 1 ? "Check 1 Manuscript" : "Check " + count.ToString(CultureInfo.CurrentCulture) + " Manuscripts";
        }
    }

    // The ORCID iD of the author marked "This is me", if any
    // (Form1.Publications.vb:24-29).
    private static string OwnOrcid(ILibrarySession session) =>
        session.AuthorLibrary?.Authors?.FirstOrDefault(author => author is not null && author.IsMe && !string.IsNullOrWhiteSpace(author.Orcid))?.Orcid ?? string.Empty;

    // The manuscripts read again from the library: when the panel opens, and
    // each time the page shows it or the library changes. The person's checks
    // are kept. Not while library work runs, when no reader touches them.
    public void ReadLibrary()
    {
        if (_session.IsWorking)
        {
            return;
        }

        var kept = Input.List.Rows.ToDictionary(row => (Guid)row.Id, row => row.IsChecked);
        bool asked = _requested.Count > 0;
        List<Manuscript> all = [.. _session.Manuscripts.Where(item => item is not null)];

        // Two records that share an id are one to every save and lookup by
        // id, so the first stands for both.
        List<Manuscript> eligible =
        [
            .. all.Where(item => PublicationMatchService.IsEligible(item)).DistinctBy(item => item.Id)
                .OrderByDescending(item => asked ? _requested.Contains(item.Id) : PublicationMatchService.IsSuggested(item))
                .ThenBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase),
        ];

        var dois = new Dictionary<Guid, IReadOnlyList<string>>();
        var rows = new List<UseRow>();
        foreach (Manuscript manuscript in eligible)
        {
            dois[manuscript.Id] =
            [
                .. new[] { manuscript.Metadata?.Doi, manuscript.Metadata?.PreprintDoi }
                    .Select(written => DoiNormalizer.Normalize(written ?? string.Empty)).Where(doi => DoiNormalizer.IsValid(doi)).Distinct(StringComparer.OrdinalIgnoreCase),
            ];
            bool suggested = asked ? _requested.Contains(manuscript.Id) : PublicationMatchService.IsSuggested(manuscript);
            rows.Add(new UseRow(
                manuscript.Id,
                Describe(manuscript),
                startsChecked: kept.TryGetValue(manuscript.Id, out bool isChecked) ? isChecked : suggested,
                status: asked || suggested ? string.Empty
                    : manuscript.Location == ManuscriptLocation.FileDrawer ? InFileDrawer : NotSentYet));
        }

        _dois = dois;
        _empty = all.Count == 0 ? NoManuscripts : AllPublished;
        int published = all.Count(item => !PublicationMatchService.IsEligible(item));
        Input.List.Note = rows.Count == 0 || published == 0 ? string.Empty
            : published == 1 ? "1 manuscript is not listed because it is already published."
            : published.ToString(CultureInfo.CurrentCulture) + " manuscripts are not listed because they are already published.";

        // The same rows stay, so a list the person is in does not lose its place.
        if (rows.Count != Input.List.Rows.Count
            || !rows.Zip(Input.List.Rows, (now, then) => now.Id.Equals(then.Id) && now.Text == then.Text && now.Status == then.Status).All(same => same))
        {
            Input.List.Rows = rows;
        }

        ReadReview();
    }

    // A review that waits follows the library: each row says what Mark
    // Published would change now, or that its match waits no more.
    private void ReadReview()
    {
        if (!_recorded)
        {
            return;
        }

        DateTime today = _session.Today;
        foreach (UseRow row in _reviewRows.Where(row => row.CanUse))
        {
            var id = (PublicationCheckRowId)row.Id;
            row.Status = Held(id) is { } held ? WillChange(held.Record, held.Match, today) : NoLongerWaiting;
        }
    }

    // The manuscript the library holds now and its own copy of the match,
    // still to be answered (HeldMatch, :565-575); null when either is gone,
    // the manuscript is published, or the match was answered.
    private (Manuscript Record, PublicationMatch Match)? Held(PublicationCheckRowId id) =>
        _session.Manuscripts.FirstOrDefault(item => item is not null && item.Id == id.ManuscriptId) is { } record
        && Pending(record, id.MatchId) is { } match
            ? (record, match)
            : null;

    private static PublicationMatch? Pending(Manuscript record, Guid matchId) =>
        PublicationMatchService.IsEligible(record)
        && record.PublicationMatches?.FirstOrDefault(item => item is not null && item.Id == matchId) is { Status: PublicationMatchStatus.Pending } match
            ? match
            : null;

    // "Title  ·  Stage  ·  Journal" (Describe and StageText, :226-241).
    private static string Describe(Manuscript manuscript)
    {
        var parts = new List<string>
        {
            PublicationWords.TitleOf(manuscript),
            manuscript.Location == ManuscriptLocation.FileDrawer ? "File Drawer"
                : manuscript.CurrentStage switch
                {
                    PaperStage.UnderReview => "Under review",
                    PaperStage.InPress => "In press",
                    _ => manuscript.CurrentStage.ToString(),
                },
        };
        if (!string.IsNullOrWhiteSpace(manuscript.TargetJournal))
        {
            parts.Add(manuscript.TargetJournal.Trim());
        }

        return string.Join("  ·  ", parts);
    }

    // What Mark Published will change, as its confirmation lists it
    // (Forms\MarkPublishedForm.vb:55-91), on one line.
    private static string WillChange(Manuscript manuscript, PublicationMatch match, DateTime today) =>
        PublicationWords.WillChange + " " + string.Join(" ", PublicationMatchService.DescribeMarkPublished(manuscript, match, today))
        + " " + PublicationWords.LeftAsRecorded;

    public override IReadOnlyList<FieldProblem> CheckInput()
    {
        if (!Input.List.HasRows)
        {
            return [new FieldProblem(PublicationCheckInput.ListName, _empty)];
        }

        var problems = new List<FieldProblem>();
        if (!Input.List.CheckedRows.Any())
        {
            problems.Add(new FieldProblem(PublicationCheckInput.ListName, NoneChecked));
        }

        if (Input.OrcidToAsk.Length > 0 && !OrcidIdentifierService.IsValid(OrcidIdentifierService.Normalize(Input.OrcidToAsk)))
        {
            problems.Add(new FieldProblem(PublicationCheckInput.OrcidName, InvalidOrcid));
        }

        return problems;
    }

    // Exactly what a check sends (PublicationCheckService.CheckOneAsync): to
    // Crossref each DOI in an address, then the DOI of each published version
    // its answer names, and, where no DOI answers, the title in a search; to
    // ORCID the iD in two addresses; and with each the gate's one
    // user agent, which is the program's name, its version and the address of
    // its page. Today's sentence comes first.
    public override string WhatIsSent()
    {
        List<Guid> chosen = [.. Input.List.CheckedRows.Select(row => (Guid)row.Id)];
        if (chosen.Count == 0)
        {
            return NothingSent;
        }

        List<string> dois = [.. chosen.SelectMany(id => _dois.TryGetValue(id, out IReadOnlyList<string>? own) ? own : [])];
        string orcid = Input.OrcidToAsk;
        return WhatLeaves
            + " To Crossref (api.crossref.org), one question at a time, for "
            + (chosen.Count == 1 ? "the checked manuscript: " : "each of the " + chosen.Count.ToString(CultureInfo.CurrentCulture) + " checked manuscripts: ")
            + (dois.Count == 0 ? "its title, unless the title is too short to search for."
                : "its DOI and preprint DOI where it has one (" + string.Join(", ", dois) + ") and the DOI of any published version Crossref names for it, then its title, unless a DOI gave the answer or the title is too short to search for.")
            + (orcid.Length == 0 ? " ORCID is not asked."
                : " To ORCID (orcid.org and pub.orcid.org): the iD " + OrcidIdentifierService.Normalize(orcid) + ", to read that record's public works.")
            + " With each question goes PaperRoute's name, version, and web address.";
    }

    public override PublicationCheckSnapshot TakeSnapshot()
    {
        HashSet<Guid> chosen = [.. Input.List.CheckedRows.Select(row => (Guid)row.Id)];
        var records = _session.Manuscripts.Where(item => item is not null && chosen.Contains(item.Id)).DistinctBy(item => item.Id).ToDictionary(item => item.Id);

        // In the list's order; a record that left the library is not asked about.
        return new PublicationCheckSnapshot(
            [.. Input.List.CheckedRows.Where(row => records.ContainsKey((Guid)row.Id)).Select(row => Copy(records[(Guid)row.Id]))],
            Input.OrcidToAsk.Length == 0 ? string.Empty : OrcidIdentifierService.Normalize(Input.OrcidToAsk),
            _session.Today);
    }

    // A copy for the run: the clone, and its matches, which the clone leaves
    // to the library (ManuscriptCommit.LeftOut) and the check reads so that a
    // work found before, whatever its answer, is not found again.
    private static Manuscript Copy(Manuscript record)
    {
        Manuscript copy = ManuscriptCloneService.CloneManuscript(record);
        copy.PublicationMatches =
        [
            .. (record.PublicationMatches ?? []).Where(match => match is not null).Select(match => new PublicationMatch
            {
                Id = match.Id,
                Doi = match.Doi,
                Title = match.Title,
                Journal = match.Journal,
                PublishedDate = match.PublishedDate,
                Url = match.Url,
                Publisher = match.Publisher,
                Volume = match.Volume,
                Issue = match.Issue,
                Pages = match.Pages,
                Source = match.Source,
                Status = match.Status,
                FoundAtUtc = match.FoundAtUtc,
                ReviewedAtUtc = match.ReviewedAtUtc,
            }),
        ];
        return copy;
    }

    // CheckAsync (:291-331), on the worker, from the copies alone. The core's
    // check puts each failure into words there, lists it, and goes on; a rate
    // limit or a refusal ends it; Stop ends it with what it found.
    public override async Task<PublicationCheckFound> RunAsync(PublicationCheckSnapshot snapshot, StageRunContext run)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(run);
        run.Progress(Starting);
        PublicationCheckResult result = await PublicationCheckService.CheckAsync(
            [.. snapshot.Copies], snapshot.Orcid, _source(), new Said(run), _pause, run.Cancel).ConfigureAwait(false);

        string stopped = result.StoppedReason ?? string.Empty;
        return new PublicationCheckFound(
            [.. result.Matches.Select(found => new PublicationCheckMatch(
                found.Item1.Id, PublicationWords.TitleOf(found.Item1), found.Item2, WillChange(found.Item1, found.Item2, snapshot.Today)))],
            result.Checked,
            [.. result.Failures.Select(failure => (failure.Item1 is null ? string.Empty : PublicationWords.TitleOf(failure.Item1) + ": ") + failure.Item2)],

            // The person's Stop, or the gate's, is said by the machine.
            stopped == Cancelled ? string.Empty : stopped);
    }

    // ShowResults (:386-432): a row for each match, unchecked, with what it
    // found, why, and what Mark Published will change.
    public override StageReview ReviewOf(PublicationCheckFound result)
    {
        ArgumentNullException.ThrowIfNull(result);
        _arrived = true;
        _recorded = false;
        List<UseRow> rows =
        [
            .. result.Matches.Select(found => new UseRow(
                new PublicationCheckRowId(found.ManuscriptId, found.Match.Id),
                found.Title,
                facts: [new RowFact(FoundLabel, PublicationWords.Describe(found.Match)), new RowFact(WhyLabel, PublicationWords.SourceText(found.Match))],
                status: found.WillChange,
                actions: ActionsOf(found.Match))),
        ];
        _reviewRows = rows;
        return new StageReview(result, rows, result.Failures.Count == 0 ? null : new StageNotes(NotChecked, result.Failures))
        {
            Line = Summary(result, kept: true),
            EndedEarly = result.StoppedReason.Length > 0,
        };
    }

    // Review Match where the match has a page to open (:493), and Ignore.
    private List<RowAction> ActionsOf(PublicationMatch match)
    {
        var actions = new List<RowAction>();
        if (PublicationWords.MatchUri(match) is { } page)
        {
            actions.Add(new RowAction(PublicationWords.ReviewMatch, _ => ReviewMatchAsync(page)));
        }

        actions.Add(new RowAction(IgnoreText, IgnoreAsync));
        return actions;
    }

    // Today's summary (Summary, :446-469), with why a run ended itself first
    // and, for a person who hears the page, that some were not checked.
    public static string Summary(PublicationCheckFound result, bool kept)
    {
        ArgumentNullException.ThrowIfNull(result);
        int count = result.Matches.Count;
        string text = "Checked " + result.Checked.ToString(CultureInfo.CurrentCulture) + (result.Checked == 1 ? " manuscript. " : " manuscripts. ")
            + count switch
            {
                0 => "No new possible publications.",
                1 => kept ? "1 possible publication to review." : "1 possible publication found, but PaperRoute could not save it, so it was not kept.",
                _ => count.ToString(CultureInfo.CurrentCulture)
                    + (kept ? " possible publications to review." : " possible publications found, but PaperRoute could not save them, so they were not kept."),
            };
        if (count > 0)
        {
            text += kept ? " Any you leave stay on the Deadlines page, under No date." : " Check again once your library can be saved.";
        }

        if (result.Failures.Count > 0)
        {
            text += result.Failures.Count == 1 ? " 1 was not checked; the list says why."
                : " " + result.Failures.Count.ToString(CultureInfo.CurrentCulture) + " were not checked; the list says why.";
        }

        return result.StoppedReason.Length > 0 ? StageViewModel.StoppedEarlyStart + result.StoppedReason + " " + text : text;
    }

    // RecordMatches (:363-381): what was found is added to its manuscripts
    // and saved at once, in one save, when no other library work runs; taken
    // back out if that save fails, and the summary then does not say it is
    // kept (#184).
    public override async Task<StageOutcome> RecordOnArrivalAsync(StageReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        var found = (PublicationCheckFound)review.Result;
        if (found.Matches.Count == 0)
        {
            _recorded = true;
            return StageOutcome.Done(null);
        }

        while (_session.IsWorking)
        {
            await LibraryWork.WhenIdleAsync(_session);
        }

        ILookup<Guid, PublicationCheckMatch> byRecord = found.Matches.ToLookup(match => match.ManuscriptId);
        var added = new Dictionary<Guid, string>();
        DateTime today = _session.Today;
        StageOutcome outcome = await _door.ApplyAsync(
            byRecord.Select(matches => matches.Key),
            record =>
            {
                // A manuscript published meanwhile wants no match, and a work
                // another check recorded meanwhile is not recorded twice.
                if (!PublicationMatchService.IsEligible(record))
                {
                    return false;
                }

                record.PublicationMatches ??= [];
                bool changed = false;
                foreach (PublicationMatch match in byRecord[record.Id].Select(item => item.Match))
                {
                    string key = PublicationMatchService.MatchKey(match.Doi, match.Title);
                    if (record.PublicationMatches.Any(held => held is not null && PublicationMatchService.MatchKey(held.Doi, held.Title) == key))
                    {
                        continue;
                    }

                    record.PublicationMatches.Add(match);
                    added[match.Id] = WillChange(record, match, today);
                    changed = true;
                }

                return changed;
            },
            () => Summary(found, kept: true),
            NotKeptChanged);

        // Nothing was saved because nothing was left to add, which is no
        // failure of the save.
        bool saved = outcome.Succeeded;
        bool noneLeft = !saved && added.Count == 0 && outcome.Message == NotKeptChanged;
        foreach (UseRow row in review.Rows)
        {
            if (saved && added.TryGetValue(((PublicationCheckRowId)row.Id).MatchId, out string? willChange))
            {
                row.Status = willChange;
            }
            else
            {
                row.Settle(saved || noneLeft ? NotKeptChanged : NotKeptUnsaved);
            }
        }

        _recorded = true;
        string stoppedEarly = review.StoppedLine.Length > 0 ? review.StoppedLine + " " : string.Empty;
        if (saved)
        {
            // The review's own line stands, with why the run ended early; a
            // save's warning is said after it.
            string kept = Summary(found, kept: true);
            return StageOutcome.Done(outcome.Message == kept ? null : stoppedEarly + outcome.Message);
        }

        // Why the save did not hold, without the door's advice to try again:
        // the check is what is run again.
        string why = outcome.Message.Replace(LibrarySaveDoor.NothingWasChanged, string.Empty, StringComparison.Ordinal).Trim();
        return StageOutcome.Failed(
            stoppedEarly + (noneLeft ? NoneKept : Summary(found, kept: false) + (why.Length > 0 ? " " + why : string.Empty)));
    }

    // Mark Published (MarkPublished, :541-562) for each checked row, in one
    // save: the manuscript and its match as the library holds them now.
    public override async Task<StageOutcome> ApplyAsync(StageReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        Dictionary<Guid, Guid> chosen = review.CheckedRows.Select(row => (PublicationCheckRowId)row.Id)
            .GroupBy(id => id.ManuscriptId).ToDictionary(ids => ids.Key, ids => ids.First().MatchId);
        DateTime today = _session.Today;
        var marked = new List<string>();
        StageOutcome outcome = await _door.ApplyAsync(
            chosen.Keys,
            record =>
            {
                if (Pending(record, chosen[record.Id]) is not { } match)
                {
                    return false;
                }

                PublicationMatchService.MarkPublished(record, match, today);
                marked.Add(PublicationWords.TitleOf(record));
                return true;
            },
            () => Marked(marked, chosen.Count - marked.Count),
            NothingMarked);
        if (!outcome.Succeeded)
        {
            // The library's change was said while the records were marked.
            ReadLibrary();
        }

        return outcome;
    }

    // Today's line for one (Form1.Publications.vb:97-98), the count for
    // more, and what was left alone.
    public static string Marked(IReadOnlyList<string> titles, int left)
    {
        ArgumentNullException.ThrowIfNull(titles);
        return (titles.Count == 1 ? PublicationWords.Marked(titles[0]) : "Marked " + titles.Count.ToString(CultureInfo.CurrentCulture) + " manuscripts published.")
            + (left == 0 ? string.Empty
                : left == 1 ? " 1 was left as it is, because it changed after the check."
                : " " + left.ToString(CultureInfo.CurrentCulture) + " were left as they are, because they changed after the check.");
    }

    // Ignore (:496-517): the match is marked ignored on the manuscript the
    // library holds now, and saved at once; put back if the save fails.
    private async Task<StageOutcome> IgnoreAsync(UseRow row)
    {
        var id = (PublicationCheckRowId)row.Id;
        StageOutcome outcome = await _door.ApplyAsync(
            [id.ManuscriptId],
            record =>
            {
                if (Pending(record, id.MatchId) is not { } match)
                {
                    return false;
                }

                PublicationMatchService.Ignore(match);
                return true;
            },
            () => Ignored,
            NoLongerWaiting);
        if (outcome.Succeeded)
        {
            // Its page can still be read; nothing else is left to answer.
            row.Settle(Ignored, [.. row.Actions.Where(action => action.Label == PublicationWords.ReviewMatch)]);
        }

        return outcome;
    }

    // Review Match (PublicationActions.OpenMatch, MarkPublishedForm.vb:163-176):
    // the DOI's landing page or the work's web address in the person's
    // browser; what went wrong in the panel's line.
    private async Task<StageOutcome> ReviewMatchAsync(Uri page)
    {
        string line = PublicationWords.CouldNotOpen;
        bool opened = false;
        if (_open is { } open)
        {
            try
            {
                opened = await open(page);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                line = PublicationWords.CouldNotOpen + " " + ex.Message;
            }
        }

        return opened ? StageOutcome.Done(null) : StageOutcome.Failed(line);
    }

    // The check's progress as the run line says it (:310-314), on the worker
    // that reports it.
    private sealed class Said(StageRunContext run) : IProgress<PublicationCheckProgress>
    {
        public void Report(PublicationCheckProgress value) =>
            run.Progress("Checking " + value.Index.ToString(CultureInfo.CurrentCulture) + " of " + value.Total.ToString(CultureInfo.CurrentCulture) + ":  " + value.ManuscriptTitle);
    }
}

// What a run reads: copies of the manuscripts to check, in the list's order,
// the ORCID iD to read (empty for none) and the session's day.
public sealed record PublicationCheckSnapshot(IReadOnlyList<Manuscript> Copies, string Orcid, DateTime Today);

// One possible publication: its manuscript's id and title, the match, and
// what Mark Published would change, worded from the run's copy.
public sealed record PublicationCheckMatch(Guid ManuscriptId, string Title, PublicationMatch Match, string WillChange);

// What a run found: the matches, how many manuscripts were checked, what
// could not be checked and why, and why it ended itself early (empty when it
// did not, or when the person or the gate stopped it).
public sealed record PublicationCheckFound(IReadOnlyList<PublicationCheckMatch> Matches, int Checked, IReadOnlyList<string> Failures, string StoppedReason);

// One row of the review: a match of a manuscript.
public sealed record PublicationCheckRowId(Guid ManuscriptId, Guid MatchId);
