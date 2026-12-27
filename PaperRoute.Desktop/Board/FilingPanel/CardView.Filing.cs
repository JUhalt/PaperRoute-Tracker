using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Board.FilingPanel;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Board.Filing;

namespace PaperRoute.Desktop;

// A card's filing panel in its view (#423, build 8; board design BD6, 3.3).
// While the card's Filing is set, the panel (FilingPanelView), in a border at
// the height of the card's own parts, takes the parts' place as the card's
// child, so the card and its row keep their height and the tree holds the
// panel alone; closed, the parts are the card's child again, so the closed
// card's tree is as it was (AccessibilityTreeTests). Opened from the card's
// menu, the panel takes the keyboard in its reason box; closed while the
// keyboard is in it (Cancel, Esc), the keyboard goes back to the control
// that had it as the panel opened (⋯, or the title), else the title. A view given another card shows
// that card's panel, or none, and takes no keyboard: a recycled view never
// shows another card's panel. The view follows its card only while it is in
// the window, so a view the row has taken out holds no card's events.
public partial class CardView
{
    // The card whose Filing the view follows, and the control that had the
    // keyboard as its panel opened.
    private CardViewModel? _filingCard;
    private IInputElement? _filingOpener;

    // While the panel shows: its border, the card's child, and the card's
    // own parts, set aside.
    private Border? _filingHost;
    private Control? _cardParts;

    // The panel shown, or null while the card's own parts are.
    public FilingPanelView? FilingPanel => _filingHost?.Child as FilingPanelView;

    // The card's own parts are its child (no panel shows).
    public bool ShowsCardParts => _cardParts is null;

    private Border? FilingHost => _filingHost;

    // The control a key or a press went to is inside the open panel.
    public bool IsInFilingPanel(object? source)
    {
        if (_filingHost is null)
        {
            return false;
        }

        for (Visual? visual = source as Visual; visual is not null && !ReferenceEquals(visual, this); visual = visual.GetVisualParent())
        {
            if (ReferenceEquals(visual, FilingHost))
            {
                return true;
            }
        }

        return false;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        FilingCardChanged();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Follow(null);
        base.OnDetachedFromVisualTree(e);
    }

    // The view's card changed, or the view came into the window: follow the
    // card's Filing and show its panel as it is, taking no keyboard.
    private void FilingCardChanged()
    {
        Follow(this.IsAttachedToVisualTree() ? DataContext as CardViewModel : null);
        ShowFiling(takeKeyboard: false);
    }

    private void Follow(CardViewModel? card)
    {
        if (ReferenceEquals(_filingCard, card))
        {
            return;
        }

        if (_filingCard is not null)
        {
            _filingCard.PropertyChanged -= OnFilingChanged;
        }

        _filingCard = card;
        if (_filingCard is not null)
        {
            _filingCard.PropertyChanged += OnFilingChanged;
        }
    }

    private void OnFilingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CardViewModel.Filing) && ReferenceEquals(sender, DataContext))
        {
            ShowFiling(takeKeyboard: true);
        }
    }

    private void ShowFiling(bool takeKeyboard)
    {
        FilingPanelViewModel? panel = (DataContext as CardViewModel)?.Filing;
        if (panel is null)
        {
            HideFiling(takeKeyboard);
            return;
        }

        if (FilingPanel is { } shown && ReferenceEquals(shown.DataContext, panel))
        {
            return;
        }

        if (takeKeyboard)
        {
            object? focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
            _filingOpener = focused is Visual visual && IsInside(visual) && !IsInFilingPanel(visual) ? focused as IInputElement : null;
        }

        var view = new FilingPanelView { DataContext = panel };
        if (_filingHost is { } host)
        {
            host.Child = view;
        }
        else if (Card.Child is Control parts)
        {
            double height = PartsHeight(parts);
            _cardParts = parts;
            Card.Child = null;
            _filingHost = new Border { Height = height, Child = view };
            Card.Child = _filingHost;
        }
        else
        {
            return;
        }

        if (takeKeyboard && !view.FocusReason())
        {
            Dispatcher.UIThread.Post(
                () =>
                {
                    if (ReferenceEquals(FilingPanel, view))
                    {
                        view.FocusReason();
                    }
                },
                DispatcherPriority.Loaded);
        }
    }

    private void HideFiling(bool giveKeyboardBack)
    {
        if (_filingHost is not { } host || _cardParts is not { } parts)
        {
            return;
        }

        bool hadKeyboard = host.IsKeyboardFocusWithin;
        IInputElement? opener = _filingOpener;
        _filingOpener = null;
        host.Child = null;
        _filingHost = null;
        _cardParts = null;
        Card.Child = parts;
        if (!giveKeyboardBack || !hadKeyboard)
        {
            return;
        }

        if (opener is Control control && control.IsAttachedToVisualTree() && control.IsEffectivelyVisible && IsInside(control) && control.Focus(NavigationMethod.Directional))
        {
            return;
        }

        Title.Focus(NavigationMethod.Directional);
    }

    // The height of the card's own parts: as laid out, or, for a view that
    // has not laid them out yet, as they measure.
    private static double PartsHeight(Control parts)
    {
        if (parts.Bounds.Height > 0)
        {
            return parts.Bounds.Height;
        }

        double width = parts.Bounds.Width > 0 ? parts.Bounds.Width : double.PositiveInfinity;
        parts.Measure(new Size(width, double.PositiveInfinity));
        double height = parts.DesiredSize.Height;
        return height > 0 ? height : double.NaN;
    }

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
}
