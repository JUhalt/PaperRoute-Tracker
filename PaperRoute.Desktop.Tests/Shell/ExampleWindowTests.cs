using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Startup.OwnLibrary;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Startup.OwnLibrary;

namespace PaperRoute.Desktop.Tests.Shell;

// The target catalog's Window/ExampleLibrary (#435): the surface the sweeps
// walk is the example's window, not one more Board. OwnLibraryWindowTests
// opens the window through start-up and presses its button.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class ExampleWindowTests : StorageCheckedTests
{
    public TestContext TestContext { get; set; } = null!;

    // Fails when the catalog has no such surface; when what it shows lacks
    // the example's banner, its words or Return to My Library, or the rest of
    // the window (the rail's pages, the example's cards); when the strip says
    // that the library is still loading; when the window it is taken from is
    // not titled for the example; or when a library that is not the example
    // would be shown.
    [TestMethod]
    public void TheExampleWindowSurfaceShowsWhatSetsItApart()
    {
        SweepSubject subject = Sweep.Subjects.Single(candidate => candidate.Name == "Window/ExampleLibrary");
        Assert.AreEqual(TargetSurfaceCatalog.ExampleLibrary, subject.Library);
        string? title = null;
        SweepSubject titled = subject with
        {
            Create = session =>
            {
                MainWindow main = ExampleWindowSurfaces.Window(session);
                title = main.Title;
                return ExampleWindowSurfaces.Content(main);
            },
        };
        (string banner, string text, string back, int pages, int cards, string status) = Sweep.Show(titled, ThemeCase.Light, (window, view) =>
        {
            Pictures.Save(window, "example-window-surface-light", TestContext);
            Control[] shown = [.. view.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible)];
            Control Named(string name) => shown.Single(control => control.Name == name);
            return (
                AutomationProperties.GetName(Named("Banner")) ?? string.Empty,
                ((TextBlock)Named("BannerText")).Text ?? string.Empty,
                AutomationProperties.GetName(Named(LibraryWindowDressing.ReturnButtonName)) ?? string.Empty,
                shown.OfType<RadioButton>().Count(item => item.GroupName == "RailPages"),
                shown.OfType<CardView>().Count(),
                ((ShellViewModel)view.DataContext!).NoticeStrip.Status);
        });
        Assert.AreEqual(ShellViewModel.ExampleWindowTitle, title);
        Assert.AreEqual(ShellViewModel.ExampleBannerName, banner);
        Assert.AreEqual(ShellViewModel.ExampleBannerText, text);
        Assert.AreEqual(LibraryWindowIdentity.ReturnText, back);
        Assert.IsGreaterThan(1, pages, "The surface has no rail.");
        Assert.AreEqual(5, cards, "The surface does not show the example's five Pipeline cards.");
        Assert.AreNotEqual(ShellViewModel.LoadingText, status, "The strip says that the library is still loading.");
        TestContext.WriteLine($"{pages} rail pages, {cards} cards, the strip says \"{status}\".");

        MemorySession own = new([Papers.Paper("First paper")], Papers.Today) { Kind = LibraryKind.Own };
        Headless.Run(() => Assert.ThrowsExactly<InvalidOperationException>(() => ExampleWindowSurfaces.Window(own)));
    }
}
