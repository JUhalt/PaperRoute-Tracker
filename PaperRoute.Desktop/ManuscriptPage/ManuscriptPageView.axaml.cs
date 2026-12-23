using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.ManuscriptPage;

namespace PaperRoute.Desktop.ManuscriptPage;

// The manuscript page's view (ManuscriptPageView.axaml). Besides its
// bindings it gives the frame its window's question (WindowQuestions) and
// clipboard, shows the selected section's view (one made per section and
// kept, ManuscriptSectionViews), sets the stage pill's class, drops input to
// the section while IsInputBlocked, and moves the keyboard as the design's
// focus order says (6): into the page onto the selected tab, to the field
// whose problem stopped Save, to the selected tab when a save or a discard
// hides the control that had it.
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
    // but the Back link, and whether it showed the keyboard's ring.
    private IInputElement? _workedIn;
    private bool _workedInShown;

    public ManuscriptPageView()
    {
        InitializeComponent();
        Body.AddHandler(KeyDownEvent, OnBlockedInput, RoutingStrategies.Tunnel, handledEventsToo: false);
        Body.AddHandler(KeyUpEvent, OnBlockedInput, RoutingStrategies.Tunnel, handledEventsToo: false);
        Body.AddHandler(TextInputEvent, OnBlockedText, RoutingStrategies.Tunnel, handledEventsToo: false);
        AddHandler(GotFocusEvent, OnGotFocus, RoutingStrategies.Bubble, handledEventsToo: true);
        Discard.Click += (_, _) => Dispatcher.UIThread.Post(KeepTheKeyboardShown);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_frame is not null)
        {
            _frame.PropertyChanged -= OnFrameChanged;
            _frame.ProblemFocusRequested -= OnProblemFocusRequested;
        }

        _frame = DataContext as ManuscriptEditorViewModel;
        if (_frame is null)
        {
            return;
        }

        _frame.PageInteractions = new WindowQuestions(this);
        _frame.CopyText = CopyTextAsync;
        _frame.PropertyChanged += OnFrameChanged;
        _frame.ProblemFocusRequested += OnProblemFocusRequested;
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
            || (asked is not null && Within(asked) && !ReferenceEquals(asked, BackLink))
            || _workedIn is not { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } worked
            || !Within(worked))
        {
            return false;
        }

        return worked.Focus(_workedInShown ? NavigationMethod.Tab : NavigationMethod.Unspecified);
    }

    // The section shown's tab, which takes the keyboard on arrival.
    public TabStripItem? SelectedTab() =>
        SectionTabs.GetVisualDescendants().OfType<TabStripItem>().FirstOrDefault(item => item.IsSelected);

    private void OnGotFocus(object? sender, FocusChangedEventArgs e)
    {
        _lastFocused = e.Source as IInputElement;
        if (_lastFocused is not null && !ReferenceEquals(_lastFocused, BackLink))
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
                // still shown, else the selected tab takes it (design 6).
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
        field?.Focus(NavigationMethod.Tab);
    }

    // The control that had the keyboard went out of sight (the bar hides
    // after a save or a discard): Avalonia gives the keyboard to nothing,
    // so the selected tab takes it (design 6).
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
        if (lost)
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

    private async Task<bool> CopyTextAsync(string text)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return false;
        }

        try
        {
            await clipboard.SetTextAsync(text);
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.Runtime.InteropServices.ExternalException or TimeoutException)
        {
            return false;
        }
    }

    private IInputElement? Focused() => TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();

    private bool Within(IInputElement element) => element is Visual visual && (ReferenceEquals(this, visual) || this.IsVisualAncestorOf(visual));
}
