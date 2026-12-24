using Kerf.Geometry;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using static Kerf.Swarf.Core.Tests.Asm;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>A place as the tests work it out, by sums of their own: three columns of a turn and a move, with nothing of Swarf's or Kerf's in it.</summary>
internal readonly record struct M(double[] X, double[] Y, double[] Z, double[] O)
{
    public static M Identity => new([1, 0, 0], [0, 1, 0], [0, 0, 1], [0, 0, 0]);

    public static M Move(double x, double y, double z) => Identity with { O = [x, y, z] };

    /// <summary>A turn about X, Y or Z through the origin, anticlockwise from its tip.</summary>
    public static M Turn(char axis, double degrees)
    {
        var (c, s) = (Math.Cos(degrees / 180 * Math.PI), Math.Sin(degrees / 180 * Math.PI));
        return axis switch
        {
            'x' => new([1, 0, 0], [0, c, s], [0, -s, c], [0, 0, 0]),
            'y' => new([c, 0, -s], [0, 1, 0], [s, 0, c], [0, 0, 0]),
            _ => new([c, s, 0], [-s, c, 0], [0, 0, 1], [0, 0, 0]),
        };
    }

    /// <summary>A frame by where it is, its X and its Z.</summary>
    public static M Frame(double[] o, double[] x, double[] z) => new(x, [z[1] * x[2] - z[2] * x[1], z[2] * x[0] - z[0] * x[2], z[0] * x[1] - z[1] * x[0]], z, o);

    private double[] Turned(double[] v) => [X[0] * v[0] + Y[0] * v[1] + Z[0] * v[2], X[1] * v[0] + Y[1] * v[1] + Z[1] * v[2], X[2] * v[0] + Y[2] * v[1] + Z[2] * v[2]];

    public double[] At(double[] p) => [.. Turned(p).Zip(O, (a, b) => a + b)];

    public static M operator *(M a, M b) => new(a.Turned(b.X), a.Turned(b.Y), a.Turned(b.Z), a.At(b.O));

    public M Inverse()
    {
        var (x, y, z, o) = (X, Y, Z, O);
        double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        return new([x[0], y[0], z[0]], [x[1], y[1], z[1]], [x[2], y[2], z[2]], [-Dot(x, o), -Dot(y, o), -Dot(z, o)]);
    }

    /// <summary>How far a place of Swarf's is from this one: the most any figure of its origin and ways differs.</summary>
    public double Off(Frame3D f) => new[]
    {
        (O, (double[])[f.Origin.X, f.Origin.Y, f.Origin.Z]), (X, [f.XDirection.X, f.XDirection.Y, f.XDirection.Z]), (Y, [f.YDirection.X, f.YDirection.Y, f.YDirection.Z]), (Z, [f.ZDirection.X, f.ZDirection.Y, f.ZDirection.Z]),
    }.Max(p => p.Item1.Zip(p.Item2, (a, b) => Math.Abs(a - b)).Max());
}

/// <summary>Short ways to write joints in tests.</summary>
internal static class Jointed
{
    public const string Top = ".GroupBy(Axis.Z).Last()", Bottom = ".GroupBy(Axis.Z).First()", Right = ".GroupBy(Axis.X).Last()", Round = ".Where(GeomType.Cylinder)";

    public static (string, Argument) ByJoints => ("placed-by", Choice("joints"));

    public static Node Frame(string name, Node part, string rule, string points = "out", string zero = "x", params (string, Argument)[] more) => Frame(name, Ref(part), rule, points, zero, more);

    /// <summary>A frame on a part inside the assembly a part places, by the names that lead there.</summary>
    public static Argument Inside(Node part, params string[] way) => new PathReference(Ref(part), [.. way.Select(n => new NameStep(n))]);

    public static Node Frame(string name, Argument part, string rule, string points = "out", string zero = "x", params (string, Argument)[] more) =>
        Node("asm.frame", [("pick", Select("select.faces", part, rule)), ("points", Choice(points)), ("zero", Choice(zero)), .. more]).Named(name);

    public static Node Joint(string? name, string type, Node move, Node against, params (string, Argument)[] more) =>
        Node("asm.joint", [("type", Choice(type)), ("move", Ref(move)), ("against", Ref(against)), .. more]) is var joint && name is null ? joint : joint.Named(name!);
}
