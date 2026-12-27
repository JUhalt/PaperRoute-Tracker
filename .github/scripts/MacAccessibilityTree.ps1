# What macOS accessibility is told about the trial's window, and the judge of
# the Board's part of it (#478). Read-TrialAccessibilityOnMac.ps1 dot-sources
# this file; it defines functions only and does nothing when it is read.
# ManualCertification/Test-MacAccessibilityTree.ps1 tests it away from a Mac.
#
# The tree is what VoiceOver reads from: the window's elements as System
# Events gives them through the Accessibility permission that GitHub's macOS
# runner images grant (the way Show-TrialWindowOnMac.ps1 reaches the window).
# Each element is written with its role [subrole], its role description (what
# VoiceOver says for the role), its title, name, value and selected state, and
# its identifier (the automation id the app gives it).
#
# The judge holds what #478 found missing on a real Mac:
#   - no element of role "unknown" between the window and the first card's
#     title (VoiceOver did not go into the Board, nor into its cards);
#   - the three shelf tabs each a radio button, whose value is its selected
#     state, exactly one of them selected (they were table rows);
#   - a heading named "Board" at level 1 (it was plain text);
#   - the first card's stage, status, journal, tags and route in that order,
#     with no list and no text that says nothing among its parts (the route
#     dots and an empty "+0" were offered);
#   - the application named as the product, not "Avalonia Application".
#
# A second judge (Test-ApplicationMenuKeys) holds the application menu's keys
# that a hands-on check of the Preview read on a Mac: Settings... is
# Command-Comma, Hide Others Option-Command-H (Avalonia 12.1.6 gives it
# Option-Command-Q; AppMenu.cs puts it right), and Quit stays Command-Q.

# The elements, depth first, as tab-separated lines: "application" with the
# process's name and its accessibility title (what VoiceOver says when it
# comes to the front), then one "menuitem" line for each item of the
# application menu (the menu bar's second item; the first is Apple's) with
# the menu's name, the item's name, its key and its modifiers as macOS gives
# them, then one "element" line each, then "end" with the count and the
# seconds taken. A line "error" says why nothing more, or no menu, could be
# read.
$AccessibilityTreeScript = @'
function clean(v) { return String(v === undefined || v === null ? '' : v).replace(/[\t\r\n]+/g, ' '); }
function run(argv) {
    var pid = parseInt(argv[0], 10);
    var maxDepth = parseInt(argv[1], 10);
    var se = Application('System Events');
    var procs = se.processes.whose({ unixId: pid });
    if (procs.length === 0) return 'error\tno process with id ' + pid;
    var p = procs[0];
    var out = [];
    var appTitle = '';
    try { appTitle = p.attributes.byName('AXTitle').value(); } catch (e) { }
    out.push(['application', p.name(), appTitle].map(clean).join('\t'));
    try {
        var bar = p.menuBars[0].menuBarItems();
        if (bar.length < 2) { out.push('error\tthe menu bar has no application menu'); }
        else {
            var menuName = bar[1].name(), items = bar[1].menus[0].menuItems();
            for (var m = 0; m < items.length; m++) {
                var itemName = '', key = '', modifiers = '';
                try { itemName = items[m].name(); } catch (e) { }
                try { key = items[m].attributes.byName('AXMenuItemCmdChar').value(); } catch (e) { }
                try { modifiers = items[m].attributes.byName('AXMenuItemCmdModifiers').value(); } catch (e) { }
                out.push(['menuitem', menuName, itemName, key, modifiers].map(clean).join('\t'));
            }
        }
    } catch (e) { out.push('error\tthe application menu: ' + clean(e.message)); }
    var wins = p.windows.whose({ subrole: 'AXStandardWindow' });
    if (wins.length === 0) wins = p.windows;
    if (wins.length === 0) { out.push('error\tthe process has no window'); return out.join('\n'); }
    var count = 0, t0 = Date.now();
    function walk(el, depth) {
        count++;
        var q = {};
        try { q = el.properties(); } catch (e) { q = { role: '?' }; }
        var id = '';
        try { id = el.attributes.byName('AXIdentifier').value(); } catch (e) { }
        var selected = q.selected;
        if (selected === undefined) { try { selected = el.selected(); } catch (e) { selected = ''; } }
        out.push(['element', depth, q.role, q.subrole, q.roleDescription, q.title, q.name, q.accessibilityDescription, q.value, selected, id].map(clean).join('\t'));
        if (depth >= maxDepth) return;
        var kids = [];
        try { kids = el.uiElements(); } catch (e) { }
        for (var i = 0; i < kids.length; i++) walk(kids[i], depth + 1);
    }
    walk(wins[0], 0);
    out.push(['end', count, ((Date.now() - t0) / 1000).toFixed(1)].join('\t'));
    return out.join('\n');
}
'@

# osascript's arguments for the tree: the script, the trial's process id and
# how deep to go (the Board's cards are about 30 levels down).
$AccessibilityTreeDepth = 60
function Get-AccessibilityTreeArguments([string] $ScriptPath, [int] $ProcessId) {
    @('-l', 'JavaScript', $ScriptPath, "$ProcessId", "$AccessibilityTreeDepth")
}

# The shelf tabs' ids (BoardView.axaml, "Shelf.{0}" of the shelf's place), in
# the order they are shown.
$ShelfTabIds = @('Shelf.Pipeline', 'Shelf.Published', 'Shelf.FileDrawer')

# A card's parts that are read, in the order a person should hear them
# (CardView.axaml's names). Status and TagStrip are there only when the card
# has a status and tags.
$CardPartIds = @('StageText', 'Status', 'Journal', 'TagStrip', 'RouteText')
$CardPartsAlwaysThere = @('StageText', 'Journal', 'RouteText')

# The product's name, read from the core (ProductInfo.vb), never copied.
function Get-ProductName([string] $RepoRoot) {
    $file = Join-Path $RepoRoot 'PaperRoute.Core/Services/ProductInfo.vb'
    $match = [regex]::Match((Get-Content -LiteralPath $file -Raw), 'Public Const ProductName As String = "([^"]+)"')
    if (-not $match.Success) { throw "ProductInfo.vb has no ProductName: $file" }
    $match.Groups[1].Value
}

# The script's lines as a tree: Application (Process, Title), Menu (the
# application menu's items, each with Menu, Name, Key, Modifiers), Elements
# (each with Index, Depth, Parent, Role, Subrole, RoleDescription, Title,
# Name, Description, Value, Selected, Id), Count and Seconds from its "end"
# line, Errors, and Unread (lines that could not be read, kept, never
# dropped).
function ConvertFrom-AccessibilityTreeLines([string[]] $Lines) {
    $elements = [System.Collections.Generic.List[object]]::new()
    $menu = [System.Collections.Generic.List[object]]::new()
    $unread = [System.Collections.Generic.List[string]]::new()
    $errors = [System.Collections.Generic.List[string]]::new()
    $application = $null
    $count = $null
    $seconds = $null
    $path = [System.Collections.Generic.List[int]]::new()
    foreach ($line in @($Lines | Where-Object { $_ })) {
        $cells = "$line" -split "`t"
        $depth = 0
        if ($cells[0] -eq 'element' -and $cells.Count -ge 11 -and [int]::TryParse($cells[1], [ref] $depth) -and $depth -ge 0 -and $depth -le $path.Count) {
            while ($path.Count -gt $depth) { $path.RemoveAt($path.Count - 1) }
            $index = $elements.Count
            $elements.Add([pscustomobject]@{
                    Index = $index; Depth = $depth; Parent = if ($depth -gt 0) { $path[$depth - 1] } else { -1 }
                    Role = $cells[2]; Subrole = $cells[3]; RoleDescription = $cells[4]; Title = $cells[5]; Name = $cells[6]
                    Description = $cells[7]; Value = $cells[8]; Selected = $cells[9]; Id = $cells[10]
                })
            $path.Add($index)
        }
        elseif ($cells[0] -eq 'application' -and $cells.Count -ge 3) {
            $application = [pscustomobject]@{ Process = $cells[1]; Title = $cells[2] }
        }
        elseif ($cells[0] -eq 'menuitem' -and $cells.Count -ge 5) {
            $menu.Add([pscustomobject]@{ Menu = $cells[1]; Name = $cells[2]; Key = $cells[3]; Modifiers = $cells[4] })
        }
        elseif ($cells[0] -eq 'end' -and $cells.Count -ge 3) {
            $count = [int] $cells[1]
            $seconds = $cells[2]
        }
        elseif ($cells[0] -eq 'error') { $errors.Add(($cells | Select-Object -Skip 1) -join ' ') }
        else { $unread.Add("$line") }
    }
    [pscustomobject]@{
        Application = $application; Menu = @($menu); Elements = @($elements); Count = $count; Seconds = $seconds
        Errors = @($errors); Unread = @($unread)
    }
}

function Format-AccessibilityValue([string] $Text) { '"' + ($Text -replace '"', '\"') + '"' }

# One line of the text tree for an element.
function Format-AccessibilityElement($Element) {
    $role = if ($Element.Subrole) { "$($Element.Role) [$($Element.Subrole)]" } else { $Element.Role }
    $selected = if ($Element.Selected) { " | selected=$($Element.Selected)" } else { '' }
    (' ' * (2 * $Element.Depth)) + "$role | roledesc=$(Format-AccessibilityValue $Element.RoleDescription) | title=$(Format-AccessibilityValue $Element.Title)" +
    " | name=$(Format-AccessibilityValue $Element.Name) | value=$(Format-AccessibilityValue $Element.Value)$selected | id=$(Format-AccessibilityValue $Element.Id)"
}

# One line of the text tree for an item of the application menu.
function Format-AccessibilityMenuItem($Item) {
    "menu item: $(Format-AccessibilityValue $Item.Menu) > $(Format-AccessibilityValue $Item.Name) | key=$(Format-AccessibilityValue $Item.Key) | modifiers=$(Format-AccessibilityValue $Item.Modifiers)"
}

# The whole text tree: the application, its menu's items, the elements, the
# count, and any line not read.
function Format-AccessibilityTree($Tree) {
    if ($Tree.Application) { "application: process $(Format-AccessibilityValue $Tree.Application.Process), title $(Format-AccessibilityValue $Tree.Application.Title)" }
    foreach ($item in $Tree.Menu) { Format-AccessibilityMenuItem $item }
    foreach ($element in $Tree.Elements) { Format-AccessibilityElement $element }
    if ($null -ne $Tree.Count) { "# $($Tree.Count) elements, read in $($Tree.Seconds) s" }
    foreach ($e in $Tree.Errors) { "# could not read: $e" }
    foreach ($line in $Tree.Unread) { "# not read: $line" }
}

# The element and its ancestors, from the window down.
function Get-AccessibilityPath($Tree, $Element) {
    $chain = [System.Collections.Generic.List[object]]::new()
    $at = $Element
    while ($null -ne $at) {
        $chain.Insert(0, $at)
        $at = if ($at.Parent -ge 0) { $Tree.Elements[$at.Parent] } else { $null }
    }
    @($chain)
}

# The elements inside one, depth first.
function Get-AccessibilityDescendants($Tree, $Element) {
    $inside = [System.Collections.Generic.List[object]]::new()
    for ($i = $Element.Index + 1; $i -lt $Tree.Elements.Count -and $Tree.Elements[$i].Depth -gt $Element.Depth; $i++) { $inside.Add($Tree.Elements[$i]) }
    @($inside)
}

function Test-SaysNothing($Element) { -not "$($Element.Title)$($Element.Name)$($Element.Value)$($Element.Description)".Trim() }

function Test-SelectedValue([string] $Value) { $Value -in '1', 'true', 'True' }

function Get-AccessibilityLabel($Element) {
    foreach ($text in $Element.Title, $Element.Name, $Element.Value) { if ("$text".Trim()) { return "$text" } }
    ''
}

# The judge. One record per check: Check, Passed, Detail (what was found, so
# that the log says why a check passed or failed).
function Test-BoardAccessibility($Tree, [string] $ProductName) {
    $checks = [System.Collections.Generic.List[object]]::new()
    function Add-Check([string] $Check, [bool] $Passed, [string] $Detail) {
        $checks.Add([pscustomobject]@{ Check = $Check; Passed = $Passed; Detail = $Detail })
    }
    $elements = @($Tree.Elements)

    # The application's name.
    $title = if ($Tree.Application) { $Tree.Application.Title } else { '' }
    $process = if ($Tree.Application) { $Tree.Application.Process } else { '' }
    Add-Check 'the application is named as the product' ($title -ceq $ProductName) "accessibility title '$title', process '$process'; wanted '$ProductName'"

    # The way to the first card's title.
    $cardTitle = @($elements | Where-Object { $_.Id -match '^Card\..+\.Title$' }) | Select-Object -First 1
    if ($null -eq $cardTitle) {
        Add-Check 'no role "unknown" from the window to the first card''s title' $false 'no card title (id Card.<key>.Title) in the tree'
    }
    else {
        $path = @(Get-AccessibilityPath $Tree $cardTitle)
        $unknown = @($path | Where-Object { $_.Role -eq 'AXUnknown' })
        $named = @($path | ForEach-Object { if ($_.Id) { "$($_.Role)#$($_.Id)" } else { $_.Role } }) -join ' > '
        Add-Check 'no role "unknown" from the window to the first card''s title' ($unknown.Count -eq 0 -and $path[0].Role -eq 'AXWindow') $(
            if ($path[0].Role -ne 'AXWindow') { "the way does not start at a window: $named" }
            elseif ($unknown.Count -gt 0) { "$($unknown.Count) of role unknown: $(@($unknown | ForEach-Object { if ($_.Id) { $_.Id } else { "(no id, depth $($_.Depth))" } }) -join ', '); the way: $named" }
            else { "$($path.Count) elements: $named" })
    }

    # The shelf tabs.
    $tabs = @($ShelfTabIds | ForEach-Object { $id = $_; @($elements | Where-Object Id -eq $id) | Select-Object -First 1 })
    $found = @($tabs | Where-Object { $null -ne $_ })
    $said = @($found | ForEach-Object { "$($_.Id): $($_.Role) '$($_.RoleDescription)' value '$($_.Value)'$(if ($_.Selected) { " selected '$($_.Selected)'" })" }) -join '; '
    $strip = @($elements | Where-Object Id -eq 'ShelfTabs') | Select-Object -First 1
    $stripSaid = if ($strip) { "the strip: $($strip.Role) '$($strip.RoleDescription)' named '$(Get-AccessibilityLabel $strip)'" } else { 'no strip (id ShelfTabs)' }
    $radios = @($found | Where-Object { $_.Role -eq 'AXRadioButton' -and $_.Value -in '0', '1', 'true', 'false', 'True', 'False' })
    $chosen = @($radios | Where-Object { Test-SelectedValue $_.Value })
    $tabsPass = $found.Count -eq $ShelfTabIds.Count -and $radios.Count -eq $ShelfTabIds.Count -and $chosen.Count -eq 1
    Add-Check 'the three shelf tabs carry a selected state, one of them selected' $tabsPass $(
        if ($found.Count -ne $ShelfTabIds.Count) { "$($found.Count) of the $($ShelfTabIds.Count) tabs found ($($ShelfTabIds -join ', ')): $said; $stripSaid" }
        elseif ($radios.Count -ne $ShelfTabIds.Count) { "not every tab is a radio button with a selected value: $said; $stripSaid" }
        else { "$($chosen.Count) selected: $said; $stripSaid" })

    # The heading.
    $headings = @($elements | Where-Object { $_.Role -eq 'AXHeading' })
    $board = @($headings | Where-Object { (Get-AccessibilityLabel $_) -ceq 'Board' }) | Select-Object -First 1
    $pageTitle = @($elements | Where-Object Id -eq 'PageTitle') | Select-Object -First 1
    $titleSaid = if ($pageTitle) { "the page title is $($pageTitle.Role) '$($pageTitle.RoleDescription)' value '$($pageTitle.Value)'" } else { 'no page title (id PageTitle)' }
    Add-Check 'a level-1 heading named Board' ($null -ne $board -and $board.Value -eq '1') $(
        if ($null -eq $board) { "no heading named Board among $($headings.Count) headings; $titleSaid" }
        else { "heading '$(Get-AccessibilityLabel $board)', level (value) '$($board.Value)', id '$($board.Id)'" })

    # The first card's parts.
    if ($null -eq $cardTitle) {
        Add-Check 'the first card''s parts in reading order' $false 'no card title in the tree'
    }
    else {
        $cardId = $cardTitle.Id -replace '\.Title$', ''
        $card = @(Get-AccessibilityPath $Tree $cardTitle | Where-Object Id -eq $cardId) | Select-Object -Last 1
        if ($null -eq $card) {
            Add-Check 'the first card''s parts in reading order' $false "no element with the card's id ($cardId) above its title"
        }
        else {
            $inside = @(Get-AccessibilityDescendants $Tree $card)
            # A tag strip with no tags is a plain group with no name: no part.
            $parts = @(foreach ($id in $CardPartIds) {
                    @($inside | Where-Object { $_.Id -eq $id -and -not ($id -eq 'TagStrip' -and $_.Role -ne 'AXStaticText' -and (Test-SaysNothing $_)) }) | Select-Object -First 1
                })
            $order = @($parts | Where-Object { $null -ne $_ })
            $missing = @($CardPartsAlwaysThere | Where-Object { $id = $_; -not @($order | Where-Object Id -eq $id) })
            $inOrder = $true
            for ($i = 1; $i -lt $order.Count; $i++) { if ($order[$i].Index -le $order[$i - 1].Index) { $inOrder = $false } }
            $lists = @($inside | Where-Object { $_.Role -eq 'AXList' })
            $silentTexts = @($inside | Where-Object { $_.Role -eq 'AXStaticText' -and (Test-SaysNothing $_) })
            $plusZero = @($inside | Where-Object { (Get-AccessibilityLabel $_) -match '^\+0$' })
            $tags = @($order | Where-Object Id -eq 'TagStrip')
            $badTags = @($tags | Where-Object { $_.Role -ne 'AXStaticText' -or -not "$($_.Value)".StartsWith('Tags: ', [StringComparison]::Ordinal) })
            $read = @($order | ForEach-Object { "$($_.Id) '$(Get-AccessibilityLabel $_)'" }) -join ' | '
            $wrong = [System.Collections.Generic.List[string]]::new()
            if ($missing.Count -gt 0) { $wrong.Add("missing: $($missing -join ', ')") }
            if (-not $inOrder) { $wrong.Add('not in the order stage, status, journal, tags, route') }
            if ($lists.Count -gt 0) { $wrong.Add("$($lists.Count) list(s) inside: $(@($lists | ForEach-Object { if ($_.Id) { $_.Id } else { '(no id)' } }) -join ', ')") }
            if ($silentTexts.Count -gt 0) { $wrong.Add("$($silentTexts.Count) text(s) that say nothing: $(@($silentTexts | ForEach-Object { if ($_.Id) { $_.Id } else { '(no id)' } }) -join ', ')") }
            if ($plusZero.Count -gt 0) { $wrong.Add("$($plusZero.Count) '+0' inside") }
            if ($badTags.Count -gt 0) { $wrong.Add("the tags are $($badTags[0].Role) '$($badTags[0].Value)', not one text 'Tags: ...'") }
            Add-Check 'the first card''s parts in reading order' ($wrong.Count -eq 0) $(
                if ($wrong.Count -gt 0) { "card '$(Get-AccessibilityLabel $card)': $($wrong -join '; '); read: $read" }
                else { "card '$(Get-AccessibilityLabel $card)', $($inside.Count) elements inside, read: $read" })
        }
    }
    @($checks)
}

# The keys of the application menu that a hands-on check of the Preview read
# on a Mac, as macOS gives them: the key (AXMenuItemCmdChar, a letter as a
# capital) and the modifiers (AXMenuItemCmdModifiers: 0 is Command alone, and
# 1 adds Shift, 2 Option, 4 Control; 8 is no Command). One record per item
# (Check, Passed, Detail), as Test-BoardAccessibility gives them.
$ApplicationMenuKeys = @(
    [pscustomobject]@{ Item = 'Settings...'; Key = ','; Modifiers = '0'; Says = 'Command-Comma' }
    [pscustomobject]@{ Item = 'Hide Others'; Key = 'H'; Modifiers = '2'; Says = 'Option-Command-H' }
    [pscustomobject]@{ Item = 'Quit'; Key = 'Q'; Modifiers = '0'; Says = 'Command-Q' }
)
function Test-ApplicationMenuKeys($Tree) {
    $items = @($Tree.Menu)
    $menuName = if ($items.Count -gt 0) { $items[0].Menu } else { '' }
    foreach ($want in $ApplicationMenuKeys) {
        $item = @($items | Where-Object { $_.Name -ceq $want.Item }) | Select-Object -First 1
        $passed = $null -ne $item -and $item.Key -eq $want.Key -and $item.Modifiers -eq $want.Modifiers
        $detail = if ($items.Count -eq 0) { "no application menu was read$(if (@($Tree.Errors).Count -gt 0) { ": $(@($Tree.Errors) -join '; ')" })" }
        elseif ($null -eq $item) { "no item '$($want.Item)' among the $($items.Count) items of '$menuName'" }
        else { "'$($item.Name)' in '$($item.Menu)': key '$($item.Key)', modifiers '$($item.Modifiers)'; wanted '$($want.Key)', '$($want.Modifiers)'" }
        [pscustomobject]@{ Check = "the application menu's $($want.Item) is $($want.Says)"; Passed = $passed; Detail = $detail }
    }
}

# Clicks the close button of the trial's main window, as a person would (the
# same as Show-TrialWindowOnMac.ps1's): the number of windows closed.
$CloseWindowScript = @'
on run argv
    set thePid to (item 1 of argv) as integer
    set closed to 0
    tell application "System Events"
        set p to first process whose unix id is thePid
        repeat with w in (every window of p)
            try
                if ((name of w) as text) starts with "PaperRoute Tracker" then
                    click (first button of w whose subrole is "AXCloseButton")
                    set closed to closed + 1
                end if
            end try
        end repeat
    end tell
    return closed as text
end run
'@
