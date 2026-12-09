using System.Runtime.CompilerServices;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Scene;

/// <summary>
/// Which of a result's bodies (its solids, in Kerf's order) each of its faces, edges and vertices belongs to, numbered
/// as the item numbers them (C17), so the viewer can colour each body and hide one without the item, and so its
/// numbering, being split. A shape that isn't a part of several solids is one body.
/// </summary>
public sealed class BodyMap
{
    private static readonly ConditionalWeakTable<ModelShape, BodyMap> Known = new();

    private readonly Lazy<IReadOnlyList<BodyPrint>> _prints;

    private BodyMap(IReadOnlyList<Shape> solids, int[] faces, int[] edges, int[] vertices)
    {
        (Solids, Faces, Edges, Vertices) = (solids, faces, edges, vertices);
        _prints = new(() => [.. solids.Select(BodyPrint.Of)]);
    }

    /// <summary>The bodies themselves, in Kerf's order: a part's solids, or the whole shape where it is one body.</summary>
    public IReadOnlyList<Shape> Solids { get; }

    /// <summary>Each body's fingerprint, to know it again in another result (worked out when first asked for).</summary>
    public IReadOnlyList<BodyPrint> Prints => _prints.Value;

    /// <summary>How many bodies: at least one.</summary>
    public int Count => Solids.Count;

    /// <summary>Each face's body, by the face's number in the shape.</summary>
    public int[] Faces { get; }

    /// <summary>Each edge's body.</summary>
    public int[] Edges { get; }

    /// <summary>Each vertex's body.</summary>
    public int[] Vertices { get; }

    /// <summary>The body an element belongs to; 0 for a number past the end (one body, or a stale number).</summary>
    public int Of(ElementKind kind, int index)
    {
        var of = kind switch
        {
            ElementKind.Face => Faces,
            ElementKind.Edge => Edges,
            _ => Vertices,
        };
        return index >= 0 && index < of.Length ? of[index] : 0;
    }

    /// <summary>How many bodies a shape has: its solids, for a part of more than one; else one. Cheap: worked out once a
    /// shape, with the rest of its map.</summary>
    public static int CountOf(ModelShape shape) => Of(shape).Count;

    /// <summary>A shape's map, worked out once for it (found by Kerf's sameness of subshapes, not their place in a list).</summary>
    public static BodyMap Of(ModelShape shape) => Known.GetValue(shape, Make);

    private static BodyMap Make(ModelShape shape)
    {
        if (shape is not Part part || part.Solids() is not { Count: > 1 } solids)
        {
            Shape one = shape is Part { } lone && lone.Solids() is { Count: 1 } single ? single[0] : shape.Shape;
            return new BodyMap([one], new int[shape.Faces().Count], new int[shape.Edges().Count], new int[shape.Vertices().Count]);
        }

        var face = new Dictionary<Shape, int>(ShapeComparer.Same);
        var edge = new Dictionary<Shape, int>(ShapeComparer.Same);
        var vertex = new Dictionary<Shape, int>(ShapeComparer.Same);
        for (var i = 0; i < solids.Count; i++)
        {
            Shape solid = solids[i];
            foreach (var f in solid.Faces())
            {
                face.TryAdd(f.AsShape(), i);
            }

            foreach (var e in solid.Edges())
            {
                edge.TryAdd(e.AsShape(), i);
            }

            foreach (var v in solid.Vertices())
            {
                vertex.TryAdd(v.AsShape(), i);
            }
        }

        // What isn't in any solid (a loose face or edge in the part) counts with the first body.
        static int[] Numbered<T>(ShapeList<T> all, Dictionary<Shape, int> body) where T : IShape =>
            [.. all.Select(x => body.GetValueOrDefault(x.AsShape()))];
        return new BodyMap([.. solids.Select(s => (Shape)s)], Numbered(part.Faces(), face), Numbered(part.Edges(), edge), Numbered(part.Vertices(), vertex));
    }
}

/// <summary>
/// What a body is, as far as its shape alone says: its volume, its bounds, its centre, how many faces and edges it has,
/// and (a solid) its inertia tensor about its centre, whose products of inertia change sign in a mirror image, so an S
/// reshaped into a Z is another body. Two solids with the same print (to the modelling tolerance) are taken for one body
/// in two results; a body that moved or changed shape has another. What it still can't see: a change that keeps all of
/// these (a feature moved within a body so that its mass stays balanced the same way, say, or two solids alike in every
/// way), so two such are one print, and nothing pretends it can tell them apart.
/// </summary>
public sealed record BodyPrint(double Volume, Kerf.Geometry.Point3D Min, Kerf.Geometry.Point3D Max, Kerf.Geometry.Point3D Centre)
{
    /// <summary>How near two prints' numbers must be, in millimetres (and in cubic millimetres, relative to the volume):
    /// the same body worked out again lands within it; anything a maker moves or resizes doesn't.</summary>
    public const double Tolerance = 1e-6;

    /// <summary>How many faces and edges it has.</summary>
    public (int Faces, int Edges) Counts { get; init; }

    /// <summary>Whether Kerf can't bound it (a damaged face, C32): its <see cref="Min"/> and <see cref="Max"/> are then
    /// naught, not figures, and it is told from another by the rest of its print alone.</summary>
    public bool Unbounded { get; init; }

    /// <summary>A solid's inertia tensor about its centre of mass (Ixx, Iyy, Izz, Ixy, Ixz, Iyz); all naught for anything else.</summary>
    public (double Xx, double Yy, double Zz, double Xy, double Xz, double Yz) Inertia { get; init; }

    public static BodyPrint Of(Shape solid)
    {
        // An empty shape (a sketch of points alone has no faces) has no bounds, centre or volume: all at the origin, so
        // two empty ones are alike, and can't be told apart, as is true.
        // Read through the box seam (C32): a box Kerf can't give (±1e100) is no figure, so it isn't compared; two damaged
        // bodies alike in nothing but that would otherwise be taken for one.
        var boxed = Boxes.Of(solid);
        if (boxed.TryGet(out var bounds) && bounds.IsEmpty)
        {
            return new BodyPrint(0, default, default, default);
        }

        // A solid's centre of mass; a sketch's, a curve's or points' (which Kerf has no centre of mass for), its bounds' middle.
        var unbounded = !boxed.IsKnown;
        var (min, max) = unbounded ? (default, default) : (bounds.Minimum, bounds.Maximum);
        var isSolid = solid.Type == ShapeKind.Solid || solid.Solids().Count > 0; // a solid, or a compound of solids
        var counts = (solid.Faces().Count, solid.Edges().Count);
        if (!isSolid)
        {
            return new BodyPrint(0, min, max, new Kerf.Geometry.Point3D((min.X + max.X) / 2, (min.Y + max.Y) / 2, (min.Z + max.Z) / 2)) { Counts = counts, Unbounded = unbounded };
        }

        try
        {
            var m = solid.MatrixOfInertia;
            return new BodyPrint(solid.Volume, min, max, solid.Center()) { Counts = counts, Unbounded = unbounded, Inertia = (m[0][0], m[1][1], m[2][2], m[0][1], m[0][2], m[1][2]) };
        }
        catch (ModelingException e) when (e.Error.Code == MeasurementDiagnostics.AccuracyUnconfirmed)
        {
            // Kerf couldn't confirm the centre or the inertia to its precision for these (1e-9: NIST's CTC-02, whose volume
            // alone it confirms to 1e-10), and the throw took down every surface that lists bodies (the view, Check fit, the
            // print checks, an export) for a solid shown rightly everywhere else. A print is never shown, only compared with
            // another worked out the same way, so it needs the same figures each time, not confirmed ones: Kerf's fixed rule
            // gives them, all from one measure, for the same body in every result alike.
            var rough = solid.Measure(Dimension.Volume, new MassOptions { Tolerance = 0 }).Value;
            var m = new double[9];
            rough.Inertia.CopyTo(m);
            return new BodyPrint(rough.Mass, min, max, rough.CenterOfMass) { Counts = counts, Unbounded = unbounded, Inertia = (m[0], m[4], m[8], m[1], m[2], m[5]) };
        }
    }

    public bool Matches(BodyPrint other)
    {
        if (Unbounded != other.Unbounded)
        {
            return false;
        }

        // An unbounded body's scale from its volume, as its box is no figure.
        var scale = Unbounded ? Math.Max(1, Math.Cbrt(Math.Max(Math.Abs(Volume), Math.Abs(other.Volume))))
            : Math.Max(1, Math.Max(Max.DistanceTo(Min), other.Max.DistanceTo(other.Min)));
        bool Near(Kerf.Geometry.Point3D a, Kerf.Geometry.Point3D b) => a.DistanceTo(b) <= Tolerance * scale;
        double[] mine = [Inertia.Xx, Inertia.Yy, Inertia.Zz, Inertia.Xy, Inertia.Xz, Inertia.Yz];
        double[] theirs = [other.Inertia.Xx, other.Inertia.Yy, other.Inertia.Zz, other.Inertia.Xy, other.Inertia.Xz, other.Inertia.Yz];
        var size = Math.Max(1, mine.Concat(theirs).Max(Math.Abs));
        return Math.Abs(Volume - other.Volume) <= Tolerance * Math.Max(1, Math.Abs(Volume)) && Near(Min, other.Min) && Near(Max, other.Max) &&
               Near(Centre, other.Centre) && Counts == other.Counts && mine.Zip(theirs).All(p => Math.Abs(p.First - p.Second) <= Tolerance * size);
    }
}
