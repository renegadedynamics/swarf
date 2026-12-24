using System.Numerics;
using Kerf.Geometry;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Topology;

namespace Kerf.Swarf.State;

/// <summary>
/// How an assembly is drawn exploded (C35): which part stays still, and what holds each of the others, by the view's items. Read from what
/// the assembly gives and never written to it, so nothing saved, exported or measured knows of it.
/// </summary>
/// <param name="Still">The grounded part's item; null where none is grounded.</param>
/// <param name="Holds">What holds each part that a joint does.</param>
public sealed record AssemblyExploded(string? Still, IReadOnlyDictionary<string, Hold> Holds)
{
    /// <summary>For a node that gives an assembly, itself or as a group's shape; null for any other.</summary>
    public static AssemblyExploded? Of(AppState s, NodeId id)
    {
        if (Exports.Assembled(s, id) is not { } assembly || Shown.WholeOf(s, id) is not { } whole)
        {
            return null;
        }

        var items = whole.Items.Where(i => i.Part is not null).ToDictionary(i => i.Part!.Node, i => i.Id);
        var holds = new Dictionary<string, Hold>(StringComparer.Ordinal);
        var joints = assembly.Joints.Select(j => j.Joint).Where(j => j is { Move.Part: not null, Against.Part: not null }).ToList();
        var ends = joints.SelectMany(j => new[] { (On: j.Move.Part!.Value, Joint: j), (On: j.Against.Part!.Value, Joint: j) }).ToLookup(e => e.On, e => e.Joint);
        // Out from the parts that are fixed, as the joints place them (Joints.Places): whichever end is reached first holds the other.
        var reached = assembly.Parts.Where(p => !p.Placed.ByJoints).Select(p => p.Node).ToList();
        var seen = reached.ToHashSet();
        for (var i = 0; i < reached.Count; i++)
        {
            foreach (var joint in ends[reached[i]])
            {
                var moves = joint.Against.Part == reached[i];
                var next = moves ? joint.Move.Part!.Value : joint.Against.Part!.Value;
                if (seen.Add(next))
                {
                    reached.Add(next);
                    if (items.TryGetValue(next, out var item) && items.TryGetValue(reached[i], out var by))
                    {
                        holds[item] = HoldOf(joint, by, moves);
                    }
                }
            }
        }

        return new(assembly.Grounded is { } grounded ? items.GetValueOrDefault(grounded) : null, holds);
    }

    // The joint's values are of the part that moves (C35), so where that is the one reached first the other goes the opposite way.
    private static Hold HoldOf(JointValue joint, string by, bool moves)
    {
        static Vector3 V(Direction3D d) => new((float)d.X, (float)d.Y, (float)d.Z);
        var frame = (joint.Against.Place * Placement.FromFrame(joint.Held)).Frame;
        var way = Vector3.Normalize(V(frame.ZDirection));
        var goes = joint.Type == Joints.Ball ? Goes.FromThePoint : Vector3.Dot(V(joint.Move.Shown.ZDirection), way) < 0 ? Goes.OffAFace : Goes.EitherWay;
        // A slide with limits says itself which way it opens: a drawer comes out of the front, however far back in its box it is.
        if (joint.Figures.FirstOrDefault(f => f.Input == "along") is { } slide && (slide.Least is not null || slide.Most is not null))
        {
            var (up, down) = (slide.Most ?? double.PositiveInfinity, -(slide.Least ?? double.NegativeInfinity));
            if (up != down)
            {
                (goes, way) = (Goes.ThatWay, up > down ? way : -way);
            }
        }

        return new(by, goes, moves ? way : -way, new((float)frame.Origin.X, (float)frame.Origin.Y, (float)frame.Origin.Z));
    }

    // By what it says, so an assembly worked out again to the same is not a change.
    public bool Equals(AssemblyExploded? other) =>
        other is not null && Still == other.Still && Holds.Count == other.Holds.Count && Holds.All(h => other.Holds.TryGetValue(h.Key, out var hold) && hold == h.Value);

    public override int GetHashCode() => HashCode.Combine(Still, Holds.Count);
}
