using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PaperRoute.Desktop.Tests.Release;

// release.yml's step that downloads the previous release of a row's channel,
// the base of its delta package. Its own script, taken from the workflow, runs
// in PowerShell 7 with a stand-in for gh that lists the releases of a case and
// writes, or does not write, the asked package: a channel with no earlier
// package passes and says so, and one that has a package gets it or fails.
// ReleaseJobTests holds the step's place, condition and lines.
[TestClass]
public sealed class PreviousReleaseTests
{
    private const string StepName = "Download the previous release of the row's channel";
    private const string LinuxPreviewTwo = "JUhalt.PaperRouteTracker-1.1.0-preview.2-linux-x64-preview-full.nupkg";
    private const string None = "a full package only";
    private const string NotRead = "the pack does not read";
    private const string NoList = "gh ended well but gave no list of releases";

    private readonly List<string> _roots = [];

    public TestContext TestContext { get; set; } = null!;

    [TestCleanup]
    public void RemoveTestRoots() => _roots.ForEach(PwshDriver.DeleteRoot);

    // Fails when a first release on a channel does not pass, or does not say
    // that it has no delta; when a published package of the channel is not
    // downloaded, or not the newest one below the run's version; when a list
    // or a download that keeps failing, a gh that ends well with no list or no
    // file, or a file that is not GitHub's lets the row go on; when one failure
    // is not tried again; or when a rehearsal-identity pack gets a real
    // package.
    [TestMethod]
    public void AFailedDownloadOfAPublishedBaseFailsTheRow()
    {
        object[] published =
        [
            Page(Release("v1.1.0-preview.9", "linux-x64-preview", "1.1.0-preview.9", draft: true), Release("v1.1.0-preview.1", "linux-x64-preview", "1.1.0-preview.1")),
            Page(Release("v1.1.0-preview.2", "linux-x64-preview", "1.1.0-preview.2"), Release("v1.0.1", "stable", "1.0.1")),
        ];
        Case[] cases =
        [
            new("the channel has two earlier releases", published, Downloads: 1, Seeds: LinuxPreviewTwo, Says: "The base of 1.1.0-rc.1's delta: " + LinuxPreviewTwo + " of v1.1.0-preview.2."),
            new("ten is newer than nine", [Page([.. Enumerable.Range(1, 10).Select(number => Release($"v1.1.0-preview.{number}", "linux-x64-preview", $"1.1.0-preview.{number}"))])], Downloads: 1, Seeds: LinuxPreviewTwo.Replace("preview.2-", "preview.10-", StringComparison.Ordinal), Says: "of v1.1.0-preview.10."),
            new("no release at all", [Page()], Says: None),
            new("the first release on the channel", published, Track: "stable", Version: "1.1.0", Says: "for the channel linux-x64-stable"),
            new("the first Windows release above 1.0.x", published, Rid: "win-x64", Track: "stable", Version: "1.1.0", Says: None),
            new("only another row's packages", published, Rid: "osx-arm64", Says: "for the channel osx-arm64-preview"),
            new("the Windows Preview's own id", [Page(Release("v1.1.0-preview.2", "win-x64-preview", "1.1.0-preview.2", id: "JUhalt.PaperRouteTracker.Preview"))], Rid: "win-x64", Downloads: 1, Seeds: "JUhalt.PaperRouteTracker.Preview-1.1.0-preview.2-win-x64-preview-full.nupkg"),
            new("the rehearsal identity", published, Identity: "rehearsal", Version: "1.1.0-rehearsal.12", Downloads: 1, Says: NotRead),
            new("the download fails once", published, DownloadCodes: [1, 0], Downloads: 2, Seeds: LinuxPreviewTwo, Slept: "15"),
            new("the list fails twice", published, ListCodes: [1, 1, 0], Lists: 3, Downloads: 1, Seeds: LinuxPreviewTwo, Slept: "15 30"),
            new("the download always fails", published, DownloadCodes: [1, 1, 1], Downloads: 3, Slept: "15 30", Fails: "gh release download v1.1.0-preview.2 --repo Synthetic/PaperRoute --pattern " + LinuxPreviewTwo),
            new("the rehearsal's download always fails", published, Identity: "rehearsal", Version: "1.1.0-rehearsal.12", DownloadCodes: [1, 1, 1], Downloads: 3, Slept: "15 30", Fails: "failed three times"),
            new("the list always fails", published, ListCodes: [4, 4, 4], Lists: 3, Slept: "15 30", Fails: "gh api repos/Synthetic/PaperRoute/releases?per_page=100 --paginate --slurp failed three times"),
            new("gh ends well and lists nothing", published, Answer: "", Fails: NoList),
            new("gh ends well and gives no pages", published, Answer: "[]", Fails: NoList),
            new("gh ends well and gives a message", published, Answer: "{\"message\":\"Try again later\"}", Fails: NoList),
            new("gh ends well and writes nothing", published, Writes: "nothing", Downloads: 1, Fails: "gh downloaded no " + LinuxPreviewTwo),
            new("another file than GitHub's", published, Writes: "other bytes", Downloads: 1, Fails: "not GitHub's"),
        ];

        string root = PwshDriver.MakeRoot();
        _roots.Add(root);
        string output = PwshDriver.Run(root, Driver(root, StepScript(ReleaseMatrix.ReadRepositoryFile(".github/workflows/release.yml")), cases));
        TestContext.WriteLine(output);
        Dictionary<string, string> outcomes = PwshDriver.Cases(output);
        foreach (Case item in cases)
        {
            string outcome = outcomes[item.Name];
            string counts = $"lists={item.Lists} downloads={item.Downloads} slept={item.Slept} seeds={item.Seeds} |";
            StringAssert.StartsWith(outcome, (item.Fails is null ? "passed exit=0 " : "threw ") + counts, $"{item.Name}: {outcome}");
            StringAssert.Contains(outcome, item.Fails ?? item.Says, $"{item.Name}: {outcome}");
        }

        CollectionAssert.AreEquivalent(cases.Select(item => item.Name).ToArray(), outcomes.Keys.ToArray());
    }

    private sealed record Case(
        string Name, object[] Pages, string Rid = "linux-x64", string Track = "preview", string Version = "1.1.0-rc.1", string Identity = "release",
        int[]? ListCodes = null, int[]? DownloadCodes = null, string Writes = "the package", string? Answer = null,
        int Lists = 1, int Downloads = 0, string Slept = "", string Seeds = "", string Says = "", string? Fails = null);

    private static object[] Page(params object[] releases) => releases;

    // A release as GitHub lists it: a full package on the channel, whose bytes
    // the stand-in makes from its name, a delta package and the feed.
    private static object Release(string tag, string channel, string version, bool draft = false, string id = "JUhalt.PaperRouteTracker")
    {
        string package = $"{id}-{version}-{channel}-full.nupkg";
        return new
        {
            tag_name = tag,
            draft,
            prerelease = version.Contains('-', StringComparison.Ordinal),
            assets = new object[]
            {
                new { name = $"releases.{channel}.json" },
                new { name = $"{id}-{version}-{channel}-delta.nupkg" },
                new { name = package, digest = "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(package))) },
            },
        };
    }

    // The step's script between the two lines GitHub puts around a pwsh step's.
    private static string StepScript(string workflow)
    {
        WorkflowStep step = WorkflowText.Steps(WorkflowText.Job(workflow, "build")).Find(step => step.Name == StepName)
            ?? throw new AssertFailedException($"release.yml's build job has no step \"{StepName}\".");
        Assert.IsNotEmpty(step.Script, $"\"{StepName}\" has no script.");
        return "$ErrorActionPreference = 'stop'\n" + string.Join('\n', step.Script) + "\nif ((Test-Path -LiteralPath variable:\\LASTEXITCODE)) { exit $LASTEXITCODE }\n";
    }

    private static string Driver(string root, string step, Case[] cases)
    {
        string stepFile = Path.Combine(root, "step.ps1");
        File.WriteAllText(stepFile, step, new UTF8Encoding(false));
        var driver = new StringBuilder($$"""
            $ErrorActionPreference = 'Stop'
            Set-Location -LiteralPath {{PwshDriver.Quote(ReleaseMatrix.RepositoryRoot())}}
            function global:Start-Sleep([int] $Seconds) { $global:slept += $Seconds }
            function global:gh {
                $kind = if ($args[0] -ceq 'api') { 'list' } elseif ("$($args[0]) $($args[1])" -ceq 'release download') { 'download' } else { throw "The step calls gh $args." }
                $global:calls += $kind
                $global:LASTEXITCODE = $global:codes[$kind][@($global:calls -ceq $kind).Count - 1]
                if ($global:LASTEXITCODE -ne 0) { return }
                if ($kind -ceq 'list') { return Get-Content -LiteralPath $global:releases }
                $option = @{}
                for ($i = 3; $i -lt $args.Count - 1; $i += 2) { $option[$args[$i]] = $args[$i + 1] }
                $wanted = "$($args[2]) $($option['--pattern'])"
                $there = @(Get-Content -LiteralPath $global:releases -Raw | ConvertFrom-Json | ForEach-Object { $_ } | ForEach-Object { $_ } | ForEach-Object { foreach ($asset in $_.assets) { "$($_.tag_name) $($asset.name)" } })
                if ($there -cnotcontains $wanted) { throw "No release has '$wanted'." }
                if ($global:writes -ceq 'nothing') { return }
                New-Item -ItemType Directory -Force -Path $option['--dir'] | Out-Null
                $text = if ($global:writes -ceq 'the package') { $option['--pattern'] } else { $global:writes }
                [IO.File]::WriteAllText((Join-Path $option['--dir'] $option['--pattern']), $text)
            }
            function Invoke-Case($Name, $Folder, $Rid, $Track, $Version, $Identity, $ListCodes, $DownloadCodes, $Writes) {
                $global:calls = @(); $global:slept = @(); $global:writes = $Writes
                $global:codes = @{ list = $ListCodes; download = $DownloadCodes }
                $global:releases = Join-Path $Folder 'releases.json'
                $env:RID = $Rid; $env:TRACK = $Track; $env:VERSION = $Version; $env:IDENTITY = $Identity
                $env:GITHUB_REPOSITORY = 'Synthetic/PaperRoute'
                $env:PACKED = Join-Path $Folder 'packed'; $env:PREVIOUS = Join-Path $Folder 'previous'
                $global:LASTEXITCODE = 0
                $said = [Collections.Generic.List[string]]::new()
                try {
                    & {{PwshDriver.Quote(stepFile)}} *>&1 | ForEach-Object { $said.Add("$_") }
                    $end = "passed exit=$LASTEXITCODE"
                } catch { $end = 'threw'; $said.Add($_.Exception.Message) }
                $seeds = @(Get-ChildItem -LiteralPath (Join-Path $env:PACKED 'releases') -File -ErrorAction Ignore | ForEach-Object Name) -join ','
                "CASE $Name | $end lists=$(@($global:calls -ceq 'list').Count) downloads=$(@($global:calls -ceq 'download').Count) slept=$global:slept seeds=$seeds | $(($said -join ' / ') -replace '\r?\n', ' ')"
            }

            """);
        for (int index = 0; index < cases.Length; index++)
        {
            Case item = cases[index];
            string folder = Path.Combine(root, "case" + index);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "releases.json"), item.Answer ?? JsonSerializer.Serialize(item.Pages), new UTF8Encoding(false));
            string[] values = [item.Name, folder, item.Rid, item.Track, item.Version, item.Identity];
            driver.Append("Invoke-Case ").AppendJoin(' ', values.Select(PwshDriver.Quote))
                .Append(" @(").AppendJoin(',', item.ListCodes ?? [0]).Append(") @(").AppendJoin(',', item.DownloadCodes ?? [0]).Append(") ")
                .AppendLine(PwshDriver.Quote(item.Writes));
        }

        return driver.ToString();
    }
}
