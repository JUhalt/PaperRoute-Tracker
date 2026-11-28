using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace PaperRoute.Desktop.Tests.Styles;

// The card and pill classes of Appendix C (Card.axaml, Pill.axaml) as the
// shown style gallery lays them out: a stripe's margin against its card's
// padding, which nothing else ties together, and the values of the classes
// that before were shown only in the gallery's pictures.
[TestClass]
public sealed class CardAndPillClassTests
{
    // Every stripe the gallery draws undoes its card's padding on the left,
    // top and bottom, so it reaches the card's edges (Card.axaml). The
    // stripe's margin is written in Card.axaml and a card's padding comes
    // from CardPadding (Tokens.axaml), so a change to either alone fails
    // here; before this check a stripe 2 px inside its card passed every
    // rule, as the card's own border stays.
    [TestMethod]
    public void EveryStripeUndoesItsCardsPadding()
    {
        (string[] checkedCards, string[] faults) = Headless.Run(() => Shown(StripeFaults));

        CollectionAssert.IsSubsetOf(new[] { "CardStripeDanger", "CardStripeWarning" }, checkedCards, $"The stripes checked: {string.Join(", ", checkedCards)}.");
        Assert.IsEmpty(faults, string.Join(Environment.NewLine, faults));
    }

    // Its teeth: the danger card at 16 px of padding (Appendix C.3's
    // SpaceLgPad), with the stripe's margin left at -14, fails.
    [TestMethod]
    public void AStripeThatMissesItsCardsPaddingFails()
    {
        (_, string[] faults) = Headless.Run(() => Shown(gallery =>
        {
            Find<Border>(gallery, "CardStripeDanger").Padding = new Thickness(16);
            return StripeFaults(gallery);
        }));

        Assert.HasCount(1, faults, string.Join(Environment.NewLine, faults));
        Assert.StartsWith("CardStripeDanger:", faults[0]);
    }

    // The values of the classes no rule reads, from the shown specimens: a
    // selector that stops matching its specimen (a changed nesting under
    // the titled card, for one) leaves the rules passing and fails here.
    [TestMethod]
    public void TheCardAndPillClassesTakeTheirValues()
    {
        string[] faults = Headless.Run(() => Shown(gallery =>
        {
            List<string> found = [];
            Expect(found, "CardTitledTitle's weight", Find<TextBlock>(gallery, "CardTitledTitle").FontWeight, FontWeight.SemiBold);
            Expect(found, "CardCompact's padding", Find<Border>(gallery, "CardCompact").Padding, new Thickness(12, 8));
            Expect(found, "CardSelected's border", Find<Border>(gallery, "CardSelected").BorderThickness, new Thickness(2));
            Expect(found, "CardStripeDanger's clipping", Find<Border>(gallery, "CardStripeDanger").ClipToBounds, true);
            Expect(found, "CardStripeWarning's clipping", Find<Border>(gallery, "CardStripeWarning").ClipToBounds, true);
            Expect(found, "PillIcon's size", Find<Border>(gallery, "PillIcon").Bounds.Size, new Size(28, 28));
            return (string[])[.. found];
        }));

        Assert.IsEmpty(faults, string.Join(Environment.NewLine, faults));
    }

    private static void Expect<T>(List<string> faults, string what, T actual, T expected)
    {
        if (!EqualityComparer<T>.Default.Equals(actual, expected))
        {
            faults.Add($"{what} is {actual}, not {expected}.");
        }
    }

    private static (string[] CheckedCards, string[] Faults) StripeFaults(StyleGallery gallery)
    {
        List<string> checkedCards = [];
        List<string> faults = [];
        foreach (Border stripe in gallery.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("card-stripe")))
        {
            Border? card = stripe.GetVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("card"));
            if (card is null)
            {
                faults.Add($"{stripe.Name}: a stripe outside a card.");
                continue;
            }

            checkedCards.Add(card.Name ?? "(unnamed card)");
            Thickness margin = stripe.Margin;
            Thickness padding = card.Padding;
            if (margin.Left != -padding.Left || margin.Top != -padding.Top || margin.Bottom != -padding.Bottom)
            {
                faults.Add($"{card.Name}: the stripe's margin {margin} does not undo the card's padding {padding} on the left, top and bottom.");
            }

            if (!card.Classes.Contains("striped"))
            {
                faults.Add($"{card.Name}: a card with a stripe lacks the class striped, which clips the stripe to its corners.");
            }
        }

        return ([.. checkedCards], [.. faults]);
    }

    private static T Shown<T>(Func<StyleGallery, T> read)
    {
        var gallery = new StyleGallery();
        var window = new Window
        {
            Width = StyleGallery.ShownWidth,
            Height = StyleGallery.ShownHeight,
            RequestedThemeVariant = ThemeVariant.Light,
            Content = gallery,
        };
        window.Show();
        try
        {
            window.UpdateLayout();
            return read(gallery);
        }
        finally
        {
            window.Close();
        }
    }

    private static T Find<T>(Control root, string name)
        where T : Control =>
        root.GetVisualDescendants().OfType<T>().SingleOrDefault(c => c.Name == name)
            ?? throw new AssertFailedException($"The gallery has no {typeof(T).Name}#{name}.");
}
