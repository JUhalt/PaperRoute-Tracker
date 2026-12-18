using System.Globalization;
using System.Text.Json;

namespace PaperRoute.ViewModels.Journals;

// The Journals page's rules, kept apart from the page so its tests read them
// alone: the list's order and search, the checks of Save in today's order
// and words, and the record Save writes. The order and the search are the
// Journal Library chooser's (Shared/JournalChooserViewModel), so the page
// and the chooser list a library alike; neither refuses a name the library
// already holds, as today's Edit journal does not (JournalEditForm.vb:
// 1068-1187), so a journal added in the chooser and one added here are the
// same kind of record.
public static class JournalRules
{
    // Today's checks of Save (SaveJournal, JournalEditForm.vb:1073-1144).
    public const string NameRequired = "Enter a journal name.";

    // The fields Save checks, as a problem names them, in the panel's order.
    public const string NameField = "Name";
    public const string IssnsField = "Issns";
    public const string HomepageField = "Homepage";
    public const string AimsScopeField = "AimsScope";
    public const string InstructionsField = "Instructions";
    public const string BoardField = "Board";
    public const string PortalField = "Portal";

    // The five links' labels as today's URL check names them (:1116-1130).
    public const string HomepageCheckName = "Journal homepage";
    public const string PortalCheckName = "Submission portal";
    public const string AimsScopeCheckName = "Aims and scope";
    public const string InstructionsCheckName = "Author instructions";
    public const string BoardCheckName = "Editorial board";

    // Today's list order (RefreshList, JournalLibraryForm.vb:301-322):
    // favourites, then the watch list, then by name in the current culture,
    // ignoring case.
    public static IEnumerable<JournalRecord> Ordered(IEnumerable<JournalRecord> journals)
    {
        ArgumentNullException.ThrowIfNull(journals);
        return journals
            .OrderByDescending(journal => journal.IsFavorite)
            .ThenByDescending(journal => journal.IsShortlisted)
            .ThenBy(journal => journal.Name ?? string.Empty, StringComparer.CurrentCultureIgnoreCase);
    }

    // The chooser's search: the name or the publisher contains the text
    // (today's Choose Journal window), or an ISSN does; an empty search finds
    // every journal.
    public static bool Finds(JournalRecord journal, string search)
    {
        ArgumentNullException.ThrowIfNull(journal);
        string text = (search ?? string.Empty).Trim();
        return text.Length == 0 ||
            (journal.Name ?? string.Empty).Contains(text, StringComparison.CurrentCultureIgnoreCase) ||
            (journal.Publisher ?? string.Empty).Contains(text, StringComparison.CurrentCultureIgnoreCase) ||
            (journal.Issns ?? []).Any(issn => issn is not null && issn.Contains(text, StringComparison.OrdinalIgnoreCase));
    }

    // "N reusable journal(s)." (SelectionChanged, :378-380).
    public static string CountLine(int count) =>
        count.ToString(CultureInfo.CurrentCulture) + (count == 1 ? " reusable journal." : " reusable journals.");

    // "Target of N manuscript(s)" (:387-399): the manuscripts whose target
    // journal is linked to the record.
    public static string TargetLine(IEnumerable<Manuscript> manuscripts, Guid id)
    {
        ArgumentNullException.ThrowIfNull(manuscripts);
        int count = manuscripts.Count(manuscript => manuscript is not null && manuscript.TargetJournalId == id);
        return "Target of " + count.ToString(CultureInfo.CurrentCulture) + (count == 1 ? " manuscript" : " manuscripts");
    }

    // Whether a manuscript or one of its submissions is linked to the record
    // (DeleteSelected, :527-553): such a journal is not deleted.
    public static bool IsInUse(IEnumerable<Manuscript> manuscripts, Guid id)
    {
        ArgumentNullException.ThrowIfNull(manuscripts);
        return manuscripts.Any(manuscript =>
            manuscript is not null &&
            (manuscript.TargetJournalId == id ||
             (manuscript.Submissions ?? []).Any(submission => submission is not null && submission.JournalId == id)));
    }

    // The first problem of today's checks, in today's order, or null: the
    // name, the ISSNs, then the five links (:1073-1144).
    public static (string Field, string Message)? Check(JournalFields fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        if (string.IsNullOrWhiteSpace(fields.Name))
        {
            return (NameField, NameRequired);
        }

        (List<string> valid, List<string> invalid) = IssnService.ParseList(fields.Issns ?? string.Empty);
        if (invalid.Count > 0)
        {
            return (IssnsField, "\"" + invalid[0] + "\" isn't a valid ISSN. An ISSN has eight characters, such as 1932-6203, and the last one can be X.");
        }

        if (valid.Count > IssnService.MaximumPerJournal)
        {
            return (IssnsField, "A journal can have at most " + IssnService.MaximumPerJournal.ToString(CultureInfo.CurrentCulture) + " ISSNs.");
        }

        foreach ((string field, string label, string? text) in Links(fields))
        {
            if (!IsOptionalHttpUrl(text))
            {
                return (field, label + " must be a valid http:// or https:// address.");
            }
        }

        return null;
    }

    // The record Save writes (:1146-1182): a copy of the journal edited with
    // only the panel's fields replaced, so what the panel does not edit (its
    // checklist, its facts, where each came from) survives; or a new record.
    // Texts are trimmed and empty links stored empty. New ISSNs drop the ids
    // of the open indexes, which belonged to the old ones. Call only once
    // Check has found nothing.
    public static JournalRecord Written(JournalRecord? source, JournalFields fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        JournalRecord result = source is null ? new JournalRecord { Id = Guid.NewGuid() } : Copy(source);
        List<string> issns = IssnService.ParseList(fields.Issns ?? string.Empty).Valid;
        result.Name = (fields.Name ?? string.Empty).Trim();
        result.Publisher = (fields.Publisher ?? string.Empty).Trim();
        result.HomepageUrl = Trimmed(fields.HomepageUrl);
        result.SubmissionPortalUrl = Trimmed(fields.SubmissionPortalUrl);
        if (!(result.Issns ?? []).SequenceEqual(issns))
        {
            result.OpenAlexId = string.Empty;
            result.DoajId = string.Empty;
        }

        result.Issns = issns;
        result.AimsScopeUrl = Trimmed(fields.AimsScopeUrl);
        result.AuthorInstructionsUrl = Trimmed(fields.AuthorInstructionsUrl);
        result.EditorialBoardUrl = Trimmed(fields.EditorialBoardUrl);
        result.Notes = (fields.Notes ?? string.Empty).Trim();
        result.IsFavorite = fields.IsFavorite;
        result.IsShortlisted = fields.IsWatchList;
        return result;
    }

    // A deep copy of a record, every list and fact its own.
    public static JournalRecord Copy(JournalRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return JsonSerializer.Deserialize<JournalRecord>(JsonSerializer.Serialize(record)) ?? new JournalRecord { Id = record.Id };
    }

    // The fields of a record as the panel shows them (LoadSource, :609-640):
    // the ISSNs joined by ", ".
    public static JournalFields FieldsOf(JournalRecord? record) => record is null
        ? new JournalFields()
        : new JournalFields
        {
            Name = record.Name ?? string.Empty,
            Publisher = record.Publisher ?? string.Empty,
            Issns = string.Join(", ", record.Issns ?? []),
            HomepageUrl = record.HomepageUrl ?? string.Empty,
            AimsScopeUrl = record.AimsScopeUrl ?? string.Empty,
            AuthorInstructionsUrl = record.AuthorInstructionsUrl ?? string.Empty,
            EditorialBoardUrl = record.EditorialBoardUrl ?? string.Empty,
            SubmissionPortalUrl = record.SubmissionPortalUrl ?? string.Empty,
            IsFavorite = record.IsFavorite,
            IsWatchList = record.IsShortlisted,
            Notes = record.Notes ?? string.Empty,
        };

    // Today's NormalizeOptionalHttpUrl's test (UrlSafetyService.vb:47-73):
    // empty, or an absolute http or https address once trimmed.
    public static bool IsOptionalHttpUrl(string? text) =>
        string.IsNullOrWhiteSpace(text) || UrlSafetyService.IsSafeHttpUrl(text.Trim());

    // The five links in the order today's Save checks them (:1116-1130).
    private static IEnumerable<(string Field, string Label, string? Text)> Links(JournalFields fields) =>
    [
        (HomepageField, HomepageCheckName, fields.HomepageUrl),
        (PortalField, PortalCheckName, fields.SubmissionPortalUrl),
        (AimsScopeField, AimsScopeCheckName, fields.AimsScopeUrl),
        (InstructionsField, InstructionsCheckName, fields.AuthorInstructionsUrl),
        (BoardField, BoardCheckName, fields.EditorialBoardUrl),
    ];

    private static string Trimmed(string? text) => string.IsNullOrWhiteSpace(text) ? string.Empty : text.Trim();
}

// The panel's fields as typed: today's Journal tab (CreateGeneralTab,
// JournalEditForm.vb:187-343).
public sealed record JournalFields
{
    public string Name { get; init; } = string.Empty;

    public string Publisher { get; init; } = string.Empty;

    public string Issns { get; init; } = string.Empty;

    public string HomepageUrl { get; init; } = string.Empty;

    public string AimsScopeUrl { get; init; } = string.Empty;

    public string AuthorInstructionsUrl { get; init; } = string.Empty;

    public string EditorialBoardUrl { get; init; } = string.Empty;

    public string SubmissionPortalUrl { get; init; } = string.Empty;

    public bool IsFavorite { get; init; }

    public bool IsWatchList { get; init; }

    public string Notes { get; init; } = string.Empty;
}
