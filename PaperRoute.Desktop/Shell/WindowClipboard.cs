using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;

namespace PaperRoute.Desktop.Shell;

// Text put on the clipboard of the window a view is in: true when the
// clipboard took it; false with no window, and when another program holds
// the clipboard, so the page can say so. Headless, a window's clipboard is
// its own, never this computer's.
internal static class WindowClipboard
{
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
