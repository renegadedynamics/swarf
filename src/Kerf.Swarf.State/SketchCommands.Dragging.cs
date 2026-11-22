using System.Numerics;
using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using SketchDrawing = Kerf.Swarf.Core.Sketching.Drawing;

namespace Kerf.Swarf.State;

public static partial class SketchCommands
{
    // ----- Dragging (part 4): a point or an entity pulled, the sketch following, written back when let go.

    /// <summary>
    /// What a press at a point grabs, in sketch mode with the select tool: the nearest point within the tolerance (a
    /// line's end, a centre, a point), else the nearest entity's points (a line's two ends; a circle's centre; an
    /// arc's centre and ends), which move together. Null if there's nothing there. Where the sketch doesn't solve as it now
    /// is, nothing can be dragged (Kerf drags from an answer): a press on something is a grab that moves nothing, and
    /// letting it go having moved says why (<see cref="SketchGrab.Refused"/>), never a press that does nothing and says
    /// nothing.
    /// </summary>
    public static SketchGrab? Grab(AppState s, Point2D at, double tolerance)
    {
        // Nothing to grab on a plane that isn't known yet: the press couldn't be read on it (Click).
        if (s.Sketching is not { Tool: SketchTool.Select } m || Frame(s, m.Node) is null || SketchView.Of(s, m.Node) is not { } view)
        {
            return null;
        }

        var point = Points(view).Where(p => Distance(p.At, at) <= tolerance).OrderBy(p => Distance(p.At, at)).Select(p => p.Reference).FirstOrDefault();
        IReadOnlyList<string> points = point is not null ? [point]
            // An entity's points, every one, as Kerf names them: a spline's control points, an ellipse's centre and the end
            // of its major axis (so it moves whole, its minor radius as it was).
            : EntityAt(view, at, tolerance) is { } entity ? [.. SketchGeometry.Points(view.Solution.Entity(entity)).Select(p => p.Reference)]
            : [];
        return points.Count == 0
            ? null
            : new SketchGrab(m.Node, view.Drawing, points, [.. points.Select(view.Solution.Position)], at, view.Solution.Sketch, view.Solution)
            {
                Refused = view.Failed ? NotDragged : null,
            };
    }

    /// <summary>What letting go of a drag in a sketch that doesn't solve says: why nothing moved, and what to do.</summary>
    public const string NotDragged = "Nothing was dragged: the sketch doesn't solve as it now is, and a drag moves the sketch from an answer, which it hasn't got. " +
                                     "Draw, add or delete something, or type a value: that edit solves it afresh against the model as it now is, and where it then " +
                                     "solves it can be dragged; or put right what its error says (the line under the sketch).";

    /// <summary>
    /// One step of a drag: the grabbed points pulled after the pointer, from the last step's solution (as Kerf's drag is
    /// meant to be used), each as near its target as the constraints allow and the rest moving as little as it can. A
    /// step the solve refuses keeps the last one: the sketch stops where it can't go.
    /// </summary>
    public static SketchGrab DragTo(SketchGrab grab, Point2D to)
    {
        if (grab.Refused is not null)
        {
            return grab;
        }

        var (dx, dy) = (to.X - grab.At.X, to.Y - grab.At.Y);
        // A pattern's copy or an offset's curve grabbed drags what it stands for (C20): a copy can't be pulled away from its
        // place, so the pointer's move is the original's, turned back where the copy was turned.
        var rules = SketchDerived.RulesOf(grab.Solution);
        // Each target from where the grab began (its first solution), as a drag's always is.
        var drags = grab.Points.Select((p, i) => SketchDerived.Original(p, rules) is var (source, back) && grab.First.Entities.Any(e => e.Id == source.Split('.')[0] && !e.IsReference)
            ? new SketchDrag(source, Moved(grab.First.Position(source), back(dx, dy)))
            : new SketchDrag(p, new Point2D(grab.Starts[i].X + dx, grab.Starts[i].Y + dy)))
            .GroupBy(d => d.Point, StringComparer.Ordinal).Select(g => g.First()).ToList();
        var solved = grab.Last.Solve(new SketchSolveOptions { Drag = [.. drags] });
        if (!solved.TryGetValue(out var solution))
        {
            return grab;
        }

        // Its copies and offsets made again from where the step left what they copy, so they follow the drag.
        return rules.Length == 0 ? grab with { Last = solution.Sketch, Solution = solution }
            : SketchDerived.Again(solution, rules) is { } again ? grab with { Last = again.Sketch, Solution = again }
            : grab;

        static Point2D Moved(Point2D at, (double X, double Y) by) => new(at.X + by.X, at.Y + by.Y);
    }

    /// <summary>
    /// Lets go: the drawing written with where the drag left everything, one undo step; nothing if it didn't move. A
    /// single point let go where a click would snap (another point, a middle, a line or a curve, the origin: inference,
    /// C20) is held there too, in the same step, unless <paramref name="snapping"/> is false (Alt held) or the join wouldn't
    /// add cleanly: then it's only moved, as the preview said before the drop (<see cref="DropWords"/>).
    /// </summary>
    public static AppState Drop(AppState s, SketchGrab grab, Point2D? at = null, double tolerance = 0, bool snapping = false)
    {
        if (grab.Refused is { } why)
        {
            return s.Sketching is { } m ? Said(s, m, why, problem: true) : s with { Refusal = why };
        }

        if (Unmoved(grab.First, grab.Solution))
        {
            return s;
        }

        var join = at is { } point ? DropJoin(s, grab, point, tolerance, snapping) : null;
        string? unjoined = null;
        var done = Edit(s, grab.Node, (sketch, ids) =>
        {
            var moved = SketchNodes.WithPositions(sketch, grab.Solution, ids);
            if (join is not { Line: { } line })
            {
                return moved;
            }

            var added = SketchNodes.Add(moved, [line], SketchText.Reader(s.Graph, grab.Node), s.Graph.Settings.Length);
            unjoined = added.Sketch is null ? added.Problem ?? "the sketch wouldn't take it as it is" : null;
            return added.Sketch ?? moved;
        });

        // A join the sketch won't take (a file's point called origin, two things of one name) is never dropped in silence:
        // the move is kept, and why it isn't joined is said, as a shape that isn't drawn is (AddHeld).
        if (unjoined is { } refusal && done.Sketching is { } mode && !ReferenceEquals(done.Graph, s.Graph))
        {
            var cause = System.Text.RegularExpressions.Regex.Replace(refusal, @"^Line \d+: ", "").TrimEnd('.');
            return Said(done, mode, $"Moved, but not joined: {cause}.", problem: true);
        }

        return done;
    }

    /// <summary>What letting a dragged point go at a point would join it to, a mark and a word, as a click shows it; or,
    /// where it snaps to something but the join wouldn't add cleanly, that it would only be moved, why, and what to do
    /// instead (choose the constraint, which adds it as chosen). None if it would snap to nothing (more than one point
    /// grabbed, nothing there, Alt held), or the join already holds.</summary>
    public static IReadOnlyList<(string Words, Point2D At)> DropWords(AppState s, SketchGrab grab, Point2D at, double tolerance, bool snapping) =>
        DropJoin(s, grab, at, tolerance, snapping) switch
        {
            { Line: not null } join when Word(join.Click) is { } word => [(word, join.Click.At)],
            { Note: { } note } join => [(note, join.Click.At)],
            _ => [],
        };

    /// <summary>
    /// The points joined to a point by the sketch's joins (coincident), one after another, besides the point itself: the
    /// other end of the line before it in a chain, a rectangle's other side at its corner. They're where it is, always.
    /// </summary>
    private static HashSet<string> JoinedTo(SketchSolution solution, string point)
    {
        var joined = new HashSet<string>(StringComparer.Ordinal) { point };
        var joins = solution.Sketch.Constraints.Where(c => c.Kind == SketchConstraintKind.Coincident && c.References.Length == 2).ToList();
        for (var grew = true; grew;)
        {
            grew = false;
            foreach (var c in joins)
            {
                if (joined.Contains(c.References[0]) != joined.Contains(c.References[1]))
                {
                    joined.Add(c.References[0]);
                    joined.Add(c.References[1]);
                    grew = true;
                }
            }
        }

        return joined;
    }

    // Where a dragged point let go would snap: the line of the drawing that holds it there, if it adds cleanly (judged as
    // inferred: never substituted, never taking anything away); else none, and what the preview says of that.
    private static (string? Line, SketchClick Click, string? Note)? DropJoin(AppState s, SketchGrab grab, Point2D at, double tolerance, bool snapping)
    {
        if (grab.Points is not [var point] || !snapping)
        {
            return null;
        }

        // Snapped among the sketch as the drag left it, never to the dragged point's own entity, nor to a point joined to it:
        // that one is where it is, always, so it would always be the nearest, and joining it again would join nothing new.
        var view = SketchView.OfDrag(grab.Drawing, grab.Solution, new HashSet<string>(StringComparer.Ordinal));
        var except = JoinedTo(grab.Solution, point);
        except.Add(point.Split('.')[0]);
        var click = Snap(view, at, tolerance, snapping: true, except: except);
        string? line = click switch
        {
            { Relation: "midpoint", Reference: { } curve } => $"midpoint {point} {curve}",
            { Relation: "on", Reference: { } curve } => $"on {point} {curve}",
            { Relation: "origin" } => $"coincident {point} {Core.Sketching.SketchNodes.Origin}",
            { Reference: { } joined } => $"coincident {joined} {point}",
            _ => null,
        };
        if (line is null || s.Graph.Find(grab.Node) is not { } place)
        {
            return null;
        }

        // Asked of the sketch as it will be once let go, once for each graph, point and join (where it is doesn't change
        // whether it adds cleanly, so a drag doesn't solve twice more each step).
        var key = $"drop {point}\n{line}";
        var asked = Admissions.GetOrCreateValue(s.Graph);
        lock (asked)
        {
            if (asked.TryGetValue(key, out var known))
            {
                return (known.Lines.Count > 0 ? line : null, click, known.Note);
            }
        }

        var moved = SketchNodes.WithPositions(place.Node, grab.Solution, SketchText.Ids(s.Graph, place.Node));
        var trial = s with { Graph = s.Graph.Replace(moved) };
        var refused = Judge(trial with { Results = s.Results, ResultsOf = trial.Graph }, grab.Node, [], line, chosen: false).Refused;
        var note = refused is null ? null : Unclean(refused, Called(line));
        lock (asked)
        {
            asked[key] = (refused is null ? [line] : [], note);
        }

        return (refused is null ? line : null, click, note);
    }

    /// <summary>
    /// Whether every entity is where it was, to a millionth of a millimetre (the drawing is written to a thousandth). By
    /// position, not by identity: Kerf's drag gives a new sketch even where the constraints hold everything still.
    /// </summary>
    private static bool Unmoved(SketchSolution before, SketchSolution after)
    {
        const double tolerance = 1e-6;
        static bool Near(Point2D a, Point2D b) => Math.Abs(a.X - b.X) <= tolerance && Math.Abs(a.Y - b.Y) <= tolerance;
        var was = before.Entities.ToDictionary(e => e.Id, StringComparer.Ordinal);
        // Every point of each, as Kerf names them, and its size where it has one of its own.
        static double? Size(SketchEntity e) => e switch { SketchCircle c => c.Radius, SketchEllipse el => el.MinorRadius, _ => null };
        return after.Entities.All(e => was.TryGetValue(e.Id, out var w) && e.GetType() == w.GetType() &&
                                       SketchGeometry.Points(e).Zip(SketchGeometry.Points(w)).All(p => Near(p.First.At, p.Second.At)) &&
                                       SketchGeometry.Points(e).Count() == SketchGeometry.Points(w).Count() &&
                                       (Size(e) is not { } r || Math.Abs(r - Size(w)!.Value) <= tolerance));
    }

    // ----- Placing a dimension's label by hand: dragged with the select tool, kept in the drawing as "label (dx, dy)".

    /// <summary>
    /// Grabs a dimension's label (a note of the sketch's view that has a dimension) where the pointer pressed, with the
    /// select tool; null for any other note, another tool, or a sketch that didn't solve (its labels aren't where they
    /// belong).
    /// </summary>
    public static SketchLabelGrab? GrabLabel(AppState s, SketchNote note, Point2D at) =>
        s.Sketching is { Tool: SketchTool.Select } m && note.Dimension is { } id &&
        SketchView.Of(s, m.Node) is { } view && !view.State.StartsWith("Not solved", StringComparison.Ordinal)
            ? new SketchLabelGrab(m.Node, id, new Point2D(note.At.X, note.At.Y), new Point2D(note.Anchor.X, note.Anchor.Y), at)
            : null;

    /// <summary>The sketch's view with a label dragged to the pointer, before it's written back; null if the sketch has
    /// gone.</summary>
    public static SketchView? DraggingLabel(AppState s, SketchLabelGrab grab, Point2D pointer)
    {
        if (SketchView.Of(s, grab.Node) is not { } view || SketchDrawing.Read(view.Drawing.WithLabel(grab.Dimension, grab.OffsetAt(pointer))).Drawing is not { } drawing)
        {
            return null;
        }

        var selected = s.Sketching?.Selected.ToHashSet(StringComparer.Ordinal) ?? [];
        return SketchView.OfDrag(drawing, view.Solution, selected, s.Graph.Settings.Length);
    }

    /// <summary>Lets a dragged label go: its place written into the dimension's line of the drawing, one undo step.</summary>
    public static AppState PlaceLabel(AppState s, SketchLabelGrab grab, Point2D pointer) =>
        Edit(s, grab.Node, (sketch, ids) => ids.TryGetValue(grab.Dimension, out var dimension) && grab.OffsetAt(pointer) is var o
            ? SketchNodes.With(sketch, dimension, n => n.WithArgument("label", new Literal(new VectorValue(Math.Round(o.X, 3) + 0.0, Math.Round(o.Y, 3) + 0.0, 0))))
            : sketch);

    // ----- The preview, for the view: what the next click will make, drawn from the clicks so far to the pointer.

    /// <summary>The preview's strokes and notes: where the pointer would snap (a dot), whether a line would be made
    /// horizontal or vertical (H, V), and the shape the next click would finish or extend.</summary>
    public static (IReadOnlyList<SketchStroke> Strokes, IReadOnlyList<SketchNote> Notes) Preview(AppState s, Point2D pointer, double tolerance, bool snapping)
    {
        if (s.Sketching is not { Tool: not SketchTool.Select } m)
        {
            return ([], []);
        }

        var view = SketchView.Of(s, m.Node);
        var at = Snap(view, pointer, tolerance, snapping);
        if (SizedPoint(s, m, pointer, snapping) is { } sized)
        {
            at = new SketchClick(sized, null); // a size typed: the shape at that size, towards the pointer
        }

        var strokes = new List<SketchStroke>();
        var notes = new List<SketchNote>();
        static Vector3 V(Point2D p) => new((float)p.X, (float)p.Y, 0);
        // What the click would infer, a mark and a word each (never colour alone), only what it would really add.
        foreach (var (words, where) in Inferred(s, pointer, tolerance, snapping))
        {
            notes.Add(new SketchNote(V(where), words, SketchMark.Preview));
        }

        var c = m.Clicks;
        switch (m.Tool)
        {
            case SketchTool.Line when c.Count == 1:
                strokes.Add(new(V(c[0].At), V(at.At), SketchMark.Preview));
                break;
            case SketchTool.Rectangle when c.Count == 1:
            {
                var (a, b) = (c[0].At, at.At);
                var corners = new[] { a, new Point2D(b.X, a.Y), b, new Point2D(a.X, b.Y) };
                for (var i = 0; i < 4; i++)
                {
                    strokes.Add(new(V(corners[i]), V(corners[(i + 1) % 4]), SketchMark.Preview));
                }

                break;
            }

            case SketchTool.Circle when c.Count == 1:
                strokes.AddRange(Ring(c[0].At, Distance(c[0].At, at.At), 0, 360));
                break;
            case SketchTool.Polygon or SketchTool.CentreRectangle when c.Count == 1 && Distance(c[0].At, at.At) > 0:
            case SketchTool.ThreePointArc when c.Count == 2 && ThreePoint(c[0].At, c[1].At, at.At) is not null:
                // The shape the click will add, drawn from its own lines, so the preview is what's added.
                strokes.AddRange(Outline(Shape(s, m, [.. c, at], snapping, tolerance).Lines));
                break;
            case SketchTool.ThreePointArc when c.Count == 1:
            case SketchTool.Ellipse when c.Count == 1:
                strokes.Add(new(V(c[0].At), V(at.At), SketchMark.Preview));
                break;
            case SketchTool.Ellipse when c.Count == 2 && EllipseOf(c[0].At, c[1].At, at.At) is not null:
                strokes.AddRange(Outline(Shape(s, m, [.. c, at], snapping, tolerance).Lines));
                break;
            case SketchTool.Spline when c.Count > 0:
            {
                // The control polygon so far, out to the pointer, and the spline it steers once it has enough points; on the
                // first point, the spline closed, as the click will close it.
                var closing = c.Count >= FewestSplinePoints && Distance(c[0].At, pointer) <= tolerance;
                List<SketchClick> points = closing ? [.. c, at with { Relation = ClosingClick }] : [.. c, at];
                for (var i = 0; i + 1 < points.Count; i++)
                {
                    strokes.Add(new(V(points[i].At), V(closing && i + 2 == points.Count ? c[0].At : points[i + 1].At), SketchMark.Preview));
                }

                if (points.Count(p => p.Relation != ClosingClick) >= FewestSplinePoints)
                {
                    strokes.AddRange(Outline(Shape(s, m, points, snapping, tolerance).Lines.Where(l => l.StartsWith("spline ", StringComparison.Ordinal))));
                }

                break;
            }
            case SketchTool.Fillet or SketchTool.Mirror or SketchTool.Trim or SketchTool.Extend or SketchTool.PatternLine or SketchTool.PatternCircle or SketchTool.Offset:
                strokes.AddRange(EditPreview(s, m, view, pointer, tolerance));
                if (m.Tool == SketchTool.Extend && view is not null && ExtendStop(view, pointer, tolerance) is var (stop, words))
                {
                    notes.Add(new SketchNote(V(stop), words, SketchMark.Preview));
                }

                break;

            case SketchTool.Slot when c.Count == 1:
                strokes.Add(new(V(c[0].At), V(at.At), SketchMark.Preview));
                break;
            case SketchTool.Slot when c.Count == 2:
            {
                var r = Distance(c[1].At, at.At);
                strokes.AddRange(Ring(c[0].At, r, 0, 360));
                strokes.AddRange(Ring(c[1].At, r, 0, 360));
                break;
            }

            case SketchTool.RoundedRectangle when c.Count == 1:
            {
                var (a, b) = (c[0].At, at.At);
                var corners = new[] { a, new Point2D(b.X, a.Y), b, new Point2D(a.X, b.Y) };
                for (var i = 0; i < 4; i++)
                {
                    strokes.Add(new(V(corners[i]), V(corners[(i + 1) % 4]), SketchMark.Preview));
                }

                break;
            }
            case SketchTool.Arc when c.Count == 1:
                strokes.Add(new(V(c[0].At), V(at.At), SketchMark.Preview));
                break;
            case SketchTool.TangentArc when c.Count == 1 && view is not null && TangentArcTo(view, c[0], at.At) is var (centre, start, end, _):
            {
                var from = Math.Atan2(start.Y - centre.Y, start.X - centre.X) * 180 / Math.PI;
                var sweep = Math.Atan2(end.Y - centre.Y, end.X - centre.X) * 180 / Math.PI - from;
                while (sweep <= 0)
                {
                    sweep += 360;
                }

                strokes.AddRange(Ring(centre, Distance(centre, start), from, sweep));
                break;
            }

            case SketchTool.Arc when c.Count == 2:
            {
                var start = Math.Atan2(c[1].At.Y - c[0].At.Y, c[1].At.X - c[0].At.X) * 180 / Math.PI;
                var end = Math.Atan2(at.At.Y - c[0].At.Y, at.At.X - c[0].At.X) * 180 / Math.PI;
                var sweep = end - start;
                while (sweep <= 0)
                {
                    sweep += 360;
                }

                strokes.AddRange(Ring(c[0].At, Distance(c[0].At, c[1].At), start, sweep));
                break;
            }
        }

        return (strokes, notes);
    }

    private static IEnumerable<SketchStroke> Ring(Point2D centre, double radius, double start, double sweep)
    {
        var segments = Math.Max(8, (int)Math.Ceiling(Math.Abs(sweep) / 6));
        Vector3 At(int i)
        {
            var a = (start + sweep * i / segments) * Math.PI / 180;
            return new Vector3((float)(centre.X + radius * Math.Cos(a)), (float)(centre.Y + radius * Math.Sin(a)), 0);
        }

        for (var i = 0; i < segments; i++)
        {
            yield return new SketchStroke(At(i), At(i + 1), SketchMark.Preview);
        }
    }
}
