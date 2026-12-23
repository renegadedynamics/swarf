using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Scene;
using Kerf.Topology;

namespace Kerf.Swarf.State;

/// <summary>
/// A body hidden in the view, remembered by what it is, never by where it comes in Kerf's list of a result's solids (an
/// edit, a swap or a reload can change that order): the view's item it is in, the solid itself, and its fingerprint. It
/// is known again in a new result as the very same solid (the result unchanged), or else as the one solid of the item
/// whose fingerprint matches; where none does (it moved or changed shape) or several do (alike in every way), it is shown
/// again and that is said, never another body hidden in its place.
/// </summary>
public sealed record HiddenBody(string Item, Shape Solid, BodyPrint Print)
{
    /// <summary>Whether it was all there is of a part of an assembly: then it is that part, wherever it is put and however its shape
    /// changes, while the part has one body.</summary>
    public bool WholePart { get; init; }
}

/// <summary>
/// One body drawn solid in the view: a solid of the shape shown (a part of several solids has a body for each, in Kerf's
/// order, <paramref name="Index"/>), or of one of the shapes shown together. <paramref name="Colour"/> is its place in the
/// palette: kept from the bodies shown before where it is known again (as a hidden body is), else its place among those
/// shown, or the nearest free; -1 when it is the only one, drawn in the view's plain colour, as the view always was.
/// </summary>
public sealed record Body(string Item, NodeId? Node, int Index, int Of, Shape Solid, BodyPrint Print, string Name, int Colour, bool Hidden)
{
    /// <summary>What it is remembered by, hidden. A part of an assembly is remembered by its shape as it was drawn, not where the
    /// part puts it, so a part moved stays hidden.</summary>
    public HiddenBody Key => new(Item, Drawn?.Solid ?? Solid, Drawn?.Print ?? Print) { WholePart = Drawn is not null && Of == 1 };

    /// <summary>The same solid of an assembly's part as its shape was drawn; null for any other body.</summary>
    public (Shape Solid, BodyPrint Print)? Drawn { get; init; }

    /// <summary>A colour of its own, <c>#rrggbb</c>, in place of the palette's: a part of an assembly with a colour chosen.</summary>
    public string? Own { get; init; }
}

/// <summary>The bodies drawn solid; what was hidden that can't be known again, in words; and those hidden entries to let
/// go of (they no longer stand for a body drawn), which the view does once the state is settled.</summary>
public sealed record BodyList(IReadOnlyList<Body> Bodies, IReadOnlyList<string> Lost, IReadOnlyList<HiddenBody> Forget)
{
    public static BodyList None { get; } = new([], [], []);

    /// <summary>Whether there are several bodies, so they are coloured and listed with an eye each.</summary>
    public bool Several => Bodies.Count > 1;
}

/// <summary>
/// The bodies the view draws solid and the maker can hide one by one (the roadmap's "Measure and context": a colour and
/// an eye for each body). Hiding is the view's alone: no result, file or measurement changes, and an export leaves the body out, said (C27); a hidden body
/// isn't drawn and can't be picked, and its picks are let go of when it is hidden.
/// </summary>
public static class Bodies
{
    /// <summary>The shapes drawn solid for what's shown, each with the item id the view gives it.</summary>
    public static IReadOnlyList<ShownItem> Drawn(Shown? shown) =>
        shown is null ? [] : shown.IsWhole ? shown.Items : [new ShownItem(shown.Node.Value, shown.Node, shown.Shape) { Part = shown.Placed }];

    /// <summary>The bodies a hidden one is looked for among: an item's own, or those of an assembly's part as its shape was drawn, in
    /// the same order (a shape put somewhere else keeps the order of its solids).</summary>
    public static BodyMap Remembered(ShownItem item, BodyMap map) => item.Part is { } part ? BodyMap.Of(Shown.ShapeOf(part.Placed.Shape)!) : map;

    /// <summary>
    /// Which body of an item's map a hidden one is: the very same solid where the result is the one it was hidden in;
    /// else the one solid whose fingerprint matches. Null where none matches or several do; with how many matched.
    /// </summary>
    public static (int? Index, int Candidates) Match(HiddenBody hidden, BodyMap map)
    {
        for (var i = 0; i < map.Count; i++)
        {
            if (ShapeComparer.Same.Equals(map.Solids[i], hidden.Solid))
            {
                return (i, 1);
            }
        }

        if (hidden.WholePart && map.Count == 1)
        {
            return (0, 1);
        }

        var alike = Enumerable.Range(0, map.Count).Where(i => map.Prints[i].Matches(hidden.Print)).ToList();
        return (alike.Count == 1 ? alike[0] : null, alike.Count);
    }

    /// <summary>
    /// The bodies drawn solid for a state, in order: each shape's solids in Kerf's order. <paramref name="before"/> is the
    /// list the view showed last, whose colours carry over to the bodies known again in it.
    /// </summary>
    public static BodyList Of(AppState s, Shown? shown, BodyList? before = null) =>
        Of(s, [.. Drawn(shown).Select(i => (i, BodyMap.Of(i.Shape)))], before);

    /// <summary>
    /// As <see cref="Of(AppState, Shown?, BodyList?)"/>, for shapes whose maps are worked out already (off the UI thread):
    /// the rest of the model's, so a body ghosted has the colour it has solid, known again by the same rule.
    /// </summary>
    public static BodyList Of(AppState s, IReadOnlyList<(ShownItem Item, BodyMap Map)> mapped, BodyList? before)
    {
        var drawn = mapped.Select(m => m.Item).ToList();
        var bodies = new List<Body>();
        var lost = new List<string>();
        var forget = new List<HiddenBody>();
        foreach (var (item, map) in mapped)
        {
            var label = item.Part?.Name ?? (item.Node is { } node && s.Graph.Find(node) is not null ? Telling.Name(s.Graph, node) : item.Id);
            var remembered = Remembered(item, map);
            var hidden = new HashSet<int>();
            foreach (var h in s.View.HiddenBodies.Where(h => h.Item == item.Id))
            {
                var (index, candidates) = Match(h, remembered);
                if (index is { } i)
                {
                    hidden.Add(i);
                    continue;
                }

                lost.Add(candidates == 0
                    ? $"a body hidden in {label} is shown again: no body of {label} is that one now (it moved or changed shape)"
                    : $"a body hidden in {label} is shown again: {candidates} bodies of {label} are alike, so which was hidden can't be told");
                forget.Add(h);
            }

            var named = item.Part is not null ? Core.Export.ShapeExport.FileNames(item.Part.Placed.Shape, Shown.ShapeOf(item.Part.Placed.Shape)!) : item.Node is { } of ? Core.Export.ShapeExport.FileNames(s.ResultOf(of), item.Shape) : [];
            for (var i = 0; i < map.Count; i++)
            {
                // As a 3MF names it too; with the name its file gives it, where it was imported (C17).
                var name = Core.Export.ShapeExport.BodyName(label, i, map.Count, named.Count == map.Count ? named[i] : null);
                bodies.Add(new Body(item.Id, item.Node, i, map.Count, map.Solids[i], map.Prints[i], name, item.Part?.Kind ?? -1, hidden.Contains(i))
                {
                    Drawn = item.Part is null ? null : (remembered.Solids[i], remembered.Prints[i]), Own = item.Part?.Placed.Colour,
                });
            }
        }

        // Hidden entries for no item drawn now: let go of (the view does so only once the state is settled, so a node
        // still being worked out doesn't lose what was hidden in it).
        forget.AddRange(s.View.HiddenBodies.Where(h => drawn.All(i => i.Id != h.Item)));

        Colour(bodies, before);
        return new BodyList(bodies, lost, forget);
    }

    /// <summary>
    /// The bodies' colours: each known again among those shown before keeps its colour (a lone body's plain colour is the
    /// palette's first); each new one takes its own place in the list, unless that's taken, then the first free.
    /// </summary>
    private static void Colour(List<Body> bodies, BodyList? before)
    {
        if (bodies.Count == 1)
        {
            return; // the plain colour, as the view always was; a part of an assembly, the colour it has among the others
        }

        // An assembly's part has its kind's colour whatever is beside it, so parts of one shape have one colour, in the view and in
        // every file; anything beside them takes the colours left.
        var colours = bodies.Select(b => b.Drawn is null ? (int?)null : b.Colour).ToArray();
        var taken = colours.OfType<int>().ToHashSet();
        if (before is not null)
        {
            for (var i = 0; i < bodies.Count; i++)
            {
                var b = bodies[i];
                if (colours[i] is not null)
                {
                    continue;
                }

                var was = before.Bodies.Where(p => p.Item == b.Item).ToList();
                var same = was.FirstOrDefault(p => ShapeComparer.Same.Equals(p.Solid, b.Solid));
                var alike = was.Where(p => p.Print.Matches(b.Print)).ToList();
                var known = same ?? (alike.Count == 1 && bodies.Count(o => o.Item == b.Item && o.Print.Matches(b.Print)) == 1 ? alike[0] : null);
                if (known is not null && taken.Add(Math.Max(0, known.Colour)))
                {
                    colours[i] = Math.Max(0, known.Colour);
                }
            }
        }

        for (var i = 0; i < bodies.Count; i++)
        {
            if (colours[i] is null)
            {
                var c = taken.Contains(i) ? Enumerable.Range(0, int.MaxValue).First(n => !taken.Contains(n)) : i;
                taken.Add(c);
                colours[i] = c;
            }

            bodies[i] = bodies[i] with { Colour = colours[i]!.Value };
        }
    }

    /// <summary>
    /// Shows or hides one body in the view. Hiding lets go of the picks on it, as what isn't drawn can't be picked. Never
    /// an edit: not undone, not saved.
    /// </summary>
    public static AppState Show(AppState s, Body body, bool shown)
    {
        var item = Drawn(Shown.For(s)).FirstOrDefault(i => i.Id == body.Item);
        var map = item is null ? null : BodyMap.Of(item.Shape);
        bool Same(HiddenBody h) => h.Item == body.Item && (map is null ? ShapeComparer.Same.Equals(h.Solid, body.Key.Solid) : Match(h, Remembered(item!, map)).Index == body.Index);
        var hidden = s.View.HiddenBodies.Where(h => !Same(h)).ToList();
        if (!shown)
        {
            hidden.Add(body.Key);
        }

        if (hidden.Count == s.View.HiddenBodies.Count && hidden.SequenceEqual(s.View.HiddenBodies))
        {
            return s;
        }

        var picked = s.Picked;
        if (!shown && map is not null)
        {
            picked = s.Picked.Where(p => p.Item != body.Item || map.Of(p.Kind, p.Index) != body.Index).ToHashSet();
        }

        var next = Commands.View(s, v => v with { HiddenBodies = hidden });
        return picked.Count == s.Picked.Count ? next : Commands.Pick(next, picked);
    }

    /// <summary>The bodies of <paramref name="list"/> that picked faces, edges and vertices are on, each once, ordered by
    /// item and body: a pick on no body drawn solid (a sketch's line, a ghost) is on none.</summary>
    public static IReadOnlyList<Body> Under(AppState s, BodyList list, IEnumerable<ElementRef> picks)
    {
        var drawn = Drawn(Shown.For(s));
        var found = new List<Body>();
        foreach (var pick in picks)
        {
            if (drawn.FirstOrDefault(i => i.Id == pick.Item) is not { } item)
            {
                continue;
            }

            var index = BodyMap.Of(item.Shape).Of(pick.Kind, pick.Index);
            if (list.Bodies.FirstOrDefault(b => b.Item == pick.Item && b.Index == index) is { } body && !found.Contains(body))
            {
                found.Add(body);
            }
        }

        // In the list's order, never the order of a set of picks, which isn't the same from run to run.
        return [.. list.Bodies.Where(found.Contains)];
    }

    /// <summary>Lets go of hidden entries that no longer stand for a body drawn (<see cref="BodyList.Forget"/>).</summary>
    public static AppState Forget(AppState s, IReadOnlyCollection<HiddenBody> entries) =>
        entries.Count == 0 ? s : Commands.View(s, v => v with { HiddenBodies = [.. v.HiddenBodies.Where(h => !entries.Contains(h))] });
}
