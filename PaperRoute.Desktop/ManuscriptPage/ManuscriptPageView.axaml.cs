using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Shared;
using PaperRoute.Desktop.Shell;
using PaperRoute.ViewModels.ManuscriptPage;

namespace PaperRoute.Desktop.ManuscriptPage;

// The manuscript page's view (ManuscriptPageView.axaml). Besides its
// bindings it gives the frame its window's question (WindowQuestions) and
// clipboard, shows the selected section's view (one made per section and
// kept, ManuscriptSectionViews), sets the stage pill's class, drops input to
// the section while IsInputBlocked, and moves the keyboard as the design's
// focus order says (6): into the page onto the selected tab, to the field
// whose problem stopped Save, and back to the control last worked in when the
// Unsaved changes bar goes with the button that had it, else to the selected
// tab.
public partial class ManuscriptPageView : UserControl
{
    private readonly Dictionary<IManuscriptSection, Control?> _sectionViews = new(ReferenceEqualityComparer.Instance);

    private ManuscriptEditorViewModel? _frame;

    // The control of this view that last had the keyboard, and what it was
    // when the view was last hidden: a page shown again that gets its Back
    // link from the page host keeps it only if the Back link had it then.
    private IInputElement? _lastFocused;
    private IInputElement? _focusedWhenHidden;

    // The control last worked in: the last of this view with the keyboard
    // but the Back link and the Unsaved changes bar's buttons, and whether it
    // showed the keyboard's ring.
    private IInputElement? _workedIn;
    private bool _workedInShown;

    // When the Unsaved changes bar last came or went with no press that acts,
    // and whether the last press acts (IsTakenByAReader, OnPressed).
    private long? _barMovedAt;
    private bool _pressActs;

    // == The header's View Route (#435, build 20, SMALLGAPS) ==
    // What was worked in before a press of the button took the keyboard, and,
    // while the Route the button opened shows, the control the keyboard goes
    // back to, whether its ring showed, and how far the section was scrolled.
    private IInputElement? _beforeViewRoute;
    private bool _beforeViewRouteShown;
    private IInputElement? _routeReturn;
    private bool _routeReturnShown;
    private Vector _routeReturnOffset;

    public ManuscriptPageView()
    {
        InitializeComponent();
        Body.AddHandler(KeyDownEvent, OnBlockedInput, RoutingStrategies.Tunnel, handledEventsToo: false);
        Body.AddHandler(KeyUpEvent, OnBlockedInput, RoutingStrategies.Tunnel, handledEventsToo: false);
        Body.AddHandler(TextInputEvent, OnBlockedText, RoutingStrategies.Tunnel, handledEventsToo: false);
        AddHandler(GotFocusEvent, OnGotFocus, RoutingStrategies.Bubble, handledEventsToo: true);
        Discard.Click += (_, _) => Dispatcher.UIThread.Post(KeepTheKeyboardShown);
        SaveBar.PropertyChanged += OnSaveBarChanged;
        AddHandler(KeyDownEvent, OnPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        ViewRoute.GotFocus += OnViewRouteGotFocus;
        ViewRoute.LostFocus += (_, _) => _beforeViewRoute = null;
        AddHandler(KeyDownEvent, OnRouteKeyDown, RoutingStrategies.Bubble);
    }

    // How long after the bar came or went VoiceOver may still be moving its
    // cursor; no other system's reader moves the keyboard so. A test gives its own.
    public TimeSpan ReaderMoves { get; set; } = OperatingSystem.IsMacOS() ? TimeSpan.FromSeconds(2) : TimeSpan.FromSeconds(-1);

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_frame is not null)
        {
            _frame.PropertyChanged -= OnFrameChanged;
            _frame.ProblemFocusRequested -= OnProblemFocusRequested;
            _frame.RouteOpened -= OnRouteOpened;
            _frame.RouteClosed -= OnRouteClosed;
        }

        _frame = DataContext as ManuscriptEditorViewModel;
        if (_frame is null)
        {
            return;
        }

        _frame.PageInteractions = new WindowQuestions(this);
        _frame.CopyText = text => WindowClipboard.CopyAsync(this, text);
        _frame.PropertyChanged += OnFrameChanged;
        _frame.ProblemFocusRequested += OnProblemFocusRequested;
        _frame.RouteOpened += OnRouteOpened;
        _frame.RouteClosed += OnRouteClosed;
        ShowSection();
        ShowStageClass();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);
        base.OnPropertyChanged(change);
        if (change.Property != IsVisibleProperty)
        {
            return;
        }

        if (change.GetNewValue<bool>())
        {
            Dispatcher.UIThread.Post(LandOnTheTab);
        }
        else
        {
            _focusedWhenHidden = _lastFocused;
            _barMovedAt = null;
        }
    }

    // The view made for the page's first visit is shown from the start, so
    // its arrival is its attachment, not a change of IsVisible.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Dispatcher.UIThread.Post(LandOnTheTab);
    }

    // The page host moves the keyboard after it shows the view: onto the
    // Back link, the view's first stop, when it came from the page left. The
    // selected tab takes it then (design 6), unless the Back link had it
    // when the page was left. A section's tab the host gave back that is no
    // longer the selected one (the page was left at the Overview and View
    // route showed the Route) hands the keyboard to the selected tab.
    private void LandOnTheTab()
    {
        if (!IsEffectivelyVisible || SelectedTab() is not { } selected)
        {
            return;
        }

        IInputElement? focused = Focused();
        if (ReferenceEquals(focused, BackLink) && !ReferenceEquals(_focusedWhenHidden, BackLink))
        {
            if (!FocusNewTitle(BackLink.Classes.Contains(":focus-visible")))
            {
                FocusSelectedTab(BackLink.Classes.Contains(":focus-visible"));
            }
        }
        else if (focused is TabStripItem { IsSelected: false } stale && !ReferenceEquals(stale, selected) && SectionTabs.IsVisualAncestorOf(stale))
        {
            FocusSelectedTab(stale.Classes.Contains(":focus-visible"));
        }
    }

    // The Add Manuscript page starts in its Title box, as today's Add
    // Manuscript dialog did (AddManuscriptForm.vb, Title its first stop);
    // a saved record's page starts on its tab.
    private bool FocusNewTitle(bool showFocus)
    {
        if (_frame is not { IsNewManuscript: true })
        {
            return false;
        }

        // Opened with Paste a Title Page ready (the welcome's chip,
        // TITLEPAGE): its text box, as today's dialog opened in it.
        UpdateLayout();
        Control? title = SectionHost.GetVisualDescendants().OfType<Control>()
            .FirstOrDefault(control => AutomationProperties.GetAutomationId(control) == "Manuscript.New.TitlePage.Source" && control.IsEffectivelyVisible)
            ?? SectionHost.GetVisualDescendants().OfType<Control>()
            .FirstOrDefault(control => AutomationProperties.GetAutomationId(control) == "Manuscript.Title");
        return title is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } && title.Focus(showFocus ? NavigationMethod.Tab : NavigationMethod.Unspecified);
    }

    // The page stays after a question that a click asked, on the rail, on
    // Back or on another control outside the section: the keyboard goes back
    // to the control last worked in, so typing goes on there. False when no
    // such control is shown, or when the keyboard itself went to the control
    // that asked, where it stays.
    internal bool ReturnToWork(IInputElement? asked)
    {
        if (asked is StyledElement element && element.Classes.Contains(":focus-visible")
            || (asked is not null && Within(asked) && !ReferenceEquals(asked, BackLink)))
        {
            return false;
        }

        return GiveTo(_workedIn, _workedInShown);
    }

    // The keyboard to a control of this view, if it can take it. A text box
    // takes it without a Tab's selection of all its text, so that what is
    // typed next goes on at its caret and replaces nothing.
    private bool GiveTo(IInputElement? control, bool shown) =>
        control is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } && Within(control)
        && KeyboardReturn.Give(control, shown);

    // The section shown's tab, which takes the keyboard on arrival.
    public TabStripItem? SelectedTab() =>
        SectionTabs.GetVisualDescendants().OfType<TabStripItem>().FirstOrDefault(item => item.IsSelected);

    private void OnGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (IsTakenByAReader(e))
        {
            // Back to the field, once each time the bar moves.
            _barMovedAt = null;
            Dispatcher.UIThread.Post(() =>
            {
                if (ReferenceEquals(Focused(), e.Source))
                {
                    GiveTo(_workedIn, _workedInShown);
                }
            });
            return;
        }

        _lastFocused = e.Source as IInputElement;
        if (_lastFocused is not null && !ReferenceEquals(_lastFocused, BackLink) && !(_lastFocused is Visual visual && SaveBar.IsVisualAncestorOf(visual)))
        {
            _workedIn = _lastFocused;
            _workedInShown = e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional;
        }
    }

    private void OnFrameChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ManuscriptEditorViewModel.SelectedSection):
                ShowSection();
                break;

            case nameof(ManuscriptEditorViewModel.StageClass):
                ShowStageClass();
                break;

            case nameof(ManuscriptEditorViewModel.IsSaving) when _frame is { IsSaving: false }:
                // After a save: the keyboard stays where it was if that is
                // still shown.
                Dispatcher.UIThread.Post(KeepTheKeyboardShown);
                break;
        }
    }

    private void ShowSection()
    {
        IManuscriptSection? section = _frame?.SelectedSection;
        if (section is null)
        {
            SectionHost.Content = null;
            return;
        }

        if (!_sectionViews.TryGetValue(section, out Control? view))
        {
            view = ManuscriptSectionViews.ViewFor(section);
            _sectionViews[section] = view;
        }

        SectionHost.Content = view;
    }

    // The pill's colours are its stage's (Pill.axaml), as a card's.
    private void ShowStageClass()
    {
        foreach (string old in StagePill.Classes.Where(name => name.StartsWith("stage-", StringComparison.Ordinal)).ToList())
        {
            StagePill.Classes.Remove(old);
        }

        if (_frame?.StageClass is { Length: > 0 } stage)
        {
            StagePill.Classes.Add(stage);
        }
    }

    // Save stopped on a problem: its field takes the keyboard, found by its
    // automation id, "Manuscript.<field>".
    private void OnProblemFocusRequested(object? sender, FieldProblem problem)
    {
        Control? field = SectionHost.GetVisualDescendants().OfType<Control>()
            .FirstOrDefault(control => AutomationProperties.GetAutomationId(control) == "Manuscript." + problem.Field);

        // With the keyboard there already nothing moves and the line may stand
        // from the last try: the reason is said each time, so that a refused
        // Ctrl+S never sounds like a good one (#442).
        if (field is { IsKeyboardFocusWithin: true } && WindowVoice.For(this) is { } voice)
        {
            TextBlock? line = SectionHost.GetVisualDescendants().OfType<TextBlock>()
                .FirstOrDefault(text => text.IsEffectivelyVisible && text.Text == problem.Message);
            if (line is not null)
            {
                voice.SayAgain(line);
            }
            else
            {
                voice.Say(problem.Message, AutomationLiveSetting.Assertive);
            }
        }

        field?.Focus(NavigationMethod.Tab);
    }

    // The Unsaved changes bar goes after a save or a discard, and also when
    // the text is as it was saved again.
    private void OnSaveBarChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != IsVisibleProperty)
        {
            return;
        }

        _barMovedAt = _pressActs ? null : Environment.TickCount64;
        if (!SaveBar.IsVisible)
        {
            Dispatcher.UIThread.Post(KeepTheKeyboardShown);
        }
    }

    // Whether a screen reader took the keyboard, not the person. As the bar
    // comes or goes, Avalonia 12.1.6 tells macOS of every control of the page in
    // no order, and VoiceOver goes to the first it is given and takes the
    // keyboard with it: to the Back link after the first letter of a change,
    // where the next Space would leave the page, and to another button after a
    // save (heard on 2026-12-26). Neither a key nor a click moved it then.
    private bool IsTakenByAReader(FocusChangedEventArgs e) =>
        _barMovedAt is { } moved && Environment.TickCount64 - moved <= ReaderMoves.TotalMilliseconds
        && e.NavigationMethod == NavigationMethod.Unspecified
        && _workedIn is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } worked && Within(worked) && !ReferenceEquals(e.Source, worked)
        && (e.OldFocusedElement is not { } old || Within(old));

    // A press that acts (a button, Tab, Enter, Esc) may move the keyboard by the
    // page's own code: what follows it is no reader's. Typing, a save and a
    // discard move it nowhere.
    private void OnPressed(object? sender, RoutedEventArgs e)
    {
        bool inTheBar = e.Source is Visual pressed && SaveBar.IsVisualAncestorOf(pressed);
        _pressActs = !inTheBar && e is not KeyEventArgs { Key: not (Key.Tab or Key.Enter or Key.Escape or Key.Space) }
            && !(e is KeyEventArgs { Key: Key.Space } && e.Source is TextBox);
        if (_pressActs)
        {
            _barMovedAt = null;
        }
    }

    // The control that had the keyboard went out of sight or off (the bar's
    // buttons with a save or a discard): Avalonia gives the keyboard to
    // nothing. It goes back to that control if it is there again (Save, after
    // a save that failed), else to the control last worked in, else to the
    // selected tab (design 6).
    private void KeepTheKeyboardShown()
    {
        if (!IsEffectivelyVisible)
        {
            return;
        }

        IInputElement? focused = Focused();
        bool lost = focused is null
            ? _lastFocused is not null && Within(_lastFocused)
            : Within(focused) && !focused.IsEffectivelyVisible;
        if (lost && !GiveTo(_lastFocused, shown: true) && !GiveTo(_workedIn, _workedInShown))
        {
            FocusSelectedTab(showFocus: true);
        }
    }

    private void FocusSelectedTab(bool showFocus)
    {
        UpdateLayout();
        SelectedTab()?.Focus(showFocus ? NavigationMethod.Tab : NavigationMethod.Unspecified);
    }

    private void OnBlockedInput(object? sender, KeyEventArgs e)
    {
        if (_frame is { IsInputBlocked: true })
        {
            e.Handled = true;
        }
    }

    private void OnBlockedText(object? sender, TextInputEventArgs e)
    {
        if (_frame is { IsInputBlocked: true })
        {
            e.Handled = true;
        }
    }

    // == The header's View Route (#435, build 20, SMALLGAPS) ==
    // A press gives the button the keyboard before it is clicked, so the
    // control worked in until then is kept here, before OnGotFocus takes the
    // button for it; reached by a key, the button itself is the place to
    // come back to.
    private void OnViewRouteGotFocus(object? sender, FocusChangedEventArgs e) =>
        (_beforeViewRoute, _beforeViewRouteShown) = e.NavigationMethod == NavigationMethod.Pointer ? (_workedIn, _workedInShown) : (null, false);

    // The Route shown from its top with the keyboard on its tab, as the
    // card's View route opens it.
    private void OnRouteOpened(object? sender, EventArgs e)
    {
        bool shown = ViewRoute.Classes.Contains(":focus-visible");
        if (_beforeViewRoute is { } before)
        {
            (_routeReturn, _routeReturnShown) = (before, _beforeViewRouteShown);
        }
        else
        {
            (_routeReturn, _routeReturnShown) = (ViewRoute, shown);
        }

        _beforeViewRoute = null;
        _routeReturnOffset = SectionScroll.Offset;
        SectionScroll.Offset = default;
        FocusSelectedTab(shown);
    }

    // Back on the manuscript where it was: the section scrolled as far as
    // before, and the keyboard on the control that had it, or on the button
    // when that control is gone. A text box is focused without a Tab's
    // selection of all its text, so typing goes on at its caret.
    private void OnRouteClosed(object? sender, EventArgs e)
    {
        UpdateLayout();
        IInputElement place = _routeReturn is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } kept && Within(kept) ? kept : ViewRoute;
        _routeReturn = null;
        KeyboardReturn.Give(place, _routeReturnShown);
        SectionScroll.Offset = _routeReturnOffset;
    }

    // Esc nothing on the page took closes the Route the button opened, as it
    // closed today's Route window.
    private void OnRouteKeyDown(object? sender, KeyEventArgs e)
    {
        if (e is { Handled: false, Key: Key.Escape, KeyModifiers: KeyModifiers.None } && _frame?.CloseRouteOnEsc() == true)
        {
            e.Handled = true;
        }
    }

    private IInputElement? Focused() => TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();

    private bool Within(IInputElement element) => element is Visual visual && (ReferenceEquals(this, visual) || this.IsVisualAncestorOf(visual));
}
