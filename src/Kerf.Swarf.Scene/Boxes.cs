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

    /// <summary>What is wrong, of a part whose box isn't finite (the whole space, or open): said on its node's value, and
    /// wherever even an enclosure is needed and can't be had. What is known: nothing of where it reaches.</summary>
    public const string Words = "Kerf can't bound this part (its box isn't finite), so its size and where it lies aren't known";

    /// <summary>What is wrong, of a part Kerf bounds only by a box larger than it (its tight box fell back to a coarser
    /// one): it lies within that box, but how far within isn't known.</summary>
    public const string CoarseWords = "Kerf can bound this part only by a box larger than it by an amount it doesn't know, so its size and where it lies aren't known";

    /// <summary>What is wrong, of a part whose box Kerf refused to work out (a failure Kerf marks as its own refusal, thrown
    /// where it was asked for the box): nothing of where it reaches is known.</summary>
    public const string RefusedWords = "Kerf refused to work out this part's box, so its size and where it lies aren't known";

    /// <summary>Why a figure of a part Kerf can't bound (a volume, an area) isn't confirmed.</summary>
    public const string Unconfirmed = "Kerf can't bound this part";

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

    /// <summary>
    /// A box that holds the shape, perhaps larger than it: for a reader that needs only that (how far is far enough, a
    /// through hole's reach, a cutter's length), never its size or where it lies, which are <see cref="Of"/>. Kerf's loose
    /// box, so a part whose tight box alone fell back still has one; unknown only where even that isn't finite.
    /// </summary>
    public static Boxed Enclosure(IShape shape) => Loose(shape);

    /// <summary>Whether a box bounds anything: neither Kerf's whole space nor open on any side.</summary>
    public static bool IsBounded(Kerf.Geometry.BoundingBox box) => box.IsEmpty || !box.IsInfinite && double.IsFinite(box.Diagonal);

    private static Boxed Read(Shape shape, bool optimal)
    {
        if (shape.IsEmpty)
        {
            return new Boxed(Kerf.Geometry.BoundingBox.Empty);
        }

        Kerf.Geometry.ShapeBox box;
        try
        {
            box = Kerfs(shape, optimal);
        }
        catch (System.Exception e) when (Refuses(e))
        {
            // Kerf refused the box, and marked the refusal as its own: an unknown box, which every reader already says in
            // its own words (C32), never a fault in Swarf at whichever reader asked first. A bug in Kerf, or anything Kerf
            // doesn't mark, goes on as thrown, to be said as whose it is.
            return Boxed.Refusal(Kerf.Diagnostic.FromException(e));
        }

        // From Kerf 0.10.0-offline.22 (its decision 5051) Kerf says itself whether the box is known: an enclosure is a finite box
        // that holds the shape but may be larger (Swarf's coarse box), and an unknown one has no finite box; either has its
        // reason (measurement.box-fallback).
        return box.Kind == Kerf.Geometry.ShapeBoxKind.Known ? Boxed.From(box.Box) : Boxed.Fallen(box.Reason!, coarse: box.Kind == Kerf.Geometry.ShapeBoxKind.Enclosure);
    }

    /// <summary>Whether an exception from Kerf's box is Kerf's own refusal by Kerf's marks: its failure
    /// (<c>Diagnostic.IsKernelFailure</c>: from Kerf 0.10.0-offline.21 an approximation it wouldn't keep unwatched among
    /// them) or one of its argument errors, and not of a bug's kind by Kerf's own verdict (<c>IsKernelBug</c>). Told by the
    /// exception alone, so the same in every build.</summary>
    public static bool Refuses(System.Exception e) =>
        e is not System.OperationCanceledException && (Kerf.Diagnostic.IsKernelFailure(e) || Kerf.Diagnostic.IsKernelArgumentError(e)) &&
        !Kerf.Diagnostic.IsKernelBug(e);

    /// <summary>
    /// Kerf's box of a shape as Kerf knows it (from Kerf 0.10.0-offline.22, its decision 5051): known, an enclosure where it
    /// held a face only by a coarser box than asked, or unknown, with the reason (<c>measurement.box-fallback</c>). Read as a
    /// value, not by <c>Bounds()</c>, which raises that warning into whatever capture is open: a part's box is worked out once
    /// and kept, so it would land on whichever node or surface asked first, and nowhere after. A mesh's face is boxed by its
    /// triangles (from Kerf 0.10.0-offline.19).
    /// </summary>
    public static Kerf.Geometry.ShapeBox Kerfs(Shape shape, bool optimal)
    {
        var read = Kerf.Measurement.MeasureOperations.CheckedBoundingBox(shape, optimal);
        // <not-exported>
#if !SWARF_SCENE
        // A test's throw at the box read (KerfSeam.Throwing("box", …)), or a failure planted there, as Kerf would throw it
        // here: so each catch that reads a box is shown to say Kerf's refusal, Kerf's bug and Swarf's own each as what it is.
        read = KerfSeam.Planted("box", Kerf.Result<Kerf.Geometry.ShapeBox>.Success(read)).Value;
#endif
        // </not-exported>
        return read;
    }
}

/// <summary>A box Swarf read (<see cref="Boxes"/>): bounded, or unknown. Its <see cref="Box"/> refuses where it is unknown,
/// so a reader that takes it as a figure refuses too.</summary>
readonly partial struct Boxed
{
    private readonly Kerf.Geometry.BoundingBox _box;

    // Whether an unknown box is only coarser than asked (finite, holding the shape), not the whole space or open.
    private readonly bool _coarse;

    public Boxed(Kerf.Geometry.BoundingBox box) => (_box, IsKnown, Fallback, _coarse, IsRefused) = (box, true, null, false, false);

    private Boxed(Kerf.Diagnostic fallback, bool coarse, bool refused) =>
        (_box, IsKnown, Fallback, _coarse, IsRefused) = (default, false, fallback, coarse, refused);

    /// <summary>A box that isn't known: not finite.</summary>
    public static Boxed Unknown => default;

    /// <summary>A box that isn't known because Kerf said it held a face only by a coarser enclosure than asked:
    /// <paramref name="coarse"/> where that is finite (the face's loose box), else the whole space.</summary>
    public static Boxed Fallen(Kerf.Diagnostic fallback, bool coarse) => new(fallback, coarse, refused: false);

    /// <summary>A box that isn't known because Kerf refused to work it out (<see cref="Boxes.Refuses"/>):
    /// <paramref name="refusal"/>, Kerf's own words of it.</summary>
    public static Boxed Refusal(Kerf.Diagnostic refusal) => new(refusal, coarse: false, refused: true);

    /// <summary>Whether it is unknown because Kerf refused to work it out, rather than giving a box that isn't one.</summary>
    public bool IsRefused { get; }

    /// <summary>Where it is unknown, what is wrong in Swarf's words, saying what is known (<see cref="Boxes.Words"/>,
    /// <see cref="Boxes.CoarseWords"/> where Kerf bounds it only coarsely, or <see cref="Boxes.RefusedWords"/> where Kerf
    /// refused it); empty where it is known.</summary>
    public string Words => IsKnown ? "" : IsRefused ? Boxes.RefusedWords : _coarse ? Boxes.CoarseWords : Boxes.Words;

    /// <summary>Where it is unknown, <see cref="Words"/> as a sentence, and Kerf's own reason where it gave one: its warning's
    /// words where its box fell back, and only its code where it refused, as a refusal's words may be an exception's own
    /// text, which is never a message (D17; Kerf's words stay in <see cref="Fallback"/> for a detail). Empty where it is
    /// known.</summary>
    public string Said => IsKnown ? "" : Words + "." + (Fallback is { } kerf ? IsRefused ? $" (Kerf: {kerf.Code.Value})" : " Kerf: " + kerf.Message : "");

    /// <summary>Kerf's own words where it said why the box isn't known (its warning <c>measurement.box-fallback</c>, naming
    /// the faces, or its refusal, <see cref="IsRefused"/>), else null: Kerf says nothing where a face reaches the whole space
    /// by its geometry.</summary>
    public Kerf.Diagnostic? Fallback { get; }

    public static Boxed From(Kerf.Geometry.BoundingBox box) => Boxes.IsBounded(box) ? new Boxed(box) : Unknown;

    /// <summary>Whether the box is known: false where Kerf can't bound the shape.</summary>
    public bool IsKnown { get; }

    /// <summary>The box; where it is unknown, a refusal in Swarf's words (<see cref="Boxes.Code"/>).</summary>
    public Kerf.Geometry.BoundingBox Box => IsKnown ? _box : throw new Refused(Boxes.Code, Said, Boxes.TryThis);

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
    /// The tolerances to mesh a shape at for viewing (the view, Show, the pictures' fineness), and whether its tight box is
    /// known (false, to be said, wherever its size isn't, even where it is meshed by a coarser box). Kerf's own (<see cref="MeshTolerances.For"/>), to the bit, wherever the tight box is; where only a coarser
    /// one is (<see cref="Enclosure"/>), a thousandth of that; where neither is, a thousandth of its edges' extent, which bounds where its faces meet but not the faces themselves (a face may bulge past it): a fineness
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

        // A tight box that fell back to a coarser one: a thousandth of that enclosure is a fineness to draw at, as any box
        // that holds the shape is (Kerf's own is a thousandth of its tight box). Not known all the same: its size isn't, so
        // the view and Show still mark it (ViewTolerances.Said).
        if (Enclosure(shape).TryGet(out var enclosure))
        {
            return (Fineness(enclosure.Diagonal), false);
        }

        // An edge whose box Kerf refused (Refuses) leaves the extent unknown, as an edge reaching the whole space does.
        var edges = BoundingBox.Empty;
        var refused = false;
        foreach (var e in s.AllEdges())
        {
            try
            {
                // An edge Kerf holds only by a coarser box still bounds where the faces meet, as its box did before
                // Kerf 0.10.0-offline.22 said so; one with no finite box leaves the extent unknown.
                if (Kerfs((Shape)e, optimal: true).TryGetEnclosure(out var held))
                {
                    edges = edges.Union(held);
                }
                else
                {
                    refused = true;
                }
            }
            catch (Exception x) when (Refuses(x))
            {
                refused = true;
            }
        }

        if (refused || edges.IsEmpty || !IsBounded(edges) || edges.Diagonal <= Constants.Tolerance)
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
            // Kerf's own, which from Kerf 0.10.0-offline.22 is a result: a known box always gives the options.
            return (Renderer.DefaultMeshOptions(shape.AsShape()).Value, true);
        }

        var (view, _) = ViewTolerances(shape);
        return (new MeshOptions { LinearDeflection = view.Linear, AngularDeflection = 0.3 }, false);
    }

    private static MeshTolerances Fineness(double diagonal) => new(diagonal > Constants.Tolerance ? diagonal * Deviation / 100 : Sizeless, Angular);
}
