// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), where a step in it needs the plane of a sketch that only the running code can tell.

using System.Collections.Immutable;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The plane a sketch is on. In the graph a sketch's value holds it (<see cref="Values.SketchValue.Frame"/>), so it goes
/// wherever the sketch does: out of an If, into a function, through a loop. Exported code is written with the plane itself where
/// the export can follow the sketch to it. Where it can't, the plane is kept beside each sketch and curve as it is made, by the
/// same rule, and whatever needs it asks the one it was given.
/// </summary>
public static class SketchPlanes
{
    // <exported>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, System.Tuple<Frame3D>> Planes = new();

    /// <summary>A sketch, or a curve taken from one, and the plane it is on, where it is on one.</summary>
    public static T On<T>(T made, Frame3D? plane) where T : class
    {
        if (plane is { } on)
        {
            Planes.AddOrUpdate(made, System.Tuple.Create(on));
        }

        return made;
    }

    /// <summary>The plane a sketch or a curve is on, or the one the sketch is on that edges are picked of; null where none is known.</summary>
    public static Frame3D? Of(object? given) =>
        (given is System.ValueTuple<ModelShape, ShapeList<Edge>> picked ? picked.Item1 : given) is { } made && Planes.TryGetValue(made, out var on) ? on.Item1 : null;

    /// <summary>The same, moved as the sketch was.</summary>
    public static Frame3D? Moved(object? given, System.Func<Frame3D, Frame3D> by) => Of(given) is { } on ? by(on) : null;

    /// <summary>The first's plane, where all of them, and all that a list among them holds, are on it; else null.</summary>
    public static Frame3D? Shared(params object?[] given)
    {
        static System.Collections.Generic.IEnumerable<object?> Each(object? item) => item is ImmutableList<object> list ? list.SelectMany(Each) : [item];
        var planes = given.SelectMany(Each).Select(Of).ToList();
        if (planes.Count == 0 || planes[0] is not { } first)
        {
            return null;
        }

        var (n, o) = (first.ZDirection, first.Origin);
        return planes.All(p => p is { } other && System.Math.Abs(System.Math.Abs(n.X * other.ZDirection.X + n.Y * other.ZDirection.Y + n.Z * other.ZDirection.Z) - 1) < 1e-9 &&
                               System.Math.Abs((other.Origin.X - o.X) * n.X + (other.Origin.Y - o.Y) * n.Y + (other.Origin.Z - o.Z) * n.Z) < 1e-6) ? first : null;
    }
    // </exported>
}
