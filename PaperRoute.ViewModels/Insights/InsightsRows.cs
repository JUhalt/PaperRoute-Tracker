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

    // Every text Your Routes' Stage column can show, for the view to fit
    // the column to (the grid's AllCells column, :517).
    public static IReadOnlyList<string> StageNames { get; } = [.. Enum.GetValues<PaperStage>().Select(BoardRules.FormatStage)];

    internal static InsightsTable Journals() =>
        new(InsightsWords.JournalsTableName, InsightsWords.JournalsEmpty,
            JournalHeaders.Select((header, index) => new InsightsColumn("Journals", JournalKeys[index], header, index, index is > 0 and < 8)));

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
