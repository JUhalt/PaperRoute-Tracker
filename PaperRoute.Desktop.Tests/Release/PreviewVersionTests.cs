using System.Reflection;
using System.Xml.Linq;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Errors;
using PaperRoute.Desktop.Updates;
using PaperRoute.ViewModels.Settings.About;
using Velopack;

namespace PaperRoute.Desktop.Tests.Release;

// The app's one version (the Preview step, PREVIEW1): the four projects
// release.yml checks against a tag (Desktop, view models, core, Platform)
// state one Version with an explicit AssemblyVersion and FileVersion of its
// A.B.C.0, and every place a person or a file reads the version shows that
// one: About, the Diagnostics report, error reports, the updater, and the
// backup manifest the core writes. A tag of that version is run through
// release.yml's own metadata step by ManualCertification/Test-ReleaseTagChecks.ps1.
[TestClass]
public sealed class PreviewVersionTests
{
    private const string DesktopProject = "PaperRoute.Desktop/PaperRoute.Desktop.csproj";

    private static readonly string[] s_releasedProjects =
    [
        DesktopProject,
        "PaperRoute.ViewModels/PaperRoute.ViewModels.csproj",
        "PaperRoute.Core/PaperRoute.Core.vbproj",
        "PaperRoute.Platform/PaperRoute.Platform.vbproj",
    ];

    [TestMethod]
    public void TheFourProjectsOfTheAppStateOneVersion()
    {
        string version = Stated(DesktopProject, "Version");
        string numeric = Numeric(version);
        Assert.IsTrue(version.Contains('-', StringComparison.Ordinal), $"{version} is not a Preview version (a version with a label).");

        foreach (string project in s_releasedProjects)
        {
            Assert.AreEqual(version, Stated(project, "Version"), $"{project} states another Version than {DesktopProject}.");
            Assert.AreEqual(numeric, Stated(project, "AssemblyVersion"), $"{project}'s AssemblyVersion is not {numeric}.");
            Assert.AreEqual(numeric, Stated(project, "FileVersion"), $"{project}'s FileVersion is not {numeric}.");
        }

        Assert.AreEqual(version, Stated("PaperRoute.Desktop.Tests/PaperRoute.Desktop.Tests.csproj", "Version"), "The tests state another version.");
        Assert.IsTrue(File.Exists(Path.Combine(ReleaseMatrix.RepositoryRoot(), "docs", "releases", version + ".md")), $"docs/releases/{version}.md, the notes a tag v{version} needs, is missing.");
    }

    [TestMethod]
    public void AboutTheDiagnosticsReportAndTheUpdaterShowTheProjectsVersion()
    {
        string version = Stated(DesktopProject, "Version");
        var numeric = new Version(Numeric(version));

        Assert.AreEqual(version, AboutSectionViewModel.ProgramVersion(), "About shows another version.");
        StringAssert.Contains(DiagnosticsReport.Build(DiagnosticsFacts.ForThisProcess(), new AppSettings()), "Version: " + version + Environment.NewLine, "The Diagnostics report shows another version.");
        Assert.AreEqual(version, ErrorReports.VersionText(), "An error report names another version.");
        Assert.AreEqual(version, VelopackUpdates.AssemblyVersion, "The updater compares another version.");
        Assert.AreEqual(version, PacketExportService.AppVersion(), "A backup's manifest records another version.");

        foreach (Assembly assembly in new[]
        {
            typeof(VelopackUpdates).Assembly,
            typeof(AboutSectionViewModel).Assembly,
            typeof(PacketExportService).Assembly,
            Assembly.Load("PaperRoute.Platform"),
        })
        {
            Assert.AreEqual(numeric, assembly.GetName().Version, $"{assembly.GetName().Name}'s assembly version.");
            Assert.AreEqual(numeric.ToString(), assembly.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version, $"{assembly.GetName().Name}'s file version.");
            string? informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            Assert.IsTrue(informational == version || informational?.StartsWith(version + "+", StringComparison.Ordinal) == true, $"{assembly.GetName().Name} carries '{informational}'.");
        }
    }

    // Master carries a 1.1 number (the maintainer's decision of November 21,
    // 2026), so an installed 1.0.x can update to a build of master. Velopack
    // compares versions with its own SemanticVersion, the type of a release's
    // Version, so the order is checked with it. A 1.0.x patch is made on
    // release/v1.0.x and must never outrank master.
    [TestMethod]
    public void TheVersionOrdersAboveEvery1_0ReleaseForTheUpdater()
    {
        string text = Stated(DesktopProject, "Version");
        SemanticVersion version = SemanticVersion.Parse(text);

        Assert.IsTrue(version > SemanticVersion.Parse("1.0.1"), $"{text} must order above v1.0.1 for the updater.");
        Assert.IsTrue(version.Major > 1 || version.Minor >= 1, $"{text} must order above every 1.0.x patch.");
    }

    // A property the project states once, unconditioned, in a PropertyGroup.
    private static string Stated(string project, string name)
    {
        XDocument document = XDocument.Load(Path.Combine(ReleaseMatrix.RepositoryRoot(), project));
        string[] values = [.. document.Root!.Elements("PropertyGroup").Elements(name)
            .Where(element => element.Attribute("Condition") is null)
            .Select(element => element.Value.Trim())];
        Assert.HasCount(1, values, $"{project} states {name} {values.Length} times.");
        return values[0];
    }

    // A.B.C.0, as release.yml's Get-NumericVersion makes it.
    private static string Numeric(string version) => version.Split('-', 2)[0] + ".0";
}
