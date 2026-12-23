using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>One line a loft's sides meet along, or a surface's open side: from a point of one section to the point of the next
/// it runs to, and on.</summary>
/// <param name="Line">The line, as places along the solid's own edge.</param>
/// <param name="At">Where it passes a section.</param>
public sealed record LoftJoin(IReadOnlyList<Point3D> Line, IReadOnlyList<Point3D> At);

/// <summary>
/// What a loft did (step 12d of docs/kerf-features.md): a few figures in a maker's words, and the lines that join its sections,
/// for the view to draw. All of it is read from the loft as it was made, before it was joined to or cut from anything, and
/// worked out only when somebody asks, as a loft of many corners has many edges to look along.
/// <para>
/// Kerf's report gives the angles at the ends, the twist of the outline, the rails and the bends, each checked against the solid
/// (docs/conventions.md). Two things it doesn't give as a maker would read them, so they are measured here: how far the loft
/// goes past its sections, which Kerf gives as a share of a size it doesn't state and by an axis that depends on where the loft
/// starts; and which points are joined, as Kerf lists only those with a corner on both sections, and none at a point.
/// </para>
/// </summary>
public sealed class LoftFound
{
    // How near a section a place must be to be on it: Kerf makes a loft's edges to a ten-millionth of a millimetre, and fits a
    // section it brings on to a face to a millionth of its size.
    private const double On = 1e-4;

    // How many places are looked at between two sections. A smooth loft's side is one bow there, whose top is missed by less than
    // a thousandth of its height.
    private const int Between = 48;

    private readonly Lazy<IReadOnlyList<LoftJoin>> _joins;
    private readonly Lazy<IReadOnlyList<Figure>> _figures;
    private readonly Lazy<int> _count;
    private readonly IReadOnlyList<Edge> _edges;
    private readonly IReadOnlyList<Face> _faces;
    private readonly LoftReport _report;
    private readonly ModelLoftOptions _options;
    private readonly IReadOnlyList<Section> _sections;

    /// <param name="made">The loft's own solid or surface.</param>
    /// <param name="report">Kerf's report of it.</param>
    /// <param name="sections">What Kerf was given to loft through, in order.</param>
    /// <param name="options">How.</param>
    public LoftFound(ModelShape made, LoftReport report, IReadOnlyList<Shape> sections, ModelLoftOptions options)
    {
        (_edges, _faces, _report, _options) = ([.. made.Edges()], [.. made.Faces()], report, options);
        _sections = [.. sections.Select(s => new Section(s))];
        // Asked for as the inspector and the view are drawn, where a fault of Kerf's in measuring a good loft mustn't take the model away.
        _joins = new(() => Kept(FindJoins) ?? []);
        _count = new(() => Kept(() => Sides().ToList())?.Count ?? 0);
        _figures = new(() => Kept(FindFigures) ?? [new Figure("What it did", "couldn't be measured")]);
    }

    /// <summary>The lines its sections are joined along: every edge of it that isn't a section's own. A loft always has some, so none
    /// means they couldn't be found.</summary>
    public IReadOnlyList<LoftJoin> Joins => _joins.Value;

    /// <summary>How many lines <see cref="Joins"/> has, told sooner than they are followed.</summary>
    public int JoinCount => _count.Value;

    /// <summary>What it did, a line each.</summary>
    public IReadOnlyList<Figure> Figures => _figures.Value;

    private static List<T>? Kept<T>(Func<List<T>> find)
    {
        try
        {
            return find();
        }
        catch (Exception e) when (KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException))
        {
            return null;
        }
    }

    // ----- The joins

    private List<LoftJoin> FindJoins()
    {
        var joins = new List<LoftJoin>();
        foreach (var edge in Sides())
        {
            var count = edge.GeometryKind == GeometryKind.Line ? 1 : Math.Max(24, 8 * _sections.Count);
            var line = Enumerable.Range(0, count + 1).Select(k => edge.PositionAt((double)k / count)).ToList();
            var at = new List<Point3D>();
            foreach (var section in _sections)
            {
                at.AddRange(section.Crossed(line, t => edge.PositionAt(t)).Select(t => edge.PositionAt(t)));
            }

            joins.Add(new LoftJoin(line, at));
        }

        return joins;
    }

    private IEnumerable<Edge> Sides() => _edges.Where(e => e.Length > On && !_sections.Any(s => s.Has(e)));

    // ----- The figures

    private List<Figure> FindFigures()
    {
        var figures = new List<Figure>();
        if (_options.Interpolation != LoftInterpolation.Straight && Past() is { } past)
        {
            figures.Add(past.Far < 5e-4
                ? new Figure("Bulge", "none past its sections")
                : new Figure("Bulge", $"about {{0}} past its sections, seen along the loft, between {Pair(past.Section)}", Length(past.Far)));
        }

        // The outline's first, and a hole's only where it turns further: one that turns with its outline is no news of the hole.
        var twist = Twists().Aggregate((most, next) => Math.Abs(next.Degrees) > Math.Abs(most.Degrees) + 0.05 ? next : most);
        figures.Add(Math.Abs(twist.Degrees) < 0.05
            ? new Figure("Twist", "none")
            : new Figure("Twist", $"about {{0}} between {Pair(twist.Section)}{(twist.Hole ? ", round a hole" : "")}", Degrees(Math.Abs(twist.Degrees))));

        // How far its sides lean where it leaves and arrives; at a point it has no sides to lean.
        foreach (var (name, end, section, which) in new[] { ("At the start", _report.Start, _sections[0], "leaves the first section"), ("At the end", _report.End, _sections[^1], "arrives at the last section") })
        {
            if (section.Point is null && end?.AngleFromNormal is { Degrees: var lean } && double.IsFinite(lean))
            {
                figures.Add(lean < 0.05
                    ? new Figure(name, $"{which} square to it")
                    : new Figure(name, $"{which} at up to about {{0}} from square", Degrees(lean)));
            }
        }

        if (_options.Rails.Length > 0)
        {
            // What was proved of the solid all the way along each (Lofts), not Kerf's own figure, which is taken at a few places.
            var within = Lofts.RailWithin(_options.Rails.Max(r => r.Path.Length));
            figures.Add(new Figure("Rails", $"its sides run along {(_options.Rails.Length == 1 ? "the rail" : $"all {_options.Rails.Length}")}, within {{0}}", Length(within)));
        }

        if (_report.Centerline is { TightestRatio: > 0 } centre && double.IsFinite(centre.TightestRadius))
        {
            figures.Add(new Figure("Tightest bend", "radius {0} along the centreline, and the loft reaches {1} towards its inside",
                Length(centre.TightestRadius), Length(centre.TightestRadius * centre.TightestRatio)));
        }

        return figures;
    }

    private string Pair(int section) => $"sections {section + 1} and {(section + 1) % _sections.Count + 1}";

    // To a hundredth, or two figures where it is smaller than that.
    private static NumberValue Length(double mm) => new(Math.Round(mm, Math.Clamp(1 - (int)Math.Floor(Math.Log10(Math.Max(mm, 1e-6))), 2, 7)), Dimension.Length);

    // As near as Kerf's angles are to be trusted: a free end is looked at in nine places across each face, which on a turned ellipse
    // read 16.3° where the solid leans 16.6°.
    private static NumberValue Degrees(double degrees) => new(Math.Round(degrees, degrees < 9.95 ? 1 : 0), Dimension.Angle);

    // How far each pair of sections turns: the outline by Kerf's report, which says nothing of a hole that turns inside an outline that
    // doesn't, so each hole by the corners it is joined at.
    private IEnumerable<(int Section, double Degrees, bool Hole)> Twists()
    {
        foreach (var (section, twist) in _report.Twists.Index())
        {
            yield return (section, twist.Degrees, false);
        }

        foreach (var hole in _report.Holes)
        {
            foreach (var pair in hole.Connectors.GroupBy(c => c.Section).Where(g => g.Count() > 1))
            {
                var next = (pair.Key + 1) % _sections.Count;
                if (_sections[pair.Key].Facing is { } facing && _sections[next].Facing is { } onwards)
                {
                    List<(Point3D From, Point3D To)> joins = [.. pair.Select(c => (c.From, c.To))];
                    var (from, to) = (Middle(joins.Select(j => j.From)), Middle(joins.Select(j => j.To)));
                    yield return (pair.Key, Lofts.TurnOf(joins, from, to, facing, onwards, to - from), true);
                }
            }
        }
    }

    private static Point3D Middle(IEnumerable<Point3D> places)
    {
        List<Point3D> all = [.. places];
        return new Point3D(all.Average(p => p.X), all.Average(p => p.Y), all.Average(p => p.Z));
    }

    /// <summary>
    /// The furthest the loft goes past the two sections it is between, seen along the line from the middle of one to the middle of
    /// the other: how far each place is from the straight way between the two places it runs between. Null where that has no one
    /// meaning, as round a bend, where the way between two sections isn't straight, or where a stretch couldn't be measured: a figure
    /// for the rest alone would read as the whole loft's.
    /// </summary>
    private (int Section, double Far)? Past()
    {
        if (_options.Closed || Enumerable.Range(0, _sections.Count - 1).Any(n => _sections[n].Facing is { } a && _sections[n + 1].Facing is { } b && a.Cross(b).Magnitude > 0.0175))
        {
            return null;
        }

        // Flat sides all round have straight edges, and nowhere to go.
        if (_faces.All(f => f.GeometryKind == GeometryKind.Plane))
        {
            return (0, 0);
        }

        var most = new double?[_sections.Count - 1];
        var before = new double?[_sections.Count];
        foreach (var column in Columns())
        {
            // Kerf's sides pass a section all at one share of their way, so where the last one did is looked at first.
            List<Point3D>? line = null;
            var count = Between * most.Length;
            List<Point3D> Line() => line ??= [.. Enumerable.Range(0, count + 1).Select(k => column((double)k / count))];
            var crossed = _sections.Select((s, n) => before[n] is { } same && s.Through(column(same)) ? same
                : s.Crossed(Line(), column) is [var only] ? only : (double?)null).ToList();
            before = [.. crossed.Select((c, n) => c ?? before[n])];
            for (var n = 0; n < most.Length; n++)
            {
                if (crossed[n] is not { } a || crossed[n + 1] is not { } b)
                {
                    continue;
                }

                var way = _sections[n + 1].Centre - _sections[n].Centre;
                Vector3D Seen(Vector3D v) => way.Magnitude < 1e-9 ? v : v - way * (v.Dot(way) / way.Dot(way));
                var (from, to) = (column(a), column(b));
                var across = Seen(to - from);
                var far = most[n] ?? 0;
                for (var k = 1; k < Between; k++)
                {
                    var p = Seen(column(a + (b - a) * k / Between) - from);
                    var along = across.Dot(across) < 1e-18 ? 0 : Math.Clamp(p.Dot(across) / across.Dot(across), 0, 1);
                    far = Math.Max(far, (p - across * along).Magnitude);
                }

                most[n] = far;
            }
        }

        return most.Any(m => m is null) ? null : most.Index().Select(m => (m.Index, m.Item!.Value)).MaxBy(m => m.Value);
    }

    // Lines along the loft to measure by, each a place by its share of the way: up each curved side, whose surface runs along the loft
    // one way, its two edges among them. A flat side goes no further than its edges, which are its neighbours' too. Kerf
    // makes no other kind but a cone or a cylinder, straight along; were one curved, its edges would show it.
    private IEnumerable<Func<double, Point3D>> Columns()
    {
        if (_faces.Any(f => f.GeometryKind is not (GeometryKind.Plane or GeometryKind.BSpline or GeometryKind.Bezier)))
        {
            foreach (var edge in Sides())
            {
                yield return t => edge.PositionAt(t);
            }
        }

        // Fewer lines up each of many sides, which are the nearer to flat for it.
        var across = _faces.Count > 60 ? 3 : 8;
        foreach (var face in _faces.Where(f => f.GeometryKind is GeometryKind.BSpline or GeometryKind.Bezier))
        {
            var surface = face.AsSurface();
            var (wide, tall) = Warned.Trying(() => Warned.Value(face.UVBounds()));
            for (var k = 0; k <= across; k++)
            {
                var u = wide.Minimum + wide.Length * k / across;
                yield return t => surface.Evaluate(u, tall.Minimum + tall.Length * t);
            }
        }
    }

    // One section: its outline and holes' edges, and its plane where it has one.
    private sealed class Section
    {
        private readonly List<(Edge Edge, Point3D Middle, double Half)> _edges = [];

        public Section(Shape shape)
        {
            if (shape.Type == ShapeKind.Vertex)
            {
                Centre = shape.Center();
                Point = Centre;
                return;
            }

            _edges = [.. shape.Edges().Select(e => (e, e.PositionAt(0.5), e.Length / 2))];
            if (shape.Faces() is [var face, ..])
            {
                Centre = face.Center();
                var normal = face.NormalAt(Centre);
                Facing = new Vector3D(normal.X, normal.Y, normal.Z);
                return;
            }

            // A surface's section is a run of curves: flat where every place on it is in one plane, and a straight line is in many.
            var places = _edges.SelectMany(e => Enumerable.Range(0, 9).Select(k => e.Edge.PositionAt(k / 8.0))).ToList();
            Centre = Middle(places);
            var reach = places.Select(p => p - Centre).MaxBy(v => v.Magnitude);
            var across = places.Select(p => reach.Cross(p - Centre)).MaxBy(v => v.Magnitude);
            if (across.Magnitude > 1e-9 * reach.Magnitude * reach.Magnitude)
            {
                var up = across * (1 / across.Magnitude);
                Facing = places.All(p => Math.Abs((p - Centre).Dot(up)) <= On) ? up : null;
            }
        }

        public Point3D Centre { get; }

        /// <summary>Its place, where it is a point.</summary>
        public Point3D? Point { get; }

        /// <summary>Square to its plane, one way or the other; null for a point, a straight line, or a run that isn't flat.</summary>
        public Vector3D? Facing { get; }

        /// <summary>Whether an edge of the loft is this section's own, or a part of it.</summary>
        public bool Has(Edge edge) => Point is null && new[] { 0.5, 0.21, 0.83 }.All(t => Near(edge.PositionAt(t)));

        /// <summary>Whether a place is on its outline or a hole's.</summary>
        public bool Near(Point3D p)
        {
            if (Point is { } point)
            {
                return p.DistanceTo(point) <= On;
            }

            // The plane first, and each edge by how far off it can be at the least: an outline may have hundreds.
            return !(Facing is { } facing && Math.Abs((p - Centre).Dot(facing)) > On) &&
                _edges.Any(e => p.DistanceTo(e.Middle) <= e.Half + On && ((Shape)e.Edge).DistanceTo(p) <= On);
        }

        /// <summary>Whether a place on the loft's side, where the side beside it was found to pass this section, is in it too.</summary>
        public bool Through(Point3D p) => Facing is { } facing ? Math.Abs((p - Centre).Dot(facing)) <= On / 100 : Near(p);

        /// <summary>Where a line passes through it, by the line's own share of its way, from places evenly along it.</summary>
        public List<double> Crossed(IReadOnlyList<Point3D> line, Func<double, Point3D> at)
        {
            if (Facing is null && Point is null)
            {
                return Passed(line, at);
            }

            var found = new List<double>();
            double Off(Point3D p) => (p - Centre).Dot(Facing!.Value);
            for (var k = 0; k < line.Count; k++)
            {
                double share = (double)k / (line.Count - 1);
                if ((k == 0 || k == line.Count - 1 || Facing is { } && Math.Abs(Off(line[k])) <= On / 100) && Near(line[k]))
                {
                    found.Add(share);
                }
                else if (Facing is { } && k > 0 && Off(line[k - 1]) * Off(line[k]) < 0)
                {
                    var (low, high) = ((double)(k - 1) / (line.Count - 1), share);
                    var below = Off(line[k - 1]) < 0;
                    for (var n = 0; n < 40; n++)
                    {
                        var middle = (low + high) / 2;
                        (low, high) = Off(at(middle)) < 0 == below ? (middle, high) : (low, middle);
                    }

                    if (Near(at(low)))
                    {
                        found.Add(low);
                    }
                }
            }

            // One place found from both sides of it is one.
            return [.. found.Where((t, n) => n == 0 || t - found[n - 1] > 1e-6)];
        }

        // The same for a section in no one plane, a surface's straight line or a curve in space: where the line comes nearest it, if that
        // is on it.
        private List<double> Passed(IReadOnlyList<Point3D> line, Func<double, Point3D> at)
        {
            double Off(Point3D p) => _edges.Min(e => ((Shape)e.Edge).DistanceTo(p));
            var off = line.Select(Off).ToList();
            var found = new List<double>();
            for (var k = 0; k < line.Count; k++)
            {
                if (k > 0 && off[k - 1] <= off[k] || k < line.Count - 1 && off[k + 1] < off[k])
                {
                    continue;
                }

                var (low, high) = (Math.Max(k - 1.0, 0) / (line.Count - 1), Math.Min(k + 1.0, line.Count - 1) / (line.Count - 1));
                for (var n = 0; n < 60 && off[k] > 0; n++)
                {
                    var (a, b) = (low + (high - low) / 3, high - (high - low) / 3);
                    (low, high) = Off(at(a)) < Off(at(b)) ? (low, b) : (a, high);
                }

                var nearest = off[k] > 0 ? (low + high) / 2 : (double)k / (line.Count - 1);
                if (Near(at(nearest)))
                {
                    found.Add(nearest);
                }
            }

            return found;
        }
    }
}
