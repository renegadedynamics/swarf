using System.Numerics;
using Kerf.Modeling;
using Kerf.Swarf.Scene;
using Xunit;

namespace Kerf.Swarf.Viewer.Tests;

/// <summary>
/// The menu's click, the navigation presets, the wheel's choices and the pinch (C15, proposed): a right-click (or Ctrl+click
/// on a Mac) opens the menu on release, never on the press and never after a drag, however long it was held; each preset
/// orbits and pans with the buttons it says, a left drag still orbiting in all of them; today's bindings are the default.
/// </summary>
public sealed class NavigationTests
{
    private const int W = 800, H = 600;

    private readonly ManualTime _time = new();
    private readonly ViewerSession _session;
    private readonly List<(PickResult Pick, double X, double Y)> _menus = [];
    private readonly List<PickResult> _picks = [];

    public NavigationTests()
    {
        _session = new ViewerSession(labels: null, time: _time);
        _session.Resize(W, H, 1);
        _session.GlReady(new RecordingGl());
        _session.Scene = new SceneModel([SceneItem.FromShape("box", new Box(30, 20, 10))]);
        _session.MenuRequested += (p, x, y) => _menus.Add((p, x, y));
        _session.Picked += (p, _) => _picks.Add(p);
    }

    private Vector2 At(Vector3 point) => _session.Camera.Project(point, W, H)!.Value;

    private Vector2 OnTop => At(new Vector3(2, 3, 5));

    private void Drag(PointerButton button, Vector2 from, Vector2 by, Modifiers keys = Modifiers.None)
    {
        _session.PointerDown(from.X, from.Y, button, keys);
        for (var i = 1; i <= 5; i++)
        {
            _session.PointerMove(from.X + by.X * i / 5, from.Y + by.Y * i / 5, keys);
        }

        _session.PointerUp(from.X + by.X, from.Y + by.Y, button, keys);
    }

    [Fact]
    public void A_right_click_opens_the_menu_on_release_with_what_is_under_it_and_picks_nothing()
    {
        var before = _session.Camera.Pose;
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Right);
        Assert.Empty(_menus); // never on the press
        _session.PointerUp(OnTop.X + 2, OnTop.Y + 1, PointerButton.Right, Modifiers.None); // within the slop
        var (pick, x, y) = Assert.Single(_menus);
        Assert.Equal(ElementKind.Face, pick.Top!.Value.Element.Kind);
        Assert.Equal(OnTop.X + 2, x, 3);
        Assert.Equal(OnTop.Y + 1, y, 3);
        Assert.Empty(_picks);
        Assert.Equal(before, _session.Camera.Pose);
    }

    [Fact]
    public void A_right_click_held_still_for_a_long_time_is_still_a_click()
    {
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Right);
        _time.Advance(TimeSpan.FromSeconds(3));
        _session.PointerUp(OnTop.X, OnTop.Y, PointerButton.Right, Modifiers.None);
        Assert.Single(_menus);
    }

    [Fact]
    public void A_right_drag_past_the_slop_pans_and_opens_no_menu()
    {
        var point = new Vector3(2, 3, 5);
        var start = At(point);
        Drag(PointerButton.Right, start, new Vector2(50, 20));
        Assert.Empty(_menus);
        Assert.True(Vector2.Distance(start + new Vector2(50, 20), At(point)) < 0.5f); // panned, as today
    }

    [Fact]
    public void A_move_just_past_the_slop_and_back_is_a_drag_not_a_click()
    {
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Right);
        _session.PointerMove(OnTop.X + ViewerSession.ClickSlop + 2, OnTop.Y);
        _session.PointerMove(OnTop.X, OnTop.Y);
        _session.PointerUp(OnTop.X, OnTop.Y, PointerButton.Right, Modifiers.None);
        Assert.Empty(_menus);
    }

    [Fact]
    public void Ctrl_click_on_a_mac_opens_the_menu_and_a_ctrl_drag_still_orbits()
    {
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Left, Modifiers.Control | Modifiers.Menu);
        _session.PointerUp(OnTop.X, OnTop.Y, PointerButton.Left, Modifiers.Control | Modifiers.Menu);
        Assert.Single(_menus);
        Assert.Empty(_picks);

        var yaw = _session.Camera.Pose.Yaw;
        Drag(PointerButton.Left, OnTop, new Vector2(60, 0), Modifiers.Control | Modifiers.Menu);
        Assert.Single(_menus);
        Assert.NotEqual(yaw, _session.Camera.Pose.Yaw);
    }

    [Fact]
    public void A_left_click_with_cmd_alone_is_a_pick_as_before()
    {
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Left, Modifiers.Control);
        _session.PointerUp(OnTop.X, OnTop.Y, PointerButton.Left, Modifiers.Control);
        Assert.Empty(_menus);
        Assert.Single(_picks);
    }

    [Fact]
    public void The_menu_opens_over_empty_space_with_nothing_under_it()
    {
        _session.PointerDown(5, 5, PointerButton.Right);
        _session.PointerUp(5, 5, PointerButton.Right, Modifiers.None);
        Assert.Null(Assert.Single(_menus).Pick.Top);
    }

    [Fact]
    public void Swarfs_own_preset_is_the_default_and_is_todays()
    {
        Assert.Same(Navigation.Swarf, _session.Navigation.Preset);
        Assert.Equal(DragAction.Orbit, Navigation.Swarf.Drag(PointerButton.Left, Modifiers.None));
        Assert.Equal(DragAction.Pan, Navigation.Swarf.Drag(PointerButton.Middle, Modifiers.None));
        Assert.Equal(DragAction.Pan, Navigation.Swarf.Drag(PointerButton.Right, Modifiers.None));
        Assert.Equal(DragAction.Pan, Navigation.Swarf.Drag(PointerButton.Middle, Modifiers.Shift));
        Assert.Same(NavigationSettings.Default, _session.Navigation);
        Assert.True(_session.Navigation.ZoomToPointer);
        Assert.False(_session.Navigation.ReverseZoom);
        Assert.False(_session.Navigation.ScrollPans);
    }

    [Theory]
    [InlineData("middle-orbits", PointerButton.Middle, Modifiers.None, DragAction.Orbit)]
    [InlineData("middle-orbits", PointerButton.Middle, Modifiers.Shift, DragAction.Pan)]
    [InlineData("middle-orbits-ctrl-pans", PointerButton.Middle, Modifiers.None, DragAction.Orbit)]
    [InlineData("middle-orbits-ctrl-pans", PointerButton.Middle, Modifiers.Control, DragAction.Pan)]
    [InlineData("shift-middle-orbits", PointerButton.Middle, Modifiers.None, DragAction.Pan)]
    [InlineData("shift-middle-orbits", PointerButton.Middle, Modifiers.Shift, DragAction.Orbit)]
    [InlineData("right-orbits", PointerButton.Right, Modifiers.None, DragAction.Orbit)]
    [InlineData("right-orbits", PointerButton.Middle, Modifiers.None, DragAction.Pan)]
    public void Each_preset_orbits_and_pans_with_the_buttons_it_says(string key, PointerButton button, Modifiers keys, DragAction expected)
    {
        var preset = Navigation.Find(key)!;
        Assert.Equal(expected, preset.Drag(button, keys));
        _session.Navigation = new NavigationSettings(preset);
        var point = new Vector3(2, 3, 5);
        var start = At(point);
        var yaw = _session.Camera.Pose.Yaw;
        Drag(button, start, new Vector2(50, 0), keys);
        if (expected == DragAction.Orbit)
        {
            Assert.NotEqual(yaw, _session.Camera.Pose.Yaw);
            Assert.True(Vector2.Distance(start, At(point)) < 0.5f); // about the point under the pointer
        }
        else
        {
            Assert.Equal(yaw, _session.Camera.Pose.Yaw);
            Assert.True(Vector2.Distance(start + new Vector2(50, 0), At(point)) < 0.5f);
        }

        Assert.Empty(_menus);
    }

    [Fact]
    public void In_every_preset_a_left_drag_orbits_and_a_right_click_opens_the_menu()
    {
        foreach (var preset in Navigation.All)
        {
            _session.Navigation = new NavigationSettings(preset);
            var yaw = _session.Camera.Pose.Yaw;
            Drag(PointerButton.Left, OnTop, new Vector2(40, 0));
            Assert.NotEqual(yaw, _session.Camera.Pose.Yaw);
            var menus = _menus.Count;
            _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Right);
            _session.PointerUp(OnTop.X, OnTop.Y, PointerButton.Right, Modifiers.None);
            Assert.Equal(menus + 1, _menus.Count);
        }
    }

    [Fact]
    public void Every_preset_has_a_distinct_key_and_name()
    {
        Assert.Equal(Navigation.All.Count, Navigation.All.Select(n => n.Key).Distinct().Count());
        Assert.Equal(Navigation.All.Count, Navigation.All.Select(n => n.Name).Distinct().Count());
        Assert.Null(Navigation.Find("no such preset"));
    }

    [Fact]
    public void Reversed_the_wheel_zooms_out_where_it_zoomed_in()
    {
        var point = new Vector3(2, 3, 5);
        var start = At(point);
        var distance = Vector3.Distance(_session.Camera.Eye, point);
        _session.Navigation = NavigationSettings.Default with { ReverseZoom = true };
        _session.Wheel(start.X, start.Y, 1);
        Assert.True(Vector3.Distance(_session.Camera.Eye, point) > distance);
    }

    [Fact]
    public void Zooming_to_the_middle_keeps_the_middle_where_it_is_not_the_pointer()
    {
        _session.Navigation = NavigationSettings.Default with { ZoomToPointer = false };
        var middle = _session.Camera.RayThrough(W / 2.0, H / 2.0, W, H, _session.Scene.Bounds);
        var hit = _session.PickAt(W / 2.0, H / 2.0, ElementKinds.Faces).Top!.Value.Point;
        _session.Wheel(10, 10, 1);
        Assert.True(Vector2.Distance(new Vector2(W / 2f, H / 2f), At(hit)) < 0.5f);
        Assert.NotNull(middle.Direction.ToString());
    }

    [Fact]
    public void A_scroll_that_pans_slides_the_view_and_ctrl_with_it_zooms()
    {
        _session.Navigation = NavigationSettings.Default with { ScrollPans = true };
        var point = new Vector3(2, 3, 5);
        var start = At(point);
        var distance = Vector3.Distance(_session.Camera.Eye, point);
        _session.Wheel(start.X, start.Y, 1, Modifiers.None, deltaX: 0.5);
        var moved = At(point);
        Assert.Equal(start.X + ViewerSession.ScrollStep / 2, moved.X, 0.5f);
        Assert.Equal(start.Y + ViewerSession.ScrollStep, moved.Y, 0.5f);
        Assert.Equal(distance, Vector3.Distance(_session.Camera.Eye, point), distance * 1e-3f);

        // Ctrl with the scroll is how Windows and the browsers send a touchpad's pinch: it zooms.
        _session.Wheel(moved.X, moved.Y, 1, Modifiers.Control);
        Assert.True(Vector3.Distance(_session.Camera.Eye, point) < distance);
    }

    [Fact]
    public void A_scroll_zooms_as_ever_unless_it_pans_and_a_sideways_scroll_alone_does_nothing()
    {
        var before = _session.Camera.Pose;
        _session.Wheel(OnTop.X, OnTop.Y, 0, Modifiers.None, deltaX: 1);
        Assert.Equal(before, _session.Camera.Pose);
    }

    [Fact]
    public void A_pinch_zooms_about_the_fingers_in_and_out()
    {
        var point = new Vector3(2, 3, 5);
        var start = At(point);
        var distance = Vector3.Distance(_session.Camera.Eye, point);
        _session.Magnify(start.X, start.Y, 0.25);
        Assert.True(Vector2.Distance(start, At(point)) < 0.5f);
        Assert.Equal(distance / 1.25f, Vector3.Distance(_session.Camera.Eye, point), distance * 1e-3f);
        _session.Magnify(start.X, start.Y, -0.2);
        Assert.Equal(distance, Vector3.Distance(_session.Camera.Eye, point), distance * 1e-3f);
        _session.Magnify(start.X, start.Y, 0); // nothing
        _session.Magnify(start.X, start.Y, double.NaN);
        Assert.Equal(distance, Vector3.Distance(_session.Camera.Eye, point), distance * 1e-3f);
    }

    [Fact]
    public void A_pinch_is_one_step_back_as_a_run_of_wheel_steps_is()
    {
        var before = _session.Camera.Pose;
        _session.Magnify(OnTop.X, OnTop.Y, 0.1);
        _session.Magnify(OnTop.X, OnTop.Y, 0.1);
        _session.Back();
        _time.Advance(ViewerSession.MoveTime);
        _session.Render();
        Assert.Equal(before, _session.Camera.Pose);
    }
}
