using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PaperRoute.Desktop.Tests.Release;

// The packing script and what every pack rests on (release design 2.4 and
// 5.1, build 22 / PK1b): the shipped program name, one script that packs,
// one Velopack version, and a packed program that is started with a window
// before a pack counts. Each test reads repository files only, so it runs the
// same on every system and is skipped on none, and each check is run once
// more on a doctored copy held in memory that must report the fault (its
// teeth). The script's own arguments are checked by its dry run in
// ManualCertification/Test-PackRules.ps1.
[TestClass]
public sealed partial class PackScriptTests
{
    private const string PackScript = ".github/scripts/Pack-PaperRoute.ps1";
    private const string RulesFile = ".github/scripts/ReleaseRules.psm1";
    private const string DesktopProject = "PaperRoute.Desktop/PaperRoute.Desktop.csproj";
    private const string DevelopmentName = "PaperRoute.Desktop";
    private const string ShipCondition = "'$(PaperRouteShipName)'=='true'";
    private const string WindowStep = "packed start with a window";
    private const string SignatureLine = "Invoke-Step 'packed signature checks' {";
    private const string VerdictLine = "Invoke-Step 'signature verdict' {";

    // Files that may still hold a pack call until the pull requests that move
    // them onto the packing script (CS1: the candidate script; RW2: the
    // release workflow). A file that no longer packs must leave the list.
    private static readonly string[] ShrinkingAllowList =
    [
        ".github/workflows/release.yml",
        "ManualCertification/Build-ReleaseCandidate.ps1",
    ];

    // Files that still sign ad hoc by hand, each with the one pull request
    // that moves it onto Invoke-AdHocSigning in ReleaseRules.psm1 (release
    // design 2.5.1, step 1). PK2 left build.yml's step "Sign the published
    // trial ad hoc where macOS needs it" as it was, because many pull requests
    // were changing build.yml at once; it signs on Apple silicon only, where
    // the shared function signs on both Mac rows. Its owner is the start-up
    // design's A1 (build 6), which reworks the macOS job's signing anyway. A
    // file that no longer signs by hand must leave the list.
    private static readonly (string Path, string Owner)[] HandSigningAllowList =
    [
        (".github/workflows/build.yml", "build 6 / A1"),
    ];

    // The scripts v0.4 and v0.5 were certified with, kept as records
    // (Build-ReleaseCandidate.ps1 says so). They pack with that time's vpk,
    // and each accepts only its own release's version, so neither can pack a
    // new release; the exemption holds only while that rule stands.
    private static readonly (string Path, string VersionRule)[] HistoricalScripts =
    [
        ("ManualCertification/Build-V04ReleaseCandidate.ps1", @"[ValidatePattern('^0\.4\.0"),
        ("ManualCertification/Build-V05ReleaseCandidate.ps1", @"[ValidatePattern('^0\.5\.0"),
    ];

    // The packing script's parameters as the release design names them, and
    // the dry run and host stand-in its tests use, and SkipFileDialog (macOS
    // design MC2, #451), which only leaves the file dialog out of the Mac
    // platform check's window call and skips no step: none can skip a step.
    private static readonly string[] PackScriptParameters =
        ["Rid", "Mode", "Identity", "Track", "Version", "OutputDirectory", "ReleaseNotes", "PublishDirectory", "DryRun", "HostSystem", "SkipFileDialog"];

    private static readonly string[] ScriptExtensions = [".yml", ".yaml", ".ps1", ".psm1", ".sh", ".cmd", ".bat"];
    private static readonly string[] ProjectExtensions = [".csproj", ".vbproj", ".fsproj", ".props", ".targets"];
    private static readonly string[] SkippedFolders = ["bin", "obj", "TestResults", "artifacts", "node_modules"];

    public TestContext TestContext { get; set; } = null!;

    // Fails when the Desktop project does not set PaperRouteTracker under
    // PaperRouteShipName (until SW1) or by default (after), when anything
    // else in the project or in a Directory.Build file on its path sets the
    // name, or when the packing script does not publish with the property
    // while the project needs it.
    [TestMethod]
    public void TheShippedNameIsPaperRouteTracker()
    {
        ReleaseMatrix matrix = ReleaseMatrix.Load();
        string project = ReleaseMatrix.ReadRepositoryFile(DesktopProject);
        string script = ReleaseMatrix.ReadRepositoryFile(PackScript);
        Dictionary<string, string> buildFiles = DirectoryBuildFiles();
        List<string> problems = ShippedNameProblems(project, script, matrix.Program, buildFiles);
        Assert.IsEmpty(problems, $"Packs must ship the program as {matrix.Program}, the name every installed 1.0.x starts: " + string.Join(" ", problems));
        TestContext.WriteLine($"Directory.Build files on the Desktop project's path: {(buildFiles.Count == 0 ? "none" : string.Join(", ", buildFiles.Keys))}.");

        // Teeth: a misspelt property, another name, no conditional name, the
        // conditional name before the default (which then overrides it), a
        // name set back in a conditional group or under another condition, a
        // name set in a Directory.Build file, and a script that does not pass
        // the property are each reported.
        const string Conditional = "<AssemblyName Condition=\"'$(PaperRouteShipName)' == 'true'\">PaperRouteTracker</AssemblyName>";
        const string Default = "<AssemblyName>PaperRoute.Desktop</AssemblyName>";
        Assert.IsTrue(project.Contains(Conditional, StringComparison.Ordinal) && project.Contains(Default, StringComparison.Ordinal) && project.Contains("</Project>", StringComparison.Ordinal),
            "The Desktop project has no default and conditional AssemblyName to doctor.");
        string withoutConditional = project.Replace(Conditional, "", StringComparison.Ordinal);
        string Appended(string text) => project.Replace("</Project>", text + "\n</Project>", StringComparison.Ordinal);
        const string BuildProps = "<Project>\n  <PropertyGroup>\n    <AssemblyName>PaperRoute.Desktop</AssemblyName>\n  </PropertyGroup>\n</Project>\n";
        (string What, string Project, string Script, Dictionary<string, string> BuildFiles)[] faults =
        [
            ("a misspelt property", project.Replace("$(PaperRouteShipName)", "$(PaperRouteShippingName)", StringComparison.Ordinal), script, buildFiles),
            ("another shipped name", project.Replace(">PaperRouteTracker</AssemblyName>", ">PaperRoute.Tracker</AssemblyName>", StringComparison.Ordinal), script, buildFiles),
            ("no conditional name", withoutConditional, script, buildFiles),
            ("the conditional name before the default", withoutConditional.Replace(Default, Conditional + "\n    " + Default, StringComparison.Ordinal), script, buildFiles),
            ("the development name set back in a conditional group", Appended("  <PropertyGroup Condition=\"'$(Configuration)' == 'Release'\"><AssemblyName>PaperRoute.Desktop</AssemblyName></PropertyGroup>"), script, buildFiles),
            ("a name under another condition", Appended("  <PropertyGroup><AssemblyName Condition=\"'$(Configuration)' == 'Release'\">PaperRoute.Desktop</AssemblyName></PropertyGroup>"), script, buildFiles),
            ("a name set in a target", Appended("  <Target Name=\"Rename\" BeforeTargets=\"Build\"><PropertyGroup><AssemblyName>PaperRoute.Desktop</AssemblyName></PropertyGroup></Target>"), script, buildFiles),
            ("a name set in Directory.Build.props", project, script, new Dictionary<string, string>(buildFiles) { ["Directory.Build.props"] = BuildProps }),
            ("a name set in PaperRoute.Desktop/Directory.Build.targets", project, script, new Dictionary<string, string>(buildFiles) { ["PaperRoute.Desktop/Directory.Build.targets"] = BuildProps }),
            ("a script that does not pass the property", project, script.Replace("'-p:PaperRouteShipName=true'", "'-p:PaperRouteShipName=false'", StringComparison.Ordinal), buildFiles),
        ];
        foreach ((string what, string doctoredProject, string doctoredScript, Dictionary<string, string> doctoredBuildFiles) in faults)
        {
            Assert.IsNotEmpty(ShippedNameProblems(doctoredProject, doctoredScript, matrix.Program, doctoredBuildFiles), $"{what} is not reported.");
        }

        // After the switch the name is the default, and no property is needed.
        string afterSwitch = withoutConditional.Replace(Default, "<AssemblyName>PaperRouteTracker</AssemblyName>", StringComparison.Ordinal);
        Assert.IsEmpty(ShippedNameProblems(afterSwitch, script.Replace("'-p:PaperRouteShipName=true', ", "", StringComparison.Ordinal), matrix.Program, buildFiles),
            "The project of after the switch (the name by default, no property) is reported.");
        Assert.IsNotEmpty(ShippedNameProblems(afterSwitch.Replace("</Project>", "  <PropertyGroup Condition=\"'$(Configuration)' == 'Debug'\"><AssemblyName>PaperRoute.Desktop</AssemblyName></PropertyGroup>\n</Project>", StringComparison.Ordinal),
            script, matrix.Program, buildFiles), "A project of after the switch that sets the name back in a conditional group is not reported.");
    }

    // A plain start opens a person's own library (start-up design W1a; build
    // 6), on a runner an empty profile that shows the welcome, so every script
    // start that expects the example's window names "--example": the window
    // scripts' example starts, which the packed AppImage and the packed bundle
    // go through too, and the Mac's accessibility read. Fails when one of
    // them starts the program without it.
    [TestMethod]
    public void EveryScriptedExampleWindowNamesTheExample()
    {
        (string Script, string Start)[] starts =
        [
            (".github/scripts/Show-TrialWindowOnLinux.ps1", "$trial = Start-Trial 'example' @('--example')"),
            (".github/scripts/Show-TrialWindowOnMac.ps1", "$trial = Start-Trial 'example' @('--example')"),
            (".github/scripts/Read-TrialAccessibilityOnMac.ps1", "$trial = Start-Process -FilePath $Program -ArgumentList '--example' -PassThru"),
        ];
        foreach ((string script, string start) in starts)
        {
            string text = ReleaseMatrix.ReadRepositoryFile(script);
            Assert.Contains(start, text, $"{script} does not start the example with --example.");
            Assert.IsFalse(NoArgumentStart().IsMatch(text), $"{script} starts the program with no arguments, which opens the runner's own empty profile.");
        }
    }

    // Fails when a vpk pack call appears outside Pack-PaperRoute.ps1 and the
    // shrinking allow list, when the packing script does not hold exactly one,
    // or when a file on the allow list no longer packs.
    [TestMethod]
    public void OnlyThePackScriptPacks()
    {
        Dictionary<string, string> scripts = RepositoryFiles(ScriptExtensions);
        List<string> problems = PackingProblems(scripts);
        Assert.IsEmpty(problems, "Every pack goes through .github/scripts/Pack-PaperRoute.ps1, so a test package and a released one come from the same lines: " +
            string.Join(" ", problems));
        TestContext.WriteLine($"Read {scripts.Count} scripts and workflows. Files that pack: " + string.Join(", ", PackingFiles(scripts)));

        // Teeth: a pack call added to build.yml, as a command or as an
        // argument list in a new script, is reported, and a comment is not; a
        // file that leaves the allow list's work, an empty packing script and
        // a historical script that accepts any version are reported.
        const string BuildYml = ".github/workflows/build.yml";
        Assert.IsTrue(scripts.ContainsKey(BuildYml), "build.yml was not read.");
        Assert.IsTrue(PackingProblems(With(scripts, BuildYml, scripts[BuildYml] + "\n          dnx vpk --version 1.2.161 pack --packId X\n"))
            .Any(problem => problem.Contains(BuildYml, StringComparison.Ordinal)), "A pack command in build.yml is not reported.");
        Assert.IsTrue(PackingProblems(With(scripts, "ManualCertification/New-Pack.ps1", "$call = @('dnx', 'vpk', '--version', '1.2.161', 'pack')\n"))
            .Any(problem => problem.Contains("New-Pack.ps1", StringComparison.Ordinal)), "A pack argument list in a new script is not reported.");
        Assert.IsEmpty(PackingProblems(With(scripts, BuildYml, scripts[BuildYml] + "\n      # dnx vpk --version 1.2.161 pack\n")),
            "A comment that names a pack is reported as a pack.");
        Assert.IsTrue(PackingProblems(With(scripts, ShrinkingAllowList[1], "Write-Host 'This script packs through Pack-PaperRoute.ps1 now.'\n"))
            .Any(problem => problem.Contains(ShrinkingAllowList[1], StringComparison.Ordinal)), "A file on the allow list that no longer packs is not reported.");
        Assert.IsNotEmpty(PackingProblems(With(scripts, PackScript, "Write-Host 'nothing'\n")), "A packing script that does not pack is not reported.");
        Assert.IsNotEmpty(PackingProblems(With(scripts, HistoricalScripts[1].Path, scripts[HistoricalScripts[1].Path]
            .Replace(HistoricalScripts[1].VersionRule, @"[ValidatePattern('^\d+\.\d+\.\d+", StringComparison.Ordinal))),
            "A historical script that accepts any version is not reported.");
    }

    // Fails when a project references Velopack at another version than the
    // matrix's, or a vpk call does not run the matrix's version.
    [TestMethod]
    public void EveryVelopackReferenceIsTheReleasePin()
    {
        ReleaseMatrix matrix = ReleaseMatrix.Load();
        Dictionary<string, string> scripts = RepositoryFiles(ScriptExtensions);
        Dictionary<string, string> projects = RepositoryFiles(ProjectExtensions);
        List<string> found = [];
        List<string> problems = PinProblems(scripts, projects, matrix.Velopack, found);
        Assert.IsEmpty(problems, $"Velopack is {matrix.Velopack} everywhere, as {ReleaseMatrix.RelativePath} pins it, so the library in the app and the vpk that packs it are one version: " +
            string.Join(" ", problems));
        TestContext.WriteLine("Found: " + string.Join("; ", found));

        // Teeth: another version in release.yml, a call with no version, a
        // variable with another version, another version in the packing
        // script and in the Desktop project are each reported.
        const string ReleaseYml = ".github/workflows/release.yml";
        const string Candidate = "ManualCertification/Build-ReleaseCandidate.ps1";
        string pinned = "--version " + matrix.Velopack;
        Assert.IsTrue(scripts[ReleaseYml].Contains(pinned, StringComparison.Ordinal), "release.yml has no pinned vpk call to doctor.");
        Assert.IsTrue(scripts[Candidate].Contains($"$velopackVersion = '{matrix.Velopack}'", StringComparison.Ordinal), "The candidate script has no version variable to doctor.");
        Assert.IsTrue(projects[DesktopProject].Contains($"Include=\"Velopack\" Version=\"{matrix.Velopack}\"", StringComparison.Ordinal), "The Desktop project has no Velopack reference to doctor.");
        (string What, Dictionary<string, string> Scripts, Dictionary<string, string> Projects)[] faults =
        [
            ("another version in release.yml", With(scripts, ReleaseYml, scripts[ReleaseYml].Replace(pinned, "--version 1.2.160", StringComparison.Ordinal)), projects),
            ("a vpk call with no version", With(scripts, ReleaseYml, scripts[ReleaseYml] + "\n          dnx vpk download github --channel x\n"), projects),
            ("another version in a variable", With(scripts, Candidate, scripts[Candidate].Replace($"$velopackVersion = '{matrix.Velopack}'", "$velopackVersion = '1.2.160'", StringComparison.Ordinal)), projects),
            ("a literal version in the packing script", With(scripts, PackScript, scripts[PackScript].Replace("'--version', $velopack,", "'--version', '1.2.160',", StringComparison.Ordinal)), projects),
            ("another version in the Desktop project", scripts, With(projects, DesktopProject, projects[DesktopProject].Replace($"Include=\"Velopack\" Version=\"{matrix.Velopack}\"", "Include=\"Velopack\" Version=\"1.2.160\"", StringComparison.Ordinal))),
        ];
        foreach ((string what, Dictionary<string, string> doctoredScripts, Dictionary<string, string> doctoredProjects) in faults)
        {
            Assert.IsNotEmpty(PinProblems(doctoredScripts, doctoredProjects, matrix.Velopack, []), $"{what} is not reported.");
        }
    }

    // Fails when the packing script can finish a pack without the window
    // check on the packed program: the step is missing, comes before the pack
    // or after the record, anything at the top level stands between the pack
    // and it, it does not run every window call of $windowCalls, the Linux
    // call does not require the window or the Mac calls do not open the
    // packed bundle for its example window and its platform check (PK2),
    // anything else changes the list, it does not judge each window script's
    // exit code at once and without a further condition, the pack or window
    // step can return, exit or break out, a parameter could skip it, the dry
    // run comes after a step, or a failed step does not stop the script.
    [TestMethod]
    public void EveryPackIsStartedWithAWindow()
    {
        string script = ReleaseMatrix.ReadRepositoryFile(PackScript);
        List<string> problems = WindowStartProblems(script);
        Assert.IsEmpty(problems, "Every pack must be started with a window, so that the drawing libraries are seen to load from the packed files: " +
            string.Join(" ", problems));
        TestContext.WriteLine("Steps: " + string.Join(" | ", Steps(script.Split('\n')).Select(step => step.Name)));

        string windowLine = $"Invoke-Step '{WindowStep}' {{";
        string recordLine = "Invoke-Step 'row record' {";
        Assert.IsTrue(script.Contains(windowLine, StringComparison.Ordinal) && script.Contains(recordLine, StringComparison.Ordinal),
            "The packing script has no window step and record step to doctor.");
        string windowBlock = Block(script, windowLine);
        string recordBlock = Block(script, recordLine);
        const string Judge = "        if ($windowExit -ne 0) {";
        const string ReadExit = "        $windowExit = $LASTEXITCODE";
        const string Loop = "    foreach ($windowCall in $windowCalls) {";
        const string MacParts = "    foreach ($part in 'Window', 'PlatformCheck') {";
        const string PackLine = "Invoke-Step 'pack' {";
        Assert.IsTrue(windowBlock.Contains("\n" + Judge + "\n", StringComparison.Ordinal) && windowBlock.Contains("\n" + ReadExit + "\n", StringComparison.Ordinal) &&
            script.Contains("\n" + PackLine + "\n", StringComparison.Ordinal) && windowBlock.Contains("\n" + Loop + "\n", StringComparison.Ordinal) &&
            script.Contains("\n" + MacParts + "\n", StringComparison.Ordinal) && script.Contains(", '-RequireWindow'))", StringComparison.Ordinal) &&
            script.Contains("'-Program', $bundle,", StringComparison.Ordinal), "The packing script has no window judgement, window loop, window calls and pack step to doctor.");
        (string What, string Script)[] faults =
        [
            ("no window step", script.Replace(windowBlock, "", StringComparison.Ordinal)),
            ("a window failure that only counts under a condition", script.Replace(Judge, "    if ($windowExit -ne 0 -and $env:PAPERROUTE_STRICT) {", StringComparison.Ordinal)),
            ("a window step that returns before it starts anything", script.Replace(windowLine, windowLine + "\n    if ($env:PAPERROUTE_NO_WINDOW) { return 'skipped' }", StringComparison.Ordinal)),
            ("a window step that ends the script", script.Replace(windowLine, windowLine + "\n    if ($env:PAPERROUTE_NO_WINDOW) { exit 0 }", StringComparison.Ordinal)),
            ("a pack step that returns before the window", script.Replace(PackLine, PackLine + "\n    if ($env:PAPERROUTE_NO_WINDOW) { Return }", StringComparison.Ordinal)),
            ("a pack step that breaks out", script.Replace(PackLine, PackLine + "\n    if ($env:PAPERROUTE_NO_WINDOW) { break }", StringComparison.Ordinal)),
            ("an exit code read late", script.Replace(ReadExit, "    Write-Host 'window script done'\n" + ReadExit, StringComparison.Ordinal)),
            ("a window failure that does not throw", script.Replace(windowBlock, windowBlock.Replace(Judge + "\n            throw ", Judge + "\n            Write-Warning ", StringComparison.Ordinal), StringComparison.Ordinal)),
            ("a way out between the pack and the window", script.Replace(windowLine, "if ($env:PAPERROUTE_NO_WINDOW) { return }\n" + windowLine, StringComparison.Ordinal)),
            ("the window step after the record", script.Replace(windowBlock, "", StringComparison.Ordinal).Replace(recordBlock, recordBlock + windowBlock, StringComparison.Ordinal)),
            ("a Linux window call that does not require the window", script.Replace(", '-RequireWindow'))", "))", StringComparison.Ordinal)),
            ("Mac window calls without the example window", script.Replace(MacParts, "    foreach ($part in 'PlatformCheck') {", StringComparison.Ordinal)),
            ("Mac window calls on the publish instead of the packed bundle", script.Replace("'-Program', $bundle,", "'-Program', $publishDirectory,", StringComparison.Ordinal)),
            ("a skipped file dialog on every Mac part", script.Replace("$SkipFileDialog -and $part -ceq 'PlatformCheck'", "$SkipFileDialog", StringComparison.Ordinal)),
            ("a skipped file dialog whatever the switch says", script.Replace("$SkipFileDialog -and $part -ceq 'PlatformCheck'", "$part -ceq 'PlatformCheck'", StringComparison.Ordinal)),
            ("a Windows window call on the publish instead of the installed program", script.Replace("'Show-TrialWindowOnWindows.ps1'), '-Program', $packedProgram,", "'Show-TrialWindowOnWindows.ps1'), '-Program', $publishDirectory,", StringComparison.Ordinal)),
            ("a Windows row started from its publish", script.Replace("{ Join-Path $installRoot 'current' $programFile }", "{ Join-Path $publishDirectory $programFile }", StringComparison.Ordinal)),
            ("a window loop over nothing", script.Replace(windowBlock, windowBlock.Replace(Loop, "    foreach ($windowCall in @()) {", StringComparison.Ordinal), StringComparison.Ordinal)),
            ("window calls cleared before the steps", script.Replace("\nif ($DryRun) {", "\n$windowCalls.Clear()\nif ($DryRun) {", StringComparison.Ordinal)),
            ("a parameter that could skip it", script.Replace("    [switch] $DryRun,", "    [switch] $DryRun,\n    [switch] $SkipWindow,", StringComparison.Ordinal)),
            ("a dry run after a step", script.Replace("if ($DryRun) {", "Invoke-Step 'early' {\n}\nif ($DryRun) {", StringComparison.Ordinal)),
        ];
        foreach ((string what, string doctored) in faults)
        {
            Assert.AreNotEqual(script, doctored, $"The doctored copy with {what} is the script itself.");
            Assert.IsNotEmpty(WindowStartProblems(doctored), $"A packing script with {what} is not reported.");
        }
    }

    // Fails when ad hoc signing lives anywhere but Invoke-AdHocSigning in
    // ReleaseRules.psm1 and the files of HandSigningAllowList, or when a file
    // of that list no longer signs by hand (its entry is stale).
    [TestMethod]
    public void AdHocSigningHasOneHome()
    {
        Dictionary<string, string> scripts = RepositoryFiles(ScriptExtensions);
        List<string> problems = HandSigningProblems(scripts);
        Assert.IsEmpty(problems, "Ad hoc signing must have one home: " + string.Join(" ", problems));
        TestContext.WriteLine("Signing by hand, each with its owner: " + string.Join(", ", HandSigningAllowList.Select(entry => $"{entry.Path} ({entry.Owner})")));

        const string Home = ".github/scripts/ReleaseRules.psm1";
        const string WorkflowSigning = "& codesign --force --sign - $file";
        const string HomeSigning = "@('--force', '--sign', '-',";
        Assert.IsTrue(scripts[".github/workflows/build.yml"].Contains(WorkflowSigning, StringComparison.Ordinal) && scripts[Home].Contains(HomeSigning, StringComparison.Ordinal),
            "The workflow and the release rules hold no signing to doctor.");
        (string What, Dictionary<string, string> Files)[] faults =
        [
            ("a new script that signs by hand", With(scripts, ".github/scripts/Sign-Bundle.ps1", "& codesign --force --sign - $bundle\n")),
            ("a shell line that signs by hand", With(scripts, ".github/scripts/sign.sh", "codesign -s - --deep \"$1\"\n")),
            ("a stale entry for a workflow that no longer signs by hand", With(scripts, ".github/workflows/build.yml", scripts[".github/workflows/build.yml"].Replace(WorkflowSigning, "Invoke-AdHocSigning", StringComparison.Ordinal))),
            ("release rules that no longer sign", With(scripts, Home, scripts[Home].Replace(HomeSigning, "@('--verify',", StringComparison.Ordinal))),
        ];
        foreach ((string what, Dictionary<string, string> files) in faults)
        {
            Assert.IsNotEmpty(HandSigningProblems(files), $"A repository with {what} is not reported.");
        }
    }

    // Fails when a Mac row asks vpk to seal the bundle without --deep again.
    // vpk 1.2.161 seals with "codesign ... --deep" unless it is given
    // --signDisableDeep (OsxPackCommandRunner.cs, lines 92 to 133). CI run
    // 46199767202 gave it, and codesign refused the seal on Apple silicon:
    // "code object is not signed at all", in subcomponent
    // Contents/MacOS/System.Diagnostics.Contracts.dll, because the publish's
    // files that are not Mach-O sit unsigned in Contents/MacOS, and only
    // --deep signs them (in their extended attributes). The rules must give
    // vpk the ad hoc identity, and neither they nor any file that packs may
    // name that option in its code.
    [TestMethod]
    public void EveryMacRowLetsVpkSealWithDeep()
    {
        Dictionary<string, string> scripts = RepositoryFiles(ScriptExtensions);
        List<string> problems = MacSealProblems(scripts);
        Assert.IsEmpty(problems, "vpk must seal a Mac bundle with codesign --deep: " + string.Join(" ", problems));

        const string Arguments = "$script:MacSigningArguments = @('--signAppIdentity', '-')";
        const string AddArguments = "$arguments.AddRange([string[]] $script:MacSigningArguments)";
        const string VpkCall = "$vpkCall = @('dnx', 'vpk', '--version', $velopack, 'pack') + $packArguments";
        Assert.IsTrue(scripts[RulesFile].Contains(Arguments, StringComparison.Ordinal) && scripts[RulesFile].Contains(AddArguments, StringComparison.Ordinal) && scripts[PackScript].Contains(VpkCall, StringComparison.Ordinal),
            "The release rules and the packing script hold no Mac signing arguments to doctor.");
        (string What, Dictionary<string, string> Files)[] faults =
        [
            ("the rules' arguments of run 46199767202", With(scripts, RulesFile, scripts[RulesFile].Replace(Arguments, "$script:MacSigningArguments = @('--signAppIdentity', '-', '--signDisableDeep', 'true')", StringComparison.Ordinal))),
            ("the option added where the arguments are put together", With(scripts, RulesFile, scripts[RulesFile].Replace(AddArguments, AddArguments + "\n        $arguments.Add('--signDisableDeep')", StringComparison.Ordinal))),
            ("the option added to the packing script's vpk call", With(scripts, PackScript, scripts[PackScript].Replace(VpkCall, VpkCall + " + @('--signDisableDeep', 'true')", StringComparison.Ordinal))),
            ("no ad hoc identity, so vpk signs nothing", With(scripts, RulesFile, scripts[RulesFile].Replace(Arguments, "$script:MacSigningArguments = @()", StringComparison.Ordinal))),
        ];
        foreach ((string what, Dictionary<string, string> files) in faults)
        {
            Assert.IsNotEmpty(MacSealProblems(files), $"A repository with {what} is not reported.");
        }
    }

    // Fails when a step of the packing script that runs codesign can pass
    // without it: each refuses at its start when codesign is not on PATH, and
    // the signing step's call resets the exit code first, so that a call that
    // cannot run never reads the exit code of the tool before it as a valid
    // signature.
    [TestMethod]
    public void EveryCodesignStepRefusesAMissingCodesign()
    {
        string script = ReleaseMatrix.ReadRepositoryFile(PackScript);
        List<string> problems = CodesignStepProblems(script);
        Assert.IsEmpty(problems, "A step that signs or checks signatures must not pass without codesign: " + string.Join(" ", problems));

        const string Refusal = "        if ($codesignPath.Count -eq 0) { throw 'codesign was not found on PATH; a macOS runner";
        const string Reset = "            $global:LASTEXITCODE = -1\n";
        const string Call = "            $said = @(& codesign @Arguments 2>&1";
        const string Result = "            [pscustomobject] @{ ExitCode = $LASTEXITCODE; Output = $said }";
        Assert.IsTrue(script.Contains(Refusal, StringComparison.Ordinal) && script.Contains(Reset + Call, StringComparison.Ordinal) && script.Contains(Result, StringComparison.Ordinal),
            "The packing script has no codesign refusal, reset and call to doctor.");
        (string What, string Script)[] faults =
        [
            ("a signing step that only prints codesign's path", script.Replace(Refusal, "        if ($false) { throw 'codesign was not found on PATH; a macOS runner", StringComparison.Ordinal)),
            ("no reset of the exit code", script.Replace(Reset, "", StringComparison.Ordinal)),
            ("the reset after the call", script.Replace(Reset, "", StringComparison.Ordinal).Replace(Result, Reset + Result, StringComparison.Ordinal)),
            ("a signature check without the refusal", script.Replace("        if ($codesignPath.Count -eq 0) { throw 'codesign was not found on PATH.' }\n", "", StringComparison.Ordinal)),
        ];
        foreach ((string what, string doctored) in faults)
        {
            Assert.AreNotEqual(script, doctored, $"The doctored copy with {what} is the script itself.");
            Assert.IsNotEmpty(CodesignStepProblems(doctored), $"A packing script with {what} is not reported.");
        }
    }

    // Fails when a judged signature check on macOS can stop the script before
    // the packed start, whose answer the first Apple-silicon run needs
    // whatever codesign said (release design 2.5.1, fallback (a)): every throw
    // of the signature step, but the one for a missing codesign, stands in a
    // try whose catch holds the failure; the hold keeps it and never throws;
    // nothing clears the held failures; and the step 'signature verdict',
    // between the packed start and the row record, throws when any is held.
    [TestMethod]
    public void ASignatureFailureNeverHidesThePackedStart()
    {
        string script = ReleaseMatrix.ReadRepositoryFile(PackScript);
        List<string> problems = SignatureHoldProblems(script);
        Assert.IsEmpty(problems, "A failed signature check must not stop the pack before its packed start: " + string.Join(" ", problems));

        string windowBlock = Block(script, $"Invoke-Step '{WindowStep}' {{");
        string verdictBlock = Block(script, VerdictLine);
        const string FourthPart = "        # 4. Each Mach-O file of the zip's bundle, one by one (judged).\n";
        const string FirstCatch = "        } catch { & $hold 'strict check of the zip''s bundle' $_ }";
        const string Keep = "            $signingFailures.Add($message)\n";
        const string Verdict = "    if ($signingFailures.Count -gt 0) { throw ";
        Assert.IsTrue(windowBlock.Length > 0 && verdictBlock.Length > 0 && script.Contains(FourthPart, StringComparison.Ordinal) &&
            script.Contains(FirstCatch, StringComparison.Ordinal) && script.Contains(Keep, StringComparison.Ordinal) && verdictBlock.Contains(Verdict, StringComparison.Ordinal),
            "The packing script has no window step, verdict step, signature parts and hold to doctor.");
        (string What, string Script)[] faults =
        [
            ("a judged check that throws outside a try", script.Replace(FourthPart, "        if ($env:PAPERROUTE_X) { throw 'refused' }\n" + FourthPart, StringComparison.Ordinal)),
            ("a catch that throws again", script.Replace(FirstCatch, "        } catch { throw }", StringComparison.Ordinal)),
            ("a hold that does not keep the failure", script.Replace(Keep, "", StringComparison.Ordinal)),
            ("a hold that throws", script.Replace(Keep, Keep + "            throw $message\n", StringComparison.Ordinal)),
            ("the held failures cleared", script.Replace(windowBlock, windowBlock.Replace("\n}\n", "\n    $signingFailures.Clear()\n}\n", StringComparison.Ordinal), StringComparison.Ordinal)),
            ("no verdict step", script.Replace(verdictBlock, "", StringComparison.Ordinal)),
            ("the verdict before the packed start", script.Replace(verdictBlock, "", StringComparison.Ordinal).Replace(windowBlock, verdictBlock + windowBlock, StringComparison.Ordinal)),
            ("a verdict that only warns", script.Replace(Verdict, "    if ($signingFailures.Count -gt 0) { Write-Warning ", StringComparison.Ordinal)),
        ];
        foreach ((string what, string doctored) in faults)
        {
            Assert.AreNotEqual(script, doctored, $"The doctored copy with {what} is the script itself.");
            Assert.IsNotEmpty(SignatureHoldProblems(doctored), $"A packing script with {what} is not reported.");
        }
    }

    // Fails when the signature step judges what can never pass in the bundle
    // inside the full package. codesign --verify on a bundle's main program
    // verifies the whole bundle (Apple's Security, DiskRep::bestGuess: "the
    // main executable of a recognized bundle"), and vpk's package breaks the
    // bundle's seal: EasyZip keeps no extended attributes, where the seal put
    // the signatures of the files that are not Mach-O, and stores the link
    // MacOS/sq.version as a file sq.version.__symlink (vpk 1.2.161,
    // EasyZip.cs, lines 171 to 184). So part 5 must leave the main program out
    // of its judged codesign failures, and judge instead that its Mach-O files
    // are the zip's bundle's, byte for byte.
    [TestMethod]
    public void ThePackageBundleIsNeverJudgedAsAWhole()
    {
        string script = ReleaseMatrix.ReadRepositoryFile(PackScript);
        List<string> problems = PackageBundleProblems(script);
        Assert.IsEmpty(problems, "The bundle inside the full package must be judged file by file only: " + string.Join(" ", problems));

        const string Filter = "            $judgedFailed = @($packageFiles.Failed | Where-Object { $_ -cne $mainName })\n";
        const string Judge = "            if ($judgedFailed.Count -gt 0) { throw ";
        const string Same = "            if ($notSame.Count -gt 0) { throw ";
        const string Compare = "(Get-Sha256 (Join-Path $packageContents $_)) -cne (Get-Sha256 (Join-Path $contents $_))";
        Assert.IsTrue(script.Contains(Filter, StringComparison.Ordinal) && script.Contains(Judge, StringComparison.Ordinal) && script.Contains(Same, StringComparison.Ordinal) && script.Contains(Compare, StringComparison.Ordinal),
            "The packing script has no judged package bundle checks to doctor.");
        (string What, string Script)[] faults =
        [
            ("the main program judged, as in commit c91377a", script.Replace(Judge, "            if ($packageFiles.Failed.Count -gt 0) { throw ", StringComparison.Ordinal)),
            ("a filter that keeps the main program", script.Replace(Filter, "            $judgedFailed = @($packageFiles.Failed)\n", StringComparison.Ordinal)),
            ("no byte comparison with the zip's bundle", script.Replace(Same, "            if ($false) { throw ", StringComparison.Ordinal)),
            ("a comparison of the package with itself", script.Replace(Compare, "(Get-Sha256 (Join-Path $packageContents $_)) -cne (Get-Sha256 (Join-Path $packageContents $_))", StringComparison.Ordinal)),
        ];
        foreach ((string what, string doctored) in faults)
        {
            Assert.AreNotEqual(script, doctored, $"The doctored copy with {what} is the script itself.");
            Assert.IsNotEmpty(PackageBundleProblems(doctored), $"A packing script with {what} is not reported.");
        }
    }

    // Every way the Desktop project and the packing script miss the shipped
    // name: before the switch, one default AssemblyName PaperRoute.Desktop and
    // one AssemblyName under PaperRouteShipName after it, set to the
    // program, with the script publishing under the property; after the
    // switch, the program by default and no conditional name. No other
    // AssemblyName may stand anywhere in the project (a conditional group, a
    // target) or in a Directory.Build file on its path, where it could set
    // the name back.
    private static List<string> ShippedNameProblems(string project, string script, string program, Dictionary<string, string> buildFiles)
    {
        List<string> problems = [];
        foreach ((string file, string text) in buildFiles)
        {
            int count = XDocument.Parse(text).Descendants().Count(element => element.Name.LocalName == "AssemblyName");
            if (count > 0)
            {
                problems.Add($"{file} sets AssemblyName {count} time(s); MSBuild reads it for the Desktop project, so only the project itself may name the program.");
            }
        }

        // Every AssemblyName in the project, whatever its group or condition:
        // only those in a property group without a condition, directly under
        // the project, count as the default or the shipped name.
        XElement root = XDocument.Parse(project).Root!;
        List<XElement> all = [.. root.Descendants().Where(element => element.Name.LocalName == "AssemblyName")];
        List<XElement> names = [.. all.Where(name => name.Parent is { } group && group.Name.LocalName == "PropertyGroup" && group.Parent == root && group.Attribute("Condition") is null)];
        foreach (XElement stray in all.Except(names))
        {
            string where = stray.Parent?.Attribute("Condition")?.Value is { } condition ? $"a {stray.Parent!.Name.LocalName} under {condition}" : $"a {stray.Parent?.Name.LocalName} inside {stray.Parent?.Parent?.Name.LocalName}";
            problems.Add($"The Desktop project sets AssemblyName \"{stray.Value.Trim()}\" in {where}; only the default and the name under {ShipCondition} may set it.");
        }

        List<XElement> defaults = [.. names.Where(name => name.Attribute("Condition") is null)];
        List<XElement> conditionals = [.. names.Where(name => name.Attribute("Condition") is not null)];
        if (defaults.Count != 1)
        {
            problems.Add($"The Desktop project has {defaults.Count} AssemblyName nodes without a condition, not one.");
            return problems;
        }

        string defaultName = defaults[0].Value.Trim();
        if (defaultName == program)
        {
            if (conditionals.Count > 0)
            {
                problems.Add($"The Desktop project names the program {program} by default and still has a conditional AssemblyName.");
            }

            return problems;
        }

        if (defaultName != DevelopmentName)
        {
            problems.Add($"The Desktop project's AssemblyName is \"{defaultName}\", neither {program} nor {DevelopmentName}.");
        }

        List<XElement> shipped = [.. conditionals.Where(name => Regex.Replace(name.Attribute("Condition")!.Value, @"\s+", "") == ShipCondition)];
        if (shipped.Count != 1 || conditionals.Count != 1)
        {
            problems.Add($"The Desktop project must name the program in exactly one AssemblyName under {ShipCondition}; it has {conditionals.Count} conditional AssemblyName nodes: " +
                string.Join(", ", conditionals.Select(name => $"{name.Attribute("Condition")!.Value} -> {name.Value}")) + ".");
        }
        else
        {
            if (shipped[0].Value.Trim() != program)
            {
                problems.Add($"Under PaperRouteShipName the Desktop project names the program \"{shipped[0].Value.Trim()}\", not {program}.");
            }

            if (names.IndexOf(shipped[0]) < names.IndexOf(defaults[0]))
            {
                problems.Add("The AssemblyName under PaperRouteShipName comes before the default one, which then overrides it.");
            }
        }

        if (!script.Contains("'-p:PaperRouteShipName=true'", StringComparison.Ordinal))
        {
            problems.Add($"{PackScript} does not publish with -p:PaperRouteShipName=true, so its packs would carry {DevelopmentName}.");
        }

        return problems;
    }

    // The Directory.Build.props and .targets files MSBuild reads for the
    // Desktop project inside the repository: in its own folder and at the
    // root, by their path from the root with "/".
    private static Dictionary<string, string> DirectoryBuildFiles()
    {
        Dictionary<string, string> files = new(StringComparer.Ordinal);
        string folder = Path.GetDirectoryName(DesktopProject)!.Replace('\\', '/');
        foreach (string place in new[] { folder + "/", "" })
        {
            foreach (string name in new[] { "Directory.Build.props", "Directory.Build.targets" })
            {
                string relative = place + name;
                if (File.Exists(Path.Combine(ReleaseMatrix.RepositoryRoot(), relative)))
                {
                    files[relative] = ReleaseMatrix.ReadRepositoryFile(relative);
                }
            }
        }

        return files;
    }

    private sealed record VpkCall(string File, int Line, string Verb, string? Version);

    // Every vpk call in a file's code, as a command ("dnx vpk --version <v>
    // <verb>" at the start of a line) or as an argument list ('vpk',
    // '--version', <v>, '<verb>'). Comments are left out.
    private static List<VpkCall> VpkCalls(string file, string text)
    {
        List<VpkCall> calls = [];
        string[] lines = CodeOnly(file, text).Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            Match command = VpkCommand().Match(lines[i]);
            if (command.Success)
            {
                calls.Add(new VpkCall(file, i + 1, command.Groups["verb"].Value, command.Groups["version"].Success ? command.Groups["version"].Value : null));
            }

            foreach (Match list in VpkArgumentList().Matches(lines[i]))
            {
                calls.Add(new VpkCall(file, i + 1, list.Groups["verb"].Value, list.Groups["version"].Success ? list.Groups["version"].Value : null));
            }
        }

        return calls;
    }

    // The file's text with its comments blanked and its lines kept: PowerShell
    // help blocks and # lines, # lines in workflows and shell scripts, REM and
    // :: lines in batch files.
    private static string CodeOnly(string file, string text)
    {
        string extension = Path.GetExtension(file).ToLowerInvariant();
        if (extension is ".ps1" or ".psm1")
        {
            text = Regex.Replace(text, @"<#[\s\S]*?#>", block => new string('\n', block.Value.Count(c => c == '\n')));
        }

        string[] comment = extension is ".cmd" or ".bat" ? ["REM ", "rem ", "::"] : ["#"];
        return string.Join('\n', text.Split('\n').Select(line => comment.Any(start => line.TrimStart().StartsWith(start, StringComparison.Ordinal)) ? "" : line));
    }

    private static List<string> PackingFiles(Dictionary<string, string> scripts) =>
        [.. scripts.Where(file => VpkCalls(file.Key, file.Value).Any(call => call.Verb == "pack")).Select(file => file.Key).Order(StringComparer.Ordinal)];

    private static List<string> PackingProblems(Dictionary<string, string> scripts)
    {
        List<string> problems = [];
        List<string> packing = PackingFiles(scripts);
        int own = scripts.TryGetValue(PackScript, out string? script) ? VpkCalls(PackScript, script).Count(call => call.Verb == "pack") : 0;
        if (own != 1)
        {
            problems.Add($"{PackScript} holds {own} pack calls, not one.");
        }

        foreach (string file in packing.Where(file => file != PackScript && !ShrinkingAllowList.Contains(file) && HistoricalScripts.All(old => old.Path != file)))
        {
            problems.Add($"{file} packs with vpk itself; it must call {PackScript}.");
        }

        foreach (string file in ShrinkingAllowList.Where(file => !packing.Contains(file)))
        {
            problems.Add($"{file} no longer packs, so it leaves the allow list in PackScriptTests.");
        }

        foreach ((string path, string rule) in HistoricalScripts)
        {
            if (!scripts.TryGetValue(path, out string? text))
            {
                problems.Add($"{path} is gone, so it leaves the historical list in PackScriptTests.");
            }
            else if (!text.Contains(rule, StringComparison.Ordinal))
            {
                problems.Add($"{path} no longer holds \"{rule}\", so it could pack a new release with an old vpk.");
            }
        }

        return problems;
    }

    // Every vpk call that does not run the matrix's version (outside the
    // historical scripts), and every Velopack package reference at another.
    private static List<string> PinProblems(Dictionary<string, string> scripts, Dictionary<string, string> projects, string pin, List<string> found)
    {
        List<string> problems = [];
        List<VpkCall> calls = [.. scripts.Where(file => HistoricalScripts.All(old => old.Path != file.Key)).SelectMany(file => VpkCalls(file.Key, file.Value))];
        foreach (VpkCall call in calls)
        {
            if (call.Version is null)
            {
                problems.Add($"{call.File}:{call.Line} runs vpk {call.Verb} with no --version.");
                continue;
            }

            string? version = ResolveVersion(scripts[call.File], call.Version);
            found.Add($"{call.File}:{call.Line} vpk {call.Verb} {version ?? call.Version}");
            if (version is null)
            {
                problems.Add($"{call.File}:{call.Line} runs vpk {call.Verb} with --version {call.Version}, and which version that is cannot be read.");
            }
            else if (version != pin && version != MatrixVersion)
            {
                problems.Add($"{call.File}:{call.Line} runs vpk {version} for {call.Verb}, not {pin}.");
            }
        }

        if (!calls.Any(call => call.File == PackScript && call.Verb == "pack" && call.Version is not null && ResolveVersion(scripts[PackScript], call.Version) == MatrixVersion))
        {
            problems.Add($"{PackScript} does not run vpk at the version it reads from the matrix.");
        }

        int references = 0;
        foreach ((string file, string text) in projects)
        {
            XDocument document;
            try
            {
                document = XDocument.Parse(text);
            }
            catch (System.Xml.XmlException ex)
            {
                problems.Add($"{file} could not be read: {ex.Message}");
                continue;
            }

            foreach (XElement reference in document.Descendants().Where(element => element.Name.LocalName == "PackageReference"))
            {
                string name = (string?)reference.Attribute("Include") ?? (string?)reference.Attribute("Update") ?? "";
                if (!string.Equals(name, "Velopack", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                references++;
                string version = (string?)reference.Attribute("Version") ?? reference.Elements().FirstOrDefault(element => element.Name.LocalName == "Version")?.Value ?? "(none)";
                found.Add($"{file} references Velopack {version}");
                if (version.Trim() != pin)
                {
                    problems.Add($"{file} references Velopack {version}, not {pin}.");
                }
            }
        }

        if (references == 0)
        {
            problems.Add("No project references Velopack, so the project files were not read.");
        }

        return problems;
    }

    private const string MatrixVersion = "(the matrix's version)";

    // The version a call's --version value stands for: a literal; the
    // matrix's own (a "$<name>.velopack" read); or a variable assigned one
    // of those in the same file. Null when it cannot be read.
    private static string? ResolveVersion(string text, string token)
    {
        token = token.Trim('\'', '"');
        if (!token.StartsWith('$'))
        {
            return token;
        }

        if (MatrixRead().IsMatch(token))
        {
            return MatrixVersion;
        }

        string name = Regex.Escape(token);
        List<string> values = [];
        foreach (Match assignment in Regex.Matches(text, @"(?m)^\s*" + name + @"\s*=\s*(?<value>.+?)\s*$"))
        {
            string value = assignment.Groups["value"].Value;
            Match literal = Regex.Match(value, @"^['""](?<v>[^'""]+)['""]$");
            values.Add(literal.Success ? literal.Groups["v"].Value : MatrixRead().IsMatch(Regex.Replace(value, @"^\[string\]\s*", "")) ? MatrixVersion : "?");
        }

        return values.Count > 0 && values.All(value => value == values[0]) && values[0] != "?" ? values[0] : null;
    }

    // Every way the packing script could finish a pack without the window
    // check (see EveryPackIsStartedWithAWindow). The steps are its calls of
    // Invoke-Step at the start of a line, which is the script's top level.
    private static List<string> WindowStartProblems(string script)
    {
        List<string> problems = [];
        string[] lines = script.Split('\n');

        int paramStart = Array.FindIndex(lines, line => line.StartsWith("param(", StringComparison.Ordinal));
        int paramEnd = paramStart < 0 ? -1 : Array.FindIndex(lines, paramStart, line => line == ")");
        if (paramEnd < 0)
        {
            problems.Add("The packing script has no param( ... ) block.");
        }
        else
        {
            string[] parameters = [.. lines[(paramStart + 1)..paramEnd].Select(line => Regex.Match(line, @"\$(\w+)\s*,?\s*$")).Where(match => match.Success).Select(match => match.Groups[1].Value)];
            string[] extra = [.. parameters.Except(PackScriptParameters, StringComparer.OrdinalIgnoreCase)];
            if (extra.Length > 0)
            {
                problems.Add($"The packing script has parameters the design does not name, which could skip a step: {string.Join(", ", extra)}.");
            }
        }

        List<(string Name, int Line)> steps = Steps(lines);
        int pack = steps.FindIndex(step => step.Name == "pack");
        int window = steps.FindIndex(step => step.Name == WindowStep);
        int record = steps.FindIndex(step => step.Name == "row record");
        if (pack < 0 || window < 0 || record < 0)
        {
            problems.Add($"The packing script lacks one of the steps 'pack', '{WindowStep}' and 'row record': it has {string.Join(", ", steps.Select(step => step.Name))}.");
            return problems;
        }

        if (!(pack < window && window < record))
        {
            problems.Add($"The packing script's steps are not in the order pack, {WindowStep}, row record: {string.Join(", ", steps.Select(step => step.Name))}.");
        }
        else
        {
            foreach (string line in lines[steps[pack].Line..steps[window].Line])
            {
                if (line.Length > 0 && !char.IsWhiteSpace(line[0]) && line != "}" && !line.StartsWith('#') && !StepLine().IsMatch(line))
                {
                    problems.Add($"Between the pack and the {WindowStep} the script's top level holds \"{line.Trim()}\", which could end it before the window.");
                }
            }
        }

        // The window calls: one list, made at the top level, holding the
        // Linux window script on the AppImage with -RequireWindow and the Mac
        // window script on the packed bundle for its example window and its
        // platform check; nothing else touches it but the dry run's and the
        // window step's loops (a comment may name it).
        foreach (string line in lines.Where(line => line.Contains("$windowCalls", StringComparison.Ordinal) && !line.TrimStart().StartsWith('#')))
        {
            string trimmed = line.Trim();
            bool allowed = trimmed == "$windowCalls = [Collections.Generic.List[string[]]]::new()" || trimmed.StartsWith("$windowCalls.Add(", StringComparison.Ordinal) ||
                trimmed.StartsWith("foreach ($windowCall in $windowCalls) {", StringComparison.Ordinal);
            if (!allowed)
            {
                problems.Add($"The packing script changes the window calls with \"{trimmed}\"; only their one list, its Add lines and the loops over it may name them.");
            }
        }

        if (!LinuxWindowCall().IsMatch(script))
        {
            problems.Add("The packing script has no window call of Show-TrialWindowOnLinux.ps1 on the packed AppImage ($download) with -RequireWindow.");
        }

        if (!MacWindowCall().IsMatch(script) || !script.Contains("\n    foreach ($part in 'Window', 'PlatformCheck') {\n", StringComparison.Ordinal))
        {
            problems.Add("The packing script has no window calls of Show-TrialWindowOnMac.ps1 on the packed bundle ($bundle) for both its example window and its platform check.");
        }

        if (!MacDialogSwitch().IsMatch(script) || script.Split("$dialogSwitch").Length != 3)
        {
            problems.Add("The packing script's -SkipFileDialog does not reach the Mac platform check's window call only, through one $dialogSwitch (#451).");
        }

        if (!WindowsWindowCall().IsMatch(script) || !WindowsPackedProgram().IsMatch(script))
        {
            problems.Add("The packing script has no window call of Show-TrialWindowOnWindows.ps1 on the program Setup installed ($packedProgram, current\\ under the install root).");
        }

        string block = Block(script, lines[steps[window].Line]);
        if (!block.Contains("\n    foreach ($windowCall in $windowCalls) {\n", StringComparison.Ordinal) || !WindowScriptCall().IsMatch(block))
        {
            problems.Add($"The {WindowStep} step does not run every window call of $windowCalls on the packed program.");
        }

        // The window script's exit code is read on the line after its call
        // and judged in one form only: a non-zero code throws, whatever else
        // holds.
        string[] blockLines = block.Split('\n');
        int call = Array.FindIndex(blockLines, line => WindowScriptCall().IsMatch(line));
        if (call < 0 || call + 1 >= blockLines.Length || blockLines[call + 1].Trim() != "$windowExit = $LASTEXITCODE")
        {
            problems.Add($"The {WindowStep} step does not read the window script's exit code on the next line, as \"$windowExit = $LASTEXITCODE\".");
        }

        int judge = Array.FindIndex(blockLines, line => line.Trim() == "if ($windowExit -ne 0) {");
        if (judge < 0 || judge < call || judge + 1 >= blockLines.Length || !blockLines[judge + 1].TrimStart().StartsWith("throw ", StringComparison.Ordinal))
        {
            problems.Add($"The {WindowStep} step does not judge the window after its call with \"if ($windowExit -ne 0) {{\" followed by a throw: it must fail whenever the window does not open and close.");
        }

        foreach (string line in blockLines.Where((line, index) => index != judge && Regex.IsMatch(line, @"^\s*(?:if|elseif)\b.*\$windowExit\b", RegexOptions.IgnoreCase)))
        {
            problems.Add($"The {WindowStep} step judges the window's exit code a second way, \"{line.Trim()}\"; only \"if ($windowExit -ne 0) {{\" may.");
        }

        // Neither the pack nor the window step may leave early: a return
        // there passes the step, and an exit or a break ends the script.
        foreach ((string name, int line) in new[] { steps[pack], steps[window] })
        {
            foreach (Match wayOut in WayOut().Matches(CodeOnly(PackScript, Block(script, lines[line]))))
            {
                problems.Add($"The '{name}' step can leave early with \"{wayOut.Groups["word"].Value}\", so a pack could end without the window judging it.");
            }
        }


        int dryRun = Array.FindIndex(lines, line => line.StartsWith("if ($DryRun) {", StringComparison.Ordinal));
        if (dryRun < 0 || dryRun > steps[0].Line)
        {
            problems.Add("The packing script's dry run does not come before its first step.");
        }

        if (!Block(script, "function Invoke-Step(").Contains("throw ", StringComparison.Ordinal))
        {
            problems.Add("Invoke-Step does not throw when a step fails, so a failed step would not stop the script.");
        }

        return problems;
    }

    // Every way a codesign step could pass without codesign (see
    // EveryCodesignStepRefusesAMissingCodesign).
    private static List<string> CodesignStepProblems(string script)
    {
        List<string> problems = [];
        (string Head, string End, string FirstUse)[] steps =
        [
            ("    Invoke-Step 'ad hoc signing' {", "\n    }\n", "& codesign"),
            (SignatureLine, "\n}\n", "Invoke-Recorded @('codesign'"),
        ];
        foreach ((string head, string end, string firstUse) in steps)
        {
            int start = script.IndexOf("\n" + head + "\n", StringComparison.Ordinal);
            if (start < 0)
            {
                problems.Add($"The packing script has no step \"{head.Trim()}\".");
                continue;
            }

            int stop = script.IndexOf(end, start + 1, StringComparison.Ordinal);
            string block = stop < 0 ? script[start..] : script[start..stop];
            int refusal = block.IndexOf("if ($codesignPath.Count -eq 0) { throw ", StringComparison.Ordinal);
            int use = block.IndexOf(firstUse, StringComparison.Ordinal);
            if (refusal < 0 || use < 0 || refusal > use)
            {
                problems.Add($"The step \"{head.Trim()}\" does not refuse with \"if ($codesignPath.Count -eq 0) {{ throw \" before it runs codesign, so it could pass without it.");
            }
        }

        int call = script.IndexOf("$said = @(& codesign @Arguments", StringComparison.Ordinal);
        int callBlock = call < 0 ? -1 : script.LastIndexOf("$codesign = {", call, StringComparison.Ordinal);
        int reset = callBlock < 0 ? -1 : script.IndexOf("$global:LASTEXITCODE = -1", callBlock, StringComparison.Ordinal);
        if (reset < 0 || reset > call)
        {
            problems.Add("The signing step's codesign call does not set $global:LASTEXITCODE = -1 before it runs, so a call that cannot run would read the exit code of the tool before it.");
        }

        return problems;
    }

    // Every file that signs ad hoc by hand outside the shared function and
    // the allow list, every stale entry of the list, and release rules that
    // no longer sign (see AdHocSigningHasOneHome).
    private static List<string> HandSigningProblems(Dictionary<string, string> scripts)
    {
        List<string> problems = [];
        const string Home = ".github/scripts/ReleaseRules.psm1";
        string[] signing = [.. scripts.Where(file => HandSigning().IsMatch(CodeOnly(file.Key, file.Value))).Select(file => file.Key).Order(StringComparer.Ordinal)];
        foreach (string file in signing.Where(file => HandSigningAllowList.All(entry => entry.Path != file)))
        {
            problems.Add($"{file} signs ad hoc by hand; sign through Invoke-AdHocSigning in {Home} instead.");
        }

        foreach ((string path, string owner) in HandSigningAllowList.Where(entry => !signing.Contains(entry.Path)))
        {
            problems.Add($"{path} no longer signs by hand, so its entry ({owner}) must leave the allow list.");
        }

        if (!scripts.TryGetValue(Home, out string? rules) || !Block(rules, "function Invoke-AdHocSigning {").Contains("@('--force', '--sign', '-',", StringComparison.Ordinal))
        {
            problems.Add($"Invoke-AdHocSigning in {Home} does not sign with --force --sign -, so ad hoc signing has no home.");
        }

        return problems;
    }

    // Every way a Mac row could ask vpk to seal the bundle without --deep, or
    // not to sign it at all (see EveryMacRowLetsVpkSealWithDeep): the option
    // named in the code of the release rules or of a file that packs, or Mac
    // signing arguments without the ad hoc identity.
    private static List<string> MacSealProblems(Dictionary<string, string> scripts)
    {
        List<string> problems = [];
        const string Refusal = "codesign then refuses the seal with \"code object is not signed at all\", in subcomponent Contents/MacOS/<a published file that is not Mach-O> (CI run 46199767202).";
        foreach (string file in PackingFiles(scripts).Append(RulesFile).Distinct(StringComparer.Ordinal).Where(scripts.ContainsKey))
        {
            if (CodeOnly(file, scripts[file]).Contains("signDisableDeep", StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"{file} passes vpk --signDisableDeep, so vpk seals the bundle without --deep; {Refusal}");
            }
        }

        string arguments = scripts.TryGetValue(RulesFile, out string? rules)
            ? CodeOnly(RulesFile, rules).Split('\n').FirstOrDefault(line => line.StartsWith("$script:MacSigningArguments = ", StringComparison.Ordinal)) ?? ""
            : "";
        if (!arguments.Contains("'--signAppIdentity', '-'", StringComparison.Ordinal))
        {
            problems.Add($"{RulesFile} gives vpk no ad hoc identity (\"'--signAppIdentity', '-'\" in $script:MacSigningArguments), so vpk would not sign the bundle at all: \"{arguments.Trim()}\".");
        }

        return problems;
    }

    // Every way a judged signature check could stop the packing script before
    // the packed start (see ASignatureFailureNeverHidesThePackedStart). The
    // signature step's parts are its tries at eight spaces, each closed by a
    // catch that hands the failure to $hold.
    private static List<string> SignatureHoldProblems(string script)
    {
        List<string> problems = [];
        List<(string Name, int Line)> steps = Steps(script.Split('\n'));
        int signature = steps.FindIndex(step => step.Name == "packed signature checks");
        int window = steps.FindIndex(step => step.Name == WindowStep);
        int verdict = steps.FindIndex(step => step.Name == "signature verdict");
        int record = steps.FindIndex(step => step.Name == "row record");
        if (signature < 0 || window < 0 || verdict < 0 || record < 0)
        {
            problems.Add($"The packing script lacks one of the steps 'packed signature checks', '{WindowStep}', 'signature verdict' and 'row record': it has {string.Join(", ", steps.Select(step => step.Name))}.");
            return problems;
        }

        if (!(signature < window && window < verdict && verdict < record))
        {
            problems.Add($"The packing script's steps are not in the order packed signature checks, {WindowStep}, signature verdict, row record: {string.Join(", ", steps.Select(step => step.Name))}.");
        }

        string[] signatureLines = CodeOnly(PackScript, Block(script, SignatureLine)).Split('\n');
        bool inTry = false;
        int tries = 0;
        foreach (string line in signatureLines)
        {
            if (line.TrimEnd() == "        try {")
            {
                inTry = true;
                tries++;
            }
            else if (line.StartsWith("        } catch", StringComparison.Ordinal))
            {
                if (!line.StartsWith("        } catch { & $hold '", StringComparison.Ordinal))
                {
                    problems.Add($"A part of the signature step ends in a catch that does not hold its failure: \"{line.Trim()}\".");
                }

                inTry = false;
            }
            else if (!inTry && ThrowWord().IsMatch(line) && !line.Contains("throw 'codesign was not found on PATH.'", StringComparison.Ordinal))
            {
                problems.Add($"The signature step throws outside a part whose catch holds the failure, which would stop the pack before its packed start: \"{line.Trim()}\".");
            }
        }

        if (tries == 0)
        {
            problems.Add("The signature step has no part in a try whose catch holds its failure.");
        }

        string signatureBlock = Block(script, SignatureLine);
        int holdStart = signatureBlock.IndexOf("\n        $hold = {\n", StringComparison.Ordinal);
        int holdEnd = holdStart < 0 ? -1 : signatureBlock.IndexOf("\n        }\n", holdStart + 1, StringComparison.Ordinal);
        string hold = holdEnd < 0 ? "" : signatureBlock[holdStart..holdEnd];
        if (!hold.Contains("\n            $signingFailures.Add($message)\n", StringComparison.Ordinal))
        {
            problems.Add("The signature step's $hold does not keep the failure with \"$signingFailures.Add($message)\".");
        }

        if (ThrowWord().IsMatch(hold))
        {
            problems.Add("The signature step's $hold throws, so a held failure would stop the pack before its packed start.");
        }

        foreach (string line in script.Split('\n').Where(line => line.Contains("$signingFailures", StringComparison.Ordinal) && !line.TrimStart().StartsWith('#')))
        {
            string trimmed = line.Trim();
            bool changes = Regex.IsMatch(trimmed, @"\$signingFailures\s*=|\$signingFailures\.(?:Clear|Remove\w*|Insert)\(");
            if (changes && trimmed != "$signingFailures = [Collections.Generic.List[string]]::new()")
            {
                problems.Add($"The packing script changes the held signature failures with \"{trimmed}\"; only their one list and its Add may.");
            }
        }

        if (!Block(script, VerdictLine).Split('\n').Any(line => line.StartsWith("    if ($signingFailures.Count -gt 0) { throw ", StringComparison.Ordinal)))
        {
            problems.Add("The step 'signature verdict' does not throw with \"if ($signingFailures.Count -gt 0) { throw \" when a signature check failed, so a held failure would pass the pack.");
        }

        return problems;
    }

    // Every way part 5 of the signature step could judge the package's bundle
    // as a whole (see ThePackageBundleIsNeverJudgedAsAWhole): a throw that
    // reads the unfiltered codesign failures, no filter that leaves out the
    // main program, no throw on the filtered failures, or no throw when the
    // package's Mach-O files differ from the zip's bundle's.
    private static List<string> PackageBundleProblems(string script)
    {
        List<string> problems = [];
        string block = CodeOnly(PackScript, Block(script, SignatureLine));
        int start = block.IndexOf("\n            Write-Host '--- the bundle inside the full package'", StringComparison.Ordinal);
        int end = start < 0 ? -1 : block.IndexOf("\n        } catch { & $hold 'the bundle inside the full package' $_ }", start, StringComparison.Ordinal);
        if (end < 0)
        {
            problems.Add("The signature step has no part for the bundle inside the full package, closed by a catch that holds its failure.");
            return problems;
        }

        string[] lines = block[start..end].Split('\n');
        foreach (string line in lines.Where(line => ThrowWord().IsMatch(line) && line.Contains("$packageFiles.Failed", StringComparison.Ordinal)))
        {
            problems.Add($"Part 5 judges codesign --verify on every Mach-O file of the package's bundle, the main program too, which verifies the whole bundle whose seal the package breaks: \"{line.Trim()}\".");
        }

        string[] needed =
        [
            "$mainName = \"MacOS/$program\"",
            "$judgedFailed = @($packageFiles.Failed | Where-Object { $_ -cne $mainName })",
            "if ($judgedFailed.Count -gt 0) { throw ",
            "$notSame = @($packageFiles.Files | Where-Object { -not (Test-Path -LiteralPath (Join-Path $contents $_) -PathType Leaf) -or (Get-Sha256 (Join-Path $packageContents $_)) -cne (Get-Sha256 (Join-Path $contents $_)) })",
            "if ($notSame.Count -gt 0) { throw ",
        ];
        foreach (string text in needed.Where(text => !lines.Any(line => line.TrimStart().StartsWith(text, StringComparison.Ordinal))))
        {
            problems.Add($"Part 5 lacks the line \"{text}\", so it either judges the main program, which stands for the whole bundle, or no longer shows that the package's Mach-O files are the zip's bundle's.");
        }

        return problems;
    }

    private static List<(string Name, int Line)> Steps(string[] lines) =>
        [.. lines.Select((line, index) => (Match: StepLine().Match(line), Index: index)).Where(step => step.Match.Success).Select(step => (step.Match.Groups["name"].Value, step.Index))];

    // The text from the line that starts with the head to the next "}" at the
    // start of a line, that line included; empty when there is no such line.
    private static string Block(string script, string head)
    {
        int start = 0;
        if (!script.StartsWith(head, StringComparison.Ordinal))
        {
            int at = script.IndexOf("\n" + head, StringComparison.Ordinal);
            if (at < 0)
            {
                return "";
            }

            start = at + 1;
        }

        int end = script.IndexOf("\n}\n", start, StringComparison.Ordinal);
        return end < 0 ? script[start..] : script[start..(end + 3)];
    }

    // The repository's files with these extensions, by their path from the
    // root with "/", read with plain line endings; build output, test results,
    // packed output and hidden folders other than .github are left out.
    private static Dictionary<string, string> RepositoryFiles(string[] extensions)
    {
        string root = ReleaseMatrix.RepositoryRoot();
        Dictionary<string, string> files = new(StringComparer.Ordinal);
        Stack<string> folders = new();
        folders.Push(root);
        while (folders.Count > 0)
        {
            string folder = folders.Pop();
            foreach (string child in Directory.EnumerateDirectories(folder))
            {
                string name = Path.GetFileName(child);
                bool hidden = name.StartsWith('.') && name != ".github";
                if (!hidden && !SkippedFolders.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    folders.Push(child);
                }
            }

            foreach (string file in Directory.EnumerateFiles(folder).Where(file => extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)))
            {
                files[Path.GetRelativePath(root, file).Replace('\\', '/')] = File.ReadAllText(file).Replace("\r\n", "\n", StringComparison.Ordinal);
            }
        }

        return files;
    }

    private static Dictionary<string, string> With(Dictionary<string, string> files, string path, string text) => new(files, StringComparer.Ordinal) { [path] = text };

    [GeneratedRegex(@"^\s*(?:-\s+)?(?:run:\s*)?(?:&\s*)?(?:(?:dnx|dotnet\s+dnx|dotnet\s+tool\s+exec)\s+)?vpk(?:\s+--version\s+(?<version>\S+))?\s+(?<verb>[A-Za-z][\w-]*)")]
    private static partial Regex VpkCommand();

    [GeneratedRegex(@"['""]vpk['""]\s*,\s*(?:['""]--version['""]\s*,\s*(?<version>[^,\s]+)\s*,\s*)?['""](?<verb>[A-Za-z][\w-]*)['""]")]
    private static partial Regex VpkArgumentList();

    // A start with no arguments in the window scripts: Start-Trial with an
    // empty list, or Start-Process on the program with no -ArgumentList.
    [GeneratedRegex(@"Start-Trial '\w+' @\(\)|Start-Process -FilePath \$Program -PassThru")]
    private static partial Regex NoArgumentStart();

    [GeneratedRegex(@"^\$\w+\.velopack$")]
    private static partial Regex MatrixRead();

    // A call of codesign at the start of a line or after the call operator or
    // a shell chain, with the ad hoc identity: --sign - or -s -.
    [GeneratedRegex(@"(?m)(?:^\s*|&\s*)codesign\b[^\n]*\s(?:--sign|-s)\s+-(?=\s|$)")]
    private static partial Regex HandSigning();

    [GeneratedRegex(@"\bthrow\b")]
    private static partial Regex ThrowWord();

    [GeneratedRegex(@"^Invoke-Step '(?<name>[^']+)' \{\s*$")]
    private static partial Regex StepLine();

    [GeneratedRegex(@"(?m)^\s*&\s+\$pwsh\s+@windowCall\s*(?:\|\s*Out-Host\s*)?$")]
    private static partial Regex WindowScriptCall();

    [GeneratedRegex(@"(?m)^\s*\$windowCalls\.Add\(\[string\[\]\] @\('-NoProfile', '-File', \(Join-Path \$PSScriptRoot 'Show-TrialWindowOnLinux\.ps1'\), '-Program', \$download, '-Out', \$windowDirectory, '-RequireWindow'\)\)\s*$")]
    private static partial Regex LinuxWindowCall();

    [GeneratedRegex(@"(?m)^\s*\$windowCalls\.Add\(\[string\[\]\] \(@\('-NoProfile', '-File', \(Join-Path \$PSScriptRoot 'Show-TrialWindowOnMac\.ps1'\), '-Part', \$part, '-Program', \$bundle, '-Out', \$windowDirectory\) \+ \$dialogSwitch\)\)\s*$")]
    private static partial Regex MacWindowCall();

    // The Mac platform check's only extra: -SkipFileDialog (MC2, #451), for
    // the PlatformCheck part and only with the switch.
    [GeneratedRegex(@"(?m)^\s*\$dialogSwitch = if \(\$SkipFileDialog -and \$part -ceq 'PlatformCheck'\) \{ @\('-SkipFileDialog'\) \} else \{ @\(\) \}\s*$")]
    private static partial Regex MacDialogSwitch();

    // PK3: the Windows window script on the program Setup installed.
    [GeneratedRegex(@"(?m)^\s*\$windowCalls\.Add\(\[string\[\]\] @\('-NoProfile', '-File', \(Join-Path \$PSScriptRoot 'Show-TrialWindowOnWindows\.ps1'\), '-Program', \$packedProgram, '-Out', \$windowDirectory\)\)\s*$")]
    private static partial Regex WindowsWindowCall();

    // PK3: the installed program is current\<program>.exe under the install root.
    [GeneratedRegex(@"(?m)^\$packedProgram = .*elseif \(\$system -ceq 'Windows'\) \{ Join-Path \$installRoot 'current' \$programFile \}")]
    private static partial Regex WindowsPackedProgram();

    // A PowerShell keyword that leaves a script block or the script, where a
    // statement starts: at the start of a line or after "{" or ";".
    [GeneratedRegex(@"(?im)(?:^|[{;])\s*(?<word>return|exit|break|continue)(?![\w-])")]
    private static partial Regex WayOut();
}
