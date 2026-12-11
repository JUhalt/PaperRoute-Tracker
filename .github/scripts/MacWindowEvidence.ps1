# What a macOS CI runner shows of the platform check's file dialog (#451).
# Show-TrialWindowOnMac.ps1 dot-sources this file; it defines functions only
# and does nothing when it is read. ManualCertification/Test-MacWindowEvidence.ps1
# tests what can be tested away from a Mac.
#
# On the hosted Intel runner no dialog window or sheet of the trial was listed
# within 90 s, while the same step works on the Apple silicon runner and on a
# real Intel Mac. Three explanations are left, and the evidence tells them
# apart:
#   - it opens late: the longer wait (Get-DialogWaitStep) lists it after the
#     usual time, and the time it appeared is printed;
#   - it opens where the check does not look: the longer wait runs out, but the
#     picture of the whole screen shows a panel, or the window server lists a
#     window that System Events did not give as a window or a sheet of the
#     trial (another layer, off every display, not on screen, or owned by an
#     open-panel service);
#   - it does not open: the longer wait runs out, the picture shows only the
#     Board, and no list holds a window beside the trial's main window. A
#     longer wait of 600 s (run 46174446883) listed no dialog either, so the
#     panel does not come late on that runner; the longer wait is now 180 s,
#     and a dialog later than that is not ruled out.
# One combination reads differently: when the wait gives up and the check
# then ends by itself with fileDialog cancelled, the dialog came when the
# Escape script made the trial frontmost, and the key cancelled it. Then the
# dialog waits for the program to be activated, which a runner with nobody at
# its screen never does by itself.
# Save-MacWindowEvidence also runs when the dialog is seen, so that every run
# records where a dialog that works lives, to compare with.
#
# The windows are asked for twice. The window server (JavaScript for
# Automation and CoreGraphics, every window, also those off screen) gives each
# window's owner, layer, bounds and whether it is on screen; a title only where
# the caller may record the screen. System Events (AppleScript, with the
# Accessibility permission GitHub's runner images grant) gives the windows and
# sheets as a person's tools see them, which is how the check looks today.
# Each list holds the windows of the trial's process and of the system services
# that show open panels on behalf of a program ($PanelServiceNames).

# The system services that show an open panel on behalf of a program, matched
# (ignoring case) in a process's or a window owner's name:
# - com.apple.appkit.xpc.openAndSavePanelService, shown as "Open and Save Panel
#   Service": AppKit's service that draws NSOpenPanel and NSSavePanel out of
#   the program's process, for a sandboxed program, and hands back only what
#   was chosen. If AppKit used it here, the dialog is not the trial's window.
# - QuickLookUIService: draws the previews inside an open panel, in a window
#   of its own.
$PanelServiceNames = @('openAndSavePanelService', 'Open and Save Panel', 'QuickLookUIService')

# The title the trial gives its file dialog (AvaloniaPlatformActions); the
# window server gives it only where the caller may record the screen.
$DialogTitlePrefix = 'PaperRoute Board Trial platform check'

# Where the wait for the dialog stands, from the seconds since the trial
# started and whether a dialog is listed: 'seen', 'waiting' (within the usual
# time), 'waiting longer' (past it: the one longer wait, which a run where the
# dialog comes in time never reaches) or 'gave up' (past the longest time).
function Get-DialogWaitStep {
    param(
        [Parameter(Mandatory)] [double] $Elapsed,
        [Parameter(Mandatory)] [bool] $Seen,
        [Parameter(Mandatory)] [int] $Usual,
        [Parameter(Mandatory)] [int] $Longest
    )
    if ($Usual -le 0 -or $Longest -le $Usual) { throw "The longest wait ($Longest s) must be longer than the usual one ($Usual s), and both above 0." }
    if ($Seen) { return 'seen' }
    if ($Elapsed -ge $Longest) { return 'gave up' }
    if ($Elapsed -ge $Usual) { return 'waiting longer' }
    return 'waiting'
}

# What the platform check part of Show-TrialWindowOnMac.ps1 does at one look
# for the dialog, from where the wait stands (Get-DialogWaitStep), whether the
# longer wait had begun before, the seconds since the trial started and what
# was listed (-Dialog, when seen). The CI script only follows it:
#   Notes          the facts to write now, in order (Key, Value);
#   Longer         whether the longer wait has begun, for the next look;
#   Answer         whether to answer the dialog now (gather the evidence, then
#                  press Escape): when it is seen, and when the wait gives up;
#   DialogPicture  whether to take platform-check-dialog.png (seen only);
#   WholeScreen    whether the evidence takes a picture of every display
#                  (gave up only);
#   EvidenceName   the evidence files' name; EvidenceNote the fact's key.
function Get-DialogWaitAction {
    param(
        [Parameter(Mandatory)] [ValidateSet('seen', 'waiting', 'waiting longer', 'gave up')] [string] $Step,
        [Parameter(Mandatory)] [bool] $Longer,
        [Parameter(Mandatory)] [double] $Elapsed,
        [Parameter(Mandatory)] [int] $Longest,
        [string] $Dialog
    )
    $at = [Math]::Round($Elapsed, 1)
    $notes = [System.Collections.Generic.List[object]]::new()
    $startsLonger = $Step -eq 'waiting longer' -and -not $Longer
    if ($startsLonger) { $notes.Add([pscustomobject]@{ Key = 'file dialog in the usual time'; Value = "not listed after $at s; waiting up to $Longest s in all" }) }
    $seen = $Step -eq 'seen'
    $gaveUp = $Step -eq 'gave up'
    if ($seen) {
        $notes.Add([pscustomobject]@{ Key = 'file dialog seen'; Value = "yes ($Dialog)" })
        $notes.Add([pscustomobject]@{ Key = 'file dialog listed after'; Value = "$at s since the start$(if ($Longer) { ', in the longer wait' })" })
    }
    elseif ($gaveUp) {
        $notes.Add([pscustomobject]@{ Key = 'file dialog seen'; Value = "no window or sheet within $at s; Escape sent anyway" })
        $notes.Add([pscustomobject]@{ Key = 'file dialog listed after'; Value = "not within $at s: the longer wait ran out (a later dialog is not ruled out)" })
    }
    [pscustomobject]@{
        Notes         = @($notes)
        Longer        = $Longer -or $startsLonger
        Answer        = $seen -or $gaveUp
        DialogPicture = $seen
        WholeScreen   = $gaveUp
        EvidenceName  = if ($seen) { 'platform-check-dialog' } elseif ($gaveUp) { 'platform-check-gave-up' } else { '' }
        EvidenceNote  = if ($seen) { 'windows when the dialog was seen' } elseif ($gaveUp) { 'windows when the wait gave up' } else { '' }
    }
}

# The dialog's detail the program writes with --skip-file-dialog (macOS
# design MC2): PlatformCheck.SkippedDialogDetail in
# PaperRoute.ViewModels/Platform/PlatformCheck.cs holds the same words.
$SkippedDialogDetail = 'Left out on this runner: its file panel never draws (#451).'

# What is wrong with the platform check's fileDialog record when the program
# was started with --skip-file-dialog (Show-TrialWindowOnMac.ps1
# -SkipFileDialog, on the hosted Intel runner only), or $null when nothing is:
# the dialog must be recorded as not tried, ok null, with the #451 detail. A
# dialog that was tried means the program never got the option, so the check
# waited for a panel that runner never draws.
function Get-SkippedDialogProblem($FileDialog) {
    if ($null -eq $FileDialog) { return 'the platform check wrote no fileDialog record, so whether it left the dialog out (#451) is not known' }
    $read = { param($Name) $property = $FileDialog.PSObject.Properties[$Name]; if ($property) { $property.Value } }
    $tried = & $read 'tried'
    $ok = & $read 'ok'
    $detail = [string] (& $read 'detail')
    if ($tried -isnot [bool] -or $tried -or $null -ne $ok -or $detail -cne $SkippedDialogDetail) {
        return "the platform check did not leave its file dialog out as --skip-file-dialog asks (#451): tried $tried, ok $(if ($null -eq $ok) { 'null' } else { $ok }), detail '$detail'"
    }
    return $null
}

# osascript's arguments for each list: the script, the trial's process id,
# then the service names.
function Get-WindowServerArguments([string] $ScriptPath, [int] $ProcessId) {
    @('-l', 'JavaScript', $ScriptPath, "$ProcessId") + $PanelServiceNames
}

function Get-SystemEventsArguments([string] $ScriptPath, [int] $ProcessId) {
    @($ScriptPath, "$ProcessId") + $PanelServiceNames
}

function Test-PanelServiceName([string] $Name) {
    if (-not $Name) { return $false }
    foreach ($service in $PanelServiceNames) {
        if ($Name.IndexOf($service, [StringComparison]::OrdinalIgnoreCase) -ge 0) { return $true }
    }
    return $false
}

function ConvertTo-EvidenceNumber([string] $Text) {
    $value = 0.0
    if ([double]::TryParse($Text, [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref] $value)) { return $value }
    return $null
}

# The window server's lines (tab-separated) as records: displays and windows.
# A line that cannot be read is kept as 'unread', never dropped.
function ConvertFrom-WindowServerLines([string[]] $Lines, [int] $ProcessId) {
    foreach ($line in @($Lines | Where-Object { $_ })) {
        $cells = "$line" -split "`t"
        if ($cells[0] -eq 'display' -and $cells.Count -ge 7) {
            [pscustomobject]@{
                Kind = 'display'; Number = $cells[1]
                X = ConvertTo-EvidenceNumber $cells[2]; Y = ConvertTo-EvidenceNumber $cells[3]
                Width = ConvertTo-EvidenceNumber $cells[4]; Height = ConvertTo-EvidenceNumber $cells[5]
                Scale = $cells[6]
            }
        }
        elseif ($cells[0] -eq 'window' -and $cells.Count -ge 12) {
            $owner = $cells[1]
            $ownerId = ConvertTo-EvidenceNumber $cells[2]
            [pscustomobject]@{
                Kind = 'server window'; Owner = $owner; OwnerId = $ownerId; Number = $cells[3]; Title = $cells[4]
                Layer = $cells[5]; OnScreen = ($cells[6] -eq '1'); Alpha = $cells[7]
                X = ConvertTo-EvidenceNumber $cells[8]; Y = ConvertTo-EvidenceNumber $cells[9]
                Width = ConvertTo-EvidenceNumber $cells[10]; Height = ConvertTo-EvidenceNumber $cells[11]
                Who = if ($ownerId -eq $ProcessId) { 'the trial' } elseif (Test-PanelServiceName $owner) { 'an open-panel service' } else { 'another program' }
            }
        }
        else { [pscustomobject]@{ Kind = 'unread'; Text = "$line" } }
    }
}

# System Events' lines (tab-separated) as records: processes, windows, sheets.
function ConvertFrom-SystemEventsLines([string[]] $Lines) {
    foreach ($line in @($Lines | Where-Object { $_ })) {
        $cells = "$line" -split "`t"
        if ($cells[0] -eq 'process' -and $cells.Count -ge 5) {
            [pscustomobject]@{ Kind = 'process'; Process = $cells[1]; ProcessId = $cells[2]; Frontmost = $cells[3]; Visible = $cells[4] }
        }
        elseif ($cells[0] -in 'window', 'sheet' -and $cells.Count -ge 10) {
            [pscustomobject]@{
                Kind = $cells[0]; Process = $cells[1]; ProcessId = $cells[2]; Name = $cells[3]; Role = $cells[4]; Subrole = $cells[5]
                X = ConvertTo-EvidenceNumber $cells[6]; Y = ConvertTo-EvidenceNumber $cells[7]
                Width = ConvertTo-EvidenceNumber $cells[8]; Height = ConvertTo-EvidenceNumber $cells[9]
            }
        }
        else { [pscustomobject]@{ Kind = 'unread'; Text = "$line" } }
    }
}

# Whether a window's bounds (the window server's: origin at the top left of
# the main display) meet a display. The displays come as AppKit gives them
# (origin at the bottom left of the main display, which is the first), so each
# is turned over first. $null when no display is known.
function Test-OnSomeDisplay($Window, [object[]] $Displays) {
    $displays = @($Displays | Where-Object { $null -ne $_.Width -and $null -ne $_.Height })
    if ($displays.Count -eq 0 -or $null -eq $Window.X -or $null -eq $Window.Width) { return $null }
    $mainHeight = $displays[0].Height
    foreach ($display in $displays) {
        $top = $mainHeight - ($display.Y + $display.Height)
        if ($Window.X -lt $display.X + $display.Width -and $Window.X + $Window.Width -gt $display.X -and
            $Window.Y -lt $top + $display.Height -and $Window.Y + $Window.Height -gt $top) { return $true }
    }
    return $false
}

function Format-EvidenceNumber($Value) { if ($null -eq $Value) { '?' } else { [string]::Format([Globalization.CultureInfo]::InvariantCulture, '{0:0.#}', $Value) } }

# One line of the evidence for a record.
function Format-EvidenceRecord($Record, [object[]] $Displays) {
    switch ($Record.Kind) {
        'display' { "display $($Record.Number): $(Format-EvidenceNumber $Record.Width) x $(Format-EvidenceNumber $Record.Height) points at $(Format-EvidenceNumber $Record.X),$(Format-EvidenceNumber $Record.Y) (origin at the bottom left), scale $($Record.Scale)" }
        'server window' {
            $title = if ($Record.Title) { "'$($Record.Title)'" } else { 'no title given' }
            $marks = [System.Collections.Generic.List[string]]::new()
            if ($Record.Title -and $Record.Title.StartsWith($DialogTitlePrefix, [StringComparison]::Ordinal)) { $marks.Add("the file dialog's title") }
            $met = Test-OnSomeDisplay $Record $Displays
            if ($false -eq $met) { $marks.Add('off every display') }
            $mark = if ($marks.Count -gt 0) { " <- $($marks -join ', ')" } else { '' }
            "$($Record.Who): $($Record.Owner) (process $(Format-EvidenceNumber $Record.OwnerId)), window $($Record.Number), $title, layer $($Record.Layer), on screen $(if ($Record.OnScreen) { 'yes' } else { 'no' }), alpha $($Record.Alpha), bounds $(Format-EvidenceNumber $Record.X),$(Format-EvidenceNumber $Record.Y) $(Format-EvidenceNumber $Record.Width) x $(Format-EvidenceNumber $Record.Height)$mark"
        }
        'process' { "process '$($Record.Process)' ($($Record.ProcessId)): frontmost $($Record.Frontmost), visible $($Record.Visible)" }
        { $_ -in 'window', 'sheet' } {
            $indent = if ($Record.Kind -eq 'sheet') { '    ' } else { '  ' }
            "$indent$($Record.Kind) of '$($Record.Process)': '$($Record.Name)', role $($Record.Role), subrole $(if ($Record.Subrole) { $Record.Subrole } else { 'none' }), at $(Format-EvidenceNumber $Record.X),$(Format-EvidenceNumber $Record.Y), size $(Format-EvidenceNumber $Record.Width) x $(Format-EvidenceNumber $Record.Height)"
        }
        default { "not read: $($Record.Text)" }
    }
}

# How long one evidence tool may run. A System Events command that hangs
# would otherwise wait for AppleScript's own 120 s for each event, and could
# use up the workflow step's time before its last files are written; the
# check of the waits in Test-MacWindowEvidence.ps1 counts three tools at this.
$EvidenceToolTimeout = 30

# Runs a tool; never throws. Gives its output lines, its exit code (-1 when it
# could not be started, -2 when it ran out of time and was stopped) and what
# it wrote to its error stream.
function Invoke-EvidenceTool([string] $Name, [string[]] $Arguments, [int] $TimeoutSeconds = $EvidenceToolTimeout) {
    $process = $null
    try {
        $info = [Diagnostics.ProcessStartInfo]::new($Name)
        foreach ($argument in $Arguments) { $info.ArgumentList.Add($argument) }
        $info.UseShellExecute = $false
        $info.RedirectStandardOutput = $true
        $info.RedirectStandardError = $true
        $process = [Diagnostics.Process]::Start($info)
        $output = $process.StandardOutput.ReadToEndAsync()
        $errors = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            try { $process.Kill($true); $process.WaitForExit(10000) | Out-Null } catch { }
            return [pscustomobject]@{ Lines = @(); ExitCode = -2; Errors = "ran out of its $TimeoutSeconds s and was stopped" }
        }
        # The streams end with the process; the limit only bounds a child that keeps them open.
        [Threading.Tasks.Task]::WaitAll(@($output, $errors), 10000) | Out-Null
        [pscustomobject]@{
            Lines    = @(if ($output.IsCompleted) { $output.Result -split '\r?\n' | Where-Object { $_ } })
            ExitCode = $process.ExitCode
            Errors   = if ($errors.IsCompleted) { ($errors.Result -replace '\s+', ' ').Trim() } else { '' }
        }
    }
    catch { [pscustomobject]@{ Lines = @(); ExitCode = -1; Errors = ($_.Exception.Message -replace '\s+', ' ').Trim() } }
    finally { if ($process) { $process.Dispose() } }
}

# The window server's list: every display, then every window (on screen or
# not) of the trial's process or of an open-panel service.
$WindowServerScript = @'
ObjC.import('CoreGraphics');
ObjC.import('AppKit');
function clean(v) { return String(v === undefined || v === null ? '' : v).replace(/[\t\r\n]+/g, ' '); }
function run(argv) {
    var pid = parseInt(argv[0], 10);
    var names = argv.slice(1).map(function (n) { return n.toLowerCase(); });
    var out = [];
    var screens = $.NSScreen.screens;
    for (var s = 0; s < screens.count; s++) {
        var screen = screens.objectAtIndex(s);
        var f = screen.frame;
        out.push(['display', s + 1, f.origin.x, f.origin.y, f.size.width, f.size.height, screen.backingScaleFactor].map(clean).join('\t'));
    }
    var list = ObjC.deepUnwrap(ObjC.castRefToObject($.CGWindowListCopyWindowInfo(0, 0))) || [];
    for (var i = 0; i < list.length; i++) {
        var w = list[i];
        var owner = clean(w.kCGWindowOwnerName);
        var service = names.some(function (n) { return owner.toLowerCase().indexOf(n) >= 0; });
        if (w.kCGWindowOwnerPID !== pid && !service) continue;
        var b = w.kCGWindowBounds || {};
        out.push(['window', owner, w.kCGWindowOwnerPID, w.kCGWindowNumber, w.kCGWindowName, w.kCGWindowLayer,
            w.kCGWindowIsOnscreen ? 1 : 0, w.kCGWindowAlpha, b.X, b.Y, b.Width, b.Height].map(clean).join('\t'));
    }
    return out.join('\n');
}
'@

# System Events' list: each process (the trial's, and any whose name holds a
# service name), its windows, and the sheets on each window.
$SystemEventsScript = @'
on run argv
    set thePid to (item 1 of argv) as integer
    set out to {}
    tell application "System Events" to set procs to (every process whose unix id is thePid)
    repeat with i from 2 to (count of argv)
        set theName to (item i of argv) as text
        tell application "System Events" to set procs to procs & (every process whose name contains theName)
    end repeat
    repeat with p in procs
        set theProcess to contents of p
        set end of out to my describeProcess(theProcess)
        set wins to {}
        try
            tell application "System Events" to set wins to every window of theProcess
        end try
        repeat with w in wins
            set theWindow to contents of w
            set end of out to my describeElement("window", theProcess, theWindow)
            set theSheets to {}
            try
                tell application "System Events" to set theSheets to every sheet of theWindow
            end try
            repeat with s in theSheets
                set end of out to my describeElement("sheet", theProcess, contents of s)
            end repeat
        end repeat
    end repeat
    set AppleScript's text item delimiters to linefeed
    return out as text
end run

on describeProcess(theProcess)
    set theName to ""
    set theId to ""
    set isFront to ""
    set isVisible to ""
    tell application "System Events"
        try
            set theName to (name of theProcess) as text
        end try
        try
            set theId to (unix id of theProcess) as text
        end try
        try
            set isFront to (frontmost of theProcess) as text
        end try
        try
            set isVisible to (visible of theProcess) as text
        end try
    end tell
    return "process" & tab & theName & tab & theId & tab & isFront & tab & isVisible
end describeProcess

on describeElement(theKind, theProcess, theElement)
    set pName to ""
    set pId to ""
    set theName to ""
    set theRole to ""
    set theSubrole to ""
    set theX to ""
    set theY to ""
    set theW to ""
    set theH to ""
    tell application "System Events"
        try
            set pName to (name of theProcess) as text
        end try
        try
            set pId to (unix id of theProcess) as text
        end try
        try
            set theName to (name of theElement) as text
        end try
        try
            set theRole to (role of theElement) as text
        end try
        try
            set theSubrole to (subrole of theElement) as text
        end try
        try
            set thePosition to position of theElement
            set theX to (item 1 of thePosition) as text
            set theY to (item 2 of thePosition) as text
        end try
        try
            set theSize to size of theElement
            set theW to (item 1 of theSize) as text
            set theH to (item 2 of theSize) as text
        end try
    end tell
    return theKind & tab & pName & tab & pId & tab & theName & tab & theRole & tab & theSubrole & tab & theX & tab & theY & tab & theW & tab & theH
end describeElement
'@

# The picture files for screencapture, one for each display it is given:
# <Name>.png, then <Name>-display2.png and so on. One file when no display is
# known, so that the main display is always taken.
function Get-EvidencePictureFiles([string] $Out, [string] $Name, [int] $DisplayCount) {
    $count = [Math]::Max(1, $DisplayCount)
    for ($i = 1; $i -le $count; $i++) { Join-Path $Out $(if ($i -eq 1) { "$Name.png" } else { "$Name-display$i.png" }) }
}

# Writes <Out>/<Name>-windows.txt with both lists (and, with -Picture, takes
# <Name>.png of the whole screen, one more file for each further display),
# prints the lines, and gives a one-line Summary and what is Missing (empty
# when everything was gathered). Never throws: a list that could not be had
# says why, in the file and in Missing.
function Save-MacWindowEvidence {
    param(
        [Parameter(Mandatory)] [int] $ProcessId,
        [Parameter(Mandatory)] [string] $Out,
        [Parameter(Mandatory)] [string] $Name,
        [switch] $Picture
    )
    $lines = [System.Collections.Generic.List[string]]::new()
    $missing = [System.Collections.Generic.List[string]]::new()
    $parts = [System.Collections.Generic.List[string]]::new()
    $folder = Join-Path ([IO.Path]::GetTempPath()) "mac-window-evidence-$([Guid]::NewGuid().ToString('N'))"
    try {
        New-Item -ItemType Directory -Force -Path $folder, $Out | Out-Null
        $serverFile = Join-Path $folder 'windows.js'
        $eventsFile = Join-Path $folder 'windows.applescript'
        $WindowServerScript | Set-Content -LiteralPath $serverFile -Encoding utf8NoBOM
        $SystemEventsScript | Set-Content -LiteralPath $eventsFile -Encoding utf8NoBOM
        $lines.Add("Windows of the trial (process $ProcessId) and of the open-panel services ($($PanelServiceNames -join ', ')), at $([DateTime]::UtcNow.ToString('o'))")

        # The window server first: it names the displays the picture needs.
        $lines.Add('')
        $lines.Add('The window server (every window, on screen or not; bounds with the origin at the top left of the main display):')
        $server = Invoke-EvidenceTool 'osascript' (Get-WindowServerArguments $serverFile $ProcessId)
        $displays = @()
        if ($server.ExitCode -eq 0) {
            $records = @(ConvertFrom-WindowServerLines $server.Lines $ProcessId)
            $displays = @($records | Where-Object Kind -eq 'display')
            foreach ($record in $records) { $lines.Add('  ' + (Format-EvidenceRecord $record $displays)) }
            $windows = @($records | Where-Object Kind -eq 'server window')
            $trialWindows = @($windows | Where-Object Who -eq 'the trial')
            $services = @($windows | Where-Object Who -eq 'an open-panel service')
            $parts.Add("the window server: $($trialWindows.Count) windows of the trial ($(@($trialWindows | Where-Object OnScreen).Count) on screen), $($services.Count) of an open-panel service ($(@($services | Where-Object OnScreen).Count) on screen)")
            if ($windows.Count -eq 0) { $lines.Add('  no window of the trial or of an open-panel service') }
        }
        else {
            $lines.Add("  could not be asked: osascript (JavaScript) exit code $($server.ExitCode): $($server.Errors)")
            $missing.Add("the window server's list")
        }

        if ($Picture) {
            $files = @(Get-EvidencePictureFiles -Out $Out -Name $Name -DisplayCount $displays.Count)
            $files | ForEach-Object { Remove-Item -LiteralPath $_ -ErrorAction SilentlyContinue }
            $shot = Invoke-EvidenceTool 'screencapture' (@('-x') + $files)
            $taken = @($files | Where-Object { (Test-Path -LiteralPath $_) -and (Get-Item -LiteralPath $_).Length -gt 0 } | ForEach-Object { Split-Path -Leaf $_ })
            $lines.Add('')
            if ($taken.Count -gt 0) {
                $lines.Add("Picture of the whole screen: $($taken -join ', ')")
                $parts.Add("picture: $($taken -join ', ')")
            }
            else {
                $lines.Add("Picture of the whole screen: not taken (screencapture exit code $($shot.ExitCode): $($shot.Errors))")
                $missing.Add('the picture of the whole screen')
            }
        }

        $lines.Add('')
        $lines.Add('System Events (the windows and sheets as the check looks for them; positions with the origin at the top left):')
        $events = Invoke-EvidenceTool 'osascript' (Get-SystemEventsArguments $eventsFile $ProcessId)
        if ($events.ExitCode -eq 0) {
            $records = @(ConvertFrom-SystemEventsLines $events.Lines)
            foreach ($record in $records) { $lines.Add('  ' + (Format-EvidenceRecord $record @())) }
            if ($records.Count -eq 0) { $lines.Add('  no process found: the trial has ended, or System Events does not see it') }
            $parts.Add("System Events: $(@($records | Where-Object Kind -eq 'process').Count) processes, $(@($records | Where-Object Kind -eq 'window').Count) windows, $(@($records | Where-Object Kind -eq 'sheet').Count) sheets")
        }
        else {
            $lines.Add("  could not be asked: osascript exit code $($events.ExitCode): $($events.Errors)")
            $missing.Add("System Events' list")
        }
    }
    catch {
        $lines.Add("Stopped early: $($_.Exception.Message)")
        $missing.Add("the rest (stopped early: $($_.Exception.Message))")
    }
    finally {
        Remove-Item -LiteralPath $folder -Recurse -Force -ErrorAction SilentlyContinue
    }

    $file = "$Name-windows.txt"
    try { $lines | Set-Content -LiteralPath (Join-Path $Out $file) -Encoding utf8NoBOM }
    catch { $missing.Add("the file $file ($($_.Exception.Message))") }
    $lines | ForEach-Object { Write-Host $_ }
    if ($missing.Count -gt 0) { Write-Host "::warning title=Window evidence on macOS::Missing: $($missing -join '; ')" }
    $parts.Add("all in $file")
    [pscustomobject]@{ Summary = ($parts -join '; '); Missing = ($missing -join '; ') }
}
