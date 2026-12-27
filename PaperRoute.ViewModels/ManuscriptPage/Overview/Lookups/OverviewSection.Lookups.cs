using PaperRoute.ViewModels.ManuscriptPage.Overview.Lookups;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview;

// The Overview's two lookups (#422, build 7, FINDDOI): the section's part for
// them. They are made when first shown or read; they follow the frame and the
// working copy themselves, hold no pending input and stop no Save.
public sealed partial class OverviewSection
{
    private OverviewLookups? _lookups;

    public OverviewLookups Lookups => _lookups ??= new OverviewLookups(_frame, this);

    // For the frame, which tells the lookups when the page shows and hides.
    internal OverviewLookups? LookupsIfMade => _lookups;
}
