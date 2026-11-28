using System.Diagnostics;
using System.Text;
using System.Text.Json;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Platform;
using PaperRoute.Desktop.Startup;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Startup;

// The real front of start-up in real processes (start-up design 5.1 and 5.2,
// build 6 I3; acceptance line 1 of #421, Velopack to single instance): each
// test starts the trial as "dotnet PaperRoute.Desktop.dll --start-check ..."
// from the Desktop project's own output folder, always on a new test root in
// the temporary folder or on the example, so no copy can open a person's
// library. A start check opens no window and no message box: the one action
// that would show the Windows box, no-home, is started only off Windows.
// Nothing here waits on a clock as proof: a copy is waited for by the line it
// writes once it holds its library, and by its exit, each with a generous
// limit, because the macOS runners are slow. They run on all four runners; a
// test about one system's form asserts on the others that their own form is
// the one chosen.
[TestClass]
public sealed class StartProcessTests
{
    private static readonly TimeSpan s_limit = TimeSpan.FromMinutes(2);

    private readonly List<StartedCopy> _copies = [];
    private readonly List<string> _folders = [];

    [TestCleanup]
    public void EndEveryCopyAndDeleteTheTestRoots()
    {
        foreach (StartedCopy copy in _copies)
        {
            copy.Dispose();
        }

        foreach (string folder in _folders.Where(Directory.Exists))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // What the second copy wrote is read from the whole test root, not only
    // the data root: in this build no step before the hold writes inside the
    // data root (the Unix lock and id files lie beside it), so a listing of
    // the data root alone would be empty before and after and could not
    // fail. The whole root also shows a record or a half-written ".part"
    // file the second copy left. Only the first copy's record and its part
    // file are left out, since the first copy writes them again once it is
    // asked to come forward. The data-root half gains its force when W1a
    // adds the storage step to the hold.
    [TestMethod]
    public void ASecondCopyStopsBeforeStorage_RealProcesses()
    {
        string testRoot = NewTestRoot();
        string firstRecord = Path.Combine(testRoot, "first.json");
        string secondRecord = Path.Combine(testRoot, "second.json");
        string[] firstCopysOwn = [firstRecord, firstRecord + ".part"];
        StartedCopy first = Start("--start-check", firstRecord, "--test-root", testRoot, "--action", "hold");
        first.WaitUntilHolding(s_limit);
        string[] before = [.. Listing(testRoot).Except(firstCopysOwn, StringComparer.Ordinal)];

        StartedCopy second = Start("--start-check", secondRecord, "--test-root", testRoot, "--action", "hold");
        second.WaitForExit(s_limit);

        Assert.AreEqual(3, second.ExitCode, "A second copy in a check mode exits 3 (design 2.4, step 6).\n" + second.Describe());
        Assert.IsFalse(second.Output.Contains(StartCheck.HoldingLine, StringComparison.Ordinal), "The second copy held the library.\n" + second.Describe());
        Assert.IsFalse(File.Exists(secondRecord), "The second copy wrote a record: it ran past step 6.");
        CollectionAssert.AreEqual(before, Listing(testRoot).Except(firstCopysOwn, StringComparer.Ordinal).ToArray(),
            "The second copy wrote inside the test root: it ran past step 6, or reached storage.");

        first.WaitForExit(s_limit);
        Assert.AreEqual(0, first.ExitCode, first.Describe());
        AssertEndedBy(firstRecord, StartCheck.CameForward, "The first copy was not asked to come forward by the second.");
    }

    // TD 35: the example's library and a plain start's are two libraries, so
    // they hold two data roots and never refuse each other.
    [TestMethod]
    public void TheDataRootOfTheExampleDiffersFromTheOwn()
    {
        string testRoot = NewTestRoot();
        string plainRecord = Path.Combine(testRoot, "plain.json");
        string exampleRecord = Path.Combine(testRoot, "example.json");
        StartedCopy plain = Start("--start-check", plainRecord, "--test-root", testRoot, "--action", "hold");
        StartedCopy example = Start("--example", "--start-check", exampleRecord, "--action", "hold");
        plain.WaitUntilHolding(s_limit);
        example.WaitUntilHolding(s_limit);

        string plainRoot = DataRootIn(plainRecord);
        string exampleRoot = DataRootIn(exampleRecord);
        Assert.AreNotEqual(plainRoot, exampleRoot, "The example and a plain start found one data root.");
        Assert.AreEqual(Path.GetFileName(testRoot), Path.GetFileName(Path.GetDirectoryName(plainRoot)), $"The plain start's root {plainRoot} is not in its test root.");
        Assert.AreEqual("current-data", Path.GetFileName(plainRoot));
        string exampleFolder = Path.GetFileName(Path.GetDirectoryName(exampleRoot))!;
        Assert.StartsWith("PaperRoute-Example-", exampleFolder, $"The example's root {exampleRoot} is not in its own session folder.");

        string exampleSession = Path.Combine(Path.GetTempPath(), exampleFolder);
        ComeForward(Path.Combine(testRoot, "current-data"));
        ComeForward(Path.Combine(exampleSession, "current-data"));
        plain.WaitForExit(s_limit);
        example.WaitForExit(s_limit);
        Assert.AreEqual(0, plain.ExitCode, plain.Describe());
        Assert.AreEqual(0, example.ExitCode, example.Describe());
        AssertEndedBy(plainRecord, StartCheck.CameForward, "The plain start was not asked to come forward on its own root.");
        AssertEndedBy(exampleRecord, StartCheck.CameForward, "The example was not asked to come forward on its own root.");
        Assert.IsFalse(Directory.Exists(exampleSession), "The example's session folder was left after its copy ended.");
    }

    // One lock for the two apps on Windows: PaperRoute 1.0.x's key, held here
    // by today's SingleInstanceService, refuses the new app's copy.
    [TestMethod]
    public void TheNewAppAndTheWindowsFormsAppShareOneLibraryLock()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.IsInstanceOfType<UnixSingleInstance>(SingleInstanceForms.ForThisSystem(),
                "Off Windows the lock-file form is chosen; 1.0.x runs on Windows only.");
            return;
        }

        string testRoot = NewTestRoot();
        string record = Path.Combine(testRoot, "new-app.json");
        using SingleInstanceService? windowsForms = SingleInstanceService.TryStart(SingleInstanceService.KeyFor(Path.Combine(testRoot, "current-data")));
        Assert.IsNotNull(windowsForms, "Nothing else should hold a new test root.");

        StartedCopy newApp = Start("--start-check", record, "--test-root", testRoot, "--action", "hold");
        newApp.WaitForExit(s_limit);

        Assert.AreEqual(3, newApp.ExitCode, "The new app opened a library that the Windows Forms app's lock holds.\n" + newApp.Describe());
        Assert.IsFalse(File.Exists(record), "The new app's copy ran past step 6.");
    }

    // The lock ends with its process, also when the process is killed.
    [TestMethod]
    public void AKilledHolderLeavesALibraryTheNextCopyCanTake()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.IsInstanceOfType<WindowsSingleInstance>(SingleInstanceForms.ForThisSystem(),
                "On Windows today's mutex is chosen, as 1.0.x's.");
            return;
        }

        string testRoot = NewTestRoot();
        StartedCopy killed = Start("--start-check", Path.Combine(testRoot, "killed.json"), "--test-root", testRoot, "--action", "hold");
        killed.WaitUntilHolding(s_limit);
        killed.Kill();

        string record = Path.Combine(testRoot, "next.json");
        StartedCopy next = Start("--start-check", record, "--test-root", testRoot, "--action", "hold");
        next.WaitUntilHolding(s_limit);
        ComeForward(Path.Combine(testRoot, "current-data"));
        next.WaitForExit(s_limit);

        Assert.AreEqual(0, next.ExitCode, next.Describe());
        AssertEndedBy(record, StartCheck.CameForward, "The next copy held the library but was not reached on it.");
    }

    // The no-window message off Windows (design 2.4 step 4, section 7): the
    // sentence on standard error and exit code 1, from a real process whose
    // data-root step fails. On Windows that process would open the system
    // box, so there the test asserts that the box is the form chosen.
    [TestMethod]
    public void NoHomeFolderWritesTheSentenceToStandardErrorAndExitsOne()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.AreEqual(nameof(NoWindowMessages.ShowBox), NoWindowMessages.ForThisSystem().Method.Name,
                "On Windows the no-window message is the system box.");
            return;
        }

        string testRoot = NewTestRoot();
        string record = Path.Combine(testRoot, "no-home.json");
        StartedCopy copy = Start("--start-check", record, "--test-root", testRoot, "--action", "no-home");
        copy.WaitForExit(s_limit);

        Assert.AreEqual(1, copy.ExitCode, "No home folder exits with code 1 (target map:377).\n" + copy.Describe());
        string[] errors = copy.Errors.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.IsNotEmpty(errors, "Nothing was written to standard error.\n" + copy.Describe());
        Assert.AreEqual(StartupSequence.NoHomeFolderMessage, errors[^1], "The sentence is not standard error's last line.\n" + copy.Describe());
        Assert.AreEqual(string.Empty, copy.Output, "The copy wrote to standard output.\n" + copy.Describe());
        Assert.IsFalse(File.Exists(record), "The copy ran past the data-root step.");
        Assert.IsFalse(File.Exists(Path.Combine(testRoot, "current-data.instance.lock")), "The copy took a hold.");
    }

    // A SIGTERM ends the start check's hold cleanly, with its record written
    // (design 2.4b). Windows sends programs no SIGTERM.
    [TestMethod]
    public void AHoldEndsOnSigterm()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.IsFalse(DesktopStartupSteps.StopsTheHoldOnSigterm, "On Windows the start check registers no SIGTERM.");
            return;
        }

        Assert.IsTrue(DesktopStartupSteps.StopsTheHoldOnSigterm, "Off Windows the start check stops its hold on a SIGTERM.");
        string testRoot = NewTestRoot();
        string record = Path.Combine(testRoot, "sigterm.json");
        StartedCopy copy = Start("--start-check", record, "--test-root", testRoot, "--action", "hold");
        copy.WaitUntilHolding(s_limit);

        using (Process kill = Process.Start(new ProcessStartInfo("kill", ["-TERM", copy.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)]) { UseShellExecute = false })
            ?? throw new InvalidOperationException("kill did not start."))
        {
            Assert.IsTrue(kill.WaitForExit(s_limit), "kill did not end.");
            Assert.AreEqual(0, kill.ExitCode, "kill could not signal the copy.");
        }

        copy.WaitForExit(s_limit);
        Assert.AreEqual(0, copy.ExitCode, copy.Describe());
        AssertEndedBy(record, StartCheck.Sigterm, "The copy's record does not say a SIGTERM ended its hold.");
    }

    private StartedCopy Start(params string[] arguments)
    {
        StartedCopy copy = StartedCopy.Start(arguments);
        _copies.Add(copy);
        return copy;
    }

    // A new test root, as TestRoot.RefusalFor accepts it.
    private string NewTestRoot()
    {
        string root = Path.Combine(Path.GetTempPath(), TestRoot.Prefix + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(root);
        _folders.Add(root);
        return root;
    }

    // As another copy asks: this process's own form of single instance, on
    // the same environment the copies were started with.
    private static void ComeForward(string dataRoot) =>
        Assert.IsTrue(SingleInstanceForms.ForThisSystem().AskToComeForward(dataRoot, TimeSpan.FromSeconds(30)),
            $"The copy that holds {dataRoot} could not be reached.");

    private static string[] Listing(string folder) => Directory.Exists(folder)
        ? [.. Directory.GetFileSystemEntries(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)]
        : [];

    private static string DataRootIn(string record)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(record));
        return document.RootElement.GetProperty("dataRoot").GetString() ?? string.Empty;
    }

    private static void AssertEndedBy(string record, string endedBy, string message)
    {
        Assert.IsTrue(File.Exists(record), $"{message} No record at {record}.");
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(record));
        Assert.AreEqual("ended", document.RootElement.GetProperty("state").GetString(), message);
        Assert.AreEqual(endedBy, document.RootElement.GetProperty("endedBy").GetString(), message);
    }

    // One copy of the trial, started with no window, its output read as it
    // comes.
    private sealed class StartedCopy : IDisposable
    {
        private readonly Process _process;
        private readonly StringBuilder _output = new();
        private readonly StringBuilder _errors = new();
        private readonly TaskCompletionSource _holding = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private StartedCopy(Process process) => _process = process;

        public int Id => _process.Id;

        public int ExitCode => _process.ExitCode;

        public string Output
        {
            get
            {
                lock (_output)
                {
                    return _output.ToString();
                }
            }
        }

        public string Errors
        {
            get
            {
                lock (_errors)
                {
                    return _errors.ToString();
                }
            }
        }

        public static StartedCopy Start(string[] arguments)
        {
            string desktop = SessionStartupProcessTests.DesktopAssemblyPath();
            var start = new ProcessStartInfo(SessionStartupProcessTests.DotnetHost())
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(desktop)!,
            };
            start.ArgumentList.Add(desktop);
            foreach (string argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            var process = new Process { StartInfo = start, EnableRaisingEvents = true };
            var copy = new StartedCopy(process);
            process.OutputDataReceived += (_, e) => copy.Received(e.Data, error: false);
            process.ErrorDataReceived += (_, e) => copy.Received(e.Data, error: true);
            process.Exited += (_, _) => copy._exited.TrySetResult();
            if (!process.Start())
            {
                throw new InvalidOperationException("The trial did not start.");
            }

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            return copy;
        }

        // Until the copy says it holds its library; a copy that exits first,
        // or says nothing within the limit, fails the test.
        public void WaitUntilHolding(TimeSpan limit)
        {
            Task first = Task.WhenAny(_holding.Task, _exited.Task, Task.Delay(limit)).GetAwaiter().GetResult();
            Assert.IsTrue(first == _holding.Task,
                (first == _exited.Task ? "The copy ended before it held its library.\n" : $"The copy did not hold its library within {limit.TotalSeconds} s.\n") +
                Describe());
        }

        public void WaitForExit(TimeSpan limit)
        {
            Assert.IsTrue(_process.WaitForExit(limit), $"The copy did not exit within {limit.TotalSeconds} s.\n{Describe()}");

            // The output read to its end.
            _process.WaitForExit();
        }

        public void Kill()
        {
            _process.Kill(entireProcessTree: true);
            WaitForExit(s_limit);
        }

        public string Describe() =>
            $"Arguments: {string.Join(' ', _process.StartInfo.ArgumentList.Skip(1))}\n" +
            $"Exit code: {(_process.HasExited ? _process.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture) : "(running)")}\n" +
            $"Output:\n{Output}\nErrors:\n{Errors}";

        public void Dispose()
        {
            try
            {
                if (!_process.HasExited)
                {
                    _process.Kill(entireProcessTree: true);
                    _process.WaitForExit();
                }
            }
            catch (InvalidOperationException)
            {
                // It never started.
            }

            _process.Dispose();
        }

        private void Received(string? line, bool error)
        {
            if (line is null)
            {
                return;
            }

            StringBuilder text = error ? _errors : _output;
            lock (text)
            {
                text.Append(line).Append('\n');
            }

            if (!error && line == StartCheck.HoldingLine)
            {
                _holding.TrySetResult();
            }
        }
    }
}
