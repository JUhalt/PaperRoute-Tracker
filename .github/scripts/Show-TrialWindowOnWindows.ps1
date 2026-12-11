#requires -Version 7.2
<#
.SYNOPSIS
Opens the installed Windows row's real window, then runs its platform check
(build 22 / PK3, release design 2.4, step 9).
.DESCRIPTION
The Windows counterpart of Show-TrialWindowOnLinux.ps1 and
Show-TrialWindowOnMac.ps1, for the program Setup installed
(%LOCALAPPDATA%\<package id>\current\PaperRouteTracker.exe). A hosted Windows
runner has a desktop, so no virtual display is started.

  1. --example --window-check <Out>\window-check-windows.json: the example's
     window (the program refuses --window-check without --example), which
     writes its title and where it was started from at its first render,
     stays open 3 s and closes itself; exit code 0 and the record are
     required.
  2. --platform-check <Out>\platform-check-windows.json: the file dialog, the
     launcher on https://example.org, a second copy. The script answers the
     file dialog with Cancel (a dialog window of the program, class #32770,
     is sent IDCANCEL), as a person who chooses nothing; the program must end
     by itself within -PlatformCheckLimit seconds and write its record with
     no error. On a CI runner (GITHUB_ACTIONS set) the browser windows the
     launcher opened since the check began are closed afterwards.

Every outcome goes into <Out>\window-windows.md; the exit code is 0 only when
both starts did what is required, else 1. Nothing here is a release gate: the
Windows row's packed start is report-only until it has run green three times.
#>
[CmdletBinding()]
param(
    # The installed program.
    [Parameter(Mandatory)] [string] $Program,
    # The folder the records and the notes go into.
    [Parameter(Mandatory)] [string] $Out,
    [int] $WindowLimit = 150,
    [int] $PlatformCheckLimit = 300
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if (-not $IsWindows) {
    Write-Host '::warning title=Board trial on Windows::Show-TrialWindowOnWindows.ps1 runs on Windows only.'
    exit 1
}
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$failures = [Collections.Generic.List[string]]::new()
$notes = [Collections.Generic.List[string]]::new()
function Note([string] $Key, $Value) {
    $notes.Add("- ${Key}: $Value")
    Write-Host "${Key}: $Value"
}

# A field of a record as ConvertFrom-Json read it, or $null when it is not
# there: under strict mode a missing property throws, and the program leaves
# some out (the platform check writes "error" only when it broke).
function Get-Field([object] $Object, [string] $Name) {
    if ($null -eq $Object) { return $null }
    $property = $Object.PSObject.Properties[$Name]
    if ($null -eq $property) { return $null }
    return $property.Value
}

# The top-level windows of a process, and two messages a script may post to
# one: WM_COMMAND IDCANCEL (a dialog's Cancel) and WM_CLOSE.
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public static class PaperRouteTrialWindows
{
    private delegate bool EnumProc(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc proc, IntPtr data);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder text, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int size);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    // Each visible top-level window of the process: handle, kind, title.
    public static List<string[]> Of(int processId)
    {
        var found = new List<string[]>();
        EnumWindows((window, data) =>
        {
            uint owner;
            GetWindowThreadProcessId(window, out owner);
            if (owner == (uint)processId && IsWindowVisible(window))
            {
                var kind = new StringBuilder(256);
                var title = new StringBuilder(512);
                GetClassName(window, kind, kind.Capacity);
                GetWindowText(window, title, title.Capacity);
                found.Add(new[] { window.ToInt64().ToString(), kind.ToString(), title.ToString() });
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static bool Cancel(long window) { return PostMessage(new IntPtr(window), 0x0111, new IntPtr(2), IntPtr.Zero); }
    public static bool Close(long window) { return PostMessage(new IntPtr(window), 0x0010, IntPtr.Zero, IntPtr.Zero); }
}
'@

# Starts the program with its output kept in two files of Out.
function Start-Trial([string] $Tag, [string[]] $Arguments) {
    $start = [Diagnostics.ProcessStartInfo]::new($Program)
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.WorkingDirectory = $Out
    $process = [Diagnostics.Process]::Start($start)
    return [pscustomobject] @{ Tag = $Tag; Process = $process; Stdout = $process.StandardOutput.ReadToEndAsync(); Stderr = $process.StandardError.ReadToEndAsync() }
}

# Waits for the copy to end; one still running at the limit is asked to
# close its windows, then stopped. Keeps its output; gives back its exit code
# or $null.
function Wait-Trial($Trial, [int] $Seconds) {
    $ended = $Trial.Process.WaitForExit($Seconds * 1000)
    if (-not $ended) {
        foreach ($window in [PaperRouteTrialWindows]::Of($Trial.Process.Id)) { [void] [PaperRouteTrialWindows]::Close([long] $window[0]) }
        $ended = $Trial.Process.WaitForExit(40000)
        if (-not $ended) { try { $Trial.Process.Kill($true) } catch { }; [void] $Trial.Process.WaitForExit(10000) }
        $failures.Add("the $($Trial.Tag) start did not end by itself within $Seconds s")
        $ended = $false
    }
    foreach ($pair in @(@($Trial.Stdout, 'stdout'), @($Trial.Stderr, 'stderr'))) {
        $text = if ($pair[0].Wait(30000)) { $pair[0].Result } else { '(the output did not end within 30 s of the program)' }
        Set-Content -LiteralPath (Join-Path $Out "$($Trial.Tag)-$($pair[1]).txt") -Value $text -Encoding utf8NoBOM
    }
    if ($ended) { return $Trial.Process.ExitCode }
    return $null
}

# ---------------------------------------------------------------- the window
$windowFile = Join-Path $Out 'window-check-windows.json'
Remove-Item -LiteralPath $windowFile -Force -ErrorAction SilentlyContinue
$trial = Start-Trial 'window' @('--example', '--window-check', $windowFile)
$exit = Wait-Trial $trial $WindowLimit
Note 'window exit code' $(if ($null -eq $exit) { 'none (stopped)' } else { $exit })
if (Test-Path -LiteralPath $windowFile -PathType Leaf) {
    $record = Get-Content -LiteralPath $windowFile -Raw | ConvertFrom-Json
    foreach ($name in 'title', 'firstRender', 'manuscripts', 'error') { Note "window $name" $(if ($null -eq (Get-Field $record $name)) { 'null' } else { Get-Field $record $name }) }
    Note 'window started from (its file name)' (Split-Path -Leaf ([string] (Get-Field $record 'startedFrom')))
    if ((Get-Field $record 'firstRender') -ne $true -or (Get-Field $record 'error')) { $failures.Add("the window check says firstRender $(Get-Field $record 'firstRender'), error '$(Get-Field $record 'error')'") }
} else {
    $failures.Add('the window check wrote no record')
}
if ($exit -ne 0) { $failures.Add("the window check ended with exit code $exit") }

# -------------------------------------------------------- the platform check
$platformFile = Join-Path $Out 'platform-check-windows.json'
Remove-Item -LiteralPath $platformFile -Force -ErrorAction SilentlyContinue
$began = Get-Date
$trial = Start-Trial 'platform' @('--platform-check', $platformFile)
$cancelled = [Collections.Generic.HashSet[long]]::new()
$watch = [Diagnostics.Stopwatch]::StartNew()
while (-not $trial.Process.HasExited -and $watch.Elapsed.TotalSeconds -lt $PlatformCheckLimit) {
    foreach ($window in [PaperRouteTrialWindows]::Of($trial.Process.Id)) {
        $handle = [long] $window[0]
        if ($window[1] -ceq '#32770' -and -not $cancelled.Contains($handle)) {
            [void] $cancelled.Add($handle)
            $posted = [PaperRouteTrialWindows]::Cancel($handle)
            Note 'file dialog' "seen after $([Math]::Round($watch.Elapsed.TotalSeconds, 1)) s ('$($window[2])'); Cancel $(if ($posted) { 'sent' } else { 'could not be sent' })"
        }
    }
    Start-Sleep -Milliseconds 500
}
$exit = Wait-Trial $trial ([Math]::Max(1, $PlatformCheckLimit - [int] $watch.Elapsed.TotalSeconds))
Note 'platform check exit code' $(if ($null -eq $exit) { 'none (stopped)' } else { $exit })
if ($cancelled.Count -eq 0) { Note 'file dialog' 'no dialog window of the program was seen' }
if (Test-Path -LiteralPath $platformFile -PathType Leaf) {
    $platform = Get-Content -LiteralPath $platformFile -Raw | ConvertFrom-Json
    foreach ($step in 'fileDialog', 'launcher', 'restart') {
        $result = Get-Field $platform $step
        Note "platform check $step" $(if ($null -eq $result) { 'not tried' } else { "tried $(Get-Field $result 'tried'), ok $(Get-Field $result 'ok'): $(Get-Field $result 'detail')" })
    }
    foreach ($name in 'operatingSystem', 'runtimeIdentifier', 'renderScaling') { Note "platform check $name" (Get-Field $platform $name) }
    if (Get-Field $platform 'error') { $failures.Add("the platform check broke: $(Get-Field $platform 'error')") }
} else {
    $failures.Add('the platform check wrote no record')
}
if ($exit -ne 0) { $failures.Add("the platform check ended with exit code $exit") }

# The browser windows the launcher opened, on a CI runner only.
if ($env:GITHUB_ACTIONS) {
    $opened = @(Get-Process -Name 'msedge', 'OpenWith' -ErrorAction SilentlyContinue | Where-Object { try { $_.StartTime -ge $began } catch { $false } })
    $opened | ForEach-Object { try { $_.Kill($true) } catch { } }
    Note 'closed after the launcher' "$($opened.Count) browser processes started since the check began"
}

$summary = @('# The installed Windows row in a window', '') + $notes + @('') +
    $(if ($failures.Count -gt 0) { @('Failures:') + @($failures | ForEach-Object { "- $_" }) } else { @('Every start did what is required.') })
Set-Content -LiteralPath (Join-Path $Out 'window-windows.md') -Value $summary -Encoding utf8NoBOM
foreach ($failure in $failures) { Write-Host "::warning title=Board trial on Windows::$failure" }
exit $(if ($failures.Count -gt 0) { 1 } else { 0 })
