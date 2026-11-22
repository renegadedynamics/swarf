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
                yield return ($"{e.Id}.major", e.Major);
                break;
            case SketchEllipseArc e:
                yield return ($"{e.Id}.start", e.Start);
                yield return ($"{e.Id}.end", e.End);
                yield return ($"{e.Id}.center", e.Center);
                yield return ($"{e.Id}.major", e.Major);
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
                var sweep = a.SweepAngle * Math.PI / 180;
                return new Curve(t => new Point2D(a.Center.X + a.Radius * Math.Cos(t), a.Center.Y + a.Radius * Math.Sin(t)), start, start + sweep, false,
                    Math.Max(8, (int)Math.Ceiling(a.SweepAngle / 4)));
            }

            case SketchEllipse e:
                return Ellipse(e.Center, e.Major, e.MinorRadius) is { } round ? new Curve(round, 0, 2 * Math.PI, true, 128) : null;
            case SketchEllipseArc e when Ellipse(e.Center, e.Major, e.MinorRadius) is { } at:
            {
                var (from, to) = (EllipseAngle(e.Center, e.Major, e.MinorRadius, e.Start), EllipseAngle(e.Center, e.Major, e.MinorRadius, e.End));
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
        Ellipse(e.Center, e.Major, e.MinorRadius) is { } at ? [at(0), at(Math.PI), at(Math.PI / 2), at(3 * Math.PI / 2)] : [];

    /// <summary>
    /// A curve as a run of points along it, close enough to draw it and to pick it by (a degree or so of a circle, a 128th
    /// of an ellipse, 24 to each span of a spline), from its start to its end; a closed curve ends where it began. A point
    /// has none.
    /// </summary>
    public static IReadOnlyList<Point2D> Path(SketchEntity entity)
    {
        if (Parametric(entity) is not { } c)
        {
            return [];
        }

        var points = new Point2D[c.Segments + 1];
        for (var i = 0; i <= c.Segments; i++)
        {
            points[i] = c.At(c.From + (c.To - c.From) * i / c.Segments);
        }

        return points;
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
    public static (Point2D Min, Point2D Max) Box(SketchEntity entity)
    {
        IEnumerable<Point2D> points = entity switch
        {
            SketchPoint p => [p.Position],
            SketchSpline s => s.ControlPoints,
            _ => Path(entity),
        };
        var (minX, minY, maxX, maxY) = (double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);
        foreach (var p in points)
        {
            (minX, minY, maxX, maxY) = (Math.Min(minX, p.X), Math.Min(minY, p.Y), Math.Max(maxX, p.X), Math.Max(maxY, p.Y));
        }

        return (new Point2D(minX, minY), new Point2D(maxX, maxY));
    }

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

                return angle * 180 / Math.PI <= a.SweepAngle ? Toward(a.Center, p, a.Radius) : null;
            }

            case SketchEllipse or SketchEllipseArc or SketchSpline when Parametric(entity) is { } c:
            {
                var t = NearestParameter(c, p);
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
    private static double NearestParameter(Curve c, Point2D p)
    {
        var n = c.Segments * 2;
        var best = 0;
        var bestDistance = double.MaxValue;
        for (var i = 0; i <= n; i++)
        {
            var d = Distance(c.At(c.From + (c.To - c.From) * i / n), p);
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
        if (Parametric(a) is not { } ca || Parametric(b) is not { } cb)
        {
            return [];
        }

        var (boxA, boxB) = (Box(a), Box(b));
        if (boxA.Max.X < boxB.Min.X || boxB.Max.X < boxA.Min.X || boxA.Max.Y < boxB.Min.Y || boxB.Max.Y < boxA.Min.Y)
        {
            return [];
        }

        var found = new List<Point2D>();
        var (na, nb) = (Math.Max(ca.Segments, 8), Math.Max(cb.Segments, 8));
        if (a is SketchLine)
        {
            na = 1;
        }

        if (b is SketchLine)
        {
            nb = 1;
        }

        double Pa(int i) => ca.From + (ca.To - ca.From) * i / na;
        double Pb(int j) => cb.From + (cb.To - cb.From) * j / nb;
        var pa = Enumerable.Range(0, na + 1).Select(i => ca.At(Pa(i))).ToArray();
        var pb = Enumerable.Range(0, nb + 1).Select(j => cb.At(Pb(j))).ToArray();
        for (var i = 0; i < na; i++)
        {
            for (var j = 0; j < nb; j++)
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

        return found;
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
