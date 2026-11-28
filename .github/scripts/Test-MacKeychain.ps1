# Shows PaperRoute's macOS key store on a real keychain, in a CI step of the
# macOS job (start-up design 2.7, pull request K3; report-only, as the whole
# job is). The runner's login keychain is never touched: the step makes a
# keychain of its own with a password generated here (masked in the log and
# never printed), makes it the user's default and only keychain for the step,
# runs MacKeychainRunnerTests (the design's three keychain tests, which refuse
# to run unless the default keychain is this one), then puts the default
# keychain and the search list back and deletes its keychain.
#
# The tests write one line per call to the Security framework into a record,
# with its status code: a store (SecItemAdd), a read back
# (SecItemCopyMatching), an overwrite (SecItemAdd ending with
# errSecDuplicateItem, then SecItemUpdate), a delete (SecItemDelete) and a
# "not found" (SecItemCopyMatching ending with errSecItemNotFound). The record
# is printed. The step fails, never skips, unless all three tests ran and
# passed and the record holds each of the five calls with the status code it
# must have. Test values are made-up strings and random keys, printed only by
# their length.
#
# -Judge checks a results file and a record that already exist and changes
# nothing, so the verdict can be tried anywhere.
#
# Run by hand only on a test Mac, never on a Mac someone uses. While it runs,
# the step's keychain is the account's default and only keychain: quit every
# other program first, since an item any program adds meanwhile lands in the
# step's keychain and is deleted with it. If a run is cut off before it ends
# (the terminal closed, the process killed), the login keychain stays off the
# search list; the script prints the two commands that put it back before it
# switches, and on a usual Mac they are:
#   security list-keychains -d user -s ~/Library/Keychains/login.keychain-db
#   security default-keychain -d user -s ~/Library/Keychains/login.keychain-db
# Pass folders under the home folder, for example
#   -Out "$HOME/k3-out" -KeychainFolder "$HOME/k3-keychain"
# (relative paths and a leading ~ are made full here before any tool sees them).
param(
    [Parameter(Mandatory)] [string] $Out,
    # Where the step's keychain file is made: inside the workspace, outside
    # the uploaded results.
    [string] $KeychainFolder,
    [string] $Machine = $env:MACHINE,
    [switch] $Judge,
    [string] $Trx,
    [string] $Record
)

$ErrorActionPreference = 'Continue'

# Each folder or file as a full path, once, before any is used: PowerShell
# resolves a relative path or a leading ~ itself, but the security tool,
# dotnet test and the tests (through the two environment variables) would
# take it as it was typed.
function Resolve-FullPath([string] $Path) {
    if (-not $Path) { return $Path }
    return $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
}
$Out = Resolve-FullPath $Out
$KeychainFolder = Resolve-FullPath $KeychainFolder
$Trx = Resolve-FullPath $Trx
$Record = Resolve-FullPath $Record

$expectedTests = 'TheKeychainKeepsAndReturnsTheMasterKey', 'AMissingItemIsNotFound', 'ADuplicateAddReadsBackTheStoredKey'
$expectedCalls = [ordered]@{
    'store'     = ': store: SecItemAdd status 0 \(errSecSuccess\)'
    'read back' = ': read back: SecItemCopyMatching status 0 \(errSecSuccess\)'
    'overwrite' = ': overwrite: SecItemAdd status -25299 \(errSecDuplicateItem\)[^)]* then SecItemUpdate status 0 \(errSecSuccess\)'
    'delete'    = ': delete: SecItemDelete status 0 \(errSecSuccess\)'
    'not found' = ': not found: SecItemCopyMatching status -25300 \(errSecItemNotFound\)'
}

# What is wrong with a run, as sentences; none when it worked.
function Get-KeychainProblems([string] $TrxPath, [string] $RecordPath) {
    $problems = [System.Collections.Generic.List[string]]::new()
    if (-not $TrxPath -or -not (Test-Path -LiteralPath $TrxPath -PathType Leaf)) {
        $problems.Add("No test results file at '$TrxPath': the keychain tests did not run.")
    }
    else {
        $trx = [xml]::new()
        $trx.XmlResolver = $null
        $trx.Load($TrxPath)
        $results = @($trx.SelectNodes('//*[local-name()="UnitTestResult"]'))
        foreach ($name in $expectedTests) {
            $result = @($results | Where-Object { $_.GetAttribute('testName') -eq $name })
            if ($result.Count -eq 0) { $problems.Add("The test $name did not run.") }
            elseif ($result[0].GetAttribute('outcome') -ne 'Passed') { $problems.Add("The test $name ended $($result[0].GetAttribute('outcome')), not Passed.") }
        }
        $others = @($results | ForEach-Object { $_.GetAttribute('testName') } | Where-Object { $_ -notin $expectedTests })
        if ($others.Count -gt 0) { $problems.Add("Tests this step does not know ran: $($others -join ', ').") }
    }

    if (-not $RecordPath -or -not (Test-Path -LiteralPath $RecordPath -PathType Leaf)) {
        $problems.Add("No record of the keychain calls at '$RecordPath'.")
    }
    else {
        $lines = @(Get-Content -LiteralPath $RecordPath)
        foreach ($call in $expectedCalls.Keys) {
            if (-not @($lines | Where-Object { $_ -match $expectedCalls[$call] }).Count) {
                $mustRead = ($expectedCalls[$call] -replace '\[\^\)\]\*', ', N bytes' -replace '\\', '').TrimStart(': ')
                $problems.Add("No $call call with the status code it must have was recorded (it must read: $mustRead).")
            }
        }
    }

    return , $problems
}

function Show-Record([string] $RecordPath) {
    if ($RecordPath -and (Test-Path -LiteralPath $RecordPath -PathType Leaf)) {
        Write-Host "The keychain calls, as the tests recorded them ($RecordPath):"
        Get-Content -LiteralPath $RecordPath | ForEach-Object { Write-Host "  $_" }
    }
}

if ($Judge) {
    Show-Record $Record
    $problems = Get-KeychainProblems $Trx $Record
    if ($problems.Count -eq 0) { Write-Host 'Verdict: worked.'; exit 0 }
    $problems | ForEach-Object { Write-Host "Verdict: did not work: $_" }
    exit 1
}

if (-not $KeychainFolder) { throw '-KeychainFolder is required unless -Judge is given.' }

function Get-Paths([string[]] $Lines) {
    @($Lines | ForEach-Object { "$_".Trim().Trim('"') } | Where-Object { $_ })
}

New-Item -ItemType Directory -Force -Path $Out, $KeychainFolder | Out-Null
$results = Join-Path $Out 'tests'
$trxPath = Join-Path $results 'MacKeychain.trx'
$recordPath = Join-Path $Out 'keychain-calls.txt'
Remove-Item -LiteralPath $trxPath, $recordPath -Force -ErrorAction SilentlyContinue

Write-Host "macOS: $((& sw_vers 2>&1 | ForEach-Object { "$_".Trim() }) -join '; ')"
Write-Host "The security tool: $((Get-Command security -ErrorAction SilentlyContinue).Source)"
Write-Host ".NET SDK: $(& dotnet --version 2>&1)"

$problems = [System.Collections.Generic.List[string]]::new()
$before = @(Get-Paths (& security default-keychain -d user 2>&1)) | Select-Object -First 1
$beforeList = @(Get-Paths (& security list-keychains -d user 2>&1))
Write-Host "Before the step: the default keychain is '$before'; the search list is: $($beforeList -join ', ')."
Write-Host "If this run is cut off before it ends, these two commands put them back: security list-keychains -d user -s $(($beforeList | ForEach-Object { "'$_'" }) -join ' ') and security default-keychain -d user -s '$before'"

$password = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
Write-Host "::add-mask::$password"
$keychainBase = Join-Path $KeychainFolder 'paperroute-k3-step.keychain'
$keychain = $null
$switched = $false
$testExit = $null
try {
    & security create-keychain -p $password $keychainBase
    if ($LASTEXITCODE -ne 0) { throw "security create-keychain failed with exit code $LASTEXITCODE." }
    $keychain = @("$keychainBase-db", $keychainBase | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf }) | Select-Object -First 1
    if (-not $keychain) { throw "security create-keychain made no file at $keychainBase or $keychainBase-db." }
    Write-Host "Made the step's keychain: $keychain ($((Get-Item -LiteralPath $keychain).Length) bytes)."

    # No automatic lock during the step, then unlocked with its password.
    & security set-keychain-settings $keychain
    if ($LASTEXITCODE -ne 0) { throw "security set-keychain-settings failed with exit code $LASTEXITCODE." }
    & security unlock-keychain -p $password $keychain
    if ($LASTEXITCODE -ne 0) { throw "security unlock-keychain failed with exit code $LASTEXITCODE." }

    $switched = $true
    & security list-keychains -d user -s $keychain
    if ($LASTEXITCODE -ne 0) { throw "security list-keychains -s failed with exit code $LASTEXITCODE." }
    & security default-keychain -d user -s $keychain
    if ($LASTEXITCODE -ne 0) { throw "security default-keychain -s failed with exit code $LASTEXITCODE." }
    $now = @(Get-Paths (& security default-keychain -d user 2>&1)) | Select-Object -First 1
    $nowList = @(Get-Paths (& security list-keychains -d user 2>&1))
    Write-Host "For the step: the default keychain is '$now'; the search list is: $($nowList -join ', ')."
    if ($now -ne $keychain -or $nowList.Count -ne 1 -or $nowList[0] -ne $keychain) {
        throw "The step's keychain is not the default and only keychain, so the tests were not run."
    }

    $env:PAPERROUTE_TEST_KEYCHAIN = $keychain
    $env:PAPERROUTE_KEYCHAIN_RECORD = $recordPath
    $project = Join-Path $PSScriptRoot '../../PaperRoute.Desktop.Tests/PaperRoute.Desktop.Tests.csproj'
    & dotnet test $project --configuration Release --no-build --blame-hang-timeout 3m `
        --filter 'FullyQualifiedName~PaperRoute.Desktop.Tests.Keys.MacKeychainRunnerTests' `
        --logger 'trx;LogFileName=MacKeychain.trx' --results-directory $results
    $testExit = $LASTEXITCODE
    Write-Host "dotnet test ended with exit code $testExit."
}
catch {
    $problems.Add($_.Exception.Message)
}
finally {
    Remove-Item Env:PAPERROUTE_TEST_KEYCHAIN, Env:PAPERROUTE_KEYCHAIN_RECORD -ErrorAction SilentlyContinue
    if ($switched) {
        if ($before) { & security default-keychain -d user -s $before }
        if ($beforeList.Count -gt 0) { & security list-keychains -d user -s @beforeList }
    }
    if ($keychain) { & security delete-keychain $keychain }
    $after = @(Get-Paths (& security default-keychain -d user 2>&1)) | Select-Object -First 1
    $afterList = @(Get-Paths (& security list-keychains -d user 2>&1))
    $gone = -not ($keychain -and (Test-Path -LiteralPath $keychain))
    Write-Host "After the step: the default keychain is '$after'; the search list is: $($afterList -join ', '); the step's keychain file is gone: $gone."
    if ($after -ne $before -or ($afterList -join '|') -ne ($beforeList -join '|')) { $problems.Add('The default keychain or the search list was not put back as it was.') }
    if (-not $gone) { $problems.Add("The step's keychain $keychain was not deleted.") }
}

Show-Record $recordPath
if ($null -ne $testExit -and $testExit -ne 0) { $problems.Add("dotnet test ended with exit code $testExit.") }
if ($null -ne $testExit) { (Get-KeychainProblems $trxPath $recordPath) | ForEach-Object { $problems.Add($_) } }

$line = if ($problems.Count -eq 0) {
    "Keychain on macOS ($Machine): worked. The three keychain tests passed in a keychain made for the step, and store, read back, overwrite, delete and not found each ended with the status code it must have (keychain-calls.txt)."
}
else {
    "Keychain on macOS ($Machine): did not work. $($problems -join ' ')"
}
$line | Set-Content -LiteralPath (Join-Path $Out 'keychain.md') -Encoding utf8
if ($env:GITHUB_STEP_SUMMARY) { $line | Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Encoding utf8 }
Write-Host $line
if ($problems.Count -gt 0) {
    foreach ($problem in $problems) { "::warning title=Keychain on macOS ($Machine, report-only)::$problem" }
    exit 1
}
exit 0
