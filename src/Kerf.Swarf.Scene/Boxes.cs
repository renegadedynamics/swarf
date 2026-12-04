// The one place Swarf reads a shape's box from Kerf (C32); a source test (BoxSeamTests) finds any other read. One source
// compiled twice, as neither project may reference the other (C6): into Kerf.Swarf.Scene, internal, and, linked, into
// Kerf.Swarf.Core, public. What lies between the two markers below is also written, as it is, into the C# a graph is
// exported as (C9), as the exported code reads boxes where Swarf does: there, each type is a nested one of the program's,
// its accessibility its default (so the partial declarations below carry it, outside the markers).
using Kerf.Drawing;
using Kerf.Geometry;
using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Topology;

#if SWARF_SCENE
namespace Kerf.Swarf.Scene;

/// <summary>A shape's box as Swarf reads it (C32).</summary>
internal static partial class Boxes;

/// <summary>A box Swarf read: bounded, or unknown.</summary>
internal readonly partial struct Boxed;

// Scene's own refusal, as it mayn't reference Core's (C6): what an unknown box's figure throws here.
internal sealed class Refused(string code, string said, string tryThis = "") : Exception(code + ": " + said)
{
    public string Code { get; } = code;

    public string Said { get; } = said;

    public string Try { get; } = tryThis;
}
#else
namespace Kerf.Swarf.Core.Values;

/// <summary>A shape's box as Swarf reads it (C32).</summary>
public static partial class Boxes;

/// <summary>A box Swarf read: bounded, or unknown.</summary>
public readonly partial struct Boxed;
#endif

// <exported>
/// <summary>
/// A shape's box as Swarf reads it (C32): bounded, or unknown, never a number that isn't one. Kerf gives the whole space
/// (±1e100) or an open box for a face it can't bound (a damaged face, with an edge it can't read, on a surface continued
/// past its range: Kerf's decision 12602), an enclosure, but no size: read as a figure it would make a through hole
/// 3.5e100 long, set a part 1e100 below the bed, or mesh it at 3.5e97 mm. From Kerf 0.10.0-offline.19 (its decision 12701,
/// Swarf's request 66) Kerf says where it held a face only by a coarser enclosure than asked, the whole space or, for the
/// tight box, the face's loose one (<c>measurement.box-fallback</c>): such a box is unknown too, as a box larger than the
/// shape by an amount nobody knows is no size either. Every reader decides what unknown means for it (refuse, say so,
/// measure instead), never a figure; a box's figure read where it is unknown refuses (<see cref="Boxed.Box"/>).
/// </summary>
static partial class Boxes
{
    /// <summary>The code a node's warning, or a refusal, carries where a box is unknown.</summary>
    public const string Code = "swarf.box-unknown";

    /// <summary>What is wrong, of a part: said on its node's value, and wherever a box is needed and can't be read.</summary>
    public const string Words = "Kerf can't bound some of its faces (a damaged face, or one Kerf can't work out everywhere), so its size and where it lies aren't known";

    /// <summary>What to try.</summary>
    public const string TryThis = "Repair the part in the program it came from and bring it in again, or rebuild the step that damaged it.";

    // Each part's boxes, worked out once: keyed by the part itself (a ModelShape, by reference), dropped with it. A bare
    // shape, face or edge (a value whose identity Kerf keeps to itself) is boxed each time it is asked.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ModelShape, Kept> Cache = new();

    private sealed class Kept(ModelShape shape)
    {
        public readonly Lazy<Boxed> Optimal = new(() => Read(shape.AsShape(), optimal: true));
        public readonly Lazy<Boxed> Loose = new(() => Read(shape.AsShape(), optimal: false));
    }

    /// <summary>The shape's tight box (Kerf's optimal one).</summary>
    public static Boxed Of(IShape shape) =>
        shape is ModelShape m ? Cache.GetValue(m, k => new Kept(k)).Optimal.Value : Read(shape.AsShape(), optimal: true);

    /// <summary>The shape's loose box (Kerf's quick one), which holds the shape but may be larger.</summary>
    public static Boxed Loose(IShape shape) =>
        shape is ModelShape m ? Cache.GetValue(m, k => new Kept(k)).Loose.Value : Read(shape.AsShape(), optimal: false);

    /// <summary>Whether a box bounds anything: neither Kerf's whole space nor open on any side.</summary>
    public static bool IsBounded(Kerf.Geometry.BoundingBox box) => box.IsEmpty || !box.IsInfinite && double.IsFinite(box.Diagonal);

    private static Boxed Read(Shape shape, bool optimal)
    {
        if (shape.IsEmpty)
        {
            return new Boxed(Kerf.Geometry.BoundingBox.Empty);
        }

        var (box, fallback) = Kerfs(shape, optimal);
        return fallback is null ? Boxed.From(box) : Boxed.Fallen(fallback);
    }

    /// <summary>
    /// Kerf's box of a shape, and Kerf's warning where it held a face only by a coarser enclosure than asked
    /// (<c>measurement.box-fallback</c>), else null. Read as a result, not by <c>Bounds()</c>, which raises that warning into
    /// whatever capture is open: a part's box is worked out once and kept, so it would land on whichever node or surface
    /// asked first, and nowhere after. As <c>Bounds()</c> does, a shape with nothing to bound but triangles is boxed by them.
    /// </summary>
    public static (Kerf.Geometry.BoundingBox Box, Kerf.Diagnostic? Fallback) Kerfs(Shape shape, bool optimal)
    {
        var read = Kerf.Measurement.MeasureOperations.CheckedBoundingBox(shape, optimal);
        var fallback = read.Diagnostics.FirstOrDefault(d => d.Code == Kerf.Measurement.MeasureOperations.BoxFallback);
        var box = read.Value;
        return (box.IsEmpty ? Kerf.Measurement.MeasureOperations.BoundingBox(shape, false, true) : box, fallback);
    }
}

/// <summary>A box Swarf read (<see cref="Boxes"/>): bounded, or unknown. Its <see cref="Box"/> refuses where it is unknown,
/// so a reader that takes it as a figure refuses too.</summary>
readonly partial struct Boxed
{
    private readonly Kerf.Geometry.BoundingBox _box;

    public Boxed(Kerf.Geometry.BoundingBox box) => (_box, IsKnown, Fallback) = (box, true, null);

    private Boxed(Kerf.Diagnostic fallback) => (_box, IsKnown, Fallback) = (default, false, fallback);

    /// <summary>A box that isn't known.</summary>
    public static Boxed Unknown => default;

    /// <summary>A box that isn't known because Kerf said it held a face only by a coarser enclosure than asked.</summary>
    public static Boxed Fallen(Kerf.Diagnostic fallback) => new(fallback);

    /// <summary>Kerf's own warning where it said why the box isn't known (<c>measurement.box-fallback</c>, naming the faces),
    /// else null: Kerf says nothing where a face reaches the whole space by its geometry.</summary>
    public Kerf.Diagnostic? Fallback { get; }

    public static Boxed From(Kerf.Geometry.BoundingBox box) => Boxes.IsBounded(box) ? new Boxed(box) : Unknown;

    /// <summary>Whether the box is known: false where Kerf can't bound the shape.</summary>
    public bool IsKnown { get; }

    /// <summary>The box; where it is unknown, a refusal in Swarf's words (<see cref="Boxes.Code"/>).</summary>
    public Kerf.Geometry.BoundingBox Box => IsKnown ? _box : throw new Refused(Boxes.Code, Boxes.Words + ".", Boxes.TryThis);

    /// <summary>The box where it is known, else null: for a reader that holds an unknown box as none, saying so.</summary>
    public Kerf.Geometry.BoundingBox? Known => IsKnown ? _box : null;

    /// <summary>The box, where it is known.</summary>
    public bool TryGet(out Kerf.Geometry.BoundingBox box)
    {
        box = _box;
        return IsKnown;
    }
}
// </exported>

static partial class Boxes
{
    // Kerf's figures for a view's mesh (MeshTolerances.For: 0.1% of the box's diagonal, 0.2 radians), kept to the bit.
    private const double Deviation = 0.1;
    private const double Angular = 0.2;
    private const double Sizeless = 1e-3;

    /// <summary>
    /// The tolerances to mesh a shape at for viewing (the view, Show, the pictures' fineness), and whether its box is known.
    /// Kerf's own (<see cref="MeshTolerances.For"/>), to the bit, wherever the box is; where it isn't, a thousandth of its
    /// edges' extent, which bounds where its faces meet but not the faces themselves (a face may bulge past it): a fineness
    /// for drawing, never a size. Throws where the edges' extent is unknown or has no size, as no fineness would then be
    /// sensible, and a mesh at a guessed one (a micron on a face of unknown size) could run for ever.
    /// </summary>
    public static (MeshTolerances Tolerances, bool Known) ViewTolerances(IShape shape)
    {
        var s = shape.AsShape();
        if (s.IsEmpty)
        {
            return (new MeshTolerances(Sizeless, Angular), true);
        }

        if (Of(shape).TryGet(out var box))
        {
            return (Fineness(box.Diagonal), true);
        }

        var edges = s.AllEdges().Aggregate(BoundingBox.Empty, (b, e) => b.Union(Kerfs((Shape)e, optimal: true).Box));
        if (edges.IsEmpty || !IsBounded(edges) || edges.Diagonal <= Constants.Tolerance)
        {
            throw new InvalidOperationException("Kerf can't bound the shape (a damaged face) or say how far its edges reach, so it can't be meshed to be drawn.");
        }

        return (Fineness(edges.Diagonal), false);
    }

    /// <summary>The shape's mesh for viewing, at <see cref="ViewTolerances"/>.</summary>
    public static Kerf.Modeling.ShapeMesh Triangulated(IShape shape) => shape.Triangulate(ViewTolerances(shape).Tolerances);

    /// <summary>
    /// The mesh options for a picture of a shape (Kerf's renderer's own, a thousandth of its loose box's size), and whether
    /// its box is known; where it isn't, as fine as the view would mesh it (<see cref="ViewTolerances"/>), to be said.
    /// </summary>
    public static (MeshOptions Options, bool Known) PictureOptions(IShape shape)
    {
        if (Loose(shape).IsKnown)
        {
            return (Renderer.DefaultMeshOptions(shape.AsShape()), true);
        }

        var (view, _) = ViewTolerances(shape);
        return (new MeshOptions { LinearDeflection = view.Linear, AngularDeflection = 0.3 }, false);
    }

    private static MeshTolerances Fineness(double diagonal) => new(diagonal > Constants.Tolerance ? diagonal * Deviation / 100 : Sizeless, Angular);
}
