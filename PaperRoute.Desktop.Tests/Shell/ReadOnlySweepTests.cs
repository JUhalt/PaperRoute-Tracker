using System.Security.Cryptography;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.Settings;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Deadlines;
using PaperRoute.ViewModels.Journals;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Versions;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shell;

// The read-only sweep after the third wave: on a snapshot, the library that
// cannot be saved (a person's own saved from 1.1.0-preview.1 on and is
// shown saving in OwnSessionTests and WaveOneWalkTests; it was swept here
// until then), every
// control of this wave that writes is off, not hidden, and says why with the
// read-only rule's line (LibraryWrites): Move to File Drawer and Restore to
// Pipeline on a card; the writing buttons of the Versions and Submissions
// sections; Add, Save and Delete on the Journals page; the writing actions
// of the Deadlines page; and a shutdown writes no recovery draft. Save
// Report in Diagnostics still writes the one file the person picks. Shown by
// the app's own shell over the example library written to a folder of the
// test's own; at the end every file there has the hash it had at the start,
// and no file was added.
[TestClass]
public sealed class ReadOnlySweepTests : StorageCheckedTests
{
    private static readonly string[] s_versionButtons = ["AddVersion", "EditDetails", "SetCurrent", "DeleteVersion"];
    private static readonly string[] s_submissionButtons = ["RecordButton", "EditButton", "DeleteButton"];
    private static readonly string[] s_journalButtons = ["AddJournal", "DeleteJournal", "SaveJournal", "AddRequirement", "AddMetric"];

    private string _root = string.Empty;
    private string _elsewhere = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-ReadOnlySweep-" + Guid.NewGuid().ToString("N"));
        _elsewhere = Path.Combine(Path.GetTempPath(), "PaperRoute-ReadOnlySweepReport-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        Directory.CreateDirectory(_elsewhere);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        foreach (string folder in new[] { _root, _elsewhere })
        {
            try
            {
                Directory.Delete(folder, recursive: true);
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
    }

    [TestMethod]
    [DataRow("snapshot", DisplayName = "a snapshot")]
    public void EveryWriteOfTheThirdWaveIsOffAndSaysWhy(string library)
    {
        (DiskLibrarySession session, string line) = Open(library);
        using (session)
        {
            Dictionary<string, string> before = Hashes(_root);
            Assert.IsNotEmpty(before, "The library has no files to watch.");
            string report = Path.Combine(_elsewhere, "report.txt");

            List<string> found = Headless.Run(() =>
            {
                var found = new List<string>();
                using PageWindow window = PageWindow.Show(session);
                ShellViewModel shell = window.Board.Shell;
                List<CardViewModel> cards = [.. shell.Board.Shelves.SelectMany(shelf => shelf.Cards)];
                Card(found, cards, ManuscriptLocation.Pipeline, CardAction.MoveToFileDrawer, line);
                Card(found, cards, ManuscriptLocation.FileDrawer, CardAction.RestoreToPipeline, line);

                Manuscript paper = session.Manuscripts
                    .Where(manuscript => manuscript.Location == ManuscriptLocation.Pipeline && manuscript.Submissions.Count > 0)
                    .OrderByDescending(manuscript => manuscript.Versions.Count)
                    .ThenBy(manuscript => manuscript.Title, StringComparer.Ordinal)
                    .First();
                window.Go(PageRequest.ManuscriptAt(paper.Id, ManuscriptSectionKeys.Versions));
                VersionsSection versions = window.Page.Sections.OfType<VersionsSection>().Single();
                Said(found, "Versions' line", versions.ReadOnlyLine, line);
                Buttons(found, window, s_versionButtons, line);
                Off(found, "Add Version", versions.AddVersionCommand.CanExecute(null));
                Off(found, "Edit Details", versions.EditDetailsCommand.CanExecute(null));
                Off(found, "Set Current", versions.SetCurrentCommand.CanExecute(null));
                Off(found, "Delete Version", versions.DeleteVersionCommand.CanExecute(null));

                window.Go(PageRequest.ManuscriptAt(paper.Id, ManuscriptSectionKeys.Submissions));
                SubmissionsSection submissions = window.Page.Sections.OfType<SubmissionsSection>().Single();
                Said(found, "Submissions' line", submissions.ReadOnlyLine, line);
                Said(found, "Submissions' reason", submissions.WhyNoWrite, line);
                Buttons(found, window, s_submissionButtons, line);
                Off(found, "Record", submissions.RecordCommand.CanExecute(null));
                Off(found, "Edit", submissions.EditCommand.CanExecute(null));
                Off(found, "Delete", submissions.DeleteCommand.CanExecute(null));
                Off(found, "Revision deadline", submissions.EditDeadlineCommand.CanExecute(null));

                window.Go(PageRequest.ForPage(PageKey.Journals));
                var journals = (JournalsViewModel)shell.Navigator.CurrentPage!;
                if (journals.Rows.Count > 0)
                {
                    journals.SelectedRow = journals.Rows[0];
                    Dispatcher.UIThread.RunJobs();
                }

                Said(found, "Journals' line", journals.WhyNotLine, line);
                Buttons(found, window, s_journalButtons, line);
                Off(found, "Add journal", journals.AddCommand.CanExecute(null));
                Off(found, "Save journal", journals.SaveJournalCommand.CanExecute(null));
                Off(found, "Delete journal", journals.DeleteCommand.CanExecute(null));

                // The journal's checklist and facts (JOURNALROWS): every row's
                // commands, and the two Adds above.
                Off(found, "Add requirement", journals.Editor.Requirements.AddCommand.CanExecute(null));
                Off(found, "Add metric", journals.Editor.Metrics.AddCommand.CanExecute(null));
                foreach (RequirementRow row in journals.Editor.Requirements.Rows)
                {
                    Off(found, row.EditName, row.EditCommand.CanExecute(null) || row.RemoveCommand.CanExecute(null) || row.MoveUpCommand.CanExecute(null) || row.MoveDownCommand.CanExecute(null));
                }

                foreach (MetricRow row in journals.Editor.Metrics.OpenRows.Concat(journals.Editor.Metrics.YourRows))
                {
                    Off(found, row.RemoveName, row.EditCommand.CanExecute(null) || row.RemoveCommand.CanExecute(null));
                }

                window.Go(PageRequest.ForPage(PageKey.Deadlines));
                var deadlines = (DeadlinesViewModel)shell.Navigator.CurrentPage!;
                List<DeadlineActionViewModel> writes = [.. deadlines.Rows.SelectMany(row => row.Actions).Where(action => action.Writes)];
                if (writes.Count == 0)
                {
                    found.Add("The Deadlines page shows no action that writes, so nothing was checked there.");
                }

                foreach (DeadlineActionViewModel action in writes)
                {
                    Off(found, "Deadlines' " + action.Text, action.IsEnabled || action.RunCommand.CanExecute(null));
                    Said(found, "Deadlines' " + action.Text, action.WhyOff, action.IsBuilt ? line : DeadlineWords.BeingBuilt);
                }

                window.Go(new PageRequest(PageKey.Settings, Section: SettingsPageViewModel.DiagnosticsSection));
                var settings = (SettingsPageViewModel)shell.Navigator.CurrentPage!;
                var platform = new RecordingAboutPlatform { Chosen = report };
                settings.Diagnostics.Platform = platform;
                Task saving = settings.Diagnostics.SaveReportCommand.ExecuteAsync(null);
                Assert.IsTrue(BoardWindow.WaitFor(() => saving.IsCompleted, PageWindow.Limit), "Save Report did not end.");
                Said(found, "Save Report's note", settings.Diagnostics.Note, ViewModels.Settings.About.DiagnosticsSectionViewModel.SavedText);

                // An edit made anyway is kept in no draft: the shutdown writes none.
                window.Go(PageRequest.ManuscriptAt(paper.Id));
                Assert.IsTrue(window.Page.Copy.Edit(working => working.Title = "Typed on a library that saves nothing"));
                Assert.IsTrue(shell.CloseAsync(CloseKind.Shutdown).IsCompletedSuccessfully);
                shell.DraftsAtWindowClosed();
                return found;
            });

            Assert.IsEmpty(found, Environment.NewLine + string.Join(Environment.NewLine, found));
            Assert.IsTrue(File.Exists(report), "Save Report wrote no file where the person chose.");
            StringAssert.Contains(File.ReadAllText(report), "PaperRoute");
            Dictionary<string, string> after = Hashes(_root);
            CollectionAssert.AreEquivalent(before.Keys.ToList(), after.Keys.ToList(), "A file was added to or removed from the library's folders: " + string.Join(", ", after.Keys.Except(before.Keys).Concat(before.Keys.Except(after.Keys))));
            string[] changed = [.. before.Where(file => after[file.Key] != file.Value).Select(file => file.Key)];
            Assert.IsEmpty(changed, "Changed: " + string.Join(", ", changed));
            Assert.IsFalse(after.Keys.Any(file => file.Contains("recovery", StringComparison.OrdinalIgnoreCase)), "A recovery draft was written.");
        }
    }

    private static void Card(List<string> found, List<CardViewModel> cards, ManuscriptLocation location, CardAction action, string line)
    {
        CardViewModel? card = cards.FirstOrDefault(item => item.Location == location);
        if (card is null)
        {
            found.Add($"No card in {location} to try {action} on.");
            return;
        }

        Off(found, action.ToString(), card.CanAct(action));
        Said(found, action.ToString(), card.OffReason(action), line);
    }

    // Each button is shown and off, and its description is the line.
    private static void Buttons(List<string> found, PageWindow window, IEnumerable<string> names, string line)
    {
        Dispatcher.UIThread.RunJobs();
        Control root = window.Window;
        foreach (string name in names)
        {
            Button? button = root.GetVisualDescendants().OfType<Button>().FirstOrDefault(item => item.Name == name);
            if (button is null)
            {
                found.Add($"{name}: not in the window.");
                continue;
            }

            if (!button.IsEffectivelyVisible)
            {
                found.Add($"{name}: hidden, not off.");
            }

            if (button.IsEffectivelyEnabled)
            {
                found.Add($"{name}: on.");
            }

            Said(found, name, AutomationProperties.GetHelpText(button) ?? string.Empty, line);
        }
    }

    private static void Off(List<string> found, string what, bool on)
    {
        if (on)
        {
            found.Add($"{what}: on.");
        }
    }

    private static void Said(List<string> found, string what, string said, string line)
    {
        if (said != line)
        {
            found.Add($"{what}: \"{said}\", not \"{line}\".");
        }
    }

    // A snapshot copied from the example's files, with the line it says.
    private (DiskLibrarySession Session, string Line) Open(string library)
    {
        Assert.AreEqual("snapshot", library);
        DiskLibrarySession session = ReadOnlyLibraries.Snapshot(_root);
        string line = LibraryWrites.ReadOnlyLine;

        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Assert.IsTrue(session.IsReadOnly, $"The {library} library could be saved.");
        return (session, line);
    }

    private static Dictionary<string, string> Hashes(string folder) =>
        Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            .ToDictionary(
                path => Path.GetRelativePath(folder, path),
                path => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))),
                StringComparer.Ordinal);
}
