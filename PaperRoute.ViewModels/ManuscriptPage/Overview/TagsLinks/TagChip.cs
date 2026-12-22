using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview.TagsLinks;

// One colour of a chip's Color menu, named as the palette names it.
public sealed record TagColorChoice(TagPalette Color, string Name);

// One tag of the manuscript as its chip shows it (TagChipButton,
// Controls\TagChips.vb:290-365): its text in its colour, removed with Delete
// or Backspace, its x or its menu's Remove Tag, and recoloured from the
// menu's Color list, where the colour it has is checked. A chip stands for
// the tag's text, never an object of the working copy.
public sealed partial class TagChip : ObservableObject
{
    private readonly TypeAndTags _card;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PaletteClass))]
    private TagPalette _palette;

    internal TagChip(TypeAndTags card, string text)
    {
        _card = card;
        Text = text;
    }

    // The eight colours in the palette's order (TagChips.vb:336-341).
    public static IReadOnlyList<TagColorChoice> Colors { get; } =
        [.. Enum.GetValues<TagPalette>().Select(color => new TagColorChoice(color, color.ToString()))];

    public string Text { get; }

    // What a screen reader says of the chip and of its x.
    public string Name => TagsLinksTexts.TagName(Text);

    public string RemoveName => TagsLinksTexts.RemoveTagName(Text);

    // The chip's style class, as the Board's tags have it (TagViewModel).
    public string PaletteClass => ClassOf(Palette);

    // The chip is on while the card may change the tags.
    public bool CanEdit => _card.CanEdit;

    // The chip shows its x: the library can be saved.
    public bool ShowsRemove => _card.IsEditable;

    public static string ClassOf(TagPalette palette) => "tag-" + palette.ToString().ToLowerInvariant();

    // The menu's Color list: the tag takes that colour.
    public void SetColor(TagPalette color) => _card.SetColor(this, color);

    internal void Show(TagPalette palette) => Palette = palette;

    internal void NotifyCommands()
    {
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(ShowsRemove));
        RemoveCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void Remove() => _card.Remove(this);
}
