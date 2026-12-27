using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview;

// Go to Journals (#431, build 16, JOURNALS): today's Manage Journals...
// under the target journal (surface row 73) opened the Journal Library
// window; the Overview's journal chooser now takes the person to the
// Journals page through the frame's one way to another place, so the leave
// question asks first when the manuscript has unsaved edits, and nothing
// moves while library work runs. Kept in the Journals item's folder, a part
// of the Overview's section as its cards are.
public sealed partial class OverviewSection
{
    public const string GoToJournalsText = "Go to Journals";
    public const string GoToJournalsHelp = "Opens the Journals page, where reusable journals are added, edited and deleted.";

    [RelayCommand]
    private Task GoToJournalsAsync() => _frame.GoAsync(PageRequest.ForPage(PageKey.Journals));
}
