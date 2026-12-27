# Shows the Board trial's example library in a real window on a macOS CI
# runner, writes what macOS accessibility is told about that window as a text
# tree, and judges the Board's part of it (#478) and the keys of the
# application menu (MacAccessibilityTree.ps1 says what is judged and why). No
# screen reader runs: the tree is what VoiceOver would read from.
#
# Files in -Out: accessibility-tree.txt (the tree), accessibility.md (the
# facts and the checks, also added to the step summary) and the trial's
# terminal lines (accessibility-stdout.txt, accessibility-stderr.txt).
#
# The script ends with exit code 1 when its work did not happen (no program, no
# window, no tree) or when a check failed, and 0 when every check passed. The
# macOS job is report-only: its step carries continue-on-error, so an exit code
# of 1 marks the step and never fails the job.
[CmdletBinding()]
param(
    # The published trial's program file: <folder>/PaperRoute.Desktop
    [Parameter(Mandatory)] [string] $Program,
    # A folder for the files. It is created.
    [Parameter(Mandatory)] [string] $Out
)

$ErrorActionPreference = 'Continue'
. (Join-Path $PSScriptRoot 'MacWindowEvidence.ps1')
. (Join-Path $PSScriptRoot 'MacAccessibilityTree.ps1')

# How long to wait for the window, how long one read of the tree may take,
# and the wait before a second read when the first found no card yet. With
# the last look for the window and the close (each one tool, at most
# $EvidenceToolTimeout), they fit inside the workflow step's limit, which
# Test-MacAccessibilityTree.ps1 checks. A read of the whole window took 29 s
# on a 2015 Intel Mac (261 elements). On GitHub's Intel runner one took 79 s
# (367 elements), and in the next run two reads were stopped at 90 s each, so
# a read gets three times the longest one seen.
$WindowWait = 90
$SettleWait = 5
$TreeReadLimit = 240
$SecondReadWait = 10
$CloseWait = 30

New-Item -ItemType Directory -Force -Path $Out | Out-Null
$Out = (Resolve-Path -LiteralPath $Out).Path
$facts = [ordered]@{}
$failures = [System.Collections.Generic.List[string]]::new()
$checks = @()
$scripts = Join-Path ([IO.Path]::GetTempPath()) "board-accessibility-$([Guid]::NewGuid().ToString('N'))"
$trial = $null

function Note([string] $Key, $Value) {
    $facts[$Key] = $Value
    Write-Host "${Key}: $Value"
}

try {
    New-Item -ItemType Directory -Force -Path $scripts | Out-Null
    $treeScript = Join-Path $scripts 'accessibility-tree.js'
    $listScript = Join-Path $scripts 'windows.applescript'
    $closeScript = Join-Path $scripts 'close-window.applescript'
    $AccessibilityTreeScript | Set-Content -LiteralPath $treeScript -Encoding utf8NoBOM
    $SystemEventsScript | Set-Content -LiteralPath $listScript -Encoding utf8NoBOM
    $CloseWindowScript | Set-Content -LiteralPath $closeScript -Encoding utf8NoBOM

    $system = Invoke-EvidenceTool 'sw_vers' @()
    Note 'system' $(if ($system.ExitCode -eq 0) { ($system.Lines | ForEach-Object { $_.Trim() }) -join '; ' } else { "sw_vers exit code $($system.ExitCode): $($system.Errors)" })
    Note 'PowerShell' "$($PSVersionTable.PSVersion)"
    $productName = Get-ProductName (Join-Path $PSScriptRoot '../..')
    Note 'product name (ProductInfo.vb)' $productName

    if (-not (Test-Path -LiteralPath $Program)) { throw "the program was not found at $Program" }
    & chmod +x $Program 2>$null
    Note 'program' (Split-Path -Leaf $Program)

    # The example library, as the window step opens it (a plain start opens
    # the person's own library, an empty profile on a runner).
    $trial = Start-Process -FilePath $Program -ArgumentList '--example' -PassThru `
        -RedirectStandardOutput (Join-Path $Out 'accessibility-stdout.txt') `
        -RedirectStandardError (Join-Path $Out 'accessibility-stderr.txt')
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $window = $null
    $listed = $null
    while ($watch.Elapsed.TotalSeconds -lt $WindowWait -and -not $trial.HasExited -and $null -eq $window) {
        $listed = Invoke-EvidenceTool 'osascript' (Get-SystemEventsArguments $listScript $trial.Id)
        if ($listed.ExitCode -eq 0) {
            $window = @(ConvertFrom-SystemEventsLines $listed.Lines | Where-Object { $_.Kind -eq 'window' -and $_.ProcessId -eq "$($trial.Id)" -and $_.Name -match '^PaperRoute Tracker( - |$)' }) | Select-Object -First 1
        }
        if ($null -eq $window) { Start-Sleep -Milliseconds 500 }
    }
    if ($null -eq $window) {
        $why = if ($trial.HasExited) { "the trial ended with exit code $($trial.ExitCode)" }
        elseif ($listed -and $listed.ExitCode -ne 0) { "System Events did not answer (osascript exit code $($listed.ExitCode): $($listed.Errors))" }
        else { "no window after $WindowWait s" }
        throw "the example window did not open: $why"
    }
    Note 'example window' "'$($window.Name)', $(Format-EvidenceNumber $window.Width) x $(Format-EvidenceNumber $window.Height), after $([Math]::Round($watch.Elapsed.TotalSeconds, 1)) s"
    Start-Sleep -Seconds $SettleWait      # the library loads and the first frames are drawn

    # The tree; read again once if no card was shown yet.
    $tree = $null
    foreach ($attempt in 1, 2) {
        $read = Invoke-EvidenceTool 'osascript' (Get-AccessibilityTreeArguments $treeScript $trial.Id) -TimeoutSeconds $TreeReadLimit
        if ($read.ExitCode -ne 0) {
            Note "tree read $attempt" "failed: osascript (JavaScript) exit code $($read.ExitCode): $($read.Errors)"
            continue
        }
        $tree = ConvertFrom-AccessibilityTreeLines $read.Lines
        Note "tree read $attempt" "$($tree.Elements.Count) elements$(if ($null -ne $tree.Seconds) { " in $($tree.Seconds) s" })$(if ($tree.Errors.Count -gt 0) { "; could not read: $($tree.Errors -join '; ')" })"
        if (@($tree.Elements | Where-Object { $_.Id -match '^Card\..+\.Title$' }).Count -gt 0 -or $attempt -eq 2) { break }
        Start-Sleep -Seconds $SecondReadWait
    }
    if ($null -eq $tree -or $tree.Elements.Count -eq 0) { throw 'the accessibility tree could not be read' }

    $treeFile = Join-Path $Out 'accessibility-tree.txt'
    Format-AccessibilityTree $tree | Set-Content -LiteralPath $treeFile -Encoding utf8NoBOM
    Note 'tree file' "accessibility-tree.txt, $((Get-Item -LiteralPath $treeFile).Length) bytes, $($tree.Elements.Count) elements"

    $checks = @(Test-BoardAccessibility $tree $productName)
    $checks += @(Test-ApplicationMenuKeys $tree)
    foreach ($check in $checks) {
        Write-Host ('{0}  {1}: {2}' -f $(if ($check.Passed) { 'PASS' } else { 'FAIL' }), $check.Check, $check.Detail)
        if (-not $check.Passed) { $failures.Add("check failed: $($check.Check)") }
    }

    $closed = Invoke-EvidenceTool 'osascript' @($closeScript, "$($trial.Id)")
    $how = if ($closed.ExitCode -eq 0 -and "$($closed.Lines | Select-Object -First 1)" -match '^[1-9]') { 'its close button' } else { $null }
    if ($how -and $trial.WaitForExit($CloseWait * 1000)) { Note 'example window closed' "yes, by $how, exit code $($trial.ExitCode)" }
    else { Note 'example window closed' "no$(if ($how) { ": still running $CloseWait s after $how" } else { ": the close button could not be clicked (osascript exit code $($closed.ExitCode): $($closed.Errors))" }), stopped" }
}
catch {
    Note 'stopped early' $_.Exception.Message
    $failures.Add("stopped early: $($_.Exception.Message)")
}
finally {
    if ($null -ne $trial -and -not $trial.HasExited) { try { $trial.Kill($true) } catch { } }
    Remove-Item -LiteralPath $scripts -Recurse -Force -ErrorAction SilentlyContinue
}

$summary = [System.Collections.Generic.List[string]]::new()
$summary.Add('### What macOS accessibility is told about the Board (#478)')
$summary.Add('')
$summary.Add('| | |')
$summary.Add('|---|---|')
foreach ($key in $facts.Keys) { $summary.Add("| $key | $(("$($facts[$key])") -replace '\|', '/') |") }
$summary.Add('')
if ($checks.Count -gt 0) {
    $summary.Add('| Check | Result | Found |')
    $summary.Add('|---|---|---|')
    foreach ($check in $checks) { $summary.Add("| $($check.Check) | $(if ($check.Passed) { 'passed' } else { 'FAILED' }) | $(("$($check.Detail)") -replace '\|', '/') |") }
    $summary.Add('')
}
if ($failures.Count -gt 0) {
    $summary.Add('Did not work:')
    $summary.Add('')
    foreach ($failure in $failures) { $summary.Add("- $failure") }
    $summary.Add('')
}
$summary | Set-Content -LiteralPath (Join-Path $Out 'accessibility.md') -Encoding utf8
if ($env:GITHUB_STEP_SUMMARY) { $summary | Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Encoding utf8 }
Write-Host "Files: $(@(Get-ChildItem -LiteralPath $Out -Filter 'accessibility*' | ForEach-Object Name) -join ', ')"

if ($failures.Count -gt 0) {
    # A warning, not an error: the macOS job is report-only.
    Write-Host "::warning title=Board accessibility on macOS::$($failures -join '; ')"
    exit 1
}
Write-Host "All $($checks.Count) checks passed."
exit 0
