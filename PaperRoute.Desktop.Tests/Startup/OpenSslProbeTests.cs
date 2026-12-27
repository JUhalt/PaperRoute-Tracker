using System.Text.RegularExpressions;
using ManuscriptPipeline;
using PaperRoute.Desktop.Startup;
using PaperRoute.Desktop.Tests.Platform;
using PaperRoute.Desktop.Tests.Release;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Startup;

// The OpenSSL probe of start-up's first step (issue #509): a pure function
// over a fake loader, the runtime's own names in its own order, the tie
// between those names and the runtime the SDK pin bundles, the message, and
// that nothing changes on Windows and macOS. What only a system without
// OpenSSL shows (the message in place of the runtime's abort) is shown by
// build.yml's job "New app where no OpenSSL is installed (Ubuntu 26.10)" and
// a guest check: no switch can make a start skip or fake the probe.
[TestClass]
public sealed class OpenSslProbeTests
{
    // The runtime the SDK pin bundles (global.json, SDK 10.0.405), which the
    // tests take as this build's; EveryBundledRuntimeHasItsListRead holds
    // the build to it.
    private const string Bundled = "10.0.16";

    // The runtime the pin bundled before it (SDK 10.0.404), the first that
    // tries OpenSSL 4, whose list is kept.
    private const string Previous = "10.0.15";

    // The runtime the pin bundled before that (SDK 10.0.403), which tries no
    // OpenSSL 4 (issue #509), whose list is kept.
    private const string Before = "10.0.14";

    private static readonly string[] s_all =
        ["libssl.so.3", "libssl.so.1.1", "libssl.so.1.0.2", "libssl.so.1.0.0", "libssl.so.10", "libssl.so.4"];

    // The loader answers yes only for the names given; the found name is the
    // first that loads, and nothing after it is tried.
    [TestMethod]
    [DataRow("libssl.so.3", "libssl.so.3", "libssl.so.3", DisplayName = "found at the first name")]
    [DataRow("libssl.so.3 libssl.so.1.1", "libssl.so.3", "libssl.so.3", DisplayName = "the first of two is taken")]
    [DataRow("libssl.so.4 libssl.so.3", "libssl.so.3", "libssl.so.3", DisplayName = "OpenSSL 3 is taken before OpenSSL 4")]
    [DataRow("libssl.so.4", "libssl.so.4", "libssl.so.3 libssl.so.1.1 libssl.so.1.0.2 libssl.so.1.0.0 libssl.so.10 libssl.so.4", DisplayName = "found at the last name: only OpenSSL 4, as on Ubuntu 26.10")]
    [DataRow("libssl.so.10 libssl.so.4", "libssl.so.10", "libssl.so.3 libssl.so.1.1 libssl.so.1.0.2 libssl.so.1.0.0 libssl.so.10", DisplayName = "found at the name before OpenSSL 4")]
    [DataRow("libssl.so.1.1 libssl.so.10", "libssl.so.1.1", "libssl.so.3 libssl.so.1.1", DisplayName = "found at a later name")]
    public void TheProbeStopsAtTheFirstNameThatLoads(string present, string found, string tried)
    {
        var loader = new FakeLoader(present);

        OpenSslAnswer answer = OpenSslProbe.Find(linux: true, Bundled, overrideValue: null, loader.Loads);

        Assert.AreEqual(OpenSslState.Found, answer.State);
        Assert.AreEqual(found, answer.Found);
        Assert.AreEqual(tried, string.Join(' ', answer.Tried), "The names are tried in the runtime's order, up to the first that loads.");
        Assert.AreEqual(tried, string.Join(' ', loader.Asked), "The loader is asked for exactly the names tried.");
        Assert.IsFalse(OpenSslProbe.Lacks(() => answer), "A library was found.");
    }

    // No name of the bundled runtime's list loads: no library at all, or only
    // names it never asks for (the bare name, FreeBSD's, a version after 4).
    [TestMethod]
    [DataRow("", DisplayName = "no library at all")]
    [DataRow("libssl.so libssl.so.30 libssl.so.12", DisplayName = "only names the runtime does not try on Linux")]
    [DataRow("libssl.so.5", DisplayName = "only a version the runtime does not know")]
    public void NoNameThatLoadsGivesNoneFound(string present)
    {
        var loader = new FakeLoader(present);

        OpenSslAnswer answer = OpenSslProbe.Find(linux: true, Bundled, overrideValue: null, loader.Loads);

        Assert.AreEqual(OpenSslState.NoneFound, answer.State);
        Assert.IsNull(answer.Found);
        Assert.AreEqual(string.Join(' ', s_all), string.Join(' ', answer.Tried), "Every name of the runtime was tried, in its order.");
        Assert.IsTrue(OpenSslProbe.Lacks(() => answer), "No library was found, so start-up must stop.");
    }

    // Issue #509 itself: where only OpenSSL 4 is installed, as on Ubuntu
    // 26.10, the runtime bundled before tried no name that loads, and the
    // bundled one finds libssl.so.4 last, so the start goes on.
    [TestMethod]
    public void OnlyOpenSsl4StopsTheOldRuntimeAndNotTheBundledOne()
    {
        OpenSslAnswer before = OpenSslProbe.Find(linux: true, Before, overrideValue: null, new FakeLoader("libssl.so.4").Loads);
        OpenSslAnswer now = OpenSslProbe.Find(linux: true, Bundled, overrideValue: null, new FakeLoader("libssl.so.4").Loads);

        Assert.AreEqual(OpenSslState.NoneFound, before.State, $"Runtime {Before} tries no libssl.so.4.");
        Assert.DoesNotContain("libssl.so.4", before.Tried);
        Assert.AreEqual(OpenSslState.Found, now.State, $"Runtime {Bundled} tries libssl.so.4 after every other name.");
        Assert.AreEqual("libssl.so.4", now.Found);
        Assert.AreEqual(string.Join(' ', s_all), string.Join(' ', now.Tried));
        Assert.IsFalse(OpenSslProbe.Lacks(() => now), "A system with only OpenSSL 4 was stopped on the bundled runtime.");
    }

    // The override is tried first, as "libssl.so." plus its value; when that
    // does not load, the runtime's own list follows (opensslshim.c, 69-100).
    [TestMethod]
    [DataRow("4", "libssl.so.4", OpenSslState.Found, "libssl.so.4", "libssl.so.4", DisplayName = "the override names a version that is there")]
    [DataRow("9", "libssl.so.3", OpenSslState.Found, "libssl.so.3", "libssl.so.9 libssl.so.3", DisplayName = "the override names a version that is not there")]
    [DataRow("9", "", OpenSslState.NoneFound, null, "libssl.so.9 libssl.so.3 libssl.so.1.1 libssl.so.1.0.2 libssl.so.1.0.0 libssl.so.10 libssl.so.4", DisplayName = "the override and every name are missing")]
    [DataRow("1.1", "libssl.so.3 libssl.so.1.1", OpenSslState.Found, "libssl.so.1.1", "libssl.so.1.1", DisplayName = "the override comes before the runtime's first choice")]
    public void TheOverrideIsTriedFirst(string overrideValue, string present, OpenSslState state, string? found, string tried)
    {
        var loader = new FakeLoader(present);

        OpenSslAnswer answer = OpenSslProbe.Find(linux: true, Bundled, overrideValue, loader.Loads);

        Assert.AreEqual(state, answer.State);
        Assert.AreEqual(found, answer.Found);
        Assert.AreEqual(tried, string.Join(' ', answer.Tried));
    }

    // The runtime reads the override only when it is at most 32 bytes long
    // (opensslshim.c, line 75).
    [TestMethod]
    public void AnOverrideLongerThanTheRuntimeReadsIsNotTried()
    {
        string longest = new('1', OpenSslProbe.LongestOverride);
        string tooLong = new('1', OpenSslProbe.LongestOverride + 1);

        Assert.AreEqual("libssl.so." + longest, OpenSslProbe.NamesTried(Bundled, longest)![0], "An override of 32 bytes is tried first.");
        Assert.AreEqual(string.Join(' ', s_all), string.Join(' ', OpenSslProbe.NamesTried(Bundled, tooLong)!), "An override of 33 bytes is not tried.");
        Assert.AreEqual("libssl.so.é", OpenSslProbe.NamesTried(Bundled, "é")![0]);
        Assert.AreEqual(string.Join(' ', s_all), string.Join(' ', OpenSslProbe.NamesTried(Bundled, new string('é', 17))!),
            "The limit counts bytes, as the runtime's strnlen does: 17 two-byte letters are 34 bytes.");
    }

    // Windows and macOS do not use OpenSSL: the probe asks nothing there.
    [TestMethod]
    public void OffLinuxNothingIsAsked()
    {
        var loader = new FakeLoader(throws: true);

        OpenSslAnswer answer = OpenSslProbe.Find(linux: false, Bundled, overrideValue: "3", loader.Loads);

        Assert.AreEqual(OpenSslState.NotLinux, answer.State);
        Assert.IsEmpty(answer.Tried);
        Assert.IsEmpty(loader.Asked, "The loader was asked on a system that is not Linux.");
        Assert.IsFalse(OpenSslProbe.Lacks(() => answer));
    }

    // A runtime whose list was not read is not probed: a stale list could
    // otherwise stop a start that would work.
    [TestMethod]
    public void ARuntimeWhoseListWasNotReadIsNotProbed()
    {
        var loader = new FakeLoader(throws: true);

        OpenSslAnswer answer = OpenSslProbe.Find(linux: true, "10.0.99", overrideValue: null, loader.Loads);

        Assert.AreEqual(OpenSslState.RuntimeNotRead, answer.State);
        Assert.IsEmpty(loader.Asked, "The loader was asked with a list read for another runtime.");
        Assert.IsFalse(OpenSslProbe.Lacks(() => answer), "An unread runtime must never stop a start.");
    }

    [TestMethod]
    public void AProbeThatFailsNeverStopsAStart()
    {
        var loader = new FakeLoader(throws: true);

        Assert.IsFalse(OpenSslProbe.Lacks(() => OpenSslProbe.Find(linux: true, Bundled, null, loader.Loads)),
            "A probe whose loader throws stopped the start.");
        Assert.HasCount(1, loader.Asked);
    }

    // The runtime's own names, in its own order, as read in opensslshim.c,
    // OpenLibraryOnce (v10.0.14: lines 100-129; v10.0.15: lines 100-135,
    // where "4" comes last, at line 134, after "10"; v10.0.16: the same file
    // as v10.0.15). A change here must come from reading that file again.
    [TestMethod]
    public void TheNamesAreTheRuntimesOwnInItsOrder()
    {
        CollectionAssert.AreEquivalent(new[] { Before, Previous, Bundled }, OpenSslProbe.VersionsTriedByRuntime.Keys.ToArray());
        Assert.AreEqual("3 1.1 1.0.2 1.0.0 10", string.Join(' ', OpenSslProbe.VersionsTriedByRuntime[Before]));
        Assert.AreEqual("3 1.1 1.0.2 1.0.0 10 4", string.Join(' ', OpenSslProbe.VersionsTriedByRuntime[Previous]));
        Assert.AreEqual("3 1.1 1.0.2 1.0.0 10 4", string.Join(' ', OpenSslProbe.VersionsTriedByRuntime[Bundled]));
        Assert.AreEqual(string.Join(' ', s_all), string.Join(' ', OpenSslProbe.NamesTried(Bundled, null)!));
        Assert.AreEqual("DOTNET_OPENSSL_VERSION_OVERRIDE", OpenSslProbe.OverrideVariable, "The variable opensslshim.c reads (line 73).");
    }

    // The tie between the list and the SDK pin: a self-contained publish
    // bundles the pinned SDK's runtime, which the build records. A pin that
    // moves to a runtime whose list was not read fails here until someone
    // has read that runtime's opensslshim.c and added its list. The tests'
    // own rows take Bundled as this build's runtime, so they are held to the
    // pin too.
    [TestMethod]
    public void EveryBundledRuntimeHasItsListRead()
    {
        string? bundled = OpenSslProbe.BundledRuntime();

        Assert.IsNotNull(bundled, $"The build recorded no {OpenSslProbe.BundledRuntimeKey} (PaperRoute.Desktop.csproj).");
        Assert.MatchesRegex(new Regex(@"^\d+\.\d+\.\d+$"), bundled, "The bundled runtime is not a plain major.minor.patch version.");
        Assert.IsTrue(OpenSslProbe.VersionsTriedByRuntime.ContainsKey(bundled),
            $"The SDK pin bundles runtime {bundled}, whose OpenSSL names were not read. Read " +
            $"src/native/libs/System.Security.Cryptography.Native/opensslshim.c at the tag v{bundled} of dotnet/runtime " +
            "(OpenLibraryOnce) and add its list to OpenSslProbe.VersionsTriedByRuntime, citing the lines.");
        Assert.AreEqual(Bundled, bundled,
            $"The SDK pin bundles runtime {bundled}, but these tests' rows were written for {Bundled}: bring their constant, " +
            "their expected lists and the message (StartupSequence.NoOpenSslMessage) into line with the new runtime's list.");
    }

    // Every library file the message names is one the bundled runtime tries,
    // and it names both current versions, OpenSSL 3 and OpenSSL 4, so that a
    // system that offers only OpenSSL 4 (Ubuntu 26.10) is not sent to
    // OpenSSL 3.
    [TestMethod]
    public void TheMessageNamesOnlyLibrariesTheBundledRuntimeTries()
    {
        string bundled = OpenSslProbe.BundledRuntime()!;
        IReadOnlyList<string> tried = OpenSslProbe.NamesTried(bundled, overrideValue: null)!;
        string[] named = [.. Regex.Matches(StartupSequence.NoOpenSslMessage, @"libssl\.so\.\d+(\.\d+)*").Select(match => match.Value)];

        Assert.IsNotEmpty(named, "The message names no library file.");
        foreach (string name in named)
        {
            Assert.Contains(name, tried, $"The message names {name}, which runtime {bundled} never tries.");
        }

        CollectionAssert.AreEqual(new[] { "libssl.so.3", "libssl.so.4" }, named, $"The message names OpenSSL 3 and OpenSSL 4, the versions runtime {bundled} takes, in its order.");
        StringAssert.Contains(StartupSequence.NoOpenSslMessage, "the OpenSSL 3 or OpenSSL 4 library (libssl.so.3 or libssl.so.4)");
        StringAssert.Contains(StartupSequence.NoOpenSslMessage, "libssl4 on Ubuntu 26.10", "Ubuntu 26.10 is pointed to the OpenSSL 4 it offers.");
    }

    // The words a person gets: what is missing, that PaperRoute cannot start
    // without it, and the package to install on the common systems, on one
    // line for a terminal.
    [TestMethod]
    public void TheNoOpenSslMessageHasItsWords()
    {
        var steps = new FakeStartupSteps { NoOpenSsl = true };
        StartupSequence.Run([], steps);

        Assert.AreEqual(
            "PaperRoute cannot start: this computer has no OpenSSL library that PaperRoute can use. " +
            "Install the OpenSSL 3 or OpenSSL 4 library (libssl.so.3 or libssl.so.4), then start PaperRoute again: " +
            "the package is libssl4 on Ubuntu 26.10, libssl3t64 on Ubuntu 24.04 and 26.04 and on Debian 13 and newer, " +
            "and openssl-libs on Fedora 43, 44 and 45.",
            steps.Message);
        Assert.DoesNotContain("without the OpenSSL 3", steps.Message!,
            "OpenSSL 3 is not what the runtime needs: it can use OpenSSL 4 and older versions too (OpenSslProbe.VersionsTriedByRuntime).");
        Assert.DoesNotContain("\n", steps.Message!, "The sentence is one line on standard error.");
        Assert.AreEqual("the system has no OpenSSL library it can use, so it stopped before its self-check ran.",
            PlatformCheck.MeaningOfExitCode(StartupSequence.NoOpenSslExitCode), "The platform check reads exit code 4.");
    }

    // On this system, the real probe and the real step. Windows and macOS:
    // nothing is asked and nothing stops. Linux (the CI runners, which have
    // OpenSSL 3): the probe for this process looks up this process's runtime
    // and, when that runtime's list was read, finds a library; the bundled
    // runtime's list finds one too; and the real step lets the start go on.
    [TestMethod]
    public void OnThisSystemTheRealStepChangesNothingWhereOpenSslIsUsable()
    {
        var steps = new DesktopStartupSteps(new FakeSingleInstance(), NoKeyStore, _ => { });

        Assert.IsFalse(steps.LacksOpenSsl(), "The real step stopped a start on a system whose runtime works.");
        OpenSslAnswer? here = steps.OpenSsl;
        Assert.IsNotNull(here, "The real step kept no answer: the probe for this process did not run.");
        Assert.AreEqual(OpenSslProbe.RunningRuntime(), here.RuntimeVersion, "The real step's probe looked up another runtime than this process's.");
        Console.WriteLine(OpenSslProbe.Describe(here, OpenSslProbe.BundledRuntime()));
        if (!OperatingSystem.IsLinux())
        {
            Assert.AreEqual(OpenSslState.NotLinux, here.State, "A system that is not Linux was probed.");
            Assert.IsEmpty(here.Tried);
            return;
        }

        string bundled = OpenSslProbe.BundledRuntime()!;
        OpenSslAnswer withTheBundledList = OpenSslProbe.Find(linux: true, bundled, overrideValue: null, OpenSslProbe.Loads);
        Console.WriteLine($"With runtime {bundled}'s list: {withTheBundledList.State} {withTheBundledList.Found}.");
        Assert.AreEqual(OpenSslState.Found, withTheBundledList.State, "The system's loader found no OpenSSL on a Linux system whose runtime works.");
        if (OpenSslProbe.VersionsTriedByRuntime.ContainsKey(here.RuntimeVersion))
        {
            Assert.AreEqual(OpenSslState.Found, here.State, "The probe for this process found no OpenSSL on a Linux system whose runtime works.");
        }
        else
        {
            Assert.AreEqual(OpenSslState.RuntimeNotRead, here.State);
            Console.WriteLine($"This runner runs runtime {here.RuntimeVersion}, whose list was not read, so its probe asked nothing. " +
                "The Linux job's step \"Show the OpenSSL probe of the published program\" shows the probe on the bundled runtime.");
        }
    }

    // The runtime the probe looks up is this process's, as major.minor.patch.
    [TestMethod]
    public void TheRunningRuntimeIsThisProcesssOwn()
    {
        Assert.AreEqual(Environment.Version.ToString(3), OpenSslProbe.RunningRuntime());
        Assert.AreEqual(OpenSslProbe.RunningRuntime(), OpenSslProbe.ForThisProcess().RuntimeVersion, "The probe for this process looked up another runtime.");
    }

    // The probe for this process reads the override this process has, on
    // every system: asked as on Linux with a read runtime, it tries
    // "libssl.so." plus the variable's value first. No system has a
    // libssl.so.99, so the runtime's own names follow it.
    [TestMethod]
    public void TheProbeForThisProcessReadsItsOverride()
    {
        string? before = Environment.GetEnvironmentVariable(OpenSslProbe.OverrideVariable);
        try
        {
            Environment.SetEnvironmentVariable(OpenSslProbe.OverrideVariable, "99");
            OpenSslAnswer withIt = OpenSslProbe.ForThisProcess(linux: true, Bundled);
            Environment.SetEnvironmentVariable(OpenSslProbe.OverrideVariable, null);
            OpenSslAnswer without = OpenSslProbe.ForThisProcess(linux: true, Bundled);

            Assert.AreEqual(Bundled, withIt.RuntimeVersion);
            Assert.AreEqual("libssl.so.99", withIt.Tried[0], $"The probe for this process did not read {OpenSslProbe.OverrideVariable}.");
            Assert.AreEqual("libssl.so.3", withIt.Tried[1], "The runtime's own names follow an override that does not load.");
            Assert.AreEqual("libssl.so.3", without.Tried[0], "With no override, the runtime's first choice is tried first.");
        }
        finally
        {
            Environment.SetEnvironmentVariable(OpenSslProbe.OverrideVariable, before);
        }
    }

    // The real steps ask the probe they were given, keep its answer, and
    // stop the start only when it found none.
    [TestMethod]
    [DataRow(OpenSslState.NoneFound, true, DisplayName = "the real step: no library stops the start")]
    [DataRow(OpenSslState.Found, false, DisplayName = "the real step: a library lets the start go on")]
    [DataRow(OpenSslState.RuntimeNotRead, false, DisplayName = "the real step: an unread runtime lets the start go on")]
    [DataRow(OpenSslState.NotLinux, false, DisplayName = "the real step: not Linux lets the start go on")]
    public void TheRealStepAsksTheProbeItIsGiven(OpenSslState state, bool lacks)
    {
        var answer = new OpenSslAnswer(state, Bundled, state == OpenSslState.Found ? "libssl.so.3" : null, []);
        var steps = new DesktopStartupSteps(new FakeSingleInstance(), NoKeyStore, _ => Assert.Fail("The step showed a message."), () => answer);

        Assert.AreEqual(lacks, steps.LacksOpenSsl());
        Assert.AreSame(answer, steps.OpenSsl, "The real step did not keep its probe's answer.");
    }

    [TestMethod]
    public void AProbeThatThrowsOnTheRealStepLeavesNoAnswer()
    {
        var steps = new DesktopStartupSteps(new FakeSingleInstance(), NoKeyStore, _ => { }, () => throw new DllNotFoundException("The probe fails."));

        Assert.IsFalse(steps.LacksOpenSsl(), "A probe that throws stopped the start.");
        Assert.IsNull(steps.OpenSsl);
        Assert.StartsWith(OpenSslProbe.LinePrefix + "no answer: ", OpenSslProbe.Describe(steps.OpenSsl, Bundled));
    }

    // Program.Main's steps (new DesktopStartupSteps(), ProgramSourceTests)
    // ask the probe for this process, not one given for a test.
    [TestMethod]
    public void ARealStartAsksTheProbeForThisProcess()
    {
        var steps = new DesktopStartupSteps();

        Assert.AreEqual((Func<OpenSslAnswer>)OpenSslProbe.ForThisProcess, steps.OpenSslQuestion,
            "The steps of a real start ask another OpenSSL probe than the one for this process.");
    }

    // Issue #509 on the real steps: with no library, the sequence stops at
    // step 0, the no-window message of Linux and macOS writes exactly the
    // sentence on standard error, and the start exits 4 with nothing held.
    // A restarted copy (build 6 L1: the old copy's arguments, then
    // "--restarted-by <id>") is a new process and passes step 0 again: were
    // the library gone by then, it too says so, rather than abort before it
    // waits for the hold.
    [TestMethod]
    [DataRow("--self-check", DisplayName = "the real steps with no OpenSSL: a self-check")]
    [DataRow("", DisplayName = "the real steps with no OpenSSL: a person's start")]
    [DataRow("--example --restarted-by 4242", DisplayName = "the real steps with no OpenSSL: a restarted copy")]
    public void NoOpenSslOnTheRealStepsWritesTheSentenceAndExitsFour(string commandLine)
    {
        using var error = new StringWriter();
        var instances = new FakeSingleInstance();
        var steps = new DesktopStartupSteps(instances, NoKeyStore,
            NoWindowMessages.For(windows: false, _ => Assert.Fail("The box is the Windows form."), error),
            () => new OpenSslAnswer(OpenSslState.NoneFound, Bundled, null, s_all));

        int exit = StartupSequence.Run(commandLine.Split(' ', StringSplitOptions.RemoveEmptyEntries), steps);

        Assert.AreEqual(StartupSequence.NoOpenSslExitCode, exit);
        Assert.AreEqual(StartupSequence.NoOpenSslMessage + Environment.NewLine, error.ToString());
        Assert.IsEmpty(instances.Calls, "Single instance was asked although start-up had stopped.");
    }

    // The self-check's first line, which the Linux job of build.yml reads
    // from the published program and judges with its own pattern.
    [TestMethod]
    public void TheSelfChecksLineSaysWhatTheProbeAnswered()
    {
        string found = OpenSslProbe.Describe(new OpenSslAnswer(OpenSslState.Found, Bundled, "libssl.so.3", ["libssl.so.3"]), Bundled);
        string notRead = OpenSslProbe.Describe(new OpenSslAnswer(OpenSslState.RuntimeNotRead, "10.0.99", null, []), Bundled);
        string otherRuntime = OpenSslProbe.Describe(new OpenSslAnswer(OpenSslState.Found, Before, "libssl.so.3", ["libssl.so.3"]), Bundled);

        Assert.AreEqual("OpenSSL probe: Found libssl.so.3 with runtime 10.0.16 (this build bundles 10.0.16); tried: libssl.so.3.", found);
        Assert.AreEqual("OpenSSL probe: RuntimeNotRead with runtime 10.0.99 (this build bundles 10.0.16); tried: nothing.", notRead);
        Assert.AreEqual("OpenSSL probe: NotLinux with runtime 10.0.16 (this build bundles a runtime it did not record); tried: nothing.",
            OpenSslProbe.Describe(new OpenSslAnswer(OpenSslState.NotLinux, Bundled, null, []), null));

        string workflow = ReleaseMatrix.ReadRepositoryFile(".github/workflows/build.yml");
        Match line = Regex.Match(workflow, @"^\s*\$pattern = '(?<pattern>\^OpenSSL probe: [^']+)'\s*$", RegexOptions.Multiline);
        Assert.IsTrue(line.Success, "build.yml's Linux job no longer judges the self-check's OpenSSL probe line.");
        var judge = new Regex(line.Groups["pattern"].Value, RegexOptions.IgnoreCase);
        Match judged = judge.Match(found);
        Assert.IsTrue(judged.Success, $"build.yml's pattern does not match the line of a probe that found a library: {found}");
        Assert.AreEqual(judged.Groups[2].Value, judged.Groups[3].Value);
        Assert.IsFalse(judge.IsMatch(notRead), "build.yml's pattern passes a probe that asked nothing.");
        Match other = judge.Match(otherRuntime);
        Assert.IsTrue(other.Success && other.Groups[2].Value != other.Groups[3].Value,
            "build.yml's step must see the running and the bundled runtime apart.");
    }

    // The job where only OpenSSL 4 is installed judges the same line with its
    // own pattern: start-up's probe must have found libssl.so.4 there, and
    // only that, on the runtime the build bundles.
    [TestMethod]
    public void TheOpenSsl4JobRequiresTheProbeToFindLibssl4()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(".github/workflows/build.yml");
        Match line = Regex.Match(workflow, @"^\s*probe_pattern='(?<pattern>\^OpenSSL probe: [^']+)'\s*$", RegexOptions.Multiline);
        Assert.IsTrue(line.Success, "build.yml's job where only OpenSSL 4 is installed no longer judges the self-check's OpenSSL probe line.");
        var judge = new Regex(line.Groups["pattern"].Value);

        string[] all = [.. s_all];
        Match judged = judge.Match(OpenSslProbe.Describe(new OpenSslAnswer(OpenSslState.Found, Bundled, "libssl.so.4", all), Bundled));
        Assert.IsTrue(judged.Success, "The pattern does not pass a probe that found libssl.so.4 after every other name.");
        Assert.AreEqual(Bundled, judged.Groups[1].Value);
        Assert.AreEqual(Bundled, judged.Groups[2].Value);
        Assert.IsFalse(judge.IsMatch(OpenSslProbe.Describe(new OpenSslAnswer(OpenSslState.Found, Bundled, "libssl.so.3", ["libssl.so.3"]), Bundled)),
            "The pattern passes a probe that found OpenSSL 3, which that container must not have.");
        Assert.IsFalse(judge.IsMatch(OpenSslProbe.Describe(new OpenSslAnswer(OpenSslState.RuntimeNotRead, Bundled, null, []), Bundled)),
            "The pattern passes a probe that asked nothing.");
    }

    // The job where no OpenSSL is installed requires exit code 4 and, on
    // standard error, exactly the sentence a person gets.
    [TestMethod]
    public void TheNoOpenSslJobExpectsTheSentenceAndExitCodeFour()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(".github/workflows/build.yml");
        Match message = Regex.Match(workflow, @"^\s*expected_message='(?<message>[^']*)'\s*$", RegexOptions.Multiline);
        Match code = Regex.Match(workflow, @"^\s*expected_code=(?<code>\d+)\s*$", RegexOptions.Multiline);

        StringAssert.Contains(workflow, "name: New app where no OpenSSL is installed (Ubuntu 26.10)", "build.yml has no job where no OpenSSL is installed.");
        Assert.IsTrue(message.Success && code.Success, "build.yml's job where no OpenSSL is installed no longer names the sentence and the exit code it requires.");
        Assert.AreEqual(StartupSequence.NoOpenSslMessage, message.Groups["message"].Value, "The job requires other words than a person gets.");
        Assert.AreEqual(StartupSequence.NoOpenSslExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture), code.Groups["code"].Value);
    }

    private static ISecretProtector NoKeyStore() => throw new InvalidOperationException("No key store is read.");

    private sealed class FakeLoader
    {
        private readonly HashSet<string> _present;
        private readonly bool _throws;
        private readonly List<string> _asked = [];

        public FakeLoader(string present)
        {
            _present = [.. present.Split(' ', StringSplitOptions.RemoveEmptyEntries)];
        }

        public FakeLoader(bool throws)
        {
            _present = [];
            _throws = throws;
        }

        public IReadOnlyList<string> Asked => _asked;

        public bool Loads(string name)
        {
            _asked.Add(name);
            return _throws ? throw new DllNotFoundException("The fake loader fails.") : _present.Contains(name);
        }
    }
}
