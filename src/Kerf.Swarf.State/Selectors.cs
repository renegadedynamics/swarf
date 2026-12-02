using System.Globalization;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>
/// Selectors in the app (C14; D4 to D7 of docs/format-4.md): making them, writing them as the tools do, what one
/// selects now (as the graph's own evaluation said), giving one that remembers nothing what it is owed, and
/// describing their steps in words.
/// <para>
/// <b>Remembering, in one place.</b> A selector with a rule and nothing remembered is <i>owed</i> what it selects
/// (<see cref="Selector.Owed"/>). It is paid by the graph it first appears in, from that graph's own evaluation, or,
/// where that graph can't pay it, by the first shown graph to settle with a good selection for it (<see
/// cref="Payments"/>; the store's queue, <see cref="AppStore"/>): never worked out a second time here, so
/// a selector in a loop's body is paid its last pass's, which is the one the maker sees. Paying is <i>filling</i>:
/// it is not an edit. <b>Remembering anew</b> (<see cref="Commands.Remember"/>) is the maker's or an assistant's own
/// act, and the only thing that replaces what a selector already remembers.
/// </para>
/// </summary>
public static class Selectors
{
    /// <summary>The operation of the node that names a selection of edges or of faces.</summary>
    public static string NodeOperation(Selects selects) => selects == Selects.Edges ? BuiltIn.SelectEdges : BuiltIn.SelectFaces;

    /// <summary>What a selector node's operation selects; null for any other operation.</summary>
    public static Selects? SelectedBy(string operation) => operation switch
    {
        BuiltIn.SelectEdges => Selects.Edges,
        BuiltIn.SelectFaces => Selects.Faces,
        _ => null,
    };

    /// <summary>What a selector that gives a kind of value selects: faces for faces, else edges.</summary>
    public static Selects Selecting(ValueKind kind) => kind == ValueKind.Faces ? Selects.Faces : Selects.Edges;

    /// <summary>The top ones, grouped along Z, the last group: one rule among those offered (D7), never chosen for the
    /// maker.</summary>
    public static SelectorSteps Top { get; } = SelectorSteps.Of([GroupStep.AlongAxis(SelectorStep.Axis("Z"), -1)]);

    /// <summary>The shape a selector selects of, as an input (D4): a solid or a sketch. What deciding whether a
    /// reference fits it, and saying what it needs, go by.</summary>
    public static Parameter Shape { get; } = new("of", "Of", ValueKind.Part) { AlsoAccepts = [ValueKind.Sketch] };

    /// <summary>How the tools' text writes a selector with no rule yet, where its steps would be: <c>edges(@plate:
    /// unset)</c>. Never the same as no steps, which selects them all.</summary>
    public const string Unset = "unset";

    /// <summary>A selector's steps as the tools' text writes them, from the node it is written in: Kerf's spelling,
    /// or <see cref="Unset"/>. A group's place taken from elsewhere is written as the tools write a number given that
    /// way: <c>[pass(@holes)]</c>, <c>[@count]</c>, <c>[count - 1]</c>.</summary>
    public static string Text(Graph graph, NodeId? from, SelectorSteps? steps) => steps?.Write(a => Taken(graph, from, a)) ?? Unset;

    /// <summary>
    /// Steps read from the text the tools and the inspector's steps box hold, both by this one rule: <c>unset</c>, in
    /// any case, is no rule chosen yet (null); nothing is every edge or face; anything else is steps in Kerf's
    /// spelling. A <see cref="SelectorException"/> says what can't be read.
    /// </summary>
    /// <param name="text">The steps.</param>
    /// <param name="argument">Reads what a step is given that isn't a plain number written in (a group's place, an
    /// axis from a node, an <c>of</c> step's faces, a point), with what it is given as; null to refuse one.</param>
    public static SelectorSteps? Read(string? text, Func<string, Parameter, Argument>? argument = null) =>
        (text ?? "").Trim() is var t && t.Equals(Unset, StringComparison.OrdinalIgnoreCase) ? null : SelectorSteps.Parse(t, argument);

    /// <summary>How the tools' text writes the node before the one a selector is written in, where that node has no
    /// name: <c>edges(above: .ParallelTo(Axis.Z))</c>. Read when given, stored as a reference to that node (D1).</summary>
    public const string Above = "above";

    /// <summary>
    /// A selector as the assistants' tools write it, and read it back to the same selector (D19, D20 of
    /// docs/format-4.md): what it selects, the shape it selects of, then its steps in Kerf's spelling,
    /// <c>edges(@plate: .ParallelTo(Axis.Z))</c>. The shape is always written, since it is what the node works on:
    /// a node by <c>@name</c> (or <c>@parent.name</c>, as the node it is written in can reach it), by <c>above</c> where
    /// it is the node before and has no name, or by its place (<c>@3</c>); a path into one (<c>@parts[0]</c>); a
    /// function's input (<c>input(shape)</c>); or, once what it referred to was deleted, <c>(missing: was plate)</c>. No
    /// steps, which selects them all, is the shape alone, <c>edges(@plate)</c>; no rule yet is <c>edges(@plate:
    /// unset)</c>. What it selected when made isn't written: a selector set from the text is owed it, and paid by the
    /// graph it is set in, from that graph's own evaluation (D6).
    /// </summary>
    /// <param name="graph">The graph.</param>
    /// <param name="from">The node the selector is written in.</param>
    /// <param name="selector">The selector.</param>
    public static string Written(Graph graph, NodeId? from, Selector selector)
    {
        var word = selector.Selects == Selects.Edges ? "edges" : "faces";
        var shape = Referred(graph, from, selector.Of, above: true);
        var steps = Text(graph, from, selector.Steps);
        return steps.Length == 0 ? $"{word}({shape})" : $"{word}({shape}: {steps})";
    }

    // A reference as the tools' text writes it, and reads it back, from the node it is written in.
    private static string Referred(Graph graph, NodeId? from, Argument argument, bool above) => argument switch
    {
        NodeReference r when graph.Find(r.Node) is null => "(a deleted node)",
        NodeReference r when from is { } at && Scopes.Write(graph, at, r.Node) is { } name => $"@{name}",
        NodeReference r when above && from is { } at && Tree.Before(graph, at) == r.Node => Above,
        // A name the node can't write (none, or one hidden where it is): its place, which a reference reads too.
        NodeReference r => $"@{Tree.Address(graph, r.Node)}",
        PathReference p => Referred(graph, from, p.Root, above) + string.Concat(p.Steps.Select(step => step.ToString())),
        Input i => $"input({i.Name})",
        SketchFrame f => f.Text,
        LoopVariable v => $"pass({Referred(graph, from, new NodeReference(v.Loop), above: false)})",
        Missing m => $"(missing: was {m.Was})",
        _ => "?",
    };

    // What a step is given, where that isn't a number written in: a reference, a loop's pass or an input as the tools
    // write one anywhere, an expression as the graph shows it, a number as it is typed (the selector's own error says
    // why one can't be a place), an "of" step's faces as the tools write a selector, and an axis moved through a point
    // as the tools write that.
    private static string Taken(Graph graph, NodeId? from, Argument take) => take switch
    {
        Literal { Value: NumberValue } number => Expressions.Number(number),
        Literal { Value: AxisValue { Key: { } key } } => key,
        Selector selector => Written(graph, from, selector),
        Call call when Expressions.Is(call) => Expressions.Write(graph, from, call),
        Call call when PlaneArguments.Text(graph, Registry.Default, from, call, nameBefore: true) is { } axis => axis,
        Call call => NodeText.Argument(graph, Registry.Default, from, call, nameBefore: true),
        _ => Referred(graph, from, take, above: false),
    };

    // ----- Making

    /// <summary>
    /// A selector (the one form there is: <see cref="Selector"/>'s own constructor), of a shape, with what it selected
    /// when made where the caller knows it: picks know, having been made on the solid in the view. One with no rule
    /// remembers nothing. Where the caller doesn't know, the selector remembers nothing and is owed it: the graph it is
    /// made in pays it from its own evaluation (see the class's summary), which is the one place a selector is worked
    /// out.
    /// </summary>
    public static Selector Make(Selects selects, SelectorSteps? steps, Argument shape, Expectation? expect = null) =>
        new(selects, shape, steps, steps is null ? null : expect);

    /// <summary>
    /// A selector's rule, of another shape chosen (the inspector's Of): another selector, owed anew. Every selector
    /// written inside its steps that was of the same shape (an "of" step's faces, D5, at any depth) is of the new one
    /// too, and owed anew: they select of one solid, and one left on the old shape would be the node's error.
    /// </summary>
    public static Selector OfAnother(Selector selector, Argument shape) => Make(selector.Selects, StepsOf(selector, selector.Of, shape), shape);

    private static SelectorSteps? StepsOf(Selector selector, Argument was, Argument now) =>
        selector.Steps?.With(inner => inner is Selector nested && Literals.Same(nested.Of, was) ? Make(nested.Selects, StepsOf(nested, was, now), now) : inner);

    /// <summary>
    /// A new selector for one of a node's inputs, as the inspector's "A selector" makes it: no rule yet, of the nearest
    /// shape above it that the input can work on, by reference (D1 of docs/format-4.md). The nearest, as a new node's
    /// lead is found (<see cref="Chains.Above"/>), not simply the node before: a Number or a selection there is stepped
    /// over, and from a block or a function's body it is what the block works on or the function's input. An input
    /// whose operation reshapes a solid (Fillet, Chamfer, Shell, Draft: the selection is its base) takes the nearest
    /// <i>solid</i>, since a sketch's edges would be its error; any other takes the nearest solid or sketch. Null with
    /// no such shape above it: there is nothing to select of, so there is no selector to make, and the input says what
    /// it needs.
    /// </summary>
    public static Selector? New(AppState s, Registry registry, NodeId node, Parameter parameter) =>
        s.Graph.Find(node) is { } place &&
        Chains.Above(s.Graph, registry, Spot.Above(place)).FirstOrDefault(c => Takes(s.Graph, registry, place.Node, parameter, c.Gives)) is { } shape
            ? Make(Selecting(parameter.Kind is ValueKind.Edges or ValueKind.Faces ? parameter.Kind : ValueKind.Faces), null, shape.Reference) // no rule chosen for the maker (D7): the editor offers some; an Extrude's profile selects faces (D12)
            : null;

    /// <summary>
    /// Whether a selector written into one of a node's inputs may select of a shape of a kind: a solid always; a
    /// sketch too, unless the input is the node's base, the shape its result carries on (Fillet, Chamfer, Shell and
    /// Draft reshape the solid their selection is of, D4), or takes only a solid's (<see cref="Parameter.OfSolid"/>: the
    /// face an Extrude goes up to), where only a solid will do.
    /// </summary>
    public static bool Takes(Graph graph, Registry registry, Node node, Parameter? parameter, ValueKind shape) =>
        shape == ValueKind.Part ||
        shape == ValueKind.Sketch && parameter is not { OfSolid: true } &&
        !(parameter is not null && Commands.OperationOf(graph, registry, node.Operation)?.Base(node.Arguments)?.Name == parameter.Name);

    // ----- A node's selector

    /// <summary>The selector a node holds: a selector node's own (<paramref name="parameter"/> null), or the one
    /// written into an input, directly or as a plane moved along its normal (D10). Null if there is none there.</summary>
    public static Selector? In(Node node, string? parameter) =>
        parameter is null
            ? BuiltIn.IsSelectorNode(node.Operation) ? node.Arguments.GetValueOrDefault("select") as Selector : null
            : PlaneArguments.SelectorIn(node.Arguments.GetValueOrDefault(parameter));

    /// <summary>A node with the selector it holds (see <see cref="In"/>) replaced, keeping any distance a plane is
    /// moved by; null if it holds none there.</summary>
    public static Node? With(Node node, string? parameter, Selector selector)
    {
        if (In(node, parameter) is null)
        {
            return null;
        }

        return parameter is null
            ? node.WithArgument("select", selector)
            : node.WithArgument(parameter, PlaneArguments.WithSelector(node.Arguments.GetValueOrDefault(parameter), selector));
    }

    /// <summary>Where the selector a node holds (see <see cref="In"/>) is written; null if it holds none there.</summary>
    public static SelectorPlace? PlaceOf(Node node, string? parameter) =>
        In(node, parameter) is { } selector && SelectorPlace.In(node).FirstOrDefault(found => ReferenceEquals(found.Selector, selector)) is { Path: { } path }
            ? new SelectorPlace(node.Id, path)
            : null;

    /// <summary>Every selector in a graph, with where each is written: the graph's nodes, then each function's body.</summary>
    public static IEnumerable<(SelectorPlace Place, Selector Selector)> All(Graph graph) =>
        Tree.AllNodes(graph).SelectMany(node => SelectorPlace.In(node).Select(found => (new SelectorPlace(node.Id, found.Path), found.Selector)));

    // ----- What a selector selects now

    /// <summary>
    /// What the selector a node holds gave when the graph was last worked out (see <see cref="In"/> for which): its
    /// selection, on the shape it is of, or the error it is; null while that isn't in yet. It is the evaluation's own
    /// account (<see cref="Core.Evaluation.SelectorResult"/>), so for a selector in a loop's body it is the last pass's
    /// and for one of a path or a function's input it is of the shape that was really given.
    /// </summary>
    public static Value? Selection(AppState s, NodeId node, string? parameter) =>
        s.Graph.Find(node) is { } place && PlaceOf(place.Node, parameter) is { } at ? s.SelectionAt(at) : null;

    /// <summary>The same, for a selector found in a node's arguments by any way (the face an axis is moved through,
    /// say): what that very selector gave; null if it isn't one of the node's, or isn't worked out yet.</summary>
    public static Value? Selection(AppState s, NodeId node, Selector selector) =>
        s.Graph.Find(node) is { } place && SelectorPlace.In(place.Node).FirstOrDefault(found => ReferenceEquals(found.Selector, selector)) is { Path: { } path }
            ? s.SelectionAt(new SelectorPlace(node, path))
            : null;

    /// <summary>What a rule selects of a shape now, in the form a selector remembers one (D6): null if the rule can't
    /// be applied or selects nothing. For picks, which are made on a solid in the view and know it; everything else
    /// goes by <see cref="Selection"/>. The rule's arguments must be written in.</summary>
    public static Expectation? Picked(ModelShape shape, Selects selects, SelectorSteps steps) =>
        BuiltIn.Select(shape, selects, steps.On(shape)) is SelectionValue selection ? selection.Now : null;

    /// <summary>
    /// The rules offered for a selector with none chosen yet (D7 of docs/format-4.md), in place of one chosen for the
    /// maker: the input's own first (a draft's sides), then, for edges, the outer edges of the top, the top edges, the
    /// upright ones and all of them; for faces, the top, the bottom, the sides and all of them. Each is of the
    /// selector's own shape. The maker chooses; nothing is chosen until then.
    /// </summary>
    public static IReadOnlyList<SelectorSteps> Suggestions(Parameter? parameter, Selects selects, Argument of)
    {
        static Argument Z() => SelectorStep.Axis("Z");
        var top = new Selector(Selects.Faces, of, SelectorSteps.Of([GroupStep.AlongAxis(Z(), -1)]), null);
        IEnumerable<SelectorSteps> general = selects == Selects.Edges
            ?
            [
                SelectorSteps.Of([new OfStep(top, EdgeLoop.Outer)]), Top, SelectorSteps.Of([new ParallelStep(Z())]), SelectorSteps.All,
            ]
            :
            [
                Top, SelectorSteps.Of([GroupStep.AlongAxis(Z(), 0)]), SelectorSteps.Of([GroupStep.AlongAxis(Z(), 1)]), SelectorSteps.All,
            ];
        var own = parameter?.Suggestions ?? [];
        return [.. own.Concat(general).Distinct()];
    }

    /// <summary>
    /// Whether a node can be named for what it made (F14), and its result: the evaluator's own judge
    /// (<see cref="SwarfSteps.Problem"/>), asked of the node's result as the app holds it, so the inspector, the rule
    /// finder and the tools offer the step only where the graph will give it. The result is from the results in hand even
    /// while the graph has moved on (choosing changes only the choosing node, so a second pick comes before the
    /// evaluation of the first); null where the node has none yet, which can't be named either.
    /// </summary>
    public static (Value? Result, SelectorException? Problem) Naming(AppState s, NodeId node, Selects of)
    {
        if (s.Graph.Find(node)?.Node is not { } found || (s.ResultOf(node) ?? s.Results.GetValueOrDefault(node)) is not { } result || result is ErrorValue)
        {
            return (null, new SelectorException("It has no result yet."));
        }

        var operation = Registry.Default.Find(found.Operation);
        var name = found.Name ?? Tree.Label(s.Graph, node);
        var inside = operation is null ? "a call of a function" : Flow.HasBlocks(operation) && operation.Id != Flow.Sketch ? $"a {operation.DisplayName}" : null;
        return (result, operation is not null && BuiltIn.IsSelectorNode(operation.Id)
            ? new SelectorException("It is a selection, not a solid.")
            : SwarfSteps.Problem(result, of, name, inside: inside));
    }

    /// <summary>
    /// The rules offered for picks made on a node's result, with the one made-by rule first where there is one (F14;
    /// <see cref="SelectorSearch.MadeBy"/>): where the node can be named (<see cref="Naming"/>) and the picks are exactly
    /// what it made, or exactly some of it that one more step tells apart. Then every rule in <paramref name="found"/>, in
    /// its places. The picks must be on that node's result, as the view shows it.
    /// </summary>
    public static IReadOnlyList<SelectorSteps> MadeByFirst(AppState s, NodeId? source, ModelShape part, Selects of, int[] picks, IReadOnlyList<SelectorSteps> found)
    {
        if (source is not { } id || Naming(s, id, of) is not ({ } result, null) || !ReferenceEquals(Shown.ShapeOf(result), part) ||
            SelectorSearch.MadeBy(part, of, picks) is not { } made)
        {
            return found;
        }

        return [made, .. found.Where(f => !Equals(f, made))];
    }

    /// <summary>How many edges or faces a rule selects of a shape in hand, or null if it can't be applied there.</summary>
    /// <param name="shape">The shape in hand.</param>
    /// <param name="selects">What the rule selects.</param>
    /// <param name="steps">The rule.</param>
    /// <param name="of">What the selector selects of, as the graph holds it: a made-by step naming it names the shape in
    /// hand (<see cref="SelectorSteps.On"/>).</param>
    public static int? Count(ModelShape shape, Selects selects, SelectorSteps steps, Argument? of = null)
    {
        try
        {
            return BuiltIn.Select(shape, selects, steps.On(shape, of)) is SelectionValue selection ? selection.Count : 0;
        }
        catch (SelectorException)
        {
            return null;
        }
    }

    // ----- What a selector is owed, and paying it (D6)

    /// <summary>Whether a graph holds a selector that is owed what it selects and, by <paramref name="paid"/>, hasn't
    /// been paid it: one with a rule and nothing remembered.</summary>
    public static bool Owes(Graph graph, Func<Owed, bool>? paid = null) =>
        All(graph).Any(found => found.Selector.IsOwed && paid?.Invoke(found.Selector.Owed) != true);

    /// <summary>
    /// What a graph's own evaluation pays the selectors in it that are owed: each one that gave a good selection
    /// there, with that selection as it is remembered, by where it is written. One whose shape failed, whose rule fails
    /// or selects nothing, or that no evaluation reached (a function's body that nothing calls and that has no
    /// defaults) is paid nothing. Two places holding one debt (a copy and its original, in the same graph) are each
    /// paid from their own selection: a copy whose shape is another solid remembers what it selects, never what the
    /// original did.
    /// </summary>
    /// <param name="graph">The graph that was evaluated.</param>
    /// <param name="selection">What the selector at a place gave in that evaluation, or null if it wasn't reached.</param>
    public static IReadOnlyList<(SelectorPlace Place, Owed Owed, Expectation Expect)> Payments(Graph graph, Func<SelectorPlace, Value?> selection)
    {
        var payments = new List<(SelectorPlace, Owed, Expectation)>();
        // Never through a step that is off (D2, "Suppress"): it would remember the model without that step, and switching
        // the step back on would then warn falsely, or pass with another pick. It stays owed until the step is on.
        var through = HandingOn.Downstream(graph);
        foreach (var (place, selector) in All(graph))
        {
            if (through.Contains(place.Node))
            {
                continue;
            }

            // Never from a body previewed while its reference case can't be worked out (D6).
            if (selector.IsOwed && selection(place) is SelectionValue { NoRule: false, Now: { } now, Unreached: null })
            {
                payments.Add((place, selector.Owed, now));
            }
        }

        return payments;
    }

    /// <summary>
    /// A graph with every selector that is owed something <paramref name="paid"/> holds given it, wherever it is
    /// written: <paramref name="paid"/> is asked with the graph, the place and the selector there (its debt, its shape
    /// and its steps), so two places sharing a debt can be paid differently. The same graph if none is. This is a fill:
    /// the selector is the same selector, now remembering.
    /// </summary>
    public static Graph Filled(Graph graph, Func<Graph, SelectorPlace, Selector, Expectation?> paid)
    {
        var filled = graph;
        foreach (var (place, selector) in All(graph))
        {
            if (selector.IsOwed && paid(graph, place, selector) is { } expect)
            {
                // The node as it is now in the graph being built: its blocks may hold nodes filled before it.
                filled = filled.Replace(SelectorPlace.With(filled[place.Node], place.Path, owed => owed.Paid(expect)));
            }
        }

        return filled;
    }

    /// <summary>
    /// A state with what is owed paid in every graph it holds: the one shown, the one last saved or opened, and each
    /// step of the undo and redo history, so that no undo or redo can bring back a selector to be paid again by a
    /// later, different graph. Not an edit: no undo step, and a graph that was the saved one is still the saved one
    /// (<see cref="AppState.Dirty"/> goes by that), so a file the maker only opened isn't marked changed. Results stay
    /// those of the graph they were worked out for, which the filled graph is. What the last edit said is untouched
    /// (<see cref="Commands.Applies"/> knows a filled input for the same input). The same state if nothing is paid.
    /// </summary>
    public static AppState Filled(AppState s, Func<Graph, SelectorPlace, Selector, Expectation?> paid) => Filled(s, graph => Filled(graph, paid));

    /// <summary>
    /// A state with every graph it holds filled by <paramref name="fill"/> (what selectors are owed, and what sketches are,
    /// <see cref="Core.Sketching.Snapshot"/>), as <see cref="Filled(AppState, Func{Graph, SelectorPlace, Selector, Expectation?})"/>
    /// says: the shown graph, the saved one and each undo and redo step, and not an edit.
    /// </summary>
    public static AppState Filled(AppState s, Func<Graph, Graph> fill)
    {
        // Each graph once: the shown graph is often the saved one too, and must stay the same object as it.
        var done = new Dictionary<Graph, Graph>(ReferenceEqualityComparer.Instance);
        Graph Of(Graph graph) => done.TryGetValue(graph, out var known) ? known : done[graph] = fill(graph);
        Schematiq.Collections.ISchematiqList<Step> Steps(Schematiq.Collections.ISchematiqList<Step> steps)
        {
            var now = steps;
            for (var i = 0; i < steps.Count; i++)
            {
                if (Of(steps[i].Graph) is var graph && !ReferenceEquals(graph, steps[i].Graph))
                {
                    now = now.SetItem(i, steps[i] with { Graph = graph });
                }
            }

            return now;
        }

        var (shown, saved, results, undo, redo) = (Of(s.Graph), Of(s.Saved), Of(s.ResultsOf), Steps(s.History.Undo), Steps(s.History.Redo));
        if (ReferenceEquals(shown, s.Graph) && ReferenceEquals(saved, s.Saved) && ReferenceEquals(results, s.ResultsOf) &&
            ReferenceEquals(undo, s.History.Undo) && ReferenceEquals(redo, s.History.Redo))
        {
            return s;
        }

        return s with { Graph = shown, Saved = saved, ResultsOf = results, History = new History(undo, redo) };
    }

    /// <summary>
    /// Whether two inputs are the same but for a fill: equal, or differing only in that a selector of the second
    /// remembers nothing where the first's remembers. An account of an edit (<see cref="Told"/>) names inputs by what
    /// they were given; an input whose selector has since been paid what it was owed is still that input.
    /// </summary>
    public static bool SameButFilled(Argument? now, Argument? then) =>
        Equals(now, then) ||
        (now, then) switch
        {
            (Selector a, Selector b) => b.Expect is null && a.Selects == b.Selects && Equals(a.Of, b.Of) && Equals(a.Steps, b.Steps),
            (Call a, Call b) => a.Operation == b.Operation && a.Version == b.Version && a.Arguments.Count == b.Arguments.Count &&
                                a.Arguments.All(pair => b.Arguments.TryGetValue(pair.Key, out var other) && SameButFilled(pair.Value, other)),
            _ => false,
        };

    /// <summary>
    /// An argument about to be given to an input, with each selector in it that remembers nothing, and that is the
    /// selector the input already holds at the same place (the same kind, shape and steps), replaced by that one: so
    /// it keeps what it remembers and what it is owed. Anything else is given as it is.
    /// </summary>
    public static Argument Keeping(Argument? current, Argument given) => (current, given) switch
    {
        (Selector was, Selector now) when now.Expect is null && was.Selects == now.Selects && Equals(was.Of, now.Of) && Equals(was.Steps, now.Steps) => was,
        (Call was, Call now) when was.Operation == now.Operation => KeepingIn(was, now),
        _ => given,
    };

    private static Call KeepingIn(Call was, Call now)
    {
        var arguments = now.Arguments;
        foreach (var (name, argument) in now.Arguments)
        {
            if (was.Arguments.TryGetValue(name, out var before) && Keeping(before, argument) is var kept && !ReferenceEquals(kept, argument))
            {
                arguments = arguments.SetItem(name, kept);
            }
        }

        return ReferenceEquals(arguments, now.Arguments) ? now : now with { Arguments = arguments };
    }

    /// <summary>What an evaluation of a whole graph gave: every node's result, the graph's and each function's body's
    /// as previewed, what each selector gave where it is written, and the snapshot each sketch that owes one gave
    /// (<see cref="SnapshotResult"/>), by the sketch.</summary>
    public sealed record Evaluation(IReadOnlyDictionary<NodeId, Value> Results, IReadOnlyDictionary<SelectorPlace, Value> Selections)
    {
        public IReadOnlyDictionary<NodeId, Node> Snapshots { get; init; } = new Dictionary<NodeId, Node>();
    }

    /// <summary>
    /// A graph evaluated whole, as what is owed is paid from: its nodes, then each function's body previewed with its
    /// reference case (D6 of docs/format-4.md; <see cref="Tree.ReferenceCall"/>): its inputs' defaults where every input
    /// has one, else its first call's inputs. That choice never depends on which call the maker happens to be looking
    /// at, so the app and the assistants' tools pay the same, and a kept file holds what the reference case selected. A
    /// body with neither a call nor defaults for every input can't be worked out, and its selectors stay owed.
    /// </summary>
    public static async Task<Evaluation> Evaluated(Graph graph, Evaluator evaluator, CancellationToken cancellationToken = default)
    {
        var calls = new System.Collections.Concurrent.ConcurrentDictionary<NodeId, CallInputs>();
        var selections = new Dictionary<SelectorPlace, Value>();
        void Selected(SelectorResult r)
        {
            lock (selections)
            {
                selections[r.Place] = r.Value;
            }
        }

        var snapshots = new Dictionary<NodeId, Node>();
        void Drawn(SnapshotResult r)
        {
            lock (snapshots)
            {
                snapshots[r.Sketch] = r.Snapshot;
            }
        }

        var results = new Dictionary<NodeId, Value>(await evaluator.Evaluate(graph, cancellationToken, null, c => calls[c.Node] = c, Selected, Drawn).ConfigureAwait(false));
        foreach (var function in graph.Functions)
        {
            if (Unreached(graph, function, calls) is not null)
            {
                continue; // its reference case can't be worked out: its selectors stay owed, never paid from missing inputs
            }

            var given = Tree.ReferenceCall(graph, function.Id) is { } call && calls.TryGetValue(call, out var found) ? found.Inputs : null;
            foreach (var (id, value) in await evaluator.Preview(graph, function, given, cancellationToken, null, Selected, Drawn).ConfigureAwait(false))
            {
                results[id] = value;
            }
        }

        return new Evaluation(results, selections) { Snapshots = snapshots };
    }

    /// <summary>
    /// A graph evaluated, and everything in it that is owed paid from that evaluation: every selector owed what it selects,
    /// and every sketch owed its snapshot (<see cref="Core.Sketching.Snapshot"/>), each from the one evaluation: for the
    /// examples, the kept files and tests, which have no store. The same graph if nothing is paid.
    /// </summary>
    public static async Task<Graph> Filled(Graph graph, Evaluator evaluator, CancellationToken cancellationToken = default)
    {
        if (!Owes(graph) && !Core.Sketching.Snapshot.Owing(graph).Any())
        {
            return graph;
        }

        var evaluation = await Evaluated(graph, evaluator, cancellationToken).ConfigureAwait(false);
        var payments = Payments(graph, evaluation.Selections.GetValueOrDefault).ToDictionary(p => p.Place, p => p.Expect);
        var filled = Filled(graph, (_, place, _) => payments.GetValueOrDefault(place));
        return Core.Sketching.Snapshot.Filled(filled, sketch => evaluation.Snapshots.GetValueOrDefault(sketch.Id));
    }

    /// <summary>
    /// A result of a function's body previewed with another call than its reference case, without what its own
    /// selections say of being remembered (D6): what they remember is the reference case's, so compared with it a call
    /// with other inputs would warn falsely. What the reference case says is said in its place (<see cref="Relayed"/>).
    /// Anything else it warns of stands.
    /// </summary>
    public static Value Unremembered(Value value) =>
        value.Warnings.Any(Remembering) ? value with { Warnings = [.. value.Warnings.Where(w => !Remembering(w))] } : value;

    // What a selection in the body says of being remembered; not a changed selection carried, which here came in from
    // outside the body and is no comparison with the reference case: a body previewed for any other case, as these are,
    // raises none of its own (Evaluator.Preview's `reference`, C14, 2 December 2026).
    private static bool Remembering(Notice notice) =>
        notice.Code is BuiltIn.SelectionChanged or BuiltIn.NotRemembered or BuiltIn.PassNotRun && !notice.IsCarried;

    /// <summary>
    /// How the reference case is named where a body is previewed with another call (D6): "With Ease's defaults", or "As
    /// Ease is first called, by flat".
    /// </summary>
    /// <summary>
    /// Why a function's reference case can't be worked out, as said on its body's nodes, or null where it can (D6): its
    /// reference case is its first call, and the graph's own run didn't reach that call (it sits in a branch not
    /// taken, or a loop that runs no passes), so it has no inputs. Worked out with the defaults instead, some missing,
    /// it would be another case under that call's name.
    /// </summary>
    /// <param name="calls">The inputs each call reached was given, in the graph's run.</param>
    public static string? Unreached(Graph graph, Function function, IReadOnlyDictionary<NodeId, CallInputs> calls) =>
        Tree.ReferenceCall(graph, function.Id) is { } call && !calls.ContainsKey(call)
            ? $"As {function.Name} is first called, by {graph.Find(call)?.Node.Name ?? Tree.Label(graph, call)}, it can't be worked out: the graph doesn't reach that call " +
              "(it sits in a branch not taken, or a loop that runs no passes), so its inputs aren't known"
            : null;

    /// <summary>The warning on a body's selector whose reference case can't be worked out (<see cref="Unreached"/>):
    /// it can't be checked against what it remembers, nor remembered.</summary>
    public const string Unchecked = "swarf.selection-unchecked";

    /// <summary>
    /// A function's body previewed while its reference case can't be worked out (D6): what the preview gives, without
    /// what its selections say of remembering (they would be compared with, or paid from, another case), and, at a
    /// node with a selector or a selector's own place, why nothing is checked or remembered there. A selection so
    /// shown carries the reason (<see cref="SelectionValue.Unreached"/>), so it is never paid or remembered from.
    /// </summary>
    /// <param name="node">The node, for a node's result; null for a selector's own selection.</param>
    public static Value Unworked(Graph graph, NodeId? node, Value shown, string why)
    {
        var without = Unremembered(shown);
        var selecting = node is not { } id || graph.Find(id) is { } place && SelectorPlace.In(place.Node).Any();
        var result = !selecting ? without : without with
        {
            Warnings =
            [
                .. without.Warnings,
                new Notice(Unchecked, $"{why}. So this selector can't be checked against what it remembers, and nothing can be remembered from it.")
                {
                    Try = "Give each of the function's inputs a default (the defaults are then its reference case), or let the graph reach its first call.",
                },
            ],
        };
        return result is SelectionValue selection ? selection with { Unreached = why, ReferenceCase = null } : result;
    }

    public static string ReferenceCase(Graph graph, Function function) =>
        Tree.ReferenceCall(graph, function.Id) is { } call
            ? $"As {function.Name} is first called, by {graph.Find(call)?.Node.Name ?? Tree.Label(graph, call)}"
            : $"With {function.Name}'s defaults";

    /// <summary>
    /// A function's body previewed with another call than its reference case (D6, as changed with the review of F7): what
    /// the call gives, without what its own selections say of remembering (they are compared with what the reference
    /// case selected, and would warn falsely), and with what the reference case says of it in their place, naming that
    /// case: "With Ease's defaults, this selector now selects …". So a changed selection, or nothing remembered, is shown
    /// on the body's node whichever call is previewed. A place in the reference case that selects nothing at all while
    /// nothing is remembered says that too, since nothing can be remembered from it. The marks of the reference case's
    /// selection aren't carried: they are of another shape than the one shown.
    /// </summary>
    /// <param name="shown">The result or selection the previewed call gave.</param>
    /// <param name="reference">What the reference case gave at the same node (its result) or place (its selection);
    /// null where it gave nothing there.</param>
    /// <param name="owed">The reference case's selections at the node's selectors that remember nothing, each with what
    /// it gave: only for a node's result, where an error there is said as nothing that can be remembered.</param>
    /// <param name="said">How the reference case is named (<see cref="ReferenceCase"/>).</param>
    /// <param name="selections">For a node's result, what the reference case's selectors at the node gave: a node says
    /// a selector's warning after the input's name ("edges: …"), and the case is named after that.</param>
    public static Value Relayed(Value shown, Value? reference, IReadOnlyList<Value> selections, IEnumerable<Value> owed, string said)
    {
        var relayed = new List<Notice>();
        foreach (var warning in reference?.Warnings.Where(Remembering) ?? [])
        {
            // The selection's own words, which are Swarf's (a selection's warnings are made by Swarf, never Kerf's): the
            // warning's own, where it is one of the selections' said after the input's name (Notice.Own); else the whole.
            var own = warning.Own is { Length: > 0 } words && selections.Any(v => v.Warnings.Any(w => w.Own is null && w.Message == words)) ? words : warning.Message;
            relayed.Add(warning with
            {
                Message = $"{warning.Message[..^own.Length]}{said}, {char.ToLowerInvariant(own[0])}{own[1..]}",
                Try = $"{warning.Try} Remember this selection remembers what it selects there.".TrimStart(),
                Where = [],
            });
        }

        if (relayed.Count == 0)
        {
            // A selector's error is Swarf's words (a rule that selects nothing, a shape that failed, said by Swarf).
            foreach (var because in owed.OfType<ErrorValue>().Select(e => e is { Message: var m } ? m : ""))
            {
                relayed.Add(new Notice(BuiltIn.NotRemembered, $"{said}, this selector gives no selection ({because}), so what it selects isn't recorded, and it can't warn if that changes.")
                {
                    Try = "Mend it there (preview that case to see it); what it selects there is what it remembers.",
                });
            }
        }

        var without = Unremembered(shown);
        var result = relayed.Count == 0 ? without : without with { Warnings = [.. without.Warnings, .. relayed] };
        return result is SelectionValue selection && reference is SelectionValue referenceCase ? selection with { ReferenceCase = referenceCase } : result;
    }

    // ----- In words

    /// <summary>Steps in words: "top edges", "edges › parallel to Z › the last group along X", "edges 3, 7 (by number)";
    /// and for a selector with no rule yet, "no edges chosen yet": never "all".</summary>
    /// <param name="steps">The steps.</param>
    /// <param name="of">What they select.</param>
    /// <param name="graph">The graph they are in, to name the node a made-by step names; without it, "the node it names".</param>
    public static string Describe(SelectorSteps? steps, Selects of, Graph? graph = null)
    {
        var what = of == Selects.Edges ? "edges" : "faces";
        if (steps is null)
        {
            return $"no {what} chosen yet";
        }

        if (steps.Numbers is { } numbers)
        {
            return $"{what} {string.Join(", ", numbers)} (by number)";
        }

        switch (steps.Steps)
        {
            case []:
                return $"all {what}";
            case [GroupStep { Index: -1, Along: { } along }] when SelectorStep.AxisKey(along) == "Z":
                return $"top {what}";
            case [GroupStep { Index: 0, Along: { } along }] when SelectorStep.AxisKey(along) == "Z":
                return $"bottom {what}";
            case [OfStep { Faces: Selector { Steps: { } faces } } o]:
                return $"{(o.Loop switch { EdgeLoop.Outer => "outer ", EdgeLoop.Holes => "holes' ", _ => "" })}{what} of the {Describe(faces, Selects.Faces)}";
        }

        return string.Join(" › ", new[] { what }.Concat(steps.Steps.Select(step => Describe(step, graph))));
    }

    /// <summary>A step in words: "parallel to Z", "the last along Z", "made by cut1".</summary>
    /// <param name="step">The step.</param>
    /// <param name="graph">The graph it is in, to name the node a made-by step names.</param>
    public static string Describe(SelectorStep step, Graph? graph = null) => step switch
    {
        MadeByStep m => $"made by {Maker(graph, m.Node)}",
        TypeStep t => t.Is switch
        {
            GeomType.Line => "straight",
            GeomType.Circle => "circles",
            GeomType.Plane => "flat",
            _ => t.Is.ToString().ToLowerInvariant(),
        },
        ParallelStep p => $"parallel to {AxisName(p.To)}",
        OfStep o => (o.Loop switch { EdgeLoop.Outer => "round the outside of ", EdgeLoop.Holes => "round the holes of ", _ => "round " }) +
                    (o.Faces is Selector { Steps: { } faces } ? $"the {Describe(faces, Selects.Faces)}" : "some faces"),
        ChainStep => "carried on along smooth edges",
        NearStep n => SelectorStep.PlaceOf(n.Count) is { } count and not 1 ? $"the {count} nearest a point" : "the nearest a point",
        GroupStep { Along: { } along } g => $"{Ordinal(g)} along {AxisName(along)}",
        GroupStep g => (g.By, g.Index) switch
        {
            (ShapeKey.Length, 0) => "shortest",
            (ShapeKey.Length, -1) => "longest",
            (ShapeKey.Area, 0) => "smallest",
            (ShapeKey.Area, -1) => "largest",
            (ShapeKey.Radius, 0) => "smallest radius",
            (ShapeKey.Radius, -1) => "largest radius",
            _ => $"{Ordinal(g)} by {g.By.ToString()!.ToLowerInvariant()}",
        },
        _ => step.Text,
    };

    // The node a made-by step names, as a maker reads it: its name, or its label where it has none.
    private static string Maker(Graph? graph, Argument node) => node switch
    {
        NodeReference r when graph?.Find(r.Node) is { } place => place.Node.Name ?? Tree.Label(graph, r.Node),
        PathReference or Input when graph is not null && SwarfSteps.Called(node, id => graph.Find(id)?.Node) is { } called => called,
        Missing m => $"{m.Was}, which {m.Gone}",
        _ => "the node it names",
    };

    /// <summary>The axis a step takes, as a maker reads it: X, Y or Z.</summary>
    public static string AxisName(Argument axis) => SelectorStep.AxisKey(axis) ?? "an axis from another node";

    // Which group a step takes, in words; where a number from elsewhere chooses it (a loop's pass, D5), that is said.
    private static string Ordinal(GroupStep step) => step.Index is { } index ? Ordinal(index) : "the group a number chooses,";

    /// <summary>A group index in words: 0 "the first", -1 "the last", 2 "the 3rd", -2 "the 2nd from last".</summary>
    public static string Ordinal(int index) => index switch
    {
        0 => "the first",
        -1 => "the last",
        > 0 => $"the {Nth(index + 1)}",
        _ => $"the {Nth(-index)} from last",
    };

    private static string Nth(int n) => n.ToString(CultureInfo.InvariantCulture) + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });
}
