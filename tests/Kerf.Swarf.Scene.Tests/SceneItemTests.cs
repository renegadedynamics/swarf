using System.Numerics;
using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Topology;
using Xunit;
using static Kerf.Modeling.Operations;

namespace Kerf.Swarf.Scene.Tests;

/// <summary>A scene item keeps Kerf's numbering (C17), so an index picked is the index of Kerf's subshape.</summary>
public sealed class SceneItemTests
{
    /// <summary>A box with its top edges filleted: planes, cylinders and edges of both kinds.</summary>
    internal static Part Filleted()
    {
        Part box = new Box(30, 20, 10);
        return Fillet(box, box.Edges().GroupBy(Axis3D.ZAxis).Last(), 2).Value;
    }

    private static void Near(Bounds actual, BoundingBox expected, double tolerance)
    {
        Assert.InRange(actual.Min.X, expected.Minimum.X - tolerance, expected.Minimum.X + tolerance);
        Assert.InRange(actual.Min.Y, expected.Minimum.Y - tolerance, expected.Minimum.Y + tolerance);
        Assert.InRange(actual.Min.Z, expected.Minimum.Z - tolerance, expected.Minimum.Z + tolerance);
        Assert.InRange(actual.Max.X, expected.Maximum.X - tolerance, expected.Maximum.X + tolerance);
        Assert.InRange(actual.Max.Y, expected.Maximum.Y - tolerance, expected.Maximum.Y + tolerance);
        Assert.InRange(actual.Max.Z, expected.Maximum.Z - tolerance, expected.Maximum.Z + tolerance);
    }

    [Fact]
    public void A_box_has_six_faces_twelve_edges_and_eight_vertices()
    {
        var item = SceneItem.FromShape("box", new Box(30, 20, 10));
        Assert.Equal((6, 12, 8), (item.FaceCount, item.EdgeCount, item.VertexCount));
        Assert.Equal(12, item.TriangleCount);
        Assert.Equal(12, item.SegmentCount);
        Assert.Equal(new Bounds(new Vector3(-15, -10, -5), new Vector3(15, 10, 5)), item.Bounds);
    }

    [Fact]
    public void Faces_edges_and_vertices_are_numbered_as_Kerf_numbers_them()
    {
        var part = Filleted();
        var mesh = part.Triangulate();
        var item = SceneItem.FromMesh("part", mesh);
        var tolerance = mesh.Options.LinearDeflection!.Value * 2 + 1e-3;

        var faces = part.Faces();
        Assert.Equal(faces.Count, item.FaceCount);
        for (var i = 0; i < faces.Count; i++)
        {
            Near(item.BoundsOf(ElementKind.Face, i), faces[i].Bounds().Value, tolerance);
        }

        var edges = part.Edges();
        Assert.Equal(edges.Count, item.EdgeCount);
        for (var i = 0; i < edges.Count; i++)
        {
            Near(item.BoundsOf(ElementKind.Edge, i), edges[i].Bounds().Value, tolerance);
        }

        var vertices = part.Vertices();
        Assert.Equal(vertices.Count, item.VertexCount);
        for (var i = 0; i < vertices.Count; i++)
        {
            var p = vertices[i].Point;
            Assert.True(Vector3.Distance(item.Points[i], new Vector3((float)p.X, (float)p.Y, (float)p.Z)) < 1e-4f, $"vertex {i}");
        }
    }

    [Fact]
    public void Each_triangle_knows_its_face()
    {
        var item = SceneItem.FromShape("part", Filleted());
        for (var f = 0; f < item.FaceCount; f++)
        {
            for (var t = item.FaceTriangles[f]; t < item.FaceTriangles[f + 1]; t++)
            {
                Assert.Equal(f, item.FaceOf(t));
            }
        }
    }

    [Fact]
    public void A_malformed_item_is_an_error()
    {
        float[] triangle = [0, 0, 0, 0, 0, 1, 1, 0, 0, 0, 0, 1, 0, 1, 0, 0, 0, 1];
        Assert.Throws<ArgumentException>(() => new SceneItem("x", triangle, [0, 1, 3], [0, 1], [], [0], []));   // index past the end
        Assert.Throws<ArgumentException>(() => new SceneItem("x", triangle, [0, 1, 2], [0, 2], [], [0], []));   // runs past the triangles
        Assert.Throws<ArgumentException>(() => new SceneItem("", triangle, [0, 1, 2], [0, 1], [], [0], []));    // no id
        var ok = new SceneItem("x", triangle, [0, 1, 2], [0, 1], [], [0], []);
        Assert.Equal(1, ok.FaceCount);
    }

    [Fact]
    public void An_empty_shape_makes_an_empty_item()
    {
        var item = SceneItem.FromMesh("nothing", ViewerMesh.Empty);
        Assert.Equal((0, 0, 0), (item.FaceCount, item.EdgeCount, item.VertexCount));
        Assert.True(item.Bounds.IsEmpty);
        Assert.False(item.Tree.Nearest(new Ray(Vector3.Zero, Vector3.UnitX), out _, out _));
    }

    [Fact]
    public void A_scene_refuses_two_items_with_one_id()
    {
        var a = SceneItem.FromShape("a", new Box(1, 1, 1));
        Assert.Throws<ArgumentException>(() => new SceneModel([a, SceneItem.FromShape("a", new Sphere(1))]));
        var scene = new SceneModel([a]).With(SceneItem.FromShape("b", new Sphere(1)));
        Assert.Equal(["a", "b"], scene.Items.Select(i => i.Id));
        var replaced = scene.With(SceneItem.FromShape("a", new Sphere(2)));
        Assert.Equal(2, replaced.Items.Count);
        Assert.NotSame(a, replaced.Find("a"));
        Assert.Equal(["b"], scene.Without("a").Items.Select(i => i.Id));
    }

    [Fact]
    public void The_normal_where_a_ray_meets_a_face_is_the_surfaces_there_facing_the_ray()
    {
        // A cylinder of radius 10 about Z: a ray along −X at y = 5 meets its side where the normal is (√75, 5, 0) / 10.
        var item = SceneItem.FromShape("c", new Cylinder(10, 20));
        var ray = new Ray(new System.Numerics.Vector3(50, 5, 0), -System.Numerics.Vector3.UnitX);
        var side = Enumerable.Range(0, item.FaceCount).Single(f => item.BoundsOf(ElementKind.Face, f).Min.Z < -9 && item.BoundsOf(ElementKind.Face, f).Max.Z > 9);
        var normal = Assert.NotNull(item.NormalAt(side, ray));
        Assert.True(System.Numerics.Vector3.Distance(new System.Numerics.Vector3(MathF.Sqrt(75) / 10, 0.5f, 0), normal) < 0.02f, $"got {normal}");

        // A flat face seen from behind gives the normal on the side it was seen from; a face the ray misses, none.
        var top = Enumerable.Range(0, item.FaceCount).Single(f => item.BoundsOf(ElementKind.Face, f).Min.Z > 9);
        var fromBelow = new Ray(new System.Numerics.Vector3(1, 1, -50), System.Numerics.Vector3.UnitZ);
        Assert.Equal(-System.Numerics.Vector3.UnitZ, item.NormalAt(top, fromBelow));
        Assert.Null(item.NormalAt(top, new Ray(new System.Numerics.Vector3(50, 50, -50), System.Numerics.Vector3.UnitZ)));
    }
}
