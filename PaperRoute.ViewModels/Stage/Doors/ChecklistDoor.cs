using PaperRoute.ViewModels.Journals;

namespace PaperRoute.ViewModels.Stage.Doors;

// The door of a stage that adds to the checklist open in the journal's panel
// (#422, build 7, ASSISTBASE): Read Author Instructions, as 1.0.x's Edit
// Journal window took what the dialog accepted (JournalEditForm.vb:896-921).
// It writes no library: the rows join the checklist as if typed, and wait for
// the journal's own Save; its Cancel drops them.
public sealed class ChecklistDoor
{
    // An open row or a library that may not be written now.
    public const string NotNow = "The checklist can't be changed now. Nothing was added.";

    private readonly RequirementsEditor _checklist;

    public ChecklistDoor(RequirementsEditor checklist)
    {
        ArgumentNullException.ThrowIfNull(checklist);
        _checklist = checklist;
    }

    // The checklist as it stands now, the rows not saved yet included.
    public IReadOnlyList<string> Titles => [.. Items.Select(item => item.Title ?? string.Empty).Where(title => !string.IsNullOrWhiteSpace(title))];

    public IReadOnlyList<string> Categories => [.. Items.Select(item => item.Category ?? string.Empty)];

    private IEnumerable<JournalChecklistTemplateItem> Items => _checklist.Rows.Select(row => row.Item).OfType<JournalChecklistTemplateItem>();

    public StageOutcome Add(IReadOnlyList<JournalChecklistTemplateItem> accepted)
    {
        ArgumentNullException.ThrowIfNull(accepted);
        return _checklist.Append(accepted) ? StageOutcome.Done(null) : StageOutcome.Refused(NotNow);
    }
}
