using System.ComponentModel;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Keys;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Shell;

// One item of the main window's menu bar on a Mac: the menu it is in, the
// item, the row of the key map (ShellKeys.Table) whose command and key it
// carries, or none for an item with no window key, and the window's command
// it runs: for a row the command object of the window's own key binding
// (MainWindow.KeyCommand), for a command of the rail that command inside the
// window's hold, and none for the Edit and Window items, which act on the
// text box and the window themselves.
public sealed record MacMenuEntry(string Menu, NativeMenuItem Item, ShellKey? Row, ICommand? Own);

// The main window's part of the menu bar on a Mac (#439, build 24, MACMENU),
// after the application menu (AppMenu): File, Edit, View, Go, Window, Help.
// Windows and Linux get none: no menu bar appears there, no handler is added
// and no key changes (MainWindow.GiveMenuBar).
//
//   File    Save | Work Offline, Online Services... | Close Window
//   Edit    Undo, Redo | Cut, Copy, Paste, Select All | Search the board
//   View    Collapse navigation, or Expand navigation
//   Go      Back, Forward | the rail's pages
//   Window  Minimize, Zoom | the window, by its title
//   Help    PaperRoute Tracker Help, Keyboard shortcuts | About PaperRoute Tracker
//
// 1.0.x has no menu bar. The items are the commands the window already has:
// the 13 rows of the key map, the rail's collapse, the Online button's menu
// and About (the four of 1.0.x's Settings menu, Form1.Shell.vb:367-390, that
// are the shell's own commands in 1.1; its Check for Updates, Diagnostics,
// Backup and Restore are controls of pages now), the title bar's three
// buttons, and the keys a Mac text box has (Avalonia's own, Command with Z,
// X, C, V and A). Settings is in the application menu, as on every Mac.
//
// The same command, never a second one. A row's item runs the very command
// object the window's key binding for that row holds (MainWindow.KeyCommand):
// the shell's command inside the window's hold, which cannot run while a menu
// of the window is open or the window is held. The rail's commands run inside
// the same hold (MainWindow.Held). A page's own binding for an item's key
// wins over the item, as it wins over the window's key (ShellKeys): on a Mac
// the menu bar is offered a Command key before the window sees it, so the
// item looks for that binding itself, from the control that has the keyboard
// up to the window, and runs it instead (Command-F in Help).
//
// Which of the two gets a key is macOS's choice, and it gives it to one of
// them: an enabled item takes the key and the window never sees it; a greyed
// item lets it pass to the window, whose binding or text box acts as before.
// So nothing here sends a key on, and no item's command is bound a second
// time: a key acts once.
//
// An item that cannot run now is greyed, never hidden. Avalonia asks an item
// for its command's answer only when the command says it changed
// (NativeMenuItem.CanExecuteChanged), so every item's command is told here:
// when a command it wraps says so, when the keyboard moves, when the text
// box that has the keyboard changes what it can do, when a menu of the
// window opens or closes, when the library's work starts or ends, when the
// window's state or title changes, and whenever macOS is about to show a menu
// or to match a key against it (NativeMenu.NeedsUpdate, Opening).
//
// What Avalonia 12.1.6 gives a Mac menu, read in its source (Avalonia.Native:
// AvaloniaNativeMenuExporter.cs, IAvnMenu.cs, IAvnMenuItem.cs; native
// menu.mm, app.mm, AvnWindow.mm) and its documentation (docs.avaloniaui.net,
// NativeMenu and the macOS guide):
// - A window's NativeMenu is the bar's menus after the application menu,
//   shown while that window is the key window; another window shows the
//   application menu alone.
// - Standard items exist only in the application menu (Services, Hide, Hide
//   Others, Show All, Quit). An item has a header, a key, a command, a check
//   mark and a submenu; there are no roles, so Undo, Copy, Minimize and Zoom
//   are this app's own items with this app's commands.
// - Nothing marks a Window menu (AppKit's windowsMenu is never set), so macOS
//   adds no list of windows: the open window is an item of this menu.
// - Nothing marks a Help menu either. A program started outside an app
//   bundle is given an empty help menu (app.mm), so no search field; inside a
//   bundle AppKit finds the menu named Help itself and may add its field.
// - AppKit adds its own items to a menu named Edit (dictation, emoji) and may
//   add full-screen and tab items to one named View.
// - An exported menu must stay the same object (IAvnMenu.Update throws for
//   another), so the bar and its six menus are made once and only their
//   items change with the shell.
public sealed class MacMenuBar : IDisposable
{
    private static readonly string[] s_menuNames =
        [MenuWords.File, MenuWords.Edit, MenuWords.View, MenuWords.Go, MenuWords.Window, MenuWords.Help];

    private readonly MainWindow _window;
    private readonly Dictionary<string, NativeMenu> _menus = new(StringComparer.Ordinal);
    private readonly List<MacMenuEntry> _entries = [];
    private readonly List<MenuCommand> _commands = [];
    private readonly List<MenuCommand> _editCommands = [];

    // What follows the window and the shell at each refresh: a header, a check mark.
    private readonly List<Action> _follow = [];

    // What the items of the shell shown listen to, undone when it changes.
    private readonly List<Action> _unhook = [];

    private readonly IDisposable _focusWatch;
    private AvaloniaObject? _watchedText;
    private bool _refreshing;
    private bool _disposed;

    private MacMenuBar(MainWindow window)
    {
        _window = window;
        foreach (string name in s_menuNames)
        {
            var menu = new NativeMenu();
            menu.NeedsUpdate += OnMenuNeedsUpdate;
            menu.Opening += OnMenuOpening;
            _menus.Add(name, menu);
            Menu.Items.Add(new NativeMenuItem(name) { Menu = menu });
        }

        Menu.NeedsUpdate += OnMenuNeedsUpdate;
        _window.PropertyChanged += OnWindowPropertyChanged;
        _focusWatch = InputElement.GotFocusEvent.AddClassHandler<InputElement>(
            (element, e) =>
            {
                if (ReferenceEquals(element, e.Source))
                {
                    Refresh();
                }
            },
            handledEventsToo: true);
        Fill(window.DataContext as ShellViewModel);
    }

    // The keys that are the menu's alone: no row of the key map has them, so
    // the window binds none of them. Command-W and Command-M are macOS's keys
    // for the title bar's close and minimize buttons; the others are the keys
    // Avalonia's text box has on a Mac, which the Edit menu now shows.
    public static KeyGesture CloseWindowGesture { get; } = new(Key.W, KeyModifiers.Meta);

    public static KeyGesture MinimizeGesture { get; } = new(Key.M, KeyModifiers.Meta);

    public static KeyGesture UndoGesture { get; } = new(Key.Z, KeyModifiers.Meta);

    public static KeyGesture RedoGesture { get; } = new(Key.Z, KeyModifiers.Meta | KeyModifiers.Shift);

    public static KeyGesture CutGesture { get; } = new(Key.X, KeyModifiers.Meta);

    public static KeyGesture CopyGesture { get; } = new(Key.C, KeyModifiers.Meta);

    public static KeyGesture PasteGesture { get; } = new(Key.V, KeyModifiers.Meta);

    public static KeyGesture SelectAllGesture { get; } = new(Key.A, KeyModifiers.Meta);

    // The bar: six items, each with its menu, in a Mac's order.
    public NativeMenu Menu { get; } = new();

    // Every item of the six menus, in order, separators left out.
    public IReadOnlyList<MacMenuEntry> Entries => _entries;

    // The bar for a main window on a Mac; none off a Mac.
    public static MacMenuBar? For(bool onMac, MainWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        return onMac ? new MacMenuBar(window) : null;
    }

    // The key a row's item shows: the row's first Mac key with Command.
    // The Browser keys have none; Back and Forward serve them.
    public static KeyGesture? MenuGestureOf(ShellKey row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.MacGestures.FirstOrDefault(gesture => gesture.KeyModifiers.HasFlag(KeyModifiers.Meta));
    }

    // One menu of the bar, by its name (MenuWords).
    public NativeMenu MenuNamed(string name) => _menus[name];

    // The items again for the shell the window shows now; none without one.
    // The bar and its six menus stay the objects they are.
    public void Fill(ShellViewModel? shell)
    {
        if (_disposed)
        {
            return;
        }

        foreach (Action undo in _unhook)
        {
            undo();
        }

        _unhook.Clear();
        _follow.Clear();
        _entries.Clear();
        _commands.Clear();
        _editCommands.Clear();
        foreach (NativeMenu menu in _menus.Values)
        {
            menu.Items.Clear();
        }

        if (shell is not null)
        {
            FillFile(shell);
            FillEdit(shell);
            FillView(shell);
            FillGo(shell);
            FillWindow();
            FillHelp(shell);
            Listen(shell);
        }

        Refresh();
    }

    // Every item asks its command again, and the headers and check marks that
    // follow the window and the shell are set again.
    public void Refresh()
    {
        if (_refreshing || _disposed)
        {
            return;
        }

        _refreshing = true;
        try
        {
            foreach (Action follow in _follow)
            {
                follow();
            }

            WatchTheFocusedText();
            foreach (MenuCommand command in _commands)
            {
                command.Raise();
            }
        }
        finally
        {
            _refreshing = false;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Fill(null);
        _disposed = true;
        _focusWatch.Dispose();
        _window.PropertyChanged -= OnWindowPropertyChanged;
        Menu.NeedsUpdate -= OnMenuNeedsUpdate;
        foreach (NativeMenu menu in _menus.Values)
        {
            menu.NeedsUpdate -= OnMenuNeedsUpdate;
            menu.Opening -= OnMenuOpening;
        }

        Watch(null);
    }

    private void FillFile(ShellViewModel shell)
    {
        AddRow(MenuWords.File, MenuWords.Save, RowOf(shell, shell.ShortcutNames.Save));
        Separate(MenuWords.File);
        NativeMenuItem offline = AddHeld(MenuWords.File, shell.WorkOfflineItem.Header, shell.WorkOfflineItem.Command);
        offline.ToggleType = MenuItemToggleType.CheckBox;
        _follow.Add(() => offline.IsChecked = shell.IsWorkingOffline);
        AddHeld(MenuWords.File, RailWords.OnlineServices, shell.OnlineItem.Command);
        Separate(MenuWords.File);
        Add(MenuWords.File, MenuWords.CloseWindow, new MenuCommand(this, CloseWindowGesture, () => true, _window.Close), CloseWindowGesture);
    }

    private void FillEdit(ShellViewModel shell)
    {
        AddEdit(MenuWords.Undo, UndoGesture, EditAction.Undo);
        AddEdit(MenuWords.Redo, RedoGesture, EditAction.Redo);
        Separate(MenuWords.Edit);
        AddEdit(MenuWords.Cut, CutGesture, EditAction.Cut);
        AddEdit(MenuWords.Copy, CopyGesture, EditAction.Copy);
        AddEdit(MenuWords.Paste, PasteGesture, EditAction.Paste);
        AddEdit(MenuWords.SelectAll, SelectAllGesture, EditAction.SelectAll);
        Separate(MenuWords.Edit);
        AddRow(MenuWords.Edit, MenuWords.Search, RowOf(shell, shell.ShortcutNames.Search));
    }

    private void FillView(ShellViewModel shell)
    {
        NativeMenuItem rail = AddHeld(MenuWords.View, shell.RailToggleName, shell.ToggleRailCommand);
        _follow.Add(() => rail.Header = shell.RailToggleName);
    }

    // Back and Forward, then the rail's pages in its order, each with the key
    // of its digit; a page with no digit has no key and runs the rail's own
    // command.
    private void FillGo(ShellViewModel shell)
    {
        AddRow(MenuWords.Go, MenuWords.Back, RowOf(shell, shell.ShortcutNames.Back));
        AddRow(MenuWords.Go, MenuWords.Forward, RowOf(shell, shell.ShortcutNames.Forward));
        Separate(MenuWords.Go);
        foreach (RailItemViewModel page in shell.RailPages)
        {
            if (page.Shortcut is { } name && RowOf(shell, name) is { } row && KeyCommandOf(shell, row) is not null)
            {
                AddRow(MenuWords.Go, page.Label, row);
            }
            else
            {
                AddHeld(MenuWords.Go, page.Label, page.Command);
            }
        }
    }

    // The title bar's minimize and zoom buttons, then the window itself:
    // checked while it is the active one, and chosen, brought to the front
    // (out of the Dock when it is minimized).
    private void FillWindow()
    {
        Add(MenuWords.Window, MenuWords.Minimize,
            new MenuCommand(this, MinimizeGesture, () => _window.CanMinimize && _window.WindowState != WindowState.Minimized, () => _window.WindowState = WindowState.Minimized),
            MinimizeGesture);
        Add(MenuWords.Window, MenuWords.Zoom,
            new MenuCommand(this, null,
                () => _window.CanResize && _window.CanMaximize && _window.WindowState is WindowState.Normal or WindowState.Maximized,
                () => _window.WindowState = _window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized));
        Separate(MenuWords.Window);
        NativeMenuItem open = Add(MenuWords.Window, TitleOfTheWindow(), new MenuCommand(this, null, () => true, BringToFront));
        open.ToggleType = MenuItemToggleType.CheckBox;
        _follow.Add(() =>
        {
            open.Header = TitleOfTheWindow();
            open.IsChecked = _window.IsActive;
        });
    }

    private void FillHelp(ShellViewModel shell)
    {
        AddRow(MenuWords.Help, ShellViewModel.HelpMenuText, RowOf(shell, shell.ShortcutNames.Help));
        AddHeld(MenuWords.Help, MenuWords.KeyboardShortcuts, shell.ShowKeyboardShortcutsCommand);
        Separate(MenuWords.Help);
        AddHeld(MenuWords.Help, ShellViewModel.AboutMenuText, shell.OpenAboutCommand);
    }

    // The shell's own changes that an item shows: the rail collapsed or
    // expanded, Work offline on or off, the library's work, which holds the
    // window, and the recovery panel, under which the window's keys do nothing.
    // The window shows or hides that panel on the same news, so the asking is
    // posted behind it.
    private void Listen(ShellViewModel shell)
    {
        PropertyChangedEventHandler changed = (_, e) =>
        {
            if (e.PropertyName is nameof(ShellViewModel.IsRailCollapsed) or nameof(ShellViewModel.RailToggleName) or nameof(ShellViewModel.IsWorkingOffline) or nameof(LibraryBusy.IsLibraryBusy))
            {
                Refresh();
            }
            else if (e.PropertyName == nameof(ShellViewModel.RecoveryPanel))
            {
                Dispatcher.UIThread.Post(Refresh);
            }
        };
        shell.PropertyChanged += changed;
        shell.Busy.PropertyChanged += changed;
        _unhook.Add(() =>
        {
            shell.PropertyChanged -= changed;
            shell.Busy.PropertyChanged -= changed;
        });
    }

    // The row of the key map with a name, in the shell's key style.
    private static ShellKey? RowOf(ShellViewModel shell, string name) =>
        ShellKeys.Table.FirstOrDefault(row => row.NameIn(shell.ShortcutNames.Style) == name);

    // The command of the window's own key binding for a row: the binding of
    // the row's first key in the shell's style.
    private ICommand? KeyCommandOf(ShellViewModel shell, ShellKey row) =>
        _window.KeyCommand(row.GesturesIn(shell.ShortcutNames.Style)[0]);

    // A row's item: the row's Command key, and the window's own command for
    // the row, which runs only where the window's key would act: with the
    // keyboard in the window, or nowhere.
    private void AddRow(string menu, string header, ShellKey? row)
    {
        if (row is null || _window.DataContext is not ShellViewModel shell || KeyCommandOf(shell, row) is not { } own)
        {
            throw new InvalidOperationException($"The window binds no key for the menu's {header}.");
        }

        KeyGesture? gesture = MenuGestureOf(row);
        var command = new MenuCommand(this, gesture, () => KeyboardIsInTheWindow() && own.CanExecute(null), () => own.Execute(null));
        Follow(command, own);
        Add(menu, header, command, gesture, row, own);
    }

    // An item for a command of the rail, inside the window's hold.
    private NativeMenuItem AddHeld(string menu, string header, ICommand shellCommand)
    {
        ICommand own = _window.Held(shellCommand);
        var command = new MenuCommand(this, null, () => own.CanExecute(null), () => own.Execute(null));
        Follow(command, own);
        return Add(menu, header, command, own: own);
    }

    private void AddEdit(string header, KeyGesture gesture, EditAction action)
    {
        var command = new MenuCommand(this, gesture, () => !_window.IsHeld && TextEditing.Can(Focused(), action), () => TextEditing.Do(Focused(), action));
        _editCommands.Add(command);
        Add(MenuWords.Edit, header, command, gesture);
    }

    private NativeMenuItem Add(string menu, string header, MenuCommand command, KeyGesture? gesture = null, ShellKey? row = null, ICommand? own = null)
    {
        var item = new NativeMenuItem(header) { Command = command, Gesture = gesture };
        _menus[menu].Items.Add(item);
        _commands.Add(command);
        _entries.Add(new MacMenuEntry(menu, item, row, own));
        return item;
    }

    private void Separate(string menu) => _menus[menu].Items.Add(new NativeMenuItemSeparator());

    // The item's command says it changed whenever the command it wraps does.
    private void Follow(MenuCommand command, ICommand own)
    {
        EventHandler changed = (_, _) => command.Raise();
        own.CanExecuteChanged += changed;
        _unhook.Add(() => own.CanExecuteChanged -= changed);
    }

    private string TitleOfTheWindow() =>
        string.IsNullOrEmpty(_window.Title) ? Application.Current?.Name ?? MenuWords.Window : _window.Title;

    private void BringToFront()
    {
        if (_window.WindowState == WindowState.Minimized)
        {
            _window.WindowState = WindowState.Normal;
        }

        _window.Activate();
    }

    // The control that has the keyboard, wherever it is: the window, or a
    // popup of it.
    private IInputElement? Focused() => _window.FocusManager?.GetFocusedElement();

    // Whether a key would reach the window's bindings: the keyboard is on
    // nothing, on the window, or on a control inside it. From a popup that is
    // a window of its own it would not.
    private bool KeyboardIsInTheWindow() =>
        Focused() is not Visual focused || ReferenceEquals(focused, _window) || _window.IsVisualAncestorOf(focused);

    // A binding for a key on the control that has the keyboard or on one
    // around it, below the window, whose command can run: the page's own,
    // which wins over the window's key and so over the menu's item. Avalonia
    // walks the same way before any KeyDown.
    private KeyBinding? PageBinding(KeyGesture gesture)
    {
        for (Visual? at = Focused() as Visual; at is not null && !ReferenceEquals(at, _window); at = at.GetVisualParent())
        {
            if (at is not InputElement element)
            {
                continue;
            }

            foreach (KeyBinding binding in element.KeyBindings)
            {
                if (gesture.Equals(binding.Gesture) && binding.Command?.CanExecute(binding.CommandParameter) == true)
                {
                    return binding;
                }
            }
        }

        return null;
    }

    private void OnMenuNeedsUpdate(object? sender, EventArgs e) => Refresh();

    // macOS is opening a menu: nothing of the menu may change now but what
    // its items answer.
    private void OnMenuOpening(object? sender, EventArgs e)
    {
        foreach (MenuCommand command in _commands)
        {
            command.Raise();
        }
    }

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.TitleProperty
            || e.Property == Window.WindowStateProperty
            || e.Property == WindowBase.IsActiveProperty
            || e.Property == Window.CanMinimizeProperty
            || e.Property == Window.CanMaximizeProperty
            || e.Property == Window.CanResizeProperty)
        {
            Refresh();
        }
    }

    // The Edit items follow what the text box that has the keyboard can do
    // now: a selection made or dropped, a first change to undo.
    private void WatchTheFocusedText() => Watch(Focused() is TextBox or SelectableTextBlock ? Focused() as AvaloniaObject : null);

    private void Watch(AvaloniaObject? text)
    {
        if (ReferenceEquals(text, _watchedText))
        {
            return;
        }

        if (_watchedText is not null)
        {
            _watchedText.PropertyChanged -= OnTextPropertyChanged;
        }

        _watchedText = text;
        if (text is not null)
        {
            text.PropertyChanged += OnTextPropertyChanged;
        }
    }

    private void OnTextPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (!TextEditing.Decides(e.Property))
        {
            return;
        }

        foreach (MenuCommand command in _editCommands)
        {
            command.Raise();
        }
    }

    // An item's command. With a key, a page's own binding for that key runs
    // in its place; else the item's own, when it can.
    private sealed class MenuCommand(MacMenuBar bar, KeyGesture? gesture, Func<bool> can, Action run) : ICommand
    {
        public event EventHandler? CanExecuteChanged;

        public bool CanExecute(object? parameter) => (gesture is not null && bar.PageBinding(gesture) is not null) || can();

        public void Execute(object? parameter)
        {
            if (gesture is not null && bar.PageBinding(gesture) is { Command: { } command } binding)
            {
                command.Execute(binding.CommandParameter);
            }
            else if (can())
            {
                run();
            }
        }

        public void Raise() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
