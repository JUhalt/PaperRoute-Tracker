using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage.Authors;
using PaperRoute.Desktop.Tests.Release;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Versions;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Versions;

// Build 11 (#426) with no window: the Versions section of the manuscript
// page as the shell makes it (the catalog's row over the shell's services,
// shown through the navigator), over a library in memory that saves through
// the store in memory (AuthorsTestSession). The list and details as today's
// tab reads them, every field of today's Add / Edit Manuscript Version
// window in the edit mode, its checks in today's order, Browse... through a
// stubbed picker, Clear, the links' rules, Cancel, Set Current, Delete
// Version and its question, Open File, the page's Save and Discard, and the
// read-only and busy rules. The page's questions are answered by the test
// (VersionInteractions); the only files are the test's own, in a folder of
// its own.
[TestClass]
public sealed partial class VersionsSectionTests : StorageCheckedTests
{
    private static readonly Guid PaperId = Guid.Parse("b2b00000-0000-4000-8000-000000000001");
    private static readonly Guid Draft = Guid.Parse("b2b00000-0000-4000-8000-000000000011");
    private static readonly Guid Sent = Guid.Parse("b2b00000-0000-4000-8000-000000000012");
    private static readonly Guid Snapshot = Guid.Parse("b2b00000-0000-4000-8000-000000000013");
    private static readonly Guid Waiting = Guid.Parse("b2b00000-0000-4000-8000-000000000014");

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialVersions-" + Guid.NewGuid().ToString("N"));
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

    // The list as today's (FormatVersionListItem): oldest to newest, the
    // current one marked, where each file is; today's info line; and the
    // current version selected, its details as today's details box.
    [TestMethod]
    public async Task TheListAndDetailsReadAsTodaysTab()
    {
        using var culture = new EnglishDates();
        string linked = WriteFile("linked.docx");
        Manuscript paper = Paper(
            Version(Draft, "Working draft", new DateTime(2026, 3, 5)),
            Version(Sent, "Submitted", new DateTime(2026, 4, 1, 9, 30, 0), linked, managed: false, notes: "Sent with the cover letter."),
            Version(Snapshot, "Snapshot", new DateTime(2026, 5, 2), SnapshotPath(Snapshot, "snapshot.pdf"), managed: true),
            Version(Waiting, string.Empty, new DateTime(2026, 6, 3), WriteFile("waiting.docx"), managed: true));
        paper.CurrentVersionId = Sent;
        Page page = await Page.Open(paper);

        CollectionAssert.AreEqual(
            new[]
            {
                "Mar 5, 2026 — Working draft   • metadata only",
                "Apr 1, 2026 — Submitted   [CURRENT]   • linked file",
                "May 2, 2026 — Snapshot   • PaperRoute Library",
                "Jun 3, 2026 — (unlabeled version)   • pending Library copy",
            },
            page.Section.Rows.Select(row => row.Text).ToArray());
        Assert.AreEqual("4 versions, oldest to newest. Library copies are immutable once the manuscript is saved.", page.Section.InfoText);
        Assert.AreSame(page.Section.Rows[1], page.Section.SelectedRow, "The current version is not the one selected.");
        string[] details = page.Section.DetailsText.Split(Environment.NewLine);
        CollectionAssert.AreEqual(
            new[]
            {
                "Version date: April 1, 2026",
                "Current: Yes",
                "Storage: Linked to original file",
                "Linked file: " + linked,
                "Submission link on version: None",
                "Submission packets: 0 (0 linked to recorded submissions)",
                "Decision: None",
                "Revision round: Not specified",
                "Recorded in PaperRoute: not available for this legacy record",
                "Last edited: no later metadata edits recorded",
                string.Empty,
                "Notes:",
                "Sent with the cover letter.",
            },
            details);

        page.Section.SelectedRow = page.Section.Rows[2];
        StringAssert.Contains(page.Section.DetailsText, "Storage: PaperRoute Library immutable snapshot" + Environment.NewLine + "Managed snapshot: " + SnapshotPath(Snapshot, "snapshot.pdf") + "   [FILE NOT FOUND]");
        page.Section.SelectedRow = page.Section.Rows[3];
        StringAssert.Contains(page.Section.DetailsText, "Storage: Will copy into the PaperRoute Library when you save this manuscript" + Environment.NewLine + "Source selected for snapshot: ");
        Assert.AreEqual("Versions", page.Section.Title);
    }

    [TestMethod]
    public async Task NoVersionsSaysTodaysInfoLineAndHint()
    {
        Page page = await Page.Open(Paper());

        Assert.IsTrue(page.Section.IsEmpty);
        Assert.AreEqual("Version records are optional; a manuscript is complete without them.", page.Section.InfoText);
        Assert.AreEqual("No versions yet. Add Version records which file was which: a working draft, the submitted snapshot, or a revision.", VersionTexts.EmptyHint);
        Assert.IsTrue(page.Section.AddVersionCommand.CanExecute(null));
        Assert.IsFalse(page.Section.EditDetailsCommand.CanExecute(null));
        Assert.IsFalse(page.Section.OpenFileCommand.CanExecute(null));
        Assert.IsFalse(page.Section.SetCurrentCommand.CanExecute(null));
        Assert.IsFalse(page.Section.DeleteVersionCommand.CanExecute(null));
        Assert.AreEqual(string.Empty, page.Section.DetailsText);
    }

    // Every control of today's window (ManuscriptVersionEditForm.vb, read
    // from the repository) and every value it gave the core has its member
    // in the edit mode, found by reflection; and every field of a version a
    // person could set is one of them, the rest being the core's own.
    [TestMethod]
    public void EveryFieldOfTheOldEditFormIsInTheEditMode()
    {
        string form = File.ReadAllText(Path.Combine(ReleaseMatrix.RepositoryRoot(), "ManuscriptPipeline", "Forms", "ManuscriptVersionEditForm.vb"));
        var controls = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["txtLabel"] = nameof(VersionEditor.Label),
            ["dtpVersionDate"] = nameof(VersionEditor.VersionDate),
            ["txtFilePath"] = nameof(VersionEditor.FilePath),
            ["btnBrowse"] = nameof(VersionEditor.BrowseCommand),
            ["btnClearFile"] = nameof(VersionEditor.ClearCommand),
            ["rbManagedCopy"] = nameof(VersionEditor.IsManagedCopyChosen),
            ["rbLinkedFile"] = nameof(VersionEditor.IsLinkedFileChosen),
            ["rbMetadataOnly"] = nameof(VersionEditor.IsMetadataOnlyChosen),
            ["lblFileHelp"] = nameof(VersionEditor.FileHelp),
            ["cboSubmission"] = nameof(VersionEditor.SelectedSubmission),
            ["cboDecision"] = nameof(VersionEditor.SelectedDecision),
            ["lblAssociationHelp"] = "VersionTexts." + nameof(VersionTexts.AssociationHelp),
            ["chkRevisionRound"] = nameof(VersionEditor.TracksRevisionRound),
            ["nudRevisionRound"] = nameof(VersionEditor.RevisionRound),
            ["chkMakeCurrent"] = nameof(VersionEditor.MakeCurrent),
            ["txtNotes"] = nameof(VersionEditor.Notes),
            ["lblProvenance"] = nameof(VersionEditor.Provenance),
        };
        var outputs = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["VersionLabel"] = "LabelValue",
            ["VersionNotes"] = "NotesValue",
            ["VersionFilePath"] = "FilePathValue",
            ["IsManagedCopy"] = "IsManagedCopyValue",
            ["SubmissionId"] = "SubmissionIdValue",
            ["DecisionId"] = "DecisionIdValue",
            ["RevisionRoundNumber"] = "RevisionRoundValue",
            ["MakeCurrentRequested"] = "MakeCurrentValue",
            ["VersionDate"] = "VersionDateValue",
        };

        string[] found = [.. ControlField().Matches(form).Select(match => match.Groups[1].Value)];
        string[] given = [.. OutputProperty().Matches(form).Select(match => match.Groups[1].Value)];
        Assert.HasCount(17, found, "The reader of today's window found another number of controls: " + string.Join(", ", found));
        CollectionAssert.AreEquivalent(controls.Keys.ToArray(), found, "Today's window and the map of its controls differ.");
        CollectionAssert.AreEquivalent(outputs.Keys.ToArray(), given, "Today's window and the map of the values it gave differ.");

        const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        foreach ((string control, string member) in controls)
        {
            bool there = member.StartsWith("VersionTexts.", StringComparison.Ordinal)
                ? typeof(VersionTexts).GetField(member["VersionTexts.".Length..]) is not null
                : typeof(VersionEditor).GetProperty(member, all) is not null;
            Assert.IsTrue(there, $"Today's {control} has no {member} in the edit mode.");
        }

        foreach ((string output, string member) in outputs)
        {
            Assert.IsNotNull(typeof(VersionEditor).GetProperty(member, all), $"Today's {output} has no {member} in the edit mode.");
        }

        string[] kept = [nameof(ManuscriptVersion.Id), nameof(ManuscriptVersion.RecordedAtUtc), nameof(ManuscriptVersion.LastModifiedAtUtc)];
        string[] edited =
        [
            nameof(ManuscriptVersion.Label), nameof(ManuscriptVersion.Notes), nameof(ManuscriptVersion.CreatedDate), nameof(ManuscriptVersion.LocalFilePath),
            nameof(ManuscriptVersion.IsManagedCopy), nameof(ManuscriptVersion.SubmissionId), nameof(ManuscriptVersion.DecisionId), nameof(ManuscriptVersion.RevisionRoundNumber),
        ];
        CollectionAssert.AreEquivalent(
            kept.Concat(edited).ToArray(),
            typeof(ManuscriptVersion).GetProperties(BindingFlags.Instance | BindingFlags.Public).Where(property => property.CanWrite).Select(property => property.Name).ToArray(),
            "A version's fields and the edit mode's differ.");
    }

    // Add Version: today's defaults; nothing reaches the record until Add
    // Version, and an open edit mode with a change is unsaved work.
    [TestMethod]
    public async Task AddVersionOpensTodaysDefaultsAndAddsOnlyOnAddVersion()
    {
        Page page = await Page.Open(Paper(Version(Draft, "Working draft", new DateTime(2026, 3, 5))));

        page.Section.AddVersionCommand.Execute(null);

        VersionEditor editor = page.Section.Editor!;
        Assert.AreEqual("Add Manuscript Version", editor.Heading);
        Assert.AreEqual("Add Version", editor.DoneText);
        DateTime today = ManuscriptPipeline.CoreClock.Now.Date;
        Assert.AreEqual(today, editor.VersionDate);
        Assert.IsTrue(editor.IsMetadataOnlyChosen);
        Assert.IsTrue(editor.MakeCurrent);
        Assert.AreEqual("Make this the current working version", editor.MakeCurrentText);
        Assert.AreEqual("Recorded in PaperRoute will be captured automatically when you add this version.", editor.Provenance);
        Assert.AreEqual("No file is attached. Browse to add one, or keep this as a metadata-only historical version.", editor.FileHelp);
        Assert.AreEqual("None", editor.SelectedSubmission.Text);
        Assert.IsFalse(editor.TracksRevisionRound);
        Assert.AreEqual(1m, editor.RevisionRound);
        Assert.IsFalse(page.Section.AddVersionCommand.CanExecute(null), "Add Version stayed on with its edit mode open.");
        Assert.IsFalse(page.Frame.HasUnsavedWork, "An edit mode with nothing in it is unsaved work.");

        editor.Label = "  Revision 1  ";
        editor.Notes = " After the reviews. ";
        editor.TracksRevisionRound = true;
        editor.RevisionRound = 2;
        Assert.IsTrue(page.Frame.HasUnsavedWork, "A change in the edit mode is not unsaved work.");
        Assert.HasCount(1, page.Frame.Copy.Working.Versions, "The version joined the record before Add Version.");

        editor.FinishCommand.Execute(null);

        Assert.IsNull(page.Section.Editor);
        ManuscriptVersion added = page.Frame.Copy.Working.Versions.Single(version => version.Id != Draft);
        Assert.AreEqual("Revision 1", added.Label);
        Assert.AreEqual("After the reviews.", added.Notes);
        Assert.AreEqual(today, added.CreatedDate);
        Assert.AreEqual(2, added.RevisionRoundNumber);
        Assert.IsFalse(added.IsManagedCopy);
        Assert.AreEqual(added.Id, page.Frame.Copy.Working.CurrentVersionId);
        Assert.AreEqual(added.Id, page.Section.SelectedRow?.Id);
        Assert.IsTrue(page.Frame.HasUnsavedWork);
    }

    // Add Version and Save Changes check as today's window did, one check at
    // a time, in its order, beside the field it names.
    [TestMethod]
    public async Task TheChecksRunInTodaysOrder()
    {
        Page page = await Page.Open(Paper());
        page.Section.AddVersionCommand.Execute(null);
        VersionEditor editor = page.Section.Editor!;

        editor.FinishCommand.Execute(null);
        Assert.AreEqual("Please enter a short label for this manuscript version.", editor.LabelProblem);
        Assert.AreEqual("Manuscript.Versions.Label", page.Focus[^1]);

        string gone = Path.Combine(_root, "gone.docx");
        editor.Label = "Draft";
        editor.UseChosenFile(gone);
        editor.FinishCommand.Execute(null);
        Assert.AreEqual(string.Empty, editor.LabelProblem);
        Assert.AreEqual("The selected manuscript version file could not be found." + Environment.NewLine + Environment.NewLine + gone, editor.FileProblem);

        editor.UseChosenFile(WriteFile("there.docx"));
        editor.IsMetadataOnlyChosen = true;
        editor.FinishCommand.Execute(null);
        Assert.AreEqual("Choose whether PaperRoute should copy this file into the PaperRoute Library or link to the original file.", editor.StorageProblem);
        Assert.AreEqual("Manuscript.Versions.Storage", page.Focus[^1]);
        Assert.IsEmpty(page.Frame.Copy.Working.Versions, "A version that failed its checks joined the record.");

        editor.IsLinkedFileChosen = true;
        editor.FinishCommand.Execute(null);
        Assert.IsNull(page.Section.Editor);
        Assert.IsFalse(page.Frame.Copy.Working.Versions.Single().IsManagedCopy);
    }

    // Browse... asks the page's picker (stubbed here): a file chosen sets the
    // path, a blank label takes the file's name, and metadata only becomes a
    // Library copy; Cancel changes nothing. Clear goes back to metadata only.
    [TestMethod]
    public async Task BrowseUsesTheStubbedPickerAndClearUndoesIt()
    {
        Page page = await Page.Open(Paper());
        string chosen = WriteFile("Revised manuscript.docx");
        page.Section.AddVersionCommand.Execute(null);
        VersionEditor editor = page.Section.Editor!;

        page.Questions.ChosenFile = null;
        await editor.BrowseCommand.ExecuteAsync(null);
        Assert.AreEqual(1, page.Questions.Choices);
        Assert.AreEqual(string.Empty, editor.FilePath, "Cancel set a file.");
        Assert.IsTrue(editor.IsMetadataOnlyChosen);

        page.Questions.ChosenFile = chosen;
        await editor.BrowseCommand.ExecuteAsync(null);
        Assert.AreEqual(chosen, editor.FilePath);
        Assert.AreEqual("Revised manuscript", editor.Label);
        Assert.IsTrue(editor.IsManagedCopyChosen);
        Assert.AreEqual("When you save this manuscript, PaperRoute copies the selected file into its Library. That managed snapshot then becomes immutable.", editor.FileHelp);
        Assert.IsTrue(editor.ClearCommand.CanExecute(null));

        editor.Label = "Kept";
        editor.IsLinkedFileChosen = true;
        await editor.BrowseCommand.ExecuteAsync(null);
        Assert.AreEqual("Kept", editor.Label, "A label already typed was replaced.");
        Assert.IsTrue(editor.IsLinkedFileChosen, "A chosen storage was replaced.");

        editor.ClearCommand.Execute(null);
        Assert.AreEqual(string.Empty, editor.FilePath);
        Assert.IsTrue(editor.IsMetadataOnlyChosen);
        Assert.IsFalse(editor.ClearCommand.CanExecute(null));

        page.Questions.ChosenFile = chosen;
        await editor.BrowseCommand.ExecuteAsync(null);
        editor.FinishCommand.Execute(null);
        ManuscriptVersion added = page.Frame.Copy.Working.Versions.Single();
        Assert.AreEqual(chosen, added.LocalFilePath, "The record holds the source until Save copies it.");
        Assert.IsTrue(added.IsManagedCopy);
        StringAssert.EndsWith(page.Section.Rows.Single().Text, "   [CURRENT]   • pending Library copy");
        Assert.AreEqual(0, page.Store.Saves, "Something was saved before the page's Save.");
    }

    // A decision chooses its submission; a submission clears a decision of
    // another; a link the record no longer has is offered as unresolved.
    [TestMethod]
    public async Task TheSubmissionAndDecisionListsKeepTheirLinks()
    {
        using var culture = new EnglishDates();
        JournalSubmission first = Papers.Submission(200, (EditorialDecision.MajorRevision, 150, null));
        first.JournalName = "Journal of Tests";
        JournalSubmission second = Papers.Submission(100, (EditorialDecision.Accepted, 50, null));
        second.JournalName = string.Empty;
        Guid lostDecision = Guid.Parse("b2b00000-0000-4000-8000-000000000099");
        ManuscriptVersion linked = Version(Draft, "Revision", new DateTime(2026, 3, 5));
        linked.SubmissionId = first.Id;
        linked.DecisionId = lostDecision;
        Manuscript paper = Paper(linked);
        paper.Submissions.AddRange([second, first]);
        Page page = await Page.Open(paper);

        page.Section.EditDetailsCommand.Execute(null);
        VersionEditor editor = page.Section.Editor!;

        CollectionAssert.AreEqual(
            new[] { "None", VersionTexts.ShortDate(first.SubmittedDate) + " — Journal of Tests", VersionTexts.ShortDate(second.SubmittedDate) + " — (journal not named)" },
            editor.Submissions.Select(link => link.Text).ToArray());
        CollectionAssert.AreEqual(
            new[]
            {
                "None",
                VersionTexts.ShortDate(first.Decisions[0].DecisionDate) + " — Major Revision — Journal of Tests",
                VersionTexts.ShortDate(second.Decisions[0].DecisionDate) + " — Accepted — (journal not named)",
                "Unresolved historical editorial decision",
            },
            editor.Decisions.Select(link => link.Text).ToArray());
        Assert.AreEqual(first.Id, editor.SelectedSubmission.Id);
        Assert.AreEqual(lostDecision, editor.SelectedDecision.Id);

        editor.SelectedDecision = editor.Decisions[2];
        Assert.AreEqual(second.Id, editor.SelectedSubmission.Id, "A decision did not choose its submission.");
        editor.SelectedSubmission = editor.Submissions[1];
        Assert.IsNull(editor.SelectedDecision.Id, "A decision of another submission stayed chosen.");
        editor.SelectedDecision = editor.Decisions[1];
        editor.FinishCommand.Execute(null);

        ManuscriptVersion saved = page.Frame.Copy.Working.Versions.Single();
        Assert.AreEqual(first.Id, saved.SubmissionId);
        Assert.AreEqual(first.Decisions[0].Id, saved.DecisionId);
        StringAssert.Contains(page.Section.DetailsText, "Decision: " + VersionTexts.ShortDate(first.Decisions[0].DecisionDate) + " — Major Revision");
    }

    // Edit Details: the version's values; Save Changes keeps the version's
    // own time while its day is unchanged, and sets it current when asked.
    // The current version's box is ticked, fixed and says so.
    [TestMethod]
    public async Task EditDetailsLoadsTheVersionAndSaveChangesUpdatesIt()
    {
        DateTime sentAt = new(2026, 4, 1, 9, 30, 0);
        string linked = WriteFile("linked.docx");
        Manuscript paper = Paper(
            Version(Draft, "Working draft", new DateTime(2026, 3, 5)),
            Version(Sent, "Submitted", sentAt, linked, managed: false, notes: "Notes", round: 3));
        paper.CurrentVersionId = Draft;
        Page page = await Page.Open(paper);
        page.Section.SelectedRow = page.Section.Rows[1];

        page.Section.EditDetailsCommand.Execute(null);

        VersionEditor editor = page.Section.Editor!;
        Assert.AreEqual("Edit Manuscript Version", editor.Heading);
        Assert.AreEqual("Save Changes", editor.DoneText);
        Assert.AreEqual("Submitted", editor.Label);
        Assert.AreEqual(sentAt.Date, editor.VersionDate);
        Assert.AreEqual(linked, editor.FilePath);
        Assert.IsTrue(editor.IsLinkedFileChosen);
        Assert.IsTrue(editor.TracksRevisionRound);
        Assert.AreEqual(3m, editor.RevisionRound);
        Assert.IsFalse(editor.MakeCurrent);
        Assert.AreEqual("Set this version as the current working version", editor.MakeCurrentText);
        Assert.AreEqual("Recorded in PaperRoute: not available for this legacy record   •   Last edited: no later metadata edits recorded", editor.Provenance);

        editor.Notes = "Changed";
        editor.MakeCurrent = true;
        editor.FinishCommand.Execute(null);

        ManuscriptVersion saved = page.Frame.Copy.Working.Versions.Single(version => version.Id == Sent);
        Assert.AreEqual(sentAt, saved.CreatedDate, "An unchanged day lost the version's time.");
        Assert.AreEqual("Changed", saved.Notes);
        Assert.IsNotNull(saved.LastModifiedAtUtc, "The edit was not stamped.");
        Assert.AreEqual(Sent, page.Frame.Copy.Working.CurrentVersionId);

        page.Section.EditDetailsCommand.Execute(null);
        Assert.IsTrue(page.Section.Editor!.MakeCurrent);
        Assert.IsFalse(page.Section.Editor.CanChooseMakeCurrent);
        Assert.AreEqual("This is the current working version", page.Section.Editor.MakeCurrentText);
        page.Section.Editor.VersionDate = new DateTime(2026, 4, 2);
        page.Section.Editor.FinishCommand.Execute(null);
        Assert.AreEqual(new DateTime(2026, 4, 2), page.Frame.Copy.Working.Versions.Single(version => version.Id == Sent).CreatedDate);
    }

    // A Library snapshot keeps its file: Browse..., Clear and the storage
    // choices are off and the help says why (_fileIdentityLocked); its label
    // and links still change.
    [TestMethod]
    public async Task ALibrarySnapshotKeepsItsFile()
    {
        string snapshot = SnapshotPath(Snapshot, "snapshot.pdf");
        Page page = await Page.Open(Paper(Version(Snapshot, "Snapshot", new DateTime(2026, 5, 2), snapshot, managed: true)));

        page.Section.EditDetailsCommand.Execute(null);

        VersionEditor editor = page.Section.Editor!;
        Assert.IsTrue(editor.IsFileLocked);
        Assert.IsFalse(editor.BrowseCommand.CanExecute(null));
        Assert.IsFalse(editor.ClearCommand.CanExecute(null));
        Assert.IsFalse(editor.CanChooseStorage);
        Assert.AreEqual("This PaperRoute Library snapshot is immutable. You can edit its label, date, notes, and workflow links; create a new version to replace the file.", editor.FileHelp);
        editor.IsLinkedFileChosen = true;
        Assert.IsTrue(editor.IsManagedCopyChosen, "The storage of a snapshot changed.");

        editor.Label = "Renamed snapshot";
        editor.FinishCommand.Execute(null);

        ManuscriptVersion saved = page.Frame.Copy.Working.Versions.Single();
        Assert.AreEqual("Renamed snapshot", saved.Label);
        Assert.AreEqual(snapshot, saved.LocalFilePath);
        Assert.IsTrue(saved.IsManagedCopy);
    }

    [TestMethod]
    public async Task CancelLeavesTheRecordAsItWas()
    {
        Page page = await Page.Open(Paper(Version(Draft, "Working draft", new DateTime(2026, 3, 5))));
        string before = page.Frame.Copy.Snapshot();

        page.Section.EditDetailsCommand.Execute(null);
        page.Section.Editor!.Label = "Not kept";
        page.Section.Editor.CancelCommand.Execute(null);
        page.Section.AddVersionCommand.Execute(null);
        page.Section.Editor!.Label = "Not added";
        page.Section.Editor.CancelCommand.Execute(null);

        Assert.IsNull(page.Section.Editor);
        Assert.AreEqual(before, page.Frame.Copy.Snapshot());
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        Assert.AreEqual("Manuscript.Versions.Add", page.Focus[^1]);
    }

    // Delete Version asks today's question; No keeps the version, Yes takes
    // it out and the newest left becomes current.
    [TestMethod]
    public async Task DeleteAsksTodaysQuestionAndOnlyYesDeletes()
    {
        string linked = WriteFile("linked.docx");
        Manuscript paper = Paper(
            Version(Draft, "Working draft", new DateTime(2026, 3, 5)),
            Version(Sent, "Submitted", new DateTime(2026, 4, 1), linked, managed: false),
            Version(Snapshot, "Snapshot", new DateTime(2026, 5, 2), SnapshotPath(Snapshot, "snapshot.pdf"), managed: true));
        paper.CurrentVersionId = Snapshot;
        Page page = await Page.Open(paper);
        string blank = Environment.NewLine + Environment.NewLine;

        await page.Section.DeleteVersionCommand.ExecuteAsync(null);

        Assert.AreEqual(
            "Delete the version 'Snapshot' from this manuscript's Version History?" + blank +
            "Its snapshot moves to the removed folder in your PaperRoute Library when you save the manuscript; it is not deleted." + blank +
            "Discarding the manuscript's unsaved changes leaves the saved library unchanged." + blank +
            "This is the current version. PaperRoute will make the newest remaining version current, or clear Current Version if none remain.",
            page.Questions.Questions.Single());
        Assert.HasCount(3, page.Frame.Copy.Working.Versions, "No deleted the version.");
        Assert.AreEqual("Delete Manuscript Version?", VersionTexts.DeleteCaption);

        page.Questions.DeleteAnswer = true;
        await page.Section.DeleteVersionCommand.ExecuteAsync(null);

        CollectionAssert.AreEqual(new[] { Draft, Sent }, page.Frame.Copy.Working.Versions.Select(version => version.Id).ToArray());
        Assert.AreEqual(Sent, page.Frame.Copy.Working.CurrentVersionId);
        Assert.AreEqual(Sent, page.Section.SelectedRow?.Id);

        Assert.AreEqual(
            "Delete the version 'Submitted' from this manuscript's Version History?" + blank + "The linked original file will NOT be deleted." + blank +
            "Discarding the manuscript's unsaved changes leaves the saved library unchanged." + blank +
            "This is the current version. PaperRoute will make the newest remaining version current, or clear Current Version if none remain.",
            VersionsSection.DeleteQuestion(page.Frame.Copy.Working, page.Frame.Copy.Working.Versions[1]));
        Assert.AreEqual(
            "Delete the version 'Working draft' from this manuscript's Version History?" + blank + "This removes the metadata-only version record." + blank +
            "Discarding the manuscript's unsaved changes leaves the saved library unchanged.",
            VersionsSection.DeleteQuestion(page.Frame.Copy.Working, page.Frame.Copy.Working.Versions[0]));
    }

    // A version a Submission Packet uses stays, and the line says why in the
    // core's words.
    [TestMethod]
    public async Task ADeleteThePacketsRefuseSaysWhy()
    {
        Manuscript paper = Paper(Version(Draft, "Working draft", new DateTime(2026, 3, 5)));
        paper.SubmissionPackets.Add(new SubmissionPacket { ManuscriptVersionId = Draft, Label = "Packet" });
        Page page = await Page.Open(paper);
        page.Questions.DeleteAnswer = true;

        await page.Section.DeleteVersionCommand.ExecuteAsync(null);

        Assert.HasCount(1, page.Frame.Copy.Working.Versions);
        Assert.AreEqual(
            "PaperRoute could not delete this manuscript version." + Environment.NewLine + Environment.NewLine +
            "This version is used by a Submission Packet. Choose another exact version for that packet or delete the packet before deleting this version.",
            page.Section.Message);
        StringAssert.Contains(page.Section.DetailsText, "Submission packets: 1 (0 linked to recorded submissions)" + Environment.NewLine + "Use Submission Packets to view each preparation or submission association.");
    }

    // Set Current moves the mark; it is off on the current version.
    [TestMethod]
    public async Task SetCurrentMovesTheMark()
    {
        Manuscript paper = Paper(Version(Draft, "Working draft", new DateTime(2026, 3, 5)), Version(Sent, "Submitted", new DateTime(2026, 4, 1)));
        paper.CurrentVersionId = Sent;
        Page page = await Page.Open(paper);
        Assert.IsFalse(page.Section.SetCurrentCommand.CanExecute(null), "Set Current is on for the current version.");

        page.Section.SelectedRow = page.Section.Rows[0];
        page.Section.SetCurrentCommand.Execute(null);

        Assert.AreEqual(Draft, page.Frame.Copy.Working.CurrentVersionId);
        StringAssert.EndsWith(page.Section.Rows[0].Text, "   [CURRENT]   • metadata only");
        Assert.IsFalse(page.Section.Rows[1].Text.Contains("[CURRENT]", StringComparison.Ordinal));
        Assert.IsFalse(page.Section.SetCurrentCommand.CanExecute(null));
        Assert.IsTrue(page.Frame.HasUnsavedWork);
    }

    // Open File asks the page's launcher (stubbed here); a file that is not
    // there, or that the system will not open, says so; the record stays.
    [TestMethod]
    public async Task OpenFileUsesTheStubbedLauncher()
    {
        string there = WriteFile("there.docx");
        string gone = Path.Combine(_root, "gone.docx");
        Manuscript paper = Paper(Version(Draft, "Gone", new DateTime(2026, 3, 5), gone, managed: false), Version(Sent, "There", new DateTime(2026, 4, 1), there, managed: false));
        paper.CurrentVersionId = Sent;
        Page page = await Page.Open(paper);
        string blank = Environment.NewLine + Environment.NewLine;

        await page.Section.OpenFileCommand.ExecuteAsync(null);
        CollectionAssert.AreEqual(new[] { there }, page.Questions.Opened);
        Assert.AreEqual(string.Empty, page.Section.Message);

        page.Questions.Opens = false;
        await page.Section.OpenFileCommand.ExecuteAsync(null);
        Assert.AreEqual("PaperRoute could not open this file.", page.Section.Message);

        page.Section.SelectedRow = page.Section.Rows[0];
        await page.Section.OpenFileCommand.ExecuteAsync(null);
        Assert.AreEqual("The version file could not be found." + blank + gone + blank + "The historical version record is still preserved.", page.Section.Message);
        Assert.HasCount(2, page.Questions.Opened, "A missing file went to the launcher.");
        Assert.HasCount(2, page.Frame.Copy.Working.Versions);
    }

    // A version whose file is a program or script opens only after today's
    // question (FileOpenService, #117) says Yes; No leaves it closed, and a
    // document is opened without the question.
    [TestMethod]
    public async Task OpenFileAsksBeforeAProgramOrScript()
    {
        string program = WriteFile("letter.exe");
        string document = WriteFile("letter.docx");
        Manuscript paper = Paper(Version(Draft, "Program", new DateTime(2026, 3, 5), program, managed: false), Version(Sent, "Document", new DateTime(2026, 4, 1), document, managed: false));
        paper.CurrentVersionId = Draft;
        Page page = await Page.Open(paper);

        await page.Section.OpenFileCommand.ExecuteAsync(null);
        CollectionAssert.AreEqual(new[] { program }, page.Questions.ProgramsAsked);
        Assert.IsEmpty(page.Questions.Opened, "A program was opened after No.");
        Assert.AreEqual(string.Empty, page.Section.Message);
        Assert.AreEqual(
            "This file is a program or script, not a document:" + Environment.NewLine + Environment.NewLine + program +
            Environment.NewLine + Environment.NewLine + "Windows will run it if you open it. Open it anyway?",
            VersionTexts.OpenProgramQuestion(program, windows: true));
        Assert.AreEqual(
            "This file is a program, script or installer, not a document:" + Environment.NewLine + Environment.NewLine + program +
            Environment.NewLine + Environment.NewLine + "The system may run or install it if you open it. Open it anyway?",
            VersionTexts.OpenProgramQuestion(program, windows: false));
        Assert.AreEqual(VersionTexts.OpenProgramQuestion(program, OperatingSystem.IsWindows()), VersionTexts.OpenProgramQuestion(program));
        Assert.AreEqual("Open a Program?", VersionTexts.OpenProgramCaption);

        page.Questions.ProgramAnswer = true;
        await page.Section.OpenFileCommand.ExecuteAsync(null);
        CollectionAssert.AreEqual(new[] { program }, page.Questions.Opened);

        page.Section.SelectedRow = page.Section.Rows[1];
        await page.Section.OpenFileCommand.ExecuteAsync(null);
        Assert.HasCount(2, page.Questions.ProgramsAsked, "A document asked the program question.");
        CollectionAssert.AreEqual(new[] { program, document }, page.Questions.Opened);
    }

    // A shell script asks on Linux and macOS, whose rule adds their own
    // types; on Windows it opens at once, as in 1.0.x.
    [TestMethod]
    public async Task AShellScriptAsksOffWindows()
    {
        string script = WriteFile("install.sh");
        Manuscript paper = Paper(Version(Draft, "Script", new DateTime(2026, 3, 5), script, managed: false));
        paper.CurrentVersionId = Draft;
        Page page = await Page.Open(paper);

        await page.Section.OpenFileCommand.ExecuteAsync(null);

        string[] here = [script];
        CollectionAssert.AreEqual(OperatingSystem.IsWindows() ? [] : here, page.Questions.ProgramsAsked);
        CollectionAssert.AreEqual(OperatingSystem.IsWindows() ? here : [], page.Questions.Opened);
    }

    // The page's Save applies an edit mode that passes its checks, as Add
    // Version would, and stops on one that does not, beside its field.
    [TestMethod]
    public async Task SaveAppliesACompleteEditModeAndStopsOnAnIncompleteOne()
    {
        Page page = await Page.Open(Paper());
        page.Section.AddVersionCommand.Execute(null);
        page.Section.Editor!.Notes = "No label yet";

        Assert.IsFalse(await page.Frame.SaveAsync(), "Save went on with an edit mode that has no label.");
        Assert.AreEqual(new FieldProblem(VersionsSection.LabelField, VersionTexts.LabelRequired), page.Frame.Problems.Single());
        Assert.AreEqual(VersionTexts.LabelRequired, page.Section.Editor!.LabelProblem);
        Assert.AreEqual(0, page.Store.Saves);

        page.Section.Editor.Label = "Saved with the page";
        Assert.IsTrue(await page.Frame.SaveAsync(), "Save did not go on with a complete edit mode.");

        Assert.IsNull(page.Section.Editor);
        Assert.AreEqual(1, page.Store.Saves);
        Assert.AreEqual("Saved with the page", page.Store.Candidates.Single().Versions.Single().Label);
        Assert.AreEqual("Saved with the page", page.Saved.Versions.Single().Label);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // Discard closes the edit mode and the record is the saved one again.
    [TestMethod]
    public async Task DiscardClosesTheEditMode()
    {
        Page page = await Page.Open(Paper(Version(Draft, "Working draft", new DateTime(2026, 3, 5))));
        page.Section.SetCurrentCommand.Execute(null);
        page.Section.EditDetailsCommand.Execute(null);
        page.Section.Editor!.Label = "Not kept";

        page.Frame.Discard();

        Assert.IsNull(page.Section.Editor);
        Assert.IsNull(page.Frame.Copy.Working.CurrentVersionId);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        Assert.IsTrue(page.Section.EditDetailsCommand.CanExecute(null));
    }

    // On a library that saves nothing, nothing that changes the record is
    // offered, and the commands say why; Open File, which changes nothing,
    // stays.
    [TestMethod]
    public async Task OnALibraryThatSavesNothingTheSectionIsOffAndSaysWhy()
    {
        string there = WriteFile("there.docx");
        Manuscript paper = Paper(Version(Draft, "Working draft", new DateTime(2026, 3, 5)), Version(Sent, "There", new DateTime(2026, 4, 1), there, managed: false));
        paper.CurrentVersionId = Draft;
        Page page = await Page.Open(paper, canSave: false);
        page.Section.SelectedRow = page.Section.Rows[1];

        Assert.AreEqual(LibraryWrites.ReadOnlyLine, page.Section.ReadOnlyLine);
        Assert.IsFalse(page.Section.AddVersionCommand.CanExecute(null));
        Assert.IsFalse(page.Section.EditDetailsCommand.CanExecute(null));
        Assert.IsFalse(page.Section.SetCurrentCommand.CanExecute(null));
        Assert.IsFalse(page.Section.DeleteVersionCommand.CanExecute(null));
        Assert.IsTrue(page.Section.OpenFileCommand.CanExecute(null));

        page.Section.AddVersionCommand.Execute(null);
        page.Section.SetCurrentCommand.Execute(null);
        page.Questions.DeleteAnswer = true;
        await page.Section.DeleteVersionCommand.ExecuteAsync(null);

        Assert.IsNull(page.Section.Editor);
        Assert.IsEmpty(page.Questions.Questions);
        Assert.AreEqual(Draft, page.Frame.Copy.Working.CurrentVersionId);
        Assert.HasCount(2, page.Frame.Copy.Working.Versions);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // While library work runs the commands that change the record are off,
    // the edit mode's Browse... and Add Version too, and all come back.
    [TestMethod]
    public async Task WhileLibraryWorkRunsTheCommandsAreOff()
    {
        Page page = await Page.Open(Paper(Version(Draft, "Working draft", new DateTime(2026, 3, 5)), Version(Sent, "Submitted", new DateTime(2026, 4, 1))));
        page.Section.AddVersionCommand.Execute(null);
        VersionEditor editor = page.Section.Editor!;
        editor.Label = "Waiting";

        page.Session.SetWorking(true);

        Assert.IsTrue(page.Frame.IsInputBlocked);
        Assert.IsFalse(editor.FinishCommand.CanExecute(null));
        Assert.IsFalse(editor.BrowseCommand.CanExecute(null));
        editor.FinishCommand.Execute(null);
        Assert.HasCount(2, page.Frame.Copy.Working.Versions, "A version joined while library work ran.");

        page.Session.SetWorking(false);

        Assert.IsTrue(editor.FinishCommand.CanExecute(null));
        editor.FinishCommand.Execute(null);
        Assert.HasCount(3, page.Frame.Copy.Working.Versions);
        Assert.IsTrue(page.Section.DeleteVersionCommand.CanExecute(null));
    }

    [GeneratedRegex(@"Private ReadOnly (\w+) As New (?:TextBox|ThemedDatePicker|RadioButton|ComboBox|CheckBox|NumericUpDown|Button|Label)\(\)")]
    private static partial Regex ControlField();

    // The form's own outputs, at its members' indent; its option classes'
    // properties sit deeper.
    [GeneratedRegex(@"^ {8}Public ReadOnly Property (\w+) As", RegexOptions.Multiline)]
    private static partial Regex OutputProperty();

    private static Manuscript Paper(params ManuscriptVersion[] versions)
    {
        Manuscript paper = Papers.Paper("A Study of Versions");
        paper.Id = PaperId;
        paper.Versions = [.. versions];
        return paper;
    }

    private static ManuscriptVersion Version(Guid id, string label, DateTime created, string path = "", bool managed = false, string notes = "", int? round = null) => new()
    {
        Id = id,
        Label = label,
        CreatedDate = created,
        LocalFilePath = path,
        IsManagedCopy = managed,
        Notes = notes,
        RevisionRoundNumber = round,
        RecordedAtUtc = null,
        LastModifiedAtUtc = null,
    };

    // Where a save puts a version's Library copy (ManagedLibraryService).
    private string SnapshotPath(Guid version, string name) =>
        Path.Combine(_root, "library", PaperId.ToString("N"), "versions", version.ToString("N"), name);

    private string WriteFile(string name)
    {
        string path = Path.Combine(_root, "files", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, name);
        return path;
    }

    // Dates as today's English app writes them, for one test.
    private sealed class EnglishDates : IDisposable
    {
        private readonly CultureInfo _before = CultureInfo.CurrentCulture;

        public EnglishDates() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

        public void Dispose() => CultureInfo.CurrentCulture = _before;
    }

    // The shell's manuscript page at the paper's Versions section, its
    // questions answered by the test.
    private sealed class Page
    {
        private Page(AuthorsTestSession session, ManuscriptEditorViewModel frame)
        {
            Session = session;
            Frame = frame;
            Section = frame.Sections.OfType<VersionsSection>().Single();
            Section.FocusRequested += (_, id) => Focus.Add(id);
            frame.PageInteractions = Questions;
        }

        public AuthorsTestSession Session { get; }

        public FakeManuscriptStore Store => Session.Store;

        public ManuscriptEditorViewModel Frame { get; }

        public VersionsSection Section { get; }

        public VersionInteractions Questions { get; } = new();

        public List<string> Focus { get; } = [];

        public Manuscript Saved => Store.Manuscripts.Single();

        public static async Task<Page> Open(Manuscript paper, bool canSave = true)
        {
            var session = new AuthorsTestSession([paper], new AuthorLibraryData());
            session.Store.CanSave = canSave;
            var navigator = new Navigator(PageCatalog.Standard, session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
            Assert.IsTrue(await navigator.GoAsync(new PageRequest(PageKey.Manuscript, paper.Id, VersionsSection.SectionKey)), "The navigator did not show the manuscript page.");
            var frame = navigator.CurrentPage as ManuscriptEditorViewModel
                ?? throw new AssertFailedException($"The page shown is {navigator.CurrentPage?.GetType().Name}.");
            Assert.AreEqual(VersionsSection.SectionKey, frame.SelectedSection?.Key, "The page did not open at Versions.");
            return new Page(session, frame);
        }
    }
}
