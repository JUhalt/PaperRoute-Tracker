using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Styles;
using PaperRoute.Desktop.Tests.Legibility;

namespace PaperRoute.Desktop.Tests.Styles;

// A press shows at once (#472): Button.axaml, Chip.axaml and Rail.axaml say a
// face takes its pressed look with no transition, and the release too. Each
// button class of these families is pressed for real, through the headless input:
// with the mouse (moved over it first, its hover's easing let finish), with
// Space (focused from the keyboard), and with Enter (which clicks without a
// pressed look, Button.OnKeyDown at 12.1.6), in all six theme cases.
//
// As NoStateSpecimenEasesIntoItsState does, the check watches for the
// cause and reads no moment: an EasingWatch records every value a
// transition writes to the button and its template parts from the moment
// before the press, so a press that eases is named whether or not the
// easing has finished, or stopped, when anyone looks. The face is read
// besides, at once after the press: it must hold its pressed token's brush.
public sealed partial class GalleryStateTests
{
    private static readonly TimeSpan s_pressLimit = TimeSpan.FromMinutes(3);

    private static readonly TimeSpan s_settleLimit = TimeSpan.FromSeconds(10);

    // Every button class of these families, with the token its face holds
    // hovered and pressed (Button.axaml, Chip.axaml, Rail.axaml; under a
    // contrast theme a pressed chip takes the selection pair, Contrast.axaml).
    // The link is the Board's (Board.axaml) and shows its press in its text.
    // A rail page has no pressed look; the checked one must keep its face.
    private static readonly PressSpecimen[] s_pressable =
    [
        new("Secondary", [], ContentPresenter.BackgroundProperty, "HoverBackgroundBrush", "HoverBackgroundBrush"),
        new("SecondaryNamed", ["secondary"], ContentPresenter.BackgroundProperty, "HoverBackgroundBrush", "HoverBackgroundBrush"),
        new("Primary", ["primary"], ContentPresenter.BackgroundProperty, ThemeTokens.AccentHoverBrush, ThemeTokens.AccentPressedBrush),
        new("Quiet", ["quiet"], ContentPresenter.BackgroundProperty, "HoverBackgroundBrush", "HoverBackgroundBrush"),
        new("Danger", ["danger"], ContentPresenter.BackgroundProperty, "HoverBackgroundBrush", "HoverBackgroundBrush"),
        new("Compact", ["compact"], ContentPresenter.BackgroundProperty, "HoverBackgroundBrush", "HoverBackgroundBrush"),
        new("QuietIcon", ["quiet", "icon"], ContentPresenter.BackgroundProperty, "HoverBackgroundBrush", "HoverBackgroundBrush"),
        new("Nav", ["nav"], ContentPresenter.BackgroundProperty, "HoverBackgroundBrush", "HoverBackgroundBrush", Toggle: true, CheckedHovered: "AccentMutedBackgroundBrush", CheckedPressed: "AccentMutedBackgroundBrush"),
        new("NavChecked", ["nav"], ContentPresenter.BackgroundProperty, "HoverBackgroundBrush", "HoverBackgroundBrush", Toggle: true, Checked: true, CheckedHovered: "AccentMutedBackgroundBrush", CheckedPressed: "AccentMutedBackgroundBrush"),
        new("Link", ["link"], ContentPresenter.ForegroundProperty, "AccentBrush", "AccentSecondaryBrush"),
        new("Chip", ["chip"], ContentPresenter.BackgroundProperty, "HoverBackgroundBrush", "HoverBackgroundBrush", ContrastPressed: "AccentBrush"),
        new("ChipWarning", ["chip", "warning"], ContentPresenter.BackgroundProperty, ThemeTokens.WarningChipHoverBrush, ThemeTokens.WarningChipHoverBrush, ContrastPressed: "AccentBrush"),
        new("ChipDanger", ["chip", "danger"], ContentPresenter.BackgroundProperty, ThemeTokens.DangerChipHoverBrush, ThemeTokens.DangerChipHoverBrush, ContrastPressed: "AccentBrush"),
        new("ChipActive", ["chip", "active"], ContentPresenter.BackgroundProperty, ThemeTokens.AccentChipHoverBrush, ThemeTokens.AccentChipHoverBrush, ContrastPressed: "AccentBrush"),
        new("ToggleChip", ["chip"], ContentPresenter.BackgroundProperty, "HoverBackgroundBrush", "HoverBackgroundBrush", Toggle: true, CheckedHovered: ThemeTokens.AccentChipHoverBrush, CheckedPressed: ThemeTokens.AccentChipHoverBrush, ContrastPressed: "AccentBrush"),
        new("ToggleChipChecked", ["chip"], ContentPresenter.BackgroundProperty, "HoverBackgroundBrush", "HoverBackgroundBrush", Toggle: true, Checked: true, CheckedHovered: ThemeTokens.AccentChipHoverBrush, CheckedPressed: ThemeTokens.AccentChipHoverBrush, ContrastPressed: "AccentBrush"),
        new("ChipCompact", ["chip", "compact"], ContentPresenter.BackgroundProperty, "HoverBackgroundBrush", "HoverBackgroundBrush", ContrastPressed: "AccentBrush"),
        new("TagChip", ["chip", "tag"], ContentPresenter.BackgroundProperty, "HoverBackgroundBrush", "HoverBackgroundBrush", Toggle: true, CheckedHovered: ThemeTokens.AccentChipHoverBrush, CheckedPressed: ThemeTokens.AccentChipHoverBrush, ContrastPressed: "AccentBrush"),
        new("RailCommand", ["rail"], ContentPresenter.BackgroundProperty, "HoverBackgroundBrush", "HoverBackgroundBrush"),
        new("RailCurrent", ["rail", "current"], ContentPresenter.BackgroundProperty, "AccentMutedBackgroundBrush", "AccentMutedBackgroundBrush"),
        new("RailOffline", ["rail", "info"], ContentPresenter.BackgroundProperty, "InfoMutedBackgroundBrush", "InfoMutedBackgroundBrush"),
        new("RailPageChecked", ["rail"], ContentPresenter.BackgroundProperty, "HoverBackgroundBrush", "HoverBackgroundBrush", Checked: true, CheckedHovered: "AccentMutedBackgroundBrush", CheckedPressed: "AccentMutedBackgroundBrush", Page: true),
    ];

    // The guard of #472. Before the fix, in Light and Dark, the primary and
    // quiet buttons and every chip eased into their pressed face from Space,
    // and the primary button from the mouse too: the rule that sets a pressed
    // face was reached before the rule that takes the face's transition away
    // (Button.axaml's head says why). And every press, in every theme case,
    // started Fluent's transition of the button's RenderTransform. The
    // release is checked too: it snaps back. A toggle's release under the
    // mouse, and Enter, also change its checked state, and in Light and Dark
    // the face's background eases into its new look as a hover does
    // (Button.axaml's head): that one easing is allowed and written out;
    // everything else about the release and Enter is judged, as for any
    // button.
    [TestMethod]
    public void EveryButtonClassShowsAPressAtOnce()
    {
        var faults = new List<string>();
        foreach (ThemeCase themeCase in ThemeCase.All)
        {
            (List<string> found, List<string> notes) = Headless.Run(() => PressEach(themeCase, s_pressable, []), s_pressLimit);
            faults.AddRange(found);
            foreach (string note in notes)
            {
                TestContext.WriteLine(note);
            }
        }

        Assert.IsEmpty(faults, "Presses and releases that do not show at once:" + Environment.NewLine + string.Join(Environment.NewLine, faults));
        TestContext.WriteLine($"{s_pressable.Length} button classes show a press at once, from the mouse and from Space, in {ThemeCase.All.Count} theme cases; Enter shows no press.");
    }

    // The check's teeth: #472's fault put back. A copy of the primary
    // button's pressed rule as it was before the fix, with no Transitions
    // setter, is set on the page, so Avalonia reaches it before the app's own
    // rules, as it reached the old rule before the one that took the
    // transition away. The face then eases into its pressed shade from the
    // mouse and from Space, and the check names both easings.
    [TestMethod]
    public void ThePressCheckFailsAPressedRuleThatLeavesTheTransitionOn()
    {
        List<string> faults = Headless.Run(() =>
        {
            ThemeCase.Light.Apply(Application.Current!);
            Assert.IsTrue(Application.Current!.TryGetResource(ThemeTokens.AccentPressedBrush, ThemeVariant.Light, out object? pressed), "No AccentPressedBrush in Light.");
            var old = new Style(selector => selector.OfType<Button>().Class("primary").Class(":pressed").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"))
            {
                Setters = { new Setter(ContentPresenter.BackgroundProperty, pressed) },
            };
            return PressEach(ThemeCase.Light, [.. s_pressable.Where(specimen => specimen.Name == "Primary")], [old]).Faults;
        }, s_pressLimit);

        string all = string.Join(Environment.NewLine, faults);
        CollectionAssert.Contains(faults, "Light: Primary, mouse press: a transition wrote to Primary's ContentPresenter.Background.", "The check names the mouse press's easing:" + Environment.NewLine + all);
        CollectionAssert.Contains(faults, "Light: Primary, Space press: a transition wrote to Primary's ContentPresenter.Background.", "The check names the Space press's easing:" + Environment.NewLine + all);
    }

    // The check's teeth for the button's own transform: a pressed rule on
    // the page that sets the primary button's RenderTransform with no
    // Transitions setter is reached before Button:pressed takes Fluent's
    // transition away, so the transform eases from the mouse and from Space.
    [TestMethod]
    public void ThePressCheckFailsAPressedTransformThatEases()
    {
        List<string> faults = Headless.Run(() =>
        {
            var shrink = new Style(selector => selector.OfType<Button>().Class("primary").Class(":pressed"))
            {
                Setters = { new Setter(Visual.RenderTransformProperty, null) },
            };
            return PressEach(ThemeCase.Light, [.. s_pressable.Where(specimen => specimen.Name == "Primary")], [shrink]).Faults;
        }, s_pressLimit);

        string all = string.Join(Environment.NewLine, faults);
        CollectionAssert.Contains(faults, "Light: Primary, mouse press: a transition wrote to Primary's Button.RenderTransform.", "The check names the mouse press's easing of the transform:" + Environment.NewLine + all);
        CollectionAssert.Contains(faults, "Light: Primary, Space press: a transition wrote to Primary's Button.RenderTransform.", "The check names the Space press's easing of the transform:" + Environment.NewLine + all);
    }

    // The check's teeth for the release: a face transition rule on the page
    // with a class, as the chips' own rule was before the fix, comes back
    // before the face is set when :pressed goes, so the release from Space
    // eases (Button.axaml's head says why).
    [TestMethod]
    public void ThePressCheckFailsAReleaseThatEases()
    {
        List<string> faults = Headless.Run(() =>
        {
            var family = new Style(selector => selector.OfType<Button>().Class("primary").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"))
            {
                Setters =
                {
                    new Setter(Animatable.TransitionsProperty, new Transitions
                    {
                        new BrushTransition { Property = ContentPresenter.BackgroundProperty, Duration = TimeSpan.FromMilliseconds(100) },
                    }),
                },
            };
            return PressEach(ThemeCase.Light, [.. s_pressable.Where(specimen => specimen.Name == "Primary")], [family]).Faults;
        }, s_pressLimit);

        string all = string.Join(Environment.NewLine, faults);
        CollectionAssert.Contains(faults, "Light: Primary, Space release: a transition wrote to Primary's ContentPresenter.Background.", "The check names the Space release's easing:" + Environment.NewLine + all);
    }

    // The check's teeth for a toggle's release: a checked rule on the page
    // that sets the nav toggle's RenderTransform eases it when the mouse
    // release checks the toggle, as Fluent's transition of the transform is
    // back by then. Only the face's background may ease on a check change.
    [TestMethod]
    public void ThePressCheckFailsAToggleReleaseThatEasesMoreThanItsFace()
    {
        List<string> faults = Headless.Run(() =>
        {
            var tilt = new Style(selector => selector.OfType<ToggleButton>().Class("nav").Class(":checked"))
            {
                Setters = { new Setter(Visual.RenderTransformProperty, TransformOperations.Parse("scale(0.9)")) },
            };
            return PressEach(ThemeCase.Light, [.. s_pressable.Where(specimen => specimen.Name == "Nav")], [tilt]).Faults;
        }, s_pressLimit);

        string all = string.Join(Environment.NewLine, faults);
        CollectionAssert.Contains(faults, "Light: Nav, mouse release: a transition wrote to Nav's ToggleButton.RenderTransform.", "The check names the toggle's eased transform on the mouse release:" + Environment.NewLine + all);
        Assert.IsFalse(faults.Any(fault => fault.EndsWith("Nav's ContentPresenter.Background.", StringComparison.Ordinal)), "The face's own easing on a check change is allowed:" + Environment.NewLine + all);
    }

    // Shows each specimen in a window in the theme case (with the extra
    // styles on the page), presses each one with the mouse, Space and
    // Enter, and returns what fails and what a toggle's release does.
    // Call inside Headless.Run.
    private static (List<string> Faults, List<string> Notes) PressEach(ThemeCase themeCase, IReadOnlyList<PressSpecimen> specimens, IReadOnlyList<Style> extras)
    {
        themeCase.Apply(Application.Current!);
        var page = new WrapPanel { Margin = new Thickness(20), VerticalAlignment = VerticalAlignment.Top };
        page.Styles.AddRange(extras);

        foreach (PressSpecimen specimen in specimens)
        {
            Button button = specimen.Page ? new RadioButton { IsChecked = specimen.Checked }
                : specimen.Toggle ? new ToggleButton { IsChecked = specimen.Checked }
                : new Button();
            button.Name = specimen.Name;
            button.Content = specimen.Name;
            button.Margin = new Thickness(0, 0, 12, 12);
            button.Classes.AddRange(specimen.Classes);
            page.Children.Add(button);
        }

        var window = new Window { Width = 900, Height = 400, Content = page };
        window.Bind(Window.BackgroundProperty, window.GetResourceObservable("BoardBackgroundBrush"));
        window.Show();
        var faults = new List<string>();
        var notes = new List<string>();
        try
        {
            Dispatcher.UIThread.RunJobs();
            foreach (PressSpecimen specimen in specimens)
            {
                Press(window, themeCase, specimen, faults, notes);
            }
        }
        finally
        {
            window.Close();
        }

        return (faults, notes);
    }

    private static void Press(Window window, ThemeCase themeCase, PressSpecimen specimen, List<string> faults, List<string> notes)
    {
        Button button = window.GetVisualDescendants().OfType<Button>().Single(candidate => candidate.Name == specimen.Name);
        ContentPresenter? face = button.GetVisualDescendants().OfType<ContentPresenter>()
            .FirstOrDefault(part => part.Name == Presenter && part.TemplatedParent == button);
        string who = $"{themeCase.Name}: {specimen.Name}";
        if (face is null)
        {
            faults.Add($"{who}: has no {Presenter}.");
            return;
        }

        bool contrast = ThemeCase.ContrastCases.Contains(themeCase);
        Point centre = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)
            ?? throw new AssertFailedException($"{who}: not in the window.");
        var away = new Point(window.Width - 4, window.Height - 4);

        // The mouse: over it, its hover's easing let finish, then down and up.
        window.MouseMove(centre, RawInputModifiers.None);
        if (!BoardWindow.WaitFor(() => button.Classes.Contains(":pointerover") && Holds(face, specimen.Property, specimen.HoveredKey(button)) && Settled(face), s_settleLimit))
        {
            faults.Add($"{who}: hovered, the face did not settle on {specimen.HoveredKey(button)}; holds {Describe(face, face.GetValue(specimen.Property))} in {specimen.Property.Name}.");
        }
        else
        {
            // The hover still eases, but under a contrast theme.
            bool eases = face.Transitions?.OfType<TransitionBase>().Any(transition => transition.Property == ContentPresenter.BackgroundProperty) == true;
            if (eases == contrast)
            {
                faults.Add($"{who}: hovered, the face {(eases ? "has" : "has lost")} its background's transition.");
            }

            using (var watch = new EasingWatch([specimen.Name], Visual.RenderTransformProperty))
            {
                window.MouseDown(centre, MouseButton.Left, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                CheckPressed(button, face, specimen, contrast, who + ", mouse press", watch, faults);
            }

            using (var watch = new EasingWatch([specimen.Name], Visual.RenderTransformProperty))
            {
                window.MouseUp(centre, MouseButton.Left, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                if (specimen.Toggle)
                {
                    notes.Add($"{who}, mouse release (checked now {IsChecked(button)}): " + (watch.Eased.Count == 0 ? "nothing eased." : "eased " + string.Join(", ", watch.Eased) + "."));
                }

                // A toggle's face eases into its new checked look, so it is
                // not read at once.
                CheckReleased(button, face, specimen, specimen.Toggle ? null : specimen.HoveredKey(button), who + ", mouse release", watch, faults, CheckChange(specimen, contrast));
            }
        }

        window.MouseMove(away, RawInputModifiers.None);
        Wait(face, () => !button.Classes.Contains(":pointerover"), who + ", the mouse gone", faults);

        // Space: focused from the keyboard, down and up.
        button.Focus(NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();
        using (var watch = new EasingWatch([specimen.Name], Visual.RenderTransformProperty))
        {
            window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            Dispatcher.UIThread.RunJobs();
            CheckPressed(button, face, specimen, contrast, who + ", Space press", watch, faults);
        }

        using (var watch = new EasingWatch([specimen.Name], Visual.RenderTransformProperty))
        {
            window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            Dispatcher.UIThread.RunJobs();
            CheckReleased(button, face, specimen, null, who + ", Space release", watch, faults);
        }

        Wait(face, () => true, who + ", after Space", faults);

        // Enter: a click with no pressed look; a toggle's checked state changes.
        using (var watch = new EasingWatch([specimen.Name], Visual.RenderTransformProperty))
        {
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            Dispatcher.UIThread.RunJobs();
            if (button.Classes.Contains(":pressed"))
            {
                faults.Add($"{who}, Enter: carries :pressed.");
            }

            window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            Dispatcher.UIThread.RunJobs();
            if (specimen.Toggle)
            {
                notes.Add($"{who}, Enter (checked now {IsChecked(button)}): " + (watch.Eased.Count == 0 ? "nothing eased." : "eased " + string.Join(", ", watch.Eased) + "."));
            }

            string? allowed = CheckChange(specimen, contrast);
            faults.AddRange(watch.Eased.Where(line => line != allowed).Select(line => $"{who}, Enter: a transition wrote to {line}."));
        }

        Wait(face, () => true, who + ", after Enter", faults);
    }

    // At once after a press: the button carries :pressed, its face holds its
    // pressed token's brush, and no transition wrote anything.
    private static void CheckPressed(Button button, ContentPresenter face, PressSpecimen specimen, bool contrast, string where, EasingWatch watch, List<string> faults)
    {
        if (!button.Classes.Contains(":pressed"))
        {
            faults.Add($"{where}: does not carry :pressed.");
        }

        string key = specimen.PressedKey(button, contrast);
        object? held = face.GetValue(specimen.Property);
        object? expected = Token(face, key);
        if (expected is null || !ReferenceEquals(held, expected))
        {
            faults.Add($"{where}: the face holds {Describe(face, held)} in {specimen.Property.Name}, not {key}{Colour(expected)}.");
        }

        faults.AddRange(watch.Eased.Select(line => $"{where}: a transition wrote to {line}."));
    }

    // At once after a release: :pressed is gone, the face holds the given
    // token's brush (if one is given), and no transition wrote anything
    // (but the allowed line, if one is given).
    private static void CheckReleased(Button button, ContentPresenter face, PressSpecimen specimen, string? key, string where, EasingWatch watch, List<string> faults, string? allowed = null)
    {
        if (button.Classes.Contains(":pressed"))
        {
            faults.Add($"{where}: still carries :pressed.");
        }

        if (key is not null)
        {
            object? held = face.GetValue(specimen.Property);
            object? expected = Token(face, key);
            if (expected is null || !ReferenceEquals(held, expected))
            {
                faults.Add($"{where}: the face holds {Describe(face, held)} in {specimen.Property.Name}, not {key}{Colour(expected)}.");
            }
        }

        faults.AddRange(watch.Eased.Where(line => line != allowed).Select(line => $"{where}: a transition wrote to {line}."));
    }

    // The one easing a toggle's change of checked state may start: its
    // face's background, as a hover's, in Light and Dark. None for a button
    // that is no toggle, and none under a contrast theme.
    private static string? CheckChange(PressSpecimen specimen, bool contrast) =>
        specimen.Toggle && !contrast ? $"{specimen.Name}'s {nameof(ContentPresenter)}.{ContentPresenter.BackgroundProperty.Name}" : null;

    // Runs the interface thread until the condition holds and no easing
    // holds the face's background; a fault if it does not within the limit.
    private static void Wait(ContentPresenter face, Func<bool> condition, string where, List<string> faults)
    {
        if (!BoardWindow.WaitFor(() => condition() && Settled(face), s_settleLimit))
        {
            faults.Add($"{where}: the face did not settle within {s_settleLimit.TotalSeconds} s.");
        }
    }

    private static bool Holds(Control part, AvaloniaProperty property, string key) =>
        Token(part, key) is { } expected && ReferenceEquals(part.GetValue(property), expected);

    // No transition holds the face's background: what it shows is the value
    // of its rules.
    private static bool Settled(ContentPresenter face) =>
        ReferenceEquals(face.Background, face.GetBaseValue(ContentPresenter.BackgroundProperty).GetValueOrDefault());

    private static bool IsChecked(Button button) => button is ToggleButton { IsChecked: true };

    // One button class to press: its name and classes, whether it is a
    // toggle or a rail page (and checked at first), the face's property that shows the
    // press, and the token that property holds hovered and pressed, checked
    // (for a toggle) and under a contrast theme where those differ.
    private sealed record PressSpecimen(
        string Name,
        string[] Classes,
        StyledProperty<IBrush?> Property,
        string Hovered,
        string Pressed,
        bool Toggle = false,
        bool Checked = false,
        string? CheckedHovered = null,
        string? CheckedPressed = null,
        string? ContrastPressed = null,
        bool Page = false)
    {
        public string HoveredKey(Button button) => IsChecked(button) ? CheckedHovered ?? Hovered : Hovered;

        public string PressedKey(Button button, bool contrast) =>
            contrast && ContrastPressed is { } underContrast ? underContrast
            : IsChecked(button) ? CheckedPressed ?? Pressed
            : Pressed;
    }
}
