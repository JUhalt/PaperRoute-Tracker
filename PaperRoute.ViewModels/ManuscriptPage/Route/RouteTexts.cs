using System.Globalization;
using PaperRoute.ViewModels.Board;

namespace PaperRoute.ViewModels.ManuscriptPage.Route;

// One badge beside a waypoint's kind (ManuscriptRouteViewForm.vb:993-1091):
// its words, the brush token of its ink, and the help a person can read on
// it (empty for none).
public sealed record WaypointBadge(string Text, string InkKey, string Help)
{
    public bool HasHelp => Help.Length > 0;
}

// Today's words of the Route (ManuscriptRouteViewForm.vb), as the Route
// section shows them: the summary line, each waypoint's kind, title, details,
// versions and badges, and the ink each is drawn in, named by its brush token
// (Tokens.axaml), today's UiTheme colour for it. Every text is the form's own.
public static class RouteTexts
{
    public const string Eyebrow = "MANUSCRIPT ROUTE";

    public const string Hint = "Double-click a route card—or use Open in Manuscript—to inspect the authoritative record.";

    public const string Empty = "No route data is available for this manuscript.";

    public const string OpenText = "Open in Manuscript →";

    public const string MapName = "Route map";

    public const string WaypointsName = "Route waypoints";

    // The brush tokens of today's UiTheme colours the Route uses.
    public const string AccentInk = "AccentBrush";
    public const string AccentSecondaryInk = "AccentSecondaryBrush";
    public const string DangerInk = "DangerBrush";
    public const string SuccessInk = "SuccessBrush";
    public const string WarningInk = "WarningBrush";
    public const string SecondaryInk = "SecondaryTextBrush";

    // A waypoint's date, the real event's (ManuscriptRouteViewForm.vb:687-714).
    public static string DateText(DateTime date) => date.ToString("MMM d, yyyy", CultureInfo.CurrentCulture);

    // "Under Review  •  2 submissions  •  1 rejection  •  3 tracked versions" (:1121-1151).
    public static string Summary(Manuscript manuscript)
    {
        ArgumentNullException.ThrowIfNull(manuscript);
        int versions = manuscript.Versions?.Count ?? 0;
        return BoardRules.FormatStage(manuscript.CurrentStage) +
            "  •  " + Count(manuscript.SubmissionCount, "submission") +
            "  •  " + Count(manuscript.RejectionCount, "rejection") +
            "  •  " + Count(versions, "tracked version");
    }

    // The kind's word, in capitals, on the card (:1154-1183).
    public static string KindText(ManuscriptRouteWaypointKind kind) => kind switch
    {
        ManuscriptRouteWaypointKind.Stage => "STAGE",
        ManuscriptRouteWaypointKind.Submission => "SUBMISSION",
        ManuscriptRouteWaypointKind.Decision => "DECISION",
        ManuscriptRouteWaypointKind.Version => "VERSION",
        ManuscriptRouteWaypointKind.CurrentState => "CURRENT STATE",
        ManuscriptRouteWaypointKind.FileDrawer => "FILE DRAWER",
        _ => "ROUTE",
    };

    // The card's title (:1186-1277).
    public static string Title(Manuscript manuscript, ManuscriptRouteWaypoint waypoint)
    {
        ArgumentNullException.ThrowIfNull(manuscript);
        ArgumentNullException.ThrowIfNull(waypoint);
        switch (waypoint.Kind)
        {
            case ManuscriptRouteWaypointKind.Stage:
                return waypoint.Stage is PaperStage stage ? BoardRules.FormatStage(stage) : "Stage change";

            case ManuscriptRouteWaypointKind.CurrentState:
                return waypoint.Stage is PaperStage current ? "Currently " + BoardRules.FormatStage(current) : "Current manuscript state";

            case ManuscriptRouteWaypointKind.Submission:
                return string.IsNullOrWhiteSpace(waypoint.JournalName) ? "Submitted to journal" : "Submitted to " + waypoint.JournalName;

            case ManuscriptRouteWaypointKind.Decision:
                string decision = waypoint.Decision is EditorialDecision made ? FormatDecision(made) : "Editorial decision";
                return string.IsNullOrWhiteSpace(waypoint.JournalName) ? decision : decision + " - " + waypoint.JournalName;

            case ManuscriptRouteWaypointKind.Version:
                return FindVersion(manuscript, waypoint.VersionId) is { Label: { } label } && !string.IsNullOrWhiteSpace(label)
                    ? label
                    : "Historical manuscript version";

            case ManuscriptRouteWaypointKind.FileDrawer:
                return "Moved to File Drawer";

            default:
                return "Manuscript event";
        }
    }

    // The card's details, one a line (:1280-1388).
    public static string Detail(Manuscript manuscript, ManuscriptRouteWaypoint waypoint)
    {
        ArgumentNullException.ThrowIfNull(manuscript);
        ArgumentNullException.ThrowIfNull(waypoint);
        var parts = new List<string>();
        if (waypoint.Kind == ManuscriptRouteWaypointKind.Submission && waypoint.SubmissionId is Guid submissionId
            && FindSubmission(manuscript, submissionId) is { } submission && !string.IsNullOrWhiteSpace(submission.ManuscriptNumber))
        {
            parts.Add("Journal manuscript ID: " + submission.ManuscriptNumber);
        }

        if (waypoint.Kind == ManuscriptRouteWaypointKind.Decision && waypoint.DecisionId is Guid decisionId
            && FindDecision(manuscript, decisionId) is { RevisionDeadline: DateTime deadline })
        {
            parts.Add("Revision deadline: " + DateText(deadline));
        }

        if (waypoint.Kind == ManuscriptRouteWaypointKind.Version && FindVersion(manuscript, waypoint.VersionId) is { } version)
        {
            if (version.IsManagedCopy)
            {
                parts.Add("Snapshot stored in the PaperRoute Library");
            }
            else if (!string.IsNullOrWhiteSpace(version.LocalFilePath))
            {
                parts.Add("Externally linked file");
            }
        }

        if (waypoint.Kind == ManuscriptRouteWaypointKind.CurrentState && waypoint.Location is ManuscriptLocation location)
        {
            switch (location)
            {
                case ManuscriptLocation.Published:
                    parts.Add("Published library");
                    break;
                case ManuscriptLocation.FileDrawer:
                    parts.Add("File Drawer");
                    break;
                case ManuscriptLocation.Pipeline:
                    parts.Add("Active Pipeline");
                    break;
            }
        }

        if (!string.IsNullOrWhiteSpace(waypoint.Note))
        {
            parts.Add(waypoint.Note.Trim());
        }

        return string.Join(Environment.NewLine, parts);
    }

    // "Version: Draft 2 (current), Tracked version" (:1391-1450).
    public static string RelatedVersions(Manuscript manuscript, ManuscriptRouteWaypoint waypoint)
    {
        ArgumentNullException.ThrowIfNull(manuscript);
        ArgumentNullException.ThrowIfNull(waypoint);
        if (waypoint.RelatedVersionIds is not { Count: > 0 } ids)
        {
            return string.Empty;
        }

        var labels = new List<string>();
        foreach (Guid id in ids)
        {
            if (FindVersion(manuscript, id) is not { } version)
            {
                labels.Add("Tracked version");
                continue;
            }

            string label = string.IsNullOrWhiteSpace(version.Label) ? "Tracked version" : version.Label.Trim();
            if (manuscript.CurrentVersionId == version.Id)
            {
                label += " (current)";
            }

            labels.Add(label);
        }

        return "Version: " + string.Join(", ", labels);
    }

    // The badges after the kind, in today's order (:993-1091), with the help
    // today's "?" beside CURRENT STATE and the second CURRENT VERSION gives.
    public static IReadOnlyList<WaypointBadge> Badges(ManuscriptRouteWaypoint waypoint)
    {
        ArgumentNullException.ThrowIfNull(waypoint);
        var badges = new List<WaypointBadge>();
        if (waypoint.IsCurrent)
        {
            if (waypoint.Kind == ManuscriptRouteWaypointKind.Version)
            {
                badges.Add(new WaypointBadge("CURRENT VERSION", AccentSecondaryInk, string.Empty));
            }
            else if (waypoint.Kind != ManuscriptRouteWaypointKind.CurrentState)
            {
                badges.Add(new WaypointBadge("CURRENT STATE", AccentInk, WorkflowHelpCatalog.CurrentState));
            }
        }

        if (waypoint.ContainsCurrentVersion && waypoint.Kind != ManuscriptRouteWaypointKind.Version)
        {
            badges.Add(new WaypointBadge("CURRENT VERSION", AccentSecondaryInk, WorkflowHelpCatalog.CurrentVersion));
        }

        if (waypoint.IsRerouteSource)
        {
            badges.Add(new WaypointBadge("REROUTED", DangerInk, string.Empty));
        }

        if (waypoint.RevisionRoundNumber is int round)
        {
            badges.Add(new WaypointBadge("REVISION " + round.ToString(CultureInfo.CurrentCulture), WarningInk, string.Empty));
        }

        if (waypoint.HasUnresolvedLink)
        {
            badges.Add(new WaypointBadge("HISTORICAL LINK", SecondaryInk, string.Empty));
        }

        return badges;
    }

    // The waypoint's ink: its marker on the line and its kind's word
    // (:1532-1597), as a brush token; a stage's is the stage pill's ink.
    public static string InkKey(ManuscriptRouteWaypoint waypoint)
    {
        ArgumentNullException.ThrowIfNull(waypoint);
        if (waypoint.IsCurrent)
        {
            return AccentInk;
        }

        return waypoint.Kind switch
        {
            ManuscriptRouteWaypointKind.Decision => waypoint.Decision switch
            {
                EditorialDecision.Rejected or EditorialDecision.DeskRejected or EditorialDecision.RejectedAfterReview => DangerInk,
                EditorialDecision.Accepted => SuccessInk,
                EditorialDecision.MajorRevision or EditorialDecision.MinorRevision or EditorialDecision.ReviseAndResubmit => WarningInk,
                _ => AccentSecondaryInk,
            },
            ManuscriptRouteWaypointKind.Submission => AccentSecondaryInk,
            ManuscriptRouteWaypointKind.FileDrawer => WarningInk,
            ManuscriptRouteWaypointKind.Version => SecondaryInk,
            ManuscriptRouteWaypointKind.Stage or ManuscriptRouteWaypointKind.CurrentState =>
                waypoint.Stage is PaperStage stage ? "Stage" + stage.ToString() + "ForegroundBrush" : AccentInk,
            _ => SecondaryInk,
        };
    }

    // Today's decision words (:1620-1658).
    public static string FormatDecision(EditorialDecision decision) => decision switch
    {
        EditorialDecision.None => "Editorial decision",
        EditorialDecision.Rejected => "Rejected",
        EditorialDecision.DeskRejected => "Desk rejected",
        EditorialDecision.RejectedAfterReview => "Rejected after review",
        EditorialDecision.MajorRevision => "Major revision",
        EditorialDecision.MinorRevision => "Minor revision",
        EditorialDecision.ReviseAndResubmit => "Revise and resubmit",
        EditorialDecision.Accepted => "Accepted",
        EditorialDecision.Withdrawn => "Withdrawn",
        _ => decision.ToString(),
    };

    private static string Count(int count, string noun) =>
        count.ToString(CultureInfo.CurrentCulture) + " " + noun + (count == 1 ? string.Empty : "s");

    private static JournalSubmission? FindSubmission(Manuscript manuscript, Guid id) =>
        manuscript.Submissions?.FirstOrDefault(item => item is not null && item.Id == id);

    private static EditorialDecisionEvent? FindDecision(Manuscript manuscript, Guid id) =>
        manuscript.Submissions?
            .Where(submission => submission?.Decisions is not null)
            .SelectMany(submission => submission.Decisions)
            .FirstOrDefault(item => item is not null && item.Id == id);

    private static ManuscriptVersion? FindVersion(Manuscript manuscript, Guid? id) =>
        id is Guid wanted ? manuscript.Versions?.FirstOrDefault(item => item is not null && item.Id == wanted) : null;
}
