using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage.Authors;
using PaperRoute.Desktop.Tests.Release;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Readiness;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Versions;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Readiness.Packets;

// Build 13 (#428, PACKETS) with no window: the packets half of the Readiness
// & Packets section as the shell makes it, over a library in memory that
// saves through the store in memory (AuthorsTestSession). The rows, the
// details and the questions in 1.0.x's words; a packet made, edited and
// deleted with 1.0.x's fields, defaults and checks and its links to a
// version, a readiness profile and a submission's round; files kept as
// metadata, linked and marked for the Library, edited, moved in the list by
// their role and label, removed, opened and dropped; the ways in from the
// Versions, Readiness and Submissions sections and out to them; Record
// Submission... for a packet; Cancel, Discard, the page's Save and a save
// that fails; the editors that wait for each other; and the read-only and
// busy rules. The files are the test's own, in a folder of its own that each
// test finds as it left it (what a save does on the disk is PacketsViewTests').
[TestClass]
public sealed partial class PacketsListTests : StorageCheckedTests
{
    private static readonly Guid PaperId = Guid.Parse("c4c00000-0000-4000-8000-000000000001");
    private static readonly Guid OtherPaperId = Guid.Parse("c4c00000-0000-4000-8000-000000000002");
    private static readonly Guid JournalId = Guid.Parse("c4c00000-0000-4000-8000-000000000011");
    private static readonly Guid OtherJournalId = Guid.Parse("c4c00000-0000-4000-8000-000000000012");
    private static readonly Guid FirstVersionId = Guid.Parse("c4c00000-0000-4000-8000-000000000021");
    private static readonly Guid CurrentVersionId = Guid.Parse("c4c00000-0000-4000-8000-000000000022");
    private static readonly Guid ProfileId = Guid.Parse("c4c00000-0000-4000-8000-000000000031");
    private static readonly Guid SubmissionId = Guid.Parse("c4c00000-0000-4000-8000-000000000041");
    private static readonly Guid OldPacketId = Guid.Parse("c4c00000-0000-4000-8000-000000000051");
    private static readonly Guid NewPacketId = Guid.Parse("c4c00000-0000-4000-8000-000000000052");

    private static readonly string Line = Environment.NewLine;
    private static readonly string Blank = Environment.NewLine + Environment.NewLine;

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialPackets-" + Guid.NewGuid().ToString("N"));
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

    // A manuscript with no packet, and one with no version either: 1.0.x's
    // lines, and New Packet... says that a version comes first.
    [TestMethod]
    public async Task WithNoPacketTheListSaysHowToBegin()
    {
        Page page = await Page.Open(Paper());

        Assert.IsEmpty(page.List.Rows);
        Assert.AreEqual("No packet yet. Create one from an exact Version History snapshot.", page.List.EmptyText);
        Assert.IsFalse(page.List.HasSelection);
        Assert.IsFalse(page.List.HasScopeText);
        Assert.IsTrue(page.List.NewPacketCommand.CanExecute(null));
        (string Name, IRelayCommand Command)[] on = [.. Commands(page.List).Skip(1).Where(item => item.Command.CanExecute(null))];
        Assert.IsEmpty(on, "On with no packet: " + string.Join(", ", on.Select(item => item.Name)));
        Assert.IsFalse(page.List.CanDrop);

        Manuscript bare = Paper();
        bare.Versions.Clear();
        bare.CurrentVersionId = null;
        Page second = await Page.Open(bare);

        second.List.NewPacketCommand.Execute(null);

        Assert.IsNull(second.List.Editor);
        Assert.AreEqual("Create a Version History record first. A Submission Packet must identify the exact manuscript snapshot being prepared.", second.List.Message);
        Assert.IsFalse(second.Frame.HasUnsavedWork);
    }

    // FormatPacket and PacketSelectionChanged: the packets, the last made
    // first, each its name and its journal; the selected one's details, line
    // by line; and its files by role, then by label.
    [TestMethod]
    public async Task ThePacketsAndTheirDetailsReadAsIn10()
    {
        Page page = await Page.Open(PaperWithPackets());

        CollectionAssert.AreEqual(new[] { "Revision packet  •  Journal of Tests", "Submission packet  •  No journal yet" }, page.List.Rows.Select(row => row.Text).ToArray());
        Assert.AreSame(page.List.Rows[0], page.List.SelectedRow, "The first packet is not selected.");
        Assert.AreEqual(
            string.Join(
                Line,
                "Version: " + Day(new DateTime(2026, 3, 5)) + " — Revised draft",
                "Journal: Journal of Tests",
                "Readiness: Journal of Tests — profile created " + Day(new DateTime(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc).ToLocalTime()),
                "Actual submission: Journal of Tests — " + Day(new DateTime(2026, 2, 1)),
                "Manuscript number: JT-104",
                "Revision round: 2",
                "3 file records",
                string.Empty,
                "Notes: Send by Friday."),
            page.List.DetailsText);
        CollectionAssert.AreEqual(
            new[]
            {
                "[Metadata only]  Metadata  •  Other  —  A note",
                "[Metadata only]  Metadata  •  Cover letter  —  annex",
                "[Metadata only]  Metadata  •  Cover letter  —  Letter",
            },
            page.List.Files.Select(row => row.Text).ToArray());
        Assert.AreSame(page.List.Files[0], page.List.SelectedFile);
        Assert.StartsWith("A note" + Line + "Status: Metadata only" + Line, page.List.FileDetailsText);
        Assert.EndsWith(Line + Line + "No local file — metadata only." + Line + "Notes: For the editor.", page.List.FileDetailsText);

        page.List.SelectedRow = page.List.Rows[1];

        Assert.AreEqual(
            string.Join(
                Line,
                "Version: " + Day(new DateTime(2026, 1, 10)) + " — First draft",
                "Journal: (Not recorded)",
                "Readiness: no linked profile",
                "Actual submission: none linked; this packet only records preparation",
                "Revision round: (Not linked to a round)",
                "0 file records"),
            page.List.DetailsText);
        Assert.IsEmpty(page.List.Files);
        Assert.AreEqual("This packet has no file records yet.", page.List.FileDetailsText);
        Assert.IsFalse(page.List.EditFileCommand.CanExecute(null));
        Assert.IsFalse(page.Frame.HasUnsavedWork, "Looking at the packets changed the record.");
    }

    // A link whose record is gone reads Missing, as in 1.0.x, and the editor
    // shows the default in its place (an old or hand-edited library).
    [TestMethod]
    public async Task ALinkWhoseRecordIsGoneReadsMissing()
    {
        Manuscript paper = PaperWithPackets();
        SubmissionPacket packet = paper.SubmissionPackets.Single(item => item.Id == NewPacketId);
        paper.Versions.Clear();
        paper.ReadinessProfiles.Clear();
        paper.Submissions.Clear();
        packet.Files.Clear();
        packet.Files.Add(new SubmissionPacketFile { Label = " " });
        Page page = await Page.Open(paper);

        string[] lines = page.List.DetailsText.Split(Line);
        Assert.AreEqual("Version: (Missing version)", lines[0]);
        Assert.AreEqual("Readiness: (Missing profile)", lines[2]);
        Assert.AreEqual("Actual submission: (Missing record)", lines[3]);
        Assert.AreEqual("1 file record", lines[5]);
        Assert.AreEqual("[Metadata only]  Metadata  •  Other  —  (Unlabeled file)", page.List.Files.Single().Text);
        Assert.IsFalse(page.List.GoToVersionCommand.CanExecute(null));
        Assert.IsFalse(page.List.GoToReadinessCommand.CanExecute(null));
        Assert.IsFalse(page.List.GoToSubmissionCommand.CanExecute(null));

        page.List.EditPacketCommand.Execute(null);
        page.List.Editor!.SaveCommand.Execute(null);

        Assert.AreEqual("Create at least one Version History record before creating a Submission Packet.", page.List.Editor?.Problem);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // Each word that 1.0.x's forms write is in their source, read from the
    // repository, as a whole string.
    [TestMethod]
    public void TheWordsAreTodaysForms()
    {
        string forms = Path.Combine(ReleaseMatrix.RepositoryRoot(), "ManuscriptPipeline", "Forms");
        string source = string.Concat(
            Directory.GetFiles(forms, "SubmissionPacket*.vb")
                .Append(Path.Combine(forms, "ManuscriptVersionHistoryControl.vb"))
                .Append(Path.Combine(forms, "SubmissionDetailsForm.vb"))
                .Append(Path.Combine(forms, "ManuscriptReadinessForm.Workflow.vb"))
                .Append(Path.Combine(forms, "ManuscriptReadinessForm.vb"))
                .Where(File.Exists)
                .Select(File.ReadAllText));
        string[] words =
        [
            PacketTexts.CardTitle, PacketTexts.ListName, PacketTexts.DetailsName, PacketTexts.NoPackets, PacketTexts.NoneInScope,
            PacketTexts.ShowAll, PacketTexts.ShowAllName, PacketTexts.ShowingAll, PacketTexts.NewPacket, PacketTexts.Edit,
            PacketTexts.Delete, PacketTexts.VersionRequired, PacketTexts.ExactVersion,
            PacketTexts.Readiness, PacketTexts.ActualSubmission, PacketTexts.RecordSubmission, PacketTexts.FileDetailsName,
            PacketTexts.NoPacketSelected, PacketTexts.NoFiles, PacketTexts.AddFile, PacketTexts.Remove,
            PacketTexts.Open, PacketTexts.FileNotFound, PacketTexts.DeleteCaption,
            PacketTexts.RemoveCaption, PacketTexts.NewHeading, PacketTexts.EditHeading, PacketTexts.NameLabel, PacketTexts.NamePrompt,
            PacketTexts.DefaultName, PacketTexts.VersionLabel, PacketTexts.ProfileLabel, PacketTexts.NoProfile, PacketTexts.SubmissionLabel,
            PacketTexts.NotSubmitted, PacketTexts.RoundLabel, PacketTexts.RoundHelp, PacketTexts.NotesLabel, PacketTexts.PacketNotesPrompt,
            PacketTexts.CreatePacket, PacketTexts.SaveChanges, PacketTexts.Cancel, PacketTexts.VersionMissing, PacketTexts.AddFileHeading,
            PacketTexts.EditFileHeading, PacketTexts.RoleLabel, PacketTexts.StorageLabel, PacketTexts.LabelLabel, PacketTexts.LabelPrompt,
            PacketTexts.FileLabel, PacketTexts.Browse, PacketTexts.FileNotesPrompt, PacketTexts.AddFileText,
            PacketTexts.PickerTitle, VersionTexts.ShowPackets, VersionTexts.ShowPacketsName, SubmissionsSection.ViewPacketsText, SubmissionsSection.ViewPacketsName,
            .. PacketTexts.Storages.Select(choice => choice.Text),
        ];

        // A form writes a colon after some labels and an ampersand for a key.
        string plain = source.Replace("&&", "\u0001", StringComparison.Ordinal).Replace("&", string.Empty, StringComparison.Ordinal).Replace('\u0001', '&');
        string[] missing = [.. words.Where(word => !source.Contains("\"" + word + "\"", StringComparison.Ordinal) && !plain.Contains("\"" + word + "\"", StringComparison.Ordinal) && !source.Contains("\"" + word + ":\"", StringComparison.Ordinal))];

        Assert.IsEmpty(missing, "Not written so in 1.0.x's forms: " + string.Join(" | ", missing));
        CollectionAssert.AreEqual(
            new[]
            {
                "Other", "Manuscript", "Blinded manuscript", "Title page", "Cover letter", "Figure", "Table", "Supplement", "Highlights",
                "Graphical abstract", "Reporting checklist", "Response to reviewers", "Data availability",
            }.Order().ToArray(),
            PacketTexts.Roles.Select(choice => choice.Text).Order().ToArray());
        Assert.AreEqual("Other", PacketTexts.Roles[0].Text);
    }

    // New Packet...: 1.0.x's defaults, then every field set and kept by
    // Create Packet; the page's Save writes it.
    [TestMethod]
    public async Task NewPacketStartsWithTheDefaultsAndKeepsEveryField()
    {
        Page page = await Page.Open(Paper());

        page.List.NewPacketCommand.Execute(null);

        PacketEditor editor = page.List.Editor ?? throw new AssertFailedException("New Packet... opened no editor.");
        Assert.IsFalse(page.List.ShowsLists);
        Assert.AreEqual("New Submission Packet", editor.Heading);
        Assert.AreEqual("Create Packet", editor.SaveText);
        Assert.AreEqual("Submission packet", editor.Name);
        Assert.AreEqual(CurrentVersionId, editor.SelectedVersion?.Id, "The current version is not the default.");
        Assert.AreEqual("(No readiness profile)", editor.SelectedProfile.Text);
        Assert.AreEqual("(Not yet submitted)", editor.SelectedSubmission.Text);
        Assert.IsFalse(editor.HasSubmission);
        Assert.AreEqual(0m, editor.Round);
        Assert.AreEqual(string.Empty, editor.Notes);
        CollectionAssert.AreEqual(
            new[] { Day(new DateTime(2026, 1, 10)) + " — First draft", Day(new DateTime(2026, 3, 5)) + " — Revised draft" },
            editor.Versions.Select(choice => choice.Text).ToArray());
        CollectionAssert.AreEqual(new[] { "(No readiness profile)", "Journal of Tests" }, editor.Profiles.Select(choice => choice.Text).ToArray());
        CollectionAssert.AreEqual(new[] { "(Not yet submitted)", "Journal of Tests — " + Day(new DateTime(2026, 2, 1)) }, editor.Submissions.Select(choice => choice.Text).ToArray());
        Assert.IsFalse(editor.HasInput);
        Assert.IsFalse(page.Frame.HasUnsavedWork, "An editor with nothing typed is unsaved work.");

        editor.Name = "  First round  ";
        editor.SelectedVersion = editor.Versions[0];
        editor.SelectedProfile = editor.Profiles[1];
        editor.SelectedSubmission = editor.Submissions[1];
        Assert.IsTrue(editor.HasSubmission);
        editor.Round = 1;
        editor.Notes = " Two figures. ";
        Assert.IsTrue(page.Frame.HasUnsavedWork);
        Assert.IsEmpty(page.Working.SubmissionPackets, "The packet was made before Create Packet.");
        editor.SaveCommand.Execute(null);

        Assert.IsNull(page.List.Editor);
        SubmissionPacket made = page.Working.SubmissionPackets.Single();
        Assert.AreEqual("First round", made.Label);
        Assert.AreEqual(FirstVersionId, made.ManuscriptVersionId);
        Assert.AreEqual(ProfileId, made.ReadinessProfileId);
        Assert.AreEqual(SubmissionId, made.SubmissionId);
        Assert.AreEqual(1, made.RevisionRoundNumber);
        Assert.AreEqual("Two figures.", made.Notes);
        Assert.AreEqual(JournalId, made.JournalId);
        Assert.AreEqual("Journal of Tests", made.JournalName);
        Assert.AreEqual(made.Id, page.List.SelectedRow?.Id, "The packet made is not selected.");
        Assert.AreEqual("1 readiness checklist." + Line + "1 packet, 1 linked to a recorded submission.", page.Section.TabSummary);

        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual("First round", page.Saved.SubmissionPackets.Single().Label);
    }

    // Edit: the packet as it stands; an emptied name is 1.0.x's default,
    // no submission takes the round with it, and Save Changes with nothing
    // changed leaves the packet as it was. A round over 99 is kept.
    [TestMethod]
    public async Task EditChangesThePacketInPlace()
    {
        Manuscript paper = PaperWithPackets();
        paper.SubmissionPackets.Single(item => item.Id == NewPacketId).RevisionRoundNumber = 120;
        Page page = await Page.Open(paper);

        page.List.EditPacketCommand.Execute(null);

        PacketEditor editor = page.List.Editor!;
        Assert.AreEqual("Edit Submission Packet", editor.Heading);
        Assert.AreEqual("Save Changes", editor.SaveText);
        Assert.AreEqual("Revision packet", editor.Name);
        Assert.AreEqual(CurrentVersionId, editor.SelectedVersion?.Id);
        Assert.AreEqual(ProfileId, editor.SelectedProfile.Id);
        Assert.AreEqual(SubmissionId, editor.SelectedSubmission.Id);
        Assert.AreEqual(120m, editor.Round);
        Assert.AreEqual("Send by Friday.", editor.Notes);
        editor.SaveCommand.Execute(null);
        Assert.IsNull(page.List.Editor);
        Assert.IsFalse(page.Frame.HasUnsavedWork, "Save Changes with nothing changed made unsaved work.");

        page.List.EditPacketCommand.Execute(null);
        editor = page.List.Editor!;
        editor.Notes = "Changed.";
        editor.SaveCommand.Execute(null);
        Assert.AreEqual(120, Packet(page, NewPacketId).RevisionRoundNumber, "Editing the notes changed an imported round.");
        Assert.AreEqual("Changed.", Packet(page, NewPacketId).Notes);
        Assert.IsNotNull(Packet(page, NewPacketId).LastModifiedAtUtc);

        page.List.EditPacketCommand.Execute(null);
        editor = page.List.Editor!;
        editor.Name = "   ";
        editor.SelectedSubmission = editor.Submissions[0];
        Assert.IsFalse(editor.HasSubmission);
        Assert.AreEqual(0m, editor.Round, "No submission kept the round.");
        editor.SaveCommand.Execute(null);

        SubmissionPacket packet = Packet(page, NewPacketId);
        Assert.AreEqual("Submission packet", packet.Label);
        Assert.IsNull(packet.SubmissionId);
        Assert.IsNull(packet.RevisionRoundNumber);
        Assert.HasCount(3, packet.Files, "An edit of the packet changed its files.");

        page.List.EditPacketCommand.Execute(null);
        page.List.Editor!.Name = "Never kept";
        page.List.Editor!.CancelCommand.Execute(null);
        Assert.IsNull(page.List.Editor);
        Assert.AreEqual("Submission packet", Packet(page, NewPacketId).Label);
    }

    // The round box: whole numbers from 0, an emptied box is 0.
    [TestMethod]
    public async Task TheRoundIsAWholeNumberFromZero()
    {
        Page page = await Page.Open(PaperWithPackets());
        page.List.EditPacketCommand.Execute(null);
        PacketEditor editor = page.List.Editor!;

        editor.Round = 3.7m;
        Assert.AreEqual(3m, editor.Round);
        editor.Round = -4;
        Assert.AreEqual(0m, editor.Round);
        editor.Round = 5;
        editor.Round = null;
        Assert.IsNull(editor.Round, "An emptied box did not stay empty.");
        editor.SaveCommand.Execute(null);

        Assert.IsNull(Packet(page, NewPacketId).RevisionRoundNumber);
        Assert.AreEqual(SubmissionId, Packet(page, NewPacketId).SubmissionId);
    }

    // The core's one refusal a person can meet, a profile and a submission
    // of two journals, stays in the editor in its words, with nothing changed.
    [TestMethod]
    public async Task AProfileAndASubmissionOfTwoJournalsAreRefused()
    {
        Manuscript paper = Paper();
        paper.Submissions[0].JournalId = OtherJournalId;
        paper.Submissions[0].JournalName = "Annals of Checks";
        Page page = await Page.Open(paper);
        page.List.NewPacketCommand.Execute(null);
        PacketEditor editor = page.List.Editor!;
        editor.SelectedProfile = editor.Profiles[1];
        editor.SelectedSubmission = editor.Submissions[1];

        editor.SaveCommand.Execute(null);

        Assert.AreSame(editor, page.List.Editor, "A refused packet closed its editor.");
        Assert.AreEqual("The selected readiness profile and real journal submission refer to different reusable journals.", editor.Problem);
        Assert.IsTrue(editor.HasProblem);
        Assert.IsEmpty(page.Working.SubmissionPackets);

        editor.SelectedProfile = editor.Profiles[0];

        Assert.IsFalse(editor.HasProblem, "The line stayed after the choice it names changed.");
        editor.SaveCommand.Execute(null);
        Assert.AreEqual("Annals of Checks", page.Working.SubmissionPackets.Single().JournalName);
    }

    // Delete asks in 1.0.x's words with No the default: No keeps the packet
    // and gives the keyboard back, Yes takes it out until Discard brings it
    // back; the question says what becomes of Library copies.
    [TestMethod]
    public async Task DeleteAsksAndTakesThePacketOut()
    {
        var dialogs = new ScriptedDialogs();
        Manuscript paper = PaperWithPackets();
        string copy = Write(CopyPath(NewPacketId, out Guid fileId), "Kept.");
        paper.SubmissionPackets.Single(item => item.Id == NewPacketId).Files.Add(new SubmissionPacketFile
        {
            Id = fileId, Label = "copy.txt", LocalFilePath = copy, StorageMode = SubmissionPacketFileStorageMode.ManagedCopy,
        });
        Page page = await Page.Open(paper, dialogs);
        dialogs.Answers.Enqueue(1);

        await page.List.DeletePacketCommand.ExecuteAsync(null);

        WindowQuestion asked = dialogs.Asked.Single();
        Assert.AreEqual("Delete Submission Packet", asked.Caption);
        Assert.StartsWith("Delete 'Revision packet' from this manuscript?" + Blank + "Its managed file ", asked.Text);
        Assert.EndsWith(" Discarding the manuscript's changes leaves the stored files intact.", asked.Text);
        CollectionAssert.AreEqual(new[] { "_Yes", "_No" }, asked.Choices.ToArray());
        Assert.AreEqual(1, asked.DefaultChoice, "No is not the default.");
        Assert.AreEqual(1, asked.CancelChoice);
        Assert.HasCount(2, page.List.Rows);
        Assert.AreEqual(PacketsFocus.Delete, page.List.TakeFocusWanted());

        dialogs.Answers.Enqueue(0);
        await page.List.DeletePacketCommand.ExecuteAsync(null);

        Assert.AreEqual(OldPacketId, page.List.Rows.Single().Id);
        Assert.AreEqual(OldPacketId, page.List.SelectedRow?.Id, "The packet left is not selected.");
        Assert.IsTrue(page.Frame.HasUnsavedWork);
        Assert.AreEqual("Kept.", File.ReadAllText(copy), "Delete touched the Library copy.");

        page.Frame.Discard();

        Assert.HasCount(2, page.List.Rows, "Discard did not bring the packet back.");
        Assert.AreEqual("Kept.", File.ReadAllText(copy));

        dialogs.Answers.Enqueue(0);
        page.List.SelectedRow = page.List.Rows[1];
        await page.List.DeletePacketCommand.ExecuteAsync(null);
        Assert.AreEqual("Delete ' ' from this manuscript?", dialogs.Asked[^1].Text, "A packet without Library copies was asked about them.");
    }

    // A Library copy that a version, a correspondence item or another
    // packet's file also points to is not let go: Delete and Remove say which
    // record uses it and ask nothing, until that record has another file.
    [TestMethod]
    [DataRow("version", DisplayName = "ACopyAVersionUsesIsNotLetGo")]
    [DataRow("item", DisplayName = "ACopyACorrespondenceItemUsesIsNotLetGo")]
    [DataRow("packet", DisplayName = "ACopyAnotherPacketUsesIsNotLetGo")]
    public async Task ACopyAnotherRecordUsesIsNotLetGo(string user)
    {
        var dialogs = new ScriptedDialogs();
        Manuscript paper = PaperWithPackets();
        string copy = Write(CopyPath(NewPacketId, out Guid fileId), "Shared.");
        paper.SubmissionPackets.Single(item => item.Id == NewPacketId).Files.Add(new SubmissionPacketFile
        {
            Id = fileId, Label = "copy.txt", LocalFilePath = copy, StorageMode = SubmissionPacketFileStorageMode.ManagedCopy,
        });
        paper.Submissions[0].Correspondence.Add(new CorrespondenceItem { Title = "Shared" });
        paper.SubmissionPackets.Single(item => item.Id == OldPacketId).Files.Add(new SubmissionPacketFile { Label = "Shared", StorageMode = SubmissionPacketFileStorageMode.LinkedExternal });
        paper.Versions.Single(item => item.Id == FirstVersionId).Label = "Shared";
        void Point(Manuscript working, string path)
        {
            switch (user)
            {
                case "version": working.Versions.Single(item => item.Id == FirstVersionId).LocalFilePath = path; break;
                case "item": working.Submissions[0].Correspondence[0].LocalFilePath = path; break;
                default: working.SubmissionPackets.Single(item => item.Id == OldPacketId).Files[0].LocalFilePath = path; break;
            }
        }

        Point(paper, copy);
        Page page = await Page.Open(paper, dialogs);
        page.List.SelectedFile = page.List.Files.Single(row => row.Id == fileId);

        await page.List.RemoveFileCommand.ExecuteAsync(null);
        Assert.Contains("Shared' uses a PaperRoute Library copy", page.List.FileMessage);
        await page.List.DeletePacketCommand.ExecuteAsync(null);
        Assert.Contains("Shared' uses a PaperRoute Library copy", page.List.Message);
        Assert.AreEqual(string.Empty, page.List.FileMessage, "The line of Remove stayed beside Delete's.");

        Assert.IsEmpty(dialogs.Asked);
        Assert.IsFalse(page.Frame.HasUnsavedWork);

        page.Frame.Copy.Edit(working => Point(working, string.Empty));
        dialogs.Answers.Enqueue(0);
        await page.List.RemoveFileCommand.ExecuteAsync(null);

        Assert.AreEqual(string.Empty, page.List.FileMessage);
        Assert.IsFalse(Packet(page, NewPacketId).Files.Any(file => file.Id == fileId));
    }

    // The same for a record of another manuscript of the library, whose
    // title the line gives too.
    [TestMethod]
    public async Task ACopyAnotherManuscriptUsesIsNotLetGo()
    {
        var dialogs = new ScriptedDialogs();
        Manuscript paper = PaperWithPackets();
        string copy = Write(CopyPath(NewPacketId, out Guid fileId), "Shared.");
        paper.SubmissionPackets.Single(item => item.Id == NewPacketId).Files.Add(new SubmissionPacketFile
        {
            Id = fileId, Label = "copy.txt", LocalFilePath = copy, StorageMode = SubmissionPacketFileStorageMode.ManagedCopy,
        });
        Manuscript other = Papers.Paper("Another Study", journal: string.Empty);
        other.Id = OtherPaperId;
        other.Versions.Add(new ManuscriptVersion { Label = "Shared", LocalFilePath = copy });
        Page page = await Page.Open(paper, dialogs, others: [other]);
        page.List.SelectedFile = page.List.Files.Single(row => row.Id == fileId);

        await page.List.RemoveFileCommand.ExecuteAsync(null);
        Assert.Contains("Shared' of 'Another Study' uses a PaperRoute Library copy", page.List.FileMessage);
        await page.List.DeletePacketCommand.ExecuteAsync(null);
        Assert.Contains("Shared' of 'Another Study' uses a PaperRoute Library copy", page.List.Message);
        Assert.AreEqual(string.Empty, page.List.FileMessage, "The line of Remove stayed beside Delete's.");

        Assert.IsEmpty(dialogs.Asked);
        Assert.IsFalse(page.Frame.HasUnsavedWork);

        page.Store.Find(OtherPaperId)!.Versions[0].LocalFilePath = string.Empty;
        dialogs.Answers.Enqueue(0);
        await page.List.RemoveFileCommand.ExecuteAsync(null);

        Assert.AreEqual(string.Empty, page.List.FileMessage);
        Assert.IsFalse(Packet(page, NewPacketId).Files.Any(file => file.Id == fileId));
    }

    // An older library's record of a Library copy with no file: an edit takes
    // the mark off, so the next backup does not refuse it.
    [TestMethod]
    public async Task AnEditTakesTheLibraryMarkOffAFileWithNoPath()
    {
        Manuscript paper = PaperWithPackets();
        SubmissionPacket packet = paper.SubmissionPackets.Single(item => item.Id == NewPacketId);
        packet.Files.Clear();
        packet.Files.Add(new SubmissionPacketFile { Label = "No file", StorageMode = SubmissionPacketFileStorageMode.ManagedCopy });
        Page page = await Page.Open(paper);

        page.List.EditFileCommand.Execute(null);
        page.List.FileEditor!.SaveCommand.Execute(null);

        Assert.AreEqual(SubmissionPacketFileStorageMode.MetadataOnly, Packet(page, NewPacketId).Files.Single().StorageMode);
    }

    // Add File...: 1.0.x's defaults and its three storages. Metadata only has
    // no Browse... and lets go of the file; the file chosen names an empty
    // label; the core's refusal of no file shows under the file.
    [TestMethod]
    public async Task AFileIsAddedInEachStorage()
    {
        var dialogs = new ScriptedDialogs();
        string file = Write("figure one.txt", "A figure.");
        Page page = await Page.Open(PaperWithPackets(), dialogs);
        page.List.SelectedRow = page.List.Rows[1];

        page.List.AddFileCommand.Execute(null);

        PacketFileEditor editor = page.List.FileEditor ?? throw new AssertFailedException("Add File... opened no editor.");
        Assert.IsFalse(page.List.ShowsFiles);
        Assert.IsFalse(page.List.IsListEnabled, "The packet list is on beside the file's editor.");
        Assert.AreEqual("Add Packet File", editor.Heading);
        Assert.AreEqual("Add File", editor.SaveText);
        Assert.AreEqual("Other", editor.SelectedRole.Text);
        Assert.AreEqual("Metadata only", editor.SelectedStorage.Text);
        Assert.AreEqual(string.Empty, editor.Label + editor.LocalFile + editor.Notes);
        Assert.IsFalse(editor.BrowseCommand.CanExecute(null), "Browse... is on for metadata only.");
        editor.SelectedRole = Role(SubmissionPacketFileRole.TitlePage);
        editor.Notes = " On paper. ";
        editor.SaveCommand.Execute(null);

        SubmissionPacketFile first = Packet(page, OldPacketId).Files.Single();
        Assert.AreEqual((SubmissionPacketFileRole.TitlePage, "Title page", "On paper.", string.Empty, SubmissionPacketFileStorageMode.MetadataOnly), (first.Role, first.Label, first.Notes, first.LocalFilePath, first.StorageMode));

        page.List.AddFileCommand.Execute(null);
        editor = page.List.FileEditor!;
        editor.SelectedStorage = Storage(SubmissionPacketFileStorageMode.LinkedExternal);
        Assert.IsTrue(editor.BrowseCommand.CanExecute(null));
        editor.SaveCommand.Execute(null);
        Assert.AreEqual("A linked or managed Submission Packet file requires a local file path.", editor.FileProblem);
        Assert.IsTrue(page.List.IsEditingFile);
        await editor.BrowseCommand.ExecuteAsync(null);
        Assert.AreEqual(string.Empty, editor.LocalFile, "A picker closed with no file chose one.");
        dialogs.File = file;
        await editor.BrowseCommand.ExecuteAsync(null);
        Assert.AreEqual(file, editor.LocalFile);
        Assert.AreEqual("figure one.txt", editor.Label);
        Assert.IsFalse(editor.HasFileProblem, "The line stayed after a file was chosen.");
        editor.SelectedStorage = Storage(SubmissionPacketFileStorageMode.MetadataOnly);
        Assert.AreEqual(string.Empty, editor.LocalFile, "Metadata only kept the file chosen.");
        editor.SelectedStorage = Storage(SubmissionPacketFileStorageMode.LinkedExternal);
        editor.Label = "Figure 1";
        await editor.BrowseCommand.ExecuteAsync(null);
        Assert.AreEqual("Figure 1", editor.Label, "Browse... replaced the label typed.");
        editor.SaveCommand.Execute(null);

        SubmissionPacketFile linked = Packet(page, OldPacketId).Files[1];
        Assert.AreEqual((SubmissionPacketFileStorageMode.LinkedExternal, file, "Figure 1"), (linked.StorageMode, linked.LocalFilePath, linked.Label));
        Assert.AreEqual(9L, linked.FileSizeBytes);
        Assert.AreEqual(linked.Id, page.List.SelectedFile?.Id, "The file added is not selected.");
        Assert.AreEqual("[No fingerprint]  Linked  •  Other  —  Figure 1", page.List.SelectedFile?.Text);
        Assert.Contains(Line + Line + file, page.List.FileDetailsText);

        page.List.AddFileCommand.Execute(null);
        editor = page.List.FileEditor!;
        editor.SelectedStorage = Storage(SubmissionPacketFileStorageMode.ManagedCopy);
        await editor.BrowseCommand.ExecuteAsync(null);
        File.Move(file, file + ".gone");
        editor.SaveCommand.Execute(null);
        Assert.AreEqual("The selected Submission Packet file could not be found.", editor.FileProblem);
        File.Move(file + ".gone", file);
        editor.SaveCommand.Execute(null);

        SubmissionPacketFile managed = Packet(page, OldPacketId).Files[2];
        Assert.AreEqual((SubmissionPacketFileStorageMode.ManagedCopy, file), (managed.StorageMode, managed.LocalFilePath), "Before the page's Save the file is not the one chosen.");
        Assert.AreEqual("[No fingerprint]  Managed (pending)  •  Other  —  figure one.txt", page.List.SelectedFile?.Text);
        CollectionAssert.AreEqual(new[] { "figure one.txt" }, Files(), "Adding a file copied, moved or made one.");
        page.Frame.Discard();
        Assert.IsEmpty(Packet(page, OldPacketId).Files);
        CollectionAssert.AreEqual(new[] { "figure one.txt" }, Files(), "Discard left or took away a file.");
    }

    // Edit on a file changes the role, the label and the notes only; the
    // storage and the file stay as they were added. The list keeps 1.0.x's
    // order, by role, then by label, so the file moves in it; an emptied
    // label is the role's name.
    [TestMethod]
    public async Task EditingAFileMovesItInTheList()
    {
        string file = Write("letter.txt", "Dear editor.");
        Manuscript paper = PaperWithPackets();
        SubmissionPacketService.AddFile(paper.SubmissionPackets.Single(item => item.Id == NewPacketId), SubmissionPacketFileRole.CoverLetter, "Zebra", string.Empty, file, SubmissionPacketFileStorageMode.LinkedExternal);
        Page page = await Page.Open(paper);
        CollectionAssert.AreEqual(new[] { "A note", "annex", "Letter", "Zebra" }, Labels(page.List));
        page.List.SelectedFile = page.List.Files[3];

        page.List.EditFileCommand.Execute(null);

        PacketFileEditor editor = page.List.FileEditor!;
        Assert.AreEqual("Edit Packet File", editor.Heading);
        Assert.AreEqual("Save Changes", editor.SaveText);
        Assert.AreEqual("Cover letter", editor.SelectedRole.Text);
        Assert.AreEqual("Link external file", editor.SelectedStorage.Text);
        Assert.AreEqual(file, editor.LocalFile);
        Assert.IsFalse(editor.BrowseCommand.CanExecute(null), "Browse... is on for a file kept already.");
        editor.SelectedStorage = Storage(SubmissionPacketFileStorageMode.ManagedCopy);
        Assert.AreEqual("Link external file", editor.SelectedStorage.Text, "An edit changed the storage.");
        editor.Label = " Bee ";
        editor.Notes = "Signed.";
        editor.SaveCommand.Execute(null);

        CollectionAssert.AreEqual(new[] { "A note", "annex", "Bee", "Letter" }, Labels(page.List), "The label did not move the file.");
        Assert.AreEqual("Bee", Label(page.List.SelectedFile));
        SubmissionPacketFile kept = Packet(page, NewPacketId).Files.Single(item => item.Label == "Bee");
        Assert.AreEqual(("Signed.", file, SubmissionPacketFileStorageMode.LinkedExternal), (kept.Notes, kept.LocalFilePath, kept.StorageMode));

        page.List.EditFileCommand.Execute(null);
        page.List.FileEditor!.SelectedRole = Role(SubmissionPacketFileRole.Other);
        page.List.FileEditor!.Label = " ";
        page.List.FileEditor!.SaveCommand.Execute(null);

        CollectionAssert.AreEqual(new[] { "A note", "Other", "annex", "Letter" }, Labels(page.List), "The role did not move the file.");

        page.List.EditFileCommand.Execute(null);
        page.List.FileEditor!.Label = "Never kept";
        page.List.FileEditor!.CancelCommand.Execute(null);
        Assert.AreEqual("Other", Label(page.List.SelectedFile));
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual(SubmissionPacketFileRole.Other, page.Saved.SubmissionPackets.Single(item => item.Id == NewPacketId).Files.Single(item => item.Id == kept.Id).Role);
    }

    // Remove asks with No the default, and says what becomes of the file:
    // nothing for metadata, that a linked file stays, and that a Library
    // copy moves aside on Save. Nothing on the disk changes here.
    [TestMethod]
    public async Task RemoveSaysWhatBecomesOfTheFile()
    {
        var dialogs = new ScriptedDialogs();
        string linked = Write("linked.txt", "Linked.");
        string copy = Write(CopyPath(NewPacketId, out Guid copyId), "Copied.");
        Manuscript paper = PaperWithPackets();
        SubmissionPacket packet = paper.SubmissionPackets.Single(item => item.Id == NewPacketId);
        packet.Files.Clear();
        packet.Files.Add(new SubmissionPacketFile { Label = "1 plain" });
        packet.Files.Add(new SubmissionPacketFile { Label = "2 linked", LocalFilePath = linked, StorageMode = SubmissionPacketFileStorageMode.LinkedExternal });
        packet.Files.Add(new SubmissionPacketFile { Id = copyId, Label = "3 copied", LocalFilePath = copy, StorageMode = SubmissionPacketFileStorageMode.ManagedCopy });
        packet.Files.Add(new SubmissionPacketFile { Label = "4 pending", LocalFilePath = linked, StorageMode = SubmissionPacketFileStorageMode.ManagedCopy });
        Page page = await Page.Open(paper, dialogs);
        Assert.AreEqual("[No fingerprint]  Managed  •  Other  —  3 copied", page.List.Files[2].Text);
        Assert.AreEqual("[No fingerprint]  Managed (pending)  •  Other  —  4 pending", page.List.Files[3].Text);
        string[] before = Files();

        foreach (PacketRow row in page.List.Files.ToArray())
        {
            page.List.SelectedFile = row;
            await page.List.RemoveFileCommand.ExecuteAsync(null);
            Assert.AreEqual(PacketsFocus.Remove, page.List.TakeFocusWanted());
        }

        string[] asked = [.. dialogs.Asked.Select(question => question.Text)];
        Assert.IsTrue(dialogs.Asked.All(question => question is { Caption: "Remove Packet File", DefaultChoice: 1, CancelChoice: 1 }));
        Assert.HasCount(4, page.List.Files, "No removed a file.");
        Assert.AreEqual("Remove '1 plain' from this Submission Packet?", asked[0]);
        Assert.AreEqual("Remove '2 linked' from this Submission Packet?" + Blank + "The external source file will not be deleted.", asked[1]);
        Assert.StartsWith("Remove '3 copied' from this Submission Packet?" + Blank + "Its snapshot ", asked[2]);
        Assert.EndsWith(" The original source file, if one still exists elsewhere, is never deleted.", asked[2]);
        Assert.AreEqual("Remove '4 pending' from this Submission Packet?", asked[3]);

        for (int left = 4; left > 0; left--)
        {
            dialogs.Answers.Enqueue(0);
            await page.List.RemoveFileCommand.ExecuteAsync(null);
            Assert.HasCount(left - 1, page.List.Files);
        }

        Assert.AreEqual(PacketsFocus.AddFile, page.List.TakeFocusWanted());
        CollectionAssert.AreEqual(before, Files(), "Remove deleted, moved or made a file.");
        Assert.IsEmpty(Packet(page, NewPacketId).Files);
        page.Frame.Discard();
        Assert.HasCount(4, page.List.Files);
        CollectionAssert.AreEqual(before, Files());
    }

    // Open goes through the page's way of opening a file, which this test
    // replaces: nothing is started. A program asks first; a file gone since
    // the list was read says so; a failure says so.
    [TestMethod]
    public async Task OpenGoesThroughThePagesWayOfOpening()
    {
        string file = Write("open me.txt", "Text.");
        string script = Write("run me.bat", "rem");
        Manuscript paper = PaperWithPackets();
        SubmissionPacket packet = paper.SubmissionPackets.Single(item => item.Id == NewPacketId);
        packet.Files.Clear();
        packet.Files.Add(new SubmissionPacketFile { Label = "1", LocalFilePath = file, StorageMode = SubmissionPacketFileStorageMode.LinkedExternal });
        packet.Files.Add(new SubmissionPacketFile { Label = "2", LocalFilePath = script, StorageMode = SubmissionPacketFileStorageMode.LinkedExternal });
        packet.Files.Add(new SubmissionPacketFile { Label = "3", LocalFilePath = file + ".none", StorageMode = SubmissionPacketFileStorageMode.LinkedExternal });
        packet.Files.Add(new SubmissionPacketFile { Label = "4" });
        Page page = await Page.Open(paper, canSave: false);

        Assert.IsTrue(page.List.OpenFileCommand.CanExecute(null), "Open is off on a library that cannot be saved.");
        await page.List.OpenFileCommand.ExecuteAsync(null);
        CollectionAssert.AreEqual(new[] { file }, page.Opens.Files);

        page.Opens.Opens = false;
        await page.List.OpenFileCommand.ExecuteAsync(null);
        Assert.AreEqual("PaperRoute could not open the file.", page.List.FileMessage);
        page.Opens.Opens = true;
        page.Opens.Files.Clear();

        page.List.SelectedFile = page.List.Files[1];
        Assert.AreEqual(string.Empty, page.List.FileMessage, "Another file kept the line of the last.");
        await page.List.OpenFileCommand.ExecuteAsync(null);
        CollectionAssert.AreEqual(new[] { script }, page.Opens.Programs);
        Assert.IsEmpty(page.Opens.Files, "A program was opened after No.");
        page.Opens.ProgramAnswer = true;
        await page.List.OpenFileCommand.ExecuteAsync(null);
        CollectionAssert.AreEqual(new[] { script }, page.Opens.Files);

        page.List.SelectedFile = page.List.Files[2];
        Assert.AreEqual("[Missing]  Linked  •  Other  —  3", page.List.SelectedFile?.Text);
        Assert.IsFalse(page.List.OpenFileCommand.CanExecute(null), "Open is on for a file that is not there.");
        page.List.SelectedFile = page.List.Files[3];
        Assert.IsFalse(page.List.OpenFileCommand.CanExecute(null), "Open is on for metadata only.");
    }

    // Files dropped on the list: Yes marks them for the Library, No links
    // them, Cancel adds nothing; a folder and a file that is not there are
    // skipped and counted. Nothing is copied before the page's Save.
    [TestMethod]
    public async Task DroppedFilesJoinAsThePersonSays()
    {
        var dialogs = new ScriptedDialogs();
        string one = Write("one.txt", "1");
        string two = Write("two.txt", "2");
        Page page = await Page.Open(PaperWithPackets(), dialogs);
        page.List.SelectedRow = page.List.Rows[1];
        Assert.IsTrue(page.List.CanDrop);

        await page.List.DropFilesAsync([one]);

        Assert.IsEmpty(page.List.Files, "Cancel added a file.");
        Assert.StartsWith("How should PaperRoute handle the dropped file?", dialogs.Asked.Single().Text);
        Assert.IsFalse(page.Frame.HasUnsavedWork);

        dialogs.Answers.Enqueue(1);
        await page.List.DropFilesAsync([one]);
        dialogs.Answers.Enqueue(0);
        await page.List.DropFilesAsync([two, _root, two + ".none"]);

        Assert.StartsWith("How should PaperRoute handle the dropped files?", dialogs.Asked[^1].Text);
        CollectionAssert.AreEqual(
            new[] { "[No fingerprint]  Linked  •  Other  —  one.txt", "[No fingerprint]  Managed (pending)  •  Other  —  two.txt" },
            page.List.Files.Select(row => row.Text).ToArray());
        Assert.AreEqual("1 file added. 2 files were skipped.", page.List.FileMessage);
        Assert.AreEqual("two.txt", Label(page.List.SelectedFile));
        dialogs.Answers.Enqueue(0);
        await page.List.DropFilesAsync([_root]);
        Assert.AreEqual("No files were added. The dropped files were unavailable.", page.List.FileMessage);
        CollectionAssert.AreEqual(new[] { "one.txt", "two.txt" }, Files(), "A drop copied, moved or made a file.");
    }

    // The page's Save over an editor: with nothing typed it closes; with
    // something typed Save stops on it, says so under its button and writes
    // nothing; Discard drops it.
    [TestMethod]
    public async Task SaveStopsOnWhatIsTypedAndNotKept()
    {
        Page page = await Page.Open(PaperWithPackets());
        page.Frame.Copy.Edit(working => working.Title = "A Changed Study");
        page.List.NewPacketCommand.Execute(null);

        Assert.IsTrue(await page.Frame.SaveAsync(), "An editor with nothing typed stopped Save.");
        Assert.IsNull(page.List.Editor);
        Assert.HasCount(2, page.Saved.SubmissionPackets);

        page.List.NewPacketCommand.Execute(null);
        page.List.Editor!.Name = "Typed";
        Assert.IsTrue(page.Frame.HasUnsavedWork);
        Assert.IsFalse(await page.Frame.SaveAsync(), "Save went on past a packet typed.");
        Assert.AreEqual(new FieldProblem(PacketsList.EditorField, "Choose Create Packet to keep this packet, or Cancel."), page.Frame.Problems.Single());
        Assert.AreEqual("Choose Create Packet to keep this packet, or Cancel.", page.List.Editor?.UnfinishedProblem);
        Assert.AreEqual("Typed", page.List.Editor?.Name);
        page.List.Editor!.CancelCommand.Execute(null);
        Assert.IsFalse(page.Frame.HasUnsavedWork);

        page.List.AddFileCommand.Execute(null);
        page.List.FileEditor!.Notes = "Typed";
        Assert.IsFalse(await page.Frame.SaveAsync(), "Save went on past a file typed.");
        Assert.AreEqual(new FieldProblem(PacketsList.FileEditorField, "Choose Add File to keep this file, or Cancel."), page.Frame.Problems.Single());
        page.List.FileEditor!.CancelCommand.Execute(null);
        page.List.EditFileCommand.Execute(null);
        page.List.FileEditor!.Notes = "Typed again";
        Assert.IsFalse(await page.Frame.SaveAsync());
        Assert.AreEqual("Choose Save Changes to keep these changes, or Cancel.", page.List.FileEditor?.UnfinishedProblem);
        Assert.AreEqual(1, page.Store.Saves);

        page.Frame.Discard();

        Assert.IsFalse(page.List.IsEditing, "Discard left an editor open.");
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        Assert.HasCount(3, page.List.Files);
    }

    // A save that fails keeps the packet and its file as unsaved work, with
    // the path chosen, and changes no file; the next Save writes both.
    [TestMethod]
    public async Task AFailedSaveKeepsThePacketAndItsFile()
    {
        var dialogs = new ScriptedDialogs { File = Write("kept.txt", "Kept.") };
        Page page = await Page.Open(Paper(), dialogs);
        page.List.NewPacketCommand.Execute(null);
        page.List.Editor!.SaveCommand.Execute(null);
        page.List.AddFileCommand.Execute(null);
        page.List.FileEditor!.SelectedStorage = Storage(SubmissionPacketFileStorageMode.ManagedCopy);
        await page.List.FileEditor!.BrowseCommand.ExecuteAsync(null);
        page.List.FileEditor!.SaveCommand.Execute(null);
        page.Store.Results.Enqueue(ManuscriptSaveResult.Failed("The disk is full.", authorLibraryWritten: false));

        Assert.IsFalse(await page.Frame.SaveAsync());

        Assert.IsTrue(page.Frame.HasUnsavedWork);
        Assert.AreEqual(dialogs.File, page.Working.SubmissionPackets.Single().Files.Single().LocalFilePath);
        Assert.AreEqual("[No fingerprint]  Managed (pending)  •  Other  —  kept.txt", page.List.Files.Single().Text);
        CollectionAssert.AreEqual(new[] { "kept.txt" }, Files());

        Assert.IsTrue(await page.Frame.SaveAsync());

        Assert.HasCount(1, page.Saved.SubmissionPackets.Single().Files);
    }

    // Submission Packets... in the Versions section, View Packets over the
    // checklist and View Submission Packets... on a submission: the section
    // shows that record's packets, says so and offers all; a new packet
    // starts with the record, and one kept elsewhere shows all.
    [TestMethod]
    public async Task EachWayInShowsItsRecordsPackets()
    {
        Page page = await Page.Open(PaperWithPackets());
        VersionsSection versions = page.Frame.Sections.OfType<VersionsSection>().Single();
        SubmissionsSection submissions = page.Frame.Sections.OfType<SubmissionsSection>().Single();
        page.Frame.ShowSection(versions.Key);
        versions.SelectedRow = versions.Rows.Single(row => row.Id == FirstVersionId);
        Assert.IsTrue(versions.ShowPacketsCommand.CanExecute(null));

        versions.ShowPacketsCommand.Execute(null);

        Assert.AreSame(page.Section, page.Frame.SelectedSection, "Submission Packets... did not show Readiness & Packets.");
        Assert.AreEqual(OldPacketId, page.List.Rows.Single().Id);
        Assert.AreEqual("Showing packets linked to this exact version.", page.List.ScopeText);
        Assert.IsTrue(page.List.IsScoped);
        Assert.AreEqual(PacketsFocus.List, page.List.TakeFocusWanted());
        page.List.NewPacketCommand.Execute(null);
        PacketEditor editor = page.List.Editor!;
        Assert.AreEqual(FirstVersionId, editor.SelectedVersion?.Id, "A new packet does not start with the version shown.");
        Assert.IsFalse(editor.HasInput);
        editor.SelectedVersion = editor.Versions[1];
        editor.SaveCommand.Execute(null);
        Assert.AreEqual("Showing all manuscript packets.", page.List.ScopeText, "A packet kept outside the scope is not shown.");
        Assert.HasCount(3, page.List.Rows);
        Assert.IsFalse(page.List.IsScoped);
        page.Frame.Discard();

        Assert.IsTrue(page.Section.ViewPacketsCommand.CanExecute(null));
        page.Section.ViewPacketsCommand.Execute(null);
        Assert.AreEqual(NewPacketId, page.List.Rows.Single().Id);
        Assert.AreEqual("Showing packets linked to this readiness profile.", page.List.ScopeText);
        page.List.NewPacketCommand.Execute(null);
        Assert.AreEqual(ProfileId, page.List.Editor!.SelectedProfile.Id);
        page.List.Editor!.CancelCommand.Execute(null);

        page.List.ShowAllCommand.Execute(null);
        Assert.HasCount(2, page.List.Rows);
        Assert.IsFalse(page.List.ShowAllCommand.CanExecute(null));

        page.Frame.ShowSection(submissions.Key);
        submissions.SelectedRow = submissions.Rows.Single();
        submissions.ViewPacketsCommand.Execute(null);
        Assert.AreSame(page.Section, page.Frame.SelectedSection);
        Assert.AreEqual(NewPacketId, page.List.Rows.Single().Id);
        Assert.AreEqual("Showing packets linked to this actual submission.", page.List.ScopeText);
        page.List.NewPacketCommand.Execute(null);
        Assert.AreEqual(SubmissionId, page.List.Editor!.SelectedSubmission.Id);
        page.List.Editor!.CancelCommand.Execute(null);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // A version with no packet: 1.0.x's line for an empty scope.
    [TestMethod]
    public async Task AScopeWithNoPacketSaysSo()
    {
        Page page = await Page.Open(Paper());
        page.Section.ViewPacketsCommand.Execute(null);

        Assert.IsEmpty(page.List.Rows);
        Assert.AreEqual("No packets match this scope. Create a packet or choose Show all packets.", page.List.EmptyText);
        Assert.AreEqual(PacketsFocus.NewPacket, page.List.TakeFocusWanted());
        page.List.ShowAllCommand.Execute(null);
        Assert.AreEqual("No packet yet. Create one from an exact Version History snapshot.", page.List.EmptyText);
    }

    // Exact Version, Readiness and Actual Submission go to the packet's
    // records, each selected in its section, with nothing changed.
    [TestMethod]
    public async Task ThePacketsRecordsAreOneStepAway()
    {
        Page page = await Page.Open(PaperWithPackets());
        VersionsSection versions = page.Frame.Sections.OfType<VersionsSection>().Single();
        SubmissionsSection submissions = page.Frame.Sections.OfType<SubmissionsSection>().Single();

        page.List.GoToVersionCommand.Execute(null);
        Assert.AreSame(versions, page.Frame.SelectedSection);
        Assert.AreEqual(CurrentVersionId, versions.SelectedRow?.Id);

        page.Frame.ShowSection(page.Section.Key);
        page.List.GoToReadinessCommand.Execute(null);
        Assert.AreEqual(ProfileId, page.Section.SelectedProfile?.Id);

        page.List.GoToSubmissionCommand.Execute(null);
        Assert.AreSame(submissions, page.Frame.SelectedSection);
        Assert.AreEqual(SubmissionId, submissions.SelectedRow?.Id);

        page.Frame.ShowSection(page.Section.Key);
        Assert.IsFalse(page.List.RecordSubmissionCommand.CanExecute(null), "Record Submission... is on for a packet that has one.");
        page.List.SelectedRow = page.List.Rows[1];
        Assert.IsFalse(page.List.GoToReadinessCommand.CanExecute(null));
        Assert.IsFalse(page.List.GoToSubmissionCommand.CanExecute(null));
        Assert.IsTrue(page.List.GoToVersionCommand.CanExecute(null));
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // Record Submission... on a packet with none: the Submissions section's
    // editor at the packet's journal; Cancel returns to the packet and
    // records nothing; Add Submission records it and links the packet, and
    // the stage follows, as in 1.0.x.
    [TestMethod]
    public async Task RecordSubmissionJoinsThePacket()
    {
        Manuscript paper = Paper();
        paper.Submissions.Clear();
        SubmissionPacketService.CreatePacket(paper, CurrentVersionId, "Ready to send", string.Empty, ProfileId);
        Page page = await Page.Open(paper);
        Guid packetId = page.List.Rows.Single().Id;
        SubmissionsSection submissions = page.Frame.Sections.OfType<SubmissionsSection>().Single();

        page.List.RecordSubmissionCommand.Execute(null);

        Assert.AreSame(submissions, page.Frame.SelectedSection);
        SubmissionEditor editor = submissions.Editor ?? throw new AssertFailedException("Record Submission... opened no editor.");
        Assert.AreEqual("Journal of Tests", editor.JournalName);
        editor.CancelCommand.Execute(null);
        Assert.AreSame(page.Section, page.Frame.SelectedSection, "Cancel did not return to the packet.");
        Assert.IsEmpty(page.Working.Submissions);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        Assert.AreEqual(PacketsFocus.List, page.List.TakeFocusWanted());

        page.List.RecordSubmissionCommand.Execute(null);
        submissions.Editor!.SaveCommand.Execute(null);

        Assert.IsNull(submissions.Editor);
        JournalSubmission recorded = page.Working.Submissions.Single();
        Assert.AreEqual((JournalId, "Journal of Tests"), (recorded.JournalId, recorded.JournalName));
        Assert.AreEqual(recorded.Id, Packet(page, packetId).SubmissionId, "The packet is not linked to the submission recorded.");
        Assert.AreEqual(ProfileId, Packet(page, packetId).ReadinessProfileId);
        Assert.AreEqual(PaperStage.Submitted, page.Working.CurrentStage);
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual(page.Saved.Submissions.Single().Id, page.Saved.SubmissionPackets.Single().SubmissionId);
    }

    // The core's refusal of a submission to another journal than the
    // packet's stays in the submission's editor; nothing is recorded.
    [TestMethod]
    public async Task ASubmissionToAnotherJournalThanThePacketsIsRefused()
    {
        Manuscript paper = Paper();
        paper.Submissions.Clear();
        SubmissionPacketService.CreatePacket(paper, CurrentVersionId, "Ready to send", string.Empty, ProfileId);
        Page page = await Page.Open(paper);
        SubmissionsSection submissions = page.Frame.Sections.OfType<SubmissionsSection>().Single();
        page.List.RecordSubmissionCommand.Execute(null);
        SubmissionEditor editor = submissions.Editor!;
        editor.Chooser.OpenCommand.Execute(null);
        editor.Chooser.SelectedMatch = editor.Chooser.Matches.Single(match => match.Id == OtherJournalId);
        editor.Chooser.ChooseCommand.Execute(null);

        editor.SaveCommand.Execute(null);

        Assert.AreSame(editor, submissions.Editor);
        Assert.StartsWith("The recorded journal differs from this prepared packet.", editor.JournalProblem);
        Assert.IsEmpty(page.Working.Submissions);
        Assert.IsNull(page.Working.SubmissionPackets.Single().SubmissionId);
    }

    // What a packet uses stays: its readiness profile, its version and its
    // submission are not deleted, each with its line, as in 1.0.x.
    [TestMethod]
    public async Task WhatAPacketUsesIsNotDeleted()
    {
        Page page = await Page.Open(PaperWithPackets());
        page.Opens.Yes = true;
        VersionsSection versions = page.Frame.Sections.OfType<VersionsSection>().Single();
        SubmissionsSection submissions = page.Frame.Sections.OfType<SubmissionsSection>().Single();

        await page.Section.DeleteProfileCommand.ExecuteAsync(null);
        Assert.HasCount(1, page.Working.ReadinessProfiles);
        Assert.IsTrue(page.Section.HasFailure, "Delete Profile on a profile that a packet uses said nothing.");
        Assert.Contains("Submission Packet", page.Section.Message);

        page.Frame.ShowSection(versions.Key);
        versions.SelectedRow = versions.Rows.Single(row => row.Id == FirstVersionId);
        await versions.DeleteVersionCommand.ExecuteAsync(null);
        Assert.HasCount(2, page.Working.Versions);

        page.Frame.ShowSection(submissions.Key);
        submissions.SelectedRow = submissions.Rows.Single();
        await submissions.DeleteCommand.ExecuteAsync(null);
        Assert.HasCount(1, page.Working.Submissions);
        Assert.AreEqual(SubmissionsSection.UsedByPacket, submissions.Message);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // One inline editor at a time, each pair both ways: a packet's editor
    // and a file's wait for the submission, decision, reviewer comment,
    // correspondence, revision deadline, shortlist, link and notes editors, their
    // buttons told when one opens and closes; and each of those for them.
    [TestMethod]
    [DataRow("packet", DisplayName = "ThePacketEditorAndTheOthersWaitForEachOther")]
    [DataRow("file", DisplayName = "TheFileEditorAndTheOthersWaitForEachOther")]
    [DataRow("export", DisplayName = "TheExportPanelAndTheOthersWaitForEachOther")]
    public async Task ThePacketsEditorsAndTheOthersWaitForEachOther(string which)
    {
        bool file = which == "file";
        Manuscript paper = Papers.Revision("A Study of Tests", 10);
        paper.Id = PaperId;
        AddVersions(paper);
        SubmissionReadinessService.CreateProfileFromJournal(paper, Journal());
        SubmissionPacketService.AddFile(
            SubmissionPacketService.CreatePacket(paper, CurrentVersionId, "Packet", string.Empty),
            SubmissionPacketFileRole.Other, "A file", string.Empty, string.Empty, SubmissionPacketFileStorageMode.MetadataOnly);
        Page page = await Page.Open(paper);
        SubmissionsSection submissions = page.Frame.Sections.OfType<SubmissionsSection>().Single();
        OverviewSection overview = page.Frame.Sections.OfType<OverviewSection>().Single();
        submissions.Decisions.SelectedRow = submissions.Decisions.Rows[0];
        (string Name, IRelayCommand Open, Func<bool> IsOpen, Action Close)[] others =
        [
            ("a submission", submissions.RecordCommand, () => submissions.IsEditing, () => submissions.Editor!.CancelCommand.Execute(null)),
            ("a submission's edit", submissions.EditCommand, () => submissions.IsEditing, () => submissions.Editor!.CancelCommand.Execute(null)),
            ("a decision", submissions.Decisions.AddCommand, () => submissions.Decisions.IsEditing, () => submissions.Decisions.Editor!.CancelCommand.Execute(null)),
            ("a decision's edit", submissions.Decisions.EditCommand, () => submissions.Decisions.IsEditing, () => submissions.Decisions.Editor!.CancelCommand.Execute(null)),
            ("a reviewer comment", submissions.Responses.AddCommand, () => submissions.Responses.IsEditing, () => submissions.Responses.Editor!.CancelCommand.Execute(null)),
            ("correspondence", submissions.Correspondence.AddCommand, () => submissions.Correspondence.IsEditing, () => submissions.Correspondence.Editor!.CancelCommand.Execute(null)),
            ("the revision deadline", overview.RevisionDeadline.OpenCommand, () => overview.RevisionDeadline.IsEditing, () => overview.RevisionDeadline.Editor!.CancelCommand.Execute(null)),
            ("the shortlist", overview.Shortlist.AddCommand, () => overview.Shortlist.IsEditing, () => overview.Shortlist.Editor!.CancelCommand.Execute(null)),
            ("a related link", overview.Links.AddCommand, () => overview.Links.IsEditing, () => overview.Links.Editor!.CancelCommand.Execute(null)),
            ("the notes", page.Section.EditNotesCommand, () => page.Section.IsEditing, () => page.Section.Editor!.CancelCommand.Execute(null)),
        ];
        (string Name, IRelayCommand Command)[] mine =
        [
            ("New Packet...", page.List.NewPacketCommand), ("Edit packet", page.List.EditPacketCommand), ("Delete packet", page.List.DeletePacketCommand),
            ("Add File...", page.List.AddFileCommand), ("Edit file", page.List.EditFileCommand), ("Remove file", page.List.RemoveFileCommand),
            ("Check Files", page.List.CheckFilesCommand), ("Export Packet...", page.List.ExportPacketCommand),
        ];
        var told = new HashSet<string>();
        foreach ((string name, IRelayCommand command) in mine.Concat(others.Select(other => (other.Name, other.Open))))
        {
            command.CanExecuteChanged += (_, _) => told.Add(name);
        }

        string[] on = [.. mine.Where(item => item.Command.CanExecute(null)).Select(item => item.Name)];
        Assert.HasCount(mine.Length, on, "On with no editor open: " + string.Join(", ", on));
        foreach ((string name, IRelayCommand open, Func<bool> isOpen, Action close) in others)
        {
            Assert.IsTrue(open.CanExecute(null), name + " cannot be opened with no editor open.");
            told.Clear();
            open.Execute(null);
            Assert.IsTrue(isOpen(), name + " opened no editor.");
            on = [.. mine.Where(item => item.Command.CanExecute(null)).Select(item => item.Name)];
            Assert.IsEmpty(on, $"On beside {name}: " + string.Join(", ", on));
            CollectionAssert.IsSubsetOf(mine.Select(item => item.Name).ToArray(), told.ToArray(), $"Not every button was told that {name} opened: " + string.Join(", ", told));
            page.List.NewPacketCommand.Execute(null);
            page.List.AddFileCommand.Execute(null);
            page.List.ExportPacketCommand.Execute(null);
            page.List.CheckFilesCommand.Execute(null);
            Assert.IsFalse(page.List.IsEditing, "A packet's editor opened beside " + name + ".");
            told.Clear();
            close();
            Assert.IsFalse(isOpen(), name + " did not close.");
            on = [.. mine.Where(item => item.Command.CanExecute(null)).Select(item => item.Name)];
            Assert.HasCount(mine.Length, on, $"On after {name} closed: " + string.Join(", ", on));
            CollectionAssert.IsSubsetOf(mine.Select(item => item.Name).ToArray(), told.ToArray(), $"Not every button was told that {name} closed: " + string.Join(", ", told));
        }

        told.Clear();
        (which == "export" ? page.List.ExportPacketCommand : file ? page.List.AddFileCommand : page.List.NewPacketCommand).Execute(null);
        await page.List.ExportChecked;
        Assert.IsTrue(page.List.IsEditing);
        Assert.AreEqual(file, page.List.IsEditingFile);
        Assert.AreEqual(which == "export", page.List.IsExporting);
        string[] beside = [.. others.Where(other => other.Open.CanExecute(null)).Select(other => other.Name)];
        Assert.IsEmpty(beside, "On beside the packet's editor: " + string.Join(", ", beside));
        CollectionAssert.IsSubsetOf(others.Select(other => other.Name).ToArray(), told.ToArray(), "Told that the editor opened: " + string.Join(", ", told));
        foreach ((string name, IRelayCommand open, Func<bool> isOpen, _) in others)
        {
            open.Execute(null);
            Assert.IsFalse(isOpen(), name + " opened beside the packet's editor.");
        }

        Assert.IsFalse(page.Section.NewFromJournalCommand.CanExecute(null), "New from Journal... is on beside the packet's editor.");
        told.Clear();
        if (file)
        {
            page.List.FileEditor!.CancelCommand.Execute(null);
        }
        else if (page.List.Export is { } export)
        {
            await export.CancelCommand.ExecuteAsync(null);
        }
        else
        {
            page.List.Editor!.CancelCommand.Execute(null);
        }

        beside = [.. others.Where(other => !other.Open.CanExecute(null)).Select(other => other.Name)];
        Assert.IsEmpty(beside, "Still off after the packet's editor closed: " + string.Join(", ", beside));
        CollectionAssert.IsSubsetOf(others.Select(other => other.Name).ToArray(), told.ToArray(), "Told that the editor closed: " + string.Join(", ", told));
    }

    // The journal chooser of New from Journal..., whose form may hold a
    // journal typed, keeps the packets' editors closed too.
    [TestMethod]
    public async Task ThePacketsWaitForTheJournalChooser()
    {
        Page page = await Page.Open(PaperWithPackets());
        page.Section.NewFromJournalCommand.Execute(null);
        Assert.IsTrue(page.Section.Chooser.IsOpen);
        Assert.IsFalse(page.List.NewPacketCommand.CanExecute(null));
        page.Section.Chooser.CloseCommand.Execute(null);
        Assert.IsTrue(page.List.NewPacketCommand.CanExecute(null));
    }

    // A library that cannot be saved: nothing that changes the record is
    // on, each says why, and a command run anyway changes nothing; the ways
    // to other records and Open stay.
    [TestMethod]
    public async Task OnALibraryThatSavesNothingTheCommandsAreOffAndSayWhy()
    {
        var dialogs = new ScriptedDialogs();
        dialogs.Answers.Enqueue(0);
        Page page = await Page.Open(PaperWithPackets(), dialogs, canSave: false);

        Assert.AreEqual(LibraryWrites.ReadOnlyLine, page.List.WhyNoWrite);
        await CheckOff(page, dialogs);
        Assert.HasCount(2, page.List.Rows);
        Assert.HasCount(3, page.List.Files);
        Assert.IsTrue(page.List.GoToVersionCommand.CanExecute(null));
        Assert.IsTrue(page.Section.ViewPacketsCommand.CanExecute(null));
        page.List.GoToVersionCommand.Execute(null);
        Assert.IsTrue(page.Frame.Sections.OfType<VersionsSection>().Single().ShowPacketsCommand.CanExecute(null));
        Assert.AreEqual(0, page.Store.Writes);
    }

    // While library work runs the same commands are off and say why, an open
    // editor's button too, and all come back.
    [TestMethod]
    public async Task WhileLibraryWorkRunsTheCommandsAreOff()
    {
        var dialogs = new ScriptedDialogs();
        dialogs.Answers.Enqueue(0);
        Page page = await Page.Open(PaperWithPackets(), dialogs);
        page.List.NewPacketCommand.Execute(null);
        PacketEditor editor = page.List.Editor!;
        editor.Name = "Waiting";

        page.Session.SetWorking(true);

        Assert.AreEqual(LibrarySaveReport.SavingText, editor.WhyNoWrite);
        Assert.IsFalse(editor.SaveCommand.CanExecute(null));
        editor.SaveCommand.Execute(null);
        Assert.HasCount(2, page.Working.SubmissionPackets);
        page.Session.SetWorking(false);
        editor.SaveCommand.Execute(null);
        Assert.HasCount(3, page.Working.SubmissionPackets);
        page.Frame.Discard();
        page.List.AddFileCommand.Execute(null);
        PacketFileEditor fileEditor = page.List.FileEditor!;
        fileEditor.SelectedStorage = Storage(SubmissionPacketFileStorageMode.LinkedExternal);
        page.Session.SetWorking(true);
        Assert.IsFalse(fileEditor.SaveCommand.CanExecute(null));
        Assert.IsFalse(fileEditor.BrowseCommand.CanExecute(null));
        page.Session.SetWorking(false);
        Assert.IsTrue(fileEditor.BrowseCommand.CanExecute(null));
        fileEditor.CancelCommand.Execute(null);

        page.Session.SetWorking(true);
        Assert.AreEqual(LibrarySaveReport.SavingText, page.List.WhyNoWrite);
        await CheckOff(page, dialogs);
        page.Session.SetWorking(false);

        Assert.AreEqual(string.Empty, page.List.WhyNoWrite);
        Assert.IsTrue(page.List.NewPacketCommand.CanExecute(null));
        Assert.IsTrue(page.List.RemoveFileCommand.CanExecute(null));
    }

    // A question or a picker still open when library work begins, or when
    // the page was discarded, changes nothing once answered.
    [TestMethod]
    public async Task AnAnswerThatComesTooLateChangesNothing()
    {
        var dialogs = new ScriptedDialogs();
        Page page = await Page.Open(PaperWithPackets(), dialogs);
        dialogs.WhileAsking = () => page.Session.SetWorking(true);
        dialogs.Answers.Enqueue(0);
        await page.List.DeletePacketCommand.ExecuteAsync(null);
        page.Session.SetWorking(false);
        dialogs.Answers.Enqueue(0);
        await page.List.RemoveFileCommand.ExecuteAsync(null);
        page.Session.SetWorking(false);
        dialogs.Answers.Enqueue(0);
        await page.List.DropFilesAsync([Write("late.txt", "Late.")]);
        page.Session.SetWorking(false);

        Assert.HasCount(3, dialogs.Asked);
        Assert.HasCount(2, page.Working.SubmissionPackets);
        Assert.HasCount(3, Packet(page, NewPacketId).Files);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    private static async Task CheckOff(Page page, ScriptedDialogs dialogs)
    {
        PacketsList list = page.List;
        IRelayCommand[] writes = [list.NewPacketCommand, list.EditPacketCommand, list.DeletePacketCommand, list.RecordSubmissionCommand, list.AddFileCommand, list.EditFileCommand, list.RemoveFileCommand];
        Assert.IsFalse(writes.Any(command => command.CanExecute(null)), "A command that changes the record is on.");
        Assert.IsFalse(list.CanDrop);
        list.NewPacketCommand.Execute(null);
        list.EditPacketCommand.Execute(null);
        list.RecordSubmissionCommand.Execute(null);
        list.AddFileCommand.Execute(null);
        list.EditFileCommand.Execute(null);
        await list.DeletePacketCommand.ExecuteAsync(null);
        await list.RemoveFileCommand.ExecuteAsync(null);
        await list.DropFilesAsync([Path.GetTempPath()]);
        Assert.IsFalse(list.IsEditing);
        Assert.IsEmpty(dialogs.Asked);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    private static (string Name, IRelayCommand Command)[] Commands(PacketsList list) =>
    [
        ("New Packet...", list.NewPacketCommand), ("Edit packet", list.EditPacketCommand), ("Delete packet", list.DeletePacketCommand),
        ("Show all packets", list.ShowAllCommand), ("Exact Version", list.GoToVersionCommand), ("Readiness", list.GoToReadinessCommand),
        ("Actual Submission", list.GoToSubmissionCommand), ("Record Submission...", list.RecordSubmissionCommand), ("Add File...", list.AddFileCommand),
        ("Edit file", list.EditFileCommand), ("Remove file", list.RemoveFileCommand), ("Open", list.OpenFileCommand),
    ];

    private static string Day(DateTime value) => value.ToString("MMM d, yyyy", CultureInfo.CurrentCulture);

    private static SubmissionPacket Packet(Page page, Guid id) => page.Working.SubmissionPackets.Single(item => item.Id == id);

    private static PacketRoleChoice Role(SubmissionPacketFileRole role) => PacketTexts.Roles.Single(choice => choice.Role == role);

    private static PacketStorageChoice Storage(SubmissionPacketFileStorageMode mode) => PacketTexts.Storages.Single(choice => choice.Mode == mode);

    private static string Label(PacketRow? row) => row?.Text.Split("  —  ")[^1] ?? "nothing";

    private static string[] Labels(PacketsList list) => [.. list.Files.Select(Label)];

    private static JournalRecord Journal()
    {
        var journal = new JournalRecord { Id = JournalId, Name = "Journal of Tests" };
        journal.ReadinessChecklistTemplate.Add(new JournalChecklistTemplateItem { Title = "Cover letter", SortOrder = 1 });
        return journal;
    }

    private static void AddVersions(Manuscript paper)
    {
        paper.Versions.Add(new ManuscriptVersion { Id = FirstVersionId, Label = "First draft", CreatedDate = new DateTime(2026, 1, 10) });
        paper.Versions.Add(new ManuscriptVersion { Id = CurrentVersionId, Label = "Revised draft", CreatedDate = new DateTime(2026, 3, 5) });
        paper.CurrentVersionId = CurrentVersionId;
    }

    // A Pipeline manuscript with two versions, a readiness profile and a
    // submission, all of the tests' journal, and no packet.
    private static Manuscript Paper()
    {
        Manuscript paper = Papers.Paper("A Study of Tests", journal: string.Empty);
        paper.Id = PaperId;
        AddVersions(paper);
        ManuscriptReadiness profile = SubmissionReadinessService.CreateProfileFromJournal(paper, Journal());
        profile.Id = ProfileId;
        profile.CreatedAtUtc = new DateTime(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc);
        paper.Submissions.Add(new JournalSubmission
        {
            Id = SubmissionId, JournalId = JournalId, JournalName = "Journal of Tests", ManuscriptNumber = "JT-104", SubmittedDate = new DateTime(2026, 2, 1),
        });
        return paper;
    }

    // The same with two packets, the later one linked to everything, with
    // three files kept as metadata.
    private static Manuscript PaperWithPackets()
    {
        Manuscript paper = Paper();
        paper.SubmissionPackets.Add(new SubmissionPacket { Id = OldPacketId, Label = " ", ManuscriptVersionId = FirstVersionId, CreatedAtUtc = new DateTime(2026, 1, 11, 9, 0, 0, DateTimeKind.Utc) });
        var packet = new SubmissionPacket
        {
            Id = NewPacketId, Label = "Revision packet", JournalId = JournalId, JournalName = "Journal of Tests", ManuscriptVersionId = CurrentVersionId,
            ReadinessProfileId = ProfileId, SubmissionId = SubmissionId, RevisionRoundNumber = 2, Notes = "Send by Friday.",
            CreatedAtUtc = new DateTime(2026, 3, 6, 9, 0, 0, DateTimeKind.Utc),
        };
        packet.Files.Add(new SubmissionPacketFile { Role = SubmissionPacketFileRole.CoverLetter, Label = "Letter" });
        packet.Files.Add(new SubmissionPacketFile { Role = SubmissionPacketFileRole.CoverLetter, Label = "annex" });
        packet.Files.Add(new SubmissionPacketFile { Role = SubmissionPacketFileRole.Other, Label = "A note", Notes = "For the editor." });
        paper.SubmissionPackets.Add(packet);
        return paper;
    }

    // A path a save would have given a Library copy of the packet's file.
    private static string CopyPath(Guid packetId, out Guid fileId)
    {
        fileId = Guid.Parse("c4c00000-0000-4000-8000-000000000061");
        return Path.Combine("library", PaperId.ToString("N"), "packets", packetId.ToString("N"), fileId.ToString("N"), "copy_1a2b3c4d.txt");
    }

    private string Write(string name, string text)
    {
        string path = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private string[] Files() =>
        [.. Directory.GetFiles(_root, "*", SearchOption.AllDirectories).Select(path => Path.GetRelativePath(_root, path)).Order(StringComparer.Ordinal)];

    // The shell's manuscript page at Readiness & Packets.
    private sealed class Page
    {
        private Page(AuthorsTestSession session, ManuscriptEditorViewModel frame)
        {
            Session = session;
            Frame = frame;
            Section = frame.Sections.OfType<ReadinessSection>().Single();
            frame.PageInteractions = Opens;
        }

        public AuthorsTestSession Session { get; }

        public FakeManuscriptStore Store => Session.Store;

        public ManuscriptEditorViewModel Frame { get; }

        public ReadinessSection Section { get; }

        public PacketsList List => Section.Packets;

        public RecordedOpens Opens { get; } = new();

        public Manuscript Working => Frame.Copy.Working;

        public Manuscript Saved => Store.Find(PaperId) ?? throw new AssertFailedException("The store lost the manuscript.");

        public static async Task<Page> Open(Manuscript paper, IWindowDialogs? dialogs = null, bool canSave = true, IReadOnlyList<Manuscript>? others = null)
        {
            var library = new AuthorLibraryData();
            library.Journals.Add(Journal());
            library.Journals.Add(new JournalRecord { Id = OtherJournalId, Name = "Annals of Checks" });
            var session = new AuthorsTestSession([paper, .. others ?? []], library);
            session.Store.CanSave = canSave;
            var navigator = new Navigator(PageCatalog.Standard, session, new DialogLog(dialogs ?? NoWindowDialogs.Instance), new QueuedUiDispatcher(), new ManualDebouncer());
            Assert.IsTrue(await navigator.GoAsync(new PageRequest(PageKey.Manuscript, paper.Id, ReadinessSection.SectionKey)), "The navigator did not show the manuscript page.");
            var frame = navigator.CurrentPage as ManuscriptEditorViewModel
                ?? throw new AssertFailedException($"The page shown is {navigator.CurrentPage?.GetType().Name}.");
            return new Page(session, frame);
        }
    }

    // The page's ways of opening a file and its Yes or No questions,
    // answered by the test: nothing is started.
    private sealed class RecordedOpens : IPageInteractions
    {
        public List<string> Files { get; } = [];

        public List<string> Programs { get; } = [];

        public bool Opens { get; set; } = true;

        public bool ProgramAnswer { get; set; }

        public bool Yes { get; set; }

        public Task<SaveChoice> AskToSaveAsync(string title, string hint) => Task.FromResult(SaveChoice.Cancel);

        public Task<bool> ConfirmDeleteReadinessProfileAsync(string question) => Task.FromResult(Yes);

        public Task<bool> ConfirmDeleteVersionAsync(string question) => Task.FromResult(Yes);

        public Task<bool> OpenVersionFileAsync(string path)
        {
            Files.Add(path);
            return Task.FromResult(Opens);
        }

        public Task<bool> ConfirmOpenProgramAsync(string path)
        {
            Programs.Add(path);
            return Task.FromResult(ProgramAnswer);
        }
    }

    // The window's question and picker as the test answers them: each
    // question from a queue (its Cancel when empty), the picker with the
    // file set.
    private sealed class ScriptedDialogs : IWindowDialogs
    {
        public Queue<int> Answers { get; } = new();

        public List<WindowQuestion> Asked { get; } = [];

        public string? File { get; set; }

        public Action? WhileAsking { get; set; }

        public Task<int> AskAsync(WindowQuestion question)
        {
            Asked.Add(question);
            WhileAsking?.Invoke();
            return Task.FromResult(Answers.Count > 0 ? Answers.Dequeue() : question.CancelChoice);
        }

        public Task<string?> ChoosePacketFileAsync() => Task.FromResult(File);

        // The export's save picker: the names it was given, and the path set.
        public List<string> Suggested { get; } = [];

        public string? Target { get; set; }

        public Task<string?> ChoosePacketExportFileAsync(string suggestedName)
        {
            Suggested.Add(suggestedName);
            WhileAsking?.Invoke();
            return Task.FromResult(Target);
        }
    }

    // A notice log whose window has the given dialogs.
    private sealed class DialogLog(IWindowDialogs dialogs) : IInteractions
    {
        private readonly NoticeLog _log = new();

        public IWindowDialogs Dialogs => dialogs;

        public void Notice(string text) => _log.Notice(text);

        public void Show(StandingNotice notice) => _log.Show(notice);

        public void Withdraw(string key) => _log.Withdraw(key);
    }
}
