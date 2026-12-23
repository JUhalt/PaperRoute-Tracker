using PaperRoute.ViewModels.Help;

namespace PaperRoute.ViewModels.ManuscriptPage;

// The manuscript page's links to the guide (#435, build 20, HELP): a section
// asks here, and the shell opens the Help panel beside the page. Nothing of
// the working copy is read or changed.
public sealed partial class ManuscriptEditorViewModel
{
    internal void ShowHelp(HelpPlace place) => _interactions.ShowHelp(place);
}
