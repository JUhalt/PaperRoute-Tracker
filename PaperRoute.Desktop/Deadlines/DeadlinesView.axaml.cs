using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.Deadlines;

namespace PaperRoute.Desktop.Deadlines;

// The Deadlines page's view. The list keeps one tab stop that roves among
// its rows and the Done line, as DeadlineList.vb's did (:64-75, 700-793):
//   Up, Down      the row above or below, past the Done line, stopping at either end
//   Left, Right   the stop before or after, the Done line too, wrapping
//   Home, End     the first or last stop
//   Enter         a row's first action (the Done line's link presses itself)
//   Space         Done, on a row that has it
// The menu key and Shift+F10 open a row's menu (DeadlineRowView). When the
// list is filled again the keyboard stays on the same row by its place,
// when it was in the list; the date choices take it as they open and give it
// back to their row as they close.
public partial class DeadlinesView : UserControl
{
    private DeadlinesViewModel? _page;
    private bool _keyboardWasInList;

    public DeadlinesView()
    {
        InitializeComponent();
        EntriesList.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Bubble);
        EntriesList.AddHandler(GotFocusEvent, OnListGotFocus, RoutingStrategies.Bubble);
        DataContextChanged += (_, _) => Attach(DataContext as DeadlinesViewModel);
        DetachedFromVisualTree += (_, _) => Attach(null);
        AttachedToVisualTree += (_, _) => Attach(DataContext as DeadlinesViewModel);
        AttachedToVisualTree += (_, _) => GiveLauncher();
    }

    // The control a stop is drawn as: a row, or the Done line's link.
    public Control? StopControl(DeadlineEntryViewModel? stop)
    {
        if (stop is null || EntriesList.ContainerFromItem(stop) is not Control container)
        {
            return null;
        }

        return stop switch
        {
            DeadlineRowViewModel => container.GetVisualDescendants().OfType<DeadlineRowView>().FirstOrDefault(),
            DeadlineDoneLineViewModel => container.GetVisualDescendants().OfType<Button>().FirstOrDefault(button => button.Name == "DoneLink"),
            _ => null,
        };
    }

    // The keyboard onto a stop, made the current one, scrolled into sight.
    public bool FocusStop(DeadlineEntryViewModel? stop)
    {
        if (_page is null || stop is null)
        {
            return false;
        }

        _page.MakeCurrent(stop);
        EntriesList.UpdateLayout();
        if (StopControl(stop) is not { } control)
        {
            return false;
        }

        bool focused = control.Focus(NavigationMethod.Directional);
        control.BringIntoView();
        return focused;
    }

    private void Attach(DeadlinesViewModel? page)
    {
        if (ReferenceEquals(page, _page))
        {
            return;
        }

        if (_page is not null)
        {
            _page.VisitStarted -= OnVisitStarted;
            _page.Refilling -= OnRefilling;
            _page.PropertyChanged -= OnPageChanged;
            _page.PostponeOpened -= OnPostponeOpened;
            _page.PostponeClosed -= OnPostponeClosed;
            DetachReminders(_page);
        }

        _page = page;
        if (_page is not null)
        {
            _page.VisitStarted += OnVisitStarted;
            _page.Refilling += OnRefilling;
            _page.PropertyChanged += OnPageChanged;
            _page.PostponeOpened += OnPostponeOpened;
            _page.PostponeClosed += OnPostponeClosed;
            AttachReminders(_page);
        }
    }

    private void OnVisitStarted(object? sender, EventArgs e) => ListScroller.Offset = default;

    private void OnRefilling(object? sender, EventArgs e) => _keyboardWasInList = KeyboardIsInList();

    private void OnPageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(DeadlinesViewModel.Entries) || !_keyboardWasInList)
        {
            return;
        }

        _keyboardWasInList = false;
        Dispatcher.UIThread.Post(
            () =>
            {
                if (_page is not null && (KeyboardIsInList() || FocusedElement() is null || !IsAttached(FocusedElement())))
                {
                    FocusStop(_page.Current);
                }
            },
            DispatcherPriority.Loaded);
    }

    private void OnPostponeOpened(object? sender, DeadlineRowViewModel row) =>
        Dispatcher.UIThread.Post(
            () =>
            {
                EntriesList.UpdateLayout();
                if (StopControl(row) is DeadlineRowView view && view.FindDescendantOfType<DeadlinePostponeView>() is { } choices)
                {
                    choices.FirstFocus.Focus(NavigationMethod.Directional);
                    choices.BringIntoView();
                }
            },
            DispatcherPriority.Loaded);

    // The keyboard goes back to the row when it was in the choices, or nowhere.
    private void OnPostponeClosed(object? sender, DeadlineRowViewModel row) =>
        Dispatcher.UIThread.Post(
            () =>
            {
                object? focused = FocusedElement();
                if (_page is not null && (focused is null || !IsAttached(focused) || KeyboardIsInList()))
                {
                    FocusStop(_page.Rows.FirstOrDefault(candidate => candidate.Key == row.Key) ?? _page.Current);
                }
            },
            DispatcherPriority.Loaded);

    private void OnListGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (_page is not null && StopOf(e.Source) is { } stop)
        {
            _page.MakeCurrent(stop);
        }
    }

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || _page is null || StopOf(e.Source) is not { } stop)
        {
            return;
        }

        if (e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Up or Key.Down:
                e.Handled = true;
                FocusStop(_page.NextRow(stop, e.Key == Key.Down));
                break;
            case Key.Left or Key.Right:
                e.Handled = true;
                FocusStop(_page.NextStop(stop, e.Key == Key.Right));
                break;
            case Key.Home:
                e.Handled = true;
                FocusStop(_page.FirstStop);
                break;
            case Key.End:
                e.Handled = true;
                FocusStop(_page.LastStop);
                break;
            case Key.Enter when stop is DeadlineRowViewModel row:
                e.Handled = true;
                if (row.Primary is { } primary && primary.RunCommand.CanExecute(null))
                {
                    primary.RunCommand.Execute(null);
                }

                break;
            case Key.Space when stop is DeadlineRowViewModel row:
                e.Handled = true;
                if (row.DoneAction is { } done && done.RunCommand.CanExecute(null))
                {
                    done.RunCommand.Execute(null);
                }

                break;
            default:
                break;
        }
    }

    // The stop a control is: a row itself, or the Done line's link.
    private static DeadlineEntryViewModel? StopOf(object? source) => source switch
    {
        DeadlineRowView { DataContext: DeadlineRowViewModel row } => row,
        Button { Name: "DoneLink", DataContext: DeadlineDoneLineViewModel line } => line,
        _ => null,
    };

    private object? FocusedElement() => TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();

    private static bool IsAttached(object? element) => element is Visual visual && visual.IsAttachedToVisualTree();

    private bool KeyboardIsInList() =>
        FocusedElement() is Visual visual && (ReferenceEquals(visual, EntriesList) || EntriesList.IsVisualAncestorOf(visual));
}
