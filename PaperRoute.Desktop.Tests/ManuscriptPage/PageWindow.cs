using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// The app's window (BoardWindow, App.CreateShell) showing the manuscript
// page, with the lookups, keys and question answers the page's view tests
// share. Made and closed inside Headless.Run. Closing it first drops what
// is unsaved on the page and answers any question Cancel, so the close
// asks nothing.
internal sealed class PageWindow : IDisposable
{
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    private PageWindow(BoardWindow board) => Board = board;

    public BoardWindow Board { get; }

    public Window Window => Board.Window;

    public ManuscriptEditorViewModel Page =>
        Board.Shell.Navigator.CurrentPage as ManuscriptEditorViewModel
        ?? throw new AssertFailedException($"The page shown is {Board.Shell.Navigator.CurrentPage?.GetType().Name}, not the manuscript page.");

    public ManuscriptPageView View =>
        Window.GetVisualDescendants().OfType<ManuscriptPageView>().SingleOrDefault(view => view.IsVisible)
        ?? throw new AssertFailedException("No manuscript page is shown.");

    public TextBox TitleBox => Part<TextBox>("TitleBox");

    // The question window the page owns, if one shows.
    public Window? Question => Window.OwnedWindows.FirstOrDefault(owned => owned.IsVisible);

    public object? Focused => FocusWalk.Focused(Window);

    public string FocusedId => Id(Focused as Control);

    // The window over the session, the Board shown, at 1280x800 unless a size
    // is given; then, with an id, the manuscript page at that manuscript.
    public static PageWindow Show(ILibrarySession session, Guid? id = null, Avalonia.Styling.ThemeVariant? variant = null, double width = 1280, double height = 800)
    {
        var window = new PageWindow(BoardWindow.Show(session, variant, width, height));
        if (id is Guid manuscript)
        {
            window.Go(new PageRequest(PageKey.Manuscript, manuscript));
        }

        return window;
    }

    public static string Id(Control? control) =>
        control is null ? "nothing"
        : AutomationProperties.GetAutomationId(control) is { Length: > 0 } id ? id
        : control.Name ?? control.GetType().Name;

    public void Go(PageRequest request)
    {
        Task<bool> moved = Board.Shell.Navigator.GoAsync(request);
        Assert.IsTrue(BoardWindow.WaitFor(() => moved.IsCompleted, Limit), $"The navigator did not finish showing {request}.");
        Assert.IsTrue(moved.Result, $"The navigator did not show {request}.");
        Dispatcher.UIThread.RunJobs();
    }

    // A control of the page shown by name, the section's included.
    public T Part<T>(string name)
        where T : Control =>
        View.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name)
        ?? throw new AssertFailedException($"The manuscript page has no {typeof(T).Name} named {name}.");

    public TabStripItem SelectedTab() => View.SelectedTab() ?? throw new AssertFailedException("No section tab is selected.");

    // Clicks the section's tab in the strip, as a person does.
    public void ClickTab(string name)
    {
        TabStripItem tab = Part<TabStrip>("SectionTabs").GetVisualDescendants().OfType<TabStripItem>()
            .FirstOrDefault(item => AutomationProperties.GetName(item) == name)
            ?? throw new AssertFailedException($"The section strip has no tab named {name}.");
        Click(tab);
        Dispatcher.UIThread.RunJobs();
    }

    // What the closed list box shows: the texts of its visible parts.
    public static string Shown(ComboBox box)
    {
        ArgumentNullException.ThrowIfNull(box);
        return string.Join(" ", box.GetVisualDescendants().OfType<TextBlock>()
            .Where(text => text.IsEffectivelyVisible && !string.IsNullOrEmpty(text.Text))
            .Select(text => text.Text));
    }

    public void Press(Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Keyboard.Press(Window, key, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    public void Click(Control control) => Board.Click(control);

    // Types into the title box with the caret at its end.
    public void TypeInTitle(string text)
    {
        TextBox box = TitleBox;
        box.Focus(NavigationMethod.Tab);
        box.CaretIndex = box.Text?.Length ?? 0;
        box.ClearSelection();
        Dispatcher.UIThread.RunJobs();
        Keyboard.Type(Window, text);
        Dispatcher.UIThread.RunJobs();
    }

    // Waits for the page's question; null if none came.
    public Window? WaitForQuestion() =>
        BoardWindow.WaitFor(() => Question is not null, Limit) ? Question : null;

    // Answers the question with a plain key, and lets what follows run.
    public void Answer(Key key)
    {
        Window question = WaitForQuestion() ?? throw new AssertFailedException("No question showed.");
        KeyDown(question, key);
        Settle();
    }

    // A key's press alone: the press closes the question window, so its
    // release would reach a window already gone.
    public static void KeyDown(Window question, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        ArgumentNullException.ThrowIfNull(question);
        string? symbol = key is >= Key.A and <= Key.Z ? key.ToString().ToLowerInvariant() : key == Key.Enter ? "\r" : null;
        PhysicalKey physical = key switch
        {
            Key.Enter => PhysicalKey.Enter,
            Key.Escape => PhysicalKey.Escape,
            _ => Enum.Parse<PhysicalKey>(key.ToString()),
        };
        question.KeyPress(key, modifiers, physical, symbol);
        Dispatcher.UIThread.RunJobs();
    }

    // Runs the interface thread's work until no question shows and the
    // page's save has ended.
    public void Settle()
    {
        BoardWindow.WaitFor(() => Question is null && !(Board.Shell.Navigator.CurrentPage is ManuscriptEditorViewModel { IsSaving: true }), Limit);
        Dispatcher.UIThread.RunJobs();
    }

    // The page's save, waited for to its end.
    public void WaitForSave() =>
        Assert.IsTrue(BoardWindow.WaitFor(() => !Page.IsSaving, Limit), "The save did not end.");

    public void Dispose()
    {
        foreach (Window owned in Window.OwnedWindows.ToList())
        {
            owned.Close();
        }

        Dispatcher.UIThread.RunJobs();
        if (Board.Shell.Navigator.CurrentPage is ManuscriptEditorViewModel { IsSaving: false, HasUnsavedWork: true } page)
        {
            page.Abandon();
        }

        Board.Dispose();
        Dispatcher.UIThread.RunJobs();
    }
}
