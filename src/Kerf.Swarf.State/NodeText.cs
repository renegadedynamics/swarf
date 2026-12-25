using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>What depends on what in a graph (vision.md: highlight, don't draw lanes): the nodes a node uses, and the nodes
/// that use it. A loop's variable counts as a use of the loop; and a node with blocks uses each block's last node,
/// since its result comes from there (C8). Functions' bodies count too.</summary>
public sealed class Dependencies
{
    private readonly Dictionary<NodeId, HashSet<NodeId>> _uses = [];
    private readonly Dictionary<NodeId, HashSet<NodeId>> _usedBy = [];

    public Dependencies(Graph graph)
    {
        Walk(graph.Nodes);
        foreach (var f in graph.Functions)
        {
            Walk(f.Body);
        }

        foreach (var (id, uses) in _uses)
        {
            uses.RemoveWhere(u => !_uses.ContainsKey(u));
            _usedBy.TryAdd(id, []);
            foreach (var u in uses)
            {
                _usedBy.TryAdd(u, []);
                _usedBy[u].Add(id);
            }
        }
    }

    private void Walk(IReadOnlyList<Node> nodes)
    {
        foreach (var node in nodes)
        {
            var uses = new HashSet<NodeId>();
            Collect(node.Arguments.Values, uses);
            foreach (var block in node.Blocks)
            {
                if (block.Nodes.Count > 0)
                {
                    uses.Add(block.Nodes[^1].Id);
                }

                Walk(block.Nodes);
            }

            _uses[node.Id] = uses;
        }
    }

    private static void Collect(IEnumerable<Argument> arguments, HashSet<NodeId> into)
    {
        foreach (var a in arguments)
        {
            switch (a)
            {
                case NodeReference r:
                    into.Add(r.Node);
                    break;
                case LoopVariable v:
                    into.Add(v.Loop);
                    break;
                case PathReference p:
                    Collect([p.Root], into);
                    break;
                case Call or Selector or ArgumentList:
                    Collect(Nested.In(a), into); // a selector uses the shape it selects of (D4)
                    break;
            }
        }
    }

    public IReadOnlySet<NodeId> Uses(NodeId id) => _uses.TryGetValue(id, out var s) ? s : new HashSet<NodeId>();
    public IReadOnlySet<NodeId> UsedBy(NodeId id) => _usedBy.TryGetValue(id, out var s) ? s : new HashSet<NodeId>();
}

/// <summary>How nodes read in the graph's operation column: "Box: 30 × 20 × 10", "Fillet: top edges, 2 mm",
/// "Edges › parallel to Z › group by Z › last". References show the node's name. An input that works on the node before
/// (<see cref="Tree.Joins"/>) shows as nothing, since the list's rail shows it: a chain is the usual case and needs no
/// wiring (vision.md; D1 of docs/format-4.md).</summary>
public static class NodeText
{
    // A sketch's summary, by the node and the graph it was written in (Describe).
    private sealed class SketchSummary
    {
        public WeakReference<Graph>? Graph { get; set; }

        public string? Said { get; set; }
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Node, SketchSummary> SketchSummaries = new();

    /// <param name="graph">The graph the node is in.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="node">The node.</param>
    /// <param name="nameBefore">Name the node before where an input works on it, rather than leaving it out as the
    /// graph does, where the rail shows it: for the assistant tools (C21), where an unseen input once hid a cut with the
    /// wrong tool.</param>
    public static string Describe(Graph graph, Registry registry, Node node, bool nameBefore = false)
    {
        var op = Commands.OperationOf(graph, registry, node.Operation);
        if (op is null)
        {
            return $"{node.Operation} (unknown operation)";
        }

        if (op.Id == Flow.Sketch)
        {
            // What it holds, in brief, so a collapsed sketch says what's inside (docs/sketch-nodes.md).
            // Written as the graph writes it, so a dimension using a number from outside the sketch reads (inputs.width).
            // Kept for the graph and the node it was written for: writing a sketch's text costs as many steps as it has
            // nodes, and the graph's rows are drawn again as each result comes in, so a sketch of two thousand curves
            // made editable (C28) wrote it thousands of times as it was worked out (the review of 23 November 2026).
            var known = SketchSummaries.GetOrCreateValue(node);
            lock (known)
            {
                if (known.Graph is { } g && g.TryGetTarget(out var was) && ReferenceEquals(was, graph) && known.Said is { } said)
                {
                    return said;
                }
            }

            var written = graph.Find(node.Id) is not null ? SketchText.Of(graph, node) : Core.Sketching.SketchNodes.Text(node);
            var summary = written.Problem is null && Core.Sketching.Drawing.Read(written.Text) is ({ } drawing, _)
                ? $"{op.DisplayName}: {drawing.Summary}"
                : $"{op.DisplayName}: a drawing it can't write";
            lock (known)
            {
                (known.Graph, known.Said) = (new WeakReference<Graph>(graph), summary);
            }

            return summary;
        }

        if (Core.Sketching.SketchNodes.InSketchOnly(op.Id))
        {
            return SketchPart(graph, registry, node, op);
        }

        if (op.Id == Flow.Assembly)
        {
            return $"{op.DisplayName}: {AssemblyText(graph, registry, node)}";
        }

        if (op.Id == Flow.Part)
        {
            return $"{op.DisplayName}: {PartText(graph, registry, node)}";
        }

        if (op.Id == Flow.Joint && !nameBefore)
        {
            return $"{op.DisplayName}: {JointText(graph, registry, node)}";
        }

        if (op.Id is Flow.Group or Flow.List)
        {
            // A structure reads as what is in it: its nodes are shown beneath it.
            var count = node.Blocks.Sum(b => b.Nodes.Count);
            var noun = op.Id == Flow.Group ? "named node" + (count == 1 ? "" : "s") : "item" + (count == 1 ? "" : "s");
            return $"{op.DisplayName}: {count} {noun}";
        }

        if (BuiltIn.IsSelectorNode(op.Id))
        {
            // A selector node reads as its selector does anywhere: its steps in words, and the shape it selects of; for
            // the tools, in their text, which they read back.
            var text = node.Arguments.GetValueOrDefault("select") switch
            {
                Selector selector when nameBefore => $"{op.DisplayName}: {Selectors.Written(graph, node.Id, selector)}",
                Selector selector => Selector(graph, registry, node.Id, selector, nameBefore),
                { } other => Argument(graph, registry, node.Id, other),
                null => $"{op.DisplayName.ToLowerInvariant()} (no selector yet)",
            };
            return char.ToUpperInvariant(text[0]) + text[1..];
        }

        // The node before, which the rail joins this row to where an input works on it (Tree.Joins). Only the lead is
        // left out of the text when it works on that node, as a chain needs no wiring (vision.md); every other input is
        // written, so two rows that read alike use the same nodes the same way. Where an operation takes two shapes (a
        // cut's target and tool), each is labelled with its parameter's name, so neither can be read as the other.
        var before = Tree.Before(graph, node.Id);
        string? after = null; // said last: a primitive centred, an extrusion symmetric
        var parts = new List<string>();
        // The choice that says whether the node joins, cuts or intersects (its Result), whose target reads "cut from plate":
        // the operation's own where it says (Operation.Chain), so a parameter another choice reveals (an Extrude's Distance,
        // shown for One way and Symmetric) reads as any other does.
        var combining = op.Chain.Combining is { } target ? op.Parameter(target)?.OnlyWhen?.Choice
            : op.Id == "op.hole" ? "size" : null;
        var labelled = op.Parameters.Count(p => p.OnlyWhen is null && Tree.Joins(p)) > 1;
        var lead = op.Parameters.FirstOrDefault(p => p.Lead);
        var leadOnBefore = lead is not null && node.Arguments.GetValueOrDefault(lead.Name) switch
        {
            NodeReference r => r.Node == before,
            Selector selector => selector.Of is NodeReference of && of.Node == before,
            _ => false,
        };
        foreach (var p in op.Parameters)
        {
            if (p.Name == combining || !op.Uses(p, node.Arguments))
            {
                continue; // a new solid says nothing; joining and the rest read with their target, below
            }

            if (op.Id == "value.number" && p.Name == "kind")
            {
                continue; // a Number's value says its kind, with its unit
            }

            // A threaded Hole's or an insert's own figures read by name ("threaded, M5, allowance 0.2 mm"), its size by its key;
            // the thread's extent by its depth; an option kept out of the way only when it isn't its default.
            if (op.Id == "op.hole" && p.OnlyWhen is { Choice: "kind" or "thread" or "thread-extent" } && p.Name != "size")
            {
                if (p.Name == "thread-extent" || !node.Arguments.TryGetValue(p.Name, out var own) || p.Tucked && p.IsDefault(own))
                {
                    continue;
                }

                var said = own is Literal { Value: BooleanValue yes } ? (yes.Boolean ? p.DisplayName.ToLowerInvariant() : $"no {p.DisplayName.ToLowerInvariant()}")
                    : Argument(graph, registry, node.Id, own, p, nameBefore);
                parts.Add(p.Name is "thread" or "insert" || own is Literal { Value: BooleanValue } ? said : $"{p.DisplayName.ToLowerInvariant()} {said}");
                continue;
            }

            // A Hole reads its revealed figures after the choice that reveals them ("to a depth 10 mm"), as it always has.
            if (p.OnlyWhen is { } when && (op.Chain.Combining is null ? op.Id == "op.hole" : when.Choice == combining))
            {
                var choice = (node.Arguments.GetValueOrDefault(when.Choice) as Literal)?.Value is ChoiceValue c ? c.Choice : "";
                var how = choice switch
                {
                    "join" => "joined to", "cut" => "cut from", "intersect" => "intersected with",
                    _ => (op.Parameter(when.Choice)?.Option(choice)?.Name ?? choice).ToLowerInvariant(),
                };
                var to = node.Arguments.TryGetValue(p.Name, out var t) ? BeforeText(graph, before, t, nameBefore) ?? Argument(graph, registry, node.Id, t) : "no target yet";
                parts.Add($"{how} {to}");
                continue;
            }

            if (!node.Arguments.TryGetValue(p.Name, out var a))
            {
                continue;
            }

            // An option kept out of the way (an Extrude's Taper) reads only when it isn't its default: "taper 5°".
            if (p.Tucked)
            {
                if (!p.IsDefault(a))
                {
                    parts.Add($"{p.DisplayName.ToLowerInvariant()} {Argument(graph, registry, node.Id, a, p, nameBefore)}");
                }

                continue;
            }

            // A loft's ends read only where they shape it, each with its name, as both take the same choices: "start square to
            // the section, start weight 0.5"; and how it goes between sections only where it isn't smooth.
            if (op.Id is "op.loft" or "op.surface-loft" && p.Name != "sections")
            {
                if (!p.IsDefault(a))
                {
                    var shown = Argument(graph, registry, node.Id, a, p, nameBefore);
                    parts.Add(p.Name is "between" ? shown.ToLowerInvariant() : a is ArgumentList && !nameBefore ? shown : a is Literal { Value: ChoiceValue } ? $"{p.DisplayName.ToLowerInvariant()} {shown.ToLowerInvariant()}" : $"{p.DisplayName.ToLowerInvariant()} {shown}");
                }

                continue;
            }

            // A joint's frame reads as what it is taken from, and only what of the rest isn't as a new one has it, each by its name:
            // "round faces, points towards +Z, zero from the part's Y".
            if (op.Id == Flow.JointFrame && p.Name != "pick")
            {
                if (!p.IsDefault(Plain(a)))
                {
                    var shown = Argument(graph, registry, node.Id, a, p, nameBefore);
                    parts.Add($"{p.DisplayName.ToLowerInvariant()} {(a is Literal { Value: ChoiceValue } ? char.ToLowerInvariant(shown[0]) + shown[1..] : shown)}");
                }

                continue;
            }

            // A curve's ends read only where they aren't left as they fall: "a closed loop", never "closed" alone, which a
            // screen reader's user would take for the row's own state.
            if (p.Name == "ends" && op.Id.StartsWith("curve.", StringComparison.Ordinal) && a is Literal { Value: ChoiceValue ends })
            {
                if (!p.IsDefault(a))
                {
                    parts.Add(ends.Choice == "closed" ? "a closed loop" : (p.Option(ends.Choice)?.Name ?? ends.Choice).ToLowerInvariant());
                }

                continue;
            }

            // Where a primitive sits and how far an extrusion goes (D13) read only when they aren't what a new node does:
            // "Box: 30 × 20 × 10 mm, centred", "Extrude: 10 mm, symmetric".
            if ((p.Name is "align" or "extent" || op.Id == "op.chamfer" && p.Name == "kind") && p.Choices is not null && a is Literal { Value: ChoiceValue placed })
            {
                // Up to a face reads with its face: "up to the slab's bottom face"; a chamfer by a ball, with its radius.
                if (placed.Choice != (p.Default as ChoiceValue)?.Choice && !(op.Id == "op.extrude" && placed.Choice == BuiltIn.UpToFace) && placed.Choice != BuiltIn.ByBall)
                {
                    after = placed.Choice == BuiltIn.Centre ? "centred" : (p.Option(placed.Choice)?.Name ?? placed.Choice).ToLowerInvariant();
                }

                continue;
            }

            if (a is Literal { Value: BooleanValue b } && op.Parameters.Count > 1)
            {
                // A yes-or-no reads as its name when yes ("both ways"), and not at all when no.
                if (b.Boolean)
                {
                    parts.Add(p.DisplayName.ToLowerInvariant());
                }

                continue;
            }

            if (!nameBefore && a is NodeReference r && r.Node == before && p.Lead)
            {
                continue; // joined by the rail
            }

            // A selector's shape is left out only where it is the node before and the selector is the row's lead, or
            // selects of what the lead works on ("Fillet: top edges"); otherwise "top edges" could be read as edges of
            // the lead's solid.
            // For the tools, a selector is written as they read it (Selectors.Written), whatever input it is given for.
            var text = a is Selector written && !nameBefore
                ? Selector(graph, registry, node.Id, written, nameBefore, quiet: p.Lead || leadOnBefore)
                : BeforeText(graph, before, a, nameBefore) ?? Argument(graph, registry, node.Id, a, p, nameBefore);
            if (text.Length > 0)
            {
                // What an if or a loop works on reads as that, not as one more value: "If: wide, from plate".
                parts.Add(p.Name == Flow.From && Flow.TakesFrom(op.Id) ? $"from {text}"
                    : op.Id == "op.extrude" && p.Name == "face" ? $"up to {text}"
                    // A chamfer's second figure and its face read with their names, so neither is read as its Length.
                    : op.Id == "op.chamfer" && p.Name is "second" or "angle" or "face" ? $"{p.DisplayName.ToLowerInvariant()} {text}"
                    : op.Id == "op.chamfer" && p.Name == "radius" ? $"by a ball of radius {text}"
                    : labelled && p.OnlyWhen is null && Tree.Joins(p) ? $"{p.DisplayName.ToLowerInvariant()} {text}"
                    : text);
            }
        }

        // Sizes as a maker writes them, when all three were typed in one unit: one unit at the end, "30 × 20 × 10 mm".
        static string? UnitOf(string part) => part.Split(' ') is [var number, var unit] && double.TryParse(number, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out _) && NumberUnit.Find(unit) is { Dimension: Dimension.Length } ? unit : null;
        if (op.Id == "part.box" && parts.Count == 3 && UnitOf(parts[0]) is { } shared && parts.All(p => UnitOf(p) == shared))
        {
            return $"{op.DisplayName}: {string.Join(" × ", parts.Select(p => p[..^(shared.Length + 1)]))} {shared}{(after is null ? "" : ", " + after)}";
        }

        // A box's sizes read as length × width × height, so a size that's a sum is bracketed: "inner × (inner ÷ 2) × 4 mm".
        if (after is not null && op.Id != "part.box")
        {
            parts.Add(after);
        }

        var box = op.Id == "part.box" && after is not null ? ", " + after : "";
        return parts.Count == 0 ? op.DisplayName + (after is null ? "" : ": " + after)
            : op.Id == "part.box" ? $"{op.DisplayName}: {string.Join(" × ", parts.Select(p => p.Contains(' ', StringComparison.Ordinal) && UnitOf(p) is null && !p.StartsWith("(missing:", StringComparison.Ordinal) ? $"({p})" : p))}{box}"
            : $"{op.DisplayName}: {string.Join(", ", parts)}";
    }

    // An assembly as it reads: "4 parts · base grounded", "3 parts, 1 suppressed · nothing grounded, as base is suppressed".
    private static string AssemblyText(Graph graph, Registry registry, Node node)
    {
        var offs = Core.Graphs.HandingOn.Offs(graph, registry);
        var nodes = node.Block(Flow.BlocksOf(Flow.Assembly)[0])?.Nodes ?? [];
        var (parts, off) = (nodes.Count(n => n.Operation == Flow.Part), nodes.Count(n => n.Operation == Flow.Part && offs.ContainsKey(n.Id)));
        if (offs.ContainsKey(node.Id))
        {
            return AssemblyValue.Count(parts); // off itself, which its row shows: its parts aren't why
        }

        var joints = nodes.Count(n => n.Operation == Flow.Joint && !offs.ContainsKey(n.Id));
        // A part that places an assembly is one of these, and said to be, as the view and a file have every shape in it (C36).
        var inside = nodes.Count(n => n.Operation == Flow.Part && !offs.ContainsKey(n.Id) && AssemblyShapes.Inner(graph, n) is not null);
        var count = AssemblyValue.Count(parts - off) + (inside == 0 ? "" : inside == 1 ? ", 1 of them an assembly" : $", {inside} of them assemblies") + (off == 0 ? "" : $", {off} suppressed") + (joints == 0 ? "" : joints == 1 ? ", 1 joint" : $", {joints} joints");
        return AssemblyShapes.Grounded(node, offs.ContainsKey) switch
        {
            { Name: { } name, Why: null } => $"{count} · {name} grounded",
            { Why: { } why } => $"{count} · nothing grounded, as {why}",
            _ => count,
        };
    }

    // A part as it reads: "hinge pin · 20, 0, 5 · 90° about X", or "lid · where it was drawn".
    private static string PartText(Graph graph, Registry registry, Node node)
    {
        string Said(string name) => node.Arguments.TryGetValue(name, out var a) ? Argument(graph, registry, node.Id, a, registry.Find(Flow.Part)!.Parameter(name)) : "";
        bool Default(string name) => !node.Arguments.TryGetValue(name, out var a) || registry.Find(Flow.Part)!.Parameter(name)!.IsDefault(Plain(a));
        // What its joints place has an Offset and an Angle that are kept, and mean nothing: never read as where it is.
        if (AssemblyShapes.ByJoints(node))
        {
            return $"{(node.Arguments.ContainsKey("shape") ? Said("shape") : "no shape yet")} · {PlacedBy(graph, registry, node)}";
        }

        // Worked out from something else, which may say joints: whether its Offset is where it is isn't known here.
        if (node.Arguments.GetValueOrDefault("placed-by") is not (null or Literal))
        {
            return $"{(node.Arguments.ContainsKey("shape") ? Said("shape") : "no shape yet")} · placed as {Said("placed-by")} says";
        }

        var place = new List<string>();
        if (!Default("offset"))
        {
            place.Add(Said("offset") is ['(', .. var inside, ')'] ? inside : Said("offset"));
        }

        if (!Default("angle"))
        {
            place.Add($"{Said("angle")} about {(node.Arguments.ContainsKey("axis") ? Said("axis") : "Z")}");
        }

        return string.Join(" · ", [
            node.Arguments.ContainsKey("shape") ? Said("shape") : "no shape yet", .. place.Count == 0 ? ["where it was drawn"] : place,
            .. node.Arguments.GetValueOrDefault("grounded") is Literal { Value: BooleanValue { Boolean: true } } ? ["grounded"] : Array.Empty<string>(),
        ]);
    }

    // The joints on a part placed by joints: "by hinge"; of several, all, as which of them holds it is only told by the whole tree.
    private static string PlacedBy(Graph graph, Registry registry, Node part)
    {
        var block = graph.Find(part.Id)?.Nodes ?? [];
        var at = block.ToList().FindIndex(n => n.Id == part.Id);
        var on = AssemblyShapes.Ties(graph, block, Core.Graphs.HandingOn.Offs(graph, registry)).Where(t => t.Off is null && (t.Moves == at || t.Against == at)).Select(t => t.Name).ToList();
        return on.Count == 0 ? "by joints, and none holds it" : on.Count == 1 ? $"by {on[0]}" : $"by joints: {AssemblyValue.Listed(on)}";
    }

    // A joint as it reads: "revolute, lid to base · angle 30°", "slider, drawer to case · along free, 0 to 200 mm".
    private static string JointText(Graph graph, Registry registry, Node node)
    {
        var op = registry.Find(Flow.Joint)!;
        string Said(string name) => Argument(graph, registry, node.Id, node.Arguments[name], op.Parameter(name));
        string On(string input) => node.Arguments.GetValueOrDefault(input) is NodeReference { Node: var frame } && graph.Find(frame)?.Node is { } at && AssemblyShapes.FramePart(graph, at) is { } part ? part.Name : "nothing yet";
        if (node.Arguments.GetValueOrDefault("type") is not (null or Literal))
        {
            return $"kind as {Said("type")} says, {On("move")} to {On("against")}";
        }

        var type = node.Arguments.GetValueOrDefault("type") is Literal { Value: ChoiceValue { Choice: var said } } ? said : Joints.Rigid;
        var figures = BuiltIn.FiguresOf(type).Select(f => $"{f.Name.ToLowerInvariant()} {(node.Arguments.ContainsKey(f.Input) ? Said(f.Input) : "free")}");
        return string.Join(" · ", new[] { $"{type}, {On("move")} to {On("against")}" }.Concat(figures));
    }

    // A vector written in as three numbers, as the value it is, to compare with a default.
    private static Argument Plain(Argument argument) => argument is Call c && Literals.IsVector(c) && Literals.Value(c) is { } value ? new Literal(value) : argument;

    // A place in a sketch: bare in millimetres, as a drawing has it, and in any other unit with it, so its figures are never
    // taken for the drawing's.
    private static string InSketch(VectorValue v, NumberUnit unit, bool rounded = false)
    {
        string N(double mm) => rounded ? Round(unit.FromValue(mm)) : NumberValue.Format(unit.FromValue(mm));
        return $"({N(v.X)}, {N(v.Y)}){(unit == NumberUnit.Millimetre ? "" : unit.Written)}";
    }

    // A sketch's geometry, constraint or dimension node as it reads: "Line: (0, 0) to (40, 0)", "Coincident: bottom.end,
    // right.start", "Length: bottom = width", "Length: right (driven)".
    private static string SketchPart(Graph graph, Registry registry, Node node, Operation op)
    {
        string P(Argument? a) => a is Literal { Value: VectorValue v } ? InSketch(v, graph.Settings.Length) : "?";
        string A(string name) => node.Arguments.TryGetValue(name, out var a) ? Argument(graph, registry, node.Id, a) : "?";
        var kind = Core.Sketching.SketchNodes.KindOf(op.Id);
        var construction = node.Arguments.GetValueOrDefault("construction") is Literal { Value: BooleanValue { Boolean: true } } ? ", construction" : "";
        var text = kind switch
        {
            "point" => P(node.Arguments.GetValueOrDefault("at")),
            "line" => $"{P(node.Arguments.GetValueOrDefault("start"))} to {P(node.Arguments.GetValueOrDefault("end"))}",
            "circle" => $"{P(node.Arguments.GetValueOrDefault("center"))}, radius {A("radius")}",
            "arc" => $"about {P(node.Arguments.GetValueOrDefault("center"))}, {P(node.Arguments.GetValueOrDefault("start"))} to {P(node.Arguments.GetValueOrDefault("end"))}",
            "ellipse" => $"about {P(node.Arguments.GetValueOrDefault("center"))}, its major axis to {P(node.Arguments.GetValueOrDefault("major"))}, minor radius {A("minor")}",
            "spline" => node.Arguments.GetValueOrDefault("points") is Literal { Value: ListValue points }
                ? $"{points.Items.Count} control points, {string.Join(", ", points.Items.Select(p => P(new Literal(p))))}"
                : "?",
            "on" => $"{A("point")} on {A("curve")}{(node.Arguments.GetValueOrDefault("within") is Literal { Value: BooleanValue { Boolean: true } } ? ", within its ends" : "")}",
            "midpoint" => $"{A("point")} at the middle of {A("curve")}",
            "symmetric" => $"{A("a")}, {A("b")} about {A("about")}",
            Core.Sketching.SketchNodes.NameKind => $"{A("point")} is {node.Name ?? "(no name)"}",
            "fix" => node.Arguments.ContainsKey("at") ? $"{A("target")} at {P(node.Arguments["at"])}" : A("target"),
            _ => string.Join(", ", op.Parameters.Where(p => p.Kind == ValueKind.Any && node.Arguments.ContainsKey(p.Name)).Select(p => A(p.Name))),
        };
        if (Core.Sketching.Drawing.Dimensions.Contains(kind ?? ""))
        {
            text += node.Arguments.ContainsKey("value") ? $" = {A("value")}" : " (driven)";
        }

        return $"{op.DisplayName}: {text}{construction}";
    }

    /// <summary>A result as the output column shows it: rounded to what reads at a glance (the inspector gives it in
    /// full). Errors keep their whole message.</summary>
    public static string Output(Value value) => Output(value, null);

    /// <summary>A result as the output column shows it, for a node of an operation: a sketch's geometry by its size, a
    /// constraint as holding, rather than as the group of values or the yes it is. Lengths, areas and volumes are in the
    /// document's unit (D8 of docs/format-4.md), millimetres unless <paramref name="settings"/> says otherwise.</summary>
    public static string Output(Value value, string? operation, Settings? settings = null) =>
        Sized(value, operation, settings ?? Settings.Default) + (value is GroupValue { Named: var p } && p.GetValueOrDefault("free") is TextValue free && Core.Sketching.SketchNodes.InSketchOnly(operation ?? "")
            ? $" · free: {free.Text}" : "");

    private static string Sized(Value value, string? operation, Settings settings)
    {
        var unit = settings.Length;
        string L(double mm) => $"{Round(unit.FromValue(mm))}{unit.Written}";
        return (Core.Sketching.SketchNodes.KindOf(operation ?? ""), value) switch
        {
            ("line", GroupValue o) when o.Named.GetValueOrDefault("length") is NumberValue l => $"{L(l.Number)} long",
            ("circle", GroupValue o) when o.Named.GetValueOrDefault("radius") is NumberValue r => $"radius {L(r.Number)}",
            ("arc", GroupValue o) when o.Named.GetValueOrDefault("radius") is NumberValue r && o.Named.GetValueOrDefault("angle") is NumberValue w =>
                $"radius {L(r.Number)}, {Round(w.Number)}°",
            ("point", GroupValue o) when o.Named.GetValueOrDefault("at") is VectorValue v => InSketch(v, unit, rounded: true),
            ("ellipse", GroupValue o) when o.Named.GetValueOrDefault("major_radius") is NumberValue a && o.Named.GetValueOrDefault("minor_radius") is NumberValue b =>
                $"radii {L(a.Number)} and {L(b.Number)}",
            ("spline", GroupValue o) => $"{o.Named.Count(p => p.Value is VectorValue)} control points",
            (not null, BooleanValue { Boolean: true }) => "holds",
            (not null, NumberValue n) when operation!.StartsWith(Core.Sketching.SketchNodes.DimensionPrefix, StringComparison.Ordinal) =>
                n.Dimension == Dimension.Angle ? $"{Round(n.Number)}°" : L(n.Number),
            _ => Plain(value, settings),
        };
    }

    /// <summary>What a node that is off hands on (D2, "Suppress"), which is its base's, not its own: "handing on solid,
    /// 34 mm³", "handing on nothing". A row's words say this after its state ("suppressed", "off with sketch1"), never
    /// "off" again, which a screen reader would take for a state the platform says.</summary>
    public static string HandingOn(OffValue off, Settings settings) => off.Passed switch
    {
        ErrorValue => "handing on a failure",
        { } passed => $"handing on {Plain(passed, settings)}",
        null => "handing on nothing",
    };

    private static string Plain(Value value, Settings settings)
    {
        var (unit, key) = (settings.Length, settings.Length.Key);
        string Area(double mm2) => $"{Round(mm2 / (unit.Size * unit.Size))} {key}²";
        return value switch
        {
            PartValue p => $"solid, {Core.Operations.Volumes.Showing(p.Part, volume => volume.Said($"{Round(volume.Value / (unit.Size * unit.Size * unit.Size))} {key}³"))}",
            SketchValue k => Holes.PointsOf(k.Sketch).Count is var points && points > 0 && k.Sketch.Faces().Count == 0
                ? $"sketch, {(points == 1 ? "1 point" : $"{points} points")}"
                : (k.Sketch.Faces().Count is var faces && faces == 1 ? $"sketch, {Area(k.Sketch.Area)}" : $"sketch, {faces} faces, {Area(k.Sketch.Area)}") +
                  (points == 0 ? "" : points == 1 ? ", 1 point" : $", {points} points"),
            // Off (D2, "Suppress"): what it hands on, which is its base's, not its own.
            OffValue off => $"off, {HandingOn(off, settings)}",
            _ => settings.Show(value),
        };
    }

    /// <summary>
    /// An error in full, as the inspector and a hover show it (D17): the message, then what to try, where, and Kerf's own
    /// words last, under the message, never in its place. A "not run" names the node whose failure is the cause, when the
    /// graph is given.
    /// </summary>
    public static string Explained(ErrorValue error, Graph? graph = null) =>
        string.Join("\n\n", new[]
        {
            Lines(error.Message, error.Try, error.Where, error.Detail, error.DetailCountsGiven, 1,
                  error.IsNotRun && error.Cause is { } cause && graph?.Find(cause) is { } place ? place.Node.Name ?? Tree.Label(graph, cause) : null),
        }.Concat(error.Warnings.Select(Explained))); // the warnings Kerf raised before it failed

    /// <summary>A warning in full, as <see cref="Explained(ErrorValue, Graph?)"/> shows an error; a grave one
    /// (<see cref="Notice.Grave"/>) labelled as being as serious as an error.</summary>
    public static string Explained(Notice warning) =>
        (warning.Grave ? GraveLabel + ": " : "") + Lines(warning.Message, warning.Try, warning.Where, warning.Detail, false, warning.Count, null);

    /// <summary>How a warning as serious as an error (<see cref="Notice.Grave"/>) is labelled wherever warnings are listed in
    /// words: the problems list, the assistants, the command line.</summary>
    public const string GraveLabel = "Warning, as serious as an error";

    /// <summary>The places a problem concerns, in words: the first few, and how many more.</summary>
    public static string Places(IReadOnlyList<Place> where) =>
        where.Count <= 4 ? string.Join("; ", where.Select(p => p.Description)) : $"{string.Join("; ", where.Take(3).Select(p => p.Description))}; and {where.Count - 3} more";

    /// <summary>
    /// How the places are labelled: "Where" for what Kerf named as at fault; "Given (Kerf named none)" for what the node
    /// was only given, so they're never read as the ones that failed (D17).
    /// </summary>
    public static string WhereLabel(IReadOnlyList<Place> where) =>
        where.Count > 0 && where.All(p => p.Source == PlaceSource.Given) ? "Given (Kerf named none)"
        : where.Count > 0 && where.All(p => p.Source is PlaceSource.WasSelected or PlaceSource.NowSelected or PlaceSource.Candidate) ? "Then and now"
        : "Where";

    /// <summary>
    /// How Kerf's words are labelled: "Kerf", or where they number a fillet's edges among those it was given while the
    /// message numbers them in the solid, "Kerf (numbering the edges among those given)", so the two aren't confused.
    /// </summary>
    public static string DetailLabel(bool countsGiven) => countsGiven ? "Kerf (numbering the edges among those given)" : "Kerf";

    /// <summary>A warning raised more than once, said once with how many times.</summary>
    public static string Counted(string message, int count) => count > 1 ? $"{message} ({count} times)" : message;

    private static string Lines(string message, string? tryThis, IReadOnlyList<Place> where, string? detail, bool countsGiven, int count, string? cause)
    {
        var lines = new List<string> { Counted(message, count) };
        if (cause is not null)
        {
            lines.Add($"Cause: {cause}, which failed.");
        }

        if (tryThis is not null)
        {
            lines.Add($"Try: {tryThis}");
        }

        if (where.Count > 0)
        {
            lines.Add($"{WhereLabel(where)}: {Places(where)}.");
        }

        if (!string.IsNullOrWhiteSpace(detail))
        {
            lines.Add($"{DetailLabel(countsGiven)}: {detail}");
        }

        return string.Join('\n', lines);
    }

    private static string Round(double x) =>
        Math.Abs(x) >= 100 ? x.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) : NumberValue.Format(Math.Round(x, 2));

    /// <summary>One argument as the graph shows it, written from the node it's for (a name hidden there reads
    /// <c>parent.name</c> or <c>root.name</c>, <see cref="Scopes"/>). A node with no name reads by its place, "node 3".
    /// A choice reads as its option's name where the parameter is given, else as its key.</summary>
    public static string Argument(Graph graph, Registry registry, NodeId? from, Argument argument, Parameter? parameter = null, bool nameBefore = false) => argument switch
    {
        NodeReference r => graph.Find(r.Node) is { } place
            ? (from is { } at ? Scopes.Write(graph, at, r.Node) : null) ?? place.Node.Name ?? Tree.Label(graph, r.Node)
            : "(a deleted node)",
        PathReference p => Argument(graph, registry, from, p.Root) + string.Concat(p.Steps.Select(st => st.ToString())),
        LoopVariable v => graph.Find(v.Loop) is { } loop ? $"pass of {loop.Node.Name ?? Tree.Label(graph, v.Loop)}" : "(a deleted loop)",
        Input i => $"input {i.Name}",
        // The sketch's own origin, as its text form names it (D11); its own axes as the tools read them back, or in the
        // inspector's words on the graph's row (D10).
        // Named by a sketch's own constraint or dimension (draft 37, no axis of an operation): x-axis, "the sketch's X axis".
        SketchFrame { IsAxis: true } f when parameter?.SketchAxesOf is null && from is { } inside && graph.Find(inside)?.Node is { } owner && Core.Sketching.SketchNodes.InSketchOnly(owner.Operation) =>
            nameBefore ? f.InSketch : f.InSketchWords,
        SketchFrame { IsAxis: true } f => nameBefore ? f.Text : f.Words,
        SketchFrame f => f.Part,
        // What it used was deleted (D2): the row says so, with what it was, where a value would be.
        Missing m => $"(missing: was {m.Was})",
        // A Choice node's value says what it offers too (D15), as the tools write it: M3 of M3, M4.
        Literal { Value: ChoiceValue { Of: { } of } c } => $"{c.Choice} of {string.Join(", ", of)}",
        Literal { Value: ChoiceValue c } => parameter?.Option(c.Choice)?.Name ?? c.Choice,
        // A number as it was typed, in its own unit (D8): "2 in", never what it is in millimetres.
        Literal { Value: NumberValue } n => Expressions.Number(n),
        Literal l => l.Value.Summary,
        Call c when Expressions.Is(c) || Literals.IsVector(c) => Expressions.Write(graph, from, c),
        // A plane moved along its normal, as the tools write it (D19): XY + 5 mm.
        // An axis taken from an edge or a face likewise, and which way it points.
        Call { Operation: PlaneArguments.Offset or PlaneArguments.AxisThrough or BuiltIn.AxisOfEdgeId or BuiltIn.AxisOfFaceId } c when PlaneArguments.Text(graph, registry, from, c, nameBefore) is { } plane => plane,
        // A selector in the tools' text, as they read it back (D19), for every input that takes one: edges and faces, and
        // the face or edge a plane or an axis is taken from.
        Selector s when nameBefore => Selectors.Written(graph, from, s),
        Selector s => Selector(graph, registry, from, s, nameBefore),
        // A list written in item by item (a polyline's points): for the tools in full, as they read it back; on the graph's row
        // how many, and any that has gone.
        ArgumentList list when nameBefore => Selectors.Written(graph, from, list),
        ArgumentList list => string.Join(", ", list.Items.OfType<Missing>().Select(m => $"(missing: was {m.Was})").Prepend($"{list.Items.Count} {parameter?.Item?.DisplayName.ToLowerInvariant() ?? "point"}{(list.Items.Count == 1 ? "" : "s")}")),
        Call c => $"{Commands.OperationOf(graph, registry, c.Operation)?.DisplayName ?? c.Operation} of " +
            string.Join(", ", c.Arguments.Select(a => Argument(graph, registry, from, a.Value, nameBefore: nameBefore))),
        _ => "?",
    };

    /// <summary>A selector, as its steps in words ("top edges", "edges › parallel to Z", or "no edges chosen yet" where
    /// it has no rule), of the shape it selects of, unless that is the node before, which the rail shows. A shape that
    /// was deleted reads as missing, with what it was.</summary>
    /// <param name="quiet">Whether the node before may be left out: where it is what the row's lead works on.</param>
    public static string Selector(Graph graph, Registry registry, NodeId? from, Selector selector, bool nameBefore = false, bool quiet = true)
    {
        var text = Selectors.Describe(selector.Steps, selector.Selects, graph);
        var shape = selector.Of;
        var before = from is { } at ? Tree.Before(graph, at) : null;
        if (!nameBefore && quiet && shape is NodeReference r && r.Node == before)
        {
            return text; // of the node before, which the rail shows
        }

        if ((BeforeText(graph, before, shape, nameBefore) ?? Argument(graph, registry, from, shape)) is not { Length: > 0 } s)
        {
            return text;
        }

        // With no rule yet (D7) the shape is said before "chosen yet": "no edges of plate chosen yet".
        return selector.Steps is null ? $"no {(selector.Selects == Core.Selection.Selects.Edges ? "edges" : "faces")} of {s} chosen yet" : $"{text} of {s}";
    }

    // A plain reference to the node before, written where it has no name: "the node before", never its place in the list,
    // which a node put between would make wrong (D1 of docs/format-4.md gives names on demand to avoid places). The
    // rail shows which node it is. Null for anything else, which is written as it is.
    private static string? BeforeText(Graph graph, NodeId? before, Argument argument, bool nameBefore) =>
        !nameBefore && argument is NodeReference r && r.Node == before && graph.Find(r.Node) is { Node.Name: null } ? "the node before" : null;
}
