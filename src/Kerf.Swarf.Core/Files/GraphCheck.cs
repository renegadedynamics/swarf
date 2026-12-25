using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Files;

/// <summary>
/// What a graph must be for its file to open (D16 of docs/format-4.md), in one place for reading and writing alike: a
/// file is checked by it as it is read, and a graph before it is written, so Swarf can never save a file it would then
/// refuse. Each fault names its place as the file's messages do (<see cref="Places"/>).
/// <para>
/// A reference to a node, a loop's variable or a function's input that doesn't exist is refused (D2 of
/// docs/format-4.md): no edit leaves one, since an input whose source is deleted is handed the deleted node's base or
/// becomes a <see cref="Missing"/> argument, which says what it was. And a reference must name a node its user can see
/// (C7; F4 of docs/format-4.md): a node above it in its block, or above a block around it, or the owner of a block it
/// is in; a loop's variable only inside that loop. No move, splice or paste leaves one that can't be seen: each is
/// refused, or the input taken away and said.
/// </para>
/// <para>
/// Left to evaluation, where they are the node's error and the app can make them in ordinary use: a number worked out
/// to the wrong dimension (a name of a plain number given for a length); a call's argument of a kind its function's
/// input no longer takes (an input's kind can be changed after calls are made).
/// </para>
/// </summary>
internal static class GraphCheck
{
    /// <summary>Throws a <see cref="GraphFileException"/> naming the first fault and where it is, if there is one.</summary>
    public static void Check(Graph graph, Registry registry)
    {
        var functions = new Dictionary<string, Operation>(StringComparer.Ordinal);
        // Every node there is, by id, with its operation: what a reference may name.
        var nodes = graph.EveryNode().GroupBy(n => n.Id.Value, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Operation, StringComparer.Ordinal);
        var called = graph.EveryNode().GroupBy(n => n.Id.Value, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Name, StringComparer.Ordinal);
        // What a Choice node offers, by its id: what a choice given by reference to it must fit (D15).
        var offers = graph.EveryNode().Where(n => n.Operation == BuiltIn.ChoiceNode).GroupBy(n => n.Id.Value, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (g.First().Arguments.GetValueOrDefault("value") as Literal)?.Value is ChoiceValue { Of: { } of } ? of : (IReadOnlyList<string>)[],
                StringComparer.Ordinal);
        CheckSettings(graph.Settings);
        CheckTables(graph);
        var check = new Checker(registry, functions, nodes, called, offers);
        for (var i = 0; i < graph.Functions.Count; i++)
        {
            var f = graph.Functions[i];
            var where = Places.Function(f.Name, i + 1);
            if (!f.Id.StartsWith(Function.Prefix, StringComparison.Ordinal) || f.Id.Length == Function.Prefix.Length)
            {
                throw new GraphFileException($"{where}: its id \"{f.Id}\" doesn't start with \"{Function.Prefix}\" and a name.");
            }

            if (!functions.TryAdd(f.Id, Functions.AsOperation(f)))
            {
                throw new GraphFileException($"{where}: the id \"{f.Id}\" is used by an earlier function too.");
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var input in f.Inputs)
            {
                var here = $"{where}, input \"{input.Name}\"";
                if (string.IsNullOrWhiteSpace(input.Name))
                {
                    throw new GraphFileException($"{where}: an input has no name.");
                }

                if (!names.Add(input.Name))
                {
                    throw new GraphFileException($"{where}: two inputs are called \"{input.Name}\".");
                }

                if (input.Default is { } value)
                {
                    // Any argument that refers to nothing (D9): worked out where the function is, with no graph to run.
                    if (!Literals.RefersToNothing(value))
                    {
                        throw new GraphFileException($"{here}, its default: a default must be written in, not taken from a node, an input or a loop.");
                    }

                    check.Argument(value, null, $"{here}, its default", builtIn: true, inSketch: false, inputs: null);
                }
            }
        }

        check.Nodes(graph.Nodes, "", inSketch: false, inputs: null, Scope.Top, owner: null);
        for (var i = 0; i < graph.Functions.Count; i++)
        {
            var inputs = graph.Functions[i].Inputs.Select(input => input.Name).ToHashSet(StringComparer.Ordinal);
            check.Nodes(graph.Functions[i].Body, Places.Function(graph.Functions[i].Name, i + 1) + ", ", inSketch: false, inputs, Scope.Top, owner: null);
        }

        Cases(graph);
    }

    /// <summary>
    /// Where a selector remembers (C14, the owner's decision of 3 December 2026): outside every loop and function body, in
    /// <c>"expect"</c>; inside one, for each pass and call, in <c>"cases"</c>, by a way that leads where it is written.
    /// Refused, never dropped or filled again: a draft-34 body's <c>expect</c> meant another case, and one read now as
    /// something else would be wrong in silence.
    /// </summary>
    private static void Cases(Graph graph)
    {
        // Where each call and loop is: what every way is checked against. A selector's cases checked before against the
        // same, and unchanged since (the very map, at the same node), aren't checked again, so an edit checks only what it
        // changed, or what it moved a call or a loop round (the code review: thousands of passes, edited a hundred times).
        var skeleton = Skeleton(graph);
        foreach (var node in graph.EveryNode())
        {
            foreach (var (path, selector) in SelectorPlace.In(node))
            {
                if (selector.Expect is null && selector.Cases.IsEmpty)
                {
                    continue;
                }

                var where = $"{node.Name ?? node.Id.Value}, its selector at {path}";
                var inside = Ways.Container(graph, node.Id);
                if (inside is not null && selector.Expect is not null)
                {
                    throw new GraphFileException($"{where}: inside a loop or a function, a selector remembers each pass and call under \"cases\"; " +
                                                 "\"expect\" is only for one outside them, and must be \"unset\" here.");
                }

                if (inside is null && !selector.Cases.IsEmpty)
                {
                    throw new GraphFileException($"{where}: only a selector inside a loop or a function remembers \"cases\"; outside them it remembers \"expect\".");
                }

                if (selector.Cases.Count > Selection.CaseMap.Most)
                {
                    throw new GraphFileException($"{where}: it holds {selector.Cases.Count} cases, more than the {Selection.CaseMap.Most} a selector keeps.");
                }

                if (Verified.TryGetValue(selector.Cases, out var was) && was.Skeleton == skeleton && was.Node == node.Id && was.Inside == inside)
                {
                    continue;
                }

                foreach (var way in selector.Cases.Ways)
                {
                    if (Ways.Problem(graph, way, node.Id) is { } problem)
                    {
                        throw new GraphFileException($"{where}: {problem}.");
                    }
                }

                Verified.AddOrUpdate(selector.Cases, new Checked(skeleton, node.Id, inside));
            }
        }
    }

    // What an export is made to (D18): a tolerance and an angle, each with its unit, of a size a mesh can be made to.
    private static void CheckSettings(Settings settings)
    {
        foreach (var (name, value) in new[] { ("tolerance", settings.Export.Tolerance), ("angle", settings.Export.Angle) })
        {
            if (ExportSettings.Unreadable(name, value) is { } problem)
            {
                throw new GraphFileException($"settings, export, \"{name}\": {problem}.");
            }
        }
    }

    // The document's tables (D18), as the reader holds them: kinds Swarf knows, once each; rows with keys a maker can
    // choose by, once each, and every column of their kind, a number of the column's kind more than nothing.
    private static void CheckTables(Graph graph)
    {
        foreach (var group in graph.Tables.GroupBy(t => t.Kind))
        {
            var where = $"the file's tables, \"{group.Key.Key}\"";
            if (group.Count() > 1)
            {
                throw new GraphFileException($"{where}: the table is there twice.");
            }

            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in group.First().Rows)
            {
                if (TableKind.KeyProblem(row.Key) is { } problem)
                {
                    throw new GraphFileException($"{where}: {problem}.");
                }

                if (!keys.Add(row.Key))
                {
                    throw new GraphFileException($"{where}, row \"{row.Key}\": given twice.");
                }

                foreach (var column in group.Key.Columns)
                {
                    if (row.Values.GetValueOrDefault(column.Key) is not { Value: NumberValue n } || n.Dimension != column.Dimension || !(n.Number > 0) ||
                        !double.IsFinite(n.Number) || column.Dimension == Dimension.Angle && n.Number >= 180)
                    {
                        throw new GraphFileException($"{where}, row \"{row.Key}\", \"{column.Key}\": it is {Parameter.Describe(column.Dimension)} more than nothing, written in with its unit.");
                    }
                }

                if (row.Values.Keys.FirstOrDefault(k => group.Key.Column(k) is null) is { } extra)
                {
                    throw new GraphFileException($"{where}, row \"{row.Key}\": unknown field \"{extra}\".");
                }
            }
        }
    }

    /// <summary>What a block's nodes can see from outside it (C7): the nodes above each block around them, those blocks'
    /// owners, and which of the owners are loops, whose variables they may take.</summary>
    /// <remarks>Kept as the chain of blocks round them, each block's nodes above (<paramref name="Above"/>) and its owner,
    /// rather than copied into one set for each block: copied, a block's nodes cost the square of its size to check.
    /// <paramref name="Above"/> is the outer block's own set as its check goes on, which is right while the inner block
    /// is checked, as it is checked before the outer check moves on.</remarks>
    private sealed record Scope(Scope? Outer, IReadOnlySet<string> Above, string? Owner, IReadOnlySet<string> Loops)
    {
        public static Scope Top { get; } = new(null, new HashSet<string>(StringComparer.Ordinal), null, new HashSet<string>(StringComparer.Ordinal));

        /// <summary>Whether a node of the block can see the node with this id from outside its block.</summary>
        public bool Sees(string id)
        {
            for (var scope = this; scope is not null; scope = scope.Outer)
            {
                Work.Add(WorkKind.Checked);
                if (scope.Owner == id || scope.Above.Contains(id))
                {
                    return true;
                }
            }

            return false;
        }
    }

    private sealed class Checker(Registry registry, Dictionary<string, Operation> functions, Dictionary<string, string> all, Dictionary<string, string?> names,
                                 Dictionary<string, IReadOnlyList<string>> offers)
    {
        private readonly HashSet<string> _ids = new(StringComparer.Ordinal);

        // What the node whose arguments are being checked can see, and the loops round it; null for a function's
        // input's default, which refers to nothing.
        private HashSet<string>? _visible;
        private Scope _outside = Scope.Top;
        private IReadOnlySet<string> _loops = Scope.Top.Loops;

        // The sketch whose block is being checked, if it is one's; and whether the node being checked is one of its
        // geometry, constraints or dimensions, the only nodes that name its origin.
        private string? _sketch;
        private bool _constraint;

        // Whether it is one of the sketch's constraints or dimensions, not its geometry: the only nodes that name its own
        // axes (draft 37), as lines.
        private bool _holds;

        // The ids of the nodes of the sketch's block being checked.
        private IReadOnlySet<string> _inSketch = new HashSet<string>(StringComparer.Ordinal);

        /// <param name="nodes">The nodes of one block.</param>
        /// <param name="prefix">Where the block is, for messages.</param>
        /// <param name="inSketch">Whether the block is a sketch's.</param>
        /// <param name="inputs">The inputs of the function whose body this is in; null in the graph itself.</param>
        /// <param name="scope">What the block's nodes see from outside it.</param>
        public void Nodes(IReadOnlyList<Node> nodes, string prefix, bool inSketch, IReadOnlySet<string>? inputs, Scope scope, string? owner)
        {
            // The block's own nodes above the one being checked; what is outside the block, the scope says.
            var above = new HashSet<string>(StringComparer.Ordinal);
            for (var n = 0; n < nodes.Count; n++)
            {
                var node = nodes[n];
                var where = prefix + Places.Node(node.Name, n + 1);
                if (string.IsNullOrEmpty(node.Id.Value))
                {
                    throw new GraphFileException($"{where}: its id is empty.");
                }

                if (!_ids.Add(node.Id.Value))
                {
                    throw new GraphFileException($"{where}: the id \"{node.Id.Value}\" is used by an earlier node too.");
                }

                var operation = Operation(node.Operation, node.Version, where);
                if (SketchNodes.InSketchOnly(operation.Id) && !inSketch)
                {
                    throw new GraphFileException($"{where}: {operation.DisplayName} ({operation.Id}) goes only in a sketch.");
                }

                // An assembly holds its parts and the numbers they use, and a part goes nowhere else.
                if (Flow.Misplaced(operation, owner) is { } misplaced)
                {
                    throw new GraphFileException($"{where}: {misplaced}.");
                }

                // What it remembers of its own rule (Node.Taken): only where its rule takes something, and whole.
                if (node.Taken is { } taken)
                {
                    if (operation.Takes.Count == 0)
                    {
                        throw new GraphFileException($"{where}: {operation.DisplayName} ({operation.Id}) takes nothing to remember, so it has no \"taken\".");
                    }

                    if (taken.Selects != Selection.Selects.Places)
                    {
                        throw new GraphFileException($"{where}: its \"taken\" is what its own rule took, not a selector of edges or faces.");
                    }

                    // Of the node's own kind: a curve compared with a frame would only ever be told something untrue.
                    if (taken.Cases.Entries.Select(c => c.Value.Expect).Append(taken.Expect).OfType<Selection.Expectation>().Any(e => (e.Framed is not null) != (operation.Id == Flow.JointFrame)))
                    {
                        throw new GraphFileException(operation.Id == Flow.JointFrame ? $"{where}: what it remembers isn't of a frame, and a {operation.DisplayName} remembers one."
                            : $"{where}: what it remembers is of a joint's frame, which {operation.DisplayName} doesn't take.");
                    }

                    if (taken.Expect is { } took)
                    {
                        Remembered(took, taken.Selects, $"{where}, what it took when made");
                    }

                    foreach (var (way, entry) in taken.Cases.Entries)
                    {
                        Remembered(entry.Expect, taken.Selects, $"{where}, what it took for \"{way}\"");
                    }
                }

                // Only a step of the model is suppressed (D2): a sketch's nodes are its drawing, which the solve takes whole.
                if (node.Suppressed && inSketch)
                {
                    throw new GraphFileException($"{where}: only a step of the model can be suppressed, and this is part of a sketch's drawing.");
                }

                // A graph's parameter becomes an argument of the exported method (C8): a number, or a choice (D15), which a
                // customiser offers as a list.
                if (node.IsParameter && operation.Id is not ("value.number" or BuiltIn.ChoiceNode))
                {
                    throw new GraphFileException($"{where}: only a Number or a Choice node can be a parameter, not {operation.DisplayName}.");
                }

                // The sketch's own origin has the name (D11): a point of the maker's called origin would be two things by
                // one name, and the text form couldn't tell them apart.
                if (inSketch && SketchNodes.IsGeometry(node) && node.Name == SketchFrame.OriginName)
                {
                    throw new GraphFileException($"{where}: \"{SketchFrame.OriginName}\" is the sketch's own origin, the point (0, 0) on its plane: " +
                                                 $"no {operation.DisplayName.ToLowerInvariant()} in a sketch can be called that.");
                }

                // Its own axes have theirs too (draft 37): the text form names them x-axis and y-axis.
                if (inSketch && SketchNodes.IsGeometry(node) && node.Name is { } named && SketchNodes.IsAxis(named))
                {
                    throw new GraphFileException($"{where}: \"{named}\" is the sketch's own {(named == SketchNodes.XAxis ? "X" : "Y")} axis, a line through its origin: " +
                                                 $"no {operation.DisplayName.ToLowerInvariant()} in a sketch can be called that.");
                }

                // A model edge (F11b) has one spelling of "no edge chosen yet", as every selector has: its "of" is there, and is a
                // selector, whose rule may be unset. A bare node, or nothing, would be two more ways of saying the same.
                if (inSketch && ModelEdges.Is(node) && node.Arguments.GetValueOrDefault(ModelEdges.Of) is not Selector)
                {
                    throw new GraphFileException($"{Places.Argument(where, ModelEdges.Of)}: a model edge holds a selector of one edge of a shape before the " +
                                                 $"sketch ({{\"select\": \"edges\", \"of\": …, \"steps\": …, \"expect\": …}}), with \"steps\": \"unset\" while no edge " +
                                                 $"is chosen yet; {(node.Arguments.ContainsKey(ModelEdges.Of) ? "this isn't one" : "it has none")}.");
                }

                // A name in an assembly is a step of the way to one part (left hinge.flap, C36), so it leads to that one and no other.
                if (operation.Id == Flow.Assembly && AssemblyShapes.NameProblem(node) is { } unusable)
                {
                    throw new GraphFileException($"{where}, its parts' names: {unusable}.");
                }

                (_visible, _outside, _loops) = (above, scope, scope.Loops);
                _constraint = inSketch && SketchNodes.InSketchOnly(operation.Id);
                _holds = _constraint && !operation.Id.StartsWith(SketchNodes.GeometryPrefix, StringComparison.Ordinal);
                Arguments(operation, node.Arguments, where, inSketch, inputs);
                _visible = null;
                var inside = new Scope(scope, above, node.Id.Value,
                    operation.Id is Flow.Repeat or Flow.While or Flow.Until ? new HashSet<string>(scope.Loops, StringComparer.Ordinal) { node.Id.Value } : scope.Loops);
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var block in node.Blocks)
                {
                    var known = Flow.BlocksOf(operation.Id).Contains(block.Name) ||
                                operation.Id == Flow.Switch && block.Name.StartsWith(Flow.CasePrefix, StringComparison.Ordinal);
                    if (!known)
                    {
                        throw new GraphFileException($"{where}: {operation.DisplayName} has no block \"{block.Name}\".");
                    }

                    if (!names.Add(block.Name))
                    {
                        throw new GraphFileException($"{where}: the block \"{block.Name}\" is there twice.");
                    }

                    var (outer, outerNodes) = (_sketch, _inSketch);
                    _sketch = operation.Id == Flow.Sketch ? node.Id.Value : null;
                    _inSketch = operation.Id == Flow.Sketch ? block.Nodes.Select(b => b.Id.Value).ToHashSet(StringComparer.Ordinal) : new HashSet<string>(StringComparer.Ordinal);
                    Nodes(block.Nodes, $"{Places.Block(where, block.Name)}, ", inSketch: operation.Id == Flow.Sketch, inputs, inside, operation.Id);
                    (_sketch, _inSketch) = (outer, outerNodes);
                }

                above.Add(node.Id.Value);
            }
        }

        // The node a selector's shape refers to, through a path to its root; null for anything else.
        private static string? Root(Argument argument) => argument switch
        {
            NodeReference r => r.Node.Value,
            PathReference p => Root(p.Root),
            _ => null,
        };

        // A node as a message names it: by name, or by its id where it has none (its place isn't known here).
        private string Named(string id) => names.GetValueOrDefault(id) is { Length: > 0 } name ? $"\"{name}\"" : $"the node \"{id}\"";

        /// <summary>The operation a node or a call names, which this Swarf must have, at the version it has: there are no
        /// conversions between versions until format 4 is released (D16).</summary>
        private Operation Operation(string id, int version, string where)
        {
            // An operation merged into another (D12) is refused naming the one that does its work now: the file isn't
            // converted, as format 4 opens no file of an earlier draft.
            if (registry.Find(id) is null && BuiltIn.Merged.TryGetValue(id, out var merged) && registry.Find(merged) is { } now)
            {
                throw new GraphFileException($"{where}: the operation \"{id}\" is gone: {now.DisplayName} (\"{merged}\") does its work now.");
            }

            var operation = registry.Find(id) ?? functions.GetValueOrDefault(id) ?? throw new GraphFileException($"{where}: unknown operation \"{id}\".");
            if (version != operation.Version)
            {
                throw new GraphFileException(
                    $"{where}: {operation.DisplayName} ({id}) is at version {version} here, but this Swarf has only version {operation.Version}.");
            }

            return operation;
        }

        private void Arguments(Operation operation, IReadOnlyDictionary<string, Argument> arguments, string where, bool inSketch, IReadOnlySet<string>? inputs)
        {
            // A call of the graph's own function: its inputs' kinds can change after calls are made, so a literal's kind
            // is left to evaluation there (see the class's summary).
            var builtIn = registry.Find(operation.Id) is not null;
            foreach (var (name, argument) in arguments)
            {
                var here = Places.Argument(where, name);
                var parameter = operation.Parameter(name) ?? throw new GraphFileException(
                    $"{here}: {operation.DisplayName} has no parameter \"{name}\".{(BuiltIn.RenamedParameter(operation.Id, name) is { } renamed ? " " + renamed : "")}");
                // An Edges or a Faces node is a named selector (D4), as a Number node is a named number: it holds one.
                if (BuiltIn.IsSelectorNode(operation.Id) && argument is not Selector)
                {
                    throw new GraphFileException($"{here}: {operation.DisplayName} holds a selector ({{\"select\": …}}), and this isn't one.");
                }

                Argument(argument, parameter, here, builtIn, inSketch, inputs);
            }
        }

        public void Argument(Argument argument, Parameter? parameter, string where, bool builtIn, bool inSketch, IReadOnlySet<string>? inputs)
        {
            // A file (D19) is written in where an import takes one, and only there: no node gives one.
            if (builtIn && parameter is not null && (parameter.Kind == ValueKind.File) != argument is Literal { Value: FileValue })
            {
                throw new GraphFileException(parameter.Kind == ValueKind.File
                    ? $"{where}: {parameter.DisplayName} is a file, written in: {{\"file\": {{\"name\": …, \"hash\": …, \"size\": …, and \"path\", \"text\" or \"base64\"}}}}."
                    : $"{where}: a file is written in only where an import takes one; {parameter.DisplayName} isn't a file.");
            }

            switch (argument)
            {
                case Literal { Value: var value }:
                    Literal(value, where);
                    // A vector is three numbers, each an argument (D9); only a sketch's point, where the maker drew, is
                    // written in as one, on the sketch's plane.
                    if (value is VectorValue v && (!inSketch || v.Z != 0))
                    {
                        throw new GraphFileException(inSketch
                            ? $"{where}: a sketch's point is on its plane, so it has no z."
                            : $"{where}: a vector is written as three numbers, an inline \"value.vector\" call, not as one value.");
                    }

                    // A list written in is a spline's control points, and only that: in a sketch, each a point on its plane.
                    if (value is ListValue points && (!inSketch || points.Items.Any(p => p is not VectorValue { Z: 0 })))
                    {
                        throw new GraphFileException(inSketch
                            ? $"{where}: a spline's control points are each a point on the sketch's plane, [x, y]."
                            : $"{where}: a list of points is written in only as a spline's control points, inside a sketch.");
                    }

                    if (parameter is null)
                    {
                        break;
                    }

                    if (value is ChoiceValue offered && (offered.Of is not null) != (builtIn && parameter.Kind == ValueKind.Choice && parameter.Choices is null && parameter.Table is null))
                    {
                        // A choice's options are said only by a Choice node, whose own they are (D15): anywhere else they
                        // are the parameter's.
                        throw new GraphFileException(offered.Of is null
                            ? $"{where}: a Choice node's value says the options it offers: {{\"choice\": \"{offered.Choice}\", \"of\": [\"{offered.Choice}\", …]}}."
                            : $"{where}: only a Choice node's value says the options it offers (\"of\"); {parameter.DisplayName} has its own.");
                    }

                    if (value is ChoiceValue own && own.Of is not null && BuiltIn.ChoiceProblem(own) is { } wrong)
                    {
                        throw new GraphFileException($"{where}: {wrong}.");
                    }

                    if (value is ChoiceValue c && parameter.Choices is { } choices && parameter.Option(c.Choice) is null)
                    {
                        // A row of the document's table (a Hole's size, D18) is checked when the node runs, where a row it
                        // hasn't got is its error, naming it; here only that it could name one.
                        if (parameter.Table is { } table)
                        {
                            if (TableKind.KeyProblem(c.Choice) is { } problem)
                            {
                                throw new GraphFileException($"{where}: \"{c.Choice}\" can't be a row of the {table.Name}: {problem}.");
                            }
                        }
                        else
                        {
                            throw new GraphFileException(
                                $"{where}: \"{c.Choice}\" isn't one of {parameter.DisplayName}'s choices ({string.Join(", ", choices.Select(o => o.Key))}).");
                        }
                    }

                    // A number written in of another kind than the parameter's (a plain 20 for a sketch's length) would be
                    // read as a different quantity: a number is stored with the unit it was typed in (D8), so this is never
                    // what Swarf writes.
                    if (builtIn && value is NumberValue n && parameter.Dimension is { } wanted && n.Dimension != wanted)
                    {
                        throw new GraphFileException(
                            $"{where}: {parameter.DisplayName} takes {Parameter.Describe(wanted)}, not {Parameter.Describe(n.Dimension)} ({NumberValue.Format(n.Number)}).");
                    }

                    // A literal is given to the operation as it is, so one of a kind the parameter can't take is plainly wrong.
                    if (builtIn && parameter.Kind != ValueKind.Any && !parameter.Accepts(value.Kind))
                    {
                        throw new GraphFileException($"{where}: {parameter.DisplayName} takes {Parameter.Describe(parameter.Kind)}, not {Parameter.Describe(value.Kind)}.");
                    }

                    break;
                case PathReference path:
                    Argument(path.Root, null, $"{where}, the path's root", builtIn, inSketch, inputs);
                    break;
                // A choice taken from elsewhere (D15): from a Choice node, whose options must all be the parameter's, or from
                // what can only be known when it runs (a function's input, a group's node), checked then. Nothing else
                // gives a choice.
                case Call or LoopVariable when builtIn && parameter is { Kind: ValueKind.Choice }:
                    throw new GraphFileException($"{where}: {parameter.DisplayName} is a choice: one of its options, written in, or a Choice node by name.");
                case Call call:
                    // A selector is an argument of its own kind (D4), with one form: never a call of a selector node's
                    // operation, which is how format 4's earlier drafts wrote one.
                    if (BuiltIn.IsSelectorNode(call.Operation))
                    {
                        throw new GraphFileException($"{where}: a selector is written as a selector ({{\"select\": …, \"of\": …, \"steps\": …, \"expect\": …}}), not as a call of {call.Operation}.");
                    }

                    // One whose rule takes something an edit may change unseen remembers it in its node, which a call has none of.
                    if (registry.Find(call.Operation) is { Takes.Count: > 0 } takes)
                    {
                        throw new GraphFileException($"{where}: {takes.DisplayName} goes in a node of its own, which remembers what it took, not written inside another step.");
                    }

                    // A call's own arguments aren't a sketch's points: an inline vector's numbers are numbers.
                    Arguments(Operation(call.Operation, call.Version, where), call.Arguments, where, inSketch: false, inputs);
                    break;
                case Selector selector:
                    CheckSelector(selector, parameter, where, builtIn, inputs);
                    break;
                // Several references, in order (C20): only where a parameter takes several, a pattern's or an offset's
                // geometry, each item a reference to the sketch's geometry (or what a delete left of one).
                case ArgumentList list:
                    if (parameter?.Item is { } each)
                    {
                        // Written in item by item (a polyline's points): each an argument as one of its own kind is. Empty,
                        // the node says how many it needs.
                        for (var i = 0; i < list.Items.Count; i++)
                        {
                            var vectors = each.Kind == ValueKind.Vector;
                            if (list.Items[i] is not (NodeReference or PathReference or Input or Missing) && !(vectors && Literals.IsVector(list.Items[i])))
                            {
                                // A rail (a loft's): a curve is a node's result, and edges picked for one are a node of their own, which
                                // remembers them (Curve from edges).
                                if (!vectors)
                                {
                                    throw new GraphFileException($"{where}, item {i}: each is a {each.DisplayName.ToLowerInvariant()}: a node that gives {each.Wanted} ({{\"node\": …}} or a path).");
                                }

                                throw new GraphFileException($"{where}, item {i}: each is a point: three numbers ({{\"call\": \"{Literals.VectorOperation}\", …}}), or a node that gives one ({{\"node\": …}} or a path).");
                            }

                            Argument(list.Items[i], each, $"{where}, item {i}", builtIn, inSketch, inputs);
                        }

                        break;
                    }

                    if (parameter is not { TakesSeveral: true })
                    {
                        throw new GraphFileException($"{where}: a list of arguments goes only where several things are taken: by reference (a pattern's or an offset's geometry), or as items of one kind (a polyline's points, a loft's rails).");
                    }

                    if (list.Items.Count == 0)
                    {
                        throw new GraphFileException($"{where}: the list is empty: give at least one thing to copy.");
                    }

                    for (var i = 0; i < list.Items.Count; i++)
                    {
                        if (list.Items[i] is not (NodeReference or PathReference or Missing))
                        {
                            throw new GraphFileException($"{where}, item {i}: each is a reference to the sketch's geometry ({{\"node\": …}} or a path).");
                        }

                        Argument(list.Items[i], null, $"{where}, item {i}", builtIn, inSketch, inputs);
                    }

                    break;
                // What a reference names must exist (D2): no edit leaves one that doesn't, so a file holding one was
                // made some other way, and would open as a model with a part of it gone.
                case NodeReference reference:
                    if (!all.ContainsKey(reference.Node.Value))
                    {
                        throw new GraphFileException($"{where}: it refers to a node, \"{reference.Node.Value}\", that isn't in the file.");
                    }

                    // A sketch's origin was written so in format 4's tenth draft; it has a form of its own now. Nothing in
                    // a sketch can use the sketch itself, whose result it is part of, so this is never anything else.
                    if (inSketch && reference.Node.Value == _sketch)
                    {
                        throw new GraphFileException($"{where}: it refers to the sketch it is in. The sketch's origin is written {{\"sketch\": \"{SketchFrame.OriginName}\"}} now, " +
                                                     "not as a reference to the sketch.");
                    }

                    if (_visible is not null && !_visible.Contains(reference.Node.Value) && !_outside.Sees(reference.Node.Value))
                    {
                        throw new GraphFileException(
                            $"{where}: it refers to {Named(reference.Node.Value)}, which it can't see: only nodes before it, and before the blocks it is in, and those blocks' owners.");
                    }

                    if (builtIn && parameter is { Kind: ValueKind.Choice } choosing)
                    {
                        if (!offers.TryGetValue(reference.Node.Value, out var options))
                        {
                            throw new GraphFileException(
                                $"{where}: {choosing.DisplayName} is a choice, and {Named(reference.Node.Value)} isn't a Choice node: a choice is taken from one by name.");
                        }

                        if (choosing.Table is null && choosing.Choices is { } fixedOptions && options.FirstOrDefault(o => choosing.Option(o) is null) is { } stray)
                        {
                            throw new GraphFileException(
                                $"{where}: {Named(reference.Node.Value)} offers \"{stray}\", which isn't one of {choosing.DisplayName}'s choices " +
                                $"({string.Join(", ", fixedOptions.Select(o => o.Key))}).");
                        }
                    }

                    break;
                case LoopVariable variable:
                    if (!all.TryGetValue(variable.Loop.Value, out var loop))
                    {
                        throw new GraphFileException($"{where}: it takes the variable of a loop, \"{variable.Loop.Value}\", that isn't in the file.");
                    }

                    if (loop is not (Flow.Repeat or Flow.While or Flow.Until))
                    {
                        throw new GraphFileException($"{where}: it takes the variable of a loop, \"{variable.Loop.Value}\", but that node isn't a loop.");
                    }

                    if (_visible is not null && !_loops.Contains(variable.Loop.Value))
                    {
                        throw new GraphFileException($"{where}: it takes the count of {Named(variable.Loop.Value)}, and isn't inside that loop.");
                    }

                    break;
                case Input input:
                    if (inputs is null)
                    {
                        throw new GraphFileException($"{where}: it takes a function's input, \"{input.Name}\", and it isn't in a function.");
                    }

                    if (!inputs.Contains(input.Name))
                    {
                        throw new GraphFileException($"{where}: it takes the input \"{input.Name}\", which its function doesn't have.");
                    }

                    break;
                case SketchFrame { IsAxis: true } axis:
                    // The sketch's own vertical or horizontal (D10) is an axis of the sketch a node takes, so only an axis of
                    // an operation that takes a sketch can name one (a Revolve's), or (draft 37) a constraint or dimension in
                    // the sketch itself, as a line fixed through its origin (angle x-axis line1): anywhere else there is no
                    // sketch to take it from, and it is refused, never read as some other axis.
                    if (parameter?.SketchAxesOf is null && !(inSketch && _holds))
                    {
                        throw new GraphFileException($"{where}: it names {axis.Words}, which only an axis of an operation that takes a sketch " +
                                                     "(a Revolve's Axis), or a constraint or dimension in the sketch, can: there is no sketch here to take it from.");
                    }

                    break;
                case SketchFrame:
                    // The sketch's origin (D11) is a point its geometry, constraints and dimensions can be held to: nothing
                    // else has one to name.
                    if (!inSketch || !_constraint)
                    {
                        throw new GraphFileException($"{where}: it names a sketch's origin, which only a sketch's geometry, constraints and dimensions can.");
                    }

                    break;
                case Missing missing:
                    // What it says is all it is for: both must be there to be said.
                    if (string.IsNullOrWhiteSpace(missing.Was) || string.IsNullOrWhiteSpace(missing.Deleted) || string.IsNullOrWhiteSpace(missing.Gone))
                    {
                        throw new GraphFileException($"{where}: a missing input says what it was and what was deleted, and one of them is empty.");
                    }

                    break;
                default:
                    throw new GraphFileException($"{where}: an argument of a kind files don't hold ({argument.GetType().Name}).");
            }
        }

        /// <summary>
        /// A selector (D4 to D7 of docs/format-4.md), as the app and the tools make one and nothing else: it goes where
        /// edges or faces go (or a plane or an axis one of them stands for); it selects of a reference, or of a missing
        /// input once that was deleted; an axis a step takes is X, Y or Z, written in; which group a step takes is an
        /// argument, checked as any is; picking by number stands alone; and what it selected when made is whole, or
        /// unset. One with no rule has nothing to remember.
        /// </summary>
        private void CheckSelector(Selector selector, Parameter? parameter, string where, bool builtIn, IReadOnlySet<string>? inputs)
        {
            var what = selector.Selects == Selection.Selects.Edges ? "edges" : "faces";
            if (builtIn && parameter is not null && parameter.Kind != ValueKind.Any && !parameter.Accepts(selector.Gives))
            {
                throw new GraphFileException($"{where}: {parameter.DisplayName} takes {parameter.Wanted}, not a selector of {what}.");
            }

            var of = $"{where}, the selector's shape";
            if (selector.Of is not (NodeReference or PathReference or Input or Missing))
            {
                throw new GraphFileException($"{of}: a selector selects of another node's result, by reference, not of a value written in.");
            }

            // In a sketch's block, a selector (at any depth: a model edge's, or one an "of" step takes) selects of a shape
            // before the sketch: never the sketch, whose result it would be part of, nor a node in it, which has no edges
            // or faces of the model. Each selector inside another comes through here, so none is passed over.
            if (_sketch is not null && Root(selector.Of) is { } root && (root == _sketch || _inSketch.Contains(root)))
            {
                throw new GraphFileException($"{of}: in a sketch, a selector selects of a shape before the sketch, and " +
                                             $"{(root == _sketch ? "this is the sketch itself" : $"{Named(root)} is in the sketch")}.");
            }

            Argument(selector.Of, null, of, builtIn, inSketch: false, inputs);
            if (selector.Steps is not { } steps)
            {
                if (selector.Expect is not null)
                {
                    throw new GraphFileException($"{where}: a selector with no rule yet (\"steps\": \"unset\") has selected nothing to remember: its \"expect\" must be \"unset\" too.");
                }

                return;
            }

            if (steps.Numbers is { } numbers && (numbers.Count == 0 || numbers.Any(n => n < 0)))
            {
                throw new GraphFileException($"{where}: a \"numbered\" step needs at least one number, each a whole number from 0.");
            }

            for (var n = 0; n < steps.Steps.Count; n++)
            {
                if (steps.Steps[n].EdgesOnly && selector.Selects != Selection.Selects.Edges)
                {
                    throw new GraphFileException($"{where}, step {n + 1}: a \"{(steps.Steps[n] is Selection.ChainStep ? "chain" : "of")}\" step selects edges, and this selector selects faces.");
                }

                foreach (var (name, argument) in steps.Steps[n].Arguments)
                {
                    var here = $"{where}, step {n + 1}, its \"{name}\"";
                    switch (name)
                    {
                        case "faces":
                            // The faces whose edges an "of" step takes: a selector of faces, checked as any selector is.
                            if (argument is not Selector { Selects: Selection.Selects.Faces })
                            {
                                throw new GraphFileException($"{here}: an \"of\" step takes a selector of faces ({{\"select\": \"faces\", …}}).");
                            }

                            Argument(argument, Selection.SelectorStep.FacesParameter, here, builtIn: true, inSketch: false, inputs);
                            continue;
                        case "point":
                            // A point is a vector (D9): three lengths written in, or what gives one.
                            Argument(argument, Selection.SelectorStep.PointParameter, here, builtIn: true, inSketch: false, inputs);
                            continue;
                        case "node":
                            // The node a made-by step names (F14) is the selector's own shape, so it takes exactly the forms a
                            // selector's shape takes, checked exactly as that is: a reference, a path into a group or a list,
                            // a function's input, or a missing input; never a value written in; in a sketch, before it.
                            if (argument is not (NodeReference or PathReference or Input or Missing))
                            {
                                throw new GraphFileException($"{here}: a \"made-by\" step names what made them as a selector names its shape: a node by reference " +
                                                             "({\"node\": \"…\"}), a path into one, or a function's input.");
                            }

                            if (_sketch is not null && Root(argument) is { } makerRoot && (makerRoot == _sketch || _inSketch.Contains(makerRoot)))
                            {
                                throw new GraphFileException($"{here}: in a sketch, a made-by step names a node before the sketch, and " +
                                                             $"{(makerRoot == _sketch ? "this is the sketch itself" : $"{Named(makerRoot)} is in the sketch")}.");
                            }

                            Argument(argument, null, here, builtIn, inSketch: false, inputs);
                            continue;
                        case "count":
                            if (argument is Literal { Value: NumberValue { Dimension: Dimension.None } } && Selection.SelectorStep.PlaceOf(argument) is not > 0)
                            {
                                throw new GraphFileException($"{here}: how many it keeps is a whole number, 1 or more.");
                            }

                            Argument(argument, Selection.SelectorStep.CountParameter, here, builtIn: true, inSketch: false, inputs);
                            continue;
                    }

                    if (name == "take")
                    {
                        // Which group: an argument (D5), so it is checked as any is: what it refers to must be there and
                        // in sight, a loop's pass must be that loop's, and one written in is a plain whole number.
                        if (argument is Literal { Value: NumberValue { Dimension: Dimension.None } } && Selection.SelectorStep.PlaceOf(argument) is null)
                        {
                            throw new GraphFileException($"{here}: a group's place is a whole number (0 is the first, -1 the last).");
                        }

                        Argument(argument, Selection.SelectorStep.TakeParameter, here, builtIn: true, inSketch: false, inputs);
                        continue;
                    }

                    // An axis (D5, D10): a standard one written in, or one from a node (an axis node, a path to one, an axis
                    // moved through a point, a function's input), checked as any argument is. Not a selector of an edge:
                    // inside a selector that would be a selection within a selection, which nothing makes.
                    if (argument is Literal && Selection.SelectorStep.AxisKey(argument) is null || argument is Selector)
                    {
                        throw new GraphFileException($"{here}: a step's axis is X, Y or Z written in ({{\"axis\": \"Z\"}}), or an axis from a node ({{\"node\": …}}).");
                    }

                    Argument(argument, Selection.SelectorStep.AxisParameter, here, builtIn: true, inSketch: false, inputs);
                }
            }

            if (selector.Expect is { } expect)
            {
                Remembered(expect, selector.Selects, $"{where}, what it selected when made");
            }

            // Each case checked whole, once for a map: an edit keeps the maps it doesn't change, which aren't checked again.
            if (!EntriesChecked.TryGetValue(selector.Cases, out var checkedFor) || checkedFor.Selects != selector.Selects)
            {
                foreach (var (way, entry) in selector.Cases.Entries)
                {
                    Remembered(entry.Expect, selector.Selects, $"{where}, what it selected for \"{way}\"");
                }

                EntriesChecked.AddOrUpdate(selector.Cases, selector);
            }

            if (selector.Steps is null && !selector.Cases.IsEmpty)
            {
                throw new GraphFileException($"{where}: a selector with no rule yet (\"steps\": \"unset\") has selected nothing anywhere: it has no \"cases\".");
            }
        }

        // What a selector selected (D6), "expect" or one of its cases, checked whole: nothing written that isn't read.
        static void Remembered(Selection.Expectation expect, Selection.Selects selects, string remembered)
        {
            if (expect.Framed is not null)
            {
                if (selects != Selection.Selects.Places)
                {
                    throw new GraphFileException($"{remembered}: it is of a joint's frame, which only a Joint frame remembers, and not of what a selector selects.");
                }

                TookFrame(expect, remembered);
                return;
            }

            if ((selects == Selection.Selects.Places) != (expect.Places is not null))
            {
                throw new GraphFileException($"{remembered}: {(expect.Places is null ? "it needs its \"places\"" : "\"places\" are a node's own (\"taken\"), not a selector's")}.");
            }

            if (selects == Selection.Selects.Places)
            {
                TookPlaces(expect, remembered);
                return;
            }

            if (expect.Doubt is { } doubt && string.IsNullOrWhiteSpace(doubt))
            {
                throw new GraphFileException($"{remembered}: its \"doubt\" is what was said of it and isn't answered yet, or isn't there.");
            }

            if (expect.Count < 1)
            {
                throw new GraphFileException($"{remembered}: its count must be 1 or more: a selector that selected nothing was never made.");
            }

            if (expect.Types.Count == 0 || expect.Types.Any(t => Selection.SelectorKeys.Type(t) is null) ||
                !expect.Types.SequenceEqual(expect.Types.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)))
            {
                throw new GraphFileException($"{remembered}: its types are geometry types ({Selection.SelectorKeys.Types}), each once, in order.");
            }

            if (new[] { expect.FrameX ?? [0, 0, 0], expect.FrameNormal ?? [0, 0, 0] }.Any(v => !Three(v)) || (expect.FrameX is null) != (expect.FrameNormal is null))
            {
                throw new GraphFileException($"{remembered}: its frame is an x and a normal, each three finite numbers.");
            }

            if (expect.Line is { } line && (!Three(line) || Math.Abs(line.Sum(x => x * x) - 1) > 1e-3 || expect.Count != 1 ||
                                            expect.Types is not (["line"] or ["cylinder"] or ["cone"])))
            {
                throw new GraphFileException($"{remembered}: its line is a direction of length 1 (three finite numbers), of one straight edge or one cylinder's or cone's face.");
            }

            // The shape's box, always (D6), so a place can be compared as a fraction of it; and the mean of its vertices.
            if (expect.Shape is not { } shape || !Box(shape) || expect.Mean is not { } mean || !Three(mean))
            {
                throw new GraphFileException($"{remembered}: its shape is the box round the shape it was of (centre, three finite numbers, and size, three from 0) " +
                                             "and the mean of the shape's vertices (mean, three finite numbers).");
            }

            // Its places (draft 41), which say how the part was turned or moved since: without them a selection that went to other
            // elements could pass for the same.
            if (expect.Part is not { } part)
            {
                throw new GraphFileException($"{remembered}: it needs the places of the shape it was of (its marks).");
            }

            Marks(part.Marks, remembered);
            if (part.Marks.Any(m => m.Picked))
            {
                throw new GraphFileException($"{remembered}: none of its shape's places is picked: that is a frame's.");
            }

            // Element by element, up to the most kept: as many as it selected, each of a type it says it selected. Beyond
            // that, the box round them all and no element. One or the other, never both: nothing written that isn't read.
            var most = Selection.Expectation.MostElements;
            if (expect.Count > most)
            {
                if (expect.Elements is not null || expect.Others is not null || expect.Box is not { } box || !Box(box))
                {
                    throw new GraphFileException($"{remembered}: it selected {expect.Count}, more than the {most} remembered one by one, so it holds the box round them all " +
                                                 "(centre and size, three finite numbers each, a size from 0), and no elements.");
                }

                return;
            }

            if (expect.Box is not null || expect.Elements is not { } elements || elements.Count != expect.Count)
            {
                throw new GraphFileException($"{remembered}: it holds each element it selected, {expect.Count} here, not {expect.Elements?.Count ?? 0}, and no box " +
                                             $"(a box is only for more than {most}).");
            }

            for (var i = 0; i < elements.Count; i++)
            {
                var element = elements[i];
                var here = $"{remembered}, element {i + 1}";
                if (!expect.Types.Contains(element.Type, StringComparer.Ordinal))
                {
                    throw new GraphFileException($"{here}: its type, \"{element.Type}\", is not one of the types it selected ({string.Join(", ", expect.Types)}).");
                }

                if (!Box(new Selection.Extent(element.At, element.Size)))
                {
                    throw new GraphFileException($"{here}: it is at three finite numbers, in millimetres, and its size is three from 0.");
                }

                if (!double.IsFinite(element.Measure) || element.Measure < 0)
                {
                    throw new GraphFileException($"{here}: its measure, its length or area, is a finite number from 0.");
                }

                // Which ways it faces: each a direction of length 1; a face's one normal, an edge's one for each face it
                // lies between (none for a sketch's edge).
                if (element.Facing.Any(n => !Three(n) || Math.Abs(Math.Sqrt(n.Sum(x => x * x)) - 1) > 1e-3))
                {
                    throw new GraphFileException($"{here}: its facing is a list of directions, each a direction of length 1 (three finite numbers).");
                }

                if (selects == Selection.Selects.Faces && element.Facing.Count != 1)
                {
                    throw new GraphFileException($"{here}: a face faces one way: its facing is one direction, its outward normal, not {element.Facing.Count}.");
                }

                if (element.Middle is { } middle && !Three(middle))
                {
                    throw new GraphFileException($"{here}: its middle is three finite numbers, in millimetres.");
                }
            }

            // Those like them that weren't selected: each of one that was, in order, and at a place.
            if (expect.Others is not { } others)
            {
                throw new GraphFileException($"{remembered}: it needs the \"others\" there were like what it selected, or none said ([]).");
            }

            var held = others.Like.Sum(o => o.At.Count);
            if (others.Like.Any(o => o.Of < 0 || o.Of >= elements.Count || o.At.Count == 0) || !others.Like.Select(o => o.Of).SequenceEqual(others.Like.Select(o => o.Of).Distinct().Order()) ||
                held > most || others.More < 0 || others.More > 0 && held < most)
            {
                throw new GraphFileException($"{remembered}: its others are each like one of the elements it selected, by its number from 0, each once and in order, at most {most} in all, " +
                                             "and more are only counted beyond those.");
            }

            if (others.Like.SelectMany(o => o.At).Any(p => p.Length != 4 || !p.All(double.IsFinite) || p[3] < 0))
            {
                throw new GraphFileException($"{remembered}: each of its others is a place, three finite numbers in millimetres, and its length or area, from 0.");
            }
        }

        // What a Joint frame remembers, checked whole: itself, two directions square to each other among it, and places each of a kind
        // that is known, with the ways one of that kind has.
        static void TookFrame(Selection.Expectation expect, string remembered)
        {
            static bool Unit(double[] v) => Three(v) && Math.Abs(v.Sum(c => c * c) - 1) <= 1e-3;
            if (expect is not { Count: 1, Types: [Selection.Expectation.FrameKind], Shape: null, Mean: null, Elements: null, Box: null, Places: null, FrameX: null, FrameNormal: null, Line: null, Framed: { } held })
            {
                throw new GraphFileException($"{remembered}: what a frame remembers is one \"part-frame\", and nothing else.");
            }

            if (!Three(held.Origin) || !Box(new Selection.Extent(held.Origin, held.Of)) || !Box(new Selection.Extent(held.Centre, held.Size)))
            {
                throw new GraphFileException($"{remembered}: its origin, the size of what that is the middle of, and the box round the shape it was on are each three finite numbers, a size from 0.");
            }

            if (!Unit(held.X) || !Unit(held.Z) || Math.Abs(held.X.Zip(held.Z, (a, b) => a * b).Sum()) > 1e-3)
            {
                throw new GraphFileException($"{remembered}: its x and its z are each a direction of length 1, square to each other.");
            }

            if ((held.FirstX is { } firstX && !Unit(firstX)) || (held.FirstZ is { } firstZ && !Unit(firstZ)))
            {
                throw new GraphFileException($"{remembered}: its first-x and its first-z are each a direction of length 1.");
            }

            if (held.Doubt is { } doubt && string.IsNullOrWhiteSpace(doubt))
            {
                throw new GraphFileException($"{remembered}: its \"doubt\" is what was said of it and isn't answered yet, or isn't there.");
            }

            if (held.How.Count != 3 || held.How.Any(string.IsNullOrEmpty))
            {
                throw new GraphFileException($"{remembered}: how it was set is three texts: which way it points, where it is, and where its zero is from.");
            }

            Marks(held.Marks, remembered);
        }

        // A part's places, each of a kind that is known, with the ways one of that kind has.
        static void Marks(IReadOnlyList<Selection.PartPlaces.Mark> marks, string remembered)
        {
            static bool Unit(double[] v) => Three(v) && Math.Abs(v.Sum(c => c * c) - 1) <= 1e-3;
            static bool None(double[] v) => Three(v) && v.All(c => c == 0);
            if (marks.Count > Selection.PartPlaces.Most)
            {
                throw new GraphFileException($"{remembered}: it holds {marks.Count} marks, more than the {Selection.PartPlaces.Most} are remembered.");
            }

            for (var i = 0; i < marks.Count; i++)
            {
                var m = marks[i];
                // Every kind has a place; a ring has an axis, and where it starts and which way it runs from there, or neither of those.
                var whole = Three(m.At) && Three(m.Look) && Three(m.Made) && double.IsFinite(m.Size) && m.Kind switch
                {
                    "corner" => m.Size == 0 && None(m.Run),
                    "ring" => m.Size > 0 && Unit(m.Look) && (Unit(m.Made) && Unit(m.Run) || None(m.Made) && None(m.Run)),
                    "arc" => m.Size > 0 && Unit(m.Look) && None(m.Made) && None(m.Run),
                    "ball" => m.Size > 0 && None(m.Look) && None(m.Made) && None(m.Run),
                    "tip" or "bulge" => m.Size == 0 && None(m.Look) && None(m.Made) && None(m.Run),
                    _ => throw new GraphFileException($"{remembered}, mark {i + 1}: \"{m.Kind}\" is no kind of mark: a corner, a ring, an arc, a ball, a tip or a bulge."),
                };
                if (!whole)
                {
                    throw new GraphFileException($"{remembered}, mark {i + 1}: its place and its ways are each three finite numbers, and only what a {m.Kind} has.");
                }
            }
        }

        // What a node's own rule took, checked whole: its kind, its places, and which of them was chosen.
        static void TookPlaces(Selection.Expectation expect, string remembered)
        {
            if (expect.Types is not [("made" or "open" or "closed" or "meetings") and var kind])
            {
                throw new GraphFileException($"{remembered}: its one type is \"made\", \"open\", \"closed\" or \"meetings\".");
            }

            if (expect.Elements is not null || expect.Box is not null || expect.FrameX is not null || expect.FrameNormal is not null || expect.Line is not null)
            {
                throw new GraphFileException($"{remembered}: it holds places, and no elements, box, frame or line.");
            }

            if (expect.Shape is not { } shape || !Box(shape) || expect.Mean is not { } mean || !Three(mean))
            {
                throw new GraphFileException($"{remembered}: its shape is the box round the shape it was of (centre, three finite numbers, and size, three from 0) " +
                                             "and the mean of the shape's vertices (mean, three finite numbers).");
            }

            var most = Selection.Expectation.MostElements;
            var (places, wanted) = (expect.Places!, kind switch { "made" => 0, "open" => 5, "closed" => 8, _ => expect.Count > most ? 1 : expect.Count });
            if (expect.Count < 1 || kind != "meetings" && expect.Count != 1)
            {
                throw new GraphFileException($"{remembered}: its count is {(kind == "meetings" ? "how many meetings there were, 1 or more" : "1")}, not {expect.Count}.");
            }

            if (places.Count != wanted || places.Any(p => !Three(p)))
            {
                throw new GraphFileException($"{remembered}: it holds {wanted} places ({kind}), each three finite numbers, not {places.Count}.");
            }

            if (expect.Chosen < 0 || expect.Chosen > 0 && (kind != "meetings" || expect.Chosen >= expect.Count))
            {
                throw new GraphFileException($"{remembered}: \"chosen\" says which of its places it took, counted from 0, and there is no {expect.Chosen}.");
            }

            if (expect.Run.Any(n => n is 0 or int.MinValue) || expect.Run.Select(Math.Abs).Distinct().Count() < expect.Run.Count || kind == "made" && expect.Run.Count > 0)
            {
                throw new GraphFileException($"{remembered}: \"run\" is the curve's edges by number, each once, counted from 1 and negative where it runs against the edge's own way; none for \"made\".");
            }

            // A closed curve has as many corners as edges, an open one the end of its last besides; none where its edges have no numbers.
            var (edges, corners) = (expect.Run.Count, expect.Corners.Count);
            if (expect.Corners.Any(p => !Three(p)) || (edges == 0 ? corners != 0 : corners != edges + (kind == "open" ? 1 : 0) && !(kind == "meetings" && corners == edges + 1)))
            {
                throw new GraphFileException($"{remembered}: \"corners\" is where each of \"run\"'s edges begins, and for an open curve where the last ends, each three finite numbers.");
            }

            if (expect.Among is null ? expect.AmongChosen != 0 || expect.AmongNear is not null
                : expect.Among.Count is 0 || expect.Among.Count > most || expect.AmongChosen < 0 || expect.AmongChosen >= expect.Among.Count || expect.AmongNear is { } near && !Three(near) ||
                  expect.Among.Any(b => b.Length != 7 || !b.All(double.IsFinite) || b[6] < 0 || Enumerable.Range(0, 3).Any(i => b[i] > b[i + 3])))
            {
                throw new GraphFileException($"{remembered}: \"among\" is the curves one was taken of, 1 to {most}, each by the least corner of the box round it, the greatest, and its length; \"among-chosen\" which was taken, from 0; " +
                                             "and \"among-near\" the point that chose it, three finite numbers.");
            }

            var on = kind == "meetings" ? places.Count : kind == "made" ? 0 : 1;
            if (expect.On.Count != on || expect.On.Any(o => o.Edge < 0 || expect.Run.Count > 0 && o.Edge >= expect.Run.Count || !(o.Part is >= 0 and <= 1)))
            {
                throw new GraphFileException($"{remembered}: \"on\" says where on \"run\" {(kind == "meetings" ? "each place" : "the start")} is, {on} in all: which of its edges, from 0, and a part of its length, 0 to 1.");
            }
        }

        static bool Three(double[] v) => v.Length == 3 && v.All(double.IsFinite);
        static bool Box(Selection.Extent e) => Three(e.Centre) && Three(e.Size) && e.Size.All(x => x >= 0);
    }

    // Maps whose every case was checked whole (Remembered).
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Selection.CaseMap, Selector> EntriesChecked = new();

    // Cases already checked: against which skeleton, at which node, inside what.
    private sealed record Checked(string Skeleton, NodeId Node, string? Inside);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Selection.CaseMap, Checked> Verified = new();

    private static string Skeleton(Graph graph) => Ways.Skeleton(graph);

    /// <summary>A literal a file can hold: a finite number, a yes or no, text, a choice or a sketch's point; never a result.</summary>
    private static void Literal(Value value, string where)
    {
        switch (value)
        {
            case NumberValue n when !double.IsFinite(n.Number):
                throw new GraphFileException($"{where}: the number is too large to hold (or not a number).");
            case VectorValue v when !double.IsFinite(v.X) || !double.IsFinite(v.Y) || !double.IsFinite(v.Z):
                throw new GraphFileException($"{where}: a vector's numbers must be finite.");
            case ListValue { Items: var items } when items.Any(i => i is not VectorValue p || !double.IsFinite(p.X) || !double.IsFinite(p.Y) || !double.IsFinite(p.Z)):
                throw new GraphFileException($"{where}: a list written in is of points, each two finite numbers.");
            case NumberValue or BooleanValue or TextValue or ChoiceValue or VectorValue or ListValue:
            // A standard plane or axis, by its key (D10); a worked-out one is a result.
            case PlaneValue { Key: not null } or AxisValue { Key: not null }:
            // A file brought in (D19): written in, by path or with its content.
            case FileValue:
                break;
            default:
                // Shapes, selections and errors are results, recalculated, never saved (C13).
                throw new GraphFileException($"{where}: {Parameter.Describe(value.Kind)} is a result, which a file never holds.");
        }
    }
}

/// <summary>How the file's messages name a place: a node by its name where it has one, else its place in its block.</summary>
internal static class Places
{
    public static string Node(string? name, int position) => name is { Length: > 0 } ? $"node \"{name}\"" : $"node {position}";

    public static string Function(string? name, int position) => name is { Length: > 0 } ? $"function \"{name}\"" : $"function {position}";

    public static string Block(string node, string name) => $"{node}, block \"{name}\"";

    public static string Argument(string where, string name) => $"{where}, argument \"{name}\"";
}
