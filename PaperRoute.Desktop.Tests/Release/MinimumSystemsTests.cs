using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace PaperRoute.Desktop.Tests.Release;

// .github/workflows/minimum-systems.yml: the oldest systems the documents name
// for 1.1 (Ubuntu 24.04, macOS 15 on both processors) run the app before a
// release candidate. Only GitHub runs it; these tests hold its rows to the
// documents' words and to build.yml's runners, its steps to judging what they
// run, and the two scripts it calls in a way of its own to both outcomes, with
// doctored copies that must be reported (their teeth). The two that run a
// script run PowerShell 7 (pwsh, on every runner) in a temporary folder.
[TestClass]
public sealed class MinimumSystemsTests
{
    private const string Workflow = ".github/workflows/minimum-systems.yml";
    private const string BuildWorkflow = ".github/workflows/build.yml";
    private const string SystemScript = ".github/scripts/Assert-MinimumSystem.ps1";
    private const string JobId = "minimum";
    private const string BuiltOnly = "${{ !cancelled() && steps.build.outcome == 'success' }}";
    private const string PackedOnly = "${{ !cancelled() && steps.pack.outcome == 'success' }}";

    // The steps that check something, when each runs, and the line that must
    // be in it.
    private static readonly (string Name, string? If, string Line)[] s_checks =
    [
        ("Check that the runner is the stated minimum system", null, "./.github/scripts/Assert-MinimumSystem.ps1 -Minimum \"${{ matrix.minimum }}\""),
        ("Build Release", null, "dotnet build PaperRoute.Desktop.slnx --configuration Release --no-restore"),
        ("Run core tests", BuiltOnly, "./.github/scripts/Invoke-RowTests.ps1 -Project PaperRoute.Core.Tests/PaperRoute.Core.Tests.vbproj -Rid ${{ matrix.rid }}"),
        ("Run the interface tests that depend on the system", BuiltOnly, "./.github/scripts/Invoke-RowTests.ps1 -Project PaperRoute.Desktop.Tests/PaperRoute.Desktop.Tests.csproj -Rid ${{ matrix.rid }} -SystemTests"),
        ("Pack the row and start it in a window", BuiltOnly, "./.github/scripts/Pack-PaperRoute.ps1 -Rid ${{ matrix.rid }} -Mode ci -Identity rehearsal -Track preview `"),
        ("Restart the packed program", PackedOnly, "${{ matrix.display }} pwsh -NoProfile -File ./.github/scripts/Test-AppImageStart.ps1 -PackedRow \"$GITHUB_WORKSPACE/artifacts/packed-${{ matrix.rid }}\" -Out \"$GITHUB_WORKSPACE/TestResults/restart\""),
        ("Restore a damaged library from the packed program and restart", PackedOnly, "${{ matrix.display }} pwsh -NoProfile -File ./.github/scripts/Test-PackedRecovery.ps1 -PackedRow \"$GITHUB_WORKSPACE/artifacts/packed-${{ matrix.rid }}\" -Out \"$GITHUB_WORKSPACE/TestResults/recovery\""),
    ];

    private readonly List<string> _roots = [];

    public TestContext TestContext { get; set; } = null!;

    [TestCleanup]
    public void RemoveTestRoots() => _roots.ForEach(PwshDriver.DeleteRoot);

    // Fails when UPGRADE_NOTES.md or README.md names another oldest Ubuntu or
    // macOS than the workflow's rows run on, when a row the release packs for
    // Linux or macOS has no row here, or when build.yml comes to run on one of
    // these systems too, so that the row says nothing new.
    [TestMethod]
    public void TheMinimumRowsRunOnTheOldestSystemsTheDocumentsName()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(Workflow);
        string build = ReleaseMatrix.ReadRepositoryFile(BuildWorkflow);
        string notes = ReleaseMatrix.ReadRepositoryFile("UPGRADE_NOTES.md");
        string readme = ReleaseMatrix.ReadRepositoryFile("README.md");
        List<string> problems = RowProblems(workflow, build, notes, readme);
        Assert.IsEmpty(problems, string.Join("\n", problems));
        TestContext.WriteLine("Rows: " + string.Join("; ", Rows(workflow).Select(row => $"{row.Rid} on {row.Runner}, minimum {row.Minimum}, display \"{row.Display}\"")));

        (string What, string Workflow, string Build, string Notes, string Readme)[] faults =
        [
            ("a newer Ubuntu", Changed(workflow, "runner: ubuntu-24.04\n", "runner: ubuntu-latest\n"), build, notes, readme),
            ("another minimum to check", Changed(workflow, "minimum: \"24.04\"\n", "minimum: \"26.04\"\n"), build, notes, readme),
            ("a newer Mac", Changed(workflow, "runner: macos-15-intel\n", "runner: macos-26-intel\n"), build, notes, readme),
            ("no Apple silicon row", Changed(workflow, "rid: osx-arm64\n", "rid: osx-x64\n"), build, notes, readme),
            ("no display for the AppImage", Changed(workflow, "display: xvfb-run -a\n", "display: \"\"\n"), build, notes, readme),
            ("a file dialog left out where it can be shown", Changed(workflow, "display: xvfb-run -a\n            skipFileDialog: false\n", "display: xvfb-run -a\n            skipFileDialog: true\n"), build, notes, readme),
            ("build.yml on the same system", workflow, Changed(build, "runner: macos-26\n", "runner: macos-15\n"), notes, readme),
            ("an older Ubuntu promised", workflow, build, Changed(notes, "Ubuntu 24.04 or later", "Ubuntu 22.04 or later"), readme),
            ("an older macOS promised in the README", workflow, build, notes, Changed(readme, "**macOS 15 or later:**", "**macOS 14 or later:**")),
        ];
        foreach ((string what, string one, string two, string three, string four) in faults)
        {
            Assert.IsNotEmpty(RowProblems(one, two, three, four), $"{what} is not reported.");
        }
    }

    // Fails when a step that checks something is missing, may fail without
    // failing its row, runs on another condition, or checks something else;
    // when the workflow runs on every push, cannot be started by hand, watches
    // a file that is not there, or leaves out one of the scripts it runs; when
    // it uses an action build.yml does not pin; or when its steps' limits do
    // not fit its job's.
    [TestMethod]
    public void EveryMinimumRowJudgesWhatItRuns()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(Workflow);
        string build = ReleaseMatrix.ReadRepositoryFile(BuildWorkflow);
        List<string> problems = StepProblems(workflow, build);
        Assert.IsEmpty(problems, string.Join("\n", problems));

        (string What, string Workflow)[] faults =
        [
            .. s_checks.Select(check => ("no step \"" + check.Name + "\"", Changed(workflow, $"      - name: {check.Name}\n", "      - name: Something else\n"))),
            ("a step that only reports", Changed(workflow, "        timeout-minutes: 25\n", "        continue-on-error: true\n        timeout-minutes: 25\n")),
            ("a job that only reports", Changed(workflow, "    timeout-minutes: 160\n", "    timeout-minutes: 160\n    continue-on-error: true\n")),
            ("a build whose exit code is thrown away", Changed(workflow, "PaperRoute.Core.Tests.vbproj --configuration Release --no-restore\n", "PaperRoute.Core.Tests.vbproj --configuration Release --no-restore || true\n")),
            ("a pack that always ends well", Changed(workflow, "-SkipFileDialog:$${{ matrix.skipFileDialog }}\n", "-SkipFileDialog:$${{ matrix.skipFileDialog }}\n          exit 0\n")),
            ("the whole interface suite", Changed(workflow, " -SystemTests\n", "\n")),
            ("tests that only report", Changed(workflow, " -SystemTests\n", " -SystemTests -ReportOnly\n")),
            ("a run for every push", Changed(workflow, "on:\n  workflow_dispatch:\n", "on:\n  push:\n  workflow_dispatch:\n")),
            ("no start by hand", Changed(workflow, "on:\n  workflow_dispatch:\n", "on:\n")),
            ("a watched file that is gone", Changed(workflow, "      - global.json\n", "      - global.yaml\n")),
            ("a script nobody watches", Changed(workflow, "      - .github/scripts/Test-PackedRecovery.ps1\n", "")),
            ("an unpinned action", Changed(workflow, "actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1", "actions/checkout@v7")),
            ("a wrong sum of the limits", Changed(workflow, "limits added up (152 minutes)", "limits added up (150 minutes)")),
            ("a job limit under the sum", Changed(workflow, "    timeout-minutes: 160\n", "    timeout-minutes: 90\n")),
        ];
        foreach ((string what, string doctored) in faults)
        {
            Assert.IsNotEmpty(StepProblems(doctored, build), $"{what} is not reported.");
        }
    }

    // Fails when a name in Invoke-RowTests.ps1's $systemNames list finds no
    // test of this project (a class renamed or moved), when the switch drops
    // the filter that leaves the hands-on tests out, when it selects most of
    // the suite, or when it is taken for the core's tests, which always run
    // whole.
    [TestMethod]
    public void TheSystemTestsNameTestsThatExist()
    {
        string root = MakeRoot();
        string script = Path.Combine(ReleaseMatrix.RepositoryRoot(), RowTestScriptTests.ScriptPath);
        string output = PwshDriver.Run(root, $$"""
            $ErrorActionPreference = 'Stop'
            $script = {{PwshDriver.Quote(script)}}
            'CASE desktop | ' + (& $script -Project 'PaperRoute.Desktop.Tests/PaperRoute.Desktop.Tests.csproj' -Rid osx-x64 -SystemTests -DryRun)[-1]
            'CASE core | ' + $(try { (& $script -Project 'PaperRoute.Core.Tests/PaperRoute.Core.Tests.vbproj' -Rid osx-x64 -SystemTests -DryRun)[-1] } catch { 'threw ' + $_.Exception.Message })
            """);
        Dictionary<string, string> cases = PwshDriver.Cases(output);
        StringAssert.Contains(cases["core"], "threw -SystemTests belongs to PaperRoute.Desktop.Tests", output);

        Match filter = Regex.Match(cases["desktop"], @" --filter 'TestCategory!=Manual&\((?<names>[^()']+)\)' --logger ");
        Assert.IsTrue(filter.Success, $"The switch does not add the names to the filter of the whole suite: {output}");
        string[] names = [.. filter.Groups["names"].Value.Split('|').Select(name => name.Replace("FullyQualifiedName~", "", StringComparison.Ordinal))];
        string[] tests = [.. typeof(MinimumSystemsTests).Assembly.GetTypes()
            .Where(type => type.GetCustomAttribute<TestClassAttribute>() is not null)
            .SelectMany(type => type.GetMethods().Where(method => method.GetCustomAttribute<TestMethodAttribute>() is not null).Select(method => type.FullName + "." + method.Name))];
        foreach (string name in names)
        {
            int found = tests.Count(test => test.Contains(name, StringComparison.Ordinal));
            TestContext.WriteLine($"{name} {found} test methods");
            Assert.IsGreaterThan(0, found, $"-SystemTests names \"{name}\", which no test of this project has in its name.");
        }

        int selected = tests.Count(test => names.Any(name => test.Contains(name, StringComparison.Ordinal)));
        TestContext.WriteLine($"-SystemTests runs {selected} of {tests.Length} test methods.");
        Assert.IsLessThan(tests.Length / 3, selected, "-SystemTests selects more than a third of the suite; build.yml already runs the whole on four rows.");
    }

    // Fails when the first step lets a runner through that is not the minimum
    // system the row names (a newer Ubuntu, a macOS whose number only begins
    // with the same digits), or refuses a later update of the same system.
    [TestMethod]
    public void ARunnerOfAnotherSystemIsRefused()
    {
        string root = MakeRoot();
        (string Minimum, string Version, bool Passes)[] rows =
        [
            ("24.04", "24.04", true), ("24.04", "26.04", false), ("24.04", "24.041", false), ("24.04", "24", false),
            ("15", "15.7.2", true), ("15", "15", true), ("15", "26.7.3", false), ("15", "150.1", false),
        ];
        var driver = new StringBuilder("$ErrorActionPreference = 'Stop'\n");
        foreach ((string minimum, string version, _) in rows)
        {
            driver.AppendLine(CultureInfo.InvariantCulture,
                $"'CASE {minimum} on {version} | ' + $(try {{ & {PwshDriver.Quote(Path.Combine(ReleaseMatrix.RepositoryRoot(), SystemScript))} -Minimum {minimum} -Version {version} 6>$null; 'passes' }} catch {{ 'threw ' + $_.Exception.Message }})");
        }

        Dictionary<string, string> cases = PwshDriver.Cases(PwshDriver.Run(root, driver.ToString()));
        foreach ((string minimum, string version, bool passes) in rows)
        {
            string outcome = cases[$"{minimum} on {version}"];
            TestContext.WriteLine($"{minimum} on {version}: {outcome}");
            StringAssert.StartsWith(outcome, passes ? "passes" : $"threw This runner is the given system, version '{version}', not the minimum system {minimum}");
        }
    }

    private sealed record MinimumRow(string Runner, string Rid, string Minimum, string Display, string SkipFileDialog);

    private static List<MinimumRow> Rows(string workflow) =>
        [.. Regex.Matches(WorkflowText.Job(workflow, JobId), @"^          - system: [^\n]+\n(?<body>(?:^            [^\n]*\n)+)", RegexOptions.Multiline)
            .Select(match => match.Groups["body"].Value)
            .Select(body =>
            {
                string Value(string key) => Regex.Match(body, $@"^            {key}: (?<value>[^\n]*)$", RegexOptions.Multiline).Groups["value"].Value.Trim('"');
                return new MinimumRow(Value("runner"), Value("rid"), Value("minimum"), Value("display"), Value("skipFileDialog"));
            })];

    private static List<string> RowProblems(string workflow, string build, string notes, string readme)
    {
        List<string> problems = [];
        string ubuntu = Oldest(notes, @"Ubuntu (?<version>\d+\.\d+) or later on x64", "UPGRADE_NOTES.md", problems);
        string macOS = Oldest(notes, @"macOS (?<version>\d+) \w+ or later on Macs", "UPGRADE_NOTES.md", problems);
        if (Oldest(readme, @"\*\*Linux \(x64, Ubuntu (?<version>\d+\.\d+) or later\):\*\*", "README.md", problems) != ubuntu)
        {
            problems.Add("README.md and UPGRADE_NOTES.md name another oldest Ubuntu.");
        }

        if (Oldest(readme, @"\*\*macOS (?<version>\d+) or later:\*\*", "README.md", problems) != macOS)
        {
            problems.Add("README.md and UPGRADE_NOTES.md name another oldest macOS.");
        }

        MinimumRow[] expected =
        [
            new("ubuntu-" + ubuntu, "linux-x64", ubuntu, "xvfb-run -a", "false"),
            new("macos-" + macOS, "osx-arm64", macOS, "", "false"),
            new("macos-" + macOS + "-intel", "osx-x64", macOS, "", "true"),
        ];
        List<MinimumRow> rows = Rows(workflow);
        problems.AddRange(expected.Except(rows).Select(row => $"No row is {row}."));
        problems.AddRange(rows.Except(expected).Select(row => $"The documents ask for no {row}."));
        problems.AddRange(ReleaseMatrix.Load().Rows.Select(row => row.Rid)
            .Where(rid => !rid.StartsWith("win-", StringComparison.Ordinal) && !rows.Any(row => row.Rid == rid))
            .Select(rid => $"The release packs {rid}, which has no row on its oldest system."));
        problems.AddRange(rows.Select(row => row.Runner)
            .Where(runner => Regex.IsMatch(build, $@"^\s+(?:runner|runs-on): {Regex.Escape(runner)}$", RegexOptions.Multiline))
            .Select(runner => $"build.yml runs on {runner} itself, so the row here repeats it."));
        return problems;
    }

    private static string Oldest(string text, string pattern, string document, List<string> problems)
    {
        Match match = Regex.Match(text, pattern);
        if (!match.Success)
        {
            problems.Add($"{document} does not say \"{pattern}\".");
        }

        return match.Groups["version"].Value;
    }

    private static List<string> StepProblems(string workflow, string build)
    {
        List<string> problems = [];
        string code = string.Join('\n', workflow.Split('\n').Where(line => !line.TrimStart().StartsWith('#')));
        string triggers = Regex.Match(code, @"^on:\n(?<body>(?:  [^\n]*\n|\n)+)", RegexOptions.Multiline).Groups["body"].Value;
        string[] events = [.. Regex.Matches(triggers, @"^  (?<name>\w+):$", RegexOptions.Multiline).Select(match => match.Groups["name"].Value)];
        if (!events.Order(StringComparer.Ordinal).SequenceEqual(["pull_request", "workflow_dispatch"]))
        {
            problems.Add($"The workflow starts on: {string.Join(", ", events)}; it must start by hand and for a pull request that changes the packaging, and on nothing else.");
        }

        string[] paths = [.. Regex.Matches(triggers[Math.Max(0, triggers.IndexOf("    paths:\n", StringComparison.Ordinal))..], @"^      - (?<path>\S+)$", RegexOptions.Multiline).Select(match => match.Groups["path"].Value)];
        string root = ReleaseMatrix.RepositoryRoot();
        problems.AddRange(paths.Where(path => path.EndsWith("/**", StringComparison.Ordinal) ? !Directory.Exists(Path.Combine(root, path[..^3])) : !File.Exists(Path.Combine(root, path)))
            .Select(path => $"The workflow watches {path}, which is not in the repository."));
        problems.AddRange(Regex.Matches(code, @"\./(?<path>\.github/scripts/[\w-]+\.ps1)").Select(match => match.Groups["path"].Value).Append(Workflow).Distinct()
            .Where(path => !paths.Contains(path, StringComparer.Ordinal))
            .Select(path => $"A pull request that changes {path} does not start the workflow."));

        problems.AddRange(Regex.Matches(code, @"uses: (?<action>[^\n]+)").Select(match => match.Groups["action"].Value)
            .Where(action => !Regex.IsMatch(action, @"^[\w/-]+@[0-9a-f]{40} # v") || !build.Contains("uses: " + action + "\n", StringComparison.Ordinal))
            .Select(action => $"The workflow uses {action}, which build.yml does not pin so."));

        string job = WorkflowText.Job(workflow, JobId);
        if (code.Contains("continue-on-error", StringComparison.Ordinal) || code.Contains("-ReportOnly", StringComparison.Ordinal))
        {
            problems.Add("Something in the workflow may fail without failing its row.");
        }

        List<WorkflowStep> steps = WorkflowText.Steps(job);
        problems.AddRange(steps.Where(step => Regex.IsMatch(step.Text, @"\|\||\bexit 0\b|set \+e"))
            .Select(step => $"\"{step.Name}\" throws an exit code away."));
        foreach ((string name, string? condition, string line) in s_checks)
        {
            if (steps.Find(step => step.Name == name) is not { } step)
            {
                problems.Add($"No step \"{name}\".");
                continue;
            }

            if (step.Value("if") != condition)
            {
                problems.Add($"\"{name}\" runs if \"{step.Value("if")}\", not if \"{condition}\".");
            }

            if (step.Value("run") != line && !step.Script.Contains(line, StringComparer.Ordinal))
            {
                problems.Add($"\"{name}\" does not run \"{line}\".");
            }
        }

        int sum = steps.Sum(step => step.Minutes);
        problems.AddRange(steps.Where(step => step.Minutes == 0).Select(step => $"\"{step.Name}\" has no limit."));
        if (WorkflowText.JobMinutes(job) <= sum)
        {
            problems.Add($"The job's limit of {WorkflowText.JobMinutes(job)} minutes is not more than its steps' {sum}.");
        }

        if (!job.Contains($"the steps' limits added up ({sum} minutes)", StringComparison.Ordinal))
        {
            problems.Add($"The job's comment does not give its steps' limits added up ({sum} minutes).");
        }

        return problems;
    }

    // The text with every place of one part of it changed; fails when it has none.
    private static string Changed(string text, string from, string to)
    {
        Assert.IsTrue(text.Contains(from, StringComparison.Ordinal), $"The text holds no \"{from}\" to doctor.");
        return text.Replace(from, to, StringComparison.Ordinal);
    }

    private string MakeRoot()
    {
        string root = PwshDriver.MakeRoot();
        _roots.Add(root);
        return root;
    }
}
