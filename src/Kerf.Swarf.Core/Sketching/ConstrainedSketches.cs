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
    public static Value Evaluate(string text, IReadOnlyDictionary<string, Value> nodes) => Solve(text, nodes).Result;

    /// <summary>A drawing worked out: the sketch's result, and the drawing and solution it came from (the solution where a
    /// failed solve stopped, if it did), so each of the sketch's nodes can be given its part.</summary>
    public sealed record Outcome(Value Result, Drawing? Drawing = null, SketchSolution? Solution = null, bool Failed = false);

    public static Outcome Solve(string text, IReadOnlyDictionary<string, Value> nodes)
    {
        var (drawing, unreadable) = Drawing.Read(text);
        if (drawing is null)
        {
            return new(new ErrorValue("swarf.drawing", unreadable!));
        }

        if (drawing.Profile.Count == 0 && drawing.Points.Count == 0)
        {
            return new(new ErrorValue("swarf.drawing", "The sketch has no lines, circles or arcs that aren't construction, so it has no faces, and no points " +
                                                   "that aren't construction either."), drawing);
        }

        var (sketch, problem) = drawing.Build(nodes);
        if (sketch is null)
        {
            return new(new ErrorValue("swarf.drawing", problem!), drawing);
        }

        var solved = sketch.Solve();
        if (!solved.TryGetValue(out var solution))
        {
            // Where it stopped, if Kerf says, so the nodes in conflict can be told.
            return new(ErrorValue.From(solved.Error!), drawing, solved.TryGetInvalid(out var stopped) ? stopped : null, Failed: true);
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

        // Its open curves (decision 2): a sketch of nothing else is a path, kept as its edges with no faces and nothing
        // said; beside faces, they're kept too, and Kerf's warning that they enclose nothing stands, as most often that's
        // a gap in an outline.
        var profile = drawing.Profile;
        var loose = drawing.Loose;
        var edges = solution.Edges().Where(e => loose.Contains(e.Id)).Select(e => (Shape)e.Edge).ToList();
        IEnumerable<Shape> faces = [];
        if (profile.Count > 0 && !profile.All(loose.Contains))
        {
            var regions = Faces(drawing, solution);
            if (!regions.TryGetValue(out var made))
            {
                return new(ErrorValue.From(regions.Error!), drawing, solution);
            }

            warnings.AddRange(regions.Diagnostics.Where(d => d.Severity == Severity.Warning).Select(d => d.Message));
            if (drawing.Points.Count == 0 && edges.Count == 0)
            {
                return new(new SketchValue(made) { Warnings = warnings }, drawing, solution);
            }

            faces = made.Faces().Select(f => (Shape)f);
        }

        // The points go in the sketch as vertices of their own, beside the faces: placing the sketch moves them with it,
        // extruding ignores them (Kerf extrudes faces), and a hole node finds them (Holes.PointsOf). The C# export makes the
        // same sketch (Drawing.CSharp).
        var points = drawing.Points.Select(p => (Shape)Vertex.Make(solution.GlobalPoint(p)));
        return new(new SketchValue(new Sketch(faces.Concat(edges).Concat(points))) { Warnings = warnings }, drawing, solution);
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
