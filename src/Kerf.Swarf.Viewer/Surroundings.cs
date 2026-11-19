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
    /// every hundredth heavier still; see <see cref="Alphas"/>. The renderer's shader works out the same per pixel.
    /// </summary>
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

/// <summary>Where a printer's bed is put against the model's origin: its centre there, or its front-left corner (as
/// most printers number their beds).</summary>
public enum BedOrigin
{
    Centre,
    Corner,
}

/// <summary>
/// A printer's bed and build height, in millimetres, on Z = 0: a preference of the maker's (it belongs to their printer,
/// not to the model). Its front is the model's front, towards −Y (C17).
/// </summary>
public sealed record PrinterBed(string Name, float Width, float Depth, float Height, BedOrigin Origin = BedOrigin.Centre)
{
    /// <summary>A little slack, so a part exactly the bed's size fits.</summary>
    private const float Slack = 0.01f;

    /// <summary>Some common printers' beds (their makers' figures, width × depth × height): enough to start from, with
    /// a size of one's own for any other.</summary>
    public static IReadOnlyList<PrinterBed> Common { get; } =
    [
        new("Prusa MK4", 250, 210, 220),
        new("Prusa Core One", 250, 220, 270),
        new("Prusa MINI+", 180, 180, 180),
        new("Prusa XL", 360, 360, 360),
        new("Bambu Lab A1 mini", 180, 180, 180),
        new("Bambu Lab A1, P1S or X1", 256, 256, 256),
        new("Creality Ender-3 V3 SE", 220, 220, 250),
        new("Creality K1", 220, 220, 250),
        new("Elegoo Neptune 4", 225, 225, 265),
    ];

    /// <summary>The name a size of the maker's own has.</summary>
    public const string Custom = "Custom";

    /// <summary>The build volume: the bed, and up to the build height.</summary>
    public Bounds Volume => Origin == BedOrigin.Corner
        ? new(Vector3.Zero, new Vector3(Width, Depth, Height))
        : new(new Vector3(-Width / 2, -Depth / 2, 0), new Vector3(Width / 2, Depth / 2, Height));

    /// <summary>"Prusa MK4, 250 × 210 × 220 mm".</summary>
    public string Describe() => $"{(Name == Custom ? "Your printer" : Name)}, {Mm(Width)} × {Mm(Depth)} × {Mm(Height)} mm";

    /// <summary>
    /// Why a model, by its bounds, wouldn't print on this bed, in plain words; null if it fits. Across the bed it's where
    /// the model is that counts, as placed against the origin; upward it's the model's own height, since a slicer sets a
    /// part on the bed whatever its Z (models here are often centred on Z = 0).
    /// </summary>
    public string? Check(Bounds model)
    {
        if (model.IsEmpty)
        {
            return null;
        }

        var bed = Volume;
        var over = new List<string>();
        void Past(float by, string side)
        {
            if (by > Slack)
            {
                over.Add($"{Mm(by)} mm past its {side}");
            }
        }

        Past(bed.Min.X - model.Min.X, "left edge");
        Past(model.Max.X - bed.Max.X, "right edge");
        Past(bed.Min.Y - model.Min.Y, "front");
        Past(model.Max.Y - bed.Max.Y, "back");
        var tall = model.Size.Z - Height;
        if (tall > Slack)
        {
            over.Add($"{Mm(tall)} mm taller than it can print");
        }

        return over.Count == 0 ? null : $"Doesn't fit the bed ({Describe()}): {string.Join(", ", over)}";
    }

    private static string Mm(float value) => value.ToString(MathF.Abs(value) >= 10 ? "0.#" : "0.##", CultureInfo.InvariantCulture);
}
