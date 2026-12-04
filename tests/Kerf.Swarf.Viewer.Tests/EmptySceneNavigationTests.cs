using System.Numerics;
using Kerf.Swarf.Scene;
using Xunit;

namespace Kerf.Swarf.Viewer.Tests;

/// <summary>
/// A new document has nothing drawn but the grid and the origin, and they are the only way to tell which way the view
/// faces. Every way of moving the view must leave them drawn: an empty scene's bounds run from +infinity to −infinity,
/// so their centre is NaN, and a camera turned, panned or zoomed about it drew nothing at all until geometry was added.
/// </summary>
public sealed class EmptySceneNavigationTests
{
    private const int W = 800, H = 600;

    private readonly ManualTime _time = new();
    private readonly ViewerSession _session;

    public EmptySceneNavigationTests()
    {
        _session = new ViewerSession(labels: null, time: _time);
        _session.Resize(W, H, 1);
        _session.GlReady(new RecordingGl());
        _session.Scene = SceneModel.Empty;
    }

    // The view is still there: a finite pose, and the ground's extent, which places the grid and the origin, finite too.
    private void AssertSound(string what)
    {
        var pose = _session.Camera.Pose;
        Assert.True(Finite(pose.Eye) && float.IsFinite(pose.Yaw) && float.IsFinite(pose.Pitch) && float.IsFinite(pose.Half), $"{what}: the camera is {pose}");
        Assert.True(Finite(_session.Camera.Forward) && Finite(_session.Camera.Up), $"{what}: the camera faces nowhere");
        var (centre, reach) = GroundGrid.Extent(_session.Camera, Bounds.Empty, (float)W / H);
        Assert.True(Finite(centre) && float.IsFinite(reach) && reach > 0, $"{what}: the ground is at {centre}, {reach} across");
    }

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    [Fact]
    public void A_trackpads_two_fingers_turn_pan_and_zoom_an_empty_view_and_keep_the_grid()
    {
        foreach (var preset in Navigation.All)
        {
            _session.Navigation = new NavigationSettings(preset, Trackpad: true);
            _session.Wheel(400, 300, 2, Modifiers.None, deltaX: 1.5);
            AssertSound($"{preset.Key}: two fingers");
            _session.Wheel(400, 300, 1, Modifiers.Shift, deltaX: -1);
            AssertSound($"{preset.Key}: two fingers with Shift");
            _session.Wheel(400, 300, 1, Modifiers.Control);
            AssertSound($"{preset.Key}: a pinch sent as Ctrl and a scroll");
            _session.Magnify(400, 300, 0.2);
            AssertSound($"{preset.Key}: a pinch");
        }
    }

    [Fact]
    public void A_wheel_zooms_an_empty_view_in_and_out_and_keeps_the_grid()
    {
        foreach (var preset in Navigation.All)
        {
            _session.Navigation = new NavigationSettings(preset);
            var before = _session.Camera.Eye.Length();
            _session.Wheel(400, 300, 3);
            _session.Wheel(400, 300, -1);
            _session.Wheel(400, 300, 1, Modifiers.Alt);
            AssertSound($"{preset.Key}: the wheel");
            Assert.NotEqual(before, _session.Camera.Eye.Length());
        }
    }

    [Fact]
    public void Every_drag_of_every_preset_moves_an_empty_view_and_keeps_the_grid()
    {
        Modifiers[] keys = [Modifiers.None, Modifiers.Shift, Modifiers.Control, Modifiers.Alt];
        foreach (var preset in Navigation.All)
        {
            foreach (var left in new[] { false, true })
            {
                _session.Navigation = new NavigationSettings(preset, LeftOrbits: left);
                foreach (var button in new[] { PointerButton.Left, PointerButton.Middle, PointerButton.Right })
                {
                    foreach (var held in keys)
                    {
                        _session.PointerMove(300, 300, held);
                        _session.PointerDown(300, 300, button, held);
                        _session.PointerMove(340, 320, held);
                        _session.PointerMove(420, 260, held);
                        _session.PointerUp(420, 260, button, held);
                        _time.Advance(TimeSpan.FromSeconds(1));
                        AssertSound($"{preset.Key}, left orbits {left}: a {button} drag with {held}");
                    }
                }
            }
        }
    }

    [Fact]
    public void The_keys_turn_and_pan_an_empty_view_and_keep_the_grid()
    {
        _session.Turn(15, 0);
        _session.Turn(0, -15);
        AssertSound("a turn by keys");
        _session.Orthographic = true;
        _session.Wheel(400, 300, 2);
        _session.Turn(15, 15);
        AssertSound("orthographic, a zoom and a turn");
    }
}
