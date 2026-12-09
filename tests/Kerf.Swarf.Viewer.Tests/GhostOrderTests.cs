using System.Numerics;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Scene;
using Kerf.Swarf.Viewer.Drawing;
using Xunit;
using Kerf.Topology;

namespace Kerf.Swarf.Viewer.Tests;

/// <summary>
/// Where ghosts come in a frame (C17): before everything that says something. A ghost is drawn after the solid faces it
/// is seen through, but before the solid items' own edges, what's picked or hovered, the host's marks and the measures,
/// so none of them is veiled by a ghost or crossed by its lines. No GPU draws here, so it is the order of the calls that
/// is checked; the pixels are the browser's, in the guide's pictures.
/// </summary>
public sealed class GhostOrderTests
{
    private const int W = 800, H = 600;

    private readonly RecordingGl _gl = new();
    private readonly ViewerSession _session;
    private readonly SceneItem _step = SceneItem.FromShape("step", new Box(30, 20, 10));
    private readonly SceneItem _ghost = SceneItem.FromShape("rest", Placement.At(new Point3D(0, 0, 5)) * new Box(40, 30, 20));

    public GhostOrderTests()
    {
        _session = new ViewerSession(labels: null, time: new ManualTime());
        _session.Resize(W, H, 1);
        _session.GlReady(_gl);
        _session.Scene = new SceneModel([_step, _ghost]);
        _session.Ghosts = new Dictionary<string, Ghost> { ["rest"] = new Vector3(0.6f, 0.6f, 0.6f) };
    }

    private int Buffer(float[] data) => _gl.VertexData.Single(v => v.Value.Data.Length == data.Length && v.Value.Data.SequenceEqual(data)).Key;

    [Fact]
    public void A_ghost_is_drawn_after_the_solid_faces_and_before_their_edges_picks_and_marks()
    {
        _session.Highlighted = new HashSet<ElementRef> { new("step", ElementKind.Face, 0), new("step", ElementKind.Edge, 0) };
        _session.Marks = [new Mark(Vector3.Zero, new Vector3(10, 0, 0), new Vector3(1, 0, 0))];
        _gl.Draws.Clear();
        _gl.DrawnArrays.Clear();
        _gl.DrawUniforms.Clear();
        _session.Render();

        var (stepFaces, stepEdges) = (Buffer(_step.Vertices), Buffer(_step.EdgePoints));
        var (ghostFaces, ghostEdges) = (Buffer(_ghost.Vertices), Buffer(_ghost.EdgePoints));
        var draws = _gl.Draws.Select((d, i) => (d.Call, d.Blend, Array: _gl.DrawnArrays[i], Uniforms: _gl.DrawUniforms[i])).ToList();
        int First(Func<(string Call, bool Blend, int Array, Dictionary<string, float> Uniforms), bool> which) => draws.FindIndex(d => which(d));
        int Last(Func<(string Call, bool Blend, int Array, Dictionary<string, float> Uniforms), bool> which) => draws.FindLastIndex(d => which(d));

        var ghostFirst = First(d => d.Array == ghostFaces || d.Array == ghostEdges);
        var ghostLast = Last(d => d.Array == ghostFaces || d.Array == ghostEdges);
        Assert.True(ghostFirst >= 0);
        Assert.True(First(d => d.Array == stepFaces) < ghostFirst); // seen through: the solid's faces first
        Assert.True(ghostLast < First(d => d.Array == stepEdges), "the solid's edges are drawn over the ghost, never under it");
        Assert.True(ghostLast < Last(d => d.Array == stepFaces), "the picked face is drawn again after the ghost");
        var thick = draws.Select((d, i) => (d, i)).Where(x => x.d.Uniforms.ContainsKey("width")).Select(x => x.i).ToList();
        Assert.NotEmpty(thick); // the picked edge and the mark
        Assert.All(thick, i => Assert.True(i > ghostLast, "marks and highlights are drawn after the ghost"));
    }

    [Fact]
    public void The_ground_tints_the_model_its_picked_faces_and_edges_alike_and_never_a_mark()
    {
        _session.Ghosts = new Dictionary<string, Ghost>();
        _session.ShowGrid = true;
        _session.Highlighted = new HashSet<ElementRef> { new("step", ElementKind.Face, 0), new("step", ElementKind.Edge, 0) };
        _session.Marks = [new Mark(Vector3.Zero, new Vector3(10, 0, 0), new Vector3(1, 0, 0))];
        _gl.Draws.Clear();
        _gl.DrawnArrays.Clear();
        _gl.DrawUniforms.Clear();
        _session.Render();

        var (stepFaces, stepEdges) = (Buffer(_step.Vertices), Buffer(_step.EdgePoints));
        var ground = _gl.DrawUniforms.FindIndex(u => u.ContainsKey("ortho"));
        Assert.True(ground >= 0);
        // The picked face drawn again, and the edges, before the ground: below it, they're tinted as the rest of the face is.
        Assert.True(_gl.DrawnArrays.FindLastIndex(a => a == stepFaces) < ground);
        Assert.True(_gl.DrawnArrays.FindLastIndex(a => a == stepEdges) < ground);
        // What says something after it: never veiled by it.
        var thick = Enumerable.Range(0, _gl.DrawUniforms.Count).Where(i => _gl.DrawUniforms[i].ContainsKey("width")).ToList();
        Assert.NotEmpty(thick);
        Assert.All(thick, i => Assert.True(i > ground));
    }
}
