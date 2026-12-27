using Avalonia.Data.Converters;
using Avalonia.Media;

namespace PaperRoute.Desktop.Deadlines;

// The kinds' glyphs on a 16-unit grid, drawn as strokes, as today's
// IconGlyph draws them (Controls\IconGlyph.vb: Revision, FollowUp,
// Checklist, Publication, Reminders): a pencil for a revision, an envelope
// for a follow-up, a checked box for preparation, an open book for a
// possible publication, a bell for a reminder.
public static class DeadlineGlyphs
{
    private static readonly Dictionary<string, Geometry> s_glyphs = new(StringComparer.Ordinal)
    {
        ["Revision"] = Geometry.Parse("M3,13 L3,10.5 L10.5,3 L13,5.5 L5.5,13 Z M9,4.5 L11.5,7"),
        ["FollowUp"] = Geometry.Parse("M2.5,4 L13.5,4 L13.5,12 L2.5,12 Z M2.5,4 L8,8.5 L13.5,4"),
        ["Checklist"] = Geometry.Parse("M3,3 L13,3 L13,13 L3,13 Z M5.5,8.2 L7.3,10 L10.7,6"),
        ["Publication"] = Geometry.Parse("M8,4.5 L3,3.5 L3,12 L8,13 M8,4.5 L13,3.5 L13,12 L8,13 M8,4.5 L8,13"),
        ["Reminders"] = Geometry.Parse("M4,11 L4,7 L5.2,4.2 L8,3 L10.8,4.2 L12,7 L12,11 L13,12.5 L3,12.5 Z M6.5,14.5 L9.5,14.5"),
    };

    // DeadlineRowViewModel.KindGlyph to its drawing.
    public static IValueConverter ToGeometry { get; } =
        new FuncValueConverter<string?, Geometry?>(name => name is not null && s_glyphs.TryGetValue(name, out Geometry? glyph) ? glyph : null);

    public static IReadOnlyCollection<string> Names => s_glyphs.Keys;
}
