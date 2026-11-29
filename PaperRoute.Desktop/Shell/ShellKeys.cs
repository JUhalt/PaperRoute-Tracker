using System.Windows.Input;
using Avalonia.Input;
using PaperRoute.ViewModels;

namespace PaperRoute.Desktop.Shell;

// One shortcut of the key map: its name as the User Guide's table writes it,
// the keys that give it, and the shell's command it runs (null when the
// shell has none, such as a digit no page of its catalog has).
public sealed record ShellKey(string GuideName, IReadOnlyList<KeyGesture> Gestures, Func<ShellViewModel, ICommand?> Command);

// The key map (shell design 2.1, 3.3): the window's 13 shortcuts, one row per
// row of the User Guide's table ("Keyboard shortcuts"), in its order. The
// window's key bindings are made from it and are the whole map.
//
// Today all 13 are in Form1.ProcessCmdKey (Form1.vb:2539-2600), which the
// form runs before the control that has the keyboard, so each works from a
// text box too. Here Avalonia walks the key bindings from the focused element
// up to the window before any control's KeyDown, which gives the same, and a
// page's own binding for one of these keys wins over the window's.
//
// The gestures are written with Key values, because KeyGesture.Parse cannot
// read "Ctrl+1" as the digit key. A gesture matches only its exact
// modifiers, as ProcessCmdKey's keyData does: Ctrl+Shift+1 is not Ctrl+1,
// and Browser Back with a modifier held is not Browser Back.
//
// F1 still gives the notice it gives today in the trial; the Help panel
// comes with B9.
public static class ShellKeys
{
    public static IReadOnlyList<ShellKey> Table { get; } =
    [
        PageShortcut(1),
        PageShortcut(2),
        PageShortcut(3),
        PageShortcut(4),
        PageShortcut(5),
        PageShortcut(6),
        new("Ctrl+F", [new KeyGesture(Key.F, KeyModifiers.Control)], shell => shell.SearchBoardCommand),
        new("Ctrl+S", [new KeyGesture(Key.S, KeyModifiers.Control)], shell => shell.SavePageCommand),
        new("Alt+Left", [new KeyGesture(Key.Left, KeyModifiers.Alt)], shell => shell.GoBackCommand),
        new("Alt+Right", [new KeyGesture(Key.Right, KeyModifiers.Alt)], shell => shell.GoForwardCommand),
        new("Browser Back", [new KeyGesture(Key.BrowserBack)], shell => shell.GoBackCommand),
        new("Browser Forward", [new KeyGesture(Key.BrowserForward)], shell => shell.GoForwardCommand),
        new("F1", [new KeyGesture(Key.F1)], shell => shell.ShowHelpCommand),
    ];

    // The window's key bindings for a shell: one per gesture of each row
    // whose command the shell has.
    public static IReadOnlyList<KeyBinding> BindingsFor(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        var bindings = new List<KeyBinding>();
        foreach (ShellKey row in Table)
        {
            if (row.Command(shell) is not { } command)
            {
                continue;
            }

            foreach (KeyGesture gesture in row.Gestures)
            {
                bindings.Add(new KeyBinding { Gesture = gesture, Command = command });
            }
        }

        return bindings;
    }

    // Ctrl+1 to Ctrl+6: the digit above the letters and the number pad's
    // (the guide: "The number keys on the number pad work as well"), opening
    // the page of the shell's catalog with that digit.
    private static ShellKey PageShortcut(int digit) => new(
        "Ctrl+" + digit.ToString(System.Globalization.CultureInfo.InvariantCulture),
        [
            new KeyGesture(Key.D0 + digit, KeyModifiers.Control),
            new KeyGesture(Key.NumPad0 + digit, KeyModifiers.Control),
        ],
        shell => shell.PageShortcutCommand(digit));
}
