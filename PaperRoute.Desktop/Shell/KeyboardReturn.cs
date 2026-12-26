using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace PaperRoute.Desktop.Shell;

// The keyboard back where it was after a window opened from this one closes:
// the system's file windows and the app's own questions. A command that waits
// for one turns its own button off meanwhile, and Avalonia takes the keyboard
// from a control that goes off and gives it to nothing: Tab then started at
// the rail, and Esc no longer reached the panel. Today's dialogs gave it back
// by themselves (Form.ShowDialog).
//
// One for each window (Of), which follows the control that last had the
// keyboard, because a command may turn its button off before it opens the
// window. Afterwards that control has the keyboard again as soon as it is on,
// unless something else took it meanwhile; one that has gone gets nothing.
public sealed class KeyboardReturn
{
    private static readonly ConditionalWeakTable<TopLevel, KeyboardReturn> s_windows = [];

    private readonly TopLevel _window;
    private InputElement? _last;
    private bool _lastShown;
    private InputElement? _waiting;
    private bool _waitingShown;

    private KeyboardReturn(TopLevel window)
    {
        _window = window;
        SavePicker = options => window.StorageProvider.SaveFilePickerAsync(options);
        OpenPicker = options => window.StorageProvider.OpenFilePickerAsync(options);
        window.AddHandler(InputElement.GotFocusEvent, OnGotFocus, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    // The system's file windows; a test gives its own, as headless has none.
    public Func<FilePickerSaveOptions, Task<IStorageFile?>> SavePicker { get; set; }

    public Func<FilePickerOpenOptions, Task<IReadOnlyList<IStorageFile>>> OpenPicker { get; set; }

    public static KeyboardReturn Of(TopLevel window)
    {
        ArgumentNullException.ThrowIfNull(window);
        return s_windows.GetValue(window, static made => new KeyboardReturn(made));
    }

    // The control that had the keyboard last, for the time nothing in the window
    // has it: a question has closed, and macOS makes this window the active one
    // only a moment later. Null once that control is gone, hidden or off.
    public IInputElement? Last =>
        _last is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } last && ReferenceEquals(TopLevel.GetTopLevel(last), _window) ? last : null;

    // Whether that control showed the keyboard's ring.
    public bool LastShown => _lastShown;

    // Gives a control the keyboard back, with its ring if it showed one. A text
    // box keeps its caret and selection: Avalonia selects all the text of a box
    // that takes the keyboard as by Tab, and the next letter would replace it.
    public static bool Give(IInputElement control, bool shown)
    {
        ArgumentNullException.ThrowIfNull(control);
        NavigationMethod method = shown ? NavigationMethod.Tab : NavigationMethod.Unspecified;
        if (control is not TextBox box)
        {
            return control.Focus(method);
        }

        (int start, int end) = (box.SelectionStart, box.SelectionEnd);
        bool given = box.Focus(method);
        (box.SelectionStart, box.SelectionEnd) = (start, end);
        return given;
    }

    // The system's save window, and the keyboard back after it.
    public Task<IStorageFile?> SaveFileAsync(FilePickerSaveOptions options) => After(() => SavePicker(options));

    // The system's open window, and the keyboard back after it.
    public Task<IReadOnlyList<IStorageFile>> OpenFilesAsync(FilePickerOpenOptions options) => After(() => OpenPicker(options));

    // Shows a window and gives the keyboard back after it.
    public async Task<T> After<T>(Func<Task<T>> show)
    {
        ArgumentNullException.ThrowIfNull(show);
        InputElement? had = Focused() ?? _last;
        bool shown = ReferenceEquals(had, _last) && _lastShown;
        try
        {
            return await show();
        }
        finally
        {
            if (had is not null)
            {
                Dispatcher.UIThread.Post(() => GiveBack(had, shown));
            }
        }
    }

    private InputElement? Focused() => _window.FocusManager?.GetFocusedElement() as InputElement;

    private void OnGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (e.Source is not InputElement source)
        {
            return;
        }

        _last = source;
        _lastShown = e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional;
        StopWaiting();
    }

    private void GiveBack(InputElement had, bool shown)
    {
        StopWaiting();
        if (!_window.IsVisible || Focused() is not null || !ReferenceEquals(TopLevel.GetTopLevel(had), _window) || !had.IsEffectivelyVisible)
        {
            return;
        }

        if (had.IsEffectivelyEnabled)
        {
            Give(had, shown);
            return;
        }

        // Still off: its command runs on (an export being written).
        _waiting = had;
        _waitingShown = shown;
        had.PropertyChanged += OnWaitingChanged;
    }

    private void OnWaitingChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == InputElement.IsEffectivelyEnabledProperty && _waiting is { IsEffectivelyEnabled: true } had)
        {
            bool shown = _waitingShown;
            StopWaiting();
            Dispatcher.UIThread.Post(() => GiveBack(had, shown));
        }
    }

    private void StopWaiting()
    {
        if (_waiting is { } had)
        {
            had.PropertyChanged -= OnWaitingChanged;
            _waiting = null;
        }
    }
}
