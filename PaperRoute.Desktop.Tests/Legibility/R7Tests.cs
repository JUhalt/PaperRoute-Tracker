using System.Globalization;
using Avalonia;
using Avalonia.Media;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Styles;

namespace PaperRoute.Desktop.Tests.Legibility;

// R7, drawn text at 4.5:1 by its strongest pixel (the harness design, part
// 2.4), as a sweep over every subject the harness can build
// (Sweep.Subjects), in the six theme cases, judging.
//
// A text passes when its strongest pixel reaches 4.40:1: 4.5 less the
// margin the maintainer allowed on 2026-11-28 (Thresholds.R7Margin), so
// that the systems' different grey edges on small text do not fail it.
// Listed known failures are left out. For every text element of every
// subject and case the sweep writes the token ratio where one exists, the
// strongest-pixel ratio, the full-ink pixel count and the margin over 4.5
// (not over R7's line), the thinnest margin first, to
// legibility-r7-<case>.txt beside the pictures, the same form on every
// system, so the runners' files can be laid side by side.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class R7Tests : StorageCheckedTests
{
    internal static readonly string[] Columns =
    [
        "theme case", "subject", "element", "text", "ink", "ink token", "surface", "surface token",
        "token ratio", "strongest ratio", "full ink", "margin", "bounds",
    ];

    public static IEnumerable<object[]> CaseRows => ThemeCase.Rows(ThemeCase.All);

    public TestContext TestContext { get; set; } = null!;

    // P_R7_CardTitlesHaveTheirContrastOnScreenInLight and ...InDark still
    // judge the Board's titles, at 4.5:1 with no margin: the Board subject is
    // shown as it opens, on the Pipeline shelf, while P-R7 checks the seven
    // titles of all three shelves. The harness design has this sweep absorb
    // them as its Board rows; that is a follow-up listed on #418: add
    // Page/Board subjects whose Shown sets SelectedShelfIndex to 1 and to 2,
    // measure them on the runners, then fold P-R7 in and rename it as the
    // design's naming rule says (P_R7_ becomes R7_).
    [TestMethod]
    [DynamicData(nameof(CaseRows))]
    public void R7_EveryTextHasItsContrastByItsStrongestPixel(string caseName)
    {
        CollectionAssert.IsSubsetOf(
            TargetSurfaceCatalog.Surfaces.Select(surface => surface.Name).ToList(),
            Sweep.Subjects.Select(subject => subject.Name).ToList(),
            "The sweep shows every built target surface.");

        IReadOnlyList<KnownFailure> known = KnownFailures.Load();
        ThemeCase themeCase = ThemeCase.Named(caseName);
        var texts = new List<DrawnText>();
        foreach (SweepSubject subject in Sweep.Subjects)
        {
            SweepFrame read = Sweep.Read(subject, themeCase, TestContext);
            Assert.IsNotEmpty(read.Texts, $"{themeCase}: {subject.Name}: the sweep found no text drawn in full.");
            TestContext.WriteLine($"{themeCase}: {subject.Name}: {read.Texts.Count} texts measured, {read.HiddenTexts} partly hidden and left out.");
            texts.AddRange(read.Texts);
        }

        string path = Write(Pictures.Directory(), themeCase.Name, texts);
        string[] lines = File.ReadAllLines(path);
        Assert.AreEqual(string.Join('\t', Columns), lines[0], "The first line names the columns.");
        Assert.HasCount(texts.Count + 1, lines, $"{themeCase}: one line per text.");
        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Measured values saved: {path}; {texts.Count(text => text.Margin < 0)} texts under {Thresholds.Text}:1 by their strongest pixel, {texts.Count(text => text.Strongest < Thresholds.R7Text)} under R7's line, {Thresholds.R7Text:F2}:1."));
        foreach (string line in lines.Skip(1).Take(5))
        {
            TestContext.WriteLine("  " + line);
        }

        List<Finding> findings = [.. Rules.R7(texts).Where(finding => !KnownFailures.Lists(known, finding))];
        Assert.IsEmpty(findings, $"R7, drawn text under {Thresholds.R7Text.ToString("F2", CultureInfo.InvariantCulture)}:1 by its strongest pixel:" + Environment.NewLine + string.Join(Environment.NewLine, findings));
    }

    // The rule's teeth: on a card, a 12 px Regular text in valid tokens
    // (primary text on the card, which R1 passes) at Opacity 0.35. R1 passes
    // and the token ratio is the steady text's; only the pixels are faint,
    // and R7 must report that text and no other.
    [TestMethod]
    public void R7_FindsFaintText()
    {
        Assert.IsEmpty(
            Rules.R1("Light", TokenFile.Colors("Light"), [new TokenPair("the R7 teeth text", "PrimaryTextBrush", "CardBackgroundBrush")]),
            "R1 passes the teeth text's tokens.");

        SweepFrame read = Sweep.Read(TeethGallery.FaintText, ThemeCase.Light, TestContext);
        DrawnText steady = read.Texts.Single(text => text.Element.EndsWith("TextBlock#Steady", StringComparison.Ordinal));
        DrawnText faint = read.Texts.Single(text => text.Element.EndsWith("TextBlock#Faint", StringComparison.Ordinal));
        foreach (DrawnText text in read.Texts)
        {
            TestContext.WriteLine(string.Join(" | ", Row(text)));
        }

        Assert.AreEqual("PrimaryTextBrush", faint.InkToken, "The faint text's ink is a token.");
        Assert.AreEqual("CardBackgroundBrush", faint.SurfaceToken, "The faint text's surface is a token.");
        Assert.IsNotNull(faint.TokenRatio, "The faint text has a token ratio.");
        Assert.AreEqual(steady.TokenRatio, faint.TokenRatio, "Both texts have one token pair.");
        Assert.IsGreaterThanOrEqualTo(Thresholds.Text, faint.TokenRatio ?? 0, "By its tokens the faint text passes.");
        Assert.IsLessThan(steady.Strongest, faint.Strongest, "The faint text's pixels are fainter than the steady text's.");

        IReadOnlyList<Finding> findings = Rules.R7(read.Texts);
        foreach (Finding finding in findings)
        {
            TestContext.WriteLine(finding.Line);
        }

        Assert.HasCount(1, findings, "Only the faint text:" + Environment.NewLine + string.Join(Environment.NewLine, findings));
        Assert.AreEqual("Teeth/FaintText: " + faint.Element + " \"Faint text at Opacity 0.35\"", findings[0].Subject);
        StringAssert.StartsWith(findings[0].Line, "Light: Teeth/FaintText: ");
        StringAssert.Contains(findings[0].Line, "by its strongest pixel");
    }

    // R7's margin at its edge (Thresholds.R7Margin), on bitmaps made in code:
    // a text's rectangle on white holds paler pixels and one in the colour
    // given, its strongest. #6D7A85 is 4.39998:1, just under 4.40 though it
    // shows as 4.40 to two decimals, so a rule that rounded before judging
    // would pass it: R7 must fail it. #7A777F (4.40002:1) and #727881
    // (4.45003:1) must pass. Judged at 4.5:1 with no margin, all three fail,
    // so the margin and nothing else passes them; and R1, which has no
    // margin, fails each as a token pair.
    [TestMethod]
    [DataRow(0x6D, 0x7A, 0x85, false)]
    [DataRow(0x7A, 0x77, 0x7F, true)]
    [DataRow(0x72, 0x78, 0x81, true)]
    public void R7_PassesFromItsMarginAndNotBelow(int red, int green, int blue, bool passes)
    {
        Color white = Color.FromRgb(0xFF, 0xFF, 0xFF);
        Color ink = Color.FromRgb((byte)red, (byte)green, (byte)blue);
        var bounds = new PixelRect(2, 2, 12, 8);
        FramePixels frame = new PrimitiveTests.CodeBitmap(16, 12, white)
            .Fill(new PixelRect(3, 4, 9, 4), Color.FromRgb(0xA0, 0xA0, 0xA0))
            .Set(5, 5, Color.FromRgb(0x90, 0x90, 0x90))
            .Set(8, 6, ink)
            .Frame();
        double strongest = frame.StrongestContrast(bounds, white);
        Assert.AreEqual(Contrast.ContrastRatio(ink, white), strongest, "The chosen colour is the text's strongest pixel.");
        Assert.AreEqual(passes, strongest >= Thresholds.R7Text, $"The colour sits on its side of {Thresholds.R7Text}:1 ({strongest:F5}:1).");
        Assert.IsLessThan(Thresholds.Text, strongest, "Every colour here is under 4.5:1.");

        var text = new DrawnText(
            "Light", "Code/MarginEdge", "TextBlock#Edge", "Edge", ink, "-", white, "-", null, strongest, 1, bounds);
        IReadOnlyList<Finding> withMargin = Rules.R7([text]);
        IReadOnlyList<Finding> withoutMargin = Rules.R7([text], Thresholds.Text);
        foreach (Finding finding in withMargin.Concat(withoutMargin))
        {
            TestContext.WriteLine(finding.Line);
        }

        Assert.HasCount(passes ? 0 : 1, withMargin, $"R7 at {Thresholds.R7Text}:1, {strongest:F5}:1 by the strongest pixel.");
        Assert.HasCount(1, withoutMargin, $"At {Thresholds.Text}:1 with no margin, {strongest:F5}:1 fails.");
        Assert.HasCount(
            1,
            Rules.R1("Light", new Dictionary<string, Color> { ["EdgeInk"] = ink, ["EdgeSurface"] = white }, [new TokenPair("the margin's edge", "EdgeInk", "EdgeSurface")]),
            "R1 has no margin: the same colours as a token pair fail at 4.5:1.");
    }

    // R7's line itself, judged with no bitmap: the maintainer's rule passes a
    // text whose strongest pixel is at least 4.40:1, so a text at exactly
    // Thresholds.R7Text passes, and one a single step of the double below it
    // fails. The colours above stand 0.00002 either side of the line, so they
    // cannot tell "at least" from "above"; this test can.
    [TestMethod]
    public void R7_PassesATextAtItsLineExactly()
    {
        Color white = Color.FromRgb(0xFF, 0xFF, 0xFF);
        Color ink = Color.FromRgb(0x7A, 0x77, 0x7F);
        DrawnText At(double strongest) =>
            new("Light", "Code/MarginEdge", "TextBlock#Edge", "Edge", ink, "-", white, "-", null, strongest, 1, new PixelRect(2, 2, 12, 8));

        IReadOnlyList<Finding> atTheLine = Rules.R7([At(Thresholds.R7Text)]);
        Assert.IsEmpty(atTheLine, $"A text at R7's line, {Thresholds.R7Text}:1, passes:" + Environment.NewLine + string.Join(Environment.NewLine, atTheLine));

        double below = Math.BitDecrement(Thresholds.R7Text);
        Assert.IsLessThan(Thresholds.R7Text, below, "The next double down lies under the line.");
        IReadOnlyList<Finding> underTheLine = Rules.R7([At(below)]);
        Assert.HasCount(1, underTheLine, $"A text a step under R7's line fails ({below:R}:1).");
        StringAssert.Contains(underTheLine[0].Line, "under 4.40:1");
    }

    // What R7 reports today in the six theme cases, listed failures included
    // (KnownFailuresTests.KnownFailuresAreCurrent): on every subject the
    // sweep shows, or on the subjects given, with no measurement file written
    // (the sweep's pictures are saved again).
    internal static IReadOnlyList<Finding> CurrentFindings(TestContext context, IReadOnlyList<SweepSubject>? subjects = null) =>
        Rules.R7(ThemeCase.All
            .SelectMany(themeCase => (subjects ?? Sweep.Subjects).SelectMany(subject => Sweep.Read(subject, themeCase, context).Texts))
            .ToList());

    // Writes every text's measurements, the thinnest margin first (then by
    // subject and element, so the order is the same wherever the margins
    // are), to legibility-r7-<case>.txt in the folder; returns its path.
    private static string Write(string folder, string themeCase, IEnumerable<DrawnText> texts) =>
        Measurements.Write(
            folder,
            "R7",
            themeCase,
            Columns,
            texts.OrderBy(text => text.Margin).ThenBy(text => text.Subject, StringComparer.Ordinal).ThenBy(text => text.Element, StringComparer.Ordinal)
                .Select(Row));

    private static IReadOnlyList<string> Row(DrawnText text) =>
    [
        text.ThemeCase,
        text.Subject,
        text.Element,
        text.Text,
        text.Ink is { } ink ? Rules.Hex(ink) : "-",
        text.InkToken,
        Rules.Hex(text.Surface),
        text.SurfaceToken,
        text.TokenRatio is { } ratio ? Measurements.Number(ratio) : "-",
        Measurements.Number(text.Strongest),
        text.FullInk.ToString(CultureInfo.InvariantCulture),
        Measurements.Number(text.Margin),
        string.Create(CultureInfo.InvariantCulture, $"{text.Bounds.X},{text.Bounds.Y},{text.Bounds.Width},{text.Bounds.Height}"),
    ];
}
