using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Automation.Peers;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.Board;

namespace PaperRoute.Desktop;

// What a screen reader is told of a shelf's cards (#442, #478): a list with
// one item for every card of the shelf, in the shelf's order, whether the
// card is drawn or not. The shelf draws only the rows on screen and a margin
// (CardRowList), and its rows are its own affair: a reader walking what is
// drawn met one group for each row, and ended at the last row drawn.
//
// An item is its card's name, description and place, from the view model, so
// reading the whole list makes no card and scrolls nothing. The parts of a
// card are inside its item once its card view is made; bringing the item into
// view, or giving it the keyboard, scrolls the shelf there, which makes it.
//
// Nothing here is made until a screen reader (or another client) asks for
// the list, so without one the shelf does no more than it did.
public sealed class CardListAutomationPeer : ItemsControlAutomationPeer
{
    private readonly Dictionary<CardViewModel, CardItemAutomationPeer> _made = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<CardViewModel, int> _places = new(ReferenceEqualityComparer.Instance);
    private ShelfViewModel? _shelf;
    private IReadOnlyList<AutomationPeer> _items = [];
    private bool _current;
    private bool _cardsChanged;
    private bool _posted;

    public CardListAutomationPeer(CardRowList owner)
        : base(owner)
    {
        owner.DataContextChanged += (_, _) => Follow();
        Follow();
    }

    internal int Count => Items().Count;

    // The item of a card the shelf holds, or null.
    internal CardItemAutomationPeer? ItemOf(CardViewModel card) =>
        PlaceOf(card) >= 0 ? _made[card] : null;

    // The card's place in the shelf from 0, or -1.
    internal int PlaceOf(CardViewModel card)
    {
        _ = Items();
        return _places.TryGetValue(card, out int place) ? place : -1;
    }

    // A row was given other cards, or taken away: the items whose card view
    // is another one now say so, once the shelf is laid out.
    internal void RowsChanged() => Tell();

    protected override IReadOnlyList<AutomationPeer> GetOrCreateChildrenCore() => Items();

    private IReadOnlyList<AutomationPeer> Items()
    {
        if (_current)
        {
            return _items;
        }

        _places.Clear();
        if (Owner.FindAncestorOfType<ShelfView>() is not { } view)
        {
            return [];
        }

        _current = true;
        if (_shelf is not { IsRealized: true } shelf)
        {
            return _items = [];
        }

        // A card's item is kept with its card: a card a filter hid comes back
        // as the item it was.
        var items = new List<AutomationPeer>(shelf.Cards.Count);
        for (int place = 0; place < shelf.Cards.Count; place++)
        {
            CardViewModel card = shelf.Cards[place];
            if (!_made.TryGetValue(card, out CardItemAutomationPeer? item))
            {
                item = new CardItemAutomationPeer(view, this, card);
                _made.Add(card, item);
            }

            _places[card] = place;
            items.Add(item);
        }

        return _items = items;
    }

    private void Follow()
    {
        if (_shelf is not null)
        {
            _shelf.Cards.CollectionChanged -= OnCardsChanged;
            _shelf.PropertyChanged -= OnShelfPropertyChanged;
        }

        _shelf = Owner.DataContext as ShelfViewModel;
        if (_shelf is not null)
        {
            _shelf.Cards.CollectionChanged += OnCardsChanged;
            _shelf.PropertyChanged += OnShelfPropertyChanged;
        }

        CardsChanged();
    }

    private void OnCardsChanged(object? sender, NotifyCollectionChangedEventArgs e) => CardsChanged();

    private void OnShelfPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShelfViewModel.IsRealized))
        {
            CardsChanged();
        }
    }

    // Whoever asks from now on is given the cards as they are; whoever asked
    // before is told once, however many changes a render makes.
    private void CardsChanged()
    {
        _cardsChanged |= _current;
        _current = false;
        Tell();
    }

    private void Tell()
    {
        if (_posted || (_made.Count == 0 && !_cardsChanged))
        {
            return;
        }

        _posted = true;
        Dispatcher.UIThread.Post(
            () =>
            {
                _posted = false;
                if (_cardsChanged)
                {
                    _cardsChanged = false;
                    RaiseChildrenChangedEvent();
                }

                foreach (AutomationPeer item in Items())
                {
                    ((CardItemAutomationPeer)item).TellIfTheViewChanged();
                }
            },
            DispatcherPriority.Loaded);
    }
}

// One card of the list above. Its owner is the shelf's view, which stays in
// the window while card views come and go.
public sealed class CardItemAutomationPeer : ControlAutomationPeer, IPositionInSet
{
    private readonly ShelfView _shelf;
    private readonly CardListAutomationPeer _list;

    // The card view last handed out as the item's child, once one was asked for.
    private CardView? _toldView;
    private bool _asked;

    internal CardItemAutomationPeer(ShelfView shelf, CardListAutomationPeer list, CardViewModel card)
        : base(shelf)
    {
        _shelf = shelf;
        _list = list;
        Card = card;
    }

    public CardViewModel Card { get; }

    public int PositionInSet => _list.PlaceOf(Card) + 1;

    public int SizeOfSet => _list.Count;

    // The stage, status, journal and route, as the title's description says
    // them, so a card says the same whether it is drawn or not.
    public string Description => Card.AccessibleDescription;

    internal void TellIfTheViewChanged()
    {
        if (_asked && !ReferenceEquals(View(), _toldView))
        {
            _asked = false;
            RaiseChildrenChangedEvent();
        }
    }

    protected override string? GetNameCore() => Card.Title;

    protected override string? GetHelpTextCore() => ScreenReaderPosition.AddTo(Description, this, ScreenReaderPosition.Applies);

    protected override string? GetAutomationIdCore() => Card.AutomationKey;

    protected override string GetClassNameCore() => nameof(CardView);

    protected override string GetClassNameOverrideCore() => GetClassNameCore();

    // A list item on Windows and Linux: when the keyboard goes to the card's
    // title, a reader does not say the title again for the item around it.
    // macOS makes a list item a row of a table (ShelfTabs.cs), so there it is
    // a named group in the list, as a web page's list items are.
    protected override AutomationControlType GetAutomationControlTypeCore() =>
        MacScreenReader.Applies ? AutomationControlType.Group : AutomationControlType.ListItem;

    // The shelf's view, the owner, is no element; the item is one.
    protected override AutomationControlType GetControlTypeOverrideCore() => GetAutomationControlTypeCore();

    protected override bool IsContentElementOverrideCore() => true;

    protected override bool IsControlElementOverrideCore() => true;

    protected override AutomationPeer? GetLabeledByCore() => null;

    protected override AutomationPeer? GetParentCore() => _list;

    protected override IReadOnlyList<AutomationPeer> GetOrCreateChildrenCore()
    {
        _asked = true;
        _toldView = View();
        return _toldView is null ? [] : [CreatePeerForElement(_toldView)];
    }

    protected override bool IsOffscreenCore() => View() is not { } view || CreatePeerForElement(view).IsOffscreen();

    // Where the card is drawn, or would be.
    protected override Rect GetBoundingRectangleCore()
    {
        if (View() is { } view)
        {
            return CreatePeerForElement(view).GetBoundingRectangle();
        }

        Rect list = _list.GetBoundingRectangle();
        return _shelf.PlaceInRows(_list.PlaceOf(Card)) is { } place ? place.Translate(new Vector(list.X, list.Y)) : list;
    }

    protected override void BringIntoViewCore() => _shelf.BringCardIntoView(_list.PlaceOf(Card));

    // The keyboard on a card is the keyboard on its title. macOS moves the
    // keyboard along with VoiceOver's cursor to whatever takes it, which would
    // carry the cursor on into the title: there an item is brought into view only.
    protected override bool IsKeyboardFocusableCore() => !MacScreenReader.Applies;

    protected override bool HasKeyboardFocusCore() => false;

    protected override void SetFocusCore() => _shelf.FocusCardAt(_list.PlaceOf(Card));

    protected override bool ShowContextMenuCore() => false;

    private CardView? View() => _shelf.FindCardView(_list.PlaceOf(Card));
}

// A card view's own peer: a group that is no element (CardView.axaml), inside
// its card's item, not inside the row that draws it.
public sealed class CardViewAutomationPeer(CardView owner) : UserControlAutomationPeer(owner)
{
    protected override AutomationPeer? GetParentCore()
    {
        // Asked first, as for any control: it connects the peers above.
        AutomationPeer? drawnIn = base.GetParentCore();
        return Owner.DataContext is CardViewModel card
            && Owner.FindAncestorOfType<CardRowList>() is { } rows
            && CreatePeerForElement(rows) is CardListAutomationPeer list
                ? list.ItemOf(card) ?? drawnIn
                : drawnIn;
    }
}
