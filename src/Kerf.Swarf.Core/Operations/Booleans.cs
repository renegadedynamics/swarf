// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9) wherever it joins, cuts or intersects: so the node and the exported code check a Boolean by the
// very same code, refusing an empty result and warning of one that does nothing, with one code and the same words. It uses
// only Kerf and System, with names written in full where the exported file has no using for them.
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Swarf's checks of a join, a cut or an intersection (D13 of docs/format-4.md), of solids and of sketches: a result that
/// is empty is an error, never an empty shape passed on; one that changed nothing a maker would mean, or left pieces, is
/// said. The Boolean nodes and the features that combine with a target (BuiltIn) ask these for their words; the exported
/// code runs the Booleans themselves through <see cref="Join(Part, Part)"/> and its kin, which refuse and warn as the node
/// does (<see cref="Refused"/>, <see cref="Warnings"/>).
/// </summary>
public static class Booleans
{
    // <exported>
    /// <summary>The error of a cut that leaves nothing.</summary>
    public const string EmptyCut = "swarf.empty-cut";

    /// <summary>The error of an intersection of shapes that don't overlap (D13): never an empty shape passed on.</summary>
    public const string EmptyIntersection = "swarf.empty-intersection";

    /// <summary>The error of a join of two empty shapes.</summary>
    public const string EmptyJoin = "swarf.empty-join";

    /// <summary>What a check found: its code, its words, and what to try, as the node says them.</summary>
    public sealed record Finding(string Code, string Said, string? Try = null);

    public static bool Same(double a, double b) => System.Math.Abs(a - b) <= 1e-9 * System.Math.Max(1, System.Math.Abs(b));

    /// <summary>Whether a Boolean's solid is empty: no solids, or no volume.</summary>
    public static bool IsEmpty(Part part) => part.Solids().Count == 0 || Same(part.Volume, 0);

    /// <summary>What to try where a Boolean of a node's own does what a maker wouldn't mean: of its tool, or of a
    /// feature's target (<paramref name="made"/>: the extrusion, the mirror, the pattern).</summary>
    public static string Hint(string made) => made switch
    {
        "tool" => "Is the tool the right node, in the right place?",
        "pattern" or "mirror" => $"Is the target the right solid? It must be another solid, not the one the {made} copies (a new {made} node starts with that one, to join).",
        _ => "Is the target the right solid, and the distance the right way?",
    };

    /// <summary>The error of a Boolean, of solids or of sketches, whose result is empty: it says what didn't overlap, or
    /// what took everything away (D13).</summary>
    public static Finding Empty(string id, string toolName, string targetName, string hint) => id switch
    {
        "op.cut" => new(EmptyCut, $"Cutting the {toolName} from the {targetName} leaves nothing.", hint),
        "op.intersect" => new(EmptyIntersection, $"The {targetName} and the {toolName} don't overlap, so intersecting them leaves nothing.",
            hint + " An intersection keeps only where the two overlap."),
        _ => new(EmptyJoin, $"Joining the {toolName} to the {targetName} leaves nothing: both are empty.", hint),
    };

    /// <summary>The error of a join, a cut or an intersection whose size can't be right (C37; Kerf #242).</summary>
    public const string Wrong = "swarf.boolean-wrong";

    /// <summary>
    /// A join, a cut or an intersection of one solid with one other whose volume can't be right, or null: a check that
    /// stands in for one Kerf should make (C37), as Kerf may take a ball half sunk in a bar whole, the part outside the bar
    /// too, and call the result valid (Kerf #242). By arithmetic alone, so it can't find every wrong one: a join is no
    /// smaller than either and no larger than both, a cut takes no more than the tool, and what they share is no larger
    /// than either; and where all of one of them counts as inside the other, it doesn't reach past the other's box.
    /// </summary>
    public static Finding? Impossible(string id, Part before, Part tool, Part after, string toolName, string targetName)
    {
        // Solids of one part may overlap, and count twice until they are joined: nothing is sure of them.
        if (before.Solids().Count != 1 || tool.Solids().Count != 1)
        {
            return null;
        }

        var (a, b, c) = (before.Volume, tool.Volume, after.Volume);
        // What the two share, by what came out; each solid's own volume may be a little off, so only a clear difference counts.
        var shared = id switch { "op.join" => a + b - c, "op.cut" => a - c, _ => c };
        var unsure = 1e-4 * System.Math.Max(a, b);
        var least = System.Math.Min(a, b);
        if (shared < -unsure || shared > least + unsure || AllOf(tool, b, before, a) || AllOf(before, a, tool, b))
        {
            return new(Wrong, id switch
            {
                "op.join" => $"Joining the {toolName} to the {targetName} went wrong: the result is too small or too large to be the two of them together.",
                "op.cut" => $"Cutting the {toolName} from the {targetName} went wrong: what it took away can't be what the two of them share.",
                _ => $"Intersecting the {targetName} with the {toolName} went wrong: the result can't be what the two of them share.",
            }, $"This is a fault in Kerf, which builds Swarf's solids, not in your model. Turn the {toolName} a quarter turn about its own axis if that leaves it the same shape, or change its size or place a little.");
        }

        return null;

        // Whether all of one counts as shared, though it reaches past the other: past its box, by a tenth of its own size,
        // so that what is outside is far more than the volumes' own error.
        bool AllOf(Part one, double its, Part other, double others) =>
            System.Math.Abs(shared - its) <= 1e-6 * its && 1e-6 * its > 1e-9 * others && ReachesPast(one, other);
    }

    // Whether a tool that cut nothing may be in the target for all that: Kerf misses a hole whose side runs through a cone's
    // point, with nothing said (Kerf #233), so "doesn't touch" is said only of boxes clear of each other.
    private static bool MayMeet(Part? tool, Part target) => tool is null ||
        !Boxes.Enclosure(tool).TryGetQuietly(out var one) || !Boxes.Enclosure(target).TryGetQuietly(out var other) || one.IsEmpty || other.IsEmpty ||
        one.Minimum.X < other.Maximum.X - Beside && other.Minimum.X < one.Maximum.X - Beside &&
        one.Minimum.Y < other.Maximum.Y - Beside && other.Minimum.Y < one.Maximum.Y - Beside &&
        one.Minimum.Z < other.Maximum.Z - Beside && other.Minimum.Z < one.Maximum.Z - Beside;

    // Boxes that hold a shape are a little larger than it: sides this near, in millimetres, only touch.
    private const double Beside = 1e-4;

    // What else to try where the two may meet, though nothing was cut.
    private const string Unseen = " If the view shows it going into the target, Kerf has missed the cut: change its size or place a little.";

    private static bool ReachesPast(Part one, Part other)
    {
        // The one's box must be tight, and known, not measured; the other's need only hold it.
        var tight = Boxes.Of(one);
        if (tight.IsMeasured || !tight.TryGetQuietly(out var its) || !Boxes.Enclosure(other).TryGetQuietly(out var holds) || its.IsEmpty || holds.IsEmpty)
        {
            return false;
        }

        var (from, to, low, high) = (its.Minimum, its.Maximum, holds.Minimum, holds.Maximum);
        return Past(from.X, to.X, low.X, high.X) || Past(from.Y, to.Y, low.Y, high.Y) || Past(from.Z, to.Z, low.Z, high.Z);

        static bool Past(double from, double to, double low, double high) => System.Math.Max(low - from, to - high) > 0.1 * (to - from);
    }

    /// <summary>
    /// What a combining step of solids that left something did that a maker wouldn't mean, said by its verb's code (the
    /// soak, 21 November 2026): a cut that removes nothing, a join that adds nothing, an intersection that keeps all of
    /// the target, a join of solids that don't touch, a cut or an intersection that leaves the target in pieces. Null for
    /// none. <paramref name="toolSolids"/> is the most solids any one tool had, and <paramref name="tool"/> the tool, where there is one.
    /// </summary>
    public static Finding? Warning(string id, Part target, int toolSolids, Part part, string toolName, string targetName, string hint, Part? tool = null)
    {
        var solids = part.Solids().Count;
        var had = target.Solids().Count;
        return id switch
        {
            "op.cut" when Same(part.Volume, target.Volume) =>
                MayMeet(tool, target)
                    ? new Finding("swarf.cut-nothing", $"Nothing was cut: Kerf found nothing of the {targetName} inside the {toolName}.", hint + Unseen)
                    : new Finding("swarf.cut-nothing", $"The {toolName} doesn't touch the {targetName}: nothing was cut.", hint),
            "op.join" when Same(part.Volume, target.Volume) && solids == had =>
                new Finding("swarf.join-nothing", $"The {toolName} lies wholly inside the {targetName}: joining it adds nothing.", hint),
            "op.intersect" when Same(part.Volume, target.Volume) =>
                new Finding("swarf.intersect-nothing", $"The {toolName} holds the whole {targetName}: intersecting them keeps all of the {targetName}, so nothing changes.", hint),
            "op.join" when solids > System.Math.Max(had, toolSolids) && solids > 1 =>
                new Finding("swarf.join-apart", $"The {toolName} doesn't touch the {targetName}: the result is {solids} separate solids.", hint),
            // A cut or an intersection that leaves the target in pieces (F10's review: a default Cylinder cut from a
            // default Box left 4 separate solids, without a word), as a join of solids that don't touch says so.
            "op.cut" or "op.intersect" when solids > had =>
                new Finding(id == "op.cut" ? "swarf.cut-apart" : "swarf.intersect-apart",
                    $"{(id == "op.cut" ? $"Cutting the {toolName} from" : $"Intersecting the {toolName} with")} the {targetName} leaves {solids} " +
                    $"separate solids, where the {targetName} was {(had == 1 ? "one" : $"{had}")}.",
                    $"If the {toolName} should make a hole or a notch, check its size and place: one that reaches right across the " +
                    $"{targetName} divides it. If the pieces are meant, nothing is wrong."),
            _ => null,
        };
    }

    /// <summary>
    /// What an item of a list of solid tools did that a maker wouldn't mean, by the codes the whole uses: a cut that
    /// removed nothing, a join that added nothing or touched nothing, an intersection that kept all of what was left
    /// (each a warning), or an intersection that left nothing (the error, naming the item, numbered from 0).
    /// </summary>
    public static (Finding Finding, bool Error)? Missed(string id, Part before, Part tool, Part after, int n, string hint)
    {
        var item = $"Item {n} of the tool (numbered from 0)";
        return id switch
        {
            "op.cut" when Same(after.Volume, before.Volume) => (MayMeet(tool, before)
                ? new Finding("swarf.cut-missed", $"{item} cut nothing: Kerf found nothing of what is left of the target inside it.", hint + Unseen)
                : new Finding("swarf.cut-missed", $"{item} cut nothing: it doesn't touch what is left of the target.", hint), false),
            "op.join" when after.Solids().Count >= before.Solids().Count + tool.Solids().Count && after.Solids().Count > 1 =>
                (new Finding("swarf.join-apart", $"{item} doesn't touch the target: the result is {after.Solids().Count} separate solids.", hint), false),
            "op.join" when Same(after.Volume, before.Volume) && after.Solids().Count == before.Solids().Count =>
                (new Finding("swarf.join-nothing", $"{item} adds nothing: it lies wholly inside the target and what is joined to it before it.", hint), false),
            "op.intersect" when IsEmpty(after) => (NoneLeft(n, hint), true),
            "op.intersect" when Same(after.Volume, before.Volume) =>
                (new Finding("swarf.intersect-nothing", $"{item} changes nothing: it holds all of what is left of the target.", hint), false),
            _ => null,
        };
    }

    // An item of a list intersected that leaves nothing: the error, naming it.
    public static Finding NoneLeft(int n, string hint) =>
        new(EmptyIntersection, $"Item {n} of the tool (numbered from 0) doesn't overlap the target, so intersecting them leaves nothing.",
            hint + " An intersection keeps only what is inside the target and every item of the tool.");

    /// <summary>A Boolean whose tool is an empty list: usually a loop that ran no passes or a list that made nothing.
    /// Joined or cut, the target comes back as it was, said (a warning); intersected, the target would come back whole
    /// too, as nothing limits it, which is never what an intersection is for: an error.</summary>
    public static (Finding Finding, bool Error) EmptyList(string id)
    {
        const string why = "The tool is an empty list";
        const string fill = "A loop that ran no passes, or a list whose items made nothing, gives an empty list: check its count, or what it holds.";
        return id switch
        {
            // Its code is the error of an intersection with nothing to keep, as swarf.intersect-nothing is the warning of
            // an intersection that changes nothing (the soak's review of the family, 21 November 2026).
            "op.intersect" => (new Finding(EmptyIntersection, $"{why}: there is nothing to intersect the target with.", fill), true),
            "op.cut" => (new Finding("swarf.cut-nothing", $"{why}: nothing was cut.", fill), false),
            _ => (new Finding("swarf.join-nothing", $"{why}: nothing was joined.", fill), false),
        };
    }

    // ----- As the exported code runs them: the Boolean, refusing where the node fails and keeping what it warns of.

    /// <summary>The tool joined to the target, as the Join node joins one solid to another; or what a feature made
    /// (<paramref name="made"/>: the extrusion, the mirror) joined to its target, as its node does.</summary>
    public static Part Join(Part target, Part tool, string made = "tool") => One("op.join", target, tool, made);

    /// <summary>The tool cut from the target, as the Cut node cuts it, or a feature from its target.</summary>
    public static Part Cut(Part target, Part tool, string made = "tool") => One("op.cut", target, tool, made);

    /// <summary>What the target and the tool share, as the Intersect node keeps it: none is refused.</summary>
    public static Part Intersect(Part target, Part tool, string made = "tool") => One("op.intersect", target, tool, made);

    // One solid combined with another, as the node combines them: an empty result refused, one that does nothing a maker
    // would mean kept as a warning. A list of tools goes by JoinEach and its kin, which check each item too.
    private static Part One(string id, Part target, Part tool, string made)
    {
        var hint = Hint(made);
        var part = Warned.Kept(id switch { "op.join" => target.Add(tool), "op.cut" => target.Subtract(tool), _ => target.Intersect(tool) }).Value;
        if (IsEmpty(part))
        {
            var empty = Empty(id, made, "target", hint);
            throw new Refused(empty.Code, empty.Said, empty.Try ?? "");
        }

        if (Impossible(id, target, tool, part, made, "target") is { } wrong)
        {
            throw new Refused(wrong.Code, wrong.Said, wrong.Try ?? "");
        }

        if (Warning(id, target, tool.Solids().Count, part, made, "target", hint, tool) is { } warning)
        {
            Warned.Add(warning.Code, warning.Said);
        }

        return part;
    }

    /// <summary>Each of a list of tools joined to the target in turn, as the Join node joins a list: each item checked,
    /// and an empty list said.</summary>
    public static Part JoinEach(Part target, System.Collections.Generic.IEnumerable<object> tools) => Combined("op.join", target, Tools(tools, "Join"), true, "tool");

    /// <summary>Each of a list of tools cut from the target in turn.</summary>
    public static Part CutEach(Part target, System.Collections.Generic.IEnumerable<object> tools) => Combined("op.cut", target, Tools(tools, "Cut"), true, "tool");

    /// <summary>What the target shares with every one of a list of tools: an empty list, or nothing left, refused.</summary>
    public static Part IntersectEach(Part target, System.Collections.Generic.IEnumerable<object> tools) => Combined("op.intersect", target, Tools(tools, "Intersect"), true, "tool");

    /// <summary>A Boolean whose target the code can't type before it runs (a solid or a sketch from a mixed list or a
    /// function): by what it is, as the node takes it, or refused as the node refuses it.</summary>
    public static object JoinAny(object target, object tool, string made = "tool") => Either("op.join", "Join", target, tool, made);

    /// <summary>A cut whose target the code can't type before it runs.</summary>
    public static object CutAny(object target, object tool, string made = "tool") => Either("op.cut", "Cut", target, tool, made);

    /// <summary>An intersection whose target the code can't type before it runs.</summary>
    public static object IntersectAny(object target, object tool, string made = "tool") => Either("op.intersect", "Intersect", target, tool, made);

    private static object Either(string id, string display, object target, object tool, string made) => target switch
    {
        Part part => Combined(id, part, Tools(tool, display), tool is not Part, made),
        Sketch sketch => SketchBooleans.Combined(id, sketch, Tools<Sketch>(tool, display), tool is not Sketch),
        _ => throw new Refused("swarf.wrong-argument", $"{display} takes two solids or two sketches, and the target is neither."),
    };

    private static System.Collections.Generic.List<Part> Tools(object tool, string display) => Tools<Part>(tool, display);

    // The tool, or a list's items, each of the target's kind, as the node takes them; anything else is refused, as the node
    // refuses it.
    public static System.Collections.Generic.List<T> Tools<T>(object tool, string display) where T : class
    {
        var kind = typeof(T) == typeof(Part) ? "solid" : "sketch";
        string Other(object? x) => x is Part ? "a solid" : x is Sketch ? "a sketch" : "neither";
        if (tool is T one)
        {
            return [one];
        }

        if (tool is not System.Collections.Generic.IEnumerable<object> items)
        {
            throw new Refused("swarf.wrong-argument", $"{display} takes two solids or two sketches: the target is a {kind}, and the tool is {Other(tool)}.");
        }

        return System.Linq.Enumerable.ToList(System.Linq.Enumerable.Select(items, (t, n) => t as T ??
            throw new Refused("swarf.wrong-argument", $"{display} takes two solids or two sketches: the target is a {kind}, and item {n} of the tool (numbered from 0) is {Other(t)}.")));
    }

    private static Part Combined(string id, Part target, System.Collections.Generic.List<Part> tools, bool listed, string made)
    {
        var hint = Hint(made);
        if (tools.Count == 0)
        {
            var (empty, error) = EmptyList(id);
            return error ? throw new Refused(empty.Code, empty.Said, empty.Try ?? "") : Said(empty, target);
        }

        var part = target;
        var most = 0;
        var said = new System.Collections.Generic.List<Finding>();
        for (var n = 0; n < tools.Count; n++)
        {
            var next = Warned.Kept(id switch { "op.join" => part.Add(tools[n]), "op.cut" => part.Subtract(tools[n]), _ => part.Intersect(tools[n]) }).Value;
            if (!IsEmpty(next) && Impossible(id, part, tools[n], next, listed ? $"tool's item {n} (numbered from 0)" : made, "target") is { } wrong)
            {
                throw new Refused(wrong.Code, wrong.Said, wrong.Try ?? "");
            }

            if (listed && Missed(id, part, tools[n], next, n, hint) is var (finding, error))
            {
                if (error)
                {
                    throw new Refused(finding.Code, finding.Said, finding.Try ?? "");
                }

                said.Add(finding);
            }

            most = System.Math.Max(most, tools[n].Solids().Count);
            part = next;
        }

        if (IsEmpty(part))
        {
            var empty = Empty(id, made, "target", hint);
            throw new Refused(empty.Code, empty.Said, empty.Try ?? "");
        }

        // A list's items are each said; the whole still says what the whole did, but not again that the tool missed.
        if (Warning(id, target, most, part, made, "target", hint, tools.Count == 1 ? tools[0] : null) is { } warning && !(listed && warning.Code is "swarf.cut-nothing" or "swarf.cut-missed" or
                "swarf.join-nothing" or "swarf.intersect-nothing" or "swarf.join-apart"))
        {
            said.Add(warning);
        }

        foreach (var finding in said)
        {
            Warned.Add(finding.Code, finding.Said);
        }

        return part;
    }

    private static Part Said(Finding finding, Part part)
    {
        Warned.Add(finding.Code, finding.Said);
        return part;
    }
    // </exported>
}
