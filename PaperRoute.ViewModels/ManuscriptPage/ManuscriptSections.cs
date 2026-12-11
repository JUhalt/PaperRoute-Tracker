using PaperRoute.ViewModels.ManuscriptPage.Overview;

namespace PaperRoute.ViewModels.ManuscriptPage;

// The manuscript page's sections, in the strip's order (build 9's design,
// 2.2; D13: only built sections are given). Each section's build adds its one
// line under its own anchor, and its view's arm under the same anchor in
// ManuscriptSectionViews, so builds of two sections never change the same
// lines. The frame makes them with itself (ManuscriptEditorViewModel.ForShell).
public static class ManuscriptSections
{
    public static IEnumerable<IManuscriptSection> For(ManuscriptEditorViewModel frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return Made(frame);
    }

    private static IEnumerable<IManuscriptSection> Made(ManuscriptEditorViewModel frame)
    {
        // == New manuscript (#425): only if its fields are a section of their own ==

        // == Overview (#424) ==
        yield return new OverviewSection(frame);

        // == Authors (#424) ==
        yield return new Authors.AuthorsSection(frame);

        // == Versions (#426) ==

        // == Submissions (#427) ==

        // == Readiness and Packets (#428) ==

        // == Route (#429) ==

        // == Stage panel (#422) ==
    }
}
