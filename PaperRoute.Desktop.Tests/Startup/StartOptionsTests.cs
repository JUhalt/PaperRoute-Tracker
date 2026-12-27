using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Startup;

// The start-up design's first arguments (2.1, 2.4a, 2.4b; build 6 I3) and the
// test root's rule (risk 18: "--test-root" ships, and can only point into the
// temporary folder). Parsing reads no file; the test root's rule reads the
// folder's name and whether it exists, and nothing inside it.
[TestClass]
public sealed class StartOptionsTests
{
    private readonly List<string> _made = [];

    [TestCleanup]
    public void DeleteTheFoldersMade()
    {
        foreach (string folder in _made.Where(Directory.Exists))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [TestMethod]
    public void AMadeTestRootIsAccepted()
    {
        string root = MakeTestRoot(TestRootName());

        Assert.IsNull(TestRoot.RefusalFor(root), "A folder made as the rule says was refused.");
        Assert.IsNull(TestRoot.RefusalFor(root + Path.DirectorySeparatorChar), "A trailing separator made the folder another.");
    }

    [TestMethod]
    public void ATestRootOutsideTheTemporaryFolderIsRefused()
    {
        string parent = MakeTestRoot(TestRootName());
        string nested = Path.Combine(parent, TestRootName());
        Directory.CreateDirectory(nested);

        string? refusal = TestRoot.RefusalFor(nested);

        Assert.IsNotNull(refusal, "A folder one level further down than the temporary folder's children was accepted.");
        StringAssert.Contains(refusal, "directly inside the temporary folder");
        Assert.IsNotNull(TestRoot.RefusalFor(Path.GetTempPath()), "The temporary folder itself was accepted.");
        Assert.IsNotNull(TestRoot.RefusalFor("PaperRoute-Test-0123abcd"), "A relative path was accepted.");
    }

    [TestMethod]
    [DataRow("PaperRoute-Example-0123abcd", DisplayName = "the example's prefix")]
    [DataRow("PaperRoute-Test-0123abc", DisplayName = "seven hex digits")]
    [DataRow("PaperRoute-Test-0123abcde", DisplayName = "nine hex digits")]
    [DataRow("PaperRoute-Test-0123abcg", DisplayName = "a letter that is not hex")]
    [DataRow("paperroute-test-0123abcd", DisplayName = "the prefix in lower case")]
    public void ATestRootWithAnotherNameIsRefused(string name)
    {
        // The name is read before the folder is looked for, so none is made.
        string named = Path.Combine(Path.GetTempPath(), name);

        string? refusal = TestRoot.RefusalFor(named);

        Assert.IsNotNull(refusal, $"The name {name} was accepted.");
        StringAssert.Contains(refusal, "named PaperRoute-Test- and 8 hex digits");
    }

    [TestMethod]
    public void AMissingTestRootIsRefused()
    {
        string missing = Path.Combine(Path.GetTempPath(), TestRootName());

        string? refusal = TestRoot.RefusalFor(missing);

        Assert.IsNotNull(refusal, "A folder that does not exist was accepted.");
        StringAssert.Contains(refusal, "found no folder");
        Assert.IsFalse(Directory.Exists(missing), "The rule made the folder.");
    }

    [TestMethod]
    [DataRow("--start-check|C:/r.json|--test-root|T", "\"--start-check\" needs \"--action\"", DisplayName = "a check without an action")]
    [DataRow("--start-check|C:/r.json|--action|hold", "needs \"--test-root <folder>\" or \"--example\"", DisplayName = "a check without a library")]
    [DataRow("--start-check|C:/r.json|--action|recover|--test-root|T", "\"--action\" needs one of: hold, no-home, restart, example, example-window.", DisplayName = "an action no build has")]
    [DataRow("--action|hold", "\"--action\" is accepted only with \"--start-check\".", DisplayName = "an action without a check")]
    [DataRow("--test-root|T", "\"--test-root\" is accepted only with \"--start-check\"", DisplayName = "a test root without a check")]
    [DataRow("--start-check|C:/r.json|--action|hold|--test-root|T|--self-check", "leave out \"--self-check\"", DisplayName = "a check with the self-check")]
    [DataRow("--start-check|C:/r.json|--action|hold|--example|--test-root|T", "leave out \"--test-root\"", DisplayName = "the example on a test root")]
    [DataRow("--example|--snapshot-from|C:/library", "leave out \"--test-root\" and \"--snapshot-from\"", DisplayName = "the example and a snapshot")]
    [DataRow("--test-root", "\"--test-root\" needs the full path", DisplayName = "a test root with no folder")]
    public void TheStartArgumentsAreRefusedWhenTheyDoNotGoTogether(string commandLine, string expected)
    {
        bool parsed = TrialOptions.TryParse(commandLine.Split('|'), out TrialOptions? options, out string? error);

        Assert.IsFalse(parsed, $"The command line {commandLine} was accepted.");
        Assert.IsNull(options);
        StringAssert.Contains(error, expected);
    }

    [TestMethod]
    public void TheStartCheckAndTheExampleAreRead()
    {
        Assert.IsTrue(TrialOptions.TryParse(["--start-check", "C:/r.json", "--test-root", "T", "--action", "hold"], out TrialOptions? check, out string? error), error);
        Assert.AreEqual("C:/r.json", check.StartCheckFile);
        Assert.AreEqual("T", check.TestRoot);
        Assert.AreEqual(StartCheckAction.Hold, check.Action);
        Assert.IsFalse(check.Example);

        Assert.IsTrue(TrialOptions.TryParse(["--example", "--start-check", "C:/r.json", "--action", "NO-HOME"], out TrialOptions? example, out error), error);
        Assert.IsTrue(example.Example);
        Assert.IsNull(example.TestRoot);
        Assert.AreEqual(StartCheckAction.NoHome, example.Action);

        Assert.IsTrue(TrialOptions.TryParse(["--example"], out TrialOptions? plain, out error), error);
        Assert.IsTrue(plain.Example);
        Assert.IsNull(plain.StartCheckFile);
    }

    // L1's arguments (start-up design 2.3, 2.4b, 2.6): the replaced copy's id,
    // the window check's record, and the Online services choices as given.
    [TestMethod]
    public void TheRelaunchArgumentsAreReadAndRefusedWhenTheyCannotRun()
    {
        Assert.IsTrue(TrialOptions.TryParse(["--example", "--restarted-by", "4242", "--work-offline", "--services-off=openalex"], out TrialOptions? restarted, out string? error), error);
        Assert.AreEqual(4242, restarted.RestartedBy);
        CollectionAssert.AreEqual(new[] { "--work-offline", "--services-off=openalex" }, restarted.OnlineArguments.ToArray());

        Assert.IsTrue(TrialOptions.TryParse(["--example", "--window-check", "C:/w.json"], out TrialOptions? window, out error), error);
        Assert.AreEqual("C:/w.json", window.WindowCheckFile);
        Assert.IsNull(window.RestartedBy);
        Assert.IsEmpty(window.OnlineArguments);

        foreach ((string[] args, string expected) in new (string[], string)[]
        {
            (["--restarted-by", "abc"], "\"--restarted-by\" needs the id"),
            (["--restarted-by", "0"], "\"--restarted-by\" needs the id"),
            (["--restarted-by"], "\"--restarted-by\" needs the id"),
            (["--restarted-by", "1", "--restarted-by", "2"], "\"--restarted-by\" is given twice."),
            (["--window-check"], "\"--window-check\" needs the full path"),
            (["--window-check", "C:/w.json", "--self-check"], "leave out \"--self-check\""),
            (["--window-check", "C:/w.json", "--start-check", "C:/r.json", "--test-root", "T", "--action", "hold"], "leave out \"--self-check\""),
            (["--window-check", "C:/w.json"], "\"--window-check\" needs \"--example\""),
        })
        {
            Assert.IsFalse(TrialOptions.TryParse(args, out _, out error), string.Join(' ', args));
            StringAssert.Contains(error, expected, string.Join(' ', args));
        }
    }

    // The update check's arguments (release design 2.7; build 22, U1): both
    // copies take a test root, a feed, a record and a track, which go with
    // nothing else; where the feed and record may lie is UpdateCheckModeTests'.
    [TestMethod]
    public void TheUpdateCheckArgumentsAreReadAndRefusedWhenTheyCannotRun()
    {
        string[] check = ["--update-check", "--test-root", "T", "--feed", "C:/f", "--record", "C:/r.json", "--track", "Stable"];
        Assert.IsTrue(TrialOptions.TryParse(check, out TrialOptions? first, out string? error), error);
        Assert.IsTrue(first.UpdateCheck);
        Assert.IsFalse(first.UpdateCheckAfter);
        Assert.AreEqual("T", first.TestRoot);
        Assert.AreEqual("C:/f", first.Feed);
        Assert.AreEqual("C:/r.json", first.UpdateRecordFile);
        Assert.AreEqual(ManuscriptPipeline.Models.AppUpdateChannel.Stable, first.Track);
        Assert.IsNull(first.StartCheckFile);

        Assert.IsTrue(TrialOptions.TryParse(["--update-check-after", .. check[1..^1], "preview"], out TrialOptions? after, out error), error);
        Assert.IsTrue(after.UpdateCheckAfter);
        Assert.IsFalse(after.UpdateCheck);
        Assert.AreEqual(ManuscriptPipeline.Models.AppUpdateChannel.Preview, after.Track);

        foreach ((string[] args, string expected) in new (string[], string)[]
        {
            (["--update-check", "--feed", "C:/f", "--record", "C:/r.json", "--track", "preview"], "\"--update-check\" needs \"--test-root <folder>\""),
            (["--update-check", "--test-root", "T", "--record", "C:/r.json", "--track", "preview"], "needs \"--feed <folder>\", \"--record <file>.json\" and \"--track preview\""),
            (["--update-check-after", "--test-root", "T", "--feed", "C:/f", "--track", "preview"], "\"--update-check-after\" needs \"--feed <folder>\""),
            (["--update-check", "--test-root", "T", "--feed", "C:/f", "--record", "C:/r.json"], "needs \"--feed <folder>\""),
            (["--update-check", "--update-check-after", .. check[1..]], "give one or the other"),
            ([.. check, "--self-check"], "leave out \"--self-check\""),
            ([.. check, "--example"], "leave out \"--self-check\""),
            ([.. check, "--start-check", "C:/s.json", "--action", "hold"], "leave out \"--self-check\""),
            ([.. check, "--snapshot-from", "C:/library"], "leave out \"--self-check\""),
            ([.. check[..^2], "--track", "beta"], "\"--track\" needs preview or stable"),
            ([.. check, "--track", "preview"], "\"--track\" is given twice."),
            ([.. check, "--feed", "C:/g"], "\"--feed\" is given twice."),
            ([.. check, "--record", "C:/s.json"], "\"--record\" is given twice."),
            (["--update-check", "--test-root", "T", "--feed", "--record", "C:/r.json", "--track", "preview"], "\"--feed\" needs the full path"),
            (["--feed", "C:/f"], "\"--feed\", \"--record\" and \"--track\" are accepted only with \"--update-check\""),
            (["--self-check", "--track", "preview"], "are accepted only with \"--update-check\""),
            (["--example", "--record", "C:/r.json"], "are accepted only with \"--update-check\""),
        })
        {
            Assert.IsFalse(TrialOptions.TryParse(args, out TrialOptions? refused, out error), string.Join(' ', args));
            Assert.IsNull(refused);
            StringAssert.Contains(error, expected, string.Join(' ', args));
        }
    }

    private static string TestRootName() => TestRoot.Prefix + Guid.NewGuid().ToString("N")[..8];

    private string MakeTestRoot(string name)
    {
        string root = Path.Combine(Path.GetTempPath(), name);
        Directory.CreateDirectory(root);
        _made.Add(root);
        return root;
    }
}
