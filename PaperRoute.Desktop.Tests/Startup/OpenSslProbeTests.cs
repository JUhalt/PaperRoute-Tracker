using System.Text.RegularExpressions;
using PaperRoute.Desktop.Startup;
using PaperRoute.Desktop.Tests.Platform;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Startup;

// The OpenSSL probe of start-up's first step (issue #509): a pure function
// over a fake loader, the runtime's own names in its own order, the tie
// between those names and the runtime the SDK pin bundles, the message, and
// that nothing changes on Windows and macOS. What only a system without
// OpenSSL shows (the message in place of the runtime's abort) is a guest
// check: no switch can make a start skip or fake the probe.
[TestClass]
public sealed class OpenSslProbeTests
{
    private const string Read = "10.0.14";

    private static readonly string[] s_all =
        ["libssl.so.3", "libssl.so.1.1", "libssl.so.1.0.2", "libssl.so.1.0.0", "libssl.so.10"];

    // The loader answers yes only for the names given; the found name is the
    // first that loads, and nothing after it is tried.
    [TestMethod]
    [DataRow("libssl.so.3", "libssl.so.3", "libssl.so.3", DisplayName = "found at the first name")]
    [DataRow("libssl.so.3 libssl.so.1.1", "libssl.so.3", "libssl.so.3", DisplayName = "the first of two is taken")]
    [DataRow("libssl.so.10", "libssl.so.10", "libssl.so.3 libssl.so.1.1 libssl.so.1.0.2 libssl.so.1.0.0 libssl.so.10", DisplayName = "found at the last name")]
    [DataRow("libssl.so.1.1 libssl.so.10", "libssl.so.1.1", "libssl.so.3 libssl.so.1.1", DisplayName = "found at a later name")]
    public void TheProbeStopsAtTheFirstNameThatLoads(string present, string found, string tried)
    {
        var loader = new FakeLoader(present);

        OpenSslAnswer answer = OpenSslProbe.Find(linux: true, Read, overrideValue: null, loader.Loads);

        Assert.AreEqual(OpenSslState.Found, answer.State);
        Assert.AreEqual(found, answer.Found);
        Assert.AreEqual(tried, string.Join(' ', answer.Tried), "The names are tried in the runtime's order, up to the first that loads.");
        Assert.AreEqual(tried, string.Join(' ', loader.Asked), "The loader is asked for exactly the names tried.");
        Assert.IsFalse(OpenSslProbe.Lacks(() => answer), "A library was found.");
    }

    // libssl.so.4 is what Ubuntu 26.10 ships; runtime 10.0.14 never tries it.
    [TestMethod]
    [DataRow("", DisplayName = "no library at all")]
    [DataRow("libssl.so.4", DisplayName = "only OpenSSL 4, which 10.0.14 does not try")]
    [DataRow("libssl.so libssl.so.30 libssl.so.12", DisplayName = "only names the runtime does not try on Linux")]
    public void NoNameThatLoadsGivesNoneFound(string present)
    {
        var loader = new FakeLoader(present);

        OpenSslAnswer answer = OpenSslProbe.Find(linux: true, Read, overrideValue: null, loader.Loads);

        Assert.AreEqual(OpenSslState.NoneFound, answer.State);
        Assert.IsNull(answer.Found);
        Assert.AreEqual(string.Join(' ', s_all), string.Join(' ', answer.Tried), "Every name of the runtime was tried, in its order.");
        Assert.IsTrue(OpenSslProbe.Lacks(() => answer), "No library was found, so start-up must stop.");
    }

    // The override is tried first, as "libssl.so." plus its value; when that
    // does not load, the runtime's own list follows (opensslshim.c, 69-100).
    [TestMethod]
    [DataRow("4", "libssl.so.4", OpenSslState.Found, "libssl.so.4", "libssl.so.4", DisplayName = "the override names a version that is there")]
    [DataRow("9", "libssl.so.3", OpenSslState.Found, "libssl.so.3", "libssl.so.9 libssl.so.3", DisplayName = "the override names a version that is not there")]
    [DataRow("9", "", OpenSslState.NoneFound, null, "libssl.so.9 libssl.so.3 libssl.so.1.1 libssl.so.1.0.2 libssl.so.1.0.0 libssl.so.10", DisplayName = "the override and every name are missing")]
    [DataRow("1.1", "libssl.so.3 libssl.so.1.1", OpenSslState.Found, "libssl.so.1.1", "libssl.so.1.1", DisplayName = "the override comes before the runtime's first choice")]
    public void TheOverrideIsTriedFirst(string overrideValue, string present, OpenSslState state, string? found, string tried)
    {
        var loader = new FakeLoader(present);

        OpenSslAnswer answer = OpenSslProbe.Find(linux: true, Read, overrideValue, loader.Loads);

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

        Assert.AreEqual("libssl.so." + longest, OpenSslProbe.NamesTried(Read, longest)![0], "An override of 32 bytes is tried first.");
        Assert.AreEqual(string.Join(' ', s_all), string.Join(' ', OpenSslProbe.NamesTried(Read, tooLong)!), "An override of 33 bytes is not tried.");
        Assert.AreEqual("libssl.so.é", OpenSslProbe.NamesTried(Read, "é")![0]);
        Assert.AreEqual(string.Join(' ', s_all), string.Join(' ', OpenSslProbe.NamesTried(Read, new string('é', 17))!),
            "The limit counts bytes, as the runtime's strnlen does: 17 two-byte letters are 34 bytes.");
    }

    // Windows and macOS do not use OpenSSL: the probe asks nothing there.
    [TestMethod]
    public void OffLinuxNothingIsAsked()
    {
        var loader = new FakeLoader(throws: true);

        OpenSslAnswer answer = OpenSslProbe.Find(linux: false, Read, overrideValue: "3", loader.Loads);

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

        Assert.IsFalse(OpenSslProbe.Lacks(() => OpenSslProbe.Find(linux: true, Read, null, loader.Loads)),
            "A probe whose loader throws stopped the start.");
        Assert.HasCount(1, loader.Asked);
    }

    // The runtime's own names, in its own order, as read in opensslshim.c,
    // OpenLibraryOnce (v10.0.14: lines 100-129; v10.0.15: lines 100-135).
    // A change here must come from reading that file again.
    [TestMethod]
    public void TheNamesAreTheRuntimesOwnInItsOrder()
    {
        CollectionAssert.AreEquivalent(new[] { "10.0.14", "10.0.15" }, OpenSslProbe.VersionsTriedByRuntime.Keys.ToArray());
        Assert.AreEqual("3 1.1 1.0.2 1.0.0 10", string.Join(' ', OpenSslProbe.VersionsTriedByRuntime["10.0.14"]));
        Assert.AreEqual("3 1.1 1.0.2 1.0.0 10 4", string.Join(' ', OpenSslProbe.VersionsTriedByRuntime["10.0.15"]));
        Assert.AreEqual(string.Join(' ', s_all), string.Join(' ', OpenSslProbe.NamesTried(Read, null)!));
        Assert.AreEqual("DOTNET_OPENSSL_VERSION_OVERRIDE", OpenSslProbe.OverrideVariable, "The variable opensslshim.c reads (line 73).");
    }

    // The tie between the list and the SDK pin: a self-contained publish
    // bundles the pinned SDK's runtime, which the build records. A pin that
    // moves to a runtime whose list was not read fails here until someone
    // has read that runtime's opensslshim.c and added its list.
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
    }

    // The message names OpenSSL 3 because the bundled runtime tries it first.
    [TestMethod]
    public void TheMessageNamesTheRuntimesFirstChoice()
    {
        string bundled = OpenSslProbe.BundledRuntime()!;
        string first = OpenSslProbe.VersionsTriedByRuntime[bundled][0];

        StringAssert.Contains(StartupSequence.NoOpenSslMessage, $"the OpenSSL {first} library ({OpenSslProbe.FileName(first)})",
            $"Runtime {bundled} tries OpenSSL {first} first, and the message must name it.");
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
            "PaperRoute cannot start without the OpenSSL 3 library (libssl.so.3), and this computer has no OpenSSL library that PaperRoute can use. " +
            "Install it, then start PaperRoute again: the package is libssl3t64 on Ubuntu 24.04 to 26.10 and on Debian 13 and newer, " +
            "openssl3-libs on Fedora 45, and openssl-libs on Fedora 43 and 44.",
            steps.Message);
        Assert.DoesNotContain("\n", steps.Message!, "The sentence is one line on standard error.");
        Assert.AreEqual("the system has no OpenSSL library it can use, so it stopped before its self-check ran.",
            PlatformCheck.MeaningOfExitCode(StartupSequence.NoOpenSslExitCode), "The platform check reads exit code 4.");
    }

    // On this system, the real probe and the real step. Windows and macOS:
    // nothing is asked and nothing stops. Linux (the CI runners, which have
    // OpenSSL 3): the system's loader finds the bundled runtime's first
    // choice, and the real step lets the start go on.
    [TestMethod]
    public void OnThisSystemTheRealStepChangesNothingWhereOpenSslIsUsable()
    {
        var steps = new DesktopStartupSteps(new FakeSingleInstance(), () => throw new InvalidOperationException("No key store is read."), _ => { });

        Assert.IsFalse(steps.LacksOpenSsl(), "The real step stopped a start on a system whose runtime works.");
        OpenSslAnswer here = OpenSslProbe.ForThisProcess();
        if (!OperatingSystem.IsLinux())
        {
            Assert.AreEqual(OpenSslState.NotLinux, here.State, "A system that is not Linux was probed.");
            Assert.IsEmpty(here.Tried);
            return;
        }

        string bundled = OpenSslProbe.BundledRuntime()!;
        OpenSslAnswer withTheBundledList = OpenSslProbe.Find(linux: true, bundled, overrideValue: null, OpenSslProbe.Loads);
        Console.WriteLine($"OpenSSL probe on this Linux system: runtime {here.RuntimeVersion} answers {here.State} {here.Found}; " +
            $"with runtime {bundled}'s list: {withTheBundledList.State} {withTheBundledList.Found}.");
        Assert.AreEqual(OpenSslState.Found, withTheBundledList.State, "The system's loader found no OpenSSL on a Linux system whose runtime works.");
        Assert.AreNotEqual(OpenSslState.NoneFound, here.State);
    }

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
