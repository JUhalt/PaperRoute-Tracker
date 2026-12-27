using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// A save leaves the caret alone (a hands-on pass on a Mac: after Command-S in
// the Title box the whole title was selected, and the next key replaced it).
// With the caret in a box of the page, Save by its key or by its button
// leaves nothing selected that was not, and a letter typed next is added
// where the caret was. Today's window kept the box as it was across a save
// (EditManuscriptForm.vb:4670-4676); here a save set a box's text again when
// the value saved differed from it by spaces at its ends (TypedText).
// The boxes that stay shown across a save are the Overview's: the other
// sections' boxes belong to editors that Save applies and closes. Shown by
// the app's own shell over the example library written to a folder of the
// test's own.
[TestClass]
public sealed class SaveCaretTests : StorageCheckedTests
{
    private const string Idea = "Example: pilot notes on reading fluency";

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-SaveCaret-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Left for the system's temporary-file clean-up.
        }
        catch (UnauthorizedAccessException)
        {
            // Left for the system's temporary-file clean-up.
        }
    }

    [TestMethod]
    [DataRow("TitleBox", "key", " edited")]
    [DataRow("TitleBox", "button", " edited")]
    [DataRow("TitleBox", "key", " edited ")]
    [DataRow("TargetJournalBox", "key", " edited")]
    public void ASaveLeavesTheCaretWhereItWas(string boxName, string how, string typing)
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = session.Manuscripts.Single(manuscript => manuscript.Title == Idea);

        (string before, string afterSave, int caret, int start, int end, string afterKey) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            TextBox box = window.Part<TextBox>(boxName);
            box.Focus(NavigationMethod.Tab);
            box.CaretIndex = box.Text?.Length ?? 0;
            box.ClearSelection();
            Dispatcher.UIThread.RunJobs();
            Keyboard.Type(window.Window, typing);
            Dispatcher.UIThread.RunJobs();
            string typed = box.Text ?? string.Empty;
            int at = box.CaretIndex;

            if (how == "key")
            {
                window.Press(Key.S, RawInputModifiers.Control);
            }
            else
            {
                window.Click(window.Part<Button>("Save"));
            }

            window.WaitForSave();
            window.Settle();
            Assert.IsFalse(window.Page.HasUnsavedWork, "The save did not go through.");
            string saved = box.Text ?? string.Empty;
            int caret = box.CaretIndex;
            int start = box.SelectionStart;
            int end = box.SelectionEnd;
            if (!box.IsFocused)
            {
                // After the button, the person clicks back into the box.
                box.Focus(NavigationMethod.Pointer);
                Dispatcher.UIThread.RunJobs();
            }

            Keyboard.Type(window.Window, "x");
            Dispatcher.UIThread.RunJobs();
            return (typed + "|" + at, saved, caret, start, end, box.Text ?? string.Empty);
        });

        string typedText = before[..before.LastIndexOf('|')];
        int typedCaret = int.Parse(before[(before.LastIndexOf('|') + 1)..], System.Globalization.CultureInfo.InvariantCulture);
        string seen = $"{boxName} by {how}: typed \"{typedText}\" (caret {typedCaret}), saved \"{afterSave}\" (caret {caret}, selected {start} to {end}), then \"{afterKey}\"";
        StringAssert.EndsWith(typedText, typing);
        Assert.AreEqual(typedText, afterSave, "The save set the box's text again; today's Save left it as typed. " + seen);
        Assert.AreEqual(start, end, "The save left text selected. " + seen);
        Assert.AreEqual(Math.Min(typedCaret, afterSave.Length), caret, "The save moved the caret. " + seen);
        Assert.AreEqual(afterSave.Insert(caret, "x"), afterKey, "The next key did not go where the caret was. " + seen);
    }

    private DiskLibrarySession OpenExample()
    {
        LargeLibraryFixture.WriteExample(_root);
        var session = new DiskLibrarySession(
            Path.Combine(_root, "data"),
            Path.Combine(_root, "library"),
            _root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }
}
