namespace PaperRoute.ViewModels.Stage;

// Select all and Select none over a review's rows (build 7's design, 2.2 rule
// 14), with today's labels: "Select All" and "Select None" (ORCID,
// OrcidLookupForm.vb:336, 340), "Select All New" and "Select None"
// (BibliographyImportForm.vb:148, 153). Check for Publications' "Select all"
// and "Select none" (PublicationCheckForm.vb:174-189) act on its input list,
// the manuscripts to check, before the run, and its count line and "Check N
// Manuscripts" (:250-256) count that list: they belong to that adapter's
// input part (ST8), as Fill Blanks' counting "Look Up N Manuscripts" does
// (FillBlanksForm.vb:143, ST7b), not to this review action. Select all sets each row's box to
// whether the row can be used and passes the filter, as today's Select All
// New sets each box to "not a duplicate" (BibliographyImportForm.vb
// SelectAllNew); a row that cannot be used is never checked.
public sealed class SelectAction
{
    public SelectAction(string allLabel, string noneLabel, Func<UseRow, bool>? filter = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(allLabel);
        ArgumentException.ThrowIfNullOrWhiteSpace(noneLabel);
        AllLabel = allLabel;
        NoneLabel = noneLabel;
        Filter = filter;
    }

    public string AllLabel { get; }

    public string NoneLabel { get; }

    // Null: every usable row. "Select All New": every usable row that is not
    // a duplicate.
    public Func<UseRow, bool>? Filter { get; }

    // == ORCID import (#430, build 15, LIBORCID) ==
    // Null: both buttons act on every row. ORCID's Select All and Select None
    // stood on its Works tab and set the works alone (OrcidLookupForm.vb:
    // 344-356, SetAllWorkChecks): a row outside the scope keeps its box.
    public Func<UseRow, bool>? Scope { get; init; }
}
