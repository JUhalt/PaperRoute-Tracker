using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace PaperRoute.Desktop.Shared;

// Where a save that stopped shows why: the control asked for takes the
// keyboard, and the line that says what is missing comes into view with it.
// The keyboard brings only its own control into view, so the line under or
// over it could lie just outside.
internal static class StoppedSave
{
    // The lines are text blocks of the view by name; those not shown count
    // for nothing, so a view may name every line a control can have, and a
    // line too far from the control to be seen with it leaves the control in
    // view.
    public static void Show(Control view, Control? target, params string[] lines)
    {
        if (target is null)
        {
            return;
        }

        view.UpdateLayout();
        if (target.IsKeyboardFocusWithin && WindowVoice.For(view) is { } voice)
        {
            // The keyboard is there already, so a screen reader would hear
            // nothing of a second refusal (#442).
            foreach (TextBlock line in Shown(view, lines))
            {
                voice.SayAgain(line);
            }
        }

        target.Focus(NavigationMethod.Tab);
        Bring(view, target, lines);

        // Once more after a text box that lost the keyboard to it: the box then
        // brings its own caret into view, away from here (Avalonia 12.1.6's
        // text presenter; the shortlist's journal box did).
        Dispatcher.UIThread.Post(
            () =>
            {
                if (target.IsKeyboardFocusWithin)
                {
                    Bring(view, target, lines);
                }
            },
            DispatcherPriority.Background);
    }

    private static IEnumerable<TextBlock> Shown(Control view, string[] lines) =>
        view.GetVisualDescendants().OfType<TextBlock>()
            .Where(line => line.Name is { } name && lines.Contains(name, StringComparer.Ordinal) && line.IsEffectivelyVisible);

    private static void Bring(Control view, Control target, string[] lines)
    {
        var area = new Rect(target.Bounds.Size);
        double room = target.FindAncestorOfType<ScrollContentPresenter>()?.Bounds.Height ?? double.PositiveInfinity;
        foreach (TextBlock line in Shown(view, lines))
        {
            if (line.TranslatePoint(default, target) is { } at)
            {
                Rect both = area.Union(new Rect(at, line.Bounds.Size));
                area = both.Height <= room ? both : area;
            }
        }

        target.BringIntoView(area);
    }
}
