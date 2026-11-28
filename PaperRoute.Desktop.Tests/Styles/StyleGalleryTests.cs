using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace PaperRoute.Desktop.Tests.Styles;

// The style gallery saved as two pictures, Light and Dark, for the maintainer
// to look at (d1 8, step 6). The pictures land in TestResults\pictures, which
// the CI trial job uploads; the only assertion is that they are not blank.
[TestClass]
public sealed class StyleGalleryTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void TheStyleGalleryIsSavedInLight() => SaveGallery(ThemeVariant.Light, "style-gallery-light");

    [TestMethod]
    public void TheStyleGalleryIsSavedInDark() => SaveGallery(ThemeVariant.Dark, "style-gallery-dark");

    // Every named control of the gallery lies inside the window it is shown
    // in, at ShownWidth by ShownHeight, so no specimen is cut off a picture
    // or a sweep (StyleGallery). A row added past the foot of a column fails
    // here, and the pull request that adds it grows the shown size.
    [TestMethod]
    public void EverySpecimenFitsTheShownSize()
    {
        string[] outside = Headless.Run(() => NamedControlsOutside(StyleGallery.ShownHeight));

        Assert.IsEmpty(outside, $"Named controls of the gallery outside its {StyleGallery.ShownWidth} x {StyleGallery.ShownHeight} window:{Environment.NewLine}{string.Join(Environment.NewLine, outside)}");
    }

    // Its teeth: at the height the gallery was shown at before the card and
    // pill classes were added (900), the foot of the right column, the icon
    // pill among it, falls outside.
    [TestMethod]
    public void ASpecimenPastTheShownSizeFails()
    {
        string[] outside = Headless.Run(() => NamedControlsOutside(900));

        Assert.IsTrue(outside.Any(line => line.StartsWith("Border#PillIcon ", StringComparison.Ordinal)), string.Join(Environment.NewLine, outside));
    }

    // The gallery's named controls whose bounds, in the window's
    // coordinates, reach past the window's client area, shown at ShownWidth
    // by the given height. Sizes come from layout alone, which nothing
    // eases, so they are read once the window is laid out.
    private static string[] NamedControlsOutside(int height)
    {
        var gallery = new StyleGallery();
        var window = new Window
        {
            Width = StyleGallery.ShownWidth,
            Height = height,
            RequestedThemeVariant = ThemeVariant.Light,
            Content = gallery,
        };
        window.Show();
        try
        {
            window.UpdateLayout();
            Size client = window.ClientSize;
            List<string> outside = [];
            foreach (Control control in gallery.GetVisualDescendants().OfType<Control>())
            {
                if (string.IsNullOrEmpty(control.Name) || !control.IsEffectivelyVisible)
                {
                    continue;
                }

                Point? origin = control.TranslatePoint(default, window);
                if (origin is null)
                {
                    outside.Add($"{control.GetType().Name}#{control.Name} (not placed in the window)");
                    continue;
                }

                var bounds = new Rect(origin.Value, control.Bounds.Size);
                if (bounds.X < 0 || bounds.Y < 0 || bounds.Right > client.Width || bounds.Bottom > client.Height)
                {
                    outside.Add($"{control.GetType().Name}#{control.Name} {bounds}");
                }
            }

            return [.. outside];
        }
        finally
        {
            window.Close();
        }
    }
    private void SaveGallery(ThemeVariant variant, string name)
    {
        string path = Headless.Run(() =>
        {
            var gallery = new StyleGallery();
            var window = new Window
            {
                Width = StyleGallery.ShownWidth,
                Height = StyleGallery.ShownHeight,
                RequestedThemeVariant = variant,
                Content = gallery,
            };
            window.Bind(Window.BackgroundProperty, window.GetResourceObservable("BoardBackgroundBrush"));
            window.Show();
            try
            {
                gallery.FocusTheFocusedButton();
                // The specimens take their states once shown, and a transition may write to one (#473).
                Easing.WaitUntilSteady(window);
                return Pictures.Save(window, name, TestContext);
            }
            finally
            {
                window.Close();
            }
        });

        Assert.IsTrue(File.Exists(path), $"No picture at {path}.");
    }
}
