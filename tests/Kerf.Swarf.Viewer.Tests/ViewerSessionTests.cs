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
    public void A_click_picks_and_a_right_drag_orbits()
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
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Right);
        _session.PointerMove(OnTop.X + 40, OnTop.Y + 10);
        _session.PointerUp(OnTop.X + 40, OnTop.Y + 10, PointerButton.Right, Modifiers.None);
        Assert.Single(picks); // no second pick
        Assert.True(cameraMoves > 0);
        Assert.NotEqual(before, _session.Camera.Pose);
    }

    [Fact]
    public void Orbiting_turns_about_the_point_under_the_cursor()
    {
        var pivot = new Vector3(2, 3, 5);
        var start = At(pivot);
        var yaw = _session.Camera.Pose.Yaw;
        _session.PointerDown(start.X, start.Y, PointerButton.Right);
        for (var i = 1; i <= 10; i++)
        {
            _session.PointerMove(start.X + i * 8, start.Y - i * 3);
        }

        Assert.NotEqual(yaw, _session.Camera.Pose.Yaw);
        Assert.True(Vector2.Distance(start, At(pivot)) < 0.5f);
        _session.PointerUp(start.X + 80, start.Y - 30, PointerButton.Right, Modifiers.None);
    }

    [Fact]
    public void A_middle_drag_pans()
    {
        var point = new Vector3(2, 3, 5);
        var start = At(point);
        _session.PointerDown(start.X, start.Y, PointerButton.Middle);
        _session.PointerMove(start.X + 50, start.Y + 20);
        _session.PointerUp(start.X + 50, start.Y + 20, PointerButton.Middle, Modifiers.None);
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
    public void An_exploded_item_is_drawn_and_box_picked_where_its_moved_to_and_faced_from_there()
    {
        // An exploded view (docs/picking-and-seeing.md, part 3): the shaders add each item's offset, faces and edges alike.
        var moving = _gl.Shaders.Where(sh => sh.Contains("uniform vec3 offset")).ToList();
        Assert.Equal(2, moving.Count); // the mesh's and the edges' (highlights are moved as they're built)
        Assert.All(moving, sh => Assert.Contains("world = position + offset", sh));
        _session.Scene = _session.Scene.WithOffsets(new Dictionary<string, Vector3> { ["box"] = new(0, 0, 40) });
        _gl.Calls.Clear();
        _session.Render();
        Assert.Contains(_gl.Calls, c => c == "Colour 0.00 0.00 40.00"); // set before its faces and edges are drawn
        // The view cube's outline, drawn last with the edges' program, isn't moved with the last item.
        var outline = _gl.Calls.FindLastIndex(c => c.StartsWith("DrawArrays 1 "));
        Assert.Equal("Colour 0.00 0.00 0.00", _gl.Calls.Take(outline).Last(c => c.StartsWith("Colour")));

        _session.FitAll(animate: false);
        var top = At(new Vector3(2, 3, 45)); // the top face, where it's drawn
        var box = new PixelRect(top.X - 3, top.Y - 3, 6, 6);
        Assert.Contains(_session.InBox(box, inside: false), e => e is { Item: "box", Kind: ElementKind.Face });
        Assert.True(_session.FaceOn(top.X, top.Y));
        Settle();
        Assert.True(_session.Camera.Forward.Z < -0.99f); // looking straight down on the moved top
    }

    [Fact]
    public void Marks_are_drawn_thick_in_their_own_colours_and_notes_where_their_points_are()
    {
        // A host's marks and notes (a sketch's geometry and symbols, C20 part 2).
        _session.Marks = [new Mark(new Vector3(0, 0, 5), new Vector3(10, 0, 5), new Vector3(0.1f, 0.42f, 0.9f)), new Mark(Vector3.Zero, Vector3.UnitY, Vector3.One)];
        _session.Notes = [new Note(new Vector3(5, 0, 5), "H", new Vector3(0.86f, 0.16f, 0.12f))];
        _gl.Calls.Clear();
        _session.Render();
        Assert.Contains(_gl.Calls, c => c == "DrawArrays 4 0 12"); // two marks: two thick segments
        Assert.Contains(_gl.Calls, c => c == "Colour 0.86 0.16 0.12"); // the note's edge

        _session.Marks = [];
        _session.Notes = [];
        _gl.Calls.Clear();
        _session.Render();
        Assert.DoesNotContain(_gl.Calls, c => c == "DrawArrays 4 0 12");
        Assert.DoesNotContain(_gl.Calls, c => c == "Colour 0.86 0.16 0.12");
    }

    [Fact]
    public void With_a_drawing_plane_a_click_is_a_point_on_it_and_not_a_pick()
    {
        // Sketch mode (C20, part 3): the box's top is at z = 5; draw on the plane through it.
        _session.DrawingPlane = new System.Numerics.Plane(Vector3.UnitZ, -5);
        Vector3? clicked = null;
        PickResult? picked = null;
        _session.PlaneClicked += (p, _) => clicked = p;
        _session.Picked += (p, _) => picked = p;
        var target = At(new Vector3(2, 3, 5));
        _session.PointerDown(target.X, target.Y, PointerButton.Left);
        _session.PointerUp(target.X, target.Y, PointerButton.Left, Modifiers.None);
        Assert.Null(picked);
        var point = Assert.NotNull(clicked);
        Assert.Equal(2, point.X, 2);
        Assert.Equal(3, point.Y, 2);
        Assert.Equal(5, point.Z, 3);
        Assert.InRange(_session.WorldPerPixel(point), 1e-3f, 1f);
    }

    [Fact]
    public void A_grab_on_the_drawing_plane_drags_instead_of_orbiting_and_a_press_without_moving_is_still_a_click()
    {
        _session.DrawingPlane = new System.Numerics.Plane(Vector3.UnitZ, -5);
        _session.CanGrab = _ => true;
        var dragged = new List<Vector3>();
        (Vector3? At, bool Moved)? dropped = null;
        var clicks = 0;
        _session.PlaneDragged += dragged.Add;
        _session.PlaneDropped += (at, moved, _) => dropped = (at, moved);
        _session.PlaneClicked += (_, _) => clicks++;
        var pose = _session.Camera.Pose;
        var a = At(new Vector3(0, 0, 5));
        var b = At(new Vector3(8, 4, 5));
        _session.PointerDown(a.X, a.Y, PointerButton.Left);
        _session.PointerMove(b.X, b.Y);
        _session.PointerUp(b.X, b.Y, PointerButton.Left, Modifiers.None);
        Assert.Equal(pose, _session.Camera.Pose); // no orbit
        Assert.Equal(8, Assert.Single(dragged).X, 2);
        Assert.True(dropped?.Moved);
        Assert.Equal(0, clicks);

        _session.PointerDown(a.X, a.Y, PointerButton.Left);
        _session.PointerUp(a.X, a.Y, PointerButton.Left, Modifiers.None);
        Assert.False(dropped?.Moved);
        Assert.Equal(1, clicks);
    }

    /// <summary>A double-click on the drawing plane, on something grabbed (a dimension's value) or not, is said after its
    /// second click, so sketch mode can open a dimension to type over; two clicks further apart in time are two clicks.</summary>
    [Fact]
    public void Two_quick_clicks_on_the_drawing_plane_are_a_double_click_and_two_slow_ones_are_not()
    {
        _session.DrawingPlane = new System.Numerics.Plane(Vector3.UnitZ, -5);
        _session.CanGrab = _ => true;
        var (clicks, doubles) = (0, 0);
        _session.PlaneClicked += (_, _) => clicks++;
        _session.PlaneDoubleClicked += _ => doubles++;
        var a = At(new Vector3(2, 3, 5));
        void Click()
        {
            _session.PointerDown(a.X, a.Y, PointerButton.Left);
            _session.PointerUp(a.X, a.Y, PointerButton.Left, Modifiers.None);
        }

        Click();
        _time.Advance(TimeSpan.FromMilliseconds(150));
        Click();
        Assert.Equal((2, 1), (clicks, doubles));

        _time.Advance(TimeSpan.FromSeconds(1));
        Click();
        _time.Advance(ViewerSession.DoubleClick + TimeSpan.FromMilliseconds(1));
        Click();
        Assert.Equal((4, 1), (clicks, doubles));
    }

    /// <summary>The toolbar's buttons are as wide as their longest label needs, and wrap onto more rows rather than run
    /// out of a narrow view: sketch mode offers seven things for two points.</summary>
    [Fact]
    public void The_toolbars_buttons_fit_their_labels_and_wrap_to_stay_in_the_view()
    {
        Assert.Equal(Toolbar.ButtonWidth, Toolbar.WidthFor(["Fillet", "Chamfer"]));
        var wide = Toolbar.WidthFor(["↔ Horizontal distance"]);
        Assert.True(wide > Toolbar.ButtonWidth && wide <= Toolbar.WidestButton);
        var (bar, buttons) = Toolbar.Layout(new Vector2(100, 100), 7, 500, 400, 1, wide);
        Assert.True(bar.X + bar.Width <= 500);
        Assert.All(buttons, b => Assert.True(b.X >= bar.X && b.X + b.Width <= bar.X + bar.Width && b.Y + b.Height <= bar.Y + bar.Height));
        Assert.True(buttons.Select(b => b.Y).Distinct().Count() > 1);
    }

    /// <summary>Each mark is drawn at its own weight and dashes, so a sketch's lines are told apart by more than their
    /// colour (C16): a run of marks for each, its width and dash length set for its draw.</summary>
    [Fact]
    public void Marks_are_drawn_at_their_own_weight_and_dashes()
    {
        var colour = new Vector3(0.1f, 0.42f, 0.9f);
        _session.Marks =
        [
            new Mark(new Vector3(0, 0, 5), new Vector3(10, 0, 5), colour) { Width = 1.5f, Dash = 7 },
            new Mark(new Vector3(10, 0, 5), new Vector3(10, 10, 5), colour) { Width = 1.5f, Dash = 7, Along = 10 },
            new Mark(new Vector3(0, 10, 5), new Vector3(10, 10, 5), colour) { Width = 3.5f },
        ];
        _gl.Calls.Clear();
        _gl.DrawUniforms.Clear();
        _session.Render();
        var draws = _gl.Calls.Where(c => c.StartsWith("Draw", StringComparison.Ordinal)).ToList();
        var dashed = _gl.DrawUniforms[draws.IndexOf("DrawArrays 4 0 12")];
        Assert.Equal((1.5f, 7f), (dashed["width"], dashed["dashed"]));
        var solid = _gl.DrawUniforms[draws.IndexOf("DrawArrays 4 12 6")];
        Assert.Equal((3.5f, 0f), (solid["width"], solid["dashed"]));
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
    public void An_item_with_no_faces_draws_no_triangles()
    {
        // A curve (C10) has edges but no faces. Its face buffer has no indices, and WebGL 2 refuses drawElements with
        // no index buffer bound, even for none: the browser said "OpenGL error 0x502" on the next upload.
        var line = new Kerf.Modeling.Line(new Kerf.Geometry.Point3D(0, 0, 0), new Kerf.Geometry.Point3D(20, 0, 0));
        _session.Scene = new SceneModel([SceneItem.FromShape("outline", line)]);
        _gl.Calls.Clear();
        _session.Render();
        Assert.DoesNotContain(_gl.Calls, c => c.StartsWith($"DrawElements {Kerf.Swarf.Viewer.Drawing.Gl.Triangles} 0 ", StringComparison.Ordinal));
        Assert.Contains(_gl.Calls, c => c.StartsWith("DrawArrays", StringComparison.Ordinal)); // its edge is drawn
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
    public void A_double_clicks_second_click_never_presses_a_toolbar_the_first_made_appear()
    {
        // The host shows the toolbar beside what a click picked, as Swarf does: a double-click where its first button then
        // appears is a double-click (the face is faced), never a press of the button; once the double-click's time has
        // passed, a click on the button presses it at once, and so does a click on it straight after a click elsewhere.
        var clicked = new List<string>();
        var picks = 0;
        _session.ToolbarClicked += clicked.Add;
        var anchor = new Vector3(2, 3, 5);
        _session.SetToolbar([new("extrude", "Extrude")], anchor);
        var button = Assert.NotNull(_session.ToolbarLayout()).Buttons[0];
        var (x, y) = (button.X + button.Width / 2, button.Y + button.Height / 2);
        Assert.Equal(ElementKind.Face, _session.PickAt(x, y, ElementKinds.All).Top?.Element.Kind); // the model is there too
        _session.SetToolbar([], null);
        _session.Picked += (_, _) =>
        {
            picks++;
            _session.SetToolbar([new("extrude", "Extrude")], anchor);
        };

        var before = _session.Camera.Pose;
        for (var i = 0; i < 2; i++)
        {
            _session.PointerDown(x, y, PointerButton.Left);
            _session.PointerUp(x, y, PointerButton.Left, Modifiers.None);
        }

        Assert.Empty(clicked);
        Assert.Equal(1, picks);
        Assert.NotEqual(before, _session.Destination); // faced

        _time.Advance(ViewerSession.DoubleClick + TimeSpan.FromMilliseconds(1));
        var at = Assert.NotNull(_session.ToolbarLayout()).Buttons[0];
        _session.PointerDown(at.X + 2, at.Y + 2, PointerButton.Left);
        _session.PointerUp(at.X + 2, at.Y + 2, PointerButton.Left, Modifiers.None);
        Assert.Equal(["extrude"], clicked);

        // A click on the model away from it, then straight away a click on the button: pressed, no wait.
        var away = At(new Vector3(-12, -7, 5));
        Assert.False(at.Contains(away.X, away.Y));
        _session.PointerDown(away.X, away.Y, PointerButton.Left);
        _session.PointerUp(away.X, away.Y, PointerButton.Left, Modifiers.None);
        at = Assert.NotNull(_session.ToolbarLayout()).Buttons[0];
        _session.PointerDown(at.X + 2, at.Y + 2, PointerButton.Left);
        _session.PointerUp(at.X + 2, at.Y + 2, PointerButton.Left, Modifiers.None);
        Assert.Equal(["extrude", "extrude"], clicked);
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

    // ----- Step 8: picking and seeing

    private PixelRect Around(Vector3 a, Vector3 b, float margin = 6)
    {
        var (p, q) = (At(a), At(b));
        return new PixelRect(MathF.Min(p.X, q.X) - margin, MathF.Min(p.Y, q.Y) - margin, MathF.Abs(p.X - q.X) + 2 * margin, MathF.Abs(p.Y - q.Y) + 2 * margin);
    }

    [Fact]
    public void A_box_selects_what_is_wholly_inside_or_what_it_crosses()
    {
        _session.Filter = ElementKinds.Vertices | ElementKinds.Edges;
        // Around one top edge of the box, from (−15, 10, 5) to (15, 10, 5): inside, just that edge and its two corners.
        var box = Around(new Vector3(-15, 10, 5), new Vector3(15, 10, 5));
        var inside = _session.InBox(box, inside: true);
        // The edge and its two corners are in it; in perspective another corner may fall inside the box too, but
        // everything reported must be wholly inside it on screen.
        Assert.Contains(inside, e => e.Kind == ElementKind.Edge && Box.BoundsOf(ElementKind.Edge, e.Index) is { Min.Y: 10, Max.Y: 10, Min.Z: 5, Max.Z: 5 });
        Assert.Contains(inside, e => e.Kind == ElementKind.Vertex && Box.Points[e.Index] == new Vector3(-15, 10, 5));
        Assert.Contains(inside, e => e.Kind == ElementKind.Vertex && Box.Points[e.Index] == new Vector3(15, 10, 5));
        foreach (var v in inside.Where(e => e.Kind == ElementKind.Vertex))
        {
            var p = At(Box.Points[v.Index]);
            Assert.True(box.Contains(p.X, p.Y));
        }

        // Crossing: also the edges that run out of it from those corners.
        var crossing = _session.InBox(box, inside: false);
        Assert.True(crossing.Count(e => e.Kind == ElementKind.Edge) > 1);
        Assert.Superset(inside.ToHashSet(), crossing.ToHashSet());
    }

    [Fact]
    public void Shift_and_drag_is_a_box_selection_not_an_orbit()
    {
        var picks = new List<IReadOnlySet<ElementRef>>();
        _session.BoxPicked += (set, _) => picks.Add(set);
        var before = _session.Camera.Pose;
        _session.PointerDown(10, 10, PointerButton.Left, Modifiers.Shift);
        _session.PointerMove(W - 10, H - 10);
        _session.PointerUp(W - 10, H - 10, PointerButton.Left, Modifiers.Shift);
        Assert.Equal(before, _session.Camera.Pose);
        var all = Assert.Single(picks);
        Assert.Equal(6 + 12 + 8, all.Count); // left to right over everything: every face, edge and vertex
    }

    [Fact]
    public void Shift_held_from_the_press_and_let_go_without_moving_is_a_click_with_shift_not_a_box()
    {
        // As a hand does it: Shift goes down first, then the button. The guide's "Shift+click adds or removes" needs a
        // click, every time; only a Shift+drag is a box.
        var picks = new List<(PickResult, Modifiers)>();
        var boxes = 0;
        _session.Picked += (p, m) => picks.Add((p, m));
        _session.BoxPicked += (_, _) => boxes++;
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Left, Modifiers.Shift);
        _session.PointerUp(OnTop.X + 1, OnTop.Y, PointerButton.Left, Modifiers.Shift);
        var (pick, modifiers) = Assert.Single(picks);
        Assert.Equal(ElementKind.Face, pick.Top!.Value.Element.Kind);
        Assert.Equal(Modifiers.Shift, modifiers);
        Assert.Equal(0, boxes);

        // A second Shift+click straight after is a click again, never half of a double-click.
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Left, Modifiers.Shift);
        _session.PointerUp(OnTop.X, OnTop.Y, PointerButton.Left, Modifiers.Shift);
        Assert.Equal(2, picks.Count);
    }

    [Fact]
    public void A_double_click_the_host_takes_doesnt_turn_the_view_and_one_it_leaves_faces_the_surface()
    {
        // The host is asked first, with what is under the pointer (Swarf enters sketch mode on a sketch's lines); only
        // where it doesn't take it does the view face the surface, as a double-click always has.
        var asked = new List<PickResult>();
        var take = true;
        _session.DoubleClickTaken = pick =>
        {
            asked.Add(pick);
            return take;
        };
        var picks = 0;
        _session.Picked += (_, _) => picks++;
        var before = _session.Camera.Pose;
        void DoubleClick()
        {
            for (var i = 0; i < 2; i++)
            {
                _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Left);
                _session.PointerUp(OnTop.X, OnTop.Y, PointerButton.Left, Modifiers.None);
            }
        }

        DoubleClick();
        Assert.Equal(1, picks); // the first click picked; the second was the double-click's
        Assert.Equal(ElementKind.Face, Assert.Single(asked).Top!.Value.Element.Kind);
        Assert.Equal(before, _session.Camera.Pose);

        take = false;
        _time.Advance(ViewerSession.DoubleClick + TimeSpan.FromMilliseconds(1));
        DoubleClick();
        Assert.Equal(2, asked.Count);
        Assert.NotEqual(before, _session.Destination);
    }

    [Fact]
    public void With_double_clicks_off_a_quick_second_click_picks_again_and_doesnt_turn_the_view()
    {
        // Choosing edges in the app turns double-clicks off: a second click on one picked takes it away.
        _session.DoubleClickFaces = false;
        var picks = new List<PickResult>();
        _session.Picked += (p, _) => picks.Add(p);
        var before = _session.Camera.Pose;
        for (var i = 0; i < 2; i++)
        {
            _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Left);
            _session.PointerUp(OnTop.X, OnTop.Y, PointerButton.Left, Modifiers.None);
        }

        Assert.Equal(2, picks.Count);
        Assert.Equal(before, _session.Camera.Pose);
    }

    [Fact]
    public void What_the_section_cuts_away_cant_be_picked_and_the_caps_are_drawn()
    {
        _session.Section = new SectionPlane(Vector3.UnitZ, 0); // keep z <= 0
        var hit = _session.PickAt(OnTop.X, OnTop.Y, ElementKinds.Faces).Top!.Value;
        Assert.True(hit.Point.Z <= 1e-3f); // not the top face at z = 5: it is cut away

        _gl.Calls.Clear();
        _session.Render();
        Assert.Contains($"Enable {Drawing.Gl.StencilTest}", _gl.Calls);
        Assert.Contains($"StencilFunc {Drawing.Gl.NotEqual} 0", _gl.Calls); // the cap, where the count isn't zero
    }

    [Fact]
    public void Dragging_the_section_handle_moves_the_plane()
    {
        SectionPlane? heard = null;
        _session.SectionChanged += p => heard = p;
        _session.Section = new SectionPlane(Vector3.UnitZ, 0);
        _session.Render();
        var r = Assert.NotNull(_session.SectionHandle());
        var (x, y) = (r.X + r.Width / 2, r.Y + r.Height / 2);
        _session.PointerDown(x, y, PointerButton.Left);
        _session.PointerMove(x, y - 40); // up the screen: up Z
        _session.PointerUp(x, y - 40, PointerButton.Left, Modifiers.None);
        Assert.NotNull(heard);
        Assert.True(heard!.Value.Offset > 0.5f);
        Assert.True(heard.Value.Offset <= 5f); // no further than the model
    }

    [Fact]
    public void A_section_box_cuts_away_whats_outside_it_and_caps_each_face()
    {
        // The box is 30 × 20 × 10 about the origin; the section box keeps z ≤ 2, and everything else round it.
        _session.SectionBox = new SectionBox(new Vector3(-20, -20, -20), new Vector3(20, 20, 2));
        var hit = _session.PickAt(OnTop.X, OnTop.Y, ElementKinds.Faces).Top!.Value;
        Assert.True(hit.Point.Z <= 2 + 1e-3f); // the top face at z = 5 is cut away
        Assert.Equal(6, _session.SectionHandles().Count);

        _gl.Calls.Clear();
        _session.Render();
        Assert.Equal(6, _gl.Calls.Count(c => c == $"Clear {Drawing.Gl.StencilBufferBit}")); // each face's caps counted afresh
    }

    [Fact]
    public void Dragging_a_section_box_handle_moves_that_face_and_not_past_the_one_opposite()
    {
        SectionBox? heard = null;
        _session.SectionBoxChanged += b => heard = b;
        _session.SectionBox = new SectionBox(new Vector3(-20, -20, -20), new Vector3(20, 20, 20));
        _session.Render();
        var top = Assert.NotNull(_session.SectionHandles()[4]); // +Z
        var (x, y) = (top.X + top.Width / 2, top.Y + top.Height / 2);
        _session.PointerDown(x, y, PointerButton.Left);
        _session.PointerMove(x, y + 60); // down the screen: down Z
        _session.PointerUp(x, y + 60, PointerButton.Left, Modifiers.None);
        var moved = Assert.NotNull(heard);
        Assert.True(moved.Max.Z < 20);
        Assert.Equal(new Vector3(-20, -20, -20), moved.Min); // only that face

        var box = new SectionBox(new Vector3(0, 0, 0), new Vector3(10, 10, 10));
        Assert.Equal(1, box.WithFace(4, -50, gap: 1).Max.Z); // the top can't go below the bottom
        Assert.Equal(9, box.WithFace(5, -50, gap: 1).Min.Z); // nor the bottom above the top (−Z's offset is −z)
    }

    [Fact]
    public void Peeled_faces_arent_drawn_or_picked_and_what_is_behind_shows()
    {
        var top = _session.PickAt(OnTop.X, OnTop.Y, ElementKinds.Faces).Top!.Value.Element;
        _session.Peeled = new HashSet<ElementRef> { top };
        Assert.NotEqual(top, _session.PickAt(OnTop.X, OnTop.Y, ElementKinds.Faces).Top!.Value.Element);

        _gl.Calls.Clear();
        _session.Render();
        var faceDraws = _gl.Calls.Count(c => c.StartsWith("DrawElements 4", StringComparison.Ordinal));
        Assert.True(faceDraws >= 1);
        Assert.DoesNotContain($"DrawElements 4 {Box.Indices.Length} 0", _gl.Calls); // not all in one call
    }

    [Fact]
    public void Ghosted_items_are_drawn_blended_and_cant_be_picked()
    {
        _session.Ghosts = new Dictionary<string, Drawing.Ghost> { ["box"] = new Vector3(1, 0, 0) };
        Assert.Null(_session.PickAt(OnTop.X, OnTop.Y, ElementKinds.All).Top);
        _gl.Calls.Clear();
        _session.Render();
        Assert.Contains($"Enable {Drawing.Gl.Blend}", _gl.Calls);
    }

    [Fact]
    public void A_long_press_lists_everything_under_the_cursor_and_letting_go_on_an_entry_picks_it()
    {
        var picks = new List<PickResult>();
        _session.Picked += (p, _) => picks.Add(p);
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Left);
        _time.Advance(ViewerSession.LongPress);
        _session.Render();
        Assert.True(_session.StackOpen);
        var layout = Assert.NotNull(_session.StackLayout());
        Assert.Equal(2, layout.Rows.Length); // the top face, and the face the line of sight leaves by

        var second = layout.Rows[1];
        _session.PointerMove(second.X + 5, second.Y + 5);
        Assert.False(_session.Hover.Top!.Value.Visible); // hovering the hidden entry highlights it
        _session.PointerUp(second.X + 5, second.Y + 5, PointerButton.Left, Modifiers.None);
        var pick = Assert.Single(picks);
        Assert.False(pick.Top!.Value.Visible); // the hidden face behind, chosen from the list
        Assert.False(_session.StackOpen);
    }

    [Fact]
    public void Alt_and_the_wheel_open_the_list_and_step_through_it()
    {
        _session.Filter = ElementKinds.Faces;
        _session.Wheel(OnTop.X, OnTop.Y, 1, Modifiers.Alt);
        Assert.True(_session.StackOpen);
        var first = _session.Hover.Top!.Value.Element;
        _session.Wheel(OnTop.X, OnTop.Y, -1, Modifiers.Alt);
        Assert.NotEqual(first, _session.Hover.Top!.Value.Element);
        _session.PointerDown(5, 5, PointerButton.Left); // anywhere else closes it
        Assert.False(_session.StackOpen);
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

    // A Mac's OpenGL is desktop 4.1 and refuses GLSL ES, so the desktop head converts every shader (DesktopGl).
    [Fact]
    public void Every_shader_the_renderer_compiles_converts_to_desktop_glsl()
    {
        Assert.NotEmpty(_gl.Shaders);
        foreach (var shader in _gl.Shaders.Distinct())
        {
            var desktop = Desktop.DesktopGl.ToDesktopGlsl(shader);
            Assert.StartsWith("#version 330 core\n", desktop.ReplaceLineEndings("\n"));
            Assert.DoesNotContain(" es", desktop.Split('\n')[0]);
            Assert.Equal(shader.TrimStart()["#version 300 es".Length..], desktop["#version 330 core".Length..]);
        }
    }

    [Fact]
    public void A_shader_not_written_for_glsl_es_is_refused_not_passed_on() =>
        Assert.Throws<InvalidOperationException>(() => Desktop.DesktopGl.ToDesktopGlsl("#version 100\nvoid main() {}"));

    [Fact]
    public void A_double_click_on_a_face_turns_to_face_it_with_that_point_in_the_middle()
    {
        var picks = 0;
        _session.Picked += (_, _) => picks++;
        var point = new Vector3(-12, -10, 2); // on the front face, y = −10
        var at = At(point);
        var depth = Vector3.Dot(point - _session.Camera.Eye, _session.Camera.Forward);
        _session.PointerDown(at.X, at.Y, PointerButton.Left);
        _session.PointerUp(at.X, at.Y, PointerButton.Left, Modifiers.None);
        _time.Advance(TimeSpan.FromMilliseconds(150));
        _session.PointerDown(at.X, at.Y, PointerButton.Left);
        _session.PointerUp(at.X, at.Y, PointerButton.Left, Modifiers.None);
        Assert.Equal(1, picks); // the first click picked; the second faces the surface instead
        Assert.True(_session.Animating);

        _time.Advance(ViewerSession.MoveTime);
        _session.Render();
        Assert.True(Vector3.Distance(Vector3.UnitY, _session.Camera.Forward) < 1e-4f); // looking along +Y, at the front
        var middle = At(point);
        Assert.InRange(middle.X, W / 2f - 2, W / 2f + 2);
        Assert.InRange(middle.Y, H / 2f - 2, H / 2f + 2);
        Assert.Equal(depth, Vector3.Dot(point - _session.Camera.Eye, _session.Camera.Forward), 0.5f); // the zoom kept
    }

    [Fact]
    public void Two_slow_clicks_or_a_double_click_on_nothing_dont_move_the_view()
    {
        var picks = 0;
        _session.Picked += (_, _) => picks++;
        var start = _session.Camera.Pose;
        foreach (var wait in new[] { 0, 600 })
        {
            _time.Advance(TimeSpan.FromMilliseconds(wait));
            _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Left);
            _session.PointerUp(OnTop.X, OnTop.Y, PointerButton.Left, Modifiers.None);
        }

        Assert.Equal(2, picks);
        Assert.False(_session.Animating);
        Assert.False(_session.FaceOn(5, 5)); // empty space, top left
        Assert.Equal(start, _session.Camera.Pose);
    }

    private void Settle()
    {
        _time.Advance(ViewerSession.MoveTime);
        _session.Render();
    }

    private void Drag(PointerButton button, double dx, double dy)
    {
        _session.PointerDown(400, 300, button);
        _session.PointerMove(400 + dx / 2, 300 + dy / 2);
        _session.PointerMove(400 + dx, 300 + dy);
        _session.PointerUp(400 + dx, 300 + dy, button, Modifiers.None);
    }

    [Fact]
    public void Back_and_forward_step_through_the_views_as_a_browser_does()
    {
        var start = _session.Camera.Pose;
        Drag(PointerButton.Right, 80, 0); // an orbit
        var orbited = _session.Camera.Pose;
        _session.Wheel(400, 300, 1);
        _time.Advance(TimeSpan.FromMilliseconds(100));
        _session.Wheel(400, 300, 1); // the same run of zooming: one step
        var zoomed = _session.Camera.Pose;
        Assert.NotEqual(start, orbited);

        _session.Back();
        Settle();
        Assert.Equal(orbited, _session.Camera.Pose);
        _session.Back();
        Settle();
        Assert.Equal(start, _session.Camera.Pose);
        Assert.False(_session.CanGoBack);

        _session.Forward();
        Settle();
        Assert.Equal(orbited, _session.Camera.Pose);
        _session.Forward();
        Settle();
        Assert.Equal(zoomed, _session.Camera.Pose);
        Assert.False(_session.CanGoForward);

        // Going back, then changing the view, forgets what was gone back from.
        _session.Back();
        Settle();
        Drag(PointerButton.Right, 0, 40); // a pan
        Assert.False(_session.CanGoForward);
        _session.Back();
        Settle();
        Assert.Equal(orbited, _session.Camera.Pose);
    }

    [Fact]
    public void A_fit_or_a_view_cube_click_is_a_step_and_a_click_isnt()
    {
        var start = _session.Camera.Pose;
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Left);
        _session.PointerUp(OnTop.X, OnTop.Y, PointerButton.Left, Modifiers.None); // a pick: no step
        Assert.False(_session.CanGoBack);

        _session.LookAlong(-Vector3.UnitZ);
        Settle();
        _session.Back(); // during or after the move, back is where it started
        Settle();
        Assert.Equal(start, _session.Camera.Pose);
    }
}
