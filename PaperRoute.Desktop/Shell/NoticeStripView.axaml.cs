using System.Collections.Specialized;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Shared;
using PaperRoute.ViewModels.Notices;

namespace PaperRoute.Desktop.Shell;

// The notice strip (shell design B11). Its data context is the shell's
// NoticeStripViewModel. It is the strip's Border itself, so the strip's
// classes (Styles/Shell.axaml, Border.notice-strip) reach it as they reach
// the style gallery's strip, and the tree keeps one node for the strip.
//
// After a notice button the keyboard stays on the strip (shell design 6,
// "Focus moves"). A button that withdraws its own notice (a Dismiss, a
// draft's Discard) takes its control out of the window, and Avalonia then
// gives the keyboard to nothing, so the next Tab would start again at the
// rail. So when the notice that had the keyboard goes, the keyboard goes to
// the first button of the notice now in its place, else of the nearest one
// before it, else of one after it; with no notice button left, to the place
// the window gives (NoStopLeft: the page's first stop, else the rail's, the
// rule of section 3.2 for a page with no stop). A button that moved the
// keyboard itself (one that navigates) keeps it where it went.
public partial class NoticeStripView : Border
{
    // The notice whose button had the keyboard last, while it stays there;
    // the keyboard going anywhere else clears it.
    private StandingNotice? _keyboardNotice;
    private bool _keyboardShowedFocus;
    private TopLevel? _topLevel;
    private INotifyCollectionChanged? _notices;
    private NoticeStripViewModel? _strip;

    public NoticeStripView()
    {
        InitializeComponent();
    }

    // Where the keyboard goes when the notice that had it goes and no notice
    // button is left; the window gives it.
    public Func<IInputElement?>? NoStopLeft { get; set; }

    // Styled as the Border it is: a type selector names one type exactly.
    protected override Type StyleKeyOverride => typeof(Border);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(GotFocusEvent, OnFocusMoved, handledEventsToo: true);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _topLevel?.RemoveHandler(GotFocusEvent, OnFocusMoved);
        _topLevel = null;
        _keyboardNotice = null;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_notices is not null)
        {
            _notices.CollectionChanged -= OnNoticesChanged;
        }

        if (_strip is not null)
        {
            _strip.GivenAgain -= OnGivenAgain;
        }

        _strip = DataContext as NoticeStripViewModel;
        _notices = _strip?.StandingNotices;
        if (_notices is not null)
        {
            _notices.CollectionChanged += OnNoticesChanged;
        }

        if (_strip is not null)
        {
            _strip.GivenAgain += OnGivenAgain;
        }

        _keyboardNotice = null;
    }

    private void OnFocusMoved(object? sender, FocusChangedEventArgs e)
    {
        _keyboardNotice = e.Source is Visual visual && this.IsVisualAncestorOf(visual)
            ? visual.GetSelfAndVisualAncestors().OfType<Border>().FirstOrDefault(border => border.Classes.Contains("notice"))?.DataContext as StandingNotice
            : null;
        _keyboardShowedFocus = e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional;
    }

    // The same result a second time changes no text, so the line has nothing
    // to say; the window's voice says it (#442). A line about to be said says
    // it itself: a second save within the minute puts the first one's words
    // back after "Saving your library..." and then gives the same words.
    private void OnGivenAgain(object? sender, EventArgs e)
    {
        if (!NoticeText.IsSettling && _strip is { Status.Length: > 0 } strip)
        {
            WindowVoice.For(this)?.Say(strip.Status);
        }
    }

    // How soon a screen reader is told of a notice, by the window's voice or on
    // Linux by AtSpiFollower; Off for the next percent of a download, which is
    // not said.
    public static AutomationLiveSetting SettingOf(StandingNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        return notice.IsNextStep ? AutomationLiveSetting.Off
            : notice.Kind == NoticeKind.Info ? AutomationLiveSetting.Polite : AutomationLiveSetting.Assertive;
    }

    // A notice that comes is a new element, of which a screen reader is told
    // nothing: a page that stayed because of unsaved changes said not why.
    private void SayNotices(NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add && WindowVoice.For(this) is { SaysLines: true } voice)
        {
            foreach (StandingNotice notice in e.NewItems?.OfType<StandingNotice>().Where(notice => SettingOf(notice) != AutomationLiveSetting.Off) ?? [])
            {
                voice.Say(notice.Text, SettingOf(notice));
            }
        }
    }

    private void OnNoticesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        SayNotices(e);
        if (_keyboardNotice is not { } gone || DataContext is not NoticeStripViewModel strip || strip.StandingNotices.Contains(gone))
        {
            return;
        }

        int place = e.OldItems is { } old && old.Contains(gone) ? Math.Max(e.OldStartingIndex, 0) : 0;
        bool showFocus = _keyboardShowedFocus;
        _keyboardNotice = null;

        // After the change is whole (a notice shown again under its key goes
        // and comes back in two steps) and its controls are made.
        Dispatcher.UIThread.Post(() => GiveTheKeyboardBack(strip, place, showFocus));
    }

    private void GiveTheKeyboardBack(NoticeStripViewModel strip, int place, bool showFocus)
    {
        if (!ReferenceEquals(DataContext, strip) || _topLevel?.FocusManager is not { } focus)
        {
            return;
        }

        // A button that moved the keyboard keeps it where it went.
        if (focus.GetFocusedElement() is Visual { } holder && global::Avalonia.VisualTree.VisualExtensions.IsAttachedToVisualTree(holder))
        {
            return;
        }

        UpdateLayout();
        IInputElement? target = null;
        int count = strip.StandingNotices.Count;
        if (count > 0)
        {
            // The notice now in its place, then those before it, nearest
            // first, then those after it.
            int start = Math.Min(place, count - 1);
            foreach (int index in Enumerable.Range(0, start + 1).Reverse().Concat(Enumerable.Range(start + 1, count - start - 1)))
            {
                target = StandingNotices.ContainerFromIndex(index)?.GetVisualDescendants().OfType<Button>()
                    .FirstOrDefault(button => button.Focusable && button.IsEffectivelyEnabled && button.IsEffectivelyVisible);
                if (target is not null)
                {
                    break;
                }
            }
        }

        target ??= NoStopLeft?.Invoke();
        target?.Focus(showFocus ? NavigationMethod.Tab : NavigationMethod.Unspecified);
    }
}
