using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Platform;
using PaperRoute.ViewModels.Journals;

namespace PaperRoute.Desktop.Journals;

// The Journals page's view (#431). Everything it shows is bound to the
// JournalsViewModel; the code here is the view's own: the window's launcher
// for the links (AvaloniaPlatformActions), the keyboard put in the box Save
// stopped on and in the first box when Add Journal opens the panel, and
// today's keys: Delete on the list deletes the journal selected
// (JournalLibraryForm.vb's list), Enter in a one-line box saves (the Edit
// journal window's AcceptButton) and Esc in the panel cancels (its
// CancelButton). In an open requirement or metric row (JOURNALROWS), Enter in a
// one-line box or on the check box keeps the row and Esc drops what was typed
// in it, as the requirement and metric windows' own Save and Cancel did; the
// keyboard goes to the row's first box when it opens, and back to the row (or
// to Add Requirement or Add Metric) when it closes.
public partial class JournalsView : UserControl
{
    private JournalsViewModel? _page;

    public JournalsView()
    {
        InitializeComponent();
        MacScreenReader.MarkHeading(PageTitle, MacScreenReader.Applies);
        DataContextChanged += (_, _) => Follow(DataContext as JournalsViewModel);
        JournalList.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Tunnel);
        DetailPanel.AddHandler(KeyDownEvent, OnPanelKeyDown, RoutingStrategies.Tunnel);
    }

    // The boxes, by the field names of JournalRules.
    private Control? BoxFor(string field) => field switch
    {
        JournalRules.NameField => NameBox,
        JournalRules.IssnsField => IssnsBox,
        JournalRules.HomepageField => HomepageBox,
        JournalRules.AimsScopeField => AimsScopeBox,
        JournalRules.InstructionsField => InstructionsBox,
        JournalRules.BoardField => BoardBox,
        JournalRules.PortalField => PortalBox,
        RequirementsEditor.ProblemField => _page?.Editor.Requirements.Open is { } row ? Named<TextBox>(RequirementList, row, "RequirementTitleBox") : null,
        MetricsEditor.ProblemField => _page?.Editor.Metrics.OpenRow is { } row ? ProblemBox(row) : null,
        _ => null,
    };

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        GiveLauncher();
    }

    private void Follow(JournalsViewModel? page)
    {
        if (ReferenceEquals(page, _page))
        {
            return;
        }

        if (_page is not null)
        {
            _page.ProblemShown -= OnProblemShown;
            _page.AddStarted -= OnAddStarted;
            _page.Editor.Requirements.FocusRequested -= OnRequirementFocus;
            _page.Editor.Metrics.FocusRequested -= OnMetricFocus;
        }

        _page = page;
        if (page is not null)
        {
            page.ProblemShown += OnProblemShown;
            page.AddStarted += OnAddStarted;
            page.Editor.Requirements.FocusRequested += OnRequirementFocus;
            page.Editor.Metrics.FocusRequested += OnMetricFocus;
            GiveLauncher();
        }
    }

    // The links open through the launcher of the window the page is in.
    private void GiveLauncher()
    {
        if (_page is { } page && TopLevel.GetTopLevel(this) is { } topLevel)
        {
            page.Platform = new AvaloniaPlatformActions(topLevel);
        }
    }

    private void OnProblemShown(object? sender, string field)
    {
        if (BoxFor(field) is { } box)
        {
            box.BringIntoView();
            box.Focus(NavigationMethod.Tab);
        }
    }

    private void OnAddStarted(object? sender, EventArgs e) =>
        Avalonia.Threading.Dispatcher.UIThread.Post(() => NameBox.Focus(NavigationMethod.Tab));

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || _page is null || e.Key != Key.Delete || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        if (_page.DeleteCommand.CanExecute(null))
        {
            e.Handled = true;
            _ = _page.DeleteCommand.ExecuteAsync(null);
        }
    }

    private void OnPanelKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || _page is null || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        // A popup of the panel keeps its own keys: in the metric list
        // dropped down, or in a box's own menu, Esc closes it and Enter
        // chooses in it, as in today's windows. Neither is the row's key or
        // the panel's, so what was typed stays.
        if (InPopup(e.Source))
        {
            return;
        }

        if (RowOf(e.Source) is { } row)
        {
            OnRowKeyDown(e, row);
            return;
        }

        if (e.Key == Key.Escape && (_page.Editor.IsEdited || _page.IsAdding))
        {
            e.Handled = true;
            Run(_page.CancelCommand);
        }
        else if (e.Key == Key.Enter && e.Source is TextBox { AcceptsReturn: false } && _page.SaveJournalCommand.CanExecute(null))
        {
            e.Handled = true;
            _ = _page.SaveJournalCommand.ExecuteAsync(null);
        }
    }

    // A key in an open row: Enter keeps it (not in the multi-line details,
    // not on a button, not on the metric list), Esc drops what was typed in
    // it.
    private static void OnRowKeyDown(KeyEventArgs e, object row)
    {
        bool keeps = e.Key == Key.Enter && e.Source is TextBox { AcceptsReturn: false } or CheckBox;
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Run(row is RequirementRow requirement ? requirement.CancelCommand : ((MetricRow)row).CancelCommand);
        }
        else if (keeps)
        {
            e.Handled = true;
            Run(row is RequirementRow requirement ? requirement.KeepCommand : ((MetricRow)row).KeepCommand);
        }
    }

    private static void Run(System.Windows.Input.ICommand command)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    // The key came from a popup: from something drawn in one (an item of a
    // dropped-down list, an item of a menu), or from a list's own box while
    // its list is dropped down.
    private static bool InPopup(object? source) =>
        source is ComboBox { IsDropDownOpen: true } ||
        (source is Visual visual && visual.GetSelfAndVisualAncestors().Any(ancestor => ancestor is PopupRoot or OverlayPopupHost));

    // The open row a key came from, if it came from one.
    private static object? RowOf(object? source)
    {
        for (var element = source as StyledElement; element is not null; element = element.Parent)
        {
            if (element is StackPanel panel && panel.Classes.Contains("journals-row-editor"))
            {
                return panel.DataContext is RequirementRow { IsEditing: true } or MetricRow { IsEditing: true } ? panel.DataContext : null;
            }
        }

        return null;
    }

    private void OnRequirementFocus(object? sender, RequirementRow? row) =>
        FocusLater(() => row is null ? AddRequirement
            : row.IsEditing ? Named<TextBox>(RequirementList, row, "RequirementTitleBox")
            : (Control?)Named<Button>(RequirementList, row, "EditRequirement"));

    private void OnMetricFocus(object? sender, MetricRow? row) =>
        FocusLater(() => row is null ? AddMetric
            : row is { IsEditing: true, HasProblem: true } ? ProblemBox(row)
            : row.IsEditing ? (row.Fact is null ? Named<ComboBox>(YourFactList, row, "MetricBox") : Named<TextBox>(YourFactList, row, "MetricValueBox"))
            : row.IsEnteredByYou ? Named<Button>(YourFactList, row, "EditMetric")
            : (Control?)Named<Button>(OpenFactList, row, "RemoveFact"));

    // The box of an open metric its problem is in.
    private TextBox? ProblemBox(MetricRow row) => Named<TextBox>(YourFactList, row, row.ProblemIn switch
    {
        MetricsEditor.NameLabel => "MetricNameBox",
        MetricsEditor.SourceLabel => "MetricSourceBox",
        MetricsEditor.UrlLabel => "MetricUrlBox",
        _ => "MetricValueBox",
    });

    // Once laid out: the row's container exists, and a box just shown can
    // take the keyboard; a control that is off gives it to Add.
    private static void FocusLater(Func<Control?> find) =>
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (find() is { IsEffectivelyEnabled: true, IsEffectivelyVisible: true } control)
            {
                control.BringIntoView();
                control.Focus(NavigationMethod.Tab);
            }
        });

    // A named control in a row's container.
    private static T? Named<T>(ItemsControl list, object row, string name)
        where T : Control =>
        list.ContainerFromItem(row) is { } container
            ? container.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name)
            : null;
}
