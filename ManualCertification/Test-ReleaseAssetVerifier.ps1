#requires -Version 7.2
<#
.SYNOPSIS
Exercise release upload verification with synthetic files and a strictly local gh mock.
.EXAMPLE
pwsh -NoProfile -File .\ManualCertification\Test-ReleaseAssetVerifier.ps1
.NOTES
No network, GitHub writes, installer launches, or application builds are performed.
Each case copies the current verifier into an isolated synthetic repository.
Reports and synthetic data remain under ignored artifacts/release-verifier-tests.
The cases named 'rows-...' (build 22 / VF1) check one draft with every row of
packaging/release-matrix.json, from row records as Pack-PaperRoute.ps1 writes
them; they copy ReleaseRules.psm1 beside the verifier. The first line names the
PowerShell that ran the cases and the last line counts them; a run of fewer
cases than this file defines fails, as a failed case does.
#>
[CmdletBinding()]
param(
    [ValidatePattern('^[A-Za-z0-9][A-Za-z0-9._-]*$')]
    [string] $RunName = ('run-' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$sourceScript = Join-Path $repoRoot '.github/scripts/Verify-ReleaseAssets.ps1'
$testRoot = Join-Path $repoRoot 'artifacts/release-verifier-tests'
$runRoot = Join-Path $testRoot $RunName
$ancestor = $runRoot
while (-not [string]::IsNullOrEmpty($ancestor)) {
    if (Test-Path -LiteralPath $ancestor) {
        $item = Get-Item -LiteralPath $ancestor -Force
        if (-not $item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Synthetic test output cannot traverse a file or reparse point.'
        }
    }
    $ancestor = [IO.Path]::GetDirectoryName($ancestor)
}
if (Test-Path -LiteralPath $runRoot) { throw 'Use a fresh synthetic run directory.' }
[void][IO.Directory]::CreateDirectory($runRoot)
$utf8 = [Text.UTF8Encoding]::new($false)
$results = [Collections.Generic.List[object]]::new()
Write-Host ('Release asset verifier self-test: PowerShell {0} ({1}) on {2}' -f $PSVersionTable.PSVersion, $PSVersionTable.PSEdition,
    [Runtime.InteropServices.RuntimeInformation]::OSDescription)
# The number of Run-Case calls below: 25 for today's Windows row, 2 that show
# that a call without -Matrix is today's, 54 for every row (VF1), 13 for the
# release job (RW2B), and 2 for SHA256SUMS.txt's line ends.
$definedCases = 96

function Write-Bytes([string] $Path, [byte[]] $Bytes) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Path))
    [IO.File]::WriteAllBytes($Path, $Bytes)
}
function Text-Bytes([string] $Text) { return ,$utf8.GetBytes($Text) }
function Byte-Hash([byte[]] $Bytes) {
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($Bytes)).ToLowerInvariant()
}
# The self-contained publish the workflow verifies before packaging; only
# its runtimeconfig.json is read, for the bundled runtime version (#144).
function Write-RuntimeConfig([string] $Root, [string] $Version) {
    Write-Bytes (Join-Path $Root 'publish/win-x64/PaperRouteTracker.runtimeconfig.json') (Text-Bytes (ConvertTo-Json -Depth 6 -InputObject @{
        runtimeOptions = @{ tfm = 'net10.0'; includedFrameworks = @(
            @{ name = 'Microsoft.NETCore.App'; version = $Version }, @{ name = 'Microsoft.WindowsDesktop.App'; version = $Version }) }
    }))
}
# The runtime pack the publish restores into the NuGet global packages
# folder, which NUGET_PACKAGES points at for the verifier: the source commit
# its versions.txt names and its own third-party notices, with CRLF line ends
# and a trailing blank line as in the real pack (#269).
$runtimeCommit = '0123456789abcdef0123456789abcdef01234567'
$runtimeNotices = @('Synthetic .NET runtime third-party notices.', '',
    'License notice for a synthetic component', '----------------------------------------', '', 'Synthetic license text.')
function Write-RuntimePack([string] $Root, [string] $Version, [string[]] $Notices = $runtimeNotices) {
    $pack = Join-Path $Root "nuget-packages/microsoft.netcore.app.runtime.win-x64/$Version"
    Write-Bytes (Join-Path $pack 'Microsoft.NETCore.App.versions.txt') (Text-Bytes "$runtimeCommit`r`n$Version`r`n")
    Write-Bytes (Join-Path $pack 'THIRD-PARTY-NOTICES.TXT') (Text-Bytes ((@($Notices) + '' + '') -join "`r`n"))
}
# The notices name the bundled runtime in their entry and in the heading of
# the runtime's reproduced notices, the entry names the pack's source commit,
# and the pack's notices follow the heading, with CRLF line ends as in a
# Windows checkout; Stage refuses notices for another runtime (#269).
function Write-Notices([string] $Root, [string] $Entry, [string] $Heading, [string] $Commit = $runtimeCommit) {
    Write-Bytes (Join-Path $Root 'THIRD-PARTY-NOTICES.txt') (Text-Bytes ((@(
        'Synthetic THIRD-PARTY-NOTICES.txt', '',
        ".NET runtime $Entry, bundled as the packs", 'Microsoft.NETCore.App.Runtime.win-x64 and',
        'Microsoft.WindowsDesktop.App.Runtime.win-x64 (source', 'https://github.com/dotnet/dotnet, commit', "$Commit)", '',
        'Reproduced from THIRD-PARTY-NOTICES.TXT in the package', "Microsoft.NETCore.App.Runtime.win-x64 $Heading.", ''
    ) + $runtimeNotices + '') -join "`r`n"))
}
function New-Case([string] $Name) {
    $root = Join-Path $runRoot $Name
    $script = Join-Path $root '.github/scripts/Verify-ReleaseAssets.ps1'
    Write-Bytes $script ([IO.File]::ReadAllBytes($sourceScript))
    foreach ($document in @('docs/releases/0.4.0.md','docs/USER_GUIDE.md','UPGRADE_NOTES.md','LICENSE.txt','NOTICE.md')) {
        Write-Bytes (Join-Path $root $document) (Text-Bytes "Synthetic $document`nContent for fixture $Name.`n")
    }
    Write-Notices $root '10.0.12' '10.0.12'
    Write-RuntimeConfig $root '10.0.12'
    Write-RuntimePack $root '10.0.12'
    $local = Join-Path $root 'Releases'
    $remote = [ordered]@{}
    $build = [Collections.Generic.List[object]]::new()
    $entries = [Collections.Generic.List[object]]::new()
    foreach ($item in @(
        @('JUhalt.PaperRouteTracker-0.4.0-stable-full.nupkg', 'Full'),
        @('JUhalt.PaperRouteTracker-0.4.0-stable-delta.nupkg', 'Delta'),
        @('JUhalt.PaperRouteTracker-stable-Setup.exe', 'Installer'))) {
        $name = $item[0]; $bytes = Text-Bytes "Synthetic binary $name; never execute.`n"
        Write-Bytes (Join-Path $local $name) $bytes
        $remote[$name] = $bytes
        $build.Add([ordered]@{ RelativeFileName = $name; Type = $item[1] })
        if ($name.EndsWith('.nupkg')) {
            $entries.Add([ordered]@{
                PackageId = 'JUhalt.PaperRouteTracker'; Version = '0.4.0'; Type = $item[1]
                FileName = $name; SHA1 = 'synthetic-same-sha1'; SHA256 = (Byte-Hash $bytes).ToUpperInvariant()
                Size = $bytes.Length; NotesMarkdown = '# Synthetic notes'; NotesHTML = '<h1>Synthetic notes</h1>'
            })
        }
    }
    $seedName = 'JUhalt.PaperRouteTracker-0.3.0-stable-full.nupkg'
    $seedBytes = Text-Bytes 'Prior package seed, not uploaded.'
    Write-Bytes (Join-Path $local $seedName) $seedBytes
    $seed = [ordered]@{ PackageId = 'JUhalt.PaperRouteTracker'; Version = '0.3.0'; Type = 'Full'; FileName = $seedName; SHA256 = (Byte-Hash $seedBytes); Size = $seedBytes.Length }
    Write-Bytes (Join-Path $local 'assets.stable.json') (Text-Bytes (ConvertTo-Json -InputObject $build.ToArray() -Depth 6))
    Write-Bytes (Join-Path $local 'releases.stable.json') (Text-Bytes (ConvertTo-Json -InputObject @{ Assets = @($entries.ToArray()) + @($seed) } -Depth 6))
    # Actual uploaded bytes intentionally differ in formatting, ordering, and seed set.
    $remote['releases.stable.json'] = Text-Bytes (ConvertTo-Json -InputObject @{ Assets = @($entries[1], $entries[0]) } -Depth 6 -Compress)
    return [ordered]@{
        Name = $Name; Root = $root; Script = $script; Local = $local; Remote = $remote
        Stage = (Join-Path $root 'ReleaseAssets'); Evidence = (Join-Path $root 'ReleaseVerification')
        Release = [ordered]@{ databaseId = 404; isDraft = $true; isPrerelease = $false; tagName = 'v0.4.0'; name = 'PaperRoute Tracker v0.4.0'; body = [IO.File]::ReadAllText((Join-Path $root 'docs/releases/0.4.0.md')) }
        Calls = [Collections.Generic.List[string]]::new(); ApiCalls = 0; RaceOnApiCall = 0; OmitDigest = $false
    }
}

function gh {
    $arguments = @($args)
    # Resolve the fixture through the calling test scope; the verifier itself
    # executes in another script scope, so a script-qualified lookup is wrong.
    $mock = $ReleaseVerifierMock
    $global:LASTEXITCODE = 0
    $mock.Calls.Add($arguments -join ' ')
    if ($arguments[0] -ceq 'release' -and $arguments[1] -ceq 'view') {
        return ConvertTo-Json -InputObject $mock.Release -Depth 6 -Compress
    }
    if ($arguments[0] -ceq 'api' -and $arguments[1] -ceq 'repos/Synthetic/PaperRoute/releases/404/assets?per_page=100') {
        $mock.ApiCalls++
        $assets = [Collections.Generic.List[object]]::new()
        $id = 500
        foreach ($name in @($mock.Remote.Keys | Sort-Object)) {
            $id++
            $asset = [ordered]@{ id = $id; name = $name; size = $mock.Remote[$name].Length; state = 'uploaded'; updated_at = '2026-09-12T00:00:00Z' }
            if (-not $mock.OmitDigest) { $asset['digest'] = 'sha256:' + (Byte-Hash $mock.Remote[$name]) }
            if ($mock.RaceOnApiCall -gt 0 -and $mock.ApiCalls -eq $mock.RaceOnApiCall) { $asset.updated_at = '2026-09-12T01:00:00Z' }
            $assets.Add($asset)
        }
        $pages = [Collections.Generic.List[object]]::new()
        $pages.Add(@($assets.ToArray() | Select-Object -First 3))
        $pages.Add(@($assets.ToArray() | Select-Object -Skip 3))
        return ConvertTo-Json -InputObject $pages.ToArray() -Depth 8 -Compress
    }
    if ($arguments[0] -ceq 'release' -and $arguments[1] -ceq 'download') {
        $directoryIndex = [Array]::IndexOf($arguments, '--dir')
        if ($directoryIndex -lt 0) { throw 'Mock download requires --dir.' }
        $directory = [IO.Path]::GetFullPath($arguments[$directoryIndex + 1])
        if (-not $directory.StartsWith($mock.Evidence + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Mock download escaped case evidence.' }
        foreach ($name in $mock.Remote.Keys) { Write-Bytes (Join-Path $directory $name) $mock.Remote[$name] }
        return
    }
    throw "Mock rejected unsupported gh command; no real CLI fallback: $($arguments -join ' ')"
}

function Invoke-Verifier([object] $Case, [string] $Mode) {
    $script:ReleaseVerifierMock = $Case
    $parameters = @{
        Mode = $Mode; Repository = 'Synthetic/PaperRoute'; Version = '0.4.0'; Channel = 'stable'
        ReleaseDirectory = $Case.Local; StageDirectory = $Case.Stage; EvidenceDirectory = $Case.Evidence
    }
    if ($Mode -ceq 'Verify') { $parameters.ExpectedReleaseId = 404 }
    # Keep the real workflow output file untouched when this runner itself runs
    # in CI, and read the case's runtime pack, not the real packages folder.
    $priorOutput = $env:GITHUB_OUTPUT
    $priorPackages = $env:NUGET_PACKAGES
    $env:GITHUB_OUTPUT = Join-Path $Case.Root 'github-output.txt'
    $env:NUGET_PACKAGES = Join-Path $Case.Root 'nuget-packages'
    try {
        & $Case.Script @parameters *> (Join-Path $Case.Root "$Mode-output.log")
    } finally {
        $env:GITHUB_OUTPUT = $priorOutput
        $env:NUGET_PACKAGES = $priorPackages
    }
}
function Publish-LocalStageToMock([object] $Case) {
    $Case.Remote.Clear()
    foreach ($file in Get-ChildItem -LiteralPath $Case.Stage -File) { $Case.Remote[$file.Name] = [IO.File]::ReadAllBytes($file.FullName) }
}
function Set-FeedField([object] $Case, [string] $Field, [object] $Value, [switch] $AlsoLocal) {
    $feed = $utf8.GetString($Case.Remote['releases.stable.json']) | ConvertFrom-Json
    ($feed.Assets | Where-Object Type -CEQ 'Full').$Field = $Value
    $Case.Remote['releases.stable.json'] = Text-Bytes (ConvertTo-Json -InputObject $feed -Depth 8 -Compress)
    if ($AlsoLocal) {
        $localPath = Join-Path $Case.Local 'releases.stable.json'
        $localFeed = Get-Content -LiteralPath $localPath -Raw | ConvertFrom-Json
        ($localFeed.Assets | Where-Object { $_.Version -ceq '0.4.0' -and $_.Type -ceq 'Full' }).$Field = $Value
        Write-Bytes $localPath (Text-Bytes (ConvertTo-Json -InputObject $localFeed -Depth 8))
    }
}
function Run-Case([string] $Name, [scriptblock] $Action, [string] $ExpectedError = '', [hashtable] $Rows = @{}) {
    # A case named 'rows-...' is a draft of every row, made with the options
    # in -Rows; every other case is today's one Windows row.
    $case = if ($Name.StartsWith('rows-', [StringComparison]::Ordinal)) { New-RowsCase $Name @Rows } else { New-Case $Name }
    $started = [DateTime]::UtcNow
    try {
        & $Action $case
        if ($ExpectedError) { throw "TEST_EXPECTED_REJECTION: $ExpectedError" }
        $result = 'Passed'; $detail = 'Accepted expected valid input.'
    } catch {
        $message = $_.Exception.Message
        if ($ExpectedError -and $message -notlike 'TEST_EXPECTED_REJECTION:*' -and $message -like $ExpectedError) {
            $result = 'Passed'; $detail = "Rejected expected invalid input: $message"
        } else { $result = 'Failed'; $detail = $message }
    }
    $results.Add([ordered]@{ Name = $Name; Result = $result; Detail = $detail; Calls = @($case.Calls.ToArray()); Seconds = ([DateTime]::UtcNow - $started).TotalSeconds })
    Write-Host "$result $Name : $detail"
}

Run-Case 'valid-filtered-formatted-feed-stage-and-verify' {
    param($c)
    Invoke-Verifier $c Stage
    if ([IO.File]::ReadAllText((Join-Path $c.Stage 'releases.stable.json')) -cne $utf8.GetString($c.Remote['releases.stable.json'])) { throw 'Stage did not preserve uploaded feed bytes.' }
    if (Test-Path -LiteralPath (Join-Path $c.Stage 'assets.stable.json')) { throw 'Internal build manifest was staged.' }
    if (Test-Path -LiteralPath (Join-Path $c.Stage 'JUhalt.PaperRouteTracker-0.3.0-stable-full.nupkg')) { throw 'Prior package seed was staged.' }
    if ((Get-Content -LiteralPath (Join-Path $c.Root 'github-output.txt')) -cne 'release_id=404') { throw 'Stage did not return the verified draft ID.' }
    $evidence = Get-Content -LiteralPath (Join-Path $c.Evidence 'Stage-verification.json') -Raw | ConvertFrom-Json
    if ($null -eq $evidence.PSObject.Properties['RuntimeVersion'] -or $evidence.RuntimeVersion -cne '10.0.12') { throw 'Stage did not record the bundled runtime version.' }
    Publish-LocalStageToMock $c
    Invoke-Verifier $c Verify
}
Run-Case 'missing-published-runtimeconfig' {
    param($c)
    [IO.File]::Delete((Join-Path $c.Root 'publish/win-x64/PaperRouteTracker.runtimeconfig.json'))
    Invoke-Verifier $c Stage
} '*runtimeconfig.json*'
Run-Case 'valid-verify-without-publish-folder' {
    param($c)
    Invoke-Verifier $c Stage
    Publish-LocalStageToMock $c
    # Verify checks only the draft and the staged assets, so a rerun by hand
    # from a fresh checkout needs no publish folder.
    [IO.Directory]::Delete((Join-Path $c.Root 'publish'), $true)
    Invoke-Verifier $c Verify
}
Run-Case 'valid-no-server-digest-still-compares-bytes' {
    param($c)
    $c.OmitDigest = $true
    Invoke-Verifier $c Stage
    Publish-LocalStageToMock $c
    Invoke-Verifier $c Verify
}
Run-Case 'wrong-uploaded-package-bytes' {
    param($c)
    $name = 'JUhalt.PaperRouteTracker-0.4.0-stable-full.nupkg'
    $c.Remote[$name][0] = [byte]([int]$c.Remote[$name][0] -bxor 1)
    Invoke-Verifier $c Stage
} '*differs from the local build*'
Run-Case 'wrong-local-and-remote-package-hash' {
    param($c)
    Set-FeedField $c SHA256 ('0' * 64) -AlsoLocal
    Invoke-Verifier $c Stage
} '*Invalid local package metadata*'
Run-Case 'wrong-remote-feed-version' {
    param($c)
    Set-FeedField $c Version '0.9.0'
    Invoke-Verifier $c Stage
} "*Uploaded feed field 'Version' differs*"
Run-Case 'wrong-local-and-remote-package-size' {
    param($c)
    Set-FeedField $c Size 123456 -AlsoLocal
    Invoke-Verifier $c Stage
} '*Invalid local package metadata*'
Run-Case 'wrong-full-package-classified-delta' {
    param($c)
    Set-FeedField $c Type 'Delta' -AlsoLocal
    Invoke-Verifier $c Stage
} '*Invalid local package metadata*'
Run-Case 'wrong-build-manifest-package-type' {
    param($c)
    $manifestPath = Join-Path $c.Local 'assets.stable.json'
    $manifest = @(Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json)
    ($manifest | Where-Object RelativeFileName -CEQ 'JUhalt.PaperRouteTracker-0.4.0-stable-full.nupkg').Type = 'Delta'
    Write-Bytes $manifestPath (Text-Bytes (ConvertTo-Json -InputObject $manifest -Depth 6))
    Invoke-Verifier $c Stage
} '*Invalid local package metadata*'
Run-Case 'unexpected-prior-seed-uploaded' {
    param($c)
    $name = 'JUhalt.PaperRouteTracker-0.3.0-stable-full.nupkg'
    $c.Remote[$name] = [IO.File]::ReadAllBytes((Join-Path $c.Local $name))
    Invoke-Verifier $c Stage
} '*Release asset set differs*'
Run-Case 'missing-final-document' {
    param($c)
    Invoke-Verifier $c Stage
    Publish-LocalStageToMock $c
    $c.Remote.Remove('NOTICE.md')
    Invoke-Verifier $c Verify
} '*Release asset set differs*'
Run-Case 'missing-source-document' {
    param($c)
    # Move this synthetic file within its own fresh case; no real documentation touched.
    [IO.File]::Move((Join-Path $c.Root 'NOTICE.md'), (Join-Path $c.Root 'NOTICE-fixture-hidden.md'))
    Invoke-Verifier $c Stage
} '*NOTICE.md*does not exist*'
Run-Case 'missing-source-third-party-notices' {
    param($c)
    [IO.File]::Move((Join-Path $c.Root 'THIRD-PARTY-NOTICES.txt'), (Join-Path $c.Root 'THIRD-PARTY-NOTICES-fixture-hidden.txt'))
    Invoke-Verifier $c Stage
} '*THIRD-PARTY-NOTICES.txt*does not exist*'
Run-Case 'notices-name-another-runtime' {
    param($c)
    # v0.9.2's release: the publish bundled 10.0.14 and the notices named
    # 10.0.12 (#269). Stage refuses it before the draft can be published.
    Write-RuntimeConfig $c.Root '10.0.14'
    Invoke-Verifier $c Stage
} "*names .NET runtime 10.0.12 in its '.NET runtime <version>, bundled as the packs' entry, but the publish bundles 10.0.14*"
Run-Case 'notices-heading-names-another-runtime' {
    param($c)
    # The entry was moved to the bundled runtime; the reproduced notices were not.
    Write-Notices $c.Root '10.0.12' '10.0.11'
    Invoke-Verifier $c Stage
} "*names .NET runtime 10.0.11 in the reproduced runtime notices' * heading, but the publish bundles 10.0.12*"
Run-Case 'notices-without-runtime-heading' {
    param($c)
    $path = Join-Path $c.Root 'THIRD-PARTY-NOTICES.txt'
    Write-Bytes $path (Text-Bytes ([IO.File]::ReadAllText($path).Replace('Reproduced from', 'Copied from')))
    Invoke-Verifier $c Stage
} "*must name the bundled .NET runtime exactly once in the reproduced runtime notices' * heading; found 0.*"
Run-Case 'notices-name-another-runtime-commit' {
    param($c)
    # Both versions were moved to the bundled runtime; the entry's source
    # commit was not.
    Write-Notices $c.Root '10.0.12' '10.0.12' -Commit ('f' * 40)
    Invoke-Verifier $c Stage
} "*names source commit $('f' * 40) in its '.NET runtime <version>, bundled as the packs' entry, but the runtime pack Microsoft.NETCore.App.Runtime.win-x64 10.0.12 was built from $runtimeCommit*"
Run-Case 'notices-reproduce-stale-runtime-notices' {
    param($c)
    # The bundled runtime's pack lists a component the reproduced notices
    # do not, so its license would not ship.
    Write-RuntimePack $c.Root '10.0.12' ($runtimeNotices + @('', 'License notice for a new synthetic component', '---', '', 'New license text.'))
    Invoke-Verifier $c Stage
} "*runtime notices reproduced in THIRD-PARTY-NOTICES.txt differ from THIRD-PARTY-NOTICES.TXT in the runtime pack Microsoft.NETCore.App.Runtime.win-x64 10.0.12*"
Run-Case 'missing-runtime-pack' {
    param($c)
    [IO.Directory]::Delete((Join-Path $c.Root 'nuget-packages'), $true)
    Invoke-Verifier $c Stage
} "*runtime pack Microsoft.NETCore.App.Runtime.win-x64 10.0.12 has no 'Microsoft.NETCore.App.versions.txt'*"
Run-Case 'unexpected-portable-zip-built' {
    param($c)
    # The portable build is skipped from v0.9.2 (#149); a build that still
    # produces one is refused rather than published.
    $name = 'JUhalt.PaperRouteTracker-stable-Portable.zip'
    $bytes = Text-Bytes "Synthetic binary $name; never execute.`n"
    Write-Bytes (Join-Path $c.Local $name) $bytes
    $c.Remote[$name] = $bytes
    $manifestPath = Join-Path $c.Local 'assets.stable.json'
    $manifest = @(Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json) + @([pscustomobject]@{ RelativeFileName = $name; Type = 'Portable' })
    Write-Bytes $manifestPath (Text-Bytes (ConvertTo-Json -InputObject $manifest -Depth 6))
    Invoke-Verifier $c Stage
} '*Portable.zip*'
Run-Case 'final-uploaded-bytes-changed' {
    param($c)
    Invoke-Verifier $c Stage
    Publish-LocalStageToMock $c
    $c.Remote['JUhalt.PaperRouteTracker-stable-Setup.exe'][0] = 88
    Invoke-Verifier $c Verify
} '*Final uploaded asset*differs from the verified local asset*'
Run-Case 'final-checksum-inventory-incomplete' {
    param($c)
    Invoke-Verifier $c Stage
    $checksum = Join-Path $c.Stage 'SHA256SUMS.txt'
    $lines = @(Get-Content -LiteralPath $checksum | Select-Object -Skip 1)
    Write-Bytes $checksum (Text-Bytes ($lines -join "`n"))
    Publish-LocalStageToMock $c
    Invoke-Verifier $c Verify
} '*SHA256SUMS.txt does not cover exactly*'
Run-Case 'draft-published-before-verify' {
    param($c)
    Invoke-Verifier $c Stage
    Publish-LocalStageToMock $c
    $c.Release.isDraft = $false
    Invoke-Verifier $c Verify
} '*Release identity/channel changed*'
Run-Case 'asset-metadata-changed-during-stage' {
    param($c)
    $c.RaceOnApiCall = 2
    Invoke-Verifier $c Stage
} '*draft changed during verification*'

# ------------------------------------------------ a call without -Matrix is today's

# release.yml calls the verifier with -Mode, -Repository, -Version and -Channel
# (and -ExpectedReleaseId for Verify), and no -Matrix: that call checks today's
# one Windows row, needs no ReleaseRules.psm1 beside the verifier, and writes
# today's evidence and today's last line.
Run-Case 'windows-call-without-matrix-is-todays-check' {
    param($c)
    if (Test-Path -LiteralPath (Join-Path $c.Root '.github/scripts/ReleaseRules.psm1')) { throw 'The case holds the release rules, so it cannot show that the call does without them.' }
    Invoke-Verifier $c Stage
    Publish-LocalStageToMock $c
    Invoke-Verifier $c Verify
    foreach ($mode in 'Stage', 'Verify') {
        $evidence = Get-Content -LiteralPath (Join-Path $c.Evidence "$mode-verification.json") -Raw | ConvertFrom-Json
        $keys = @($evidence.PSObject.Properties.Name) -join ', '
        if ($keys -cne 'Tag, ReleaseId, Draft, RuntimeVersion, VerifiedAtUtc, Assets') { throw "$mode wrote the evidence keys $keys, not today's." }
        $last = @(Get-Content -LiteralPath (Join-Path $c.Root "$mode-output.log"))[-1]
        if ($last -cne "$mode verification passed for draft v0.4.0 (404).") { throw "$mode ended with '$last', not today's line." }
    }
}
Run-Case 'windows-call-refuses-a-matrix-beside-its-version' {
    param($c)
    & $c.Script -Mode Stage -Repository 'Synthetic/PaperRoute' -Version '0.4.0' -Channel 'stable' -Matrix (Join-Path $repoRoot 'packaging/release-matrix.json')
} '*Parameter set cannot be resolved*'

# ------------------------------------------------ every row (build 22 / VF1)

# One draft with every row of the real matrix. Each row's files are named by a
# row record as Pack-PaperRoute.ps1 writes it (row-<rid>.json: its fields,
# files with name, bytes and sha256, passed). The names are written out here
# as Velopack 1.2.161 names them, not taken from ReleaseRules.psm1, so that
# the verifier's use of the rules is checked against names made apart from
# them. Each record hashes its pack's own feed, which is written beside the
# record in releases/, as the packing script writes it; the uploaded feed
# holds the same entries in other bytes, as Velopack writes the feed again on
# upload.
$matrixPath = Join-Path $repoRoot 'packaging/release-matrix.json'
$matrixJson = Get-Content -LiteralPath $matrixPath -Raw | ConvertFrom-Json
# Every row attaches the new app's install page as INSTALLING.md, not the
# Windows Forms USER_GUIDE.md (RW2B).
$rowDocuments = @('RELEASE_NOTES.md', 'INSTALLING.md', 'UPGRADE_NOTES.md', 'LICENSE.txt', 'NOTICE.md', 'THIRD-PARTY-NOTICES.txt')

function New-RowsCase([string] $Name, [string] $Identity = 'release', [string] $RecordIdentity = '', [string] $Version = '1.1.0-preview.2',
    [string] $Tag = '', [string] $PackMode = 'release', [string[]] $FirstOnChannel = @()) {
    if (-not $Tag) { $Tag = "v$Version" }
    if (-not $RecordIdentity) { $RecordIdentity = $Identity }
    $root = Join-Path $runRoot $Name
    foreach ($file in 'Verify-ReleaseAssets.ps1', 'ReleaseRules.psm1') {
        Write-Bytes (Join-Path $root ".github/scripts/$file") ([IO.File]::ReadAllBytes((Join-Path $repoRoot ".github/scripts/$file")))
    }
    # A rehearsal's notes are packaging/rehearsal-notes.md (release design 2.6).
    $notes = if ($Tag.StartsWith('rehearsal-', [StringComparison]::Ordinal)) { 'packaging/rehearsal-notes.md' } else { "docs/releases/$Version.md" }
    foreach ($document in @($notes, 'docs/guide-v11/installing.md', 'UPGRADE_NOTES.md', 'LICENSE.txt', 'NOTICE.md', 'THIRD-PARTY-NOTICES.txt')) {
        Write-Bytes (Join-Path $root $document) (Text-Bytes "Synthetic $document`nContent for fixture $Name.`n")
    }
    $track = if ($Version.Contains('-')) { 'preview' } else { 'stable' }
    $remote = [ordered]@{}
    $records = [ordered]@{}
    $packFeeds = [ordered]@{}
    foreach ($row in $matrixJson.rows) {
        $rid = [string] $row.rid
        $channel = [string] $row.$track
        # A row's previewIdentity replaces the release identity on the Preview
        # track (the Windows Preview, which installs beside 1.0.x).
        $id = $matrixJson.identities.$RecordIdentity
        if ($RecordIdentity -ceq 'release' -and $track -ceq 'preview' -and $row.PSObject.Properties['previewIdentity']) { $id = $row.previewIdentity }
        $download = switch -Wildcard ($rid) {
            'win-*' { "$($id.packId)-$channel-Setup.exe" }
            'linux-*' { "$($id.packId)-$channel.AppImage" }
            default { "$($id.packId)-$channel-Portable.zip" }
        }
        $names = @($download, "$($id.packId)-$Version-$channel-full.nupkg")
        if ($rid -cnotin $FirstOnChannel) { $names += "$($id.packId)-$Version-$channel-delta.nupkg" }
        $files = [Collections.Generic.List[object]]::new()
        $entries = [Collections.Generic.List[object]]::new()
        foreach ($fileName in $names) {
            $bytes = Text-Bytes "Synthetic binary $fileName; never execute.`n"
            $remote[$fileName] = $bytes
            $files.Add([ordered]@{ name = $fileName; bytes = $bytes.Length; sha256 = (Byte-Hash $bytes) })
            if ($fileName.EndsWith('.nupkg')) {
                $entries.Add([ordered]@{
                    PackageId = $id.packId; Version = $Version; Type = $(if ($fileName.EndsWith('-full.nupkg')) { 'Full' } else { 'Delta' })
                    FileName = $fileName; SHA1 = 'synthetic-sha1'; SHA256 = (Byte-Hash $bytes).ToUpperInvariant()
                    Size = $bytes.Length; NotesMarkdown = '# Synthetic notes'; NotesHTML = '<h1>Synthetic notes</h1>'
                })
            }
        }
        $feed = "releases.$channel.json"
        $packFeed = Text-Bytes (ConvertTo-Json -InputObject @{ Assets = @($entries.ToArray()) } -Depth 6)
        $files.Add([ordered]@{ name = $feed; bytes = $packFeed.Length; sha256 = (Byte-Hash $packFeed) })
        $packFeeds[$rid] = [ordered]@{ Name = $feed; Bytes = $packFeed }
        $uploadedEntries = $entries.ToArray()
        [Array]::Reverse($uploadedEntries)
        $remote[$feed] = Text-Bytes (ConvertTo-Json -InputObject @{ Assets = @($uploadedEntries) } -Depth 6 -Compress)
        $records[$rid] = [ordered]@{
            row = $rid; system = $(switch -Wildcard ($rid) { 'win-*' { 'Windows' } 'linux-*' { 'Linux' } default { 'macOS' } })
            mode = $PackMode; identity = $RecordIdentity; packId = $id.packId; title = $id.title
            channel = $channel; version = $Version; numericVersion = "$($Version -replace '-.*$', '').0"
            velopack = $matrixJson.velopack; program = $matrixJson.program; host = 'Synthetic host'
            bundledRuntime = 'Microsoft.NETCore.App 10.0.16'; minimumSystemVersion = $null
            files = $files.ToArray(); checks = [ordered]@{ 'row record' = 'passed in 0.1 s: synthetic' }
            signing = [ordered]@{}; packedStart = [ordered]@{}; failedStep = $null; passed = $true
        }
    }
    return [ordered]@{
        Name = $Name; Root = $root; Script = (Join-Path $root '.github/scripts/Verify-ReleaseAssets.ps1'); Remote = $remote
        Records = $records; PackFeeds = $packFeeds; RecordDirectory = (Join-Path $root 'rows'); Identity = $Identity; Tag = $Tag; ReleaseName = "PaperRoute Tracker $Tag"
        Stage = (Join-Path $root 'ReleaseAssets'); Evidence = (Join-Path $root 'ReleaseVerification')
        Release = [ordered]@{ databaseId = 404; isDraft = $true; isPrerelease = ($track -ceq 'preview'); tagName = $Tag; name = "PaperRoute Tracker $Tag"; body = [IO.File]::ReadAllText((Join-Path $root $notes)) }
        Calls = [Collections.Generic.List[string]]::new(); ApiCalls = 0; RaceOnApiCall = 0; OmitDigest = $false
    }
}
# Writes the case's records as row-<rid>.json files and runs the verifier on
# them as the release workflow will: -Matrix, -RowRecords, -Identity, -Tag and
# -ReleaseName.
function Invoke-RowsVerifier([object] $Case, [string] $Mode) {
    $script:ReleaseVerifierMock = $Case
    if (Test-Path -LiteralPath $Case.RecordDirectory) { [IO.Directory]::Delete($Case.RecordDirectory, $true) }
    $paths = @(foreach ($rid in $Case.Records.Keys) {
        # One folder for each row, as each build job's: the record and releases/.
        $path = Join-Path $Case.RecordDirectory $rid "row-$rid.json"
        if ($Case.PackFeeds.Contains($rid)) { Write-Bytes (Join-Path $Case.RecordDirectory $rid 'releases' $Case.PackFeeds[$rid].Name) $Case.PackFeeds[$rid].Bytes }
        Write-Bytes $path (Text-Bytes (ConvertTo-Json -InputObject $Case.Records[$rid] -Depth 8))
        $path
    })
    $parameters = @{
        Mode = $Mode; Repository = 'Synthetic/PaperRoute'; Matrix = $matrixPath; RowRecords = $paths
        Identity = $Case.Identity; Tag = $Case.Tag; ReleaseName = $Case.ReleaseName
        StageDirectory = $Case.Stage; EvidenceDirectory = $Case.Evidence
    }
    if ($Mode -ceq 'Verify') { $parameters.ExpectedReleaseId = 404 }
    $priorOutput = $env:GITHUB_OUTPUT
    $env:GITHUB_OUTPUT = Join-Path $Case.Root 'github-output.txt'
    try {
        & $Case.Script @parameters *> (Join-Path $Case.Root "$Mode-output.log")
    } finally {
        $env:GITHUB_OUTPUT = $priorOutput
    }
}
# A file a row packed and uploaded beside its others, or one taken away.
function Add-RowFile([object] $Case, [string] $Rid, [string] $Name) {
    $bytes = Text-Bytes "Synthetic binary $Name; never execute.`n"
    $Case.Remote[$Name] = $bytes
    $Case.Records[$Rid].files = @($Case.Records[$Rid].files) + @([ordered]@{ name = $Name; bytes = $bytes.Length; sha256 = (Byte-Hash $bytes) })
}
function Remove-RowFile([object] $Case, [string] $Rid, [string] $Pattern) {
    foreach ($file in @($Case.Records[$Rid].files | Where-Object { $_.name -clike $Pattern })) { $Case.Remote.Remove($file.name) }
    $Case.Records[$Rid].files = @($Case.Records[$Rid].files | Where-Object { $_.name -cnotlike $Pattern })
}
# An uploaded feed, changed by -Change (which gets the feed's object).
function Edit-UploadedFeed([object] $Case, [string] $Feed, [scriptblock] $Change) {
    $data = $utf8.GetString($Case.Remote[$Feed]) | ConvertFrom-Json
    & $Change $data
    $Case.Remote[$Feed] = Text-Bytes (ConvertTo-Json -InputObject $data -Depth 8 -Compress)
}
# Stage passes; then -Change gets the lines of the staged SHA256SUMS.txt and
# returns new ones, the staged files become the draft, and Verify runs.
function Invoke-VerifyWithChecksums([object] $Case, [scriptblock] $Change) {
    Invoke-RowsVerifier $Case Stage
    $checksum = Join-Path $Case.Stage 'SHA256SUMS.txt'
    $lines = @(& $Change @(Get-Content -LiteralPath $checksum))
    Write-Bytes $checksum (Text-Bytes (($lines -join "`n") + "`n"))
    Publish-LocalStageToMock $Case
    Invoke-RowsVerifier $Case Verify
}
# Stage and Verify pass, and the draft holds exactly every row's files, the
# documents and one SHA256SUMS.txt with a line for each other file.
function Assert-RowsDraftPasses([object] $Case) {
    Invoke-RowsVerifier $Case Stage
    $staged = @(Get-ChildItem -LiteralPath $Case.Stage -File | ForEach-Object Name | Sort-Object)
    $wanted = @(@($Case.Remote.Keys) + $rowDocuments + 'SHA256SUMS.txt' | Sort-Object)
    if (($staged -join ', ') -cne ($wanted -join ', ')) { throw "Stage staged $($staged -join ', '); the draft must hold $($wanted -join ', ')." }
    $sums = @(Get-Content -LiteralPath (Join-Path $Case.Stage 'SHA256SUMS.txt'))
    if ($sums.Count -ne $staged.Count - 1) { throw "SHA256SUMS.txt has $($sums.Count) lines for $($staged.Count - 1) files." }
    foreach ($rid in $Case.Records.Keys) {
        $feed = "releases.$($Case.Records[$rid].channel).json"
        if ([IO.File]::ReadAllText((Join-Path $Case.Stage $feed)) -cne $utf8.GetString($Case.Remote[$feed])) { throw "Stage did not keep the uploaded bytes of $feed." }
    }
    if ((Get-Content -LiteralPath (Join-Path $Case.Root 'github-output.txt')) -cne 'release_id=404') { throw 'Stage did not return the verified draft ID.' }
    $evidence = Get-Content -LiteralPath (Join-Path $Case.Evidence 'Stage-verification.json') -Raw | ConvertFrom-Json
    if (@($evidence.Rows).Count -ne @($matrixJson.rows).Count -or $evidence.RuntimeVersion -cne '10.0.16' -or $evidence.Identity -cne $Case.Identity) {
        throw 'Stage did not record every row, the runtime and the identity.'
    }
    # Each row's own package id (RW2B): on the Preview track the Windows row's
    # previewIdentity, not the identity's id.
    foreach ($row in @($evidence.Rows)) {
        if ($row.PackId -cne $Case.Records[$row.Rid].packId) { throw "Stage recorded the package id '$($row.PackId)' for row '$($row.Rid)', not its own '$($Case.Records[$row.Rid].packId)'." }
    }
    Publish-LocalStageToMock $Case
    Invoke-RowsVerifier $Case Verify
    Write-Host "  $($Case.Name): $($staged.Count) assets over $(@($evidence.Rows).Count) rows"
}

Run-Case 'rows-every-row-stage-and-verify' {
    param($c)
    Assert-RowsDraftPasses $c
} '' @{}
Run-Case 'rows-first-release-on-new-channels-without-delta' {
    param($c)
    Assert-RowsDraftPasses $c
} '' @{ FirstOnChannel = @('linux-x64', 'osx-arm64', 'osx-x64') }
Run-Case 'rows-stable-release-keeps-todays-windows-names' {
    param($c)
    if (-not $c.Remote.Contains('JUhalt.PaperRouteTracker-stable-Setup.exe')) { throw 'The Stable fixture lacks today''s Setup name.' }
    Assert-RowsDraftPasses $c
} '' @{ Version = '1.1.0' }
Run-Case 'rows-rehearsal-identity-stage-and-verify' {
    param($c)
    # The fixture writes packaging/rehearsal-notes.md and no
    # docs/releases/<version>.md, as the repository holds them (RW2B).
    Assert-RowsDraftPasses $c
} '' @{ Identity = 'rehearsal'; Version = '1.1.0-rehearsal.12'; Tag = 'rehearsal-12'; PackMode = 'rehearsal' }
Run-Case 'rows-linux-row-without-appimage' {
    param($c)
    Remove-RowFile $c 'linux-x64' '*.AppImage'
    Invoke-RowsVerifier $c Stage
} "*Rule 'one download': Row 'linux-x64' has 0 files like '*.AppImage'*"
Run-Case 'rows-linux-row-with-two-appimages' {
    param($c)
    Add-RowFile $c 'linux-x64' 'JUhalt.PaperRouteTracker-linux-x64-preview-copy.AppImage'
    Invoke-RowsVerifier $c Stage
} "*Rule 'one download': Row 'linux-x64' has 2 files like '*.AppImage'*"
Run-Case 'rows-intel-mac-row-without-zip' {
    param($c)
    Remove-RowFile $c 'osx-x64' '*-Portable.zip'
    Invoke-RowsVerifier $c Stage
} "*Rule 'one download': Row 'osx-x64' has 0 files like '*-Portable.zip'*"
Run-Case 'rows-mac-row-with-setup-pkg' {
    param($c)
    Add-RowFile $c 'osx-arm64' 'JUhalt.PaperRouteTracker-osx-arm64-preview-Setup.pkg'
    Invoke-RowsVerifier $c Stage
} "*Rule 'forbidden name': Row 'osx-arm64' holds 'JUhalt.PaperRouteTracker-osx-arm64-preview-Setup.pkg', which the row forbids ('*Setup.pkg')*"
Run-Case 'rows-windows-row-with-portable-zip' {
    param($c)
    Add-RowFile $c 'win-x64' 'JUhalt.PaperRouteTracker.Preview-win-x64-preview-Portable.zip'
    Invoke-RowsVerifier $c Stage
} "*Rule 'forbidden name': Row 'win-x64' holds 'JUhalt.PaperRouteTracker.Preview-win-x64-preview-Portable.zip', which the row forbids ('*Portable.zip')*"
Run-Case 'rows-row-names-createdump' {
    param($c)
    # The runtime's crash dumper, which vpk leaves out of every package: a
    # record that names it among its assets is refused.
    Add-RowFile $c 'linux-x64' 'createdump'
    Invoke-RowsVerifier $c Stage
} "*Rule 'expected assets': Row 'linux-x64' names 'createdump', which is not one of the row's assets*"
Run-Case 'rows-row-feed-for-another-channel' {
    param($c)
    foreach ($file in $c.Records['linux-x64'].files) { if ($file.name -ceq 'releases.linux-x64-preview.json') { $file.name = 'releases.linux-x64-stable.json' } }
    $c.Remote['releases.linux-x64-stable.json'] = $c.Remote['releases.linux-x64-preview.json']
    $c.Remote.Remove('releases.linux-x64-preview.json')
    Invoke-RowsVerifier $c Stage
} "*Rule 'feed': Row 'linux-x64' has the feeds (releases.linux-x64-stable.json); its one feed is 'releases.linux-x64-preview.json'*"
Run-Case 'rows-draft-holds-feed-of-channel-not-in-run' {
    param($c)
    $c.Remote['releases.linux-arm64-preview.json'] = $c.Remote['releases.linux-x64-preview.json']
    Invoke-RowsVerifier $c Stage
} "*The draft holds the feed 'releases.linux-arm64-preview.json' of a channel that is not in this run*"
Run-Case 'rows-row-lists-its-feed-twice' {
    param($c)
    $feed = @($c.Records['linux-x64'].files | Where-Object { $_.name -clike 'releases.*' })[0]
    $c.Records['linux-x64'].files = @($c.Records['linux-x64'].files) + @([ordered]@{ name = $feed.name; bytes = $feed.bytes; sha256 = $feed.sha256 })
    Invoke-RowsVerifier $c Stage
} "*Rule 'unique names': Row 'linux-x64' lists 'releases.linux-x64-preview.json' twice*"
Run-Case 'rows-run-without-the-intel-mac-row' {
    param($c)
    Remove-RowFile $c 'osx-x64' '*'
    $c.Records.Remove('osx-x64')
    Invoke-RowsVerifier $c Stage
} "*Rule 'every row': The run has no record for the row 'osx-x64'*"
Run-Case 'rows-rows-bundle-different-runtimes' {
    param($c)
    $c.Records['osx-x64'].bundledRuntime = 'Microsoft.NETCore.App 10.0.14'
    Invoke-RowsVerifier $c Stage
} "*Rule 'one runtime': Row 'osx-x64' bundles .NET runtime 10.0.14, row 'win-x64' 10.0.16*"
Run-Case 'rows-record-of-a-failed-pack' {
    param($c)
    $c.Records['linux-x64'].passed = $false
    $c.Records['linux-x64'].failedStep = 'packed checks'
    Invoke-RowsVerifier $c Stage
} "*Rule 'passed pack': The record of row 'linux-x64' does not say that its pack passed (failed step: 'packed checks')*"
Run-Case 'rows-one-row-uploaded-bytes-differ' {
    param($c)
    $name = 'JUhalt.PaperRouteTracker-linux-x64-preview.AppImage'
    $c.Remote[$name][0] = [byte]([int]$c.Remote[$name][0] -bxor 1)
    Invoke-RowsVerifier $c Stage
} "*The uploaded 'JUhalt.PaperRouteTracker-linux-x64-preview.AppImage' differs from the file row 'linux-x64' packed*"
Run-Case 'rows-uploaded-feed-gives-another-sha256' {
    param($c)
    $name = 'releases.osx-arm64-preview.json'
    $feed = $utf8.GetString($c.Remote[$name]) | ConvertFrom-Json
    ($feed.Assets | Where-Object Type -CEQ 'Full').SHA256 = ('0' * 64)
    $c.Remote[$name] = Text-Bytes (ConvertTo-Json -InputObject $feed -Depth 8 -Compress)
    Invoke-RowsVerifier $c Stage
} "*The uploaded feed 'releases.osx-arm64-preview.json' gives 'JUhalt.PaperRouteTracker-1.1.0-preview.2-osx-arm64-preview-full.nupkg' the SHA256 '$('0' * 64)'*"
Run-Case 'rows-uploaded-feed-omits-the-delta' {
    param($c)
    Edit-UploadedFeed $c 'releases.linux-x64-preview.json' { param($feed) $feed.Assets = @($feed.Assets | Where-Object Type -CNE 'Delta') }
    Invoke-RowsVerifier $c Stage
} "*The uploaded feed 'releases.linux-x64-preview.json' lists (JUhalt.PaperRouteTracker-1.1.0-preview.2-linux-x64-preview-full.nupkg), not row 'linux-x64''s packages (JUhalt.PaperRouteTracker-1.1.0-preview.2-linux-x64-preview-delta.nupkg, JUhalt.PaperRouteTracker-1.1.0-preview.2-linux-x64-preview-full.nupkg)*"
Run-Case 'rows-uploaded-feed-names-another-package-id' {
    param($c)
    Edit-UploadedFeed $c 'releases.win-x64-preview.json' { param($feed) ($feed.Assets | Where-Object Type -CEQ 'Full').PackageId = 'JUhalt.PaperRouteTracker.Rehearsal' }
    Invoke-RowsVerifier $c Stage
} "*The uploaded feed 'releases.win-x64-preview.json' gives 'JUhalt.PaperRouteTracker.Preview-1.1.0-preview.2-win-x64-preview-full.nupkg' the PackageId 'JUhalt.PaperRouteTracker.Rehearsal', not 'JUhalt.PaperRouteTracker.Preview'*"
Run-Case 'rows-uploaded-feed-gives-another-version' {
    param($c)
    Edit-UploadedFeed $c 'releases.osx-x64-preview.json' { param($feed) ($feed.Assets | Where-Object Type -CEQ 'Delta').Version = '1.1.0-preview.1' }
    Invoke-RowsVerifier $c Stage
} "*The uploaded feed 'releases.osx-x64-preview.json' gives 'JUhalt.PaperRouteTracker-1.1.0-preview.2-osx-x64-preview-delta.nupkg' the Version '1.1.0-preview.1', not '1.1.0-preview.2'*"
Run-Case 'rows-uploaded-feed-gives-another-size' {
    param($c)
    Edit-UploadedFeed $c 'releases.linux-x64-preview.json' { param($feed) ($feed.Assets | Where-Object Type -CEQ 'Full').Size = 1 }
    Invoke-RowsVerifier $c Stage
} "*The uploaded feed 'releases.linux-x64-preview.json' gives 'JUhalt.PaperRouteTracker-1.1.0-preview.2-linux-x64-preview-full.nupkg' the Size '1', not '*'*"
Run-Case 'rows-uploaded-feed-gives-other-notes' {
    param($c)
    Edit-UploadedFeed $c 'releases.linux-x64-preview.json' { param($feed) ($feed.Assets | Where-Object Type -CEQ 'Full').NotesMarkdown = '# Other notes' }
    Invoke-RowsVerifier $c Stage
} "*The uploaded feed 'releases.linux-x64-preview.json' gives 'JUhalt.PaperRouteTracker-1.1.0-preview.2-linux-x64-preview-full.nupkg' another NotesMarkdown than row 'linux-x64''s own feed*"
Run-Case 'rows-own-feed-differs-from-its-record' {
    param($c)
    $c.PackFeeds['osx-x64'].Bytes[0] = [byte]([int]$c.PackFeeds['osx-x64'].Bytes[0] -bxor 1)
    Invoke-RowsVerifier $c Stage
} "*The feed beside row 'osx-x64''s record, '*releases.osx-x64-preview.json', differs from the one its record gives*"
Run-Case 'rows-own-feed-not-beside-its-record' {
    param($c)
    $c.PackFeeds.Remove('win-x64')
    Invoke-RowsVerifier $c Stage
} "*Row 'win-x64''s own feed is not beside its record, at '*releases.win-x64-preview.json'*"
Run-Case 'rows-stray-file-in-draft' {
    param($c)
    $c.Remote['notes.txt'] = Text-Bytes 'A file no row packed.'
    Invoke-RowsVerifier $c Stage
} "*The draft holds 'notes.txt', which no row of this run names*"
Run-Case 'rows-stray-file-in-final-draft' {
    param($c)
    Invoke-RowsVerifier $c Stage
    Publish-LocalStageToMock $c
    $c.Remote['notes.txt'] = Text-Bytes 'A file attached after Stage.'
    Invoke-RowsVerifier $c Verify
} "*The draft holds 'notes.txt', which no row, feed or document of this run names*"
Run-Case 'rows-final-draft-lacks-a-document' {
    param($c)
    Invoke-RowsVerifier $c Stage
    Publish-LocalStageToMock $c
    $c.Remote.Remove('LICENSE.txt')
    Invoke-RowsVerifier $c Verify
} "*The draft lacks 'LICENSE.txt', which this run uploads*"
Run-Case 'rows-checksums-miss-the-intel-zip' {
    param($c)
    Invoke-RowsVerifier $c Stage
    $checksum = Join-Path $c.Stage 'SHA256SUMS.txt'
    $lines = @(Get-Content -LiteralPath $checksum | Where-Object { $_ -notlike '*  JUhalt.PaperRouteTracker-osx-x64-preview-Portable.zip' })
    Write-Bytes $checksum (Text-Bytes (($lines -join "`n") + "`n"))
    Publish-LocalStageToMock $c
    Invoke-RowsVerifier $c Verify
} "*SHA256SUMS.txt has no line for 'JUhalt.PaperRouteTracker-osx-x64-preview-Portable.zip'*"
Run-Case 'rows-checksums-line-with-another-sha256' {
    param($c)
    Invoke-RowsVerifier $c Stage
    $checksum = Join-Path $c.Stage 'SHA256SUMS.txt'
    $lines = @(Get-Content -LiteralPath $checksum | ForEach-Object {
        if ($_ -like '*  JUhalt.PaperRouteTracker-linux-x64-preview.AppImage') { ('0' * 64) + $_.Substring(64) } else { $_ }
    })
    Write-Bytes $checksum (Text-Bytes (($lines -join "`n") + "`n"))
    Publish-LocalStageToMock $c
    Invoke-RowsVerifier $c Verify
} "*SHA256SUMS.txt gives 'JUhalt.PaperRouteTracker-linux-x64-preview.AppImage' the SHA-256 $('0' * 64), but the verified file's is *"
Run-Case 'rows-rehearsal-draft-with-release-id' {
    param($c)
    Invoke-RowsVerifier $c Stage
} "*Rule 'identity': Row 'win-x64' was packed with the release identity (JUhalt.PaperRouteTracker.Preview, 'PaperRoute Tracker Preview'), but this draft is verified as the rehearsal identity (JUhalt.PaperRouteTracker.Rehearsal, 'PaperRoute Tracker Rehearsal')*" @{
    Identity = 'rehearsal'; RecordIdentity = 'release'; Version = '1.1.0-rehearsal.12'; Tag = 'rehearsal-12'; PackMode = 'rehearsal' }
Run-Case 'rows-release-draft-with-rehearsal-id' {
    param($c)
    Invoke-RowsVerifier $c Stage
} "*Rule 'identity': Row 'win-x64' was packed with the rehearsal identity (JUhalt.PaperRouteTracker.Rehearsal, 'PaperRoute Tracker Rehearsal'), but this draft is verified as the release identity*" @{ RecordIdentity = 'rehearsal' }
Run-Case 'rows-rehearsal-tag-verified-as-release-tag' {
    param($c)
    # A release-identity rehearsal's packs, put under a v tag, which publishes.
    Invoke-RowsVerifier $c Stage
} "*Rule 'tag': Row 'win-x64' was packed in rehearsal mode, but the release tag 'v1.1.0-rehearsal.12' publishes only packs made in release mode*" @{
    Version = '1.1.0-rehearsal.12'; PackMode = 'rehearsal' }
Run-Case 'rows-v-tag-carrying-the-rehearsal-identity' {
    param($c)
    Invoke-RowsVerifier $c Stage
} "*Rule 'tag': The tag 'v1.1.0-preview.2' is published, so its packs carry the release identity; this run carries the rehearsal identity*" @{ Identity = 'rehearsal' }
Run-Case 'rows-draft-carries-another-tag' {
    param($c)
    $c.Release.tagName = 'v1.1.0-preview.1'
    Invoke-RowsVerifier $c Stage
} '*Release identity/channel changed*' @{}
Run-Case 'rows-release-name-is-not-the-tags' {
    param($c)
    $c.ReleaseName = 'PaperRoute Tracker'
    Invoke-RowsVerifier $c Stage
} "*Rule 'release name': The release name 'PaperRoute Tracker' is not 'PaperRoute Tracker v1.1.0-preview.2'*" @{}
Run-Case 'rows-tag-is-not-the-records-version' {
    param($c)
    # The draft carries the same tag, so the tag rule refuses it, not the
    # draft check.
    Invoke-RowsVerifier $c Stage
} "*Rule 'tag': The tag 'v1.1.0-preview.3' is not 'v' and the rows' version '1.1.0-preview.2'*" @{ Tag = 'v1.1.0-preview.3' }
Run-Case 'rows-row-without-its-full-package' {
    param($c)
    Remove-RowFile $c 'linux-x64' '*-full.nupkg'
    Invoke-RowsVerifier $c Stage
} "*Rule 'one full package': Row 'linux-x64' has 0 full packages ()*"
Run-Case 'rows-row-with-two-delta-packages' {
    param($c)
    Add-RowFile $c 'linux-x64' 'JUhalt.PaperRouteTracker-1.1.0-preview.1-linux-x64-preview-delta.nupkg'
    Invoke-RowsVerifier $c Stage
} "*Rule 'one delta package': Row 'linux-x64' has 2 delta packages*"
Run-Case 'rows-rehearsal-tag-with-release-mode-packs' {
    param($c)
    Invoke-RowsVerifier $c Stage
} "*Rule 'tag': Row 'win-x64' was packed in release mode, but the rehearsal tag 'rehearsal-12' takes only packs made in rehearsal mode*" @{
    Identity = 'rehearsal'; Version = '1.1.0-rehearsal.12'; Tag = 'rehearsal-12' }
Run-Case 'rows-rehearsal-tag-of-another-run' {
    param($c)
    # Run 12's packs, verified under run 99's draft.
    Invoke-RowsVerifier $c Stage
} "*Rule 'tag': The rehearsal tag 'rehearsal-99' is run 99, but the rows' version '1.1.0-rehearsal.12' is not that run's (<A.B.C>-rehearsal.99 on the Preview track*" @{
    Identity = 'rehearsal'; Version = '1.1.0-rehearsal.12'; Tag = 'rehearsal-99'; PackMode = 'rehearsal' }
Run-Case 'rows-stable-rehearsal-stage-and-verify' {
    param($c)
    # A Stable rehearsal's version is <A.B>.<run number>. As in the Preview
    # rehearsal case, its notes are packaging/rehearsal-notes.md (RW2B).
    Assert-RowsDraftPasses $c
} '' @{ Identity = 'rehearsal'; Version = '1.1.12'; Tag = 'rehearsal-12'; PackMode = 'rehearsal' }
Run-Case 'rows-stable-rehearsal-tag-of-another-run' {
    param($c)
    Invoke-RowsVerifier $c Stage
} "*Rule 'tag': The rehearsal tag 'rehearsal-13' is run 13, but the rows' version '1.1.12' is not that run's (<A.B>.13 on the Stable track*" @{
    Identity = 'rehearsal'; Version = '1.1.12'; Tag = 'rehearsal-13'; PackMode = 'rehearsal' }
Run-Case 'rows-record-packed-for-the-stable-channel' {
    param($c)
    $c.Records['osx-arm64'].channel = 'osx-arm64-stable'
    Invoke-RowsVerifier $c Stage
} "*Rule 'channel': Row 'osx-arm64' was packed for the channel 'osx-arm64-stable', but the matrix gives the row 'osx-arm64-preview' on the preview track*"
Run-Case 'rows-one-record-has-another-version' {
    param($c)
    $c.Records['linux-x64'].version = '1.1.0-preview.1'
    Invoke-RowsVerifier $c Stage
} "*Rule 'one version': Row 'linux-x64' has the version '1.1.0-preview.1', row 'win-x64' '1.1.0-preview.2'*"
Run-Case 'rows-record-given-twice' {
    param($c)
    $c.Records['linux-x64-again'] = $c.Records['linux-x64']
    Invoke-RowsVerifier $c Stage
} "*Rule 'one record per row': The run has two records for the row 'linux-x64'*"
Run-Case 'rows-record-of-a-runtime-outside-the-matrix' {
    param($c)
    # Only its row is read before the matrix refuses it.
    $c.Records['linux-arm64'] = [ordered]@{ row = 'linux-arm64' }
    Invoke-RowsVerifier $c Stage
} "*Rule 'known runtime': The matrix has no row for 'linux-arm64'*"
Run-Case 'rows-record-names-an-unsafe-file' {
    param($c)
    Add-RowFile $c 'linux-x64' '../escape.AppImage'
    Invoke-RowsVerifier $c Stage
} "*Rule 'safe name': Row 'linux-x64' names '../escape.AppImage', which is not a safe asset name*"
Run-Case 'rows-record-has-another-title' {
    param($c)
    $c.Records['win-x64'].title = 'PaperRoute Tracker Rehearsal'
    Invoke-RowsVerifier $c Stage
} "*Rule 'identity': Row 'win-x64' was packed with the release identity (JUhalt.PaperRouteTracker.Preview, 'PaperRoute Tracker Rehearsal'), but this draft is verified as the release identity (JUhalt.PaperRouteTracker.Preview, 'PaperRoute Tracker Preview')*"
Run-Case 'rows-record-has-another-package-id' {
    param($c)
    $c.Records['win-x64'].packId = 'JUhalt.PaperRouteTracker.Rehearsal'
    Invoke-RowsVerifier $c Stage
} "*Rule 'identity': Row 'win-x64' was packed with the release identity (JUhalt.PaperRouteTracker.Rehearsal, 'PaperRoute Tracker Preview'), but this draft is verified as the release identity (JUhalt.PaperRouteTracker.Preview, 'PaperRoute Tracker Preview')*"
Run-Case 'rows-windows-preview-packed-under-the-stable-identity' {
    param($c)
    # The Windows Preview installs beside 1.0.x: a Preview pack under the
    # release id and title, which would install over 1.0.x, is refused.
    $c.Records['win-x64'].packId = 'JUhalt.PaperRouteTracker'
    $c.Records['win-x64'].title = 'PaperRoute Tracker'
    Invoke-RowsVerifier $c Stage
} "*Rule 'identity': Row 'win-x64' was packed with the release identity (JUhalt.PaperRouteTracker, 'PaperRoute Tracker'), but this draft is verified as the release identity (JUhalt.PaperRouteTracker.Preview, 'PaperRoute Tracker Preview')*"
Run-Case 'rows-checksums-name-a-file-not-in-the-draft' {
    param($c)
    Invoke-VerifyWithChecksums $c { param($lines) @($lines) + (('0' * 64) + '  ghost.zip') }
} "*SHA256SUMS.txt names 'ghost.zip', which is not a verified asset of this draft*"
Run-Case 'rows-checksums-malformed-line' {
    param($c)
    Invoke-VerifyWithChecksums $c { param($lines) @($lines) + 'not a line' }
} "*SHA256SUMS.txt has the line 'not a line', which is not '<sha-256>  <name>'*"
Run-Case 'rows-checksums-line-twice' {
    param($c)
    Invoke-VerifyWithChecksums $c { param($lines) @($lines) + $lines[0] }
} "*SHA256SUMS.txt lists 'INSTALLING.md' twice*"

# ------------------------------------------------ the release job (build 22 / RW2B)

# A rehearsal's draft carries packaging/rehearsal-notes.md; a body from another
# notes file is refused, as a v tag's is.
Run-Case 'rows-rehearsal-body-from-other-notes' {
    param($c)
    Invoke-RowsVerifier $c Stage
    Publish-LocalStageToMock $c
    $c.Release.body = "Synthetic docs/releases/1.1.0-rehearsal.12.md`n"
    Invoke-RowsVerifier $c Verify
} '*The draft release body differs from the exact versioned release notes*' @{ Identity = 'rehearsal'; Version = '1.1.0-rehearsal.12'; Tag = 'rehearsal-12'; PackMode = 'rehearsal' }
Run-Case 'rows-without-the-install-page' {
    param($c)
    Remove-Item -LiteralPath (Join-Path $c.Root 'docs/guide-v11/installing.md')
    Invoke-RowsVerifier $c Stage
} '*installing.md*'
Run-Case 'rows-final-draft-attaches-the-user-guide' {
    param($c)
    Invoke-RowsVerifier $c Stage
    Publish-LocalStageToMock $c
    $c.Remote['USER_GUIDE.md'] = Text-Bytes 'The Windows Forms User Guide.'
    Invoke-RowsVerifier $c Verify
} "*The draft holds 'USER_GUIDE.md', which no row, feed or document of this run names*"

# The four functions of ReleaseRules.psm1 that release.yml's build and release
# jobs call, on the real matrix. These cases read only their arguments.
Import-Module (Join-Path $repoRoot '.github/scripts/ReleaseRules.psm1') -Force
$jobMatrix = Read-ReleaseMatrix -Path $matrixPath
function Get-JobOption([string[]] $Arguments, [string] $Name) {
    $at = @(for ($i = 0; $i -lt $Arguments.Count; $i++) { if ($Arguments[$i] -ceq "--$Name") { $i } })
    if ($at.Count -eq 0) { return $null }
    if ($at.Count -gt 1) { throw "--$Name is given $($at.Count) times: $($Arguments -join ' ')" }
    return $Arguments[$at[0] + 1]
}
Run-Case 'job-delta-base-is-the-newest-of-the-rows-own-channel' {
    param($c)
    # Every row's packages in three releases and a draft, listed as GitHub
    # lists them: 10 is newer than 9, and the draft is newer than both.
    $published = @(foreach ($release in @(@{ Tag = 'v1.2.0'; Version = '1.2.0'; Draft = $true }, @{ Tag = 'v1.1.9'; Version = '1.1.9'; Draft = $false },
                @{ Tag = 'v1.1.10'; Version = '1.1.10'; Draft = $false }, @{ Tag = 'v1.0.3'; Version = '1.0.3'; Draft = $false })) {
            [pscustomobject] @{ tag_name = $release.Tag; draft = $release.Draft; assets = @(foreach ($row in $jobMatrix.rows) {
                        foreach ($track in 'stable', 'preview') {
                            $id = (Get-ReleaseIdentity -Matrix $jobMatrix -Identity release -Rid $row.rid -Track $track).packId
                            [pscustomobject] @{ name = "$id-$($release.Version)-$($row.$track)-full.nupkg"; digest = 'sha256:' + ('a' * 64) }
                            [pscustomobject] @{ name = "$id-$($release.Version)-$($row.$track)-delta.nupkg" }
                        } }) } })
    foreach ($row in $jobMatrix.rows) {
        foreach ($track in 'stable', 'preview') {
            $version = if ($track -ceq 'stable') { '1.2.1' } else { '1.2.1-preview.1' }
            $id = (Get-ReleaseIdentity -Matrix $jobMatrix -Identity release -Rid $row.rid -Track $track).packId
            $base = Get-PublishedDeltaBase -Matrix $jobMatrix -Rid $row.rid -Track $track -Version $version -Release $published
            $wanted = "v1.1.10 $id-1.1.10-$($row.$track)-full.nupkg $('a' * 64)"
            if ("$($base.Tag) $($base.Name) $($base.Sha256)" -cne $wanted) { throw "Row $($row.rid) on $track starts from '$($base.Tag) $($base.Name) $($base.Sha256)', not '$wanted'." }
            $first = Get-PublishedDeltaBase -Matrix $jobMatrix -Rid $row.rid -Track $track -Version $(if ($track -ceq 'stable') { '1.1.0' } else { '1.1.0-preview.1' }) -Release $published
            if ($null -ne $first) { throw "The first release of row $($row.rid) on $track starts from '$($first.Name)', not from nothing." }
        }
    }
    if ($null -ne (Get-PublishedDeltaBase -Matrix $jobMatrix -Rid 'linux-x64' -Track 'preview' -Version '1.2.1-preview.1' -Release @())) { throw 'No release at all gave a base.' }
}
Run-Case 'job-upload-never-publishes-and-merges-after-the-first' {
    param($c)
    $commit = 'a' * 40
    $first = @(Get-VpkUploadArguments -Matrix $jobMatrix -Rid 'linux-x64' -Track 'preview' -Repository 'Synthetic/PaperRoute' -OutputDirectory 'OUT' `
        -Tag 'rehearsal-12' -ReleaseName 'PaperRoute Tracker rehearsal-12' -Commit $commit -First)
    $later = @(Get-VpkUploadArguments -Matrix $jobMatrix -Rid 'osx-x64' -Track 'stable' -Repository 'Synthetic/PaperRoute' -OutputDirectory 'OUT' `
        -Tag 'v1.1.0' -ReleaseName 'PaperRoute Tracker v1.1.0' -Commit $commit)
    foreach ($expected in @(@{ Got = $first; Merge = 'false'; Pre = 'true'; Channel = 'linux-x64-preview'; Tag = 'rehearsal-12' },
            @{ Got = $later; Merge = 'true'; Pre = $null; Channel = 'osx-x64-stable'; Tag = 'v1.1.0' })) {
        $got = $expected.Got
        if ($got[0] -cne '--repoUrl' -or $got[1] -cne 'https://github.com/Synthetic/PaperRoute') { throw "The options start '$($got[0]) $($got[1])', not the repository." }
        foreach ($pair in @(@('publish', 'false'), @('merge', $expected.Merge), @('pre', $expected.Pre), @('channel', $expected.Channel), @('tag', $expected.Tag),
                @('releaseName', "PaperRoute Tracker $($expected.Tag)"), @('targetCommitish', $commit), @('outputDir', 'OUT'), @('token', $null))) {
            $value = Get-JobOption $got $pair[0]
            if ($value -cne $pair[1]) { throw "--$($pair[0]) is '$value', not '$($pair[1])': $($got -join ' ')" }
        }
    }
}
Run-Case 'job-upload-refuses-a-tag-of-neither-form' {
    param($c)
    [void] (Get-VpkUploadArguments -Matrix $jobMatrix -Rid 'linux-x64' -Track 'preview' -Repository 'Synthetic/PaperRoute' -OutputDirectory 'OUT' `
        -Tag 'release-12' -ReleaseName 'PaperRoute Tracker release-12' -Commit ('a' * 40) -First)
} "*Rule 'tag': 'release-12' is neither a release tag*"
Run-Case 'job-upload-refuses-another-release-name' {
    param($c)
    [void] (Get-VpkUploadArguments -Matrix $jobMatrix -Rid 'linux-x64' -Track 'preview' -Repository 'Synthetic/PaperRoute' -OutputDirectory 'OUT' `
        -Tag 'rehearsal-12' -ReleaseName 'PaperRoute Tracker' -Commit ('a' * 40))
} "*Rule 'release name': The release name 'PaperRoute Tracker' is not 'PaperRoute Tracker rehearsal-12'*"
$releaseFiles = @(
    'JUhalt.PaperRouteTracker-1.1.0-preview.2-linux-x64-preview-full.nupkg', 'JUhalt.PaperRouteTracker-1.1.0-preview.1-linux-x64-preview-full.nupkg',
    'JUhalt.PaperRouteTracker-1.0.1-linux-x64-preview-full.nupkg', 'JUhalt.PaperRouteTracker-1.1.0-preview.3-linux-x64-preview-full.nupkg',
    'JUhalt.PaperRouteTracker-1.1.0-preview.2-linux-x64-preview-delta.nupkg', 'JUhalt.PaperRouteTracker-1.1.0-preview.2-linux-x64-stable-full.nupkg',
    'JUhalt.PaperRouteTracker.Rehearsal-1.1.0-preview.2-linux-x64-preview-full.nupkg', 'JUhalt.PaperRouteTracker-x-linux-x64-preview-full.nupkg',
    'releases.linux-x64-preview.json', 'JUhalt.PaperRouteTracker-1.1.0-preview.1-win-x64-preview-full.nupkg',
    'JUhalt.PaperRouteTracker.Preview-1.1.0-preview.1-win-x64-preview-full.nupkg')
Run-Case 'job-delta-bases-kept-from-a-list' {
    param($c)
    $linux = @(Select-DeltaBaseName -Matrix $jobMatrix -Rid 'linux-x64' -Identity 'release' -Track 'preview' -Version '1.1.0-preview.3' -FileName $releaseFiles)
    $wanted = 'JUhalt.PaperRouteTracker-1.1.0-preview.1-linux-x64-preview-full.nupkg, JUhalt.PaperRouteTracker-1.1.0-preview.2-linux-x64-preview-full.nupkg'
    if (($linux -join ', ') -cne $wanted) { throw "Linux kept '$($linux -join ', ')', not '$wanted'." }
    # The Windows Preview's own id, not the release id.
    $windows = @(Select-DeltaBaseName -Matrix $jobMatrix -Rid 'win-x64' -Identity 'release' -Track 'preview' -Version '1.1.0-preview.3' -FileName $releaseFiles)
    if (($windows -join ', ') -cne 'JUhalt.PaperRouteTracker.Preview-1.1.0-preview.1-win-x64-preview-full.nupkg') { throw "Windows kept '$($windows -join ', ')'." }
}
Run-Case 'job-another-identity-keeps-no-release-id-base' {
    param($c)
    # Only the asked identity's own package.
    $kept = @(Select-DeltaBaseName -Matrix $jobMatrix -Rid 'linux-x64' -Identity 'rehearsal' -Track 'preview' -Version '1.1.0-rehearsal.12' -FileName $releaseFiles)
    if (($kept -join ', ') -cne 'JUhalt.PaperRouteTracker.Rehearsal-1.1.0-preview.2-linux-x64-preview-full.nupkg') { throw "The rehearsal identity kept '$($kept -join ', ')' as bases." }
    $none = @(Select-DeltaBaseName -Matrix $jobMatrix -Rid 'linux-x64' -Identity 'release' -Track 'preview' -Version '1.1.0-preview.3' -FileName @())
    if ($none.Count -ne 0) { throw 'An empty list kept a base.' }
}
$someReleases = @(
    [pscustomobject] @{ id = 5; tag_name = 'v1.0.1'; draft = $false; name = 'PaperRoute Tracker v1.0.1' },
    [pscustomobject] @{ id = 7; tag_name = 'rehearsal-12'; draft = $true; name = 'PaperRoute Tracker rehearsal-12' })
Run-Case 'job-draft-id-of-the-one-draft' {
    param($c)
    $id = Get-DraftId -Release $someReleases -Tag 'rehearsal-12'
    if ($id -ne 7) { throw "The draft id is '$id', not 7." }
}
Run-Case 'job-two-drafts-carry-the-tag' {
    param($c)
    [void] (Get-DraftId -Release (@($someReleases) + [pscustomobject] @{ id = 8; tag_name = 'rehearsal-12'; draft = $true; name = 'PaperRoute Tracker rehearsal-12' }) -Tag 'rehearsal-12')
} "*Rule 'one draft': 2 releases carry the tag 'rehearsal-12' (7, 8)*"
Run-Case 'job-published-release-carries-the-tag' {
    param($c)
    [void] (Get-DraftId -Release $someReleases -Tag 'v1.0.1')
} "*Rule 'one draft': The release that carries the tag 'v1.0.1' (5) is not a draft*"
Run-Case 'job-no-release-carries-the-tag' {
    param($c)
    [void] (Get-DraftId -Release $someReleases -Tag 'rehearsal-13')
} "*Rule 'one draft': 0 releases carry the tag 'rehearsal-13'*"

# ------------------------------------------------ SHA256SUMS.txt's line ends

# The notes tell Linux users to run sha256sum -c, which before GNU coreutils
# 9.0 reads a CR as part of each name: Stage ends every line in one LF, the
# last too, with no byte order mark, and Verify refuses a file with CR LF.
Run-Case 'rows-staged-checksums-end-every-line-in-lf' {
    param($c)
    Invoke-RowsVerifier $c Stage
    $bytes = [IO.File]::ReadAllBytes((Join-Path $c.Stage 'SHA256SUMS.txt'))
    if ([Array]::IndexOf($bytes, [byte] 13) -ge 0) { throw 'Stage wrote SHA256SUMS.txt with a CR.' }
    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) { throw 'Stage wrote SHA256SUMS.txt with a byte order mark.' }
    $wanted = -join @(Get-ChildItem -LiteralPath $c.Stage -File | Where-Object Name -cne 'SHA256SUMS.txt' | Sort-Object Name | ForEach-Object {
        '{0}  {1}{2}' -f (Byte-Hash ([IO.File]::ReadAllBytes($_.FullName))), $_.Name, "`n"
    })
    if ($utf8.GetString($bytes) -cne $wanted) { throw 'Stage did not write SHA256SUMS.txt as one line for each other staged file, each ending in one LF.' }
}
Run-Case 'rows-uploaded-checksums-with-crlf-line-ends' {
    param($c)
    # As WriteAllLines wrote SHA256SUMS.txt on the Windows runner before.
    Invoke-RowsVerifier $c Stage
    $checksum = Join-Path $c.Stage 'SHA256SUMS.txt'
    Write-Bytes $checksum (Text-Bytes ((@(Get-Content -LiteralPath $checksum) -join "`r`n") + "`r`n"))
    Publish-LocalStageToMock $c
    Invoke-RowsVerifier $c Verify
} '*SHA256SUMS.txt holds a carriage return, which sha256sum -c before GNU coreutils 9.0 reads as part of the file name; each line must end in LF alone.*'

$report = [ordered]@{
    SourceScript = $sourceScript; SourceSha256 = (Get-FileHash -LiteralPath $sourceScript -Algorithm SHA256).Hash
    CompletedAtUtc = [DateTime]::UtcNow.ToString('o'); Total = $results.Count
    Passed = @($results | Where-Object { $_.Result -ceq 'Passed' }).Count
    Failed = @($results | Where-Object { $_.Result -ceq 'Failed' }).Count
    RemoteCallsMade = $false; BinariesExecuted = $false; Cases = @($results.ToArray())
}
[IO.File]::WriteAllText((Join-Path $runRoot 'report.json'), (ConvertTo-Json -InputObject $report -Depth 8), $utf8)
Write-Host "Synthetic report: $runRoot/report.json"
$summary = "Release asset verifier: $($report.Passed) passed, $($report.Failed) failed, of $($report.Total) run, $definedCases defined (PowerShell $($PSVersionTable.PSVersion))."
if ($report.Total -lt $definedCases) { $summary += ' Some cases did not run.' }
Write-Host $summary
if ($env:GITHUB_STEP_SUMMARY) { $summary >> $env:GITHUB_STEP_SUMMARY }
if ($report.Failed -gt 0 -or $report.Total -lt $definedCases) { exit 1 }
