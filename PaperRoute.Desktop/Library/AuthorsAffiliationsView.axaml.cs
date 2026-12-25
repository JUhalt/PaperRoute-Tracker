using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Library;

// The Authors & Affiliations view (#430, build 15, LIBAUTHORS). Everything it
// shows is bound to the AuthorsAffiliationsViewModel; the code here is the
// view's own: a double-click on a row opens the panel, as today's lists'
// DoubleClick does (AuthorLibraryForm.vb:255-256, 350-351); the keyboard put
// in the panel's first box when it opens, in the box Save stopped on, and
// back on the list when the panel closes; and today's editor keys: Enter in
// a one-line box saves (the windows' AcceptButton) and Esc cancels (their
// CancelButton). The ORCID panel (LIBORCID) is served as the Import & Export
// page serves its Stage panel: the keyboard goes to its first control when it
// opens and back to ORCID... when it closes, and KeyboardPlace says where the
// keyboard belongs when the page comes back to a panel whose step changed.
public partial class AuthorsAffiliationsView : UserControl
{
    private AuthorsAffiliationsViewModel? _view;

    public AuthorsAffiliationsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Follow(DataContext as AuthorsAffiliationsViewModel);
        AuthorList.AddHandler(PointerPressedEvent, OnAuthorPressed, RoutingStrategies.Tunnel);
        AffiliationList.AddHandler(PointerPressedEvent, OnAffiliationPressed, RoutingStrategies.Tunnel);
        AuthorPanel.AddHandler(KeyDownEvent, OnAuthorPanelKeyDown, RoutingStrategies.Tunnel);
        AffiliationPanel.AddHandler(KeyDownEvent, OnAffiliationPanelKeyDown, RoutingStrategies.Tunnel);
    }

    private void Follow(AuthorsAffiliationsViewModel? view)
    {
        if (ReferenceEquals(view, _view))
        {
            return;
        }

        if (_view is not null)
        {
            _view.ProblemShown -= OnProblemShown;
            _view.EditorOpened -= OnEditorOpened;
            _view.EditorClosed -= OnEditorClosed;
            _view.Stage.PropertyChanged -= OnStageChanged;
            _view.Stage.Closed -= OnStageClosed;
        }

        _view = view;
        if (view is not null)
        {
            view.ProblemShown += OnProblemShown;
            view.EditorOpened += OnEditorOpened;
            view.EditorClosed += OnEditorClosed;
            view.Stage.PropertyChanged += OnStageChanged;
            view.Stage.Closed += OnStageClosed;
        }
    }

    // Where the keyboard belongs while the ORCID panel is open (IKeyboardReturn, through the Library's view).
    public Control? KeyboardPlace => _view is { Stage.IsOpen: true } && OrcidHost.IsEffectivelyVisible ? OrcidPanel.KeyboardPlace : null;

    private void OnStageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StageSlot.Panel) && _view?.Stage.Panel is not null)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                OrcidHost.Offset = default;
                OrcidPanel.TakeTheKeyboard();
            });
        }
    }

    // The panel closed: the keyboard goes back to ORCID..., or to the list
    // where that button is off. A panel closed out of sight leaves the
    // keyboard in the page shown.
    private void OnStageClosed(object? sender, StageSlotClosedEventArgs e) =>
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (!IsEffectivelyVisible)
            {
                return;
            }

            if (OrcidAuthor.IsEffectivelyEnabled && OrcidAuthor.IsEffectivelyVisible)
            {
                OrcidAuthor.Focus(NavigationMethod.Tab);
            }
            else
            {
                OnEditorClosed(this, AuthorsAffiliationsViewModel.AuthorsTab);
            }
        });

    // The boxes, by the field names of AuthorsRules.
    private Control? BoxFor(string field) => field switch
    {
        AuthorsRules.NameField => GivenBox,
        AuthorsRules.OrcidField => OrcidBox,
        AuthorsRules.InstitutionField => InstitutionBox,
        _ => null,
    };

    private void OnProblemShown(object? sender, string field)
    {
        if (BoxFor(field) is { } box)
        {
            box.BringIntoView();
            box.Focus(NavigationMethod.Tab);
        }
    }

    // The first box once the panel shows.
    private void OnEditorOpened(object? sender, int tab) =>
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            TextBox first = tab == AuthorsAffiliationsViewModel.AffiliationsTab ? InstitutionBox : GivenBox;
            first.Focus(NavigationMethod.Tab);
        });

    // The panel's boxes are gone: the keyboard goes back to the list, on the
    // record selected.
    private void OnEditorClosed(object? sender, int tab) =>
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            ListBox list = tab == AuthorsAffiliationsViewModel.AffiliationsTab ? AffiliationList : AuthorList;
            if (!list.IsEffectivelyVisible || !list.IsEffectivelyEnabled)
            {
                return;
            }

            if (list.SelectedItem is { } selected)
            {
                list.ScrollIntoView(selected);
                if (list.ContainerFromItem(selected) is { } container)
                {
                    container.Focus(NavigationMethod.Tab);
                    return;
                }
            }

            list.Focus(NavigationMethod.Tab);
        });

    private void OnAuthorPressed(object? sender, PointerPressedEventArgs e)
    {
        if (IsDoubleClickOnRow(AuthorList, e) is ReusableAuthorRow row && _view is { } view)
        {
            e.Handled = true;
            view.SelectedAuthor = row;
            view.EditAuthorCommand.Execute(null);
        }
    }

    private void OnAffiliationPressed(object? sender, PointerPressedEventArgs e)
    {
        if (IsDoubleClickOnRow(AffiliationList, e) is ReusableAffiliationRow row && _view is { } view)
        {
            e.Handled = true;
            view.SelectedAffiliation = row;
            view.EditAffiliationCommand.Execute(null);
        }
    }

    // The second press of the left button on a row: the row's record.
    private static object? IsDoubleClickOnRow(ListBox list, PointerPressedEventArgs e) =>
        e.ClickCount % 2 == 0
        && e.GetCurrentPoint(list).Properties.IsLeftButtonPressed
        && (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { DataContext: { } row }
            ? row
            : null;

    private void OnAuthorPanelKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || _view is not { } view || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        if (e.Key == Key.Escape && view.IsAuthorOpen)
        {
            e.Handled = true;
            view.CancelAuthorCommand.Execute(null);
        }
        else if (e.Key == Key.Enter && e.Source is TextBox { AcceptsReturn: false } && view.SaveAuthorCommand.CanExecute(null))
        {
            e.Handled = true;
            _ = view.SaveAuthorCommand.ExecuteAsync(null);
        }
    }

    private void OnAffiliationPanelKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || _view is not { } view || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        if (e.Key == Key.Escape && view.IsAffiliationOpen)
        {
            e.Handled = true;
            view.CancelAffiliationCommand.Execute(null);
        }
        else if (e.Key == Key.Enter && e.Source is TextBox { AcceptsReturn: false } && view.SaveAffiliationCommand.CanExecute(null))
        {
            e.Handled = true;
            _ = view.SaveAffiliationCommand.ExecuteAsync(null);
        }
    }
}
