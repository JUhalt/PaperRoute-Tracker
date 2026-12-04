namespace PaperRoute.ViewModels.Stage;

// Select all and Select none over a review's rows (build 7's design, 2.2 rule
// 14), with today's labels: "Select all" and "Select none" (Check for
// Publications, PublicationCheckForm.vb:174), "Select All" and "Select None"
// (ORCID, OrcidLookupForm.vb:336, 340), "Select All New" and "Select None"
// (BibliographyImportForm.vb:148, 153). Select all sets each row's box to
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
}
