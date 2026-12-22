using Avalonia.Controls;
using PaperRoute.ViewModels.ManuscriptPage;

namespace PaperRoute.Desktop.ManuscriptPage;

// The one map from a section of the manuscript page (a tab of its section
// strip, IManuscriptSection) to its view, as PageViews is for pages: the
// page's frame (#424) shows each section through it. Each section puts its
// one arm under its own line "== <Section> (#issue) ==",
// XSection section => new XSectionView { DataContext = section }, so builds
// of two sections never change the same lines. The frame's view calls it
// once per section and keeps the view it makes (ManuscriptPageView).
public static class ManuscriptSectionViews
{
    // A new view for the section, its data context the section; null for a
    // section with no view here.
    public static Control? ViewFor(IManuscriptSection section)
    {
        ArgumentNullException.ThrowIfNull(section);
        return section switch
        {
            // == New manuscript (#425): only if its fields are a section of their own ==

            // == Overview (#424) ==
            ViewModels.ManuscriptPage.Overview.OverviewSection overview => new OverviewView { DataContext = overview },

            // == Authors (#424) ==
            ViewModels.ManuscriptPage.Authors.AuthorsSection authors => new Authors.AuthorsView { DataContext = authors },

            // == Versions (#426) ==
            ViewModels.ManuscriptPage.Versions.VersionsSection versions => new Versions.VersionsView { DataContext = versions },

            // == Submissions (#427) ==
            ViewModels.ManuscriptPage.Submissions.SubmissionsSection submissions => new Submissions.SubmissionsView { DataContext = submissions },

            // == Readiness and Packets (#428) ==
            ViewModels.ManuscriptPage.Readiness.ReadinessSection readiness => new Readiness.ReadinessView { DataContext = readiness },

            // == Route (#429) ==
            ViewModels.ManuscriptPage.Route.RouteSection route => new Route.RouteView { DataContext = route },

            // == Stage panel (#422) ==

            _ => null,
        };
    }
}
