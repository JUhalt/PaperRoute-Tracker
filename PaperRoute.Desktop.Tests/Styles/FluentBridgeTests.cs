using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Styles;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.Desktop.Tests.Release;

namespace PaperRoute.Desktop.Tests.Styles;

// The Fluent bridge (FluentBridge; the harness and style design, part 3.3,
// and its tests in part 5): the table against the checked-in list of the
// colour keys Fluent 12.1.6 reads (PaperRoute.Desktop/Styles/fluent-colour-keys.txt,
// read from the repository's own folder, as the release tests read
// release.yml), against Fluent itself, and in every theme variant, and its
// colour rows through contrast changes. Each check is a plain function, run
// on the real table and then, for its teeth, on a spoiled one.
[TestClass]
public sealed class FluentBridgeTests
{
    // The mark of a key Fluent reads but does not define.
    internal const string UndefinedMark = "undefined";

    // The four theme dictionaries the bridge writes into.
    internal static readonly ThemeVariant[] Variants =
        [ThemeVariant.Light, ThemeVariant.Dark, ContrastTheme.HighContrastDark, ContrastTheme.HighContrastLight];

    public TestContext TestContext { get; set; } = null!;

    // Every colour key of the list has a row (a token, or "same as Fluent"
    // with a reason), every row is for a listed key, once, and every token a
    // row names is a token of Tokens.axaml.
    [TestMethod]
    public void EveryColourKeyTheBridgedThemesReadIsBridged()
    {
        IReadOnlyList<ListedKey> listed = LoadKeyList();
        TestContext.WriteLine($"{listed.Count} listed keys; {FluentBridge.Rows.Count} rows, {FluentBridge.Rows.Count(row => row.Kind == FluentBridgeKind.SameAsFluent)} of them left as Fluent has them.");
        List<string> findings = TableFindings(listed.Select(key => key.Key), FluentBridge.Rows);
        Assert.IsEmpty(findings, "The Fluent bridge against its key list:" + Environment.NewLine + string.Join(Environment.NewLine, findings));
        Assert.IsGreaterThanOrEqualTo(51, listed.Count, "The list holds the 51 colour keys read at tag 12.1.6.");

        // Teeth: a key Fluent reads that has no row; a row left as Fluent has
        // it with no reason; a row whose token is no token; a row for a key
        // the list does not hold.
        Assert.AreEqual(
            "MenuFlyoutItemRevealBackground is a colour key Fluent reads, but the bridge has no row for it.",
            string.Join(Environment.NewLine, TableFindings(listed.Select(key => key.Key).Append("MenuFlyoutItemRevealBackground"), FluentBridge.Rows)),
            "A listed key with no row.");
        List<FluentBridgeRow> spoiled = [.. FluentBridge.Rows];
        int rest = spoiled.FindIndex(row => row.FluentKey == "MenuFlyoutItemBackground");
        spoiled[rest] = spoiled[rest] with { Reason = " " };
        int text = spoiled.FindIndex(row => row.FluentKey == "ToolTipForeground");
        spoiled[text] = spoiled[text] with { Token = "ToolTipTextBrush" };
        spoiled.Add(new FluentBridgeRow("ScrollViewerScrollBarsSeparatorBackground", FluentBridgeKind.Brush, "BoardBackgroundBrush", null, null));
        CollectionAssert.AreEqual(
            new[]
            {
                "MenuFlyoutItemBackground is left as Fluent has it with no reason.",
                "ToolTipForeground takes ToolTipTextBrush, which is no token of Tokens.axaml.",
                "ScrollViewerScrollBarsSeparatorBackground has a row, but the list does not hold it.",
            },
            TableFindings(listed.Select(key => key.Key), spoiled).ToArray(),
            "A row with no reason, a row with no token, and a row the list does not hold.");
    }

    // Fluent 12.1.6 defines every listed key in Light and in Dark, except a
    // key marked undefined, which it must not define: so an upgrade that
    // renames a key, or defines a marked one (as 12.2.1 defines
    // ScrollBarButtonBackgroundDisabled), fails here until the list is read
    // again.
    [TestMethod]
    public void EveryBridgedKeyExistsInFluent()
    {
        IReadOnlyList<ListedKey> listed = LoadKeyList();
        List<string> findings = Headless.Run(() =>
        {
            FluentTheme fluent = Fluent();
            return DefinitionFindings(listed, (key, variant) => fluent.TryGetResource(key, variant, out _));
        });
        Assert.IsEmpty(findings, "Fluent against the key list:" + Environment.NewLine + string.Join(Environment.NewLine, findings));
        TestContext.WriteLine($"{listed.Count(key => !key.Undefined)} keys defined by Fluent in Light and Dark; marked undefined: {string.Join(", ", listed.Where(key => key.Undefined).Select(key => key.Key))}.");

        // Teeth: a renamed key, and a defined key marked undefined.
        List<string> teeth = Headless.Run(() =>
        {
            FluentTheme fluent = Fluent();
            return DefinitionFindings(
                [new ListedKey("MenuFlyoutItemForegroundRenamed", "MenuItem.xaml:60", false), new ListedKey("MenuFlyoutItemForeground", "MenuItem.xaml:60", true)],
                (key, variant) => fluent.TryGetResource(key, variant, out _));
        });
        CollectionAssert.AreEqual(
            new[]
            {
                "Fluent does not define MenuFlyoutItemForegroundRenamed in Light.",
                "Fluent does not define MenuFlyoutItemForegroundRenamed in Dark.",
                "MenuFlyoutItemForeground is marked undefined, but Fluent defines it in Light.",
                "MenuFlyoutItemForeground is marked undefined, but Fluent defines it in Dark.",
            },
            teeth.ToArray(),
            "A renamed key and a stale mark.");
    }

    // Every listed key Fluent defines is a brush or a colour, and every row
    // the bridge writes is of Fluent's own type for that key, in Light and in
    // Dark: ScrollBarThumbBackgroundColor is a Color that ScrollBar.xaml
    // gives a thumb's Background, so the bridge writes it as a Color.
    [TestMethod]
    public void EveryBridgedKeyKeepsFluentsType()
    {
        IReadOnlyList<ListedKey> listed = LoadKeyList();
        List<string> findings = Headless.Run(() =>
        {
            FluentTheme fluent = Fluent();
            IResourceDictionary resources = Application.Current!.Resources;
            var found = new List<string>();
            foreach (ThemeVariant variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                foreach (ListedKey key in listed.Where(key => !key.Undefined))
                {
                    fluent.TryGetResource(key.Key, variant, out object? fluentValue);
                    object? bridged = null;
                    if (FluentBridge.Rows.FirstOrDefault(row => row.FluentKey == key.Key) is { Kind: not FluentBridgeKind.SameAsFluent })
                    {
                        resources.TryGetResource(key.Key, variant, out bridged);
                    }

                    found.AddRange(TypeFindings(variant.ToString(), key.Key, fluentValue, bridged));
                }
            }

            return found;
        });
        Assert.IsEmpty(findings, "The bridge's types against Fluent's:" + Environment.NewLine + string.Join(Environment.NewLine, findings));
        TestContext.WriteLine($"Colour rows: {string.Join(", ", FluentBridge.Rows.Where(row => row.Kind == FluentBridgeKind.Colour).Select(row => row.FluentKey))}.");

        // Teeth: the thumb's colour written as a brush; a key of another type in the list.
        List<string> teeth = Headless.Run(() =>
            TypeFindings("Light", "ScrollBarThumbBackgroundColor", Colors.Gray, new SolidColorBrush(Colors.Gray))
                .Concat(TypeFindings("Light", "MenuFlyoutPresenterBorderThemeThickness", new Thickness(1), null))
                .ToList());
        CollectionAssert.AreEqual(
            new[]
            {
                "Light: ScrollBarThumbBackgroundColor is a brush in the bridge, but Fluent defines it as a colour.",
                "Light: MenuFlyoutPresenterBorderThemeThickness is a Thickness in Fluent, not a colour key.",
            },
            teeth.ToArray(),
            "A row of the wrong type, and a key that is no colour.");
    }

    // In each of the four theme dictionaries, every brush row is its token's
    // own brush object of that variant, and every colour row its token's
    // colour there, looked up as a control looks it up: a key put only in
    // Light and Dark would be found under contrast through the variants'
    // inheritance, in the Light or Dark colour (part 3.3, "the inheritance
    // trap").
    [TestMethod]
    public void EveryBridgedKeyIsItsTokensBrushInEveryVariant()
    {
        List<string> findings = Headless.Run(() =>
        {
            IResourceDictionary resources = Application.Current!.Resources;
            return VariantFindings((key, variant) => resources.TryGetResource(key, variant, out object? value) ? value : null);
        });
        Assert.IsEmpty(findings, "The bridge in the four theme dictionaries:" + Environment.NewLine + string.Join(Environment.NewLine, findings));
        TestContext.WriteLine($"{FluentBridge.Rows.Count(row => row.Kind != FluentBridgeKind.SameAsFluent)} rows checked in {Variants.Length} variants.");

        // Teeth: a dictionary made as the app makes it, then the menu item's
        // text taken out of the light contrast dictionary, so that variant
        // finds Light's through its inheritance.
        (List<string> Whole, List<string> Trapped) teeth = Headless.Run(() =>
        {
            ResourceDictionary tokens = MadeTokens();
            Func<string, ThemeVariant, object?> resolve = (key, variant) => tokens.TryGetResource(key, variant, out object? value) ? value : null;
            List<string> whole = VariantFindings(resolve);
            ((IResourceDictionary)tokens.ThemeDictionaries[ContrastTheme.HighContrastLight]).Remove("MenuFlyoutItemForeground");
            return (whole, VariantFindings(resolve));
        });
        Assert.IsEmpty(teeth.Whole, "A dictionary made as the app makes it passes:" + Environment.NewLine + string.Join(Environment.NewLine, teeth.Whole));
        Assert.AreEqual(
            "HighContrastLight: MenuFlyoutItemForeground is Light's PrimaryTextBrush, not the PrimaryTextBrush of HighContrastLight.",
            string.Join(Environment.NewLine, teeth.Trapped),
            "A key found through the variant's inheritance.");
    }

    // Under a contrast theme the hover fill is the window colour, so a hovered
    // or pressed menu item is drawn in the selection pair instead, the
    // accent with the text on it (part 3.3, the contrast-only rows), a pair a
    // contrast theme is built from; in Light and Dark it is the hover fill
    // with the item's text.
    [TestMethod]
    public void HoveredMenuItemsUseTheHighlightPairUnderContrast()
    {
        List<string> findings = Headless.Run(() =>
        {
            IResourceDictionary resources = Application.Current!.Resources;
            var found = new List<string>();
            foreach (ThemeVariant variant in Variants)
            {
                bool contrast = ContrastTheme.IsContrast(variant);
                foreach ((string key, string expected) in new[]
                {
                    ("MenuFlyoutItemBackgroundPointerOver", contrast ? "AccentBrush" : "HoverBackgroundBrush"),
                    ("MenuFlyoutItemBackgroundPressed", contrast ? "AccentBrush" : "HoverBackgroundBrush"),
                    ("MenuFlyoutItemForegroundPointerOver", contrast ? "OnAccentTextBrush" : "PrimaryTextBrush"),
                    ("MenuFlyoutItemForegroundPressed", contrast ? "OnAccentTextBrush" : "PrimaryTextBrush"),
                })
                {
                    resources.TryGetResource(key, variant, out object? value);
                    resources.TryGetResource(expected, variant, out object? token);
                    if (token is null || !ReferenceEquals(value, token))
                    {
                        found.Add($"{variant}: {key} is not {expected}.");
                    }
                }
            }

            return found;
        });
        Assert.IsEmpty(findings, "A hovered menu item:" + Environment.NewLine + string.Join(Environment.NewLine, findings));
        Assert.Contains(
            (ContrastTheme.TokenRoles["OnAccentTextBrush"], ContrastTheme.TokenRoles["AccentBrush"]),
            Rules.R2DesignedPairs,
            "The hovered item's pair under contrast, the selected text on the selection, is a designed pair.");
    }

    // The colour rows follow a contrast change (part 3.3: ContrastTheme.Fill
    // calls FluentBridge.Refresh). On the style gallery's hosted menu and
    // scroller: the first fill of each contrast dictionary, which Register
    // filled with the fallback set (hc2, then hcwhite, also a change across
    // variants); a change within the dark variant (hc1, then hc2: the window
    // and selection colours move); and, within the same variant, a set whose
    // inactive text differs (hc2 with a person's own GrayText), since the
    // three dark Windows sets share theirs and only that moves the thumb's
    // colour row. After each, a menu item's text, the menu's background, the
    // hovered item's pair and the expanded scroll thumb are the set's roles.
    [TestMethod]
    public void TheBridgeFollowsAContrastChange()
    {
        SystemContrastColors ownGrey = SystemContrastColors.NightSky with { GrayText = Color.FromRgb(0xC0, 0xC0, 0xC0) };
        ThemeCase[] steps = [ThemeCase.Hc2, ThemeCase.Hcwhite, ThemeCase.Hc1, ThemeCase.Hc2, new ThemeCase("hc2 with its own GrayText", null, ownGrey)];
        Assert.AreNotEqual(SystemContrastColors.Fallback.GrayText, SystemContrastColors.NightSky.GrayText, "The first dark fill moves the inactive text from the fallback's.");
        Assert.AreNotEqual(SystemContrastColors.Fallback.GrayText, SystemContrastColors.Desert.GrayText, "The first light fill moves the inactive text from the fallback's.");

        // The dictionaries themselves: Apply copies the colour row from the
        // fallback set Register filled, and Fill moves it; with Refresh taken
        // out of Fill this fails at the first fill.
        List<string> filled = Headless.Run(() =>
        {
            ResourceDictionary tokens = MadeTokens();
            var found = new List<string>();
            foreach ((string step, SystemContrastColors colors) in new[]
            {
                ("registered (dark)", SystemContrastColors.Fallback),
                ("hc2's first fill", SystemContrastColors.NightSky),
                ("hc2 with its own GrayText", ownGrey),
            })
            {
                if (step != "registered (dark)")
                {
                    ContrastTheme.Fill(tokens, colors);
                }

                tokens.TryGetResource("ScrollBarThumbBackgroundColor", ContrastTheme.HighContrastDark, out object? thumb);
                if (thumb is not Color colour || colour != colors.GrayText)
                {
                    found.Add($"{step}: the dark contrast dictionary's ScrollBarThumbBackgroundColor is {thumb ?? "missing"}, not {colors.GrayText} (GrayText).");
                }
            }

            return found;
        });
        Assert.IsEmpty(filled, "The colour row in the dictionary:" + Environment.NewLine + string.Join(Environment.NewLine, filled));

        List<string> findings = Headless.Run(() =>
        {
            var window = new Window { Width = StyleGallery.ShownWidth, Height = StyleGallery.ShownHeight, Content = new StyleGallery() };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                var found = new List<string>();
                foreach (ThemeCase step in steps)
                {
                    step.Apply(Application.Current!);
                    Dispatcher.UIThread.RunJobs();
                    Easing.WaitUntilSteady(window);
                    SystemContrastColors colors = step.Contrast!.Value;
                    BridgedParts parts = BridgedParts.Read(window);
                    TestContext.WriteLine($"{step}: {parts}");
                    found.AddRange(parts.Against(step.Name, colors));
                }

                return found;
            }
            finally
            {
                window.Close();
            }
        });

        Assert.IsEmpty(findings, "The bridged parts after a contrast change:" + Environment.NewLine + string.Join(Environment.NewLine, findings));
    }

    // The list, read from the repository's own folder.
    internal static IReadOnlyList<ListedKey> LoadKeyList() =>
        ParseKeyList(File.ReadAllText(Path.Combine(ReleaseMatrix.RepositoryRoot(), "PaperRoute.Desktop", "Styles", "fluent-colour-keys.txt")));

    // The list's lines: "#" comments and empty lines aside, a key, where
    // Fluent reads it, and optionally the mark, separated by tabs.
    internal static IReadOnlyList<ListedKey> ParseKeyList(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var keys = new List<ListedKey>();
        string[] lines = text.Split('\n');
        for (int number = 1; number <= lines.Length; number++)
        {
            string line = lines[number - 1].TrimEnd('\r');
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            string[] cells = line.Split('\t');
            if (cells.Length is < 2 or > 3 || cells.Any(cell => cell.Length == 0 || cell != cell.Trim()) || (cells.Length == 3 && cells[2] != UndefinedMark))
            {
                throw new AssertFailedException($"fluent-colour-keys.txt:{number}: a line holds a key, where Fluent reads it, and optionally \"{UndefinedMark}\", separated by tabs, not \"{line}\".");
            }

            keys.Add(new ListedKey(cells[0], cells[1], cells.Length == 3));
        }

        return keys;
    }

    // The table against the list (EveryColourKeyTheBridgedThemesReadIsBridged).
    internal static List<string> TableFindings(IEnumerable<string> listed, IReadOnlyList<FluentBridgeRow> rows)
    {
        var findings = new List<string>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (string key in listed)
        {
            if (!keys.Add(key))
            {
                findings.Add($"{key} is listed twice.");
            }
        }

        IReadOnlySet<string> tokens = TokenFile.Colors("Light").Keys.ToHashSet(StringComparer.Ordinal);
        var rowKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (string key in keys.Where(key => !rows.Any(row => row.FluentKey == key)))
        {
            findings.Add($"{key} is a colour key Fluent reads, but the bridge has no row for it.");
        }

        foreach (FluentBridgeRow row in rows)
        {
            if (!rowKeys.Add(row.FluentKey))
            {
                findings.Add($"{row.FluentKey} has two rows.");
            }

            if (row.Kind == FluentBridgeKind.SameAsFluent)
            {
                if (string.IsNullOrWhiteSpace(row.Reason))
                {
                    findings.Add($"{row.FluentKey} is left as Fluent has it with no reason.");
                }
            }
            else
            {
                foreach (string? token in new[] { row.Token, row.ContrastToken }.Where((token, index) => index == 0 || token is not null))
                {
                    if (token is null || !tokens.Contains(token))
                    {
                        findings.Add($"{row.FluentKey} takes {token ?? "nothing"}, which is no token of Tokens.axaml.");
                    }
                }
            }

            if (!keys.Contains(row.FluentKey))
            {
                findings.Add($"{row.FluentKey} has a row, but the list does not hold it.");
            }
        }

        return findings;
    }

    // Fluent against the list (EveryBridgedKeyExistsInFluent).
    internal static List<string> DefinitionFindings(IEnumerable<ListedKey> listed, Func<string, ThemeVariant, bool> defines)
    {
        var findings = new List<string>();
        foreach (ListedKey key in listed)
        {
            foreach (ThemeVariant variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                bool defined = defines(key.Key, variant);
                if (!key.Undefined && !defined)
                {
                    findings.Add($"Fluent does not define {key.Key} in {variant}.");
                }
                else if (key.Undefined && defined)
                {
                    findings.Add($"{key.Key} is marked {UndefinedMark}, but Fluent defines it in {variant}.");
                }
            }
        }

        return findings;
    }

    // One key's type in Fluent against the bridge's (EveryBridgedKeyKeepsFluentsType):
    // Fluent's must be a brush or a colour, and the bridge's, where it writes
    // one, the same.
    internal static List<string> TypeFindings(string variant, string key, object? fluentValue, object? bridged)
    {
        var findings = new List<string>();
        string fluentKind = KindOf(fluentValue);
        if (fluentKind is not ("brush" or "colour"))
        {
            findings.Add($"{variant}: {key} is {Article(fluentKind)} in Fluent, not a colour key.");
        }
        else if (bridged is not null && KindOf(bridged) != fluentKind)
        {
            findings.Add($"{variant}: {key} is {Article(KindOf(bridged))} in the bridge, but Fluent defines it as {Article(fluentKind)}.");
        }

        return findings;
    }

    // The bridge in the four theme dictionaries (EveryBridgedKeyIsItsTokensBrushInEveryVariant).
    internal static List<string> VariantFindings(Func<string, ThemeVariant, object?> resolve)
    {
        var findings = new List<string>();
        foreach (ThemeVariant variant in Variants)
        {
            bool contrast = ContrastTheme.IsContrast(variant);
            foreach (FluentBridgeRow row in FluentBridge.Rows.Where(row => row.Kind != FluentBridgeKind.SameAsFluent))
            {
                string token = row.TokenIn(contrast)!;
                object? expected = resolve(token, variant);
                object? found = resolve(row.FluentKey, variant);
                bool right = row.Kind == FluentBridgeKind.Brush
                    ? expected is not null && ReferenceEquals(found, expected)
                    : expected is ISolidColorBrush brush && found is Color colour && colour == brush.Color;
                if (!right)
                {
                    findings.Add($"{variant}: {row.FluentKey} is {Describe(found, resolve)}, not the {token} of {variant}.");
                }
            }
        }

        return findings;
    }

    // The app's own Fluent theme, whose resources hold Fluent's values
    // without the bridge's.
    private static FluentTheme Fluent() =>
        Application.Current!.Styles.OfType<FluentTheme>().Single();

    // Tokens.axaml's colours in a dictionary of their own, with both contrast
    // dictionaries and the bridge, as App.Initialize makes them.
    private static ResourceDictionary MadeTokens()
    {
        var tokens = new ResourceDictionary();
        foreach (ThemeVariant variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            var themed = new ResourceDictionary();
            foreach ((string key, Color colour) in TokenFile.Colors(variant.ToString()))
            {
                themed[key] = new SolidColorBrush(colour);
            }

            tokens.ThemeDictionaries[variant] = themed;
        }

        ContrastTheme.Register(tokens);
        Assert.AreEqual(4, FluentBridge.Apply(tokens), "The bridge writes into four dictionaries.");
        return tokens;
    }

    // A value by what it is: the token brush of a variant it is, or its kind.
    private static string Describe(object? value, Func<string, ThemeVariant, object?> resolve)
    {
        if (value is null)
        {
            return "missing";
        }

        foreach (ThemeVariant variant in Variants)
        {
            foreach (string token in TokenFile.Colors("Light").Keys.Order(StringComparer.Ordinal))
            {
                if (ReferenceEquals(resolve(token, variant), value))
                {
                    return $"{variant}'s {token}";
                }
            }
        }

        return value is Color colour ? $"the colour {colour}" : $"{Article(KindOf(value))} of no token";
    }

    private static string KindOf(object? value) => value switch
    {
        null => "nothing",
        IBrush => "brush",
        Color => "colour",
        _ => value.GetType().Name,
    };

    private static string Article(string kind) => kind switch
    {
        "brush" => "a brush",
        "colour" => "a colour",
        "nothing" => "nothing",
        _ => "a " + kind,
    };

    // One line of the list.
    internal sealed record ListedKey(string Key, string ReadAt, bool Undefined);

    // What the gallery's hosted menu and scroller draw with, read from the
    // shown window: the menu's background, an item's text, the hovered
    // item's background and text, and the expanded scroll thumb's colour.
    private sealed record BridgedParts(Color? Menu, Color? Text, Color? Hovered, Color? HoveredText, Color? Thumb, bool Expanded)
    {
        public static BridgedParts Read(Window window)
        {
            List<Control> controls = window.GetVisualDescendants().OfType<Control>().ToList();
            T Named<T>(string name)
                where T : Control =>
                controls.OfType<T>().SingleOrDefault(control => control.Name == name) ?? throw new AssertFailedException($"The gallery has no {typeof(T).Name} named {name}.");

            MenuFlyoutPresenter menu = Named<MenuFlyoutPresenter>("MenuSpecimen");
            MenuItem rest = Named<MenuItem>("MenuItemAtRest");
            MenuItem hovered = Named<MenuItem>("MenuItemHovered");
            ScrollBar bar = Named<ScrollViewer>("ScrollSpecimen").GetVisualDescendants().OfType<ScrollBar>()
                .Single(candidate => candidate.Orientation == Orientation.Vertical);
            Thumb thumb = bar.GetVisualDescendants().OfType<Thumb>().Single();
            return new BridgedParts(
                ColourOf(menu.Background),
                ColourOf(HeaderText(rest).Foreground),
                ColourOf(hovered.GetVisualDescendants().OfType<Border>().Single(border => border.Name == "PART_LayoutRoot").Background),
                ColourOf(HeaderText(hovered).Foreground),
                ColourOf(thumb.Background),
                bar.IsExpanded);
        }

        // Where these parts differ from the set's roles.
        public IEnumerable<string> Against(string set, SystemContrastColors colors)
        {
            foreach ((string part, Color? found, Color expected, string role) in new[]
            {
                ("the menu's background", Menu, colors.Window, "Window"),
                ("a menu item's text", Text, colors.WindowText, "WindowText"),
                ("the hovered item's background", Hovered, colors.Highlight, "Highlight"),
                ("the hovered item's text", HoveredText, colors.HighlightText, "HighlightText"),
                ("the scroll thumb", Thumb, colors.GrayText, "GrayText"),
            })
            {
                if (found != expected)
                {
                    yield return $"{set}: {part} is {found?.ToString() ?? "no solid colour"}, not {expected} ({role}).";
                }
            }

            if (!Expanded)
            {
                yield return $"{set}: the scroll bar is not expanded, so its expanded thumb is not drawn.";
            }
        }

        public override string ToString() => string.Create(
            CultureInfo.InvariantCulture,
            $"menu {Menu}, text {Text}, hovered {Hovered} with {HoveredText}, thumb {Thumb}, expanded {Expanded}");

        private static TextBlock HeaderText(MenuItem item) =>
            item.GetVisualDescendants().OfType<ContentPresenter>().Single(presenter => presenter.Name == "PART_HeaderPresenter")
                .GetVisualDescendants().OfType<TextBlock>().First(block => !string.IsNullOrEmpty(block.Text));

        private static Color? ColourOf(IBrush? brush) => brush is ISolidColorBrush solid ? solid.Color : null;
    }
}
