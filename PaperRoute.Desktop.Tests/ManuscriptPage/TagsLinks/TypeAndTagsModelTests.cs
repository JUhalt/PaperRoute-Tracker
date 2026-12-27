using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Overview.TagsLinks;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.TagsLinks;

// Build 9 (#424, TAGSLINKS) with no window: the Overview's Type and tags
// card as 1.0.x has it (EditManuscriptForm.vb:2245-2292,
// Controls\TagChips.vb): the kind of work chosen from the core's nine
// types; tags added in the core's normal form and never twice, removed in
// any capitalization, the last one by Backspace in the empty box; the
// library's tags suggested; a tag's colour; text left in the box added by
// Save; and the card off while the library may not be written. Every change
// waits for the page's Save. Nothing touches a disk.
[TestClass]
public sealed class TypeAndTagsModelTests : StorageCheckedTests
{
    private const string Methods = "methods";
    private const string OpenScience = "open science";

    // The type list holds the core's nine types under its names, in its
    // order; the card shows the manuscript's type and its tags as chips, each
    // in the library's colour for it or the one its name gives.
    [TestMethod]
    public async Task TheCardShowsTheTypeAndTheTagsInTheirColours()
    {
        Manuscript paper = Paper(WorkType.BookChapter, Methods, OpenScience);
        var library = new AuthorLibraryData { TagColors = [new TagColor { Tag = Methods, Color = TagPalette.Rose }] };
        TagsLinksTestPage page = await TagsLinksTestPage.Open(paper, library);

        CollectionAssert.AreEqual(
            new[] { "Not specified", "Journal article", "Preprint", "Conference paper", "Conference abstract", "Poster", "Book chapter", "Thesis or dissertation", "Other" },
            TypeAndTags.Types.Select(choice => choice.Name).ToArray());
        CollectionAssert.AreEqual(Enum.GetValues<WorkType>(), TypeAndTags.Types.Select(choice => choice.Type).ToArray());
        Assert.AreEqual(WorkType.BookChapter, page.Tags.SelectedType?.Type);
        Assert.AreEqual("Book chapter", page.Tags.SelectedType?.ToString());

        Assert.IsTrue(page.Tags.HasTags);
        CollectionAssert.AreEqual(new[] { Methods, OpenScience }, page.Tags.Tags.Select(chip => chip.Text).ToArray());
        Assert.AreEqual(TagPalette.Rose, page.Chip(Methods).Palette);
        Assert.AreEqual("tag-rose", page.Chip(Methods).PaletteClass);
        Assert.AreEqual(WorkTypeService.ColorOf(OpenScience, library), page.Chip(OpenScience).Palette);
        Assert.AreEqual("Tag methods", page.Chip(Methods).Name);
        Assert.AreEqual("Remove tag methods", page.Chip(Methods).RemoveName);
        CollectionAssert.AreEqual(
            new[] { "Teal", "Blue", "Violet", "Rose", "Amber", "Green", "Slate", "Orange" },
            TagChip.Colors.Select(choice => choice.Name).ToArray());
        Assert.IsTrue(page.Overview.ShowsTagsAndLinks);
        Assert.IsFalse(page.Frame.HasUnsavedWork, "Showing the card changed the manuscript.");
        Assert.IsTrue(page.Tags.CanEdit);
        Assert.IsFalse(page.Tags.HasWhyOff);
    }

    // A type chosen goes into the working copy and waits: the saved record
    // keeps its type until the page's Save, and Discard brings it back.
    [TestMethod]
    public async Task ATypeChosenWaitsForSaveAndIsSaved()
    {
        Manuscript paper = Paper(WorkType.JournalArticle);
        TagsLinksTestPage page = await TagsLinksTestPage.Open(paper);
        var told = new List<string?>();
        page.Tags.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        page.Tags.SelectedType = TypeAndTags.Types.Single(choice => choice.Type == WorkType.Thesis);

        Assert.AreEqual(WorkType.Thesis, page.Working.WorkType);
        Assert.AreEqual(WorkType.Thesis, page.Tags.SelectedType?.Type);
        Assert.Contains(nameof(TypeAndTags.SelectedType), told);
        Assert.AreEqual(WorkType.JournalArticle, page.Saved.WorkType, "The type was written before Save.");
        Assert.IsTrue(page.Frame.HasUnsavedWork);

        page.Frame.Discard();
        Assert.AreEqual(WorkType.JournalArticle, page.Tags.SelectedType?.Type, "Discard kept the type chosen.");
        Assert.IsFalse(page.Frame.HasUnsavedWork);

        page.Tags.SelectedType = TypeAndTags.Types.Single(choice => choice.Type == WorkType.Poster);
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual(1, page.Store.Writes);
        Assert.AreEqual(WorkType.Poster, page.Saved.WorkType);
        Assert.AreEqual(WorkType.Poster, page.Tags.SelectedType?.Type);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // What is typed becomes a tag in the core's normal form: trimmed, no
    // leading #, single spaces, 40 characters at most. A tag the manuscript
    // has in any capitalization is not added twice, an empty one is not
    // added, and each time the box is cleared.
    [TestMethod]
    public async Task TagsAreAddedTrimmedAndNotAddedTwice()
    {
        Manuscript paper = Paper(WorkType.JournalArticle, Methods);
        TagsLinksTestPage page = await TagsLinksTestPage.Open(paper);

        Assert.IsTrue(page.AddTag("  #Open   science  "));
        Assert.AreEqual(string.Empty, page.Tags.TagText);
        CollectionAssert.AreEqual(new[] { Methods, "Open science" }, page.Working.Tags.ToArray());

        Assert.IsTrue(page.AddTag("OPEN SCIENCE"));
        Assert.IsTrue(page.AddTag(" Methods "));
        Assert.AreEqual(string.Empty, page.Tags.TagText, "A tag the manuscript has stayed in the box.");
        Assert.IsTrue(page.AddTag("   "));
        Assert.IsTrue(page.AddTag("#"));
        CollectionAssert.AreEqual(new[] { Methods, "Open science" }, page.Working.Tags.ToArray());

        string longTag = new string('a', 39) + " bcdef";
        Assert.IsTrue(page.AddTag(longTag));
        Assert.AreEqual(WorkTypeService.NormalizeTag(longTag), page.Working.Tags[^1]);
        Assert.AreEqual(new string('a', 39), page.Working.Tags[^1], "A long tag is cut at 40 characters and trimmed.");

        CollectionAssert.AreEqual(page.Working.Tags.ToArray(), page.Tags.Tags.Select(chip => chip.Text).ToArray());
        CollectionAssert.AreEqual(new[] { Methods }, page.Saved.Tags.ToArray(), "A tag was written before Save.");
        Assert.IsTrue(await page.Frame.SaveAsync());
        CollectionAssert.AreEqual(new[] { Methods, "Open science", new string('a', 39) }, page.Saved.Tags.ToArray());
        Assert.AreEqual(1, page.Store.Writes);
    }

    // Backspace in the empty box removes the last tag; with text in the box
    // it is the box's own key.
    [TestMethod]
    public async Task BackspaceRemovesTheLastTagOnlyFromAnEmptyBox()
    {
        Manuscript paper = Paper(WorkType.JournalArticle, Methods, OpenScience, "teaching");
        TagsLinksTestPage page = await TagsLinksTestPage.Open(paper);

        page.Tags.TagText = "te";
        page.Tags.RemoveLastTag();
        Assert.HasCount(3, page.Working.Tags);

        page.Tags.TagText = string.Empty;
        page.Tags.RemoveLastTag();
        CollectionAssert.AreEqual(new[] { Methods, OpenScience }, page.Working.Tags.ToArray());
        page.Tags.RemoveLastTag();
        page.Tags.RemoveLastTag();
        page.Tags.RemoveLastTag();
        Assert.IsEmpty(page.Working.Tags);
        Assert.IsFalse(page.Tags.HasTags);
        Assert.HasCount(3, page.Saved.Tags, "A tag was removed before Save.");
    }

    // A chip's Remove takes the tag out in every capitalization, as today's
    // editor does, and asks for the keyboard in the box; Discard brings the
    // tags back.
    [TestMethod]
    public async Task AChipIsRemovedInAnyCapitalizationAndTheBoxTakesTheKeyboard()
    {
        Manuscript paper = Paper(WorkType.JournalArticle, "Open", Methods, "open");
        TagsLinksTestPage page = await TagsLinksTestPage.Open(paper);
        Assert.HasCount(3, page.Tags.Tags);
        Assert.IsTrue(page.Chip("Open").RemoveCommand.CanExecute(null));

        page.Chip("Open").RemoveCommand.Execute(null);

        CollectionAssert.AreEqual(new[] { Methods }, page.Working.Tags.ToArray());
        CollectionAssert.AreEqual(new[] { Methods }, page.Tags.Tags.Select(chip => chip.Text).ToArray());
        Assert.AreEqual(1, page.BoxFocus, "The box was not asked to take the keyboard.");
        Assert.IsTrue(page.Frame.HasUnsavedWork);

        page.Frame.Discard();
        CollectionAssert.AreEqual(new[] { "Open", Methods, "open" }, page.Tags.Tags.Select(chip => chip.Text).ToArray(), "Discard did not bring the tags back.");
        Assert.AreEqual(0, page.Store.Writes);
    }

    // The box suggests every tag of the library, the most used first, as the
    // core lists them.
    [TestMethod]
    public async Task SuggestionsAreTheLibrarysTagsMostUsedFirst()
    {
        Manuscript paper = Paper(WorkType.JournalArticle, Methods);
        Manuscript second = Papers.Paper("A Second Study", PaperStage.Draft);
        second.Tags = ["teaching", OpenScience];
        Manuscript third = Papers.Paper("A Third Study", PaperStage.Draft);
        third.Tags = [OpenScience];
        TagsLinksTestPage page = await TagsLinksTestPage.Open(paper, others: [second, third]);

        CollectionAssert.AreEqual(new[] { OpenScience, Methods, "teaching" }, page.Tags.Suggestions.ToArray());
        CollectionAssert.AreEqual(WorkTypeService.AllTags(page.Store.Manuscripts).ToArray(), page.Tags.Suggestions.ToArray());
    }

    // A colour chosen for a tag is the author library's: the chip shows it
    // at once, it waits with the page's other changes, a second choice
    // replaces the first, Discard drops it, and Save writes it to the author
    // file with the manuscript.
    [TestMethod]
    public async Task AColourChosenIsTheLibrarysAndIsSavedWithThePage()
    {
        Manuscript paper = Paper(WorkType.JournalArticle, Methods);
        var library = new AuthorLibraryData { TagColors = [new TagColor { Tag = Methods, Color = TagPalette.Teal }] };
        TagsLinksTestPage page = await TagsLinksTestPage.Open(paper, library);
        Assert.AreEqual(TagPalette.Teal, page.Chip(Methods).Palette);

        page.Chip(Methods).SetColor(TagPalette.Amber);
        Assert.AreEqual(TagPalette.Amber, page.Chip(Methods).Palette);
        Assert.AreEqual("tag-amber", page.Chip(Methods).PaletteClass);
        Assert.IsTrue(page.Frame.HasUnsavedWork, "A colour chosen is not an unsaved change.");
        Assert.AreEqual(TagPalette.Teal, WorkTypeService.ColorOf(Methods, page.Store.AuthorFile), "The colour was written before Save.");

        page.Frame.Discard();
        Assert.AreEqual(TagPalette.Teal, page.Chip(Methods).Palette, "Discard kept the colour chosen.");
        Assert.IsFalse(page.Frame.HasUnsavedWork);

        page.Chip(Methods).SetColor(TagPalette.Amber);
        page.Chip(Methods).SetColor(TagPalette.Violet);
        Assert.HasCount(1, page.Frame.Copy.Delta.TagColors, "A second choice did not replace the first.");
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual(1, page.Store.Writes);
        Assert.AreEqual(TagPalette.Violet, WorkTypeService.ColorOf(Methods, page.Store.AuthorFile));
        Assert.AreEqual(TagPalette.Violet, page.Chip(Methods).Palette);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // Text left in the box is the section's pending input: the page has
    // unsaved work, a recovery draft carries it as a tag and leaves the box
    // alone, Save adds it as a tag and clears the box, and Discard clears it.
    [TestMethod]
    public async Task TextInTheBoxIsPendingSaveAddsItAndDiscardClearsIt()
    {
        Manuscript paper = Paper(WorkType.JournalArticle, Methods);
        TagsLinksTestPage page = await TagsLinksTestPage.Open(paper);
        int told = 0;
        page.Overview.PendingChanged += (_, _) => told++;

        page.Tags.TagText = "  ";
        Assert.IsFalse(page.Overview.HasPendingInput(), "Blank text in the box is pending.");
        page.Tags.TagText = " left in the box ";
        Assert.IsTrue(page.Overview.HasPendingInput());
        Assert.IsGreaterThan(0, told, "The section did not say its pending input began.");
        Assert.IsTrue(page.Frame.HasUnsavedWork);

        var draft = new Manuscript { Tags = [Methods] };
        page.Overview.ApplyPending(draft, PendingUse.Draft);
        CollectionAssert.AreEqual(new[] { Methods, "left in the box" }, draft.Tags.ToArray());
        Assert.AreEqual(" left in the box ", page.Tags.TagText, "A draft cleared the box.");
        CollectionAssert.AreEqual(new[] { Methods }, page.Working.Tags.ToArray(), "A draft changed the page.");

        Assert.IsTrue(await page.Frame.SaveAsync());
        CollectionAssert.AreEqual(new[] { Methods, "left in the box" }, page.Saved.Tags.ToArray());
        Assert.AreEqual(string.Empty, page.Tags.TagText);
        Assert.IsFalse(page.Frame.HasUnsavedWork);

        page.Tags.TagText = "dropped";
        Assert.IsTrue(page.Frame.HasUnsavedWork);
        page.Frame.Discard();
        Assert.AreEqual(string.Empty, page.Tags.TagText, "Discard kept the text in the box.");
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        CollectionAssert.AreEqual(new[] { Methods, "left in the box" }, page.Saved.Tags.ToArray());
    }

    // The card is off while the library may not be written, and the line
    // under it says why: nothing is added, removed, recoloured or chosen,
    // and what was typed stays in the box.
    [TestMethod]
    [DataRow("read-only")]
    [DataRow("busy")]
    public async Task TheCardIsOffWhileTheLibraryMayNotBeWritten(string state)
    {
        Manuscript paper = Paper(WorkType.JournalArticle, Methods, OpenScience);
        TagsLinksTestPage page = await TagsLinksTestPage.Open(paper);
        Assert.IsTrue(page.Tags.CanEdit);
        Assert.IsTrue(page.Tags.IsEditable);
        TagPalette colour = page.Chip(Methods).Palette;
        int told = 0;
        page.Chip(Methods).RemoveCommand.CanExecuteChanged += (_, _) => told++;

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
        Assert.IsFalse(page.Tags.CanEdit, $"The card is on ({state}).");
        Assert.AreEqual(expected, page.Tags.WhyOff);
        Assert.IsTrue(page.Tags.HasWhyOff);
        Assert.AreEqual(state == "busy", page.Tags.IsEditable, "The list and the box stay on during library work, and are off in a library that cannot be saved.");
        Assert.AreEqual(state == "busy", page.Chip(Methods).ShowsRemove);
        Assert.IsGreaterThan(0, told, $"The chip's Remove was not told ({state}).");
        Assert.IsFalse(page.Chip(Methods).RemoveCommand.CanExecute(null));

        Assert.IsFalse(page.AddTag("not now"), "A tag was added.");
        Assert.AreEqual("not now", page.Tags.TagText, "What was typed did not stay in the box.");
        page.Tags.TagText = string.Empty;
        page.Tags.RemoveLastTag();
        page.Chip(Methods).RemoveCommand.Execute(null);
        page.Chip(Methods).SetColor(colour == TagPalette.Rose ? TagPalette.Blue : TagPalette.Rose);
        page.Tags.SelectedType = TypeAndTags.Types.Single(choice => choice.Type == WorkType.Other);

        CollectionAssert.AreEqual(new[] { Methods, OpenScience }, page.Working.Tags.ToArray());
        Assert.AreEqual(colour, page.Chip(Methods).Palette);
        Assert.IsTrue(page.Frame.Copy.Delta.IsEmpty);
        Assert.AreEqual(WorkType.JournalArticle, page.Tags.SelectedType?.Type);
        Assert.AreEqual(0, page.BoxFocus);
        Assert.AreEqual(0, page.Store.Writes);

        if (state == "busy")
        {
            page.Session.SetWorking(false);
            Assert.IsTrue(page.Tags.CanEdit, "The card stayed off after the work ended.");
            Assert.IsFalse(page.Tags.HasWhyOff, "The line stayed after the work ended.");
            Assert.IsTrue(page.AddTag("now"));
            CollectionAssert.AreEqual(new[] { Methods, OpenScience, "now" }, page.Working.Tags.ToArray());
        }
    }

    // A new manuscript's page is today's Add Manuscript dialog, which has no
    // type, tags or links: neither card shows until the record is created.
    [TestMethod]
    public async Task ANewManuscriptShowsNeitherCard()
    {
        TagsLinksTestPage page = await TagsLinksTestPage.Open(Paper(WorkType.JournalArticle, Methods));
        Assert.IsTrue(page.Overview.ShowsTagsAndLinks);
        var told = new List<string?>();
        page.Overview.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        page.Frame.Shown(PageRequest.NewManuscript());

        Assert.IsTrue(page.Overview.IsNewManuscript, "The page did not open a new manuscript.");
        Assert.IsFalse(page.Overview.ShowsTagsAndLinks);
        Assert.Contains(nameof(OverviewSection.ShowsTagsAndLinks), told);
        Assert.IsFalse(page.Tags.HasTags);
        Assert.IsFalse(page.Links.HasRows);
    }

    private static Manuscript Paper(WorkType type, params string[] tags)
    {
        Manuscript paper = Papers.Paper("A Study of Tags", PaperStage.Draft);
        paper.WorkType = type;
        paper.Tags = [.. tags];
        return paper;
    }
}
