using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;

namespace PaperRoute.Desktop.Shell;

// Text put on the clipboard of the window a view is in: true when the
// clipboard took it; false with no window, and when another program holds
// the clipboard, so the page can say so. Headless, a window's clipboard is
// its own, never this computer's.
internal static class WindowClipboard
{
    // The system's copy keys: Ctrl+C and Ctrl+Insert, Command-C on a Mac.
    public static IEnumerable<KeyGesture> CopyKeys => Application.Current?.PlatformSettings?.HotkeyConfiguration.Copy ?? [];

    // Copy keys that run a table's own copy command while the keyboard is in
    // the table, and only there: a text box beside it keeps its own copy.
    // They are bindings, so that Copy in a Mac's Edit menu finds them
    // (MacMenuBar.PageBinding). With no command the table has none.
    public static void BindCopy(InputElement table, IEnumerable<KeyGesture> keys, ICommand? command, object? parameter = null)
    {
        table.KeyBindings.Clear();
        if (command is not null)
        {
            table.KeyBindings.AddRange(keys.Select(key => new KeyBinding { Gesture = key, Command = command, CommandParameter = parameter! }));
        }
    }

    public static async Task<bool> CopyAsync(Visual view, string text)
    {
        if (TopLevel.GetTopLevel(view)?.Clipboard is not { } clipboard)
        {
            return false;
        }

        try
        {
            await clipboard.SetTextAsync(text);
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.Runtime.InteropServices.ExternalException or TimeoutException)
        {
            return false;
        }
    }
}
