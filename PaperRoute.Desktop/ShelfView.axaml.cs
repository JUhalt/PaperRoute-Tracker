using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.Board;

namespace PaperRoute.Desktop;

// One shelf of the Board (d1 4.1, 4.4). Its data context is a ShelfViewModel.
// The view reports the shelf's width; the view model works out the columns
// and the width of a card from it. The cards are drawn in rows of N (d1 4.4
// option (b), ShelfView.axaml): only the rows on screen and a margin are made.
//
// The arrow keys move between the shelf's cards (d1 4.5, new: plan item 62;
// today's Board has no such keys). With the keyboard anywhere in card i (its
// title, ⋯ or View route), bare Right goes to card i+1, Left to i-1, Down to
// i+columns, Up to i-columns, Home to the first card and End to the last, by
// the card's place in the shelf's list and the shelf's column count, not by
// where the card is drawn. The keyboard lands on that card's title, and the
// card is brought into view. At an edge (no card i+1, i-1, i+columns or
// i-columns) the key does nothing and goes no further. Arrows with a modifier,
// and keys anywhere else (the tabs, the boxes, an open ⋯ menu, which is not
// in the shelf's visual tree), are left alone. Avalonia's XYFocus is not used:
// it would move Right from a title to the ⋯ of the same card. The target
// card's row may not be made yet: it is scrolled into view first (the list
// makes it), then the title takes the keyboard (d1 4.5).
//
// The view also keeps the Tab order and focus of a shelf whose every card is
// made:
// - Tab between cards goes by the cards' places in the shelf, not by the
//   order the list happens to hold its recycled rows in: from a card's last
//   stop (View route) to the next card's title, with Shift from a title to
//   the card before's View route, scrolling that card into view if its row is
//   not made; from the last card, or with Shift from the first, out of the
//   shelf to where Tab goes next. Within a card, Avalonia's own order stands.
// - Tab into the shelf from outside lands on the first card's title, and
//   Shift+Tab on the last card's View route, wherever the shelf is scrolled.
// - The row holding the keyboard is the list's tab-once element, which the
//   virtualizing list keeps made when it scrolls away, so the focused card
//   keeps the keyboard; a render that takes the focused card view out puts
//   the keyboard back on its card if the card is still shown
//   (FocusedCardWasTakenOut).
//
// == Move to File Drawer and Restore to Pipeline (#423, build 8, FILING) ==
// A card's open filing panel (board design BD6): its stops (box, Move,
// Cancel) stand in for the card's in the Tab route, and the arrow keys, Home
// and End stand aside for keys from inside it. After a card holding the
// keyboard leaves the shelf (moved, restored, deleted), the keyboard goes to
// the card now at its place, else the one before, else the selected shelf
// tab (board design 3.2 row 7; CardLeft).
public partial class ShelfView : UserControl
{
    // The part name FocusedPartOf gives for a card's open filing panel.
    public const string FilingPart = "Filing";

    private static readonly string[] s_cardStops = ["Title", "More", "ViewRoute"];

    private ShelfViewModel? _shelf;
    private TopLevel? _topLevel;
    private bool _tabFromOutside;

    // The place in the shelf of the card that holds the keyboard, as last
    // seen (FILING).
    private int _keyboardPlace = -1;

    // The card whose button had the keyboard and went off with it, as the
    // filing panel's Move does while the library is saved: the keyboard is on
    // nothing then, but it was this card's (#442).
    private CardViewModel? _keyboardWentOff;

    public ShelfView()
    {
        InitializeComponent();
        Scroller.SizeChanged += (_, e) => (DataContext as ShelfViewModel)?.SetWidth(e.NewSize.Width);
        DataContextChanged += (_, _) => OnShelfChanged();

        // On the way down, so the scroller never takes an arrow a card uses.
        AddHandler(KeyDownEvent, OnCardKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, OnCardTabDown, RoutingStrategies.Tunnel);
        AddHandler(GettingFocusEvent, OnGettingFocus, RoutingStrategies.Bubble);
        AddHandler(GotFocusEvent, OnGotFocus, RoutingStrategies.Bubble);
        AddHandler(LostFocusEvent, OnLostFocus, RoutingStrategies.Bubble);
    }

    // Where an arrow key, Home or End goes from the card at index in a shelf
    // of count cards laid out in rows of columns; index itself at an edge, and
    // null for any other key.
    public static int? ArrowTarget(Key key, int index, int count, int columns)
    {
        if (count <= 0 || index < 0 || index >= count)
        {
            return null;
        }

        columns = Math.Max(1, columns);
        int target = key switch
        {
            Key.Right => index + 1,
            Key.Left => index - 1,
            Key.Down => index + columns,
            Key.Up => index - columns,
            Key.Home => 0,
            Key.End => count - 1,
            _ => int.MinValue,
        };

        if (target == int.MinValue)
        {
            return null;
        }

        return target >= 0 && target < count ? target : index;
    }

    // The name of the card part that has the keyboard (Title, More,
    // ViewRoute, or Filing for its open filing panel), Title if none does.
    public static string FocusedPartOf(CardView card) =>
        card.FilingPanel?.IsKeyboardFocusWithin == true ? FilingPart
        : s_cardStops.FirstOrDefault(name => card.FindControl<Button>(name)?.IsKeyboardFocusWithin == true) ?? "Title";

    // The card views made so far that show a card, in shelf order: the cards
    // of the rows made (on screen, a margin, and a row kept for the keyboard).
    public IReadOnlyList<CardView> CardViews()
    {
        if (DataContext is not ShelfViewModel shelf)
        {
            return [];
        }

        // A view counts where it shows the card at its place (its row's
        // index x the columns + its slot). That is every view shown while
        // the rows are current; a shelf hidden after it was shown keeps its
        // rows as they were until it is shown again (ShelfViewModel.IsShown),
        // and its views that no longer show the card at their place are left out.
        int columns = Math.Max(1, shelf.Columns);
        var made = new List<(int Place, CardView View)>();
        foreach (CardRowView row in RowViews())
        {
            int slot = 0;
            foreach (CardView view in row.ShownCards())
            {
                int place = (row.Row!.Index * columns) + slot;
                if (place < shelf.Cards.Count && ReferenceEquals(view.DataContext, shelf.Cards[place]))
                {
                    made.Add((place, view));
                }

                slot++;
            }
        }

        return made.OrderBy(item => item.Place).Select(item => item.View).ToList();
    }

    // The card view of the card at index if it is made, without scrolling.
    public CardView? FindCardView(int index)
    {
        if (DataContext is not ShelfViewModel { IsRealized: true } shelf || index < 0 || index >= shelf.Cards.Count)
        {
            return null;
        }

        // A hidden shelf's rows may wait for it to be shown again
        // (ShelfViewModel.RowsAreStale): a view that does not show the card
        // at index is not that card's view.
        int columns = Math.Max(1, shelf.Columns);
        CardView? view = RowView(index / columns)?.CardAt(index % columns);
        return view is not null && ReferenceEquals(view.DataContext, shelf.Cards[index]) ? view : null;
    }

    // The card view of the card at index, its row scrolled into view first
    // and made if it was not; null if the shelf has no such card.
    public CardView? BringCardIntoView(int index)
    {
        if (DataContext is not ShelfViewModel { IsRealized: true } shelf || index < 0 || index >= shelf.Cards.Count)
        {
            return null;
        }

        // Rows that wait for the shelf to be shown are not scrolled to.
        if (shelf.RowsAreStale)
        {
            return null;
        }

        int row = index / Math.Max(1, shelf.Columns);
        Rows.ScrollIntoView(row);
        if (RowView(row) is null)
        {
            Rows.UpdateLayout();
        }

        CardView? view = FindCardView(index);
        view?.BringIntoView();
        return view;
    }

    // Puts the keyboard on the first card's title, as Tab would. False when
    // the shelf shows no card.
    public bool FocusFirstCard() =>
        BringCardIntoView(0)?.FindControl<Button>("Title")?.Focus(NavigationMethod.Tab) ?? false;

    // The keyboard on the title of the card at index: what an arrow key does,
    // and a screen reader's "move the keyboard here" on a card. The row is
    // scrolled into view, and made if it was not; should the list not have
    // made it yet, once laid out (d1 4.5).
    internal void FocusCardAt(int index)
    {
        if (BringCardIntoView(index) is CardView view)
        {
            FocusCard(view, "Title");
        }
        else
        {
            Dispatcher.UIThread.Post(() => FocusCard(BringCardIntoView(index), "Title"), DispatcherPriority.Loaded);
        }
    }

    // Where the card at index is drawn, or would be, from the top left of the
    // rows; null while no row is made to take the height from (every row is
    // as tall as the next).
    internal Rect? PlaceInRows(int index)
    {
        double height = RowViews().Select(row => row.Bounds.Height).FirstOrDefault(made => made > 0);
        if (DataContext is not ShelfViewModel shelf || index < 0 || height <= 0)
        {
            return null;
        }

        int columns = Math.Max(1, shelf.Columns);
        return new Rect(
            (index % columns) * (shelf.ItemWidth + ShelfViewModel.CardGap),
            (index / columns) * (height + ShelfViewModel.CardGap),
            shelf.ItemWidth,
            height);
    }

    // A render took the card view holding the keyboard out of its row
    // (CardRowView): once laid out, the keyboard goes back to the same part
    // of that card, if the card is still on the shelf (its panel's box if its
    // filing panel is open); a card that left is CardLeft's.
    internal void FocusedCardWasTakenOut(CardViewModel card, string part) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (DataContext is ShelfViewModel shelf && shelf.Cards.IndexOf(card) is int index and >= 0)
            {
                FocusCard(BringCardIntoView(index), part);
            }
        }, DispatcherPriority.Loaded);

    // The keyboard on a card's part, or in its open filing panel's box.
    private static void FocusCard(CardView? view, string part)
    {
        if (view is null)
        {
            return;
        }

        if (view.FilingPanel is { } panel)
        {
            panel.FocusReason();
            return;
        }

        view.FindControl<Button>(part == FilingPart ? "Title" : part)?.Focus(NavigationMethod.Directional);
    }

    private void OnShelfChanged()
    {
        if (_shelf is not null)
        {
            _shelf.PropertyChanged -= OnShelfPropertyChanged;
            _shelf.Cards.CollectionChanged -= OnCardsChanged;
        }

        _shelf = DataContext as ShelfViewModel;
        _keyboardPlace = -1;
        if (_shelf is not null)
        {
            _shelf.PropertyChanged += OnShelfPropertyChanged;
            _shelf.Cards.CollectionChanged += OnCardsChanged;
            _shelf.SetWidth(Scroller.Bounds.Width);
        }
    }

    // A render changed the shelf's cards (before the rows follow): if the
    // card holding the keyboard left, CardLeft at its place; else its place
    // as it now is. Nothing to do while no card of the shelf has the keyboard.
    private void OnCardsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_shelf is not { } shelf || (KeyboardCard() ?? CardThatWentOff()) is not { } card)
        {
            return;
        }

        if (e.Action == NotifyCollectionChangedAction.Remove && e.OldItems is { Count: 1 } removed && ReferenceEquals(removed[0], card))
        {
            CardLeft(e.OldStartingIndex);
            return;
        }

        int place = shelf.Cards.IndexOf(card);
        if (place < 0)
        {
            CardLeft(_keyboardPlace);
            return;
        }

        _keyboardPlace = place;
    }

    // The card of this shelf whose view holds the keyboard, if any.
    private CardViewModel? KeyboardCard() =>
        CardOf(_topLevel?.FocusManager?.GetFocusedElement())?.DataContext as CardViewModel;

    private void OnLostFocus(object? sender, FocusChangedEventArgs e) =>
        _keyboardWentOff = e.NewFocusedElement is null or TopLevel && e.Source is InputElement { IsEffectivelyEnabled: false }
            ? CardOf(e.Source)?.DataContext as CardViewModel
            : null;

    // That card, while the keyboard is still on nothing.
    private CardViewModel? CardThatWentOff() =>
        _topLevel?.FocusManager?.GetFocusedElement() is null or TopLevel ? _keyboardWentOff : null;

    // The card holding the keyboard left the shelf at place: once the rows
    // are laid out, and if the keyboard has not gone elsewhere meanwhile,
    // it goes to the card now at that place, else the one before (the last),
    // else, on a shelf left empty, the selected shelf tab.
    private void CardLeft(int place)
    {
        _keyboardPlace = -1;
        Dispatcher.UIThread.Post(() =>
        {
            if (DataContext is not ShelfViewModel { IsRealized: true } shelf || !KeyboardIsLost(shelf))
            {
                return;
            }

            if (shelf.Cards.Count > 0)
            {
                FocusCard(BringCardIntoView(Math.Clamp(place, 0, shelf.Cards.Count - 1)), "Title");
                return;
            }

            if (this.FindAncestorOfType<BoardView>()?.FindControl<ShelfTabStrip>("ShelfTabs") is { } tabs
                && tabs.ContainerFromIndex(tabs.SelectedIndex) is Control tab)
            {
                tab.Focus(NavigationMethod.Directional);
            }
        }, DispatcherPriority.Loaded);
    }

    // The keyboard is on nothing, on a control no longer in the window, on
    // the window itself, or left inside the shelf but on no card it shows.
    private bool KeyboardIsLost(ShelfViewModel shelf)
    {
        object? focused = _topLevel?.FocusManager?.GetFocusedElement();
        if (focused is not Visual visual || !visual.IsAttachedToVisualTree() || focused is TopLevel)
        {
            return true;
        }

        if (!IsInside(visual))
        {
            return false;
        }

        return CardOf(visual) is not { DataContext: CardViewModel card } || shelf.Cards.IndexOf(card) < 0;
    }

    // A new card width (with the same column count) lays the made rows out again.
    private void OnShelfPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShelfViewModel.ItemWidth))
        {
            foreach (CardRowView row in RowViews())
            {
                row.InvalidateMeasure();
            }
        }
    }

    // The row views the list has made and shows: the rows realized, and the
    // row it keeps made for the keyboard, not the ones it keeps hidden for reuse.
    private IEnumerable<CardRowView> RowViews() =>
        (Rows.ItemsPanelRoot?.Children ?? []).OfType<CardRowView>()
            .Where(view => view.IsVisible && view.Row is not null);

    private CardRowView? RowView(int row) =>
        DataContext is ShelfViewModel shelf && row >= 0 && row < shelf.Rows.Count
            ? RowViews().FirstOrDefault(view => ReferenceEquals(view.Row, shelf.Rows[row]))
            : null;

    private void OnCardKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled
            || e.KeyModifiers != KeyModifiers.None
            || DataContext is not ShelfViewModel { IsRealized: true } shelf
            || CardOf(e.Source) is not { DataContext: CardViewModel card } from
            || from.IsInFilingPanel(e.Source))
        {
            return;
        }

        int index = shelf.Cards.IndexOf(card);
        if (ArrowTarget(e.Key, index, shelf.Cards.Count, shelf.Columns) is not int target)
        {
            return;
        }

        e.Handled = true;
        if (target == index)
        {
            return;
        }

        FocusCardAt(target);
    }

    // Tab and Shift+Tab across a card's edge (see the class notes).
    private void OnCardTabDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled
            || e.Key != Key.Tab
            || (e.KeyModifiers & ~KeyModifiers.Shift) != KeyModifiers.None
            || DataContext is not ShelfViewModel { IsRealized: true } shelf
            || CardOf(e.Source) is not { DataContext: CardViewModel card } from)
        {
            return;
        }

        bool back = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        List<Control> stops = Stops(from);
        int at = stops.FindIndex(stop => ReferenceEquals(stop, e.Source) || stop.IsKeyboardFocusWithin);
        if (at < 0 || (back ? at > 0 : at < stops.Count - 1))
        {
            return;
        }

        int index = shelf.Cards.IndexOf(card);
        int target = back ? index - 1 : index + 1;
        if (target < 0 || target >= shelf.Cards.Count)
        {
            // Out of the shelf: for this one key the rows' list allows no
            // Tab inside it, so the focus manager's own Tab takes the
            // keyboard to what comes after the shelf (before it, with Shift).
            KeyboardNavigation.SetTabNavigation(Rows, KeyboardNavigationMode.None);
            Dispatcher.UIThread.Post(() => KeyboardNavigation.SetTabNavigation(Rows, KeyboardNavigationMode.Continue), DispatcherPriority.Input);
            return;
        }

        List<Control> its = BringCardIntoView(target) is CardView view ? Stops(view) : [];
        if (its.Count > 0)
        {
            e.Handled = true;
            (back ? its[^1] : its[0]).Focus(NavigationMethod.Tab, e.KeyModifiers);
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(KeyDownEvent, OnTabAnywhere, RoutingStrategies.Tunnel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _topLevel?.RemoveHandler(KeyDownEvent, OnTabAnywhere);
        _topLevel = null;
        base.OnDetachedFromVisualTree(e);
    }

    // Notes that a Tab key is on its way from outside the shelf,
    // until the key has been handled (OnGettingFocus).
    private void OnTabAnywhere(object? sender, KeyEventArgs e)
    {
        if (e.Handled
            || e.Key != Key.Tab
            || (e.KeyModifiers & ~KeyModifiers.Shift) != KeyModifiers.None
            || (e.Source is Visual source && IsInside(source)))
        {
            return;
        }

        _tabFromOutside = true;
        Dispatcher.UIThread.Post(() => _tabFromOutside = false, DispatcherPriority.Input);
    }

    // A Tab pressed outside the shelf that lands in it lands on the first
    // card's title (Shift+Tab: the last card's View route), as the tree order
    // of a shelf whose every card is made gives, whichever recycled row the
    // list holds first and wherever the shelf is scrolled.
    private void OnGettingFocus(object? sender, FocusChangingEventArgs e)
    {
        if (!_tabFromOutside
            || e.NavigationMethod != NavigationMethod.Tab
            || DataContext is not ShelfViewModel { IsRealized: true } shelf
            || shelf.Cards.Count == 0
            || CardOf(e.NewFocusedElement) is not { DataContext: CardViewModel card } to)
        {
            return;
        }

        _tabFromOutside = false;
        bool back = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        int expected = back ? shelf.Cards.Count - 1 : 0;
        List<Control> stops = Stops(to);
        if (shelf.Cards.IndexOf(card) == expected && stops.Count > 0 && ReferenceEquals(e.NewFocusedElement, back ? stops[^1] : stops[0]))
        {
            return;
        }

        List<Control> its = BringCardIntoView(expected) is CardView view ? Stops(view) : [];
        if (its.Count > 0)
        {
            e.TrySetNewFocusedElement(back ? its[^1] : its[0]);
        }
    }

    // The row that holds the keyboard is the list's tab-once
    // element, which the virtualizing list keeps made while it scrolls away.
    private void OnGotFocus(object? sender, FocusChangedEventArgs e)
    {
        for (Visual? visual = e.Source as Visual; visual is not null && !ReferenceEquals(visual, this); visual = visual.GetVisualParent())
        {
            if (visual is CardRowView row && ReferenceEquals(row.GetVisualParent(), Rows.ItemsPanelRoot))
            {
                KeyboardNavigation.SetTabOnceActiveElement(Rows, row);
                if (_shelf is { } shelf && CardOf(e.Source)?.DataContext is CardViewModel card)
                {
                    _keyboardPlace = shelf.Cards.IndexOf(card);
                }

                return;
            }
        }
    }

    // A card's tab stops in Tab order: its title, ⋯ and View route, those
    // that can take the keyboard; while its filing panel is open, the
    // panel's (box, Move, Cancel).
    private static List<Control> Stops(CardView card) =>
        card.FilingPanel is { IsEffectivelyVisible: true } panel
            ? panel.Stops()
            : s_cardStops.Select(name => card.FindControl<Button>(name))
                .OfType<Button>()
                .Where(stop => stop.IsEffectivelyVisible && stop.IsEffectivelyEnabled && stop.Focusable && stop.IsTabStop)
                .Cast<Control>()
                .ToList();

    private bool IsInside(Visual visual)
    {
        for (Visual? current = visual; current is not null; current = current.GetVisualParent())
        {
            if (ReferenceEquals(current, this))
            {
                return true;
            }
        }

        return false;
    }

    // The card of this shelf that holds the control a key went to, if any.
    private CardView? CardOf(object? source)
    {
        for (Visual? visual = source as Visual; visual is not null && !ReferenceEquals(visual, this); visual = visual.GetVisualParent())
        {
            if (visual is CardView card)
            {
                return card;
            }
        }

        return null;
    }
}
