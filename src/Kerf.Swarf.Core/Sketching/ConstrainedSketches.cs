using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Sketching;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// A sketch node's result (C20, docs/constrained-sketches.md): its drawing solved by Kerf.Sketching with its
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

    /// <summary>A drawing worked out, its errors and warnings said in Swarf's words, Kerf's kept as their detail (D17).</summary>
    public static Outcome Solve(string text, IReadOnlyDictionary<string, Value> nodes)
    {
        // The solve and its regions run outside the evaluator's operations, so the warnings Kerf raises in them are
        // kept here.
        Outcome? outcome = null;
        var result = KerfWarnings.Around(() => (outcome = Solved(text, nodes)).Result);
        return outcome! with { Result = Explain.Value(Operations.Flow.Sketch, "Sketch", null, result) };
    }

    private static Outcome Solved(string text, IReadOnlyDictionary<string, Value> nodes)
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

        var (sketch, problem, detail) = drawing.Build(nodes);
        if (sketch is null)
        {
            return new(new ErrorValue("swarf.drawing", problem!) { Detail = detail }, drawing);
        }

        var solved = sketch.Solve();
        if (!solved.TryGetValue(out var solution))
        {
            // Where it stopped, if Kerf says, so the nodes in conflict can be told.
            // Where it stopped, the entities and constraints Kerf names in conflict are the places (D17).
            var at = solved.TryGetInvalid(out var stopped) ? stopped : null;
            var named = at?.Issues.Where(i => i.Severity == Severity.Error).SelectMany(i => i.Ids).Distinct(StringComparer.Ordinal).Select(Explain.Sketch).ToList() ?? [];
            return new(ErrorValue.From(solved) with { Where = named }, drawing, at, Failed: true);
        }

        var warnings = new List<Notice>();
        warnings.AddRange(solution.Issues.Where(i => i.Severity == Severity.Warning).Select(NoticeOf));
        if (!solution.IsFullyConstrained)
        {
            var free = solution.FreeEntities.Select(f => $"{f.Id} ({string.Join(", ", f.Coordinates.Select(c => c.StartsWith(f.Id + ".", StringComparison.Ordinal) ? c[(f.Id.Length + 1)..] : c))})");
            warnings.Add(new Notice(NotFullyConstrained, $"Not fully constrained: {solution.DegreesOfFreedom} degree{(solution.DegreesOfFreedom == 1 ? "" : "s")} of freedom left. " +
                                                       $"Free: {string.Join("; ", free)}.")
            {
                Try = "Add dimensions or constraints until nothing is free: a Fix holds a point where it is.",
                Where = [.. solution.FreeEntities.Select(f => Explain.Sketch(f.Id))],
            });
        }

        var unused = nodes.Keys.Except(drawing.DimensionNames, StringComparer.Ordinal).ToList();
        if (unused.Count > 0)
        {
            warnings.Add(new Notice("swarf.unused-dimension", $"The dimension node{(unused.Count == 1 ? "" : "s")} {string.Join(", ", unused)} {(unused.Count == 1 ? "isn't" : "aren't")} used by the drawing.")
            {
                Try = "Use it in the drawing, or delete it.",
                Where = [.. unused.Select(Explain.Sketch)],
            });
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
                return new(ErrorValue.From(regions), drawing, solution);
            }

            warnings.AddRange(Notice.Of(regions.Diagnostics));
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

    /// <summary>A sketch's nodes worked out: its result, and the solution it came from (where a failed solve stopped, if it
    /// did); or, if the solve couldn't be built, the node at fault (<see cref="SketchInput.Refusal"/>).</summary>
    public sealed record Solving(Value Result, SketchSolution? Solution = null, bool Failed = false, SketchInput.Refusal? Refused = null);

    /// <summary>A sketch's nodes, read for the solver, worked out with the values its dimensions name: its errors and
    /// warnings said in Swarf's words, Kerf's kept as their detail (D17).</summary>
    public static Solving Solve(SketchInput input, IReadOnlyDictionary<string, Value> values)
    {
        // The solve and its regions run outside the evaluator's operations, so the warnings Kerf raises in them are
        // kept here.
        Solving? outcome = null;
        var result = KerfWarnings.Around(() => (outcome = Solved(input, values)).Result);
        return outcome! with { Result = Explain.Value(Operations.Flow.Sketch, "Sketch", null, result) };
    }

    private static Solving Solved(SketchInput input, IReadOnlyDictionary<string, Value> values)
    {
        if (input.Profile.Count == 0 && input.Points.Count == 0)
        {
            return new(new ErrorValue("swarf.drawing", "The sketch has no lines, circles or arcs that aren't construction, so it has no faces, and no points " +
                                                   "that aren't construction either."));
        }

        var (sketch, refused) = input.Build(values);
        if (sketch is null)
        {
            return new(new ErrorValue("swarf.drawing", refused!.Problem) { Detail = refused.Detail }, Refused: refused);
        }

        var solved = sketch.Solve();
        if (!solved.TryGetValue(out var solution))
        {
            // Where it stopped, the entities and constraints Kerf names in conflict are the places (D17).
            var at = solved.TryGetInvalid(out var stopped) ? stopped : null;
            var named = at?.Issues.Where(i => i.Severity == Severity.Error).SelectMany(i => i.Ids).Distinct(StringComparer.Ordinal).Select(Explain.Sketch).ToList() ?? [];
            return new(ErrorValue.From(solved) with { Where = named }, at, Failed: true);
        }

        var warnings = new List<Notice>();
        warnings.AddRange(solution.Issues.Where(i => i.Severity == Severity.Warning).Select(NoticeOf));
        if (!solution.IsFullyConstrained)
        {
            warnings.Add(Free(solution));
        }

        // Its open curves (decision 2): a sketch of nothing else is a path, kept as its edges with no faces and nothing
        // said; beside faces, they're kept too, and Kerf's warning that they enclose nothing stands, as most often that's
        // a gap in an outline.
        var profile = input.Profile;
        var loose = input.Loose;
        var edges = solution.Edges().Where(e => loose.Contains(e.Id)).Select(e => (Shape)e.Edge).ToList();
        IEnumerable<Shape> faces = [];
        if (profile.Count > 0 && !profile.All(loose.Contains))
        {
            var regions = Faces(profile, solution);
            if (!regions.TryGetValue(out var made))
            {
                return new(ErrorValue.From(regions), solution);
            }

            warnings.AddRange(Notice.Of(regions.Diagnostics));
            if (input.Points.Count == 0 && edges.Count == 0)
            {
                return new(new SketchValue(made) { Warnings = warnings }, solution);
            }

            faces = made.Faces().Select(f => (Shape)f);
        }

        // The points go in the sketch as vertices of their own, beside the faces: placing the sketch moves them with it,
        // extruding ignores them (Kerf extrudes faces), and a hole node finds them (Holes.PointsOf). The C# export makes the
        // same sketch (Drawing.CSharp).
        var points = input.Points.Select(p => (Shape)Vertex.Make(solution.GlobalPoint(p)));
        return new(new SketchValue(new Sketch(faces.Concat(edges).Concat(points))) { Warnings = warnings }, solution);
    }

    // The warning on a solve with freedom left: how much, and what's free.
    private static Notice Free(SketchSolution solution)
    {
        var free = solution.FreeEntities.Select(f => $"{f.Id} ({string.Join(", ", f.Coordinates.Select(c => c.StartsWith(f.Id + ".", StringComparison.Ordinal) ? c[(f.Id.Length + 1)..] : c))})");
        return new Notice(NotFullyConstrained, $"Not fully constrained: {solution.DegreesOfFreedom} degree{(solution.DegreesOfFreedom == 1 ? "" : "s")} of freedom left. " +
                                               $"Free: {string.Join("; ", free)}.")
        {
            Try = "Add dimensions or constraints until nothing is free: a Fix holds a point where it is.",
            Where = [.. solution.FreeEntities.Select(f => Explain.Sketch(f.Id))],
        };
    }

    /// <summary>The faces a solution's curves enclose, of those in <paramref name="profile"/> (the curves that aren't
    /// construction).</summary>
    public static Result<Sketch> Faces(IReadOnlySet<string> profile, SketchSolution solution) =>
        Kerf.Modeling.Operations.MakeRegions(solution.Edges().Where(e => profile.Contains(e.Id)).Select(e => (IShape)e.Edge));

    /// <summary>The warning on a sketch with freedom left (C20).</summary>
    public const string NotFullyConstrained = "swarf.sketch-free";

    /// <summary>One of the solver's issues as a warning: its code, its words as the detail, the entities it names.</summary>
    public static Notice NoticeOf(SketchIssue issue) => new(issue.Code.Value, Explain.GeneralWarning)
    {
        Detail = issue.Message,
        Where = [.. issue.Ids.Select(Explain.Sketch)],
        Unexplained = true,
    };

    /// <summary>One of the solver's errors, as the error of the node it names: its code, its words as the detail.</summary>
    public static ErrorValue ErrorOf(SketchIssue issue) => Explain.Error(Operations.Flow.Sketch, "Sketch", null, new ErrorValue(issue.Code.Value, Explain.General)
    {
        Detail = issue.Message,
        Where = [.. issue.Ids.Select(Explain.Sketch)],
        KerfCodes = [issue.Code.Value],
        Unexplained = true,
    });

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
