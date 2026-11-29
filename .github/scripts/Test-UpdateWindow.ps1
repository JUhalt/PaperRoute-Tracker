#requires -Version 7.2
<#
.SYNOPSIS
Refuse a tag that would push a channel's newest Stable release out of the window an installed copy reads.
.DESCRIPTION
An installed copy of PaperRoute (Velopack 1.2.161) asks GitHub for one page
of ten releases and nothing more, without a token, so drafts are not on it.
A Stable copy then drops the pre-releases of that page and reads the feed
file releases.<channel>.json of each release that is left. Those ten
releases, in GitHub's own order, are the window.

A new release takes the first place of the window, so every release on it
moves down by one. For each Stable channel of packaging/release-matrix.json
that has a published Stable release, the newest Stable release carrying that
channel's feed must therefore be among the first nine today. The new release
itself is that channel's newest when it is a Stable release and carries the
channel's row. A Preview release, or a patch that carries only some rows,
pushes the other channels down. Preview feeds are not guarded. A channel
with no published Stable release yet has nothing to lose and passes.

Prints one line per Stable channel and refuses (throws) with one sentence
per channel that would be left out.
.PARAMETER Version
The version of the tag to publish, without its "v": 1.1.0 or 1.1.0-preview.1.
.PARAMETER Rid
The rows whose feeds the new release carries. Without it, every row of the
matrix: a release from master carries them all.
.PARAMETER Release
GitHub release objects (tag_name, draft, prerelease, assets with name), in
the order the releases API lists them. Give every release, as
"gh api --paginate" lists them, not only the first page. Drafts are left out
before the window is counted, as a read without a token leaves them out.
Releases after the first ten only show whether a channel has a published
Stable release at all. Without it, the script reads the page from
-Repository as Velopack does, without a token.
.PARAMETER Complete
Says that -Release holds every release. A channel missing from the first ten
may have been pushed off already, or may have no Stable release yet. Only a
full list tells them apart, so without -Complete such a channel is refused
when ten or more published releases are given.
.EXAMPLE
./.github/scripts/Test-UpdateWindow.ps1 -Version 1.1.0-preview.1 -Repository JUhalt/PaperRoute-Tracker
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Version,
    [string[]] $Rid,
    [ValidatePattern('^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$')] [string] $Repository,
    [object[]] $Release,
    [switch] $Complete
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReleaseRules.psm1') -Force

$windowSize = 10
$matrix = Read-ReleaseMatrix
$track = Get-ReleaseTrack -Version $Version
if (-not $PSBoundParameters.ContainsKey('Rid')) { $Rid = @($matrix.rows | ForEach-Object { [string] $_.rid }) }
$carried = @($Rid | ForEach-Object { Get-ReleaseChannel -Matrix $matrix -Rid $_ -Track $track })

# The same request Velopack's GithubSource makes: page one of ten, with its
# Accept header and no Authorization header.
function Read-ReleasePage([int] $PerPage, [int] $Page) {
    $uri = "https://api.github.com/repos/$Repository/releases?per_page=$PerPage&page=$Page"
    $headers = @{ 'Accept' = 'application/vnd.github.v3+json'; 'User-Agent' = 'release-window-check' }
    try { return @(Invoke-RestMethod -Uri $uri -Headers $headers -TimeoutSec 60) }
    catch { throw "Cannot read the releases of ${Repository}: $($_.Exception.Message)" }
}
function Test-CarriesFeed([object] $Item, [string] $Channel) {
    if ($null -eq $Item.PSObject.Properties['assets']) { return $false }
    $feed = "releases.$Channel.json"
    return @($Item.assets | Where-Object { [string] $_.name -ieq $feed }).Count -gt 0
}
function Find-NewestStable([object[]] $List, [string] $Channel) {
    for ($i = 0; $i -lt $List.Count; $i++) {
        if (-not [bool] $List[$i].prerelease -and (Test-CarriesFeed $List[$i] $Channel)) { return $i + 1 }
    }
    return 0
}

$readOnline = -not $PSBoundParameters.ContainsKey('Release')
if ($readOnline) {
    if ([string]::IsNullOrEmpty($Repository)) { throw 'Give -Repository or -Release.' }
    $Release = Read-ReleasePage $windowSize 1
}
$published = @($Release | Where-Object { $null -ne $_ -and -not [bool] $_.draft })
$window = @($published | Select-Object -First $windowSize)
$refusals = [Collections.Generic.List[string]]::new()
$allReleases = $null

foreach ($row in $matrix.rows) {
    $channel = [string] $row.stable
    if ($track -eq 'stable' -and $carried -ccontains $channel) {
        "${channel}: the new release v$Version carries this feed and becomes its newest Stable release."
        continue
    }
    $position = Find-NewestStable $window $channel
    if ($position -eq 0) {
        # Not on the page: either no Stable release yet, or already pushed out.
        # Only then are the later releases read, a hundred to a page.
        if ($readOnline -and $published.Count -ge $windowSize -and $null -eq $allReleases) {
            $allReleases = [Collections.Generic.List[object]]::new()
            for ($page = 1; ; $page++) {
                $more = Read-ReleasePage 100 $page
                $allReleases.AddRange([object[]] @($more | Where-Object { -not [bool] $_.draft }))
                if ($more.Count -lt 100) { break }
            }
        }
        $all = if ($null -ne $allReleases) { @($allReleases) } else { $published }
        if ((Find-NewestStable $all $channel) -eq 0) {
            # A list given by hand may be the first page only. Then a channel
            # already pushed off would look like one with nothing to guard.
            if (-not $readOnline -and -not $Complete -and $published.Count -ge $windowSize) {
                throw "$channel is not among the releases given. Give every release (gh api --paginate) with -Complete, or use -Repository."
            }
            "${channel}: no published Stable release yet; nothing to guard."
            continue
        }
    }
    if ($position -eq 0 -or $position -ge $windowSize) {
        $refusals.Add("Publishing this tag would leave $channel's newest Stable release outside the ten releases an installed copy reads; installed Stable copies would then be offered nothing. Publish a Stable release first.")
        if ($position -eq 0) { "${channel}: newest Stable release is already off the page; refused." }
        else { "${channel}: newest Stable release $($window[$position - 1].tag_name) at place $position of the page; the new release would push it off; refused." }
        continue
    }
    "${channel}: newest Stable release $($window[$position - 1].tag_name) at place $position of the page; $($windowSize - $position) more release(s) without this feed may be published, this one included."
}

if ($refusals.Count -gt 0) { throw ($refusals -join ' ') }
