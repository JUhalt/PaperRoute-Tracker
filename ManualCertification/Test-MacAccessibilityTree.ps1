#requires -Version 7.2
<#
.SYNOPSIS
Test what can be tested away from a Mac of the Board's accessibility tree that
the macOS CI jobs read and judge (#478).
.EXAMPLE
pwsh -NoProfile -File .\ManualCertification\Test-MacAccessibilityTree.ps1
.NOTES
Builds nothing and opens no window. It dot-sources
.github/scripts/MacAccessibilityTree.ps1 and checks the reading of the
script's lines, the text tree, and the judge: a tree as the change of #478
should give passes every check, and trees as #478 found them on a real Mac
(the Board's view of role "unknown", the shelf tabs as table rows, "Board" as
plain text, a card with a list and "+0" inside, "Avalonia Application") each
fail the check that holds them, for the reason given. The application menu's
keys are judged the same way: the menu the change should give passes, and
the menu as a hands-on check of the Preview read it (Settings... with no key,
Hide Others Option-Command-Q) fails, as a Quit changed would. It also reads as text
the tree script, Read-TrialAccessibilityOnMac.ps1, build.yml and the
checked-in tree of the headless tests: the ids the judge looks for are there,
the script's waits fit inside its workflow step's limit, the step only
reports, and the Windows Build job runs this script. Only a CI run on a Mac
shows the tree itself. -ReadScript and -Workflow take other files, to show
that the text checks fail on a bad copy.
#>
[CmdletBinding()]
param(
    [string] $ReadScript,
    [string] $Workflow
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not $ReadScript) { $ReadScript = Join-Path $repoRoot '.github/scripts/Read-TrialAccessibilityOnMac.ps1' }
if (-not $Workflow) { $Workflow = Join-Path $repoRoot '.github/workflows/build.yml' }
. (Join-Path $repoRoot '.github/scripts/MacWindowEvidence.ps1')
. (Join-Path $repoRoot '.github/scripts/MacAccessibilityTree.ps1')
$results = [Collections.Generic.List[object]]::new()
Write-Host "PowerShell $($PSVersionTable.PSVersion) on $([Runtime.InteropServices.RuntimeInformation]::OSDescription); the CI script: $ReadScript; the workflow: $Workflow"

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

# --- canned trees, as the tree script writes them
$product = 'PaperRoute Tracker'
$key = 'Card.0f8b6a52-58f8-4b8e-9d55-2f4a1c7e0b11.0'
$cardTitle = 'Example: retrieval practice in an introductory statistics course'
function E([int] $Depth, [string] $Role, [string] $Subrole = '', [string] $RoleDescription = '', [string] $Title = '', [string] $Value = '', [string] $Id = '', [string] $Selected = '') {
    "element`t$Depth`t$Role`t$Subrole`t$RoleDescription`t$Title`t$Title`t`t$Value`t$Selected`t$Id"
}
# An item of the application menu, "" for a separator, as macOS gives it.
function M([string] $Name, [string] $Key = '', [string] $Modifiers = '0') {
    "menuitem`t$product`t$Name`t$Key`t$Modifiers"
}

# The window as the change of #478 should give it on macOS, and the
# application menu as AppMenu.cs should give it.
function Get-GoodTree {
    @(
        "application`tPaperRoute.Desktop`t$product"
        M 'About PaperRoute Tracker'
        M ''
        M 'Settings...' ',' '0'
        M ''
        M 'Services'
        M ''
        M 'Hide PaperRoute Tracker' 'H' '0'
        M 'Hide Others' 'H' '2'
        M 'Show All'
        M ''
        M 'Quit' 'Q' '0'
        E 0 'AXWindow' 'AXStandardWindow' 'standard window' 'PaperRoute Tracker - Example Library'
        E 1 'AXGroup' 'AXUnknown' 'group' 'WindowChrome' '' 'AvaloniaWindowChrome'
        E 1 'AXGroup' 'AXUnknown' 'group'
        E 2 'AXGroup' 'AXUnknown' 'group' '' '' 'PageHost'
        E 3 'AXGroup' 'AXUnknown' 'group' '' '' 'BoardView'
        E 4 'AXGroup' 'AXUnknown' 'group' '' '' 'BoardBody'
        E 5 'AXGroup' 'AXUnknown' 'group' '' '' 'Header'
        E 6 'AXHeading' 'AXUnknown' 'heading' 'Board' '1' 'PageTitle'
        E 5 'AXGroup' 'AXUnknown' 'group' '' '' 'ShelfBar'
        E 6 'AXTabGroup' 'AXUnknown' 'tab group' 'Shelves' '' 'ShelfTabs'
        E 7 'AXGroup' 'AXUnknown' 'group'
        E 8 'AXRadioButton' 'AXUnknown' 'radio button' 'Pipeline (5)' 'true' 'Shelf.Pipeline'
        E 9 'AXStaticText' 'AXUnknown' 'text' '' 'Pipeline'
        E 8 'AXRadioButton' 'AXUnknown' 'radio button' 'Published (1)' 'false' 'Shelf.Published'
        E 8 'AXRadioButton' 'AXUnknown' 'radio button' 'File Drawer (1)' 'false' 'Shelf.FileDrawer'
        E 5 'AXGroup' 'AXUnknown' 'group' '' '' 'ShelfHost'
        E 6 'AXGroup' 'AXUnknown' 'group' '' '' 'PipelineShelf'
        E 7 'AXScrollArea' 'AXUnknown' 'scroll area' '' '' 'Scroller'
        E 8 'AXList' 'AXContentList' 'content list' 'Pipeline (5)' '' 'Rows'
        E 9 'AXGroup' 'AXUnknown' 'group'
        E 10 'AXGroup' 'AXUnknown' 'group'
        E 11 'AXGroup' 'AXUnknown' 'group' '' '' 'CardHost'
        E 12 'AXGroup' 'AXUnknown' 'group' $cardTitle '' $key
        E 13 'AXGroup' 'AXUnknown' 'group'
        E 14 'AXLink' 'AXUnknown' 'link' $cardTitle '' "$key.Title"
        E 15 'AXStaticText' 'AXUnknown' 'text' '' $cardTitle 'TitleText'
        E 14 'AXGroup' 'AXUnknown' 'group'
        E 15 'AXGroup' 'AXUnknown' 'group' '' '' 'StagePill'
        E 16 'AXStaticText' 'AXUnknown' 'text' '' 'REVISION' 'StageText'
        E 15 'AXStaticText' 'AXUnknown' 'text' '' 'Revision due in 10 days' 'Status'
        E 15 'AXButton' 'AXUnknown' 'button' "More actions for $cardTitle" '' "$key.More"
        E 14 'AXGroup' 'AXUnknown' 'group'
        E 15 'AXStaticText' 'AXUnknown' 'text' '' 'Fictional Journal of Research Methods' 'Journal'
        E 15 'AXStaticText' 'AXUnknown' 'text' '' 'Tags: teaching' 'TagStrip'
        E 14 'AXGroup' 'AXUnknown' 'group'
        E 14 'AXGroup' 'AXUnknown' 'group'
        E 15 'AXGroup' 'AXUnknown' 'group' '' '' 'RouteDots'
        E 16 'AXGroup' 'AXUnknown' 'group'
        E 15 'AXStaticText' 'AXUnknown' 'text' '' '1st journal · major revision' 'RouteText'
        E 15 'AXLink' 'AXUnknown' 'link' "View route for $cardTitle" '' "$key.Route"
        "end`t42`t3.1"
    )
}

# The good tree with lines changed: each key is the id (or "application", or
# "menu:" and a menu item's name) of a line to replace, each value its new
# line or lines ('' drops it).
function Get-Tree([hashtable] $Changes) {
    foreach ($line in Get-GoodTree) {
        $cells = $line -split "`t"
        $id = if ($cells[0] -eq 'application') { 'application' } elseif ($cells[0] -eq 'element') { $cells[10] } elseif ($cells[0] -eq 'menuitem' -and $cells[2]) { "menu:$($cells[2])" } else { '' }
        if ($id -and $Changes.ContainsKey($id)) { foreach ($new in @($Changes[$id])) { if ($new) { $new } } }
        else { $line }
    }
}

function Get-Check($Tree, [string] $Like) {
    $found = @(Test-BoardAccessibility (ConvertFrom-AccessibilityTreeLines @($Tree)) $product | Where-Object { $_.Check -like $Like })
    if ($found.Count -ne 1) { throw "$($found.Count) checks like '$Like'" }
    $found[0]
}

# A check that must fail, with a reason that names the cause.
function Test-Fails($Tree, [string] $Like, [string] $Reason) {
    $check = Get-Check $Tree $Like
    if ($check.Passed) { return "it passed: $($check.Detail)" }
    if ($check.Detail -notmatch $Reason) { "it failed for another reason: $($check.Detail)" }
}

# The application menu's key checks of a tree, each as "passed" or "FAILED"
# with its detail.
function Get-MenuChecks($Tree) {
    @(Test-ApplicationMenuKeys (ConvertFrom-AccessibilityTreeLines @($Tree)) | ForEach-Object { "$($_.Check): $(if ($_.Passed) { 'passed' } else { 'FAILED' }) ($($_.Detail))" })
}

# --- reading the script's lines
Test-Case 'read: the application, every element with its parent, the count, errors and lines not read' {
    $tree = ConvertFrom-AccessibilityTreeLines @((Get-GoodTree) + 'error	the process has no window' + 'something else' + (E 9 'AXGroup'))
    $wrong = @()
    if ($tree.Application.Title -ne $product -or $tree.Application.Process -ne 'PaperRoute.Desktop') { $wrong += "application $($tree.Application)" }
    # The good tree's 40, and the last line's group under the card's footer.
    if ($tree.Elements.Count -ne 41) { $wrong += "$($tree.Elements.Count) elements, not 41" }
    $heading = @($tree.Elements | Where-Object Id -eq 'PageTitle')[0]
    if ($tree.Elements[$heading.Parent].Id -ne 'Header' -or $heading.Depth -ne 6) { $wrong += "the heading's parent is $($tree.Elements[$heading.Parent].Id)" }
    if ($tree.Elements[0].Parent -ne -1) { $wrong += 'the window has a parent' }
    if ($tree.Count -ne 42 -or $tree.Seconds -ne '3.1') { $wrong += "count $($tree.Count) in $($tree.Seconds) s" }
    if ($tree.Errors.Count -ne 1 -or $tree.Errors[0] -ne 'the process has no window') { $wrong += "errors: $($tree.Errors -join '; ')" }
    # "something else" is not a line of the script.
    if ($tree.Unread.Count -ne 1 -or $tree.Unread[0] -ne 'something else') { $wrong += "unread: $($tree.Unread -join '; ')" }
    $wrong -join '; '
}
Test-Case 'read: an element deeper than its place allows is kept as not read, never given a wrong parent' {
    $tree = ConvertFrom-AccessibilityTreeLines @((E 0 'AXWindow'), (E 2 'AXGroup' '' '' '' '' 'Lost'), (E 1 'AXGroup' '' '' '' '' 'Kept'))
    if ($tree.Elements.Count -ne 2 -or $tree.Unread.Count -ne 1 -or $tree.Unread[0] -notmatch 'Lost') { "elements $($tree.Elements.Count), unread $($tree.Unread -join '; ')" }
}
Test-Case 'text tree: indented by depth, with role, subrole, role description, title, name, value, selected and id' {
    $text = @(Format-AccessibilityTree (ConvertFrom-AccessibilityTreeLines @(Get-GoodTree)))
    $wrong = @()
    if ($text[0] -ne "application: process `"PaperRoute.Desktop`", title `"$product`"") { $wrong += "first line: $($text[0])" }
    $tab = @($text | Where-Object { $_ -match 'Shelf\.Pipeline' })
    if ($tab.Count -ne 1 -or $tab[0] -ne '                AXRadioButton [AXUnknown] | roledesc="radio button" | title="Pipeline (5)" | name="Pipeline (5)" | value="true" | id="Shelf.Pipeline"') { $wrong += "the tab's line: $tab" }
    if ($text[-1] -ne '# 42 elements, read in 3.1 s') { $wrong += "last line: $($text[-1])" }
    $quoted = Format-AccessibilityElement ([pscustomobject]@{ Depth = 0; Role = 'AXStaticText'; Subrole = ''; RoleDescription = 'text'; Title = ''; Name = 'say "hi"'; Value = ''; Selected = '1'; Id = '' })
    if ($quoted -ne 'AXStaticText | roledesc="text" | title="" | name="say \"hi\"" | value="" | selected=1 | id=""') { $wrong += "quotes and selected: $quoted" }
    $wrong -join '; '
}
Test-Case 'read: the application menu''s items, each with its menu, name, key and modifiers, the separators too, and in the text tree' {
    $tree = ConvertFrom-AccessibilityTreeLines @(Get-GoodTree)
    $wrong = @()
    if ($tree.Menu.Count -ne 11) { $wrong += "$($tree.Menu.Count) menu items, not 11" }
    $settings = @($tree.Menu | Where-Object Name -eq 'Settings...')
    if ($settings.Count -ne 1 -or $settings[0].Menu -ne $product -or $settings[0].Key -ne ',' -or $settings[0].Modifiers -ne '0') { $wrong += "Settings...: $($settings | ConvertTo-Json -Compress)" }
    $separators = @($tree.Menu | Where-Object { -not $_.Name }).Count
    if ($separators -ne 4) { $wrong += "$separators separators, not the menu's 4" }
    if ($tree.Unread.Count -ne 0) { $wrong += "not read: $($tree.Unread -join '; ')" }
    $text = @(Format-AccessibilityTree $tree)
    if ($text[3] -ne "menu item: `"$product`" > `"Settings...`" | key=`",`" | modifiers=`"0`"") { $wrong += "the text tree's Settings line: $($text[3])" }
    $wrong -join '; '
}

# --- the judge: a tree as the change should give it passes every check
Test-Case 'judge: the tree the change should give passes all five checks' {
    $checks = @(Test-BoardAccessibility (ConvertFrom-AccessibilityTreeLines @(Get-GoodTree)) $product)
    $failed = @($checks | Where-Object { -not $_.Passed })
    if ($checks.Count -ne 5) { return "$($checks.Count) checks, not 5" }
    if ($failed.Count -gt 0) { return ($failed | ForEach-Object { "$($_.Check): $($_.Detail)" }) -join '; ' }
    $card = @($checks | Where-Object Check -like '*card*parts*')[0].Detail
    if ($card -notmatch "read: StageText 'REVISION' \| Status 'Revision due in 10 days' \| Journal 'Fictional Journal of Research Methods' \| TagStrip 'Tags: teaching' \| RouteText '1st journal · major revision'$") { "the card's reading is not given: $card" }
}
Test-Case 'judge: a card with no status and no tags still reads stage, journal, route' {
    $tree = Get-Tree @{ Status = ''; TagStrip = (E 15 'AXGroup' 'AXUnknown' 'group' '' '' 'TagStrip') }
    $check = Get-Check $tree '*card*parts*'
    if (-not $check.Passed) { $check.Detail }
}

# --- the judge: what #478 found on a real Mac fails the check that holds it
Test-Case 'teeth: the Board''s view of role "unknown" (#478) fails the way to the first card' {
    Test-Fails (Get-Tree @{ BoardView = (E 3 'AXUnknown' 'AXUnknown' 'unknown' '' '' 'BoardView') }) '*unknown*' '1 of role unknown: BoardView'
}
Test-Case 'teeth: a card view of role "unknown" without an id fails the way, by its depth' {
    Test-Fails (Get-Tree @{ CardHost = @((E 10 'AXUnknown' 'AXUnknown' 'unknown'), (E 11 'AXGroup' 'AXUnknown' 'group' '' '' 'CardHost')) }) '*unknown*' 'no id, depth 10'
}
Test-Case 'teeth: no card in the tree fails the way and the card''s parts' {
    $tree = Get-Tree @{ "$key.Title" = '' }
    $first = Test-Fails $tree '*unknown*' 'no card title'
    $second = Test-Fails $tree '*card*parts*' 'no card title'
    @($first, $second | Where-Object { $_ }) -join '; '
}
Test-Case 'teeth: the shelf tabs as table rows (#478) fail, named with what they are' {
    Test-Fails (Get-Tree @{
            'Shelf.Pipeline'   = (E 8 'AXRow' 'AXTableRow' 'table row' 'Pipeline (5)' '' 'Shelf.Pipeline' 'true')
            'Shelf.Published'  = (E 8 'AXRow' 'AXTableRow' 'table row' 'Published (1)' '' 'Shelf.Published' 'false')
            'Shelf.FileDrawer' = (E 8 'AXRow' 'AXTableRow' 'table row' 'File Drawer (1)' '' 'Shelf.FileDrawer' 'false')
        }) '*shelf tabs*' "not every tab is a radio button.*Shelf\.Pipeline: AXRow 'table row'"
}
Test-Case 'teeth: two shelf tabs selected, or none, fail' {
    $two = Test-Fails (Get-Tree @{ 'Shelf.Published' = (E 8 'AXRadioButton' 'AXUnknown' 'radio button' 'Published (1)' '1' 'Shelf.Published') }) '*shelf tabs*' '^2 selected'
    $none = Test-Fails (Get-Tree @{ 'Shelf.Pipeline' = (E 8 'AXRadioButton' 'AXUnknown' 'radio button' 'Pipeline (5)' '0' 'Shelf.Pipeline') }) '*shelf tabs*' '^0 selected'
    @($two, $none | Where-Object { $_ }) -join '; '
}
Test-Case 'teeth: a shelf tab missing fails, and a radio button with no value is no selected state' {
    $missing = Test-Fails (Get-Tree @{ 'Shelf.FileDrawer' = '' }) '*shelf tabs*' '2 of the 3 tabs found'
    $noValue = Test-Fails (Get-Tree @{ 'Shelf.FileDrawer' = (E 8 'AXRadioButton' 'AXUnknown' 'radio button' 'File Drawer (1)' '' 'Shelf.FileDrawer') }) '*shelf tabs*' 'not every tab is a radio button with a selected value'
    @($missing, $noValue | Where-Object { $_ }) -join '; '
}
Test-Case 'teeth: "Board" as plain text (#478) fails the heading, saying what the title is' {
    Test-Fails (Get-Tree @{ PageTitle = (E 6 'AXStaticText' 'AXUnknown' 'text' '' 'Board' 'PageTitle') }) '*heading*' "no heading named Board among 0 headings; the page title is AXStaticText 'text'"
}
Test-Case 'teeth: a heading Board at level 2 fails' {
    Test-Fails (Get-Tree @{ PageTitle = (E 6 'AXHeading' 'AXUnknown' 'heading' 'Board' '2' 'PageTitle') }) '*heading*' "level \(value\) '2'"
}
Test-Case 'teeth: a card with the route dots as a list and the tags'' "+0" (#478) fails, naming both' {
    Test-Fails (Get-Tree @{
            TagStrip  = @((E 15 'AXStaticText' 'AXUnknown' 'text' '' 'Tags: teaching' 'TagStrip'), (E 16 'AXGroup'), (E 17 'AXStaticText' 'AXUnknown' 'text' '' 'teaching'), (E 16 'AXGroup'), (E 17 'AXStaticText' 'AXUnknown' 'text' '' '+0'))
            RouteDots = (E 15 'AXList' 'AXContentList' 'content list' '' '' 'RouteDots')
        }) '*card*parts*' "1 list\(s\) inside: RouteDots; 1 '\+0' inside"
}
Test-Case 'teeth: a card whose tag strip is an empty text fails as a text that says nothing' {
    Test-Fails (Get-Tree @{ TagStrip = (E 15 'AXStaticText' 'AXUnknown' 'text' '' '' 'TagStrip') }) '*card*parts*' "1 text\(s\) that say nothing: TagStrip"
}
Test-Case 'teeth: a card read out of order, or without its journal, fails' {
    $order = Test-Fails (Get-Tree @{ StagePill = ''; StageText = ''; RouteText = @((E 15 'AXStaticText' 'AXUnknown' 'text' '' '1st journal' 'RouteText'), (E 15 'AXStaticText' 'AXUnknown' 'text' '' 'REVISION' 'StageText')) }) '*card*parts*' 'not in the order stage, status, journal, tags, route'
    $journal = Test-Fails (Get-Tree @{ Journal = '' }) '*card*parts*' 'missing: Journal'
    @($order, $journal | Where-Object { $_ }) -join '; '
}
Test-Case 'teeth: "Avalonia Application" (#478) fails the application''s name' {
    Test-Fails (Get-Tree @{ application = "application`tPaperRoute.Desktop`tAvalonia Application" }) '*application*' "accessibility title 'Avalonia Application'"
}
Test-Case 'teeth: the whole window as #478 read it fails four checks and passes none of them by chance' {
    $tree = Get-Tree @{
        application        = "application`tPaperRoute.Desktop`tAvalonia Application"
        BoardView          = (E 3 'AXUnknown' 'AXUnknown' 'unknown' '' '' 'BoardView')
        PageTitle          = (E 6 'AXStaticText' 'AXUnknown' 'text' '' 'Board' 'PageTitle')
        ShelfTabs          = (E 6 'AXList' 'AXContentList' 'content list' 'Shelves' '' 'ShelfTabs')
        'Shelf.Pipeline'   = (E 8 'AXRow' 'AXTableRow' 'table row' 'Pipeline (5)' '' 'Shelf.Pipeline')
        'Shelf.Published'  = (E 8 'AXRow' 'AXTableRow' 'table row' 'Published (1)' '' 'Shelf.Published')
        'Shelf.FileDrawer' = (E 8 'AXRow' 'AXTableRow' 'table row' 'File Drawer (1)' '' 'Shelf.FileDrawer')
        RouteDots          = (E 15 'AXList' 'AXContentList' 'content list' '' '' 'RouteDots')
    }
    $checks = @(Test-BoardAccessibility (ConvertFrom-AccessibilityTreeLines @($tree)) $product)
    $passed = @($checks | Where-Object Passed | ForEach-Object Check)
    if ($passed.Count -gt 0) { "passed: $($passed -join ', ')" }
}

# --- the application menu's keys
Test-Case 'judge: the application menu the change should give passes its three key checks' {
    $checks = @(Get-MenuChecks (Get-GoodTree))
    $want = @(
        "the application menu's Settings... is Command-Comma: passed ('Settings...' in '$product': key ',', modifiers '0'; wanted ',', '0')"
        "the application menu's Hide Others is Option-Command-H: passed ('Hide Others' in '$product': key 'H', modifiers '2'; wanted 'H', '2')"
        "the application menu's Quit is Command-Q: passed ('Quit' in '$product': key 'Q', modifiers '0'; wanted 'Q', '0')"
    )
    if (($checks -join "`n") -cne ($want -join "`n")) { $checks -join ' / ' }
}
Test-Case 'teeth: the menu as the Preview gave it (Settings... with no key, Hide Others Option-Command-Q) fails those two, and Quit passes' {
    $checks = @(Get-MenuChecks (Get-Tree @{ 'menu:Settings...' = (M 'Settings...'); 'menu:Hide Others' = (M 'Hide Others' 'Q' '2') }))
    $wrong = @()
    if ($checks.Count -ne 3) { return "$($checks.Count) checks, not 3" }
    if ($checks[0] -notmatch "^the application menu's Settings\.\.\. is Command-Comma: FAILED \('Settings\.\.\.' in '$product': key '', modifiers '0'") { $wrong += $checks[0] }
    if ($checks[1] -notmatch "^the application menu's Hide Others is Option-Command-H: FAILED \('Hide Others' in '$product': key 'Q', modifiers '2'") { $wrong += $checks[1] }
    if ($checks[2] -notmatch "^the application menu's Quit is Command-Q: passed") { $wrong += $checks[2] }
    $wrong -join ' / '
}
Test-Case 'teeth: a Quit with another key, with none, or gone fails the Quit check' {
    $other = @(Get-MenuChecks (Get-Tree @{ 'menu:Quit' = (M 'Quit' 'Q' '2') }))[2]
    $none = @(Get-MenuChecks (Get-Tree @{ 'menu:Quit' = (M 'Quit') }))[2]
    $gone = @(Get-MenuChecks (Get-Tree @{ 'menu:Quit' = '' }))[2]
    $wrong = @()
    if ($other -notmatch "Quit is Command-Q: FAILED .*key 'Q', modifiers '2'") { $wrong += $other }
    if ($none -notmatch "Quit is Command-Q: FAILED .*key '', modifiers '0'") { $wrong += $none }
    if ($gone -notmatch "Quit is Command-Q: FAILED \(no item 'Quit' among the 10 items of '$product'\)") { $wrong += $gone }
    $wrong -join ' / '
}
Test-Case 'teeth: no application menu read fails all three, giving the reason' {
    $lines = @(Get-GoodTree | Where-Object { $_ -notmatch '^menuitem\t' }) + "error`tthe application menu: Can't get object."
    $checks = @(Get-MenuChecks $lines)
    $failed = @($checks | Where-Object { $_ -match ": FAILED \(no application menu was read: the application menu: Can't get object\.\)$" })
    if ($checks.Count -ne 3 -or $failed.Count -ne 3) { $checks -join ' / ' }
}

# --- the product's name, read from the core
Test-Case 'product name: read from ProductInfo.vb, and a file without it is refused' {
    $name = Get-ProductName $repoRoot
    $wrong = @()
    if (-not $name -or $name -match '"') { $wrong += "read '$name'" }
    $folder = Join-Path ([IO.Path]::GetTempPath()) "accessibility-test-$([Guid]::NewGuid().ToString('N'))"
    try {
        New-Item -ItemType Directory -Force -Path (Join-Path $folder 'PaperRoute.Core/Services') | Out-Null
        Set-Content -LiteralPath (Join-Path $folder 'PaperRoute.Core/Services/ProductInfo.vb') -Value 'Public Const DisplayName As String = "PaperRoute"'
        try { Get-ProductName $folder | Out-Null; $wrong += 'a file without ProductName was read' } catch { if ($_.Exception.Message -notmatch 'has no ProductName') { $wrong += "threw: $($_.Exception.Message)" } }
    }
    finally { Remove-Item -LiteralPath $folder -Recurse -Force -ErrorAction SilentlyContinue }
    $wrong -join '; '
}

# --- the scripts, the checked-in tree and the workflow, as text
function Test-ScriptLines([string] $Script, [string[]] $Lines) {
    $missing = @($Lines | Where-Object { -not $Script.Contains($_) })
    if ($missing.Count -gt 0) { "missing: $($missing -join ' / ')" }
}
Test-Case 'tree script: the lines that make the tree are there' {
    Test-ScriptLines $AccessibilityTreeScript @(
        "var procs = se.processes.whose({ unixId: pid });",
        "try { appTitle = p.attributes.byName('AXTitle').value(); } catch (e) { }",
        "var wins = p.windows.whose({ subrole: 'AXStandardWindow' });",
        "try { q = el.properties(); } catch (e) { q = { role: '?' }; }",
        "try { id = el.attributes.byName('AXIdentifier').value(); } catch (e) { }",
        "out.push(['element', depth, q.role, q.subrole, q.roleDescription, q.title, q.name, q.accessibilityDescription, q.value, selected, id].map(clean).join('\t'));",
        "try { kids = el.uiElements(); } catch (e) { }",
        "out.push(['end', count, ((Date.now() - t0) / 1000).toFixed(1)].join('\t'));",
        "var menuName = bar[1].name(), items = bar[1].menus[0].menuItems();",
        "try { key = items[m].attributes.byName('AXMenuItemCmdChar').value(); } catch (e) { }",
        "try { modifiers = items[m].attributes.byName('AXMenuItemCmdModifiers').value(); } catch (e) { }",
        "out.push(['menuitem', menuName, itemName, key, modifiers].map(clean).join('\t'));",
        "} catch (e) { out.push('error\tthe application menu: ' + clean(e.message)); }"
    )
}
Test-Case 'tree script: its arguments are the script, the process and the depth, for JavaScript' {
    $got = (Get-AccessibilityTreeArguments '/tmp/t.js' 4242) -join ' '
    if ($got -ne "-l JavaScript /tmp/t.js 4242 $AccessibilityTreeDepth") { $got }
}
Test-Case 'checked-in tree: every id the judge looks for is in the headless tree of the example Board' {
    $text = Get-Content -LiteralPath (Join-Path $repoRoot 'PaperRoute.Desktop.Tests/Expected/board-tree-example.txt') -Raw
    $ids = @($ShelfTabIds) + @($CardPartIds) + @('PageTitle', 'ShelfTabs')
    $missing = @($ids | Where-Object { -not $text.Contains("id=`"$_`"") })
    if (-not $text.Contains('].Title"')) { $missing += 'a card title (Card[...].Title)' }
    if ($missing.Count -gt 0) { "not in the checked-in tree: $($missing -join ', ')" }
}

$read = Get-Content -LiteralPath $ReadScript -Raw
function Get-Number([string] $Name) {
    $match = [regex]::Match($read, "(?m)^\s*\`$$Name = (\d+)\s*$")
    if (-not $match.Success) { throw "Read-TrialAccessibilityOnMac.ps1 sets no `$$Name" }
    [int] $match.Groups[1].Value
}
Test-Case 'CI script: it uses both judges, writes the tree and the checks, and fails when a check fails' {
    Test-ScriptLines $read @(
        ". (Join-Path `$PSScriptRoot 'MacAccessibilityTree.ps1')",
        "`$read = Invoke-EvidenceTool 'osascript' (Get-AccessibilityTreeArguments `$treeScript `$trial.Id) -TimeoutSeconds `$TreeReadLimit",
        "Format-AccessibilityTree `$tree | Set-Content -LiteralPath `$treeFile -Encoding utf8NoBOM",
        "`$checks = @(Test-BoardAccessibility `$tree `$productName)",
        "`$checks += @(Test-ApplicationMenuKeys `$tree)",
        'if (-not $check.Passed) { $failures.Add("check failed: $($check.Check)") }',
        "if (`$null -eq `$tree -or `$tree.Elements.Count -eq 0) { throw 'the accessibility tree could not be read' }",
        'exit 1'
    )
}
Test-Case 'CI script: the waits fit inside the workflow step''s time limit, and the step only reports' {
    $yaml = Get-Content -LiteralPath $Workflow -Raw
    $job = [regex]::Match($yaml, "(?ms)^  trial-macos:\r?\n(.*?)(?=^  [a-z][a-z-]*:\r?\n|\z)").Groups[1].Value
    $step = [regex]::Match($job, "(?ms)^      - name: Read the Board's accessibility tree\r?\n(.*?)(?=^      - name: |\z)").Groups[1].Value
    if ($step -notmatch '(?m)^        run: \./\.github/scripts/Read-TrialAccessibilityOnMac\.ps1 -Program "\$env:RUNNER_TEMP/board-trial/PaperRoute\.Desktop" -Out "\$env:OUT"\s*$') { return 'the job trial-macos has no step "Read the Board''s accessibility tree" that runs Read-TrialAccessibilityOnMac.ps1 on the published trial' }
    $wrong = @()
    if ($step -notmatch '(?m)^        continue-on-error: true\s*$') { $wrong += 'the step is not continue-on-error: it could fail the report-only job' }
    if ($step -notmatch "(?m)^        if: steps\.publish\.outcome == 'success'\s*$") { $wrong += 'the step does not wait for the published trial' }
    $minutes = [regex]::Match($step, '(?m)^        timeout-minutes: (\d+)\s*$')
    if (-not $minutes.Success) { return 'the step has no timeout-minutes' }
    # The window wait, then one more look that may run its tool's full time;
    # the settling; two reads and the wait between them; the close, its tool
    # and its wait.
    $need = (Get-Number 'WindowWait') + $EvidenceToolTimeout + (Get-Number 'SettleWait') + 2 * (Get-Number 'TreeReadLimit') + (Get-Number 'SecondReadWait') + $EvidenceToolTimeout + (Get-Number 'CloseWait')
    $have = 60 * [int] $minutes.Groups[1].Value
    if ($need -gt $have - 30) { $wrong += "the waits ($need s) and half a minute for the rest do not fit in the step's $have s" }
    $wrong -join '; '
}
Test-Case 'workflow: the Windows Build job runs these tests' {
    $yaml = Get-Content -LiteralPath $Workflow -Raw
    $job = [regex]::Match($yaml, "(?ms)^  build:\r?\n(.*?)(?=^  [a-z][a-z-]*:\r?\n|\z)").Groups[1].Value
    if ($job -notmatch '(?m)^    name: Windows Build\s*$') { return 'build.yml has no job build named Windows Build' }
    $step = [regex]::Match($job, "(?ms)^      - name: Test the macOS accessibility tree helpers \(#478\)\r?\n(.*?)(?=^      - name: |\z)").Groups[1].Value
    if ($step -notmatch '(?m)^        shell: pwsh\s*$' -or $step -notmatch '(?m)^        run: \./ManualCertification/Test-MacAccessibilityTree\.ps1\s*$') { return 'the Windows Build job has no step "Test the macOS accessibility tree helpers (#478)" that runs this script with pwsh' }
    if ($step -match 'continue-on-error') { 'the step may fail without failing the job' }
}

$failed = @($results | Where-Object { -not $_.Passed }).Count
Write-Host "$($results.Count - $failed) of $($results.Count) passed."
if ($failed -gt 0) { exit 1 }
