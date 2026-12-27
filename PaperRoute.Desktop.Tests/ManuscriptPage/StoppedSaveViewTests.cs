using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage.Authors;
using PaperRoute.Desktop.Tests.ManuscriptPage.NewManuscript;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Authors;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Readiness;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Versions;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// Save with an inline editor open that it does not keep (#587, MACKEYS 3):
// the keyboard goes to the editor, and the line that says why nothing was
// saved is in view with the control that has it, at the window's own size
// and at its smallest. The page is the app's own window over a library in
// memory.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class StoppedSaveViewTests : StorageCheckedTests
{
    // The editor, its section and tab, the control that takes the keyboard and the line.
    private static readonly (string Kind, string Section, string? Tab, string Target, string Line)[] s_editors =
    [
        ("decision", SubmissionsSection.SectionKey, "DecisionsTab", "DecisionSave", "DecisionUnfinished"),
        ("reviewer comment", SubmissionsSection.SectionKey, "ReviewerResponsesTab", "ResponseSave", "ResponseUnfinished"),
        ("correspondence item", SubmissionsSection.SectionKey, "CorrespondenceTab", "CorrespondenceSave", "CorrespondenceUnfinished"),
        ("submission", SubmissionsSection.SectionKey, null, "EditorSave", "EditorUnfinished"),
        ("submission's deadline", SubmissionsSection.SectionKey, null, "DeadlineSetBox", "DeadlineUnfinished"),
        ("revision deadline", OverviewSection.SectionKey, null, "DecisionSave", "DecisionUnfinished"),
        ("shortlisted journal", OverviewSection.SectionKey, null, "CandidateOk", "CandidateUnfinished"),
        ("related link", OverviewSection.SectionKey, null, "LinkDone", "LinkUnfinished"),
        ("version with no label", VersionsSection.SectionKey, null, "LabelBox", "LabelProblem"),
        ("packet", ReadinessSection.SectionKey, null, "PacketEditorSave", "PacketEditorUnfinished"),
        ("packet file", ReadinessSection.SectionKey, null, "PacketFileEditorSave", "PacketFileEditorUnfinished"),
        ("new journal", OverviewSection.SectionKey, null, "NewName", "NameProblem"),
        ("new journal of Readiness", ReadinessSection.SectionKey, null, "NewName", "NameProblem"),
        ("new person", AuthorsSection.SectionKey, null, "GivenNameBox", "PersonUnfinished"),
    ];

    [TestMethod]
    [DataRow(1208.0, 726.0)]
    [DataRow(960.0, 680.0)]
    public void TheLineThatSaysWhyIsInViewWithTheControlThatHasTheKeyboard(double width, double height)
    {
        var problems = new List<string>();
        foreach ((string kind, string section, string? tab, string target, string line) in s_editors)
        {
            using var session = new AuthorsTestSession([OpenEditors.Paper()], OpenEditors.People());
            problems.AddRange(Headless.Run(() =>
            {
                using PageWindow window = PageWindow.Show(session, width: width, height: height);
                window.Go(new PageRequest(PageKey.Manuscript, session.Manuscripts[0].Id, section));
                if (tab is not null)
                {
                    TabStripItem item = window.Part<TabStripItem>(tab);
                    item.BringIntoView();
                    Dispatcher.UIThread.RunJobs();
                    window.Click(item);
                }

                OpenEditors.Type(window.Page, kind);
                Dispatcher.UIThread.RunJobs();
                return StopSave(window, kind, target, line);
            }));
        }

        Assert.IsEmpty(problems, Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    // The same for a title page pasted on a new manuscript's page and not used.
    [TestMethod]
    [DataRow(1208.0, 726.0, DisplayName = "TitlePageAt1208")]
    [DataRow(960.0, 680.0, DisplayName = "TitlePageAt960")]
    public void ATitlePageNotUsedSaysWhyInView(double width, double height)
    {
        using var session = new NewPageSession();
        List<string> problems = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, width: width, height: height);
            Assert.IsTrue(window.Board.Shell.Navigator.GoAsync(PageRequest.NewManuscript()).GetAwaiter().GetResult());
            Dispatcher.UIThread.RunJobs();
            OverviewSection overview = window.Page.Sections.OfType<OverviewSection>().Single();
            window.Page.Copy.Edit(record => record.Title = "A Study of Pages");
            overview.TitlePage.OpenCommand.Execute(null);
            overview.TitlePage.SourceText = "A Study of Title Pages";
            Dispatcher.UIThread.RunJobs();
            string target = window.Part<Button>("UseTitlePage").IsEffectivelyEnabled ? "UseTitlePage" : "CancelTitlePage";
            return StopSave(window, "title page", target, "TitlePageUnfinished");
        });

        Assert.IsEmpty(problems, Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    private static List<string> StopSave(PageWindow window, string kind, string target, string line)
    {
        var found = new List<string>();
        window.Press(Key.S, RawInputModifiers.Control);
        window.WaitForSave();
        Dispatcher.UIThread.RunJobs();
        if (!window.Page.HasUnsavedWork)
        {
            found.Add($"{kind}: Save did not stop.");
        }

        string focused = (window.Focused as Control)?.Name ?? window.FocusedId;
        if (focused != target)
        {
            found.Add($"{kind}: the keyboard is on {focused}, not on {target}.");
        }

        Control button = window.Part<Control>(target);
        TextBlock words = window.View.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(block => block.Name == line && block.IsEffectivelyVisible)
            ?? throw new AssertFailedException($"{kind}: no {line} is shown.");
        found.AddRange(new[] { OutOfView(button), OutOfView(words) }.OfType<string>().Select(problem => kind + ": " + problem));
        return found;
    }

    // Where a control lies in the scrolled part it is in, when it is not
    // wholly in view.
    internal static string? OutOfView(Control control)
    {
        foreach (ScrollContentPresenter view in control.GetVisualAncestors().OfType<ScrollContentPresenter>())
        {
            Rect at = new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(view)
                ?? throw new AssertFailedException($"{control.Name} is not in the scrolled part."));
            if (at.Top < -0.5 || at.Bottom > view.Bounds.Height + 0.5)
            {
                return $"{control.Name} is at {at.Top:0} to {at.Bottom:0} of a view of {view.Bounds.Height:0}.";
            }
        }

        TopLevel window = TopLevel.GetTopLevel(control) ?? throw new AssertFailedException($"{control.Name} is in no window.");
        double top = control.TranslatePoint(default, window)?.Y ?? -1;
        return top < 0 || top + control.Bounds.Height > window.ClientSize.Height
            ? $"{control.Name} is at {top:0} to {top + control.Bounds.Height:0} of a window of {window.ClientSize.Height:0}."
            : null;
    }
}
