using System.Numerics;
using Kerf.Modeling;
using Kerf.Swarf.Scene;
using Xunit;

namespace Kerf.Swarf.Viewer.Tests;

/// <summary>
/// The keyboard pointer (pick by keys, piece A; C15, C17): the mouse's pointer moved by keys, a click and a box by keys
/// through the mouse's own, J's jumps and the list under the pointer's steps. Each is held against what the mouse does at
/// the same pixel, in a twin session, so "the same as the mouse" is checked, not assumed.
/// </summary>
public sealed class KeyPointerTests
{
    private const int W = 800, H = 600;

    private readonly ManualTime _time = new();
    private readonly ViewerSession _session;

    public KeyPointerTests() => _session = Made(_time);

    private static ViewerSession Made(ManualTime time, double scale = 1)
    {
        var session = new ViewerSession(labels: null, time: time);
        session.Resize(W, H, scale);
        session.GlReady(new RecordingGl());
        session.Scene = new SceneModel([SceneItem.FromShape("box", new Box(30, 20, 10))]);
        return session;
    }

    private Vector2 At(Vector3 point) => _session.Camera.Project(point, W, H)!.Value;

    // Moves the keyboard pointer to a pixel as near as its steps reach (within a step), by presses a second apart.
    private void Walk(ViewerSession session, double x, double y)
    {
        for (var guard = 0; guard < 400; guard++)
        {
            var at = session.PointerAt!.Value;
            var (dx, dy) = (x - at.X, y - at.Y);
            if (Math.Abs(dx) < ViewerSession.PointerStep && Math.Abs(dy) < ViewerSession.PointerStep)
            {
                return;
            }

            _time.Advance(TimeSpan.FromSeconds(1)); // never a held key: one step each
            session.MoveKeyPointer(Math.Abs(dx) >= Math.Abs(dy) ? dx < 0 ? PointerWay.Left : PointerWay.Right : dy < 0 ? PointerWay.Up : PointerWay.Down);
        }

        Assert.Fail("The pointer never got there.");
    }

    [Fact]
    public void It_comes_out_in_the_middle_with_no_mouse_and_no_picks_and_says_so()
    {
        var told = 0;
        _session.KeyPointerChanged += () => told++;
        Assert.False(_session.KeyPointer);
        _session.ShowKeyPointer();
        Assert.True(_session.KeyPointer);
        Assert.Equal((W / 2.0, H / 2.0), _session.PointerAt);
        Assert.Equal(1, told);

        // Out already: it stays, and nothing is told again.
        _session.MoveKeyPointer(PointerWay.Right);
        _session.ShowKeyPointer();
        Assert.Equal((W / 2.0 + ViewerSession.PointerStep, H / 2.0), _session.PointerAt);
        Assert.Equal(1, told);

        _session.HideKeyPointer();
        Assert.False(_session.KeyPointer);
        Assert.Equal(2, told);
    }

    [Fact]
    public void It_comes_out_where_the_mouse_is_over_the_view_else_at_the_picks()
    {
        _session.PointerMove(100, 120);
        _session.ShowKeyPointer();
        Assert.Equal((100.0, 120.0), _session.PointerAt);
        _session.HideKeyPointer();

        // The mouse gone from the view: at the middle of the picks as seen.
        _session.PointerLeave();
        var top = new ElementRef("box", ElementKind.Vertex, 0);
        _session.Highlighted = new HashSet<ElementRef> { top };
        _session.ShowKeyPointer();
        var corner = At(_session.Scene.Find("box")!.Points[0]);
        var at = _session.PointerAt!.Value;
        Assert.Equal(corner.X, at.X, 0.01);
        Assert.Equal(corner.Y, at.Y, 0.01);
    }

    [Fact]
    public void An_arrow_moves_it_one_step_at_the_displays_scale_and_a_held_arrow_speeds_up_to_the_fastest()
    {
        var session = Made(_time, scale: 2);
        session.ShowKeyPointer();
        var (x, y) = session.PointerAt!.Value;
        Assert.Equal(ViewerSession.PointerStep, session.MoveKeyPointer(PointerWay.Left));
        Assert.Equal((x - 2 * ViewerSession.PointerStep, y), session.PointerAt);

        // Held: each repeat the host says is one, the step doubling every four, up to the fastest, whatever the platform's
        // repeat interval (no clock is read).
        var steps = new List<double>();
        for (var i = 0; i < 20; i++)
        {
            steps.Add(session.MoveKeyPointer(PointerWay.Down, repeat: i > 0));
        }

        Assert.Equal([8, 8, 8, 8, 16, 16, 16, 16, 32, 32, 32, 32, 64, 64, 64, 64, 64, 64, 64, 64], steps);

        // A fresh press, or a repeat another way (a held key changed without a key-up between), is slow again.
        Assert.Equal(ViewerSession.PointerStep, session.MoveKeyPointer(PointerWay.Down));
        session.MoveKeyPointer(PointerWay.Down, repeat: true);
        Assert.Equal(ViewerSession.PointerStep, session.MoveKeyPointer(PointerWay.Up, repeat: true));
    }

    [Fact]
    public void It_stays_inside_the_view_and_moves_only_while_out()
    {
        Assert.Equal(0, _session.MoveKeyPointer(PointerWay.Left));
        _session.ShowKeyPointer();
        for (var i = 0; i < 200; i++)
        {
            _session.MoveKeyPointer(PointerWay.Left);
            _session.MoveKeyPointer(PointerWay.Up);
        }

        Assert.Equal((0.0, 0.0), _session.PointerAt);
        for (var i = 0; i < 200; i++)
        {
            _session.MoveKeyPointer(PointerWay.Right);
            _session.MoveKeyPointer(PointerWay.Down);
        }

        Assert.Equal((W - 1.0, H - 1.0), _session.PointerAt);
    }

    [Fact]
    public void What_is_under_it_is_what_a_mouse_there_would_find()
    {
        _session.ShowKeyPointer();
        var target = At(new Vector3(2, 3, 5));
        Walk(_session, target.X, target.Y);
        var (x, y) = _session.PointerAt!.Value;
        Assert.Equal(_session.PickAt(x, y, _session.Filter).Top?.Element, _session.Hover.Top?.Element);
        Assert.Equal(ElementKind.Face, _session.Hover.Top?.Element.Kind);

        // The mouse moved over the view moves the same pointer.
        _session.PointerMove(10, 10);
        Assert.Equal((10.0, 10.0), _session.PointerAt);
        Assert.True(_session.KeyPointer);

        // The mouse leaving the view leaves the keyboard pointer, and what's under it, where they were.
        _session.PointerMove(x, y);
        var hovered = _session.Hover.Top?.Element;
        _session.PointerLeave();
        Assert.Equal(hovered, _session.Hover.Top?.Element);
    }

    [Fact]
    public void A_click_by_a_key_picks_exactly_as_the_mouses_click_there_with_its_keys()
    {
        var twin = Made(new ManualTime());
        _session.ShowKeyPointer();
        // A face, an edge, a vertex, and empty space in the view's corner.
        foreach (var pixel in new[] { At(new Vector3(2, 3, 5)), At(new Vector3(15, 0, 5)), At(new Vector3(15, 10, 5)), new Vector2(12, 12) })
        {
            Walk(_session, pixel.X, pixel.Y);
            var (x, y) = _session.PointerAt!.Value;
            foreach (var keys in new[] { Modifiers.None, Modifiers.Shift, Modifiers.Alt })
            {
                (PickResult Pick, Modifiers Keys)? byKey = null, byMouse = null;
                void Key(PickResult p, Modifiers m) => byKey = (p, m);
                void Mouse(PickResult p, Modifiers m) => byMouse = (p, m);
                _session.Picked += Key;
                twin.Picked += Mouse;
                _time.Advance(TimeSpan.FromSeconds(1));
                Assert.True(_session.KeyClick(keys));
                twin.PointerMove(x, y, keys);
                twin.PointerDown(x, y, PointerButton.Left, keys);
                twin.PointerUp(x, y, PointerButton.Left, keys);
                _session.Picked -= Key;
                twin.Picked -= Mouse;
                Assert.Equal(byMouse?.Pick.Top?.Element, byKey?.Pick.Top?.Element);
                Assert.Equal(byMouse?.Keys, byKey?.Keys);
                Assert.Equal(byMouse is null, byKey is null);
                Assert.Equal(twin.LastClickAt, _session.LastClickAt);
            }
        }
    }

    [Fact]
    public void Two_quick_clicks_by_keys_are_two_clicks_never_a_double_click()
    {
        var picks = 0;
        var taken = 0;
        _session.Picked += (_, _) => picks++;
        _session.DoubleClickTaken = _ => { taken++; return false; };
        _session.ShowKeyPointer();
        var top = At(new Vector3(2, 3, 5));
        Walk(_session, top.X, top.Y);
        var pose = _session.Camera.Pose;
        _session.KeyClick();
        _time.Advance(TimeSpan.FromMilliseconds(50));
        _session.KeyClick();
        Assert.Equal(2, picks);
        Assert.Equal(0, taken);
        Assert.Equal(pose, _session.Camera.Pose); // never faced the surface

        // Nor is a mouse's click straight after a key's the second of a double-click.
        var (x, y) = _session.PointerAt!.Value;
        _session.PointerDown(x, y, PointerButton.Left);
        _session.PointerUp(x, y, PointerButton.Left, Modifiers.None);
        Assert.Equal(3, picks);
        Assert.Equal(0, taken);
    }

    [Fact]
    public void On_the_drawing_plane_a_click_by_a_key_is_a_plane_click_and_never_a_double()
    {
        var clicks = new List<Vector3>();
        var doubles = 0;
        _session.DrawingPlane = new System.Numerics.Plane(new Vector3(0, 0, 1), 0);
        _session.PlaneClicked += (p, _) => clicks.Add(p);
        _session.PlaneDoubleClicked += _ => doubles++;
        _session.ShowKeyPointer();
        _session.KeyClick();
        _session.KeyClick();
        Assert.Equal(2, clicks.Count);
        Assert.Equal(0, doubles);
        var (x, y) = _session.PointerAt!.Value;
        Assert.Equal(_session.OnPlane(x, y), clicks[0]);
    }

    [Fact]
    public void A_box_by_keys_takes_what_a_dragged_box_takes_by_the_same_direction_rule()
    {
        var twin = Made(new ManualTime());
        foreach (var (from, to) in new[] { ((40.0, 40.0), (W - 40.0, H - 40.0)), ((W - 40.0, H - 40.0), (40.0, 40.0)), ((W / 2.0, 40.0), (W / 2.0 - 200, H / 2.0)) })
        {
            foreach (var keys in new[] { Modifiers.None, Modifiers.Shift, Modifiers.Control })
            {
                (IReadOnlySet<ElementRef> Box, Modifiers Keys)? byKey = null, byMouse = null;
                void Key(IReadOnlySet<ElementRef> b, Modifiers m) => byKey = (b, m);
                void Mouse(IReadOnlySet<ElementRef> b, Modifiers m) => byMouse = (b, m);
                _session.BoxPicked += Key;
                twin.BoxPicked += Mouse;

                _session.HideKeyPointer();
                _session.PointerMove(from.Item1, from.Item2);
                _session.ShowKeyPointer();
                Assert.True(_session.StartKeyBox());
                Walk(_session, to.Item1, to.Item2);
                var end = _session.PointerAt!.Value;
                Assert.Equal(end.X >= from.Item1, _session.KeyBoxInside);
                Assert.True(_session.EndKeyBox(keys));
                Assert.False(_session.KeyBoxing);

                twin.PointerMove(from.Item1, from.Item2);
                twin.PointerDown(from.Item1, from.Item2, PointerButton.Left, keys);
                twin.PointerMove(end.X, end.Y, keys);
                twin.PointerUp(end.X, end.Y, PointerButton.Left, keys);

                _session.BoxPicked -= Key;
                twin.BoxPicked -= Mouse;
                Assert.NotNull(byMouse);
                Assert.Equal(byMouse!.Value.Box.OrderBy(e => e.ToString(), StringComparer.Ordinal), byKey!.Value.Box.OrderBy(e => e.ToString(), StringComparer.Ordinal));
                Assert.Equal(byMouse.Value.Keys, byKey.Value.Keys);
                Assert.Equal(twin.LastBox, _session.LastBox);
            }
        }
    }

    [Fact]
    public void A_box_by_keys_no_bigger_than_a_click_takes_nothing_and_stays_and_Esc_drops_it()
    {
        var boxes = 0;
        _session.BoxPicked += (_, _) => boxes++;
        Assert.False(_session.StartKeyBox()); // the pointer isn't out
        _session.ShowKeyPointer();
        Assert.True(_session.StartKeyBox());
        Assert.False(_session.EndKeyBox());
        Assert.True(_session.KeyBoxing);
        Assert.False(_session.KeyClick()); // Enter on it is the box's, and takes nothing
        Assert.Equal(0, boxes);
        Assert.True(_session.DropKeyBox());
        Assert.False(_session.KeyBoxing);
        Assert.False(_session.DropKeyBox());
        Assert.True(_session.KeyPointer);
    }

    [Fact]
    public void A_box_by_keys_is_refused_where_a_left_drag_is_a_tools()
    {
        _session.LeftDragIs = () => LeftDrag.Tool;
        _session.ShowKeyPointer();
        Assert.False(_session.StartKeyBox());
        _session.LeftDragIs = () => LeftDrag.Box;
        Assert.True(_session.StartKeyBox());
    }

    [Fact]
    public void J_jumps_nearest_first_to_what_is_really_under_the_pointer_there_and_comes_round()
    {
        _session.ShowKeyPointer();
        var seen = new List<ElementRef>();
        ElementRef? first = null;
        for (var i = 0; i < 200; i++)
        {
            var jumped = _session.JumpToNext();
            var element = Assert.NotNull(jumped);
            var (x, y) = _session.PointerAt!.Value;
            Assert.Equal(element, _session.Hover.Top?.Element);
            Assert.Equal(element, _session.PickAt(x, y, _session.Filter).Top?.Element);
            if (element == first)
            {
                break;
            }

            first ??= element;
            Assert.DoesNotContain(element, seen);
            seen.Add(element);
        }

        // Every kind is reached, and only what can be seen: a box seen from a corner shows 3 faces, 9 edges and 7 vertices
        // at most.
        Assert.Contains(seen, e => e.Kind == ElementKind.Face);
        Assert.Contains(seen, e => e.Kind == ElementKind.Edge);
        Assert.Contains(seen, e => e.Kind == ElementKind.Vertex);
        Assert.InRange(seen.Count(e => e.Kind == ElementKind.Face), 1, 3);
    }

    [Fact]
    public void J_keeps_to_the_filter_leaves_out_what_is_under_the_pointer_and_starts_afresh_after_a_move()
    {
        _session.Filter = ElementKinds.Edges;
        _session.ShowKeyPointer();
        var a = _session.JumpToNext();
        Assert.Equal(ElementKind.Edge, a?.Kind);
        var b = _session.JumpToNext();
        Assert.NotEqual(a, b);
        Assert.Equal(ElementKind.Edge, b?.Kind);

        // Moved by an arrow: the order starts from here, the edge under the pointer left out.
        _session.MoveKeyPointer(PointerWay.Left);
        _session.MoveKeyPointer(PointerWay.Right);
        var under = _session.Hover.Top?.Element;
        var c = _session.JumpToNext();
        Assert.NotNull(c);
        Assert.NotEqual(under, c);

        // Nothing to jump to: null, and the pointer stays.
        _session.Hidden = new HashSet<string> { "box" };
        var at = _session.PointerAt;
        Assert.Null(_session.JumpToNext());
        Assert.Equal(at, _session.PointerAt);
    }

    [Fact]
    public void The_list_under_the_pointer_steps_round_goes_to_its_ends_and_picks_the_entry_stepped_to()
    {
        _session.ShowKeyPointer();
        var top = At(new Vector3(2, 3, 5));
        Walk(_session, top.X, top.Y);
        Assert.False(_session.StepStack(1));
        _session.OpenStack();
        Assert.True(_session.StackOpen);
        Assert.Equal(0, _session.StackStepped);

        // While it's open the arrows are its own: the pointer doesn't move.
        var at = _session.PointerAt;
        Assert.Equal(0, _session.MoveKeyPointer(PointerWay.Down));
        Assert.Equal(at, _session.PointerAt);

        var (x, y) = at!.Value;
        var stack = _session.PickAt(x, y, _session.Filter).Stack;
        Assert.True(stack.Count >= 2);
        Assert.True(_session.StepStack(1));
        Assert.Equal(stack[1].Element, _session.Hover.Top?.Element);
        Assert.True(_session.StepStack(-2));
        Assert.Equal(Math.Min(stack.Count, ViewerSession.MaxStack) - 1, _session.StackStepped);
        Assert.True(_session.StackTo(0));
        Assert.Equal(stack[0].Element, _session.Hover.Top?.Element);
        Assert.True(_session.StackTo(int.MaxValue));
        Assert.Equal(Math.Min(stack.Count, ViewerSession.MaxStack) - 1, _session.StackStepped);

        (PickResult Pick, Modifiers Keys)? picked = null;
        _session.Picked += (p, m) => picked = (p, m);
        _session.StackTo(1);
        Assert.True(_session.KeyClick(Modifiers.Shift)); // Enter with it open chooses the entry
        Assert.False(_session.StackOpen);
        Assert.Equal(stack[1].Element, picked?.Pick.Top?.Element);
        Assert.Equal(Modifiers.Shift, picked?.Keys);
        Assert.False(_session.ChooseStacked());
    }

    [Fact]
    public void A_turn_a_pan_and_a_zoom_by_keys_keep_it_at_its_pixel_and_find_what_is_under_it_again()
    {
        _session.ShowKeyPointer();
        var top = At(new Vector3(2, 3, 5));
        Walk(_session, top.X, top.Y);
        var at = _session.PointerAt!.Value;
        foreach (var step in new Action[] { () => _session.Turn(15, 0), () => _session.PanStep(30, 0), () => _session.Roll(15), () => _session.ZoomStep(-2) })
        {
            step();
            Assert.Equal(at, _session.PointerAt);
            Assert.Equal(_session.PickAt(at.X, at.Y, _session.Filter).Top?.Element, _session.Hover.Top?.Element);
        }
    }

    [Fact]
    public void Zooming_by_keys_while_it_is_out_is_about_the_pointer()
    {
        _session.ShowKeyPointer();
        var corner = At(new Vector3(15, 10, 5));
        Walk(_session, corner.X, corner.Y);
        var (x, y) = _session.PointerAt!.Value;
        var under = _session.PickAt(x, y, ElementKinds.Faces).Top!.Value.Point;
        _session.ZoomStep(3);
        var after = At(under);
        Assert.Equal(x, after.X, 1.0);
        Assert.Equal(y, after.Y, 1.0);
    }

    [Fact]
    public void Its_crosshair_is_drawn_while_it_is_out()
    {
        var gl = new RecordingGl();
        var session = new ViewerSession(labels: null, time: _time);
        session.Resize(W, H, 1);
        session.GlReady(gl);
        session.Scene = new SceneModel([SceneItem.FromShape("box", new Box(30, 20, 10))]);
        session.PointerMove(W / 2.0, H / 2.0); // the same hover as the pointer will have, so only the crosshair differs
        session.Render();
        var without = gl.Draws.Count;
        gl.Draws.Clear();
        session.ShowKeyPointer();
        Assert.True(session.FramePending);
        session.Render();
        Assert.True(gl.Draws.Count >= without + 8, $"{gl.Draws.Count} draws"); // four arms, each an edge and a line
        gl.Draws.Clear();
        session.HideKeyPointer();
        session.Render();
        Assert.Equal(without, gl.Draws.Count);
    }

    [Fact]
    public void A_click_by_a_key_presses_the_toolbars_button_and_turns_the_view_cube_as_a_mouses_does()
    {
        var pressed = new List<string>();
        _session.ToolbarClicked += pressed.Add;
        _session.SetToolbar([new ToolbarItem("fillet", "Fillet"), new ToolbarItem("chamfer", "Chamfer")], new Vector3(0, 0, 5));
        var (_, buttons) = _session.ToolbarLayout()!.Value;
        _session.ShowKeyPointer();
        Walk(_session, buttons[1].X + buttons[1].Width / 2, buttons[1].Y + buttons[1].Height / 2);
        Assert.True(buttons[1].Contains(_session.PointerAt!.Value.X, _session.PointerAt!.Value.Y));
        _session.KeyClick();
        Assert.Equal(["chamfer"], pressed);

        // A face of the view cube (a region with one part only), looked along, as a click there does.
        var (left, top, side) = ViewCube.Rect(W, 1);
        var face = (from dy in Enumerable.Range(0, side) from dx in Enumerable.Range(0, side)
                    let r = ViewCube.Pick(_session.Camera, left + dx, top + dy, W, 1)
                    where r is { } v && new[] { v.X, v.Y, v.Z }.Count(c => c != 0) == 1
                    select (X: left + dx + 0.5, Y: top + dy + 0.5)).ElementAt(side);
        var twin = Made(new ManualTime());
        _session.HideKeyPointer();
        _session.PointerMove(face.X, face.Y);
        _session.ShowKeyPointer();
        var (x, y) = _session.PointerAt!.Value;
        _session.KeyClick();
        twin.PointerDown(x, y, PointerButton.Left);
        twin.PointerUp(x, y, PointerButton.Left, Modifiers.None);
        Assert.Equal(twin.Destination, _session.Destination);
        Assert.NotEqual(Made(new ManualTime()).Destination, _session.Destination);
    }

    [Fact]
    public void A_click_by_a_key_on_something_a_sketch_can_grab_is_a_drop_without_moving_and_a_click_as_the_mouses()
    {
        var said = new List<string>();
        _session.DrawingPlane = new System.Numerics.Plane(new Vector3(0, 0, 1), 0);
        _session.CanGrab = _ => true;
        _session.PlaneDropped += (_, moved, _) => said.Add(moved ? "dragged" : "dropped");
        _session.PlaneClicked += (_, _) => said.Add("clicked");
        _session.ShowKeyPointer();
        _session.KeyClick();
        Assert.Equal(["dropped", "clicked"], said);
    }

    [Fact]
    public void J_lands_where_a_sketch_can_grab_as_Enter_there_is_a_click_there()
    {
        // NIT 2 of piece A's review: a grab is no other taker of the press, so a jump doesn't pass it over.
        _session.DrawingPlane = new System.Numerics.Plane(new Vector3(0, 0, 1), 0);
        _session.CanGrab = _ => true;
        var clicked = 0;
        _session.PlaneClicked += (_, _) => clicked++;
        _session.ShowKeyPointer();
        Assert.NotNull(_session.JumpToNext());
        Assert.Equal(ViewerSession.PressTaker.Grab, _session.PressTakes(_session.PointerAt!.Value.X, _session.PointerAt!.Value.Y));
        Assert.True(_session.KeyClick());
        Assert.Equal(1, clicked);
    }

    [Fact]
    public void A_host_places_the_pointer_exactly_inside_the_view_and_Enter_there_says_its_the_keys()
    {
        var keys = new List<bool>();
        _session.DrawingPlane = new System.Numerics.Plane(new Vector3(0, 0, 1), 0);
        _session.PlaneClicked += (_, _) => keys.Add(_session.KeyClicking);
        Assert.False(_session.PlacePointer(100.25, 200.5)); // not out: nothing moves
        _session.ShowKeyPointer();
        Assert.True(_session.PlacePointer(100.25, 200.5));
        Assert.Equal((100.25, 200.5), _session.PointerAt);
        Assert.False(_session.PlacePointer(W + 5, 10)); // outside the view: it stays
        Assert.False(_session.PlacePointer(double.NaN, 10));
        Assert.Equal((100.25, 200.5), _session.PointerAt);

        _session.KeyClick();
        _session.PointerMove(300, 300);
        _session.PointerDown(300, 300, PointerButton.Left);
        _session.PointerUp(300, 300, PointerButton.Left, Modifiers.None);
        Assert.Equal([true, false], keys);
    }

    [Fact]
    public void Keys_leave_a_mouses_press_under_way_alone()
    {
        var picks = 0;
        _session.Picked += (_, _) => picks++;
        _session.ShowKeyPointer();
        var at = _session.PointerAt!.Value;
        _session.PointerDown(at.X, at.Y, PointerButton.Right);
        Assert.False(_session.KeyClick());
        Assert.Equal(0, _session.MoveKeyPointer(PointerWay.Left));
        Assert.False(_session.StartKeyBox());
        Assert.Null(_session.JumpToNext());
        Assert.Equal(at, _session.PointerAt);
        _session.PointerUp(at.X, at.Y, PointerButton.Right, Modifiers.None);
        Assert.Equal(0, picks);
        Assert.True(_session.KeyClick());
    }

    [Fact]
    public void Jumps_and_picks_follow_an_exploded_items_place_and_the_picks_middle_too()
    {
        var offsets = new Dictionary<string, Vector3> { ["box"] = new(40, 0, 0) };
        _session.Scene = new SceneModel([SceneItem.FromShape("box", new Box(30, 20, 10)), SceneItem.FromShape("other", new Box(5, 5, 5))], offsets);
        _session.FitAll(animate: false);
        _session.ShowKeyPointer();
        var items = new HashSet<string>();
        for (var i = 0; i < 60 && _session.JumpToNext() is { } e; i++)
        {
            var (x, y) = _session.PointerAt!.Value;
            Assert.Equal(e, _session.PickAt(x, y, _session.Filter).Top?.Element);
            items.Add(e.Item);
        }

        Assert.Equal(["box", "other"], items.Order(StringComparer.Ordinal));

        _session.HideKeyPointer();
        _session.PointerLeave();
        _session.Highlighted = new HashSet<ElementRef> { new("box", ElementKind.Vertex, 0) };
        _session.ShowKeyPointer();
        var corner = _session.Camera.Project(_session.Scene.Find("box")!.Points[0] + offsets["box"], W, H)!.Value;
        Assert.Equal(corner.X, _session.PointerAt!.Value.X, 0.01);
        Assert.Equal(corner.Y, _session.PointerAt!.Value.Y, 0.01);
    }

    [Fact]
    public void A_smaller_view_keeps_the_pointer_inside()
    {
        _session.ShowKeyPointer();
        for (var i = 0; i < 100; i++)
        {
            _session.MoveKeyPointer(PointerWay.Right);
        }

        _session.Resize(400, 300, 1);
        var (x, y) = _session.PointerAt!.Value;
        Assert.InRange(x, 0, 399);
        Assert.InRange(y, 0, 299);
    }
}
