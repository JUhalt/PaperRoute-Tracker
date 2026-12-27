using Avalonia.Platform;

namespace PaperRoute.Desktop.Styles;

// Whether a contrast theme is on, and its colours, in a form a headless test
// can drive (d1 5.2). Today's app asks SystemInformation.HighContrast
// (UiTheme.vb:43-45) and has a test seam beside it (HighContrastOverride);
// here the app and the tests share one object:
//
//   - FromPlatform, which in the app only AppTheme calls (AppThemeTests
//     checks it),
//     reads Avalonia's PlatformColorValues.ContrastPreference
//     (r2 4.1) and Windows' system colours, or off Windows the system's
//     Light or Dark from the same report, and reads both again when Avalonia
//     raises ColorValuesChanged or the app calls Refresh (the window's
//     activation, for a switch between two contrast themes that Avalonia
//     might not report: not checked on a real Windows contrast theme). On a
//     Mac it also asks macOS itself for Increase contrast, which Avalonia
//     does not report there (MacIncreaseContrast), so a change of it is seen
//     at the window's next activation;
//   - a test makes one with its own values and calls Set.
//
// Changed fires only when something the theme depends on has changed.
public sealed class ContrastPreference
{
    private readonly Func<(bool IsHigh, SystemContrastColors Colors)>? _read;
    private readonly bool _setByLightOrDark;

    public ContrastPreference(bool isHigh, SystemContrastColors colors)
    {
        IsHigh = isHigh;
        Colors = colors;
    }

    private ContrastPreference(Func<(bool IsHigh, SystemContrastColors Colors)> read, bool setByLightOrDark)
    {
        _read = read;
        _setByLightOrDark = setByLightOrDark;
        (IsHigh, Colors) = read();
    }

    public event EventHandler? Changed;

    public bool IsHigh { get; private set; }

    public SystemContrastColors Colors { get; private set; }

    // The set to show under the appearance a person chose. A Windows contrast
    // theme is a set of colours, and wins over their Light or Dark. A Mac's
    // Increase contrast only asks for more contrast, in Light as in Dark, so
    // there a chosen Light or Dark picks the set, and System takes the Mac's.
    public SystemContrastColors ColorsFor(Appearance appearance) =>
        _setByLightOrDark && appearance != Appearance.System
            ? SystemContrastColors.ReadFor(isWindows: false, isDark: appearance == Appearance.Dark)
            : Colors;

    // The running platform's preference. The contrast colours are read only
    // while a contrast theme is on; otherwise they keep the fallback set,
    // which nothing shows.
    public static ContrastPreference FromPlatform(IPlatformSettings? settings) =>
        FromPlatform(settings, OperatingSystem.IsWindows(), OperatingSystem.IsMacOS() ? MacIncreaseContrast.Read : null);

    // The same for a named system, so that a test can take the path of a
    // system other than the one it runs on. The contrast preference and the
    // system's Light or Dark come from one report, and SystemContrastColors.
    // ReadFor gives the set: Windows' own colours on Windows, elsewhere a
    // fixed set by Light or Dark (a Mac's Increase contrast; Linux reports
    // no contrast). increaseContrast is a Mac's own answer, given only there:
    // a contrast theme is on if it or the report says so.
    public static ContrastPreference FromPlatform(IPlatformSettings? settings, bool isWindows, Func<bool?>? increaseContrast = null)
    {
        var preference = new ContrastPreference(() =>
        {
            PlatformColorValues? values = settings?.GetColorValues();
            bool high = values?.ContrastPreference == ColorContrastPreference.High || increaseContrast?.Invoke() == true;
            bool dark = values?.ThemeVariant == PlatformThemeVariant.Dark;
            return (high, high ? SystemContrastColors.ReadFor(isWindows, dark) : SystemContrastColors.Fallback);
        }, setByLightOrDark: !isWindows);
        if (settings is not null)
        {
            settings.ColorValuesChanged += (_, _) => preference.Refresh();
        }

        return preference;
    }

    // Reads the platform again (a preference from FromPlatform only).
    public void Refresh()
    {
        if (_read is not null)
        {
            (bool high, SystemContrastColors colors) = _read();
            Set(high, colors);
        }
    }

    // Takes new values; raises Changed if they differ from the old ones.
    public void Set(bool isHigh, SystemContrastColors colors)
    {
        if (isHigh == IsHigh && colors == Colors)
        {
            return;
        }

        IsHigh = isHigh;
        Colors = colors;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
