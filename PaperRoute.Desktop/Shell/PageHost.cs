using System.Collections.Specialized;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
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
// there. The menus and popups of a page close when it is hidden.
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

    // The popups open now on controls of the window, which the window keeps;
    // those of a page close when it is hidden.
    public IReadOnlyCollection<Popup>? OpenPopups { get; set; }

    // Per kept view, the control that had the keyboard when it was hidden,
    // given back once when the view is shown again.
    private readonly Dictionary<Control, IInputElement> _remembered = new(ReferenceEqualityComparer.Instance);

    // Where the last switch put the keyboard: still there at the next switch,
    // it counts as the page's (today's boardFocusLanded, Form1.Shell.vb:697,
    // 753), so a page with no stop, whose keyboard went to the rail, is
    // left as a page that had the keyboard.
    private IInputElement? _landed;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);
        base.OnPropertyChanged(change);
        if (change.Property == PageProperty)
        {
            if (Page is { } page)
            {
                AutomationProperties.SetName(this, page.Title);
            }
            else
            {
                ClearValue(AutomationProperties.NameProperty);
            }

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
        bool held = false;
        if (switched)
        {
            List<Control> leaving = [.. Children.Where(child => child.IsVisible && !ReferenceEquals(child.DataContext, page))];
            Control? holder = leaving.FirstOrDefault(view => Within(view, focused));
            if (holder is not null)
            {
                _remembered[holder] = focused!;
            }

            held = holder is not null || (focused is not null && ReferenceEquals(focused, _landed));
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
            IInputElement? back = shown is not null && _remembered.Remove(shown, out IInputElement? remembered) ? remembered : null;
            _landed = held ? MoveTheKeyboard(shown, back, ShowsFocus(focused)) : null;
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
    // (today the Board's ReturnFocusToBoard, #213); else to the page's first
    // stop (FocusPageShown); else, for a page with no stop, to the rail
    // (RailStop). Returns where the keyboard went.
    private IInputElement? MoveTheKeyboard(Control? shown, IInputElement? back, bool showsFocus)
    {
        IInputElement? target = null;
        if (shown is not null)
        {
            // A view shown for the first time has not been laid out, and its
            // templated parts are made by the layout.
            UpdateLayout();
            target = back is not null && Within(shown, back) && back.Focusable && back.IsEffectivelyEnabled && back.IsEffectivelyVisible
                ? back
                : FocusManager.FindFirstFocusableElement(shown);
        }

        target ??= RailStop?.Invoke();
        if (target is null)
        {
            return null;
        }

        target.Focus(showsFocus ? NavigationMethod.Tab : NavigationMethod.Unspecified);
        return TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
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

    private static bool Within(Control view, object? element) =>
        element is Visual visual && (ReferenceEquals(view, visual) || view.IsVisualAncestorOf(visual));

    // Whether the control that had the keyboard showed it (a keyboard user's
    // focus ring), so that the control it goes to shows it too.
    private static bool ShowsFocus(IInputElement? focused) =>
        focused is StyledElement element && element.Classes.Contains(":focus-visible");
}
