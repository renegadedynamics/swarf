using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Swarf.Tests;
using Kerf.Topology;
using Xunit;

namespace Kerf.Swarf.Scene.Tests;

/// <summary>
/// The view's tolerances (<see cref="ViewTolerances"/>): Kerf's own, to the bit, wherever Kerf can bound the shape, and
/// its edges' extent where it can't, so a damaged face's whole-space box never meshes the part at an absurd deflection.
/// </summary>
public sealed class ViewTolerancesTests
{
    public static TheoryData<string> Bounded => ["box", "rounded rod", "sphere", "torus turned"];

    private static Shape Make(string name) => name switch
    {
        "box" => new Box(10, 20, 30).Shape,
        "rounded rod" => Rounded(),
        "sphere" => new Sphere(5).Shape,
        _ => new Torus(10, 3).Rotated(Axis3D.XAxis, Angle.FromDegrees(22.5)).Rotated(Axis3D.YAxis, Angle.FromDegrees(22)).Shape,
    };

    private static Shape Rounded()
    {
        Part rod = new Cylinder(10, 20);
        return Operations.Fillet(rod, rod.Edges().Where(e => e.GeometryKind == GeometryKind.Circle), 2).Value.Shape;
    }

    [Theory]
    [MemberData(nameof(Bounded))]
    public void A_shape_Kerf_bounds_is_meshed_at_Kerfs_own_tolerances(string name)
    {
        var shape = Make(name);
        var (tolerances, bounded) = ViewTolerances.For(shape);
        Assert.True(bounded);
        Assert.Equal(MeshOptions.For(shape), tolerances);
        Assert.Equal(shape.Triangulate().TriangleCount, SceneItem.FromShape(name, shape).TriangleCount);
    }

    [Fact]
    public void A_shape_Kerf_cant_bound_is_meshed_by_its_edges_extent_and_said()
    {
        var bowl = DamagedShapes.UnboundedBowl().Shape;
        // Kerf's box of the damaged bowl was the whole space, so its own tolerance was about 3.5e97 mm: the part was six
        // triangles in the view. From Kerf 0.11 (its decision 3036) the box is refused as unknown.
        Assert.Equal("measurement.box-unknown", bowl.Bounds().Error!.Code.Value);
        var (tolerances, bounded) = ViewTolerances.For(bowl);
        Assert.False(bounded);
        // Its edges: the circles of radii 20 and 40 at y = 0 and 60, the top one moved 0.5 along z, and the Bézier side.
        var edges = bowl.AllEdges().Aggregate(BoundingBox.Empty, (b, e) => b.Union(((Shape)e).Bounds().Value));
        Assert.Equal(edges.Diagonal * 0.1 / 100, tolerances.LinearDeflection!.Value);
        Assert.InRange(tolerances.LinearDeflection!.Value, 0.12, 0.14);
        // Six triangles at Kerf's own tolerance; the face without its pcurve meshes coarsely whatever the tolerance (122
        // triangles in all, against 3,090 for the valid bowl).
        Assert.InRange(SceneItem.FromShape("bowl", bowl).TriangleCount, 100, 100_000);
    }

    [Theory]
    [InlineData(1e100)]
    [InlineData(double.PositiveInfinity)]
    public void A_box_out_at_Kerfs_infinite_bounds_nothing(double far)
    {
        Assert.True(ViewTolerances.IsBounded(new BoundingBox(new Point3D(-1, -1, -1), new Point3D(1, 1, 1))));
        Assert.True(ViewTolerances.IsBounded(BoundingBox.Empty));
        Assert.False(ViewTolerances.IsBounded(new BoundingBox(new Point3D(-1, -1, -1), new Point3D(1, far, 1))));
    }

    [Fact]
    public void A_shape_neither_it_nor_its_edges_bounded_isnt_meshed_at_a_guess()
    {
        // A face on the whole of a plane: Kerf's box is open, and it has no edge to take a fineness by, so no fineness is
        // sensible (a micron on a face of unknown size could mesh for ever): refused, saying why.
        var plane = global::Kerf.Construction.ShapeFactory.FromPlane(new Plane3D(new CoordinateSystem(Frame3D.XY))).Value;
        var refused = Assert.Throws<InvalidOperationException>(() => ViewTolerances.For(plane));
        Assert.StartsWith("Kerf can't bound the shape (a damaged face) or say how far its edges reach", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_bodies_Kerf_cant_bound_are_told_apart_by_the_rest_of_their_prints_never_by_equal_boxes()
    {
        var bowl = (Shape)DamagedShapes.UnboundedBowl().Solids().First();
        var moved = bowl.Translated(new Vector3D(50, 0, 0));
        var (a, b, again) = (BodyPrint.Of(bowl), BodyPrint.Of(moved), BodyPrint.Of((Shape)DamagedShapes.UnboundedBowl().Solids().First()));
        Assert.True(a.Unbounded);
        Assert.Equal(default, a.Min); // no figure for its box
        Assert.False(a.Matches(b)); // their boxes are both ±1e100, alike; their centres aren't
        Assert.True(a.Matches(again)); // the same body worked out again is the same body
        Assert.False(a.Matches(BodyPrint.Of(new Box(10, 10, 10).Shape)));
    }

    [Fact]
    public void A_shape_bounded_only_coarsely_is_drawn_by_that_box_and_said_so_and_one_unbounded_by_its_edges()
    {
        // Kerf's own case (its BoxFallbackTests): an offset of a turned line across its apex, whose tight box falls back to
        // its loose one. Drawn by that box, but marked, as its size isn't known exactly (Kerf 0.10.0-offline.19, C32).
        var surface = new OffsetSurface(new RevolutionSurface(new LineCurve3D(new Point3D(0, 0, 0), new Direction3D(1, 0, -1)),
                                                              new Axis3D(new Point3D(0, 0, 0), new Direction3D(0, 0, 1))), 1);
        var face = (Shape)Kerf.Construction.ShapeFactory.FromSurface(surface, (new Interval(-0.5, 0.5), new Interval(-0.5877, 0.4123)), checkResult: false).Value;
        var (_, bounded) = ViewTolerances.For(face);
        Assert.False(bounded);
        Assert.Equal(ViewTolerances.Coarse, ViewTolerances.Said(face));
        Assert.Equal(ViewTolerances.Unbounded, ViewTolerances.Said(DamagedShapes.UnboundedBowl()));
    }
}
