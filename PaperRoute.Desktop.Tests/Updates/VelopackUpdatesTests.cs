using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Updates;
using PaperRoute.ViewModels.Startup;
using PaperRoute.ViewModels.Updates;
using Velopack;

namespace PaperRoute.Desktop.Tests.Updates;

// VelopackUpdates, the one class that builds Velopack's UpdateManager, and
// the update check's record (release design 2.7 and 5.1; build 22, U1), over
// an update source held in memory (RecordingSource) and Velopack's own test
// locator. No updater is started and no network is reached: a real update
// runs only on a packed program, in CI (Test-UpdateRehearsal.ps1).
[TestClass]
public sealed partial class VelopackUpdatesTests
{
    private const string Owner = "Updates/VelopackUpdates.cs";

    // Fails when the options carry another channel than
    // ReleaseChannels.ForThisProcess: the source records the channel Velopack
    // asks it for, for each track, and the record names the same channel.
    [TestMethod]
    public void TheUpdateCheckUsesThisProcessesChannel()
    {
        using var root = new UpdateTestRoot();
        foreach (AppUpdateChannel track in new[] { AppUpdateChannel.Preview, AppUpdateChannel.Stable })
        {
            string? expected = ReleaseChannels.ForThisProcess(track);
            Assert.IsNotNull(expected, "This test runs on a system and processor a release builds for.");
            var source = new RecordingSource().With(UpdateTestRoot.PackageId, "1.1.0-ci.7.2", VelopackAssetType.Full);
            var updates = new VelopackUpdates(source, track, root.InstalledAt("1.1.0-ci.7.2"));

            Assert.IsNull(updates.CheckAsync().GetAwaiter().GetResult(), "The feed holds only this copy's own version.");

            CollectionAssert.AreEqual(new[] { expected }, source.Channels, $"The {track} check asked another channel than this process's.");
            Assert.AreEqual(expected, updates.Options.ExplicitChannel);
            Assert.AreEqual(expected, updates.Channel);
        }

        Assert.AreNotEqual(ReleaseChannels.ForThisProcess(AppUpdateChannel.Preview), ReleaseChannels.ForThisProcess(AppUpdateChannel.Stable),
            "The two tracks name one channel, so the test could not tell them apart.");

        using var record = new UpdateTestRoot();
        var after = new VelopackUpdates(new RecordingSource().With(UpdateTestRoot.PackageId, "1.1.0-ci.7.2", VelopackAssetType.Full),
            AppUpdateChannel.Stable, record.InstalledAt("1.1.0-ci.7.2"));
        Assert.AreEqual(UpdateCheckRules.PassedExitCode, UpdateCheckRun.Run(record.Options(first: false, AppUpdateChannel.Stable), after, TextWriter.Null));
        JsonObject entry = SingleEntry(record.Record);
        Assert.AreEqual(ReleaseChannels.ForThisProcess(AppUpdateChannel.Stable), (string?)entry["channel"]);
        Assert.AreEqual("stable", (string?)entry["track"]);
    }

    // Fails when the record's version is not UpdateManager.CurrentVersion,
    // the version Velopack read from the installed package: the program's
    // own assembly version is the same in N-1 and N (one publish), so it is
    // written beside it, never in its place.
    [TestMethod]
    public void TheUpdateRecordUsesVelopacksVersion()
    {
        using var root = new UpdateTestRoot();
        var source = new RecordingSource().With(UpdateTestRoot.PackageId, "1.1.0-ci.7.2", VelopackAssetType.Full);
        var updates = new VelopackUpdates(source, AppUpdateChannel.Preview, root.InstalledAt("1.1.0-ci.7.2"));

        int exitCode = UpdateCheckRun.Run(root.Options(first: false), updates, TextWriter.Null);

        Assert.AreEqual(UpdateCheckRules.PassedExitCode, exitCode, "The copy after the update found nothing newer, which is a pass.");
        JsonObject entry = SingleEntry(root.Record);
        Assert.AreEqual(UpdateCheckRun.RestartedCopy, (string?)entry["copy"]);
        Assert.IsTrue((bool?)entry["installed"]);
        Assert.AreEqual("1.1.0-ci.7.2", (string?)entry["velopackVersion"], "The record's version is not Velopack's.");
        Assert.AreEqual(updates.CurrentVersion, (string?)entry["velopackVersion"]);
        Assert.AreEqual(VelopackUpdates.AssemblyVersion, (string?)entry["assemblyVersion"]);
        Assert.AreNotEqual((string?)entry["velopackVersion"], (string?)entry["assemblyVersion"],
            "The test's package version equals the program's own, so the test could not tell them apart.");
        Assert.AreEqual(UpdateTestRoot.PackageId, (string?)entry["appId"]);
        Assert.AreEqual(root.Program, (string?)entry["startedFrom"], "The record does not say where Velopack found this copy.");
        Assert.IsNull((string?)entry["found"], "The feed offered this copy something newer.");
        Assert.AreEqual(UpdateCheckRules.PassedExitCode, (int?)entry["exitCode"]);
        Assert.AreEqual(Environment.ProcessId, (int?)entry["processId"]);
    }

    // Fails when an update could go back: AllowVersionDowngrade is false, and
    // a feed whose newest version is older than the installed one offers
    // nothing, downloads nothing and fails the first copy, though Velopack
    // would offer that version if a downgrade were allowed.
    [TestMethod]
    public void TheUpdateNeverGoesBack()
    {
        using var root = new UpdateTestRoot();
        var source = new RecordingSource().With(UpdateTestRoot.PackageId, "1.1.0-ci.7.1", VelopackAssetType.Full);
        var updates = new VelopackUpdates(source, AppUpdateChannel.Preview, root.InstalledAt("1.1.0-ci.7.2"));

        Assert.IsFalse(updates.Options.AllowVersionDowngrade, "VelopackUpdates lets an update go back to an older version.");
        Assert.IsFalse(VelopackUpdates.OptionsFor("preview").AllowVersionDowngrade);
        int exitCode = UpdateCheckRun.Run(root.Options(first: true), updates, TextWriter.Null);

        Assert.AreEqual(UpdateCheckRules.FailedExitCode, exitCode, "An older version in the feed was taken as an update.");
        Assert.IsEmpty(source.Downloads, "An older version was downloaded.");
        JsonObject entry = SingleEntry(root.Record);
        Assert.IsNull((string?)entry["found"]);
        StringAssert.StartsWith((string?)entry["outcome"], "no update");

        // Teeth: the same feed and copy, with a downgrade allowed, offer the
        // older version, so the feed above did hold one to refuse.
        var allowing = new UpdateManager(new RecordingSource().With(UpdateTestRoot.PackageId, "1.1.0-ci.7.1", VelopackAssetType.Full),
            new UpdateOptions { ExplicitChannel = updates.Channel, AllowVersionDowngrade = true }, root.InstalledAt("1.1.0-ci.7.2"));
        UpdateInfo? downgrade = allowing.CheckForUpdatesAsync().GetAwaiter().GetResult();
        Assert.IsNotNull(downgrade, "With a downgrade allowed the feed offers nothing either, so the test shows nothing.");
        Assert.IsTrue(downgrade.IsDowngrade);
    }

    // On Windows a candidate is a separate app beside Stable, and both read
    // one saved channel. With Stable chosen, the candidate's feed names the
    // Stable app's package: that is no update of this copy, and nothing of
    // it is downloaded.
    [TestMethod]
    public void AReleaseOfAnotherAppIsNoUpdate()
    {
        using var root = new UpdateTestRoot();
        const string Other = "JUhalt.PaperRouteTracker";
        var source = new RecordingSource().With(Other, "1.2.0", VelopackAssetType.Full);
        var updates = new VelopackUpdates(source, AppUpdateChannel.Stable, root.InstalledAt("1.1.0-rc.1"));

        Assert.IsNull(updates.CheckAsync().GetAwaiter().GetResult(), "Another app's release was offered as an update of this one.");
        Assert.IsEmpty(source.Downloads);

        // The id counts, however its letters are written.
        var own = new RecordingSource().With(UpdateTestRoot.PackageId.ToUpperInvariant(), "1.2.0", VelopackAssetType.Full);
        Assert.IsNotNull(new VelopackUpdates(own, AppUpdateChannel.Stable, root.InstalledAt("1.1.0-rc.1")).CheckAsync().GetAwaiter().GetResult(),
            "This app's own release was not offered.");

        // Teeth: Velopack by itself offers the other app's release.
        var bare = new UpdateManager(new RecordingSource().With(Other, "1.2.0", VelopackAssetType.Full), updates.Options, root.InstalledAt("1.1.0-rc.1"));
        Assert.IsNotNull(bare.CheckForUpdatesAsync().GetAwaiter().GetResult(), "Velopack refuses it by itself, so the test shows nothing.");
    }

    // The first copy's whole path but the updater: it finds the newer
    // version, downloads it (a full package here: a delta needs a base
    // package and Velopack's patch tool, which only a packed program has),
    // records both, and writes the failure when the updater cannot be started
    // (Velopack's test locator names no updater), in place of the entry it
    // wrote before, with exit code 1.
    [TestMethod]
    public void AFirstCopyRecordsWhatItDownloadedAndAnUpdaterThatCannotStart()
    {
        using var root = new UpdateTestRoot();
        var source = new RecordingSource()
            .With(UpdateTestRoot.PackageId, "1.1.0-ci.7.1", VelopackAssetType.Full)
            .With(UpdateTestRoot.PackageId, "1.1.0-ci.7.2", VelopackAssetType.Full);
        var updates = new VelopackUpdates(source, AppUpdateChannel.Preview, root.InstalledAt("1.1.0-ci.7.1"));

        int exitCode = UpdateCheckRun.Run(root.Options(first: true), updates, TextWriter.Null);

        Assert.AreEqual(UpdateCheckRules.FailedExitCode, exitCode);
        CollectionAssert.AreEqual(new[] { $"{UpdateTestRoot.PackageId}-1.1.0-ci.7.2-full.nupkg" }, source.Downloads);
        JsonObject entry = SingleEntry(root.Record);
        Assert.AreEqual(UpdateCheckRun.FirstCopy, (string?)entry["copy"]);
        Assert.AreEqual("1.1.0-ci.7.1", (string?)entry["velopackVersion"]);
        Assert.AreEqual("1.1.0-ci.7.2", (string?)entry["found"]);
        Assert.AreEqual("Full 1.1.0-ci.7.2", (string?)entry["downloaded"]?.AsArray().Single());
        Assert.IsFalse((bool?)entry["deltaApplied"], "A full package was counted as a delta.");
        CollectionAssert.AreEqual(UpdateCheckRules.RestartArguments(root.Options(first: true)),
            entry["restartArguments"]!.AsArray().Select(node => (string?)node).ToArray());
        StringAssert.StartsWith((string?)entry["outcome"], "failed:");
        Assert.AreEqual(UpdateCheckRules.FailedExitCode, (int?)entry["exitCode"]);
    }

    // A delta counts only when deltas alone came: one delta, or several; a
    // full package beside them (Velopack's fallback) or alone is no delta.
    [TestMethod]
    public void ADeltaCountsOnlyWhenNoFullPackageCame()
    {
        VelopackAsset Asset(VelopackAssetType type) => new() { Type = type, Version = SemanticVersion.Parse("1.1.0-ci.7.2") };

        Assert.IsTrue(UpdateCheckRun.DeltaApplied([Asset(VelopackAssetType.Delta)]));
        Assert.IsTrue(UpdateCheckRun.DeltaApplied([Asset(VelopackAssetType.Delta), Asset(VelopackAssetType.Delta)]));
        Assert.IsFalse(UpdateCheckRun.DeltaApplied([Asset(VelopackAssetType.Delta), Asset(VelopackAssetType.Full)]), "A fallback to the full package counted as a delta.");
        Assert.IsFalse(UpdateCheckRun.DeltaApplied([Asset(VelopackAssetType.Full)]));
        Assert.IsFalse(UpdateCheckRun.DeltaApplied([]), "Nothing downloaded counted as a delta.");
    }

    // Fails when a type other than VelopackUpdates names Velopack's
    // UpdateManager in the interface's sources (PaperRoute.Desktop's, and the
    // view models', where Velopack is not referenced at all), or when
    // VelopackUpdates does not build exactly one. Velopack is allowed in
    // PaperRoute.Desktop (rule P1), so no ban guards this; the sources are
    // read as text, copied to the test output (Source, ViewModelSources).
    [TestMethod]
    public void OnlyVelopackUpdatesBuildsAnUpdateManager()
    {
        Dictionary<string, string> sources = InterfaceSources();
        List<string> problems = OwnerProblems(sources);
        Assert.IsEmpty(problems, "Only VelopackUpdates may build or name Velopack's UpdateManager: " + string.Join(" ", problems));

        // Teeth: a second builder, a fully qualified or aliased name, a
        // subclass, and an owner that no longer builds one are reported; a
        // comment that names it is not.
        const string Program = "Program.cs";
        Assert.IsTrue(sources.ContainsKey(Program) && sources.ContainsKey(Owner), "The sources hold no Program.cs or owner to doctor.");
        (string What, Dictionary<string, string> Files)[] faults =
        [
            ("a second builder", With(sources, Program, sources[Program] + "\ninternal static class Second { public static object Make() => new UpdateManager(\"/tmp/feed\"); }\n")),
            ("a fully qualified name", With(sources, "Shell/Updates.cs", "namespace X;\ninternal static class Y { public static object Z(string f) => new Velopack.UpdateManager(f); }\n")),
            ("an alias", With(sources, "Shell/Updates.cs", "using Manager = Velopack.UpdateManager;\n")),
            ("a subclass in the view models", With(sources, "../ViewModels/Updates/Mine.cs", "public sealed class Mine : UpdateManager { }\n")),
            ("an owner that builds none", With(sources, Owner, sources[Owner].Replace("new UpdateManager(", "Build(", StringComparison.Ordinal))),
            ("an owner that builds two", With(sources, Owner, sources[Owner] + "\ninternal static class Again { public static object A(Velopack.Sources.IUpdateSource s) => new UpdateManager(s); }\n")),
            ("a builder after a web address on its line", With(sources, "Shell/Updates.cs", "internal static class Web { public static object A(Velopack.Sources.IUpdateSource s) { string u = \"https://example.org\"; return new UpdateManager(s); } }\n")),
        ];
        foreach ((string what, Dictionary<string, string> files) in faults)
        {
            Assert.IsNotEmpty(OwnerProblems(files), $"Sources with {what} are not reported.");
        }

        Assert.IsEmpty(OwnerProblems(With(sources, Program, sources[Program] + "\n// Only VelopackUpdates builds an UpdateManager.\n")),
            "A comment that names UpdateManager is reported.");
    }

    private static List<string> OwnerProblems(Dictionary<string, string> sources)
    {
        List<string> problems = [];
        foreach ((string file, string text) in sources)
        {
            string code = Comments().Replace(text, "");
            int named = UpdateManagerName().Count(code);
            if (file == Owner)
            {
                int built = BuildsOne().Count(code);
                if (built != 1)
                {
                    problems.Add($"{file} builds {built} UpdateManager instances, not one.");
                }
            }
            else if (named > 0)
            {
                problems.Add($"{file} names UpdateManager {named} time(s).");
            }
        }

        if (!sources.ContainsKey(Owner))
        {
            problems.Add($"There is no {Owner}.");
        }

        return problems;
    }

    // Every .cs file of PaperRoute.Desktop by its path in the project, and of
    // PaperRoute.ViewModels under "../ViewModels/".
    private static Dictionary<string, string> InterfaceSources()
    {
        var sources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string folder, string prefix) in new[] { ("Source", ""), ("ViewModelSources", "../ViewModels/") })
        {
            string root = Path.Combine(AppContext.BaseDirectory, folder);
            Assert.IsTrue(Directory.Exists(root), $"The test output holds no {folder} folder.");
            foreach (string file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                sources[prefix + Path.GetRelativePath(root, file).Replace('\\', '/')] = File.ReadAllText(file);
            }
        }

        Assert.IsGreaterThan(50, sources.Count, "Too few sources were read.");
        return sources;
    }

    private static Dictionary<string, string> With(Dictionary<string, string> sources, string file, string text) =>
        new(sources, StringComparer.Ordinal) { [file] = text };

    private static JsonObject SingleEntry(string record)
    {
        Assert.IsTrue(File.Exists(record), "The check wrote no record.");
        JsonArray entries = JsonNode.Parse(File.ReadAllText(record))!.AsArray();
        Assert.AreEqual(1, entries.Count, $"The record holds {entries.Count} entries, not one: {entries.ToJsonString()}");
        return entries[0]!.AsObject();
    }

    // Line comments, whole or at a line's end, so a comment that names the
    // type does not count.
    // A comment starts a line or follows a space; a "//" inside a web
    // address in a string does not start one.
    [GeneratedRegex(@"(?m)(?<=^|\s)//.*$")]
    private static partial Regex Comments();

    [GeneratedRegex(@"\bUpdateManager\b")]
    private static partial Regex UpdateManagerName();

    [GeneratedRegex(@"\bnew\s+(?:Velopack\.)?UpdateManager\s*\(")]
    private static partial Regex BuildsOne();
}
