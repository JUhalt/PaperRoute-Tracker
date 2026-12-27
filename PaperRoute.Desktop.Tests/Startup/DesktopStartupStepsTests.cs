using ManuscriptPipeline;
using PaperRoute.Desktop.Platform;
using PaperRoute.Desktop.Startup;
using PaperRoute.Desktop.Tests.Keys;
using PaperRoute.Desktop.Tests.Platform;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Startup;

// The real steps' parts that can run in this process (start-up design 2.4
// and 2.7, build 6 I3): step 6 with an in-memory single instance and keyring,
// and the no-window message's two forms. The steps that start a session or
// resolve a root run only in child processes (StartProcessTests): a session is
// set once per process, and this one keeps its storage guard.
[TestClass]
public sealed class DesktopStartupStepsTests
{
    private const string Account = "PaperRoute-StartupStepsTests";

    private static readonly string s_dataRoot = Path.Combine(Path.GetTempPath(), "startup steps data root");

    // From K1: only a copy that holds its library may make a master key, so
    // step 6 allows it after a successful hold, and never for a second copy.
    [TestMethod]
    public void OnlyATakenHoldAllowsTheKeyringToMakeAMasterKey()
    {
        var keyring = new FakeKeyring();
        var protector = new KeyringSecretProtector(keyring, () => false, Account);

        var heldElsewhere = new FakeSingleInstance();
        heldElsewhere.HoldElsewhere(s_dataRoot);
        var secondCopy = new DesktopStartupSteps(heldElsewhere, () => protector, NoMessage);
        Assert.IsNull(secondCopy.TryHold(s_dataRoot), "The fake's other copy holds the library.");
        Assert.ThrowsExactly<InvalidOperationException>(() => protector.Protect([1, 2, 3]),
            "A second copy let the keyring make a master key.");
        Assert.AreEqual(0, keyring.SetCalls, "A second copy stored a master key.");

        var instances = new FakeSingleInstance();
        var holder = new DesktopStartupSteps(instances, () => protector, NoMessage);
        using IDisposable? hold = holder.TryHold(s_dataRoot);
        Assert.IsNotNull(hold, "The step took no hold on a library nobody holds.");
        CollectionAssert.AreEqual(new[] { "hold " + s_dataRoot }, instances.Calls.ToArray(), "Step 6 holds the data root it was given.");

        byte[] stored = protector.Protect([1, 2, 3]);
        Assert.IsNotEmpty(stored);
        Assert.AreEqual(1, keyring.SetCalls, "The copy that took its hold could not make the master key.");
    }

    // An exception while the hold is taken (a lock file a read-only or full
    // disk will not open) goes on to the sequence as a failed step, which
    // StartupSequenceTests.AHoldThatThrowsIsAStartupFailureNeverASecondCopy
    // shows ends start-up with that error. It is never read as another copy
    // holding the library, and it allows no master key.
    [TestMethod]
    public void AHoldThatThrowsGoesOnAndAllowsNoMasterKey()
    {
        var keyring = new FakeKeyring();
        var protector = new KeyringSecretProtector(keyring, () => false, Account);
        var refused = new IOException("The lock file could not be opened: the disk is full.");
        var steps = new DesktopStartupSteps(new ThrowingSingleInstance(refused), () => protector, NoMessage);

        IOException error = Assert.ThrowsExactly<IOException>(() => steps.TryHold(s_dataRoot),
            "Step 6 turned a hold that throws into an answer.");

        Assert.AreSame(refused, error, "Step 6 passes the hold's own error on.");
        Assert.ThrowsExactly<InvalidOperationException>(() => protector.Protect([1, 2, 3]),
            "A copy whose hold failed let the keyring make a master key.");
        Assert.AreEqual(0, keyring.SetCalls, "A copy whose hold failed stored a master key.");
    }

    // Step 1 names the kind of start, which decides a second copy's exit: 0
    // for a person's, 3 for a check mode (design section 1). Every mode that
    // runs a fixed task with no person is a check, the trial's three as well
    // as the start check, so a second copy started by the platform check's
    // "--self-check" never exits 0, which the platform check reads as a pass.
    // Reading the command line calls nothing in the core and opens nothing;
    // the JSON file named is new and never written.
    [TestMethod]
    [DataRow("", StartupMode.Person, DisplayName = "a plain start")]
    [DataRow("--example", StartupMode.Person, DisplayName = "--example")]
    [DataRow("--self-check", StartupMode.Check, DisplayName = "--self-check")]
    [DataRow("--example --self-check", StartupMode.Check, DisplayName = "--example --self-check")]
    [DataRow("--measure {json}", StartupMode.Check, DisplayName = "--measure")]
    [DataRow("--platform-check {json}", StartupMode.Check, DisplayName = "--platform-check")]
    [DataRow("--start-check {json} --example --action hold", StartupMode.Check, DisplayName = "--start-check")]
    public void EveryCheckModeIsACheckAndEveryOtherStartAPersons(string commandLine, StartupMode expected)
    {
        string json = Path.Combine(Path.GetTempPath(), $"PaperRoute-ReadOptions-{Guid.NewGuid():N}.json");
        string[] args = [.. commandLine.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(argument => argument == "{json}" ? json : argument)];
        var steps = new DesktopStartupSteps(new FakeSingleInstance(), () => throw new InvalidOperationException("Step 1 asked for the protector."), NoMessage);

        Assert.AreEqual(expected, steps.ReadOptions(args), $"\"{commandLine}\" is the wrong kind of start, which gives a second copy the wrong exit code.");
        Assert.IsFalse(File.Exists(json), "Step 1 wrote the JSON file it was given.");
    }

    // Both copies of the update check (build 22, U1) are check modes, so a
    // second copy of either exits 3, never 0, which the update rehearsal
    // would read as a pass. Step 1 itself, on a made test root, is in
    // UpdateCheckModeTests.
    [TestMethod]
    [DataRow("--update-check", DisplayName = "--update-check")]
    [DataRow("--update-check-after", DisplayName = "--update-check-after")]
    public void BothCopiesOfTheUpdateCheckAreChecks(string mode)
    {
        string root = Path.Combine(Path.GetTempPath(), "PaperRoute-Test-0123abcd");
        string[] args = [mode, "--test-root", root, "--feed", Path.Combine(root, "feed"), "--record", Path.Combine(root, "r.json"), "--track", "preview"];
        Assert.IsTrue(ViewModels.Session.TrialOptions.TryParse(args, out ViewModels.Session.TrialOptions? options, out string? error), error);

        Assert.AreEqual(StartupMode.Check, DesktopStartupSteps.ModeOf(options), $"\"{mode}\" is a person's start, which gives a second copy exit code 0.");
    }

    // The no-window message (design 2.4 step 4, section 7): the system box on
    // Windows, the same words on standard error elsewhere. No box is opened
    // here: the Windows form is checked by what it is, the box method, and
    // the other form by what it writes.
    [TestMethod]
    public void TheNoWindowMessageTakesEachSystemsForm()
    {
        const string text = "PaperRoute could not find your home folder, so it cannot open your library.";
        var boxed = new List<string>();
        Action<string> box = boxed.Add;

        using var windowsError = new StringWriter();
        Action<string> windows = NoWindowMessages.For(windows: true, box, windowsError);
        Assert.AreSame(box, windows, "On Windows the message is the system box.");

        using var error = new StringWriter();
        NoWindowMessages.For(windows: false, box, error)(text);
        Assert.AreEqual(text + Environment.NewLine, error.ToString(), "Off Windows the message is the sentence on standard error, one line.");
        Assert.IsEmpty(boxed, "Off Windows no box is shown.");

        string chosen = NoWindowMessages.ForThisSystem().Method.Name;
        if (OperatingSystem.IsWindows())
        {
            Assert.AreEqual(nameof(NoWindowMessages.ShowBox), chosen, "This Windows system does not get the system box.");
        }
        else
        {
            Assert.AreNotEqual(nameof(NoWindowMessages.ShowBox), chosen, "This system, which is not Windows, gets the Windows box.");
        }
    }

    private static void NoMessage(string text) => Assert.Fail($"No no-window message was expected: {text}");

    // A single instance whose hold throws, as a lock that cannot be opened.
    private sealed class ThrowingSingleInstance(Exception error) : ISingleInstance
    {
        public IInstanceHold? TryHold(string dataRoot) => throw error;

        public bool AskToComeForward(string dataRoot, TimeSpan limit) => false;
    }
}
