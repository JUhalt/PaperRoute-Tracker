using System.IO.Compression;
using System.Text;
using System.Text.Json;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.ManuscriptPage.Authors;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Readiness.Packets;

// Build 13 (#428, PACKETCHECK) with no window: Export Packet.... The panel's
// rows, notes and details in 1.0.x's words; a package read back and held
// against what the core's own export tests expect of one
// (PacketExportTests.vb): the files byte for byte, the checksum list, the
// summary page's list of what was left out, and the crate; names that clash
// or no system allows; an anonymized packet, hidden information and its
// acknowledgment; the refusals; a stop and a failure that leave nothing; and
// Save, Discard, leaving, read-only and busy. The record, the packet's files
// and what the target folder held are as they were after each.
public sealed partial class PacketsListTests
{
    // Linked, copied and metadata-only files: the panel's rows and the
    // package made from them.
    [TestMethod]
    public async Task AnExportHoldsTheFilesTheirChecksumsAndWhatWasLeftOut()
    {
        Manuscript paper = PaperToExport(out SubmissionPacket packet);
        string target = Target("package.zip");
        var dialogs = new ScriptedDialogs { Target = target };
        Page page = await Page.Open(paper, dialogs);
        string before = Snapshot(page.Working);
        Dictionary<string, string> disk = Contents();

        PacketExportPanel panel = await OpenExport(page);
        Assert.IsFalse(page.List.ShowsFiles, "The files stayed beside the panel.");
        Assert.AreEqual("A Study of Tests", FirstLine(panel.Details, "Title: "));
        Assert.AreEqual("Journal of Tests", FirstLine(panel.Details, "Journal: "));
        CollectionAssert.IsSubsetOf(new[] { PacketExportService.RightsLine, "The package's date is the day it is exported." }, panel.Details.Split(Line));
        PacketExportItem main = Item(panel, "Manuscript");
        Assert.AreEqual((true, "main text.txt", "main text.txt", "Fingerprint: Unchanged"), (main.IsIncluded, main.Name, main.Label, main.FingerprintText));
        Assert.AreEqual("Size: 14 bytes", main.SizeText);
        PacketExportItem letter = Item(panel, "Cover letter");
        Assert.IsFalse(letter.IsIncluded, "The cover letter starts in the package.");
        PacketExportItem metadata = Item(panel, "Reporting checklist");
        Assert.AreEqual((false, false, "No file", "Size: —", "Fingerprint: No file", "Hidden information: —"), (metadata.IsIncluded, metadata.CanEdit, metadata.Name, metadata.SizeText, metadata.FingerprintText, metadata.HiddenText));
        CollectionAssert.AreEqual(
            new[] { "cover letter.txt starts unchecked: it can name the editor or suggested reviewers.", "Reporting checklist has no file. The package lists it by role only." },
            panel.Notes.Split(Line).Where(line => line.Contains("starts unchecked", StringComparison.Ordinal) || line.Contains("has no file", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToArray().OrderBy(line => line.StartsWith("Rep", StringComparison.Ordinal)).ToArray());
        Assert.AreEqual(string.Empty, panel.Status);

        await panel.ExportCommand.ExecuteAsync(null);

        Assert.AreEqual("Exported 2 files to package.zip." + Line + target, panel.Status);
        Assert.IsTrue(panel.IsStatusDone);
        Assert.IsTrue(page.List.IsExporting, "The panel closed.");
        Assert.HasCount(1, dialogs.Suggested);
        Assert.IsTrue(dialogs.Suggested[0].EndsWith(".zip", StringComparison.Ordinal), dialogs.Suggested[0]);
        CollectionAssert.AreEquivalent(new[] { "files/main text.txt", "files/figure.txt", "manifest-sha256.txt", "ro-crate-metadata.json", "ro-crate-preview.html" }, Entries(target));
        CollectionAssert.AreEqual(File.ReadAllBytes(packet.Files[0].LocalFilePath), Entry(target, "files/main text.txt"));
        CollectionAssert.AreEqual(File.ReadAllBytes(packet.Files[1].LocalFilePath), Entry(target, "files/figure.txt"));
        string[] manifest = Text(target, "manifest-sha256.txt").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        CollectionAssert.AreEquivalent(new[] { ShaOf(packet.Files[0].LocalFilePath) + "  files/main text.txt", ShaOf(packet.Files[1].LocalFilePath) + "  files/figure.txt" }, manifest);
        string html = Text(target, "ro-crate-preview.html");
        StringAssert.Contains(html, "<li>Cover letter: left out of this package</li>");
        StringAssert.Contains(html, "<li>Reporting checklist: no file: recorded in PaperRoute only</li>");
        using (JsonDocument crate = JsonDocument.Parse(Entry(target, "ro-crate-metadata.json")))
        {
            string[] ids = [.. crate.RootElement.GetProperty("@graph").EnumerateArray().Select(node => node.GetProperty("@id").GetString()!)];
            CollectionAssert.IsSubsetOf(new[] { "ro-crate-metadata.json", "./", "files/main%20text.txt", "files/figure.txt" }, ids);
        }

        Assert.AreEqual(before, Snapshot(page.Working), "The export changed the record.");
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        disk[Path.GetRelativePath(_root, target)] = Convert.ToHexString(File.ReadAllBytes(target));
        CollectionAssert.AreEquivalent(disk, Contents(), "The export left or changed another file.");
    }

    // The name and label of a file are the person's: cleaned for every
    // system, numbered when two are the same but for case, and shown so once
    // the edit ends; a file left out frees its name; Esc takes typing back.
    [TestMethod]
    public async Task NamesAreCleanedAndNumberedAndChoicesReachThePackage()
    {
        string target = Target("named.zip");
        var dialogs = new ScriptedDialogs { Target = target };
        Page page = await Page.Open(PaperToExport(out _), dialogs);
        PacketExportPanel panel = await OpenExport(page);
        PacketExportItem main = Item(panel, "Manuscript");
        PacketExportItem figure = Item(panel, "Figure");

        main.Name = "Study: a/b?.txt";
        Assert.AreEqual("Study: a/b?.txt", main.Name, "The name changed under the typing.");
        main.EndEdit();
        Assert.AreEqual("b_.txt", main.Name);
        figure.Name = "B_.TXT";
        figure.EndEdit();
        Assert.AreEqual("B_ (2).TXT", figure.Name);
        main.IsIncluded = false;
        Assert.AreEqual("B_.TXT", figure.Name);
        main.IsIncluded = true;
        main.Name = "typed";
        main.CancelEdit();
        Assert.AreEqual("b_.txt", main.Name);
        figure.Label = "  The figure  ";
        figure.EndEdit();
        Assert.AreEqual("The figure", figure.Label);
        Item(panel, "Cover letter").IsIncluded = true;
        panel.PackageName = "Round 2: to J/Tests?";
        panel.IncludesAuthors = false;
        panel.IncludesAbstract = false;

        await panel.ExportCommand.ExecuteAsync(null);

        Assert.AreEqual("Round 2_ to J_Tests_.zip", dialogs.Suggested.Single());
        CollectionAssert.IsSubsetOf(new[] { "files/b_.txt", "files/B_ (2).TXT", "files/cover letter.txt" }, Entries(target));
        string html = Text(target, "ro-crate-preview.html");
        StringAssert.Contains(html, "The figure");
        StringAssert.Contains(html, "Round 2: to J/Tests?");
        StringAssert.StartsWith(panel.Status, "Exported 3 files to named.zip.");
    }

    // An anonymized packet: its note, no authors and no way to add them.
    // Hidden information needs its acknowledgment, which a file that joins
    // the package takes back, and a person's name in the anonymized
    // manuscript is warned of by name.
    [TestMethod]
    public async Task HiddenInformationIsAcknowledgedBeforeTheExport()
    {
        Manuscript paper = PaperToExport(out SubmissionPacket packet);
        packet.Files[0].Role = SubmissionPacketFileRole.BlindedManuscript;
        packet.Files[0].LocalFilePath = Path.Combine(_root, "main.docx");
        packet.Files[0].OriginalFileName = "main.docx";
        packet.Files[0].Sha256 = string.Empty;
        WriteDocx(packet.Files[0].LocalFilePath, "Josiah Carberry");
        string title = Path.Combine(_root, "letter.docx");
        WriteDocx(title, "Someone Else");
        packet.Files[2].LocalFilePath = title;
        packet.Files[2].OriginalFileName = "letter.docx";
        packet.Files[2].Sha256 = string.Empty;
        Page page = await Page.Open(paper, new ScriptedDialogs { Target = Target("blind.zip") });
        PacketExportPanel panel = await OpenExport(page);

        Assert.IsTrue(panel.IsBlinded);
        Assert.IsFalse(panel.CanIncludeAuthors);
        panel.IncludesAuthors = true;
        Assert.IsFalse(panel.IncludesAuthors);
        StringAssert.StartsWith(panel.StrongWarning, "The anonymized manuscript's hidden information names a person (");
        StringAssert.Contains(panel.StrongWarning, "Josiah Carberry");
        Assert.IsTrue(Item(panel, "Blinded manuscript").HasFindings);
        Assert.IsTrue(panel.NeedsAcknowledgment);
        Assert.IsFalse(panel.ExportCommand.CanExecute(null), "Export is on before the acknowledgment.");
        panel.IsAcknowledged = true;
        Assert.IsTrue(panel.ExportCommand.CanExecute(null));
        Item(panel, "Cover letter").IsIncluded = true;
        Assert.IsFalse(panel.IsAcknowledged, "A file with hidden information joined and the tick stayed.");
        Assert.IsFalse(panel.ExportCommand.CanExecute(null));
        Item(panel, "Cover letter").IsIncluded = false;
        Item(panel, "Blinded manuscript").IsIncluded = false;
        Assert.IsFalse(panel.NeedsAcknowledgment);
        Assert.IsFalse(panel.HasStrongWarning);
        Assert.IsTrue(panel.ExportCommand.CanExecute(null));
        Item(panel, "Figure").IsIncluded = false;
        Assert.IsFalse(panel.ExportCommand.CanExecute(null), "Export is on with no file in it.");
    }

    // A missing file and a folder in a file's place can't go in; a changed
    // one starts out and may be put in. A file kept that the look inside
    // knows nothing of is named.
    [TestMethod]
    public async Task MissingAndChangedFilesAreSaid()
    {
        Manuscript paper = PaperWithFiles(out SubmissionPacket packet);
        Write("readings.xyz", "1 2 3");
        packet.Files.Add(Linked("readings.xyz", string.Empty));
        Page page = await Page.Open(paper, new ScriptedDialogs());
        Write("changed.txt", "contenT of changed");
        File.Delete(Path.Combine(_root, "removed.txt"));
        PacketExportPanel panel = await OpenExport(page);
        PacketExportItem removed = panel.Files.Single(file => file.Label == "removed.txt");
        Assert.AreEqual((false, false, true, "Fingerprint: Missing"), (removed.IsIncluded, removed.CanEdit, removed.IsLost, removed.FingerprintText));
        PacketExportItem changed = panel.Files.Single(file => file.Label == "changed.txt");
        Assert.AreEqual((false, true, true, "Fingerprint: Changed since recorded"), (changed.IsIncluded, changed.CanEdit, changed.HasChanged, changed.FingerprintText));
        string[] notes = panel.Notes.Split(Line);
        CollectionAssert.Contains(notes, "removed.txt can't be included: the file wasn't found.");
        CollectionAssert.Contains(notes, "changed.txt starts unchecked: it changed since its fingerprint was recorded.");
        Assert.IsTrue(notes.Any(line => line.StartsWith("PaperRoute couldn't look inside these files, which may still hold hidden information. ", StringComparison.Ordinal)
            && line.Contains("readings.xyz: not checked", StringComparison.Ordinal)), panel.Notes);
    }

    // A file that goes or changes between the check and the export: nothing
    // is written, a .zip that was there stays, the core's sentence is shown
    // and the files are read again.
    [TestMethod]
    [DataRow(true, DisplayName = "AFileGoneAfterTheCheckStopsTheExport")]
    [DataRow(false, DisplayName = "AFileChangedAfterTheCheckStopsTheExport")]
    public async Task AnExportThatFailsLeavesNothing(bool gone)
    {
        string target = Target("kept.zip");
        File.WriteAllText(target, "an older package");
        Page page = await Page.Open(PaperToExport(out SubmissionPacket packet), new ScriptedDialogs { Target = target });
        PacketExportPanel panel = await OpenExport(page);
        string main = packet.Files[0].LocalFilePath;
        if (gone)
        {
            File.Delete(main);
        }
        else
        {
            File.WriteAllText(main, "another text");
        }

        await panel.ExportCommand.ExecuteAsync(null);

        StringAssert.Contains(panel.Status, gone ? "is missing, so nothing was exported." : "changed after the list was checked. Check the list again, then export.");
        Assert.IsTrue(panel.IsStatusProblem);
        Assert.AreEqual(gone ? "Fingerprint: Missing" : "Fingerprint: Changed since recorded", Item(panel, "Manuscript").FingerprintText, "The files were not read again.");
        Assert.IsFalse(Item(panel, "Manuscript").IsIncluded);
        CollectionAssert.AreEqual(new[] { "kept.zip" }, TargetFiles());
        Assert.AreEqual("an older package", File.ReadAllText(target));
        await panel.ExportCommand.ExecuteAsync(null);
        StringAssert.StartsWith(panel.Status, "Exported 1 file to kept.zip.");
    }

    // One of the packet's own files, or a folder that is not there, as the
    // target; no name chosen; and a name with no .zip whose .zip exists.
    [TestMethod]
    public async Task ATargetThatCannotBeWrittenIsRefused()
    {
        Manuscript paper = PaperToExport(out SubmissionPacket packet);
        string own = Write("figure.zip", "a figure in a zip");
        packet.Files[1].LocalFilePath = own;
        packet.Files[1].Sha256 = string.Empty;
        var dialogs = new ScriptedDialogs();
        Page page = await Page.Open(paper, dialogs);
        PacketExportPanel panel = await OpenExport(page);
        await panel.ExportCommand.ExecuteAsync(null);
        Assert.AreEqual(string.Empty, panel.Status, "No name chosen said something.");

        dialogs.Target = own;
        await panel.ExportCommand.ExecuteAsync(null);
        Assert.AreEqual("That file is part of this packet. Choose another name for the .zip.", panel.Status);
        Assert.AreEqual("a figure in a zip", File.ReadAllText(own));

        dialogs.Target = Path.Combine(_root, "no such folder", "package.zip");
        await panel.ExportCommand.ExecuteAsync(null);
        Assert.AreEqual("PaperRoute couldn't write the .zip there. Choose another folder.", panel.Status);
        Assert.IsTrue(panel.IsStatusProblem);

        string there = Target("there.zip");
        File.WriteAllText(there, "an older package");
        dialogs.Target = Target("there");
        await panel.ExportCommand.ExecuteAsync(null);
        StringAssert.StartsWith(panel.Status, "there.zip is already there.");
        Assert.AreEqual("an older package", File.ReadAllText(there), "It was replaced without a question.");
        dialogs.Target = Target("new");
        await panel.ExportCommand.ExecuteAsync(null);
        StringAssert.StartsWith(panel.Status, "Exported 2 files to new.zip.");
        CollectionAssert.AreEqual(new[] { "new.zip", "there.zip" }, TargetFiles());
    }

    // Stop during the export keeps the panel and its choices, writes
    // nothing and says so; Cancel during it closes the panel once it ended.
    [TestMethod]
    [DataRow(false, DisplayName = "StopEndsAnExportAndKeepsThePanel")]
    [DataRow(true, DisplayName = "CancelEndsAnExportAndClosesThePanel")]
    public async Task AStoppedExportLeavesNothing(bool cancels)
    {
        string target = Target("kept.zip");
        File.WriteAllText(target, "an older package");
        Page page = await Page.Open(PaperToExport(out _), new ScriptedDialogs { Target = target });
        PacketExportPanel panel = await OpenExport(page);
        Item(panel, "Manuscript").Label = "My label";
        using var held = new HeldReading(page.List);
        Task run = panel.ExportCommand.ExecuteAsync(null);
        held.WaitUntilReading();
        Assert.AreEqual("Exporting...", panel.Status);
        Assert.IsFalse(Item(panel, "Manuscript").CanEdit);
        Assert.IsTrue(panel.IsNameReadOnly);
        Assert.IsFalse(panel.ExportCommand.CanExecute(null));
        int saves = page.Store.Saves;
        page.Frame.Copy.Edit(working => working.Title += "!");
        await page.Frame.SaveCommand.ExecuteAsync(null);
        Assert.AreEqual(saves, page.Store.Saves, "Save wrote during the export.");
        Assert.AreEqual(PacketExportTexts.Unfinished, panel.UnfinishedProblem);

        Task stop = (cancels ? panel.CancelCommand : panel.StopCommand).ExecuteAsync(null);
        Assert.AreEqual("Stopping...", panel.Status);
        held.LetGo();
        await stop;
        await run;

        if (cancels)
        {
            Assert.IsNull(page.List.Export);
            Assert.AreEqual("The export was stopped. Nothing was written.", page.List.FileMessage);
        }
        else
        {
            Assert.AreSame(panel, page.List.Export);
            Assert.AreEqual("The export was stopped. Nothing was written.", panel.Status);
            Assert.AreEqual("My label", Item(panel, "Manuscript").Label);
            Assert.AreEqual(string.Empty, panel.UnfinishedProblem);
            Assert.IsTrue(panel.ExportCommand.CanExecute(null));
        }

        CollectionAssert.AreEqual(new[] { "kept.zip" }, TargetFiles());
        Assert.AreEqual("an older package", File.ReadAllText(target));
    }

    // Stop during the check closes the panel; Discard and leaving stop an
    // export; the page's Save closes the panel, whose files it may move.
    [TestMethod]
    public async Task WhatClosesThePanelStopsItsWork()
    {
        Page page = await Page.Open(PaperToExport(out _), new ScriptedDialogs { Target = Target("never.zip") });
        using (var held = new HeldReading(page.List))
        {
            page.List.ExportPacketCommand.Execute(null);
            held.WaitUntilReading();
            Assert.AreEqual("Checking the packet's files on this computer...", page.List.Export!.Status);
            Task stop = page.List.Export.StopCommand.ExecuteAsync(null);
            held.LetGo();
            await stop;
            Assert.IsTrue(held.WasCut, "The core's check was not given the run's stop.");
            Assert.IsNull(page.List.Export);
            Assert.AreEqual("The check was stopped. Nothing was exported.", page.List.FileMessage);
        }

        // Leaving during the check stops it too; the person who stays finds
        // the files back, not a panel that says they couldn't be checked.
        page.Frame.Copy.Edit(working => working.Title += ".");
        using (var held = new HeldReading(page.List))
        {
            page.List.ExportPacketCommand.Execute(null);
            held.WaitUntilReading();
            Task<bool> leaving = page.Frame.CanLeaveAsync().AsTask();
            held.LetGo();
            Assert.IsFalse(await leaving, "The unsaved change was left with no question.");
            Assert.IsNull(page.List.Export);
            Assert.AreEqual("The check was stopped. Nothing was exported.", page.List.FileMessage);
            Assert.IsTrue(page.Frame.HasUnsavedWork);
            page.Frame.DiscardCommand.Execute(null);
        }

        PacketExportPanel panel = await OpenExport(page);
        page.Frame.Copy.Edit(working => working.Title += "!");
        using (var held = new HeldReading(page.List))
        {
            Task run = panel.ExportCommand.ExecuteAsync(null);
            held.WaitUntilReading();
            page.Frame.DiscardCommand.Execute(null);
            Assert.IsNull(page.List.Export);
            held.LetGo();
            await run;
            Assert.IsFalse(page.List.IsWorking);
        }

        panel = await OpenExport(page);
        using (var held = new HeldReading(page.List))
        {
            Task run = panel.ExportCommand.ExecuteAsync(null);
            held.WaitUntilReading();
            Task<bool> leaving = page.Frame.CanLeaveAsync().AsTask();
            held.LetGo();
            Assert.IsTrue(await leaving);
            Assert.IsFalse(page.List.IsWorking);
            await run;
        }

        Assert.IsEmpty(TargetFiles(), "A stopped export left a file.");
        page.Frame.Copy.Edit(working => working.Title += "?");
        await page.Frame.SaveCommand.ExecuteAsync(null);
        Assert.IsFalse(page.Frame.HasUnsavedWork, string.Join(" ", page.Frame.Problems.Select(problem => problem.Message)));
        Assert.IsNull(page.List.Export, "The panel stayed open over a saved record.");
    }

    // The package is of the packet as the page shows it, its unsaved changes
    // included, as 1.0.x's window took the vault's. A library that cannot be
    // saved is exported from; library work turns Export... off with its reason.
    [TestMethod]
    public async Task AnExportTakesUnsavedChangesAndAReadOnlyLibrary()
    {
        string target = Target("unsaved.zip");
        Page page = await Page.Open(PaperToExport(out _), new ScriptedDialogs { Target = target });
        page.Frame.Copy.Edit(working =>
        {
            working.Title = "A title not saved yet";
            working.SubmissionPackets.Single(item => item.Id == NewPacketId).Files[0].Label = "A label not saved yet";
        });
        PacketExportPanel panel = await OpenExport(page);
        Assert.AreEqual("A title not saved yet", FirstLine(panel.Details, "Title: "));
        page.Session.SetWorking(true);
        Assert.IsFalse(panel.ExportCommand.CanExecute(null));
        Assert.AreEqual(LibrarySaveReport.SavingText, panel.WhyNoExport);
        page.Session.SetWorking(false);
        await panel.ExportCommand.ExecuteAsync(null);
        StringAssert.Contains(Text(target, "ro-crate-preview.html"), "A label not saved yet");
        Assert.IsTrue(page.Frame.HasUnsavedWork);

        string other = Target("read-only.zip");
        Page readOnly = await Page.Open(PaperToExport(out _), new ScriptedDialogs { Target = other }, canSave: false);
        panel = await OpenExport(readOnly);
        await panel.ExportCommand.ExecuteAsync(null);
        Assert.IsTrue(File.Exists(other), panel.Status);
    }

    private static async Task<PacketExportPanel> OpenExport(Page page)
    {
        Assert.IsTrue(page.List.ExportPacketCommand.CanExecute(null), "Export Packet... is off.");
        page.List.ExportPacketCommand.Execute(null);
        PacketExportPanel panel = page.List.Export ?? throw new AssertFailedException("The export panel did not open.");
        await page.List.ExportChecked;
        Assert.IsTrue(panel.IsIdle);
        return panel;
    }

    private static PacketExportItem Item(PacketExportPanel panel, string role) => panel.Files.Single(file => file.RoleText == role);

    private static string FirstLine(string text, string start) =>
        text.Split(Line).First(line => line.StartsWith(start, StringComparison.Ordinal))[start.Length..];

    // A linked manuscript, a copied figure, a linked cover letter and a
    // checklist kept as metadata.
    private Manuscript PaperToExport(out SubmissionPacket packet)
    {
        Manuscript paper = Paper();
        packet = new SubmissionPacket
        {
            Id = NewPacketId, Label = "Revision packet", JournalId = JournalId, JournalName = "Journal of Tests", ManuscriptVersionId = CurrentVersionId,
            CreatedAtUtc = new DateTime(2026, 3, 6, 9, 0, 0, DateTimeKind.Utc),
        };
        (string Name, SubmissionPacketFileRole Role, SubmissionPacketFileStorageMode Mode)[] files =
        [
            ("main text.txt", SubmissionPacketFileRole.Manuscript, SubmissionPacketFileStorageMode.LinkedExternal),
            ("figure.txt", SubmissionPacketFileRole.Figure, SubmissionPacketFileStorageMode.ManagedCopy),
            ("cover letter.txt", SubmissionPacketFileRole.CoverLetter, SubmissionPacketFileStorageMode.LinkedExternal),
        ];
        foreach ((string name, SubmissionPacketFileRole role, SubmissionPacketFileStorageMode mode) in files)
        {
            SubmissionPacketFile file = Linked(name, ShaOf(Write(name, "This is " + role.ToString()[..4] + "..")));
            file.Role = role;
            file.StorageMode = mode;
            packet.Files.Add(file);
        }

        packet.Files.Add(new SubmissionPacketFile { Role = SubmissionPacketFileRole.ReportingChecklist, Label = "Checklist" });
        paper.SubmissionPackets.Add(packet);
        return paper;
    }

    // A Word file whose properties name its author.
    private static void WriteDocx(string path, string author)
    {
        using ZipArchive archive = new(File.Create(path), ZipArchiveMode.Create);
        foreach ((string name, string text) in new[]
        {
            ("[Content_Types].xml", "<?xml version=\"1.0\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>"),
            ("word/document.xml", "<?xml version=\"1.0\"?><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body/></w:document>"),
            ("docProps/core.xml", "<?xml version=\"1.0\"?><cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><dc:creator>" + author + "</dc:creator></cp:coreProperties>"),
        })
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open(), new UTF8Encoding(false));
            writer.Write(text);
        }
    }

    // The folder the packages go to.
    private string Target(string name)
    {
        string folder = Path.Combine(_root, "exports");
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, name);
    }

    private string[] TargetFiles() =>
        [.. Directory.GetFiles(Path.Combine(_root, "exports")).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];

    private Dictionary<string, string> Contents() => Files().ToDictionary(name => name, name => Convert.ToHexString(File.ReadAllBytes(Path.Combine(_root, name))));

    private static string[] Entries(string zip)
    {
        using ZipArchive archive = ZipFile.OpenRead(zip);
        return [.. archive.Entries.Select(entry => entry.FullName)];
    }

    private static byte[] Entry(string zip, string name)
    {
        using ZipArchive archive = ZipFile.OpenRead(zip);
        using Stream stream = (archive.GetEntry(name) ?? throw new AssertFailedException("No " + name + " in the package.")).Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static string Text(string zip, string name) => Encoding.UTF8.GetString(Entry(zip, name));
}
