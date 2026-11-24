// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), where the program uses it: so a number that reaches an operation as the program runs is
// checked by the node's own rule, and a step Kerf refuses with no code of its own is refused as the node refuses it. It
// uses only Kerf and System, with names written in full where the exported file has no using for them.
using Kerf.Modeling;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The checks a node makes of what it is given that the exported code must make too (C9): a number's least, most and
/// finiteness (<see cref="Parameter.Check"/> asks <see cref="Problem"/> for its words), a pattern's count a whole number,
/// and a Draft or a Loft that Kerf refuses with an exception and no code. The nodes ask these for their words; the
/// exported code calls them.
/// </summary>
public static class Checks
{
    // <exported>
    /// <summary>A number as Swarf shows it: up to four decimal places, the invariant culture.</summary>
    public static string Figure(double x) => x.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Why a number doesn't suit a parameter (its name, the unit it is shown in, its least, whether the least is
    /// excluded, its most), or null where it does: the node's own words.</summary>
    public static string? Problem(double number, string name, string unit, double? least, bool exclusive, double? most) =>
        least is { } min && (exclusive ? number <= min : number < min)
            ? $"{name} must be {(exclusive ? "more than" : "at least")} {Figure(min)}; it is {Figure(number)}{unit}."
            : most is { } max && number > max ? $"{name} must be at most {Figure(max)}; it is {Figure(number)}{unit}."
            : !double.IsFinite(number) ? $"{name} must be a finite number."
            : null;

    /// <summary>A number worked out as the program runs, given to a parameter: itself where the node would take it, else the
    /// node's refusal. <paramref name="unit"/> is how its figure is shown (" mm", "°").</summary>
    public static double Number(double value, string name, double? atLeast = null, double? moreThan = null, double? atMost = null, string unit = "") =>
        Problem(value, name, unit, moreThan ?? atLeast, moreThan is not null, atMost) is { } said ? throw new Refused("swarf.wrong-argument", said) : value;

    /// <summary>The Extrude's refusal of a distance of 0.</summary>
    public const string NoDistance = "The distance can't be zero: nothing would be made.";

    /// <summary>An Extrude's distance worked out as the program runs: 0 makes nothing, refused as the node refuses it.</summary>
    public static double NotZero(double distance) => distance == 0 ? throw new Refused("swarf.zero-distance", NoDistance) : distance;

    /// <summary>Why a loop's count can't be one: it isn't a whole number, 0 or more; or null.</summary>
    public static string? BadPasses(double count) =>
        count < 0 || count != System.Math.Floor(count) ? $"A loop's count must be a whole number, 0 or more; it is {Figure(count)}." : null;

    /// <summary>A Repeat's count worked out as the program runs, checked as the loop checks it.</summary>
    public static double Passes(double count) =>
        BadPasses(Number(count, "Count", atLeast: 0)) is { } said ? throw new Refused("swarf.bad-count", said) : count;

    /// <summary>Why a pattern's count isn't a whole number, or null: rounding 2.5 quietly would be wrong.</summary>
    public static string? NotWhole(double count) => count != System.Math.Floor(count) ? $"Count must be a whole number; it is {Figure(count)}." : null;

    /// <summary>What to try for a count that isn't whole.</summary>
    public const string WholeTry = "Give how many there are, the solid itself included: 3 is the solid and two copies.";

    /// <summary>A pattern's count, checked as the node checks it (1 to 1000, and whole), as a whole number.</summary>
    public static int PatternCount(double count) =>
        NotWhole(Number(count, "Count", atLeast: 1, atMost: 1000)) is { } said ? throw new Refused("swarf.whole-number", said, WholeTry) : (int)count;

    /// <summary>The warning of a pattern that makes no copies, and what to try.</summary>
    public const string PatternOneSaid = "A count of 1 makes no copies: the pattern is the solid alone.",
        PatternOneTry = "Give Count 2 or more: it is how many there are, the solid itself included.";

    /// <summary>The warning of a pattern whose copies all land on the solid itself.</summary>
    public const string PatternSameSaid = "Every copy lands on the solid itself, so the pattern adds nothing to it.";

    /// <summary>Whether every copy's corners land on the solid itself: on a corner of it, or on its surface.</summary>
    public static bool Lands(Part shape, System.Collections.Generic.IReadOnlyList<Kerf.Topology.Shape> copies)
    {
        static (long, long, long) Key(Kerf.Geometry.Point3D p) => ((long)System.Math.Round(p.X * 1e6), (long)System.Math.Round(p.Y * 1e6), (long)System.Math.Round(p.Z * 1e6));
        var corners = System.Linq.Enumerable.ToHashSet(System.Linq.Enumerable.Select(shape.Shape.Vertices(), v => Key(v.Center())));
        foreach (var copy in copies)
        {
            foreach (var vertex in copy.Vertices())
            {
                var at = vertex.Center();
                if (!corners.Contains(Key(at)) && Distance(() => shape.Shape.DistanceTo(at)) > 1e-5)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>A pattern's copies joined to the solid they copy, as the node joins them, keeping what it warns of: a
    /// count of 1, or copies that all land on the solid.</summary>
    public static Part Pattern(Part shape, System.Collections.Generic.IEnumerable<Kerf.Topology.Shape> copies)
    {
        var list = System.Linq.Enumerable.ToList(copies);
        var joined = shape.Add(list).Value;
        if (list.Count == 0)
        {
            Warned.Add("swarf.pattern-one", PatternOneSaid);
        }
        else if (System.Math.Abs(joined.Volume - shape.Volume) <= 1e-6 * System.Math.Max(1, System.Math.Abs(shape.Volume)) && Lands(shape, list))
        {
            Warned.Add("swarf.pattern-same", PatternSameSaid);
        }

        return joined;
    }

    /// <summary>The Draft's refusal of no angle.</summary>
    public const string NoAngle = "The angle can't be zero: nothing would be drafted.";

    /// <summary>Faces drafted, as the Draft node drafts them: no angle refused in the node's words. Faces Kerf can't draft
    /// (a sphere's, a spline's) are Kerf's failure, <c>modeling.draft-failed</c>, as in the graph.</summary>
    public static Part Draft(Part solid, ShapeList<Kerf.Topology.Face> faces, Plane plane, double angle)
    {
        if (angle == 0)
        {
            throw new Refused("swarf.zero-angle", NoAngle);
        }

        return Kerf.Modeling.Operations.Draft(solid, faces, plane, angle).Value;
    }

    /// <summary>The code of a point Kerf couldn't place inside or outside a shape.</summary>
    public const string Undecided = "swarf.point-undecided";

    /// <summary>
    /// Kerf's answer to whether a point is in a solid or on a face (<paramref name="ask"/> of <paramref name="point"/>, its
    /// <c>IsInside</c>). Kerf 0.10.0 may not be able to decide, where the point lies so near a curved face that no line
    /// from it can be proved to cross where it does; it then throws, and the step is refused in Swarf's words, the node's
    /// error in the graph and the same in the exported code, never read as outside (wrong must be loud).
    /// </summary>
    public static bool Decided(System.Func<Kerf.Geometry.Point3D, bool> ask, Kerf.Geometry.Point3D point)
    {
        try
        {
            return ask(point);
        }
        catch (ModelingException e) when (e.Error.Code == ModelingDiagnostics.ClassificationUnknown)
        {
            throw new Refused(Undecided,
                $"Kerf couldn't tell whether the point ({Figure(point.X)}, {Figure(point.Y)}, {Figure(point.Z)}) is inside the shape: it lies too near a curved face to be sure, so it isn't taken as outside.",
                "Move the feature a little (0.01 mm will do), so it doesn't graze the curved face; or check the solid is valid.")
            {
                Detail = e.Error.Message,
            };
        }
    }

    /// <summary>
    /// Kerf's distance from a solid to another shape (<paramref name="measure"/>, its <c>DistanceTo</c>): Kerf 0.10.0 asks
    /// whether one lies inside the other, and where it can't decide a point it fails rather than guess
    /// (<c>measurement.classification-unknown</c>); the step is then refused in Swarf's words, as <see cref="Decided"/>
    /// refuses, never taken as near or as apart.
    /// </summary>
    public static double Distance(System.Func<double> measure)
    {
        try
        {
            return measure();
        }
        catch (ModelingException e) when (e.Error.Code == Kerf.Measurement.MeasureOperations.ClassificationUnknown || e.Error.Code == ModelingDiagnostics.ClassificationUnknown)
        {
            throw new Refused(Undecided,
                "Kerf couldn't measure how far apart two shapes are and be sure it is right: it couldn't tell whether a point lies inside one, as it is too near a curved face.",
                "Move the feature a little (0.01 mm will do), so it doesn't graze the curved face; or check the solid is valid.")
            {
                Detail = e.Error.Message,
            };
        }
    }
    // </exported>
}
