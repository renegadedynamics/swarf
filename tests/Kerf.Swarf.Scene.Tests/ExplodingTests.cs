using System.Numerics;
using Kerf.Geometry;
using Kerf.Modeling;
using Xunit;
using Kerf.Topology;

namespace Kerf.Swarf.Scene.Tests;

/// <summary>Exploded views (docs/picking-and-seeing.md, part 3): bodies drawn apart, and picked where they're drawn,
/// still as their own elements (C17).</summary>
public sealed class ExplodingTests
{
    private static SceneItem Cube(string id, double x, double y = 0, double z = 0, double size = 10) =>
        SceneItem.FromShape(id, Placement.At(new Point3D(x, y, z)) * new Box(size, size, size));

    [Fact]
    public void Bodies_move_straight_out_from_the_middle_by_the_largest_bodys_size_at_one()
    {
        IReadOnlyList<SceneItem> bodies = [Cube("left", -20), Cube("right", 20), Cube("middle", 0)];
        var offsets = Exploding.Offsets(bodies, 1);
        var size = bodies[0].Bounds.Diagonal;

        AssertNear(new Vector3(-size, 0, 0), offsets["left"]);
        AssertNear(new Vector3(size, 0, 0), offsets["right"]);
        AssertNear(new Vector3(0, 0, size), offsets["middle"]); // at the middle: up

        var half = Exploding.Offsets(bodies, 0.5f);
        AssertNear(new Vector3(-size / 2, 0, 0), half["left"]);
        Assert.Empty(Exploding.Offsets(bodies, 0));
        Assert.Empty(Exploding.Offsets([Cube("alone", 5)], 1)); // one body: nothing to move apart
    }

    [Fact]
    public void Bodies_all_at_the_middle_spread_round_a_ring_far_enough_not_to_meet()
    {
        IReadOnlyList<SceneItem> bodies = [Cube("a", 0, size: 10), Cube("b", 0, size: 6), Cube("c", 0, size: 8)];
        var offsets = Exploding.Offsets(bodies, 1);

        Assert.All(offsets.Values, o => Assert.Equal(0, o.Z, 3)); // a ring in the XY plane
        var moved = bodies.Select(b => b.Bounds.Moved(offsets[b.Id])).ToList();
        for (var i = 0; i < moved.Count; i++)
        {
            for (var j = i + 1; j < moved.Count; j++)
            {
                Assert.False(Overlap(moved[i], moved[j]), $"{bodies[i].Id} and {bodies[j].Id} still meet");
            }
        }
    }

    [Fact]
    public void A_moved_body_is_picked_where_its_drawn_as_its_own_face()
    {
        var item = Cube("cube", 0);
        var scene = new SceneModel([item], new Dictionary<string, Vector3> { ["cube"] = new(0, 0, 100) });
        Assert.True(scene.Moved);
        Assert.Equal(105, scene.Bounds.Max.Z, 3);

        var ray = new Ray(new Vector3(0, 0, 200), -Vector3.UnitZ);
        var hit = Assert.NotNull(scene.Pick(ray, new PickTolerance(0.5f, 0)).Top);
        var unmoved = new SceneModel([item]).Pick(ray, new PickTolerance(0.5f, 0)).Top!.Value;
        Assert.Equal(unmoved.Element, hit.Element); // the same face of the same item
        Assert.Equal(105, hit.Point.Z, 3);          // where it's drawn
        Assert.Equal(95, hit.Distance, 3);

        // Nothing left where it was: looking down from between, the ray only meets where the cube was.
        Assert.Null(scene.Pick(new Ray(new Vector3(0, 0, 50), -Vector3.UnitZ), new PickTolerance(0.5f, 0)).Top);
        var bounds = scene.BoundsOf([hit.Element]);
        Assert.Equal(105, bounds.Max.Z, 3);
    }

    private static bool Overlap(Bounds a, Bounds b) =>
        a.Min.X < b.Max.X && b.Min.X < a.Max.X && a.Min.Y < b.Max.Y && b.Min.Y < a.Max.Y && a.Min.Z < b.Max.Z && b.Min.Z < a.Max.Z;

    private static void AssertNear(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) < 1e-3f, $"Expected {expected}, got {actual}.");
    }
}
