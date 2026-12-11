using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage.NewManuscript;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Shared;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// The second wave's join (P4): text typed in the Journal Library chooser's
// open "Add a journal" form is never dropped without a word. Today's Edit
// journal window was modal, so it was finished or cancelled first. Here the
// form's typed text is the Overview's pending input: Save stops on it and
// says so under the form's name, the leave question covers it, and Discard
// and a No on leaving close the form as part of what they drop. The page is
// the shell's own, over a library in memory whose Journal Library is empty,
// so the chooser opens at its form.
[TestClass]
public sealed class ChooserFormPendingTests : StorageCheckedTests
{
    // Save stops on the typed form, writes nothing and says why under the
    // form's name; the form, its text and the chooser stay.
    [TestMethod]
    public async Task SaveStopsOnAJournalTypedButNotAdded()
    {
        (NewPageShell shell, NewPageSession session, JournalChooserViewModel chooser) = await Typed("A Review Typed Only");

        bool unsaved = shell.Page.HasUnsavedWork;
        bool saved = await shell.Page.SaveAsync();

        Assert.IsTrue(unsaved, "The typed form left nothing unsaved.");
        Assert.IsFalse(saved, "Save went on past the typed form.");
        Assert.AreEqual(0, session.Store.Saves, "Save wrote while the form held typed text.");
        Assert.AreEqual(new FieldProblem(OverviewSection.JournalFormField, OverviewSection.JournalFormUnfinished), shell.Page.Problems.Single());
        Assert.AreEqual(OverviewSection.JournalFormUnfinished, chooser.NameProblem);
        Assert.IsTrue(chooser.IsOpen && chooser.IsAdding, "Save closed the form.");
        Assert.AreEqual("A Review Typed Only", chooser.NewName);
        Assert.IsTrue(shell.Page.ShowsSaveBar);
    }

    // Discard closes the form with everything else it drops.
    [TestMethod]
    public async Task DiscardClosesTheTypedForm()
    {
        (NewPageShell shell, _, JournalChooserViewModel chooser) = await Typed("A Review Discarded");

        shell.Page.DiscardCommand.Execute(null);

        Assert.IsFalse(chooser.IsOpen, "Discard left the form open.");
        Assert.AreEqual(string.Empty, chooser.NewName);
        Assert.IsFalse(shell.Page.HasUnsavedWork, "Discard left something unsaved.");
    }

    // Leaving asks about the typed form: Cancel stays with the form and its
    // text; No leaves and closes the form, writing nothing.
    [TestMethod]
    public async Task LeavingAsksAboutTheTypedForm()
    {
        (NewPageShell shell, NewPageSession session, JournalChooserViewModel chooser) = await Typed("A Review Left Behind");
        ManuscriptEditorViewModel page = shell.Page;

        shell.Questions.Answers.Enqueue(SaveChoice.Cancel);
        bool leftOnCancel = await shell.Navigator.GoAsync(new PageRequest(PageKey.Settings));
        (bool open, string name) = (chooser.IsOpen, chooser.NewName);
        shell.Questions.Answers.Enqueue(SaveChoice.No);
        await shell.Go(PageKey.Settings);

        Assert.HasCount(2, shell.Questions.Questions, "Leaving did not ask about the typed form.");
        Assert.IsFalse(leftOnCancel, "Cancel left the page.");
        Assert.AreEqual((true, "A Review Left Behind"), (open, name), "Cancel dropped the typed form.");
        Assert.IsFalse(chooser.IsOpen, "No on leaving left the form open.");
        Assert.AreEqual(string.Empty, chooser.NewName);
        Assert.IsFalse(page.HasUnsavedWork);
        Assert.AreEqual(0, session.Store.Saves, "Leaving wrote.");
    }

    // The shell's page at a saved manuscript, the chooser open at its form
    // (the Journal Library is empty), and a journal's name typed.
    private static async Task<(NewPageShell Shell, NewPageSession Session, JournalChooserViewModel Chooser)> Typed(string name)
    {
        Manuscript paper = Papers.Paper("A Study With a Journal Being Added", journal: string.Empty);
        var session = new NewPageSession(paper);
        NewPageShell shell = await NewPageShell.Start(session);
        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, paper.Id)));
        shell.Page.PageInteractions = shell.Questions;
        JournalChooserViewModel chooser = shell.Overview.Chooser;
        chooser.OpenCommand.Execute(null);
        Assert.IsTrue(chooser.IsAdding, "The empty library did not open at the form.");
        Assert.IsFalse(shell.Page.HasUnsavedWork, "An empty form was counted as unsaved.");
        chooser.NewName = name;
        return (shell, session, chooser);
    }
}
