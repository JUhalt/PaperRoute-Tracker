using Avalonia.Controls;

namespace PaperRoute.Desktop.Shell;

// A page's view that knows where the keyboard belongs when its page comes
// back and the control that had it is gone (build 7's design, 2.4): a Stage
// panel whose run ended while the page was hidden has no Stop button any
// more, so its page answers with the place its new step names. The page host
// asks before it falls back to the page's first stop.
public interface IKeyboardReturn
{
    // Null for no place of its own.
    Control? KeyboardPlace { get; }
}
