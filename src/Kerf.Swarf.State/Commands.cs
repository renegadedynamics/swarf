using System.Globalization;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>
/// The commands (C15): pure functions from one state to the next. Each change to the graph is one undo step. A command
/// that changes nothing returns the same state, so the store can tell. Nodes can be anywhere in the tree: in blocks
/// (C8), or in a function's body.
/// </summary>
public static class Commands
{
    /// <summary>How many graphs undo keeps.</summary>
    public const int UndoDepth = 500;

    // ----- Changing the graph

    /// <summary>
    /// Sets the document's length unit (D8 of docs/format-4.md): what a bare number typed into a length means from now
    /// on, and what lengths are shown in. An edit to the document, undone as any is. No number already in the graph
    /// changes, since each keeps the unit it was typed in, so the model doesn't change either.
    /// </summary>
    public static AppState SetLengthUnit(AppState s, NumberUnit unit) =>
        s.Graph.Settings.Length == unit || !NumberUnit.DocumentLengths.Contains(unit)
            ? s
            : Edit(s, s.Graph with { Settings = s.Graph.Settings with { Length = unit } }, s.Selected);

    /// <summary>A new graph, one undo step later; the selection kept if its node survives.</summary>
    public static AppState Edit(AppState s, Graph graph, NodeId? select = null)
    {
        if (ReferenceEquals(graph, s.Graph))
        {
            return s;
        }

        // A maker's edit touches the nodes it changes: they lose the assistant's mark (C21). The assistant tools mark
        // the nodes they change after this, in the same undo step.
        graph = Marks.Touched(s.Graph, graph);

        var undo = s.History.Undo.Push(s.Graph);
        if (undo.Count > UndoDepth)
        {
            undo = undo.RemoveAt(0);
        }

        var editing = s.Editing is { } f && graph.Function(f) is null ? null : s.Editing;
        return s with
        {
            Graph = graph,
            History = new History(undo, SchematiqList.Empty<Graph>()),
            Selected = Keep(graph, select ?? s.Selected, editing),
            Picked = new HashSet<ElementRef>(),
            Editing = editing,
        };
    }

    /// <summary>An operation by id: a built-in, or one of the graph's functions (C8).</summary>
    public static Operation? OperationOf(Graph graph, Registry registry, string id) =>
        id.StartsWith(Function.Prefix, StringComparison.Ordinal) && graph.Function(id) is { } f ? Functions.AsOperation(f) : registry.Find(id);

    /// <summary>A new node of an operation, filled in as a maker would expect: its lead a reference to the node before it
    /// (D1 of docs/format-4.md: a default when the node is made, stored by id like any input), a selector of that node's
    /// top edges or faces where it needs some, and the parameters' defaults; and a flow node's blocks. A part it can't
    /// guess (a Boolean's tool) is left for the user, and shows as missing.</summary>
    /// <param name="op">The operation.</param>
    /// <param name="before">The node before the new one (<see cref="Tree.Before"/>), if there is one.</param>
    /// <param name="gives">The kind of value that node gives.</param>
    private static Node NewNode(Operation op, NodeId? before, ValueKind? gives)
    {
        var arguments = new List<(string, Argument)>();
        foreach (var p in op.Parameters)
        {
            if (DefaultArgument(p, before, gives) is { } argument)
            {
                arguments.Add((p.Name, argument));
            }
        }

        var version = op.Id.StartsWith(Function.Prefix, StringComparison.Ordinal) ? 1 : op.Version;
        var node = Node.Create(op.Id, version, [.. arguments]);
        node = Flow.BlocksOf(op.Id) is { Count: > 0 } blocks ? node.WithBlocks([.. blocks.Select(b => Block.Of(b))]) : node;

        // A new sketch starts as a 40 × 20 rectangle, fully constrained, to draw over (docs/sketch-nodes.md).
        return op.Id == Flow.Sketch && Core.Sketching.SketchNodes.WithText(node, Core.Sketching.Drawing.Rectangle) is ({ } sketch, null) ? sketch : node;
    }

    /// <summary>Adds a node of an operation after the selected node, in the same block (or at the end of what is being
    /// edited), and selects it.</summary>
    public static AppState AddNode(AppState s, Registry registry, string operation)
    {
        var op = OperationOf(s.Graph, registry, operation) ?? throw new ArgumentException($"No operation {operation}.", nameof(operation));
        if (s.SelectedNode is { } selected)
        {
            var node = NewNode(op, selected.Id, OperationOf(s.Graph, registry, selected.Operation)?.Output);
            return ExpandNew(Edit(s, Added(s.Graph.InsertAfter(selected.Id, node), registry, node.Id), node.Id), node);
        }

        var nodes = Tree.Nodes(s);
        var last = nodes.Count > 0 ? nodes[^1] : null;
        var added = NewNode(op, last?.Id, last is null ? null : OperationOf(s.Graph, registry, last.Operation)?.Output);
        var graph = s.Editing is { } f ? s.Graph.InsertIntoFunction(f, nodes.Count, added) : s.Graph.Append(added);
        return ExpandNew(Edit(s, Added(graph, registry, added.Id), added.Id), added);
    }

    // A graph with a new node in it, finished: its target filled in where its faces or sketch lead back to a solid
    // (C22), and any node named that now needs a name. A node put between two others leaves the one after it referring
    // to a node no longer directly before it, which its row must now name (D1): nothing else about that node changes.
    private static Graph Added(Graph graph, Registry registry, NodeId id) => Names.OnDemand(WithTarget(graph, registry, id, keepResult: false), registry);

    /// <summary>
    /// Adds a starter sketch (docs/sketch-nodes.md, part 3): a sketch node holding a rectangle, circle, polygon (of so many
    /// sides), slot or rounded rectangle, fully constrained, its sizes named dimensions; where a node would be added (after
    /// the selected node, or at the end of a block), selected. One undo step.
    /// </summary>
    public static AppState AddStarter(AppState s, Registry registry, string kind, int sides = 6, (NodeId Owner, string Block)? into = null)
    {
        var added = into is { } b ? AddInto(s, registry, Flow.Sketch, b.Owner, b.Block) : AddNode(s, registry, Flow.Sketch);
        if (added.Selected is not { } id || added.Graph.Find(id)?.Node is not { Operation: Flow.Sketch } node)
        {
            return s;
        }

        var empty = node.WithBlocks(Block.Of(Core.Sketching.SketchNodes.Nodes));
        var starter = Core.Sketching.SketchNodes.WithText(empty, Core.Sketching.Starters.Of(kind, sides)).Sketch!;
        var named = added.Graph.Replace(starter).EnsureNamed(id, kind.Split(' ')[^1].ToLowerInvariant());
        return added with { Graph = named };
    }

    /// <summary>Adds a node of an operation at the end of one of a node's blocks, and selects it.</summary>
    public static AppState AddInto(AppState s, Registry registry, string operation, NodeId owner, string block)
    {
        var op = OperationOf(s.Graph, registry, operation) ?? throw new ArgumentException($"No operation {operation}.", nameof(operation));
        if (s.Graph.Find(owner) is not { } place)
        {
            return s;
        }

        // The node before the new one: the block's last node; or, in an empty block, what the block starts from: the
        // owner itself in an if, a switch or a loop (what it works on, D3), else the node before the owner.
        var nodes = place.Node.Block(block)?.Nodes ?? SchematiqList.Empty<Node>();
        var before = nodes.Count > 0 ? nodes[^1].Id : Tree.Start(s.Graph, place.Node);
        var gives = before is { } b ? OperationOf(s.Graph, registry, s.Graph[b].Operation)?.Output : null;
        var node = NewNode(op, before, gives);
        return ExpandNew(Edit(s, Added(s.Graph.InsertInto(owner, block, nodes.Count, node), registry, node.Id), node.Id), node);
    }

    private static Argument? DefaultArgument(Parameter p, NodeId? before, ValueKind? gives)
    {
        switch (p.Kind)
        {
            // The lead, from the node before, whatever that gives: one that doesn't suit says so on the new node.
            // What an if or a loop works on (From) is of any kind.
            case ValueKind.Part or ValueKind.Sketch or ValueKind.Curve or ValueKind.List or ValueKind.Group or ValueKind.Boolean or ValueKind.Any
                when p.Lead && before is { } b:
                return new NodeReference(b);
            case ValueKind.Edges or ValueKind.Faces when p.Lead && gives == p.Kind && before is { } b:
                return new NodeReference(b);
            case ValueKind.Edges or ValueKind.Faces when before is { } b:
                var steps = p.DefaultSteps is { } given ? Core.Selection.SelectorSteps.Parse(given) : Selectors.Top;
                return Selectors.Inline(Selectors.Of(p.Kind), steps, new NodeReference(b));
            default:
                return p.Default is { } d ? Literals.Of(d) : null;
        }
    }

    /// <summary>
    /// Deletes a node, with its blocks. Inputs are references by id (D1 of docs/format-4.md), so no other node comes to
    /// use something else: the node after it is not handed the node before it, as "the node above" once handed it. An
    /// input of another node that used what is deleted is taken away, where that leaves its node saying what it needs
    /// ("Fillet needs Shape."): an input with no default, which is every solid, sketch and selection, and From.
    /// <para>
    /// An input with a default (a number, a vector, a condition) is not taken away: it would fall back to the default
    /// without a word, which is a result quietly shown as right. It keeps its reference, and its node says that what it
    /// used isn't in the graph, as it has until now. The delete of D2 (asked first, saying what becomes of every input)
    /// replaces both with F3b.
    /// </para>
    /// </summary>
    public static AppState DeleteNode(AppState s, NodeId id, Registry? registry = null)
    {
        if (s.Graph.Find(id) is not { } place)
        {
            return s;
        }

        registry ??= Registry.Default;
        var gone = new HashSet<NodeId>();
        void Collect(Node node)
        {
            gone.Add(node.Id);
            foreach (var inner in node.Blocks.SelectMany(b => b.Nodes))
            {
                Collect(inner);
            }
        }

        Collect(place.Node);
        var graph = s.Graph.Remove(id);
        foreach (var user in Tree.AllNodes(graph))
        {
            var arguments = Without(OperationOf(graph, registry, user.Operation), user.Arguments, gone, registry);
            if (!ReferenceEquals(arguments, user.Arguments))
            {
                graph = graph.Replace(user with { Arguments = arguments });
            }
        }

        // The next node in the same block, or the one before, or the block's owner.
        NodeId? next = place.Index + 1 < place.Nodes.Count ? place.Nodes[place.Index + 1].Id
            : place.Index > 0 ? place.Nodes[place.Index - 1].Id
            : place.Owners.Count > 0 ? place.Owners[^1].Owner.Id : null;
        return Edit(s, graph, next) with { Selected = next };
    }

    // Arguments without those that use a deleted node and have no default to fall back to quietly. A selector written
    // into an argument loses its own shape in the same way, and stays; an expression is one input, kept or taken whole.
    private static ISchematiqDictionary<string, Argument> Without(Operation? operation, ISchematiqDictionary<string, Argument> arguments,
                                                                 HashSet<NodeId> gone, Registry registry)
    {
        var result = arguments;
        foreach (var (name, argument) in arguments)
        {
            if (argument is Call call && Selectors.OfOperation(call.Operation) is not null)
            {
                var inner = Without(registry.Find(call.Operation), call.Arguments, gone, registry);
                if (!ReferenceEquals(inner, call.Arguments))
                {
                    result = result.SetItem(name, call with { Arguments = inner });
                }
            }
            else if (operation?.Parameter(name) is { Default: null } && Uses(argument, gone))
            {
                result = result.Remove(name);
            }
        }

        return result;
    }

    private static bool Uses(Argument argument, HashSet<NodeId> nodes) => argument switch
    {
        NodeReference r => nodes.Contains(r.Node),
        LoopVariable v => nodes.Contains(v.Loop),
        PathReference p => Uses(p.Root, nodes),
        Call c => c.Arguments.Values.Any(a => Uses(a, nodes)),
        _ => false,
    };

    // Moving a node, within a block or into and out of one, is Moves': no move leaves the graph invalid, and
    // references are written again to keep working.

    /// <summary>Why a node can't have a name, or null if it can. Names are optional, not blank, and unique where they
    /// live: in the node's object, or in the graph (C7, scoped names).</summary>
    public static string? CheckName(Graph graph, NodeId id, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null; // no name
        }

        var clash = graph.NameNeighbours(id).FirstOrDefault(r => r.Id != id && string.Equals(r.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (clash is not null)
        {
            var label = Tree.Label(graph, clash.Id);
            return $"{char.ToUpperInvariant(label[0])}{label[1..]} is already called \"{clash.Name}\".";
        }

        // A unit's word after a number is its unit (D8), so a node called in could never be used as 2 in would read.
        if (name.Trim().ToLowerInvariant() is "mm" or "cm" or "m" or "in" or "ft" or "deg" or "degrees")
        {
            return $"\"{name.Trim()}\" can't be a name: it's a unit, and 2 {name.Trim()} is read as a number in it.";
        }

        if (Scopes.Reserved(name.Trim()))
        {
            return $"\"{name.Trim()}\" can't be a name: references start from it, to reach out of a group.";
        }

        return name.Contains('.') || name.Contains('[') ? "A name can't have a dot or a bracket: they reach into groups and lists." : null;
    }

    public static AppState Rename(AppState s, NodeId id, string? name)
    {
        if (s.Graph.Find(id) is not { } place || CheckName(s.Graph, id, name) is not null)
        {
            return s;
        }

        var trimmed = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        return place.Node.Name == trimmed ? s : Edit(s, s.Graph.Replace(place.Node.WithName(trimmed)));
    }

    /// <summary>Sets one of a node's arguments (null removes it, so the parameter's default or a "missing" error shows).
    /// Given the registry, choosing to join, cut or intersect fills in a missing target as a new node would, in the same
    /// step.</summary>
    public static AppState SetArgument(AppState s, NodeId id, string parameter, Argument? argument, Registry? registry = null)
    {
        if (s.Graph.Find(id) is not { } place)
        {
            return s;
        }

        var node = place.Node;
        var current = node.Arguments.TryGetValue(parameter, out var a) ? a : null;
        if (Equals(current, argument))
        {
            return s;
        }

        var changed = argument is null
            ? node with { Arguments = node.Arguments.Remove(parameter) }
            : node.WithArgument(parameter, argument);
        var graph = s.Graph.Replace(changed);
        // A node the new input refers to is named if the row must name it (D1 of docs/format-4.md), in this step.
        return Edit(s, Names.OnDemand(registry is null ? graph : WithTarget(graph, registry, id, keepResult: true), registry ?? Registry.Default));
    }

    // ----- Joining, cutting or intersecting (Extrude, Extrude sketch and Revolve: owner, 16 November 2026)

    /// <summary>
    /// Gives a node that can join, cut or intersect, and has no target, the solid its faces or sketch came from: through
    /// selectors (inline or nodes of their own) and sketches placed on faces. A new node (keepResult false) is then set to
    /// join, as most extrusions and revolutions are; with no such solid it stays a new solid, for the maker to choose.
    /// Never a guess: if the faces or sketch don't lead back to a solid, nothing is filled in.
    /// </summary>
    private static Graph WithTarget(Graph graph, Registry registry, NodeId id, bool keepResult)
    {
        var node = graph[id];
        var parameters = OperationOf(graph, registry, node.Operation)?.Parameters ?? [];
        // A target used only when combining (C22), or a solid that's always used, filled from the sketch (a hole node's).
        var target = parameters.FirstOrDefault(p => p.OnlyWhen is not null && p.Kind == ValueKind.Part) ?? parameters.FirstOrDefault(p => p.FilledFromSketch);
        if (target is null || node.Arguments.ContainsKey(target.Name))
        {
            return graph;
        }

        // The faces or sketch it is made from; for a copy of a solid (mirror, pattern), the solid itself: joined to its copies.
        var from = node.Arguments.GetValueOrDefault("faces") ?? node.Arguments.GetValueOrDefault("sketch") ?? node.Arguments.GetValueOrDefault("shape");
        // The solid may be an if, a switch or a loop the node is in: a reference to it means what its block works on, so
        // the target follows a later change of From and, in a loop, is each pass's running result.
        if (from is null || SolidBehind(graph, registry, id, from, 0) is not { } solid ||
            !Tree.Visible(graph, id).Any(v => v.Node.Id == solid && (!v.Owner || Flow.TakesFrom(v.Node.Operation))))
        {
            return graph;
        }

        var (named, argument) = SolidFrom(graph, registry, solid, id);
        var changed = named[id].WithArgument(target.Name, argument);
        if (!keepResult && target.OnlyWhen is { } when)
        {
            changed = changed.WithArgument(when.Choice, new Literal(new ChoiceValue(when.Options[0])));
        }

        return named.Replace(changed);
    }

    /// <summary>
    /// For the assistant's tools, after it has set a new node's arguments (<paramref name="given"/> says which, by name):
    /// the target worked out again from the faces or sketch it gave, unless it gave a target; and joining, unless it said
    /// what to do. A target given with no result joins. A hole node's solid is worked out again the same way.
    /// </summary>
    public static AppState Retarget(AppState s, Registry registry, NodeId id, Func<string, bool> given)
    {
        if (s.Graph.Find(id) is not { } place || OperationOf(s.Graph, registry, place.Node.Operation)?.Parameters is not { } parameters ||
            (parameters.FirstOrDefault(p => p.OnlyWhen is not null && p.Kind == ValueKind.Part) ?? parameters.FirstOrDefault(p => p.FilledFromSketch)) is not
                { } target)
        {
            return s;
        }

        var node = place.Node;
        var targetGiven = given(target.Name);
        var resultGiven = target.OnlyWhen is not { } when || given(when.Choice);
        if (!targetGiven)
        {
            node = node with { Arguments = node.Arguments.Remove(target.Name) };
        }

        if (!resultGiven && target.OnlyWhen is { } choice)
        {
            node = node with { Arguments = node.Arguments.Remove(choice.Choice) };
            if (targetGiven)
            {
                node = node.WithArgument(choice.Choice, new Literal(new ChoiceValue(choice.Options[0])));
            }
        }

        var graph = s.Graph.Replace(node);
        graph = targetGiven ? graph : WithTarget(graph, registry, id, keepResult: resultGiven);
        return graph.Equals(s.Graph) ? s : Edit(s, graph);
    }

    /// <summary>
    /// The node whose solid an argument of node <paramref name="at"/> comes from, if it comes from one, as a reference
    /// from <paramref name="at"/> names it. That is an if, a switch or a loop holding <paramref name="at"/> where the
    /// argument refers to it and it works on a solid: it means its From, or a loop's running result, and the node its
    /// From names would be only the first pass's solid (D3 of docs/format-4.md).
    /// </summary>
    private static NodeId? SolidBehind(Graph graph, Registry registry, NodeId at, Argument argument, int depth)
    {
        if (depth > 20)
        {
            return null; // a chain this long isn't one a maker built on purpose
        }

        return argument switch
        {
            Call c when Selectors.OfOperation(c.Operation) is not null && c.Arguments.TryGetValue("shape", out var shape) => SolidBehind(graph, registry, at, shape, depth + 1),
            NodeReference r when graph.Find(r.Node) is { } place && Flow.TakesFrom(place.Node.Operation) && References.Holds(graph, r.Node, at) => Owner(r.Node),
            NodeReference r when graph.Find(r.Node) is not null => SolidOf(r.Node),
            _ => null,
        };

        // An owner's From is followed only to learn what it works on (Tree.Meant): a solid, and the owner is the answer;
        // faces or a sketch, and the solid behind them, outside the owner, is. With no From, nothing is known.
        NodeId? Owner(NodeId owner)
        {
            if (Tree.Meant(graph, at, owner) is not { } meant || SolidOf(meant) is not { } solid)
            {
                return null;
            }

            return IsSolid(meant) ? owner : solid;
        }

        bool IsSolid(NodeId source) =>
            graph.Find(source)?.Node is { } node && (OperationOf(graph, registry, node.Operation)?.Output == ValueKind.Part || node.Operation == Flow.Group);

        NodeId? SolidOf(NodeId source)
        {
            if (graph.Find(source)?.Node is not { } node)
            {
                return null; // a reference to a node that isn't in the graph: its node says so
            }

            if (OperationOf(graph, registry, node.Operation)?.Output == ValueKind.Part)
            {
                return source;
            }

            if (node.Operation == Flow.Group)
            {
                // A group's solid is its shape's (Flow.ShapeOf).
                return Flow.ShapeOf(node, registry.Find) is { } made ? SolidOf(made.Id) : null;
            }

            if (Selectors.OfOperation(node.Operation) is not null && node.Arguments.TryGetValue("shape", out var shape))
            {
                return SolidBehind(graph, registry, source, shape, depth + 1);
            }

            return node.Operation == "sketch.on-face" && node.Arguments.TryGetValue("face", out var face) ? SolidBehind(graph, registry, source, face, depth + 1) : null;
        }
    }

    /// <summary>Points an argument at another node it can see, naming that node first if it has no name (C7: a reference
    /// shows the name), in one undo step.</summary>
    public static AppState Reference(AppState s, Registry registry, NodeId id, string parameter, NodeId target, IReadOnlyList<PathStep>? path = null)
    {
        if (s.Graph.Find(id) is null || s.Graph.Find(target) is null || !Tree.Visible(s.Graph, id).Any(v => v.Node.Id == target))
        {
            return s;
        }

        // The target is named if the node's row will have to name it (Names.OnDemand): always for a path into it, and
        // for a plain reference unless it is the node before, in an input the rail shows.
        Argument reference = path is { Count: > 0 } ? new PathReference(new NodeReference(target), path.ToSchematiqList()) : new NodeReference(target);
        var node = s.Graph[id].WithArgument(parameter, reference);
        return Edit(s, Names.OnDemand(s.Graph.Replace(node), registry));
    }

    // ----- Parameters, cases and functions (C8)

    /// <summary>Marks a number node as one of the graph's parameters, or not.</summary>
    public static AppState SetParameter(AppState s, NodeId id, bool parameter) =>
        s.Graph.Find(id) is { } place && place.Node.IsParameter != parameter ? Edit(s, s.Graph.Replace(place.Node with { IsParameter = parameter })) : s;

    /// <summary>Adds a case to a switch, before its default; nothing if the case is there already.</summary>
    public static AppState AddCase(AppState s, NodeId id, string key)
    {
        if (s.Graph.Find(id) is not { } place || string.IsNullOrWhiteSpace(key) || place.Node.Block(Flow.CasePrefix + key.Trim()) is not null)
        {
            return s;
        }

        var node = place.Node;
        var cases = node.Blocks.Where(b => b.Name != Flow.Default).Append(Block.Of(Flow.CasePrefix + key.Trim()));
        var blocks = node.Block(Flow.Default) is { } d ? cases.Append(d) : cases;
        return Edit(s, s.Graph.Replace(node with { Blocks = blocks.ToSchematiqList() }));
    }

    public static AppState RemoveBlock(AppState s, NodeId id, string block) =>
        s.Graph.Find(id) is { } place && place.Node.Block(block) is not null
            ? Edit(s, s.Graph.Replace(place.Node with { Blocks = place.Node.Blocks.Where(b => b.Name != block).ToSchematiqList() }))
            : s;

    /// <summary>A new function (C8), with one input, a solid, and no nodes yet; editing it starts.</summary>
    public static AppState NewFunction(AppState s, string name)
    {
        var stem = new string([.. name.ToLowerInvariant().Where(char.IsLetterOrDigit)]);
        stem = stem.Length == 0 ? "function" : stem;
        var id = Function.Prefix + stem;
        for (var n = 2; s.Graph.Function(id) is not null; n++)
        {
            id = Function.Prefix + stem + n.ToString(CultureInfo.InvariantCulture);
        }

        var function = new Function(id, name, SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)), SchematiqList.Empty<Node>());
        return Edit(s, s.Graph.WithFunction(function)) with { Editing = id, Selected = null };
    }

    /// <summary>Edits a function's body (or the graph again, with null), previewed with its first call.</summary>
    public static AppState EditFunction(AppState s, string? id) =>
        s.Editing == id || (id is not null && s.Graph.Function(id) is null)
            ? s
            : s with { Editing = id, Selected = null, Picked = new HashSet<ElementRef>(), PreviewWith = null };

    /// <summary>Previews the function being edited with a call's inputs, or with <see cref="Tree.Defaults"/>.</summary>
    public static AppState PreviewWith(AppState s, NodeId? choice) => s.PreviewWith == choice ? s : s with { PreviewWith = choice };

    /// <summary>
    /// Renames a function, or changes its inputs. Inputs' names are how calls give them and the body uses them, so they
    /// must be there and unique (a file with two alike is refused), and calls follow: a renamed input (one whose place
    /// is kept) is renamed in every call and in the body, and a removed one's argument leaves its calls, since a call
    /// giving an input its function hasn't got is refused on opening too. A body's use of a removed input stays, and is
    /// its node's error.
    /// </summary>
    public static AppState SetFunction(AppState s, Function function)
    {
        if (s.Graph.Function(function.Id) is not { } old || old == function ||
            function.Inputs.Any(i => string.IsNullOrWhiteSpace(i.Name)) ||
            function.Inputs.Select(i => i.Name).Distinct(StringComparer.Ordinal).Count() != function.Inputs.Count)
        {
            return s;
        }

        var renamed = old.Inputs.Count == function.Inputs.Count
            ? old.Inputs.Zip(function.Inputs).Where(p => p.First.Name != p.Second.Name).ToDictionary(p => p.First.Name, p => p.Second.Name, StringComparer.Ordinal)
            : [];
        var kept = function.Inputs.Select(i => i.Name).ToHashSet(StringComparer.Ordinal);
        var graph = s.Graph.WithFunction(renamed.Count == 0 ? function : function with { Body = WithInputsRenamed(function.Body, renamed) });
        foreach (var call in Tree.AllNodes(graph).Where(n => n.Operation == function.Id).ToList())
        {
            var arguments = call.Arguments
                .Select(a => (Name: renamed.GetValueOrDefault(a.Key, a.Key), Argument: a.Value))
                .Where(a => kept.Contains(a.Name))
                .ToSchematiqDictionary(a => a.Name, a => a.Argument, StringComparer.Ordinal);
            if (!arguments.SequenceEqual(call.Arguments))
            {
                graph = graph.Replace(call with { Arguments = arguments });
            }
        }

        return Edit(s, graph);
    }

    private static ISchematiqList<Node> WithInputsRenamed(ISchematiqList<Node> nodes, IReadOnlyDictionary<string, string> renamed)
    {
        Argument Renamed(Argument a) => a switch
        {
            Input i when renamed.TryGetValue(i.Name, out var name) => new Input(name),
            PathReference p => p with { Root = Renamed(p.Root) },
            Call c => c with { Arguments = c.Arguments.ToSchematiqDictionary(x => x.Key, x => Renamed(x.Value), StringComparer.Ordinal) },
            _ => a,
        };

        return nodes.Select(n => n with
        {
            Arguments = n.Arguments.ToSchematiqDictionary(x => x.Key, x => Renamed(x.Value), StringComparer.Ordinal),
            Blocks = n.Blocks.Select(b => b with { Nodes = WithInputsRenamed(b.Nodes, renamed) }).ToSchematiqList(),
        }).ToSchematiqList();
    }

    /// <summary>
    /// The graph as it now is on disk, changed outside Swarf (by the swarf command line, say), taken in as one undo
    /// step and counted as saved. Not a maker's edit: the assistant's marks in it stay (C21).
    /// </summary>
    public static AppState Reloaded(AppState s, Graph graph)
    {
        var undo = s.History.Undo.Push(s.Graph);
        if (undo.Count > UndoDepth)
        {
            undo = undo.RemoveAt(0);
        }

        var editing = s.Editing is { } f && graph.Function(f) is null ? null : s.Editing;
        return s with
        {
            Graph = graph,
            Saved = graph,
            History = new History(undo, SchematiqList.Empty<Graph>()),
            Selected = Keep(graph, s.Selected, editing),
            Picked = new HashSet<ElementRef>(),
            Editing = editing,
        };
    }

    /// <summary>Accepts an assistant's node as it is: its mark goes (C21).</summary>
    public static AppState Accept(AppState s, NodeId id) =>
        s.Graph.Find(id) is { Node.ByAssistant: true } ? Edit(s, Marks.Set(s.Graph, [id], byAssistant: false)) : s;

    /// <summary>Accepts every node an assistant added or changed.</summary>
    public static AppState AcceptAll(AppState s) =>
        Marks.Marked(s.Graph) is { Count: > 0 } marked ? Edit(s, Marks.Set(s.Graph, marked, byAssistant: false)) : s;

    // ----- Undo and redo

    public static AppState Undo(AppState s)
    {
        if (!s.CanUndo)
        {
            return s;
        }

        var previous = s.History.Undo[^1];
        var editing = s.Editing is { } f && previous.Function(f) is null ? null : s.Editing;
        return s with
        {
            Graph = previous,
            History = new History(s.History.Undo.RemoveAt(s.History.Undo.Count - 1), s.History.Redo.Push(s.Graph)),
            Selected = Keep(previous, s.Selected, editing),
            Picked = new HashSet<ElementRef>(),
            Editing = editing,
        };
    }

    public static AppState Redo(AppState s)
    {
        if (!s.CanRedo)
        {
            return s;
        }

        var next = s.History.Redo[^1];
        var editing = s.Editing is { } f && next.Function(f) is null ? null : s.Editing;
        return s with
        {
            Graph = next,
            History = new History(s.History.Undo.Push(s.Graph), s.History.Redo.RemoveAt(s.History.Redo.Count - 1)),
            Selected = Keep(next, s.Selected, editing),
            Picked = new HashSet<ElementRef>(),
            Editing = editing,
        };
    }

    // ----- Selection

    // Selecting a node outside the sketch leaves sketch mode; the sketch, or one of its nodes, keeps it (selected in the
    // view too).
    public static AppState Select(AppState s, NodeId? id) =>
        s.Selected == id || (id is { } i && s.Graph.Find(i) is null)
            ? s
            : s with
            {
                Selected = id, Picked = new HashSet<ElementRef>(), Inspecting = null, Sketching = SketchCommands.Selected(s, id),
                View = s.View with
                {
                    Focus = s.View.Focus is { } focus && !Inside(s.Graph, id, focus) ? null : s.View.Focus,
                    Exploded = s.View.Exploded is { } e && id != e.Of && !Inside(s.Graph, id, e.Of) ? null : s.View.Exploded,
                },
            };

    /// <summary>Focuses (docs/picking-and-seeing.md) on the selected node's shape among the others of a list or group
    /// shown round it, ghosted; or, given null, shows them all again.</summary>
    public static AppState Focus(AppState s, NodeId? among) => among is null ? Unfocus(s) : View(s, v => v with { Focus = among });

    /// <summary>Leaves focus: the list or group it was among is selected again, so every shape in it shows, solid.</summary>
    public static AppState Unfocus(AppState s) => s.View.Focus is { } among ? Select(View(s, v => v with { Focus = null }), among) : s;

    /// <summary>Shows what one of the selected node's inline selectors selects (null: the node's result again).</summary>
    public static AppState Inspect(AppState s, string? parameter) => s.Inspecting == parameter ? s : s with { Inspecting = parameter, Picked = new HashSet<ElementRef>() };

    /// <summary>Selects the node a number of places away from the selected one, in reading order, the nodes of expanded
    /// blocks included (the first or last if none is selected).</summary>
    public static AppState SelectBy(AppState s, int by)
    {
        var flat = Tree.Showing(s);
        if (flat.Count == 0)
        {
            return s;
        }

        var at = s.SelectedNode is { } r ? flat.ToList().FindIndex(x => x.Id == r.Id) : -1;
        var index = at >= 0 ? at + by : by > 0 ? 0 : flat.Count - 1;
        return Select(s, flat[Math.Clamp(index, 0, flat.Count - 1)].Id);
    }

    public static AppState Pick(AppState s, IReadOnlySet<ElementRef> picked) => s with { Picked = picked };

    // ----- Folding (C8): which nodes' blocks the graph shows

    /// <summary>Expands the nodes that hold the selected node, so it's never hidden in a collapsed block, however it was
    /// selected (a pick, an error, the node picker, an assistant, undo). The store does this after every command.</summary>
    public static AppState Reveal(AppState s)
    {
        if (s.Selected is not { } id || s.Graph.Find(id) is not { Owners.Count: > 0 } place ||
            place.Owners.All(o => s.Expanded.Contains(o.Owner.Id)))
        {
            return s;
        }

        var expanded = new HashSet<NodeId>(s.Expanded);
        expanded.UnionWith(place.Owners.Select(o => o.Owner.Id));
        return s with { Expanded = expanded };
    }

    /// <summary>Shows or hides a node's blocks. Collapsing the node that holds the selected node selects it instead, so the
    /// selection stays in sight.</summary>
    public static AppState Expand(AppState s, NodeId id, bool expanded)
    {
        if (s.Expanded.Contains(id) == expanded || s.Graph.Find(id) is not { Node.Blocks.Count: > 0 })
        {
            return s;
        }

        var set = new HashSet<NodeId>(s.Expanded);
        if (expanded)
        {
            set.Add(id);
            return s with { Expanded = set };
        }

        set.Remove(id);
        var folded = s with { Expanded = set };
        return Inside(s.Graph, s.Selected, id) ? Select(folded, id) : folded;
    }

    public static AppState Toggle(AppState s, NodeId id) => Expand(s, id, !s.Expanded.Contains(id));

    /// <summary>Every node's blocks shown, in what's being edited (the graph, or a function).</summary>
    public static AppState ExpandAll(AppState s)
    {
        var set = new HashSet<NodeId>(s.Expanded);
        set.UnionWith(Tree.Flat(s).Where(r => r.Blocks.Count > 0).Select(r => r.Id));
        return set.Count == s.Expanded.Count ? s : s with { Expanded = set };
    }

    /// <summary>Every node collapsed; a selected node inside a block gives way to the outermost node holding it.</summary>
    public static AppState CollapseAll(AppState s)
    {
        var folded = s.Expanded.Count == 0 ? s : s with { Expanded = new HashSet<NodeId>() };
        return s.Selected is { } id && s.Graph.Find(id) is { Owners.Count: > 0 } place ? Select(folded, place.Owners[0].Owner.Id) : folded;
    }

    /// <summary>The Left key in the graph, as in a tree: collapses the selected node if it's expanded, or else selects
    /// the node holding it.</summary>
    public static AppState CollapseOrUp(AppState s)
    {
        if (s.Selected is not { } id || s.Graph.Find(id) is not { } place)
        {
            return s;
        }

        return s.Expanded.Contains(id) && place.Node.Blocks.Count > 0 ? Expand(s, id, false)
            : place.Owners.Count > 0 ? Select(s, place.Owners[^1].Owner.Id)
            : s;
    }

    /// <summary>Whether a node is inside another's blocks, at any depth.</summary>
    private static bool Inside(Graph graph, NodeId? node, NodeId owner) =>
        node is { } r && graph.Find(r) is { } place && place.Owners.Any(o => o.Owner.Id == owner);

    /// <summary>A node just added with blocks to fill starts expanded.</summary>
    // A new node with blocks opens, to fill; a sketch doesn't, as it's filled by drawing in the view (docs/sketch-nodes.md).
    private static AppState ExpandNew(AppState s, Node node) =>
        node.Blocks.Count > 0 && node.Operation != Flow.Sketch && !s.Expanded.Contains(node.Id) ? s with { Expanded = new HashSet<NodeId>(s.Expanded) { node.Id } } : s;

    // ----- Selectors from picks (C14)

    /// <summary>The argument for a solid, seen from a node: a reference to its node, which is named first (C7) unless
    /// it is the node before, which a row doesn't need to name (D1 of docs/format-4.md).</summary>
    private static (Graph Graph, Argument Argument) SolidFrom(Graph graph, Registry registry, NodeId source, NodeId node)
    {
        if (Tree.Before(graph, node) == source)
        {
            return (graph, new NodeReference(source));
        }

        var named = graph.EnsureNamed(source, OperationOf(graph, registry, graph[source].Operation)?.NameStem ?? "node");
        return (named, new NodeReference(source));
    }

    /// <summary>
    /// Adds a node of an operation that works on a selection (a fillet, a chamfer, an extrusion, or a selector node
    /// itself) straight after the node whose solid the picks were made on, selecting with these steps. It works on that
    /// node's solid, by reference. The node that came straight after and worked on that solid then works on the new
    /// node's result instead, where its input can take what the new node gives, as inserting a step in a chain should:
    /// that one node, on purpose, and no other (the timeline of D2 in docs/format-4.md is F3b's).
    /// </summary>
    public static AppState AddForSelection(AppState s, Registry registry, string operation, SelectorOf of, SelectorSteps steps, string fingerprint, NodeId source)
    {
        var op = registry.Find(operation) ?? throw new ArgumentException($"No operation {operation}.", nameof(operation));
        if (s.Graph.Find(source) is null)
        {
            return s;
        }

        Node node;
        if (Selectors.OfOperation(operation) is not null)
        {
            node = Node.Create(op.Id, op.Version, ("shape", new NodeReference(source)), ("steps", new Literal(new TextValue(steps.ToString()))),
                             ("fingerprint", new Literal(new TextValue(fingerprint))));
        }
        else
        {
            var arguments = new List<(string, Argument)>();
            foreach (var p in op.Parameters)
            {
                // Its own kind or one it also takes: a sweep's path is a curve or edges.
                if (p.Kind != ValueKind.Any && p.Accepts(of == SelectorOf.Edges ? ValueKind.Edges : ValueKind.Faces))
                {
                    arguments.Add((p.Name, Selectors.Inline(of, steps, new NodeReference(source), fingerprint)));
                }
                else if (p.Kind == ValueKind.Part && p.Lead)
                {
                    arguments.Add((p.Name, new NodeReference(source)));
                }
                else if (p.Default is { } d)
                {
                    arguments.Add((p.Name, Literals.Of(d)));
                }
            }

            node = Node.Create(op.Id, op.Version, [.. arguments]);
        }

        var graph = s.Graph.InsertAfter(source, node);

        // The one node below: where it worked on the solid picked on, as the node before it, it works on the new node.
        var place = graph.Find(node.Id)!;
        if (place.Index + 1 < place.Nodes.Count)
        {
            graph = Following(graph, registry, place.Nodes[place.Index + 1], source, node.Id, op.Output);
        }

        return Edit(s, Added(graph, registry, node.Id), node.Id);
    }

    // A node whose joining inputs referred to one node, referring to another, where the input can take what that gives:
    // edges are never handed to an input that works on a solid. A group, a list or a sketch works on the node before
    // it through its first node (Tree.Joined), so that follows too.
    private static Graph Following(Graph graph, Registry registry, Node node, NodeId was, NodeId now, ValueKind gives)
    {
        var follows = Tree.WithLeads(graph, registry, node, (r, p) => r.Node == was && p.Accepts(gives) ? new NodeReference(now) : r);
        graph = ReferenceEquals(follows, node) ? graph : graph.Replace(follows);
        if (!Flow.TakesFrom(node.Operation))
        {
            foreach (var block in node.Blocks.Where(b => b.Nodes.Count > 0))
            {
                graph = Following(graph, registry, block.Nodes[0], was, now, gives);
            }
        }

        return graph;
    }

    /// <summary>Uses a selection for one of a node's parameters: an inline selector of the solid the picks were made on.</summary>
    public static AppState UseSelection(AppState s, Registry registry, NodeId node, string parameter, SelectorOf of, SelectorSteps steps, string fingerprint, NodeId source)
    {
        if (s.Graph.Find(node) is null || !Tree.Visible(s.Graph, node).Any(v => v.Node.Id == source && !v.Owner))
        {
            return s; // a node can only use a solid it can see (C7)
        }

        var changed = s.Graph[node].WithArgument(parameter, Selectors.Inline(of, steps, new NodeReference(source), fingerprint));
        return Edit(s, Names.OnDemand(s.Graph.Replace(changed), registry));
    }

    /// <summary>Gives a selector (a selector node's, or an inline one in a parameter) new steps and fingerprint.</summary>
    public static AppState SetSteps(AppState s, NodeId node, string? parameter, SelectorSteps steps, string fingerprint)
    {
        if (s.Graph.Find(node) is not { } place)
        {
            return s;
        }

        var r = place.Node;
        var stepsArgument = new Literal(new TextValue(steps.ToString()));
        var fingerprintArgument = new Literal(new TextValue(fingerprint));
        if (parameter is null)
        {
            return Edit(s, s.Graph.Replace(r.WithArgument("steps", stepsArgument).WithArgument("fingerprint", fingerprintArgument)));
        }

        if (!r.Arguments.TryGetValue(parameter, out var a) || a is not Call call)
        {
            return s;
        }

        var updated = call with { Arguments = call.Arguments.SetItem("steps", stepsArgument).SetItem("fingerprint", fingerprintArgument) };
        return Equals(updated, call) ? s : Edit(s, s.Graph.Replace(r.WithArgument(parameter, updated)));
    }

    // ----- How the model is shown (not undone)

    public static AppState View(AppState s, Func<ViewOptions, ViewOptions> change)
    {
        var view = change(s.View);
        return view == s.View ? s : s with { View = view };
    }

    /// <summary>Peels a face away, so what is behind it shows.</summary>
    public static AppState Peel(AppState s, ElementRef face) =>
        face.Kind != ElementKind.Face || s.View.Peeled.Contains(face) ? s : View(s, v => v with { Peeled = new HashSet<ElementRef>(v.Peeled) { face } });

    /// <summary>Isolates faces: peels away every other face of their solid (which has <paramref name="faceCount"/>).</summary>
    public static AppState Isolate(AppState s, IReadOnlyCollection<ElementRef> faces, int faceCount)
    {
        var kept = faces.Where(f => f.Kind == ElementKind.Face).ToList();
        if (kept.Count == 0 || kept.Select(f => f.Item).Distinct().Count() != 1)
        {
            return s;
        }

        var item = kept[0].Item;
        var peeled = Enumerable.Range(0, faceCount).Select(i => new ElementRef(item, ElementKind.Face, i)).Except(kept).ToHashSet();
        return View(s, v => v with { Peeled = peeled });
    }

    /// <summary>Shows everything again: every face peeled away, and the shapes ghosted round a focused one.</summary>
    public static AppState ShowAll(AppState s) =>
        s.View.Peeled.Count == 0 && s.View.Focus is null ? s : Unfocus(View(s, v => v with { Peeled = new HashSet<ElementRef>() }));

    // ----- Files

    /// <summary>A new, empty graph. Undo doesn't reach back into another document.</summary>
    public static AppState New() => AppState.Empty;

    /// <summary>A graph opened, with its nodes expanded as they were when it was last looked at (<see cref="Folding"/>);
    /// collapsed otherwise.</summary>
    public static AppState Opened(Graph graph, string fileName, IReadOnlySet<NodeId>? expanded = null) => AppState.Empty with
    {
        Graph = graph,
        Saved = graph,
        FileName = fileName,
        Selected = graph.Nodes.Count > 0 ? graph.Nodes[^1].Id : null,
        Expanded = expanded ?? new HashSet<NodeId>(),
    };

    public static AppState Saved(AppState s, string fileName) => s with { Saved = s.Graph, FileName = fileName };

    // ----- Results, from the store's evaluation

    /// <summary>Results for a graph; ignored if the graph has changed since (a newer evaluation is on its way).</summary>
    public static AppState WithResults(AppState s, Graph graph, IReadOnlyDictionary<NodeId, Value> results, bool evaluating) =>
        ReferenceEquals(graph, s.Graph) ? s with { Results = results, ResultsOf = graph, Evaluating = evaluating } : s;

    private static NodeId? Keep(Graph graph, NodeId? id, string? editing)
    {
        if (id is { } i && graph.Find(i) is { } place && place.Function?.Id == editing)
        {
            return i;
        }

        var nodes = editing is { } f && graph.Function(f) is { } fn ? fn.Body : graph.Nodes;
        return nodes.Count > 0 ? nodes[^1].Id : null;
    }
}
