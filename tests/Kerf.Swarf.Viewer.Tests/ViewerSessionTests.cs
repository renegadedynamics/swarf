using System.Numerics;
using Kerf.Modeling;
using Kerf.Swarf.Scene;
using Xunit;

namespace Kerf.Swarf.Viewer.Tests;

/// <summary>The viewer's behaviour, apart from any head: input, picking, camera moves, highlighting, and loud failure.</summary>
public sealed class ViewerSessionTests
{
    private const int W = 800, H = 600;

    private readonly ManualTime _time = new();
    private readonly RecordingGl _gl = new();
    private readonly ViewerSession _session;

    public ViewerSessionTests()
    {
        _session = new ViewerSession(labels: null, time: _time);
        _session.Resize(W, H, 1);
        _session.GlReady(_gl);
        _session.Scene = new SceneModel([SceneItem.FromShape("box", new Box(30, 20, 10))]);
    }

    private SceneItem Box => _session.Scene.Find("box")!;

    /// <summary>The pixel where a point is drawn.</summary>
    private Vector2 At(Vector3 point) => _session.Camera.Project(point, W, H)!.Value;

    /// <summary>Somewhere on the top face, well away from its edges.</summary>
    private Vector2 OnTop => At(new Vector3(2, 3, 5));

    [Fact]
    public void The_first_scene_is_fitted_to_the_view()
    {
        foreach (var corner in _session.Scene.Bounds.Corners())
        {
            var p = At(corner);
            Assert.InRange(p.X, 0, W);
            Assert.InRange(p.Y, 0, H);
        }
    }

    [Fact]
    public void Hovering_finds_what_is_under_the_cursor_and_asks_for_a_frame()
    {
        PickResult? heard = null;
        var frames = 0;
        _session.HoverChanged += h => heard = h;
        _session.FrameRequested += () => frames++;
        _session.PointerMove(OnTop.X, OnTop.Y);
        var top = Assert.NotNull(heard?.Top);
        Assert.Equal(new ElementRef("box", ElementKind.Face, top.Element.Index), top.Element);
        Assert.Equal(5f, Box.BoundsOf(ElementKind.Face, top.Element.Index).Min.Z, 1e-5f);
        Assert.True(frames > 0);

        heard = null;
        _session.PointerMove(OnTop.X + 1, OnTop.Y); // the same face: no event
        Assert.Null(heard);
        _session.PointerLeave();
        Assert.Null(_session.Hover.Top);
    }

    [Fact]
    public void A_click_picks_and_a_drag_orbits_instead()
    {
        var picks = new List<(PickResult, Modifiers)>();
        _session.Picked += (p, m) => picks.Add((p, m));
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Left);
        _session.PointerUp(OnTop.X + 2, OnTop.Y, PointerButton.Left, Modifiers.Shift);
        var (pick, modifiers) = Assert.Single(picks);
        Assert.Equal(ElementKind.Face, pick.Top!.Value.Element.Kind);
        Assert.Equal(Modifiers.Shift, modifiers);

        var before = _session.Camera.Pose;
        var cameraMoves = 0;
        _session.CameraChanged += () => cameraMoves++;
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Left);
        _session.PointerMove(OnTop.X + 40, OnTop.Y + 10);
        _session.PointerUp(OnTop.X + 40, OnTop.Y + 10, PointerButton.Left, Modifiers.None);
        Assert.Single(picks); // no second pick
        Assert.True(cameraMoves > 0);
        Assert.NotEqual(before, _session.Camera.Pose);
    }

    [Fact]
    public void Orbiting_turns_about_the_point_under_the_cursor()
    {
        var pivot = new Vector3(2, 3, 5);
        var start = At(pivot);
        _session.PointerDown(start.X, start.Y, PointerButton.Left);
        for (var i = 1; i <= 10; i++)
        {
            _session.PointerMove(start.X + i * 8, start.Y - i * 3);
        }

        Assert.True(Vector2.Distance(start, At(pivot)) < 0.5f);
        _session.PointerUp(start.X + 80, start.Y - 30, PointerButton.Left, Modifiers.None);
    }

    [Fact]
    public void A_right_drag_pans()
    {
        var point = new Vector3(2, 3, 5);
        var start = At(point);
        _session.PointerDown(start.X, start.Y, PointerButton.Right);
        _session.PointerMove(start.X + 50, start.Y + 20);
        _session.PointerUp(start.X + 50, start.Y + 20, PointerButton.Right, Modifiers.None);
        Assert.True(Vector2.Distance(start + new Vector2(50, 20), At(point)) < 0.5f);
    }

    [Fact]
    public void The_wheel_zooms_towards_the_point_under_the_cursor()
    {
        var point = new Vector3(2, 3, 5);
        var start = At(point);
        var distance = Vector3.Distance(_session.Camera.Eye, point);
        _session.Wheel(start.X, start.Y, 1);
        Assert.True(Vector2.Distance(start, At(point)) < 0.5f);
        Assert.Equal(distance * 0.85f, Vector3.Distance(_session.Camera.Eye, point), distance * 1e-4f);
    }

    [Fact]
    public void Clicking_the_cubes_front_turns_the_camera_to_look_along_Y()
    {
        var (left, top, side) = ViewCube.Rect(W, 1);
        // Looking roughly along +Y, so the middle of the cube is its front face.
        _session.LookAlong(new Vector3(0.2f, 1, -0.1f), animate: false);
        var (x, y) = (left + side / 2.0, top + side / 2.0);
        Assert.Equal(new Vector3(0, -1, 0), ViewCube.Pick(_session.Camera, x, y, W, 1));

        var picks = 0;
        _session.Picked += (_, _) => picks++;
        _session.PointerDown(x, y, PointerButton.Left);
        _session.PointerUp(x, y, PointerButton.Left, Modifiers.None);
        Assert.Equal(0, picks); // the cube isn't the model
        Assert.True(_session.Animating);

        _time.Advance(ViewerSession.MoveTime / 2);
        _session.Render();
        Assert.True(_session.Animating);
        Assert.True(_session.FramePending); // the move asks for its next frame
        _time.Advance(ViewerSession.MoveTime);
        _session.Render();
        Assert.False(_session.Animating);
        Assert.True(Vector3.Distance(Vector3.UnitY, _session.Camera.Forward) < 1e-5f);
    }

    [Fact]
    public void Fitting_all_animates_to_the_whole_scene()
    {
        _session.Wheel(400, 300, 5);
        _session.Wheel(400, 300, 5);
        _session.FitAll();
        _time.Advance(ViewerSession.MoveTime);
        _session.Render();
        foreach (var corner in _session.Scene.Bounds.Corners())
        {
            Assert.InRange(At(corner).X, 0, W);
        }
    }

    [Fact]
    public void A_frame_draws_every_face_then_the_highlighted_ones_over_them()
    {
        var face = 2;
        _session.Highlighted = new HashSet<ElementRef> { new("box", ElementKind.Face, face) };
        _gl.Calls.Clear();
        _session.Render();
        var draws = _gl.Calls.Where(c => c.StartsWith("DrawElements")).ToList();
        Assert.Equal($"DrawElements 4 {Box.Indices.Length} 0", draws[0]);
        var first = Box.FaceTriangles[face];
        Assert.Equal($"DrawElements 4 {(Box.FaceTriangles[face + 1] - first) * 3} {first * 3}", draws[1]);
    }

    [Fact]
    public void Highlighted_edges_are_drawn_thick()
    {
        _session.Highlighted = new HashSet<ElementRef> { new("box", ElementKind.Edge, 0) };
        _gl.Calls.Clear();
        _session.Render();
        // One segment: two triangles of six vertices.
        Assert.Contains(_gl.Calls, c => c == "DrawArrays 4 0 6");
    }

    [Fact]
    public void Hidden_items_are_neither_drawn_nor_picked()
    {
        _session.Hidden = new HashSet<string> { "box" };
        _gl.Calls.Clear();
        _session.Render();
        Assert.DoesNotContain(_gl.Calls, c => c.StartsWith("DrawElements"));
        Assert.Null(_session.PickAt(OnTop.X, OnTop.Y, ElementKinds.All).Top);
    }

    [Fact]
    public void A_new_scene_frees_the_items_it_no_longer_has()
    {
        _session.Render();
        var live = _gl.LiveVertexArrays.Count;
        _session.Scene = new SceneModel([SceneItem.FromShape("ball", new Sphere(5))]);
        _session.Render();
        Assert.Equal(live, _gl.LiveVertexArrays.Count); // the box's faces and edges out, the ball's in
        Assert.Contains(_gl.Calls, c => c.StartsWith("DeleteVertexArray"));
    }

    [Fact]
    public void An_OpenGL_error_stops_the_drawing_and_says_so()
    {
        string? failed = null;
        _session.Failed += f => failed = f;
        _gl.Error = 0x502;
        _session.Scene = _session.Scene.With(SceneItem.FromShape("ball", new Sphere(5))); // uploading checks for errors
        _session.Render();
        Assert.NotNull(failed);
        Assert.Contains("0x502", failed);
        Assert.Equal(failed, _session.Failure);

        _gl.Calls.Clear();
        _session.Render(); // nothing more is drawn: wrong must be loud, not shown
        Assert.Empty(_gl.Calls);
    }

    [Fact]
    public void A_click_on_the_toolbar_is_for_the_toolbar_not_the_model()
    {
        var clicked = new List<string>();
        var picks = 0;
        _session.ToolbarClicked += clicked.Add;
        _session.Picked += (_, _) => picks++;
        var before = _session.Camera.Pose;
        _session.SetToolbar([new("fillet", "Fillet"), new("chamfer", "Chamfer")], new Vector3(2, 3, 5));
        var layout = Assert.NotNull(_session.ToolbarLayout());
        var button = layout.Buttons[1];
        var (x, y) = (button.X + 5, button.Y + 5);

        _session.PointerDown(x, y, PointerButton.Left);
        _session.PointerMove(x + 2, y + 1); // a wobble doesn't orbit
        _session.PointerUp(x + 2, y + 1, PointerButton.Left, Modifiers.None);
        Assert.Equal(["chamfer"], clicked);
        Assert.Equal(0, picks);
        Assert.Equal(before, _session.Camera.Pose);

        // Pressed on one button and released off it: nothing.
        _session.PointerDown(x, y, PointerButton.Left);
        _session.PointerUp(layout.Bar.X - 20, layout.Bar.Y - 20, PointerButton.Left, Modifiers.None);
        Assert.Single(clicked);
    }

    [Fact]
    public void The_toolbar_sits_beside_its_point_inside_the_view_and_is_drawn()
    {
        var anchor = new Vector3(2, 3, 5);
        _session.SetToolbar([new("a", "A"), new("b", "B"), new("c", "C")], anchor);
        var layout = Assert.NotNull(_session.ToolbarLayout());
        var at = At(anchor);
        Assert.True(layout.Bar.X >= at.X && layout.Bar.Y >= at.Y);           // below and right of the point
        Assert.True(layout.Bar.X + layout.Bar.Width <= W && layout.Bar.Y + layout.Bar.Height <= H);

        _gl.Calls.Clear();
        _session.Render();
        Assert.Equal(5, _gl.Calls.Count(c => c == "DrawArrays 4 0 6" )); // the edge, the bar, three buttons

        _session.SetToolbar([], null);
        Assert.Null(_session.ToolbarLayout());
    }

    [Fact]
    public void A_shader_that_wont_compile_is_a_failure_not_a_blank_view()
    {
        var gl = new RecordingGl { BadShader = "gl_PointCoord" };
        var session = new ViewerSession();
        string? failed = null;
        session.Failed += f => failed = f;
        session.GlReady(gl);
        Assert.Contains("doesn't compile", failed);
    }
}
