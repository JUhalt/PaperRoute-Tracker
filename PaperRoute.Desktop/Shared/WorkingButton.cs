using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace PaperRoute.Desktop.Shared;

// A button that goes off while its own work runs (Save, Test Connection) loses
// the keyboard to nothing, and the next Tab would start again at the rail
// (#442). With KeepsKeyboard, it takes the keyboard back when it is on again, if
// the keyboard has gone nowhere else meanwhile. A window opened from the button
// is Shell/KeyboardReturn's.
public static class WorkingButton
{
    public static readonly AttachedProperty<bool> KeepsKeyboardProperty =
        AvaloniaProperty.RegisterAttached<Button, bool>("KeepsKeyboard", typeof(WorkingButton));

    // How the button had the keyboard, and whether it waits to have it back.
    private static readonly AttachedProperty<NavigationMethod> s_method =
        AvaloniaProperty.RegisterAttached<Button, NavigationMethod>("Method", typeof(WorkingButton));

    private static readonly AttachedProperty<bool> s_waits =
        AvaloniaProperty.RegisterAttached<Button, bool>("Waits", typeof(WorkingButton));

    static WorkingButton()
    {
        KeepsKeyboardProperty.Changed.AddClassHandler<Button>((button, change) =>
        {
            button.GotFocus -= OnGotFocus;
            button.LostFocus -= OnLostFocus;
            button.PropertyChanged -= OnChanged;
            if (change.GetNewValue<bool>())
            {
                button.GotFocus += OnGotFocus;
                button.LostFocus += OnLostFocus;
                button.PropertyChanged += OnChanged;
            }
        });
    }

    public static bool GetKeepsKeyboard(Button button)
    {
        ArgumentNullException.ThrowIfNull(button);
        return button.GetValue(KeepsKeyboardProperty);
    }

    public static void SetKeepsKeyboard(Button button, bool value)
    {
        ArgumentNullException.ThrowIfNull(button);
        button.SetValue(KeepsKeyboardProperty, value);
    }

    private static void OnGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (sender is Button button)
        {
            button.SetValue(s_method, e.NavigationMethod);
            button.SetValue(s_waits, false);
        }
    }

    private static void OnLostFocus(object? sender, FocusChangedEventArgs e)
    {
        if (sender is Button button)
        {
            button.SetValue(s_waits, !button.IsEffectivelyEnabled && e.NewFocusedElement is null or TopLevel);
        }
    }

    private static void OnChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != InputElement.IsEffectivelyEnabledProperty || sender is not Button { IsEffectivelyEnabled: true } button || !button.GetValue(s_waits))
        {
            return;
        }

        button.SetValue(s_waits, false);
        Dispatcher.UIThread.Post(() =>
        {
            if (button.IsEffectivelyEnabled && button.IsEffectivelyVisible && TopLevel.GetTopLevel(button)?.FocusManager?.GetFocusedElement() is null or TopLevel)
            {
                button.Focus(button.GetValue(s_method));
            }
        });
    }
}