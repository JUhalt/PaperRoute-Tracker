using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Release;

// The row-test script, .github/scripts/Invoke-RowTests.ps1 (release design
// 2.6, build 22 / RT1): the one way a row's tests are run, with CI's
// settings, so that the release workflow (from RW2 on) tests each row as CI
// does. Its dry run prints the dotnet test line it would run, and the first
// test compares that line, job by job, with the line each job's step ran
// before the script held it (master 3acfd43, quoted below), and for the
// macOS rows with the lines of the macOS job's own two steps, read from
// build.yml as it is. Two more run the script itself against a stand-in for
// dotnet, on canned results files. Those three run PowerShell 7 (pwsh, on
// every runner) in a temporary folder of their own; the fourth reads
// build.yml's text. None starts dotnet test or reaches the network. Where a
// check could pass by reading nothing, it is run once more on a doctored
// copy and must then report the fault (its teeth).
[TestClass]
public sealed class RowTestScriptTests
{
    public const string ScriptPath = ".github/scripts/Invoke-RowTests.ps1";

    private const string CoreProject = "PaperRoute.Core.Tests/PaperRoute.Core.Tests.vbproj";
    private const string DesktopProject = "PaperRoute.Desktop.Tests/PaperRoute.Desktop.Tests.csproj";

    // The stand-ins for GITHUB_WORKSPACE and for the macOS job's results
    // folder (Join-Path $env:OUT 'tests') in the dry runs.
    private const string Workspace = "/ci/workspace";
    private const string MacResults = "/ci/out/tests";

    // Today's lines: each job's dotnet test call and its env block, as
    // build.yml had them before this pull request, word for word.
    private const string WindowsCoreLine = """
        dotnet test PaperRoute.Core.Tests/PaperRoute.Core.Tests.vbproj --configuration Release --no-build `
            --logger 'trx;LogFileName=PaperRoute.Core.Tests.trx' --results-directory "$env:GITHUB_WORKSPACE/TestResults"
        """;

    private const string WindowsTrialLine = """
        dotnet test PaperRoute.Desktop.Tests/PaperRoute.Desktop.Tests.csproj --configuration Release --no-build `
            --filter 'TestCategory!=Manual' `
            --logger 'trx;LogFileName=PaperRoute.Desktop.Tests.trx' --results-directory "$env:GITHUB_WORKSPACE/TestResults"
        """;

    private const string LinuxTrialLine = """
        dotnet test PaperRoute.Desktop.Tests/PaperRoute.Desktop.Tests.csproj --configuration Release --no-build --blame-hang-timeout 5m --blame-hang-dump-type mini `
            --filter 'TestCategory!=Manual' `
            --logger 'trx;LogFileName=PaperRoute.Desktop.Tests.trx' --results-directory "$env:GITHUB_WORKSPACE/TestResults"
        """;

    private const string LinuxCoreLine = """
        dotnet test PaperRoute.Core.Tests/PaperRoute.Core.Tests.vbproj --configuration Release --no-build --blame-hang-timeout 5m --blame-hang-dump-type mini `
            --logger 'trx;LogFileName=PaperRoute.Core.Tests.trx' --results-directory "$env:GITHUB_WORKSPACE/TestResults"
        """;

    private const string TodaysPictures = Pictures.DirectoryVariable + ": ${{ github.workspace }}/TestResults/pictures";
    private const string Tz = "TZ: Etc/UTC";
    private const string Lang = "LANG: en_US.UTF-8";

    private const string Workflow = ".github/workflows/build.yml";

    // The macOS job, whose two test steps keep their own report-only form.
    // They are still in build.yml, so their lines are read from there, never
    // copied here: an edit to one of them must show in the first test.
    private const string MacJob = "trial-macos";
    private const string MacCoreStep = "Run core tests";
    private const string MacTrialStep = "Run trial tests";

    private static readonly Lazy<RowCase[]> s_cases = new(() => MakeCases(ReleaseMatrix.ReadRepositoryFile(Workflow)));

    private static readonly TimeSpan s_pwshLimit = TimeSpan.FromMinutes(3);

    private readonly List<string> _made = [];

    public TestContext TestContext { get; set; } = null!;

    [TestCleanup]
    public void RemoveTestRoots()
    {
        foreach (string root in _made)
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
                // A file still held open; the temporary folder is cleared in time.
            }
        }
    }

    // Fails when Invoke-RowTests.ps1 drops the Manual filter, or on Linux
    // and macOS TZ, LANG or the hang timeout, or the pictures folder, or
    // moves or renames the results file: its dry run, job by job, must print
    // the line that job ran before, and for the macOS rows the line the
    // macOS job's step runs today. Teeth: a copy of the script without each
    // setting must change exactly the jobs that setting belongs to, and an
    // edit to a macOS step exactly that step's rows.
    [TestMethod]
    public void TheRowTestScriptKeepsCISettings()
    {
        string script = ReleaseMatrix.ReadRepositoryFile(ScriptPath);
        (string Name, string Line, string Instead, string[] Jobs)[] doctorings =
        [
            ("the Manual filter", "if ($desktop) { $arguments += @('--filter', 'TestCategory!=Manual') }", "",
                ["trial-windows", "trial-linux", "macos-arm64-trial", "macos-x64-trial"]),
            ("the hang timeout", "if ($unix) { $arguments += @('--blame-hang-timeout', '5m', '--blame-hang-dump-type', 'mini') }", "", UnixJobs()),
            ("TZ", "    $environment['TZ'] = 'Etc/UTC'", "", UnixJobs()),
            ("LANG", "    $environment['LANG'] = 'en_US.UTF-8'", "", UnixJobs()),
            ("the pictures folder", "if ($desktop) { $environment['PAPERROUTE_TRIAL_PICTURES'] = \"$ResultsDirectory/pictures\" }", "",
                ["trial-windows", "trial-linux"]),
            ("the results file's name", "\"trx;LogFileName=$name.trx\"", "\"trx;LogFileName=results.trx\"", [.. Cases.Select(c => c.Key)]),
            ("the results folder", "$ResultsDirectory = \"$workspace/TestResults\"", "$ResultsDirectory = \"$workspace/Results\"",
                ["windows-build-core", "trial-windows", "trial-linux", "core-linux"]),
        ];

        string root = MakeTestRoot();
        List<(string Key, string Path)> scripts = [("real", Path.Combine(ReleaseMatrix.RepositoryRoot(), ScriptPath))];
        foreach ((string name, string line, string instead, _) in doctorings)
        {
            StringAssert.Contains(script, line, $"The script no longer holds {name} as \"{line}\"; this test must doctor its new form.");
            string copy = Path.Combine(root, $"doctored-{scripts.Count}.ps1");
            File.WriteAllText(copy, script.Replace(line, instead, StringComparison.Ordinal), new UTF8Encoding(false));
            scripts.Add((name, copy));
        }

        StringBuilder driver = new();
        driver.AppendLine("$ErrorActionPreference = 'Stop'");
        foreach ((string key, string path) in scripts)
        {
            foreach (RowCase row in Cases)
            {
                string results = row.ResultsDirectory is null ? "" : $" -ResultsDirectory {Quote(row.ResultsDirectory)}";
                driver.AppendLine(Quote($"### {key} | {row.Key}"));
                driver.AppendLine($"try {{ & {Quote(path)} -Project {Quote(row.Project)} -Rid {Quote(row.Rid)}{results} -DryRun }} catch {{ 'ERROR: ' + $_.Exception.Message }}");
            }
        }

        string output = RunDriver(root, driver.ToString(), new() { ["GITHUB_WORKSPACE"] = Workspace });
        Dictionary<(string Script, string Case), List<string>> blocks = Blocks(output);

        List<string> problems = [];
        foreach (RowCase row in Cases)
        {
            List<string> expected = Expected(row);
            List<string> actual = Actual(blocks, "real", row);
            TestContext.WriteLine($"{row.Key}: {actual.LastOrDefault()}");
            if (!expected.SequenceEqual(actual, StringComparer.Ordinal))
            {
                problems.Add($"{row.Key} ({row.Rid}): the script prints\n  {string.Join("\n  ", actual)}\nbut the job ran\n  {string.Join("\n  ", expected)}");
            }
        }

        Assert.IsEmpty(problems, "The row-test script differs from today's lines:\n" + string.Join("\n", problems));

        // Teeth.
        foreach ((string name, _, _, string[] jobs) in doctorings)
        {
            string[] differing = [.. Cases.Where(row => !Expected(row).SequenceEqual(Actual(blocks, name, row), StringComparer.Ordinal)).Select(row => row.Key)];
            CollectionAssert.AreEquivalent(jobs, differing, $"A script without {name} must differ from today's lines in exactly these jobs: {string.Join(", ", jobs)}; it differs in: {string.Join(", ", differing)}.");
        }

        // Teeth for the macOS rows, read from build.yml: an edit to one of
        // the macOS job's steps must make exactly its rows differ.
        string workflow = ReleaseMatrix.ReadRepositoryFile(Workflow);
        (string Name, string From, string To, string[] Jobs)[] macEdits =
        [
            ("a longer hang timeout in the macOS core step",
                "PaperRoute.Core.Tests.vbproj --configuration Release --no-build --blame-hang-timeout 5m",
                "PaperRoute.Core.Tests.vbproj --configuration Release --no-build --blame-hang-timeout 10m",
                ["macos-arm64-core", "macos-x64-core"]),
            ("no TZ in the macOS trial step",
                "/TestResults/macos/pictures\n          TZ: Etc/UTC\n",
                "/TestResults/macos/pictures\n",
                ["macos-arm64-trial", "macos-x64-trial"]),
        ];
        foreach ((string name, string from, string to, string[] jobs) in macEdits)
        {
            StringAssert.Contains(workflow, from, $"build.yml holds no \"{from}\" to doctor ({name}).");
            RowCase[] doctored = MakeCases(workflow.Replace(from, to, StringComparison.Ordinal));
            string[] differing = [.. doctored.Where(row => !Expected(row).SequenceEqual(Actual(blocks, "real", row), StringComparer.Ordinal)).Select(row => row.Key)];
            CollectionAssert.AreEquivalent(jobs, differing, $"With {name}, exactly these rows must differ from the script: {string.Join(", ", jobs)}; these do: {string.Join(", ", differing)}.");
        }
    }

    // Fails when a job that runs a row's tests (Windows Build's core tests,
    // the Windows and Linux trial jobs, and Core on Linux) does not call
    // Invoke-RowTests.ps1 in its test step with its project and row, or
    // runs dotnet test there itself. The macOS job keeps its two report-only
    // steps, whose results files are read after every batch. Teeth: a step
    // with today's dotnet test line again, a wrong row, and a renamed step
    // are each reported.
    [TestMethod]
    public void EveryTrialAndCoreJobRunsTheRowTestScript()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(".github/workflows/build.yml");
        Assert.IsTrue(File.Exists(Path.Combine(ReleaseMatrix.RepositoryRoot(), ScriptPath)), $"{ScriptPath} is missing.");
        List<string> found = [];
        List<string> problems = ScriptCallProblems(workflow, found);
        TestContext.WriteLine(string.Join("\n", found));
        Assert.IsEmpty(problems, string.Join("\n", problems));

        (string Name, string From, string To, string Job)[] doctorings =
        [
            ("today's dotnet test line in trial-linux",
                $"run: ./{ScriptPath} -Project {DesktopProject} -Rid linux-x64\n",
                "run: |\n          " + LinuxTrialLine.Replace("\n", "\n          ", StringComparison.Ordinal) + "\n",
                "trial-linux"),
            ("the Windows row in Core on Linux", $"-Project {CoreProject} -Rid linux-x64", $"-Project {CoreProject} -Rid win-x64", "core-linux"),
            ("a renamed core step in Windows Build", "      - name: Run core tests\n        if: ${{ !cancelled()", "      - name: Run the core tests\n        if: ${{ !cancelled()", "build"),
        ];
        foreach ((string name, string from, string to, string job) in doctorings)
        {
            StringAssert.Contains(workflow, from, $"build.yml holds no \"{from}\" to doctor ({name}).");
            List<string> doctored = ScriptCallProblems(workflow.Replace(from, to, StringComparison.Ordinal), []);
            Assert.IsTrue(doctored.Any(problem => problem.StartsWith(job + ":", StringComparison.Ordinal)), $"{name} is not reported: {string.Join("; ", doctored)}");
        }
    }

    // Fails when the script lets a run pass that CI fails: a skipped,
    // inconclusive or failed test, no results file, a results file left from
    // an earlier run, or a run that ended with another exit code (a hang or a
    // crash), or when -ReportOnly hides no results, or a run that ended early
    // although every reported test passed. Also fails when a real
    // run passes dotnet test other arguments or settings than today's line
    // for this system's row, or leaves TZ set after it, or lets the test
    // run's own output into its result, which a step reads (Windows Build
    // adds its Passed to the WinForms suite's count). A stand-in for dotnet
    // (a PowerShell function, which comes before any program of that name)
    // writes each canned results file and exits with the case's code.
    [TestMethod]
    public void TheRowTestScriptFailsUnlessEveryTestPassed()
    {
        string root = MakeTestRoot();
        string hostRid = HostRid();
        StringBuilder driver = new(DriverHead(root));
        driver.AppendLine($"$rid = {Quote(hostRid)}");
        driver.AppendLine("""
            $passed = 'total="3" executed="3" passed="3" failed="0" error="0" timeout="0" aborted="0" inconclusive="0" notExecuted="0"'
            $skipped = 'total="3" executed="2" passed="2" failed="0" error="0" timeout="0" aborted="0" inconclusive="0" notExecuted="1"'
            $inconclusive = 'total="3" executed="3" passed="2" failed="0" error="0" timeout="0" aborted="0" inconclusive="1" notExecuted="0"'
            $failed = 'total="3" executed="3" passed="2" failed="1" error="0" timeout="0" aborted="0" inconclusive="0" notExecuted="0"'
            $crash = '<RunInfo computerName="ci" outcome="Error" timestamp="2026-12-03T00:00:00"><Text>The active test run was aborted. Reason: Test host process crashed</Text></RunInfo>'
            Invoke-Case 'all passed' $desktop (New-Trx $passed) 0
            Invoke-Case 'one skipped' $desktop (New-Trx $skipped (Result 'NotExecuted' 'A skipped test')) 0
            Invoke-Case 'one inconclusive' $desktop (New-Trx $inconclusive (Result 'Inconclusive' 'An inconclusive test')) 0
            Invoke-Case 'one failed' $desktop (New-Trx $failed (Result 'Failed' 'A failed test')) 1
            Invoke-Case 'no results' $desktop $null 1
            Invoke-Case 'ended early' $desktop (New-Trx $passed '' $crash) 1
            Invoke-Case 'report-only, one failed' $core (New-Trx $failed (Result 'Failed' 'A failed core test')) 1 -ReportOnly
            Invoke-Case 'report-only, no results' $core $null 1 -ReportOnly
            Invoke-Case 'report-only, one failed, ended early' $core (New-Trx $failed (Result 'Failed' 'A failed core test') $crash) 1 -ReportOnly
            Invoke-Case 'report-only, ended early' $core (New-Trx $passed '' $crash) 1 -ReportOnly
            Invoke-Case 'an earlier run''s file' $desktop $null 1 -Stale (New-Trx $passed)
            """);
        string output = RunDriver(root, driver.ToString(), new() { ["GITHUB_WORKSPACE"] = root });
        Dictionary<string, string> outcomes = Outcomes(output);

        Assert.AreEqual("returned 1 object(s): Passed=3 Total=3 LastExitCode=0 calls=1", outcomes["all passed"], output);
        foreach (string name in new[] { "one skipped", "one inconclusive", "one failed" })
        {
            StringAssert.StartsWith(outcomes[name], "threw ", $"{name}: {output}");
            StringAssert.Contains(outcomes[name], "tests must all pass, with none skipped or inconclusive", $"{name}: {output}");
        }

        StringAssert.Contains(outcomes["no results"], "produced no results", output);
        StringAssert.Contains(outcomes["ended early"], "ended with exit code 1", output);
        StringAssert.Contains(Line(output, "SUMMARY ended early"), "Run messages:", output);
        StringAssert.Contains(Line(output, "SUMMARY one skipped"), "NotExecuted: A skipped test", output);
        Assert.AreEqual("returned 1 object(s): Passed=2 Total=3 LastExitCode=0 calls=1", outcomes["report-only, one failed"], output);
        StringAssert.Contains(Line(output, "HOST report-only, one failed"), $"::warning title=Row tests on {hostRid} (report-only)::1 of 3", output);
        StringAssert.Contains(outcomes["report-only, no results"], "produced no results", output);

        // -ReportOnly, as its help says: a test that does not pass is a
        // warning even when the run then ended early; a run that ended early
        // with every reported test passed still fails.
        Assert.AreEqual("returned 1 object(s): Passed=2 Total=3 LastExitCode=0 calls=1", outcomes["report-only, one failed, ended early"], output);
        StringAssert.Contains(Line(output, "HOST report-only, one failed, ended early"), $"::warning title=Row tests on {hostRid} (report-only)::1 of 3", output);
        StringAssert.Contains(outcomes["report-only, ended early"], "ended with exit code 1", output);
        StringAssert.Contains(outcomes["an earlier run's file"], "produced no results", output);

        // The real run's arguments and settings are today's line for this row.
        RowCase today = Cases.First(row => row.Rid == hostRid && row.Project == DesktopProject);
        string results = root + "/TestResults";
        List<string> expected = [.. Words(Normalize(today.TodaysCommand, root, results)).Skip(1)];
        Assert.AreEqual(string.Join(" | ", expected), Line(output, "ARGS all passed"), output);
        string UnixValue(string value) => hostRid.StartsWith("win-", StringComparison.Ordinal) ? "" : value;
        Assert.AreEqual($"TZ={UnixValue("Etc/UTC")} LANG={UnixValue("en_US.UTF-8")} PICTURES={results}/pictures", Line(output, "ENV all passed"), output);
        Assert.AreEqual("TZ= LANG= PICTURES=", Line(output, "AFTER all passed"), "The script must give the settings to the test run only.");
    }

    // Fails when the script runs a row's tests on another system (with that
    // row's settings), runs a project it has no settings for, runs a project
    // that is not there, or takes a row the matrix does not list. Each
    // refusal comes before dotnet is called. The project without settings is
    // a made-up one, not the WinForms suite, so that the release workflow
    // (RW2) can give that suite its settings here without changing this test.
    [TestMethod]
    public void TheRowTestScriptRefusesWhatCIDoesNotRun()
    {
        string root = MakeTestRoot();
        string hostRid = HostRid();
        string otherRid = ReleaseMatrix.Load().Rows.Select(row => row.Rid).First(rid => rid != hostRid);
        StringBuilder driver = new(DriverHead(root));
        driver.AppendLine($"$rid = {Quote(otherRid)}");
        driver.AppendLine("Invoke-Case 'another system' $desktop $null 0");
        driver.AppendLine($"$rid = {Quote(hostRid)}");
        driver.AppendLine("Invoke-Case 'a project without settings' 'Other.Tests/Other.Tests.csproj' $null 0");
        driver.AppendLine("Invoke-Case 'a missing project' 'missing/PaperRoute.Desktop.Tests.csproj' $null 0");
        driver.AppendLine("$rid = 'linux-arm64'");
        driver.AppendLine("Invoke-Case 'an unlisted row' $desktop $null 0");
        string output = RunDriver(root, driver.ToString(), new() { ["GITHUB_WORKSPACE"] = root });
        Dictionary<string, string> outcomes = Outcomes(output);

        StringAssert.Contains(outcomes["another system"], $"cannot run the {otherRid} row's tests", output);
        StringAssert.Contains(outcomes["a project without settings"], "No row-test settings for Other.Tests/Other.Tests.csproj", output);
        StringAssert.Contains(outcomes["a missing project"], "No test project at missing/PaperRoute.Desktop.Tests.csproj", output);
        StringAssert.Contains(outcomes["an unlisted row"], "linux-arm64", output);
        foreach ((string name, string outcome) in outcomes)
        {
            StringAssert.StartsWith(outcome, "threw ", $"{name}: {output}");
            StringAssert.EndsWith(outcome, " calls=0", $"{name}: dotnet must not be called. {output}");
        }
    }

    private sealed record RowCase(string Key, string Project, string Rid, string? ResultsDirectory, string TodaysCommand, string[] TodaysEnvironment, string? NotCompared);

    private static RowCase[] Cases => s_cases.Value;

    // Each job's settings: the script's arguments and today's line. The
    // macOS rows take theirs from the macOS job's steps in the workflow
    // given. That job keeps its pictures in a folder of its own beside its
    // other files, so that one variable is not compared for the Mac rows;
    // their steps do not call the script.
    private static RowCase[] MakeCases(string workflow)
    {
        (string macCore, string[] macCoreEnvironment) = MacStep(workflow, MacCoreStep);
        (string macTrial, string[] macTrialEnvironment) = MacStep(workflow, MacTrialStep);
        return
        [
            new("windows-build-core", CoreProject, "win-x64", null, WindowsCoreLine, [], null),
            new("trial-windows", DesktopProject, "win-x64", null, WindowsTrialLine, [TodaysPictures], null),
            new("trial-linux", DesktopProject, "linux-x64", null, LinuxTrialLine, [TodaysPictures, Tz, Lang], null),
            new("core-linux", CoreProject, "linux-x64", null, LinuxCoreLine, [Tz, Lang], null),
            new("macos-arm64-core", CoreProject, "osx-arm64", MacResults, macCore, macCoreEnvironment, null),
            new("macos-x64-core", CoreProject, "osx-x64", MacResults, macCore, macCoreEnvironment, null),
            new("macos-arm64-trial", DesktopProject, "osx-arm64", MacResults, macTrial, macTrialEnvironment, Pictures.DirectoryVariable),
            new("macos-x64-trial", DesktopProject, "osx-x64", MacResults, macTrial, macTrialEnvironment, Pictures.DirectoryVariable),
        ];
    }

    // One of the macOS job's test steps as the first test compares it: its
    // dotnet test call with the lines it goes on to (each ends in a
    // backtick), and its env block as "NAME: value" lines.
    private static (string Command, string[] Environment) MacStep(string workflow, string step)
    {
        string[] lines = StepLines(workflow, MacJob, step, out string missing) ?? throw new AssertFailedException(missing);
        int first = Array.FindIndex(lines, line => line.TrimStart().StartsWith("dotnet test ", StringComparison.Ordinal));
        if (first < 0)
        {
            throw new AssertFailedException($"{MacJob}: \"{step}\" runs no dotnet test; this test must read its new form.");
        }

        int last = first;
        while (lines[last].EndsWith(" `", StringComparison.Ordinal) && last + 1 < lines.Length)
        {
            last++;
        }

        int env = Array.IndexOf(lines, "        env:");
        string[] environment = env < 0
            ? []
            : [.. lines.Skip(env + 1).TakeWhile(line => Regex.IsMatch(line, @"^ {10}\S")).Select(line => line.Trim())];
        return (string.Join('\n', lines[first..(last + 1)]).Trim(), environment);
    }

    private static string[] UnixJobs() => [.. Cases.Where(row => !row.Rid.StartsWith("win-", StringComparison.Ordinal)).Select(row => row.Key)];

    // A row's lines as the dry run prints them: its settings, sorted, then
    // the command, from today's step.
    private static List<string> Expected(RowCase row)
    {
        string results = row.ResultsDirectory ?? Workspace + "/TestResults";
        IEnumerable<string> environment = row.TodaysEnvironment
            .Select(line => line.Split(": ", 2))
            .Where(pair => pair[0] != row.NotCompared)
            .Select(pair => $"env {pair[0]}={pair[1].Replace("${{ github.workspace }}", Workspace, StringComparison.Ordinal)}")
            .Order(StringComparer.Ordinal);
        return [.. environment, Normalize(row.TodaysCommand, Workspace, results)];
    }

    private static List<string> Actual(Dictionary<(string, string), List<string>> blocks, string script, RowCase row)
    {
        if (!blocks.TryGetValue((script, row.Key), out List<string>? lines))
        {
            throw new AssertFailedException($"No dry run of {row.Key} by the {script} script.");
        }

        return [.. lines.Skip(1).Where(line => row.NotCompared is null || !line.StartsWith($"env {row.NotCompared}=", StringComparison.Ordinal))];
    }

    // Today's command on one line, with the workspace and the results folder
    // the script is given.
    private static string Normalize(string command, string workspace, string results) =>
        Regex.Replace(command, @"\s*`\r?\n\s*", " ")
            .Replace("\"$env:GITHUB_WORKSPACE/TestResults\"", workspace + "/TestResults", StringComparison.Ordinal)
            .Replace("$results", results, StringComparison.Ordinal)
            .Trim();

    // A command's words without their quotes, as PowerShell passes them.
    private static List<string> Words(string command) =>
        [.. Regex.Matches(command, @"'(?:[^']|'')*'|""[^""]*""|\S+").Select(match => Unquote(match.Value))];

    private static string Unquote(string word) =>
        word.Length >= 2 && word[0] == '\'' && word[^1] == '\''
            ? word[1..^1].Replace("''", "'", StringComparison.Ordinal)
            : word.Length >= 2 && word[0] == '"' && word[^1] == '"' ? word[1..^1] : word;

    private static Dictionary<(string Script, string Case), List<string>> Blocks(string output)
    {
        Dictionary<(string, string), List<string>> blocks = [];
        List<string>? current = null;
        foreach (string line in output.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                string[] parts = line[4..].Split(" | ");
                current = [];
                blocks[(parts[0], parts[1])] = current;
            }
            else if (current is not null && line.Length > 0)
            {
                current.Add(line);
            }
        }

        return blocks;
    }

    // Each case's outcome line: "CASE <name> | <outcome>".
    private static Dictionary<string, string> Outcomes(string output) =>
        output.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')
            .Where(line => line.StartsWith("CASE ", StringComparison.Ordinal))
            .Select(line => line[5..].Split(" | ", 2))
            .ToDictionary(pair => pair[0], pair => pair[1], StringComparer.Ordinal);

    private static string Line(string output, string head)
    {
        string? line = output.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')
            .FirstOrDefault(text => text.StartsWith(head + " | ", StringComparison.Ordinal));
        Assert.IsNotNull(line, $"No line \"{head}\" in:\n{output}");
        return line[(head.Length + 3)..];
    }

    // The stand-in for dotnet and Invoke-Case, which runs the script once
    // with $rid and prints the outcome, the dotnet calls, the settings the
    // call saw and the first lines of the summary file.
    private static string DriverHead(string root) => $$"""
        Set-StrictMode -Version Latest
        $ErrorActionPreference = 'Stop'
        $script = {{Quote(Path.Combine(ReleaseMatrix.RepositoryRoot(), ScriptPath))}}
        $root = {{Quote(root)}}
        Set-Location -LiteralPath $root
        $desktop = 'PaperRoute.Desktop.Tests/PaperRoute.Desktop.Tests.csproj'
        $core = 'PaperRoute.Core.Tests/PaperRoute.Core.Tests.vbproj'
        foreach ($project in $desktop, $core) {
            New-Item -ItemType Directory -Force -Path (Split-Path $project) | Out-Null
            Set-Content -LiteralPath $project -Value '<Project />'
        }
        $global:FakeTrx = $null
        $global:FakeExit = 0
        $global:FakeCalls = [Collections.Generic.List[object]]::new()
        function global:dotnet {
            if ($args.Count -eq 1 -and $args[0] -eq '--version') { $global:LASTEXITCODE = 0; return '0.0.0-stand-in' }
            $global:FakeCalls.Add([pscustomobject] @{
                Arguments = $args -join ' | '; TZ = $env:TZ; LANG = $env:LANG; Pictures = $env:{{Pictures.DirectoryVariable}} })
            $directory = $args[[Array]::IndexOf($args, '--results-directory') + 1]
            $file = $args[[Array]::IndexOf($args, '--logger') + 1] -replace '^trx;LogFileName=', ''
            if ($null -ne $global:FakeTrx) {
                New-Item -ItemType Directory -Force -Path $directory | Out-Null
                Set-Content -LiteralPath (Join-Path $directory $file) -Value $global:FakeTrx -Encoding utf8
            }
            'Stand-in for the test run''s own output'
            $global:LASTEXITCODE = $global:FakeExit
        }
        function Result([string] $Outcome, [string] $Name) { "<UnitTestResult testName=""$Name"" outcome=""$Outcome"" />" }
        function New-Trx([string] $Counters, [string] $Results = '', [string] $RunInfos = '') {
            "<?xml version=""1.0"" encoding=""utf-8""?><TestRun xmlns=""http://microsoft.com/schemas/VisualStudio/TeamTest/2010""><Results>$Results</Results><ResultSummary outcome=""Completed""><Counters $Counters /><RunInfos>$RunInfos</RunInfos></ResultSummary></TestRun>"
        }
        function Invoke-Case([string] $Name, [string] $Project, $Trx, [int] $Exit, [switch] $ReportOnly, $Stale) {
            $results = Join-Path $root 'TestResults'
            Remove-Item -LiteralPath $results -Recurse -Force -ErrorAction SilentlyContinue
            if ($null -ne $Stale) {
                New-Item -ItemType Directory -Force -Path $results | Out-Null
                Set-Content -LiteralPath (Join-Path $results ([IO.Path]::GetFileNameWithoutExtension($Project) + '.trx')) -Value $Stale -Encoding utf8
            }
            $env:GITHUB_STEP_SUMMARY = Join-Path $root 'summary.md'
            Remove-Item -LiteralPath $env:GITHUB_STEP_SUMMARY -ErrorAction SilentlyContinue
            $global:FakeTrx = $Trx
            $global:FakeExit = $Exit
            $global:FakeCalls.Clear()
            $global:LASTEXITCODE = 0
            $outcome = $null
            $hostLines = @()
            try {
                $all = @(& $script -Project $Project -Rid $rid -ReportOnly:$ReportOnly 6>&1)
                $hostLines = @($all | Where-Object { $_ -is [Management.Automation.InformationRecord] } | ForEach-Object { "$($_.MessageData)" })
                $result = @($all | Where-Object { $_ -isnot [Management.Automation.InformationRecord] })
                $outcome = "returned $($result.Count) object(s): Passed=$($result[0].Passed) Total=$($result[0].Total) LastExitCode=$global:LASTEXITCODE"
            }
            catch {
                $outcome = 'threw ' + $_.Exception.Message
            }
            "CASE $Name | $outcome calls=$($global:FakeCalls.Count)"
            foreach ($line in $hostLines | Where-Object { $_.StartsWith('::') }) { "HOST $Name | $line" }
            if ($global:FakeCalls.Count -gt 0) {
                $call = $global:FakeCalls[0]
                "ARGS $Name | $($call.Arguments)"
                "ENV $Name | TZ=$($call.TZ) LANG=$($call.LANG) PICTURES=$($call.Pictures)"
            }
            "AFTER $Name | TZ=$env:TZ LANG=$env:LANG PICTURES=$env:{{Pictures.DirectoryVariable}}"
            if (Test-Path -LiteralPath $env:GITHUB_STEP_SUMMARY) {
                "SUMMARY $Name | $((Get-Content -LiteralPath $env:GITHUB_STEP_SUMMARY) -join ' / ')"
            }
            Remove-Item env:GITHUB_STEP_SUMMARY
        }

        """;

    // Runs a driver script in pwsh with the settings the script reads set
    // to the test's own values and the ones it sets cleared, so a CI job's
    // values never reach it and its summary never reaches the job's.
    private static string RunDriver(string root, string driver, Dictionary<string, string> environment)
    {
        string file = Path.Combine(root, "driver.ps1");
        File.WriteAllText(file, driver, new UTF8Encoding(false));
        var start = new ProcessStartInfo("pwsh") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, WorkingDirectory = root };
        foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-File", file })
        {
            start.ArgumentList.Add(argument);
        }

        foreach (string name in new[] { "GITHUB_STEP_SUMMARY", "TZ", "LANG", Pictures.DirectoryVariable, "GITHUB_WORKSPACE" })
        {
            start.Environment.Remove(name);
        }

        foreach ((string name, string value) in environment)
        {
            start.Environment[name] = value;
        }

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new AssertFailedException("pwsh could not be started.");
        }
        catch (Win32Exception ex)
        {
            throw new AssertFailedException($"PowerShell 7 (pwsh) is not on PATH, and the row-test script's tests need it: {ex.Message}");
        }

        using (process)
        {
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(s_pwshLimit))
            {
                process.Kill(entireProcessTree: true);
                throw new AssertFailedException($"pwsh did not end within {s_pwshLimit.TotalMinutes} minutes.");
            }

            string text = output.GetAwaiter().GetResult();
            string errors = error.GetAwaiter().GetResult();
            Assert.AreEqual(0, process.ExitCode, $"The driver failed:\n{text}\n{errors}");
            Assert.AreEqual("", errors.Trim(), $"The driver wrote errors:\n{errors}");
            return text;
        }
    }

    private static string HostRid()
    {
        string system = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : OperatingSystem.IsLinux() ? "linux" : "unknown";
        return $"{system}-{RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()}";
    }

    private static string Quote(string text) => "'" + text.Replace("'", "''", StringComparison.Ordinal) + "'";

    private string MakeTestRoot()
    {
        string root = Path.Combine(Path.GetTempPath(), TestRoot.Prefix + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(root);
        _made.Add(root);
        return root;
    }

    // Every job of the four that runs a row's tests, with the step that runs
    // them: one call of the script with the job's project and row, and no
    // dotnet test of its own.
    private static List<string> ScriptCallProblems(string workflow, List<string> found)
    {
        (string Job, string Step, string Project, string Rid)[] calls =
        [
            ("build", "Run core tests", CoreProject, "win-x64"),
            ("trial", "Run trial tests", DesktopProject, "win-x64"),
            ("trial-linux", "Run trial tests", DesktopProject, "linux-x64"),
            ("core-linux", "Run core tests", CoreProject, "linux-x64"),
        ];
        List<string> problems = [];
        foreach ((string job, string step, string project, string rid) in calls)
        {
            string[]? lines = StepLines(workflow, job, step, out string missing);
            if (lines is null)
            {
                problems.Add(missing);
                continue;
            }

            string text = string.Join('\n', lines);
            MatchCollection matches = Regex.Matches(text, @"\./\.github/scripts/Invoke-RowTests\.ps1\b(.*)");
            if (matches.Count != 1)
            {
                problems.Add($"{job}: \"{step}\" calls Invoke-RowTests.ps1 {matches.Count} times; it must call it once.");
                continue;
            }

            string arguments = matches[0].Groups[1].Value;
            string given = Regex.Match(arguments, @"-Project\s+(\S+)").Groups[1].Value;
            string row = Regex.Match(arguments, @"-Rid\s+(\S+)").Groups[1].Value;
            found.Add($"{job} / {step}: -Project {given} -Rid {row}");
            if (given != project || row != rid)
            {
                problems.Add($"{job}: \"{step}\" gives -Project {given} -Rid {row}; the job's row is {project} on {rid}.");
            }

            if (text.Contains("dotnet test", StringComparison.Ordinal))
            {
                problems.Add($"{job}: \"{step}\" runs dotnet test itself; only Invoke-RowTests.ps1 may, with the row's settings.");
            }
        }

        return problems;
    }

    // A step of a job in the workflow's text: its lines from "- name:" to the
    // next step or job, without comment lines. Null, with what is missing,
    // when the job or the step is not there.
    private static string[]? StepLines(string workflow, string job, string step, out string missing)
    {
        string[] lines = workflow.Split('\n');
        int head = Array.IndexOf(lines, $"  {job}:");
        if (head < 0)
        {
            missing = $"{job}: build.yml has no job {job}.";
            return null;
        }

        int end = Array.FindIndex(lines, head + 1, line => Regex.IsMatch(line, @"^  [a-z][\w-]*:\s*$"));
        string[] body = lines[(head + 1)..(end < 0 ? lines.Length : end)];
        int first = Array.IndexOf(body, $"      - name: {step}");
        if (first < 0)
        {
            missing = $"{job}: the job has no step \"{step}\".";
            return null;
        }

        int last = Array.FindIndex(body, first + 1, line => line.StartsWith("      - ", StringComparison.Ordinal));
        missing = "";
        return [.. body[first..(last < 0 ? body.Length : last)].Where(line => !line.TrimStart().StartsWith('#'))];
    }
}
