using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Threading;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.ManuscriptPage.Route;
using PaperRoute.Desktop.RouteMap;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.ViewModels.ManuscriptPage.Route;

namespace PaperRoute.Desktop.Tests.RouteMap;

// R3 for the Route (#429): the kinds the Route section shows are told apart
// without colour, in all six theme cases, judged by the harness's own rule
// (Rules.R3Measures, Rules.R3Findings). The map's four kinds of stretch, each
// drawn alone in its slot as its key's swatch (RouteSwatch), differ by
// pattern: plain, lined across, lined down, hatched. The waypoints' six
// kinds each carry their word on the card (RouteTexts.KindText), drawn here
// alone in a slot of one size, in the waypoint's own ink, so no two differ
// in colour only. Pictures and numbers are saved beside the harness's
// (route-r3-<what>-<case>.png).
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class RouteKindTests
{
    private const double Scale = 4;
    private const double Swatch = 12;

    // A word's slot is its line on the card: the line's height, and about
    // the width of the widest word, so the words fill their slots as they
    // fill the card's line.
    private const double WordWidth = 90;
    private const double WordHeight = 16;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void RouteKindsAreToldApartWithoutColour()
    {
        var findings = new List<string>();
        foreach (ThemeCase themeCase in ThemeCase.All)
        {
            // The map's kinds of stretch.
            var stretches = Enum.GetValues<RouteSegmentKind>()
                .Select(kind => (kind.ToString(), (Func<Control>)(() => new RouteSwatch { Kind = kind })))
                .ToList();
            findings.AddRange(Judge(themeCase, "stretches", stretches, Swatch, Swatch));

            // The waypoints' kinds, by their words in their ink.
            var words = Enum.GetValues<ManuscriptRouteWaypointKind>()
                .Select(kind =>
                {
                    var waypoint = new ManuscriptRouteWaypoint { Kind = kind, Decision = EditorialDecision.Accepted, Stage = PaperStage.Submitted };
                    return (kind.ToString(), (Func<Control>)(() =>
                    {
                        var word = new TextBlock { Text = RouteTexts.KindText(kind), Classes = { "route-kind" }, Margin = default, VerticalAlignment = VerticalAlignment.Center };
                        RouteInk.SetKey(word, RouteTexts.InkKey(waypoint));
                        return word;
                    }));
                })
                .ToList();
            findings.AddRange(Judge(themeCase, "waypoints", words, WordWidth, WordHeight));
        }

        Assert.IsEmpty(findings, "Route kinds alike without colour:" + Environment.NewLine + string.Join(Environment.NewLine, findings));
    }

    // The rule's teeth here: two swatches of one kind differ in nothing, so
    // they share a pattern and fail under a contrast theme.
    [TestMethod]
    public void TwoStretchesOfOneKindAreFoundAlike()
    {
        List<string> findings = Judge(
            ThemeCase.Hcblack,
            "teeth",
            [("journal", () => new RouteSwatch { Kind = RouteSegmentKind.Journal }), ("journal again", () => new RouteSwatch { Kind = RouteSegmentKind.Journal })],
            Swatch,
            Swatch,
            save: false);
        Assert.HasCount(1, findings);
        StringAssert.Contains(findings[0], "journal and journal again");
    }

    // Draws each kind alone in its slot on the card, at render scale 4,
    // saves the picture and the numbers, and returns R3's findings.
    private List<string> Judge(ThemeCase themeCase, string what, IReadOnlyList<(string Name, Func<Control> Create)> kinds, double width, double height, bool save = true)
    {
        (FramePixels frame, List<(string Name, PixelRect Area)> slots) = Headless.Run(() =>
        {
            themeCase.Apply(Application.Current!);
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = width,
                Margin = new Thickness(height),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
            };
            var placed = new List<(string Name, Border Slot)>();
            foreach ((string name, Func<Control> create) in kinds)
            {
                var slot = new Border { Width = width, Height = height, Child = create() };
                slot.Bind(Border.BackgroundProperty, slot.GetResourceObservable("CardBackgroundBrush"));
                row.Children.Add(slot);
                placed.Add((name, slot));
            }

            var window = new Window { Width = (kinds.Count * width * 2) + (height * 2), Height = height * 3, Content = row };
            window.Bind(Window.BackgroundProperty, window.GetResourceObservable("CardBackgroundBrush"));
            window.Show();
            try
            {
                window.SetRenderScaling(Scale);
                if (save)
                {
                    Pictures.Save(window, $"route-r3-{what}-{themeCase.Name.ToLowerInvariant()}", TestContext);
                }
                else
                {
                    Dispatcher.UIThread.RunJobs();
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(30);
                }

                FramePixels captured = FramePixels.Capture(window);
                var areas = new List<(string Name, PixelRect Area)>();
                foreach ((string name, Border slot) in placed)
                {
                    Point origin = slot.TranslatePoint(default, window) ?? throw new AssertFailedException($"The slot of {name} is not in the window.");
                    var area = new PixelRect((int)Math.Round(origin.X * Scale), (int)Math.Round(origin.Y * Scale), (int)Math.Round(width * Scale), (int)Math.Round(height * Scale));
                    Assert.IsTrue(captured.Contains(area), $"The slot of {name} lies outside the frame.");
                    areas.Add((name, area));
                }

                return (captured, areas);
            }
            finally
            {
                window.Close();
            }
        });

        IReadOnlyList<PatternMeasure> measures = Rules.R3Measures(themeCase.Name, frame, slots);
        TestContext.WriteLine($"{themeCase} {what}: " + string.Join("; ", measures.Select(measured =>
            $"{measured.One} and {measured.Other} {(measured.Differing * 100).ToString("F1", CultureInfo.InvariantCulture)} %")));
        return [.. Rules.R3Findings(measures, themeCase.Contrast is not null).Select(finding => $"{themeCase} {what}: {finding.Line}")];
    }
}
