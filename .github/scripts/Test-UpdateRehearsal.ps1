#requires -Version 7.2
<#
.SYNOPSIS
Updates a packed copy of version N-1 to version N from a feed folder, and judges
the record it leaves (release design 2.7 and section 5; build 22 / U1).
.DESCRIPTION
The run: starts the packed program of N-1 (-Program: on Linux the AppImage file,
on macOS the .app bundle, on Windows the program Setup installed,
%LOCALAPPDATA%\<package id>\current\PaperRouteTracker.exe; build 22 / PK3) with --update-check, its test root, the feed folder
that holds N, a new record file and the track. On Linux the AppImage is started
under xvfb-run -a when the host has it; on macOS the bundle is opened with
open -n, as a person opens it. The program checks the feed, downloads,
records, and hands N to Velopack's updater, which waits for it to end, puts N in
the place of N-1 (UpdateNix replaces the AppImage file with mv -f; UpdateMac
swaps the bundle) and starts it again with --update-check-after, the same test
root, feed, record and track. That copy adds its own entry to the record. The
run waits up to -WaitSeconds for that entry.

The judgement (Get-RehearsalVerdict), from the record alone and the hashes:
  - the first copy was installed by Velopack, found N in the feed, downloaded
    only deltas (a delta was applied), and handed N to the updater (exit code 0);
  - the restarted copy came within the wait, was installed by Velopack, is
    version N by Velopack (UpdateManager.CurrentVersion: the program's own
    assembly version is the same in N-1 and N, which come from one publish), was
    started from the same path as N-1, found nothing newer, and ended with exit
    code 0;
  - on Linux, the file at that path now has the hash of N's AppImage (-NewProgram).
On macOS the run also records, after the swap, xattr -l on the bundle and its
main program, and codesign --verify on each Mach-O file of the bundle; these
are recorded and not judged.

The verdict goes to update-rehearsal.json in -Out with the record, and to the
job's summary. A failed judgement exits 1, unless -ReportOnly, which writes
it as a warning and exits 0.

-SelfTest judges canned records, one that passes and one per fault, and needs
no program: the Windows Build job runs it on every pull request.
.EXAMPLE
pwsh -NoProfile -File ./.github/scripts/Test-UpdateRehearsal.ps1 -Program /tmp/PaperRoute-Test-0123abcd/app.AppImage -NewProgram ./n/releases/app.AppImage -Feed /tmp/PaperRoute-Test-0123abcd/feed -TestRoot /tmp/PaperRoute-Test-0123abcd -Version 1.1.0-ci.7.2 -Out ./artifacts/update-rehearsal
.EXAMPLE
pwsh -NoProfile -File ./.github/scripts/Test-UpdateRehearsal.ps1 -SelfTest
#>
[CmdletBinding(DefaultParameterSetName = 'Run')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Run')] [string] $Program,
    [Parameter(Mandatory, ParameterSetName = 'Run')] [string] $Feed,
    [Parameter(Mandatory, ParameterSetName = 'Run')] [string] $TestRoot,
    [Parameter(Mandatory, ParameterSetName = 'Run')] [string] $Version,
    [Parameter(Mandatory, ParameterSetName = 'Run')] [string] $Out,
    [Parameter(ParameterSetName = 'Run')] [ValidateSet('preview', 'stable')] [string] $Track = 'preview',
    [Parameter(ParameterSetName = 'Run')] [string] $NewProgram,
    [Parameter(ParameterSetName = 'Run')] [ValidateRange(1, 600)] [int] $WaitSeconds = 120,
    [Parameter(ParameterSetName = 'Run')] [switch] $ReportOnly,
    [Parameter(Mandatory, ParameterSetName = 'SelfTest')] [switch] $SelfTest
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Get-Field([object] $Object, [string] $Name) {
    if ($null -eq $Object) { return $null }
    if ($Object -is [Collections.IDictionary]) { return $(if ($Object.Contains($Name)) { $Object[$Name] } else { $null }) }
    $property = $Object.PSObject.Properties[$Name]
    if ($null -eq $property) { return $null }
    return $property.Value
}

# Two paths name the same place: equal, or equal once macOS's /private
# prefix (where /var and /tmp lead) and a trailing separator are set aside;
# on Windows, whose paths ignore case, equal but for case.
function Test-SamePath([string] $Left, [string] $Right, [switch] $IgnoreCase) {
    if (-not $Left -or -not $Right) { return $false }
    $a = $Left.TrimEnd('/', '\')
    $b = $Right.TrimEnd('/', '\')
    if ($IgnoreCase) { return $a -ieq $b }
    return $a -ceq $b -or "/private$a" -ceq $b -or $a -ceq "/private$b"
}

# On Windows a copy names its install root as the place it started from
# (Velopack's root folder, which holds current\ and Update.exe), not its
# program file: the root is two folders above <root>\current\<program>. Cut
# as text, so that the self-test gives the same answer on every system.
function Get-WindowsInstallRoot([string] $ProgramPath) {
    $path = $ProgramPath.TrimEnd('/', '\')
    foreach ($step in 1, 2) {
        $cut = $path.LastIndexOfAny([char[]] @('\', '/'))
        if ($cut -le 0) { return $path }
        $path = $path.Substring(0, $cut)
    }
    return $path
}

<#
.SYNOPSIS
The judgement of one rehearsal: Passed, and Problems as sentences.
.PARAMETER Entries
The record's entries, as read from its JSON array.
.PARAMETER System
Linux, macOS or Windows; on Linux the file's hash is judged too, on Windows
the path is compared without case.
.PARAMETER Program
The path N-1 was started from, where the restarted copy must have started. On
Windows the copy names its install root, so the root above this path's
current\ folder is what the record is compared with.
#>
function Get-RehearsalVerdict {
    param(
        [AllowEmptyCollection()] [object[]] $Entries,
        [Parameter(Mandatory)] [ValidateSet('Linux', 'macOS', 'Windows')] [string] $System,
        [Parameter(Mandatory)] [string] $Version,
        [Parameter(Mandatory)] [string] $Program,
        [string] $FileSha256,
        [string] $NewSha256,
        [int] $WaitSeconds = 120
    )
    $problems = [Collections.Generic.List[string]]::new()
    $entries = @($Entries | Where-Object { $null -ne $_ })
    $firsts = @($entries | Where-Object { (Get-Field $_ 'copy') -ceq 'first' })
    $restarts = @($entries | Where-Object { (Get-Field $_ 'copy') -ceq 'restarted' })
    $others = $entries.Count - $firsts.Count - $restarts.Count
    if ($others -gt 0) { $problems.Add("The record holds $others entries that are neither the first copy's nor the restarted copy's.") }

    if ($firsts.Count -ne 1) {
        $problems.Add("The record holds $($firsts.Count) entries of the first copy, not one.")
        $first = $null
    } else {
        $first = $firsts[0]
        if ((Get-Field $first 'installed') -ne $true) { $problems.Add("The first copy says Velopack did not install it ($(Get-Field $first 'outcome')).") }
        if ((Get-Field $first 'exitCode') -ne 0) { $problems.Add("The first copy ended with exit code $(Get-Field $first 'exitCode'): $(Get-Field $first 'outcome').") }
        $before = [string] (Get-Field $first 'velopackVersion')
        if (-not $before -or $before -ceq $Version) { $problems.Add("The first copy is version '$before' by Velopack, not a version before $Version.") }
        if ([string] (Get-Field $first 'found') -cne $Version) { $problems.Add("The first copy found '$(Get-Field $first 'found')' in the feed, not $Version.") }
        if ((Get-Field $first 'deltaApplied') -ne $true) { $problems.Add("No delta was applied: the first copy downloaded '$(@(Get-Field $first 'downloaded') -join ', ')'.") }
    }

    if ($restarts.Count -eq 0) {
        $problems.Add("No restarted copy wrote to the record within $WaitSeconds s: Velopack's updater did not put $Version in place and start it.")
    } elseif ($restarts.Count -gt 1) {
        $problems.Add("The record holds $($restarts.Count) entries of a restarted copy, not one.")
    } else {
        $after = $restarts[0]
        if ((Get-Field $after 'installed') -ne $true) { $problems.Add('The restarted copy says Velopack did not install it.') }
        if ([string] (Get-Field $after 'velopackVersion') -cne $Version) { $problems.Add("The restarted copy is version '$(Get-Field $after 'velopackVersion')' by Velopack, not $Version.") }
        $place = if ($System -ceq 'Windows') { Get-WindowsInstallRoot $Program } else { $Program }
        if (-not (Test-SamePath ([string] (Get-Field $after 'startedFrom')) $place -IgnoreCase:($System -ceq 'Windows'))) { $problems.Add("The restarted copy started from '$(Get-Field $after 'startedFrom')', not from '$place', where N-1 was.") }
        if ($null -ne $first -and (Get-Field $after 'processId') -eq (Get-Field $first 'processId')) { $problems.Add('The restarted copy has the first copy''s process id.') }
        if ((Get-Field $after 'exitCode') -ne 0) { $problems.Add("The restarted copy ended with exit code $(Get-Field $after 'exitCode'): $(Get-Field $after 'outcome').") }
    }

    if ($System -ceq 'Linux') {
        if (-not $NewSha256) { $problems.Add("No hash of $Version's AppImage was given, so the updated file cannot be compared with it.") }
        elseif ($FileSha256 -cne $NewSha256) { $problems.Add("The file at '$Program' has the SHA-256 '$FileSha256', not that of $Version's AppImage ('$NewSha256').") }
    }
    return [pscustomobject] @{ Passed = ($problems.Count -eq 0); Problems = $problems.ToArray() }
}

<#
.SYNOPSIS
The bundle's main program: Contents/MacOS/<the matrix's program>, or $null when
the bundle has no such file. Contents/MacOS holds every published file, so the
program is found by its name, as the packing script builds it.
#>
function Get-BundleProgram([string] $Bundle, [string] $Name) {
    $path = Join-Path $Bundle 'Contents' 'MacOS' $Name
    return $(if (Test-Path -LiteralPath $path -PathType Leaf) { $path } else { $null })
}

# ------------------------------------------------------------------ self-test

if ($SelfTest) {
    $cannedProgram = '/tmp/PaperRoute-Test-0123abcd/app.AppImage'
    $n = '1.1.0-ci.7.2'
    $hash = 'ab' * 32
    function New-Entries {
        $first = [ordered] @{ copy = 'first'; processId = 100; installed = $true; velopackVersion = '1.1.0-ci.7.1'; found = $n; deltaBase = '1.1.0-ci.7.1'; downloaded = @("Delta $n"); deltaApplied = $true; startedFrom = $cannedProgram; exitCode = 0; outcome = "applying ${n}: Velopack's updater waits for this copy to end" }
        $after = [ordered] @{ copy = 'restarted'; processId = 200; installed = $true; velopackVersion = $n; found = $null; startedFrom = $cannedProgram; exitCode = 0; outcome = 'restarted: the feed offers nothing newer' }
        return [pscustomobject] @{ First = $first; After = $after }
    }
    # Each case: a name, a change to the canned pair, the system, the file's
    # hash, and the words a failure must hold (none for a pass).
    $cases = @(
        @{ Name = 'a Linux update in place'; Change = {}; System = 'Linux'; File = $hash; Expect = $null }
        @{ Name = 'a Mac update in place, the bundle under /private'; Change = { param($e) $e.After.startedFrom = "/private$cannedProgram/" }; System = 'macOS'; File = $null; Expect = $null }
        @{ Name = 'no restarted copy'; Change = { param($e) $e.After = $null }; System = 'Linux'; File = $hash; Expect = 'No restarted copy' }
        @{ Name = 'a restarted copy still on N-1'; Change = { param($e) $e.After.velopackVersion = '1.1.0-ci.7.1' }; System = 'Linux'; File = $hash; Expect = 'not 1.1.0-ci.7.2' }
        @{ Name = 'the assembly version taken for Velopack''s'; Change = { param($e) $e.After.velopackVersion = '1.1.0-ci.7' }; System = 'Linux'; File = $hash; Expect = 'by Velopack, not 1.1.0-ci.7.2' }
        @{ Name = 'a restarted copy elsewhere'; Change = { param($e) $e.After.startedFrom = '/tmp/PaperRoute-Test-0123abcd/other.AppImage' }; System = 'Linux'; File = $hash; Expect = 'started from' }
        @{ Name = 'a full package instead of a delta'; Change = { param($e) $e.First.downloaded = @("Full $n"); $e.First.deltaApplied = $false }; System = 'Linux'; File = $hash; Expect = 'No delta was applied' }
        @{ Name = 'a file that is not N''s'; Change = {}; System = 'Linux'; File = ('cd' * 32); Expect = 'SHA-256' }
        @{ Name = 'no hash of N'; Change = {}; System = 'Linux'; File = $hash; NoNew = $true; Expect = 'No hash' }
        @{ Name = 'a copy Velopack did not install'; Change = { param($e) $e.First.installed = $false; $e.First.exitCode = 2; $e.First.outcome = 'not installed'; $e.After = $null }; System = 'Linux'; File = $hash; Expect = 'did not install' }
        @{ Name = 'a feed that still offers more'; Change = { param($e) $e.After.exitCode = 1; $e.After.found = '1.1.0-ci.7.3' }; System = 'macOS'; File = $null; Expect = 'restarted copy ended with exit code 1' }
        @{ Name = 'a first copy that failed'; Change = { param($e) $e.First.exitCode = 1; $e.First.outcome = 'failed: IOException: disk full' }; System = 'Linux'; File = $hash; Expect = 'disk full' }
        @{ Name = 'a feed without N'; Change = { param($e) $e.First.found = '1.1.0-ci.7.1' }; System = 'Linux'; File = $hash; Expect = 'found ''1.1.0-ci.7.1''' }
        @{ Name = 'a second first copy'; Change = { param($e) $e.Extra = $e.First }; System = 'Linux'; File = $hash; Expect = '2 entries of the first copy' }
        @{ Name = 'one process for both copies'; Change = { param($e) $e.After.processId = 100 }; System = 'Linux'; File = $hash; Expect = 'process id' }
        @{ Name = 'an entry of neither copy'; Change = { param($e) $e.Extra = [ordered] @{ copy = 'other'; processId = 300; exitCode = 0 } }; System = 'Linux'; File = $hash; Expect = 'neither the first copy''s nor the restarted copy''s' }
        @{ Name = 'a second restarted copy'; Change = { param($e) $e.Extra = $e.After }; System = 'Linux'; File = $hash; Expect = '2 entries of a restarted copy, not one' }
        @{ Name = 'a restarted copy Velopack did not install'; Change = { param($e) $e.After.installed = $false }; System = 'Linux'; File = $hash; Expect = 'restarted copy says Velopack did not install' }
        @{ Name = 'a Windows update in place, the install root as Velopack names it'; Program = 'C:\Users\runner\AppData\Local\JUhalt.PaperRouteTracker.Rehearsal\current\PaperRouteTracker.exe'; Change = { param($e) $e.After.startedFrom = 'C:\Users\runner\AppData\Local\JUhalt.PaperRouteTracker.Rehearsal' }; System = 'Windows'; File = $null; Expect = $null }
        @{ Name = 'a Windows update in place, the install root in other case'; Program = 'C:\Users\runner\AppData\Local\JUhalt.PaperRouteTracker.Rehearsal\current\PaperRouteTracker.exe'; Change = { param($e) $e.After.startedFrom = 'C:\Users\runner\AppData\Local\juhalt.paperroutetracker.rehearsal\' }; System = 'Windows'; File = $null; Expect = $null }
        @{ Name = 'a Windows copy restarted elsewhere'; Program = 'C:\Users\runner\AppData\Local\JUhalt.PaperRouteTracker.Rehearsal\current\PaperRouteTracker.exe'; Change = { param($e) $e.After.startedFrom = 'C:\Users\runner\AppData\Local\Other' }; System = 'Windows'; File = $null; Expect = 'started from' }
        @{ Name = 'a Windows copy that names its program file, not its install root'; Program = 'C:\Users\runner\AppData\Local\JUhalt.PaperRouteTracker.Rehearsal\current\PaperRouteTracker.exe'; Change = { param($e) $e.After.startedFrom = 'C:\Users\runner\AppData\Local\JUhalt.PaperRouteTracker.Rehearsal\current\PaperRouteTracker.exe' }; System = 'Windows'; File = $null; Expect = 'started from' }
        @{ Name = 'a Linux path in other case'; Change = { param($e) $e.After.startedFrom = $cannedProgram.ToUpperInvariant() }; System = 'Linux'; File = $hash; Expect = 'started from' }
        @{ Name = 'a first copy that is N already'; Change = { param($e) $e.First.velopackVersion = $n }; System = 'Linux'; File = $hash; Expect = 'not a version before 1.1.0-ci.7.2' }
    )
    $failed = 0
    foreach ($case in $cases) {
        $pair = New-Entries
        $pair | Add-Member -NotePropertyName Extra -NotePropertyValue $null
        & $case.Change $pair
        # Through JSON, as the record is read.
        $json = ConvertTo-Json -Depth 5 -InputObject @(@($pair.First, $pair.After, $pair.Extra) | Where-Object { $null -ne $_ })
        $entries = @(ConvertFrom-Json -InputObject $json)
        $newSha = if ($case.ContainsKey('NoNew')) { '' } else { $hash }
        $program = if ($case.ContainsKey('Program')) { $case.Program } else { $cannedProgram }
        $verdict = Get-RehearsalVerdict -Entries $entries -System $case.System -Version $n -Program $program -FileSha256 $case.File -NewSha256 $newSha
        $said = $verdict.Problems -join ' '
        $ok = if ($null -eq $case.Expect) { $verdict.Passed } else { -not $verdict.Passed -and $said.Contains($case.Expect, [StringComparison]::Ordinal) }
        if ($ok) { Write-Host "PASS  $($case.Name)$(if ($said) { ": $said" })" } else { $failed++; Write-Host "FAIL  $($case.Name): passed $($verdict.Passed); $said" }
    }
    # The program whose attributes are recorded after the swap: the one the
    # matrix names, not the first file of Contents/MacOS (a DLL or a dylib).
    $bundle = Join-Path ([IO.Path]::GetTempPath()) ('update-rehearsal-self-test-' + [guid]::NewGuid().ToString('N').Substring(0, 8)) 'PaperRoute.app'
    $macOS = Join-Path $bundle 'Contents' 'MacOS'
    $extra = 0
    try {
        New-Item -ItemType Directory -Force -Path $macOS | Out-Null
        foreach ($name in 'Avalonia.Base.dll', 'libSkiaSharp.dylib', 'PaperRouteTracker', 'sq.version', 'UpdateMac') { Set-Content -LiteralPath (Join-Path $macOS $name) -Value '' }
        $checks = @(
            @{ Name = 'the bundle''s program among the published files'; Got = (Get-BundleProgram -Bundle $bundle -Name 'PaperRouteTracker'); Want = (Join-Path $macOS 'PaperRouteTracker') }
            @{ Name = 'a bundle without the program'; Got = (Get-BundleProgram -Bundle $bundle -Name 'Missing'); Want = $null }
        )
        foreach ($check in $checks) {
            $extra++
            if ($check.Got -ceq $check.Want) { Write-Host "PASS  $($check.Name): '$($check.Got)'" } else { $failed++; Write-Host "FAIL  $($check.Name): '$($check.Got)', not '$($check.Want)'" }
        }
    } finally {
        Remove-Item -LiteralPath (Split-Path $bundle) -Recurse -Force -ErrorAction SilentlyContinue
    }
    Write-Host "Update rehearsal self-test: $($cases.Count + $extra - $failed) of $($cases.Count + $extra) cases as expected."
    if ($failed -gt 0) { exit 1 }
    exit 0
}

# ------------------------------------------------------------------ the run

Import-Module (Join-Path $PSScriptRoot 'ReleaseRules.psm1') -Force
$system = if ($IsLinux) { 'Linux' } elseif ($IsMacOS) { 'macOS' } else { 'Windows' }
$root = [IO.Path]::GetFullPath($TestRoot)
$programPath = [IO.Path]::GetFullPath($Program).TrimEnd('/')
$feedPath = [IO.Path]::GetFullPath($Feed)
$record = Join-Path $root 'update-record.json'
$outPath = [IO.Path]::GetFullPath($Out)
if (-not (Test-Path -LiteralPath $programPath)) { throw "There is no program at '$programPath'." }
if (-not (Test-Path -LiteralPath $feedPath -PathType Container)) { throw "There is no feed folder at '$feedPath'." }
if (Test-Path -LiteralPath $record) { throw "'$record' exists already; the rehearsal needs a new record." }
New-Item -ItemType Directory -Force -Path $outPath | Out-Null
$newSha = if ($NewProgram) { (Get-FileHash -LiteralPath $NewProgram -Algorithm SHA256).Hash.ToLowerInvariant() } else { '' }

$arguments = @('--update-check', '--test-root', $root, '--feed', $feedPath, '--record', $record, '--track', $Track)
if ($system -ceq 'macOS') {
    # open returns at once; the program's own output (a refusal, say) goes to
    # these two files, kept with the record.
    $file = 'open'
    $startArguments = @('-n', '--stdout', (Join-Path $outPath 'first-copy-program-stdout.txt'), '--stderr', (Join-Path $outPath 'first-copy-program-stderr.txt'), $programPath, '--args') + $arguments
} elseif (Get-Command 'xvfb-run' -CommandType Application -ErrorAction SilentlyContinue) {
    $file = 'xvfb-run'
    $startArguments = @('-a', $programPath) + $arguments
} else {
    $file = $programPath
    $startArguments = $arguments
}
Write-Host "Running: $file $($startArguments -join ' ')"
$deadline = [DateTime]::UtcNow.AddSeconds($WaitSeconds)
$start = [Diagnostics.ProcessStartInfo]::new($file)
foreach ($argument in $startArguments) { $start.ArgumentList.Add($argument) }
$start.UseShellExecute = $false
$start.RedirectStandardOutput = $true
$start.RedirectStandardError = $true
$process = [Diagnostics.Process]::Start($start)
$stdout = $process.StandardOutput.ReadToEndAsync()
$stderr = $process.StandardError.ReadToEndAsync()
$ended = $process.WaitForExit([int] [Math]::Max(1000, ($deadline - [DateTime]::UtcNow).TotalMilliseconds))
$firstExit = if ($ended) { $process.ExitCode } else { $null }
if (-not $ended) { try { $process.Kill($true) } catch { } }
foreach ($pair in @(@('first-copy-stdout.txt', $stdout), @('first-copy-stderr.txt', $stderr))) {
    $text = if ($pair[1].Wait(10000)) { $pair[1].Result } else { '(the output did not end)' }
    Set-Content -LiteralPath (Join-Path $outPath $pair[0]) -Value $text -Encoding utf8NoBOM
    $text -split '\r?\n' | Where-Object { $_.Trim() } | Select-Object -Last 10 | ForEach-Object { Write-Host "  $_" }
}
Write-Host "The start ($file) ended: $ended, exit code $firstExit."

# The record, read whole each time (the program replaces it through a
# temporary file), until the restarted copy's entry is there, the first copy
# has ended without handing over, or the wait is over.
function Read-Record {
    if (-not (Test-Path -LiteralPath $record -PathType Leaf)) { return @() }
    try { return @(Get-Content -LiteralPath $record -Raw | ConvertFrom-Json) } catch { return @() }
}
$entries = @()
while ($true) {
    $entries = @(Read-Record)
    $restarted = @($entries | Where-Object { (Get-Field $_ 'copy') -ceq 'restarted' -and $null -ne (Get-Field $_ 'exitCode') })
    $handedOver = @($entries | Where-Object { (Get-Field $_ 'copy') -ceq 'first' -and (Get-Field $_ 'exitCode') -eq 0 })
    $firstDone = @($entries | Where-Object { (Get-Field $_ 'copy') -ceq 'first' })
    if ($restarted.Count -gt 0) { break }
    if ($firstDone.Count -gt 0 -and $handedOver.Count -eq 0) { break }
    if ($ended -and $firstExit -ne 0 -and $firstDone.Count -eq 0) { break }
    if ([DateTime]::UtcNow -ge $deadline) { break }
    Start-Sleep -Milliseconds 500
}
$waited = [Math]::Round($WaitSeconds - [Math]::Max(0, ($deadline - [DateTime]::UtcNow).TotalSeconds), 1)
if ($system -ceq 'macOS') {
    foreach ($name in 'first-copy-program-stdout.txt', 'first-copy-program-stderr.txt') {
        $path = Join-Path $outPath $name
        if (Test-Path -LiteralPath $path -PathType Leaf) {
            Write-Host "${name}:"
            Get-Content -LiteralPath $path -Tail 10 | ForEach-Object { Write-Host "  $_" }
        } else {
            Write-Host "${name}: open wrote no such file."
        }
    }
}

$fileSha = ''
$report = [ordered] @{ system = $system; program = $programPath; version = $Version; track = $Track; waitedSeconds = $waited; firstStartExitCode = $firstExit }
if ($system -ceq 'Linux') {
    $fileSha = if (Test-Path -LiteralPath $programPath -PathType Leaf) { (Get-FileHash -LiteralPath $programPath -Algorithm SHA256).Hash.ToLowerInvariant() } else { '' }
    $report.fileSha256 = $fileSha
    $report.newSha256 = $newSha
} elseif ($system -ceq 'macOS') {
    # After the swap: the extended attributes (a quarantine mark would make
    # Gatekeeper ask) and each Mach-O file's own signature. Recorded only.
    $ErrorActionPreference = 'Continue'
    # The app opened with open -n gets launchd's environment, not this
    # shell's; start-up refuses a test root outside the app's own temporary
    # folder, so a difference here names that cause at once.
    $report.tmpdirHere = "$env:TMPDIR"
    $report.tmpdirLaunchd = (@(& launchctl getenv TMPDIR 2>&1 | ForEach-Object { "$_" }) -join ' / ')
    Write-Host "TMPDIR here: '$($report.tmpdirHere)'; launchd's, which open -n gives the app: '$($report.tmpdirLaunchd)'."
    $mainName = [string] (Read-ReleaseMatrix).program
    $mainPath = Get-BundleProgram -Bundle $programPath -Name $mainName
    $report.xattrBundle = @(& xattr -l $programPath 2>&1 | ForEach-Object { "$_" })
    $report.xattrProgram = $(if ($mainPath) { @(& xattr -l $mainPath 2>&1 | ForEach-Object { "$_" }) } else { @("no $mainName in Contents/MacOS") })
    $signatures = [ordered] @{}
    foreach ($candidate in @(Get-ChildItem -LiteralPath (Join-Path $programPath 'Contents') -Recurse -File -ErrorAction SilentlyContinue | Sort-Object FullName)) {
        if ($candidate.LinkType) { continue }
        $header = [byte[]]::new(4)
        $stream = [IO.File]::OpenRead($candidate.FullName)
        try { $count = $stream.Read($header, 0, 4) } finally { $stream.Dispose() }
        if ($count -ne 4 -or -not (Test-MachOHeader -Header $header)) { continue }
        $said = @(& codesign --verify --verbose=2 $candidate.FullName 2>&1 | ForEach-Object { "$_" }) -join ' / '
        $signatures[[IO.Path]::GetRelativePath($programPath, $candidate.FullName)] = "exit code ${LASTEXITCODE}: $said"
    }
    $report.codesignAfterSwap = $signatures
    $invalid = @($signatures.Keys | Where-Object { -not $signatures[$_].StartsWith('exit code 0:', [StringComparison]::Ordinal) })
    Write-Host "After the swap: $($signatures.Count) Mach-O files, $($invalid.Count) fail codesign --verify$(if ($invalid.Count) { ': ' + ($invalid -join ', ') }); xattr -l on the bundle: $(if ($report.xattrBundle.Count) { $report.xattrBundle -join ' / ' } else { 'none' })."
    $ErrorActionPreference = 'Stop'
}

$verdict = Get-RehearsalVerdict -Entries $entries -System $system -Version $Version -Program $programPath -FileSha256 $fileSha -NewSha256 $newSha -WaitSeconds $WaitSeconds
$report.passed = $verdict.Passed
$report.problems = $verdict.Problems
$report.record = $entries
$report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $outPath 'update-rehearsal.json') -Encoding utf8NoBOM
if (Test-Path -LiteralPath $record -PathType Leaf) { Copy-Item -LiteralPath $record -Destination (Join-Path $outPath 'update-record.json') -Force }

$lines = [Collections.Generic.List[string]]::new()
$lines.Add("### Update rehearsal on $system ($Version)")
$lines.Add('')
foreach ($entry in $entries) {
    $lines.Add("- $(Get-Field $entry 'copy'): Velopack version $(Get-Field $entry 'velopackVersion'), assembly $(Get-Field $entry 'assemblyVersion'), exit code $(Get-Field $entry 'exitCode'), delta applied $(Get-Field $entry 'deltaApplied'): $(Get-Field $entry 'outcome')")
}
$lines.Add($(if ($verdict.Passed) { "Passed after $waited s." } else { "Failed after $waited s: $($verdict.Problems -join ' ')" }))
$lines | ForEach-Object { Write-Host $_ }
if ($env:GITHUB_STEP_SUMMARY) { $lines | Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Encoding utf8 }
if ($verdict.Passed) { exit 0 }
$annotation = if ($ReportOnly) { 'warning' } else { 'error' }
Write-Host "::$annotation title=Update rehearsal on $system::$($verdict.Problems -join ' ')"
if ($ReportOnly) { exit 0 }
exit 1
