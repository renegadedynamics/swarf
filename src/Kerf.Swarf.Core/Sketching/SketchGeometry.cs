using Kerf.Geometry;
using Kerf.Sketching;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// What each kind of a sketch's solved geometry is, as a shape on its plane, in one place (C20, 22 November 2026): its
/// points as Kerf names them, its kind's word, the curve it draws as a run of points, the point of it nearest a point,
/// its middle, the box round it, and where two curves cross. Sketch mode draws, snaps, selects and grabs by these, and the
/// warnings of curves that cross find them so, so a kind of geometry added (an ellipse, a spline) is drawn, picked and
/// crossed like every other, never left out of a switch that knew only lines and arcs.
/// </summary>
public static class SketchGeometry
{
    /// <summary>
    /// A solved sketch's geometry as the maker has it: everything but the sketch's own axes (draft 37), which the solve is
    /// given as fixed lines through the origin only so its constraints and dimensions can name them, and a line pattern's
    /// step (<c>row/[step]</c>, request 36), there only so its copies have a step to be held by: neither is ever drawn,
    /// snapped to, selected or grabbed as a line of the drawing.
    /// </summary>
    public static IReadOnlyList<SketchEntity> Drawn(SketchSolution solution) =>
        solution.Entities.Any(e => Hidden(e.Id)) ? [.. solution.Entities.Where(e => !Hidden(e.Id))] : solution.Entities;

    /// <summary>Whether an entity of a solve is never the maker's to see: one of the sketch's own axes, or a pattern's step.</summary>
    public static bool Hidden(string id) => SketchNodes.IsAxis(id) || SketchDerived.IsStep(id);

    /// <summary>The word for an entity's kind, as the drawing writes it: point, line, circle, arc, ellipse, spline (an
    /// elliptical arc, which only a model edge could be, "elliptical arc").</summary>
    public static string Kind(SketchEntity entity) => entity switch
    {
        SketchPoint => "point",
        SketchLine => "line",
        SketchCircle => "circle",
        SketchArc => "arc",
        SketchEllipse => "ellipse",
        SketchEllipseArc => "elliptical arc",
        SketchSpline => "spline",
        _ => "curve",
    };

    /// <summary>
    /// Every point of an entity that can be joined, held or grabbed, by its reference as Kerf names it: a line's
    /// <c>start</c> and <c>end</c>; an arc's ends and <c>center</c>; a circle's <c>center</c>; an ellipse's <c>center</c>
    /// and <c>major</c> (the end of its major axis); a spline's control points, <c>start</c>, <c>p1</c>, …, <c>end</c>; a
    /// point entity by its id alone.
    /// </summary>
    public static IEnumerable<(string Reference, Point2D At)> Points(SketchEntity entity)
    {
        switch (entity)
        {
            case SketchLine l:
                yield return ($"{l.Id}.start", l.Start);
                yield return ($"{l.Id}.end", l.End);
                break;
            case SketchArc a:
                yield return ($"{a.Id}.start", a.Start);
                yield return ($"{a.Id}.end", a.End);
                yield return ($"{a.Id}.center", a.Center);
                break;
            case SketchCircle c:
                yield return ($"{c.Id}.center", c.Center);
                break;
            case SketchEllipse e:
                yield return ($"{e.Id}.center", e.Center);
                yield return ($"{e.Id}.major", e.MajorAxisEnd);
                break;
            case SketchEllipseArc e:
                yield return ($"{e.Id}.start", e.Start);
                yield return ($"{e.Id}.end", e.End);
                yield return ($"{e.Id}.center", e.Center);
                yield return ($"{e.Id}.major", e.MajorAxisEnd);
                break;
            case SketchSpline s:
                for (var i = 0; i < s.ControlPoints.Length; i++)
                {
                    yield return ($"{s.Id}.{ControlPoint(i, s.ControlPoints.Length)}", s.ControlPoints[i]);
                }

                break;
            case SketchPoint p:
                yield return (p.Id, p.Position);
                break;
        }
    }

    /// <summary>The name Kerf gives a spline's control point by its place among <paramref name="count"/>: <c>start</c>,
    /// <c>p1</c>, …, <c>end</c>.</summary>
    public static string ControlPoint(int index, int count) =>
        index == 0 ? "start" : index == count - 1 ? "end" : "p" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A curve's ends, where it has two: a line's, an arc's, an elliptical arc's or a spline's; null for a closed
    /// curve or a point.</summary>
    public static (Point2D Start, Point2D End)? Ends(SketchEntity entity) => entity switch
    {
        SketchLine l => (l.Start, l.End),
        SketchArc a => (a.Start, a.End),
        SketchEllipseArc e => (e.Start, e.End),
        SketchSpline s => (s.Start, s.End),
        _ => null,
    };

    // ----- A curve as a function of one parameter, from From to To

    private sealed record Curve(Func<double, Point2D> At, double From, double To, bool Closed, int Segments);

    private static Curve? Parametric(SketchEntity entity)
    {
        switch (entity)
        {
            case SketchLine l:
                return new Curve(t => new Point2D(l.Start.X + t * (l.End.X - l.Start.X), l.Start.Y + t * (l.End.Y - l.Start.Y)), 0, 1, false, 1);
            case SketchCircle c:
                return new Curve(t => new Point2D(c.Center.X + c.Radius * Math.Cos(t), c.Center.Y + c.Radius * Math.Sin(t)), 0, 2 * Math.PI, true, 96);
            case SketchArc a:
            {
                var start = Math.Atan2(a.Start.Y - a.Center.Y, a.Start.X - a.Center.X);
                var sweep = a.SweepAngle.Degrees * Math.PI / 180;
                return new Curve(t => new Point2D(a.Center.X + a.Radius * Math.Cos(t), a.Center.Y + a.Radius * Math.Sin(t)), start, start + sweep, false,
                    Math.Max(8, (int)Math.Ceiling(a.SweepAngle.Degrees / 4)));
            }

            case SketchEllipse e:
                return Ellipse(e.Center, e.MajorAxisEnd, e.MinorRadius) is { } round ? new Curve(round, 0, 2 * Math.PI, true, 128) : null;
            case SketchEllipseArc e when Ellipse(e.Center, e.MajorAxisEnd, e.MinorRadius) is { } at:
            {
                var (from, to) = (EllipseAngle(e.Center, e.MajorAxisEnd, e.MinorRadius, e.Start), EllipseAngle(e.Center, e.MajorAxisEnd, e.MinorRadius, e.End));
                while (to <= from)
                {
                    to += 2 * Math.PI;
                }

                return new Curve(at, from, to, false, Math.Max(16, (int)Math.Ceiling((to - from) / (2 * Math.PI) * 128)));
            }

            case SketchSpline s:
                // Kerf's own evaluation of its spline (the curve its edge is, exactly): its parameter runs over its spans.
                return new Curve(t => s.Evaluate(Math.Clamp(t, 0, s.Spans)), 0, s.Spans, false, 24 * s.Spans);
            default:
                return null;
        }
    }

    /// <summary>An ellipse's point at its parameter angle θ, C + a·cos θ·û + b·sin θ·v̂ (û along its major axis, v̂ a
    /// quarter turn counter-clockwise from it, as Kerf has its minor axis); null where it has no axis.</summary>
    public static Func<double, Point2D>? Ellipse(Point2D centre, Point2D major, double minor)
    {
        var (mx, my) = (major.X - centre.X, major.Y - centre.Y);
        var a = Math.Sqrt(mx * mx + my * my);
        if (a == 0)
        {
            return null;
        }

        var (ux, uy) = (mx / a, my / a);
        return t => new Point2D(centre.X + a * Math.Cos(t) * ux - minor * Math.Sin(t) * uy, centre.Y + a * Math.Cos(t) * uy + minor * Math.Sin(t) * ux);
    }

    // A point's parameter angle on an ellipse, by its coordinates along the major and minor axes.
    private static double EllipseAngle(Point2D centre, Point2D major, double minor, Point2D p)
    {
        var (mx, my) = (major.X - centre.X, major.Y - centre.Y);
        var a = Math.Sqrt(mx * mx + my * my);
        var (dx, dy) = (p.X - centre.X, p.Y - centre.Y);
        var along = (dx * mx + dy * my) / a;
        var across = (mx * dy - my * dx) / a;
        return Math.Atan2(across / Math.Max(minor, 1e-300), along / a);
    }

    /// <summary>The four points where an ellipse's axes meet it, the ends of its major axis first: (C + m, C − m, C + n,
    /// C − n), m its major and n its minor half-axis.</summary>
    public static Point2D[] Quadrants(SketchEllipse e) =>
        Ellipse(e.Center, e.MajorAxisEnd, e.MinorRadius) is { } at ? [at(0), at(Math.PI), at(Math.PI / 2), at(3 * Math.PI / 2)] : [];

    /// <summary>
    /// A curve as a run of points along it, close enough to draw it and to pick it by (a degree or so of a circle, a 128th
    /// of an ellipse, 24 to each span of a spline), from its start to its end; a closed curve ends where it began. A point
    /// has none.
    /// </summary>
    public static IReadOnlyList<Point2D> Path(SketchEntity entity) => Known(entity).Path;

    // What is worked out of an entity once, however often it's asked (a pointer's every move, every pair of curves): its
    // curve, its run of points, its box, and the boxes of its runs of a few segments, for crossings to pass over most of a
    // long curve at once. Kept by the entity itself, which a solve makes afresh and never changes, so it is always the
    // entity's, and goes with it.
    private sealed record Worked(Curve? Curve, Point2D[] Path, (Point2D Min, Point2D Max) Box, (double MinX, double MinY, double MaxX, double MaxY)[] Chunks);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SketchEntity, Worked> Kept = new();

    // Segments to a chunk.
    private const int Chunk = 8;

    private static Worked Known(SketchEntity entity) => Kept.GetValue(entity, Work);

    private static Worked Work(SketchEntity entity)
    {
        var c = Parametric(entity);
        var path = new Point2D[c is null ? 0 : c.Segments + 1];
        for (var i = 0; c is not null && i <= c.Segments; i++)
        {
            path[i] = c.At(c.From + (c.To - c.From) * i / c.Segments);
        }

        IEnumerable<Point2D> bounded = entity switch
        {
            SketchPoint p => [p.Position],
            SketchSpline s => s.ControlPoints,
            _ => path,
        };
        var (minX, minY, maxX, maxY) = (double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);
        foreach (var q in bounded)
        {
            (minX, minY, maxX, maxY) = (Math.Min(minX, q.X), Math.Min(minY, q.Y), Math.Max(maxX, q.X), Math.Max(maxY, q.Y));
        }

        var chunks = new List<(double, double, double, double)>();
        for (var k = 0; k + 1 < path.Length; k += Chunk)
        {
            var (a, b, x, y) = (double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);
            for (var i = k; i <= Math.Min(k + Chunk, path.Length - 1); i++)
            {
                (a, b, x, y) = (Math.Min(a, path[i].X), Math.Min(b, path[i].Y), Math.Max(x, path[i].X), Math.Max(y, path[i].Y));
            }

            chunks.Add((a, b, x, y));
        }

        return new Worked(c, path, (new Point2D(minX, minY), new Point2D(maxX, maxY)), [.. chunks]);
    }

    /// <summary>A curve's control polygon, where it has one: a spline's control points in order. Empty for anything
    /// else.</summary>
    public static IReadOnlyList<Point2D> ControlPolygon(SketchEntity entity) => entity is SketchSpline s ? [.. s.ControlPoints] : [];

    /// <summary>The point halfway along a line, or round an arc; null for anything else (a circle, an ellipse and a spline
    /// have no middle a constraint can hold).</summary>
    public static Point2D? Middle(SketchEntity entity) => entity switch
    {
        SketchLine l => new Point2D((l.Start.X + l.End.X) / 2, (l.Start.Y + l.End.Y) / 2),
        SketchArc a => Parametric(a) is { } c ? c.At((c.From + c.To) / 2) : null,
        _ => null,
    };

    /// <summary>The box round an entity, as (minimum, maximum); a curve's from its points along it, a spline's from its
    /// control points too (its curve lies within them).</summary>
    public static (Point2D Min, Point2D Max) Box(SketchEntity entity) => Known(entity).Box;

    /// <summary>
    /// The point of a curve nearest a point, and how far it is: on a line between its ends, an arc or an elliptical arc
    /// within its ends, anywhere round a circle or an ellipse, along a spline between its ends. Null for a point entity, or
    /// a line, an arc or an elliptical arc where the nearest is beyond an end.
    /// </summary>
    public static Point2D? Nearest(SketchEntity entity, Point2D p)
    {
        switch (entity)
        {
            case SketchLine l:
            {
                var (dx, dy) = (l.End.X - l.Start.X, l.End.Y - l.Start.Y);
                var length = dx * dx + dy * dy;
                if (length == 0)
                {
                    return null;
                }

                var t = ((p.X - l.Start.X) * dx + (p.Y - l.Start.Y) * dy) / length;
                return t is > 0 and < 1 ? new Point2D(l.Start.X + t * dx, l.Start.Y + t * dy) : null;
            }

            case SketchCircle c when Distance(p, c.Center) > 0:
                return Toward(c.Center, p, c.Radius);
            case SketchArc a when Distance(p, a.Center) > 0:
            {
                var start = Math.Atan2(a.Start.Y - a.Center.Y, a.Start.X - a.Center.X);
                var angle = Math.Atan2(p.Y - a.Center.Y, p.X - a.Center.X) - start;
                while (angle < 0)
                {
                    angle += 2 * Math.PI;
                }

                return angle * 180 / Math.PI <= a.SweepAngle.Degrees ? Toward(a.Center, p, a.Radius) : null;
            }

            case SketchEllipse or SketchEllipseArc or SketchSpline when Known(entity) is { Curve: { } c } worked:
            {
                var t = NearestParameter(c, worked.Path, p);
                // Within an open curve's ends, not at them: an end is a point of its own, joined rather than lain on.
                return !c.Closed && (t <= c.From || t >= c.To) ? null : c.At(t);
            }

            default:
                return null;
        }
    }

    /// <summary>How far a point is from an entity: from a point entity, its distance; from a curve, from the nearest point
    /// of it, its ends included.</summary>
    public static double DistanceTo(SketchEntity entity, Point2D p)
    {
        if (entity is SketchPoint point)
        {
            return Distance(p, point.Position);
        }

        if (Nearest(entity, p) is { } near)
        {
            return Distance(p, near);
        }

        return Ends(entity) is var (start, end) ? Math.Min(Distance(p, start), Distance(p, end)) : double.MaxValue;
    }

    // The parameter of the point of a curve nearest a point: the nearest of its samples, then the nearest of the segments
    // either side, then a few steps of golden-section search on the distance, which is smooth along any of these curves.
    private static double NearestParameter(Curve c, Point2D[] path, Point2D p)
    {
        // The nearest of its points worked out once (Known), then searched between its neighbours.
        var n = path.Length - 1;
        var best = 0;
        var bestDistance = double.MaxValue;
        for (var i = 0; i <= n; i++)
        {
            var d = (path[i].X - p.X) * (path[i].X - p.X) + (path[i].Y - p.Y) * (path[i].Y - p.Y);
            if (d < bestDistance)
            {
                (best, bestDistance) = (i, d);
            }
        }

        var step = (c.To - c.From) / n;
        var (lo, hi) = (c.From + (best - 1) * step, c.From + (best + 1) * step);
        if (!c.Closed)
        {
            (lo, hi) = (Math.Max(lo, c.From), Math.Min(hi, c.To));
        }

        const double golden = 0.6180339887498949;
        var (x1, x2) = (hi - golden * (hi - lo), lo + golden * (hi - lo));
        var (f1, f2) = (Distance(c.At(x1), p), Distance(c.At(x2), p));
        for (var k = 0; k < 60 && hi - lo > 1e-13 * Math.Max(1, Math.Abs(hi)); k++)
        {
            if (f1 < f2)
            {
                (hi, x2, f2) = (x2, x1, f1);
                x1 = hi - golden * (hi - lo);
                f1 = Distance(c.At(x1), p);
            }
            else
            {
                (lo, x1, f1) = (x1, x2, f2);
                x2 = lo + golden * (hi - lo);
                f2 = Distance(c.At(x2), p);
            }
        }

        return (lo + hi) / 2;
    }

    /// <summary>
    /// Where two curves cross, transversally (not where they only touch), each point within both curves' ends: found from
    /// the runs of points along them (<see cref="Path"/>), each crossing of two of their segments then made exact by Newton's
    /// method on the curves themselves. For any two curves; the analytic answers for lines, circles and arcs are where
    /// those are wanted.
    /// </summary>
    public static IReadOnlyList<Point2D> Crossing(SketchEntity a, SketchEntity b)
    {
        var (wa, wb) = (Known(a), Known(b));
        if (wa.Curve is not { } ca || wb.Curve is not { } cb)
        {
            return [];
        }

        var (boxA, boxB) = (wa.Box, wb.Box);
        if (boxA.Max.X < boxB.Min.X || boxB.Max.X < boxA.Min.X || boxA.Max.Y < boxB.Min.Y || boxB.Max.Y < boxA.Min.Y)
        {
            return [];
        }

        // Each curve's points worked out once (Known); a run of a few segments of one passed over at once where its box
        // misses the other's run, so only the segments near a crossing are tried. Slack for a crossing at a segment's end
        // seen from either side: a run's box grown by a quarter of its longest segment either way.
        var found = new List<Point2D>();
        var (pa, pb) = (wa.Path, wb.Path);
        var (na, nb) = (pa.Length - 1, pb.Length - 1);
        double Pa(int i) => ca.From + (ca.To - ca.From) * i / na;
        double Pb(int j) => cb.From + (cb.To - cb.From) * j / nb;
        var slack = 0.25 * Math.Max(Longest(pa), Longest(pb));
        for (var ci = 0; ci < wa.Chunks.Length; ci++)
        {
            for (var cj = 0; cj < wb.Chunks.Length; cj++)
            {
                var (u, v) = (wa.Chunks[ci], wb.Chunks[cj]);
                if (u.MaxX + slack < v.MinX || v.MaxX + slack < u.MinX || u.MaxY + slack < v.MinY || v.MaxY + slack < u.MinY)
                {
                    continue;
                }

                for (var i = ci * Chunk; i < Math.Min((ci + 1) * Chunk, na); i++)
                {
                    for (var j = cj * Chunk; j < Math.Min((cj + 1) * Chunk, nb); j++)
                    {
                        if (Segments(pa[i], pa[i + 1], pb[j], pb[j + 1], 0.25) is not var (s, t))
                        {
                            continue;
                        }

                        if (Refined(ca, cb, Pa(i) + s * (Pa(i + 1) - Pa(i)), Pb(j) + t * (Pb(j + 1) - Pb(j))) is { } at &&
                            !found.Any(f => Distance(f, at) <= 1e-6))
                        {
                            found.Add(at);
                        }
                    }
                }
            }
        }

        return found;
    }

    /// <summary>
    /// Where a curve crosses itself (a spline drawn as a figure of eight, or winding twice round), away from its own ends:
    /// found from its run of points, each crossing of two segments that aren't neighbours made exact on the curve itself.
    /// A line, a circle, an arc and an ellipse never cross themselves.
    /// </summary>
    public static IReadOnlyList<Point2D> SelfCrossing(SketchEntity entity)
    {
        if (entity is not SketchSpline || Known(entity) is not { Curve: { } c } worked)
        {
            return [];
        }

        var points = worked.Path;
        var n = points.Length - 1;
        double P(int i) => c.From + (c.To - c.From) * i / n;
        var boxes = Enumerable.Range(0, n).Select(i => (Math.Min(points[i].X, points[i + 1].X), Math.Min(points[i].Y, points[i + 1].Y),
                                                        Math.Max(points[i].X, points[i + 1].X), Math.Max(points[i].Y, points[i + 1].Y))).ToArray();
        var (start, end) = (points[0], points[^1]);
        var found = new List<Point2D>();
        var step = (c.To - c.From) / n;
        var chunks = worked.Chunks;
        // Runs of a few segments first, by their boxes (Known), then the segments of those that meet: neighbouring segments
        // always touch, so only those two apart or more are tried.
        for (var ci = 0; ci < chunks.Length; ci++)
        {
            for (var cj = ci; cj < chunks.Length; cj++)
            {
                var (u, v) = (chunks[ci], chunks[cj]);
                if (u.MaxX < v.MinX || v.MaxX < u.MinX || u.MaxY < v.MinY || v.MaxY < u.MinY)
                {
                    continue;
                }

                for (var i = ci * Chunk; i < Math.Min((ci + 1) * Chunk, n); i++)
                {
                    for (var j = Math.Max(i + 2, cj * Chunk); j < Math.Min((cj + 1) * Chunk, n); j++)
                    {
                        var (x, y) = (boxes[i], boxes[j]);
                        if (x.Item3 < y.Item1 || y.Item3 < x.Item1 || x.Item4 < y.Item2 || y.Item4 < x.Item2 ||
                            Segments(points[i], points[i + 1], points[j], points[j + 1], 0) is not var (s, t))
                        {
                            continue;
                        }

                        if (Refined(c, c, P(i) + s * step, P(j) + t * step) is { } at && Distance(at, start) > 1e-6 && Distance(at, end) > 1e-6 &&
                            !found.Any(f => Distance(f, at) <= 1e-6))
                        {
                            found.Add(at);
                        }
                    }
                }
            }
        }

        // A closed spline's join is no end, though crossings there are passed over above: where the curve passes through
        // its own join and crosses it there (a figure of eight drawn through where it closes), it is said; where it only
        // meets itself end to start, smoothly or at a corner, it isn't.
        if (Distance(start, end) <= 1e-6 && ThroughJoin(c, points, step) is { } join && !found.Any(f => Distance(f, join) <= 1e-6))
        {
            found.Add(join);
        }

        return found;
    }

    // Where a closed curve passes through its own join away from its ends and crosses there: its interior's tangent with the
    // curve's start on one side of it and its finish on the other. Null where it doesn't pass through, or only touches
    // (both on one side, or along it).
    private static Point2D? ThroughJoin(Curve c, Point2D[] points, double step)
    {
        var join = points[0];
        var n = points.Length - 1;
        var h = 1e-7 * Math.Max(1, c.To - c.From);
        (double X, double Y) D(double x) => ((c.At(x + h).X - c.At(x - h).X) / (2 * h), (c.At(x + h).Y - c.At(x - h).Y) / (2 * h));
        // Leaving the join and coming back to it, one-sided, as the curve has nothing beyond its ends.
        var leaving = ((c.At(c.From + h).X - join.X) / h, (c.At(c.From + h).Y - join.Y) / h);
        var back = ((c.At(c.To - h).X - join.X) / h, (c.At(c.To - h).Y - join.Y) / h);
        for (var i = 1; i + 1 < n; i++)
        {
            // A segment the join lies near (within the segment's own length, more than the curve strays from it), then the
            // nearest point of the curve to the join, made exact on (C(t) − J)·C′(t) = 0.
            var (p, q) = (points[i], points[i + 1]);
            var (dx, dy) = (q.X - p.X, q.Y - p.Y);
            var length = dx * dx + dy * dy;
            if (length == 0)
            {
                continue;
            }

            var along = Math.Clamp(((join.X - p.X) * dx + (join.Y - p.Y) * dy) / length, 0, 1);
            if (Distance(new Point2D(p.X + along * dx, p.Y + along * dy), join) > Math.Sqrt(length))
            {
                continue;
            }

            var t = c.From + (i + along) * step;
            for (var k = 0; k < 30; k++)
            {
                // Gauss-Newton: near a pass through the join, C(t) − J is small, so C″'s part of the slope is too.
                var (at, d) = (c.At(t), D(t));
                var g = (at.X - join.X) * d.X + (at.Y - join.Y) * d.Y;
                var slope = d.X * d.X + d.Y * d.Y;
                if (slope == 0)
                {
                    break;
                }

                var dt = g / slope;
                t -= dt;
                if (Math.Abs(dt) <= 1e-14 * Math.Max(1, Math.Abs(t)))
                {
                    break;
                }
            }

            // The join itself, at either end of the curve, isn't a pass through it.
            if (t <= c.From + 1.5 * step || t >= c.To - 1.5 * step || Distance(c.At(t), join) > 1e-7)
            {
                continue;
            }

            var tangent = D(t);
            var size = Math.Sqrt(tangent.X * tangent.X + tangent.Y * tangent.Y);
            double Side((double X, double Y) v) => (tangent.X * v.Y - tangent.Y * v.X) / Math.Max(1e-300, size * Math.Sqrt(v.X * v.X + v.Y * v.Y));
            var (one, other) = (Side(leaving), Side(back));
            if (Math.Abs(one) > 1e-6 && Math.Abs(other) > 1e-6 && Math.Sign(one) != Math.Sign(other))
            {
                return join;
            }
        }

        return null;
    }

    // The longest segment of a run of points.
    private static double Longest(Point2D[] path)
    {
        var most = 0.0;
        for (var i = 0; i + 1 < path.Length; i++)
        {
            most = Math.Max(most, Distance(path[i], path[i + 1]));
        }

        return most;
    }

    // Where two segments meet, as the part of the way along each (within a little beyond each segment's ends, so a crossing
    // at a segment's end isn't missed between two); null if they don't.
    private static (double S, double T)? Segments(Point2D p, Point2D q, Point2D r, Point2D u, double slack)
    {
        var (dx, dy, ex, ey) = (q.X - p.X, q.Y - p.Y, u.X - r.X, u.Y - r.Y);
        var cross = dx * ey - dy * ex;
        if (cross == 0)
        {
            return null;
        }

        var s = ((r.X - p.X) * ey - (r.Y - p.Y) * ex) / cross;
        var t = ((r.X - p.X) * dy - (r.Y - p.Y) * dx) / cross;
        return s >= -slack && s <= 1 + slack && t >= -slack && t <= 1 + slack ? (s, t) : null;
    }

    // A crossing made exact: Newton's method on A(s) − B(t) = 0, the derivatives by central differences; the point, where it
    // converges within both curves' ends and the curves cross there (their tangents more than a hair from parallel).
    private static Point2D? Refined(Curve a, Curve b, double s, double t)
    {
        var (ha, hb) = (1e-7 * Math.Max(1, a.To - a.From), 1e-7 * Math.Max(1, b.To - b.From));
        (double X, double Y) D(Curve c, double x, double h)
        {
            var (p, q) = (c.At(x + h), c.At(x - h));
            return ((p.X - q.X) / (2 * h), (p.Y - q.Y) / (2 * h));
        }

        for (var k = 0; k < 30; k++)
        {
            var (pa, pb) = (a.At(s), b.At(t));
            var (fx, fy) = (pa.X - pb.X, pa.Y - pb.Y);
            var (da, db) = (D(a, s, ha), D(b, t, hb));
            // [da, −db] (ds, dt) = −f
            var det = da.X * -db.Y - -db.X * da.Y;
            if (det == 0)
            {
                return null;
            }

            var ds = (-fx * -db.Y - -db.X * -fy) / det;
            var dt = (da.X * -fy - -fx * da.Y) / det;
            (s, t) = (s + ds, t + dt);
            if (Math.Abs(ds) <= 1e-14 * Math.Max(1, Math.Abs(s)) && Math.Abs(dt) <= 1e-14 * Math.Max(1, Math.Abs(t)))
            {
                break;
            }
        }

        static double Wrap(Curve c, double x) => c.Closed ? c.From + ((x - c.From) % (c.To - c.From) + (c.To - c.From)) % (c.To - c.From) : x;
        (s, t) = (Wrap(a, s), Wrap(b, t));
        const double inside = 1e-9;
        if (!a.Closed && (s < a.From - inside || s > a.To + inside) || !b.Closed && (t < b.From - inside || t > b.To + inside))
        {
            return null;
        }

        var (end, other) = (a.At(s), b.At(t));
        if (Distance(end, other) > 1e-7)
        {
            return null;
        }

        // Only a crossing: where the tangents are nearly parallel the curves only touch.
        var (ta, tb) = (D(a, s, ha), D(b, t, hb));
        var sine = (ta.X * tb.Y - ta.Y * tb.X) / Math.Max(1e-300, Math.Sqrt((ta.X * ta.X + ta.Y * ta.Y) * (tb.X * tb.X + tb.Y * tb.Y)));
        return Math.Abs(sine) <= 1e-6 ? null : new Point2D((end.X + other.X) / 2, (end.Y + other.Y) / 2);
    }

    private static Point2D Toward(Point2D centre, Point2D p, double radius)
    {
        var d = Distance(p, centre);
        return new Point2D(centre.X + (p.X - centre.X) * radius / d, centre.Y + (p.Y - centre.Y) * radius / d);
    }

    private static double Distance(Point2D a, Point2D b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
