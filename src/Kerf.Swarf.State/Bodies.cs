using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Scene;

namespace Kerf.Swarf.State;

/// <summary>
/// A body hidden in the view: the view's item it is in, its number among that item's solids (Kerf's order), and how many
/// solids the item had when it was hidden. It applies only while the item has that many: Kerf doesn't say which solid
/// of a new result became which, so with another count the number may mean another body, and it is shown again, saying so.
/// </summary>
public readonly record struct HiddenBody(string Item, int Solid, int Of);

/// <summary>
/// One body drawn solid in the view: a solid of the shape shown (a part of several solids has a body for each), or of
/// one of the shapes shown together. <paramref name="Colour"/> is its place in the palette, counted over every body
/// shown in order, so a body keeps its colour from one evaluation to the next while the bodies before it stay as they
/// are; -1 when it is the only one, which is drawn in the view's plain colour, as the view always was.
/// </summary>
public sealed record Body(string Item, NodeId? Node, int Solid, int Of, string Name, int Colour, bool Hidden)
{
    public HiddenBody Key => new(Item, Solid, Of);
}

/// <summary>The bodies drawn solid, and what was hidden that can no longer be told (said, never quietly dropped).</summary>
public sealed record BodyList(IReadOnlyList<Body> Bodies, IReadOnlyList<string> Lost)
{
    public static BodyList None { get; } = new([], []);

    /// <summary>Whether there are several bodies, so they are coloured and listed with an eye each.</summary>
    public bool Several => Bodies.Count > 1;
}

/// <summary>
/// The bodies the view draws solid and the maker can hide one by one (the roadmap's "Measure and context": a colour and
/// an eye for each body). Hiding is the view's alone: no result, file, export or measurement changes; a hidden body
/// isn't drawn and can't be picked, and its picks are let go of when it is hidden.
/// </summary>
public static class Bodies
{
    /// <summary>The shapes drawn solid for what's shown, each with the item id the view gives it.</summary>
    public static IReadOnlyList<ShownItem> Drawn(Shown? shown) =>
        shown is null ? [] : shown.IsWhole ? shown.Items : [new ShownItem(shown.Node.Value, shown.Node, shown.Shape)];

    /// <summary>The bodies drawn solid for a state, in order: each shape's solids in Kerf's order.</summary>
    public static BodyList Of(AppState s, Shown? shown)
    {
        var drawn = Drawn(shown);
        var bodies = new List<Body>();
        var lost = new List<string>();
        foreach (var item in drawn)
        {
            var count = BodyMap.CountOf(item.Shape);
            var label = item.Node is { } node && s.Graph.Find(node) is not null ? Telling.Name(s.Graph, node) : item.Id;
            for (var i = 0; i < count; i++)
            {
                var name = count == 1 ? label : $"{label}, body {i + 1} of {count}";
                bodies.Add(new Body(item.Id, item.Node, i, count, name, bodies.Count, s.View.HiddenBodies.Contains(new HiddenBody(item.Id, i, count))));
            }

            var stale = s.View.HiddenBodies.Count(h => h.Item == item.Id && h.Of != count);
            if (stale > 0)
            {
                lost.Add($"{(stale == 1 ? "a body" : $"{stale} bodies")} hidden in {label} {(stale == 1 ? "is" : "are")} shown again: it has {count} " +
                         $"bod{(count == 1 ? "y" : "ies")} now, so which was hidden can't be told (Show all forgets it)");
            }
        }

        if (bodies.Count == 1)
        {
            bodies[0] = bodies[0] with { Colour = -1 };
        }

        return new BodyList(bodies, lost);
    }

    /// <summary>
    /// Shows or hides one body in the view. Hiding lets go of the picks on it, as what isn't drawn can't be picked, and
    /// forgets what was hidden in its item when it had another count of bodies. Never an edit: not undone, not saved.
    /// </summary>
    public static AppState Show(AppState s, Body body, bool shown)
    {
        var hidden = new HashSet<HiddenBody>(s.View.HiddenBodies.Where(h => h.Item != body.Item || h.Of == body.Of));
        var changed = shown ? hidden.Remove(body.Key) : hidden.Add(body.Key);
        if (!changed && hidden.Count == s.View.HiddenBodies.Count)
        {
            return s;
        }

        var picked = s.Picked;
        if (!shown && Drawn(Shown.For(s)).FirstOrDefault(i => i.Id == body.Item) is { } item)
        {
            var map = BodyMap.Of(item.Shape);
            picked = s.Picked.Where(p => p.Item != body.Item || map.Of(p.Kind, p.Index) != body.Solid).ToHashSet();
        }

        var next = Commands.View(s, v => v with { HiddenBodies = hidden });
        return picked.Count == s.Picked.Count ? next : Commands.Pick(next, picked);
    }
}
