using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Platform;
using PaperRoute.Desktop.Shared;
using PaperRoute.Desktop.Shell;
using PaperRoute.ViewModels.Journals;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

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
// to Add Requirement or Add Metric) when it closes. After a save it is where
// it was, though the rows are built anew.
//
// Look Up Facts (JOURNALFACTS): the keyboard goes into the Stage panel when it
// opens and back to the button that opened it when it closes, as it went back
// to today's window after its dialog; Enter in the name box finds, and a
// double-click on a journal found looks it up (JournalFactsForm.vb:126-129,
// 159). The panel stays open while another page shows, so the view also says
// where the keyboard belongs when the page comes back (IKeyboardReturn).
public partial class JournalsView : UserControl, IKeyboardReturn
{
    private JournalsViewModel? _page;

    // Where the keyboard was when a save began: the control, or for a
    // button of a checklist or metric row its list, row and name, because the
    // rows are built anew from the saved journal.
    private Func<Control?>? _beforeSave;
    private bool _beforeSaveShown;

    public JournalsView()
    {
        InitializeComponent();
        MacScreenReader.MarkHeading(PageTitle, MacScreenReader.Applies);
        DataContextChanged += (_, _) => Follow(DataContext as JournalsViewModel);
        JournalList.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Tunnel);
        DetailPanel.AddHandler(KeyDownEvent, OnPanelKeyDown, RoutingStrategies.Tunnel);
        StageScroller.AddHandler(PointerPressedEvent, OnStagePressed, RoutingStrategies.Tunnel);
    }

    public Control? KeyboardPlace => _page is { Stage.IsOpen: true } ? StagePanel.KeyboardPlace : null;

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
            _page.EditDropping -= OnEditDropping;
            _page.PropertyChanged -= OnPageChanged;
            _page.Editor.Requirements.FocusRequested -= OnRequirementFocus;
            _page.Editor.Metrics.FocusRequested -= OnMetricFocus;
            _page.Stage.PropertyChanged -= OnStageChanged;
            _page.Stage.Closed -= OnStageClosed;
        }

        _page = page;
        if (page is not null)
        {
            page.ProblemShown += OnProblemShown;
            page.AddStarted += OnAddStarted;
            page.EditDropping += OnEditDropping;
            page.PropertyChanged += OnPageChanged;
            page.Editor.Requirements.FocusRequested += OnRequirementFocus;
            page.Editor.Metrics.FocusRequested += OnMetricFocus;
            page.Stage.PropertyChanged += OnStageChanged;
            page.Stage.Closed += OnStageClosed;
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
        UpdateLayout();
        StoppedSave.Show(this, BoxFor(field), LineFor(field));
    }

    // The line under a box, by the same names; an open row has one for all its boxes.
    private static string LineFor(string field) => field switch
    {
        JournalRules.NameField => "NameProblem",
        JournalRules.IssnsField => "IssnsProblem",
        JournalRules.HomepageField => "HomepageProblem",
        JournalRules.AimsScopeField => "AimsScopeProblem",
        JournalRules.InstructionsField => "InstructionsProblem",
        JournalRules.BoardField => "BoardProblem",
        JournalRules.PortalField => "PortalProblem",
        RequirementsEditor.ProblemField => "RequirementProblem",
        _ => "MetricProblem",
    };

    // A save turns every button of the panel off and shows the saved journal
    // once it has ended: the keyboard goes back to where it was.
    private void OnPageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(JournalsViewModel.IsSaving) || _page is null)
        {
            return;
        }

        if (_page.IsSaving)
        {
            RememberPlace();
        }
        else
        {
            Dispatcher.UIThread.Post(ReturnAfterSave);
        }
    }

    private void RememberPlace()
    {
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control;
        _beforeSaveShown = focused?.Classes.Contains(":focus-visible") == true;
        _beforeSave = focused is not null && this.IsVisualAncestorOf(focused) ? PlaceOf(focused) : null;
    }

    // Dropped edits take the control with the keyboard away: the row it was
    // in, the panel of a new journal, or the notice's Discard. It goes back
    // to where it was if that is still there, else to the journal in the
    // list, else to Add Journal.
    private void OnEditDropping(object? sender, EventArgs e)
    {
        RememberPlace();
        Dispatcher.UIThread.Post(ReturnAfterDrop);
    }

    private void ReturnAfterDrop()
    {
        ReturnAfterSave();
        if (!IsEffectivelyVisible || TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not null)
        {
            return;
        }

        UpdateLayout();
        Control next = JournalList.SelectedItem is { } journal && JournalList.ContainerFromItem(journal) is { } row ? row : AddJournal;
        next.Focus(_beforeSaveShown ? NavigationMethod.Tab : NavigationMethod.Unspecified);
    }

    private void ReturnAfterSave()
    {
        Func<Control?>? place = _beforeSave;
        _beforeSave = null;
        if (place is null || !IsEffectivelyVisible || TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not null)
        {
            return;
        }

        UpdateLayout();
        if (place() is { IsEffectivelyEnabled: true, IsEffectivelyVisible: true } control)
        {
            control.Focus(_beforeSaveShown ? NavigationMethod.Tab : NavigationMethod.Unspecified);
        }
    }

    // How a control is found again after a save.
    private Func<Control?> PlaceOf(Control control)
    {
        foreach (ItemsControl list in (ItemsControl[])[RequirementList, YourFactList, OpenFactList])
        {
            for (int index = 0; index < list.ItemCount; index++)
            {
                if (control.Name is { } name && list.ContainerFromIndex(index) is { } row && row.IsVisualAncestorOf(control))
                {
                    int at = index;
                    return () => Named<Control>(list, at, name);
                }
            }
        }

        return () => control;
    }

    private void OnAddStarted(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() => NameBox.Focus(NavigationMethod.Tab));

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

        // Look Up Facts is open: Enter in its name box finds, as today's;
        // every other key is the Stage panel's own.
        if (_page.Stage.IsOpen)
        {
            if (e.Key == Key.Enter && e.Source is TextBox { Name: "FactsNameBox", DataContext: LookUpFactsSearch search })
            {
                e.Handled = true;
                Run(search.FindCommand);
            }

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
            _page.CancelOrAsk();
        }
        else if (e.Key == Key.Enter && e.Source is TextBox { AcceptsReturn: false } && _page.SaveJournalCommand.CanExecute(null))
        {
            e.Handled = true;
            _ = _page.SaveJournalCommand.ExecuteAsync(null);
        }
    }

    // == Look Up Facts (#431, build 16, JOURNALFACTS) ==
    // The panel opened: it shows from its top, and takes the keyboard.
    private void OnStageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StageSlot.Panel) && _page?.Stage.Panel is not null)
        {
            Dispatcher.UIThread.Post(() =>
            {
                StageScroller.Offset = default;
                StagePanel.TakeTheKeyboard();
            });
        }
    }

    // The panel closed: the keyboard goes back to the button that opened it,
    // else to the journal in the list. A panel closed because its page was
    // left is out of sight: the keyboard stays in the page shown.
    private void OnStageClosed(object? sender, StageSlotClosedEventArgs e) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (!IsEffectivelyVisible)
            {
                return;
            }

            UpdateLayout();

            // After Read Author Instructions, the first requirement it added,
            // as the checklist selected it (JournalEditForm.vb:917); else the
            // button (ASSISTBASE).
            Button opener = e.OpenedBy == JournalsViewModel.ReadInstructionsId ? ReadAuthorInstructions : LookUpFacts;
            Button? added = opener == ReadAuthorInstructions && _page?.FirstAdded is { } first ? Named<Button>(RequirementList, first, "EditRequirement") : null;
            Control next = added is { IsEffectivelyEnabled: true, IsEffectivelyVisible: true } ? added
                : opener is { IsEffectivelyEnabled: true, IsEffectivelyVisible: true } ? opener
                : JournalList.SelectedItem is { } journal && JournalList.ContainerFromItem(journal) is { } row ? row
                : AddJournal;
            next.BringIntoView();
            next.Focus(NavigationMethod.Tab);
        });

    // The name search's Stop goes away once the search has ended, pressed or
    // not: the keyboard that was on it goes to Find beside it, instead of
    // being nowhere.
    private void OnStopSearchLostFocus(object? sender, FocusChangedEventArgs e)
    {
        if (sender is not Button { Parent: Panel row } stop)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (!(stop.IsEffectivelyEnabled && stop.IsEffectivelyVisible)
                && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is null
                && row.Children.OfType<Button>().FirstOrDefault(button => button.Name == "FactsFind") is { IsEffectivelyEnabled: true, IsEffectivelyVisible: true } find)
            {
                find.Focus(NavigationMethod.Tab);
            }
        });
    }

    // The second press of the left button on a journal found: it is picked
    // and looked up, as today's double-click.
    private void OnStagePressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount % 2 == 0
            && e.GetCurrentPoint(StageScroller).Properties.IsLeftButtonPressed
            && (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { DataContext: LookUpFactsMatch match } item
            && item.FindAncestorOfType<ListBox>() is { DataContext: LookUpFactsSearch search }
            && _page?.Stage.Panel is { } panel)
        {
            e.Handled = true;
            search.Picked = match;
            Run(panel.RunCommand);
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

    private void OnRequirementFocus(object? sender, RequirementRow? row)
    {
        int at = row is null || _page is null ? -1 : _page.Editor.Requirements.Rows.IndexOf(row);
        FocusLater(
            () => row is null ? AddRequirement
            : row.IsEditing ? Named<TextBox>(RequirementList, row, "RequirementTitleBox")
            : (Control?)Named<Button>(RequirementList, row, "EditRequirement"),
            () => at < 0 ? AddRequirement : Named<Button>(RequirementList, at, "EditRequirement"),
            LineFor(RequirementsEditor.ProblemField));
    }

    private void OnMetricFocus(object? sender, MetricRow? row)
    {
        bool yours = row is not { IsEnteredByYou: false };
        int at = row is null || _page is null ? -1 : (yours ? _page.Editor.Metrics.YourRows : _page.Editor.Metrics.OpenRows).IndexOf(row);
        FocusLater(
            () => row is null ? AddMetric
            : row is { IsEditing: true, HasProblem: true } ? ProblemBox(row)
            : row.IsEditing ? (row.Fact is null ? Named<ComboBox>(YourFactList, row, "MetricBox") : Named<TextBox>(YourFactList, row, "MetricValueBox"))
            : row.IsEnteredByYou ? Named<Button>(YourFactList, row, "EditMetric")
            : (Control?)Named<Button>(OpenFactList, row, "RemoveFact"),
            () => at < 0 ? AddMetric : yours ? Named<Button>(YourFactList, at, "EditMetric") : Named<Button>(OpenFactList, at, "RemoveFact"),
            LineFor(MetricsEditor.ProblemField));
    }

    // The box of an open metric its problem is in.
    private TextBox? ProblemBox(MetricRow row) => Named<TextBox>(YourFactList, row, row.ProblemIn switch
    {
        MetricsEditor.NameLabel => "MetricNameBox",
        MetricsEditor.SourceLabel => "MetricSourceBox",
        MetricsEditor.UrlLabel => "MetricUrlBox",
        _ => "MetricValueBox",
    });

    // Once laid out: the row's container exists, and a box just shown can
    // take the keyboard. A row Save kept is built anew when the save has
    // ended, so then it is found again by its place in the list.
    private void FocusLater(Func<Control?> find, Func<Control?> again, string line) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (_page is { IsSaving: true })
            {
                _beforeSave = again;
                _beforeSaveShown = true;
            }
            else if ((find() ?? again()) is { IsEffectivelyEnabled: true, IsEffectivelyVisible: true } control)
            {
                StoppedSave.Show(this, control, line);
            }
        });

    // A named control of the row at a place in the list.
    private static T? Named<T>(ItemsControl list, int index, string name)
        where T : Control =>
        list.ContainerFromIndex(index)?.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name);

    // A named control in a row's container.
    private static T? Named<T>(ItemsControl list, object row, string name)
        where T : Control =>
        list.ContainerFromItem(row) is { } container
            ? container.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name)
            : null;
}
