using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using PaperRoute.ViewModels.ManuscriptPage.Overview.TagsLinks;

namespace PaperRoute.Desktop.ManuscriptPage.Overview.TagsLinks;

// The Overview's Type and tags card (TypeAndTagsCard.axaml), its data context
// the card's TypeAndTags. Besides its bindings it has the keys of today's
// tag box (TagEditor, Controls\TagChips.vb:186-207): Enter, a comma and a
// semicolon add what is typed, Backspace in the empty box removes the last
// tag, and leaving the box adds what is typed. And it puts the keyboard in
// the box when the card asks, after a chip that held it is gone.
public partial class TypeAndTagsCard : UserControl
{
    private TypeAndTags? _card;
    private bool _attached;

    public TypeAndTagsCard()
    {
        InitializeComponent();

        // Before the box: its suggestion list takes Enter for itself.
        TagBox.AddHandler(KeyDownEvent, OnBoxKeyDown, RoutingStrategies.Tunnel, handledEventsToo: false);
        TagBox.AddHandler(TextInputEvent, OnBoxTextInput, RoutingStrategies.Tunnel, handledEventsToo: false);
        TagBox.AddHandler(LostFocusEvent, OnBoxLostFocus, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Follow(DataContext as TypeAndTags);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        Follow(null);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_attached)
        {
            Follow(DataContext as TypeAndTags);
        }
    }

    private void Follow(TypeAndTags? card)
    {
        if (_card is not null)
        {
            _card.BoxFocusRequested -= OnBoxFocusRequested;
        }

        _card = card;
        if (_card is not null)
        {
            _card.BoxFocusRequested += OnBoxFocusRequested;
        }
    }

    private void OnBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (_card is not { } card || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            Commit(card);
            e.Handled = true;
        }
        else if (e.Key == Key.Back && string.IsNullOrEmpty(TagBox.Text))
        {
            card.RemoveLastTag();
            e.Handled = true;
        }
    }

    // A comma or a semicolon ends the tag and is not part of it.
    private void OnBoxTextInput(object? sender, TextInputEventArgs e)
    {
        if (_card is { } card && e.Text is "," or ";")
        {
            Commit(card);
            e.Handled = true;
        }
    }

    // Leaving the box adds what is typed. The suggestion list opening, or a
    // suggestion taken from it, is not leaving: the keyboard is still in the
    // box, or the list is still open, once the press is over.
    private void OnBoxLostFocus(object? sender, RoutedEventArgs e) =>
        Dispatcher.UIThread.Post(
            () =>
            {
                if (_card is { } card && !TagBox.IsKeyboardFocusWithin && !TagBox.IsDropDownOpen && !string.IsNullOrWhiteSpace(TagBox.Text))
                {
                    Commit(card);
                }
            },
            DispatcherPriority.Background);

    // The box's text as it stands (a suggestion completed in it included)
    // becomes a tag, and the list closes.
    private void Commit(TypeAndTags card)
    {
        card.TagText = TagBox.Text ?? string.Empty;
        TagBox.SetCurrentValue(AutoCompleteBox.IsDropDownOpenProperty, false);
        card.AddTypedTag();
    }

    private void OnBoxFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(
            () =>
            {
                if (IsEffectivelyVisible && TagBox.IsEffectivelyEnabled)
                {
                    TagBox.Focus(NavigationMethod.Tab);
                }
            },
            DispatcherPriority.Background);
}
