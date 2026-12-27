#requires -Version 7.2
<#
.SYNOPSIS
Test what can be tested away from a Mac of the window evidence that the macOS
CI jobs gather for the platform check's file dialog (#451).
.EXAMPLE
pwsh -NoProfile -File .\ManualCertification\Test-MacWindowEvidence.ps1
.NOTES
Builds nothing and opens no window. It dot-sources
.github/scripts/MacWindowEvidence.ps1 and checks the wait for the dialog and
what the CI script does at each look, the osascript arguments and the
load-bearing lines of both scripts, the reading and the wording of both
window lists, the time limit on each tool, and, away from macOS, the way
Save-MacWindowEvidence reports tools it cannot run. It also reads
Show-TrialWindowOnMac.ps1, build.yml and the program's dialog title as text:
the part that runs the platform check follows the decision line for line,
its waits fit inside the workflow step's and the job's time limits, and the
Windows Build job runs this script. Only a CI run on a Mac shows the
osascript scripts themselves at work. -ShowScript and -Workflow take other
files, to show that the text checks fail on a bad copy.
#>
[CmdletBinding()]
param(
    [string] $ShowScript,
    [string] $Workflow
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not $ShowScript) { $ShowScript = Join-Path $repoRoot '.github/scripts/Show-TrialWindowOnMac.ps1' }
if (-not $Workflow) { $Workflow = Join-Path $repoRoot '.github/workflows/build.yml' }
. (Join-Path $repoRoot '.github/scripts/MacWindowEvidence.ps1')
$results = [Collections.Generic.List[object]]::new()
Write-Host "PowerShell $($PSVersionTable.PSVersion) on $([Runtime.InteropServices.RuntimeInformation]::OSDescription); the CI script: $ShowScript; the workflow: $Workflow"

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

# --- the wait for the dialog
Test-Case 'wait: within the usual time, then the one longer wait, then giving up' {
    $expected = [ordered]@{ '0' = 'waiting'; '89.9' = 'waiting'; '90' = 'waiting longer'; '299.9' = 'waiting longer'; '300' = 'gave up'; '500' = 'gave up' }
    $wrong = foreach ($key in $expected.Keys) {
        $got = Get-DialogWaitStep -Elapsed ([double]::Parse($key, [Globalization.CultureInfo]::InvariantCulture)) -Seen $false -Usual 90 -Longest 300
        if ($got -ne $expected[$key]) { "at $key s: $got, not $($expected[$key])" }
    }
    $wrong -join '; '
}
Test-Case 'wait: a dialog listed is seen at any time, also in the longer wait and after it' {
    $wrong = foreach ($at in 1, 89, 95, 299, 400) {
        $got = Get-DialogWaitStep -Elapsed $at -Seen $true -Usual 90 -Longest 300
        if ($got -ne 'seen') { "at $at s: $got" }
    }
    $wrong -join '; '
}
Test-Case 'wait: a longest wait not longer than the usual one is refused' {
    try { Get-DialogWaitStep -Elapsed 1 -Seen $false -Usual 90 -Longest 90 | Out-Null; 'no error' }
    catch { if ($_.Exception.Message -notlike '*must be longer than the usual one*') { "another error: $($_.Exception.Message)" } }
}

# --- what the CI script does at each look (Get-DialogWaitAction)
function Format-Action($Action) {
    $notes = @($Action.Notes | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join ' | '
    "answer $($Action.Answer); longer $($Action.Longer); dialog picture $($Action.DialogPicture); whole screen $($Action.WholeScreen); name '$($Action.EvidenceName)'; note '$($Action.EvidenceNote)'; notes: $notes"
}
Test-Case 'action: within the usual time nothing is written and nothing is answered' {
    $got = Format-Action (Get-DialogWaitAction -Step 'waiting' -Longer $false -Elapsed 12.34 -Longest 300)
    $want = "answer False; longer False; dialog picture False; whole screen False; name ''; note ''; notes: "
    if ($got -cne $want) { "got: $got" }
}
Test-Case 'action: the first look past the usual time starts the longer wait and says so, once' {
    $first = Format-Action (Get-DialogWaitAction -Step 'waiting longer' -Longer $false -Elapsed 90.27 -Longest 300)
    $next = Format-Action (Get-DialogWaitAction -Step 'waiting longer' -Longer $true -Elapsed 120 -Longest 300)
    $wrong = @()
    if ($first -cne "answer False; longer True; dialog picture False; whole screen False; name ''; note ''; notes: file dialog in the usual time=not listed after 90.3 s; waiting up to 300 s in all") { $wrong += "first: $first" }
    if ($next -cne "answer False; longer True; dialog picture False; whole screen False; name ''; note ''; notes: ") { $wrong += "next: $next" }
    $wrong -join '; '
}
Test-Case 'action: a dialog seen in the usual time is answered, with its picture and its evidence' {
    $got = Format-Action (Get-DialogWaitAction -Step 'seen' -Longer $false -Elapsed 4.04 -Longest 300 -Dialog 'a sheet')
    $want = "answer True; longer False; dialog picture True; whole screen False; name 'platform-check-dialog'; note 'windows when the dialog was seen'; notes: file dialog seen=yes (a sheet) | file dialog listed after=4 s since the start"
    if ($got -cne $want) { "got: $got" }
}
Test-Case 'action: a dialog seen in the longer wait says so' {
    $got = Format-Action (Get-DialogWaitAction -Step 'seen' -Longer $true -Elapsed 151.25 -Longest 300 -Dialog 'a window, subrole AXDialog')
    $want = "answer True; longer True; dialog picture True; whole screen False; name 'platform-check-dialog'; note 'windows when the dialog was seen'; notes: file dialog seen=yes (a window, subrole AXDialog) | file dialog listed after=151.2 s since the start, in the longer wait"
    if ($got -cne $want) { "got: $got" }
}
Test-Case 'action: when the longer wait runs out, the dialog is answered anyway, with the whole screen and its own evidence name' {
    # It says how long it looked, never that the dialog never opens.
    $got = Format-Action (Get-DialogWaitAction -Step 'gave up' -Longer $true -Elapsed 600.46 -Longest 600)
    $want = "answer True; longer True; dialog picture False; whole screen True; name 'platform-check-gave-up'; note 'windows when the wait gave up'; notes: file dialog seen=no window or sheet within 600.5 s; Escape sent anyway | file dialog listed after=not within 600.5 s: the longer wait ran out (a later dialog is not ruled out)"
    if ($got -cne $want) { "got: $got" }
}

# --- the osascript arguments
Test-Case 'arguments: the window server gets JavaScript, the script, the process id and every service name' {
    $got = @(Get-WindowServerArguments '/tmp/w.js' 4242)
    $want = @('-l', 'JavaScript', '/tmp/w.js', '4242', 'openAndSavePanelService', 'Open and Save Panel', 'QuickLookUIService')
    if (($got -join '|') -cne ($want -join '|')) { "got: $($got -join ' | ')" }
}
Test-Case 'arguments: System Events gets the script, the process id and every service name' {
    $got = @(Get-SystemEventsArguments '/tmp/w.applescript' 4242)
    $want = @('/tmp/w.applescript', '4242', 'openAndSavePanelService', 'Open and Save Panel', 'QuickLookUIService')
    if (($got -join '|') -cne ($want -join '|')) { "got: $($got -join ' | ')" }
}
Test-Case 'services: names are matched inside an owner name, ignoring case; others are not' {
    $wrong = @()
    foreach ($name in 'com.apple.appkit.xpc.openAndSavePanelService', 'Open and Save Panel Service (PaperRoute.Desktop)', 'quicklookuiservice') { if (-not (Test-PanelServiceName $name)) { $wrong += "not matched: $name" } }
    foreach ($name in 'PaperRoute.Desktop', 'Finder', 'Dock', '') { if (Test-PanelServiceName $name) { $wrong += "matched: $name" } }
    $wrong -join '; '
}

# --- the window server's list
$serverLines = @(
    "display`t1`t0`t0`t1920`t1080`t1",
    "display`t2`t0`t1080`t1280`t800`t2",
    "window`tPaperRoute.Desktop`t4242`t17`tPaperRoute Board Trial - example`t0`t1`t1`t100`t80`t1200`t800",
    "window`tPaperRoute.Desktop`t4242`t18`tPaperRoute Board Trial platform check: choose any file, or cancel`t0`t0`t1`t-4000`t-4000`t800`t500",
    "window`tOpen and Save Panel Service`t555`t31`t`t8`t1`t1`t300`t-600`t700`t450",
    "window`tPaperRoute.Desktop`t4242`t19",
    "something else"
)
$records = @(ConvertFrom-WindowServerLines $serverLines 4242)
$displays = @($records | Where-Object Kind -eq 'display')
Test-Case 'window server: displays, windows and unread lines are told apart, and nothing is dropped' {
    $kinds = @($records | ForEach-Object Kind) -join ','
    if ($kinds -ne 'display,display,server window,server window,server window,unread,unread') { "kinds: $kinds" }
}
Test-Case 'window server: each window is the trial''s or an open-panel service''s, with its owner, layer and bounds' {
    $windows = @($records | Where-Object Kind -eq 'server window')
    $wrong = @()
    if (@($windows | ForEach-Object Who) -join ',' -ne 'the trial,the trial,an open-panel service') { $wrong += "who: $(@($windows | ForEach-Object Who) -join ',')" }
    $service = $windows[2]
    if ($service.Owner -ne 'Open and Save Panel Service' -or $service.OwnerId -ne 555 -or $service.Layer -ne '8' -or $service.X -ne 300 -or $service.Y -ne -600 -or $service.Width -ne 700 -or $service.Height -ne 450 -or -not $service.OnScreen) { $wrong += "service window read as: $($service | ConvertTo-Json -Compress)" }
    if ($windows[1].OnScreen) { $wrong += 'the second trial window is read as on screen' }
    $wrong -join '; '
}
Test-Case 'window server: the lines name the dialog''s title, a window off every display, and an untitled window' {
    $text = @($records | ForEach-Object { Format-EvidenceRecord $_ $displays })
    $wrong = @()
    if ($text[2] -ne "the trial: PaperRoute.Desktop (process 4242), window 17, 'PaperRoute Board Trial - example', layer 0, on screen yes, alpha 1, bounds 100,80 1200 x 800") { $wrong += "main window: $($text[2])" }
    if ($text[3] -notlike "*on screen no*bounds -4000,-4000 800 x 500 <- the file dialog's title, off every display") { $wrong += "dialog: $($text[3])" }
    if ($text[4] -notlike "an open-panel service: Open and Save Panel Service (process 555), window 31, no title given, layer 8,*bounds 300,-600 700 x 450") { $wrong += "service: $($text[4])" }
    if ($text[4] -like '*off every display*') { $wrong += 'a window on the display above the main one is called off every display' }
    if ($text[0] -ne 'display 1: 1920 x 1080 points at 0,0 (origin at the bottom left), scale 1') { $wrong += "display: $($text[0])" }
    if ($text[6] -ne 'not read: something else') { $wrong += "unread: $($text[6])" }
    $wrong -join '; '
}
Test-Case 'displays: a window meets a display, also one above or beside the main one, and no display is no verdict' {
    $wrong = @()
    $main = [pscustomobject]@{ X = 0; Y = 0; Width = 1920; Height = 1080 }
    $above = [pscustomobject]@{ X = 0; Y = 1080; Width = 1280; Height = 800 }   # AppKit: above the main display
    $right = [pscustomobject]@{ X = 1920; Y = 0; Width = 1024; Height = 768 }
    $cases = @(
        @{ W = @{ X = 10; Y = 10; Width = 50; Height = 50 }; D = @($main); Want = $true },
        @{ W = @{ X = 1920; Y = 10; Width = 50; Height = 50 }; D = @($main); Want = $false },
        @{ W = @{ X = 10; Y = -500; Width = 50; Height = 50 }; D = @($main, $above); Want = $true },
        @{ W = @{ X = 10; Y = -500; Width = 50; Height = 50 }; D = @($main); Want = $false },
        @{ W = @{ X = 2000; Y = 400; Width = 50; Height = 50 }; D = @($main, $right); Want = $true },
        @{ W = @{ X = 2000; Y = 100; Width = 50; Height = 50 }; D = @($main, $right); Want = $false },
        @{ W = @{ X = 10; Y = 10; Width = 50; Height = 50 }; D = @(); Want = $null }
    )
    foreach ($case in $cases) {
        $got = Test-OnSomeDisplay ([pscustomobject] $case.W) $case.D
        if ($got -ne $case.Want) { $wrong += "window $($case.W | ConvertTo-Json -Compress) on $($case.D.Count) displays: $got" }
    }
    $wrong -join '; '
}

# --- System Events' list
Test-Case 'System Events: a process, its window and the sheet on it are read and worded' {
    $lines = @(
        "process`tPaperRoute.Desktop`t4242`ttrue`ttrue",
        "window`tPaperRoute.Desktop`t4242`tPaperRoute Board Trial - example`tAXWindow`tAXStandardWindow`t100`t80`t1200`t800",
        "sheet`tPaperRoute.Desktop`t4242`t`tAXSheet`t`t300`t110`t800`t500"
    )
    $read = @(ConvertFrom-SystemEventsLines $lines)
    $text = @($read | ForEach-Object { Format-EvidenceRecord $_ @() })
    $want = @(
        "process 'PaperRoute.Desktop' (4242): frontmost true, visible true",
        "  window of 'PaperRoute.Desktop': 'PaperRoute Board Trial - example', role AXWindow, subrole AXStandardWindow, at 100,80, size 1200 x 800",
        "    sheet of 'PaperRoute.Desktop': '', role AXSheet, subrole none, at 300,110, size 800 x 500"
    )
    if (($text -join "`n") -cne ($want -join "`n")) { "got:`n$($text -join "`n")" }
}

# --- the osascript scripts, as text: only a Mac runs them, and each of these
# pieces is what lets the evidence show a dialog where the check does not look
function Test-ScriptLines([string] $Script, [string[]] $Lines) {
    $have = @($Script -split '\r?\n' | ForEach-Object { $_.Trim() })
    @(foreach ($line in $Lines) { if ($have -cnotcontains $line) { "no line: $line" } }) -join '; '
}
Test-Case 'window server script: every window, on screen or not, of the trial on any layer, and of every service' {
    $wrong = @()
    $missing = Test-ScriptLines $WindowServerScript @(
        'var names = argv.slice(1).map(function (n) { return n.toLowerCase(); });',
        'var screens = $.NSScreen.screens;',
        'var list = ObjC.deepUnwrap(ObjC.castRefToObject($.CGWindowListCopyWindowInfo(0, 0))) || [];',
        'if (w.kCGWindowOwnerPID !== pid && !service) continue;'
    )
    if ($missing) { $wrong += $missing }
    # The one filter above is the only one: no window is left out for its
    # layer, its place, its alpha or being off screen.
    if (@([regex]::Matches($WindowServerScript, '\bcontinue\b')).Count -ne 1) { $wrong += 'a second filter (continue) in the window loop' }
    if ($WindowServerScript -match 'kCGWindow(Layer|IsOnscreen|Alpha|Bounds)\s*(===?|!==?|<|>)') { $wrong += 'a window is judged by its layer, on screen, alpha or bounds' }
    $wrong -join '; '
}
Test-Case 'System Events script: the trial''s process and each service''s, every window and every sheet on it' {
    Test-ScriptLines $SystemEventsScript @(
        'tell application "System Events" to set procs to (every process whose unix id is thePid)',
        'repeat with i from 2 to (count of argv)',
        'set theName to (item i of argv) as text',
        'tell application "System Events" to set procs to procs & (every process whose name contains theName)',
        'tell application "System Events" to set wins to every window of theProcess',
        'tell application "System Events" to set theSheets to every sheet of theWindow',
        'set end of out to my describeElement("sheet", theProcess, contents of s)'
    )
}
Test-Case 'picture files: one for each display, and the main one when no display is known' {
    $wrong = @()
    $root = [IO.Path]::Combine('out', 'dir')
    foreach ($case in @(@(0, 'gave-up.png'), @(1, 'gave-up.png'), @(3, 'gave-up.png|gave-up-display2.png|gave-up-display3.png'))) {
        $got = @(Get-EvidencePictureFiles -Out $root -Name 'gave-up' -DisplayCount $case[0])
        $want = @($case[1] -split '\|' | ForEach-Object { Join-Path $root $_ })
        if (($got -join '|') -cne ($want -join '|')) { $wrong += "$($case[0]) displays: $($got -join ', ')" }
    }
    # Save-MacWindowEvidence gives screencapture a file for each display the
    # window server named.
    $missing = Test-ScriptLines (Get-Content -LiteralPath (Join-Path $repoRoot '.github/scripts/MacWindowEvidence.ps1') -Raw) @(
        '$files = @(Get-EvidencePictureFiles -Out $Out -Name $Name -DisplayCount $displays.Count)',
        "`$shot = Invoke-EvidenceTool 'screencapture' (@('-x') + `$files)"
    )
    if ($missing) { $wrong += $missing }
    $wrong -join '; '
}

# --- running a tool: its output, its exit code, and a time limit
# The tool here is this PowerShell itself, as a child process.
$self = (Get-Process -Id $PID).Path
Test-Case 'tool: its lines, its exit code and its error stream are given back' {
    $got = Invoke-EvidenceTool $self @('-NoProfile', '-NonInteractive', '-Command', "'first line'; 'second line'; [Console]::Error.WriteLine('went  wrong'); exit 3") -TimeoutSeconds 300
    $wrong = @()
    if (($got.Lines -join '|') -cne 'first line|second line') { $wrong += "lines: $($got.Lines -join '|')" }
    if ($got.ExitCode -ne 3) { $wrong += "exit code $($got.ExitCode)" }
    if ($got.Errors -cne 'went wrong') { $wrong += "errors: $($got.Errors)" }
    $wrong -join '; '
}
Test-Case 'tool: one that runs past its limit is stopped and said to be, and its process is gone' {
    # The child would wait a minute; the limit of 2 s stops it. The result
    # is judged, never the time it took.
    $marker = "evidence-tool-limit-$([Guid]::NewGuid().ToString('N'))"
    $got = Invoke-EvidenceTool $self @('-NoProfile', '-NonInteractive', '-Command', "Start-Sleep -Seconds 60 # $marker") -TimeoutSeconds 2
    $wrong = @()
    if ($got.ExitCode -ne -2) { $wrong += "exit code $($got.ExitCode)" }
    if ($got.Errors -cne 'ran out of its 2 s and was stopped') { $wrong += "errors: $($got.Errors)" }
    if ($IsWindows) {
        $left = @(Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -like "*$marker*" })
        if ($left.Count -gt 0) { $wrong += 'the child still runs' }
    }
    else {
        $left = @(Get-Process | Where-Object { $_.CommandLine -like "*$marker*" })
        if ($left.Count -gt 0) { $wrong += 'the child still runs' }
    }
    $wrong -join '; '
}
Test-Case 'tool: one that cannot be started is said to be, with exit code -1' {
    $got = Invoke-EvidenceTool "no-such-tool-$([Guid]::NewGuid().ToString('N'))" @('x')
    if ($got.ExitCode -ne -1 -or -not $got.Errors -or $got.Lines.Count -ne 0) { "got: $($got | ConvertTo-Json -Compress)" }
}

# --- the fallback: tools that cannot run are reported, never skipped in silence
Test-Case 'fallback: away from macOS the evidence says, in its file and in Missing, that no tool could run' {
    if ($IsMacOS) { return 'this case is for a machine without osascript; on a Mac the CI run shows the real tools' }
    $out = Join-Path $repoRoot "artifacts/mac-window-evidence-tests/$([Guid]::NewGuid().ToString('N'))"
    try {
        $evidence = Save-MacWindowEvidence -ProcessId 4242 -Out $out -Name 'gave-up' -Picture 6>$null
        $file = Join-Path $out 'gave-up-windows.txt'
        $wrong = @()
        if (-not (Test-Path -LiteralPath $file)) { return 'no evidence file was written' }
        $text = Get-Content -LiteralPath $file -Raw
        foreach ($want in "the window server's list", 'the picture of the whole screen', "System Events' list") { if ($evidence.Missing -notlike "*$want*") { $wrong += "Missing does not name $want ($($evidence.Missing))" } }
        if (@([regex]::Matches($text, 'could not be asked: osascript[^\r\n]*exit code -1: ')).Count -ne 2) { $wrong += "the file does not give both lists' cause: $text" }
        if ($text -notmatch 'Picture of the whole screen: not taken \(screencapture exit code -1: ') { $wrong += 'the file does not give the picture''s cause' }
        if ($evidence.Summary -ne 'all in gave-up-windows.txt') { $wrong += "summary: $($evidence.Summary)" }
        if (Test-Path -LiteralPath (Join-Path $out 'gave-up.png')) { $wrong += 'a picture file exists' }
        $wrong -join '; '
    }
    finally { Remove-Item -LiteralPath $out -Recurse -Force -ErrorAction SilentlyContinue }
}

# --- the program's title for its file dialog, which the evidence marks
Test-Case 'dialog title: the program''s file dialog title starts with the prefix the evidence marks' {
    $source = Join-Path $repoRoot 'PaperRoute.Desktop/Platform/AvaloniaPlatformActions.cs'
    $titles = @([regex]::Matches((Get-Content -LiteralPath $source -Raw), '(?m)^\s*Title = "([^"]*)",?\s*$') | ForEach-Object { $_.Groups[1].Value })
    if ($titles.Count -ne 1) { return "AvaloniaPlatformActions.cs gives $($titles.Count) titles, not one" }
    if (-not $titles[0].StartsWith($DialogTitlePrefix, [StringComparison]::Ordinal)) { "the title '$($titles[0])' does not start with '$DialogTitlePrefix'" }
}

# --- the CI script and the workflow, as text
$show = Get-Content -LiteralPath $ShowScript -Raw
function Get-Number([string] $Name) {
    $match = [regex]::Match($show, "(?m)^\s*\`$$Name = (\d+)\s*$")
    if (-not $match.Success) { throw "Show-TrialWindowOnMac.ps1 sets no `$$Name" }
    [int] $match.Groups[1].Value
}
Test-Case 'CI script: the platform check part follows Get-DialogWaitAction, line for line and in order' {
    # Each line must stand, exactly (ignoring its indent), after the one before
    # it, inside the platform check part. The decision itself is tested above.
    $part = @([regex]::Match($show, "(?s)'PlatformCheck' \{.*").Value -split '\r?\n' | ForEach-Object { $_.Trim() })
    $want = @(
        ". (Join-Path `$PSScriptRoot 'MacWindowEvidence.ps1')",
        'while ($watch.Elapsed.TotalSeconds -lt $PlatformCheckLimit -and -not $trial.HasExited) {',
        'if (-not $answered) {',
        '$elapsed = $watch.Elapsed.TotalSeconds',
        '$wait = Get-DialogWaitStep -Elapsed $elapsed -Seen ($dialog.Count -gt 0) -Usual $DialogUsualWait -Longest $DialogLongestWait',
        '$action = Get-DialogWaitAction -Step $wait -Longer $longer -Elapsed $elapsed -Longest $DialogLongestWait -Dialog $listed',
        '$longer = $action.Longer',
        'foreach ($note in $action.Notes) { Note $note.Key $note.Value }',
        'if ($action.Answer) {',
        "if (`$action.DialogPicture) { Note 'picture of the file dialog' `$(if (Save-Screen 'platform-check-dialog.png') { 'platform-check-dialog.png' } else { 'not taken' }) }",
        '$evidence = Save-MacWindowEvidence -ProcessId $trial.Id -Out $Out -Name $action.EvidenceName -Picture:$action.WholeScreen',
        'Note $action.EvidenceNote $evidence.Summary',
        'if ($evidence.Missing) { $failures.Add("the window evidence (#451) is missing: $($evidence.Missing)") }',
        "`$sent = @(Invoke-Tool 'osascript' @(`$KeyScript, `"`$(`$trial.Id)`", 'escape'))",
        '$answered = $true'
    )
    $from = 0
    foreach ($line in $want) {
        $found = -1
        for ($i = $from; $i -lt $part.Count; $i++) { if ($part[$i] -ceq $line) { $found = $i; break } }
        if ($found -lt 0) { return "not found (in this order): $line" }
        $from = $found + 1
    }
}
Test-Case 'CI script: the waits fit inside the workflow step''s time limit' {
    $usual = Get-Number 'DialogUsualWait'
    $longest = Get-Number 'DialogLongestWait'
    $limit = Get-Number 'PlatformCheckLimit'
    $yaml = Get-Content -LiteralPath $Workflow -Raw
    $step = [regex]::Match($yaml, "(?ms)^      - name: Run the platform check\r?\n(.*?)(?=^      - name: |\z)").Groups[1].Value
    if ($step -notmatch 'Show-TrialWindowOnMac\.ps1 -Part PlatformCheck') { return 'build.yml has no step "Run the platform check" that runs Show-TrialWindowOnMac.ps1 -Part PlatformCheck' }
    $minutes = [regex]::Match($step, '(?m)^\s+timeout-minutes: (\d+)\s*$')
    if (-not $minutes.Success) { return 'the step "Run the platform check" has no timeout-minutes' }
    $stepSeconds = 60 * [int] $minutes.Groups[1].Value
    $wrong = @()
    if ($longest -lt 2 * $usual) { $wrong += "the longer wait ($longest s) is not at least twice the usual one ($usual s)" }
    # A wait of 600 s showed that the panel does not come late on the Intel
    # runner (#451, run 46174446883); a wait that long again only costs time.
    if ($longest -ge 600) { $wrong += "the longer wait ($longest s) is back to the 600 s that already showed the panel does not come late" }
    # After the give-up: the evidence (three tools at their limit), the pause,
    # Escape, and the check's link and restart.
    $afterGiveUp = 3 * $EvidenceToolTimeout + 30
    if ($limit -lt $longest + $afterGiveUp) { $wrong += "the loop's $limit s leave less than $afterGiveUp s after the longer wait ($longest s) for the evidence and the check's last steps" }
    # After the loop: the picture, the close and its 40 s, and the JSON, a
    # minute; and a minute for the last look for the dialog.
    if ($limit + 120 -gt $stepSeconds) { $wrong += "the loop's $limit s and two minutes for the last look and the close do not fit in the step's $stepSeconds s" }
    # The macOS job's limit is above its steps' limits added up, so a step
    # that runs out of time still leaves the summary and the upload to run.
    $job = [regex]::Match($yaml, "(?ms)^  trial-macos:\r?\n(.*?)(?=^  [a-z][a-z-]*:\r?\n|\z)").Groups[1].Value
    $jobLimit = [regex]::Match($job, '(?m)^    timeout-minutes: (\d+)\s*$')
    if (-not $jobLimit.Success) { $wrong += 'the job trial-macos has no timeout-minutes' }
    else {
        $steps = @([regex]::Matches($job, '(?m)^        timeout-minutes: (\d+)\s*$') | ForEach-Object { [int] $_.Groups[1].Value })
        $sum = ($steps | Measure-Object -Sum).Sum
        if ($steps.Count -lt 10 -or $sum -ge [int] $jobLimit.Groups[1].Value) { $wrong += "the job trial-macos's $($jobLimit.Groups[1].Value) minutes are not more than its $($steps.Count) steps' limits added up ($sum)" }
        $stated = [regex]::Match($job, "the steps' limits added up \((\d+) minutes\)")
        if (-not $stated.Success -or [int] $stated.Groups[1].Value -ne $sum) { $wrong += "the job's comment does not give the steps' limits added up ($sum minutes)" }
    }
    $wrong -join '; '
}

# --- MC2 (#451): the file dialog left out on the hosted Intel runner only
Test-Case 'skipped dialog: the Intel row skips the dialog and says why (IntelRowSkipsTheDialogAndSaysWhy)' {
    $wrong = @()
    $record = '{ "tried": false, "ok": null, "detail": "Left out on this runner: its file panel never draws (#451).", "milliseconds": 0 }' | ConvertFrom-Json
    $said = Get-SkippedDialogProblem -FileDialog $record
    if ($said) { $wrong += "the program's own record of a left-out dialog is refused: $said" }
    # The program writes the same words (PlatformCheck.SkippedDialogDetail).
    $source = Get-Content -LiteralPath (Join-Path $repoRoot 'PaperRoute.ViewModels/Platform/PlatformCheck.cs') -Raw
    $constant = [regex]::Match($source, '(?m)^\s*public const string SkippedDialogDetail = "([^"]*)";\s*$')
    if (-not $constant.Success) { $wrong += 'PlatformCheck.cs has no SkippedDialogDetail' }
    elseif ($constant.Groups[1].Value -cne $SkippedDialogDetail) { $wrong += "PlatformCheck.cs says '$($constant.Groups[1].Value)', the script looks for '$SkippedDialogDetail'" }
    # The script passes the option only with its switch, and judges the record then.
    $part = [regex]::Match($show, "(?s)'PlatformCheck' \{.*").Value
    foreach ($line in "if (`$SkipFileDialog) { `$checkArguments += '--skip-file-dialog' }", '$answered = [bool] $SkipFileDialog',
        '$skipProblem = Get-SkippedDialogProblem -FileDialog $platform.fileDialog', 'if ($skipProblem) { $failures.Add($skipProblem) }') {
        if (-not $part.Contains($line, [StringComparison]::Ordinal)) { $wrong += "the platform check part lacks: $line" }
    }
    $wrong -join '; '
}
Test-Case 'skipped dialog: a dialog that was tried, judged, missing or said otherwise is reported' {
    $cases = [ordered]@{
        'tried and cancelled' = '{ "tried": true, "ok": true, "detail": "The file dialog opened and came back with nothing chosen (cancelled)." }'
        'not tried but judged' = '{ "tried": false, "ok": false, "detail": "Left out on this runner: its file panel never draws (#451)." }'
        'another detail' = '{ "tried": false, "ok": null, "detail": "Avalonia reports no file dialog on this system." }'
        'no tried field' = '{ "ok": null, "detail": "Left out on this runner: its file panel never draws (#451)." }'
    }
    $wrong = foreach ($name in $cases.Keys) {
        if (-not (Get-SkippedDialogProblem -FileDialog ($cases[$name] | ConvertFrom-Json))) { "$name is not reported" }
    }
    if (-not (Get-SkippedDialogProblem -FileDialog $null)) { $wrong += 'a missing record is not reported' }
    $wrong -join '; '
}
Test-Case 'without the switch a missing panel still fails (WithoutTheSwitchAMissingPanelFails)' {
    # Without -SkipFileDialog the dialog is waited for, answered and judged
    # as before: a panel that never comes leaves the check running, and the
    # part fails on its limit. The order is held by the line-for-line case.
    $part = [regex]::Match($show, "(?s)'PlatformCheck' \{.*").Value
    $wrong = @()
    foreach ($line in 'if (-not $trial.HasExited) {', '$failures.Add("the platform check did not end by itself within $PlatformCheckLimit s")') {
        if (-not $part.Contains($line, [StringComparison]::Ordinal)) { $wrong += "the platform check part lacks: $line" }
    }
    if ($show -notmatch '(?m)^if \(\$SkipFileDialog -and \$Part -cne ''PlatformCheck''\) \{') { $wrong += 'the script takes -SkipFileDialog with another part' }
    $wrong -join '; '
}
Test-Case 'workflow: only the Intel row skips the dialog, in its trial step and its packed start' {
    $yaml = Get-Content -LiteralPath $Workflow -Raw
    $job = [regex]::Match($yaml, "(?ms)^  trial-macos:\r?\n(.*?)(?=^  [a-z][a-z-]*:\r?\n|\z)").Groups[1].Value
    $wrong = @()
    $rows = @([regex]::Matches($job, '(?ms)^          - machine: (?<machine>[^\r\n]+)\r?\n(?<body>(?:^            [^\r\n]*\r?\n)+)'))
    if ($rows.Count -ne 2) { $wrong += "trial-macos's matrix has $($rows.Count) rows, not two" }
    foreach ($row in $rows) {
        $value = [regex]::Match($row.Groups['body'].Value, '(?m)^            skipFileDialog: (\w+)\s*$')
        $want = if ($row.Groups['body'].Value -match '(?m)^            runner: macos-26-intel\s*$') { 'true' } else { 'false' }
        if (-not $value.Success -or $value.Groups[1].Value -cne $want) { $wrong += "the $($row.Groups['machine'].Value.Trim()) row's skipFileDialog is not $want" }
    }
    # Every start of a platform check in the job: the trial's, the packed
    # row's, and the update rehearsal's two packs, which start the packed
    # program too.
    $calls = [ordered]@{ 'Run the platform check' = 1; 'Pack the Mac row and start it in a window' = 1; 'Update N-1 to N in place from a local feed' = 2 }
    foreach ($stepName in $calls.Keys) {
        $step = [regex]::Match($job, "(?ms)^      - name: $([regex]::Escape($stepName))\r?\n(.*?)(?=^      - name: |\z)").Groups[1].Value
        $passed = [regex]::Matches($step, '-SkipFileDialog:\$\$\{\{ matrix\.skipFileDialog \}\}').Count
        if ($passed -ne $calls[$stepName]) { $wrong += "the step '$stepName' passes -SkipFileDialog from the matrix $passed times, not $($calls[$stepName])" }
    }
    $wrong -join '; '
}

Test-Case 'workflow: the Windows Build job runs these tests' {
    $yaml = Get-Content -LiteralPath $Workflow -Raw
    $job = [regex]::Match($yaml, "(?ms)^  build:\r?\n(.*?)(?=^  [a-z][a-z-]*:\r?\n|\z)").Groups[1].Value
    if ($job -notmatch '(?m)^    name: Windows Build\s*$') { return 'build.yml has no job build named Windows Build' }
    $step = [regex]::Match($job, "(?ms)^      - name: Test the macOS window evidence helpers \(#451\)\r?\n(.*?)(?=^      - name: |\z)").Groups[1].Value
    if ($step -notmatch '(?m)^        shell: pwsh\s*$' -or $step -notmatch '(?m)^        run: \./ManualCertification/Test-MacWindowEvidence\.ps1\s*$') { return 'the Windows Build job has no step "Test the macOS window evidence helpers (#451)" that runs this script with pwsh' }
    if ($step -match 'continue-on-error') { 'the step may fail without failing the job' }
}

$failed = @($results | Where-Object { -not $_.Passed }).Count
Write-Host "$($results.Count - $failed) of $($results.Count) passed."
if ($failed -gt 0) { exit 1 }
