using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Startup.OwnLibrary;
using PaperRoute.Desktop.Styles;
using PaperRoute.Desktop.Tests.Startup.OwnLibrary;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup.OwnLibrary;

namespace PaperRoute.Desktop.Tests.Styles;

// A dark start is dark from its first frame (#553): no visible control of the
// main window holds a brush of the Light variant, or one still easing towards
// its Dark colour, when the window is first drawn. The start is the app's own
// (WindowStartup over DesktopWindowStartup, which reads the library, takes
// its stored appearance and makes the window); the host's step that shows the
// window is the test's, and reads it there, before any frame, and once more
// when the first frame is drawn.
public sealed partial class WholeWindowThemeTests
{
    // When the person's settings, or the system, say Dark.
    public enum DarkFrom
    {
        // Settings hold Dark, on a Light system.
        Settings,

        // Settings hold System, and the system reports Dark before the start.
        SystemAtStart,

        // Settings hold System, and the system reports Dark only once the
        // window is built and open, before its first frame, as a Linux
        // desktop can.
        SystemOnceBuilt,
    }

    [TestMethod]
    [DataRow(DarkFrom.Settings)]
    [DataRow(DarkFrom.SystemAtStart)]
    [DataRow(DarkFrom.SystemOnceBuilt)]
    public void TheFirstFrameOfADarkStartHoldsNothingLight(DarkFrom from)
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.Empty();
        using DiskLibrarySession example = ExampleWith(from == DarkFrom.Settings ? "Dark" : "System");
        AssertDarkFirstFrame(from, (theme, show) =>
        {
            var steps = new DesktopWindowStartup(new ShowingHost(show), folder.Hold, _ => example, folder.Step(),
                failure => throw new AssertFailedException(failure.Heading), () => false) { Theme = theme };
            Task<bool> run = WindowStartup.RunAsync(steps, isExample: true);
            Assert.IsTrue(BoardWindow.WaitFor(() => run.IsCompleted, TimeSpan.FromSeconds(30)), "Start-up did not end.");
            run.GetAwaiter().GetResult();
        });
    }

    // The same while the library still loads: the window says "Loading…" and
    // its buttons are off, as in the frame #553 was seen in (App's window
    // over a session it has not read yet).
    [TestMethod]
    [DataRow(DarkFrom.SystemAtStart)]
    [DataRow(DarkFrom.SystemOnceBuilt)]
    public void TheFirstFrameOfADarkStartHoldsNothingLightWhileTheLibraryLoads(DarkFrom from)
    {
        using DiskLibrarySession example = ExampleWith("System");
        AssertDarkFirstFrame(from, (_, show) =>
        {
            var window = new MainWindow { DataContext = App.CreateShell(example, PageCatalog.Standard) };
            show(window);
        });
    }

    private DiskLibrarySession ExampleWith(string appearance)
    {
        LargeLibraryFixture.WriteExample(_root);
        File.WriteAllText(Path.Combine(_root, "settings.json"), $"{{\"Appearance\":\"{appearance}\"}}");
        return new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
    }

    // Starts under a system that reports Light or Dark as the case says, and
    // judges the window the start hands over to be shown.
    private void AssertDarkFirstFrame(DarkFrom from, Action<AppTheme, Action<Window>> start)
    {
        (List<string> light, int shown) = Headless.Run(() =>
        {
            Application app = Application.Current!;
            IPlatformSettings headless = app.PlatformSettings ?? throw new AssertFailedException("The headless platform offers no platform settings.");
            (IPlatformSettings changing, ChangingSystem system) = ChangingSystem.Over(headless);
            ChangingSystem.Bind(changing);
            AppTheme theme = AppTheme.Of(app);
            var found = new List<string>();
            int judged = 0;
            Window? opened = null;
            try
            {
                theme.Follow(new ContrastPreference(false, SystemContrastColors.Fallback));
                theme.Appearance = Appearance.System;
                TokenBrushes brushes = TokenBrushes.Of(app);
                system.Change(from == DarkFrom.SystemAtStart ? PlatformThemeVariant.Dark : PlatformThemeVariant.Light);

                void Judge(string moment)
                {
                    Assert.AreEqual(ThemeVariant.Dark, opened!.ActualThemeVariant, $"The window's variant {moment}.");
                    (string, Func<IEnumerable<Visual>>)[] visible = [(moment, () => opened.GetSelfAndVisualDescendants().Where(visual => visual.IsEffectivelyVisible))];
                    (List<string> stale, Dictionary<string, int> held, int easing) = brushes.Judge(visible, ThemeVariant.Dark);
                    found.AddRange(stale);
                    if (easing > 0)
                    {
                        found.Add($"{moment}: {easing} brushes are easing towards their Dark colour");
                    }

                    judged = held[moment];
                }

                start(theme, window =>
                {
                    opened = window;
                    window.Show();
                    if (from == DarkFrom.SystemOnceBuilt)
                    {
                        Assert.AreEqual(ThemeVariant.Light, window.ActualThemeVariant, "The window is built in Light.");
                        system.Change(PlatformThemeVariant.Dark);
                    }

                    Judge("before the first frame");
                    using (window.CaptureRenderedFrame())
                    {
                        Judge("in the first frame");
                    }
                });
                Assert.IsNotNull(opened, "The start showed no window.");
                return (found, judged);
            }
            finally
            {
                opened?.Close();

                // As the test found it: no Dark is left to the tests after.
                ChangingSystem.Bind(headless);
                system.Change(PlatformThemeVariant.Light);
                theme.Appearance = Appearance.System;
            }
        });

        Assert.IsEmpty(light, string.Join(Environment.NewLine, light));
        Assert.IsGreaterThan(20, shown, "The window's parts were read.");
        TestContext.WriteLine($"{from}: {shown} brush values of Dark in the first frame, and none of Light.");
    }

    // The app's lifetime as a stand-in: the main window is handed to the test.
    private sealed class ShowingHost(Action<Window> show) : IWindowStartupHost
    {
        public void ShowMainWindow(Window window) => show(window);

        public void Shutdown(int exitCode)
        {
        }
    }
}
