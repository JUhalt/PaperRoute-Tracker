using System.Diagnostics;
using System.Text;
using System.Text.Json;
using PaperRoute.Desktop.Platform;
using PaperRoute.Desktop.Tests.Platform;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Startup;

// Starting PaperRoute again, in real processes (start-up design 2.3, 2.6 and
// 5.2; build 6, L1): the restart's hand-off of the hold, and the example as
// a second copy, through the real relauncher. A copy that relaunches must be
// started from its own program file (the apphost beside PaperRoute.Desktop.dll,
// RelaunchTarget's "process path"), never as "dotnet PaperRoute.Desktop.dll",
// which has no program of its own to start again; every copy gets a new test
// root or the example, so none can open a person's library.
//
// Waits are for a signal (a record written, a process ended) with limits that
// only bound a failure: the macOS Intel runner is about four times slower
// than the others (#451). A copy gets 90 s to start and hold its library;
// the design's 20 s for the replacement to hold is given 60 s here, after the
// first copy holds; the example's copy gets the start check's own limit
// (StartCheck.ExampleLimit) and 30 s more. Each test ends well inside the
// test runs' 5 minutes for a hung test (--blame-hang-timeout).
// The window test opens a real window only on a CI runner with a display
// (GITHUB_ACTIONS): never on a person's computer, and not on the plain Ubuntu
// run, which has no display; there it runs the self-check half instead.
[TestClass]
public sealed class RelaunchProcessTests
{
    private static readonly TimeSpan s_startLimit = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan s_exampleLimit = StartCheck.ExampleLimit + TimeSpan.FromSeconds(30);
    private static readonly TimeSpan s_handOverLimit = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan s_poll = TimeSpan.FromMilliseconds(50);

    private readonly List<StartedProgram> _started = [];
    private readonly List<(int Id, DateTime StartTime)> _replacements = [];
    private readonly List<string> _folders = [];

    public TestContext TestContext { get; set; } = null!;

    [TestCleanup]
    public void EndEveryCopyAndDeleteTheTestRoots()
    {
        foreach (StartedProgram program in _started)
        {
            program.Dispose();
        }

        foreach ((int id, DateTime startTime) in _replacements)
        {
            try
            {
                // Only the replacement itself: an id the system gave again to
                // another process since has another start time.
                using Process replacement = Process.GetProcessById(id);
                if (replacement.StartTime != startTime)
                {
                    continue;
                }

                replacement.Kill(entireProcessTree: true);
                replacement.WaitForExit(30_000);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // It has ended.
            }
        }

        foreach (string folder in _folders.Where(Directory.Exists))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // The restart hand-off, two real processes: copy A takes the hold, starts
    // its replacement B through the relauncher with its own arguments and
    // "--restarted-by", and ends; B waits for the hold and takes it. From the
    // moment A holds until B holds, this test tries to take the library every
    // 50 ms, as a third copy would, and must never get it.
    [TestMethod]
    public void ARealRestartHandsTheHoldOver()
    {
        string root = NewTestRoot();
        string dataRoot = Path.Combine(root, "current-data");
        string record = Path.Combine(root, "restart.json");
        string replacementRecord = StartCheck.ReplacementRecordFor(record);
        StartedProgram first = StartProgram("--start-check", record, "--test-root", root, "--action", "restart");
        Assert.IsTrue(WaitUntil(() => File.Exists(record), s_startLimit), "Copy A never held its library.\n" + first.Describe());

        ISingleInstance third = SingleInstanceForms.ForThisSystem();
        int tries = 0;
        int taken = 0;
        var clock = Stopwatch.StartNew();
        while (State(replacementRecord) != "holding" && clock.Elapsed < s_handOverLimit)
        {
            using (IInstanceHold? stolen = third.TryHold(dataRoot))
            {
                tries++;
                if (stolen is not null)
                {
                    taken++;
                }
            }

            Thread.Sleep(s_poll);
        }

        Assert.AreEqual(0, taken, $"A third copy took the library {taken} time(s) in {tries} tries during the hand-off.\n" + first.Describe());
        Assert.AreEqual("holding", State(replacementRecord), "The replacement never held the library.\n" + first.Describe());
        Assert.IsGreaterThan(0, tries, "The test never tried to take the library.");
        Assert.IsTrue(first.WaitForExit(s_startLimit), "Copy A did not end.\n" + first.Describe());
        Assert.AreEqual(0, first.ExitCode, first.Describe());

        using (JsonDocument a = Read(record))
        {
            Assert.AreEqual(StartCheck.HandedOver, a.RootElement.GetProperty("state").GetString(), first.Describe());
            Assert.AreEqual(RelaunchTarget.FromProcessPath, a.RootElement.GetProperty("startedFrom").GetString());
            Assert.AreEqual(Path.GetFileName(ProgramPath()), a.RootElement.GetProperty("program").GetString());
        }

        using (JsonDocument b = Read(replacementRecord))
        {
            Assert.AreEqual("restart", b.RootElement.GetProperty("action").GetString());
            Assert.AreEqual(first.Id, b.RootElement.GetProperty("restartedBy").GetInt32(), "The replacement does not name the copy it replaced.");
            Remember(b.RootElement.GetProperty("processId").GetInt32());
            Assert.AreEqual(RelaunchTarget.FromProcessPath, b.RootElement.GetProperty("startedFrom").GetString(), "The replacement does not say what it runs from.");
            Assert.AreEqual(Path.GetFileName(ProgramPath()), b.RootElement.GetProperty("program").GetString(), "The replacement does not name its program.");
        }

        Assert.IsTrue(third.AskToComeForward(dataRoot, TimeSpan.FromSeconds(30)), "The replacement could not be reached on its library.");
        Assert.IsTrue(WaitUntil(() => State(replacementRecord) == StartCheck.Ended, s_startLimit), "The replacement did not end when asked to come forward.");
        using (JsonDocument ended = Read(replacementRecord))
        {
            Assert.AreEqual(StartCheck.CameForward, ended.RootElement.GetProperty("endedBy").GetString());
        }
    }

    // A replacement that cannot be started ends the hand-off and says so: in
    // this process, through a relauncher that refuses, nothing shuts down and
    // the hand-off is over, with the design's sentence; and in a real copy
    // started as "dotnet PaperRoute.Desktop.dll", which has no program of its
    // own to start again, the record carries the sentence and the reason. W2
    // first shows the sentence in the window.
    [TestMethod]
    public void AFailedReplacementStartEndsTheHandOverAndSaysSo()
    {
        var refusing = new FakeRelauncher { Refuse = "The program file could not be found." };
        var handOver = new HandOver(refusing);
        bool shutDown = false;

        HandOverOutcome outcome = handOver.Restart(["--example"], () => shutDown = true);

        Assert.IsFalse(outcome.HandedOver);
        Assert.IsFalse(shutDown, "The copy closed although no replacement was started.");
        Assert.IsFalse(handOver.IsHandingOver, "The hand-off did not end, so library work would stay refused.");
        Assert.AreEqual("PaperRoute could not restart. Close it and start it again to open the restored library.", outcome.Notice);
        Assert.AreEqual(HandOver.CouldNotRestartText, outcome.Notice);
        Assert.AreEqual("The program file could not be found.", outcome.WhyNot);
        Assert.AreEqual("replacement", refusing.Calls.Single().Call);

        // A replacement that starts but never says it waits: the same.
        var silent = new HandOver(new FakeRelauncher(), new NeverWaitingReplacement(), Path.Combine(Path.GetTempPath(), "silent data root"));
        HandOverOutcome quiet = silent.Restart(["--example"], () => shutDown = true);
        Assert.IsFalse(quiet.HandedOver);
        Assert.IsFalse(shutDown, "The copy closed although its replacement never said it waits.");
        Assert.IsFalse(silent.IsHandingOver);
        Assert.AreEqual(HandOver.CouldNotRestartText, quiet.Notice);
        StringAssert.Contains(quiet.WhyNot, "did not say that it waits");

        string root = NewTestRoot();
        string record = Path.Combine(root, "restart.json");
        SessionStartupProcessTests.SelfCheckRun run = SessionStartupProcessTests.RunTrial("--start-check", record, "--test-root", root, "--action", "restart");
        Assert.AreEqual(1, run.ExitCode, "A start check whose replacement could not start did not exit 1.\n" + run.Describe());
        Assert.IsFalse(File.Exists(StartCheck.ReplacementRecordFor(record)), "A replacement ran.");
        using JsonDocument document = Read(record);
        Assert.AreEqual(StartCheck.RestartFailed, document.RootElement.GetProperty("state").GetString(), run.Describe());
        Assert.AreEqual(HandOver.CouldNotRestartText, document.RootElement.GetProperty("notice").GetString());
        StringAssert.Contains(document.RootElement.GetProperty("whyNot").GetString(), "dotnet host");
    }

    // The example as a second copy through the real relauncher: a start
    // check on a test root opens it with "--self-check" from its own program
    // file, and the example's self-check passes.
    [TestMethod]
    public void TheRealRelauncherStartsAnExampleThatPassesItsSelfCheck()
    {
        (int exitCode, JsonDocument record, string describe) = RunExampleAction("example");
        using (record)
        {
            Assert.AreEqual(0, exitCode, describe);
            JsonElement root = record.RootElement;
            Assert.IsTrue(root.GetProperty("started").GetBoolean(), describe);
            Assert.AreEqual(0, root.GetProperty("exitCode").GetInt32(), "The example's self-check did not pass.\n" + describe);
            Assert.AreEqual(RelaunchTarget.FromProcessPath, root.GetProperty("startedFrom").GetString());
            Assert.AreEqual(Path.GetFileName(ProgramPath()), root.GetProperty("program").GetString());
            Assert.AreEqual("--example --work-offline --services-off=openalex --self-check", root.GetProperty("arguments").GetString(),
                "The example was not started with \"--example\", this copy's Online services choices and the self-check.");
        }
    }

    // M2: the example is seeded with the Online services choices it was
    // started with, which its settings.json then holds; the self-check reads
    // them back from the session it loaded from that file.
    [TestMethod]
    public void TheExampleKeepsTheOnlineChoicesItWasStartedWith()
    {
        SessionStartupProcessTests.SelfCheckRun run = SessionStartupProcessTests.RunTrial(
            "--example", "--work-offline", "--services-off=openalex", "--self-check");

        Assert.AreEqual(0, run.ExitCode, run.Describe());
        string[] online = [.. run.Lines.Where(line => line.StartsWith(TrialStartup.OnlineServicesLine, StringComparison.Ordinal))];
        Assert.HasCount(1, online, run.Describe());
        Assert.AreEqual(TrialStartup.OnlineServicesLine + "work offline true; turned off openalex", online[0],
            "The example's settings are not offline with OpenAlex turned off.\n" + run.Describe());

        SessionStartupProcessTests.SelfCheckRun plain = SessionStartupProcessTests.RunTrial("--example", "--self-check");
        Assert.AreEqual(0, plain.ExitCode, plain.Describe());
        Assert.Contains(TrialStartup.OnlineServicesLine + "work offline false; turned off none", plain.Lines, "An example started with no choices is not seeded with the defaults.\n" + plain.Describe());
    }

    // The example's real window (M5): a start check opens the example with
    // "--window-check" through the relauncher; that copy shows the window,
    // writes its title at first render, waits 3 s and closes through the
    // normal close path; both copies end, and the example's folder is gone.
    // Where no window may open (no display, or not a CI runner), the
    // self-check half runs instead, and the test says which ran.
    [TestMethod]
    public void TheExampleOpensInARealWindow()
    {
        bool display = !OperatingSystem.IsLinux() ||
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")) ||
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));
        bool runner = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";
        if (!display || !runner)
        {
            if (!display)
            {
                Assert.IsTrue(OperatingSystem.IsLinux(), "Only Linux runs with no display here.");
            }

            TestContext.WriteLine(!display
                ? "No display (DISPLAY and WAYLAND_DISPLAY are unset): the self-check half runs; A1's step under xvfb-run shows the window."
                : "Not a CI runner: no real window opens on a person's computer; the self-check half runs.");
            (int halfExit, JsonDocument halfRecord, string halfDescribe) = RunExampleAction("example");
            using (halfRecord)
            {
                Assert.AreEqual(0, halfExit, halfDescribe);
                Assert.AreEqual(0, halfRecord.RootElement.GetProperty("exitCode").GetInt32(), halfDescribe);
            }

            return;
        }

        TestContext.WriteLine("A display and a CI runner: the example opens in a real window.");
        (int exitCode, JsonDocument record, string describe) = RunExampleAction("example-window", out string windowRecord);
        using (record)
        {
            Assert.AreEqual(0, exitCode, describe);
            Assert.AreEqual(0, record.RootElement.GetProperty("exitCode").GetInt32(), "The window's copy did not exit 0.\n" + describe);
            Assert.IsFalse(record.RootElement.GetProperty("stoppedAfterLimit").GetBoolean(), describe);
            Assert.AreEqual(RelaunchTarget.FromProcessPath, record.RootElement.GetProperty("startedFrom").GetString());
        }

        using JsonDocument window = Read(windowRecord);
        JsonElement seen = window.RootElement;
        Assert.IsTrue(seen.GetProperty("firstRender").GetBoolean(), "The window never drew the example.\n" + describe);
        Assert.AreEqual(JsonValueKind.Null, seen.GetProperty("error").ValueKind, seen.GetProperty("error").ToString());
        Assert.AreEqual(ShellViewModel.ExampleWindowTitle, seen.GetProperty("title").GetString(), "The window is not titled for the example.");
        Assert.AreEqual(RelaunchTarget.FromProcessPath, seen.GetProperty("startedFrom").GetString());
        Assert.AreEqual(ManuscriptPipeline.Services.ExampleLibraryService.Create(DateTime.Today).Manuscripts.Count, seen.GetProperty("manuscripts").GetInt32());
        string folder = seen.GetProperty("sessionFolder").GetString() ?? string.Empty;
        Assert.StartsWith("PaperRoute-Example-", folder);
        Assert.IsFalse(Directory.Exists(Path.Combine(Path.GetTempPath(), folder)), "The example's folder was left after its window closed.");
    }

    // A start check on a new test root runs the example action given, with
    // this test's Online services choices, and returns its exit code, its
    // record and a description for messages.
    private (int ExitCode, JsonDocument Record, string Describe) RunExampleAction(string action) => RunExampleAction(action, out _);

    private (int ExitCode, JsonDocument Record, string Describe) RunExampleAction(string action, out string windowRecord)
    {
        string root = NewTestRoot();
        string record = Path.Combine(root, action + ".json");
        windowRecord = StartCheck.WindowRecordFor(record);
        StartedProgram check = StartProgram("--start-check", record, "--test-root", root, "--action", action, "--work-offline", "--services-off=openalex");
        Assert.IsTrue(check.WaitForExit(s_exampleLimit), "The start check did not end.\n" + check.Describe());
        Assert.IsTrue(File.Exists(record), "The start check wrote no record.\n" + check.Describe());
        return (check.ExitCode, Read(record), check.Describe());
    }

    // The trial's own program file, beside PaperRoute.Desktop.dll: the
    // apphost the build makes (PaperRoute.Desktop.exe on Windows).
    private static string ProgramPath()
    {
        string dll = SessionStartupProcessTests.DesktopAssemblyPath();
        string program = OperatingSystem.IsWindows() ? Path.ChangeExtension(dll, ".exe") : Path.ChangeExtension(dll, null);
        Assert.IsTrue(File.Exists(program), $"The trial's program file was not built at {program}.");
        return program;
    }

    private StartedProgram StartProgram(params string[] arguments)
    {
        StartedProgram program = StartedProgram.Start(ProgramPath(), arguments);
        _started.Add(program);
        return program;
    }

    // The replacement, for the clean-up to end it should the test fail
    // before it has ended.
    private void Remember(int id)
    {
        try
        {
            using Process replacement = Process.GetProcessById(id);
            _replacements.Add((id, replacement.StartTime));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // It has ended already.
        }
    }

    private string NewTestRoot()
    {
        string root = Path.Combine(Path.GetTempPath(), TestRoot.Prefix + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(root);
        _folders.Add(root);
        return root;
    }

    private static bool WaitUntil(Func<bool> condition, TimeSpan limit)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            if (clock.Elapsed >= limit)
            {
                return false;
            }

            Thread.Sleep(s_poll);
        }

        return true;
    }

    // The record's state, or null while it is missing or being moved in.
    private static string? State(string record)
    {
        try
        {
            using JsonDocument document = Read(record);
            return document.RootElement.GetProperty("state").GetString();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static JsonDocument Read(string record) => JsonDocument.Parse(File.ReadAllText(record));

    // A single instance whose replacement never says it waits.
    private sealed class NeverWaitingReplacement : ISingleInstance
    {
        public IInstanceHold? TryHold(string dataRoot) => null;

        public bool AskToComeForward(string dataRoot, TimeSpan limit) => false;

        public IReplacementWatch WatchForReplacement(string dataRoot, int processId) => new Unanswered();

        private sealed class Unanswered : IReplacementWatch
        {
            public bool Wait(TimeSpan limit) => false;

            public void Dispose()
            {
            }
        }
    }

    // One copy started from the program file, its output read as it comes.
    // Its exit is waited for with a limit only: a replacement it started may
    // still hold its output open, so no wait here waits for the end of it.
    private sealed class StartedProgram : IDisposable
    {
        private readonly Process _process;
        private readonly StringBuilder _output = new();

        private StartedProgram(Process process) => _process = process;

        public int Id => _process.Id;

        public int ExitCode => _process.ExitCode;

        public static StartedProgram Start(string program, string[] arguments)
        {
            var start = new ProcessStartInfo(program)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(program)!,
            };
            foreach (string argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            // The program file finds the runtime the tests run on.
            string? root = Environment.GetEnvironmentVariable("DOTNET_ROOT");
            string host = SessionStartupProcessTests.DotnetHost();
            if (string.IsNullOrEmpty(root) && Path.IsPathFullyQualified(host))
            {
                start.Environment["DOTNET_ROOT"] = Path.GetDirectoryName(host);
            }

            var process = new Process { StartInfo = start };
            var started = new StartedProgram(process);
            process.OutputDataReceived += (_, e) => started.Received(e.Data);
            process.ErrorDataReceived += (_, e) => started.Received(e.Data is null ? null : "error: " + e.Data);
            if (!process.Start())
            {
                throw new InvalidOperationException("The trial did not start.");
            }

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            return started;
        }

        public bool WaitForExit(TimeSpan limit) => _process.WaitForExit(limit);

        public string Describe()
        {
            string output;
            lock (_output)
            {
                output = _output.ToString();
            }

            return $"Arguments: {string.Join(' ', _process.StartInfo.ArgumentList)}\n" +
                $"Exit code: {(_process.HasExited ? _process.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture) : "(running)")}\n" +
                $"Output and errors:\n{output}";
        }

        public void Dispose()
        {
            try
            {
                if (!_process.HasExited)
                {
                    _process.Kill(entireProcessTree: true);
                    _process.WaitForExit(30_000);
                }
            }
            catch (InvalidOperationException)
            {
                // It never started.
            }

            _process.Dispose();
        }

        private void Received(string? line)
        {
            if (line is null)
            {
                return;
            }

            lock (_output)
            {
                _output.Append(line).Append('\n');
            }
        }
    }
}
