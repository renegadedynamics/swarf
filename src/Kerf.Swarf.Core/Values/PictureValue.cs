using System.Globalization;
using Kerf.Geometry;
using Kerf.Modeling;

namespace Kerf.Swarf.Core.Values;

/// <summary>
/// A reference image (the roadmap's "a reference image scaled by two points"; a Reference image node's result): a PNG or
/// JPEG laid on a plane to draw over, at a size in millimetres. It is never part of the model: no solid, no sketch, no body,
/// nothing picked, exported or checked for printing; the view draws it, and under a sketch on its plane. Its picture is
/// read from its file's header only (<see cref="Imports.PictureHeader"/>): the head that shows it decodes it.
/// <para>
/// Laid out as a picture is: its pixels from the top left, X to the right and Y down; on its plane, its right along the
/// plane's X and its top along the plane's Y, turned by <see cref="Turn"/> about its middle, which is at
/// <see cref="Centre"/> in the plane's own coordinates.
/// </para>
/// </summary>
/// <param name="Name">Its file's name.</param>
/// <param name="Content">Its file's bytes, for the head to decode.</param>
/// <param name="Hash">Its file's hash, which names the picture for the view's cache.</param>
/// <param name="PixelWidth">Its width in pixels, from its header.</param>
/// <param name="PixelHeight">Its height in pixels.</param>
/// <param name="Plane">The plane it lies on.</param>
public sealed record PictureValue(string Name, ReadOnlyMemory<byte> Content, string Hash, int PixelWidth, int PixelHeight, Frame3D Plane) : Value
{
    public override ValueKind Kind => ValueKind.Picture;

    /// <summary>A picture is never part of the model: it hands nothing on (<see cref="Value.HandsNothingOn"/>).</summary>
    public override bool HandsNothingOn => true;

    /// <summary>Where its middle is on its plane, in the plane's own X and Y, millimetres.</summary>
    public (double X, double Y) Centre { get; init; }

    /// <summary>How far it is turned about its middle, anticlockwise seen from the plane's normal, in degrees.</summary>
    public double Turn { get; init; }

    /// <summary>Millimetres a pixel: its size on the plane.</summary>
    public double MillimetresPerPixel { get; init; } = 1;

    /// <summary>How solid it is drawn, from 0 (not at all) to 1 (solid).</summary>
    public double Opacity { get; init; } = 0.5;

    /// <summary>Whether its size is the maker's (by two points, or a width set by hand); false while it is shown at the
    /// size Swarf gives a picture not yet scaled.</summary>
    public bool Scaled { get; init; }

    /// <summary>Its EXIF orientation, 1 to 8 (1: stored upright): the head that decodes it turns its pixels so, as
    /// <see cref="PixelWidth"/> and <see cref="PixelHeight"/> are already its upright size.</summary>
    public int Orientation { get; init; } = 1;

    /// <summary>Its width on its plane, in millimetres.</summary>
    public double Width => PixelWidth * MillimetresPerPixel;

    /// <summary>Its height on its plane, in millimetres.</summary>
    public double Height => PixelHeight * MillimetresPerPixel;

    public override string Summary => InWords.Plain(Worded);

    internal override string Worded =>
        $"reference image, {Name}, {PixelWidth.ToString(CultureInfo.InvariantCulture)} × {PixelHeight.ToString(CultureInfo.InvariantCulture)} pixels, " +
        $"{InWords.Figure(Width, NumberValue.Format(Width), 4)} × {InWords.Figure(Height, NumberValue.Format(Height), 4)} mm{(Scaled ? "" : ", not yet scaled")}";

    /// <summary>Where a point of the picture, in its pixels from the top left, is in the model.</summary>
    public Point3D At(double px, double py)
    {
        var (u, v) = ((px - (PixelWidth / 2.0)) * MillimetresPerPixel, ((PixelHeight / 2.0) - py) * MillimetresPerPixel);
        var turn = Turn * Math.PI / 180;
        var (c, s) = (Math.Cos(turn), Math.Sin(turn));
        var (x, y) = (Centre.X + (c * u) - (s * v), Centre.Y + (s * u) + (c * v));
        return new Point3D(Plane.Origin.X + (x * Plane.XDirection.X) + (y * Plane.YDirection.X),
                           Plane.Origin.Y + (x * Plane.XDirection.Y) + (y * Plane.YDirection.Y),
                           Plane.Origin.Z + (x * Plane.XDirection.Z) + (y * Plane.YDirection.Z));
    }

    /// <summary>Which point of the picture, in its pixels from the top left, a point of the model is over (dropped onto its
    /// plane): what a click on it picks.</summary>
    public (double X, double Y) PixelAt(Point3D point)
    {
        var d = new Vector3D(point.X - Plane.Origin.X, point.Y - Plane.Origin.Y, point.Z - Plane.Origin.Z);
        var (x, y) = (d.Dot(Plane.XDirection) - Centre.X, d.Dot(Plane.YDirection) - Centre.Y);
        var turn = -Turn * Math.PI / 180;
        var (c, s) = (Math.Cos(turn), Math.Sin(turn));
        var (u, v) = ((c * x) - (s * y), (s * x) + (c * y));
        return ((u / MillimetresPerPixel) + (PixelWidth / 2.0), (PixelHeight / 2.0) - (v / MillimetresPerPixel));
    }

    /// <summary>Its four corners in the model: top left, top right, bottom right, bottom left.</summary>
    public IReadOnlyList<Point3D> Corners => [At(0, 0), At(PixelWidth, 0), At(PixelWidth, PixelHeight), At(0, PixelHeight)];

    /// <summary>Whether a point of the picture, in pixels, lies on it.</summary>
    public bool Holds(double px, double py) => px >= 0 && py >= 0 && px <= PixelWidth && py <= PixelHeight;
}
