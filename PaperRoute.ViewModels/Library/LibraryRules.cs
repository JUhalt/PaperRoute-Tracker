using System.Globalization;
using PaperRoute.ViewModels.Board;

namespace PaperRoute.ViewModels.Library;

// The Library table's rules that live only in Form1 today, ported as they
// are (Form1.Shell.vb:1770-1903): what a row shows, the filter, the shelf
// names and the comparison the grid's sort makes. The texts the core owns
// are called, never written again: the stage name (BoardRules.FormatStage,
// today's Form1.FormatStage), RouteSummaryService.Describe and
// WorkTypeService.DisplayName.
internal static class LibraryRules
{
    // Form1.Shell.vb FormatShelf (:1892-1903): any other value is the
    // Pipeline, as today (the Board's ShelfName names it by its enum name).
    public static string FormatShelf(ManuscriptLocation location) => location switch
    {
        ManuscriptLocation.FileDrawer => "File Drawer",
        ManuscriptLocation.Published => "Published",
        _ => "Pipeline",
    };

    // Days in the stage, counted on the Pipeline only, and only for a stage
    // entered on a real day that is not after today; none otherwise
    // (LibraryRowValues, :1835-1839).
    public static int? DaysInStage(Manuscript manuscript, DateTime today)
    {
        DateTime entered = manuscript.StageEnteredDate.Date;
        return manuscript.Location == ManuscriptLocation.Pipeline && entered > DateTime.MinValue.Date && entered <= today.Date
            ? (today.Date - entered).Days
            : null;
    }

    // The stage's name (Form1.vb FormatStage, :5083-5116).
    public static string FormatStage(PaperStage stage) => BoardRules.FormatStage(stage);

    // The route's one line (RouteSummaryService.Describe(manuscript).Text).
    public static string RouteText(Manuscript manuscript) => RouteSummaryService.Describe(manuscript)?.Text ?? string.Empty;

    // The type's name, blank while it is not specified (:1847).
    public static string TypeText(WorkType type) => type == WorkType.Unspecified ? string.Empty : WorkTypeService.DisplayName(type);

    // The tags, joined by a comma and a space (:1848).
    public static string TagsText(IEnumerable<string>? tags) => string.Join(", ", tags ?? []);

    // The filter (FillLibraryGrid, :1792-1796): a row is listed when one of
    // the texts it shows holds the filter, in the current culture, ignoring
    // case. Days in stage is a number, not a text, so it is not searched.
    // An empty filter lists every row.
    public static bool Matches(LibraryRowViewModel row, string filter)
    {
        if (filter.Length == 0)
        {
            return true;
        }

        foreach (string text in row.Texts)
        {
            if (text.Contains(filter, StringComparison.CurrentCultureIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // The comparison of the grid's automatic sort (DataGridView sorts its
    // cells' values with Comparer.Default): texts in the current culture,
    // days as numbers, a row with no days before any with them. Ties are
    // left to the caller, which keeps the order shown.
    public static int Compare(LibraryRowViewModel x, LibraryRowViewModel y, LibraryColumn column)
    {
        if (column == LibraryColumn.Days)
        {
            return (x.Days, y.Days) switch
            {
                (null, null) => 0,
                (null, _) => -1,
                (_, null) => 1,
                ({ } left, { } right) => left.CompareTo(right),
            };
        }

        return CultureInfo.CurrentCulture.CompareInfo.Compare(x.Text(column), y.Text(column), CompareOptions.None);
    }
}
