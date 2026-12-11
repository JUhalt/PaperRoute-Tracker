#requires -Version 7.2
<#
.SYNOPSIS
Check the release's packing rules (.github/scripts/ReleaseRules.psm1) and the packing script's
dry run (.github/scripts/Pack-PaperRoute.ps1) without packing anything.
.EXAMPLE
pwsh -NoProfile -File .\ManualCertification\Test-PackRules.ps1
.NOTES
Release design 5.2, build 22 / PK1a, with PK1b's cases for the packing script,
PK2's for the Mac rows (Info.plist, ad hoc signing, the Mac dry run), U1's for
the update rehearsal's packs (an earlier publish and the delta bases) and
PK1c's for the packed window's class (the Linux window script's xprop line and
Test-WindowClass.ps1).
No network, no vpk, no codesign, no xprop: every case calls the module's
functions on packaging/release-matrix.json, packaging/macos/Info.plist.template,
v1.0.1's pack line (kept below), the WinGet manifests and this PowerShell's own assemblies,
or on doctored copies held in memory, or runs the packing script with -DryRun,
which runs and writes nothing. Three cases write, each in a new folder under the
temporary folder that it removes at its end: the ad hoc signing case (four
small files, signed by a stand-in for codesign), U1's delta base case (empty
stand-ins for packages in the dry run's output folder) and the class judge's
case (one small class file per input). A case that could pass by reading nothing is
run again on a doctored copy and must report the fault.

The first line names the PowerShell that ran the cases and the last line counts
them. A failed case prints the rule and the input that broke it, and the script
then throws; so does a run of fewer cases than this file defines.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Import-Module (Join-Path $repoRoot '.github/scripts/ReleaseRules.psm1') -Force

Write-Host ('Pack rules self-test: PowerShell {0} ({1}) on {2}' -f $PSVersionTable.PSVersion, $PSVersionTable.PSEdition,
    [Runtime.InteropServices.RuntimeInformation]::OSDescription)

# The number of Invoke-Case calls below. A run that counts fewer has skipped
# cases, and fails.
$definedCases = 42
$results = [Collections.Generic.List[object]]::new()

# A case's body may return text, which its PASS line shows in brackets.
function Invoke-Case([string] $Name, [scriptblock] $Body) {
    try {
        $detail = @(& $Body) -join ' '
        $results.Add([pscustomobject] @{ Case = $Name; Passed = $true; Detail = $detail })
        Write-Host $(if ($detail) { "PASS  $Name ($detail)" } else { "PASS  $Name" })
    } catch {
        $results.Add([pscustomobject] @{ Case = $Name; Passed = $false; Detail = $_.Exception.Message })
        Write-Host "FAIL  $Name ($($_.Exception.Message))"
    }
}

function Assert-Same([object] $Expected, [object] $Actual, [string] $What) {
    $e = @($Expected) -join ' | '
    $a = @($Actual) -join ' | '
    if ($e -cne $a) { throw "$What`: expected '$e', got '$a'." }
}

function Assert-True([bool] $Condition, [string] $What) {
    if (-not $Condition) { throw $What }
}

# Runs the block, which must throw a message that starts with the rule's name
# and names the input.
function Assert-Throws([string] $Rule, [string] $InputText, [scriptblock] $Body) {
    $message = $null
    try { & $Body } catch { $message = $_.Exception.Message }
    if ($null -eq $message) { throw "Rule '$Rule' did not refuse '$InputText'." }
    if (-not $message.StartsWith("Rule '$Rule':", [StringComparison]::Ordinal)) {
        throw "Refusing '$InputText' should cite rule '$Rule', but said: $message"
    }
    if (-not $message.Contains($InputText, [StringComparison]::Ordinal)) {
        throw "Rule '$Rule' refused without naming the input '$InputText': $message"
    }
}

function Read-RepositoryText([string] $RelativePath) {
    $path = Join-Path $repoRoot $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "The repository has no '$RelativePath'." }
    return [IO.File]::ReadAllText($path)
}

$matrixJson = Read-RepositoryText 'packaging/release-matrix.json'
$matrix = ConvertFrom-ReleaseMatrix -Json $matrixJson -Source 'packaging/release-matrix.json'
# A doctored copy: the matrix's own JSON with one change made by the block.
function New-DoctoredMatrix([scriptblock] $Change) {
    $copy = $matrixJson | ConvertFrom-Json -Depth 20
    & $Change $copy
    return $copy
}
function Get-Row([object] $Matrix, [string] $Rid) { @($Matrix.rows | Where-Object { $_.rid -ceq $Rid })[0] }

# The arguments for a row, with placeholders where release.yml has expressions.
function Get-SampleArguments([string] $Rid, [string] $Identity = 'release', [string] $Track = 'stable', [string] $Version = '1.1.0', [object] $From = $matrix) {
    $icon = switch (Get-ReleaseSystem -Rid $Rid) { 'Windows' { 'icon.ico' } 'Linux' { 'icon.png' } 'macOS' { 'icon.icns' } }
    $plist = if ((Get-ReleaseSystem -Rid $Rid) -ceq 'macOS') { 'Info.plist' } else { '' }
    return Get-PackArguments -Matrix $From -Rid $Rid -Identity $Identity -Track $Track -Version $Version `
        -PackDirectory 'PACKDIR' -OutputDirectory 'OUTDIR' -ReleaseNotes 'NOTES' -Icon $icon -InfoPlist $plist
}
# "--name value" pairs, in order. Every option the rules give has a value.
function ConvertTo-OptionPairs([string[]] $Arguments) {
    if ($Arguments.Count % 2 -ne 0) { throw "The arguments are not name and value pairs: $($Arguments -join ' ')" }
    for ($i = 0; $i -lt $Arguments.Count; $i += 2) {
        if (-not $Arguments[$i].StartsWith('--', [StringComparison]::Ordinal)) { throw "'$($Arguments[$i])' is not an option name." }
        [pscustomobject] @{ Name = $Arguments[$i].Substring(2); Value = $Arguments[$i + 1] }
    }
}
function Get-Option([string[]] $Arguments, [string] $Name) {
    $found = @(ConvertTo-OptionPairs $Arguments | Where-Object { $_.Name -ceq $Name })
    if ($found.Count -eq 0) { return $null }
    if ($found.Count -gt 1) { throw "--$Name is given $($found.Count) times." }
    return $found[0].Value
}

# The pack line of release.yml as it packed v1.0.1 (its lines 370 to 381 at
# 1.0.1), the identity every installed 1.0.x updates under. The rewritten
# release.yml packs through Pack-PaperRoute.ps1 and has no pack line of its
# own (RW2), so the line is kept here as it was. Its first line is put in
# below: a line of this file that starts with that call would be read as a
# pack by PackScriptTests.OnlyThePackScriptPacks.
$v101PackLine = @'
      - name: Build Velopack installer and update packages
        shell: pwsh
        run: >
          PACK-COMMAND
          --packId JUhalt.PaperRouteTracker
          --packVersion "${{ steps.meta.outputs.version }}"
          --packDir "${{ github.workspace }}/publish/win-x64"
          --mainExe PaperRouteTracker.exe
          --packTitle "PaperRoute Tracker"
          --packAuthors "Joshua Uhalt"
          --icon "${{ github.workspace }}/ManuscriptPipeline/Assets/PaperRoute.ico"
          --releaseNotes "${{ github.workspace }}/${{ steps.meta.outputs.notes_path }}"
          --channel "${{ steps.meta.outputs.channel }}"
          --outputDir "${{ github.workspace }}/Releases"
          --noPortable true
'@ -creplace 'PACK-COMMAND', ('dnx vpk --version 1.2.161 ' + 'pack')

# The workflow text's one "dnx vpk --version <v> pack" line and the options under it.
function Read-TodaysPackLine([string] $Workflow) {
    $lines = $Workflow -split '\r?\n'
    $starts = @(for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i] -cmatch '^\s*dnx vpk --version (?<v>\S+) pack\s*$') { $i } })
    if ($starts.Count -ne 1) { throw "release.yml has $($starts.Count) 'dnx vpk --version <v> pack' lines; the rules compare with exactly one." }
    [void] ($lines[$starts[0]] -cmatch '--version (?<v>\S+) pack')
    $velopack = $Matches.v
    $options = [Collections.Generic.List[object]]::new()
    for ($i = $starts[0] + 1; $i -lt $lines.Count; $i++) {
        $text = $lines[$i].Trim()
        if (-not $text.StartsWith('--', [StringComparison]::Ordinal)) { break }
        if ($text -cnotmatch '^--(?<name>[A-Za-z]+)\s+(?:"(?<value>[^"]*)"|(?<value>\S+))$') { throw "release.yml's pack option '$text' is not '--name value'." }
        $options.Add([pscustomobject] @{ Name = $Matches.name; Value = $Matches.value })
    }
    return [pscustomobject] @{ Velopack = $velopack; Options = $options.ToArray() }
}
# Every difference between today's pack line and the rules' Windows arguments
# for the release identity, other than --packDir's value and --runtime. Values
# that are expressions in release.yml are the placeholders passed in.
function Compare-WithTodaysPackLine([string] $Workflow, [object] $From) {
    $today = Read-TodaysPackLine $Workflow
    $ours = @(ConvertTo-OptionPairs (Get-SampleArguments -Rid 'win-x64' -From $From))
    $differences = [Collections.Generic.List[string]]::new()
    if ($today.Velopack -cne $From.velopack) { $differences.Add("release.yml packs with vpk $($today.Velopack), the matrix pins $($From.velopack)") }
    $ourNames = @($ours | Where-Object { $_.Name -cne 'runtime' } | ForEach-Object Name) -join ' '
    $todayNames = @($today.Options | ForEach-Object Name) -join ' '
    if ($ourNames -cne $todayNames) { $differences.Add("release.yml gives the options '$todayNames', the rules '$ourNames'") }
    foreach ($option in $today.Options) {
        if ($option.Value.Contains('${{', [StringComparison]::Ordinal)) { continue }
        $mine = @($ours | Where-Object { $_.Name -ceq $option.Name })
        $value = if ($mine.Count -eq 1) { $mine[0].Value } else { '(none)' }
        if ($value -cne $option.Value) { $differences.Add("--$($option.Name): release.yml says '$($option.Value)', the rules '$value'") }
    }
    $runtime = @($ours | Where-Object { $_.Name -ceq 'runtime' })
    if ($runtime.Count -ne 1 -or $runtime[0].Value -cne 'win-x64') { $differences.Add('the rules do not name the runtime win-x64 once') }
    return $differences.ToArray()
}

# ---------------------------------------------------------------- the matrix

Invoke-Case 'matrix shape: packaging/release-matrix.json has the four rows; each missing key and a row listed twice are named' {
    Assert-Same 'win-x64 | linux-x64 | osx-arm64 | osx-x64' @($matrix.rows | ForEach-Object rid) 'the rows'
    # Every key the rules read, taken away one at a time from a doctored copy.
    foreach ($key in 'velopack', 'packAuthors', 'program', 'identities', 'rows') {
        $doctored = New-DoctoredMatrix { param($m) $m.PSObject.Properties.Remove($key) } | ConvertTo-Json -Depth 20
        Assert-Throws 'matrix shape' $key { ConvertFrom-ReleaseMatrix -Json $doctored }
    }
    foreach ($identity in 'release', 'rehearsal') {
        $doctored = New-DoctoredMatrix { param($m) $m.identities.PSObject.Properties.Remove($identity) } | ConvertTo-Json -Depth 20
        Assert-Throws 'matrix shape' $identity { ConvertFrom-ReleaseMatrix -Json $doctored }
        foreach ($key in 'packId', 'title', 'bundleId') {
            $doctored = New-DoctoredMatrix { param($m) $m.identities.$identity.PSObject.Properties.Remove($key) } | ConvertTo-Json -Depth 20
            Assert-Throws 'matrix shape' "identity '$identity', has no text value '$key'" { ConvertFrom-ReleaseMatrix -Json $doctored }
        }
    }
    foreach ($key in 'rid', 'runner', 'stable', 'preview', 'download', 'forbidden', 'packArgs') {
        $doctored = New-DoctoredMatrix { param($m) (Get-Row $m 'osx-x64').PSObject.Properties.Remove($key) } | ConvertTo-Json -Depth 20
        Assert-Throws 'matrix shape' "'$key'" { ConvertFrom-ReleaseMatrix -Json $doctored }
    }
    $twice = New-DoctoredMatrix { param($m) $m.rows = @($m.rows) + @($m.rows[0] | ConvertTo-Json -Depth 20 | ConvertFrom-Json -Depth 20) } | ConvertTo-Json -Depth 20
    Assert-Throws 'matrix shape' "'win-x64' twice" { ConvertFrom-ReleaseMatrix -Json $twice }
}

Invoke-Case 'matrix shape: Read-ReleaseMatrix reads packaging/release-matrix.json by default and refuses a missing file' {
    # The call the packing script makes: no path, so the module finds the file
    # from its own folder (the path's case matters on Linux and macOS).
    $read = Read-ReleaseMatrix
    foreach ($key in 'velopack', 'packAuthors', 'program', 'identities', 'rows') {
        Assert-Same ($matrix.$key | ConvertTo-Json -Depth 20 -Compress) ($read.$key | ConvertTo-Json -Depth 20 -Compress) "the default matrix file's $key"
    }
    Assert-Same 'win-x64 | linux-x64 | osx-arm64 | osx-x64' @($read.rows | ForEach-Object rid) "the default matrix file's rows"
    Assert-Throws 'matrix shape' 'no-such.json' { Read-ReleaseMatrix -Path (Join-Path $repoRoot 'packaging/no-such.json') }
}

Invoke-Case 'known runtime: an unknown runtime throws' {
    Assert-Throws 'known runtime' 'linux-arm64' { Get-ReleaseRow -Matrix $matrix -Rid 'linux-arm64' }
    Assert-Throws 'known runtime' 'win-arm64' { Get-SampleArguments -Rid 'win-arm64' }
    Assert-Throws 'known runtime' 'win-arm64' { Get-ExpectedAssets -Matrix $matrix -Rid 'win-arm64' -Identity release -Track stable -Version '1.1.0' }
    Assert-Throws 'known runtime' 'freebsd-x64' { Get-ReleaseSystem -Rid 'freebsd-x64' }
}

Invoke-Case 'Mac rows pack on a Mac: a Mac row on another host throws, and this host is named right' {
    Assert-Throws 'Mac rows pack on a Mac' 'osx-arm64' { Confirm-PackHost -Rid 'osx-arm64' -HostSystem 'Windows' }
    Assert-Throws 'Mac rows pack on a Mac' 'osx-x64' { Confirm-PackHost -Rid 'osx-x64' -HostSystem 'Linux' }
    Assert-Throws 'known host' 'FreeBSD' { Confirm-PackHost -Rid 'linux-x64' -HostSystem 'FreeBSD' }
    foreach ($pair in @(@('osx-arm64', 'macOS'), @('osx-x64', 'macOS'), @('linux-x64', 'Linux'), @('win-x64', 'Windows'))) {
        Confirm-PackHost -Rid $pair[0] -HostSystem $pair[1]
    }
    # The real host, as the packing script will meet it: no -HostSystem. The
    # expected name comes from the runtime, not from $IsWindows and its kin,
    # which Get-HostSystem reads. Only a Mac may pack the Mac rows.
    $platform = [Runtime.InteropServices.RuntimeInformation]
    $thisHost = if ($platform::IsOSPlatform([Runtime.InteropServices.OSPlatform]::Windows)) { 'Windows' }
    elseif ($platform::IsOSPlatform([Runtime.InteropServices.OSPlatform]::OSX)) { 'macOS' }
    elseif ($platform::IsOSPlatform([Runtime.InteropServices.OSPlatform]::Linux)) { 'Linux' }
    else { "none of the three ($($platform::OSDescription))" }
    Assert-Same $thisHost (Get-HostSystem) 'the name of this host'
    if ($thisHost -ceq 'macOS') {
        foreach ($rid in 'osx-arm64', 'osx-x64') { Confirm-PackHost -Rid $rid }
    } else {
        foreach ($rid in 'osx-arm64', 'osx-x64') { Assert-Throws 'Mac rows pack on a Mac' $rid { Confirm-PackHost -Rid $rid } }
    }
    Confirm-PackHost -Rid 'linux-x64'
    "this host is $thisHost; " + $(if ($thisHost -ceq 'macOS') { 'it packs the Mac rows' } else { 'it refuses the Mac rows' })
}

# ------------------------------------------------------- versions and tracks

Invoke-Case 'version and track: a Stable version has no hyphen; a malformed version or a leading zero is refused' {
    Assert-Throws 'version and track' '1.1.0-preview.1' { Confirm-ReleaseVersion -Version '1.1.0-preview.1' -Track stable }
    Assert-Throws 'version and track' '1.1.0' { Confirm-ReleaseVersion -Version '1.1.0' -Track preview }
    Assert-Throws 'version and track' '1.1.0-rc.1' { Get-SampleArguments -Rid 'linux-x64' -Track stable -Version '1.1.0-rc.1' }
    Assert-Throws 'version format' 'v1.1.0' { Confirm-ReleaseVersion -Version 'v1.1.0' -Track stable }
    Assert-Throws 'version format' '1.1' { Get-ReleaseTrack -Version '1.1' }
    # No number with a leading zero, which Velopack would normalize away.
    foreach ($zero in '01.1.0', '1.01.0', '1.1.00', '1.1.0-rc.01') { Assert-Throws 'version format' "'$zero'" { Get-ReleaseTrack -Version $zero } }
    Assert-Throws 'version format' '1.1.0-ci.007' { Get-ExpectedAssets -Matrix $matrix -Rid 'linux-x64' -Identity release -Track preview -Version '1.1.0-ci.007' }
    foreach ($fine in '1.1.0-0', '1.1.0-rc.0', '1.1.0-0a.1', '1.1.0-rc.1-02', '10.0.0') { [void] (Get-ReleaseTrack -Version $fine) }
    Assert-Throws 'known track' 'Stable' { Confirm-ReleaseVersion -Version '1.1.0' -Track 'Stable' }
    Confirm-ReleaseVersion -Version '1.1.0' -Track stable
    Confirm-ReleaseVersion -Version '1.1.0-preview.1' -Track preview
    Confirm-ReleaseVersion -Version '1.1.0-ci.42.1' -Track preview
    Assert-Same 'stable | preview' @((Get-ReleaseTrack -Version '1.0.1'), (Get-ReleaseTrack -Version '1.1.0-preview.1')) 'the tracks of 1.0.1 and 1.1.0-preview.1'
}

Invoke-Case 'numeric version: A.B.C.0, as release.yml makes it' {
    Assert-Same '1.1.0.0 | 1.0.1.0 | 2.10.3.0' @((Get-NumericVersion '1.1.0-preview.2'), (Get-NumericVersion '1.0.1'), (Get-NumericVersion '2.10.3-rc.1')) 'the numeric versions'
}

Invoke-Case 'version order: Semantic Versioning 2.0 precedence' {
    $ascending = @('0.9.2', '1.0.1', '1.0.2-rc.1', '1.0.2', '1.1.0-0', '1.1.0-alpha', '1.1.0-alpha.1', '1.1.0-preview.1', '1.1.0-preview.2',
        '1.1.0-preview.10', '1.1.0-rc.1', '1.1.0', '1.1.1', '1.10.0')
    for ($i = 0; $i -lt $ascending.Count - 1; $i++) {
        Assert-Same '-1 | 1' @((Compare-ReleaseVersion $ascending[$i] $ascending[$i + 1]), (Compare-ReleaseVersion $ascending[$i + 1] $ascending[$i])) "the order of $($ascending[$i]) and $($ascending[$i + 1])"
    }
    Assert-Same 0 (Compare-ReleaseVersion '1.1.0-preview.1' '1.1.0-preview.1') 'the order of 1.1.0-preview.1 and itself'
}

# ----------------------------------------------------------------- channels

Invoke-Case 'channel: each row and track gives the matrix channel; Windows keeps stable, its Preview has a channel of its own' {
    Assert-Same 'stable | win-x64-preview' @((Get-ReleaseChannel -Matrix $matrix -Rid 'win-x64' -Track stable), (Get-ReleaseChannel -Matrix $matrix -Rid 'win-x64' -Track preview)) 'the Windows channels'
    foreach ($rid in 'linux-x64', 'osx-arm64', 'osx-x64') {
        Assert-Same "$rid-stable | $rid-preview" @((Get-ReleaseChannel -Matrix $matrix -Rid $rid -Track stable), (Get-ReleaseChannel -Matrix $matrix -Rid $rid -Track preview)) "the $rid channels"
        Assert-Same "$rid-preview" (Get-Option (Get-SampleArguments -Rid $rid -Track preview -Version '1.1.0-preview.1') 'channel') "the --channel of a $rid Preview pack"
    }
    Assert-Throws 'known track' 'beta' { Get-ReleaseChannel -Matrix $matrix -Rid 'win-x64' -Track 'beta' }
}

# ---------------------------------------------------------- pack arguments

Invoke-Case "pack arguments: Windows Stable equals v1.0.1's release.yml line apart from --packDir and --runtime" {
    $workflow = $v101PackLine
    $differences = @(Compare-WithTodaysPackLine $workflow $matrix)
    Assert-True ($differences.Count -eq 0) ("The Windows arguments differ from v1.0.1's pack line: " + ($differences -join '; '))
    # Teeth: a doctored pack line, and a doctored matrix, are reported.
    $noPortable = $workflow -creplace '(?m)^\s*--noPortable true\s*$', ''
    Assert-True ($noPortable -cne $workflow) "v1.0.1's pack line has no '--noPortable true' line to doctor."
    Assert-True (@(Compare-WithTodaysPackLine $noPortable $matrix).Count -gt 0) 'A pack line without --noPortable is not reported.'
    $otherAuthors = $workflow -creplace '--packAuthors "[^"]*"', '--packAuthors "Someone Else"'
    Assert-True ($otherAuthors -cne $workflow) "v1.0.1's pack line has no '--packAuthors' to doctor."
    Assert-True (@(Compare-WithTodaysPackLine $otherAuthors $matrix | Where-Object { $_ -clike '--packAuthors*' }).Count -eq 1) 'Other authors in the pack line are not reported.'
    $otherVelopack = New-DoctoredMatrix { param($m) $m.velopack = '1.2.160' }
    Assert-True (@(Compare-WithTodaysPackLine $workflow $otherVelopack | Where-Object { $_ -clike '*vpk*' }).Count -eq 1) 'A matrix that pins another Velopack is not reported.'
}

Invoke-Case 'pack arguments: Linux has --categories Office and no signing' {
    $arguments = Get-SampleArguments -Rid 'linux-x64'
    Assert-Same 'Office' (Get-Option $arguments 'categories') 'the Linux --categories'
    Assert-Same 'linux-x64' (Get-Option $arguments 'runtime') 'the Linux --runtime'
    Assert-Same 'PaperRouteTracker' (Get-Option $arguments 'mainExe') 'the Linux --mainExe'
    Assert-Same 'icon.png' (Get-Option $arguments 'icon') 'the Linux --icon'
    $signing = @(ConvertTo-OptionPairs $arguments | Where-Object { $_.Name -clike 'sign*' -or $_.Name -cin @('bundleId', 'plist', 'noInst', 'noPortable') })
    Assert-True ($signing.Count -eq 0) "A Linux pack has signing or another system's options: $(@($signing | ForEach-Object Name) -join ', ')."
}

Invoke-Case 'pack arguments: each Mac row has --noInst true, an .icns, its Info.plist with no --bundleId and the ad hoc signing options' {
    foreach ($rid in 'osx-arm64', 'osx-x64') {
        $arguments = Get-SampleArguments -Rid $rid
        Assert-Same 'true' (Get-Option $arguments 'noInst') "the $rid --noInst"
        # The bundle id goes to vpk inside the Info.plist only (vpk 1.2.161
        # refuses --bundleId beside --plist; see the next case).
        Assert-Same $null (Get-Option $arguments 'bundleId') "the $rid --bundleId"
        Assert-Same 'icon.icns' (Get-Option $arguments 'icon') "the $rid --icon"
        Assert-Same 'PaperRouteTracker' (Get-Option $arguments 'mainExe') "the $rid --mainExe"
        Assert-Same $rid (Get-Option $arguments 'runtime') "the $rid --runtime"
        Assert-Same $null (Get-Option $arguments 'categories') "the $rid --categories"
        # Release design 2.5.1: ad hoc, vpk sealing the bundle with codesign
        # --deep and its own entitlements; no certificate, no notarisation.
        # vpk seals without --deep only when asked to (OsxPackCommandRunner.cs,
        # lines 92 to 107), and then codesign refuses the bundle: CI run
        # 46199767202 said "code object is not signed at all", in subcomponent
        # Contents/MacOS/System.Diagnostics.Contracts.dll, because the files
        # of the publish that are not Mach-O were left unsigned.
        Assert-Same 'Info.plist' (Get-Option $arguments 'plist') "the $rid --plist"
        Assert-Same '-' (Get-Option $arguments 'signAppIdentity') "the $rid --signAppIdentity"
        $noDeep = @(ConvertTo-OptionPairs $arguments | Where-Object { $_.Name -ieq 'signDisableDeep' })
        Assert-True ($noDeep.Count -eq 0) "The $rid pack asks vpk to seal the bundle without --deep (--signDisableDeep $(@($noDeep | ForEach-Object Value) -join ' ')): codesign then refuses the seal with 'code object is not signed at all', in subcomponent Contents/MacOS/<a published file that is not Mach-O> (CI run 46199767202). Let vpk seal with --deep."
        $others = @(ConvertTo-OptionPairs $arguments | Where-Object { $_.Name -cin @('signEntitlements', 'signInstallIdentity', 'notaryProfile', 'keychain', 'noPortable') })
        Assert-True ($others.Count -eq 0) "A $rid pack has options release design 2.5.1 leaves out: $(@($others | ForEach-Object Name) -join ', ')."
    }
    $common = @{ Matrix = $matrix; Identity = 'release'; Track = 'stable'; Version = '1.1.0'; PackDirectory = 'P'; OutputDirectory = 'O'; ReleaseNotes = 'N' }
    Assert-Throws 'Info.plist on macOS only' "'osx-x64'" { Get-PackArguments @common -Rid 'osx-x64' -Icon 'icon.icns' }
    Assert-Throws 'Info.plist on macOS only' 'Info.plist' { Get-PackArguments @common -Rid 'linux-x64' -Icon 'icon.png' -InfoPlist 'Info.plist' }
}

# The options vpk 1.2.161 refuses together, in its own words: --bundleId with
# --plist (OsxBundleOptionsValidator.cs, lines 15 to 17) and --noPortable with
# --noInst (OsxPackOptionsValidator.cs, lines 14 to 16; PackOptionsValidator.cs
# for the other systems). vpk checks them on the Mac before it packs anything,
# so only a Mac runner would show the fault: both Mac rows of CI run
# 46192094052 passed --bundleId with --plist and stopped there.
$vpkExclusiveOptions = @(
    @{ Pair = @('bundleId', 'plist'); Words = "Cannot use 'bundleId' and 'plist' options together, please choose one." }
    @{ Pair = @('noPortable', 'noInst'); Words = "Cannot use 'noPortable' and 'noInst' options together, please choose one." }
)
function Get-VpkRefusals([string[]] $Arguments) {
    $names = @(ConvertTo-OptionPairs $Arguments | ForEach-Object Name)
    foreach ($rule in $vpkExclusiveOptions) {
        if ($names -ccontains $rule.Pair[0] -and $names -ccontains $rule.Pair[1]) {
            "--$($rule.Pair[0]) with --$($rule.Pair[1]), which vpk 1.2.161 refuses: ""$($rule.Words)"" (both Mac packs of CI run 46192094052 stopped so)"
        }
    }
}

Invoke-Case 'pack arguments: no row passes two options vpk refuses together, such as --bundleId with --plist (CI run 46192094052)' {
    $checked = 0
    foreach ($row in $matrix.rows) {
        foreach ($take in @(@{ Identity = 'release'; Track = 'stable'; Version = '1.1.0' }, @{ Identity = 'rehearsal'; Track = 'preview'; Version = '1.1.0-ci.7' })) {
            $arguments = Get-SampleArguments -Rid $row.rid -Identity $take.Identity -Track $take.Track -Version $take.Version
            $refusals = @(Get-VpkRefusals $arguments)
            Assert-True ($refusals.Count -eq 0) "The $($row.rid) $($take.Identity) pack passes $($refusals -join '; ')."
            $checked++
        }
    }
    # Teeth: a Mac row's arguments with --bundleId put back, and with
    # --noPortable added, are each refused in vpk's words.
    $mac = Get-SampleArguments -Rid 'osx-arm64' -Identity rehearsal -Track preview -Version '1.1.0-ci.7'
    $both = @(Get-VpkRefusals ($mac + @('--bundleId', $matrix.identities.rehearsal.bundleId)))
    Assert-True ($both.Count -eq 1 -and $both[0].Contains($vpkExclusiveOptions[0].Words, [StringComparison]::Ordinal) -and $both[0].Contains('46192094052', [StringComparison]::Ordinal)) "A Mac pack with --bundleId and --plist is not refused in vpk's words: '$($both -join '; ')'."
    $neither = @(Get-VpkRefusals ($mac + @('--noPortable', 'true')))
    Assert-True ($neither.Count -eq 1 -and $neither[0].Contains($vpkExclusiveOptions[1].Words, [StringComparison]::Ordinal)) "A Mac pack with --noPortable and --noInst is not refused in vpk's words: '$($neither -join '; ')'."
    "$checked packs, both identities of each row"
}

Invoke-Case 'icon kind: each system takes its own icon' {
    $common = @{ Matrix = $matrix; Identity = 'release'; Track = 'stable'; Version = '1.1.0'; PackDirectory = 'P'; OutputDirectory = 'O'; ReleaseNotes = 'N' }
    Assert-Throws 'icon kind' 'PaperRoute.png' { Get-PackArguments @common -Rid 'win-x64' -Icon 'PaperRoute.png' }
    Assert-Throws 'icon kind' 'PaperRoute.ico' { Get-PackArguments @common -Rid 'linux-x64' -Icon 'PaperRoute.ico' }
    Assert-Throws 'icon kind' 'PaperRoute.png' { Get-PackArguments @common -Rid 'osx-arm64' -Icon 'PaperRoute.png' }
}

Invoke-Case 'identity: the rehearsal identity changes id, title and bundle id and nothing else' {
    $release = $matrix.identities.release
    $rehearsal = $matrix.identities.rehearsal
    foreach ($row in $matrix.rows) {
        $real = @(ConvertTo-OptionPairs (Get-SampleArguments -Rid $row.rid -Identity release))
        $test = @(ConvertTo-OptionPairs (Get-SampleArguments -Rid $row.rid -Identity rehearsal))
        Assert-Same @($real | ForEach-Object Name) @($test | ForEach-Object Name) "the $($row.rid) option names of both identities"
        $changed = @(for ($i = 0; $i -lt $real.Count; $i++) { if ($real[$i].Value -cne $test[$i].Value) { $real[$i].Name } })
        Assert-Same 'packId | packTitle' $changed "the $($row.rid) options the rehearsal identity changes"
        $values = { param($pairs, $names) foreach ($name in $names) { @($pairs | Where-Object { $_.Name -ceq $name })[0].Value } }
        Assert-Same "$($rehearsal.packId) | $($rehearsal.title)" (& $values $test 'packId', 'packTitle') "the $($row.rid) rehearsal id and title"
        Assert-Same "$($release.packId) | $($release.title)" (& $values $real 'packId', 'packTitle') "the $($row.rid) release id and title"
        if ((Get-ReleaseSystem -Rid $row.rid) -ceq 'macOS') {
            # On a Mac the bundle id changes too, inside the Info.plist, the
            # one place vpk takes it from.
            $template = Read-RepositoryText 'packaging/macos/Info.plist.template'
            $bundleIds = foreach ($identity in 'rehearsal', 'release') {
                (Read-InfoPlist -Text (ConvertTo-InfoPlist -Template $template -Matrix $matrix -Rid $row.rid -Identity $identity -Version '1.1.0' -IconFile 'PaperRoute.icns'))['CFBundleIdentifier']
            }
            Assert-Same "$($rehearsal.bundleId) | $($release.bundleId)" $bundleIds "the $($row.rid) rehearsal and release bundle ids in the Info.plist"
            Assert-True ($bundleIds[0] -cne $release.bundleId) "The $($row.rid) rehearsal Info.plist carries the release's bundle id."
        }
    }
    Assert-Throws 'known identity' 'test' { Get-SampleArguments -Rid 'win-x64' -Identity 'test' }
}

Invoke-Case 'identity: the Windows Preview packs under its own id and title, beside 1.0.x; its Stable, the other rows and the rehearsal keep theirs' {
    $release = $matrix.identities.release
    $rehearsal = $matrix.identities.rehearsal
    $values = { param($arguments) foreach ($name in 'packId', 'packTitle', 'channel') { Get-Option $arguments $name } }
    Assert-Same 'JUhalt.PaperRouteTracker.Preview | PaperRoute Tracker Preview | win-x64-preview' (& $values (Get-SampleArguments -Rid 'win-x64' -Track preview -Version '1.1.0-preview.1')) 'the Windows Preview release pack'
    Assert-Same "$($release.packId) | $($release.title) | stable" (& $values (Get-SampleArguments -Rid 'win-x64')) 'the Windows Stable release pack'
    Assert-Same "$($rehearsal.packId) | $($rehearsal.title) | win-x64-preview" (& $values (Get-SampleArguments -Rid 'win-x64' -Identity rehearsal -Track preview -Version '1.1.0-rehearsal.7')) 'the Windows Preview rehearsal pack'
    foreach ($rid in 'linux-x64', 'osx-arm64', 'osx-x64') {
        Assert-Same "$($release.packId) | $($release.title) | $rid-preview" (& $values (Get-SampleArguments -Rid $rid -Track preview -Version '1.1.0-preview.1')) "the $rid Preview release pack"
    }
    # The bundle id is never replaced, and the files carry the Preview id.
    Assert-Same $release.bundleId (Get-ReleaseIdentity -Matrix $matrix -Identity release -Rid 'win-x64' -Track preview).bundleId 'the Windows Preview bundle id'
    Assert-Same 'JUhalt.PaperRouteTracker.Preview-win-x64-preview-Setup.exe | JUhalt.PaperRouteTracker.Preview-1.1.0-preview.1-win-x64-preview-full.nupkg | releases.win-x64-preview.json' (Get-ExpectedAssets -Matrix $matrix -Rid 'win-x64' -Identity release -Track preview -Version '1.1.0-preview.1') 'the Windows Preview files'
    # Teeth: a Preview identity under the release id or the rehearsal title,
    # or without a title, is refused when the matrix is read.
    $json = { param($change) $copy = New-DoctoredMatrix $change; $copy | ConvertTo-Json -Depth 20 }
    Assert-Throws 'matrix shape' 'win-x64' { ConvertFrom-ReleaseMatrix -Json (& $json { param($m) (Get-Row $m 'win-x64').previewIdentity.packId = 'JUhalt.PaperRouteTracker' }) }
    Assert-Throws 'matrix shape' 'win-x64' { ConvertFrom-ReleaseMatrix -Json (& $json { param($m) (Get-Row $m 'win-x64').previewIdentity.title = 'PaperRoute Tracker Rehearsal' }) }
    Assert-Throws 'matrix shape' 'title' { ConvertFrom-ReleaseMatrix -Json (& $json { param($m) (Get-Row $m 'win-x64').previewIdentity.PSObject.Properties.Remove('title') }) }
    # Without one, the Windows Preview takes the release identity again.
    $without = ConvertFrom-ReleaseMatrix -Json (& $json { param($m) (Get-Row $m 'win-x64').PSObject.Properties.Remove('previewIdentity') })
    Assert-Same $release.packId (Get-Option (Get-SampleArguments -Rid 'win-x64' -Track preview -Version '1.1.0-preview.1' -From $without) 'packId') 'the Windows Preview id of a matrix without previewIdentity'
    'Windows Preview: JUhalt.PaperRouteTracker.Preview on win-x64-preview; three doctored matrices refused'
}

# --------------------------------------------------------------- file names

Invoke-Case 'file names: the expected assets of each system' {
    $cases = @(
        @{ Rid = 'win-x64'; Identity = 'release'; Track = 'stable'; Version = '1.1.0'; Base = ''
            Expect = 'JUhalt.PaperRouteTracker-stable-Setup.exe | JUhalt.PaperRouteTracker-1.1.0-stable-full.nupkg | releases.stable.json' }
        @{ Rid = 'linux-x64'; Identity = 'rehearsal'; Track = 'preview'; Version = '1.1.0-ci.7'; Base = '1.1.0-ci.6'
            Expect = 'JUhalt.PaperRouteTracker.Rehearsal-linux-x64-preview.AppImage | JUhalt.PaperRouteTracker.Rehearsal-1.1.0-ci.7-linux-x64-preview-full.nupkg | JUhalt.PaperRouteTracker.Rehearsal-1.1.0-ci.7-linux-x64-preview-delta.nupkg | releases.linux-x64-preview.json' }
        @{ Rid = 'osx-arm64'; Identity = 'release'; Track = 'stable'; Version = '1.1.0'; Base = ''
            Expect = 'JUhalt.PaperRouteTracker-osx-arm64-stable-Portable.zip | JUhalt.PaperRouteTracker-1.1.0-osx-arm64-stable-full.nupkg | releases.osx-arm64-stable.json' }
        @{ Rid = 'osx-x64'; Identity = 'release'; Track = 'preview'; Version = '1.1.0-preview.1'; Base = ''
            Expect = 'JUhalt.PaperRouteTracker-osx-x64-preview-Portable.zip | JUhalt.PaperRouteTracker-1.1.0-preview.1-osx-x64-preview-full.nupkg | releases.osx-x64-preview.json' }
    )
    foreach ($case in $cases) {
        $actual = Get-ExpectedAssets -Matrix $matrix -Rid $case.Rid -Identity $case.Identity -Track $case.Track -Version $case.Version -DeltaBase $case.Base
        Assert-Same $case.Expect $actual "the $($case.Rid) files of $($case.Identity) $($case.Version)"
    }
}

Invoke-Case "file names: the Windows Stable Setup is the WinGet manifests' download" {
    $setup = @(Get-ExpectedAssets -Matrix $matrix -Rid 'win-x64' -Identity release -Track stable -Version '1.1.0')[0]
    $manifests = @(Get-ChildItem -LiteralPath (Join-Path $repoRoot 'packaging/winget/manifests') -Recurse -File -Filter '*.installer.yaml')
    Assert-True ($manifests.Count -gt 0) 'packaging/winget/manifests holds no installer manifest.'
    foreach ($manifest in $manifests) {
        $urls = @([IO.File]::ReadAllLines($manifest.FullName) | ForEach-Object { $_.TrimStart(' ', '-') } |
                Where-Object { $_.StartsWith('InstallerUrl:', [StringComparison]::Ordinal) } |
                ForEach-Object { $_.Substring('InstallerUrl:'.Length).Trim().Trim("'", '"') })
        Assert-True ($urls.Count -gt 0) "$($manifest.Name) has no InstallerUrl."
        foreach ($url in $urls) { Assert-Same $setup $url.Substring($url.LastIndexOf('/') + 1) "the file $($manifest.Name) downloads" }
    }
}

Invoke-Case "file names: a matrix that contradicts Velopack's names throws" {
    $deb = New-DoctoredMatrix { param($m) (Get-Row $m 'linux-x64').download = '*.deb' }
    Assert-Throws 'download name' '*.deb' { Get-ExpectedAssets -Matrix $deb -Rid 'linux-x64' -Identity release -Track stable -Version '1.1.0' }
    $zipForbidden = New-DoctoredMatrix { param($m) (Get-Row $m 'osx-x64').forbidden = @('*Setup.pkg', '*-Portable.zip') }
    Assert-Throws 'forbidden name' '*-Portable.zip' { Get-ExpectedAssets -Matrix $zipForbidden -Rid 'osx-x64' -Identity release -Track stable -Version '1.1.0' }
    $defaultChannel = New-DoctoredMatrix { param($m) (Get-Row $m 'linux-x64').stable = 'linux' }
    Assert-Throws 'channel suffix' 'linux' { Get-ExpectedAssets -Matrix $defaultChannel -Rid 'linux-x64' -Identity release -Track stable -Version '1.1.0' }
    # The refusal says what Velopack does on each system's default channel.
    Assert-Throws 'channel suffix' "'linux', Velopack's default channel on Linux, where Velopack 1.2.161 leaves the channel out of the AppImage's name" { Get-ExpectedAssets -Matrix $defaultChannel -Rid 'linux-x64' -Identity release -Track stable -Version '1.1.0' }
    $winChannel = New-DoctoredMatrix { param($m) (Get-Row $m 'win-x64').preview = 'win' }
    Assert-Throws 'channel suffix' "'win', Velopack's default channel on Windows, where Velopack 1.2.161 leaves the channel out of the packages' names" { Get-ExpectedAssets -Matrix $winChannel -Rid 'win-x64' -Identity release -Track preview -Version '1.1.0-preview.1' }
    $osxChannel = New-DoctoredMatrix { param($m) (Get-Row $m 'osx-arm64').stable = 'osx' }
    Assert-Throws 'channel suffix' "'osx', Velopack's default channel on macOS, where Velopack 1.2.161 keeps the channel in every name" { Get-ExpectedAssets -Matrix $osxChannel -Rid 'osx-arm64' -Identity release -Track stable -Version '1.1.0' }
}

Invoke-Case 'native files: each system lists its runtime and drawing libraries' {
    Assert-Same 'coreclr.dll | hostfxr.dll | libSkiaSharp.dll | libHarfBuzzSharp.dll' (Get-ExpectedNativeFiles -Rid 'win-x64') 'the Windows native files'
    Assert-Same 'libcoreclr.so | libhostfxr.so | libSkiaSharp.so | libHarfBuzzSharp.so' (Get-ExpectedNativeFiles -Rid 'linux-x64') 'the Linux native files'
    foreach ($rid in 'osx-arm64', 'osx-x64') {
        Assert-Same 'libcoreclr.dylib | libhostfxr.dylib | libSkiaSharp.dylib | libHarfBuzzSharp.dylib | libAvaloniaNative.dylib' (Get-ExpectedNativeFiles -Rid $rid) "the $rid native files"
    }
    Assert-Throws 'known runtime' 'freebsd-x64' { Get-ExpectedNativeFiles -Rid 'freebsd-x64' }
}

Invoke-Case 'Mach-O detection: synthetic headers' {
    foreach ($magic in 'FEEDFACE', 'FEEDFACF', 'CEFAEDFE', 'CFFAEDFE', 'CAFEBABE', 'BEBAFECA', 'CAFEBABF', 'BFBAFECA') {
        $bytes = [byte[]] @(for ($i = 0; $i -lt 8; $i += 2) { [Convert]::ToByte($magic.Substring($i, 2), 16) }) + [byte[]] @(7, 0, 0, 1)
        Assert-True (Test-MachOHeader -Header $bytes) "The header $magic is not seen as Mach-O."
    }
    $others = [ordered] @{
        'a Windows program (MZ)' = [byte[]] @(0x4D, 0x5A, 0x90, 0x00)
        'an ELF file'            = [byte[]] @(0x7F, 0x45, 0x4C, 0x46)
        'a shell script'         = [Text.Encoding]::ASCII.GetBytes('#!/bin/sh')
        'a JSON file'            = [Text.Encoding]::ASCII.GetBytes('{ "a": 1 }')
        'zeros'                  = [byte[]] @(0, 0, 0, 0)
        'three Mach-O bytes'     = [byte[]] @(0xCF, 0xFA, 0xED)
        'nothing'                = [byte[]] @()
    }
    foreach ($name in $others.Keys) { Assert-True (-not (Test-MachOHeader -Header $others[$name])) "$name is seen as Mach-O." }
}

# --------------------------------------------------------- the delta base

Invoke-Case 'delta base: a 1.0.1 base is dropped' {
    Assert-True (-not (Test-DeltaBase -BaseVersion '1.0.1')) '1.0.1 is accepted as a delta base.'
    foreach ($old in '0.9.2', '1.0.2-rc.1', '1.0.9') { Assert-True (-not (Test-DeltaBase -BaseVersion $old)) "$old is accepted as a delta base." }
    Assert-Same '' ([string] (Select-DeltaBase -Version '1.1.0-preview.1' -BaseVersion @('1.0.1'))) 'the base 1.1.0-preview.1 takes from 1.0.1'
    Assert-Throws 'delta base' '1.0.1' { Get-ExpectedAssets -Matrix $matrix -Rid 'win-x64' -Identity release -Track preview -Version '1.1.0-preview.1' -DeltaBase '1.0.1' }
}

Invoke-Case 'delta base: 1.1.0-preview.1 is a valid base for 1.1.0-preview.2' {
    Assert-True (Test-DeltaBase -BaseVersion '1.1.0-preview.1') '1.1.0-preview.1 is refused as a delta base.'
    Assert-Same '1.1.0-preview.1' (Select-DeltaBase -Version '1.1.0-preview.2' -BaseVersion @('1.0.1', '1.1.0-preview.1')) 'the base 1.1.0-preview.2 takes'
    $names = Get-ExpectedAssets -Matrix $matrix -Rid 'win-x64' -Identity release -Track preview -Version '1.1.0-preview.2' -DeltaBase '1.1.0-preview.1'
    Assert-True ($names -ccontains 'JUhalt.PaperRouteTracker.Preview-1.1.0-preview.2-win-x64-preview-delta.nupkg') "1.1.0-preview.2's files have no delta package: $($names -join ', ')."
}

Invoke-Case 'delta base: 1.1.0-0 is accepted' {
    Assert-True (Test-DeltaBase -BaseVersion '1.1.0-0') '1.1.0-0 is refused as a delta base.'
    Assert-Same '1.1.0-0' (Select-DeltaBase -Version '1.1.0-preview.1' -BaseVersion @('1.0.9', '1.1.0-0')) 'the base 1.1.0-preview.1 takes'
    Assert-True (Test-DeltaBase -BaseVersion '1.1.0') '1.1.0 is refused as a delta base.'
}

Invoke-Case 'delta base: the highest allowed base below the new version is chosen, in any order' {
    # Two or three allowed lower bases each time, with the answer first, last
    # and in the middle, so that neither the lowest nor a fixed position wins.
    Assert-Same '1.1.0-preview.3' (Select-DeltaBase -Version '1.1.0-preview.4' -BaseVersion @('1.1.0-preview.3', '1.0.1', '1.1.0-preview.1', '1.1.0-preview.10')) 'the base 1.1.0-preview.4 takes (answer first)'
    Assert-Same '1.1.0-preview.3' (Select-DeltaBase -Version '1.1.0-preview.4' -BaseVersion @('1.1.0-preview.10', '1.1.0-preview.1', '1.0.1', '1.1.0-preview.3')) 'the base 1.1.0-preview.4 takes (answer last)'
    Assert-Same '1.1.0-preview.10' (Select-DeltaBase -Version '1.1.0-rc.1' -BaseVersion @('1.1.0-preview.2', '1.1.0-preview.10', '1.1.0-0', '1.1.0', '1.0.9')) 'the base 1.1.0-rc.1 takes (answer in the middle)'
}

Invoke-Case 'delta base: no base gives a full package only' {
    Assert-Same '' ([string] (Select-DeltaBase -Version '1.1.0-preview.1' -BaseVersion @())) 'the base 1.1.0-preview.1 takes from nothing'
    Assert-Same '' ([string] (Select-DeltaBase -Version '1.1.0-preview.2' -BaseVersion @('1.1.0-preview.2', '1.1.0-preview.3'))) 'the base 1.1.0-preview.2 takes from itself and a newer version'
    Assert-Throws 'delta base' '1.1.0-preview.3' { Get-ExpectedAssets -Matrix $matrix -Rid 'linux-x64' -Identity release -Track preview -Version '1.1.0-preview.2' -DeltaBase '1.1.0-preview.3' }
    foreach ($row in $matrix.rows) {
        $names = @(Get-ExpectedAssets -Matrix $matrix -Rid $row.rid -Identity release -Track preview -Version '1.1.0-preview.1')
        Assert-Same 1 @($names | Where-Object { $_ -clike '*-full.nupkg' }).Count "the full packages of $($row.rid) with no base"
        Assert-Same 0 @($names | Where-Object { $_ -clike '*-delta.nupkg' }).Count "the delta packages of $($row.rid) with no base"
    }
}

# ------------------------------------------- what a publish must hold (PK1b)

Invoke-Case 'assembly versions: read from the metadata, as AssemblyName and FileVersionInfo read them' {
    # System.Private.CoreLib defines its own version attributes; PowerShell's
    # assembly refers to them in another assembly: both kinds are read.
    foreach ($path in [object].Assembly.Location, [Management.Automation.PSObject].Assembly.Location) {
        $versions = Read-AssemblyVersions -Path $path
        $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($path)
        $name = Split-Path -Leaf $path
        Assert-Same ([Reflection.AssemblyName]::GetAssemblyName($path).Version.ToString()) $versions.AssemblyVersion "$name's assembly version"
        Assert-Same $info.FileVersion $versions.FileVersion "$name's file version"
        Assert-Same $info.ProductVersion $versions.InformationalVersion "$name's informational version"
    }
    Assert-Throws 'managed assembly' 'release-matrix.json' { Read-AssemblyVersions -Path (Join-Path $repoRoot 'packaging/release-matrix.json') }
}

Invoke-Case "payload: a folder without the app's files is reported, and a wrong version is named" {
    $hostRid = switch (Get-HostSystem) { 'Windows' { 'win-x64' } 'Linux' { 'linux-x64' } 'macOS' { 'osx-arm64' } }
    $problems = @(Get-PayloadProblems -Matrix $matrix -Rid $hostRid -Directory $PSHOME -Version '1.1.0')
    foreach ($text in "The main program 'PaperRouteTracker", "'PaperRouteTracker.dll' is missing", "'PaperRoute.ViewModels.dll' is missing",
        "'PaperRoute.Core.dll' is missing", "'PaperRoute.Platform.dll' is missing", "The native file '$((Get-ExpectedNativeFiles -Rid $hostRid)[2])' is missing") {
        Assert-True (@($problems | Where-Object { $_.Contains($text, [StringComparison]::Ordinal) }).Count -eq 1) "PowerShell's folder as a publish: '$text' is not reported once ($($problems -join ' '))."
    }
    # A doctored matrix whose program is PowerShell's own: its program and
    # assembly are there, and their versions are not 1.1.0's.
    $pwshMatrix = New-DoctoredMatrix { param($m) $m.program = 'pwsh' }
    $problems = @(Get-PayloadProblems -Matrix $pwshMatrix -Rid $hostRid -Directory $PSHOME -Version '1.1.0')
    Assert-True (@($problems | Where-Object { $_ -clike "The main program*" }).Count -eq 0) "PowerShell's own program is reported missing: $($problems -join ' ')"
    foreach ($text in "'pwsh.dll' has the assembly version", "'pwsh.dll' has the file version", "'pwsh.dll' has the informational version") {
        Assert-True (@($problems | Where-Object { $_.StartsWith($text, [StringComparison]::Ordinal) }).Count -eq 1) "A wrong version is not reported: '$text' ($($problems -join ' '))."
    }
}

Invoke-Case "packed payload: vpk's left-out files must be absent, every other published file present and unchanged" {
    # vpk 1.2.161's own pattern, case ignored: createdump anywhere below the
    # folder, *.vshost.*, *.nupkg; and its --exclude default, *.pdb (a Windows
    # publish holds libSkiaSharp.pdb); an ordinary file is kept.
    foreach ($name in 'createdump', 'CreateDump', 'runtimes/linux-x64/native/createdump', 'PaperRouteTracker.vshost.exe', 'old.nupkg', 'sub\Old.NuPkg', 'libSkiaSharp.pdb', 'runtimes\win-x64\native\X.PDB') {
        Assert-True (Test-VpkLeavesOut -RelativePath $name) "vpk leaves '$name' out, but the rules say it keeps it."
    }
    foreach ($name in 'PaperRouteTracker', 'PaperRouteTracker.dll', 'libcoreclr.so', 'dump.txt', 'nupkg.txt', 'my.nupkg.json', 'vshost.dll', 'pdb.txt') {
        Assert-True (-not (Test-VpkLeavesOut -RelativePath $name)) "vpk keeps '$name', but the rules say it leaves it out."
    }
    $published = @{ 'PaperRouteTracker' = 'aa'; 'createdump' = 'bb'; 'PaperRouteTracker.dll' = 'cc'; 'runtimes/linux-x64/native/libSkiaSharp.so' = 'dd' }
    $kept = @{ 'PaperRouteTracker' = 'aa'; 'PaperRouteTracker.dll' = 'cc'; 'runtimes/linux-x64/native/libSkiaSharp.so' = 'dd'; 'UpdateNix' = 'ee'; 'sq.version' = 'ff' }
    $result = Compare-PackedPayload -Published $published -Packed $kept
    Assert-Same '' ($result.Problems -join ', ') 'the problems of a package that holds what vpk keeps'
    Assert-Same 'createdump' ($result.LeftOut -join ', ') 'the files vpk left out'
    $withDump = $kept.Clone(); $withDump['createdump'] = 'bb'
    Assert-Same 'createdump (vpk leaves it out, but the package holds it)' ((Compare-PackedPayload -Published $published -Packed $withDump).Problems -join ', ') 'a package that holds createdump'
    $missing = $kept.Clone(); $missing.Remove('PaperRouteTracker.dll')
    Assert-Same 'PaperRouteTracker.dll (missing)' ((Compare-PackedPayload -Published $published -Packed $missing).Problems -join ', ') 'a package without an ordinary file'
    $changed = $kept.Clone(); $changed['runtimes/linux-x64/native/libSkiaSharp.so'] = '00'
    Assert-Same 'runtimes/linux-x64/native/libSkiaSharp.so (changed)' ((Compare-PackedPayload -Published $published -Packed $changed).Problems -join ', ') 'a package with a changed file'
    # A name that differs only in case is another file on Linux.
    $cased = $kept.Clone(); $cased.Remove('PaperRouteTracker.dll'); $cased['paperroutetracker.dll'] = 'cc'
    Assert-Same 'PaperRouteTracker.dll (missing)' ((Compare-PackedPayload -Published $published -Packed $cased).Problems -join ', ') 'a package whose file differs only in case'
    # Windows paths from the publish match the package's / paths.
    Assert-Same '' ((Compare-PackedPayload -Published @{ 'runtimes\linux-x64\native\libSkiaSharp.so' = 'dd' } -Packed $kept).Problems -join ', ') 'a publish listed with \ separators'
    'createdump, *.vshost.*, *.nupkg left out; missing, changed and a kept createdump reported'
}

# ------------------------------------------------- the Mac bundle (PK2)

$plistTemplate = Read-RepositoryText 'packaging/macos/Info.plist.template'

Invoke-Case "Info.plist: the template fills to every key a bundle needs, for both Mac rows and identities, with the matrix's bundle id" {
    # The copyright the core carries, so that the bundle says the same.
    $coreProject = Read-RepositoryText 'PaperRoute.Core/PaperRoute.Core.vbproj'
    Assert-True ($coreProject -cmatch '<Copyright>(?<text>[^<]+)</Copyright>') 'PaperRoute.Core.vbproj has no <Copyright>.'
    $copyright = $Matches.text
    foreach ($rid in 'osx-arm64', 'osx-x64') {
        foreach ($identity in 'release', 'rehearsal') {
            $text = ConvertTo-InfoPlist -Template $plistTemplate -Matrix $matrix -Rid $rid -Identity $identity -Version '1.1.0-preview.2' -IconFile 'icon/PaperRoute.icns'
            $keys = Read-InfoPlist -Text $text
            $arguments = Get-SampleArguments -Rid $rid -Identity $identity -Track preview -Version '1.1.0-preview.2'
            $title = $matrix.identities.$identity.title
            $expected = [ordered] @{
                CFBundleInfoDictionaryVersion = '6.0'
                CFBundleName                  = $title
                CFBundleDisplayName           = $title
                CFBundleExecutable            = Get-Option $arguments 'mainExe'
                CFBundleIdentifier            = $matrix.identities.$identity.bundleId
                CFBundlePackageType           = 'APPL'
                CFBundleSignature             = '????'
                CFBundleShortVersionString    = '1.1.0'
                CFBundleVersion               = '1.1.0-preview.2'
                CFBundleIconFile              = 'PaperRoute.icns'
                NSPrincipalClass              = 'NSApplication'
                NSHighResolutionCapable       = $true
                LSApplicationCategoryType     = 'public.app-category.productivity'
                NSHumanReadableCopyright      = $copyright
                LSMinimumSystemVersion        = '15.0'
                NSAppleEventsUsageDescription = 'PaperRoute Tracker uses this only to ask for your password when an update needs it.'
                NSDocumentsFolderUsageDescription = 'PaperRoute Tracker opens your library when you keep it in your Documents folder.'
            }
            Assert-Same (@($expected.Keys) -join ' ') (@($keys.Keys) -join ' ') "the keys of the $rid $identity Info.plist"
            foreach ($key in $expected.Keys) { Assert-Same $expected[$key] $keys[$key] "$key of the $rid $identity Info.plist" }
            # vpk copies this list into the bundle as it is and gets no --bundleId.
            Assert-Same $null (Get-Option $arguments 'bundleId') "the $rid $identity --bundleId"
            Assert-True (-not $text.Contains('<!--') -and -not $text.Contains('{{')) "The $rid $identity Info.plist keeps a comment or a placeholder of the template."
        }
    }
    'LSMinimumSystemVersion 15.0: .NET 10 supports macOS 15 and later, Avalonia 12.1.6 macOS 14 and later'
}

Invoke-Case 'Info.plist: a placeholder it does not fill, one left out, a missing key, a broken list, a non-Mac row and a .png icon throw' {
    $fill = { param([string] $Template, [string] $Rid = 'osx-arm64', [string] $Icon = 'PaperRoute.icns')
        ConvertTo-InfoPlist -Template $Template -Matrix $matrix -Rid $Rid -Identity rehearsal -Version '1.1.0-ci.7' -IconFile $Icon }
    Assert-True ($plistTemplate.Contains('<string>{{bundleId}}</string>')) 'The template has no bundle id placeholder to doctor.'
    Assert-Throws 'Info.plist placeholders' '{{packId}}' { & $fill $plistTemplate.Replace('{{bundleId}}', '{{packId}}') }
    # The release id written in: a rehearsal bundle would carry the real id.
    Assert-Throws 'Info.plist placeholders' '{{bundleId}}' { & $fill $plistTemplate.Replace('{{bundleId}}', $matrix.identities.release.bundleId) }
    foreach ($key in 'LSMinimumSystemVersion', 'NSAppleEventsUsageDescription', 'NSDocumentsFolderUsageDescription', 'CFBundleSignature') {
        $without = [regex]::Replace($plistTemplate, "\s*<key>$key</key>\s*<string>[^<]*</string>", '')
        Assert-True ($without -cne $plistTemplate) "The template has no $key to remove."
        Assert-Throws 'Info.plist keys' $key { & $fill $without }
    }
    Assert-Throws 'property list' "'CFBundleName' twice" { & $fill $plistTemplate.Replace('</dict>', "<key>CFBundleName</key><string>x</string></dict>") }
    Assert-Throws 'property list' 'not XML' { & $fill $plistTemplate.Replace('</dict>', '') }
    Assert-Throws 'property list' "no value for the key 'Extra'" { & $fill $plistTemplate.Replace('</dict>', '<key>Extra</key></dict>') }
    Assert-Throws 'Info.plist on macOS only' "'linux-x64'" { & $fill $plistTemplate 'linux-x64' }
    Assert-Throws 'icon kind' 'PaperRoute.png' { & $fill $plistTemplate 'osx-arm64' 'PaperRoute.png' }
}

Invoke-Case 'ad hoc signing: each Mach-O file without a valid signature is signed and verified; one that cannot be signed and a folder without Mach-O throw' {
    $folder = Join-Path ([IO.Path]::GetTempPath()) ('PaperRoute-signing-test-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path (Join-Path $folder 'sub'), (Join-Path $folder 'empty') | Out-Null
    try {
        $machO = [byte[]] @(0xCF, 0xFA, 0xED, 0xFE, 7, 0, 0, 1)
        [IO.File]::WriteAllBytes((Join-Path $folder 'valid.dylib'), $machO)
        [IO.File]::WriteAllBytes((Join-Path $folder 'sub' 'unsigned.dylib'), $machO)
        [IO.File]::WriteAllBytes((Join-Path $folder 'PaperRouteTracker.dll'), [byte[]] @(0x4D, 0x5A, 0x90, 0x00))
        [IO.File]::WriteAllText((Join-Path $folder 'empty' 'PaperRouteTracker.deps.json'), '{}')
        # A stand-in for codesign: valid.dylib verifies; a file it has signed
        # verifies afterwards; broken.dylib cannot be signed.
        $calls = [Collections.Generic.List[string]]::new()
        $signedHere = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $standIn = {
            param([string[]] $Arguments)
            $file = Split-Path -Leaf $Arguments[-1]
            $calls.Add((@($Arguments | Select-Object -SkipLast 1) + $file) -join ' ')
            if ($Arguments[0] -ceq '--verify') {
                return [pscustomobject] @{ ExitCode = $(if ($file -ceq 'valid.dylib' -or $signedHere.Contains($file)) { 0 } else { 1 }); Output = "$file`: invalid signature" }
            }
            if ($file -ceq 'broken.dylib') { return [pscustomobject] @{ ExitCode = 1; Output = "$file`: the stand-in refuses it" } }
            [void] $signedHere.Add($file)
            return [pscustomobject] @{ ExitCode = 0; Output = "$file`: replacing existing signature" }
        }.GetNewClosure()
        $results = @(Invoke-AdHocSigning -Directory $folder -Codesign $standIn)
        Assert-Same 'sub/unsigned.dylib: signed ad hoc | valid.dylib: valid' @($results | ForEach-Object { "$($_.Path): $($_.Result)" }) 'what the signing found and did'
        Assert-Same '--verify unsigned.dylib | --force --sign - unsigned.dylib | --verify unsigned.dylib | --verify valid.dylib' $calls 'the codesign calls (none for the .dll or the .json)'
        [IO.File]::WriteAllBytes((Join-Path $folder 'broken.dylib'), $machO)
        Assert-Throws 'ad hoc signing' 'broken.dylib' { Invoke-AdHocSigning -Directory $folder -Codesign $standIn }
        Assert-Throws 'ad hoc signing' 'holds no Mach-O file' { Invoke-AdHocSigning -Directory (Join-Path $folder 'empty') -Codesign $standIn }
        Assert-Throws 'ad hoc signing' 'no-such-folder' { Invoke-AdHocSigning -Directory (Join-Path $folder 'no-such-folder') -Codesign $standIn }
    } finally {
        Remove-Item -LiteralPath $folder -Recurse -Force -ErrorAction SilentlyContinue
    }
    Assert-True (-not (Test-Path -LiteralPath $folder)) "The signing case left its folder '$folder'."
}

# ------------------------------------------- the packed window's class (PK1c)

$linuxWindowScript = Join-Path $repoRoot '.github' 'scripts' 'Show-TrialWindowOnLinux.ps1'
$classJudge = Join-Path $repoRoot '.github' 'scripts' 'Test-WindowClass.ps1'
$packedClassLine = 'WM_CLASS(STRING) = "PaperRouteTracker", "JUhalt.PaperRouteTracker.Rehearsal"'

Invoke-Case "window class: the Linux window script keeps xprop's WM_CLASS line of the window it found in window-class.txt, its parameters unchanged" {
    $text = [IO.File]::ReadAllText($linuxWindowScript)
    $parseErrors = $null
    $root = [Management.Automation.Language.Parser]::ParseInput($text, [ref] $null, [ref] $parseErrors)
    Assert-True ($parseErrors.Count -eq 0) "Show-TrialWindowOnLinux.ps1 does not parse: $(if ($parseErrors.Count -gt 0) { $parseErrors[0].Message })"
    # Pack-PaperRoute.ps1 calls it with -Program, -Out and -RequireWindow, and build.yml with -Library too.
    Assert-Same 'Program | Out | Library | RequireWindow | Display' @($root.ParamBlock.Parameters | ForEach-Object { $_.Name.VariablePath.UserPath }) "the window script's parameters"
    $definition = $root.Find({ param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -ceq 'Select-WindowClassLine' }, $true)
    Assert-True ($null -ne $definition) 'The window script defines no Select-WindowClassLine.'
    . ([scriptblock]::Create($definition.Extent.Text))
    Assert-Same $packedClassLine (Select-WindowClassLine @('_NET_WM_NAME(UTF8_STRING) = "PaperRoute Tracker - Example Library"', $packedClassLine)) 'the line kept from xprop with the class'
    Assert-Same 'WM_CLASS(STRING) = "PaperRoute.Desktop", "PaperRoute.Desktop"' (Select-WindowClassLine @('WM_CLASS(STRING) = "PaperRoute.Desktop", "PaperRoute.Desktop"')) "the unpacked trial's line"
    Assert-Same '' (Select-WindowClassLine @('WM_CLASS:  not found.')) 'the line kept from a window without a class'
    Assert-Same '' (Select-WindowClassLine @()) 'the line kept when xprop gave nothing'
    # The call on each window found, and the file of its own in the output folder.
    foreach ($piece in "`$WindowClassFile = 'window-class.txt'", "Invoke-Tool 'xprop' @('-id', `"`$_`", 'WM_CLASS')", "Set-Content -LiteralPath (Join-Path `$Out `$WindowClassFile) -Value `$classLines[0]") {
        Assert-True $text.Contains($piece, [StringComparison]::Ordinal) "The window script lacks: $piece"
    }
    # A class file of an earlier run into the same folder is removed before xprop reads, so it is never read as this run's.
    $removal = $text.IndexOf("Remove-Item -LiteralPath (Join-Path `$Out `$WindowClassFile)", [StringComparison]::Ordinal)
    $read = $text.IndexOf("Invoke-Tool 'xprop' @('-id'", [StringComparison]::Ordinal)
    Assert-True ($removal -ge 0 -and $removal -lt $read) "The window script does not remove an earlier window-class.txt before the xprop read (removal at $removal, read at $read)."
    'the line with the class kept, none from a window without one; an earlier class file removed, then xprop -id <window> WM_CLASS into window-class.txt'
}

Invoke-Case 'window class: Test-WindowClass.ps1 passes the package id and refuses another class, a missing file and a line that is not xprop''s' {
    $folder = Join-Path ([IO.Path]::GetTempPath()) ('PaperRoute-window-class-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $folder | Out-Null
    try {
        $judge = {
            param([string] $Name, [string[]] $Lines, [string] $Expected = 'JUhalt.PaperRouteTracker.Rehearsal')
            $file = Join-Path $folder "$Name.txt"
            if ($null -ne $Lines) { Set-Content -LiteralPath $file -Value $Lines -Encoding utf8NoBOM }
            $printed = @(& $classJudge -ClassFile $file -Expected $Expected 6>&1 | ForEach-Object { "$_" })
            [pscustomobject] @{ ExitCode = $LASTEXITCODE; Text = $printed -join ' / ' }
        }
        $pass = & $judge 'packed' @($packedClassLine)
        Assert-Same 0 $pass.ExitCode "the exit code for the packed window's line ($($pass.Text))"
        foreach ($shown in 'Class: JUhalt.PaperRouteTracker.Rehearsal', 'Instance (the process name; not judged): PaperRouteTracker', 'Expected class (the package id): JUhalt.PaperRouteTracker.Rehearsal') {
            Assert-True $pass.Text.Contains($shown, [StringComparison]::Ordinal) "The pass does not print '$shown': $($pass.Text)"
        }
        $faults = @(
            @{ Name = 'before-pk1c'; Lines = @('WM_CLASS(STRING) = "PaperRouteTracker", "PaperRouteTracker"'); Cause = "class is 'PaperRouteTracker', not the package id" }
            @{ Name = 'instance-only'; Lines = @('WM_CLASS(STRING) = "JUhalt.PaperRouteTracker.Rehearsal", "PaperRouteTracker"'); Cause = "class is 'PaperRouteTracker', not the package id" }
            @{ Name = 'lower-case'; Lines = @('WM_CLASS(STRING) = "PaperRouteTracker", "juhalt.paperroutetracker.rehearsal"'); Cause = "class is 'juhalt.paperroutetracker.rehearsal'" }
            @{ Name = 'release-id'; Lines = @('WM_CLASS(STRING) = "PaperRouteTracker", "JUhalt.PaperRouteTracker"'); Cause = "class is 'JUhalt.PaperRouteTracker', not the package id 'JUhalt.PaperRouteTracker.Rehearsal'" }
            @{ Name = 'not-found'; Lines = @('WM_CLASS:  not found.'); Cause = 'holds no single xprop line' }
            @{ Name = 'one-string'; Lines = @('WM_CLASS(STRING) = "PaperRouteTracker"'); Cause = 'holds no single xprop line' }
            @{ Name = 'empty'; Lines = @(''); Cause = 'holds no single xprop line' }
            @{ Name = 'missing'; Lines = $null; Cause = 'No class file at' }
        )
        foreach ($fault in $faults) {
            $result = & $judge $fault.Name $fault.Lines
            Assert-Same 1 $result.ExitCode "the exit code for '$($fault.Name)' ($($result.Text))"
            Assert-True ($result.Text.Contains('::error title=Packed window class::', [StringComparison]::Ordinal) -and $result.Text.Contains($fault.Cause, [StringComparison]::Ordinal)) "The refusal of '$($fault.Name)' does not name its cause '$($fault.Cause)': $($result.Text)"
        }
        # The step that runs it: the window folder of the pack's output, and the rehearsal id of the matrix.
        $workflow = Read-RepositoryText '.github/workflows/build.yml'
        foreach ($piece in '-OutputDirectory "$env:GITHUB_WORKSPACE/artifacts/packed-linux-x64"',
            './.github/scripts/Test-WindowClass.ps1 -ClassFile "$env:GITHUB_WORKSPACE/artifacts/packed-linux-x64/window/window-class.txt" -Expected $expected',
            '$expected = (Get-Content -LiteralPath packaging/release-matrix.json -Raw | ConvertFrom-Json).identities.rehearsal.packId') {
            Assert-True $workflow.Contains($piece, [StringComparison]::Ordinal) "build.yml lacks: $piece"
        }
        Assert-Same 'JUhalt.PaperRouteTracker.Rehearsal' ($matrixJson | ConvertFrom-Json).identities.rehearsal.packId "the matrix's rehearsal id, as the step reads it"
    } finally {
        Remove-Item -LiteralPath $folder -Recurse -Force -ErrorAction SilentlyContinue
    }
    Assert-True (-not (Test-Path -LiteralPath $folder)) "The class case left its folder '$folder'."
    "the package id passes; $($faults.Count) faults refused, each with its cause"
}

# ----------------------------------------- the packing script's dry run (PK1b)

$packScript = Join-Path $repoRoot '.github/scripts/Pack-PaperRoute.ps1'
# An output folder that no case creates: a dry run writes nothing.
$dryOut = Join-Path ([IO.Path]::GetTempPath()) ('PaperRoute-dry-run-' + [guid]::NewGuid().ToString('N'))
$dryBase = @{ Rid = 'linux-x64'; Mode = 'ci'; Identity = 'rehearsal'; Track = 'preview'; Version = '1.1.0-ci.42'; OutputDirectory = $dryOut }
function Invoke-DryRun([hashtable] $Changes = @{}, [string] $HostName = 'Linux') {
    $parameters = $dryBase.Clone()
    foreach ($key in $Changes.Keys) { $parameters[$key] = $Changes[$key] }
    if ($HostName) { $parameters['HostSystem'] = $HostName }
    return @(& $packScript @parameters -DryRun)
}
# A word as the script prints it: in double quotes when it holds a space or a quote.
function Format-Word([string] $Word) { if ($Word -match '[\s"'']') { '"' + ($Word -replace '"', '\"') + '"' } else { $Word } }

Invoke-Case 'pack script: the dry run prints the exact publish and vpk lines for the rehearsal and the release identity' {
    $publish = Join-Path $dryOut 'publish' 'linux-x64'
    $releases = Join-Path $dryOut 'releases'
    $project = Join-Path $repoRoot 'PaperRoute.Desktop' 'PaperRoute.Desktop.csproj'
    $icon = Join-Path $repoRoot 'ManuscriptPipeline' 'Assets' 'PaperRoute.png'
    $windowScript = Join-Path $repoRoot '.github' 'scripts' 'Show-TrialWindowOnLinux.ps1'
    $readme = Join-Path $repoRoot 'README.md'
    $cases = @(
        @{ Changes = @{}; Id = 'JUhalt.PaperRouteTracker.Rehearsal'; Title = 'PaperRoute Tracker Rehearsal'; Notes = (Join-Path $dryOut 'ci-release-notes.md') }
        @{ Changes = @{ Identity = 'release'; ReleaseNotes = $readme }; Id = 'JUhalt.PaperRouteTracker'; Title = 'PaperRoute Tracker'; Notes = $readme }
    )
    foreach ($case in $cases) {
        $identity = if ($case.Changes.ContainsKey('Identity')) { $case.Changes.Identity } else { 'rehearsal' }
        $appImage = Join-Path $releases "$($case.Id)-linux-x64-preview.AppImage"
        $expected = @(
            "row: linux-x64 (Linux); mode: ci; identity: $identity ($($case.Id)); track: preview; channel: linux-x64-preview; version: 1.1.0-ci.42 (1.1.0.0)"
            "publish: dotnet publish $(Format-Word $project) --configuration Release --runtime linux-x64 --self-contained true -p:PaperRouteShipName=true -p:Version=1.1.0-ci.42 -p:ContinuousIntegrationBuild=true -p:PublishSingleFile=false -p:DebugType=None $(Format-Word "-p:PublishDir=$publish/")"
            "pack: dnx vpk --version 1.2.161 pack --packId $($case.Id) --packVersion 1.1.0-ci.42 --packDir $(Format-Word $publish) --mainExe PaperRouteTracker --packTitle $(Format-Word $case.Title) --packAuthors ""Joshua Uhalt"" --icon $(Format-Word $icon) --releaseNotes $(Format-Word $case.Notes) --channel linux-x64-preview --outputDir $(Format-Word $releases) --runtime linux-x64 --categories Office"
            "start: $(Format-Word $appImage) --self-check"
            "window: pwsh -NoProfile -File $(Format-Word $windowScript) -Program $(Format-Word $appImage) -Out $(Format-Word (Join-Path $dryOut 'window')) -RequireWindow"
            "record: $(Join-Path $dryOut 'row-linux-x64.json')"
        )
        $actual = Invoke-DryRun $case.Changes
        Assert-Same $expected.Count $actual.Count "the number of lines of the $identity dry run ($($actual -join ' / '))"
        for ($i = 0; $i -lt $expected.Count; $i++) { Assert-Same $expected[$i] $actual[$i] "line $($i + 1) of the $identity dry run" }
    }
    Assert-True (-not (Test-Path -LiteralPath $dryOut)) "The dry run made its output folder '$dryOut'."
    'rehearsal and release lines as written here; nothing written'
}

Invoke-Case 'pack script: every rule it applies refuses before anything runs' {
    # The host stand-in works in a dry run only; a real run with it is
    # refused before anything else. The output is a file, so that a script
    # without the rule is still refused (by 'fresh output') and runs nothing.
    $real = $dryBase.Clone(); $real['HostSystem'] = 'Linux'; $real['OutputDirectory'] = Join-Path $repoRoot 'packaging/release-matrix.json'
    Assert-Throws 'stand-in host only in a dry run' "-HostSystem 'Linux'" { & $packScript @real }
    Assert-Throws 'known mode' 'nightly' { Invoke-DryRun @{ Mode = 'nightly' } }
    Assert-Throws 'known mode' "'CI'" { Invoke-DryRun @{ Mode = 'CI' } }
    Assert-Throws 'not built yet' "Mode 'candidate'" { Invoke-DryRun @{ Mode = 'candidate' } }
    Assert-Throws 'known runtime' 'linux-arm64' { Invoke-DryRun @{ Rid = 'linux-arm64' } }
    foreach ($other in 'Linux', 'macOS') { Assert-Throws 'runs on its own system' "this host is $other" { Invoke-DryRun @{ Rid = 'win-x64' } -HostName $other } }
    foreach ($rid in 'osx-arm64', 'osx-x64') {
        foreach ($other in 'Linux', 'Windows') { Assert-Throws 'Mac rows pack on a Mac' "'$rid'" { Invoke-DryRun @{ Rid = $rid } -HostName $other } }
    }
    Assert-Throws 'earlier publish' 'earlier-publish' { Invoke-DryRun @{ PublishDirectory = 'earlier-publish' } }
    Assert-Throws 'known identity' 'test' { Invoke-DryRun @{ Identity = 'test' } }
    Assert-Throws 'known track' 'beta' { Invoke-DryRun @{ Track = 'beta' } }
    Assert-Throws 'version and track' '1.1.0' { Invoke-DryRun @{ Version = '1.1.0' } }
    Assert-Throws 'version and track' '1.1.0-ci.42' { Invoke-DryRun @{ Track = 'stable' } }
    Assert-Throws 'version format' '1.1.0-ci.042' { Invoke-DryRun @{ Version = '1.1.0-ci.042' } }
    Assert-Throws 'known host' 'FreeBSD' { Invoke-DryRun -HostName 'FreeBSD' }
    foreach ($other in 'Windows', 'macOS') { Assert-Throws 'runs on its own system' "this host is $other" { Invoke-DryRun -HostName $other } }
    Assert-Throws 'fresh output' 'packaging' { Invoke-DryRun @{ OutputDirectory = (Join-Path $repoRoot 'packaging') } }
    Assert-Throws 'fresh output' 'release-matrix.json' { Invoke-DryRun @{ OutputDirectory = (Join-Path $repoRoot 'packaging/release-matrix.json') } }
    Assert-Throws 'release notes' 'no-such-notes.md' { Invoke-DryRun @{ ReleaseNotes = (Join-Path $repoRoot 'no-such-notes.md') } }
    # The real host, with no stand-in: only Linux packs the Linux row, and
    # only a Mac the Mac rows.
    if ((Get-HostSystem) -ceq 'Linux') {
        Assert-Same 6 (Invoke-DryRun -HostName '').Count 'the lines of a dry run on this Linux host'
    } else {
        Assert-Throws 'runs on its own system' "this host is $(Get-HostSystem)" { Invoke-DryRun -HostName '' }
    }
    if ((Get-HostSystem) -ceq 'macOS') {
        Assert-Same 10 (Invoke-DryRun @{ Rid = 'osx-arm64' } -HostName '').Count 'the lines of a Mac dry run on this Mac'
    } else {
        Assert-Throws 'Mac rows pack on a Mac' "this host is $(Get-HostSystem)" { Invoke-DryRun @{ Rid = 'osx-arm64' } -HostName '' }
    }
    if ((Get-HostSystem) -ceq 'Windows') {
        Assert-Same 8 (Invoke-DryRun @{ Rid = 'win-x64' } -HostName '').Count 'the lines of a Windows dry run on this Windows host'
    } else {
        Assert-Throws 'runs on its own system' "this host is $(Get-HostSystem)" { Invoke-DryRun @{ Rid = 'win-x64' } -HostName '' }
    }
    Assert-True (-not (Test-Path -LiteralPath $dryOut)) "A refused run made its output folder '$dryOut'."
    "this host is $(Get-HostSystem); " + $(switch (Get-HostSystem) { 'Linux' { 'it packs the Linux row and refuses the Windows and the Mac rows' } 'macOS' { 'it packs the Mac rows and refuses the Windows and the Linux row' } default { 'it packs the Windows row and refuses the Linux and the Mac rows' } })
}

# RW2A: the release workflow's two modes. A rehearsal packs its run's version
# with the notes the workflow gives and sets every assembly's numeric version
# (the core and Platform pin 1.1.0.0 in their project files); a release packs a
# tag's version with the release identity, which on the Windows Preview is its
# own (JUhalt.PaperRouteTracker.Preview). Fails when a line changes, when a mode
# packs without the workflow's notes, or when release mode takes the rehearsal
# identity or a CI or rehearsal version, or rehearsal mode a version not of its
# form.
Invoke-Case 'pack script: rehearsal and release mode print their publish and vpk lines and refuse what they must not pack' {
    $project = Join-Path $repoRoot 'PaperRoute.Desktop' 'PaperRoute.Desktop.csproj'
    $notes = Join-Path $repoRoot 'packaging' 'rehearsal-notes.md'
    Assert-True (Test-Path -LiteralPath $notes -PathType Leaf) "There are no rehearsal notes at '$notes'."
    $icon = Join-Path $repoRoot 'ManuscriptPipeline' 'Assets' 'PaperRoute.png'
    $ico = Join-Path $repoRoot 'ManuscriptPipeline' 'Assets' 'PaperRoute.ico'
    $readme = Join-Path $repoRoot 'README.md'
    $releases = Join-Path $dryOut 'releases'
    $linuxPublish = Join-Path $dryOut 'publish' 'linux-x64'
    $windowsPublish = Join-Path $dryOut 'publish' 'win-x64'
    $cases = @(
        @{ Changes = @{ Mode = 'rehearsal'; Version = '1.1.0-rehearsal.12'; ReleaseNotes = $notes }; Host = 'Linux'
            Lines = @(
                'row: linux-x64 (Linux); mode: rehearsal; identity: rehearsal (JUhalt.PaperRouteTracker.Rehearsal); track: preview; channel: linux-x64-preview; version: 1.1.0-rehearsal.12 (1.1.0.0)'
                "publish: dotnet publish $(Format-Word $project) --configuration Release --runtime linux-x64 --self-contained true -p:PaperRouteShipName=true -p:Version=1.1.0-rehearsal.12 -p:ContinuousIntegrationBuild=true -p:PublishSingleFile=false -p:DebugType=None $(Format-Word "-p:PublishDir=$linuxPublish/") -p:AssemblyVersion=1.1.0.0 -p:FileVersion=1.1.0.0"
                "pack: dnx vpk --version 1.2.161 pack --packId JUhalt.PaperRouteTracker.Rehearsal --packVersion 1.1.0-rehearsal.12 --packDir $(Format-Word $linuxPublish) --mainExe PaperRouteTracker --packTitle ""PaperRoute Tracker Rehearsal"" --packAuthors ""Joshua Uhalt"" --icon $(Format-Word $icon) --releaseNotes $(Format-Word $notes) --channel linux-x64-preview --outputDir $(Format-Word $releases) --runtime linux-x64 --categories Office") }
        @{ Changes = @{ Mode = 'rehearsal'; Track = 'stable'; Version = '1.1.12'; ReleaseNotes = $notes }; Host = 'Linux'
            Lines = @(
                'row: linux-x64 (Linux); mode: rehearsal; identity: rehearsal (JUhalt.PaperRouteTracker.Rehearsal); track: stable; channel: linux-x64-stable; version: 1.1.12 (1.1.12.0)'
                "publish: dotnet publish $(Format-Word $project) --configuration Release --runtime linux-x64 --self-contained true -p:PaperRouteShipName=true -p:Version=1.1.12 -p:ContinuousIntegrationBuild=true -p:PublishSingleFile=false -p:DebugType=None $(Format-Word "-p:PublishDir=$linuxPublish/") -p:AssemblyVersion=1.1.12.0 -p:FileVersion=1.1.12.0") }
        @{ Changes = @{ Rid = 'win-x64'; Mode = 'release'; Identity = 'release'; Version = '1.1.0-preview.1'; ReleaseNotes = $readme }; Host = 'Windows'
            Lines = @(
                'row: win-x64 (Windows); mode: release; identity: release (JUhalt.PaperRouteTracker.Preview); track: preview; channel: win-x64-preview; version: 1.1.0-preview.1 (1.1.0.0)'
                "publish: dotnet publish $(Format-Word $project) --configuration Release --runtime win-x64 --self-contained true -p:PaperRouteShipName=true -p:Version=1.1.0-preview.1 -p:ContinuousIntegrationBuild=true -p:PublishSingleFile=false -p:DebugType=None $(Format-Word "-p:PublishDir=$windowsPublish/")"
                "pack: dnx vpk --version 1.2.161 pack --packId JUhalt.PaperRouteTracker.Preview --packVersion 1.1.0-preview.1 --packDir $(Format-Word $windowsPublish) --mainExe PaperRouteTracker.exe --packTitle ""PaperRoute Tracker Preview"" --packAuthors ""Joshua Uhalt"" --icon $(Format-Word $ico) --releaseNotes $(Format-Word $readme) --channel win-x64-preview --outputDir $(Format-Word $releases) --runtime win-x64 --noPortable true"
                "install: $(Format-Word (Join-Path $releases 'JUhalt.PaperRouteTracker.Preview-win-x64-preview-Setup.exe')) --silent into $(Format-Word (Join-Path $(if ($env:LOCALAPPDATA) { $env:LOCALAPPDATA } else { '%LOCALAPPDATA%' }) 'JUhalt.PaperRouteTracker.Preview'))") }
        @{ Changes = @{ Rid = 'win-x64'; Mode = 'release'; Identity = 'release'; Track = 'stable'; Version = '1.1.0'; ReleaseNotes = $readme }; Host = 'Windows'
            Lines = @('row: win-x64 (Windows); mode: release; identity: release (JUhalt.PaperRouteTracker); track: stable; channel: stable; version: 1.1.0 (1.1.0.0)') }
    )
    foreach ($case in $cases) {
        $actual = @(Invoke-DryRun $case.Changes -HostName $case.Host)
        for ($i = 0; $i -lt $case.Lines.Count; $i++) { Assert-Same $case.Lines[$i] $actual[$i] "line $($i + 1) of the $($case.Changes.Mode) dry run of $($case.Lines[0])" }
    }
    # The refusals, each before anything runs.
    Assert-Throws 'release notes' 'rehearsal mode' { Invoke-DryRun @{ Mode = 'rehearsal'; Version = '1.1.0-rehearsal.12' } }
    Assert-Throws 'release notes' 'release mode' { Invoke-DryRun @{ Mode = 'release'; Identity = 'release'; Version = '1.1.0-preview.1' } }
    Assert-Throws 'release mode' "identity 'rehearsal'" { Invoke-DryRun @{ Mode = 'release'; Version = '1.1.0-preview.1'; ReleaseNotes = $readme } }
    Assert-Throws 'release mode' "'1.1.0-ci.42'" { Invoke-DryRun @{ Mode = 'release'; Identity = 'release'; ReleaseNotes = $readme } }
    Assert-Throws 'release mode' "'1.1.0-rehearsal.12'" { Invoke-DryRun @{ Mode = 'release'; Identity = 'release'; Version = '1.1.0-rehearsal.12'; ReleaseNotes = $readme } }
    Assert-Throws 'rehearsal version' "'1.1.0-ci.42'" { Invoke-DryRun @{ Mode = 'rehearsal'; ReleaseNotes = $notes } }
    # ci mode keeps writing its own notes and passes no assembly version.
    $ci = @(Invoke-DryRun)
    Assert-True (-not $ci[1].Contains('AssemblyVersion', [StringComparison]::Ordinal)) "A ci publish sets the assembly version: $($ci[1])"
    Assert-True (-not (Test-Path -LiteralPath $dryOut)) "A dry run made its output folder '$dryOut'."
    "$($cases.Count) dry runs as written here; 6 refusals"
}

# U1 (build 22): the update rehearsal packs N-1 and N from one publish, and N
# with N-1's full package given as its delta base in the output's releases
# folder. Fails when -PublishDirectory publishes again or packs another folder,
# when a base given on purpose is not taken, or when the output folder may hold
# anything else: another file, another id's, channel's or kind of package, a
# version not lower than the pack's or below 1.1.0-0.
Invoke-Case 'pack script: -PublishDirectory packs an earlier publish again, and only full packages of the id and channel may be given as bases' {
    # Any folder that exists stands for the publish: a dry run reads nothing in it.
    $earlier = Join-Path $repoRoot 'packaging'
    $actual = Invoke-DryRun @{ PublishDirectory = $earlier }
    Assert-Same 6 $actual.Count "the number of lines of the dry run on an earlier publish ($($actual -join ' / '))"
    Assert-Same "publish: reused $(Format-Word $earlier), judged against its own version; nothing is published" $actual[1] 'the publish line on an earlier publish'
    Assert-True ($actual[2].Contains(" --packDir $(Format-Word $earlier) ", [StringComparison]::Ordinal)) "The pack does not pack the earlier publish: $($actual[2])"
    Assert-True (-not $actual[0].Contains('delta base', [StringComparison]::Ordinal)) "A new output folder gave a delta base: $($actual[0])"
    Assert-True (-not (Test-Path -LiteralPath $dryOut)) "The dry run made its output folder '$dryOut'."

    $seededOut = Join-Path ([IO.Path]::GetTempPath()) ('PaperRoute-dry-run-' + [guid]::NewGuid().ToString('N'))
    $seeds = Join-Path $seededOut 'releases'
    $id = 'JUhalt.PaperRouteTracker.Rehearsal'
    try {
        New-Item -ItemType Directory -Force -Path $seeds | Out-Null
        foreach ($version in '1.1.0-ci.41', '1.1.0-ci.40.9') { New-Item -ItemType File -Path (Join-Path $seeds "$id-$version-linux-x64-preview-full.nupkg") | Out-Null }
        $before = @(Get-ChildItem -LiteralPath $seededOut -Recurse -Force | ForEach-Object FullName | Sort-Object)
        $seeded = Invoke-DryRun @{ OutputDirectory = $seededOut; PublishDirectory = $earlier }
        Assert-Same 6 $seeded.Count "the number of lines of the dry run with bases ($($seeded -join ' / '))"
        Assert-Same 'row: linux-x64 (Linux); mode: ci; identity: rehearsal (JUhalt.PaperRouteTracker.Rehearsal); track: preview; channel: linux-x64-preview; version: 1.1.0-ci.42 (1.1.0.0); delta base: 1.1.0-ci.41' $seeded[0] 'the row line with bases'
        Assert-Same $before @(Get-ChildItem -LiteralPath $seededOut -Recurse -Force | ForEach-Object FullName | Sort-Object) 'the output folder after the dry run'
        $refused = @(
            @{ Name = 'notes.txt'; Rule = 'delta base' }
            @{ Name = "$id-1.1.0-ci.42-linux-x64-preview-full.nupkg"; Rule = 'delta base' }
            @{ Name = "$id-1.1.0-ci.43-linux-x64-preview-full.nupkg"; Rule = 'delta base' }
            @{ Name = "$id-1.0.9-linux-x64-preview-full.nupkg"; Rule = 'delta base' }
            @{ Name = "$id-1.1.0-ci.041-linux-x64-preview-full.nupkg"; Rule = 'delta base' }
            @{ Name = "$id-1.1.0-ci.41-linux-x64-stable-full.nupkg"; Rule = 'delta base' }
            @{ Name = "$id-1.1.0-ci.41-linux-x64-preview-delta.nupkg"; Rule = 'delta base' }
            @{ Name = 'JUhalt.PaperRouteTracker-1.1.0-ci.41-linux-x64-preview-full.nupkg'; Rule = 'delta base' }
        )
        foreach ($case in $refused) {
            $extra = Join-Path $seeds $case.Name
            New-Item -ItemType File -Path $extra | Out-Null
            try { Assert-Throws $case.Rule $case.Name { Invoke-DryRun @{ OutputDirectory = $seededOut } } }
            finally { Remove-Item -LiteralPath $extra -Force }
        }
        $beside = Join-Path $seededOut 'publish'
        New-Item -ItemType Directory -Path $beside | Out-Null
        Assert-Throws 'fresh output' $seededOut { Invoke-DryRun @{ OutputDirectory = $seededOut } }
        Remove-Item -LiteralPath $beside -Force
        Get-ChildItem -LiteralPath $seeds -Force | Remove-Item -Force
        Assert-Throws 'fresh output' $seededOut { Invoke-DryRun @{ OutputDirectory = $seededOut } }
    } finally {
        Remove-Item -LiteralPath $seededOut -Recurse -Force -ErrorAction SilentlyContinue
    }
    Assert-True (-not (Test-Path -LiteralPath $seededOut)) "The case left its folder '$seededOut'."
    'the earlier publish packed, the highest base taken, eight wrong bases and two wrong folders refused'
}

Invoke-Case 'pack script: the Mac dry run prints the icon, signing, Info.plist, vpk, start and two window lines' {
    $png = Join-Path $repoRoot 'ManuscriptPipeline' 'Assets' 'PaperRoute.png'
    $template = Join-Path $repoRoot 'packaging' 'macos' 'Info.plist.template'
    $macScript = Join-Path $repoRoot '.github' 'scripts' 'Show-TrialWindowOnMac.ps1'
    $project = Join-Path $repoRoot 'PaperRoute.Desktop' 'PaperRoute.Desktop.csproj'
    $icns = Join-Path $dryOut 'icon' 'PaperRoute.icns'
    $plist = Join-Path $dryOut 'Info.plist'
    $bundle = Join-Path $dryOut 'bundle' 'PaperRoute Tracker Rehearsal.app'
    $releases = Join-Path $dryOut 'releases'
    foreach ($rid in 'osx-arm64', 'osx-x64') {
        $publish = Join-Path $dryOut 'publish' $rid
        $expected = @(
            "row: $rid (macOS); mode: ci; identity: rehearsal (JUhalt.PaperRouteTracker.Rehearsal); track: preview; channel: $rid-preview; version: 1.1.0-ci.42 (1.1.0.0)"
            "publish: dotnet publish $(Format-Word $project) --configuration Release --runtime $rid --self-contained true -p:PaperRouteShipName=true -p:Version=1.1.0-ci.42 -p:ContinuousIntegrationBuild=true -p:PublishSingleFile=false -p:DebugType=None $(Format-Word "-p:PublishDir=$publish/")"
            "icon: sips -z <size> <size> $(Format-Word $png) --out <iconset>; iconutil -c icns <iconset> -o $(Format-Word $icns)"
            "sign: codesign --force --sign - on each Mach-O file of $(Format-Word $publish) whose signature is not valid"
            "plist: $(Format-Word $template) filled for io.github.juhalt.PaperRouteTracker.Rehearsal into $(Format-Word $plist)"
            "pack: dnx vpk --version 1.2.161 pack --packId JUhalt.PaperRouteTracker.Rehearsal --packVersion 1.1.0-ci.42 --packDir $(Format-Word $publish) --mainExe PaperRouteTracker --packTitle ""PaperRoute Tracker Rehearsal"" --packAuthors ""Joshua Uhalt"" --icon $(Format-Word $icns) --releaseNotes $(Format-Word (Join-Path $dryOut 'ci-release-notes.md')) --channel $rid-preview --outputDir $(Format-Word $releases) --runtime $rid --noInst true --plist $(Format-Word $plist) --signAppIdentity -"
            "start: $(Format-Word (Join-Path $bundle 'Contents' 'MacOS' 'PaperRouteTracker')) --self-check"
            "window: pwsh -NoProfile -File $(Format-Word $macScript) -Part Window -Program $(Format-Word $bundle) -Out $(Format-Word (Join-Path $dryOut 'window'))"
            "window: pwsh -NoProfile -File $(Format-Word $macScript) -Part PlatformCheck -Program $(Format-Word $bundle) -Out $(Format-Word (Join-Path $dryOut 'window'))"
            "record: $(Join-Path $dryOut "row-$rid.json")"
        )
        $actual = Invoke-DryRun @{ Rid = $rid } -HostName 'macOS'
        Assert-Same $expected.Count $actual.Count "the number of lines of the $rid dry run ($($actual -join ' / '))"
        for ($i = 0; $i -lt $expected.Count; $i++) { Assert-Same $expected[$i] $actual[$i] "line $($i + 1) of the $rid dry run" }
    }
    Assert-True (-not (Test-Path -LiteralPath $dryOut)) "The Mac dry run made its output folder '$dryOut'."
    'both Mac rows as written here; nothing written'
}

# PK3 (build 22): the Windows row packs with the .ico and --noPortable, Setup
# installs it under %LOCALAPPDATA%\<package id>, the installed program starts,
# and Update.exe removes it. MC2: -SkipFileDialog reaches only the Mac
# platform check's window call. Fails when a line changes, when the Windows
# row loses its install or uninstall, or when the switch reaches another call.
Invoke-Case 'pack script: the Windows dry run prints the vpk, install, start, window and uninstall lines; -SkipFileDialog reaches the Mac platform check only' {
    $project = Join-Path $repoRoot 'PaperRoute.Desktop' 'PaperRoute.Desktop.csproj'
    $ico = Join-Path $repoRoot 'ManuscriptPipeline' 'Assets' 'PaperRoute.ico'
    Assert-True (Test-Path -LiteralPath $ico -PathType Leaf) "There is no icon '$ico' for the Windows row."
    $windowsScript = Join-Path $repoRoot '.github' 'scripts' 'Show-TrialWindowOnWindows.ps1'
    $publish = Join-Path $dryOut 'publish' 'win-x64'
    $releases = Join-Path $dryOut 'releases'
    $root = Join-Path $(if ($env:LOCALAPPDATA) { $env:LOCALAPPDATA } else { '%LOCALAPPDATA%' }) 'JUhalt.PaperRouteTracker.Rehearsal'
    $installed = Join-Path $root 'current' 'PaperRouteTracker.exe'
    $expected = @(
        'row: win-x64 (Windows); mode: ci; identity: rehearsal (JUhalt.PaperRouteTracker.Rehearsal); track: preview; channel: win-x64-preview; version: 1.1.0-ci.42 (1.1.0.0)'
        "publish: dotnet publish $(Format-Word $project) --configuration Release --runtime win-x64 --self-contained true -p:PaperRouteShipName=true -p:Version=1.1.0-ci.42 -p:ContinuousIntegrationBuild=true -p:PublishSingleFile=false -p:DebugType=None $(Format-Word "-p:PublishDir=$publish/")"
        "pack: dnx vpk --version 1.2.161 pack --packId JUhalt.PaperRouteTracker.Rehearsal --packVersion 1.1.0-ci.42 --packDir $(Format-Word $publish) --mainExe PaperRouteTracker.exe --packTitle ""PaperRoute Tracker Rehearsal"" --packAuthors ""Joshua Uhalt"" --icon $(Format-Word $ico) --releaseNotes $(Format-Word (Join-Path $dryOut 'ci-release-notes.md')) --channel win-x64-preview --outputDir $(Format-Word $releases) --runtime win-x64 --noPortable true"
        "install: $(Format-Word (Join-Path $releases 'JUhalt.PaperRouteTracker.Rehearsal-win-x64-preview-Setup.exe')) --silent into $(Format-Word $root)"
        "start: $(Format-Word $installed) --self-check"
        "window: pwsh -NoProfile -File $(Format-Word $windowsScript) -Program $(Format-Word $installed) -Out $(Format-Word (Join-Path $dryOut 'window'))"
        "uninstall: $(Format-Word (Join-Path $root 'Update.exe')) --uninstall --silent"
        "record: $(Join-Path $dryOut 'row-win-x64.json')"
    )
    $actual = Invoke-DryRun @{ Rid = 'win-x64' } -HostName 'Windows'
    Assert-Same $expected.Count $actual.Count "the number of lines of the win-x64 dry run ($($actual -join ' / '))"
    for ($i = 0; $i -lt $expected.Count; $i++) { Assert-Same $expected[$i] $actual[$i] "line $($i + 1) of the win-x64 dry run" }

    # -SkipFileDialog: the Mac platform check's call ends with it, the example
    # window's does not; every other row refuses it.
    $mac = Invoke-DryRun @{ Rid = 'osx-x64'; SkipFileDialog = $true } -HostName 'macOS'
    $windowLines = @($mac | Where-Object { $_.StartsWith('window: ', [StringComparison]::Ordinal) })
    Assert-Same 2 $windowLines.Count 'the window lines of the Mac dry run with -SkipFileDialog'
    Assert-True ($windowLines[0].Contains(' -Part Window ', [StringComparison]::Ordinal) -and -not $windowLines[0].Contains('SkipFileDialog', [StringComparison]::Ordinal)) "The example window's call takes -SkipFileDialog: $($windowLines[0])"
    Assert-True ($windowLines[1].Contains(' -Part PlatformCheck ', [StringComparison]::Ordinal) -and $windowLines[1].EndsWith(' -SkipFileDialog', [StringComparison]::Ordinal)) "The platform check's call lacks -SkipFileDialog: $($windowLines[1])"
    Assert-True (-not (@(Invoke-DryRun @{ Rid = 'osx-x64' } -HostName 'macOS') -join "`n").Contains('SkipFileDialog', [StringComparison]::Ordinal)) 'A Mac dry run without the switch passes it.'
    Assert-Throws 'file dialog left out on a Mac only' "'linux-x64'" { Invoke-DryRun @{ SkipFileDialog = $true } }
    Assert-Throws 'file dialog left out on a Mac only' "'win-x64'" { Invoke-DryRun @{ Rid = 'win-x64'; SkipFileDialog = $true } -HostName 'Windows' }
    Assert-True (-not (Test-Path -LiteralPath $dryOut)) "The Windows dry run made its output folder '$dryOut'."
    'the Windows row as written here; the switch on the Mac platform check only; nothing written'
}

# PK3: the Windows full package's lib/app against the publish, read from a
# zip made here as vpk 1.2.161 made one on 2026-12-10. Fails when a published
# file is missing or changed, when a left-out file (createdump, a .pdb) is in
# it, or when the program, Squirrel.exe or sq.version is missing or wrong.
Invoke-Case 'Windows package: lib/app must hold the publish as vpk packs it, the program, Squirrel.exe and sq.version' {
    $folder = Join-Path ([IO.Path]::GetTempPath()) ('PaperRoute-winpkg-' + [guid]::NewGuid().ToString('N'))
    try {
        $publish = Join-Path $folder 'publish'
        New-Item -ItemType Directory -Force -Path (Join-Path $publish 'runtimes') | Out-Null
        $files = [ordered] @{ 'PaperRouteTracker.exe' = 'exe'; 'PaperRouteTracker.dll' = 'dll'; 'runtimes/a.dll' = 'a'; 'createdump.exe' = 'dump'; 'libSkiaSharp.pdb' = 'pdb' }
        foreach ($name in $files.Keys) { Set-Content -LiteralPath (Join-Path $publish $name) -Value $files[$name] -NoNewline }
        $manifest = '<package><metadata><id>JUhalt.PaperRouteTracker.Rehearsal</id><version>1.1.0-ci.42</version></metadata></package>'
        $make = {
            param([hashtable] $Entries)
            $zipPath = Join-Path $folder ([guid]::NewGuid().ToString('N') + '.nupkg')
            Add-Type -AssemblyName System.IO.Compression.FileSystem
            $zip = [IO.Compression.ZipFile]::Open($zipPath, 'Create')
            try {
                foreach ($key in $Entries.Keys) {
                    $writer = [IO.StreamWriter]::new($zip.CreateEntry($key).Open())
                    try { $writer.Write($Entries[$key]) } finally { $writer.Dispose() }
                }
            } finally { $zip.Dispose() }
            $zipPath
        }
        $good = @{ 'lib/app/PaperRouteTracker.exe' = 'exe'; 'lib/app/PaperRouteTracker.dll' = 'dll'; 'lib/app/runtimes/a.dll' = 'a'; 'lib/app/Squirrel.exe' = 'sq'
            'lib/app/sq.version' = $manifest; 'lib/app/PaperRoute Tracker Rehearsal_ExecutionStub.exe' = 'stub'; 'setup.ico' = 'ico'; 'JUhalt.PaperRouteTracker.Rehearsal.nuspec' = 'x' }
        $judge = { param([hashtable] $Entries) Get-WindowsPackageProblems -FullPackage (& $make $Entries) -PublishDirectory $publish -PackId 'JUhalt.PaperRouteTracker.Rehearsal' -Version '1.1.0-ci.42' -MainExe 'PaperRouteTracker.exe' }
        $result = & $judge $good
        Assert-Same '' (@($result.Problems) -join ' ') 'the problems of a package as vpk makes it'
        Assert-Same 'createdump.exe, libSkiaSharp.pdb' (@($result.LeftOut | Sort-Object) -join ', ') 'the files vpk left out'
        Assert-Same 3 $result.Kept 'the published files vpk keeps'
        $faults = @(
            @{ What = 'a missing published file'; Change = { param($e) $e.Remove('lib/app/runtimes/a.dll') }; Says = 'runtimes/a.dll' }
            @{ What = 'a changed published file'; Change = { param($e) $e['lib/app/PaperRouteTracker.dll'] = 'other' }; Says = 'PaperRouteTracker.dll' }
            @{ What = 'a kept createdump'; Change = { param($e) $e['lib/app/createdump.exe'] = 'dump' }; Says = 'createdump.exe' }
            @{ What = 'a kept .pdb'; Change = { param($e) $e['lib/app/libSkiaSharp.pdb'] = 'pdb' }; Says = 'libSkiaSharp.pdb' }
            @{ What = 'no Squirrel.exe'; Change = { param($e) $e.Remove('lib/app/Squirrel.exe') }; Says = 'Squirrel.exe' }
            @{ What = 'no sq.version'; Change = { param($e) $e.Remove('lib/app/sq.version') }; Says = 'sq.version' }
            @{ What = 'another version in sq.version'; Change = { param($e) $e['lib/app/sq.version'] = $manifest.Replace('1.1.0-ci.42', '1.1.0-ci.41') }; Says = '<version>1.1.0-ci.42</version>' }
            @{ What = 'the files outside lib/app'; Change = { param($e) foreach ($k in @($e.Keys | Where-Object { $_ -like 'lib/app/*' -and $_ -notlike '*sq.version' })) { $e[$k.Replace('lib/app/', 'lib/other/')] = $e[$k]; $e.Remove($k) } }; Says = 'PaperRouteTracker.exe' }
        )
        foreach ($fault in $faults) {
            $entries = $good.Clone()
            & $fault.Change $entries
            $said = @((& $judge $entries).Problems) -join ' '
            Assert-True ($said.Contains($fault.Says, [StringComparison]::Ordinal)) "A package with $($fault.What) is not reported with '$($fault.Says)': '$said'."
        }
    } finally {
        Remove-Item -LiteralPath $folder -Recurse -Force -ErrorAction SilentlyContinue
    }
    Assert-True (-not (Test-Path -LiteralPath $folder)) "The Windows package case left its folder '$folder'."
    "the package as vpk makes it passes; $($faults.Count) faults reported"
}

# PK3: the Windows job judges the row record's steps before the packed start
# and only reports the start, the uninstall and the record (Get-PackRecordVerdict).
# Fails when a judged step's failure or absence passes, when a report-only
# step's failure fails the job, or when the judged steps differ from the
# script's steps before its packed start.
Invoke-Case 'pack record verdict: the steps before the packed start are judged, the start, the uninstall and the record only reported' {
    $judged = @(Get-StepsBeforeThePackedStart -Rid 'win-x64')
    Assert-Same 'publish, payload checks, self-check of the publish, pack, packed checks, packed signature checks' ($judged -join ', ') 'the judged steps of the Windows row'
    Assert-Same 9 @(Get-StepsBeforeThePackedStart -Rid 'osx-x64').Count 'the judged steps of a Mac row'
    # The script's own steps, in its order, up to the packed start.
    $text = Read-RepositoryText '.github/scripts/Pack-PaperRoute.ps1'
    $scriptSteps = @([regex]::Matches($text, "(?m)^\s*Invoke-Step '(?<name>[^']+)' \{") | ForEach-Object { $_.Groups['name'].Value })
    $before = @($scriptSteps[0..([Array]::IndexOf($scriptSteps, 'packed start with a window') - 1)] | Where-Object { $_ -cnotin 'icon', 'ad hoc signing', 'Info.plist' })
    Assert-Same ($before -join ', ') ($judged -join ', ') "the script's steps before its packed start, but the Mac ones"
    $checks = [ordered] @{}
    foreach ($step in $judged) { $checks[$step] = 'passed in 1 s: fine' }
    $record = { param($Checks, $FailedStep = $null, $Passed = $false, $Row = 'win-x64') [pscustomobject] @{ row = $Row; checks = [pscustomobject] $Checks; failedStep = $FailedStep; passed = $Passed } }
    $with = { param($Base, $More) $joined = [ordered] @{}; foreach ($key in $Base.Keys) { $joined[$key] = $Base[$key] }; foreach ($key in $More.Keys) { $joined[$key] = $More[$key] }; $joined }
    $all = & $with $checks ([ordered] @{ 'packed start with a window' = 'passed in 90 s: fine'; 'signature verdict' = 'passed in 0 s: none'; 'uninstall' = 'passed in 5 s: fine'; 'row record' = 'passed in 0 s: fine' })
    $verdict = Get-PackRecordVerdict -Record (& $record $all $null $true) -Rid 'win-x64'
    Assert-True ($verdict.Passed -and $verdict.Problems.Count -eq 0 -and $verdict.Notes.Count -eq 0) "A row that passed is judged: $($verdict.Problems + $verdict.Notes -join ' | ')"
    foreach ($late in 'packed start with a window', 'uninstall') {
        $failing = & $with $checks ([ordered] @{ $late = 'failed: no window' })
        $verdict = Get-PackRecordVerdict -Record (& $record $failing $late) -Rid 'win-x64'
        Assert-True ($verdict.Passed -and @($verdict.Notes)[0].Contains("'$late' failed: no window", [StringComparison]::Ordinal)) "A failed '$late' is not only reported: passed $($verdict.Passed), notes '$($verdict.Notes -join ' | ')'."
    }
    $verdict = Get-PackRecordVerdict -Record (& $record $checks) -Rid 'win-x64'
    Assert-True ($verdict.Passed -and @($verdict.Notes)[0].Contains('names no failed step', [StringComparison]::Ordinal)) 'A record cut off after the judged steps is not only reported.'
    foreach ($step in $judged) {
        $failing = [ordered] @{}; foreach ($key in $checks.Keys) { if ($key -ceq $step) { $failing[$key] = 'failed: broken'; break } else { $failing[$key] = $checks[$key] } }
        $verdict = Get-PackRecordVerdict -Record (& $record $failing $step) -Rid 'win-x64'
        Assert-True (-not $verdict.Passed -and @($verdict.Problems)[0].Contains("'$step' failed: broken", [StringComparison]::Ordinal)) "A failed '$step' passes the job: '$($verdict.Problems -join ' | ')'."
        $missing = [ordered] @{}; foreach ($key in $checks.Keys) { if ($key -cne $step) { $missing[$key] = $checks[$key] } }
        Assert-True (-not (Get-PackRecordVerdict -Record (& $record $missing) -Rid 'win-x64').Passed) "A record without '$step' passes the job."
    }
    Assert-True (-not (Get-PackRecordVerdict -Record $null -Rid 'win-x64').Passed) 'No record passes the job.'
    Assert-True (-not (Get-PackRecordVerdict -Record (& $record $all $null $true 'linux-x64') -Rid 'win-x64').Passed) "Another row's record passes the job."
    "$($judged.Count) judged steps, each failed and missing refused; the start, the uninstall and a cut-off record only reported"
}

# Each variable a step of the packing script reads that is set neither by the
# script outside its steps, nor by the step itself, nor by PowerShell, as
# "<step>: `$<name>". Invoke-Step runs each step's body with &, in a scope of
# its own, so what one step sets is gone in the next one.
function Get-StepScopeProblems([string] $Text) {
    $parseErrors = $null
    $root = [Management.Automation.Language.Parser]::ParseInput($Text, [ref] $null, [ref] $parseErrors)
    if ($parseErrors.Count -gt 0) { return @("the packing script does not parse: $($parseErrors[0].Message)") }
    $isSetter = {
        param($Node)
        $Node -is [Management.Automation.Language.AssignmentStatementAst] -or $Node -is [Management.Automation.Language.ForEachStatementAst] -or $Node -is [Management.Automation.Language.ParameterAst]
    }
    $setName = {
        param($Node)
        $target = if ($Node -is [Management.Automation.Language.AssignmentStatementAst]) { $Node.Left } elseif ($Node -is [Management.Automation.Language.ForEachStatementAst]) { $Node.Variable } else { $Node.Name }
        if ($target -is [Management.Automation.Language.ConvertExpressionAst]) { $target = $target.Child }
        if ($target -is [Management.Automation.Language.VariableExpressionAst]) { $target.VariablePath.UserPath }
    }
    $nearestBlock = {
        param($Node)
        for ($parent = $Node.Parent; $null -ne $parent; $parent = $parent.Parent) {
            if ($parent -is [Management.Automation.Language.ScriptBlockAst]) { return $parent }
        }
    }
    $scriptNames = @($root.FindAll({ param($n) (& $isSetter $n) -and [object]::ReferenceEquals((& $nearestBlock $n), $root) }, $true) | ForEach-Object { & $setName $_ })
    $automatic = @('_', 'PSItem', 'true', 'false', 'null', 'LASTEXITCODE', 'HOME', 'PID', 'Matches', 'args', 'input', 'this', 'IsMacOS', 'IsLinux',
        'IsWindows', 'PSScriptRoot', 'PSCommandPath', 'PSVersionTable', 'ErrorActionPreference', 'PWD', 'Error', 'Host')
    $steps = $root.FindAll({ param($n) $n -is [Management.Automation.Language.CommandAst] -and $n.GetCommandName() -ceq 'Invoke-Step' }, $true)
    foreach ($step in $steps) {
        $body = @($step.CommandElements | Where-Object { $_ -is [Management.Automation.Language.ScriptBlockExpressionAst] })
        if ($body.Count -ne 1) { "$($step.Extent.Text.Split("`n")[0].Trim()): no one body"; continue }
        $stepName = $step.CommandElements[1].Extent.Text
        $ownNames = @($body[0].FindAll({ param($n) & $isSetter $n }, $true) | ForEach-Object { & $setName $_ })
        $read = @($body[0].FindAll({ param($n) $n -is [Management.Automation.Language.VariableExpressionAst] }, $true) | ForEach-Object { $_.VariablePath.UserPath } | Sort-Object -Unique)
        foreach ($name in $read) {
            if ($name.Contains(':') -or $name -in $automatic -or $name -in $scriptNames -or $name -in $ownNames) { continue }
            "${stepName}: `$$name"
        }
    }
}

Invoke-Case 'pack script: each step reads only what the script, the step itself or PowerShell sets, since each step runs in a scope of its own' {
    $text = Read-RepositoryText '.github/scripts/Pack-PaperRoute.ps1'
    $problems = @(Get-StepScopeProblems $text)
    Assert-Same '' ($problems -join ', ') 'the variables a step reads that nothing it can see sets'
    $steps = @([regex]::Matches($text, "(?m)^\s*Invoke-Step '")).Count
    Assert-True ($steps -ge 10) "The packing script has only $steps steps to scan."
    # The fault of commit c91377a: the signature step read the bundle's
    # Contents folder, which only the step 'packed checks' set, so its
    # per-file check would have looked in no folder at all.
    $signatureStep = $text.IndexOf("Invoke-Step 'packed signature checks' {", [StringComparison]::Ordinal)
    $assignment = '$contents = Join-Path $bundle ''Contents'''
    $at = if ($signatureStep -lt 0) { -1 } else { $text.IndexOf($assignment, $signatureStep, [StringComparison]::Ordinal) }
    Assert-True ($at -gt $signatureStep -and $signatureStep -ge 0) "The signature step sets no '$assignment' to doctor."
    $doctored = @(Get-StepScopeProblems $text.Remove($at, $assignment.Length))
    Assert-True ($doctored -ccontains "'packed signature checks': `$contents") "A signature step that reads `$contents set only by 'packed checks' is not reported: '$($doctored -join ', ')'."
    "$steps steps; the doctored signature step is reported"
}

# ------------------------------------------------------------------- result

$failed = @($results | Where-Object { -not $_.Passed })
# The summary names both counts, so a run that skipped cases says so on the
# job page as well as in its error.
$summary = "Pack rules: $($results.Count - $failed.Count) passed, $($failed.Count) failed, of $($results.Count) run, $definedCases defined (PowerShell $($PSVersionTable.PSVersion))."
if ($results.Count -lt $definedCases) { $summary += ' Some cases did not run.' }
Write-Host $summary
if ($env:GITHUB_STEP_SUMMARY) { $summary >> $env:GITHUB_STEP_SUMMARY }
if ($failed.Count -gt 0) { throw ("$summary Failed: " + (@($failed | ForEach-Object { "$($_.Case) ($($_.Detail))" }) -join '; ')) }
if ($results.Count -lt $definedCases) { throw "$summary This file defines $definedCases cases, so some did not run." }

# A case that runs a script or a tool leaves that program's exit code in
# $LASTEXITCODE: the class judge's last input is refused with 1, on purpose.
# The workflow's shell ends a step with whatever is left there, so a run in
# which every case passed failed its step. Every case passed here: the code is 0.
$global:LASTEXITCODE = 0
