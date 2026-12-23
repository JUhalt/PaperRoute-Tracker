using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using PaperRoute.ViewModels.Reports;

namespace PaperRoute.Desktop.Reports;

// The Pipeline Report's list of manuscripts (ReportPanelView): a list box,
// styled, laid out and moved through as every other, whose rows a screen
// reader is told as check boxes. Today's list is a CheckedListBox
// (ReportForm.vb:69-83), whose rows say checked or not checked; a plain list
// row has no such state to say, so without this a person who cannot see the
// box could not tell which manuscripts the report includes.
public sealed class ReportChoiceList : ListBox
{
    protected override Type StyleKeyOverride => typeof(ListBox);

    protected override bool NeedsContainerOverride(object? item, int index, out object? recycleKey) =>
        NeedsContainer<ReportChoiceItem>(item, out recycleKey);

    protected override Control CreateContainerForItemOverride(object? item, int index, object? recycleKey) => new ReportChoiceItem();
}

// One manuscript's row: a list box item that knows whether its manuscript is
// checked, for the peer below.
public sealed class ReportChoiceItem : ListBoxItem
{
    public static readonly DirectProperty<ReportChoiceItem, bool> IsChosenProperty =
        AvaloniaProperty.RegisterDirect<ReportChoiceItem, bool>(nameof(IsChosen), item => item.IsChosen);

    private ReportChoice? _choice;
    private bool _isChosen;

    public bool IsChosen
    {
        get => _isChosen;
        private set => SetAndRaise(IsChosenProperty, ref _isChosen, value);
    }

    protected override Type StyleKeyOverride => typeof(ListBoxItem);

    // A screen reader's own press on the row, as Space.
    internal void Toggle()
    {
        if (_choice is { } choice)
        {
            choice.IsChosen = !choice.IsChosen;
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ReportChoiceAutomationPeer(this);

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_choice is not null)
        {
            _choice.PropertyChanged -= OnChoiceChanged;
        }

        _choice = DataContext as ReportChoice;
        if (_choice is not null)
        {
            _choice.PropertyChanged += OnChoiceChanged;
        }

        IsChosen = _choice?.IsChosen ?? false;
    }

    private void OnChoiceChanged(object? sender, PropertyChangedEventArgs e) => IsChosen = _choice?.IsChosen ?? false;
}

// The peer of a manuscript's row: a check box named by its title, on while
// the report includes it, that says each change.
public sealed class ReportChoiceAutomationPeer : ListItemAutomationPeer, IToggleProvider
{
    private readonly ReportChoiceItem _owner;

    public ReportChoiceAutomationPeer(ReportChoiceItem owner)
        : base(owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        _owner = owner;
        owner.PropertyChanged += OnOwnerPropertyChanged;
    }

    ToggleState IToggleProvider.ToggleState => State(_owner.IsChosen);

    void IToggleProvider.Toggle() => _owner.Toggle();

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.CheckBox;

    // The row is the check box, so nothing is inside it. The box and the
    // title drawn in it are marked Raw (ReportPanelView.axaml), which Windows
    // leaves out; macOS lists every child, and read each manuscript twice.
    protected override IReadOnlyList<AutomationPeer>? GetChildrenCore() => [];

    private static ToggleState State(bool chosen) => chosen ? ToggleState.On : ToggleState.Off;

    private void OnOwnerPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == ReportChoiceItem.IsChosenProperty)
        {
            RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty, State(e.OldValue is true), State(e.NewValue is true));
        }
    }
}