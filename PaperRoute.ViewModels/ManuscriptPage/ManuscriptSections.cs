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

        // == Versions (#426, build 11, VERSIONS): key ManuscriptSectionKeys.Versions ==
        yield return new Versions.VersionsSection(frame);

        // == Submissions (#427, build 12, SUBMISSIONS): key ManuscriptSectionKeys.Submissions ==
        yield return new Submissions.SubmissionsSection(frame);

        // == Readiness and Packets (#428) ==
        // (build 13, READINESS: key ManuscriptSectionKeys.Readiness; the Packets part comes with PACKETS)
        yield return new Readiness.ReadinessSection(frame);

        // == Route (#429, build 14, ROUTE): key ManuscriptSectionKeys.Route ==
        yield return new Route.RouteSection(frame);

        // == Stage panel (#422) ==
    }
}

// The sections' keys (IManuscriptSection.Key, PageRequest.Section), in the
// strip's order, the old editor's tab order (EditManuscriptForm's tabs:
// Overview, Authors, Versions, Submissions, then Route): a section gives
// its key from here, and a request that names a section names it from here,
// so a key is spelled once. Overview and Authors keep their own SectionKey
// constants, which these equal. ManuscriptSections.Made gives the sections
// in this order (ManuscriptSectionKeyTests).
public static class ManuscriptSectionKeys
{
    public const string Overview = global::PaperRoute.ViewModels.ManuscriptPage.Overview.OverviewSection.SectionKey;

    public const string Authors = global::PaperRoute.ViewModels.ManuscriptPage.Authors.AuthorsSection.SectionKey;

    public const string Versions = "Versions";

    public const string Submissions = "Submissions";

    // Readiness & Packets, the old editor's fifth tab (#428, build 13, READINESS).
    public const string Readiness = "Readiness";

    // View route on a card asks for it by this key (BoardViewModel.RouteSection).
    public const string Route = global::PaperRoute.ViewModels.Board.BoardViewModel.RouteSection;

    public static IReadOnlyList<string> StripOrder { get; } = [Overview, Authors, Versions, Submissions, Readiness, Route];
}
