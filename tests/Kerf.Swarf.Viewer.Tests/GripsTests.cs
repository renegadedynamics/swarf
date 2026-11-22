using System.Numerics;
using Kerf.Modeling;
using Kerf.Swarf.Scene;
using Xunit;

namespace Kerf.Swarf.Viewer.Tests;

/// <summary>
/// The host's handles in the viewer (C17, proposed): a left press on one takes it, never the camera; a drag is said as
/// how far along its line or round its ring the pointer has taken it, worked out here by hand from a camera looking
/// straight down, square on (orthographic, half the height 50 mm, 1000 × 800 pixels: 0.125 mm a pixel); a ring counts on
/// past a half turn; a press off the handle still orbits.
/// </summary>
public sealed class GripsTests
{
    private const int W = 1000, H = 800;

    private readonly ViewerSession _session;

    public GripsTests()
    {
        _session = new ViewerSession(labels: null, time: new ManualTime());
        _session.Resize(W, H, 1);
        _session.GlReady(new RecordingGl());
        _session.Scene = new SceneModel([SceneItem.FromShape("box", new Box(30, 20, 10))]);
        _session.Orthographic = true;
        // Straight down, +Y up the screen: x pixels = (x / 62.5 + 1) / 2 × 1000, y pixels = (1 − y / 50) / 2 × 800.
        _session.Camera.Pose = new CameraPose(new Vector3(0, 0, 100), MathF.PI / 2, -MathF.PI / 2, 50);
    }

    private static (double X, double Y) Pixel(double x, double y) => ((x / 62.5 + 1) / 2 * W, (1 - y / 50) / 2 * H);

    [Fact]
    public void An_arrow_is_taken_by_its_head_and_a_drag_along_it_is_said_in_millimetres_from_where_it_was_pressed()
    {
        // An arrow along +X from the origin, its tip 10 mm out: its head runs from 16 to 52 pixels beyond (2 to 6.5 mm).
        _session.Grips = [new GripMark("a", GripShape.Arrow, Vector3.Zero, Vector3.UnitX, 10)];
        var said = new List<double>();
        var pressed = new List<string>();
        _session.GripPressed += (id, _) => pressed.Add(id);
        _session.GripDragged += (_, along, _) => said.Add(along);
        var camera = _session.Camera.Pose;

        var (x, y) = Pixel(13, 0); // on the head, 3 mm (24 pixels) past the tip
        Assert.Equal("a", _session.GripAt(x, y));
        Assert.Null(_session.GripAt(x, y + 20)); // 20 pixels off: beyond the reach
        _session.PointerDown(x, y, PointerButton.Left);
        Assert.Equal(["a"], pressed);
        // 80 pixels right is 10 mm, and 30 pixels down off the line counts for nothing: the nearest point on the line.
        _session.PointerMove(x + 80, y + 30);
        Assert.Equal(20, said[^1], 3);
        _session.PointerUp(x + 80, y + 30, PointerButton.Left, Modifiers.None);
        Assert.Equal(camera, _session.Camera.Pose); // the camera never moved
    }

    [Fact]
    public void A_ring_is_said_in_degrees_and_counts_on_past_a_half_turn()
    {
        // A ring of 20 mm about +Z (seen from its tip: anticlockwise is positive), nought along +X, its knob at 0°.
        _session.Grips = [new GripMark("r", GripShape.Ring, Vector3.Zero, Vector3.UnitZ, 0) { Zero = Vector3.UnitX, Radius = 20 }];
        var said = new List<double>();
        _session.GripDragged += (_, along, _) => said.Add(along);
        // Pressed on the ring 30° short of its knob (never at the knob itself, which is the model's), so it reads from −30°.
        Assert.Null(_session.GripAt(Pixel(20, 0).X, Pixel(20, 0).Y));
        var (x, y) = Pixel(20 * Math.Cos(-Math.PI / 6), 20 * Math.Sin(-Math.PI / 6));
        _session.PointerDown(x, y, PointerButton.Left);
        (x, y) = Pixel(0, 20);
        _session.PointerMove(x, y);
        Assert.Equal(120, said[^1], 3); // from −30° to 90°
        (x, y) = Pixel(-20, 0.5);
        _session.PointerMove(x, y);
        (x, y) = Pixel(-20, -0.5);
        _session.PointerMove(x, y);
        Assert.True(said[^1] > 210); // on past the half turn, never back round
        (x, y) = Pixel(0, -20);
        _session.PointerMove(x, y);
        Assert.Equal(300, said[^1], 3);
        _session.PointerUp(x, y, PointerButton.Left, Modifiers.None);
    }

    [Fact]
    public void A_press_off_the_handle_orbits_as_ever_and_a_click_on_it_is_a_release_that_did_not_move()
    {
        _session.Grips = [new GripMark("a", GripShape.Arrow, Vector3.Zero, Vector3.UnitX, 10)];
        var released = new List<bool>();
        _session.GripReleased += (_, moved, _) => released.Add(moved);
        var (x, y) = Pixel(13, 0);
        _session.PointerDown(x, y, PointerButton.Left);
        _session.PointerUp(x + 1, y, PointerButton.Left, Modifiers.None);
        Assert.Equal([false], released);

        var camera = _session.Camera.Pose;
        (x, y) = Pixel(0, 30);
        _session.PointerDown(x, y, PointerButton.Left);
        _session.PointerMove(x + 60, y + 40);
        _session.PointerUp(x + 60, y + 40, PointerButton.Left, Modifiers.None);
        Assert.NotEqual(camera, _session.Camera.Pose);
        Assert.Single(released);
    }

    [Fact]
    public void A_handle_taken_away_while_held_is_let_go_as_a_release_that_did_not_move()
    {
        _session.Grips = [new GripMark("a", GripShape.Arrow, Vector3.Zero, Vector3.UnitX, 10)];
        var released = new List<bool>();
        _session.GripReleased += (_, moved, _) => released.Add(moved);
        var (x, y) = Pixel(13, 0);
        _session.PointerDown(x, y, PointerButton.Left);
        _session.PointerMove(x + 40, y);
        _session.Grips = [];
        Assert.Equal([false], released);
        Assert.Null(_session.GripHeld);
    }
    [Fact]
    public void An_arrow_seen_end_on_or_a_ring_seen_edge_on_is_not_legible_and_takes_no_press()
    {
        // Straight down: an arrow up Z is seen end on, a ring about X edge on; an arrow along X and a ring about Z are legible.
        var up = new GripMark("up", GripShape.Arrow, Vector3.Zero, Vector3.UnitZ, 10);
        var edge = new GripMark("edge", GripShape.Ring, Vector3.Zero, Vector3.UnitX, 0) { Zero = Vector3.UnitY, Radius = 20 };
        var across = new GripMark("across", GripShape.Arrow, Vector3.Zero, Vector3.UnitX, 10);
        _session.Grips = [up, edge];
        Assert.False(_session.GripLegible(up));
        Assert.False(_session.GripLegible(edge));
        Assert.True(_session.GripLegible(across));
        var camera = _session.Camera.Pose;
        for (var dx = -60; dx <= 60; dx += 6)
        {
            for (var dy = -60; dy <= 60; dy += 6)
            {
                Assert.Null(_session.GripAt(W / 2 + dx, H / 2 + dy));
            }
        }

        // A press where they would be is the model's: a drag orbits.
        _session.PointerDown(W / 2, H / 2, PointerButton.Left);
        _session.PointerMove(W / 2 + 30, H / 2 + 30);
        _session.PointerUp(W / 2 + 30, H / 2 + 30, PointerButton.Left, Modifiers.None);
        Assert.NotEqual(camera, _session.Camera.Pose);
    }
}
