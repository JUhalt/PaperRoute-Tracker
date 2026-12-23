using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Shared;
using PaperRoute.ViewModels.ManuscriptPage.Versions;

namespace PaperRoute.Desktop.ManuscriptPage.Versions;

// The Versions section's view (VersionsView.axaml), its data context the
// section (ManuscriptSectionViews). Besides its bindings: a double-click on a
// version opens Edit Details, as today's list did; in the edit mode Esc is
// Cancel and Enter, outside the notes, is Add Version or Save Changes, as the
// window's Accept and Cancel buttons were; and the keyboard goes where the
// section asks, once the pane is laid out.
public partial class VersionsView : UserControl
{
    private VersionsSection? _section;

    public VersionsView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble, handledEventsToo: false);
        VersionList.AddHandler(PointerPressedEvent, OnListPressed, RoutingStrategies.Tunnel);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_section is not null)
        {
            _section.FocusRequested -= OnFocusRequested;
        }

        _section = DataContext as VersionsSection;
        if (_section is not null)
        {
            _section.FocusRequested += OnFocusRequested;
        }
    }

    // A double-click on a version opens Edit Details: the second press of the
    // left button, as the journal chooser's list takes it, so the library
    // save's wait holds it (no toolkit gesture). The first press selected it.
    private void OnListPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_section is not null
            && e.ClickCount == 2
            && e.GetCurrentPoint(VersionList).Properties.IsLeftButtonPressed
            && e.Source is Visual source
            && source.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not null)
        {
            Run(_section.EditDetailsCommand);
            e.Handled = true;
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || e.Source is not Visual source)
        {
            return;
        }

        if (e.Key == Key.Enter && source.FindAncestorOfType<ListBox>(includeSelf: true) is { Name: "VersionList" } && _section is not null)
        {
            Run(_section.EditDetailsCommand);
            e.Handled = true;
            return;
        }

        if (e.Key is not (Key.Enter or Key.Escape) || _section?.Editor is not { } editor || !Within(source, "versions-editor"))
        {
            return;
        }

        if (e.Key == Key.Enter && (source is TextBox { AcceptsReturn: true } || source is Button || source.FindAncestorOfType<ComboBox>(includeSelf: true) is not null))
        {
            return;
        }

        Run(e.Key == Key.Enter ? editor.FinishCommand : editor.CancelCommand);
        e.Handled = true;
    }

    // The section asked for the keyboard: once laid out, the control with
    // that automation id takes it, shown as the keyboard's.
    private void OnFocusRequested(object? sender, string automationId) =>
        Dispatcher.UIThread.Post(() => FocusPart(automationId), DispatcherPriority.Background);

    private void FocusPart(string automationId)
    {
        if (!IsEffectivelyVisible)
        {
            return;
        }

        UpdateLayout();
        Control? target = this.GetVisualDescendants().OfType<Control>()
            .FirstOrDefault(control => AutomationProperties.GetAutomationId(control) == automationId && control.IsEffectivelyVisible && control.IsEffectivelyEnabled);
        if (target is ListBox list)
        {
            target = list.SelectedItem is { } item && list.ContainerFromItem(item) is Control row ? row : list;
        }

        StoppedSave.Show(this, target, "LabelProblem", "FileProblem", "StorageProblem");
    }

    private bool Within(Visual source, string className)
    {
        for (Visual? at = source; at is not null && !ReferenceEquals(at, this); at = at.GetVisualParent())
        {
            if (at is Control control && control.Classes.Contains(className))
            {
                return true;
            }
        }

        return false;
    }

    private static void Run(System.Windows.Input.ICommand command)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }
}
