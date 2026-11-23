using System.Globalization;
using System.Numerics;
using Kerf.Swarf.Scene;

namespace Kerf.Swarf.Viewer;

/// <summary>
/// The ground grid on the world's XY plane at Z = 0, the print bed's plane: how far apart its lines are at a zoom, and
/// how far it reaches. It's only drawn: never part of the scene, so it's never picked and never fitted to, and it's in
/// no export or mesh.
/// </summary>
public static class GroundGrid
{
    /// <summary>The closest the finest lines come, in device-independent pixels: there they've faded out entirely, so the
    /// grid never becomes a solid sheet.</summary>
    public const float MinPixels = 8;

    /// <summary>The finest and coarsest spacings, in millimetres: the decades 1, 10, 100 and 1000 mm.</summary>
    public const float Finest = 1, Coarsest = 1000;

    /// <summary>The faintest lines' opacity, fully faded in, and the heavier lines' (every tenth).</summary>
    public const float MinorAlpha = 0.2f, MajorAlpha = 0.42f;

    /// <summary>
    /// The grid's lines where a device-independent pixel is <paramref name="perPixel"/> millimetres long: the finest
    /// spacing (a power of ten, the smallest whose lines are at least <see cref="MinPixels"/> apart, from 1 mm to 1 m),
    /// and how far its lines have faded in, from 0 (just appeared, invisible) to 1 (as strong as fine lines get), on a
    /// logarithmic scale across the decade so zooming fades them smoothly. Lines every tenth of these are heavier, and
    /// every hundredth heavier still; see <see cref="Alphas"/>.
    /// </summary>
    /// <remarks>The same rule is in the renderer's ground shader (Renderer.GroundFs), worked out per pixel there: change
    /// one, change the other. The constants above reach it as uniforms, and SurroundingsTests pins that they do.</remarks>
    public static (float Spacing, float Fade) At(float perPixel)
    {
        var wanted = MathF.Max(perPixel * MinPixels, 1e-9f);
        var level = Math.Clamp(MathF.Ceiling(MathF.Log10(wanted)), MathF.Log10(Finest), MathF.Log10(Coarsest));
        var spacing = MathF.Pow(10, level);
        // How many decades the finest lines are beyond the closest they may be: 0 at MinPixels apart, 1 at ten times that.
        var t = Math.Clamp(MathF.Log10(spacing / wanted), 0, 1);
        return (spacing, t * t * (3 - 2 * t));
    }

    /// <summary>
    /// The opacity of the lines at the finest spacing, ten times it and a hundred times it, at a fade. Continuous as the
    /// spacing steps a decade: at fade 1 the finest lines are as strong as the next decade's lines are at fade 0, and
    /// those as strong as the heaviest, so nothing jumps.
    /// </summary>
    public static (float Fine, float Tenth, float Hundredth) Alphas(float fade) =>
        (MinorAlpha * fade, MinorAlpha + (MajorAlpha - MinorAlpha) * fade, MajorAlpha);

    /// <summary>
    /// Where the grid is drawn: a square on Z = 0 round a centre, out to a radius where it has faded away. In perspective
    /// it's round the eye's foot and four times the distance to what's looked at (or the eye's height, if more), measured
    /// from the eye; orthographically, round the point the view's middle looks at, four times the view's half-width,
    /// measured across the plane.
    /// </summary>
    public static (Vector3 Centre, float Radius) Extent(Camera camera, Bounds scene, float aspect)
    {
        var focus = scene.IsEmpty ? Vector3.Zero : scene.Centre;
        var eye = camera.Eye;
        if (!camera.Orthographic)
        {
            var reach = MathF.Max(Vector3.Distance(eye, focus), MathF.Abs(eye.Z));
            return (eye with { Z = 0 }, 4 * MathF.Max(reach, 1e-3f));
        }

        var forward = camera.Forward;
        var middle = MathF.Abs(forward.Z) > 0.05f
            ? eye - forward * (eye.Z / forward.Z)
            : eye + forward * Vector3.Dot(focus - eye, forward);
        return (middle with { Z = 0 }, 4 * MathF.Max(camera.Pose.Half * MathF.Max(aspect, 1), 1e-3f));
    }
}
