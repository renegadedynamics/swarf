using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;

namespace Kerf.Swarf.State;

/// <summary>
/// What a new node works on, and so where it goes, decided here and nowhere else for every operation (C33). As a rule that is what is
/// nearest above its place (D2, rule 1). Round an assembly the nearest shape is as likely another part's, so there it is said:
/// <list type="bullet">
/// <item>a part selected, or something picked on one, means that part's shape: the new node goes after the node that makes it and works on it alone.
/// Where no one node makes it, or the operation can't work on it, nothing is added, and why is said;</item>
/// <item>with an assembly selected, or nothing selected and an assembly the last thing made, what needs no shape goes just above
/// the assembly, where a part can place it and the assembly stays the model; what needs one is refused, as an assembly is none;</item>
/// <item>what is of a whole assembly (a bill of materials) is of that one, and goes after it.</item>
/// </list>
/// </summary>
/// <param name="State">The state to add to: the shape's node selected, with the picks on a part as picks on its shape.</param>
/// <param name="On">What the new node works on, and nothing else; null for the nearest above it that fits.</param>
/// <param name="Picked">What is picked on it, edges or faces, where the new node is to be given them.</param>
/// <param name="Above">The assembly it goes just above; null for after the selected node, or at the end.</param>
/// <param name="Refusal">Why nothing is added.</param>
public sealed record WorksOn(AppState State, Chains.Candidate? On = null, ValueKind? Picked = null, NodePlace? Above = null, string? Refusal = null)
{
    /// <summary>What a new node of an operation works on, from what is picked and selected.</summary>
    /// <param name="s">The state.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="op">The new node's operation.</param>
    /// <param name="given">Whether the caller says an input itself after the add (an assistant), so nothing need say it here.</param>
    /// <param name="after">Whether the caller asked for it after the selected node in words, and didn't only have it selected.</param>
    public static WorksOn For(AppState s, Registry registry, Operation op, Func<string, bool>? given = null, bool after = false)
    {
        // A sketch's own nodes go in the sketch, and a part in its assembly, by rules of their own.
        if (SketchNodes.InSketchOnly(op.Id) || op.Id is Flow.Part or Flow.JointFrame or Flow.Joint)
        {
            return new(s);
        }

        var takes = Takes(op);
        var said = given is not null && (op.Chain.Lead is { } lead && given(lead) || op.Chain.Base is { } @base && given(@base));
        // What is of a whole assembly (a bill of its parts) is of the one selected, or the one the part selected is in, and goes after it.
        if (op.Lead is { Kind: ValueKind.Assembly })
        {
            return !said && Beside(s, registry) is { } whole
                ? new(Commands.Select(s, whole.Node.Id), new Chains.Candidate(new NodeReference(whole.Node.Id), ValueKind.Assembly, whole.Node.Id))
                : new(s);
        }

        if (OfPart(s, registry, op, takes, said) is { } part)
        {
            return part;
        }

        if (Beside(s, registry) is not { } assembly || op.Id == Flow.Assembly)
        {
            return new(s);
        }

        // A number put in with a part, or another number, selected goes in after it.
        if (s.Selected is { } at && at != assembly.Node.Id && Flow.Misplaced(op, Flow.Assembly) is null)
        {
            return new(s);
        }

        if (takes && !said)
        {
            // Where the nearest that fits is the assembly (Is error, of anything) or something made after it (a sketch to extrude), nothing was passed over.
            var spot = s.Selected is null && Tree.Nodes(s) is var nodes ? new Spot(nodes, nodes.Count - 1, [], Tree.Editing(s)) : Spot.AfterNode(assembly);
            return Chains.Lead(s.Graph, registry, op, spot)?.Node is { } nearest &&
                   (nearest == assembly.Node.Id || s.Graph.Find(nearest) is { } n && ReferenceEquals(n.Nodes, assembly.Nodes) && n.Index > assembly.Index)
                ? new(s)
                : new(s, Refusal: $"Nothing was added: {op.DisplayName} works on a shape, and {Telling.Name(s.Graph, assembly.Node.Id)} is an assembly{Instead(assembly.Node)}");
        }

        return after ? new(s) : new(s, Above: assembly);
    }

    // What to do instead: a part here is worked on by selecting it; one a function makes, only in the function.
    private static string Instead(Node assembly)
    {
        var inside = Tree.Flatten([assembly]).ToList();
        return inside.Any(n => n.Operation == Flow.Assembly) ? ". Select one of its parts, to work on that part's shape, or select the shape itself."
            : inside.Any(n => n.Operation.StartsWith(Function.Prefix, StringComparison.Ordinal)) ? " a function makes. Open the function, and select a part or its shape there."
            : ". Select the shape itself.";
    }

    /// <summary>Whether an operation is given a shape, or edges or faces of one, by what it follows; not a source (a Box), nor what leads with a figure.</summary>
    public static bool Takes(Operation op) => op.Lead is { } lead && new[] { lead.Kind }.Concat(lead.AlsoAccepts).Any(k =>
        k is ValueKind.Part or ValueKind.Mesh or ValueKind.Sketch or ValueKind.Curve or ValueKind.Surface or ValueKind.Edges or ValueKind.Faces or ValueKind.List or ValueKind.Any);

    // A part selected or picked on; null where there is none, and for what needs no shape beside a part that isn't in the graph.
    private static WorksOn? OfPart(AppState s, Registry registry, Operation op, bool takes, bool said)
    {
        var picks = s.Choosing is null ? s.Picked.Select(p => p.Item).Distinct().ToList() : [];
        var picked = picks.Any(i => PartPicks.PartAt(s, i) is not null);
        var on = picked ? picks : s.SelectedInOrder is { Count: > 0 } several ? [.. several.Select(id => id.Value)] : s.Selected is { } one ? [one.Value] : [];
        if (on.Count == 0 || PartPicks.PartAt(s, on[^1]) is not { } part && !picked)
        {
            return null;
        }

        part = PartPicks.PartAt(s, on.Last(i => PartPicks.PartAt(s, i) is not null))!.Value;
        var inGraph = on.Exists(i => PartPicks.Direct(s, i) == part);
        // A new sketch is drawn on the face picked, so it needs the shape then, though it takes none else.
        var needs = takes && !said || picked && op.Id == Flow.Sketch;
        if (!needs)
        {
            return inGraph && Flow.Misplaced(op, Flow.Assembly) is not null && s.Graph.Find(part) is { Owners: [.., var (owner, _)] } && s.Graph.Find(owner.Id) is { } assembly
                ? new(s, Above: assembly) : null;
        }

        if (on.Count > 1)
        {
            return new(s, Refusal: $"Nothing was added: {(on.All(i => PartPicks.PartAt(s, i) is not null) ? "more than one part is" : "a part and something else are")} {(picked ? "picked on" : "selected")}, and {op.DisplayName} works on one shape. Choose one part.");
        }

        if (!inGraph)
        {
            return new(s, Refusal: PartPicks.Refusal(PartPicks.MadeElsewhere(s, part))); // a part in what a function or a loop gives
        }

        if (PartPicks.Shape(s, part) is not { } made)
        {
            return new(s, Refusal: PartPicks.Refusal(PartPicks.Problem(s, part)));
        }

        var state = Commands.Select(s, made.Node);
        ValueKind? selects = null;
        if (picked)
        {
            state = Commands.Pick(state, new PickList((PickList.Ordered(s.Picked) ?? [.. s.Picked]).Select(p => p with { Item = made.Node.Value })));
            selects = s.Picked.All(p => p.Kind == ElementKind.Edge) ? ValueKind.Edges : s.Picked.All(p => p.Kind == ElementKind.Face) ? ValueKind.Faces : null;
        }

        var kind = ((PlacedValue)s.ResultOf(part)!).Shape.Kind;
        var shape = new Chains.Candidate(new NodeReference(made.Node), kind, made.Node);
        if (op.Id == Flow.Sketch)
        {
            return s.Graph.Find(part) is { Owners: [.., var (holder, _)] } && s.Graph.Find(holder.Id) is { } above ? new(s, Above: above) : null;
        }

        var name = Telling.Name(s.Graph, part);
        // Two shapes, and one is said: the nearest other would be another part's.
        if (Commands.Swappable(op) is not null)
        {
            return new(s, Refusal: $"Nothing was added: {op.DisplayName} takes two shapes, and a part says one. Above the assembly, select the shape to use as the tool, {Telling.Name(s.Graph, made.Node)} " +
                                   $"or another, add {op.DisplayName} there, and say which shape is its target.");
        }

        return Fits(op, kind) || GivenPicks(op, selects) || BaseBesideLead(op) is { } target && target.Accepts(kind)
            ? new(state, shape, selects)
            : new(s, Refusal: $"Nothing was added: {op.DisplayName} works on {Parameter.Describe(op.Lead!.Kind)}, and {name}'s shape is {Parameter.Describe(kind)}. " +
                              $"Select {Parameter.Describe(op.Lead.Kind)} above the assembly first.");
    }

    /// <summary>Whether an operation's lead takes a kind of shape, as itself or as what its edges or faces are of.</summary>
    public static bool Fits(Operation op, ValueKind kind) => op.Lead is { } lead && Chains.Fits(op, lead, kind);

    /// <summary>Whether an operation's lead takes the edges or faces picked where it doesn't take the shape they are on (a Sweep's path).</summary>
    public static bool GivenPicks(Operation op, ValueKind? picked) => picked is { } kind && op.Lead is { } lead && (lead.Kind == kind || lead.AlsoAccepts.Contains(kind));

    /// <summary>The input an operation always carries on where that isn't its lead (a Hole's target); null for any other operation.</summary>
    public static Parameter? BaseBesideLead(Operation op) =>
        op.Chain is { Base: { } @base, Combining: null } && @base != op.Chain.Lead ? op.Parameter(@base) : null;

    // The assembly selected, or the one a number selected is in; or, with nothing selected, the one that is what this graph or function makes.
    internal static NodePlace? Beside(AppState s, Registry registry)
    {
        if (Commands.AssemblyHere(s) is { } here)
        {
            return here;
        }

        if (s.Selected is { } selected)
        {
            return !s.Selection.Several && s.Graph.Find(selected) is { } place && Chains.Gives(s.Graph, registry, place.Node) == ValueKind.Assembly ? place : null;
        }

        // What can't be the model (a sketch, a plane, a number, a node off) is passed over; anything that can be, or may be, ends the search.
        var nodes = Tree.Nodes(s);
        var offs = HandingOn.Offs(s.Graph, registry);
        for (var i = nodes.Count - 1; i >= 0; i--)
        {
            if (offs.TryGetValue(nodes[i].Id, out var off) && !off.Passes)
            {
                continue;
            }

            switch (Chains.Gives(s.Graph, registry, nodes[i]))
            {
                case ValueKind.Assembly:
                    return s.Graph.Find(nodes[i].Id);
                case ValueKind.Part or ValueKind.Mesh or ValueKind.List or ValueKind.Any:
                    return null;
            }
        }

        return null;
    }
}
