using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Help;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels;

// The Help panel on the shell (#435, build 20, HELP; Form1.RemindersHelp.vb):
// F1 and the rail's Help open it at the page shown and close it again, and
// the pages' links to the guide open it through IInteractions.ShowHelp.
// Opening and closing move no page and ask nothing, so unsaved work stays as
// it is.
public sealed partial class ShellViewModel
{
    private HelpPanelViewModel? _help;

    public HelpPanelViewModel Help => _help ??= new HelpPanelViewModel(
        () => Guide.Shipped,
        address => ((IInteractions)this).Dialogs.OpenLinkAsync(address),
        Board.ShowsExampleLink ? Board.OpenExampleCommand : null);

    void IInteractions.ShowHelp(HelpPlace place) => Help.Open(place);

    // F1 and the rail's Help.
    [RelayCommand]
    private void ShowHelp()
    {
        if (Help.IsOpen)
        {
            Help.Close();
        }
        else
        {
            Help.Open(HelpPlaces.For(CurrentPage, _navigator.Current?.Page));
        }
    }
}
