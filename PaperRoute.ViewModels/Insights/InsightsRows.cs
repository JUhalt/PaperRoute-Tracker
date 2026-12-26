using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.RouteMap;

namespace PaperRoute.ViewModels.Insights;

// A row of Your Journals (CreateJournalsGrid, :458-508): the journal, its
// submissions and how they ended, its medians, and when it was last
// submitted to. Rejected counts both rejections after review and those that
// do not say (:477).
public sealed class InsightsJournalRow : InsightsRow
{
    internal InsightsJournalRow(JournalHistory history)
        : base(ValuesOf(history))
    {
        History = history;
    }

    public JournalHistory History { get; }

    public string Journal => Texts[0];

    public string Submissions => Texts[1];

    public string Accepted => Texts[2];

    public string Revisions => Texts[3];

    public string Rejected => Texts[4];

    public string Desk => Texts[5];

    public string FirstDecision => Texts[6];

    public string Review => Texts[7];

    public string Last => Texts[8];

    // The journal, then each figure with its heading; a value left out is
    // "not recorded".
    public override string AccessibleName =>
        Journal + ". " + string.Join(", ", InsightsTables.JournalHeaders.Skip(1).Select((header, index) =>
            header + " " + (Texts[index + 1].Length == 0 ? "not recorded" : Texts[index + 1])));

    public override string HelpText => InsightsWords.JournalHelp;

    private static object?[] ValuesOf(JournalHistory history)
    {
        ArgumentNullException.ThrowIfNull(history);
        return
        [
            history.JournalName,
            (double)history.Count,
            (double)history.CountOutcome(SubmissionOutcome.Accepted),
            (double)history.WithRevisions,
            (double)(history.CountOutcome(SubmissionOutcome.RejectedAfterReview) + history.CountOutcome(SubmissionOutcome.Rejected)),
            (double)history.CountOutcome(SubmissionOutcome.DeskRejected),
            history.MedianDaysToFirstDecision.Value,
            history.MedianReviewDays.Value,
            history.LastSubmitted,
        ];
    }
}

// A row of Your Routes (CreateRoutesGrid, :511-559): a submitted
// manuscript's title, stage and route, how many journals and revision
// rounds it took, its days to acceptance and to publication, and when it was
// first submitted.
public sealed class InsightsRouteRow : InsightsRow
{
    internal InsightsRouteRow(ManuscriptStatistics route)
        : base(ValuesOf(route))
    {
        ManuscriptId = route.Manuscript.Id;
        Name = ReminderService.SafeManuscriptTitle(route.Manuscript);
    }

    // The title a screen reader hears: the record's, or "(Untitled manuscript)".
    public string Name { get; }

    public Guid ManuscriptId { get; }

    public string Title => Texts[0];

    public string Stage => Texts[1];

    public string Route => Texts[2];

    public string Journals => Texts[3];

    public string Rounds => Texts[4];

    public string Acceptance => Texts[5];

    public string Publication => Texts[6];

    public string First => Texts[7];

    public override string AccessibleName =>
        Name + ". " +
        string.Join(", ", InsightsTables.RouteHeaders.Skip(1).Select((header, index) =>
            header + " " + (Texts[index + 1].Length == 0 ? "not recorded" : Texts[index + 1])));

    public override string HelpText => InsightsWords.RouteHelp;

    private static object?[] ValuesOf(ManuscriptStatistics route)
    {
        ArgumentNullException.ThrowIfNull(route);
        Manuscript manuscript = route.Manuscript;
        return
        [
            manuscript.Title ?? string.Empty,
            BoardRules.FormatStage(manuscript.CurrentStage),
            RouteSummaryService.Describe(manuscript).Text ?? string.Empty,
            (double)route.JournalCount,
            (double)route.RevisionRounds,
            route.DaysToAcceptance.HasValue ? (double)route.DaysToAcceptance.Value : null,
            route.DaysToPublication.HasValue ? (double)route.DaysToPublication.Value : null,
            route.FirstSubmitted!.Value,
        ];
    }
}

// A row of Your Citations' table (CreateCitationsGrid, Form1.Citations.vb:
// 249-299): a manuscript whose DOI is one of a confirmed work's, with the
// work's journal (the record's own when OpenAlex names none), when it was
// published, its citations, its FWCI and percentile in the core's words, and
// how many journals it was sent to.
public sealed class InsightsCitationRow : InsightsRow
{
    private const int FwciIndex = 4;
    private const int PercentileIndex = 5;

    internal InsightsCitationRow(Manuscript manuscript, CitedWork work, int retrievalYear, DateTime today)
        : base(ValuesOf(manuscript, work, today))
    {
        ManuscriptId = manuscript.Id;
        Name = ReminderService.SafeManuscriptTitle(manuscript);
        Fwci = CitationsService.FwciText(work, retrievalYear);
        Percentile = CitationsService.PercentileText(work);
    }

    // The title a screen reader hears: the record's, or "(Untitled manuscript)".
    public string Name { get; }

    public Guid ManuscriptId { get; }

    public string Title => Texts[0];

    public string Journal => Texts[1];

    public string Published => Texts[2];

    public string Citations => Texts[3];

    // "1.47", "0.00 (provisional)" or "Not available"; "89th (top 10%)".
    public string Fwci { get; }

    public string Percentile { get; }

    public string JournalsTried => Texts[6];

    public override string AccessibleName =>
        Name + ". " + string.Join(", ", InsightsTables.CitationHeaders.Skip(1).Select((header, index) =>
        {
            string text = ShownText(index + 1);
            return header + " " + (text.Length == 0 ? "not recorded" : text);
        }));

    public override string HelpText => InsightsWords.CitedHelp;

    // FWCI and Percentile sort by their numbers, and a work without one
    // stays last going up and going down (the grid's SortCompare, :270-286).
    public override int CompareAt(InsightsRow other, int index, bool descending)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (index is not (FwciIndex or PercentileIndex))
        {
            return base.CompareAt(other, index, descending);
        }

        double? mine = Values[index] as double?;
        double? theirs = other.Values[index] as double?;
        if (!mine.HasValue || !theirs.HasValue)
        {
            return mine.HasValue == theirs.HasValue ? 0 : (mine.HasValue ? -1 : 1) * (descending ? -1 : 1);
        }

        return mine.Value.CompareTo(theirs.Value);
    }

    // FWCI and Percentile hold their numbers and show the core's words.
    protected override string ShownText(int index) => index switch
    {
        FwciIndex => Fwci,
        PercentileIndex => Percentile,
        _ => base.ShownText(index),
    };

    private static object?[] ValuesOf(Manuscript manuscript, CitedWork work, DateTime today)
    {
        ArgumentNullException.ThrowIfNull(manuscript);
        ArgumentNullException.ThrowIfNull(work);
        return
        [
            manuscript.Title ?? string.Empty,
            string.IsNullOrWhiteSpace(work.Journal) ? manuscript.Metadata?.PublicationJournal ?? string.Empty : work.Journal,
            RouteAnalyticsService.PublishedDateOf(manuscript),
            (double)work.CitedByCount,
            work.Fwci,
            work.Percentile,
            (double)RouteAnalyticsService.DescribeManuscript(manuscript, today).JournalCount,
        ];
    }
}

// One figure of Your Citations (:131-147): a number over its name, with its
// definition as the tile's tip and help text.
public sealed record CitationTile(string Value, string Caption, string Definition, string Key)
{
    public string Text => Value + " " + Caption;

    public string AutomationId => "Insights.Citations.Tile." + Key;
}

// One line of Your Citations' card, in today's three colors: the text's
// own, the quieter one of a note, and the one of a notice.
public sealed record CitationsLine(string Text, CitationsTone Tone = CitationsTone.Plain)
{
    public bool IsNote => Tone == CitationsTone.Note;

    public bool IsNotice => Tone == CitationsTone.Notice;
}

public enum CitationsTone
{
    Plain,
    Note,
    Notice,
}

// The two tables' headings, word for word (:463-470, 516-523).
public static class InsightsTables
{
    public static IReadOnlyList<string> JournalHeaders { get; } =
    [
        "Journal", "Submissions", "Accepted", "Asked to revise", "Rejected after review", "Desk rejected",
        "Median days to first decision", "Median days in review", "Last submitted",
    ];

    public static IReadOnlyList<string> JournalKeys { get; } =
        ["Journal", "Submissions", "Accepted", "Revisions", "Rejected", "Desk", "FirstDecision", "Review", "Last"];

    public static IReadOnlyList<string> RouteHeaders { get; } =
    [
        "Manuscript", "Stage", "Route", "Journals", "Revision rounds", "Days to acceptance", "Days to publication", "First submitted",
    ];

    public static IReadOnlyList<string> RouteKeys { get; } =
        ["Title", "Stage", "Route", "Journals", "Rounds", "Acceptance", "Publication", "First"];

    // Your Citations' table (Form1.Citations.vb:255-263).
    public static IReadOnlyList<string> CitationHeaders { get; } =
        ["Manuscript", "Journal", "Published", "Citations", "FWCI", "Percentile", "Journals tried"];

    public static IReadOnlyList<string> CitationKeys { get; } =
        ["Title", "Journal", "Published", "Citations", "Fwci", "Percentile", "Journals"];

    // Every text Your Routes' Stage column can show, for the view to fit
    // the column to (the grid's AllCells column, :517).
    public static IReadOnlyList<string> StageNames { get; } = [.. Enum.GetValues<PaperStage>().Select(BoardRules.FormatStage)];

    internal static InsightsTable Journals() =>
        new(InsightsWords.JournalsTableName, InsightsWords.JournalsEmpty,
            JournalHeaders.Select((header, index) => new InsightsColumn("Journals", JournalKeys[index], header, index, index is > 0 and < 8)));

    internal static InsightsTable Citations() =>
        new(InsightsWords.CitedTableName, string.Empty,
            CitationHeaders.Select((header, index) => new InsightsColumn("Citations", CitationKeys[index], header, index, index is 3 or 6)
            {
                Note = index == 4 ? CitationMetricsService.FwciDefinition : index == 5 ? InsightsWords.PercentileNote : string.Empty,
            }));

    internal static InsightsTable Routes() =>
        new(InsightsWords.RoutesTableName, InsightsWords.RoutesEmpty,
            RouteHeaders.Select((header, index) => new InsightsColumn("Routes", RouteKeys[index], header, index, index is > 2 and < 7)));
}

// One figure across the top (CreateStatTile, :418-455): a number over its
// caption, the medians in the accent; read as one line.
public sealed record InsightsTile(string Value, string Caption, bool IsMedian, string Key)
{
    public string Text => Value + " " + Caption;

    public string AutomationId => "Insights.Tile." + Key;
}

// One view's tab: its name, and for the two tables their rows' count
// (:347-348), painted apart from the name as the shelf tabs paint theirs.
public sealed partial class InsightsTabViewModel : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TabText), nameof(HasCount))]
    private string _tabCount = string.Empty;

    internal InsightsTabViewModel(string key, string tabName)
    {
        Key = key;
        TabName = tabName;
    }

    public string Key { get; }

    public string TabName { get; }

    public bool HasCount => TabCount.Length > 0;

    // The tab's whole text, its accessible name: "Your Journals (3)".
    public string TabText => HasCount ? TabName + " (" + TabCount + ")" : TabName;

    public string AutomationId => "Insights.View." + Key;
}

// One route of the Route Map (RouteMapChart, Controls\RouteMapControls.vb:
// 486-982): the manuscript's title over its brief, its route drawn on the
// map's one scale, and its days, with a + while it is under way. Read as its
// title, its brief and its summary.
public sealed class InsightsMapRow
{
    internal InsightsMapRow(RouteMapEntry entry, int scaleDays, int tickDays)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ManuscriptId = entry.Manuscript.Id;
        Map = entry.Map;
        ScaleDays = scaleDays;
        TickDays = tickDays;
        Title = ReminderService.SafeManuscriptTitle(entry.Manuscript);
        Brief = RouteMapService.Brief(entry.Map);
        TotalText = entry.Map.TotalDays.ToString(CultureInfo.CurrentCulture) + (entry.Map.Ongoing ? "+" : string.Empty);
        AccessibleName = Title + ". " + Brief + ". " + RouteMapModel.SummaryOf(entry.Map);
    }

    public Guid ManuscriptId { get; }

    public ManuscriptPipeline.Services.RouteMap Map { get; }

    // The days the map's width stands for, and the days between its lines.
    public int ScaleDays { get; }

    public int TickDays { get; }

    public string Title { get; }

    public string Brief { get; }

    public string TotalText { get; }

    public string AccessibleName { get; }

    public string HelpText => InsightsWords.MapRowHelp;
}
