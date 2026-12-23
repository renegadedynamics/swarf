using System.Numerics;
using Kerf.Modeling;
using Kerf.Swarf.Scene;
using Xunit;

namespace Kerf.Swarf.Viewer.Tests;

/// <summary>
/// The view moved by keys (the roadmap's keys step 2), apart from any head, across the variants a reviewer would try:
/// perspective and orthographic, a face flat and curved, an item drawn moved (exploded), a run of presses each from where
/// the view was going, and the turns at the straight up and straight down.
/// </summary>
public sealed class KeyMovesTests
{
    private const int W = 800, H = 600;

    private readonly ManualTime _time = new();
    private readonly ViewerSession _session;

    public KeyMovesTests()
    {
        _session = new ViewerSession(labels: null, time: _time);
        _session.Resize(W, H, 1);
        _session.GlReady(new RecordingGl());
        _session.Scene = new SceneModel([SceneItem.FromShape("box", new Box(30, 20, 10))]);
    }

    private Vector3 Forward => Camera.ForwardOf(_session.Destination.Yaw, _session.Destination.Pitch);

    private static void Near(Vector3 expected, Vector3 actual, float within = 1e-5f) =>
        Assert.True(Vector3.Distance(expected, actual) < within, $"Expected {expected}, got {actual}.");

    private ElementRef FaceWhere(string item, Func<Bounds, bool> where)
    {
        var scene = _session.Scene.Find(item)!;
        return new ElementRef(item, ElementKind.Face, Enumerable.Range(0, scene.FaceCount).First(f => where(scene.BoundsOf(ElementKind.Face, f))));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Each_standard_view_looks_its_way_in_perspective_and_orthographic(bool orthographic)
    {
        _session.Orthographic = orthographic;
        (StandardView View, Vector3 Forward)[] views =
        [
            (StandardView.Front, new(0, 1, 0)), (StandardView.Back, new(0, -1, 0)), (StandardView.Left, new(1, 0, 0)), (StandardView.Right, new(-1, 0, 0)),
            (StandardView.Top, new(0, 0, -1)), (StandardView.Bottom, new(0, 0, 1)), (StandardView.Isometric, new Vector3(-1, 1, -1) / MathF.Sqrt(3)),
        ];
        Assert.Equal(Enum.GetValues<StandardView>(), views.Select(v => v.View));
        foreach (var (view, forward) in views)
        {
            _session.Look(view);
            Near(forward, Forward);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_quarter_turn_from_the_front_is_the_left_view_and_presses_in_a_run_add_up(bool orthographic)
    {
        _session.Orthographic = orthographic;
        _session.Look(StandardView.Left, animate: false);
        var left = _session.Destination;
        _session.Look(StandardView.Front); // still on its way: each press is from where it's going
        _session.Turn(90, 0);
        Near(Vector3.UnitX, Forward);
        Near(left.Eye, _session.Destination.Eye, 1e-3f);
        Assert.Equal(left.Half, _session.Destination.Half, 1e-4f);

        _session.Look(StandardView.Front, animate: false);
        for (var i = 0; i < 6; i++)
        {
            _session.Turn(15, 0); // six 15° steps, at once, are a quarter turn
        }

        Near(Vector3.UnitX, Forward, 1e-4f);
    }

    [Fact]
    public void Turning_up_or_down_stops_at_straight_up_and_straight_down()
    {
        _session.Look(StandardView.Isometric, animate: false);
        _session.Turn(0, -90);
        _session.Turn(0, -90);
        Near(-Vector3.UnitZ, Forward);
        _session.Turn(0, 90);
        _session.Turn(0, 90);
        _session.Turn(0, 90);
        Near(Vector3.UnitZ, Forward);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Zoom_steps_in_and_out_come_back_and_a_run_is_one_step_back(bool orthographic)
    {
        _session.Orthographic = orthographic;
        _session.Look(StandardView.Front, animate: false);
        var start = _session.Destination;
        _session.ZoomStep(1);
        Assert.True(orthographic ? _session.Destination.Half < start.Half : Vector3.Distance(_session.Destination.Eye, _session.Scene.Bounds.Centre) <
                                                                             Vector3.Distance(start.Eye, _session.Scene.Bounds.Centre));
        _session.ZoomStep(1);
        _session.ZoomStep(-1);
        _session.ZoomStep(-1);
        Near(start.Eye, _session.Destination.Eye, 1e-3f);
        Assert.Equal(start.Half, _session.Destination.Half, 1e-3f);
        _session.ZoomStep(1);
        _session.Back(); // the whole run, one step
        Near(start.Eye, _session.Destination.Eye, 1e-3f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_pan_step_moves_the_middle_of_the_model_by_that_many_pixels(bool orthographic)
    {
        _session.Orthographic = orthographic;
        _session.Look(StandardView.Top, animate: false);
        var centre = _session.Scene.Bounds.Centre;
        var before = _session.Camera.Project(centre, W, H)!.Value;
        _session.PanStep(50, -50);
        var after = _session.Camera.Project(centre, W, H)!.Value;
        Assert.Equal(before.X + 50, after.X, 1e-2f);
        Assert.Equal(before.Y - 50, after.Y, 1e-2f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Looking_square_at_a_face_upright_then_a_quarter_at_a_time_then_from_the_other_side(bool orthographic)
    {
        _session.Orthographic = orthographic;
        _session.Look(StandardView.Isometric, animate: false);
        var front = FaceWhere("box", b => b.Max.Y - b.Min.Y < 1e-4f && b.Min.Y < _session.Scene.Bounds.Centre.Y); // the −Y side
        Assert.True(_session.FaceOn(front));
        Near(Vector3.UnitY, Forward);
        Assert.Equal(0, _session.RollDegrees);
        foreach (var quarter in new[] { 90, 180, -90 })
        {
            Assert.True(_session.FaceOn(front)); // again: the same way, turned a quarter (the roll ruling)
            Near(Vector3.UnitY, Forward);
            Assert.Equal(quarter, _session.RollDegrees);
        }

        Assert.True(_session.FaceOn(front)); // after three quarters: from the other side, upright
        Near(-Vector3.UnitY, Forward);
        Assert.Equal(0, _session.RollDegrees);
        Assert.False(_session.FaceOn(new ElementRef("box", ElementKind.Edge, 0)));
        Assert.False(_session.FaceOn(new ElementRef("nothing", ElementKind.Face, 0)));
    }

    [Fact]
    public void Looking_square_at_a_face_seen_from_behind_looks_from_the_side_the_view_sees()
    {
        // The top face picked while looking up at the box from below and a little to one side: looked at from below, the
        // side the view sees, never turned over to its outside.
        _session.Look(StandardView.Bottom, animate: false);
        _session.Turn(0, -20);
        Assert.True(Forward.Z > 0.9f);
        var top = FaceWhere("box", b => b.Max.Z - b.Min.Z < 1e-4f && b.Min.Z > _session.Scene.Bounds.Centre.Z);
        Assert.True(_session.FaceOn(top));
        Near(Vector3.UnitZ, Forward, 1e-4f);
        Assert.True(_session.Destination.Eye.Z < _session.Scene.Bounds.Max.Z); // below it
        foreach (var quarter in new[] { 90, 180, -90 })
        {
            Assert.True(_session.FaceOn(top)); // square to it now: a quarter turn, from below still
            Near(Vector3.UnitZ, Forward, 1e-4f);
            Assert.Equal(quarter, _session.RollDegrees);
        }

        Assert.True(_session.FaceOn(top)); // then from the other side, its outside, upright
        Near(-Vector3.UnitZ, Forward, 1e-4f);
        Assert.Equal(0, _session.RollDegrees);
        Assert.True(_session.Destination.Eye.Z > _session.Scene.Bounds.Max.Z);
    }

    [Fact]
    public void Looking_square_at_a_curved_face_looks_along_its_normal_where_clicked()
    {
        _session.Scene = new SceneModel([SceneItem.FromShape("rod", new Cylinder(10, 40))]);
        _session.Look(StandardView.Isometric, animate: false); // not square to it already, which would look from the other side
        var side = FaceWhere("rod", b => b.Max.Z - b.Min.Z > 1);
        var b = _session.Scene.BoundsOf([side]);
        // Clicked on the side nearest the eye, at mid height: the normal there points back along −Y.
        var at = new Vector3((b.Min.X + b.Max.X) / 2, b.Min.Y, (b.Min.Z + b.Max.Z) / 2);
        Assert.True(_session.FaceOn(side, at));
        Assert.Equal(0, Forward.Z, 1e-3f);
        Near(Vector3.UnitY, Forward, 2e-2f); // a mesh's normal, to within its facets
    }

    [Fact]
    public void An_item_drawn_moved_is_looked_at_where_it_is_drawn()
    {
        _session.Scene = _session.Scene.WithOffsets(new Dictionary<string, Vector3> { ["box"] = new(0, 0, 40) });
        _session.FitAll(animate: false);
        var top = FaceWhere("box", b => b.Max.Z - b.Min.Z < 1e-4f && b.Min.Z > 0);
        Assert.True(_session.FaceOn(top));
        Near(-Vector3.UnitZ, Forward);
        Assert.True(_session.Destination.Eye.Z > 45); // above the top as it's drawn, 40 higher
        var middle = _session.Scene.BoundsOf([top]).Centre;
        _time.Advance(ViewerSession.MoveTime);
        _session.Render();
        var seen = _session.Camera.Project(middle, W, H)!.Value;
        Assert.InRange(seen.X, 0, W);
        Assert.InRange(seen.Y, 0, H);
    }
}
