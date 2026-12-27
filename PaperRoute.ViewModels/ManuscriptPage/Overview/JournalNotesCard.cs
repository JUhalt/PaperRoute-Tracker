using System.Globalization;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview;

// The target journal notes card (build 9's design O1, parity row 33;
// EditManuscriptForm.vb:650-695), read-only: the notes and checklist of the
// Journal Library record the working copy links to (its TargetJournalId),
// so its requirements are in view while editing. Hidden when no record is
// linked or it has neither notes nor checklist items; the notes are cut at
// 700 characters.
public sealed partial class OverviewSection
{
    public const string JournalNotesHeading = "Target journal notes";

    public const int JournalNotesLimit = 700;

    public bool ShowsJournalNotes => NotesJournal() is not null;

    // "Notes for <journal>", or today's hidden title.
    public string JournalNotesTitle => NotesJournal() is { } journal ? "Notes for " + (journal.Name ?? string.Empty) : JournalNotesHeading;

    // The notes, then the checklist line, a blank line between.
    public string JournalNotesText
    {
        get
        {
            if (NotesJournal() is not { } journal)
            {
                return string.Empty;
            }

            string notes = (journal.Notes ?? string.Empty).Trim();
            int checklist = ChecklistCount(journal);
            var lines = new List<string>();
            if (notes.Length > 0)
            {
                lines.Add(notes.Length > JournalNotesLimit ? notes[..JournalNotesLimit].TrimEnd() + '…' : notes);
            }

            if (checklist > 0)
            {
                lines.Add(checklist.ToString(CultureInfo.CurrentCulture) + (checklist == 1 ? " checklist item" : " checklist items") +
                    " in the Journal Library; open Submission Readiness on the Readiness & Packets tab to work through them.");
            }

            return string.Join(Environment.NewLine + Environment.NewLine, lines);
        }
    }

    // The linked record, when it has notes or checklist items.
    private JournalRecord? NotesJournal() =>
        JournalById(_frame.Copy.Working.TargetJournalId) is { } journal &&
        ((journal.Notes ?? string.Empty).Trim().Length > 0 || ChecklistCount(journal) > 0)
            ? journal
            : null;

    private static int ChecklistCount(JournalRecord journal) => (journal.ReadinessChecklistTemplate ?? []).Count(item => item is not null);

    private void RefreshJournalNotes()
    {
        OnPropertyChanged(nameof(ShowsJournalNotes));
        OnPropertyChanged(nameof(JournalNotesTitle));
        OnPropertyChanged(nameof(JournalNotesText));
    }
}
