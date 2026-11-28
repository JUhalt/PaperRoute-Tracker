using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.Updates;

namespace PaperRoute.Desktop.Tests.Release;

// The release matrix and the channel table, tied together (release design
// 2.2, 2.3 and 5.1, build 22 / MT1): a channel name cannot differ between
// packaging/release-matrix.json, which the release workflow will read from
// RW2 on, and
// ReleaseChannels, which names the channel the new app asks its updates for.
// Windows keeps the names today's app and today's release.yml use, so every
// installed 1.0.x keeps its feed (the maintainer's answer R3). Each test reads
// files and pure functions only, so it runs the same on every system and is
// skipped on none. Where a check could pass by reading nothing, it is run
// once more on a doctored copy and must then report the fault (its teeth).
[TestClass]
public sealed partial class ReleaseChannelTests
{
    private static readonly AppUpdateChannel[] Tracks = [AppUpdateChannel.Stable, AppUpdateChannel.Preview];

    public TestContext TestContext { get; set; } = null!;

    // Fails when any of the row × track names in ReleaseChannels differs
    // from the matrix, or one side has a row the other lacks.
    [TestMethod]
    public void ReleaseChannelsMatchTheReleaseMatrix()
    {
        ReleaseMatrix matrix = ReleaseMatrix.Load();
        Assert.IsNotEmpty(matrix.Rows, $"{ReleaseMatrix.RelativePath} lists no rows.");

        List<string> problems = ChannelDifferences(matrix.Rows, ReleaseChannels.Rows);
        Assert.IsEmpty(problems,
            $"ReleaseChannels (PaperRoute.ViewModels/Updates/ReleaseChannels.cs) and {ReleaseMatrix.RelativePath} must name the same " +
            "rows and channels, or a copy would ask for a feed the release never makes: " + string.Join(" ", problems));
        TestContext.WriteLine($"Compared {matrix.Rows.Count * Tracks.Length} channel names: " +
            string.Join(", ", matrix.Rows.Select(row => $"{row.Rid} {row.Stable}/{row.Preview}")));

        // Each row of the table is the system and process its RID names, and
        // For answers with that row's names.
        foreach (ReleaseChannelRow row in ReleaseChannels.Rows)
        {
            (OSPlatform os, Architecture architecture) = SystemOf(row.Rid);
            Assert.AreEqual(os, row.System, $"{row.Rid}: the row's system is not the RID's.");
            Assert.AreEqual(architecture, row.ProcessArchitecture, $"{row.Rid}: the row's architecture is not the RID's.");
            Assert.AreEqual(row.Stable, ReleaseChannels.For(os, architecture, AppUpdateChannel.Stable), $"{row.Rid}: For gives another Stable channel.");
            Assert.AreEqual(row.Preview, ReleaseChannels.For(os, architecture, AppUpdateChannel.Preview), $"{row.Rid}: For gives another Preview channel.");
        }

        // Teeth: one renamed channel, and one missing row, are each reported.
        List<ReleaseMatrixRow> renamed = [.. matrix.Rows.Select(row => row.Rid == "linux-x64" ? row with { Preview = "linux-preview" } : row)];
        Assert.IsTrue(ChannelDifferences(renamed, ReleaseChannels.Rows).Any(problem => problem.Contains("linux-preview", StringComparison.Ordinal)),
            "A renamed Linux Preview channel in the matrix is not reported.");
        List<ReleaseMatrixRow> missing = [.. matrix.Rows.Where(row => row.Rid != "osx-x64")];
        Assert.IsTrue(ChannelDifferences(missing, ReleaseChannels.Rows).Any(problem => problem.Contains("osx-x64", StringComparison.Ordinal)),
            "A row missing from the matrix is not reported.");
    }

    // Fails when Windows x64 is not exactly "stable" / "preview": in the
    // table, in the matrix, in every --channel of today's release.yml, and in
    // today's WinForms app (UpdateService.ChannelName).
    [TestMethod]
    public void WindowsKeepsTodaysChannelNames()
    {
        Assert.AreEqual("stable", ReleaseChannels.For(OSPlatform.Windows, Architecture.X64, AppUpdateChannel.Stable),
            "The new app on Windows must ask for today's Stable channel, or every installed 1.0.x Stable copy loses its feed.");
        Assert.AreEqual("preview", ReleaseChannels.For(OSPlatform.Windows, Architecture.X64, AppUpdateChannel.Preview),
            "The new app on Windows must ask for today's Preview channel (the maintainer's answer R3: Preview is shared).");

        ReleaseMatrixRow windows = ReleaseMatrix.Load().Rows.Single(row => row.Rid == "win-x64");
        Assert.AreEqual("stable", windows.Stable, $"{ReleaseMatrix.RelativePath}: win-x64's Stable channel is not today's.");
        Assert.AreEqual("preview", windows.Preview, $"{ReleaseMatrix.RelativePath}: win-x64's Preview channel is not today's.");

        string workflow = ReleaseMatrix.ReadRepositoryFile(".github/workflows/release.yml");
        List<string> found = [];
        List<string> problems = ReleaseWorkflowChannelProblems(workflow, windows.Stable, windows.Preview, found);
        Assert.IsEmpty(problems, "release.yml packs, downloads or uploads another channel than the matrix's Windows row: " + string.Join(" ", problems));
        Assert.IsGreaterThanOrEqualTo(3, found.Count, "release.yml was not read: fewer than three --channel options were found.");
        TestContext.WriteLine("release.yml's channels: " + string.Join("; ", found));

        // Teeth: a literal channel and the metadata step's choice, each
        // renamed, are reported.
        Assert.IsTrue(workflow.Contains("--channel stable", StringComparison.Ordinal), "release.yml has no literal --channel stable to doctor.");
        Assert.IsNotEmpty(ReleaseWorkflowChannelProblems(workflow.Replace("--channel stable", "--channel win-stable", StringComparison.Ordinal), "stable", "preview", []),
            "A renamed literal --channel in release.yml is not reported.");
        Assert.IsNotEmpty(ReleaseWorkflowChannelProblems(workflow.Replace("{ 'preview' }", "{ 'win-preview' }", StringComparison.Ordinal), "stable", "preview", []),
            "A renamed channel in release.yml's metadata step is not reported.");

        // Today's WinForms app names the same two (it leaves master at the
        // switch, SW1, and this check goes with it).
        string updateService = ReleaseMatrix.ReadRepositoryFile("ManuscriptPipeline/Services/UpdateService.vb");
        Match channelName = WinFormsChannelName().Match(updateService);
        Assert.IsTrue(channelName.Success, "UpdateService.ChannelName no longer reads \"If channel = AppUpdateChannel.Preview Then Return ... End If Return ...\".");
        Assert.IsFalse(WinFormsChannelName().IsMatch(updateService.Replace("Function ChannelName(", "Function OtherName(", StringComparison.Ordinal)),
            "The ChannelName reader matches another function than ChannelName.");
        Assert.AreEqual(windows.Preview, channelName.Groups["preview"].Value, "Today's WinForms app asks for another Preview channel than the matrix's Windows row.");
        Assert.AreEqual(windows.Stable, channelName.Groups["stable"].Value, "Today's WinForms app asks for another Stable channel than the matrix's Windows row.");
    }

    // Fails when two rows or tracks share a name, or a name fails Velopack's
    // id rule.
    [TestMethod]
    public void EveryChannelIsUniqueAndAValidNuGetId()
    {
        List<string> fromMatrix = [.. ReleaseMatrix.Load().Rows.SelectMany(row => new[] { row.Stable, row.Preview })];
        List<string> fromTable = [.. ReleaseChannels.Rows.SelectMany(row => new[] { row.Stable, row.Preview })];
        foreach ((string source, List<string> names) in new[] { (ReleaseMatrix.RelativePath, fromMatrix), ("ReleaseChannels", fromTable) })
        {
            Assert.IsEmpty(Duplicates(names), $"{source} gives two rows or tracks one channel, so their feeds would overwrite each other: " +
                string.Join(", ", Duplicates(names)));
            string[] invalid = [.. names.Where(name => !IsValidVelopackId(name))];
            Assert.IsEmpty(invalid, $"{source} names a channel Velopack refuses (letters, digits, '_', '.' and '-' only): " + string.Join(", ", invalid));
        }

        // Teeth: the rule refuses a space, a slash and an empty name, and
        // takes a name of the matrix's form; a repeat differing only in case
        // is a duplicate (feed files on Windows ignore case).
        Assert.IsTrue(IsValidVelopackId("linux-x64-stable"), "The id rule refuses a valid name.");
        foreach (string bad in new[] { "osx arm64", "osx/arm64", "" })
        {
            Assert.IsFalse(IsValidVelopackId(bad), $"The id rule takes \"{bad}\".");
        }

        Assert.IsNotEmpty(Duplicates(["stable", "preview", "Stable"]), "A repeat differing only in case is not found.");
    }

    // Fails when an x64 process on an arm64 machine does not get osx-x64-…:
    // the channel follows the process's architecture, never the machine's.
    [TestMethod]
    public void ChannelFollowsTheProcessNotTheMachine()
    {
        Assert.AreEqual("osx-x64-stable", ReleaseChannels.For(OSPlatform.OSX, Architecture.X64, AppUpdateChannel.Stable));
        Assert.AreEqual("osx-x64-preview", ReleaseChannels.For(OSPlatform.OSX, Architecture.X64, AppUpdateChannel.Preview));
        Assert.AreEqual("osx-arm64-stable", ReleaseChannels.For(OSPlatform.OSX, Architecture.Arm64, AppUpdateChannel.Stable));
        Assert.AreEqual("osx-arm64-preview", ReleaseChannels.For(OSPlatform.OSX, Architecture.Arm64, AppUpdateChannel.Preview));

        // This process's answer is For with its own system and process
        // architecture, on every runner.
        OSPlatform? running = ReleaseChannels.RunningSystem();
        foreach (AppUpdateChannel track in Tracks)
        {
            string? expected = running is OSPlatform os ? ReleaseChannels.For(os, RuntimeInformation.ProcessArchitecture, track) : null;
            Assert.AreEqual(expected, ReleaseChannels.ForThisProcess(track), $"ForThisProcess({track}) is not this process's row.");
        }

        TestContext.WriteLine($"This process: {RuntimeInformation.OSDescription}, process {RuntimeInformation.ProcessArchitecture}, " +
            $"machine {RuntimeInformation.OSArchitecture}: {ReleaseChannels.ForThisProcess(AppUpdateChannel.Stable) ?? "no channel"} / " +
            $"{ReleaseChannels.ForThisProcess(AppUpdateChannel.Preview) ?? "no channel"}.");

        // No runner runs an x64 process on an arm64 machine, so the source
        // shows it: the table reads the process's architecture and never the
        // machine's.
        string source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ViewModelSources", "Updates", "ReleaseChannels.cs"));
        Assert.IsTrue(source.Contains("RuntimeInformation.ProcessArchitecture", StringComparison.Ordinal),
            "ReleaseChannels.ForThisProcess does not read RuntimeInformation.ProcessArchitecture.");
        Assert.IsFalse(source.Contains("OSArchitecture", StringComparison.Ordinal),
            "ReleaseChannels reads the machine's architecture (OSArchitecture): an Intel build under Rosetta would be offered the Apple-silicon files.");
    }

    // Fails when Linux arm64 or Windows arm64 (or another system with no
    // row) gets a name.
    [TestMethod]
    public void AnUnlistedSystemHasNoChannel()
    {
        (OSPlatform, Architecture)[] unlisted =
        [
            (OSPlatform.Linux, Architecture.Arm64),
            (OSPlatform.Windows, Architecture.Arm64),
            (OSPlatform.Linux, Architecture.Arm),
            (OSPlatform.OSX, Architecture.X86),
            (OSPlatform.FreeBSD, Architecture.X64),
        ];
        foreach ((OSPlatform os, Architecture architecture) in unlisted)
        {
            foreach (AppUpdateChannel track in Tracks)
            {
                Assert.IsNull(ReleaseChannels.For(os, architecture, track),
                    $"{os} {architecture} has no release row, yet gets a {track} channel: it would be offered another system's files.");
            }
        }

        // Teeth: the same lookup answers for a listed system.
        Assert.IsNotNull(ReleaseChannels.For(OSPlatform.Linux, Architecture.X64, AppUpdateChannel.Stable), "The lookup answers nothing at all.");
    }

    // Fails when a row's runner is not the runner build.yml uses for that
    // RID.
    [TestMethod]
    public void TheReleaseRunnersAreTheTrialRunners()
    {
        ReleaseMatrix matrix = ReleaseMatrix.Load();
        string workflow = ReleaseMatrix.ReadRepositoryFile(".github/workflows/build.yml");
        List<string> found = [];
        List<string> problems = RunnerProblems(workflow, matrix.Rows, found);
        Assert.IsEmpty(problems, $"{ReleaseMatrix.RelativePath} would release on another runner than CI tests on: " + string.Join(" ", problems));
        TestContext.WriteLine("build.yml's runtimes and runners: " + string.Join("; ", found));

        // Teeth: a moved Intel Mac runner in build.yml is reported.
        Assert.IsTrue(workflow.Contains("runner: macos-26-intel", StringComparison.Ordinal), "build.yml has no Intel Mac runner to doctor.");
        string doctored = workflow.Replace("runner: macos-26-intel", "runner: macos-15-intel", StringComparison.Ordinal);
        Assert.IsTrue(RunnerProblems(doctored, matrix.Rows, []).Any(problem => problem.Contains("osx-x64", StringComparison.Ordinal)),
            "A changed Intel Mac runner in build.yml is not reported.");
    }

    // Fails when the release id is not JUhalt.PaperRouteTracker, the title
    // not ProductInfo.ProductName, the program not PaperRouteTracker, or the
    // identity differs from release.yml's vpk pack line (until the release
    // workflow reads the matrix).
    [TestMethod]
    public void TheReleaseIdentityKeepsTodaysNames()
    {
        ReleaseMatrix matrix = ReleaseMatrix.Load();
        Assert.AreEqual("JUhalt.PaperRouteTracker", matrix.Release.PackId, "The release package id is the one every installed 1.0.x updates under.");
        Assert.AreEqual(ProductInfo.ProductName, matrix.Release.Title, "The release title is the product's name.");
        Assert.AreEqual("PaperRouteTracker", matrix.Program, "The main program keeps today's name, which the Start menu shortcuts of 1.0.x start.");
        Assert.AreEqual("io.github.juhalt.PaperRouteTracker", matrix.Release.BundleId,
            "The macOS bundle id is permanent (the maintainer's answer R6 (a)).");

        string workflow = ReleaseMatrix.ReadRepositoryFile(".github/workflows/release.yml");
        Assert.AreEqual(matrix.Release.PackId, PackOption(workflow, "packId"), "release.yml's --packId is not the matrix's release id.");
        Assert.AreEqual(matrix.Release.Title, PackOption(workflow, "packTitle"), "release.yml's --packTitle is not the matrix's release title.");
        Assert.AreEqual(matrix.PackAuthors, PackOption(workflow, "packAuthors"), "release.yml's --packAuthors is not the matrix's packAuthors.");
        Assert.AreEqual(matrix.Program + ".exe", PackOption(workflow, "mainExe"), "release.yml's --mainExe is not the matrix's program.");
    }

    // Fails when the rehearsal id, title or bundle id equals the release
    // one, or the rehearsal id does not end in .Rehearsal.
    [TestMethod]
    public void TheRehearsalIdentityCannotMeetARealInstall()
    {
        ReleaseMatrix matrix = ReleaseMatrix.Load();
        ReleaseIdentity release = matrix.Release;
        ReleaseIdentity rehearsal = matrix.Rehearsal;
        Assert.IsFalse(string.Equals(release.PackId, rehearsal.PackId, StringComparison.OrdinalIgnoreCase),
            "The rehearsal package id equals the release one, so a test Setup would install over a real copy.");
        Assert.IsFalse(string.Equals(release.Title, rehearsal.Title, StringComparison.OrdinalIgnoreCase),
            "The rehearsal title equals the release one, so a person could not tell a test build in the Start menu, the Dock or Finder.");
        Assert.IsFalse(string.Equals(release.BundleId, rehearsal.BundleId, StringComparison.OrdinalIgnoreCase),
            "The rehearsal bundle id equals the release one, so a test build would share the real app's keychain items and permissions.");
        Assert.IsTrue(rehearsal.PackId.EndsWith(".Rehearsal", StringComparison.Ordinal),
            $"The rehearsal package id \"{rehearsal.PackId}\" does not end in .Rehearsal.");
    }

    // Fails when <id>-stable-Setup.exe from the matrix differs from any
    // WinGet manifest's installer file name.
    [TestMethod]
    public void TheStableSetupNameIsWinGetsAddress()
    {
        ReleaseMatrix matrix = ReleaseMatrix.Load();
        ReleaseMatrixRow windows = matrix.Rows.Single(row => row.Rid == "win-x64");

        // Velopack 1.2.161 names a Windows Setup "<id>-<channel>-Setup.exe"
        // (DefaultName.GetSuggestedSetupName).
        string setup = $"{matrix.Release.PackId}-{windows.Stable}-Setup.exe";
        Assert.IsTrue(Regex.IsMatch(setup, "^" + Regex.Escape(windows.Download).Replace(@"\*", ".*", StringComparison.Ordinal) + "$"),
            $"{setup} is not the Windows row's download ({windows.Download}).");

        string manifests = Path.Combine(ReleaseMatrix.RepositoryRoot(), "packaging", "winget", "manifests");
        string[] installers = Directory.GetFiles(manifests, "*.installer.yaml", SearchOption.AllDirectories);
        Assert.IsNotEmpty(installers, "packaging/winget/manifests holds no installer manifest.");
        foreach (string installer in installers)
        {
            string[] urls = [.. File.ReadAllLines(installer)
                .Select(line => line.TrimStart(' ', '-'))
                .Where(line => line.StartsWith("InstallerUrl:", StringComparison.Ordinal))
                .Select(line => line["InstallerUrl:".Length..].Trim().Trim('\'', '"'))];
            Assert.IsNotEmpty(urls, $"{Path.GetFileName(installer)} has no InstallerUrl.");
            foreach (string url in urls)
            {
                Assert.AreEqual(setup, url[(url.LastIndexOf('/') + 1)..],
                    $"{Path.GetRelativePath(manifests, installer)}: WinGet downloads another file than the release's Stable Setup.");
            }
        }
    }

    // Every difference between the matrix's rows and the table's, by RID.
    private static List<string> ChannelDifferences(IReadOnlyList<ReleaseMatrixRow> file, IReadOnlyList<ReleaseChannelRow> table)
    {
        List<string> problems = [];
        problems.AddRange(Duplicates([.. file.Select(row => row.Rid)]).Select(rid => $"The matrix lists {rid} twice."));
        problems.AddRange(Duplicates([.. table.Select(row => row.Rid)]).Select(rid => $"ReleaseChannels lists {rid} twice."));
        foreach (ReleaseMatrixRow row in file)
        {
            ReleaseChannelRow? code = table.FirstOrDefault(candidate => candidate.Rid == row.Rid);
            if (code is null)
            {
                problems.Add($"The matrix has a row {row.Rid} that ReleaseChannels lacks.");
                continue;
            }

            if (!string.Equals(row.Stable, code.Stable, StringComparison.Ordinal))
            {
                problems.Add($"{row.Rid} Stable: the matrix says \"{row.Stable}\", ReleaseChannels \"{code.Stable}\".");
            }

            if (!string.Equals(row.Preview, code.Preview, StringComparison.Ordinal))
            {
                problems.Add($"{row.Rid} Preview: the matrix says \"{row.Preview}\", ReleaseChannels \"{code.Preview}\".");
            }
        }

        problems.AddRange(table.Where(code => file.All(row => row.Rid != code.Rid))
            .Select(code => $"ReleaseChannels has a row {code.Rid} that the matrix lacks."));
        return problems;
    }

    // Every --channel of release.yml against the Windows row's two names: a
    // literal channel must match the track its step's condition names, and
    // the metadata step's choice must give Preview to a pre-release tag and
    // Stable to the rest. Each option found is added to found.
    private static List<string> ReleaseWorkflowChannelProblems(string workflow, string stable, string preview, List<string> found)
    {
        List<string> problems = [];
        MatchCollection choices = MetadataChannelChoice().Matches(workflow);
        if (choices.Count != 1)
        {
            problems.Add($"release.yml has {choices.Count} lines \"$channel = if ($isPrerelease) {{ '…' }} else {{ '…' }}\", not one.");
        }
        else
        {
            found.Add($"metadata step: pre-release '{choices[0].Groups["pre"].Value}', otherwise '{choices[0].Groups["other"].Value}'");
            if (choices[0].Groups["pre"].Value != preview || choices[0].Groups["other"].Value != stable)
            {
                problems.Add($"The metadata step chooses '{choices[0].Groups["pre"].Value}' and '{choices[0].Groups["other"].Value}', not '{preview}' and '{stable}'.");
            }
        }

        foreach (string step in Regex.Split(workflow, @"(?m)^(?=\s*- name: )"))
        {
            string name = Regex.Match(step, @"^\s*- name: (.+)$", RegexOptions.Multiline).Groups[1].Value.Trim();
            string condition = Regex.Match(step, @"^\s+if: (.+)$", RegexOptions.Multiline).Groups[1].Value;
            foreach (Match option in Regex.Matches(step, @"--channel\s+(""[^""]*""|\S+)"))
            {
                string value = option.Groups[1].Value.Trim('"');
                found.Add($"{name}: {value}");
                if (value == "${{ steps.meta.outputs.channel }}")
                {
                    continue;
                }

                string? expected =
                    condition.Contains("is_prerelease == 'true'", StringComparison.Ordinal) ? preview :
                    condition.Contains("is_prerelease != 'true'", StringComparison.Ordinal) ? stable : null;
                if (expected is null)
                {
                    problems.Add($"\"{name}\" sets --channel {value} without a condition on is_prerelease, so its track is unknown.");
                }
                else if (value != expected)
                {
                    problems.Add($"\"{name}\" sets --channel {value}, not {expected}.");
                }
            }
        }

        return problems;
    }

    // Every row whose runner is not the one build.yml uses for its RID, or
    // not the runner of a trial job. A job pairs a runner with a RID by a
    // literal runs-on and a literal --runtime, or by a matrix entry that names
    // both runner and rid. Each pair found is added to found.
    private static List<string> RunnerProblems(string workflow, IReadOnlyList<ReleaseMatrixRow> rows, List<string> found)
    {
        List<(string Rid, string Runner)> pairs = [];
        HashSet<string> trialRunners = new(StringComparer.Ordinal);
        foreach (WorkflowJob job in Jobs(workflow))
        {
            List<string> jobRunners = [];
            if (job.RunsOn == "${{ matrix.runner }}")
            {
                pairs.AddRange(job.MatrixPairs);
                jobRunners.AddRange(job.MatrixPairs.Select(pair => pair.Runner));
            }
            else if (!job.RunsOn.Contains("${{", StringComparison.Ordinal))
            {
                pairs.AddRange(job.LiteralRuntimes.Select(rid => (rid, job.RunsOn)));
                jobRunners.Add(job.RunsOn);
            }

            if (job.Name.StartsWith("Avalonia Board trial", StringComparison.Ordinal))
            {
                trialRunners.UnionWith(jobRunners);
            }
        }

        found.AddRange(pairs.Distinct().Select(pair => $"{pair.Rid} on {pair.Runner}"));
        found.Add("trial runners: " + string.Join(", ", trialRunners.Order(StringComparer.Ordinal)));

        List<string> problems = [];
        foreach (ReleaseMatrixRow row in rows)
        {
            string[] runners = [.. pairs.Where(pair => pair.Rid == row.Rid).Select(pair => pair.Runner).Distinct().Order(StringComparer.Ordinal)];
            if (runners.Length == 0)
            {
                problems.Add($"build.yml builds no {row.Rid}, so no CI run shows the {row.Rid} row on {row.Runner}.");
            }
            else if (runners.Any(runner => runner != row.Runner))
            {
                problems.Add($"{row.Rid}: the matrix says {row.Runner}, build.yml uses {string.Join(", ", runners)}.");
            }

            if (!trialRunners.Contains(row.Runner))
            {
                problems.Add($"{row.Rid}: {row.Runner} runs no Avalonia trial job in build.yml.");
            }
        }

        return problems;
    }

    private sealed record WorkflowJob(string Name, string RunsOn, IReadOnlyList<string> LiteralRuntimes, IReadOnlyList<(string Rid, string Runner)> MatrixPairs);

    // build.yml's jobs, read by lines: each job is a two-space key under
    // "jobs:", with its name, runs-on, literal --runtime values and matrix
    // include entries. Comment lines are left out.
    private static List<WorkflowJob> Jobs(string workflow)
    {
        string[] lines = [.. workflow.Split('\n').Where(line => !line.TrimStart().StartsWith('#'))];
        int start = Array.IndexOf(lines, "jobs:");
        Assert.IsGreaterThanOrEqualTo(0, start, "build.yml has no \"jobs:\" line.");
        List<int> heads = [.. Enumerable.Range(start + 1, lines.Length - start - 1).Where(index => JobHead().IsMatch(lines[index]))];
        List<WorkflowJob> jobs = [];
        for (int i = 0; i < heads.Count; i++)
        {
            string[] body = lines[(heads[i] + 1)..(i + 1 < heads.Count ? heads[i + 1] : lines.Length)];
            string Key(string key) => body.Select(line => Regex.Match(line, $"^    {key}: (.+)$")).FirstOrDefault(match => match.Success)?.Groups[1].Value.Trim() ?? "";
            string text = string.Join('\n', body);
            List<string> runtimes = [.. Regex.Matches(text, @"--runtime\s+([A-Za-z0-9.-]+)(?=\s|$)").Select(match => match.Groups[1].Value)];

            List<(string, string)> matrixPairs = [];
            int include = Array.FindIndex(body, line => line.Trim() == "include:");
            if (include >= 0)
            {
                int indent = body[include].Length - body[include].TrimStart().Length;
                List<Dictionary<string, string>> entries = [];
                foreach (string line in body[(include + 1)..].TakeWhile(line => line.Trim().Length == 0 || line.Length - line.TrimStart().Length > indent))
                {
                    Match entry = Regex.Match(line, @"^\s*(-\s+)?([A-Za-z_][\w-]*):\s*(.*)$");
                    if (!entry.Success)
                    {
                        continue;
                    }

                    if (entry.Groups[1].Success)
                    {
                        entries.Add(new Dictionary<string, string>(StringComparer.Ordinal));
                    }

                    if (entries.Count > 0)
                    {
                        entries[^1][entry.Groups[2].Value] = entry.Groups[3].Value.Trim();
                    }
                }

                matrixPairs.AddRange(entries
                    .Where(entry => entry.ContainsKey("rid") && entry.ContainsKey("runner"))
                    .Select(entry => (entry["rid"], entry["runner"])));
            }

            jobs.Add(new WorkflowJob(Key("name"), Key("runs-on"), runtimes, matrixPairs));
        }

        return jobs;
    }

    // The value release.yml's vpk pack step gives an option, without its
    // quotes; the option appears exactly once.
    private static string PackOption(string workflow, string name)
    {
        MatchCollection matches = Regex.Matches(workflow, "--" + name + @" +(""[^""]*""|\S+)");
        Assert.HasCount(1, matches, $"release.yml sets --{name} {matches.Count} times, not once.");
        return matches[0].Groups[1].Value.Trim('"');
    }

    // The system and process architecture a RID names.
    private static (OSPlatform, Architecture) SystemOf(string rid)
    {
        string[] parts = rid.Split('-');
        Assert.HasCount(2, parts, $"\"{rid}\" is not <system>-<architecture>.");
        OSPlatform os = parts[0] switch
        {
            "win" => OSPlatform.Windows,
            "linux" => OSPlatform.Linux,
            "osx" => OSPlatform.OSX,
            _ => throw new AssertFailedException($"\"{rid}\" names a system no release builds for."),
        };
        Architecture architecture = parts[1] switch
        {
            "x64" => Architecture.X64,
            "arm64" => Architecture.Arm64,
            _ => throw new AssertFailedException($"\"{rid}\" names an architecture no release builds for."),
        };
        return (os, architecture);
    }

    // Velopack 1.2.161's id rule (NugetUtil.IsValidNuGetId, read from the
    // package's Velopack.dll: Regex.IsMatch(id, @"^[\w\.-]*$")), with an
    // empty name refused as well.
    private static bool IsValidVelopackId(string name) => name.Length > 0 && VelopackIdRule().IsMatch(name);

    private static List<string> Duplicates(IReadOnlyList<string> names) =>
        [.. names.GroupBy(name => name, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1).Select(group => group.Key)];

    [GeneratedRegex(@"^[\w\.-]*$")]
    private static partial Regex VelopackIdRule();

    [GeneratedRegex(@"\$channel\s*=\s*if\s*\(\s*\$isPrerelease\s*\)\s*\{\s*'(?<pre>[^']*)'\s*\}\s*else\s*\{\s*'(?<other>[^']*)'\s*\}")]
    private static partial Regex MetadataChannelChoice();

    [GeneratedRegex(@"Function ChannelName\((?:(?!End Function)[\s\S])*?If channel = AppUpdateChannel\.Preview Then\s*Return ""(?<preview>[^""]*)""\s*End If\s*Return ""(?<stable>[^""]*)""")]
    private static partial Regex WinFormsChannelName();

    [GeneratedRegex(@"^  [A-Za-z0-9_-]+:\s*$")]
    private static partial Regex JobHead();
}
