using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.ManuscriptPage.Readiness.Packets;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Readiness;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;
using PaperRoute.ViewModels.ManuscriptPage.Versions;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using static PaperRoute.Desktop.Tests.LibrarySaveTests;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Readiness.Packets;

// Build 13 (#428, PACKETS) in the window: the packets half of the Readiness
// & Packets section, shown by the app's own shell over the example library,
// written to a folder of the test's own and read through the session
// (DiskLibrarySession). Its parts and names in both themes; a packet and its
// files made by pointer and by keyboard, saved, and read back from the disk
// with their files; a file marked for the PaperRoute Library copied by the
// page's Save only; Cancel, Discard and a save that fails leaving no copy;
// the copies of what is removed moved aside by a good save only, and never
// one that another record uses; a file already inside the Library, and a
// file record marked as a copy with no path, through save, backup and
// restore (#582); files dropped on the list; the ways in from the Versions
// section; and a library that cannot be saved. A save writes the test's
// folder only, under the assembly's storage guard; nothing is started.
[TestClass]
public sealed partial class PacketsViewTests : StorageCheckedTests
{
    private static readonly string[] EditorParts =
        ["PacketEditorHeading", "PacketNameBox", "PacketVersionBox", "PacketProfileBox", "PacketSubmissionBox", "PacketRoundBox", "PacketNotesBox", "PacketEditorCancel", "PacketEditorSave"];

    private static readonly string[] FileEditorParts =
        ["PacketFileHeading", "PacketFileRoleBox", "PacketFileStorageBox", "PacketFileLabelBox", "PacketFilePathBox", "PacketFileBrowse", "PacketFileNotesBox", "PacketFileEditorCancel", "PacketFileEditorSave"];

    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    private string LibraryDirectory => Path.Combine(_root, "library");

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialPacketsView-" + Guid.NewGuid().ToString("N"));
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

    // The example's packet with its details and files, then its editor and
    // Add File..., in both themes, saved as pictures for a person to look at.
    [TestMethod]
    [DataRow("Light", DisplayName = "TheExampleShowsItsPacketInLight")]
    [DataRow("Dark", DisplayName = "TheExampleShowsItsPacketInDark")]
    public void TheExampleShowsItsPacket(string theme)
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = PacketsSurfaces.WithPacket(session);
        SubmissionPacket packet = paper.SubmissionPackets.OrderByDescending(item => item.CreatedAtUtc).First();

        (string[] rows, string[] names, string details, int files, string summary, string[] editor, string[] fileEditor, bool listsBeside) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper, theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
            ListBox list = window.Part<ListBox>("PacketListBox");
            window.Part<Border>("PacketsCard").BringIntoView();
            window.Settle();
            string[] lines = [.. Items(list).Select(item => item.GetVisualDescendants().OfType<TextBlock>().First().Text ?? string.Empty)];
            string[] spoken = [AutomationProperties.GetName(list) ?? string.Empty, .. Items(list).Select(item => AutomationProperties.GetName(item) ?? string.Empty)];
            string text = window.Part<SelectableTextBlock>("PacketDetails").Text ?? string.Empty;
            window.Part<ListBox>("PacketFileListBox").BringIntoView();
            window.Settle();
            int count = Items(window.Part<ListBox>("PacketFileListBox")).Count;
            string line = window.Part<TextBlock>("PacketIntegritySummary").Text ?? string.Empty;
            Picture(window, "packets-" + theme.ToLowerInvariant());

            Click(window, "EditPacketButton");
            string[] parts = [.. EditorParts.Where(name => Shown(window, name))];
            bool lists = Shown(window, "PacketListBox");
            Picture(window, "packet-editor-" + theme.ToLowerInvariant());
            Click(window, "PacketEditorCancel");
            Click(window, "AddPacketFileButton");
            string[] fileParts = [.. FileEditorParts.Where(name => Shown(window, name))];
            Picture(window, "packet-file-editor-" + theme.ToLowerInvariant());
            return (lines, spoken, text, count, line, parts, fileParts, lists);
        });

        Assert.AreEqual(PacketTexts.PacketRow(packet), rows[0]);
        CollectionAssert.AreEqual(rows.Prepend("Submission packets").ToArray(), names, "A row does not say its line to a screen reader.");
        Assert.AreEqual(PacketTexts.PacketDetails(paper, packet), details);
        Assert.AreEqual(packet.Files.Count, files);
        Assert.AreEqual("Last observation: 4 metadata only", summary);
        CollectionAssert.AreEqual(EditorParts, editor, "The packet editor lacks a part of 1.0.x's window.");
        CollectionAssert.AreEqual(FileEditorParts, fileEditor, "The file editor lacks a part of 1.0.x's window.");
        Assert.IsFalse(listsBeside, "The packet lists stayed beside the editor.");
    }

    // A packet made in the window, its round typed with the keyboard and
    // kept with Enter; a linked file and one for the Library added with the
    // picker; the page's Save; and a new session reads the packet and both
    // files back from the disk. The copy is in the packet file's own folder,
    // and the file chosen is as it was. A second save copies nothing more.
    [TestMethod]
    public void APacketAndItsFilesAreReadBackFromTheDisk()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = PacketsSurfaces.WithPacket(session);
        Guid submission = paper.Submissions[0].Id;
        int packets = paper.SubmissionPackets.Count;
        string letter = Write("cover letter.txt", "Dear editor.");
        string figure = Write("figure 1.txt", "A figure.");
        IReadOnlyDictionary<string, string> before = FileState(LibraryDirectory);

        (List<string> steps, string[] early, string[] second) = Headless.Run(() =>
        {
            var seen = new List<string>();
            using PageWindow window = Show(session, paper);
            var pickers = new Pickers(window.Board.Shell.WindowDialogs!);
            window.Board.Shell.WindowDialogs = pickers;
            PacketsList list = List(window);
            Click(window, "NewPacketButton");
            seen.Add("name: " + window.FocusedId);
            window.Part<TextBox>("PacketNameBox").Text = "Second round";
            Choose(window, "PacketSubmissionBox", list.Editor!.Submissions.Single(choice => choice.Id == submission));
            TextBox round = window.Part<NumericUpDown>("PacketRoundBox").GetVisualDescendants().OfType<TextBox>().First();
            round.Focus(NavigationMethod.Tab);
            round.SelectAll();
            Dispatcher.UIThread.RunJobs();
            Keyboard.Type(window.Window, "2");
            window.Press(Key.Enter);
            window.Settle();
            seen.Add((list.Editor is null ? "kept: " : "open: ") + list.SelectedRow?.Text);

            pickers.File = letter;
            Click(window, "AddPacketFileButton");
            seen.Add("role: " + window.FocusedId);
            Choose(window, "PacketFileRoleBox", PacketTexts.Roles.Single(choice => choice.Role == SubmissionPacketFileRole.CoverLetter));
            Choose(window, "PacketFileStorageBox", PacketTexts.Storages[1]);
            Click(window, "PacketFileBrowse");
            seen.Add("chosen: " + Path.GetFileName(window.Part<TextBox>("PacketFilePathBox").Text) + ", " + window.Part<TextBox>("PacketFileLabelBox").Text);
            window.Part<TextBox>("PacketFileNotesBox").Text = "Signed.";
            Click(window, "PacketFileEditorSave");
            pickers.File = figure;
            Click(window, "AddPacketFileButton");
            Choose(window, "PacketFileRoleBox", PacketTexts.Roles.Single(choice => choice.Role == SubmissionPacketFileRole.Figure));
            Choose(window, "PacketFileStorageBox", PacketTexts.Storages[2]);
            Click(window, "PacketFileBrowse");
            Click(window, "PacketFileEditorSave");
            seen.AddRange(list.Files.Select(row => row.Text));
            string[] copied = Changed(before, FileState(LibraryDirectory));
            Save(window);
            seen.AddRange(list.Files.Select(row => row.Text));

            IReadOnlyDictionary<string, string> after = FileState(LibraryDirectory);
            Click(window, "EditPacketButton");
            window.Part<TextBox>("PacketNotesBox").Text = "Sent.";
            Click(window, "PacketEditorSave");
            Save(window);
            return (seen, copied, Changed(after, FileState(LibraryDirectory)));
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "name: Manuscript.Packets.Name",
                "kept: Second round  •  " + paper.Submissions[0].JournalName,
                "role: Manuscript.Packets.FileRole",
                "chosen: cover letter.txt, cover letter.txt",
                "[No fingerprint]  Linked  •  Cover letter  —  cover letter.txt",
                "[No fingerprint]  Managed (pending)  •  Figure  —  figure 1.txt",
                "[No fingerprint]  Linked  •  Cover letter  —  cover letter.txt",
                "[No fingerprint]  Managed  •  Figure  —  figure 1.txt",
            },
            steps,
            string.Join(Environment.NewLine, steps));
        Assert.IsEmpty(early, "Add File copied a file before the page's Save.");
        Assert.IsEmpty(second, "A second save copied a file again.");

        Manuscript back = ReadBack(paper.Id);
        Assert.HasCount(packets + 1, back.SubmissionPackets);
        SubmissionPacket packet = back.SubmissionPackets.Single(item => item.Label == "Second round");
        Assert.AreEqual(submission, packet.SubmissionId);
        Assert.AreEqual(2, packet.RevisionRoundNumber, "The round typed was not kept.");
        Assert.AreEqual("Sent.", packet.Notes);
        SubmissionPacketFile linked = packet.Files.Single(file => file.Role == SubmissionPacketFileRole.CoverLetter);
        Assert.AreEqual((letter, SubmissionPacketFileStorageMode.LinkedExternal, "Signed."), (linked.LocalFilePath, linked.StorageMode, linked.Notes));
        SubmissionPacketFile copy = packet.Files.Single(file => file.Role == SubmissionPacketFileRole.Figure);
        Assert.AreEqual(SubmissionPacketFileStorageMode.ManagedCopy, copy.StorageMode);
        Assert.AreEqual(OwnFolder(paper.Id, packet.Id, copy.Id), Path.GetDirectoryName(copy.LocalFilePath));
        Assert.MatchesRegex(new Regex("^figure 1_[0-9a-f]{8}\\.txt$"), Path.GetFileName(copy.LocalFilePath));
        Assert.AreEqual("A figure.", File.ReadAllText(copy.LocalFilePath));
        Assert.AreEqual("A figure.", File.ReadAllText(figure), "The file chosen changed or is gone.");
        CollectionAssert.AreEqual(new[] { Relative(copy.LocalFilePath) }, Changed(before, FileState(LibraryDirectory)), "The saves changed other files of the Library than the one copy.");
    }

    // A packet and a file for the Library, typed and dropped with Cancel, or
    // kept and dropped with Discard, or left behind by leaving the page with
    // No: every file on the disk is byte for byte what it was.
    [TestMethod]
    public void CancelDiscardAndLeavingLeaveNoCopy()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = PacketsSurfaces.WithPacket(session);
        string file = Write("never kept.txt", "Dropped before any save.");
        IReadOnlyDictionary<string, string> before = FileState(_root);

        (int afterCancel, int added, int afterDiscard, bool left) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            window.Board.Shell.WindowDialogs = new Pickers(window.Board.Shell.WindowDialogs!) { File = file };
            PacketsList list = List(window);
            int start = list.Files.Count;
            Click(window, "AddPacketFileButton");
            Choose(window, "PacketFileStorageBox", PacketTexts.Storages[2]);
            Click(window, "PacketFileBrowse");
            Click(window, "PacketFileEditorCancel");
            int cancelled = list.Files.Count - start;
            AddCopy(window);
            int kept = list.Files.Count - start;
            window.Click(window.Part<Button>("Discard"));
            window.Settle();
            int discarded = list.Files.Count - start;

            AddCopy(window);
            Task<bool> leaving = window.Board.Shell.Navigator.GoAsync(PageRequest.ForPage(PageKey.Journals));
            window.Answer(Key.N);
            Assert.IsTrue(BoardWindow.WaitFor(() => leaving.IsCompleted, PageWindow.Limit), "Leaving did not end.");
            return (cancelled, kept, discarded, leaving.Result);
        });

        Assert.AreEqual(0, afterCancel, "Cancel kept the file.");
        Assert.AreEqual(1, added);
        Assert.AreEqual(0, afterDiscard, "Discard kept the file.");
        Assert.IsTrue(left, "No on the question did not leave the page.");
        Assert.IsEmpty(Changed(before, FileState(_root)), "Cancel, Discard or leaving left, changed or took away a file.");
        Assert.HasCount(paper.SubmissionPackets[0].Files.Count, ReadBack(paper.Id).SubmissionPackets[0].Files);
    }

    // A save that fails, with one Library copy removed and another file
    // waiting for its copy: no copy is left, none is moved or deleted, and
    // the work stays unsaved. The next Save, once the disk takes it, makes
    // the new copy and moves the removed one to the dated removed folder.
    [TestMethod]
    public void AFailedSaveLeavesNoCopyAndDeletesNothing()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = PacketsSurfaces.WithPacket(session);
        string file = Write("first.txt", "First.");
        string other = Write("second.txt", "Second.");
        string blocker = Path.Combine(_root, "data", PageSaveOnDiskTests.LibraryTemporaryFile);

        (string copy, string[] byFailure, bool unsaved, string[] pending) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            var pickers = new Pickers(window.Board.Shell.WindowDialogs!) { File = file };
            window.Board.Shell.WindowDialogs = pickers;
            PacketsList list = List(window);
            AddCopy(window);
            Save(window);
            string made = Working(window, "first.txt").LocalFilePath;
            Click(window, "RemovePacketFileButton");
            window.Answer(Key.Y);
            pickers.File = other;
            AddCopy(window);
            IReadOnlyDictionary<string, string> before = FileState(_root);

            Directory.CreateDirectory(blocker);
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            window.Settle();
            (string[] Changed, bool Unsaved, string[] Rows) failed = (Changed(before, FileState(_root)), window.Page.HasUnsavedWork, [.. list.Files.Select(row => row.Text).Where(text => text.Contains(".txt", StringComparison.Ordinal))]);
            Directory.Delete(blocker);
            Save(window);
            return (made, failed.Changed, failed.Unsaved, failed.Rows);
        });

        Assert.IsEmpty(byFailure, "The failed save left, moved, changed or took away a file: " + string.Join(", ", byFailure));
        Assert.IsTrue(unsaved);
        CollectionAssert.AreEqual(new[] { "[No fingerprint]  Managed (pending)  •  Other  —  second.txt" }, pending);
        SubmissionPacketFile read = ReadBack(paper.Id).SubmissionPackets.SelectMany(packet => packet.Files).Single(item => item.StorageMode == SubmissionPacketFileStorageMode.ManagedCopy);
        Assert.AreEqual("Second.", File.ReadAllText(read.LocalFilePath));
        Assert.IsFalse(File.Exists(copy), "The save after the failure left the removed file's copy in place.");
        Assert.AreEqual("First.", File.ReadAllText(Removed("first_*.txt").Single()));
        Assert.AreEqual("First.", File.ReadAllText(file), "The file chosen changed or is gone.");
    }

    // Delete on a packet asks in the question window with No for Enter; the
    // copy stays until a good save, which moves it to the Library's removed
    // folder under the day; Discard before that keeps it all. A linked file
    // is never touched.
    [TestMethod]
    public void ADeletedPacketsCopiesMoveAsideOnlyAfterAGoodSave()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = PacketsSurfaces.WithPacket(session);
        string file = Write("kept.txt", "Kept.");
        int packets = paper.SubmissionPackets.Count;

        (string copy, string caption, string question, int afterNo, string focusNo, bool stays, bool discarded, bool beforeSave) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            window.Board.Shell.WindowDialogs = new Pickers(window.Board.Shell.WindowDialogs!) { File = file };
            PacketsList list = List(window);
            Click(window, "NewPacketButton");
            Click(window, "PacketEditorSave");
            Guid packetId = list.SelectedRow!.Id;
            AddCopy(window);
            Click(window, "AddPacketFileButton");
            Choose(window, "PacketFileStorageBox", PacketTexts.Storages[1]);
            Click(window, "PacketFileBrowse");
            Click(window, "PacketFileEditorSave");
            Save(window);
            string made = window.Page.Copy.Working.SubmissionPackets.SelectMany(packet => packet.Files).Single(item => item.StorageMode == SubmissionPacketFileStorageMode.ManagedCopy).LocalFilePath;

            window.Part<Button>("DeletePacketButton").Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Enter);
            Window asked = window.WaitForQuestion() ?? throw new AssertFailedException("Delete did not ask.");
            string title = asked.Title ?? string.Empty;
            string text = string.Join("|", asked.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).Where(found => !string.IsNullOrEmpty(found)));
            window.Answer(Key.Enter);
            (int Count, string Focus) no = (list.Rows.Count, window.FocusedId);
            window.Press(Key.Enter);
            window.Answer(Key.Y);
            bool there = File.Exists(made);
            window.Click(window.Part<Button>("Discard"));
            window.Settle();
            bool back = File.Exists(made) && list.Rows.Count == no.Count;
            list.SelectedRow = list.Rows.Single(row => row.Id == packetId);
            Click(window, "DeletePacketButton");
            window.Answer(Key.Y);
            bool still = File.Exists(made);
            Save(window);
            return (made, title, text, no.Count, no.Focus, there, back, still);
        });

        Assert.AreEqual("Delete Submission Packet", caption);
        Assert.Contains("Its managed file", question);
        Assert.AreEqual(packets + 1, afterNo, "Enter on the question deleted the packet.");
        Assert.AreEqual("Manuscript.Packets.Delete", focusNo);
        Assert.IsTrue(stays && beforeSave, "Delete moved the copy before the page's Save.");
        Assert.IsTrue(discarded, "Discard did not keep the packet and its copy.");
        Assert.HasCount(packets, ReadBack(paper.Id).SubmissionPackets);
        Assert.IsFalse(File.Exists(copy), "The save left the deleted packet's copy in place.");
        string aside = Removed("kept_*.txt").Single();
        Assert.AreEqual("Kept.", File.ReadAllText(aside));
        Assert.MatchesRegex(new Regex("^removed/[0-9]{4}-[0-9]{2}-[0-9]{2}/"), Relative(aside));
        Assert.AreEqual("Kept.", File.ReadAllText(file), "The linked file, the one the copy was made from, changed or is gone.");
    }

    // A copy that another record points to is never moved: with a version
    // linked to the packet file's copy, Remove says so and keeps the file.
    // Once the version has let go of it, Remove and a save move it aside.
    [TestMethod]
    public void ACopyAnotherRecordUsesStays()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = PacketsSurfaces.WithPacket(session);
        string file = Write("shared.txt", "Shared.");

        (string copy, string said, bool stayed) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            window.Board.Shell.WindowDialogs = new Pickers(window.Board.Shell.WindowDialogs!) { File = file };
            AddCopy(window);
            Save(window);
            string made = Working(window, "shared.txt").LocalFilePath;
            window.Page.Copy.Edit(working =>
            {
                ManuscriptVersion version = working.Versions[^1];
                version.LocalFilePath = made;
                version.IsManagedCopy = false;
            });
            Save(window);
            Click(window, "RemovePacketFileButton");
            string line = window.Part<TextBlock>("PacketFilesMessage").Text ?? string.Empty;
            bool there = File.Exists(made) && List(window).Files.Any(row => row.Text.EndsWith("shared.txt", StringComparison.Ordinal));
            window.Page.Copy.Edit(working => working.Versions[^1].LocalFilePath = string.Empty);
            Click(window, "RemovePacketFileButton");
            window.Answer(Key.Y);
            Save(window);
            return (made, line, there);
        });

        Manuscript back = ReadBack(paper.Id);
        Assert.IsFalse(back.SubmissionPackets.SelectMany(packet => packet.Files).Any(item => item.Label == "shared.txt"));
        Assert.Contains("uses a PaperRoute Library copy", said);
        Assert.IsTrue(stayed, "A copy that a version still uses was let go.");
        Assert.IsFalse(File.Exists(copy));
        Assert.AreEqual("Shared.", File.ReadAllText(Removed("shared_*.txt").Single()));
    }

    // #582 for packets. A file chosen from inside the Library (another packet
    // file's copy) gets a copy of its own in the packet file's own folder, so
    // removing the first record leaves it whole; and a backup restored into
    // another place gives each its own file back.
    [TestMethod]
    public void AFileFromInsideTheLibraryGetsItsOwnCopyThroughSaveBackupAndRestore()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = PacketsSurfaces.WithPacket(session);
        string file = Write("inside.txt", "Inside.");
        string zip = Path.Combine(_root, "backup.zip");

        (string first, string second) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            var pickers = new Pickers(window.Board.Shell.WindowDialogs!) { File = file };
            window.Board.Shell.WindowDialogs = pickers;
            AddCopy(window);
            Save(window);
            string made = Working(window, "inside.txt").LocalFilePath;
            pickers.File = made;
            Click(window, "AddPacketFileButton");
            Choose(window, "PacketFileStorageBox", PacketTexts.Storages[2]);
            window.Part<TextBox>("PacketFileLabelBox").Text = "From the Library";
            Click(window, "PacketFileBrowse");
            Click(window, "PacketFileEditorSave");
            Save(window);
            string own = Working(window, "From the Library").LocalFilePath;
            PacketsList list = List(window);
            list.SelectedFile = list.Files.Single(row => row.Text.EndsWith("inside.txt", StringComparison.Ordinal));
            Click(window, "RemovePacketFileButton");
            window.Answer(Key.Y);
            Save(window);
            return (made, own);
        });

        SubmissionPacket packet = ReadBack(paper.Id).SubmissionPackets.Single(item => item.Files.Any(found => found.Label == "From the Library"));
        SubmissionPacketFile kept = packet.Files.Single(item => item.Label == "From the Library");
        Assert.AreNotEqual(first, second, "The second record shares the first one's file.");
        Assert.AreEqual(second, kept.LocalFilePath);
        Assert.AreEqual(OwnFolder(paper.Id, packet.Id, kept.Id), Path.GetDirectoryName(second), "The copy is not in the packet file's own folder.");
        Assert.IsFalse(File.Exists(first));
        Assert.AreEqual("Inside.", File.ReadAllText(second));

        using (DiskLibrarySession saved = Open(_root))
        {
            saved.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
            ArchiveOutcome<string> backup = saved.BackupAsync(zip, CancellationToken.None).GetAwaiter().GetResult();
            Assert.AreEqual(ArchiveOutcomeKind.Done, backup.Kind, backup.Message);
        }

        string place = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(Path.Combine(place, "data"));
        using (DiskLibrarySession target = Open(place))
        {
            Assert.IsTrue(target.LoadAsync(CancellationToken.None).GetAwaiter().GetResult());
            ArchiveOutcome<RestoreResult> restored = target.RestoreAsync(zip, CancellationToken.None).GetAwaiter().GetResult();
            Assert.AreEqual(ArchiveOutcomeKind.Done, restored.Kind, restored.Message);
        }

        using DiskLibrarySession again = Open(place);
        Assert.IsTrue(again.LoadAsync(CancellationToken.None).GetAwaiter().GetResult());
        SubmissionPacketFile back = again.Manuscripts.Single(item => item.Id == paper.Id).SubmissionPackets.Single(item => item.Id == packet.Id).Files.Single(item => item.Id == kept.Id);
        Assert.AreEqual(SubmissionPacketFileStorageMode.ManagedCopy, back.StorageMode);
        Assert.AreEqual(
            Path.Combine(Path.GetFullPath(place), "library", paper.Id.ToString("N"), "packets", packet.Id.ToString("N"), kept.Id.ToString("N")),
            Path.GetDirectoryName(back.LocalFilePath),
            "The restored file is not in the packet file's own folder.");
        Assert.AreEqual("Inside.", File.ReadAllText(back.LocalFilePath));
    }

    // #582 for packets, the other case. The page cannot make a file record
    // that is marked as a Library copy and has no file: Add File refuses it,
    // and an edit keeps the storage of a file that has one. One that an older
    // library holds stops no save, and the core refuses a backup of it; Edit and
    // Save Changes take the mark off, and a backup and a restore go through.
    [TestMethod]
    public void ACopyWithNoFileIsNeverMadeAndAnEditMakesItRight()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = PacketsSurfaces.WithPacket(session);
        string zip = Path.Combine(_root, "backup.zip");

        (string refused, bool open, string row) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            PacketsList list = List(window);
            Click(window, "AddPacketFileButton");
            Choose(window, "PacketFileStorageBox", PacketTexts.Storages[2]);
            Click(window, "PacketFileEditorSave");
            (string, bool) line = (window.Part<TextBlock>("PacketFileProblem").Text ?? string.Empty, list.IsEditingFile);
            Click(window, "PacketFileEditorCancel");
            Guid id = list.SelectedRow!.Id;
            window.Page.Copy.Edit(working => working.SubmissionPackets.Single(item => item.Id == id).Files.Add(
                new SubmissionPacketFile { Label = "No file", StorageMode = SubmissionPacketFileStorageMode.ManagedCopy }));
            Save(window);
            string shown = list.Files.Single(item => item.Text.EndsWith("No file", StringComparison.Ordinal)).Text;
            list.SelectedFile = list.Files.Single(item => item.Text == shown);
            Click(window, "EditPacketFileButton");
            Click(window, "PacketFileEditorSave");
            Save(window);
            return (line.Item1, line.Item2, shown);
        });

        Assert.AreEqual("A linked or managed Submission Packet file requires a local file path.", refused);
        Assert.IsTrue(open, "The refusal closed the editor.");
        TestContext.WriteLine("The row of a copy with no file: " + row);
        Assert.Contains("Managed (pending)", row);
        Assert.AreEqual(SubmissionPacketFileStorageMode.MetadataOnly, ReadBack(paper.Id).SubmissionPackets.SelectMany(item => item.Files).Single(item => item.Label == "No file").StorageMode);

        using DiskLibrarySession saved = Open(_root);
        saved.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        ArchiveOutcome<string> backup = saved.BackupAsync(zip, CancellationToken.None).GetAwaiter().GetResult();
        Assert.AreEqual(ArchiveOutcomeKind.Done, backup.Kind, backup.Message);
        ArchiveOutcome<RestoreResult> restored = saved.RestoreAsync(zip, CancellationToken.None).GetAwaiter().GetResult();
        Assert.AreEqual(ArchiveOutcomeKind.Done, restored.Kind, restored.Message);
        Assert.HasCount(1, ReadBack(paper.Id).SubmissionPackets.SelectMany(item => item.Files).Where(item => item.Label == "No file").ToArray());
    }

    // By keyboard alone: Enter on a button opens its editor, Enter in the
    // notes is a new line, Esc cancels and the keyboard goes back to the
    // row; Enter in a field keeps; a Tab walk reaches every field in 1.0.x's
    // order and then the buttons.
    [TestMethod]
    public void TheEditorsWorkFromTheKeyboard()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = PacketsSurfaces.WithPacket(session);

        (List<string> steps, string[] walk, string[] fileWalk) = Headless.Run(() =>
        {
            var seen = new List<string>();
            using PageWindow window = Show(session, paper);
            PacketsList list = List(window);
            Use(window, "EditPacketButton", Key.Enter);
            seen.Add("edit: " + window.FocusedId);
            string[] stops = [.. FocusWalk.Tab(window.Window, 9).Select(PageWindow.Id)];
            TextBox notes = window.Part<TextBox>("PacketNotesBox");
            notes.Focus(NavigationMethod.Tab);
            notes.Text = string.Empty;
            Dispatcher.UIThread.RunJobs();
            Keyboard.Type(window.Window, "One");
            window.Press(Key.Enter);
            Keyboard.Type(window.Window, "two");
            seen.Add("notes: " + (list.Editor is null ? "closed" : "open") + ", " + notes.Text?.Split('\n').Length);
            window.Press(Key.Escape);
            window.Settle();
            seen.Add((list.Editor is null ? "cancelled: " : "open: ") + (window.Focused is ListBoxItem ? "row" : window.FocusedId));

            window.Press(Key.Tab);
            Use(window, "EditPacketButton", Key.Space);
            Keyboard.Type(window.Window, " B");
            window.Press(Key.Enter);
            window.Settle();
            seen.Add((list.Editor is null ? "kept: " : "open: ") + (list.SelectedRow?.Text.StartsWith("B  •  ", StringComparison.Ordinal) == true));

            Use(window, "EditPacketFileButton", Key.Enter);
            string[] fileStops = [.. FocusWalk.Tab(window.Window, 7).Select(PageWindow.Id)];
            window.Part<TextBox>("PacketFileLabelBox").Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Escape);
            window.Settle();
            seen.Add((list.FileEditor is null ? "file cancelled: " : "open: ") + (window.Focused is ListBoxItem ? "row" : window.FocusedId));
            Use(window, "EditPacketFileButton", Key.Enter);
            TextBox label = window.Part<TextBox>("PacketFileLabelBox");
            label.Focus(NavigationMethod.Tab);
            label.Text = "Renamed";
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Enter);
            window.Settle();
            seen.Add((list.FileEditor is null ? "file kept: " : "open: ") + (list.SelectedFile?.Text.EndsWith("Renamed", StringComparison.Ordinal) == true));
            return (seen, stops, fileStops);
        });

        CollectionAssert.AreEqual(
            new[] { "edit: Manuscript.Packets.Name", "notes: open, 2", "cancelled: row", "kept: True", "file cancelled: row", "file kept: True" },
            steps,
            string.Join(Environment.NewLine, steps));
        string[] fields = ["Manuscript.Packets.Version", "Manuscript.Packets.Profile", "Manuscript.Packets.Submission", "Manuscript.Packets.Notes", "Manuscript.Packets.PacketEditorCancel", "Manuscript.Readiness.Packets.Editor"];
        CollectionAssert.AreEqual(fields, walk.Where(fields.Contains).ToArray(), "Tab does not reach the packet's fields in order: " + string.Join(", ", walk));
        string[] fileFields = ["Manuscript.Packets.FileLabel", "Manuscript.Packets.FilePath", "Manuscript.Packets.FileNotes", "Manuscript.Packets.PacketFileEditorCancel", "Manuscript.Readiness.Packets.FileEditor"];
        CollectionAssert.AreEqual(fileFields, fileWalk.Where(fileFields.Contains).ToArray(), "Tab does not reach the file's fields in order: " + string.Join(", ", fileWalk));
    }

    // A round typed with the keyboard still in its box, then Ctrl+S: Save
    // stops on the editor with the round there, and says how to keep it.
    [TestMethod]
    public void ARoundTypedBeforeCtrlSIsNotLost()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = PacketsSurfaces.WithPacket(session);

        (bool open, decimal? round, string line, string focused, bool kept) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            PacketsList list = List(window);
            Click(window, "EditPacketButton");
            PacketEditor editor = list.Editor!;
            if (!editor.HasSubmission)
            {
                Choose(window, "PacketSubmissionBox", editor.Submissions[1]);
                Click(window, "PacketEditorSave");
                Save(window);
                Click(window, "EditPacketButton");
            }

            TextBox box = window.Part<NumericUpDown>("PacketRoundBox").GetVisualDescendants().OfType<TextBox>().First();
            box.Focus(NavigationMethod.Tab);
            box.SelectAll();
            Dispatcher.UIThread.RunJobs();
            Keyboard.Type(window.Window, "14");
            window.Press(Key.S, RawInputModifiers.Control);
            window.WaitForSave();
            window.Settle();
            (bool, decimal?, string, string) result = (list.Editor is not null, list.Editor?.Round, window.Part<TextBlock>("PacketEditorUnfinished").Text ?? string.Empty, window.FocusedId);
            window.Press(Key.Enter);
            window.Settle();
            bool closed = list.Editor is null;
            Save(window);
            return (result.Item1, result.Item2, result.Item3, result.Item4, closed);
        });

        Assert.IsTrue(open, "Ctrl+S closed the editor and lost the round typed.");
        Assert.AreEqual(14m, round);
        Assert.AreEqual("Choose Save Changes to keep these changes, or Cancel.", line);
        Assert.AreEqual("Manuscript.Readiness.Packets.Editor", focused, "The keyboard did not go to the button that keeps it.");
        Assert.IsTrue(kept);
        Assert.AreEqual(14, ReadBack(paper.Id).SubmissionPackets.OrderByDescending(item => item.CreatedAtUtc).First().RevisionRoundNumber);
    }

    // Files dropped on the file list: the view reads their local paths, the
    // question window asks, Esc adds nothing, N links and Y marks a copy
    // that the page's Save makes. A double-click on a row edits it.
    [TestMethod]
    public void DroppedFilesAreAskedAboutAndADoubleClickEdits()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = PacketsSurfaces.WithPacket(session);
        string first = Write("dropped one.txt", "One.");
        string second = Write("dropped two.txt", "Two.");

        (string question, int cancelled, string[] rows, bool packetEditor, bool fileEditor) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            PacketsList list = List(window);
            int start = list.Files.Count;
            PacketsView view = window.View.GetVisualDescendants().OfType<PacketsView>().Single();
            Assert.IsTrue(DragDrop.GetAllowDrop(window.Part<Border>("PacketFileDropArea")), "Files cannot be dropped on the list.");
            Task none = view.DropAsync(Dropped(window, first));
            Window asked = window.WaitForQuestion() ?? throw new AssertFailedException("The drop did not ask.");
            string text = string.Join("|", asked.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).Where(found => !string.IsNullOrEmpty(found)));
            window.Answer(Key.Escape);
            int zero = list.Files.Count - start;
            Task linked = view.DropAsync(Dropped(window, first));
            window.Answer(Key.N);
            Task copied = view.DropAsync(Dropped(window, second));
            window.Answer(Key.Y);
            Assert.IsTrue(none.IsCompleted && linked.IsCompleted && copied.IsCompleted, "A drop did not end.");
            string[] lines = [.. list.Files.Select(row => row.Text).Where(line => line.Contains("dropped", StringComparison.Ordinal))];

            ListBoxItem file = Items(window.Part<ListBox>("PacketFileListBox")).First(item => item.IsSelected);
            file.BringIntoView();
            window.Settle();
            window.Click(file);
            window.Click(file);
            window.Settle();
            bool fileOpen = list.IsEditingFile;
            list.FileEditor?.CancelCommand.Execute(null);
            window.Settle();
            ListBoxItem packet = Items(window.Part<ListBox>("PacketListBox")).First(item => item.IsSelected);
            packet.BringIntoView();
            window.Settle();
            window.Click(packet);
            window.Click(packet);
            window.Settle();
            bool packetOpen = list.IsEditingPacket;
            list.Editor?.CancelCommand.Execute(null);
            window.Settle();
            Save(window);
            return (text, zero, lines, packetOpen, fileOpen);
        });

        Assert.Contains("How should PaperRoute handle the dropped file?", question);
        Assert.AreEqual(0, cancelled, "Esc added the dropped file.");
        CollectionAssert.AreEqual(
            new[] { "[No fingerprint]  Linked  •  Other  —  dropped one.txt", "[No fingerprint]  Managed (pending)  •  Other  —  dropped two.txt" },
            rows);
        Assert.IsTrue(fileEditor, "A double-click on a file did not edit it.");
        Assert.IsTrue(packetEditor, "A double-click on a packet did not edit it.");
        SubmissionPacketFile[] read = [.. ReadBack(paper.Id).SubmissionPackets.SelectMany(packet => packet.Files).Where(file => file.Label.StartsWith("dropped", StringComparison.Ordinal)).OrderBy(file => file.Label, StringComparer.Ordinal)];
        Assert.AreEqual(first, read[0].LocalFilePath);
        Assert.StartsWith(LibraryDirectory, read[1].LocalFilePath);
        Assert.AreEqual("Two.", File.ReadAllText(read[1].LocalFilePath));
    }

    // Submission Packets... under a version, clicked in the Versions
    // section, lands on the packets card with that version's packets and the
    // keyboard on them; Show all packets shows the rest.
    [TestMethod]
    public void AVersionsButtonLandsOnItsPackets()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = PacketsSurfaces.WithPacket(session);
        Guid version = paper.SubmissionPackets[0].ManuscriptVersionId;
        int linked = paper.SubmissionPackets.Count(packet => packet.ManuscriptVersionId == version);

        (string section, string scope, int rows, bool focused, bool inView, bool allThere, string scopeAfter) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            window.Go(new PageRequest(PageKey.Manuscript, paper.Id, VersionsSection.SectionKey));
            window.Settle();
            var versions = (VersionsSection)window.Page.SelectedSection!;
            versions.SelectedRow = versions.Rows.Single(row => row.Id == version);
            window.Settle();
            Click(window, "ShowPackets");
            window.Settle();
            string key = window.Page.SelectedSection?.Key ?? string.Empty;
            string text = window.Part<TextBlock>("PacketScopeText").Text ?? string.Empty;
            ListBox list = window.Part<ListBox>("PacketListBox");
            ScrollViewer pane = list.GetVisualAncestors().OfType<ScrollViewer>().First();
            double top = list.TranslatePoint(default, pane)?.Y ?? double.NaN;
            bool seen = top > -1 && top < pane.Viewport.Height;
            bool row = window.Focused is ListBoxItem;
            int count = Items(list).Count;
            bool all = Shown(window, "ShowAllPacketsButton");
            Click(window, "ShowAllPacketsButton");
            return (key, text, count, row, seen, all, window.Part<TextBlock>("PacketScopeText").Text ?? string.Empty);
        });

        Assert.AreEqual(ManuscriptSectionKeys.Readiness, section);
        Assert.AreEqual("Showing packets linked to this exact version.", scope);
        Assert.AreEqual(linked, rows);
        Assert.IsTrue(focused, "The keyboard is not on the packet's row.");
        Assert.IsTrue(inView, "The packets are not in view.");
        Assert.IsTrue(allThere);
        Assert.AreEqual("Showing all manuscript packets.", scopeAfter);
    }

    // A library that cannot be saved, a snapshot: every button that writes
    // is off and says why, and no file under the library is written.
    [TestMethod]
    public void ALibraryThatCannotBeSavedWritesNoFile()
    {
        using DiskLibrarySession session = PaperRoute.Desktop.Tests.Shell.ReadOnlyLibraries.Snapshot(_root);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Manuscript paper = PacketsSurfaces.WithPacket(session);
        IReadOnlyDictionary<string, string> before = FileState(_root);
        string[] writers = ["NewPacketButton", "EditPacketButton", "DeletePacketButton", "RecordSubmissionButton", "AddPacketFileButton", "EditPacketFileButton", "RemovePacketFileButton"];

        (string[] on, string[] silent, int rows) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            string[] enabled = [.. writers.Where(name => window.Part<Button>(name).IsEffectivelyEnabled)];
            string[] quiet = [.. writers.Where(name => window.Part<Button>(name) is { } button && (ToolTip.GetTip(button) as string != LibraryWrites.ReadOnlyLine || AutomationProperties.GetHelpText(button) != LibraryWrites.ReadOnlyLine))];
            PacketsList list = List(window);
            list.NewPacketCommand.Execute(null);
            list.AddFileCommand.Execute(null);
            Assert.IsFalse(list.IsEditing, "An editor opened on a library that cannot be saved.");
            return (enabled, quiet, list.Rows.Count);
        });

        Assert.IsEmpty(on, "On over a library that cannot be saved: " + string.Join(", ", on));
        Assert.IsEmpty(silent, "Off without saying why: " + string.Join(", ", silent));
        Assert.HasCount(rows, paper.SubmissionPackets);
        Assert.IsEmpty(Changed(before, FileState(_root)));
    }

    // In 1.0 the fifth file of a packet sat half under the list's own
    // horizontal scroll bar (issue 334). Here the list is as tall as its
    // files and has no bar of its own, and the last row comes whole into view.
    [TestMethod]
    public void TheLastOfAPacketsFilesIsShownWhole()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = PacketsSurfaces.WithPacket(session);
        string[] problems = Headless.Run(() =>
        {
            var found = new List<string>();
            using PageWindow window = Show(session, paper, ThemeVariant.Dark, 960, 680);
            window.Page.Copy.Edit(working =>
            {
                List<SubmissionPacketFile> files = working.SubmissionPackets[0].Files;
                while (files.Count < 8)
                {
                    files.Add(new SubmissionPacketFile { Label = $"File {files.Count + 1}, with a long label that says what it shows and which paragraph of the instructions to authors asks for it" });
                }
            });
            window.Settle();
            ListBox list = window.Part<ListBox>("PacketFileListBox");
            Assert.AreEqual(8, list.ItemCount);
            list.BringIntoView();
            window.Settle();
            list.ScrollIntoView(7);
            window.Settle();
            var last = (ListBoxItem)list.ContainerFromIndex(7)!;
            last.BringIntoView();
            window.Settle();
            foreach (ScrollViewer scroller in list.GetVisualDescendants().OfType<ScrollViewer>().Take(1).Concat(list.GetVisualAncestors().OfType<ScrollViewer>()))
            {
                double top = last.TranslatePoint(default, scroller)!.Value.Y;
                if (top < -0.5 || top + last.Bounds.Height > scroller.Viewport.Height + 0.5)
                {
                    found.Add($"The last row is at {top:0.#} to {top + last.Bounds.Height:0.#} of {scroller.Viewport.Height:0.#}.");
                }

                if (scroller.Extent.Width > scroller.Viewport.Width + 0.5)
                {
                    found.Add($"A scroller around the rows scrolls sideways: {scroller.Extent.Width:0.#} of {scroller.Viewport.Width:0.#}.");
                }
            }

            ScrollViewer own = list.GetVisualDescendants().OfType<ScrollViewer>().First();
            if (own.Extent.Height > own.Viewport.Height + 0.5)
            {
                found.Add($"The list hides rows: {own.Extent.Height:0.#} of {own.Viewport.Height:0.#}.");
            }

            return found.ToArray();
        });

        Assert.IsEmpty(problems, string.Join(" ", problems));
    }

    // At the window's first size and its smallest: the rows wrap inside
    // their lists, and an editor opened by keyboard shows its first field
    // (and its buttons, where there is room) and, once Save stops on it, its
    // button.
    [TestMethod]
    [DataRow(1280, 800, DisplayName = "ThePacketsFitAt1280x800")]
    [DataRow(960, 680, DisplayName = "ThePacketsFitAt960x680")]
    public void ThePacketsFitTheWindow(int width, int height)
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = PacketsSurfaces.WithPacket(session);

        string[] problems = Headless.Run(() =>
        {
            var found = new List<string>();
            using PageWindow window = Show(session, paper, ThemeVariant.Light, width, height);
            window.Page.Copy.Edit(working =>
            {
                SubmissionPacket packet = working.SubmissionPackets[0];
                packet.Label = "A packet with a long name that says which round of which journal it was made for, who prepared it and when it has to be sent to the editor";
                packet.Files[0].Label = "A file with a long label that says what it shows, which program made it, and which paragraph of the instructions to authors asks for it";
            });
            window.Settle();
            foreach (string name in new[] { "PacketListBox", "PacketFileListBox" })
            {
                ListBox list = window.Part<ListBox>(name);
                list.BringIntoView();
                window.Settle();
                foreach (TextBlock line in Items(list).SelectMany(item => item.GetVisualDescendants().OfType<TextBlock>()))
                {
                    double end = line.TranslatePoint(new Point(line.Bounds.Width, 0), list)?.X ?? double.PositiveInfinity;
                    if (end > list.Bounds.Width + 0.5 || line.TextLayout.Width > line.Bounds.Width + 0.5)
                    {
                        found.Add($"\"{line.Text}\" reaches past {name}.");
                    }
                }
            }

            Picture(window, $"packets-{width}x{height}");
            foreach ((string open, string field, string save) in new[] { ("EditPacketButton", "PacketNameBox", "PacketEditorSave"), ("EditPacketFileButton", "PacketFileRoleBox", "PacketFileEditorSave") })
            {
                Use(window, open, Key.Enter);
                CheckInView(window, field, found);
                if (height >= 800)
                {
                    CheckInView(window, save, found);
                }

                List(window).Editor?.Notes = "Typed.";
                List(window).FileEditor?.Notes = "Typed.";
                window.Press(Key.S, RawInputModifiers.Control);
                window.WaitForSave();
                window.Settle();
                CheckInView(window, save, found);
                window.Press(Key.Escape);
                window.Settle();
            }

            return found.ToArray();
        });

        Assert.IsEmpty(problems, string.Join(" ", problems));
    }

    // In the smallest window the line that says why nothing was done is in
    // view: Remove's beside the files, Delete's over the packets.
    [TestMethod]
    public void TheLineOfARefusalIsInView()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = PacketsSurfaces.WithPacket(session);

        string[] problems = Headless.Run(() =>
        {
            var found = new List<string>();
            using PageWindow window = Show(session, paper, ThemeVariant.Light, 960, 680);
            window.Page.Copy.Edit(working =>
            {
                SubmissionPacket packet = working.SubmissionPackets[0];
                foreach (SubmissionPacketFile file in packet.Files)
                {
                    file.StorageMode = SubmissionPacketFileStorageMode.ManagedCopy;
                    file.LocalFilePath = Path.Combine(OwnFolder(working.Id, packet.Id, file.Id), "copy_1a2b3c4d.txt");
                }

                working.Versions[^1].LocalFilePath = List(window).SelectedFile is { } shown ? packet.Files.Single(file => file.Id == shown.Id).LocalFilePath : string.Empty;
            });
            foreach ((string button, string line) in new[] { ("RemovePacketFileButton", "PacketFilesMessage"), ("DeletePacketButton", "PacketsMessage"), ("RemovePacketFileButton", "PacketFilesMessage") })
            {
                Click(window, button);
                window.Settle();
                if (!Shown(window, line))
                {
                    found.Add($"{button} said nothing in {line}.");
                    continue;
                }

                CheckInView(window, line, found);
                CheckInView(window, button, found);
            }

            if (Shown(window, "PacketsMessage"))
            {
                found.Add("Both lines are shown.");
            }

            return found.ToArray();
        });

        Assert.IsEmpty(problems, string.Join(" ", problems));
    }

    private static void CheckInView(PageWindow window, string name, List<string> found)
    {
        Control part = window.Part<Control>(name);
        ScrollViewer pane = part.GetVisualAncestors().OfType<ScrollViewer>().First();
        double top = part.TranslatePoint(default, pane)?.Y ?? double.NaN;
        if (!(top >= -0.5 && top + part.Bounds.Height <= pane.Viewport.Height + 0.5))
        {
            found.Add($"{name} is at {top:0} to {top + part.Bounds.Height:0} in {pane.Viewport.Height:0}.");
        }
    }

    private static PacketsList List(PageWindow window) => window.Page.Sections.OfType<ReadinessSection>().Single().Packets;

    private static SubmissionPacketFile Working(PageWindow window, string label) =>
        window.Page.Copy.Working.SubmissionPackets.SelectMany(packet => packet.Files).Single(file => file.Label == label);

    // Add File... with Copy to PaperRoute Library and the picker's file.
    private static void AddCopy(PageWindow window)
    {
        Click(window, "AddPacketFileButton");
        Choose(window, "PacketFileStorageBox", PacketTexts.Storages[2]);
        Click(window, "PacketFileBrowse");
        Click(window, "PacketFileEditorSave");
        Assert.IsFalse(List(window).IsEditingFile, "Add File kept no file: " + List(window).FileEditor?.FileProblem);
    }

    private static void Save(PageWindow window)
    {
        window.Click(window.Part<Button>("Save"));
        window.WaitForSave();
        window.Settle();
        Assert.IsFalse(window.Page.HasUnsavedWork, "The save left the page unsaved: " + string.Join(" ", window.Page.Problems.Select(problem => problem.Message)));
    }

    private static void Choose(PageWindow window, string box, object choice)
    {
        window.Part<ComboBox>(box).SelectedItem = choice;
        Dispatcher.UIThread.RunJobs();
    }

    // The control scrolled into the window, then clicked as a person does.
    private static void Click(PageWindow window, string name)
    {
        Button button = window.Part<Button>(name);
        window.Settle();
        button.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        window.Click(button);
        Dispatcher.UIThread.RunJobs();
    }

    // The button given the keyboard, then the key.
    private static void Use(PageWindow window, string button, Key key)
    {
        window.Part<Button>(button).Focus(NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();
        window.Press(key);
        window.Settle();
    }

    private void Picture(PageWindow window, string name)
    {
        Easing.WaitUntilSteady(window.Window);
        Pictures.Save(window.Window, "page-manuscript-" + name, TestContext);
    }

    private static bool Shown(PageWindow window, string name) =>
        window.View.GetVisualDescendants().OfType<Control>().Any(control => control.Name == name && control.IsEffectivelyVisible);

    // The list's rows in the list's order, whatever order they were drawn in.
    private static List<ListBoxItem> Items(ListBox list) =>
        [.. Enumerable.Range(0, list.ItemCount).Select(index => list.ContainerFromIndex(index)).OfType<ListBoxItem>()];

    private static PageWindow Show(ILibrarySession session, Manuscript paper, ThemeVariant? variant = null, double width = 1280, double height = 800)
    {
        PageWindow window = PageWindow.Show(session, variant: variant, width: width, height: height);
        window.Go(new PageRequest(PageKey.Manuscript, paper.Id, ReadinessSection.SectionKey));
        window.Settle();
        return window;
    }

    // What a drag of the file carries, made by the window's own storage.
    private static DataTransfer Dropped(PageWindow window, string path)
    {
        IStorageFile file = window.Window.StorageProvider.TryGetFileFromPathAsync(path).GetAwaiter().GetResult()
            ?? throw new AssertFailedException("The window's storage gave no file for the path.");
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateFile(file));
        return data;
    }

    // A file of the test's own, outside the library's folders.
    private string Write(string name, string text)
    {
        string folder = Path.Combine(_root, "my files");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name);
        File.WriteAllText(path, text);
        return path;
    }

    private string OwnFolder(Guid manuscript, Guid packet, Guid file) =>
        Path.Combine(LibraryDirectory, manuscript.ToString("N"), "packets", packet.ToString("N"), file.ToString("N"));

    private string Relative(string path) => Path.GetRelativePath(LibraryDirectory, path).Replace(Path.DirectorySeparatorChar, '/');

    private string[] Removed(string pattern)
    {
        string removed = Path.Combine(LibraryDirectory, "removed");
        return Directory.Exists(removed) ? Directory.GetFiles(removed, pattern, SearchOption.AllDirectories) : [];
    }

    private static DiskLibrarySession Open(string root) =>
        new(Path.Combine(root, "data"), Path.Combine(root, "library"), root, LibraryKind.Example, LargeLibraryFixture.Today);

    private DiskLibrarySession OpenExample()
    {
        LargeLibraryFixture.WriteExample(_root);
        Directory.CreateDirectory(LibraryDirectory);
        DiskLibrarySession session = Open(_root);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    // The record as a new session reads it from the disk.
    private Manuscript ReadBack(Guid id)
    {
        using DiskLibrarySession again = Open(_root);
        again.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return again.Manuscripts.Single(manuscript => manuscript.Id == id);
    }

    // The window's dialogs with this test's picker: the question window
    // stays the window's own, and the picker gives the file set.
    private sealed class Pickers(IWindowDialogs window) : IWindowDialogs
    {
        public string? File { get; set; }

        public Task<int> AskAsync(WindowQuestion question) => window.AskAsync(question);

        public Task<string?> ChoosePacketFileAsync() => Task.FromResult(File);

        // The export's save picker.
        public string? Target { get; set; }

        public List<string> Suggested { get; } = [];

        public Task<string?> ChoosePacketExportFileAsync(string suggestedName)
        {
            Suggested.Add(suggestedName);
            return Task.FromResult(Target);
        }
    }
}
