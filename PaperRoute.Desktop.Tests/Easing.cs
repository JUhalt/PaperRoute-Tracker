using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace PaperRoute.Desktop.Tests;

// What the styles' transitions do to a window, for its pictures (#473).
//
// A transition measures real time in a headless window too, and moves only
// when a frame is drawn at the right moment: the frames Pictures.Save forces
// come within a few milliseconds and do not finish it. So a value that a
// test changes after the window is shown (a chip turned on, a card focused,
// a hover) can be anywhere between its two values when the picture is
// taken, depending on how quick the machine is.
//
// Two things are watched, from the start of the test run (AssemblySetup):
// every value a transition writes (a change at animation priority to a
// property that the object's Transitions ease), and whether a transition is
// running now (IsAnimating). An easing writes its first value the moment the
// state changes, so what the watch has seen does not depend on how long
// anything takes afterwards. Pictures.Save fails a picture of a window that
// a transition has written to since the window was last waited steady, or
// that is easing now. WaitUntilSteady is that wait: it runs the interface
// thread in a running dispatcher loop until no transition in the window
// runs, and marks the window steady.
internal static class Easing
{
    // Rounds of drawing and waiting, and frames in each drawing.
    private const int Rounds = 5;
    private const int Frames = 5;
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(10);
    private static readonly object s_lock = new();
    private static readonly ConditionalWeakTable<AvaloniaObject, object> s_watched = [];
    // For each watched object: the last write of a transition to each property, by its number.
    private static readonly ConditionalWeakTable<AvaloniaObject, Dictionary<AvaloniaProperty, long>> s_written = [];
    private static readonly ConditionalWeakTable<Window, StrongBox<long>> s_steady = [];
    private static readonly Observer s_observer = new();
    private static long s_writes;
    private static IDisposable? s_subscription;

    // Starts the watch for the rest of the run; a second call does nothing.
    public static void Start()
    {
        lock (s_lock)
        {
            s_subscription ??= ((AvaloniaProperty)Animatable.TransitionsProperty).Changed.Subscribe(s_observer);
        }
    }

    // Waits in a running dispatcher loop until no transition runs in the
    // window, then marks it steady: what was eased before now has its end
    // value. Frames are drawn before the wait and again after it, and the
    // wait is made again when those started an easing: what a closed menu or
    // panel uncovers is found under the pointer only once a frame without it
    // has been drawn, and its hover would else begin to ease in the picture's
    // own frames. Fails if a transition still runs after ten seconds, or if
    // the frames go on starting easings.
    public static void WaitUntilSteady(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        IReadOnlyList<string> unsteady = [];
        for (int round = 0; round < Rounds; round++)
        {
            DrawFrames();
            bool steady = BoardWindow.WaitFor(() => Running(window).Count == 0, s_limit);
            Assert.IsTrue(steady, $"A transition still ran in the window after {s_limit.TotalSeconds} s:" + Environment.NewLine + string.Join(Environment.NewLine, Running(window)));
            lock (s_lock)
            {
                s_steady.AddOrUpdate(window, new StrongBox<long>(s_writes));
            }

            DrawFrames();
            unsteady = Unsteady(window);
            if (unsteady.Count == 0)
            {
                return;
            }
        }

        Assert.Fail($"Each of {Rounds} waits was followed by frames that started an easing:" + Environment.NewLine + string.Join(Environment.NewLine, unsteady));
    }

    // Draws what has changed, and lets what follows from it run. One frame is
    // not enough: a change waits until the frame before it has been drawn,
    // is drawn with the next, and only then is the pointer looked for again.
    private static void DrawFrames()
    {
        Dispatcher.UIThread.RunJobs();
        for (int frame = 0; frame < Frames; frame++)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }
    }

    // What makes a picture of the window unsteady, one line per object and
    // property: a value a transition wrote since the window was last waited
    // steady (or since it was made, if it never was), and every transition
    // running now.
    public static IReadOnlyList<string> Unsteady(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        var lines = new List<string>();
        lock (s_lock)
        {
            long since = s_steady.TryGetValue(window, out StrongBox<long>? mark) ? mark.Value : 0;
            foreach (Animatable item in Items(window))
            {
                if (s_written.TryGetValue(item, out Dictionary<AvaloniaProperty, long>? last))
                {
                    lines.AddRange(last.Where(write => write.Value > since)
                        .Select(write => $"{Describe(item)}.{write.Key.Name}: a transition wrote to it after the window was last waited steady"));
                }
            }
        }

        lines.AddRange(Running(window).Select(line => line + ": a transition is running"));
        return lines;
    }

    // Every transition running in the window now.
    private static List<string> Running(Window window) =>
        [.. Items(window).SelectMany(item => item.Transitions!.OfType<TransitionBase>()
            .Where(transition => transition.Property is { } property && item.IsAnimating(property))
            .Select(transition => $"{Describe(item)}.{transition.Property!.Name}"))
            .Distinct()];

    // The window and everything drawn in it that has transitions.
    private static IEnumerable<Animatable> Items(Window window) =>
        new Visual[] { window }.Concat(window.GetVisualDescendants())
            .Where(visual => visual.Transitions is { Count: > 0 });

    // An object by its type and name, or as a part of the named control whose
    // template made it.
    private static string Describe(AvaloniaObject item)
    {
        string Own(StyledElement element) =>
            string.IsNullOrEmpty(element.Name) ? element.GetType().Name : $"{element.GetType().Name} \"{element.Name}\"";

        return item switch
        {
            StyledElement { TemplatedParent: StyledElement parent } part => $"{Own(parent)}'s {Own(part)}",
            StyledElement element => Own(element),
            _ => item.GetType().Name,
        };
    }

    // An object that has been given transitions is watched from then on, for
    // the rest of its life.
    private static void OnTransitionsChanged(AvaloniaObject item)
    {
        lock (s_lock)
        {
            if (s_watched.TryGetValue(item, out _))
            {
                return;
            }

            s_watched.Add(item, s_observer);
        }

        item.PropertyChanged += OnPropertyChanged;
    }

    private static void OnPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Priority == BindingPriority.Animation
            && sender is Animatable { Transitions: { } transitions } item
            && transitions.OfType<TransitionBase>().Any(transition => transition.Property == change.Property))
        {
            lock (s_lock)
            {
                s_written.GetOrCreateValue(item)[change.Property] = ++s_writes;
            }
        }
    }

    private sealed class Observer : IObserver<AvaloniaPropertyChangedEventArgs>
    {
        public void OnNext(AvaloniaPropertyChangedEventArgs value) => OnTransitionsChanged(value.Sender);

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }
    }
}
