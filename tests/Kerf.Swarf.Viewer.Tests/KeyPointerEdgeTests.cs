using System.Numerics;
using Kerf.Modeling;
using Kerf.Swarf.Scene;
using Xunit;

namespace Kerf.Swarf.Viewer.Tests;

/// <summary>
/// The keyboard pointer at its edges (pick by keys, piece A's review): a mouse's press under way, what's drawn over the
/// model, J's places going stale, a resize and a new scale, a box against the mouse's at every place a press is something
/// else's, and the double-click and slop rules each pinned, so a change that loosens one fails here.
/// </summary>
public sealed class KeyPointerEdgeTests
{
    private const int W = 800, H = 600;

    private readonly ManualTime _time = new();

    private ViewerSession Made(double scale = 1)
    {
        var session = new ViewerSession(labels: null, time: _time);
        session.Resize((int)(W * scale), (int)(H * scale), scale);
        session.GlReady(new RecordingGl());
        session.Scene = new SceneModel([SceneItem.FromShape("box", new Box(30, 20, 10))]);
        return session;
    }

    private static Vector2 At(ViewerSession s, Vector3 p) => s.Camera.Project(p, s.Width, s.Height)!.Value;

    private static void Walk(ViewerSession s, double x, double y)
    {
        for (var guard = 0; guard < 400; guard++)
        {
            var at = s.PointerAt!.Value;
            var (dx, dy) = (x - at.X, y - at.Y);
            var step = ViewerSession.PointerStep * s.Scale;
            if (Math.Abs(dx) < step && Math.Abs(dy) < step)
            {
                return;
            }

            s.MoveKeyPointer(Math.Abs(dx) >= Math.Abs(dy) ? dx < 0 ? PointerWay.Left : PointerWay.Right : dy < 0 ? PointerWay.Up : PointerWay.Down);
        }

        Assert.Fail("The pointer never got there.");
    }

    // ----- A mouse's press under way is the mouse's (MUST 1)

    [Theory]
    [InlineData(PointerButton.Left)]
    [InlineData(PointerButton.Middle)]
    [InlineData(PointerButton.Right)]
    public void The_pointer_wont_come_out_while_a_mouse_button_is_held_and_the_drag_goes_on_as_it_was(PointerButton button)
    {
        var s = Made();
        var twin = Made();
        s.LeftDragIs = twin.LeftDragIs = () => LeftDrag.Box;
        var boxes = new List<(PixelRect, bool)?>();
        foreach (var v in new[] { s, twin })
        {
            v.PointerMove(100, 100);
            v.PointerDown(100, 100, button);
            v.PointerMove(200, 150);
        }

        Assert.False(s.ShowKeyPointer());
        Assert.False(s.KeyPointer);
        foreach (var v in new[] { s, twin })
        {
            v.PointerMove(260, 180);
            v.PointerUp(260, 180, button, Modifiers.None);
            boxes.Add(v.LastBox);
        }

        Assert.Equal(twin.Camera.Pose, s.Camera.Pose);
        Assert.Equal(boxes[1], boxes[0]);
        Assert.True(s.ShowKeyPointer()); // once it's let go
    }

    [Fact]
    public void The_pointer_wont_come_out_while_a_sketchs_point_is_dragged()
    {
        var s = Made();
        s.DrawingPlane = new System.Numerics.Plane(new Vector3(0, 0, 1), 0);
        s.CanGrab = _ => true;
        var drags = new List<Vector3>();
        s.PlaneDragged += drags.Add;
        s.PointerMove(100, 100);
        s.PointerDown(100, 100, PointerButton.Left);
        s.PointerMove(200, 100);
        var n = drags.Count;
        Assert.False(s.ShowKeyPointer());
        Assert.Equal(n, drags.Count);
    }

    [Fact]
    public void Nothing_of_the_pointers_acts_while_a_mouse_button_is_held()
    {
        var s = Made();
        s.PointerMove(W / 2.0, H / 2.0);
        s.ShowKeyPointer();
        s.PointerDown(W / 2.0, H / 2.0, PointerButton.Right);
        s.OpenStack(); // a host's key, while the right button is still down
        var stepped = s.StackStepped;
        Assert.True(s.StackOpen);
        Assert.False(s.StepStack(1));
        Assert.False(s.StackTo(1));
        Assert.False(s.ChooseStacked());
        Assert.False(s.KeyClick());
        s.CloseStack();
        Assert.False(s.StartKeyBox());
        Assert.False(s.EndKeyBox());
        Assert.Null(s.JumpToNext());
        Assert.Equal(0, s.MoveKeyPointer(PointerWay.Left));
        s.PointerUp(W / 2.0, H / 2.0, PointerButton.Right, Modifiers.None);
        Assert.Equal(0, stepped);
    }

    // ----- J lands only where a press is the view's and the hover is the element (MUST 2)

    public static TheoryData<string> Overlays => ["toolbar", "entry", "section", "grip", "level"];

    [Theory]
    [MemberData(nameof(Overlays))]
    public void J_never_lands_on_what_is_drawn_over_the_model_and_Enter_after_it_picks_what_it_landed_on(string overlay)
    {
        var s = Made();
        var picked = new List<ElementRef?>();
        var other = new List<string>();
        s.Picked += (p, _) => picked.Add(p.Top?.Element);
        s.ToolbarClicked += other.Add;
        s.GripPressed += (id, _) => other.Add(id);
        switch (overlay)
        {
            case "toolbar":
                s.SetToolbar([new ToolbarItem("fillet", "Fillet"), new ToolbarItem("chamfer", "Chamfer"), new ToolbarItem("a", "Aaaaaaaaaa"),
                              new ToolbarItem("b", "Bbbbbbbbbbbb")], new Vector3(0, 0, 5));
                break;
            case "entry":
                s.Entry = new EntryBox(new Vector3(0, 0, 5), "12.5", false);
                break;
            case "section":
                s.Section = new SectionPlane(Vector3.UnitZ, 4);
                break;
            case "grip":
                s.Grips = [new GripMark("a", GripShape.Arrow, new Vector3(0, 0, 5), Vector3.UnitX, 10)];
                break;
            case "level":
                s.Roll(15);
                break;
        }

        s.ShowKeyPointer();
        var jumps = 0;
        for (var i = 0; i < 40 && s.JumpToNext() is { } e; i++, jumps++)
        {
            var (x, y) = s.PointerAt!.Value;
            Assert.Equal(e, s.Hover.Top?.Element);
            Assert.False(s.ToolbarLayout() is { } bar && bar.Bar.Contains(x, y), $"{e} under the toolbar");
            Assert.Null(s.EntryAt(x, y));
            Assert.DoesNotContain(s.SectionHandles(), r => r is { } h && h.Contains(x, y));
            Assert.Null(s.GripAt(x, y));
            Assert.False(s.LevelButtonAt(x, y));
            Assert.Null(ViewCube.Pick(s.Camera, x, y, W, 1));

            _time.Advance(TimeSpan.FromSeconds(1));
            var before = picked.Count;
            Assert.True(s.KeyClick());
            Assert.Equal(e, Assert.Single(picked.Skip(before)));
            Assert.Empty(other);
        }

        Assert.True(jumps > 5, $"{jumps} jumps");
    }

    // ----- J's places follow every change (MUST 3)

    public static TheoryData<string> Changes => ["turn", "pan", "zoom", "roll", "filter", "hidden", "exploded", "section", "peeled", "resize"];

    [Theory]
    [MemberData(nameof(Changes))]
    public void J_works_its_places_out_afresh_after_any_change_of_the_camera_the_scene_or_what_is_shown(string change)
    {
        var s = Made();
        s.Filter = ElementKinds.Vertices;
        s.ShowKeyPointer();
        Assert.NotNull(s.JumpToNext());
        for (var i = 0; i < 3; i++)
        {
            switch (change)
            {
                case "turn": s.Turn(15, 0); break;
                case "pan": s.PanStep(40, 0); break;
                case "zoom": s.ZoomStep(-1); break;
                case "roll": s.Roll(15); break;
                case "filter": s.Filter = i % 2 == 0 ? ElementKinds.Edges : ElementKinds.Vertices; break;
                case "hidden": s.Hidden = new HashSet<string>(); break;
                case "exploded": s.Scene = s.Scene.WithOffsets(new Dictionary<string, Vector3> { ["box"] = new(5 * (i + 1), 0, 0) }); break;
                case "section": s.Section = new SectionPlane(Vector3.UnitZ, 4 - i); break;
                case "peeled": s.Peeled = new HashSet<ElementRef> { new("box", ElementKind.Face, i) }; break;
                case "resize": s.Resize(W - 50 * (i + 1), H, 1); break;
            }
        }

        var nulls = 0;
        for (var i = 0; i < 8; i++)
        {
            if (s.JumpToNext() is { } e)
            {
                Assert.Equal(e, s.Hover.Top?.Element);
                Assert.True(s.Filter.HasFlag(e.Kind switch { ElementKind.Face => ElementKinds.Faces, ElementKind.Edge => ElementKinds.Edges, _ => ElementKinds.Vertices }));
            }
            else
            {
                nulls++;
            }
        }

        Assert.Equal(0, nulls);
    }

    [Fact]
    public void J_comes_round_to_every_element_again_after_the_last()
    {
        var s = Made();
        s.Filter = ElementKinds.Faces;
        s.ShowKeyPointer();
        var seen = new List<ElementRef>();
        for (var i = 0; i < 9; i++)
        {
            seen.Add(s.JumpToNext()!.Value);
        }

        var distinct = seen.Distinct().Count();
        Assert.InRange(distinct, 2, 3);
        Assert.Equal(seen.Take(distinct), seen.Skip(distinct).Take(distinct));
    }

    // ----- Resizing and a new scale (SHOULD 2)

    [Fact]
    public void A_smaller_view_keeps_the_pointer_inside_and_finds_what_is_under_it_again()
    {
        var s = Made();
        s.ShowKeyPointer();
        s.Resize(400, 300, 1);
        var (x, y) = s.PointerAt!.Value;
        Assert.InRange(x, 0, 399);
        Assert.InRange(y, 0, 299);
        Assert.Equal(s.PickAt(x, y, s.Filter).Top?.Element, s.Hover.Top?.Element);
    }

    [Fact]
    public void A_new_scale_keeps_the_pointer_over_the_same_point_of_the_model()
    {
        var s = Made();
        s.ShowKeyPointer();
        Walk(s, At(s, new Vector3(2, 3, 5)).X, At(s, new Vector3(2, 3, 5)).Y);
        var (x, y) = s.PointerAt!.Value;
        var under = s.PickAt(x, y, ElementKinds.Faces).Top!.Value.Point;
        s.Resize(W * 2, H * 2, 2); // the same window on a screen of twice the density
        var (x2, y2) = s.PointerAt!.Value;
        Assert.Equal(x * 2, x2, 1e-6);
        Assert.Equal(y * 2, y2, 1e-6);
        var now = At(s, under);
        Assert.Equal(x2, now.X, 1.0);
        Assert.Equal(y2, now.Y, 1.0);
        Assert.Equal(s.PickAt(x2, y2, s.Filter).Top?.Element, s.Hover.Top?.Element);
    }

    // ----- A box by keys ends or drops with the hover found again (SHOULD 3), and starts only where a drag would box (SHOULD 4)

    [Fact]
    public void Dropping_or_taking_a_box_by_keys_finds_what_is_under_the_pointer_again()
    {
        foreach (var take in new[] { false, true })
        {
            var s = Made();
            s.PointerMove(W / 2.0, H / 2.0);
            s.ShowKeyPointer();
            Assert.True(s.StartKeyBox());
            for (var i = 0; i < 40; i++)
            {
                s.MoveKeyPointer(PointerWay.Left);
            }

            Assert.True(take ? s.EndKeyBox() : s.DropKeyBox());
            var (x, y) = s.PointerAt!.Value;
            Assert.Equal(s.PickAt(x, y, s.Filter).Top?.Element, s.Hover.Top?.Element);
        }
    }

    public static TheoryData<string> Takers => ["cube", "toolbar", "level", "section", "grip", "grab", "entry"];

    [Theory]
    [MemberData(nameof(Takers))]
    public void A_box_by_keys_starts_only_where_a_dragged_box_would_and_the_mouse_agrees(string place)
    {
        var s = Made();
        var twin = Made();
        (double X, double Y) from = (0, 0);
        foreach (var v in new[] { s, twin })
        {
            v.LeftDragIs = () => LeftDrag.Box;
            switch (place)
            {
                case "cube":
                    var (left, top, side) = ViewCube.Rect(W, 1);
                    from = (left + side / 2.0, top + side / 2.0);
                    break;
                case "toolbar":
                    v.SetToolbar([new ToolbarItem("fillet", "Fillet")], new Vector3(0, 0, 5));
                    var b = v.ToolbarLayout()!.Value.Buttons[0];
                    from = (b.X + b.Width / 2, b.Y + b.Height / 2);
                    break;
                case "level":
                    v.Roll(15);
                    var l = ViewCube.LevelRect(W, 1);
                    from = (l.X + l.Width / 2, l.Y + l.Height / 2);
                    break;
                case "section":
                    v.Section = new SectionPlane(Vector3.UnitZ, 4);
                    var h = v.SectionHandles()[0]!.Value;
                    from = (h.X + h.Width / 2, h.Y + h.Height / 2);
                    break;
                case "grip":
                    v.Grips = [new GripMark("a", GripShape.Arrow, new Vector3(0, 0, 5), Vector3.UnitX, 10)];
                    from = Enumerable.Range(0, W * H / 16).Select(i => (X: (i * 4) % W + 0.5, Y: (i * 4) / W * 4 + 0.5)).First(p => v.GripAt(p.X, p.Y) is not null);
                    break;
                case "grab":
                    v.DrawingPlane = new System.Numerics.Plane(new Vector3(0, 0, 1), 0);
                    v.CanGrab = _ => true;
                    from = (W / 2.0, H / 2.0);
                    break;
                case "entry":
                    v.Entry = new EntryBox(new Vector3(0, 0, 5), "12.5", false);
                    from = Enumerable.Range(0, W * H / 16).Select(i => (X: (i * 4) % W + 0.5, Y: (i * 4) / W * 4 + 0.5)).First(p => v.EntryAt(p.X, p.Y) is not null);
                    break;
            }
        }

        var mouseBoxes = 0;
        twin.BoxPicked += (_, _) => mouseBoxes++;
        twin.PointerMove(from.X, from.Y);
        twin.PointerDown(from.X, from.Y, PointerButton.Left);
        twin.PointerMove(from.X - 60, from.Y + 60);
        twin.PointerUp(from.X - 60, from.Y + 60, PointerButton.Left, Modifiers.None);
        Assert.Equal(0, mouseBoxes);

        s.PointerMove(from.X, from.Y);
        s.ShowKeyPointer();
        Assert.Equal(from, s.PointerAt);
        Assert.False(s.StartKeyBox(), place);

        // And away from it, on the model's face, both box.
        var face = At(s, new Vector3(-10, -5, 5));
        if (place is not "grab")
        {
            twin.PointerMove(face.X, face.Y);
            twin.PointerDown(face.X, face.Y, PointerButton.Left);
            twin.PointerMove(face.X + 60, face.Y + 60);
            twin.PointerUp(face.X + 60, face.Y + 60, PointerButton.Left, Modifiers.None);
            s.HideKeyPointer();
            s.PointerMove(face.X, face.Y);
            s.ShowKeyPointer();
            Assert.Equal(mouseBoxes == 1, s.StartKeyBox());
        }
    }

    // ----- The pointer put away with the mouse outside (SHOULD 5), and brought out with the list open (N4)

    [Fact]
    public void Put_away_with_the_mouse_outside_the_view_nothing_is_hovered()
    {
        var s = Made();
        s.PointerMove(W / 2.0, H / 2.0);
        s.PointerLeave();
        Assert.Null(s.Hover.Top);
        s.ShowKeyPointer();
        Assert.NotNull(s.Hover.Top);
        s.HideKeyPointer();
        Assert.Null(s.Hover.Top);

        // With the mouse over the view, the hover stays, as a still mouse's.
        s.PointerMove(W / 2.0, H / 2.0);
        s.ShowKeyPointer();
        s.HideKeyPointer();
        Assert.NotNull(s.Hover.Top);
    }

    [Fact]
    public void Brought_out_with_the_list_open_and_the_mouse_gone_it_goes_to_the_picks_middle()
    {
        var s = Made();
        s.PointerMove(W / 2.0, H / 2.0);
        s.OpenStack();
        s.PointerLeave();
        s.Highlighted = new HashSet<ElementRef> { new("box", ElementKind.Vertex, 0) };
        s.ShowKeyPointer();
        var corner = At(s, s.Scene.Find("box")!.Points[0]);
        Assert.Equal(corner.X, s.PointerAt!.Value.X, 0.01);
        Assert.Equal(corner.Y, s.PointerAt!.Value.Y, 0.01);
        Assert.True(s.StackOpen); // the list keeps what it has stepped to
    }

    // ----- The mouse during a box by keys (N3); keyboard moves never mark the mouse as over the view (N2)

    [Fact]
    public void A_mouse_move_or_press_during_a_box_by_keys_drops_it_taking_nothing()
    {
        foreach (var press in new[] { false, true })
        {
            var s = Made();
            var boxes = 0;
            s.BoxPicked += (_, _) => boxes++;
            s.ShowKeyPointer();
            Assert.True(s.StartKeyBox());
            s.MoveKeyPointer(PointerWay.Left);
            if (press)
            {
                s.PointerDown(10, 10, PointerButton.Right);
                s.PointerUp(10, 10, PointerButton.Right, Modifiers.None);
            }
            else
            {
                s.PointerMove(10, 10);
            }

            Assert.False(s.KeyBoxing);
            Assert.Equal(0, boxes);
            Assert.True(s.KeyPointer);
        }
    }

    [Fact]
    public void Moving_the_pointer_by_keys_never_counts_as_the_mouse_coming_over_the_view()
    {
        var s = Made();
        s.Highlighted = new HashSet<ElementRef> { new("box", ElementKind.Vertex, 0) };
        s.ShowKeyPointer();
        s.MoveKeyPointer(PointerWay.Left);
        s.HideKeyPointer();
        Assert.Null(s.Hover.Top); // the mouse never came: nothing hovered once it's away
        s.ShowKeyPointer();
        var corner = At(s, s.Scene.Find("box")!.Points[0]);
        Assert.Equal(corner.X, s.PointerAt!.Value.X, 0.01); // at the picks again, not where the keys left it
    }

    // ----- Rules pinned, each against the change that would loosen it (SHOULD 6)

    [Fact]
    public void A_key_click_straight_after_a_mouse_click_in_the_same_place_is_no_double_click()
    {
        var s = Made();
        var picks = 0;
        var taken = 0;
        s.Picked += (_, _) => picks++;
        s.DoubleClickTaken = _ => { taken++; return false; };
        var top = At(s, new Vector3(2, 3, 5));
        s.PointerMove(top.X, top.Y);
        s.ShowKeyPointer();
        var pose = s.Camera.Pose;
        s.PointerDown(top.X, top.Y, PointerButton.Left);
        s.PointerUp(top.X, top.Y, PointerButton.Left, Modifiers.None);
        _time.Advance(TimeSpan.FromMilliseconds(100));
        Assert.True(s.KeyClick());
        Assert.Equal(2, picks);
        Assert.Equal(0, taken);
        Assert.Equal(pose, s.Camera.Pose);
    }

    [Fact]
    public void A_key_click_on_the_toolbar_straight_after_a_mouse_click_there_presses_the_button()
    {
        var s = Made();
        var pressed = new List<string>();
        s.ToolbarClicked += pressed.Add;
        s.SetToolbar([new ToolbarItem("fillet", "Fillet")], new Vector3(0, 0, 5));
        var b = s.ToolbarLayout()!.Value.Buttons[0];
        var (x, y) = (b.X + b.Width / 2.0, b.Y + b.Height / 2.0);
        s.SetToolbar([], null);
        s.PointerMove(x, y);
        s.ShowKeyPointer();
        s.PointerDown(x, y, PointerButton.Left);
        s.PointerUp(x, y, PointerButton.Left, Modifiers.None); // a plain click there, on the model, as the toolbar appears
        s.SetToolbar([new ToolbarItem("fillet", "Fillet")], new Vector3(0, 0, 5));
        _time.Advance(TimeSpan.FromMilliseconds(100));
        Assert.True(s.KeyClick());
        Assert.Equal(["fillet"], pressed);
    }

    [Fact]
    public void A_box_by_keys_whose_corners_are_level_takes_what_is_wholly_inside_as_the_mouses_does()
    {
        var s = Made();
        var twin = Made();
        (IReadOnlySet<ElementRef> Box, Modifiers Keys)? byKey = null, byMouse = null;
        s.BoxPicked += (b, m) => byKey = (b, m);
        twin.BoxPicked += (b, m) => byMouse = (b, m);
        twin.LeftDragIs = () => LeftDrag.Box;
        s.PointerMove(W / 2.0, 20);
        s.ShowKeyPointer();
        Assert.True(s.StartKeyBox());
        for (var i = 0; i < 60; i++)
        {
            s.MoveKeyPointer(PointerWay.Down);
        }

        var end = s.PointerAt!.Value;
        Assert.Equal(W / 2.0, end.X);
        Assert.True(s.KeyBoxInside);
        Assert.True(s.EndKeyBox());
        Assert.True(s.LastBox!.Value.Inside);
        twin.PointerMove(W / 2.0, 20);
        twin.PointerDown(W / 2.0, 20, PointerButton.Left);
        twin.PointerMove(end.X, end.Y);
        twin.PointerUp(end.X, end.Y, PointerButton.Left, Modifiers.None);
        Assert.Equal(twin.LastBox, s.LastBox);
        Assert.Equal(byMouse!.Value.Box.Count, byKey!.Value.Box.Count);
    }

    [Theory]
    [InlineData(1, 4, false)] // exactly the slop: still a click, no box
    [InlineData(1, 5, true)]  // a pixel past it: a box
    [InlineData(2, 8, false)] // at twice the scale the slop is twice the pixels
    [InlineData(2, 9, true)]
    public void A_box_by_keys_is_a_box_only_past_the_clicks_slop_at_the_displays_scale(double scale, double from, bool boxes)
    {
        var s = Made(scale);
        var taken = 0;
        s.BoxPicked += (_, _) => taken++;
        s.PointerMove(from, s.Height / 2.0);
        s.ShowKeyPointer();
        Assert.Equal(from, s.PointerAt!.Value.X);
        Assert.True(s.StartKeyBox());
        s.MoveKeyPointer(PointerWay.Left); // clamped at the view's left edge: moved by exactly `from`
        Assert.Equal(0, s.PointerAt!.Value.X);
        Assert.Equal(boxes, s.EndKeyBox());
        Assert.Equal(boxes ? 1 : 0, taken);
        Assert.Equal(!boxes, s.KeyBoxing);
    }

    // ----- The crosshair over every other overlay (SHOULD 1)

    [Fact]
    public void The_crosshair_is_drawn_last_over_every_overlay()
    {
        var gl = new RecordingGl();
        var s = new ViewerSession(labels: null, time: _time);
        s.Resize(W, H, 1);
        s.GlReady(gl);
        s.Scene = new SceneModel([SceneItem.FromShape("box", new Box(30, 20, 10))]);
        s.SetToolbar([new ToolbarItem("fillet", "Fillet")], new Vector3(0, 0, 5));
        s.Entry = new EntryBox(new Vector3(0, 0, 5), "12.5", false);
        s.Roll(15);
        s.ShowKeyPointer();
        gl.Draws.Clear();
        gl.DrawColours.Clear();
        s.Render();
        var accent = new Drawing.ViewerColours().Accent;
        var last = gl.DrawColours[^1];
        Assert.NotNull(last);
        Assert.Equal([accent.X, accent.Y, accent.Z], last);
        Assert.Equal(4, gl.DrawColours.TakeLast(4).Count(c => c is { } v && v.SequenceEqual(new[] { accent.X, accent.Y, accent.Z })));
    }

    // ----- The final round's checks

    [Fact]
    public void A_mouse_move_to_where_the_mouse_already_was_leaves_the_pointer_and_its_box_alone()
    {
        var s = Made();
        var boxes = 0;
        s.BoxPicked += (_, _) => boxes++;
        s.PointerMove(100, 100);
        s.ShowKeyPointer();
        Assert.True(s.StartKeyBox());
        for (var i = 0; i < 10; i++)
        {
            s.MoveKeyPointer(PointerWay.Right);
        }

        var at = s.PointerAt;
        s.PointerMove(100, 100); // Windows re-sends the mouse's place as the window is activated: not a move
        s.PointerMove(100, 100);
        Assert.Equal(at, s.PointerAt);
        Assert.True(s.KeyBoxing);

        // A real move of the mouse takes the pointer and ends the box, taking nothing.
        s.PointerMove(101, 100);
        Assert.Equal((101.0, 100.0), s.PointerAt);
        Assert.False(s.KeyBoxing);
        Assert.Equal(0, boxes);

        // Its own press counts as where it is, so a move to that place after keys moved the pointer is no move either.
        s.PointerDown(101, 100, PointerButton.Right);
        s.PointerUp(101, 100, PointerButton.Right, Modifiers.None);
        s.MoveKeyPointer(PointerWay.Down);
        var moved = s.PointerAt;
        s.PointerMove(101, 100);
        Assert.Equal(moved, s.PointerAt);
    }

    public static TheoryData<string> OverAVertex => ["grip", "entry"];

    [Theory]
    [MemberData(nameof(OverAVertex))]
    public void J_refuses_a_vertex_a_press_on_would_be_something_elses(string overlay)
    {
        var s = Made();
        s.Filter = ElementKinds.Vertices;
        var box = s.Scene.Find("box")!;
        bool Covered(Vector2 p) => overlay == "grip" ? s.GripAt(p.X, p.Y) is not null : s.EntryAt(p.X, p.Y) is not null;

        // An overlay put where it covers a vertex's pixel: tried at points round each vertex until one does.
        ElementRef? covered = null;
        for (var v = 0; v < box.VertexCount && covered is null; v++)
        {
            var corner = box.Points[v];
            if (s.PickAt(At(s, corner).X, At(s, corner).Y, ElementKinds.Vertices).Top?.Element.Index != v)
            {
                continue; // hidden behind the box
            }

            for (var dx = -20f; dx <= 20f && covered is null; dx += 1f)
            {
                for (var dy = -20f; dy <= 20f && covered is null; dy += 1f)
                {
                    var place = corner + new Vector3(dx, dy, 0);
                    if (overlay == "grip")
                    {
                        s.Grips = [new GripMark("a", GripShape.Arrow, place, Vector3.UnitX, 10)];
                    }
                    else
                    {
                        s.Entry = new EntryBox(place, "12.5", false);
                    }

                    if (Covered(At(s, corner)))
                    {
                        covered = new ElementRef("box", ElementKind.Vertex, v);
                    }
                }
            }
        }

        Assert.NotNull(covered);
        // The mouse there would hover the vertex (a handle and the box of text don't hide the model from hovering), so
        // only the press's rule turns J away.
        var pixel = At(s, box.Points[covered.Value.Index]);
        Assert.Equal(covered, s.PickAt(pixel.X, pixel.Y, s.Filter).Top?.Element);
        s.ShowKeyPointer();
        var reached = new List<ElementRef>();
        for (var i = 0; i < 20 && s.JumpToNext() is { } e; i++)
        {
            reached.Add(e);
        }

        Assert.NotEmpty(reached);
        Assert.DoesNotContain(covered.Value, reached);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_mouse_click_a_key_click_and_a_mouse_click_50_ms_apart_on_the_plane_are_three_clicks_never_a_double(bool grab)
    {
        var s = Made();
        var clicks = 0;
        var doubles = 0;
        s.DrawingPlane = new System.Numerics.Plane(new Vector3(0, 0, 1), 0);
        if (grab)
        {
            s.CanGrab = _ => true;
        }

        s.PlaneClicked += (_, _) => clicks++;
        s.PlaneDoubleClicked += _ => doubles++;
        s.PointerMove(300, 300);
        s.PointerDown(300, 300, PointerButton.Left);
        s.PointerUp(300, 300, PointerButton.Left, Modifiers.None);
        _time.Advance(TimeSpan.FromMilliseconds(50));
        s.ShowKeyPointer();
        Assert.True(s.KeyClick());
        _time.Advance(TimeSpan.FromMilliseconds(50));
        s.PointerMove(301, 300);
        s.PointerDown(301, 300, PointerButton.Left);
        s.PointerUp(301, 300, PointerButton.Left, Modifiers.None);
        Assert.Equal(3, clicks);
        Assert.Equal(0, doubles);
    }

    [Fact]
    public void A_jump_changes_the_hover_once_for_where_it_lands_never_for_the_places_it_passes_over()
    {
        var s = Made();
        s.SetToolbar([new ToolbarItem("fillet", "Fillet"), new ToolbarItem("chamfer", "Chamfer")], new Vector3(0, 0, 5));
        s.ShowKeyPointer();
        var changes = 0;
        s.HoverChanged += _ => changes++;
        for (var i = 0; i < 20 && s.JumpToNext() is not null; i++)
        {
            Assert.InRange(changes, 0, 1);
            changes = 0;
        }
    }

    [Fact]
    public void A_box_by_keys_ended_with_the_platforms_menu_click_takes_nothing_and_stays()
    {
        var s = Made();
        var boxes = 0;
        s.BoxPicked += (_, _) => boxes++;
        s.PointerMove(60, 60);
        s.ShowKeyPointer();
        Assert.True(s.StartKeyBox());
        for (var i = 0; i < 20; i++)
        {
            s.MoveKeyPointer(PointerWay.Right);
            s.MoveKeyPointer(PointerWay.Down);
        }

        Assert.False(s.EndKeyBox(Modifiers.Menu));
        Assert.False(s.KeyClick(Modifiers.Menu));
        Assert.Equal(0, boxes);
        Assert.True(s.KeyBoxing);
        Assert.True(s.EndKeyBox());
        Assert.Equal(1, boxes);
    }
}
