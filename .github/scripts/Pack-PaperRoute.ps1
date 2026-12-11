#requires -Version 7.2
<#
.SYNOPSIS
Publish, check, pack and start one row of the new app (release design 2.4).
.DESCRIPTION
The one way a row of PaperRoute Tracker is published and packed, so that a test
package and a released package come from the same lines. CI runs it on every
pull request; the release workflow will run it too.

In ci mode, for the Linux row (build 22 / PK1b), it:
  1. reads the row and identity from packaging/release-matrix.json and refuses
     what it cannot do on this host;
  2. publishes PaperRoute.Desktop self-contained for the row's runtime under the
     shipped name PaperRouteTracker (-p:PaperRouteShipName=true);
  3. checks the publish: the versions of the program, the view models and the
     core, the platform assembly and the native files;
  4. runs the published program's --self-check, which opens no window;
  5. packs the publish with vpk at the matrix's pin;
  6. checks the package: exactly the expected assets, a feed that names this
     build, the AppImage inside the full package, and the files inside the
     AppImage (every published file vpk keeps, unchanged, and none of those
     it leaves out, such as createdump; Velopack's own files; the desktop
     entry);
  7. starts the packed AppImage: --self-check, then a real window through
     Show-TrialWindowOnLinux.ps1 under its own virtual display, and checks that
     Velopack found the package the program runs from;
  8. writes the row record row-<rid>.json.

The AppImage runs mounted through FUSE, and extracted (APPIMAGE_EXTRACT_AND_RUN=1)
only when the host cannot mount it; the record says which. A failed step stops
the script with an error that names the step and the cause, and the record then
names the failed step.

For the two Mac rows, osx-arm64 and osx-x64 (build 22 / PK2, release design
2.5.1), on a Mac, it also makes the bundle's icon (an .icns, with sips and
iconutil, from ManuscriptPipeline/Assets/PaperRoute.png), signs ad hoc every
Mach-O file of the publish whose signature is not valid, fills the bundle's
Info.plist from packaging/macos/Info.plist.template, and packs with vpk
signing ad hoc (--signAppIdentity -), so that vpk seals the finished bundle
with codesign --deep, which signs every file in Contents/MacOS again (a file
that is not Mach-O in its extended attributes). Its checks: the zip holds one
"<title>.app" with that Info.plist, that icon, the publish and Velopack's own
files (each published file that is not Mach-O unchanged; each Mach-O file
still Mach-O, since the seal re-signs it); the zip's bundle passes codesign
--verify --deep --strict and is signed ad hoc under the identity's bundle id;
every Mach-O file of the zip's bundle passes codesign --verify; the bundle
inside the full package holds the same Mach-O files, byte for byte, and each
of them but the main program passes codesign --verify (for the main program
codesign verifies the whole bundle, whose seal the package breaks, so that
answer is only recorded). A failed
signature check is held, not thrown, so that the start below still shows
whether such a bundle starts; the step 'signature verdict' after the start
then fails the run with every held failure. The start:
the packed program's --self-check, then the bundle opened with open -n through
Show-TrialWindowOnMac.ps1, once for its example window (-Part Window) and once
for --platform-check (-Part PlatformCheck), and Velopack's log shows that the
opened bundle found its own package. No Apple certificate and no notarisation:
an ad hoc signature identifies no one; it meets Apple silicon's rule that code
be signed.

-DryRun prints the commands it would run and runs nothing: no publish, no pack,
no file written. -HostSystem stands in for this host's system, for tests, and
only with -DryRun: a real run always packs for the host it runs on.

-PublishDirectory packs an earlier publish again instead of publishing (build
22 / U1, release design 2.4): the update rehearsal packs N-1 and N from one
publish. The payload checks then judge the publish against its own version, read
from the program's informational version, not against -Version; every other
step runs as for a new publish. On a Mac the ad hoc signing step signs that
publish in place.

The output folder must be new or empty, so that no earlier package becomes a
base by chance, with one exception for a base given on purpose: a folder that
holds only releases/ with earlier full packages of this package id and channel
("<id>-<version>-<channel>-full.nupkg"), each lower than -Version and a base the
delta rule allows (never below 1.1.0-0). vpk then makes a delta from the highest
of them, the expected assets include it, and the feed lists those packages, this
build's full package and its delta.

For the Windows row, win-x64 (build 22 / PK3), on Windows, it packs with the
.ico (ManuscriptPipeline/Assets/PaperRoute.ico) and --noPortable true, so that
the Setup is the one download. Its checks: the Setup is a Windows program, and
the full package's lib/app holds every published file vpk keeps, unchanged,
none of those it leaves out (createdump and the native .pdb files), the
program, Squirrel.exe and sq.version. The start: Setup --silent installs per
user into %LOCALAPPDATA%\<package id> (a root already there is refused), the
copy Setup starts on its own is stopped, the installed program runs
--self-check, then Show-TrialWindowOnWindows.ps1 opens its window
(--example --window-check) and runs --platform-check, and Velopack's log, copied into
logs/, shows that the installed program found its own package. The step
'uninstall' then removes it with Update.exe --uninstall --silent, which a failed
step also does. CI judges this row's steps up to the packed signature checks
and reports the rest (Get-PackRecordVerdict).

-SkipFileDialog, for a Mac row only (macOS design MC2, #451), passes
-SkipFileDialog to the platform check's window call: GitHub's hosted Intel Mac
never draws the file panel, so the check leaves the dialog out and says so.

The release workflow's build jobs (RW2A) pack in rehearsal or release mode. Both
take the notes the workflow gives (-ReleaseNotes); only ci mode writes its own.
release mode packs a tag's version with the release identity, never a CI or
rehearsal version. rehearsal mode packs a rehearsal's version (release design
2.6): <A.B.C>-rehearsal.<run number> on the Preview track, <A.B>.<run number> on
the Stable one. It also passes -p:AssemblyVersion and -p:FileVersion, set to the
numeric version, because the core and Platform set both to 1.1.0.0 in their
project files, and a Stable rehearsal's numeric version differs from that. The
mode candidate belongs to a later pull request (CS1) and is refused until then.
.EXAMPLE
pwsh -NoProfile -File ./.github/scripts/Pack-PaperRoute.ps1 -Rid linux-x64 -Mode ci -Identity rehearsal -Track preview -Version 1.1.0-ci.7 -OutputDirectory ./artifacts/packed-linux-x64
.EXAMPLE
pwsh -NoProfile -File ./.github/scripts/Pack-PaperRoute.ps1 -Rid osx-arm64 -Mode ci -Identity rehearsal -Track preview -Version 1.1.0-ci.7 -OutputDirectory ./artifacts/packed-osx-arm64
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Rid,
    [Parameter(Mandatory)] [string] $Mode,
    [Parameter(Mandatory)] [string] $Identity,
    [Parameter(Mandatory)] [string] $Track,
    [Parameter(Mandatory)] [string] $Version,
    [Parameter(Mandatory)] [string] $OutputDirectory,
    [string] $ReleaseNotes,
    [string] $PublishDirectory,
    [switch] $DryRun,
    [string] $HostSystem,
    [switch] $SkipFileDialog
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
Import-Module (Join-Path $PSScriptRoot 'ReleaseRules.psm1') -Force

function New-PackError([string] $Rule, [string] $Message) {
    return [InvalidOperationException]::new("Rule '$Rule': $Message")
}

# A command line as a person would type it: a word with a space or a quote
# is put in double quotes.
function Format-CommandLine([string[]] $Words) {
    return @($Words | ForEach-Object { if ($_ -eq '' -or $_ -match '[\s"'']') { '"' + ($_ -replace '"', '\"') + '"' } else { $_ } }) -join ' '
}

# ------------------------------------------------------------ what this run may do

if ($HostSystem -and -not $DryRun) {
    throw (New-PackError 'stand-in host only in a dry run' "-HostSystem '$HostSystem' stands in for this host in a dry run only; a real run packs for the host it runs on, so leave it out or add -DryRun.")
}
$modes = @('ci', 'candidate', 'rehearsal', 'release')
if ($Mode -cnotin $modes) { throw (New-PackError 'known mode' "'$Mode' is not a mode of this script; its modes are $($modes -join ', ').") }
if ($Mode -ceq 'candidate') { throw (New-PackError 'not built yet' "Mode '$Mode' is not built yet (CS1); this script packs in ci, rehearsal and release mode.") }
$matrix = Read-ReleaseMatrix
$row = Get-ReleaseRow -Matrix $matrix -Rid $Rid
$system = Get-ReleaseSystem -Rid $Rid
if ($SkipFileDialog -and $system -cne 'macOS') {
    throw (New-PackError 'file dialog left out on a Mac only' "-SkipFileDialog is for a Mac row on GitHub's hosted Intel Mac (#451); the row '$Rid' always tries its file dialog.")
}
$reusedPublish = if ($PublishDirectory) { [IO.Path]::GetFullPath($PublishDirectory) } else { $null }
if ($reusedPublish -and -not (Test-Path -LiteralPath $reusedPublish -PathType Container)) {
    throw (New-PackError 'earlier publish' "-PublishDirectory names no folder: '$reusedPublish'.")
}
$identityValues = Get-ReleaseIdentity -Matrix $matrix -Identity $Identity -Rid $Rid -Track $Track
Confirm-ReleaseVersion -Version $Version -Track $Track
if ($Mode -cne 'ci' -and -not $ReleaseNotes) {
    throw (New-PackError 'release notes' "$Mode mode packs with the notes the release workflow gives (-ReleaseNotes); only ci mode writes its own.")
}
if ($Mode -ceq 'release' -and $Identity -cne 'release') {
    throw (New-PackError 'release mode' "release mode packs with the release identity; the identity '$Identity' is for ci and rehearsal packs.")
}
if ($Mode -ceq 'release' -and $Version -cmatch '-(?:ci|rehearsal)(?:[.-]|$)') {
    throw (New-PackError 'release mode' "'$Version' is a CI or rehearsal version; release mode packs a tag's version.")
}
if ($Mode -ceq 'rehearsal' -and $Track -ceq 'preview' -and $Version -cnotmatch '^\d+\.\d+\.\d+-rehearsal\.[1-9][0-9]*$') {
    throw (New-PackError 'rehearsal version' "'$Version' is not a rehearsal's Preview version, <A.B.C>-rehearsal.<run number> (release design 2.6).")
}
$channel = Get-ReleaseChannel -Matrix $matrix -Rid $Rid -Track $Track
$hostName = if ($HostSystem) { $HostSystem } else { Get-HostSystem }
Confirm-PackHost -Rid $Rid -HostSystem $hostName
if ($hostName -cne $system) {
    throw (New-PackError 'runs on its own system' "$Mode mode starts the $Rid row's program, so the row packs on $system; this host is $hostName.")
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$freshOutput = "'$out' exists and is not an empty folder; a pack goes into a new folder, so that no earlier package becomes its base (only a releases folder of earlier full packages, given as bases on purpose, may be there)."
if (Test-Path -LiteralPath $out -PathType Leaf) { throw (New-PackError 'fresh output' $freshOutput) }
# The earlier full packages given as delta bases (see the description).
$seededBases = [Collections.Generic.List[string]]::new()
$seededNames = [Collections.Generic.List[string]]::new()
if (Test-Path -LiteralPath $out -PathType Container) {
    $top = @(Get-ChildItem -LiteralPath $out -Force)
    if ($top.Count -gt 0) {
        if ($top.Count -ne 1 -or $top[0].Name -cne 'releases' -or -not $top[0].PSIsContainer) { throw (New-PackError 'fresh output' $freshOutput) }
        $prefix = "$($identityValues.packId)-"
        $suffix = "-$channel-full.nupkg"
        foreach ($seed in @(Get-ChildItem -LiteralPath $top[0].FullName -Force)) {
            $name = $seed.Name
            if ($seed.PSIsContainer -or $name.Length -le $prefix.Length + $suffix.Length -or
                -not $name.StartsWith($prefix, [StringComparison]::Ordinal) -or -not $name.EndsWith($suffix, [StringComparison]::Ordinal)) {
                throw (New-PackError 'delta base' "'$name' in '$($top[0].FullName)' is not a full package of $($identityValues.packId) on $channel; that folder may hold only earlier full packages given as delta bases.")
            }
            $baseVersion = $name.Substring($prefix.Length, $name.Length - $prefix.Length - $suffix.Length)
            try { $allowed = (Test-DeltaBase -BaseVersion $baseVersion) -and (Compare-ReleaseVersion -Left $baseVersion -Right $Version) -lt 0 } catch { $allowed = $false }
            if (-not $allowed) {
                throw (New-PackError 'delta base' "'$name' cannot be the base of $Version's delta: a base is a version lower than $Version and not below 1.1.0-0.")
            }
            $seededBases.Add($baseVersion)
            $seededNames.Add($name)
        }
        if ($seededBases.Count -eq 0) { throw (New-PackError 'fresh output' $freshOutput) }
    }
}
$deltaBase = if ($seededBases.Count -gt 0) { Select-DeltaBase -Version $Version -BaseVersion $seededBases.ToArray() } else { $null }
$writeNotes = -not $ReleaseNotes
$notes = if ($writeNotes) { Join-Path $out 'ci-release-notes.md' } else { [IO.Path]::GetFullPath($ReleaseNotes) }
if (-not $writeNotes -and -not (Test-Path -LiteralPath $notes -PathType Leaf)) {
    throw (New-PackError 'release notes' "There is no release notes file at '$notes'.")
}

$numeric = Get-NumericVersion -Version $Version
$velopack = [string] $matrix.velopack
$program = [string] $matrix.program
$publishDirectory = if ($reusedPublish) { $reusedPublish } else { Join-Path $out 'publish' $Rid }
$releaseDirectory = Join-Path $out 'releases'
$logDirectory = Join-Path $out 'logs'
$windowDirectory = Join-Path $out 'window'
$recordPath = Join-Path $out "row-$Rid.json"
$project = Join-Path $repoRoot 'PaperRoute.Desktop' 'PaperRoute.Desktop.csproj'
# The artwork every system's icon comes from; a Mac pack makes its .icns from it.
$iconSource = Join-Path $repoRoot 'ManuscriptPipeline' 'Assets' 'PaperRoute.png'
$icon = if ($system -ceq 'macOS') { Join-Path $out 'icon' 'PaperRoute.icns' } elseif ($system -ceq 'Windows') { Join-Path $repoRoot 'ManuscriptPipeline' 'Assets' 'PaperRoute.ico' } else { $iconSource }
$plistTemplate = Join-Path $repoRoot 'packaging' 'macos' 'Info.plist.template'
$infoPlist = if ($system -ceq 'macOS') { Join-Path $out 'Info.plist' } else { '' }
$assets = @(Get-ExpectedAssets -Matrix $matrix -Rid $Rid -Identity $Identity -Track $Track -Version $Version -DeltaBase $deltaBase)
# The row's one download: the Setup on Windows, the AppImage on Linux, the zip
# of the bundle on macOS; then the full package and, with a base, the delta
# package.
$download = Join-Path $releaseDirectory $assets[0]
# The bundle as a person gets it, unpacked from the zip.
$bundle = Join-Path $out 'bundle' "$($identityValues.title).app"
# The program's file name in the publish: Windows adds .exe.
$programFile = if ($system -ceq 'Windows') { "$program.exe" } else { $program }
# Where Setup installs the Windows row, per user: the program in current\,
# Velopack's Update.exe in the root, and the uninstall entry under the package
# id. A dry run off Windows names the folder by its variable.
$localAppData = if ($env:LOCALAPPDATA) { $env:LOCALAPPDATA } else { '%LOCALAPPDATA%' }
$installRoot = if ($system -ceq 'Windows') { Join-Path $localAppData $identityValues.packId } else { '' }
$updateExe = if ($system -ceq 'Windows') { Join-Path $installRoot 'Update.exe' } else { '' }
$uninstallKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$($identityValues.packId)"
$packedProgram = if ($system -ceq 'macOS') { Join-Path $bundle 'Contents' 'MacOS' $program } elseif ($system -ceq 'Windows') { Join-Path $installRoot 'current' $programFile } else { $download }
$packArguments = @(Get-PackArguments -Matrix $matrix -Rid $Rid -Identity $Identity -Track $Track -Version $Version `
        -PackDirectory $publishDirectory -OutputDirectory $releaseDirectory -ReleaseNotes $notes -Icon $icon -InfoPlist $infoPlist)
$publishCall = @('dotnet', 'publish', $project, '--configuration', 'Release', '--runtime', $Rid, '--self-contained', 'true',
    '-p:PaperRouteShipName=true', "-p:Version=$Version", '-p:ContinuousIntegrationBuild=true', '-p:PublishSingleFile=false',
    '-p:DebugType=None', "-p:PublishDir=$publishDirectory/")
# A rehearsal's numeric version is set on every assembly: the core and Platform
# set AssemblyVersion and FileVersion to 1.1.0.0 in their project files.
if ($Mode -ceq 'rehearsal') { $publishCall += @("-p:AssemblyVersion=$numeric", "-p:FileVersion=$numeric") }
$vpkCall = @('dnx', 'vpk', '--version', $velopack, 'pack') + $packArguments

# The packed program's real window, through the trial's window script for this
# system, each call judged by its exit code: on Linux the AppImage with
# -RequireWindow (the window opens and closes, and the platform check runs); on
# macOS the bundle, which the script opens with open -n, once for the example
# window and once for the platform check (with -SkipFileDialog only that call
# leaves the file dialog out); on Windows the installed program, whose window
# closes itself (--window-check), then the platform check.
$windowCalls = [Collections.Generic.List[string[]]]::new()
if ($system -ceq 'macOS') {
    foreach ($part in 'Window', 'PlatformCheck') {
        $dialogSwitch = if ($SkipFileDialog -and $part -ceq 'PlatformCheck') { @('-SkipFileDialog') } else { @() }
        $windowCalls.Add([string[]] (@('-NoProfile', '-File', (Join-Path $PSScriptRoot 'Show-TrialWindowOnMac.ps1'), '-Part', $part, '-Program', $bundle, '-Out', $windowDirectory) + $dialogSwitch))
    }
} elseif ($system -ceq 'Windows') {
    $windowCalls.Add([string[]] @('-NoProfile', '-File', (Join-Path $PSScriptRoot 'Show-TrialWindowOnWindows.ps1'), '-Program', $packedProgram, '-Out', $windowDirectory))
} else {
    $windowCalls.Add([string[]] @('-NoProfile', '-File', (Join-Path $PSScriptRoot 'Show-TrialWindowOnLinux.ps1'), '-Program', $download, '-Out', $windowDirectory, '-RequireWindow'))
}

if ($DryRun) {
    Write-Output ("row: $Rid ($system); mode: $Mode; identity: $Identity ($($identityValues.packId)); track: $Track; channel: $channel; version: $Version ($numeric)" + $(if ($deltaBase) { "; delta base: $deltaBase" } else { '' }))
    if ($reusedPublish) {
        Write-Output ('publish: reused ' + (Format-CommandLine @($publishDirectory)) + ', judged against its own version; nothing is published')
    } else {
        Write-Output ('publish: ' + (Format-CommandLine $publishCall))
    }
    if ($system -ceq 'macOS') {
        Write-Output ('icon: ' + (Format-CommandLine @('sips', '-z', '<size>', '<size>', $iconSource, '--out', '<iconset>')) + '; ' + (Format-CommandLine @('iconutil', '-c', 'icns', '<iconset>', '-o', $icon)))
        Write-Output ('sign: ' + (Format-CommandLine @('codesign', '--force', '--sign', '-')) + ' on each Mach-O file of ' + (Format-CommandLine @($publishDirectory)) + ' whose signature is not valid')
        Write-Output ('plist: ' + (Format-CommandLine @($plistTemplate)) + ' filled for ' + $identityValues.bundleId + ' into ' + (Format-CommandLine @($infoPlist)))
    }
    Write-Output ('pack: ' + (Format-CommandLine $vpkCall))
    if ($system -ceq 'Windows') { Write-Output ('install: ' + (Format-CommandLine @($download, '--silent')) + ' into ' + (Format-CommandLine @($installRoot))) }
    Write-Output ('start: ' + (Format-CommandLine @($packedProgram, '--self-check')))
    foreach ($windowCall in $windowCalls) { Write-Output ('window: ' + (Format-CommandLine (@('pwsh') + $windowCall))) }
    if ($system -ceq 'Windows') { Write-Output ('uninstall: ' + (Format-CommandLine @($updateExe, '--uninstall', '--silent'))) }
    Write-Output "record: $recordPath"
    return
}

# ------------------------------------------------------------------ helpers

$record = [ordered] @{
    row            = $Rid
    system         = $system
    mode           = $Mode
    identity       = $Identity
    packId         = $identityValues.packId
    title          = $identityValues.title
    channel        = $channel
    version        = $Version
    numericVersion = $numeric
    publish        = $(if ($reusedPublish) { "reused: $reusedPublish" } else { 'made by this run' })
    publishVersion = $(if ($reusedPublish) { $null } else { $Version })
    deltaBase      = $deltaBase
    velopack       = $velopack
    program        = $program
    host           = [Runtime.InteropServices.RuntimeInformation]::OSDescription
    bundledRuntime = $null
    minimumSystemVersion = $null
    files          = @()
    checks         = [ordered] @{}
    signing        = [ordered] @{}
    packedStart    = [ordered] @{}
    failedStep     = $null
    passed         = $false
}
# A failed step is an error where the job judges (Linux), and a warning in the
# report-only macOS job, whose problems are written as warnings, and on Windows,
# whose next step judges the record (Get-PackRecordVerdict) and writes the errors.
$annotation = if ($system -ceq 'Linux') { 'error' } else { 'warning' }
# The judged signature checks that failed on macOS, held until the packed
# start has run (the step 'signature verdict' then fails the run with them).
$signingFailures = [Collections.Generic.List[string]]::new()

function Save-Record {
    $record | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $recordPath -Encoding utf8NoBOM
}

# Runs one step. Its body returns one line that says what it showed; a throw
# fails the step, which writes the record with the failed step and stops.
function Invoke-Step([string] $Name, [scriptblock] $Body) {
    Write-Host ''
    Write-Host "=== $Name"
    $watch = [Diagnostics.Stopwatch]::StartNew()
    try {
        $detail = (@(& $Body) | ForEach-Object { "$_" }) -join ' '
    } catch {
        $message = $_.Exception.Message
        # A failed step never leaves the Windows row installed.
        if ($windowsInstall.Installed) {
            try { Write-Host "Uninstalling after the failed step: $(Invoke-WindowsUninstall)" }
            catch { Write-Host "::warning title=Packing $Rid::The uninstall after the failed step '$Name' failed too: $($_.Exception.Message)" }
        }
        $record.failedStep = $Name
        $record.checks[$Name] = "failed: $message"
        Save-Record
        Write-Host "::$annotation title=Packing $Rid::Step '$Name' failed: $message"
        throw "Step '$Name' failed: $message"
    }
    $seconds = [Math]::Round($watch.Elapsed.TotalSeconds, 1)
    $record.checks[$Name] = "passed in $seconds s: $detail"
    Write-Host "=== $Name passed in $seconds s: $detail"
}

# Runs a program with its output shown in the log; a non-zero exit code throws.
function Invoke-Native([string[]] $Call) {
    $ErrorActionPreference = 'Continue'
    & $Call[0] @($Call | Select-Object -Skip 1) 2>&1 | ForEach-Object { Write-Host "$_" }
    if ($LASTEXITCODE -ne 0) { throw "'$($Call[0]) $($Call[1])' ended with exit code $LASTEXITCODE." }
}

# Starts a program with a time limit and keeps its output in two files under
# logs; the last lines are shown. A program still running at the limit is
# stopped. The output is read to its end before it is judged.
function Invoke-Program([string] $File, [string[]] $Arguments, [string] $LogName, [int] $Seconds, [string] $WorkingDirectory = $out) {
    Write-Host ('Running: ' + (Format-CommandLine (@($File) + $Arguments)))
    $start = [Diagnostics.ProcessStartInfo]::new($File)
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $start.WorkingDirectory = $WorkingDirectory
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [Diagnostics.Process]::Start($start)
    $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    $stderrTask = $process.StandardError.ReadToEndAsync()
    $ended = $process.WaitForExit($Seconds * 1000)
    if (-not $ended) {
        try { $process.Kill($true) } catch { }
        [void] $process.WaitForExit(10000)
    }
    # A child the program left running could hold the output open; the
    # limit only bounds that case.
    $texts = foreach ($task in $stdoutTask, $stderrTask) { if ($task.Wait(30000)) { $task.Result } else { '(the output did not end within 30 s of the program)' } }
    Set-Content -LiteralPath (Join-Path $logDirectory "$LogName-stdout.txt") -Value $texts[0] -Encoding utf8NoBOM
    Set-Content -LiteralPath (Join-Path $logDirectory "$LogName-stderr.txt") -Value $texts[1] -Encoding utf8NoBOM
    $lines = @(($texts -join "`n") -split '\r?\n' | Where-Object { $_.Trim() })
    $lines | Select-Object -Last 12 | ForEach-Object { Write-Host "  $_" }
    return [pscustomobject] @{
        Ended    = $ended
        ExitCode = $(if ($ended) { $process.ExitCode } else { $null })
        Output   = ($lines -join "`n")
        LastLine = $(if ($lines.Count -gt 0) { [string] $lines[-1] } else { '' })
        Logs     = "logs/$LogName-stdout.txt and -stderr.txt"
    }
}

function Get-Field([object] $Object, [string] $Name) {
    if ($null -eq $Object) { return $null }
    $property = $Object.PSObject.Properties[$Name]
    if ($null -eq $property) { return $null }
    return $property.Value
}

function Get-Sha256([string] $Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }

# Runs a tool whose answer is judged or recorded by the caller, and never
# throws for its exit code: the command line, the exit code and every line it
# wrote (both streams) go to the log, each line after "  | ".
function Invoke-Recorded([string[]] $Call) {
    $ErrorActionPreference = 'Continue'
    $lines = @(& $Call[0] @($Call | Select-Object -Skip 1) 2>&1 | ForEach-Object { "$_" })
    $exitCode = $LASTEXITCODE
    Write-Host ((Format-CommandLine $Call) + ": exit code $exitCode")
    $lines | ForEach-Object { Write-Host "  | $_" }
    return [pscustomobject] @{ ExitCode = $exitCode; Lines = $lines; Text = ($lines -join "`n") }
}

# The Mach-O files below a folder, by their first four bytes, as paths from
# the folder; symbolic links are left out.
function Get-MachOFiles([string] $Folder) {
    foreach ($file in Get-ChildItem -LiteralPath $Folder -Recurse -File | Sort-Object FullName) {
        if ($file.LinkType) { continue }
        $header = [byte[]]::new(4)
        $stream = [IO.File]::OpenRead($file.FullName)
        try { $count = $stream.Read($header, 0, 4) } finally { $stream.Dispose() }
        if ($count -eq 4 -and (Test-MachOHeader -Header $header)) { [IO.Path]::GetRelativePath($Folder, $file.FullName) -replace '\\', '/' }
    }
}

# codesign --verify on each Mach-O file below a folder, one log line each;
# returns the files that failed.
function Test-EachSignature([string] $Folder, [string] $What) {
    $files = @(Get-MachOFiles $Folder)
    if ($files.Count -eq 0) { throw "$What holds no Mach-O file below '$Folder'." }
    $failed = [Collections.Generic.List[string]]::new()
    foreach ($relative in $files) {
        $ErrorActionPreference = 'Continue'
        $said = @(& codesign --verify --verbose=2 (Join-Path $Folder $relative) 2>&1 | ForEach-Object { "$_" }) -join ' / '
        if ($LASTEXITCODE -eq 0) { Write-Host "per-file check ($What): valid    $relative" }
        else { Write-Host "per-file check ($What): INVALID  $relative (codesign exit code ${LASTEXITCODE}: $said)"; $failed.Add($relative) }
    }
    return [pscustomobject] @{ Files = $files; Failed = $failed.ToArray() }
}

# ------------------------------------------------- the Windows row's install

# Whether this run installed the Windows row, and when it began to.
$windowsInstall = @{ Installed = $false; Started = $null }

# A path as the record keeps it: the runner's per-user folders by their
# variables, so that no user name is kept.
function Hide-UserFolders([string] $Path) {
    foreach ($pair in @(@($env:LOCALAPPDATA, '%LOCALAPPDATA%'), @($env:APPDATA, '%APPDATA%'), @([IO.Path]::GetTempPath().TrimEnd('\', '/'), '%TEMP%'), @($env:USERPROFILE, '%USERPROFILE%'))) {
        if ($pair[0] -and $Path.StartsWith($pair[0], [StringComparison]::OrdinalIgnoreCase)) { return $pair[1] + $Path.Substring($pair[0].Length) }
    }
    return $Path
}

# Runs a Windows program that writes to no console (Setup, Update.exe) with a
# time limit; a program still running at the limit is stopped with its
# children. Its own exit code is given back, not judged.
function Invoke-Waited([string] $File, [string[]] $Arguments, [int] $Seconds) {
    Write-Host ('Running: ' + (Format-CommandLine (@($File) + $Arguments)))
    $start = [Diagnostics.ProcessStartInfo]::new($File)
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $start.UseShellExecute = $false
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $process = [Diagnostics.Process]::Start($start)
    $ended = $process.WaitForExit($Seconds * 1000)
    if (-not $ended) { try { $process.Kill($true) } catch { } }
    return [pscustomobject] @{ Ended = $ended; ExitCode = $(if ($ended) { $process.ExitCode } else { $null }); Seconds = [Math]::Round($watch.Elapsed.TotalSeconds, 1) }
}

# Stops every process that runs a program under the install root, after
# waiting up to $WaitSeconds for one to appear (Setup starts the installed
# program once, VELOPACK_FIRSTRUN, even when silent). Gives back how many.
function Stop-InstalledCopies([int] $WaitSeconds) {
    $prefix = $installRoot.TrimEnd('\') + '\'
    $find = { Get-Process | Where-Object { $path = try { $_.Path } catch { $null }; $path -and $path.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) } }
    $deadline = [DateTime]::UtcNow.AddSeconds($WaitSeconds)
    # A script block hands back nothing for no copy and the bare process for
    # one, and strict mode refuses .Count on both: the list is made here.
    $copies = @(& $find)
    while ($copies.Count -eq 0 -and [DateTime]::UtcNow -lt $deadline) { Start-Sleep -Milliseconds 500; $copies = @(& $find) }
    foreach ($copy in $copies) {
        Write-Host "Stopping $(Split-Path -Leaf $copy.Path) (process $($copy.Id)), started by the install."
        try { $copy.Kill($true); [void] $copy.WaitForExit(10000) } catch { Write-Host "  it could not be stopped: $($_.Exception.Message)" }
    }
    return $copies.Count
}

# Velopack's log files of the Windows row, written since the install began:
# in the install root (Update.exe and the program write velopack.log there),
# the per-user program data folder and the temporary folder. Each is copied
# into logs/ and its place recorded with the folders' variables (for
# PRIVACY.md). Gives back the one that says Velopack located the package, or
# else the first, or $null.
function Find-VelopackLogs {
    $places = @($installRoot, (Join-Path $installRoot 'current'), $env:LOCALAPPDATA, (Join-Path $env:LOCALAPPDATA 'velopack'), [IO.Path]::GetTempPath()) | Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Container) }
    $found = @(foreach ($place in $places) {
            Get-ChildItem -LiteralPath $place -Filter 'velopack*.log' -File -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTimeUtc -ge $windowsInstall.Started }
        })
    $record.packedStart.velopackLogsFound = if ($found.Count -gt 0) { @($found | ForEach-Object { Hide-UserFolders $_.FullName }) -join ', ' } else { "none in $(@($places | ForEach-Object { Hide-UserFolders $_ }) -join ', ')" }
    $index = 0
    foreach ($file in $found) {
        $index++
        Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $logDirectory "velopack-windows-$index-$($file.Name)") -Force
    }
    $located = @($found | Where-Object { Select-String -LiteralPath $_.FullName -SimpleMatch 'Located valid manifest file at:' -Quiet })
    if ($located.Count -gt 0) { return $located[0].FullName }
    if ($found.Count -gt 0) { return $found[0].FullName }
    return $null
}

# Update.exe --uninstall --silent, the uninstall entry's QuietUninstallString.
# Judged: exit code 0, and current\ and the uninstall entry gone; the root
# folder (Velopack removes its Update.exe after it ends) and the shortcuts
# are recorded. Gives back one line.
function Invoke-WindowsUninstall {
    $windowsInstall.Installed = $false
    [void] (Stop-InstalledCopies 0)
    if (-not (Test-Path -LiteralPath $updateExe -PathType Leaf)) { throw "There is no $(Hide-UserFolders $updateExe) to uninstall with." }
    $run = Invoke-Waited $updateExe @('--uninstall', '--silent') 300
    if (-not $run.Ended) { throw 'Update.exe --uninstall --silent did not end within 300 s.' }
    if ($run.ExitCode -ne 0) { throw "Update.exe --uninstall --silent ended with exit code $($run.ExitCode)." }
    $current = Join-Path $installRoot 'current'
    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    while ((Test-Path -LiteralPath $current) -and [DateTime]::UtcNow -lt $deadline) { Start-Sleep -Milliseconds 500 }
    # Update.exe removes the root a few seconds after it ends; the next
    # install of the same id (the update rehearsal's packs and its Setup)
    # must not meet a root that is still being removed. Waited for, not judged.
    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    while ((Test-Path -LiteralPath $installRoot) -and [DateTime]::UtcNow -lt $deadline) { Start-Sleep -Milliseconds 500 }
    $left = @()
    if (Test-Path -LiteralPath $current) { $left += 'current\' }
    if (Test-Path -LiteralPath $uninstallKey) { $left += "the uninstall entry $uninstallKey" }
    $shortcuts = @(foreach ($folder in [Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('StartMenu'), (Join-Path ([Environment]::GetFolderPath('StartMenu')) 'Programs')) {
            $link = Join-Path $folder "$($identityValues.title).lnk"
            if (Test-Path -LiteralPath $link) { Hide-UserFolders $link }
        })
    $line = "exit code 0 in $($run.Seconds) s; the root folder $(if (Test-Path -LiteralPath $installRoot) { 'is still there' } else { 'is gone' }); shortcuts left: $(if ($shortcuts.Count -gt 0) { $shortcuts -join ', ' } else { 'none' })"
    $record.packedStart.uninstall = $line
    if ($left.Count -gt 0) { throw "Update.exe --uninstall --silent left $($left -join ' and '): $line." }
    "Update.exe --uninstall --silent: $line"
}

New-Item -ItemType Directory -Force -Path $out, $logDirectory | Out-Null
if ($writeNotes) {
    Set-Content -LiteralPath $notes -Encoding utf8NoBOM -Value "A build of $($identityValues.title) $Version made by CI to test the packing. It is never released."
}
Write-Host ("Packing $Rid in $Mode mode: $($identityValues.packId) $Version on $channel, with vpk $velopack, into $out" + $(if ($deltaBase) { "; delta base: $deltaBase" } else { '' }) + '.')
Save-Record

# ------------------------------------------------------------------ the steps

Invoke-Step 'publish' {
    if ($reusedPublish) {
        Write-Host "Reusing the earlier publish in $publishDirectory; nothing is published."
    } else {
        Write-Host "dotnet SDK $(& dotnet --version)"
        Write-Host ('Running: ' + (Format-CommandLine $publishCall))
        Invoke-Native $publishCall
    }
    $files = @(Get-ChildItem -LiteralPath $publishDirectory -Recurse -File)
    "$(if ($reusedPublish) { 'reused: ' })$($files.Count) files, $([Math]::Round(($files | Measure-Object -Property Length -Sum).Sum / 1MB, 1)) MB"
}

Invoke-Step 'payload checks' {
    # A reused publish is judged against its own version, which its program
    # carries; a new one against -Version.
    $publishVersion = $Version
    if ($reusedPublish) {
        $main = Join-Path $publishDirectory "$program.dll"
        if (-not (Test-Path -LiteralPath $main -PathType Leaf)) { throw "The earlier publish has no $program.dll, so its version cannot be read." }
        $publishVersion = ([string] (Read-AssemblyVersions -Path $main).InformationalVersion) -replace '\+.*$', ''
        $record.publishVersion = $publishVersion
        Write-Host "The earlier publish carries $publishVersion; this pack is $Version."
    }
    $publishNumeric = Get-NumericVersion -Version $publishVersion
    foreach ($name in "$program.dll", 'PaperRoute.ViewModels.dll', 'PaperRoute.Core.dll') {
        $path = Join-Path $publishDirectory $name
        if (Test-Path -LiteralPath $path -PathType Leaf) {
            $versions = Read-AssemblyVersions -Path $path
            Write-Host "$name`: assembly $($versions.AssemblyVersion), file $($versions.FileVersion), informational $($versions.InformationalVersion)"
        }
    }
    $runtimeConfig = Join-Path $publishDirectory "$program.runtimeconfig.json"
    if (Test-Path -LiteralPath $runtimeConfig -PathType Leaf) {
        $frameworks = @(Get-Field (Get-Field (Get-Content -LiteralPath $runtimeConfig -Raw | ConvertFrom-Json) 'runtimeOptions') 'includedFrameworks')
        $record.bundledRuntime = (@($frameworks | Where-Object { $null -ne $_ } | ForEach-Object { "$($_.name) $($_.version)" }) -join ', ')
    }
    $problems = @(Get-PayloadProblems -Matrix $matrix -Rid $Rid -Directory $publishDirectory -Version $publishVersion)
    if ($problems.Count -gt 0) { throw "The publish is not what a pack needs: $($problems -join ' ')" }
    "$program.dll, PaperRoute.ViewModels.dll and PaperRoute.Core.dll carry $publishNumeric and $publishVersion; PaperRoute.Platform.dll and $((Get-ExpectedNativeFiles -Rid $Rid) -join ', ') are there; bundled runtime: $($record.bundledRuntime)"
}

Invoke-Step 'self-check of the publish' {
    $run = Invoke-Program (Join-Path $publishDirectory $programFile) @('--self-check') 'self-check-publish' 120
    if (-not $run.Ended) { throw "The published program's --self-check did not end within 120 s ($($run.Logs))." }
    if ($run.ExitCode -ne 0) { throw "The published program's --self-check ended with exit code $($run.ExitCode) ($($run.Logs))." }
    "exit code 0: $($run.LastLine)"
}

if ($system -ceq 'macOS') {
    # The bundle's icon: the repository's 256-pixel artwork at the ten sizes of
    # an iconset (the two largest scaled up), made into an .icns by iconutil.
    Invoke-Step 'icon' {
        foreach ($tool in 'sips', 'iconutil') {
            $found = @(Get-Command $tool -CommandType Application -ErrorAction SilentlyContinue)
            if ($found.Count -eq 0) { throw "$tool was not found on PATH; a macOS runner has it in /usr/bin, and the bundle's .icns is made with it." }
            Write-Host "$tool`: $($found[0].Source)"
        }
        Write-Host "macOS $(& sw_vers -productVersion) ($(& sw_vers -buildVersion)) on $(& uname -m)"
        $iconset = Join-Path $out 'icon' 'PaperRoute.iconset'
        New-Item -ItemType Directory -Force -Path $iconset | Out-Null
        foreach ($size in 16, 32, 128, 256, 512) {
            foreach ($scale in 1, 2) {
                $pixels = $size * $scale
                $name = if ($scale -eq 1) { "icon_${size}x${size}.png" } else { "icon_${size}x${size}@2x.png" }
                Invoke-Native @('sips', '-z', "$pixels", "$pixels", $iconSource, '--out', (Join-Path $iconset $name))
            }
        }
        Invoke-Native @('iconutil', '-c', 'icns', $iconset, '-o', $icon)
        $bytes = [IO.File]::ReadAllBytes($icon)
        if ($bytes.Length -lt 8 -or [Text.Encoding]::ASCII.GetString($bytes, 0, 4) -cne 'icns') { throw "iconutil made '$icon', which is not an .icns file (it does not start with 'icns')." }
        "$(Split-Path -Leaf $icon), $($bytes.Length) bytes, from $(Split-Path -Leaf $iconSource) at 16 to 1024 pixels"
    }

    # Every Mach-O file of the publish whose signature is not valid, signed ad
    # hoc. vpk's seal (codesign --deep -f) signs every file again, so the pack
    # does not rest on this; it shows before the pack that each Mach-O file
    # can be signed and verified, and records which came unsigned.
    Invoke-Step 'ad hoc signing' {
        $codesignPath = @(Get-Command 'codesign' -CommandType Application -ErrorAction SilentlyContinue | ForEach-Object Source)
        if ($codesignPath.Count -eq 0) { throw 'codesign was not found on PATH; a macOS runner has it in /usr/bin, and the publish is signed ad hoc with it.' }
        Write-Host "codesign: $($codesignPath[0])"
        $codesign = {
            param([string[]] $Arguments)
            $ErrorActionPreference = 'Continue'
            # A call that cannot run must not read the exit code of the tool
            # before it.
            $global:LASTEXITCODE = -1
            $said = @(& codesign @Arguments 2>&1 | ForEach-Object { "$_" }) -join ' / '
            [pscustomobject] @{ ExitCode = $LASTEXITCODE; Output = $said }
        }
        $results = @(Invoke-AdHocSigning -Directory $publishDirectory -Codesign $codesign)
        foreach ($result in $results) {
            Write-Host ("{0,-14} {1}{2}" -f "$($result.Result):", $result.Path, $(if ($result.Said) { " ($($result.Said))" } else { '' }))
        }
        $signed = @($results | Where-Object Result -ceq 'signed ad hoc')
        $record.signing.publish = "$($results.Count) Mach-O files: $($results.Count - $signed.Count) already valid, $($signed.Count) signed ad hoc here (vpk's seal with --deep signs them all again)"
        $record.signing.publish
    }

    Invoke-Step 'Info.plist' {
        $text = ConvertTo-InfoPlist -Template ([IO.File]::ReadAllText($plistTemplate)) -Matrix $matrix -Rid $Rid -Identity $Identity -Version $Version -IconFile $icon
        Set-Content -LiteralPath $infoPlist -Value $text -Encoding utf8NoBOM -NoNewline
        Invoke-Native @('plutil', '-lint', $infoPlist)
        $keys = Read-InfoPlist -Text $text
        foreach ($key in $keys.Keys) { Write-Host "  $key = $($keys[$key])" }
        $record.minimumSystemVersion = $keys['LSMinimumSystemVersion']
        "CFBundleIdentifier $($keys['CFBundleIdentifier']), CFBundleExecutable $($keys['CFBundleExecutable']), CFBundleVersion $($keys['CFBundleVersion']), LSMinimumSystemVersion $($keys['LSMinimumSystemVersion'])"
    }
}

Invoke-Step 'pack' {
    $dnx = @(Get-Command 'dnx' -CommandType Application -ErrorAction SilentlyContinue)
    if ($dnx.Count -eq 0) {
        throw "dnx was not found on PATH. The .NET 10 SDK puts it beside dotnet; without it vpk $velopack cannot run (the release design's fallback, risk 17: dotnet tool install vpk --version $velopack)."
    }
    Write-Host "dnx: $($dnx[0].Source)"
    if ($system -ceq 'Linux') {
        $mksquashfs = @(Get-Command 'mksquashfs' -CommandType Application -ErrorAction SilentlyContinue)
        if ($mksquashfs.Count -eq 0) { throw 'mksquashfs was not found on PATH: vpk needs it to make an AppImage. Install the squashfs-tools package.' }
        Write-Host "mksquashfs: $(@(& $mksquashfs[0].Source -version 2>&1)[0])"
    }
    if ($system -ceq 'macOS') {
        # vpk calls codesign by name once, on the bundle, with --deep,
        # --timestamp, --options runtime and its own entitlements; its lines
        # below say whether codesign took them with the ad hoc identity.
        $at = [Array]::IndexOf($packArguments, '--signAppIdentity')
        Write-Host "Signing: $(Format-CommandLine $packArguments[$at..($at + 1)]) (ad hoc: vpk seals the bundle with codesign --deep -f, which signs UpdateMac and every published file in Contents/MacOS again); codesign: $(@(Get-Command 'codesign' -CommandType Application -ErrorAction SilentlyContinue | ForEach-Object Source)[0])"
    }
    Write-Host ('Running: ' + (Format-CommandLine $vpkCall))
    Invoke-Native $vpkCall
    $made = @(Get-ChildItem -LiteralPath $releaseDirectory -File | Sort-Object Name)
    $made | ForEach-Object { Write-Host ("  {0,12:N0} bytes  {1}" -f $_.Length, $_.Name) }
    $cache = Join-Path $(if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget/packages' }) 'vpk' $velopack
    Write-Host $(if (Test-Path -LiteralPath $cache) { "vpk $velopack ran from the NuGet cache at $cache." } else { "vpk $velopack is not in $cache (dnx keeps it elsewhere)." })
    "vpk $velopack made $($made.Count) files: $(@($made | ForEach-Object Name) -join ', ')"
}

Invoke-Step 'packed checks' {
    # The assets Velopack lists for upload, plus the feed, are exactly the
    # expected ones, each there, and no file of the folder is forbidden.
    $assetsFile = Join-Path $releaseDirectory "assets.$channel.json"
    if (-not (Test-Path -LiteralPath $assetsFile -PathType Leaf)) { throw "vpk wrote no assets.$channel.json." }
    $listed = @(@(Get-Content -LiteralPath $assetsFile -Raw | ConvertFrom-Json) | ForEach-Object { [string] (Get-Field $_ 'RelativeFileName') }) + "releases.$channel.json"
    $expectedNames = (@($assets | Sort-Object) -join ', ')
    $listedNames = (@($listed | Sort-Object) -join ', ')
    if ($listedNames -cne $expectedNames) { throw "vpk made the assets '$listedNames'; the rules expect '$expectedNames'." }
    foreach ($name in $assets) {
        if (-not (Test-Path -LiteralPath (Join-Path $releaseDirectory $name) -PathType Leaf)) { throw "The asset '$name' is listed but missing." }
    }
    foreach ($file in Get-ChildItem -LiteralPath $releaseDirectory -File) {
        foreach ($pattern in @($row.forbidden)) {
            if ($file.Name -clike $pattern) { throw "The output holds '$($file.Name)', which the $Rid row forbids ('$pattern')." }
        }
    }

    # The feed names this build's full package, with its hash and size; with
    # a base, also its delta package, and the earlier full packages given as
    # bases, unchanged.
    $full = Join-Path $releaseDirectory $assets[1]
    $feed = @(Get-Field (Get-Content -LiteralPath (Join-Path $releaseDirectory "releases.$channel.json") -Raw | ConvertFrom-Json) 'Assets')
    $wantedCount = 1 + $seededNames.Count + $(if ($deltaBase) { 1 } else { 0 })
    if ($feed.Count -ne $wantedCount) { throw "releases.$channel.json lists $($feed.Count) packages, not $(if ($wantedCount -eq 1) { 'one' } else { $wantedCount })." }
    $own = [ordered] @{ Full = $assets[1] }
    if ($deltaBase) { $own.Delta = $assets[2] }
    foreach ($entry in $feed) {
        $fileName = [string] (Get-Field $entry 'FileName')
        $type = [string] (Get-Field $entry 'Type')
        if ($seededNames -ccontains $fileName) {
            $wanted = [ordered] @{ PackageId = $identityValues.packId; Type = 'Full' }
            $file = Join-Path $releaseDirectory $fileName
        } else {
            $ownType = @($own.Keys | Where-Object { $own[$_] -ceq $fileName })
            if ($ownType.Count -ne 1) { throw "releases.$channel.json lists '$fileName', which is neither this build's package nor a base given to it." }
            $wanted = [ordered] @{ PackageId = $identityValues.packId; Version = $Version; Type = $ownType[0] }
            $file = Join-Path $releaseDirectory $fileName
            $own.Remove($ownType[0])
        }
        foreach ($key in $wanted.Keys) {
            if ([string] (Get-Field $entry $key) -cne $wanted[$key]) { throw "releases.$channel.json has $key '$(Get-Field $entry $key)' for '$fileName', not '$($wanted[$key])'." }
        }
        if ([string] (Get-Field $entry 'SHA256') -ine (Get-Sha256 $file)) { throw "releases.$channel.json gives another SHA-256 than the file '$fileName' has." }
        if ([long] (Get-Field $entry 'Size') -ne (Get-Item -LiteralPath $file).Length) { throw "releases.$channel.json gives another size than the file '$fileName' has." }
        Write-Host "The feed lists $type $fileName."
    }
    if ($own.Count -gt 0) { throw "releases.$channel.json does not list $(@($own.Values) -join ' and ')." }

    if ($system -ceq 'Linux') {
        # The full package holds the AppImage itself.
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $zip = [IO.Compression.ZipFile]::OpenRead($full)
        try {
            $inside = @($zip.Entries | Where-Object { $_.FullName -like '*.AppImage' })
            if ($inside.Count -ne 1) { throw "The full package holds $($inside.Count) AppImage files, not one." }
            if ($inside[0].Name -cne "$($identityValues.packId).AppImage") { throw "The full package's AppImage is '$($inside[0].FullName)', not '$($identityValues.packId).AppImage'." }
            $stream = $inside[0].Open()
            try { $insideHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)).ToLowerInvariant() } finally { $stream.Dispose() }
        } finally { $zip.Dispose() }
        if ($insideHash -cne (Get-Sha256 $download)) { throw "The AppImage inside the full package differs from $($assets[0])." }

        # The AppImage holds the publish unchanged, Velopack's own files and the
        # desktop entry, with the kept program name and the package id.
        $extractDirectory = Join-Path $out 'extract'
        New-Item -ItemType Directory -Force -Path $extractDirectory | Out-Null
        $run = Invoke-Program $download @('--appimage-extract') 'appimage-extract' 300 $extractDirectory
        if (-not $run.Ended -or $run.ExitCode -ne 0) { throw "--appimage-extract did not end with exit code 0 ($($run.Logs))." }
        $root = Join-Path $extractDirectory 'squashfs-root'
        $bin = Join-Path $root 'usr' 'bin'
        # vpk leaves a few published files out of every package (createdump, the
        # runtime's crash dump tool, in a self-contained publish): those must be
        # absent, and every other published file there unchanged.
        $published = [hashtable]::new([StringComparer]::Ordinal)
        foreach ($file in Get-ChildItem -LiteralPath $publishDirectory -Recurse -File) { $published[[IO.Path]::GetRelativePath($publishDirectory, $file.FullName)] = Get-Sha256 $file.FullName }
        $packed = [hashtable]::new([StringComparer]::Ordinal)
        foreach ($file in Get-ChildItem -LiteralPath $bin -Recurse -File) { $packed[[IO.Path]::GetRelativePath($bin, $file.FullName)] = Get-Sha256 $file.FullName }
        $comparison = Compare-PackedPayload -Published $published -Packed $packed
        $different = @($comparison.Problems)
        $leftOut = @($comparison.LeftOut)
        $record.checks['left out by vpk'] = if ($leftOut.Count -gt 0) { $leftOut -join ', ' } else { 'nothing' }
        Write-Host "Left out by vpk, as its pattern says: $($record.checks['left out by vpk'])."
        if ($different.Count -gt 0) { throw "The AppImage does not hold the publish as vpk packs it: $(@($different | Select-Object -First 10) -join ', ')$(if ($different.Count -gt 10) { ", and $($different.Count - 10) more" })." }
        $keptCount = $published.Count - $leftOut.Count
        foreach ($name in 'UpdateNix', 'sq.version') {
            if (-not (Test-Path -LiteralPath (Join-Path $bin $name) -PathType Leaf)) { throw "The AppImage has no usr/bin/$name, which Velopack needs to update it." }
        }
        $manifest = Get-Content -LiteralPath (Join-Path $bin 'sq.version') -Raw
        foreach ($text in "<id>$($identityValues.packId)</id>", "<version>$Version</version>") {
            if (-not $manifest.Contains($text, [StringComparison]::Ordinal)) { throw "The AppImage's usr/bin/sq.version lacks '$text'." }
        }
        if (-not (Test-Path -LiteralPath (Join-Path $root 'AppRun') -PathType Leaf)) { throw 'The AppImage has no AppRun.' }
        $desktopFile = Join-Path $root "$($identityValues.packId).desktop"
        if (-not (Test-Path -LiteralPath $desktopFile -PathType Leaf)) { throw "The AppImage has no $($identityValues.packId).desktop." }
        $desktopLines = @(Get-Content -LiteralPath $desktopFile)
        $categories = $packArguments[[Array]::IndexOf($packArguments, '--categories') + 1]
        foreach ($line in "Name=$($identityValues.title)", "Exec=$program", "Icon=$($identityValues.packId)", "StartupWMClass=$($identityValues.packId)", "Categories=$categories;") {
            if ($desktopLines -cnotcontains $line) { throw "The AppImage's desktop entry lacks the line '$line'." }
        }
        Remove-Item -LiteralPath $extractDirectory -Recurse -Force
        "assets as expected; the feed names $($identityValues.packId) $Version; the full package holds the AppImage; the AppImage holds the $keptCount published files vpk keeps unchanged and not the $($leftOut.Count) it leaves out ($($record.checks['left out by vpk'])), UpdateNix, sq.version and the desktop entry (Exec=$program, StartupWMClass=$($identityValues.packId), Categories=$categories;)"
    } elseif ($system -ceq 'Windows') {
        # The Setup is a Windows program; the full package's lib/app, which
        # Setup installs as current\, holds the publish as vpk packs it, the
        # program and Velopack's own files.
        $head = [byte[]]::new(2)
        $stream = [IO.File]::OpenRead($download)
        try { $count = $stream.Read($head, 0, 2) } finally { $stream.Dispose() }
        if ($count -ne 2 -or $head[0] -ne 0x4D -or $head[1] -ne 0x5A) { throw "$($assets[0]) is not a Windows program: it does not start with MZ." }
        $package = Get-WindowsPackageProblems -FullPackage $full -PublishDirectory $publishDirectory -PackId $identityValues.packId -Version $Version -MainExe $programFile
        $leftOut = @($package.LeftOut)
        $record.checks['left out by vpk'] = if ($leftOut.Count -gt 0) { $leftOut -join ', ' } else { 'nothing' }
        Write-Host "Left out by vpk, as its patterns say: $($record.checks['left out by vpk'])."
        if (@($package.Problems).Count -gt 0) { throw (@($package.Problems) -join ' ') }
        "assets as expected; the feed names $($identityValues.packId) $Version; $($assets[0]) is a Windows program of $([Math]::Round((Get-Item -LiteralPath $download).Length / 1MB, 1)) MB; the full package's lib/app holds the $($package.Kept) published files vpk keeps unchanged and not the $($leftOut.Count) it leaves out ($($record.checks['left out by vpk'])), $programFile, Squirrel.exe and sq.version"
    } else {
        # The zip, unpacked with ditto as Archive Utility unpacks it, holds
        # one bundle named after the identity's title.
        $bundleFolder = Split-Path -Parent $bundle
        New-Item -ItemType Directory -Force -Path $bundleFolder | Out-Null
        Invoke-Native @('ditto', '-x', '-k', $download, $bundleFolder)
        $top = @(Get-ChildItem -LiteralPath $bundleFolder -Force | ForEach-Object Name)
        if ($top.Count -ne 1 -or $top[0] -cne (Split-Path -Leaf $bundle)) { throw "The zip holds '$($top -join "', '")', not one '$(Split-Path -Leaf $bundle)'." }
        $contents = Join-Path $bundle 'Contents'
        $macos = Join-Path $contents 'MacOS'
        $resources = Join-Path $contents 'Resources'

        # The Info.plist and the icon made for it, unchanged.
        $bundlePlist = Join-Path $contents 'Info.plist'
        if (-not (Test-Path -LiteralPath $bundlePlist -PathType Leaf) -or (Get-Sha256 $bundlePlist) -cne (Get-Sha256 $infoPlist)) { throw "The bundle's Contents/Info.plist is missing or differs from the one made for it ($infoPlist)." }
        $iconName = Split-Path -Leaf $icon
        $bundleIcon = Join-Path $resources $iconName
        if (-not (Test-Path -LiteralPath $bundleIcon -PathType Leaf) -or (Get-Sha256 $bundleIcon) -cne (Get-Sha256 $icon)) { throw "The bundle's Contents/Resources/$iconName is missing or differs from the icon made for it." }

        # Velopack's own files: UpdateMac, and sq.version in Resources with
        # the symbolic link to it in MacOS, naming this package and version.
        if (-not (Test-Path -LiteralPath (Join-Path $macos 'UpdateMac') -PathType Leaf)) { throw 'The bundle has no Contents/MacOS/UpdateMac, which Velopack needs to update it.' }
        $manifestFile = Join-Path $resources 'sq.version'
        if (-not (Test-Path -LiteralPath $manifestFile -PathType Leaf)) { throw 'The bundle has no Contents/Resources/sq.version.' }
        $manifest = Get-Content -LiteralPath $manifestFile -Raw
        foreach ($text in "<id>$($identityValues.packId)</id>", "<version>$Version</version>") {
            if (-not $manifest.Contains($text, [StringComparison]::Ordinal)) { throw "The bundle's Contents/Resources/sq.version lacks '$text'." }
        }
        $link = Get-Item -LiteralPath (Join-Path $macos 'sq.version') -Force -ErrorAction SilentlyContinue
        if ($null -eq $link -or $link.LinkType -cne 'SymbolicLink') { throw "The bundle's Contents/MacOS/sq.version is not the symbolic link to Resources/sq.version that vpk makes." }

        # The publish, as vpk packs it; none of the files vpk leaves out. Each
        # file that is not Mach-O is unchanged (codesign --deep keeps its
        # signature in extended attributes, not in the file). Each Mach-O file,
        # the main program among them, is only required to be there and still
        # Mach-O: the seal with codesign --deep -f signs it again, so its bytes
        # change (its signature is checked in the next step).
        if (-not (Test-Path -LiteralPath $packedProgram -PathType Leaf)) { throw "The bundle has no Contents/MacOS/$program." }
        $machOMark = 'Mach-O, signed again by the seal'
        $publishedMachO = [Collections.Generic.HashSet[string]]::new([string[]] @(Get-MachOFiles $publishDirectory), [StringComparer]::Ordinal)
        $packedMachO = [Collections.Generic.HashSet[string]]::new([string[]] @(Get-MachOFiles $macos), [StringComparer]::Ordinal)
        $published = [hashtable]::new([StringComparer]::Ordinal)
        foreach ($file in Get-ChildItem -LiteralPath $publishDirectory -Recurse -File) {
            $relative = [IO.Path]::GetRelativePath($publishDirectory, $file.FullName) -replace '\\', '/'
            $published[$relative] = if ($publishedMachO.Contains($relative)) { $machOMark } else { Get-Sha256 $file.FullName }
        }
        $packed = [hashtable]::new([StringComparer]::Ordinal)
        foreach ($file in Get-ChildItem -LiteralPath $macos -Recurse -File) {
            if ($file.LinkType) { continue }
            $relative = [IO.Path]::GetRelativePath($macos, $file.FullName) -replace '\\', '/'
            $packed[$relative] = if ($packedMachO.Contains($relative)) { $machOMark } else { Get-Sha256 $file.FullName }
        }
        $comparison = Compare-PackedPayload -Published $published -Packed $packed
        $different = @($comparison.Problems)
        $leftOut = @($comparison.LeftOut)
        $record.checks['left out by vpk'] = if ($leftOut.Count -gt 0) { $leftOut -join ', ' } else { 'nothing' }
        Write-Host "Left out by vpk, as its pattern says: $($record.checks['left out by vpk'])."
        if ($different.Count -gt 0) { throw "The bundle does not hold the publish as vpk packs it: $(@($different | Select-Object -First 10) -join ', ')$(if ($different.Count -gt 10) { ", and $($different.Count - 10) more" })." }
        $keptCount = $published.Count - $leftOut.Count
        "assets as expected; the feed names $($identityValues.packId) $Version; the zip holds '$(Split-Path -Leaf $bundle)' with the Info.plist and $iconName made for it, UpdateMac, sq.version and the $keptCount published files vpk keeps ($(@($publishedMachO | Where-Object { -not (Test-VpkLeavesOut -RelativePath $_) }).Count) Mach-O files signed again by the seal, every other one unchanged), and not the $($leftOut.Count) it leaves out ($($record.checks['left out by vpk']))"
    }
}

# What codesign says of the packed bundles (release design 2.5.1, step 3).
# Linux and Windows packages carry no signature.
Invoke-Step 'packed signature checks' {
    if ($system -cne 'macOS') {
        $record.signing.packed = "none: a $system package carries no signature (release design 2.5)"
        $record.signing.packed
    } else {
        $codesignPath = @(Get-Command 'codesign' -CommandType Application -ErrorAction SilentlyContinue | ForEach-Object Source)
        if ($codesignPath.Count -eq 0) { throw 'codesign was not found on PATH.' }
        Write-Host "codesign: $($codesignPath[0]); macOS $(& sw_vers -productVersion) on $(& uname -m)"
        # Each step runs in its own scope, so the bundle's folders are named
        # again here: the step 'packed checks' set its own.
        $contents = Join-Path $bundle 'Contents'

        # A judged check that fails is held, not thrown, so that the packed
        # start still runs: only it shows whether such a bundle starts, on
        # Apple silicon above all (release design 2.5.1, fallback (a)). Each
        # part below runs in a try whose catch holds its failure; the step
        # 'signature verdict', after the packed start, fails the run with
        # every failure held here.
        $hold = {
            param([string] $Part, [Management.Automation.ErrorRecord] $Failure)
            $message = "${Part}: $($Failure.Exception.Message)"
            $signingFailures.Add($message)
            $record.signing.failures = $signingFailures.ToArray()
            Write-Host "::warning title=Packing $Rid::A judged signature check failed and is held until the packed start has run: $message"
        }

        # 1. The strict check of the bundle a person unpacks from the zip.
        try {
            Write-Host '--- strict check of the zip''s bundle (judged)'
            $strict = Invoke-Recorded @('codesign', '--verify', '--deep', '--strict', '--verbose=2', $bundle)
            $record.signing.zipBundleStrict = "exit code $($strict.ExitCode): $($strict.Lines -join ' / ')"
            if ($strict.ExitCode -ne 0) { throw "codesign --verify --deep --strict refuses the zip's bundle (exit code $($strict.ExitCode)): $($strict.Lines -join ' / ')" }
            foreach ($text in 'valid on disk', 'satisfies its Designated Requirement') {
                if (-not $strict.Text.Contains($text, [StringComparison]::Ordinal)) { throw "codesign --verify --deep --strict passed the zip's bundle without saying '$text'." }
            }
        } catch { & $hold 'strict check of the zip''s bundle' $_ }

        # 2. The bundle's own signature: ad hoc, under the identity's bundle id.
        try {
            Write-Host '--- the bundle''s signature (judged: ad hoc, under the bundle id)'
            $display = Invoke-Recorded @('codesign', '--display', '--verbose=4', $bundle)
            if ($display.ExitCode -ne 0) { throw "codesign --display could not read the bundle's signature (exit code $($display.ExitCode))." }
            if (-not $display.Text.Contains('Signature=adhoc', [StringComparison]::Ordinal)) { throw "The bundle's signature is not ad hoc: codesign --display says no 'Signature=adhoc'." }
            if (-not ($display.Lines -ccontains "Identifier=$($identityValues.bundleId)")) { throw "The bundle is not signed under its bundle id: codesign --display says no 'Identifier=$($identityValues.bundleId)'." }
            $flags = @($display.Lines | Where-Object { $_ -match 'flags=' }) | Select-Object -First 1
            $record.signing.zipBundleSignature = "Signature=adhoc, Identifier=$($identityValues.bundleId), $flags"
        } catch { & $hold 'the zip''s bundle''s own signature' $_ }

        # 3. Recorded, not judged: the main program's entitlements, UpdateMac's
        # signature, and Gatekeeper's verdict (a runner's bundle carries no
        # quarantine mark, so this is the verdict, not the dialog).
        Write-Host '--- recorded, not judged'
        $entitlements = Invoke-Recorded @('codesign', '--display', '--entitlements', '-', '--xml', $packedProgram)
        $record.signing.mainProgramEntitlements = "exit code $($entitlements.ExitCode): $($entitlements.Lines -join ' ')"
        $updateMac = Invoke-Recorded @('codesign', '--display', '--verbose=2', (Join-Path $bundle 'Contents' 'MacOS' 'UpdateMac'))
        $record.signing.updateMacSignature = "exit code $($updateMac.ExitCode): $(@($updateMac.Lines | Where-Object { $_ -match '^(Identifier|Signature|CodeDirectory|Format)' }) -join ' / ')"
        $gatekeeper = Invoke-Recorded @('spctl', '--assess', '--type', 'execute', '--verbose=2', $bundle)
        $record.signing.gatekeeper = "exit code $($gatekeeper.ExitCode): $($gatekeeper.Lines -join ' / ')"

        # 4. Each Mach-O file of the zip's bundle, one by one (judged).
        # For the main program codesign verifies the whole bundle (Apple's
        # Security, DiskRep::bestGuess: "the main executable of a recognized
        # bundle"), without --strict; part 1 has judged that already.
        try {
            Write-Host '--- each Mach-O file of the zip''s bundle (judged)'
            $zipFiles = Test-EachSignature $contents 'the zip''s bundle'
            $record.signing.zipBundleFiles = "$($zipFiles.Files.Count) Mach-O files, $($zipFiles.Failed.Count) invalid"
            if ($zipFiles.Failed.Count -gt 0) { throw "$($zipFiles.Failed.Count) Mach-O file(s) of the zip's bundle fail codesign --verify: $($zipFiles.Failed -join ', ')." }
        } catch { & $hold 'each Mach-O file of the zip''s bundle' $_ }

        # 5. The bundle inside the full package, which an update unpacks.
        # vpk's package breaks the bundle's seal: EasyZip keeps no extended
        # attributes, where the seal put the signatures of the files that are
        # not Mach-O (vpk 1.2.161 says so itself, OsxPackCommandRunner.cs,
        # lines 58 and 59), and it stores the symbolic link MacOS/sq.version
        # as a file sq.version.__symlink (EasyZip.cs, lines 171 to 184). So
        # whatever verifies the whole bundle is recorded, not judged: the
        # strict check, and codesign --verify on the main program, which
        # codesign takes for the bundle itself (Apple's Security,
        # DiskRep::bestGuess). Judged: the package's bundle holds the zip's
        # Mach-O files byte for byte, whose signatures part 4 judged, and each
        # of them but the main program passes codesign --verify on its own
        # (a Mach-O file carries its signature inside it).
        $packageFolder = Join-Path $out 'package'
        try {
            Write-Host '--- the bundle inside the full package'
            New-Item -ItemType Directory -Force -Path $packageFolder | Out-Null
            Invoke-Native @('ditto', '-x', '-k', (Join-Path $releaseDirectory $assets[1]), $packageFolder)
            $plists = @(Get-ChildItem -LiteralPath $packageFolder -Recurse -File -Filter 'Info.plist' | Where-Object { (Split-Path -Leaf (Split-Path -Parent $_.FullName)) -ceq 'Contents' })
            if ($plists.Count -ne 1) { throw "The full package holds $($plists.Count) bundles (Contents/Info.plist), not one." }
            $packageContents = Split-Path -Parent $plists[0].FullName
            Write-Host "The full package's bundle: $([IO.Path]::GetRelativePath($packageFolder, (Split-Path -Parent $packageContents)))"
            if ((Get-Sha256 $plists[0].FullName) -cne (Get-Sha256 $infoPlist)) { throw "The full package's Contents/Info.plist differs from the one made for the bundle." }
            $packageFiles = Test-EachSignature $packageContents 'the package''s bundle'
            $record.signing.packageBundleFiles = "$($packageFiles.Files.Count) Mach-O files, $(@($packageFiles.Failed | Where-Object { $_ -cne "MacOS/$program" }).Count) invalid besides the main program (recorded)"
            Write-Host '--- strict check of the package''s bundle (recorded, not judged)'
            $packageStrict = Invoke-Recorded @('codesign', '--verify', '--deep', '--strict', '--verbose=2', (Split-Path -Parent $packageContents))
            $record.signing.packageBundleStrict = "recorded, not judged: exit code $($packageStrict.ExitCode): $($packageStrict.Lines -join ' / ')"
            foreach ($name in "MacOS/$program", 'MacOS/UpdateMac') {
                if ($packageFiles.Files -cnotcontains $name) { throw "The full package's bundle has no Mach-O file Contents/$name." }
            }
            $mainName = "MacOS/$program"
            $record.signing.packageMainProgram = "recorded, not judged: codesign --verify $(if ($packageFiles.Failed -ccontains $mainName) { 'refuses it (it verifies the package''s bundle)' } else { 'passes it' })"
            $notSame = @($packageFiles.Files | Where-Object { -not (Test-Path -LiteralPath (Join-Path $contents $_) -PathType Leaf) -or (Get-Sha256 (Join-Path $packageContents $_)) -cne (Get-Sha256 (Join-Path $contents $_)) })
            if ($notSame.Count -gt 0) { throw "The full package's bundle holds Mach-O files that differ from the zip's bundle's: $($notSame -join ', ')." }
            $judgedFailed = @($packageFiles.Failed | Where-Object { $_ -cne $mainName })
            if ($judgedFailed.Count -gt 0) { throw "$($judgedFailed.Count) Mach-O file(s) of the full package's bundle fail codesign --verify: $($judgedFailed -join ', ')." }
        } catch { & $hold 'the bundle inside the full package' $_ }
        finally { Remove-Item -LiteralPath $packageFolder -Recurse -Force -ErrorAction SilentlyContinue }

        if ($signingFailures.Count -gt 0) {
            "$($signingFailures.Count) judged check(s) FAILED, held so that the packed start still runs; the step 'signature verdict' fails the run after it: $($signingFailures -join ' | ')"
        } else {
            "the zip's bundle passes codesign --verify --deep --strict and is signed ad hoc as $($identityValues.bundleId) ($flags); all $($zipFiles.Files.Count) Mach-O files of the zip's bundle pass codesign --verify; the package's bundle's $($packageFiles.Files.Count) Mach-O files are the zip's, and all but the main program pass codesign --verify on their own; the package's bundle under the strict check: exit code $($packageStrict.ExitCode) (recorded)"
        }
    }
}

Invoke-Step 'packed start with a window' {
    $logName = "velopack_$($identityValues.packId).log"
    if ($system -ceq 'macOS') {
        # The packed program inside the bundle unpacked from the zip: macOS on
        # Apple silicon starts no program whose signature is missing or
        # broken. Velopack's log is removed after it, so that the log below
        # comes from the bundle opened with open -n.
        $velopackLog = Join-Path $HOME 'Library' 'Logs' $logName
        $run = Invoke-Program $packedProgram @('--self-check') 'self-check-packed' 180
        if (-not ($run.Ended -and $run.ExitCode -eq 0)) {
            throw "The packed program $packedProgram --self-check $(if ($run.Ended) { "ended with exit code $($run.ExitCode)" } else { 'did not end within 180 s' }) ($($run.Logs)); on Apple silicon a refused signature ends it at once."
        }
        Remove-Item -LiteralPath $velopackLog -Force -ErrorAction SilentlyContinue
    } elseif ($system -ceq 'Windows') {
        # Setup installs per user and silently, then starts the installed
        # program once on its own (VELOPACK_FIRSTRUN): that copy is stopped,
        # and the installed program runs --self-check. A root already there is
        # refused, so that an earlier install is neither judged nor removed.
        if (Test-Path -LiteralPath $installRoot) { throw "$(Hide-UserFolders $installRoot) already exists: an earlier install of $($identityValues.packId) is there, and this run neither judges nor removes it." }
        $windowsInstall.Started = [DateTime]::UtcNow
        $windowsInstall.Installed = $true
        $setup = Invoke-Waited $download @('--silent') 300
        if (-not $setup.Ended) { throw "$($assets[0]) --silent did not end within 300 s." }
        if ($setup.ExitCode -ne 0) { throw "$($assets[0]) --silent ended with exit code $($setup.ExitCode)." }
        $firstRun = Stop-InstalledCopies 20
        foreach ($path in $packedProgram, $updateExe) {
            if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Setup ended with exit code 0 but installed no $(Hide-UserFolders $path)." }
        }
        $entry = Get-ItemProperty -LiteralPath $uninstallKey -ErrorAction SilentlyContinue
        $quiet = if ($entry -and $entry.PSObject.Properties['QuietUninstallString']) { Hide-UserFolders ([string] $entry.QuietUninstallString).Trim('"') } else { 'none' }
        $record.packedStart.install = "$($assets[0]) --silent: exit code 0 in $($setup.Seconds) s into $(Hide-UserFolders $installRoot); first-run copies stopped: $firstRun; uninstall entry: $(if ($entry) { 'there' } else { 'MISSING' }), QuietUninstallString $quiet"
        $velopackLog = $null
        $run = Invoke-Program $packedProgram @('--self-check') 'self-check-packed' 180
        if (-not ($run.Ended -and $run.ExitCode -eq 0)) {
            throw "The installed program's --self-check $(if ($run.Ended) { "ended with exit code $($run.ExitCode)" } else { 'did not end within 180 s' }) ($($run.Logs))."
        }
    } else {
        # The packed program's own self-check first. When it fails because the
        # host cannot mount the AppImage (no FUSE), the AppImage runs extracted.
        $velopackLog = Join-Path ([IO.Path]::GetTempPath()) $logName
        Remove-Item -LiteralPath $velopackLog -Force -ErrorAction SilentlyContinue
        $run = Invoke-Program $download @('--self-check') 'self-check-packed' 180
        $record.packedStart.appImageRun = 'mounted through FUSE'
        if (-not ($run.Ended -and $run.ExitCode -eq 0)) {
            if ($run.Output -notmatch '(?i)fuse|fusermount|cannot mount') {
                throw "The packed program's --self-check $(if ($run.Ended) { "ended with exit code $($run.ExitCode)" } else { 'did not end within 180 s' }) ($($run.Logs))."
            }
            $firstLine = @($run.Output -split "`n" | Where-Object { $_ -match '(?i)fuse|fusermount|cannot mount' })[0]
            Write-Host "::warning title=Packing $Rid::This host cannot mount the AppImage ($firstLine); it runs extracted (APPIMAGE_EXTRACT_AND_RUN=1) from here on."
            $record.packedStart.appImageRun = 'extracted (APPIMAGE_EXTRACT_AND_RUN=1): the host could not mount it'
            $record.packedStart.mountError = $firstLine
            $env:APPIMAGE_EXTRACT_AND_RUN = '1'
            $run = Invoke-Program $download @('--self-check') 'self-check-packed-extracted' 300
            if (-not ($run.Ended -and $run.ExitCode -eq 0)) {
                throw "The packed program's --self-check, extracted, $(if ($run.Ended) { "ended with exit code $($run.ExitCode)" } else { 'did not end within 300 s' }) ($($run.Logs))."
            }
        }
    }
    $record.packedStart.selfCheck = "exit code 0: $($run.LastLine)"

    # The real window, through the trial's window script for this system
    # ($windowCalls), which finds the window by its title: every call must end
    # with exit code 0, or the step fails.
    $pwsh = (Get-Process -Id $PID).Path
    foreach ($windowCall in $windowCalls) {
        Write-Host ('Running: ' + (Format-CommandLine (@('pwsh') + $windowCall)))
        & $pwsh @windowCall | Out-Host
        $windowExit = $LASTEXITCODE
        if ($windowExit -ne 0) {
            throw "$(Format-CommandLine $windowCall[2..($windowCall.Count - 1)]) ended with exit code $windowExit on the packed program: its window did not open and close as required (the .md files in window/ say why)."
        }
        $record.packedStart["window script $(Split-Path -Leaf $windowCall[2]) $(if ($windowCall[3] -ceq '-Part') { $windowCall[4] })".TrimEnd()] = 'exit code 0'
    }
    $platformFile = Join-Path $windowDirectory $(if ($system -ceq 'macOS') { 'platform-check-macos.json' } elseif ($system -ceq 'Windows') { 'platform-check-windows.json' } else { 'platform-check-xvfb.json' })
    if (-not (Test-Path -LiteralPath $platformFile -PathType Leaf)) { throw "The packed program wrote no platform check (window/$(Split-Path -Leaf $platformFile))." }
    $platform = Get-Content -LiteralPath $platformFile -Raw | ConvertFrom-Json
    if (Get-Field $platform 'error') { throw "The packed program's platform check broke: $(Get-Field $platform 'error')." }
    foreach ($step in 'fileDialog', 'launcher', 'restart') {
        $result = Get-Field $platform $step
        $record.packedStart["platformCheck $step"] = if ($null -eq $result) { 'not tried' } else { "ok $(Get-Field $result 'ok'): $(Get-Field $result 'detail')" }
    }
    foreach ($name in 'operatingSystem', 'runtimeIdentifier', 'renderScaling') {
        $record.packedStart["platformCheck $name"] = "$(Get-Field $platform $name)"
    }

    # Velopack found the package the program runs from: only then does it
    # write its log under the package id, with the manifest's path. On
    # Windows its log is looked for where Velopack may write it.
    if ($system -ceq 'Windows') {
        $velopackLog = Find-VelopackLogs
        if (-not $velopackLog) { throw "Velopack wrote no velopack*.log since the install: $($record.packedStart.velopackLogsFound)." }
        $logName = Split-Path -Leaf $velopackLog
    }
    if (-not (Test-Path -LiteralPath $velopackLog -PathType Leaf)) {
        if ($system -ceq 'macOS') { throw "Velopack wrote no $logName in ~/Library/Logs: the bundle opened with open -n did not find the package it runs from (Contents/MacOS/UpdateMac and sq.version), so it could never update itself." }
        throw "Velopack wrote no $logName in the temporary folder: the packed program did not find the package it runs from (APPIMAGE did not name the AppImage file), so it could never update itself."
    }
    Copy-Item -LiteralPath $velopackLog -Destination (Join-Path $logDirectory $logName) -Force
    $located = @(Select-String -LiteralPath $velopackLog -SimpleMatch 'Located valid manifest file at:')
    if ($located.Count -eq 0) { throw "Velopack's $logName never says 'Located valid manifest file at:': the packed program did not find its own package." }
    $record.packedStart.velopackLog = "$(Hide-UserFolders $velopackLog), $($located.Count) starts located the package"

    # What the starts left on disk besides the log, recorded and not judged.
    if ($system -ceq 'macOS') {
        $cacheFolder = Join-Path $HOME 'Library' 'Caches' 'velopack' $identityValues.packId
        $record.packedStart.velopackCacheFolder = "$cacheFolder $(if (Test-Path -LiteralPath $cacheFolder) { 'exists' } else { 'does not exist' })"
        $record.packedStart.menuBarName = 'read it from window/example-window.png (the bundle''s name, or "Avalonia Application" until #439)'
        # open -n hands the bundle launchd's environment, not this step's.
        $record.packedStart.environment = "the --self-check ran with this step's TZ '$env:TZ' and LANG '$env:LANG'; the two starts through open -n ran in launchd's environment, without them (recorded, not judged)"
        "the packed program's --self-check passed; the bundle opened with open -n showed its example window and closed, and ran the platform check to its end; Velopack located the package ($logName)"
    } elseif ($system -ceq 'Windows') {
        "Setup installed it silently; the installed program's --self-check passed; its window opened and closed itself, and the platform check ran to its end; Velopack located the package ($(Hide-UserFolders $velopackLog))"
    } else {
        $cacheFolder = "/var/tmp/velopack/$($identityValues.packId)"
        $record.packedStart.velopackCacheFolder = "$cacheFolder $(if (Test-Path -LiteralPath $cacheFolder) { 'exists' } else { 'does not exist' })"
        $md5 = [Convert]::ToHexString([Security.Cryptography.MD5]::HashData([Text.Encoding]::UTF8.GetBytes("file://$download"))).ToLowerInvariant()
        $thumbnail = Join-Path $HOME '.cache' 'thumbnails' 'normal' "$md5.png"
        $record.packedStart.thumbnail = "$thumbnail $(if (Test-Path -LiteralPath $thumbnail) { 'exists' } else { 'does not exist' })"
        "$($record.packedStart.appImageRun); --self-check passed; the window opened and closed with exit code 0; the platform check ran to its end; Velopack located the package ($logName)"
    }
}
# The judged signature checks held by 'packed signature checks' fail the run
# here, after the packed start has said whether the bundle starts.
Invoke-Step 'signature verdict' {
    if ($signingFailures.Count -gt 0) { throw "$($signingFailures.Count) judged signature check(s) failed before the packed start, which ran anyway: $($signingFailures -join ' | ')" }
    if ($system -ceq 'macOS') { 'every judged signature check passed' } else { "none: a $system package carries no signature" }
}
# The Windows row is removed again as a person removes it (Apps, Uninstall),
# through the uninstall entry's QuietUninstallString.
if ($system -ceq 'Windows') {
    Invoke-Step 'uninstall' {
        Invoke-WindowsUninstall
    }
}
Invoke-Step 'row record' {
    $record.files = @(foreach ($name in $assets) {
            $path = Join-Path $releaseDirectory $name
            [ordered] @{ name = $name; bytes = (Get-Item -LiteralPath $path).Length; sha256 = Get-Sha256 $path }
        })
    $record.passed = $true
    Save-Record
    "row-$Rid.json with $($record.files.Count) files"
}

Save-Record
$summary = [Collections.Generic.List[string]]::new()
$summary.Add("### The $Rid row, packed and started ($($identityValues.packId) $Version)")
$summary.Add('')
$summary.Add('| Step | Result |')
$summary.Add('|---|---|')
foreach ($key in $record.checks.Keys) { $summary.Add("| $key | $(("$($record.checks[$key])") -replace '\|', '/') |") }
foreach ($key in $record.signing.Keys) { $summary.Add("| signing: $key | $(("$($record.signing[$key])") -replace '\|', '/') |") }
foreach ($key in $record.packedStart.Keys) { $summary.Add("| packed start: $key | $(("$($record.packedStart[$key])") -replace '\|', '/') |") }
$summary | ForEach-Object { Write-Host $_ }
if ($env:GITHUB_STEP_SUMMARY) { $summary | Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Encoding utf8 }
Write-Host "Packed $Rid and started it in a window: every check passed. The record is $recordPath."
