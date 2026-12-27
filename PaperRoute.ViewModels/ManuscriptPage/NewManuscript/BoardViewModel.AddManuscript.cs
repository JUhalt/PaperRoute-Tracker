using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.ManuscriptPage.NewManuscript.TitlePage;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Board;

// "+ Add Manuscript" on the Board and on the welcome (#425, build 10;
// Form1.vb:3627-3700): the manuscript page in its new state, through the
// navigator as every page is (PageRequest.NewManuscript). It writes, so it
// follows the read-only rule (LibraryWrites): off on a library that cannot
// be saved and while library work runs, saying why, and checked again when
// it runs.
public sealed partial class BoardViewModel
{
    // Why Add is off: the read-only rule's line, or the busy line; null while
    // it is on, so the button has no tooltip then, as today's.
    public string? AddManuscriptHelp => LibraryWrites.WhyNotNow(_session) is { Length: > 0 } why ? why : null;

    public bool CanAddManuscript => LibraryWrites.MayWriteNow(_session);

    [RelayCommand(CanExecute = nameof(CanAddManuscript))]
    private async Task AddManuscriptAsync()
    {
        if (!CanAddManuscript || Navigator is not { } navigator)
        {
            return;
        }

        await navigator.GoAsync(PageRequest.NewManuscript());
    }

    // The welcome's "Paste a title page" chip (Form1.Welcome.vb:124): the
    // new page with its Paste a Title Page panel open (TITLEPAGE, #425),
    // where today's chip opened Add Manuscript and left the paste a button
    // away. On and off with Add, saying the same.
    [RelayCommand(CanExecute = nameof(CanAddManuscript))]
    private async Task PasteTitlePageAsync()
    {
        if (!CanAddManuscript || Navigator is not { } navigator)
        {
            return;
        }

        await navigator.GoAsync(PageRequest.NewManuscript() with { Section = TitlePagePanel.RequestKey });
    }

    partial void AddManuscriptWriteStateChanged()
    {
        OnPropertyChanged(nameof(CanAddManuscript));
        OnPropertyChanged(nameof(AddManuscriptHelp));
        AddManuscriptCommand.NotifyCanExecuteChanged();
        PasteTitlePageCommand.NotifyCanExecuteChanged();
    }
}
