#requires -Version 7.2
<#
.SYNOPSIS
Refuse a tag that would push a channel's newest Stable release out of the window an installed copy reads.
.DESCRIPTION
An installed copy of PaperRoute (Velopack 1.2.161) asks GitHub for one page
of ten releases and nothing more, without a token, so drafts are not on it.
A Stable copy then drops the pre-releases of that page, reads the feed file
releases.<channel>.json of each release that is left, and is offered the
highest version among them. Those ten releases, in GitHub's own order, are
the window.

A channel's newest Stable release is therefore the published Stable release
with the highest version that carries the channel's feed, wherever GitHub
lists it: a 1.0.x patch published after v1.1.0 comes first in the list, but
v1.1.0 stays the newest (RW2A settles WG1's open point this way). A new
release takes the first place of the window, so every release on it moves
down by one. For each Stable channel of packaging/release-matrix.json that
has a published Stable release, its newest Stable release must therefore be
among the first nine today. The new release itself becomes that channel's
newest when it is a Stable release, carries the channel's row and has a
higher version than every published Stable release carrying that feed. A
Preview release, a patch on an older line, or a patch that carries only some
rows, pushes the other releases down. Preview feeds are not guarded. A
channel with no published Stable release yet has nothing to lose and passes.

Finding the highest version takes every release, not only the first page,
so the script reads every page (online) or needs -Complete (offline).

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
"gh api --paginate" lists them, with -Complete. Drafts are left out before
the window is counted, as a read without a token leaves them out. Without
it, the script reads every page from -Repository as Velopack reads the
first, without a token.
.PARAMETER Complete
Says that -Release holds every release. The highest version may be on a
later page, so ten or more published releases without -Complete are refused.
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

# The request Velopack's GithubSource makes, with its Accept header and no
# Authorization header, a hundred releases to a page: the first ten of the
# list are the page of ten it reads.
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
# The place in the list (from 1) of the published Stable release with the
# highest version that carries the channel's feed; 0 when there is none.
function Find-NewestStable([object[]] $List, [string] $Channel) {
    $best = 0
    $bestVersion = $null
    for ($i = 0; $i -lt $List.Count; $i++) {
        if ([bool] $List[$i].prerelease -or -not (Test-CarriesFeed $List[$i] $Channel)) { continue }
        $candidate = ([string] $List[$i].tag_name) -creplace '^v', ''
        if ($null -eq $bestVersion -or (Compare-ReleaseVersion -Left $candidate -Right $bestVersion) -gt 0) {
            $best = $i + 1
            $bestVersion = $candidate
        }
    }
    return $best
}

$readOnline = -not $PSBoundParameters.ContainsKey('Release')
if ($readOnline) {
    if ([string]::IsNullOrEmpty($Repository)) { throw 'Give -Repository or -Release.' }
    $all = [Collections.Generic.List[object]]::new()
    for ($page = 1; ; $page++) {
        $more = Read-ReleasePage 100 $page
        $all.AddRange([object[]] @($more))
        if ($more.Count -lt 100) { break }
    }
    $Release = $all.ToArray()
}
$published = @($Release | Where-Object { $null -ne $_ -and -not [bool] $_.draft })
if (-not $readOnline -and -not $Complete -and $published.Count -ge $windowSize) {
    # A list given by hand may be the first page only, and the highest
    # version of a channel may be on a later one.
    throw 'The releases given may be the first page only, and a channel''s newest Stable release is its highest version, which may be on a later page. Give every release (gh api --paginate) with -Complete, or use -Repository.'
}
$refusals = [Collections.Generic.List[string]]::new()

foreach ($row in $matrix.rows) {
    $channel = [string] $row.stable
    $position = Find-NewestStable $published $channel
    $newest = if ($position -gt 0) { [string] $published[$position - 1].tag_name } else { '' }
    if ($track -eq 'stable' -and $carried -ccontains $channel -and
        ($position -eq 0 -or (Compare-ReleaseVersion -Left $Version -Right ($newest -creplace '^v', '')) -gt 0)) {
        "${channel}: the new release v$Version carries this feed and becomes its newest Stable release."
        continue
    }
    if ($position -eq 0) {
        "${channel}: no published Stable release yet; nothing to guard."
        continue
    }
    if ($position -ge $windowSize) {
        $refusals.Add("Publishing this tag would leave $channel's newest Stable release outside the ten releases an installed copy reads; installed Stable copies would then be offered nothing. Publish a Stable release first.")
        if ($position -gt $windowSize) { "${channel}: newest Stable release $newest at place $position of the list is already off the page; refused." }
        else { "${channel}: newest Stable release $newest at place $position of the page; the new release would push it off; refused." }
        continue
    }
    "${channel}: newest Stable release $newest at place $position of the page; $($windowSize - $position) more release(s) without this feed may be published, this one included."
}

if ($refusals.Count -gt 0) { throw ($refusals -join ' ') }
