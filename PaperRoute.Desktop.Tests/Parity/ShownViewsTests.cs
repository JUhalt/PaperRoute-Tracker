using Avalonia.Controls;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Errors;
using PaperRoute.Desktop.Modal.DeleteManuscript;
using PaperRoute.Desktop.Modal.Question;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Startup;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Legibility;

namespace PaperRoute.Desktop.Tests.Parity;

// The other end of ParityMapTests.EveryBuiltStateMatchesTheCodeCatalog (#436).
// That test starts from the target map: a surface marked built has a factory,
// so the sweeps walk it. This one starts from the app: every control class it
// has (views, windows and the parts it draws itself) is shown by a subject of
// the sweeps, or is named here with the reason. Without it a view that no map
// row names, or that its surface only holds hidden, passes every sweep unseen;
// on December 25, 2026 the Board's welcome, the question window and the
// start-up message window did.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class ShownViewsTests : StorageCheckedTests
{
    // A window cannot stand inside the sweeps' own window, so a subject shows
    // its content. The subject's name, or its key when it has states.
    private static readonly IReadOnlyDictionary<string, string> s_windowsShownByTheirContent = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Name(typeof(MainWindow))] = "Window/ExampleLibrary",
        [Name(typeof(StartupFailureWindow))] = "Modal/StartupFailure",
        [Name(typeof(RestoreConfirmationWindow))] = "Modal/RestoreConfirmation",
        [Name(typeof(DeleteManuscriptWindow))] = "Modal/DeleteManuscript",
        [Name(typeof(UnexpectedErrorWindow))] = "Modal/UnexpectedError",
        [Name(typeof(QuestionWindow))] = "Modal/Question",
        [Name(typeof(StartupMessageWindow))] = "Modal/StartupMessage",
    };

    // Classes no subject shows, each with its reason.
    private static readonly IReadOnlyDictionary<string, string> s_shownByNoSubject = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Name(typeof(PageBeingBuiltView))] = "The stand-in for a page not built yet. PageCatalog.Standard gives every page its own view, so the app shows it nowhere; only the tests' stand-in pages use it.",
    };

    public TestContext TestContext { get; set; } = null!;

    // Fails when a control class of the app is visible in no subject and is
    // not named above, or is named although a subject shows it, is not in the
    // app any more, has no reason, or stands for a subject that is gone.
    [TestMethod]
    public void EveryViewOfTheAppIsShownByASweepOrNamed()
    {
        string[] classes = [.. typeof(App).Assembly.GetTypes().Where(type => !type.IsAbstract && typeof(Control).IsAssignableFrom(type)).Select(Name).Order(StringComparer.Ordinal)];
        var shown = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (SweepSubject subject in Sweep.Subjects)
        {
            string[] seen = Sweep.Show(subject, ThemeCase.Light, (_, view) => view.GetSelfAndVisualDescendants().OfType<Control>()
                .Where(control => control.IsEffectivelyVisible && control.Bounds is { Width: > 0, Height: > 0 })
                .Select(control => Name(control.GetType())).Distinct().ToArray());
            foreach (string name in seen.Intersect(classes, StringComparer.Ordinal))
            {
                shown.TryAdd(name, subject.Name);
            }
        }

        string[] subjects = [.. Sweep.Subjects.Select(subject => subject.Name)];
        TestContext.WriteLine($"{classes.Length} control classes, {shown.Count} shown by the sweeps' {subjects.Length} subjects.");
        List<string> findings = Findings(classes, shown.Keys, subjects, s_windowsShownByTheirContent, s_shownByNoSubject);
        Assert.IsEmpty(findings, Environment.NewLine + string.Join(Environment.NewLine, findings));

        // The check sees each kind of fault.
        string[] without = [.. shown.Keys.Where(name => name != Name(typeof(BoardView)))];
        Assert.HasCount(1, Findings(classes, without, subjects, s_windowsShownByTheirContent, s_shownByNoSubject), "A view no subject shows is reported.");
        Assert.HasCount(s_shownByNoSubject.Count, Findings(classes, shown.Keys, subjects, s_windowsShownByTheirContent, new Dictionary<string, string>()), "A view with no reason is reported.");
        Assert.HasCount(1, Findings(classes, shown.Keys, subjects, s_windowsShownByTheirContent, With(s_shownByNoSubject, Name(typeof(BoardView)), "It is shown.")), "A named view that is shown is reported.");
        Assert.HasCount(1, Findings(classes, shown.Keys, subjects, s_windowsShownByTheirContent, With(s_shownByNoSubject, "PaperRoute.Desktop.GoneView", "It is gone.")), "A named view that is gone is reported.");
        Assert.HasCount(1, Findings(classes, shown.Keys, subjects, s_windowsShownByTheirContent, With(s_shownByNoSubject, Name(typeof(PageBeingBuiltView)), " ")), "An empty reason is reported.");
        Assert.HasCount(1, Findings(classes, shown.Keys, subjects, With(s_windowsShownByTheirContent, Name(typeof(MainWindow)), "Window/Gone"), s_shownByNoSubject), "A window whose subject is gone is reported.");
    }

    private static List<string> Findings(
        IReadOnlyCollection<string> classes, IReadOnlyCollection<string> shown, IReadOnlyCollection<string> subjects,
        IReadOnlyDictionary<string, string> windows, IReadOnlyDictionary<string, string> named)
    {
        var findings = new List<string>();
        foreach (string name in classes.Where(name => !shown.Contains(name) && !windows.ContainsKey(name) && !named.ContainsKey(name)))
        {
            findings.Add($"{name} is visible in no subject of the sweeps, so no legibility, name or font check reads it: give it a surface in TargetSurfaceCatalog (or a subject in Sweep), or name it here with the reason.");
        }

        foreach (string name in windows.Keys.Concat(named.Keys))
        {
            if (!classes.Contains(name))
            {
                findings.Add($"{name} is named here, but the app has no such control.");
            }
            else if (shown.Contains(name))
            {
                findings.Add($"{name} is named here, but a subject shows it.");
            }
        }

        findings.AddRange(windows.Where(pair => !subjects.Any(subject => subject == pair.Value || subject.StartsWith(pair.Value + "/", StringComparison.Ordinal)))
            .Select(pair => $"{pair.Key} is shown by \"{pair.Value}\", which is no subject of the sweeps."));
        findings.AddRange(named.Where(pair => string.IsNullOrWhiteSpace(pair.Value)).Select(pair => $"{pair.Key} is named here with no reason."));
        return findings;
    }

    private static Dictionary<string, string> With(IReadOnlyDictionary<string, string> pairs, string key, string value) =>
        new(pairs, StringComparer.Ordinal) { [key] = value };

    private static string Name(Type type) => type.FullName ?? type.Name;
}
