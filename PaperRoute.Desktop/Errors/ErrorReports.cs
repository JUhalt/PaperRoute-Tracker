using System.Reflection;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.Errors;

namespace PaperRoute.Desktop.Errors;

// The core's error reports (#120) for the error path (build 6 E1): one
// report into the data root's logs folder, as today's handler writes them
// (ApplicationEvents.vb:48-53). The core's service is made at the first
// error, never before, so hooking the path resolves no storage root; by then
// start-up has decided where every root lies (step 5 made its own service
// the same way). Open Log Folder opens <data root>/logs, today's
// UnexpectedErrorForm.LogFolder.
public sealed class ErrorReports : IErrorReports
{
    private readonly Func<string?> _dataRoot;
    private ErrorReportService? _service;

    public ErrorReports(Func<string?> dataRoot)
    {
        _dataRoot = dataRoot ?? throw new ArgumentNullException(nameof(dataRoot));
    }

    public string LogFolder
    {
        get
        {
            try
            {
                return _dataRoot() is { Length: > 0 } root ? Path.Combine(root, "logs") : string.Empty;
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }
    }

    // The app's version for the reports' "Version:" line and Copy Details,
    // without the "+commit" metadata, as UpdateService.CurrentVersionText
    // gives it (start-up's step 5 reads it the same way).
    public static string VersionText()
    {
        string? version = typeof(ErrorReports).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(version))
        {
            return "unknown";
        }

        int plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus < 0 ? version : version[..plus];
    }

    // Never throws: recording an error must never add a failure to it.
    public string Write(Exception failure, string where)
    {
        try
        {
            _service ??= new ErrorReportService(VersionText);
            return _service.Write(failure, where);
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }
}
