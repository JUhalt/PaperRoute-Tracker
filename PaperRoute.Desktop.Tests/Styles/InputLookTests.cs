using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Styles;
using PaperRoute.Desktop.Tests.Legibility;

namespace PaperRoute.Desktop.Tests.Styles;

// The boxes a person types and chooses in (#587, build 5, MACLOOK), as the
// Mac showed them to be Fluent's and not PaperRoute's: check boxes, radio
// buttons, selected text and a drop-down with the keyboard drew in the
// system's accent colour; number boxes, date boxes and a box with
// suggestions had a square, dark frame; and a box of several lines began in
// its middle. Each check reads the shown control's own parts against the
// tokens, in Light, Dark and the four contrast cases where a colour is
// concerned.
[TestClass]
public sealed class InputLookTests
{
    public TestContext TestContext { get; set; } = null!;

    // The system's accent setting never reaches the app: every colour Fluent
    // takes from it is PaperRoute's accent, in every theme dictionary.
    [TestMethod]
    public void TheSystemsAccentIsPaperRoutesAccentInEveryTheme()
    {
        List<string> findings = Headless.Run(() =>
        {
            var found = new List<string>();
            foreach (ThemeVariant variant in FluentBridgeTests.Variants)
            {
                Application app = Application.Current!;
                app.TryGetResource("AccentBrush", variant, out object? accent);
                Color expected = ((ISolidColorBrush)accent!).Color;
                foreach (string key in new[]
                {
                    "SystemAccentColor", "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3",
                    "SystemAccentColorLight1", "SystemAccentColorLight2", "SystemAccentColorLight3",
                })
                {
                    if (!app.TryGetResource(key, variant, out object? value) || value is not Color colour || colour != expected)
                    {
                        found.Add($"{variant}: {key} is {value}, not the accent {expected}.");
                    }
                }
            }

            return found;
        });
        Assert.IsEmpty(findings, string.Join(Environment.NewLine, findings));
    }

    // A ticked box and a chosen radio button are filled with the accent, their
    // marks in the text on it, at rest, under the pointer and pressed; empty
    // ones are framed in a text colour, never in the accent.
    [TestMethod]
    public void CheckBoxesAndRadioButtonsAreInTheAccent()
    {
        List<string> findings = InEveryTheme(themeCase =>
        {
            var found = new List<string>();
            var ticked = new List<CheckBox>();
            var chosen = new List<RadioButton>();
            var empty = new CheckBox { Content = "Empty" };
            var other = new RadioButton { Content = "Other", GroupName = "none" };
            var panel = new StackPanel { Children = { empty, other } };
            foreach (string state in new[] { string.Empty, ":pointerover", ":pressed" })
            {
                CheckBox box = With(new CheckBox { Content = "Ticked", IsChecked = true }, state);
                RadioButton radio = With(new RadioButton { Content = "Chosen", IsChecked = true, GroupName = "chosen" + state }, state);
                ticked.Add(box);
                chosen.Add(radio);
                panel.Children.Add(box);
                panel.Children.Add(radio);
            }

            using var shown = new Shown(themeCase, panel);
            foreach (string state in new[] { ":pointerover", ":pressed" })
            {
                int at = state == ":pointerover" ? 1 : 2;
                With(ticked[at], state);
                With(chosen[at], state);
            }

            shown.Settle();
            foreach (CheckBox box in ticked)
            {
                string name = $"a ticked box ({string.Join(" ", box.Classes)})";
                shown.Expect(found, name + "'s fill", Part<Border>(box, "NormalRectangle").Background, "AccentBrush");
                shown.Expect(found, name + "'s mark", Part<Avalonia.Controls.Shapes.Path>(box, "CheckGlyph").Fill, "OnAccentTextBrush");
                shown.Expect(found, name + "'s frame", Part<Border>(box, "NormalRectangle").BorderBrush, themeCase.Contrast is null ? "AccentBrush" : "PrimaryTextBrush");
            }

            foreach (RadioButton radio in chosen)
            {
                string name = $"a chosen radio button ({string.Join(" ", radio.Classes)})";
                shown.Expect(found, name + "'s fill", Part<Ellipse>(radio, "CheckOuterEllipse").Fill, "AccentBrush");
                shown.Expect(found, name + "'s mark", Part<Ellipse>(radio, "CheckGlyph").Fill, "OnAccentTextBrush");
            }

            string ink = themeCase.Contrast is null ? "SecondaryTextBrush" : "PrimaryTextBrush";
            shown.Expect(found, "an empty box's frame", Part<Border>(empty, "NormalRectangle").BorderBrush, ink);
            shown.Expect(found, "an empty radio button's ring", Part<Ellipse>(other, "OuterEllipse").Stroke, ink);
            return found;
        });
        Assert.IsEmpty(findings, string.Join(Environment.NewLine, findings));
    }

    // Selected text is the text on the accent, on the accent, in a text box
    // and in a selectable line.
    [TestMethod]
    public void SelectedTextIsOnTheAccent()
    {
        List<string> findings = InEveryTheme(themeCase =>
        {
            var found = new List<string>();
            var box = new TextBox { Text = "Selected text" };
            var line = new SelectableTextBlock { Text = "Selected line" };
            using var shown = new Shown(themeCase, new StackPanel { Children = { box, line } });
            shown.Settle();
            shown.Expect(found, "a text box's selection", box.SelectionBrush, "AccentBrush");
            shown.Expect(found, "a text box's selected text", box.SelectionForegroundBrush, "OnAccentTextBrush");
            shown.Expect(found, "a line's selection", line.SelectionBrush, "AccentBrush");
            shown.Expect(found, "a line's selected text", line.SelectionForegroundBrush, "OnAccentTextBrush");
            return found;
        });
        Assert.IsEmpty(findings, string.Join(Environment.NewLine, findings));
    }

    // A drop-down the keyboard is on keeps its own fill: its frame alone
    // turns to the accent. Fluent shows a filled highlight on :focus-visible.
    [TestMethod]
    public void ADropDownWithTheKeyboardIsNotFilled()
    {
        List<string> findings = InEveryTheme(themeCase =>
        {
            var found = new List<string>();
            var list = new ComboBox { Width = 190, ItemsSource = new[] { "First", "Second" }, SelectedIndex = 0 };
            using var shown = new Shown(themeCase, new StackPanel { Children = { list } });
            list.Focus(NavigationMethod.Tab);
            shown.Settle();
            Assert.Contains(":focus-visible", list.Classes, "The keyboard shows on the list.");
            if (Part<Border>(list, "HighlightBackground").IsVisible)
            {
                found.Add($"{themeCase}: Fluent's highlight fills the list.");
            }

            shown.Expect(found, "the list's fill", Part<Border>(list, "Background").Background, "CardBackgroundBrush");
            shown.Expect(found, "the list's frame", Part<Border>(list, "Background").BorderBrush, "AccentBrush");
            shown.Expect(found, "the list's text", Part<ContentControl>(list, "ContentPresenter").Foreground, "PrimaryTextBrush");
            shown.Expect(found, "the list's arrow", Part<PathIcon>(list, "DropDownGlyph").Foreground, "SecondaryTextBrush");
            return found;
        });
        Assert.IsEmpty(findings, string.Join(Environment.NewLine, findings));
    }

    // A number box, a date box and a box with suggestions have a text box's
    // frame: its colour, thickness, corners, fill and height, at rest, with
    // the keyboard and off, and one frame, not two.
    [TestMethod]
    public void NumberDateAndSuggestionBoxesAreFramedAsATextBox()
    {
        List<string> findings = InEveryTheme(themeCase =>
        {
            var found = new List<string>();
            foreach (string state in new[] { "at rest", "with the keyboard", "off" })
            {
                (string Name, Control Box)[] boxes =
                [
                    ("text box", new TextBox { Text = "2025", Width = 220 }),
                    ("number box", new NumericUpDown { Value = 2025, FormatString = "0", Width = 220 }),
                    ("date box", new CalendarDatePicker { SelectedDate = new DateTime(2026, 10, 16), Width = 220 }),
                    ("suggestion box", new AutoCompleteBox { Text = "2025", Width = 220 }),
                ];
                var panel = new StackPanel { Spacing = 10, Margin = new Thickness(10) };
                foreach ((string _, Control box) in boxes)
                {
                    panel.Children.Add(box);
                    box.IsEnabled = state != "off";
                }

                using var shown = new Shown(themeCase, panel);
                shown.Settle();
                foreach ((string name, Control box) in boxes)
                {
                    if (state == "with the keyboard")
                    {
                        TextBox inner = box as TextBox ?? Part<TextBox>(box, "PART_TextBox");
                        inner.Focus(NavigationMethod.Tab);
                        shown.Settle();
                    }

                    string who = $"a {name} {state}";
                    Border frame = Frame(box);
                    shown.Expect(found, who + "'s frame", frame.BorderBrush, state == "with the keyboard" ? "AccentBrush" : "CardBorderBrush");
                    shown.Expect(found, who + "'s fill", frame.Background, state == "off" ? "BoardBackgroundBrush" : "CardBackgroundBrush");
                    Same(found, themeCase, who + "'s thickness", new Thickness(1), frame.BorderThickness);
                    Same(found, themeCase, who + "'s corners", new CornerRadius(8), frame.CornerRadius);
                    Same(found, themeCase, who + "'s height", 32.0, box.Bounds.Height);
                    if (box is NumericUpDown or CalendarDatePicker)
                    {
                        Border inside = Part<Border>(Part<TextBox>(box, "PART_TextBox"), "PART_BorderElement");
                        if (inside.BorderThickness != default && inside.BorderBrush is ISolidColorBrush { Color.A: > 0 })
                        {
                            found.Add($"{themeCase}: {who} draws a second frame inside its own.");
                        }
                    }
                }

                Pictures.Save(shown.Window, $"inputs-{state.Replace(' ', '-')}-{themeCase.Name.ToLowerInvariant()}", TestContext);
            }

            return found;
        });
        Assert.IsEmpty(findings, string.Join(Environment.NewLine, findings));
    }

    // A box that takes several lines starts at its top, a read-only one that
    // wraps too; a box of one line keeps its text in the middle.
    [TestMethod]
    public void ABoxOfSeveralLinesStartsAtItsTop()
    {
        List<string> findings = Headless.Run(() =>
        {
            var found = new List<string>();
            (string Name, TextBox Box, bool Top)[] boxes =
            [
                ("notes", new TextBox { Text = "One line", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 96 }, true),
                ("details", new TextBox { Text = "One line", IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MinHeight = 96 }, true),
                ("a report", new TextBox { Text = "One line", IsReadOnly = true, AcceptsReturn = true, MinHeight = 96 }, true),
                ("one line", new TextBox { Text = "One line", MinHeight = 48 }, false),
            ];
            var panel = new StackPanel { Width = 300 };
            foreach ((string _, TextBox box, bool _) in boxes)
            {
                panel.Children.Add(box);
            }

            using var shown = new Shown(ThemeCase.Light, panel);
            shown.Settle();
            foreach ((string name, TextBox box, bool top) in boxes)
            {
                TextPresenterPlace(box, out double y, out double height);
                double middle = (box.Bounds.Height - height) / 2;
                double expected = top ? box.Padding.Top + box.BorderThickness.Top : middle;
                if (Math.Abs(y - expected) > 1)
                {
                    found.Add(string.Create(CultureInfo.InvariantCulture, $"{name}: the text starts {y:0.#} from the box's top, not {expected:0.#}."));
                }
            }

            return found;
        });
        Assert.IsEmpty(findings, string.Join(Environment.NewLine, findings));
    }

    // In 1.0 a placeholder in a box that scrolls sat 2 px left of and 2 px
    // below the text typed over it (issue 334). Here both start at one place.
    [TestMethod]
    public void APlaceholderStartsWhereTypedTextStarts()
    {
        List<string> findings = Headless.Run(() =>
        {
            var found = new List<string>();
            foreach (bool scrolls in new[] { true, false })
            {
                TextBox Make(string? text) => new()
                {
                    PlaceholderText = "Notes", Text = text, AcceptsReturn = scrolls, Height = scrolls ? 72 : double.NaN,
                    TextWrapping = scrolls ? TextWrapping.Wrap : TextWrapping.NoWrap,
                };
                TextBox empty = Make(null);
                TextBox typed = Make(scrolls ? string.Join("\n", Enumerable.Repeat("Notes", 12)) : "Notes");
                using var shown = new Shown(ThemeCase.Light, new StackPanel { Width = 300, Children = { empty, typed } });
                shown.Settle();
                TextBlock hint = Part<TextBlock>(empty, "PART_Placeholder");
                Assert.IsTrue(hint.IsEffectivelyVisible, "An empty box shows its placeholder.");
                Visual text = typed.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.TextPresenter>().Single();
                Point off = hint.TranslatePoint(default, empty)!.Value - text.TranslatePoint(default, typed)!.Value;
                if (Math.Abs(off.X) > 0.5 || Math.Abs(off.Y) > 0.5)
                {
                    found.Add(string.Create(CultureInfo.InvariantCulture, $"scrolls {scrolls}: the placeholder is {off.X:0.##}, {off.Y:0.##} from where typed text starts."));
                }
            }

            return found;
        });
        Assert.IsEmpty(findings, string.Join(Environment.NewLine, findings));
    }

    // Every row of buttons under a page, a panel or an editor has one gap, 8
    // (issue 334; 1.0's footers had 6 in some windows and 8 in others). A
    // journal row's own small buttons are inside the row, and closer.
    [TestMethod]
    public void RowsOfButtonsShareOneGap()
    {
        var found = new List<string>();
        int rows = 0;
        foreach (string file in Directory.EnumerateFiles(TokenFile.AxamlRoot, "*.axaml", SearchOption.AllDirectories))
        {
            foreach (System.Text.RegularExpressions.Match style in System.Text.RegularExpressions.Regex.Matches(
                File.ReadAllText(file), @"<Style Selector=""StackPanel\.(?<name>[\w-]+-(?:buttons|actions|footer))"">(?<body>.*?)</Style>", System.Text.RegularExpressions.RegexOptions.Singleline))
            {
                System.Text.RegularExpressions.Match gap = System.Text.RegularExpressions.Regex.Match(style.Groups["body"].Value, @"Property=""Spacing"" Value=""(?<gap>\d+)""");
                if (!gap.Success || style.Groups["name"].Value == "journals-row-buttons")
                {
                    continue;
                }

                rows++;
                if (gap.Groups["gap"].Value != "8")
                {
                    found.Add($"{System.IO.Path.GetFileName(file)}: {style.Groups["name"].Value} has a gap of {gap.Groups["gap"].Value}, not 8.");
                }
            }
        }

        Assert.IsGreaterThan(8, rows, "The rows of buttons were not found in the styles.");
        Assert.IsEmpty(found, string.Join(Environment.NewLine, found));
    }

    // A box's suggestions look as a drop-down's list does: the card's fill
    // and border, a row the height of a drop-down's, and no empty space after
    // the last one.
    [TestMethod]
    public void SuggestionsLookAsADropDownsListDoes()
    {
        List<string> findings = InEveryTheme(themeCase =>
        {
            var found = new List<string>();
            var box = new AutoCompleteBox { Width = 300, ItemsSource = new[] { "Fictional Letters", "Fictional Methods" }, FilterMode = AutoCompleteFilterMode.StartsWith, MinimumPrefixLength = 1 };
            var list = new ComboBox { Width = 300, ItemsSource = new[] { "Fictional Letters", "Fictional Methods" }, SelectedIndex = 0 };
            using var shown = new Shown(themeCase, new StackPanel { Children = { box, list } });
            shown.Settle();
            Part<TextBox>(box, "PART_TextBox").Focus(NavigationMethod.Tab);
            box.Text = "Fict";
            box.IsDropDownOpen = true;
            shown.Settle();
            Border face = (Border)box.GetVisualDescendants().OfType<Popup>().Single().Child!;
            ListBox suggestions = face.GetVisualDescendants().OfType<ListBox>().Single();
            ListBoxItem[] rows = [.. suggestions.GetVisualDescendants().OfType<ListBoxItem>()];
            Assert.HasCount(2, rows, "Both suggestions show.");
            shown.Expect(found, "the suggestions' fill", face.Background, "CardBackgroundBrush");
            shown.Expect(found, "the suggestions' border", face.BorderBrush, "CardBorderBrush");
            double below = suggestions.Bounds.Height - rows[1].TranslatePoint(new Point(0, rows[1].Bounds.Height), suggestions)!.Value.Y;
            if (below > 1)
            {
                found.Add($"{themeCase}: {below} of empty space after the last suggestion.");
            }

            suggestions.SelectedIndex = 0;
            shown.Settle();
            string fill = themeCase.Contrast is null ? "AccentMutedBackgroundBrush" : "AccentBrush";
            string ink = themeCase.Contrast is null ? "PrimaryTextBrush" : "OnAccentTextBrush";
            Avalonia.Controls.Presenters.ContentPresenter chosen = Part<Avalonia.Controls.Presenters.ContentPresenter>(rows[0], "PART_ContentPresenter");
            shown.Expect(found, "the chosen suggestion's fill", chosen.Background, fill);
            shown.Expect(found, "the chosen suggestion's text", chosen.Foreground, ink);
            double height = rows[0].Bounds.Height;
            box.IsDropDownOpen = false;
            list.IsDropDownOpen = true;
            shown.Settle();
            var popup = (Border)list.GetVisualDescendants().OfType<Popup>().Single().Child!;
            ComboBoxItem item = popup.GetVisualDescendants().OfType<ComboBoxItem>().First();
            Same(found, themeCase, "a suggestion's height", item.Bounds.Height, height);
            Avalonia.Controls.Presenters.ContentPresenter selected = Part<Avalonia.Controls.Presenters.ContentPresenter>(item, "PART_ContentPresenter");
            shown.Expect(found, "the drop-down's chosen item's fill", selected.Background, fill);
            shown.Expect(found, "the drop-down's chosen item's text", selected.Foreground, ink);
            return found;
        });
        Assert.IsEmpty(findings, string.Join(Environment.NewLine, findings));
    }

    // The rows of an open drop-down list in every theme (#507): the text of
    // the chosen row, plain and under the pointer, at 4.5:1 or more on its
    // fill, and that fill clearly another than a plain row's.
    [TestMethod]
    public void TheChosenRowOfAnOpenListIsReadableAndStandsOut()
    {
        List<string> findings = InEveryTheme(themeCase =>
        {
            var found = new List<string>();
            var list = new ComboBox { Width = 300, ItemsSource = new[] { "Fictional Letters", "Fictional Methods" }, SelectedIndex = 0 };
            using var shown = new Shown(themeCase, list);
            shown.Settle();
            list.IsDropDownOpen = true;
            shown.Settle();
            var face = (Border)list.GetVisualDescendants().OfType<Popup>().Single().Child!;
            Color ground = ((ISolidColorBrush)face.Background!).Color;
            ComboBoxItem[] rows = [.. face.GetVisualDescendants().OfType<ComboBoxItem>()];
            Color plain = Fill(rows[1], ground);
            foreach (string state in new[] { string.Empty, ":pointerover" })
            {
                With(rows[0], state);
                shown.Settle();
                Color fill = Fill(rows[0], ground);
                Color ink = ((ISolidColorBrush)Part<Avalonia.Controls.Presenters.ContentPresenter>(rows[0], "PART_ContentPresenter").Foreground!).Color;
                double ratio = Contrast.ContrastRatio(ink, fill);
                int step = Math.Max(Math.Abs(fill.R - plain.R), Math.Max(Math.Abs(fill.G - plain.G), Math.Abs(fill.B - plain.B)));
                if (ratio < 4.5 || step < 20)
                {
                    found.Add(string.Create(CultureInfo.InvariantCulture, $"{themeCase} {state}: {ink} on {fill}, {ratio:0.00}:1, {step} from the plain row's {plain}."));
                }
            }

            return found;
        });
        Assert.IsEmpty(findings, string.Join(Environment.NewLine, findings));
    }

    // A row's fill as it is seen: laid over the list's ground.
    private static Color Fill(ComboBoxItem row, Color ground)
    {
        if (Part<Avalonia.Controls.Presenters.ContentPresenter>(row, "PART_ContentPresenter").Background is not ISolidColorBrush brush)
        {
            return ground;
        }

        return ThemeTokens.Blend(ground, brush.Color, (float)(brush.Color.A / 255.0 * brush.Opacity));
    }

    // One Headless.Run for each case, so no theme outlives it.
    private static List<string> InEveryTheme(Func<ThemeCase, List<string>> look) =>
        [.. ThemeCase.All.SelectMany(themeCase => Headless.Run(() => look(themeCase)))];

    private static void Same<T>(List<string> found, ThemeCase themeCase, string what, T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            found.Add(string.Create(CultureInfo.InvariantCulture, $"{themeCase}: {what} is {actual}, not {expected}."));
        }
    }

    // The border that draws the box's frame.
    private static Border Frame(Control box) => box switch
    {
        TextBox => Part<Border>(box, "PART_BorderElement"),
        CalendarDatePicker => Part<Border>(box, "Background"),
        NumericUpDown => Part<ButtonSpinner>(box, "PART_Spinner").GetVisualDescendants().OfType<Border>().First(border => border.TemplatedParent is ButtonSpinner),
        _ => Part<Border>(Part<TextBox>(box, "PART_TextBox"), "PART_BorderElement"),
    };

    private static void TextPresenterPlace(TextBox box, out double y, out double height)
    {
        Visual text = box.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.TextPresenter>().Single();
        y = text.TranslatePoint(default, box)!.Value.Y;
        height = text.Bounds.Height;
    }

    private static T Part<T>(Control owner, string name)
        where T : Control =>
        owner.GetVisualDescendants().OfType<T>().FirstOrDefault(part => part.Name == name)
        ?? throw new AssertFailedException($"{owner.GetType().Name} has no {typeof(T).Name}#{name}.");

    private static T With<T>(T control, string pseudoClass)
        where T : StyledElement
    {
        if (pseudoClass.Length > 0)
        {
            ((IPseudoClasses)control.Classes).Set(pseudoClass, true);
        }

        return control;
    }

    // A window over the content in one theme case.
    private sealed class Shown : IDisposable
    {
        private readonly ThemeCase _themeCase;

        public Shown(ThemeCase themeCase, Control content)
        {
            _themeCase = themeCase;
            themeCase.Apply(Application.Current!);
            Window = new Window { Width = 420, Height = 420, Content = content };
            Window.Bind(TemplatedControl.BackgroundProperty, Window.GetResourceObservable("BoardBackgroundBrush"));
            Window.Show();
        }

        public Window Window { get; }

        public void Settle()
        {
            Dispatcher.UIThread.RunJobs();
            Window.UpdateLayout();
            Easing.WaitUntilSteady(Window);
        }

        // Adds a line when the brush is not the token's colour.
        public void Expect(List<string> found, string what, IBrush? brush, string token)
        {
            Assert.IsTrue(Window.TryFindResource(token, Window.ActualThemeVariant, out object? value), token + " resolves.");
            Color expected = ((ISolidColorBrush)value!).Color;
            if (brush is not ISolidColorBrush solid || solid.Color != expected || solid.Opacity < 1)
            {
                found.Add($"{_themeCase}: {what} is {(brush as ISolidColorBrush)?.Color.ToString() ?? brush?.ToString() ?? "none"}, not {token} {expected}.");
            }
        }

        public void Dispose() => Window.Close();
    }
}
