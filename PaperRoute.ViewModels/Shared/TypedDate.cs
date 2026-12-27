using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using ManuscriptPipeline;

namespace PaperRoute.ViewModels.Shared;

// How a date box reads and writes a date: the system's date format, day
// before month where the system writes it so, always in the Gregorian
// calendar, as the toolkit's own box does (Avalonia's CalendarDatePicker).
// The box reads by this rule too (TypedDateBox), so that what it takes and
// what the view model takes are the same.
public static class DateRule
{
    // The date a text says, without a time of day; false when it says none.
    // What the box writes is always read: TryParse does not know every form
    // a system has, such as a Mac's in Saudi Arabia, with an Arabic comma
    // after the month and the era after the year.
    public static bool TryRead(string? text, out DateTime date)
    {
        DateTimeFormatInfo format = Format(CultureInfo.CurrentCulture);
        bool read = DateTime.TryParse(text, format, DateTimeStyles.None, out date)
            || DateTime.TryParseExact(text, [format.ShortDatePattern, format.LongDatePattern], format, DateTimeStyles.AllowWhiteSpaces, out date);
        date = date.Date;
        return read;
    }

    // The date as the box writes it, in the short or the long form.
    public static string Write(DateTime date, bool isLong = false)
    {
        DateTimeFormatInfo format = Format(CultureInfo.CurrentCulture);
        return date.ToString(isLong ? format.LongDatePattern : format.ShortDatePattern, format);
    }

    private static DateTimeFormatInfo Format(CultureInfo culture)
    {
        if (culture.Calendar is GregorianCalendar)
        {
            return culture.DateTimeFormat;
        }

        GregorianCalendar? gregorian = culture.OptionalCalendars.OfType<GregorianCalendar>().FirstOrDefault();
        DateTimeFormatInfo format = new CultureInfo(gregorian is null ? string.Empty : culture.Name).DateTimeFormat;
        format.Calendar = gregorian ?? new GregorianCalendar();
        return format;
    }
}

// The text typed in a date box and not taken as its date yet (#427, build
// 12, DATEBOXES). The toolkit's box takes typed text only when the keyboard
// leaves it, so a save, a keep, a leave question or a close with the keyboard
// still in the box would see the date before, and lose the one typed. Each
// view model with a date has one of these beside it; the box
// (Shared/TypedDateBox) tells it every change of its text, so what is typed
// counts at once: the owner's own question whether anything changed asks
// DiffersFrom, and what keeps the date calls Take first. Text that is no date
// is refused: it stays in the box, counts as a change, and the owner's keep
// stops on it with Problem beside the box and the keyboard in it.
public sealed class TypedDate : ObservableObject
{
    // The manuscript page's words, as its other checks ("Please enter the
    // journal name."), and the Deadlines page's ("Enter a short reminder
    // description."), with today as the box writes it.
    public const string PleaseEnter = "Please enter a date, such as ";

    public const string Enter = "Enter a date, such as ";

    private readonly Func<DateTime?> _current;
    private readonly Action<DateTime?> _take;
    private readonly Action _changed;
    private readonly bool _mayBeEmpty;
    private readonly string _lead;
    private string? _text;
    private string _problem = string.Empty;
    private bool _focusWanted;

    // current: the date the owner holds; take: gives it another; changed:
    // the owner's changed state may be another now.
    public TypedDate(Func<DateTime?> current, Action<DateTime?> take, Action changed, bool mayBeEmpty = false, string lead = PleaseEnter)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(take);
        ArgumentNullException.ThrowIfNull(changed);
        _current = current;
        _take = take;
        _changed = changed;
        _mayBeEmpty = mayBeEmpty;
        _lead = lead;
    }

    // What was typed is dropped (Cancel, Discard, a No): the box shows the
    // owner's date again.
    public event EventHandler? Dropped;

    // The keep stopped on this box: it takes the keyboard.
    public event EventHandler? FocusRequested;

    // The text typed and not taken; null when there is none.
    public string? Text => _text;

    // Text that is no date, or none in a box that must have one.
    public bool IsRefused => _text is not null && !TryValue(out _);

    // The date the box would give if it were taken now.
    public DateTime? Value => _text is not null && TryValue(out DateTime? typed) ? typed : _current()?.Date;

    // Beside the box, once a keep stopped on it.
    public string Problem
    {
        get => _problem;
        private set
        {
            if (SetProperty(ref _problem, value))
            {
                OnPropertyChanged(nameof(HasProblem));
            }
        }
    }

    public bool HasProblem => Problem.Length > 0;

    // Refused text, or another date than the one given.
    public bool DiffersFrom(DateTime? opened) => IsRefused || Value != opened?.Date;

    // The box's text changed.
    public void Type(string? text) => Hold(text ?? string.Empty);

    // The box shows the date the owner holds: nothing typed is waiting.
    public void Settle()
    {
        if (_text is null && _current() is not null)
        {
            HideProblem();
        }

        Hold(null);
    }

    // Takes what is typed as the date; false, with nothing changed, when it
    // is no date.
    public bool Take()
    {
        if (_text is null)
        {
            return true;
        }

        if (!TryValue(out DateTime? typed))
        {
            return false;
        }

        _text = null;
        Problem = string.Empty;
        if (typed != _current()?.Date)
        {
            _take(typed);
        }

        _changed();
        return true;
    }

    // Takes it, or says what the box needs, with the keyboard in it.
    public bool TakeOrAsk()
    {
        if (Take())
        {
            return true;
        }

        Ask();
        return false;
    }

    // Shows what the box needs and puts the keyboard in it.
    public void Ask()
    {
        ShowProblem();
        RequestFocus();
    }

    // What the box needs, with today as the box writes it.
    public string Message => _lead + DateRule.Write(CoreClock.Now.Date) + ".";

    public string ShowProblem() => Problem = Message;

    public void HideProblem() => Problem = string.Empty;

    public void RequestFocus()
    {
        _focusWanted = true;
        FocusRequested?.Invoke(this, EventArgs.Empty);
    }

    // The keyboard asked for, if the box has not taken it yet.
    public bool TakeFocusWanted()
    {
        bool wanted = _focusWanted;
        _focusWanted = false;
        return wanted;
    }

    // Nothing typed is kept.
    public void Drop()
    {
        if (_text is null && !HasProblem)
        {
            return;
        }

        Hold(null);
        Dropped?.Invoke(this, EventArgs.Empty);
    }

    private void Hold(string? text)
    {
        if (string.Equals(_text, text, StringComparison.Ordinal))
        {
            return;
        }

        _text = text;
        Problem = string.Empty;
        _changed();
    }

    private bool TryValue(out DateTime? value)
    {
        value = null;
        if (string.IsNullOrEmpty(_text))
        {
            return _mayBeEmpty;
        }

        if (!DateRule.TryRead(_text, out DateTime typed))
        {
            return false;
        }

        value = typed;
        return true;
    }
}
