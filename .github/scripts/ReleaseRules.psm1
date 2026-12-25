#requires -Version 7.2
<#
.SYNOPSIS
The release's packing rules as pure functions (release design 2.1, build 22 / PK1a).
.DESCRIPTION
The rules a release packs by, read from packaging/release-matrix.json: which
rows and identities exist, the channel of a row and a track, the versions a
track accepts, the files Velopack 1.2.161 names for a row, the native files a
row's publish must hold, which host may pack a row, the arguments of a row's
vpk pack, the delta-base rule and Mach-O detection; (PK1b) the versions
an assembly carries, what a row's publish must hold, and which published files
a package must hold unchanged and which vpk leaves out; and (PK2) a Mac
bundle's Info.plist and the ad hoc signing of a Mac publish.

Every function reads only its arguments (Read-ReleaseMatrix, Read-AssemblyVersions
and Get-PayloadProblems also read the files they are given), changes nothing and
starts nothing. The one exception is Invoke-AdHocSigning, which signs files,
and only through the codesign the caller passes in. A broken rule throws a
message that starts with the rule's name, "Rule '<name>':", and names the input
that broke it.

ManualCertification/Test-PackRules.ps1 checks every function but
Get-ReleaseRunAssets, which ManualCertification/Test-ReleaseAssetVerifier.ps1
checks, with no network and no vpk. The packing script,
.github/scripts/Pack-PaperRoute.ps1, and the release asset verifier,
.github/scripts/Verify-ReleaseAssets.ps1, import it.
#>
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.Reflection.Metadata

# release.yml's tag expression without its "v": three numbers and an optional
# pre-release label. A version with a label is a Preview; one without, Stable.
# Split-ReleaseVersion also refuses a number with a leading zero (01.1.0,
# 1.1.0-rc.01), which release.yml lets through: Semantic Versioning forbids
# it, and Velopack writes the version normalized into its package names, so
# the names the rules give would differ from Velopack's.
$script:VersionPattern = '^(?<numeric>\d+\.\d+\.\d+)(?:-(?<label>[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*))?$'

# No delta from a base below 1.1.0-0, the lowest pre-release of 1.1.0: every
# 1.0.x and WinForms package is refused as a base, every 1.1.0 Preview is not
# (release design 2.6, the critic's S3).
$script:LowestDeltaBase = '1.1.0-0'

$script:Tracks = @('stable', 'preview')
$script:Identities = @('release', 'rehearsal')
$script:Systems = @('Windows', 'Linux', 'macOS')

# On its default channel (DefaultName.GetDefaultChannel) Velopack 1.2.161
# leaves the channel out of the Windows packages' names (win; the Setup keeps
# it) and out of the AppImage's name (linux; the packages keep it), so the
# names Get-ExpectedAssets gives would be wrong; no row may use a system's
# default channel. On macOS (osx) every name keeps the channel; the rule is
# kept there only so that every row has a channel of its own.
$script:DefaultChannels = @{ Windows = 'win'; Linux = 'linux'; macOS = 'osx' }
$script:DefaultChannelEffects = @{
    Windows = "Velopack 1.2.161 leaves the channel out of the packages' names"
    Linux   = "Velopack 1.2.161 leaves the channel out of the AppImage's name"
    macOS   = 'Velopack 1.2.161 keeps the channel in every name, and the rule holds only so that every row has a channel of its own'
}

# The icon each system's pack takes (release design 2.4, step 7).
$script:IconExtensions = @{ Windows = '.ico'; Linux = '.png'; macOS = '.icns' }

# The native files a row's publish must hold (release design 2.5): the runtime
# host and the two drawing libraries everywhere, and Avalonia's native part on
# macOS.
$script:NativeFiles = @{
    Windows = @('coreclr.dll', 'hostfxr.dll', 'libSkiaSharp.dll', 'libHarfBuzzSharp.dll')
    Linux   = @('libcoreclr.so', 'libhostfxr.so', 'libSkiaSharp.so', 'libHarfBuzzSharp.so')
    macOS   = @('libcoreclr.dylib', 'libhostfxr.dylib', 'libSkiaSharp.dylib', 'libHarfBuzzSharp.dylib', 'libAvaloniaNative.dylib')
}

# A Mach-O file's first four bytes: thin (32-bit or 64-bit, either byte order)
# or universal (32-bit or 64-bit offsets, either byte order), as build.yml's
# signing step reads them. Java class files also start with CAFEBABE; a
# published PaperRoute holds none.
$script:MachOMagic = @('FEEDFACE', 'FEEDFACF', 'CEFAEDFE', 'CFFAEDFE', 'CAFEBABE', 'BEBAFECA', 'CAFEBABF', 'BFBAFECA')

# The files vpk 1.2.161 leaves out when it copies a pack folder into a package,
# as its PackageBuilder's pattern says (case ignored), and its pack option
# --exclude by default ('.*\.pdb', vpk.dll; a Windows publish holds the native
# libSkiaSharp.pdb and libHarfBuzzSharp.pdb, which a local pack of win-x64 on
# 2026-12-10 left out); see Test-VpkLeavesOut.
$script:VpkLeavesOut = '.*[\\\/]createdump.*|.*\.vshost\..*|.*\.nupkg$|.*\.pdb'

# How a Mac row is signed (release design 2.5.1): ad hoc (identity "-", no
# certificate), with vpk sealing the finished bundle the way it does by
# default, with codesign --deep: "codesign -s - -f -v --timestamp --options
# runtime --entitlements <vpk's Velopack.entitlements> --deep <bundle>"
# (vpk 1.2.161, OsxPackCommandRunner.cs, lines 127 to 133, and
# OsxBuildTools.cs, lines 19 to 47). --deep signs every file in
# Contents/MacOS again, UpdateMac and every published file, and a file that
# is not Mach-O carries its signature in extended attributes. Never pass vpk
# its option that turns --deep off: CI run 46199767202 did, and codesign
# refused the seal ("code object is not signed at all", in subcomponent
# Contents/MacOS/System.Diagnostics.Contracts.dll), because the publish's
# managed and data files sat unsigned in Contents/MacOS. The test
# EveryMacRowLetsVpkSealWithDeep and the pack rules' Mac case guard this.
$script:MacSigningArguments = @('--signAppIdentity', '-')

# The keys a Mac bundle's Info.plist must hold (release design 4, PK2):
# vpk's own writer's keys (PlistWriter), Apple's CFBundleInfoDictionaryVersion,
# and LSMinimumSystemVersion and NSAppleEventsUsageDescription, which vpk's
# writer leaves out, and NSDocumentsFolderUsageDescription, which macOS shows
# when the app first opens a library under ~/Documents (macOS design, RD (a)).
$script:InfoPlistKeys = @(
    'CFBundleInfoDictionaryVersion', 'CFBundleName', 'CFBundleDisplayName',
    'CFBundleExecutable', 'CFBundleIdentifier', 'CFBundlePackageType', 'CFBundleSignature',
    'CFBundleShortVersionString', 'CFBundleVersion', 'CFBundleIconFile', 'NSPrincipalClass',
    'NSHighResolutionCapable', 'LSApplicationCategoryType', 'NSHumanReadableCopyright',
    'LSMinimumSystemVersion', 'NSAppleEventsUsageDescription', 'NSDocumentsFolderUsageDescription')

function New-RuleError([string] $Rule, [string] $Message) {
    return [InvalidOperationException]::new("Rule '$Rule': $Message")
}

function Get-MatrixText([object] $Object, [string] $Key, [string] $Where) {
    $property = if ($Object -is [Management.Automation.PSCustomObject]) { $Object.PSObject.Properties[$Key] } else { $null }
    if ($null -eq $property -or $property.Value -isnot [string] -or [string]::IsNullOrWhiteSpace($property.Value)) {
        throw (New-RuleError 'matrix shape' "$Where has no text value '$Key'.")
    }
    return $property.Value
}

function Get-MatrixList([object] $Object, [string] $Key, [string] $Where) {
    $property = if ($Object -is [Management.Automation.PSCustomObject]) { $Object.PSObject.Properties[$Key] } else { $null }
    if ($null -eq $property -or $property.Value -isnot [array]) {
        throw (New-RuleError 'matrix shape' "$Where has no list '$Key'.")
    }
    foreach ($item in $property.Value) {
        if ($item -isnot [string] -or [string]::IsNullOrWhiteSpace($item)) {
            throw (New-RuleError 'matrix shape' "$Where has a value in '$Key' that is not text.")
        }
    }
    return $property.Value
}

function Split-ReleaseVersion([string] $Version) {
    if ($Version -cnotmatch $script:VersionPattern) {
        throw (New-RuleError 'version format' "'$Version' is not a version release.yml accepts (three numbers and an optional pre-release label, no 'v').")
    }
    $numeric = [string] $Matches.numeric
    $label = if ($Matches.ContainsKey('label')) { [string] $Matches.label } else { '' }
    foreach ($part in @($numeric -split '\.') + @($label -split '\.')) {
        if ($part -cmatch '^0\d+$') {
            throw (New-RuleError 'version format' "'$Version' has the number '$part' with a leading zero, which Semantic Versioning forbids and Velopack would rewrite.")
        }
    }
    return [pscustomobject] @{
        Numbers = @($numeric -split '\.' | ForEach-Object { [bigint]::Parse($_) })
        Label   = $label
        Numeric = $numeric
    }
}

function Confirm-Choice([string] $Rule, [string] $Name, [string] $Value, [string[]] $Allowed) {
    if ($Value -cnotin $Allowed) {
        throw (New-RuleError $Rule "'$Value' is not a known $Name; known: $($Allowed -join ', ').")
    }
}

<#
.SYNOPSIS
Reads release matrix JSON text and checks that every key the rules read is there.
#>
function ConvertFrom-ReleaseMatrix {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $Json,
        [string] $Source = 'The release matrix'
    )
    try { $matrix = $Json | ConvertFrom-Json -Depth 20 }
    catch { throw (New-RuleError 'matrix shape' "$Source is not JSON: $($_.Exception.Message)") }

    foreach ($key in 'velopack', 'packAuthors', 'program') { [void] (Get-MatrixText $matrix $key $Source) }
    $identities = if ($matrix -is [Management.Automation.PSCustomObject]) { $matrix.PSObject.Properties['identities'] } else { $null }
    if ($null -eq $identities) { throw (New-RuleError 'matrix shape' "$Source has no 'identities'.") }
    foreach ($name in $script:Identities) {
        $identity = $identities.Value.PSObject.Properties[$name]
        if ($null -eq $identity) { throw (New-RuleError 'matrix shape' "$Source has no identity '$name'.") }
        foreach ($key in 'packId', 'title', 'bundleId') { [void] (Get-MatrixText $identity.Value $key "$Source, identity '$name',") }
    }
    $rowsProperty = $matrix.PSObject.Properties['rows']
    if ($null -eq $rowsProperty -or $rowsProperty.Value -isnot [array] -or $rowsProperty.Value.Count -eq 0) {
        throw (New-RuleError 'matrix shape' "$Source has no list 'rows'.")
    }
    $seen = @{}
    foreach ($row in $rowsProperty.Value) {
        $rid = Get-MatrixText $row 'rid' "$Source, a row,"
        foreach ($key in 'runner', 'stable', 'preview', 'download') { [void] (Get-MatrixText $row $key "$Source, row '$rid',") }
        foreach ($key in 'forbidden', 'packArgs') { [void] (Get-MatrixList $row $key "$Source, row '$rid',") }
        if ($seen.ContainsKey($rid)) { throw (New-RuleError 'matrix shape' "$Source lists the row '$rid' twice.") }
        $seen[$rid] = $true
        $previewIdentity = $row.PSObject.Properties['previewIdentity']
        if ($null -ne $previewIdentity) {
            foreach ($key in 'packId', 'title') { [void] (Get-MatrixText $previewIdentity.Value $key "$Source, row '$rid', previewIdentity,") }
            foreach ($name in $script:Identities) {
                $other = $identities.Value.PSObject.Properties[$name].Value
                if ($previewIdentity.Value.packId -ceq $other.packId -or $previewIdentity.Value.title -ceq $other.title) {
                    throw (New-RuleError 'matrix shape' "$Source, row '$rid': its previewIdentity has the $name identity's packId or title; it must install beside that identity, not over it.")
                }
            }
        }
    }
    return $matrix
}

<#
.SYNOPSIS
Reads packaging/release-matrix.json, or the matrix file given, and checks its keys.
#>
function Read-ReleaseMatrix {
    [CmdletBinding()]
    param([string] $Path = (Join-Path $PSScriptRoot '../../packaging/release-matrix.json'))
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw (New-RuleError 'matrix shape' "There is no matrix file at '$Path'.")
    }
    return ConvertFrom-ReleaseMatrix -Json ([IO.File]::ReadAllText($Path)) -Source $Path
}

<#
.SYNOPSIS
The system a runtime identifier builds for: Windows, Linux or macOS.
#>
function Get-ReleaseSystem {
    [CmdletBinding()]
    param([Parameter(Mandatory)] [string] $Rid)
    if ($Rid -cmatch '^win-') { return 'Windows' }
    if ($Rid -cmatch '^linux-') { return 'Linux' }
    if ($Rid -cmatch '^osx-') { return 'macOS' }
    throw (New-RuleError 'known runtime' "'$Rid' is not a Windows, Linux or macOS runtime identifier.")
}

<#
.SYNOPSIS
The system this PowerShell runs on: Windows, Linux or macOS.
#>
function Get-HostSystem {
    [CmdletBinding()]
    param()
    if ($IsWindows) { return 'Windows' }
    if ($IsMacOS) { return 'macOS' }
    if ($IsLinux) { return 'Linux' }
    throw (New-RuleError 'known host' "This host is not Windows, Linux or macOS ($([Runtime.InteropServices.RuntimeInformation]::OSDescription)).")
}

<#
.SYNOPSIS
The matrix's row for a runtime identifier; an unknown runtime throws.
#>
function Get-ReleaseRow {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [object] $Matrix,
        [Parameter(Mandatory)] [string] $Rid
    )
    $row = @($Matrix.rows | Where-Object { $_.rid -ceq $Rid })
    if ($row.Count -ne 1) {
        throw (New-RuleError 'known runtime' "The matrix has no row for '$Rid'; its rows are $(@($Matrix.rows | ForEach-Object rid) -join ', ').")
    }
    return $row[0]
}

<#
.SYNOPSIS
The identity a pack uses: release (the real one) or rehearsal (test packs).

.DESCRIPTION
With -Rid and -Track, a row's previewIdentity replaces the release identity's
packId and title on the Preview track (the bundle id stays the release's): the
Windows Preview of 1.1 installs beside an installed 1.0.x, never over it. The
rehearsal identity and the Stable track are never replaced.
#>
function Get-ReleaseIdentity {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [object] $Matrix,
        [Parameter(Mandatory)] [string] $Identity,
        [string] $Rid,
        [string] $Track
    )
    Confirm-Choice 'known identity' 'identity' $Identity $script:Identities
    $values = $Matrix.identities.PSObject.Properties[$Identity].Value
    if ($Identity -cne 'release' -or -not $Rid -or $Track -cne 'preview') { return $values }
    $row = Get-ReleaseRow -Matrix $Matrix -Rid $Rid
    $previewIdentity = $row.PSObject.Properties['previewIdentity']
    if ($null -eq $previewIdentity) { return $values }
    return [pscustomobject] @{
        packId   = [string] $previewIdentity.Value.packId
        title    = [string] $previewIdentity.Value.title
        bundleId = [string] $values.bundleId
    }
}

<#
.SYNOPSIS
The Velopack channel of a row and a track (stable or preview).
#>
function Get-ReleaseChannel {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [object] $Matrix,
        [Parameter(Mandatory)] [string] $Rid,
        [Parameter(Mandatory)] [string] $Track
    )
    Confirm-Choice 'known track' 'track' $Track $script:Tracks
    $row = Get-ReleaseRow -Matrix $Matrix -Rid $Rid
    return [string] $row.$Track
}

<#
.SYNOPSIS
The track a version belongs to: preview with a pre-release label, stable without.
#>
function Get-ReleaseTrack {
    [CmdletBinding()]
    param([Parameter(Mandatory)] [string] $Version)
    $parts = Split-ReleaseVersion $Version
    if ($parts.Label) { return 'preview' }
    return 'stable'
}

<#
.SYNOPSIS
Throws unless the version has release.yml's form and belongs to the track:
a Stable version has no hyphen, a Preview version has a pre-release label.
#>
function Confirm-ReleaseVersion {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $Version,
        [Parameter(Mandatory)] [string] $Track
    )
    Confirm-Choice 'known track' 'track' $Track $script:Tracks
    $actual = Get-ReleaseTrack -Version $Version
    if ($Track -ceq 'stable' -and $actual -cne 'stable') {
        throw (New-RuleError 'version and track' "A Stable version has no pre-release label (no hyphen), but the stable track got '$Version'.")
    }
    if ($Track -ceq 'preview' -and $actual -cne 'preview') {
        throw (New-RuleError 'version and track' "A Preview version has a pre-release label, but the preview track got '$Version'.")
    }
}

<#
.SYNOPSIS
The four-part numeric version of a version, A.B.C.0, as release.yml's metadata step makes it.
#>
function Get-NumericVersion {
    [CmdletBinding()]
    param([Parameter(Mandatory)] [string] $Version)
    return "$((Split-ReleaseVersion $Version).Numeric).0"
}

<#
.SYNOPSIS
Compares two versions in Semantic Versioning 2.0 order: -1, 0 or 1.
.DESCRIPTION
The three numbers first; then a version with a pre-release label is lower than
the same numbers without one; labels compare identifier by identifier (split at
dots): numbers as numbers, below any identifier with letters, which compare in
ASCII order; a label that runs out first is lower.
#>
function Compare-ReleaseVersion {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $Left,
        [Parameter(Mandatory)] [string] $Right
    )
    $a = Split-ReleaseVersion $Left
    $b = Split-ReleaseVersion $Right
    for ($i = 0; $i -lt 3; $i++) {
        if ($a.Numbers[$i] -ne $b.Numbers[$i]) { return $(if ($a.Numbers[$i] -lt $b.Numbers[$i]) { -1 } else { 1 }) }
    }
    if ($a.Label -ceq $b.Label) { return 0 }
    if (-not $a.Label) { return 1 }
    if (-not $b.Label) { return -1 }
    $x = $a.Label -split '\.'
    $y = $b.Label -split '\.'
    for ($i = 0; $i -lt [Math]::Min($x.Count, $y.Count); $i++) {
        $xNumber = $x[$i] -cmatch '^\d+$'
        $yNumber = $y[$i] -cmatch '^\d+$'
        if ($xNumber -and $yNumber) {
            $order = [bigint]::Compare([bigint]::Parse($x[$i]), [bigint]::Parse($y[$i]))
        } elseif ($xNumber) {
            $order = -1
        } elseif ($yNumber) {
            $order = 1
        } else {
            $order = [string]::CompareOrdinal($x[$i], $y[$i])
        }
        if ($order -ne 0) { return $(if ($order -lt 0) { -1 } else { 1 }) }
    }
    return $(if ($x.Count -lt $y.Count) { -1 } elseif ($x.Count -gt $y.Count) { 1 } else { 0 })
}

<#
.SYNOPSIS
True when a package of this version may be the base of a delta: never below 1.1.0-0.
#>
function Test-DeltaBase {
    [CmdletBinding()]
    param([Parameter(Mandatory)] [string] $BaseVersion)
    return (Compare-ReleaseVersion -Left $BaseVersion -Right $script:LowestDeltaBase) -ge 0
}

<#
.SYNOPSIS
The base a new version's delta starts from: the highest of the given versions
that the delta-base rule allows and that is lower than the new version, or
nothing, in which case the pack makes a full package only.
#>
function Select-DeltaBase {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $Version,
        [Parameter(Mandatory)] [AllowEmptyCollection()] [string[]] $BaseVersion
    )
    [void] (Split-ReleaseVersion $Version)
    $best = $null
    foreach ($candidate in $BaseVersion) {
        if (-not (Test-DeltaBase -BaseVersion $candidate)) { continue }
        if ((Compare-ReleaseVersion -Left $candidate -Right $Version) -ge 0) { continue }
        if ($null -eq $best -or (Compare-ReleaseVersion -Left $candidate -Right $best) -gt 0) { $best = $candidate }
    }
    return $best
}

<#
.SYNOPSIS
The release assets Velopack 1.2.161 uploads for one row, identity, track and
version (the names in its assets.<channel>.json, plus the feed): the row's one
download, the full package, the delta package when there is a base, and
releases.<channel>.json. The output folder also holds assets.<channel>.json
and RELEASES-<channel>, which are not uploaded, and may hold earlier packages
downloaded as delta bases, so compare this list with the uploads, not with a
listing of that folder. Throws when the matrix's download or forbidden
patterns contradict those names.
#>
function Get-ExpectedAssets {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [object] $Matrix,
        [Parameter(Mandatory)] [string] $Rid,
        [Parameter(Mandatory)] [string] $Identity,
        [Parameter(Mandatory)] [string] $Track,
        [Parameter(Mandatory)] [string] $Version,
        [string] $DeltaBase
    )
    Confirm-ReleaseVersion -Version $Version -Track $Track
    $row = Get-ReleaseRow -Matrix $Matrix -Rid $Rid
    $system = Get-ReleaseSystem -Rid $Rid
    $id = (Get-ReleaseIdentity -Matrix $Matrix -Identity $Identity -Rid $Rid -Track $Track).packId
    $channel = Get-ReleaseChannel -Matrix $Matrix -Rid $Rid -Track $Track
    if ($channel -ceq $script:DefaultChannels[$system]) {
        throw (New-RuleError 'channel suffix' "Row '$Rid' uses '$channel', Velopack's default channel on $system, where $($script:DefaultChannelEffects[$system]); no row may use a system's default channel.")
    }
    if ($DeltaBase) {
        if (-not (Test-DeltaBase -BaseVersion $DeltaBase)) {
            throw (New-RuleError 'delta base' "'$DeltaBase' is below $($script:LowestDeltaBase), so it cannot be the base of the delta of '$Version'.")
        }
        if ((Compare-ReleaseVersion -Left $DeltaBase -Right $Version) -ge 0) {
            throw (New-RuleError 'delta base' "'$DeltaBase' is not lower than '$Version', so it cannot be the base of its delta.")
        }
    }

    # Velopack 1.2.161, DefaultName: GetSuggestedSetupName (Windows),
    # GetSuggestedPortableName (an AppImage on Linux, a zip of the .app on
    # macOS) and GetSuggestedReleaseName for the packages.
    $download = switch ($system) {
        'Windows' { "$id-$channel-Setup.exe" }
        'Linux' { "$id-$channel.AppImage" }
        'macOS' { "$id-$channel-Portable.zip" }
    }
    $names = [Collections.Generic.List[string]]::new()
    $names.Add($download)
    $names.Add("$id-$Version-$channel-full.nupkg")
    if ($DeltaBase) { $names.Add("$id-$Version-$channel-delta.nupkg") }
    $names.Add("releases.$channel.json")

    if ($download -cnotlike $row.download) {
        throw (New-RuleError 'download name' "Row '$Rid' says its download is '$($row.download)', but Velopack names it '$download'.")
    }
    foreach ($pattern in @($row.forbidden)) {
        foreach ($name in $names) {
            if ($name -clike $pattern) {
                throw (New-RuleError 'forbidden name' "Row '$Rid' forbids '$pattern', which matches its own file '$name'.")
            }
        }
    }
    return $names.ToArray()
}

<#
.SYNOPSIS
The native files a row's publish must hold (release design 2.5).
#>
function Get-ExpectedNativeFiles {
    [CmdletBinding()]
    param([Parameter(Mandatory)] [string] $Rid)
    return [string[]] $script:NativeFiles[(Get-ReleaseSystem -Rid $Rid)]
}

<#
.SYNOPSIS
Throws when the host cannot pack the row: macOS packages are packed only on a Mac.
#>
function Confirm-PackHost {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $Rid,
        [string] $HostSystem = (Get-HostSystem)
    )
    Confirm-Choice 'known host' 'host system' $HostSystem $script:Systems
    if ((Get-ReleaseSystem -Rid $Rid) -ceq 'macOS' -and $HostSystem -cne 'macOS') {
        throw (New-RuleError 'Mac rows pack on a Mac' "Row '$Rid' is a macOS row, and this host is $HostSystem; vpk packs macOS packages only on a Mac.")
    }
}

<#
.SYNOPSIS
The arguments that follow "vpk pack" for one row, identity, track and version.
.DESCRIPTION
The options of today's release.yml pack line, in its order, with --runtime
added so that no pack guesses its architecture, then the row's own options,
then on macOS the Info.plist (made by ConvertTo-InfoPlist) and the ad hoc
signing options. A Mac row needs -InfoPlist; any other row refuses one.
The bundle id reaches vpk only inside that Info.plist, never as --bundleId:
vpk 1.2.161 refuses the two together ("Cannot use 'bundleId' and 'plist'
options together, please choose one.", OsxBundleOptionsValidator.cs, lines
15 to 17; both Mac runners of CI run 46192094052 stopped there), and given
--plist it copies the file into the bundle as it is (OsxBundleCommandRunner.cs,
lines 75 to 77), so CFBundleIdentifier is the matrix's value filled in by
ConvertTo-InfoPlist.
#>
function Get-PackArguments {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [object] $Matrix,
        [Parameter(Mandatory)] [string] $Rid,
        [Parameter(Mandatory)] [string] $Identity,
        [Parameter(Mandatory)] [string] $Track,
        [Parameter(Mandatory)] [string] $Version,
        [Parameter(Mandatory)] [string] $PackDirectory,
        [Parameter(Mandatory)] [string] $OutputDirectory,
        [Parameter(Mandatory)] [string] $ReleaseNotes,
        [Parameter(Mandatory)] [string] $Icon,
        [string] $InfoPlist
    )
    Confirm-ReleaseVersion -Version $Version -Track $Track
    $row = Get-ReleaseRow -Matrix $Matrix -Rid $Rid
    $system = Get-ReleaseSystem -Rid $Rid
    $identityValues = Get-ReleaseIdentity -Matrix $Matrix -Identity $Identity -Rid $Rid -Track $Track
    $channel = Get-ReleaseChannel -Matrix $Matrix -Rid $Rid -Track $Track
    $iconExtension = [IO.Path]::GetExtension($Icon)
    if ($iconExtension -cne $script:IconExtensions[$system]) {
        throw (New-RuleError 'icon kind' "A $system pack takes a '$($script:IconExtensions[$system])' icon, not '$Icon'.")
    }
    if ($system -ceq 'macOS' -and -not $InfoPlist) {
        throw (New-RuleError 'Info.plist on macOS only' "Row '$Rid' is a macOS row and needs -InfoPlist: vpk's own Info.plist lacks LSMinimumSystemVersion and NSAppleEventsUsageDescription.")
    }
    if ($system -cne 'macOS' -and $InfoPlist) {
        throw (New-RuleError 'Info.plist on macOS only' "Row '$Rid' is a $system row, which has no bundle, but -InfoPlist '$InfoPlist' was given.")
    }
    $mainExe = if ($system -ceq 'Windows') { "$($Matrix.program).exe" } else { [string] $Matrix.program }

    $arguments = [Collections.Generic.List[string]]::new()
    $arguments.AddRange([string[]] @(
            '--packId', $identityValues.packId,
            '--packVersion', $Version,
            '--packDir', $PackDirectory,
            '--mainExe', $mainExe,
            '--packTitle', $identityValues.title,
            '--packAuthors', $Matrix.packAuthors,
            '--icon', $Icon,
            '--releaseNotes', $ReleaseNotes,
            '--channel', $channel,
            '--outputDir', $OutputDirectory,
            '--runtime', $Rid))
    $arguments.AddRange([string[]] @($row.packArgs))
    if ($system -ceq 'macOS') {
        $arguments.AddRange([string[]] @('--plist', $InfoPlist))
        $arguments.AddRange([string[]] $script:MacSigningArguments)
    }
    return $arguments.ToArray()
}

<#
.SYNOPSIS
A Mac row's Info.plist: the template with its placeholders filled in.
.DESCRIPTION
The template (packaging/macos/Info.plist.template) holds every key of the
bundle's Info.plist; the values that differ by identity or version are
placeholders, filled here: {{title}} (the identity's title), {{bundleId}} (the
identity's bundle id, which vpk takes from this list alone; it gets no --bundleId),
{{program}} (the matrix's program, vpk's --mainExe), {{version}} (the full
version), {{shortVersion}} (its three numbers) and {{iconFile}} (the icon's
file name, which vpk copies into Contents/Resources). Each value is escaped
for XML, and the template's comments are dropped. Throws when the row is not a Mac row, when the template holds a
placeholder this function does not fill or leaves one of its placeholders out,
or when the result is not a property list holding every key a bundle needs,
with CFBundleIdentifier the identity's bundle id and CFBundleExecutable the
program.
#>
function ConvertTo-InfoPlist {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $Template,
        [Parameter(Mandatory)] [object] $Matrix,
        [Parameter(Mandatory)] [string] $Rid,
        [Parameter(Mandatory)] [string] $Identity,
        [Parameter(Mandatory)] [string] $Version,
        [Parameter(Mandatory)] [string] $IconFile
    )
    [void] (Get-ReleaseRow -Matrix $Matrix -Rid $Rid)
    $system = Get-ReleaseSystem -Rid $Rid
    if ($system -cne 'macOS') {
        throw (New-RuleError 'Info.plist on macOS only' "Row '$Rid' is a $system row, which has no bundle and no Info.plist.")
    }
    $iconName = [IO.Path]::GetFileName($IconFile)
    if ([IO.Path]::GetExtension($iconName) -cne $script:IconExtensions['macOS']) {
        throw (New-RuleError 'icon kind' "A macOS bundle's CFBundleIconFile is an '.icns' file, not '$IconFile'.")
    }
    $identityValues = Get-ReleaseIdentity -Matrix $Matrix -Identity $Identity -Rid $Rid -Track (Get-ReleaseTrack -Version $Version)
    $values = [ordered] @{
        title        = [string] $identityValues.title
        bundleId     = [string] $identityValues.bundleId
        program      = [string] $Matrix.program
        version      = $Version
        shortVersion = (Split-ReleaseVersion $Version).Numeric
        iconFile     = $iconName
    }

    # The template's comments explain it; the bundle does not carry them.
    $Template = [regex]::Replace($Template, '[ \t]*<!--.*?-->[ \t]*\r?\n?', '', [Text.RegularExpressions.RegexOptions]::Singleline)
    $used = @([regex]::Matches($Template,'\{\{(?<name>[^{}]*)\}\}') | ForEach-Object { $_.Groups['name'].Value } | Select-Object -Unique)
    $unknown = @($used | Where-Object { -not $values.Contains($_) })
    if ($unknown.Count -gt 0) {
        throw (New-RuleError 'Info.plist placeholders' "The template holds {{$($unknown -join '}}, {{')}}, which this function does not fill; it fills {{$(@($values.Keys) -join '}}, {{')}}.")
    }
    $unused = @($values.Keys | Where-Object { $_ -cnotin $used })
    if ($unused.Count -gt 0) {
        throw (New-RuleError 'Info.plist placeholders' "The template leaves out {{$($unused -join '}}, {{')}}, so the bundle would not carry the identity's or the version's value.")
    }
    $text = $Template
    foreach ($name in $values.Keys) {
        $text = $text.Replace("{{$name}}", [Security.SecurityElement]::Escape($values[$name]), [StringComparison]::Ordinal)
    }

    $keys = Read-InfoPlist -Text $text -Source "The Info.plist of row '$Rid'"
    $missing = @($script:InfoPlistKeys | Where-Object { -not $keys.Contains($_) })
    if ($missing.Count -gt 0) {
        throw (New-RuleError 'Info.plist keys' "The Info.plist of row '$Rid' lacks $($missing -join ', ').")
    }
    foreach ($pair in @(@('CFBundleIdentifier', $values.bundleId), @('CFBundleExecutable', $values.program), @('CFBundleIconFile', $iconName))) {
        if ([string] $keys[$pair[0]] -cne $pair[1]) {
            throw (New-RuleError 'Info.plist keys' "The Info.plist of row '$Rid' has $($pair[0]) '$($keys[$pair[0]])', not '$($pair[1])'.")
        }
    }
    return $text
}

<#
.SYNOPSIS
The keys of a property list's top dictionary and their values: text for
<string>, $true or $false for <true/> and <false/>, and the element's name in
angle brackets for any other kind.
.DESCRIPTION
Throws when the text is not XML, its root is not <plist> holding one <dict>, a
key has no value or a key is given twice. The DOCTYPE is read but never
fetched.
#>
function Read-InfoPlist {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $Text,
        [string] $Source = 'The property list'
    )
    $settings = [Xml.XmlReaderSettings]::new()
    $settings.DtdProcessing = [Xml.DtdProcessing]::Ignore
    $settings.XmlResolver = $null
    $document = [Xml.XmlDocument]::new()
    $document.XmlResolver = $null
    $reader = [Xml.XmlReader]::Create([IO.StringReader]::new($Text), $settings)
    try { $document.Load($reader) }
    catch { throw (New-RuleError 'property list' "$Source is not XML: $($_.Exception.Message)") }
    finally { $reader.Dispose() }
    $root = $document.DocumentElement
    $dicts = @(if ($null -ne $root -and $root.Name -ceq 'plist') { $root.ChildNodes | Where-Object { $_ -is [Xml.XmlElement] } })
    if ($dicts.Count -ne 1 -or $dicts[0].Name -cne 'dict') {
        throw (New-RuleError 'property list' "$Source is not a <plist> holding one <dict>.")
    }
    $children = @($dicts[0].ChildNodes | Where-Object { $_ -is [Xml.XmlElement] })
    $keys = [ordered] @{}
    for ($i = 0; $i -lt $children.Count; $i += 2) {
        $key = $children[$i]
        if ($key.Name -cne 'key') { throw (New-RuleError 'property list' "$Source has <$($key.Name)> where a <key> belongs.") }
        $name = $key.InnerText
        if ($i + 1 -ge $children.Count -or $children[$i + 1].Name -ceq 'key') { throw (New-RuleError 'property list' "$Source has no value for the key '$name'.") }
        if ($keys.Contains($name)) { throw (New-RuleError 'property list' "$Source gives the key '$name' twice.") }
        $value = $children[$i + 1]
        $keys[$name] = switch ($value.Name) {
            'string' { $value.InnerText }
            'true' { $true }
            'false' { $false }
            default { "<$($value.Name)>" }
        }
    }
    return $keys
}

<#
.SYNOPSIS
Signs ad hoc every Mach-O file of a folder whose signature is not valid, and
returns what it found and did, file by file (release design 2.5.1, step 1).
.DESCRIPTION
A file is Mach-O by its first four bytes (Test-MachOHeader). For each one, the
codesign the caller passes in is asked "--verify <file>"; a file that fails is
signed with "--force --sign - <file>" and verified again. -Codesign is a
script block that takes the arguments as one string array and returns an
object with ExitCode and Output; the packing script passes the real codesign,
the self-test a stand-in. Returns one object per Mach-O file: Path (from the
folder, with /), Result ('valid' when it already was, 'signed ad hoc' when it
is now) and Said (codesign's words when it signed). Throws, after trying
every file, when one could not be signed so that it verifies, and when the
folder holds no Mach-O file at all (a publish for a Mac always does).
The pack does not rest on it: vpk's seal with codesign --deep -f signs every
file of the bundle again, these ones included. It is kept because it shows,
before the pack, that each Mach-O file of the publish can be signed ad hoc
and verified, and because its count records which files came unsigned.
#>
function Invoke-AdHocSigning {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $Directory,
        [Parameter(Mandatory)] [scriptblock] $Codesign
    )
    if (-not (Test-Path -LiteralPath $Directory -PathType Container)) {
        throw (New-RuleError 'ad hoc signing' "There is no folder '$Directory' to sign.")
    }
    $results = [Collections.Generic.List[object]]::new()
    $failed = [Collections.Generic.List[string]]::new()
    foreach ($file in Get-ChildItem -LiteralPath $Directory -Recurse -File | Sort-Object FullName) {
        if ($file.LinkType) { continue }
        $header = [byte[]]::new(4)
        $stream = [IO.File]::OpenRead($file.FullName)
        try { $count = $stream.Read($header, 0, 4) } finally { $stream.Dispose() }
        if ($count -lt 4 -or -not (Test-MachOHeader -Header $header)) { continue }
        $relative = [IO.Path]::GetRelativePath($Directory, $file.FullName) -replace '\\', '/'
        $before = & $Codesign ([string[]] @('--verify', $file.FullName))
        if ($before.ExitCode -eq 0) {
            $results.Add([pscustomobject] @{ Path = $relative; Result = 'valid'; Said = '' })
            continue
        }
        $signed = & $Codesign ([string[]] @('--force', '--sign', '-', $file.FullName))
        $after = & $Codesign ([string[]] @('--verify', $file.FullName))
        if ($signed.ExitCode -eq 0 -and $after.ExitCode -eq 0) {
            $results.Add([pscustomobject] @{ Path = $relative; Result = 'signed ad hoc'; Said = [string] $signed.Output })
        } else {
            $failed.Add("$relative (codesign --force --sign - ended with $($signed.ExitCode): $($signed.Output); --verify then ended with $($after.ExitCode): $($after.Output))")
        }
    }
    if ($failed.Count -gt 0) {
        throw (New-RuleError 'ad hoc signing' "$($failed.Count) Mach-O file(s) of '$Directory' could not be signed so that they verify: $($failed -join '; ').")
    }
    if ($results.Count -eq 0) {
        throw (New-RuleError 'ad hoc signing' "'$Directory' holds no Mach-O file, so there is nothing a Mac could run.")
    }
    return $results.ToArray()
}

<#
.SYNOPSIS
True when the first four bytes are a Mach-O file's: thin or universal, either byte order.
#>
function Test-MachOHeader {
    [CmdletBinding()]
    param([Parameter(Mandatory)] [AllowEmptyCollection()] [byte[]] $Header)
    if ($Header.Length -lt 4) { return $false }
    return ([BitConverter]::ToString($Header, 0, 4) -replace '-') -cin $script:MachOMagic
}

# The type name of a custom attribute's constructor: a reference to a type of
# another assembly (the usual case), or a type of the assembly itself (as in
# System.Private.CoreLib).
function Get-AttributeTypeName([Reflection.Metadata.MetadataReader] $Reader, [Reflection.Metadata.EntityHandle] $Constructor) {
    if ($Constructor.Kind -eq [Reflection.Metadata.HandleKind]::MemberReference) {
        $parent = $Reader.GetMemberReference([Reflection.Metadata.MemberReferenceHandle] $Constructor).Parent
        if ($parent.Kind -eq [Reflection.Metadata.HandleKind]::TypeReference) {
            return $Reader.GetString($Reader.GetTypeReference([Reflection.Metadata.TypeReferenceHandle] $parent).Name)
        }
    } elseif ($Constructor.Kind -eq [Reflection.Metadata.HandleKind]::MethodDefinition) {
        $type = $Reader.GetMethodDefinition([Reflection.Metadata.MethodDefinitionHandle] $Constructor).GetDeclaringType()
        return $Reader.GetString($Reader.GetTypeDefinition($type).Name)
    }
    return ''
}

# The one string argument of an attribute's value blob (ECMA-335 II.23.3): the
# prolog 01 00, then a compressed length and UTF-8 bytes, or FF for null.
function Read-AttributeText([byte[]] $Blob) {
    if ($Blob.Length -lt 3 -or $Blob[0] -ne 1 -or $Blob[1] -ne 0 -or $Blob[2] -eq 0xFF) { return $null }
    $first = [int] $Blob[2]
    if (($first -band 0x80) -eq 0) { $length = $first; $start = 3 }
    elseif (($first -band 0xC0) -eq 0x80) { $length = (($first -band 0x3F) -shl 8) -bor $Blob[3]; $start = 4 }
    else { $length = (($first -band 0x1F) -shl 24) -bor ([int] $Blob[3] -shl 16) -bor ([int] $Blob[4] -shl 8) -bor $Blob[5]; $start = 6 }
    if ($start + $length -gt $Blob.Length) { return $null }
    return [Text.Encoding]::UTF8.GetString($Blob, $start, $length)
}

<#
.SYNOPSIS
The assembly version, file version and informational version of a .NET
assembly, read from its metadata.
.DESCRIPTION
FileVersionInfo reads a Windows version resource on Windows and the managed
attributes elsewhere; this reads the attributes (AssemblyFileVersion,
AssemblyInformationalVersion) on every system, so a payload check gives one
answer on all three. A file with no .NET metadata throws.
#>
function Read-AssemblyVersions {
    [CmdletBinding()]
    param([Parameter(Mandatory)] [string] $Path)
    $stream = [IO.File]::OpenRead($Path)
    try {
        $pe = [Reflection.PortableExecutable.PEReader]::new($stream)
        try {
            $hasMetadata = $false
            try { $hasMetadata = $pe.HasMetadata } catch [BadImageFormatException] { $hasMetadata = $false }
            if (-not $hasMetadata) { throw (New-RuleError 'managed assembly' "'$Path' is not a .NET assembly (it has no .NET metadata).") }
            $reader = [Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
            $definition = $reader.GetAssemblyDefinition()
            $texts = @{}
            foreach ($handle in $definition.GetCustomAttributes()) {
                $attribute = $reader.GetCustomAttribute($handle)
                $name = Get-AttributeTypeName $reader $attribute.Constructor
                if ($name -cin 'AssemblyFileVersionAttribute', 'AssemblyInformationalVersionAttribute') {
                    $texts[$name] = Read-AttributeText $reader.GetBlobBytes($attribute.Value)
                }
            }
            return [pscustomobject] @{
                AssemblyVersion      = $definition.Version.ToString()
                FileVersion          = $texts['AssemblyFileVersionAttribute']
                InformationalVersion = $texts['AssemblyInformationalVersionAttribute']
            }
        } finally { $pe.Dispose() }
    } finally { $stream.Dispose() }
}

<#
.SYNOPSIS
What a row's publish lacks or carries wrong, as a list of sentences; an empty
list when it holds what a pack needs (release design 2.4, step 3).
.DESCRIPTION
The main program under the matrix's name (PaperRouteTracker, with .exe on
Windows); its assembly, PaperRoute.ViewModels.dll and PaperRoute.Core.dll with
the assembly and file version A.B.C.0 of the version and an informational
version that is the version (with Source Link's "+commit" allowed);
PaperRoute.Platform.dll; no PaperRoute.Desktop.dll, the development name, which
would mean the publish missed the shipped name; and the row's native files.
The four documents through Get-NoticeFileProblems (NT1); the runtime's notices at Stage (Verify-ReleaseAssets.ps1).
#>
function Get-PayloadProblems {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [object] $Matrix,
        [Parameter(Mandatory)] [string] $Rid,
        [Parameter(Mandatory)] [string] $Directory,
        [Parameter(Mandatory)] [string] $Version
    )
    $system = Get-ReleaseSystem -Rid $Rid
    $numeric = Get-NumericVersion -Version $Version
    $program = [string] $Matrix.program
    $problems = [Collections.Generic.List[string]]::new()
    $mainExe = if ($system -ceq 'Windows') { "$program.exe" } else { $program }
    if (-not (Test-Path -LiteralPath (Join-Path $Directory $mainExe) -PathType Leaf)) {
        $problems.Add("The main program '$mainExe' is missing.")
    }
    foreach ($name in "$program.dll", 'PaperRoute.ViewModels.dll', 'PaperRoute.Core.dll') {
        $path = Join-Path $Directory $name
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { $problems.Add("'$name' is missing."); continue }
        try { $versions = Read-AssemblyVersions -Path $path } catch { $problems.Add("'$name' could not be read: $($_.Exception.Message)"); continue }
        if ($versions.AssemblyVersion -cne $numeric) { $problems.Add("'$name' has the assembly version '$($versions.AssemblyVersion)', not '$numeric'.") }
        if ($versions.FileVersion -cne $numeric) { $problems.Add("'$name' has the file version '$($versions.FileVersion)', not '$numeric'.") }
        $informational = [string] $versions.InformationalVersion
        if ($informational -cne $Version -and -not $informational.StartsWith("$Version+", [StringComparison]::Ordinal)) {
            $problems.Add("'$name' has the informational version '$informational', not '$Version'.")
        }
    }
    if (-not (Test-Path -LiteralPath (Join-Path $Directory 'PaperRoute.Platform.dll') -PathType Leaf)) {
        $problems.Add("'PaperRoute.Platform.dll' is missing.")
    }
    if (Test-Path -LiteralPath (Join-Path $Directory 'PaperRoute.Desktop.dll')) {
        $problems.Add("'PaperRoute.Desktop.dll', the development name, is in the publish: it was not published under the shipped name (-p:PaperRouteShipName=true).")
    }
    foreach ($native in Get-ExpectedNativeFiles -Rid $Rid) {
        if (-not (Test-Path -LiteralPath (Join-Path $Directory $native) -PathType Leaf)) { $problems.Add("The native file '$native' is missing.") }
    }

    # == The notice files every publish carries (#437, build 22, NT1) ==
    foreach ($problem in Get-NoticeFileProblems -Directory $Directory) { $problems.Add($problem) }

    return $problems.ToArray()
}

<#
.SYNOPSIS
True when vpk 1.2.161 leaves this published file out of a package.
.DESCRIPTION
When vpk copies the pack folder into a package (the AppImage's usr/bin, a Mac
bundle's Contents/MacOS), it skips every file whose path matches the pattern
its PackageBuilder holds, ".*[\\\/]createdump.*|.*\.vshost\..*|.*\.nupkg$",
compiled with RegexOptions.IgnoreCase | Compiled (read from Velopack.Packaging.dll
1.2.161; LinuxPackCommandRunner copies with that filter on), and every file
its --exclude option matches, by default ".*\.pdb" (vpk.dll 1.2.161). A self-contained
publish holds createdump, the runtime's crash dump tool, so an AppImage never
does. The path is the file's path from the publish folder, with / or \; it is
matched as a path below a folder, as vpk matches the full path.
#>
function Test-VpkLeavesOut {
    [CmdletBinding()]
    param([Parameter(Mandatory)] [string] $RelativePath)
    return [regex]::IsMatch('/' + ($RelativePath -replace '\\', '/').TrimStart('/'), $script:VpkLeavesOut,
        [Text.RegularExpressions.RegexOptions]::IgnoreCase)
}

<#
.SYNOPSIS
How a package's copy of the publish differs from the publish (release design
2.4, step 8).
.DESCRIPTION
Takes two tables of a file's path from its folder (with / or \) to its SHA-256:
the publish, and the folder of the package that holds it (usr/bin of an
AppImage). Every published file that vpk keeps must be in the package with the
same hash; every published file that vpk leaves out (Test-VpkLeavesOut) must be
absent from it. Files only the package has (Velopack's own) are not judged
here. Returns Problems, a list of short notes such as "createdump (missing)",
and LeftOut, the published files vpk left out, in order.
#>
function Compare-PackedPayload {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [AllowEmptyCollection()] [hashtable] $Published,
        [Parameter(Mandatory)] [AllowEmptyCollection()] [hashtable] $Packed
    )
    $publishedByPath = [Collections.Generic.SortedDictionary[string, string]]::new([StringComparer]::Ordinal)
    foreach ($key in $Published.Keys) { $publishedByPath[(([string] $key) -replace '\\', '/')] = [string] $Published[$key] }
    $packedByPath = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
    foreach ($key in $Packed.Keys) { $packedByPath[(([string] $key) -replace '\\', '/')] = [string] $Packed[$key] }
    $problems = [Collections.Generic.List[string]]::new()
    $leftOut = [Collections.Generic.List[string]]::new()
    foreach ($key in $publishedByPath.Keys) {
        $hash = $publishedByPath[$key]
        if (Test-VpkLeavesOut -RelativePath $key) {
            $leftOut.Add($key)
            if ($packedByPath.ContainsKey($key)) { $problems.Add("$key (vpk leaves it out, but the package holds it)") }
        } elseif (-not $packedByPath.ContainsKey($key)) {
            $problems.Add("$key (missing)")
        } elseif ($packedByPath[$key] -ine $hash) {
            $problems.Add("$key (changed)")
        }
    }
    return [pscustomobject] @{ Problems = $problems.ToArray(); LeftOut = $leftOut.ToArray() }
}

<#
.SYNOPSIS
What a Windows row's full package lacks or carries wrong, as a list of
sentences (release design 2.4, step 8, build 22 / PK3).
.DESCRIPTION
The full package is a zip whose lib/app/ folder Setup installs as current\:
it must hold every published file vpk keeps, byte for byte, and none of those
it leaves out (Compare-PackedPayload); the main program; and Velopack's own
files beside them: Squirrel.exe (the copy of Update.exe an update brings with
it) and sq.version, which names the package id and the version. Files only
the package has (the execution stub) are not judged. A local pack of win-x64
with vpk 1.2.161 on 2026-12-10 held exactly that. Returns Problems, LeftOut
(the published files vpk left out) and Kept (how many it kept). Reads the
package and the publish; changes nothing.
#>
function Get-WindowsPackageProblems {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $FullPackage,
        [Parameter(Mandatory)] [string] $PublishDirectory,
        [Parameter(Mandatory)] [string] $PackId,
        [Parameter(Mandatory)] [string] $Version,
        [Parameter(Mandatory)] [string] $MainExe
    )
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $problems = [Collections.Generic.List[string]]::new()
    $published = [hashtable]::new([StringComparer]::Ordinal)
    foreach ($file in Get-ChildItem -LiteralPath $PublishDirectory -Recurse -File) {
        $published[([IO.Path]::GetRelativePath($PublishDirectory, $file.FullName) -replace '\\', '/')] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    $packed = [hashtable]::new([StringComparer]::Ordinal)
    $manifest = $null
    $zip = [IO.Compression.ZipFile]::OpenRead($FullPackage)
    try {
        foreach ($entry in $zip.Entries) {
            $name = $entry.FullName -replace '\\', '/'
            if (-not $name.StartsWith('lib/app/', [StringComparison]::Ordinal) -or $name.EndsWith('/', [StringComparison]::Ordinal)) { continue }
            $relative = $name.Substring('lib/app/'.Length)
            $stream = $entry.Open()
            try {
                $buffer = [IO.MemoryStream]::new()
                $stream.CopyTo($buffer)
                $bytes = $buffer.ToArray()
            } finally { $stream.Dispose() }
            $packed[$relative] = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant()
            if ($relative -ceq 'sq.version') { $manifest = [Text.Encoding]::UTF8.GetString($bytes) }
        }
    } finally { $zip.Dispose() }
    $comparison = Compare-PackedPayload -Published $published -Packed $packed
    if ($comparison.Problems.Count -gt 0) {
        $problems.Add("The full package's lib/app does not hold the publish as vpk packs it: $(@($comparison.Problems | Select-Object -First 10) -join ', ')$(if ($comparison.Problems.Count -gt 10) { ", and $($comparison.Problems.Count - 10) more" }).")
    }
    if (-not $packed.ContainsKey($MainExe)) { $problems.Add("The full package has no lib/app/$MainExe, the program Setup installs as current\$MainExe.") }
    if (-not $packed.ContainsKey('Squirrel.exe')) { $problems.Add("The full package has no lib/app/Squirrel.exe, the copy of Velopack's Update.exe that an update brings.") }
    if ($null -eq $manifest) {
        $problems.Add('The full package has no lib/app/sq.version, so Velopack could not tell what is installed.')
    } else {
        foreach ($text in "<id>$PackId</id>", "<version>$Version</version>") {
            if (-not $manifest.Contains($text, [StringComparison]::Ordinal)) { $problems.Add("The full package's lib/app/sq.version lacks '$text'.") }
        }
    }
    return [pscustomobject] @{
        Problems = $problems.ToArray()
        LeftOut  = $comparison.LeftOut
        Kept     = $published.Count - $comparison.LeftOut.Count
    }
}

<#
.SYNOPSIS
The packing script's steps before its packed start, in order, for a row: the
steps a CI job judges when the packed start is report-only.
.DESCRIPTION
Every row: publish, payload checks, self-check of the publish; a Mac row then
icon, ad hoc signing and Info.plist; every row: pack, packed checks and packed
signature checks. The test WindowsRowTests.TheJudgedStepsAreThePackingScriptsStepsBeforeItsStart
holds the list to the script.
#>
function Get-StepsBeforeThePackedStart {
    [CmdletBinding()]
    param([Parameter(Mandatory)] [string] $Rid)
    $steps = [Collections.Generic.List[string]]::new()
    $steps.AddRange([string[]] @('publish', 'payload checks', 'self-check of the publish'))
    if ((Get-ReleaseSystem -Rid $Rid) -ceq 'macOS') { $steps.AddRange([string[]] @('icon', 'ad hoc signing', 'Info.plist')) }
    $steps.AddRange([string[]] @('pack', 'packed checks', 'packed signature checks'))
    return $steps.ToArray()
}

<#
.SYNOPSIS
The judgement of a row record when the row's packed start is report-only
(the Windows row, build 22 / PK3: its Setup is installed, started and
removed report-only until three green runs).
.DESCRIPTION
Takes the record row-<rid>.json as ConvertFrom-Json reads it, or $null when
the script wrote none. Problems, which fail the job: no record, a record of
another row, or a step before the packed start (Get-StepsBeforeThePackedStart)
that failed or never ran. Notes, which are only reported: the step from the
packed start on that failed, with its message, or a record that does not say
it passed and names no failed step (the script ran out of time in a later
step). Passed is true when there is no problem.
#>
function Get-PackRecordVerdict {
    [CmdletBinding()]
    param(
        [AllowNull()] [object] $Record,
        [Parameter(Mandatory)] [string] $Rid
    )
    $judged = Get-StepsBeforeThePackedStart -Rid $Rid
    $problems = [Collections.Generic.List[string]]::new()
    $notes = [Collections.Generic.List[string]]::new()
    $field = {
        param([object] $Object, [string] $Name)
        if ($Object -isnot [Management.Automation.PSCustomObject]) { return $null }
        $property = $Object.PSObject.Properties[$Name]
        if ($null -eq $property) { return $null }
        return $property.Value
    }
    if ($Record -isnot [Management.Automation.PSCustomObject]) {
        $problems.Add("There is no row record row-$Rid.json: the packing script stopped before it wrote one, so not even its publish is known.")
    } elseif ([string] (& $field $Record 'row') -cne $Rid) {
        $problems.Add("The row record is of the row '$(& $field $Record 'row')', not '$Rid'.")
    } else {
        $checks = & $field $Record 'checks'
        $failedStep = [string] (& $field $Record 'failedStep')
        $failed = @($judged | Where-Object { $null -ne (& $field $checks $_) -and -not ([string] (& $field $checks $_)).StartsWith('passed', [StringComparison]::Ordinal) })
        foreach ($step in $failed) { $problems.Add("The step '$step' $(& $field $checks $step)") }
        if ($failed.Count -eq 0) {
            foreach ($step in @($judged | Where-Object { $null -eq (& $field $checks $_) })) {
                $problems.Add("The step '$step' never ran$(if ($failedStep) { ": the script stopped at '$failedStep'" })$(if (-not $failedStep) { ': the script ended before it' }).")
            }
        }
        if ($problems.Count -eq 0 -and (& $field $Record 'passed') -ne $true) {
            $notes.Add($(if ($failedStep) { "The step '$failedStep' $(& $field $checks $failedStep)" } else { 'The record does not say the row passed, and names no failed step: the script ended inside a step after the packed checks, at its time limit or by a crash.' }))
        }
    }
    return [pscustomobject] @{ Passed = ($problems.Count -eq 0); Problems = $problems.ToArray(); Notes = $notes.ToArray() }
}

# A text value of a row record, or the rule 'row record' broken.
function Get-RecordText([object] $Record, [string] $Key, [string] $Where) {
    $property = if ($Record -is [Management.Automation.PSCustomObject]) { $Record.PSObject.Properties[$Key] } else { $null }
    if ($null -eq $property -or $property.Value -isnot [string] -or [string]::IsNullOrWhiteSpace($property.Value)) {
        throw (New-RuleError 'row record' "$Where has no text value '$Key'.")
    }
    return $property.Value
}

<#
.SYNOPSIS
The assets one release run uploads for every row (build 22 / VF1), read from the
row records the packing script wrote, each record checked against the matrix.
.DESCRIPTION
A record is a row-<rid>.json of .github/scripts/Pack-PaperRoute.ps1, read with
ConvertFrom-Json; its fields are read, not worked out again. The run holds one
passed record for each row of the matrix and for no other, all of one version
and one bundled .NET runtime, all packed with the given identity, each for its
row's channel on the version's track. A row's files, as its record names them,
are its assets: exactly one file like the row's download, none like a pattern
the row forbids, exactly one full package, at most one delta package and the
feed of its channel, and nothing else: the names Get-ExpectedAssets gives, and
the delta package when the record has one. No name is listed twice, in a row
or across rows (case ignored, as on Windows).

The tag is 'v' and the version for packs made in release mode with the
release identity (a tag run, which publishes), or 'rehearsal-<run number>' for
packs made in rehearsal mode whose version is that run's, '<A.B.C>-rehearsal.<n>'
on the Preview track or '<A.B>.<n>' on the Stable one (release design 2.6); the
release name is 'PaperRoute Tracker <tag>', as today's release.yml names a
release.

Returns the version, the track, whether the release is a pre-release, the
bundled runtime's version, the identity's package id, the rows (each with its
runtime identifier, channel, feed, its own package id (a row's previewIdentity
on the Preview track), packages and files; a file with its Name, Bytes and
Sha256) and Names, every row's files in ordinal order.
#>
function Get-ReleaseRunAssets {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [object] $Matrix,
        [Parameter(Mandatory)] [AllowEmptyCollection()] [object[]] $Records,
        [Parameter(Mandatory)] [string] $Identity,
        [Parameter(Mandatory)] [string] $Tag,
        [Parameter(Mandatory)] [string] $ReleaseName
    )
    [void] (Get-ReleaseIdentity -Matrix $Matrix -Identity $Identity)
    $byRow = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::Ordinal)
    foreach ($record in $Records) {
        $rid = Get-RecordText $record 'row' 'A row record'
        [void] (Get-ReleaseRow -Matrix $Matrix -Rid $rid)
        if ($byRow.ContainsKey($rid)) { throw (New-RuleError 'one record per row' "The run has two records for the row '$rid'.") }
        $byRow[$rid] = $record
    }
    foreach ($row in $Matrix.rows) {
        if (-not $byRow.ContainsKey([string] $row.rid)) {
            throw (New-RuleError 'every row' "The run has no record for the row '$($row.rid)', so its channel would be missing from the draft; a release carries every row of the matrix.")
        }
    }

    $version = $null
    $runtime = $null
    $first = $null
    foreach ($row in $Matrix.rows) {
        $rid = [string] $row.rid
        $record = $byRow[$rid]
        $where = "The record of row '$rid'"
        $passed = $record.PSObject.Properties['passed']
        if ($null -eq $passed -or $passed.Value -isnot [bool] -or -not $passed.Value) {
            $failedStep = $record.PSObject.Properties['failedStep']
            $failedText = if ($null -ne $failedStep -and $failedStep.Value) { "'$($failedStep.Value)'" } else { 'none named' }
            throw (New-RuleError 'passed pack' "$where does not say that its pack passed (failed step: $failedText); a release takes only a pack whose every check passed.")
        }
        $rowVersion = Get-RecordText $record 'version' $where
        $bundled = Get-RecordText $record 'bundledRuntime' $where
        $match = [regex]::Match($bundled, '(?:^|,\s*)Microsoft\.NETCore\.App (?<version>[^\s,]+)')
        if (-not $match.Success) { throw (New-RuleError 'row record' "$where names no Microsoft.NETCore.App in its bundled runtime '$bundled'.") }
        if ($null -eq $first) {
            $first = $rid
            $version = $rowVersion
            $runtime = $match.Groups['version'].Value
        } elseif ($rowVersion -cne $version) {
            throw (New-RuleError 'one version' "Row '$rid' has the version '$rowVersion', row '$first' '$version'; every row of a release has one version.")
        } elseif ($match.Groups['version'].Value -cne $runtime) {
            throw (New-RuleError 'one runtime' "Row '$rid' bundles .NET runtime $($match.Groups['version'].Value), row '$first' $runtime; every row of a release bundles one runtime, the one its notices name.")
        }
    }
    $track = Get-ReleaseTrack -Version $version
    # Each row's identity on this track: a row's previewIdentity replaces the
    # release identity's packId and title on the Preview track.
    $packIds = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
    foreach ($row in $Matrix.rows) {
        $rid = [string] $row.rid
        $record = $byRow[$rid]
        $where = "The record of row '$rid'"
        $identityValues = Get-ReleaseIdentity -Matrix $Matrix -Identity $Identity -Rid $rid -Track $track
        $recordIdentity = Get-RecordText $record 'identity' $where
        $packId = Get-RecordText $record 'packId' $where
        $title = Get-RecordText $record 'title' $where
        if ($recordIdentity -cne $Identity -or $packId -cne $identityValues.packId -or $title -cne $identityValues.title) {
            throw (New-RuleError 'identity' "Row '$rid' was packed with the $recordIdentity identity ($packId, '$title'), but this draft is verified as the $Identity identity ($($identityValues.packId), '$($identityValues.title)').")
        }
        $packIds[$rid] = $identityValues.packId
    }

    if ($Tag -cmatch '^v') {
        if ($Tag -cne "v$version") { throw (New-RuleError 'tag' "The tag '$Tag' is not 'v' and the rows' version '$version'.") }
        if ($Identity -cne 'release') { throw (New-RuleError 'tag' "The tag '$Tag' is published, so its packs carry the release identity; this run carries the $Identity identity.") }
        $mode = 'release'
        $modeRule = "the release tag '$Tag' publishes only packs made in release mode"
    } elseif ($Tag -cmatch '^rehearsal-(?<run>[1-9][0-9]*)$') {
        # A rehearsal's version carries its run number (release design 2.6):
        # <A.B.C>-rehearsal.<n> on the Preview track, <A.B>.<n> on the Stable
        # one, so packs of another run are not verified under this run's tag.
        $runNumber = [string] $Matches.run
        $parts = Split-ReleaseVersion $version
        $ofTheRun = if ($track -ceq 'preview') { $parts.Label -ceq "rehearsal.$runNumber" } else { [string] $parts.Numbers[2] -ceq $runNumber }
        if (-not $ofTheRun) {
            $form = if ($track -ceq 'preview') { "<A.B.C>-rehearsal.$runNumber on the Preview track" } else { "<A.B>.$runNumber on the Stable track" }
            throw (New-RuleError 'tag' "The rehearsal tag '$Tag' is run $runNumber, but the rows' version '$version' is not that run's ($form, release design 2.6).")
        }
        $mode = 'rehearsal'
        $modeRule = "the rehearsal tag '$Tag' takes only packs made in rehearsal mode"
    } else {
        throw (New-RuleError 'tag' "'$Tag' is neither a release tag, 'v<version>', nor a rehearsal's, 'rehearsal-<run number>'.")
    }
    foreach ($row in $Matrix.rows) {
        $recordMode = Get-RecordText $byRow[[string] $row.rid] 'mode' "The record of row '$($row.rid)'"
        if ($recordMode -cne $mode) { throw (New-RuleError 'tag' "Row '$($row.rid)' was packed in $recordMode mode, but $modeRule.") }
    }
    if ($ReleaseName -cne "PaperRoute Tracker $Tag") {
        throw (New-RuleError 'release name' "The release name '$ReleaseName' is not 'PaperRoute Tracker $Tag'.")
    }

    $owners = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::OrdinalIgnoreCase)
    $rows = [Collections.Generic.List[object]]::new()
    foreach ($row in $Matrix.rows) {
        $rid = [string] $row.rid
        $record = $byRow[$rid]
        $where = "The record of row '$rid'"
        $channel = Get-ReleaseChannel -Matrix $Matrix -Rid $rid -Track $track
        $recordChannel = Get-RecordText $record 'channel' $where
        if ($recordChannel -cne $channel) {
            throw (New-RuleError 'channel' "Row '$rid' was packed for the channel '$recordChannel', but the matrix gives the row '$channel' on the $track track.")
        }
        $listed = $record.PSObject.Properties['files']
        if ($null -eq $listed -or $listed.Value -isnot [array] -or $listed.Value.Count -eq 0) {
            throw (New-RuleError 'row record' "$where lists no files.")
        }
        $files = [Collections.Generic.List[object]]::new()
        foreach ($file in $listed.Value) {
            $name = Get-RecordText $file 'name' "A file of $($where.Substring(0, 1).ToLowerInvariant() + $where.Substring(1))"
            $bytes = if ($file.PSObject.Properties['bytes']) { $file.bytes } else { $null }
            $sha256 = if ($file.PSObject.Properties['sha256']) { $file.sha256 } else { $null }
            if (($bytes -isnot [int] -and $bytes -isnot [long]) -or $bytes -le 0 -or $sha256 -isnot [string] -or $sha256 -cnotmatch '^[0-9A-Fa-f]{64}$') {
                throw (New-RuleError 'row record' "$where gives '$name' no size above zero or no SHA-256.")
            }
            if ($name -cnotmatch '^[A-Za-z0-9][A-Za-z0-9._-]*$') {
                throw (New-RuleError 'safe name' "Row '$rid' names '$name', which is not a safe asset name.")
            }
            if ($owners.ContainsKey($name)) {
                $other = if ($owners[$name] -ceq $rid) { 'twice' } else { "and row '$($owners[$name])' lists it too" }
                throw (New-RuleError 'unique names' "Row '$rid' lists '$name' $other; every asset of a release has a name of its own (case ignored, as on Windows).")
            }
            $owners[$name] = $rid
            $files.Add([pscustomobject] @{ Name = $name; Bytes = [long] $bytes; Sha256 = $sha256.ToLowerInvariant() })
        }
        $names = @($files | ForEach-Object Name)
        foreach ($name in $names) {
            foreach ($pattern in @($row.forbidden)) {
                if ($name -clike $pattern) { throw (New-RuleError 'forbidden name' "Row '$rid' holds '$name', which the row forbids ('$pattern').") }
            }
        }
        $downloads = @($names | Where-Object { $_ -clike $row.download })
        if ($downloads.Count -ne 1) {
            throw (New-RuleError 'one download' "Row '$rid' has $($downloads.Count) files like '$($row.download)' ($($downloads -join ', ')); its download is exactly one.")
        }
        $fulls = @($names | Where-Object { $_ -clike '*-full.nupkg' })
        if ($fulls.Count -ne 1) {
            throw (New-RuleError 'one full package' "Row '$rid' has $($fulls.Count) full packages ($($fulls -join ', ')); its channel has exactly one.")
        }
        $deltas = @($names | Where-Object { $_ -clike '*-delta.nupkg' })
        if ($deltas.Count -gt 1) {
            throw (New-RuleError 'one delta package' "Row '$rid' has $($deltas.Count) delta packages ($($deltas -join ', ')); its channel has at most one.")
        }
        $feed = "releases.$channel.json"
        $feeds = @($names | Where-Object { $_ -clike 'releases.*.json' })
        if ($feeds.Count -ne 1 -or $feeds[0] -cne $feed) {
            throw (New-RuleError 'feed' "Row '$rid' has the feeds ($($feeds -join ', ')); its one feed is '$feed', its channel's.")
        }
        # Get-ExpectedAssets names a delta package only for a given base,
        # which a row record does not name; the delta the record lists is the
        # full package's name with -delta.
        $expected = @(Get-ExpectedAssets -Matrix $Matrix -Rid $rid -Identity $Identity -Track $track -Version $version)
        if ($deltas.Count -eq 1) { $expected += @($expected | Where-Object { $_ -clike '*-full.nupkg' }) -creplace '-full\.nupkg$', '-delta.nupkg' }
        foreach ($name in $names) {
            if ($name -cnotin $expected) { throw (New-RuleError 'expected assets' "Row '$rid' names '$name', which is not one of the row's assets ($($expected -join ', ')).") }
        }
        foreach ($name in $expected) {
            if ($name -cnotin $names) { throw (New-RuleError 'expected assets' "Row '$rid' lacks '$name', one of the row's assets.") }
        }
        $rows.Add([pscustomobject] @{ Rid = $rid; Channel = $channel; Feed = $feed; PackId = $packIds[$rid]; Packages = @($fulls + $deltas); Files = $files.ToArray() })
    }
    [string[]] $allNames = @($owners.Keys)
    [Array]::Sort($allNames, [StringComparer]::Ordinal)
    return [pscustomobject] @{
        Version        = $version
        Track          = $track
        Prerelease     = $track -ceq 'preview'
        RuntimeVersion = $runtime
        PackId         = (Get-ReleaseIdentity -Matrix $Matrix -Identity $Identity).packId
        Rows           = $rows.ToArray()
        Names          = $allNames
    }
}

# == The release's jobs after the build job (#437, RW2B): their functions above Export-ModuleMember ==

# The four functions below serve release.yml's build and release jobs.
# ManualCertification/Test-ReleaseAssetVerifier.ps1 checks them, as it checks
# Get-ReleaseRunAssets; Test-PackRules.ps1 does not.

<#
.SYNOPSIS
The arguments of the release job's vpk upload github for one row (release
design 2.6): never published (--publish false), the first row into a new
draft (--merge false), every other row into that draft (--merge true), each
under the tag and the release name from prepare, on the row's own channel.
.DESCRIPTION
The caller runs "dnx vpk --version <the matrix's velopack> upload github <these>
--token <token>". The tag is a release tag, v<version>, or a rehearsal's,
rehearsal-<run number>, and the release name is "PaperRoute Tracker <tag>".
#>
function Get-VpkUploadArguments {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [object] $Matrix,
        [Parameter(Mandatory)] [string] $Rid,
        [Parameter(Mandatory)] [string] $Track,
        [Parameter(Mandatory)] [string] $Repository,
        [Parameter(Mandatory)] [string] $OutputDirectory,
        [Parameter(Mandatory)] [string] $Tag,
        [Parameter(Mandatory)] [string] $ReleaseName,
        [Parameter(Mandatory)] [string] $Commit,
        [switch] $First
    )
    if ($Repository -cnotmatch '^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$') {
        throw (New-RuleError 'repository' "'$Repository' is not an owner/name repository.")
    }
    if ($Tag -cnotmatch '^(?:v\d+\.\d+\.\d+(?:-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?|rehearsal-[1-9][0-9]*)$') {
        throw (New-RuleError 'tag' "'$Tag' is neither a release tag, 'v<version>', nor a rehearsal's, 'rehearsal-<run number>'.")
    }
    if ($ReleaseName -cne "PaperRoute Tracker $Tag") {
        throw (New-RuleError 'release name' "The release name '$ReleaseName' is not 'PaperRoute Tracker $Tag'.")
    }
    if ($Commit -cnotmatch '^[0-9a-f]{40}$') {
        throw (New-RuleError 'commit' "'$Commit' is not a full commit id.")
    }
    $channel = Get-ReleaseChannel -Matrix $Matrix -Rid $Rid -Track $Track
    $merge = if ($First) { 'false' } else { 'true' }
    $arguments = @('--repoUrl', "https://github.com/$Repository", '--channel', $channel,
        '--outputDir', $OutputDirectory, '--publish', 'false')
    if ($Track -ceq 'preview') { $arguments += @('--pre', 'true') }
    return [string[]] ($arguments + @('--merge', $merge, '--releaseName', $ReleaseName, '--tag', $Tag, '--targetCommitish', $Commit))
}

<#
.SYNOPSIS
Of the file names of a release, the full packages a row's pack may take as
delta bases: the identity's package id on the row's channel, a version lower
than the run's and not below 1.1.0-0 (Test-DeltaBase).
.DESCRIPTION
Everything else is dropped: the feed and the other files, a package of another
id (the Windows Preview's id beside the release id) or of another channel, a
delta package, a 1.0.x or WinForms base, and a version not lower than the
run's. Returns the names to keep, in ordinal order (call it inside @()); none
means a full package only.
#>
function Select-DeltaBaseName {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [object] $Matrix,
        [Parameter(Mandatory)] [string] $Rid,
        [Parameter(Mandatory)] [string] $Identity,
        [Parameter(Mandatory)] [string] $Track,
        [Parameter(Mandatory)] [string] $Version,
        [Parameter(Mandatory)] [AllowEmptyCollection()] [string[]] $FileName
    )
    Confirm-ReleaseVersion -Version $Version -Track $Track
    $packId = (Get-ReleaseIdentity -Matrix $Matrix -Identity $Identity -Rid $Rid -Track $Track).packId
    $channel = Get-ReleaseChannel -Matrix $Matrix -Rid $Rid -Track $Track
    $prefix = "$packId-"
    $suffix = "-$channel-full.nupkg"
    $kept = [Collections.Generic.List[string]]::new()
    foreach ($name in $FileName) {
        if ($name.Length -le $prefix.Length + $suffix.Length -or
            -not $name.StartsWith($prefix, [StringComparison]::Ordinal) -or -not $name.EndsWith($suffix, [StringComparison]::Ordinal)) { continue }
        $baseVersion = $name.Substring($prefix.Length, $name.Length - $prefix.Length - $suffix.Length)
        try {
            $allowed = (Test-DeltaBase -BaseVersion $baseVersion) -and (Compare-ReleaseVersion -Left $baseVersion -Right $Version) -lt 0
        } catch {
            $allowed = $false
        }
        if ($allowed) { $kept.Add($name) }
    }
    [string[]] $names = $kept.ToArray()
    [Array]::Sort($names, [StringComparer]::Ordinal)
    return $names
}

<#
.SYNOPSIS
The published full package the next delta of a row starts from, or nothing when
its channel has no earlier one: the newest that Select-DeltaBaseName allows,
from GitHub's list of releases.
.DESCRIPTION
Release is that list, every page of it, as release.yml's build job reads it. A
draft's packages are never taken. The package is one of the release identity on
the row's own channel, which the matrix gives, also in a rehearsal-identity
run, which only tries the download. Returns the release's Tag, the package's
Name and Version, and the Sha256 GitHub gives for it (empty when it gives none).
#>
function Get-PublishedDeltaBase {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [object] $Matrix,
        [Parameter(Mandatory)] [string] $Rid,
        [Parameter(Mandatory)] [string] $Track,
        [Parameter(Mandatory)] [string] $Version,
        [Parameter(Mandatory)] [AllowEmptyCollection()] [object[]] $Release
    )
    $before = (Get-ReleaseIdentity -Matrix $Matrix -Identity release -Rid $Rid -Track $Track).packId + '-'
    $after = "-$(Get-ReleaseChannel -Matrix $Matrix -Rid $Rid -Track $Track)-full.nupkg"
    $best = $null
    foreach ($item in $Release) {
        if ($null -eq $item -or [bool] $item.draft) { continue }
        [string[]] $names = @($item.assets | Where-Object { $null -ne $_ } | ForEach-Object { [string] $_.name })
        foreach ($name in @(Select-DeltaBaseName -Matrix $Matrix -Rid $Rid -Identity release -Track $Track -Version $Version -FileName $names)) {
            $found = $name.Substring($before.Length, $name.Length - $before.Length - $after.Length)
            if ($null -ne $best -and (Compare-ReleaseVersion -Left $found -Right $best.Version) -le 0) { continue }
            $asset = @($item.assets | Where-Object { [string] $_.name -ceq $name })[0]
            $digest = if ($asset.PSObject.Properties['digest']) { [string] $asset.digest } else { '' }
            $best = [pscustomobject] @{
                Tag = [string] $item.tag_name; Name = $name; Version = $found
                Sha256 = $(if ($digest -cmatch '^sha256:([0-9a-fA-F]{64})$') { $Matches[1] } else { '' })
            }
        }
    }
    return $best
}

<#
.SYNOPSIS
The id of the one draft that carries the tag, from GitHub's list of releases
(release design 2.6, the critic's S11).
.DESCRIPTION
The release job reads it right after the first upload, by the unique
v<version> or rehearsal-<run number> tag, and again after every upload, when
it must be the same id. Throws unless exactly one release carries the tag and
it is a draft.
#>
function Get-DraftId {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [AllowEmptyCollection()] [object[]] $Release,
        [Parameter(Mandatory)] [string] $Tag
    )
    $carrying = @($Release | Where-Object { $null -ne $_ -and [string] $_.tag_name -ceq $Tag })
    if ($carrying.Count -ne 1) {
        $ids = @($carrying | ForEach-Object { [string] $_.id }) -join ', '
        throw (New-RuleError 'one draft' "$($carrying.Count) releases carry the tag '$Tag'$(if ($ids) { " ($ids)" }); a run uploads into exactly one draft.")
    }
    if (-not [bool] $carrying[0].draft) {
        throw (New-RuleError 'one draft' "The release that carries the tag '$Tag' ($($carrying[0].id)) is not a draft; the run uploads only into its own draft.")
    }
    $id = [long] $carrying[0].id
    if ($id -le 0) { throw (New-RuleError 'one draft' "The draft that carries the tag '$Tag' has no id.") }
    return $id
}

# == The notice files (#437, build 22, NT1): their functions above Export-ModuleMember ==

# The four documents every publish carries beside the program, by their path
# in the publish: the Desktop project copies them there (NT1), as
# ManuscriptPipeline.vbproj does for the Windows Forms app.
$script:NoticeFiles = @('LICENSE.txt', 'NOTICE.md', 'THIRD-PARTY-NOTICES.txt', 'docs/USER_GUIDE.md')

<#
.SYNOPSIS
What a publish lacks of the four documents, or carries changed, as a list of
sentences; an empty list when it holds them all (release design NT1).
.DESCRIPTION
LICENSE.txt, NOTICE.md, THIRD-PARTY-NOTICES.txt and docs/USER_GUIDE.md must
each be in the folder and not be empty. Given -RepositoryRoot, each must also
hold the same bytes as the repository's own copy. Get-PayloadProblems calls it
without, so a row's payload check reads only the publish.
#>
function Get-NoticeFileProblems {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $Directory,
        [string] $RepositoryRoot
    )
    $problems = [Collections.Generic.List[string]]::new()
    foreach ($name in $script:NoticeFiles) {
        $path = Join-Path $Directory $name
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { $problems.Add("The document '$name' is missing."); continue }
        $bytes = [IO.File]::ReadAllBytes($path)
        if ($bytes.Length -eq 0) { $problems.Add("The document '$name' is empty."); continue }
        if ($RepositoryRoot) {
            $source = Join-Path $RepositoryRoot $name
            if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { $problems.Add("The repository has no '$name' to compare with."); continue }
            if (-not [Linq.Enumerable]::SequenceEqual([byte[]] $bytes, [byte[]] [IO.File]::ReadAllBytes($source))) {
                $problems.Add("The document '$name' differs from the repository's.")
            }
        }
    }
    return $problems.ToArray()
}

Export-ModuleMember -Function @(
    'ConvertFrom-ReleaseMatrix', 'Read-ReleaseMatrix',
    'Get-ReleaseSystem', 'Get-HostSystem', 'Get-ReleaseRow', 'Get-ReleaseIdentity', 'Get-ReleaseChannel',
    'Get-ReleaseTrack', 'Confirm-ReleaseVersion', 'Get-NumericVersion', 'Compare-ReleaseVersion',
    'Test-DeltaBase', 'Select-DeltaBase',
    'Get-ExpectedAssets', 'Get-ExpectedNativeFiles',
    'Confirm-PackHost', 'Get-PackArguments',
    'Test-MachOHeader',
    'Read-AssemblyVersions', 'Get-PayloadProblems',
    'Test-VpkLeavesOut', 'Compare-PackedPayload', 'Get-WindowsPackageProblems',
    'Get-StepsBeforeThePackedStart', 'Get-PackRecordVerdict',
    'Get-ReleaseRunAssets',
    'ConvertTo-InfoPlist', 'Read-InfoPlist', 'Invoke-AdHocSigning'

    # == The release's jobs after the build job (#437, RW2B): their functions, on lines of their own ==
    'Get-VpkUploadArguments', 'Select-DeltaBaseName', 'Get-PublishedDeltaBase', 'Get-DraftId'

    # == The notice files (#437, build 22, NT1): their functions, on lines of their own ==
    'Get-NoticeFileProblems'
)
