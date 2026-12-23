using System.ComponentModel;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Shell;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.ImportExport;

// The Import & Export page (#434). Its data context is the page's
// ImportExportViewModel. The view's own code is where the keyboard goes
// around the Export panel (EXPORT): to the panel's first control when it
// opens, and back to the command that opened it when it closes, as the
// keyboard went back to today's page after its export window closed. The
// Stage panel (STAGEFILL) is served the same way, and stays open while
// another page shows, so the view also says where the keyboard belongs when
// the page comes back (IKeyboardReturn).
public partial class ImportExportView : UserControl, IKeyboardReturn
{
    private ImportExportViewModel? _page;

    public ImportExportView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Follow(DataContext as ImportExportViewModel);
    }

    private void Follow(ImportExportViewModel? page)
    {
        if (ReferenceEquals(page, _page))
        {
            return;
        }

        if (_page is not null)
        {
            _page.PropertyChanged -= OnPageChanged;
            _page.ExportPanelClosed -= OnExportPanelClosed;
            _page.Stage.PropertyChanged -= OnStageChanged;
            _page.Stage.Closed -= OnStageClosed;
        }

        _page = page;
        if (page is not null)
        {
            page.PropertyChanged += OnPageChanged;
            page.ExportPanelClosed += OnExportPanelClosed;
            page.Stage.PropertyChanged += OnStageChanged;
            page.Stage.Closed += OnStageClosed;
        }
    }

    public Control? KeyboardPlace => _page is { Stage.IsOpen: true } ? StagePanel.KeyboardPlace : null;

    private void OnStageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StageSlot.Panel) && _page?.Stage.Panel is not null)
        {
            Dispatcher.UIThread.Post(() =>
            {
                ImportExportScroller.Offset = default;
                StagePanel.TakeTheKeyboard();
            });
        }
    }

    private void OnStageClosed(object? sender, StageSlotClosedEventArgs e) => ReturnTheKeyboard(e.OpenedBy);

    private void OnPageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ImportExportViewModel.ExportPanel) && _page?.ExportPanel is not null)
        {
            Dispatcher.UIThread.Post(() =>
            {
                ImportExportScroller.Offset = default;
                ExportPanel.FirstControl.Focus(NavigationMethod.Tab);
            });
        }
    }

    private void OnExportPanelClosed(object? sender, ImportExportRow row) => ReturnTheKeyboard(row.AutomationId);

    private void ReturnTheKeyboard(string automationId) =>
        Dispatcher.UIThread.Post(() =>
        {
            // A panel closed because its page was left is out of sight: the
            // keyboard stays in the page shown.
            if (!IsEffectivelyVisible)
            {
                return;
            }

            if (ImportExportSections.GetVisualDescendants().OfType<Button>()
                .FirstOrDefault(button => AutomationProperties.GetAutomationId(button) == automationId) is { } button)
            {
                button.BringIntoView();
                button.Focus(NavigationMethod.Tab);
            }
        });
}
