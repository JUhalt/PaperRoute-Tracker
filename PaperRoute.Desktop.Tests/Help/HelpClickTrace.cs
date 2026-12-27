using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace PaperRoute.Desktop.Tests.Help;

// Diagnosis only, never merged: what becomes of a click on the rail's Help.
internal static class HelpClickTrace
{
    public static void Click(BoardWindow board, Button rail)
    {
        Window window = board.Window;
        bool before = board.Window.HelpView is not null;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var seen = new List<string>();
        void Say(string what) => seen.Add($"{clock.ElapsedMilliseconds}:{what}");
        string Name(object? o) => o is Control c ? $"{c.GetType().Name}#{c.Name ?? AutomationProperties.GetAutomationId(c)}" : o?.GetType().Name ?? "nothing";
        Point Centre() => rail.TranslatePoint(new Point(rail.Bounds.Width / 2, rail.Bounds.Height / 2), window) ?? new Point(-1, -1);
        void State(string when)
        {
            Point now = Centre();
            Say($"{when}: centre {now}, window {window.ClientSize}, input hit {Name(window.InputHitTest(now))}, visuals {string.Join(">", window.GetVisualsAt(now).Take(4).Select(Name))}, tip {ToolTip.GetIsOpen(rail)}, enabled {rail.IsEffectivelyEnabled}, visible {rail.IsEffectivelyVisible}, pressed {rail.IsPressed}, over {rail.IsPointerOver}, focused {Name(window.FocusManager?.GetFocusedElement())}, can {rail.Command?.CanExecute(null)}, held {board.Shell.IsWindowHeld}, help {board.Shell.Help.IsOpen}");
        }

        EventHandler<AvaloniaPropertyChangedEventArgs> changed = (_, e) => { if (e.Property.Name is "IsPressed" or "IsPointerOver" or "IsFocused" or "Bounds" or "IsEffectivelyEnabled" or "Command" or "Flyout") { Say($"{e.Property.Name}={e.NewValue}"); } };
        EventHandler<PointerPressedEventArgs> pressed = (_, e) => Say($"press {e.Route} on {Name(e.Source)} handled={e.Handled} at {e.GetPosition(window)}");
        EventHandler<PointerReleasedEventArgs> released = (_, e) => Say($"release {e.Route} on {Name(e.Source)} handled={e.Handled} at {e.GetPosition(window)}, captured {Name(e.Pointer.Captured)}");
        EventHandler<PointerCaptureLostEventArgs> lost = (_, e) => Say($"capture lost {Name(e.Source)}");
        EventHandler<RoutedEventArgs> focus = (_, e) => Say($"focus to {Name(e.Source)}");
        EventHandler<RoutedEventArgs> click = (_, e) => Say($"CLICK handled={e.Handled}");
        rail.PropertyChanged += changed;
        window.AddHandler(InputElement.PointerPressedEvent, pressed, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);
        window.AddHandler(InputElement.PointerReleasedEvent, released, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);
        rail.AddHandler(InputElement.PointerCaptureLostEvent, lost, RoutingStrategies.Direct | RoutingStrategies.Bubble, true);
        window.AddHandler(InputElement.GotFocusEvent, focus, RoutingStrategies.Bubble, true);
        window.AddHandler(Button.ClickEvent, click, RoutingStrategies.Bubble, true);
        State("start");
        Point centre = Centre();
        window.MouseMove(centre, RawInputModifiers.None);
        Say("moved");
        window.MouseDown(centre, MouseButton.Left, RawInputModifiers.None);
        Say("down");
        window.MouseUp(centre, MouseButton.Left, RawInputModifiers.None);
        Say("up");
        Dispatcher.UIThread.RunJobs();
        bool after = board.Window.HelpView is not null;
        State("end");
        rail.PropertyChanged -= changed;
        window.RemoveHandler(InputElement.PointerPressedEvent, pressed);
        window.RemoveHandler(InputElement.PointerReleasedEvent, released);
        rail.RemoveHandler(InputElement.PointerCaptureLostEvent, lost);
        window.RemoveHandler(InputElement.GotFocusEvent, focus);
        window.RemoveHandler(Button.ClickEvent, click);
        string line = (before == after ? "HELPCLICK LOST " : "HELPCLICK ok ") + string.Join(" ; ", seen);
        if (before == after || Environment.GetEnvironmentVariable("HELPCLICK_ALL") == "1")
        {
            File.AppendAllLines(Path.Combine(Environment.GetEnvironmentVariable("HELPCLICK_DIR") ?? Path.GetTempPath(), $"helpclick-{Environment.ProcessId}.txt"), [line]);
        }
    }
}
