using System.Diagnostics;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.ManuscriptPage.Authors;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Readiness.Packets;

// Build 13 (#428, PACKETCHECK) with no window: Check Files, Record
// Fingerprint and Stop. Each answer of the core for a file, in the row, the
// details and the summary; a check that changes nothing; what a recording
// writes, its question and its refusals; Stop, Discard, leaving and Save
// during both; and the read-only and busy rules.
public sealed partial class PacketsListTests
{
    // A file as recorded, one changed by one byte, one removed, one replaced
    // by a folder, one with no fingerprint and one kept as metadata: the
    // words of each, nothing in the record changed, nothing on the disk.
    [TestMethod]
    public async Task CheckFilesSaysWhatEachFileIsAndChangesNothing()
    {
        Manuscript paper = PaperWithFiles(out SubmissionPacket packet);
        string changed = Write("changed.txt", "contenT of changed");
        File.Delete(Path.Combine(_root, "removed.txt"));
        string replaced = Path.Combine(_root, "replaced.txt");
        File.Delete(replaced);
        Directory.CreateDirectory(replaced);
        Page page = await Page.Open(paper);
        string before = Snapshot(page.Working);
        string[] disk = Files();

        Assert.AreEqual("Last observation: 1 metadata only · 1 missing · 1 unavailable · 1 no fingerprint · 2 not checked", page.List.SummaryText);
        await page.List.CheckFilesCommand.ExecuteAsync(null);

        Assert.AreEqual("Last observation: 1 metadata only · 1 missing · 1 unavailable · 1 no fingerprint · 1 unchanged · 1 changed", page.List.SummaryText);
        CollectionAssert.AreEquivalent(
            new[] { "[Changed]", "[Metadata only]", "[Missing]", "[No fingerprint]", "[Unavailable]", "[Unchanged]" },
            page.List.Files.Select(row => row.Text[..(row.Text.IndexOf(']', StringComparison.Ordinal) + 1)]).ToArray());
        Assert.AreEqual(string.Empty, page.List.FileMessage);

        string details = Select(page, "changed.txt");
        SubmissionPacketFile file = packet.Files.Single(item => item.Label == "changed.txt");
        StringAssert.Contains(details, "Status: Changed" + Line + "Changed: the file contents differ from the recorded fingerprint." + Line + "Last checked: ");
        StringAssert.Contains(details, "Saved SHA-256: " + file.Sha256 + Line + "Fingerprint recorded: ");
        StringAssert.Contains(details, "Observed SHA-256: " + ShaOf(changed) + Line + PacketTexts.LastObservation + Blank + changed);
        StringAssert.Contains(Select(page, "same.txt"), "Unchanged: the file contents match the recorded fingerprint.");
        Assert.IsFalse(page.List.FileDetailsText.Contains("Observed SHA-256", StringComparison.Ordinal));
        StringAssert.Contains(Select(page, "removed.txt"), "Missing: the local file could not be found. The recorded fingerprint is unchanged.");
        StringAssert.Contains(Select(page, "replaced.txt"), "Status: Unavailable");
        StringAssert.Contains(Select(page, "plain.txt"), "No fingerprint recorded. Record a fingerprint to compare this file later.");
        string metadata = Select(page, "Letter");
        StringAssert.Contains(metadata, "Metadata only: no local file to check.");
        Assert.IsFalse(metadata.Contains(PacketTexts.LastObservation, StringComparison.Ordinal));

        Assert.AreEqual(before, Snapshot(page.Working), "A check changed the record.");
        Assert.IsFalse(page.Frame.HasUnsavedWork, "A check left unsaved work.");
        CollectionAssert.AreEqual(disk, Files(), "A check changed the folder.");
    }

    // A file another program holds is "could not be read", its fingerprint
    // kept; where the system lets it be read all the same, it is unchanged.
    [TestMethod]
    public async Task AFileThatIsHeldCouldNotBeRead()
    {
        Page page = await Page.Open(PaperWithFiles(out SubmissionPacket packet));
        SubmissionPacketFile file = packet.Files.Single(item => item.Label == "same.txt");
        string saved = file.Sha256;
        using (new FileStream(file.LocalFilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await page.List.CheckFilesCommand.ExecuteAsync(null);
            string details = Select(page, "same.txt");
            if (OperatingSystem.IsWindows() || !details.Contains("Status: Unchanged", StringComparison.Ordinal))
            {
                StringAssert.Contains(details, "Status: Unavailable" + Line + "Unavailable: the local file could not be read. It may be locked or access may be denied. The recorded fingerprint is unchanged.");
            }
        }

        await page.List.CheckFilesCommand.ExecuteAsync(null);
        StringAssert.Contains(Select(page, "same.txt"), "Status: Unchanged");
        Assert.AreEqual(saved, page.Working.SubmissionPackets.Single(item => item.Id == NewPacketId).Files.Single(item => item.Label == "same.txt").Sha256);
    }

    // Record Fingerprint reads the file and writes its four fields and the
    // packet's changed date in the working copy: unsaved until Save, gone
    // with Discard; the file's own check is then unchanged. It asks nothing.
    [TestMethod]
    [DataRow(true, DisplayName = "ARecordedFingerprintWaitsForSave")]
    [DataRow(false, DisplayName = "ARecordedFingerprintGoesWithDiscard")]
    public async Task ARecordedFingerprintWaitsForTheSave(bool saves)
    {
        var dialogs = new ScriptedDialogs();
        Page page = await Page.Open(PaperWithFiles(out _), dialogs);
        Select(page, "plain.txt");
        Assert.AreEqual("Record Fingerprint", page.List.RecordText);
        DateTime start = DateTime.UtcNow;

        await page.List.RecordFingerprintCommand.ExecuteAsync(null);

        Assert.IsEmpty(dialogs.Asked, "A first fingerprint asked a question.");
        string path = Path.Combine(_root, "plain.txt");
        SubmissionPacket packet = page.Working.SubmissionPackets.Single(item => item.Id == NewPacketId);
        SubmissionPacketFile file = packet.Files.Single(item => item.Label == "plain.txt");
        Assert.AreEqual(ShaOf(path), file.Sha256);
        Assert.AreEqual(new FileInfo(path).Length, file.FileSizeBytes);
        Assert.AreEqual(File.GetLastWriteTimeUtc(path), file.LastWriteTimeUtc);
        Assert.IsTrue(file.HashComputedAtUtc >= start.AddSeconds(-1), "The fingerprint has no time of its own.");
        Assert.AreEqual(file.HashComputedAtUtc, packet.LastModifiedAtUtc);
        StringAssert.Contains(page.List.FileDetailsText, "Status: Unchanged" + Line + "Fingerprint recorded for the current file contents.");
        Assert.AreEqual("Replace Fingerprint...", page.List.RecordText);
        Assert.IsTrue(page.Frame.HasUnsavedWork);
        Assert.AreEqual(string.Empty, SavedFile(page, "plain.txt").Sha256, "It was written before Save.");

        if (saves)
        {
            await page.Frame.SaveCommand.ExecuteAsync(null);
            Assert.AreEqual(ShaOf(path), SavedFile(page, "plain.txt").Sha256);
            StringAssert.Contains(Select(page, "plain.txt"), "Status: Unchanged", "The observation went with the save.");
        }
        else
        {
            page.Frame.DiscardCommand.Execute(null);
            Assert.AreEqual(string.Empty, SavedFile(page, "plain.txt").Sha256);
            StringAssert.Contains(Select(page, "plain.txt"), "Status: No fingerprint");
            Assert.IsFalse(page.Frame.HasUnsavedWork);
        }
    }

    // A saved fingerprint is replaced only after 1.0.x's question, No its
    // default; No reads nothing and changes nothing.
    [TestMethod]
    public async Task ReplacingAFingerprintAsksFirst()
    {
        var dialogs = new ScriptedDialogs();
        Page page = await Page.Open(PaperWithFiles(out _), dialogs);
        string path = Write("changed.txt", "new words");
        Select(page, "changed.txt");
        string before = Snapshot(page.Working);

        await page.List.RecordFingerprintCommand.ExecuteAsync(null);
        WindowQuestionIs(dialogs, "changed.txt");
        Assert.AreEqual(before, Snapshot(page.Working), "No replaced the fingerprint.");

        dialogs.Answers.Enqueue(0);
        await page.List.RecordFingerprintCommand.ExecuteAsync(null);
        Assert.AreEqual(ShaOf(path), page.Working.SubmissionPackets.Single(item => item.Id == NewPacketId).Files.Single(item => item.Label == "changed.txt").Sha256);
        StringAssert.Contains(page.List.FileDetailsText, "Status: Unchanged");
    }

    // A file kept as metadata has nothing to record; one that is gone gives
    // the missing answer and leaves the record as it was.
    [TestMethod]
    public async Task WhatCannotBeReadIsNotRecorded()
    {
        Page page = await Page.Open(PaperWithFiles(out _));
        Select(page, "Letter");
        Assert.IsFalse(page.List.RecordFingerprintCommand.CanExecute(null));
        Select(page, "plain.txt");
        File.Delete(Path.Combine(_root, "plain.txt"));
        string before = Snapshot(page.Working);

        await page.List.RecordFingerprintCommand.ExecuteAsync(null);

        StringAssert.Contains(page.List.FileDetailsText, "Status: Missing");
        Assert.AreEqual(before, Snapshot(page.Working));
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // Stop while a file is read: the run ends at once, says so, and what was
    // shown before it is shown again, the files read before Stop included.
    [TestMethod]
    [DataRow(false, DisplayName = "StopEndsACheck")]
    [DataRow(true, DisplayName = "StopEndsARecording")]
    public async Task StopKeepsNothingAndSaysSo(bool records)
    {
        Page page = await Page.Open(PaperWithFiles(out _));
        Select(page, "plain.txt");
        string before = Snapshot(page.Working);
        string summary = page.List.SummaryText;
        using var held = new HeldReading(page.List, letThrough: records ? 0 : 2);

        Task run = (records ? page.List.RecordFingerprintCommand : page.List.CheckFilesCommand).ExecuteAsync(null);
        held.WaitUntilReading();
        Assert.IsTrue(page.List.IsChecking);
        Assert.AreEqual(records ? "Recording fingerprint locally..." : "Checking files locally... 3 of 6", page.List.SummaryText);
        Assert.IsFalse(page.List.IsListEnabled, "The lists are on while files are read.");
        Assert.IsFalse(page.List.NewPacketCommand.CanExecute(null));
        Assert.IsFalse(page.Section.EditNotesCommand.CanExecute(null));
        Assert.IsTrue(page.List.StopCheckingCommand.CanExecute(null));
        page.List.StopCheckingCommand.Execute(null);
        Assert.AreEqual("Stopping...", page.List.SummaryText);
        held.LetGo();
        await run;

        Assert.IsTrue(held.WasCut, "The core was not given the run's stop.");
        Assert.AreEqual(records ? "The recording was stopped. No fingerprint was recorded or changed." : "The check was stopped. Nothing was changed.", page.List.FileMessage);
        Assert.AreEqual(summary, page.List.SummaryText, "A stopped run left what it saw.");
        Assert.AreEqual(before, Snapshot(page.Working));
        Assert.IsFalse(page.List.IsWorking);
        Assert.IsTrue(page.List.IsListEnabled);
        Assert.IsFalse(page.List.StopCheckingCommand.CanExecute(null));
        Assert.IsTrue(page.List.CheckFilesCommand.CanExecute(null));
    }

    // Stop in the middle of a large file answers within a moment, as the
    // core looks at it every 80 KB: the reading ends by the stop itself. A
    // busy PC may read the whole file before Stop comes, so it is tried again.
    [TestMethod]
    public async Task StopAnswersInTheMiddleOfALargeFile()
    {
        Manuscript paper = PaperWithFiles(out SubmissionPacket packet);
        string large = Path.Combine(_root, "large.bin");
        using (FileStream made = File.Create(large))
        {
            made.SetLength(256L * 1024 * 1024);
        }

        packet.Files.Clear();
        packet.Files.Add(Linked("large.bin", new string('0', 64)));
        Page page = await Page.Open(paper);
        bool cut = false;
        for (int attempt = 0; attempt < 10 && !cut; attempt++)
        {
            using var held = new HeldReading(page.List);
            Task run = page.List.CheckFilesCommand.ExecuteAsync(null);
            held.WaitUntilReading();
            held.LetGo();
            await Task.Delay(5);
            var watch = Stopwatch.StartNew();
            page.List.StopCheckingCommand.Execute(null);
            await run;
            Assert.IsLessThan(5, watch.Elapsed.TotalSeconds, "Stop waited for the file.");
            cut = held.WasCut;
            if (!cut)
            {
                page.Frame.DiscardCommand.Execute(null);
            }
        }

        Assert.IsTrue(cut, "Stop never ended the reading of the file.");
        Assert.AreEqual(PacketTexts.CheckStopped, page.List.FileMessage);
        Assert.AreEqual("Last observation: 1 not checked", page.List.SummaryText);
    }

    // Save while files are read stops with a line and Stop as the way out;
    // Discard and leaving the page stop the run, and nothing of it comes back.
    [TestMethod]
    public async Task SaveWaitsAndDiscardAndLeavingStopTheRun()
    {
        Page page = await Page.Open(PaperWithFiles(out _));
        Select(page, "plain.txt");
        page.Frame.Copy.Edit(working => working.Title += "!");
        using (var held = new HeldReading(page.List))
        {
            Task run = page.List.RecordFingerprintCommand.ExecuteAsync(null);
            held.WaitUntilReading();
            int saves = page.Store.Saves;
            await page.Frame.SaveCommand.ExecuteAsync(null);
            Assert.AreEqual(saves, page.Store.Saves, "Save wrote while a file was read.");
            Assert.AreEqual(PacketTexts.WorkUnfinished, page.Frame.Problems.Single().Message);
            Assert.AreEqual(PacketTexts.WorkUnfinished, page.List.FileMessage);

            page.Frame.DiscardCommand.Execute(null);
            held.LetGo();
            await run;
        }

        Assert.IsFalse(page.List.IsWorking);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        Assert.AreEqual(string.Empty, page.List.FileMessage);
        StringAssert.Contains(Select(page, "plain.txt"), "Status: No fingerprint");

        using (var held = new HeldReading(page.List))
        {
            Task run = page.List.CheckFilesCommand.ExecuteAsync(null);
            held.WaitUntilReading();
            Task<bool> leaving = page.Frame.CanLeaveAsync().AsTask();
            Assert.IsFalse(leaving.IsCompleted, "Leaving did not wait for the reading's end.");
            held.LetGo();
            Assert.IsTrue(await leaving, "Leaving was refused.");
            Assert.IsFalse(page.List.IsWorking, "The page was left before the reading ended.");
            await run;
        }
    }

    // What a check saw is of that file: with another path or fingerprint the
    // row is read anew.
    [TestMethod]
    public async Task AnObservationGoesWithItsFile()
    {
        Page page = await Page.Open(PaperWithFiles(out _));
        await page.List.CheckFilesCommand.ExecuteAsync(null);
        StringAssert.Contains(Select(page, "same.txt"), "Status: Unchanged");
        string other = Write("other.txt", "other");
        page.Frame.Copy.Edit(working => working.SubmissionPackets.Single(item => item.Id == NewPacketId).Files.Single(item => item.Label == "same.txt").LocalFilePath = other);
        StringAssert.Contains(Select(page, "same.txt"), "Status: Not checked");
    }

    // A library that cannot be saved is checked all the same, as 1.0.x's
    // reading writes nothing; recording is off and says why. Library work
    // turns both off with its reason.
    [TestMethod]
    public async Task AReadOnlyLibraryIsCheckedAndABusyOneWaits()
    {
        Page page = await Page.Open(PaperWithFiles(out _), canSave: false);
        Select(page, "plain.txt");
        Assert.IsFalse(page.List.RecordFingerprintCommand.CanExecute(null));
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, page.List.WhyNoWrite);
        Assert.AreEqual(string.Empty, page.List.WhyNoRead);
        await page.List.CheckFilesCommand.ExecuteAsync(null);
        StringAssert.Contains(page.List.SummaryText, "4 unchanged", "The check did not run.");

        Page busy = await Page.Open(PaperWithFiles(out _));
        Select(busy, "plain.txt");
        busy.Session.SetWorking(true);
        foreach (System.Windows.Input.ICommand command in new System.Windows.Input.ICommand[] { busy.List.CheckFilesCommand, busy.List.RecordFingerprintCommand, busy.List.ExportPacketCommand })
        {
            Assert.IsFalse(command.CanExecute(null));
        }

        Assert.AreEqual(LibrarySaveReport.SavingText, busy.List.WhyNoRead);
        Assert.AreEqual(LibrarySaveReport.SavingText, busy.List.WhyNoWrite);
        busy.Session.SetWorking(false);
        Assert.IsTrue(busy.List.CheckFilesCommand.CanExecute(null));
    }

    // Library work that began while the file was read keeps the record as
    // it is, and the person is told.
    [TestMethod]
    public async Task ARecordingThatMeetsLibraryWorkIsNotKept()
    {
        Page page = await Page.Open(PaperWithFiles(out _));
        Select(page, "plain.txt");
        string before = Snapshot(page.Working);
        page.List.BeforeReading = _ => page.Session.SetWorking(true);
        await page.List.RecordFingerprintCommand.ExecuteAsync(null);
        Assert.AreEqual(PacketTexts.NotRecorded, page.List.FileMessage);
        Assert.AreEqual(before, Snapshot(page.Working));
        page.Session.SetWorking(false);
        StringAssert.Contains(page.List.FileDetailsText, "Status: No fingerprint");
    }

    // A packet with no file has nothing to check.
    [TestMethod]
    public async Task APacketWithNoFilesHasNothingToCheck()
    {
        Manuscript paper = PaperWithFiles(out SubmissionPacket packet);
        packet.Files.Clear();
        Page page = await Page.Open(paper);
        Assert.AreEqual("Select a packet with files to check.", page.List.SummaryText);
        Assert.IsFalse(page.List.CheckFilesCommand.CanExecute(null));
        Assert.IsTrue(page.List.ExportPacketCommand.CanExecute(null), "1.0.x opens the export for a packet with no files.");
    }

    private static void WindowQuestionIs(ScriptedDialogs dialogs, string label)
    {
        PaperRoute.ViewModels.Session.WindowQuestion question = dialogs.Asked.Single();
        Assert.AreEqual("Replace File Fingerprint", question.Caption);
        Assert.AreEqual(
            $"Replace the saved fingerprint for '{label}' with the file's current contents?{Blank}Future checks will use the new fingerprint. " +
            "The previous comparison point will be lost when you save these changes. " +
            "To preserve the earlier submitted file, keep its packet record and add a new file record instead.",
            question.Text);
        Assert.AreEqual((1, 1), (question.DefaultChoice, question.CancelChoice), "No is not the default.");
    }

    // One packet of six files: two with their fingerprints, one of them to
    // be changed, two to be taken away, one with no fingerprint, one kept as
    // metadata.
    private Manuscript PaperWithFiles(out SubmissionPacket packet)
    {
        Manuscript paper = Paper();
        packet = new SubmissionPacket { Id = NewPacketId, Label = "Revision packet", ManuscriptVersionId = CurrentVersionId, CreatedAtUtc = new DateTime(2026, 3, 6, 9, 0, 0, DateTimeKind.Utc) };
        foreach (string name in new[] { "same.txt", "changed.txt", "removed.txt", "replaced.txt" })
        {
            string path = Write(name, "content of " + name[..^4]);
            packet.Files.Add(Linked(name, ShaOf(path)));
        }

        Write("plain.txt", "content of plain");
        packet.Files.Add(Linked("plain.txt", string.Empty));
        packet.Files.Add(new SubmissionPacketFile { Role = SubmissionPacketFileRole.CoverLetter, Label = "Letter" });
        paper.SubmissionPackets.Add(packet);
        return paper;
    }

    private SubmissionPacketFile Linked(string name, string sha) => new()
    {
        Role = SubmissionPacketFileRole.Supplement,
        StorageMode = SubmissionPacketFileStorageMode.LinkedExternal,
        Label = name,
        OriginalFileName = name,
        LocalFilePath = Path.Combine(_root, name),
        Sha256 = sha,
        HashComputedAtUtc = sha.Length > 0 ? new DateTime(2026, 3, 6, 9, 30, 0, DateTimeKind.Utc) : null,
    };

    private static string ShaOf(string path) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    private static string Snapshot(Manuscript manuscript) => System.Text.Json.JsonSerializer.Serialize(manuscript.SubmissionPackets);

    private static SubmissionPacketFile SavedFile(Page page, string label) =>
        page.Saved.SubmissionPackets.Single(item => item.Id == NewPacketId).Files.Single(item => item.Label == label);

    private static string Select(Page page, string label)
    {
        page.List.SelectedFile = page.List.Files.Single(row => row.Text.EndsWith("—  " + label, StringComparison.Ordinal));
        return page.List.FileDetailsText;
    }
}
