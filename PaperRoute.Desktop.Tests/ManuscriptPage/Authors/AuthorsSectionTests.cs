using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Authors;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Authors;

// Build 9's A1a and A1b with no window: the Authors section of the
// manuscript page as the shell makes it (the catalog's row over the shell's
// services, shown through the navigator), over a library in memory that
// saves through the store in memory (AuthorsTestSession). The rows as
// today's list reads them, Add Author and its pending row, the editor and
// its Cancel, the corresponding rule, Move and Remove with where the
// keyboard goes, New person... and New affiliation... into the delta and on
// to the author "file" at Save, Discard, and the read-only and busy rules.
// Nothing touches a disk.
[TestClass]
public sealed class AuthorsSectionTests : StorageCheckedTests
{
    private const string Lab = "Analytical Engine Lab";
    private const string Yard = "Navy Computation Yard";

    private static readonly Guid Ada = Guid.Parse("a1a00000-0000-4000-8000-000000000001");
    private static readonly Guid Grace = Guid.Parse("a1a00000-0000-4000-8000-000000000002");
    private static readonly Guid Katherine = Guid.Parse("a1a00000-0000-4000-8000-000000000003");
    private static readonly Guid Gone = Guid.Parse("a1a00000-0000-4000-8000-000000000009");
    private static readonly Guid LabId = Guid.Parse("a1a00000-0000-4000-8000-000000000011");
    private static readonly Guid YardId = Guid.Parse("a1a00000-0000-4000-8000-000000000012");

    // The rows read as today's list (EditManuscriptForm.vb:2730-2804): the
    // number, the name, Me, Corresponding, and the affiliations; a person
    // the library lacks is today's placeholder; and today's info line.
    [TestMethod]
    public async Task TheRowsReadAsTodaysList()
    {
        Page page = await Page.Open(Paper(Author(Ada, true, LabId, YardId), Author(Grace), Author(Gone)));

        CollectionAssert.AreEqual(
            new[] { "1. Ada Lovelace  •  Me  •  Corresponding", "2. Grace Hopper", "3. [Missing author record]" },
            page.Section.Rows.Select(row => row.Line).ToArray());
        Assert.AreEqual(Lab + "; " + Yard, page.Section.Rows[0].AffiliationsText);
        Assert.AreEqual("1. Ada Lovelace  •  Me  •  Corresponding  —  " + Lab + "; " + Yard, page.Section.Rows[0].AutomationName);
        Assert.IsTrue(page.Section.Rows[2].IsMissing);
        Assert.AreEqual("3 structured authors. Order is manuscript-specific.", page.Section.InfoText);
        Assert.AreEqual("Authors", page.Section.Title);
    }

    [TestMethod]
    public async Task NoAuthorsSaysTodaysInfoLine()
    {
        Page page = await Page.Open(Paper());

        Assert.IsEmpty(page.Section.Rows);
        Assert.AreEqual("No authors assigned yet. Use Add Author to build the manuscript author list.", page.Section.InfoText);
        Assert.IsTrue(page.Section.AddAuthorCommand.CanExecute(null));
    }

    // Add Author: an empty row at the end, its editor open, the keyboard on
    // its picker, which leaves out the people already on the manuscript and
    // chooses no one.
    [TestMethod]
    public async Task AddAuthorOpensAnEmptyRowWithItsPicker()
    {
        Page page = await Page.Open(Paper(Author(Ada)));

        page.Section.AddAuthorCommand.Execute(null);

        AuthorRow added = page.Section.Rows[^1];
        Assert.IsTrue(added.IsPending);
        Assert.AreEqual("2. New author", added.Line);
        Assert.AreSame(added.Editor, page.Section.Editor);
        Assert.IsNull(page.Section.Editor!.SelectedPerson, "The picker chose someone.");
        CollectionAssert.AreEqual(new[] { "Grace Hopper", "Katherine Johnson" }, page.Section.Editor.People.Select(person => person.Text).ToArray());
        Assert.AreEqual(new AuthorFocusRequest(added, AuthorFocus.Person), page.Focus[^1]);
        Assert.HasCount(1, page.Frame.Copy.Working.Authors);
    }

    [TestMethod]
    public async Task ARowJoinsWhenAPersonIsChosen()
    {
        Page page = await Page.Open(Paper(Author(Ada, true)));
        page.Section.AddAuthorCommand.Execute(null);
        AuthorRow added = page.Section.Rows[^1];
        AuthorEditor editor = page.Section.Editor!;
        editor.Affiliations.Single(choice => choice.Text == Yard).IsChecked = true;
        editor.IsCorresponding = true;
        Assert.HasCount(1, page.Frame.Copy.Working.Authors, "The pending row joined before it had a person.");

        editor.SelectedPerson = editor.People.Single(person => person.Id == Grace);

        Assert.IsFalse(page.Section.HasPendingInput());
        Assert.AreSame(added, page.Section.Rows[1], "The row was made again when it joined.");
        Assert.AreEqual("2. Grace Hopper  •  Corresponding", added.Line);
        ManuscriptAuthor joined = page.Frame.Copy.Working.Authors[1];
        Assert.AreEqual(Grace, joined.AuthorId);
        CollectionAssert.AreEqual(new[] { YardId }, joined.AffiliationIds);
        CollectionAssert.AreEqual(new[] { false, true }, page.Frame.Copy.Working.Authors.Select(author => author.IsCorrespondingAuthor).ToArray(), "The rule of one corresponding author did not hold when the row joined.");
        Assert.IsTrue(page.Frame.HasUnsavedWork);
    }

    // A row with no person is pending input: Save drops it while nothing is
    // chosen on it, and stops on it, beside its picker, once something is.
    [TestMethod]
    public async Task ARowWithoutAPersonIsPendingInput()
    {
        Page page = await Page.Open(Paper(Author(Ada)));
        page.Section.AddAuthorCommand.Execute(null);
        Assert.IsTrue(page.Section.HasPendingInput());
        Assert.IsTrue(page.Frame.HasUnsavedWork, "An open row did not count as unsaved.");

        Assert.IsTrue(await page.Frame.SaveAsync(), "A blank row stopped Save.");
        Assert.IsFalse(page.Section.HasPendingInput());
        Assert.HasCount(1, page.Section.Rows);
        Assert.AreEqual(0, page.Store.Saves, "Save wrote with nothing changed.");

        page.Section.AddAuthorCommand.Execute(null);
        page.Section.Editor!.IsCorresponding = true;
        page.Focus.Clear();
        Assert.IsFalse(await page.Frame.SaveAsync(), "Save went on with a row that has no person.");

        Assert.AreEqual(0, page.Store.Saves);
        Assert.AreEqual(new FieldProblem(AuthorsSection.PersonField, AuthorsSection.PersonRequired), page.Frame.Problems.Single());
        Assert.AreEqual("Choose a person for this author, or choose Cancel.", page.Section.Editor!.PersonProblem);
        Assert.AreEqual(new AuthorFocusRequest(page.Section.Rows[^1], AuthorFocus.Person), page.Focus[^1]);
    }

    // Done on a row with no person says why it cannot close.
    [TestMethod]
    public async Task DoneWithoutAPersonSaysWhy()
    {
        Page page = await Page.Open(Paper());
        page.Section.AddAuthorCommand.Execute(null);

        page.Section.Editor!.DoneCommand.Execute(null);

        Assert.IsNotNull(page.Section.Editor);
        Assert.AreEqual(AuthorsSection.PersonRequired, page.Section.Editor.PersonProblem);
    }

    [TestMethod]
    public async Task ThePickerLeavesOutPeopleAlreadyOnTheManuscriptButTheRowsOwn()
    {
        Page page = await Page.Open(Paper(Author(Ada), Author(Grace)));

        page.Section.Rows[1].EditCommand.Execute(null);

        CollectionAssert.AreEqual(new[] { "Grace Hopper", "Katherine Johnson" }, page.Section.Editor!.People.Select(person => person.Text).ToArray());
        Assert.AreEqual(Grace, page.Section.Editor.SelectedPerson?.Id);
    }

    [TestMethod]
    public async Task EveryoneAssignedSaysSoInThePicker()
    {
        Page page = await Page.Open(Paper(Author(Ada), Author(Grace), Author(Katherine)));

        page.Section.AddAuthorCommand.Execute(null);

        Assert.IsFalse(page.Section.Editor!.HasPeople);
        Assert.AreEqual("Every author in the reusable library is already assigned to this manuscript.", page.Section.Editor.PeopleMessage);
        Assert.IsNull(page.Section.Editor.NewPerson, "New person... opened on a library with people in it.");
    }

    // An empty library: Add Author says so and opens New person... (today's
    // Add Author opened Manage Library).
    [TestMethod]
    public async Task AnEmptyLibraryExplainsAndOffersNewPerson()
    {
        Page page = await Page.Open(Paper(), new AuthorLibraryData());

        page.Section.AddAuthorCommand.Execute(null);

        AuthorEditor editor = page.Section.Editor!;
        Assert.AreEqual("The reusable author library has no people yet. New person... adds someone to it.", editor.PeopleMessage);
        Assert.IsNotNull(editor.NewPerson, "New person... did not open.");
        Assert.AreEqual("The reusable library has no affiliations yet.", AuthorEditor.NoAffiliations);
        Assert.IsFalse(editor.HasAffiliations);
        Assert.AreEqual(new AuthorFocusRequest(page.Section.Rows[^1], AuthorFocus.NewPerson), page.Focus[^1]);
    }

    // Cancel (and Esc) takes out a row added in this edit.
    [TestMethod]
    public async Task EscRemovesAnAddedRow()
    {
        Page page = await Page.Open(Paper(Author(Ada, true)));
        page.Section.AddAuthorCommand.Execute(null);
        AuthorEditor editor = page.Section.Editor!;
        editor.IsCorresponding = true;
        editor.SelectedPerson = editor.People.Single(person => person.Id == Grace);
        Assert.HasCount(2, page.Frame.Copy.Working.Authors);

        editor.CancelCommand.Execute(null);

        Assert.HasCount(1, page.Frame.Copy.Working.Authors);
        Assert.IsTrue(page.Frame.Copy.Working.Authors[0].IsCorrespondingAuthor, "Cancel did not put back the first row's flag.");
        Assert.HasCount(1, page.Section.Rows);
        Assert.IsNull(page.Section.Editor);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        Assert.AreEqual(new AuthorFocusRequest(null, AuthorFocus.AddAuthor), page.Focus[^1]);
    }

    [TestMethod]
    public async Task CancelOnAPendingRowDropsIt()
    {
        Page page = await Page.Open(Paper(Author(Ada)));
        page.Section.AddAuthorCommand.Execute(null);

        page.Section.Editor!.CancelCommand.Execute(null);

        Assert.IsFalse(page.Section.HasPendingInput());
        Assert.HasCount(1, page.Section.Rows);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // Cancel puts back the row and every row's flag as they were at opening.
    [TestMethod]
    public async Task EscRestoresAnEditedRowAndEveryCorrespondingFlag()
    {
        Page page = await Page.Open(Paper(Author(Ada, true, LabId), Author(Grace)));
        AuthorRow second = page.Section.Rows[1];
        second.EditCommand.Execute(null);
        AuthorEditor editor = page.Section.Editor!;

        editor.IsCorresponding = true;
        editor.Affiliations.Single(choice => choice.Text == Yard).IsChecked = true;
        editor.SelectedPerson = editor.People.Single(person => person.Id == Katherine);
        Assert.AreEqual("2. Katherine Johnson  •  Corresponding", second.Line);
        CollectionAssert.AreEqual(new[] { false, true }, page.Frame.Copy.Working.Authors.Select(author => author.IsCorrespondingAuthor).ToArray());

        editor.CancelCommand.Execute(null);

        Assert.AreEqual(Grace, page.Frame.Copy.Working.Authors[1].AuthorId);
        Assert.IsEmpty(page.Frame.Copy.Working.Authors[1].AffiliationIds);
        CollectionAssert.AreEqual(new[] { true, false }, page.Frame.Copy.Working.Authors.Select(author => author.IsCorrespondingAuthor).ToArray());
        Assert.AreSame(second, page.Section.Rows[1], "The row was made again.");
        Assert.AreEqual("2. Grace Hopper", second.Line);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        Assert.AreEqual(new AuthorFocusRequest(second, AuthorFocus.Edit), page.Focus[^1]);
    }

    // At most one corresponding author (EditManuscriptForm.vb:3332-3355).
    [TestMethod]
    public async Task TickingCorrespondingClearsTheOthers()
    {
        Page page = await Page.Open(Paper(Author(Ada, true), Author(Grace), Author(Katherine)));

        page.Section.Rows[2].EditCommand.Execute(null);
        page.Section.Editor!.IsCorresponding = true;

        CollectionAssert.AreEqual(new[] { false, false, true }, page.Frame.Copy.Working.Authors.Select(author => author.IsCorrespondingAuthor).ToArray());
        CollectionAssert.AreEqual(
            new[] { "1. Ada Lovelace  •  Me", "2. Grace Hopper", "3. Katherine Johnson  •  Corresponding" },
            page.Section.Rows.Select(row => row.Line).ToArray());

        page.Section.Editor.IsCorresponding = false;
        Assert.IsFalse(page.Frame.Copy.Working.Authors.Any(author => author.IsCorrespondingAuthor), "Clearing the flag set another.");
    }

    // Move Up and Move Down keep the moved row, its view and the keyboard on
    // its Edit; the ends are off.
    [TestMethod]
    public async Task MovingARowKeepsItAndTheKeyboardOnIt()
    {
        Page page = await Page.Open(Paper(Author(Ada), Author(Grace), Author(Katherine)));
        AuthorRow grace = page.Section.Rows[1];
        Assert.IsFalse(page.Section.Rows[0].MoveUpCommand.CanExecute(null));
        Assert.IsFalse(page.Section.Rows[2].MoveDownCommand.CanExecute(null));

        grace.MoveUpCommand.Execute(null);

        CollectionAssert.AreEqual(new[] { Grace, Ada, Katherine }, page.Frame.Copy.Working.Authors.Select(author => author.AuthorId).ToArray());
        Assert.AreSame(grace, page.Section.Rows[0]);
        Assert.AreEqual("1. Grace Hopper", grace.Line);
        Assert.AreEqual(new AuthorFocusRequest(grace, AuthorFocus.Edit), page.Focus[^1]);
        Assert.IsFalse(grace.MoveUpCommand.CanExecute(null), "The first row can still move up.");

        grace.MoveDownCommand.Execute(null);
        grace.MoveDownCommand.Execute(null);
        CollectionAssert.AreEqual(new[] { Ada, Katherine, Grace }, page.Frame.Copy.Working.Authors.Select(author => author.AuthorId).ToArray());
        Assert.AreSame(grace, page.Section.Rows[2]);
        Assert.IsTrue(page.Frame.HasUnsavedWork);
    }

    // Remove asks nothing and puts the keyboard on the next row's Edit, the
    // last row's when the last went, and on Add Author when none is left.
    [TestMethod]
    public async Task RemoveAsksNothingAndFocusesTheNextRow()
    {
        Page page = await Page.Open(Paper(Author(Ada), Author(Grace), Author(Katherine)));
        AuthorRow katherine = page.Section.Rows[2];

        page.Section.Rows[1].RemoveCommand.Execute(null);
        Assert.AreEqual(new AuthorFocusRequest(katherine, AuthorFocus.Edit), page.Focus[^1]);
        CollectionAssert.AreEqual(new[] { Ada, Katherine }, page.Frame.Copy.Working.Authors.Select(author => author.AuthorId).ToArray());
        Assert.AreEqual("2. Katherine Johnson", katherine.Line);

        katherine.RemoveCommand.Execute(null);
        Assert.AreEqual(new AuthorFocusRequest(page.Section.Rows[0], AuthorFocus.Edit), page.Focus[^1]);

        page.Section.Rows[0].RemoveCommand.Execute(null);
        Assert.AreEqual(new AuthorFocusRequest(null, AuthorFocus.AddAuthor), page.Focus[^1]);
        Assert.IsEmpty(page.Section.Rows);
    }

    // A person the library lacks shows today's text and does not stop Save.
    [TestMethod]
    public async Task AMissingPersonShowsItsTextAndDoesNotBlockSave()
    {
        Page page = await Page.Open(Paper(Author(Gone), Author(Ada)));
        Assert.AreEqual("1. [Missing author record]", page.Section.Rows[0].Line);

        page.Section.Rows[1].MoveUpCommand.Execute(null);

        Assert.IsTrue(await page.Frame.SaveAsync(), "A missing person stopped Save.");
        CollectionAssert.AreEqual(new[] { Ada, Gone }, page.Saved.Authors.Select(author => author.AuthorId).ToArray());
    }

    // Done writes the affiliations as the list holds them, so one no longer
    // in the library is dropped, as today's Save drops it (design row 43).
    [TestMethod]
    public async Task EditingDropsAffiliationsNoLongerInTheLibrary()
    {
        Page page = await Page.Open(Paper(Author(Ada, false, LabId, Gone)));
        Assert.AreEqual(Lab, page.Section.Rows[0].AffiliationsText);

        page.Section.Rows[0].EditCommand.Execute(null);
        page.Section.Editor!.DoneCommand.Execute(null);

        CollectionAssert.AreEqual(new[] { LabId }, page.Frame.Copy.Working.Authors[0].AffiliationIds);
        Assert.IsNull(page.Section.Editor);
        Assert.AreEqual(new AuthorFocusRequest(page.Section.Rows[0], AuthorFocus.Edit), page.Focus[^1]);
    }

    // Every change is unsaved until Save, and Save writes it; an editor open
    // closes, and the row keeps its view.
    [TestMethod]
    public async Task EveryAuthorsChangeIsUnsavedAndSaved()
    {
        Page page = await Page.Open(Paper(Author(Ada, true), Author(Grace)));
        AuthorRow grace = page.Section.Rows[1];
        grace.EditCommand.Execute(null);
        page.Section.Editor!.Affiliations.Single(choice => choice.Text == Lab).IsChecked = true;
        Assert.IsTrue(page.Frame.HasUnsavedWork);
        Assert.AreEqual(0, page.Store.Saves);

        Assert.IsTrue(await page.Frame.SaveAsync());

        Assert.IsNull(page.Section.Editor, "Save left the editor open.");
        Assert.AreSame(grace, page.Section.Rows[1], "Save made the row again.");
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        CollectionAssert.AreEqual(new[] { LabId }, page.Saved.Authors[1].AffiliationIds);
        Assert.AreEqual(1, page.Store.Saves);
    }

    // New person... and New affiliation... check as today's windows and go
    // to the working copy's delta, not the author "file".
    [TestMethod]
    public async Task NewPersonAndNewAffiliationGoToTheDelta()
    {
        Page page = await Page.Open(Paper(Author(Ada)));
        page.Section.AddAuthorCommand.Execute(null);
        AuthorEditor editor = page.Section.Editor!;

        editor.StartNewPersonCommand.Execute(null);
        NewPersonForm person = editor.NewPerson!;
        person.AddCommand.Execute(null);
        Assert.AreEqual("Enter a name or a display-name override.", person.NameProblem);
        person.GivenName = "  Dorothy ";
        person.FamilyName = "Vaughan";
        person.Orcid = "0000-0002-1825-0098";
        person.AddCommand.Execute(null);
        Assert.AreEqual("Enter a valid ORCID iD, including its checksum. Example: 0000-0002-1825-0097.", person.OrcidProblem);
        Assert.AreEqual(new AuthorFocusRequest(page.Section.Rows[^1], AuthorFocus.NewPersonOrcid), page.Focus[^1]);
        person.Orcid = "https://orcid.org/0000-0002-1825-0097";
        person.AddCommand.Execute(null);

        Assert.IsNull(editor.NewPerson, "New person did not close.");
        AuthorRecord made = page.Frame.Copy.Delta.Authors.Single();
        Assert.AreEqual(("Dorothy", "Vaughan", "0000-0002-1825-0097"), (made.GivenName, made.FamilyName, made.Orcid));
        Assert.AreEqual(made.Id, editor.SelectedPerson?.Id, "The new person was not chosen.");
        Assert.AreEqual(made.Id, page.Frame.Copy.Working.Authors[^1].AuthorId, "The row did not join with the new person.");
        Assert.IsTrue(page.Frame.Copy.Library.Authors.Any(item => item.Id == made.Id), "The page's library lacks the new person.");
        Assert.IsFalse(page.Store.AuthorFile.Authors.Any(item => item.Id == made.Id), "The new person reached the author file before Save.");

        editor.StartNewAffiliationCommand.Execute(null);
        NewAffiliationForm affiliation = editor.NewAffiliation!;
        affiliation.AddCommand.Execute(null);
        Assert.AreEqual("Please enter the institution or organization.", affiliation.InstitutionProblem);
        affiliation.Institution = " Langley Lab ";
        affiliation.Country = "USA";
        affiliation.AddCommand.Execute(null);

        AffiliationRecord place = page.Frame.Copy.Delta.Affiliations.Single();
        Assert.AreEqual(("Langley Lab", "USA"), (place.Institution, place.Country));
        Assert.IsTrue(editor.Affiliations.Single(choice => choice.Id == place.Id).IsChecked, "The new affiliation was not ticked.");
        CollectionAssert.AreEqual(new[] { place.Id }, page.Frame.Copy.Working.Authors[^1].AffiliationIds);
    }

    // The person made on the page reaches the author "file" with Save, which
    // writes it first, and the manuscript names it.
    [TestMethod]
    public async Task APersonMadeOnThePageReachesTheAuthorFileOnlyAtSave()
    {
        Page page = await Page.Open(Paper());
        page.Section.AddAuthorCommand.Execute(null);
        AuthorEditor editor = page.Section.Editor!;
        editor.StartNewPersonCommand.Execute(null);
        editor.NewPerson!.DisplayOverride = "D. Vaughan";
        editor.NewPerson.AddCommand.Execute(null);
        Guid made = editor.SelectedPerson!.Id;
        Assert.IsFalse(page.Store.AuthorFile.Authors.Any(item => item.Id == made));

        Assert.IsTrue(await page.Frame.SaveAsync());

        Assert.AreEqual("D. Vaughan", page.Store.AuthorFile.Authors.Single(item => item.Id == made).DisplayName);
        Assert.AreEqual(made, page.Store.Deltas.Single().Authors.Single().Id);
        Assert.AreEqual(made, page.Saved.Authors.Single().AuthorId);
        Assert.IsTrue(page.Frame.Copy.Delta.IsEmpty, "The delta stayed after the save.");
        Assert.AreEqual("1. D. Vaughan", page.Section.Rows.Single().Line);
    }

    [TestMethod]
    public async Task DiscardDropsAPageMadePerson()
    {
        Page page = await Page.Open(Paper());
        page.Section.AddAuthorCommand.Execute(null);
        AuthorEditor editor = page.Section.Editor!;
        editor.StartNewPersonCommand.Execute(null);
        editor.NewPerson!.GivenName = "Mary";
        editor.NewPerson.FamilyName = "Jackson";
        editor.NewPerson.AddCommand.Execute(null);
        Guid made = editor.SelectedPerson!.Id;

        page.Frame.Discard();

        Assert.IsTrue(page.Frame.Copy.Delta.IsEmpty);
        Assert.IsFalse(page.Frame.Copy.Library.Authors.Any(item => item.Id == made), "Discard kept the page's person.");
        Assert.IsEmpty(page.Section.Rows);
        Assert.IsNull(page.Section.Editor);
        Assert.IsFalse(page.Store.AuthorFile.Authors.Any(item => item.Id == made));
        Assert.AreEqual(0, page.Store.Writes);
    }

    // On a library that cannot be saved every command is off, says why, and
    // refuses when it runs anyway.
    [TestMethod]
    public async Task OnALibraryThatCannotSaveEveryCommandIsOff()
    {
        Page page = await Page.Open(Paper(Author(Ada), Author(Grace)), canSave: false);
        AuthorRow first = page.Section.Rows[0];

        Assert.IsTrue(page.Section.IsReadOnly);
        Assert.AreEqual("This library is read-only: nothing changed here is saved.", page.Section.ReadOnlyLine);
        Assert.IsFalse(page.Section.AddAuthorCommand.CanExecute(null));
        Assert.IsFalse(first.EditCommand.CanExecute(null));
        Assert.IsFalse(first.MoveDownCommand.CanExecute(null));
        Assert.IsFalse(first.RemoveCommand.CanExecute(null));
        Assert.IsFalse(first.CanOpenMenu);

        page.Section.AddAuthorCommand.Execute(null);
        first.MoveDownCommand.Execute(null);
        first.RemoveCommand.Execute(null);
        first.EditCommand.Execute(null);

        Assert.IsFalse(page.Section.HasPendingInput());
        Assert.IsNull(page.Section.Editor);
        CollectionAssert.AreEqual(new[] { Ada, Grace }, page.Frame.Copy.Working.Authors.Select(author => author.AuthorId).ToArray());
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // While library work runs every command is off, an open editor refuses
    // a change, and all comes back when the work ends.
    [TestMethod]
    public async Task WhileLibraryWorkRunsEveryCommandIsOff()
    {
        Page page = await Page.Open(Paper(Author(Ada), Author(Grace)));
        page.Section.Rows[1].EditCommand.Execute(null);
        AuthorEditor editor = page.Section.Editor!;

        page.Session.SetWorking(true);

        Assert.IsTrue(page.Frame.IsInputBlocked);
        Assert.IsFalse(page.Section.AddAuthorCommand.CanExecute(null));
        Assert.IsFalse(page.Section.Rows[0].EditCommand.CanExecute(null));
        Assert.IsFalse(editor.DoneCommand.CanExecute(null));
        editor.IsCorresponding = true;
        editor.SelectedPerson = editor.People.Single(person => person.Id == Katherine);
        page.Section.Rows[0].RemoveCommand.Execute(null);
        Assert.IsFalse(editor.IsCorresponding, "The box kept a change the copy refused.");
        Assert.AreEqual(Grace, editor.SelectedPerson?.Id, "The picker kept a choice the copy refused.");
        CollectionAssert.AreEqual(new[] { Ada, Grace }, page.Frame.Copy.Working.Authors.Select(author => author.AuthorId).ToArray());
        Assert.IsFalse(page.Frame.Copy.Working.Authors.Any(author => author.IsCorrespondingAuthor));

        page.Session.SetWorking(false);

        Assert.IsTrue(page.Section.AddAuthorCommand.CanExecute(null));
        Assert.IsTrue(editor.DoneCommand.CanExecute(null));
    }

    // Only one editor is open: opening another closes the first as Done
    // closes it, and drops a pending row with nothing chosen.
    [TestMethod]
    public async Task OpeningAnotherEditorClosesTheFirst()
    {
        Page page = await Page.Open(Paper(Author(Ada), Author(Grace)));
        page.Section.AddAuthorCommand.Execute(null);

        page.Section.Rows[0].EditCommand.Execute(null);

        Assert.IsFalse(page.Section.HasPendingInput(), "The blank row stayed.");
        Assert.AreSame(page.Section.Rows[0], page.Section.Editor?.Row);
        page.Section.Rows[1].EditCommand.Execute(null);
        Assert.IsNull(page.Section.Rows[0].Editor);
        Assert.AreSame(page.Section.Rows[1].Editor, page.Section.Editor);
    }

    // A draft keeps the authors as edited and no pending row joins it.
    [TestMethod]
    public async Task ADraftLeavesThePendingRowAlone()
    {
        Page page = await Page.Open(Paper(Author(Ada)));
        page.Section.AddAuthorCommand.Execute(null);
        page.Section.Editor!.IsCorresponding = true;
        Manuscript target = page.Frame.Copy.Working;

        page.Section.ApplyPending(target, PendingUse.Draft);

        Assert.IsTrue(page.Section.HasPendingInput());
        Assert.HasCount(1, target.Authors);
        Assert.HasCount(1, page.Section.Problems(), "The row with no person is no longer a problem for Save.");
    }

    // Text typed in New person... and not added is pending input: the page
    // is unsaved, leaving asks (and with no window stays), and Save stops
    // beside the form, keeping the editor, the form and what was typed.
    [TestMethod]
    public async Task AHalfTypedNewPersonIsPendingInputAndStopsSave()
    {
        Page page = await Page.Open(Paper(Author(Ada), Author(Grace)));
        int raised = 0;
        page.Section.PendingChanged += (_, _) => raised++;
        page.Section.Rows[1].EditCommand.Execute(null);
        AuthorEditor editor = page.Section.Editor!;
        editor.StartNewPersonCommand.Execute(null);
        NewPersonForm person = editor.NewPerson!;
        Assert.IsFalse(page.Section.HasPendingInput(), "An empty form counted as pending input.");

        person.GivenName = "Dorothy";

        Assert.IsTrue(page.Section.HasPendingInput());
        Assert.IsTrue(page.Frame.HasUnsavedWork, "The typed person did not make the page unsaved.");
        Assert.AreEqual(1, raised, "The section did not say its pending input began.");
        Assert.IsFalse(await page.Frame.CanLeaveAsync(), "The page was left with the typed person and no question answered.");
        page.Focus.Clear();
        Assert.IsFalse(await page.Frame.SaveAsync(), "Save went on past the typed person.");

        Assert.AreEqual(0, page.Store.Saves);
        Assert.AreEqual(new FieldProblem(AuthorsSection.FormField, NewPersonForm.Unfinished), page.Frame.Problems.Single());
        Assert.AreSame(editor, page.Section.Editor, "Save closed the editor.");
        Assert.AreSame(person, editor.NewPerson, "Save closed the form.");
        Assert.AreEqual("Dorothy", person.GivenName);
        Assert.AreEqual("Choose Add Person to keep this person, or Cancel.", person.UnfinishedProblem);
        Assert.AreEqual(new AuthorFocusRequest(page.Section.Rows[1], AuthorFocus.NewPerson), page.Focus[^1]);

        person.AddCommand.Execute(null);
        Assert.IsFalse(page.Section.HasPendingInput());
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual("Dorothy", page.Store.AuthorFile.Authors.Single(item => item.Id == page.Saved.Authors[1].AuthorId).DisplayName);
    }

    // On an added row, a half-typed New affiliation keeps the row too, and
    // both problems are said, the form's first.
    [TestMethod]
    public async Task AHalfTypedNewAffiliationKeepsAnAddedRow()
    {
        Page page = await Page.Open(Paper(Author(Ada)));
        page.Section.AddAuthorCommand.Execute(null);
        AuthorEditor editor = page.Section.Editor!;
        editor.StartNewAffiliationCommand.Execute(null);
        editor.NewAffiliation!.Institution = "Langley Lab";

        Assert.IsFalse(await page.Frame.SaveAsync(), "Save went on past the typed affiliation.");

        Assert.IsTrue(page.Section.HasPendingInput(), "Save dropped the added row.");
        Assert.AreSame(editor, page.Section.Editor);
        CollectionAssert.AreEqual(
            new[] { AuthorsSection.FormField, AuthorsSection.PersonField },
            page.Frame.Problems.Select(problem => problem.Field).ToArray());
        Assert.AreEqual(NewAffiliationForm.Unfinished, editor.NewAffiliation!.UnfinishedProblem);

        editor.NewAffiliation.CancelCommand.Execute(null);
        Assert.IsTrue(page.Section.HasPendingInput(), "The added row went with the form.");
        editor.CancelCommand.Execute(null);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    private static Manuscript Paper(params ManuscriptAuthor[] authors)
    {
        Manuscript paper = Papers.Paper("A Study of Authors");
        paper.Authors = [.. authors];
        return paper;
    }

    private static ManuscriptAuthor Author(Guid id, bool corresponding = false, params Guid[] affiliations) =>
        new() { AuthorId = id, IsCorrespondingAuthor = corresponding, AffiliationIds = [.. affiliations] };

    private static AuthorLibraryData Library()
    {
        var library = new AuthorLibraryData();
        library.Authors.Add(new AuthorRecord { Id = Grace, GivenName = "Grace", FamilyName = "Hopper" });
        library.Authors.Add(new AuthorRecord { Id = Ada, GivenName = "Ada", FamilyName = "Lovelace", IsMe = true });
        library.Authors.Add(new AuthorRecord { Id = Katherine, GivenName = "Katherine", FamilyName = "Johnson" });
        library.Affiliations.Add(new AffiliationRecord { Id = YardId, Institution = Yard });
        library.Affiliations.Add(new AffiliationRecord { Id = LabId, Institution = Lab });
        return library;
    }

    // The shell's manuscript page at the paper's Authors section.
    private sealed class Page
    {
        private Page(AuthorsTestSession session, ManuscriptEditorViewModel frame)
        {
            Session = session;
            Frame = frame;
            Section = frame.Sections.OfType<AuthorsSection>().Single();
            Section.FocusRequested += (_, request) => Focus.Add(request);
        }

        public AuthorsTestSession Session { get; }

        public FakeManuscriptStore Store => Session.Store;

        public ManuscriptEditorViewModel Frame { get; }

        public AuthorsSection Section { get; }

        public List<AuthorFocusRequest> Focus { get; } = [];

        // The session's own record, which only a save changes.
        public Manuscript Saved => Store.Manuscripts.Single();

        public static async Task<Page> Open(Manuscript paper, AuthorLibraryData? library = null, bool canSave = true)
        {
            var session = new AuthorsTestSession([paper], library ?? Library());
            session.Store.CanSave = canSave;
            var navigator = new Navigator(PageCatalog.Standard, session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
            Assert.IsTrue(await navigator.GoAsync(new PageRequest(PageKey.Manuscript, paper.Id, AuthorsSection.SectionKey)), "The navigator did not show the manuscript page.");
            var frame = navigator.CurrentPage as ManuscriptEditorViewModel
                ?? throw new AssertFailedException($"The page shown is {navigator.CurrentPage?.GetType().Name}.");
            Assert.AreEqual(AuthorsSection.SectionKey, frame.SelectedSection?.Key, "The page did not open at Authors.");
            return new Page(session, frame);
        }
    }
}
