#requires -Version 7.2
<#
.SYNOPSIS
Test the judging part of .github/scripts/Test-AppImageStart.ps1 (build 6 / A1)
over canned records, away from Linux and macOS.
.EXAMPLE
pwsh -NoProfile -File .\ManualCertification\Test-AppImageStartRecords.ps1
.NOTES
Builds nothing and starts no program. It dot-sources Test-AppImageStart.ps1
and checks: the words the records must hold are read from the program's
source (RelaunchTarget, StartCheck, WindowCheck, ShellViewModel), and a
constant defined twice is refused; the example's title as xdotool's pattern;
the packed program taken from a row record, never guessed (one AppImage, the
mounted or extracted run, the Mac bundle by its title, and the refusals);
and the verdict over canned records: a pass on Linux and on macOS, a record
from "process path", a missing replacement record, a wrong title, a non-zero
exit, a window xdotool did not see, each field rule of every record on its
own wrong value (one row each, so a rule taken out of the judge fails its
row), and the extracted fallback with and
without APPIMAGE naming the AppImage. It also reads build.yml as text: the
report-only Mac step and this self-test's own step. Only a CI run on Ubuntu
and on the Macs shows the packed program itself starting.
-Workflow takes another file, to show that the text checks fail on a bad copy.
#>
[CmdletBinding()]
param(
    [string] $Workflow
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# Dot-sourced first: its parameters (RepoRoot among them) are set here too.
$script = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..' '.github' 'scripts' 'Test-AppImageStart.ps1'))
. $script
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not $Workflow) { $Workflow = Join-Path $repoRoot '.github/workflows/build.yml' }
$results = [Collections.Generic.List[object]]::new()
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('appimage-start-records-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
Write-Host "PowerShell $($PSVersionTable.PSVersion) on $([Runtime.InteropServices.RuntimeInformation]::OSDescription); the script: $script; the workflow: $Workflow"

function Add-Result([string] $Name, [bool] $Passed, [string] $Detail) {
    $results.Add([pscustomobject] @{ Case = $Name; Passed = $Passed; Detail = $Detail })
    Write-Host ('{0}  {1}{2}' -f $(if ($Passed) { 'PASS' } else { 'FAIL' }), $Name, $(if ($Passed) { '' } else { " ($Detail)" }))
}
function Test-Case([string] $Name, [scriptblock] $Body) {
    try {
        $detail = & $Body
        Add-Result $Name (-not $detail) "$detail"
    }
    catch { Add-Result $Name $false "threw: $($_.Exception.Message)" }
}

$expect = Get-StartExpectations $repoRoot
$appImage = 'JUhalt.PaperRouteTracker.Rehearsal-linux-x64-preview.AppImage'

# Writes one canned run into a new folder: every record as a pass would leave
# it, then the changes (a record's field set, or a record removed with $null).
function New-CannedRun([string] $System, [hashtable] $Changes = @{}) {
    $folder = Join-Path $scratch ([Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $folder | Out-Null
    $source = if ($System -ceq 'Linux') { $expect.AppImage } else { $expect.AppBundle }
    $program = if ($System -ceq 'Linux') { $appImage } else { 'PaperRouteTracker' }
    $records = [ordered] @{
        'restart.json' = [ordered] @{ mode = $expect.StartCheckMode; formatVersion = 1; action = 'restart'; state = $expect.HandedOver; dataRoot = '~/x'; startedFrom = $source; program = $program; notice = $null; whyNot = $null }
        ('restart' + $expect.ReplacementSuffix) = [ordered] @{ mode = $expect.StartCheckMode; formatVersion = 1; action = 'restart'; state = $expect.Ended; dataRoot = '~/x'; endedBy = 'sigterm'; restartedBy = 4100; processId = 4200; startedFrom = $source; program = $program }
    }
    if ($System -ceq 'Linux') {
        foreach ($action in 'example', 'example-window') {
            $records["$action.json"] = [ordered] @{ mode = $expect.StartCheckMode; formatVersion = 1; action = $action; state = $expect.Ended; dataRoot = '~/x'; startedFrom = $source; program = $program
                arguments = '--example --self-check'; started = $true; whyNot = $null; exitCode = 0; stoppedAfterLimit = $false; windowRecord = $(if ($action -ceq 'example-window') { 'example-window' + $expect.WindowSuffix }) }
        }
        $records['example-window' + $expect.WindowSuffix] = [ordered] @{ mode = $expect.WindowCheckMode; formatVersion = 1; title = $expect.ExampleTitle; startedFrom = $source; firstRender = $true; manuscripts = 12; sessionFolder = 'PaperRoute-Example-1'; error = $null }
    }
    foreach ($key in $Changes.Keys) {
        $file, $field = $key -split '\|', 2
        if ($null -eq $field) { $records.Remove($file); continue }
        $records[$file][$field] = $Changes[$key]
    }
    foreach ($file in $records.Keys) { $records[$file] | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $folder $file) -Encoding utf8NoBOM }
    return $folder
}

$passCodes = @{ restart = 0; example = 0; 'example-window' = 0 }
function Get-Verdict([string] $System, [hashtable] $Changes = @{}, [string] $Run = 'mounted', [hashtable] $ExitCodes = $passCodes, [bool] $WindowSeen = $true) {
    $folder = New-CannedRun $System $Changes
    $program = if ($System -ceq 'Linux') { $appImage } else { 'PaperRouteTracker' }
    return Test-StartRecords -Folder $folder -System $System -Expect $expect -Program $program -Run $Run -ExitCodes $ExitCodes -WindowSeen $WindowSeen
}
# '' when the verdict failed with exactly one failure that contains each of
# the words, else what is wrong.
function Test-OneFailure([object] $Verdict, [string[]] $Words) {
    if (@($Verdict.Failures).Count -ne 1) { return "$(@($Verdict.Failures).Count) failures, not one: $($Verdict.Failures -join ' | ')" }
    $missing = @($Words | Where-Object { -not $Verdict.Failures[0].Contains($_, [StringComparison]::Ordinal) })
    if ($missing.Count -gt 0) { return "the failure '$($Verdict.Failures[0])' does not say '$($missing -join "', '")'" }
}

# --- the expected words, from the source
Test-Case 'source: the forms, states, suffixes and the title are read from the program' {
    $wrong = foreach ($name in 'AppImage', 'AppBundle', 'ProcessPath', 'StartCheckMode', 'WindowCheckMode', 'HandedOver', 'Ended', 'ReplacementSuffix', 'WindowSuffix', 'ExampleTitle') {
        if (-not $expect.$name) { "$name is empty" }
    }
    if (@($expect.AppImage, $expect.AppBundle, $expect.ProcessPath | Select-Object -Unique).Count -ne 3) { $wrong += 'the three forms are not three different words' }
    if (-not $expect.ReplacementSuffix.EndsWith('.json') -or -not $expect.WindowSuffix.EndsWith('.json')) { $wrong += 'a record suffix does not end in .json' }
    $wrong -join '; '
}
Test-Case 'source: a constant defined twice, or not at all, is refused' {
    $file = Join-Path $scratch 'Twice.cs'
    Set-Content -LiteralPath $file -Value "public const string FromAppImage = `"A`";`npublic const string FromAppImage = `"B`";"
    $wrong = @()
    try { Get-SourceConstant $file 'FromAppImage' | Out-Null; $wrong += 'twice: no error' } catch { if ($_.Exception.Message -notlike '*2 times, not once*') { $wrong += "twice: $($_.Exception.Message)" } }
    try { Get-SourceConstant $file 'FromAppBundle' | Out-Null; $wrong += 'missing: no error' } catch { if ($_.Exception.Message -notlike '*0 times, not once*') { $wrong += "missing: $($_.Exception.Message)" } }
    $wrong -join '; '
}

# --- xdotool's pattern
Test-Case 'pattern: the title matches itself only, as a POSIX pattern' {
    $wrong = @()
    if ((ConvertTo-PosixPattern 'a.b (c)*') -cne '^a\.b \(c\)\*$') { $wrong += "special characters: $(ConvertTo-PosixPattern 'a.b (c)*')" }
    $pattern = ConvertTo-PosixPattern $expect.ExampleTitle
    if ($expect.ExampleTitle -notmatch $pattern) { $wrong += "the title does not match its own pattern $pattern" }
    if (($expect.ExampleTitle + ' (2)') -match $pattern) { $wrong += 'a longer title matches' }
    $wrong -join '; '
}

# --- the packed program, from the row record
function New-PackedRow([string] $Name, [object] $Record, [string[]] $AlsoRecords = @()) {
    $folder = Join-Path $scratch $Name
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
    $Record | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $folder "row-$($Record.row).json")
    foreach ($other in $AlsoRecords) { '{}' | Set-Content -LiteralPath (Join-Path $folder $other) }
    return $folder
}
function New-LinuxRow([hashtable] $Change = @{}) {
    $record = [ordered] @{ row = 'linux-x64'; system = 'Linux'; title = 'PaperRoute Tracker Rehearsal'; version = '1.1.0-ci.7'; program = 'PaperRouteTracker'; passed = $true; failedStep = $null
        files = @([ordered] @{ name = $appImage; bytes = 1; sha256 = 'ab' }, [ordered] @{ name = 'JUhalt.PaperRouteTracker.Rehearsal-1.1.0-ci.7-linux-x64-preview-full.nupkg'; bytes = 1; sha256 = 'cd' }, [ordered] @{ name = 'releases.linux-x64-preview.json'; bytes = 1; sha256 = 'ef' })
        packedStart = [ordered] @{ appImageRun = 'mounted through FUSE' } }
    foreach ($key in $Change.Keys) { $record[$key] = $Change[$key] }
    return $record
}
Test-Case 'row: the AppImage is the one the record lists, mounted or extracted' {
    $wrong = @()
    $folder = New-PackedRow 'linux-mounted' (New-LinuxRow)
    $packed = Get-PackedProgram $folder
    if ($packed.File -cne (Join-Path $folder 'releases' $appImage)) { $wrong += "file $($packed.File)" }
    if ($packed.Expected -cne $appImage -or $packed.Run -cne 'mounted' -or $packed.Sha256 -cne 'ab' -or $packed.Program -cne 'PaperRouteTracker') { $wrong += "expected '$($packed.Expected)', run '$($packed.Run)', sha256 '$($packed.Sha256)', program '$($packed.Program)'" }
    $extracted = Get-PackedProgram (New-PackedRow 'linux-extracted' (New-LinuxRow @{ packedStart = [ordered] @{ appImageRun = 'extracted (APPIMAGE_EXTRACT_AND_RUN=1): the host could not mount it' } }))
    if ($extracted.Run -cne 'extracted') { $wrong += "an extracted run reads as '$($extracted.Run)'" }
    $wrong -join '; '
}
Test-Case 'row: no guess when the record does not name one AppImage, did not pass, or is not alone' {
    $two = New-LinuxRow
    $two.files = @($two.files) + @([ordered] @{ name = 'Other.AppImage'; bytes = 1; sha256 = 'aa' })
    $none = New-LinuxRow
    $none.files = @($none.files | Select-Object -Skip 1)
    $cases = [ordered] @{
        'two AppImages'     = @((New-PackedRow 'linux-two' $two), '*lists 2 AppImage files, not one*')
        'no AppImage'       = @((New-PackedRow 'linux-none' $none), '*lists 0 AppImage files, not one*')
        'a failed pack'     = @((New-PackedRow 'linux-failed' (New-LinuxRow @{ passed = $false; failedStep = 'packed start with a window' })), '*did not pass*packed start with a window*')
        'two records'       = @((New-PackedRow 'linux-records' (New-LinuxRow) @('row-osx-x64.json')), '*holds 2 row records*')
        'an unknown run'    = @((New-PackedRow 'linux-run' (New-LinuxRow @{ packedStart = [ordered] @{ appImageRun = 'perhaps' } })), '*does not say how the AppImage ran*')
        'a Windows row'     = @((New-PackedRow 'windows' (New-LinuxRow @{ row = 'win-x64'; system = 'Windows' })), '*is for the system ''Windows''*')
        'no folder'         = @((Join-Path $scratch 'nowhere'), '*no packed row*')
    }
    $wrong = foreach ($name in $cases.Keys) {
        try { Get-PackedProgram $cases[$name][0] | Out-Null; "$name`: no error" }
        catch { if ($_.Exception.Message -notlike $cases[$name][1]) { "$name`: $($_.Exception.Message)" } }
    }
    $wrong -join '; '
}
Test-Case 'row: on macOS the bundle unpacked from the zip, by the record''s title' {
    $folder = New-PackedRow 'osx-arm64' (New-LinuxRow @{ row = 'osx-arm64'; system = 'macOS'; files = @([ordered] @{ name = 'x-Portable.zip'; bytes = 1; sha256 = 'ab' }); packedStart = [ordered] @{} })
    $packed = Get-PackedProgram $folder
    $bundle = Join-Path $folder 'bundle' 'PaperRoute Tracker Rehearsal.app'
    $wrong = @()
    if ($packed.Bundle -cne $bundle) { $wrong += "bundle $($packed.Bundle)" }
    if ($packed.File -cne (Join-Path $bundle 'Contents' 'MacOS' 'PaperRouteTracker')) { $wrong += "program $($packed.File)" }
    if ($packed.Expected -cne 'PaperRouteTracker' -or $packed.Run -cne 'bundle') { $wrong += "expected '$($packed.Expected)', run '$($packed.Run)'" }
    $wrong -join '; '
}

# --- the verdict over canned records
Test-Case 'verdict: every record from the AppImage, with exit code 0, passes on Linux' {
    $verdict = Get-Verdict 'Linux'
    if (@($verdict.Failures).Count -gt 0) { return "failures: $($verdict.Failures -join ' | ')" }
    if (-not (@($verdict.Facts) -match "startedFrom '$([regex]::Escape($expect.AppImage))'")) { 'the facts do not quote startedFrom' }
}
Test-Case 'verdict: a record from "process path" fails and says so' {
    Test-OneFailure (Get-Verdict 'Linux' @{ 'restart.json|startedFrom' = $expect.ProcessPath }) @('restart.json', "startedFrom '$($expect.ProcessPath)'", "not '$($expect.AppImage)'")
}
Test-Case 'verdict: a replacement that says "process path" fails' {
    Test-OneFailure (Get-Verdict 'Linux' @{ ('restart' + $expect.ReplacementSuffix + '|startedFrom') = $expect.ProcessPath }) @(('restart' + $expect.ReplacementSuffix), "startedFrom '$($expect.ProcessPath)'")
}
Test-Case 'verdict: a record that names another program fails' {
    Test-OneFailure (Get-Verdict 'Linux' @{ 'example.json|program' = 'PaperRoute.Desktop' }) @('example.json', "program 'PaperRoute.Desktop'", $appImage)
}
Test-Case 'verdict: a missing replacement record fails' {
    Test-OneFailure (Get-Verdict 'Linux' @{ ('restart' + $expect.ReplacementSuffix) = $null }) @(('restart' + $expect.ReplacementSuffix), 'is missing')
}
Test-Case 'verdict: a window with another title fails' {
    Test-OneFailure (Get-Verdict 'Linux' @{ ('example-window' + $expect.WindowSuffix + '|title') = 'PaperRoute Tracker' }) @('title', "'PaperRoute Tracker'", $expect.ExampleTitle)
}
Test-Case 'verdict: a non-zero exit fails, from the copy and from the example''s record' {
    $wrong = @()
    $copy = Test-OneFailure (Get-Verdict 'Linux' @{} 'mounted' @{ restart = 0; example = 1; 'example-window' = 0 }) @('example', 'exit code 1')
    if ($copy) { $wrong += "the copy's code: $copy" }
    $child = Test-OneFailure (Get-Verdict 'Linux' @{ 'example-window.json|exitCode' = 3 }) @('example-window.json', 'exitCode', "'3'")
    if ($child) { $wrong += "the example's code: $child" }
    $stopped = Get-Verdict 'Linux' @{} 'mounted' @{ restart = 0; example = 0 }
    if (-not (@($stopped.Failures) -like '*example-window copy did not end*')) { $wrong += 'a copy stopped at its limit passes' }
    $wrong -join '; '
}
Test-Case 'verdict: a window xdotool did not see fails, though its record is right' {
    Test-OneFailure (Get-Verdict 'Linux' @{} 'mounted' $passCodes $false) @('xdotool did not see', $expect.ExampleTitle)
}
Test-Case 'verdict: a restart that did not hand over fails' {
    Test-OneFailure (Get-Verdict 'Linux' @{ 'restart.json|state' = 'restart failed' }) @('restart.json', "state 'restart failed'")
}
# One row per rule of the judge on a record's field: the system, the record,
# the field, the wrong value, and the words its one failure must hold. A rule
# taken out of Test-StartRecords leaves its row with no failure.
Test-Case 'verdict: each field rule of every record fails on its own wrong value' {
    $replacement = 'restart' + $expect.ReplacementSuffix
    $window = 'example-window' + $expect.WindowSuffix
    $rows = @(
        , @('Linux', 'restart.json', 'mode', 'x', @("mode 'x'"))
        , @('Linux', 'restart.json', 'action', 'example', @("action 'example'"))
        , @('Linux', 'restart.json', 'whyNot', 'x', @("whyNot 'x'"))
        , @('Linux', $replacement, 'mode', 'x', @("mode 'x'"))
        , @('Linux', $replacement, 'action', 'example', @("action 'example'"))
        , @('Linux', $replacement, 'state', 'holding', @("state 'holding'", $expect.Ended))
        , @('Linux', $replacement, 'restartedBy', $null, @('restartedBy'))
        , @('Linux', $replacement, 'processId', $null, @('processId'))
        , @('Linux', $replacement, 'processId', 0, @("processId", "'0'"))
        , @('macOS', $replacement, 'state', 'holding', @("state 'holding'", $expect.Ended))
        , @('macOS', 'restart.json', 'mode', $expect.WindowCheckMode, @("mode '$($expect.WindowCheckMode)'"))
        , @('Linux', $window, 'mode', $expect.StartCheckMode, @("mode '$($expect.StartCheckMode)'", $expect.WindowCheckMode))
        , @('Linux', $window, 'firstRender', $false, @("firstRender 'False'"))
        , @('Linux', $window, 'error', 'x', @("error 'x'"))
    )
    foreach ($action in 'example', 'example-window') {
        $other = if ($action -ceq 'example') { 'example-window' } else { 'example' }
        $rows += , @('Linux', "$action.json", 'mode', $expect.WindowCheckMode, @("mode '$($expect.WindowCheckMode)'"))
        $rows += , @('Linux', "$action.json", 'action', $other, @("action '$other'"))
        $rows += , @('Linux', "$action.json", 'state', 'holding', @("state 'holding'"))
        $rows += , @('Linux', "$action.json", 'started', $false, @("started 'False'"))
        $rows += , @('Linux', "$action.json", 'exitCode', 3, @("exitCode '3'"))
        $rows += , @('Linux', "$action.json", 'stoppedAfterLimit', $true, @("stoppedAfterLimit 'True'"))
    }
    $wrong = foreach ($row in $rows) {
        $system, $file, $field, $value, $words = $row
        $run = if ($system -ceq 'Linux') { 'mounted' } else { 'bundle' }
        $codes = if ($system -ceq 'Linux') { $passCodes } else { @{ restart = 0 } }
        $one = Test-OneFailure (Get-Verdict $system @{ "$file|$field" = $value } $run $codes) (@($file) + $words)
        if ($one) { "$system $file $field '$value': $one" }
    }
    Write-Host "  ($($rows.Count) field rules, each with its own wrong value)"
    $wrong -join '; '
}
Test-Case 'verdict: extracted, with APPIMAGE naming the AppImage, passes and says it ran extracted' {
    $verdict = Get-Verdict 'Linux' @{} 'extracted'
    if (@($verdict.Failures).Count -gt 0) { return "failures: $($verdict.Failures -join ' | ')" }
    if (-not (@($verdict.Facts) -like '*ran extracted*APPIMAGE named the AppImage file*')) { 'the facts do not say it ran extracted' }
}
Test-Case 'verdict: extracted, without APPIMAGE, fails as "AppImage not shown on this runner"' {
    $changes = @{}
    foreach ($file in 'restart.json', ('restart' + $expect.ReplacementSuffix), 'example.json', 'example-window.json') {
        $changes["$file|startedFrom"] = $expect.ProcessPath
        $changes["$file|program"] = 'PaperRouteTracker'
    }
    $changes['example-window' + $expect.WindowSuffix + '|startedFrom'] = $expect.ProcessPath
    $verdict = Get-Verdict 'Linux' $changes 'extracted'
    $one = Test-OneFailure $verdict @('AppImage not shown on this runner', 'APPIMAGE_EXTRACT_AND_RUN=1', "startedFrom '$($expect.ProcessPath)'")
    if ($one) { return $one }
    # The same records from a mounted run are each a failure of their own.
    $mounted = Get-Verdict 'Linux' $changes 'mounted'
    if (@($mounted.Failures).Count -ne 9 -or (@($mounted.Failures) -like '*not shown on this runner*')) { "a mounted run gives $(@($mounted.Failures).Count) failures: $($mounted.Failures -join ' | ')" }
}
Test-Case 'verdict: macOS, the restart and its replacement from the app bundle, passes' {
    $verdict = Get-Verdict 'macOS' @{} 'bundle' @{ restart = 0 }
    if (@($verdict.Failures).Count -gt 0) { return "failures: $($verdict.Failures -join ' | ')" }
    if (@($verdict.Facts) -like '*example*') { 'the Mac verdict speaks of the example, which the Mac step does not start' }
}
Test-Case 'verdict: macOS, a replacement from "process path" fails' {
    Test-OneFailure (Get-Verdict 'macOS' @{ ('restart' + $expect.ReplacementSuffix + '|startedFrom') = $expect.ProcessPath } 'bundle' @{ restart = 0 }) @("startedFrom '$($expect.ProcessPath)'", "not '$($expect.AppBundle)'")
}

# --- the copy finder's proof and the replacement's number
Test-Case 'copy finder: the running replacement must be among the copies found, or it fails and says what it matched on' {
    $wrong = @()
    if ($null -ne (Test-CopyFinder @(4100, 4200) 4200 'APPIMAGE=/w/a.AppImage' 'APPIMAGE=/w/a.AppImage')) { $wrong += 'a finder that found the replacement fails' }
    foreach ($found in @(@(), @(4100))) {
        $missed = Test-CopyFinder $found 4200 'APPIMAGE=/w/link/a.AppImage' 'APPIMAGE=/w/a.AppImage'
        if (-not $missed) { $wrong += "a finder that found $(@($found).Count) other copies passes"; continue }
        foreach ($word in 'did not find the running replacement', 'process 4200', "'APPIMAGE=/w/link/a.AppImage'", "'APPIMAGE=/w/a.AppImage'", "found $(@($found).Count) copies") {
            if (-not $missed.Contains($word, [StringComparison]::Ordinal)) { $wrong += "'$missed' does not say '$word'" }
        }
    }
    $environ = [Text.Encoding]::Latin1.GetBytes("HOME=/h`0APPIMAGE_EXTRACT_AND_RUN=1`0APPIMAGE=/w/a b.AppImage`0APPDIR=/tmp/.mount_x`0")
    if ((Get-EnvironValue $environ 'APPIMAGE') -cne '/w/a b.AppImage') { $wrong += "APPIMAGE reads as '$(Get-EnvironValue $environ 'APPIMAGE')'" }
    if ($null -ne (Get-EnvironValue ([Text.Encoding]::Latin1.GetBytes("HOME=/h`0")) 'APPIMAGE')) { $wrong += 'an absent APPIMAGE reads as a value' }
    $ids = [ordered] @{ '4200' = 4200; 'none' = 0; '0' = 0; '-5' = 0; '42.5' = 0; 'x' = 0 }
    foreach ($key in $ids.Keys) {
        $record = if ($key -ceq 'none') { [pscustomobject] @{ state = 'holding' } } else { [pscustomobject] @{ processId = $(if ($key -match '^-?\d+$') { [long] $key } elseif ($key -match '^\d') { [double] $key } else { $key }) } }
        $id = Get-ReplacementId $record
        if ($id -ne $ids[$key]) { $wrong += "processId $key gives $id, not $($ids[$key])" }
    }
    $wrong -join '; '
}
# --- the mounts left
Test-Case 'mounts: only one that was not there before the first start counts as left' {
    $line = { param($point) "$appImage $point fuse.$appImage ro,nosuid,nodev,relatime,user_id=1001,group_id=1001 0 0" }
    $old = & $line '/tmp/.mount_JUhaltaaaaaa'
    $new = & $line '/tmp/.mount_JUhaltAAAAAA'
    $rows = @(
        @('nothing before, nothing now', @(), @(), @()),
        @('an earlier mount that stays', @($old), @($old), @()),
        @('an earlier mount that goes', @($old), @(), @()),
        @('a new mount alone', @(), @($new), @($new)),
        @('a new mount beside an earlier one, whose name differs in case only', @($old), @($old, $new), @($new)))
    $wrong = foreach ($row in $rows) {
        $got = @(Get-NewMounts $row[1] $row[2])
        if (($got -join '|') -cne (@($row[3]) -join '|')) { "$($row[0]): found $($got.Count), not $(@($row[3]).Count)" }
    }
    $wrong -join '; '
}
# --- the workflow, as text
function Get-Job([string] $Yaml, [string] $Id) { [regex]::Match($Yaml, "(?ms)^  $([regex]::Escape($Id)):\r?\n(.*?)(?=^  [a-z][a-z-]*:\r?\n|\z)").Groups[1].Value }
function Get-StepNames([string] $Job) { @([regex]::Matches($Job, '(?m)^      - name: (.+?)\s*$') | ForEach-Object { $_.Groups[1].Value }) }
function Get-Step([string] $Job, [string] $Name) { [regex]::Match($Job, "(?ms)^      - name: $([regex]::Escape($Name))\s*\r?\n(.*?)(?=^      - name: |\z)").Groups[1].Value }
Test-Case 'workflow: each Mac runner restarts the packed bundle, report-only, after the pack' {
    $job = Get-Job (Get-Content -LiteralPath $Workflow -Raw) 'trial-macos'
    $name = 'Restart the packed Mac row through open -n'
    $names = Get-StepNames $job
    $at = [array]::IndexOf($names, $name)
    if ($at -lt 0) { return "the job trial-macos has no step '$name'" }
    $wrong = @()
    # The recovery check from the same bundle comes next (PackedRecoveryTests).
    $next = 'Restore a damaged library from the packed Mac row and restart'
    if ($names[$at - 1] -cne "Upload the packed Mac row" -or $names[$at + 1] -cne $next -or $names[$at + 2] -cne "Show Velopack's log") { $wrong += "the step is not between 'Upload the packed Mac row' and '$next', followed by 'Show Velopack''s log'" }
    $step = Get-Step $job $name
    if ($step -notmatch "(?m)^        if: steps\.pack_mac\.outcome == 'success'\s*$") { $wrong += 'it does not run only when the pack step succeeded' }
    if ($step -notmatch '(?m)^        continue-on-error: true\s*$') { $wrong += 'it is not report-only (continue-on-error)' }
    if ($step -notmatch '(?m)^        timeout-minutes: 5\s*$') { $wrong += 'its limit is not 5 minutes' }
    if ($step -notmatch '(?m)^        run: \./\.github/scripts/Test-AppImageStart\.ps1 -PackedRow "\$env:GITHUB_WORKSPACE/artifacts/packed-\$\{\{ matrix\.rid \}\}" -Out "\$env:OUT/bundle-start"\s*$') { $wrong += 'it does not run Test-AppImageStart.ps1 on the packed row into $OUT/bundle-start' }
    $wrong -join '; '
}
Test-Case 'workflow: the Windows Build job runs this self-test before the pack rules' {
    $job = Get-Job (Get-Content -LiteralPath $Workflow -Raw) 'build'
    if ($job -notmatch '(?m)^    name: Windows Build\s*$') { return 'build.yml has no job build named Windows Build' }
    $name = 'Test the packed start''s judging on canned records'
    $names = Get-StepNames $job
    $at = [array]::IndexOf($names, $name)
    if ($at -lt 0) { return "the Windows Build job has no step '$name'" }
    if ($names[$at + 1] -cne 'Test the pack rules') { return "the step is not right before 'Test the pack rules'" }
    $step = Get-Step $job $name
    if ($step -notmatch '(?m)^        shell: pwsh\s*$' -or $step -notmatch '(?m)^        run: \./ManualCertification/Test-AppImageStartRecords\.ps1\s*$') { return 'the step does not run this script with pwsh' }
    if ($step -match 'continue-on-error') { 'the step may fail without failing the job' }
}

Test-Case 'workflow: every wait of the packed start, all hanging at once, ends inside its step''s limit' {
    # Room for PowerShell's own start, the source read and the AppImage's hash.
    $margin = 20
    $yaml = Get-Content -LiteralPath $Workflow -Raw
    $wrong = foreach ($system in 'Linux', 'macOS') {
        $job, $name = if ($system -ceq 'Linux') { 'trial-linux', 'Start the restart and the example from the packed AppImage' } else { 'trial-macos', 'Restart the packed Mac row through open -n' }
        $minutes = [regex]::Match((Get-Step (Get-Job $yaml $job) $name), '(?m)^        timeout-minutes: (\d+)\s*$')
        if (-not $minutes.Success) { "$job has no step '$name' with timeout-minutes"; continue }
        $limits = Get-StartLimits ($system -ceq 'Linux')
        $worst = Get-WorstCaseSeconds $limits ($system -ceq 'Linux')
        Write-Host "  ($system`: the waits add up to $worst s at most, plus $margin s, against the step's $([int] $minutes.Groups[1].Value * 60) s)"
        if ($worst + $margin -gt [int] $minutes.Groups[1].Value * 60) { "$system`: $worst s of waits and $margin s more do not fit the step's $($minutes.Groups[1].Value) minutes" }
        if ($limits.killWait -gt 5) { "$system`: a stopped copy may take $($limits.killWait) s to go" }
        if ($system -ceq 'Linux' -and $limits.window -ge $limits.example) { "Linux: xdotool's $($limits.window) s are not inside the window copy's $($limits.example) s" }
    }
    $wrong -join '; '
}
Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
$failed = @($results | Where-Object { -not $_.Passed }).Count
$defined = ([regex]::Matches((Get-Content -LiteralPath $PSCommandPath -Raw), '(?m)^Test-Case ')).Count
Write-Host "$($results.Count - $failed) of $($results.Count) passed ($defined cases defined)."
if ($failed -gt 0 -or $results.Count -ne $defined) { exit 1 }
