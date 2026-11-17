using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Sketching;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// A constrained sketch row's result (C20, docs/constrained-sketches.md): its drawing solved by Kerf.Sketching with its
/// dimension rows' values, and the faces its curves enclose (Kerf's MakeRegions, as the Regions row), construction left
/// out. Wrong is loud: a solve that fails is the row's error, in Kerf's words; one that succeeds but isn't finished (free
/// geometry, a redundant constraint, a flip from the drawing) says so in a warning.
/// </summary>
public static class ConstrainedSketches
{
    public static Value Evaluate(string text, IReadOnlyDictionary<string, Value> rows)
    {
        var (drawing, unreadable) = Drawing.Read(text);
        if (drawing is null)
        {
            return new ErrorValue("swarf.drawing", unreadable!);
        }

        if (drawing.Profile.Count == 0)
        {
            return new ErrorValue("swarf.drawing", "The sketch has no lines, circles or arcs that aren't construction, so it has no faces.");
        }

        var (sketch, problem) = drawing.Build(rows);
        if (sketch is null)
        {
            return new ErrorValue("swarf.drawing", problem!);
        }

        var solved = sketch.Solve();
        if (!solved.TryGetValue(out var solution))
        {
            return ErrorValue.From(solved.Error!);
        }

        var warnings = new List<string>();
        warnings.AddRange(solution.Issues.Where(i => i.Severity == Severity.Warning).Select(i => i.Message));
        if (!solution.IsFullyConstrained)
        {
            var free = solution.FreeEntities.Select(f => $"{f.Id} ({string.Join(", ", f.Coordinates.Select(c => c.StartsWith(f.Id + ".", StringComparison.Ordinal) ? c[(f.Id.Length + 1)..] : c))})");
            warnings.Add($"Not fully constrained: {solution.DegreesOfFreedom} degree{(solution.DegreesOfFreedom == 1 ? "" : "s")} of freedom left. " +
                         $"Free: {string.Join("; ", free)}.");
        }

        var unused = rows.Keys.Except(drawing.DimensionNames, StringComparer.Ordinal).ToList();
        if (unused.Count > 0)
        {
            warnings.Add($"The dimension row{(unused.Count == 1 ? "" : "s")} {string.Join(", ", unused)} {(unused.Count == 1 ? "isn't" : "aren't")} used by the drawing.");
        }

        var regions = Faces(drawing, solution);
        if (!regions.TryGetValue(out var faces))
        {
            return ErrorValue.From(regions.Error!);
        }

        warnings.AddRange(regions.Diagnostics.Where(d => d.Severity == Severity.Warning).Select(d => d.Message));
        return new SketchValue(faces) { Warnings = warnings };
    }

    /// <summary>
    /// The faces a solution's curves enclose, construction left out: the row's result, and the faces sketch mode shows
    /// as a drag goes (the same call, so what's seen while dragging is what letting go will give).
    /// </summary>
    public static Result<Sketch> Faces(Drawing drawing, SketchSolution solution)
    {
        var profile = drawing.Profile;
        return Kerf.Modeling.Operations.MakeRegions(solution.Edges().Where(e => profile.Contains(e.Id)).Select(e => (IShape)e.Edge));
    }
}
