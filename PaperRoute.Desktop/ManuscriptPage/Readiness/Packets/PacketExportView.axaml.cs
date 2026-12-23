using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;

namespace PaperRoute.Desktop.ManuscriptPage.Readiness.Packets;

// The export panel's view (PacketExportView.axaml), its data context a
// PacketExportPanel. As in 1.0.x's window, Esc cancels it and no button
// takes Enter: in a file's name or label Enter ends the edit, and Esc takes
// back what was typed there first; so does leaving the box, which then shows
// the name as the package will write it. The keyboard goes where the panel
// asks, once laid out, and the line that says how an export went is
// scrolled into view.
public partial class PacketExportView : UserControl
{
    private PacketExportPanel? _panel;

    public PacketExportView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble, handledEventsToo: false);
        PacketExportFiles.AddHandler(LostFocusEvent, OnFileBoxLeft, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_panel is not null)
        {
            _panel.FocusRequested -= OnFocusRequested;
            _panel.PropertyChanged -= OnPanelChanged;
        }

        _panel = DataContext as PacketExportPanel;
        if (_panel is not null)
        {
            _panel.FocusRequested += OnFocusRequested;
            _panel.PropertyChanged += OnPanelChanged;
            OnFocusRequested(_panel, EventArgs.Empty);
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_panel is not null)
        {
            OnFocusRequested(_panel, EventArgs.Empty);
        }
    }

    // A file's name or label box.
    private static PacketExportItem? FileOf(object? source) => source is TextBox { DataContext: PacketExportItem file } ? file : null;

    private void OnFileBoxLeft(object? sender, RoutedEventArgs e) => FileOf(e.Source)?.EndEdit();

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (_panel is null || e.KeyModifiers != KeyModifiers.None || e.Key is not (Key.Enter or Key.Escape))
        {
            return;
        }

        if (FileOf(e.Source) is { } file && (e.Key == Key.Enter || file.IsTyped))
        {
            if (e.Key == Key.Enter)
            {
                file.EndEdit();
            }
            else
            {
                file.CancelEdit();
            }

            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (_panel.CancelCommand.CanExecute(null))
            {
                _panel.CancelCommand.Execute(null);
            }

            e.Handled = true;
        }
    }

    private void OnPanelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PacketExportPanel.IsStatusDone) or nameof(PacketExportPanel.IsStatusProblem))
        {
            Dispatcher.UIThread.Post(ShowStatus, DispatcherPriority.Background);
        }
    }

    private void ShowStatus()
    {
        if (PacketExportStatus.IsEffectivelyVisible && _panel is { IsIdle: true })
        {
            UpdateLayout();
            PacketExportStatus.BringIntoView();
        }
    }

    private void OnFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(TakeFocus, DispatcherPriority.Background);

    private void TakeFocus()
    {
        if (_panel is null || !IsEffectivelyVisible || _panel.TakeFocusWanted() is not { } part)
        {
            return;
        }

        UpdateLayout();
        Control target = part switch
        {
            PacketExportFocus.Stop when PacketExportStop.IsEffectivelyVisible && PacketExportStop.IsEffectivelyEnabled => PacketExportStop,
            PacketExportFocus.PackageName => PackageNameBox,
            _ => PacketExportSave.IsEffectivelyEnabled ? PacketExportSave : PacketExportCancel,
        };
        if (part == PacketExportFocus.PackageName)
        {
            PacketExportHeading.BringIntoView();
            UpdateLayout();
        }

        target.BringIntoView();
        target.Focus(NavigationMethod.Tab);
    }
}
