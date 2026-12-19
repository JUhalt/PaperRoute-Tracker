using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Legibility;

namespace PaperRoute.Desktop.Tests.Styles;

// A card's menu is a popup (the harness and style design, parts 2.7 and 3.3;
// HeadlessLimits.md, row 6). On Windows, Linux and macOS a popup is a window
// of its own; the headless platform has no popup windows, so it draws a
// popup inside the window that opened it, in that window's frame. The sweeps open no popup, so the style gallery hosts a
// menu presenter, a tooltip and a scroller in the page instead
// (StyleGallery), and the rules judge those. These tests hold that
// arrangement to the real thing: the real card menu's colours and font are
// the hosted specimen's, in all six theme cases, and where a popup's pixels
// go on the headless platform is recorded, so a change of it fails here.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class FluentPopupTests : StorageCheckedTests
{
    // The margin of a card menu's picture around the menu, in pixels.
    private const int PictureMargin = 12;

    public TestContext TestContext { get; set; } = null!;

    // The ⋯ menu of the Board's first card, opened as a click opens it
    // (MenuFlyout.ShowAt on the ⋯ button), against the gallery's hosted menu:
    // the menu's background, an off item's text colour (Move to File Drawer...,
    // set off here as the read-only rule sets an item off, since every item is
    // on over the example since #423's FILING; before CARDMENU every item was
    // off and the danger class's Delete… was read), its separators'
    // colour, which must be the card border's (Board.axaml), and the off item's font, which must name Inter first, as
    // the window's text does (EveryTextOnTheBoardAndGalleryResolvesToInter).
    // A picture of each real menu, card-menu-<case>.png, is cut from the
    // window's frame around it.
    [TestMethod]
    public void TheRealCardMenuMatchesItsGallerySpecimen()
    {
        SweepSubject gallery = Sweep.Subjects.Single(subject => subject.Name == "Styles/Gallery");
        SweepSubject board = Sweep.Subjects.Single(subject => subject.Name == "Page/Board");
        var faults = new List<string>();
        foreach (ThemeCase themeCase in ThemeCase.All)
        {
            MenuLook hosted = Sweep.Show(gallery, themeCase, (window, _) =>
            {
                Easing.WaitUntilSteady(window);
                MenuFlyoutPresenter menu = window.GetVisualDescendants().OfType<MenuFlyoutPresenter>().Single(presenter => presenter.Name == "MenuSpecimen");
                return MenuLook.Of(menu, menu.Items.OfType<MenuItem>().Single(item => item.Name == "MenuItemOff"));
            });

            (MenuLook real, Color border) = Sweep.Show(board, themeCase, (window, _) =>
            {
                Easing.WaitUntilSteady(window);
                (CardView card, MenuFlyoutPresenter menu) = OpenCardMenu(window);
                try
                {
                    MenuItem off = card.MoreMenu.Items.OfType<MenuItem>().First(item => (string?)item.Header == "Move to File Drawer...");
                    off.IsEnabled = false;
                    Easing.WaitUntilSteady(window);
                    PixelRect around = Pixels(Bounds(menu, window));
                    Pictures.Save(
                        window,
                        $"card-menu-{themeCase.Name.ToLowerInvariant()}",
                        TestContext,
                        new PixelRect(around.X - PictureMargin, around.Y - PictureMargin, around.Width + (2 * PictureMargin), around.Height + (2 * PictureMargin)));
                    Color cardBorder = window.TryFindResource("CardBorderBrush", window.ActualThemeVariant, out object? brush) && brush is ISolidColorBrush solid
                        ? solid.Color
                        : throw new AssertFailedException($"{themeCase}: the window finds no CardBorderBrush.");
                    return (MenuLook.Of(menu, off), cardBorder);
                }
                finally
                {
                    card.MoreMenu.Hide();
                    Dispatcher.UIThread.RunJobs();
                }
            });

            TestContext.WriteLine($"{themeCase}: hosted {hosted}; real {real}; card border {MenuLook.Name(border)}.");
            faults.AddRange(hosted.Against(real, themeCase.Name));
            if (real.Family != "Inter")
            {
                faults.Add($"{themeCase}: the real menu's item text names {real.Family} first, not Inter.");
            }

            if (real.SeparatorInk != border)
            {
                faults.Add($"{themeCase}: the real menu's separators are {MenuLook.Name(real.SeparatorInk)}, not the card border's {MenuLook.Name(border)}.");
            }
        }

        Assert.IsEmpty(faults, "The real card menu against the gallery's specimen:" + Environment.NewLine + string.Join(Environment.NewLine, faults));

        // Teeth of the comparison itself, on made-up looks, not on a menu
        // drawn by Fluent: a real menu in Fluent 12.1.6's own Light colours
        // (its menu background #F2F2F2, its off ink and separator #66000000)
        // against a specimen in the tokens' is named on every count.
        MenuLook light = new(Color.Parse("#FFFFFF"), Color.Parse("#6B7280"), Color.Parse("#DAE4E7"), "Inter");
        CollectionAssert.AreEqual(
            new[]
            {
                "Light: the real menu's background is #FFF2F2F2, not the specimen's #FFFFFFFF.",
                "Light: the real menu's off item is #66000000, not the specimen's #FF6B7280.",
                "Light: the real menu's separators are #66000000, not the specimen's #FFDAE4E7.",
            },
            light.Against(light with { Background = Color.Parse("#F2F2F2"), OffInk = Color.Parse("#66000000"), SeparatorInk = Color.Parse("#66000000") }, "Light").ToArray(),
            "A real menu in Fluent's own colours.");
    }

    // Where a popup's pixels go on the headless platform (HeadlessLimits.md,
    // row 6): the card menu opened over the Board is drawn inside the window,
    // with no popup root of its own, so its top level is the window, and the
    // window's frame changes under it, to the menu's background. Were the platform
    // to give popups windows of their own, as the desktop platforms do, the
    // menu's top level would not be the window and its pixels would not be in
    // the window's frame: this fails, and row 6 is read again.
    [TestMethod]
    public void APopupsPixelsAreInTheWindowsFrame()
    {
        SweepSubject board = Sweep.Subjects.Single(subject => subject.Name == "Page/Board");
        string report = Sweep.Show(board, ThemeCase.Light, (window, _) =>
        {
            Easing.WaitUntilSteady(window);
            FramePixels before = FramePixels.Capture(window);
            (CardView card, MenuFlyoutPresenter menu) = OpenCardMenu(window);
            try
            {
                Easing.WaitUntilSteady(window);
                Assert.AreSame(window, TopLevel.GetTopLevel(menu), "The card menu's top level is the window that opened it.");
                Assert.IsFalse(menu.GetVisualAncestors().OfType<PopupRoot>().Any(), "The card menu has no popup root of its own.");
                string hosts = string.Join(" < ", menu.GetVisualAncestors().OfType<Control>().Where(host => host.TemplatedParent is null).Select(host => host.GetType().Name));

                PixelRect area = Pixels(Bounds(menu, window));
                FramePixels after = FramePixels.Capture(window);
                Assert.IsTrue(after.Contains(area), $"The menu ({area}) lies inside the window's {after.Width} x {after.Height} frame.");
                // The menu's background is the card colour, so over a card
                // many pixels keep their colour: what must change is every
                // pixel that was not the menu's background, most of them to it.
                Color background = ((ISolidColorBrush)menu.Background!).Color;
                int changed = 0;
                int otherBefore = 0;
                int nowBackground = 0;
                for (int y = area.Y; y < area.Bottom; y++)
                {
                    for (int x = area.X; x < area.Right; x++)
                    {
                        Color was = before.At(x, y);
                        Color now = after.At(x, y);
                        changed += now != was ? 1 : 0;
                        if (was != background)
                        {
                            otherBefore++;
                            nowBackground += now == background ? 1 : 0;
                        }
                    }
                }

                Color? commonest = after.CommonestOwnColour(area, []);
                Assert.IsGreaterThan(area.Width * area.Height / 10, otherBefore, $"Under the menu ({area}) the window showed more than the menu's background before it opened, so the check can see the menu.");
                Assert.IsGreaterThan(otherBefore / 2, nowBackground, $"Most of the window's pixels under the menu ({area}) that were not the menu's background {background} take it when the menu opens.");
                Assert.AreEqual(background, commonest, "The window's frame under the menu is mostly the menu's background.");
                return string.Create(CultureInfo.InvariantCulture, $"the menu at {area} in the window's frame, inside {hosts}: {changed} of its {area.Width * area.Height} pixels changed when it opened, {nowBackground} of the {otherBefore} that were not the menu's background {background} took it, and it is their commonest colour");
            }
            finally
            {
                card.MoreMenu.Hide();
                Dispatcher.UIThread.RunJobs();
            }
        });

        TestContext.WriteLine(report);
    }

    // Opens the ⋯ menu of the window's first shown card, as a click does,
    // and finds the menu presenter its items are in.
    private static (CardView Card, MenuFlyoutPresenter Menu) OpenCardMenu(Window window)
    {
        CardView card = window.GetVisualDescendants().OfType<CardView>().First(view => view.IsEffectivelyVisible);
        Button more = card.FindControl<Button>("More") ?? throw new AssertFailedException("The card has no More button.");
        card.MoreMenu.ShowAt(more);
        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(card.MoreMenu.IsOpen, "The card menu opens.");
        MenuFlyoutPresenter menu = card.MoreMenu.Items.OfType<MenuItem>().First().GetVisualAncestors().OfType<MenuFlyoutPresenter>().FirstOrDefault()
            ?? throw new AssertFailedException("The card menu's items are not in a menu presenter.");
        return (card, menu);
    }

    // A control's bounds in the window (headless draws at scale 1, so in pixels).
    private static Rect Bounds(Control control, Window window)
    {
        Point origin = control.TranslatePoint(default, window) ?? throw new AssertFailedException($"{control} is not in the window.");
        return new Rect(origin, control.Bounds.Size);
    }

    private static PixelRect Pixels(Rect rect)
    {
        int left = (int)Math.Floor(rect.X);
        int top = (int)Math.Floor(rect.Y);
        return new PixelRect(left, top, (int)Math.Ceiling(rect.Right) - left, (int)Math.Ceiling(rect.Bottom) - top);
    }

    // What a menu draws with: its background, an off item's text colour, its
    // separators' colour (none if it has none, and a fault if they differ),
    // and the first family the off item's font names.
    private sealed record MenuLook(Color? Background, Color? OffInk, Color? SeparatorInk, string Family)
    {
        public static MenuLook Of(MenuFlyoutPresenter menu, MenuItem off)
        {
            TextBlock text = off.GetVisualDescendants().OfType<ContentPresenter>().Single(presenter => presenter.Name == "PART_HeaderPresenter")
                .GetVisualDescendants().OfType<TextBlock>().First(block => !string.IsNullOrEmpty(block.Text));
            Color?[] separators = [.. menu.Items.OfType<Separator>().Select(separator => ColourOf(separator.Background)).Distinct()];
            if (separators.Length > 1)
            {
                throw new AssertFailedException($"The menu's separators differ: {string.Join(", ", separators.Select(Name))}.");
            }

            return new MenuLook(ColourOf(menu.Background), ColourOf(text.Foreground), separators.SingleOrDefault(), text.FontFamily.FamilyNames.PrimaryFamilyName);
        }

        // Where the real menu differs from this, the specimen.
        public IEnumerable<string> Against(MenuLook real, string themeCase)
        {
            if (real.Background != Background)
            {
                yield return $"{themeCase}: the real menu's background is {Name(real.Background)}, not the specimen's {Name(Background)}.";
            }

            if (real.OffInk != OffInk)
            {
                yield return $"{themeCase}: the real menu's off item is {Name(real.OffInk)}, not the specimen's {Name(OffInk)}.";
            }

            if (real.SeparatorInk != SeparatorInk)
            {
                yield return $"{themeCase}: the real menu's separators are {Name(real.SeparatorInk)}, not the specimen's {Name(SeparatorInk)}.";
            }

            if (real.Family != Family)
            {
                yield return $"{themeCase}: the real menu's item text names {real.Family} first, not the specimen's {Family}.";
            }
        }

        public override string ToString() => $"background {Name(Background)}, off item {Name(OffInk)}, separators {Name(SeparatorInk)}, font {Family}";

        public static string Name(Color? colour) => colour is { } c ? $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}" : "no solid colour";

        private static Color? ColourOf(IBrush? brush) => brush is ISolidColorBrush solid ? solid.Color : null;
    }
}
