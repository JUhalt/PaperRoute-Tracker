using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Styles;
using PaperRoute.Desktop.Tests.Legibility;

namespace PaperRoute.Desktop.Tests;

// The guard of #473: Pictures.Save fails a picture of a window that a
// transition wrote to since the window was last waited steady (Easing). The
// bad input is the trial's own: a primary button hovered after its window is
// shown, whose face eases over the hover duration (Button.axaml).
[TestClass]
public sealed class EasingTests
{
    private const string Face = "Button's ContentPresenter \"PART_ContentPresenter\"";

    public TestContext TestContext { get; set; } = null!;

    // Taken at once, while the face eases: refused, naming the face. The
    // running easing is read the moment after the hover, before any frame is
    // drawn: the frames Pictures.Save forces move a transition's clock by real
    // time, so on a slow runner the easing can end inside Save, and only the
    // written value is sure to be in its message.
    [TestMethod]
    public void APictureTakenWhileAValueEasesFails()
    {
        IReadOnlyList<string> atOnce = [];
        (string outcome, bool easing) = Headless.Run(() => HoverAndSave(
            (window, presenter) =>
            {
                atOnce = Easing.Unsteady(window);
                return presenter.IsAnimating(ContentPresenter.BackgroundProperty);
            },
            "easing-teeth-at-once"));

        Assert.IsTrue(easing, "The hover did not start an easing, so this run tests nothing.");
        Assert.Contains($"{Face}.Background: a transition is running", string.Join(Environment.NewLine, atOnce));
        Assert.Contains($"{Face}.Background: a transition wrote to it after the window was last waited steady", outcome);
    }

    // Taken after the easing has ended but with no wait for it: still
    // refused. The guard watches for the cause (the value a transition
    // wrote), not for a moment, so a slow machine on which the easing ends
    // before the picture hides nothing.
    [TestMethod]
    public void APictureAfterAnEasingThatEndedUnwaitedFails()
    {
        (string outcome, bool ended) = Headless.Run(() => HoverAndSave(
            (_, presenter) => BoardWindow.WaitFor(() => !presenter.IsAnimating(ContentPresenter.BackgroundProperty), TimeSpan.FromSeconds(10)),
            "easing-teeth-ended"));

        Assert.IsTrue(ended, "The hover's easing did not end within ten seconds.");
        Assert.Contains($"{Face}.Background: a transition wrote to it after the window was last waited steady", outcome);
        Assert.DoesNotContain("a transition is running", outcome);
    }

    // Waited steady first: saved, and the face holds the hovered token's
    // brush object, its end value.
    [TestMethod]
    public void APictureWaitedSteadyIsSavedAtTheEndValue()
    {
        (string outcome, bool hovered) = Headless.Run(() => HoverAndSave(
            (window, presenter) =>
            {
                Easing.WaitUntilSteady(window);
                return presenter.TryFindResource(ThemeTokens.AccentHoverBrush, presenter.ActualThemeVariant, out object? token)
                    && ReferenceEquals(token, presenter.Background);
            },
            "easing-primary-hovered-light"));

        Assert.IsTrue(File.Exists(outcome), "The picture was refused: " + outcome);
        Assert.IsTrue(hovered, "Once waited steady, the face does not hold the hovered token's brush.");
    }

    // The pointer rests over a button that something covers, as a menu or a
    // panel does, and the cover goes: the button is found under the pointer
    // only when a frame is drawn, and its hover eases from there. The wait
    // draws that frame itself, so the picture, whose own frames come after
    // it, starts no easing.
    [TestMethod]
    public void AHoverFoundOnlyWhenAFrameIsDrawnIsWaitedFor()
    {
        (bool before, bool after) = Headless.Run(() =>
        {
            ThemeCase.Light.Apply(Application.Current!);
            var button = new Button { Content = "+ Add Manuscript", Classes = { "primary" } };
            var cover = new Border { Background = Brushes.White };
            var window = new Window { Width = 300, Height = 120, Content = new Panel { Children = { button, cover } } };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                Point centre = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)
                    ?? throw new AssertFailedException("The button has no place in the window.");
                window.MouseMove(centre, RawInputModifiers.None);
                Easing.WaitUntilSteady(window);
                bool covered = button.IsPointerOver;
                cover.IsVisible = false;

                Easing.WaitUntilSteady(window);

                Pictures.Save(window, "easing-uncovered-button-light", TestContext);
                return (covered, button.IsPointerOver);
            }
            finally
            {
                window.Close();
            }
        });

        Assert.IsFalse(before, "The cover did not hide the button from the pointer, so this run tests nothing.");
        Assert.IsTrue(after, "The button was not found under the pointer, so this run tests nothing.");
    }

    // Shows a primary button, hovers it, runs the step, and saves the
    // picture: returns the picture's path or the guard's message, and what
    // the step returned. Call inside Headless.Run.
    private (string Outcome, bool Step) HoverAndSave(Func<Window, ContentPresenter, bool> step, string name)
    {
        ThemeCase.Light.Apply(Application.Current!);
        var button = new Button { Content = "+ Add Manuscript", Classes = { "primary" } };
        var window = new Window { Width = 300, Height = 120, Content = button };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            ContentPresenter presenter = button.GetVisualDescendants().OfType<ContentPresenter>()
                .Single(part => part.Name == "PART_ContentPresenter" && part.TemplatedParent == button);
            ((IPseudoClasses)button.Classes).Set(":pointerover", true);
            bool result = step(window, presenter);
            try
            {
                return (Pictures.Save(window, name, TestContext), result);
            }
            catch (AssertFailedException refused)
            {
                return (refused.Message, result);
            }
        }
        finally
        {
            window.Close();
        }
    }
}
