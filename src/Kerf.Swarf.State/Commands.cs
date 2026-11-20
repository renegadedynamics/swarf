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

    /// <summary>A new node of an operation, filled in as a maker would expect: the node above where the operation takes it,
    /// a selector of the top edges or faces where it needs some, and the parameters' defaults; and a flow node's blocks.
    /// A part it can't guess (a Boolean's tool) is left for the user, and shows as missing.</summary>
    private static Node NewNode(Operation op, ValueKind? above, bool hasAbove)
    {
        var arguments = new List<(string, Argument)>();
        foreach (var p in op.Parameters)
        {
            if (DefaultArgument(p, above, hasAbove) is { } argument)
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
            var node = NewNode(op, OperationOf(s.Graph, registry, selected.Operation)?.Output, hasAbove: true);
            return ExpandNew(Edit(s, WithTarget(s.Graph.InsertAfter(selected.Id, node), registry, node.Id, keepResult: false), node.Id), node);
        }

        var nodes = Tree.Nodes(s);
        var last = nodes.Count > 0 ? OperationOf(s.Graph, registry, nodes[^1].Operation)?.Output : null;
        var added = NewNode(op, last, nodes.Count > 0);
        var graph = s.Editing is { } f ? s.Graph.InsertIntoFunction(f, nodes.Count, added) : s.Graph.Append(added);
        return ExpandNew(Edit(s, WithTarget(graph, registry, added.Id, keepResult: false), added.Id), added);
    }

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

        var nodes = place.Node.Block(block)?.Nodes ?? SchematiqList.Empty<Node>();
        var aboveId = nodes.Count > 0 ? nodes[^1].Id : Tree.Above(s.Graph, owner);
        var above = aboveId is { } a ? OperationOf(s.Graph, registry, s.Graph[a].Operation)?.Output : null;
        var node = NewNode(op, above, aboveId is not null);
        return ExpandNew(Edit(s, WithTarget(s.Graph.InsertInto(owner, block, nodes.Count, node), registry, node.Id, keepResult: false), node.Id), node);
    }

    private static Argument? DefaultArgument(Parameter p, ValueKind? above, bool hasAbove)
    {
        switch (p.Kind)
        {
            case ValueKind.Part or ValueKind.Sketch or ValueKind.Curve or ValueKind.List or ValueKind.Group or ValueKind.Boolean when p.Lead && hasAbove:
                return Above.Instance;
            case ValueKind.Edges or ValueKind.Faces when p.Lead && above == p.Kind:
                return Above.Instance;
            case ValueKind.Edges or ValueKind.Faces when hasAbove:
                var steps = p.DefaultSteps is { } given ? Core.Selection.SelectorSteps.Parse(given) : Selectors.Top;
                return Selectors.Inline(Selectors.Of(p.Kind), steps, Above.Instance);
            default:
                return p.Default is { } d ? Literals.Of(d) : null;
        }
    }

    public static AppState DeleteNode(AppState s, NodeId id)
    {
        if (s.Graph.Find(id) is not { } place)
        {
            return s;
        }

        // The next node in the same block, or the one before, or the block's owner.
        NodeId? next = place.Index + 1 < place.Nodes.Count ? place.Nodes[place.Index + 1].Id
            : place.Index > 0 ? place.Nodes[place.Index - 1].Id
            : place.Owners.Count > 0 ? place.Owners[^1].Owner.Id : null;
        return Edit(s, s.Graph.Remove(id), next) with { Selected = next };
    }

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
        return Edit(s, registry is null ? graph : WithTarget(graph, registry, id, keepResult: true));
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
        if (from is null || SolidBehind(graph, registry, id, from, 0) is not { } solid || !Tree.Visible(graph, id).Any(v => v.Node.Id == solid && !v.Owner))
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

    /// <summary>The node whose solid an argument of node <paramref name="at"/> comes from, if it comes from one.</summary>
    private static NodeId? SolidBehind(Graph graph, Registry registry, NodeId at, Argument argument, int depth)
    {
        if (depth > 20)
        {
            return null; // a chain this long isn't one a maker built on purpose
        }

        return argument switch
        {
            Call c when Selectors.OfOperation(c.Operation) is not null && c.Arguments.TryGetValue("shape", out var shape) => SolidBehind(graph, registry, at, shape, depth + 1),
            Above => Tree.Above(graph, at) is { } above ? SolidOf(above) : null,
            NodeReference r when graph.Find(r.Node) is not null => SolidOf(r.Node),
            _ => null,
        };

        NodeId? SolidOf(NodeId source)
        {
            var node = graph[source];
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

        var stem = OperationOf(s.Graph, registry, s.Graph[target].Operation)?.NameStem ?? "node";
        var graph = s.Graph.EnsureNamed(target, stem);
        Argument reference = path is { Count: > 0 } ? new PathReference(new NodeReference(target), path.ToSchematiqList()) : new NodeReference(target);
        var node = graph[id].WithArgument(parameter, reference);
        return Edit(s, graph.Replace(node));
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

    /// <summary>The argument for a solid, seen from a node: the node above if it is that, else a reference (naming the
    /// solid's node, C7).</summary>
    private static (Graph Graph, Argument Argument) SolidFrom(Graph graph, Registry registry, NodeId source, NodeId node)
    {
        if (Tree.Above(graph, node) == source)
        {
            return (graph, Above.Instance);
        }

        var named = graph.EnsureNamed(source, OperationOf(graph, registry, graph[source].Operation)?.NameStem ?? "node");
        return (named, new NodeReference(source));
    }

    /// <summary>
    /// Adds a node of an operation that works on a selection (a fillet, a chamfer, an extrusion, or a selector node
    /// itself) straight after the node whose solid the picks were made on, selecting with these steps. Inserted there,
    /// it takes that node's solid as the node above, and the nodes that worked on it work on the new node's result, as
    /// inserting a step in a chain should.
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
            node = Node.Create(op.Id, op.Version, ("shape", Above.Instance), ("steps", new Literal(new TextValue(steps.ToString()))),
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
                    arguments.Add((p.Name, Selectors.Inline(of, steps, Above.Instance, fingerprint)));
                }
                else if (p.Kind == ValueKind.Part && p.Lead)
                {
                    arguments.Add((p.Name, Above.Instance));
                }
                else if (p.Default is { } d)
                {
                    arguments.Add((p.Name, Literals.Of(d)));
                }
            }

            node = Node.Create(op.Id, op.Version, [.. arguments]);
        }

        return Edit(s, WithTarget(s.Graph.InsertAfter(source, node), registry, node.Id, keepResult: false), node.Id);
    }

    /// <summary>Uses a selection for one of a node's parameters: an inline selector of the solid the picks were made on.</summary>
    public static AppState UseSelection(AppState s, Registry registry, NodeId node, string parameter, SelectorOf of, SelectorSteps steps, string fingerprint, NodeId source)
    {
        if (s.Graph.Find(node) is null || !Tree.Visible(s.Graph, node).Any(v => v.Node.Id == source && !v.Owner))
        {
            return s; // a node can only use a solid it can see (C7)
        }

        var (graph, shape) = SolidFrom(s.Graph, registry, source, node);
        var changed = graph[node].WithArgument(parameter, Selectors.Inline(of, steps, shape, fingerprint));
        return Edit(s, graph.Replace(changed));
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
