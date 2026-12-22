using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Scene;
using Kerf.Topology;
using Kerf.Swarf.Viewer.Drawing;
using Xunit;

namespace Kerf.Swarf.Viewer.Tests;

/// <summary>An open surface as it is drawn: its back told from its front, which a solid's never needs, and no cap where a
/// section cuts it, as it has no inside. No GPU draws here, so it is what each draw was given that is checked.</summary>
public sealed class SurfaceLookTests
{
    private const int W = 800, H = 600;

    private readonly RecordingGl _gl = new();
    private readonly ViewerSession _session;
    private readonly SceneItem _solid = SceneItem.FromShape("solid", new Box(10, 10, 10));
    private readonly SceneItem _sheet = SceneItem.FromShape("sheet", Placement.At(new Point3D(30, 0, 0)) * new Box(20, 21, 22));

    public SurfaceLookTests()
    {
        _session = new ViewerSession(labels: null, time: new ManualTime());
        _session.Resize(W, H, 1);
        _session.GlReady(_gl);
        _session.Scene = new SceneModel([_solid, _sheet]);
        _session.Render();
    }

    private int Buffer(SceneItem item) => _gl.VertexData.Single(v => v.Value.Data.Length == item.Vertices.Length && v.Value.Data.SequenceEqual(item.Vertices)).Key;

    private List<Dictionary<string, float>> Of(SceneItem item)
    {
        _gl.DrawnArrays.Clear();
        _gl.DrawUniforms.Clear();
        _session.Render();
        var buffer = Buffer(item);
        return [.. _gl.DrawnArrays.Select((a, i) => (a, i)).Where(d => d.a == buffer).Select(d => _gl.DrawUniforms[d.i])];
    }

    [Fact]
    public void Only_a_surfaces_faces_are_drawn_with_their_back_marked()
    {
        Assert.DoesNotContain(Of(_sheet), u => u.GetValueOrDefault("sided") > 0);
        _session.Surfaces = new HashSet<string> { "sheet" };
        Assert.Contains(Of(_sheet), u => u.GetValueOrDefault("sided") > 0);
        Assert.DoesNotContain(Of(_solid), u => u.GetValueOrDefault("sided") > 0);
        _session.Surfaces = new HashSet<string>();
        Assert.DoesNotContain(Of(_sheet), u => u.GetValueOrDefault("sided") > 0);
    }

    [Fact]
    public void A_section_caps_the_solid_and_not_the_surface()
    {
        _session.Section = new SectionPlane(System.Numerics.Vector3.UnitY, 0);
        var (solid, sheet) = (Of(_solid).Count, Of(_sheet).Count);
        Assert.Equal(solid, sheet);
        _session.Surfaces = new HashSet<string> { "sheet" };
        Assert.Equal(solid, Of(_solid).Count);
        Assert.True(Of(_sheet).Count < sheet, "The surface is still counted for a cap.");
    }
}
