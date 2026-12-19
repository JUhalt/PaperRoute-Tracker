using System.Reflection;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Settings;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shell;

// The application menu on a Mac and the other ways to About (W1 of the third
// wave's join): the menu's own items by header, what each one does in the real
// window over the example, that nothing in it names the toolkit, that Quit
// stays the toolkit's (Command-Q, an ordinary close through the window's close
// step), and that Windows and Linux get no menu. A request that names About or
// Diagnostics opens that section; the rail's logo and name, double-clicked,
// open About as today's did. No Mac and no menu bar here: the menu is the
// application's NativeMenu, as Avalonia.Native exports it on a Mac.
[TestClass]
public sealed class AppMenuTests : StorageCheckedTests
{
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(10);

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialAppMenu-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        LargeLibraryFixture.WriteExample(_root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Left for the system's temporary-file clean-up.
        }
        catch (UnauthorizedAccessException)
        {
            // Left for the system's temporary-file clean-up.
        }
    }

    // A Mac's menu: About, a separator, Settings, in that order, and no
    // header names the toolkit. macOS's own items (Hide, Quit) are added by
    // the toolkit when it shows the menu, not here.
    [TestMethod]
    public void TheMacMenuHasAboutThenSettings()
    {
        NativeMenu? menu = AppMenu.For(onMac: true, () => null);

        Assert.IsNotNull(menu, "A Mac gets no menu of the app's own, so the toolkit's \"About Avalonia\" shows.");
        CollectionAssert.AreEqual(new[] { "About PaperRoute Tracker", "-", "Settings..." }, Headers(menu));
        Assert.IsFalse(Headers(menu).Any(header => header.Contains("Avalonia", StringComparison.OrdinalIgnoreCase)), "A header names the toolkit.");
        Assert.IsFalse(Headers(menu).Any(header => header.StartsWith("Quit", StringComparison.Ordinal)), "The app's menu holds a Quit of its own; Quit is the toolkit's, Command-Q's.");
    }

    // Windows and Linux: no menu, so no menu bar appears. The running app (the
    // tests' own, App.Initialize) gives one only on a Mac.
    [TestMethod]
    public void WindowsAndLinuxGetNoMenu()
    {
        Assert.IsNull(AppMenu.For(onMac: false, () => null), "A start off a Mac built a menu.");
        string[] running = Headless.Run(() => NativeMenu.GetMenu(Application.Current!) is { } menu ? Headers(menu) : []);
        if (OperatingSystem.IsMacOS())
        {
            CollectionAssert.AreEqual(new[] { "About PaperRoute Tracker", "-", "Settings..." }, running, "The running app on a Mac has another menu.");
        }
        else
        {
            Assert.IsEmpty(running, "The running app off a Mac has an application menu.");
        }
    }

    // Quit stays what Command-Q is today: the toolkit's own item, which asks the
    // lifetime to shut down, a close the window takes as ordinary on a Mac, so
    // its close step asks once. Program.Configure never turns the toolkit's
    // items off (MacOSPlatformOptions), and no app file names the option.
    [TestMethod]
    public void QuitStaysTheToolkitsAndClosesAsAnOrdinaryClose()
    {
        foreach (bool programmatic in new[] { true, false })
        {
            Assert.AreEqual(CloseKind.Ordinary, MainWindow.KindOf(WindowCloseReason.ApplicationShutdown, programmatic, onWindows: false),
                "Quit on a Mac (TryShutdown, or macOS's own quit) is not an ordinary close.");
        }

        Type? program = typeof(App).Assembly.GetType("PaperRoute.Desktop.Program");
        MethodInfo? configure = program?.GetMethod("Configure", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, [typeof(AppBuilder), typeof(string)]);
        Assert.IsNotNull(configure, "Program has no Configure(AppBuilder, string).");
        var builder = (AppBuilder)configure.Invoke(null, [AppBuilder.Configure<App>(), null])!;
        Assert.IsEmpty(MacOptionsOf(builder), "Program.Configure passes MacOSPlatformOptions, which could leave Quit out.");
    }

    // About opens Settings on General with the About section open and in
    // view; Settings opens Settings on General with both sections closed. Each
    // through the menu's own item, in the real window over the example.
    [TestMethod]
    public void EachMenuItemOpensItsPlace()
    {
        using DiskLibrarySession session = OpenSession();
        string[] seen = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
            NativeMenu menu = AppMenu.For(onMac: true, () => board.Shell)!;

            Choose(menu, ShellViewModel.SettingsMenuText);
            found.Add("Settings: " + Describe(board));
            Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult());
            Dispatcher.UIThread.RunJobs();

            Choose(menu, ShellViewModel.AboutMenuText);
            found.Add("About: " + Describe(board));
            return found.ToArray();
        });

        CollectionAssert.AreEqual(
            new[] { "Settings: General, About closed, Diagnostics closed", "About: General, About open in view, Diagnostics closed" },
            seen,
            string.Join(Environment.NewLine, seen));
    }

    // A request that names About or Diagnostics opens that section on General
    // (SettingsPageViewModel.Shown), from another page and from Settings itself.
    [TestMethod]
    public void ARequestNamingASectionOpensIt()
    {
        using DiskLibrarySession session = OpenSession();
        string[] seen = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
            Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Settings, Section: SettingsPageViewModel.DiagnosticsSection)).GetAwaiter().GetResult());
            Dispatcher.UIThread.RunJobs();
            found.Add(Describe(board));
            Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Settings, Section: SettingsPageViewModel.AttentionSection)).GetAwaiter().GetResult());
            Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Settings, Section: SettingsPageViewModel.AboutSection)).GetAwaiter().GetResult());
            Dispatcher.UIThread.RunJobs();
            found.Add(Describe(board));
            return found.ToArray();
        });

        CollectionAssert.AreEqual(
            new[] { "General, About closed, Diagnostics open in view", "General, About open in view, Diagnostics open" },
            seen,
            string.Join(Environment.NewLine, seen));
    }

    // The rail's logo and name, double-clicked, open About, as today's did; a
    // single click does nothing. The logo is read with today's name and its
    // tooltip (Form1.Shell.vb:161, 165); the name, as its text.
    [TestMethod]
    public void ADoubleClickOnTheRailsLogoOrNameOpensAbout()
    {
        using DiskLibrarySession session = OpenSession();
        string[] seen = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
            foreach (string name in new[] { "RailLogo", "RailBrand" })
            {
                Control part = board.Window.FindControl<Control>(name) ?? throw new AssertFailedException($"The rail has no {name}.");
                board.Click(part);
                Dispatcher.UIThread.RunJobs();
                found.Add(name + " once: " + board.Shell.Navigator.Current?.Page.Name);
                board.Click(part);
                BoardWindow.WaitFor(() => board.Shell.Navigator.Current?.Page == PageKey.Settings, s_limit);
                Dispatcher.UIThread.RunJobs();
                found.Add(name + " twice: " + Describe(board));
                AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(part);
                found.Add(name + " read as: " + peer.GetName() + " / " + peer.GetHelpText());
                Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult());
                Dispatcher.UIThread.RunJobs();
            }

            return found.ToArray();
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "RailLogo once: Board",
                "RailLogo twice: General, About open in view, Diagnostics closed",
                "RailLogo read as: PaperRoute logo. Double-click for About PaperRoute. / Double-click for About PaperRoute",
                "RailBrand once: Board",
                "RailBrand twice: General, About open in view, Diagnostics closed",
                "RailBrand read as: PaperRoute / ",
            },
            seen,
            string.Join(Environment.NewLine, seen));
    }

    private static string[] Headers(NativeMenu menu) =>
        [.. menu.Items.Select(item => item is NativeMenuItem { Header: { } header } ? header : "-")];

    // Chooses an item as the menu bar would: its command, once.
    private static void Choose(NativeMenu menu, string header)
    {
        NativeMenuItem item = menu.Items.OfType<NativeMenuItem>().Single(each => each.Header == header);
        Assert.IsTrue(item.IsEnabled && item.Command is not null && item.Command.CanExecute(null), header + " cannot be chosen.");
        item.Command.Execute(null);
        Dispatcher.UIThread.RunJobs();
    }

    // The Settings page shown: its tab, and each section open or closed, an
    // open one also whether it is inside the General tab's viewport.
    private static string Describe(BoardWindow board)
    {
        if (board.Shell.Navigator.CurrentPage is not SettingsPageViewModel page)
        {
            return "not Settings but " + board.Shell.Navigator.Current?.Page.Name;
        }

        SettingsPageView view = board.Window.GetVisualDescendants().OfType<SettingsPageView>().SingleOrDefault(each => each.IsEffectivelyVisible)
            ?? throw new AssertFailedException("The window shows no Settings page.");
        BoardWindow.WaitFor(() => false, TimeSpan.FromMilliseconds(200));
        Dispatcher.UIThread.RunJobs();
        ScrollViewer general = view.GetVisualDescendants().OfType<ScrollViewer>().Single(each => each.Name == "GeneralScroller");
        return page.Tabs[page.SelectedTabIndex].Section + ", " +
            Section(general, view, "About", "AboutBody", page.About.IsOpen) + ", " +
            Section(general, view, "Diagnostics", "DiagnosticsBody", page.Diagnostics.IsOpen);
    }

    private static string Section(ScrollViewer scroller, Control view, string name, string body, bool open)
    {
        if (!open)
        {
            return name + " closed";
        }

        Control part = view.GetVisualDescendants().OfType<Control>().Single(each => each.Name == body);
        Rect? bounds = part.TransformToVisual(scroller) is { } toScroller ? new Rect(part.Bounds.Size).TransformToAABB(toScroller) : null;
        bool inView = part.IsEffectivelyVisible && bounds is { } shown && shown.Top >= -0.5 && shown.Top < scroller.Viewport.Height;
        return name + " open" + (inView ? " in view" : string.Empty);
    }

    // The MacOSPlatformOptions a builder will bind, read as
    // X11WindowClassTests reads the X11 options: never invoked.
    private static MacOSPlatformOptions[] MacOptionsOf(AppBuilder builder)
    {
        FieldInfo? field = typeof(AppBuilder).GetField("_optionsInitializers", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(field, "AppBuilder has no _optionsInitializers field in this Avalonia: read how With<T>(T) keeps its options and change this reader.");
        if (field.GetValue(builder) is not Delegate initializers)
        {
            return [];
        }

        return [.. initializers.GetInvocationList()
            .Select(each => each.Target)
            .Where(target => target is not null)
            .SelectMany(target => target!.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(f => f.FieldType == typeof(MacOSPlatformOptions))
                .Select(f => (MacOSPlatformOptions)f.GetValue(target)!))];
    }

    private DiskLibrarySession OpenSession()
    {
        var session = new DiskLibrarySession(
            Path.Combine(_root, "data"),
            Path.Combine(_root, "library"),
            _root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }
}
