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
// While the card's Filing is set, the card's own parts are hidden and the
// panel (FilingPanelView) takes their place at their height, so the card and
// its row keep their height. Opened from the card's menu, the panel takes the
// keyboard in its reason box; closed while the keyboard is in it (Cancel,
// Esc), the keyboard goes back to the control that had it as the panel
// opened (⋯, or the title), else the title. A view given another card shows
// that card's panel, or none, and takes no keyboard: a recycled view never
// shows another card's panel. The view follows its card only while it is in
// the window, so a view the row has taken out holds no card's events.
public partial class CardView
{
    // The card whose Filing the view follows, and the control that had the
    // keyboard as its panel opened.
    private CardViewModel? _filingCard;
    private IInputElement? _filingOpener;

    // The panel shown, or null while the card's own parts are.
    public FilingPanelView? FilingPanel => FilingHost.Child as FilingPanelView;

    // The control a key or a press went to is inside the open panel.
    public bool IsInFilingPanel(object? source)
    {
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

        double height = PartsHeight();
        CardContent.IsVisible = false;
        var view = new FilingPanelView { DataContext = panel };
        FilingHost.Height = height;
        FilingHost.Child = view;
        FilingHost.IsVisible = true;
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
        if (FilingHost.Child is null)
        {
            return;
        }

        bool hadKeyboard = FilingHost.IsKeyboardFocusWithin;
        IInputElement? opener = _filingOpener;
        _filingOpener = null;
        FilingHost.Child = null;
        FilingHost.IsVisible = false;
        FilingHost.Height = double.NaN;
        CardContent.IsVisible = true;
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
    private double PartsHeight()
    {
        if (CardContent.IsVisible && CardContent.Bounds.Height > 0)
        {
            return CardContent.Bounds.Height;
        }

        bool visible = CardContent.IsVisible;
        CardContent.IsVisible = true;
        double width = CardContent.Bounds.Width > 0 ? CardContent.Bounds.Width : double.PositiveInfinity;
        CardContent.Measure(new Size(width, double.PositiveInfinity));
        double height = CardContent.DesiredSize.Height;
        CardContent.IsVisible = visible;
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
