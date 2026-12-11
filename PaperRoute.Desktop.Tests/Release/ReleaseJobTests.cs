using System.Text.RegularExpressions;

namespace PaperRoute.Desktop.Tests.Release;

// The release workflow's second half, read as text (release design 2.6 and
// 5.1, build 22 / RW2B): each build job downloads the previous release of
// its own channel, then the release job puts every row into one draft, reads
// the draft's id right after the first upload, verifies the draft, publishes
// it only for a pushed v tag and, in a rehearsal, deletes it. Pull requests
// never run release.yml, so a guard dropped later would show only in a real
// release or a rehearsal; each guard here is a function that lists what is
// wrong, and each test runs it again on doctored copies held in memory, which
// it must report (its teeth). Every test reads repository files only, so it
// runs the same on every system and is skipped on none.
[TestClass]
public sealed partial class ReleaseJobTests
{
    private const string ReleaseWorkflow = ".github/workflows/release.yml";
    private const string RulesFile = ".github/scripts/ReleaseRules.psm1";
    private const string Verifier = ".github/scripts/Verify-ReleaseAssets.ps1";
    private const string StepPrefix = "      - name: ";

    // A step's condition that it runs for a pushed v tag only.
    private const string TagRunCondition = "if: github.event_name == 'push' && startsWith(github.ref, 'refs/tags/v')";

    private const string PublishStep = "Publish the verified release";
    private const string FirstUploadStep = "Upload the first row, which makes the draft";
    private const string DraftIdStep = "Read the draft's id by its tag";
    private const string OtherUploadsStep = "Upload the other rows into the draft";
    private const string OneDraftStep = "Check that one draft holds every row";
    private const string StageStep = "Verify the draft and stage its documents and checksums";
    private const string AttachStep = "Attach the documents and SHA256SUMS.txt to the draft";
    private const string DeleteStep = "Delete the rehearsal's draft";
    private const string DownloadStep = "Download the previous release of the row's channel";
    private const string DraftGuardStep = "Refuse while any draft release exists";
    private const string MetadataStep = "Resolve release metadata";

    // The delete step's whole condition: a rehearsal, also after a failure or
    // a cancellation, only when the draft's id was read, and keep_draft only
    // under the rehearsal identity.
    private const string DeleteCondition = "if: always() && github.event_name == 'workflow_dispatch' && steps.draft.outputs.draft_id != '' && (inputs.keep_draft != true || needs.prepare.outputs.identity == 'release')";
    private const string DraftIdCondition = "if: always() && steps.first.outcome != 'skipped'";
    private const string DownloadCondition = "if: needs.prepare.outputs.newest == 'true'";
    private const string MatrixRunner = "runs-on: ${{ matrix.runner }}";

    // The lines the publish step must hold.
    private static readonly string[] PublishLines =
    [
        "if ($env:MODE -cne 'release' -or $env:IDENTITY -cne 'release') { throw",
        "if ($env:TAG -cne $env:GITHUB_REF_NAME) { throw",
        "gh api --method PATCH \"repos/$env:GITHUB_REPOSITORY/releases/$releaseId\" -F draft=false",
    ];

    // What publishes a release or lets vpk publish one, outside the publish step.
    private static readonly string[] PublishingWords = ["draft=false", "draft: false", "make_latest", "--publish true", "gh release create"];

    // prepare's two refusals of a release-identity rehearsal.
    private const string FromMasterOnly = "if ($identity -ceq 'release' -and $env:GITHUB_REF -cne 'refs/heads/master') {";
    private const string KeepsNoDraft = "if ($identity -ceq 'release' -and $env:KEEP_DRAFT_INPUT -ceq 'true') {";
    private const string KeepDraftInput = "KEEP_DRAFT_INPUT: ${{ inputs.keep_draft }}";

    // A rehearsal's tag, and the tag every release job step reads.
    private const string RehearsalTag = "$tag = \"rehearsal-$env:GITHUB_RUN_NUMBER\"";
    private const string ReleaseJobTag = "TAG: ${{ needs.prepare.outputs.tag }}";

    // The build job's download, as its step must call it.
    private static readonly string[] DownloadLines =
    [
        "$arguments = @(Get-VpkDownloadArguments -Matrix $matrix -Rid $env:RID -Track $env:TRACK -Repository $env:GITHUB_REPOSITORY -OutputDirectory $env:PREVIOUS)",
        "dnx vpk --version $velopack download github @arguments --token $env:GH_TOKEN",
        "$bases = @(Select-DownloadedDeltaBase -Matrix $matrix -Rid $env:RID -Identity $env:IDENTITY -Track $env:TRACK -Version $env:VERSION -FileName $downloaded)",
        "if ($env:IDENTITY -cne 'release') {",
        "$seeds = Join-Path $env:PACKED 'releases'",
    ];

    private static readonly string[] DownloadEnvironment =
    [
        "RID: ${{ matrix.rid }}",
        "IDENTITY: ${{ needs.prepare.outputs.identity }}",
        "TRACK: ${{ needs.prepare.outputs.track }}",
        "VERSION: ${{ needs.prepare.outputs.version }}",
        "GH_TOKEN: ${{ github.token }}",
    ];

    // Where the rules take a row's channel from, and that vpk never publishes.
    private const string ChannelFromTheMatrix = "$channel = Get-ReleaseChannel -Matrix $Matrix -Rid $Rid -Track $Track";
    private const string ChannelOption = "'--channel', $channel";
    private const string NeverPublish = "'--publish', 'false'";

    public TestContext TestContext { get; set; } = null!;

    // Release design 3.1, row 1, and 5.1: only a pushed v tag publishes. Fails
    // when the release job has no step "Publish the verified release", or more
    // than one; when its condition is not exactly the pushed-v-tag one; when
    // it does not refuse a run outside release mode and the release identity,
    // a verified tag other than the pushed one, or publish by the verified id;
    // when another step sends draft=false, make_latest, vpk's --publish true
    // or gh release create; or when the rules' upload arguments do not say
    // --publish false, or say --publish true anywhere.
    [TestMethod]
    public void ThePublishStepRunsOnlyForAPushedTag()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(ReleaseWorkflow);
        string rules = ReleaseMatrix.ReadRepositoryFile(RulesFile);
        Assert.IsEmpty(PublishProblems(workflow, rules), string.Join(" ", PublishProblems(workflow, rules)));

        string condition = "        " + TagRunCondition;
        string publishName = StepPrefix + PublishStep;
        (string Name, string Workflow, string Rules)[] doctored =
        [
            ("the publish step for a rehearsal too", ReplaceInStep(workflow, PublishStep, condition, condition + " || github.event_name == 'workflow_dispatch'"), rules),
            ("the publish step on any push", ReplaceInStep(workflow, PublishStep, condition, "        if: github.event_name == 'push'"), rules),
            ("the publish step with no condition", ReplaceInStep(workflow, PublishStep, condition + "\n", ""), rules),
            ("no check of the mode", ReplaceInStep(workflow, PublishStep, PublishLines[0], "if ($false) { throw"), rules),
            ("no check of the pushed tag", ReplaceInStep(workflow, PublishStep, PublishLines[1], "if ($false) { throw"), rules),
            ("published by its tag", ReplaceInStep(workflow, PublishStep, "releases/$releaseId", "releases/tags/$env:TAG"), rules),
            ("no publish step", Changed(workflow, publishName, StepPrefix + "Make it public"), rules),
            ("two publish steps", Changed(workflow, publishName, publishName + "\n        run: echo\n" + publishName), rules),
            ("another step that publishes", ReplaceInStep(workflow, OneDraftStep, "Write-Host \"One draft", "gh api --method PATCH \"repos/x/releases/1\" -F draft=false; Write-Host \"One draft"), rules),
            ("an upload that publishes", ReplaceInStep(workflow, OtherUploadsStep, "upload github @arguments", "upload github @arguments --publish true"), rules),
            ("a release made by gh", ReplaceInStep(workflow, AttachStep, "gh release upload $env:TAG", "gh release create $env:TAG"), rules),
            ("the rules let vpk publish", workflow, Changed(rules, NeverPublish, "'--publish', 'true'")),
        ];
        AssertTeeth(doctored.Select(item => (item.Name, PublishProblems(item.Workflow, item.Rules), item.Workflow + item.Rules != workflow + rules)));
        TestContext.WriteLine($"The publish step and {PublishingWords.Length} publishing words held; {doctored.Length} doctored copies reported.");
    }

    // #437, RW2B: a rehearsal can make no git tag. Its tag is
    // rehearsal-<run number>, which a draft never turns into a git tag, and
    // which the release job reads from prepare. Fails when prepare's
    // rehearsal tag is not that, when the release job's TAG is not prepare's,
    // when an upload does not take that tag, when a step runs git tag or git
    // push, writes a ref or a tag through GitHub's git API, makes a release
    // with gh release create, renames the draft's tag with gh release edit
    // --tag, or when the delete step does not check that no git tag carries
    // the rehearsal's tag.
    [TestMethod]
    public void ARehearsalCanMakeNoGitTag()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(ReleaseWorkflow);
        Assert.IsEmpty(TagProblems(workflow), string.Join(" ", TagProblems(workflow)));

        (string Name, string Workflow)[] doctored =
        [
            ("a rehearsal tagged like a release", Changed(workflow, RehearsalTag, "$tag = \"v$version\"")),
            ("the release job's tag from the ref", Changed(workflow, ReleaseJobTag, "TAG: ${{ github.ref_name }}")),
            ("an upload under another tag", ReplaceInStep(workflow, FirstUploadStep, "-Tag $env:TAG", "-Tag \"v$env:VERSION\"")),
            ("git push", ReplaceInStep(workflow, OneDraftStep, "Write-Host \"One draft", "git push origin \"refs/tags/$env:TAG\"; Write-Host \"One draft")),
            ("git tag", ReplaceInStep(workflow, OneDraftStep, "Write-Host \"One draft", "git tag $env:TAG; Write-Host \"One draft")),
            ("a ref written through the API", ReplaceInStep(workflow, OneDraftStep, "Write-Host \"One draft", "gh api --method POST \"repos/x/git/refs\" -f ref=refs/tags/x; Write-Host \"One draft")),
            ("the draft's tag renamed", ReplaceInStep(workflow, "Set the rehearsal's notes", "--draft=true", "--draft=true --tag v1.1.0")),
            ("no tag check after the deletion", ReplaceInStep(workflow, DeleteStep, "git/matching-refs/tags/", "git/matching-refs/heads/")),
        ];
        AssertTeeth(doctored.Select(item => (item.Name, TagProblems(item.Workflow), item.Workflow != workflow)));
    }

    // Release design 2.6: the release identity is rehearsed only from master,
    // and never keeps its draft. Fails when prepare's metadata step does not
    // refuse a release-identity rehearsal from another ref, does not refuse
    // keep_draft under the release identity, or does not read keep_draft.
    [TestMethod]
    public void AReleaseIdentityRehearsalRunsOnlyFromMasterAndKeepsNoDraft()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(ReleaseWorkflow);
        Assert.IsEmpty(IdentityProblems(workflow), string.Join(" ", IdentityProblems(workflow)));

        (string Name, string Workflow)[] doctored =
        [
            ("from any branch", ReplaceInStep(workflow, MetadataStep, FromMasterOnly, "if ($false) {")),
            ("from another branch", ReplaceInStep(workflow, MetadataStep, "'refs/heads/master'", "'refs/heads/release'")),
            ("keep_draft under the release identity", ReplaceInStep(workflow, MetadataStep, KeepsNoDraft, "if ($false) {")),
            ("keep_draft not read", ReplaceInStep(workflow, MetadataStep, KeepDraftInput, "KEEP_DRAFT_INPUT: 'false'")),
        ];
        AssertTeeth(doctored.Select(item => (item.Name, IdentityProblems(item.Workflow), item.Workflow != workflow)));
    }

    // Release design 2.6 (the critic's S11): the draft's id is read by its tag
    // right after the first upload, also when that upload failed; after every
    // upload exactly one release carries the tag, with that id; and Stage
    // verifies that id. Fails when the first upload is not the release job's
    // first upload step or uploads more than the first row, when the next step
    // is not the id's, runs only on success or does not read the id with
    // Get-DraftId, when the other rows are uploaded before it, when no step
    // between the last upload and Stage checks the id again, or when Stage
    // does not verify the id read early.
    [TestMethod]
    public void TheDraftIdIsReadRightAfterTheFirstUpload()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(ReleaseWorkflow);
        Assert.IsEmpty(DraftIdProblems(workflow), string.Join(" ", DraftIdProblems(workflow)));

        string[] lines = workflow.Split('\n');
        Step draft = Steps(lines).Single(step => step.Name == DraftIdStep);
        Step others = Steps(lines).Single(step => step.Name == OtherUploadsStep);
        string draftText = string.Join('\n', lines[draft.Start..draft.End]) + "\n";
        string swapped = workflow.Replace(draftText, "", StringComparison.Ordinal).Replace(
            string.Join('\n', lines[others.Start..others.End]) + "\n",
            string.Join('\n', lines[others.Start..others.End]) + "\n" + draftText, StringComparison.Ordinal);
        (string Name, string Workflow)[] doctored =
        [
            ("the id read after the other rows", swapped),
            ("the id read only on success", ReplaceInStep(workflow, DraftIdStep, "        " + DraftIdCondition, "        if: success()")),
            ("the id read another way", ReplaceInStep(workflow, DraftIdStep, "$id = Get-DraftId -Release $releases -Tag $env:TAG", "$id = $releases[0].id")),
            ("the first upload a loop", ReplaceInStep(workflow, FirstUploadStep, "$rid = [string] @($matrix.rows)[0].rid", "foreach ($rid in @($matrix.rows.rid)) {}")),
            ("no check after every upload", ReplaceInStep(workflow, OneDraftStep, "if ($id -ne [long] $env:DRAFT_ID)", "if ($false)")),
            ("Stage without the id", ReplaceInStep(workflow, StageStep, " -ExpectedReleaseId $env:DRAFT_ID", "")),
        ];
        AssertTeeth(doctored.Select(item => (item.Name, DraftIdProblems(item.Workflow), item.Workflow != workflow)));
    }

    // Release design 2.6 and 5.1: a rehearsal deletes its own draft and no
    // other release. Fails when the release job has not exactly one step that
    // deletes a release, when that step's condition is not the whole
    // DeleteCondition (a rehearsal, also after a failure, only with the id
    // read early, and keep_draft never under the release identity), when it
    // deletes by anything but that id, or does not first refuse a tag that is
    // not a rehearsal's, or when no step reads the id.
    [TestMethod]
    public void TheRehearsalDeletesOnlyItsOwnDraft()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(ReleaseWorkflow);
        Assert.IsEmpty(DeleteProblems(workflow), string.Join(" ", DeleteProblems(workflow)));

        string condition = "        " + DeleteCondition;
        (string Name, string Workflow)[] doctored =
        [
            ("deleted only on success", ReplaceInStep(workflow, DeleteStep, condition, condition.Replace("always() && ", "", StringComparison.Ordinal))),
            ("deleted in a tag run", ReplaceInStep(workflow, DeleteStep, condition, condition.Replace("github.event_name == 'workflow_dispatch'", "true", StringComparison.Ordinal))),
            ("keep_draft under the release identity", ReplaceInStep(workflow, DeleteStep, condition, condition.Replace(" || needs.prepare.outputs.identity == 'release'", "", StringComparison.Ordinal))),
            ("deleted by its tag", ReplaceInStep(workflow, DeleteStep, "--method DELETE \"repos/$env:GITHUB_REPOSITORY/releases/$env:DRAFT_ID\"", "--method DELETE \"repos/$env:GITHUB_REPOSITORY/releases/tags/$env:TAG\"")),
            ("any tag deleted", ReplaceInStep(workflow, DeleteStep, "'^rehearsal-[1-9][0-9]*$'", "'.*'")),
            ("a second deletion", ReplaceInStep(workflow, OneDraftStep, "Write-Host \"One draft", "gh api --method DELETE \"repos/x/releases/1\"; Write-Host \"One draft")),
            ("the id from another step", ReplaceInStep(workflow, DeleteStep, "DRAFT_ID: ${{ steps.draft.outputs.draft_id }}", "DRAFT_ID: ${{ steps.assets.outputs.release_id }}")),
        ];
        AssertTeeth(doctored.Select(item => (item.Name, DeleteProblems(item.Workflow), item.Workflow != workflow)));
    }

    // Release design 2.6 (OWN): any draft refuses a run, before anything is
    // built, since vpk download with a write token would take a draft's
    // package as a delta base and a draft with the tag would block the first
    // upload. Fails when prepare has no step that throws on a draft, when that
    // step comes after the rows are emitted, or when prepare cannot list
    // drafts (contents: write).
    [TestMethod]
    public void TheReleaseRefusesWhileAnyDraftExists()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(ReleaseWorkflow);
        Assert.IsEmpty(DraftGuardProblems(workflow), string.Join(" ", DraftGuardProblems(workflow)));

        (string Name, string Workflow)[] doctored =
        [
            ("no draft guard", Changed(workflow, StepPrefix + DraftGuardStep, StepPrefix + "Look at the drafts")),
            ("a guard that only says so", ReplaceInStep(workflow, DraftGuardStep, "throw (@($drafts", "Write-Host (@($drafts")),
            ("a guard that reads no draft", ReplaceInStep(workflow, DraftGuardStep, "[bool] $_.draft", "$false")),
            ("prepare cannot list drafts", Changed(workflow, "      # Drafts are listed only with write access, and step 5 must see them.\n      contents: write", "      contents: read")),
        ];
        AssertTeeth(doctored.Select(item => (item.Name, DraftGuardProblems(item.Workflow), item.Workflow != workflow)));
    }

    // Release design 3.1, row 3 (OWN): the build jobs run the test suites
    // and hold only a read token, so their vpk download lists no draft; only
    // prepare and the release job may write. Fails when the workflow's own
    // permissions are not contents: read, when a build job does not say
    // contents: read or says write anywhere in its permissions, or when a job
    // other than prepare and release has contents: write.
    [TestMethod]
    public void TheBuildJobsHoldNoWriteToken()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(ReleaseWorkflow);
        Assert.IsEmpty(TokenProblems(workflow), string.Join(" ", TokenProblems(workflow)));

        string[] lines = workflow.Split('\n');
        Job build = Jobs(lines).Single(job => JobHas(lines, job, MatrixRunner));
        int read = Enumerable.Range(build.Start, build.End - build.Start).First(index => lines[index] == "      contents: read");
        (string Name, string Workflow)[] doctored =
        [
            ("a build job that writes", string.Join('\n', lines.Select((line, index) => index == read ? "      contents: write" : line))),
            ("a build job that may write anything", string.Join('\n', lines.Select((line, index) => index == read ? "      contents: read\n      packages: write" : line))),
            ("a build job with the workflow's token", string.Join('\n', lines.Where((line, index) => index != read && index != read - 1))),
            ("a workflow that writes", Changed(workflow, "permissions:\n  contents: read", "permissions: write-all")),
        ];
        AssertTeeth(doctored.Select(item => (item.Name, TokenProblems(item.Workflow), item.Workflow != workflow)));
    }

    // Release design 3.1, row 3: only the workflow's own token, no repository
    // secret. Fails when release.yml reads secrets., when a GH_TOKEN is set to
    // anything but github.token, or when vpk's --token is given anything but
    // that GH_TOKEN.
    [TestMethod]
    public void TheReleaseUsesOnlyTheWorkflowToken()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(ReleaseWorkflow);
        Assert.IsEmpty(SecretProblems(workflow), string.Join(" ", SecretProblems(workflow)));

        (string Name, string Workflow)[] doctored =
        [
            ("a secret", ReplaceInStep(workflow, OneDraftStep, "Write-Host \"One draft", "Write-Host '${{ secrets.RELEASE_TOKEN }}'; Write-Host \"One draft")),
            ("GH_TOKEN from a secret", Changed(workflow, "    env:\n      GH_TOKEN: ${{ github.token }}", "    env:\n      GH_TOKEN: ${{ secrets.PAT }}")),
            ("vpk given another token", ReplaceInStep(workflow, OtherUploadsStep, "--token $env:GH_TOKEN", "--token $env:OTHER_TOKEN")),
        ];
        AssertTeeth(doctored.Select(item => (item.Name, SecretProblems(item.Workflow), item.Workflow != workflow)));
    }

    // Release design 3.1, row 17, and 5.1: each build job downloads the
    // previous release of its own channel before it packs (as today's
    // release.yml did for the Windows row): only when prepare found no newer
    // release, and a failure loses only the delta. The channel comes from the
    // matrix through Get-VpkDownloadArguments, for the row and the track;
    // only the bases the delta rule allows reach the folder the pack reads,
    // and only under the release identity (a rehearsal-identity run
    // downloads into a folder the pack never reads). Fails when a build job
    // has no download step before its pack step, when that step's condition,
    // continue-on-error, environment or lines differ, or when the rules take
    // the channel from anywhere but the matrix.
    [TestMethod]
    public void EachBuildJobDownloadsItsOwnChannelBeforePacking()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(ReleaseWorkflow);
        string rules = ReleaseMatrix.ReadRepositoryFile(RulesFile);
        Assert.IsEmpty(DownloadProblems(workflow, rules), string.Join(" ", DownloadProblems(workflow, rules)));

        string[] lines = workflow.Split('\n');
        Step download = Steps(lines).Single(step => step.Name == DownloadStep);
        Step pack = Steps(lines).Single(step => step.Name == "Pack the row and start it in a window");
        string downloadText = string.Join('\n', lines[download.Start..download.End]) + "\n";
        string afterPack = workflow.Replace(downloadText, "", StringComparison.Ordinal).Replace(
            string.Join('\n', lines[pack.Start..pack.End]) + "\n",
            string.Join('\n', lines[pack.Start..pack.End]) + "\n" + downloadText, StringComparison.Ordinal);
        (string Name, string Workflow, string Rules)[] doctored =
        [
            ("the download after the pack", afterPack, rules),
            ("no download", Changed(workflow, StepPrefix + DownloadStep, StepPrefix + "Fetch something"), rules),
            ("a download whose failure stops the row", ReplaceInStep(workflow, DownloadStep, "        continue-on-error: true\n", ""), rules),
            ("a download on an older line", ReplaceInStep(workflow, DownloadStep, "        " + DownloadCondition, "        if: always()"), rules),
            ("another row's channel", ReplaceInStep(workflow, DownloadStep, DownloadEnvironment[0], "RID: win-x64"), rules),
            ("every base given to a rehearsal-identity pack", ReplaceInStep(workflow, DownloadStep, DownloadLines[3], "if ($false) {"), rules),
            ("no delta rule", ReplaceInStep(workflow, DownloadStep, DownloadLines[2], "$bases = $downloaded"), rules),
            ("the channel written in the rules", workflow, Changed(rules, FunctionText(rules, "Get-VpkDownloadArguments"), Changed(FunctionText(rules, "Get-VpkDownloadArguments"), ChannelFromTheMatrix, "$channel = 'stable'"))),
        ];
        AssertTeeth(doctored.Select(item => (item.Name, DownloadProblems(item.Workflow, item.Rules), item.Workflow + item.Rules != workflow + rules)));
    }

    // #437, RW2B: the release attaches the new app's install page,
    // docs/guide-v11/installing.md, as INSTALLING.md, not the Windows Forms
    // USER_GUIDE.md. Fails when release.yml names USER_GUIDE.md outside a
    // comment, when prepare does not require the install page, when the
    // attach step does not attach INSTALLING.md, or when the verifier's rows
    // mode does not take INSTALLING.md from the install page.
    [TestMethod]
    public void TheReleaseAttachesTheInstallPageNotTheUserGuide()
    {
        string workflow = ReleaseMatrix.ReadRepositoryFile(ReleaseWorkflow);
        string verifier = ReleaseMatrix.ReadRepositoryFile(Verifier);
        Assert.IsEmpty(DocumentProblems(workflow, verifier), string.Join(" ", DocumentProblems(workflow, verifier)));

        (string Name, string Workflow, string Verifier)[] doctored =
        [
            ("the User Guide required", ReplaceInStep(workflow, MetadataStep, "'docs/guide-v11/installing.md', 'UPGRADE_NOTES.md'", "'docs/USER_GUIDE.md', 'UPGRADE_NOTES.md'"), verifier),
            ("the User Guide attached", ReplaceInStep(workflow, AttachStep, "'INSTALLING.md'", "'USER_GUIDE.md'"), verifier),
            ("the verifier's rows taking the User Guide", workflow, Changed(verifier, "$documents['INSTALLING.md'] = Join-Path $repoRoot 'docs/guide-v11/installing.md'", "$documents['INSTALLING.md'] = Join-Path $repoRoot 'docs/USER_GUIDE.md'")),
        ];
        AssertTeeth(doctored.Select(item => (item.Name, DocumentProblems(item.Workflow, item.Verifier), item.Workflow + item.Verifier != workflow + verifier)));
    }

    // #437, RW2B: a rehearsal can neither publish nor tag through a script
    // that release.yml runs, since the release job's token may write and
    // the text tests above read only the workflow. Fails when a script under
    // .github/scripts writes to GitHub's API (POST, PATCH, PUT or DELETE),
    // sends draft=false or make_latest, runs gh release create, edit, delete
    // or upload, runs git tag or git push, or gives vpk --publish true; the
    // workflow's own steps are judged by the tests above. A comment line is
    // not code.
    [TestMethod]
    public void NoScriptTheReleaseRunsCanPublishOrTag()
    {
        string root = ReleaseMatrix.RepositoryRoot();
        Dictionary<string, string> scripts = Directory.GetFiles(Path.Combine(root, ".github", "scripts"))
            .Select(path => ".github/scripts/" + Path.GetFileName(path))
            .ToDictionary(path => path, ReleaseMatrix.ReadRepositoryFile, StringComparer.Ordinal);
        Assert.IsTrue(scripts.ContainsKey(Verifier) && scripts.ContainsKey(RulesFile), "The release scripts were not found under .github/scripts.");
        Assert.IsEmpty(ScriptProblems(scripts), string.Join(" ", ScriptProblems(scripts)));

        (string Name, string Script, string What, string With)[] doctored =
        [
            ("the verifier publishes", Verifier, "function Get-DraftRelease {", "function Get-DraftRelease {\n    gh api --method PATCH \"repos/$Repository/releases/1\" -F draft=false"),
            ("the verifier sets Latest", Verifier, "function Get-DraftRelease {", "function Get-DraftRelease {\n    $x = @{ make_latest = 'true' }"),
            ("the rules push a tag", RulesFile, "function Get-DraftId {", "function Get-DraftId {\n    git push origin --tags"),
            ("the rules make a tag", RulesFile, "function Get-DraftId {", "function Get-DraftId {\n    & git tag rehearsal-1"),
            ("the rules make a release", RulesFile, "function Get-DraftId {", "function Get-DraftId {\n    gh release create v1.1.0"),
            ("the rules let vpk publish", RulesFile, NeverPublish, "'--publish', 'true'"),
            ("a REST write", RulesFile, "function Get-DraftId {", "function Get-DraftId {\n    Invoke-RestMethod -Method Delete -Uri $uri"),
        ];
        AssertTeeth(doctored.Select(item =>
        {
            Dictionary<string, string> copy = new(scripts, StringComparer.Ordinal) { [item.Script] = Changed(scripts[item.Script], item.What, item.With) };
            return (item.Name, ScriptProblems(copy), copy[item.Script] != scripts[item.Script]);
        }));
        TestContext.WriteLine($"{scripts.Count} scripts read; {doctored.Length} doctored copies reported.");
    }

    // Each doctored copy must differ from the file and be reported.
    private static void AssertTeeth(IEnumerable<(string Name, List<string> Problems, bool Doctored)> doctored)
    {
        foreach ((string name, List<string> problems, bool changed) in doctored)
        {
            Assert.IsTrue(changed, "The file was not doctored: " + name);
            Assert.IsNotEmpty(problems, "Not reported: " + name);
        }
    }

    // ---------------------------------------------------------------- checks

    private static List<string> PublishProblems(string workflow, string rules)
    {
        List<string> problems = [];
        string[] lines = workflow.Split('\n');
        List<Step> steps = Steps(lines);
        List<Step> publish = [.. steps.Where(step => step.Name == PublishStep)];
        if (publish.Count != 1)
        {
            problems.Add($"release.yml has {publish.Count} steps \"{PublishStep}\", not one.");
        }
        else
        {
            Step step = publish[0];
            List<string> conditions = Conditions(lines, step);
            if (conditions.Count != 1 || conditions[0] != TagRunCondition)
            {
                problems.Add($"\"{PublishStep}\" has the conditions [{string.Join("; ", conditions)}], not only '{TagRunCondition}'.");
            }

            string code = Code(lines, step);
            problems.AddRange(PublishLines.Where(line => !code.Contains(line, StringComparison.Ordinal)).Select(line => $"\"{PublishStep}\" lacks \"{line}\"."));
        }

        foreach (Step step in steps.Where(step => step.Name != PublishStep))
        {
            string code = Code(lines, step);
            foreach (string word in PublishingWords.Where(word => code.Contains(word, StringComparison.OrdinalIgnoreCase)))
            {
                problems.Add($"\"{step.Name}\" says \"{word}\"; only \"{PublishStep}\" publishes.");
            }
        }

        if (!FunctionText(rules, "Get-VpkUploadArguments").Contains(NeverPublish, StringComparison.Ordinal))
        {
            problems.Add($"Get-VpkUploadArguments does not pass {NeverPublish}.");
        }

        if (rules.Contains("'--publish', 'true'", StringComparison.Ordinal))
        {
            problems.Add("ReleaseRules.psm1 passes vpk '--publish', 'true'.");
        }

        return problems;
    }

    private static List<string> TagProblems(string workflow)
    {
        List<string> problems = [];
        string[] lines = workflow.Split('\n');
        List<Step> steps = Steps(lines);
        if (!StepCode(lines, steps, MetadataStep).Contains(RehearsalTag, StringComparison.Ordinal))
        {
            problems.Add($"prepare does not give a rehearsal the tag rehearsal-<run number> ({RehearsalTag}).");
        }

        Job? release = Jobs(lines).FirstOrDefault(job => job.Key == "release");
        if (release is null || !lines[release.Start..release.End].Any(line => line.Trim() == ReleaseJobTag))
        {
            problems.Add($"The release job does not take its tag from prepare ({ReleaseJobTag}).");
        }

        foreach (Step step in steps.Where(step => Code(lines, step).Contains("Get-VpkUploadArguments", StringComparison.Ordinal)))
        {
            if (!Code(lines, step).Contains("-Tag $env:TAG ", StringComparison.Ordinal))
            {
                problems.Add($"\"{step.Name}\" uploads under another tag than prepare's.");
            }
        }

        foreach (Step step in steps)
        {
            foreach (string line in CodeLines(lines, step))
            {
                if (TagWriting().IsMatch(line))
                {
                    problems.Add($"\"{step.Name}\" can make or move a git tag: \"{line.Trim()}\".");
                }

                if (line.Contains("gh release edit", StringComparison.Ordinal) && Regex.IsMatch(line, @"\s--tag\b"))
                {
                    problems.Add($"\"{step.Name}\" renames the draft's tag: \"{line.Trim()}\".");
                }
            }
        }

        if (!StepCode(lines, steps, DeleteStep).Contains("git/matching-refs/tags/$env:TAG", StringComparison.Ordinal))
        {
            problems.Add($"\"{DeleteStep}\" does not check that no git tag carries the rehearsal's tag.");
        }

        return problems;
    }

    private static List<string> IdentityProblems(string workflow)
    {
        string[] lines = workflow.Split('\n');
        Step? meta = Steps(lines).FirstOrDefault(step => step.Name == MetadataStep);
        if (meta is null)
        {
            return [$"release.yml has no step \"{MetadataStep}\"."];
        }

        string text = string.Join('\n', lines[meta.Start..meta.End]);
        List<string> problems = [];
        foreach (string refusal in new[] { FromMasterOnly, KeepsNoDraft })
        {
            int at = text.IndexOf(refusal, StringComparison.Ordinal);
            int close = at < 0 ? -1 : text.IndexOf('}', at + refusal.Length);
            if (at < 0 || close < 0 || !text[(at + refusal.Length)..close].Contains("throw", StringComparison.Ordinal))
            {
                problems.Add($"\"{MetadataStep}\" does not throw on \"{refusal}\".");
            }
        }

        if (!lines[meta.Start..meta.End].Any(line => line.Trim() == KeepDraftInput))
        {
            problems.Add($"\"{MetadataStep}\" does not read keep_draft ({KeepDraftInput}).");
        }

        return problems;
    }

    private static List<string> DraftIdProblems(string workflow)
    {
        List<string> problems = [];
        string[] lines = workflow.Split('\n');
        List<Step> steps = [.. Steps(lines).Where(step => step.Job == "release")];
        List<int> uploads = [.. Enumerable.Range(0, steps.Count).Where(index => Code(lines, steps[index]).Contains("upload github @arguments", StringComparison.Ordinal))];
        int first = steps.FindIndex(step => step.Name == FirstUploadStep);
        if (uploads.Count == 0 || first != uploads[0])
        {
            return [$"The release job's first upload step is not \"{FirstUploadStep}\"."];
        }

        string firstCode = Code(lines, steps[first]);
        if (!lines[steps[first].Start..steps[first].End].Any(line => line.Trim() == "id: first") ||
            !firstCode.Contains("$rid = [string] @($matrix.rows)[0].rid", StringComparison.Ordinal) ||
            !firstCode.Contains(" -First)", StringComparison.Ordinal) || firstCode.Contains("foreach", StringComparison.Ordinal))
        {
            problems.Add($"\"{FirstUploadStep}\" (id first) does not upload the matrix's first row alone into a new draft (-First).");
        }

        Step? next = first + 1 < steps.Count ? steps[first + 1] : null;
        if (next is null || next.Name != DraftIdStep)
        {
            problems.Add($"The step after \"{FirstUploadStep}\" is not \"{DraftIdStep}\".");
        }
        else
        {
            if (Conditions(lines, next) is not [DraftIdCondition])
            {
                problems.Add($"\"{DraftIdStep}\" does not run with '{DraftIdCondition}', so a failed upload's draft would have no id.");
            }

            string code = Code(lines, next);
            if (!lines[next.Start..next.End].Any(line => line.Trim() == "id: draft") ||
                !code.Contains("$id = Get-DraftId -Release $releases -Tag $env:TAG", StringComparison.Ordinal) ||
                !code.Contains("\"draft_id=$id\" >> $env:GITHUB_OUTPUT", StringComparison.Ordinal))
            {
                problems.Add($"\"{DraftIdStep}\" does not give the id of the one draft with the tag as draft_id.");
            }
        }

        int stage = steps.FindIndex(step => step.Name == StageStep);
        int check = steps.FindIndex(step => step.Name == OneDraftStep);
        if (check < 0 || check < uploads[^1] || (stage >= 0 && check > stage) ||
            !Code(lines, steps[check]).Contains("if ($id -ne [long] $env:DRAFT_ID)", StringComparison.Ordinal))
        {
            problems.Add($"No step between the last upload and Stage checks that the one draft is still the one whose id was read after the first upload (\"{OneDraftStep}\").");
        }

        if (stage < 0 || !Code(lines, steps[stage]).Contains("-ExpectedReleaseId $env:DRAFT_ID", StringComparison.Ordinal))
        {
            problems.Add($"\"{StageStep}\" does not verify the draft whose id was read early (-ExpectedReleaseId $env:DRAFT_ID).");
        }

        return problems;
    }

    private static List<string> DeleteProblems(string workflow)
    {
        List<string> problems = [];
        string[] lines = workflow.Split('\n');
        List<Step> steps = Steps(lines);
        List<Step> deleting = [.. steps.Where(step => Regex.IsMatch(Code(lines, step), @"--method\s+DELETE\b"))];
        if (deleting.Count != 1 || deleting[0].Name != DeleteStep || deleting[0].Job != "release")
        {
            problems.Add($"Release.yml deletes in [{string.Join(", ", deleting.Select(step => step.Name))}], not only in the release job's \"{DeleteStep}\".");
            return problems;
        }

        Step delete = deleting[0];
        if (Conditions(lines, delete) is not [DeleteCondition])
        {
            problems.Add($"\"{DeleteStep}\" runs under [{string.Join("; ", Conditions(lines, delete))}], not '{DeleteCondition}'.");
        }

        if (!lines[delete.Start..delete.End].Any(line => line.Trim() == "DRAFT_ID: ${{ steps.draft.outputs.draft_id }}"))
        {
            problems.Add($"\"{DeleteStep}\" does not take the id read after the first upload.");
        }

        string code = Code(lines, delete);
        List<string> deletions = [.. CodeLines(lines, delete).Where(line => Regex.IsMatch(line, @"--method\s+DELETE\b"))];
        if (deletions is not [string only] || !only.Contains("--method DELETE \"repos/$env:GITHUB_REPOSITORY/releases/$env:DRAFT_ID\"", StringComparison.Ordinal))
        {
            problems.Add($"\"{DeleteStep}\" deletes by something other than the draft's id: {string.Join(" | ", deletions.Select(line => line.Trim()))}.");
        }

        if (!code.Contains("if ($env:TAG -cnotmatch '^rehearsal-[1-9][0-9]*$') { throw", StringComparison.Ordinal) ||
            !code.Contains("if (-not $release.draft -or $release.tag_name -cne $env:TAG) { throw", StringComparison.Ordinal))
        {
            problems.Add($"\"{DeleteStep}\" does not refuse a tag that is not a rehearsal's, or a release that is not its draft.");
        }

        return problems;
    }

    private static List<string> DraftGuardProblems(string workflow)
    {
        List<string> problems = [];
        string[] lines = workflow.Split('\n');
        List<Step> prepare = [.. Steps(lines).Where(step => step.Job == "prepare")];
        int guard = prepare.FindIndex(step => step.Name == DraftGuardStep);
        int rows = prepare.FindIndex(step => step.Name == "Emit the rows from the matrix");
        if (guard < 0)
        {
            problems.Add($"prepare has no step \"{DraftGuardStep}\".");
        }
        else
        {
            string code = Code(lines, prepare[guard]);
            if (!code.Contains("Where-Object { $null -ne $_ -and [bool] $_.draft }", StringComparison.Ordinal) ||
                !code.Contains("throw (@($drafts", StringComparison.Ordinal))
            {
                problems.Add($"\"{DraftGuardStep}\" does not throw on a draft.");
            }

            if (rows < 0 || rows < guard)
            {
                problems.Add($"\"{DraftGuardStep}\" does not come before the rows are emitted.");
            }
        }

        Job? job = Jobs(lines).FirstOrDefault(found => found.Key == "prepare");
        if (job is null || !JobHas(lines, job, "contents: write"))
        {
            problems.Add("prepare cannot list drafts: it has no contents: write.");
        }

        return problems;
    }

    private static List<string> TokenProblems(string workflow)
    {
        List<string> problems = [];
        string[] lines = workflow.Split('\n');
        int top = Array.IndexOf(lines, "permissions:");
        if (top < 0 || top + 1 >= lines.Length || lines[top + 1] != "  contents: read" || (top + 2 < lines.Length && lines[top + 2].StartsWith("  ", StringComparison.Ordinal) && !lines[top + 2].TrimStart().StartsWith('#')))
        {
            problems.Add("release.yml's own permissions are not only contents: read.");
        }

        List<Job> jobs = Jobs(lines);
        List<Job> builds = [.. jobs.Where(job => JobHas(lines, job, MatrixRunner))];
        if (builds.Count == 0)
        {
            problems.Add("release.yml has no build job on the matrix's runner.");
        }

        foreach (Job build in builds)
        {
            List<string> permissions = JobPermissions(lines, build);
            if (!permissions.Contains("contents: read") || permissions.Any(line => line.Contains("write", StringComparison.Ordinal)))
            {
                problems.Add($"The build job '{build.Key}' has the permissions [{string.Join("; ", permissions)}], not contents: read alone.");
            }
        }

        foreach (Job job in jobs.Where(job => job.Key is not "prepare" and not "release"))
        {
            if (JobPermissions(lines, job).Any(line => line.Contains("write", StringComparison.Ordinal)))
            {
                problems.Add($"The job '{job.Key}' may write; only prepare and release may.");
            }
        }

        return problems;
    }

    private static List<string> SecretProblems(string workflow)
    {
        List<string> problems = [];
        string[] code = [.. workflow.Split('\n').Where(line => !line.TrimStart().StartsWith('#'))];
        problems.AddRange(code.Where(line => line.Contains("secrets.", StringComparison.OrdinalIgnoreCase)).Select(line => $"release.yml reads a secret: \"{line.Trim()}\"."));
        problems.AddRange(code.Where(line => line.Trim().StartsWith("GH_TOKEN:", StringComparison.Ordinal) && line.Trim() != "GH_TOKEN: ${{ github.token }}")
            .Select(line => $"release.yml sets GH_TOKEN to something other than the workflow's token: \"{line.Trim()}\"."));
        foreach (string line in code.Where(line => line.Contains("--token", StringComparison.Ordinal)))
        {
            if (!Regex.IsMatch(line, @"--token \$env:GH_TOKEN(?:\s|$)") || Regex.Matches(line, "--token").Count != 1)
            {
                problems.Add($"release.yml gives vpk another token: \"{line.Trim()}\".");
            }
        }

        return problems;
    }

    private static List<string> DownloadProblems(string workflow, string rules)
    {
        List<string> problems = [];
        string[] lines = workflow.Split('\n');
        List<Job> builds = [.. Jobs(lines).Where(job => JobHas(lines, job, MatrixRunner))];
        if (builds.Count == 0)
        {
            problems.Add("release.yml has no build job on the matrix's runner.");
        }

        foreach (Job build in builds)
        {
            List<Step> steps = [.. Steps(lines).Where(step => step.Job == build.Key)];
            int download = steps.FindIndex(step => step.Name == DownloadStep);
            int pack = steps.FindIndex(step => Code(lines, step).Contains("./.github/scripts/Pack-PaperRoute.ps1", StringComparison.Ordinal));
            if (download < 0 || pack < 0 || download > pack)
            {
                problems.Add($"The build job '{build.Key}' has no step \"{DownloadStep}\" before its pack.");
                continue;
            }

            Step step = steps[download];
            string[] text = [.. lines[step.Start..step.End].Select(line => line.Trim())];
            if (Conditions(lines, step) is not [DownloadCondition])
            {
                problems.Add($"\"{DownloadStep}\" does not run only with '{DownloadCondition}'.");
            }

            if (!text.Contains("continue-on-error: true"))
            {
                problems.Add($"\"{DownloadStep}\" has no continue-on-error: true, so a failed download would stop the row.");
            }

            problems.AddRange(DownloadEnvironment.Where(line => !text.Contains(line)).Select(line => $"\"{DownloadStep}\" lacks \"{line}\"."));
            string code = Code(lines, step);
            problems.AddRange(DownloadLines.Where(line => !code.Contains(line, StringComparison.Ordinal)).Select(line => $"\"{DownloadStep}\" lacks \"{line}\"."));
            int gate = code.IndexOf(DownloadLines[3], StringComparison.Ordinal);
            int seeds = code.IndexOf(DownloadLines[4], StringComparison.Ordinal);
            if (gate >= 0 && (seeds < gate || !code[gate..seeds].Contains("exit 0", StringComparison.Ordinal)))
            {
                problems.Add($"\"{DownloadStep}\" gives bases to the pack under another identity than the release identity.");
            }
        }

        string function = FunctionText(rules, "Get-VpkDownloadArguments");
        if (!function.Contains(ChannelFromTheMatrix, StringComparison.Ordinal) || !function.Contains(ChannelOption, StringComparison.Ordinal))
        {
            problems.Add("Get-VpkDownloadArguments does not take the channel from the matrix for the row and the track.");
        }

        return problems;
    }

    private static List<string> DocumentProblems(string workflow, string verifier)
    {
        List<string> problems = [];
        string[] lines = workflow.Split('\n');
        problems.AddRange(lines.Where(line => !line.TrimStart().StartsWith('#') && line.Contains("USER_GUIDE.md", StringComparison.Ordinal))
            .Select(line => $"release.yml names the Windows Forms User Guide: \"{line.Trim()}\"."));
        List<Step> steps = Steps(lines);
        if (!StepCode(lines, steps, MetadataStep).Contains("@($notesPath, 'docs/guide-v11/installing.md', ", StringComparison.Ordinal))
        {
            problems.Add("prepare does not require docs/guide-v11/installing.md.");
        }

        if (!StepCode(lines, steps, AttachStep).Contains("$required = @('RELEASE_NOTES.md', 'INSTALLING.md', ", StringComparison.Ordinal))
        {
            problems.Add($"\"{AttachStep}\" does not attach INSTALLING.md.");
        }

        if (!verifier.Contains("$documents['INSTALLING.md'] = Join-Path $repoRoot 'docs/guide-v11/installing.md'", StringComparison.Ordinal))
        {
            problems.Add("Verify-ReleaseAssets.ps1's rows mode does not take INSTALLING.md from docs/guide-v11/installing.md.");
        }

        return problems;
    }

    private static List<string> ScriptProblems(Dictionary<string, string> scripts)
    {
        List<string> problems = [];
        foreach ((string path, string text) in scripts.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            foreach (string line in text.Split('\n').Where(line => !line.TrimStart().StartsWith('#')))
            {
                if (ScriptWrite().IsMatch(line))
                {
                    problems.Add($"{path} can publish or tag: \"{line.Trim()}\".");
                }
            }
        }

        return problems;
    }

    // ---------------------------------------------------------------- reading

    // A job under "jobs:", from its key's line to the line after its last.
    private sealed record Job(string Key, int Start, int End);

    // A step: its job, its name, its first line and the line after its last.
    private sealed record Step(string Job, string Name, int Start, int End);

    private static List<Job> Jobs(string[] lines)
    {
        List<Job> jobs = [];
        int start = Array.IndexOf(lines, "jobs:");
        if (start < 0)
        {
            return jobs;
        }

        (string Key, int Start)? open = null;
        for (int index = start + 1; index <= lines.Length; index++)
        {
            bool end = index == lines.Length || (lines[index].Length > 0 && !char.IsWhiteSpace(lines[index][0]) && !lines[index].StartsWith('#'));
            Match key = end ? Match.Empty : JobKey().Match(lines[index]);
            if ((end || key.Success) && open is (string openKey, int openStart))
            {
                jobs.Add(new Job(openKey, openStart, index));
                open = null;
            }

            if (end)
            {
                break;
            }

            if (key.Success)
            {
                open = (key.Groups[1].Value, index);
            }
        }

        return jobs;
    }

    private static List<Step> Steps(string[] lines)
    {
        List<Step> steps = [];
        foreach (Job job in Jobs(lines))
        {
            List<int> starts = [.. Enumerable.Range(job.Start, job.End - job.Start).Where(index => lines[index].StartsWith(StepPrefix, StringComparison.Ordinal))];
            for (int k = 0; k < starts.Count; k++)
            {
                int end = k + 1 < starts.Count ? starts[k + 1] : job.End;
                steps.Add(new Step(job.Key, lines[starts[k]][StepPrefix.Length..].Trim(), starts[k], end));
            }
        }

        return steps;
    }

    // Whether a job has a line of its own (four spaces in, before its steps)
    // or under its permissions that reads, trimmed, as given.
    private static bool JobHas(string[] lines, Job job, string text) =>
        lines[job.Start..job.End].TakeWhile(line => line.TrimEnd() != "    steps:").Any(line => line.Trim() == text);

    // The trimmed lines under a job's own "permissions:".
    private static List<string> JobPermissions(string[] lines, Job job)
    {
        List<string> found = [];
        int at = Array.FindIndex(lines, job.Start, job.End - job.Start, line => line.TrimEnd() == "    permissions:");
        for (int index = at + 1; at >= 0 && index < job.End && lines[index].StartsWith("      ", StringComparison.Ordinal); index++)
        {
            if (!lines[index].TrimStart().StartsWith('#'))
            {
                found.Add(lines[index].Trim());
            }
        }

        if (at >= 0 && lines[at].Trim() != "permissions:")
        {
            found.Add(lines[at].Trim());
        }

        return found;
    }

    // A step's conditions: its lines "if: ..." eight spaces in.
    private static List<string> Conditions(string[] lines, Step step) =>
        [.. lines[step.Start..step.End].Where(line => line.StartsWith("        if:", StringComparison.Ordinal)).Select(line => line.Trim())];

    private static IEnumerable<string> CodeLines(string[] lines, Step step) =>
        lines[step.Start..step.End].Where(line => !line.TrimStart().StartsWith('#'));

    private static string Code(string[] lines, Step step) => string.Join('\n', CodeLines(lines, step));

    private static string StepCode(string[] lines, List<Step> steps, string name) =>
        steps.FirstOrDefault(step => step.Name == name) is Step step ? Code(lines, step) : "";

    // A function of the rules file, from its line to the next function.
    private static string FunctionText(string rules, string name)
    {
        int at = rules.IndexOf("function " + name + " {", StringComparison.Ordinal);
        if (at < 0)
        {
            return "";
        }

        int next = rules.IndexOf("\nfunction ", at + 1, StringComparison.Ordinal);
        return next < 0 ? rules[at..] : rules[at..next];
    }

    // The text with its first occurrence of what replaced; the same text when
    // there is none, which the teeth then report as not doctored.
    private static string Changed(string text, string what, string with)
    {
        int at = text.IndexOf(what, StringComparison.Ordinal);
        return at < 0 ? text : string.Concat(text.AsSpan(0, at), with, text.AsSpan(at + what.Length));
    }

    // The workflow with the first occurrence of what, inside the named step,
    // replaced.
    private static string ReplaceInStep(string workflow, string stepName, string what, string with)
    {
        string[] lines = workflow.Split('\n');
        Step? step = Steps(lines).FirstOrDefault(found => found.Name == stepName);
        if (step is null)
        {
            return workflow;
        }

        string before = string.Join('\n', lines[..step.Start]);
        string inside = string.Join('\n', lines[step.Start..step.End]);
        string after = string.Join('\n', lines[step.End..]);
        return before + "\n" + Changed(inside, what, with) + (step.End < lines.Length ? "\n" + after : "");
    }

    [GeneratedRegex(@"^  ([A-Za-z_][A-Za-z0-9_-]*):\s*$")]
    private static partial Regex JobKey();

    // A line that makes, moves or deletes a git tag or ref: git tag or git push
    // where a command starts, a write to GitHub's git refs or tags, or a release
    // made by gh.
    [GeneratedRegex(@"(?:^\s*|[;&|(]\s*)git\s+(?:tag|push)\b|--method\s+(?:POST|PATCH|PUT|DELETE)\b[^\n]*git/(?:refs|tags)|gh\s+release\s+create\b", RegexOptions.IgnoreCase)]
    private static partial Regex TagWriting();

    // A script line that can publish a release or make a tag: a write to
    // GitHub's API, draft=false or make_latest, a gh release command that
    // changes a release, git tag or git push, or vpk's --publish true.
    [GeneratedRegex(@"(?:--method|-X|-Method)\s+['""]?(?:POST|PATCH|PUT|DELETE)\b|draft\s*[=:]\s*['""]?false|make_latest|gh\s+release\s+(?:create|edit|delete|delete-asset|upload)\b|(?:^|[\s;&|(])git\s+(?:tag|push)\b|--publish['"",\s]+true\b", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptWrite();
}
