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
    public static Outline Of(IShape shape, Plane plane, string what, ExportSettings settings)
    {
        var local = plane.ToLocalCoords(shape);
        var edges = local.Edges();
        if (edges.Count == 0)
        {
            throw new ShapeExportException($"{what} has no lines or curves to write.", "swarf.export-nothing")
            {
                Try = "Draw something in the sketch first, or pick a face of the model.",
            };
        }

        var box = local.Bounds();
        if (box.Max.Z - box.Min.Z > 1e-6 || box.Min.Z < -1e-6 || box.Max.Z > 1e-6)
        {
            throw new ShapeExportException($"{what} isn't flat: it doesn't all lie in one plane, so it can't be written at true size.", "swarf.export-not-flat");
        }

        var segments = new List<Segment2D>();
        var approximated = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var notExact = new List<string>();
        foreach (var edge in edges)
        {
            var (segment, kind, dxfExact) = Segment(edge, settings.Millimetres);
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

        return new Outline(Chained(segments), local, (box.Min.X, box.Min.Y), (box.Max.X, box.Max.Y)) { Notes = notes, NotExactInDxf = notExact };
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
            case GeomType.Line:
                return (new Line2D(start, end), "line", true);

            case GeomType.Circle:
            {
                var centre = Xy(edge.ArcCenter);
                var radius = edge.Radius;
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
            case GeomType.Ellipse:
                return (Flattened(edge, tolerance, "ellipse"), "ellipse", true);
            case GeomType.BSpline:
            case GeomType.Bezier:
                return (Flattened(edge, tolerance, "spline"), "spline", true);

            // Neither file holds these: points in both, Kerf's within the same tolerance.
            case GeomType.Offset:
            case GeomType.Parabola:
            case GeomType.Hyperbola:
            case GeomType.Other:
            {
                var kind = edge.GeomType == GeomType.Offset ? "offset curve" : edge.GeomType.ToString().ToLowerInvariant();
                return (Flattened(edge, tolerance, kind), kind, false);
            }

            default:
                throw new ShapeExportException($"An edge is a kind of curve Swarf doesn't know how to write ({edge.GeomType}), so nothing was written.",
                                               "swarf.export-curve-unknown")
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
                    throw new ShapeExportException($"Swarf can't write a {segment.GetType().Name} as SVG.", "swarf.export-curve-unknown");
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
        var dxf = new ExportDxf(DxfVersion.R2013, Unit.Millimeter, tolerance: settings.Millimetres).AddLayer(Layer).AddShape(outline.Local, Layer);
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
