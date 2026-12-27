using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.Shared;

namespace PaperRoute.Desktop.Shared;

// Every date box of the window (#427, build 12, DATEBOXES): the toolkit's
// CalendarDatePicker, which tells its view model what is typed in it
// (TypedDate) as it is typed. The toolkit takes typed text only when the
// keyboard leaves the box, on Enter and as the calendar opens, and puts the
// old date back over text that is no date, saying nothing. Here
//   - each change of the text goes to Typed at once, so a save, a keep, a
//     leave question or a close with the keyboard in the box counts it;
//   - text that is no date stays in the box until it is put right, a day is
//     chosen, or Typed drops it;
//   - Enter takes the date and goes on to the editor's own key, which presses
//     its button, as Enter did over the old windows' date pickers;
//   - Typed may ask for the keyboard, when a keep stopped on the box;
//   - a date is read and written by DateRule, as Typed reads it: the toolkit
//     would put the old date back over a form of the system's it cannot read;
//   - the wheel moves the page, and no date.
// Its look, its calendar and its other keys are the toolkit's.
public class TypedDateBox : CalendarDatePicker
{
    public static readonly StyledProperty<TypedDate?> TypedProperty =
        AvaloniaProperty.Register<TypedDateBox, TypedDate?>(nameof(Typed));

    private TextBox? _field;
    private Avalonia.Controls.Calendar? _calendar;
    private TypedDate? _typed;

    // The toolkit, or this box, is writing the text: it is not typed.
    private bool _writing;

    // The box's text is to be written again from Typed or the date.
    private bool _toRewrite;

    private bool _isAttached;

    private bool _dayChosen;
    private KeyEventArgs? _calendarKey;

    static TypedDateBox()
    {
        TypedProperty.Changed.AddClassHandler<TypedDateBox>((box, _) => box.Attach(box.Typed));
    }

    public TypedDateBox()
    {
        TextConverter = new ByTheRule(this);
        AddHandler(KeyDownEvent, OnKeyGoingDown, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, OnKeyPassed, RoutingStrategies.Bubble);
        AddHandler(RequestBringIntoViewEvent, OnBringIntoView);
        CalendarClosed += OnCalendarHasClosed;
    }

    // The view model's side of the text typed here.
    public TypedDate? Typed
    {
        get => GetValue(TypedProperty);
        set => SetValue(TypedProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(CalendarDatePicker);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        if (_calendar is not null)
        {
            _calendar.RemoveHandler(PointerReleasedEvent, OnCalendarReleased);
            _calendar.RemoveHandler(KeyDownEvent, OnCalendarKeyDown);
        }

        if (_field is not null)
        {
            _field.PropertyChanged -= OnFieldChanged;
        }

        _toRewrite = true;
        base.OnApplyTemplate(e);
        _field = e.NameScope.Find<TextBox>("PART_TextBox");
        if (_field is not null)
        {
            _field.PropertyChanged += OnFieldChanged;
        }

        _calendar = e.NameScope.Find<Avalonia.Controls.Calendar>("PART_Calendar");
        _calendar?.AddHandler(PointerReleasedEvent, OnCalendarReleased, RoutingStrategies.Tunnel);
        _calendar?.AddHandler(KeyDownEvent, OnCalendarKeyDown, RoutingStrategies.Tunnel);
        RewriteLater();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        TakeFocusLater();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _isAttached = false;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SelectedDateProperty && !_writing && !_toRewrite && _field is not null && _field.Text.IsSame(Shown()))
        {
            _typed?.Settle();
        }
    }

    // The toolkit found no date in the text and is about to put the old one
    // back: what was typed comes back over it.
    protected override void OnDateValidationError(CalendarDatePickerDateValidationErrorEventArgs e)
    {
        base.OnDateValidationError(e);
        if (_typed is { IsRefused: true })
        {
            _toRewrite = true;
            Dispatcher.UIThread.Post(Rewrite, DispatcherPriority.Send);
        }
    }

    // The keyboard leaves the box: a date typed is taken, by the toolkit.
    // Else the toolkit is to read nothing: text that is no date stays, and so
    // does the date behind it; a box in which nothing was typed keeps its
    // date, also while the toolkit has not written it yet; and a box whose
    // editor is gone (cancelled), or that is taken off the window, gives
    // nothing, as Typed holds the text for as long as its editor is there.
    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        if (_field is null)
        {
            base.OnLostFocus(e);
            return;
        }

        bool takes = _isAttached && _typed is { Text: not null, IsRefused: false };
        _writing = true;
        try
        {
            if (!takes)
            {
                // An empty text is no text to the toolkit's reading below; the
                // date's own is.
                if (string.IsNullOrEmpty(_field.Text))
                {
                    _field.Text = Shown();
                }

                TextConverter = new LeftAsItIs(_field.Text);
            }

            base.OnLostFocus(e);
            if (!takes)
            {
                string text = _typed?.Text ?? Shown();
                if (!_field.Text.IsSame(text))
                {
                    _field.Text = text;
                }
            }
        }
        finally
        {
            TextConverter = new ByTheRule(this);
            _writing = false;
        }

        if (takes)
        {
            _typed?.Settle();
        }
    }

    // The toolkit moves the date a day at each turn of the wheel over the
    // box, the keyboard in it or not: a page scrolled past it changed a date
    // nobody touched, and wrote over what was typed. So its own handling is
    // not called; the turn goes on to the page, unless the calendar is open.
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        e.Handled |= IsDropDownOpen;
    }

    // A text written into the field while the keyboard is elsewhere scrolls
    // nothing: the page would move to its caret, away from the button being
    // pressed.
    private void OnBringIntoView(object? sender, RequestBringIntoViewEventArgs e)
    {
        if (!IsKeyboardFocusWithin && !ReferenceEquals(e.TargetObject, this))
        {
            e.Handled = true;
        }
    }

    private void Attach(TypedDate? typed)
    {
        if (_typed is not null)
        {
            _typed.Dropped -= OnDropped;
            _typed.FocusRequested -= OnFocusRequested;
        }

        _typed = typed;
        if (_typed is not null)
        {
            _typed.Dropped += OnDropped;
            _typed.FocusRequested += OnFocusRequested;
            TakeFocusLater();
        }

        RewriteLater();
    }

    // What the text field shows changed. The box's own Text is no guide: the
    // toolkit empties it at each key.
    private void OnFieldChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != TextBox.TextProperty || _writing || _typed is not { } typed)
        {
            return;
        }

        string? text = _field?.Text;
        if (text.IsSame(Shown()))
        {
            if (!_toRewrite)
            {
                typed.Settle();
            }
        }
        else if (IsKeyboardFocusWithin || !_toRewrite)
        {
            _toRewrite = false;
            typed.Type(text);
        }
    }

    // What the text field is to say when a text set in it is refused
    // (MainWindow, while the library saves): what was typed, or the date; and
    // what it says already while the box itself is writing it.
    internal string? KeptText => _writing || _toRewrite ? _field?.Text : _typed?.Text ?? Shown();

    // The date the box holds, as the toolkit writes it.
    private string Shown() =>
        SelectedDate is DateTime date ? DateRule.Write(date, SelectedDateFormat == CalendarDatePickerFormat.Long) : string.Empty;

    // After the toolkit has written what it has to: the text typed, or the date.
    private void RewriteLater()
    {
        _toRewrite = true;
        Dispatcher.UIThread.Post(Rewrite, DispatcherPriority.Background);
    }

    private void Rewrite()
    {
        if (!_toRewrite || _field is null)
        {
            return;
        }

        _toRewrite = false;
        string text = _typed?.Text ?? Shown();
        if (_field.Text.IsSame(text))
        {
            return;
        }

        _writing = true;
        try
        {
            _field.Text = text;
        }
        finally
        {
            _writing = false;
        }
    }

    private void OnDropped(object? sender, EventArgs e) => RewriteLater();

    private void OnFocusRequested(object? sender, EventArgs e) => TakeFocusLater();

    // Last of what a stopped keep posts: the box takes the keyboard, shown
    // as the keyboard's.
    private void TakeFocusLater() => Dispatcher.UIThread.Post(
        () =>
        {
            if (_typed is null || !IsEffectivelyVisible || !IsEffectivelyEnabled || !_typed.TakeFocusWanted())
            {
                return;
            }

            this.BringIntoView();
            Focus(NavigationMethod.Tab);
        },
        DispatcherPriority.Background);

    // Enter in the text: the toolkit would read the text and keep the key,
    // so it goes on from the box itself, down the window's route once more,
    // where a library save's wait holds it as it holds any key.
    private void OnKeyGoingDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || IsDropDownOpen || _typed is not { } typed
            || _field is null || e.Source is not Visual source
            || !(ReferenceEquals(source, _field) || _field.IsVisualAncestorOf(source)))
        {
            return;
        }

        e.Handled = true;
        typed.Take();
        RaiseEvent(new KeyEventArgs
        {
            RoutedEvent = KeyDownEvent,
            Source = this,
            Key = e.Key,
            KeyModifiers = e.KeyModifiers,
            PhysicalKey = e.PhysicalKey,
            KeySymbol = e.KeySymbol,
            KeyDeviceType = e.KeyDeviceType,
        });
    }

    private void OnKeyPassed(object? sender, KeyEventArgs e)
    {
        if (ReferenceEquals(_calendarKey, e))
        {
            _calendarKey = null;
            e.Handled = true;
        }
    }

    // A day chosen in the calendar replaces what was typed, the day the box
    // already holds too, for which the toolkit changes nothing.
    private void OnCalendarReleased(object? sender, PointerReleasedEventArgs e) =>
        _dayChosen = e.Source is Visual source && source.FindAncestorOfType<CalendarDayButton>(includeSelf: true) is not null;

    // Enter, Space and Esc close the calendar and are its own: the editor
    // around the box would take Enter for its button and Esc for Cancel.
    private void OnCalendarKeyDown(object? sender, KeyEventArgs e)
    {
        _dayChosen = e.Key is Key.Enter or Key.Space;
        _calendarKey = _dayChosen || e.Key == Key.Escape ? e : null;
    }

    private void OnCalendarHasClosed(object? sender, EventArgs e)
    {
        if (_dayChosen)
        {
            _dayChosen = false;
            _typed?.Drop();
        }
    }

    // The toolkit's reading and writing, by DateRule. Text that is no date is
    // the toolkit's own format error, which it answers (OnDateValidationError).
    private sealed class ByTheRule(TypedDateBox box) : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is DateTime date ? DateRule.Write(date, box.SelectedDateFormat == CalendarDatePickerFormat.Long) : null;

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            DateRule.TryRead(value as string, out DateTime date) ? date : throw new FormatException();
    }

    // For the toolkit's reading as the keyboard leaves the box: the text is
    // the date's own, so nothing is read and nothing written.
    private sealed class LeftAsItIs(string? text) : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => text;

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => null;
    }
}

file static class TextComparison
{
    public static bool IsSame(this string? text, string other) => string.Equals(text ?? string.Empty, other, StringComparison.Ordinal);
}
