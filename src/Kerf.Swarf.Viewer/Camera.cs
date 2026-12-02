using System.Numerics;
using Kerf.Swarf.Scene;

namespace Kerf.Swarf.Viewer;

/// <summary>Where the camera is and which way it looks: yaw about Z (0 looks along +X) and pitch up from the horizontal;
/// for an orthographic view, half the view's height in the scene's units (its zoom); and the roll about the line of
/// sight (the roll ruling in C15), in radians, positive turning what is seen clockwise.</summary>
public readonly record struct CameraPose(Vector3 Eye, float Yaw, float Pitch, float Half = 50, float Roll = 0)
{
    /// <summary>Between two poses, turning (and rolling) the shorter way round.</summary>
    public static CameraPose Lerp(CameraPose a, CameraPose b, float t)
    {
        var yaw = b.Yaw - a.Yaw;
        yaw -= MathF.Tau * MathF.Round(yaw / MathF.Tau);
        var roll = b.Roll - a.Roll;
        roll -= MathF.Tau * MathF.Round(roll / MathF.Tau);
        return new CameraPose(Vector3.Lerp(a.Eye, b.Eye, t), a.Yaw + yaw * t, a.Pitch + (b.Pitch - a.Pitch) * t, a.Half + (b.Half - a.Half) * t,
                              t >= 1 ? b.Roll : a.Roll + roll * t);
    }
}

/// <summary>
/// The turntable camera (vision.md): orbiting keeps Z up, turning about it and tilting about the level horizontal; the
/// view may roll about the line of sight on top of that (the roll ruling in C15, settled by the owner, 1 December 2026),
/// and a drag is then read in the rolled screen's directions (<see cref="Level"/>). It orbits about any point (the point under
/// the cursor), zooms towards a point without passing through it, pans, fits a box, and looks along any direction,
/// straight down included. Perspective, or orthographic (parallel lines stay parallel, as drawings are), where a pixel
/// is the same size at any depth and zooming changes the scale rather than moving the eye. Pixels are device pixels,
/// origin top left.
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

    /// <summary>Whether the view is orthographic rather than perspective. Set it with <see cref="SetOrthographic"/>, so
    /// what's at the point looked at stays the same size.</summary>
    public bool Orthographic { get; private set; }

    public Vector3 Eye => Pose.Eye;
    public Vector3 Forward => ForwardOf(Pose.Yaw, Pose.Pitch);

    /// <summary>The level horizontal, from the yaw alone, so looking straight down still has a right and an up: the
    /// screen's right with no roll, and the axis a tilt turns about.</summary>
    public Vector3 LevelRight => new(MathF.Sin(Pose.Yaw), -MathF.Cos(Pose.Yaw), 0);

    /// <summary>The screen's up with no roll.</summary>
    public Vector3 LevelUp => Vector3.Cross(LevelRight, Forward);

    /// <summary>The screen's right, rolled: what is seen turns clockwise as the roll grows.</summary>
    public Vector3 Right => LevelRight * MathF.Cos(Pose.Roll) + LevelUp * MathF.Sin(Pose.Roll);

    /// <summary>The screen's up, rolled.</summary>
    public Vector3 Up => LevelUp * MathF.Cos(Pose.Roll) - LevelRight * MathF.Sin(Pose.Roll);

    /// <summary>A movement on the rolled screen (pixels right and down) as it would be on the level one: what an orbit,
    /// which turns about Z and tilts about the level horizontal, is given, so a drag turns the model the way the maker sees
    /// it move.</summary>
    public (double Dx, double Dy) Level(double dx, double dy)
    {
        var (c, s) = (Math.Cos(Pose.Roll), Math.Sin(Pose.Roll));
        return (dx * c + dy * s, dy * c - dx * s);
    }

    /// <summary>The roll in whole turns' worth taken away: from −π (exclusive) to π.</summary>
    public static float Normalised(float roll)
    {
        var r = roll - MathF.Tau * MathF.Round(roll / MathF.Tau);
        return r <= -MathF.PI ? r + MathF.Tau : r;
    }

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
    /// bounding sphere to fit the view, with the roll given (none by default: a standard view is upright).</summary>
    public static CameraPose Fitting(Bounds box, float yaw, float pitch, float aspect, float roll = 0)
    {
        var centre = box.IsEmpty ? Vector3.Zero : box.Centre;
        var radius = MathF.Max(box.IsEmpty ? 1 : box.Diagonal / 2, 1e-3f);
        var halfY = FieldOfView / 2;
        var halfX = MathF.Atan(MathF.Tan(halfY) * MathF.Max(aspect, 1e-3f));
        var distance = radius / MathF.Sin(MathF.Min(halfX, halfY));
        // Orthographic: the sphere's diameter across the narrower of the view's width and height.
        var half = radius * MathF.Max(1, 1 / MathF.Max(aspect, 1e-3f));
        return new CameraPose(centre - ForwardOf(yaw, pitch) * distance, yaw, pitch, half, roll);
    }

    /// <summary>
    /// Changes between perspective and orthographic, keeping what's at <paramref name="focus"/> (the point looked at)
    /// the same size on screen: orthographic takes the scale perspective has at its depth; perspective moves the eye
    /// to where that scale is.
    /// </summary>
    public void SetOrthographic(bool on, Vector3 focus)
    {
        if (on == Orthographic)
        {
            return;
        }

        var depth = MathF.Max(Vector3.Dot(focus - Eye, Forward), 1e-3f);
        var tan = MathF.Tan(FieldOfView / 2);
        Pose = on
            ? Pose with { Half = depth * tan }
            : Pose with { Eye = Eye + Forward * (depth - Pose.Half / tan) };
        Orthographic = on;
    }

    /// <summary>How long a pixel is at a point, in the scene's units.</summary>
    public float PerPixel(Vector3 at, int height) => Orthographic
        ? 2 * Pose.Half / height
        : MathF.Max(Vector3.Dot(at - Eye, Forward), 1e-6f) * 2 * MathF.Tan(FieldOfView / 2) / height;

    /// <summary>The isometric direction: from (+X, −Y, +Z) towards the model, as CAD programs start.</summary>
    public static Vector3 Isometric => new(-1, 1, -1);

    public Matrix4x4 View() => Matrix4x4.CreateLookAt(Eye, Eye + Forward, Up);

    /// <summary>OpenGL's projection (depth −1 to 1), with near and far planes hugging the scene so depth is precise.
    /// Orthographic, the near plane may be behind the eye: everything in the scene is drawn, wherever the eye is.</summary>
    public Matrix4x4 Projection(float aspect, Bounds scene)
    {
        if (Orthographic)
        {
            var (low, high) = scene.IsEmpty ? (-1000f, 1000f) : Depths(scene);
            var margin = (high - low) * 0.02f + 1e-3f;
            var (n, fa) = (low - margin, high + margin);
            return new Matrix4x4(
                1 / (Pose.Half * aspect), 0, 0, 0,
                0, 1 / Pose.Half, 0, 0,
                0, 0, -2 / (fa - n), 0,
                0, 0, -(fa + n) / (fa - n), 1);
        }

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

    /// <summary>The line of sight through a pixel, with a unit direction. Orthographic, every line is parallel, starting
    /// before the nearest of <paramref name="scene"/>, as the view draws everything in it.</summary>
    public Ray RayThrough(double x, double y, int width, int height, Bounds? scene = null)
    {
        var nx = (float)(2 * x / width - 1);
        var ny = (float)(1 - 2 * y / height);
        var aspect = (float)width / height;
        if (Orthographic)
        {
            var back = scene is { IsEmpty: false } b ? MathF.Max(0, -Depths(b).Low) + 1 : 0;
            return new Ray(Eye + Right * (nx * Pose.Half * aspect) + Up * (ny * Pose.Half) - Forward * back, Forward);
        }

        var t = MathF.Tan(FieldOfView / 2);
        return new Ray(Eye, Vector3.Normalize(Forward + Right * (nx * t * aspect) + Up * (ny * t)));
    }

    // How far in front of the eye a box's nearest and farthest corners are.
    private (float Low, float High) Depths(Bounds box)
    {
        var depths = box.Corners().Select(c => Vector3.Dot(c - Eye, Forward)).ToArray();
        return (depths.Min(), depths.Max());
    }

    /// <summary>The pixel a point falls on, or null if it is behind the camera.</summary>
    public Vector2? Project(Vector3 point, int width, int height)
    {
        var v = point - Eye;
        if (Orthographic)
        {
            var ox = Vector3.Dot(v, Right) / (Pose.Half * width / height);
            var oy = Vector3.Dot(v, Up) / Pose.Half;
            return new Vector2((ox + 1) / 2 * width, (1 - oy) / 2 * height);
        }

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
    public PickTolerance Tolerance(float pixels, int height) => Orthographic
        ? new(pixels * 2 * Pose.Half / height, 0)
        : new(0, pixels * 2 * MathF.Tan(FieldOfView / 2) / height);

    /// <summary>Turns the view about <paramref name="pivot"/>: yaw about world Z, pitch about the level horizontal,
    /// stopping at straight up and straight down so the view never turns over. The roll is kept.</summary>
    public void Orbit(Vector3 pivot, float yaw, float pitch)
    {
        pitch = Math.Clamp(Pose.Pitch + pitch, -HalfPi, HalfPi) - Pose.Pitch;
        // System.Numerics applies the right-hand factor first: pitch about the level right axis, then yaw about Z.
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, yaw) * Quaternion.CreateFromAxisAngle(LevelRight, pitch);
        // The orthographic scale kept: an orbit turns the view, it never zooms it.
        Pose = Pose with { Eye = pivot + Vector3.Transform(Eye - pivot, rotation), Yaw = Pose.Yaw + yaw, Pitch = Pose.Pitch + pitch };
    }

    /// <summary>Moves the eye a fraction of the way to <paramref name="towards"/> (negative: away), but no nearer than
    /// <paramref name="nearest"/>, so zooming in never reaches the point, however often it is repeated.</summary>
    public void Zoom(Vector3 towards, float fraction, float nearest = 1e-3f)
    {
        if (Orthographic)
        {
            // The scale changes and the eye slides sideways, so the point stays under the cursor.
            var half = MathF.Max(Pose.Half * (1 - MathF.Min(fraction, 0.9f)), MathF.Min(Pose.Half, nearest));
            var k = 1 - half / Pose.Half;
            var offset = towards - Eye;
            var sideways = offset - Forward * Vector3.Dot(offset, Forward);
            Pose = Pose with { Eye = Eye + sideways * k, Half = half };
            return;
        }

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
        var perPixel = Orthographic ? 2 * Pose.Half / height : 2 * depth * MathF.Tan(FieldOfView / 2) / height;
        Pose = Pose with { Eye = Eye + (-Right * (float)dx + Up * (float)dy) * perPixel };
    }
}
