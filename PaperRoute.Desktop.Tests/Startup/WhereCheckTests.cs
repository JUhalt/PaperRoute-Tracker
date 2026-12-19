using System.Diagnostics;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Platform;
using PaperRoute.Desktop.Startup;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Startup;

// "--where-check" (wave 3 groundwork; TrialOptions, WhereCheck): one line
// for each folder and file a plain start would use, through the functions
// the real start calls, and nothing created. In this process every root
// resolves inside a folder of the test's own (StorageEnvironment.RootOverride,
// as the storage guard sets it), so the check reads no real profile; off
// Windows a child process also runs it over an empty home folder.
[TestClass]
public sealed class WhereCheckTests
{
    private static readonly string[] s_unixLines =
    [
        "data folder", "library data folder", "managed library folder", "legacy data folder",
        "legacy managed library folder", "logs folder", "lock file", "id file", "socket",
    ];

    private static readonly string[] s_windowsLines =
    [
        "data folder", "library data folder", "managed library folder", "legacy data folder",
        "legacy managed library folder", "logs folder", "lock", "id file", "socket",
    ];

    [TestMethod]
    public void TheWhereCheckGoesAloneAndIsACheckMode()
    {
        Assert.IsTrue(TrialOptions.TryParse([TrialOptions.WhereCheckArgument], out TrialOptions? options, out string? error), error);
        Assert.IsTrue(options.WhereCheck);
        Assert.AreEqual(StartupMode.Check, DesktopStartupSteps.ModeOf(options), "A second copy in the where check exits 3, never 0.");

        foreach (string[] others in new[]
        {
            new[] { TrialOptions.WhereCheckArgument, TrialOptions.ExampleArgument },
            new[] { "--self-check", TrialOptions.WhereCheckArgument },
            new[] { TrialOptions.WhereCheckArgument, "--work-offline" },
        })
        {
            Assert.IsFalse(TrialOptions.TryParse(others, out _, out string? refusal), string.Join(" ", others));
            Assert.AreEqual("\"--where-check\" prints where a plain start keeps its files and starts nothing: give it alone.", refusal);
        }
    }

    // The sequence answers right after the options step: no platform, no
    // session, no root, no reports and no hold.
    [TestMethod]
    public void AnAnswerEndsTheStartBeforeAnyStorageStep()
    {
        var steps = new FakeStartupSteps { Mode = StartupMode.Check, Answer = 0 };
        Assert.AreEqual(0, StartupSequence.Run([TrialOptions.WhereCheckArgument], steps));
        CollectionAssert.AreEqual(new[] { "openssl", "options", "answer" }, steps.Calls.ToArray());
    }

    // The data folder and the managed library folder it prints are those a
    // person's start resolves (the steps' data-root step, and the managed
    // root DiskLibrarySession.OpenOwn is given), and an empty profile stays
    // empty: nothing is made, not even the data folder.
    [TestMethod]
    public void ThePrintedFoldersAreAPersonsStartsAndNothingIsMade()
    {
        string profile = Path.Combine(Path.GetTempPath(), "PaperRoute-Where-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(profile);
        string? guard = StorageEnvironment.RootOverride;
        int usesBefore = StorageEnvironment.DefaultRootUses;
        try
        {
            StorageEnvironment.RootOverride = profile;
            var check = new DesktopStartupSteps(SingleInstanceForms.ForThisSystem(), () => throw new AssertFailedException("No key is read."), _ => { });
            Assert.AreEqual(StartupMode.Check, check.ReadOptions([TrialOptions.WhereCheckArgument]));
            using var output = new StringWriter();
            Assert.AreEqual(0, WhereCheck.Run(check.FindDataRoot, output));
            string[] printed = output.ToString().Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);

            var person = new DesktopStartupSteps(SingleInstanceForms.ForThisSystem(), () => throw new AssertFailedException("No key is read."), _ => { });
            Assert.AreEqual(StartupMode.Person, person.ReadOptions([]));
            string dataRoot = person.FindDataRoot();
            string managed = StorageMigrationService.CurrentManagedLibraryRoot();

            CollectionAssert.AreEqual(OperatingSystem.IsWindows() ? s_windowsLines : s_unixLines, printed.Select(line => line[..line.IndexOf(": ", StringComparison.Ordinal)]).ToArray(),
                string.Join("\n", printed));
            Assert.StartsWith($"data folder: {dataRoot} (", printed[0]);
            Assert.StartsWith($"library data folder: {Path.Combine(dataRoot, "data")} (", printed[1]);
            Assert.StartsWith($"managed library folder: {managed} (", printed[2]);
            Assert.StartsWith($"logs folder: {StorageLocations.LogsFolder()} (", printed[5]);
            if (!OperatingSystem.IsWindows())
            {
                Assert.StartsWith($"lock file: {UnixSingleInstance.LockFileFor(dataRoot)} (", printed[6]);
                Assert.StartsWith($"id file: {UnixSingleInstance.IdFileFor(dataRoot)} (", printed[7]);
            }

            Assert.IsEmpty(Directory.EnumerateFileSystemEntries(profile).ToArray(), "The where check made something in the empty profile.");
        }
        finally
        {
            StorageEnvironment.RootOverride = guard;
            Directory.Delete(profile, recursive: true);
        }

        Assert.AreEqual(usesBefore, StorageEnvironment.DefaultRootUses, "A default storage root answered.");
    }

    // No home folder: one line, and exit code 1, as a plain start stops.
    [TestMethod]
    public void NoHomeFolderPrintsOneLineAndExitsOne()
    {
        using var output = new StringWriter();
        Assert.AreEqual(StartupSequence.NoHomeFolderExitCode,
            WhereCheck.Run(() => throw new InvalidOperationException("The user's LocalApplicationData folder could not be located."), output));
        Assert.AreEqual(WhereCheck.NoHomeLine + Environment.NewLine, output.ToString());
    }

    // The real program on Linux, in a child process whose home folder is
    // new and empty: exit 0, the data folder inside that home, and none of
    // the folders and files it names exists afterwards. On macOS the child
    // runs too, but the system gives .NET the user's Library and Documents
    // folders whatever HOME says (GitHub's Apple silicon runner printed
    // /Users/runner/Library/Application Support/PaperRoute with HOME moved),
    // so there the data folder must be the system's own, and the "makes
    // nothing" part is left to the in-process tests above. (On Windows the
    // system's folders do not follow an environment variable either, and a
    // child would read the real profile; the tests above cover Windows.)
    [TestMethod]
    public void TheProgramPrintsAndMakesNothingInAnEmptyHome()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        string home = Path.Combine(Path.GetTempPath(), "PaperRoute-WhereHome-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(home);
        try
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
            start.ArgumentList.Add(TrialOptions.WhereCheckArgument);
            start.Environment["HOME"] = home;
            foreach (string name in new[] { "XDG_DATA_HOME", "XDG_CONFIG_HOME", "XDG_DOCUMENTS_DIR", "XDG_RUNTIME_DIR", "PAPERROUTE_DEV_STORAGE" })
            {
                start.Environment.Remove(name);
            }

            using Process process = Process.Start(start) ?? throw new AssertFailedException("The program did not start.");
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> errors = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(TimeSpan.FromMinutes(2)))
            {
                process.Kill(entireProcessTree: true);
                Assert.Fail("The where check did not finish within 2 minutes.");
            }

            process.WaitForExit();
            string text = output.GetAwaiter().GetResult();
            string report = text + "\n" + errors.GetAwaiter().GetResult();
            Assert.AreEqual(0, process.ExitCode, report);
            string[] lines = text.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);
            string[] named = [.. lines.Where(line => s_unixLines.Any(what => line.StartsWith(what + ": ", StringComparison.Ordinal)))];
            Assert.HasCount(s_unixLines.Length, named, report);
            if (OperatingSystem.IsMacOS())
            {
                string system = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
                    "PaperRoute");
                Assert.StartsWith("data folder: " + system + " (", named[0], report);
                return;
            }

            Assert.StartsWith("data folder: " + home + Path.DirectorySeparatorChar, named[0], report);
            foreach (string line in named)
            {
                int from = line.IndexOf(": ", StringComparison.Ordinal) + 2;
                string path = line[from..line.IndexOf(" (", from, StringComparison.Ordinal)];
                if (path.StartsWith(home, StringComparison.Ordinal))
                {
                    Assert.IsFalse(Directory.Exists(path) || File.Exists(path), $"The where check made {path}.\n{report}");
                }
            }
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }
}
