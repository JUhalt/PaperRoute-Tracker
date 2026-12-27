using System.Globalization;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.ViewModels.Board;

namespace PaperRoute.Desktop.Tests.Fonts;

// The one embedded font family, and one R7 result on every runner (the
// harness and style design, part 2.6). Inter comes from the app's one font
// step (PaperRouteFonts.UsePaperRouteFonts), which TestApp calls as Program
// does. These checks show that every text of the built surfaces and the
// style gallery resolves to Inter first, that Inter has a glyph for every
// character they show, and that Inter itself draws the text in each weight
// the styles use, not a fallback or a simulated weight. The probe draws a
// fixed sheet whose R7 verdicts cannot flip on any system and compares what
// this runner draws with Fonts/Expected/r7-probe.json.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class EmbeddedFontTests : StorageCheckedTests
{
    private const string Inter = "Inter";

    // The probe's one sentence, long enough to hold many stems at different
    // places on the pixel grid, so a text drawn with grey edges still has a
    // pixel near full ink on every runner.
    private const string ProbeText = "Example: retrieval practice in an introductory statistics course, 2nd journal";

    private const string ProbeFile = "r7-probe.json";
    private const string ActualFile = "r7-probe.actual.json";

    private static readonly string[] s_probeColumns =
    [
        "theme case", "line", "size", "weight", "ink", "surface", "pair ratio", "strongest ratio", "full ink", "pixels over 1.5", "verdict", "expected",
    ];

    // Small text pairs near 4.5:1 (part 2.6): reported as numbers on every
    // run, never judged here, so their behaviour on each system is visible
    // without making the probe flaky. Whether they pass is R7's sweep's job.
    private static readonly (string Case, string Line, string Ink, string Surface)[] s_nearPairs =
    [
        ("Light", "near: muted on board", "MutedTextBrush", "BoardBackgroundBrush"),
        ("Light", "near: muted on card", "MutedTextBrush", "CardBackgroundBrush"),
        ("Light", "near: accent on board", "AccentBrush", "BoardBackgroundBrush"),
        ("Light", "near: secondary on board", "SecondaryTextBrush", "BoardBackgroundBrush"),
        ("Dark", "near: muted on card", "MutedTextBrush", "CardBackgroundBrush"),
    ];

    private static readonly JsonSerializerOptions s_json = new()
    {
        PropertyNameCaseInsensitive = true,
        RespectRequiredConstructorParameters = true,
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public TestContext TestContext { get; set; } = null!;

    // Every TextBlock (an AccessText included) and text presenter shown on
    // the built surfaces (the Board on the example library, on each of its
    // shelves) and the style gallery names Inter first in its resolved
    // family. First, the check's own teeth: a text that names another family
    // is reported, and a text beside it that inherits the window's is not.
    // This judges the declared name only; that Inter's face really loads and
    // draws is proved by EveryCharacterTheAppShowsHasAGlyphInInter and
    // TheEmbeddedFamilyDrawsTheText. The one exception is the Diagnostics
    // report box, which takes the technical font (IsTheReportBox); the teeth
    // show that the same font anywhere else is reported.
    [TestMethod]
    public void EveryTextOnTheBoardAndGalleryResolvesToInter()
    {
        FontFamily technical = TechnicalFamily();
        IReadOnlyList<string> teeth = Headless.Run(() =>
        {
            var lines = new StackPanel();
            lines.Children.Add(new TextBlock { Name = "Inherits", Text = "Inherits the window's family" });
            lines.Children.Add(new TextBlock { Name = "Names", Text = "Names its own family", FontFamily = new FontFamily("Segoe UI") });
            var other = new TextBlock { Name = "Technical", Text = "Takes the technical font outside the report box" };
            other.Bind(TextBlock.FontFamilyProperty, other.GetResourceObservable(TechnicalFontKey));
            lines.Children.Add(other);
            var window = new Window { Width = 400, Height = 120, Content = lines };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                return NotInterFirst(TextsIn(window, "Teeth").Where(text => !IsTheReportBox(text, technical)));
            }
            finally
            {
                window.Close();
            }
        });
        Assert.HasCount(2, teeth, "The teeth: only the text that names Segoe UI and the one in the technical font:" + Environment.NewLine + string.Join(Environment.NewLine, teeth));
        StringAssert.Contains(teeth[0], "TextBlock#Names");
        StringAssert.Contains(teeth[1], "TextBlock#Technical");

        IReadOnlyList<ShownText> texts = ShownTexts();
        foreach (IGrouping<string, ShownText> place in texts.GroupBy(text => text.Place))
        {
            TestContext.WriteLine($"{place.Key}: {place.Count()} texts, families {string.Join(" | ", place.Select(text => text.Family.ToString()).Distinct())}");
        }

        Assert.IsTrue(texts.Any(text => IsTheReportBox(text, technical)), "No sweep showed the Diagnostics report box in the technical font.");
        IReadOnlyList<string> problems = NotInterFirst(texts.Where(text => !IsTheReportBox(text, technical)));
        Assert.IsEmpty(problems, "Texts whose resolved family does not name Inter first:" + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    // Every character of every text the built surfaces and the gallery show
    // (the example library's text included, on all three shelves) has a
    // glyph in Inter, at the text's own weight, so no character falls back to
    // another font that differs by system. Text a person types is not judged:
    // nothing is typed here. First, the teeth: the card's old ⋯ (U+22EF),
    // which Inter lacks, is reported, and its "···" (three U+00B7) is not.
    // The Diagnostics report box is not judged: it takes the technical font,
    // whose face is each system's own monospace (IsTheReportBox).
    [TestMethod]
    public void EveryCharacterTheAppShowsHasAGlyphInInter()
    {
        FontFamily technical = TechnicalFamily();
        IReadOnlyList<ShownText> texts = [.. ShownTexts().Where(text => !IsTheReportBox(text, technical))];
        var teeth = new List<ShownText>
        {
            texts[0] with { Place = "Teeth", Element = "TextBlock#Old", Text = "⋯" },
            texts[0] with { Place = "Teeth", Element = "TextBlock#New", Text = "···" },
        };

        (IReadOnlyList<string> teethProblems, IReadOnlyList<string> problems, int characters, IReadOnlyList<string> faces) = Headless.Run(() =>
        {
            (IReadOnlyList<string> missingInTeeth, _, _) = MissingGlyphs(teeth);
            (IReadOnlyList<string> missing, int checkedCount, IReadOnlyList<string> used) = MissingGlyphs(texts);
            return (missingInTeeth, missing, checkedCount, used);
        });
        Assert.HasCount(1, teethProblems, "The teeth: only the old ⋯:" + Environment.NewLine + string.Join(Environment.NewLine, teethProblems));
        StringAssert.StartsWith(teethProblems[0], "U+22EF ");

        TestContext.WriteLine($"{texts.Count} texts, {characters} distinct characters checked against Inter, in its faces {string.Join(", ", faces)}.");
        Assert.IsGreaterThan(40, characters, "The texts hold more than the letters of one word.");
        Assert.IsEmpty(problems, "Characters with no glyph in Inter:" + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    // A TextBlock in a window, in each weight the styles use (Regular,
    // SemiBold, Bold), is laid out, and every run of its layout is drawn by
    // Inter's own face of that weight: the glyph typeface's family is Inter
    // (FamilyOf: Inter's SemiBold face names its family "Inter SemiBold" and
    // its typographic family "Inter"), its weight the asked one, and nothing
    // is simulated (no bold made by thickening a lighter face).
    [TestMethod]
    public void TheEmbeddedFamilyDrawsTheText()
    {
        FontWeight[] weights = [FontWeight.Normal, FontWeight.SemiBold, FontWeight.Bold];
        IReadOnlyList<string> found = Headless.Run(() =>
        {
            var lines = new StackPanel();
            foreach (FontWeight weight in weights)
            {
                lines.Children.Add(new TextBlock { Text = ProbeText, FontWeight = weight });
            }

            var window = new Window { Width = 800, Height = 200, Content = lines };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                var seen = new List<string>();
                foreach (TextBlock block in lines.Children.OfType<TextBlock>())
                {
                    List<ShapedTextRun> runs = [.. block.TextLayout.TextLines.SelectMany(line => line.TextRuns).OfType<ShapedTextRun>()];
                    Assert.IsNotEmpty(runs, $"The {block.FontWeight} text has no shaped run.");
                    seen.AddRange(runs.Select(run =>
                    {
                        GlyphTypeface face = run.GlyphRun.GlyphTypeface;
                        return $"{block.FontWeight}: {FamilyOf(face)} {face.Weight} {face.FontSimulations} (family name \"{face.FamilyName}\", typographic \"{face.TypographicFamilyName}\")";
                    }));
                }

                return seen;
            }
            finally
            {
                window.Close();
            }
        });

        foreach (string run in found)
        {
            TestContext.WriteLine(run);
        }

        string[] expected = [.. weights.Select(weight => $"{weight}: {Inter} {weight} {FontSimulations.None}")];
        CollectionAssert.AreEquivalent(
            expected,
            found.Select(run => run[..run.IndexOf(" (", StringComparison.Ordinal)]).Distinct().ToList(),
            "Each weight is drawn by Inter's face of that weight, with nothing simulated.");
    }

    // The proof that one R7 result is the same on every runner (part 2.6;
    // limits row 7): the sheet of Fonts/Expected/r7-probe.json, drawn in
    // Light and Dark, gives the file's verdicts here, by R7's own function;
    // a line whose strongest pixel is full ink gives the file's ratio to two
    // decimals; any other line lies within the file's tolerance below it.
    // The Windows, Ubuntu and macOS runners run this same test against the
    // same file, so passing on each is the comparison. It fails when a
    // verdict differs, when a full-ink ratio differs at two decimals, or
    // when another ratio is outside the written tolerance; then it writes
    // r7-probe.actual.json beside the pictures. It also fails on a file
    // whose tolerance would let a verdict flip, or whose ratio is not its
    // pair's. Every value it reads, the near pairs included (numbers only),
    // goes to legibility-r7-probe.txt beside the pictures.
    [TestMethod]
    public void R7_TheProbeGivesTheCheckedInResultOnEveryRunner()
    {
        string folder = Pictures.Directory();
        string actualPath = Path.Combine(folder, ActualFile);
        if (File.Exists(actualPath))
        {
            File.Delete(actualPath);
        }

        ProbeExpectation file = ReadProbeFile();
        Assert.IsEmpty(FileProblems(file), "The probe's file is not sound:" + Environment.NewLine + string.Join(Environment.NewLine, FileProblems(file)));

        var problems = new List<string>();
        var actual = new List<object>();
        var rows = new List<IReadOnlyList<string>>();
        foreach (string caseName in file.Lines.Select(line => line.Case).Distinct())
        {
            ThemeCase themeCase = ThemeCase.All.Single(known => known.Name == caseName);
            List<ProbeLine> judged = [.. file.Lines.Where(line => line.Case == caseName)];
            List<SheetLine> sheet =
            [
                .. judged.Select(line => new SheetLine(line.Line, line.Size, line.Weight, line.Ink, line.Surface)),
                .. s_nearPairs.Where(pair => pair.Case == caseName).Select(pair => new SheetLine(pair.Line, 12, "Regular", pair.Ink, pair.Surface)),
            ];

            SweepFrame read = Sweep.Read(Sheet(sheet), themeCase, TestContext);
            Assert.AreEqual(0, read.HiddenTexts, $"{caseName}: every line of the sheet is drawn in full.");
            Assert.HasCount(sheet.Count, read.Texts, $"{caseName}: one text per line of the sheet.");
            for (int index = 0; index < sheet.Count; index++)
            {
                SheetLine line = sheet[index];
                DrawnText text = read.Texts.Single(drawn => drawn.Element == "TextBlock#" + LineName(index));
                Assert.AreEqual(ProbeText, text.Text, $"{caseName} {line.Line}: the sheet's sentence.");
                Assert.IsNotNull(text.Ink, $"{caseName} {line.Line}: the ink is one opaque colour.");
                Assert.AreEqual(line.Ink, line.Ink.StartsWith('#') ? Rules.Hex(text.Ink.Value) : text.InkToken, $"{caseName} {line.Line}: drawn in its ink.");
                Assert.AreEqual(line.Surface, line.Surface.StartsWith('#') ? Rules.Hex(text.Surface) : text.SurfaceToken, $"{caseName} {line.Line}: drawn on its surface.");

                double pair = Contrast.ContrastRatio(text.Ink.Value, text.Surface);
                bool fullInk = text.FullInk > 0;
                ProbeLine? expected = index < judged.Count ? judged[index] : null;
                string verdict = Rules.R7([text]).Count == 0 ? "pass" : "fail";
                rows.Add(
                [
                    caseName, line.Line, Number(line.Size), line.Weight, line.Ink, line.Surface, Measurements.Number(pair), Measurements.Number(text.Strongest),
                    text.FullInk.ToString(CultureInfo.InvariantCulture), text.PixelsOver.ToString(CultureInfo.InvariantCulture),
                    expected is null ? "not judged" : verdict, expected?.Verdict ?? "-",
                ]);
                if (expected is null)
                {
                    continue;
                }

                actual.Add(new
                {
                    @case = caseName,
                    line = line.Line,
                    size = line.Size,
                    weight = line.Weight,
                    ink = line.Ink,
                    surface = line.Surface,
                    ratio = Math.Round(text.Strongest, 2),
                    verdict,
                    tolerance = expected.Tolerance,
                    pairRatio = Math.Round(pair, 2),
                    fullInk = text.FullInk,
                    pixelsOver = text.PixelsOver,
                });
                problems.AddRange(Compare(expected, pair, text.Strongest, fullInk, verdict));
            }
        }

        string measured = Measurements.Write(folder, "R7", "probe", s_probeColumns, rows);
        TestContext.WriteLine($"Measured values saved: {measured}");
        foreach (IReadOnlyList<string> row in rows)
        {
            TestContext.WriteLine("  " + string.Join(" | ", row));
        }

        if (problems.Count > 0)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(actualPath, JsonSerializer.Serialize(new { lines = actual }, s_json).ReplaceLineEndings("\n") + "\n");
        }

        Assert.IsEmpty(problems, $"The probe differs from {ProbeFile} on this runner (what it drew: {actualPath}):" + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    // The file's own check holds a fail line to R7's line, 4.40:1
    // (Thresholds.R7Text), not to 4.5:1, since R7 passes a text from 4.40: a
    // fail line at 4.45:1 or at the line itself could pass on a runner and is
    // reported, naming 4.40; a fail line a step under the line or at the real
    // file's 1.84:1 is not, nor a pass line whose tolerance reaches down to
    // 4.5:1 exactly. The lines are built in code.
    [TestMethod]
    public void R7_TheProbeFileHoldsEachFailLineUnderR7sLine()
    {
        var file = new ProbeExpectation("a probe built in code", "each line's tolerance chosen for this test",
        [
            new ProbeLine("Light", "near", 12, "Regular", "#727881", "#FFFFFF", 4.45, "fail", 0),
            new ProbeLine("Light", "edge", 12, "Regular", "#7A777F", "#FFFFFF", Thresholds.R7Text, "fail", 0),
            new ProbeLine("Light", "under", 12, "Regular", "#6D7A85", "#FFFFFF", Math.BitDecrement(Thresholds.R7Text), "fail", 0),
            new ProbeLine("Light", "faint", 12, "Regular", "#B8C0C8", "#FFFFFF", 1.84, "fail", 0),
            new ProbeLine("Light", "body", 12, "Regular", "SecondaryTextBrush", "CardBackgroundBrush", 5.0, "pass", 0.5),
        ]);

        Assert.AreEqual(
            "Light near: fails, but its ratio 4.45:1 is not below R7's line, 4.40:1, so a runner could pass it." + Environment.NewLine +
            "Light edge: fails, but its ratio 4.40:1 is not below R7's line, 4.40:1, so a runner could pass it.",
            string.Join(Environment.NewLine, FileProblems(file)),
            "Only the fail lines at or above R7's line are reported.");
    }

    // What differs between one line as the file gives it and as drawn here.
    private static IEnumerable<string> Compare(ProbeLine expected, double pair, double strongest, bool fullInk, string verdict)
    {
        string where = $"{expected.Case} {expected.Line}";
        string drawn = Measurements.Number(strongest);
        if (verdict != expected.Verdict)
        {
            yield return $"{where}: R7 gives {verdict} ({drawn}:1 by its strongest pixel), the file {expected.Verdict}.";
        }

        if (Measurements.Number(pair) != Measurements.Number(expected.Ratio))
        {
            yield return $"{where}: its ink on its surface is {Measurements.Number(pair)}:1, the file says {Measurements.Number(expected.Ratio)}:1.";
        }

        if (fullInk && drawn != Measurements.Number(expected.Ratio))
        {
            yield return $"{where}: its strongest pixel is full ink at {drawn}:1, not the file's {Measurements.Number(expected.Ratio)}:1.";
        }

        double lowest = Math.Round(expected.Ratio - expected.Tolerance, 2);
        double rounded = Math.Round(strongest, 2);
        if (!fullInk && (rounded < lowest || rounded > expected.Ratio))
        {
            yield return $"{where}: no pixel is full ink and its strongest is {drawn}:1, outside {Measurements.Number(lowest)} to {Measurements.Number(expected.Ratio)} (the file's tolerance {Measurements.Number(expected.Tolerance)}).";
        }
    }

    // Faults of the file itself: a line whose tolerance would let its
    // verdict flip on some runner, a verdict that is neither pass nor fail,
    // or a theme case or line given twice.
    private static List<string> FileProblems(ProbeExpectation file)
    {
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(file.About) || string.IsNullOrWhiteSpace(file.ToleranceReason))
        {
            problems.Add("The file must say what it holds and why its tolerances are what they are.");
        }

        if (file.Lines.Count == 0)
        {
            problems.Add("The file has no lines.");
        }

        foreach (ProbeLine line in file.Lines)
        {
            string where = $"{line.Case} {line.Line}";
            if (!ThemeCase.All.Any(known => known.Name == line.Case))
            {
                problems.Add($"{where}: no theme case is named {line.Case}.");
            }

            if (line.Tolerance < 0)
            {
                problems.Add($"{where}: a tolerance below 0.");
            }

            // A pass line keeps its whole tolerance above 4.5:1, wider than R7
            // needs; a fail line lies below R7's line, 4.40:1
            // (Thresholds.R7Margin), where R7 begins to pass a text.
            switch (line.Verdict)
            {
                case "pass" when line.Ratio - line.Tolerance < Thresholds.Text:
                    problems.Add($"{where}: passes at {Measurements.Number(line.Ratio)}:1, but its tolerance reaches below {Thresholds.Text}:1, so a runner could fail it.");
                    break;
                case "fail" when line.Ratio >= Thresholds.R7Text:
                    problems.Add($"{where}: fails, but its ratio {Measurements.Number(line.Ratio)}:1 is not below R7's line, {Measurements.Number(Thresholds.R7Text)}:1, so a runner could pass it.");
                    break;
                case "pass" or "fail":
                    break;
                default:
                    problems.Add($"{where}: the verdict \"{line.Verdict}\" is neither pass nor fail.");
                    break;
            }
        }

        problems.AddRange(file.Lines.GroupBy(line => (line.Case, line.Line)).Where(group => group.Count() > 1).Select(group => $"{group.Key.Case} {group.Key.Line}: given twice."));
        return problems;
    }

    private static ProbeExpectation ReadProbeFile()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fonts", "Expected", ProbeFile);
        Assert.IsTrue(File.Exists(path), $"The probe's file is copied to the output: {path}");
        return JsonSerializer.Deserialize<ProbeExpectation>(File.ReadAllText(path), s_json)
            ?? throw new AssertFailedException($"{path} holds no probe.");
    }

    // The probe's sheet in one theme case: one line per entry, each a
    // TextBlock of the sentence on a padded Border of its surface, named
    // Line0, Line1 and so on in order. A colour written with # is used as
    // it is; any other is a token key, followed in the theme.
    private static SweepSubject Sheet(IReadOnlyList<SheetLine> lines) => new("Fonts/R7Probe", null, 900, 40 + (lines.Count * 48), _ =>
    {
        var page = new StackPanel { Margin = new Thickness(20), Spacing = 8 };
        for (int index = 0; index < lines.Count; index++)
        {
            SheetLine line = lines[index];
            var text = new TextBlock
            {
                Name = LineName(index),
                Text = ProbeText,
                FontSize = line.Size,
                FontWeight = Enum.Parse<FontWeight>(line.Weight),
            };
            Paint(text, TextBlock.ForegroundProperty, line.Ink);
            var surface = new Border { Padding = new Thickness(12, 8), HorizontalAlignment = HorizontalAlignment.Left, Child = text };
            Paint(surface, Border.BackgroundProperty, line.Surface);
            page.Children.Add(surface);
        }

        return page;
    });

    private static string LineName(int index) => "Line" + index.ToString(CultureInfo.InvariantCulture);

    private static void Paint(Control control, AvaloniaProperty property, string brush)
    {
        if (brush.StartsWith('#'))
        {
            control.SetValue(property, new SolidColorBrush(Color.Parse(brush)));
        }
        else
        {
            control.Bind(property, control.GetResourceObservable(brush));
        }
    }

    private static string Number(double value) => value.ToString(CultureInfo.InvariantCulture);

    // Every text the font checks read: each subject the sweeps show (every
    // built target surface, and the style gallery), in Light; the Board on
    // each of its shelves in turn, so every card of the example library is
    // shown once.
    private static IReadOnlyList<ShownText> ShownTexts()
    {
        var texts = new List<ShownText>();
        foreach (SweepSubject subject in Sweep.Subjects)
        {
            texts.AddRange(Sweep.Show(subject, ThemeCase.Light, (window, view) =>
            {
                if (view.DataContext is not BoardViewModel board)
                {
                    return TextsIn(window, subject.Name);
                }

                var shelves = new List<ShownText>();
                for (int shelf = 0; shelf < board.Shelves.Count; shelf++)
                {
                    board.SelectedShelfIndex = shelf;
                    Dispatcher.UIThread.RunJobs();
                    shelves.AddRange(TextsIn(window, $"{subject.Name}, shelf {shelf}"));
                }

                return shelves;
            }));
        }

        foreach (string place in Sweep.Subjects.Select(subject => subject.Name))
        {
            Assert.IsTrue(texts.Any(text => text.Place.StartsWith(place, StringComparison.Ordinal)), $"{place}: no text was found.");
        }

        return texts;
    }

    // Every visible TextBlock (an AccessText included) and text presenter in
    // the window with text, with its resolved family, style and weight.
    private static List<ShownText> TextsIn(Window window, string place)
    {
        var texts = new List<ShownText>();
        foreach (Control control in window.GetVisualDescendants().OfType<Control>())
        {
            ShownText? text = control switch
            {
                TextBlock block => new ShownText(place, Label(control), TextOf(block) ?? string.Empty, block.FontFamily, block.FontStyle, block.FontWeight),
                TextPresenter presenter => new ShownText(place, Label(control), presenter.Text ?? string.Empty, presenter.FontFamily, presenter.FontStyle, presenter.FontWeight),
                _ => null,
            };
            if (text is not null && !string.IsNullOrWhiteSpace(text.Text) && control.IsEffectivelyVisible)
            {
                texts.Add(text);
            }
        }

        return texts;
    }

    // The technical font (Tokens.axaml): a monospace family each system has
    // (Consolas, Menlo, DejaVu Sans Mono and the rest), which the Diagnostics
    // report box takes so the report reads as today's Consolas did
    // (AboutDiagnosticsTests.TheReportBoxIsMonospace).
    private const string TechnicalFontKey = "TechnicalFontFamily";

    // The one control whose text may take the technical font instead of
    // Inter: the Diagnostics report box (Settings.axaml,
    // TextBox.diagnostics-report). Its face is the system's own, so it is
    // held to that family here, and to no glyph of Inter's.
    private const string ReportBoxElement = "TextBox#DiagnosticsReportBox/";

    private static bool IsTheReportBox(ShownText text, FontFamily technical) =>
        text.Element.StartsWith(ReportBoxElement, StringComparison.Ordinal)
        && text.Family.FamilyNames.SequenceEqual(technical.FamilyNames, StringComparer.Ordinal);

    private static FontFamily TechnicalFamily() => Headless.Run(() =>
        Application.Current!.TryGetResource(TechnicalFontKey, ThemeVariant.Light, out object? value) && value is FontFamily family
            ? family
            : throw new AssertFailedException($"The app has no {TechnicalFontKey} (Tokens.axaml)."));

    private static List<string> NotInterFirst(IEnumerable<ShownText> texts) =>
    [
        .. texts.Where(text => text.Family.FamilyNames.PrimaryFamilyName != Inter)
            .Select(text => $"{text.Place}: {text.Element} \"{text.Text}\" resolves to \"{text.Family}\""),
    ];

    // Each character of the texts, by code point, that Inter's face for the
    // text (its own family, style and weight, which must resolve to Inter)
    // has no glyph for; how many distinct characters were checked; and the
    // faces used. Run on the interface thread, where the font manager lives.
    private static (IReadOnlyList<string> Missing, int Checked, IReadOnlyList<string> Faces) MissingGlyphs(IEnumerable<ShownText> texts)
    {
        var missing = new List<string>();
        var faces = new Dictionary<(FontFamily, FontStyle, FontWeight), GlyphTypeface>();
        var seen = new HashSet<(int, GlyphTypeface)>();
        var characters = new HashSet<int>();
        foreach (ShownText text in texts)
        {
            var key = (text.Family, text.Style, text.Weight);
            if (!faces.TryGetValue(key, out GlyphTypeface? face))
            {
                Assert.IsTrue(FontManager.Current.TryGetGlyphTypeface(new Typeface(text.Family, text.Style, text.Weight), out face), $"No face for {text.Family} {text.Style} {text.Weight}.");
                Assert.AreEqual(Inter, FamilyOf(face), $"{text.Family} {text.Style} {text.Weight} resolves to {face.FamilyName}, not Inter.");
                faces[key] = face;
            }

            foreach (Rune rune in text.Text.EnumerateRunes())
            {
                if (Rune.IsWhiteSpace(rune) || Rune.IsControl(rune))
                {
                    continue;
                }

                characters.Add(rune.Value);
                if (!face.CharacterToGlyphMap.ContainsGlyph(rune.Value) && seen.Add((rune.Value, face)))
                {
                    missing.Add(string.Create(CultureInfo.InvariantCulture, $"U+{rune.Value:X4} \"{rune}\" in {text.Place}: {text.Element} \"{text.Text}\" ({FamilyOf(face)} {text.Weight})"));
                }
            }
        }

        return (missing, characters.Count, [.. faces.Values.Select(face => $"{FamilyOf(face)} {face.Weight} {face.Style}").Distinct().Order(StringComparer.Ordinal)]);
    }

    // A face's family: its typographic family where the font names one (the
    // name the font gives a family of more than four faces, which is how
    // Inter's SemiBold face says "Inter"), otherwise its family name.
    private static string FamilyOf(GlyphTypeface face) =>
        string.IsNullOrEmpty(face.TypographicFamilyName) ? face.FamilyName : face.TypographicFamilyName;

    private static string Label(Control control)
    {
        string own = string.IsNullOrEmpty(control.Name) ? control.GetType().Name : $"{control.GetType().Name}#{control.Name}";
        Control? named = control.GetVisualAncestors().OfType<Control>().FirstOrDefault(ancestor => !string.IsNullOrEmpty(ancestor.Name) && ancestor.TemplatedParent is null);
        return named is null ? own : $"{named.GetType().Name}#{named.Name}/{own}";
    }

    private static string? TextOf(TextBlock block) =>
        !string.IsNullOrEmpty(block.Text) ? block.Text
        : block.Inlines is { Count: > 0 } inlines ? string.Concat(inlines.OfType<Run>().Select(run => run.Text))
        : null;

    // One text the font checks read: where it is shown, its element, its
    // text, and its resolved family, style and weight.
    private sealed record ShownText(string Place, string Element, string Text, FontFamily Family, FontStyle Style, FontWeight Weight);

    // One line of the probe's sheet.
    private sealed record SheetLine(string Line, double Size, string Weight, string Ink, string Surface);

    // Fonts/Expected/r7-probe.json: what it is, why its tolerances are what
    // they are, and its lines.
    private sealed record ProbeExpectation(string About, string ToleranceReason, IReadOnlyList<ProbeLine> Lines);

    // One judged line: its theme case and name, size, weight, ink and
    // surface (token keys, or # colours), the pair's ratio, its verdict, and
    // how far below the ratio a line with no full-ink pixel may lie.
    private sealed record ProbeLine(string Case, string Line, double Size, string Weight, string Ink, string Surface, double Ratio, string Verdict, double Tolerance);
}
