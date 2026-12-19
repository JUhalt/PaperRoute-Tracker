#requires -Version 7.0
<#
Read-only GitHub verification for release.yml. Stage verifies Velopack's draft
upload and prepares the exact public asset/checksum set locally; Verify checks
the complete draft again after the workflow uploads documentation/checksums.
Velopack 1.2 uploads BuildAssets, then generates a feed from its Full/Delta
entries. Its local feed can also contain prior download seeds and differs.
1.2.161 uploads in _GitRelease.cs and GitHub.cs, which replaced 1.2.0's
GitHubRepository.cs; what it uploads, and under which names, is unchanged (#179).
Sources: https://github.com/velopack/velopack/blob/1.2.161/src/vpk/Velopack.Deployment/_GitRelease.cs
         https://github.com/velopack/velopack/blob/1.2.161/src/vpk/Velopack.Deployment/GitHub.cs
         https://github.com/velopack/velopack/blob/1.2.161/src/vpk/Velopack.Core/BuildAssets.cs

Two ways to call it. With -Version and -Channel (no -Matrix), it checks today's
one Windows row from release.yml's Releases folder, as before. With -Matrix,
-RowRecords, -Identity, -Tag and -ReleaseName (build 22 / VF1), it checks one
draft that holds every row of packaging/release-matrix.json: the rows' records
(row-<rid>.json, written by Pack-PaperRoute.ps1) are checked against the
matrix through Get-ReleaseRunAssets in ReleaseRules.psm1; the draft must hold
exactly every row's files, among them each channel's one full package and its
feed, and, once the documents are attached, those documents and one
SHA256SUMS.txt over everything; each uploaded file must have the size and
SHA-256 its row's record gives, and each uploaded feed must list exactly its
row's packages with the record's size and SHA-256 and every other field of
the pack's own feed, which sits beside the record in releases/ with the size
and SHA-256 the record gives it. Rows mode does not check the bundled
runtime's notices: NT1 adds that check to each row's pack (release design
3.1, row 16), and RW2, which first calls this mode, needs NT1 first. Rows mode
takes the draft's body and RELEASE_NOTES.md from docs/releases/<version>.md
for a v tag and from packaging/rehearsal-notes.md for a rehearsal's tag
(release design 2.6), and attaches the new app's install page,
docs/guide-v11/installing.md, as INSTALLING.md where today's Windows row
attaches the Windows Forms USER_GUIDE.md (RW2B). Its evidence records each
row's own package id (a row's previewIdentity on the Preview track).
#>
[CmdletBinding(DefaultParameterSetName = 'Windows')]
param(
    [Parameter(Mandatory)] [ValidateSet('Stage', 'Verify')] [string] $Mode,
    [Parameter(Mandatory)] [ValidatePattern('^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$')] [string] $Repository,
    [Parameter(Mandatory, ParameterSetName = 'Windows')] [ValidatePattern('^\d+\.\d+\.\d+(?:-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?$')] [string] $Version,
    [Parameter(Mandatory, ParameterSetName = 'Windows')] [ValidateSet('stable', 'preview')] [string] $Channel,
    [Parameter(ParameterSetName = 'Windows')] [string] $ReleaseDirectory = 'Releases',
    [string] $StageDirectory = 'ReleaseAssets',
    [string] $EvidenceDirectory = 'ReleaseVerification',
    [Parameter(ParameterSetName = 'Windows')] [string] $PublishDirectory = 'publish/win-x64',
    [long] $ExpectedReleaseId = 0,
    [Parameter(Mandatory, ParameterSetName = 'Rows')] [string] $Matrix,
    [Parameter(Mandatory, ParameterSetName = 'Rows')] [string[]] $RowRecords,
    [Parameter(Mandatory, ParameterSetName = 'Rows')] [ValidateSet('release', 'rehearsal')] [string] $Identity,
    [Parameter(Mandatory, ParameterSetName = 'Rows')] [ValidatePattern('^[A-Za-z0-9][A-Za-z0-9._-]*$')] [string] $Tag,
    [Parameter(Mandatory, ParameterSetName = 'Rows')] [string] $ReleaseName
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$releaseRoot = [IO.Path]::GetFullPath($ReleaseDirectory, $repoRoot)
$stageRoot = [IO.Path]::GetFullPath($StageDirectory, $repoRoot)
$evidenceRoot = [IO.Path]::GetFullPath($EvidenceDirectory, $repoRoot)
$publishRoot = [IO.Path]::GetFullPath($PublishDirectory, $repoRoot)
$downloadRoot = Join-Path $evidenceRoot $Mode.ToLowerInvariant()
$rowsMode = $PSCmdlet.ParameterSetName -ceq 'Rows'
if ($rowsMode) {
    # Every row (build 22 / VF1): the version, the track and each row's files
    # come from the row records, checked against the matrix; the tag and the
    # release name are the parameters (the same variables as below).
    Import-Module (Join-Path $PSScriptRoot 'ReleaseRules.psm1') -Force
    $matrixData = Read-ReleaseMatrix -Path ([IO.Path]::GetFullPath($Matrix, $repoRoot))
    $recordFiles = @(foreach ($recordPath in $RowRecords) { [IO.Path]::GetFullPath($recordPath, $repoRoot) })
    $records = @(foreach ($recordFile in $recordFiles) {
        if (-not (Test-Path -LiteralPath $recordFile -PathType Leaf)) { throw "There is no row record at '$recordFile'." }
        Get-Content -LiteralPath $recordFile -Raw | ConvertFrom-Json -Depth 20
    })
    $run = Get-ReleaseRunAssets -Matrix $matrixData -Records $records -Identity $Identity -Tag $Tag -ReleaseName $ReleaseName
    # Each row's pack folder: Pack-PaperRoute.ps1 writes row-<rid>.json and
    # releases/, which holds the pack's own feed, into one folder.
    $packFolders = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
    for ($index = 0; $index -lt $records.Count; $index++) {
        $packFolders[[string] $records[$index].row] = [IO.Path]::GetDirectoryName($recordFiles[$index])
    }
    # Get-ReleaseRunAssets took the tag as a v tag or a rehearsal's.
    $notesPath = if ($Tag -cmatch '^rehearsal-') { Join-Path $repoRoot 'packaging/rehearsal-notes.md' } else { Join-Path $repoRoot "docs/releases/$($run.Version).md" }
    $isPrerelease = $run.Prerelease
} else {
    $notesPath = Join-Path $repoRoot "docs/releases/$Version.md"
    $tag = "v$Version"
    $releaseName = "PaperRoute Tracker $tag"
    $isPrerelease = $Version.Contains('-')
    if (($Channel -eq 'preview') -ne $isPrerelease) { throw 'Version and release channel disagree.' }
}
if ($Mode -eq 'Verify' -and $ExpectedReleaseId -le 0) { throw 'Verify requires the staged release ID.' }
$utf8 = [Text.UTF8Encoding]::new($false)
# The documents every release attaches beside its packages, by asset name.
# Every row (RW2B): the new app's install page where today's Windows row has
# the Windows Forms User Guide.
$documents = [ordered]@{ 'RELEASE_NOTES.md' = $notesPath }
if ($rowsMode) {
    $documents['INSTALLING.md'] = Join-Path $repoRoot 'docs/guide-v11/installing.md'
} else {
    $documents['USER_GUIDE.md'] = Join-Path $repoRoot 'docs/USER_GUIDE.md'
}
$documents['UPGRADE_NOTES.md'] = Join-Path $repoRoot 'UPGRADE_NOTES.md'
$documents['LICENSE.txt'] = Join-Path $repoRoot 'LICENSE.txt'
$documents['NOTICE.md'] = Join-Path $repoRoot 'NOTICE.md'
$documents['THIRD-PARTY-NOTICES.txt'] = Join-Path $repoRoot 'THIRD-PARTY-NOTICES.txt'

function Get-Hash([string] $Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Assert-FileName([string] $Name) {
    if ($Name -cnotmatch '^[A-Za-z0-9][A-Za-z0-9._-]*$') { throw "Unsafe or unsupported asset name '$Name'." }
}

function Assert-SameNames([string[]] $Expected, [string[]] $Actual) {
    if ($Expected.Count -ne @($Expected | Sort-Object -Unique).Count -or
        $Actual.Count -ne @($Actual | Sort-Object -Unique).Count) {
        throw 'Release asset names must be unique, including on Windows.'
    }
    $difference = @(Compare-Object $Expected $Actual -CaseSensitive)
    if ($difference.Count -gt 0) { throw "Release asset set differs: $($difference | ConvertTo-Json -Compress)" }
}

function Get-DraftRelease {
    $json = & gh release view $tag --repo $Repository --json databaseId,isDraft,isPrerelease,tagName,name,body
    if ($LASTEXITCODE -ne 0) { throw 'Cannot inspect the draft release.' }
    $release = ($json | Out-String) | ConvertFrom-Json
    if (-not $release.isDraft -or $release.tagName -cne $tag -or
        $release.isPrerelease -ne $isPrerelease -or $release.name -cne $releaseName) {
        throw 'Release identity/channel changed, or the release is already published.'
    }
    if ($ExpectedReleaseId -gt 0 -and $release.databaseId -ne $ExpectedReleaseId) {
        throw 'The staged draft was replaced by a different release.'
    }
    return $release
}

function Get-RemoteAssets([long] $ReleaseId) {
    $json = & gh api "repos/$Repository/releases/$ReleaseId/assets?per_page=100" --paginate --slurp
    if ($LASTEXITCODE -ne 0) { throw 'Cannot enumerate all uploaded release assets.' }
    $pages = ($json | Out-String) | ConvertFrom-Json -NoEnumerate
    return @($pages | ForEach-Object { $_ } | ForEach-Object { $_ })
}

function Get-AssetSnapshot([object[]] $Assets) {
    return ConvertTo-Json -InputObject @($Assets | Sort-Object name | Select-Object id,name,size,state,updated_at,digest) -Compress
}

# Every row (VF1): the draft holds exactly the names the run uploads by now;
# a feed of a channel outside the run, a stray file and a missing file are
# each named, then the names are compared as everywhere else.
function Assert-RunNames([string[]] $Expected, [string[]] $Actual, [string] $Uploader) {
    $feeds = @($Expected | Where-Object { $_ -clike 'releases.*.json' })
    foreach ($name in $Actual) {
        if ($name -cin $Expected) { continue }
        if ($name -clike 'releases.*.json') {
            throw "The draft holds the feed '$name' of a channel that is not in this run; the run's feeds are $($feeds -join ', ')."
        }
        throw "The draft holds '$name', which no $Uploader of this run names."
    }
    foreach ($name in $Expected) {
        if ($name -cnotin $Actual) { throw "The draft lacks '$name', which this run uploads." }
    }
    Assert-SameNames $Expected $Actual
}

# A field of a JSON object, or $null when it has none.
function Get-JsonValue([object] $Object, [string] $Name) {
    $property = if ($null -ne $Object) { $Object.PSObject.Properties[$Name] } else { $null }
    if ($null -eq $property) { return $null }
    return $property.Value
}

# Stage: the documents beside the packages, then one SHA256SUMS.txt over every
# staged file, and the verified draft's ID for the steps after it.
function Complete-Stage {
    foreach ($entry in $documents.GetEnumerator()) {
        $source = Get-Item -LiteralPath $entry.Value
        if ($source.Length -le 0 -or (Test-Path -LiteralPath (Join-Path $stageRoot $entry.Key))) {
            throw "Required document '$($entry.Key)' is empty or collides with a build asset."
        }
        Copy-Item -LiteralPath $source.FullName -Destination (Join-Path $stageRoot $entry.Key)
    }
    $lines = @(Get-ChildItem -LiteralPath $stageRoot -File | Sort-Object Name | ForEach-Object {
        '{0}  {1}' -f (Get-Hash $_.FullName), $_.Name
    })
    # Each line ends in one LF, the last too, never in CR LF as WriteAllLines
    # writes them on Windows: the notes tell Linux users to run sha256sum -c,
    # which before GNU coreutils 9.0 reads a CR as part of each name.
    [IO.File]::WriteAllText((Join-Path $stageRoot 'SHA256SUMS.txt'), (-join @($lines | ForEach-Object { "$_`n" })), $utf8)
    if ($env:GITHUB_OUTPUT) { "release_id=$ExpectedReleaseId" >> $env:GITHUB_OUTPUT }
}

# Verify: the lines of the uploaded SHA256SUMS.txt. A file with a CR is
# refused, so that a change back to CR LF fails the run before it reaches
# people who run sha256sum -c on Linux.
function Get-ChecksumLines([string] $Path) {
    if ([Array]::IndexOf([IO.File]::ReadAllBytes($Path), [byte] 13) -ge 0) {
        throw 'SHA256SUMS.txt holds a carriage return, which sha256sum -c before GNU coreutils 9.0 reads as part of the file name; each line must end in LF alone.'
    }
    return @(Get-Content -LiteralPath $Path)
}

# Every row (VF1), Verify: each line of the uploaded SHA256SUMS.txt is read, so
# that a missing, wrong or extra line is named before the whole file is
# compared.
function Assert-ChecksumLines([string[]] $Lines, [IO.FileInfo[]] $Files) {
    $listed = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
    foreach ($line in $Lines) {
        if ($line -cnotmatch '^(?<hash>[0-9a-f]{64})  (?<name>\S+)$') { throw "SHA256SUMS.txt has the line '$line', which is not '<sha-256>  <name>'." }
        if ($listed.ContainsKey($Matches.name)) { throw "SHA256SUMS.txt lists '$($Matches.name)' twice." }
        $listed[$Matches.name] = $Matches.hash
    }
    foreach ($file in $Files) {
        if (-not $listed.ContainsKey($file.Name)) { throw "SHA256SUMS.txt has no line for '$($file.Name)'." }
        $hash = Get-Hash $file.FullName
        if ($listed[$file.Name] -cne $hash) { throw "SHA256SUMS.txt gives '$($file.Name)' the SHA-256 $($listed[$file.Name]), but the verified file's is $hash." }
    }
    foreach ($name in $listed.Keys) {
        if ($name -cnotin @($Files.Name)) { throw "SHA256SUMS.txt names '$name', which is not a verified asset of this draft." }
    }
}

# The .NET runtime a self-contained publish bundles, read from its
# runtimeconfig.json, so the release record says which runtime shipped (#144).
function Get-BundledRuntimeVersion([string] $PublishRoot) {
    $configPath = Join-Path $PublishRoot 'PaperRouteTracker.runtimeconfig.json'
    if (-not (Test-Path -LiteralPath $configPath -PathType Leaf)) {
        throw "The published PaperRouteTracker.runtimeconfig.json was not found at '$configPath'."
    }
    $options = (Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json).runtimeOptions
    $included = if ($null -ne $options.PSObject.Properties['includedFrameworks']) { @($options.includedFrameworks) } else { @() }
    $runtime = @($included | Where-Object { $_.name -ceq 'Microsoft.NETCore.App' })
    if ($runtime.Count -ne 1 -or [string]::IsNullOrWhiteSpace($runtime[0].version)) {
        throw "'$configPath' does not name one bundled Microsoft.NETCore.App; the publish must be self-contained."
    }
    return [string] $runtime[0].version
}

# THIRD-PARTY-NOTICES.txt names the bundled runtime twice: in its '.NET
# runtime <version>, bundled as the packs' entry and in the heading of the
# runtime's reproduced notices. v0.9.2 bundled 10.0.14 under notices for
# 10.0.12; a runtime that moves without the notices is refused (#269). The
# entry's source commit and the reproduced notices are checked against the
# runtime pack the publish restored into the NuGet global packages folder:
# line 1 of its Microsoft.NETCore.App.versions.txt, and its own
# THIRD-PARTY-NOTICES.TXT, which follows the heading and a blank line to
# the end of the file, without the pack's trailing blank line.
function Assert-NoticesNameRuntime([string] $NoticesPath, [string] $RuntimeVersion) {
    if (-not (Test-Path -LiteralPath $NoticesPath -PathType Leaf)) {
        throw "THIRD-PARTY-NOTICES.txt at '$NoticesPath' does not exist."
    }
    $notices = [IO.File]::ReadAllText($NoticesPath)
    $runtimeLines = [ordered]@{
        "its '.NET runtime <version>, bundled as the packs' entry" =
            '(?m)^\.NET runtime (?<version>\S+), bundled as the packs'
        "the reproduced runtime notices' 'Microsoft.NETCore.App.Runtime.win-x64 <version>.' heading" =
            '(?m)^Reproduced from THIRD-PARTY-NOTICES\.TXT in the package\s+Microsoft\.NETCore\.App\.Runtime\.win-x64 (?<version>\S+?)\.\r?$'
    }
    foreach ($line in $runtimeLines.GetEnumerator()) {
        $named = @([regex]::Matches($notices, $line.Value) | ForEach-Object { $_.Groups['version'].Value })
        if ($named.Count -ne 1) {
            throw "THIRD-PARTY-NOTICES.txt must name the bundled .NET runtime exactly once in $($line.Key); found $($named.Count)."
        }
        if ($named[0] -cne $RuntimeVersion) {
            throw "THIRD-PARTY-NOTICES.txt names .NET runtime $($named[0]) in $($line.Key), but the publish bundles $RuntimeVersion. Regenerate the notices for the bundled runtime, or pin the SDK that bundles the runtime they name (#269)."
        }
    }
    $packagesRoot = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget/packages' }
    $pack = "Microsoft.NETCore.App.Runtime.win-x64 $RuntimeVersion"
    $packRoot = Join-Path $packagesRoot "microsoft.netcore.app.runtime.win-x64/$($RuntimeVersion.ToLowerInvariant())"
    $versionsPath = Join-Path $packRoot 'Microsoft.NETCore.App.versions.txt'
    $packNoticesPath = Join-Path $packRoot 'THIRD-PARTY-NOTICES.TXT'
    foreach ($path in @($versionsPath, $packNoticesPath)) {
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
            throw "The runtime pack $pack has no '$([IO.Path]::GetFileName($path))' at '$path'. The publish restores the pack into the NuGet global packages folder, NUGET_PACKAGES or ~/.nuget/packages."
        }
    }
    $packCommit = ([IO.File]::ReadAllText($versionsPath) -split '\r?\n')[0].Trim()
    if ($packCommit -cnotmatch '^[0-9a-f]{40}$') {
        throw "Line 1 of '$versionsPath' is not the runtime pack's source commit."
    }
    $entry = "its '.NET runtime <version>, bundled as the packs' entry"
    $commits = @([regex]::Matches($notices, '(?ms)^\.NET runtime \S+, bundled as the packs(?:(?!\n\r?\n).)*?commit\s+(?<commit>[0-9a-f]{40})\)') |
        ForEach-Object { $_.Groups['commit'].Value })
    if ($commits.Count -ne 1) {
        throw "THIRD-PARTY-NOTICES.txt must name the bundled .NET runtime's source commit exactly once in $entry; found $($commits.Count)."
    }
    if ($commits[0] -cne $packCommit) {
        throw "THIRD-PARTY-NOTICES.txt names source commit $($commits[0]) in $entry, but the runtime pack $pack was built from $packCommit. Regenerate the notices for the bundled runtime (#269)."
    }
    $text = $notices.Replace("`r`n", "`n")
    $heading = [regex]::Match($text, '(?m)^Reproduced from THIRD-PARTY-NOTICES\.TXT in the package\s+Microsoft\.NETCore\.App\.Runtime\.win-x64 \S+?\.\n\n')
    if (-not $heading.Success) {
        throw "THIRD-PARTY-NOTICES.txt must follow the reproduced runtime notices' heading with a blank line."
    }
    $packNotices = [IO.File]::ReadAllText($packNoticesPath).Replace("`r`n", "`n")
    if ($packNotices.EndsWith("`n`n")) { $packNotices = $packNotices.Substring(0, $packNotices.Length - 1) }
    if ($text.Substring($heading.Index + $heading.Length) -cne $packNotices) {
        throw "The runtime notices reproduced in THIRD-PARTY-NOTICES.txt differ from THIRD-PARTY-NOTICES.TXT in the runtime pack $pack at '$packNoticesPath'. Reproduce the pack's notices after the heading (#269)."
    }
}

# Stage records the runtime and, before the draft can be published, checks
# that the notices the release uploads name it; Verify checks only the draft
# and the staged assets, so it needs no publish folder. Every row (VF1): the
# runtime is the one every row record names. Rows mode does not check the
# notices: NT1 adds that check to each row's pack (release design 3.1, row 16),
# and RW2, which first calls this mode, needs NT1 first.
if ($rowsMode) {
    $runtimeVersion = $run.RuntimeVersion
} else {
    $runtimeVersion = if ($Mode -eq 'Stage') { Get-BundledRuntimeVersion $publishRoot } else { $null }
    if ($Mode -eq 'Stage') { Assert-NoticesNameRuntime (Join-Path $repoRoot 'THIRD-PARTY-NOTICES.txt') $runtimeVersion }
}
$release = Get-DraftRelease
$ExpectedReleaseId = [long] $release.databaseId
$remoteAssets = @(Get-RemoteAssets $ExpectedReleaseId)
foreach ($asset in $remoteAssets) {
    Assert-FileName $asset.name
    if ($asset.state -cne 'uploaded' -or [long] $asset.size -le 0) {
        throw "Asset '$($asset.name)' has not finished uploading or is empty."
    }
}
$remoteSnapshot = Get-AssetSnapshot $remoteAssets
$feedName = "releases.$Channel.json"

if ($Mode -eq 'Stage' -and $rowsMode) {
    if (Test-Path -LiteralPath $stageRoot) { throw 'The release asset staging directory must be fresh.' }
    Assert-RunNames $run.Names @($remoteAssets.name) 'row'
} elseif ($Mode -eq 'Stage') {
    if (Test-Path -LiteralPath $stageRoot) { throw 'The release asset staging directory must be fresh.' }
    $buildAssets = @(Get-Content -LiteralPath (Join-Path $releaseRoot "assets.$Channel.json") -Raw | ConvertFrom-Json)
    $buildNames = @($buildAssets | ForEach-Object { [string] $_.RelativeFileName })
    foreach ($name in $buildNames) { Assert-FileName $name }
    foreach ($pattern in @('*-full.nupkg', '*Setup.exe')) {
        if (@($buildNames | Where-Object { $_ -like $pattern }).Count -ne 1) {
            throw "Expected exactly one '$pattern' asset from this Velopack build."
        }
    }
    # The portable bundle is not built from v0.9.2 (#149); one here means the
    # pack step changed, and it is refused rather than published.
    if (@($buildNames | Where-Object { $_ -like '*Portable.zip' }).Count -ne 0) {
        throw "Expected no '*Portable.zip' asset from this Velopack build; the portable bundle is no longer released."
    }
    Assert-SameNames ($buildNames + $feedName) @($remoteAssets.name)
} else {
    if ($rowsMode) { Assert-RunNames (@($run.Names) + @($documents.Keys) + 'SHA256SUMS.txt') @($remoteAssets.name) 'row, feed or document' }
    $expectedFiles = @(Get-ChildItem -LiteralPath $stageRoot -File)
    Assert-SameNames @($expectedFiles.Name) @($remoteAssets.name)
    $notes = [IO.File]::ReadAllText($notesPath).Replace("`r`n", "`n").TrimEnd()
    if ($release.body.Replace("`r`n", "`n").TrimEnd() -cne $notes) {
        throw 'The draft release body differs from the exact versioned release notes.'
    }
}

if (Test-Path -LiteralPath $downloadRoot) { throw 'Each verification download directory must be fresh.' }
[void] [IO.Directory]::CreateDirectory($downloadRoot)
& gh release download $tag --repo $Repository --dir $downloadRoot
if ($LASTEXITCODE -ne 0) { throw 'Could not download every draft release asset.' }
$downloaded = @(Get-ChildItem -LiteralPath $downloadRoot -File)
Assert-SameNames @($remoteAssets.name) @($downloaded.Name)
foreach ($asset in $remoteAssets) {
    $file = Get-Item -LiteralPath (Join-Path $downloadRoot $asset.name)
    if ($file.Length -ne [long] $asset.size) { throw "Downloaded size mismatch for '$($asset.name)'." }
    $hash = Get-Hash $file.FullName
    # A missing server digest is not trusted as proof; downloaded bytes are
    # always compared with local files below. Check the digest when supplied.
    if ($null -ne $asset.PSObject.Properties['digest'] -and $asset.digest -and
        $asset.digest -cne "sha256:$hash") { throw "GitHub digest mismatch for '$($asset.name)'." }
}

if ($Mode -eq 'Stage' -and $rowsMode) {
    foreach ($row in $run.Rows) {
        # Each uploaded file has the size and SHA-256 its row's record gives;
        # the feed is the exception, since Velopack writes it again on upload.
        foreach ($file in @($row.Files | Where-Object Name -cne $row.Feed)) {
            $uploaded = Get-Item -LiteralPath (Join-Path $downloadRoot $file.Name)
            if ($uploaded.Length -ne $file.Bytes -or (Get-Hash $uploaded.FullName) -cne $file.Sha256) {
                throw "The uploaded '$($file.Name)' differs from the file row '$($row.Rid)' packed (its record gives $($file.Bytes) bytes and SHA-256 $($file.Sha256))."
            }
        }
        # The pack's own feed, beside its record, has the size and SHA-256 the
        # record gives the feed.
        $feedFile = @($row.Files | Where-Object Name -ceq $row.Feed)[0]
        $packFeedPath = Join-Path $packFolders[$row.Rid] 'releases' $row.Feed
        if (-not (Test-Path -LiteralPath $packFeedPath -PathType Leaf)) {
            throw "Row '$($row.Rid)''s own feed is not beside its record, at '$packFeedPath'."
        }
        if ((Get-Item -LiteralPath $packFeedPath).Length -ne $feedFile.Bytes -or (Get-Hash $packFeedPath) -cne $feedFile.Sha256) {
            throw "The feed beside row '$($row.Rid)''s record, '$packFeedPath', differs from the one its record gives ($($feedFile.Bytes) bytes, SHA-256 $($feedFile.Sha256))."
        }
        $packFeed = Get-Content -LiteralPath $packFeedPath -Raw | ConvertFrom-Json
        # The uploaded feed lists exactly the row's packages, each with this
        # run's package id and version and the record's size and SHA-256.
        $remoteFeed = Get-Content -LiteralPath (Join-Path $downloadRoot $row.Feed) -Raw | ConvertFrom-Json
        $entries = @(Get-JsonValue $remoteFeed 'Assets' | Where-Object { $null -ne $_ })
        $listed = @($entries | ForEach-Object { [string] (Get-JsonValue $_ 'FileName') } | Sort-Object)
        if (($listed -join ', ') -cne (@($row.Packages | Sort-Object) -join ', ')) {
            throw "The uploaded feed '$($row.Feed)' lists ($($listed -join ', ')), not row '$($row.Rid)''s packages ($(@($row.Packages | Sort-Object) -join ', '))."
        }
        foreach ($entry in $entries) {
            $name = [string] (Get-JsonValue $entry 'FileName')
            $file = @($row.Files | Where-Object Name -ceq $name)[0]
            $wanted = [ordered]@{
                PackageId = $row.PackId; Version = $run.Version
                Type = $(if ($name -cmatch '-full\.nupkg$') { 'Full' } else { 'Delta' })
                SHA256 = $file.Sha256; Size = [string] $file.Bytes
            }
            foreach ($field in $wanted.Keys) {
                $value = [string] (Get-JsonValue $entry $field)
                $same = if ($field -ceq 'SHA256') { $value -ieq $wanted[$field] } else { $value -ceq $wanted[$field] }
                if (-not $same) { throw "The uploaded feed '$($row.Feed)' gives '$name' the $field '$value', not '$($wanted[$field])'." }
            }
            # And every field (SHA1 and the notes too) is the pack's own
            # entry's, as for today's Windows row; earlier packages the pack's
            # feed may list are not compared.
            $own = @(Get-JsonValue $packFeed 'Assets' | Where-Object { $null -ne $_ -and [string] (Get-JsonValue $_ 'FileName') -ceq $name })
            if ($own.Count -ne 1) { throw "Row '$($row.Rid)''s own feed lists '$name' $($own.Count) times, not once." }
            $ownFields = @($own[0].PSObject.Properties.Name | Sort-Object)
            $uploadedFields = @($entry.PSObject.Properties.Name | Sort-Object)
            if (($ownFields -join ', ') -cne ($uploadedFields -join ', ')) {
                throw "The uploaded feed '$($row.Feed)' gives '$name' the fields ($($uploadedFields -join ', ')), not those of row '$($row.Rid)''s own feed ($($ownFields -join ', '))."
            }
            foreach ($property in $own[0].PSObject.Properties) {
                if ((ConvertTo-Json -InputObject $property.Value -Compress -Depth 10) -cne
                    (ConvertTo-Json -InputObject $entry.($property.Name) -Compress -Depth 10)) {
                    throw "The uploaded feed '$($row.Feed)' gives '$name' another $($property.Name) than row '$($row.Rid)''s own feed."
                }
            }
        }
    }
    # Every file is now checked against its row's record, the feeds against
    # the records' packages and the packs' own feeds; the uploaded bytes are
    # staged, so the public checksums describe what the draft holds.
    [void] [IO.Directory]::CreateDirectory($stageRoot)
    foreach ($name in $run.Names) {
        Copy-Item -LiteralPath (Join-Path $downloadRoot $name) -Destination (Join-Path $stageRoot $name)
    }
    Complete-Stage
} elseif ($Mode -eq 'Stage') {
    foreach ($name in $buildNames) {
        if ((Get-Hash (Join-Path $downloadRoot $name)) -cne (Get-Hash (Join-Path $releaseRoot $name))) {
            throw "The uploaded '$name' differs from the local build."
        }
    }
    # Compare all feed fields with the locally generated package entries,
    # independent of order/JSON whitespace. Prior download seeds are excluded.
    $localFeed = Get-Content -LiteralPath (Join-Path $releaseRoot $feedName) -Raw | ConvertFrom-Json
    $remoteFeed = Get-Content -LiteralPath (Join-Path $downloadRoot $feedName) -Raw | ConvertFrom-Json
    $packageNames = @($buildNames | Where-Object { $_ -like '*.nupkg' })
    Assert-SameNames $packageNames @($remoteFeed.Assets.FileName)
    foreach ($name in $packageNames) {
        $local = @($localFeed.Assets | Where-Object { $_.FileName -ceq $name })
        $remote = @($remoteFeed.Assets | Where-Object { $_.FileName -ceq $name })
        if ($local.Count -ne 1 -or $remote.Count -ne 1) { throw "Ambiguous package feed entry '$name'." }
        $local = $local[0]
        $remote = $remote[0]
        $packagePath = Join-Path $releaseRoot $name
        $expectedType = if ($name -cmatch '-full\.nupkg$') { 'Full' }
            elseif ($name -cmatch '-delta\.nupkg$') { 'Delta' }
            else { throw "Invalid local package metadata for '$name': unrecognized package suffix." }
        $buildEntry = @($buildAssets | Where-Object { $_.RelativeFileName -ceq $name })
        if ($local.PackageId -cne 'JUhalt.PaperRouteTracker' -or $local.Version -cne $Version -or
            $local.SHA256 -ine (Get-Hash $packagePath) -or
            [long] $local.Size -ne (Get-Item -LiteralPath $packagePath).Length -or
            $buildEntry.Count -ne 1 -or $buildEntry[0].Type -cne $expectedType -or
            $local.Type -cne $expectedType) { throw "Invalid local package metadata for '$name'." }
        Assert-SameNames @($local.PSObject.Properties.Name) @($remote.PSObject.Properties.Name)
        foreach ($property in $local.PSObject.Properties) {
            if ((ConvertTo-Json -InputObject $property.Value -Compress -Depth 10) -cne
                (ConvertTo-Json -InputObject $remote.($property.Name) -Compress -Depth 10)) {
                throw "Uploaded feed field '$($property.Name)' differs for '$name'."
            }
        }
    }
    [void] [IO.Directory]::CreateDirectory($stageRoot)
    foreach ($name in $buildNames) {
        Copy-Item -LiteralPath (Join-Path $releaseRoot $name) -Destination (Join-Path $stageRoot $name)
    }
    # This feed is now semantically verified against local package bytes. Keep
    # its actual uploaded bytes so the public checksum describes the real feed.
    Copy-Item -LiteralPath (Join-Path $downloadRoot $feedName) -Destination (Join-Path $stageRoot $feedName)
    Complete-Stage
} else {
    foreach ($file in $expectedFiles) {
        $hash = Get-Hash $file.FullName
        if ((Get-Hash (Join-Path $downloadRoot $file.Name)) -cne $hash) {
            throw "Final uploaded asset '$($file.Name)' differs from the verified local asset."
        }
        Write-Host "$hash  $($file.Name)"
    }
    $checksumLines = @(Get-ChecksumLines (Join-Path $downloadRoot 'SHA256SUMS.txt'))
    if ($rowsMode) { Assert-ChecksumLines $checksumLines @($expectedFiles | Where-Object Name -cne 'SHA256SUMS.txt') }
    $expectedLines = @($expectedFiles | Where-Object Name -cne 'SHA256SUMS.txt' | Sort-Object Name | ForEach-Object {
        '{0}  {1}' -f (Get-Hash $_.FullName), $_.Name
    })
    if (($checksumLines -join "`n") -cne ($expectedLines -join "`n")) {
        throw 'SHA256SUMS.txt does not cover exactly the verified release assets.'
    }
}

$after = Get-DraftRelease
$afterAssets = @(Get-RemoteAssets $ExpectedReleaseId)
if ($after.body -cne $release.body -or (Get-AssetSnapshot $afterAssets) -cne $remoteSnapshot) {
    throw 'The draft changed during verification; publication must stop.'
}
$evidence = [ordered]@{
    Tag = $tag; ReleaseId = $ExpectedReleaseId; Draft = $true; RuntimeVersion = $runtimeVersion
    VerifiedAtUtc = [DateTime]::UtcNow.ToString('o'); Assets = ($remoteSnapshot | ConvertFrom-Json)
}
if ($rowsMode) {
    $evidence.ReleaseName = $releaseName
    $evidence.Identity = $Identity
    $evidence.PackId = $run.PackId
    $evidence.Version = $run.Version
    $evidence.Rows = @($run.Rows | ForEach-Object { [ordered]@{ Rid = $_.Rid; Channel = $_.Channel; PackId = $_.PackId; Files = @($_.Files.Name) } })
}
[IO.File]::WriteAllText((Join-Path $evidenceRoot "$Mode-verification.json"),
    (ConvertTo-Json -Depth 6 -InputObject $evidence), $utf8)
if ($rowsMode) {
    Write-Host "$Mode verification passed for draft $tag ($ExpectedReleaseId): $($run.Rows.Count) rows, $(@($run.Rows | ForEach-Object Channel) -join ', '), $($remoteAssets.Count) assets."
} else {
    Write-Host "$Mode verification passed for draft $tag ($ExpectedReleaseId)."
}
