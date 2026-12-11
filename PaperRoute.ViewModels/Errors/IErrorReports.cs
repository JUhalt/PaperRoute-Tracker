namespace PaperRoute.ViewModels.Errors;

// Where the error path records an error (#120): the core's ErrorReportService
// in the app (ErrorReports in the Desktop), which writes one report into the
// data root's logs folder and never throws; a recording stand-in in tests, so
// no test resolves a storage root.
public interface IErrorReports
{
    // The folder the reports are written to, which Open Log Folder opens.
    string LogFolder { get; }

    // Writes a report and returns its path, or an empty string when the disk
    // refused. Never throws.
    string Write(Exception failure, string where);
}
