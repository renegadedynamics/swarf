using System.Numerics;
using Kerf.Modeling;
using Kerf.Swarf.Scene;
using Xunit;

namespace Kerf.Swarf.Viewer.Tests;

/// <summary>
/// The roll (the roll ruling in C15, settled by the owner, 1 December 2026): the camera's third angle, about the line of
/// sight; drags read in the rolled screen's directions; Level the view taking it away and nothing else; the standard
/// views and the cube's faces upright; N's steps; the level button; SOLIDWORKS's Alt+middle drag.
/// </summary>
public sealed class RollTests
{
    private const int W = 800, H = 600;

    private readonly ManualTime _time = new();
    private readonly ViewerSession _session;

    public RollTests()
    {
        _session = new ViewerSession(labels: null, time: _time);
        _session.Resize(W, H, 1);
        _session.GlReady(new RecordingGl());
        _session.Scene = new SceneModel([SceneItem.FromShape("box", new Box(30, 20, 10))]);
    }

    private Vector2 At(Vector3 point) => _session.Camera.Project(point, W, H)!.Value;

    // Lets any camera move finish, as frames would.
    private void Settle()
    {
        _time.Advance(ViewerSession.MoveTime);
        _session.Render();
    }

    private static float Degrees(float radians) => radians * 180 / MathF.PI;

    [Fact]
    public void A_positive_roll_turns_what_is_seen_clockwise_about_the_middle_of_the_view()
    {
        var right = _session.Camera.Eye + _session.Camera.Forward * 60 + _session.Camera.Right * 10; // right of the middle
        var before = At(right);
        Assert.True(before.X > W / 2f);
        _session.Roll(90);
        Settle();
        var after = At(right);
        Assert.Equal(W / 2f, after.X, 0.5f); // right of the middle has turned to below it: clockwise, as seen
        Assert.True(after.Y > H / 2f);
        Assert.Equal(H / 2f + (before.X - W / 2f), after.Y, 0.5f); // about the middle, the distance kept
    }

    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(-45)]
    [InlineData(-135)]
    public void A_drag_turns_the_model_the_way_it_is_seen_to_go_however_the_view_is_rolled(float roll)
    {
        // The variant sweep: rolled and not, each way of dragging. A point in front of the pivot moves on screen the way the
        // pointer went, as with no roll; the pivot stays where it is.
        _session.Roll(roll);
        Settle();
        var start = _session.Camera.Pose;
        var pivot = new Vector3(2, 3, 5);
        foreach (var way in new[] { new Vector2(30, 0), new Vector2(-30, 0), new Vector2(0, 30), new Vector2(0, -30), new Vector2(20, 20) })
        {
            _session.Camera.Pose = start;
            var p = At(pivot);
            var front = pivot - _session.Camera.Forward * 15;
            var seen = At(front);
            _session.PointerDown(p.X, p.Y, PointerButton.Right);
            for (var i = 1; i <= 5; i++)
            {
                _session.PointerMove(p.X + way.X * i / 5, p.Y + way.Y * i / 5);
            }

            _session.PointerUp(p.X + way.X, p.Y + way.Y, PointerButton.Right, Modifiers.None);
            Assert.Equal(start.Roll, _session.Camera.Pose.Roll); // an orbit keeps the roll
            Assert.True(Vector2.Distance(p, At(pivot)) < 0.5f);
            var moved = At(front) - seen;
            var along = Vector2.Dot(moved, Vector2.Normalize(way));
            var across = MathF.Abs(moved.X * way.Y - moved.Y * way.X) / way.Length();
            Assert.True(along > 1 && across < along * 0.35f, $"rolled {roll}°, dragged {way}: the point in front moved {moved}");
        }
    }

    [Fact]
    public void The_arrow_keys_turn_as_a_drag_that_way_on_the_rolled_screen_does()
    {
        _session.Roll(90);
        Settle();
        var rolled = _session.Camera.Pose;
        _session.Turn(15, 0); // as a drag to the right
        var byKey = _session.Destination;

        _session.Camera.Pose = rolled;
        var (lx, ly) = _session.Camera.Level(1, 0);
        Assert.Equal(0, lx, 1e-6); // with 90° clockwise, the screen's right is the level screen's up
        Assert.Equal(-1, ly, 1e-6);
        Assert.Equal(rolled.Yaw, byKey.Yaw, 1e-5f); // so no turn about Z: a tilt
        Assert.NotEqual(rolled.Pitch, byKey.Pitch);
        Assert.Equal(rolled.Roll, byKey.Roll);
    }

    [Fact]
    public void Steps_of_15_degrees_add_up_and_come_round_to_level_exactly()
    {
        for (var i = 0; i < 24; i++)
        {
            _session.Roll(15);
            var expected = (i + 1) * 15 % 360;
            Assert.Equal(expected > 180 ? expected - 360 : expected, _session.RollDegrees);
        }

        Assert.False(_session.Rolled);
        Assert.Equal(0f, _session.Camera.Pose.Roll);
    }

    [Fact]
    public void Level_takes_the_roll_away_and_nothing_else_and_is_one_step_back()
    {
        Assert.False(_session.Level()); // nothing to level
        _session.Roll(30);
        _session.Wheel(400, 300, 2);
        Settle();
        var rolled = _session.Camera.Pose;
        Assert.True(_session.Rolled);
        Assert.Equal(30, _session.RollDegrees);
        Assert.True(_session.Level());
        Settle();
        var level = _session.Camera.Pose;
        Assert.Equal((rolled.Eye, rolled.Yaw, rolled.Pitch, rolled.Half), (level.Eye, level.Yaw, level.Pitch, level.Half));
        Assert.Equal(0f, level.Roll);
        Assert.False(_session.Rolled);
        _session.Back();
        Settle();
        Assert.Equal(rolled, _session.Camera.Pose);
    }

    [Fact]
    public void Fit_zoom_orbit_and_pan_keep_the_roll_and_the_standard_views_and_the_cube_set_it_to_nought()
    {
        _session.Roll(-45);
        Settle();
        var roll = _session.Camera.Pose.Roll;
        _session.FitAll(animate: false);
        _session.Wheel(400, 300, 1);
        _session.ZoomStep(1);
        _session.PanStep(10, 0);
        _session.Turn(15, 0);
        _session.Fit(new Bounds(new Vector3(-1), new Vector3(1)), animate: false);
        Settle();
        Assert.Equal(roll, _session.Camera.Pose.Roll);

        foreach (var view in Enum.GetValues<StandardView>())
        {
            _session.Roll(30);
            Settle();
            _session.Look(view);
            Settle();
            Assert.Equal(0f, _session.Camera.Pose.Roll);
        }

        // Looking square at a plane (sketch mode entering one does) is upright too.
        _session.Roll(45);
        Settle();
        _session.LookAlong(-Vector3.UnitZ);
        Settle();
        Assert.Equal(0f, _session.Camera.Pose.Roll);

        // A face of the cube, clicked.
        _session.Roll(60);
        Settle();
        var (left, top, side) = ViewCube.Rect(W, 1);
        var (x, y) = (left + side / 2.0, top + side / 2.0);
        Assert.NotNull(ViewCube.Pick(_session.Camera, x, y, W, 1));
        _session.PointerDown(x, y, PointerButton.Left);
        _session.PointerUp(x, y, PointerButton.Left, Modifiers.None);
        Settle();
        Assert.Equal(0f, _session.Camera.Pose.Roll);
    }

    [Fact]
    public void N_looks_square_upright_then_turns_a_quarter_at_a_time_then_from_the_other_side()
    {
        var top = _session.PickAt(At(new Vector3(2, 3, 5)).X, At(new Vector3(2, 3, 5)).Y, ElementKinds.Faces).Top!.Value.Element;
        _session.Roll(30); // rolled first: N still starts upright
        Settle();
        var rolls = new List<int>();
        var looks = new List<Vector3>();
        for (var i = 0; i < 6; i++)
        {
            Assert.True(_session.FaceOn(top));
            Settle();
            rolls.Add(_session.RollDegrees);
            looks.Add(_session.Camera.Forward);
        }

        Assert.Equal([0, 90, 180, -90, 0, 90], rolls);
        for (var i = 0; i < 4; i++)
        {
            Assert.True(Vector3.Distance(-Vector3.UnitZ, looks[i]) < 1e-4f, $"{i}: {looks[i]}"); // down at the top face
        }

        Assert.True(Vector3.Distance(Vector3.UnitZ, looks[4]) < 1e-4f); // then from the other side, upright
        Assert.True(Vector3.Distance(Vector3.UnitZ, looks[5]) < 1e-4f); // where N's steps go on, from that side
    }

    [Theory]
    [InlineData(0f, false, 90f)]
    [InlineData(90f, false, 180f)]
    [InlineData(180f, false, -90f)]
    [InlineData(-180f, false, -90f)]
    [InlineData(-90f, true, 0f)]
    [InlineData(270f, true, 0f)]
    [InlineData(30f, false, 0f)]
    [InlineData(89f, false, 0f)]
    public void Ns_steps_are_in_one_place(float roll, bool otherSide, float next)
    {
        var (flip, after) = ViewerSession.SquareAgain(roll * MathF.PI / 180);
        Assert.Equal(otherSide, flip);
        Assert.Equal(next, Degrees(after), 1e-3f);
    }

    [Fact]
    public void The_level_button_is_there_only_while_rolled_and_a_click_on_it_levels()
    {
        var rect = ViewCube.LevelRect(W, 1);
        var (x, y) = (rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
        Assert.False(_session.LevelButtonAt(x, y));
        var picks = 0;
        _session.Picked += (_, _) => picks++;
        _session.Roll(15);
        Assert.True(_session.LevelButtonAt(x, y));
        _session.PointerDown(x, y, PointerButton.Left);
        _session.PointerUp(x + 40, y + 40, PointerButton.Left, Modifiers.None); // let go off it: nothing
        Assert.True(_session.Rolled);
        _session.PointerDown(x, y, PointerButton.Left);
        _session.PointerUp(x, y, PointerButton.Left, Modifiers.None);
        Settle();
        Assert.False(_session.Rolled);
        Assert.False(_session.LevelButtonAt(x, y));
        Assert.Equal(0, picks); // never a pick through it
        _session.Render(); // drawn, rolled or not, without failing
        Assert.Null(_session.Failure);
    }

    [Fact]
    public void The_level_button_is_on_top_of_a_grab_under_it_and_a_right_click_on_it_opens_no_menu()
    {
        _session.Roll(15);
        var rect = ViewCube.LevelRect(W, 1);
        var (x, y) = (rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
        _session.DrawingPlane = new System.Numerics.Plane(Vector3.UnitZ, 0);
        var grabbed = 0;
        _session.CanGrab = _ =>
        {
            grabbed++;
            return true; // a sketch's geometry everywhere
        };
        var menus = 0;
        _session.MenuRequested += (_, _, _) => menus++;
        _session.PointerDown(x, y, PointerButton.Right);
        _session.PointerUp(x, y, PointerButton.Right, Modifiers.None);
        Assert.Equal(0, menus);
        Assert.True(_session.Rolled);
        _session.PointerDown(x, y, PointerButton.Left);
        _session.PointerUp(x, y, PointerButton.Left, Modifiers.None);
        Assert.Equal(0, grabbed); // never asked: the button's
        Assert.False(_session.Rolled);
    }

    [Fact]
    public void Solidworks_alt_middle_drag_rolls_as_a_dial_turned_about_the_middle_of_the_view()
    {
        _session.Navigation = new NavigationSettings(Navigation.Find("solidworks")!);
        var before = _session.Camera.Pose;
        var (cx, cy) = (W / 2.0, H / 2.0);
        _session.PointerDown(cx + 100, cy, PointerButton.Middle, Modifiers.Alt);
        for (var i = 1; i <= 9; i++)
        {
            var a = i * Math.PI / 18; // a quarter turn, clockwise on screen (y down)
            _session.PointerMove(cx + 100 * Math.Cos(a), cy + 100 * Math.Sin(a), Modifiers.None); // Alt let go: still rolling
        }

        _session.PointerUp(cx, cy + 100, PointerButton.Middle, Modifiers.None);
        Assert.Equal(90, _session.RollDegrees);
        var after = _session.Camera.Pose;
        Assert.Equal((before.Eye, before.Yaw, before.Pitch), (after.Eye, after.Yaw, after.Pitch));
        _session.Back();
        Settle();
        Assert.Equal(before, _session.Camera.Pose); // one step back
    }

    [Fact]
    public void Two_finger_orbits_on_a_trackpad_follow_the_rolled_screen_too()
    {
        _session.Navigation = NavigationSettings.Default with { Trackpad = true };
        _session.Roll(180);
        Settle();
        var before = _session.Camera.Pose;
        _session.Wheel(400, 300, 0, Modifiers.None, deltaX: 0.2); // fingers to the right
        var turned = _session.Camera.Pose.Yaw - before.Yaw;
        _session.Camera.Pose = before with { Roll = 0 };
        _session.Wheel(400, 300, 0, Modifiers.None, deltaX: 0.2);
        Assert.Equal(-turned, _session.Camera.Pose.Yaw - before.Yaw, 1e-4f); // upside down, the other way round Z
    }
}
