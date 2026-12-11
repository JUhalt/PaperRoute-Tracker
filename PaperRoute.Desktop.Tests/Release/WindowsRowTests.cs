using System.Text.RegularExpressions;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests.Release;

// The Windows row in CI (build 22 / PK3) and the file dialog left out on the
// hosted Intel Mac (macOS design MC2, #451), as build.yml and the packing
// script hold them. Each test reads repository files only, so it runs the
// same on every system, and each check runs once more on doctored copies
// held in memory that must report the fault (its teeth). The script's lines
// are checked by its dry run in ManualCertification/Test-PackRules.ps1.
[TestClass]
public sealed partial class WindowsRowTests
{
    private const string Workflow = ".github/workflows/build.yml";
    private const string PackScript = ".github/scripts/Pack-PaperRoute.ps1";
    private const string RulesFile = ".github/scripts/ReleaseRules.psm1";
    private const string PlistTemplate = "packaging/macos/Info.plist.template";
    private const string WindowsWindowScript = ".github/scripts/Show-TrialWindowOnWindows.ps1";
    private const string PackStep = "Pack the Windows row, install it and start it in a window";
    private const string JudgeStep = "Judge the packed Windows row up to its start";
    private const string SetupStep = "Keep the Windows Setup";
    private const string UpdateStep = "Update N-1 to N in place from a local feed on Windows (report-only)";

    public TestContext TestContext { get; set; } = null!;

    // Fails when the required Windows job ("trial", whose name the branch
    // rule requires) does not pack win-x64 with the rehearsal identity, when
    // that pack can fail the job itself (its packed start is report-only),
    // when the judgement of the steps before the start is missing, can be
    // ignored or reads another row, or when the Setup is not kept 14 days.
    [TestMethod]
    public void TheWindowsJobPacksTheWindowsRowAndJudgesItUpToItsStart()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(Workflow);
        List<string> problems = PackProblems(workflow);
        Assert.IsEmpty(problems, "The Windows job must pack the Windows row and judge it up to its start: " + string.Join(" ", problems));
        TestContext.WriteLine("Steps of the Windows job: " + string.Join(" | ", Steps(Job(workflow, "trial")).Select(step => step.Name)));

        string pack = Step(Job(workflow, "trial"), PackStep);
        string judge = Step(Job(workflow, "trial"), JudgeStep);
        string setup = Step(Job(workflow, "trial"), SetupStep);
        (string What, string Workflow)[] faults =
        [
            ("no pack step", workflow.Replace($"      - name: {PackStep}\n", "      - name: Pack something else\n", StringComparison.Ordinal)),
            ("a pack of the Linux row", workflow.Replace(pack, pack.Replace("-Rid win-x64", "-Rid linux-x64", StringComparison.Ordinal), StringComparison.Ordinal)),
            ("a pack with the release identity", workflow.Replace(pack, pack.Replace("-Identity rehearsal", "-Identity release", StringComparison.Ordinal), StringComparison.Ordinal)),
            ("a pack whose report-only start fails the job", workflow.Replace(pack, pack.Replace("        continue-on-error: true\n", "", StringComparison.Ordinal), StringComparison.Ordinal)),
            ("no judgement", workflow.Replace($"      - name: {JudgeStep}\n", "      - name: Look at the record\n", StringComparison.Ordinal)),
            ("a judgement that cannot fail", workflow.Replace(judge, judge.Replace("        timeout-minutes: 1\n", "        continue-on-error: true\n        timeout-minutes: 1\n", StringComparison.Ordinal), StringComparison.Ordinal)),
            ("a judgement that never exits 1", workflow.Replace(judge, judge.Replace("if (-not $verdict.Passed) { exit 1 }", "if (-not $verdict.Passed) { Write-Host 'noted' }", StringComparison.Ordinal), StringComparison.Ordinal)),
            ("a judgement of another row", workflow.Replace(judge, judge.Replace("-Rid win-x64", "-Rid linux-x64", StringComparison.Ordinal), StringComparison.Ordinal)),
            ("a Setup kept 1 day", workflow.Replace(setup, setup.Replace("retention-days: 14", "retention-days: 1", StringComparison.Ordinal), StringComparison.Ordinal)),
            ("a Setup not kept", workflow.Replace(setup, setup.Replace("releases/*-Setup.exe", "releases/*.nupkg", StringComparison.Ordinal), StringComparison.Ordinal)),
        ];
        foreach ((string what, string doctored) in faults)
        {
            Assert.AreNotEqual(workflow, doctored, $"The doctored copy with {what} is the workflow itself.");
            Assert.IsNotEmpty(PackProblems(doctored), $"A workflow with {what} is not reported.");
        }
    }

    // Fails when U1's Windows update rehearsal can fail the job (it is
    // report-only until it has run green), when it does not install N-1
    // through its Setup and remove it again, when the update rehearsal
    // script still refuses Windows, or when it compares the place a Windows
    // copy started from with the program file and not with the install root.
    [TestMethod]
    public void TheWindowsUpdateRehearsalIsReportOnly()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(Workflow);
        string rehearsal = ReleaseMatrix.ReadRepositoryFile(".github/scripts/Test-UpdateRehearsal.ps1");
        Assert.IsEmpty(UpdateProblems(workflow, rehearsal), string.Join(" ", UpdateProblems(workflow, rehearsal)));

        string update = Step(Job(workflow, "trial"), UpdateStep);
        (string What, string Workflow, string Rehearsal)[] faults =
        [
            ("an update that fails the job", workflow.Replace(update, update.Replace("        continue-on-error: true\n", "", StringComparison.Ordinal), StringComparison.Ordinal), rehearsal),
            ("a rehearsal that is judged", workflow.Replace(update, update.Replace(" -ReportOnly", "", StringComparison.Ordinal), StringComparison.Ordinal), rehearsal),
            ("no Setup of N-1", workflow.Replace(update, update.Replace("-Setup.exe\", '--silent')", "-Setup.exe\", '--help')", StringComparison.Ordinal), StringComparison.Ordinal), rehearsal),
            ("no uninstall", workflow.Replace(update, update.Replace("'--uninstall --silent'", "'--help'", StringComparison.Ordinal), StringComparison.Ordinal), rehearsal),
            ("a rehearsal script that refuses Windows", workflow, rehearsal.Replace("elseif ($IsMacOS) { 'macOS' } else { 'Windows' }", "elseif ($IsMacOS) { 'macOS' } else { throw 'not on Windows' }", StringComparison.Ordinal)),
            ("a Windows copy's place compared with its program file", workflow, rehearsal.Replace("{ Get-WindowsInstallRoot $Program } else", "{ $Program } else", StringComparison.Ordinal)),
        ];
        foreach ((string what, string doctoredWorkflow, string doctoredRehearsal) in faults)
        {
            Assert.IsFalse(doctoredWorkflow == workflow && doctoredRehearsal == rehearsal, $"The doctored copy with {what} is the original.");
            Assert.IsNotEmpty(UpdateProblems(doctoredWorkflow, doctoredRehearsal), $"A workflow with {what} is not reported.");
        }
    }

    // Fails when the Windows job's limit is not the 40 minutes its build and
    // tests had plus its steps' limits, or when its comment's sum is not the
    // sum of those limits: a step that runs out of time must fail on its own
    // limit and name itself.
    [TestMethod]
    public void TheWindowsJobsLimitCommentIsTrue()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(Workflow);
        Assert.IsEmpty(LimitProblems(workflow), string.Join(" ", LimitProblems(workflow)));
        string job = Job(workflow, "trial");
        int sum = Steps(job).Sum(step => StepLimit(step.Body));
        TestContext.WriteLine($"The Windows job's steps' limits add up to {sum} minutes.");

        string update = Step(job, UpdateStep);
        (string What, string Workflow)[] faults =
        [
            ("a step's limit raised", workflow.Replace(update, update.Replace("timeout-minutes: 30", "timeout-minutes: 35", StringComparison.Ordinal), StringComparison.Ordinal)),
            ("a sum that is not the steps'", workflow.Replace($"({sum}\n    # minutes:", $"({sum + 1}\n    # minutes:", StringComparison.Ordinal)),
            ("a job limit that is not 40 plus the sum", workflow.Replace($"    timeout-minutes: {40 + sum}\n", $"    timeout-minutes: {40 + sum - 5}\n", StringComparison.Ordinal)),
        ];
        foreach ((string what, string doctored) in faults)
        {
            Assert.AreNotEqual(workflow, doctored, $"The doctored copy with {what} is the workflow itself.");
            Assert.IsNotEmpty(LimitProblems(doctored), $"A workflow with {what} is not reported.");
        }
    }

    // Fails when another row than GitHub's hosted Intel Mac has
    // skipFileDialog: true (every other row must still open its file dialog),
    // when the Intel row lacks it, or when a platform check start of the
    // macOS job does not pass it from the matrix (#451).
    [TestMethod]
    public void OnlyTheIntelMacRowLeavesTheFileDialogOut()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(Workflow);
        Assert.IsEmpty(SkipProblems(workflow), string.Join(" ", SkipProblems(workflow)));
        (string What, string Workflow)[] faults =
        [
            ("the Apple silicon row skipping it", workflow.Replace("            skipFileDialog: false\n", "            skipFileDialog: true\n", StringComparison.Ordinal)),
            ("the Intel row not skipping it", workflow.Replace("            skipFileDialog: true\n", "            skipFileDialog: false\n", StringComparison.Ordinal)),
            ("a platform check step that does not pass it", workflow.Replace("-Out \"$env:OUT\" -SkipFileDialog:$${{ matrix.skipFileDialog }}", "-Out \"$env:OUT\"", StringComparison.Ordinal)),
            ("a skip given to every row", workflow.Replace("-SkipFileDialog:$${{ matrix.skipFileDialog }}", "-SkipFileDialog", StringComparison.Ordinal)),
        ];
        foreach ((string what, string doctored) in faults)
        {
            Assert.AreNotEqual(workflow, doctored, $"The doctored copy with {what} is the workflow itself.");
            Assert.IsNotEmpty(SkipProblems(doctored), $"A workflow with {what} is not reported.");
        }
    }

    // Fails when Get-StepsBeforeThePackedStart, which says which steps of
    // the record the Windows job judges, differs from the packing script's
    // own steps before its packed start (a Mac row's three steps aside): a
    // new step there would go unjudged, or a renamed one be judged missing.
    [TestMethod]
    public void TheJudgedStepsAreThePackingScriptsStepsBeforeItsStart()
    {
        string script = ReleaseMatrix.ReadRepositoryFile(PackScript);
        string rules = ReleaseMatrix.ReadRepositoryFile(RulesFile);
        Assert.IsEmpty(JudgedStepProblems(script, rules), string.Join(" ", JudgedStepProblems(script, rules)));
        (string What, string Script)[] faults =
        [
            ("a new step before the start", script.Replace("Invoke-Step 'packed checks' {", "Invoke-Step 'feed upload' {\n}\nInvoke-Step 'packed checks' {", StringComparison.Ordinal)),
            ("a renamed step", script.Replace("Invoke-Step 'payload checks' {", "Invoke-Step 'publish checks' {", StringComparison.Ordinal)),
        ];
        foreach ((string what, string doctored) in faults)
        {
            Assert.AreNotEqual(script, doctored, $"The doctored copy with {what} is the script itself.");
            Assert.IsNotEmpty(JudgedStepProblems(doctored, rules), $"A packing script with {what} is not reported.");
        }
    }

    // Fails when the Mac bundle's Info.plist lacks the sentence macOS shows
    // before the app first reads ~/Documents (macOS design RD (a)), or when
    // the rules no longer require it.
    [TestMethod]
    public void TheMacBundleSaysWhyItOpensTheDocumentsFolder()
    {
        string template = ReleaseMatrix.ReadRepositoryFile(PlistTemplate);
        string rules = ReleaseMatrix.ReadRepositoryFile(RulesFile);
        Assert.IsEmpty(DocumentsProblems(template, rules), string.Join(" ", DocumentsProblems(template, rules)));
        (string What, string Template, string Rules)[] faults =
        [
            ("no key", DocumentsKey().Replace(template, ""), rules),
            ("an empty sentence", DocumentsKey().Replace(template, "<key>NSDocumentsFolderUsageDescription</key>\n\t<string></string>"), rules),
            ("rules that do not require it", template, rules.Replace(", 'NSDocumentsFolderUsageDescription')", ")", StringComparison.Ordinal)),
        ];
        foreach ((string what, string doctoredTemplate, string doctoredRules) in faults)
        {
            Assert.IsFalse(doctoredTemplate == template && doctoredRules == rules, $"The doctored copy with {what} is the original.");
            Assert.IsNotEmpty(DocumentsProblems(doctoredTemplate, doctoredRules), $"A template or rules with {what} are not reported.");
        }
    }

    // Fails when Show-TrialWindowOnWindows.ps1 starts the installed program
    // with arguments the program refuses (TrialOptions.TryParse: the window
    // check needs --example, and a refusal ends the start with exit code 2,
    // so the packed start could never pass), or when it reads a record's
    // field by member access, which strict mode turns into a throw when the
    // program left the field out (the platform check writes "error" only
    // when it broke, so every good run would fail).
    [TestMethod]
    public void TheWindowsWindowScriptStartsWhatTheProgramAcceptsAndReadsWhatItWrites()
    {
        string script = ReleaseMatrix.ReadRepositoryFile(WindowsWindowScript);
        Assert.IsEmpty(WindowScriptProblems(script), string.Join(" ", WindowScriptProblems(script)));
        (string What, string Script)[] faults =
        [
            ("a window check without --example", script.Replace("@('--example', '--window-check', $windowFile)", "@('--window-check', $windowFile)", StringComparison.Ordinal)),
            ("a platform check with --test-root", script.Replace("@('--platform-check', $platformFile)", "@('--platform-check', $platformFile, '--example', '--test-root', $windowFile)", StringComparison.Ordinal)),
            ("no window start", script.Replace("Start-Trial 'window' @(", "Start-Trial 'shown' @(", StringComparison.Ordinal)),
            ("the platform record's error read directly", script.Replace("if (Get-Field $platform 'error')", "if ($platform.error)", StringComparison.Ordinal)),
            ("a step's outcome read directly", script.Replace("$result = Get-Field $platform $step", "$result = $platform.$step", StringComparison.Ordinal)),
        ];
        foreach ((string what, string doctored) in faults)
        {
            Assert.AreNotEqual(script, doctored, $"The doctored copy with {what} is the script itself.");
            Assert.IsNotEmpty(WindowScriptProblems(doctored), $"A window script with {what} is not reported.");
        }
    }

    // The packing script runs under strict mode, where a script block's
    // result is nothing for no item and the bare item for one, and .Count on
    // either throws. The first CI run of the Windows row failed so: the
    // install passed, then counting the installed program's running copies
    // threw, in the packed start and again in the uninstall. A result that
    // is counted must be made a list where it is taken: @(& $block).
    [TestMethod]
    public void ThePackingScriptCountsABlocksResultOnlyAsAList()
    {
        string script = ReleaseMatrix.ReadRepositoryFile(PackScript);
        Assert.IsEmpty(BlockResultProblems(script), string.Join(" ", BlockResultProblems(script)));
        Assert.IsTrue(ListedBlockResult().IsMatch(script), "The packing script no longer takes a block's result as a list, so this test checks nothing.");
        (string What, string Script)[] faults =
        [
            ("the first count on a bare result", script.Replace("$copies = @(& $find)\r\n", "$copies = & $find\r\n", StringComparison.Ordinal).Replace("$copies = @(& $find)\n", "$copies = & $find\n", StringComparison.Ordinal)),
            ("the wait's count on a bare result", script.Replace("; $copies = @(& $find) }", "; $copies = & $find }", StringComparison.Ordinal)),
        ];
        foreach ((string what, string doctored) in faults)
        {
            Assert.AreNotEqual(script, doctored, $"The doctored copy with {what} is the script itself.");
            Assert.IsNotEmpty(BlockResultProblems(doctored), $"A packing script with {what} is not reported.");
        }
    }

    private static List<string> BlockResultProblems(string script)
    {
        List<string> problems = [];
        foreach (Match taken in BareBlockResult().Matches(script))
        {
            string name = taken.Groups["name"].Value;
            if (Regex.IsMatch(script, @"\$" + Regex.Escape(name) + @"\.Count\b"))
            {
                problems.Add($"{PackScript} takes '{taken.Value.Trim()}' and reads ${name}.Count; under strict mode that throws for no item and for one, so take it as @(& ...).");
            }
        }

        return problems;
    }

    private static List<string> WindowScriptProblems(string script)
    {
        List<string> problems = [];
        string record = Path.Combine(Path.GetTempPath(), "window-record.json");
        Dictionary<string, string> starts = [];
        foreach (Match start in TrialStart().Matches(script))
        {
            string[] arguments = [.. start.Groups["args"].Value.Split(',').Select(argument => argument.Trim()).Select(argument =>
                argument.StartsWith('$') ? record : argument.Trim('\''))];
            starts[start.Groups["tag"].Value] = string.Join(" ", arguments);
            if (!TrialOptions.TryParse(arguments, out TrialOptions? options, out string? error))
            {
                problems.Add($"The program refuses the '{start.Groups["tag"].Value}' start's arguments: {error}");
            }
            else if (start.Groups["tag"].Value == "window" && options.WindowCheckFile is null)
            {
                problems.Add("The 'window' start is not a window check.");
            }
            else if (start.Groups["tag"].Value == "platform" && options.PlatformCheckFile is null)
            {
                problems.Add("The 'platform' start is not a platform check.");
            }
        }

        foreach (string tag in new[] { "window", "platform" })
        {
            if (!starts.ContainsKey(tag))
            {
                problems.Add($"{WindowsWindowScript} has no '{tag}' start (Start-Trial '{tag}' @(...)).");
            }
        }

        foreach (Match read in RecordMemberRead().Matches(script))
        {
            problems.Add($"{WindowsWindowScript} reads '{read.Value}' by member access; under strict mode a field the program left out throws, so read it with Get-Field.");
        }

        return problems;
    }

    private static List<string> PackProblems(string workflow)
    {
        List<string> problems = [];
        string job = Job(workflow, "trial");
        if (!job.Contains("\n    name: Avalonia Board trial (Windows)\n", StringComparison.Ordinal))
        {
            problems.Add("The job 'trial' is not named \"Avalonia Board trial (Windows)\", the check the branch rule requires.");
        }

        string pack = Step(job, PackStep);
        if (pack.Length == 0)
        {
            problems.Add($"The Windows job has no step '{PackStep}'.");
        }
        else
        {
            if (!PackCall().IsMatch(pack))
            {
                problems.Add("The Windows pack step does not run Pack-PaperRoute.ps1 -Rid win-x64 -Mode ci -Identity rehearsal into artifacts/packed-win-x64.");
            }

            if (!pack.Contains("\n        id: pack_windows\n", StringComparison.Ordinal) || !pack.Contains("\n        continue-on-error: true\n", StringComparison.Ordinal))
            {
                problems.Add("The Windows pack step (id pack_windows) is not continue-on-error: its install, start and uninstall are report-only, and the next step judges the rest.");
            }
        }

        string judge = Step(job, JudgeStep);
        if (judge.Length == 0 || Index(job, JudgeStep) < Index(job, PackStep))
        {
            problems.Add($"The Windows job has no step '{JudgeStep}' after its pack.");
        }
        else if (judge.Contains("continue-on-error", StringComparison.Ordinal) ||
            !judge.Contains("\n        if: always() && steps.pack_windows.outcome != 'skipped'\n", StringComparison.Ordinal) ||
            !judge.Contains("$verdict = Get-PackRecordVerdict -Record $record -Rid win-x64\n", StringComparison.Ordinal) ||
            !judge.Contains("artifacts/packed-win-x64/row-win-x64.json", StringComparison.Ordinal) ||
            !judge.Contains("\n          if (-not $verdict.Passed) { exit 1 }\n", StringComparison.Ordinal))
        {
            problems.Add("The judgement step does not fail the job, after every pack that ran, when Get-PackRecordVerdict refuses row-win-x64.json.");
        }

        string setup = Step(job, SetupStep);
        if (!setup.Contains("path: artifacts/packed-win-x64/releases/*-Setup.exe\n", StringComparison.Ordinal) || !setup.Contains("retention-days: 14\n", StringComparison.Ordinal) ||
            !setup.Contains("uses: actions/upload-artifact@", StringComparison.Ordinal))
        {
            problems.Add("The Windows job does not keep the Setup as an artifact for 14 days.");
        }

        return problems;
    }

    private static List<string> UpdateProblems(string workflow, string rehearsal)
    {
        List<string> problems = [];
        string update = Step(Job(workflow, "trial"), UpdateStep);
        if (update.Length == 0)
        {
            problems.Add($"The Windows job has no step '{UpdateStep}'.");
            return problems;
        }

        if (!update.Contains("\n        continue-on-error: true\n", StringComparison.Ordinal) || !update.Contains(" -ReportOnly\n", StringComparison.Ordinal))
        {
            problems.Add("The Windows update rehearsal is not report-only (continue-on-error and -ReportOnly).");
        }

        // The package id and the channel the pack used, and so the Setup's
        // and the packages' names, come from the matrix as Pack-PaperRoute.ps1
        // reads them (RW2A gave the Windows Preview the channel win-x64-preview).
        foreach (string piece in new[] { "$id = (Get-ReleaseIdentity -Matrix $matrix -Identity rehearsal -Rid win-x64 -Track preview).packId\n", "$channel = Get-ReleaseChannel -Matrix $matrix -Rid win-x64 -Track preview\n", "-Setup.exe\", '--silent')","./.github/scripts/Test-UpdateRehearsal.ps1 -Program \"$installRoot\\current\\PaperRouteTracker.exe\"", "\\Update.exe\", '--uninstall --silent')", "-PublishDirectory $publish\n" })
        {
            if (!update.Contains(piece, StringComparison.Ordinal))
            {
                problems.Add($"The Windows update rehearsal lacks: {piece}");
            }
        }

        if (!rehearsal.Contains("$system = if ($IsLinux) { 'Linux' } elseif ($IsMacOS) { 'macOS' } else { 'Windows' }", StringComparison.Ordinal))
        {
            problems.Add("Test-UpdateRehearsal.ps1 does not run on Windows.");
        }

        // An installed copy on Windows names its install root as the place it
        // started from; compared with the program file, a good update is
        // reported as failed (the first run of the rehearsal on Windows).
        if (!rehearsal.Contains("$place = if ($System -ceq 'Windows') { Get-WindowsInstallRoot $Program } else { $Program }", StringComparison.Ordinal))
        {
            problems.Add("Test-UpdateRehearsal.ps1 does not compare a Windows copy's place with its install root.");
        }

        return problems;
    }

    private static List<string> LimitProblems(string workflow)
    {
        List<string> problems = [];
        string job = Job(workflow, "trial");
        int sum = Steps(job).Sum(step => StepLimit(step.Body));
        Match comment = LimitComment().Match(job);
        Match limit = JobLimit().Match(job);
        if (!comment.Success || int.Parse(comment.Groups["sum"].Value, System.Globalization.CultureInfo.InvariantCulture) != sum)
        {
            problems.Add($"The Windows job's comment does not give the sum of its steps' limits, {sum} minutes.");
        }

        if (!limit.Success || int.Parse(limit.Groups["limit"].Value, System.Globalization.CultureInfo.InvariantCulture) != 40 + sum)
        {
            problems.Add($"The Windows job's limit is not the 40 minutes of its build and tests plus its steps' {sum}, {40 + sum}.");
        }

        return problems;
    }

    private static List<string> SkipProblems(string workflow)
    {
        List<string> problems = [];
        string job = Job(workflow, "trial-macos");
        MatchCollection rows = MatrixRow().Matches(job);
        if (rows.Count != 2)
        {
            problems.Add($"The macOS job's matrix has {rows.Count} rows, not two.");
        }

        foreach (Match row in rows)
        {
            string body = row.Groups["body"].Value;
            bool intel = body.Contains("            runner: macos-26-intel\n", StringComparison.Ordinal);
            string want = intel ? "true" : "false";
            if (!body.Contains($"            skipFileDialog: {want}\n", StringComparison.Ordinal))
            {
                problems.Add($"The {row.Groups["machine"].Value.Trim()} row's skipFileDialog is not {want}.");
            }
        }

        if (!job.Contains("-Part PlatformCheck -Program \"$env:RUNNER_TEMP/board-trial/PaperRoute.Desktop\" -Out \"$env:OUT\" -SkipFileDialog:$${{ matrix.skipFileDialog }}\n", StringComparison.Ordinal))
        {
            problems.Add("The macOS job's platform check step does not pass -SkipFileDialog from the matrix.");
        }

        string code = string.Join("\n", job.Split('\n').Where(line => !line.TrimStart().StartsWith('#')));
        int passed = Regex.Matches(code, Regex.Escape("-SkipFileDialog:$${{ matrix.skipFileDialog }}")).Count;
        int named = Regex.Matches(code, "-SkipFileDialog").Count;
        if (passed != 4 || named != passed)
        {
            problems.Add($"The macOS job passes -SkipFileDialog {named} times, {passed} of them from the matrix; each of its four platform check starts (the trial's, the pack's and the update rehearsal's two packs) must pass it from the matrix.");
        }

        return problems;
    }

    private static List<string> JudgedStepProblems(string script, string rules)
    {
        List<string> problems = [];
        string[] scriptSteps = [.. AnyStep().Matches(script).Select(match => match.Groups["name"].Value)];
        int start = Array.IndexOf(scriptSteps, "packed start with a window");
        string[] macOnly = ["icon", "ad hoc signing", "Info.plist"];
        string[] before = start < 0 ? [] : [.. scriptSteps[..start].Where(name => !macOnly.Contains(name, StringComparer.Ordinal))];
        Match function = JudgedList().Match(rules);
        string[] judged = function.Success
            ? [.. Regex.Matches(function.Value, @"'(?<name>[^']+)'").Select(match => match.Groups["name"].Value).Where(name => !macOnly.Contains(name, StringComparer.Ordinal) && name != "macOS")]
            : [];
        if (!before.SequenceEqual(judged, StringComparer.Ordinal))
        {
            problems.Add($"Get-StepsBeforeThePackedStart judges '{string.Join(", ", judged)}', but the packing script's steps before its packed start are '{string.Join(", ", before)}'.");
        }

        return problems;
    }

    private static List<string> DocumentsProblems(string template, string rules)
    {
        List<string> problems = [];
        Match key = DocumentsKey().Match(template);
        if (!key.Success || key.Groups["text"].Value.Trim().Length < 20)
        {
            problems.Add($"{PlistTemplate} has no NSDocumentsFolderUsageDescription sentence.");
        }

        if (!rules.Contains("'NSAppleEventsUsageDescription', 'NSDocumentsFolderUsageDescription')", StringComparison.Ordinal))
        {
            problems.Add($"$InfoPlistKeys in {RulesFile} does not require NSDocumentsFolderUsageDescription.");
        }

        return problems;
    }

    // A job of the workflow: its lines from "  <name>:" to the next job.
    private static string Job(string workflow, string name)
    {
        Match match = Regex.Match(workflow, $@"(?ms)^  {Regex.Escape(name)}:\n(.*?)(?=^  [a-z][a-z-]*:\n|\z)");
        return match.Success ? "\n" + match.Groups[1].Value : "";
    }

    private static List<(string Name, string Body)> Steps(string job) =>
        [.. StepBlock().Matches(job).Select(match => (match.Groups["name"].Value, match.Value))];

    private static string Step(string job, string name) =>
        Steps(job).FirstOrDefault(step => step.Name == name).Body ?? "";

    private static int Index(string job, string name) => Steps(job).FindIndex(step => step.Name == name);

    private static int StepLimit(string step)
    {
        Match match = Regex.Match(step, @"(?m)^        timeout-minutes: (\d+)$");
        return match.Success ? int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
    }

    [GeneratedRegex(@"(?ms)^      - name: (?<name>[^\n]+)\n.*?(?=^      - name: |\z)")]
    private static partial Regex StepBlock();

    [GeneratedRegex(@"(?m)^          \./\.github/scripts/Pack-PaperRoute\.ps1 -Rid win-x64 -Mode ci -Identity rehearsal -Track preview `\n              -Version ""1\.1\.0-ci\.\$env:GITHUB_RUN_NUMBER"" -OutputDirectory ""\$env:GITHUB_WORKSPACE/artifacts/packed-win-x64""$")]
    private static partial Regex PackCall();

    [GeneratedRegex(@"the limits of the steps that have one added up \((?<sum>\d+)\n    # minutes:")]
    private static partial Regex LimitComment();

    [GeneratedRegex(@"(?m)^    timeout-minutes: (?<limit>\d+)$")]
    private static partial Regex JobLimit();

    [GeneratedRegex(@"(?ms)^          - machine: (?<machine>[^\n]+)\n(?<body>(?:^            [^\n]*\n)+)")]
    private static partial Regex MatrixRow();

    [GeneratedRegex(@"(?m)^\s*Invoke-Step '(?<name>[^']+)' \{")]
    private static partial Regex AnyStep();

    [GeneratedRegex(@"(?s)function Get-StepsBeforeThePackedStart \{.*?return \$steps\.ToArray\(\)")]
    private static partial Regex JudgedList();

    [GeneratedRegex(@"<key>NSDocumentsFolderUsageDescription</key>\s*<string>(?<text>[^<]*)</string>")]
    private static partial Regex DocumentsKey();

    [GeneratedRegex(@"Start-Trial '(?<tag>[a-z]+)' @\((?<args>[^)]*)\)")]
    private static partial Regex TrialStart();

    // A field of a record the program wrote, read as $record.x, $platform.x
    // or $result.x (or $platform.$step).
    [GeneratedRegex(@"\$(?:record|platform|result)\.\$?[A-Za-z]+")]
    private static partial Regex RecordMemberRead();

    // A script block's result taken bare into a variable: $name = & $block.
    [GeneratedRegex(@"\$(?<name>[A-Za-z]+) = & \$[A-Za-z]+")]
    private static partial Regex BareBlockResult();

    // The same taken as a list: $name = @(& $block).
    [GeneratedRegex(@"\$[A-Za-z]+ = @\(& \$[A-Za-z]+\)")]
    private static partial Regex ListedBlockResult();
}
