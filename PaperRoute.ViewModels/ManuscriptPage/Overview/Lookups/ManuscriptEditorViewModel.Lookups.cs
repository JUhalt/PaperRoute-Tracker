using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Readiness;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage;

// What the Overview's lookups (#422, build 7, FINDDOI) read of the frame: the
// shell's services, for the place of their Stage panel (the gate, the
// window's line, the interface thread); whether the page is shown; and the
// two calls that tell them when it shows and hides. A frame with no shell
// (the app's navigator makes the services) has no lookups. Draft Cover Letter
// (ASSISTCOVER) reads and is told the same.
public sealed partial class ManuscriptEditorViewModel
{
    internal ShellServices? LookupServices => (_navigator as Navigator)?.Services;

    internal bool IsPageShown => _listening;

    private void ShowLookups()
    {
        Sections?.OfType<OverviewSection>().FirstOrDefault()?.LookupsIfMade?.PageShown();
        Sections?.OfType<ReadinessSection>().FirstOrDefault()?.CoverLetterIfMade?.PageShown(); // ASSISTCOVER
    }

    private void HideLookups()
    {
        Sections?.OfType<OverviewSection>().FirstOrDefault()?.LookupsIfMade?.PageHidden();
        Sections?.OfType<ReadinessSection>().FirstOrDefault()?.CoverLetterIfMade?.PageHidden(); // ASSISTCOVER
    }
}
