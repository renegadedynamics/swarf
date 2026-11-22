// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9) wherever it joins, cuts or intersects: so the node and the exported code check a Boolean by the
// very same code, refusing an empty result and warning of one that does nothing, with one code and the same words. It uses
// only Kerf and System, with names written in full where the exported file has no using for them.
using Kerf.Modeling;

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

    private static bool Same(double a, double b) => System.Math.Abs(a - b) <= 1e-9 * System.Math.Max(1, System.Math.Abs(b));

    /// <summary>Whether a Boolean's solid is empty: no solids, or no volume.</summary>
    public static bool IsEmpty(Part part) => part.Solids().Count == 0 || Same(part.Volume, 0);

    /// <summary>Whether a Boolean's sketch is empty: no faces, or no area.</summary>
    public static bool IsEmpty(Sketch sketch) => sketch.Faces().Count == 0 || Same(sketch.Area, 0);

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

    /// <summary>
    /// What a combining step of solids that left something did that a maker wouldn't mean, said by its verb's code (the
    /// soak, 21 November 2026): a cut that removes nothing, a join that adds nothing, an intersection that keeps all of
    /// the target, a join of solids that don't touch, a cut or an intersection that leaves the target in pieces. Null for
    /// none. <paramref name="toolSolids"/> is the most solids any one tool had.
    /// </summary>
    public static Finding? Warning(string id, Part target, int toolSolids, Part part, string toolName, string targetName, string hint)
    {
        var solids = part.Solids().Count;
        var had = target.Solids().Count;
        return id switch
        {
            "op.cut" when Same(part.Volume, target.Volume) =>
                new Finding("swarf.cut-nothing", $"The {toolName} doesn't touch the {targetName}: nothing was cut.", hint),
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
            "op.cut" when Same(after.Volume, before.Volume) => (new Finding("swarf.cut-missed", $"{item} cut nothing: it doesn't touch what is left of the target.", hint), false),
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

    /// <summary>What an item of a list of sketch tools did that a maker wouldn't mean, by area: as for solids.</summary>
    public static (Finding Finding, bool Error)? Missed(string id, Sketch before, Sketch after, int n, string hint)
    {
        var item = $"Item {n} of the tool (numbered from 0)";
        return id == "op.intersect" && IsEmpty(after) ? (NoneLeft(n, hint), true)
            : !Same(after.Area, before.Area) ? null
            : id switch
            {
                "op.cut" => (new Finding("swarf.cut-missed", $"{item} cut nothing: it doesn't touch what is left of the target.", hint), false),
                "op.join" => (new Finding("swarf.join-nothing", $"{item} adds nothing: it lies wholly inside the target and what is joined to it before it.", hint), false),
                _ => (new Finding("swarf.intersect-nothing", $"{item} changes nothing: it holds all of what is left of the target.", hint), false),
            };
    }

    // An item of a list intersected that leaves nothing: the error, naming it.
    private static Finding NoneLeft(int n, string hint) =>
        new(EmptyIntersection, $"Item {n} of the tool (numbered from 0) doesn't overlap the target, so intersecting them leaves nothing.",
            hint + " An intersection keeps only what is inside the target and every item of the tool.");

    /// <summary>What a whole Boolean of sketches did that a maker wouldn't mean, by area: a cut, a join or an
    /// intersection that changed nothing. Null for none.</summary>
    public static Finding? Warning(string id, Sketch target, Sketch sketch, string hint) => !Same(sketch.Area, target.Area) ? null : id switch
    {
        "op.cut" => new Finding("swarf.cut-nothing", "The tool doesn't touch the target: nothing was cut.", hint),
        "op.join" => new Finding("swarf.join-nothing", "The tool lies wholly inside the target: joining it adds nothing.", hint),
        _ => new Finding("swarf.intersect-nothing", "The tool holds the whole target: intersecting them keeps all of the target, so nothing changes.", hint),
    };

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

    /// <summary>The tool joined to the target, as the Join node joins them: a solid, or a list of them, each in turn; or
    /// what a feature made (<paramref name="made"/>: the extrusion, the mirror) joined to its target, as its node does.</summary>
    public static Part Join(Part target, object tool, string made = "tool") => Combined("op.join", target, Tools(tool, "Join"), tool is not Part, made);

    /// <summary>The tool cut from the target, as the Cut node cuts it, or a feature its target.</summary>
    public static Part Cut(Part target, object tool, string made = "tool") => Combined("op.cut", target, Tools(tool, "Cut"), tool is not Part, made);

    /// <summary>What the target and the tool share, as the Intersect node keeps it, or a feature its target: none is
    /// refused.</summary>
    public static Part Intersect(Part target, object tool, string made = "tool") => Combined("op.intersect", target, Tools(tool, "Intersect"), tool is not Part, made);

    /// <summary>The tool joined to the target sketch, as the Join node joins sketches: a sketch, or a list of them.</summary>
    public static Sketch Join(Sketch target, object tool) => Combined("op.join", target, Tools<Sketch>(tool, "Join"), tool is not Sketch);

    /// <summary>The tool cut from the target sketch.</summary>
    public static Sketch Cut(Sketch target, object tool) => Combined("op.cut", target, Tools<Sketch>(tool, "Cut"), tool is not Sketch);

    /// <summary>What two sketches share: none is refused.</summary>
    public static Sketch Intersect(Sketch target, object tool) => Combined("op.intersect", target, Tools<Sketch>(tool, "Intersect"), tool is not Sketch);

    /// <summary>A Boolean whose target the code can't type before it runs (a solid or a sketch from a mixed list or a
    /// function): by what it is, as the node takes it, or refused as the node refuses it.</summary>
    public static object Join(object target, object tool, string made = "tool") => Either("op.join", "Join", target, tool, made);

    /// <summary>A cut whose target the code can't type before it runs.</summary>
    public static object Cut(object target, object tool, string made = "tool") => Either("op.cut", "Cut", target, tool, made);

    /// <summary>An intersection whose target the code can't type before it runs.</summary>
    public static object Intersect(object target, object tool, string made = "tool") => Either("op.intersect", "Intersect", target, tool, made);

    private static object Either(string id, string display, object target, object tool, string made) => target switch
    {
        Part part => Combined(id, part, Tools(tool, display), tool is not Part, made),
        Sketch sketch => Combined(id, sketch, Tools<Sketch>(tool, display), tool is not Sketch),
        _ => throw new Refused("swarf.wrong-argument", $"{display} takes two solids or two sketches, and the target is neither."),
    };

    private static System.Collections.Generic.List<Part> Tools(object tool, string display) => Tools<Part>(tool, display);

    // The tool, or a list's items, each of the target's kind, as the node takes them; anything else is refused, as the node
    // refuses it.
    private static System.Collections.Generic.List<T> Tools<T>(object tool, string display) where T : class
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
            return error ? throw new Refused(empty.Code, empty.Said, empty.Try ?? "") : Warned(empty, target);
        }

        var part = target;
        var most = 0;
        var said = new System.Collections.Generic.List<Finding>();
        for (var n = 0; n < tools.Count; n++)
        {
            var next = (id switch { "op.join" => part.Add(tools[n]), "op.cut" => part.Subtract(tools[n]), _ => part.Common(tools[n]) }).Value;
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
        if (Warning(id, target, most, part, made, "target", hint) is { } warning && !(listed && warning.Code is "swarf.cut-nothing" or "swarf.cut-missed" or
                "swarf.join-nothing" or "swarf.intersect-nothing" or "swarf.join-apart"))
        {
            said.Add(warning);
        }

        foreach (var finding in said)
        {
            Warnings.Add(finding.Code, finding.Said);
        }

        return part;
    }

    private static Sketch Combined(string id, Sketch target, System.Collections.Generic.List<Sketch> tools, bool listed)
    {
        var hint = Hint("tool");
        if (tools.Count == 0)
        {
            var (empty, error) = EmptyList(id);
            if (error)
            {
                throw new Refused(empty.Code, empty.Said, empty.Try ?? "");
            }

            Warnings.Add(empty.Code, empty.Said);
            return target;
        }

        var sketch = target;
        var said = new System.Collections.Generic.List<Finding>();
        for (var n = 0; n < tools.Count; n++)
        {
            var next = (id switch { "op.join" => sketch.Add(tools[n]), "op.cut" => sketch.Subtract(tools[n]), _ => sketch.Common(tools[n]) }).Value;
            if (listed && Missed(id, sketch, next, n, hint) is var (finding, error))
            {
                if (error)
                {
                    throw new Refused(finding.Code, finding.Said, finding.Try ?? "");
                }

                said.Add(finding);
            }

            sketch = next;
        }

        if (IsEmpty(sketch))
        {
            var empty = Empty(id, "tool", "target", hint);
            throw new Refused(empty.Code, empty.Said, empty.Try ?? "");
        }

        if (said.Count == 0 && Warning(id, target, sketch, hint) is { } warning)
        {
            said.Add(warning);
        }

        foreach (var finding in said)
        {
            Warnings.Add(finding.Code, finding.Said);
        }

        return sketch;
    }

    private static Part Warned(Finding finding, Part part)
    {
        Warnings.Add(finding.Code, finding.Said);
        return part;
    }
    // </exported>
}
