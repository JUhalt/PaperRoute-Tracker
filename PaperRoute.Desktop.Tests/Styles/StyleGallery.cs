using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace PaperRoute.Desktop.Tests.Styles;

// The style gallery (d1 8, step 6): one page that shows each family of the
// trial's styles (buttons in each state, cards, pills, chips, tags, shelf
// and page tabs, inputs and the Board's text classes) for the maintainer's
// eye, saved as a picture in Light and in Dark by StyleGalleryTests.
//
// It lives in the test project, not in PaperRoute.Desktop: the CI build
// (Release) compiles and renders it like any other test, and a published
// trial cannot show it to a user, because the app does not contain it.
//
// States a pointer would make (hovered, pressed) are set as pseudo-classes:
// nothing moves the pointer in a headless window, so they stay, except that
// a button sets :pressed from its IsPressed when its template is applied,
// which clears it while nothing holds the button down, so a pressed specimen
// sets it again each time its template has been applied (Pressed). Focus is
// real, from the keyboard, and only one control can hold it: the button
// named "Focused". The text box and drop-down shown "focused" carry the
// pseudo-classes their focus styles select on.
//
// Every specimen has a name of its own, and so do the labels and captions
// beside them, so the sweeps (Legibility/Sweep.cs) key each element by the
// specimen it belongs to (StyleGallery/Button#PrimaryHovered/AccessText), not
// by its place in the page: a row added later renumbers nothing else, and no
// listed known failure goes stale by it
// (SweepTests.EveryGalleryElementIsKeyedByItsSpecimensName). Only the page
// itself is not named, because a named page would prefix every key.
//
// Every picture and sweep of the gallery shows it at ShownWidth by
// ShownHeight, the size that holds the whole page, so no specimen is cut
// off (StyleGalleryTests.EverySpecimenFitsTheShownSize fails a named
// control past it).
internal sealed class StyleGallery : UserControl
{
    public const int ShownWidth = 1280;

    // 1160 since Fluent's own parts (S4) were added at the foot of the left
    // column; 1020 since the page tabs (S5c) were added at the foot of the right
    // column; 960 since the card and pill classes of Appendix C (S5b) were
    // added at the foot of both columns; 900 before.
    public const int ShownHeight = 1160;

    private readonly Button _focused;

    public StyleGallery()
    {
        _focused = MakeButton("Focused", "Focused", []);

        var columns = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("700,28,*"),
        };
        var left = new StackPanel { Spacing = 6 };
        var right = new StackPanel { Spacing = 6 };
        Grid.SetColumn(right, 2);
        columns.Children.Add(left);
        columns.Children.Add(right);

        left.Children.Add(new TextBlock { Name = "PageTitle", Classes = { "page-title" }, Text = "Style gallery" });
        AddButtons(left);
        AddCards(left);
        AddNav(left);
        AddChipSizes(left);
        AddCardClasses(left);
        AddFluentParts(left);

        AddPills(right);
        AddChips(right);
        AddTags(right);
        AddTabs(right);
        AddInputs(right);
        AddBoardText(right);
        AddPillClasses(right);
        AddTabItems(right);
        AddOpenLists(right);

        var root = new Border
        {
            Padding = new Thickness(22, 14, 22, 14),
            Child = columns,
        };
        // As {DynamicResource}, so the page follows the window's theme.
        root.Bind(Border.BackgroundProperty, root.GetResourceObservable("BoardBackgroundBrush"));
        root.Bind(TextElement.ForegroundProperty, root.GetResourceObservable("PrimaryTextBrush"));
        root.Bind(TextElement.FontSizeProperty, root.GetResourceObservable("BodyFontSize"));
        Content = root;
    }

    // Gives the keyboard focus to the "Focused" button, so its focus ring shows.
    // Call once the window is shown.
    public void FocusTheFocusedButton() => _focused.Focus(NavigationMethod.Tab);

    private void AddButtons(StackPanel host)
    {
        host.Children.Add(Caption("CaptionButtons", "BUTTONS"));
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("80,Auto,Auto,Auto,Auto"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto"),
        };
        (string Name, string Text)[] heads = [("AtRest", "At rest"), ("Hovered", "Hovered"), ("Pressed", "Pressed"), ("Off", "Off")];
        for (int column = 0; column < heads.Length; column++)
        {
            Place(grid, new TextBlock { Name = "Head" + heads[column].Name, Classes = { "meta" }, Text = heads[column].Text, Margin = new Thickness(0, 0, 12, 2) }, 0, column + 1);
        }

        (string Role, string Text, string[] Classes)[] roles =
        [
            ("Secondary", "Clear", ["secondary"]),
            ("Primary", "+ Add Manuscript", ["primary"]),
            ("Quiet", "More actions", ["quiet"]),
            ("Danger", "Delete…", ["danger"]),
        ];
        for (int row = 0; row < roles.Length; row++)
        {
            string role = roles[row].Role;
            Place(grid, new TextBlock { Name = "Role" + role, Classes = { "meta" }, Text = role, VerticalAlignment = VerticalAlignment.Center }, row + 1, 0);
            Place(grid, Spaced(MakeButton(role + "AtRest", roles[row].Text, roles[row].Classes)), row + 1, 1);
            Place(grid, Spaced(With(MakeButton(role + "Hovered", roles[row].Text, roles[row].Classes), ":pointerover")), row + 1, 2);
            Place(grid, Spaced(Pressed(MakeButton(role + "Pressed", roles[row].Text, roles[row].Classes))), row + 1, 3);
            Button off = MakeButton(role + "Off", roles[row].Text, roles[row].Classes);
            off.IsEnabled = false;
            Place(grid, Spaced(off), row + 1, 4);
        }

        host.Children.Add(grid);

        var more = new WrapPanel { Orientation = Orientation.Horizontal };
        more.Children.Add(Spaced(_focused));
        more.Children.Add(Spaced(MakeButton("Compact", "Compact", ["compact"])));
        more.Children.Add(Spaced(MakeButton("QuietIcon", "···", ["quiet", "icon"])));
        more.Children.Add(Spaced(With(MakeButton("QuietIconHovered", "···", ["quiet", "icon"]), ":pointerover")));
        more.Children.Add(Spaced(MakeButton("Link", "View in Deadlines →", ["link"])));
        more.Children.Add(Spaced(With(MakeButton("LinkHovered", "Hovered link", ["link"]), ":pointerover")));
        more.Children.Add(Spaced(Pressed(MakeButton("LinkPressed", "Pressed link", ["link"]))));
        host.Children.Add(more);
    }

    // Nav (ToggleButton.nav, Button.axaml): a page of a navigation list, in
    // its states. A section of its own at the foot of the left column, not a
    // row of the buttons' grid, so nothing the gallery showed before moves.
    private static void AddNav(StackPanel host)
    {
        host.Children.Add(Caption("CaptionNav", "NAV"));
        var nav = new WrapPanel { Orientation = Orientation.Horizontal };
        nav.Children.Add(Spaced(Toggle("NavAtRest", "Board", ["nav"])));
        nav.Children.Add(Spaced(With(Toggle("NavHovered", "Hovered", ["nav"]), ":pointerover")));
        nav.Children.Add(Spaced(Pressed(Toggle("NavPressed", "Pressed", ["nav"]))));
        nav.Children.Add(Spaced(Toggle("NavChecked", "Checked", ["nav"], isChecked: true)));
        nav.Children.Add(Spaced(With(Toggle("NavCheckedHovered", "Checked, hovered", ["nav"], isChecked: true), ":pointerover")));
        ToggleButton off = Toggle("NavOff", "Off", ["nav"]);
        off.IsEnabled = false;
        nav.Children.Add(Spaced(off));
        host.Children.Add(nav);
    }

    private static void AddCards(StackPanel host)
    {
        host.Children.Add(Caption("CaptionCards", "CARDS"));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        row.Children.Add(SampleCard(
            "CardAtRest", "UNDER REVIEW", "stage-under-review", "Waiting 95 days", "warning",
            "Soil microbiomes under drought: a two-site comparison of recovery", "Journal of Examples", "secondary",
            ["closed", "closed", "current"], "3rd journal · 2 rejections", hovered: false));
        row.Children.Add(SampleCard(
            "CardHovered", "REVISION", "stage-revision", "Revision overdue by 3 days", "danger",
            "Hovered card: a title long enough to need its second line", "No target journal yet", "warning",
            ["closed", "accepted"], "2nd journal · major revision", hovered: true));
        host.Children.Add(row);

        var callout = new Border
        {
            Name = "CalloutCard",
            Classes = { "card", "callout" },
            Margin = new Thickness(0, 6, 0, 0),
            Child = new TextBlock
            {
                Text = "Callout card: your library stays on this computer. Nothing is sent anywhere unless you choose to.",
                TextWrapping = TextWrapping.Wrap,
            },
        };
        host.Children.Add(callout);

        var plain = new Border
        {
            Name = "PlainCard",
            Classes = { "card" },
            Margin = new Thickness(0, 6, 0, 0),
            Child = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    new TextBlock { Name = "PlainCardText", Text = "Plain card, with a divider below this line." },
                    new Border { Name = "PlainCardDivider", Classes = { "divider" } },
                    new TextBlock { Name = "PlainCardMeta", Classes = { "meta" }, Text = "Meta text under the divider" },
                },
            },
        };
        host.Children.Add(plain);
    }

    // A card as the Board draws one; name prefixes the names of its parts.
    private static Border SampleCard(
        string name, string stage, string stageClass, string status, string statusTone, string title,
        string journal, string journalTone, string[] dots, string route, bool hovered)
    {
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        top.Children.Add(Pill(name + "Stage", stage, stageClass));
        var statusText = new TextBlock
        {
            Name = name + "Status",
            Classes = { "status", statusTone },
            Text = status,
            Margin = new Thickness(8, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(statusText, 1);
        top.Children.Add(statusText);
        Button more = MakeButton(name + "More", "···", ["quiet", "icon"]);
        Grid.SetColumn(more, 2);
        top.Children.Add(more);

        var titleButton = new Button
        {
            Name = name + "Title",
            Classes = { "link", "card-title" },
            Margin = new Thickness(0, 8, 0, 0),
            Height = 40,
            VerticalContentAlignment = VerticalAlignment.Top,
            Content = new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis },
        };

        var journalRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 4, 0, 0) };
        journalRow.Children.Add(new TextBlock { Name = name + "Journal", Classes = { "journal", journalTone }, Text = journal, VerticalAlignment = VerticalAlignment.Center });
        var tags = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        tags.Children.Add(TagChip(name + "TagSoil", "soil", "tag-teal"));
        tags.Children.Add(TagChip(name + "TagMore", "+2", "tag-slate"));
        Grid.SetColumn(tags, 1);
        journalRow.Children.Add(tags);

        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(0, 8, 0, 0) };
        var dotRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        foreach (string dot in dots)
        {
            dotRow.Children.Add(new Ellipse { Classes = { "route-dot", dot } });
        }

        footer.Children.Add(dotRow);
        var routeText = new TextBlock { Name = name + "Route", Classes = { "meta" }, Text = route, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(routeText, 1);
        footer.Children.Add(routeText);
        Button view = MakeButton(name + "ViewRoute", "View route →", ["link"]);
        view.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(view, 2);
        footer.Children.Add(view);

        var card = new Border
        {
            Name = name,
            Classes = { "card", "interactive" },
            Width = 314,
            Child = new StackPanel
            {
                Children =
                {
                    top,
                    titleButton,
                    journalRow,
                    new Border { Name = name + "Divider", Classes = { "divider" }, Margin = new Thickness(0, 12, 0, 0) },
                    footer,
                },
            },
        };
        return hovered ? With(card, ":pointerover") : card;
    }

    private static void AddPills(StackPanel host)
    {
        host.Children.Add(Caption("CaptionPills", "PILLS"));
        var row = new WrapPanel();
        (string Text, string Class)[] stages =
        [
            ("IDEA", "stage-idea"), ("DRAFT", "stage-draft"), ("SUBMITTED", "stage-submitted"), ("UNDER REVIEW", "stage-under-review"),
            ("REVISION", "stage-revision"), ("ACCEPTED", "stage-accepted"), ("IN PRESS", "stage-in-press"), ("PUBLISHED", "stage-published"),
        ];
        foreach ((string text, string cls) in stages)
        {
            row.Children.Add(Spaced(Pill("Pill" + Pascal(cls), text, cls)));
        }

        row.Children.Add(Spaced(Pill("PillCount", "3", "count")));
        row.Children.Add(Spaced(Pill("PillAccent", "ACCENT", "accent")));
        row.Children.Add(Spaced(Pill("PillCountWarning", "2", "count", "warning")));
        row.Children.Add(Spaced(Pill("PillCountDanger", "1", "count", "danger")));
        host.Children.Add(row);
    }

    private static void AddChips(StackPanel host)
    {
        host.Children.Add(Caption("CaptionChips", "CHIPS (AT REST, THEN HOVERED)"));
        (string Name, string Text, string[] Classes)[] chips =
        [
            ("ChipNoTarget", "1 no target journal", []),
            ("ChipRevisionsDue", "2 revisions due soon", ["warning"]),
            ("ChipRejected", "1 rejected in last 30 days", ["danger"]),
            ("ChipWaiting", "1 waiting 90+ days", ["warning", "active"]),
        ];
        var rest = new WrapPanel();
        var hovered = new WrapPanel();
        foreach ((string name, string text, string[] classes) in chips)
        {
            rest.Children.Add(Spaced(Chip(name, text, classes)));
            hovered.Children.Add(Spaced(With(Chip(name + "Hovered", text, classes), ":pointerover")));
        }

        host.Children.Add(rest);
        host.Children.Add(hovered);

        var others = new WrapPanel();
        var toggled = new ToggleButton { Name = "ToggleChipChecked", Classes = { "chip" }, Content = "Toggle chip, checked", IsChecked = true };
        others.Children.Add(Spaced(toggled));
        others.Children.Add(Spaced(new ToggleButton { Name = "ToggleChip", Classes = { "chip" }, Content = "Toggle chip" }));
        Button off = Chip("ChipOff", "Off chip", []);
        off.IsEnabled = false;
        others.Children.Add(Spaced(off));
        host.Children.Add(others);
    }

    // The chip sizes (Chip.axaml): compact, and the tag chip (a toggle), each
    // at rest, hovered and off, the tag chip checked too. At the foot of the
    // left column, as the nav row is, so nothing the gallery showed before
    // moves.
    private static void AddChipSizes(StackPanel host)
    {
        host.Children.Add(Caption("CaptionChipSizes", "CHIP SIZES (COMPACT, TAG)"));
        var sizes = new WrapPanel();
        sizes.Children.Add(Spaced(Chip("ChipCompact", "Compact", ["compact"])));
        sizes.Children.Add(Spaced(With(Chip("ChipCompactHovered", "Hovered", ["compact"]), ":pointerover")));
        Button compactOff = Chip("ChipCompactOff", "Off", ["compact"]);
        compactOff.IsEnabled = false;
        sizes.Children.Add(Spaced(compactOff));
        sizes.Children.Add(Spaced(Toggle("TagChip", "Tag chip", ["chip", "tag"])));
        sizes.Children.Add(Spaced(Toggle("TagChipChecked", "Checked", ["chip", "tag"], isChecked: true)));
        sizes.Children.Add(Spaced(With(Toggle("TagChipHovered", "Hovered", ["chip", "tag"]), ":pointerover")));
        ToggleButton tagOff = Toggle("TagChipOff", "Off", ["chip", "tag"]);
        tagOff.IsEnabled = false;
        sizes.Children.Add(Spaced(tagOff));
        host.Children.Add(sizes);
    }

    // The card classes of Appendix C.3 the Board does not use (Card.axaml):
    // compact, titled, selected, the two stripes, and the info and warning
    // callouts. At the foot of the left column, so nothing the gallery showed
    // before moves.
    private static void AddCardClasses(StackPanel host)
    {
        host.Children.Add(Caption("CaptionCardClasses", "CARD CLASSES"));
        var cards = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        cards.Children.Add(TopAligned(Card("CardCompact", ["compact"], new TextBlock { Text = "Compact tile" })));
        cards.Children.Add(TopAligned(Card(
            "CardTitled",
            ["titled"],
            new StackPanel
            {
                Children =
                {
                    new TextBlock { Name = "CardTitledTitle", Classes = { "card-title" }, Text = "Titled card" },
                    new TextBlock { Name = "CardTitledBody", Text = "A SemiBold heading" },
                },
            })));
        cards.Children.Add(TopAligned(Card("CardSelected", ["selected"], new TextBlock { Text = "Selected card" })));
        cards.Children.Add(TopAligned(StripedCard("CardStripeDanger", "danger", "Danger stripe")));
        cards.Children.Add(TopAligned(StripedCard("CardStripeWarning", "warning", "Warning stripe")));
        host.Children.Add(cards);

        var callouts = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        callouts.Children.Add(Card("CalloutInfo", ["callout", "info"], new TextBlock { Text = "Info callout: a note about this page." }));
        callouts.Children.Add(Card("CalloutWarning", ["callout", "warning"], new TextBlock { Text = "Warning callout: check this first." }));
        host.Children.Add(callouts);
    }

    // Fluent's own parts, which the Fluent bridge colours (FluentBridge;
    // decision 10): a card's menu as a presenter hosted in the page, with an
    // item at rest, one hovered (:selected, as a pointer or the arrow keys
    // select it), and the card menu's separator and off "Delete…"; a tooltip, open; and a
    // scroller whose bar never hides, so the expanded bar, its track, thumb
    // and arrows, is drawn. A menu and a tooltip are popups in the app, which
    // only open on a click or a hover the sweeps do not make
    // (HeadlessLimits.md, row 6), so the rules judge these hosted ones, and
    // FluentPopupTests compare the real card menu with this one. A menu is
    // walked with the arrow keys, not Tab, and its items show where the keys
    // are by the hovered look (MenuItemHovered), so they are not tab stops
    // here: R9's focus walk would only take that look off by hand. At the
    // foot of the left column, so nothing the gallery showed before moves.
    private static void AddFluentParts(StackPanel host)
    {
        host.Children.Add(Caption("CaptionFluentParts", "MENU (REST, HOVERED, SEPARATOR, OFF), TOOLTIP, SCROLL BAR"));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };

        var off = new MenuItem { Name = "MenuItemOff", Header = "Delete…", Classes = { "danger" }, IsEnabled = false };
        var menu = new MenuFlyoutPresenter
        {
            Name = "MenuSpecimen",
            Width = 200,
            VerticalAlignment = VerticalAlignment.Top,
            Items =
            {
                new MenuItem { Name = "MenuItemAtRest", Header = "Move to a stage" },
                With(new MenuItem { Name = "MenuItemHovered", Header = "Hovered item" }, ":selected"),
                new Separator { Name = "MenuSeparator" },
                off,
            },
        };
        foreach (MenuItem item in menu.Items.OfType<MenuItem>())
        {
            KeyboardNavigation.SetIsTabStop(item, false);
        }

        row.Children.Add(menu);

        row.Children.Add(With(
            new ToolTip
            {
                Name = "ToolTipSpecimen",
                Content = "Search the board (Ctrl+F)",
                VerticalAlignment = VerticalAlignment.Top,
            },
            ":open"));

        var lines = new StackPanel { Name = "ScrollSpecimenLines" };
        for (int line = 1; line <= 8; line++)
        {
            lines.Children.Add(new TextBlock { Text = $"Scrolled line {line}", Margin = new Thickness(8, 2, 24, 2) });
        }

        row.Children.Add(new ScrollViewer
        {
            Name = "ScrollSpecimen",
            Width = 180,
            Height = 96,
            VerticalAlignment = VerticalAlignment.Top,
            AllowAutoHide = false,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            Content = lines,
        });
        host.Children.Add(row);
    }

    private static void AddTags(StackPanel host)
    {
        host.Children.Add(Caption("CaptionTags", "TAGS"));
        var row = new WrapPanel();
        foreach (string palette in new[] { "teal", "blue", "violet", "rose", "amber", "green", "slate", "orange" })
        {
            row.Children.Add(Spaced(TagChip("Tag" + Pascal(palette), palette, "tag-" + palette)));
        }

        row.Children.Add(Spaced(TagChip("TagSlateCount", "+3", "tag-slate")));
        host.Children.Add(row);
    }

    private static void AddTabs(StackPanel host)
    {
        host.Children.Add(Caption("CaptionTabs", "TABS (PUBLISHED HOVERED, THE LAST OFF)"));
        var strip = new TabStrip { Name = "Tabs" };
        strip.Items.Add(Tab("TabPipeline", "Pipeline", "3 of 167"));
        strip.Items.Add(With(Tab("TabPublishedHovered", "Published", "272"), ":pointerover"));
        strip.Items.Add(Tab("TabFileDrawer", "File Drawer", "61"));
        // Off: the tab family's off look (Tabs.axaml), for R8's off column.
        TabStripItem off = Tab("TabOff", "Off", "0");
        off.IsEnabled = false;
        strip.Items.Add(off);
        strip.SelectedIndex = 0;
        var bar = new Grid();
        bar.Children.Add(new Border { Name = "TabsHairline", Classes = { "hairline" } });
        bar.Children.Add(strip);
        host.Children.Add(bar);
    }

    private static void AddInputs(StackPanel host)
    {
        host.Children.Add(Caption("CaptionInputs", "INPUTS (REST, FOCUSED, OFF)"));
        var boxes = new WrapPanel();
        boxes.Children.Add(Spaced(new TextBox { Name = "TextBoxAtRest", Width = 220, PlaceholderText = "Search titles, journals, authors" }));
        boxes.Children.Add(Spaced(With(new TextBox { Name = "TextBoxFocused", Width = 120, Text = "drought" }, ":focus", ":focus-within")));
        boxes.Children.Add(Spaced(new TextBox { Name = "TextBoxOff", Width = 90, Text = "Off", IsEnabled = false }));
        host.Children.Add(boxes);

        var lists = new WrapPanel();
        lists.Children.Add(Spaced(Combo("ComboAtRest", "All stages (7)")));
        lists.Children.Add(Spaced(With(Combo("ComboFocused", "Sort: Current order"), ":focus-within", ":focus")));
        ComboBox off = Combo("ComboOff", "Off list");
        off.IsEnabled = false;
        lists.Children.Add(Spaced(off));
        host.Children.Add(lists);
    }

    private static void AddBoardText(StackPanel host)
    {
        host.Children.Add(Caption("CaptionBoardText", "BOARD TEXT"));
        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        title.Children.Add(new TextBlock { Name = "BoardTitle", Classes = { "page-title" }, Text = "Board" });
        title.Children.Add(new TextBlock { Name = "BoardCaption", Classes = { "caption" }, Text = "NEEDS ATTENTION", VerticalAlignment = VerticalAlignment.Center });
        host.Children.Add(title);

        var statuses = new WrapPanel();
        statuses.Children.Add(Spaced(new TextBlock { Name = "StatusDanger", Classes = { "status", "danger" }, Text = "Revision overdue by 3 days" }));
        statuses.Children.Add(Spaced(new TextBlock { Name = "StatusWarning", Classes = { "status", "warning" }, Text = "Waiting 95 days" }));
        statuses.Children.Add(Spaced(new TextBlock { Name = "StatusMuted", Classes = { "status", "muted" }, Text = "12 days" }));
        statuses.Children.Add(Spaced(new TextBlock { Name = "JournalSecondary", Classes = { "journal", "secondary" }, Text = "Journal of Examples" }));
        statuses.Children.Add(Spaced(new TextBlock { Name = "JournalWarning", Classes = { "journal", "warning" }, Text = "No target journal yet" }));
        statuses.Children.Add(Spaced(new TextBlock { Name = "JournalMuted", Classes = { "journal", "muted" }, Text = "No target journal" }));
        statuses.Children.Add(Spaced(new TextBlock { Name = "MetaText", Classes = { "meta" }, Text = "Not yet submitted" }));
        host.Children.Add(statuses);

        var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        foreach (string dot in new[] { "closed", "closed", "current", "accepted" })
        {
            dots.Children.Add(new Ellipse { Classes = { "route-dot", dot } });
        }

        var dotRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        dotRow.Children.Add(dots);
        dotRow.Children.Add(new TextBlock { Name = "RouteDotsLabel", Classes = { "meta" }, Text = "Route dots: closed, closed, current, accepted" });
        host.Children.Add(dotRow);

        // A shelf's empty message, as the Board draws it: a plain label on the board background (Form1.vb CreateEmptyLabel).
        host.Children.Add(new TextBlock { Name = "EmptyMessage", Classes = { "empty" }, Text = "Nothing in progress. Choose + Add Manuscript to start one." });
        host.Children.Add(new Border
        {
            Name = "Banner",
            Classes = { "banner" },
            Child = new TextBlock { Text = "Example library: a fictional research group's manuscripts, to explore and to teach with." },
        });
        host.Children.Add(new Border
        {
            Name = "NoticeStrip",
            Classes = { "notice-strip" },
            Child = new TextBlock { Text = "Notice strip: Loaded 7 manuscript(s)." },
        });
    }

    // The pill classes the Board does not use (Pill.axaml): Appendix C.4's
    // success, info and icon classes, and the inventory's neutral tone
    // (section 7.3). At the foot of the right column, so nothing the gallery
    // showed before moves.
    private static void AddPillClasses(StackPanel host)
    {
        host.Children.Add(Caption("CaptionPillClasses", "PILL CLASSES (NEUTRAL, SUCCESS, INFO, ICON)"));
        var row = new WrapPanel();
        row.Children.Add(Spaced(Pill("PillNeutral", "NEUTRAL", "neutral")));
        row.Children.Add(Spaced(Pill("PillSuccess", "SUCCESS", "success")));
        row.Children.Add(Spaced(Pill("PillInfo", "INFO", "info")));
        row.Children.Add(Spaced(Pill("PillIcon", "R", "icon")));
        host.Children.Add(row);
    }

    // A page's tabs (TabItem in a TabControl), which take the shelf tabs'
    // look (Tabs.axaml), in the same states as the shelf's row: selected,
    // hovered, at rest and off. At the foot of the right column, so nothing
    // the gallery showed before moves. No tab has a page, so the control
    // draws its tabs alone, on the hairline as the shelf's do.
    private static void AddTabItems(StackPanel host)
    {
        host.Children.Add(Caption("CaptionTabItems", "PAGE TABS (PUBLISHED HOVERED, THE LAST OFF)"));
        var tabs = new TabControl { Name = "TabItems", Padding = default };
        tabs.Items.Add(PageTab("TabItemPipeline", "Pipeline", "3 of 167"));
        tabs.Items.Add(With(PageTab("TabItemPublishedHovered", "Published", "272"), ":pointerover"));
        tabs.Items.Add(PageTab("TabItemFileDrawer", "File Drawer", "61"));
        TabItem off = PageTab("TabItemOff", "Off", "0");
        off.IsEnabled = false;
        tabs.Items.Add(off);
        tabs.SelectedIndex = 0;
        var bar = new Grid();
        bar.Children.Add(new Border { Name = "TabItemsHairline", Classes = { "hairline" } });
        bar.Children.Add(tabs);
        host.Children.Add(bar);
    }

    // The rows of an open drop-down list (#507): chosen, pointed, at rest,
    // and the chosen row pointed. The rows stand here without their popup: an
    // open popup is a layer of its own over the page, closes when the page's
    // focus moves, and only one is open at a time. The border has the popup's
    // own colours (Fluent's keys, as FluentBridge gives them), and the rows
    // are the list's own item control, so every style of an open list's rows
    // holds here too; InputLookTests judges a list that is really open. The
    // rows are walked with the arrow keys, so, as the menu's items above,
    // they are no tab stops. At the foot of the right column, so nothing the
    // gallery showed before moves.
    private static void AddOpenLists(StackPanel host)
    {
        host.Children.Add(Caption("CaptionOpenLists", "OPEN LIST (CHOSEN, HOVERED, REST; CHOSEN AND HOVERED)"));
        var lists = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        lists.Children.Add(OpenList(
            "OpenList",
            ListRow("ListRowChosen", "All stages (7)", chosen: true),
            With(ListRow("ListRowHovered", "Hovered row"), ":pointerover"),
            ListRow("ListRowAtRest", "Draft (2)")));
        lists.Children.Add(OpenList(
            "OpenListPointedAtItsChoice",
            With(ListRow("ListRowChosenHovered", "Chosen, hovered", chosen: true), ":pointerover"),
            ListRow("ListRowBeside", "Draft (2)")));
        host.Children.Add(lists);
    }

    private static Border OpenList(string name, params ComboBoxItem[] rows)
    {
        var stack = new StackPanel { Name = name + "Rows" };
        stack.Children.AddRange(rows);
        var border = new Border
        {
            Name = name,
            Width = 190,
            Padding = new Thickness(0, 4),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Top,
            Child = stack,
        };
        border.Bind(Border.BackgroundProperty, border.GetResourceObservable("ComboBoxDropDownBackground"));
        border.Bind(Border.BorderBrushProperty, border.GetResourceObservable("ComboBoxDropDownBorderBrush"));
        return border;
    }

    private static ComboBoxItem ListRow(string name, string text, bool chosen = false)
    {
        var row = new ComboBoxItem { Name = name, Content = text, IsSelected = chosen };
        KeyboardNavigation.SetIsTabStop(row, false);
        return row;
    }

    private static TextBlock Caption(string name, string text) =>
        new() { Name = name, Classes = { "caption" }, Text = text, Margin = new Thickness(0, 8, 0, 2) };

    private static Button MakeButton(string name, string text, string[] classes)
    {
        var button = new Button { Name = name, Content = text };
        button.Classes.AddRange(classes);
        return button;
    }

    private static ToggleButton Toggle(string name, string text, string[] classes, bool isChecked = false)
    {
        var toggle = new ToggleButton { Name = name, Content = text, IsChecked = isChecked };
        toggle.Classes.AddRange(classes);
        return toggle;
    }

    private static Button Chip(string name, string text, string[] classes)
    {
        Button chip = MakeButton(name, text, ["chip"]);
        chip.Classes.AddRange(classes);
        return chip;
    }

    private static Border Pill(string name, string text, params string[] classes)
    {
        var pill = new Border { Name = name, Child = new TextBlock { Text = text } };
        pill.Classes.Add("pill");
        pill.Classes.AddRange(classes);
        return pill;
    }

    private static Border Card(string name, string[] classes, Control child)
    {
        var card = new Border { Name = name, Child = child };
        card.Classes.Add("card");
        card.Classes.AddRange(classes);
        return card;
    }

    // A card with a stripe in the tone (Card.axaml): the stripe and the
    // text side by side in a Panel, the card's child.
    private static Border StripedCard(string name, string tone, string text) =>
        Card(name, ["striped"], new Panel
        {
            Children =
            {
                new Border { Name = name + "Stripe", Classes = { "card-stripe", tone } },
                new TextBlock { Text = text },
            },
        });

    private static T TopAligned<T>(T control)
        where T : Control
    {
        control.VerticalAlignment = VerticalAlignment.Top;
        return control;
    }

    private static Border TagChip(string name, string text, string palette) =>
        new() { Name = name, Classes = { "tag", palette }, Child = new TextBlock { Text = text }, VerticalAlignment = VerticalAlignment.Center };

    private static TabStripItem Tab(string name, string label, string count) => new()
    {
        Name = name,
        Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                new TextBlock { Name = name + "Label", Text = label },
                new TextBlock { Name = name + "Count", Classes = { "tab-count" }, Text = count },
            },
        },
    };

    // A page's tab, its header as the shelf tab's content (Tab).
    private static TabItem PageTab(string name, string label, string count) => new()
    {
        Name = name,
        Header = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                new TextBlock { Name = name + "Label", Text = label },
                new TextBlock { Name = name + "Count", Classes = { "tab-count" }, Text = count },
            },
        },
    };

    private static ComboBox Combo(string name, string item)
    {
        var combo = new ComboBox { Name = name, Width = 190 };
        combo.Items.Add(item);
        combo.SelectedIndex = 0;
        return combo;
    }

    // A class name as a part of a specimen's name: "stage-in-press" gives "StageInPress".
    private static string Pascal(string name) =>
        string.Concat(name.Split('-').Select(word => char.ToUpperInvariant(word[0]) + word[1..]));

    private static void Place(Grid grid, Control control, int row, int column)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }

    private static T Spaced<T>(T control)
        where T : Control
    {
        control.Margin = new Thickness(0, 4, 10, 4);
        return control;
    }

    // Sets pseudo-classes a pointer or focus would set.
    private static T With<T>(T control, params string[] pseudoClasses)
        where T : StyledElement
    {
        var pseudo = (IPseudoClasses)control.Classes;
        foreach (string name in pseudoClasses)
        {
            pseudo.Set(name, true);
        }

        return control;
    }

    // A pressed specimen: hovered and pressed. Avalonia's Button sets :pressed
    // from its IsPressed when its template is applied (Button.OnApplyTemplate
    // at 12.1.6). IsPressed cannot be set from outside and nothing presses a
    // button in a headless window, so a :pressed set here alone is cleared at
    // the first layout, once the window is shown, and the specimen drew as
    // hovered (#463). So :pressed is set again each time the template has been
    // applied.
    //
    // Nothing else is needed: a press shows at once, as the app's styles
    // draw it (#472), so the face holds its pressed brush from the moment
    // its template is applied, with its transition left on. Before that fix
    // this helper took the face's transition away, because the press eased
    // and nothing in a headless window can be relied on to finish an easing.
    // If a pressed rule eases again, the gallery says so where the pressed
    // brush differs from the hovered one (PrimaryPressed, LinkPressed:
    // GalleryStateTests.NoStateSpecimenEasesIntoItsState and
    // EveryPressedSpecimenDrawsItsPressedBrush); where the two are one
    // brush, nothing in the gallery changes, and
    // GalleryStateTests.EveryButtonClassShowsAPressAtOnce says so for every
    // class.
    private static Button Pressed(Button button)
    {
        With(button, ":pointerover", ":pressed");
        button.TemplateApplied += (_, _) => ((IPseudoClasses)button.Classes).Set(":pressed", true);
        return button;
    }
}
