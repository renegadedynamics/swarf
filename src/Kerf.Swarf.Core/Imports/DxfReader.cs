using System.Globalization;
using System.Text;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// DXF's curves as a drawing (Kerf 0.9.0 writes DXF but reads none): LINE, ARC, CIRCLE, ELLIPSE, SPLINE, LWPOLYLINE and
/// POLYLINE with their bulges (arcs), each kept as the kind of curve it is, at true size by the header's
/// <c>$INSUNITS</c>, in its plane where its extrusion is +Z or −Z (seen from behind: mirrored). What isn't a curve (text,
/// hatches, dimensions, blocks' inserts, points, solids), what is on a layer switched off or frozen, and a curve not in the
/// drawing's plane, are left out and said by kind and count. Read as text, any line ending, numbers in the invariant
/// culture; every count bounded.
/// </summary>
public static class DxfReader
{
    /// <summary>The most entities read.</summary>
    public const int MaxEntities = 500_000;

    /// <summary>The most points in one polyline or spline.</summary>
    public const int MaxPoints = 100_000;

    /// <summary>A drawing of a DXF file's curves, or why it can't be read (<see cref="ImportException"/>).</summary>
    public static DrawingData Read(ReadOnlyMemory<byte> bytes, string? unitGiven = null, CancellationToken cancellationToken = default)
    {
        var pairs = Pairs(bytes.Span);
        var drawing = new DrawingData();
        var off = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int? insunits = null;
        var section = "";
        var entities = 0;
        for (var i = 0; i < pairs.Count; i++)
        {
            if ((i & 0xFFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var (code, value) = pairs[i];
            if (code == 0 && value == "SECTION" && i + 1 < pairs.Count && pairs[i + 1].Code == 2)
            {
                section = pairs[++i].Value;
                continue;
            }

            if (code == 0 && value == "ENDSEC")
            {
                section = "";
                continue;
            }

            if (section == "HEADER" && code == 9 && value == "$INSUNITS" && i + 1 < pairs.Count && pairs[i + 1].Code == 70)
            {
                insunits = int.TryParse(pairs[++i].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var u) ? u : null;
                continue;
            }

            if (section == "TABLES" && code == 0 && value == "LAYER")
            {
                var layer = Entity(pairs, ref i);
                // A negative colour is a layer switched off; flag 1 is frozen.
                if (layer.Text(2) is { } layerName && (layer.Int(62) < 0 || (layer.Int(70) & 1) != 0))
                {
                    off.Add(layerName);
                }

                continue;
            }

            if (section == "ENTITIES" && code == 0)
            {
                if (++entities > MaxEntities)
                {
                    throw new ImportException("swarf.import-too-large", $"The DXF has more than {MaxEntities.ToString("N0", CultureInfo.InvariantCulture)} entities, more than Swarf imports.", null);
                }

                var kind = value;
                if (kind == "POLYLINE")
                {
                    Polyline(pairs, ref i, drawing, off);
                    continue;
                }

                var entity = Entity(pairs, ref i);
                Add(kind, entity, drawing, off);
            }
        }

        var (scale, said) = Units(insunits, unitGiven);
        drawing.Unit = said;
        if (scale != 1)
        {
            Scale(drawing, scale);
        }

        if (insunits is null or 0 && unitGiven is null or "file")
        {
            drawing.Notes.Add(new Values.Notice("swarf.import-dxf-no-unit", "The DXF doesn't say what unit it is in, so it is read as millimetres.")
            {
                Try = "If its size is wrong, choose its Unit in the inspector (inches, centimetres…).",
            });
        }

        return drawing;
    }

    /// <summary>The units a drawing may be read in where its file doesn't say, by key, with their size in millimetres.</summary>
    public static IReadOnlyList<(string Key, string Name, double Millimetres)> UnitChoices { get; } =
    [
        ("file", "As the file says", 1),
        ("mm", "Millimetres", 1),
        ("cm", "Centimetres", 10),
        ("m", "Metres", 1000),
        ("in", "Inches", 25.4),
        ("ft", "Feet", 304.8),
    ];

    // $INSUNITS's codes: 1 inches, 2 feet, 4 mm, 5 cm, 6 m, 8 microinches, 9 mils, 10 yards, 13 microns, 14 decimetres.
    private static (double Scale, string Said) Units(int? insunits, string? given)
    {
        if (given is not null && given != "file" && UnitChoices.FirstOrDefault(u => u.Key == given) is { Key: not null } chosen)
        {
            return (chosen.Millimetres, $"{chosen.Name.ToLowerInvariant()}, as chosen");
        }

        return insunits switch
        {
            1 => (25.4, "inches ($INSUNITS 1)"),
            2 => (304.8, "feet ($INSUNITS 2)"),
            4 => (1, "millimetres ($INSUNITS 4)"),
            5 => (10, "centimetres ($INSUNITS 5)"),
            6 => (1000, "metres ($INSUNITS 6)"),
            8 => (25.4e-6, "microinches ($INSUNITS 8)"),
            9 => (0.0254, "thousandths of an inch ($INSUNITS 9)"),
            10 => (914.4, "yards ($INSUNITS 10)"),
            13 => (0.001, "micrometres ($INSUNITS 13)"),
            14 => (100, "decimetres ($INSUNITS 14)"),
            null or 0 => (1, "millimetres (assumed: the file says no unit)"),
            var other => (1, $"millimetres (assumed: $INSUNITS {other} isn't a length Swarf knows)"),
        };
    }

    private static void Scale(DrawingData drawing, double k)
    {
        P2 S(P2 p) => k * p;
        for (var i = 0; i < drawing.Paths.Count; i++)
        {
            var path = drawing.Paths[i];
            drawing.Paths[i] = path with
            {
                Pieces = [.. path.Pieces.Select(piece => piece switch
                {
                    LinePiece l => new LinePiece(S(l.From), S(l.To)),
                    BezierPiece b => new BezierPiece([.. b.Points.Select(S)]),
                    ConicPiece c => c with { Centre = S(c.Centre), Major = c.Major * k, Minor = c.Minor * k },
                    SplinePiece s => s with { Control = [.. s.Control.Select(S)] },
                    _ => piece,
                })],
            };
        }
    }

    // An entity's group codes, up to the next entity.
    private sealed class Group(List<(int Code, string Value)> pairs)
    {
        public List<(int Code, string Value)> Pairs { get; } = pairs;

        public string? Text(int code) => Pairs.FirstOrDefault(p => p.Code == code).Value;

        public double Number(int code, double fallback = 0) =>
            Pairs.FirstOrDefault(p => p.Code == code) is { Value: { } v } && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : fallback;

        public int Int(int code) =>
            Pairs.FirstOrDefault(p => p.Code == code) is { Value: { } v } && int.TryParse(v.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;

        public IEnumerable<double> All(int code) =>
            Pairs.Where(p => p.Code == code).Select(p => double.TryParse(p.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : double.NaN);

        /// <summary>Its extrusion's Z: +1 in the drawing's plane, −1 seen from behind, else neither.</summary>
        public double Extrusion => Number(230, 1);

        public bool Flat => Math.Abs(Number(210)) < 1e-9 && Math.Abs(Number(220)) < 1e-9 && Math.Abs(Math.Abs(Extrusion) - 1) < 1e-9;
    }

    private static Group Entity(List<(int Code, string Value)> pairs, ref int i)
    {
        var start = i + 1;
        var end = start;
        while (end < pairs.Count && pairs[end].Code != 0)
        {
            end++;
        }

        i = end - 1;
        return new Group(pairs.GetRange(start, end - start));
    }

    private static void Add(string kind, Group e, DrawingData drawing, HashSet<string> off)
    {
        if (kind is "LINE" or "ARC" or "CIRCLE" or "ELLIPSE" or "SPLINE" or "LWPOLYLINE")
        {
            if (e.Text(8) is { } layer && off.Contains(layer))
            {
                drawing.Leave("curves on layers switched off or frozen");
                return;
            }

            if (!e.Flat)
            {
                drawing.Leave("curves not in the drawing's plane");
                return;
            }
        }

        // Seen from behind (extrusion −Z), a curve's own X runs the other way: mirrored in X.
        var mirror = e.Extrusion < 0;
        P2 Pt(double x, double y) => new(mirror ? -x : x, y);
        switch (kind)
        {
            case "LINE":
                drawing.Paths.Add(new DrawnPath([new LinePiece(Pt(e.Number(10), e.Number(20)), Pt(e.Number(11), e.Number(21)))], false));
                return;
            case "CIRCLE":
            {
                var r = e.Number(40);
                if (r > 0)
                {
                    drawing.Paths.Add(new DrawnPath([new ConicPiece(Pt(e.Number(10), e.Number(20)), new P2(1, 0), r, r, 0, 2 * Math.PI)], true));
                }

                return;
            }

            case "ARC":
            {
                var r = e.Number(40);
                var (from, to) = (e.Number(50) * Math.PI / 180, e.Number(51) * Math.PI / 180);
                while (to <= from)
                {
                    to += 2 * Math.PI;
                }

                if (r > 0)
                {
                    var arc = new ConicPiece(Pt(e.Number(10), e.Number(20)), new P2(1, 0), r, r, from, to);
                    drawing.Paths.Add(new DrawnPath([mirror ? Mirrored(arc) : arc], false));
                }

                return;
            }

            case "ELLIPSE":
            {
                var centre = Pt(e.Number(10), e.Number(20));
                var major = new P2(e.Number(11), e.Number(21));
                var ratio = e.Number(40, 1);
                var (from, to) = (e.Number(41), e.Number(42, 2 * Math.PI));
                while (to <= from)
                {
                    to += 2 * Math.PI;
                }

                var a = major.Length;
                if (a > 0 && ratio > 0 && ratio <= 1)
                {
                    var ellipse = new ConicPiece(centre, (1 / a) * major, a, a * ratio, from, Math.Min(to, from + (2 * Math.PI)));
                    drawing.Paths.Add(new DrawnPath([mirror ? Mirrored(ellipse) : ellipse], ellipse.Whole));
                }

                return;
            }

            case "LWPOLYLINE":
            {
                var xs = e.All(10).ToList();
                var ys = e.All(20).ToList();
                // A bulge belongs to the vertex it follows: read in order.
                var bulges = new List<double>();
                var seen = -1;
                foreach (var (code, value) in e.Pairs)
                {
                    if (code == 10)
                    {
                        seen++;
                        bulges.Add(0);
                    }
                    else if (code == 42 && seen >= 0)
                    {
                        bulges[seen] = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var b) ? b : double.NaN;
                    }
                }

                Bulged([.. xs.Zip(ys, Pt)], bulges.Select(b => mirror ? -b : b).ToList(), (e.Int(70) & 1) != 0, drawing);
                return;
            }

            case "SPLINE":
                Spline(e, Pt, drawing);
                return;
            case "TEXT" or "MTEXT":
                drawing.Leave("text (explode it to curves to import it)");
                return;
            case "HATCH":
                drawing.Leave("hatches and fills");
                return;
            case "DIMENSION" or "LEADER" or "MLEADER" or "TOLERANCE":
                drawing.Leave("dimensions and leaders");
                return;
            case "INSERT":
                drawing.Leave("inserted blocks (explode them to import them)");
                return;
            case "POINT":
                drawing.Leave("points");
                return;
            case "IMAGE" or "WIPEOUT":
                drawing.Leave("images");
                return;
            default:
                drawing.Leave($"{kind} entities");
                return;
        }
    }

    // An arc seen from behind: its centre's X already mirrored; it runs the other way.
    private static ConicPiece Mirrored(ConicPiece c) => c with { Axis = new P2(-c.Axis.X, c.Axis.Y), From = -c.To, To = -c.From, Backwards = !c.Backwards }
        is var m && m.Axis.X < 0 ? m with { Axis = -1 * m.Axis, From = m.From + Math.PI, To = m.To + Math.PI } : m;

    // Vertices with bulges: a bulge is the tangent of a quarter of the arc's angle to the next vertex, positive
    // counter-clockwise; zero a straight line.
    private static void Bulged(List<P2> points, List<double> bulges, bool closed, DrawingData drawing)
    {
        if (points.Count > MaxPoints)
        {
            throw new ImportException("swarf.import-too-large", $"A polyline of the DXF has more than {MaxPoints.ToString("N0", CultureInfo.InvariantCulture)} points, more than Swarf imports.", null);
        }

        var pieces = new List<Piece>();
        var n = closed ? points.Count : points.Count - 1;
        for (var i = 0; i < n; i++)
        {
            var (a, b) = (points[i], points[(i + 1) % points.Count]);
            var bulge = i < bulges.Count ? bulges[i] : 0;
            if ((b - a).Length == 0)
            {
                continue;
            }

            if (Math.Abs(bulge) < 1e-12 || !double.IsFinite(bulge))
            {
                pieces.Add(new LinePiece(a, b));
                continue;
            }

            var angle = 4 * Math.Atan(bulge);
            var chord = (b - a).Length;
            var radius = chord * (1 + (bulge * bulge)) / (4 * Math.Abs(bulge));
            var mid = 0.5 * (a + b);
            var left = new P2(-(b - a).Y / chord, (b - a).X / chord);
            // The centre lies off the chord's middle: to the left of it for a turn counter-clockwise of less than half,
            // on it for a half, to the right for more (and the other way for a clockwise turn).
            var centre = mid + (chord * (1 - (bulge * bulge)) / (4 * bulge) * left);
            var start = Math.Atan2(a.Y - centre.Y, a.X - centre.X);
            if (angle > 0)
            {
                pieces.Add(new ConicPiece(centre, new P2(1, 0), radius, radius, start, start + angle));
            }
            else
            {
                pieces.Add(new ConicPiece(centre, new P2(1, 0), radius, radius, start + angle, start, Backwards: true));
            }
        }

        if (pieces.Count > 0)
        {
            drawing.Paths.Add(new DrawnPath(pieces, closed));
        }
    }

    // The old POLYLINE: its VERTEX entities, to SEQEND.
    private static void Polyline(List<(int Code, string Value)> pairs, ref int i, DrawingData drawing, HashSet<string> off)
    {
        var head = Entity(pairs, ref i);
        var points = new List<P2>();
        var bulges = new List<double>();
        while (i + 1 < pairs.Count && pairs[i + 1] is { Code: 0, Value: "VERTEX" })
        {
            i++;
            var v = Entity(pairs, ref i);
            points.Add(new P2(v.Number(10), v.Number(20)));
            bulges.Add(v.Number(42));
            if (points.Count > MaxPoints)
            {
                throw new ImportException("swarf.import-too-large", $"A polyline of the DXF has more than {MaxPoints.ToString("N0", CultureInfo.InvariantCulture)} points, more than Swarf imports.", null);
            }
        }

        if (i + 1 < pairs.Count && pairs[i + 1] is { Code: 0, Value: "SEQEND" })
        {
            i++;
            Entity(pairs, ref i);
        }

        // Flags 8 and 16 are a 3D polyline and a polygon mesh: not a curve on the plane.
        var flags = head.Int(70);
        if (head.Text(8) is { } layer && off.Contains(layer))
        {
            drawing.Leave("curves on layers switched off or frozen");
        }
        else if ((flags & (8 | 16 | 64)) != 0 || !head.Flat)
        {
            drawing.Leave("curves not in the drawing's plane");
        }
        else
        {
            var mirror = head.Extrusion < 0;
            Bulged([.. points.Select(p => mirror ? new P2(-p.X, p.Y) : p)], [.. bulges.Select(b => mirror ? -b : b)], (flags & 1) != 0, drawing);
        }
    }

    private static void Spline(Group e, Func<double, double, P2> pt, DrawingData drawing)
    {
        var degree = e.Int(71);
        var knots = e.All(40).ToList();
        var xs = e.All(10).ToList();
        var ys = e.All(20).ToList();
        var weights = e.All(41).ToList();
        var control = xs.Zip(ys, pt).ToList();
        if (control.Count > MaxPoints || knots.Count > MaxPoints + 32)
        {
            throw new ImportException("swarf.import-too-large", $"A spline of the DXF has more than {MaxPoints.ToString("N0", CultureInfo.InvariantCulture)} control points, more than Swarf imports.", null);
        }

        if (control.Count < 2 || degree < 1 || degree > 25 || knots.Count != control.Count + degree + 1)
        {
            // Fit points alone (no control points) would be a spline worked out through them, not the file's own curve.
            drawing.Leave(e.All(11).Any() && control.Count == 0 ? "splines given only by fit points" : "splines Swarf can't read");
            return;
        }

        var closed = (e.Int(70) & 1) != 0;
        drawing.Paths.Add(new DrawnPath([new SplinePiece(control, knots, degree, weights.Count == control.Count && weights.Any(w => w != 1) ? weights : null)], closed && (control[0] - control[^1]).Length < 1e-9));
    }

    // The file's group codes and values: two lines each, any line ending; UTF-8 (DXF 2007 on), with anything else read as
    // Latin-1 (older files' code page), which only text and layer names would show.
    private static List<(int Code, string Value)> Pairs(ReadOnlySpan<byte> bytes)
    {
        string text;
        try
        {
            text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            text = Encoding.Latin1.GetString(bytes);
        }

        if (text.StartsWith("AutoCAD Binary DXF", StringComparison.Ordinal))
        {
            throw new ImportException("swarf.import-dxf-unreadable", "The DXF is binary, which Swarf doesn't read.", "Save it again as an ASCII DXF.");
        }

        var lines = text.Split('\n');
        var pairs = new List<(int Code, string Value)>(lines.Length / 2);
        for (var i = 0; i + 1 < lines.Length; i += 2)
        {
            var code = lines[i].Trim();
            var value = lines[i + 1].TrimEnd('\r');
            if (!int.TryParse(code, NumberStyles.Integer, CultureInfo.InvariantCulture, out var c))
            {
                throw new ImportException("swarf.import-dxf-unreadable", $"The file isn't a DXF Swarf can read: line {i + 1} should be a group code, a number, not \"{(code.Length > 20 ? code[..20] + "…" : code)}\".",
                                          "Save it again as an ASCII DXF from the program that made it.");
            }

            pairs.Add((c, c == 0 || c is >= 1 and <= 9 ? value.Trim() : value.Trim()));
        }

        if (!pairs.Any(p => p is { Code: 0, Value: "SECTION" }))
        {
            throw new ImportException("swarf.import-dxf-unreadable", "The file isn't a DXF: it has no sections.", null);
        }

        return pairs;
    }
}
