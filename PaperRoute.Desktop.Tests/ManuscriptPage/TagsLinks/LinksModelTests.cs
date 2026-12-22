using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Overview.TagsLinks;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.TagsLinks;

// Build 9 (#424, TAGSLINKS) with no window: the Overview's Links card as
// 1.0.x's Journal, Preprint & Links window has it (ManuscriptLinksForm.vb,
// ExternalLinkEditForm.vb): the manuscript's own address and the preprint's
// DOI and address, which wait in their boxes for the page's Save and its
// checks; Open Manuscript URL and Open Preprint through the page's own way
// of opening a link (recorded here, never a browser); and the related links
// added, edited in place and deleted, with the editor's checks in the
// window's order. Discard drops all of it, a recovery draft takes only what
// passes, one editor is open at a time, and the commands are off while the
// library may not be written. Nothing touches a disk.
[TestClass]
public sealed class LinksModelTests : StorageCheckedTests
{
    private const string Osf = "OSF Project";
    private const string Data = "Data";
    private const string Prereg = "Preregistration";
    private const string OsfUrl = "https://example.org/osf/study";
    private const string DataUrl = "https://example.org/data/study";
    private const string PreregUrl = "https://example.org/prereg/study";

    // The boxes show the record's addresses and DOI, and the related links
    // show one row each in the list's words, with Open, Edit and Delete named
    // for the link.
    [TestMethod]
    public async Task TheCardShowsTheAddressesAndTheRelatedLinks()
    {
        Manuscript paper = Paper(Osf, Data);
        paper.ManuscriptUrl = "https://example.org/submissions/7";
        paper.Metadata = new ManuscriptMetadata { PreprintDoi = "10.5555/study.preprint", PreprintUrl = "https://example.org/preprints/study" };
        paper.RelatedLinks.Add(new ManuscriptExternalLink { Label = string.Empty, Url = "https://example.org/unnamed" });
        TagsLinksTestPage page = await TagsLinksTestPage.Open(paper);

        Assert.AreEqual("https://example.org/submissions/7", page.Links.ManuscriptUrl.Text);
        Assert.AreEqual("10.5555/study.preprint", page.Links.PreprintDoi.Text);
        Assert.AreEqual("https://example.org/preprints/study", page.Links.PreprintUrl.Text);
        Assert.IsTrue(page.Links.HasRows);
        CollectionAssert.AreEqual(paper.RelatedLinks.Select(link => link.ToString()).ToArray(), page.Links.Rows.Select(row => row.Text).ToArray());
        Assert.AreEqual(Osf + " \u2014 " + OsfUrl, page.Links.Rows[0].Text);
        CollectionAssert.AreEqual(paper.RelatedLinks.Select(link => link.Id).ToArray(), page.Links.Rows.Select(row => row.Id).ToArray());
        Assert.AreEqual("Open OSF Project", page.Row(Osf).OpenName);
        Assert.AreEqual("Edit OSF Project", page.Row(Osf).EditName);
        Assert.AreEqual("Delete OSF Project", page.Row(Osf).DeleteName);
        Assert.AreEqual("Edit https://example.org/unnamed", page.Links.Rows[2].EditName, "A link with no label is named by its address.");
        Assert.AreEqual(string.Empty, page.Links.ManuscriptUrlHint);
        Assert.AreEqual(string.Empty, page.Links.PreprintHint);
        Assert.IsTrue(page.Links.CanAct);
        Assert.IsFalse(page.Links.HasWhyOff);
        Assert.IsFalse(page.Links.IsEditing);
        Assert.IsFalse(page.Overview.HasPendingInput());
        Assert.IsFalse(page.Frame.HasUnsavedWork, "Showing the card changed the manuscript.");
    }

    // What is typed in the three boxes waits in them: the working copy keeps
    // the record's values until Save checks the text and keeps it in the form
    // 1.0.x keeps (an address trimmed, a DOI as the core writes it).
    [TestMethod]
    public async Task TheThreeBoxesWaitForSaveWhichChecksThem()
    {
        TagsLinksTestPage page = await TagsLinksTestPage.Open(Paper());
        int told = 0;
        page.Overview.PendingChanged += (_, _) => told++;

        page.Links.ManuscriptUrl.Text = "  https://example.org/submissions/7  ";
        Assert.IsTrue(page.Links.ManuscriptUrl.IsPending);
        Assert.IsTrue(page.Overview.HasPendingInput());
        Assert.IsGreaterThan(0, told, "The section did not say its pending input began.");
        Assert.IsTrue(page.Frame.HasUnsavedWork);
        Assert.AreEqual(string.Empty, page.Working.ManuscriptUrl ?? string.Empty, "The text was written before Save checked it.");
        page.Links.PreprintDoi.Text = "https://doi.org/10.1234/Study.42.";
        page.Links.PreprintUrl.Text = "https://example.org/preprints/42";

        Assert.IsTrue(await page.Frame.SaveAsync());

        Assert.AreEqual(1, page.Store.Writes);
        Assert.AreEqual("https://example.org/submissions/7", page.Saved.ManuscriptUrl);
        Assert.AreEqual("10.1234/Study.42", page.Saved.Metadata.PreprintDoi);
        Assert.AreEqual("https://example.org/preprints/42", page.Saved.Metadata.PreprintUrl);
        Assert.AreEqual("https://example.org/submissions/7", page.Links.ManuscriptUrl.Text, "The box does not show what Save kept.");
        Assert.AreEqual("10.1234/Study.42", page.Links.PreprintDoi.Text);
        Assert.IsFalse(page.Overview.HasPendingInput());
        Assert.IsFalse(page.Frame.HasUnsavedWork);

        // A box cleared is saved as empty.
        page.Links.ManuscriptUrl.Text = "   ";
        Assert.IsTrue(page.Links.ManuscriptUrl.IsPending);
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual(string.Empty, page.Saved.ManuscriptUrl);
        Assert.AreEqual(2, page.Store.Writes);
    }

    // Text that fails its box's check stops Save with 1.0.x's message under
    // the box and the keyboard in it; nothing is written, and the text stays
    // to be mended. Typing takes the message away.
    [TestMethod]
    [DataRow(LinkFieldKind.ManuscriptUrl, "ftp://example.org/file", "Manuscript URL must be a valid http:// or https:// address.", LinksFocus.ManuscriptUrl, "https://example.org/file")]
    [DataRow(LinkFieldKind.PreprintDoi, "not a doi", "Enter a valid preprint DOI or leave it blank.", LinksFocus.PreprintDoi, "10.1234/abc")]
    [DataRow(LinkFieldKind.PreprintUrl, "example", "Preprint URL must be a valid http:// or https:// address.", LinksFocus.PreprintUrl, "http://example.org/p")]
    public async Task TextThatFailsItsCheckStopsSave(LinkFieldKind kind, string typed, string message, LinksFocus focus, string mended)
    {
        TagsLinksTestPage page = await TagsLinksTestPage.Open(Paper());
        LinkField field = Field(page, kind);
        Assert.AreEqual("Overview.Links." + kind, field.Field);

        field.Text = typed;
        Assert.IsFalse(await page.Frame.SaveAsync(), "Save wrote text that fails its check.");

        Assert.AreEqual(0, page.Store.Writes);
        Assert.AreEqual(field.Field, page.Frame.Problems.Single().Field);
        Assert.AreEqual(message, page.Frame.Problems.Single().Message);
        Assert.AreEqual(message, field.Problem);
        Assert.IsTrue(field.HasProblem);
        Assert.AreEqual(new LinksFocusRequest(null, focus), page.Focus[^1]);
        Assert.AreSame(page.Overview, page.Frame.SelectedSection);
        Assert.AreEqual(typed, field.Text, "The text was taken away.");
        Assert.AreEqual(string.Empty, field.Read(page.Working), "The text reached the working copy.");

        field.Text = mended;
        Assert.IsFalse(field.HasProblem, "Typing did not take the message away.");
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual(mended, field.Read(page.Saved));
        Assert.IsEmpty(page.Frame.Problems);
    }

    // Save names every box that fails, in the window's order, and goes to
    // the first; a box that passes beside them is kept in the working copy
    // and written with the next Save that goes through.
    [TestMethod]
    public async Task SaveNamesEveryBoxThatFailsAndGoesToTheFirst()
    {
        TagsLinksTestPage page = await TagsLinksTestPage.Open(Paper());
        page.Links.PreprintUrl.Text = "nowhere";
        page.Links.PreprintDoi.Text = "11.1/x";
        page.Links.ManuscriptUrl.Text = "https://example.org/submissions/9";

        Assert.IsFalse(await page.Frame.SaveAsync());
        CollectionAssert.AreEqual(
            new[] { page.Links.PreprintDoi.Field, page.Links.PreprintUrl.Field },
            page.Frame.Problems.Select(problem => problem.Field).ToArray());
        Assert.AreEqual(new LinksFocusRequest(null, LinksFocus.PreprintDoi), page.Focus[^1]);
        Assert.AreEqual("https://example.org/submissions/9", page.Working.ManuscriptUrl);
        Assert.AreEqual(0, page.Store.Writes);

        page.Links.PreprintDoi.Text = string.Empty;
        page.Links.PreprintUrl.Text = string.Empty;
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual("https://example.org/submissions/9", page.Saved.ManuscriptUrl);
    }

    // A recovery draft takes the boxes' text that passes its check and
    // leaves the rest out; the boxes and the page stay as they are. Discard
    // puts the record's values back in the boxes.
    [TestMethod]
    public async Task ADraftTakesOnlyCheckedTextAndDiscardDropsWhatWasTyped()
    {
        Manuscript paper = Paper();
        paper.ManuscriptUrl = "https://example.org/submissions/1";
        TagsLinksTestPage page = await TagsLinksTestPage.Open(paper);
        page.Links.ManuscriptUrl.Text = "https://example.org/submissions/2";
        page.Links.PreprintDoi.Text = "not a doi";
        page.Links.PreprintUrl.Text = "https://example.org/preprints/2";

        var draft = new Manuscript { ManuscriptUrl = "https://example.org/submissions/1" };
        page.Overview.ApplyPending(draft, PendingUse.Draft);

        Assert.AreEqual("https://example.org/submissions/2", draft.ManuscriptUrl);
        Assert.AreEqual("https://example.org/preprints/2", draft.Metadata.PreprintUrl);
        Assert.AreEqual(string.Empty, draft.Metadata.PreprintDoi ?? string.Empty, "A draft took a DOI that fails its check.");
        Assert.AreEqual("https://example.org/submissions/1", page.Working.ManuscriptUrl, "A draft changed the page.");
        Assert.AreEqual("not a doi", page.Links.PreprintDoi.Text);
        Assert.IsTrue(page.Overview.HasPendingInput());

        page.Frame.Discard();
        Assert.AreEqual("https://example.org/submissions/1", page.Links.ManuscriptUrl.Text, "Discard kept what was typed.");
        Assert.AreEqual(string.Empty, page.Links.PreprintDoi.Text);
        Assert.AreEqual(string.Empty, page.Links.PreprintUrl.Text);
        Assert.IsFalse(page.Overview.HasPendingInput());
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        Assert.AreEqual(0, page.Store.Writes);
    }

    // Text typed back to the record's value is no change.
    [TestMethod]
    public async Task TextTypedBackToTheSavedValueIsNoChange()
    {
        Manuscript paper = Paper();
        paper.ManuscriptUrl = "https://example.org/submissions/1";
        TagsLinksTestPage page = await TagsLinksTestPage.Open(paper);

        page.Links.ManuscriptUrl.Text = "https://example.org/submissions/12";
        Assert.IsTrue(page.Frame.HasUnsavedWork);
        page.Links.ManuscriptUrl.Text = " https://example.org/submissions/1 ";
        Assert.IsFalse(page.Links.ManuscriptUrl.IsPending);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual(0, page.Store.Writes, "Save wrote with nothing changed.");
    }

    // Open Manuscript URL and Open Preprint open what their boxes hold,
    // through the page: with nothing to open, or text PaperRoute does not
    // open, the button is off and says why in 1.0.x's words; the preprint's
    // address comes before its DOI, which opens at doi.org; and a link the
    // system does not open is said under the buttons.
    [TestMethod]
    public async Task TheOpenButtonsOpenWhatTheBoxesHold()
    {
        TagsLinksTestPage page = await TagsLinksTestPage.Open(Paper());
        Assert.IsFalse(page.Links.OpenManuscriptUrlCommand.CanExecute(null));
        Assert.AreEqual("Save a manuscript-specific URL first.", page.Links.ManuscriptUrlHint);
        Assert.IsFalse(page.Links.OpenPreprintCommand.CanExecute(null));
        Assert.AreEqual("Save a preprint URL or DOI first.", page.Links.PreprintHint);

        page.Links.ManuscriptUrl.Text = "javascript:alert(1)";
        Assert.IsFalse(page.Links.OpenManuscriptUrlCommand.CanExecute(null));
        Assert.AreEqual("Only valid http:// and https:// links can be opened.", page.Links.ManuscriptUrlHint);
        page.Links.ManuscriptUrl.Text = " https://example.org/submissions/7 ";
        Assert.IsTrue(page.Links.OpenManuscriptUrlCommand.CanExecute(null));
        await page.Links.OpenManuscriptUrlCommand.ExecuteAsync(null);
        Assert.AreEqual("https://example.org/submissions/7", page.Questions.Opened.Single().OriginalString);

        page.Links.PreprintDoi.Text = "not a doi";
        Assert.IsFalse(page.Links.OpenPreprintCommand.CanExecute(null), "A DOI that is not one opens.");
        page.Links.PreprintDoi.Text = "doi:10.1234/abc";
        Assert.IsTrue(page.Links.OpenPreprintCommand.CanExecute(null));
        await page.Links.OpenPreprintCommand.ExecuteAsync(null);
        Assert.AreEqual("https://doi.org/10.1234/abc", page.Questions.Opened[^1].OriginalString);
        page.Links.PreprintUrl.Text = "https://example.org/preprints/abc";
        await page.Links.OpenPreprintCommand.ExecuteAsync(null);
        Assert.AreEqual("https://example.org/preprints/abc", page.Questions.Opened[^1].OriginalString, "The preprint's address does not come before its DOI.");
        Assert.IsFalse(page.Links.HasLinkMessage);

        page.Questions.OpenAnswer = false;
        await page.Links.OpenPreprintCommand.ExecuteAsync(null);
        Assert.AreEqual("PaperRoute could not open the link.", page.Links.LinkMessage);
        page.Links.PreprintUrl.Text = "https://example.org/preprints/abcd";
        Assert.IsFalse(page.Links.HasLinkMessage, "Typing did not take the message away.");
        Assert.HasCount(4, page.Questions.Opened);
        Assert.AreEqual(0, page.Store.Writes);
    }

    // Add Link opens the editor under the list, empty; Done keeps the link at
    // the end with its values trimmed, and it waits for the page's Save.
    [TestMethod]
    public async Task AddLinkKeepsALinkAtTheEndAndWaitsForSave()
    {
        TagsLinksTestPage page = await TagsLinksTestPage.Open(Paper(Osf));

        page.Links.AddCommand.Execute(null);
        LinkEditor editor = page.Editor;
        Assert.IsTrue(editor.IsNew);
        Assert.AreEqual("Add External Link", editor.Heading);
        Assert.AreSame(editor, page.Links.NewEditor);
        Assert.IsTrue(page.Links.IsAdding);
        Assert.AreEqual(new LinksFocusRequest(null, LinksFocus.EditorLabel), page.Focus[^1]);
        Assert.IsFalse(editor.HasInput);
        Assert.IsFalse(page.Frame.HasUnsavedWork, "An editor opened and untouched is unsaved work.");

        editor.LabelText = "  " + Data + " ";
        editor.UrlText = " " + DataUrl + "  ";
        editor.NotesText = "  The cleaned data.  ";
        Assert.IsTrue(editor.HasInput);
        Assert.IsTrue(page.Frame.HasUnsavedWork);
        editor.DoneCommand.Execute(null);

        Assert.IsNull(page.Links.Editor);
        Assert.IsFalse(page.Links.IsAdding);
        Assert.HasCount(2, page.Links.Rows);
        ManuscriptExternalLink added = page.Working.RelatedLinks[^1];
        Assert.AreEqual(Data, added.Label);
        Assert.AreEqual(DataUrl, added.Url);
        Assert.AreEqual("The cleaned data.", added.Notes);
        Assert.AreEqual(Data + " \u2014 " + DataUrl, page.Links.Rows[^1].Text);
        Assert.AreEqual(new LinksFocusRequest(added.Id, LinksFocus.Edit), page.Focus[^1]);
        Assert.HasCount(1, page.Saved.RelatedLinks, "The link was written before Save.");

        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual(1, page.Store.Writes);
        CollectionAssert.AreEqual(new[] { Osf, Data }, page.Saved.RelatedLinks.Select(link => link.Label).ToArray());
        Assert.AreEqual(added.Id, page.Saved.RelatedLinks[^1].Id);
        Assert.AreEqual("The cleaned data.", page.Saved.RelatedLinks[^1].Notes);
    }

    // Done runs the window's checks in its order, each message under its box
    // with the keyboard in it: a label, then an address that is an http or
    // https one, then an address at all. Typing takes a message away.
    [TestMethod]
    public async Task DoneRunsTheWindowsChecksInItsOrder()
    {
        TagsLinksTestPage page = await TagsLinksTestPage.Open(Paper());
        page.Links.AddCommand.Execute(null);
        LinkEditor editor = page.Editor;

        editor.UrlText = "ftp://example.org/file";
        editor.DoneCommand.Execute(null);
        Assert.AreEqual("Enter a short label such as OSF Project, Data, Preregistration, or Publisher Page.", editor.LabelProblem);
        Assert.IsFalse(editor.HasUrlProblem, "The address was checked before the label.");
        Assert.AreEqual(new LinksFocusRequest(null, LinksFocus.EditorLabel), page.Focus[^1]);
        Assert.AreSame(editor, page.Links.Editor);

        editor.LabelText = Osf;
        Assert.IsFalse(editor.HasLabelProblem, "Typing did not take the message away.");
        editor.DoneCommand.Execute(null);
        Assert.AreEqual("External link must be a valid http:// or https:// address.", editor.UrlProblem);
        Assert.AreEqual(new LinksFocusRequest(null, LinksFocus.EditorUrl), page.Focus[^1]);

        editor.UrlText = "   ";
        Assert.IsFalse(editor.HasUrlProblem);
        editor.DoneCommand.Execute(null);
        Assert.AreEqual("Enter a URL.", editor.UrlProblem);
        Assert.AreEqual(new LinksFocusRequest(null, LinksFocus.EditorUrl), page.Focus[^1]);
        Assert.IsEmpty(page.Working.RelatedLinks, "A link that fails its checks was kept.");

        editor.UrlText = OsfUrl;
        editor.DoneCommand.Execute(null);
        Assert.IsNull(page.Links.Editor);
        Assert.AreEqual(Osf + " \u2014 " + OsfUrl, page.Links.Rows.Single().Text);
    }

    // Edit opens the editor under its row with the link's values; Cancel
    // keeps nothing; Done keeps the link's place and its id.
    [TestMethod]
    public async Task EditKeepsThePlaceAndTheIdAndCancelKeepsNothing()
    {
        Manuscript paper = Paper(Osf, Data, Prereg);
        paper.RelatedLinks[1].Notes = "The cleaned data.";
        Guid id = paper.RelatedLinks[1].Id;
        TagsLinksTestPage page = await TagsLinksTestPage.Open(paper);

        page.Row(Data).EditCommand.Execute(null);
        LinkEditor editor = page.Editor;
        Assert.AreSame(editor, page.Row(Data).Editor);
        Assert.IsTrue(page.Row(Data).IsEditing);
        Assert.IsFalse(page.Row(Osf).IsEditing);
        Assert.IsNull(page.Links.NewEditor, "A row's editor shows under the list too.");
        Assert.IsFalse(editor.IsNew);
        Assert.AreEqual("Edit External Link", editor.Heading);
        Assert.AreEqual(Data, editor.LabelText);
        Assert.AreEqual(DataUrl, editor.UrlText);
        Assert.AreEqual("The cleaned data.", editor.NotesText);
        Assert.AreEqual(new LinksFocusRequest(id, LinksFocus.EditorLabel), page.Focus[^1]);

        editor.LabelText = "Changed";
        editor.CancelCommand.Execute(null);
        Assert.IsNull(page.Links.Editor);
        Assert.IsFalse(page.Row(Data).IsEditing);
        Assert.AreEqual(new LinksFocusRequest(id, LinksFocus.Edit), page.Focus[^1]);
        Assert.IsFalse(page.Frame.HasUnsavedWork, "Cancel kept what was typed.");

        page.Row(Data).EditCommand.Execute(null);
        page.Editor.LabelText = "Data and code";
        page.Editor.UrlText = DataUrl + "/v2";
        page.Editor.NotesText = string.Empty;
        page.Editor.DoneCommand.Execute(null);

        Assert.IsNull(page.Links.Editor);
        CollectionAssert.AreEqual(new[] { Osf, "Data and code", Prereg }, page.Working.RelatedLinks.Select(link => link.Label).ToArray());
        Assert.AreEqual(id, page.Working.RelatedLinks[1].Id);
        Assert.AreEqual(DataUrl + "/v2", page.Working.RelatedLinks[1].Url);
        Assert.AreEqual(string.Empty, page.Working.RelatedLinks[1].Notes);
        Assert.AreEqual("Data and code \u2014 " + DataUrl + "/v2", page.Links.Rows[1].Text);
        Assert.AreEqual("Edit Data and code", page.Links.Rows[1].EditName);
        Assert.AreEqual(new LinksFocusRequest(id, LinksFocus.Edit), page.Focus[^1]);
        Assert.AreEqual(Data, page.Saved.RelatedLinks[1].Label, "The edit was written before Save.");

        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual("Data and code", page.Saved.RelatedLinks[1].Label);
        Assert.AreEqual(id, page.Saved.RelatedLinks[1].Id);
    }

    // Delete takes the link out at once, with no question, as in 1.0.x; the
    // keyboard goes to the next row's Edit, the last row's, or Add Link; and
    // Discard brings the links back.
    [TestMethod]
    public async Task DeleteRemovesAtOnceAndMovesTheKeyboard()
    {
        Manuscript paper = Paper(Osf, Data, Prereg);
        Guid osf = paper.RelatedLinks[0].Id;
        Guid prereg = paper.RelatedLinks[2].Id;
        TagsLinksTestPage page = await TagsLinksTestPage.Open(paper);

        page.Row(Data).DeleteCommand.Execute(null);
        CollectionAssert.AreEqual(new[] { Osf, Prereg }, page.Working.RelatedLinks.Select(link => link.Label).ToArray());
        Assert.HasCount(2, page.Links.Rows);
        Assert.AreEqual(new LinksFocusRequest(prereg, LinksFocus.Edit), page.Focus[^1]);

        page.Row(Prereg).DeleteCommand.Execute(null);
        Assert.AreEqual(new LinksFocusRequest(osf, LinksFocus.Edit), page.Focus[^1]);

        page.Row(Osf).DeleteCommand.Execute(null);
        Assert.IsFalse(page.Links.HasRows);
        Assert.AreEqual(new LinksFocusRequest(null, LinksFocus.Add), page.Focus[^1]);
        Assert.HasCount(3, page.Saved.RelatedLinks, "A link was removed before Save.");

        page.Frame.Discard();
        CollectionAssert.AreEqual(new[] { osf, paper.RelatedLinks[1].Id, prereg }, page.Links.Rows.Select(row => row.Id).ToArray(), "Discard did not bring the links back.");

        page.Row(Data).DeleteCommand.Execute(null);
        Assert.IsTrue(await page.Frame.SaveAsync());
        CollectionAssert.AreEqual(new[] { Osf, Prereg }, page.Saved.RelatedLinks.Select(link => link.Label).ToArray());
    }

    // A Save with typed values in the editor stops and says so under its
    // Done; a recovery draft takes nothing of them; an editor with nothing
    // typed closes on Save.
    [TestMethod]
    public async Task SaveStopsOnTypedValuesAndClosesAnUntouchedEditor()
    {
        TagsLinksTestPage page = await TagsLinksTestPage.Open(Paper(Osf, Data));
        page.Links.AddCommand.Execute(null);
        page.Editor.LabelText = Prereg;
        page.Editor.UrlText = PreregUrl;

        var draft = new Manuscript();
        page.Overview.ApplyPending(draft, PendingUse.Draft);
        Assert.IsEmpty(draft.RelatedLinks, "A draft took a link not yet kept.");
        Assert.IsNotNull(page.Links.Editor, "A draft closed the editor.");

        Assert.IsFalse(await page.Frame.SaveAsync());
        Assert.AreEqual(0, page.Store.Writes);
        Assert.AreEqual(ManuscriptLinks.EditorField, page.Frame.Problems.Single().Field);
        Assert.AreEqual("Choose Done to keep this link, or Cancel.", page.Editor.UnfinishedProblem);
        Assert.AreEqual(new LinksFocusRequest(null, LinksFocus.EditorDone), page.Focus[^1]);
        Assert.AreSame(page.Overview, page.Frame.SelectedSection);

        page.Editor.CancelCommand.Execute(null);
        page.Row(Data).DeleteCommand.Execute(null);
        page.Row(Osf).EditCommand.Execute(null);
        Assert.IsNotNull(page.Links.Editor);
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual(Osf, page.Saved.RelatedLinks.Single().Label);
        Assert.IsNull(page.Links.Editor, "An untouched editor stayed open after Save.");
    }

    // Add Link, Edit and Delete are off while the library may not be
    // written, and the line under them says why; Open writes nothing and
    // stays on.
    [TestMethod]
    [DataRow("read-only")]
    [DataRow("busy")]
    public async Task TheCommandsAreOffWhileTheLibraryMayNotBeWritten(string state)
    {
        Manuscript paper = Paper(Osf, Data);
        paper.ManuscriptUrl = "https://example.org/submissions/7";
        TagsLinksTestPage page = await TagsLinksTestPage.Open(paper);
        Assert.IsTrue(page.Links.AddCommand.CanExecute(null));
        Assert.IsFalse(page.Links.HasWhyOff);
        int told = 0;
        page.Links.AddCommand.CanExecuteChanged += (_, _) => told++;

        if (state == "read-only")
        {
            page.Store.CanSave = false;
        }
        else
        {
            // Library work runs (a backup, another page's save).
            page.Session.SetWorking(true);
        }

        string expected = state == "read-only" ? page.Frame.WhyReadOnly : LibrarySaveReport.SavingText;
        Assert.IsFalse(string.IsNullOrEmpty(expected), "No line says why.");
        Assert.AreEqual(expected, page.Links.WhyOff);
        Assert.AreEqual(state == "read-only", page.Links.IsReadOnly);
        Assert.IsGreaterThan(0, told, $"Add Link was not told ({state}).");
        Assert.IsFalse(page.Links.AddCommand.CanExecute(null), $"Add Link is on ({state}).");
        LinkRow row = page.Row(Data);
        Assert.IsFalse(row.CanAct);
        Assert.AreEqual(expected, row.WhyOff);
        Assert.IsFalse(row.EditCommand.CanExecute(null));
        Assert.IsFalse(row.DeleteCommand.CanExecute(null));
        page.Links.AddCommand.Execute(null);
        row.EditCommand.Execute(null);
        row.DeleteCommand.Execute(null);
        Assert.IsNull(page.Links.Editor);
        Assert.HasCount(2, page.Working.RelatedLinks);

        Assert.IsTrue(row.OpenCommand.CanExecute(null), $"Open is off ({state}).");
        await row.OpenCommand.ExecuteAsync(null);
        Assert.IsTrue(page.Links.OpenManuscriptUrlCommand.CanExecute(null), $"Open Manuscript URL is off ({state}).");
        await page.Links.OpenManuscriptUrlCommand.ExecuteAsync(null);
        CollectionAssert.AreEqual(new[] { DataUrl, "https://example.org/submissions/7" }, page.Questions.Opened.Select(address => address.OriginalString).ToArray());

        if (state == "busy")
        {
            page.Session.SetWorking(false);
            Assert.IsFalse(page.Links.HasWhyOff, "The line stayed after the work ended.");
            Assert.IsTrue(page.Links.AddCommand.CanExecute(null), "Add Link stayed off after the work ended.");
            Assert.IsTrue(row.EditCommand.CanExecute(null));
            Assert.IsTrue(row.DeleteCommand.CanExecute(null));
        }
    }

    // Library work that starts while the editor holds typed values (a
    // backup, another page's save) turns its Done off and keeps what was
    // typed; once the work ends, Done keeps it.
    [TestMethod]
    public async Task LibraryWorkTurnsTheOpenEditorsDoneOffAndKeepsItsValues()
    {
        TagsLinksTestPage page = await TagsLinksTestPage.Open(Paper());
        page.Links.AddCommand.Execute(null);
        page.Editor.LabelText = Osf;
        page.Editor.UrlText = OsfUrl;
        int told = 0;
        page.Editor.DoneCommand.CanExecuteChanged += (_, _) => told++;

        page.Session.SetWorking(true);
        Assert.IsGreaterThan(0, told, "Done was not told.");
        Assert.IsFalse(page.Editor.DoneCommand.CanExecute(null), "Done is on during library work.");
        Assert.AreEqual(LibrarySaveReport.SavingText, page.Links.WhyOff);
        page.Editor.DoneCommand.Execute(null);
        Assert.IsNotNull(page.Links.Editor, "Done kept the link during library work.");
        Assert.IsEmpty(page.Working.RelatedLinks);
        Assert.AreEqual(Osf, page.Editor.LabelText);

        page.Session.SetWorking(false);
        Assert.IsTrue(page.Editor.DoneCommand.CanExecute(null));
        page.Editor.DoneCommand.Execute(null);
        Assert.AreEqual(Osf, page.Working.RelatedLinks.Single().Label);
    }

    // One editor at a time on the page: while the link editor is open the
    // card's other commands, the shortlist's and the revision deadline's are
    // off; while the Overview's revision deadline editor or the shortlist's
    // editor is open, the card's are.
    [TestMethod]
    public async Task OneEditorIsOpenAtATime()
    {
        Manuscript paper = Papers.Paper("A Study of Links", PaperStage.Revision, journal: "Journal of Careful Methods");
        paper.RelatedLinks.Add(new ManuscriptExternalLink { Label = Osf, Url = OsfUrl });
        paper.RelatedLinks.Add(new ManuscriptExternalLink { Label = Data, Url = DataUrl });
        var submission = new JournalSubmission { JournalName = "Journal of Careful Methods", SubmittedDate = CoreClock.Now.Date.AddDays(-40) };
        submission.Decisions.Add(new EditorialDecisionEvent { Decision = EditorialDecision.MajorRevision, DecisionDate = CoreClock.Now.Date.AddDays(-6) });
        paper.Submissions.Add(submission);
        TagsLinksTestPage page = await TagsLinksTestPage.Open(paper);
        int shortlistTold = 0;
        int deadlineTold = 0;
        page.Overview.Shortlist.AddCommand.CanExecuteChanged += (_, _) => shortlistTold++;
        page.Overview.RevisionDeadline.OpenCommand.CanExecuteChanged += (_, _) => deadlineTold++;
        Assert.IsTrue(page.Overview.Shortlist.AddCommand.CanExecute(null));
        Assert.IsTrue(page.Overview.RevisionDeadline.OpenCommand.CanExecute(null));

        page.Row(Osf).EditCommand.Execute(null);
        Assert.IsGreaterThan(0, shortlistTold, "The shortlist did not hear the link editor open.");
        Assert.IsGreaterThan(0, deadlineTold, "The revision deadline did not hear the link editor open.");
        Assert.IsFalse(page.Overview.Shortlist.AddCommand.CanExecute(null), "The shortlist's editor could open beside a link's.");
        Assert.IsFalse(page.Overview.RevisionDeadline.OpenCommand.CanExecute(null), "The deadline's editor could open beside a link's.");
        Assert.IsFalse(page.Row(Data).EditCommand.CanExecute(null), "A second editor could open.");
        Assert.IsFalse(page.Row(Data).DeleteCommand.CanExecute(null));
        Assert.IsFalse(page.Row(Osf).DeleteCommand.CanExecute(null), "The link being edited could be deleted.");
        Assert.IsFalse(page.Links.AddCommand.CanExecute(null));
        Assert.IsTrue(page.Row(Data).OpenCommand.CanExecute(null), "Open is off beside an open editor.");
        Assert.IsFalse(page.Links.HasWhyOff, "The read-only line shows beside an open editor.");
        page.Editor.CancelCommand.Execute(null);
        Assert.IsTrue(page.Row(Data).EditCommand.CanExecute(null));
        Assert.IsTrue(page.Overview.Shortlist.AddCommand.CanExecute(null), "The shortlist stayed off after the link editor closed.");
        Assert.IsTrue(page.Overview.RevisionDeadline.OpenCommand.CanExecute(null), "The deadline stayed off after the link editor closed.");

        RevisionDeadlineEditing deadline = page.Overview.RevisionDeadline;
        int told = 0;
        page.Links.AddCommand.CanExecuteChanged += (_, _) => told++;
        deadline.OpenCommand.Execute(null);
        Assert.IsNotNull(deadline.Editor, "The revision deadline editor did not open.");
        Assert.IsGreaterThan(0, told, "The card did not hear the deadline editor open.");
        Assert.IsFalse(page.Links.AddCommand.CanExecute(null), "Add Link stayed on.");
        Assert.IsFalse(page.Row(Data).EditCommand.CanExecute(null), "Edit stayed on.");
        deadline.Editor!.CancelCommand.Execute(null);
        Assert.IsTrue(page.Links.AddCommand.CanExecute(null));

        told = 0;
        page.Overview.Shortlist.AddCommand.Execute(null);
        Assert.IsNotNull(page.Overview.Shortlist.Editor, "The shortlist's editor did not open.");
        Assert.IsGreaterThan(0, told, "The card did not hear the shortlist's editor open.");
        Assert.IsFalse(page.Links.AddCommand.CanExecute(null), "Add Link stayed on beside the shortlist's editor.");
        Assert.IsFalse(page.Row(Data).DeleteCommand.CanExecute(null));
        page.Overview.Shortlist.Editor!.CancelCommand.Execute(null);
        Assert.IsTrue(page.Links.AddCommand.CanExecute(null));
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    private static LinkField Field(TagsLinksTestPage page, LinkFieldKind kind) => kind switch
    {
        LinkFieldKind.ManuscriptUrl => page.Links.ManuscriptUrl,
        LinkFieldKind.PreprintDoi => page.Links.PreprintDoi,
        _ => page.Links.PreprintUrl,
    };

    private static Manuscript Paper(params string[] links)
    {
        Manuscript paper = Papers.Paper("A Study of Links", PaperStage.Draft);
        foreach (string label in links)
        {
            paper.RelatedLinks.Add(new ManuscriptExternalLink
            {
                Label = label,
                Url = label switch
                {
                    Osf => OsfUrl,
                    Data => DataUrl,
                    _ => PreregUrl,
                },
            });
        }

        return paper;
    }
}
