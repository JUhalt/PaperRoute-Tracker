using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Release;

// #421's last box, "restart after restore works from an AppImage": build.yml
// runs the recovery check (RecoveryCheck) from the packed AppImage, the packed
// Mac app and the published Windows program, through
// .github/scripts/Test-PackedRecovery.ps1. Only a CI run shows the packed
// programs at work; these tests hold the script's judging to records the
// program's own code writes, run the whole script with a stand-in for the
// program on both outcomes, and read the workflow's steps as text, with
// doctored copies that must be reported (their teeth). They run PowerShell 7
// (pwsh, on every runner) in a temporary folder of their own and start no
// PaperRoute.
[TestClass]
public sealed class PackedRecoveryTests
{
    private const string ScriptPath = ".github/scripts/Test-PackedRecovery.ps1";
    private const string Workflow = ".github/workflows/build.yml";
    private const string FirstRecord = "recovery.json";

    private readonly List<string> _roots = [];

    public TestContext TestContext { get; set; } = null!;

    private static string ReplacementRecord => Path.GetFileName(RecoveryCheck.ReplacementRecordFor(Path.GetFullPath(FirstRecord)));

    [TestCleanup]
    public void RemoveTestRoots() => _roots.ForEach(PwshDriver.DeleteRoot);

    // Fails when the script lets a record pass that says one thing the check
    // is for did not happen, or refuses the records of a check that worked:
    // the records are what RecoveryCheck.ToJson writes for a passed check, in
    // each of the three forms a packed program runs in, then the same with
    // one field changed at a time, which must give exactly one failure that
    // names the field; "passed" stays true in them, so the script may not
    // rest on the program's own word.
    [TestMethod]
    public void TheScriptJudgesEveryFieldOfTheRecords()
    {
        string root = MakeRoot();
        string source = RelaunchTarget.FromAppImage;
        (string Name, string File, string Field, JsonNode? Value, string Says)[] changes =
        [
            ("an error in the first record", FirstRecord, "error", "x", "says: x"),
            ("another mode", FirstRecord, "mode", "start-check", "mode 'start-check'"),
            ("another role", FirstRecord, "role", RecoveryCheck.ReplacementRole, "role"),
            ("not from the AppImage", FirstRecord, "startedFrom", RelaunchTarget.FromProcessPath, "startedFrom"),
            ("no panel", FirstRecord, "panelShown", false, "panelShown"),
            ("no restore offered", FirstRecord, "offersRestore", false, "offersRestore"),
            ("the damaged file changed", FirstRecord, "damagedFileUnchangedAtPanel", false, "damagedFileUnchangedAtPanel"),
            ("another count in the backup", FirstRecord, "backupManuscripts", 2, "backupManuscripts '2'"),
            ("not restored", FirstRecord, "restored", false, "restored"),
            ("the damaged file not kept", FirstRecord, "damagedFileKept", false, "damagedFileKept"),
            ("the restart not handed over", FirstRecord, "restart", RecoveryCheck.Asked, "restart 'asked'"),
            ("not passed", FirstRecord, "passed", false, "passed"),
            ("an error in the restarted copy's record", ReplacementRecord, "error", "y", "says: y"),
            ("another mode of the restarted copy", ReplacementRecord, "mode", "start-check", "mode 'start-check'"),
            ("the first copy's role again", ReplacementRecord, "role", RecoveryCheck.FirstRole, "role"),
            ("restarted from elsewhere", ReplacementRecord, "startedFrom", RelaunchTarget.FromProcessPath, "startedFrom"),
            ("no copy replaced", ReplacementRecord, "restartedBy", 0, "restartedBy '0'"),
            ("an empty library", ReplacementRecord, "manuscripts", 0, "manuscripts '0'"),
            ("the restarted copy not passed", ReplacementRecord, "passed", false, "passed"),
        ];

        StringBuilder driver = new(Head());
        void Judge(string name, string folder, string form, string exitCode) =>
            driver.AppendLine(CultureInfo.InvariantCulture, $"$v = Test-RecoveryRecords -Folder {PwshDriver.Quote(folder)} -Expect $expect -Source {PwshDriver.Quote(form)} -ExitCode {exitCode}; {PwshDriver.Quote("CASE " + name + " | ")} + $v.Failures.Count + ' / ' + ($v.Failures -join ' / ')");
        foreach (string form in new[] { RelaunchTarget.FromAppImage, RelaunchTarget.FromAppBundle, RelaunchTarget.FromProcessPath })
        {
            Judge("worked from " + form, WriteRecords(root, form), form, "0");
        }

        foreach ((string name, string file, string field, JsonNode? value, _) in changes)
        {
            string folder = WriteRecords(root, source);
            string path = Path.Combine(folder, file);
            JsonObject record = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            Assert.IsTrue(record.ContainsKey(field), $"{file} has no field {field} to change.");
            record[field] = value?.DeepClone();
            File.WriteAllText(path, record.ToJsonString());
            Judge(name, folder, source, "0");
        }

        foreach (string missing in new[] { FirstRecord, ReplacementRecord })
        {
            string folder = WriteRecords(root, source);
            File.Delete(Path.Combine(folder, missing));
            Judge("no " + missing, folder, source, "0");
        }

        string broken = WriteRecords(root, source);
        File.WriteAllText(Path.Combine(broken, FirstRecord), "{ \"mode\": ");
        Judge("half a record", broken, source, "0");
        Judge("exit code 1", WriteRecords(root, source), source, "1");
        Judge("stopped at the limit", WriteRecords(root, source), source, "$null");

        Dictionary<string, string> cases = PwshDriver.Cases(PwshDriver.Run(root, driver.ToString()));
        foreach ((string name, string outcome) in cases)
        {
            TestContext.WriteLine($"{name}: {outcome}");
        }

        List<string> wrong = [];
        void Expect(string name, int failures, params string[] words)
        {
            string outcome = cases.GetValueOrDefault(name, "no outcome");
            if (!outcome.StartsWith(failures + " / ", StringComparison.Ordinal) || words.Any(word => !outcome.Contains(word, StringComparison.Ordinal)))
            {
                wrong.Add($"{name}: {outcome}; expected {failures} failure(s) that say {string.Join(", ", words)}.");
            }
        }

        foreach (string form in new[] { RelaunchTarget.FromAppImage, RelaunchTarget.FromAppBundle, RelaunchTarget.FromProcessPath })
        {
            Expect("worked from " + form, 0);
        }

        foreach ((string name, string file, _, _, string says) in changes)
        {
            Expect(name, 1, file, says);
        }

        Expect("no " + FirstRecord, 1, FirstRecord, "is missing");
        Expect("no " + ReplacementRecord, 1, ReplacementRecord, "is missing");
        Expect("half a record", 1, FirstRecord, "is not JSON");
        Expect("exit code 1", 1, "exit code 1");
        Expect("stopped at the limit", 1, "did not end within its limit");
        Assert.HasCount(3 + changes.Length + 5, cases, "Every case has one outcome.");
        Assert.IsEmpty(wrong, string.Join("\n", wrong));
    }

    // Fails when the script does not start the program with the recovery
    // check's two arguments and a test root of its own, does not wait for the
    // restarted copy's record, ends with 0 after a check that failed, left no
    // second record or hung, or does not take the packed program and its form
    // from the row's record. The stand-in for the program is a small script
    // that writes the records RecoveryCheck.ToJson gave; where it works, it
    // writes the second one from a copy it starts, after it has ended itself,
    // as the program does.
    [TestMethod]
    public void TheScriptPassesAndFailsWithTheProgram()
    {
        string root = MakeRoot();
        string records = WriteRecords(root, RelaunchTarget.FromProcessPath);
        string bundled = WriteRecords(root, RelaunchTarget.FromAppBundle);
        string failed = Path.Combine(root, "failed.json");
        File.WriteAllText(failed, RecoveryCheck.ToJson(new RecoveryCheckRecord(RecoveryCheck.FirstRole, RelaunchTarget.FromProcessPath) { Error = "The restore did not go through: x" }));

        // The packed Mac form is a folder of plain files, so it can be made on
        // every system: the row's record names the bundle and its program.
        string programName = OperatingSystem.IsWindows() ? "PaperRouteTracker.cmd" : "PaperRouteTracker";
        string packed = Path.Combine(root, "packed");
        string bundle = Path.Combine(packed, "bundle", "PaperRoute Tracker Rehearsal.app", "Contents", "MacOS");
        Directory.CreateDirectory(bundle);
        File.WriteAllText(Path.Combine(packed, "row-osx-arm64.json"), JsonSerializer.Serialize(new { row = "osx-arm64", system = "macOS", version = "1.1.0-ci.7", title = "PaperRoute Tracker Rehearsal", program = programName, passed = true }));
        string standIn = WriteStandIn(Path.Combine(root, programName), root);
        WriteStandIn(Path.Combine(bundle, programName), root);

        StringBuilder driver = new();
        driver.AppendLine("$ErrorActionPreference = 'Stop'");
        driver.AppendLine(CultureInfo.InvariantCulture, $"$script = {PwshDriver.Quote(ScriptFile())}");
        driver.AppendLine("if (-not $IsWindows) { $env:DISPLAY = ':stand-in' }");
        void Run(string name, string action, string recordsFolder, string target, string waits)
        {
            string output = Path.Combine(root, "out-" + name.Replace(' ', '-'));
            driver.AppendLine(CultureInfo.InvariantCulture, $"$env:STANDIN_ACTION = {PwshDriver.Quote(action)}; $env:STANDIN_RECORDS = {PwshDriver.Quote(recordsFolder)}; $env:STANDIN_FAILED = {PwshDriver.Quote(failed)}");
            driver.AppendLine(CultureInfo.InvariantCulture, $"$global:LASTEXITCODE = -1; try {{ & $script {target} -Out {PwshDriver.Quote(output)} {waits} }} catch {{ \"threw $($_.Exception.Message)\" }}");
            driver.AppendLine(CultureInfo.InvariantCulture, $"$last = (Get-Content -LiteralPath {PwshDriver.Quote(Path.Combine(output, "summary.md"))}) -join ' / '; {PwshDriver.Quote("CASE " + name + " | exit ")} + $LASTEXITCODE + ' / ' + $last");
        }

        string program = "-Program " + PwshDriver.Quote(standIn);
        Run("works", "work", records, program, "");
        Run("works from a packed row", "work", bundled, "-PackedRow " + PwshDriver.Quote(packed), "");
        Run("runs in another form", "work", records, "-PackedRow " + PwshDriver.Quote(packed), "");
        Run("fails", "fail", records, program, "");
        Run("restarts nothing", "no restart", records, program, "-ReplacementSeconds 2");
        Run("hangs", "hang", records, program, "-FirstSeconds 4 -KillSeconds 3");
        string output = PwshDriver.Run(root, driver.ToString());
        TestContext.WriteLine(output);
        Dictionary<string, string> cases = PwshDriver.Cases(output);

        void Expect(string name, int exitCode, params string[] words)
        {
            StringAssert.StartsWith(cases[name], $"exit {exitCode} / ", $"{name}:\n{output}");
            foreach (string word in words)
            {
                StringAssert.Contains(cases[name], word, $"{name}:\n{output}");
            }
        }

        Expect("works", 0, "Passed: ", "3 manuscripts", $"startedFrom '{RelaunchTarget.FromProcessPath}'");
        Expect("works from a packed row", 0, "Passed: ", "osx-arm64 1.1.0-ci.7", $"startedFrom '{RelaunchTarget.FromAppBundle}'");
        Expect("runs in another form", 1, "Failed (2):", $"not '{RelaunchTarget.FromAppBundle}'");
        Expect("fails", 1, "exit code 1", "The restore did not go through: x", $"{ReplacementRecord} is missing");
        Expect("restarts nothing", 1, "Failed (1):", $"{ReplacementRecord} is missing");
        Expect("hangs", 1, "stopped at the limit");
        StringAssert.Contains(output, "::error title=Packed recovery check::", "A failure is annotated in the run.");

        // What the program was started with, and that nothing is left of the
        // test roots the script made.
        string[] starts = File.ReadAllLines(Path.Combine(root, "starts.txt"));
        Assert.HasCount(6, starts, output);
        foreach (string line in starts)
        {
            Match match = Regex.Match(line, $@"^--recovery-check\|(?<record>[^|]+)\|--test-root\|(?<root>[^|]+)\|there$");
            Assert.IsTrue(match.Success, $"The program was started as \"{line}\".");
            Assert.AreEqual(FirstRecord, Path.GetFileName(match.Groups["record"].Value));
            Assert.IsTrue(Path.GetFileName(match.Groups["root"].Value).StartsWith(TestRoot.Prefix, StringComparison.Ordinal), $"The test root is {match.Groups["root"].Value}.");
            Assert.IsFalse(Directory.Exists(match.Groups["root"].Value), $"The test root {match.Groups["root"].Value} is left.");
        }
    }

    // Fails when one of the three jobs that pack a row does not run the
    // recovery check from it, right after the starts it belongs to, runs it
    // from another program, keeps its records where no upload takes them, or
    // lets it fail without failing the job; on the Macs, whose steps only
    // report, the last step must count it. Also fails when the script's waits,
    // which must outlast the program's own limit, do not fit the steps'.
    [TestMethod]
    public void EveryPackedRowRunsTheRecoveryCheck()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(Workflow);
        string script = ReleaseMatrix.ReadRepositoryFile(ScriptPath);
        List<string> problems = Problems(workflow, script);
        Assert.IsEmpty(problems, string.Join("\n", problems));

        string Doctored(string from, string to)
        {
            StringAssert.Contains(workflow, from, $"build.yml holds no \"{from}\" to doctor.");
            return workflow.Replace(from, to, StringComparison.Ordinal);
        }

        const string Mac = "        if: steps.pack_mac.outcome == 'success'\n        continue-on-error: true\n        timeout-minutes: 6\n";
        (string What, string Workflow, string Script)[] faults =
        [
            .. s_calls.Select(call => ("no step in " + call.Job, Doctored($"      - name: {call.Step}\n", "      - name: Something else\n"), script)),
            .. s_calls.Select(call => ("another program in " + call.Job, Doctored(call.Run, call.Run.Replace("artifacts/packed-", "artifacts/published-", StringComparison.Ordinal)), script)),
            ("no display on Linux", Doctored("xvfb-run -a pwsh -NoProfile -File ./.github/scripts/Test-PackedRecovery.ps1", "pwsh -NoProfile -File ./.github/scripts/Test-PackedRecovery.ps1"), script),
            ("a Linux step that only reports", Doctored("        if: ${{ !cancelled() && steps.pack_linux.outcome == 'success' }}\n", "        if: ${{ !cancelled() && steps.pack_linux.outcome == 'success' }}\n        continue-on-error: true\n"), script),
            ("a Windows step that never runs", Doctored("        if: steps.pack_windows.outcome != 'skipped'\n        timeout-minutes: 6\n", "        if: steps.pack_windows.outcome == 'skipped'\n        timeout-minutes: 6\n"), script),
            ("Windows records nobody keeps", Doctored("            artifacts/packed-win-x64/recovery/\n", ""), script),
            ("a Mac outcome nobody counts", Doctored(MacJudgement, "Recovery check|success"), script),
            ("a Mac step that ends the job early", Doctored(Mac, Mac.Replace("        continue-on-error: true\n", "", StringComparison.Ordinal)), script),
            ("a shorter step", Doctored("        if: steps.pack_windows.outcome != 'skipped'\n        timeout-minutes: 6\n", "        if: steps.pack_windows.outcome != 'skipped'\n        timeout-minutes: 5\n"), script),
            ("a wait shorter than the program's own limit", workflow, script.Replace("$FirstSeconds = 255", "$FirstSeconds = 200", StringComparison.Ordinal)),
        ];
        foreach ((string what, string doctored, string doctoredScript) in faults)
        {
            Assert.IsFalse(doctored == workflow && doctoredScript == script, $"The copy with {what} was not changed.");
            Assert.IsNotEmpty(Problems(doctored, doctoredScript), $"{what} is not reported.");
        }
    }

    // The three calls: the job, the step, the step it comes after, when it
    // runs, and the line it runs.
    private static readonly (string Job, string Step, string After, string If, string Run)[] s_calls =
    [
        ("trial", "Restore a damaged library from the published Windows row and restart", "Judge the packed Windows row up to its start",
            "steps.pack_windows.outcome != 'skipped'",
            "./.github/scripts/Test-PackedRecovery.ps1 -Program \"$env:GITHUB_WORKSPACE/artifacts/packed-win-x64/publish/win-x64/PaperRouteTracker.exe\" -Out \"$env:GITHUB_WORKSPACE/artifacts/packed-win-x64/recovery\""),
        ("trial-linux", "Restore a damaged library from the packed AppImage and restart", "Start the restart and the example from the packed AppImage",
            "${{ !cancelled() && steps.pack_linux.outcome == 'success' }}",
            "xvfb-run -a pwsh -NoProfile -File ./.github/scripts/Test-PackedRecovery.ps1 -PackedRow \"$GITHUB_WORKSPACE/artifacts/packed-linux-x64\" -Out \"$GITHUB_WORKSPACE/TestResults/recovery\""),
        ("trial-macos", "Restore a damaged library from the packed Mac row and restart", "Restart the packed Mac row through open -n",
            "steps.pack_mac.outcome == 'success'",
            "./.github/scripts/Test-PackedRecovery.ps1 -PackedRow \"$env:GITHUB_WORKSPACE/artifacts/packed-${{ matrix.rid }}\" -Out \"$env:OUT/recovery\""),
    ];

    private const string MacJudgement = "${{ steps.pack_mac.outcome == 'success' && format('Recovery check from the packed app|{0}', steps.recovery_mac.outcome) || '' }}";

    private static List<string> Problems(string workflow, string script)
    {
        List<string> problems = [];
        int Seconds(string name) => int.Parse(Regex.Match(script, $@"\[int\] \${name} = (\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
        int first = Seconds("FirstSeconds");
        int waits = first + Seconds("KillSeconds") + Seconds("ReplacementSeconds");
        if (first <= RecoveryCheck.Limit.TotalSeconds)
        {
            problems.Add($"The script waits {first} s for a check that gives up by itself after {RecoveryCheck.Limit.TotalSeconds} s, so its own words would be lost.");
        }

        if (Seconds("ReplacementSeconds") <= HandOver.ReplacementLimit.TotalSeconds)
        {
            problems.Add($"The script waits {Seconds("ReplacementSeconds")} s for the restarted copy, no longer than the program itself does ({HandOver.ReplacementLimit.TotalSeconds} s).");
        }

        foreach ((string job, string name, string after, string condition, string run) in s_calls)
        {
            List<WorkflowStep> steps = WorkflowText.Steps(WorkflowText.Job(workflow, job));
            int at = steps.FindIndex(step => step.Name == name);
            if (at < 0)
            {
                problems.Add($"{job}: no step \"{name}\".");
                continue;
            }

            WorkflowStep step = steps[at];
            if (at == 0 || steps[at - 1].Name != after)
            {
                problems.Add($"{job}: \"{name}\" does not come right after \"{after}\".");
            }

            if (step.Value("if") != condition)
            {
                problems.Add($"{job}: \"{name}\" runs if \"{step.Value("if")}\", not if \"{condition}\".");
            }

            if (step.Value("run") != run)
            {
                problems.Add($"{job}: \"{name}\" runs \"{step.Value("run")}\", not \"{run}\".");
            }

            // PowerShell's own start, the reading of the source and the
            // outputs' last seconds take some of the step's time.
            if (waits + 20 > step.Minutes * 60)
            {
                problems.Add($"{job}: the script's waits of {waits} s and 20 s more do not fit the step's {step.Minutes} minutes.");
            }

            bool mac = job == "trial-macos";
            if (step.Value("continue-on-error") is not null != mac)
            {
                problems.Add(mac ? $"{job}: \"{name}\" ends the job before its summary (no continue-on-error)." : $"{job}: \"{name}\" may fail without failing the job.");
            }
        }

        List<WorkflowStep> windows = WorkflowText.Steps(WorkflowText.Job(workflow, "trial"));
        if (windows.Find(step => step.Name == "Upload the packed Windows row") is not { } upload || !upload.Lines.Contains("            artifacts/packed-win-x64/recovery/"))
        {
            problems.Add("trial: the upload of the packed row does not take the recovery check's records.");
        }

        List<WorkflowStep> macSteps = WorkflowText.Steps(WorkflowText.Job(workflow, "trial-macos"));
        if (macSteps.Count == 0 || macSteps[^1].Name != "Judge the build and the tests" || !macSteps[^1].Lines.Contains("            " + MacJudgement))
        {
            problems.Add("trial-macos: the last step does not count the recovery check.");
        }

        return problems;
    }

    // The two records of a check that worked, as the program writes them, in
    // a folder of their own.
    private static string WriteRecords(string root, string startedFrom)
    {
        string folder = Path.Combine(root, "records-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        var first = new RecoveryCheckRecord(RecoveryCheck.FirstRole, startedFrom)
        {
            PanelShown = true,
            Heading = "Your library could not be read",
            OffersRestore = true,
            DamagedFileUnchangedAtPanel = true,
            BackupManuscripts = RecoveryCheck.ExpectedManuscripts,
            Restored = true,
            DamagedFileKept = true,
            Restart = RecoveryCheck.HandedOver,
        };
        var second = new RecoveryCheckRecord(RecoveryCheck.ReplacementRole, startedFrom) { RestartedBy = 4242, Manuscripts = RecoveryCheck.ExpectedManuscripts };
        Assert.IsTrue(first.Passed && second.Passed, "The records to judge are not those of a check that passed.");
        File.WriteAllText(Path.Combine(folder, FirstRecord), RecoveryCheck.ToJson(first));
        File.WriteAllText(Path.Combine(folder, ReplacementRecord), RecoveryCheck.ToJson(second));
        return folder;
    }

    // The stand-in: a program the system can start, which runs stand-in.ps1
    // with the arguments it was given.
    private static string WriteStandIn(string path, string root)
    {
        string script = Path.Combine(root, "stand-in.ps1");
        File.WriteAllText(script, $$"""
            $ErrorActionPreference = 'Stop'
            if ($args[0] -eq 'second') {
                Start-Sleep -Milliseconds 500
                Copy-Item -LiteralPath $args[1] -Destination ($args[2] + '.part')
                Move-Item -LiteralPath ($args[2] + '.part') -Destination $args[2]
                exit 0
            }
            Add-Content -LiteralPath {{PwshDriver.Quote(Path.Combine(root, "starts.txt"))}} -Value (($args -join '|') + '|' + $(if (Test-Path -LiteralPath $args[3] -PathType Container) { 'there' } else { 'missing' }))
            'stand-in: ' + $env:STANDIN_ACTION
            if ($env:STANDIN_ACTION -eq 'hang') { Start-Sleep -Seconds 100 }
            if ($env:STANDIN_ACTION -eq 'fail') { Copy-Item -LiteralPath $env:STANDIN_FAILED -Destination $args[1]; exit 1 }
            Copy-Item -LiteralPath (Join-Path $env:STANDIN_RECORDS {{PwshDriver.Quote(FirstRecord)}}) -Destination $args[1]
            if ($env:STANDIN_ACTION -eq 'work') {
                $second = {{PwshDriver.Quote(ReplacementRecord)}}
                $start = [Diagnostics.ProcessStartInfo]::new('pwsh')
                foreach ($argument in '-NoProfile', '-File', $PSCommandPath, 'second', (Join-Path $env:STANDIN_RECORDS $second), (Join-Path (Split-Path $args[1]) $second)) { $start.ArgumentList.Add($argument) }
                $start.UseShellExecute = $false
                [void] [Diagnostics.Process]::Start($start)
            }
            exit 0
            """);
        if (OperatingSystem.IsWindows())
        {
            File.WriteAllText(path, $"@pwsh -NoProfile -File \"{script}\" %*\r\n@exit /b %ERRORLEVEL%\r\n");
        }
        else
        {
            File.WriteAllText(path, $"#!/bin/sh\nexec pwsh -NoProfile -File '{script}' \"$@\"\n");
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return path;
    }

    // The script's functions and the expected words, for its judging part.
    private static string Head() => $"""
        $ErrorActionPreference = 'Stop'
        . {PwshDriver.Quote(ScriptFile())}
        $expect = Get-RecoveryExpectations {PwshDriver.Quote(ReleaseMatrix.RepositoryRoot())}

        """;

    private static string ScriptFile() => Path.Combine(ReleaseMatrix.RepositoryRoot(), ScriptPath);

    private string MakeRoot()
    {
        string root = PwshDriver.MakeRoot();
        _roots.Add(root);
        return root;
    }
}
