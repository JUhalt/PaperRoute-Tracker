using System.Globalization;
using System.Windows.Input;
using Avalonia.Input;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Keys;

namespace PaperRoute.Desktop.Shell;

// One shortcut of the key map in both key styles (macOS design MC4b): its
// name as the User Guide's table writes it and the keys that give it on
// Windows and Linux (the PC style), its name and keys on macOS (the Mac
// style), and the shell's command it runs (null when the shell has none,
// such as a digit no page of its catalog has). A row is one shortcut, not
// two: the Mac keys stand beside the PC keys, as the guide's table keeps 13
// rows.
public sealed record ShellKey(
    string GuideName,
    IReadOnlyList<KeyGesture> Gestures,
    string MacName,
    IReadOnlyList<KeyGesture> MacGestures,
    Func<ShellViewModel, ICommand?> Command)
{
    // The row's name in a key style: the one a tooltip of that style says.
    public string NameIn(KeyStyle style) => style == KeyStyle.Mac ? MacName : GuideName;

    // The keys that give the row in a key style.
    public IReadOnlyList<KeyGesture> GesturesIn(KeyStyle style) => style == KeyStyle.Mac ? MacGestures : Gestures;
}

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
// Two key styles (macOS design MC4b, 3.2). The window binds the style of its
// shell's names (ShellViewModel.ShortcutNames), so it binds exactly the keys
// its tooltips and screen-reader names say. Windows and Linux keep today's
// Ctrl and Alt keys. On macOS the window binds the Command key (Avalonia's
// Meta) and never Control or Option: Command-1 to Command-6, Command-F,
// Command-S, Command-[ and Command-] for Back and Forward (as in Finder),
// the Browser keys, and F1 with Command-? (Shift-Command-/). Option with an
// arrow is left to the text box that has the keyboard, where a Mac moves by
// word, and so are Command with an arrow and the Command editing keys.
// The rows write the names as the User Guide's tables do; wherever the one
// table (ShortcutNames) has a name, the row's is the same, letter for letter
// (MacKeyStyleTests.EveryRowHasAPcAndAMacName).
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
        new("Ctrl+F", [new KeyGesture(Key.F, KeyModifiers.Control)],
            "Command-F", [new KeyGesture(Key.F, KeyModifiers.Meta)],
            shell => shell.SearchBoardCommand),
        new("Ctrl+S", [new KeyGesture(Key.S, KeyModifiers.Control)],
            "Command-S", [new KeyGesture(Key.S, KeyModifiers.Meta)],
            shell => shell.SavePageCommand),
        new("Alt+Left", [new KeyGesture(Key.Left, KeyModifiers.Alt)],
            "Command-[", [new KeyGesture(Key.OemOpenBrackets, KeyModifiers.Meta)],
            shell => shell.GoBackCommand),
        new("Alt+Right", [new KeyGesture(Key.Right, KeyModifiers.Alt)],
            "Command-]", [new KeyGesture(Key.OemCloseBrackets, KeyModifiers.Meta)],
            shell => shell.GoForwardCommand),
        new("Browser Back", [new KeyGesture(Key.BrowserBack)],
            "Browser Back", [new KeyGesture(Key.BrowserBack)],
            shell => shell.GoBackCommand),
        new("Browser Forward", [new KeyGesture(Key.BrowserForward)],
            "Browser Forward", [new KeyGesture(Key.BrowserForward)],
            shell => shell.GoForwardCommand),
        new("F1", [new KeyGesture(Key.F1)],
            "F1", [new KeyGesture(Key.F1), new KeyGesture(Key.OemQuestion, KeyModifiers.Meta | KeyModifiers.Shift)],
            shell => shell.ShowHelpCommand),
    ];

    // The window's key bindings for a shell: one per gesture, in the style of
    // the shell's names, of each row whose command the shell has.
    public static IReadOnlyList<KeyBinding> BindingsFor(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        KeyStyle style = shell.ShortcutNames.Style;
        var bindings = new List<KeyBinding>();
        foreach (ShellKey row in Table)
        {
            if (row.Command(shell) is not { } command)
            {
                continue;
            }

            foreach (KeyGesture gesture in row.GesturesIn(style))
            {
                bindings.Add(new KeyBinding { Gesture = gesture, Command = command });
            }
        }

        return bindings;
    }

    // Ctrl+1 to Ctrl+6, Command-1 to Command-6 on a Mac: the digit above the
    // letters and the number pad's (the guide: "The number keys on the number
    // pad work as well"), opening the page of the shell's catalog with that
    // digit.
    private static ShellKey PageShortcut(int digit) => new(
        "Ctrl+" + digit.ToString(CultureInfo.InvariantCulture),
        [
            new KeyGesture(Key.D0 + digit, KeyModifiers.Control),
            new KeyGesture(Key.NumPad0 + digit, KeyModifiers.Control),
        ],
        "Command-" + digit.ToString(CultureInfo.InvariantCulture),
        [
            new KeyGesture(Key.D0 + digit, KeyModifiers.Meta),
            new KeyGesture(Key.NumPad0 + digit, KeyModifiers.Meta),
        ],
        shell => shell.PageShortcutCommand(digit));
}
