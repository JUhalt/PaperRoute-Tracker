using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Readiness;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.Settings;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Help;

// Where in the guide each page's help is: what F1 and the rail's Help open on
// it, and what the links to the guide open. GuideTests opens every one.
public static class HelpPlaces
{
    public static readonly HelpPlace Contents = new(Guide.IndexFile);

    // The welcome's Read the Quick Start (Form1.Welcome.vb).
    public static readonly HelpPlace QuickStart = new("quick-start.md");

    // "How to choose a journal" (EditManuscriptForm.vb:1893, JournalCandidateForm.vb:206).
    public static readonly HelpPlace ChoosingAJournal = new("choosing-a-journal.md");

    public static readonly HelpPlace Board = new("board.md");

    public static readonly HelpPlace Library = new("library.md");

    public static readonly HelpPlace AuthorsAffiliations = new("authors-affiliations.md");

    public static readonly HelpPlace Journals = new("journals.md");

    public static readonly HelpPlace Deadlines = new("deadlines.md");

    public static readonly HelpPlace Insights = new("insights.md");

    public static readonly HelpPlace ImportExport = new("import-export.md");

    public static readonly HelpPlace SettingsGeneral = new("settings.md", "general");

    public static readonly HelpPlace SettingsAttention = new("settings.md", "attention--reminders");

    // "What PaperRoute sends, and when" (SettingsForm.vb:894).
    public static readonly HelpPlace SettingsOnline = new("settings.md", "online-services");

    // "What the AI assistant sends" (SettingsForm.vb:1149).
    public static readonly HelpPlace SettingsAssistant = new("settings.md", "ai-assistant");

    public static readonly HelpPlace ManuscriptOverview = new("manuscript-page.md", "overview");

    public static readonly HelpPlace ManuscriptAuthors = new("manuscript-page.md", "authors");

    public static readonly HelpPlace ManuscriptVersions = new("manuscript-page.md", "versions");

    public static readonly HelpPlace ManuscriptSubmissions = new("submissions.md");

    public static readonly HelpPlace ReviewerResponses = new("reviewer-responses.md");

    public static readonly HelpPlace Correspondence = new("correspondence.md");

    public static readonly HelpPlace Readiness = new("readiness.md");

    public static readonly HelpPlace Packets = new("packets.md");

    public static readonly HelpPlace ManuscriptRoute = new("manuscript-page.md", "route");

    // == The Mac's menu bar (#439, build 24, MACMENU): Help > Keyboard Shortcuts ==
    public static readonly HelpPlace Keyboard = new("keyboard.md");

    // Every place above, for the test that opens each.
    public static IReadOnlyList<HelpPlace> All { get; } =
    [
        Contents, QuickStart, ChoosingAJournal, Board, Library, AuthorsAffiliations, Journals, Deadlines, Insights, ImportExport,
        SettingsGeneral, SettingsAttention, SettingsOnline, SettingsAssistant,
        ManuscriptOverview, ManuscriptAuthors, ManuscriptVersions, ManuscriptSubmissions, ReviewerResponses, Correspondence, Readiness, Packets, ManuscriptRoute,
        Keyboard,
    ];

    // The place for the page shown: the part of it a person is on, where the
    // page has parts, else the page's own topic.
    public static HelpPlace For(IPage page, PageKey? shown)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page switch
        {
            LibraryViewModel { IsAuthorsView: true } => AuthorsAffiliations,
            SettingsPageViewModel settings => settings.SelectedTab.Key switch
            {
                SettingsTabKey.AttentionReminders => SettingsAttention,
                SettingsTabKey.OnlineServices => SettingsOnline,
                SettingsTabKey.AiAssistant => SettingsAssistant,
                _ => SettingsGeneral,
            },
            ManuscriptEditorViewModel manuscript => ForSection(manuscript.SelectedSection),
            _ => ForPage(shown),
        };
    }

    private static HelpPlace ForSection(IManuscriptSection? section) => section switch
    {
        SubmissionsSection { ShowsResponses: true } => ReviewerResponses,
        SubmissionsSection { ShowsCorrespondence: true } => Correspondence,

        // Readiness and packets share one section: a packet being worked on,
        // or the packets of one version or submission, asks for packets.
        ReadinessSection { Packets: { IsEditing: true } or { IsScoped: true } } => Packets,
        _ => section?.Key switch
        {
            ManuscriptSectionKeys.Authors => ManuscriptAuthors,
            ManuscriptSectionKeys.Versions => ManuscriptVersions,
            ManuscriptSectionKeys.Submissions => ManuscriptSubmissions,
            ManuscriptSectionKeys.Readiness => Readiness,
            ManuscriptSectionKeys.Route => ManuscriptRoute,
            _ => ManuscriptOverview,
        },
    };

    private static HelpPlace ForPage(PageKey? shown) => shown switch
    {
        { } page when page == PageKey.Board => Board,
        { } page when page == PageKey.Library => Library,
        { } page when page == PageKey.Journals => Journals,
        { } page when page == PageKey.Deadlines => Deadlines,
        { } page when page == PageKey.Insights => Insights,
        { } page when page == PageKey.ImportExport => ImportExport,
        { } page when page == PageKey.Settings => SettingsGeneral,
        { } page when page == PageKey.Manuscript => ManuscriptOverview,
        _ => Contents,
    };
}
