using System.Globalization;

namespace PaperRoute.ViewModels.Library;

// The rules of the Library's Authors & Affiliations view (#430), kept apart
// from the view so its tests read them alone: today's lists' order, the
// checks of today's Add / Edit Author and Add / Edit Affiliation windows in
// their order and words (AuthorEditForm.vb:248-330, AffiliationEditForm.vb:
// 219-256), the records their Save makes, and the in-use counts and words of
// today's Delete (AuthorLibraryForm.vb:869-1083, 1202-1245).
public static class AuthorsRules
{
    // The fields a check of Save names, as a problem names them: the name's
    // problem shows under Given name, where today's check put the keyboard.
    public const string NameField = "Name";
    public const string OrcidField = "Orcid";
    public const string InstitutionField = "Institution";

    // Today's checks (AuthorEditForm.vb:263, 288; AffiliationEditForm.vb:230).
    public const string NameRequired = "Enter a name or a display-name override.";
    public const string OrcidInvalid = "Enter a valid ORCID iD, including its checksum. Example: 0000-0002-1825-0097.";
    public const string InstitutionRequired = "Please enter the institution or organization.";

    // Today's lists (RefreshLists, AuthorLibraryForm.vb:403-516): by display
    // name in the current culture, ignoring case; ties keep the library's
    // order, as OrderBy does.
    public static IEnumerable<AuthorRecord> Ordered(IEnumerable<AuthorRecord> authors)
    {
        ArgumentNullException.ThrowIfNull(authors);
        return authors.Where(author => author is not null).OrderBy(author => author.DisplayName, StringComparer.CurrentCultureIgnoreCase);
    }

    public static IEnumerable<AffiliationRecord> Ordered(IEnumerable<AffiliationRecord> affiliations)
    {
        ArgumentNullException.ThrowIfNull(affiliations);
        return affiliations.Where(affiliation => affiliation is not null).OrderBy(affiliation => affiliation.DisplayName, StringComparer.CurrentCultureIgnoreCase);
    }

    // Save's checks of a person, in today's order (SaveAuthor,
    // AuthorEditForm.vb:248-299): a given name, a family name or a display
    // override (a middle name or a suffix alone is not a name); then an ORCID
    // iD, when one is typed, normalized and valid with its checksum.
    public static (string Field, string Message)? Check(AuthorFields fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        if (string.IsNullOrWhiteSpace(fields.DisplayNameOverride) && string.IsNullOrWhiteSpace(fields.GivenName) && string.IsNullOrWhiteSpace(fields.FamilyName))
        {
            return (NameField, NameRequired);
        }

        string orcid = OrcidIdentifierService.Normalize(fields.Orcid);
        if (!string.IsNullOrWhiteSpace(orcid) && !OrcidIdentifierService.IsValid(orcid))
        {
            return (OrcidField, OrcidInvalid);
        }

        return null;
    }

    // The record Save writes (AuthorEditForm.vb:301-330): every text trimmed,
    // the ORCID iD normalized, the source's id and its ORCID check date kept;
    // a new person has a new id.
    public static AuthorRecord Written(AuthorRecord? source, AuthorFields fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        return new AuthorRecord
        {
            Id = source?.Id ?? Guid.NewGuid(),
            GivenName = Trimmed(fields.GivenName),
            MiddleName = Trimmed(fields.MiddleName),
            FamilyName = Trimmed(fields.FamilyName),
            Suffix = Trimmed(fields.Suffix),
            DisplayNameOverride = Trimmed(fields.DisplayNameOverride),
            Orcid = OrcidIdentifierService.Normalize(fields.Orcid),
            OrcidLastCheckedUtc = source?.OrcidLastCheckedUtc,
            Notes = Trimmed(fields.Notes),
            IsMe = fields.IsMe,
        };
    }

    // A person's fields as the panel shows them (LoadSource, :230-246).
    public static AuthorFields FieldsOf(AuthorRecord? record) => record is null
        ? new AuthorFields()
        : new AuthorFields
        {
            GivenName = record.GivenName ?? string.Empty,
            MiddleName = record.MiddleName ?? string.Empty,
            FamilyName = record.FamilyName ?? string.Empty,
            Suffix = record.Suffix ?? string.Empty,
            DisplayNameOverride = record.DisplayNameOverride ?? string.Empty,
            Orcid = record.Orcid ?? string.Empty,
            IsMe = record.IsMe,
            Notes = record.Notes ?? string.Empty,
        };

    // Save's check of an affiliation (AffiliationEditForm.vb:219-239).
    public static (string Field, string Message)? Check(AffiliationFields fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        return string.IsNullOrWhiteSpace(fields.Institution) ? (InstitutionField, InstitutionRequired) : null;
    }

    // The affiliation Save writes (:241-256): every text trimmed, the
    // source's id kept.
    public static AffiliationRecord Written(AffiliationRecord? source, AffiliationFields fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        return new AffiliationRecord
        {
            Id = source?.Id ?? Guid.NewGuid(),
            Institution = Trimmed(fields.Institution),
            Department = Trimmed(fields.Department),
            City = Trimmed(fields.City),
            Region = Trimmed(fields.Region),
            Country = Trimmed(fields.Country),
            Notes = Trimmed(fields.Notes),
        };
    }

    // A box's text trimmed, as today's Save trims it; a box a view emptied to
    // no text at all (a text box may give null for it) is the empty text.
    private static string Trimmed(string? text) => string.IsNullOrWhiteSpace(text) ? string.Empty : text.Trim();

    public static AffiliationFields FieldsOf(AffiliationRecord? record) => record is null
        ? new AffiliationFields()
        : new AffiliationFields
        {
            Institution = record.Institution ?? string.Empty,
            Department = record.Department ?? string.Empty,
            City = record.City ?? string.Empty,
            Region = record.Region ?? string.Empty,
            Country = record.Country ?? string.Empty,
            Notes = record.Notes ?? string.Empty,
        };

    // The manuscripts that name the person, 1 or 0 for each
    // (CountAuthorUsage, AuthorLibraryForm.vb:1202-1222).
    public static int AuthorUsage(IEnumerable<Manuscript> manuscripts, Guid authorId)
    {
        ArgumentNullException.ThrowIfNull(manuscripts);
        return manuscripts.Count(manuscript => manuscript?.Authors is { } authors && authors.Any(link => link is not null && link.AuthorId == authorId));
    }

    // The manuscript authors assigned the affiliation (CountAffiliationUsage,
    // :1225-1245).
    public static int AffiliationUsage(IEnumerable<Manuscript> manuscripts, Guid affiliationId)
    {
        ArgumentNullException.ThrowIfNull(manuscripts);
        return manuscripts
            .Where(manuscript => manuscript?.Authors is not null)
            .Sum(manuscript => manuscript.Authors.Count(link => link?.AffiliationIds is { } ids && ids.Contains(affiliationId)));
    }

    // The person's affiliations: those a manuscript assigns the person, each
    // once, by display name as the Affiliations list orders them. A reusable
    // person record holds no affiliations of its own (Models\AuthorRecord.vb);
    // each manuscript chooses them in its Authors section.
    public static IReadOnlyList<string> AffiliationsOf(IEnumerable<Manuscript> manuscripts, IEnumerable<AffiliationRecord> affiliations, Guid authorId)
    {
        ArgumentNullException.ThrowIfNull(manuscripts);
        ArgumentNullException.ThrowIfNull(affiliations);
        var assigned = new HashSet<Guid>(manuscripts
            .Where(manuscript => manuscript?.Authors is not null)
            .SelectMany(manuscript => manuscript.Authors)
            .Where(link => link is not null && link.AuthorId == authorId && link.AffiliationIds is not null)
            .SelectMany(link => link.AffiliationIds));
        return [.. Ordered(affiliations).Where(affiliation => assigned.Contains(affiliation.Id)).Select(affiliation => affiliation.DisplayName)];
    }

    // Today's in-use notices (AuthorLibraryForm.vb:889-905, 1038-1054), word
    // for word; the manuscript page's note never applies on the Library page,
    // whose counts read the library as saved.
    public static string AuthorInUse(string name, int count) =>
        "'" + name + "' is used by " + Number(count)
        + (count == 1 ? " manuscript. Remove the author from that manuscript" : " manuscripts. Remove the author from those manuscripts")
        + " before deleting the reusable author record.";

    public static string AffiliationInUse(string name, int count) =>
        "'" + name + "' is used by " + Number(count)
        + (count == 1 ? " manuscript author. Remove that affiliation assignment" : " manuscript authors. Remove those affiliation assignments")
        + " before deleting it.";

    // Today's delete questions (:909-918, 1058-1067).
    public static string DeleteAuthorQuestion(string name) => "Delete the reusable author '" + name + "'?";

    public static string DeleteAffiliationQuestion(string name) => "Delete the reusable affiliation '" + name + "'?";

    // The rows' counts, in the in-use notices' words.
    public static string ManuscriptsLine(int count) =>
        "Used by " + Number(count) + (count == 1 ? " manuscript" : " manuscripts");

    public static string ManuscriptAuthorsLine(int count) =>
        "Used by " + Number(count) + (count == 1 ? " manuscript author" : " manuscript authors");

    // Integer.ToString, as today's notices write a count.
    private static string Number(int count) => count.ToString(CultureInfo.CurrentCulture);
}

// A person's fields as typed in the panel, in today's order.
public sealed record AuthorFields
{
    public string GivenName { get; init; } = string.Empty;

    public string MiddleName { get; init; } = string.Empty;

    public string FamilyName { get; init; } = string.Empty;

    public string Suffix { get; init; } = string.Empty;

    public string DisplayNameOverride { get; init; } = string.Empty;

    public string Orcid { get; init; } = string.Empty;

    public bool IsMe { get; init; }

    public string Notes { get; init; } = string.Empty;
}

// An affiliation's fields as typed in the panel, in today's order.
public sealed record AffiliationFields
{
    public string Institution { get; init; } = string.Empty;

    public string Department { get; init; } = string.Empty;

    public string City { get; init; } = string.Empty;

    public string Region { get; init; } = string.Empty;

    public string Country { get; init; } = string.Empty;

    public string Notes { get; init; } = string.Empty;
}
