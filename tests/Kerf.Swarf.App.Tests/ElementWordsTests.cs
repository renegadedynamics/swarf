using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Topology;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// One element in measured words, and its neighbours (pick by keys, piece C), against what is worked out by hand: a
/// 40 × 30 × 20 box (six flat faces, twelve straight edges, eight corners, each edge between two faces and each corner on
/// three edges) and a box with a round hole through it (a round face, two circles). The list of faces, edges and vertices,
/// the list under the pointer and the keyboard pointer's words all read these.
/// </summary>
public sealed class ElementWordsTests
{
    private static readonly Settings Mm = Settings.Default, Inch = new(NumberUnit.Inch);

    private static readonly Part Block = new Box(40, 30, 20);

    private static int Index<T>(IReadOnlyList<T> all, Func<T, bool> which)
    {
        for (var i = 0; i < all.Count; i++)
        {
            if (which(all[i]))
            {
                return i;
            }
        }

        throw new InvalidOperationException("No such element.");
    }

    [Fact]
    public void Kerf_gives_each_faces_edges_each_edges_faces_and_ends_and_each_corners_edges()
    {
        for (var f = 0; f < Block.Faces().Count; f++)
        {
            var edges = Measuring.Neighbours(Block, "x", ElementKind.Face, f);
            Assert.Equal(4, edges.Count);
            Assert.All(edges, e => Assert.Equal(ElementKind.Edge, e.Kind));
            // Each of them has this face among its own.
            Assert.All(edges, e => Assert.Contains(new ElementRef("x", ElementKind.Face, f), Measuring.Neighbours(Block, "x", ElementKind.Edge, e.Index)));
        }

        for (var e = 0; e < Block.Edges().Count; e++)
        {
            var near = Measuring.Neighbours(Block, "x", ElementKind.Edge, e);
            Assert.Equal(2, near.Count(n => n.Kind == ElementKind.Face));
            Assert.Equal(2, near.Count(n => n.Kind == ElementKind.Vertex));
        }

        for (var v = 0; v < Block.Vertices().Count; v++)
        {
            Assert.Equal(3, Measuring.Neighbours(Block, "x", ElementKind.Vertex, v).Count);
        }

        Assert.Empty(Measuring.Neighbours(Block, "x", ElementKind.Face, 99));
    }

    [Fact]
    public void A_boxs_faces_edges_and_corners_are_said_by_their_measures()
    {
        var top = Index(Block.Faces(), f => f.Center().Z > 9.9);
        Assert.Equal("flat, 40 mm × 30 mm, facing up", Measuring.ElementWords(Block, ElementKind.Face, top, Mm));
        Assert.Equal($"face {top}: flat, 40 mm × 30 mm, facing up", Measuring.NamedWords(Block, ElementKind.Face, top, Mm));
        var side = Index(Block.Faces(), f => f.Center().X < -19.9);
        Assert.Equal("flat, 30 mm × 20 mm, facing −X", Measuring.ElementWords(Block, ElementKind.Face, side, Mm));
        var upright = Index(Block.Edges(), e => Math.Abs(e.StartPoint().Z - e.EndPoint().Z) > 19.9);
        Assert.Equal("line, 20 mm, along Z", Measuring.ElementWords(Block, ElementKind.Edge, upright, Mm));
        var corner = Index(Block.Vertices(), v => v.Center() is { X: > 19.9, Y: > 14.9, Z: > 9.9 });
        Assert.Equal("at (20, 15, 10) mm", Measuring.ElementWords(Block, ElementKind.Vertex, corner, Mm));
        Assert.Equal("not on the shape as it is now", Measuring.ElementWords(Block, ElementKind.Edge, 99, Mm));
    }

    [Fact]
    public void A_hole_is_said_round_with_its_diameter_and_its_rims_as_circles_in_the_documents_unit()
    {
        Part drilled = new Box(40, 30, 20) - new Cylinder(6, 40);
        var round = Index(drilled.Faces(), f => f.GeometryKind == GeometryKind.Cylinder);
        Assert.Equal("round, Ø12 mm", Measuring.ElementWords(drilled, ElementKind.Face, round, Mm));
        var rim = Index(drilled.Edges(), e => e.GeometryKind == GeometryKind.Circle);
        Assert.Equal("circle, Ø12 mm", Measuring.ElementWords(drilled, ElementKind.Edge, rim, Mm));
        Assert.StartsWith("circle, Ø0.47", Measuring.ElementWords(drilled, ElementKind.Edge, rim, Inch), StringComparison.Ordinal);
        // The top face, with the hole through it: its outline's four sides, and its hole, as Measure's title says it.
        var top = Index(drilled.Faces(), f => f.Center().Z > 9.9);
        Assert.Equal("flat, 40 mm × 30 mm, with a hole, facing up", Measuring.ElementWords(drilled, ElementKind.Face, top, Mm));
        Part twice = new Box(40, 30, 20) - new Cylinder(3, 40).Moved(Placement.Translation(new Vector3D(-10, 0, 0))) - new Cylinder(3, 40).Moved(Placement.Translation(new Vector3D(10, 0, 0)));
        var both = Index(twice.Faces(), f => f.Center().Z > 9.9);
        Assert.Equal("flat, 40 mm × 30 mm, with 2 holes, facing up", Measuring.ElementWords(twice, ElementKind.Face, both, Mm));
    }

    [Fact]
    public void Each_way_a_flat_face_faces_is_said_by_its_axis()
    {
        string Facing(Func<Point3D, bool> which) => Measuring.ElementWords(Block, ElementKind.Face, Index(Block.Faces(), f => which(f.Center())), Mm);
        Assert.EndsWith("facing up", Facing(p => p.Z > 9.9), StringComparison.Ordinal);
        Assert.EndsWith("facing down", Facing(p => p.Z < -9.9), StringComparison.Ordinal);
        Assert.EndsWith("facing +X", Facing(p => p.X > 19.9), StringComparison.Ordinal);
        Assert.EndsWith("facing \u2212X", Facing(p => p.X < -19.9), StringComparison.Ordinal);
        Assert.EndsWith("facing +Y", Facing(p => p.Y > 14.9), StringComparison.Ordinal);
        Assert.EndsWith("facing \u2212Y", Facing(p => p.Y < -14.9), StringComparison.Ordinal);
    }

    [Fact]
    public void Part_of_a_circle_is_said_an_arc_with_its_length()
    {
        // Half a cylinder: its round edges are half circles, Ø12 mm, π × 6 long.
        Part half = new Cylinder(6, 10) - new Box(20, 20, 20).Moved(Placement.Translation(new Vector3D(10, 0, 0)));
        var arc = Index(half.Edges(), e => e.GeometryKind == GeometryKind.Circle);
        Assert.Equal("arc, \u00d812 mm, 18.8496 mm long", Measuring.ElementWords(half, ElementKind.Edge, arc, Mm));
    }

    [Fact]
    public void A_meshs_elements_are_said_as_Measure_says_them_never_with_an_exceptions_text()
    {
        var triangles = new Kerf.Swarf.Core.Imports.Triangles([0, 0, 0, 1, 0, 0, 0, 1, 0], [0, 1, 2]);
        var mesh = new MeshValue(triangles, Block.Faces()[0], Kerf.Swarf.Core.Imports.MeshHealth.Of(triangles, "mm", TestContext.Current.CancellationToken));
        Assert.Equal("a mesh: its faces aren't measured one by one", Measuring.ElementWords(mesh.Shown, ElementKind.Face, 0, Mm));
        Assert.Null(Measuring.ElementWhyNot(mesh.Shown, ElementKind.Face, 0, Mm));
    }
}
