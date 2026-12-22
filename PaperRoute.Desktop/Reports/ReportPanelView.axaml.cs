using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.Reports;

namespace PaperRoute.Desktop.Reports;

// The report panel's view (ReportPanelView.axaml), its data context the
// panel (ReportPanelViewModel). Everything it shows is bound; the code here
// is the view's own: where the keyboard goes when the panel opens (the list
// of manuscripts, the window's first stop, ReportForm.vb:82; the preview for
// a Route Report), Space and a click on a manuscript (CheckOnClick, :70),
// the keys that scroll the preview, and Enter and Esc as the window's Save
// Report... and Cancel took them (AcceptButton and CancelButton, :135-136).
public partial class ReportPanelView : UserControl
{
    // A line of the preview, for the arrow keys.
    private const double LineStep = 48;

    private ReportPanelViewModel? _panel;

    // How the panel was opened, when its page knows (the button that opened
    // it is hidden by then): the keyboard shows its ring in the panel when a
    // key opened it. Not set, the control that has the keyboard says.
    public NavigationMethod? OpenedBy { get; set; }

    public ReportPanelView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Follow(DataContext as ReportPanelViewModel);
        AddHandler(KeyDownEvent, OnPanelKeyDown, RoutingStrategies.Bubble, handledEventsToo: false);
        AddHandler(KeyDownEvent, OnBoxKeyDown, RoutingStrategies.Tunnel);
        ReportChoices.AddHandler(KeyDownEvent, OnChoicesKeyDown, RoutingStrategies.Tunnel);
        ReportChoices.AddHandler(PointerReleasedEvent, OnChoicesReleased, RoutingStrategies.Tunnel);
        ReportPreview.AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Bubble, handledEventsToo: false);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_panel is not null)
        {
            FocusFirst();
        }
    }

    private void Follow(ReportPanelViewModel? panel)
    {
        if (_panel is not null)
        {
            _panel.FocusRequested -= OnFocusRequested;
        }

        _panel = panel;
        if (_panel is not null)
        {
            _panel.FocusRequested += OnFocusRequested;
            FocusFirst();
        }
    }

    private void OnFocusRequested(object? sender, EventArgs e) => FocusFirst();

    // Once the panel is laid out: the checked list's current row, or the preview.
    private void FocusFirst() =>
        Dispatcher.UIThread.Post(
            () =>
            {
                if (_panel is not { } panel || !IsEffectivelyVisible || !ReferenceEquals(DataContext, panel))
                {
                    return;
                }

                // A panel opened by the pointer shows no focus ring until a key moves.
                NavigationMethod method = OpenedBy
                    ?? (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Control { IsEffectivelyVisible: true } from
                        && from.Classes.Contains(":focus-visible")
                        ? NavigationMethod.Tab
                        : NavigationMethod.Unspecified);
                OpenedBy = null;
                if (panel.HasChoices && panel.SelectedChoice is { } choice)
                {
                    ReportChoices.UpdateLayout();
                    ReportChoices.ScrollIntoView(choice);
                    if (ReportChoices.ContainerFromItem(choice) is { } row && row.Focus(method))
                    {
                        return;
                    }
                }

                ReportPreview.Focus(method);
            },
            DispatcherPriority.Loaded);

    // Enter saves and Esc cancels, from anywhere in the panel that does not
    // take the key itself (a button takes its own Enter).
    private void OnPanelKeyDown(object? sender, KeyEventArgs e)
    {
        if (_panel is not { } panel || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        if (e.Key == Key.Escape && panel.CancelCommand.CanExecute(null))
        {
            e.Handled = true;
            panel.CancelCommand.Execute(null);
        }
        else if (e.Key == Key.Enter && panel.SaveCommand.CanExecute(null))
        {
            e.Handled = true;
            panel.SaveCommand.Execute(null);
        }
    }

    // Enter on one of the panel's two check boxes or in the list of
    // manuscripts saves, as it did in the window (the AcceptButton), before
    // the box or the list takes the key; Space checks and clears.
    private void OnBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && _panel is { } panel
            && (e.Source is CheckBox || (e.Source is Visual source && ReportChoices.IsVisualAncestorOf(source))))
        {
            e.Handled = true;
            if (panel.SaveCommand.CanExecute(null))
            {
                panel.SaveCommand.Execute(null);
            }
        }
    }

    // Space checks or clears the manuscript the keyboard is on.
    private void OnChoicesKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.None && _panel is { SelectedChoice: { } choice } panel)
        {
            e.Handled = true;
            panel.ToggleCommand.Execute(choice);
        }
    }

    // A click on a manuscript's row checks or clears it: taken on its way to
    // the row, so a click the window holds while the library is busy
    // (MainWindow.HoldWhileTheLibraryIsBusy) never gets here.
    private void OnChoicesReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Left
            && (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { DataContext: ReportChoice choice }
            && _panel is { } panel)
        {
            panel.ToggleCommand.Execute(choice);
        }
    }

    // The preview is read, not edited: the keys scroll it.
    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        Vector offset = ReportPreview.Offset;
        double page = Math.Max(LineStep, ReportPreview.Viewport.Height - LineStep);
        double? y = e.Key switch
        {
            Key.Down => offset.Y + LineStep,
            Key.Up => offset.Y - LineStep,
            Key.PageDown => offset.Y + page,
            Key.PageUp => offset.Y - page,
            Key.Home => 0,
            Key.End => ReportPreview.Extent.Height,
            _ => null,
        };
        if (y is not double to)
        {
            return;
        }

        double most = Math.Max(0, ReportPreview.Extent.Height - ReportPreview.Viewport.Height);
        ReportPreview.Offset = new Vector(offset.X, Math.Clamp(to, 0, most));
        e.Handled = true;
    }
}
