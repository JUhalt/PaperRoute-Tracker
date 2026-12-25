using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Help;

namespace PaperRoute.Desktop.Shell;

// What a Mac's Edit menu does (#439, build 24, MACMENU).
public enum EditAction
{
    Undo,
    Redo,
    Cut,
    Copy,
    Paste,
    SelectAll,
}

// The Edit menu's six items on the control that has the keyboard: a text
// box, through the methods its own keys call (TextBox.OnKeyDown: Undo, Redo,
// Cut, Copy, Paste, SelectAll) and by what it says it can do (CanUndo,
// CanRedo, CanCut, CanCopy, CanPaste); text that can be selected but not
// changed (SelectableTextBlock) has Copy and Select All. In the Help panel's
// topic Copy is the panel's own copy key, which with nothing selected copies
// the whole topic (HelpPanelView.CopyFrom). Anywhere else no item can run,
// and its key is left to the control.
public static class TextEditing
{
    public static bool Can(IInputElement? focused, EditAction action) =>
        (action == EditAction.Copy && TopicWith(focused) is not null) || CanItself(focused, action);

    private static bool CanItself(IInputElement? focused, EditAction action) => focused switch
    {
        TextBox { IsEffectivelyEnabled: true } box => action switch
        {
            EditAction.Undo => !box.IsReadOnly && box.IsUndoEnabled && box.CanUndo,
            EditAction.Redo => !box.IsReadOnly && box.IsUndoEnabled && box.CanRedo,
            EditAction.Cut => box.CanCut,
            EditAction.Copy => box.CanCopy,
            EditAction.Paste => box.CanPaste,
            EditAction.SelectAll => !string.IsNullOrEmpty(box.Text),
            _ => false,
        },
        SelectableTextBlock block => action switch
        {
            EditAction.Copy => block.CanCopy,
            EditAction.SelectAll => !string.IsNullOrEmpty(block.Text) || !string.IsNullOrEmpty(block.Inlines?.Text),
            _ => false,
        },
        _ => false,
    };

    public static void Do(IInputElement? focused, EditAction action)
    {
        if (!Can(focused, action))
        {
            return;
        }

        if (action == EditAction.Copy && TopicWith(focused) is { } help)
        {
            help.CopyFrom(focused);
            return;
        }

        switch (focused)
        {
            case TextBox box:
                switch (action)
                {
                    case EditAction.Undo:
                        box.Undo();
                        break;
                    case EditAction.Redo:
                        box.Redo();
                        break;
                    case EditAction.Cut:
                        box.Cut();
                        break;
                    case EditAction.Copy:
                        box.Copy();
                        break;
                    case EditAction.Paste:
                        box.Paste();
                        break;
                    default:
                        box.SelectAll();
                        break;
                }

                break;

            case SelectableTextBlock block when action == EditAction.Copy:
                block.Copy();
                break;

            case SelectableTextBlock block:
                block.SelectAll();
                break;
        }
    }

    // The Help panel whose topic has the keyboard, or none.
    private static HelpPanelView? TopicWith(IInputElement? focused) =>
        (focused as Visual)?.FindAncestorOfType<HelpPanelView>() is { } help && help.CopiesFrom(focused) ? help : null;

    // Whether a change of this property of a text control changes what the
    // Edit items can do.
    public static bool Decides(AvaloniaProperty property) =>
        property == TextBox.CanCutProperty
        || property == TextBox.CanCopyProperty
        || property == TextBox.CanPasteProperty
        || property == TextBox.CanUndoProperty
        || property == TextBox.CanRedoProperty
        || property == TextBox.TextProperty
        || property == TextBox.IsUndoEnabledProperty
        || property == TextBox.IsReadOnlyProperty
        || property == InputElement.IsEffectivelyEnabledProperty
        || property == SelectableTextBlock.CanCopyProperty
        || property == TextBlock.TextProperty;
}
