using System.Text.RegularExpressions;
using PaperRoute.Desktop.Tests.Release;

namespace PaperRoute.Desktop.Tests.Startup;

// Build 6 / A1 (start-up design, section 4): the required Linux trial job
// starts the packed AppImage itself, with the restart and the example, through
// .github/scripts/Test-AppImageStart.ps1. Only a CI run shows the AppImage
// start; this test reads build.yml as text, so that a later edit cannot drop
// the step, make it skip its work or stop it judging. Each check is run once
// more on a doctored copy held in memory that must report the fault (its
// teeth). The script's judging is checked on canned records by
// ManualCertification/Test-AppImageStartRecords.ps1, which also pins the
// report-only Mac step.
[TestClass]
public sealed partial class PackedStartStepTests
{
    private const string Workflow = ".github/workflows/build.yml";
    private const string Script = ".github/scripts/Test-AppImageStart.ps1";
    private const string Job = "trial-linux";
    private const string StepName = "Start the restart and the example from the packed AppImage";
    private const string PackStep = "Pack the Linux row and start it in a window";
    private const string UploadStep = "Upload the packed Linux row";
    private const string VelopackStep = "Show Velopack's log (report-only)";
    private const string ResultsStep = "Upload trial test results";
    private const string Condition = "if: steps.pack_linux.outcome == 'success'";
    private const string Call = "run: xvfb-run -a pwsh -NoProfile -File ./.github/scripts/Test-AppImageStart.ps1 " +
        "-PackedRow \"$GITHUB_WORKSPACE/artifacts/packed-linux-x64\" -Out \"$GITHUB_WORKSPACE/TestResults/appimage-start\"";

    public TestContext TestContext { get; set; } = null!;

    // Fails when the job has no such step, when it does not come after the
    // pack and its upload and before Velopack's log, when it runs on another
    // condition than the pack's success, may fail without failing the job,
    // has another limit than 5 minutes, or calls the script otherwise (not
    // under xvfb-run, another packed row, records outside TestResults, which
    // the results upload carries).
    [TestMethod]
    public void TheRequiredLinuxJobStartsThePackedAppImage()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(Workflow);
        List<string> problems = StepProblems(workflow);
        Assert.IsEmpty(problems, "The required Linux trial job must start the packed AppImage (build 6 / A1): " + string.Join(" ", problems));
        Assert.IsTrue(File.Exists(Path.Combine(ReleaseMatrix.RepositoryRoot(), Script)), $"{Script} is not in the repository.");
        TestContext.WriteLine($"{Job}'s steps: " + string.Join(" | ", StepNames(JobText(workflow, Job))));

        // Teeth: each fault, made in a copy, is reported.
        string step = StepText(JobText(workflow, Job), StepName);
        Assert.IsTrue(step.Contains(Condition, StringComparison.Ordinal) && step.Contains(Call, StringComparison.Ordinal), "The step has no condition and call to doctor.");
        string Doctored(string from, string to) => workflow.Replace(from, to, StringComparison.Ordinal);
        (string What, string Workflow)[] faults =
        [
            ("the step dropped", Doctored("      - name: " + StepName + "\n", "      - name: Something else\n")),
            ("the step run always", Doctored("        " + Condition + "\n        timeout-minutes: 5\n", "        if: always()\n        timeout-minutes: 5\n")),
            ("the step without a condition", Doctored("        " + Condition + "\n        timeout-minutes: 5\n", "        timeout-minutes: 5\n")),
            ("the step made report-only", Doctored("        " + Condition + "\n", "        " + Condition + "\n        continue-on-error: true\n")),
            ("another limit", Doctored("        " + Condition + "\n        timeout-minutes: 5\n", "        " + Condition + "\n        timeout-minutes: 30\n")),
            ("no display", Doctored(Call, Call.Replace("xvfb-run -a ", "", StringComparison.Ordinal))),
            ("records outside the results upload", Doctored(Call, Call.Replace("TestResults/appimage-start", "appimage-start", StringComparison.Ordinal))),
            ("another script", Doctored(Call, Call.Replace("Test-AppImageStart.ps1", "Show-TrialWindowOnLinux.ps1", StringComparison.Ordinal))),
            ("the pack step's id changed", Doctored("        id: pack_linux\n", "        id: pack_linux_row\n")),
            ("the step before the pack", MoveBefore(workflow, StepName, PackStep)),
        ];
        foreach ((string what, string doctored) in faults)
        {
            Assert.AreNotEqual(workflow, doctored, $"The copy with {what} was not changed.");
            Assert.IsNotEmpty(StepProblems(doctored), $"{what} is not reported.");
        }
    }

    // The problems of the step in a workflow's text.
    private static List<string> StepProblems(string workflow)
    {
        var problems = new List<string>();
        string job = JobText(workflow, Job);
        if (job.Length == 0)
        {
            problems.Add($"build.yml has no job {Job}.");
            return problems;
        }

        if (Regex.IsMatch(job, @"^    continue-on-error:", RegexOptions.Multiline))
        {
            problems.Add($"The job {Job} may fail without failing the run.");
        }

        List<string> names = StepNames(job);
        int at = names.IndexOf(StepName);
        if (at < 0)
        {
            problems.Add($"The job {Job} has no step \"{StepName}\".");
            return problems;
        }

        foreach (string before in new[] { PackStep, UploadStep })
        {
            int index = names.IndexOf(before);
            if (index < 0 || index > at)
            {
                problems.Add($"The step does not come after \"{before}\".");
            }
        }

        foreach (string after in new[] { VelopackStep, ResultsStep })
        {
            int index = names.IndexOf(after);
            if (index < 0 || index < at)
            {
                problems.Add($"The step does not come before \"{after}\".");
            }
        }

        string pack = StepText(job, PackStep);
        if (!Regex.IsMatch(pack, @"^        id: pack_linux\s*$", RegexOptions.Multiline))
        {
            problems.Add($"\"{PackStep}\" has no id pack_linux, which the step's condition reads.");
        }

        if (!Regex.IsMatch(StepText(job, ResultsStep), @"^          path: TestResults/\s*$", RegexOptions.Multiline))
        {
            problems.Add($"\"{ResultsStep}\" does not carry TestResults/, where the step writes its records.");
        }

        string step = StepText(job, StepName);
        string[] lines = [.. step.Split('\n').Select(line => line.TrimEnd())];
        if (!lines.Contains("        " + Condition))
        {
            problems.Add($"The step does not run exactly when the pack succeeded ({Condition}).");
        }

        if (lines.Any(line => line.TrimStart().StartsWith("continue-on-error:", StringComparison.Ordinal)))
        {
            problems.Add("The step may fail without failing the job, which is a required check.");
        }

        if (!lines.Contains("        timeout-minutes: 5"))
        {
            problems.Add("The step's limit is not 5 minutes.");
        }

        if (!lines.Contains("        " + Call))
        {
            problems.Add($"The step does not call the script as \"{Call}\".");
        }

        return problems;
    }

    // A job's text: from the line after "  <id>:" to the next job.
    private static string JobText(string workflow, string id)
    {
        Match match = Regex.Match(workflow, $@"^  {Regex.Escape(id)}:\n(.*?)(?=^  [a-z][a-z-]*:\n|\z)", RegexOptions.Multiline | RegexOptions.Singleline);
        return match.Success ? match.Groups[1].Value : string.Empty;
    }

    private static List<string> StepNames(string job) =>
        [.. StepNameLine().Matches(job).Select(match => match.Groups[1].Value.TrimEnd())];

    // A step's text: from the line after its name to the next step.
    private static string StepText(string job, string name)
    {
        Match match = Regex.Match(job, $@"^      - name: {Regex.Escape(name)}\s*\n(.*?)(?=^      - name: |\z)", RegexOptions.Multiline | RegexOptions.Singleline);
        return match.Success ? match.Groups[1].Value : string.Empty;
    }

    // The workflow with one step of the job moved right before another.
    private static string MoveBefore(string workflow, string moved, string before)
    {
        string job = JobText(workflow, Job);
        string movedText = "      - name: " + moved + "\n" + StepText(job, moved);
        string withoutMoved = job.Replace(movedText, string.Empty, StringComparison.Ordinal);
        string marker = "      - name: " + before + "\n";
        int at = withoutMoved.IndexOf(marker, StringComparison.Ordinal);
        return at < 0 ? workflow : workflow.Replace(job, withoutMoved.Insert(at, movedText), StringComparison.Ordinal);
    }

    [GeneratedRegex(@"^      - name: (.+)$", RegexOptions.Multiline)]
    private static partial Regex StepNameLine();
}
