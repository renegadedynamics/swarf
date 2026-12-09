using Kerf.Meshing;
using System.Numerics;
using Kerf.Modeling;
using Xunit;
using Kerf.Geometry;
using Kerf.Topology;

namespace Kerf.Swarf.Scene.Tests;

/// <summary>Picking on the CPU (C18): the tree is right, and the top pick is what a click there means.</summary>
public sealed class PickTests
{
    // A box from (-15, -10, -5) to (15, 10, 5), and a tolerance of 0.5 mm wherever along the ray.
    private static readonly SceneModel Box = new([SceneItem.FromShape("box", new Box(30, 20, 10))]);
    private static readonly PickTolerance HalfMm = new(0.5f, 0);

    private static Ray Down(float x, float y) => new(new Vector3(x, y, 50), -Vector3.UnitZ);

    private static Bounds BoundsOf(SceneModel scene, ElementRef e) => scene.Find(e.Item)!.BoundsOf(e.Kind, e.Index);

    [Fact]
    public void The_tree_finds_the_nearest_triangle_as_testing_every_one_does()
    {
        var item = SceneItem.FromShape("part", SceneItemTests.Filleted(), new MeshOptions { LinearDeflection = 0.005, AngularDeflection = Angle.FromRadians(0.03) });
        Assert.True(item.TriangleCount > 1000);
        var random = new Random(1);
        var hits = 0;
        for (var i = 0; i < 500; i++)
        {
            var origin = new Vector3(random.NextSingle() * 80 - 40, random.NextSingle() * 80 - 40, random.NextSingle() * 80 - 40);
            var target = new Vector3(random.NextSingle() * 30 - 15, random.NextSingle() * 20 - 10, random.NextSingle() * 10 - 5);
            var ray = new Ray(origin, Vector3.Normalize(target - origin));
            var (expected, expectedDistance) = (-1, float.MaxValue);
            for (var t = 0; t < item.TriangleCount; t++)
            {
                var (a, b, c) = item.Tree.Corners(t);
                if (TriangleTree.HitTriangle(ray.Origin, ray.Direction, a, b, c, out var d) && d < expectedDistance)
                {
                    (expected, expectedDistance) = (t, d);
                }
            }

            var hit = item.Tree.Nearest(ray, out var triangle, out var distance);
            Assert.Equal(expected >= 0, hit);
            if (hit)
            {
                hits++;
                // The same triangle, or one at the same distance (a ray through a shared edge).
                Assert.True(triangle == expected || MathF.Abs(distance - expectedDistance) < 1e-4f, $"ray {i}");
            }
        }

        Assert.True(hits > 400);
    }

    [Fact]
    public void A_ray_onto_the_top_picks_the_top_face_where_it_meets_it()
    {
        var pick = Box.Pick(Down(2, 3), HalfMm);
        var top = Assert.NotNull(pick.Top);
        Assert.Equal(ElementKind.Face, top.Element.Kind);
        Assert.Equal(5f, BoundsOf(Box, top.Element).Min.Z, 1e-5f);   // the face at z = 5
        Assert.Equal(new Vector3(2, 3, 5), top.Point);
        Assert.Equal(45f, top.Distance, 1e-4f);
    }

    [Fact]
    public void The_stack_holds_everything_along_the_line_of_sight_nearest_first()
    {
        var pick = Box.Pick(Down(2, 3), HalfMm);
        Assert.Equal(2, pick.Stack.Count); // the top face and the bottom face
        Assert.True(pick.Stack[0].Distance < pick.Stack[1].Distance);
        Assert.True(pick.Stack[0].Visible);
        Assert.False(pick.Stack[1].Visible);
    }

    [Fact]
    public void Missing_everything_picks_nothing()
    {
        var pick = Box.Pick(Down(40, 0), HalfMm);
        Assert.Null(pick.Top);
        Assert.Empty(pick.Stack);
    }

    [Fact]
    public void Near_an_edge_the_edge_wins_over_the_face_and_the_edge_behind_is_hidden()
    {
        // Just inside the top's long edge at y = 10: the top face is crossed, the top edge is 0.2 mm away, and the
        // bottom edge below it is as near the ray but behind the box.
        var pick = Box.Pick(Down(3, 9.8f), HalfMm);
        var top = Assert.NotNull(pick.Top);
        Assert.Equal(ElementKind.Edge, top.Element.Kind);
        var b = BoundsOf(Box, top.Element);
        Assert.Equal((10f, 10f, 5f, 5f), (b.Min.Y, b.Max.Y, b.Min.Z, b.Max.Z));

        var bottom = Assert.Single(pick.Stack, h => h.Element.Kind == ElementKind.Edge && BoundsOf(Box, h.Element).Max.Z == -5);
        Assert.False(bottom.Visible);
    }

    [Fact]
    public void Near_a_corner_the_vertex_wins()
    {
        var pick = Box.Pick(Down(14.8f, 9.8f), HalfMm);
        var top = Assert.NotNull(pick.Top);
        Assert.Equal(ElementKind.Vertex, top.Element.Kind);
        Assert.Equal(new Vector3(15, 10, 5), Box.Find("box")!.Points[top.Element.Index]);
    }

    [Fact]
    public void The_filter_limits_what_is_picked_but_faces_still_hide_what_is_behind_them()
    {
        var faces = Box.Pick(Down(14.8f, 9.8f), HalfMm, ElementKinds.Faces);
        Assert.Equal(ElementKind.Face, faces.Top!.Value.Element.Kind);
        Assert.All(faces.Stack, h => Assert.Equal(ElementKind.Face, h.Element.Kind));

        var edges = Box.Pick(Down(3, 9.8f), HalfMm, ElementKinds.Edges);
        Assert.All(edges.Stack, h => Assert.Equal(ElementKind.Edge, h.Element.Kind));
        Assert.Equal(5f, BoundsOf(Box, edges.Top!.Value.Element).Max.Z);
        Assert.Contains(edges.Stack, h => !h.Visible); // the bottom edge, behind the top face though faces aren't picked
    }

    [Fact]
    public void Hidden_items_are_not_picked()
    {
        var scene = Box.With(SceneItem.FromShape("ball", Placement.At(new Kerf.Geometry.Point3D(0, 0, 20)) * new Sphere(3)));
        Assert.Equal("ball", scene.Pick(Down(0, 0), HalfMm).Top!.Value.Element.Item);
        Assert.Equal("box", scene.Pick(Down(0, 0), HalfMm, include: id => id != "ball").Top!.Value.Element.Item);
    }

    [Fact]
    public void What_is_cut_away_or_peeled_hides_nothing_and_cant_be_picked()
    {
        // A section keeping z <= 0: the ray down meets the top face only where it is cut away, so the bottom face shows.
        var sectioned = Box.Pick(Down(2, 3), HalfMm, keep: (_, p) => p.Z <= 0);
        var top = Assert.NotNull(sectioned.Top);
        Assert.Equal(-5f, BoundsOf(Box, top.Element).Max.Z, 1e-5f);
        Assert.True(top.Visible);

        // The top face peeled: the same.
        var topFace = Box.Pick(Down(2, 3), HalfMm).Top!.Value.Element;
        var peeled = Box.Pick(Down(2, 3), HalfMm, keep: (e, _) => e != topFace);
        Assert.Equal(-5f, BoundsOf(Box, peeled.Top!.Value.Element).Max.Z, 1e-5f);
        Assert.DoesNotContain(peeled.Stack, h => h.Element == topFace);
    }

    [Fact]
    public void The_tolerance_can_grow_with_distance()
    {
        // 0.01 mm per mm along the ray: at 45 mm away, 0.45 mm, so an edge 0.4 mm off is picked and one 0.6 mm off isn't.
        var perDistance = new PickTolerance(0, 0.01f);
        Assert.Equal(ElementKind.Edge, Box.Pick(Down(3, 9.6f), perDistance).Top!.Value.Element.Kind);
        Assert.Equal(ElementKind.Face, Box.Pick(Down(3, 9.4f), perDistance).Top!.Value.Element.Kind);
    }

    [Theory]
    [InlineData(1, 1)]      // over the middle of the segment, 1 off to the side
    [InlineData(-3, 0)]     // beyond its start, in line: its start is nearest
    [InlineData(5, 2)]      // beyond its end, and off to the side: its end is nearest
    public void The_nearest_point_of_a_segment_to_a_ray(float x, float y)
    {
        // The segment from (0, 0, 0) to (2, 0, 0); the ray straight down through (x, y).
        var ray = new Ray(new Vector3(x, y, 10), -Vector3.UnitZ);
        var (t, point, gap) = SceneModel.Closest(ray, Vector3.Zero, new Vector3(2, 0, 0));
        var nearest = new Vector3(Math.Clamp(x, 0, 2), 0, 0);
        Assert.Equal(nearest, point);
        Assert.Equal(10f, t, 1e-5f);
        Assert.Equal(Vector2.Distance(new Vector2(x, y), new Vector2(nearest.X, 0)), gap, 1e-5f);
    }
}
