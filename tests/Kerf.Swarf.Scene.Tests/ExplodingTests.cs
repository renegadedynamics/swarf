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
    public void Bodies_that_are_one_part_go_out_as_one_clear_of_the_rest_by_all_of_them()
    {
        // A hinge of two shapes held to a plate, one well above the other, and a door held to the hinge.
        var plate = Block("plate", new(0, 0, 0), 40, 40, 4);
        IReadOnlyList<SceneItem> bodies = [plate, Block("hinge/low", new(0, 0, 4), 6, 6, 4), Block("hinge/high", new(0, 0, 30), 6, 6, 4), Block("door", new(0, 0, 34), 20, 20, 4)];
        var holds = new Dictionary<string, Hold> { ["hinge"] = new("plate", Goes.OffAFace, Vector3.UnitZ, new(0, 0, 2)), ["door"] = new("hinge", Goes.OffAFace, Vector3.UnitZ, new(0, 0, 32)) };
        var offsets = Exploding.Along(bodies, 1, holds, "plate", new Dictionary<string, string> { ["hinge/low"] = "hinge", ["hinge/high"] = "hinge" });
        Assert.Equal(offsets["hinge/low"], offsets["hinge/high"]);
        Assert.True(offsets["hinge/low"].Z > 1 && offsets["door"].Z > offsets["hinge/low"].Z);
        Assert.False(offsets.ContainsKey("hinge"));
        Assert.False(Overlap(bodies[2].Bounds.Moved(offsets["hinge/high"]), bodies[3].Bounds.Moved(offsets["door"])));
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

    // ----- Along an assembly's joints

    private static readonly Vector3 X = Vector3.UnitX, Z = Vector3.UnitZ;

    private static SceneItem Block(string id, Vector3 at, float x, float y, float z) => SceneItem.FromShape(id, Placement.At(new Point3D(at.X, at.Y, at.Z)) * new Box(x, y, z));

    private static Dictionary<string, Hold> Held(params (string Id, string By, Goes Goes, Vector3 Way, Vector3 At)[] holds) =>
        holds.ToDictionary(h => h.Id, h => new Hold(h.By, h.Goes, h.Way, h.At));

    private static void Clear(IReadOnlyList<SceneItem> bodies, IReadOnlyDictionary<string, Vector3> offsets)
    {
        var moved = bodies.Select(b => b.Bounds.Moved(offsets[b.Id])).ToList();
        for (var i = 0; i < moved.Count; i++)
        {
            for (var j = i + 1; j < moved.Count; j++)
            {
                Assert.False(Overlap(moved[i].Inflated(-0.01f), moved[j].Inflated(-0.01f)), $"{bodies[i].Id} and {bodies[j].Id} land on each other");
            }
        }

    }

    [Fact]
    public void Parts_stacked_on_one_axis_keep_their_order_and_those_under_go_the_other_way()
    {
        // A plate, a washer and a nut, all held to the plate itself, listed in no order; and a foot under it.
        var up = new Vector3(0, 0, 5);
        IReadOnlyList<SceneItem> bodies = [Block("nut", new(0, 0, 11), 12, 12, 6), Block("plate", default, 60, 40, 10), Block("foot", new(0, 0, -9), 14, 14, 8), Block("washer", new(0, 0, 6.5f), 16, 16, 3)];
        var holds = Held(("nut", "plate", Goes.EitherWay, Z, up), ("washer", "plate", Goes.EitherWay, Z, up), ("foot", "plate", Goes.EitherWay, Z, -up));
        var offsets = Exploding.Along(bodies, 1, holds, "plate");
        Clear(bodies, offsets);
        Assert.Equal(Vector3.Zero, offsets["plate"]);
        Assert.All(offsets.Values, o => AssertNear(new(0, 0, o.Z), o));
        Assert.True(offsets["washer"].Z > 0 && offsets["nut"].Z > offsets["washer"].Z && offsets["foot"].Z < 0, string.Join(", ", offsets));

        var half = Exploding.Along(bodies, 0.5f, holds, "plate");
        Assert.All(offsets, o => AssertNear(o.Value / 2, half[o.Key]));
        Assert.Empty(Exploding.Along(bodies, 0, holds, "plate"));
        Assert.Empty(Exploding.Along([], 1, holds, null));
        Assert.Empty(Exploding.Along([bodies[0]], 1, holds, null));
    }

    [Fact]
    public void What_hangs_from_a_part_goes_with_it_and_bolts_side_by_side_go_out_level()
    {
        IReadOnlyList<SceneItem> bodies = [Block("box", default, 60, 40, 10), Block("lid", new(0, 0, 6), 60, 40, 2), Block("knob", new(20, 0, 9), 4, 4, 4), Block("b1", new(-20, 0, 7), 5, 5, 10), Block("b2", new(-15, 0, 7), 5, 5, 10)];
        var holds = Held(("lid", "box", Goes.EitherWay, X, default), ("knob", "lid", Goes.OffAFace, Z, new(20, 0, 7)), ("b1", "lid", Goes.OffAFace, Z, new(-20, 0, 7.5f)), ("b2", "lid", Goes.OffAFace, Z, new(-15, 0, 7.5f)));
        var offsets = Exploding.Along(bodies, 1, holds, "box");
        Clear(bodies, offsets);
        Assert.Equal(0, offsets["lid"].Z);
        Assert.True(offsets["lid"].X > 60);
        Assert.Equal(offsets["lid"].X, offsets["knob"].X);
        Assert.Equal(offsets["b1"], offsets["b2"]);
    }

    [Fact]
    public void Which_way_a_part_goes_is_off_its_face_or_to_its_own_side()
    {
        var plate = Block("plate", default, 60, 40, 30);
        Vector3 Way(Hold hold, Vector3 at) => Vector3.Normalize(Exploding.Along([plate, Block("part", at, 4, 4, 4)], 1, new Dictionary<string, Hold> { ["part"] = hold }, "plate")["part"]);
        // On the floor of a pocket, below the middle of what holds it: up, off the floor, not down through it.
        AssertNear(Z, Way(new("plate", Goes.OffAFace, Z, new(0, 0, -10)), new(0, 0, -8)));
        // Flush, its middle at the joint: whichever side of the part it is on.
        AssertNear(-X, Way(new("plate", Goes.OffAFace, X, new(-28, 0, 0)), new(-28, 0, 0)));
        AssertNear(-X, Way(new("plate", Goes.EitherWay, X, default), new(-28, 0, 0)));
        AssertNear(X, Way(new("plate", Goes.ThatWay, X, default), new(-28, 0, 0)));
        AssertNear(Z, Way(new("plate", Goes.EitherWay, Z, default), default));
        AssertNear(Vector3.Normalize(new(1, 0, 1)), Way(new("plate", Goes.FromThePoint, Z, new(20, 0, 10)), new(25, 0, 15)));
        AssertNear(Z, Way(new("plate", Goes.FromThePoint, Z, default), default));
    }

    [Fact]
    public void Whatever_the_joints_none_lands_on_another_and_each_goes_only_along_its_own()
    {
        for (var seed = 0; seed < 60; seed++)
        {
            var random = new Random(seed);
            float At(float reach) => (float)(random.NextDouble() * 2 - 1) * reach;
            var count = random.Next(2, 25);
            var bodies = Enumerable.Range(0, count).Select(i => Block($"p{i}", new(At(40), At(40), At(40)), 1 + MathF.Abs(At(30)), 1 + MathF.Abs(At(30)), 1 + MathF.Abs(At(30)))).ToList();
            var holds = new Dictionary<string, Hold>();
            for (var i = 1; i < count; i++)
            {
                if (random.Next(5) > 0)
                {
                    var way = random.Next(2) == 0 ? new[] { X, Vector3.UnitY, Z }[random.Next(3)] : Vector3.Normalize(new(At(1), At(1), At(1) + 0.01f));
                    holds[$"p{i}"] = new($"p{random.Next(i)}", (Goes)random.Next(4), way, new(At(40), At(40), At(40)));
                }
            }

            // Listed in another order, so nothing leans on a part coming after what holds it.
            var listed = bodies.OrderBy(_ => random.Next()).ToList();
            var offsets = Exploding.Along(listed, 1, holds, random.Next(3) == 0 ? null : "p0");
            Clear(listed, offsets);
            Assert.Equal(count, offsets.Count);
            Assert.Contains(Vector3.Zero, offsets.Values);
            foreach (var (part, hold) in holds.Where(h => h.Value.Goes != Goes.FromThePoint))
            {
                var by = offsets[part] - offsets[hold.By];
                Assert.True(Vector3.Cross(by, hold.Way).Length() < 1e-3f * by.Length(), $"seed {seed}: {part} went {by}, not along {hold.Way}");
            }
        }
    }

    private static bool Overlap(Bounds a, Bounds b) =>
        a.Min.X < b.Max.X && b.Min.X < a.Max.X && a.Min.Y < b.Max.Y && b.Min.Y < a.Max.Y && a.Min.Z < b.Max.Z && b.Min.Z < a.Max.Z;

    private static void AssertNear(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) < 1e-3f, $"Expected {expected}, got {actual}.");
    }
}
