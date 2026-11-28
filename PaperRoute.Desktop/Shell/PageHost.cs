using System.Collections.Specialized;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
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
    private void ShowThePage(IPage? left)
    {
        if (Page is not { } page)
        {
            return;
        }

        if (left is not null && !ReferenceEquals(left, page) && Keeps is { } keeps && !keeps(left))
        {
            foreach (Control dropped in Children.Where(child => ReferenceEquals(child.DataContext, left)).ToList())
            {
                Children.Remove(dropped);
            }
        }

        if (!Children.Any(child => ReferenceEquals(child.DataContext, page)) && PageViews.ViewFor(page) is { } made)
        {
            Children.Add(made);
        }

        foreach (Control child in Children)
        {
            child.IsVisible = ReferenceEquals(child.DataContext, page);
        }
    }
}
