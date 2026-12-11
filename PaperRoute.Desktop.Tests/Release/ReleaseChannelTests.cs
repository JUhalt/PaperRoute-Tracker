using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.Updates;

namespace PaperRoute.Desktop.Tests.Release;

// The release matrix and the channel table, tied together (release design
// 2.2, 2.3 and 5.1, build 22 / MT1): a channel name cannot differ between
// packaging/release-matrix.json, which the release workflow reads, and
// ReleaseChannels, which names the channel the new app asks its updates for.
// Windows keeps today's Stable channel, so the final 1.1.0 updates every
// installed 1.0.x in place; its Preview has a channel and an identity of its
// own, so it installs beside 1.0.x (this replaces the answer R3 and awaits
// the maintainer's confirmation). Each test reads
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

    // Fails when Windows x64's Stable channel is not today's "stable" (in the
    // table, the matrix and today's WinForms app, UpdateService.ChannelName),
    // or its Preview channel is today's Preview channel: the v1.1 Preview on
    // Windows installs beside 1.0.x, so a 1.0.x Preview copy must never be
    // offered it, and it must never be offered a 1.0.x Preview.
    [TestMethod]
    public void WindowsKeepsStableAndGivesThePreviewAChannelOfItsOwn()
    {
        ReleaseMatrixRow windows = ReleaseMatrix.Load().Rows.Single(row => row.Rid == "win-x64");
        Assert.AreEqual("stable", ReleaseChannels.For(OSPlatform.Windows, Architecture.X64, AppUpdateChannel.Stable),
            "The new app on Windows must ask for today's Stable channel, or every installed 1.0.x Stable copy loses its feed.");
        Assert.AreEqual("stable", windows.Stable, $"{ReleaseMatrix.RelativePath}: win-x64's Stable channel is not today's.");

        // Today's WinForms app names its two (it leaves master at the switch,
        // SW1, and this check goes with it).
        string updateService = ReleaseMatrix.ReadRepositoryFile("ManuscriptPipeline/Services/UpdateService.vb");
        Match channelName = WinFormsChannelName().Match(updateService);
        Assert.IsTrue(channelName.Success, "UpdateService.ChannelName no longer reads \"If channel = AppUpdateChannel.Preview Then Return ... End If Return ...\".");
        Assert.IsFalse(WinFormsChannelName().IsMatch(updateService.Replace("Function ChannelName(", "Function OtherName(", StringComparison.Ordinal)),
            "The ChannelName reader matches another function than ChannelName.");
        Assert.AreEqual(windows.Stable, channelName.Groups["stable"].Value, "Today's WinForms app asks for another Stable channel than the matrix's Windows row.");

        string todaysPreview = channelName.Groups["preview"].Value;
        Assert.AreEqual("preview", todaysPreview, "Today's WinForms app no longer asks for \"preview\"; this test compares with it.");
        Assert.AreEqual(windows.Preview, ReleaseChannels.For(OSPlatform.Windows, Architecture.X64, AppUpdateChannel.Preview),
            "The new app on Windows asks for another Preview channel than the matrix's Windows row.");
        Assert.AreNotEqual(todaysPreview, windows.Preview,
            $"{ReleaseMatrix.RelativePath}: the Windows Preview reads 1.0.x's Preview channel, so a 1.0.x Preview copy would be offered a package it cannot take.");
        TestContext.WriteLine($"Windows: Stable \"{windows.Stable}\" (as 1.0.x), Preview \"{windows.Preview}\" (1.0.x: \"{todaysPreview}\").");
    }

    // Fails when the Windows row has no Preview identity of its own, when it
    // shares a package id or title with the release or rehearsal identity
    // (so its Setup would install over 1.0.x or a test build), or when a
    // Linux or macOS row has one (they keep their identity on both tracks).
    [TestMethod]
    public void TheWindowsPreviewInstallsBesideTheRelease()
    {
        ReleaseMatrix matrix = ReleaseMatrix.Load();
        Assert.IsEmpty(PreviewIdentityProblems(matrix), string.Join(" ", PreviewIdentityProblems(matrix)));
        ReleaseIdentity preview = matrix.Rows.Single(row => row.Rid == "win-x64").PreviewIdentity!;
        Assert.AreEqual("JUhalt.PaperRouteTracker.Preview", preview.PackId, "The Windows Preview's package id, and so its %LocalAppData% folder and Apps entry key, is not the one asked for.");
        Assert.AreEqual(ProductInfo.ProductName + " Preview", preview.Title, "The Windows Preview's name in the Start menu and installed apps is not the product's name and \"Preview\".");
        TestContext.WriteLine($"Windows Preview: {preview.PackId}, \"{preview.Title}\"; Stable: {matrix.Release.PackId}, \"{matrix.Release.Title}\".");

        // Teeth: the release id on the Windows Preview, no Preview identity,
        // and one on Linux are each reported.
        ReleaseMatrix Doctor(string rid, ReleaseIdentity? identity) =>
            matrix with { Rows = [.. matrix.Rows.Select(row => row.Rid == rid ? row with { PreviewIdentity = identity } : row)] };
        Assert.IsNotEmpty(PreviewIdentityProblems(Doctor("win-x64", preview with { PackId = matrix.Release.PackId })), "A Windows Preview under the release id is not reported.");
        Assert.IsNotEmpty(PreviewIdentityProblems(Doctor("win-x64", preview with { Title = matrix.Rehearsal.Title })), "A Windows Preview under the rehearsal title is not reported.");
        Assert.IsNotEmpty(PreviewIdentityProblems(Doctor("win-x64", null)), "A Windows row without a Preview identity is not reported.");
        Assert.IsNotEmpty(PreviewIdentityProblems(Doctor("linux-x64", preview)), "A Linux row with a Preview identity is not reported.");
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
    // not ProductInfo.ProductName, or the program not PaperRouteTracker.
    // release.yml names none of them (TheReleaseWorkflowTakesItsRowsFromTheMatrix).
    [TestMethod]
    public void TheReleaseIdentityKeepsTodaysNames()
    {
        ReleaseMatrix matrix = ReleaseMatrix.Load();
        Assert.AreEqual("JUhalt.PaperRouteTracker", matrix.Release.PackId, "The release package id is the one every installed 1.0.x updates under.");
        Assert.AreEqual(ProductInfo.ProductName, matrix.Release.Title, "The release title is the product's name.");
        Assert.AreEqual("PaperRouteTracker", matrix.Program, "The main program keeps today's name, which the Start menu shortcuts of 1.0.x start.");
        Assert.AreEqual("io.github.juhalt.PaperRouteTracker", matrix.Release.BundleId,
            "The macOS bundle id is permanent (the maintainer's answer R6 (a)).");
        Assert.AreEqual("Joshua Uhalt", matrix.PackAuthors, "The publisher every installed 1.0.x and WinGet name.");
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

    // What is wrong with the rows' Preview identities: the Windows row needs
    // one, apart from the release and rehearsal identities (package id and
    // title, case ignored as on Windows); no other row may have one.
    private static List<string> PreviewIdentityProblems(ReleaseMatrix matrix)
    {
        List<string> problems = [];
        foreach (ReleaseMatrixRow row in matrix.Rows)
        {
            if (row.Rid != "win-x64")
            {
                if (row.PreviewIdentity is not null)
                {
                    problems.Add($"{row.Rid} has a Preview identity; only the Windows Preview installs beside 1.0.x.");
                }

                continue;
            }

            if (row.PreviewIdentity is not ReleaseIdentity preview)
            {
                problems.Add("win-x64 has no Preview identity, so the v1.1 Preview's Setup would install over 1.0.x.");
                continue;
            }

            foreach ((string name, ReleaseIdentity other) in new[] { ("release", matrix.Release), ("rehearsal", matrix.Rehearsal) })
            {
                if (string.Equals(preview.PackId, other.PackId, StringComparison.OrdinalIgnoreCase))
                {
                    problems.Add($"win-x64's Preview package id is the {name} identity's, {other.PackId}.");
                }

                if (string.Equals(preview.Title, other.Title, StringComparison.OrdinalIgnoreCase))
                {
                    problems.Add($"win-x64's Preview title is the {name} identity's, \"{other.Title}\".");
                }
            }
        }

        return problems;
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

    [GeneratedRegex(@"Function ChannelName\((?:(?!End Function)[\s\S])*?If channel = AppUpdateChannel\.Preview Then\s*Return ""(?<preview>[^""]*)""\s*End If\s*Return ""(?<stable>[^""]*)""")]
    private static partial Regex WinFormsChannelName();

    [GeneratedRegex(@"^  [A-Za-z0-9_-]+:\s*$")]
    private static partial Regex JobHead();
}
