using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.ManuscriptPage.Authors;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// The keyboard after Cancel or Esc in the save question (#587, MACKEYS 8):
// back in the box being typed in when a click on the rail or on Back asked to
// leave; on the rail when the keyboard itself had gone there. The page is the
// app's own window over a library in memory.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class LeaveKeyboardTests : StorageCheckedTests
{
    [TestMethod]
    [DataRow("Rail.Library", Key.Escape)]
    [DataRow("Rail.Library", Key.C)]
    [DataRow("Manuscript.Back", Key.Escape)]
    public void CancelPutsTheKeyboardBackInTheBoxTypedIn(string clicked, Key answer)
    {
        using var session = new AuthorsTestSession([OpenEditors.Paper()], OpenEditors.People());
        (string before, string after, string typed) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, session.Manuscripts[0].Id);
            window.TypeInTitle(" edited");
            string box = window.FocusedId;
            window.Click(ById(window, clicked));
            window.Answer(answer);
            string now = window.FocusedId;
            Keyboard.Type(window.Window, "!");
            return (box, now, window.TitleBox.Text ?? string.Empty);
        });

        Assert.AreEqual("Manuscript.Title", before);
        Assert.AreEqual("Manuscript.Title", after, "Cancel left the keyboard where the click had taken it.");
        Assert.Contains("!", typed, "Typing does not go on in the box.");
    }

    // The same from a box of an open editor.
    [TestMethod]
    public void CancelPutsTheKeyboardBackInAnOpenEditor()
    {
        using var session = new AuthorsTestSession([OpenEditors.Paper()], OpenEditors.People());
        string after = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            window.Go(new PageRequest(PageKey.Manuscript, session.Manuscripts[0].Id, SubmissionsSection.SectionKey));
            OpenEditors.Type(window.Page, "submission");
            Dispatcher.UIThread.RunJobs();
            window.Part<TextBox>("IdBox").Focus(NavigationMethod.Tab);
            window.Click(ById(window, "Rail.Library"));
            window.Answer(Key.Escape);
            return (window.Focused as Control)?.Name ?? window.FocusedId;
        });

        Assert.AreEqual("IdBox", after);
    }

    // The keyboard went to the rail by its own keys: Cancel leaves it there.
    [TestMethod]
    public void CancelLeavesTheKeyboardOnTheRailItWentTo()
    {
        using var session = new AuthorsTestSession([OpenEditors.Paper()], OpenEditors.People());
        string after = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, session.Manuscripts[0].Id);
            window.TypeInTitle(" edited");
            ById(window, "Rail.Library").Focus(NavigationMethod.Tab);
            window.Press(Key.Enter);
            window.Answer(Key.Escape);
            return window.FocusedId;
        });

        Assert.AreEqual("Rail.Library", after);
    }

    private static Control ById(PageWindow window, string id) =>
        window.Window.GetVisualDescendants().OfType<Control>().First(control => AutomationProperties.GetAutomationId(control) == id && control.IsEffectivelyVisible);
}
