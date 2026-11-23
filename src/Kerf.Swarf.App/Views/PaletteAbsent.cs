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
            "Swarf has no thread operation. You can model a thread by sweeping its profile along a Helix (the guide's " +
            "“Sweep a pipe or a spring” shows how); for a screw's clearance hole, use Hole.",
            ["curve.helix", "op.sweep", "op.hole"]),
        new(["wavefront", "obj file"],
            "Swarf imports STEP, STL, 3MF, SVG and DXF, not OBJ. A mesh saved again as STL or 3MF from the program that made it imports.",
            [MainView.ImportTitle]),
        new(["trace a picture", "auto trace", "autotrace", "vectorise", "vectorize"],
            "Swarf doesn't trace a picture into curves by itself. A reference image lays a picture on a plane, scaled by two points, " +
            "for you to draw over in a sketch.",
            [MainView.PictureTitle]),
        new(["assembly", "assemble", "joint", "joints", "mate", "component", "components"],
            "Swarf models parts, not assemblies: there are no joints or mates. A List or a Group holds several parts " +
            "side by side, and the view can explode them apart.",
            ["value.list", "value.group"]),
        new(["stretch", "squash"],
            "Swarf's Scale is the same in every direction: it can't stretch a part along one axis, which would turn its " +
            "round holes oval and no longer round to any selector. Change the sizes the part is made from instead: give " +
            "them names in Number nodes, and everything after them follows.",
            ["op.scale", "value.number"]),
        new(["hull", "minkowski"],
            "Swarf has no hull or Minkowski sum. Loft makes a solid through sketches; Offset grows a sketch.",
            ["op.loft", "op.offset"]),
        new(["gear", "gears", "cog", "sprocket"],
            "Swarf has no gear generator. A function can make one from a sketch of a tooth and a Pattern round a circle.",
            ["New function", "op.pattern-circle"]),
        new(["sheet metal", "flange", "unfold flat", "flat pattern"],
            "Swarf has no sheet metal tools: no flanges, bends or flat patterns.",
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
        typed.Length >= words.Length && Enumerable.Range(0, typed.Length - words.Length + 1).Any(i => typed.Skip(i).Take(words.Length).SequenceEqual(words));
}
