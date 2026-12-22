using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.ImportExport;

namespace PaperRoute.Desktop.ImportExport;

// The Export panel's view (#434, build 19, EXPORT). Everything it shows is
// bound to the ExportPanelViewModel; the code here is the view's own: the
// window's clipboard for Copy to Clipboard, unless a test gave one, the
// keyboard put on the panel's first control when it opens, and today's keys:
// the arrows along the list of records, which is one stop of the Tab key;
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

        if (e.Source is CheckBox record && MoveInList(record, e.Key))
        {
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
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

    // The list of records is one stop of the Tab key, as today's checked
    // list was (a library's hundreds of records are not hundreds of stops
    // before the buttons): Up, Down, Home and End move along it. True when
    // the key was one of these on a record of the list.
    private bool MoveInList(CheckBox from, Key key)
    {
        if (key is not (Key.Up or Key.Down or Key.Home or Key.End))
        {
            return false;
        }

        List<CheckBox> records = [.. ExportList.GetVisualDescendants().OfType<CheckBox>()];
        int at = records.IndexOf(from);
        if (at < 0)
        {
            return false;
        }

        int to = Math.Clamp(key switch { Key.Up => at - 1, Key.Down => at + 1, Key.Home => 0, _ => records.Count - 1 }, 0, records.Count - 1);
        if (to != at)
        {
            records[to].Focus(NavigationMethod.Directional);
        }

        return true;
    }
}
