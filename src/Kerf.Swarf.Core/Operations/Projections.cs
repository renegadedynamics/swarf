// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), wherever it projects a shape, so the exported program gives, refuses and warns as the node does.
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The rules of Project: a solid, some of its faces or some of its edges seen straight on from a plane, as a sketch on that
/// plane. Between the markers only Kerf, System and LINQ are used, and every type is written as the exported file's usings
/// find it.
/// <para>
/// Kerf's own Project drops faces alone, so a solid or an edge gives it nothing. So each edge is dropped onto the plane
/// here, exactly: a line is a line or a point, a circle or an ellipse is a circle, an ellipse or a straight line there
/// and back, a spline is the spline of its dropped control points. Where a face is curved, the line where it turns out of
/// sight (a cylinder's sides) is no edge of the solid, and comes from Kerf's line drawing.
/// </para>
/// <para>
/// The filled outline is Kerf's regions of those lines, each kept where a line along the plane's normal through a point well
/// inside it meets the shape, and joined: the shape's shadow, a hole only where one can see right through. The lines and
/// the filled outline are checked against one another, so an outline that doesn't close is refused, never a sketch with a
/// piece missing.
/// </para>
/// </summary>
public static class Projections
{
    // <exported>
    /// <summary>Everything given is seen end on, as points, so there are no lines to draw.</summary>
    public const string EndOn = "swarf.project-end-on";

    /// <summary>What is given encloses no area seen from the plane, so there is nothing to fill.</summary>
    public const string NoArea = "swarf.project-no-area";

    /// <summary>The lines seen don't close into an outline, or cross so that what they enclose can't be told.</summary>
    public const string NotClosed = "swarf.project-not-closed";

    /// <summary>Some of the edges given are seen end on, as points, and left out.</summary>
    public const string SomeEndOn = "swarf.project-some-end-on";

    /// <summary>A line of the outline is Kerf's approximation of a curve that has no exact form.</summary>
    public const string Approximate = "swarf.project-approximate";

    // Points nearer than this are one, in millimetres; and how nearly level or upright a curve's plane must be to be so.
    private const double Near = 1e-6, Level = 1e-10;

    /// <summary>The projection as the exported program makes it: the node's, its warnings kept (<see cref="Warned"/>).</summary>
    public static Sketch Project(object given, Frame3D plane, bool filled)
    {
        var (sketch, warnings) = Seen(given, plane, filled);
        foreach (var (code, said) in warnings)
        {
            Warned.Add(code, said);
        }

        return Placement.FromFrame(plane) * sketch;
    }

    /// <summary>
    /// What is seen of a solid, of faces or of edges from the plane, in the plane's own coordinates: its filled outline, or
    /// every line of it, those behind included; and what to warn of.
    /// </summary>
    public static (Sketch Sketch, System.Collections.Generic.IReadOnlyList<(string Code, string Said)> Warnings) Seen(object given, Frame3D plane, bool filled)
    {
        // The shadow of several bodies is their shadows joined: each is worked out by itself, so it has only its own lines.
        if (filled && given is Part several && several.Solids() is { Count: > 1 } bodies)
        {
            var each = bodies.Select(b => Seen(new Part(new[] { (Shape)b }), plane, true)).ToList();
            return (Joined(each.SelectMany(e => e.Sketch.Faces()).ToList()), Distinct(each.SelectMany(e => e.Warnings).ToList()));
        }

        var warnings = new System.Collections.Generic.List<(string, string)>();
        var home = Placement.FromFrame(plane).Inverted();
        var faces = (given switch
        {
            Part part => part.Faces().AsEnumerable(),
            ShapeList<Face> picked => picked,
            _ => [],
        }).Select(f => home * f).ToList();
        var edges = given is ShapeList<Edge> chosen ? chosen.Select(e => home * e).ToList() : EdgesOf(faces);
        var lines = new System.Collections.Generic.List<Edge>();
        var points = 0;
        foreach (var edge in edges)
        {
            if (Dropped(edge) is { } line)
            {
                lines.Add(line);
            }
            else
            {
                points++;
            }
        }

        if (given is ShapeList<Edge> && points > 0)
        {
            if (lines.Count == 0)
            {
                throw new Refused(EndOn, $"{(points == 1 ? "The edge runs" : "The edges run")} straight along the way the plane faces, so {(points == 1 ? "it is seen as a point" : "they are seen as points")}, and there is no line to draw.",
                    "Choose a plane the edges aren't square to, or other edges.");
            }

            warnings.Add((SomeEndOn, $"{points} of the {edges.Count} edges {(points == 1 ? "runs" : "run")} straight along the way the plane faces, so {(points == 1 ? "it is seen as a point, and is" : "they are seen as points, and are")} left out."));
        }

        // Where a curved face turns out of sight is no edge of the shape: Kerf's line drawing finds it. Given the faces as one
        // shape: given one by one, Kerf 0.13.0 fails where a line of one lies on a line of another (issue to be filed).
        if (faces.Any(f => !f.TryGetPlane(out _)))
        {
            var drawn = Warned.Value(global::Kerf.Drawing.DrawingOperations.ProjectLines(new[] { new Part(faces.Select(f => (Shape)f)).Shape }, global::Kerf.Drawing.Camera.Top));
            var floor = new PlaneSurface(new Plane3D(new Point3D(0, 0, 0), new Direction3D(0, 0, 1)));
            // The edge of a shadow is always in plain sight, so for a filled outline a line hidden behind the shape is left out.
            foreach (var outline in drawn.Edges.Where(e => e.Kind == global::Kerf.Drawing.LineKind.Outline && (!filled || e.IsVisible)))
            {
                if (outline.Curve is BSplineCurve2D { Degree: 1, ControlPointCount: > 2 })
                {
                    warnings.Add((Approximate, "Kerf has no exact curve for where a curved face turns out of sight here, so that part of the shape's edge is drawn as short straight lines, near it and not on it."));
                }

                var turn = Warned.Value(global::Kerf.Construction.ShapeFactory.FromCurve(outline.Curve, floor));
                // Kerf gives a straight one (a ring's side, seen from the side) as a spline: a line, so it joins on to others.
                var (a, b) = (turn.PositionAt(0), turn.PositionAt(1));
                if (Apart(a, b) is var chord && chord > Near && Enumerable.Range(1, 9).All(i => Off(turn.PositionAt(i / 10.0), a, b) <= 1e-7))
                {
                    lines.Add(Straight(a, b)!.Value);
                }
                else if (turn.Length > Near)
                {
                    lines.Add(turn);
                }
            }
        }

        lines = Once(lines);
        if (!filled)
        {
            return (new Sketch(lines.Select(e => (Shape)e)), Distinct(warnings));
        }

        return (given is ShapeList<Edge> ? Enclosed(lines) : Filled(lines, faces), Distinct(warnings));
    }

    private static System.Collections.Generic.IReadOnlyList<(string, string)> Distinct(System.Collections.Generic.List<(string, string)> warnings) => [.. warnings.Distinct()];

    // Every edge of the faces once, but for the seam of a face closed on itself, which is where Kerf joins the face up and
    // nothing a maker sees; unless the face turns out of sight just there, where Kerf's line drawing takes the seam for the
    // outline and gives no other.
    private static System.Collections.Generic.List<Edge> EdgesOf(System.Collections.Generic.List<Face> faces)
    {
        var edges = new System.Collections.Generic.List<Edge>();
        var seen = new System.Collections.Generic.HashSet<Shape>();
        foreach (var face in faces)
        {
            foreach (var edge in face.Edges())
            {
                if ((!edge.IsSeam(face) || Turns(face, edge)) && edge.TryGetCurve(out _, out _) && seen.Add(((Shape)edge).Oriented(Orientation.Forward)))
                {
                    edges.Add(edge);
                }
            }
        }

        return edges;
    }

    // Whether a face is seen edge on all along an edge of it, so that it turns out of sight there.
    private static bool Turns(Face face, Edge edge) =>
        new[] { 0.13, 0.5, 0.87 }.All(at => System.Math.Abs(face.NormalAt(edge.PositionAt(at)).Z) <= 1e-9);

    // What a shape's faces shade: the regions its lines enclose that a line of sight through them meets, joined.
    private static Sketch Filled(System.Collections.Generic.List<Edge> lines, System.Collections.Generic.List<Face> faces)
    {
        System.Collections.Generic.IReadOnlyList<Face> regions;
        try
        {
            regions = RegionsOf(lines);
        }
        catch (Refused) when (faces.Count > 1)
        {
            // Kerf can't make the areas of all the lines at once: each face's shadow by itself, joined, is the same shadow.
            var shades = new System.Collections.Generic.List<Face>();
            foreach (var face in faces)
            {
                try
                {
                    shades.AddRange(Seen(new ShapeList<Face>(new[] { face }), Frame3D.XY, true).Sketch.Faces());
                }
                catch (Refused none) when (none.Code == NoArea)
                {
                    // Edge on: it shades nothing.
                }
            }

            return shades.Count > 0 ? Whole(Joined(shades), lines) : throw Nothing();
        }

        var kept = new System.Collections.Generic.List<Face>();
        var boxes = faces.Select(f => Boxes.Of((Shape)f).Box).ToList();
        foreach (var region in regions)
        {
            double x, y;
            try
            {
                (x, y) = SketchFaces.WellInside(region);
            }
            catch (Refused thin) when (thin.Code == SketchFaces.TooThin)
            {
                // Thinner than Kerf tells two points apart: whether it is shade or a gap can't be seen, and filling it leaves
                // no crack through the outline.
                kept.Add(region);
                continue;
            }

            var sight = new Line3D(new Point3D(x, y, 0), new Direction3D(0, 0, 1));
            for (var i = 0; i < faces.Count; i++)
            {
                if (x >= boxes[i].Minimum.X - Near && x <= boxes[i].Maximum.X + Near && y >= boxes[i].Minimum.Y - Near && y <= boxes[i].Maximum.Y + Near &&
                    Warned.Value(global::Kerf.Measurement.MeasureOperations.Intersect((Shape)faces[i], sight, Near)).Any())
                {
                    kept.Add(region);
                    break;
                }
            }
        }

        if (kept.Count == 0)
        {
            throw Nothing();
        }

        return Whole(Joined(kept), lines);
    }

    private static Refused Nothing() => new(NoArea, "Seen from the plane, what was chosen is edge on and has no area, so there is nothing to fill.",
        "Choose a plane it isn't square to, or choose Lines.");

    // A filled outline, checked: every line seen lies on it, or a piece of it is missing.
    private static Sketch Whole(Sketch sketch, System.Collections.Generic.List<Edge> lines)
    {
        foreach (var line in lines)
        {
            foreach (var at in new[] { 0.21, 0.5, 0.83 })
            {
                var p = line.PositionAt(at);
                if (((Shape)sketch.Shape).DistanceTo(p) > 1e-3)
                {
                    throw new Refused(NotClosed, $"The shape seen from the plane doesn't close near ({Figure(p.X)}, {Figure(p.Y)}) mm on the plane, so filling it would leave a piece out.",
                        "Choose Lines, or project only the faces you need.");
                }
            }
        }

        return sketch;
    }

    // What some edges enclose: a closed path inside another is a hole, as a sketch's faces from Every closed path are.
    private static Sketch Enclosed(System.Collections.Generic.List<Edge> lines)
    {
        var regions = RegionsOf(lines);
        if (regions.Count == 0)
        {
            throw new Refused(NoArea, "The edges chosen enclose nothing seen from the plane, so there is nothing to fill.",
                "Choose every edge round the shape, or choose Lines.");
        }

        try
        {
            return SketchFaces.Nested(new Sketch(regions.Select(f => (Shape)f)), lines.Select(e => ("an edge", (IShape)e)));
        }
        catch (Refused refused) when (refused.Code is SketchFaces.Branches or SketchFaces.CrossesItself or SketchFaces.NotClosed or SketchFaces.TooThin)
        {
            throw new Refused(NotClosed, "Seen from the plane, the edges chosen don't make closed paths that keep apart (some cross, branch or stop short), so what they enclose can't be told.",
                "Choose only the edges round the shape and its holes, or choose Lines and make the areas from them with Regions.") { Detail = /*<*/Values.InWords.NotKerfs(/*>*/refused./*<*/Carrying./*>*/Said/*<*/)/*>*/ };
        }
    }

    // The areas some lines enclose, none where they enclose none; refused where Kerf can't tell.
    private static System.Collections.Generic.IReadOnlyList<Face> RegionsOf(System.Collections.Generic.List<Edge> lines)
    {
        if (lines.Count == 0)
        {
            return [];
        }

        // That some lines enclose nothing (a tail, a line across a corner) is expected of an outline's lines; any other warning is the node's.
        var found = Checks.Ask(Kerf.Modeling.Operations.FindRegions(lines.Select(e => (IShape)e), Frame3D.XY), out _, "modeling.curves-enclose-nothing");
        return found.TryGetValue(out var regions)
            ? [.. regions.Faces()]
            : found.Error?.Code == global::Kerf.Modeling.ModelingDiagnostics.NoRegions
                ? []
                : throw new Refused(NotClosed, "Kerf couldn't work out the areas the lines seen from the plane enclose, so they can't be filled.",
                    "Choose Lines, or project only the faces you need, or turn the plane a little.") { Detail = found.Error?.Message ?? "" };
    }

    private static Sketch Joined(System.Collections.Generic.List<Face> faces)
    {
        var first = new Sketch(new[] { (Shape)faces[0] });
        return faces.Count == 1 ? first : Warned.Value(first.Add(faces.Skip(1).Select(f => (IShape)f)));
    }

    // Lines that lie on one another drawn once: straight ones along one line that meet or overlap as the one line they make,
    // arcs of one circle or one ellipse as the one arc, or the whole of it, and of any other curve only what no other covers.
    private static System.Collections.Generic.List<Edge> Once(System.Collections.Generic.List<Edge> lines)
    {
        var straight = new System.Collections.Generic.List<(Point3D A, Point3D B)>();
        var round = new System.Collections.Generic.List<Bend>();
        var others = new System.Collections.Generic.List<Edge>();
        foreach (var line in lines)
        {
            var (a, b) = (line.PositionAt(0), line.PositionAt(1));
            if (line.GeometryKind == GeometryKind.Line)
            {
                for (var i = 0; i < straight.Count; i++)
                {
                    if (Together(straight[i], (a, b)) is { } one)
                    {
                        // The longer line may now meet one it didn't, so it is tried again from the first.
                        straight.RemoveAt(i);
                        ((a, b), i) = (one, -1);
                    }
                }

                straight.Add((a, b));
            }
            else if (Bent(line) is { } bend)
            {
                for (var i = 0; i < round.Count; i++)
                {
                    if (Together(round[i], bend) is { } one)
                    {
                        round.RemoveAt(i);
                        (bend, i) = (one, -1);
                    }
                }

                round.Add(bend);
            }
            else
            {
                others.Add(line);
            }
        }

        var drawn = new System.Collections.Generic.List<Edge>([.. straight.Select(s => Straight(s.A, s.B)!.Value), .. round.Select(r => r.Edge ?? Drawn(r))]);
        // The longest first, so a curve that lies along others is kept whole and they are what is left out.
        foreach (var other in others.OrderByDescending(o => o.Length).ToList())
        {
            drawn.AddRange(Rest(other, drawn));
        }

        return drawn;
    }

    // An arc of a circle or an ellipse on XY, or the whole of it: its middle, the way its longer half-axis goes, its two half-axes,
    // the angle it starts at and how far round it goes, anticlockwise; and the edge it was, until it is made longer.
    private sealed record Bend(Point3D Middle, double Way, double Long, double Short, double From, double Sweep, Edge? Edge)
    {
        public Point3D At(double angle) => Middle + new Vector3D(
            (Long * System.Math.Cos(angle) * System.Math.Cos(Way)) - (Short * System.Math.Sin(angle) * System.Math.Sin(Way)),
            (Long * System.Math.Cos(angle) * System.Math.Sin(Way)) + (Short * System.Math.Sin(angle) * System.Math.Cos(Way)), 0);

        // A point as if the ellipse were a circle of radius 1 about the origin.
        public (double X, double Y) Unit(Point3D p)
        {
            var (x, y) = (p.X - Middle.X, p.Y - Middle.Y);
            return (((x * System.Math.Cos(Way)) + (y * System.Math.Sin(Way))) / Long, ((y * System.Math.Cos(Way)) - (x * System.Math.Sin(Way))) / Short);
        }

        public double Angle(Point3D p) => Unit(p) is var (x, y) ? System.Math.Atan2(y, x) : 0;
    }

    private const double Turn = 2 * System.Math.PI;

    private static double Round(double angle) => angle - (Turn * System.Math.Floor(angle / Turn));

    // A circle's or an ellipse's edge as a bend; null for any other curve.
    private static Bend? Bent(Edge edge)
    {
        if (!edge.TryGetCurve(out var curve, out _))
        {
            return null;
        }

        while (curve is TrimmedCurve3D trimmed)
        {
            curve = trimmed.BasisCurve;
        }

        var (frame, major, minor) = curve switch
        {
            CircleCurve3D c => (c.Circle.Frame, c.Radius, c.Radius),
            EllipseCurve3D e => (e.Ellipse.Frame, e.MajorRadius, e.MinorRadius),
            _ => (Frame3D.XY, 0, 0),
        };
        if (major <= 0 || minor <= 0)
        {
            return null;
        }

        var whole = new Bend(Down(frame.Origin), System.Math.Atan2(frame.XDirection.Y, frame.XDirection.X), major, minor, 0, Turn, edge);
        var (a, m, b) = (edge.PositionAt(0), edge.PositionAt(0.5), edge.PositionAt(1));
        if (Apart(a, b) <= Near && edge.Length > major)
        {
            return whole;
        }

        // Anticlockwise from its first end if that way its middle comes before its last.
        var (from, to) = (whole.Angle(a), whole.Angle(b));
        return Round(whole.Angle(m) - from) < Round(to - from) ? whole with { From = from, Sweep = Round(to - from) } : whole with { From = to, Sweep = Round(from - to) };
    }

    // Two bends as one, where they lie on one circle or ellipse and share more than a point; null where they don't.
    private static Bend? Together(Bend s, Bend t)
    {
        if (System.Math.Abs(s.Long - t.Long) > Near || System.Math.Abs(s.Short - t.Short) > Near || Apart(s.Middle, t.Middle) > Near ||
            Enumerable.Range(0, 5).Any(i => s.Unit(t.At(i)) is var (x, y) && System.Math.Abs(System.Math.Sqrt((x * x) + (y * y)) - 1) * s.Long > 2 * Near))
        {
            return null;
        }

        var least = Near / s.Short;
        // Each may be written from its own axis, so where the other starts is read off the place itself.
        var at = Round(s.Angle(t.At(t.From)) - s.From);
        at = at > Turn - least ? at - Turn : at;
        if (at >= s.Sweep - least)
        {
            // The other doesn't start on this one: this one may start on the other.
            at = Round(t.Angle(s.At(s.From)) - t.From);
            if (at >= t.Sweep - least)
            {
                return null;
            }

            (s, t) = (t, s);
        }

        var sweep = System.Math.Max(s.Sweep, at + t.Sweep);
        return sweep <= s.Sweep + least ? s : sweep >= Turn - least ? s with { From = 0, Sweep = Turn, Edge = null } : s with { Sweep = sweep, Edge = null };
    }

    private static Edge Drawn(Bend b) => Rounded(b.Middle, new Vector3D(System.Math.Cos(b.Way), System.Math.Sin(b.Way), 0), b.Long, b.Short, b.From, b.From + b.Sweep, b.Sweep >= Turn);

    // What of a curve lies on none of the others: all of it, some parts, or nothing.
    private static System.Collections.Generic.List<Edge> Rest(Edge curve, System.Collections.Generic.List<Edge> others)
    {
        var box = Boxes.Of((Shape)curve).Box;
        var close = others.Where(o => Boxes.Of((Shape)o).Box is var b && b.Minimum.X <= box.Maximum.X + Near && b.Maximum.X >= box.Minimum.X - Near &&
                                      b.Minimum.Y <= box.Maximum.Y + Near && b.Maximum.Y >= box.Minimum.Y - Near).ToList();
        if (close.Count == 0 || !curve.TryGetCurve(out var along, out var range))
        {
            return [curve];
        }

        // It can stop lying on another only where one of them ends. By the curve's own parameter, as a place so far along its
        // length is slow to find on a spline of hundreds of points.
        var (first, last) = (range.Minimum, range.Maximum);
        bool Longer(double from, double to) => Apart(along.Evaluate(from), along.Evaluate((from + to) / 2)) + Apart(along.Evaluate((from + to) / 2), along.Evaluate(to)) > 2 * Near;
        var cuts = close.SelectMany(o => new[] { o.PositionAt(0), o.PositionAt(1) }).Where(p => ((Shape)curve).DistanceTo(p) <= Near)
            .Select(p => Furthest(u => -Apart(along.Evaluate(u), p), first, last)).Append(last).Order().ToList();
        var (kept, from, begun, dropped) = (new System.Collections.Generic.List<Interval>(), first, first, false);
        foreach (var to in cuts)
        {
            if (!Longer(from, to))
            {
                continue;
            }

            if (new[] { 0.11, 0.31, 0.5, 0.73, 0.89 }.All(at => along.Evaluate(from + ((to - from) * at)) is var p && close.Any(o => ((Shape)o).DistanceTo(p) <= Near)))
            {
                if (from > begun)
                {
                    kept.Add(new Interval(begun, from));
                }

                (begun, dropped) = (to, true);
            }

            from = to;
        }

        if (!dropped)
        {
            return [curve];
        }

        if (Longer(begun, last))
        {
            kept.Add(new Interval(begun, last));
        }

        return [.. kept.Select(k => Warned.Value(global::Kerf.Construction.ShapeFactory.FromCurve(along, k)))];
    }

    // How far a point is from the straight line through two others.
    private static double Off(Point3D p, Point3D a, Point3D b) =>
        System.Math.Abs(((p.X - a.X) * (b.Y - a.Y)) - ((p.Y - a.Y) * (b.X - a.X))) / Apart(a, b);

    // Two straight lines as one, where they lie along one line and share more than a point; null where they don't. Two
    // that only meet end to end stay two, as the shape has a corner there.
    private static (Point3D A, Point3D B)? Together((Point3D A, Point3D B) s, (Point3D A, Point3D B) t)
    {
        var length = Apart(s.A, s.B);
        var (dx, dy) = ((s.B.X - s.A.X) / length, (s.B.Y - s.A.Y) / length);
        double Along(Point3D p) => ((p.X - s.A.X) * dx) + ((p.Y - s.A.Y) * dy);
        double Off(Point3D p) => System.Math.Abs(((p.X - s.A.X) * dy) - ((p.Y - s.A.Y) * dx));
        if (Off(t.A) > Near || Off(t.B) > Near)
        {
            return null;
        }

        var (low, high) = Along(t.A) < Along(t.B) ? (t.A, t.B) : (t.B, t.A);
        return Along(low) >= length - Near || Along(high) <= Near ? null : (Along(low) < -Near ? low : s.A, Along(high) > length + Near ? high : s.B);
    }

    /// <summary>An edge dropped straight down onto XY, exactly; null where it is seen end on, as a point.</summary>
    public static Edge? Dropped(Edge edge)
    {
        if (!edge.TryGetCurve(out var curve, out var range))
        {
            return null;
        }

        while (curve is TrimmedCurve3D trimmed)
        {
            curve = trimmed.BasisCurve;
        }

        var (from, to) = (range.Minimum, range.Maximum);
        switch (curve)
        {
            case LineCurve3D:
                return Straight(curve.Evaluate(from), curve.Evaluate(to));
            case CircleCurve3D c:
                return Conic(c.Circle.Frame, c.Radius, c.Radius, from, to);
            case EllipseCurve3D e:
                return Conic(e.Ellipse.Frame, e.MajorRadius, e.MinorRadius, from, to);
        }

        // Any other curve as a B-spline (exactly, where it is one), its control points dropped: a spline's shadow is the
        // spline of its control points' shadows.
        var spline = curve as BSplineCurve3D ?? Warned.Value(global::Kerf.Geometry.GeometryOperations.ToBSpline(curve));
        var poles = spline.ControlPoints.Select(p => new Point3D(p.X, p.Y, 0)).ToArray();
        // Seen edge on, its shadow is a straight line, perhaps there and back.
        var far = poles.OrderByDescending(p => Apart(p, poles[0])).First();
        var reach = Apart(far, poles[0]);
        if (reach <= Near)
        {
            return null;
        }

        var (dx, dy) = ((far.X - poles[0].X) / reach, (far.Y - poles[0].Y) / reach);
        if (poles.All(p => System.Math.Abs(((p.X - poles[0].X) * dy) - ((p.Y - poles[0].Y) * dx)) <= 1e-9 * System.Math.Max(1, reach)))
        {
            double Along(double u) => spline.Evaluate(u) is var p ? ((p.X - poles[0].X) * dx) + ((p.Y - poles[0].Y) * dy) : 0;
            var (least, most) = (Furthest(u => -Along(u), from, to), Furthest(Along, from, to));
            return Straight(Down(spline.Evaluate(least)), Down(spline.Evaluate(most)));
        }

        var dropped = new BSplineCurve3D(poles, spline.Knots.ToArray(), spline.Multiplicities.ToArray(), spline.Degree, spline.IsPeriodic, spline.IsRational ? spline.Weights.ToArray() : []);
        return Warned.Value(global::Kerf.Construction.ShapeFactory.FromCurve(dropped, new Interval(from, to)));
    }

    // A circle's or an ellipse's arc dropped onto XY. Its points are the centre and two half-axes by the cosine and sine of
    // the angle; dropped, those half-axes needn't be square to one another, and the ellipse's own are found from them.
    private static Edge? Conic(Frame3D frame, double major, double minor, double from, double to)
    {
        var (o, x, y) = (frame.Origin, frame.XDirection, frame.YDirection);
        var centre = new Point3D(o.X, o.Y, 0);
        var (ax, ay, bx, by) = (major * x.X, major * x.Y, minor * y.X, minor * y.Y);
        var whole = to - from >= (2 * System.Math.PI) - 1e-9;
        Point3D At(double u) => new(o.X + (ax * System.Math.Cos(u)) + (bx * System.Math.Sin(u)), o.Y + (ay * System.Math.Cos(u)) + (by * System.Math.Sin(u)), 0);

        // The turn that makes the two half-axes square to one another.
        var turn = 0.5 * System.Math.Atan2(2 * ((ax * bx) + (ay * by)), (ax * ax) + (ay * ay) - (bx * bx) - (by * by));
        var (c, s) = (System.Math.Cos(turn), System.Math.Sin(turn));
        var (px, py, qx, qy) = ((ax * c) + (bx * s), (ay * c) + (by * s), (bx * c) - (ax * s), (by * c) - (ay * s));
        var (p, q) = (System.Math.Sqrt((px * px) + (py * py)), System.Math.Sqrt((qx * qx) + (qy * qy)));

        // Edge on: a straight line between its furthest points each way, which may be on the way and not at its ends.
        if (q <= Level * p)
        {
            var ends = new System.Collections.Generic.List<double> { from, to };
            for (var k = System.Math.Ceiling((from - turn) / System.Math.PI); turn + (k * System.Math.PI) <= to; k++)
            {
                ends.Add(turn + (k * System.Math.PI));
            }

            var along = ends.Select(u => (At: System.Math.Cos(u - turn), U: u)).ToList();
            return Straight(At(along.MinBy(e => e.At).U), At(along.MaxBy(e => e.At).U));
        }

        // The dropped ellipse's own frame, X along its longer half-axis and Z up; seen from behind, it runs the other way.
        var (first, last) = (from - turn, to - turn);
        if ((px * qy) - (py * qx) < 0)
        {
            (first, last) = (-last, -first);
        }

        return Rounded(centre, new Vector3D(px, py, 0), p, q, first, last, whole);
    }

    // An arc of an ellipse on XY, or of a circle where its half-axes are one, or the whole of either.
    private static Edge Rounded(Point3D centre, Vector3D along, double p, double q, double first, double last, bool whole)
    {
        var frame = Frame3D.At(centre, along, new Vector3D(0, 0, 1));
        if (p - q <= 1e-12 * p)
        {
            var circle = new Circle3D(frame, p);
            return whole ? Warned.Value(global::Kerf.Construction.ShapeFactory.Circle(circle))
                         : Warned.Value(global::Kerf.Construction.ShapeFactory.Arc(circle, Angle.FromRadians(first), Angle.FromRadians(last)));
        }

        var ellipse = new Ellipse3D(frame, p, q);
        return whole ? Warned.Value(global::Kerf.Construction.ShapeFactory.FromCurve(new EllipseCurve3D(ellipse)))
                     : Warned.Value(global::Kerf.Construction.ShapeFactory.Arc(ellipse, Angle.FromRadians(first), Angle.FromRadians(last)));
    }

    // Where a smooth function of a curve's parameter is greatest: the best of many places along it, then closed in on.
    private static double Furthest(System.Func<double, double> of, double from, double to)
    {
        const int places = 400;
        var step = (to - from) / places;
        var best = Enumerable.Range(0, places + 1).Select(i => from + (i * step)).MaxBy(of);
        var (low, high) = (System.Math.Max(from, best - step), System.Math.Min(to, best + step));
        for (var i = 0; i < 80; i++)
        {
            var (a, b) = (low + ((high - low) / 3), high - ((high - low) / 3));
            (low, high) = of(a) < of(b) ? (a, high) : (low, b);
        }

        var found = 0.5 * (low + high);
        return new[] { from, to, found }.MaxBy(of);
    }

    private static Point3D Down(Point3D p) => new(p.X, p.Y, 0);

    private static double Apart(Point3D a, Point3D b) => System.Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    private static Edge? Straight(Point3D a, Point3D b) =>
        Apart(a, b) <= Near ? null : Warned.Value(global::Kerf.Construction.ShapeFactory.Line(Down(a), Down(b)));

    private static string Figure(double x) => /*<*/Values.InWords.Figure(x, /*>*/(System.Math.Round(x, 3) + 0.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)/*<*/, 3)/*>*/;
    // </exported>
}
