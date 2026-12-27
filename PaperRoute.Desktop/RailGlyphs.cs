using Avalonia.Data.Converters;
using Avalonia.Media;

namespace PaperRoute.Desktop;

// The rail's line icons on a 16-unit grid, as RailPainter.DrawGlyph draws them
// today (ManuscriptPipeline\Controls\RailItems.vb:144-227), turned into path
// data: rectangles as closed paths, GDI+ arcs as SVG arcs, curves as Béziers.
// The view strokes them in the item's ink at 1.5 px with round caps.
public static class RailGlyphs
{
    private const string OnlineCloud = "M4.5,13 A3,3 0 0 1 4.5,7 M4,7.5 A4,4 0 0 1 12,7.5 M12,6.5 A2.5,3.25 0 0 1 12,13 M4.5,13 L12,13";

    private static readonly Dictionary<string, string> s_paths = new(StringComparer.Ordinal)
    {
        ["Board"] = "M1.5,2.5 H5.5 V13.5 H1.5 Z M6.5,2.5 H10.5 V9.5 H6.5 Z M11.5,2.5 H14.5 V11.5 H11.5 Z",
        ["Library"] = "M2,4 L14,4 M2,8 L14,8 M2,12 L14,12",
        ["Journals"] = "M3,2.5 L12.5,2.5 L12.5,13.5 L4,13.5 L3,12.5 Z M5.5,5.5 L10,5.5",
        ["Deadlines"] = "M2,3 H14 V14 H2 Z M2,6.5 L14,6.5 M5.5,1.5 L5.5,4.5 M10.5,1.5 L10.5,4.5",
        ["Insights"] = "M2,13.5 L14,13.5 M3.5,8 H5.5 V13 H3.5 Z M7,3 H9 V13 H7 Z M10.5,6 H12.5 V13 H10.5 Z",
        ["ImportExport"] = "M5,2.5 L5,11.5 M2.5,9 L5,11.5 L7.5,9 M11,13.5 L11,4.5 M8.5,7 L11,4.5 L13.5,7",
        ["Online"] = OnlineCloud,

        // == The rail's collapse and Online button (#420, build 5, RAILLOOK): Offline, CollapseRail, ExpandRail ==
        // The cloud struck through while working offline, and the collapse
        // control's two chevrons each way (RailItems.vb:192-197, 199-208).
        ["Offline"] = OnlineCloud + " M2,2 L14,14",
        ["CollapseRail"] = "M8.5,4 L4.5,8 L8.5,12 M12.5,4 L8.5,8 L12.5,12",
        ["ExpandRail"] = "M3.5,4 L7.5,8 L3.5,12 M7.5,4 L11.5,8 L7.5,12",


        // A cog: six teeth joined by one closed outline, and the hole. 1.0.x
        // draws a ring with eight loose rays, which reads as a sun.
        ["Settings"] =
            "M5.9,8 A2.1,2.1 0 1 1 10.1,8 A2.1,2.1 0 1 1 5.9,8 Z " +
            "M6.4,3.37 L6.7,1.32 A6.8,6.8 0 0 1 9.3,1.32 L9.6,3.37 A4.9,4.9 0 0 1 11.21,4.3 " +
            "L13.13,3.54 A6.8,6.8 0 0 1 14.43,5.79 L12.81,7.07 A4.9,4.9 0 0 1 12.81,8.93 " +
            "L14.43,10.21 A6.8,6.8 0 0 1 13.13,12.46 L11.21,11.7 A4.9,4.9 0 0 1 9.6,12.63 " +
            "L9.3,14.68 A6.8,6.8 0 0 1 6.7,14.68 L6.4,12.63 A4.9,4.9 0 0 1 4.79,11.7 " +
            "L2.87,12.46 A6.8,6.8 0 0 1 1.57,10.21 L3.19,8.93 A4.9,4.9 0 0 1 3.19,7.07 " +
            "L1.57,5.79 A6.8,6.8 0 0 1 2.87,3.54 L4.79,4.3 A4.9,4.9 0 0 1 6.4,3.37 Z",
        ["Help"] =
            "M2,8 A6,6 0 1 1 14,8 A6,6 0 1 1 2,8 " +
            "M6.4,6.3 C6.4,4.3 9.8,4.3 9.6,6.6 C9.4,8 8,8 8,9.6 M8,11.4 L8,11.6",
    };

    // The glyph names the rail uses.
    public static IReadOnlyCollection<string> Names => s_paths.Keys;

    // Binds a RailItemViewModel.Glyph to a Path's Data; null for an unknown name.
    public static FuncValueConverter<string?, Geometry?> ToGeometry { get; } = new(GeometryOf);

    // A new geometry for a glyph, or null. Not cached: a geometry is an
    // AvaloniaObject, bound to the thread that made it.
    public static Geometry? GeometryOf(string? name) =>
        name is not null && s_paths.TryGetValue(name, out string? data) ? Geometry.Parse(data) : null;
}
