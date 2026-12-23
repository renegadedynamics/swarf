using System.Numerics;

namespace Kerf.Swarf.Scene;

/// <summary>
/// An exploded view's offsets (docs/picking-and-seeing.md, part 3): how far each body is drawn from where it is, so
/// bodies shown together can be seen apart. Nothing in the model moves; the viewer draws and picks each body at its
/// offset (<see cref="SceneModel.OffsetOf"/>).
/// </summary>
public static class Exploding
{
    /// <summary>
    /// Each body's offset, from together (0) to apart (1). A body moves straight out from the middle of them all, along
    /// the line from that middle to its own, by up to the largest body's size at 1: bodies on one line from the middle
    /// move alike, so none passes another. A body at the middle moves up; several there (parts each modelled at the
    /// origin, say) spread round a ring instead, far enough at 1 that neighbours the largest body's size don't meet.
    /// <paramref name="still"/>, an assembly's grounded part, stays where it is, and the others move out from it by as much.
    /// </summary>
    public static IReadOnlyDictionary<string, Vector3> Offsets(IReadOnlyList<SceneItem> bodies, float amount, string? still)
    {
        var offsets = Offsets(bodies, amount);
        return still is null || !offsets.TryGetValue(still, out var by) ? offsets
            : bodies.ToDictionary(b => b.Id, b => offsets.GetValueOrDefault(b.Id) - by, StringComparer.Ordinal);
    }

    /// <inheritdoc cref="Offsets(IReadOnlyList{SceneItem}, float, string?)"/>
    public static IReadOnlyDictionary<string, Vector3> Offsets(IReadOnlyList<SceneItem> bodies, float amount)
    {
        var offsets = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        amount = Math.Clamp(amount, 0, 1);
        if (bodies.Count < 2 || amount == 0)
        {
            return offsets;
        }

        var all = Bounds.Empty;
        var size = 0f;
        foreach (var body in bodies)
        {
            all = all.Union(body.Bounds);
            size = MathF.Max(size, body.Bounds.Diagonal);
        }

        if (all.IsEmpty || size == 0)
        {
            return offsets;
        }

        var middle = all.Centre;
        var near = 1e-3f * MathF.Max(all.Diagonal, size);
        var atMiddle = bodies.Where(b => !b.Bounds.IsEmpty && Vector3.Distance(b.Bounds.Centre, middle) <= near).ToList();
        var distance = amount * size;
        foreach (var body in bodies.Where(b => !b.Bounds.IsEmpty).Except(atMiddle))
        {
            offsets[body.Id] = Vector3.Normalize(body.Bounds.Centre - middle) * distance;
        }

        if (atMiddle.Count == 1)
        {
            offsets[atMiddle[0].Id] = Vector3.UnitZ * distance;
        }
        else if (atMiddle.Count > 1)
        {
            // Round a ring in the XY plane, as parts laid out on a bench: the chord between neighbours at least the size.
            var radius = distance * MathF.Max(1, 0.6f / MathF.Sin(MathF.PI / atMiddle.Count));
            for (var k = 0; k < atMiddle.Count; k++)
            {
                var angle = 2 * MathF.PI * k / atMiddle.Count;
                offsets[atMiddle[k].Id] = new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0) * radius;
            }
        }

        return offsets;
    }
}
