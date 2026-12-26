#requires -Version 7.2
<#
.SYNOPSIS
Fails unless this computer runs the given minimum system, such as Ubuntu 24.04 or macOS 15.
.DESCRIPTION
The minimum-systems workflow calls it before it builds anything, so that a runner label GitHub has
moved to a newer system cannot pass for the oldest one the documents name. The version is the
system's own: VERSION_ID in /etc/os-release on Linux, sw_vers on macOS. It must equal the minimum or
continue it after a dot, so 15.7.2 is macOS 15 and 24.04 is Ubuntu 24.04, and 26.04 or 150 is
neither. It prints the system, and adds it to the job's summary.
.PARAMETER Version
The version to judge in place of this computer's own; only the tests give it.
.EXAMPLE
./.github/scripts/Assert-MinimumSystem.ps1 -Minimum 24.04
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [ValidatePattern('^\d+(\.\d+)*$')] [string] $Minimum,
    [string] $Version
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$name = 'the given system'
if (-not $Version) {
    if ($IsLinux) {
        $release = [IO.File]::ReadAllText('/etc/os-release')
        $Version = [regex]::Match($release, '(?m)^VERSION_ID="?([^"\r\n]*)').Groups[1].Value
        $name = [regex]::Match($release, '(?m)^PRETTY_NAME="?([^"\r\n]*)').Groups[1].Value
    } elseif ($IsMacOS) {
        $Version = "$(& sw_vers -productVersion)".Trim()
        $name = "macOS $Version ($("$(& sw_vers -buildVersion)".Trim()))"
    } else { throw 'This script knows Linux and macOS only.' }
}
$machine = "$([Runtime.InteropServices.RuntimeInformation]::OSArchitecture), PowerShell $($PSVersionTable.PSVersion)"
if ($Version -cne $Minimum -and -not $Version.StartsWith("$Minimum.", [StringComparison]::Ordinal)) {
    throw "This runner is $name, version '$Version', not the minimum system $Minimum the documents state, so its tests would say nothing about that system."
}
$line = "The minimum system ${Minimum}: this is $name, version $Version, on $machine."
Write-Host $line
if ($env:GITHUB_STEP_SUMMARY) { $line | Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Encoding utf8 }
