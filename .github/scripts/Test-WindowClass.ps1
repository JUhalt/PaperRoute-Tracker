#requires -Version 7.2
<#
.SYNOPSIS
Judge the X11 class of the packed AppImage's window: it must be the package id.
.DESCRIPTION
The desktop entry vpk writes into an AppImage says StartupWMClass=<package id>
(release design 2.7, build 22 / PK1c). GNOME does not read the entry inside an
AppImage; an installed copy of it, in an applications folder such as
~/.local/share/applications (as the install guide will give), ties the window
to that entry by StartupWMClass, and only when the window's WM_CLASS equals the
value exactly, case included. The app sets
its class to the package id inside an AppImage (X11WindowClass), and
Show-TrialWindowOnLinux.ps1 keeps xprop's WM_CLASS line of the window it found
in window-class.txt, as xprop prints it:

    WM_CLASS(STRING) = "<instance>", "<class>"

This script reads that file, prints the line, both strings and the id it
expected, and ends with exit code 1, with a message that names the cause, when
the file is missing, holds no such line, or its class (the second string) is
not the id. The instance (the process name, PaperRouteTracker) is printed,
not judged.
.PARAMETER ClassFile
The window script's window-class.txt.
.PARAMETER Expected
The package id the AppImage was packed with.
.EXAMPLE
pwsh -NoProfile -File .github/scripts/Test-WindowClass.ps1 -ClassFile artifacts/packed-linux-x64/window/window-class.txt -Expected JUhalt.PaperRouteTracker.Rehearsal
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $ClassFile,
    [Parameter(Mandatory)] [ValidateNotNullOrEmpty()] [string] $Expected
)
$ErrorActionPreference = 'Stop'

function Stop-WithCause([string] $Cause) {
    Write-Host "::error title=Packed window class::$Cause"
    exit 1
}

Write-Host "Class file: $ClassFile"
Write-Host "Expected class (the package id): $Expected"
if (-not (Test-Path -LiteralPath $ClassFile -PathType Leaf)) {
    Stop-WithCause "No class file at $ClassFile. Show-TrialWindowOnLinux.ps1 writes it only when it found the packed window and xprop read its WM_CLASS; see the window folder's summary.md and tools-stderr.txt."
}

$lines = @(Get-Content -LiteralPath $ClassFile | Where-Object { $_.Trim() })
Write-Host "Read: $($lines -join ' / ')"
$pattern = '^WM_CLASS\(STRING\) = "(?<instance>(?:[^"\\]|\\.)*)", "(?<class>(?:[^"\\]|\\.)*)"$'
if ($lines.Count -ne 1 -or $lines[0] -cnotmatch $pattern) {
    Stop-WithCause "The class file holds no single xprop line 'WM_CLASS(STRING) = ""<instance>"", ""<class>""', so the window's class is unknown: '$($lines -join ' / ')'."
}

$instance = $Matches['instance']
$class = $Matches['class']
Write-Host "Instance (the process name; not judged): $instance"
Write-Host "Class: $class"
if ($class -cne $Expected) {
    Stop-WithCause "The packed window's class is '$class', not the package id '$Expected', so a desktop cannot tie the window to the entry whose StartupWMClass is '$Expected'."
}
Write-Host "The packed window's class is the package id, $Expected."
exit 0
