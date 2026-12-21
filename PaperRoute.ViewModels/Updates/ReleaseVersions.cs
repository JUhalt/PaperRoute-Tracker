using System.Globalization;

namespace PaperRoute.ViewModels.Updates;

// The order of release versions ("1.1.0", "1.1.0-preview.2", "1.1.0+abc"), as
// semantic versioning orders them: the numbers first, then a release above
// any prerelease of it, then the prerelease's parts one by one (numbers as
// numbers, below words). Build metadata after '+' is ignored. The update
// offer never offers a version that is not newer than this copy's (today's
// AllowVersionDowngrade = false, UpdateService.vb:340).
public static class ReleaseVersions
{
    // True when candidate is a newer version than current. A current version
    // that cannot be read (a developer build's "unknown") is older than any;
    // a candidate that cannot be read is never newer.
    public static bool IsNewer(string candidate, string current)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(current);
        if (Parse(candidate) is not { } offered)
        {
            return false;
        }

        return Parse(current) is not { } running || Compare(offered, running) > 0;
    }

    // True when the version has a prerelease label ("1.1.0-preview.2",
    // "1.1.0-rc.1"); false for a release ("1.1.0", "1.1.0+abc") and for a
    // version that cannot be read.
    public static bool IsPrerelease(string version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return Parse(version) is { Prerelease.Length: > 0 };
    }

    private static int Compare((Version Numbers, string[] Prerelease) left, (Version Numbers, string[] Prerelease) right)
    {
        int numbers = left.Numbers.CompareTo(right.Numbers);
        if (numbers != 0)
        {
            return numbers;
        }

        // A release is above every prerelease of its numbers.
        if (left.Prerelease.Length == 0 || right.Prerelease.Length == 0)
        {
            return (left.Prerelease.Length == 0, right.Prerelease.Length == 0) switch
            {
                (true, true) => 0,
                (true, false) => 1,
                _ => -1,
            };
        }

        for (int i = 0; i < Math.Min(left.Prerelease.Length, right.Prerelease.Length); i++)
        {
            int part = ComparePart(left.Prerelease[i], right.Prerelease[i]);
            if (part != 0)
            {
                return part;
            }
        }

        return left.Prerelease.Length.CompareTo(right.Prerelease.Length);
    }

    private static int ComparePart(string left, string right)
    {
        bool leftNumber = long.TryParse(left, NumberStyles.None, CultureInfo.InvariantCulture, out long leftValue);
        bool rightNumber = long.TryParse(right, NumberStyles.None, CultureInfo.InvariantCulture, out long rightValue);
        return (leftNumber, rightNumber) switch
        {
            (true, true) => leftValue.CompareTo(rightValue),
            (true, false) => -1,
            (false, true) => 1,
            _ => string.CompareOrdinal(left, right),
        };
    }

    private static (Version Numbers, string[] Prerelease)? Parse(string text)
    {
        string version = text.Trim();
        int plus = version.IndexOf('+', StringComparison.Ordinal);
        if (plus >= 0)
        {
            version = version[..plus];
        }

        if (version.StartsWith('v') || version.StartsWith('V'))
        {
            version = version[1..];
        }

        int dash = version.IndexOf('-', StringComparison.Ordinal);
        string numbers = dash < 0 ? version : version[..dash];
        string[] prerelease = dash < 0 ? [] : version[(dash + 1)..].Split('.');
        if (!Version.TryParse(numbers.Contains('.', StringComparison.Ordinal) ? numbers : numbers + ".0", out Version? parsed) ||
            prerelease.Any(string.IsNullOrEmpty))
        {
            return null;
        }

        // 1.1 and 1.1.0 are one version.
        return (new Version(parsed.Major, parsed.Minor, Math.Max(parsed.Build, 0), Math.Max(parsed.Revision, 0)), prerelease);
    }
}
