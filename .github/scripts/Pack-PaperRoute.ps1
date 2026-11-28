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

-DryRun prints the commands it would run and runs nothing: no publish, no pack,
no file written. -HostSystem stands in for this host's system, for tests, and
only with -DryRun: a real run always packs for the host it runs on.

The modes candidate, rehearsal and release, the Windows and Mac rows and
-PublishDirectory belong to later pull requests (CS1, RW2, PK2, PK3, U1) and are
refused until then.
.EXAMPLE
pwsh -NoProfile -File ./.github/scripts/Pack-PaperRoute.ps1 -Rid linux-x64 -Mode ci -Identity rehearsal -Track preview -Version 1.1.0-ci.7 -OutputDirectory ./artifacts/packed-linux-x64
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
    [string] $HostSystem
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
if ($Mode -cne 'ci') { throw (New-PackError 'not built yet' "Mode '$Mode' is not built yet; this script packs in ci mode only.") }
$matrix = Read-ReleaseMatrix
$row = Get-ReleaseRow -Matrix $matrix -Rid $Rid
$system = Get-ReleaseSystem -Rid $Rid
if ($Rid -cne 'linux-x64') { throw (New-PackError 'not built yet' "The row '$Rid' is not packed by this script yet; it packs linux-x64 only.") }
if ($PublishDirectory) { throw (New-PackError 'not built yet' "-PublishDirectory (packing an earlier publish again) is not built yet, so '$PublishDirectory' cannot be used.") }
$identityValues = Get-ReleaseIdentity -Matrix $matrix -Identity $Identity
Confirm-ReleaseVersion -Version $Version -Track $Track
$channel = Get-ReleaseChannel -Matrix $matrix -Rid $Rid -Track $Track
$hostName = if ($HostSystem) { $HostSystem } else { Get-HostSystem }
Confirm-PackHost -Rid $Rid -HostSystem $hostName
if ($hostName -cne $system) {
    throw (New-PackError 'runs on its own system' "ci mode starts the $Rid row's program, so the row packs on $system; this host is $hostName.")
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
if ((Test-Path -LiteralPath $out -PathType Leaf) -or
    ((Test-Path -LiteralPath $out -PathType Container) -and @(Get-ChildItem -LiteralPath $out -Force).Count -gt 0)) {
    throw (New-PackError 'fresh output' "'$out' exists and is not an empty folder; a pack goes into a new folder, so that no earlier package becomes its base.")
}
$writeNotes = -not $ReleaseNotes
$notes = if ($writeNotes) { Join-Path $out 'ci-release-notes.md' } else { [IO.Path]::GetFullPath($ReleaseNotes) }
if (-not $writeNotes -and -not (Test-Path -LiteralPath $notes -PathType Leaf)) {
    throw (New-PackError 'release notes' "There is no release notes file at '$notes'.")
}

$numeric = Get-NumericVersion -Version $Version
$velopack = [string] $matrix.velopack
$program = [string] $matrix.program
$publishDirectory = Join-Path $out 'publish' $Rid
$releaseDirectory = Join-Path $out 'releases'
$logDirectory = Join-Path $out 'logs'
$windowDirectory = Join-Path $out 'window'
$recordPath = Join-Path $out "row-$Rid.json"
$project = Join-Path $repoRoot 'PaperRoute.Desktop' 'PaperRoute.Desktop.csproj'
$icon = Join-Path $repoRoot 'ManuscriptPipeline' 'Assets' 'PaperRoute.png'
$windowScript = Join-Path $PSScriptRoot 'Show-TrialWindowOnLinux.ps1'
$assets = @(Get-ExpectedAssets -Matrix $matrix -Rid $Rid -Identity $Identity -Track $Track -Version $Version)
$appImage = Join-Path $releaseDirectory $assets[0]
$packArguments = @(Get-PackArguments -Matrix $matrix -Rid $Rid -Identity $Identity -Track $Track -Version $Version `
        -PackDirectory $publishDirectory -OutputDirectory $releaseDirectory -ReleaseNotes $notes -Icon $icon)
$publishCall = @('dotnet', 'publish', $project, '--configuration', 'Release', '--runtime', $Rid, '--self-contained', 'true',
    '-p:PaperRouteShipName=true', "-p:Version=$Version", '-p:ContinuousIntegrationBuild=true', '-p:PublishSingleFile=false',
    '-p:DebugType=None', "-p:PublishDir=$publishDirectory/")
$vpkCall = @('dnx', 'vpk', '--version', $velopack, 'pack') + $packArguments

if ($DryRun) {
    Write-Output "row: $Rid ($system); mode: $Mode; identity: $Identity ($($identityValues.packId)); track: $Track; channel: $channel; version: $Version ($numeric)"
    Write-Output ('publish: ' + (Format-CommandLine $publishCall))
    Write-Output ('pack: ' + (Format-CommandLine $vpkCall))
    Write-Output ('start: ' + (Format-CommandLine @($appImage, '--self-check')))
    Write-Output ('window: ' + (Format-CommandLine @('pwsh', '-NoProfile', '-File', $windowScript, '-Program', $appImage, '-Out', $windowDirectory, '-RequireWindow')))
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
    velopack       = $velopack
    program        = $program
    host           = [Runtime.InteropServices.RuntimeInformation]::OSDescription
    bundledRuntime = $null
    files          = @()
    checks         = [ordered] @{}
    packedStart    = [ordered] @{}
    failedStep     = $null
    passed         = $false
}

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
        $record.failedStep = $Name
        $record.checks[$Name] = "failed: $message"
        Save-Record
        Write-Host "::error title=Packing $Rid::Step '$Name' failed: $message"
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

New-Item -ItemType Directory -Force -Path $out, $logDirectory | Out-Null
if ($writeNotes) {
    Set-Content -LiteralPath $notes -Encoding utf8NoBOM -Value "A build of $($identityValues.title) $Version made by CI to test the packing. It is never released."
}
Write-Host "Packing $Rid in $Mode mode: $($identityValues.packId) $Version on $channel, with vpk $velopack, into $out."
Save-Record

# ------------------------------------------------------------------ the steps

Invoke-Step 'publish' {
    Write-Host "dotnet SDK $(& dotnet --version)"
    Write-Host ('Running: ' + (Format-CommandLine $publishCall))
    Invoke-Native $publishCall
    $files = @(Get-ChildItem -LiteralPath $publishDirectory -Recurse -File)
    "$($files.Count) files, $([Math]::Round(($files | Measure-Object -Property Length -Sum).Sum / 1MB, 1)) MB"
}

Invoke-Step 'payload checks' {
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
    $problems = @(Get-PayloadProblems -Matrix $matrix -Rid $Rid -Directory $publishDirectory -Version $Version)
    if ($problems.Count -gt 0) { throw "The publish is not what a pack needs: $($problems -join ' ')" }
    "$program.dll, PaperRoute.ViewModels.dll and PaperRoute.Core.dll carry $numeric and $Version; PaperRoute.Platform.dll and $((Get-ExpectedNativeFiles -Rid $Rid) -join ', ') are there; bundled runtime: $($record.bundledRuntime)"
}

Invoke-Step 'self-check of the publish' {
    $run = Invoke-Program (Join-Path $publishDirectory $program) @('--self-check') 'self-check-publish' 120
    if (-not $run.Ended) { throw "The published program's --self-check did not end within 120 s ($($run.Logs))." }
    if ($run.ExitCode -ne 0) { throw "The published program's --self-check ended with exit code $($run.ExitCode) ($($run.Logs))." }
    "exit code 0: $($run.LastLine)"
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

    # The feed names this build's full package, with its hash and size.
    $full = Join-Path $releaseDirectory $assets[1]
    $feed = @(Get-Field (Get-Content -LiteralPath (Join-Path $releaseDirectory "releases.$channel.json") -Raw | ConvertFrom-Json) 'Assets')
    if ($feed.Count -ne 1) { throw "releases.$channel.json lists $($feed.Count) packages, not one." }
    $entry = $feed[0]
    $wanted = [ordered] @{ PackageId = $identityValues.packId; Version = $Version; FileName = $assets[1] }
    foreach ($key in $wanted.Keys) {
        if ([string] (Get-Field $entry $key) -cne $wanted[$key]) { throw "releases.$channel.json has $key '$(Get-Field $entry $key)', not '$($wanted[$key])'." }
    }
    if ([string] (Get-Field $entry 'Type') -cne 'Full') { throw "releases.$channel.json lists a package of type '$(Get-Field $entry 'Type')', not Full." }
    if ([string] (Get-Field $entry 'SHA256') -ine (Get-Sha256 $full)) { throw "releases.$channel.json gives another SHA-256 than the full package's." }
    if ([long] (Get-Field $entry 'Size') -ne (Get-Item -LiteralPath $full).Length) { throw "releases.$channel.json gives another size than the full package's." }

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
    if ($insideHash -cne (Get-Sha256 $appImage)) { throw "The AppImage inside the full package differs from $($assets[0])." }

    # The AppImage holds the publish unchanged, Velopack's own files and the
    # desktop entry, with the kept program name and the package id.
    $extractDirectory = Join-Path $out 'extract'
    New-Item -ItemType Directory -Force -Path $extractDirectory | Out-Null
    $run = Invoke-Program $appImage @('--appimage-extract') 'appimage-extract' 300 $extractDirectory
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
}

Invoke-Step 'packed start with a window' {
    # The packed program's own self-check first. When it fails because the
    # host cannot mount the AppImage (no FUSE), the AppImage runs extracted.
    $logName = "velopack_$($identityValues.packId).log"
    $velopackLog = Join-Path ([IO.Path]::GetTempPath()) $logName
    Remove-Item -LiteralPath $velopackLog -Force -ErrorAction SilentlyContinue
    $run = Invoke-Program $appImage @('--self-check') 'self-check-packed' 180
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
        $run = Invoke-Program $appImage @('--self-check') 'self-check-packed-extracted' 300
        if (-not ($run.Ended -and $run.ExitCode -eq 0)) {
            throw "The packed program's --self-check, extracted, $(if ($run.Ended) { "ended with exit code $($run.ExitCode)" } else { 'did not end within 300 s' }) ($($run.Logs))."
        }
    }
    $record.packedStart.selfCheck = "exit code 0: $($run.LastLine)"

    # The real window, through the trial's window script, which finds the
    # window by its title and requires that it opens and closes cleanly.
    $pwsh = (Get-Process -Id $PID).Path
    Write-Host ('Running: ' + (Format-CommandLine @('pwsh', '-NoProfile', '-File', $windowScript, '-Program', $appImage, '-Out', $windowDirectory, '-RequireWindow')))
    & $pwsh -NoProfile -File $windowScript -Program $appImage -Out $windowDirectory -RequireWindow | Out-Host
    $windowExit = $LASTEXITCODE
    $record.packedStart.windowScriptExitCode = $windowExit
    if ($windowExit -ne 0) {
        throw "Show-TrialWindowOnLinux.ps1 ended with exit code $windowExit on the packed program: its window did not open and close as required (window/summary.md says why)."
    }
    $platformFile = Join-Path $windowDirectory 'platform-check-xvfb.json'
    if (-not (Test-Path -LiteralPath $platformFile -PathType Leaf)) { throw 'The packed program wrote no platform check (window/platform-check-xvfb.json).' }
    $platform = Get-Content -LiteralPath $platformFile -Raw | ConvertFrom-Json
    if (Get-Field $platform 'error') { throw "The packed program's platform check broke: $(Get-Field $platform 'error')." }
    foreach ($step in 'fileDialog', 'launcher', 'restart') {
        $result = Get-Field $platform $step
        $record.packedStart["platformCheck $step"] = if ($null -eq $result) { 'not tried' } else { "ok $(Get-Field $result 'ok'): $(Get-Field $result 'detail')" }
    }

    # Velopack found the package the program runs from: only then does it
    # write its log under the package id, with the manifest's path.
    if (-not (Test-Path -LiteralPath $velopackLog -PathType Leaf)) {
        throw "Velopack wrote no $logName in the temporary folder: the packed program did not find the package it runs from (APPIMAGE did not name the AppImage file), so it could never update itself."
    }
    Copy-Item -LiteralPath $velopackLog -Destination (Join-Path $logDirectory $logName) -Force
    $located = @(Select-String -LiteralPath $velopackLog -SimpleMatch 'Located valid manifest file at:')
    if ($located.Count -eq 0) { throw "Velopack's $logName never says 'Located valid manifest file at:': the packed program did not find its own package." }
    $record.packedStart.velopackLog = "$velopackLog, $($located.Count) starts located the package"

    # What the starts left on disk besides the log, recorded and not judged.
    $cacheFolder = "/var/tmp/velopack/$($identityValues.packId)"
    $record.packedStart.velopackCacheFolder = "$cacheFolder $(if (Test-Path -LiteralPath $cacheFolder) { 'exists' } else { 'does not exist' })"
    $md5 = [Convert]::ToHexString([Security.Cryptography.MD5]::HashData([Text.Encoding]::UTF8.GetBytes("file://$appImage"))).ToLowerInvariant()
    $thumbnail = Join-Path $HOME '.cache' 'thumbnails' 'normal' "$md5.png"
    $record.packedStart.thumbnail = "$thumbnail $(if (Test-Path -LiteralPath $thumbnail) { 'exists' } else { 'does not exist' })"
    "$($record.packedStart.appImageRun); --self-check passed; the window opened and closed with exit code 0; the platform check ran to its end; Velopack located the package ($logName)"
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
foreach ($key in $record.packedStart.Keys) { $summary.Add("| packed start: $key | $(("$($record.packedStart[$key])") -replace '\|', '/') |") }
$summary | ForEach-Object { Write-Host $_ }
if ($env:GITHUB_STEP_SUMMARY) { $summary | Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Encoding utf8 }
Write-Host "Packed $Rid and started it in a window: every check passed. The record is $recordPath."
