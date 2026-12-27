using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests;

// A card's route dots given card after card (#634; RouteDotsPanel): a search
// gives the card views on screen other cards, and making every dot again was
// about half of that work. The dots stay, and draw what new ones would.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class RouteDotsReuseTests : StorageCheckedTests
{
    private const RouteDotState Closed = RouteDotState.Closed;
    private const RouteDotState Current = RouteDotState.Current;
    private const RouteDotState Accepted = RouteDotState.Accepted;

    private static readonly IReadOnlyList<RouteDotState[]> s_lists =
    [
        [Current],
        [Closed, Closed, Current],
        [Closed, Closed, Current],
        [Closed, Accepted],
        [],
        [Accepted],
        [Closed, Closed, Closed, Closed, Closed, Current],
        [Current],
    ];

    [TestMethod]
    public void DotsGivenCardAfterCardDrawWhatNewOnesDraw() => Headless.Run(() =>
    {
        var reused = new RouteDotsPanel();
        var fresh = new ContentControl();
        var window = new Window { Width = 400, Height = 200, Content = new StackPanel { Children = { reused, fresh } } };
        window.Show();
        try
        {
            for (int step = 0; step < s_lists.Count; step++)
            {
                var made = new RouteDotsPanel { Dots = s_lists[step] };
                fresh.Content = made;
                reused.Dots = s_lists[step];
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();

                Assert.AreEqual(s_lists[step].Length, Shown(reused).Count, $"Step {step}: the dots shown.");
                Assert.AreEqual(Describe(made), Describe(reused), $"Step {step}: as new dots.");
            }
        }
        finally
        {
            window.Close();
        }
    });

    [TestMethod]
    public void ASearchKeepsTheDotsOfTheCardViewsAndDrawsEachCardsOwn()
    {
        string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "PaperRoute-Dots-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            LargeLibraryFixture.Create(root, 160);
            using var session = new DiskLibrarySession(
                System.IO.Path.Combine(root, "data"),
                System.IO.Path.Combine(root, "library"),
                System.IO.Path.Combine(root, "settings"),
                LibraryKind.Example,
                LargeLibraryFixture.Today);
            session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Headless.Run(() =>
            {
                using BoardWindow board = BoardWindow.Show(session);
                string tag = board.Board.Shelves[0].Cards.SelectMany(card => card.Tags)
                    .GroupBy(found => found.Text, StringComparer.Ordinal)
                    .OrderByDescending(group => group.Count())
                    .ThenBy(group => group.Key, StringComparer.Ordinal)
                    .First().Key;
                int given = 0;
                foreach (string search in new[] { tag, string.Empty, tag })
                {
                    var before = board.Cards("PipelineShelf").ToDictionary(view => view, view => (view.DataContext, Dots: Dots(view)));
                    board.Board.SearchText = search;
                    board.Board.Render();
                    Dispatcher.UIThread.RunJobs();
                    board.Window.UpdateLayout();

                    foreach (CardView view in board.Cards("PipelineShelf"))
                    {
                        var card = (CardViewModel)view.DataContext!;
                        Assert.AreEqual(
                            string.Join(" ", card.RouteDots).ToLowerInvariant(),
                            string.Join(" ", Dots(view).Where(dot => dot.IsEffectivelyVisible).Select(StateOf)),
                            $"The dots of \"{card.Title}\" with the search \"{search}\".");
                        if (before.TryGetValue(view, out var had) && !ReferenceEquals(had.DataContext, card))
                        {
                            given++;
                            CollectionAssert.IsSubsetOf(had.Dots, Dots(view), "The search made a dot of a card view on screen again.");
                        }
                    }
                }

                Assert.IsGreaterThan(0, given, "The search gave no card view another card, so nothing was put to the test.");
            });
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static List<Ellipse> Dots(CardView view) =>
        [.. view.FindControl<Control>("RouteDots")!.GetVisualDescendants().OfType<Ellipse>()];

    private static List<Ellipse> Shown(RouteDotsPanel panel) => [.. panel.Children.OfType<Ellipse>().Where(dot => dot.IsVisible)];

    private static string StateOf(Ellipse dot) => dot.Classes.Single(name => name is "closed" or "current" or "accepted");

    private static string Describe(RouteDotsPanel panel) => panel.DesiredSize + ": " + string.Join(
        "; ",
        Shown(panel).Select(dot => $"{StateOf(dot)} {dot.Bounds} fill {dot.Fill} stroke {dot.Stroke} {dot.StrokeThickness}"));
}
