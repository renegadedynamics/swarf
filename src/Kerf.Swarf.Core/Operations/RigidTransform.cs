namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// What a rigid step does to its shape (<see cref="Operation.Rigid"/>): a rotation, a translation, a reflection, a
/// uniform scale, or a product of them, as p ↦ M·p + T, in double precision. What was on the step's input (the face a part
/// prints on) is carried to its result by this, never by evaluating the step on it alone. A test applies each
/// operation's transform to its input solid's corners and compares them with the operation's own result's.
/// </summary>
/// <param name="M">The linear part, row by row: nine numbers.</param>
/// <param name="T">The translation: three numbers.</param>
public sealed record RigidTransform(double[] M, double[] T)
{
    public static RigidTransform Translation(double x, double y, double z) => new([1, 0, 0, 0, 1, 0, 0, 0, 1], [x, y, z]);

    /// <summary>A turn of <paramref name="degrees"/> about the axis through <paramref name="point"/> along
    /// <paramref name="direction"/>, anticlockwise seen from its tip.</summary>
    public static RigidTransform Rotation((double X, double Y, double Z) point, (double X, double Y, double Z) direction, double degrees)
    {
        var length = Math.Sqrt(direction.X * direction.X + direction.Y * direction.Y + direction.Z * direction.Z);
        var (ux, uy, uz) = (direction.X / length, direction.Y / length, direction.Z / length);
        var angle = degrees * Math.PI / 180;
        var (c, s) = (Math.Cos(angle), Math.Sin(angle));
        double[] m =
        [
            c + ux * ux * (1 - c), ux * uy * (1 - c) - uz * s, ux * uz * (1 - c) + uy * s,
            uy * ux * (1 - c) + uz * s, c + uy * uy * (1 - c), uy * uz * (1 - c) - ux * s,
            uz * ux * (1 - c) - uy * s, uz * uy * (1 - c) + ux * s, c + uz * uz * (1 - c),
        ];
        return About(m, point);
    }

    /// <summary>The reflection in the plane through <paramref name="point"/> square to <paramref name="normal"/>.</summary>
    public static RigidTransform Reflection((double X, double Y, double Z) point, (double X, double Y, double Z) normal)
    {
        var length = Math.Sqrt(normal.X * normal.X + normal.Y * normal.Y + normal.Z * normal.Z);
        var (nx, ny, nz) = (normal.X / length, normal.Y / length, normal.Z / length);
        double[] m =
        [
            1 - 2 * nx * nx, -2 * nx * ny, -2 * nx * nz,
            -2 * ny * nx, 1 - 2 * ny * ny, -2 * ny * nz,
            -2 * nz * nx, -2 * nz * ny, 1 - 2 * nz * nz,
        ];
        return About(m, point);
    }

    /// <summary>A uniform scale by <paramref name="factor"/> about <paramref name="point"/>.</summary>
    public static RigidTransform Scaling((double X, double Y, double Z) point, double factor) =>
        About([factor, 0, 0, 0, factor, 0, 0, 0, factor], point);

    // M about a point: p ↦ M(p − o) + o.
    private static RigidTransform About(double[] m, (double X, double Y, double Z) o) =>
        new(m, [o.X - (m[0] * o.X + m[1] * o.Y + m[2] * o.Z), o.Y - (m[3] * o.X + m[4] * o.Y + m[5] * o.Z), o.Z - (m[6] * o.X + m[7] * o.Y + m[8] * o.Z)]);

    /// <summary>A point carried.</summary>
    public (double X, double Y, double Z) Apply((double X, double Y, double Z) p) =>
        (M[0] * p.X + M[1] * p.Y + M[2] * p.Z + T[0], M[3] * p.X + M[4] * p.Y + M[5] * p.Z + T[1], M[6] * p.X + M[7] * p.Y + M[8] * p.Z + T[2]);

    /// <summary>A direction carried (a normal, a uniform scale or a rigid move keeping it square), made a unit one again.
    /// An outward normal stays outward: a reflection of the whole solid reflects its normals with it.</summary>
    public (double X, double Y, double Z) Direction((double X, double Y, double Z) d)
    {
        var (x, y, z) = (M[0] * d.X + M[1] * d.Y + M[2] * d.Z, M[3] * d.X + M[4] * d.Y + M[5] * d.Z, M[6] * d.X + M[7] * d.Y + M[8] * d.Z);
        var length = Math.Sqrt(x * x + y * y + z * z);
        return (x / length, y / length, z / length);
    }

    /// <summary>Kerf's place as a transform: the standard frame carried to the place's own (a pattern's copy).</summary>
    public static RigidTransform Of(Kerf.Modeling.Location location)
    {
        var p = new Kerf.Modeling.Plane(location);
        var (x, y, z, o) = (p.XDirection, p.YDirection, p.ZDirection, p.Origin);
        return new([x.X, y.X, z.X, x.Y, y.Y, z.Y, x.Z, y.Z, z.Z], [o.X, o.Y, o.Z]);
    }

    /// <summary>Whether it turns a solid inside out: a reflection, which turns a thread's hand.</summary>
    public bool Mirrors => M[0] * (M[4] * M[8] - M[5] * M[7]) - M[1] * (M[3] * M[8] - M[5] * M[6]) + M[2] * (M[3] * M[7] - M[4] * M[6]) < 0;

    /// <summary>How much it scales lengths: 1 for a rigid move or a reflection.</summary>
    public double Factor => Math.Cbrt(Math.Abs(M[0] * (M[4] * M[8] - M[5] * M[7]) - M[1] * (M[3] * M[8] - M[5] * M[6]) + M[2] * (M[3] * M[7] - M[4] * M[6])));
}
