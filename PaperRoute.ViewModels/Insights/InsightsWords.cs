using System.Globalization;

namespace PaperRoute.ViewModels.Insights;

// The Insights page's words (#433), each as today's page has it
// (ManuscriptPipeline\Form1.Insights.vb, line numbers there), and the ways it
// writes a number of days and a median.
public static class InsightsWords
{
    public const string PageTitle = "Insights";

    // The page's line (:140). Its last sentence, on Your Citations, is shown
    // once that tab is built (CITATIONS, part of #422), so the line never
    // names a tab the page does not have.
    public const string Description = "How your work has moved through journals, from your own PaperRoute records. Calculated on this computer; missing dates are left out, never estimated.";
    public const string CitationsSentence = " Your Citations adds figures from OpenAlex, only when you update them.";

    // While library work runs nothing is read; the page says it waits (:216).
    public const string Calculating = "Calculating from your records...";

    // The four figures across the top (:166, 388-398).
    public const string GlanceName = "At a glance";
    public const string NoValue = "—";
    public const string FirstDecisionCaption = "median to a first decision";
    public const string AcceptanceCaption = "median from first submission to acceptance";

    // The views (:184-187).
    public const string JournalsTab = "Your Journals";
    public const string RoutesTab = "Your Routes";
    public const string MapTab = "Route Map";
    public const string ViewsName = "Insights views";

    // Your Journals (:460-505).
    public const string JournalsTableName = "Your journals. Press Enter to see the manuscripts sent to the selected journal.";
    public const string JournalsEmpty = "No submissions recorded yet. Record one on a manuscript's Submissions tab, and your history with each journal appears here.";
    public const string JournalHelp = "Press Enter to see the manuscripts sent to this journal.";

    // Your Routes (:513-556).
    public const string RoutesTableName = "Your routes. Press Enter to open the selected manuscript.";
    public const string RoutesEmpty = "No routes yet. A manuscript's route begins with its first recorded submission.";
    public const string RouteHelp = "Press Enter to open this manuscript.";

    // "Showing manuscripts sent to X  ·  Show all" while a journal is chosen (:359).
    public const string ScopeStart = "Showing manuscripts sent to ";
    public const string ShowAll = "Show all";

    // The Route Map (:600-689, and RouteMapChart in Controls\RouteMapControls.vb).
    public const string MapName = "Route Map";
    public const string NoPublishedRoutes = "No published routes yet. A route is drawn from a manuscript's first recorded submission to its publication date.";
    public const string IncludeUnfinished = "Include work not yet published";
    public const string PublishedOnly = "Show published routes only";
    public const string NoRoutesToDraw = "No routes to draw yet.";
    public const string ManuscriptHeading = "Manuscript";
    public const string DaysHeading = "Days";
    public const string OpenHint = "Click a route, or select it and press Enter, to open its route map.";
    public const string OngoingHint = " A dotted end and + mark a route still under way today.";
    public const string MapRowHelp = "Press Enter to open its route map.";

    // The note under the page (:229-230).
    public const string Footnote = "Days are calendar days between recorded dates. A first decision is the earliest decision recorded for a submission; " +
        "review time leaves out desk rejections. Journals group by their Journal Library record or exact name, never by a guess.";

    // "45 days", "1 day", "45.5 days", or "—" with no value (DaysText, :405-409).
    public static string DaysText(Median median)
    {
        if (!median.HasValue)
        {
            return NoValue;
        }

        double days = median.Value!.Value;
        return days.ToString(days == Math.Floor(days) ? "0" : "0.0", CultureInfo.CurrentCulture) + (days == 1 ? " day" : " days");
    }

    // " (of 12)", or " (not recorded yet)" (SampleText, :412-414).
    public static string SampleText(Median median) =>
        median.SampleSize == 0 ? " (not recorded yet)" : " (of " + Count(median.SampleSize) + ")";

    // A whole number as the page writes it.
    public static string Count(int count) => count.ToString(CultureInfo.CurrentCulture);

    // A number of a grid's cell, as the grid writes a Double: "3", "45.5".
    public static string Number(double value) => value.ToString(CultureInfo.CurrentCulture);

    // A date of a grid's cell, in the "d" format (:471, 524).
    public static string Date(DateTime value) => value.ToString("d", CultureInfo.CurrentCulture);

    // The route map's summary over the chart (:600-613).
    public static string MapSummary(int routes, int unfinished, Median median, bool all)
    {
        if (all)
        {
            return Count(routes) + (routes == 1 ? " route" : " routes") + " lined up at day 0; " +
                Count(unfinished) + " not yet published, drawn to today or to the last decision." +
                (median.HasValue ? " Published: median " + DaysText(median) + " from first submission to publication." : string.Empty);
        }

        if (routes == 0)
        {
            return NoPublishedRoutes;
        }

        return Count(routes) + (routes == 1 ? " published route" : " published routes") + " lined up at day 0." +
            (median.HasValue ? " Median " + DaysText(median) + " from first submission to publication." : string.Empty);
    }

    // The note under the chart (:683-685).
    public static string MapFootnote(int totalDays, bool all) =>
        "Percentages are shares of " +
        (totalDays == 1 ? "the 1 day drawn. " : "all " + totalDays.ToString("N0", CultureInfo.CurrentCulture) + " days drawn. ") +
        OpenHint +
        (all ? OngoingHint : string.Empty);

    // The chart's name for a screen reader (RouteMapChart.Routes).
    public static string ChartName(int routes) =>
        "Routes side by side, " + Count(routes) + (routes == 1 ? " route" : " routes") + ". Press Enter to open the selected route.";

    // A legend line: "With a journal  ·  45%" (:651-656).
    public static string ShareText(RouteSegmentKind kind, double share) =>
        KindWords(kind) + "  ·  " + share.ToString("0%", CultureInfo.CurrentCulture);

    public static string KindWords(RouteSegmentKind kind) => kind switch
    {
        RouteSegmentKind.Journal => "With a journal",
        RouteSegmentKind.Author => "With you, revising or rerouting",
        RouteSegmentKind.Production => "In production",
        _ => "Not recorded",
    };
}
