using System.Text.RegularExpressions;

namespace PaperRoute.Desktop.Tests.Release;

// Today's release workflow, read as text (release design 4 and 5.1, build 22
// / RW1). These tests moved here from PaperRoute.Tests/RepositoryDocsTests.vb,
// which runs on Windows only, with the same assertions against the same
// files, so they run on all four runners; RW2 then rewrites them for the new
// job shape. Pull requests never run release.yml, and a release tag can be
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

    // The one condition a job of release.yml carries, as its line reads.
    private const string ReleaseJobCondition = "    if: github.event_name == 'push' && startsWith(github.ref, 'refs/tags/v')";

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

        // Teeth: one doctored copy per assertion, each reported in that
        // assertion's words.
        string thirdStep = StepPrefix + "Set up .NET 10";
        string checkout = StepPrefix + "Check out repository";
        string tagCheck = StepPrefix + "Reject a tag whose commit is not on master or its release branch";
        Assert.IsTrue(workflow.Contains("\n" + thirdStep + "\n", StringComparison.Ordinal), "release.yml has no step \"Set up .NET 10\" to doctor.");
        string inserted = thirdStep + "\n        uses: actions/setup-dotnet@v6\n\n";
        (string Name, string Workflow, string Script, string Build, string Expected)[] doctored =
        [
            ("only the checkout and the tag check", workflow[..(workflow.IndexOf("\n" + thirdStep + "\n", StringComparison.Ordinal) + 1)], script, build, NoStepAfterTheCheck),
            ("a step before the checkout", workflow.Replace(checkout + "\n", inserted + checkout + "\n", StringComparison.Ordinal), script, build, CheckoutFirst),
            ("a step between the checkout and the tag check", workflow.Replace(tagCheck + "\n", inserted + tagCheck + "\n", StringComparison.Ordinal), script, build, CheckRightAfter),
            ("the tag check on another commit", workflow.Replace("-Commit $env:GITHUB_SHA", "-Commit HEAD", StringComparison.Ordinal), script, build, CheckRunsTheScript),
            ("the call moved out of the tag check", workflow.Replace("        run: ./.github/scripts/Assert-ReleaseTagBranch.ps1", "        run: Write-Host 'checked'\n" + inserted + "        run: ./.github/scripts/Assert-ReleaseTagBranch.ps1", StringComparison.Ordinal), script, build, CheckRunsTheScript),
            ("a second release branch", workflow, script.Replace(TagScriptLines[0], "$releaseBranches = @{ '1.0' = 'release/v1.0.x'; '1.1' = 'release/v1.1.x' }", StringComparison.Ordinal), build, CheckRunsOrSays + TagScriptLines[0]),
            ("only the first branch tried", workflow, script.Replace(TagScriptLines[1], "foreach ($branch in @($branches)[0])", StringComparison.Ordinal), build, CheckRunsOrSays + TagScriptLines[1]),
            ("a local branch asked instead of the fetched one", workflow, script.Replace(TagScriptLines[2], "git merge-base --is-ancestor $sha \"refs/heads/$branch\"", StringComparison.Ordinal), build, CheckRunsOrSays + TagScriptLines[2]),
            ("a refusal that names no branch", workflow, script.Replace(TagScriptLines[3], "Release tag '$Tag' is refused.", StringComparison.Ordinal), build, CheckRunsOrSays + TagScriptLines[3]),
            ("CI no longer runs the check's tests", workflow, script, build.Replace("Test-ReleaseTagChecks.ps1 -RunName ci", "Test-ReleaseTagChecks.ps1 -RunName pr", StringComparison.Ordinal), CiRunsTheChecksTests),
        ];

        foreach ((string name, string doctoredWorkflow, string doctoredScript, string doctoredBuild, string expected) in doctored)
        {
            Assert.IsFalse(doctoredWorkflow == workflow && doctoredScript == script && doctoredBuild == build, "The files were not doctored: " + name);
            List<string> found = TagCheckProblems(doctoredWorkflow, doctoredScript, doctoredBuild);
            Assert.IsTrue(found.Any(problem => problem.StartsWith(expected, StringComparison.Ordinal)),
                $"Not reported: {name}. Expected \"{expected}\"; reported: {string.Join(" ", found)}");
        }

        TestContext.WriteLine($"release.yml's tag check and its {TagScriptLines.Length} script lines held; {doctored.Length} doctored copies reported.");
    }

    // #437, the release design's RW0: release.yml can be started by hand,
    // which the rehearsals will use, and until they exist such a run must do
    // nothing. So every job runs only for a pushed v tag, whatever started the
    // run and from whichever branch. Fails when a job of release.yml has no
    // condition of its own, another, or more than one, or when a line sits
    // where a job's name does and is not a plain name. Moved whole from
    // RepositoryDocsTests.TheReleaseWorkflowsJobsRunOnlyForAPushedVersionTag.
    [TestMethod]
    public void TheReleaseWorkflowsJobsRunOnlyForAPushedVersionTag()
    {
        const string condition = ReleaseJobCondition + "\n";
        string workflow = ReleaseMatrix.ReadRepositoryFile(ReleaseWorkflow);

        List<string> jobs = [];
        List<string> problems = ReleaseJobConditionProblems(workflow, jobs);
        Assert.AreEqual(string.Empty, string.Join(" ", problems), "No job of release.yml can run for anything but a pushed v tag.");
        Assert.IsNotEmpty(jobs, "release.yml's jobs were read.");
        TestContext.WriteLine("release.yml's jobs: " + string.Join(", ", jobs));

        // Teeth: each of these lets a job run for something else, or hides
        // the rule from this test, and each must be reported. The last two
        // leave no job to read (added with the move, for the assertion that
        // jobs were read).
        Assert.IsTrue(workflow.Contains(condition, StringComparison.Ordinal), "release.yml has the condition to doctor.");
        Assert.IsTrue(workflow.Contains("\njobs:\n", StringComparison.Ordinal), "release.yml has the jobs line to doctor.");
        Dictionary<string, string> doctored = new(StringComparer.Ordinal)
        {
            ["no condition"] = workflow.Replace(condition, string.Empty, StringComparison.Ordinal),
            ["either half is enough"] = workflow.Replace(condition, condition.Replace("&&", "||", StringComparison.Ordinal), StringComparison.Ordinal),
            ["any push"] = workflow.Replace(condition, "    if: github.event_name == 'push'\n", StringComparison.Ordinal),
            ["any tag"] = workflow.Replace(condition, condition.Replace("refs/tags/v", "refs/tags/", StringComparison.Ordinal), StringComparison.Ordinal),
            ["a run started by hand too"] = workflow.Replace(condition, condition.Replace("\n", " || github.event_name == 'workflow_dispatch'\n", StringComparison.Ordinal), StringComparison.Ordinal),
            ["the condition on a step"] = workflow.Replace(condition, "    " + condition, StringComparison.Ordinal),
            ["two conditions"] = workflow.Replace(condition, condition + "    if: always()\n", StringComparison.Ordinal),
            ["a second job without it"] = workflow.TrimEnd() + "\n  another:\n    runs-on: windows-latest\n    steps:\n      - run: echo\n",
            ["a second job whose name line is not plain"] = workflow.TrimEnd() + "\n  another: # as a rehearsal\n    runs-on: windows-latest\n    steps:\n      - run: echo\n",
            ["no job under the jobs line"] = workflow[..(workflow.IndexOf("\njobs:\n", StringComparison.Ordinal) + "\njobs:\n".Length)],
            ["the jobs line written another way"] = workflow.Replace("\njobs:\n", "\njobs: # every job\n", StringComparison.Ordinal),
        };

        foreach ((string name, string text) in doctored)
        {
            Assert.AreNotEqual(workflow, text, "The file was doctored: " + name);
            Assert.IsNotEmpty(ReleaseJobConditionProblems(text, []), "Not reported: " + name);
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

        // Teeth: one doctored copy per assertion, each reported in that
        // assertion's words.
        (string Name, string Text, string Expected)[] doctored =
        [
            ("the triggers' key quoted", workflow.Replace("\non:\n", "\n'on':\n", StringComparison.Ordinal), TriggersUnderOn),
            ("any tag", workflow.Replace("      - 'v*'\n", "      - '*'\n", StringComparison.Ordinal), TriggersAreTheDesigns),
            ("Stable by default", workflow.Replace("        default: preview\n", "        default: stable\n", StringComparison.Ordinal), TriggersAreTheDesigns),
            ("an input added", workflow.Replace("        default: false\n", "        default: false\n      tag:\n        type: string\n", StringComparison.Ordinal), TriggersAreTheDesigns),
            ("an input that says nothing", workflow.Replace("description: 'Keep the draft release of the rehearsal'", "description: ''", StringComparison.Ordinal), EachInputDescribed),
        ];

        foreach ((string name, string text, string expected) in doctored)
        {
            Assert.AreNotEqual(workflow, text, "The file was doctored: " + name);
            List<string> found = TriggerProblems(text);
            Assert.IsTrue(found.Any(problem => problem.StartsWith(expected, StringComparison.Ordinal)),
                $"Not reported: {name}. Expected \"{expected}\"; reported: {string.Join(" ", found)}");
        }
    }

    // What is wrong with the tag check: release.yml's first two steps (lines
    // that start a step's name six spaces in), the call in the second, the
    // script's lines and build.yml's run of the check's tests. Each problem
    // starts with the words of the assertion it stood for in the VB test.
    private static List<string> TagCheckProblems(string workflow, string script, string build)
    {
        List<string> problems = [];
        string[] lines = workflow.Split('\n');
        List<int> steps = [.. Enumerable.Range(0, lines.Length).Where(index => lines[index].StartsWith(StepPrefix, StringComparison.Ordinal))];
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
        if (!check.Contains("./.github/scripts/Assert-ReleaseTagBranch.ps1 -Tag $env:GITHUB_REF_NAME -Commit $env:GITHUB_SHA", StringComparison.Ordinal))
        {
            problems.Add(CheckRunsTheScript);
        }

        problems.AddRange(TagScriptLines
            .Where(expected => !script.Contains(expected, StringComparison.Ordinal))
            .Select(expected => CheckRunsOrSays + expected));

        if (!build.Contains("run: ./ManualCertification/Test-ReleaseTagChecks.ps1 -RunName ci", StringComparison.Ordinal))
        {
            problems.Add(CiRunsTheChecksTests);
        }

        return problems;
    }

    // What lets a job of release.yml run for anything but a pushed v tag: a
    // job without the one condition, with another, or with more than one. A
    // job is a key two spaces in under "jobs:", and its own condition is an
    // "if:" four spaces in; a step's condition sits deeper and does not count.
    // Each job's name is added to jobs.
    private static List<string> ReleaseJobConditionProblems(string workflow, List<string> jobs)
    {
        List<string> problems = [];
        string[] lines = workflow.Split('\n');
        int start = Array.IndexOf(lines, "jobs:");
        if (start < 0)
        {
            problems.Add("release.yml has no \"jobs:\" line.");
            return problems;
        }

        string? current = null;
        List<string> conditions = [];

        // One line past the end closes the last job.
        for (int index = start + 1; index <= lines.Length; index++)
        {
            string line = index < lines.Length ? lines[index] : "end:";
            Match key = JobKey().Match(line);
            bool topLevel = line.Length > 0 && !char.IsWhiteSpace(line[0]) && !line.StartsWith('#');

            if (key.Success || topLevel)
            {
                if (current is not null && (conditions.Count != 1 || !string.Equals(conditions[0], ReleaseJobCondition, StringComparison.Ordinal)))
                {
                    problems.Add($"The job '{current}' has " +
                        (conditions.Count == 0
                            ? "no condition of its own"
                            : "the condition " + string.Join(" and ", conditions.Select(found => "'" + found.Trim() + "'"))) +
                        $", not '{ReleaseJobCondition.Trim()}'.");
                }

                conditions.Clear();
                current = null;
                if (topLevel)
                {
                    break;
                }

                current = key.Groups[1].Value;
                jobs.Add(current);
            }
            else if (line.Length > 2 && line.StartsWith("  ", StringComparison.Ordinal) && !char.IsWhiteSpace(line[2]) && line[2] != '#')
            {
                // A job's name written another way (with a comment after it,
                // in quotes, as an alias) would otherwise be read as a line of
                // the job before it, and its job never judged.
                problems.Add($"The line '{line.Trim()}' sits where a job's name does and is not a plain name.");
            }
            else if (current is not null && line.StartsWith("    if:", StringComparison.Ordinal))
            {
                conditions.Add(line.TrimEnd());
            }
        }

        if (jobs.Count == 0)
        {
            problems.Add("release.yml has no job under \"jobs:\".");
        }

        return problems;
    }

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
                if (text["description:".Length..].Trim().Trim('\'', '"').Trim().Length > 0)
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
}
