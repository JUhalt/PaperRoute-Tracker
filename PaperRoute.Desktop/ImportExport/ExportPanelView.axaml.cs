using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using PaperRoute.ViewModels.ImportExport;

namespace PaperRoute.Desktop.ImportExport;

// The Export panel's view (#434, build 19, EXPORT). Everything it shows is
// bound to the ExportPanelViewModel; the code here is the view's own: the
// window's clipboard for Copy to Clipboard, unless a test gave one, the
// keyboard put on the panel's first control when it opens, and today's keys:
// Esc closes the panel (both of today's windows' CancelButton), and Enter
// exports the BibTeX or RIS choice from anywhere but a button, a record's
// check box included (BibliographyExportSelectionForm's AcceptButton, which
// Enter in its checked list pressed; today's publication window had none).
public partial class ExportPanelView : UserControl
{
    private ExportPanelViewModel? _panel;

    public ExportPanelView()
    {
        InitializeComponent();
        MacScreenReader.MarkHeading(ExportHeading, MacScreenReader.Applies);
        DataContextChanged += (_, _) => Follow(DataContext as ExportPanelViewModel);
        AddHandler(KeyDownEvent, OnPanelKeyDown, RoutingStrategies.Tunnel);
    }

    // The panel's first control: the scope for a publication list, Select
    // All for BibTeX and RIS.
    public Control FirstControl => _panel is { IsPublication: true } ? ScopeBox : SelectAllButton;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        GiveClipboard();
    }

    private void Follow(ExportPanelViewModel? panel)
    {
        _panel = panel;
        GiveClipboard();
    }

    // Copy to Clipboard goes to the clipboard of the window the panel is in.
    private void GiveClipboard()
    {
        if (_panel is { PutOnClipboard: null } panel && TopLevel.GetTopLevel(this) is { } topLevel)
        {
            panel.PutOnClipboard = text =>
                (topLevel.Clipboard ?? throw new InvalidOperationException("This window has no clipboard.")).SetTextAsync(text);
        }
    }

    private void OnPanelKeyDown(object? sender, KeyEventArgs e)
    {
        // An open list of choices takes its own Esc and Enter (the key comes
        // from the list's item, not from its box).
        if (e.Handled || _panel is null || e.KeyModifiers != KeyModifiers.None
            || ScopeBox.IsDropDownOpen || StyleBox.IsDropDownOpen || FormatBox.IsDropDownOpen)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            _panel.CloseCommand.Execute(null);
        }
        else if (e.Key == Key.Enter && _panel.IsBibliography && (e.Source is not Button || e.Source is CheckBox) && _panel.ExportCommand.CanExecute(null))
        {
            e.Handled = true;
            _ = _panel.ExportCommand.ExecuteAsync(null);
        }
    }
}
