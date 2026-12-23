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
    private readonly RecordingGl _gl = new();

    public GripsTests()
    {
        _session = new ViewerSession(labels: null, time: new ManualTime());
        _session.Resize(W, H, 1);
        _session.GlReady(_gl);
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
    public void A_press_off_the_handle_is_the_models_and_a_click_on_it_is_a_release_that_did_not_move()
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
        Assert.Equal(camera, _session.Camera.Pose); // the model's: a left drag draws a box (Keys 3)
        Assert.NotNull(_session.LastBox);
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

        // A press where they would be is the model's: a left drag draws a box (Keys 3).
        _session.PointerDown(W / 2, H / 2, PointerButton.Left);
        _session.PointerMove(W / 2 + 30, H / 2 + 30);
        _session.PointerUp(W / 2 + 30, H / 2 + 30, PointerButton.Left, Modifiers.None);
        Assert.Equal(camera, _session.Camera.Pose);
        Assert.NotNull(_session.LastBox);
    }

    [Fact]
    public void Handles_are_drawn_in_a_pass_of_their_own_over_everything_with_the_depth_test_off_and_other_marks_keep_theirs()
    {
        // A handle's lines in one vertex array, a host's mark in another, told apart by their colours (the handles take
        // the viewer's accent; the mark is pure red): every draw of the handle's is with the depth test off, after the
        // model's and the mark's, and the mark's with it on. What a press takes is then what is seen, behind a part too.
        _session.Marks = [new Mark(Vector3.Zero, new Vector3(10, 0, 0), new Vector3(1, 0, 0))];
        _session.Grips = [new GripMark("a", GripShape.Arrow, new Vector3(0, 0, -20), Vector3.UnitX, 10)];
        _gl.Draws.Clear();
        _gl.DrawnArrays.Clear();
        _gl.DrawUniforms.Clear();
        _session.Render();

        // Each thick-line array by whether it holds the red mark (r = 1, g = 0, b = 0: the ninth to eleventh of a corner's twelve floats).
        var thick = _gl.DrawnArrays.Select((a, i) => (Array: a, Draw: _gl.Draws[i], Index: i)).Where(d => _gl.DrawUniforms[d.Index].ContainsKey("width")).ToList();
        bool Red(int array) => _gl.VertexData[array].Data.Chunk(_gl.VertexData[array].Sizes.Sum()).Any(v => v.Skip(8).Take(3).SequenceEqual([1f, 0f, 0f]));
        var mark = thick.Where(d => Red(d.Array)).ToList();
        var grip = thick.Where(d => !Red(d.Array)).ToList();
        Assert.NotEmpty(mark);
        Assert.NotEmpty(grip);
        Assert.All(mark, d => Assert.True(d.Draw.DepthTest, "a host's mark keeps the depth test"));
        Assert.All(grip, d => Assert.False(d.Draw.DepthTest, "a handle is drawn over everything"));
        Assert.True(grip.Min(d => d.Index) > mark.Max(d => d.Index), "the handles come after the other marks");
        Assert.Contains(Drawing.Gl.DepthTest, _gl.Enabled); // and the depth test is back on after them
    }

    [Fact]
    public void A_handle_not_asked_for_over_the_model_takes_only_its_drawn_pixels_and_over_empty_space_its_reach()
    {
        // The box is 30 × 20 under the camera (x within ±15 mm). An arrow along +X whose head (2 to 6.5 mm beyond its tip,
        // 8 pixels wide) lies over the box, and one whose head lies beyond it, over nothing.
        var over = new GripMark("over", GripShape.Arrow, Vector3.Zero, Vector3.UnitX, 2);
        var beyond = new GripMark("beyond", GripShape.Arrow, new Vector3(0, 5, 10), Vector3.UnitX, 20);
        _session.Grips = [over, beyond];
        var (x, y) = Pixel(6, 0); // on the first's head, over the box
        Assert.NotNull(_session.PickAt(x, y, _session.Filter).Top);
        Assert.True(_session.GripDrawnAt(over, x, y));
        Assert.Equal("over", _session.GripAt(x, y));
        Assert.False(_session.GripDrawnAt(over, x, y + 6));
        Assert.Null(_session.GripAt(x, y + 6)); // 6 pixels off its line: the box's, not the handle's
        (x, y) = Pixel(24, 5); // on the second's head, over nothing
        Assert.Null(_session.PickAt(x, y + 6, _session.Filter).Top);
        Assert.Equal("beyond", _session.GripAt(x, y + 6)); // its reach, 6 pixels off: nothing else can be meant
        // Asked for, the first keeps its reach over the box too.
        _session.Grips = [over with { Asked = true }];
        (x, y) = Pixel(6, 0);
        Assert.Equal("over", _session.GripAt(x, y + 6));
    }

    [Fact]
    public void A_square_is_taken_anywhere_inside_it_and_a_drag_is_said_as_two_figures_in_its_plane()
    {
        // The XY square of a triad at the origin: its first value along +X, its second along Z × X = +Y, drawn from 22 to
        // 40 pixels out along each (2.75 to 5 mm at 0.125 mm a pixel).
        var square = new GripMark("xy", GripShape.Square, Vector3.Zero, Vector3.UnitZ, 0) { Zero = Vector3.UnitX, Asked = true }; // the triad's, asked for
        _session.Grips = [square];
        var said = new List<(double, double)>();
        _session.GripDraggedInPlane += (_, along, across, _) => said.Add((along, across));
        Assert.True(_session.GripLegible(square));
        var (x, y) = Pixel(4, 4); // inside it, 32 pixels out each way
        Assert.Equal("xy", _session.GripAt(x, y));
        Assert.Null(_session.GripAt(Pixel(0, 0).X, Pixel(0, 0).Y)); // its plane's nought is the model's
        Assert.Null(_session.GripAt(Pixel(8, 8).X, Pixel(8, 8).Y)); // beyond it and its reach

        var camera = _session.Camera.Pose;
        _session.PointerDown(x, y, PointerButton.Left);
        // 80 pixels right is 10 mm along X; 40 pixels up the screen is 5 mm along Y.
        _session.PointerMove(x + 80, y - 40);
        Assert.Equal(10, said[^1].Item1, 3);
        Assert.Equal(5, said[^1].Item2, 3);
        _session.PointerUp(x + 80, y - 40, PointerButton.Left, Modifiers.None);
        Assert.Equal(camera, _session.Camera.Pose);
    }

    [Fact]
    public void A_square_seen_edge_on_is_not_legible_and_a_press_where_it_would_be_is_the_models()
    {
        // Straight down: the YZ and ZX squares are seen edge on, so neither is drawn or taken; where they would be, a press
        // is the model's (here, an orbit).
        var yz = new GripMark("yz", GripShape.Square, Vector3.Zero, Vector3.UnitX, 0) { Zero = Vector3.UnitY };
        var zx = new GripMark("zx", GripShape.Square, Vector3.Zero, Vector3.UnitY, 0) { Zero = Vector3.UnitZ };
        _session.Grips = [yz, zx];
        Assert.False(_session.GripLegible(yz));
        Assert.False(_session.GripLegible(zx));
        foreach (var (mx, my) in new[] { (0.0, 4.0), (4.0, 0.0), (0.0, 3.0), (3.0, 0.0) })
        {
            Assert.Null(_session.GripAt(Pixel(mx, my).X, Pixel(mx, my).Y));
        }

        var camera = _session.Camera.Pose;
        var (x, y) = Pixel(0, 4);
        _session.PointerDown(x, y, PointerButton.Left);
        _session.PointerMove(x + 30, y + 30);
        _session.PointerUp(x + 30, y + 30, PointerButton.Left, Modifiers.None);
        Assert.Equal(camera, _session.Camera.Pose); // the model's: a left drag draws a box (Keys 3)
        Assert.NotNull(_session.LastBox);
    }

    [Fact]
    public void A_triads_ring_that_would_cross_its_arrows_is_put_away_and_a_press_there_is_the_models()
    {
        // A ring of 5 mm (40 pixels) about Z, set clear of the arrows' heads: inside their reach, it isn't legible.
        var small = new GripMark("r", GripShape.Ring, Vector3.Zero, Vector3.UnitZ, 0) { Zero = Vector3.UnitX, Radius = 5, LeastRadius = ViewerSession.GripArrowsReach };
        var large = small with { Id = "R", Radius = 20 };
        _session.Grips = [small];
        Assert.False(_session.GripLegible(small));
        Assert.True(_session.GripLegible(small with { LeastRadius = 0 }));
        Assert.True(_session.GripLegible(large));
        var (x, y) = Pixel(0, -5);
        Assert.Null(_session.GripAt(x, y));
    }
}
