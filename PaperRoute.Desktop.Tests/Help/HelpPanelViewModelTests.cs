using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage.Authors;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Help;
using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Readiness;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.Settings;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Help;

// The Help panel's rules with no window (#435, build 20, HELP): the topics,
// the links and Back, the search, and the topic of each page.
[TestClass]
public sealed class HelpPanelViewModelTests
{
    private const string One = "one.md";
    private const string Two = "two.md";

    // Two short topics that link to each other, to a heading and to the web.
    private static readonly Guide s_guide = new(new Dictionary<string, string>
    {
        [Guide.IndexFile] = "# Pages\n\n- [First](one.md)\n- [Second](two.md)\n",
        [One] = "## First\n\nA route and a [second](two.md#part), or [below](#below).\n\n### Below\n\nThe Route again.\n",
        [Two] = "## Second\n\n### Part\n\n- a route\n- [the web](https://example.org/x)\n- [a file](file://x/y)\n- [nowhere](three.md)\n",
    });

    private readonly List<string> _opened = [];
    private bool _opens = true;

    [TestMethod]
    public void OpensAtAPlaceAndClosesAfresh()
    {
        HelpPanelViewModel panel = Panel();
        Assert.IsFalse(panel.IsOpen);
        panel.Open(new HelpPlace(Two, "part"));
        Assert.IsTrue(panel.IsOpen);
        Assert.AreEqual("Second", panel.Topic?.Title);
        Assert.AreEqual("Part", panel.Arrival?.Text?.Text, "The panel did not go to the heading.");
        Assert.IsTrue(panel.Arrival!.TakesKeyboard, "Opening takes the keyboard into the panel.");
        Assert.IsFalse(panel.BackCommand.CanExecute(null), "There is nothing to go back to.");

        panel.TopicsCommand.Execute(null);
        panel.FindText = "route";
        panel.CloseCommand.Execute(null);
        Assert.IsFalse(panel.IsOpen);
        panel.Open(new HelpPlace("missing.md"));
        Assert.IsTrue(panel.ShowsTopics, "A place that is not there opens the list of topics.");
        Assert.IsFalse(panel.BackCommand.CanExecute(null), "Back leads out of the last time Help was open.");
        Assert.AreEqual(string.Empty, panel.FindText);
        Assert.AreEqual(string.Empty, panel.Line);
    }

    [TestMethod]
    public void TopicsLinksAndBackMoveThroughTheGuide()
    {
        HelpPanelViewModel panel = Panel();
        panel.Open(HelpPlaces.Contents);
        CollectionAssert.AreEqual(new[] { One, Two }, panel.Topic!.Blocks.OfType<GuideList>().Single().Items.Select(item => item.Text.Spans.Single().Link).ToArray());
        Assert.IsFalse(panel.TopicsCommand.CanExecute(null), "Topics is off on the list itself.");

        panel.FollowLinkCommand.Execute(One);
        Assert.AreEqual("First", panel.Topic?.Title);
        Assert.IsNull(panel.Arrival?.Text, "A topic opens at its top.");
        panel.FollowLinkCommand.Execute("#below");
        Assert.AreEqual("Below", panel.Arrival?.Text?.Text);
        panel.Position = 250;
        panel.FollowLinkCommand.Execute("two.md#part");
        Assert.AreEqual("Second", panel.Topic?.Title);
        panel.BackCommand.Execute(null);
        Assert.AreEqual("First", panel.Topic?.Title);
        Assert.AreEqual(250, panel.Arrival?.Position, "Back returns to where the topic was left.");
        panel.BackCommand.Execute(null);
        panel.BackCommand.Execute(null);
        Assert.IsTrue(panel.ShowsTopics);
        Assert.IsFalse(panel.BackCommand.CanExecute(null));

        panel.FollowLinkCommand.Execute("three.md");
        Assert.IsTrue(panel.ShowsTopics, "A link that leads nowhere stays.");
        Assert.IsEmpty(_opened, "A link of the guide opened something.");
    }

    // 1.0.x's Find Next (HelpForm.vb): capitals or not, on from match to match
    // and round again; the words of a search that finds nothing are its own.
    [TestMethod]
    public void FindNextGoesFromMatchToMatchAndRound()
    {
        HelpPanelViewModel panel = Panel();
        int asked = 0;
        panel.FindRequested += (_, _) => asked++;
        panel.Open(new HelpPlace(Two));
        panel.FindNextCommand.Execute(null);
        Assert.AreEqual(1, asked, "Find Next with nothing typed goes to the box.");

        panel.FindText = " ROUTE ";
        var lines = new List<string>();
        for (int press = 0; press < 4; press++)
        {
            panel.FindNextCommand.Execute(null);
            lines.Add(panel.Line + " @" + panel.Arrival!.Start);
            Assert.AreEqual(5, panel.Arrival.Length);
            Assert.IsFalse(panel.Arrival.TakesKeyboard, "The keyboard stays in the box, so Enter goes on.");
        }

        CollectionAssert.AreEqual(new[] { "Match 3 of 3, in Second @2", "Match 1 of 3, in First @2", "Match 2 of 3, in First @4", "Match 3 of 3, in Second @2" }, lines);
        panel.BackCommand.Execute(null);
        Assert.AreEqual("Second", panel.Topic?.Title, "Back returns to where the search began.");
        Assert.IsFalse(panel.BackCommand.CanExecute(null), "Each match was a step back.");

        panel.FindText = "zebra";
        Assert.AreEqual(string.Empty, panel.Line, "Typing clears the line.");
        panel.FindNextCommand.Execute(null);
        Assert.AreEqual("PaperRoute could not find 'zebra' in the local User Guide.", panel.Line);
    }

    [TestMethod]
    public void AWebLinkOpensOnlyThroughTheWindow()
    {
        HelpPanelViewModel panel = Panel();
        panel.Open(new HelpPlace(Two));
        Assert.IsEmpty(_opened, "Opening Help opened a web page.");
        panel.FollowLinkCommand.Execute("https://example.org/x");
        CollectionAssert.AreEqual(new[] { "https://example.org/x" }, _opened);
        Assert.AreEqual("Second", panel.Topic?.Title);
        Assert.AreEqual(string.Empty, panel.Line);

        panel.FollowLinkCommand.Execute("file://x/y");
        Assert.HasCount(1, _opened, "An address that is no web page was opened.");
        Assert.AreEqual(HelpPanelViewModel.CouldNotOpenLink, panel.Line);

        panel.OpenOnGitHubCommand.Execute(null);
        Assert.AreEqual("https://github.com/JUhalt/PaperRoute-Tracker/blob/master/docs/guide-v11/two.md", _opened[^1]);
        _opens = false;
        panel.OpenOnGitHubCommand.Execute(null);
        Assert.AreEqual(HelpPanelViewModel.CouldNotOpenLink, panel.Line, "A browser that did not open is said.");
    }

    [TestMethod]
    public void TheExampleIsOfferedOnlyWhereItOpens()
    {
        Assert.IsFalse(Panel().ShowsExample);
        int opened = 0;
        var panel = new HelpPanelViewModel(() => s_guide, _ => Task.FromResult(true), new RelayCommand(() => opened++));
        Assert.IsTrue(panel.ShowsExample);
        panel.OpenExampleCommand!.Execute(null);
        Assert.AreEqual(1, opened);
    }

    // The whole topic as it is copied.
    [TestMethod]
    public void ATopicIsCopiedAsText()
    {
        Assert.AreEqual(
            string.Join(Environment.NewLine, "First", "", "A route and a second, or below.", "", "Below", "", "The Route again."),
            s_guide.Topic(One)!.PlainText());
    }

    // F1 on each page, each tab of Settings, each view of the Library, and
    // each section of the manuscript page.
    [TestMethod]
    public void HelpOpensAtTheTopicOfThePageShown()
    {
        var session = new MemorySession([Papers.Paper("Only paper")], Papers.Today);
        List<string> rows = Headless.Run(() =>
        {
            var found = new List<string>();
            ShellViewModel shell = App.CreateShell(session);
            void Ask(string where)
            {
                shell.ShowHelpCommand.Execute(null);
                HelpPlace place = HelpPlaces.For(shell.CurrentPage, shell.Navigator.Current?.Page);
                found.Add($"{where}: {place.File}{(place.Anchor is null ? string.Empty : "#" + place.Anchor)}, {(shell.Help.IsOpen ? "open" : "closed")} at {shell.Help.Topic?.File}");
                shell.ShowHelpCommand.Execute(null);
                if (shell.Help.IsOpen)
                {
                    found.Add(where + ": F1 again did not close it");
                }
            }

            void Go(PageRequest request) => Assert.IsTrue(shell.Navigator.GoAsync(request).GetAwaiter().GetResult(), request.ToString());

            Go(new PageRequest(PageKey.Board));
            Ask("Board");
            Go(new PageRequest(PageKey.Library));
            Ask("Library");
            ((LibraryViewModel)shell.CurrentPage).SelectedViewIndex = LibraryViewModel.AuthorsView;
            Ask("Library, Authors & Affiliations");
            foreach (PageKey page in new[] { PageKey.Journals, PageKey.Deadlines, PageKey.Insights, PageKey.ImportExport, PageKey.Settings })
            {
                Go(new PageRequest(page));
                Ask(page.Name);
            }

            var settings = (SettingsPageViewModel)shell.CurrentPage;
            for (int tab = 1; tab < settings.Tabs.Count; tab++)
            {
                settings.SelectedTabIndex = tab;
                Ask("Settings, " + settings.SelectedTab.Key);
            }

            Go(new PageRequest(PageKey.Manuscript, session.Manuscripts[0].Id));
            var manuscript = (ManuscriptEditorViewModel)shell.CurrentPage;
            foreach (IManuscriptSection section in manuscript.Sections)
            {
                manuscript.ShowSection(section.Key);
                Ask("Manuscript, " + section.Key);
            }

            return found;
        });

        string[] expected =
        [
            "Board: index.md, open at index.md",
            "Library: library.md, open at library.md",
            "Library, Authors & Affiliations: authors-affiliations.md, open at authors-affiliations.md",
            "Journals: journals.md, open at journals.md",
            "Deadlines: deadlines.md, open at deadlines.md",
            "Insights: insights.md, open at insights.md",
            "ImportExport: import-export.md, open at import-export.md",
            "Settings: settings.md#general, open at settings.md",
            "Settings, AttentionReminders: settings.md#attention--reminders, open at settings.md",
            "Settings, OnlineServices: settings.md#online-services, open at settings.md",
            "Settings, AiAssistant: settings.md#ai-assistant, open at settings.md",
            "Manuscript, Overview: manuscript-page.md#overview, open at manuscript-page.md",
            "Manuscript, Authors: manuscript-page.md#authors, open at manuscript-page.md",
            "Manuscript, Versions: manuscript-page.md#versions, open at manuscript-page.md",
            "Manuscript, Submissions: manuscript-page.md#submissions, open at manuscript-page.md",
            "Manuscript, Readiness: readiness.md, open at readiness.md",
            "Manuscript, Route: manuscript-page.md#route, open at manuscript-page.md",
        ];
        Assert.AreEqual(string.Join(Environment.NewLine, expected), string.Join(Environment.NewLine, rows));
    }

    // Readiness and packets share one section of the manuscript page: help is
    // about packets while one is open, or while one version's are shown.
    [TestMethod]
    public void HelpIsAboutPacketsWhileAPacketIsOpen()
    {
        Manuscript paper = Papers.Paper("Only paper");
        paper.Versions.Add(new ManuscriptVersion { Label = "First draft" });
        var session = new AuthorsTestSession([paper], new AuthorLibraryData());
        string files = Headless.Run(() =>
        {
            ShellViewModel shell = App.CreateShell(session);
            Assert.IsTrue(shell.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, paper.Id, ReadinessSection.SectionKey)).GetAwaiter().GetResult());
            var page = (ManuscriptEditorViewModel)shell.CurrentPage;
            PacketsList packets = page.Sections.OfType<ReadinessSection>().Single().Packets;
            var found = new List<string>();
            void Ask() => found.Add(HelpPlaces.For(shell.CurrentPage, shell.Navigator.Current?.Page).File);

            Ask();
            packets.NewPacketCommand.Execute(null);
            Assert.IsTrue(packets.IsEditingPacket, "No new packet was opened: " + packets.WhyNoWrite + packets.Message);
            Ask();
            packets.Editor!.CancelCommand.Execute(null);
            Ask();
            page.ShowPackets(new PacketScope(VersionId: paper.Versions[0].Id));
            Ask();
            packets.ShowAllCommand.Execute(null);
            Ask();
            return string.Join(" ", found);
        });
        Assert.AreEqual("readiness.md packets.md readiness.md packets.md readiness.md", files);
    }

    private HelpPanelViewModel Panel() => new(() => s_guide, address =>
    {
        _opened.Add(address.ToString());
        return Task.FromResult(_opens);
    });
}
