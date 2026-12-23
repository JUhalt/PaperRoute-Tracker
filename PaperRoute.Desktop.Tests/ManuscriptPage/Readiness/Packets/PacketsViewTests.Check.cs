using System.IO.Compression;
using System.Text;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.ManuscriptPage.Authors;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using static PaperRoute.Desktop.Tests.LibrarySaveTests;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Readiness.Packets;

// Build 13 (#428, PACKETCHECK) in the window, over the example library on
// the disk: the integrity bar and the export panel, their parts and names in
// both themes; a fingerprint recorded, saved and read back, and the file
// then changed and checked; Stop by keyboard; a packet exported and its .zip
// read back; and an export stopped by leaving the page.
public sealed partial class PacketsViewTests
{
    private static readonly string[] ExportParts =
        ["PacketExportHeading", "PacketExportIntro", "PacketExportBlinded", "PackageNameBox", "PacketExportFiles", "PacketExportNotes", "PacketExportDetails", "IncludeAuthorsBox", "IncludeAbstractBox", "PacketExportCancel", "PacketExportSave"];

    // Record Fingerprint by pointer, the page's Save, and the fields read
    // back from the disk by a new session; the file changed by one byte and
    // checked says Changed in its row, its details and the summary; and
    // neither the check nor the recording touches a file. The same when the
    // fingerprint is recorded before the save that makes the Library copy:
    // it goes with the file into the Library.
    [TestMethod]
    [DataRow(true, DisplayName = "ARecordedFingerprintIsReadBackAndAChangeIsSeen")]
    [DataRow(false, DisplayName = "AFingerprintOfACopyNotMadeYetIsKept")]
    public void ARecordedFingerprintIsReadBackAndAChangeIsSeen(bool savesFirst)
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = PacketsSurfaces.WithPacket(session);
        string file = Write("figure 1.txt", "A figure.");

        (string before, string recorded, string summary, string row, string details, string focus, string[] touched) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            window.Board.Shell.WindowDialogs = new Pickers(window.Board.Shell.WindowDialogs!) { File = file };
            AddCopy(window);
            if (savesFirst)
            {
                Save(window);
            }

            string first = window.Part<Button>("RecordFingerprintButton").Content as string ?? string.Empty;
            Click(window, "RecordFingerprintButton");
            WaitUntilRead(window);
            string second = window.Part<Button>("RecordFingerprintButton").Content as string ?? string.Empty;
            Save(window);
            string copy = Working(window, "figure 1.txt").LocalFilePath;
            Assert.AreNotEqual(file, copy, "The save made no Library copy.");

            File.WriteAllText(copy, "A figurE.");
            IReadOnlyDictionary<string, string> disk = FileState(_root);
            Click(window, "CheckFilesButton");
            WaitUntilRead(window);
            return (first, second, window.Part<TextBlock>("PacketIntegritySummary").Text ?? string.Empty, List(window).SelectedFile?.Text ?? string.Empty,
                window.Part<SelectableTextBlock>("PacketFileDetails").Text ?? string.Empty, window.FocusedId, Changed(disk, FileState(_root)));
        });

        Assert.AreEqual(("Record Fingerprint", "Replace Fingerprint..."), (before, recorded));
        SubmissionPacketFile read = ReadBack(paper.Id).SubmissionPackets.SelectMany(packet => packet.Files).Single(item => item.StorageMode == SubmissionPacketFileStorageMode.ManagedCopy);
        Assert.AreEqual(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes("A figure."))).ToLowerInvariant(), read.Sha256);
        Assert.AreEqual(9L, read.FileSizeBytes);
        Assert.IsNotNull(read.HashComputedAtUtc);
        Assert.IsNotNull(read.LastWriteTimeUtc);
        Assert.AreEqual("Last observation: 4 metadata only · 1 changed", summary);
        StringAssert.StartsWith(row, "[Changed]");
        StringAssert.Contains(details, "Changed: the file contents differ from the recorded fingerprint.");
        Assert.AreEqual("Manuscript.Packets.CheckFiles", focus, "The keyboard was lost with Stop.");
        Assert.IsEmpty(touched, "A check changed a file.");
    }

    // Check Files with the keyboard: Stop takes it while a file is read,
    // Space stops, the line says so and the keyboard is back on Check Files.
    [TestMethod]
    public void ACheckIsStoppedWithTheKeyboard()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = PacketsSurfaces.WithPacket(session);

        (string during, string reading, bool lists, string message, string after, bool stop) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            using var held = new HeldReading(List(window));
            Use(window, "CheckFilesButton", Key.Space);
            held.WaitUntilReading();
            window.Settle();
            string stopId = window.FocusedId;
            string text = window.Part<TextBlock>("PacketIntegritySummary").Text ?? string.Empty;
            bool on = window.Part<ListBox>("PacketFileListBox").IsEffectivelyEnabled || window.Part<ListBox>("PacketListBox").IsEffectivelyEnabled;
            window.Press(Key.Space);
            held.LetGo();
            WaitUntilRead(window);
            return (stopId, text, on, window.Part<TextBlock>("PacketFilesMessage").Text ?? string.Empty, window.FocusedId, Shown(window, "StopCheckingButton"));
        });

        Assert.AreEqual("Manuscript.Packets.StopChecking", during);
        Assert.AreEqual("Checking files locally... 1 of 4", reading);
        Assert.IsFalse(lists, "A list was on while files were read.");
        Assert.AreEqual("The check was stopped. Nothing was changed.", message);
        Assert.AreEqual("Manuscript.Packets.CheckFiles", after);
        Assert.IsFalse(stop, "Stop stayed.");
    }

    // The export panel in both themes: every part of 1.0.x's window, each
    // file's three controls named for a screen reader with whose they are,
    // the keyboard on the package's name, and Esc back to Export Packet....
    [TestMethod]
    [DataRow("Light", DisplayName = "TheExportPanelShowsItsPartsInLight")]
    [DataRow("Dark", DisplayName = "TheExportPanelShowsItsPartsInDark")]
    public void TheExportPanelShowsItsParts(string theme)
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = PacketsSurfaces.WithPacket(session);
        string file = Write("figure 1.txt", "A figure.");

        (string[] parts, string opened, string[] names, bool files, string closed, bool shut) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper, theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
            window.Board.Shell.WindowDialogs = new Pickers(window.Board.Shell.WindowDialogs!) { File = file };
            AddCopy(window);
            Click(window, "CheckFilesButton");
            WaitUntilRead(window);
            Picture(window, "packet-checked-" + theme.ToLowerInvariant());
            Click(window, "ExportPacketButton");
            WaitUntilRead(window);
            string[] shown = [.. ExportParts.Where(name => Shown(window, name))];
            string focus = window.FocusedId;
            string[] spoken = [.. window.Part<ItemsControl>("PacketExportFiles").GetVisualDescendants().OfType<Control>()
                .Where(control => control is CheckBox or TextBox).Select(control => AutomationProperties.GetName(control) ?? string.Empty)];
            bool beside = Shown(window, "PacketFileListBox");
            Picture(window, "packet-export-" + theme.ToLowerInvariant());
            window.Part<Button>("PacketExportSave").BringIntoView();
            window.Settle();
            Picture(window, "packet-export-end-" + theme.ToLowerInvariant());
            window.Press(Key.Escape);
            window.Settle();
            return (shown, focus, spoken, beside, window.FocusedId, List(window).Export is null);
        });

        CollectionAssert.AreEqual(ExportParts, parts, "The export panel lacks a part of 1.0.x's window.");
        Assert.AreEqual("Manuscript.Packets.Export.PackageName", opened);
        Assert.HasCount(15, names);
        Assert.HasCount(15, names.Distinct().ToArray(), string.Join(" | ", names));
        Assert.IsTrue(names.All(name => name.StartsWith("Include, ", StringComparison.Ordinal) || name.StartsWith("Name in package, ", StringComparison.Ordinal) || name.StartsWith("Label, ", StringComparison.Ordinal)), string.Join(" | ", names));
        Assert.IsFalse(files, "The files stayed beside the panel.");
        Assert.IsTrue(shut, "Esc did not close the panel.");
        Assert.AreEqual("Manuscript.Packets.ExportPacket", closed);
    }

    // A packet exported from the window: a name typed and ended with Enter,
    // which exports nothing; Export... with the picker's path; the .zip read
    // back from the disk; the line with where it went; the library as it was.
    [TestMethod]
    public void APacketIsExportedAndReadBack()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = PacketsSurfaces.WithPacket(session);
        string file = Write("figure 1.txt", "A figure.");
        string target = Path.Combine(_root, "my files", "package.zip");
        IReadOnlyDictionary<string, string> library = FileState(LibraryDirectory);

        (string name, bool early, string status, string focus, string[] touched, List<string> suggested) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            var pickers = new Pickers(window.Board.Shell.WindowDialogs!) { File = file, Target = target };
            window.Board.Shell.WindowDialogs = pickers;
            AddLinkedFigure(window);
            Save(window);
            IReadOnlyDictionary<string, string> disk = FileState(_root);
            Click(window, "ExportPacketButton");
            WaitUntilRead(window);
            TextBox box = window.Part<ItemsControl>("PacketExportFiles").GetVisualDescendants().OfType<TextBox>().Single(item => item.Classes.Contains("packet-name") && item.IsEffectivelyEnabled);
            box.Focus(NavigationMethod.Tab);
            box.Text = "Figure: one";
            window.Press(Key.Enter);
            window.Settle();
            string cleaned = box.Text ?? string.Empty;
            bool written = File.Exists(target);
            Click(window, "PacketExportSave");
            WaitUntilRead(window);
            return (cleaned, written, window.Part<TextBlock>("PacketExportStatus").Text ?? string.Empty, window.FocusedId, Changed(disk, FileState(_root)), pickers.Suggested);
        });

        Assert.AreEqual("Figure_ one.txt", name);
        Assert.IsFalse(early, "Enter in a name exported.");
        Assert.AreEqual("Exported 1 file to package.zip." + Environment.NewLine + target, status);
        Assert.AreEqual("Manuscript.Packets.Export.Export", focus);
        Assert.HasCount(1, suggested);
        CollectionAssert.AreEqual(new[] { Path.GetFileName(target) }, touched.Select(path => Path.GetFileName(path)).ToArray(), "The export changed other files: " + string.Join(", ", touched));
        Assert.IsEmpty(Changed(library, FileState(LibraryDirectory)));
        using ZipArchive archive = ZipFile.OpenRead(target);
        CollectionAssert.AreEquivalent(new[] { "files/Figure_ one.txt", "manifest-sha256.txt", "ro-crate-metadata.json", "ro-crate-preview.html" }, archive.Entries.Select(entry => entry.FullName).ToArray());
        using var reader = new StreamReader(archive.GetEntry("files/Figure_ one.txt")!.Open());
        Assert.AreEqual("A figure.", reader.ReadToEnd());
    }

    // Leaving the page for another while an export runs stops it before the
    // other page is shown, and nothing is left where it was written.
    [TestMethod]
    public void LeavingThePageStopsAnExport()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = PacketsSurfaces.WithPacket(session);
        string file = Write("figure 1.txt", "A figure.");
        string target = Path.Combine(_root, "my files", "package.zip");

        (bool left, bool working, string[] touched) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            window.Board.Shell.WindowDialogs = new Pickers(window.Board.Shell.WindowDialogs!) { File = file, Target = target };
            AddLinkedFigure(window);
            Save(window);
            Click(window, "ExportPacketButton");
            WaitUntilRead(window);
            PacketsList list = List(window);
            IReadOnlyDictionary<string, string> disk = FileState(_root);
            using var held = new HeldReading(list);
            Click(window, "PacketExportSave");
            held.WaitUntilReading();
            window.Settle();
            Task<bool> leaving = window.Board.Shell.Navigator.GoAsync(PageRequest.ForPage(PageKey.Journals));
            held.LetGo();
            Assert.IsTrue(BoardWindow.WaitFor(() => leaving.IsCompleted, PageWindow.Limit), "Leaving did not end.");
            return (leaving.Result, list.IsWorking, Changed(disk, FileState(_root)));
        });

        Assert.IsTrue(left);
        Assert.IsFalse(working, "The page was left with the export running.");
        Assert.IsEmpty(touched, "The stopped export left a file.");
    }

    // Add File... as a linked figure.
    private static void AddLinkedFigure(PageWindow window)
    {
        Click(window, "AddPacketFileButton");
        Choose(window, "PacketFileRoleBox", PacketTexts.Roles.Single(choice => choice.Role == SubmissionPacketFileRole.Figure));
        Choose(window, "PacketFileStorageBox", PacketTexts.Storages[1]);
        Click(window, "PacketFileBrowse");
        Click(window, "PacketFileEditorSave");
        Assert.IsFalse(List(window).IsEditingFile, "Add File kept no file: " + List(window).FileEditor?.FileProblem);
    }

    private static void WaitUntilRead(PageWindow window)
    {
        Assert.IsTrue(BoardWindow.WaitFor(() => !List(window).IsWorking, PageWindow.Limit), "The packet's files were not read in time.");
        window.Settle();
    }
}
