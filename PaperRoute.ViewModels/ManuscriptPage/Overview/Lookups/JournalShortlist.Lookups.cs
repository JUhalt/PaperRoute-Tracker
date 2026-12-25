using PaperRoute.ViewModels.ManuscriptPage.Overview.Lookups;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview.Shortlist;

// Find Journals... on the Journal shortlist card (#422, build 7, FINDDOI):
// the card's view reaches the Overview's lookups through its own card.
public sealed partial class JournalShortlist
{
    public OverviewLookups Lookups => _section.Lookups;
}
