using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Library;

// The Library page's Authors & Affiliations view without a window (#430,
// build 15, LIBAUTHORS), over a library held in memory: each test names the
// Windows Forms code it pins, in ManuscriptPipeline\Forms\AuthorLibraryForm.vb
// unless it says otherwise. The lists, the panels' fields and checks, what
// Save writes and when, "This is me", Delete's in-use rules and question, a
// save that fails or is refused, the leave guard, and what a library that
// cannot be written now does to each command.
[TestClass]
public sealed class AuthorsAffiliationsViewModelTests : StorageCheckedTests
{
    private const string Lab = "Psychology — Example University — Exampleton";
    private const string Institute = "Fictional Institute — Exampleland";

    // The lists as today's (RefreshLists, :403-516): by display name, the
    // person marked as me with "  •  Me" (AuthorRecord.ToString); each row
    // with its counts; nothing selected, no panel open, the Authors tab.
    [TestMethod]
    public void TheListsAreInTodaysOrderWithTheirCounts()
    {
        var harness = new AuthorsHarness(AuthorBooks.Library(out _).Writable());
        AuthorsAffiliationsViewModel view = harness.View;

        CollectionAssert.AreEqual(new[] { "Avery Example  •  Me", "Casey Unused", "Jordan Sample" }, harness.People);
        CollectionAssert.AreEqual(new[] { "Annex College", Institute, Lab }, harness.Places);
        ReusableAuthorRow avery = view.Authors[0];
        Assert.AreEqual("ORCID iD 0000-0002-1825-0097 · " + Institute + "; " + Lab + " · Used by 2 manuscripts", avery.Details);
        Assert.AreEqual("Avery Example  •  Me, " + avery.Details, avery.AutomationName);
        Assert.IsTrue(avery.IsMe);
        Assert.AreEqual("Used by 0 manuscripts", view.Authors[1].Details);
        Assert.AreEqual(Lab + " · Used by 1 manuscript", view.Authors[2].Details);
        CollectionAssert.AreEqual(
            new[] { "Used by 0 manuscript authors", "Used by 1 manuscript author", "Used by 3 manuscript authors" },
            view.Affiliations.Select(row => row.Details).ToArray());
        Assert.AreEqual(AuthorsAffiliationsViewModel.AuthorsTab, view.SelectedTabIndex);
        Assert.IsNull(view.SelectedAuthor);
        Assert.IsFalse(view.IsAuthorOpen);
        Assert.AreEqual(string.Empty, view.WhyNotLine);
        Assert.AreEqual(string.Empty, view.AuthorListLine);
    }

    // Today's words, word for word: the intro (AuthorLibraryForm.vb:149-158),
    // the tabs, the empty hints (:64-65), the panels' headings
    // (AuthorEditForm.vb:41-46, AffiliationEditForm.vb:48-52) and labels.
    [TestMethod]
    public void TheViewKeepsTodaysWords()
    {
        var harness = new AuthorsHarness(new MemorySession([], Papers.Today, authorLibrary: new AuthorLibraryData()).Writable());
        AuthorsAffiliationsViewModel view = harness.View;

        Assert.AreEqual("Create reusable people and affiliations here. Manuscripts reference these records without changing the original legacy co-author text. ORCID can optionally read public profile metadata after you select an author.", AuthorsAffiliationsViewModel.Intro);
        Assert.AreEqual("No reusable authors yet. Add Author creates a person you can add to any manuscript; ORCID... can then read their public profile.", view.AuthorListLine);
        Assert.AreEqual("No affiliations yet. Add Affiliation records an institution once, for every author who shares it.", view.AffiliationListLine);
        view.AddAuthorCommand.Execute(null);
        Assert.AreEqual("Add Author", view.AuthorHeading);
        view.CancelAuthorCommand.Execute(null);
        view.AddAffiliationCommand.Execute(null);
        Assert.AreEqual("Add Affiliation", view.AffiliationHeading);
        CollectionAssert.AreEqual(
            new[] { "Given name", "Middle name", "Family name", "Suffix", "Display override", "ORCID iD", "Identity", "This is me", "Notes" },
            new[] { ReusableAuthorEditor.GivenLabel, ReusableAuthorEditor.MiddleLabel, ReusableAuthorEditor.FamilyLabel, ReusableAuthorEditor.SuffixLabel, ReusableAuthorEditor.DisplayLabel, ReusableAuthorEditor.OrcidLabel, ReusableAuthorEditor.IdentityLabel, ReusableAuthorEditor.IsMeText, ReusableAuthorEditor.NotesLabel });
        CollectionAssert.AreEqual(
            new[] { "Institution", "Department", "City", "State / region", "Country", "Notes" },
            new[] { ReusableAffiliationEditor.InstitutionLabel, ReusableAffiliationEditor.DepartmentLabel, ReusableAffiliationEditor.CityLabel, ReusableAffiliationEditor.RegionLabel, ReusableAffiliationEditor.CountryLabel, ReusableAffiliationEditor.NotesLabel });
    }

    // Add Author (AddAuthor, :519-559; SaveAuthor, AuthorEditForm.vb:248-334):
    // the texts trimmed, the ORCID iD normalized, the library saved, the new
    // person selected and the panel closed.
    [TestMethod]
    public void AddAuthorSavesThePersonAndSelectsIt()
    {
        MemorySession session = AuthorBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new AuthorsHarness(session);
        AuthorsAffiliationsViewModel view = harness.View;

        view.AddAuthorCommand.Execute(null);
        Assert.IsTrue(view.IsAuthorOpen);
        Assert.IsTrue(view.IsAddingAuthor);
        view.AuthorEditor.GivenName = "  Morgan ";
        view.AuthorEditor.MiddleName = "Q";
        view.AuthorEditor.FamilyName = "Writer ";
        view.AuthorEditor.Suffix = " Jr.";
        view.AuthorEditor.Orcid = "https://orcid.org/0000-0002-1825-0097";
        view.AuthorEditor.Notes = " A note. ";
        harness.SaveAuthor();

        AuthorRecord added = library.Authors.Single(author => author.FamilyName == "Writer");
        Assert.AreEqual("Morgan", added.GivenName);
        Assert.AreEqual("Jr.", added.Suffix);
        Assert.AreEqual("0000-0002-1825-0097", added.Orcid);
        Assert.AreEqual("A note.", added.Notes);
        Assert.IsFalse(added.IsMe);
        Assert.AreEqual(1, session.AuthorLibrarySavesAsked);
        Assert.AreEqual("Morgan Q Writer Jr.", view.SelectedAuthor?.Name, "The person just added stays selected.");
        Assert.IsFalse(view.IsAuthorOpen);
        Assert.IsFalse(view.AuthorEditor.IsEdited);
        StringAssert.StartsWith(harness.Notices.Notices.Single(), "Saved locally - ");
    }

    // Edit (EditSelectedAuthor, :562-621): the record replaced in its place,
    // its id and its ORCID check date kept.
    [TestMethod]
    public void EditKeepsThePersonsIdAndOrcidCheckDate()
    {
        MemorySession session = AuthorBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        AuthorRecord jordan = library.Authors[0];
        var checkedUtc = new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc);
        jordan.OrcidLastCheckedUtc = checkedUtc;
        var harness = new AuthorsHarness(session);

        harness.SelectPerson("Jordan Sample");
        harness.View.EditAuthorCommand.Execute(null);
        Assert.AreEqual("Jordan", harness.View.AuthorEditor.GivenName);
        Assert.AreEqual(AuthorsAffiliationsViewModel.EditAuthorHeading, harness.View.AuthorHeading);
        CollectionAssert.AreEqual(new[] { Lab }, harness.View.AuthorEditor.Affiliations.ToArray(), "The panel shows the person's affiliations.");
        harness.View.AuthorEditor.DisplayNameOverride = "J. Sample";
        harness.SaveAuthor();

        AuthorRecord written = library.Authors[0];
        Assert.AreEqual(jordan.Id, written.Id);
        Assert.AreEqual("J. Sample", written.DisplayName);
        Assert.AreEqual(checkedUtc, written.OrcidLastCheckedUtc);
        Assert.AreEqual("J. Sample", harness.View.SelectedAuthor?.Name);
        Assert.HasCount(3, library.Authors);
    }

    // Save's name check (AuthorEditForm.vb:250-268): a given name, a family
    // name or a display override; a middle name or a suffix alone is not a
    // name. The problem shows under Given name and nothing is saved.
    [TestMethod]
    [DataRow("", "", "", "", false, DisplayName = "Nothing typed")]
    [DataRow("", "Q", "", "", false, DisplayName = "A middle name alone")]
    [DataRow("Morgan", "", "", "", true, DisplayName = "A given name")]
    [DataRow("", "", "Writer", "", true, DisplayName = "A family name")]
    [DataRow("", "", "", "M. Writer", true, DisplayName = "A display override")]
    public void SaveNeedsANameOrADisplayOverride(string given, string middle, string family, string display, bool saves)
    {
        MemorySession session = AuthorBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new AuthorsHarness(session);
        var shown = new List<string>();
        harness.View.ProblemShown += (_, field) => shown.Add(field);

        harness.View.AddAuthorCommand.Execute(null);
        harness.View.AuthorEditor.GivenName = given;
        harness.View.AuthorEditor.MiddleName = middle;
        harness.View.AuthorEditor.FamilyName = family;
        harness.View.AuthorEditor.DisplayNameOverride = display;
        harness.SaveAuthor();

        Assert.AreEqual(saves ? 4 : 3, library.Authors.Count);
        Assert.AreEqual(saves ? 1 : 0, session.AuthorLibrarySavesAsked);
        if (!saves)
        {
            Assert.AreEqual("Enter a name or a display-name override.", harness.View.AuthorEditor.NameProblem);
            CollectionAssert.AreEqual(new[] { AuthorsRules.NameField }, shown);
            Assert.IsTrue(harness.View.IsAuthorOpen, "The panel stays open on its problem.");
        }
    }

    // Save's ORCID check (AuthorEditForm.vb:270-299): normalized, then
    // checked with its checksum; an empty iD is no problem. Normalize
    // (OrcidIdentifierService) takes off "ORCID iD:" and an http(s) address,
    // not an address without its scheme, which today's check refuses too.
    [TestMethod]
    [DataRow("0000-0002-1825-0098", false, "", DisplayName = "A wrong checksum")]
    [DataRow("not an id", false, "", DisplayName = "Not an iD")]
    [DataRow("orcid.org/0000-0002-1825-0097", false, "", DisplayName = "An address without its scheme")]
    [DataRow("ORCID iD: 0000-0002-1825-0097", true, "0000-0002-1825-0097", DisplayName = "A prefixed iD")]
    [DataRow("https://orcid.org/0000-0002-1825-0097/", true, "0000-0002-1825-0097", DisplayName = "An address")]
    [DataRow("0000-0002-1694-233x", true, "0000-0002-1694-233X", DisplayName = "An X checksum")]
    [DataRow("   ", true, "", DisplayName = "No iD")]
    public void SaveChecksTheOrcidId(string typed, bool saves, string written)
    {
        MemorySession session = AuthorBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new AuthorsHarness(session);

        harness.View.AddAuthorCommand.Execute(null);
        harness.View.AuthorEditor.GivenName = "Morgan";
        harness.View.AuthorEditor.Orcid = typed;
        harness.SaveAuthor();

        if (saves)
        {
            Assert.AreEqual(written, library.Authors.Single(author => author.GivenName == "Morgan").Orcid);
            Assert.IsFalse(harness.View.AuthorEditor.HasOrcidProblem);
        }
        else
        {
            Assert.AreEqual("Enter a valid ORCID iD, including its checksum. Example: 0000-0002-1825-0097.", harness.View.AuthorEditor.OrcidProblem);
            Assert.HasCount(3, library.Authors);
            Assert.AreEqual(0, session.AuthorLibrarySavesAsked);
        }
    }

    // Only one person can be me (AddAuthor and EditSelectedAuthor, :536-546,
    // 589-599): saving a person with This is me takes it from everyone else.
    [TestMethod]
    public void OnlyOnePersonIsMe()
    {
        MemorySession session = AuthorBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new AuthorsHarness(session);

        harness.SelectPerson("Casey Unused");
        harness.View.EditAuthorCommand.Execute(null);
        harness.View.AuthorEditor.IsMe = true;
        harness.SaveAuthor();

        Assert.AreEqual("Casey", library.Authors.Single(author => author.IsMe).GivenName);
        CollectionAssert.AreEqual(new[] { "Avery Example", "Casey Unused  •  Me", "Jordan Sample" }, harness.People);

        harness.View.AddAuthorCommand.Execute(null);
        harness.View.AuthorEditor.GivenName = "Morgan";
        harness.View.AuthorEditor.IsMe = true;
        harness.SaveAuthor();
        Assert.AreEqual("Morgan", library.Authors.Single(author => author.IsMe).GivenName);
    }

    // A save that fails (SaveLibrary, :1248-1271): the line says so; the
    // library is as it was (the person's This is me back with them), and the
    // panel keeps its edits so Save can be chosen again.
    [TestMethod]
    public void AFailedSaveSaysSoAndKeepsTheEdit()
    {
        MemorySession session = AuthorBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Failed("The disk is full.");
        var harness = new AuthorsHarness(session);
        AuthorRecord avery = library.Authors[2];

        harness.SelectPerson("Casey Unused");
        harness.View.EditAuthorCommand.Execute(null);
        harness.View.AuthorEditor.FamilyName = "Renamed";
        harness.View.AuthorEditor.IsMe = true;
        harness.SaveAuthor();

        Assert.AreEqual("PaperRoute could not save your data: The disk is full.", harness.Notices.Notices.Single());
        Assert.AreEqual("Unused", library.Authors[1].FamilyName, "The change is taken back.");
        Assert.IsTrue(avery.IsMe, "This is me is back with the person who had it.");
        Assert.IsFalse(library.Authors[1].IsMe);
        Assert.IsTrue(harness.View.IsAuthorOpen);
        Assert.IsTrue(harness.View.AuthorEditor.IsEdited);
        Assert.AreEqual("Renamed", harness.View.AuthorEditor.FamilyName);
        Assert.IsTrue(harness.View.AuthorEditor.IsMe);

        session.SaveAnswer = SaveOutcome.Saved(null);
        harness.SaveAuthor();
        Assert.AreEqual("Renamed", library.Authors[1].FamilyName, "Save again writes the kept edit.");
        Assert.IsFalse(avery.IsMe);
    }

    // A person a manuscript names is not deleted (DeleteSelectedAuthor,
    // :884-907): the line says so in today's words, and nothing is asked.
    [TestMethod]
    [DataRow("Avery Example", "'Avery Example' is used by 2 manuscripts. Remove the author from those manuscripts before deleting the reusable author record.", DisplayName = "In two manuscripts")]
    [DataRow("Jordan Sample", "'Jordan Sample' is used by 1 manuscript. Remove the author from that manuscript before deleting the reusable author record.", DisplayName = "In one manuscript")]
    public void APersonInUseIsNotDeleted(string name, string line)
    {
        MemorySession session = AuthorBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new AuthorsHarness(session);
        harness.Notices.Answer = 0;

        harness.SelectPerson(name);
        harness.DeleteAuthor();

        Assert.AreEqual(line, harness.Notices.Notices.Single());
        Assert.IsEmpty(harness.Notices.Asked);
        Assert.HasCount(3, library.Authors);
        Assert.AreEqual(0, session.AuthorLibrarySavesAsked);
    }

    // Delete of a person nothing uses (:909-934): Yes or No, No the default
    // and the cancel; No changes nothing, Yes deletes and saves.
    [TestMethod]
    public void DeleteAsksYesOrNoWithNoTheDefault()
    {
        MemorySession session = AuthorBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new AuthorsHarness(session);

        harness.SelectPerson("Casey Unused");
        harness.DeleteAuthor();
        WindowQuestion question = harness.Notices.Asked.Single();
        Assert.AreEqual("Delete Author", question.Caption);
        Assert.AreEqual("Delete the reusable author 'Casey Unused'?", question.Text);
        CollectionAssert.AreEqual(new[] { "_Yes", "_No" }, question.Choices.ToArray());
        Assert.AreEqual(1, question.DefaultChoice);
        Assert.AreEqual(1, question.CancelChoice);
        Assert.HasCount(3, library.Authors, "No, the default, deletes nothing.");

        harness.Notices.Answer = 0;
        harness.DeleteAuthor();
        CollectionAssert.AreEqual(new[] { "Avery Example  •  Me", "Jordan Sample" }, harness.People);
        Assert.IsFalse(library.Authors.Any(author => author.GivenName == "Casey"));
        Assert.AreEqual(1, session.AuthorLibrarySavesAsked);
        Assert.IsNull(harness.View.SelectedAuthor);
    }

    // A delete whose save fails puts the person back where they were.
    [TestMethod]
    public void AFailedDeletePutsThePersonBack()
    {
        MemorySession session = AuthorBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Failed("Locked.");
        var harness = new AuthorsHarness(session);
        harness.Notices.Answer = 0;
        AuthorRecord casey = library.Authors[1];

        harness.SelectPerson("Casey Unused");
        harness.DeleteAuthor();

        Assert.AreSame(casey, library.Authors[1]);
        Assert.AreEqual("Casey Unused", harness.View.SelectedAuthor?.Name);
        Assert.AreEqual("PaperRoute could not save your data: Locked.", harness.Notices.Notices.Single());
    }

    // Add and Edit Affiliation (:937-1015; AffiliationEditForm.vb:219-259):
    // the institution is needed, in today's words; the texts are trimmed and
    // the record replaced in its place, its id kept.
    [TestMethod]
    public void AffiliationsAreAddedAndEdited()
    {
        MemorySession session = AuthorBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new AuthorsHarness(session);
        AuthorsAffiliationsViewModel view = harness.View;
        view.SelectedTabIndex = AuthorsAffiliationsViewModel.AffiliationsTab;
        var shown = new List<string>();
        view.ProblemShown += (_, field) => shown.Add(field);

        view.AddAffiliationCommand.Execute(null);
        view.AffiliationEditor.Department = "Biology";
        harness.SaveAffiliation();
        Assert.AreEqual("Please enter the institution or organization.", view.AffiliationEditor.InstitutionProblem);
        CollectionAssert.AreEqual(new[] { AuthorsRules.InstitutionField }, shown);
        Assert.HasCount(3, library.Affiliations);

        view.AffiliationEditor.Institution = " New College ";
        view.AffiliationEditor.City = "Town ";
        view.AffiliationEditor.Region = " State";
        view.AffiliationEditor.Country = "Land";
        harness.SaveAffiliation();
        AffiliationRecord added = library.Affiliations.Single(affiliation => affiliation.Institution == "New College");
        Assert.AreEqual("Biology — New College — Town, State, Land", added.DisplayName);
        Assert.AreEqual(added.Id, view.SelectedAffiliation?.Id, "The affiliation just added stays selected.");
        Assert.IsFalse(view.IsAffiliationOpen);

        AffiliationRecord lab = library.Affiliations[0];
        harness.SelectPlace("Example University");
        view.EditAffiliationCommand.Execute(null);
        Assert.AreEqual(AuthorsAffiliationsViewModel.EditAffiliationHeading, view.AffiliationHeading);
        Assert.AreEqual("Example University", view.AffiliationEditor.Institution);
        view.AffiliationEditor.Institution = "Renamed University";
        harness.SaveAffiliation();
        Assert.AreEqual(lab.Id, library.Affiliations[0].Id);
        Assert.AreEqual("Renamed University", library.Affiliations[0].Institution);
        Assert.AreEqual(2, session.AuthorLibrarySavesAsked);
        StringAssert.Contains(harness.View.Authors[0].Details, "Psychology — Renamed University — Exampleton", "The people's rows show the new name.");
    }

    // An affiliation a manuscript author is assigned is not deleted
    // (DeleteSelectedAffiliation, :1033-1056); one nothing uses is, after
    // Yes (:1058-1083).
    [TestMethod]
    public void AnAffiliationInUseIsNotDeleted()
    {
        MemorySession session = AuthorBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new AuthorsHarness(session);
        harness.View.SelectedTabIndex = AuthorsAffiliationsViewModel.AffiliationsTab;
        harness.Notices.Answer = 0;

        harness.SelectPlace("Example University");
        harness.DeleteAffiliation();
        harness.SelectPlace("Fictional Institute");
        harness.DeleteAffiliation();
        CollectionAssert.AreEqual(
            new[]
            {
                "'" + Lab + "' is used by 3 manuscript authors. Remove those affiliation assignments before deleting it.",
                "'" + Institute + "' is used by 1 manuscript author. Remove that affiliation assignment before deleting it.",
            },
            harness.Notices.Notices);
        Assert.IsEmpty(harness.Notices.Asked);

        harness.SelectPlace("Annex College");
        harness.DeleteAffiliation();
        WindowQuestion question = harness.Notices.Asked.Single();
        Assert.AreEqual("Delete Affiliation", question.Caption);
        Assert.AreEqual("Delete the reusable affiliation 'Annex College'?", question.Text);
        Assert.AreEqual(1, question.DefaultChoice);
        Assert.HasCount(2, library.Affiliations);
        Assert.AreEqual(1, session.AuthorLibrarySavesAsked);
    }

    // Cancel and Esc close the panel and drop its edits, as today's Cancel
    // closed the window; nothing is saved.
    [TestMethod]
    public void CancelDropsTheEdits()
    {
        MemorySession session = AuthorBooks.Library(out AuthorLibraryData library).Writable();
        var harness = new AuthorsHarness(session);

        harness.SelectPerson("Jordan Sample");
        harness.View.EditAuthorCommand.Execute(null);
        harness.View.AuthorEditor.GivenName = "Changed";
        Assert.IsTrue(harness.View.HoldsEdits);
        Assert.IsFalse(harness.View.IsAuthorListEnabled, "The list waits while the panel holds edits.");
        Assert.IsFalse(harness.View.IsAffiliationsTabEnabled);
        Assert.IsFalse(harness.Library.AreViewsEnabled, "The Library's views wait too.");
        Assert.IsFalse(harness.View.DeleteAuthorCommand.CanExecute(null));

        harness.View.CancelAuthorCommand.Execute(null);
        Assert.IsFalse(harness.View.IsAuthorOpen);
        Assert.IsFalse(harness.View.HoldsEdits);
        Assert.IsTrue(harness.Library.AreViewsEnabled);
        Assert.AreEqual("Jordan", library.Authors[0].GivenName);
        Assert.AreEqual(0, session.AuthorLibrarySavesAsked);
        Assert.AreEqual("Jordan Sample", harness.View.SelectedAuthor?.Name);
    }

    // The leave guard: unsaved edits keep the page and offer Save or
    // Discard; Discard drops them and the page may be left; Ctrl+S saves.
    [TestMethod]
    public void LeavingWithUnsavedEditsOffersSaveOrDiscard()
    {
        MemorySession session = AuthorBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new AuthorsHarness(session);
        var saving = (ISavingPage)harness.Library;
        Assert.IsTrue(((IPage)harness.Library).CanLeaveAsync().Result, "Nothing held: the page may be left.");
        Assert.IsFalse(saving.CanSave);

        harness.View.AddAuthorCommand.Execute(null);
        harness.View.AuthorEditor.GivenName = "Morgan";
        Assert.IsTrue(saving.CanSave);
        Assert.IsFalse(((IPage)harness.Library).CanLeaveAsync().Result);
        Assert.AreEqual(AuthorsAffiliationsViewModel.UnsavedNotice, harness.Notices.Shown.Single().Text);
        Assert.IsFalse(harness.Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult(), "The navigator keeps the page.");

        harness.View.DiscardCommand.Execute(null);
        Assert.Contains(AuthorsAffiliationsViewModel.UnsavedNoticeKey, harness.Notices.Withdrawn);
        Assert.IsTrue(((IPage)harness.Library).CanLeaveAsync().Result);

        harness.View.AddAuthorCommand.Execute(null);
        harness.View.AuthorEditor.GivenName = "Morgan";
        saving.SaveAsync().GetAwaiter().GetResult();
        Assert.IsTrue(library.Authors.Any(author => author.GivenName == "Morgan"), "Ctrl+S saved the person.");
        Assert.IsTrue(harness.Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult());
    }

    // A library that cannot be saved (a snapshot): every command that writes
    // is off and says why with the read-only rule's line; Edit shows the
    // person's fields, which cannot be typed in.
    [TestMethod]
    public void AReadOnlyLibraryTurnsTheCommandsOffAndSaysWhy()
    {
        MemorySession session = AuthorBooks.Library(out _).Writable(false);
        var harness = new AuthorsHarness(session);
        AuthorsAffiliationsViewModel view = harness.View;

        Assert.AreEqual(LibraryWrites.ReadOnlyLine, view.WhyNotLine);
        Assert.IsFalse(view.AddAuthorCommand.CanExecute(null));
        Assert.IsFalse(view.AddAffiliationCommand.CanExecute(null));
        harness.SelectPerson("Casey Unused");
        Assert.IsFalse(view.DeleteAuthorCommand.CanExecute(null));
        Assert.IsTrue(view.EditAuthorCommand.CanExecute(null), "Edit shows the fields.");
        view.EditAuthorCommand.Execute(null);
        Assert.IsTrue(view.AuthorEditor.IsReadOnly);
        Assert.IsFalse(view.SaveAuthorCommand.CanExecute(null));
        harness.SaveAuthor();
        Assert.AreEqual(0, session.AuthorLibrarySavesAsked);
    }

    // While library work runs every command is off and says so with the
    // busy line; the lists wait and fill once it has ended.
    [TestMethod]
    public void WhileTheLibrarySavesTheCommandsWait()
    {
        MemorySession session = AuthorBooks.Library(out AuthorLibraryData library).Writable();
        var harness = new AuthorsHarness(session);
        AuthorsAffiliationsViewModel view = harness.View;
        harness.SelectPerson("Casey Unused");
        int fills = view.FillCount;

        session.SetWorking(true);
        Assert.AreEqual(LibrarySaveReport.SavingText, view.WhyNotLine);
        Assert.IsFalse(view.AddAuthorCommand.CanExecute(null));
        Assert.IsFalse(view.EditAuthorCommand.CanExecute(null));
        Assert.IsFalse(view.DeleteAuthorCommand.CanExecute(null));
        library.Authors.Add(new AuthorRecord { GivenName = "Added", FamilyName = "Elsewhere" });
        session.RaiseChanged();
        Assert.AreEqual(fills, view.FillCount, "Nothing is read while the work runs.");

        session.SetWorking(false);
        Assert.AreEqual(string.Empty, view.WhyNotLine);
        Assert.IsGreaterThan(fills, view.FillCount);
        Assert.Contains("Added Elsewhere", harness.People);
        Assert.AreEqual("Casey Unused", view.SelectedAuthor?.Name, "The selection is kept.");
        Assert.IsTrue(view.AddAuthorCommand.CanExecute(null));
    }

    // A save the session refuses (work began meanwhile) takes the change
    // back and keeps the panel's edits, with no line.
    [TestMethod]
    public void ARefusedSaveTakesTheChangeBack()
    {
        MemorySession session = AuthorBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Refused;
        var harness = new AuthorsHarness(session);

        harness.View.AddAuthorCommand.Execute(null);
        harness.View.AuthorEditor.GivenName = "Morgan";
        harness.SaveAuthor();

        Assert.HasCount(3, library.Authors);
        Assert.IsEmpty(harness.Notices.Notices);
        Assert.IsTrue(harness.View.IsAuthorOpen);
        Assert.AreEqual("Morgan", harness.View.AuthorEditor.GivenName);
    }

    // An author library the load could not read is never written over.
    [TestMethod]
    public void AnUnreadableLibraryChangesNothing()
    {
        var harness = new AuthorsHarness(new MemorySession([], Papers.Today).Writable());

        Assert.AreEqual(AuthorsAffiliationsViewModel.UnreadableLine, harness.View.WhyNotLine);
        Assert.IsFalse(harness.View.AddAuthorCommand.CanExecute(null));
        Assert.IsFalse(harness.View.AddAffiliationCommand.CanExecute(null));
        Assert.IsEmpty(harness.View.Authors);
        Assert.AreEqual(string.Empty, harness.View.AuthorListLine);
    }

    // Each showing of the view begins as today's new window did: the
    // Authors tab, nothing selected, no panel open; the Manuscripts view and
    // back is a new showing.
    [TestMethod]
    public void EachShowingBeginsAfresh()
    {
        var harness = new AuthorsHarness(AuthorBooks.Library(out _).Writable());
        harness.View.SelectedTabIndex = AuthorsAffiliationsViewModel.AffiliationsTab;
        harness.SelectPlace("Annex College");
        harness.View.EditAffiliationCommand.Execute(null);

        harness.Library.SelectedViewIndex = LibraryViewModel.ManuscriptsView;
        harness.Library.SelectedViewIndex = LibraryViewModel.AuthorsView;

        Assert.AreEqual(AuthorsAffiliationsViewModel.AuthorsTab, harness.View.SelectedTabIndex);
        Assert.IsNull(harness.View.SelectedAffiliation);
        Assert.IsFalse(harness.View.IsAffiliationOpen);
    }

    // Library work that begins while a panel holds edits: Save and Ctrl+S
    // wait and the line says why, nothing is asked of the library, the edits
    // stay and the page is not left; once the work has ended Save writes them.
    [TestMethod]
    public void WorkThatBeginsWhileAPanelHoldsEditsKeepsThem()
    {
        MemorySession session = AuthorBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new AuthorsHarness(session);
        AuthorsAffiliationsViewModel view = harness.View;
        var saving = (ISavingPage)harness.Library;

        harness.SelectPerson("Casey Unused");
        view.EditAuthorCommand.Execute(null);
        view.AuthorEditor.FamilyName = "Renamed";
        Assert.IsTrue(saving.CanSave);

        session.SetWorking(true);
        Assert.AreEqual(LibrarySaveReport.SavingText, view.WhyNotLine);
        Assert.IsFalse(view.SaveAuthorCommand.CanExecute(null));
        Assert.IsFalse(saving.CanSave, "Ctrl+S waits too.");
        harness.SaveAuthor();
        saving.SaveAsync().GetAwaiter().GetResult();
        Assert.AreEqual(0, session.AuthorLibrarySavesAsked, "Nothing is asked of a library that is working.");
        Assert.AreEqual("Unused", library.Authors[1].FamilyName);
        Assert.IsTrue(view.IsAuthorOpen);
        Assert.AreEqual("Renamed", view.AuthorEditor.FamilyName, "The edit is kept.");
        Assert.IsFalse(((IPage)harness.Library).CanLeaveAsync().Result, "The page is not left with the edit unsaved.");

        session.SetWorking(false);
        Assert.AreEqual(string.Empty, view.WhyNotLine);
        Assert.IsTrue(view.SaveAuthorCommand.CanExecute(null));
        harness.SaveAuthor();
        Assert.AreEqual("Renamed", library.Authors[1].FamilyName);
        Assert.IsFalse(view.HoldsEdits);
        Assert.AreEqual("Casey Renamed", view.SelectedAuthor?.Name);
    }

    // An affiliation's save that fails (SaveLibrary, :1248-1271): the line
    // says so, the library is as it was and the panel keeps its edits; a
    // delete that is not saved puts the affiliation back where it was; and
    // Save writes the edit once the library can be saved.
    [TestMethod]
    public void AFailedAffiliationSaveKeepsTheEditAndAFailedDeletePutsItBack()
    {
        MemorySession session = AuthorBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Failed("The disk is full.");
        var harness = new AuthorsHarness(session);
        AuthorsAffiliationsViewModel view = harness.View;
        view.SelectedTabIndex = AuthorsAffiliationsViewModel.AffiliationsTab;
        harness.Notices.Answer = 0;
        AffiliationRecord annex = library.Affiliations[2];

        harness.SelectPlace("Annex College");
        view.EditAffiliationCommand.Execute(null);
        view.AffiliationEditor.City = "Annexville";
        harness.SaveAffiliation();
        Assert.AreEqual("PaperRoute could not save your data: The disk is full.", harness.Notices.Notices.Single());
        Assert.AreSame(annex, library.Affiliations[2], "The change is taken back.");
        Assert.AreEqual(string.Empty, annex.City);
        Assert.IsTrue(view.IsAffiliationOpen);
        Assert.IsTrue(view.AffiliationEditor.IsEdited);
        Assert.AreEqual("Annexville", view.AffiliationEditor.City);
        Assert.IsFalse(view.IsAuthorsTabEnabled, "The other tab still waits.");
        Assert.IsFalse(((IPage)harness.Library).CanLeaveAsync().Result, "The page is not left with the edit unsaved.");

        view.CancelAffiliationCommand.Execute(null);
        harness.DeleteAffiliation();
        Assert.HasCount(1, harness.Notices.Asked);
        Assert.HasCount(3, library.Affiliations);
        Assert.AreSame(annex, library.Affiliations[2], "The affiliation is back where it was.");
        Assert.AreEqual("Annex College", view.SelectedAffiliation?.Text);
        Assert.HasCount(2, harness.Notices.Notices);

        session.SaveAnswer = SaveOutcome.Saved(null);
        view.EditAffiliationCommand.Execute(null);
        view.AffiliationEditor.City = "Annexville";
        harness.SaveAffiliation();
        Assert.AreEqual("Annexville", library.Affiliations[2].City);
        Assert.AreEqual(annex.Id, library.Affiliations[2].Id);
        Assert.IsFalse(view.IsAffiliationOpen);
    }

    // The Affiliations tab on a library that cannot be saved: Add and Delete
    // are off and ask nothing, Edit shows the fields, which cannot be typed
    // in, and Save and Ctrl+S are off.
    [TestMethod]
    public void AReadOnlyLibraryShowsAnAffiliationAndChangesNothing()
    {
        MemorySession session = AuthorBooks.Library(out AuthorLibraryData library).Writable(false);
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new AuthorsHarness(session);
        AuthorsAffiliationsViewModel view = harness.View;
        view.SelectedTabIndex = AuthorsAffiliationsViewModel.AffiliationsTab;
        harness.Notices.Answer = 0;

        harness.SelectPlace("Annex College");
        Assert.IsFalse(view.AddAffiliationCommand.CanExecute(null));
        Assert.IsFalse(view.DeleteAffiliationCommand.CanExecute(null));
        view.AddAffiliationCommand.Execute(null);
        Assert.IsFalse(view.IsAffiliationOpen, "Add opens nothing.");
        harness.DeleteAffiliation();
        Assert.IsEmpty(harness.Notices.Asked, "Delete asks nothing.");

        view.EditAffiliationCommand.Execute(null);
        Assert.IsTrue(view.IsAffiliationOpen);
        Assert.AreEqual("Annex College", view.AffiliationEditor.Institution);
        Assert.IsTrue(view.AffiliationEditor.IsReadOnly);
        Assert.IsFalse(view.SaveAffiliationCommand.CanExecute(null));
        Assert.IsFalse(((ISavingPage)harness.Library).CanSave);
        harness.SaveAffiliation();
        Assert.HasCount(3, library.Affiliations);
        Assert.AreEqual(0, session.AuthorLibrarySavesAsked);
    }

    // A box a view emptied to no text at all (a text box may give null for
    // its text) is an empty box: no edit of an empty field, and Save checks
    // it and writes it as the empty text, for a person and for an affiliation.
    [TestMethod]
    public void ABoxEmptiedToNoTextIsAnEmptyBox()
    {
        MemorySession session = AuthorBooks.Library(out AuthorLibraryData library).Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new AuthorsHarness(session);
        AuthorsAffiliationsViewModel view = harness.View;

        view.AddAuthorCommand.Execute(null);
        view.AuthorEditor.MiddleName = null!;
        Assert.IsFalse(view.AuthorEditor.IsEdited, "An empty box emptied again is no edit.");
        view.AuthorEditor.GivenName = "Morgan";
        view.AuthorEditor.Notes = null!;
        view.AuthorEditor.Orcid = null!;
        harness.SaveAuthor();
        AuthorRecord added = library.Authors.Single(author => author.GivenName == "Morgan");
        Assert.AreEqual(string.Empty, added.MiddleName);
        Assert.AreEqual(string.Empty, added.Notes);
        Assert.AreEqual(string.Empty, added.Orcid);

        view.SelectedTabIndex = AuthorsAffiliationsViewModel.AffiliationsTab;
        view.AddAffiliationCommand.Execute(null);
        view.AffiliationEditor.Department = null!;
        Assert.IsFalse(view.AffiliationEditor.IsEdited);
        view.AffiliationEditor.Institution = null!;
        harness.SaveAffiliation();
        Assert.AreEqual("Please enter the institution or organization.", view.AffiliationEditor.InstitutionProblem);
        view.AffiliationEditor.Institution = "New College";
        view.AffiliationEditor.City = null!;
        harness.SaveAffiliation();
        Assert.AreEqual("New College", library.Affiliations.Single(affiliation => affiliation.Institution == "New College").DisplayName);
    }

    // The rules alone: the counts of the in-use rules (CountAuthorUsage and
    // CountAffiliationUsage, :1202-1245) and a person's affiliations.
    [TestMethod]
    public void TheCountsAreTheInUseRules()
    {
        MemorySession session = AuthorBooks.Library(out AuthorLibraryData library);
        AuthorRecord avery = library.Authors[2];
        AffiliationRecord lab = library.Affiliations[0];

        Assert.AreEqual(2, AuthorsRules.AuthorUsage(session.Manuscripts, avery.Id));
        Assert.AreEqual(0, AuthorsRules.AuthorUsage(session.Manuscripts, library.Authors[1].Id));
        Assert.AreEqual(3, AuthorsRules.AffiliationUsage(session.Manuscripts, lab.Id));
        CollectionAssert.AreEqual(new[] { Institute, Lab }, AuthorsRules.AffiliationsOf(session.Manuscripts, library.Affiliations, avery.Id).ToArray());
        Assert.AreEqual("Used by 1 manuscript", AuthorsRules.ManuscriptsLine(1));
        Assert.AreEqual("Used by 2 manuscript authors", AuthorsRules.ManuscriptAuthorsLine(2));
    }
}
