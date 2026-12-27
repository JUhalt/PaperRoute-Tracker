using System.Reflection;
using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using PaperRoute.Desktop.Styles;

namespace PaperRoute.Desktop.Tests.Styles;

// A contrast appearance off Windows (macOS design, build 24, MC7). Avalonia
// can report a Mac's "Increase contrast" as a high contrast preference
// together with the system's Light or Dark (Avalonia.Native's
// NativePlatformSettings). On a real Mac (macOS 26.7.3) it reported Light or
// Dark rightly and no contrast, so the app asks macOS itself as well;
// Windows reports its contrast themes with their own six colours; Linux
// reports no contrast. Off Windows the set is Hcblack in Dark and the
// fallback in Light, as that design's question 3 was answered on 2026-12-04:
// the contrast themes in both, confirmed once the maintainer has seen two
// pictures from a real Mac.
//
// Every test drives a platform of its own (FakePlatformSettings) and names
// the system it plays: no test reads this machine's contrast setting except
// through SystemContrastColors.Read, the reader Windows keeps.
[TestClass]
public sealed class IncreaseContrastTests
{
    // Increase contrast in Dark gives the dark contrast set, Hcblack, off
    // Windows. Before this change a Mac got the white fallback even in Dark.
    [TestMethod]
    public void IncreaseContrastInDarkGivesTheDarkSetOffWindows()
    {
        Assert.AreEqual(SystemContrastColors.Hcblack, SystemContrastColors.ReadFor(isWindows: false, isDark: true), "Off Windows, a dark system's contrast set is Hcblack.");

        var mac = new FakePlatformSettings(PlatformThemeVariant.Dark, ColorContrastPreference.High);
        ContrastPreference preference = ContrastPreference.FromPlatform(mac.Settings, isWindows: false);
        Assert.IsTrue(preference.IsHigh, "Increase contrast is a contrast theme on.");
        Assert.AreEqual(SystemContrastColors.Hcblack, preference.Colors, "Increase contrast in Dark gave a set other than Hcblack (the white fallback was the old answer).");
        Assert.AreEqual(ContrastTheme.HighContrastDark, ContrastTheme.VariantFor(preference.Colors), "Hcblack is shown as the dark contrast variant.");
    }

    // Increase contrast in Light keeps the black-on-white fallback set.
    [TestMethod]
    public void IncreaseContrastInLightKeepsTheFallbackSet()
    {
        Assert.AreEqual(SystemContrastColors.Fallback, SystemContrastColors.ReadFor(isWindows: false, isDark: false), "Off Windows, a light system's contrast set is the fallback.");

        var mac = new FakePlatformSettings(PlatformThemeVariant.Light, ColorContrastPreference.High);
        ContrastPreference preference = ContrastPreference.FromPlatform(mac.Settings, isWindows: false);
        Assert.IsTrue(preference.IsHigh, "Increase contrast is a contrast theme on.");
        Assert.AreEqual(SystemContrastColors.Fallback, preference.Colors, "Increase contrast in Light gave a set other than the fallback.");
        Assert.AreEqual(ContrastTheme.HighContrastLight, ContrastTheme.VariantFor(preference.Colors), "The fallback is shown as the light contrast variant.");
    }

    // Windows reads its own six system colours in Dark and in Light, as
    // before: its contrast theme decides the colours, not the variant. On a
    // Windows runner Read gives the machine's GetSysColor values, which a
    // fixed set would not match; elsewhere Read gives the fallback, which
    // Hcblack would not match.
    [TestMethod]
    public void WindowsStillReadsItsSystemColours()
    {
        SystemContrastColors system = SystemContrastColors.Read();
        Assert.AreEqual(system, SystemContrastColors.ReadFor(isWindows: true, isDark: true), "Windows in Dark must read its system colours.");
        Assert.AreEqual(system, SystemContrastColors.ReadFor(isWindows: true, isDark: false), "Windows in Light must read its system colours.");

        foreach (PlatformThemeVariant variant in new[] { PlatformThemeVariant.Dark, PlatformThemeVariant.Light })
        {
            ContrastPreference preference = ContrastPreference.FromPlatform(new FakePlatformSettings(variant, ColorContrastPreference.High).Settings, isWindows: true);
            Assert.IsTrue(preference.IsHigh, $"A Windows contrast theme in {variant} is on.");
            Assert.AreEqual(system, preference.Colors, $"A Windows contrast theme in {variant} must take the system colours.");
        }
    }

    // The app's own entry, the one-argument FromPlatform that AppTheme calls,
    // takes the path of the system it runs on: on Windows its own system
    // colours in Dark and in Light, elsewhere Hcblack in Dark and the
    // fallback in Light. The other tests name their system; this one does
    // not, so on the Linux and Mac runners it proves the app's own path off
    // Windows, and on Windows that Windows still reads its own colours.
    [TestMethod]
    public void TheAppsOwnReaderTakesThisSystemsPath()
    {
        bool onWindows = OperatingSystem.IsWindows();
        SystemContrastColors expectedDark = onWindows ? SystemContrastColors.Read() : SystemContrastColors.Hcblack;
        SystemContrastColors expectedLight = onWindows ? SystemContrastColors.Read() : SystemContrastColors.Fallback;

        ContrastPreference dark = ContrastPreference.FromPlatform(new FakePlatformSettings(PlatformThemeVariant.Dark, ColorContrastPreference.High).Settings);
        Assert.IsTrue(dark.IsHigh, "A contrast theme in Dark is on.");
        Assert.AreEqual(expectedDark, dark.Colors, onWindows
            ? "On Windows the app's reader must take Windows' own colours in Dark."
            : "Off Windows the app's reader must take Hcblack in Dark (the white fallback was the old answer).");

        ContrastPreference light = ContrastPreference.FromPlatform(new FakePlatformSettings(PlatformThemeVariant.Light, ColorContrastPreference.High).Settings);
        Assert.IsTrue(light.IsHigh, "A contrast theme in Light is on.");
        Assert.AreEqual(expectedLight, light.Colors, onWindows
            ? "On Windows the app's reader must take Windows' own colours in Light."
            : "Off Windows the app's reader must take the fallback in Light.");
    }

    // With Increase contrast on, a switch of the system between Dark and
    // Light picks the other set through Avalonia's ColorValuesChanged, each
    // change raised once; the same report again raises nothing; Increase
    // contrast going off leaves the contrast theme. With no contrast reported
    // (Linux, or a Mac without Increase contrast) nothing changes in either
    // variant.
    [TestMethod]
    public void TheSetFollowsTheSystemBetweenDarkAndLight()
    {
        var mac = new FakePlatformSettings(PlatformThemeVariant.Dark, ColorContrastPreference.High);
        ContrastPreference preference = ContrastPreference.FromPlatform(mac.Settings, isWindows: false);
        int changes = 0;
        preference.Changed += (_, _) => changes++;
        Assert.AreEqual(SystemContrastColors.Hcblack, preference.Colors, "Dark at start.");

        mac.Change(PlatformThemeVariant.Light, ColorContrastPreference.High);
        Assert.IsTrue(preference.IsHigh, "Light with Increase contrast keeps a contrast theme on.");
        Assert.AreEqual(SystemContrastColors.Fallback, preference.Colors, "The switch to Light did not pick the fallback set.");
        Assert.AreEqual(1, changes, "The switch to Light is one change.");

        mac.Change(PlatformThemeVariant.Light, ColorContrastPreference.High);
        Assert.AreEqual(1, changes, "The same report again is no change.");

        mac.Change(PlatformThemeVariant.Dark, ColorContrastPreference.High);
        Assert.AreEqual(SystemContrastColors.Hcblack, preference.Colors, "The switch back to Dark did not pick Hcblack.");
        Assert.AreEqual(2, changes, "The switch back to Dark is one change.");

        mac.Change(PlatformThemeVariant.Dark, ColorContrastPreference.NoPreference);
        Assert.IsFalse(preference.IsHigh, "Increase contrast off leaves the contrast theme.");
        Assert.AreEqual(SystemContrastColors.Fallback, preference.Colors, "With no contrast the colours rest at the fallback, which nothing shows.");
        Assert.AreEqual(3, changes, "Increase contrast going off is one change.");

        foreach (PlatformThemeVariant variant in new[] { PlatformThemeVariant.Dark, PlatformThemeVariant.Light })
        {
            ContrastPreference linux = ContrastPreference.FromPlatform(new FakePlatformSettings(variant, ColorContrastPreference.NoPreference).Settings, isWindows: false);
            Assert.IsFalse(linux.IsHigh, $"No contrast reported in {variant} is no contrast theme.");
            Assert.AreEqual(SystemContrastColors.Fallback, linux.Colors, $"No contrast reported in {variant} keeps the fallback, as before.");
        }
    }

    // What the real Mac did (pull request 547): Avalonia reports Dark and no
    // contrast while Increase contrast is on, and raises nothing when it is
    // turned on or off. The Mac's own answer turns the contrast set on, in
    // the system's Light or Dark, and it is asked again when the app
    // refreshes (the window's activation) and at every report.
    [TestMethod]
    public void AMacsOwnAnswerCountsWhenAvaloniaReportsNoContrast()
    {
        bool? increaseContrast = true;
        var mac = new FakePlatformSettings(PlatformThemeVariant.Dark, ColorContrastPreference.NoPreference);
        ContrastPreference preference = ContrastPreference.FromPlatform(mac.Settings, isWindows: false, () => increaseContrast);
        int changes = 0;
        preference.Changed += (_, _) => changes++;
        Assert.IsTrue(preference.IsHigh, "Increase contrast is on, though Avalonia reports none.");
        Assert.AreEqual(SystemContrastColors.Hcblack, preference.Colors, "Increase contrast in Dark did not give Hcblack.");

        mac.Change(PlatformThemeVariant.Light, ColorContrastPreference.NoPreference);
        Assert.IsTrue(preference.IsHigh, "The switch to Light turned the contrast set off.");
        Assert.AreEqual(SystemContrastColors.Fallback, preference.Colors, "The switch to Light did not pick the fallback set.");
        Assert.AreEqual(1, changes, "The switch to Light is one change.");

        increaseContrast = false;
        preference.Refresh();
        Assert.IsFalse(preference.IsHigh, "Increase contrast went off, and the window's activation did not see it.");
        Assert.AreEqual(2, changes, "Increase contrast going off is one change.");

        increaseContrast = true;
        preference.Refresh();
        Assert.IsTrue(preference.IsHigh, "Increase contrast came on, and the window's activation did not see it.");
        Assert.AreEqual(3, changes, "Increase contrast coming on is one change.");

        // A Mac that could not be asked leaves Avalonia's report to decide.
        increaseContrast = null;
        preference.Refresh();
        Assert.IsFalse(preference.IsHigh, "No answer from macOS is not a contrast theme.");
        mac.Change(PlatformThemeVariant.Dark, ColorContrastPreference.High);
        Assert.IsTrue(preference.IsHigh, "Avalonia's own report still counts.");
    }

    // The reader itself: on a Mac macOS must answer (on or off, whatever this
    // Mac has set); elsewhere nothing is asked and there is no answer.
    [TestMethod]
    public void MacOSAnswersOnAMacAndNothingIsAskedElsewhere()
    {
        bool? answer = MacIncreaseContrast.Read();
        Assert.AreEqual(OperatingSystem.IsMacOS(), answer.HasValue, $"Increase contrast read as {answer?.ToString() ?? "no answer"}.");
    }

    // The person's own Light or Dark and the system's differ. On a Mac the
    // system says that contrast is wanted, and the person's choice in
    // PaperRoute says which set: Light chosen under a dark system shows the
    // white set, Dark chosen under a light system shows Hcblack, a choice
    // changed while it is on shows at once, and System takes the Mac's own.
    // When Increase contrast goes off, the choice is shown as before.
    [TestMethod]
    public void OnAMacThePersonsOwnChoicePicksTheContrastSet()
    {
        List<string> failures = Headless.Run(() =>
        {
            var problems = new List<string>();
            Application app = Application.Current!;
            AppTheme theme = AppTheme.Of(app);

            void Expect(string step, ThemeVariant variant, SystemContrastColors? set)
            {
                Dispatcher.UIThread.RunJobs();
                if (app.ActualThemeVariant != variant)
                {
                    problems.Add($"{step}: the app shows {app.ActualThemeVariant}, not {variant}");
                }

                IReadOnlyDictionary<string, Color> tokens = set is { } colors ? ContrastTheme.Colors(colors) : new Dictionary<string, Color>();
                foreach (KeyValuePair<string, Color> token in tokens)
                {
                    if (!app.TryGetResource(token.Key, variant, out object? value) || (value as ISolidColorBrush)?.Color != token.Value)
                    {
                        problems.Add($"{step}: {token.Key} is {(value as ISolidColorBrush)?.Color}, not {token.Value}");
                    }
                }
            }

            bool increaseContrast = true;
            theme.Appearance = Appearance.Light;
            var mac = new FakePlatformSettings(PlatformThemeVariant.Dark, ColorContrastPreference.NoPreference);
            theme.Follow(ContrastPreference.FromPlatform(mac.Settings, isWindows: false, () => increaseContrast));
            Expect("Light chosen, the Mac Dark with Increase contrast", ContrastTheme.HighContrastLight, SystemContrastColors.Fallback);

            theme.Appearance = Appearance.Dark;
            Expect("Dark chosen while it is on", ContrastTheme.HighContrastDark, SystemContrastColors.Hcblack);

            mac.Change(PlatformThemeVariant.Light, ColorContrastPreference.NoPreference);
            Expect("Dark chosen, the Mac now Light", ContrastTheme.HighContrastDark, SystemContrastColors.Hcblack);

            theme.Appearance = Appearance.System;
            Expect("System chosen, the Mac Light", ContrastTheme.HighContrastLight, SystemContrastColors.Fallback);

            mac.Change(PlatformThemeVariant.Dark, ColorContrastPreference.NoPreference);
            Expect("System chosen, the Mac now Dark", ContrastTheme.HighContrastDark, SystemContrastColors.Hcblack);

            theme.Appearance = Appearance.Light;
            increaseContrast = false;
            theme.Refresh();
            Expect("Increase contrast off, Light chosen", ThemeVariant.Light, null);
            return problems;
        });

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    // Windows is as it was: its contrast theme's colours win over the
    // person's Light or Dark, whichever they chose.
    [TestMethod]
    public void AWindowsContrastThemeStillWinsOverThePersonsChoice()
    {
        ContrastPreference windows = ContrastPreference.FromPlatform(new FakePlatformSettings(PlatformThemeVariant.Dark, ColorContrastPreference.High).Settings, isWindows: true);
        foreach (Appearance chosen in Enum.GetValues<Appearance>())
        {
            Assert.AreEqual(SystemContrastColors.Read(), windows.ColorsFor(chosen), $"{chosen} chosen changed the colours of a Windows contrast theme.");
        }
    }
    // The owner check's tooth for the new reader: ReadFor reads Windows'
    // colours on Windows, so a call outside the two files allowed to read
    // them is named, as a call of Read is; the same words in a comment are
    // not, and ContrastPreference's own call is allowed.
    [TestMethod]
    public void TheOwnerCheckFindsASecondCallOfReadFor()
    {
        (string Path, string Text)[] files =
        [
            ("Shell/NoticeStrip.cs", "// SystemContrastColors.ReadFor(false, true) is ContrastPreference's job.\r\nvar colors = SystemContrastColors.ReadFor(OperatingSystem.IsWindows(), true);\r\n"),
            ("Styles/ContrastPreference.cs", "return (high, high ? SystemContrastColors.ReadFor(isWindows, dark) : SystemContrastColors.Fallback);\r\n"),
        ];

        (List<string> findings, List<string> allowed) = ThemeOwnership.Scan(files);

        CollectionAssert.AreEqual(
            new[] { "Shell/NoticeStrip.cs:2: reads Windows' contrast colours: var colors = SystemContrastColors.ReadFor(OperatingSystem.IsWindows(), true);" },
            findings,
            "Found:" + Environment.NewLine + string.Join(Environment.NewLine, findings));
        CollectionAssert.AreEqual(new[] { "Styles/ContrastPreference.cs: reads Windows' contrast colours" }, allowed);
    }

    // The same for a Mac's own answer.
    [TestMethod]
    public void TheOwnerCheckFindsASecondReaderOfAMacsAnswer()
    {
        (List<string> findings, _) = ThemeOwnership.Scan([("Shell/NoticeStrip.cs", "bool? on = MacIncreaseContrast.Read();\r\n")]);

        CollectionAssert.AreEqual(new[] { "Shell/NoticeStrip.cs:1: reads a Mac's Increase contrast: bool? on = MacIncreaseContrast.Read();" }, findings);
    }

    // A platform that reports what a test tells it, and raises Avalonia's
    // change event when told to, as a real platform does on a system change.
    // Avalonia marks IPlatformSettings as not to be implemented outside it,
    // and its reference assembly stops a class here from doing so (or from
    // overriding DefaultPlatformSettings' report), so the fake is a
    // DispatchProxy made at run time. It answers only the colour report and
    // its event; any other member throws, so a reader that asked for more
    // would fail here.
    private sealed class FakePlatformSettings
    {
        private readonly SettingsProxy _proxy;

        public FakePlatformSettings(PlatformThemeVariant variant, ColorContrastPreference contrast)
        {
            Settings = DispatchProxy.Create<IPlatformSettings, SettingsProxy>();
            _proxy = (SettingsProxy)(object)Settings;
            _proxy.Values = new PlatformColorValues { ThemeVariant = variant, ContrastPreference = contrast };
        }

        public IPlatformSettings Settings { get; }

        public void Change(PlatformThemeVariant variant, ColorContrastPreference contrast)
        {
            _proxy.Values = new PlatformColorValues { ThemeVariant = variant, ContrastPreference = contrast };
            _proxy.Changed?.Invoke(Settings, _proxy.Values);
        }
    }

    // Not sealed: DispatchProxy derives its run-time type from it.
    private class SettingsProxy : DispatchProxy
    {
        public PlatformColorValues Values { get; set; } = new();

        public EventHandler<PlatformColorValues>? Changed { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            nameof(IPlatformSettings.GetColorValues) => Values,
            "add_" + nameof(IPlatformSettings.ColorValuesChanged) => Add((EventHandler<PlatformColorValues>)args![0]!),
            "remove_" + nameof(IPlatformSettings.ColorValuesChanged) => Remove((EventHandler<PlatformColorValues>)args![0]!),
            _ => throw new NotSupportedException($"The fake platform settings answer only the colour report, not {targetMethod?.Name}."),
        };

        private object? Add(EventHandler<PlatformColorValues> handler)
        {
            Changed += handler;
            return null;
        }

        private object? Remove(EventHandler<PlatformColorValues> handler)
        {
            Changed -= handler;
            return null;
        }
    }
}
