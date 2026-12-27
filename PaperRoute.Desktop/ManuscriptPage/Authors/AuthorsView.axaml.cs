using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Shared;
using PaperRoute.ViewModels.ManuscriptPage.Authors;

namespace PaperRoute.Desktop.ManuscriptPage.Authors;

// The Authors section's view (AuthorsView.axaml), its data context the
// section (ManuscriptSectionViews). Besides its bindings it has the keys of
// the design's D11 and D12: in an editor, Enter is Done and Esc is Cancel (in
// a New person or New affiliation form, Add and Cancel); on a row's Edit or
// more button, Alt with Up or Down moves the row, as its menu's Move Up and
// Move Down do. And it puts the keyboard where the section asks, once the
// rows are laid out: on the moved row's Edit, on the next row's after a
// Remove, on the person picker of an editor that opens.
public partial class AuthorsView : UserControl
{
    private AuthorsSection? _section;

    public AuthorsView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble, handledEventsToo: false);
        AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Bubble, handledEventsToo: false);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_section is not null)
        {
            _section.FocusRequested -= OnFocusRequested;
        }

        _section = DataContext as AuthorsSection;
        if (_section is not null)
        {
            _section.FocusRequested += OnFocusRequested;
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Source is not Visual source)
        {
            return;
        }

        // The context-menu key (and its Shift with F10) on a row opens the
        // row's more menu, as its button does (D12).
        if ((e.Key == Key.Apps && e.KeyModifiers == KeyModifiers.None) || (e.Key == Key.F10 && e.KeyModifiers == KeyModifiers.Shift))
        {
            if (Within(source, "authors-row-header") is { } header && OpenMenu(header))
            {
                e.Handled = true;
            }

            return;
        }

        if (e.KeyModifiers == KeyModifiers.Alt && e.Key is Key.Up or Key.Down)
        {
            if (Within(source, "authors-row-header")?.DataContext is AuthorRow row)
            {
                Run(e.Key == Key.Up ? row.MoveUpCommand : row.MoveDownCommand);
                e.Handled = true;
            }

            return;
        }

        if (e.KeyModifiers != KeyModifiers.None || e.Key is not (Key.Enter or Key.Escape))
        {
            return;
        }

        switch (Within(source, "authors-form")?.DataContext)
        {
            case NewPersonForm person:
                Run(e.Key == Key.Enter ? person.AddCommand : person.CancelCommand);
                e.Handled = true;
                return;

            case NewAffiliationForm affiliation:
                Run(e.Key == Key.Enter ? affiliation.AddCommand : affiliation.CancelCommand);
                e.Handled = true;
                return;
        }

        if (Within(source, "authors-editor")?.DataContext is AuthorEditor editor)
        {
            Run(e.Key == Key.Enter ? editor.DoneCommand : editor.CancelCommand);
            e.Handled = true;
        }
    }

    // A double-click on a row's line opens its editor, as a double-click on
    // today's list opens Edit (EditManuscriptForm.vb:1511): the second press
    // of the left button, as the Library's table takes it (LibraryView), so
    // the library save's wait holds it. One on the row's buttons is theirs.
    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount % 2 != 0
            || e.Source is not Visual source
            || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
            || Within(source, "authors-row-header") is not { DataContext: AuthorRow row } header)
        {
            return;
        }

        for (Visual? at = source; at is not null && !ReferenceEquals(at, header); at = at.GetVisualParent())
        {
            if (at is Button)
            {
                return;
            }
        }

        Run(row.EditCommand);
        e.Handled = true;
    }

    // The row's more menu, opened at its button while the button is on.
    private static bool OpenMenu(Control header)
    {
        Button? more = header.GetVisualDescendants().OfType<Button>().FirstOrDefault(button => button.Name == "MoreButton");
        if (more is not { IsEffectivelyEnabled: true, IsEffectivelyVisible: true, Flyout: { } menu })
        {
            return false;
        }

        menu.ShowAt(more);
        return true;
    }

    // The section asked for the keyboard: after the rows are laid out, the
    // control asked for takes it, shown as the keyboard's.
    private void OnFocusRequested(object? sender, AuthorFocusRequest request) =>
        Dispatcher.UIThread.Post(() => Focus(request), DispatcherPriority.Background);

    private void Focus(AuthorFocusRequest request)
    {
        if (!IsEffectivelyVisible)
        {
            return;
        }

        UpdateLayout();
        AuthorEditor? editor = request.Row?.Editor;
        Control? target = request.Part switch
        {
            AuthorFocus.AddAuthor => AddAuthor,
            AuthorFocus.Edit => Find("EditButton", request.Row),
            AuthorFocus.Person => editor is { HasPeople: true } ? Find("PersonBox", editor) : Find("NewPersonButton", editor),
            AuthorFocus.Affiliations => editor is { HasAffiliations: true }
                ? Find("AffiliationList", editor)?.GetVisualDescendants().OfType<CheckBox>().LastOrDefault(box => box.IsChecked == true)
                : Find("NewAffiliationButton", editor),
            AuthorFocus.NewPerson => Find("GivenNameBox", editor?.NewPerson),
            AuthorFocus.NewPersonOrcid => Find("OrcidBox", editor?.NewPerson),
            AuthorFocus.NewAffiliation => Find("InstitutionBox", editor?.NewAffiliation),
            AuthorFocus.NewPersonButton => Find("NewPersonButton", editor),
            AuthorFocus.NewAffiliationButton => Find("NewAffiliationButton", editor),
            _ => null,
        };
        StoppedSave.Show(this, target, request.Part switch
        {
            AuthorFocus.Person => ["PersonProblem"],
            AuthorFocus.NewPerson => ["PersonUnfinished"],
            AuthorFocus.NewAffiliation => ["AffiliationUnfinished"],
            _ => [],
        });
    }

    // The control of that name whose data context is the one given.
    private Control? Find(string name, object? context) =>
        context is null ? null
        : this.GetVisualDescendants().OfType<Control>().FirstOrDefault(control => control.Name == name && ReferenceEquals(control.DataContext, context) && control.IsEffectivelyVisible);

    // The nearest control at or above the source with that class, inside
    // this view.
    private Control? Within(Visual source, string className)
    {
        for (Visual? at = source; at is not null && !ReferenceEquals(at, this); at = at.GetVisualParent())
        {
            if (at is Control control && control.Classes.Contains(className))
            {
                return control;
            }
        }

        return null;
    }

    // A command run by a key: only while it can, as its button runs it.
    private static void Run(System.Windows.Input.ICommand command)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }
}