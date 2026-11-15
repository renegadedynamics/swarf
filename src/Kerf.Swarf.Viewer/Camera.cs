using System.Numerics;
using Kerf.Swarf.Scene;

namespace Kerf.Swarf.Viewer;

/// <summary>Where the camera is and which way it looks: yaw about Z (0 looks along +X) and pitch up from the horizontal.</summary>
public readonly record struct CameraPose(Vector3 Eye, float Yaw, float Pitch)
{
    /// <summary>Between two poses, turning the shorter way round.</summary>
    public static CameraPose Lerp(CameraPose a, CameraPose b, float t)
    {
        var yaw = b.Yaw - a.Yaw;
        yaw -= MathF.Tau * MathF.Round(yaw / MathF.Tau);
        return new CameraPose(Vector3.Lerp(a.Eye, b.Eye, t), a.Yaw + yaw * t, a.Pitch + (b.Pitch - a.Pitch) * t);
    }
}

/// <summary>
/// The turntable camera (vision.md): Z stays up and the view never rolls. It orbits about any point (the point under
/// the cursor), zooms towards a point without passing through it, pans, fits a box, and looks along any direction,
/// straight down included. Perspective; orthographic comes later. Pixels are device pixels, origin top left.
/// </summary>
public sealed class Camera
{
    public const float FieldOfView = 40 * MathF.PI / 180;
    private const float HalfPi = MathF.PI / 2;

    /// <summary>Where the camera is. It starts with the isometric view of the origin (vision.md), framing 100 mm.</summary>
    public CameraPose Pose { get; set; } = Start();

    private static CameraPose Start()
    {
        var (yaw, pitch) = Looking(Isometric);
        return Fitting(new Bounds(new Vector3(-50), new Vector3(50)), yaw, pitch, 1.5f);
    }

    public Vector3 Eye => Pose.Eye;
    public Vector3 Forward => ForwardOf(Pose.Yaw, Pose.Pitch);

    /// <summary>Always horizontal, from the yaw alone, so looking straight down still has a right and an up.</summary>
    public Vector3 Right => new(MathF.Sin(Pose.Yaw), -MathF.Cos(Pose.Yaw), 0);

    public Vector3 Up => Vector3.Cross(Right, Forward);

    public static Vector3 ForwardOf(float yaw, float pitch) =>
        new(MathF.Cos(pitch) * MathF.Cos(yaw), MathF.Cos(pitch) * MathF.Sin(yaw), MathF.Sin(pitch));

    /// <summary>
    /// The yaw and pitch that look along a direction. Looking straight up or down, the yaw keeps +Y up the screen
    /// (looking down) as drawings do.
    /// </summary>
    public static (float Yaw, float Pitch) Looking(Vector3 direction)
    {
        var d = Vector3.Normalize(direction);
        var horizontal = MathF.Sqrt(d.X * d.X + d.Y * d.Y);
        var pitch = MathF.Atan2(d.Z, horizontal);
        var yaw = horizontal < 1e-6f ? HalfPi : MathF.Atan2(d.Y, d.X);
        return (yaw, pitch);
    }

    /// <summary>The pose looking along the given yaw and pitch at a box's centre, from just far enough for the box's
    /// bounding sphere to fit the view.</summary>
    public static CameraPose Fitting(Bounds box, float yaw, float pitch, float aspect)
    {
        var centre = box.IsEmpty ? Vector3.Zero : box.Centre;
        var radius = MathF.Max(box.IsEmpty ? 1 : box.Diagonal / 2, 1e-3f);
        var halfY = FieldOfView / 2;
        var halfX = MathF.Atan(MathF.Tan(halfY) * MathF.Max(aspect, 1e-3f));
        var distance = radius / MathF.Sin(MathF.Min(halfX, halfY));
        return new CameraPose(centre - ForwardOf(yaw, pitch) * distance, yaw, pitch);
    }

    /// <summary>The isometric direction: from (+X, −Y, +Z) towards the model, as CAD programs start.</summary>
    public static Vector3 Isometric => new(-1, 1, -1);

    public Matrix4x4 View() => Matrix4x4.CreateLookAt(Eye, Eye + Forward, Up);

    /// <summary>OpenGL's perspective (depth −1 to 1), with near and far planes hugging the scene so depth is precise.</summary>
    public Matrix4x4 Projection(float aspect, Bounds scene)
    {
        float near, far;
        if (scene.IsEmpty)
        {
            (near, far) = (0.1f, 1000);
        }
        else
        {
            var depths = scene.Corners().Select(c => Vector3.Dot(c - Eye, Forward)).ToArray();
            far = MathF.Max(depths.Max(), 1e-3f) * 1.02f + 1e-3f;
            near = MathF.Max(depths.Min() * 0.98f, far * 1e-5f);
        }

        var f = 1 / MathF.Tan(FieldOfView / 2);
        return new Matrix4x4(
            f / aspect, 0, 0, 0,
            0, f, 0, 0,
            0, 0, (far + near) / (near - far), -1,
            0, 0, 2 * far * near / (near - far), 0);
    }

    /// <summary>The line of sight through a pixel, with a unit direction.</summary>
    public Ray RayThrough(double x, double y, int width, int height)
    {
        var nx = (float)(2 * x / width - 1);
        var ny = (float)(1 - 2 * y / height);
        var t = MathF.Tan(FieldOfView / 2);
        var aspect = (float)width / height;
        return new Ray(Eye, Vector3.Normalize(Forward + Right * (nx * t * aspect) + Up * (ny * t)));
    }

    /// <summary>The pixel a point falls on, or null if it is behind the camera.</summary>
    public Vector2? Project(Vector3 point, int width, int height)
    {
        var v = point - Eye;
        var depth = Vector3.Dot(v, Forward);
        if (depth <= 0)
        {
            return null;
        }

        var t = MathF.Tan(FieldOfView / 2);
        var nx = Vector3.Dot(v, Right) / (depth * t * width / height);
        var ny = Vector3.Dot(v, Up) / (depth * t);
        return new Vector2((nx + 1) / 2 * width, (1 - ny) / 2 * height);
    }

    /// <summary>How near the line of sight something must be, in world units by distance, to be within
    /// <paramref name="pixels"/> of the cursor.</summary>
    public PickTolerance Tolerance(float pixels, int height) => new(0, pixels * 2 * MathF.Tan(FieldOfView / 2) / height);

    /// <summary>Turns the view about <paramref name="pivot"/>: yaw about world Z, pitch about the view's right axis,
    /// stopping at straight up and straight down so the view never turns over.</summary>
    public void Orbit(Vector3 pivot, float yaw, float pitch)
    {
        pitch = Math.Clamp(Pose.Pitch + pitch, -HalfPi, HalfPi) - Pose.Pitch;
        // System.Numerics applies the right-hand factor first: pitch about the current right axis, then yaw about Z.
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, yaw) * Quaternion.CreateFromAxisAngle(Right, pitch);
        Pose = new CameraPose(pivot + Vector3.Transform(Eye - pivot, rotation), Pose.Yaw + yaw, Pose.Pitch + pitch);
    }

    /// <summary>Moves the eye a fraction of the way to <paramref name="towards"/> (negative: away), but no nearer than
    /// <paramref name="nearest"/>, so zooming in never reaches the point, however often it is repeated.</summary>
    public void Zoom(Vector3 towards, float fraction, float nearest = 1e-3f)
    {
        var distance = Vector3.Distance(Eye, towards);
        if (distance <= 0)
        {
            return;
        }

        var wanted = distance * (1 - MathF.Min(fraction, 0.9f));
        var kept = MathF.Max(wanted, MathF.Min(distance, nearest));
        Pose = Pose with { Eye = towards + (Eye - towards) * (kept / distance) };
    }

    /// <summary>Slides the view by a pixel offset, so a point at <paramref name="depth"/> follows the cursor.</summary>
    public void Pan(double dx, double dy, float depth, int height)
    {
        var perPixel = 2 * depth * MathF.Tan(FieldOfView / 2) / height;
        Pose = Pose with { Eye = Eye + (-Right * (float)dx + Up * (float)dy) * perPixel };
    }
}
