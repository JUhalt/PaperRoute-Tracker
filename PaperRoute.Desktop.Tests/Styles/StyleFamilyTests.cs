using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Styles;
using PaperRoute.Desktop.Tests.Legibility;

namespace PaperRoute.Desktop.Tests.Styles;

// Headless checks of the styles as the running app loads them.
[TestClass]
public sealed class StyleFamilyTests
{
    // Appendix C's classes of the five families (C.2 buttons, C.3 cards, C.4
    // pills, C.5 chips, C.6 tabs; the harness design, part 3.2), each as the
    // control it styles and the classes one specimen carries together. A
    // Button entry is met by a toggle too, as the chip family styles both; a
    // ToggleButton entry only by a toggle. C.6 styles a page's TabItem, with
    // no class; the trial's selectors give the shelf's TabStripItem the same
    // look (Tabs.axaml), so both are entries, with no classes. A card's
    // stripe is an element of its own (Card.axaml), so its tones are entries
    // of Border.card-stripe, where Appendix C.3 writes the card classes
    // stripe-danger and stripe-warning. The pill's neutral tone
    // is not one of Appendix C.4's classes but the inventory's (section
    // 7.3), held here with them.
    private static readonly (Type Control, string[] Classes)[] s_appendixCClasses =
    [
        (typeof(Button), ["secondary"]),
        (typeof(Button), ["primary"]),
        (typeof(Button), ["quiet"]),
        (typeof(Button), ["danger"]),
        (typeof(Button), ["compact"]),
        (typeof(Button), ["quiet", "icon"]),
        (typeof(ToggleButton), ["nav"]),
        (typeof(Border), ["card"]),
        (typeof(Border), ["card", "compact"]),
        (typeof(Border), ["card", "titled"]),
        (typeof(TextBlock), ["card-title"]),
        (typeof(Border), ["card", "interactive"]),
        (typeof(Border), ["card", "selected"]),
        (typeof(Border), ["card", "striped"]),
        (typeof(Border), ["card-stripe", "danger"]),
        (typeof(Border), ["card-stripe", "warning"]),
        (typeof(Border), ["card", "callout"]),
        (typeof(Border), ["card", "callout", "info"]),
        (typeof(Border), ["card", "callout", "warning"]),
        (typeof(Border), ["pill"]),
        (typeof(Border), ["pill", "count"]),
        (typeof(Border), ["pill", "neutral"]),
        (typeof(Border), ["pill", "accent"]),
        (typeof(Border), ["pill", "success"]),
        (typeof(Border), ["pill", "warning"]),
        (typeof(Border), ["pill", "danger"]),
        (typeof(Border), ["pill", "info"]),
        (typeof(Border), ["pill", "icon"]),
        (typeof(Border), ["pill", "stage-idea"]),
        (typeof(Border), ["pill", "stage-draft"]),
        (typeof(Border), ["pill", "stage-submitted"]),
        (typeof(Border), ["pill", "stage-under-review"]),
        (typeof(Border), ["pill", "stage-revision"]),
        (typeof(Border), ["pill", "stage-accepted"]),
        (typeof(Border), ["pill", "stage-in-press"]),
        (typeof(Border), ["pill", "stage-published"]),
        (typeof(ToggleButton), ["chip"]),
        (typeof(Button), ["chip", "warning"]),
        (typeof(Button), ["chip", "danger"]),
        (typeof(Button), ["chip", "compact"]),
        (typeof(ToggleButton), ["chip", "tag"]),
        (typeof(TabStripItem), []),
        (typeof(TabItem), []),
    ];

    // Every class Appendix C adds has a specimen in the style gallery the day
    // it lands, so the sweeps (R5, R7, R8, R9) judge it. The check's own
    // teeth: a made-up class is reported, and nothing else.
    [TestMethod]
    public void EveryAppendixCClassHasAGallerySpecimen()
    {
        (List<string> missing, List<string> madeUp) = Headless.Run(() =>
        {
            List<Control> specimens = [.. new StyleGallery().GetLogicalDescendants().OfType<Control>()];
            return (MissingSpecimens(specimens, s_appendixCClasses), MissingSpecimens(specimens, [.. s_appendixCClasses, (typeof(Button), ["no-such-class"])]));
        });

        Assert.IsEmpty(missing, "Appendix C classes with no specimen in the style gallery: " + string.Join(", ", missing));
        CollectionAssert.AreEqual(new[] { "Button.no-such-class" }, madeUp, "The check reports a class no specimen carries.");
    }

    // The entries no control of the list meets, as selectors ("ToggleButton.chip.tag").
    private static List<string> MissingSpecimens(IReadOnlyList<Control> controls, IEnumerable<(Type Control, string[] Classes)> entries) =>
        [.. entries
            .Where(entry => !controls.Any(control => entry.Control.IsInstanceOfType(control) && entry.Classes.All(control.Classes.Contains)))
            .Select(entry => entry.Control.Name + string.Concat(entry.Classes.Select(name => "." + name)))];

    // Tabs.axaml selects Fluent's TabStripItem parts by name and type
    // (inventory :1258 asks for this check against the pinned version). The
    // check is on the built control: a TabStrip is shown and the template
    // children of a TabStripItem are read, so it holds for the Avalonia package
    // the tests are built with (12.1.6), not for what the docs say.
    [TestMethod]
    public void TabStripItemHasTheFluentPartsTabsAxamlTargets()
    {
        IReadOnlyList<string> parts = Headless.Run(() =>
        {
            var strip = new TabStrip();
            strip.Items.Add(new TabStripItem { Content = "Pipeline" });
            strip.Items.Add(new TabStripItem { Content = "Published" });
            strip.SelectedIndex = 0;
            var window = new Window { Width = 400, Height = 120, Content = strip };
            window.Show();
            try
            {
                TabStripItem item = strip.GetVisualDescendants().OfType<TabStripItem>().First();
                return item.GetVisualDescendants()
                    .OfType<StyledElement>()
                    .Where(element => element.TemplatedParent == item && !string.IsNullOrEmpty(element.Name))
                    .Select(element => element.GetType().Name + "#" + element.Name)
                    .ToList();
            }
            finally
            {
                window.Close();
            }
        });

        string found = string.Join(", ", parts);
        Assert.Contains("Border#PART_LayoutRoot", parts, "Found: " + found);
        Assert.Contains("Border#PART_SelectedPipe", parts, "Found: " + found);
        Assert.Contains("ContentPresenter#PART_ContentPresenter", parts, "Found: " + found);
    }

    // The same check for a page's tab (inventory :1258): Tabs.axaml selects
    // TabItem's PART_LayoutRoot, PART_SelectedPipe and PART_ContentPresenter,
    // as it does TabStripItem's. A TabControl is shown and the template
    // children of a TabItem are read; it fails when the Avalonia package the
    // tests are built with draws a TabItem without one of the three, which a
    // selector of Tabs.axaml would then reach in vain.
    [TestMethod]
    public void TabItemHasTheFluentPartsTabsAxamlTargets()
    {
        IReadOnlyList<string> parts = Headless.Run(() =>
        {
            var tabs = new TabControl();
            tabs.Items.Add(new TabItem { Header = "Pipeline" });
            tabs.Items.Add(new TabItem { Header = "Published" });
            tabs.SelectedIndex = 0;
            var window = new Window { Width = 400, Height = 120, Content = tabs };
            window.Show();
            try
            {
                TabItem item = tabs.GetVisualDescendants().OfType<TabItem>().First();
                return item.GetVisualDescendants()
                    .OfType<StyledElement>()
                    .Where(element => element.TemplatedParent == item && !string.IsNullOrEmpty(element.Name))
                    .Select(element => element.GetType().Name + "#" + element.Name)
                    .ToList();
            }
            finally
            {
                window.Close();
            }
        });

        string found = string.Join(", ", parts);
        Assert.Contains("Border#PART_LayoutRoot", parts, "Found: " + found);
        Assert.Contains("Border#PART_SelectedPipe", parts, "Found: " + found);
        Assert.Contains("ContentPresenter#PART_ContentPresenter", parts, "Found: " + found);
    }

    // A page's tab looks like a shelf's tab (Tabs.axaml names both in every
    // selector; question 7: the trial's look, one look for shelf and page
    // tabs). A TabStrip and a TabControl with the same five tabs (selected,
    // hovered, pressed, at rest, off) are shown in each of the six theme
    // cases, and the values listed in TabLook are read from each tab and its
    // parts and compared. The teeth: a TabItem whose selected tab is drawn
    // Normal, whose underline is inset 8 px at each end or rounded, whose
    // cursor is the arrow, whose fill is not transparent, whose layout root
    // is filled when pressed, or whose focus ring has no margin must each be
    // reported.
    [TestMethod]
    public void TabItemLooksLikeTabStripItem()
    {
        Selector selectedPipe(Selector? selector) => selector.OfType<TabItem>().Class(":selected").Template().OfType<Border>().Name("PART_SelectedPipe");
        // Built in the headless application, as a cursor needs its platform.
        (IStyle Style, string Expected)[] Teeth() =>
        [
            (new Style(selector => selector.OfType<TabItem>().Class(":selected")) { Setters = { new Setter(TemplatedControl.FontWeightProperty, FontWeight.Normal) } },
             "Light: Pipeline (selected): FontWeight: TabStripItem Bold, TabItem Normal"),
            (new Style(selectedPipe) { Setters = { new Setter(Layoutable.MarginProperty, new Thickness(8, 0, 8, 0)) } },
             "Light: Pipeline (selected): underline place: TabStripItem 0, "),
            (new Style(selectedPipe) { Setters = { new Setter(Layoutable.MarginProperty, new Thickness(8, 0, 8, 0)) } },
             "Light: Pipeline (selected): underline Size: TabStripItem "),
            (new Style(selectedPipe) { Setters = { new Setter(Border.CornerRadiusProperty, new CornerRadius(2)) } },
             "Light: Pipeline (selected): underline CornerRadius: TabStripItem 0,0,0,0, TabItem 2,2,2,2"),
            (new Style(selector => selector.OfType<TabItem>()) { Setters = { new Setter(InputElement.CursorProperty, new Cursor(StandardCursorType.Arrow)) } },
             "Light: File Drawer (at rest): Cursor: TabStripItem Hand, TabItem Arrow"),
            (new Style(selector => selector.OfType<TabItem>()) { Setters = { new Setter(TemplatedControl.BackgroundProperty, Brushes.Red) } },
             "Light: File Drawer (at rest): Background: TabStripItem Transparent, TabItem Red"),
            (new Style(selector => selector.OfType<TabItem>().Class(":pressed").Template().OfType<Border>().Name("PART_LayoutRoot")) { Setters = { new Setter(Border.BackgroundProperty, Brushes.Red) } },
             "Light: Submitted (pressed): layout root Background: TabStripItem Transparent, TabItem Red"),
            (new Style(selector => selector.OfType<TabItem>()) { Setters = { new Setter(Control.FocusAdornerProperty, new FuncTemplate<Control>(() => new Border { BorderThickness = new Thickness(2) })) } },
             "Light: File Drawer (at rest): focus ring Margin: TabStripItem 0,1,0,4, TabItem 0,0,0,0"),
            // The same ring has no border brush, so this line shows that the built rings' brushes resolve.
            (new Style(selector => selector.OfType<TabItem>()) { Setters = { new Setter(Control.FocusAdornerProperty, new FuncTemplate<Control>(() => new Border { BorderThickness = new Thickness(2) })) } },
             "Light: File Drawer (at rest): focus ring ink: TabStripItem #"),
        ];
        (List<string> differences, List<string> unreported) = Headless.Run(() =>
            (ThemeCase.All.SelectMany(themeCase => TabLookDifferences(themeCase, null)).ToList(),
             Teeth().Select(tooth => (tooth.Expected, Found: TabLookDifferences(ThemeCase.Light, tooth.Style)))
                 .Where(tooth => !tooth.Found.Any(line => line.StartsWith(tooth.Expected, StringComparison.Ordinal)))
                 .Select(tooth => tooth.Expected + "... not among:" + Environment.NewLine + "  " + string.Join(Environment.NewLine + "  ", tooth.Found))
                 .ToList()));

        Assert.IsEmpty(differences, "Where a TabItem looks unlike a TabStripItem:" + Environment.NewLine + string.Join(Environment.NewLine, differences));
        Assert.IsEmpty(unreported, "Teeth the check did not report:" + Environment.NewLine + string.Join(Environment.NewLine, unreported));
    }

    // The values of the shelf's and the page's tabs that differ, in one theme
    // case, with an extra style on the window when one is given; one line
    // each: "<case>: <tab> (<state>): <value>: TabStripItem <a>, TabItem <b>".
    private static List<string> TabLookDifferences(ThemeCase themeCase, IStyle? extra)
    {
        (string Label, string Count, string State)[] tabs =
        [
            ("Pipeline", "3 of 167", "selected"), ("Published", "272", "hovered"), ("Submitted", "9", "pressed"), ("File Drawer", "61", "at rest"), ("Off", "0", "off"),
        ];
        themeCase.Apply(Application.Current!);
        var strip = new TabStrip();
        var control = new TabControl { Padding = default };
        // The focus rings are built here, out of sight, so that their brushes resolve in this theme case.
        var rings = new StackPanel { IsVisible = false };
        foreach ((string label, string count, string state) in tabs)
        {
            var stripItem = new TabStripItem { Content = TabHeader(label, count) };
            var pageItem = new TabItem { Header = TabHeader(label, count) };
            foreach (TemplatedControl item in new TemplatedControl[] { stripItem, pageItem })
            {
                ((IPseudoClasses)item.Classes).Set(":pointerover", state == "hovered");
                ((IPseudoClasses)item.Classes).Set(":pressed", state == "pressed");
                item.IsEnabled = state != "off";
            }

            strip.Items.Add(stripItem);
            control.Items.Add(pageItem);
        }

        strip.SelectedIndex = 0;
        control.SelectedIndex = 0;
        var window = new Window { Width = 1000, Height = 300, Content = new StackPanel { Children = { strip, control, rings } } };
        if (extra is not null)
        {
            window.Styles.Add(extra);
        }

        window.Show();
        try
        {
            window.UpdateLayout();
            TabStripItem[] stripItems = [.. strip.GetVisualDescendants().OfType<TabStripItem>()];
            TabItem[] pageItems = [.. control.GetVisualDescendants().OfType<TabItem>()];
            var differences = new List<string>();
            for (int index = 0; index < tabs.Length; index++)
            {
                IReadOnlyList<(string Name, string Value)> shelf = TabLook(stripItems[index], strip, rings);
                IReadOnlyList<(string Name, string Value)> page = TabLook(pageItems[index], control, rings);
                for (int value = 0; value < shelf.Count; value++)
                {
                    if (shelf[value].Value != page[value].Value)
                    {
                        differences.Add($"{themeCase.Name}: {tabs[index].Label} ({tabs[index].State}): {shelf[value].Name}: TabStripItem {shelf[value].Value}, TabItem {page[value].Value}");
                    }
                }
            }

            return differences;
        }
        finally
        {
            window.Close();
        }
    }

    // A tab's label and count, as the shelf draws them (BoardView.axaml).
    private static StackPanel TabHeader(string label, string count) => new()
    {
        Orientation = Orientation.Horizontal,
        Children =
        {
            new TextBlock { Text = label },
            new TextBlock { Classes = { "tab-count" }, Text = count },
        },
    };

    // What a tab looks like, as it is drawn: the tab's ink, fill, weight,
    // font size, padding, margin, least height, size and cursor; its layout
    // root's fill and ink; its text's margin; whether its underline shows,
    // the underline's place and size inside the tab (which its margin and
    // alignments give), its corners and its fill; its two texts' ink, the
    // label's size and the count's margin; the space under it to its strip's
    // foot, where the hairline is drawn; and its focus ring, built from the
    // tab's template into the hidden panel "rings" (a ring is drawn only on
    // a focused tab, one tab at a time): the ring's type, margin, border
    // thickness, corners and border ink.
    private static IReadOnlyList<(string Name, string Value)> TabLook(TemplatedControl item, Control strip, Panel rings)
    {
        Border root = item.GetVisualDescendants().OfType<Border>().Single(border => border.Name == "PART_LayoutRoot" && border.TemplatedParent == item);
        Border pipe = item.GetVisualDescendants().OfType<Border>().Single(border => border.Name == "PART_SelectedPipe" && border.TemplatedParent == item);
        ContentPresenter presenter = item.GetVisualDescendants().OfType<ContentPresenter>().Single(face => face.Name == "PART_ContentPresenter" && face.TemplatedParent == item);
        TextBlock[] texts = [.. item.GetVisualDescendants().OfType<TextBlock>()];
        Control? ring = item.FocusAdorner?.Build();
        if (ring is not null)
        {
            rings.Children.Add(ring);
        }

        Border? ringBorder = ring as Border;
        return
        [
            ("Foreground", Ink(item.Foreground)),
            ("Background", Ink(item.Background)),
            ("FontWeight", item.FontWeight.ToString()),
            ("FontSize", item.FontSize.ToString(CultureInfo.InvariantCulture)),
            ("Padding", item.Padding.ToString()),
            ("Margin", item.Margin.ToString()),
            ("MinHeight", item.MinHeight.ToString(CultureInfo.InvariantCulture)),
            ("Size", item.Bounds.Size.ToString()),
            ("Cursor", item.Cursor?.ToString() ?? "none"),
            ("layout root Background", Ink(root.Background)),
            ("layout root ink", Ink(root.GetValue(TextElement.ForegroundProperty))),
            ("text Margin", presenter.Margin.ToString()),
            ("underline shown", pipe.IsEffectivelyVisible.ToString()),
            ("underline place", pipe.TranslatePoint(default, item)?.ToString() ?? "none"),
            ("underline Size", pipe.Bounds.Size.ToString()),
            ("underline CornerRadius", pipe.CornerRadius.ToString()),
            ("underline Background", Ink(pipe.Background)),
            ("focus ring", ring?.GetType().Name ?? "none"),
            ("focus ring Margin", ring?.Margin.ToString() ?? "none"),
            ("focus ring BorderThickness", ringBorder?.BorderThickness.ToString() ?? "none"),
            ("focus ring CornerRadius", ringBorder?.CornerRadius.ToString() ?? "none"),
            ("focus ring ink", Ink(ringBorder?.BorderBrush)),
            ("label ink", Ink(texts[0].Foreground)),
            ("label Size", texts[0].Bounds.Size.ToString()),
            ("count ink", Ink(texts[1].Foreground)),
            ("count Margin", texts[1].Margin.ToString()),
            ("space under it", (strip.Bounds.Height - item.TranslatePoint(new Point(0, item.Bounds.Height), strip)!.Value.Y).ToString(CultureInfo.InvariantCulture)),
        ];
    }

    // A brush as its colour, or its type when it is not a solid colour.
    private static string Ink(IBrush? brush) => brush is ISolidColorBrush solid ? solid.Color.ToString() : brush?.ToString() ?? "none";

    // The selected tab's underline is the accent, 3 px, and only the selected
    // tab shows one: the selectors of Tabs.axaml reach Fluent's parts.
    [TestMethod]
    public void TheSelectedTabIsUnderlinedInTheAccent()
    {
        (bool selectedVisible, double height, Color pipe, bool otherVisible, Color accent) = Headless.Run(() =>
        {
            var strip = new TabStrip();
            strip.Items.Add(new TabStripItem { Content = "Pipeline" });
            strip.Items.Add(new TabStripItem { Content = "Published" });
            strip.SelectedIndex = 0;
            var window = new Window { Width = 400, Height = 120, Content = strip, RequestedThemeVariant = ThemeVariant.Light };
            window.Show();
            try
            {
                TabStripItem[] items = strip.GetVisualDescendants().OfType<TabStripItem>().ToArray();
                Border selected = PipeOf(items[0]);
                Border other = PipeOf(items[1]);
                Assert.IsTrue(window.TryFindResource("AccentBrush", window.ActualThemeVariant, out object? accent));
                return (selected.IsVisible, selected.Bounds.Height, ((ISolidColorBrush)selected.Background!).Color,
                        other.IsVisible, ((ISolidColorBrush)accent!).Color);
            }
            finally
            {
                window.Close();
            }
        });

        Assert.IsTrue(selectedVisible, "The selected tab shows no underline.");
        Assert.AreEqual(3.0, height, "The underline is 3 px tall today (ShelfTabButton.vb:62).");
        Assert.AreEqual(accent, pipe, "The underline is the accent.");
        Assert.IsFalse(otherVisible, "An unselected tab shows an underline.");
    }

    // The app resolves every token of Tokens.axaml to the value the file
    // holds, in Light and in Dark, and the derived brushes ThemeTokens adds are
    // there too: what R1 (was T1 and T2) reads is what a view gets.
    [TestMethod]
    public void TheAppResolvesEveryTokenInBothThemes()
    {
        var expected = new Dictionary<string, IReadOnlyDictionary<string, Color>>(StringComparer.Ordinal)
        {
            ["Light"] = TokenFile.Colors("Light"),
            ["Dark"] = TokenFile.Colors("Dark"),
        };

        List<string> failures = Headless.Run(() =>
        {
            var problems = new List<string>();
            Application app = Application.Current!;
            foreach ((string name, ThemeVariant variant) in new[] { ("Light", ThemeVariant.Light), ("Dark", ThemeVariant.Dark) })
            {
                foreach (KeyValuePair<string, Color> token in expected[name])
                {
                    if (!app.TryGetResource(token.Key, variant, out object? value) || value is not ISolidColorBrush brush)
                    {
                        problems.Add($"{name}: {token.Key} does not resolve to a solid brush");
                    }
                    else if (brush.Color != token.Value)
                    {
                        problems.Add($"{name}: {token.Key} is {brush.Color}, the file says {token.Value}");
                    }
                }

                if (!app.TryGetResource("OutlineThickness", variant, out object? outline) || outline is not Thickness)
                {
                    problems.Add($"{name}: OutlineThickness does not resolve");
                }
            }

            return problems;
        });

        foreach (string key in ThemeTokens.DerivedKeys)
        {
            Assert.IsTrue(expected["Light"].ContainsKey(key), $"The loader lacks the derived {key}.");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    // A TimeSpan resource feeds a BrushTransition's Duration (harness design
    // 3.1, an assumption settled here: a transition is not a styled element,
    // so a DynamicResource on it might not resolve). The four hover
    // transitions of the styles (a button, a chip, a rail item, an interactive
    // card) take HoverDuration, 100 ms, and take the token's new value when
    // the token changes, so each is driven by the token, not by a literal that
    // happens to agree with it.
    [TestMethod]
    public void ATimeSpanTokenDrivesATransition()
    {
        (object? token, string atStart, string afterChange) = Headless.Run(() =>
        {
            var button = new Button { Content = "Save" };
            var chip = new ToggleButton { Content = "Draft", Classes = { "chip" } };
            var rail = new RadioButton { Content = "Board", Classes = { "rail" } };
            var card = new Border { Width = 120, Height = 40, Classes = { "card", "interactive" } };
            var window = new Window { Width = 400, Height = 300, Content = new StackPanel { Children = { button, chip, rail, card } } };
            window.Show();

            // A window takes its theme as it is made, and nothing eases until that is done (AppTheme.ThemeChangingClass).
            Dispatcher.UIThread.RunJobs();
            try
            {
                string Durations() => string.Join(", ",
                    $"button {HoverOf(FaceOf(button), ContentPresenter.BackgroundProperty)}",
                    $"chip {HoverOf(FaceOf(chip), ContentPresenter.BackgroundProperty)}",
                    $"rail {HoverOf(FaceOf(rail), ContentPresenter.BackgroundProperty)}",
                    $"card {HoverOf(card, Border.BorderBrushProperty)}");

                window.TryFindResource("HoverDuration", window.ActualThemeVariant, out object? value);
                string start = Durations();
                Application.Current!.Resources["HoverDuration"] = TimeSpan.FromMilliseconds(250);
                Dispatcher.UIThread.RunJobs();
                return (value, start, Durations());
            }
            finally
            {
                window.Close();
            }
        });

        Assert.AreEqual(TimeSpan.FromMilliseconds(100), token, "HoverDuration is a TimeSpan of 100 ms (Tokens.axaml).");
        Assert.AreEqual("button 100 ms, chip 100 ms, rail 100 ms, card 100 ms", atStart, "Each hover transition takes the token's value.");
        Assert.AreEqual("button 250 ms, chip 250 ms, rail 250 ms, card 250 ms", afterChange, "Each hover transition follows the token when it changes.");
    }

    // The template's PART_ContentPresenter of a button, a chip or a rail item.
    private static ContentPresenter FaceOf(TemplatedControl control) =>
        control.GetVisualDescendants().OfType<ContentPresenter>().Single(face => face.Name == "PART_ContentPresenter" && face.TemplatedParent == control);

    // The duration of the brush transition on one property, or "none".
    private static string HoverOf(Animatable element, AvaloniaProperty property) =>
        element.Transitions?.OfType<BrushTransition>().SingleOrDefault(transition => transition.Property == property) is { } hover
            ? $"{hover.Duration.TotalMilliseconds.ToString(CultureInfo.InvariantCulture)} ms"
            : "none";

    private static Border PipeOf(TabStripItem item) =>
        item.GetVisualDescendants().OfType<Border>().Single(border => border.Name == "PART_SelectedPipe");
}
