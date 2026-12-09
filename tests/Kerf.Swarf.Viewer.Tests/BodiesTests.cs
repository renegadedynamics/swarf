using System.Numerics;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Scene;
using Kerf.Swarf.Viewer.Drawing;
using Xunit;
using Kerf.Topology;

namespace Kerf.Swarf.Viewer.Tests;

/// <summary>
/// An item's bodies (C17's host command <see cref="ViewerSession.Bodies"/>): one result of two solids stays one item,
/// numbered as Kerf numbers it, each solid drawn in its own colour, and a hidden one neither drawn, picked nor boxed.
/// </summary>
public sealed class BodiesTests
{
    private const int W = 800, H = 600;

    private readonly RecordingGl _gl = new();
    private readonly ViewerSession _session;
    private readonly Part _pair = new([new Box(10, 10, 10), Placement.At(new Point3D(40, 0, 0)) * new Box(10, 10, 10)]);

    public BodiesTests()
    {
        _session = new ViewerSession(labels: null, time: new ManualTime());
        _session.Resize(W, H, 1);
        _session.GlReady(_gl);
        _session.Scene = new SceneModel([SceneItem.FromShape("pair", _pair)]);
    }

    private SceneItem Item => _session.Scene.Find("pair")!;

    private BodyMap Map => BodyMap.Of(_pair);

    private Vector2 At(Vector3 point) => _session.Camera.Project(point, W, H)!.Value;

    private ItemBodies Bodies(params int[] hidden) => new(Map.Faces, Map.Edges, Map.Vertices, [0, 1], hidden.ToHashSet());

    [Fact]
    public void A_parts_solids_are_its_bodies_found_by_kerfs_sameness_whatever_their_order()
    {
        Assert.Equal(2, Map.Count);
        Assert.Equal(Item.FaceCount, Map.Faces.Length);
        Assert.Equal(Item.EdgeCount, Map.Edges.Length);
        Assert.Equal(Item.VertexCount, Map.Vertices.Length);
        // Each body's faces are where its box is: the second's all 40 mm along X, past the gap between them.
        var middle = (Item.Bounds.Min.X + Item.Bounds.Max.X) / 2;
        for (var f = 0; f < Item.FaceCount; f++)
        {
            Assert.Equal(Map.Faces[f] == 1, Item.BoundsOf(ElementKind.Face, f).Min.X > middle);
        }

        Assert.Equal(1, BodyMap.CountOf(new Box(1, 1, 1)));
        // Nothing in it (a sketch's points alone have no bounds or centre of mass): one body, its print all naught.
        Assert.Equal(0, Assert.Single(BodyMap.Of(new Part()).Prints).Volume);
        Assert.Same(Map, BodyMap.Of(_pair)); // worked out once a shape
    }

    [Fact]
    public void Each_body_is_drawn_in_its_own_colour_and_a_lone_item_in_the_plain_one()
    {
        var colours = new ViewerColours();
        string Colour(Vector3 c) => $"Colour {c.X:F2} {c.Y:F2} {c.Z:F2}"; // as the recorder writes it, whatever the culture

        _gl.Calls.Clear();
        _session.Render();
        Assert.DoesNotContain(Colour(colours.Body(1)), _gl.Calls); // no bodies said: one colour, as always

        _session.Bodies = new Dictionary<string, ItemBodies> { ["pair"] = Bodies() };
        _gl.Calls.Clear();
        _session.Render();
        Assert.Contains(Colour(colours.Body(0)), _gl.Calls);
        Assert.Contains(Colour(colours.Body(1)), _gl.Calls);
        Assert.Equal(colours.Face, colours.Body(0)); // the first body looks as a lone one does
        Assert.Equal(colours.Face, colours.Body(-1));
    }

    [Fact]
    public void A_hidden_body_isnt_drawn_picked_or_boxed_and_the_other_still_is()
    {
        // The middle of each box's top face.
        var top = Item.Bounds.Max.Z;
        var (x0, y0) = (Item.Bounds.Min.X + 5, (Item.Bounds.Min.Y + Item.Bounds.Max.Y) / 2);
        var onFirst = At(new Vector3(x0, y0, top));
        var onSecond = At(new Vector3(x0 + 40, y0, top));
        Assert.Equal(1, Map.Of(ElementKind.Face, _session.PickAt(onSecond.X, onSecond.Y, ElementKinds.Faces).Top!.Value.Element.Index));

        _session.Bodies = new Dictionary<string, ItemBodies> { ["pair"] = Bodies(hidden: 1) };
        Assert.Null(_session.PickAt(onSecond.X, onSecond.Y, ElementKinds.All).Top);
        var first = _session.PickAt(onFirst.X, onFirst.Y, ElementKinds.All).Top!.Value.Element;
        Assert.Equal(0, Map.Of(first.Kind, first.Index));
        Assert.True(_session.Concealed(new ElementRef("pair", ElementKind.Edge, Array.IndexOf(Map.Edges, 1))));

        var everything = _session.InBox(new PixelRect(0, 0, W, H), true, ElementKinds.All);
        Assert.NotEmpty(everything);
        Assert.All(everything, e => Assert.Equal(0, Map.Of(e.Kind, e.Index)));

        // Drawn: none of the hidden body's triangles, on the item's own buffer.
        _gl.Calls.Clear();
        _gl.Draws.Clear();
        _gl.DrawnArrays.Clear();
        _session.Render();
        var buffer = _gl.VertexData.Single(v => v.Value.Data.Length == Item.Vertices.Length && v.Value.Data.SequenceEqual(Item.Vertices)).Key;
        var hiddenTriangles = Enumerable.Range(0, Item.FaceCount).Where(f => Map.Faces[f] == 1)
                                        .SelectMany(f => Enumerable.Range(Item.FaceTriangles[f], Item.FaceTriangles[f + 1] - Item.FaceTriangles[f])).ToHashSet();
        var drawn = _gl.Draws.Select((d, i) => (d.Call, Array: _gl.DrawnArrays[i])).Where(d => d.Array == buffer && d.Call.StartsWith("DrawElements", StringComparison.Ordinal))
                       .SelectMany(d => d.Call.Split(' ') is [_, _, var count, var first] ? Enumerable.Range(int.Parse(first, System.Globalization.CultureInfo.InvariantCulture) / 3, int.Parse(count, System.Globalization.CultureInfo.InvariantCulture) / 3) : [])
                       .ToHashSet();
        Assert.NotEmpty(drawn);
        Assert.Empty(drawn.Intersect(hiddenTriangles));
    }

    [Fact]
    public void A_body_and_its_mirror_image_have_different_prints_though_their_size_place_and_volume_are_alike()
    {
        var bar = new Box(30, 10, 10);
        var turned = BodyPrint.Of(bar.Rotated(Axis3D.ZAxis, Angle.FromDegrees(20)));
        var mirrored = BodyPrint.Of(bar.Rotated(Axis3D.ZAxis, Angle.FromDegrees(-20))); // its mirror in the XZ plane: an S become a Z
        Assert.Equal(turned.Volume, mirrored.Volume, 6);
        Assert.True(turned.Min.DistanceTo(mirrored.Min) < 1e-6 && turned.Max.DistanceTo(mirrored.Max) < 1e-6 && turned.Centre.DistanceTo(mirrored.Centre) < 1e-6);
        Assert.Equal(turned.Counts, mirrored.Counts);
        Assert.False(turned.Matches(mirrored)); // told apart by the products of inertia
        Assert.True(turned.Matches(BodyPrint.Of(new Box(30, 10, 10).Rotated(Axis3D.ZAxis, Angle.FromDegrees(20))))); // made again: the same body
    }
}
