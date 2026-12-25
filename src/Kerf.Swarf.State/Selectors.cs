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

    /// <summary>A list written in item by item, as the tools write one and read it back:
    /// <c>[(0 mm, 0 mm, 0 mm), @corner, (width, 0 mm, 5 mm)]</c>.</summary>
    public static string Written(Graph graph, NodeId? from, ArgumentList list) =>
        $"[{string.Join(", ", list.Items.Select(i => Literals.IsVector(i) ? Expressions.Write(graph, from, i) : Referred(graph, from, i, above: false)))}]";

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
    public static Selector? New(AppState s, Registry registry, NodeId node, Parameter parameter)
    {
        if (s.Graph.Find(node) is not { } place)
        {
            return null;
        }

        // A corner of a curve of picked edges is on the shape they are of, however near another is.
        if (parameter.CornerOf is { } curve && In(place.Node, curve) is { Of: not Missing } its)
        {
            return Make(Selects.Edges, null, its.Of);
        }

        return Chains.Above(s.Graph, registry, Spot.Above(place)).FirstOrDefault(c => Takes(s.Graph, registry, place.Node, parameter, c.Gives)) is { } shape
            ? Make(Selecting(parameter.Kind is ValueKind.Edges or ValueKind.Faces ? parameter.Kind : parameter.AlsoAccepts.Contains(ValueKind.Edges) ? ValueKind.Edges : ValueKind.Faces), null, shape.Reference) // no rule chosen for the maker (D7): the editor offers some; an Extrude's profile selects faces (D12)
            : null;
    }

    /// <summary>
    /// Whether a selector written into one of a node's inputs may select of a shape of a kind: a solid always; a
    /// sketch too, unless the input is the node's base, the shape its result carries on (Fillet, Chamfer, Shell and
    /// Draft reshape the solid their selection is of, D4), or takes only a solid's (<see cref="Parameter.OfSolid"/>: the
    /// face an Extrude goes up to), where only a solid will do.
    /// </summary>
    public static bool Takes(Graph graph, Registry registry, Node node, Parameter? parameter, ValueKind shape) =>
        // A Joint frame's faces and edges are of a part beside it, and of nothing else.
        parameter is { OfPart: true } ? shape == ValueKind.Placed :
        shape == ValueKind.Part ||
        shape == ValueKind.Sketch && parameter is not { OfSolid: true } &&
        !(parameter is not null && Commands.OperationOf(graph, registry, node.Operation)?.Base(node.Arguments)?.Name == parameter.Name);

    // ----- A node's selector

    /// <summary>The selector a node holds: a selector node's own (<paramref name="parameter"/> null), or the one
    /// written into an input, directly or as a plane moved along its normal (D10). Null if there is none there.</summary>
    public static Selector? In(Node node, string? parameter) =>
        parameter is null
            ? BuiltIn.IsSelectorNode(node.Operation) ? node.Arguments.GetValueOrDefault("select") as Selector : null
            : parameter == SelectorPlace.Taken ? node.Taken // what the node remembers of its own rule
            : PlaneArguments.SelectorIn(node.Arguments.GetValueOrDefault(parameter));

    /// <summary>A node with the selector it holds (see <see cref="In"/>) replaced, keeping any distance a plane is
    /// moved by; null if it holds none there.</summary>
    public static Node? With(Node node, string? parameter, Selector selector)
    {
        if (In(node, parameter) is null)
        {
            return null;
        }

        return parameter == SelectorPlace.Taken ? node with { Taken = selector } : parameter is null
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

    /// <summary>What a node's own rule took (<see cref="Node.Taken"/>), in words: "a start at (0, 0, 10) mm", "place 2 of 3,
    /// at (0, 0, 10) mm", "number 2 of 3, about (0, 0, 10) mm"; "nothing chosen" for a curve that starts where it was made from.</summary>
    public static string Took(Expectation took, NumberUnit unit)
    {
        if (took.Framed is { Origin: var o, Z: var z, X: var x })
        {
            string Of(double[] d) => string.Create(CultureInfo.InvariantCulture, $"({d[0]:0.####}, {d[1]:0.####}, {d[2]:0.####})");
            string F(double mm) => InWords.Figure(mm, mm.ToString("0.####", CultureInfo.InvariantCulture));
            return $"{InWords.In($"a frame at ({F(o[0])}, {F(o[1])}, {F(o[2])}) mm", unit)}, pointing along {Of(z)}, its X along {Of(x)}, in its part as that is drawn";
        }

        if (took.Among is { } among)
        {
            var (b, start) = (among[took.AmongChosen], took.ChosenAt is null ? "" : $", and {Took(took with { Among = null }, unit)}");
            string M(int k) => InWords.Figure((b[k] + b[k + 3]) / 2, ((b[k] + b[k + 3]) / 2).ToString("0.####", CultureInfo.InvariantCulture));
            return $"number {(took.AmongChosen + 1).ToString(CultureInfo.InvariantCulture)} of {among.Count.ToString(CultureInfo.InvariantCulture)}, {InWords.In($"about ({M(0)}, {M(1)}, {M(2)}) mm", unit)}{start}";
        }

        if (took.ChosenAt is not { } p)
        {
            return "nothing chosen (the curve starts where it was made or drawn from)";
        }

        string L(double mm) => InWords.Figure(mm, mm.ToString("0.####", CultureInfo.InvariantCulture));
        var at = InWords.In($"({L(p[0])}, {L(p[1])}, {L(p[2])}) mm", unit);
        return took.Types is ["meetings"]
            ? $"place {(took.Chosen + 1).ToString(CultureInfo.InvariantCulture)} of {took.Count.ToString(CultureInfo.InvariantCulture)}, at {at}"
            : $"a start at {at}";
    }

    // ----- What a selector is owed, and paying it (D6)

    /// <summary>Whether a graph holds a selector that is owed what it selects and, by <paramref name="paid"/>, hasn't
    /// been paid it: one with a rule and nothing remembered.</summary>
    public static bool Owes(Graph graph, Func<Owed, bool>? paid = null) =>
        All(graph).Any(found => Outside(graph, found.Place, found.Selector) && paid?.Invoke(found.Selector.Owed) != true);

    /// <summary>Whether a selector is owed its <c>expect</c>: it has a rule and remembers nothing, and is outside every
    /// loop and function body (inside one, each pass and call is owed its own case, paid by the run that reaches it:
    /// <see cref="CaseChanges"/>).</summary>
    public static bool Outside(Graph graph, SelectorPlace place, Selector selector) =>
        selector.IsOwed && Ways.Container(graph, place.Node) is null;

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

            if (Outside(graph, place, selector) && selection(place) is SelectionValue { NoRule: false, Now: { } now })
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
            if (Outside(graph, place, selector) && paid(graph, place, selector) is { } expect)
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

    /// <summary>Whether two inputs are the same but for what their selectors remember, wherever they remember it
    /// (expect or cases), at any depth: a selector inside another's step, or in an inline call, remembers its own.</summary>
    public static bool SameButRemembered(Argument? now, Argument? then) =>
        Equals(now, then) || (now is Selector or Call or ArgumentList && then is not null && Equals(Unremembered(now), Unremembered(then)));

    /// <summary>Whether two nodes are the same but for what the selectors in them remember, in their blocks too: what they remember is brought
    /// up to date by every edit (<see cref="Followings"/>), and changes nothing of what the node gives.</summary>
    public static bool SameButRemembered(Node now, Node then) =>
        ReferenceEquals(now, then) ||
        (Equals(now with { Arguments = then.Arguments, Blocks = then.Blocks, Taken = then.Taken }, then) && SameButRemembered(now.Taken, then.Taken) &&
         now.Arguments.Count == then.Arguments.Count && now.Arguments.All(a => then.Arguments.TryGetValue(a.Key, out var was) && SameButRemembered(a.Value, was)) &&
         now.Blocks.Count == then.Blocks.Count && now.Blocks.Zip(then.Blocks).All(b => b.First.Name == b.Second.Name && SameButRemembered(b.First.Nodes, b.Second.Nodes)));

    /// <summary>The same of two lists of nodes, one by one.</summary>
    public static bool SameButRemembered(IReadOnlyCollection<Node> now, IReadOnlyCollection<Node> then) =>
        ReferenceEquals(now, then) || (now.Count == then.Count && now.Zip(then).All(n => SameButRemembered(n.First, n.Second)));

    // The argument with every selector in it remembering nothing.
    private static Argument Unremembered(Argument argument)
    {
        switch (argument)
        {
            case Selector selector:
                return selector.Moved(null, CaseMap.Empty).Following(Unremembered);
            case Call call:
                var arguments = call.Arguments;
                foreach (var (name, inner) in call.Arguments)
                {
                    arguments = arguments.SetItem(name, Unremembered(inner));
                }

                return call with { Arguments = arguments };
            case ArgumentList list:
                return list with { Items = list.Items.Select(Unremembered).ToSchematiqList() };
            default:
                return argument;
        }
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
    /// as previewed, what each selector gave for every instance reached (each pass and call, by way, C14) and, where it is
    /// written, what the maker sees there, and the snapshot each sketch that owes one gave, by the sketch.</summary>
    public sealed record Evaluation(IReadOnlyDictionary<NodeId, Value> Results, IReadOnlyDictionary<SelectorPlace, Value> Selections)
    {
        public IReadOnlyDictionary<NodeId, Node> Snapshots { get; init; } = new Dictionary<NodeId, Node>();
    }

    /// <summary>
    /// A graph evaluated whole, as what is owed is paid from: its nodes, every pass and every call of them told by way;
    /// and each function's body previewed with its root case (<see cref="Tree.RootWay"/>: its defaults where every input
    /// has one, worked out for its snapshots and the selections written in it but never told as an instance, else its first
    /// call reached), which pays a sketch's snapshot in it (one per sketch, the maker draws it once). That never depends on
    /// which call the maker happens to look at, so the app and the assistants' tools pay the same.
    /// </summary>
    public static async Task<Evaluation> Evaluated(Graph graph, Evaluator evaluator, CancellationToken cancellationToken = default)
    {
        var calls = new System.Collections.Concurrent.ConcurrentDictionary<string, CallInputs>(StringComparer.Ordinal);
        var selections = new Dictionary<SelectorPlace, Value>();
        void Selected(SelectorResult r)
        {
            lock (selections)
            {
                selections[r.Place] = r.Value;
                if (r.Shown && r.Place.Way is not null)
                {
                    selections[r.Place.Written] = r.Value;
                }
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

        // A function's defaults are an instance only where the maker previews them (C14: "the function's defaults
        // previewed, is an instance with a case of its own"). Worked out here as the root case, for the snapshots and the
        // selections written in its body, they are no instance reached: told as one, the store paid them a case whenever
        // this run answered before the shown one, and not when it answered after, so what a file remembered hung on timing.
        void SelectedWritten(SelectorResult r)
        {
            if (r.Shown)
            {
                lock (selections)
                {
                    selections[r.Place.Written] = r.Value;
                }
            }
        }

        var results = new Dictionary<NodeId, Value>(await evaluator.Evaluate(graph, cancellationToken, null, c => calls[c.Way] = c, Selected, Drawn).ConfigureAwait(false));
        foreach (var function in graph.Functions)
        {
            if (Tree.RootWay(graph, function, calls.Values) is not { } root)
            {
                continue; // no defaults for every input, and no call reached: nothing to work its body out with
            }

            var given = calls.TryGetValue(root, out var found) ? found.Inputs : null;
            foreach (var (id, value) in await evaluator.Preview(graph, function, given, cancellationToken, null, given is null ? SelectedWritten : Selected, Drawn,
                                                                 given is null ? null : root).ConfigureAwait(false))
            {
                results[id] = value;
            }
        }

        return new Evaluation(results, selections) { Snapshots = snapshots };
    }

    /// <summary>
    /// A graph evaluated, and everything in it that is owed paid from that evaluation: every selector owed what it selects,
    /// for every instance reached, and every sketch owed its snapshot (<see cref="Core.Sketching.Snapshot"/>), each from the
    /// one evaluation: for the examples, the kept files and tests, which have no store. What it pays in a loop or a
    /// function is the graph as it was built, never noted as not checked. The same graph if nothing is paid.
    /// </summary>
    public static async Task<Graph> Filled(Graph graph, Evaluator evaluator, CancellationToken cancellationToken = default)
    {
        // A graph built in code holds nothing of what its nodes' own rules took: it is owed it, as an opened one is.
        graph = Takings.Kept(null, graph, Registry.Default);
        // Only a run knows which passes and calls there are, so a graph with any selector in a loop or a function is run:
        // a pass gained owes, though nothing in the graph says so (the early edits: a count raised, filled with no store).
        if (!Owes(graph) && !Core.Sketching.Snapshot.Owing(graph).Any() && !InsideAny(graph))
        {
            return graph;
        }

        var evaluation = await Evaluated(graph, evaluator, cancellationToken).ConfigureAwait(false);
        var payments = Payments(graph, evaluation.Selections.GetValueOrDefault).ToDictionary(p => p.Place, p => p.Expect);
        var filled = Filled(graph, (_, place, _) => payments.GetValueOrDefault(place));
        filled = FilledCases(filled, CaseChanges(filled, evaluation.Selections, asMade: false).Payments);
        return Core.Sketching.Snapshot.Filled(filled, sketch => evaluation.Snapshots.GetValueOrDefault(sketch.Id));
    }

    // Whether a selector inside a loop or a function has a rule: what it is owed only a run can say.
    private static bool InsideAny(Graph graph) =>
        All(graph).Any(found => found.Selector.Steps is not null && Ways.Container(graph, found.Place.Node) is not null);

    // ----- Cases: what a selector inside a loop or a function remembers for each pass and call (C14, 3 December 2026)

    /// <summary>A payment of a case: at a place and way, to the selector whose debt is <paramref name="Owed"/>, what it
    /// selected there, and whether it is said as not checked yet.</summary>
    public sealed record CasePayment(SelectorPlace Place, Owed Owed, CaseEntry Entry);

    /// <summary>A case let go: at a place and way, from the selector whose debt is <paramref name="Owed"/>: an instance the
    /// run that settled didn't reach (a pass beyond the count, a call gone), or one beyond the most a selector keeps.</summary>
    public sealed record CaseDrop(SelectorPlace Place, Owed Owed);

    /// <summary>What a run pays, and what it lets go (<see cref="CaseChanges"/>).</summary>
    public sealed record CaseChange(IReadOnlyList<CasePayment> Payments, IReadOnlyList<CaseDrop> Drops)
    {
        public static CaseChange None { get; } = new([], []);

        public bool IsEmpty => Payments.Count == 0 && Drops.Count == 0;
    }

    /// <summary>
    /// What an evaluation pays the selectors inside loops and functions (C14), and, for a run that settled, what it lets
    /// go. Each selector keeps a case for each instance the run reached (each place told with a way), up to the most a
    /// selector keeps (<see cref="CaseMap.Most"/>): the lowest ways, a pass by its number, so which instances are kept never
    /// depends on the order they were reached in, nor on the history before. A new instance with a good selection is paid
    /// what it selected; one whose shape failed, or whose rule selects nothing, is paid nothing. For a run that settled
    /// (<paramref name="ended"/>), only what it shows no longer exists is let go: a pass beyond the end of a loop that ran
    /// to its end; as is one kept beyond the most. A call taken out goes with the edit (Cases.Kept), not here. A function's
    /// defaults are an instance only where previewed, so are paid only then (<see cref="Evaluated"/> works them out for
    /// snapshots without telling them as reached). Nothing lists ways: only a run knows which there are.
    /// </summary>
    /// <param name="graph">The graph that was evaluated.</param>
    /// <param name="reached">What the selector at each place gave, by way, in that evaluation.</param>
    /// <param name="asMade">Whether what is paid is said as not checked yet (the store's fills: a new call, a new pass);
    /// not for a graph built whole (an example, a test).</param>
    /// <param name="ended">For a run that settled, how many passes each loop instance ran (by its way without its pass,
    /// <see cref="Ways.Within"/>), having run to its end: the passes beyond are let go, wherever the loop is.</param>
    public static CaseChange CaseChanges(Graph graph, IEnumerable<KeyValuePair<SelectorPlace, Value>> reached, bool asMade,
                                         IReadOnlyDictionary<string, int>? ended = null)
    {
        var payments = new List<CasePayment>();
        var drops = new List<CaseDrop>();
        var through = HandingOn.Downstream(graph);
        foreach (var group in reached.Where(r => r.Key.Way is not null).GroupBy(r => r.Key.Written))
        {
            var written = group.Key;
            if (through.Contains(written.Node) || graph.Find(written.Node) is not { } place ||
                SelectorPlace.In(place.Node).FirstOrDefault(found => found.Path == written.Path).Selector is not { Steps: not null } selector)
            {
                continue;
            }

            var told = group.ToDictionary(r => r.Key.Way!, r => r.Value, StringComparer.Ordinal);
            // Let go only what the run shows no longer exists: a pass beyond the end of a loop of the graph's own that ran to
            // its end without failing (fewer passes, a While that stopped sooner). Never for a failure, a branch not taken,
            // an input that failed, or a run that stopped: those keep what they remember, and warn when reached again (the
            // re-review of 3 December 2026). A call or a loop taken out of the graph goes with the edit (Cases.Kept).
            bool Kept(string way)
            {
                if (ended is null)
                {
                    return true;
                }

                // Any loop on the way, in its own instance (the way up to it), that ran to its end with fewer passes.
                var segments = Ways.Segments(way);
                for (var i = 0; i < segments.Length; i++)
                {
                    if (Ways.AsPass(segments[i]) is { } pass && ended.TryGetValue(i == 0 ? pass.Loop.Value : $"{string.Join('/', segments[..i])}/{pass.Loop.Value}", out var count) &&
                        pass.Pass >= count)
                    {
                        return false;
                    }
                }

                return true;
            }
            var fresh = told.Where(t => !selector.Cases.Has(t.Key) && t.Value is SelectionValue { NoRule: false, Now: not null }).Select(t => t.Key);
            var wanted = selector.Cases.Ways.Where(Kept).Concat(fresh).Order(CaseMap.WayOrder.Instance).Take(CaseMap.Most).ToHashSet(StringComparer.Ordinal);
            foreach (var way in selector.Cases.Ways.Where(w => !wanted.Contains(w)))
            {
                drops.Add(new CaseDrop(written with { Way = way }, selector.Owed));
            }

            foreach (var way in wanted.Where(w => !selector.Cases.Has(w)).Order(CaseMap.WayOrder.Instance))
            {
                payments.Add(new CasePayment(written with { Way = way }, selector.Owed, new CaseEntry(((SelectionValue)told[way]).Now!, asMade)));
            }
        }

        return new CaseChange(payments, drops);
    }

    /// <summary>A graph with the cases let go removed, where the selector is still the one they were of; a fill, not an
    /// edit. The same graph if none is.</summary>
    public static Graph Dropped(Graph graph, IEnumerable<CaseDrop> drops)
    {
        var dropped = graph;
        foreach (var byPlace in drops.GroupBy(d => d.Place.Written))
        {
            var place = byPlace.Key;
            if (dropped.Find(place.Node) is not { Node: var node })
            {
                continue;
            }

            var gone = byPlace.Select(d => (d.Owed, d.Place.Way!)).ToHashSet();
            var changed = SelectorPlace.With(node, place.Path, selector =>
                selector.WithCases(selector.Cases.Without(way => gone.Contains((selector.Owed, way)))));
            if (!ReferenceEquals(changed, node))
            {
                dropped = dropped.Replace(changed);
            }
        }

        return dropped;
    }

    /// <summary>
    /// A graph with each case paid where the selector there is still the one it was owed by (the same debt: its rule and
    /// shape not changed since) and still has nothing for that way; a fill, never an edit. One map built per selector,
    /// however many instances are paid. The same graph if none is.
    /// </summary>
    public static Graph FilledCases(Graph graph, IEnumerable<CasePayment> payments)
    {
        var filled = graph;
        foreach (var byPlace in payments.GroupBy(p => p.Place.Written))
        {
            var place = byPlace.Key;
            if (filled.Find(place.Node) is not { Node: var node })
            {
                continue;
            }

            var changed = SelectorPlace.With(node, place.Path, selector =>
            {
                // Only where the way still leads to this selector in this graph: a payment from a run of an earlier graph is
                // never given to an instance an edit has since moved or taken away (Cases.Kept moved what it remembered).
                var due = byPlace.Where(p => ReferenceEquals(p.Owed, selector.Owed) && !selector.Cases.Has(p.Place.Way!) && Ways.Problem(filled, p.Place.Way!, place.Node) is null)
                                 .Take(Math.Max(0, CaseMap.Most - selector.Cases.Count))
                                 .Select(p => new KeyValuePair<string, CaseEntry>(p.Place.Way!, p.Entry)).ToList();
                return due.Count == 0 ? selector : selector.PaidFor(due);
            });
            if (!ReferenceEquals(changed, node))
            {
                filled = filled.Replace(changed);
            }
        }

        return filled;
    }

    /// <summary>
    /// The instances a graph may owe that no earlier graph did, for the store to decide whether a run of its own is worth
    /// queuing (C12): by selector and the call or loop node no case of it names yet. One linear pass over the graph's
    /// selectors and their cases, never a list of ways; it registers nothing (the run that reaches an instance pays it), and
    /// a "maybe" that is wrong only queues a run that pays nothing. Stable through a drag: raising a loop's count, or
    /// dragging a value, keeps the same pairs, so it queues nothing.
    /// </summary>
    public static IReadOnlySet<(Owed Owed, string Instance)> MayOwe(Graph graph)
    {
        var maybe = new HashSet<(Owed, string)>();
        foreach (var (place, selector) in All(graph))
        {
            if (selector.Steps is null || Ways.Container(graph, place.Node) is not { } container)
            {
                continue;
            }

            if (selector.Cases.IsEmpty)
            {
                maybe.Add((selector.Owed, container));
                continue;
            }

            // The calls of its function, and the loop round it, each named by some case: worked out once a map.
            var named = Named.GetValue(selector.Cases, cases =>
            {
                var set = new HashSet<string>(StringComparer.Ordinal);
                foreach (var way in cases.Ways)
                {
                    foreach (var segment in Ways.Segments(way))
                    {
                        set.Add(Ways.AsPass(segment) is { } p ? p.Loop.Value : segment);
                    }
                }

                return set;
            });

            if (graph.Function(container) is { } function)
            {
                foreach (var call in Tree.AllNodes(graph).Where(n => n.Operation == function.Id && !named.Contains(n.Id.Value)))
                {
                    maybe.Add((selector.Owed, call.Id.Value));
                }
            }
            else if (!named.Contains(container))
            {
                maybe.Add((selector.Owed, container));
            }
        }

        return maybe;
    }

    /// <summary>
    /// What a check that reads the model (fit, print) says of selections it can't count as checked (C14, Q2 and the code
    /// review's SHOULD 11): those remembering nothing, those remembered as their call or pass was made and not looked at,
    /// and those beyond the most a selector keeps, by where they are; null where there are none. The parts made from them
    /// are read as they are, never presented as checked against what their selections remember.
    /// </summary>
    public static string? Unchecked(AppState s, NodeId of)
    {
        // Results out of date: what the parts are made from selects isn't known, and is said so, never nothing.
        if (!ReferenceEquals(s.ResultsOf, s.Graph))
        {
            return "Results are being worked out: the selections the parts are made from aren't known yet, so none is counted as checked.";
        }

        var from = MadeFrom(s.Graph, of);
        static bool Unsure(Notice w) => w.Code is BuiltIn.NotRemembered or BuiltIn.SelectionNotChecked or BuiltIn.CasesFull && !w.IsCarried;
        var said = s.Selections.Where(k => from.Contains(k.Key.Node) && k.Value.Warnings.Any(Unsure))
            .Select(k => $"{Telling.Name(s.Graph, k.Key.Node)}{(k.Key.Way is { } way ? $" ({Ways.Named(s.Graph, way)})" : "")}")
            .Distinct(StringComparer.Ordinal).ToList();
        return said.Count == 0 ? null
            : $"Made from {(said.Count == 1 ? "a selection" : $"{said.Count} selections")} not checked against what {(said.Count == 1 ? "it remembers" : "they remember")} " +
              $"({string.Join("; ", said.Take(8))}{(said.Count > 8 ? $"; and {said.Count - 8} more" : "")}): what is read here is made from what they select now, unchecked.";
    }

    /// <summary>Every node a node's result is made from: those it uses, at any depth, the nodes in its blocks, and the
    /// bodies of the functions called on the way (C14: a check reads only what its parts are made from).</summary>
    /// <param name="into">Which nodes to go on from to what they use; null for every one.</param>
    public static IReadOnlySet<NodeId> MadeFrom(Graph graph, NodeId node, Func<NodeId, bool>? into = null)
    {
        var seen = new HashSet<NodeId>();
        var functions = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<NodeId>([node]);
        while (stack.TryPop(out var id))
        {
            if (!seen.Add(id) || graph.Find(id) is not { Node: var n } || into?.Invoke(id) == false)
            {
                continue;
            }

            foreach (var used in Apart.Uses(n.Arguments.Values))
            {
                stack.Push(used);
            }

            foreach (var inner in n.Blocks.SelectMany(b => b.Nodes))
            {
                stack.Push(inner.Id);
            }

            if (graph.Function(n.Operation) is { } f && functions.Add(f.Id))
            {
                foreach (var inner in new Graph(f.Body).AllNodes())
                {
                    stack.Push(inner.Id);
                }
            }
        }

        return seen;
    }

    // The calls and loops a map's ways name, by the map (MayOwe).
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CaseMap, HashSet<string>> Named = new();

    /// <summary>Why a selection remembered as its instance was made isn't checked yet; the note said beside it (C14).</summary>
    public static bool NotChecked(Notice notice) => notice.Code == BuiltIn.SelectionNotChecked;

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
            GeometryKind.Line => "straight",
            GeometryKind.Circle => "circles",
            GeometryKind.Plane => "flat",
            _ => t.Is.ToString().ToLowerInvariant(),
        },
        ParallelStep p => $"parallel to {AxisName(p.To)}",
        OfStep o => (o.Loop switch { EdgeLoop.Outer => "round the outside of ", EdgeLoop.Holes => "round the holes of ", _ => "round " }) +
                    (o.Faces is Selector { Steps: { } faces } ? $"the {Describe(faces, Selects.Faces)}" : "some faces"),
        ChainStep => "with their whole smooth runs",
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
