using System.Globalization;

namespace PaperRoute.ViewModels.Reports;

// The words of the two reports' panel (#433, build 18, REPORT), each as
// today's window and its two entry points have it
// (ManuscriptPipeline\Forms\ReportForm.vb and Form1.Reports.vb, line numbers
// there), and the two suggested file names.
public static class ReportWords
{
    // The entry points: the Insights page's button and its description
    // (Form1.Insights.vb:130-135), and the manuscript page's More menu
    // (Form1.ManuscriptPage.vb:816).
    public const string PipelineButton = "Pipeline Report...";
    public const string PipelineButtonHelp = "Saves a read-only summary of the pipeline to share with a supervisor or coauthor.";
    public const string RouteMenuItem = "Route Report...";

    // The window's titles, which are the save picker's too (Form1.Reports.vb:35, 51; ReportForm.vb:188).
    public const string PipelineTitle = "Pipeline Report";
    public const string RouteTitle = "Route Report";

    // A library with no manuscript (Form1.Reports.vb:24-27).
    public const string AddAManuscriptFirst = "Add a manuscript before making a pipeline report.";

    // The side of the Pipeline Report (ReportForm.vb:67-98).
    public const string Include = "Include";
    public const string ChoicesName = "Manuscripts in the report";
    public const string IncludeDeadlines = "Include the next deadline";
    public const string PrivacyNote = "The report never includes notes, correspondence, reviewer comments, files, or contact details. Reminders appear only as \"Reminder\".";

    // The preview (ReportForm.vb:107) and the buttons (:118-127).
    public const string PreviewName = "Report preview";
    public const string Save = "Save Report...";
    public const string Cancel = "Cancel";
    public const string OpenAfterSaving = "Open in my browser after saving, to print or save as PDF";

    // The save picker's one file type (ReportForm.vb:189-190).
    public const string WebPageFiles = "Web page";
    public const string Extension = "html";

    // A file that could not be written (ReportForm.vb:204), followed by a
    // blank line and why.
    public const string CouldNotSave = "PaperRoute could not save the report.";

    // The result lines (Form1.Reports.vb:38, 54), followed by the file's name and a full stop.
    public const string SavedPipelineStart = "Saved the pipeline report to ";
    public const string SavedRouteStart = "Saved the route report to ";

    // The characters today's name drops: those Windows forbids in a file's
    // name (Path.GetInvalidFileNameChars there, Form1.Reports.vb:49). Named
    // here, not asked of the system, so a report gets the same name on
    // Windows, Linux and macOS, and a file saved on one opens on the others.
    private const string ForbiddenInNames = "\"<>|:*?\\/";

    // "PaperRoute-Pipeline-2026-12-22.html" (Form1.Reports.vb:35).
    public static string PipelineFileName(DateTime today) =>
        "PaperRoute-Pipeline-" + today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "." + Extension;

    // "<title> - Route.html": the title a result line names, its first 60
    // characters without those a file's name cannot hold, trimmed
    // (Form1.Reports.vb:49-51).
    public static string RouteFileName(Manuscript manuscript)
    {
        ArgumentNullException.ThrowIfNull(manuscript);
        string title = string.Concat(ReminderService.SafeManuscriptTitle(manuscript).Take(60).Where(IsAllowedInNames)).Trim();
        return title + " - Route." + Extension;
    }

    // "Saved the pipeline report to <name>." for the path written.
    public static string Saved(string start, string path) => start + Path.GetFileName(path) + ".";

    private static bool IsAllowedInNames(char character) => character >= ' ' && !ForbiddenInNames.Contains(character, StringComparison.Ordinal);
}
