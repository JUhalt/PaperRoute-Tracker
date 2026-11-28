namespace PaperRoute.Desktop.Tests.Legibility;

// The lines the legibility rules judge by, in one place, each with the line
// of today's WinForms suite it comes from (plan :164 cites the first four).
// No rule compares against its own number.
// Limits of headless: HeadlessLimits.md
internal static class Thresholds
{
    // Text on its surface, muted and disabled text included (R1, R2, R7):
    // WorkflowThemeKeyboardSmokeTests.vb:43, the drawn pairs at 4.5:1.
    public const double Text = 4.5;

    // R7's margin, and the only margin of any rule: R7 passes a drawn text
    // whose strongest pixel is at least Text less this, 4.40:1. The
    // maintainer set it on 2026-11-28 (the harness design, question 2),
    // because Windows, Ubuntu and macOS draw small text with different grey
    // edges: on three CI runners two thin 12 px texts whose token pairs are
    // 4.66 and 4.64:1 reached only 4.46 and 4.47:1 on Windows. Token pairs
    // (R1, R2) are judged at Text exactly.
    public const double R7Margin = 0.10;

    // The line R7 judges a drawn text's strongest pixel by: Text less R7Margin.
    public const double R7Text = Text - R7Margin;

    // A disabled control's text on its surface (R8):
    // DarkThemeLegibilityTests.vb:1197 and :1282, "a disabled caption needs 3:1".
    public const double DisabledText = 3.0;

    // A control's edge against the window under a contrast theme (R9):
    // DeadlineListTests.vb:1022, EdgeContrast at 3:1.
    public const double Edge = 3.0;

    // "Light" in Dark: a relative luminance above this (R5):
    // DarkThemeLegibilityTests.vb:1018-1020, IsLight.
    public const double LightPart = 0.6;

    // R3, route kinds told apart without colour (WorkflowThemeKeyboardSmokeTests.vb):
    // a pixel is in a swatch's pattern within 2:1 of its commonest colour (:1010-1011);
    public const double R3InPattern = 2.0;

    // two swatches share a pattern when under 10 % (:1013)
    public const double R3SamePatternUnder = 0.10;

    // or over 90 % of positions differ (:1013);
    public const double R3SamePatternOver = 0.90;

    // and a pair sharing a pattern fails when its colours are under 3:1 (:132).
    public const double R3Colours = 3.0;
}
