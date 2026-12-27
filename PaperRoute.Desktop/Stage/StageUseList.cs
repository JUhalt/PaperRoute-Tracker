using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Stage;

// The list of a Stage panel's rows, each with its Use box (build 7's design,
// 6.4): a list box, virtualized and one stop of the Tab key; the arrows move
// along it, Space checks or clears the row, and a click on the box or its
// text does too. A row that cannot be used is reached and read like the
// others, with its reason; only its box is off. Enter is left to the panel.
// A screen reader is told each row as a check box, as the report's list is
// (Reports/ReportChoiceList).
public sealed class StageUseList : ListBox
{
    public StageUseList()
    {
        AddHandler(KeyDownEvent, OnRowKeyDown, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnRowPressed, RoutingStrategies.Tunnel);
    }

    protected override Type StyleKeyOverride => typeof(ListBox);

    // A row's control, for the keyboard: the row becomes the selected one,
    // scrolled into the list's sight and so made. Null when the list does not
    // hold it.
    public Control? RowControl(UseRow row)
    {
        int index = ItemsView.IndexOf(row);
        if (index < 0)
        {
            return null;
        }

        SelectedIndex = index;
        ScrollIntoView(index);
        UpdateLayout();
        return ContainerFromIndex(index);
    }

    protected override bool NeedsContainerOverride(object? item, int index, out object? recycleKey) =>
        NeedsContainer<StageUseItem>(item, out recycleKey);

    protected override Control CreateContainerForItemOverride(object? item, int index, object? recycleKey) => new StageUseItem();

    // A list box takes Enter to select a row; here Enter is the panel's.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!IsPanelsEnter(e))
        {
            base.OnKeyDown(e);
        }
    }

    internal static bool IsPanelsEnter(KeyEventArgs e) => e is { Key: Key.Enter, KeyModifiers: KeyModifiers.None };

    private static StageUseItem? ItemOf(object? source) => (source as Visual)?.FindAncestorOfType<StageUseItem>(includeSelf: true);

    private void OnRowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.None && ItemOf(e.Source) is { } item)
        {
            item.Toggle();
            e.Handled = true;
        }
    }

    // The box takes the press, so the row it is in is selected here.
    private void OnRowPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ItemOf(e.Source) is { DataContext: UseRow row })
        {
            SelectedItem = row;
        }
    }
}

// One row: a list box item that knows whether its row is checked, for the
// peer below.
public sealed class StageUseItem : ListBoxItem
{
    public static readonly DirectProperty<StageUseItem, bool> IsCheckedProperty =
        AvaloniaProperty.RegisterDirect<StageUseItem, bool>(nameof(IsChecked), item => item.IsChecked);

    private UseRow? _row;
    private bool _isChecked;

    public bool IsChecked
    {
        get => _isChecked;
        private set => SetAndRaise(IsCheckedProperty, ref _isChecked, value);
    }

    protected override Type StyleKeyOverride => typeof(ListBoxItem);

    // Space, or a screen reader's own press. A row that cannot be used
    // refuses (UseRow.IsChecked).
    internal void Toggle()
    {
        if (_row is { } row)
        {
            row.IsChecked = !row.IsChecked;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!StageUseList.IsPanelsEnter(e))
        {
            base.OnKeyDown(e);
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new StageUseAutomationPeer(this);

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_row is not null)
        {
            _row.PropertyChanged -= OnRowChanged;
        }

        _row = DataContext as UseRow;
        if (_row is not null)
        {
            _row.PropertyChanged += OnRowChanged;
        }

        ReadRow();
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e) => ReadRow();

    // Its name is the row's text and facts; its help text, why it cannot be
    // used, or its status.
    private void ReadRow()
    {
        IsChecked = _row?.IsChecked ?? false;
        AutomationProperties.SetName(this, _row?.AutomationName ?? string.Empty);
        AutomationProperties.SetHelpText(this, _row?.Note ?? string.Empty);
    }
}

// The peer of a row: a check box named by the row's text and facts, on while
// the row is checked, that says each change.
public sealed class StageUseAutomationPeer : ListItemAutomationPeer, IToggleProvider
{
    private readonly StageUseItem _owner;

    public StageUseAutomationPeer(StageUseItem owner)
        : base(owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        _owner = owner;
        owner.PropertyChanged += OnOwnerPropertyChanged;
    }

    ToggleState IToggleProvider.ToggleState => State(_owner.IsChecked);

    void IToggleProvider.Toggle() => _owner.Toggle();

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.CheckBox;

    // The row is the check box, so nothing is inside it: macOS lists every
    // child, those marked Raw too, and would read each row twice (as the
    // report's list, ReportChoiceAutomationPeer).
    protected override IReadOnlyList<AutomationPeer>? GetChildrenCore() => [];

    private static ToggleState State(bool isChecked) => isChecked ? ToggleState.On : ToggleState.Off;

    private void OnOwnerPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == StageUseItem.IsCheckedProperty)
        {
            RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty, State(e.OldValue is true), State(e.NewValue is true));
        }
    }
}
