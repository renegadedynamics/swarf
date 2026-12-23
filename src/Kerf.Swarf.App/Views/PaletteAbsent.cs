namespace Kerf.Swarf.App.Views;

/// <summary>Something a maker may look for that Swarf hasn't got: the words for it, what the palette says, and the
/// items (by operation id or command title) that are the way round it today, if any. <c>Beside</c>, words that do find something, and are for this too
/// ("mate" finds Assembly): what they find is shown, and the message with it.</summary>
public sealed record PaletteAbsence(IReadOnlyList<string> Words, string Message, IReadOnlyList<string> Ways)
{
    public IReadOnlyList<string> Beside { get; init; } = [];
}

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
        new(["wavefront", "obj file"],
            "Swarf imports STEP, FreeCAD documents, BREP, STL, 3MF, glTF, SVG and DXF, not OBJ. A mesh saved again as STL, 3MF or .glb from the program that made it imports.",
            [MainView.ImportTitle]),
        new(["trace a picture", "auto trace", "autotrace", "vectorise", "vectorize"],
            "Swarf doesn't trace a picture into curves by itself. A reference image lays a picture on a plane, scaled by two points, " +
            "for you to draw over in a sketch.",
            [MainView.PictureTitle]),
        new(["joint", "joints", "mates"],
            "Swarf has no joints or mates: each part of an Assembly is put in its place by an offset and a turn, and stays there.",
            ["asm.assembly"]) { Beside = ["mate"] },
        new(["stretch", "squash"],
            "Swarf's Scale is the same in every direction: it can't stretch a part along one axis, which would turn its " +
            "round holes oval and no longer round to any selector. Change the sizes the part is made from instead: give " +
            "them names in Number nodes, and everything after them follows.",
            ["op.scale", "value.number"]),
        new(["minkowski"],
            "Swarf has no Minkowski sum. Offset grows a sketch or a solid all round, and Hull goes round what a sketch holds.",
            ["op.offset", "sketch.hull"]),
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

    /// <summary>The absence to be said beside what a search finds, if any: a word typed is one of its <see cref="PaletteAbsence.Beside"/>.</summary>
    public static PaletteAbsence? AlongWith(string[] typed) => Table.FirstOrDefault(a => a.Beside.Any(typed.Contains));

    private static bool Names(string typed, string word) =>
        typed == word || (word.Length >= 4 && typed.StartsWith(word, StringComparison.Ordinal))
        || (typed.Length >= 4 && word.StartsWith(typed, StringComparison.Ordinal));

    private static bool Contains(string[] typed, string[] words) =>
        typed.Length >= words.Length && Enumerable.Range(0, typed.Length - words.Length + 1).Any(i => typed.Skip(i).Take(words.Length).SequenceEqual(words));
}
