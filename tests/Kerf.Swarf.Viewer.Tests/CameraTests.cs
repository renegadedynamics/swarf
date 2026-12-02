using System.Numerics;
using Kerf.Swarf.Scene;
using Xunit;

namespace Kerf.Swarf.Viewer.Tests;

/// <summary>The turntable camera (vision.md): what stays put on screen while it moves, and that orbiting never rolls it (the
/// roll is its own: RollTests).</summary>
public sealed class CameraTests
{
    private const int W = 800, H = 600;
    private static readonly Bounds Box = new(new Vector3(-15, -10, -5), new Vector3(15, 10, 5));

    private static Camera Iso()
    {
        var (yaw, pitch) = Camera.Looking(Camera.Isometric);
        return new Camera { Pose = Camera.Fitting(Box, yaw, pitch, (float)W / H) };
    }

    private static void Same(Vector2? expected, Vector2? actual, float pixels = 0.05f)
    {
        Assert.NotNull(expected);
        Assert.NotNull(actual);
        Assert.True(Vector2.Distance(expected.Value, actual.Value) < pixels, $"expected {expected}, got {actual}");
    }

    [Fact]
    public void Fitting_shows_the_whole_box()
    {
        var camera = Iso();
        foreach (var corner in Box.Corners())
        {
            var p = Assert.NotNull(camera.Project(corner, W, H));
            Assert.InRange(p.X, 0, W);
            Assert.InRange(p.Y, 0, H);
        }

        Same(new Vector2(W / 2f, H / 2f), camera.Project(Box.Centre, W, H));
    }

    [Fact]
    public void Looking_down_puts_Y_up_the_screen_and_X_to_the_right()
    {
        var (yaw, pitch) = Camera.Looking(-Vector3.UnitZ);
        var camera = new Camera { Pose = Camera.Fitting(Box, yaw, pitch, 1) };
        var o = camera.Project(Vector3.Zero, W, H)!.Value;
        var y = camera.Project(Vector3.UnitY, W, H)!.Value;
        var x = camera.Project(Vector3.UnitX, W, H)!.Value;
        Assert.True(y.Y < o.Y && MathF.Abs(y.X - o.X) < 1e-3f);
        Assert.True(x.X > o.X && MathF.Abs(x.Y - o.Y) < 1e-3f);
    }

    [Fact]
    public void The_front_view_looks_along_Y_with_Z_up()
    {
        var (yaw, pitch) = Camera.Looking(Vector3.UnitY);
        var camera = new Camera { Pose = Camera.Fitting(Box, yaw, pitch, 1) };
        var o = camera.Project(Vector3.Zero, W, H)!.Value;
        Assert.True(camera.Project(Vector3.UnitZ, W, H)!.Value.Y < o.Y);
        Assert.True(camera.Project(Vector3.UnitX, W, H)!.Value.X > o.X);
    }

    [Fact]
    public void A_pixels_line_of_sight_projects_back_to_the_pixel()
    {
        var camera = Iso();
        var ray = camera.RayThrough(123, 456, W, H);
        Assert.Equal(1f, ray.Direction.Length(), 1e-5f);
        Same(new Vector2(123, 456), camera.Project(ray.At(37), W, H));
    }

    [Fact]
    public void Orbiting_keeps_the_pivot_still_and_never_rolls()
    {
        var camera = Iso();
        var pivot = new Vector3(15, -10, 5); // a corner, off centre
        var before = camera.Project(pivot, W, H);
        for (var i = 0; i < 20; i++)
        {
            camera.Orbit(pivot, 0.3f, i % 2 == 0 ? 0.25f : -0.4f);
            Same(before, camera.Project(pivot, W, H), 0.1f);
            Assert.Equal(0f, camera.Right.Z, 1e-6f);   // the horizon stays level
            Assert.True(camera.Up.Z >= -1e-6f);         // and never upside down
        }
    }

    [Fact]
    public void Orbiting_stops_at_straight_down()
    {
        var camera = Iso();
        camera.Orbit(Box.Centre, 0, -10);
        Assert.Equal(-MathF.PI / 2, camera.Pose.Pitch, 1e-5f);
        Assert.Equal(-1f, camera.Forward.Z, 1e-5f);
        Assert.Equal(0f, camera.Right.Z, 1e-6f);
    }

    [Fact]
    public void Zooming_keeps_the_point_under_the_cursor_still_and_out_undoes_in()
    {
        var camera = Iso();
        var start = camera.Pose;
        var target = camera.RayThrough(600, 200, W, H).At(40);
        camera.Zoom(target, 0.15f);
        Same(new Vector2(600, 200), camera.Project(target, W, H));
        camera.Zoom(target, 1 - 1 / 0.85f);
        Assert.True(Vector3.Distance(start.Eye, camera.Eye) < 1e-3f);
    }

    [Fact]
    public void Zooming_in_never_reaches_the_point()
    {
        var camera = Iso();
        var target = Box.Centre;
        for (var i = 0; i < 50; i++)
        {
            camera.Zoom(target, 5);
        }

        Assert.True(Vector3.Distance(camera.Eye, target) > 0);
        Assert.True(Vector3.Dot(target - camera.Eye, camera.Forward) > 0); // still in front
    }

    [Fact]
    public void Panning_moves_a_point_at_the_pan_depth_with_the_cursor()
    {
        var camera = Iso();
        var point = Box.Centre;
        var before = camera.Project(point, W, H)!.Value;
        camera.Pan(30, -12, Vector3.Dot(point - camera.Eye, camera.Forward), H);
        Same(before + new Vector2(30, -12), camera.Project(point, W, H));
    }

    [Fact]
    public void A_move_between_poses_turns_the_shorter_way()
    {
        var a = new CameraPose(Vector3.Zero, 3.0f, 0);
        var b = new CameraPose(Vector3.One, -3.0f, 0.5f);
        var middle = CameraPose.Lerp(a, b, 0.5f);
        Assert.Equal(MathF.PI, MathF.Abs(middle.Yaw), 0.01f); // through ±π, not through 0
        Assert.Equal(0.25f, middle.Pitch, 1e-6f);
        Assert.Equal(new Vector3(0.5f), middle.Eye);
    }

    [Fact]
    public void The_projection_keeps_the_scene_between_the_near_and_far_planes()
    {
        var camera = Iso();
        var m = camera.View() * camera.Projection((float)W / H, Box);
        foreach (var corner in Box.Corners())
        {
            var clip = Vector4.Transform(new Vector4(corner, 1), m);
            Assert.InRange(clip.Z / clip.W, -1, 1);
        }
    }

    // ----- Orthographic

    [Fact]
    public void Orbiting_an_orthographic_view_keeps_its_scale()
    {
        // An orbit turns the view and never zooms it: the scale stays, by the mouse or by the keys (it once fell back to
        // the pose's default half-height, 50, at the first orbit, found by the keys step 2's variant sweep).
        var camera = Iso();
        camera.SetOrthographic(true, Box.Centre);
        camera.Pose = camera.Pose with { Half = 7.5f };
        camera.Orbit(Box.Centre, 0.4f, -0.2f);
        Assert.Equal(7.5f, camera.Pose.Half);
    }

    private static Camera Ortho()
    {
        var camera = Iso();
        camera.SetOrthographic(true, Box.Centre);
        return camera;
    }

    [Fact]
    public void Turning_orthographic_keeps_the_point_looked_at_the_same_size_and_back_again()
    {
        var camera = Iso();
        var start = camera.Pose;
        var corner = camera.Project(Box.Max, W, H)!.Value;
        var size = camera.PerPixel(Box.Centre, H);
        camera.SetOrthographic(true, Box.Centre);
        Assert.Equal(size, camera.PerPixel(Box.Centre, H), 1e-4f);
        Same(new Vector2(W / 2f, H / 2f), camera.Project(Box.Centre, W, H));
        Assert.Equal(size, camera.PerPixel(Box.Centre + camera.Forward * 1000, H), 1e-4f); // the same at any depth
        Assert.True(Vector2.Distance(corner, camera.Project(Box.Max, W, H)!.Value) < 40); // near where it was

        camera.SetOrthographic(false, Box.Centre);
        Assert.True(Vector3.Distance(start.Eye, camera.Eye) < 1e-3f);
    }

    [Fact]
    public void Orthographic_lines_of_sight_are_parallel_start_before_the_scene_and_project_back()
    {
        var camera = Ortho();
        var a = camera.RayThrough(100, 80, W, H, Box);
        var b = camera.RayThrough(700, 500, W, H, Box);
        Assert.Equal(camera.Forward, a.Direction);
        Assert.Equal(camera.Forward, b.Direction);
        Assert.All(Box.Corners(), c => Assert.True(Vector3.Dot(c - a.Origin, camera.Forward) > 0));
        Same(new Vector2(100, 80), camera.Project(a.At(37), W, H));
    }

    [Fact]
    public void Orthographic_zoom_scales_about_the_cursor_and_out_undoes_in_without_moving_the_eye_nearer()
    {
        var camera = Ortho();
        var start = camera.Pose;
        var target = camera.RayThrough(600, 200, W, H, Box).At(40);
        camera.Zoom(target, 0.15f);
        Assert.True(camera.Pose.Half < start.Half);
        Same(new Vector2(600, 200), camera.Project(target, W, H));
        Assert.Equal(Vector3.Dot(start.Eye, camera.Forward), Vector3.Dot(camera.Eye, camera.Forward), 1e-3f);
        camera.Zoom(target, 1 - 1 / 0.85f);
        Assert.Equal(start.Half, camera.Pose.Half, 1e-3f);
    }

    [Fact]
    public void Orthographic_pan_fit_and_projection_hold_the_scene()
    {
        var camera = Ortho();
        var before = camera.Project(Box.Centre, W, H)!.Value;
        camera.Pan(30, -12, 0, H);
        Same(before + new Vector2(30, -12), camera.Project(Box.Centre, W, H));

        var (yaw, pitch) = Camera.Looking(Camera.Isometric);
        camera.Pose = Camera.Fitting(Box, yaw, pitch, (float)W / H);
        var m = camera.View() * camera.Projection((float)W / H, Box);
        foreach (var corner in Box.Corners())
        {
            var p = camera.Project(corner, W, H)!.Value;
            Assert.InRange(p.X, 0, W);
            Assert.InRange(p.Y, 0, H);
            var clip = Vector4.Transform(new Vector4(corner, 1), m);
            Assert.InRange(clip.Z / clip.W, -1, 1);
            Assert.Equal((p.X / W) * 2 - 1, clip.X / clip.W, 1e-3f); // the drawing and the picking agree
        }
    }
}
