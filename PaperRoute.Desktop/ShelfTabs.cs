using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace PaperRoute.Desktop;

// The Board's shelf tabs (#478): Avalonia's TabStrip and TabStripItem, styled,
// laid out and moved by the keyboard exactly as before, but told to a screen
// reader as tabs. The strip says it is a set of tabs (BoardView.axaml).
//
// A TabStripItem's peer is a list item (ListBoxItem.cs:45-47), which macOS is
// given as a row of a table (automation.mm:99 and :144, "table row"):
// VoiceOver said neither "tab" nor "selected", and when its cursor moved onto
// a row it chose that row, so the shelf changed with no word. Here each tab is
// a tab item: on Windows a tab item that is selected or not (UI Automation's
// selection item), on Linux a page tab with its selected state (AT-SPI,
// AtSpiNode.StateMapping.cs:74-76). macOS makes a tab item a radio button
// (automation.mm:111), whose "selected" is its value, and Avalonia gives a
// value only to a toggle (automation.mm, accessibilityValue, :231-244). So on
// macOS the tab is a toggle that is on while its shelf is shown, and not a
// selection item: a press (VoiceOver's VO-Space) chooses it, and nothing that
// moves VoiceOver's cursor can, since macOS lets a screen reader set
// "selected" only on a selection item (automation.mm:490-498, :519-522).
//
// A tab also says its place, "2 of 3", where the system does not count the
// tabs itself (ScreenReaderPosition). VoiceOver does not count these radio
// buttons, so on macOS the place is said in words too (#629).
public sealed class ShelfTabStrip : TabStrip
{
    protected override Type StyleKeyOverride => typeof(TabStrip);

    protected override bool NeedsContainerOverride(object? item, int index, out object? recycleKey) =>
        NeedsContainer<ShelfTabItem>(item, out recycleKey);

    protected override Control CreateContainerForItemOverride(object? item, int index, object? recycleKey) => new ShelfTabItem();
}

// One shelf tab: a TabStripItem, with the peer above.
public sealed class ShelfTabItem : TabStripItem
{
    protected override Type StyleKeyOverride => typeof(TabStripItem);

    protected override AutomationPeer OnCreateAutomationPeer() => new ShelfTabAutomationPeer(this, MacScreenReader.Applies);
}

// The peer of a shelf tab, and on macOS of a page's tab (PageTab). selectedAsValue
// is true on macOS (see above); the tests make both kinds on any system.
public sealed class ShelfTabAutomationPeer : ListItemAutomationPeer, IToggleProvider, IPositionInSet
{
    private readonly bool _selectedAsValue;
    private readonly bool _saysPlace;

    public ShelfTabAutomationPeer(ContentControl owner, bool selectedAsValue, bool? onWindows = null)
        : base(owner)
    {
        _selectedAsValue = selectedAsValue;
        _saysPlace = selectedAsValue || (onWindows ?? ScreenReaderPosition.Applies);
        if (selectedAsValue)
        {
            owner.PropertyChanged += OnOwnerPropertyChanged;
        }
    }

    ToggleState IToggleProvider.ToggleState => IsSelected ? ToggleState.On : ToggleState.Off;

    // A press chooses this shelf; pressing the shown shelf's tab changes nothing.
    void IToggleProvider.Toggle() => Select();

    public int PositionInSet => Owner.Parent is ItemsControl strip ? strip.IndexFromContainer(Owner) + 1 : 0;

    public int SizeOfSet => Owner.Parent is ItemsControl strip ? strip.ItemCount : 0;

    public string Description => base.GetHelpTextCore() ?? string.Empty;

    protected override string? GetHelpTextCore() => ScreenReaderPosition.AddTo(Description, this, _saysPlace);

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.TabItem;

    protected override object? GetProviderCore(Type providerType)
    {
        if (providerType == typeof(IToggleProvider))
        {
            return _selectedAsValue ? this : null;
        }

        if (providerType == typeof(ISelectionItemProvider))
        {
            return _selectedAsValue ? null : this;
        }

        return base.GetProviderCore(providerType);
    }

    private void OnOwnerPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == ListBoxItem.IsSelectedProperty)
        {
            RaisePropertyChangedEvent(
                TogglePatternIdentifiers.ToggleStateProperty,
                e.OldValue is true ? ToggleState.On : ToggleState.Off,
                e.NewValue is true ? ToggleState.On : ToggleState.Off);
        }
    }
}
