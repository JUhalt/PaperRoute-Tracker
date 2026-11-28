using System.Globalization;
using System.Text.RegularExpressions;
using ManuscriptPipeline;

namespace PaperRoute.ViewModels.Startup;

// The test root (start-up design 2.4a, build 6 I3): "--test-root <folder>"
// points every storage root of the process inside one folder, so two
// processes given the same folder share one data root, "<folder>/current-data",
// and a real second copy can be shown without a person's library. The folder
// must exist, be a direct child of the temporary folder, and be named
// PaperRoute-Test- and 8 hex digits; anything else is refused before any
// session starts. It can only narrow where PaperRoute writes. The short name
// keeps the lock and socket paths short on macOS.
public static partial class TestRoot
{
    public const string Prefix = "PaperRoute-Test-";

    // Why the folder may not be the test root, in plain words, or null when
    // it may. The temporary folder is the system's, unless a test names one.
    public static string? RefusalFor(string? folder, string? temporaryFolder = null)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder))
        {
            return "\"--test-root\" needs the full path of a folder made for the test.";
        }

        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        string temporary = Path.TrimEndingDirectorySeparator(Path.GetFullPath(temporaryFolder ?? Path.GetTempPath()));
        if (!string.Equals(Path.GetDirectoryName(full), temporary, PathComparison.Comparison))
        {
            return string.Format(CultureInfo.InvariantCulture,
                "\"--test-root\" accepts only a folder directly inside the temporary folder {0}; {1} is not.", temporary, full);
        }

        if (!Name().IsMatch(Path.GetFileName(full)))
        {
            return string.Format(CultureInfo.InvariantCulture,
                "\"--test-root\" accepts only a folder named {0} and 8 hex digits, such as {0}0123abcd; {1} is not.", Prefix, full);
        }

        if (!Directory.Exists(full))
        {
            return string.Format(CultureInfo.InvariantCulture,
                "\"--test-root\" found no folder at {0}: the test makes it first.", full);
        }

        return null;
    }

    [GeneratedRegex("^PaperRoute-Test-[0-9A-Fa-f]{8}$")]
    private static partial Regex Name();
}
