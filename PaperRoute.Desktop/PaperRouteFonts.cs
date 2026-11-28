using Avalonia;

namespace PaperRoute.Desktop;

// The one font step (the harness design, part 2.6): the app (Program) and
// the tests (TestApp) both take their fonts from here, so the tests cannot
// drift from the app. Inter, the one embedded family, comes from the
// Avalonia.Fonts.Inter package; Fluent's window theme hands it to every text
// through ContentControlThemeFontFamily ("fonts:Inter#Inter, $Default").
//
// It does not set FontManagerOptions.DefaultFamilyName: no text is drawn
// outside a window, and changing it would change what $Default means, the
// fallback for characters Inter lacks, such as CJK titles. A later surface
// that shows text outside a window adds the option with its own test.
public static class PaperRouteFonts
{
    public static AppBuilder UsePaperRouteFonts(this AppBuilder builder) => builder.WithInterFont();
}
