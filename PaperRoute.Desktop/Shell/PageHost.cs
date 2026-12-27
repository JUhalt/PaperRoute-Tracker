using System.Collections.Specialized;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Shared;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Shell;

// The page host (shell design 2.1 and 6; B6a, B6b): the part of the window
// that shows the current page, to the right of the rail and above the notice
// strip. It is the window's Main landmark, named by the page it shows
// (IPage.Title), as today's page area is the one place the pages appear
// (Form1.Shell.vb:12-18). The Board's view is declared inside it in
// MainWindow.axaml, so the Board's tests and the measurement still find it
// by name.
//
// Each page's view is the child whose data context is that page: the
// Board's declared one, or one PageViews makes the first time the page is
// shown. The page shown has its view visible and every other child is
// hidden, never dropped, while its page is kept (Keeps), so a kept page
// comes back as it was left (3.1 row 16); a page made afresh on each visit
// (Settings) has its view dropped when it is left. A hidden view is not in
// the automation tree and holds no Tab stop. The switch is a cut (3.1 row
// 24): a later cross-fade (#162) can wrap the change of IsVisible.
//
// The host keeps the focus rules of a switch (shell design 3.2, B8; today's
// SwitchPage, Form1.Shell.vb:577-774): if the page left had the keyboard,
// the page shown takes it, on the control that had it when that page was
// last left, else on its first stop, else (a page with no stop) on the
// rail; a switch made with the keyboard elsewhere, on the rail, leaves it
// there, unless it is still where the last switch put it (see _landed).
// The menus and popups placed on a page's controls (those with a placement
// target) close when it is hidden.
public sealed class PageHost : Panel
{
    public static readonly StyledProperty<IPage?> PageProperty =
        AvaloniaProperty.Register<PageHost, IPage?>(nameof(Page));

    public PageHost()
    {
        AutomationProperties.SetLandmarkType(this, AutomationLandmarkType.Main);
    }

    // The page shown, whose title names the host.
    public IPage? Page
    {
        get => GetValue(PageProperty);
        set => SetValue(PageProperty, value);
    }

    // Whether a page's view is kept while the page is hidden; every view is
    // kept until the window sets this (from ShellViewModel.Keeps).
    public Func<IPage, bool>? Keeps { get; set; }

    // The control that takes the keyboard when the page arrived at has no
    // stop of its own (shell design 3.2): the rail's page stop, which the
    // window gives.
    public Func<IInputElement?>? RailStop { get; set; }

    // The popups open now whose placement target is a control of the window,
    // which the window keeps; those of a page close when it is hidden. A
    // popup with no placement target (none exists yet) is not among them.
    public IReadOnlyCollection<Popup>? OpenPopups { get; set; }

    // The rail's item an arrow key moved the keyboard to as it opens the item's
    // page: a screen reader says the page's name with the item. For the next
    // switch alone.
    public IInputElement? NamesThePage { get; set; }

    // Per kept view, the control that had the keyboard when it was hidden,
    // given back once when the view is shown again.
    private readonly Dictionary<Control, IInputElement> _remembered = new(ReferenceEqualityComparer.Instance);

    // Where the last switch put the keyboard, for as long as it stays there:
    // any other control taking the keyboard clears it (OnFocusMoved). A
    // switch made with the keyboard still there gives back the control the
    // page shown had when it was left, as today's boardFocusLanded lets the
    // Board take its control back (Form1.Shell.vb:697, 744-755), or, for a
    // page with no stop, moves it to the rail's new stop, today's resting
    // place for both pages (the window's first stop). It never sends the
    // keyboard into a page's first stop, which today takes it only from the
    // page left (Form1.Shell.vb:649).
    private IInputElement? _landed;

    // The window whose focus moves clear _landed.
    private TopLevel? _topLevel;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(GotFocusEvent, OnFocusMoved, handledEventsToo: true);
        if (_topLevel is not null)
        {
            // Follows the keyboard from now on (ShowThePage asks it).
            _ = KeyboardReturn.Of(_topLevel);
            _ = ReaderKeyboard.Of(_topLevel);
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _topLevel?.RemoveHandler(GotFocusEvent, OnFocusMoved);
        _topLevel = null;
        _landed = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnFocusMoved(object? sender, RoutedEventArgs e)
    {
        if (!ReferenceEquals(e.Source, _landed))
        {
            _landed = null;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);
        base.OnPropertyChanged(change);
        if (change.Property == PageProperty)
        {
            string? before = AutomationProperties.GetName(this);
            if (Page is { } page)
            {
                AutomationProperties.SetName(this, page.Title);
            }
            else
            {
                ClearValue(AutomationProperties.NameProperty);
            }

            // Avalonia tells no screen reader of a new name by itself, and
            // Orca kept the first page's (#442).
            ControlAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, before, AutomationProperties.GetName(this));
            ShowThePage(change.GetOldValue<IPage?>());
        }
    }

    // A declared view's data context comes from a binding, which may resolve
    // after the page does: the host looks again when it changes.
    protected override void ChildrenChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.ChildrenChanged(sender, e);
        foreach (Control child in e.OldItems?.OfType<Control>() ?? [])
        {
            child.DataContextChanged -= OnChildDataContextChanged;
        }

        foreach (Control child in e.NewItems?.OfType<Control>() ?? [])
        {
            child.DataContextChanged += OnChildDataContextChanged;
        }
    }

    private void OnChildDataContextChanged(object? sender, EventArgs e) => ShowThePage(left: null);

    // Shows the page's view, making it if the page has none yet, and hides
    // every other; the view of the page left goes if its page is not kept.
    // With no page (a window with no shell) the children stay as declared.
    //
    // On a switch, the menus and popups of the views going out of sight close
    // first, and the keyboard moves (shell design 3.2) before they are
    // hidden: Avalonia takes the keyboard from a control as it is hidden and
    // gives it to nothing, so it would otherwise be lost, as today it went by
    // way of the window's first stop until #276.
    private void ShowThePage(IPage? left)
    {
        if (Page is not { } page)
        {
            return;
        }

        bool switched = left is not null && !ReferenceEquals(left, page);
        IInputElement? focused = switched ? TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() : null;
        bool showsFocus = focused is null || ShowsFocus(focused);
        if (switched && focused is null && TopLevel.GetTopLevel(this) is { } window && KeyboardReturn.Of(window) is { Last: { } last } keyboard)
        {
            // Left by an answer to the page's question: on macOS nothing has the
            // keyboard yet, so what had it before the question counts.
            (focused, showsFocus) = (last, keyboard.LastShown);
        }

        bool held = false;
        bool landed = false;
        if (switched)
        {
            List<Control> leaving = [.. Children.Where(child => child.IsVisible && !ReferenceEquals(child.DataContext, page))];
            Control? holder = leaving.FirstOrDefault(view => Within(view, focused));
            if (holder is not null)
            {
                _remembered[holder] = focused!;
            }

            // Before the first key or click of a start nothing has the keyboard.
            // The page takes it then too, or what is typed next goes nowhere (#629).
            held = holder is not null || focused is null;
            landed = !held && focused is not null && ReferenceEquals(focused, _landed);
            foreach (Control view in leaving)
            {
                ClosePopupsOf(view);
            }
        }

        Control? shown = Children.FirstOrDefault(child => ReferenceEquals(child.DataContext, page));
        if (shown is null && PageViews.ViewFor(page) is { } made)
        {
            Children.Add(made);
            shown = made;
        }

        if (shown is not null)
        {
            shown.IsVisible = true;
        }

        if (switched)
        {
            // Which page opened, each time: the keyboard may stay on the rail,
            // or land on a tab that is the same for every manuscript (#442).
            // Not when the keyboard's own step has just said it (#629).
            if (focused is null || !ReferenceEquals(focused, NamesThePage))
            {
                WindowVoice.For(this)?.Say(() => page.OpenedText);
            }

            NamesThePage = null;
            IInputElement? back = shown is not null && _remembered.Remove(shown, out IInputElement? remembered) ? remembered : null;
            if ((held || landed) && MoveTheKeyboard(shown, back, intoThePage: held, showsFocus))
            {
                _landed = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
            }
            else if (!landed)
            {
                _landed = null;
            }
        }

        bool dropLeft = switched && Keeps is { } keeps && !keeps(left!);
        foreach (Control child in Children.ToList())
        {
            if (ReferenceEquals(child, shown))
            {
                continue;
            }

            if (dropLeft && ReferenceEquals(child.DataContext, left))
            {
                Children.Remove(child);
                _remembered.Remove(child);
            }
            else
            {
                child.IsVisible = false;
            }
        }
    }

    // The keyboard to the page shown, which the page left had (shell design
    // 3.2; Form1.Shell.vb SwitchPage, :644-651): to the control of the page
    // shown that had it when the page was last left, if it can still take it
    // (today the Board's ReturnFocusToBoard, #213); else, where that control
    // is gone, to the place the page's view names (IKeyboardReturn, a Stage
    // panel whose step changed meanwhile); else to the page's first
    // stop (FocusPageShown); else, for a page with no stop, to the rail
    // (RailStop). With the keyboard not in the page left but still where the
    // last switch put it (not intoThePage), a page's first stop does not take
    // it, and it stays. Returns whether the keyboard moved.
    private bool MoveTheKeyboard(Control? shown, IInputElement? back, bool intoThePage, bool showsFocus)
    {
        IInputElement? target = null;
        if (shown is not null)
        {
            // A view shown for the first time has not been laid out, and its
            // templated parts are made by the layout. No test reaches this
            // yet: the stand-ins have no stop, and the test pages' views are
            // laid out before the window shows; the first page with stops
            // that PageViews makes brings the test.
            UpdateLayout();
            if (back is not null && Within(shown, back) && back.Focusable && back.IsEffectivelyEnabled && back.IsEffectivelyVisible)
            {
                target = back;
            }
            else if (back is not null && shown is IKeyboardReturn { KeyboardPlace: { } place })
            {
                target = place;
            }
            else if (FocusManager.FindFirstFocusableElement(shown) is { } first)
            {
                if (!intoThePage)
                {
                    return false;
                }

                target = first;
            }
        }

        target ??= RailStop?.Invoke();
        return target is not null && target.Focus(showsFocus ? NavigationMethod.Tab : NavigationMethod.Unspecified);
    }

    // Closes the menus and popups placed on a control of the view, or inside
    // it: they belong to its page (the GNOME pass of 2026-11-28 saw a card's
    // menu stay drawn over the next page).
    private void ClosePopupsOf(Control view)
    {
        foreach (Popup popup in (OpenPopups ?? []).Where(popup => Within(view, popup.PlacementTarget)).ToList())
        {
            popup.IsOpen = false;
        }
    }

    // Whether a control belongs to a page that is out of sight. What changes
    // there is part of the page when it is shown, not news: opening a second
    // manuscript said "Linked to ... in the Journal Library" too (#629).
    public static bool IsOutOfSight(Visual control)
    {
        ArgumentNullException.ThrowIfNull(control);
        Visual? view = control.GetSelfAndVisualAncestors().FirstOrDefault(part => part.GetVisualParent() is PageHost);
        return view is { IsVisible: false };
    }

    private static bool Within(Control view, object? element) =>
        element is Visual visual && (ReferenceEquals(view, visual) || view.IsVisualAncestorOf(visual));

    // Whether the control that had the keyboard showed it (a keyboard user's
    // focus ring), so that the control it goes to shows it too.
    private static bool ShowsFocus(IInputElement? focused) =>
        focused is StyledElement element && element.Classes.Contains(":focus-visible");
}
