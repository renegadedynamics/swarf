using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Part of a sphere (step 4 of docs/kerf-features.md), as one piece of code, which the node runs and the C# export writes
/// into the class it exports (C9). Between the markers only Kerf, System and LINQ are used, and every type is written as the
/// exported file's usings find it.
/// </summary>
public static class PartTurns
{
    // <exported>
    /// <summary>The error of a sphere whose latitudes leave nothing between them.</summary>
    public const string NoLatitudes = "swarf.sphere-latitudes";

    /// <summary>
    /// A sphere's part between two latitudes, some of the way round Z, its axis on Z whatever is left of it. Centred, the
    /// whole sphere's middle is the origin, wherever the part of it lies, so a dome sits where the ball it is of would;
    /// otherwise the part stands on the XY plane, by its lowest point worked out exactly, never by a box, which for part of
    /// a curved shape may be loose.
    /// </summary>
    public static Part Sphere(double diameter, double turn, double from, double to, bool centred)
    {
        // What there is of the ball between them: its height up the axis and its volume, not the way round the ball, which near a
        // pole, where the ball is all but flat, is far longer. A millionth of a millimetre high, or a millionth of a thousandth
        // of a cubic millimetre, is as good as nothing: the graph takes no solid as small, so the code mustn't either (C9).
        // (Worked out so that no figures are lost where the two are close.)
        var (low, high) = (from * System.Math.PI / 180, to * System.Math.PI / 180);
        var height = diameter * System.Math.Cos((low + high) / 2) * System.Math.Sin((high - low) / 2);
        var (lower, upper) = (diameter / 2 * System.Math.Cos(low), diameter / 2 * System.Math.Cos(high));
        var volume = System.Math.PI * height * (3 * lower * lower + 3 * upper * upper + height * height) / 6 * turn / 360;
        if (!(height > 1e-6) || !(volume > 2e-9) && (from > -90 || to < 90))
        {
            static string Of(double x) => x.ToString("0.#########", System.Globalization.CultureInfo.InvariantCulture);
            throw new Refused(NoLatitudes, to > from
                    ? $"There is next to nothing of the sphere between {Of(from)}° and {Of(to)}°: too thin to be a solid."
                    : $"There is nothing of the sphere between {Of(from)}° and {Of(to)}°: it goes up from the first latitude to the second.",
                "Make To latitude more than From latitude: 0° is the middle, 90° the top and -90° the bottom, so 0° to 90° is a dome.");
        }

        Part ball = new Sphere(diameter / 2, Angle.FromDegrees(from), Angle.FromDegrees(to), Angle.FromDegrees(turn),
            align: new Alignment(Align.None, Align.None, Align.None));
        var lowest = diameter / 2 * System.Math.Sin(low);
        return centred ? ball : (Part)(Placement.Translation(new Vector3D(0, 0, -lowest)) * ball);
    }
    // </exported>
}
