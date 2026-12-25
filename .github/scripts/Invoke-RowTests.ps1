#requires -Version 7.2
<#
.SYNOPSIS
Run one test project of a release row with CI's settings, keep its results file, and fail unless
every test passed, none skipped or inconclusive.

.DESCRIPTION
Release design 2.6, build 22 / RT1: the one way a row's tests are run, so that a release tests each
row as CI does. build.yml's Windows and Linux trial jobs and the core jobs call it; the release
workflow's build jobs will call it from RW2 on. The settings live here and nowhere else:

- every row: Release, --no-build, the results file <project>.trx in the results folder;
- PaperRoute.Desktop.Tests: tests marked Manual are run by hand only, so the filter
  TestCategory!=Manual; the view tests' pictures go into <results folder>/pictures;
- Linux and macOS rows: a five-minute hang timeout (a hung test host ends the run and names the
  test), TZ=Etc/UTC and LANG=en_US.UTF-8, set for the test run only.

A project without settings here is refused. The WinForms suite (PaperRoute.Tests) has none yet: in
build.yml it keeps its own step. A Windows runner's display is set by its own step before this one
(Set-RunnerDisplay.ps1).

The rule, as each job's step had it: no results, a test that did not pass (failed, skipped,
inconclusive, timed out or not run), or a run that ended with another exit code than 0 (a hang or
a crash) fails, with the cause in the message. The counts, the tests that do not pass and, when the
run failed, the run's own messages go to the log and to the job summary. -ReportOnly turns tests
that do not pass into a warning, also when the run then ended early, as the core-linux job's
report-only form always did; no results, or a run that ended with another exit code although
every test that reported a result passed, still fail.

A run checks that this system is the row's system, so a row cannot borrow another's settings.
-DryRun prints the settings and the dotnet test line and runs nothing, on any system.

.PARAMETER Project
The test project, by its path from the current folder (the repository's root in CI).

.PARAMETER Rid
The row: win-x64, linux-x64, osx-x64 or osx-arm64.

.PARAMETER ResultsDirectory
Where the results file goes. Default: TestResults under GITHUB_WORKSPACE (in CI), or under the
current folder.

.PARAMETER ReportOnly
Tests that do not pass give a warning instead of a failure (the core-linux job's
CORE_LINUX_REPORT_ONLY).

.PARAMETER SystemTests
PaperRoute.Desktop.Tests only: run the tests whose outcome can depend on the system's version, not
the whole interface suite (the list and its reasons are at $systemNames below). The minimum-systems
workflow uses it, since build.yml already runs the whole suite on four rows and it takes up to an
hour on the hosted Intel Mac. A release row and a trial job never give it.

.PARAMETER DryRun
Print the settings and the command; run nothing and check nothing.

.EXAMPLE
./.github/scripts/Invoke-RowTests.ps1 -Project PaperRoute.Desktop.Tests/PaperRoute.Desktop.Tests.csproj -Rid linux-x64

.OUTPUTS
A run returns one object: Project, Rid, Passed, Total and ResultsFile. A dry run returns its lines.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Project,
    [Parameter(Mandatory)] [ValidateSet('win-x64', 'linux-x64', 'osx-x64', 'osx-arm64')] [string] $Rid,
    [string] $ResultsDirectory,
    [switch] $ReportOnly,
    [switch] $SystemTests,
    [switch] $DryRun
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$name = [IO.Path]::GetFileNameWithoutExtension($Project)
$desktop = $name -eq 'PaperRoute.Desktop.Tests'
if (-not $desktop -and $name -ne 'PaperRoute.Core.Tests') {
    throw "No row-test settings for $Project. This script holds settings for PaperRoute.Core.Tests and PaperRoute.Desktop.Tests only."
}
if ($SystemTests -and -not $desktop) { throw "-SystemTests belongs to PaperRoute.Desktop.Tests; $name runs whole." }
$unix = $Rid -notlike 'win-*'
if (-not $ResultsDirectory) {
    $workspace = if ($env:GITHUB_WORKSPACE) { $env:GITHUB_WORKSPACE } else { (Get-Location).Path }
    $ResultsDirectory = "$workspace/TestResults"
}

# What -SystemTests runs: the namespaces and classes of PaperRoute.Desktop.Tests whose tests start
# processes, call the system's own libraries or read its files and folders, so that an older version
# of the system can break them. All others draw headless pages or read models, the same everywhere.
# MinimumSystemsTests fails when a name here finds no test.
$systemNames = @(
    'Platform.'                      # the instance lock, the hand-over to a second copy, how the app was started, the X11 class
    'Startup.'                       # real starts and restarts, the OpenSSL probe, the data folders, the recovery
    'Errors.'                        # signals, a crash, the messages to a terminal
    'Keys.'                          # libsecret, the macOS keychain, the key file and its permissions
    'Updates.'                       # Velopack's own folders and its feed
    'Fonts.'                         # text drawn by the shipped Skia and HarfBuzz libraries
    'Shell.AppEndTests.'             # the end of the session
    'Shell.AppMenuTests.'            # the app menu macOS makes
    'Shell.MacMenuBarTests.'         # the Mac's menu bar
    'SessionStartupProcessTests.'    # a start in a process of its own
    'MeasureModeTests.'              # a start in a process of its own that must refuse, and a link the system makes
    'ThreadClockTests.'              # the thread's running time, which the system's own library gives
    'PlatformCheckTests.'            # the file dialog, the launcher and a second copy, as their code asks for them
    'RunConditionsTests.'            # what the app reads about the computer
    'Settings.AboutDiagnosticsTests.' # the same, as About shows it
    'DefaultFolderLookupTests.'      # Documents and the other folders the system names
    'SnapshotTests.'                 # copies of a library folder
    'LibrarySaveTests.'              # a file written and put in another's place
    'Online.FailureWordsTests.'      # the system's own words for a failed connection
)

# The settings. Each is one line, so a test can show that dropping it changes the command.
$arguments = @('test', $Project, '--configuration', 'Release', '--no-build')
if ($unix) { $arguments += @('--blame-hang-timeout', '5m', '--blame-hang-dump-type', 'mini') }
if ($desktop) { $arguments += @('--filter', 'TestCategory!=Manual') }
if ($SystemTests) { $arguments[-1] += '&(' + (@($systemNames | ForEach-Object { "FullyQualifiedName~$name.$_" }) -join '|') + ')' }
$arguments += @('--logger', "trx;LogFileName=$name.trx", '--results-directory', $ResultsDirectory)
$environment = [ordered] @{}
if ($desktop) { $environment['PAPERROUTE_TRIAL_PICTURES'] = "$ResultsDirectory/pictures" }
if ($unix) {
    $environment['TZ'] = 'Etc/UTC'
    $environment['LANG'] = 'en_US.UTF-8'
}

function Format-Argument([string] $Text) {
    if ($Text -cmatch '^[A-Za-z0-9._/:=\\-]+$') { $Text } else { "'" + $Text.Replace("'", "''") + "'" }
}
$lines = @(@($environment.Keys | Sort-Object -CaseSensitive | ForEach-Object { "env $_=$($environment[$_])" }) +
    ('dotnet ' + (@($arguments | ForEach-Object { Format-Argument $_ }) -join ' ')))

if ($DryRun) {
    "Row tests of $name on $Rid (dry run: nothing runs)"
    $lines
    return
}

$os = if ($IsWindows) { 'win' } elseif ($IsMacOS) { 'osx' } elseif ($IsLinux) { 'linux' } else { 'unknown' }
$hostRid = "$os-$([Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant())"
if ($hostRid -ne $Rid) {
    throw "This is a $hostRid system, so it cannot run the $Rid row's tests with that row's settings. Give -Rid $hostRid, or run the $Rid row on its own runner."
}
if (-not (Test-Path -LiteralPath $Project -PathType Leaf)) {
    throw "No test project at $Project (from $((Get-Location).Path))."
}

$resultsFile = Join-Path $ResultsDirectory "$name.trx"
if (Test-Path -LiteralPath $resultsFile) {
    # A results file left from an earlier run must not be read as this run's.
    Remove-Item -LiteralPath $resultsFile
    Write-Host "Removed the results file of an earlier run: $resultsFile"
}

Write-Host "Row tests of $name on $Rid, with .NET SDK $(& dotnet --version):"
$lines | ForEach-Object { Write-Host "  $_" }
$saved = @{}
foreach ($key in $environment.Keys) {
    $saved[$key] = [Environment]::GetEnvironmentVariable($key)
    [Environment]::SetEnvironmentVariable($key, $environment[$key])
}
try {
    # To the log as it comes, never into this script's output, which is the one result object.
    & dotnet @arguments | Out-Host
    $exitCode = $LASTEXITCODE
}
finally {
    foreach ($key in $saved.Keys) { [Environment]::SetEnvironmentVariable($key, $saved[$key]) }
}

$trx = $null
$counters = $null
$runInfos = @()
if (Test-Path -LiteralPath $resultsFile) {
    $trx = [xml]::new()
    $trx.XmlResolver = $null
    $trx.Load($resultsFile)
    $counters = $trx.SelectSingleNode('//*[local-name()="ResultSummary"]/*[local-name()="Counters"]')
    # The run's own messages. When the hang timeout or a crash ends the test host, the hung test and
    # every test after it leave no result, and only an Error message here says so.
    $runInfos = @($trx.SelectNodes('//*[local-name()="ResultSummary"]/*[local-name()="RunInfos"]/*[local-name()="RunInfo"]'))
}
$runMessages = @($runInfos | Sort-Object -Stable { $_.GetAttribute('outcome') -ne 'Error' } |
    ForEach-Object { "$($_.GetAttribute('outcome')): $(($_.InnerText -replace '\s+', ' ').Trim())" })
$total = if ($null -eq $counters) { 0 } else { [int] $counters.GetAttribute('total') }
$passed = if ($total -ge 1) { [int] $counters.GetAttribute('passed') } else { 0 }
$notPassed = $total - $passed

$summary = [Collections.Generic.List[string]]::new()
if ($total -lt 1) {
    $summary.Add("$name on ${Rid}: no test results (dotnet test exit code $exitCode).")
}
else {
    $failed = [int] $counters.GetAttribute('failed')
    $skipped = [int] $counters.GetAttribute('notExecuted')
    $other = $total - $passed - $failed - $skipped
    $line = "$name on ${Rid}: $passed passed, $failed failed, $skipped skipped"
    if ($other -gt 0) { $line += ", $other neither (inconclusive, timed out or not run)" }
    $summary.Add("$line, of $total (dotnet test exit code $exitCode).")
}
# Only when the run failed: a clean run carries a Blame warning too.
if ($exitCode -ne 0) {
    $summary.AddRange([string[]] @('', 'Run messages:', ''))
    if ($runMessages.Count -eq 0) { $summary.Add('- None in the results file.') }
    $runMessages | ForEach-Object { $summary.Add("- $_") }
}
if ($notPassed -gt 0) {
    $names = @($trx.SelectNodes('//*[local-name()="UnitTestResult"][not(@outcome="Passed")]') |
        ForEach-Object { "$($_.GetAttribute('outcome')): $($_.GetAttribute('testName'))" } | Sort-Object)
    $summary.AddRange([string[]] @('', "Not passing on $Rid ($($names.Count)):", ''))
    $names | ForEach-Object { $summary.Add("- ``$_``") }
}
$summary | ForEach-Object { Write-Host $_ }
if ($env:GITHUB_STEP_SUMMARY) { $summary | Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Encoding utf8 }

if ($total -lt 1) {
    $why = if ($runMessages.Count -gt 0) { " First run message: $($runMessages[0])" } else { '' }
    throw "The $name tests produced no results on $Rid (dotnet test exit code $exitCode).$why"
}
if ($notPassed -gt 0) {
    $what = "$notPassed of $total $name tests do not pass on $Rid. They are listed in this job's summary and in its test results."
    if (-not $ReportOnly) {
        Write-Host "::error title=Row tests on ${Rid}::$what"
        throw "$name on ${Rid}: tests must all pass, with none skipped or inconclusive; $notPassed of $total do not."
    }
    Write-Host "::warning title=Row tests on $Rid (report-only)::$what"
}
elseif ($exitCode -ne 0) {
    throw "Every $name test that reported a result passed ($total) on $Rid, but dotnet test ended with exit code $exitCode; a hang or crash ends the run early. See the run messages in this job's summary and the Sequence file in the test results."
}

# dotnet test's exit code has been judged above. Left as it is, the step would end with it.
$global:LASTEXITCODE = 0
[pscustomobject] @{ Project = $name; Rid = $Rid; Passed = $passed; Total = $total; ResultsFile = $resultsFile }
