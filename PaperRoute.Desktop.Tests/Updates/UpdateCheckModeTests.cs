using System.Text.Json.Nodes;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Startup;
using PaperRoute.Desktop.Tests.Platform;
using PaperRoute.Desktop.Updates;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Startup;
using Velopack;

namespace PaperRoute.Desktop.Tests.Updates;

// The update check's mode (release design 2.7 and 5.1; build 22, U1): it runs
// only in a test root, its feed and record lie inside that root, the copy
// Velopack starts after the update stays in it, and a copy Velopack did not
// install says so and changes nothing. Start-up's step 1 refuses with exit
// code 2 before anything is opened.
[TestClass]
public sealed class UpdateCheckModeTests
{
    // Fails when a feed or a record outside a valid test root is accepted:
    // each is refused by start-up's step 1, with a sentence that says why,
    // before anything is read or written; inside the root both are accepted.
    [TestMethod]
    public void TheUpdateCheckRefusesAFeedOutsideTheTestRoot()
    {
        using var root = new UpdateTestRoot();
        using var other = new UpdateTestRoot();
        string outsideFeed = other.Feed;
        string outsideRecord = Path.Combine(other.Folder, "record.json");

        Assert.AreEqual(StartupMode.Check, ReadOptions(Arguments(root.Folder, root.Feed, root.Record), out string accepted), accepted);

        foreach ((string What, string[] Args, string Expected) refused in new (string, string[], string)[]
        {
            ("a feed in another test root", Arguments(root.Folder, outsideFeed, root.Record), "\"--feed\" accepts only a folder inside the test root"),
            ("the temporary folder as the feed", Arguments(root.Folder, Path.GetTempPath(), root.Record), "\"--feed\" accepts only a folder inside the test root"),
            ("the test root itself as the feed", Arguments(root.Folder, root.Folder, root.Record), "\"--feed\" accepts only a folder inside the test root"),
            ("a feed that does not exist", Arguments(root.Folder, Path.Combine(root.Folder, "no-feed"), root.Record), "\"--feed\" found no folder"),
            ("a relative feed", Arguments(root.Folder, "feed", root.Record), "\"--feed\" accepts only a folder inside the test root"),
            ("a record in another test root", Arguments(root.Folder, root.Feed, outsideRecord), "\"--record\" accepts only a file inside the test root"),
            ("a record beside the test root", Arguments(root.Folder, root.Feed, root.Folder + "-record.json"), "\"--record\" accepts only a file inside the test root"),
            ("a record that is not JSON", Arguments(root.Folder, root.Feed, Path.Combine(root.Folder, "record.txt")), "ends in .json"),
            ("a record in a missing folder", Arguments(root.Folder, root.Feed, Path.Combine(root.Folder, "none", "record.json")), "a folder that does not exist"),
            ("a test root outside the temporary folder", Arguments(Path.Combine(root.Folder, "nested"), root.Feed, root.Record), "\"--test-root\" accepts only a folder directly inside the temporary folder"),
        })
        {
            Assert.IsNull(ReadOptions(refused.Args, out string error), $"{refused.What} was accepted.");
            StringAssert.Contains(error, refused.Expected, refused.What);
        }

        // The first copy never adds to an older record; the copy after the
        // update does.
        File.WriteAllText(root.Record, "[]");
        Assert.IsNull(ReadOptions(Arguments(root.Folder, root.Feed, root.Record), out string existing), "The first copy took an older record.");
        StringAssert.Contains(existing, "already exists");
        Assert.AreEqual(StartupMode.Check, ReadOptions(Arguments(root.Folder, root.Feed, root.Record, first: false), out string after), after);
        Assert.AreEqual("[]", File.ReadAllText(root.Record), "Reading the options wrote the record.");
        Assert.IsFalse(Directory.Exists(Path.Combine(root.Folder, "none")), "Reading the options made a folder.");
    }

    // Fails when a plain build does more than write installed false and exit
    // 2: in the test process (Velopack's locator as a copy it did not
    // install) the source is never asked, and the test root holds only what
    // it held and the record; and the real program, which no Velopack package
    // holds, run through start-up, exits 2 with that record.
    [TestMethod]
    public void OutsideAPackageTheCheckSaysSoAndChangesNothing()
    {
        using var root = new UpdateTestRoot();
        var source = new RecordingSource().With(UpdateTestRoot.PackageId, "1.1.0-ci.7.2", VelopackAssetType.Full);
        var updates = new VelopackUpdates(source, AppUpdateChannel.Preview, new NotInstalledLocator(root.Packages));
        string[] before = Listing(root.Folder);

        int exitCode = UpdateCheckRun.Run(root.Options(first: true), updates, TextWriter.Null);

        Assert.AreEqual(UpdateCheckRules.NotInstalledExitCode, exitCode);
        Assert.AreNotEqual(0, exitCode, "A copy that cannot update itself passed.");
        Assert.AreNotEqual(StartupSequence.NoOpenSslExitCode, exitCode, "A copy that cannot update itself took the exit code of a start without OpenSSL.");
        Assert.IsEmpty(source.Channels, "A copy Velopack did not install asked the feed.");
        Assert.IsEmpty(source.Downloads, "A copy Velopack did not install downloaded a package.");
        CollectionAssert.AreEqual(before.Append("update-record.json").Order(StringComparer.Ordinal).ToArray(), Listing(root.Folder),
            "The check changed the test root beyond its record.");
        AssertNotInstalled(root.Record);

        // The real program, started as a person would start a build, through
        // start-up's steps: the hold on the test root's data root, then step 7.
        using var real = new UpdateTestRoot();
        SessionStartupProcessTests.SelfCheckRun run = SessionStartupProcessTests.RunTrial(Arguments(real.Folder, real.Feed, real.Record));
        Assert.AreEqual(UpdateCheckRules.NotInstalledExitCode, run.ExitCode, $"The plain build's update check: {string.Join(" / ", run.Lines)} {run.Errors}");
        AssertNotInstalled(real.Record);
        Assert.IsEmpty(Directory.EnumerateFileSystemEntries(real.Feed), "The plain build wrote into the feed.");
    }

    // The arguments Velopack starts the updated copy with keep it in the same
    // test root, with the same feed, record and track, and start-up accepts
    // them as the copy after the update, a check mode.
    [TestMethod]
    public void TheCopyAfterTheUpdateStaysInTheTestRoot()
    {
        using var root = new UpdateTestRoot();
        TrialOptions first = root.Options(first: true, AppUpdateChannel.Stable);

        string[] restart = UpdateCheckRules.RestartArguments(first);

        CollectionAssert.AreEqual(new[]
        {
            "--update-check-after", "--test-root", root.Folder, "--feed", root.Feed, "--record", root.Record, "--track", "stable",
        }, restart);
        File.WriteAllText(root.Record, "[]");
        Assert.AreEqual(StartupMode.Check, ReadOptions(restart, out string error), error);
        Assert.IsTrue(TrialOptions.TryParse(restart, out TrialOptions? after, out string? parseError), parseError);
        Assert.IsTrue(after.UpdateCheckAfter);
        Assert.AreEqual(root.Folder, after.TestRoot);
        Assert.AreEqual(AppUpdateChannel.Stable, after.Track);
        Assert.ThrowsExactly<ArgumentException>(() => UpdateCheckRules.RestartArguments(after), "The copy after the update could start another.");
    }

    private static string[] Arguments(string testRoot, string feed, string record, bool first = true) =>
    [
        first ? "--update-check" : "--update-check-after", "--test-root", testRoot, "--feed", feed, "--record", record, "--track", "preview",
    ];

    // Start-up's step 1 on the arguments: the mode, or null with the
    // sentence it wrote on standard error.
    private static StartupMode? ReadOptions(string[] args, out string error)
    {
        var steps = new DesktopStartupSteps(new FakeSingleInstance(), () => throw new InvalidOperationException("Step 1 asked for the protector."), _ => { });
        TextWriter standardError = Console.Error;
        using var written = new StringWriter();
        Console.SetError(written);
        try
        {
            StartupMode? mode = steps.ReadOptions(args);
            error = written.ToString();
            return mode;
        }
        finally
        {
            Console.SetError(standardError);
        }
    }

    private static string[] Listing(string folder) =>
        [.. Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories).Select(path => Path.GetRelativePath(folder, path)).Order(StringComparer.Ordinal)];

    private static void AssertNotInstalled(string record)
    {
        Assert.IsTrue(File.Exists(record), "The check wrote no record.");
        JsonArray entries = JsonNode.Parse(File.ReadAllText(record))!.AsArray();
        Assert.AreEqual(1, entries.Count, entries.ToJsonString());
        JsonObject entry = entries[0]!.AsObject();
        Assert.AreEqual(UpdateCheckRun.FirstCopy, (string?)entry["copy"]);
        Assert.IsFalse((bool?)entry["installed"], "A copy Velopack did not install wrote installed true.");
        Assert.IsNull((string?)entry["velopackVersion"]);
        Assert.IsNull((string?)entry["startedFrom"]);
        Assert.IsNull(entry["found"], "A copy Velopack did not install looked for an update.");
        Assert.AreEqual(UpdateCheckRules.NotInstalledExitCode, (int?)entry["exitCode"]);
        StringAssert.StartsWith((string?)entry["outcome"], "not installed");
    }
}
