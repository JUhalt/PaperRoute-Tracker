using PaperRoute.Desktop.Tests.ManuscriptPage.NewManuscript;
using PaperRoute.Desktop.Tests.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Authors;
using PaperRoute.ViewModels.ManuscriptPage.Overview.TagsLinks;
using PaperRoute.ViewModels.ManuscriptPage.Versions;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// The page's bar and an open editor (#587, MACKEYS 1 and 6): what is typed in
// an editor shows the bar and what is dropped takes it away again, also after
// a save, for every inline editor of the page; and the bar's words are true
// while one is open: "Save keeps them." only when Save does keep the text.
// The page is the shell's own over a library in memory.
[TestClass]
public sealed class OpenEditorBarTests
{
    // Every inline editor of the page whose text Save does not keep: it
    // stops Save until its own button or Cancel.
    [TestMethod]
    [DataRow("decision")]
    [DataRow("reviewer comment")]
    [DataRow("correspondence item")]
    [DataRow("submission")]
    [DataRow("submission's deadline")]
    [DataRow("revision deadline")]
    [DataRow("shortlisted journal")]
    [DataRow("related link")]
    [DataRow("version with no label")]
    [DataRow("version with a date that is none")]
    [DataRow("packet")]
    [DataRow("packet file")]
    [DataRow("new journal")]
    [DataRow("new journal of Readiness")]
    [DataRow("new person")]
    public async Task TheBarFollowsAnEditorAndSaysWhatSaveDoes(string kind)
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(OpenEditors.Paper());
        ManuscriptEditorViewModel frame = page.Frame;

        Action cancel = OpenEditors.Type(page.Frame, kind);
        Assert.IsTrue(frame.ShowsSaveBar, "Typing in the editor showed no bar.");
        Assert.AreEqual(ManuscriptEditorViewModel.UnkeptHint, frame.SaveBarHint, "The bar's words are not true: Save does not keep this editor's text.");
        Assert.IsFalse(await frame.SaveAsync(), "Save kept the editor's text after all.");
        Assert.AreEqual(0, page.Store.Writes);
        Assert.AreEqual(ManuscriptEditorViewModel.UnkeptHint, frame.SaveBarHint);

        cancel();
        Assert.IsFalse(frame.ShowsSaveBar, "The bar stayed although nothing is changed.");

        // Another change of the page: Save keeps it, and the bar says so.
        frame.Copy.Edit(record => record.Title += " (revised)");
        Assert.IsTrue(frame.ShowsSaveBar);
        Assert.AreEqual(ManuscriptEditorViewModel.EditedHint, frame.SaveBarHint);
        Assert.IsTrue(await frame.SaveAsync());
        Assert.IsFalse(frame.ShowsSaveBar);

        cancel = OpenEditors.Type(page.Frame, kind);
        Assert.IsTrue(frame.ShowsSaveBar, "After a save, typing in the editor showed no bar.");
        Assert.AreEqual(ManuscriptEditorViewModel.UnkeptHint, frame.SaveBarHint);
        cancel();
        Assert.IsFalse(frame.ShowsSaveBar);
    }

    // The editor closed by its own button and the page saved, twice: the
    // next typing shows the bar each time.
    [TestMethod]
    public async Task TypingShowsTheBarAfterAnEditorWasKeptAndSaved()
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(OpenEditors.Paper());
        for (int round = 1; round <= 2; round++)
        {
            page.Section.Responses.SelectedRow = page.Section.Responses.Rows[0];
            page.Section.Responses.EditCommand.Execute(null);
            page.Section.Responses.Editor!.ReviewerLabel = "Reviewer " + (round + 4);
            Assert.IsTrue(page.Frame.ShowsSaveBar, $"Round {round}: typing in the reviewer comment showed no bar.");
            page.Section.Responses.Editor.SaveCommand.Execute(null);
            Assert.IsNull(page.Section.Responses.Editor);
            Assert.AreEqual(ManuscriptEditorViewModel.EditedHint, page.Frame.SaveBarHint, "The comment is kept: Save writes it.");
            Assert.IsTrue(await page.Frame.SaveAsync());
            Assert.IsFalse(page.Frame.ShowsSaveBar);

            page.Section.Correspondence.AddCommand.Execute(null);
            page.Section.Correspondence.Editor!.Title = "Letter " + round;
            Assert.IsTrue(page.Frame.ShowsSaveBar, $"Round {round}: typing in the correspondence item showed no bar.");
            page.Section.Correspondence.Editor.SaveCommand.Execute(null);
            Assert.IsNull(page.Section.Correspondence.Editor);
            Assert.IsTrue(await page.Frame.SaveAsync());
        }
    }

    // Typed text that Save does keep, though it is not in the record yet:
    // the words stay as they are.
    [TestMethod]
    public async Task TypedTextThatSaveKeepsKeepsTheBarsWords()
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(OpenEditors.Paper());
        page.Overview.TypeAndTags.TagText = "half typed";
        Assert.IsTrue(page.Frame.ShowsSaveBar);
        Assert.AreEqual(ManuscriptEditorViewModel.EditedHint, page.Frame.SaveBarHint);
        page.Overview.Links.ManuscriptUrl.Text = "https://journal.example.org/submissions/7";
        Assert.AreEqual(ManuscriptEditorViewModel.EditedHint, page.Frame.SaveBarHint);

        // An editor opened beside it: Save stops there.
        LinkEditor link = OpenEditors.OpenLink(page.Frame);
        link.LabelText = "Data";
        Assert.AreEqual(ManuscriptEditorViewModel.UnkeptHint, page.Frame.SaveBarHint, "The words did not follow an editor opened beside typed text.");
        link.CancelCommand.Execute(null);
        Assert.AreEqual(ManuscriptEditorViewModel.EditedHint, page.Frame.SaveBarHint);

        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.Contains("half typed", page.Saved.Tags);
    }

    // The Versions editor: Save adds a version that has its label, and stops
    // at one without, or at a file whose storage is not chosen; the words
    // follow while the editor is open.
    [TestMethod]
    public async Task AVersionIsKeptBySaveOnceItIsComplete()
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(OpenEditors.Paper());
        VersionsSection versions = page.Frame.Sections.OfType<VersionsSection>().Single();
        versions.AddVersionCommand.Execute(null);
        VersionEditor editor = versions.Editor!;
        editor.Notes = "Sent to the coauthors.";
        Assert.AreEqual(ManuscriptEditorViewModel.UnkeptHint, page.Frame.SaveBarHint, "Save stops at a version with no label.");
        editor.Label = "Draft 3";
        Assert.AreEqual(ManuscriptEditorViewModel.EditedHint, page.Frame.SaveBarHint, "Save keeps a complete version.");
        editor.FilePath = "draft-3.docx";
        editor.Storage = VersionStorage.MetadataOnly;
        Assert.AreEqual(ManuscriptEditorViewModel.UnkeptHint, page.Frame.SaveBarHint, "Save stops at a file whose storage is not chosen.");
        editor.Storage = VersionStorage.LinkedFile;
        Assert.IsFalse(await page.Frame.SaveAsync(), "A file that is not there was kept.");
        Assert.AreEqual(ManuscriptEditorViewModel.UnkeptHint, page.Frame.SaveBarHint, "Save stopped at the file.");
        editor.ClearCommand.Execute(null);
        Assert.AreEqual(ManuscriptEditorViewModel.EditedHint, page.Frame.SaveBarHint);

        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.IsNull(versions.Editor);
        Assert.AreEqual("Sent to the coauthors.", page.Saved.Versions.Single(version => version.Label == "Draft 3").Notes);
    }

    // The words begin and end with the text of the Authors section's row: a
    // new author's row with nothing chosen is dropped by Save, one that
    // names an affiliation and no person stops it.
    [TestMethod]
    public async Task ANewAuthorsRowStopsSaveOnlyWithSomethingOnIt()
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(OpenEditors.Paper(), OpenEditors.People());
        AuthorsSection authors = page.Frame.Sections.OfType<AuthorsSection>().Single();
        authors.AddAuthorCommand.Execute(null);
        Assert.IsTrue(page.Frame.ShowsSaveBar);
        Assert.AreEqual(ManuscriptEditorViewModel.EditedHint, page.Frame.SaveBarHint);

        authors.Editor!.IsCorresponding = true;
        Assert.AreEqual(ManuscriptEditorViewModel.UnkeptHint, page.Frame.SaveBarHint);
        Assert.IsFalse(await page.Frame.SaveAsync());
        authors.Editor!.IsCorresponding = false;
        Assert.AreEqual(ManuscriptEditorViewModel.EditedHint, page.Frame.SaveBarHint);
    }

    // The title page pasted on a new manuscript's page.
    [TestMethod]
    public async Task ATitlePageNotUsedYetStopsSave()
    {
        NewPageShell shell = await NewPageShell.Start(new NewPageSession());
        ManuscriptEditorViewModel page = await shell.Add();
        shell.Overview.TitlePage.OpenCommand.Execute(null);
        shell.Overview.TitlePage.SourceText = "A Study of Bars";
        Assert.IsTrue(page.ShowsSaveBar);
        Assert.AreEqual(ManuscriptEditorViewModel.UnkeptHint, page.SaveBarHint);
        shell.Overview.TitlePage.CancelCommand.Execute(null);
        Assert.AreEqual(ManuscriptEditorViewModel.EditedHint, page.SaveBarHint);
    }
}
