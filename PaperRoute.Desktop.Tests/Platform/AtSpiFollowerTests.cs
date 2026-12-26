using System.Reflection;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace PaperRoute.Desktop.Tests.Platform;

// Orca follows the app on Linux by parts of Avalonia that are not public
// (AtSpiFollower). These hold on every system, so that an update of Avalonia
// that changes one of them fails here, and not as a screen reader's silence.
[TestClass]
public sealed class AtSpiFollowerTests
{
    private const string WhatToDo = "Look at AvaloniaUI/Avalonia issues 22697 (the application has no parent) and 23188 "
        + "(the first activation and moves of the keyboard are not sent). If this version has mended them, AtSpiFollower can go, "
        + "but for the live lines while Avalonia has no live regions on Linux; if not, bring AvaloniaAtSpi to the new names and listen with Orca.";

    // What the application's object says of itself besides its parent.
    private static readonly string[] s_rest = ["Name", "Description", "ChildCount", "AccessibleId"];

    [TestMethod]
    public void EveryPartOfAvaloniaItUsesIsThere()
    {
        AvaloniaAtSpi? found = AvaloniaAtSpi.Find(out IReadOnlyList<string> missing);

        Assert.IsEmpty(missing, $"Avalonia's AT-SPI has changed: {string.Join("; ", missing)}. {WhatToDo}");
        Assert.IsNotNull(found);
    }

    // Class handlers cost every control something and outlive the app, so no
    // other system has them.
    [TestMethod]
    public void OnlyLinuxHasIt()
    {
        object? registered = Headless.Run(() =>
            typeof(AtSpiFollower).GetField("s_registered", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null));

        Assert.AreEqual(OperatingSystem.IsLinux(), registered);
    }

    // The library's own object says it has no parent, which Orca takes for an
    // application it does not know. All it says besides stays as it is.
    [TestMethod]
    public void TheApplicationsParentIsTheDesktop()
    {
        Headless.Run(() =>
        {
            var bus = new FakeAccessibilityBus();
            string[] rest = [.. s_rest.Select(bus.ReadOfApplication)];
            Assert.AreEqual(" /org/a11y/atspi/null", bus.ReadOfApplication("Parent"), $"Avalonia names a parent itself. {WhatToDo}");

            FakeAccessibilityBus.Until(new AtSpiFollower(AvaloniaAtSpi.Find(out _)!, bus.Server).GiveApplicationItsParentAsync());

            Assert.AreEqual("org.a11y.atspi.Registry /org/a11y/atspi/accessible/root", bus.ReadOfApplication("Parent"));
            CollectionAssert.AreEqual(rest, s_rest.Select(bus.ReadOfApplication).ToArray());
            Assert.AreEqual("Example app", rest[0]);
        });
    }

    // The window as it stands when the desktop learns of the app, and then
    // each control the keyboard goes to. The page nobody goes to is not read.
    [TestMethod]
    public void TheFirstWindowAndEachMoveOfTheKeyboardAreSaid()
    {
        Headless.Run(() =>
        {
            using var page = new Page();
            page.Show();

            page.Follow();
            Assert.AreEqual("Activate 0 '0' of The window", Last(page, "Activate"));
            Assert.AreEqual("StateChanged focused 1 of First", Last(page, "StateChanged focused"));

            page.Second.Focus();
            Assert.AreEqual("StateChanged focused 1 of Second", Last(page, "StateChanged focused"));

            page.Rows.ContainerFromIndex(1)!.Focus();
            Assert.AreEqual("StateChanged focused 1 of Row two", Last(page, "StateChanged focused"));
            Assert.AreEqual(3, Count(page, "StateChanged focused"), "Each is said once.");

            Assert.IsNull(page.AtSpi.NodeOf(page.Bus.Server, ControlAutomationPeer.CreatePeerForElement(page.Elsewhere)), "What the keyboard is not near is left unread.");
        });
    }

    // A dialog has the keyboard on a button before it is active, which Orca
    // does not hear; it is said again once the dialog is.
    [TestMethod]
    public void TheKeyboardIsSaidOnceItsWindowIsActive()
    {
        Headless.Run(() =>
        {
            using var page = new Page();
            page.Show();
            page.Follow();
            page.Second.Focus();
            FakeAccessibilityBus.Until(page.Follower.WindowActivatedAsync(page.Window));

            Assert.AreEqual("StateChanged focused 1 of Second", Last(page, "StateChanged focused"));
            Assert.AreEqual(3, Count(page, "StateChanged focused"));

            page.Window.Hide();
            FakeAccessibilityBus.Until(page.Follower.WindowActivatedAsync(page.Window));
            Assert.AreEqual(3, Count(page, "StateChanged focused"), "A window that is no longer active says nothing.");
            Assert.AreEqual(1, Count(page, "Announcement"), "The notice that stands was said once.");
        });
    }

    // A menu's window is never active, so Orca hears nothing in it. Headless
    // draws a menu in its owner's window, so the menu's own window is made here.
    [TestMethod]
    public void AnItemOfAMenuIsAnnouncedByTheWindow()
    {
        Headless.Run(() =>
        {
            using var page = new Page();
            page.Show();
            page.Follow();
            page.Follower.KeyboardWentTo(page.Second);
            Assert.AreEqual(1, Count(page, "Announcement"), "A control of the window itself is not announced.");

            const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            object window = typeof(TopLevel).GetProperty("PlatformImpl", any)!.GetValue(page.Window)!;
            object popup = Activator.CreateInstance(window.GetType(), any, null, [window], null)!;
            using var menu = (PopupRoot)Activator.CreateInstance(typeof(PopupRoot), page.Window, popup)!;
            var item = new MenuItem { Header = "Move to File Drawer" };
            menu.Content = item;
            menu.Show();
            Dispatcher.UIThread.RunJobs();
            page.Follower.KeyboardWentTo(item);

            Assert.AreEqual("Announcement 2 'Move to File Drawer' of The window", Last(page, "Announcement"));
        });
    }

    // What this is for: Avalonia alone says neither.
    [TestMethod]
    public void AvaloniaAloneStillSaysNeither()
    {
        Headless.Run(() =>
        {
            using var page = new Page();
            page.Show();
            page.Bus.AddWindow(page.Peer);
            page.Second.Focus();

            Assert.AreEqual((0, 0), (Count(page, "Activate"), Count(page, "StateChanged focused")), $"Avalonia says the window or the keyboard itself now. {WhatToDo}");
        });
    }

    [TestMethod]
    public void ALiveLineIsSaidWhenItChangesOrComes()
    {
        Headless.Run(() =>
        {
            using var page = new Page();
            page.Show();
            page.Follow();
            Assert.AreEqual("Announcement 1 'Example library' of The window", Last(page, "Announcement"), "A notice that stands is said once the app is known.");

            page.Say(page.Line, "3 manuscripts", twice: true);
            Assert.AreEqual("Announcement 1 '3 manuscripts' of The window", Last(page, "Announcement"));
            Assert.AreEqual(2, Count(page, "Announcement"), "Two changes at once are one line.");

            AutomationProperties.SetLiveSetting(page.Line, AutomationLiveSetting.Assertive);
            page.Say(page.Line, "Not saved");
            Assert.AreEqual("Announcement 2 'Not saved' of The window", Last(page, "Announcement"));

            int said = Count(page, "Announcement");
            page.Say(page.Line, " ");
            page.Line.IsVisible = false;
            page.Say(page.Line, "Hidden");
            page.Follower.LiveLineChanged(new TextBlock { Text = "On a page not shown yet" });
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(said, Count(page, "Announcement"), "Neither a blank line, a hidden one nor one that is not there yet is said.");
        });
    }

    [TestMethod]
    public void NothingIsReadOrSentWhileNobodyListens()
    {
        Headless.Run(() =>
        {
            using var page = new Page();
            page.Show();
            page.Bus.StopListening();
            page.Follow();
            page.Second.Focus();
            page.Say(page.Line, "3 manuscripts");

            Assert.IsEmpty(page.Signals());
            Assert.IsNull(page.Follower.KeyboardMoved(page.Second));
            Assert.IsNull(page.AtSpi.NodeOf(page.Bus.Server, ControlAutomationPeer.CreatePeerForElement(page.Second)));
        });
    }

    // Avalonia can end its server while the app runs: what the keyboard and
    // the lines do then asks nothing of it and fails nothing.
    [TestMethod]
    public void NothingIsSentOnceTheServerHasStopped()
    {
        Headless.Run(() =>
        {
            using var page = new Page();
            page.Show();
            page.Follow();
            page.Bus.Stop();
            int sent = page.Bus.SentCount;

            page.Second.Focus();
            page.Say(page.Line, "3 manuscripts");
            FakeAccessibilityBus.Until(page.Follower.WindowActivatedAsync(page.Window));

            Assert.IsNull(page.Follower.KeyboardMoved(page.Second));
            Assert.AreEqual(sent, page.Bus.SentCount);
        });
    }

    private static int Count(Page page, string signal) => page.Signals().Count(sent => sent.StartsWith(signal, StringComparison.Ordinal));

    private static string? Last(Page page, string signal) => page.Signals().LastOrDefault(sent => sent.StartsWith(signal, StringComparison.Ordinal));

    // A window with its controls some way down, as in the app, and a bus.
    private sealed class Page : IDisposable
    {
        public Page()
        {
            Notice = new Border { Child = new TextBlock { Text = "Example library" } };
            AutomationProperties.SetName(Notice, "Example library");
            AutomationProperties.SetLiveSetting(Notice, AutomationLiveSetting.Polite);
            AutomationProperties.SetLiveSetting(Line, AutomationLiveSetting.Polite);
            Window = new Window
            {
                Title = "The window",
                Width = 400,
                Height = 400,
                Content = new StackPanel
                {
                    Children =
                    {
                        Notice,
                        new Border { Child = new StackPanel { Children = { First, Second } } },
                        new Border { Child = new StackPanel { Children = { Elsewhere } } },
                        Rows,
                        Line,
                    },
                },
            };
            Peer = ControlAutomationPeer.CreatePeerForElement(Window);
            Follower = new AtSpiFollower(AtSpi, Bus.Server);
        }

        public Window Window { get; }

        public FakeAccessibilityBus Bus { get; } = new();

        public AvaloniaAtSpi AtSpi { get; } = AvaloniaAtSpi.Find(out _)!;

        public AtSpiFollower Follower { get; }

        public AutomationPeer Peer { get; }

        public Button First { get; } = new() { Content = "First" };

        public Button Second { get; } = new() { Content = "Second" };

        public Button Elsewhere { get; } = new() { Content = "Elsewhere" };

        public ListBox Rows { get; } = new() { ItemsSource = new[] { "Row one", "Row two" } };

        public TextBlock Line { get; } = new();

        public Border Notice { get; }

        public void Show()
        {
            Window.Show();
            Dispatcher.UIThread.RunJobs();
            First.Focus();
            Assert.IsTrue(Window.IsActive, "The window is active before the desktop knows of the app.");
        }

        // As the app does it, with the keyboard's handler on this window alone.
        public void Follow()
        {
            Window.AddHandler(InputElement.GotFocusEvent, (_, e) => Follower.KeyboardWentTo((Control)e.Source!), RoutingStrategies.Bubble, handledEventsToo: true);
            FakeAccessibilityBus.Until(Follower.GiveApplicationItsParentAsync());
            Task reported = Follower.ReportFirstActivationAsync(Window, Peer);
            Bus.AddWindow(Peer);
            FakeAccessibilityBus.Until(reported);
            Dispatcher.UIThread.RunJobs();
        }

        public void Say(TextBlock line, string text, bool twice = false)
        {
            if (twice)
            {
                line.Text = "2 manuscripts";
                Follower.LiveLineChanged(line);
            }

            line.Text = text;
            Follower.LiveLineChanged(line);
            Dispatcher.UIThread.RunJobs();
        }

        public IReadOnlyList<string> Signals() => Bus.Signals();

        public void Dispose() => Window.Close();
    }
}