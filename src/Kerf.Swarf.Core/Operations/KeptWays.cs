using Kerf.Geometry;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Which of the two ways along a line is meant, said once and kept (C34, and D10 in C9's place in docs/conventions.md): the one
/// nearer plus or minus X, Y or Z. A straight edge and a round face's axis run whichever way they happened to be made, and a rule
/// that works the way out afresh each time (up, else +X) turns a level one right round at a hair's tilt. A way that is written down
/// turns smoothly as the shape does, and where it can no longer tell the two ways apart it refuses, saying what to choose instead.
/// A Joint frame (<see cref="JointFrames"/>) and every axis taken from an edge or a face keep theirs by this. The C# export writes it.
/// </summary>
public static class KeptWays
{
    // <exported>
    /// <summary>How near a line may come to square to its kept way, in degrees, and still be told: any nearer and a hair's change
    /// would turn it right round.</summary>
    public const double Least = 5;

    /// <summary>What an axis is refused by where nothing says which way along its line it points, or what says so no longer can.</summary>
    public const string BadAxis = "swarf.axis-way";

    /// <summary>In place of a way, where none is asked: what is parallel to a line is parallel to it either way round.</summary>
    public const string Either = "either";

    /// <summary>A line's direction, of length one, pointing the way kept: of its two ways, the one nearer the way named. Null where
    /// the line is within <see cref="Least"/> of square to that, as which is nearer would change at a hair.</summary>
    public static Vector3D? Along(Vector3D line, string way)
    {
        var d = Unit(line);
        var near = d.Dot(Way(way));
        return System.Math.Abs(near) >= System.Math.Sin(Least * System.Math.PI / 180) ? d * System.Math.Sign(near) : null;
    }

    /// <summary>
    /// An axis taken from an edge or a face, pointing the way it was given when it was picked.
    /// </summary>
    /// <param name="line">The line, running either way along it.</param>
    /// <param name="points">The kept way (<c>plus-x</c> to <c>minus-z</c>); null where none is said.</param>
    /// <param name="what">What it is taken from, to name it: "The edge".</param>
    public static Axis3D Of(Axis3D line, string? points, string what)
    {
        var d = V(line.Direction);
        if (points == Either)
        {
            return line;
        }

        if (points is null)
        {
            throw new Refused(BadAxis, $"{what} runs two ways along {Words(d)}, and nothing says which of them the axis points.", Choose(d));
        }

        // The line itself, or it the other way round: never made again from a rounded direction.
        return Along(d, points) is { } way ? way.Dot(d) < 0 ? line.Reversed() : line
            : throw new Refused(BadAxis, $"{what} runs along {Words(d)}, within {Least}° of square to {Named(points)}, so {Named(points)} no longer says which way along it the axis points.", Choose(d));
    }

    /// <summary>
    /// The way an axis is given when an edge or a face is picked: of the two along the line, the one going up; for a level line, the
    /// one towards +X; failing that, +Y. Then named as the nearest of plus and minus X, Y and Z, so it is kept however the line tilts.
    /// </summary>
    public static string Picked(Vector3D line)
    {
        const double hair = 1e-9;
        var d = Unit(line);
        d = (System.Math.Abs(d.Z) > hair ? d.Z < 0 : System.Math.Abs(d.X) > hair ? d.X < 0 : d.Y < 0) ? d * -1 : d;
        var nearest = Nearest(d);
        return (d.Dot(Way("plus-" + nearest)) < 0 ? "minus-" : "plus-") + nearest;
    }

    /// <summary>Which of X, Y and Z a line runs nearest along. Of ways as near as each other to rounding, the first, so a line at 45°
    /// isn't told one way today and another tomorrow.</summary>
    public static string Nearest(Vector3D d) => System.Linq.Enumerable.MaxBy(["x", "y", "z"], k => System.Math.Round(System.Math.Abs(Axis(k).Dot(d)), 6))!;

    /// <summary>A way as a maker reads it: "+X", "−X".</summary>
    public static string Named(string way) => (way.StartsWith("minus", System.StringComparison.Ordinal) ? "−" : "+") + way[^1..].ToUpperInvariant();

    /// <summary>The other way along the same line.</summary>
    public static string Other(string way) => (way.StartsWith("minus", System.StringComparison.Ordinal) ? "plus-" : "minus-") + way[^1..];

    /// <summary>A way, as a direction.</summary>
    public static Vector3D Way(string way) => Axis(way[^1..]) * (way.StartsWith("minus", System.StringComparison.Ordinal) ? -1 : 1);

    /// <summary>X, Y or Z, as a direction.</summary>
    public static Vector3D Axis(string name) => name switch
    {
        "x" => new Vector3D(1, 0, 0),
        "y" => new Vector3D(0, 1, 0),
        "z" => new Vector3D(0, 0, 1),
        _ => throw new System.ArgumentException($"No way {name}."),
    };

    /// <summary>A direction in figures, to three places.</summary>
    public static string Words(Vector3D d)
    {
        string N(double x) => (System.Math.Round(x, 3) + 0.0).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return $"({N(d.X)}, {N(d.Y)}, {N(d.Z)})";
    }

    private static string Choose(Vector3D d)
    {
        var way = Picked(d);
        return $"Point it towards {Named(way)}, or towards {Named(Other(way))} for the other way.";
    }

    private static Vector3D V(Direction3D d) => new(d.X, d.Y, d.Z);

    private static Vector3D Unit(Vector3D v) => v * (1 / System.Math.Sqrt(v.Dot(v)));
    // </exported>
}
