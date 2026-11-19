namespace Kerf.Swarf.App.Views;

/// <summary>Something a maker may look for that Swarf hasn't got: the words for it, what the palette says, and the
/// items (by operation id or command title) that are the way round it today, if any.</summary>
public sealed record PaletteAbsence(IReadOnlyList<string> Words, string Message, IReadOnlyList<string> Ways);

/// <summary>
/// The words for what Swarf hasn't got yet (wrong must be loud): searched for, the palette says so plainly rather
/// than offering a near-match as if it were the answer ("spline" is two typing errors from Split). Each was checked
/// against the operations and commands when it was listed; a test fails as soon as one of them matches a real
/// operation or command by title or synonym, so the list can't go stale quietly.
/// </summary>
public static class PaletteAbsent
{
    public static readonly IReadOnlyList<PaletteAbsence> Table =
    [
        new(["thread", "threads", "threaded", "tapped"],
            "Swarf has no thread operation yet. You can model a thread by sweeping its profile along a Helix (the guide's " +
            "“Sweep a pipe or a spring” shows how); for a screw's clearance hole, use Hole.",
            ["outline.helix", "op.sweep", "op.hole"]),
        new(["import", "stl import", "step import", "dxf", "svg"],
            "Swarf can't import STEP, STL, DXF, SVG or other files yet; every part is made from its nodes. Open… opens " +
            "Swarf's own graphs. The guide's “Importing” page says what you can do with a file from elsewhere.",
            ["Open…", "Open the guide"]),
        new(["measure", "measuring", "ruler", "inspect"],
            "Swarf has no measuring tool yet. A node's result shows a solid's volume or a sketch's area, and in a sketch " +
            "the dimensions (Distance, Length, Radius…) set sizes rather than read them.",
            []),
        new(["trim", "extend"],
            "Swarf's sketches have no trim or extend tool yet: draw lines and arcs to where they end, held by constraints. " +
            "Regions makes faces of what crossing curves enclose, without trimming them.",
            ["sketch.regions"]),
        new(["spline", "splines", "bezier", "nurbs"],
            "Swarf's sketches have no splines yet: lines, arcs and circles only. Loft makes a smooth solid through " +
            "several sketches.",
            ["op.loft"]),
        new(["ellipse", "ellipses", "oval"],
            "Swarf's sketches have no ellipses yet: lines, arcs and circles only. A Slot is the nearest shape.",
            ["Slot"]),
        new(["assembly", "assemble", "joint", "joints", "mate", "component", "components"],
            "Swarf models parts, not assemblies, yet: there are no joints or mates. A List or a Group holds several parts " +
            "side by side, and the view can explode them apart.",
            ["value.list", "value.object"]),
        new(["scale", "resize", "stretch"],
            "Swarf has no scale operation yet. Change the sizes the part is made from instead: give them names in Number " +
            "nodes, and everything after them follows.",
            ["value.number"]),
        new(["hull", "minkowski"],
            "Swarf has no hull or Minkowski sum yet. Loft makes a solid through outlines; Offset sketch grows a sketch.",
            ["op.loft", "sketch.offset"]),
        new(["gear", "gears", "cog", "sprocket"],
            "Swarf has no gear generator yet. A function can make one from a sketch of a tooth and a Pattern round a circle.",
            ["New function", "op.pattern-circle"]),
        new(["sheet metal", "flange", "unfold flat", "flat pattern"],
            "Swarf has no sheet metal tools yet: no flanges, bends or flat patterns.",
            []),
    ];

    /// <summary>The absence a search names, if any: a word typed is one of its words, a word longer than them that
    /// starts with one ("threading"), or the start of one at least four letters long ("thre"); or the words typed are
    /// one of its phrases.</summary>
    public static PaletteAbsence? For(string[] typed)
    {
        foreach (var absence in Table)
        {
            foreach (var phrase in absence.Words)
            {
                var words = PaletteSearch.Words(phrase);
                if (words.Length > 1 ? Contains(typed, words) : typed.Any(t => Names(t, words[0])))
                {
                    return absence;
                }
            }
        }

        return null;
    }

    private static bool Names(string typed, string word) =>
        typed == word || (word.Length >= 4 && typed.StartsWith(word, StringComparison.Ordinal))
        || (typed.Length >= 4 && word.StartsWith(typed, StringComparison.Ordinal));

    private static bool Contains(string[] typed, string[] words) =>
        Enumerable.Range(0, typed.Length - words.Length + 1).Any(i => typed.Skip(i).Take(words.Length).SequenceEqual(words));
}
