#requires -Version 7.2
<#
.SYNOPSIS
Starts the packed program itself and shows a restart and the example from it
(start-up design, build 6 / A1; #421's acceptance line 3, its restart and
example halves).
.DESCRIPTION
-PackedRow is the folder Pack-PaperRoute.ps1 packed one row into. The script
reads the row's record (row-<rid>.json) there and never guesses a name:

On Linux it takes the AppImage the record lists among its files, checks it is
the file the pack made (SHA-256), and runs it with --start-check in a test
root (a new folder PaperRoute-Test-<8 hex digits> in the temporary folder,
which TestRoot's rule accepts), three times:
  --action restart         the copy hands its hold to a replacement it starts
                           from $APPIMAGE (RelaunchTarget); the replacement
                           waits for the hold, takes it, and writes its own
                           record beside the first; this script then ends it
                           with SIGTERM;
  --action example         the example as a second copy, with --self-check;
  --action example-window  the example as a second copy in its real window,
                           which xdotool must see by its title within 30 s
                           (xdotool search --sync --onlyvisible --name).
Run it under a display (the workflow uses xvfb-run -a). Every record must say
startedFrom APPIMAGE, and every start-check record must name the AppImage as
its program (the window's record names none); the replacement
must run PaperRouteTracker (the matrix's program) from inside the AppImage;
the example window's record must carry the example's title
(ShellViewModel.ExampleWindowTitle); every copy must end with exit code 0;
and no copy started from the AppImage and no AppImage mount may be left
(a mount that was there before the first start is told, not judged).
When the pack found that this host cannot mount the AppImage (no FUSE), every
start runs extracted (APPIMAGE_EXTRACT_AND_RUN=1) and passes only when
APPIMAGE still names the AppImage file; otherwise it fails with "AppImage not
shown on this runner".

On macOS it takes the bundle the pack unpacked from its zip,
bundle/<title>.app, starts its program Contents/MacOS/<program> the same way
with --action restart only, and the program restarts through open -n on its
own bundle: both records must say startedFrom "app bundle", and the
replacement must run from inside that bundle. A running copy is found by its
install folder or bundle path (the AppImage file it was started from, or the
bundle's program path), never by a process name or a window title, and the
finder must find the replacement while it holds, or the check for copies
left behind would prove nothing; only the window itself is found by its
title. The waits' worst case is printed at the start and stays inside the
workflow step's limit.

The expected words come from the source, never from a copy here: RelaunchTarget's
forms, StartCheck's record suffixes and states, and the example's title.
Writes the records, the copies' output (logs/) and summary.md into -Out, prints
each command, exit code, time and record, and ends with exit code 1 and an
annotation per failure (an error on Linux, where the job judges; a warning on
macOS, where it only reports). ManualCertification/Test-AppImageStartRecords.ps1
dot-sources this script and runs its judging part over canned records.
.EXAMPLE
xvfb-run -a pwsh -NoProfile -File ./.github/scripts/Test-AppImageStart.ps1 -PackedRow ./artifacts/packed-linux-x64 -Out ./TestResults/appimage-start
.EXAMPLE
pwsh -NoProfile -File ./.github/scripts/Test-AppImageStart.ps1 -PackedRow ./artifacts/packed-osx-arm64 -Out ./TestResults/macos/bundle-start
#>
[CmdletBinding()]
param(
    [string] $PackedRow,
    [string] $Out,
    [string] $RepoRoot
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# ------------------------------------------------------------ the judging part

function Get-Field([object] $Object, [string] $Name) {
    if ($null -eq $Object) { return $null }
    $property = $Object.PSObject.Properties[$Name]
    if ($null -eq $property) { return $null }
    return $property.Value
}

# The value of a C# string constant in a source file: 'const string <Name> = "<value>";'.
function Get-SourceConstant([string] $Path, [string] $Name) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "The source file $Path is not there, so the constant $Name cannot be read from it." }
    $found = [regex]::Matches((Get-Content -LiteralPath $Path -Raw), "const string $([regex]::Escape($Name)) = ""([^""\\]*)"";")
    if ($found.Count -ne 1) { throw "$Path defines the constant $Name $($found.Count) times, not once." }
    return $found[0].Groups[1].Value
}

# The words the records must hold, read from the program's own source.
function Get-StartExpectations([string] $Root) {
    $relaunch = Join-Path $Root 'PaperRoute.ViewModels' 'Platform' 'RelaunchTarget.cs'
    $startCheck = Join-Path $Root 'PaperRoute.ViewModels' 'Startup' 'StartCheck.cs'
    $windowCheck = Join-Path $Root 'PaperRoute.ViewModels' 'Startup' 'WindowCheck.cs'
    $shell = Join-Path $Root 'PaperRoute.ViewModels' 'ShellViewModel.cs'
    return [pscustomobject] @{
        AppImage          = Get-SourceConstant $relaunch 'FromAppImage'
        AppBundle         = Get-SourceConstant $relaunch 'FromAppBundle'
        ProcessPath       = Get-SourceConstant $relaunch 'FromProcessPath'
        StartCheckMode    = Get-SourceConstant $startCheck 'Mode'
        WindowCheckMode   = Get-SourceConstant $windowCheck 'Mode'
        HandedOver        = Get-SourceConstant $startCheck 'HandedOver'
        Ended             = Get-SourceConstant $startCheck 'Ended'
        ReplacementSuffix = Get-SourceConstant $startCheck 'ReplacementSuffix'
        WindowSuffix      = Get-SourceConstant $startCheck 'WindowSuffix'
        ExampleTitle      = Get-SourceConstant $shell 'ExampleWindowTitle'
    }
}

# A POSIX extended regular expression (xdotool's --name) that matches the text
# and nothing else.
function ConvertTo-PosixPattern([string] $Text) {
    $escaped = [regex]::Replace($Text, '[.\[\]()*+?{}|^$\\]', { param($m) '\' + $m.Value })
    return "^$escaped$"
}

# The packed program of one row, from the row's record: on Linux the AppImage
# the record lists (exactly one), on macOS the bundle unpacked from the zip,
# bundle/<title>.app, and its program. Throws with the cause when the record
# does not name one.
function Get-PackedProgram([string] $Folder) {
    if (-not (Test-Path -LiteralPath $Folder -PathType Container)) { throw "There is no packed row at ${Folder}: the pack step made no folder there." }
    $records = @(Get-ChildItem -LiteralPath $Folder -File -Filter 'row-*.json')
    if ($records.Count -ne 1) { throw "$Folder holds $($records.Count) row records (row-<rid>.json), not one." }
    $record = Get-Content -LiteralPath $records[0].FullName -Raw | ConvertFrom-Json
    if (-not (Get-Field $record 'passed')) { throw "$($records[0].Name) says the pack did not pass (failed step: $(Get-Field $record 'failedStep')), so there is no packed program to start." }
    $system = [string] (Get-Field $record 'system')
    $program = [string] (Get-Field $record 'program')
    if (-not $program) { throw "$($records[0].Name) names no program." }
    $result = [ordered] @{
        RecordFile = $records[0].FullName
        Row        = [string] (Get-Field $record 'row')
        System     = $system
        Version    = [string] (Get-Field $record 'version')
        Program    = $program
        Run        = $null
        File       = $null
        Sha256     = $null
        Bundle     = $null
        Expected   = $null
    }
    switch -CaseSensitive ($system) {
        'Linux' {
            $images = @(@(Get-Field $record 'files') | Where-Object { ([string] (Get-Field $_ 'name')).EndsWith('.AppImage', [StringComparison]::Ordinal) })
            if ($images.Count -ne 1) { throw "$($records[0].Name) lists $($images.Count) AppImage files, not one." }
            $name = [string] (Get-Field $images[0] 'name')
            $result.File = Join-Path $Folder 'releases' $name
            $result.Sha256 = [string] (Get-Field $images[0] 'sha256')
            # What a record names as its program in the AppImage form: the
            # AppImage file itself (RelaunchTarget's program file there).
            $result.Expected = $name
            $run = [string] (Get-Field (Get-Field $record 'packedStart') 'appImageRun')
            $result.Run = if ($run.StartsWith('mounted', [StringComparison]::Ordinal)) { 'mounted' }
            elseif ($run.StartsWith('extracted', [StringComparison]::Ordinal)) { 'extracted' }
            else { throw "$($records[0].Name) does not say how the AppImage ran (packedStart.appImageRun is '$run')." }
        }
        'macOS' {
            $title = [string] (Get-Field $record 'title')
            if (-not $title) { throw "$($records[0].Name) names no title, so the bundle's name is not known." }
            $result.Bundle = Join-Path $Folder 'bundle' "$title.app"
            $result.File = Join-Path $result.Bundle 'Contents' 'MacOS' $program
            $result.Expected = $program
            $result.Run = 'bundle'
        }
        default { throw "$($records[0].Name) is for the system '$system'; this script starts a Linux or a macOS row." }
    }
    return [pscustomobject] $result
}

# The waits of one run, in seconds; each only bounds a failure. The Intel Mac
# runner is about four times slower than the others (#451), and its
# replacement starts through LaunchServices, so the Mac's waits are longer.
# killWait is how long a copy stopped at its limit may take to go.
function Get-StartLimits([bool] $Linux) {
    if ($Linux) { return [ordered] @{ restart = 45; replacement = 45; sigterm = 20; example = 70; window = 30; leftovers = 15; killWait = 3 } }
    return [ordered] @{ restart = 90; replacement = 120; sigterm = 30; leftovers = 15; killWait = 3 }
}

# The longest the run can wait in all when every copy hangs: the restarting
# copy (and its kill), the replacement's record, its SIGTERM, on Linux the
# example and the example window (each with its kill; xdotool's wait is
# inside the window copy's limit), and the leftovers. It must stay inside
# the workflow step's limit, so that a hang is reported here and not cut off.
function Get-WorstCaseSeconds([Collections.IDictionary] $Limits, [bool] $Linux) {
    $sum = $Limits.restart + $Limits.killWait + $Limits.replacement + $Limits.sigterm + $Limits.leftovers
    if ($Linux) { $sum += 2 * ($Limits.example + $Limits.killWait) }
    return $sum
}

# The replacement's own process number from its record, or 0 when the record
# gives none (a cast of a missing field gives 0, and kill 0 would signal the
# whole process group of this script).
function Get-ReplacementId([object] $Record) {
    $id = 0
    if (-not [int]::TryParse("$(Get-Field $Record 'processId')", [Globalization.NumberStyles]::None, [Globalization.CultureInfo]::InvariantCulture, [ref] $id)) { return 0 }
    return $id
}

# One variable of a process's environment as /proc/<pid>/environ holds it
# (NAME=value entries, each ended by a zero byte), or null when it is absent.
function Get-EnvironValue([byte[]] $Bytes, [string] $Name) {
    foreach ($entry in [Text.Encoding]::Latin1.GetString($Bytes) -split "`0") {
        if ($entry.StartsWith("$Name=", [StringComparison]::Ordinal)) { return $entry.Substring($Name.Length + 1) }
    }
    return $null
}

# The mounts in Now (lines of /proc/mounts) that were not there in Before,
# told apart by their mount point. The step before this one starts the same
# AppImage, and its platform check opens a web address in a browser; a mount
# from that start can still be there when this script begins (run
# 51154054007), and no start made here left it.
function Get-NewMounts([string[]] $Before, [string[]] $Now) {
    $known = @(@($Before) | Where-Object { $_ } | ForEach-Object { ($_ -split ' ')[1] })
    foreach ($line in @($Now) | Where-Object { $_ }) { if ($known -cnotcontains ($line -split ' ')[1]) { $line } }
}

# The copy finder's own proof, made while the replacement is known to run:
# the copies it found must include it, or the check that no copy is left
# could pass without seeing any. Seen is what the finder matches on, as read
# from the replacement (APPIMAGE in its environment; its command on macOS).
# Returns the failure, or null.
function Test-CopyFinder([int[]] $Found, [int] $ProcessId, [string] $Seen, [string] $Expected) {
    if (@($Found) -contains $ProcessId) { return $null }
    return "the copy finder did not find the running replacement (process $ProcessId; what it matches on reads '$Seen', where it looks for '$Expected'); it found $(@($Found).Count) copies, so the check that no copy is left could not be trusted."
}

# Judges the records of one run in a folder. System Linux expects restart,
# its replacement, example, example-window and the window's record, each
# from the AppImage; macOS expects the restart and its replacement, from the
# app bundle. Program is what every start-check record names as its program
# (the AppImage's file name; the bundle's program), Run is 'mounted',
# 'extracted' or 'bundle', ExitCodes holds each action's exit code as this
# script saw it, WindowSeen whether xdotool saw the example's window.
# Returns the failures (each a sentence) and the facts.
function Test-StartRecords {
    param(
        [Parameter(Mandatory)] [string] $Folder,
        [Parameter(Mandatory)] [ValidateSet('Linux', 'macOS')] [string] $System,
        [Parameter(Mandatory)] [object] $Expect,
        [Parameter(Mandatory)] [string] $Program,
        [Parameter(Mandatory)] [ValidateSet('mounted', 'extracted', 'bundle')] [string] $Run,
        [Parameter(Mandatory)] [hashtable] $ExitCodes,
        [bool] $WindowSeen
    )
    $failures = [Collections.Generic.List[string]]::new()
    # A record that says another form or another program: on a runner that
    # ran the AppImage extracted, they all become one failure that says so.
    $formFailures = [Collections.Generic.List[string]]::new()
    $facts = [Collections.Generic.List[string]]::new()
    $source = if ($System -ceq 'Linux') { $Expect.AppImage } else { $Expect.AppBundle }
    $actions = if ($System -ceq 'Linux') { @('restart', 'example', 'example-window') } else { @('restart') }

    function Read-Record([string] $Name) {
        $path = Join-Path $Folder $Name
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { $failures.Add("The record $Name is missing."); return $null }
        try { return Get-Content -LiteralPath $path -Raw | ConvertFrom-Json }
        catch { $failures.Add("The record $Name is not JSON: $($_.Exception.Message)"); return $null }
    }
    function Test-Form([string] $Name, [object] $Record, [bool] $NamesProgram) {
        $from = [string] (Get-Field $Record 'startedFrom')
        if ($from -cne $source) { $formFailures.Add("$Name says startedFrom '$from', not '$source'.") }
        if ($NamesProgram) {
            $named = [string] (Get-Field $Record 'program')
            if ($named -cne $Program) { $formFailures.Add("$Name names the program '$named', not '$Program'.") }
        }
        $facts.Add("$Name`: startedFrom '$from'$(if ($NamesProgram) { ", program '$(Get-Field $Record 'program')'" })")
    }
    function Test-Value([string] $Name, [object] $Record, [string] $Field, [object] $Wanted) {
        $value = Get-Field $Record $Field
        if ("$value" -cne "$Wanted" -or ($null -eq $value) -ne ($null -eq $Wanted)) { $failures.Add("$Name has $Field '$value', not '$Wanted'.") }
    }

    foreach ($action in $actions) {
        $code = $ExitCodes[$action]
        if ($null -eq $code) { $failures.Add("The $action copy did not end within its limit (no exit code).") }
        elseif ($code -ne 0) { $failures.Add("The $action copy ended with exit code $code, not 0.") }
        $facts.Add("$action`: exit code $(if ($null -eq $code) { 'none (stopped at the limit)' } else { $code })")
    }

    $name = 'restart.json'
    $restart = Read-Record $name
    if ($null -ne $restart) {
        Test-Value $name $restart 'mode' $Expect.StartCheckMode
        Test-Value $name $restart 'action' 'restart'
        Test-Value $name $restart 'state' $Expect.HandedOver
        Test-Value $name $restart 'whyNot' $null
        Test-Form $name $restart $true
    }
    $name = 'restart' + $Expect.ReplacementSuffix
    $replacement = Read-Record $name
    if ($null -ne $replacement) {
        Test-Value $name $replacement 'mode' $Expect.StartCheckMode
        Test-Value $name $replacement 'action' 'restart'
        Test-Value $name $replacement 'state' $Expect.Ended
        if ($null -eq (Get-Field $replacement 'restartedBy')) { $failures.Add("$name does not name the copy it replaced (restartedBy).") }
        # The run part ends the replacement and looks for it by this number.
        if ((Get-ReplacementId $replacement) -le 0) { $failures.Add("$name gives no processId of its own, but '$(Get-Field $replacement 'processId')'.") }
        Test-Form $name $replacement $true
        $facts.Add("$name`: restartedBy $(Get-Field $replacement 'restartedBy'), ended by '$(Get-Field $replacement 'endedBy')'")
    }

    if ($System -ceq 'Linux') {
        foreach ($action in 'example', 'example-window') {
            $name = "$action.json"
            $example = Read-Record $name
            if ($null -eq $example) { continue }
            Test-Value $name $example 'mode' $Expect.StartCheckMode
            Test-Value $name $example 'action' $action
            Test-Value $name $example 'state' $Expect.Ended
            Test-Value $name $example 'started' $true
            Test-Value $name $example 'exitCode' 0
            Test-Value $name $example 'stoppedAfterLimit' $false
            Test-Form $name $example $true
        }
        $name = 'example-window' + $Expect.WindowSuffix
        $window = Read-Record $name
        if ($null -ne $window) {
            Test-Value $name $window 'mode' $Expect.WindowCheckMode
            Test-Value $name $window 'title' $Expect.ExampleTitle
            Test-Value $name $window 'firstRender' $true
            Test-Value $name $window 'error' $null
            Test-Form $name $window $false
            $facts.Add("$name`: title '$(Get-Field $window 'title')', $(Get-Field $window 'manuscripts') manuscripts at the first render")
        }
        if (-not $WindowSeen) { $failures.Add("xdotool did not see a window titled '$($Expect.ExampleTitle)'.") }
        $facts.Add("the example's window seen by xdotool: $(if ($WindowSeen) { 'yes' } else { 'no' })")
    }

    if ($formFailures.Count -gt 0 -and $Run -ceq 'extracted') {
        $failures.Insert(0, "AppImage not shown on this runner: it cannot mount the AppImage, so every start ran extracted (APPIMAGE_EXTRACT_AND_RUN=1), and APPIMAGE did not name the AppImage file: $($formFailures -join ' ')")
    } else {
        foreach ($failure in $formFailures) { $failures.Add($failure) }
    }
    if ($Run -ceq 'extracted' -and $formFailures.Count -eq 0) {
        $facts.Add('the AppImage ran extracted (APPIMAGE_EXTRACT_AND_RUN=1), and APPIMAGE named the AppImage file in every copy')
    }
    return [pscustomobject] @{ Failures = $failures.ToArray(); Facts = $facts.ToArray() }
}

# The self-test dot-sources this script for the functions above.
if ($MyInvocation.InvocationName -eq '.') { return }

# ------------------------------------------------------------ the run

$scriptClock = [Diagnostics.Stopwatch]::StartNew()
if (-not $PackedRow -or -not $Out) { throw 'Give -PackedRow (the folder Pack-PaperRoute.ps1 packed into) and -Out (the folder for the records).' }
if (-not $RepoRoot) { $RepoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..' '..')) }
$PackedRow = [IO.Path]::GetFullPath($PackedRow)
$Out = [IO.Path]::GetFullPath($Out)
$expect = Get-StartExpectations $RepoRoot
$packed = Get-PackedProgram $PackedRow
$linux = $packed.System -ceq 'Linux'
$annotation = if ($linux) { 'error' } else { 'warning' }
$title = if ($linux) { 'Packed AppImage start' } else { 'Packed bundle restart (report-only)' }
$logs = Join-Path $Out 'logs'
New-Item -ItemType Directory -Force -Path $Out, $logs | Out-Null
$failures = [Collections.Generic.List[string]]::new()
$facts = [Collections.Generic.List[string]]::new()
$exitCodes = @{}
$windowSeen = $false

Write-Host "PowerShell $($PSVersionTable.PSVersion) on $([Runtime.InteropServices.RuntimeInformation]::OSDescription) ($([Runtime.InteropServices.RuntimeInformation]::OSArchitecture))"
Write-Host "Row $($packed.Row) ($($packed.System)), version $($packed.Version), from $($packed.RecordFile)"
Write-Host "The program: $($packed.File)"
if (-not (Test-Path -LiteralPath $packed.File -PathType Leaf)) { throw "The packed program $($packed.File) is not there, though $([IO.Path]::GetFileName($packed.RecordFile)) names it." }
if ($linux) {
    $hash = (Get-FileHash -LiteralPath $packed.File -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -cne $packed.Sha256) { throw "$([IO.Path]::GetFileName($packed.File)) has SHA-256 $hash, not the $($packed.Sha256) its row record gives: it is not the file the pack made." }
    Write-Host "The AppImage: $((Get-Item -LiteralPath $packed.File).Length) bytes, SHA-256 $hash (as the row record says); the pack ran it $($packed.Run)."
    foreach ($tool in 'xdotool', 'xvfb-run') {
        $found = @(Get-Command $tool -CommandType Application -ErrorAction SilentlyContinue)
        if ($found.Count -eq 0) { throw "$tool was not found on PATH: the step 'Install the tools to pack and start the AppImage' installs it (xdotool, xvfb)." }
        Write-Host "$tool`: $($found[0].Source)"
    }
    Write-Host "xdotool: $((& xdotool version 2>&1) -join ' ')"
    if (-not $env:DISPLAY) { throw 'No DISPLAY is set: run this script under a display (xvfb-run -a), since the example window needs one.' }
    Write-Host "DISPLAY $env:DISPLAY"
    # A runner's image may name a Wayland display that no compositor serves
    # (Show-TrialWindowOnLinux.ps1 does the same).
    if ($env:WAYLAND_DISPLAY) { Write-Host "WAYLAND_DISPLAY was set ($env:WAYLAND_DISPLAY); removed for these starts." }
    $env:WAYLAND_DISPLAY = $null
    if ($packed.Run -ceq 'extracted') {
        Write-Host "::warning title=${title}::The pack found that this runner cannot mount the AppImage, so every start here runs extracted (APPIMAGE_EXTRACT_AND_RUN=1)."
        $env:APPIMAGE_EXTRACT_AND_RUN = '1'
    }
} else {
    Write-Host "macOS $(& sw_vers -productVersion) ($(& sw_vers -buildVersion)) on $(& uname -m); the bundle: $($packed.Bundle)"
    Write-Host "TMPDIR of this step: $env:TMPDIR (the replacement, which open -n starts, must find the test root in its own temporary folder)"
}

# Starts the packed program with the arguments; its output goes to two files
# under logs, through /bin/sh's exec, so this script waits for the program's
# exit and never for the end of an output that a copy it started keeps open.
function Start-Copy([string] $Name, [string[]] $Arguments) {
    $stdout = Join-Path $logs "$Name-stdout.txt"
    $stderr = Join-Path $logs "$Name-stderr.txt"
    Write-Host "Running: $($packed.File) $($Arguments -join ' ')"
    $start = [Diagnostics.ProcessStartInfo]::new('/bin/sh')
    foreach ($argument in @('-c', 'out="$1"; err="$2"; shift 2; exec "$@" >"$out" 2>"$err"', 'sh', $stdout, $stderr, $packed.File) + $Arguments) { $start.ArgumentList.Add($argument) }
    $start.UseShellExecute = $false
    return [pscustomobject] @{ Name = $Name; Process = [Diagnostics.Process]::Start($start); Clock = [Diagnostics.Stopwatch]::StartNew() }
}

# Waits for a started copy within the limit; at the limit it is stopped with
# every program it started. Returns the exit code, or null when it was stopped.
function Wait-Copy([object] $Copy, [int] $Seconds) {
    $remaining = [Math]::Max(0, $Seconds * 1000 - [int] $Copy.Clock.ElapsedMilliseconds)
    $ended = $Copy.Process.WaitForExit($remaining)
    if (-not $ended) {
        try { $Copy.Process.Kill($true) } catch { }
        [void] $Copy.Process.WaitForExit($limits.killWait * 1000)
    }
    $code = if ($ended) { $Copy.Process.ExitCode } else { $null }
    Write-Host "$($Copy.Name): $(if ($ended) { "exit code $code" } else { 'stopped at the limit' }) after $([Math]::Round($Copy.Clock.Elapsed.TotalSeconds, 1)) s"
    foreach ($stream in 'stdout', 'stderr') {
        $file = Join-Path $logs "$($Copy.Name)-$stream.txt"
        if (Test-Path -LiteralPath $file) { Get-Content -LiteralPath $file | Select-Object -Last 8 | ForEach-Object { Write-Host "  $stream | $_" } }
    }
    return $code
}

# Polls the condition every 100 ms up to the limit; the limit only bounds a failure.
function Wait-Until([scriptblock] $Condition, [double] $Seconds) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while ($clock.Elapsed.TotalSeconds -lt $Seconds) {
        if (& $Condition) { return $true }
        Start-Sleep -Milliseconds 100
    }
    return [bool] (& $Condition)
}

function Read-State([string] $Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
    try { return Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json } catch { return $null }
}

function Show-Record([string] $Path) {
    if (Test-Path -LiteralPath $Path -PathType Leaf) {
        Write-Host "--- $([IO.Path]::GetFileName($Path))"
        Get-Content -LiteralPath $Path | ForEach-Object { Write-Host "  $_" }
    } else { Write-Host "--- $([IO.Path]::GetFileName($Path)): not written" }
}

# The running copies of this packed program, found by where they run from:
# on Linux every process whose environment names the AppImage file as
# APPIMAGE (the copies the AppImage started, mounted or extracted); on macOS
# every process whose command starts with the bundle's program path.
function Get-RunningCopies {
    if ($linux) {
        foreach ($folder in Get-ChildItem -LiteralPath '/proc' -Directory -ErrorAction SilentlyContinue | Where-Object Name -match '^\d+$') {
            try { $value = Get-EnvironValue ([IO.File]::ReadAllBytes("/proc/$($folder.Name)/environ")) 'APPIMAGE' } catch { continue }
            if ($value -ceq $packed.File) { [int] $folder.Name }
        }
    } else {
        foreach ($line in @(& /bin/ps -axo 'pid=,args=' 2>$null)) {
            $parts = "$line".Trim() -split '\s+', 2
            if ($parts.Count -eq 2 -and $parts[1].StartsWith($packed.File, [StringComparison]::Ordinal)) { [int] $parts[0] }
        }
    }
}

# The AppImage mounts left (the type 2 runtime mounts at /tmp/.mount_*).
function Get-AppImageMounts {
    if (-not $linux) { return @() }
    @(Get-Content -LiteralPath '/proc/mounts' | Where-Object { $_ -match '/\.mount_' })
}

# What runs beside a mount that is still there, youngest first, so that the log
# shows what may hold it. Printed, never judged.
function Show-ProcessesBesideMounts {
    foreach ($line in @(& /bin/ps -eo 'pid,ppid,etimes,comm' '--sort=etimes' 2>$null) | Select-Object -First 25) { Write-Host "  $line" }
}

# Where a process runs from: /proc/<pid>/exe on Linux, its command on macOS.
function Get-ProgramOf([int] $ProcessId) {
    if ($linux) {
        $link = Get-Item -LiteralPath "/proc/$ProcessId/exe" -ErrorAction SilentlyContinue
        if ($null -eq $link) { return $null }
        return [string] $link.Target
    }
    return [string] ((& /bin/ps -p "$ProcessId" -o 'args=' 2>$null) -join ' ').Trim()
}

$testRoot = Join-Path ([IO.Path]::GetTempPath()) ('PaperRoute-Test-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Path $testRoot | Out-Null
Write-Host "Test root: $testRoot"
# The waits (Get-StartLimits); their worst case stays inside the workflow
# step's limit, which the self-test checks against build.yml.
$limits = Get-StartLimits $linux
Write-Host "Limits (s): $(($limits.GetEnumerator() | Sort-Object Name | ForEach-Object { "$($_.Name) $($_.Value)" }) -join ', '); if every copy hangs, the waits add up to $(Get-WorstCaseSeconds $limits $linux) s, $([Math]::Round($scriptClock.Elapsed.TotalSeconds, 1)) s after this script began."

$mountsBefore = @(Get-AppImageMounts)
if ($mountsBefore.Count -gt 0) {
    $line = "$($mountsBefore.Count) AppImage mount(s) were there before these starts, from an earlier step: $($mountsBefore -join ' / ')"
    Write-Host $line
    $facts.Add($line)
    Show-ProcessesBesideMounts
}

try {
    # --- the restart
    Write-Host ''
    Write-Host '=== restart'
    $record = Join-Path $Out 'restart.json'
    $replacementRecord = Join-Path $Out ('restart' + $expect.ReplacementSuffix)
    $copy = Start-Copy 'restart' @('--start-check', $record, '--test-root', $testRoot, '--action', 'restart')
    $exitCodes['restart'] = Wait-Copy $copy $limits.restart
    $endedAt = $copy.Clock.Elapsed.TotalSeconds
    $holding = Wait-Until { $null -ne (Read-State $replacementRecord) } $limits.replacement
    if ($holding) {
        $heldAt = $copy.Clock.Elapsed.TotalSeconds
        $line = "the replacement held the library $([Math]::Round($heldAt, 1)) s after the restarting copy started and $([Math]::Round($heldAt - $endedAt, 1)) s after this script saw it end"
        Write-Host $line
        $facts.Add($line)
        $replacementId = Get-ReplacementId (Read-State $replacementRecord)
        if ($replacementId -le 0) {
            # The verdict fails on the record; a copy left running is found
            # below by where it runs from.
            Write-Host "The replacement's record gives no processId, so it is neither looked for nor sent SIGTERM here (kill 0 would signal this script's own process group)."
        } else {
            $runsFrom = Get-ProgramOf $replacementId
            Write-Host "The replacement, process $replacementId, runs $runsFrom"
            if ($linux) {
                # Change 6 of the release design: the program the AppImage runs is
                # the shipped name, from inside the AppImage's mount (or the
                # extracted folder).
                if ([IO.Path]::GetFileName("$runsFrom") -cne $packed.Program) { $failures.Add("The replacement runs '$runsFrom', not the program $($packed.Program) from inside the AppImage.") }
            } elseif (-not "$runsFrom".StartsWith($packed.File, [StringComparison]::Ordinal)) {
                $failures.Add("The replacement runs '$runsFrom', not $($packed.File) from the bundle.")
            }
            $facts.Add("the replacement runs $([IO.Path]::GetFileName("$runsFrom"))")

            # The copy finder that the check for leftovers below relies on
            # must find this copy while it is known to run.
            $copies = @(Get-RunningCopies)
            $seen = if ($linux) {
                try { "APPIMAGE=$(Get-EnvironValue ([IO.File]::ReadAllBytes("/proc/$replacementId/environ")) 'APPIMAGE')" } catch { "an environment it could not read: $($_.Exception.Message)" }
            } else { "$runsFrom" }
            $wanted = if ($linux) { "APPIMAGE=$($packed.File)" } else { "a command that starts with $($packed.File)" }
            $line = "the copy finder found $($copies.Count) running copies while the replacement held ($($copies -join ', ')); the replacement's $(if ($linux) { 'environment says' } else { 'command is' }) $seen"
            Write-Host $line
            $facts.Add($line)
            $missed = Test-CopyFinder $copies $replacementId $seen $wanted
            if ($missed) { $failures.Add($missed) }

            & /bin/kill -TERM "$replacementId" 2>&1 | ForEach-Object { Write-Host "kill: $_" }
            if (-not (Wait-Until { [string] (Get-Field (Read-State $replacementRecord) 'state') -ceq $expect.Ended } $limits.sigterm)) {
                $failures.Add("The replacement did not end within $($limits.sigterm) s of SIGTERM.")
                & /bin/kill -KILL "$replacementId" 2>&1 | Out-Null
            }
        }
    } else {
        $failures.Add("The replacement wrote no record within $($limits.replacement) s of the restart's end: it did not start, or it never took the hold$(if (-not $linux) { ' (open -n gives its output to no one; a temporary folder other than this step''s would make it refuse the test root)' }).")
    }
    Show-Record $record
    Show-Record $replacementRecord

    if ($linux) {
        # --- the example, its self-check as a second copy
        Write-Host ''
        Write-Host '=== example'
        $record = Join-Path $Out 'example.json'
        $copy = Start-Copy 'example' @('--start-check', $record, '--test-root', $testRoot, '--action', 'example')
        $exitCodes['example'] = Wait-Copy $copy $limits.example
        Show-Record $record

        # --- the example in its real window, seen by its title
        Write-Host ''
        Write-Host '=== example-window'
        $record = Join-Path $Out 'example-window.json'
        $copy = Start-Copy 'example-window' @('--start-check', $record, '--test-root', $testRoot, '--action', 'example-window')
        $pattern = ConvertTo-PosixPattern $expect.ExampleTitle
        Write-Host "Running: xdotool search --sync --onlyvisible --name '$pattern' (up to $($limits.window) s)"
        $search = [Diagnostics.ProcessStartInfo]::new('xdotool')
        foreach ($argument in 'search', '--sync', '--onlyvisible', '--name', $pattern) { $search.ArgumentList.Add($argument) }
        $search.UseShellExecute = $false
        $search.RedirectStandardOutput = $true
        $xdotool = [Diagnostics.Process]::Start($search)
        $found = $xdotool.StandardOutput.ReadLineAsync()
        if ($found.Wait($limits.window * 1000) -and "$($found.Result)" -match '^\d+$') {
            $windowSeen = $true
            $name = (& xdotool getwindowname $found.Result 2>&1) -join ' '
            $line = "xdotool saw window $($found.Result), '$name', $([Math]::Round($copy.Clock.Elapsed.TotalSeconds, 1)) s after the start"
            Write-Host $line
            $facts.Add($line)
        } else {
            Write-Host "xdotool saw no window titled '$($expect.ExampleTitle)' within $($limits.window) s."
        }
        try { $xdotool.Kill() } catch { }
        $exitCodes['example-window'] = Wait-Copy $copy $limits.example
        Show-Record $record
        Show-Record (Join-Path $Out ('example-window' + $expect.WindowSuffix))
    }

    # --- nothing left: no copy, no mount
    Write-Host ''
    Write-Host '=== left behind'
    if (-not (Wait-Until { @(Get-RunningCopies).Count -eq 0 -and @(Get-NewMounts $mountsBefore @(Get-AppImageMounts)).Count -eq 0 } $limits.leftovers)) {
        $left = @(Get-RunningCopies)
        $mounts = @(Get-NewMounts $mountsBefore @(Get-AppImageMounts))
        if ($mounts.Count -gt 0) { Show-ProcessesBesideMounts }
        if ($left.Count -gt 0) {
            $failures.Add("$($left.Count) copies are still running $($limits.leftovers) s after the last ended: $(@($left | ForEach-Object { "$_ ($(Get-ProgramOf $_))" }) -join ', ').")
            foreach ($id in $left) { & /bin/kill -KILL "$id" 2>&1 | Out-Null }
        }
        if ($mounts.Count -gt 0) { $failures.Add("AppImage mounts are left: $($mounts -join ' / ')") }
    } else {
        $facts.Add('no copy and no AppImage mount left by these starts')
    }
} finally {
    Remove-Item -LiteralPath $testRoot -Recurse -Force -ErrorAction SilentlyContinue
}

# --- the verdict
$facts.Add("the run took $([Math]::Round($scriptClock.Elapsed.TotalSeconds, 1)) s; its waits add up to $(Get-WorstCaseSeconds $limits $linux) s at most")
$judged = Test-StartRecords -Folder $Out -System $packed.System -Expect $expect -Program $packed.Expected -Run $packed.Run -ExitCodes $exitCodes -WindowSeen $windowSeen
$all = @($judged.Failures) + @($failures)
$summary = [Collections.Generic.List[string]]::new()
$summary.Add("### $title`: $($packed.Row) $($packed.Version) ($($packed.Run))")
$summary.Add('')
foreach ($fact in @($judged.Facts) + @($facts)) { $summary.Add("- $fact") }
$summary.Add('')
if ($all.Count -eq 0) {
    $summary.Add($(if ($linux) { 'Passed: the restart, its replacement, the example and its window all ran from the AppImage, with exit code 0.' } else { 'Passed: the restart through open -n and its replacement ran from the app bundle.' }))
} else {
    $summary.Add("Failed ($($all.Count)):")
    foreach ($failure in $all) { $summary.Add("- $failure") }
}
$summary | Set-Content -LiteralPath (Join-Path $Out 'summary.md') -Encoding utf8NoBOM
$summary | ForEach-Object { Write-Host $_ }
if ($env:GITHUB_STEP_SUMMARY) { $summary | Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Encoding utf8 }
Write-Host "Files written: $(@(Get-ChildItem -LiteralPath $Out -Recurse -File | ForEach-Object { [IO.Path]::GetRelativePath($Out, $_.FullName) }) -join ', ')"
if ($all.Count -gt 0) {
    foreach ($failure in $all) { Write-Host "::$annotation title=${title}::$failure" }
    exit 1
}
exit 0
