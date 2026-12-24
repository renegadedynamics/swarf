using System.Numerics;

namespace Kerf.Swarf.Scene;

/// <summary>How a part goes out from the one that holds it, in an exploded view (<see cref="Exploding.Along"/>).</summary>
public enum Goes
{
    /// <summary>Along the line, the way it points.</summary>
    ThatWay,

    /// <summary>Along the line the way it points, off a face; but a part whose middle is at the joint is on neither side of it, so as <see cref="EitherWay"/>.</summary>
    OffAFace,

    /// <summary>Along the line, to the side its middle is on of the part that holds it; the way the line points where it is on neither.</summary>
    EitherWay,

    /// <summary>From the joint towards its own middle: about a ball there is no line.</summary>
    FromThePoint,
}

/// <summary>What holds a part of an assembly, for an exploded view.</summary>
/// <param name="By">The item it is held to.</param>
/// <param name="Goes">Which way it goes out.</param>
/// <param name="Way">The joint's line, a unit vector, pointing the way the held part goes by the joint's own positive.</param>
/// <param name="At">Where the joint is.</param>
public sealed record Hold(string By, Goes Goes, Vector3 Way, Vector3 At);

public static partial class Exploding
{
    // Between parts drawn apart, as a share of the largest part's size.
    private const float Gap = 0.15f;

    /// <summary>
    /// An assembly's offsets, from together (0) to apart (1) (C35): each part out from the one that holds it along the joint between them,
    /// taking with it whatever hangs from it, just as far as it takes to be clear of everything drawn already, and a gap. So the ones on one line keep their
    /// order along it and none lands on another. A part no joint holds goes straight away from the still one, the same way.
    /// Clear by the parts' boxes, so a part inside another comes right out of it.
    /// </summary>
    /// <param name="bodies">The parts drawn, a hidden one among them: what hangs from it still goes with it.</param>
    /// <param name="amount">From 0 to 1; every part's way is walked evenly.</param>
    /// <param name="holds">What holds each part, by item; a part not here is held by nothing.</param>
    /// <param name="still">The grounded part, which stays; null where none is, when the one nearest the middle does.</param>
    /// <param name="within">For bodies that are one part together, as an assembly inside another is, what that part is called in <paramref name="holds"/>: they go
    /// out as one thing. A body not here is a part of its own.</param>
    public static IReadOnlyDictionary<string, Vector3> Along(IReadOnlyList<SceneItem> bodies, float amount, IReadOnlyDictionary<string, Hold> holds, string? still, IReadOnlyDictionary<string, string>? within = null)
    {
        amount = Math.Clamp(amount, 0, 1);
        var drawn = bodies.Where(b => !b.Bounds.IsEmpty).ToLookup(b => within?.GetValueOrDefault(b.Id) ?? b.Id, StringComparer.Ordinal);
        var parts = drawn.Select(g => (Id: g.Key, Bounds: g.Aggregate(Bounds.Empty, (all, b) => all.Union(b.Bounds)))).ToList();
        if (parts.Count < 2 || !(amount > 0))
        {
            return new Dictionary<string, Vector3>(StringComparer.Ordinal);
        }

        var numbers = parts.Select((p, i) => (p.Id, i)).ToDictionary(p => p.Id, p => p.i, StringComparer.Ordinal);
        var box = parts.Select(p => p.Bounds).ToArray();
        var gap = Gap * box.Max(b => b.Diagonal);
        var by = parts.Select(p => holds.GetValueOrDefault(p.Id) is { } h && numbers.TryGetValue(h.By, out var on) && h.By != p.Id ? on : -1).ToArray();
        var held = Enumerable.Range(0, parts.Count).ToLookup(i => by[i]);

        // Every part after the one that holds it, from those nothing holds. The joints make a tree, so all are reached.
        List<int> order = [.. held[-1]];
        for (var i = 0; i < order.Count; i++)
        {
            order.AddRange(held[order[i]]);
        }

        if (held[-1].FirstOrDefault(-1) < 0)
        {
            return new Dictionary<string, Vector3>(StringComparer.Ordinal);
        }

        var middle = box.Aggregate(Bounds.Empty, (all, b) => all.Union(b)).Centre;
        var root = still is not null && numbers.TryGetValue(still, out var grounded) && by[grounded] < 0 ? grounded : held[-1].MinBy(i => Vector3.Distance(box[i].Centre, middle));

        // From the far ends of the tree in: what hangs from a part is laid out about it first, and then goes as one.
        var about = new List<(int Part, Vector3 By)>[parts.Count];
        foreach (var part in Enumerable.Reverse(order).Where(i => i != root).Append(root))
        {
            about[part] = [(part, Vector3.Zero)];
            Out(part, held[part].Select(i => (i, WayOut(box[i], box[part], holds[parts[i].Id]))));
            if (part == root)
            {
                Out(root, held[-1].Where(i => i != root).Select(i => (i, Unit(box[i].Centre - box[root].Centre, Near(box[i], box[root])) ?? Vector3.UnitZ)));
            }
        }

        return about[root].SelectMany(p => drawn[parts[p.Part].Id].Select(b => (b.Id, By: p.By * amount))).ToDictionary(p => p.Id, p => p.By, StringComparer.Ordinal);

        // Moves each of these, with what hangs from it, out from a part along its way, the nearest first.
        void Out(int from, IEnumerable<(int Part, Vector3 Way)> going)
        {
            var gone = new List<(int Part, Vector3 Way, float Far)>();
            foreach (var (part, way) in going.OrderBy(g => Vector3.Dot(box[g.Part].Centre - box[from].Centre, g.Way)))
            {
                // Never less far than one nearer in on the same line: it would be passed.
                var least = gone.Where(g => Vector3.Dot(g.Way, way) > 0.999f && Meets(box[part], way, box[g.Part], 0) is not null).Select(g => g.Far).Append(gap).Max();
                // Right past the part that holds it, where it lies against it: a lid slid a little along its hinge looks askew, not apart.
                if (Meets(box[part], way, box[from], gap, gap) is { } beside && beside.From < least)
                {
                    least = MathF.Max(least, beside.To);
                }

                var far = Clear(about[part], way, about[from], least);
                about[from].AddRange(about[part].Select(p => (p.Part, p.By + way * far)));
                gone.Add((part, way, far));
            }
        }

        // The least a layout goes along a way, from a least of its own, to be clear of what is there.
        float Clear(List<(int Part, Vector3 By)> going, Vector3 way, List<(int Part, Vector3 By)> there, float least)
        {
            var far = least;
            foreach (var (from, to) in going.SelectMany(g => there.Select(t => Meets(box[g.Part].Moved(g.By), way, box[t.Part].Moved(t.By), gap))).OfType<(float From, float To)>().OrderBy(m => m.From))
            {
                if (from >= far)
                {
                    break;
                }

                far = MathF.Max(far, to);
            }

            return far;
        }
    }

    private static float Near(Bounds a, Bounds b) => 0.01f * MathF.Min(a.Diagonal, b.Diagonal);

    private static Vector3? Unit(Vector3 v, float near) => v.Length() > near ? Vector3.Normalize(v) : null;

    private static Vector3 WayOut(Bounds part, Bounds from, Hold hold)
    {
        var near = Near(part, from);
        if (hold.Goes == Goes.FromThePoint)
        {
            return Unit(part.Centre - hold.At, near) ?? Unit(part.Centre - from.Centre, near) ?? hold.Way;
        }

        if (hold.Goes == Goes.ThatWay || hold.Goes == Goes.OffAFace && MathF.Abs(Vector3.Dot(part.Centre - hold.At, hold.Way)) > near)
        {
            return hold.Way;
        }

        return Vector3.Dot(part.Centre - from.Centre, hold.Way) < -near ? -hold.Way : hold.Way;
    }

    /// <summary>Between how far and how far along a way a box meets one that stands still, with a gap before and after; null where it passes it by.
    /// Sides that only touch don't meet, so two bolts side by side go out level; but within <paramref name="beside"/> of it they do.</summary>
    private static (float From, float To)? Meets(Bounds going, Vector3 way, Bounds there, float gap, float beside = 0)
    {
        there = there.Inflated(beside);
        var touching = 1e-3f * MathF.Max(going.Diagonal, there.Diagonal);
        var (from, to) = (float.NegativeInfinity, float.PositiveInfinity);
        for (var k = 0; k < 3; k++)
        {
            var (low, high) = (there.Min[k] - going.Max[k], there.Max[k] - going.Min[k]);
            if (MathF.Abs(way[k]) < 1e-4f)
            {
                if (low > -touching || high < touching)
                {
                    return null;
                }

                continue;
            }

            var (one, two) = (low / way[k], high / way[k]);
            (from, to) = (MathF.Max(from, MathF.Min(one, two)), MathF.Min(to, MathF.Max(one, two)));
        }

        return to - from > touching ? (from - gap + beside, to + gap - beside) : null;
    }
}
