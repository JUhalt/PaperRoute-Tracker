#requires -Version 7.2
<#
.SYNOPSIS
Runs the recovery check from the packed program: a damaged library, a backup
restored in the recovery panel, and the restart on the restored library
(#421's last box).
.DESCRIPTION
The program is started once with

  --recovery-check <Out>/recovery.json --test-root <a new test root>

It makes a library of three manuscripts and a backup in the test root, cuts the
library's files in half, opens its real main window on them, takes Restore From
Backup... in the recovery panel, presses Open PaperRoute, writes recovery.json
and ends with exit code 0 once the restarted copy waits for the library. The
restarted copy reads the library now on disk with no window and writes
recovery.replacement.json (RecoveryCheck in PaperRoute.ViewModels).

  -PackedRow <folder>  the folder Pack-PaperRoute.ps1 packed a Linux or a macOS
                       row into: the AppImage, or the program inside the bundle
                       unpacked from the zip, by the name the row's record
                       gives (Get-PackedProgram in Test-AppImageStart.ps1).
                       Every record must say startedFrom "APPIMAGE" on Linux
                       and "app bundle" on macOS. Linux needs a display (the
                       workflow uses xvfb-run -a).
  -Program <file>      a published program that runs by itself: the Windows
                       row's publish. Every record must say "process path".

It does not believe the records' own word "passed" alone: it judges every
field that #421 asks for, and the exit code. The expected words come from the
program's source, never from a copy here. It prints both records, writes the
copies' output (logs/) and summary.md into -Out, and ends with exit code 1 and
an error annotation per failure.

The program gives up by itself after RecoveryCheck.Limit (4 minutes) and says
in its record what it waited for, so this script waits longer than that; the
waits are printed, and their sum stays inside the workflow steps' limit
(PackedRecoveryTests holds both).
.EXAMPLE
xvfb-run -a pwsh -NoProfile -File ./.github/scripts/Test-PackedRecovery.ps1 -PackedRow ./artifacts/packed-linux-x64 -Out ./TestResults/recovery
.EXAMPLE
pwsh -NoProfile -File ./.github/scripts/Test-PackedRecovery.ps1 -Program ./artifacts/packed-win-x64/publish/win-x64/PaperRouteTracker.exe -Out ./artifacts/packed-win-x64/recovery
#>
[CmdletBinding()]
param(
    [string] $PackedRow,
    [string] $Program,
    [string] $Out,
    # The waits, in seconds. Only the tests, with their stand-in program, give others.
    [int] $FirstSeconds = 255,
    [int] $ReplacementSeconds = 75,
    [int] $KillSeconds = 3
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Kept before the next line: a dot-sourced script sets its own parameters here
# ($PackedRow and $Out among them), and may set $MyInvocation too.
$forItsFunctions = $MyInvocation.InvocationName -eq '.'
$row = $PackedRow
$target = $Program
$folder = $Out
# Get-Field, Get-SourceConstant, Get-StartExpectations and Get-PackedProgram.
. (Join-Path $PSScriptRoot 'Test-AppImageStart.ps1')

# ------------------------------------------------------------ the judging part

# The words and the number the records must hold, from the program's source.
function Get-RecoveryExpectations([string] $Root) {
    $check = Join-Path $Root 'PaperRoute.ViewModels' 'Startup' 'MidSession' 'RecoveryCheck.cs'
    $start = Get-StartExpectations $Root
    $found = [regex]::Matches((Get-Content -LiteralPath $check -Raw), 'const int ExpectedManuscripts = (\d+);')
    if ($found.Count -ne 1) { throw "$check defines ExpectedManuscripts $($found.Count) times, not once." }
    return [pscustomobject] @{
        AppImage          = $start.AppImage
        AppBundle         = $start.AppBundle
        ProcessPath       = $start.ProcessPath
        Mode              = Get-SourceConstant $check 'Mode'
        FirstRole         = Get-SourceConstant $check 'FirstRole'
        ReplacementRole   = Get-SourceConstant $check 'ReplacementRole'
        HandedOver        = Get-SourceConstant $check 'HandedOver'
        Manuscripts       = [int] $found[0].Groups[1].Value
        ReplacementSuffix = $start.ReplacementSuffix
    }
}

# Judges the two records of one run in a folder. Source is the form every
# record must say it was started from, ExitCode the first copy's exit code as
# this script saw it (null: it was stopped at the limit). Returns the failures,
# each a sentence, and the facts.
function Test-RecoveryRecords {
    param(
        [Parameter(Mandatory)] [string] $Folder,
        [Parameter(Mandatory)] [object] $Expect,
        [Parameter(Mandatory)] [string] $Source,
        [object] $ExitCode
    )
    $failures = [Collections.Generic.List[string]]::new()
    $facts = [Collections.Generic.List[string]]::new()
    function Read-Record([string] $Name, [string] $Whose) {
        $path = Join-Path $Folder $Name
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { $failures.Add("The record $Name is missing: $Whose."); return $null }
        try { $record = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json }
        catch { $failures.Add("The record $Name is not JSON: $($_.Exception.Message)"); return $null }
        if ($null -eq $record) { $failures.Add("The record $Name is empty."); return $null }
        # First, because it says in the program's own words why the rest is not as it should be.
        $problem = Get-Field $record 'error'
        if ($null -ne $problem) { $failures.Add("$Name says: $problem") }
        return $record
    }
    function Test-Value([string] $Name, [object] $Record, [string] $Field, [object] $Wanted, [string] $Meaning) {
        $value = Get-Field $Record $Field
        if ("$value" -cne "$Wanted" -or $null -eq $value) { $failures.Add("$Name has $Field '$value', not '$Wanted': $Meaning.") }
    }

    if ($null -eq $ExitCode) { $failures.Add('The first copy did not end within its limit and was stopped.') }
    elseif ($ExitCode -ne 0) { $failures.Add("The first copy ended with exit code $ExitCode, not 0.") }
    $facts.Add("the first copy's exit code: $(if ($null -eq $ExitCode) { 'none (stopped at the limit)' } else { $ExitCode })")

    $name = 'recovery.json'
    $first = Read-Record $name 'the first copy did not get as far as its record'
    if ($null -ne $first) {
        Test-Value $name $first 'mode' $Expect.Mode 'it is not a record of the recovery check'
        Test-Value $name $first 'role' $Expect.FirstRole 'it is not the first copy''s record'
        Test-Value $name $first 'startedFrom' $Source 'the packed program did not run in the form it was packed in'
        Test-Value $name $first 'panelShown' $true 'the damaged library did not bring up the recovery panel'
        Test-Value $name $first 'offersRestore' $true 'the panel did not offer Restore From Backup'
        Test-Value $name $first 'damagedFileUnchangedAtPanel' $true 'the damaged file was changed before any choice was made'
        Test-Value $name $first 'backupManuscripts' $Expect.Manuscripts 'the confirmation did not count the backup''s manuscripts'
        Test-Value $name $first 'restored' $true 'the backup was not restored'
        Test-Value $name $first 'damagedFileKept' $true 'the damaged file was not kept beside the restored library'
        Test-Value $name $first 'restart' $Expect.HandedOver 'the program did not restart after the restore'
        Test-Value $name $first 'passed' $true 'the program does not call its own check passed'
        $facts.Add("$name`: startedFrom '$(Get-Field $first 'startedFrom')', panel '$(Get-Field $first 'heading')', restored $(Get-Field $first 'restored'), restart '$(Get-Field $first 'restart')'")
    }
    $name = 'recovery' + $Expect.ReplacementSuffix
    $second = Read-Record $name 'the restarted copy did not start, or never took the library'
    if ($null -ne $second) {
        Test-Value $name $second 'mode' $Expect.Mode 'it is not a record of the recovery check'
        Test-Value $name $second 'role' $Expect.ReplacementRole 'it is not the restarted copy''s record'
        Test-Value $name $second 'startedFrom' $Source 'the restarted copy was not started from the packed program'
        $replaced = 0
        if (-not [int]::TryParse("$(Get-Field $second 'restartedBy')", [ref] $replaced) -or $replaced -le 0) { $failures.Add("$name does not name the copy it replaced (restartedBy '$(Get-Field $second 'restartedBy')').") }
        Test-Value $name $second 'manuscripts' $Expect.Manuscripts 'the restarted copy does not run on the restored library'
        Test-Value $name $second 'passed' $true 'the restarted copy does not call its own check passed'
        $facts.Add("$name`: startedFrom '$(Get-Field $second 'startedFrom')', restartedBy $(Get-Field $second 'restartedBy'), $(Get-Field $second 'manuscripts') manuscripts")
    }
    return [pscustomobject] @{ Failures = $failures.ToArray(); Facts = $facts.ToArray() }
}

# The tests dot-source this script for the functions above.
if ($forItsFunctions) { return }

# ------------------------------------------------------------ the run

$clock = [Diagnostics.Stopwatch]::StartNew()
if (-not $folder -or [bool] $row -eq [bool] $target) { throw 'Give -Out (the folder for the records) and either -PackedRow (the folder Pack-PaperRoute.ps1 packed a Linux or macOS row into) or -Program (a published program).' }
$expect = Get-RecoveryExpectations ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..' '..')))
$folder = [IO.Path]::GetFullPath($folder)
if ($row) {
    $packed = Get-PackedProgram ([IO.Path]::GetFullPath($row))
    $file = $packed.File
    $source = if ($packed.System -ceq 'Linux') { $expect.AppImage } else { $expect.AppBundle }
    $what = "$($packed.Row) $($packed.Version) ($($packed.Run))"
    if ($packed.System -ceq 'Linux') {
        # A runner's image may name a Wayland display that no compositor serves
        # (Test-AppImageStart.ps1 does the same).
        $env:WAYLAND_DISPLAY = $null
        if ($packed.Run -ceq 'extracted') {
            Write-Host '::warning title=Packed recovery check::The pack found that this runner cannot mount the AppImage, so this start runs extracted (APPIMAGE_EXTRACT_AND_RUN=1).'
            $env:APPIMAGE_EXTRACT_AND_RUN = '1'
        }
    }
} else {
    $file = [IO.Path]::GetFullPath($target)
    $source = $expect.ProcessPath
    $what = "the published $([IO.Path]::GetFileName($file))"
}
if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "There is no program at $file." }
if ($IsLinux -and -not $env:DISPLAY) { throw 'No DISPLAY is set: run this script under a display (xvfb-run -a), since the check opens the main window.' }

$logs = Join-Path $folder 'logs'
New-Item -ItemType Directory -Force -Path $folder, $logs | Out-Null
$first = Join-Path $folder 'recovery.json'
$second = Join-Path $folder ('recovery' + $expect.ReplacementSuffix)
# The program refuses to replace a record, and an earlier run's must not be read as this one's.
foreach ($path in $first, $second) { Remove-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue }

Write-Host "The program: $file"
Write-Host "Every record must say startedFrom '$source'."
Write-Host "Waits (s): the first copy $FirstSeconds, $KillSeconds more to stop it, the restarted copy's record $ReplacementSeconds; at most $($FirstSeconds + $KillSeconds + $ReplacementSeconds) in all."

# TestRoot's rule: a folder PaperRoute-Test-<8 hex digits> made for the test, directly inside the temporary folder.
$testRoot = Join-Path ([IO.Path]::GetTempPath()) ('PaperRoute-Test-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Path $testRoot | Out-Null
$exitCode = $null
try {
    $arguments = @('--recovery-check', $first, '--test-root', $testRoot)
    Write-Host "Running: $file $($arguments -join ' ')"
    $start = [Diagnostics.ProcessStartInfo]::new($file)
    foreach ($argument in $arguments) { $start.ArgumentList.Add($argument) }
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.WorkingDirectory = $folder
    $process = [Diagnostics.Process]::Start($start)
    # Read beside the waits: the restarted copy keeps these outputs open after the first copy has ended.
    $streams = [ordered] @{ stdout = $process.StandardOutput.ReadToEndAsync(); stderr = $process.StandardError.ReadToEndAsync() }
    if ($process.WaitForExit($FirstSeconds * 1000)) {
        $exitCode = $process.ExitCode
        Write-Host "The first copy ended with exit code $exitCode after $([Math]::Round($clock.Elapsed.TotalSeconds, 1)) s."
        $wait = [Diagnostics.Stopwatch]::StartNew()
        # After a failure no copy was started, so nothing is waited for.
        while ($exitCode -eq 0 -and -not (Test-Path -LiteralPath $second -PathType Leaf) -and $wait.Elapsed.TotalSeconds -lt $ReplacementSeconds) { Start-Sleep -Milliseconds 100 }
        Write-Host "The restarted copy's record: $(if (Test-Path -LiteralPath $second -PathType Leaf) { "there after $([Math]::Round($wait.Elapsed.TotalSeconds, 1)) s more" } else { 'not written' })."
    } else {
        Write-Host "The first copy did not end within $FirstSeconds s; it is stopped with every program it started."
        try { $process.Kill($true) } catch { }
        [void] $process.WaitForExit($KillSeconds * 1000)
    }
    foreach ($name in $streams.Keys) {
        $text = if ($streams[$name].Wait(5000)) { $streams[$name].Result } else { "(the $name was still open 5 s after the last wait)" }
        Set-Content -LiteralPath (Join-Path $logs "$name.txt") -Value $text -Encoding utf8NoBOM
        foreach ($line in @("$text" -split "`r?`n" | Where-Object { $_ } | Select-Object -Last 12)) { Write-Host "  $name | $line" }
    }
    foreach ($path in $first, $second) {
        Write-Host "--- $([IO.Path]::GetFileName($path))$(if (Test-Path -LiteralPath $path -PathType Leaf) { '' } else { ': not written' })"
        if (Test-Path -LiteralPath $path -PathType Leaf) { Get-Content -LiteralPath $path | ForEach-Object { Write-Host "  $_" } }
    }
} finally {
    Remove-Item -LiteralPath $testRoot -Recurse -Force -ErrorAction SilentlyContinue
}

# --- the verdict
$judged = Test-RecoveryRecords -Folder $folder -Expect $expect -Source $source -ExitCode $exitCode
$summary = [Collections.Generic.List[string]]::new()
$summary.Add("### Packed recovery check: $what")
$summary.Add('')
foreach ($fact in $judged.Facts) { $summary.Add("- $fact") }
$summary.Add("- the run took $([Math]::Round($clock.Elapsed.TotalSeconds, 1)) s")
$summary.Add('')
if ($judged.Failures.Count -eq 0) {
    $summary.Add('Passed: the recovery panel restored the backup, and the restarted copy runs on the restored library.')
} else {
    $summary.Add("Failed ($($judged.Failures.Count)):")
    foreach ($failure in $judged.Failures) { $summary.Add("- $failure") }
}
$summary | Set-Content -LiteralPath (Join-Path $folder 'summary.md') -Encoding utf8NoBOM
$summary | ForEach-Object { Write-Host $_ }
if ($env:GITHUB_STEP_SUMMARY) { $summary | Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Encoding utf8 }
if ($judged.Failures.Count -gt 0) {
    foreach ($failure in $judged.Failures) { Write-Host "::error title=Packed recovery check::$failure" }
    exit 1
}
exit 0
