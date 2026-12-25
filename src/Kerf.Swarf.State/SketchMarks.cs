using System.Globalization;
using System.Numerics;
using Kerf;
using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using SketchDrawing = Kerf.Swarf.Core.Sketching.Drawing;

namespace Kerf.Swarf.State;

/// <summary>How a mark or note is drawn: what it says about the sketch, not a colour (the view picks those).</summary>
public enum SketchMark
{
    /// <summary>Held in place: fully constrained.</summary>
    Fixed,

    /// <summary>Still free to move.</summary>
    Free,

    /// <summary>A construction line, circle or arc: helps, isn't part of the faces.</summary>
    Construction,

    /// <summary>In a conflict, or where a failed solve left it.</summary>
    Conflict,

    /// <summary>Worth a look: redundant, or flipped from the drawing.</summary>
    Warning,

    /// <summary>A dimension's line and value.</summary>
    Dimension,

    /// <summary>A constraint's symbol.</summary>
    Constraint,

    /// <summary>Selected in sketch mode.</summary>
    Selected,

    /// <summary>A preview in sketch mode: what a click will make.</summary>
    Preview,

    /// <summary>A model edge (F11b): an edge of the model seen on the sketch's plane, held where the model puts it, not the
    /// maker's own geometry, and not part of the faces.</summary>
    ModelEdge,

    /// <summary>A spline's control polygon: the legs between its control points, which steer it, drawn so the points can
    /// be seen and grabbed; not geometry of the sketch's own.</summary>
    ControlPolygon,
}

/// <summary>A stroke of the sketch, in the sketch's coordinates (XY, millimetres).</summary>
public sealed record SketchStroke(Vector3 From, Vector3 To, SketchMark Kind);

/// <summary>A label pinned to a point of the sketch: a constraint's symbol, a dimension's value.</summary>
public sealed record SketchNote(Vector3 At, string Text, SketchMark Kind)
{
    /// <summary>For a dimension's value, the dimension's id, so its label can be dragged to a place of its own.</summary>
    public string? Dimension { get; init; }

    /// <summary>For a dimension's value, the middle of what it measures: a label placed by hand is kept relative to it.</summary>
    public Vector3 Anchor { get; init; }
}

/// <summary>An entity as the inspector lists it: its id, kind, whether it's construction, and what of it is free.</summary>
public sealed record SketchEntityState(string Id, string Kind, bool Construction, IReadOnlyList<string> Free);

/// <summary>A constraint or dimension as the inspector lists it: its id, its line of the drawing, and how it stands.</summary>
public sealed record SketchConstraintState(string Id, string Line, SketchMark Kind);

/// <summary>
/// A sketch as the view shows it (C20, docs/constrained-sketches.md part 2): its geometry coloured by how
/// it stands, its constraints' symbols, and its dimensions' lines and values; and for the inspector, its state in words
/// and every entity and constraint. Worked out by solving the node's drawing again with the results of what its dimensions use,
/// which gives exactly the node's own solution (Kerf's solve is the same, bit for bit). A failed solve shows where it
/// stopped, the constraints in conflict in red.
/// </summary>
public sealed record SketchView(
    IReadOnlyList<SketchStroke> Lines,
    IReadOnlyList<SketchNote> Notes,
    string State,
    IReadOnlyList<SketchEntityState> Entities,
    IReadOnlyList<SketchConstraintState> Constraints)
{
    /// <summary>The solution the view was drawn from (or where a failed solve stopped), for selecting and snapping.</summary>
    public SketchSolution Solution { get; init; } = null!;

    /// <summary>The drawing it was solved from.</summary>
    public SketchDrawing Drawing { get; init; } = null!;

    /// <summary>Whether the solve failed, so <see cref="Solution"/> is only where it stopped.</summary>
    public bool Failed { get; init; }

    /// <summary>The view of a node, if it's a sketch whose drawing can be read and built. Worked out once for each graph,
    /// its results, the node and what's selected: sketch mode asks for it as the pointer moves (the preview, what a click
    /// would infer, the toolbar), and solving the sketch each time would make it lag in the browser.</summary>
    public static SketchView? Of(AppState s, NodeId id)
    {
        if (s.Graph.Find(id) is not { Node: { Operation: Flow.Sketch } node })
        {
            return null;
        }

        var selected = s.Sketching is { } mode && mode.Node == id ? mode.Selected.ToHashSet(StringComparer.Ordinal)
            : s.Selected is { } chosen && SketchText.Ids(s.Graph, node).FirstOrDefault(kv => kv.Value == chosen).Key is { } kerf ? new HashSet<string>(StringComparer.Ordinal) { kerf }
            : [];
        // While what's free is shown, what's selected is what's free: drawn in the free style, told as selected by its grips.
        var showingFree = s.Sketching is { ShowingFree: true } shown && shown.Node == id;
        var which = string.Join('\n', selected.Order(StringComparer.Ordinal)) + (showingFree ? "\nfree" : "");
        var known = Views.GetOrCreateValue(s.Graph);
        lock (known)
        {
            if (known.FirstOrDefault(k => ReferenceEquals(k.Results, s.Results) && ReferenceEquals(k.ResultsOf, s.ResultsOf) && k.Node == id && k.Selected == which) is { Results: not null } hit)
            {
                return hit.View;
            }
        }

        var view = Solve(s, node, selected, showingFree);
        lock (known)
        {
            if (known.Count >= 16)
            {
                known.RemoveAt(0);
            }

            known.Add((s.Results, s.ResultsOf, id, which, view));
        }

        return view;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Core.Graphs.Graph,
        List<(IReadOnlyDictionary<NodeId, Value> Results, Core.Graphs.Graph ResultsOf, NodeId Node, string Selected, SketchView? View)>> Views = new();

    private static SketchView? Solve(AppState s, Core.Graphs.Node node, HashSet<string> selected, bool showingFree)
    {
        // Solved from the nodes, as the evaluator solves them; its marks drawn from the text form written from the same
        // reading, so the two name everything alike.
        // Each model edge where the evaluation put it (F11b): its node's result, as the solve was given it.
        if (SketchInput.Of(node, SketchText.Writer(s.Graph), id => s.Results.GetValueOrDefault(id)).Input is not { } input ||
            SketchText.Of(s.Graph, node) is not { Problem: null } written || SketchDrawing.Read(written.Text) is not ({ } drawing, _))
        {
            return null;
        }

        // As the evaluator solves it (SketchInput.Solve): from the drawing as stored, following its model edges from where
        // they were when it was last drawn to where the evaluation put them, step by step; the very follow the evaluation
        // made, where it made one (SketchInput keeps it, keyed by all it depends on), not a second.
        if (input.Solve(SketchText.Values(s, node)) is not { Sketch: { } sketch, Refused: null, Solved: { } solved } solving)
        {
            return null;
        }

        var failed = !solved.TryGetValue(out var solution);
        if (failed && !solved.TryGetInvalid(out solution))
        {
            return null;
        }

        // What's selected (above): in sketch mode, its selection; else the node selected in the graph, if it's one of this
        // sketch's (docs/sketch-nodes.md: the graph and the view are two ways into the same thing).
        // Following that couldn't be finished is said in its own words: what is shown is the drawing as stored solved in one go
        // with its model edges where they now are (what an edit stores now), drawn as failed, never as the sketch's answer.
        var error = !failed ? null : solving.Unfinished is { } unfinished ? unfinished.In(s.Graph.Settings.Length) is var stopped ? $"{stopped.Message} {stopped.Try}" : null : Said(solved, s.Graph.Settings.Length);
        return Make(drawing, sketch, solution!, failed, error, selected, s.Graph.Settings.Length, showingFree) with { Solution = solution!, Drawing = drawing, Failed = failed };
    }

    /// <summary>The view of a solution being dragged (part 4): drawn as the node's would be, before it's written back.</summary>
    public static SketchView OfDrag(SketchDrawing drawing, SketchSolution solution, IReadOnlySet<string> selected, NumberUnit? length = null) =>
        Make(drawing, solution.Sketch, solution, false, null, selected, length ?? NumberUnit.Millimetre) with { Solution = solution, Drawing = drawing };

    // A failed solve in Swarf's words, Kerf's after them as the detail (D17), for the line under the sketch.
    private static string Said(Kerf.Result<SketchSolution> solved, NumberUnit unit)
    {
        var e = Core.Values.Explain.Error(Core.Operations.Flow.Sketch, "Sketch", null, Core.Values.ErrorValue.From(solved)).In(unit);
        return e.Detail is { } detail ? $"{e.Message} Kerf: {detail}" : e.Message;
    }

    // showingFree: what's selected is what "N free" selected, drawn as it stands (free, light) with its grips, so the
    // legend's Free is what's seen on it, not the selection's colour.
    private static SketchView Make(SketchDrawing drawing, ConstrainedSketch sketch, SketchSolution solution, bool failed, string? error,
                                   IReadOnlySet<string> selected, NumberUnit length, bool showingFree = false)
    {
        // In conflict: what the error names, and the fewest Kerf suspects, not certainly, can't hold together, its warning
        // beside it (ConstrainedSketches.InConflict); drawn as in conflict, never as warned, until the owner says whether a
        // suspected conflict should look different.
        var conflict = ConstrainedSketches.InConflict(solution.Diagnostics).ToHashSet(StringComparer.Ordinal);
        var warned = solution.Diagnostics.Where(i => i.Severity == Severity.Warning && i.Code != SketchingDiagnostics.SuspectedConflict).SelectMany(i => i.Ids.Take(1)).ToHashSet(StringComparer.Ordinal);
        var free = failed ? [] : solution.FreeEntities.ToDictionary(f => f.Id, f => f.Coordinates, StringComparer.Ordinal);
        var construction = drawing.Lines.Where(l => l.Construction).Select(l => l.Words[0]).ToHashSet(StringComparer.Ordinal);
        // A pattern's copy or an offset's curve (C20) is drawn as what it stands for is: construction where that is, free
        // where that is (it moves with it), never as a model edge though the solve holds it as one.
        var from = SketchDerived.ShapesOf(solution).ToDictionary(d => d.Id, d => d.From, StringComparer.Ordinal);
        construction.UnionWith(from.Where(d => construction.Contains(d.Value)).Select(d => d.Key));
        // The sketch's model edges (F11b), drawn as what they are: not the maker's own, never free.
        var referred = drawing.Lines.Where(l => l.Kind == ModelEdges.Kind).Select(l => l.Words[0]).ToHashSet(StringComparer.Ordinal);

        static Vector3 V(Point2D p) => new((float)p.X, (float)p.Y, 0);
        var points = Core.Sketching.SketchGeometry.Drawn(solution).SelectMany(e => e switch
        {
            SketchLine l => [l.Start, l.End],
            SketchCircle c => [new Point2D(c.Center.X - c.Radius, c.Center.Y - c.Radius), new Point2D(c.Center.X + c.Radius, c.Center.Y + c.Radius)],
            SketchArc a => [a.Center, a.Start, a.End],
            SketchPoint p => [p.Position],
            // An ellipse's or a spline's box round its curve (a spline's, its control points too).
            _ => SketchGeometry.Box(e) is var (min, max) ? new[] { min, max } : Array.Empty<Point2D>(),
        }).ToList();
        var size = points.Count == 0 ? 10 : Math.Max(1, Math.Sqrt(Math.Pow(points.Max(p => p.X) - points.Min(p => p.X), 2) + Math.Pow(points.Max(p => p.Y) - points.Min(p => p.Y), 2)));
        var gap = (float)(size * 0.05); // how far symbols and dimension lines stand off

        var lines = new List<SketchStroke>();
        SketchMark KindOf(string entity) =>
            selected.Contains(entity) && !showingFree ? SketchMark.Selected
            : conflict.Contains(entity) || failed ? SketchMark.Conflict
            : warned.Contains(entity) ? SketchMark.Warning
            : referred.Contains(entity) ? SketchMark.ModelEdge
            : construction.Contains(entity) ? SketchMark.Construction
            : free.ContainsKey(from.GetValueOrDefault(entity) ?? entity) ? SketchMark.Free
            : SketchMark.Fixed;

        foreach (var entity in Core.Sketching.SketchGeometry.Drawn(solution))
        {
            var kind = KindOf(entity.Id);
            switch (entity)
            {
                case SketchLine l:
                    lines.Add(new(V(l.Start), V(l.End), kind));
                    break;
                case SketchCircle c:
                    lines.AddRange(Arc(c.Center, c.Radius, 0, 360, kind));
                    break;
                case SketchArc a:
                    lines.AddRange(Arc(a.Center, a.Radius, Math.Atan2(a.Start.Y - a.Center.Y, a.Start.X - a.Center.X) * 180 / Math.PI, a.SweepAngle.Degrees, kind));
                    break;
                case SketchPoint p:
                    var q = V(p.Position);
                    var r = gap / 3;
                    lines.Add(new(q - new Vector3(r, 0, 0), q + new Vector3(r, 0, 0), kind));
                    lines.Add(new(q - new Vector3(0, r, 0), q + new Vector3(0, r, 0), kind));
                    break;
                default:
                {
                    // An ellipse or a spline, along its curve; a spline's control polygon too, its points small crosses on it,
                    // which steer it and can be grabbed (its curve passes through only its ends).
                    var path = SketchGeometry.Path(entity);
                    for (var i = 0; i + 1 < path.Count; i++)
                    {
                        lines.Add(new(V(path[i]), V(path[i + 1]), kind));
                    }

                    var polygon = SketchGeometry.ControlPolygon(entity);
                    for (var i = 0; i + 1 < polygon.Count; i++)
                    {
                        lines.Add(new(V(polygon[i]), V(polygon[i + 1]), SketchMark.ControlPolygon));
                    }

                    foreach (var point in polygon)
                    {
                        var at = V(point);
                        var cross = gap / 5;
                        lines.Add(new(at - new Vector3(cross, cross, 0), at + new Vector3(cross, cross, 0), SketchMark.ControlPolygon));
                        lines.Add(new(at - new Vector3(cross, -cross, 0), at + new Vector3(cross, -cross, 0), SketchMark.ControlPolygon));
                    }

                    break;
                }
            }
        }

        // A point selected by itself (a line's end, a centre): a small square round it, in the selection's colour, since
        // its entity isn't selected. A selection left over from an edit that took the entity away is skipped.
        // A selected entity has the same squares at its points (its grips), so it's told from the rest by them as well as by
        // its colour and weight.
        var grips = Core.Sketching.SketchGeometry.Drawn(solution).Where(e => selected.Contains(e.Id)).SelectMany(e => SketchGeometry.Points(e).Select(p => p.Reference));
        // Only a point the solution has (its entity there, and of a kind with that point: an arc that was a circle has no
        // start), as asking Kerf for any other throws.
        var known = Core.Sketching.SketchGeometry.Drawn(solution).Where(e => e is not SketchPoint).SelectMany(e => SketchGeometry.Points(e).Select(p => p.Reference)).ToHashSet(StringComparer.Ordinal);
        foreach (var reference in selected.Where(known.Contains).Concat(grips).Distinct(StringComparer.Ordinal))
        {
            var q = V(solution.Position(reference));
            var r = gap / 4;
            Vector3[] corners = [q + new Vector3(-r, -r, 0), q + new Vector3(r, -r, 0), q + new Vector3(r, r, 0), q + new Vector3(-r, r, 0)];
            for (var i = 0; i < 4; i++)
            {
                lines.Add(new(corners[i], corners[(i + 1) % 4], SketchMark.Selected));
            }
        }

        // Where a reference is: a point (bottom.start), or an entity's middle (a line's midpoint, a point on a circle).
        Vector3 Where(string reference)
        {
            if (reference.Contains('.', StringComparison.Ordinal))
            {
                return V(solution.Position(reference));
            }

            return solution.Entity(reference) switch
            {
                SketchLine l => (V(l.Start) + V(l.End)) / 2,
                SketchCircle c => V(c.Center) + new Vector3((float)(c.Radius * 0.7071), (float)(c.Radius * 0.7071), 0),
                SketchArc a => V(Along(a, 0.5)),
                SketchPoint p => V(p.Position),
                // An ellipse's rim an eighth of the way round from its major axis's end; a spline's middle, along its curve.
                SketchEllipse e when SketchGeometry.Path(e) is { Count: > 0 } rim => V(rim[rim.Count / 8]),
                var e when SketchGeometry.Path(e) is { Count: > 0 } path => V(path[path.Count / 2]),
                _ => Vector3.Zero,
            };
        }

        // The two places a distance is between. To a line it is measured square to it, however far along: from the point to the place on the line
        // (carried on past its ends) straight across from it, and between two lines, which are parallel, from the first's middle. Reach is the line's
        // nearer end and that place, where it is past it, to be joined. Between anything else, where each is.
        (Vector3 From, Vector3 To, (Vector3 End, Vector3 Foot)? Reach) Between(string first, string second)
        {
            SketchLine? Line(string id) => id.Contains('.', StringComparison.Ordinal) ? null : solution.Entity(id) as SketchLine;
            bool Point(string id) => id.Contains('.', StringComparison.Ordinal) || solution.Entity(id) is SketchPoint;
            (Vector3 Foot, (Vector3 End, Vector3 Foot)? Reach) Across(Vector3 at, SketchLine line)
            {
                var (start, along) = (V(line.Start), V(line.End) - V(line.Start));
                if (along.LengthSquared() == 0)
                {
                    return (start, null);
                }

                var part = Vector3.Dot(at - start, along) / along.LengthSquared();
                var foot = start + along * part;
                return (foot, part < 0 ? (start, foot) : part > 1 ? (start + along, foot) : null);
            }

            var (one, two) = (Line(first), Line(second));
            if (two is not null && (one is not null || Point(first)))
            {
                var (foot, reach) = Across(Where(first), two);
                // The sketch's own axes run on without end, so nothing has to reach out along them.
                return (Where(first), foot, second is SketchNodes.XAxis or SketchNodes.YAxis ? null : reach);
            }

            if (one is not null && Point(second))
            {
                var (foot, reach) = Across(Where(second), one);
                return (foot, Where(second), first is SketchNodes.XAxis or SketchNodes.YAxis ? null : reach);
            }

            return (Where(first), Where(second), null);
        }

        // A little off a line, to its left, so a symbol doesn't sit on it.
        Vector3 Beside(string reference)
        {
            if (!reference.Contains('.', StringComparison.Ordinal) && solution.Entity(reference) is SketchLine l)
            {
                var d = V(l.End) - V(l.Start);
                var n = d.Length() > 0 ? Vector3.Normalize(new Vector3(-d.Y, d.X, 0)) : Vector3.UnitY;
                return Where(reference) + n * gap;
            }

            return Where(reference) + new Vector3(gap, gap, 0) * 0.7f;
        }

        var notes = new List<SketchNote>();
        var states = new List<SketchConstraintState>();
        foreach (var c in solution.Sketch.Constraints)
        {
            // What Swarf adds to hold a pattern's or an offset's copies (C20, request 36: a copy's Translated, Rotated or
            // Offset, a step's place, an offset's joins) is the pattern's or the offset's, never a constraint of the maker's:
            // no mark and no row, as the copies show it.
            if (SketchDerived.IsOwn(c.Id) || c.IsCopy)
            {
                continue;
            }

            var line = drawing.Lines.FirstOrDefault(l => !SketchDrawing.Named(l.Kind) && Id(drawing, l) == c.Id);
            // Selected (from the graph: a constraint is a node), else how it stands.
            var kind = selected.Contains(c.Id) ? SketchMark.Selected
                : conflict.Contains(c.Id) ? SketchMark.Conflict : warned.Contains(c.Id) ? SketchMark.Warning : SketchMark.Constraint;
            states.Add(new(c.Id, line is null ? c.Kind.ToString() : $"{line.Kind} {string.Join(' ', line.Words)}{(line.Value is { } v ? $" = {v}" : "")}", kind));
            var r = c.References;
            if (c.IsDimension)
            {
                Dimension(c, r, kind == SketchMark.Constraint ? SketchMark.Dimension : kind, line);
                continue;
            }

            var symbol = Symbols.GetValueOrDefault(c.Kind); // coincident has none: the joins show it
            if (symbol is null)
            {
                continue;
            }

            switch (c.Kind)
            {
                case SketchConstraintKind.Horizontal or SketchConstraintKind.Vertical when r.Length == 2:
                case SketchConstraintKind.Symmetric:
                    notes.Add(new((Where(r[0]) + Where(r[1])) / 2 + new Vector3(0, gap, 0), symbol, kind));
                    break;
                case SketchConstraintKind.Midpoint or SketchConstraintKind.On or SketchConstraintKind.Fix:
                    notes.Add(new(Where(r[0]) + new Vector3(gap, -gap, 0) * 0.7f, symbol, kind));
                    break;
                case SketchConstraintKind.Tangent:
                    notes.Add(new(Contact(r[0], r[1]), symbol, kind));
                    break;
                default:
                    foreach (var reference in r)
                    {
                        notes.Add(new(Beside(reference), symbol, kind));
                    }

                    break;
            }
        }

        // Each named point's name beside it, and in the inspector's list: Kerf's sketch hasn't got them, as they hold nothing.
        var pointsThere = Core.Sketching.SketchGeometry.Drawn(solution).SelectMany(SketchGeometry.Points).Select(p => p.Reference).ToHashSet(StringComparer.Ordinal);
        foreach (var (name, point) in drawing.PointsNamed)
        {
            var there = pointsThere.Contains(point);
            var kind = selected.Contains(name) ? SketchMark.Selected : there ? SketchMark.Constraint : SketchMark.Conflict;
            states.Add(new(name, $"{SketchNodes.NameKind} {point}", kind));
            if (there)
            {
                notes.Add(new(Where(point) + new Vector3(-gap, gap, 0) * 0.7f, name, kind));
            }
        }

        void Dimension(SketchConstraint c, System.Collections.Immutable.ImmutableArray<string> r, SketchMark kind, SketchDrawing.Line? line)
        {
            var written = line?.Value;
            var measure = solution.Measure(c.Id);
            var measured = measure.Distance ?? measure.Angle!.Value.Degrees;
            var angle = c.Kind is SketchConstraintKind.Angle or SketchConstraintKind.SweepAngle;
            // A length in the document's unit (D8 of docs/format-4.md), as every length is shown.
            var number = angle ? $"{Round(measured)}°" : Round(length.FromValue(measured));
            var named = written is not null && !char.IsDigit(written.TrimStart('-')[0]) ? written : null;
            var text = c.IsDriven ? $"({number})" : named is not null ? $"{named} {number}" : number;
            if (c.Kind == SketchConstraintKind.Diameter)
            {
                text = DiameterMark + text;
            }

            // The middle of what it measures, which a label placed by hand is kept relative to, so it follows the
            // geometry as it moves; and that label, if there is one.
            var anchor = c.Kind switch
            {
                SketchConstraintKind.Length when solution.Entity(r[0]) is SketchLine l => (V(l.Start) + V(l.End)) / 2,
                SketchConstraintKind.Radius or SketchConstraintKind.Diameter => solution.Entity(r[0]) switch
                {
                    SketchCircle ci => V(ci.Center),
                    SketchArc ar => V(ar.Center),
                    _ => Where(r[0]),
                },
                SketchConstraintKind.MajorRadius or SketchConstraintKind.MinorRadius when solution.Entity(r[0]) is SketchEllipse el => V(el.Center),
                SketchConstraintKind.SweepAngle => Where(r[0]),
                SketchConstraintKind.Distance => Between(r[0], r[1]) is var (p1, p2, _) ? (p1 + p2) / 2 : Where(r[0]),
                _ when r.Length >= 2 => (Where(r[0]) + Where(r[1])) / 2,
                _ => Where(r[0]),
            };
            Vector3? placed = line?.Label is { } offset ? anchor + new Vector3((float)offset.X, (float)offset.Y, 0) : null;
            void Note(Vector3 at) => notes.Add(new(placed ?? at, text, kind) { Dimension = c.Id, Anchor = anchor });

            switch (c.Kind)
            {
                case SketchConstraintKind.Length when solution.Entity(r[0]) is SketchLine l:
                    Along2(V(l.Start), V(l.End), kind, placed, Note);
                    break;
                case SketchConstraintKind.Distance:
                {
                    var (from, to, reach) = Between(r[0], r[1]);
                    if (reach is { } end)
                    {
                        lines.Add(new(end.End, end.Foot, kind));
                    }

                    Along2(from, to, kind, placed, Note);
                    break;
                }

                case SketchConstraintKind.HorizontalDistance or SketchConstraintKind.VerticalDistance:
                {
                    var (a, b) = (Where(r[0]), Where(r[1]));
                    var horizontal = c.Kind == SketchConstraintKind.HorizontalDistance;
                    // A label placed by hand takes the dimension line to its level.
                    var level = horizontal ? placed?.Y ?? Math.Max(a.Y, b.Y) + gap * 2 : placed?.X ?? Math.Max(a.X, b.X) + gap * 2;
                    var (a2, b2) = horizontal ? (a with { Y = level }, b with { Y = level }) : (a with { X = level }, b with { X = level });
                    lines.Add(new(a, a2, kind));
                    lines.Add(new(b, b2, kind));
                    lines.Add(new(a2, b2, kind));
                    Note((a2 + b2) / 2);
                    break;
                }

                case SketchConstraintKind.Radius or SketchConstraintKind.Diameter:
                {
                    var radius = solution.Entity(r[0]) switch { SketchCircle ci => ci.Radius, SketchArc ar => ar.Radius, _ => 0d };
                    // Towards a label placed by hand, else an arc's middle, else up and to the right.
                    var toward = placed is { } p && Vector3.Distance(p, anchor) > 1e-6f ? Vector3.Normalize(p - anchor)
                        : solution.Entity(r[0]) is SketchArc arc ? Vector3.Normalize(V(Along(arc, 0.5)) - anchor)
                        : Vector3.Normalize(new Vector3(1, 1, 0));
                    var rim = anchor + toward * (float)radius;
                    lines.Add(new(c.Kind == SketchConstraintKind.Diameter ? anchor - toward * (float)radius : anchor, rim, kind));
                    if (placed is { } q && Vector3.Distance(q, anchor) > radius)
                    {
                        lines.Add(new(rim, q, kind)); // out to a label placed beyond the rim
                    }

                    Note(rim + toward * gap * 1.5f);
                    break;
                }

                case SketchConstraintKind.MajorRadius or SketchConstraintKind.MinorRadius when solution.Entity(r[0]) is SketchEllipse ellipse:
                {
                    // Along the half-axis it measures, from the centre out to the rim (the minor's a quarter turn
                    // counter-clockwise from the major's), its value beyond it.
                    var quadrants = SketchGeometry.Quadrants(ellipse);
                    var rim = V(quadrants[c.Kind == SketchConstraintKind.MajorRadius ? 0 : 2]);
                    lines.Add(new(anchor, rim, kind));
                    var outward = Vector3.Distance(rim, anchor) > 1e-6f ? Vector3.Normalize(rim - anchor) : Vector3.UnitX;
                    if (placed is { } q && Vector3.Distance(q, anchor) > Vector3.Distance(rim, anchor))
                    {
                        lines.Add(new(rim, q, kind));
                    }

                    Note(rim + outward * gap * 1.5f);
                    break;
                }

                case SketchConstraintKind.SweepAngle:
                    Note(Beside(r[0]));
                    break;
                default: // an angle, between its lines' middles
                    Note(anchor);
                    break;
            }
        }

        // A dimension along two points: a line beside them, joined to them, its value in the middle. A label placed by
        // hand takes the line to its distance from them, and the line reaches along to it if it's beyond an end.
        void Along2(Vector3 a, Vector3 b, SketchMark kind, Vector3? placed, Action<Vector3> note)
        {
            var d = b - a;
            var n = d.Length() > 0 ? Vector3.Normalize(new Vector3(-d.Y, d.X, 0)) : Vector3.UnitY;
            var off = placed is { } p ? Vector3.Dot(p - a, n) : gap * 2;
            var (a2, b2) = (a + n * off, b + n * off);
            lines.Add(new(a, a2, kind));
            lines.Add(new(b, b2, kind));
            lines.Add(new(a2, b2, kind));
            if (placed is { } q && d.Length() > 0)
            {
                var along = Vector3.Dot(q - a, Vector3.Normalize(d));
                if (along < 0 || along > d.Length())
                {
                    lines.Add(new(along < 0 ? a2 : b2, a2 + Vector3.Normalize(d) * along, kind));
                }
            }

            note((a2 + b2) / 2);
        }

        // Where two curves meet: their nearest ends, or the first's middle.
        Vector3 Contact(string a, string b)
        {
            // Of a curve, its ends; of a curve's end (a spline's, held tangent there), that point.
            Vector3[] Ends(string id) => id.Contains('.', StringComparison.Ordinal) ? [V(solution.Position(id))]
                : SketchGeometry.Ends(solution.Entity(id)) is var (start, end) ? [V(start), V(end)] : [];

            var pairs = Ends(a).SelectMany(p => Ends(b), (p, q) => (p, q)).ToList();
            return pairs.Count == 0 ? Beside(a) : pairs.MinBy(x => Vector3.Distance(x.p, x.q)) is var (p1, q1) ? (p1 + q1) / 2 + new Vector3(gap, gap, 0) * 0.5f : Beside(a);
        }

        var entities = Core.Sketching.SketchGeometry.Drawn(solution).Select(e => new SketchEntityState(e.Id, e switch
        {
            _ when referred.Contains(e.Id) => ModelEdges.Kind,
            _ => SketchGeometry.Kind(e),
        }, construction.Contains(e.Id), free.TryGetValue(e.Id, out var f) ? [.. f.Select(x => x.StartsWith(e.Id + ".", StringComparison.Ordinal) ? x[(e.Id.Length + 1)..] : x)] : [])).ToList();

        var state = failed ? $"Not solved: {error}"
            : solution.IsFullyConstrained ? "Fully constrained."
            : $"{solution.DegreesOfFreedom} degree{(solution.DegreesOfFreedom == 1 ? "" : "s")} of freedom left: not fully constrained.";
        return new SketchView(lines, notes, state, entities, states);
    }

    /// <summary>
    /// The symbol the view marks each constraint with (coincident has none: the joins show it), and the toolbar's buttons
    /// show beside its name. Each is in the app's typeface (Inter), the only one the browser has, or is one the viewer
    /// draws as lines (⊥ and ∥, AvaloniaLabels.DrawnSymbols): ◎, ∈ and ⚓, which Inter hasn't got, were drawn there as
    /// empty boxes, and ⊥ and ∥ were too until the viewer drew them.
    /// </summary>
    public static IReadOnlyDictionary<SketchConstraintKind, string> Symbols { get; } = new Dictionary<SketchConstraintKind, string>
    {
        [SketchConstraintKind.Horizontal] = "H",
        [SketchConstraintKind.Vertical] = "V",
        [SketchConstraintKind.Parallel] = "∥",
        [SketchConstraintKind.Perpendicular] = "⊥",
        [SketchConstraintKind.Collinear] = "—",
        [SketchConstraintKind.Tangent] = "T",
        [SketchConstraintKind.Equal] = "=",
        [SketchConstraintKind.Concentric] = "○",
        [SketchConstraintKind.Midpoint] = "M",
        [SketchConstraintKind.Symmetric] = "S",
        [SketchConstraintKind.Fix] = "Fix",
        [SketchConstraintKind.On] = "On",
    };

    /// <summary>What a diameter's value starts with: Ø, which the app's typeface has (⌀ it hasn't).</summary>
    public const string DiameterMark = "Ø";

    // The constraint's id as the drawing gives it: built the same way the drawing does, so they match.
    private static string Id(SketchDrawing drawing, SketchDrawing.Line line) => drawing.IdOf(line);

    private static Point2D Along(SketchArc a, double t)
    {
        var start = Math.Atan2(a.Start.Y - a.Center.Y, a.Start.X - a.Center.X);
        var angle = start + a.SweepAngle.Degrees * Math.PI / 180 * t;
        return new Point2D(a.Center.X + a.Radius * Math.Cos(angle), a.Center.Y + a.Radius * Math.Sin(angle));
    }

    // A circle or arc as short segments, from a start angle round a sweep, in degrees.
    private static IEnumerable<SketchStroke> Arc(Point2D centre, double radius, double startDegrees, double sweepDegrees, SketchMark kind)
    {
        var segments = Math.Max(8, (int)Math.Ceiling(Math.Abs(sweepDegrees) / 6));
        Vector3 At(int i)
        {
            var a = (startDegrees + sweepDegrees * i / segments) * Math.PI / 180;
            return new Vector3((float)(centre.X + radius * Math.Cos(a)), (float)(centre.Y + radius * Math.Sin(a)), 0);
        }

        for (var i = 0; i < segments; i++)
        {
            yield return new SketchStroke(At(i), At(i + 1), kind);
        }
    }

    private static string Round(double x) => Math.Round(x, 2).ToString("0.##", CultureInfo.InvariantCulture);
}
