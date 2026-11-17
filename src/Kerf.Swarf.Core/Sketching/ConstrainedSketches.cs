using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Sketching;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// A constrained sketch node's result (C20, docs/constrained-sketches.md): its drawing solved by Kerf.Sketching with its
/// dimension nodes' values, and the faces its curves enclose (Kerf's MakeRegions, as the Regions node), construction left
/// out, with its points (those that aren't construction) as points of the sketch, where holes go. Wrong is loud: a solve that fails is the node's error, in Kerf's words; one that succeeds but isn't finished (free
/// geometry, a redundant constraint, a flip from the drawing) says so in a warning.
/// </summary>
public static class ConstrainedSketches
{
    public static Value Evaluate(string text, IReadOnlyDictionary<string, Value> nodes)
    {
        var (drawing, unreadable) = Drawing.Read(text);
        if (drawing is null)
        {
            return new ErrorValue("swarf.drawing", unreadable!);
        }

        if (drawing.Profile.Count == 0 && drawing.Points.Count == 0)
        {
            return new ErrorValue("swarf.drawing", "The sketch has no lines, circles or arcs that aren't construction, so it has no faces, and no points " +
                                                   "that aren't construction either.");
        }

        var (sketch, problem) = drawing.Build(nodes);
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

        var unused = nodes.Keys.Except(drawing.DimensionNames, StringComparer.Ordinal).ToList();
        if (unused.Count > 0)
        {
            warnings.Add($"The dimension node{(unused.Count == 1 ? "" : "s")} {string.Join(", ", unused)} {(unused.Count == 1 ? "isn't" : "aren't")} used by the drawing.");
        }

        var profile = drawing.Profile;
        IEnumerable<Shape> faces = [];
        if (profile.Count > 0)
        {
            var regions = Faces(drawing, solution);
            if (!regions.TryGetValue(out var made))
            {
                return ErrorValue.From(regions.Error!);
            }

            warnings.AddRange(regions.Diagnostics.Where(d => d.Severity == Severity.Warning).Select(d => d.Message));
            if (drawing.Points.Count == 0)
            {
                return new SketchValue(made) { Warnings = warnings };
            }

            faces = made.Faces().Select(f => (Shape)f);
        }

        // The points go in the sketch as vertices of their own, beside the faces: placing the sketch moves them with it,
        // extruding ignores them (Kerf extrudes faces), and a hole node finds them (Holes.PointsOf). The C# export makes the
        // same sketch (Drawing.CSharp).
        return new SketchValue(new Sketch(faces.Concat(drawing.Points.Select(p => (Shape)Vertex.Make(solution.GlobalPoint(p)))))) { Warnings = warnings };
    }

    /// <summary>
    /// The faces a solution's curves enclose, construction left out: the node's result, and the faces sketch mode shows
    /// as a drag goes (the same call, so what's seen while dragging is what letting go will give).
    /// </summary>
    public static Result<Sketch> Faces(Drawing drawing, SketchSolution solution)
    {
        var profile = drawing.Profile;
        return Kerf.Modeling.Operations.MakeRegions(solution.Edges().Where(e => profile.Contains(e.Id)).Select(e => (IShape)e.Edge));
    }
}
