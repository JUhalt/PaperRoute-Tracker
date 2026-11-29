using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace PaperRoute.Desktop.Tests.Release;

// The macOS bundle's Info.plist (release design 4 and 5.1, build 22 / PK2):
// packaging/macos/Info.plist.template, which the packing script fills through
// ConvertTo-InfoPlist in .github/scripts/ReleaseRules.psm1 and passes to vpk
// pack with --plist. Each test reads repository files only, so it runs the same
// on every system and is skipped on none, and each check is run once more on a
// doctored copy held in memory that must report the fault (its teeth). The
// filled lists themselves are checked key by key by
// ManualCertification/Test-PackRules.ps1.
[TestClass]
public sealed partial class MacBundleTests
{
    private const string Template = "packaging/macos/Info.plist.template";
    private const string Rules = ".github/scripts/ReleaseRules.psm1";
    private const string BundleIdPlaceholder = "{{bundleId}}";

    // The oldest macOS that both .NET 10 and Avalonia 12.1.6 support, the
    // higher of the two (the maintainer's answer R6 (b), read 2026-11-28):
    // .NET 10's supported-OS list (dotnet/core, release-notes/10.0/
    // supported-os.md) names macOS 15 and later; Avalonia's supported-platforms
    // page names macOS 14 and later (Tier 2). A lower minimum would let the
    // app open on a system its runtime does not support.
    private static readonly Version OldestSupportedMacOS = new(15, 0);

    // The Apple-events reason, as the release design words it (PK2).
    private const string AppleEventsReason = "PaperRoute Tracker uses this only to ask for your password when an update needs it.";

    public TestContext TestContext { get; set; } = null!;

    // Fails when the template's CFBundleIdentifier is not the bundle id
    // placeholder, when ConvertTo-InfoPlist does not fill that placeholder
    // with the identity's bundle id, when Get-PackArguments does not pass the
    // filled list as --plist, or when it passes a --bundleId at all. The
    // Info.plist is the one place vpk takes the bundle id from: vpk 1.2.161
    // copies a --plist into the bundle as it is (OsxBundleCommandRunner.cs,
    // lines 75 to 77) and refuses --bundleId beside it ("Cannot use
    // 'bundleId' and 'plist' options together, please choose one.",
    // OsxBundleOptionsValidator.cs, lines 15 to 17), which stopped both Mac
    // packs of CI run 46192094052. A wrong fill would let a rehearsal bundle
    // carry the release's id, which keychain items and privacy permissions
    // hang on.
    [TestMethod]
    public void TheBundleIdIsTheSameInThePlistAndTheMatrix()
    {
        ReleaseMatrix matrix = ReleaseMatrix.Load();
        string template = ReleaseMatrix.ReadRepositoryFile(Template);
        string rules = ReleaseMatrix.ReadRepositoryFile(Rules);
        List<string> problems = BundleIdProblems(template, rules);
        Assert.IsEmpty(problems, "The bundle's Info.plist is the one place vpk takes the bundle id from, the identity's bundle id in " + ReleaseMatrix.RelativePath + ": " +
            string.Join(" ", problems));

        // The placeholder filled for each identity gives the matrix's bundle
        // ids, and the two identities never share one.
        foreach (ReleaseIdentity identity in new[] { matrix.Release, matrix.Rehearsal })
        {
            Assert.AreEqual(identity.BundleId, PlistValues(template.Replace(BundleIdPlaceholder, identity.BundleId, StringComparison.Ordinal))["CFBundleIdentifier"],
                $"The {identity.Title} Info.plist does not carry its bundle id.");
        }

        Assert.AreNotEqual(matrix.Release.BundleId, matrix.Rehearsal.BundleId, "The two identities share a bundle id.");
        TestContext.WriteLine($"CFBundleIdentifier is {BundleIdPlaceholder}: {matrix.Release.BundleId} (release), {matrix.Rehearsal.BundleId} (rehearsal).");

        // Teeth: the release id written into the template, another
        // placeholder, a fill from another value, no --plist and a --bundleId
        // put back beside --plist (the arguments of run 46192094052) are each
        // reported.
        const string Fill = "bundleId     = [string] $identityValues.bundleId";
        const string Argument = "'--plist', $InfoPlist";
        Assert.IsTrue(template.Contains($"<string>{BundleIdPlaceholder}</string>", StringComparison.Ordinal) &&
            rules.Contains(Fill, StringComparison.Ordinal) && rules.Contains(Argument, StringComparison.Ordinal),
            "The template and the rules have no bundle id placeholder, fill and argument to doctor.");
        (string What, string Template, string Rules)[] faults =
        [
            ("the release's bundle id written into the template", template.Replace(BundleIdPlaceholder, matrix.Release.BundleId, StringComparison.Ordinal), rules),
            ("the package id's placeholder in its place", template.Replace(BundleIdPlaceholder, "{{packId}}", StringComparison.Ordinal), rules),
            ("a fill from the package id", template, rules.Replace(Fill, "bundleId     = [string] $identityValues.packId", StringComparison.Ordinal)),
            ("no --plist", template, rules.Replace(Argument, "'--plistMissing', $InfoPlist", StringComparison.Ordinal)),
            ("a --bundleId beside --plist, as in run 46192094052", template, rules.Replace(Argument, "'--bundleId', $identityValues.bundleId, '--plist', $InfoPlist", StringComparison.Ordinal)),
        ];
        foreach ((string what, string doctoredTemplate, string doctoredRules) in faults)
        {
            Assert.IsNotEmpty(BundleIdProblems(doctoredTemplate, doctoredRules), $"{what} is not reported.");
        }
    }

    // Fails when LSMinimumSystemVersion or NSAppleEventsUsageDescription is
    // missing from the template (vpk's own Info.plist writer leaves both out),
    // when the minimum is not a macOS version string or is not exactly the
    // oldest macOS both .NET 10 and Avalonia 12.1.6 support (an older one lets
    // the app open where its runtime is unsupported; a newer one shuts out
    // supported Macs, such as an Intel Mac on macOS 15), or when the
    // Apple-events reason is empty or is not the release design's sentence.
    [TestMethod]
    public void ThePlistDeclaresItsMinimumAndItsAppleEventsReason()
    {
        string template = ReleaseMatrix.ReadRepositoryFile(Template);
        List<string> problems = MinimumAndReasonProblems(template);
        Assert.IsEmpty(problems, "The bundle must say which macOS it needs and why it asks for Apple events: " + string.Join(" ", problems));
        Dictionary<string, string> values = PlistValues(template);
        TestContext.WriteLine($"LSMinimumSystemVersion {values["LSMinimumSystemVersion"]}; NSAppleEventsUsageDescription \"{values["NSAppleEventsUsageDescription"]}\".");

        // Teeth: each key removed, an older and a newer minimum, a minimum of
        // another kind, a minimum that is not a version, and an empty and a
        // shortened reason.
        string minimum = $"<string>{values["LSMinimumSystemVersion"]}</string>";
        string reason = $"<string>{values["NSAppleEventsUsageDescription"]}</string>";
        Assert.IsTrue(template.Contains(minimum, StringComparison.Ordinal) && template.Contains(reason, StringComparison.Ordinal), "The template has no minimum and reason to doctor.");
        (string What, string Template)[] faults =
        [
            ("no LSMinimumSystemVersion", WithoutKey(template, "LSMinimumSystemVersion")),
            ("no NSAppleEventsUsageDescription", WithoutKey(template, "NSAppleEventsUsageDescription")),
            ("a minimum of macOS 14", template.Replace(minimum, "<string>14.0</string>", StringComparison.Ordinal)),
            ("a minimum of macOS 26", template.Replace(minimum, "<string>26.0</string>", StringComparison.Ordinal)),
            ("a minimum given as a number", template.Replace(minimum, "<real>15.0</real>", StringComparison.Ordinal)),
            ("a minimum that is not a version", template.Replace(minimum, "<string>Sequoia</string>", StringComparison.Ordinal)),
            ("an empty reason", template.Replace(reason, "<string></string>", StringComparison.Ordinal)),
            ("a reason cut to one word", template.Replace(reason, "<string>updates.</string>", StringComparison.Ordinal)),
        ];
        foreach ((string what, string doctored) in faults)
        {
            Assert.AreNotEqual(template, doctored, $"The doctored copy with {what} is the template itself.");
            Assert.IsNotEmpty(MinimumAndReasonProblems(doctored), $"A template with {what} is not reported.");
        }
    }

    private static List<string> BundleIdProblems(string template, string rules)
    {
        List<string> problems = [];
        if (!PlistValues(template).TryGetValue("CFBundleIdentifier", out string? identifier))
        {
            problems.Add($"{Template} has no CFBundleIdentifier string.");
        }
        else if (identifier != BundleIdPlaceholder)
        {
            problems.Add($"{Template}'s CFBundleIdentifier is \"{identifier}\", not the placeholder {BundleIdPlaceholder}, so every identity's bundle would carry it.");
        }

        if (!BundleIdFill().IsMatch(rules))
        {
            problems.Add($"ConvertTo-InfoPlist in {Rules} does not fill {BundleIdPlaceholder} with the identity's bundle id ($identityValues.bundleId).");
        }

        if (!PlistArgument().IsMatch(rules))
        {
            problems.Add($"Get-PackArguments in {Rules} does not pass the filled Info.plist ($InfoPlist) as --plist.");
        }

        if (BundleIdArgument().IsMatch(rules))
        {
            problems.Add($"{Rules} passes vpk a --bundleId, which vpk 1.2.161 refuses beside --plist: \"Cannot use 'bundleId' and 'plist' options together, please choose one.\" (both Mac packs of CI run 46192094052 stopped so).");
        }

        return problems;
    }

    private static List<string> MinimumAndReasonProblems(string template)
    {
        List<string> problems = [];
        Dictionary<string, string> values = PlistValues(template);
        if (!values.TryGetValue("LSMinimumSystemVersion", out string? minimum))
        {
            problems.Add($"{Template} has no LSMinimumSystemVersion string.");
        }
        else if (!MacOSVersion().IsMatch(minimum) || !Version.TryParse(minimum, out Version? version))
        {
            problems.Add($"{Template}'s LSMinimumSystemVersion \"{minimum}\" is not a macOS version such as 15.0.");
        }
        else if (version != OldestSupportedMacOS)
        {
            problems.Add($"{Template}'s LSMinimumSystemVersion {minimum} is not macOS {OldestSupportedMacOS}, the oldest that both .NET 10 and Avalonia 12.1.6 support: an older one lets the app open where its runtime is unsupported, a newer one shuts out supported Macs.");
        }

        if (!values.TryGetValue("NSAppleEventsUsageDescription", out string? reason) || string.IsNullOrWhiteSpace(reason))
        {
            problems.Add($"{Template} has no NSAppleEventsUsageDescription, which macOS shows when Velopack asks for a password through Apple events.");
        }
        else if (reason != AppleEventsReason)
        {
            problems.Add($"{Template}'s NSAppleEventsUsageDescription \"{reason}\" is not the release design's \"{AppleEventsReason}\".");
        }

        return problems;
    }

    // The template's top dictionary: each key with the text of a <string>
    // value; other kinds of value are left out, so a missing string reads as
    // missing. The DOCTYPE is read, never fetched.
    private static Dictionary<string, string> PlistValues(string text)
    {
        XmlReaderSettings settings = new() { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
        using XmlReader reader = XmlReader.Create(new StringReader(text), settings);
        XElement dict = XDocument.Load(reader).Root?.Element("dict") ?? throw new InvalidDataException($"{Template} has no <plist><dict>.");
        Dictionary<string, string> values = new(StringComparer.Ordinal);
        XElement[] children = [.. dict.Elements()];
        for (int i = 0; i + 1 < children.Length; i += 2)
        {
            if (children[i].Name == "key" && children[i + 1].Name == "string")
            {
                values[children[i].Value] = children[i + 1].Value;
            }
        }

        return values;
    }

    private static string WithoutKey(string template, string key) =>
        Regex.Replace(template, @"\s*<key>" + Regex.Escape(key) + @"</key>\s*<string>[^<]*</string>", "");

    [GeneratedRegex(@"^\d{2}\.\d+(?:\.\d+)?$")]
    private static partial Regex MacOSVersion();

    [GeneratedRegex(@"(?m)^\s*bundleId\s*=\s*\[string\]\s*\$identityValues\.bundleId\s*$")]
    private static partial Regex BundleIdFill();

    [GeneratedRegex(@"'--plist',\s*\$InfoPlist\b")]
    private static partial Regex PlistArgument();

    // Any --bundleId option written into the rules' code, whatever its value.
    [GeneratedRegex(@"['""]--bundleId['""]")]
    private static partial Regex BundleIdArgument();
}
