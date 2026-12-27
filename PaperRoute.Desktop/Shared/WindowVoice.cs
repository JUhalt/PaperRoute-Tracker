using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using PaperRoute.Desktop.Shell;
using PaperRoute.ViewModels;

namespace PaperRoute.Desktop.Shared;

// What a window says to a screen reader without moving the keyboard (#442).
// Heard with NVDA on 2026-12-25: a line that is hidden until it has something
// to say is not heard as it comes, though it is marked as live. A reader hears
// only a change of an element it was given before, and a hidden one is given to
// nobody. So each window has one element that is always there, and it says such
// a line in the line's stead: as the line comes to show, and each time its text
// changes from then on. The line's own live setting is taken while the voice
// speaks for it, so nothing is heard twice. A line that comes with its page is
// part of the page and is not said, and a line that is always there says its
// changes itself.
//
// It also says what no line of the window shows: the page that opened, the
// order a heading sorted its table by, and a reason that stands already when a
// save stops on it again (SayAgain). What is asked for in one turn is said
// once, together. On Linux the lines are left alone (SaysLines): AtSpiFollower
// tells Orca of them there, and of the voice's own words.
//
// VoiceOver says the control the keyboard moved to over words that come with the
// move: on 2026-12-26 it cut the Library's name short, and a manuscript's, whose
// page is drawn before its name is said, was never heard. So on macOS such words
// wait until the control is being said, and then are said over the rest of it
// (SaysAfterControl); so is the question of a window that opens (SayOnOpening).
public sealed class WindowVoice : Control
{
    // How long the words stay for a reader that comes late to the event.
    public static readonly TimeSpan Stays = TimeSpan.FromSeconds(10);

    // How long the control the keyboard moved to is left to itself.
    public static readonly TimeSpan ControlFirst = TimeSpan.FromSeconds(1);

    // How often the words wait so for a reader that has not come to the voice
    // of a window that just opened: before that it is told of nothing.
    private const int MostWaits = 3;

    private static readonly AttachedProperty<WindowVoice?> s_ofWindow =
        AvaloniaProperty.RegisterAttached<WindowVoice, TopLevel, WindowVoice?>("OfWindow");

    // The live setting of a line the voice speaks for; null for any other line.
    private static readonly AttachedProperty<AutomationLiveSetting?> s_taken =
        AvaloniaProperty.RegisterAttached<WindowVoice, TextBlock, AutomationLiveSetting?>("Taken");

    private readonly List<TextBlock> _changed = [];
    private readonly List<TextBlock> _again = [];
    private readonly List<(Func<string> Text, AutomationLiveSetting Setting)> _asked = [];
    private readonly UiThreadDebouncer _forget = new(Dispatcher.UIThread);
    private readonly UiThreadDebouncer _control = new(Dispatcher.UIThread);
    private TopLevel? _window;
    private bool _waits;
    private bool _keyboardMoved;
    private int _waited;

    // Class handlers run before the line's own peer raises its event.
    static WindowVoice()
    {
        IsVisibleProperty.Changed.AddClassHandler<TextBlock>((line, _) => LineChanged(line, textChanged: false));
        TextBlock.TextProperty.Changed.AddClassHandler<TextBlock>((line, _) => LineChanged(line, textChanged: true));
        AutomationProperties.ItemStatusProperty.Changed.AddClassHandler<Button>((heading, _) => HeadingChanged(heading));
    }

    public WindowVoice()
    {
        Width = 1;
        Height = 1;
        Opacity = 0;
        IsHitTestVisible = false;
    }

    // Whether it speaks for the window's lines and notices.
    public bool SaysLines { get; set; } = !OperatingSystem.IsLinux();

    // Whether words that come as the keyboard moves are said after the control.
    public bool SaysAfterControl { get; set; } = OperatingSystem.IsMacOS();

    // What it said last, until it is forgotten.
    public string Said => AutomationProperties.GetName(this) ?? string.Empty;

    // The voice of the window a control is in, of the window under it for a
    // control in a popup; null for a window without one.
    public static WindowVoice? For(Visual visual)
    {
        TopLevel? window = TopLevel.GetTopLevel(visual);
        while (window is PopupRoot popup)
        {
            window = popup.ParentTopLevel;
        }

        return window?.GetValue(s_ofWindow);
    }

    // The live setting a line was given, also while the voice speaks for it.
    public static AutomationLiveSetting LiveSettingOf(TextBlock line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.GetValue(s_taken) ?? AutomationProperties.GetLiveSetting(line);
    }

    public void Say(string text, AutomationLiveSetting setting = AutomationLiveSetting.Polite) => Say(() => text, setting);

    // The text is read when it is said, once this turn's changes are made.
    public void Say(Func<string> text, AutomationLiveSetting setting = AutomationLiveSetting.Polite)
    {
        _asked.Add((text, setting));
        Later();
    }

    // What a window asks or warns of, as it opens. NVDA and Orca say it already,
    // as the help text of the window or of its default button; VoiceOver says
    // the title and the control with the keyboard alone.
    public void SayOnOpening(string text)
    {
        if (SaysLines && SaysAfterControl)
        {
            _keyboardMoved = true;
            Say(text);
        }
    }

    // A line that says why something was refused, asked for again while it
    // stands unchanged: with no change there is nothing else to hear.
    public void SayAgain(TextBlock line)
    {
        _again.Add(line);
        Later();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new WindowVoiceAutomationPeer(this);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this);
        _window?.SetValue(s_ofWindow, this);
        _window?.AddHandler(GotFocusEvent, OnKeyboardMoved, handledEventsToo: true);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _window?.RemoveHandler(GotFocusEvent, OnKeyboardMoved);
        _window?.ClearValue(s_ofWindow);
        _window = null;
        _forget.Stop();
        _control.Stop();
        (_waits, _keyboardMoved, _waited) = (false, false, 0);
        base.OnDetachedFromVisualTree(e);
    }

    private static void LineChanged(TextBlock line, bool textChanged)
    {
        bool taken = line.GetValue(s_taken) is not null;
        if ((!taken && AutomationProperties.GetLiveSetting(line) == AutomationLiveSetting.Off) || !line.IsLoaded || For(line) is not { } voice)
        {
            return;
        }

        // A line that is always there keeps its own setting. One whose part of
        // the page is hidden is not: the save bar's hint changes back as the bar
        // goes, and was heard after "Saved locally" (#629).
        if (voice.SaysLines && !taken && line is not (SpokenText or StatusLine) && (!textChanged || !line.IsEffectivelyVisible))
        {
            line.SetValue(s_taken, AutomationProperties.GetLiveSetting(line));
            AutomationProperties.SetLiveSetting(line, AutomationLiveSetting.Off);
        }
        else if (!taken)
        {
            WindowsReader.IsAboutToHear(line);
        }

        if (line.IsVisible && !PageHost.IsOutOfSight(line))
        {
            voice.Changed(line);
        }
    }

    // A heading a person sorted its table by says the new order; the heading
    // that lost it says nothing.
    private static void HeadingChanged(Button heading)
    {
        if (AutomationProperties.GetItemStatus(heading) is { Length: > 0 } order && heading.IsLoaded && heading.IsEffectivelyVisible)
        {
            For(heading)?.Say(order + " by " + AutomationProperties.GetName(heading) + ".");
        }
    }

    private void Changed(TextBlock line)
    {
        if (!_changed.Contains(line))
        {
            _changed.Add(line);
            Later();
        }
    }

    private void OnKeyboardMoved(object? sender, RoutedEventArgs e) => _keyboardMoved |= _waits && SaysLines && SaysAfterControl;

    // After this turn's changes, and after the keyboard has moved.
    private void Later()
    {
        if (!_waits)
        {
            _waits = true;
            Dispatcher.UIThread.Post(SayNow, DispatcherPriority.Background);
        }
    }

    private void SayNow()
    {
        if (_keyboardMoved || (_waited is > 0 and < MostWaits && ControlAutomationPeer.FromElement(this) is not WindowVoiceAutomationPeer { WasRead: true }))
        {
            _waited = _keyboardMoved ? 1 : _waited + 1;
            _keyboardMoved = false;
            _control.Restart(ControlFirst, SayNow);
            return;
        }

        // Only what is not to be talked over is heard while a control is said.
        var texts = new List<string>();
        var setting = _waited > 0 ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite;
        _waited = 0;
        _waits = false;

        // Where the voice does not speak for the lines, a changed one is said by
        // itself, also a line the same words were asked for with.
        string?[] saidByLines = SaysLines ? [] : [.. _changed.Where(line => line.IsEffectivelyVisible).Select(line => line.Text)];
        void Add(string? text, AutomationLiveSetting how)
        {
            if (!string.IsNullOrWhiteSpace(text) && !texts.Contains(text, StringComparer.Ordinal) && !saidByLines.Contains(text, StringComparer.Ordinal))
            {
                texts.Add(text);
                setting = how > setting ? how : setting;
            }
        }

        // A page that opened comes before the lines on it.
        foreach ((Func<string> text, AutomationLiveSetting how) in _asked)
        {
            Add(text(), how);
        }

        // A line that changed and is not the voice's own says its change itself.
        foreach (TextBlock line in _changed.Where(line => line.GetValue(s_taken) is not null).Concat(_again.Except(_changed)))
        {
            if (line.IsEffectivelyVisible && ReferenceEquals(For(line), this))
            {
                Add(line.Text, LiveSettingOf(line));
            }
        }

        _changed.Clear();
        _again.Clear();
        _asked.Clear();
        if (texts.Count == 0)
        {
            return;
        }

        // The same words twice are two things said.
        string said = string.Join(" ", texts);
        WindowsReader.IsAboutToHear(this);
        AutomationProperties.SetLiveSetting(this, setting);
        AutomationProperties.SetName(this, string.Empty);
        AutomationProperties.SetName(this, said);
        ControlAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, null, said);
        _forget.Restart(Stays, () => AutomationProperties.SetName(this, string.Empty));
    }
}

// The voice's element: a text while it has words, and nothing a reader is
// offered while it has none.
public sealed class WindowVoiceAutomationPeer(WindowVoice owner) : ControlAutomationPeer(owner)
{
    // A reader has come to the voice: it asks each element what it is.
    public bool WasRead { get; private set; }

    private bool SaysSomething => ((WindowVoice)Owner).Said.Length > 0;

    protected override AutomationControlType GetAutomationControlTypeCore()
    {
        WasRead = true;
        return SaysSomething ? AutomationControlType.Text : AutomationControlType.None;
    }

    protected override string GetClassNameCore() => nameof(TextBlock);

    protected override bool IsContentElementCore() => SaysSomething;

    protected override bool IsControlElementCore() => SaysSomething;
}