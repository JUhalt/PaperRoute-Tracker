using System.Globalization;

namespace PaperRoute.ViewModels.Online;

// The words of a possible publication, today's, word for word, shared by the
// Deadlines row (#432, build 17, DEADLINEREMIND) and the Check for
// Publications panel (PUBCHECK): Mark Published's confirmation
// (Forms\MarkPublishedForm.vb:14-118), PublicationActions' description, source
// and address (:122-160), Review Match's two boxes (:163-176, map rows 150 and
// 151) and the lines Form1 leaves after Mark Published and Ignore Match
// (Form1.Publications.vb:89-118).
public static class PublicationWords
{
    // The actions' names (Form1.Deadlines.vb:340-343; MarkPublishedForm.vb:20, 102).
    public const string ReviewMatch = "Review Match";

    public const string MarkPublished = "Mark Published";

    public const string MarkPublishedCaption = "Mark as Published";

    public const string Cancel = "Cancel";

    // The confirmation's list and its last line (MarkPublishedForm.vb:55-91).
    public const string WillChange = "PaperRoute will:";

    public const string LeftAsRecorded = "Recorded submissions and decisions are left as they are.";

    // Review Match (MarkPublishedForm.vb:163-176): a match with nowhere to
    // go, and a browser that did not open.
    public const string NoAddress = "This match has no DOI or web address to open.";

    public const string CouldNotOpen = "PaperRoute could not open the web page.";

    // Ignore Match's line once saved (Form1.Publications.vb:112-114).
    public const string Ignored = "Ignored the possible publication. Later checks will not show it again.";

    // The confirmation's question (MarkPublishedForm.vb:38-45), for the
    // manuscript's title as a result line names it.
    public static string MarkQuestion(string title) => "Mark \"" + title + "\" as published?";

    // Mark Published's line once saved (Form1.Publications.vb:97-98).
    public static string Marked(string title) => "Marked \"" + title + "\" published.";

    // The title the two lines above name: the record's, trimmed, or "(Untitled manuscript)".
    public static string TitleOf(Manuscript manuscript) => ReminderService.SafeManuscriptTitle(manuscript);

    // "Title" · Journal · date · DOI (PublicationActions.Describe, :126-133).
    public static string Describe(PublicationMatch match)
    {
        ArgumentNullException.ThrowIfNull(match);
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(match.Title))
        {
            parts.Add("\"" + match.Title.Trim() + "\"");
        }

        if (!string.IsNullOrWhiteSpace(match.Journal))
        {
            parts.Add(match.Journal.Trim());
        }

        if (match.PublishedDate.HasValue)
        {
            parts.Add(match.PublishedDate.Value.ToString("MMM d, yyyy", CultureInfo.CurrentCulture));
        }

        if (!string.IsNullOrWhiteSpace(match.Doi))
        {
            parts.Add("DOI " + match.Doi);
        }

        return string.Join("  ·  ", parts);
    }

    // Where the match was found (PublicationActions.SourceText, :136-143).
    public static string SourceText(PublicationMatch match)
    {
        ArgumentNullException.ThrowIfNull(match);
        return match.Source switch
        {
            PublicationMatchSource.Doi => "The manuscript's DOI now resolves to this article.",
            PublicationMatchSource.Preprint => "The manuscript's preprint links to this published version.",
            PublicationMatchSource.Orcid => "The ORCID record lists a work with the same title.",
            _ => "Crossref lists a work with the same title.",
        };
    }

    // The DOI's landing page, or the work's own web address; null for none,
    // or for one that is not http or https (PublicationActions.MatchUri, :147-153).
    public static Uri? MatchUri(PublicationMatch match)
    {
        ArgumentNullException.ThrowIfNull(match);
        string? address = string.IsNullOrWhiteSpace(match.Doi) ? match.Url : "https://doi.org/" + match.Doi;
        if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? target))
        {
            return null;
        }

        return target.Scheme == Uri.UriSchemeHttps || target.Scheme == Uri.UriSchemeHttp ? target : null;
    }
}
