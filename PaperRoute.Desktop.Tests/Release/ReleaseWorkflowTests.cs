using System.Text.RegularExpressions;

namespace PaperRoute.Desktop.Tests.Release;

// The release workflow, read as text (release design 2.6, 4 and 5.1, build 22
// / RW1 and RW2A): a prepare job, then one build job per row of the matrix.
// RW1 moved the first tests here from PaperRoute.Tests/RepositoryDocsTests.vb,
// which runs on Windows only, so they run on all four runners; RW2A adds the
// job shape's. Pull requests never run release.yml, and a release tag can be
// neither moved nor deleted, so a check dropped or moved later would
// otherwise show only on a real tag, or in a run nobody meant to start. Each
// test reads repository files only, so it runs the same on every system and
// is skipped on none. Each check is a function that lists what is wrong, and
// each of its assertions is run once more on a doctored copy held in memory
// that must report that fault in that assertion's words (its teeth).
[TestClass]
public sealed partial class ReleaseWorkflowTests
{
    private const string ReleaseWorkflow = ".github/workflows/release.yml";
    private const string BuildWorkflow = ".github/workflows/build.yml";
    private const string TagScript = ".github/scripts/Assert-ReleaseTagBranch.ps1";
    private const string StepPrefix = "      - name: ";
    private const string TagCheckCall = "./.github/scripts/Assert-ReleaseTagBranch.ps1 -Tag $env:GITHUB_REF_NAME -Commit $env:GITHUB_SHA";
    private const string TagCheckTestsRun = "run: ./ManualCertification/Test-ReleaseTagChecks.ps1 -RunName ci";

    // prepare's one condition, as its line reads: a pushed v tag or a
    // rehearsal started by hand (release design 2.6).
    private const string PrepareCondition = "    if: (github.event_name == 'push' && startsWith(github.ref, 'refs/tags/v')) || github.event_name == 'workflow_dispatch'";

    // A step's condition that it runs for a pushed v tag only.
    private const string TagRunCondition = "github.event_name == 'push' && startsWith(github.ref, 'refs/tags/v')";

    // The metadata step, after which no step reads the ref's name, and the
    // publish step (RW2B), whose comparison may.
    private const string MetadataStep = "Resolve release metadata";
    private const string PublishStep = "Publish the verified release";

    // A build job's runner and rows, both from the matrix through prepare.
    private const string MatrixRunner = "${{ matrix.runner }}";
    private const string MatrixInclude = "include: ${{ fromJSON(needs.prepare.outputs.rows) }}";

    // The Windows display step and its condition.
    private const string DisplayCall = "./.github/scripts/Set-RunnerDisplay.ps1";
    private const string WindowsOnly = "if: runner.os == 'Windows'";

    // The test projects every build job runs through Invoke-RowTests.ps1.
    private static readonly string[] RowTestProjects =
    [
        "PaperRoute.Core.Tests/PaperRoute.Core.Tests.vbproj",
        "PaperRoute.Desktop.Tests/PaperRoute.Desktop.Tests.csproj",
    ];

    // The words of each assertion, which a doctored copy must bring back.
    private const string NoStepAfterTheCheck = "release.yml has a step after the tag check.";
    private const string CheckoutFirst = "The checkout is release.yml's first step.";
    private const string CheckRightAfter = "The tag check comes right after the checkout, before any other step.";
    private const string CheckRunsTheScript = "The tag check runs the script on the pushed tag.";
    private const string CheckRunsOrSays = "The tag check runs or says: ";
    private const string CiRunsTheChecksTests = "CI runs the tag check's tests.";
    private const string TriggersUnderOn = "release.yml has its triggers under \"on:\".";
    private const string TriggersAreTheDesigns = "release.yml starts for a pushed v tag, or by hand with the design's three inputs, their choices and their defaults.";
    private const string EachInputDescribed = "Each of the three inputs says what it is for.";

    // What the tag check's script must run or say.
    private static readonly string[] TagScriptLines =
    [
        "$releaseBranches = @{ '1.0' = 'release/v1.0.x' }",
        "foreach ($branch in $branches)",
        "git merge-base --is-ancestor $sha \"refs/remotes/$Remote/$branch\"",
        "Release tag '$Tag' is at $sha, which is not on $($branches -join ' or ').",
    ];

    // Every line of release.yml's triggers but comments and the inputs'
    // descriptions.
    private static readonly string[] ExpectedTriggers =
    [
        "  push:",
        "    tags:",
        "      - 'v*'",
        "  workflow_dispatch:",
        "    inputs:",
        "      track:",
        "        type: choice",
        "        options:",
        "          - preview",
        "          - stable",
        "        default: preview",
        "      identity:",
        "        type: choice",
        "        options:",
        "          - rehearsal",
        "          - release",
        "        default: rehearsal",
        "      keep_draft:",
        "        type: boolean",
        "        default: false",
    ];

    public TestContext TestContext { get; set; } = null!;

    // #44, the maintainer's decision 5 of November 2, 2026: release.yml
    // refuses a tag whose commit is not on master, before it sets up, builds,
    // packs, uploads or publishes anything. Their decision of November 21 lets
    // a 1.0 patch come from release/v1.0.x, and no other branch is named. CI
    // runs the script's own tests (Test-ReleaseTagChecks.ps1). Fails when the
    // first job's first step is not the checkout, or its second is not the tag
    // check with today's arguments (today's file has one job; RW2 names it
    // prepare), when the script no longer runs or says the lines it is held
    // to, or when build.yml no longer runs the check's tests. Moved from
    // RepositoryDocsTests.TheReleaseWorkflowRefusesATagNotOnMasterBeforeItBuilds.
    [TestMethod]
    public void ThePrepareJobChecksTheTagFirst()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(ReleaseWorkflow);
        string script = ReleaseMatrix.ReadRepositoryFile(TagScript);
        string build = ReleaseMatrix.ReadRepositoryFile(BuildWorkflow);

        List<string> problems = TagCheckProblems(workflow, script, build);
        Assert.IsEmpty(problems, string.Join(" ", problems));
        int doctored = AssertTagCheckTeeth(workflow, script, build);

        // The teeth hold on any file the check passes, not only on today's
        // text: here the third step renamed and the call in a block.
        string[] lines = workflow.Split('\n');
        List<int> steps = StepLines(lines);
        int call = TagCheckCallLine(lines, steps);
        string written = WithLines(
            WithLines(lines, steps[2], 1, StepPrefix + "A third step named another way").Split('\n'),
            call, 1, "        run: |", "          " + TagCheckCall);
        List<string> writtenProblems = TagCheckProblems(written, script, build);
        Assert.IsEmpty(writtenProblems, "Written another way: " + string.Join(" ", writtenProblems));
        AssertTagCheckTeeth(written, script, build);

        TestContext.WriteLine($"release.yml's tag check and its {TagScriptLines.Length} script lines held; {doctored} doctored copies reported.");
    }

    // #437, the release design's RW0 and 2.6: release.yml runs for a pushed v
    // tag, or by hand as a rehearsal, and for nothing else; every job but
    // prepare waits for prepare, so nothing is built, packed or uploaded
    // before the tag check, the metadata and the draft guards have passed.
    // Fails when prepare is not the first job, has no condition of its own,
    // another, or more than one; when another job does not need prepare, or
    // runs even when prepare did not pass (always(), cancelled(), failure());
    // or when a line sits where a job's name does and is not a plain name.
    // Replaces RW0's TheReleaseWorkflowsJobsRunOnlyForAPushedVersionTag, whose
    // rule (no job runs by hand) the rehearsals end.
    [TestMethod]
    public void TheReleaseWorkflowsJobsRunOnlyForAVersionTagOrARehearsal()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(ReleaseWorkflow);

        List<string> jobs = [];
        List<string> problems = JobConditionProblems(workflow, jobs);
        Assert.AreEqual(string.Empty, string.Join(" ", problems), "Every job of release.yml runs only for a pushed v tag or a rehearsal, after prepare.");
        Assert.IsNotEmpty(jobs, "release.yml's jobs were read.");
        TestContext.WriteLine("release.yml's jobs: " + string.Join(", ", jobs));

        string[] lines = workflow.Split('\n');
        List<WorkflowJob> read = Jobs(lines, []);
        WorkflowJob prepare = read[0];
        WorkflowJob other = read[^1];
        int condition = JobLine(lines, prepare, "if");
        int needs = JobLine(lines, other, "needs");
        int jobsLine = Array.IndexOf(lines, "jobs:");
        string[] another = ["  another:", "    runs-on: windows-latest", "    steps:", "      - run: echo"];
        Dictionary<string, string> doctored = new(StringComparer.Ordinal)
        {
            ["no condition on prepare"] = WithLines(lines, condition, 1),
            ["prepare for any push"] = WithLines(lines, condition, 1, "    if: github.event_name == 'push'"),
            ["prepare for a pull request too"] = WithLines(lines, condition, 1, lines[condition].TrimEnd() + " || github.event_name == 'pull_request'"),
            ["the condition on a step"] = WithLines(lines, condition, 1, "    " + lines[condition]),
            ["two conditions on prepare"] = WithLines(lines, condition + 1, 0, "    if: always()"),
            ["a job that does not need prepare"] = WithLines(lines, needs, 1),
            ["a job that needs another job"] = WithLines(lines, needs, 1, "    needs: other"),
            ["a job that runs always"] = WithLines(lines, needs + 1, 0, "    if: always()"),
            ["a job that runs when prepare failed"] = WithLines(lines, needs + 1, 0, "    if: ${{ !cancelled() }}"),
            ["a second job without needs"] = WithLines(lines, lines.Length, 0, another),
            ["a job before prepare"] = WithLines(lines, jobsLine + 1, 0, [another[0], "    needs: prepare", .. another[1..]]),
            ["a job whose name line is not plain"] = WithLines(lines, lines.Length, 0, ["  another: # as a rehearsal", "    needs: prepare", .. another[1..]]),
            ["no job under the jobs line"] = string.Join('\n', lines[..(jobsLine + 1)]) + "\n",
            ["the jobs line written another way"] = WithLines(lines, jobsLine, 1, "jobs: # every job"),
        };
        foreach ((string name, string text) in doctored)
        {
            Assert.AreNotEqual(workflow, text, "The file was doctored: " + name);
            Assert.IsNotEmpty(JobConditionProblems(text, []), "Not reported: " + name);
        }

        // Written another way: prepare's condition ends in spaces, and a job
        // needs prepare in a list.
        string written = WithLines(WithLines(lines, condition, 1, lines[condition] + "  ").Split('\n'), needs, 1, "    needs: [prepare]");
        Assert.AreEqual(string.Empty, string.Join(" ", JobConditionProblems(written, [])), "Written another way.");
    }

    // The release design's 5.1 and RW2: the release workflow takes its rows
    // from packaging/release-matrix.json. Fails when release.yml names a
    // row's runtime, runner or channel, or a package id of the matrix (the
    // release, rehearsal and Windows Preview ids), outside its triggers and
    // comments; when it passes --channel, --packId, --packTitle or --runtime
    // itself (Pack-PaperRoute.ps1 does, from the matrix; this also keeps out
    // the channels "stable" and "preview", which are track names too); or when
    // no build job runs on the matrix's runner with prepare's rows. A runner
    // may stand on a job's own runs-on line of a job that is not a build job:
    // prepare runs on windows-latest by the design (2.6).
    [TestMethod]
    public void TheReleaseWorkflowTakesItsRowsFromTheMatrix()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(ReleaseWorkflow);
        ReleaseMatrix matrix = ReleaseMatrix.Load();
        List<(string Kind, string Value)> literals = MatrixLiterals(matrix);
        List<string> problems = MatrixLiteralProblems(workflow, literals);
        Assert.IsEmpty(problems, string.Join(" ", problems));
        TestContext.WriteLine($"release.yml names none of the matrix's {literals.Count} literals: " + string.Join(", ", literals.Select(literal => literal.Value)));

        string[] lines = workflow.Split('\n');
        WorkflowJob build = Jobs(lines, []).First(job => JobValue(lines, job, "runs-on") == MatrixRunner);
        int end = build.End;
        string[] Inserted(string run) => [StepPrefix + "Inserted step", "        run: " + run];
        ReleaseIdentity windowsPreview = matrix.Rows.Select(row => row.PreviewIdentity).OfType<ReleaseIdentity>().First();
        (string Name, string Text)[] doctored =
        [
            ("a runtime", WithLines(lines, end, 0, Inserted("echo " + matrix.Rows[^1].Rid))),
            ("a runner in a step", WithLines(lines, end, 0, Inserted("echo " + matrix.Rows[^1].Runner))),
            ("a channel", WithLines(lines, end, 0, Inserted("echo " + matrix.Rows[1].Preview))),
            ("the release id", WithLines(lines, end, 0, Inserted("echo " + matrix.Release.PackId))),
            ("the Windows Preview's id", WithLines(lines, end, 0, Inserted("echo " + windowsPreview.PackId))),
            ("a --channel option", WithLines(lines, end, 0, Inserted("./pack.ps1 --channel stable"))),
            ("the build job on a runner of its own", WithLines(lines, JobLine(lines, build, "runs-on"), 1, "    runs-on: " + matrix.Rows[0].Runner)),
            ("the rows written out", string.Join('\n', lines.Select(line => line.Trim() == MatrixInclude ? line.Replace(MatrixInclude, "include: [{ rid: x }]", StringComparison.Ordinal) : line))),
        ];
        foreach ((string name, string text) in doctored)
        {
            Assert.AreNotEqual(workflow, text, "The file was doctored: " + name);
            Assert.IsNotEmpty(MatrixLiteralProblems(text, literals), "Not reported: " + name);
        }

        // A comment may name them.
        Assert.IsEmpty(MatrixLiteralProblems(WithLines(lines, end, 0, "      # " + matrix.Rows[^1].Rid + " on " + matrix.Rows[^1].Runner), literals), "A comment is reported.");
    }

    // The release design's 2.6 (the critic's M2): only three places read the
    // ref's name (the branch check, the metadata step, and the publish step's
    // comparison, which comes with RW2B), because in a rehearsal it is the
    // branch's name. Fails when release.yml has no metadata step, when a line
    // after it (in prepare's later steps or in any later job) reads
    // GITHUB_REF_NAME or github.ref_name outside a comment and outside the
    // publish step, or when a step passes --verify-tag without the condition
    // that the run is a pushed v tag.
    [TestMethod]
    public void NoStepAfterPrepareReadsTheRefName()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(ReleaseWorkflow);
        List<string> problems = RefNameProblems(workflow);
        Assert.IsEmpty(problems, string.Join(" ", problems));

        string[] lines = workflow.Split('\n');
        List<int> steps = StepLines(lines);
        int meta = steps.First(index => StepName(lines[index]) == MetadataStep);
        int afterMeta = steps.First(index => index > meta);
        (string Name, string Text)[] doctored =
        [
            ("prepare's next step reading the variable", WithLines(lines, afterMeta, 0, StepPrefix + "Inserted step", "        run: echo $env:GITHUB_REF_NAME")),
            ("a later job's step reading the expression", WithLines(lines, lines.Length, 0, StepPrefix + "Inserted step", "        run: echo ${{ github.ref_name }}")),
            ("a later job's env reading it", WithLines(lines, lines.Length, 0, StepPrefix + "Inserted step", "        env:", "          TAG: ${{ github.REF_NAME }}", "        run: echo")),
            ("--verify-tag without a condition", WithLines(lines, lines.Length, 0, StepPrefix + "Inserted step", "        run: gh release create x --verify-tag")),
            ("--verify-tag on any push", WithLines(lines, lines.Length, 0, StepPrefix + "Inserted step", "        if: github.event_name == 'push'", "        run: gh release create x --verify-tag")),
            ("--verify-tag on a tag or a rehearsal", WithLines(lines, lines.Length, 0, StepPrefix + "Inserted step", "        if: " + TagRunCondition + " || github.event_name == 'workflow_dispatch'", "        run: gh release create x --verify-tag")),
            ("no metadata step", WithLines(lines, meta, 1, StepPrefix + "Resolve the metadata another way")),
        ];
        foreach ((string name, string text) in doctored)
        {
            Assert.AreNotEqual(workflow, text, "The file was doctored: " + name);
            Assert.IsNotEmpty(RefNameProblems(text), "Not reported: " + name);
        }

        // Allowed: a comment, the publish step's comparison, and --verify-tag
        // on a tag run.
        string allowed = WithLines(lines, lines.Length, 0,
            "      # The publish step compares the draft's tag with GITHUB_REF_NAME.",
            StepPrefix + PublishStep, "        if: " + TagRunCondition, "        run: if ('${{ steps.x.outputs.tag }}' -cne $env:GITHUB_REF_NAME) { exit 1 }",
            StepPrefix + "Attach the documents", "        if: " + TagRunCondition, "        run: gh release upload x --verify-tag");
        Assert.IsEmpty(RefNameProblems(allowed), "Allowed lines are reported: " + string.Join(" ", RefNameProblems(allowed)));
    }

    // The release design's 2.6 (the critic's S10) and RT1: each build job
    // tests its row as CI does, through Invoke-RowTests.ps1, for both test
    // projects, and on Windows gives the runner its display first. Fails when
    // no job runs on the matrix's runner, when a build job does not call the
    // script for a test project with the row's own runtime, runs dotnet test
    // itself, or has no display step before its first test step that runs on
    // Windows only.
    [TestMethod]
    public void EveryReleaseBuildJobRunsTheRowTestScript()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(ReleaseWorkflow);
        List<string> problems = RowTestProblems(workflow);
        Assert.IsEmpty(problems, string.Join(" ", problems));

        string[] lines = workflow.Split('\n');
        WorkflowJob build = Jobs(lines, []).First(job => JobValue(lines, job, "runs-on") == MatrixRunner);
        List<int> steps = [.. StepLines(lines).Where(index => index > build.Start && index < build.End)];
        int StepWith(string text) => steps.First(index => StepText(lines, index, build.End).Contains(text, StringComparison.Ordinal));
        int StepEnd(int step) => steps.FirstOrDefault(index => index > step, build.End);
        int core = StepWith(RowTestCall(RowTestProjects[0]));
        int desktop = StepWith(RowTestCall(RowTestProjects[1]));
        int display = StepWith(DisplayCall);
        string[] displayStep = lines[display..StepEnd(display)];
        (string Name, string Text)[] doctored =
        [
            ("no core tests", WithLines(lines, core, StepEnd(core) - core)),
            ("the Desktop tests for a runtime written out", string.Join('\n', lines.Select((line, index) => index >= desktop && index < StepEnd(desktop) ? line.Replace("-Rid ${{ matrix.rid }}", "-Rid win-x64", StringComparison.Ordinal) : line))),
            ("dotnet test run by the job itself", WithLines(lines, build.End, 0, StepPrefix + "Inserted step", "        run: dotnet test PaperRoute.Desktop.Tests/PaperRoute.Desktop.Tests.csproj")),
            ("no display step", WithLines(lines, display, displayStep.Length)),
            ("the display after the tests", WithLines(WithLines(lines, build.End, 0, displayStep).Split('\n'), display, displayStep.Length)),
            ("a display on every system", string.Join('\n', lines.Select((line, index) => index >= display && index < StepEnd(display) && line.Trim() == WindowsOnly ? "        if: always()" : line))),
            ("no build job", string.Join('\n', lines.Select(line => line.TrimEnd() == "    runs-on: " + MatrixRunner ? "    runs-on: windows-latest" : line))),
        ];
        foreach ((string name, string text) in doctored)
        {
            Assert.AreNotEqual(workflow, text, "The file was doctored: " + name);
            Assert.IsNotEmpty(RowTestProblems(text), "Not reported: " + name);
        }
    }

    // #437, RW0, the release design's part 2.6: the hand-started trigger
    // carries the three inputs the rehearsals will read, with the choices the
    // design names, and each defaults to the careful one: Preview, the
    // rehearsal's own identity, and no draft kept. The tag trigger stays as it
    // was. Comments and the inputs' descriptions are set aside; every other
    // line of the triggers is pinned, so an input or a trigger added later is
    // a change someone has to make here too. Moved whole from
    // RepositoryDocsTests.TheReleaseWorkflowsHandStartedInputsAreTheDesigns.
    [TestMethod]
    public void TheReleaseWorkflowsHandStartedInputsAreTheDesigns()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(ReleaseWorkflow);

        List<string> problems = TriggerProblems(workflow);
        Assert.IsEmpty(problems, string.Join(" ", problems));
        AssertTriggerTeeth(workflow);

        // The teeth hold on any file the check passes, not only on today's
        // text: here every description says something else, and the pinned
        // lines end in spaces, which the check sets aside.
        string[] lines = workflow.Split('\n');
        int on = Array.IndexOf(lines, "on:");
        string[] written = [.. lines.Select((line, index) =>
            index <= on || index >= SectionEnd(lines, on) || line.Trim().Length == 0 || line.TrimStart().StartsWith('#')
                ? line
                : line.TrimStart().StartsWith("description:", StringComparison.Ordinal)
                    ? Indent(line) + "description: 'Said another way'"
                    : line.TrimEnd() + "  ")];
        string writtenText = string.Join('\n', written);
        List<string> writtenProblems = TriggerProblems(writtenText);
        Assert.IsEmpty(writtenProblems, "Written another way: " + string.Join(" ", writtenProblems));
        AssertTriggerTeeth(writtenText);
    }

    // The teeth below doctor a copy at the lines each check itself reads,
    // found as the check finds them, never by searching for today's wording.
    // So every file a check passes can be doctored, and a test fails on
    // release.yml only where its check does.

    // Teeth of the tag check: one doctored copy per assertion, each reported
    // in that assertion's words. Returns how many copies were doctored.
    private static int AssertTagCheckTeeth(string workflow, string script, string build)
    {
        string[] lines = workflow.Split('\n');
        List<int> steps = StepLines(lines);
        int call = TagCheckCallLine(lines, steps);
        string[] inserted = [StepPrefix + "Inserted step", "        run: echo"];
        (string Name, string Workflow, string Script, string Build, string Expected)[] doctored =
        [
            ("only the checkout and the tag check", string.Join('\n', lines[..steps[2]]) + "\n", script, build, NoStepAfterTheCheck),
            ("a step before the checkout", WithLines(lines, steps[0], 0, inserted), script, build, CheckoutFirst),
            ("a step between the checkout and the tag check", WithLines(lines, steps[1], 0, inserted), script, build, CheckRightAfter),
            ("the tag check on another commit", WithLines(lines, call, 1, lines[call].Replace("-Commit $env:GITHUB_SHA", "-Commit HEAD", StringComparison.Ordinal)), script, build, CheckRunsTheScript),
            ("the call moved out of the tag check", WithLines(lines, call, 0, inserted), script, build, CheckRunsTheScript),
            ("a second release branch", workflow, script.Replace(TagScriptLines[0], "$releaseBranches = @{ '1.0' = 'release/v1.0.x'; '1.1' = 'release/v1.1.x' }", StringComparison.Ordinal), build, CheckRunsOrSays + TagScriptLines[0]),
            ("only the first branch tried", workflow, script.Replace(TagScriptLines[1], "foreach ($branch in @($branches)[0])", StringComparison.Ordinal), build, CheckRunsOrSays + TagScriptLines[1]),
            ("a local branch asked instead of the fetched one", workflow, script.Replace(TagScriptLines[2], "git merge-base --is-ancestor $sha \"refs/heads/$branch\"", StringComparison.Ordinal), build, CheckRunsOrSays + TagScriptLines[2]),
            ("a refusal that names no branch", workflow, script.Replace(TagScriptLines[3], "Release tag '$Tag' is refused.", StringComparison.Ordinal), build, CheckRunsOrSays + TagScriptLines[3]),
            ("CI no longer runs the check's tests", workflow, script, build.Replace(TagCheckTestsRun, "run: ./ManualCertification/Test-ReleaseTagChecks.ps1 -RunName pr", StringComparison.Ordinal), CiRunsTheChecksTests),
        ];

        foreach ((string name, string doctoredWorkflow, string doctoredScript, string doctoredBuild, string expected) in doctored)
        {
            Assert.IsFalse(doctoredWorkflow == workflow && doctoredScript == script && doctoredBuild == build, "The files were not doctored: " + name);
            List<string> found = TagCheckProblems(doctoredWorkflow, doctoredScript, doctoredBuild);
            Assert.IsTrue(found.Any(problem => problem.StartsWith(expected, StringComparison.Ordinal)),
                $"Not reported: {name}. Expected \"{expected}\"; reported: {string.Join(" ", found)}");
        }

        return doctored.Length;
    }

    // Teeth of the triggers: one doctored copy per assertion, each reported
    // in that assertion's words. The pinned lines are found as the check
    // reads them (trailing spaces set aside), and the description blanked is
    // the last one that says something.
    private static void AssertTriggerTeeth(string workflow)
    {
        string[] lines = workflow.Split('\n');
        int on = Array.IndexOf(lines, "on:");
        int end = SectionEnd(lines, on);
        int Pinned(string text) => Array.FindIndex(lines, on + 1, end - on - 1, line => string.Equals(line.TrimEnd(), text, StringComparison.Ordinal));
        int description = Array.FindLastIndex(lines, end - 1, end - on - 1, line => Describes(line.Trim()));

        (string Name, string Text, string Expected)[] doctored =
        [
            ("the triggers' key quoted", WithLines(lines, on, 1, "'on':"), TriggersUnderOn),
            ("any tag", WithLines(lines, Pinned("      - 'v*'"), 1, "      - '*'"), TriggersAreTheDesigns),
            ("Stable by default", WithLines(lines, Pinned("        default: preview"), 1, "        default: stable"), TriggersAreTheDesigns),
            ("an input added", WithLines(lines, Pinned("        default: false") + 1, 0, "      tag:", "        type: string"), TriggersAreTheDesigns),
            ("an input that says nothing", WithLines(lines, description, 1, Indent(lines[description]) + "description: ''"), EachInputDescribed),
        ];

        foreach ((string name, string text, string expected) in doctored)
        {
            Assert.AreNotEqual(workflow, text, "The file was doctored: " + name);
            List<string> found = TriggerProblems(text);
            Assert.IsTrue(found.Any(problem => problem.StartsWith(expected, StringComparison.Ordinal)),
                $"Not reported: {name}. Expected \"{expected}\"; reported: {string.Join(" ", found)}");
        }
    }

    // The lines that start a step's name six spaces in.
    private static List<int> StepLines(string[] lines) =>
        [.. Enumerable.Range(0, lines.Length).Where(index => lines[index].StartsWith(StepPrefix, StringComparison.Ordinal))];

    // The line of the second step that holds the call (a file the tag check
    // passes has one).
    private static int TagCheckCallLine(string[] lines, List<int> steps) =>
        Enumerable.Range(steps[1], steps[2] - steps[1]).First(index => lines[index].Contains(TagCheckCall, StringComparison.Ordinal));

    // The index of the first line after the section that starts at start: a
    // line that is not blank, not indented and not a comment, or the end.
    private static int SectionEnd(string[] lines, int start)
    {
        int index = start + 1;
        while (index < lines.Length && !(lines[index].Length > 0 && !char.IsWhiteSpace(lines[index][0]) && !lines[index].StartsWith('#')))
        {
            index++;
        }

        return index;
    }

    // The file's lines with count lines at index replaced by insert.
    private static string WithLines(string[] lines, int index, int count, params string[] insert)
    {
        string[] edited = [.. lines[..index], .. insert, .. lines[(index + count)..]];
        return string.Join('\n', edited);
    }

    private static string Indent(string line) => line[..(line.Length - line.TrimStart().Length)];

    // Whether a trimmed line of the triggers is a description that says
    // something.
    private static bool Describes(string text) =>
        text.StartsWith("description:", StringComparison.Ordinal) && text["description:".Length..].Trim().Trim('\'', '"').Trim().Length > 0;

    // What is wrong with the tag check: release.yml's first two steps (lines
    // that start a step's name six spaces in), the call in the second, the
    // script's lines and build.yml's run of the check's tests. Each problem
    // starts with the words of the assertion it stood for in the VB test.
    private static List<string> TagCheckProblems(string workflow, string script, string build)
    {
        List<string> problems = [];
        string[] lines = workflow.Split('\n');
        List<int> steps = StepLines(lines);
        if (steps.Count <= 2)
        {
            problems.Add($"{NoStepAfterTheCheck} It has {steps.Count}.");
            return problems;
        }

        string first = lines[steps[0]][StepPrefix.Length..].Trim();
        if (first != "Check out repository")
        {
            problems.Add($"{CheckoutFirst} Its first step is \"{first}\".");
        }

        string second = lines[steps[1]][StepPrefix.Length..].Trim();
        if (second != "Reject a tag whose commit is not on master or its release branch")
        {
            problems.Add($"{CheckRightAfter} Its second step is \"{second}\".");
        }

        string check = string.Join('\n', lines.Skip(steps[1]).Take(steps[2] - steps[1]));
        if (!check.Contains(TagCheckCall, StringComparison.Ordinal))
        {
            problems.Add(CheckRunsTheScript);
        }

        problems.AddRange(TagScriptLines
            .Where(expected => !script.Contains(expected, StringComparison.Ordinal))
            .Select(expected => CheckRunsOrSays + expected));

        if (!build.Contains(TagCheckTestsRun, StringComparison.Ordinal))
        {
            problems.Add(CiRunsTheChecksTests);
        }

        return problems;
    }

    // A job under "jobs:": its key, the line of its key, and the line after
    // its last.
    private sealed record WorkflowJob(string Key, int Start, int End);

    // release.yml's jobs, each a key two spaces in under "jobs:". A line that
    // sits where a job's name does and is not a plain name (with a comment
    // after it, in quotes, as an alias) would otherwise be read as a line of
    // the job before it, and its job never judged; it is a problem.
    private static List<WorkflowJob> Jobs(string[] lines, List<string> problems)
    {
        List<WorkflowJob> jobs = [];
        int start = Array.IndexOf(lines, "jobs:");
        if (start < 0)
        {
            problems.Add("release.yml has no \"jobs:\" line.");
            return jobs;
        }

        int end = SectionEnd(lines, start);
        (string Key, int Start)? open = null;
        for (int index = start + 1; index < end; index++)
        {
            string line = lines[index];
            Match key = JobKey().Match(line);
            if (key.Success)
            {
                if (open is (string openKey, int openStart))
                {
                    jobs.Add(new WorkflowJob(openKey, openStart, index));
                }

                open = (key.Groups[1].Value, index);
            }
            else if (line.Length > 2 && line.StartsWith("  ", StringComparison.Ordinal) && !char.IsWhiteSpace(line[2]) && line[2] != '#')
            {
                problems.Add($"The line '{line.Trim()}' sits where a job's name does and is not a plain name.");
            }
        }

        if (open is (string lastKey, int lastStart))
        {
            jobs.Add(new WorkflowJob(lastKey, lastStart, end));
        }

        if (jobs.Count == 0)
        {
            problems.Add("release.yml has no job under \"jobs:\".");
        }

        return jobs;
    }

    // The lines of a job's own key (four spaces in, so not a step's).
    private static List<int> JobLines(string[] lines, WorkflowJob job, string key) =>
        [.. Enumerable.Range(job.Start + 1, job.End - job.Start - 1).Where(index => lines[index].StartsWith("    " + key + ":", StringComparison.Ordinal))];

    // The line of a job's own key; the job must have it.
    private static int JobLine(string[] lines, WorkflowJob job, string key) => JobLines(lines, job, key).First();

    // The value of a job's own key, trimmed; empty when the job has none.
    private static string JobValue(string[] lines, WorkflowJob job, string key) =>
        JobLines(lines, job, key).Select(index => lines[index][(key.Length + 5)..].Trim()).FirstOrDefault() ?? "";

    // The jobs a job needs: "needs: a", "needs: [a, b]" or a list below.
    private static List<string> Needs(string[] lines, WorkflowJob job)
    {
        List<string> needs = [];
        foreach (int index in JobLines(lines, job, "needs"))
        {
            string value = lines[index]["    needs:".Length..].Trim();
            if (value.Length > 0)
            {
                needs.AddRange(value.Trim('[', ']').Split(',').Select(name => name.Trim().Trim('\'', '"')).Where(name => name.Length > 0));
                continue;
            }

            for (int next = index + 1; next < job.End && lines[next].StartsWith("      - ", StringComparison.Ordinal); next++)
            {
                needs.Add(lines[next]["      - ".Length..].Trim().Trim('\'', '"'));
            }
        }

        return needs;
    }

    // The name of a step from its first line.
    private static string StepName(string line) => line[StepPrefix.Length..].Trim();

    // A step's text: its first line up to the next step or the end.
    private static string StepText(string[] lines, int step, int end)
    {
        int next = StepLines(lines).FirstOrDefault(index => index > step && index < end, end);
        return string.Join('\n', lines[step..next]);
    }

    // What lets a job of release.yml run for anything but a pushed v tag or a
    // rehearsal, or before prepare: prepare is not the first job, or has not
    // exactly the one condition; another job does not need prepare, or has a
    // condition that runs it when prepare did not pass. Each job's name is
    // added to jobs.
    private static List<string> JobConditionProblems(string workflow, List<string> jobs)
    {
        List<string> problems = [];
        string[] lines = workflow.Split('\n');
        List<WorkflowJob> read = Jobs(lines, problems);
        jobs.AddRange(read.Select(job => job.Key));
        if (read.Count == 0)
        {
            return problems;
        }

        if (read[0].Key != "prepare")
        {
            problems.Add($"The first job is '{read[0].Key}', not 'prepare'.");
        }

        foreach (WorkflowJob job in read)
        {
            List<string> conditions = [.. JobLines(lines, job, "if").Select(index => lines[index].TrimEnd())];
            if (job.Key == "prepare")
            {
                if (conditions.Count != 1 || conditions[0] != PrepareCondition)
                {
                    problems.Add($"The job 'prepare' has " +
                        (conditions.Count == 0 ? "no condition of its own" : "the condition " + string.Join(" and ", conditions.Select(found => "'" + found.Trim() + "'"))) +
                        $", not '{PrepareCondition.Trim()}'.");
                }

                continue;
            }

            if (!Needs(lines, job).Contains("prepare"))
            {
                problems.Add($"The job '{job.Key}' does not need prepare, so it could run before the tag check and the draft guards.");
            }

            foreach (string condition in conditions.Where(found => RunsAfterFailure().IsMatch(found)))
            {
                problems.Add($"The job '{job.Key}' has the condition '{condition.Trim()}', which runs it when prepare did not pass.");
            }
        }

        return problems;
    }

    // The matrix's runtimes, runners, channels and package ids; a channel that
    // is also a track's name is left out (the option rule covers it).
    private static List<(string Kind, string Value)> MatrixLiterals(ReleaseMatrix matrix)
    {
        List<(string, string)> literals = [];
        foreach (ReleaseMatrixRow row in matrix.Rows)
        {
            literals.Add(("the runtime", row.Rid));
            literals.Add(("the runner", row.Runner));
            literals.AddRange(new[] { row.Stable, row.Preview }.Where(channel => channel is not "stable" and not "preview").Select(channel => ("the channel", channel)));
            if (row.PreviewIdentity is ReleaseIdentity preview)
            {
                literals.Add(("the package id", preview.PackId));
            }
        }

        literals.Add(("the package id", matrix.Release.PackId));
        literals.Add(("the package id", matrix.Rehearsal.PackId));
        return [.. literals.Distinct()];
    }

    // What release.yml names that only the matrix may: see
    // TheReleaseWorkflowTakesItsRowsFromTheMatrix.
    private static List<string> MatrixLiteralProblems(string workflow, List<(string Kind, string Value)> literals)
    {
        List<string> problems = [];
        string[] lines = workflow.Split('\n');
        List<WorkflowJob> jobs = Jobs(lines, problems);
        List<WorkflowJob> builds = [.. jobs.Where(job => JobValue(lines, job, "runs-on") == MatrixRunner)];
        HashSet<int> hostLines = [.. jobs.Except(builds).SelectMany(job => JobLines(lines, job, "runs-on"))];
        int on = Array.IndexOf(lines, "on:");
        int onEnd = on < 0 ? on : SectionEnd(lines, on);
        for (int index = 0; index < lines.Length; index++)
        {
            string line = lines[index];
            if ((index > on && index < onEnd) || line.TrimStart().StartsWith('#'))
            {
                continue;
            }

            foreach ((string kind, string value) in literals)
            {
                bool named = Regex.IsMatch(line, @"(?<![\w.-])" + Regex.Escape(value) + @"(?![\w-])");
                if (named && !(kind == "the runner" && hostLines.Contains(index)))
                {
                    problems.Add($"Line {index + 1} names {kind} {value}, which only the matrix may: \"{line.Trim()}\".");
                }
            }

            Match option = PackOptionByHand().Match(line);
            if (option.Success)
            {
                problems.Add($"Line {index + 1} passes {option.Value} itself; Pack-PaperRoute.ps1 takes it from the matrix: \"{line.Trim()}\".");
            }
        }

        if (builds.Count == 0)
        {
            problems.Add($"No job of release.yml runs on '{MatrixRunner}', so no build job takes its runner from the matrix.");
        }

        foreach (WorkflowJob build in builds.Where(build => !lines[build.Start..build.End].Any(line => line.Trim() == MatrixInclude)))
        {
            problems.Add($"The build job '{build.Key}' does not take its rows from prepare ('{MatrixInclude}').");
        }

        return problems;
    }

    // What reads the ref's name where it must not, or verifies a tag outside
    // a tag run: see NoStepAfterPrepareReadsTheRefName.
    private static List<string> RefNameProblems(string workflow)
    {
        List<string> problems = [];
        string[] lines = workflow.Split('\n');
        List<int> steps = StepLines(lines);
        int meta = steps.FindIndex(index => StepName(lines[index]) == MetadataStep);
        if (meta < 0)
        {
            problems.Add($"release.yml has no step \"{MetadataStep}\", after which no step may read the ref's name.");
            return problems;
        }

        for (int k = meta + 1; k < steps.Count; k++)
        {
            string name = StepName(lines[steps[k]]);
            int end = k + 1 < steps.Count ? steps[k + 1] : lines.Length;
            string[] body = [.. lines[steps[k]..end].Where(line => !line.TrimStart().StartsWith('#'))];
            if (name != PublishStep && body.Any(line => line.Contains("GITHUB_REF_NAME", StringComparison.OrdinalIgnoreCase) || line.Contains("github.ref_name", StringComparison.OrdinalIgnoreCase)))
            {
                problems.Add($"\"{name}\" (or a line after it before the next step) reads the ref's name, which in a rehearsal is the branch's.");
            }

            if (body.Any(line => line.Contains("--verify-tag", StringComparison.Ordinal)) &&
                !body.Any(line => line.Trim() == "if: " + TagRunCondition))
            {
                problems.Add($"\"{name}\" passes --verify-tag without the condition '{TagRunCondition}'; a rehearsal's tag does not exist in git.");
            }
        }

        return problems;
    }

    // What keeps a build job from testing its row as CI does: see
    // EveryReleaseBuildJobRunsTheRowTestScript.
    private static List<string> RowTestProblems(string workflow)
    {
        List<string> problems = [];
        string[] lines = workflow.Split('\n');
        List<WorkflowJob> builds = [.. Jobs(lines, problems).Where(job => JobValue(lines, job, "runs-on") == MatrixRunner)];
        if (builds.Count == 0)
        {
            problems.Add($"No job of release.yml runs on '{MatrixRunner}', so no build job tests a row.");
        }

        foreach (WorkflowJob build in builds)
        {
            List<int> steps = [.. StepLines(lines).Where(index => index > build.Start && index < build.End)];
            List<string> texts = [.. steps.Select(step => StepText(lines, step, build.End))];
            List<int> testSteps = [];
            foreach (string project in RowTestProjects)
            {
                int step = texts.FindIndex(text => text.Contains(RowTestCall(project), StringComparison.Ordinal));
                if (step < 0)
                {
                    problems.Add($"The build job '{build.Key}' does not run \"{RowTestCall(project)}\".");
                }
                else
                {
                    testSteps.Add(step);
                }
            }

            foreach (string text in texts.Where(text => text.Split('\n').Any(line => !line.TrimStart().StartsWith('#') && line.Contains("dotnet test", StringComparison.Ordinal))))
            {
                problems.Add($"The build job '{build.Key}' runs dotnet test itself in \"{StepName(text.Split('\n')[0])}\"; its tests go through the row-test script.");
            }

            int display = texts.FindIndex(text => text.Contains(DisplayCall, StringComparison.Ordinal));
            if (display < 0)
            {
                problems.Add($"The build job '{build.Key}' gives the Windows runner no display ({DisplayCall}).");
                continue;
            }

            if (!texts[display].Split('\n').Any(line => line.Trim() == WindowsOnly))
            {
                problems.Add($"The build job's display step does not run on Windows only ('{WindowsOnly}').");
            }

            if (testSteps.Count > 0 && display > testSteps.Min())
            {
                problems.Add($"The build job's display step comes after its first test step.");
            }
        }

        return problems;
    }

    // The row-test script's call for a test project on the job's own row.
    private static string RowTestCall(string project) => $"./.github/scripts/Invoke-RowTests.ps1 -Project {project} -Rid ${{{{ matrix.rid }}}}";

    // What is wrong with release.yml's triggers: every line under "on:" but
    // blank lines, comments and the inputs' descriptions must be the
    // expected ones, and each of the three inputs must say what it is for.
    private static List<string> TriggerProblems(string workflow)
    {
        List<string> problems = [];
        string[] lines = workflow.Split('\n');
        int start = Array.IndexOf(lines, "on:");
        if (start < 0)
        {
            problems.Add(TriggersUnderOn);
            return problems;
        }

        List<string> triggers = [];
        int described = 0;
        for (int index = start + 1; index < lines.Length; index++)
        {
            string line = lines[index];
            string text = line.Trim();
            if (line.Length > 0 && !char.IsWhiteSpace(line[0]) && !text.StartsWith('#'))
            {
                break;
            }

            if (text.Length == 0 || text.StartsWith('#'))
            {
                continue;
            }

            if (text.StartsWith("description:", StringComparison.Ordinal))
            {
                if (Describes(text))
                {
                    described++;
                }

                continue;
            }

            triggers.Add(line.TrimEnd());
        }

        string expected = string.Join('\n', ExpectedTriggers);
        string found = string.Join('\n', triggers);
        if (expected != found)
        {
            problems.Add($"{TriggersAreTheDesigns} Expected:\n{expected}\nFound:\n{found}");
        }

        if (described != 3)
        {
            problems.Add($"{EachInputDescribed} {described} of them do.");
        }

        return problems;
    }

    [GeneratedRegex(@"^  ([A-Za-z_][A-Za-z0-9_-]*):\s*$")]
    private static partial Regex JobKey();

    // A job condition that runs the job when a job it needs did not pass.
    [GeneratedRegex(@"\b(?:always|cancelled|failure)\(\)", RegexOptions.IgnoreCase)]
    private static partial Regex RunsAfterFailure();

    // An option that names a channel, a package id, a title or a runtime.
    [GeneratedRegex(@"--(?:channel|packId|packTitle|runtime)\b")]
    private static partial Regex PackOptionByHand();
}
