using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// One profile swept along one path, as near as Swarf asks Kerf to keep it, and asked again where Kerf mistakes it for one that folds: one piece of
/// code, which the node runs and the C# export writes into the class it exports (C9), so both make the same.
/// </summary>
public static class NearSweep
{
    /// <summary>What a sweep is refused by that Kerf says folds and Swarf can show doesn't.</summary>
    public const string Mistaken = "swarf.sweep-not-folded";

    // <exported>
    /// <summary>
    /// How near Kerf is asked to keep a sweep, in millimetres. Kerf 0.13.0's own is a share of the profile's size, finer than 0.12.1's
    /// 0.0001, and a profile it then follows along a curve through many points comes out wrong: a disc 2.4 mm across round one through 48
    /// points, its side a fiftieth of its radius out, its mesh 7% short, and a cut from it half of what it should be. This is a little looser
    /// than 0.12.1's (Kerf #181): measured, it is right at two and three times that size too, where 0.0001 isn't, and looser still changes nothing.
    /// </summary>
    public const double Nearness = 3e-4;

    // What is asked for where Kerf says at that one that the sweep folds: 0.13.0 says so of square springs that don't (Kerf #158), and which it says it of
    // changes with the tolerance. None between the two was the only one to make a spring, and none looser made any.
    private const double Finer = 1e-6;

    // The most turns a path that can be swept in pieces is asked for whole again: past it that takes far longer than the first did, three times and
    // more, and mostly comes to nothing.
    private const double Long = 10;

    /// <summary>
    /// The sweep. What Kerf refuses for any other reason is refused as Kerf says it, and so is one it says folds that may. One that can be shown not
    /// to (<see cref="Clears"/>) is swept along the same path in pieces of a turn each, all at once, so its sides are in pieces too, end to end; and where that
    /// isn't made either, is refused as what it is, a fault of Kerf's, with a way round it.
    /// </summary>
    /// <param name="up">The way the frame asked for faces, where it is one that does.</param>
    public static global::Kerf.Result<Swept<Part>> Made(Sketch profile, Wire path, ModelSweepOptions options, Vector3D? up = null)
    {
        var first = Once(profile, path, options, Nearness);
        if (!Folds(first))
        {
            return first;
        }

        var turns = (up is not null || options.Frame == ModelSweepFrame.MinimalTwist) && Clears(profile, path, up) ? Turns(path) : 0;
        if (turns <= Long)
        {
            var whole = Once(profile, path, options, Finer);
            if (Answers(whole))
            {
                return whole;
            }
        }

        if (turns == 0)
        {
            return first;
        }

        // A turn to a piece: every spring tried is made so, and in less than half the time that the fewest pieces that do take.
        foreach (var (pieces, nearness) in new[] { ((int)System.Math.Max(2, System.Math.Ceiling(turns)), Nearness), ((int)System.Math.Max(4, 2 * System.Math.Ceiling(turns)), Finer) })
        {
            var cut = Warned.Kept(global::Kerf.Modeling.Operations.ConnectEdges([.. Enumerable.Range(0, pieces).SelectMany(k => path.Trim((double)k / pieces, (double)(k + 1) / pieces).Edges())]));
            if (!cut.IsSuccess || cut.Value.Count != 1 || cut.Value[0].Edges().Count != pieces)
            {
                continue;
            }

            var again = Once(profile, cut.Value[0], options, nearness);
            if (Answers(again))
            {
                return again;
            }
        }

        throw Unmade(up is not null, first.Error);
    }

    /// <summary>What a sweep is refused by that Kerf says folds, that doesn't, and that no way of asking for it makes.</summary>
    public static Refused Unmade(bool facing, global::Kerf.Diagnostic? kerfs = null) => new("swarf.sweep-not-folded",
        "Kerf refused this sweep as one that folds back through itself, and it doesn't: the profile clears the path's bends, and the turns beside it. It is a fault in Kerf, " +
        "whichever way Swarf asked for it.",
        "Sweep a shorter length and join copies of it end to end: for a spring, half the turns, and a copy moved along to carry on from it." +
        (facing ? " Or, where the profile needn't keep facing the axis, choose Not given for Keep facing." : ""))
    {
        Detail = kerfs?.Message,
    };

    /// <summary>
    /// A sweep through several sections at <see cref="Nearness"/>, and where Kerf says that one folds, finer: the one made, or what was said of the first asked.
    /// </summary>
    public static global::Kerf.Result<Swept<ModelShape>> Through(System.Collections.Generic.IReadOnlyList<Face> sections, Wire path, ModelSweepOptions options)
    {
        var first = global::Kerf.Modeling.Operations.Sweep(sections, path, options with { Tolerance = Nearness });
        if (!Folds(first))
        {
            return first;
        }

        var again = global::Kerf.Modeling.Operations.Sweep(sections, path, options with { Tolerance = Finer });
        return Answers(again) ? again : first;
    }

    private static global::Kerf.Result<Swept<Part>> Once(Sketch profile, Wire path, ModelSweepOptions options, double nearness)
    {
        var swept = global::Kerf.Modeling.Operations.Sweep(profile, path, options with { Tolerance = nearness });
        // <not-exported>
        Values.Explain.IsSweeps(swept.Diagnostics);
        // </not-exported>
        return swept;
    }

    // Places along a path's one curve, evenly by its own parameter, and which way it goes at each: by length each would be measured from the start, which
    // takes seconds along a long spring.
    private static (Point3D[] At, Vector3D[] Along) Places(Wire path)
    {
        const int places = 2000;
        var curve = path.Edges()[0].AsCurve();
        double[] of = [.. Enumerable.Range(0, places + 1).Select(i => curve.Range.Minimum + (curve.Range.Maximum - curve.Range.Minimum) * i / places)];
        return ([.. of.Select(u => curve.Evaluate(u))], [.. of.Select(u => Unit(curve.Derivative(u, 1)))]);
    }

    private static Vector3D Unit(Vector3D v) => v * (1 / v.Magnitude);

    // How far a path turns in all, in whole turns.
    private static double Turns(Wire path)
    {
        var (_, along) = Places(path);
        return System.Math.Max(1e-3, along.Zip(along.Skip(1), (from, to) => (to - from).Magnitude).Sum() / (2 * System.Math.PI) - 1e-3);
    }

    private static bool Folds<T>(global::Kerf.Result<Swept<T>> swept) where T : ModelShape => !swept.IsSuccess && swept.Error!.Code.Value == "construction.sweep-folds";

    /// <summary>Whether a sweep asked for again answers a refusal: one Kerf couldn't keep to its path is likely wrong, and doesn't.</summary>
    public static bool Answers<T>(global::Kerf.Result<Swept<T>> again) where T : ModelShape =>
        again.IsSuccess && !again.Diagnostics.Any(d => d.Code.Value == "geometry.conversion-inexact");

    /// <summary>
    /// Whether a sweep surely doesn't run through itself: every place of the profile is nearer the path than its tightest bend's radius, and than half
    /// the way to any other part of the path. Only where the profile stays square to the path all along, as only then does it keep to such a tube;
    /// of any other it isn't known, and false.
    /// </summary>
    public static bool Clears(Sketch profile, Wire path, Vector3D? up)
    {
        // Along one smooth curve; round a corner between two, how the profile turns is another matter.
        if (path.Edges().Count != 1)
        {
            return false;
        }

        var (at, along) = Places(path);
        var places = at.Length - 1;

        // Square to the path at its start, and carried so: with the least twist always, facing a way where the path climbs along it evenly.
        var start = at[0].DistanceTo(path.PositionAt(0)) <= 1e-6 ? 0 : places;
        if (profile.Faces().Any(f => System.Math.Abs(Unit(f.NormalAt()).Dot(along[start])) < 1 - 1e-9 || System.Math.Abs((f.Center() - at[start]).Dot(along[start])) > 1e-6) ||
            up is { } faced && along.Any(t => System.Math.Abs((t - along[0]).Dot(faced)) > 1e-6 * faced.Magnitude))
        {
            return false;
        }

        // The profile's reach, by places close along its outline, and as far again as may lie between two of them.
        var reach = 0.0;
        foreach (var side in profile.Edges())
        {
            reach = System.Math.Max(reach, Enumerable.Range(0, 65).Max(i => side.PositionAt(i / 64.0).DistanceTo(at[start])) + side.Length / 128);
        }

        // And the path's bends and how near it comes to itself, each a little worse than measured, for what lies between the places.
        double[] steps = [.. at.Zip(at.Skip(1), (from, to) => from.DistanceTo(to))];
        var step = steps.Max() * 1.02;
        var bend = Enumerable.Range(0, places).Max(i => (along[i + 1] - along[i]).Magnitude / steps[i]) * 1.02;
        if (reach * bend >= 1 || along.Any(t => double.IsNaN(t.X))) // the second where the curve stops on its way, as at a cusp, and goes no way there
        {
            return false;
        }

        // Nearer along the path than half a turn of its tightest bend, it can't come back to itself.
        var apart = bend < 1e-9 ? double.PositiveInfinity : System.Math.PI / bend;
        var far = new double[places + 1];
        for (var i = 0; i < places; i++)
        {
            far[i + 1] = far[i] + steps[i];
        }

        var closed = at[0].DistanceTo(at[places]) < 1e-4;
        if (closed && along[0].Dot(along[places]) < 1 - 1e-9)
        {
            return false; // a corner where it closes
        }

        // Where two parts of the path are nearest, what lies between them is square to both, so the places by them are further apart than they are by no
        // more than a step to the side, and what the path bends within one.
        var clear = 2 * reach + bend * step * step;
        for (var i = 0; i <= places; i++)
        {
            for (var j = i + 1; j <= places; j++)
            {
                if (far[j] - far[i] >= apart && (!closed || far[places] - (far[j] - far[i]) >= apart) && at[i].DistanceTo(at[j]) <= System.Math.Sqrt(clear * clear + step * step))
                {
                    return false;
                }
            }
        }

        return true;
    }
    // </exported>
}
