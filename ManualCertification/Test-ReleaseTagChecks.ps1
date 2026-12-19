#requires -Version 7.2
<#
.SYNOPSIS
Exercise release.yml's tag check and newer-release check, and the update-window guard, without a real tag.
.EXAMPLE
pwsh -NoProfile -File .\ManualCertification\Test-ReleaseTagChecks.ps1
.NOTES
No network and no GitHub calls. The tag check runs against a throwaway bare
repository, reached through file:// and cloned the way actions/checkout
clones a tag: one commit deep, with no branches. Each case runs the script in
its own pwsh, as release.yml does. Everything stays under the ignored
artifacts/release-tag-tests.
#>
[CmdletBinding()]
param(
    [ValidatePattern('^[A-Za-z0-9][A-Za-z0-9._-]*$')]
    [string] $RunName = ('run-' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$tagScript = Join-Path $repoRoot '.github/scripts/Assert-ReleaseTagBranch.ps1'
$newerScript = Join-Path $repoRoot '.github/scripts/Get-NewerRelease.ps1'
$runRoot = Join-Path $repoRoot "artifacts/release-tag-tests/$RunName"
if (Test-Path -LiteralPath $runRoot) { throw 'Use a fresh run directory.' }
[void][IO.Directory]::CreateDirectory($runRoot)
$results = [Collections.Generic.List[object]]::new()

# The runner's and the developer's git settings stay out of the throwaway
# repositories: no signing, no hooks, a fixed author.
$gitOptions = @('-c', 'user.name=Release tag test', '-c', 'user.email=release-tag-test@example.invalid',
    '-c', 'commit.gpgsign=false', '-c', 'tag.gpgsign=false', '-c', 'core.hooksPath=', '-c', 'init.defaultBranch=master')
# A simple function, so git's own switches (-q, -m) reach git as they are.
function Invoke-Git {
    $directory, $arguments = $args
    $output = @(& git @gitOptions -C $directory @arguments 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) { throw "git $($arguments -join ' ') failed in ${directory}: $($output -join ' ')" }
    return ($output -join "`n")
}
function New-Commit([string] $Directory, [string] $Name) {
    [IO.File]::WriteAllText((Join-Path $Directory 'file.txt'), "$Name`n")
    Invoke-Git $Directory add file.txt | Out-Null
    Invoke-Git $Directory commit -q -m $Name | Out-Null
    return ([string] (Invoke-Git $Directory rev-parse HEAD)).Trim()
}
function ConvertTo-Literal([string] $Text) { "'" + $Text.Replace("'", "''") + "'" }
function Add-Result([string] $Name, [bool] $Passed, [string] $Detail) {
    $results.Add([pscustomobject] @{ Case = $Name; Passed = $Passed; Detail = $Detail })
    Write-Host ('{0}  {1}{2}' -f $(if ($Passed) { 'PASS' } else { 'FAIL' }), $Name, $(if ($Passed) { '' } else { " ($Detail)" }))
}

# The history, with the branches and tags pushed to the bare origin:
#   master:          m1 - m2 - m3
#   release/v1.0.x:         m2 - r1 - r2
#   feature/x:              m2 - f1
#   release/v1.1.x:         m2 - s1   (a line branch the script does not name)
#   tag only:                         r2 - r3   (r3 is on no branch)
#   tag only:        n1                         (a root on no branch)
$work = Join-Path $runRoot 'work'
$origin = Join-Path $runRoot 'origin.git'
[void][IO.Directory]::CreateDirectory($work)
Invoke-Git $runRoot init -q --bare $origin | Out-Null
Invoke-Git $work init -q | Out-Null
$sha = @{}
$sha.m1 = New-Commit $work 'm1'
$sha.m2 = New-Commit $work 'm2'
$sha.m3 = New-Commit $work 'm3'
Invoke-Git $work checkout -q -b release/v1.0.x $sha.m2 | Out-Null
$sha.r1 = New-Commit $work 'r1'
$sha.r2 = New-Commit $work 'r2'
Invoke-Git $work checkout -q -b feature/x $sha.m2 | Out-Null
$sha.f1 = New-Commit $work 'f1'
Invoke-Git $work checkout -q -b release/v1.1.x $sha.m2 | Out-Null
$sha.s1 = New-Commit $work 's1'
Invoke-Git $work checkout -q --detach $sha.r2 | Out-Null
$sha.r3 = New-Commit $work 'r3'
Invoke-Git $work checkout -q --orphan lonely | Out-Null
$sha.n1 = New-Commit $work 'n1'

$tags = [ordered] @{
    'v1.1.0'       = @{ At = 'm3'; Annotated = $true }
    'v1.2.0-rc.1'  = @{ At = 'm3'; Annotated = $false }
    'v1.0.1'       = @{ At = 'm2'; Annotated = $true }
    'v1.0.2'       = @{ At = 'r2'; Annotated = $true }
    'v1.0.2-rc.1'  = @{ At = 'r1'; Annotated = $false }
    'v1.0.3'       = @{ At = 'f1'; Annotated = $true }
    'v1.1.1'       = @{ At = 'r2'; Annotated = $true }
    'v1.1.2'       = @{ At = 's1'; Annotated = $true }
    'v1.0.4'       = @{ At = 'n1'; Annotated = $false }
    'v1.0.5'       = @{ At = 'r3'; Annotated = $true }
    'v1.2.0'       = @{ At = 'f1'; Annotated = $false }
    'v2.0.0'       = @{ At = 'r2'; Annotated = $false }
    'v1.0'         = @{ At = 'm3'; Annotated = $false }
}
foreach ($tag in $tags.Keys) {
    $target = $sha[$tags[$tag].At]
    if ($tags[$tag].Annotated) { Invoke-Git $work tag -a -m "Tag $tag" $tag $target | Out-Null }
    else { Invoke-Git $work tag $tag $target | Out-Null }
}
Invoke-Git $work push -q $origin master release/v1.0.x release/v1.1.x feature/x --tags | Out-Null
$originUrl = ([Uri] $origin).AbsoluteUri

# One case: a fresh clone of the tag, one commit deep, as actions/checkout
# makes it; then the script, in its own pwsh, from the clone.
function Test-Tag([string] $Tag, [string] $ExpectBranch, [string] $ExpectRefusal, [switch] $PassTagObject, [string] $Remote = 'origin') {
    $name = "tag check: $Tag" + $(if ($PassTagObject) { ' (tag object as the commit)' } else { '' }) + $(if ($Remote -ne 'origin') { " (remote '$Remote')" } else { '' })
    try {
        $clone = Join-Path $runRoot ('clone-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
        [void][IO.Directory]::CreateDirectory($clone)
        Invoke-Git $clone init -q | Out-Null
        Invoke-Git $clone remote add origin $originUrl | Out-Null
        Invoke-Git $clone fetch -q --no-tags --depth=1 origin "+refs/tags/${Tag}:refs/tags/$Tag" | Out-Null
        Invoke-Git $clone checkout -q "refs/tags/$Tag" | Out-Null
        if ((Invoke-Git $clone rev-parse --is-shallow-repository).Trim() -cne 'true' -or
            (Invoke-Git $clone for-each-ref refs/heads refs/remotes).Length -ne 0) { throw 'The clone is not shallow and branch-less.' }
        $commit = if ($PassTagObject) { (Invoke-Git $clone rev-parse "refs/tags/$Tag").Trim() }
            else { (Invoke-Git $clone rev-parse 'HEAD').Trim() }
        # pwsh's error view wraps a thrown message to a console width that
        # differs between machines, so the child prints a refusal itself, on
        # one line. It ends as release.yml's pwsh steps do, with the last
        # exit code.
        $command = "try { & $(ConvertTo-Literal $tagScript) -Tag $(ConvertTo-Literal $Tag) -Commit $(ConvertTo-Literal $commit) -Remote $(ConvertTo-Literal $Remote); exit `$LASTEXITCODE } " +
            "catch { 'REFUSED: ' + `$_.Exception.Message; exit 1 }"
        $output = @(& pwsh -NoProfile -NonInteractive -WorkingDirectory $clone -Command $command 2>&1 | ForEach-Object { "$_" })
        $exit = $LASTEXITCODE
        $text = $output -join ' | '
        if ($ExpectBranch) {
            Add-Result $name ($exit -eq 0 -and $output.Count -gt 0 -and $output[-1] -ceq $ExpectBranch) "exit $exit; $text"
        } else {
            $refusals = @($output | Where-Object { $_.StartsWith('REFUSED: ', [StringComparison]::Ordinal) })
            Add-Result $name ($exit -eq 1 -and $refusals.Count -eq 1 -and $refusals[0].Contains($ExpectRefusal, [StringComparison]::Ordinal)) "exit $exit; $text"
        }
    } catch {
        Add-Result $name $false $_.Exception.Message
    }
}

Test-Tag 'v1.1.0' -ExpectBranch 'master'
Test-Tag 'v1.1.0' -ExpectBranch 'master' -PassTagObject
Test-Tag 'v1.2.0-rc.1' -ExpectBranch 'master'
Test-Tag 'v1.0.1' -ExpectBranch 'master'
Test-Tag 'v1.0.2' -ExpectBranch 'release/v1.0.x'
Test-Tag 'v1.0.2' -ExpectBranch 'release/v1.0.x' -PassTagObject
Test-Tag 'v1.0.2-rc.1' -ExpectBranch 'release/v1.0.x'
Test-Tag 'v1.0.3' -ExpectRefusal 'which is not on master or release/v1.0.x.'
Test-Tag 'v1.1.1' -ExpectRefusal 'which is not on master.'
Test-Tag 'v1.1.2' -ExpectRefusal 'which is not on master.'
Test-Tag 'v1.0.4' -ExpectRefusal 'which is not on master or release/v1.0.x.'
Test-Tag 'v1.0.5' -ExpectRefusal 'which is not on master or release/v1.0.x.'
Test-Tag 'v1.2.0' -ExpectRefusal 'which is not on master.'
Test-Tag 'v2.0.0' -ExpectRefusal 'which is not on master.'
Test-Tag 'v1.0' -ExpectRefusal 'is not a supported PaperRoute version tag'
Test-Tag 'v1.0.2' -ExpectRefusal 'Cannot list branch master' -Remote 'nosuchremote'

# The newer-release check, on release lists as the releases API returns them.
$published = @(
    [pscustomobject] @{ tag_name = 'v1.0.0'; draft = $false; prerelease = $false }
    [pscustomobject] @{ tag_name = 'v1.0.1'; draft = $false; prerelease = $false }
    [pscustomobject] @{ tag_name = 'v1.0.2-rc.1'; draft = $false; prerelease = $true }
    [pscustomobject] @{ tag_name = 'v1.1.0-rc.1'; draft = $false; prerelease = $true }
    [pscustomobject] @{ tag_name = 'v1.1.0'; draft = $false; prerelease = $false }
    [pscustomobject] @{ tag_name = 'v1.2.0'; draft = $true; prerelease = $false }
)
$newerCases = @(
    @{ Version = '1.0.2'; Releases = $published[0..1]; Expect = @() }
    @{ Version = '1.0.2'; Releases = $published; Expect = @('v1.1.0') }
    @{ Version = '1.0.3-rc.1'; Releases = $published; Expect = @('v1.1.0-rc.1') }
    @{ Version = '1.1.1'; Releases = $published; Expect = @() }
    @{ Version = '1.1.0-rc.2'; Releases = $published; Expect = @() }
    @{ Version = '1.2.0'; Releases = $published; Expect = @() }
    @{ Version = '0.9.3'; Releases = $published; Expect = @('v1.0.0', 'v1.0.1', 'v1.1.0') }
    @{ Version = '1.0.2'; Releases = @(); Expect = @() }
)
foreach ($case in $newerCases) {
    $name = "newer releases: $($case.Version) among $(@($case.Releases).Count)"
    try {
        $actual = @(& $newerScript -Version $case.Version -Release $case.Releases)
        Add-Result $name ((@($actual) -join ',') -ceq (@($case.Expect) -join ',')) "got '$($actual -join ',')', expected '$($case.Expect -join ',')'"
    } catch {
        Add-Result $name $false $_.Exception.Message
    }
}

# The update-window guard, on release pages in GitHub's order. The recorded
# page is the first page GitHub listed without a token on November 29, 2026
# (repos/JUhalt/PaperRoute-Tracker/releases?per_page=10), with only what the
# guard reads: the tag, the two flags and the feed files among the assets.
function New-Release([string] $Tag, [string[]] $Feeds, [switch] $Draft) {
    [pscustomobject] @{ tag_name = $Tag; draft = [bool] $Draft; prerelease = $Tag.Contains('-')
        assets = @($Feeds | ForEach-Object { [pscustomobject] @{ name = "releases.$_.json" } }) }
}
$recordedPage = @(
    New-Release 'v1.0.1' 'stable'
    New-Release 'v1.0.1-rc.1' 'preview'
    New-Release 'v1.0.0' 'stable'
    New-Release 'v1.0.0-rc.4' 'preview'
    New-Release 'v1.0.0-rc.3' 'preview'
    New-Release 'v1.0.0-rc.1' 'preview'
    New-Release 'v0.9.2' 'stable'
    New-Release 'v0.9.1' 'stable'
    New-Release 'v0.9.0' 'stable'
    New-Release 'v0.9.0-rc.1' 'preview'
)
# Master's Previews: the Windows Preview has its own channel from RW2A on.
$previewFeeds = @('win-x64-preview', 'linux-x64-preview', 'osx-arm64-preview', 'osx-x64-preview')
$stableFeeds = @('stable', 'linux-x64-stable', 'osx-arm64-stable', 'osx-x64-stable')
# Previews from master, newest first, published after the given page.
function Get-Previews([string] $Line, [int] $Count, [int] $DraftAt = 0) {
    for ($n = $Count; $n -ge 1; $n--) { New-Release "v$Line-preview.$n" $previewFeeds -Draft:($n -eq $DraftAt) }
}
function Get-Refusal([string[]] $Channel) {
    ($Channel | ForEach-Object { "Publishing this tag would leave $_'s newest Stable release outside the ten releases an installed copy reads; installed Stable copies would then be offered nothing. Publish a Stable release first." }) -join ' '
}
$windowScript = Join-Path $repoRoot '.github/scripts/Test-UpdateWindow.ps1'
$oneLeftOut = @(New-Release 'v1.0.3' 'stable') + @(Get-Previews '1.2.0' 8) + @(New-Release 'v1.1.0' 'stable', 'linux-x64-stable') + $recordedPage
$patchedOut = @(New-Release 'v1.0.3' 'stable') + @(Get-Previews '1.2.0' 8) + @(New-Release 'v1.1.0' $stableFeeds) + $recordedPage
$windowCases = @(
    @{ Name = 'the recorded page, a Preview tag'; Version = '1.1.0-preview.1'; Releases = $recordedPage
       Lines = @('stable: newest Stable release v1.0.1 at place 1 of the page; 9 more', 'linux-x64-stable: no published Stable release yet; nothing to guard.') }
    @{ Name = 'newest Stable at place nine'; Version = '1.1.0-preview.9'; Releases = @(Get-Previews '1.1.0' 8) + $recordedPage
       Lines = @('stable: newest Stable release v1.0.1 at place 9 of the page; 1 more') }
    @{ Name = 'newest Stable at place ten'; Version = '1.1.0-preview.10'; Releases = @(Get-Previews '1.1.0' 9) + $recordedPage; Refused = @('stable') }
    @{ Name = 'a draft among the releases is not on the page'; Version = '1.1.0-preview.10'; Releases = @(Get-Previews '1.1.0' 9 -DraftAt 5) + $recordedPage
       Lines = @('stable: newest Stable release v1.0.1 at place 9 of the page; 1 more') }
    @{ Name = 'newest Stable already off the page'; Version = '1.1.0-preview.11'; Releases = @(Get-Previews '1.1.0' 10) + $recordedPage; Refused = @('stable') }
    @{ Name = 'a Stable tag from master carries every feed'; Version = '1.1.0'; Releases = @(Get-Previews '1.1.0' 10) + $recordedPage
       Lines = @('stable: the new release v1.1.0 carries this feed', 'osx-x64-stable: the new release v1.1.0 carries this feed') }
    # v1.0.3, first in the list, is not stable's newest: v1.1.0 is, at place ten.
    @{ Name = 'one channel pushed out while another stays'; Version = '1.2.0-preview.9'; Releases = $oneLeftOut; Refused = @('stable', 'linux-x64-stable') }
    # 1.0.4 is below v1.1.0, so it does not become stable's newest either.
    @{ Name = 'a Windows-only patch pushes the other rows out'; Version = '1.0.4'; Rid = @('win-x64'); Releases = $patchedOut
       Refused = $stableFeeds }
    @{ Name = 'the first page alone, a channel missing from it'; Version = '1.1.0-preview.11'; Releases = @(Get-Previews '1.1.0' 10); Complete = $false
       Error = "The releases given may be the first page only, and a channel's newest Stable release is its highest version, which may be on a later page. Give every release (gh api --paginate) with -Complete, or use -Repository." }
    @{ Name = 'every release, a channel with no Stable yet'; Version = '1.1.0-preview.11'; Releases = @(Get-Previews '1.1.0' 10)
       Lines = @('stable: no published Stable release yet; nothing to guard.') }
    # WG1's open point, settled by RW2A: a channel's newest Stable release is
    # the highest version carrying its feed (Velopack offers the highest), not
    # the first in GitHub's list.
    @{ Name = 'a 1.0.x patch after v1.1.0 leaves v1.1.0 the newest'; Version = '1.0.4'; Rid = @('win-x64'); Releases = @(Get-Previews '1.2.0' 3) + @(New-Release 'v1.1.0' $stableFeeds) + $recordedPage
       Lines = @('stable: newest Stable release v1.1.0 at place 4 of the page; 6 more', 'linux-x64-stable: newest Stable release v1.1.0 at place 4 of the page; 6 more') }
    @{ Name = 'the highest version at place ten, a later patch at place one'; Version = '1.2.0-preview.9'; Releases = @(New-Release 'v1.0.4' 'stable') + @(Get-Previews '1.2.0' 8) + @(New-Release 'v1.1.0' $stableFeeds) + $recordedPage
       Refused = $stableFeeds }
    @{ Name = 'the highest version off the page, a later patch on it'; Version = '1.2.0-preview.10'; Releases = @(New-Release 'v1.0.4' 'stable') + @(Get-Previews '1.2.0' 9) + @(New-Release 'v1.1.0' $stableFeeds) + $recordedPage
       Refused = $stableFeeds }
    @{ Name = 'a Stable tag above every published one becomes the newest'; Version = '1.1.1'; Releases = @(Get-Previews '1.2.0' 9) + @(New-Release 'v1.1.0' $stableFeeds) + $recordedPage
       Lines = @('stable: the new release v1.1.1 carries this feed', 'osx-x64-stable: the new release v1.1.1 carries this feed') }
)
foreach ($case in $windowCases) {
    $name = "update window: $($case.Name)"
    # The older releases carry no Linux or Mac feed, so each list here is
    # complete for the channels it lacks; one case leaves -Complete out.
    $arguments = @{ Version = $case.Version; Release = $case.Releases; Complete = (-not $case.ContainsKey('Complete') -or $case.Complete) }
    if ($case.ContainsKey('Rid')) { $arguments.Rid = $case.Rid }
    try {
        $lines = @(& $windowScript @arguments)
        $missing = @($case.Lines | Where-Object { $line = $_; -not @($lines | Where-Object { ([string] $_).StartsWith($line, [StringComparison]::Ordinal) }) })
        Add-Result $name (-not $case.ContainsKey('Refused') -and -not $case.ContainsKey('Error') -and $missing.Count -eq 0) "lines: $($lines -join ' | ')"
    } catch {
        $expected = if ($case.ContainsKey('Error')) { $case.Error } elseif ($case.ContainsKey('Refused')) { Get-Refusal $case.Refused } else { '(no refusal)' }
        Add-Result $name ($_.Exception.Message -ceq $expected) "got '$($_.Exception.Message)', expected '$expected'"
    }
}

# release.yml's metadata step on this repository's own projects, as a pushed
# tag runs it: a tag of the version PaperRoute.Desktop.csproj states passes
# every version check made before anything is built (the four projects state
# the tag's version and its A.B.C.0, its notes and documents exist, one
# Velopack), and a tag of another version is refused. The step's own lines are
# run, read from release.yml, in a pwsh of their own from the repository.
function Get-StepScript([string] $Workflow, [string] $Step) {
    $lines = [IO.File]::ReadAllLines($Workflow)
    $at = [Array]::IndexOf($lines, "      - name: $Step")
    if ($at -lt 0) { throw "release.yml has no step '$Step'." }
    $run = -1
    for ($i = $at + 1; $i -lt $lines.Count -and -not $lines[$i].StartsWith('      - ', [StringComparison]::Ordinal); $i++) {
        if ($lines[$i] -ceq '        run: |') { $run = $i; break }
    }
    if ($run -lt 0) { throw "The step '$Step' has no 'run: |' block." }
    $body = [Collections.Generic.List[string]]::new()
    for ($i = $run + 1; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($line.Trim().Length -gt 0 -and -not $line.StartsWith('          ', [StringComparison]::Ordinal)) { break }
        $body.Add($(if ($line.Length -ge 10) { $line.Substring(10) } else { '' }))
    }
    return ($body -join "`n")
}
$metadataScript = Join-Path $runRoot 'metadata-step.ps1'
[IO.File]::WriteAllText($metadataScript, (Get-StepScript (Join-Path $repoRoot '.github/workflows/release.yml') 'Resolve release metadata'))
$desktopProject = [xml]::new()
$desktopProject.XmlResolver = $null
$desktopProject.Load((Join-Path $repoRoot 'PaperRoute.Desktop/PaperRoute.Desktop.csproj'))
$statedVersion = @($desktopProject.SelectNodes('/Project/PropertyGroup/Version[not(@Condition)]') | ForEach-Object { $_.InnerText })
function Test-MetadataStep([string] $Tag, [string[]] $ExpectOutputs, [string] $ExpectRefusal) {
    $name = "metadata step: tag $Tag on this repository's projects"
    $saved = @{}
    try {
        $outputFile = Join-Path $runRoot ('metadata-' + [Guid]::NewGuid().ToString('N').Substring(0, 8) + '.txt')
        [IO.File]::WriteAllText($outputFile, '')
        $environment = @{ GITHUB_EVENT_NAME = 'push'; GITHUB_REF_NAME = $Tag; GITHUB_WORKSPACE = $repoRoot; GITHUB_OUTPUT = $outputFile }
        foreach ($key in $environment.Keys) { $saved[$key] = [Environment]::GetEnvironmentVariable($key); [Environment]::SetEnvironmentVariable($key, $environment[$key]) }
        $command = "`$ErrorActionPreference = 'Stop'; try { & $(ConvertTo-Literal $metadataScript); exit 0 } catch { 'REFUSED: ' + `$_.Exception.Message; exit 1 }"
        $output = @(& pwsh -NoProfile -NonInteractive -WorkingDirectory $repoRoot -Command $command 2>&1 | ForEach-Object { "$_" })
        $exit = $LASTEXITCODE
        $written = @([IO.File]::ReadAllLines($outputFile))
        if ($ExpectRefusal) {
            $refusals = @($output | Where-Object { $_.StartsWith('REFUSED: ', [StringComparison]::Ordinal) })
            Add-Result $name ($exit -eq 1 -and $refusals.Count -eq 1 -and $refusals[0].Contains($ExpectRefusal, [StringComparison]::Ordinal) -and $written.Count -eq 0) "exit $exit; $($output -join ' | ')"
        } else {
            $missing = @($ExpectOutputs | Where-Object { $written -cnotcontains $_ })
            Add-Result $name ($exit -eq 0 -and $missing.Count -eq 0) "exit $exit; missing $($missing -join ', '); $($output -join ' | ')"
        }
    } catch {
        Add-Result $name $false $_.Exception.Message
    } finally {
        foreach ($key in $saved.Keys) { [Environment]::SetEnvironmentVariable($key, $saved[$key]) }
    }
}
if ($statedVersion.Count -ne 1) {
    Add-Result 'metadata step: PaperRoute.Desktop.csproj states one version' $false "it states '$($statedVersion -join ', ')'"
} else {
    $stated = $statedVersion[0]
    Write-Host "PaperRoute.Desktop.csproj states $stated."
    Test-MetadataStep "v$stated" -ExpectOutputs @("version=$stated", "tag=v$stated", "track=$(if ($stated.Contains('-')) { 'preview' } else { 'stable' })",
        "numeric_version=$(($stated -split '-', 2)[0]).0", "notes_path=docs/releases/$stated.md", 'mode=release', 'identity=release')
    Test-MetadataStep 'v1.0.1-rc.1' -ExpectRefusal "PaperRoute.Desktop/PaperRoute.Desktop.csproj must state the Version '1.0.1-rc.1' of the tag; it states '$stated'."
}

$failed = @($results | Where-Object { -not $_.Passed })
$summary = "Release tag checks: $($results.Count - $failed.Count) passed, $($failed.Count) failed, of $($results.Count)."
$results | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath (Join-Path $runRoot 'report.json') -Encoding utf8NoBOM
Write-Host $summary
if ($env:GITHUB_STEP_SUMMARY) { $summary >> $env:GITHUB_STEP_SUMMARY }
if ($failed.Count -gt 0) { throw $summary }

# The cases run git, whose last answer may be 1 ("not an ancestor", an expected
# outcome). A GitHub Actions step ends with whatever $LASTEXITCODE holds, so
# without this line a run that passed every case failed its step.
exit 0
