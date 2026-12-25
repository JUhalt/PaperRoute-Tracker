using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Errors;
using PaperRoute.Desktop.Startup;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Startup;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Errors;

// No home folder, or no usable OpenSSL, shows a window where one can be
// shown (the maintainer's answer of December 4, 2026; build 6 E1): on Linux,
// with a display named, for a person's start. The sentence goes to standard
// error first in every case, so CI's process test (StartProcessTests) still
// reads it there. Windows keeps the system box, macOS standard error. The
// window is shown headless; no real window opens.
[TestClass]
public sealed class StartupMessageTests : StorageCheckedTests
{
    private static readonly string[] s_checkStart = ["--start-check", "rec", "--test-root", "root", "--action", "no-home"];

    [TestMethod]
    public void NoHomeFolderShowsAWindowWhenOneCanBeShown()
    {
        // Where a window can be shown.
        Func<string, string?> x11 = name => name == "DISPLAY" ? ":0" : null;
        Func<string, string?> wayland = name => name == "WAYLAND_DISPLAY" ? "wayland-0" : null;
        Func<string, string?> none = _ => null;
        Assert.IsTrue(WindowedMessages.CanShowAWindow(linux: true, x11, []), "Linux with X11.");
        Assert.IsTrue(WindowedMessages.CanShowAWindow(linux: true, wayland, []), "Linux with Wayland.");
        Assert.IsFalse(WindowedMessages.CanShowAWindow(linux: true, none, []), "No display: standard error only.");
        Assert.IsFalse(WindowedMessages.CanShowAWindow(linux: false, x11, []), "Not Linux: the system's own form.");
        Assert.IsFalse(WindowedMessages.CanShowAWindow(linux: true, x11, s_checkStart), "A check mode waits on no window.");
        Assert.IsFalse(WindowedMessages.CanShowAWindow(linux: true, x11, ["--today"]), "A command line that does not parse.");

        // Start-up stops with the sentence, which goes to standard error and
        // then to the window.
        var steps = new FakeStartupSteps { DataRoot = string.Empty };
        Assert.AreEqual(1, StartupSequence.Run([], steps));
        Assert.AreEqual(StartupSequence.NoHomeFolderMessage, steps.Message);
        var said = new List<string>();
        WindowedMessages.For(text => said.Add("plain " + text), canShowAWindow: true, text => said.Add("window " + text))(steps.Message!);
        CollectionAssert.AreEqual(new[] { "plain " + StartupSequence.NoHomeFolderMessage, "window " + StartupSequence.NoHomeFolderMessage }, said.ToArray());

        // A window that cannot be shown loses nothing; where none can be, the plain form alone.
        said.Clear();
        WindowedMessages.For(text => said.Add("plain " + text), canShowAWindow: true, _ => throw new InvalidOperationException("No display could be opened."))(StartupSequence.NoOpenSslMessage);
        CollectionAssert.AreEqual(new[] { "plain " + StartupSequence.NoOpenSslMessage }, said.ToArray());
        Action<string> plain = text => said.Add(text);
        Assert.AreSame(plain, WindowedMessages.For(plain, canShowAWindow: false, _ => Assert.Fail("No window.")));

        // The window: the system box's caption, the sentence, and OK, which
        // has the keyboard and is Enter and Esc.
        foreach ((Key key, PhysicalKey physical) in new[] { (Key.Enter, PhysicalKey.Enter), (Key.Escape, PhysicalKey.Escape) })
        {
            (string title, string[] texts, string focused, bool closed) = Headless.Run(() =>
            {
                var window = new StartupMessageWindow(StartupSequence.NoHomeFolderMessage);
                window.Show();
                Dispatcher.UIThread.RunJobs();
                string[] shown = [.. window.GetVisualDescendants().OfType<TextBlock>().Where(block => block.IsEffectivelyVisible && !string.IsNullOrEmpty(block.Text)).Select(block => block is AccessText ? block.Text!.Replace("_", string.Empty, StringComparison.Ordinal) : block.Text!)];
                string name = FocusWalk.Focused(window) is Control { Name: { } control } ? control : "(nothing)";
                window.KeyPress(key, RawInputModifiers.None, physical, null);
                Dispatcher.UIThread.RunJobs();
                return (window.Title ?? string.Empty, shown, name, !window.IsVisible);
            });

            Assert.AreEqual(NoWindowMessages.Title, title);
            CollectionAssert.AreEqual(new[] { StartupSequence.NoHomeFolderMessage, "OK" }, texts);
            Assert.AreEqual("OkButton", focused);
            Assert.IsTrue(closed, $"{key} closed the window.");
        }
    }
}
