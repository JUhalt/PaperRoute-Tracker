using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.ManuscriptPage.Readiness;

namespace PaperRoute.Desktop.ManuscriptPage.Readiness;

// The Readiness & Packets section's view (ReadinessView.axaml), its data
// context the section (ManuscriptSectionViews). Besides its bindings: in the
// notes editor Enter is Save Notes and Esc is Cancel, as the Readiness Notes
// window's Accept and Cancel buttons were (Enter with a modifier key held
// starts a new line in the notes); and the keyboard goes where the section
// asks, once the pane is laid out: into the notes with the caret after the
// saved text and nothing selected, as today's window opens
// (ReadinessItemNotesForm.vb, #266), and back to Notes... when the editor
// closes. The notes are scrolled into view with Save Notes and Cancel under
// them, as today's window shows all three.
public partial class ReadinessView : UserControl
{
    private ReadinessSection? _section;

    public ReadinessView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnNotesKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble, handledEventsToo: false);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_section is not null)
        {
            _section.FocusRequested -= OnFocusRequested;
        }

        _section = DataContext as ReadinessSection;
        if (_section is not null)
        {
            _section.FocusRequested += OnFocusRequested;
        }
    }

    // Enter in the notes keeps them, before the box takes the key as a new line.
    private void OnNotesKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter
            && e.KeyModifiers == KeyModifiers.None
            && e.Source is TextBox { Name: "NotesBox" }
            && _section?.Editor is { } editor)
        {
            Run(editor.SaveCommand);
            e.Handled = true;
        }
    }

    // Esc anywhere in the notes editor is Cancel; Enter on its instructions is Save Notes.
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None
            || e.Key is not (Key.Enter or Key.Escape)
            || e.Source is not Visual source
            || _section?.Editor is not { } editor
            || !Within(source, "readiness-notes"))
        {
            return;
        }

        if (e.Key == Key.Enter && source is Button)
        {
            return;
        }

        Run(e.Key == Key.Enter ? editor.SaveCommand : editor.CancelCommand);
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
        target?.Focus(NavigationMethod.Tab);
        if (target is TextBox box)
        {
            box.CaretIndex = box.Text?.Length ?? 0;
            box.ClearSelection();
            Named("SaveNotes")?.BringIntoView();
            UpdateLayout();
            box.BringIntoView();
        }
    }

    private Control? Named(string name) =>
        this.GetVisualDescendants().OfType<Control>().FirstOrDefault(control => control.Name == name && control.IsEffectivelyVisible);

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
