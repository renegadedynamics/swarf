using Kerf.Exchange;
using System.Globalization;
using System.Text;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Export;

/// <summary>
/// One piece of a flat outline, in the outline's own plane, in millimetres: what SVG and DXF are written from. A line,
/// an arc of a circle or a whole circle is written exactly; a curve neither file can hold as it is, as points within the
/// export tolerance, said.
/// </summary>
public abstract record Segment2D
{
    /// <summary>Where it starts and ends (the same point for a circle).</summary>
    public abstract (double X, double Y) Start { get; }

    /// <inheritdoc cref="Start"/>
    public abstract (double X, double Y) End { get; }

    /// <summary>Its length along the curve, as written.</summary>
    public abstract double Length { get; }
}

/// <summary>A straight line.</summary>
public sealed record Line2D((double X, double Y) From, (double X, double Y) To) : Segment2D
{
    public override (double X, double Y) Start => From;
    public override (double X, double Y) End => To;
    public override double Length => Math.Sqrt(Math.Pow(To.X - From.X, 2) + Math.Pow(To.Y - From.Y, 2));
}

/// <summary>An arc of a circle from <paramref name="From"/> to <paramref name="To"/>, turning <paramref name="Sweep"/>
/// radians, counter-clockwise where positive.</summary>
public sealed record Arc2D((double X, double Y) Centre, double Radius, (double X, double Y) From, (double X, double Y) To, double Sweep) : Segment2D
{
    public override (double X, double Y) Start => From;
    public override (double X, double Y) End => To;
    public override double Length => Radius * Math.Abs(Sweep);
}

/// <summary>A whole circle.</summary>
public sealed record Circle2D((double X, double Y) Centre, double Radius) : Segment2D
{
    public override (double X, double Y) Start => (Centre.X + Radius, Centre.Y);
    public override (double X, double Y) End => Start;
    public override double Length => 2 * Math.PI * Radius;
}

/// <summary>A curve written as points along it, none further from it than the tolerance (an ellipse or a spline in SVG).</summary>
public sealed record Points2D(IReadOnlyList<(double X, double Y)> Points, string Kind) : Segment2D
{
    public override (double X, double Y) Start => Points[0];
    public override (double X, double Y) End => Points[^1];

    public override double Length
    {
        get
        {
            double length = 0;
            for (var i = 1; i < Points.Count; i++)
            {
                length += Math.Sqrt(Math.Pow(Points[i].X - Points[i - 1].X, 2) + Math.Pow(Points[i].Y - Points[i - 1].Y, 2));
            }

            return length;
        }
    }
}

/// <summary>
/// A flat outline to write: its edges in its own plane (a sketch's own XY, or a face's plane seen from outside the
/// part), the same shape moved into that plane for Kerf's DXF writer, and what is so of it that the maker should know.
/// </summary>
/// <param name="Segments">Each edge as it is written to SVG, in Kerf's order.</param>
/// <param name="Local">The edges moved into the outline's plane, as Kerf's DXF writer takes them.</param>
/// <param name="Min">The outline's lower-left corner, in millimetres.</param>
/// <param name="Max">Its upper-right corner.</param>
public sealed record Outline(IReadOnlyList<Segment2D> Segments, IShape Local, (double X, double Y) Min, (double X, double Y) Max)
{
    /// <summary>The notes said with the file: curves approximated, and whatever the outline's maker added.</summary>
    public IReadOnlyList<Notice> Notes { get; init; } = [];

    /// <summary>The edges whose kind DXF can't hold exactly (an offset curve, a parabola), which Kerf writes as points
    /// within the tolerance.</summary>
    public IReadOnlyList<string> NotExactInDxf { get; init; } = [];
}

/// <summary>
/// SVG and DXF of a flat outline (the roadmap's "Export and the slicer": the 2D out, for a laser cutter, a vinyl cutter or
/// a paper template): a sketch's geometry, or a flat face of the model with its holes, at true size. A line, an arc or a
/// circle is written as one, never as points; any other curve is written exactly where the format can (DXF holds
/// ellipses and splines) and else as points within the export tolerance, which is said. **Every kind of curve has its one
/// place, <see cref="Segment"/>:** a new kind of sketch geometry is added there, and a kind it doesn't know is refused,
/// never written as something else.
/// </summary>
public static class Outlines
{
    /// <summary>The stroke an SVG's lines are drawn with, in millimetres: a hairline, which laser cutters' programs take
    /// as a line to cut (a thousandth of an inch).</summary>
    public const double Hairline = 0.0254;

    /// <summary>The layer a DXF's outline is drawn on.</summary>
    public const string Layer = "outline";

    /// <summary>
    /// The outline of a shape's edges in a plane (<paramref name="plane"/>'s own XY), each edge once. Throws
    /// <see cref="ShapeExportException"/> where there is no edge, an edge doesn't lie in the plane, or an edge is of a kind
    /// Swarf doesn't know.
    /// </summary>
    public static Outline Of(IShape shape, Frame3D plane, string what, ExportSettings settings)
    {
        var local = plane.ToLocalCoordinates(shape);
        var edges = local.Edges();
        if (edges.Count == 0)
        {
            throw new ShapeExportException($"{what} has no lines or curves to write.", "swarf.export-nothing")
            {
                Try = "Draw something in the sketch first, or pick a face of the model.",
            };
        }

        var box = Boxes.Of(local).Box;
        if (box.Maximum.Z - box.Minimum.Z > 1e-6 || box.Minimum.Z < -1e-6 || box.Maximum.Z > 1e-6)
        {
            throw new ShapeExportException($"{what} isn't flat: it doesn't all lie in one plane, so it can't be written at true size.", "swarf.export-not-flat");
        }

        var pieces = new List<(Segment2D Segment, Edge? Edge, string Kind, bool DxfExact)>();
        foreach (var edge in edges)
        {
            var (segment, kind, dxfExact) = Segment(edge, settings.Millimetres);
            pieces.Add((segment, edge, kind, dxfExact));
        }

        // A sketch's curves, as drawn: where they cross (a pattern's copies overlapping), Kerf's regions have split each
        // at every crossing, and the pieces of each are joined again (Whole). The local shape is made again only then.
        var whole = Whole(pieces);
        IShape written = local;
        if (!ReferenceEquals(whole, pieces))
        {
            written = new Sketch(whole.Select(p => (Shape)p.Edge!));
        }

        var segments = new List<Segment2D>();
        var approximated = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var notExact = new List<string>();
        foreach (var (segment, _, kind, dxfExact) in whole)
        {
            segments.Add(segment);
            if (segment is Points2D)
            {
                approximated[kind] = approximated.GetValueOrDefault(kind) + 1;
            }

            if (!dxfExact)
            {
                notExact.Add(kind);
            }
        }

        var notes = new List<Notice>();
        if (approximated.Count > 0)
        {
            var kinds = string.Join(", ", approximated.Select(k => $"{k.Value} {k.Key}{(k.Value == 1 ? "" : "s")}"));
            notes.Add(new Notice("swarf.curve-approximated",
                                 $"SVG has no exact form for {kinds}, so {(approximated.Values.Sum() == 1 ? "it is" : "they are")} written as points along the curve, none more than the tolerance of {BodyMeshes.Tolerance(settings)} off it.")
            {
                Try = "DXF writes ellipses and splines exactly; set a finer export tolerance for closer points.",
            });
        }

        return new Outline(Chained(segments), written, (box.Minimum.X, box.Minimum.Y), (box.Maximum.X, box.Maximum.Y)) { Notes = notes, NotExactInDxf = notExact };
    }

    /// <summary>
    /// The pieces with each circle, arc or line that Kerf's regions split where curves cross joined again into the curve
    /// as drawn: a sketch's faces are the regions of its curves, so where they cross (a pattern's copies overlapping, a
    /// line drawn across a circle) each curve is split at every crossing, and the file would hold pieces a cutter follows
    /// round the wrong way at a crossing, and a reader joins into loops that were never drawn. Joined only where more than
    /// two ends meet (a crossing, or a curve ending on another), never where two drawn curves meet end to end; the pieces
    /// of one curve are those on the same circle, or the same straight line, that meet there. Given back as they were
    /// (the same list) where nothing is joined, so a sketch whose curves don't cross is written exactly as before.
    /// Any other kind of curve (an ellipse's or a spline's pieces) is left as Kerf split it.
    /// </summary>
    private static List<(Segment2D Segment, Edge? Edge, string Kind, bool DxfExact)> Whole(List<(Segment2D Segment, Edge? Edge, string Kind, bool DxfExact)> pieces)
    {
        // How many ends meet at a point.
        var ends = pieces.Where(p => p.Segment is not Circle2D).SelectMany(p => new[] { p.Segment.Start, p.Segment.End }).ToList();
        int Meeting((double X, double Y) at) => ends.Count(e => Near(e, at));
        bool Crossing((double X, double Y) at) => Meeting(at) > 2;
        if (!ends.Any(Crossing))
        {
            return pieces;
        }

        var used = new bool[pieces.Count];
        var result = new List<(Segment2D Segment, Edge? Edge, string Kind, bool DxfExact)>();
        var joined = false;
        // A piece lying on another, along all its length (the edge between the two faces a line drawn across a shape parts
        // it into, where the line itself is too), is left out: a cutter would cut it twice. Of two the same, the later.
        for (var k = 0; k < pieces.Count; k++)
        {
            for (var j = 0; j < pieces.Count && !used[k]; j++)
            {
                if (j != k && !used[j] && Covers(pieces[j].Segment, pieces[k].Segment) && (j < k || !Covers(pieces[k].Segment, pieces[j].Segment)))
                {
                    (used[k], joined) = (true, true);
                }
            }
        }

        for (var k = 0; k < pieces.Count; k++)
        {
            if (used[k])
            {
                continue;
            }

            // The pieces of the same curve as this one, each its own way round made the same way (an arc counter-clockwise,
            // a line along the same direction).
            List<int> same;
            switch (pieces[k].Segment)
            {
                case Arc2D arc:
                    same = [.. Enumerable.Range(k, pieces.Count - k).Where(j => !used[j] && pieces[j].Segment is Arc2D other &&
                                                                         Near(other.Centre, arc.Centre) && Math.Abs(other.Radius - arc.Radius) < 1e-6)];
                    break;
                case Line2D line:
                    same = [.. Enumerable.Range(k, pieces.Count - k).Where(j => !used[j] && pieces[j].Segment is Line2D other && OnOneLine(line, other))];
                    break;
                default:
                    used[k] = true;
                    result.Add(pieces[k]);
                    continue;
            }

            var forward = same.Select(j => Forward(pieces[j].Segment, pieces[k].Segment)).ToList();
            // Chains of them end to end, joined only through a crossing: each from a piece no other leads into there.
            var left = Enumerable.Range(0, same.Count).ToHashSet();
            int? Next(int i) => left.Order().Where(j => j != i && Near(forward[j].Start, forward[i].End) && Crossing(forward[i].End)).Select(j => (int?)j).FirstOrDefault();
            while (left.Count > 0)
            {
                var first = left.Order().FirstOrDefault(i => !left.Any(j => j != i && Near(forward[j].End, forward[i].Start) && Crossing(forward[i].Start)), left.Min());
                var chain = new List<int> { first };
                left.Remove(first);
                while (Next(chain[^1]) is { } next && next != first)
                {
                    chain.Add(next);
                    left.Remove(next);
                }

                foreach (var i in chain)
                {
                    used[same[i]] = true;
                }

                if (chain.Count == 1)
                {
                    result.Add(pieces[same[chain[0]]]);
                    continue;
                }

                joined = true;
                result.Add(Joined([.. chain.Select(i => forward[i])]));
            }
        }

        return joined ? result : pieces;
    }

    // Whether one piece lies on another along all its length: a line within a line, an arc within an arc of the same
    // circle or on a whole one.
    private static bool Covers(Segment2D outer, Segment2D inner)
    {
        switch (outer, inner)
        {
            case (Line2D o, Line2D i):
            {
                if (!OnOneLine(o, i))
                {
                    return false;
                }

                // Each end of the inner from the outer's start, as a share of its length: both within it, a hair either side.
                var (dx, dy) = (o.To.X - o.From.X, o.To.Y - o.From.Y);
                var squared = (dx * dx) + (dy * dy);
                var slack = 1e-6 / Math.Sqrt(squared);
                bool Within((double X, double Y) p) => (((p.X - o.From.X) * dx) + ((p.Y - o.From.Y) * dy)) / squared is var t && t > -slack && t < 1 + slack;
                return Within(i.From) && Within(i.To);
            }

            case (Circle2D o, Arc2D i):
                return Near(o.Centre, i.Centre) && Math.Abs(o.Radius - i.Radius) < 1e-6;
            case (Circle2D o, Circle2D i):
                return Near(o.Centre, i.Centre) && Math.Abs(o.Radius - i.Radius) < 1e-6;
            case (Arc2D o, Arc2D i) when Near(o.Centre, i.Centre) && Math.Abs(o.Radius - i.Radius) < 1e-6:
            {
                // Both counter-clockwise: the inner starts within the outer's sweep and ends before the outer does.
                var (a, b) = ((Arc2D)Forward(o, o), (Arc2D)Forward(i, i));
                double Angle((double X, double Y) p) => Math.Atan2(p.Y - a.Centre.Y, p.X - a.Centre.X);
                var gap = 1e-6 / a.Radius;
                var from = (((Angle(b.From) - Angle(a.From)) % (2 * Math.PI)) + (2 * Math.PI)) % (2 * Math.PI);
                from = from > (2 * Math.PI) - gap ? 0 : from;
                return from + b.Sweep <= a.Sweep + gap;
            }

            default:
                return false;
        }
    }

    // Two lines on one straight line.
    private static bool OnOneLine(Line2D a, Line2D b)
    {
        var (dx, dy) = (a.To.X - a.From.X, a.To.Y - a.From.Y);
        var length = Math.Sqrt(dx * dx + dy * dy);
        double Off((double X, double Y) p) => Math.Abs((p.X - a.From.X) * dy - (p.Y - a.From.Y) * dx) / length;
        return length > 0 && Off(b.From) < 1e-6 && Off(b.To) < 1e-6;
    }

    // A piece the same way round as the first of its curve: an arc counter-clockwise, a line along the first's direction.
    private static Segment2D Forward(Segment2D piece, Segment2D first) => piece switch
    {
        Arc2D a when a.Sweep < 0 => Reversed(a),
        Line2D l when first is Line2D f && (l.To.X - l.From.X) * (f.To.X - f.From.X) + (l.To.Y - l.From.Y) * (f.To.Y - f.From.Y) < 0 => Reversed(l),
        _ => piece,
    };

    // Pieces of one curve, end to end, as the one curve: a whole circle where the arcs come all the way round.
    private static (Segment2D Segment, Edge? Edge, string Kind, bool DxfExact) Joined(IReadOnlyList<Segment2D> chain)
    {
        if (chain[0] is Line2D first)
        {
            var line = new Line2D(first.From, ((Line2D)chain[^1]).To);
            return (line, global::Kerf.Construction.ShapeFactory.Line(new Point3D(line.From.X, line.From.Y, 0), new Point3D(line.To.X, line.To.Y, 0)).Value, "line", true);
        }

        var arcs = chain.Cast<Arc2D>().ToList();
        var (centre, radius) = (arcs[0].Centre, arcs[0].Radius);
        var sweep = arcs.Sum(a => a.Sweep);
        var plane = Frame3D.At(new Point3D(centre.X, centre.Y, 0), new Vector3D(1, 0, 0), new Vector3D(0, 0, 1));
        if (sweep > 2 * Math.PI - 1e-9 && Near(arcs[0].From, arcs[^1].To))
        {
            return (new Circle2D(centre, radius), global::Kerf.Construction.ShapeFactory.FromCurve(TrimmedCurve3D.Arc(new Circle3D(plane, radius), Angle.FromDegrees(360.0), Angle.FromDegrees(360.0)).Value).Value, "circle", true);
        }

        var from = Math.Atan2(arcs[0].From.Y - centre.Y, arcs[0].From.X - centre.X) * 180 / Math.PI;
        return (new Arc2D(centre, radius, arcs[0].From, arcs[^1].To, sweep), global::Kerf.Construction.ShapeFactory.FromCurve(TrimmedCurve3D.Arc(new Circle3D(plane, radius), Angle.FromDegrees(from), Angle.FromDegrees(from + sweep * 180 / Math.PI)).Value).Value, "arc", true);
    }

    /// <summary>
    /// The segments end to end, each loop in turn, a segment turned round where it meets the last at its end: Kerf gives
    /// a shape's edges in its own order, each its own way round, and a cutter follows a joined path best. Nothing is
    /// added or taken away; a segment that meets nothing starts a path of its own.
    /// </summary>
    internal static IReadOnlyList<Segment2D> Chained(IReadOnlyList<Segment2D> segments)
    {
        var left = new List<Segment2D>(segments);
        var chained = new List<Segment2D>(segments.Count);
        while (left.Count > 0)
        {
            var at = left[0];
            left.RemoveAt(0);
            chained.Add(at);
            while (at is not Circle2D)
            {
                var end = at.End;
                var next = left.FindIndex(x => x is not Circle2D && (Near(x.Start, end) || Near(x.End, end)));
                if (next < 0)
                {
                    break;
                }

                var found = left[next];
                left.RemoveAt(next);
                at = Near(found.Start, end) ? found : Reversed(found);
                chained.Add(at);
            }
        }

        return chained;
    }

    private static Segment2D Reversed(Segment2D segment) => segment switch
    {
        Line2D l => new Line2D(l.To, l.From),
        Arc2D a => new Arc2D(a.Centre, a.Radius, a.To, a.From, -a.Sweep),
        Points2D p => new Points2D([.. p.Points.Reverse()], p.Kind),
        _ => segment,
    };

    /// <summary>
    /// One edge as a segment to write, by the kind of its curve: the one place where each kind is known. Gives the kind's
    /// name (for what is said of it) and whether Kerf's DXF writer holds it exactly. A kind not listed here is refused.
    /// </summary>
    internal static (Segment2D Segment, string Kind, bool DxfExact) Segment(Edge edge, double tolerance)
    {
        var start = Xy(edge.StartPoint());
        var end = Xy(edge.EndPoint());
        switch (edge.GeomType)
        {
            case GeometryKind.Line:
                return (new Line2D(start, end), "line", true);

            // A circle's edge has a centre and a radius (Kerf gives them as nullable, for edges of other kinds); one
            // without falls to the default's loud refusal.
            case GeometryKind.Circle when edge.ArcCenter is { } at && edge.Radius is { } radius:
            {
                var centre = Xy(at);
                if (Near(start, end) && edge.Length > Math.PI * radius)
                {
                    return (new Circle2D(centre, radius), "circle", true);
                }

                // Which way it turns, from its middle: a counter-clockwise run from its start reaches the middle before
                // the end where it turns that way.
                var mid = Xy(edge.PositionAt(0.5));
                double Angle((double X, double Y) p) => Math.Atan2(p.Y - centre.Y, p.X - centre.X);
                double Ccw(double from, double to) => ((to - from) % (2 * Math.PI) + 2 * Math.PI) % (2 * Math.PI);
                var (a0, am, a1) = (Angle(start), Angle(mid), Angle(end));
                var span = Ccw(a0, a1);
                var sweep = Ccw(a0, am) < span ? span : -(2 * Math.PI - span);
                return (new Arc2D(centre, radius, start, end, sweep), "arc", true);
            }

            // Kerf's DXF writer holds these exactly; SVG doesn't, so they are points there.
            case GeometryKind.Ellipse:
                return (Flattened(edge, tolerance, "ellipse"), "ellipse", true);
            case GeometryKind.BSpline:
            case GeometryKind.Bezier:
                return (Flattened(edge, tolerance, "spline"), "spline", true);

            // Neither file holds these: points in both, Kerf's within the same tolerance.
            case GeometryKind.Offset:
            case GeometryKind.Parabola:
            case GeometryKind.Hyperbola:
            case GeometryKind.Other:
            {
                var kind = edge.GeomType == GeometryKind.Offset ? "offset curve" : edge.GeomType.ToString().ToLowerInvariant();
                return (Flattened(edge, tolerance, kind), kind, false);
            }

            default:
                throw new ShapeExportException($"An edge is a kind of curve Swarf doesn't know how to write ({edge.GeomType}), so nothing was written.",
                                               Values.FaultCodes.CurveUnknown)
                {
                    Try = "This is a gap in Swarf: please report it with the file.",
                };
        }
    }

    private static Points2D Flattened(Edge edge, double tolerance, string kind) => new([.. edge.Positions(tolerance).Select(Xy)], kind);

    private static (double X, double Y) Xy(Point3D p) => (p.X, p.Y);

    // Two ends one point: within Kerf's own tolerance of a vertex.
    private static bool Near((double X, double Y) a, (double X, double Y) b) => Math.Abs(a.X - b.X) < 1e-6 && Math.Abs(a.Y - b.Y) < 1e-6;

    /// <summary>
    /// An outline as SVG at true size: millimetres, a view box that fits it, Y up as in the model (SVG's runs down, so each
    /// Y is written negated), hairline strokes and no fill. Joined edges are one path.
    /// </summary>
    public static byte[] Svg(Outline outline)
    {
        var (minX, minY) = outline.Min;
        var (maxX, maxY) = outline.Max;
        // Half a stroke round it, so the outline's own lines aren't cut off at the edges of the picture.
        var pad = Hairline / 2;
        var width = maxX - minX + 2 * pad;
        var height = maxY - minY + 2 * pad;
        var s = new StringBuilder();
        s.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
        s.Append(ShapeExport.SvgMark).Append('\n');
        s.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" version=\"1.1\" ")
         .Append($"width=\"{N(width)}mm\" height=\"{N(height)}mm\" viewBox=\"{N(minX - pad)} {N(-maxY - pad)} {N(width)} {N(height)}\">\n");
        s.Append($"<g fill=\"none\" stroke=\"#000000\" stroke-width=\"{N(Hairline)}\" stroke-linecap=\"round\" stroke-linejoin=\"round\">\n");
        var path = new StringBuilder();
        (double X, double Y)? at = null;
        void Flush()
        {
            if (path.Length > 0)
            {
                s.Append("<path d=\"").Append(path.ToString().TrimEnd()).Append("\"/>\n");
                path.Clear();
            }
        }

        foreach (var segment in outline.Segments)
        {
            if (at is not { } p || !Near(p, segment.Start))
            {
                Flush();
                path.Append($"M {P(segment.Start)} ");
            }

            switch (segment)
            {
                case Line2D line:
                    path.Append($"L {P(line.To)} ");
                    break;
                case Arc2D arc:
                    // SVG's sweep flag is 1 for a turn that runs clockwise as seen, which a counter-clockwise turn in the
                    // model is not once Y is turned to run down.
                    path.Append($"A {N(arc.Radius)} {N(arc.Radius)} 0 {(Math.Abs(arc.Sweep) > Math.PI ? 1 : 0)} {(arc.Sweep > 0 ? 0 : 1)} {P(arc.To)} ");
                    break;
                case Circle2D circle:
                {
                    var opposite = (circle.Centre.X - circle.Radius, circle.Centre.Y);
                    path.Append($"A {N(circle.Radius)} {N(circle.Radius)} 0 1 0 {P(opposite)} A {N(circle.Radius)} {N(circle.Radius)} 0 1 0 {P(circle.Start)} ");
                    break;
                }

                case Points2D points:
                    foreach (var q in points.Points.Skip(1))
                    {
                        path.Append($"L {P(q)} ");
                    }

                    break;
                default:
                    throw new ShapeExportException($"Swarf can't write a {segment.GetType().Name} as SVG.", Values.FaultCodes.CurveUnknown);
            }

            at = segment.End;
        }

        Flush();
        s.Append("</g>\n</svg>\n");
        return new UTF8Encoding(false).GetBytes(s.ToString());
    }

    /// <summary>
    /// An outline as DXF 2013, by Kerf's writer, in millimetres (<c>$INSUNITS</c> 4): a line as a LINE, a circle as a
    /// CIRCLE, an arc as an ARC, an ellipse as an ELLIPSE and a spline as a SPLINE, on the layer <see cref="Layer"/>.
    /// A curve DXF can't hold is written as points within the tolerance, said.
    /// </summary>
    public static (byte[] Data, IReadOnlyList<Notice> Notes) Dxf(Outline outline, ExportSettings settings, CancellationToken cancellationToken = default)
    {
        var dxf = new ExportDxf(DxfVersion.R2013, LengthUnit.Millimeter, tolerance: settings.Millimetres).WithLayer(Layer).WithShape(outline.Local, Layer);
        using var stream = new MemoryStream();
        var result = dxf.Write(stream, cancellationToken);
        if (result.IsFailure)
        {
            throw new ShapeExportException("Kerf couldn't write the DXF.", "swarf.export-kerf-refused")
            {
                Detail = string.Join(" ", result.Diagnostics.Select(d => d.Message)),
            };
        }

        // Swarf's mark first, a DXF comment (group 999), with Kerf's own line ends.
        var written = stream.ToArray();
        var newline = written.AsSpan().IndexOf((byte)'\r') >= 0 ? "\r\n" : "\n";
        written = [.. System.Text.Encoding.ASCII.GetBytes($"999{newline}{ShapeExport.Mark}{newline}"), .. written];
        var notes = new List<Notice>();
        if (outline.NotExactInDxf.Count > 0)
        {
            var kinds = string.Join(", ", outline.NotExactInDxf.GroupBy(k => k, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal)
                                                     .Select(g => $"{g.Count()} {g.Key}{(g.Count() == 1 ? "" : "s")}"));
            notes.Add(new Notice("swarf.curve-approximated",
                                 $"DXF has no exact form for {kinds}, so {(outline.NotExactInDxf.Count == 1 ? "it is" : "they are")} written as points along the curve, none more than the tolerance of {BodyMeshes.Tolerance(settings)} off it."));
        }

        notes.AddRange(Explain.Notices("export", null, null, Notice.Of(result.Diagnostics)));
        return (written, notes);
    }

    /// <summary>
    /// Writes an outline as SVG or DXF, with every note: the outline's maker's, then the format's own.
    /// </summary>
    public static ShapeFile Write(Outline outline, NodeId node, ShapeFormat format, ExportSettings settings, CancellationToken cancellationToken = default)
    {
        if (format == ShapeFormat.Svg)
        {
            return new ShapeFile(Svg(outline), node, [.. outline.Notes]);
        }

        if (format != ShapeFormat.Dxf)
        {
            throw new ShapeExportException($"An outline is written as SVG or DXF, not as {ShapeExport.TypeName(format)}.", "swarf.export-not-a-solid");
        }

        // SVG's own approximations aren't DXF's: only the notes the outline's maker added are carried over.
        var (data, notes) = Dxf(outline, settings, cancellationToken);
        return new ShapeFile(data, node, [.. outline.Notes.Where(n => n.Code != "swarf.curve-approximated"), .. notes]);
    }

    // A point as SVG holds it: Y negated, as SVG's Y runs down.
    private static string P((double X, double Y) p) => $"{N(p.X)} {N(-p.Y)}";

    /// <summary>A number as the file holds it: to a millionth of a millimetre, with a point, in any culture, and never
    /// "-0".</summary>
    public static string N(double value)
    {
        var rounded = Math.Round(value, 6);
        return (rounded == 0 ? 0 : rounded).ToString("0.######", CultureInfo.InvariantCulture);
    }
}
