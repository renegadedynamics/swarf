using System.Numerics;
using Kerf.Modeling;
using Kerf.Swarf.Scene;
using Xunit;

namespace Kerf.Swarf.Viewer.Tests;

/// <summary>
/// The menu's click, the navigation presets as rows, the wheel's choices, the trackpad and the pinch (C15's keys and
/// navigation, D3 and D5): a right-click (or Ctrl+click on a Mac) opens the menu on release, never on the press and never
/// after a drag, however long it was held; each preset's rows do what they say, decided as the drag starts and held until
/// the buttons are let go; a left drag boxes in every preset, or orbits where the maker chooses.
/// </summary>
public sealed class NavigationTests
{
    private const int W = 800, H = 600;

    private readonly ManualTime _time = new();
    private readonly ViewerSession _session;
    private readonly List<(PickResult Pick, double X, double Y)> _menus = [];
    private readonly List<PickResult> _picks = [];
    private readonly List<(IReadOnlySet<ElementRef> Box, Modifiers Keys)> _boxes = [];

    public NavigationTests()
    {
        _session = new ViewerSession(labels: null, time: _time);
        _session.Resize(W, H, 1);
        _session.GlReady(new RecordingGl());
        _session.Scene = new SceneModel([SceneItem.FromShape("box", new Box(30, 20, 10))]);
        _session.MenuRequested += (p, x, y) => _menus.Add((p, x, y));
        _session.Picked += (p, _) => _picks.Add(p);
        _session.BoxPicked += (b, k) => _boxes.Add((b, k));
        _first = _session.Camera.Pose;
    }

    private readonly CameraPose _first;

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
    public void A_right_drag_past_the_slop_orbits_and_opens_no_menu()
    {
        var point = new Vector3(2, 3, 5);
        var start = At(point);
        var yaw = _session.Camera.Pose.Yaw;
        Drag(PointerButton.Right, start, new Vector2(50, 20));
        Assert.Empty(_menus);
        Assert.NotEqual(yaw, _session.Camera.Pose.Yaw);
        Assert.True(Vector2.Distance(start, At(point)) < 0.5f); // about the point under the pointer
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
    public void Ctrl_click_on_a_mac_opens_the_menu_and_a_ctrl_drag_is_the_right_buttons_orbit()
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
    public void Swarfs_own_preset_is_the_default_and_is_onshapes()
    {
        Assert.Same(Navigation.Swarf, _session.Navigation.Preset);
        Assert.Same(NavigationSettings.Default, _session.Navigation);
        Assert.Equal(DragAction.Box, NavigationSettings.Default.Drag(Buttons.Left, Modifiers.None));
        Assert.Equal(DragAction.Orbit, NavigationSettings.Default.Drag(Buttons.Right, Modifiers.None));
        Assert.Equal(DragAction.Pan, NavigationSettings.Default.Drag(Buttons.Middle, Modifiers.None));
        Assert.Equal(DragAction.Pan, NavigationSettings.Default.Drag(Buttons.Right, Modifiers.Shift));
        Assert.Equal(DragAction.Pan, NavigationSettings.Default.Drag(Buttons.Right, Modifiers.Control));
        Assert.True(_session.Navigation.ZoomToPointer);
        Assert.False(_session.Navigation.ReverseZoom);
        Assert.True(_session.Navigation.ForwardZoomsIn);
        Assert.False(_session.Navigation.Trackpad);
        Assert.False(_session.Navigation.LeftOrbits);
    }

    [Fact]
    public void Swarfs_own_and_as_in_onshape_have_the_same_rows_so_a_change_to_one_is_seen()
    {
        var onshape = Navigation.Find("onshape")!;
        Assert.Equal(Navigation.Swarf.Rows.OrderBy(r => r.ToString(), StringComparer.Ordinal), onshape.Rows.OrderBy(r => r.ToString(), StringComparer.Ordinal));
        Assert.Equal(Navigation.Swarf.WheelForwardZoomsIn, onshape.WheelForwardZoomsIn);
    }

    // Every row of the six presets (D3), with the keys page's words for the program.
    public static TheoryData<string, Buttons, Modifiers, DragAction> Rows() => new()
    {
        { "swarf", Buttons.Right, Modifiers.None, DragAction.Orbit },
        { "swarf", Buttons.Middle, Modifiers.None, DragAction.Pan },
        { "swarf", Buttons.Right, Modifiers.Shift, DragAction.Pan },
        { "swarf", Buttons.Right, Modifiers.Control, DragAction.Pan },
        { "fusion", Buttons.Middle, Modifiers.Shift, DragAction.Orbit },
        { "fusion", Buttons.Middle, Modifiers.None, DragAction.Pan },
        { "fusion", Buttons.Middle, Modifiers.Control | Modifiers.Shift, DragAction.Zoom },
        { "fusion", Buttons.Right, Modifiers.None, DragAction.None },
        { "onshape", Buttons.Right, Modifiers.None, DragAction.Orbit },
        { "onshape", Buttons.Middle, Modifiers.None, DragAction.Pan },
        { "onshape", Buttons.Right, Modifiers.Control, DragAction.Pan },
        { "onshape", Buttons.Right, Modifiers.Shift, DragAction.Pan },
        { "solidworks", Buttons.Middle, Modifiers.None, DragAction.Orbit },
        { "solidworks", Buttons.Middle, Modifiers.Control, DragAction.Pan },
        { "solidworks", Buttons.Middle, Modifiers.Shift, DragAction.Zoom },
        { "solidworks", Buttons.Middle, Modifiers.Alt, DragAction.Roll },
        { "solidworks", Buttons.Right, Modifiers.None, DragAction.None },
        { "blender", Buttons.Middle, Modifiers.None, DragAction.Orbit },
        { "blender", Buttons.Middle, Modifiers.Shift, DragAction.Pan },
        { "blender", Buttons.Middle, Modifiers.Control, DragAction.Zoom },
        { "blender", Buttons.Right, Modifiers.None, DragAction.None },
        { "plasticity", Buttons.Middle, Modifiers.None, DragAction.Orbit },
        { "plasticity", Buttons.Right, Modifiers.None, DragAction.Pan },
        { "freecad", Buttons.Middle, Modifiers.None, DragAction.Pan },
        { "freecad", Buttons.Middle | Buttons.Left, Modifiers.None, DragAction.Orbit },
        { "freecad", Buttons.Middle | Buttons.Right, Modifiers.None, DragAction.Orbit },
        { "freecad", Buttons.Right, Modifiers.None, DragAction.None },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void Each_preset_does_what_its_rows_say_in_the_view(string key, Buttons buttons, Modifiers keys, DragAction expected)
    {
        var preset = Navigation.Find(key)!;
        Assert.Equal(expected, preset.Drag(buttons, keys));
        _session.Navigation = new NavigationSettings(preset);
        Assert.Equal(expected, Seen(buttons, keys));
        Assert.Empty(_menus);
        Assert.Empty(_picks);
    }

    // Drags with the buttons (the first of them pressed first, the rest before the slop is passed) and keys, from a point
    // on the model, and says what the view did.
    private DragAction Seen(Buttons buttons, Modifiers keys, Modifiers letGo = Modifiers.None)
    {
        _session.Camera.Pose = _first; // each drag from the same view, so a tilt never reaches straight up
        var point = new Vector3(2, 3, 5);
        var start = At(point);
        var before = _session.Camera.Pose;
        var distance = Vector3.Distance(_session.Camera.Eye, point);
        var pressed = Each(buttons).ToList();
        var boxes = _boxes.Count;
        foreach (var b in pressed)
        {
            _session.PointerDown(start.X, start.Y, b, keys);
        }

        var by = new Vector2(0, -50); // up: a zoom drag zooms in
        for (var i = 1; i <= 5; i++)
        {
            _session.PointerMove(start.X + by.X * i / 5, start.Y + by.Y * i / 5, letGo); // the keys changed as soon as the button went down
        }

        foreach (var b in pressed)
        {
            _session.PointerUp(start.X + by.X, start.Y + by.Y, b, letGo);
        }

        var after = _session.Camera.Pose;
        if (_boxes.Count > boxes)
        {
            Assert.Equal(before, after);
            return DragAction.Box;
        }

        if (after == before)
        {
            return DragAction.None;
        }

        if (after.Roll != before.Roll)
        {
            Assert.Equal((before.Eye, before.Yaw, before.Pitch, before.Half), (after.Eye, after.Yaw, after.Pitch, after.Half)); // nothing but the roll
            return DragAction.Roll;
        }

        if (after.Pitch != before.Pitch || after.Yaw != before.Yaw)
        {
            Assert.True(Vector2.Distance(start, At(point)) < 0.5f); // about the point under the pointer
            return DragAction.Orbit;
        }

        if (Vector2.Distance(start + by, At(point)) < 0.5f)
        {
            return DragAction.Pan; // the point follows the pointer
        }

        Assert.True(Vector2.Distance(start, At(point)) < 0.5f); // towards the point where it began
        Assert.True(Vector3.Distance(_session.Camera.Eye, point) < distance); // up zooms in
        return DragAction.Zoom;
    }

    private static IEnumerable<PointerButton> Each(Buttons buttons)
    {
        // The middle first: a FreeCAD maker presses it and then the other.
        if (buttons.HasFlag(Buttons.Middle))
        {
            yield return PointerButton.Middle;
        }

        if (buttons.HasFlag(Buttons.Left))
        {
            yield return PointerButton.Left;
        }

        if (buttons.HasFlag(Buttons.Right))
        {
            yield return PointerButton.Right;
        }
    }

    // The variant sweep: each preset, each button and chord, each set of keys, the keys let go (or others pressed) as the
    // drag runs. What the drag does is always what its rows said for the keys held as it began.
    [Fact]
    public void Every_preset_button_and_keys_does_as_its_rows_say_whatever_keys_change_mid_drag()
    {
        Buttons[] chords = [Buttons.Left, Buttons.Middle, Buttons.Right, Buttons.Middle | Buttons.Left, Buttons.Middle | Buttons.Right];
        Modifiers[] held = [Modifiers.None, Modifiers.Shift, Modifiers.Control, Modifiers.Alt, Modifiers.Control | Modifiers.Shift];
        foreach (var preset in Navigation.All)
        {
            foreach (var leftOrbits in new[] { false, true })
            {
                var settings = new NavigationSettings(preset, LeftOrbits: leftOrbits);
                _session.Navigation = settings;
                foreach (var buttons in chords)
                {
                    foreach (var keys in held)
                    {
                        foreach (var letGo in new[] { Modifiers.None, Modifiers.Shift | Modifiers.Control | Modifiers.Alt })
                        {
                            var expected = settings.Drag(buttons, keys);
                            var seen = Seen(buttons, keys, letGo);
                            Assert.True(expected == seen, $"{preset.Key}, left orbits {leftOrbits}: {buttons} with {keys}, then {letGo}: {expected} expected, {seen} seen");
                        }
                    }
                }
            }
        }

        Assert.Empty(_menus);
    }

    [Fact]
    public void A_left_drag_boxes_from_empty_space_and_from_the_models_face_with_the_keys_held_as_it_began()
    {
        Drag(PointerButton.Left, new Vector2(10, 10), new Vector2(W - 20, H - 20));
        var (box, keys) = Assert.Single(_boxes);
        Assert.NotEmpty(box); // left to right: what is wholly inside
        Assert.Equal(Modifiers.None, keys);

        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Left, Modifiers.Control);
        _session.PointerMove(OnTop.X + 30, OnTop.Y + 30, Modifiers.None);
        _session.PointerUp(OnTop.X + 30, OnTop.Y + 30, PointerButton.Left, Modifiers.Shift); // let go with other keys
        Assert.Equal(2, _boxes.Count);
        Assert.Equal(Modifiers.Control, _boxes[1].Keys); // the press's keys, never the release's
        Assert.Empty(_picks);
    }

    [Fact]
    public void The_left_drag_does_as_its_words_say_with_every_combination_of_keys()
    {
        // The one rule for the left button (the review of keys 3): Shift or Ctrl among the keys, a box; otherwise (none, or
        // Alt alone) the plain left drag's, a box or, with Left drag orbits, an orbit. The words say the same.
        foreach (var preset in Navigation.All)
        {
            foreach (var leftOrbits in new[] { false, true })
            {
                for (var k = 0; k < 8; k++)
                {
                    var keys = (k & 1) != 0 ? Modifiers.Shift : 0;
                    keys |= (k & 2) != 0 ? Modifiers.Control : 0;
                    keys |= (k & 4) != 0 ? Modifiers.Alt : 0;
                    var boxing = keys.HasFlag(Modifiers.Shift) || keys.HasFlag(Modifiers.Control) || !leftOrbits;
                    Assert.Equal(boxing ? DragAction.Box : DragAction.Orbit, preset.Drag(Buttons.Left, keys, leftOrbits));
                }

                var words = preset.Description(leftOrbits);
                Assert.Contains(leftOrbits ? "Shift+left drag or Ctrl+left drag draws a box" : "Left drag draws a box", words, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void On_a_mac_the_words_name_cmd_and_option()
    {
        var words = Navigation.Find("solidworks")!.Description(leftOrbits: true, mac: true);
        Assert.Contains("Cmd+middle drag pans", words, StringComparison.Ordinal);
        Assert.Contains("Option+middle drag rolls", words, StringComparison.Ordinal);
        Assert.Contains("Cmd toggles", words, StringComparison.Ordinal);
        Assert.DoesNotContain("Ctrl", words, StringComparison.Ordinal);
        Assert.DoesNotContain("Alt+", words, StringComparison.Ordinal);
    }

    [Fact]
    public void A_still_right_click_opens_the_menu_in_every_preset()
    {
        foreach (var preset in Navigation.All)
        {
            foreach (var leftOrbits in new[] { false, true })
            {
                _session.Navigation = new NavigationSettings(preset, LeftOrbits: leftOrbits);
                var menus = _menus.Count;
                _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Right);
                _session.PointerUp(OnTop.X + 1, OnTop.Y, PointerButton.Right, Modifiers.None);
                Assert.True(menus + 1 == _menus.Count, preset.Key);
            }
        }
    }

    [Fact]
    public void The_back_and_forward_buttons_do_nothing_while_a_drag_is_under_way()
    {
        _session.Wheel(OnTop.X, OnTop.Y, 3);
        _time.Advance(ViewerSession.WheelRun * 2);
        var zoomed = _session.Camera.Pose;
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Right);
        _session.PointerMove(OnTop.X + 30, OnTop.Y);
        var orbiting = _session.Camera.Pose;
        BrowserPointer.Apply(_session, 0 | (3 << 4), OnTop.X + 30, OnTop.Y); // back, mid-drag: ignored, on every head
        _session.Back();
        Assert.Equal(orbiting, _session.Camera.Pose);
        _session.PointerUp(OnTop.X + 30, OnTop.Y, PointerButton.Right, Modifiers.None);
        _session.Back(); // after it, back to before the orbit
        _time.Advance(ViewerSession.MoveTime);
        _session.Render();
        Assert.Equal(zoomed, _session.Camera.Pose);
    }

    [Fact]
    public void A_chord_that_loses_the_capture_ends_and_the_next_press_starts_afresh()
    {
        _session.Navigation = new NavigationSettings(Navigation.Find("freecad")!);
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Middle);
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Left);
        _session.PointerMove(OnTop.X + 30, OnTop.Y);
        BrowserPointer.Apply(_session, 4, OnTop.X + 30, OnTop.Y); // the browser's lostpointercapture (the desktop's calls CancelPointer)
        var after = _session.Camera.Pose;
        _session.PointerMove(OnTop.X + 80, OnTop.Y);
        Assert.Equal(after, _session.Camera.Pose); // no longer orbiting
        _session.PointerUp(OnTop.X + 80, OnTop.Y, PointerButton.Left, Modifiers.None); // a stray release: nothing
        _session.PointerUp(OnTop.X + 80, OnTop.Y, PointerButton.Middle, Modifiers.None);
        Assert.Empty(_picks);
        Assert.Empty(_menus);

        // A box under way, lost: picks nothing. Then a click picks, as any.
        _session.PointerDown(10, 10, PointerButton.Left);
        _session.PointerMove(200, 200);
        _session.CancelPointer();
        _session.PointerUp(200, 200, PointerButton.Left, Modifiers.None);
        Assert.Empty(_boxes);
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Left);
        _session.PointerUp(OnTop.X, OnTop.Y, PointerButton.Left, Modifiers.None);
        Assert.Single(_picks);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_host_decides_a_left_drag_by_its_mode_ahead_of_left_drag_orbits(bool leftOrbits)
    {
        // Sketch mode's Select tool: a box whatever the setting (the review of keys 3: Left drag orbits yields to sketch mode).
        _session.Navigation = NavigationSettings.Default with { LeftOrbits = leftOrbits };
        _session.LeftDragIs = () => LeftDrag.Box;
        var pose = _session.Camera.Pose;
        Drag(PointerButton.Left, OnTop, new Vector2(40, 30));
        Assert.Single(_boxes);
        Assert.Equal(pose, _session.Camera.Pose);

        // A tool's: nothing moves, no box, the plane's point reported as the drag goes, and where it is let go, a click.
        _session.DrawingPlane = new System.Numerics.Plane(Vector3.UnitZ, -5); // the box's top
        _session.LeftDragIs = () => LeftDrag.Tool;
        var pointed = new List<Vector3?>();
        var clicked = new List<Vector3>();
        _session.PlanePointer += p => pointed.Add(p);
        _session.PlaneClicked += (p, _) => clicked.Add(p);
        Drag(PointerButton.Left, OnTop, new Vector2(40, 30));
        Assert.Single(_boxes);
        Assert.Equal(pose, _session.Camera.Pose);
        Assert.True(pointed.Count >= 4, $"{pointed.Count} points reported during the drag");
        var end = Assert.Single(clicked);
        Assert.True(Vector3.Distance(end, pointed[^1]!.Value) < 1e-3f); // the preview followed it to where it ended
        Assert.True(Vector2.Distance(OnTop + new Vector2(40, 30), At(end)) < 0.5f);

        // A chord, and a right drag, are still the preset's.
        Drag(PointerButton.Right, OnTop, new Vector2(40, 0));
        Assert.NotEqual(pose, _session.Camera.Pose);
    }

    [Fact]
    public void A_box_replaces_the_picks_with_shift_adds_and_with_ctrl_toggles_keeping_the_order()
    {
        string[] picked = ["a", "b", "c"], caught = ["c", "d", "d"];
        Assert.Equal(["c", "d"], BoxPicks.Apply(picked, caught, Modifiers.None));
        Assert.Equal(["a", "b", "c", "d"], BoxPicks.Apply(picked, caught, Modifiers.Shift));
        Assert.Equal(["a", "b", "d"], BoxPicks.Apply(picked, caught, Modifiers.Control));
        Assert.Equal(["a", "b", "d"], BoxPicks.Apply(picked, caught, Modifiers.Control | Modifiers.Shift)); // Ctrl wins
        Assert.Empty(BoxPicks.Apply(picked, Array.Empty<string>(), Modifiers.None));
    }

    [Fact]
    public void A_left_click_is_still_a_pick_and_with_left_drag_orbits_a_plain_left_drag_orbits_and_shift_still_boxes()
    {
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Left);
        _session.PointerUp(OnTop.X + 1, OnTop.Y, PointerButton.Left, Modifiers.None);
        Assert.Single(_picks);

        _session.Navigation = NavigationSettings.Default with { LeftOrbits = true };
        var yaw = _session.Camera.Pose.Yaw;
        Drag(PointerButton.Left, OnTop, new Vector2(40, 0));
        Assert.NotEqual(yaw, _session.Camera.Pose.Yaw);
        Assert.Empty(_boxes);
        Drag(PointerButton.Left, OnTop, new Vector2(40, 40), Modifiers.Shift);
        Assert.Single(_boxes);
    }

    [Fact]
    public void A_button_pressed_after_the_drag_began_is_ignored_and_so_is_its_release()
    {
        _session.Navigation = new NavigationSettings(Navigation.Find("freecad")!);
        var point = new Vector3(2, 3, 5);
        var start = At(point);
        var yaw = _session.Camera.Pose.Yaw;
        _session.PointerDown(start.X, start.Y, PointerButton.Middle);
        _session.PointerMove(start.X + 20, start.Y);           // a pan has begun
        _session.PointerDown(start.X + 20, start.Y, PointerButton.Left); // too late to make a chord
        _session.PointerMove(start.X + 40, start.Y);
        _session.PointerUp(start.X + 40, start.Y, PointerButton.Left, Modifiers.None); // ignored: the pan goes on
        _session.PointerMove(start.X + 60, start.Y);
        _session.PointerUp(start.X + 60, start.Y, PointerButton.Middle, Modifiers.None);
        Assert.Equal(yaw, _session.Camera.Pose.Yaw);
        Assert.True(Vector2.Distance(start + new Vector2(60, 0), At(point)) < 0.5f);
        Assert.Empty(_picks);
        Assert.Empty(_boxes);
    }

    [Fact]
    public void A_chord_held_until_both_buttons_are_let_go_and_never_a_click()
    {
        _session.Navigation = new NavigationSettings(Navigation.Find("freecad")!);
        var yaw = _session.Camera.Pose.Yaw;
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Middle);
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Left);
        _session.PointerMove(OnTop.X + 30, OnTop.Y);
        _session.PointerUp(OnTop.X + 30, OnTop.Y, PointerButton.Middle, Modifiers.None); // one let go: still orbiting
        _session.PointerMove(OnTop.X + 60, OnTop.Y);
        var turned = _session.Camera.Pose.Yaw;
        Assert.NotEqual(yaw, turned);
        _session.PointerUp(OnTop.X + 60, OnTop.Y, PointerButton.Left, Modifiers.None);
        _session.PointerMove(OnTop.X + 90, OnTop.Y);
        Assert.Equal(turned, _session.Camera.Pose.Yaw); // over
        Assert.Empty(_picks);

        // Pressed together and let go without moving: neither a pick nor the menu.
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Right);
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Middle);
        _session.PointerUp(OnTop.X, OnTop.Y, PointerButton.Middle, Modifiers.None);
        _session.PointerUp(OnTop.X, OnTop.Y, PointerButton.Right, Modifiers.None);
        Assert.Empty(_menus);
        Assert.Empty(_picks);
    }

    [Fact]
    public void A_double_click_of_the_middle_button_fits_everything()
    {
        _session.Wheel(OnTop.X, OnTop.Y, 5);
        var zoomed = _session.Camera.Pose;
        _session.PointerDown(OnTop.X, OnTop.Y, PointerButton.Middle);
        _session.PointerUp(OnTop.X, OnTop.Y, PointerButton.Middle, Modifiers.None);
        Assert.Equal(zoomed, _session.Camera.Pose); // one click: nothing
        _time.Advance(TimeSpan.FromMilliseconds(100));
        _session.PointerDown(OnTop.X + 1, OnTop.Y, PointerButton.Middle);
        _session.PointerUp(OnTop.X + 1, OnTop.Y, PointerButton.Middle, Modifiers.None);
        _time.Advance(ViewerSession.MoveTime);
        _session.Render();
        Assert.True(Vector3.Distance(_session.Camera.Eye, Vector3.Zero) > Vector3.Distance(zoomed.Eye, Vector3.Zero));
        Assert.Empty(_picks);
    }

    [Fact]
    public void Every_preset_has_a_distinct_key_and_name_and_its_words_name_each_row()
    {
        Assert.Equal(7, Navigation.All.Count);
        Assert.Equal(Navigation.All.Count, Navigation.All.Select(n => n.Key).Distinct().Count());
        Assert.Equal(Navigation.All.Count, Navigation.All.Select(n => n.Name).Distinct().Count());
        Assert.Null(Navigation.Find("no such preset"));
        Assert.Null(Navigation.Find("right-orbits")); // an unreleased build's: not mapped (owner, 2 December 2026)
        foreach (var preset in Navigation.All)
        {
            var words = preset.Description();
            Assert.StartsWith("Left drag draws a box to pick (Shift adds, Ctrl toggles)", words, StringComparison.Ordinal);
            Assert.Contains(preset.WheelForwardZoomsIn ? "forward zooms in" : "forward zooms out", words, StringComparison.Ordinal);
            foreach (var row in preset.Rows)
            {
                Assert.Contains(row.Action.ToString().ToLowerInvariant() switch { "orbit" => "orbits", "pan" => "pans", "zoom" => "zooms", var a => a }, words, StringComparison.Ordinal);
            }

            var orbiting = preset.Description(leftOrbits: true);
            Assert.Contains("Shift+left drag or Ctrl+left drag draws a box", orbiting, StringComparison.Ordinal);
            Assert.Contains("eft drag", orbiting.Split(';').Single(p => p.Contains("orbits", StringComparison.Ordinal)), StringComparison.Ordinal);
        }

        Assert.Equal("Swarf's own", Navigation.Swarf.Name);
        Assert.Equal("As in SOLIDWORKS", Navigation.Find("solidworks")!.Name);
    }

    [Fact]
    public void The_wheel_zooms_as_the_preset_has_it_and_reversed_the_other_way()
    {
        var point = new Vector3(2, 3, 5);
        foreach (var preset in Navigation.All)
        {
            foreach (var reversed in new[] { false, true })
            {
                _session.Navigation = new NavigationSettings(preset, ReverseZoom: reversed);
                _session.FitAll(animate: false);
                var start = At(point);
                var distance = Vector3.Distance(_session.Camera.Eye, point);
                _session.Wheel(start.X, start.Y, 1);
                var inward = Vector3.Distance(_session.Camera.Eye, point) < distance;
                Assert.True(inward == (preset.WheelForwardZoomsIn != reversed), $"{preset.Key}, reversed {reversed}");
            }
        }

        Assert.False(Navigation.Find("solidworks")!.WheelForwardZoomsIn);
        Assert.Single(Navigation.All, n => !n.WheelForwardZoomsIn);
    }

    [Fact]
    public void Zooming_to_the_middle_keeps_the_middle_where_it_is_not_the_pointer()
    {
        _session.Navigation = NavigationSettings.Default with { ZoomToPointer = false };
        var hit = _session.PickAt(W / 2.0, H / 2.0, ElementKinds.Faces).Top!.Value.Point;
        _session.Wheel(10, 10, 1);
        Assert.True(Vector2.Distance(new Vector2(W / 2f, H / 2f), At(hit)) < 0.5f);
    }

    [Fact]
    public void With_a_trackpad_two_fingers_orbit_with_shift_they_pan_and_ctrl_zooms()
    {
        var point = new Vector3(2, 3, 5);
        var start = At(point);
        var distance = Vector3.Distance(_session.Camera.Eye, point);
        _session.Navigation = NavigationSettings.Default with { Trackpad = true };

        // Two fingers: an orbit about the point under them, as a drag of ScrollStep pixels a step.
        var yaw = _session.Camera.Pose.Yaw;
        _session.Wheel(start.X, start.Y, 0, Modifiers.None, deltaX: 0.5);
        Assert.NotEqual(yaw, _session.Camera.Pose.Yaw);
        Assert.True(Vector2.Distance(start, At(point)) < 0.5f);
        var turned = _session.Camera.Pose.Yaw;
        Assert.Equal(-0.5f * 0.008f * (float)ViewerSession.ScrollStep, turned - yaw, 1e-4f);

        // With Shift, a pan, as a scrolled page moves.
        _time.Advance(ViewerSession.WheelRun * 2);
        _session.Wheel(start.X, start.Y, 1, Modifiers.Shift, deltaX: 0.5);
        var moved = At(point);
        Assert.Equal(turned, _session.Camera.Pose.Yaw);
        Assert.Equal(start.X + ViewerSession.ScrollStep / 2, moved.X, 0.5f);
        Assert.Equal(start.Y + ViewerSession.ScrollStep, moved.Y, 0.5f);

        // Ctrl with the scroll is how Windows and the browsers send a pinch: it zooms, in as the fingers part, whatever way
        // the preset's wheel turns.
        foreach (var preset in Navigation.All)
        {
            _session.Navigation = new NavigationSettings(preset, Trackpad: true);
            var before = Vector3.Distance(_session.Camera.Eye, point);
            _session.Wheel(moved.X, moved.Y, 1, Modifiers.Control);
            Assert.True(Vector3.Distance(_session.Camera.Eye, point) < before, preset.Key);
        }

        Assert.True(Vector3.Distance(_session.Camera.Eye, point) < distance);
    }

    [Fact]
    public void Without_a_trackpad_the_scroll_zooms_and_a_sideways_scroll_alone_does_nothing()
    {
        var before = _session.Camera.Pose;
        _session.Wheel(OnTop.X, OnTop.Y, 0, Modifiers.None, deltaX: 1);
        Assert.Equal(before, _session.Camera.Pose);
    }

    [Fact]
    public void A_run_of_two_finger_orbits_is_one_step_back()
    {
        _session.Navigation = NavigationSettings.Default with { Trackpad = true };
        var before = _session.Camera.Pose;
        _session.Wheel(OnTop.X, OnTop.Y, 0.2, Modifiers.None, deltaX: 0.3);
        _session.Wheel(OnTop.X, OnTop.Y, 0.2, Modifiers.None, deltaX: 0.3);
        _session.Back();
        _time.Advance(ViewerSession.MoveTime);
        _session.Render();
        Assert.Equal(before, _session.Camera.Pose);
    }

    [Fact]
    public void The_browsers_buttons_back_and_forward_step_through_the_history_and_others_are_ignored()
    {
        var first = _session.Camera.Pose;
        _session.Wheel(OnTop.X, OnTop.Y, 3);
        var zoomed = _session.Camera.Pose;
        // A pen's eraser (webgl.js's 15) pressed, moved and let go: nothing, where it was once taken for the right button.
        BrowserPointer.Apply(_session, 0 | (BrowserPointer.Other << 4), OnTop.X, OnTop.Y);
        BrowserPointer.Apply(_session, 1 | (BrowserPointer.Other << 4), OnTop.X + 40, OnTop.Y);
        BrowserPointer.Apply(_session, 2 | (BrowserPointer.Other << 4), OnTop.X + 40, OnTop.Y);
        Assert.Equal(zoomed, _session.Camera.Pose);
        Assert.Empty(_menus);

        BrowserPointer.Apply(_session, 0 | (3 << 4), OnTop.X, OnTop.Y); // back
        BrowserPointer.Apply(_session, 2 | (3 << 4), OnTop.X, OnTop.Y);
        _time.Advance(ViewerSession.MoveTime);
        _session.Render();
        Assert.Equal(first, _session.Camera.Pose);
        BrowserPointer.Apply(_session, 0 | (4 << 4), OnTop.X, OnTop.Y); // forward
        BrowserPointer.Apply(_session, 2 | (4 << 4), OnTop.X, OnTop.Y);
        _time.Advance(ViewerSession.MoveTime);
        _session.Render();
        Assert.Equal(zoomed, _session.Camera.Pose);
        Assert.Empty(_menus);
        Assert.Empty(_picks);

        // The three buttons, with their keys, as before: a right click (Ctrl, 2, packed at bit 8) opens the menu.
        BrowserPointer.Apply(_session, 0 | (2 << 4) | (2 << 8), OnTop.X, OnTop.Y);
        BrowserPointer.Apply(_session, 2 | (2 << 4) | (2 << 8), OnTop.X, OnTop.Y);
        Assert.Single(_menus);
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
