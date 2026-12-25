using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.Stage.Adapters;

// Update from OpenAlex (#91; build issue #433, build 18, CITATIONS; build 7's
// design ST15; target map row 48): today's window
// (Forms\CitationsUpdateForm.vb), in today's words, order and rules, as a
// stage on the Insights page. It says what will be sent, reads the works on
// the person's public ORCID record and looks them up, with their published
// manuscripts' DOIs, in OpenAlex through the core's own source and guarded
// client (OnlineCitationSource), and lets the person check which works are
// theirs before any figure is saved.
//
// What differs from the window: a lookup that fails comes back to the input
// with today's sentence, as the window went back to its first step; the
// review's notes are said in the panel's one line; and a lookup that found
// no work at all offers only Close, where the window offered a Save of
// nothing. Save with every work unchecked stays, as in the window.
public sealed class UpdateCitationsStage : StageAdapter<CitationsRequest, CitationLookup>
{
    // The window's title (CitationsUpdateForm.vb:78).
    public const string Title = "Update Your Citations";

    // Its introduction's last paragraph (:186).
    public const string Introduction = "Unpublished titles and abstracts are never sent. You confirm which works are yours before anything is saved.";

    // Its option (:99), remembered from the last update (:64).
    public const string LinkedText = "Also ask OpenAlex which other works it links to my ORCID iD (sends your iD to OpenAlex)";

    // The run's end by Stop (:214) and by a failure (:219).
    public const string StoppedText = "The update was stopped. Nothing was changed.";
    public const string NothingWasChanged = " Nothing was changed.";

    // The review (:239, 112, 116-118).
    public const string CheckText = "Check the works that are yours. Only checked works count toward your figures; versions of one work on your ORCID record count once.";
    public const string ListName = "Works found";
    public const string OnOrcidRecord = "On your ORCID record";
    public const string InPaperRoute = "Your published manuscripts in PaperRoute";
    public const string OpenAlexOnly = "Linked to your iD by OpenAlex only (check only works that are yours)";
    public const string LeftOutBefore = "You left this out last time. ";
    public const string ManyLinked = "OpenAlex links many more works to this iD than your ORCID record lists. Some may belong to someone else, so check only works that are yours.";

    // With no work to check there is nothing to save.
    public const string NoWorks = "No work was found to check, so there is nothing to save. Nothing was changed.";

    private static readonly StageTexts s_texts = new(
        title: Title,
        runLabel: "Look Up",
        stopped: StoppedText,
        stoppedEarly: StageViewModel.StoppedEarlyStart + StoppedText,
        nothingFound: NoWorks,
        applyLabel: _ => "Save",
        backLabel: "Back")
    {
        Lead = Introduction,
        ReviewLead = CheckText,
        CloseLabel = "Cancel",
        ReviewListName = ListName,
    };

    private readonly ILibrarySession _session;
    private readonly CitationsDoor _door;
    private readonly string _orcid;
    private readonly Func<ICitationSource> _source;
    private readonly CitationSnapshot? _previous;

    // The published manuscripts with a DOI, as last read from the library.
    private List<(string Doi, string Title)> _published = [];

    // orcid is the person's own iD, normalized (the page gives it). source
    // gives where the lookup asks: ORCID and OpenAlex through the core's
    // guarded client under the citations service's own switch, as today
    // (Form1.Citations.vb:359); tests give a source of their own.
    public UpdateCitationsStage(ILibrarySession session, CitationsDoor door, string orcid, Func<ICitationSource>? source = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(door);
        ArgumentException.ThrowIfNullOrWhiteSpace(orcid);
        _session = session;
        _door = door;
        _orcid = orcid;
        _source = source ?? (static () => new OnlineCitationSource());

        // The figures this update replaces, as the window was given them
        // when it opened (Form1.Citations.vb:347-352).
        _previous = door.Read().Snapshot;
        Input = new CitationsInput(
            LinkedText,
            _previous is { IncludeOpenAlexLinked: true },
            _previous?.RetrievedUtc is { } retrieved
                ? "This replaces the figures from " + retrieved.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.CurrentCulture) + "."
                : string.Empty);
        ReadLibrary();
        Input.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CitationsInput.IncludeLinked))
            {
                OnInputChanged();
            }
        };
    }

    public CitationsInput Input { get; }

    // The iD this update reads and saves for: the one marked as the person's
    // when the panel opened. The page closes the panel once it is another.
    public string Orcid => _orcid;

    public override StageTexts Texts => s_texts;

    public override string? ServiceId => OnlineServiceCatalog.Citations;

    public override object? InputPart => Input;

    // The published manuscripts read again from the library: when the panel
    // opens, and each time the page shows it or the library changes. Not
    // while library work runs, when no reader touches them.
    public void ReadLibrary()
    {
        if (_session.IsWorking)
        {
            return;
        }

        List<(string Doi, string Title)> published = CitationsService.PublishedDois(_session.Manuscripts);
        bool changed = !published.SequenceEqual(_published);
        _published = published;
        if (changed)
        {
            OnInputChanged();
        }
    }

    // Exactly what the lookup sends (the window's introduction, :180-186,
    // and OnlineCitationSource.LookupAsync): the iD to ORCID, the works'
    // DOIs to OpenAlex, the iD to OpenAlex only when its box is checked, and
    // with each request the gate's one user agent; the person's OpenAlex key
    // goes to OpenAlex alone.
    public override string WhatIsSent()
    {
        int count = _published.Count;
        string lookUp = "\u2022 look up those works"
            + (count > 0 ? ", and your " + count.ToString(CultureInfo.CurrentCulture) + (count == 1 ? " published manuscript" : " published manuscripts") + " with a DOI," : string.Empty)
            + " in OpenAlex (sends their DOIs)";
        string read = "\u2022 read the works on your public ORCID record (sends your iD, " + _orcid + ", to ORCID)";
        string steps = Input.IncludeLinked
            ? read + ";" + Environment.NewLine + lookUp + "; and" + Environment.NewLine + "\u2022 ask OpenAlex which other works it links to your iD (sends your iD to OpenAlex)."
            : read + "; and" + Environment.NewLine + lookUp + ".";
        return "PaperRoute will:" + Environment.NewLine + steps + Environment.NewLine + Environment.NewLine
            + "With each request goes PaperRoute's name, version, and web address. If you added an OpenAlex key in Settings, it goes to OpenAlex only.";
    }

    public override CitationsRequest TakeSnapshot()
    {
        ReadLibrary();
        return new CitationsRequest(_orcid, [.. _published], Input.IncludeLinked, [.. _previous?.Excluded ?? []], _previous);
    }

    // LookUpAsync (:196-229), on the worker, from the request alone.
    public override async Task<CitationLookup> RunAsync(CitationsRequest snapshot, StageRunContext run)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(run);
        try
        {
            CitationLookup lookup = await _source()
                .LookupAsync(snapshot.Orcid, snapshot.Manuscripts, snapshot.IncludeLinked, snapshot.Excluded, new RunProgress(run), run.Cancel)
                .ConfigureAwait(false);

            // Works OpenAlex alone links to the iD start unchecked, except
            // those confirmed last time (ShowConfirm, :235).
            CitationsService.KeepConfirmed(lookup, snapshot.Previous);
            return lookup;
        }
        catch (OperationCanceledException) when (run.Cancel.IsCancellationRequested)
        {
            // Stop: the machine says so.
            throw;
        }
        catch (Exception ex) when (ex is OnlineServiceBlockedException or HttpRequestException or TaskCanceledException or InvalidOperationException or ArgumentException)
        {
            // Today's sentence (:216-219), put into words here, on the
            // worker, because the words can read the key store.
            if (FailureWords.For(ex, ex is OnlineServiceBusyException ? "OpenAlex" : "ORCID or OpenAlex") is not { } words)
            {
                throw;
            }

            throw new InvalidOperationException(words + NothingWasChanged);
        }
    }

    // ShowConfirm (:232-286).
    public override StageReview ReviewOf(CitationLookup result)
    {
        ArgumentNullException.ThrowIfNull(result);
        List<UseRow> rows = [.. result.Candidates.Select(RowOf)];
        string notes = string.Join(" ", NotesOf(result));
        return new StageReview(result, rows, summary: review => Summary(result, review))
        {
            Line = rows.Count == 0 ? (notes.Length > 0 ? notes + " " + NoWorks : NoWorks)
                : notes.Length > 0 ? notes
                : null,

            // Today's Save needs no checked work: the figures become those
            // of no work, and each work left out stays unchecked next time.
            // With no work found there is nothing to save.
            AppliesWithNothingChecked = rows.Count > 0,
        };
    }

    // One work to check (:243-262): its title, or its DOI when it has none
    // (or its OpenAlex id with neither, so that its box has a name);
    // its year, journal and citations; under them its DOI or OpenAlex id,
    // and that it was left out last time.
    private static UseRow RowOf(CitationCandidate candidate)
    {
        CitedWork work = candidate.Work;
        var facts = new List<RowFact>();
        if (work.Year.HasValue)
        {
            facts.Add(new RowFact("Year", work.Year.Value.ToString(CultureInfo.InvariantCulture)));
        }

        if (work.Journal.Length > 0)
        {
            facts.Add(new RowFact("Journal", work.Journal));
        }

        facts.Add(new RowFact("Citations", work.CitedByCount.ToString("N0", CultureInfo.CurrentCulture)));
        return new UseRow(
            candidate,
            work.Title.Length > 0 ? work.Title : work.Doi.Length > 0 ? work.Doi : work.OpenAlexId,
            startsChecked: candidate.Selected,
            facts: facts,
            status: (candidate.ExcludedBefore ? LeftOutBefore : string.Empty) + (work.Doi.Length > 0 ? "DOI " + work.Doi : work.OpenAlexId),
            group: candidate.Section switch
            {
                CitationSection.OrcidRecord => OnOrcidRecord,
                CitationSection.PaperRouteManuscripts => InPaperRoute,
                _ => OpenAlexOnly,
            });
    }

    // What the window says under its list (:264-278).
    private static List<string> NotesOf(CitationLookup lookup)
    {
        var notes = new List<string>();
        CultureInfo culture = CultureInfo.CurrentCulture;
        if (lookup.NotFound.Count > 0)
        {
            notes.Add("Not found in OpenAlex: " + lookup.NotFound.Count.ToString(culture) + " (" + string.Join("; ", lookup.NotFound.Take(3))
                + (lookup.NotFound.Count > 3 ? "; \u2026" : string.Empty) + ").");
        }

        if (lookup.OrcidWithoutDoi > 0)
        {
            notes.Add("On your ORCID record without a DOI: " + lookup.OrcidWithoutDoi.ToString(culture) + ". PaperRoute looks works up by DOI only.");
        }

        if (lookup.IncludeOpenAlexLinked && lookup.OpenAlexLinkedTotal is { } total)
        {
            if (total > lookup.OpenAlexLinkedRead)
            {
                notes.Add("OpenAlex links " + total.ToString("N0", culture) + " works to this iD; PaperRoute read the first " + lookup.OpenAlexLinkedRead.ToString("N0", culture) + ".");
            }

            int yours = lookup.Candidates.Count(candidate => candidate.Section != CitationSection.OpenAlexOnly);
            if (total > 3 * Math.Max(1, yours))
            {
                notes.Add(ManyLinked);
            }
        }

        return notes;
    }

    // The live line under the list (RefreshSummary, :289-300).
    private static string Summary(CitationLookup lookup, StageReview review)
    {
        CitationSummary summary = CitationMetricsService.Summarize(
            [.. review.CheckedRows.Select(row => ((CitationCandidate)row.Id).Work)],
            lookup.RetrievedUtc.Year);
        CultureInfo culture = CultureInfo.CurrentCulture;
        return "Checked: " + summary.Works.ToString("N0", culture) + (summary.Works == 1 ? " work" : " works")
            + " \u00b7 " + summary.Citations.ToString("N0", culture) + (summary.Citations == 1 ? " citation \u00b7 h-index " : " citations \u00b7 h-index ") + summary.HIndex.ToString(culture)
            + " \u00b7 i10-index " + summary.I10Index.ToString(culture) + " \u00b7 g-index " + summary.GIndex.ToString(culture);
    }

    // SaveConfirmed (:303-309) and the save (Form1.Citations.vb:367-375):
    // the checked works become the saved figures, and a work left unchecked
    // stays unchecked next time.
    public override Task<StageOutcome> ApplyAsync(StageReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        var lookup = (CitationLookup)review.Result;
        foreach (UseRow row in review.Rows)
        {
            ((CitationCandidate)row.Id).Selected = row.IsChecked;
        }

        return _door.SaveAsync(CitationsService.BuildSnapshot(lookup, _previous?.Excluded ?? []));
    }

    // The core's progress sentences, said as they come (:205).
    private sealed class RunProgress(StageRunContext run) : IProgress<string>
    {
        public void Report(string value) => run.Progress(value);
    }
}

// The input of Update from OpenAlex beside what will be sent: the one option
// of today's window, and the line that says which figures an update
// replaces. Its view is the Insights page's (a data template there).
public sealed partial class CitationsInput : ObservableObject
{
    [ObservableProperty]
    private bool _includeLinked;

    public CitationsInput(string linkedText, bool includeLinked, string note)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(linkedText);
        ArgumentNullException.ThrowIfNull(note);
        LinkedText = linkedText;
        _includeLinked = includeLinked;
        Note = note;
    }

    public string LinkedText { get; }

    // "This replaces the figures from Dec 4, 2026."; empty with none saved.
    public string Note { get; }

    public bool HasNote => Note.Length > 0;
}

// What one lookup asks, copied when Look Up is pressed: the person's iD,
// their published manuscripts' DOIs and titles (the titles stay here, for
// the "not found" line), whether OpenAlex is also asked for the works it
// links to the iD, the works left out before, and the figures saved last.
public sealed record CitationsRequest(
    string Orcid,
    IReadOnlyList<(string Doi, string Title)> Manuscripts,
    bool IncludeLinked,
    IReadOnlyList<string> Excluded,
    CitationSnapshot? Previous);
