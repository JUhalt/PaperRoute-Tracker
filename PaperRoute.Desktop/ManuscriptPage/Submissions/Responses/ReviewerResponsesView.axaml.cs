using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.ManuscriptPage.Submissions.Assistant;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Responses;

namespace PaperRoute.Desktop.ManuscriptPage.Submissions.Responses;

// The Reviewer Responses' view (ReviewerResponsesView.axaml), its data
// context the section's ReviewerResponsesList. Besides its bindings, a
// double-click on a row edits it, as today's matrix did
// (ReviewerResponseMatrixForm.vb:114-133); Esc in the export panel closes
// it, as today's window's Cancel; and it puts the keyboard where the list or
// the export panel asks, once laid out: the export's box takes it with the
// caret at its start, as today's window opened (ReviewerResponseExportForm.vb:44-47).
public partial class ReviewerResponsesView : UserControl
{
    private readonly AssistantKeyboard _letterKeyboard;
    private ReviewerResponsesList? _responses;
    private ResponseExport? _export;

    public ReviewerResponsesView()
    {
        InitializeComponent();
        _letterKeyboard = new AssistantKeyboard(this, ResponsesLetterPanel, AddFromLetterButton);
        ResponseList.AddHandler(PointerPressedEvent, OnListPressed, RoutingStrategies.Tunnel);
        ResponseExportHost.AddHandler(KeyDownEvent, OnExportKeyDown, RoutingStrategies.Bubble, handledEventsToo: false);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_responses is not null)
        {
            _responses.FocusRequested -= OnFocusRequested;
            _responses.PropertyChanged -= OnResponsesChanged;
        }

        _responses = DataContext as ReviewerResponsesList;
        if (_responses is not null)
        {
            _responses.FocusRequested += OnFocusRequested;
            _responses.PropertyChanged += OnResponsesChanged;
        }

        _letterKeyboard.Follow(_responses?.Letter);
        WatchExport();
    }

    // A double-click on a row edits it: the second press of the left
    // button, as the Editorial History's double-click does.
    private void OnListPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount % 2 == 0
            && e.GetCurrentPoint(ResponseList).Properties.IsLeftButtonPressed
            && (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { DataContext: ResponseRow row }
            && _responses is { } responses
            && ReferenceEquals(responses.SelectedRow, row)
            && responses.EditCommand.CanExecute(null))
        {
            e.Handled = true;
            responses.EditCommand.Execute(null);
        }
    }

    // Esc in the export panel: Close, as today's window's Cancel button.
    private void OnExportKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None || _responses?.Export is not { } export)
        {
            return;
        }

        if (export.CloseCommand.CanExecute(null))
        {
            export.CloseCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnResponsesChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ReviewerResponsesList.Export))
        {
            WatchExport();
        }
    }

    private void WatchExport()
    {
        if (_export is not null)
        {
            _export.FocusRequested -= OnExportFocusRequested;
        }

        _export = _responses?.Export;
        if (_export is not null)
        {
            _export.FocusRequested += OnExportFocusRequested;
            OnExportFocusRequested(_export, EventArgs.Empty);
        }
    }

    // The list asked for the keyboard: after layout, the control asked for
    // takes it, shown as the keyboard's.
    private void OnFocusRequested(object? sender, ResponsesFocus part) =>
        Dispatcher.UIThread.Post(() => Focus(part), DispatcherPriority.Background);

    private void Focus(ResponsesFocus part)
    {
        if (!IsEffectivelyVisible)
        {
            return;
        }

        UpdateLayout();
        Control? target = part switch
        {
            ResponsesFocus.List => ListTarget(),
            ResponsesFocus.Export => ExportResponsesButton.IsEffectivelyEnabled ? ExportResponsesButton : null,
            _ => null,
        };
        target ??= AddResponseButton.IsEffectivelyEnabled ? AddResponseButton : null;
        target ??= ListTarget();
        target?.Focus(NavigationMethod.Tab);
    }

    // The export panel opened: its box takes the keyboard, the caret at the start.
    private void OnExportFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(FocusMarkdown, DispatcherPriority.Background);

    private void FocusMarkdown()
    {
        if (!IsEffectivelyVisible || _responses?.Export is null)
        {
            return;
        }

        UpdateLayout();
        if (ResponseExportHost.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(box => box.Name == "ResponseMarkdownBox") is { IsEffectivelyVisible: true } box)
        {
            box.Focus(NavigationMethod.Tab);
            box.ClearSelection();
            box.CaretIndex = 0;
        }
    }

    // The selected row of the list; none selected, the Add button takes the
    // keyboard instead, as the list itself cannot.
    private Control? ListTarget()
    {
        if (!ResponseList.IsEffectivelyVisible || !ResponseList.IsEffectivelyEnabled || ResponseList.ItemCount == 0)
        {
            return null;
        }

        return ResponseList.SelectedItem is { } item && ResponseList.ContainerFromItem(item) is Control container && container.IsEffectivelyVisible
            ? container
            : null;
    }
}
