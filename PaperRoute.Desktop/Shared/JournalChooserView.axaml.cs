using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Shared;

namespace PaperRoute.Desktop.Shared;

// The Journal Library chooser's view (JournalChooserView.axaml), its data
// context the chooser (JournalChooserViewModel). It works by keyboard alone:
// opening puts the keyboard on the search (or, over an empty library, on the
// form's first field); Down from the search moves into the list, Enter on
// the search or the list chooses the journal selected, and a double-click
// does too (a second press, not the DoubleTapped gesture, which the library
// save's wait cannot hold); Enter in the form adds; Esc in the form goes back to the list
// (or closes the chooser over an empty library), and Esc in the list closes
// it. When it closes, the keyboard goes back to Opener, the button that
// opened it. A problem that stops Add takes the keyboard to its field.
public partial class JournalChooserView : UserControl
{
    // The button the keyboard goes back to when the chooser closes.
    public static readonly StyledProperty<Control?> OpenerProperty =
        AvaloniaProperty.Register<JournalChooserView, Control?>(nameof(Opener));

    private JournalChooserViewModel? _chooser;

    public JournalChooserView()
    {
        InitializeComponent();
        SearchBox.AddHandler(KeyDownEvent, OnSearchKeyDown, RoutingStrategies.Tunnel);
        JournalList.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Tunnel);
        JournalList.AddHandler(PointerPressedEvent, OnListPointerPressed, RoutingStrategies.Tunnel);
        AddPart.AddHandler(KeyDownEvent, OnFormKeyDown, RoutingStrategies.Tunnel);
        ListPart.AddHandler(KeyDownEvent, OnListPartKeyDown, RoutingStrategies.Bubble);
    }

    public Control? Opener
    {
        get => GetValue(OpenerProperty);
        set => SetValue(OpenerProperty, value);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_chooser is not null)
        {
            _chooser.PropertyChanged -= OnChooserChanged;
            _chooser.Closed -= OnClosed;
            _chooser.ProblemFocusRequested -= OnProblemFocusRequested;
        }

        _chooser = DataContext as JournalChooserViewModel;
        if (_chooser is not null)
        {
            _chooser.PropertyChanged += OnChooserChanged;
            _chooser.Closed += OnClosed;
            _chooser.ProblemFocusRequested += OnProblemFocusRequested;
        }
    }

    private void OnChooserChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(JournalChooserViewModel.IsOpen) when _chooser is { IsOpen: true }:
            case nameof(JournalChooserViewModel.IsAdding) when _chooser is { IsOpen: true }:
                Dispatcher.UIThread.Post(FocusFirstField);
                break;
        }
    }

    // The search, or the form's first field while the form shows.
    private void FocusFirstField()
    {
        if (_chooser is not { IsOpen: true } chooser)
        {
            return;
        }

        UpdateLayout();
        (chooser.IsAdding ? NewName : (Control)SearchBox).Focus(NavigationMethod.Tab);
    }

    private void OnClosed(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (Opener is { IsEffectivelyVisible: true } opener)
            {
                opener.Focus(NavigationMethod.Tab);
            }
        });

    private void OnProblemFocusRequested(object? sender, FieldProblem problem)
    {
        (Control field, string line) = problem.Field switch
        {
            JournalChooserViewModel.IssnsField => (NewIssns, "IssnsProblem"),
            JournalChooserViewModel.PortalField => (NewPortal, "PortalProblem"),
            _ => ((Control)NewName, "NameProblem"),
        };
        StoppedSave.Show(this, field, line);
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down when JournalList.ItemCount > 0:
                if (JournalList.SelectedIndex < 0)
                {
                    JournalList.SelectedIndex = 0;
                }

                JournalList.UpdateLayout();
                (JournalList.ContainerFromIndex(JournalList.SelectedIndex) ?? (Control)JournalList).Focus(NavigationMethod.Directional);
                e.Handled = true;
                break;

            case Key.Enter:
                Choose();
                e.Handled = true;
                break;
        }
    }

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Choose();
            e.Handled = true;
        }
    }

    // The second press of a double-click on a row: the first selected it.
    private void OnListPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount == 2 && e.GetCurrentPoint(JournalList).Properties.IsLeftButtonPressed)
        {
            Choose();
            e.Handled = true;
        }
    }

    private void OnListPartKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _chooser is not null)
        {
            _chooser.CloseCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnFormKeyDown(object? sender, KeyEventArgs e)
    {
        if (_chooser is null)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Enter when e.Source is TextBox:
                _chooser.AddCommand.Execute(null);
                e.Handled = true;
                break;

            case Key.Escape:
                _chooser.CancelAddingCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    private void Choose()
    {
        if (_chooser?.ChooseCommand is { } choose && choose.CanExecute(null))
        {
            choose.Execute(null);
        }
    }
}
