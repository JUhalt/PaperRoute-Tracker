using System.Globalization;
using System.Text;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.Stage.Adapters;

// DOI & Crossref Metadata (build issue #422, build 7, FINDDOI; target map row
// 69): a person with a DOI looks it up at Crossref, reads what Crossref has,
// chooses what to apply, and applies it into the manuscript page's working
// copy, where the page's Save keeps it. Today's window
// (Forms\CrossrefLookupForm.vb), in today's words, order and rules, as a
// stage: the DOI box starts with the manuscript's DOI; the preview reads as
// today's; the five "Apply selected" choices start checked by today's rule
// (the DOI always, the others only where the manuscript's own field is empty,
// ConfigureDefaults :601-624); and the apply is the core's
// (CrossrefApplyService.Apply), run on a clone and taken into the copy through
// the door, the new people and affiliations into the page's own library
// records. The lookup itself saves nothing, as today.
//
// What is new: Stop (today's window had none); a DOI that is not one is said
// under the box in place of a message box; each choice shows what Crossref
// has beside what the manuscript has now; and the choices are read against
// the copy as it is when Apply Selected is pressed.
public sealed class CrossrefMetadataStage : StageAdapter<string, CrossrefFound>
{
    // The window's title, its introduction and its button on the Overview
    // (CrossrefLookupForm.vb:73, 136; EditManuscriptForm.vb:1275).
    public const string Title = "DOI & Crossref Metadata";
    public const string OpenText = "DOI & Crossref Metadata...";
    public const string Introduction =
        "Paste a DOI or doi.org link. PaperRoute will ask Crossref for metadata, show a preview, and only apply the fields you select.";

    // The DOI box (:166-170) and what today's message box said of a text
    // that is no DOI (:504).
    public const string DoiName = "DOI";
    public const string DoiPlaceholder = "10.xxxx/... or https://doi.org/...";
    public const string InvalidDoi = "Please enter a valid DOI, such as 10.1037/amp0001234.";

    // The lookup (:522, 548) and the preview (:221).
    public const string LookingUp = "Looking up Crossref metadata...";
    public const string MatchFound = "Crossref match found. Review the preview and choose what PaperRoute should apply.";
    public const string PreviewName = "Crossref metadata preview";

    // Stop is new here; its sentence is Find Journals' (JournalSuggestionsForm.vb:433).
    public const string StoppedText = "The lookup was stopped. Nothing was changed.";

    // The choices (:233-275) and the line under them (:305).
    public const string ChoicesName = "Apply selected";
    public const string DoiChoice = "DOI";
    public const string TitleChoice = "Title";
    public const string PublicationChoice = "Journal and publication details";
    public const string AbstractChoice = "Abstract and keywords";
    public const string AuthorsChoice = "Add missing structured authors and affiliations";
    public const string Caution =
        "PaperRoute will not change manuscript stage, shelf/location, target journal, or existing author order. New Crossref authors are only added when selected.";

    // Today's window closed without a word; the page says where the change
    // is, in the words of Find Journals' line (EditManuscriptForm.vb:2194).
    public const string Applied = "Applied the Crossref metadata you selected. Save the manuscript page to keep it.";

    // The longest value a row shows whole, as Fill Blanks' rows.
    private const int LongestValue = 160;

    private static readonly StageTexts s_texts = new(
        title: Title,
        runLabel: "Look Up",
        stopped: StoppedText,
        stoppedEarly: StoppedText,
        nothingFound: string.Empty,
        applyLabel: _ => "Apply Selected",
        backLabel: "Back")
    {
        Lead = Introduction,
        ReviewLead = Caution,
        CloseLabel = "Cancel",
        ReviewListName = ChoicesName,
    };

    private readonly ManuscriptCopyDoor _door;
    private readonly Func<IPublicationSource> _source;

    // Which choices today's rule would check, for the manuscript as last read.
    private bool[] _startedChecked = [];

    // source gives where the lookup asks: Crossref through the core's guarded
    // client under the DOI lookup's own switch, as today's window
    // (CrossrefLookupForm.vb:35); tests give a source of their own.
    public CrossrefMetadataStage(ManuscriptCopyDoor door, Func<IPublicationSource>? source = null)
    {
        ArgumentNullException.ThrowIfNull(door);
        _door = door;
        _source = source ?? (static () => new OnlinePublicationSource(OnlineServiceCatalog.Crossref));

        // LoadCurrentDoi (:454-470): the manuscript's own DOI.
        Input = new CrossrefDoiInput(door.Working.Metadata?.Doi ?? string.Empty);
        Input.PropertyChanged += (_, _) => OnInputChanged();
    }

    public CrossrefDoiInput Input { get; }

    public override StageTexts Texts => s_texts;

    public override string? ServiceId => OnlineServiceCatalog.Crossref;

    public override object? InputPart => Input;

    private string Doi => DoiNormalizer.Normalize(Input.Doi);

    public override IReadOnlyList<FieldProblem> CheckInput() =>
        DoiNormalizer.IsValid(Doi) ? [] : [new FieldProblem(DoiName, InvalidDoi)];

    // Exactly what the lookup sends (CrossrefClient.LookupAsync): the DOI in
    // the address, and the program's name, version and page.
    public override string WhatIsSent() =>
        !DoiNormalizer.IsValid(Doi)
            ? string.Empty
            : "To Crossref (api.crossref.org) this DOI: " + Doi
                + ". With it goes PaperRoute's name, version, and web address. Nothing about you, and nothing else from your library, is sent.";

    public override string TakeSnapshot() => Doi;

    // LookupAsync (:487-576), on the worker, from the DOI alone.
    public override async Task<CrossrefFound> RunAsync(string snapshot, StageRunContext run)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(run);
        run.Progress(LookingUp);
        CrossrefMetadataSuggestion? work;
        try
        {
            work = await _source().LookupDoiAsync(snapshot, run.Cancel).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is JsonException || (ex is InvalidOperationException && ex.Source?.StartsWith("System.Text.Json", StringComparison.Ordinal) == true))
        {
            // An answer that is not what Crossref sends: the reader's own
            // technical sentence is no use to a person (Fill Blanks' words).
            throw new InvalidOperationException(FillBlanksStage.CouldNotRead);
        }

        // "Crossref did not find a work for that DOI." (CrossrefClient.vb:632).
        return work is null ? throw new CrossrefNotFoundException() : new CrossrefFound(snapshot, work);
    }

    // The preview and the choices (:541-548, 601-624), from the copy as it is.
    public override StageReview ReviewOf(CrossrefFound result)
    {
        ArgumentNullException.ThrowIfNull(result);
        List<UseRow> rows = RowsOf(result.Work);
        _startedChecked = [.. rows.Select(row => row.IsChecked)];
        return new StageReview(result, rows, new CrossrefPreview(PreviewOf(result.Work))) { Line = MatchFound };
    }

    // The manuscript was edited, discarded or saved while the review is open;
    // today's window held the page still. Each choice shows what the
    // manuscript has now, and one that started checked because the
    // manuscript had nothing there is unchecked once it has something, so a
    // title typed meanwhile is not replaced unasked. A box is never checked here.
    public void FollowTheManuscript(StageReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        if (review.Result is not CrossrefFound found || _door.Working.Id != _door.ManuscriptId)
        {
            return;
        }

        List<UseRow> now = RowsOf(found.Work);
        for (int index = 0; index < now.Count; index++)
        {
            UseRow shown = review.Rows[index];
            shown.ShowFacts(now[index].Facts);
            if (_startedChecked[index] && !now[index].IsChecked)
            {
                shown.IsChecked = false;
            }

            _startedChecked[index] = now[index].IsChecked;
        }
    }

    private List<UseRow> RowsOf(CrossrefMetadataSuggestion work)
    {
        Manuscript now = _door.Working;
        ManuscriptMetadata metadata = now.Metadata ?? new ManuscriptMetadata();
        List<CrossrefAuthorSuggestion> authors = [.. (work.Authors ?? []).Where(author => author is not null)];
        int held = (now.Authors ?? []).Count(link => link is not null);
        int unknown = authors.Count(author => MatchOf(author) is null);

        return
        [
            Choice(CrossrefChoice.Doi, DoiChoice, true, DoiNormalizer.Normalize(work.Doi), metadata.Doi),
            Choice(CrossrefChoice.Title, TitleChoice,
                string.IsNullOrWhiteSpace(now.Title) && !string.IsNullOrWhiteSpace(work.Title), work.Title, now.Title),
            Choice(CrossrefChoice.Publication, PublicationChoice,
                string.IsNullOrWhiteSpace(metadata.PublicationJournal) && !string.IsNullOrWhiteSpace(work.Journal),
                Details(work.Journal, work.PublishedDate, work.Volume, work.Issue, work.Pages, work.Publisher, work.Url),
                Details(metadata.PublicationJournal, metadata.PublishedDate, metadata.Volume, metadata.Issue, metadata.Pages, metadata.Publisher, metadata.PublicationUrl)),
            Choice(CrossrefChoice.AbstractAndKeywords, AbstractChoice,
                string.IsNullOrWhiteSpace(metadata.AbstractText) && !string.IsNullOrWhiteSpace(work.AbstractText),
                AbstractAndKeywords(work.AbstractText, work.Keywords), AbstractAndKeywords(metadata.AbstractText, metadata.Keywords)),
            Choice(CrossrefChoice.Authors, AuthorsChoice, held == 0 && authors.Count > 0,
                authors.Count == 0 ? string.Empty : Count(authors.Count, "author") + ", " + unknown.ToString(CultureInfo.CurrentCulture) + " new to your library",
                held == 0 ? string.Empty : Count(held, "author")),
        ];
    }

    private static UseRow Choice(CrossrefChoice choice, string label, bool startsChecked, string? found, string? now) =>
        new(choice, label, startsChecked: startsChecked,
            facts: [new RowFact("Crossref", Shown(found, "nothing")), new RowFact("Now", Shown(now, "empty"))]);

    private static string Shown(string? value, string none)
    {
        string text = (value ?? string.Empty).Trim();
        return text.Length == 0 ? none
            : text.Length > LongestValue ? string.Concat(text.AsSpan(0, LongestValue - 3), "...")
            : text;
    }

    private static string Count(int count, string what) =>
        count.ToString(CultureInfo.CurrentCulture) + " " + what + (count == 1 ? string.Empty : "s");

    private static string Details(string? journal, DateTime? published, string? volume, string? issue, string? pages, string? publisher, string? address) =>
        string.Join("; ", new[]
        {
            journal,
            published?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Named("volume", volume),
            Named("issue", issue),
            Named("pages", pages),
            publisher,
            address,
        }.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part!.Trim()));

    private static string? Named(string name, string? value) => string.IsNullOrWhiteSpace(value) ? null : name + " " + value.Trim();

    private static string AbstractAndKeywords(string? abstractText, IEnumerable<string>? keywords)
    {
        string words = string.Join("; ", (keywords ?? []).Where(keyword => !string.IsNullOrWhiteSpace(keyword)).Select(keyword => keyword.Trim()));
        return string.Join("  ", new[]
        {
            string.IsNullOrWhiteSpace(abstractText) ? null : abstractText.Trim(),
            words.Length == 0 ? null : "Keywords: " + words,
        }.Where(part => part is not null));
    }

    // BuildPreview (:626-760): each field Crossref has on its line, then the
    // abstract, then the authors with whether the library holds them.
    private string PreviewOf(CrossrefMetadataSuggestion work)
    {
        var text = new StringBuilder();
        void Line(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                text.Append(label).Append(": ").AppendLine(value);
            }
        }

        Line("DOI", work.Doi);
        Line("Title", work.Title);
        Line("Journal", work.Journal);
        Line("Published", work.PublishedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Line("Volume", work.Volume);
        Line("Issue", work.Issue);
        Line("Pages", work.Pages);
        Line("Publisher", work.Publisher);
        Line("URL", work.Url);
        List<string> keywords = [.. (work.Keywords ?? []).Where(keyword => keyword is not null)];
        if (keywords.Count > 0)
        {
            Line("Keywords", string.Join("; ", keywords));
        }

        if (!string.IsNullOrWhiteSpace(work.AbstractText))
        {
            text.AppendLine().AppendLine("Abstract").AppendLine(work.AbstractText);
        }

        List<CrossrefAuthorSuggestion> authors = [.. (work.Authors ?? []).Where(author => author is not null)];
        if (authors.Count > 0)
        {
            text.AppendLine().AppendLine("Authors");
            for (int index = 0; index < authors.Count; index++)
            {
                CrossrefAuthorSuggestion author = authors[index];
                text.Append((index + 1).ToString(CultureInfo.CurrentCulture)).Append(". ").Append(author.DisplayName);
                if (!string.IsNullOrWhiteSpace(author.Orcid))
                {
                    text.Append(" | ORCID ").Append(OrcidIdentifierService.Normalize(author.Orcid));
                }

                text.Append(" | ").AppendLine(MatchOf(author) is { } match ? "matches " + match.DisplayName : "new author");
            }
        }

        return text.ToString().Trim();
    }

    // DescribeAuthorMatch (:762-820): by ORCID iD first, then by name.
    private AuthorRecord? MatchOf(CrossrefAuthorSuggestion author)
    {
        List<AuthorRecord> people = [.. (_door.Library.Authors ?? []).Where(person => person is not null)];
        string orcid = OrcidIdentifierService.Normalize(author.Orcid ?? string.Empty);
        AuthorRecord? byOrcid = orcid.Length == 0 ? null
            : people.FirstOrDefault(person => string.Equals(OrcidIdentifierService.Normalize(person.Orcid ?? string.Empty), orcid, StringComparison.OrdinalIgnoreCase));
        return byOrcid
            ?? people.FirstOrDefault(person => string.Equals((person.DisplayName ?? string.Empty).Trim(), (author.DisplayName ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase));
    }

    // ApplySelected (:578-599) and the page's part after it
    // (EditManuscriptForm.vb:2640-2671): the core's apply on a clone of the
    // copy as it is now and on copies of the library's lists, then what it
    // changed into the copy through the door.
    public override Task<StageOutcome> ApplyAsync(StageReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        var found = (CrossrefFound)review.Result;
        HashSet<CrossrefChoice> chosen = [.. review.CheckedRows.Select(row => (CrossrefChoice)row.Id)];
        string whyNot = _door.WhyNot();
        if (whyNot.Length > 0)
        {
            return Task.FromResult(StageOutcome.Refused(whyNot));
        }

        AuthorLibraryData library = _door.Library;
        var scratch = new AuthorLibraryData
        {
            Authors = [.. library.Authors ?? []],
            Affiliations = [.. library.Affiliations ?? []],
        };
        Manuscript trial = ManuscriptCloneService.CloneManuscript(_door.Working);
        CrossrefApplyService.Apply(found.Work, trial, scratch, new CrossrefApplyOptions
        {
            ApplyDoi = chosen.Contains(CrossrefChoice.Doi),
            ApplyTitle = chosen.Contains(CrossrefChoice.Title),
            ApplyPublicationDetails = chosen.Contains(CrossrefChoice.Publication),
            ApplyAbstractAndKeywords = chosen.Contains(CrossrefChoice.AbstractAndKeywords),
            AddMissingAuthors = chosen.Contains(CrossrefChoice.Authors),
        });

        HashSet<Guid> heldPeople = [.. (library.Authors ?? []).Where(person => person is not null).Select(person => person.Id)];
        HashSet<Guid> heldPlaces = [.. (library.Affiliations ?? []).Where(place => place is not null).Select(place => place.Id)];
        List<AuthorRecord> people = [.. scratch.Authors.Where(person => person is not null && !heldPeople.Contains(person.Id))];
        List<AffiliationRecord> places = [.. scratch.Affiliations.Where(place => place is not null && !heldPlaces.Contains(place.Id))];
        bool title = chosen.Contains(CrossrefChoice.Title);
        whyNot = _door.Apply(
            working =>
            {
                // Title ticked asks for Crossref's title; unticked leaves the
                // page's own alone (EditManuscriptForm.vb:2664-2670, #358).
                if (title)
                {
                    working.Title = trial.Title;
                }

                working.Metadata = trial.Metadata;
                working.Authors = trial.Authors;
                working.WorkType = trial.WorkType;
            },
            people,
            places);
        return Task.FromResult(whyNot.Length > 0 ? StageOutcome.Refused(whyNot) : StageOutcome.Done(Applied));
    }
}

// The five choices of "Apply selected", in today's order.
public enum CrossrefChoice
{
    Doi,
    Title,
    Publication,
    AbstractAndKeywords,
    Authors,
}

// What the lookup found: the DOI asked for and Crossref's work.
public sealed record CrossrefFound(string Doi, CrossrefMetadataSuggestion Work);

// The input part: the DOI box.
public sealed partial class CrossrefDoiInput : ObservableObject
{
    [ObservableProperty]
    private string _doi;

    public CrossrefDoiInput(string doi)
    {
        ArgumentNullException.ThrowIfNull(doi);
        _doi = doi;
    }
}

// The review's extra part: Crossref's record as today's preview box reads.
public sealed record CrossrefPreview(string Text);
