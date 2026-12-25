using System.Globalization;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.Viewer;
using Kerf.Topology;
using KAxis = global::Kerf.Geometry.Axis3D;

namespace Kerf.Swarf.App;

/// <summary>One number of a measurement, as shown and as copied: the copy is the number with its unit, ready to type
/// into a field. A prefix says which part it is ("X") and isn't copied.</summary>
public sealed record Figure(string Text, string? Prefix = null);

/// <summary>A line of a measurement: what it is ("Diameter", "Centre to centre") and its figures, with a note after
/// them that says something about them ("the other way") but isn't a number to copy.</summary>
public sealed record Reading(string Label, IReadOnlyList<Figure> Figures, string? Note = null)
{
    /// <summary>Whether a figure wasn't measured for a fault, a bug in Kerf or Swarf's own: Report a problem… is offered
    /// beside it (C23).</summary>
    public bool Fault { get; init; }

    /// <summary>Of a volume or an area measured: whether it is confirmed and warned of nowhere, so that how closely it is added up may be said of it;
    /// null of any other reading.</summary>
    public bool? Plain { get; init; }

    public Reading(string label, string figure, string? note = null) : this(label, [new Figure(figure)], note)
    {
    }
}

/// <summary>
/// What a measurement says: what was measured, on which node's result (<see cref="Title"/>), its readings, a few words
/// for the status line, and what the view draws for it. Or, when it can't be made, why (<see cref="Problem"/>): never a
/// number from an older shape.
/// </summary>
public sealed record Measurement(string Title, IReadOnlyList<Reading> Readings, string Headline)
{
    /// <summary>Why nothing can be measured, said in place of a number (a shape still being worked out, a failed node,
    /// a pick that's gone).</summary>
    public string? Problem { get; init; }

    /// <summary>What the view draws: a line between the points measured, an arc for an angle, the value on it. None for
    /// one thing alone, whose highlight is enough.</summary>
    public MeasureMark? Mark { get; init; }

    /// <summary>A word on how it was measured, where that matters (exploded, failed and showing its input): words that may
    /// name a key, so whatever shows them fills them (<see cref="State.Words"/>).</summary>
    public State.Words? Note { get; init; }

    /// <summary>Kerf's warnings on what was measured (an approximation it kept past its tolerance in a distance), in
    /// Swarf's words: shown as warnings, apart from the note.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>What there is to say of how sure the figures are besides how sure the shape is (<see cref="Views.HowSureView"/>), a sentence each.</summary>
    public IReadOnlyList<string> Sure { get; init; } = [];

    /// <summary>Whether it's still being worked out (off the UI thread): said, with no number and nothing drawn, until
    /// it is. <see cref="Problem"/> says so in words.</summary>
    public bool Pending { get; init; }

    public static Measurement Cannot(string title, string problem) => new(title, [], problem) { Problem = problem };

    /// <summary>A measurement being worked out: no number until it is.</summary>
    public static Measurement Working(string title) => Cannot(title, "Being measured: no number until it is.") with { Pending = true };
}

/// <summary>
/// Measuring what's picked in the view, from the exact geometry through Kerf, never the mesh the view draws (a curved
/// surface's triangles aren't the surface): one edge's length and, for a circle or an arc, its diameter, radius and
/// angle; one face's area and, where it has them, its diameter or its outline's sizes; a corner's position; two things'
/// distance, saying what kind (straight, perpendicular, centre to centre, nearest) and the angle between them; several
/// things' totals and the box round them; and with nothing picked the shape's overall size, volume and area. Every
/// length is in the document's unit, with it.
/// </summary>
public static partial class Measuring
{
    /// <summary>How close two directions must be to count as parallel, in radians: far finer than a print shows, so a
    /// face drafted by a degree is never called parallel, coarser than Kerf's own rounding.</summary>
    public const double Parallel = 1e-6;

    /// <summary>Lengths shorter than this, in millimetres, are nothing: two faces in one plane are 0 apart.</summary>
    private const double Tiny = 1e-7;

    /// <summary>Places a length in millimetres, or an angle in degrees, is given to: ten-thousandths, a tenth of a
    /// micrometre, as the app's numbers are shown elsewhere (NumberValue.Format), so a value typed back into a field gives
    /// the size again far finer than a print can show.</summary>
    public const int Places = 4;

    /// <summary>Places a length in inches is given to: millionths, so a binary fraction of an inch down to 1/64 in reads
    /// back exactly (1/64 in is 0.015625 in) and typing it back changes nothing. Finer fractions need more places than
    /// that and are rounded like any other length: 1/128 in (0.0078125 in) shows as 0.007812 in, half a millionth of
    /// an inch (an eighth of a micrometre) off.</summary>
    public const int InchPlaces = 6;

    private static int PlacesOf(Settings settings) => settings.Length == NumberUnit.Millimetre ? Places : InchPlaces;

    // ----- Numbers as the document shows them

    private static double Clean(double x, int places = Places)
    {
        var r = Math.Round(x, places);
        return r == 0 ? 0 : r; // never "-0"
    }

    /// <summary>A length in millimetres as a number in the document's unit, to its places, with a point, without trailing
    /// zeros.</summary>
    internal static string Number(Settings settings, double mm) =>
        Clean(settings.Length.FromValue(mm), PlacesOf(settings)).ToString("0.######", CultureInfo.InvariantCulture);

    // How a found nearest that Kerf couldn't prove is qualified: a bound on the nearest, said rounded up.
    private const string AtMost = "at most";

    internal static string Length(Settings settings, double mm) => Number(settings, mm) + settings.Length.Written;

    /// <summary>A least Kerf proves, as <see cref="Length"/> says a length but cut down at its last place, so "as little
    /// as" never says more than Kerf proved: 0.09930911 mm is "0.0993 mm", never "0.0994 mm".</summary>
    internal static string LeastLength(Settings settings, double mm) => Directed(settings, mm, up: false);

    /// <summary>A figure said as "at most", as <see cref="Length"/> says a length but rounded up at its last place, so the
    /// bound is never said under what it bounds: Kerf's 0.09984265 mm, found but not proved the nearest, is "at most
    /// 0.0999 mm", never "0.0998 mm".</summary>
    internal static string MostLength(Settings settings, double mm) => Directed(settings, mm, up: true);

    // Core's rule for a bound (Checks.Rounded), at the document's places in its unit, so Measure and the checks agree.
    private static string Directed(Settings settings, double mm, bool up)
    {
        var said = Core.Operations.Checks.Rounded(settings.Length.FromValue(mm), PlacesOf(settings), up);
        return (said == 0 ? 0 : said).ToString("0.######", CultureInfo.InvariantCulture) + settings.Length.Written;
    }

    // Areas and volumes to two places: nobody types one back into a size, and four places of a volume is noise. In an
    // inch document a square inch is 645 mm², so two places still tell a few square millimetres apart.
    internal static string Area(Settings settings, double mm2) =>
        $"{NumberValue.Format(Clean(mm2 / (settings.Length.Size * settings.Length.Size), 2))} {settings.Length.Key}²";

    internal static string Volume(Settings settings, double mm3) =>
        $"{NumberValue.Format(Clean(mm3 / Math.Pow(settings.Length.Size, 3), 2))} {settings.Length.Key}³";

    internal static string Degrees(double radians) => NumberValue.Format(Clean(radians * 180 / Math.PI)) + "°";

    // ----- Geometry in doubles: Kerf's points and vectors, as plain numbers to work with

    internal readonly record struct V(double X, double Y, double Z)
    {
        public static V operator +(V a, V b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static V operator -(V a, V b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static V operator *(V a, double k) => new(a.X * k, a.Y * k, a.Z * k);
        public static V operator /(V a, double k) => new(a.X / k, a.Y / k, a.Z / k);
        public double Dot(V b) => X * b.X + Y * b.Y + Z * b.Z;
        public V Cross(V b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
        public double Length => Math.Sqrt(Dot(this));
        public V Unit => Length < 1e-300 ? this : this / Length;
        public System.Numerics.Vector3 F => new((float)X, (float)Y, (float)Z);
        public static V Of(Point3D p) => new(p.X, p.Y, p.Z);
        public static V Of(Vector3D v) => new(v.X, v.Y, v.Z);
        public static V Of(Direction3D d) => new(d.X, d.Y, d.Z);
    }

    /// <summary>The angle between two directions, 0 to π.</summary>
    private static double Angle(V a, V b) => Math.Atan2(a.Unit.Cross(b.Unit).Length, a.Unit.Dot(b.Unit));

    private static bool AreParallel(V a, V b) => Angle(a, b) is var t && (t < Parallel || Math.PI - t < Parallel);

    /// <summary>A point dropped onto a line through <paramref name="on"/> along <paramref name="direction"/>.</summary>
    private static V Foot(V point, V on, V direction)
    {
        var d = direction.Unit;
        return on + d * (point - on).Dot(d);
    }

    /// <summary>A point dropped onto a plane.</summary>
    private static V OntoPlane(V point, V on, V normal)
    {
        var n = normal.Unit;
        return point - n * (point - on).Dot(n);
    }

    // ----- What each pick is, geometrically

    /// <summary>A pick as geometry: its Kerf shape, what it is, and what it's measured by.</summary>
    internal abstract record Thing(Shape Shape, string Name)
    {
        /// <summary>A point on it to draw from: its middle.</summary>
        public abstract V Middle { get; }
    }

    internal sealed record Corner(Shape Shape, string Name, V At) : Thing(Shape, Name)
    {
        public override V Middle => At;
    }

    internal sealed record Straight(Shape Shape, string Name, V Start, V End) : Thing(Shape, Name)
    {
        public V Direction => End - Start;
        public override V Middle => (Start + End) / 2;
    }

    /// <summary>A circular edge or a cylindrical face: a hole or a pin, measured by its axis.</summary>
    internal sealed record Round(Shape Shape, string Name, V Centre, V Axis, double Radius, bool IsFace) : Thing(Shape, Name)
    {
        public override V Middle => Centre;
    }

    internal sealed record Flat(Shape Shape, string Name, V Centre, V Normal) : Thing(Shape, Name)
    {
        public override V Middle => Centre;
    }

    internal sealed record Other(Shape Shape, string Name, V Centre) : Thing(Shape, Name)
    {
        public override V Middle => Centre;
    }

    /// <summary>The Kerf shape of a picked element: the shape's own edges, faces or vertices, numbered as the view
    /// numbers them (C17); null if the shape hasn't that one.</summary>
    public static Shape? Element(ModelShape shape, ElementKind kind, int index)
    {
        if (index < 0)
        {
            return null;
        }

        return kind switch
        {
            ElementKind.Edge => shape.Edges() is var e && index < e.Count ? e[index] : null,
            ElementKind.Face => shape.Faces() is var f && index < f.Count ? f[index] : null,
            _ => shape.Vertices() is var v && index < v.Count ? v[index] : null,
        };
    }

    internal static Thing Classify(Shape shape, ElementKind kind, int index)
    {
        var name = $"{(kind == ElementKind.Vertex ? "corner" : kind.ToString().ToLowerInvariant())} {index}";
        if (shape.TryAs<Vertex>(out var vertex))
        {
            return new Corner(shape, name, V.Of(vertex.Center()));
        }

        if (shape.TryAs<Edge>(out var edge))
        {
            switch (edge.GeometryKind)
            {
                case GeometryKind.Line:
                    return new Straight(shape, name, V.Of(edge.StartPoint()), V.Of(edge.EndPoint()));
                // A circle's centre, plane and radius are there (Kerf gives them as nullable, for curves of other kinds).
                case GeometryKind.Circle when edge.ArcCenter is { } c && edge.Normal() is { } n && edge.Radius is { } radius:
                    return new Round(shape, name, V.Of(c), V.Of(n), radius, false);
                default:
                    return new Other(shape, name, V.Of(edge.Center()));
            }
        }

        if (shape.TryAs<Face>(out var face))
        {
            var centre = V.Of(face.Center());
            if (face.GeometryKind == GeometryKind.Plane)
            {
                return new Flat(shape, name, centre, V.Of(face.NormalAt()));
            }

            if (face.GeometryKind == GeometryKind.Cylinder && face.AxisOfRotation is { } axis && face.Radius is { } r)
            {
                // The axis's point at the hole's top rim (the highest of its circles' centres), so a line drawn from it
                // lies across the face a maker looks at rather than buried halfway down; or level with its middle.
                var along = V.Of(axis.Direction);
                var rims = face.Edges().Where(e => e.GeometryKind == GeometryKind.Circle).Select(e => e.ArcCenter).OfType<Point3D>().Select(p => V.Of(p)).ToList();
                var at = rims.Count > 0 ? rims.OrderByDescending(p => Math.Round(p.Z, 6)).ThenByDescending(p => p.Dot(along)).First() : Foot(centre, V.Of(axis.Origin), along);
                return new Round(shape, name, at, along, r, true);
            }

            return new Other(shape, name, centre);
        }

        return new Other(shape, name, V.Of(shape.Center()));
    }

    // ----- What's picked

    /// <summary>
    /// Measures picks on a shape: one, two, or several. <paramref name="of"/> names the node whose result it is ("plate"),
    /// so the readout says which shape it measured.
    /// </summary>
    public static Measurement Picks(ModelShape shape, IReadOnlyList<ElementRef> picks, Settings settings, string of) =>
        WithKerfs(KerfWarnings.Taken(() => Picking(shape, picks, settings, of)), settings);

    // A measurement with what Kerf warned in making it (a box, an area, a volume read) said among its warnings, each once
    // with Kerf's code; a distance's own are said already, with the figures. Measure is no node's work, so it is taken.
    private static Measurement WithKerfs(Taken<Measurement> taken, Settings settings)
    {
        // Only of figures that are confirmed, and that Kerf warned nothing of as it measured.
        if (taken.Warnings.Count == 0 && taken.Value.Readings.Any(r => r.Plain == true) && taken.Value.Readings.All(r => r.Plain != false))
        {
            taken = taken with { Value = taken.Value with { Sure = [.. taken.Value.Sure, Core.Operations.HowSure.AddedUp] } };
        }

        var more = KerfWarnings.Said(taken.Warnings, "measure");
        return more.Count == 0 ? taken.Value : taken.Value with { Warnings = [.. taken.Value.Warnings, .. more.Select(n => n.In(settings.Length).Line)] };
    }

    private static Measurement Picking(ModelShape shape, IReadOnlyList<ElementRef> picks, Settings settings, string of)
    {
        // A mesh's triangles are one face with no surface to Kerf, whose area isn't the mesh's (D19): said, never shown.
        if (Core.Values.MeshValue.IsMesh(shape))
        {
            return Measurement.Cannot(Title(picks, of), $"{Capital(of)} is a mesh: its faces aren't measured one by one. Pick nothing to measure its size; its volume is in its result.");
        }

        var shapes = new List<(Shape Shape, ElementRef Pick)>();
        foreach (var p in picks.OrderBy(p => p.Kind).ThenBy(p => p.Index))
        {
            if (Element(shape, p.Kind, p.Index) is not { } found)
            {
                return Measurement.Cannot(Title(picks, of), $"{Name(p)} isn't on {of}'s shape as it is now: pick again.");
            }

            // A pick Kerf can't bound even loosely (a face reaching the whole space, C32) has no length, area or distance to
            // trust: refused, saying why, never a figure of 1e100.
            if (Boxes.Enclosure(found) is { IsKnown: false } unknown)
            {
                return Measurement.Cannot(Title(picks, of), $"{Name(p)} can't be measured: {unknown.Said}");
            }

            shapes.Add((found, p));
        }

        try
        {
            return shapes.Count switch
            {
                0 => Measurement.Cannot($"Nothing picked on {of}", "Nothing is picked."),
                1 => One(Classify(shapes[0].Shape, shapes[0].Pick.Kind, shapes[0].Pick.Index), settings, of),
                2 => Two(Classify(shapes[0].Shape, shapes[0].Pick.Kind, shapes[0].Pick.Index),
                         Classify(shapes[1].Shape, shapes[1].Pick.Kind, shapes[1].Pick.Index), settings, of),
                _ => Several(shapes, settings, of),
            };
        }
        catch (Exception e) when (Core.KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException))
        {
            // Kerf couldn't measure it: said, rather than a number that might be wrong.
            return Measurement.Cannot(Title(picks, of), CouldntMeasure(e, "this", settings.Length));
        }
    }

    private static string Name(ElementRef p) => $"{(p.Kind == ElementKind.Vertex ? "Corner" : p.Kind.ToString())} {p.Index}";

    private static string Title(IReadOnlyList<ElementRef> picks, string of) =>
        picks.Count == 1 ? $"{Name(picks[0])} of {of}" : $"{picks.Count} picks on {of}";

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private static Measurement One(Thing thing, Settings settings, string of)
    {
        string L(double mm) => Length(settings, mm);
        var title = $"{Capital(thing.Name)} of {of}";
        switch (thing)
        {
            case Corner c:
                return new Measurement(title, [Position("Position", c.At, settings)], $"{Capital(c.Name)} at {Point(c.At, settings)}");

            case Straight s:
                return new Measurement($"{title}, straight", [new Reading("Length", L(s.Direction.Length))], $"{Capital(s.Name)}: {L(s.Direction.Length)} long");

            case Round { IsFace: false } r:
            {
                var edge = r.Shape.As<Edge>();
                var length = edge.Length;
                var angle = length / r.Radius;
                var whole = Math.Abs(angle - 2 * Math.PI) < 1e-6;
                List<Reading> readings = [new("Diameter", L(2 * r.Radius)), new("Radius", L(r.Radius))];
                if (!whole)
                {
                    readings.Add(new Reading("Angle", Degrees(angle)));
                }

                readings.Add(new Reading(whole ? "Circumference" : "Length", L(length)));
                return new Measurement($"{title}, {(whole ? "a circle" : "an arc")}", readings, $"{Capital(r.Name)}: {Kerf.Swarf.State.SketchView.DiameterMark}{L(2 * r.Radius)}");
            }

            case Round r:
            {
                var face = r.Shape.As<Face>();
                return new Measurement($"{title}, a cylinder", [new("Diameter", L(2 * r.Radius)), new("Radius", L(r.Radius)), new("Area", Area(settings, face.Area)) { Plain = true }],
                                       $"{Capital(r.Name)}: {Kerf.Swarf.State.SketchView.DiameterMark}{L(2 * r.Radius)}");
            }

            case Flat f:
            {
                var face = f.Shape.As<Face>();
                var readings = new List<Reading> { new("Area", Area(settings, face.Area)) { Plain = true } };
                var outline = Outline(face, settings);
                if (outline is not null)
                {
                    readings.Add(outline);
                }

                var holes = face.InnerWires().Count;
                return new Measurement($"{title}, flat{(holes > 0 ? $", with {(holes == 1 ? "a hole" : $"{holes} holes")}" : "")}", readings,
                                       $"{Capital(f.Name)}: {(outline is { Label: "Size" } ? string.Join(" × ", outline.Figures.Select(x => x.Text)) : Area(settings, face.Area))}");
            }

            default:
            {
                if (thing.Shape.TryAs<Edge>(out var edge))
                {
                    return new Measurement($"{title}, {Words(edge.GeometryKind)}", [new("Length", L(edge.Length))], $"{Capital(thing.Name)}: {L(edge.Length)} long");
                }

                var face = thing.Shape.As<Face>();
                var readings = new List<Reading> { new("Area", Area(settings, face.Area)) { Plain = true } };
                if (face.GeometryKind == GeometryKind.Sphere && face.Radius is { } r)
                {
                    readings.Insert(0, new Reading("Diameter", L(2 * r)));
                    readings.Insert(1, new Reading("Radius", L(r)));
                }

                return new Measurement($"{title}, {Words(face.GeometryKind)}", readings, $"{Capital(thing.Name)}: {Area(settings, face.Area)}");
            }
        }
    }

    /// <summary>A flat face's outline, where it's one loop of four straight edges at right angles (its two sides) or one
    /// circle (its diameter); else null.</summary>
    private static Reading? Outline(Face face, Settings settings)
    {
        var edges = face.OuterWire().Value.Edges();
        if (edges.Count == 1 && edges[0].GeometryKind == GeometryKind.Circle && edges[0].Radius is { } radius && Math.Abs(edges[0].Length - 2 * Math.PI * radius) < 1e-6 * Math.Max(1, edges[0].Length))
        {
            return new Reading("Outline, a circle", Length(settings, 2 * radius), "across");
        }

        if (edges.Count != 4 || edges.Any(e => e.GeometryKind != GeometryKind.Line))
        {
            return null;
        }

        var sides = edges.Select(e => V.Of(e.EndPoint()) - V.Of(e.StartPoint())).ToList();
        for (var i = 0; i < 4; i++)
        {
            if (Math.Abs(Angle(sides[i], sides[(i + 1) % 4]) - Math.PI / 2) > Parallel)
            {
                return null;
            }
        }

        // The longer side first, as a maker says a sheet's size.
        var (a, b) = (sides[0].Length, sides[1].Length);
        var (longer, shorter) = a >= b ? (a, b) : (b, a);
        return new Reading("Size", [new Figure(Length(settings, longer)), new Figure(Length(settings, shorter))], "a rectangle");
    }

    private static Reading Position(string label, V p, Settings settings) =>
        new(label, [new Figure(Length(settings, p.X), "X"), new Figure(Length(settings, p.Y), "Y"), new Figure(Length(settings, p.Z), "Z")]);

    private static string Point(V p, Settings settings) =>
        $"({Number(settings, p.X)}, {Number(settings, p.Y)}, " +
        $"{Number(settings, p.Z)}){settings.Length.Written}";

    private static string Words(GeometryKind type) => type switch
    {
        GeometryKind.BSpline => "a spline",
        GeometryKind.Bezier => "a Bézier curve",
        GeometryKind.Ellipse => "an ellipse",
        GeometryKind.Sphere => "a sphere",
        GeometryKind.Cone => "a cone",
        GeometryKind.Torus => "a torus",
        var t => $"a {t.ToString().ToLowerInvariant()}",
    };

    // ----- Two things

    /// <summary>The kinds of distance, said plainly in the readout and tested by these words.</summary>
    public const string StraightDistance = "Straight distance", Perpendicular = "Perpendicular distance", CentreToCentre = "Centre to centre",
                        Nearest = "Nearest distance", AngleBetween = "Angle", FromAxis = "From the axis";

    /// <summary>What a nearest distance Kerf couldn't prove says beside its figure (Kerf 0.10.0-offline.7).</summary>
    public const string NotProved = "not proved the nearest: Kerf found these points this far apart, but couldn't prove there is no nearer place";

    /// <summary>What a nearest distance Kerf measured through an approximation it kept past its tolerance says beside its
    /// figure (Kerf 0.10.0-offline.8's geometry.conversion-inexact): nothing about it is proved.</summary>
    public const string Approximate = "not proved: Kerf measured this through an approximation it kept past its tolerance, so it is only about the distance, " +
                                      "and the nearest may be less, even touching";

    private static Measurement Two(Thing a, Thing b, Settings settings, string of)
    {
        var (measured, unproved, approximated, allowance) = TwoMeasured(a, b, settings, of);
        if (unproved is not { } least)
        {
            return measured.Readings.Any(r => r.Label == Nearest)
                ? measured with { Sure = [$"The nearest distance is proved on this shape: nowhere comes nearer by more than {MostLength(settings, allowance)}."] }
                : measured;
        }

        // The nearest distance is said as found, never as proved: each reading of it says so, with the least it may be, and
        // a headline made of it says "at most" (TwoReadings, with the found figure where the bound reads otherwise). Measured through an approximation Kerf kept past its tolerance, the figure
        // is of shapes Kerf moved, not two real points, so it is only "about", and nothing is proved of the nearest.
        var note = approximated ? Approximate : $"{NotProved}; the nearest may be as little as {LeastLength(settings, least)}";
        return measured with
        {
            Readings = [.. measured.Readings.Select(r => r.Label == Nearest ? r with { Note = note } : r)],
        };
    }

    // Two things measured, and where Kerf couldn't prove their nearest distance, the least it may be.
    private static (Measurement Measured, double? Least, bool Approximated, double Allowance) TwoMeasured(Thing a, Thing b, Settings settings, string of)
    {
        var title = $"{Capital(a.Name)} and {b.Name} of {of}";
        // Kerf's distance with its proof: a failure is raised as Kerf's shorthand raises it, said as Kerf couldn't measure it.
        var taken = Core.Operations.Distances.Between(a.Shape, b.Shape);
        var result = taken.Result;
        if (taken.Apart is not { } apart || !result.TryGetValue(out var found))
        {
            // Kerf's failure as its shorthand raises it, said as Kerf couldn't measure this; and if it somehow gives a
            // figure the second time, still none is shown that Kerf failed to give.
            a.Shape.DistanceToWithClosestPoints(b.Shape);
            return (Measurement.Cannot(title, "Kerf couldn't measure the distance between them."), null, false, 0);
        }

        var nearest = apart.Found;
        var (pa, pb) = (found.Solutions[0].PointOnA, found.Solutions[0].PointOnB);
        double? least = apart.Proved ? null : apart.Least;
        // The view's line between the two points Kerf found carries the nearest figure, said as the reading is: "about" where
        // Kerf measured through an approximation, "at most" where it couldn't prove the nearest.
        var two = TwoReadings(a, b, settings, title, nearest, pa, pb, apart.Approximated ? "about" : apart.Proved ? null : AtMost);
        // Kerf's other warnings on the distance (an approximation kept past its tolerance), said beside the figures, which
        // they leave unproved.
        var warned = new List<string>();
        foreach (var said in taken.Said)
        {
            warned.Add(said.In(settings.Length).Message);
        }

        return (warned.Count == 0 ? two : two with { Warnings = warned }, least, apart.Approximated, apart.Allowance);
    }

    /// <summary>The label on the line between the two points Kerf found: the figure, or qualified by how it stands. Said
    /// "at most", it is a bound on the nearest, rounded up; where that reads otherwise than the Nearest reading beside it
    /// (the figure found, to its nearest), it gives the found figure too, so one distance isn't shown as two figures with
    /// nothing to tie them: "at most 0.1 mm (found 0.0999 mm)".</summary>
    internal static string NearestLabel(Settings settings, double nearest, string? qualified) => qualified switch
    {
        null => Length(settings, nearest),
        AtMost when MostLength(settings, nearest) is var most && most != Length(settings, nearest) => $"{AtMost} {most} (found {Length(settings, nearest)})",
        _ => $"{qualified} {Length(settings, nearest)}",
    };

    /// <summary>The readout's headline where the nearest distance is the measurement, said as the line's label is, so it
    /// never shows a bound alone beside a reading of another figure: "at most 0.1 mm nearest (found 0.0999 mm)".</summary>
    internal static string NearestHeadline(Settings settings, double nearest, string? qualified) => qualified switch
    {
        null => $"{Length(settings, nearest)} nearest",
        AtMost when MostLength(settings, nearest) is var most && most != Length(settings, nearest) => $"{AtMost} {most} nearest (found {Length(settings, nearest)})",
        _ => $"{qualified} {Length(settings, nearest)} nearest",
    };

    /// <summary>How a found nearest that Kerf couldn't prove is qualified, for <see cref="NearestLabel"/> and
    /// <see cref="NearestHeadline"/>.</summary>
    internal const string Unproved = AtMost;

    private static Measurement TwoReadings(Thing a, Thing b, Settings settings, string title, double nearest, Point3D pa, Point3D pb, string? qualified)
    {
        string L(double mm) => Length(settings, mm);
        // The nearest figure where it labels the line between Kerf's two found points (every other figure here is of the
        // picks' own geometry: a corner's vertex, an edge's line, a face's plane, a hole's axis).
        // Said "at most", the found figure is a bound on the nearest, so it is rounded up, never down past it. Where that reads
        // otherwise than the Nearest reading beside it (the figure found, to its nearest), the label gives the found figure
        // too, so one distance isn't shown as two figures with nothing to tie them ("at most 0.1 mm" beside "0.0999 mm"
        // looked like two measurements): "at most 0.1 mm (found 0.0999 mm)". The reading keeps the figure as found, which is
        // how far apart two real points are; the line's label is the bound on the nearest, which only a figure rounded up
        // may say.
        var nearestLabel = NearestLabel(settings, nearest, qualified);
        var nearestHeadline = NearestHeadline(settings, nearest, qualified);
        var near = (V.Of(pa), V.Of(pb));
        Reading NearestReading(string? note = null) => new(Nearest, L(nearest), note ?? "between the closest points");

        // A line between two points, with the value on it; the label at its middle.
        MeasureMark Line(V from, V to, string label) => new(label, ((from + to) / 2).F, default) { Lines = [new MeasureLine(from.F, to.F)], Points = [from.F, to.F] };

        // Put in order so each pairing is handled once: corners, straight edges, holes, flat faces, the rest.
        static int Rank(Thing t) => t switch { Corner => 0, Straight => 1, Round => 2, Flat => 3, _ => 4 };
        if (Rank(b) < Rank(a))
        {
            (a, b) = (b, a);
            near = (near.Item2, near.Item1);
        }

        switch (a, b)
        {
            case (Corner p, Corner q):
            {
                var d = q.At - p.At;
                return new Measurement(title,
                    [new(StraightDistance, L(d.Length)), new("Along each axis", [new Figure(L(Math.Abs(d.X)), "X"), new Figure(L(Math.Abs(d.Y)), "Y"), new Figure(L(Math.Abs(d.Z)), "Z")])],
                    $"{L(d.Length)} straight")
                {
                    Mark = Line(p.At, q.At, L(d.Length)),
                };
            }

            case (Corner p, Straight s):
            {
                var foot = Foot(p.At, s.Start, s.Direction);
                var d = (foot - p.At).Length;
                return Readings(title, [new(Perpendicular, L(d), "to the edge's line"), .. Differs(d, nearest) ? [NearestReading("to the edge itself")] : Array.Empty<Reading>()],
                                $"{L(d)} perpendicular", Line(p.At, foot, L(d)));
            }

            case (Corner p, Round r):
            {
                var foot = Foot(p.At, r.Centre, r.Axis);
                var d = (foot - p.At).Length;
                return Readings(title, [new(FromAxis, L(d), "of the hole or pin"), NearestReading()], $"{L(d)} from the axis", Line(p.At, foot, L(d)));
            }

            case (Corner p, Flat f):
            {
                var foot = OntoPlane(p.At, f.Centre, f.Normal);
                var d = (foot - p.At).Length;
                return Readings(title, [new(Perpendicular, L(d), "to the face's plane"), .. Differs(d, nearest) ? [NearestReading("to the face itself")] : Array.Empty<Reading>()],
                                $"{L(d)} perpendicular", Line(p.At, foot, L(d)));
            }

            case (Straight s, Straight t) when AreParallel(s.Direction, t.Direction):
            {
                var foot = Foot(s.Middle, t.Start, t.Direction);
                var d = (foot - s.Middle).Length;
                return Readings(title, [new(Perpendicular, L(d), d < Tiny ? "on one line" : "between the parallel edges"), .. Differs(d, nearest) ? [NearestReading()] : Array.Empty<Reading>()],
                                $"{L(d)} apart, parallel", Line(s.Middle, foot, L(d)));
            }

            case (Straight s, Straight t):
            {
                var (centre, toA, toB) = Meeting(s, t);
                var angle = Angle(toA, toB);
                return Angled(title, angle, nearest, settings, "between the edges", Arc(centre, toA, toB, angle, Size(s, t)), near);
            }

            case (Straight s, Round r) when AreParallel(s.Direction, r.Axis):
            {
                var foot = Foot(r.Centre, s.Start, s.Direction);
                var d = (foot - r.Centre).Length;
                return Readings(title, [new(FromAxis, L(d), "of the hole or pin to the edge"), NearestReading()], $"{L(d)} from the axis", Line(r.Centre, foot, L(d)));
            }

            case (Straight s, Flat f) when Math.Abs(Angle(s.Direction, f.Normal) - Math.PI / 2) < Parallel:
            {
                var foot = OntoPlane(s.Middle, f.Centre, f.Normal);
                var d = (foot - s.Middle).Length;
                return Readings(title, [new(Perpendicular, L(d), d < Tiny ? "the edge lies in the face's plane" : "the edge is parallel to the face"),
                                        .. Differs(d, nearest) ? [NearestReading()] : Array.Empty<Reading>()],
                                $"{L(d)} perpendicular", Line(s.Middle, foot, L(d)));
            }

            case (Straight s, Flat f):
            {
                // The angle between an edge and a face: between the edge and its shadow on the face's plane.
                var between = Math.Abs(Math.PI / 2 - Angle(s.Direction, f.Normal));
                return new Measurement(title, [new(AngleBetween, Degrees(between), "between the edge and the face"), NearestReading()], $"{Degrees(between)}")
                {
                    Mark = Line(near.Item1, near.Item2, nearestLabel) with { Lines = nearest < Tiny ? [] : [new MeasureLine(near.Item1.F, near.Item2.F)] },
                };
            }

            case (Round r, Round q) when AreParallel(r.Axis, q.Axis):
            {
                // A bolt pattern: the distance between the holes' axes, which is what's typed into a sketch's dimension.
                var foot = Foot(r.Centre, q.Centre, q.Axis);
                var apart = (foot - r.Centre).Length;
                if (apart < Tiny)
                {
                    return OneAxis(title, r, q, nearest, nearestLabel, near, settings);
                }

                return Readings(title, [new(CentreToCentre, L(apart), "between the axes"), NearestReading("between the rims")], $"{L(apart)} centre to centre",
                                Line(r.Centre, foot, L(apart)));
            }

            case (Round r, Round q):
            {
                var angle = Angle(r.Axis, q.Axis);
                angle = Math.Min(angle, Math.PI - angle);
                return new Measurement(title, [new(AngleBetween, Degrees(angle), "between the axes"), NearestReading()], $"{Degrees(angle)} between the axes")
                {
                    Mark = nearest < Tiny ? null : Line(near.Item1, near.Item2, nearestLabel),
                };
            }

            case (Round r, Flat f) when Math.Abs(Angle(r.Axis, f.Normal) - Math.PI / 2) < Parallel:
            {
                // A hole's centre from a side: its axis lies parallel to the face.
                var foot = OntoPlane(r.Centre, f.Centre, f.Normal);
                var d = (foot - r.Centre).Length;
                return Readings(title, [new(FromAxis, L(d), "of the hole or pin to the face"), NearestReading()], $"{L(d)} from the axis", Line(r.Centre, foot, L(d)));
            }

            case (Flat f, Flat g) when AreParallel(f.Normal, g.Normal):
            {
                var foot = OntoPlane(f.Centre, g.Centre, g.Normal);
                var d = (foot - f.Centre).Length;
                return Readings(title, [new(Perpendicular, L(d), d < Tiny ? "the faces are in one plane" : "between the parallel faces"),
                                        .. Differs(d, nearest) ? [NearestReading()] : Array.Empty<Reading>()],
                                $"{L(d)} apart, parallel", d < Tiny ? null : Line(f.Centre, foot, L(d)));
            }

            case (Flat f, Flat g):
            {
                var (centre, toA, toB) = Meeting(f, g);
                var angle = Angle(toA, toB);
                return Angled(title, angle, nearest, settings, "between the faces", Arc(centre, toA, toB, angle, Size(f, g)), near);
            }

            default:
                return new Measurement(title, [NearestReading()], nearestHeadline)
                {
                    Mark = nearest < Tiny ? null : Line(near.Item1, near.Item2, nearestLabel),
                };
        }
    }

    /// <summary>The wording for two round things that share an axis.</summary>
    public const string SharedAxis = "On one axis", BetweenCircles = "Between the circles' planes";

    /// <summary>
    /// Two holes or pins on one axis. Two circular edges each lie in a plane square to the axis, so the distance between
    /// those planes is well defined: a bore's depth, rim to rim. A cylindrical face has no such point: which end of it
    /// would be "its" place on the axis is arbitrary (it would hang on the sign of its axis's direction), so with a face
    /// in the pair no distance along the axis is given, only that they share it, their diameters and the nearest
    /// distance, which is the shapes' own.
    /// </summary>
    private static Measurement OneAxis(string title, Round r, Round q, double nearest, string nearestLabel, (V, V) near, Settings settings)
    {
        string L(double mm) => Length(settings, mm);
        var diameters = new Reading("Diameters", [new Figure(L(2 * r.Radius)), new Figure(L(2 * q.Radius), "and")]);
        var nearestReading = new Reading(Nearest, L(nearest), nearest < Tiny ? "they touch" : "between the closest points");
        MeasureMark? nearestLine = nearest < Tiny ? null
            : new MeasureMark(nearestLabel, ((near.Item1 + near.Item2) / 2).F, default) { Lines = [new MeasureLine(near.Item1.F, near.Item2.F)], Points = [near.Item1.F, near.Item2.F] };
        if (!r.IsFace && !q.IsFace)
        {
            var apart = Math.Abs((q.Centre - r.Centre).Dot(r.Axis.Unit));
            return new Measurement(title, [new(BetweenCircles, L(apart), "along their shared axis"), diameters, nearestReading], $"{L(apart)} between the circles, on one axis")
            {
                Mark = apart < Tiny ? null : new MeasureMark(L(apart), ((r.Centre + q.Centre) / 2).F, default)
                {
                    Lines = [new MeasureLine(r.Centre.F, q.Centre.F)], Points = [r.Centre.F, q.Centre.F],
                },
            };
        }

        return new Measurement(title,
            [new(SharedAxis, [], "they share an axis: no distance along it is given, as a cylindrical face has no one place on it"), diameters, nearestReading],
            $"On one axis, {Kerf.Swarf.State.SketchView.DiameterMark}{L(2 * r.Radius)} and {Kerf.Swarf.State.SketchView.DiameterMark}{L(2 * q.Radius)}")
        {
            Mark = nearestLine,
        };
    }

    private static bool Differs(double a, double b) => Math.Abs(a - b) > 1e-6 * Math.Max(1, Math.Abs(a));

    private static Measurement Readings(string title, IReadOnlyList<Reading> readings, string headline, MeasureMark? mark) =>
        new(title, readings, headline) { Mark = mark };

    /// <summary>An angle: as drawn from where the two meet towards each, and the other way round, with the nearest distance
    /// (0 where they touch).</summary>
    private static Measurement Angled(string title, double angle, double nearest, Settings settings, string between, MeasureMark? arc, (V, V) near) =>
        new(title,
            [new(AngleBetween, [new Figure(Degrees(angle)), new Figure(Degrees(Math.PI - angle), "or")], $"{between}, or the other way"),
             new(Nearest, Length(settings, nearest), nearest < Tiny ? "they meet" : "between the closest points")],
            $"{Degrees(angle)} {between}")
        {
            Mark = arc,
        };

    /// <summary>How big a picture of an angle may be: a third of the smaller thing's reach from where they meet.</summary>
    private static double Size(Thing a, Thing b) => Math.Max(1e-3, Math.Min(Reach(a), Reach(b)));

    private static double Reach(Thing t) => t switch
    {
        Straight s => s.Direction.Length / 2,
        // How big to draw the angle, not a measure: a thing Kerf can't bound (C32) is drawn at a millimetre's reach.
        _ => Boxes.Of(t.Shape).Known is { IsEmpty: false } box ? V.Of(box.Size).Length / 2 : 1,
    };

    /// <summary>
    /// Where two straight edges, or two flat faces' planes, meet (or come nearest), and the directions from there towards
    /// each one's middle: the angle between those is the one the maker sees between them, a wedge's 60° rather than its
    /// normals' 120°.
    /// </summary>
    private static (V Centre, V ToA, V ToB) Meeting(Thing a, Thing b)
    {
        if (a is Straight s && b is Straight t)
        {
            // The nearest points of the two lines.
            var (d1, d2, r) = (s.Direction.Unit, t.Direction.Unit, s.Start - t.Start);
            var (b12, c1, c2) = (d1.Dot(d2), d1.Dot(r), d2.Dot(r));
            var denominator = 1 - b12 * b12;
            var u = (b12 * c2 - c1) / denominator;
            var centre = s.Start + d1 * u;
            V Towards(V middle, V direction) => (middle - centre).Dot(direction) >= 0 ? direction : direction * -1;
            return (centre, Towards(s.Middle, d1), Towards(t.Middle, d2));
        }

        var f = (Flat)a;
        var g = (Flat)b;
        // The planes' line of meeting, and the point on it nearest the faces' middles.
        var along = f.Normal.Cross(g.Normal).Unit;
        var middle = (f.Centre + g.Centre) / 2;
        // A point on both planes: solve n1·x = d1, n2·x = d2 nearest the middle.
        var (n1, n2) = (f.Normal.Unit, g.Normal.Unit);
        var (e1, e2) = (n1.Dot(f.Centre - middle), n2.Dot(g.Centre - middle));
        var n12 = n1.Dot(n2);
        var det = 1 - n12 * n12;
        var (k1, k2) = ((e1 - e2 * n12) / det, (e2 - e1 * n12) / det);
        var onBoth = middle + n1 * k1 + n2 * k2;
        var centreOnLine = Foot(middle, onBoth, along);
        // In each face's plane, square to the line, towards the face's middle.
        V Into(Flat face)
        {
            var towards = face.Centre - centreOnLine;
            var square = towards - along * towards.Dot(along);
            return square.Length < Tiny ? face.Normal.Cross(along).Unit : square.Unit;
        }

        return (centreOnLine, Into(f), Into(g));
    }

    /// <summary>An arc for an angle: from one direction round to the other about where they meet, with its value on it,
    /// and the two arms it's measured between drawn dashed out to it.</summary>
    private static MeasureMark Arc(V centre, V from, V to, double angle, double reach)
    {
        var radius = reach * 0.6;
        var (u, w) = (from.Unit, to.Unit);
        // The arc's plane: u, and the part of w square to it.
        var side = w - u * w.Dot(u);
        side = side.Length < 1e-12 ? u.Cross(new V(0, 0, 1)).Length > 1e-6 ? u.Cross(new V(0, 0, 1)).Unit : u.Cross(new V(1, 0, 0)).Unit : side.Unit;
        const int steps = 32;
        var lines = new List<MeasureLine>();
        V At(double t) => centre + (u * Math.Cos(t) + side * Math.Sin(t)) * radius;
        for (var i = 0; i < steps; i++)
        {
            lines.Add(new MeasureLine(At(angle * i / steps).F, At(angle * (i + 1) / steps).F));
        }

        lines.Add(new MeasureLine(centre.F, (centre + u * radius * 1.15).F, Dashed: true));
        lines.Add(new MeasureLine(centre.F, (centre + w * radius * 1.15).F, Dashed: true));
        return new MeasureMark(Degrees(angle), At(angle / 2).F, default) { Lines = lines };
    }

    // ----- Several things

    private static Measurement Several(List<(Shape Shape, ElementRef Pick)> picks, Settings settings, string of)
    {
        var edges = picks.Where(p => p.Pick.Kind == ElementKind.Edge).Select(p => p.Shape.As<Edge>()).ToList();
        var faces = picks.Where(p => p.Pick.Kind == ElementKind.Face).Select(p => p.Shape.As<Face>()).ToList();
        var corners = picks.Count(p => p.Pick.Kind == ElementKind.Vertex);
        var readings = new List<Reading>();
        var said = new List<string>();
        if (edges.Count > 0)
        {
            var length = edges.Sum(e => e.Length);
            readings.Add(new Reading($"{Count(edges.Count, "edge")}, in all", Length(settings, length), "long"));
            said.Add($"{Count(edges.Count, "edge")}: {Length(settings, length)}");
        }

        if (faces.Count > 0)
        {
            var area = faces.Sum(f => f.Area);
            readings.Add(new Reading($"{Count(faces.Count, "face")}, in all", Area(settings, area)));
            said.Add($"{Count(faces.Count, "face")}: {Area(settings, area)}");
        }

        if (corners > 0)
        {
            readings.Add(new Reading(Capital(Count(corners, "corner")), [], "picked"));
        }

        // Through the box seam (C32): where Kerf can't bound a pick, the box round them is said unknown, never a figure.
        var boxes = picks.Select(p => Boxes.Of(p.Shape)).ToList();
        // Found by index: a Boxed's default is an unknown box, so FirstOrDefault can't tell none from one.
        if (boxes.FindIndex(b => !b.IsKnown) is var at && at >= 0)
        {
            readings.Add(new Reading("The box round them", [], $"unknown: {boxes[at].Said}"));
        }
        else if (boxes.Aggregate(BoundingBox.Empty, (b, p) => b.Union(p.Box)) is { IsEmpty: false } box)
        {
            readings.Add(Box("The box round them", box, settings));
        }

        return new Measurement($"{picks.Count} picks on {of}", readings, string.Join(", ", said));
    }

    private static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}s";

    private static Reading Box(string label, BoundingBox box, Settings settings)
    {
        var size = V.Of(box.Size);
        return new Reading(label, [new Figure(Length(settings, size.X), "X"), new Figure(Length(settings, size.Y), "Y"), new Figure(Length(settings, size.Z), "Z")]);
    }

    // ----- Nothing picked: the whole shape

    /// <summary>
    /// What a surface has to measure besides its size and area (docs/kerf-features.md, step 13): that it has no volume, said
    /// rather than left out, as a missing figure and a nought would each read as a fault; how many edges; and how long its
    /// open boundary is.
    /// </summary>
    private static IEnumerable<Reading> OfSurface(SurfaceValue surface, Settings settings)
    {
        yield return new Reading("Volume", "none", "a surface has no thickness and encloses nothing");
        var edges = surface.Shown.Edges().Count;
        yield return new Reading("Edges", edges.ToString(CultureInfo.InvariantCulture), $"{surface.Boundary.Count} of them open: with a face on one side only");
        yield return new Reading("Open boundary", Length(settings, surface.Boundary.Sum(e => e.Length)), "the length of its open edges");
    }

    // The volume of shapes shown together with surfaces among them and no mesh: the solids', said to be theirs alone.
    private static Reading BesideSurfaces(IReadOnlyList<ModelShape> parts, Settings settings)
    {
        var solids = parts.OfType<Part>().Select(Core.Operations.Volumes.Of).ToList();
        if (solids.Count == 0)
        {
            return new Reading("Volume", "none", "a surface has no thickness and encloses nothing, and there is no solid among them");
        }

        var all = new Core.Operations.Volumes.Figure(solids.Sum(v => v.Value), solids.All(v => v.Confirmed)) { Unbounded = solids.Any(v => v.Unbounded) };
        return new Reading("Volume", all.Said(Volume(settings, all.Value)), "of the solids alone: a surface encloses nothing") { Plain = all.IsPlain };
    }

    // The volume of an assembly's parts, or of solids shown together with one: added up, so where two pass through each other it is counted twice.
    private static Reading AddedUp(IReadOnlyList<ModelShape> parts, Settings settings)
    {
        var solids = parts.OfType<Part>().Select(Core.Operations.Volumes.Of).ToList();
        var all = new Core.Operations.Volumes.Figure(solids.Sum(v => v.Value), solids.All(v => v.Confirmed)) { Unbounded = solids.Any(v => v.Unbounded) };
        return new Reading("Volume", all.Said(Volume(settings, all.Value)), "its parts added up: where two pass through each other it is counted twice") { Plain = all.IsPlain };
    }

    /// <summary>
    /// The volume of shapes shown together with an imported mesh among them: the solids' exactly and the meshes' by their
    /// triangles, each said, as they are measured differently; not given where a mesh isn't closed (it has no inside), said.
    /// </summary>
    private static Reading Together(IReadOnlyList<ModelShape> parts, Settings settings)
    {
        double solids = 0, meshes = 0;
        var turned = new List<string>();
        var confirmed = true;
        var unbounded = false;
        foreach (var part in parts)
        {
            if (MeshValue.Of(part) is { } mesh)
            {
                if (mesh.Health.Volume is not { } volume)
                {
                    return new Reading("Volume", "not given", $"an imported mesh among them has no inside to measure: {mesh.Health.VolumeWhyNot ?? "it isn't closed"}");
                }

                meshes += volume;
                if (mesh.Health.VolumeTurned is { } turning)
                {
                    turned.Add(turning);
                }
            }
            else if (part is Part solid)
            {
                // Measure runs off the app's thread (ViewMeasures' scheduler), so it may wait for a fine measure (Volumes).
                var volume = Core.Operations.Volumes.Of(solid);
                solids += volume.Value;
                confirmed &= volume.Confirmed;
                unbounded |= volume.Unbounded;
            }
        }

        var all = new Core.Operations.Volumes.Figure(solids + meshes, confirmed) { Unbounded = unbounded };
        return new Reading("Volume", all.Said(Volume(settings, all.Value)),
                           $"{(all with { Value = solids }).Said(Volume(settings, solids))} of solids, exactly, and {Volume(settings, meshes)} of imported meshes, by their triangles" +
                           (turned.Count == 0 ? "" : $", Kerf having turned some round to face out ({string.Join("; ", turned)})") +
                           (parts.Any(SurfaceValue.IsSurface) ? "; a surface encloses nothing" : "")) { Plain = all.IsPlain };
    }

    /// <summary>
    /// A shape's overall size, with nothing picked: the box that holds it, length × width × height (along X, Y and Z, as
    /// a Box's sizes are named), and its volume and area, of the shape as modelled.
    /// </summary>
    public static Measurement Overall(ModelShape shape, Settings settings, string of) => WithKerfs(KerfWarnings.Taken(() => Sizing(shape, settings, of)), settings);

    private static Measurement Sizing(ModelShape shape, Settings settings, string of)
    {
        try
        {
            // Shapes shown together with an imported mesh among them (an assembly, Shown.Combined): Kerf's box of the whole
            // passes over a mesh's face of triangles, so the box is each shape's own together, a mesh's by its triangles. With a
            // surface among them, each is taken for what it is too, so its nothing isn't added to the solids' volume unsaid.
            // An assembly's parts likewise, whatever they are: its volume is theirs added up, said so.
            var parts = shape is Assembly { Children.Count: > 0 } together && !MeshValue.IsMesh(shape) && !SurfaceValue.IsSurface(shape) ? together.Children : null;
            // Through the box seam (C32): a shape Kerf can't bound has its size said unknown, as the inspector says it, and
            // its volume and area measured as ever.
            var boxed = parts is null ? [Boxes.Of(shape)] : parts.Select(c => MeshValue.Of(c) is { } m ? new Boxed(new BoundingBox(m.Box.Min, m.Box.Max)) : Boxes.Of(c)).ToList();
            var known = boxed.All(b => b.IsKnown);
            var box = known ? boxed.Aggregate(BoundingBox.Empty, (b, c) => b.Union(c.Box)) : default;
            if (known && box.IsEmpty)
            {
                return Measurement.Cannot($"Size of {of}", $"{Capital(of)} is empty: there's nothing to measure.");
            }

            var size = known ? V.Of(box.Size) : default;
            var readings = new List<Reading>
            {
                known ? new("Size", [new Figure(Length(settings, size.X), "L"), new Figure(Length(settings, size.Y), "W"), new Figure(Length(settings, size.Z), "H")], "along X, Y and Z")
                    : new("Size", [], $"unknown: {boxed.First(b => !b.IsKnown).Said}"),
            };
            if (shape is Part part)
            {
                // Measure runs off the app's thread (ViewMeasures' scheduler), so it may wait for a fine measure (Volumes).
                var volume = Core.Operations.Volumes.Of(part);
                readings.Add(new Reading("Volume", volume.Said(Volume(settings, volume.Value))) { Fault = volume.Faulted, Plain = volume.IsPlain });
            }
            else if (parts is not null)
            {
                readings.Add(parts.Any(MeshValue.IsMesh) ? Together(parts, settings) : parts.Any(SurfaceValue.IsSurface) ? BesideSurfaces(parts, settings) : AddedUp(parts, settings));
            }
            else if (SurfaceValue.Of(shape) is { } surface)
            {
                readings.AddRange(OfSurface(surface, settings));
            }
            else if (Core.Values.MeshValue.Of(shape) is { } mesh)
            {
                // A mesh alone: its volume as Kerf measures it, what Kerf turned round to measure it said beside it, never a
                // bare figure; none where it bounds no inside, said why.
                readings.Add(mesh.Health.Volume is { } volume
                    ? new Reading("Volume", Volume(settings, volume), mesh.Health.VolumeTurned is { } turning ? $"by its triangles, Kerf having turned some round to face out: {turning}" : "by its triangles")
                    : new Reading("Volume", "not given", $"the mesh has no inside to measure: {mesh.Health.VolumeWhyNot ?? "it isn't closed"}"));
            }

            // As a volume is (Volumes): marked unconfirmed where Kerf couldn't confirm it, its words among the warnings.
            var area = Core.Operations.Volumes.AreaOf(shape);
            // A figure not measured is said, as not measured and why, never left out (a fault offers Report a problem…).
            if (area.Value > 0 || area.Failed)
            {
                readings.Add(new Reading("Area", area.Said(Area(settings, area.Value)), shape is Part ? "of its faces" : SurfaceValue.IsSurface(shape) ? "of one side" : null) { Fault = area.Faulted, Plain = area.IsPlain });
            }

            if (!known)
            {
                return new Measurement($"Size of {of}", readings, "size unknown");
            }

            readings.Add(new Reading("From", [new Figure(Length(settings, box.Minimum.X), "X"), new Figure(Length(settings, box.Minimum.Y), "Y"), new Figure(Length(settings, box.Minimum.Z), "Z")],
                                     "its lowest corner"));
            var sized = $"{Number(settings, size.X)} × {Number(settings, size.Y)} × " +
                        $"{Number(settings, size.Z)}{settings.Length.Written}";
            return new Measurement($"Size of {of}", readings, sized);
        }
        catch (Exception e) when (Core.KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException))
        {
            return Measurement.Cannot($"Size of {of}", CouldntMeasure(e, of, settings.Length));
        }
    }

    /// <summary>
    /// Why a measure failed, by whose fault it is (KerfFaults.Whose, C10): Kerf's refusal in its words; a bug in Kerf, or a
    /// fault in Swarf's own code, said as what it is with its code in brackets, so Report a problem… is offered under it
    /// (C23), and never put on the other; where this build can't tell which of the three, said so, with what was thrown,
    /// and its code, as it may be a fault.
    /// </summary>
    internal static string CouldntMeasure(Exception e, string what, NumberUnit unit) => Core.KerfFaults.Whose(e) switch
    {
        Core.FaultOf.KerfBug => $"Kerf couldn't measure {what}: it met a fault of its own, a bug in Kerf, not a problem with your model. ({Core.KerfFaults.Fault})",
        Core.FaultOf.Swarf => $"Swarf couldn't measure {what}: a fault in Swarf's own code, not in Kerf or your model. ({Core.Operations.Volumes.SwarfFault})",
        Core.FaultOf.Unknown => $"Swarf couldn't measure {what}. Swarf can't tell whether this is a fault in Swarf or Kerf, or Kerf refusing it: {InWords.Kerfs(e.Message, unit)} ({Core.Operations.Volumes.UnknownFault})",
        Core.FaultOf.KerfRefused => $"Kerf couldn't measure {what}: {InWords.Kerfs(e.Message, unit)}",
        var other => throw new ArgumentOutOfRangeException(nameof(e), other, "An answer to whose fault it is that Measure doesn't know."),
    };
}
