using System.Numerics;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Scene;
using Kerf.Swarf.Viewer.Drawing;
using Xunit;
using Kerf.Topology;

namespace Kerf.Swarf.Viewer.Tests;

/// <summary>
/// How a ghost is drawn as the host says (E3, C17): its opacity, its tint over its own colours or each body's, its lines
/// in proportion; and the ghost under a still pointer, told but never picked. No GPU draws here, so it is the uniforms
/// each draw was given that are checked.
/// </summary>
public sealed class GhostLookTests
{
    private const int W = 800, H = 600;

    private readonly RecordingGl _gl = new();
    private readonly ViewerSession _session;
    private readonly SceneItem _step = SceneItem.FromShape("step", new Box(10, 10, 10));
    private readonly SceneItem _ghost = SceneItem.FromShape("rest", Placement.At(new Point3D(30, 0, 0)) * new Box(20, 20, 20));

    public GhostLookTests()
    {
        _session = new ViewerSession(labels: null, time: new ManualTime());
        _session.Resize(W, H, 1);
        _session.GlReady(_gl);
        _session.Scene = new SceneModel([_step, _ghost]);
    }

    private int Buffer(float[] data) => _gl.VertexData.Single(v => v.Value.Data.Length == data.Length && v.Value.Data.SequenceEqual(data)).Key;

    private List<(int Array, Dictionary<string, float> Uniforms, int Index)> Drawn()
    {
        _gl.Draws.Clear();
        _gl.DrawnArrays.Clear();
        _gl.DrawUniforms.Clear();
        _gl.Calls.Clear();
        _gl.DrawColours.Clear();
        _session.Render();
        return [.. _gl.DrawnArrays.Select((a, i) => (a, _gl.DrawUniforms[i], i))];
    }

    // The colour uniform each draw call was made with, as the recorder writes colours.
    private List<string> ColoursBeforeDraws() =>
        [.. _gl.DrawColours.Select(c => c is null ? "" : $"Colour {c[0]:F2} {c[1]:F2} {c[2]:F2}")];

    [Theory]
    [InlineData(0.05f)]
    [InlineData(Ghost.Usual)]
    [InlineData(0.9f)]
    public void A_ghosts_faces_are_drawn_at_its_opacity(float opacity)
    {
        _session.Ghosts = new Dictionary<string, Ghost> { ["rest"] = new(new Vector3(0.5f), opacity) };
        var all = Drawn(); // the scene is sent to the GPU on the first frame
        var faces = Buffer(_ghost.Vertices);
        var drawn = all.Where(d => d.Array == faces).ToList();
        Assert.NotEmpty(drawn);
        Assert.All(drawn, d => Assert.Equal(opacity, d.Uniforms["alpha"], 4));
    }

    [Fact]
    public void A_ghosts_lines_keep_their_proportion_to_its_faces_and_never_pass_solid()
    {
        Assert.Equal(0.6f, new Ghost(Vector3.One).LineOpacity, 4); // as every ghost's were
        Assert.Equal(0.6f * 0.05f / Ghost.Usual, new Ghost(Vector3.One, 0.05f).LineOpacity, 4);
        Assert.Equal(1f, new Ghost(Vector3.One, 0.9f).LineOpacity, 4);
    }

    [Fact]
    public void Mixed_none_a_ghost_keeps_each_bodys_own_colour_and_mixed_fully_it_is_its_tint()
    {
        var c = _session.Colours;
        _session.Render(); // the scene is sent to the GPU on the first frame
        var faces = Buffer(_ghost.Vertices);
        // The ghost's faces as two bodies, the first half the first body's.
        var count = _ghost.FaceCount;
        var faceBody = Enumerable.Range(0, count).Select(f => f < count / 2 ? 0 : 1).ToArray();
        _session.Bodies = new Dictionary<string, ItemBodies> { ["rest"] = new(faceBody, new int[_ghost.EdgeCount], new int[_ghost.VertexCount], [2, 5], new HashSet<int>()) };

        string Said(Vector3 v) => $"Colour {v.X:F2} {v.Y:F2} {v.Z:F2}";

        _session.Ghosts = new Dictionary<string, Ghost> { ["rest"] = new(new Vector3(0.5f), 0.4f, Mix: 0) };
        var drawn = Drawn();
        var colours = ColoursBeforeDraws();
        var ghostColours = drawn.Where(d => d.Array == faces).Select(d => colours[d.Index]).ToList();
        Assert.Equal([Said(c.Body(2)), Said(c.Body(5))], ghostColours);

        _session.Ghosts = new Dictionary<string, Ghost> { ["rest"] = new(new Vector3(0.5f), 0.4f) };
        drawn = Drawn();
        colours = ColoursBeforeDraws();
        Assert.All(drawn.Where(d => d.Array == faces), d => Assert.Equal(Said(new Vector3(0.5f)), colours[d.Index]));
    }

    [Fact]
    public void The_ghost_under_a_still_pointer_is_told_never_picked_and_a_pickable_item_comes_first()
    {
        _session.Ghosts = new Dictionary<string, Ghost> { ["rest"] = new Vector3(0.5f) };
        _session.FitAll(animate: false);
        var told = new List<string?>();
        _session.HoverChanged += _ => told.Add(_session.GhostHover);

        Vector3 Top(SceneItem item) => new(item.Bounds.Centre.X, item.Bounds.Centre.Y, item.Bounds.Max.Z);
        var onGhost = _session.Camera.Project(Top(_ghost), W, H)!.Value;
        _session.PointerMove(onGhost.X, onGhost.Y);
        Assert.Null(_session.Hover.Top); // never picked
        Assert.Equal("rest", _session.GhostHover);
        Assert.Equal(["rest"], told);

        var onStep = _session.Camera.Project(Top(_step), W, H)!.Value;
        _session.PointerMove(onStep.X, onStep.Y);
        Assert.Equal("step", _session.Hover.Top?.Element.Item);
        Assert.Null(_session.GhostHover);

        // No ghosts, nothing told.
        _session.Ghosts = new Dictionary<string, Ghost>();
        _session.PointerMove(onGhost.X, onGhost.Y);
        Assert.Null(_session.GhostHover);
    }

    [Fact]
    public void A_ghost_behind_a_solid_face_of_the_step_is_never_named_even_with_faces_filtered_out()
    {
        // The rest a slab well below the step: the step's own top face is in front of it along the line of sight.
        var trial = SceneItem.FromShape("rest", Placement.At(new Point3D(0, 0, -40)) * new Box(100, 100, 5));
        var (dx, dy) = (_step.Bounds.Centre.X - trial.Bounds.Centre.X, _step.Bounds.Centre.Y - trial.Bounds.Centre.Y);
        var slab = SceneItem.FromShape("rest", Placement.At(new Point3D(dx, dy, -40)) * new Box(100, 100, 5));
        Assert.True(slab.Bounds.Min.X < _step.Bounds.Min.X && slab.Bounds.Max.X > _step.Bounds.Max.X); // right under the step
        _session.Scene = new SceneModel([_step, slab]);
        _session.Ghosts = new Dictionary<string, Ghost> { ["rest"] = new Vector3(0.5f) };
        _session.LookAlong(-Vector3.UnitZ, animate: false);
        var top = new Vector3(_step.Bounds.Centre.X, _step.Bounds.Centre.Y, _step.Bounds.Max.Z);
        var at = _session.Camera.Project(top, W, H)!.Value;

        _session.Filter = ElementKinds.Edges; // the step's face can't be picked, but it is drawn, in front
        _session.PointerMove(at.X, at.Y);
        Assert.Null(_session.Hover.Top);
        Assert.Null(_session.GhostHover);
        var camera = _session.Camera.Pose;
        _session.Scene = new SceneModel([slab]); // the step taken away: the slab is what's under that pixel
        Assert.Equal(camera, _session.Camera.Pose);
        Assert.Equal("rest", _session.GhostAt(at.X, at.Y));
        _session.Scene = new SceneModel([_step, slab]);

        // Beside the step, only the slab under the pointer: named.
        // A point of the slab's top well away from the step, whichever corner of it is furthest.
        var corners = new[] { (slab.Bounds.Min.X + 5, slab.Bounds.Min.Y + 5), (slab.Bounds.Max.X - 5, slab.Bounds.Max.Y - 5) };
        var (bx, by) = corners.OrderByDescending(c => MathF.Abs(c.Item1 - _step.Bounds.Centre.X) + MathF.Abs(c.Item2 - _step.Bounds.Centre.Y)).First();
        var beside = _session.Camera.Project(new Vector3(bx, by, slab.Bounds.Max.Z), W, H)!.Value;
        _session.PointerMove(beside.X, beside.Y);
        Assert.Equal("rest", _session.GhostHover);
    }
}
