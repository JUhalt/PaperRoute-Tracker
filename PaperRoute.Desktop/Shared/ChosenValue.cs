using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace PaperRoute.Desktop.Shared;

// The chosen value of a drop-down list, for Orca (#442). Heard on 2026-12-25:
// "Decision combo box" while it stands at Rejected, and nothing of the value as
// the arrow keys change it, since Avalonia 12.1.6 gives AT-SPI no value for a
// combo box. On Linux the value follows the box's name: "Decision, Rejected".
// Windows and macOS are given the value by itself and keep the name as it is,
// but Avalonia does not tell them when it changes, so NVDA and VoiceOver were
// silent (#629): there the window's voice says it.
public static class ChosenValue
{
    private static bool s_registered;

    // The box a key goes to now, and its value before the key; null for an open
    // list, whose items a reader follows itself.
    private static (ComboBox Box, string? Value)? s_keyed;

    public static void Register()
    {
        if (s_registered)
        {
            return;
        }

        s_registered = true;
        if (OperatingSystem.IsLinux())
        {
            GiveInName<ComboBox>();
        }
        else
        {
            SayWhenKeyed<ComboBox>();
        }
    }

    // Says what a key made of a closed list: an arrow key, or a letter that
    // finds its item. A value that changes in any other way is the page's own.
    public static void SayWhenKeyed<T>()
        where T : ComboBox
    {
        InputElement.KeyDownEvent.AddClassHandler<T>((box, _) => KeyComes(box), RoutingStrategies.Tunnel, handledEventsToo: true);
        InputElement.TextInputEvent.AddClassHandler<T>((box, _) => KeyComes(box), RoutingStrategies.Tunnel, handledEventsToo: true);
        InputElement.KeyDownEvent.AddClassHandler<T>((box, _) => KeyWent(box), RoutingStrategies.Bubble, handledEventsToo: true);
        InputElement.TextInputEvent.AddClassHandler<T>((box, _) => KeyWent(box), RoutingStrategies.Bubble, handledEventsToo: true);
    }

    public static void GiveInName<T>()
        where T : ComboBox
    {
        AutomationProperties.NameProperty.OverrideMetadata<T>(new StyledPropertyMetadata<string?>(coerce: WithValue));
        SelectingItemsControl.SelectedItemProperty.Changed.AddClassHandler<T>((box, _) => Refresh(box));
    }

    private static void KeyComes(ComboBox box) => s_keyed = box.IsDropDownOpen ? null : (box, ValueOf(box));

    private static void KeyWent(ComboBox box)
    {
        if (s_keyed is { } keyed && ReferenceEquals(keyed.Box, box))
        {
            s_keyed = null;
            if (!box.IsDropDownOpen && ValueOf(box) != keyed.Value)
            {
                // Read as it is said, so a key held down gives the last value alone.
                WindowVoice.For(box)?.Say(() => ValueOf(box) ?? string.Empty, AutomationLiveSetting.Assertive);
            }
        }
    }

    // As the box shows it: an item is written by its own text (the peers of
    // Avalonia name an item so too).
    private static string? ValueOf(ComboBox box)
    {
        object? item = box.SelectedItem;
        return (item as ContentControl)?.Content?.ToString() ?? item?.ToString();
    }

    private static string? WithValue(AvaloniaObject box, string? name)
    {
        string? value = ValueOf((ComboBox)box);
        return string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(value) ? name : name + ", " + value;
    }

    private static void Refresh(ComboBox box)
    {
        string? before = AutomationProperties.GetName(box);
        box.CoerceValue(AutomationProperties.NameProperty);
        if (AutomationProperties.GetName(box) is { } after && after != before)
        {
            ControlAutomationPeer.FromElement(box)?.RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, before, after);
        }
    }
}