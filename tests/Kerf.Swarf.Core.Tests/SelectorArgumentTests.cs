using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What a selector's steps hold, and what a selector is (D5 and D6 of docs/format-4.md; the review of F5): which group
/// a step takes is an argument, so a loop can drive it, checked and refused as any argument is; everything that walks
/// a graph can reach what a step holds; the evaluator says what each selector gave where it is written, in a loop the
/// last pass's; and a selector that remembers nothing has an identity for what it is owed, kept by what keeps the
/// selector and made anew by what makes another of it.
/// </summary>
public sealed class SelectorArgumentTests
{
    private const string Uprights = ".ParallelTo(Axis.Z)";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Node Number(double x) => Node("value.number", ("kind", Choice("number")), ("value", Plain(x)));

    private static Selector Group(Argument of, Argument take) =>
        new(Selects.Edges, of, SelectorSteps.Of([new ParallelStep(SelectorStep.Axis("Z")), GroupStep.AlongAxis(SelectorStep.Axis("X"), take)]), null);

    // The X of the middle of a selection of edges: which group it is.
    private static double X(Value value) => Assert.IsType<EdgesValue>(value).Edges.Average(e => e.Bounds().Value.Center.X);

    private static async Task<(IReadOnlyDictionary<NodeId, Value> Results, Dictionary<SelectorPlace, List<Value>> Selections)> Run(Graph graph)
    {
        var selections = new Dictionary<SelectorPlace, List<Value>>();
        var results = await new Evaluator(scheduler: Evaluator.OneThread).Evaluate(graph, Token, onSelection: r =>
        {
            lock (selections)
            {
                (selections.TryGetValue(r.Place, out var said) ? said : selections[r.Place] = []).Add(r.Value);
            }
        });
        return (results, selections);
    }

    // ----- Which group a step takes is an argument (D5)

    [Fact]
    public async Task A_number_node_says_which_group_and_changing_it_changes_the_selection()
    {
        var box = Box(30, 20, 10);
        foreach (var (place, x) in new[] { (0.0, -15.0), (1.0, 15.0), (-1.0, 15.0) })
        {
            var which = Number(place).Named("which");
            var edges = Node("select.edges", ("select", Group(Ref(box), Ref(which))));
            var (results, _) = await Run(Graph.Of(box, which, edges));
            Assert.Equal(x, X(results[edges.Id]), 6);
        }
    }

    [Fact]
    public async Task A_loops_pass_drives_the_group_and_the_last_pass_is_the_one_said()
    {
        // The upright edges of a box, a group along X each pass: the first pass takes the pair at −15, the second the
        // pair at +15. Before F5's review a step's place was a number in the file, and no loop could do this.
        var box = Box(30, 20, 10);
        var loop = Node("flow.repeat", ("count", Plain(2)));
        var edges = Node("select.edges", ("select", Group(Ref(box), new LoopVariable(loop.Id))));
        loop = loop.WithBlocks(Block.Of("body", edges));
        var (results, selections) = await Run(Graph.Of(box, loop));

        Assert.Equal(15, X(results[loop.Id]), 6);
        // Each pass is said at a way of its own (C14, 3 December 2026), the first pass's and the last's.
        var said = new[] { 0, 1 }.Select(pass => Assert.Single(selections[new SelectorPlace(edges.Id, "select", Ways.Pass(null, loop.Id, pass))])).ToList();
        Assert.Equal([-15.0, 15.0], said.Select(X).Select(x => Math.Round(x, 6))); // each pass in turn, the last last
        Assert.Equal(X(results[edges.Id]), X(said[^1]), 6); // and the last is the node's result, as the app keeps it
    }

    [Fact]
    public async Task Each_pass_of_a_loop_is_checked_against_what_it_remembered_itself()
    {
        // The kept group-by-a-loops-pass, every pass remembering its own pair (C14, 3 December 2026): pass 1 the pair at −15,
        // pass 2 the pair at +15. The soak lowered its count from 2 to 1, which warned once, and since then said it couldn't
        // be checked; now the one pass is checked against its own, and says nothing, as nothing changed.
        Expectation Pair(double take) => Expected(new Kerf.Modeling.Box(30, 20, 10), Selects.Edges,
            SelectorSteps.Of([new ParallelStep(SelectorStep.Axis("Z")), GroupStep.AlongAxis(SelectorStep.Axis("X"), Plain(take))]))!;
        async Task<IReadOnlyList<Notice>> Said(Func<NodeId, CaseMap> remembered, double count)
        {
            var box = Box(30, 20, 10);
            var loop = Node("flow.repeat", ("count", Plain(count)));
            var edges = Node("select.edges", ("select", Group(Ref(box), new LoopVariable(loop.Id)) with { Cases = remembered(loop.Id) }));
            loop = loop.WithBlocks(Block.Of("body", edges));
            var (results, _) = await Run(Graph.Of(box, loop));
            return results[edges.Id].Warnings;
        }

        CaseMap Both(NodeId loop) => CaseMap.Of([new(Ways.Pass(null, loop, 0), new CaseEntry(Pair(0))), new(Ways.Pass(null, loop, 1), new CaseEntry(Pair(1)))]);
        Assert.Empty(await Said(Both, 2));
        Assert.Empty(await Said(Both, 1)); // fewer passes: each that runs is checked against its own
        // A pass with nothing remembered there (the last, the one shown): owed, and said so, never compared with another's.
        CaseMap First(NodeId loop) => CaseMap.Of([new(Ways.Pass(null, loop, 0), new CaseEntry(Pair(0)))]);
        Assert.Equal(BuiltIn.NotRemembered, Assert.Single(await Said(First, 2)).Code);

        // A real change at a pass is said there: pass 2 remembered as the pair at −15 now takes the pair at +15.
        CaseMap Wrong(NodeId loop) => CaseMap.Of([new(Ways.Pass(null, loop, 0), new CaseEntry(Pair(0))), new(Ways.Pass(null, loop, 1), new CaseEntry(Pair(0)))]);
        Assert.Contains(await Said(Wrong, 2), w => w.Code == BuiltIn.SelectionChanged);
    }

    [Theory]
    [InlineData(1.5, "a whole number (0 is the first, -1 the last), not 1.5")]
    [InlineData(7, "selects nothing")] // past the last group: none, which is an error, never some other group
    public async Task A_place_that_is_no_groups_is_the_nodes_error(double place, string expected)
    {
        var box = Box(30, 20, 10);
        var which = Number(place);
        var edges = Node("select.edges", ("select", Group(Ref(box), Ref(which))));
        var (results, _) = await Run(Graph.Of(box, which, edges));
        Assert.Contains(expected, Assert.IsType<ErrorValue>(results[edges.Id]).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_length_where_a_place_goes_is_refused_saying_what_it_is_and_a_failed_number_means_it_didnt_run()
    {
        var box = Box(30, 20, 10);
        var length = Node("value.number", ("value", Mm(1)));
        var byLength = Node("select.edges", ("select", Group(Ref(box), Ref(length))));
        var (results, _) = await Run(Graph.Of(box, length, byLength));
        var refused = Assert.IsType<ErrorValue>(results[byLength.Id]);
        Assert.Equal("swarf.bad-selector", refused.Code);
        Assert.Contains("a plain whole number (0 is the first, -1 the last), not a length", refused.Message, StringComparison.Ordinal);

        // What it took was deleted: the selector's own error says so, as any input's would.
        var gone = Node("select.edges", ("select", Group(Ref(box), new Missing("count", "count"))));
        (results, _) = await Run(Graph.Of(box, gone));
        var missing = Assert.IsType<ErrorValue>(results[gone.Id]);
        Assert.Equal(Evaluator.MissingInputCode, missing.Code);
        Assert.Equal("A group's place needs a plain number: count was deleted.", missing.Message);
        Assert.Equal("Say which group the step takes, or undo the delete.", missing.Try); // said once: what it was is what went
    }

    [Fact]
    public void A_place_from_elsewhere_is_written_in_the_file_as_any_argument_is_and_checked_as_one()
    {
        var box = Box(30, 20, 10).Named("plate");
        var which = Number(1).Named("which");
        var loop = Node("flow.repeat", ("count", Plain(2))).Named("passes");
        var byPass = Node("select.edges", ("select", Group(Ref(box), new LoopVariable(loop.Id))));
        loop = loop.WithBlocks(Block.Of("body", byPass));
        var byNumber = Node("select.edges", ("select", Group(Ref(box), Ref(which))));
        var graph = Graph.Of(box, which, byNumber, loop);

        var json = GraphFile.Write(graph);
        Assert.Matches("\"take\": \\{\\s*\"node\": \"" + which.Id.Value + "\"\\s*\\}", json);
        Assert.Matches("\"take\": \\{\\s*\"loop\": \"" + loop.Id.Value + "\"\\s*\\}", json);
        var read = GraphFile.Read(json);
        Assert.Equal(json, GraphFile.Write(read));
        Assert.Equal(graph.Nodes[2].Arguments["select"], read.Nodes[2].Arguments["select"]);

        // A pass taken outside its loop, and a number below the node, are refused where the file is checked, as they
        // are anywhere else an argument goes: nothing inside a step escapes the check.
        var outside = Assert.Throws<GraphFileException>(() => GraphFile.Write(Graph.Of(box, loop.WithBlocks(Block.Of("body")), byPass)));
        Assert.Contains("step 2, its \"take\": it takes the count of \"passes\", and isn't inside that loop.", outside.Message, StringComparison.Ordinal);
        var below = Assert.Throws<GraphFileException>(() => GraphFile.Write(Graph.Of(box, byNumber, which)));
        Assert.Contains("step 2, its \"take\": it refers to \"which\", which it can't see", below.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_text_writes_a_place_from_elsewhere_in_the_brackets_and_reads_it_through_the_caller()
    {
        var count = new NodeReference(new NodeId("count"));
        var steps = SelectorSteps.Of([GroupStep.AlongAxis(SelectorStep.Axis("X"), count), GroupStep.ByMeasure(ShapeKey.Length, 2)]);
        Assert.Equal(".GroupBy(Axis.X)[@count].GroupBy(ShapeKey.Length)[2]", steps.Write(_ => "@count"));
        Assert.Equal(".GroupBy(Axis.X)[…].GroupBy(ShapeKey.Length)[2]", steps.ToString()); // for a message: never read back
        Assert.False(steps.IsWrittenIn);

        var read = SelectorSteps.Parse(".GroupBy(Axis.X)[pass(@holes[0]) + 1].GroupBy(ShapeKey.Length)[2]", (written, _) =>
        {
            Assert.Equal("pass(@holes[0]) + 1", written); // whole, brackets inside it and all
            return count;
        });
        Assert.Equal(steps, read);

        // A number written in is never passed to the caller, and with no caller anything else is refused.
        Assert.Equal(SelectorSteps.Parse(".GroupBy(Axis.Z)[^2]"), SelectorSteps.Parse(".GroupBy(Axis.Z)[^2]", (_, _) => throw new InvalidOperationException()));
        var refused = Assert.Throws<SelectorException>(() => SelectorSteps.Parse(".GroupBy(Axis.Z)[@count]"));
        Assert.Contains("not \"@count\"", refused.Message, StringComparison.Ordinal);
    }

    // ----- The C# (C9)

    [Fact]
    public async Task A_loops_pass_in_a_step_is_exported_through_a_helper_that_counts_as_the_graph_does()
    {
        var box = Box(30, 20, 10).Named("plate");
        var loop = Node("flow.repeat", ("from", Ref(box)), ("count", Plain(2))).Named("rounded");
        // Each pass rounds one end's upright edges of the running result: the first group along X (0), then the last
        // (0 − 1 = −1, counted from the end).
        var take = Call("math.subtract", ("a", Plain(0)), ("b", new LoopVariable(loop.Id)));
        var fillet = Node("op.fillet", ("edges", new Selector(Selects.Edges, Ref(loop),
            SelectorSteps.Of([new ParallelStep(SelectorStep.Axis("Z")), GroupStep.AlongAxis(SelectorStep.Axis("X"), take)]), null)), ("radius", Mm(2)));
        loop = loop.WithBlocks(Block.Of("body", fillet));
        var graph = Graph.Of(box, loop);

        var code = CSharpExport.Export(graph);
        Assert.Contains(".GroupBy(Axis3D.XAxis)[Places.GroupPlace(", code, StringComparison.Ordinal);
        Assert.Contains("public static Index GroupPlace(double place)", code, StringComparison.Ordinal);
        var worked = (await new Evaluator().Evaluate(graph, Token))[loop.Id];
        Assert.True(worked is PartValue, (worked as ErrorValue)?.Message);
        Assert.Equal(((PartValue)worked).Part.Volume, Assert.IsType<Part>(ExportTests.Run(code), exactMatch: false).Volume, 6);

        // Written in, a place is Kerf's own text, and no helper is written.
        var plain = CSharpExport.Export(Graph.Of(box, Node("op.fillet", ("edges", Select("select.edges", Ref(box), ".GroupBy(Axis.X)[^2]")), ("radius", Mm(1)))));
        Assert.Contains("plate.Edges().GroupBy(Axis3D.XAxis)[^2]", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("GroupPlace", plain, StringComparison.Ordinal);
    }

    [Fact]
    public void A_fillet_with_nothing_chosen_says_so_in_the_code_it_exports()
    {
        var box = Box(30, 20, 10).Named("plate");
        var fillet = Node("op.fillet", ("edges", Select("select.edges", Ref(box), null)), ("radius", Mm(2))).Named("rounded");
        var shell = Node("op.shell", ("openings", Select("select.faces", Ref(fillet), null)), ("thickness", Mm(1))).Named("hollow");
        var code = CSharpExport.Export(Graph.Of(box, fillet, shell));
        Assert.Matches("// No edges chosen yet: nothing is rounded\\.\\s*\\n\\s*Part rounded = plate;", code);
        Assert.Matches("// No faces chosen yet: nothing is hollowed\\.\\s*\\n\\s*Part hollow = rounded;", code);
    }

    // ----- Where each selector is written, and what the evaluator says it gave

    [Fact]
    public async Task The_evaluator_says_what_each_selector_gave_by_where_it_is_written()
    {
        var box = Box(30, 20, 10).Named("plate");
        var named = Node("select.edges", ("select", Select("select.edges", Ref(box), Uprights))).Named("uprights");
        var fillet = Node("op.fillet", ("edges", Select("select.edges", Ref(box), ".GroupBy(Axis.Z).Last()")), ("radius", Mm(1)));
        var moved = Call("plane.offset", ("plane", Select("select.faces", Ref(box), ".GroupBy(Axis.Z).Last()")), ("distance", Mm(2)));
        var mirror = Node("op.mirror", ("shape", Ref(box)), ("plane", moved));
        var failed = Node("op.fillet", ("edges", Select("select.edges", Ref(box), ".GroupBy(Axis.Z).Last()")), ("radius", Mm(50)));
        var (_, selections) = await Run(Graph.Of(box, named, fillet, mirror, failed));

        // The same names a walk of the graph gives (SelectorPlace.In), so what was worked out can be read against it.
        Assert.Equal(["select"], SelectorPlace.In(named).Select(found => found.Path));
        Assert.Equal(["edges"], SelectorPlace.In(fillet).Select(found => found.Path));
        Assert.Equal(["plane/plane"], SelectorPlace.In(mirror).Select(found => found.Path));

        Assert.Equal(4, Assert.IsType<EdgesValue>(Assert.Single(selections[new SelectorPlace(named.Id, "select")])).Count);
        Assert.Equal(4, Assert.IsType<EdgesValue>(Assert.Single(selections[new SelectorPlace(fillet.Id, "edges")])).Count);
        Assert.Equal(1, Assert.IsType<FacesValue>(Assert.Single(selections[new SelectorPlace(mirror.Id, "plane/plane")])).Count);
        // A node that failed still says what its selector gave: the shape it was given, to show the failure on.
        var given = Assert.IsType<EdgesValue>(Assert.Single(selections[new SelectorPlace(failed.Id, "edges")]));
        Assert.Equal(new Box(30, 20, 10).Volume, Assert.IsType<Part>(given.Of, exactMatch: false).Volume, 6);

        // And one written at a place can be changed there, leaving the rest of the node as it was.
        var changed = SelectorPlace.With(mirror, "plane/plane", selector => selector.Paid(new Expectation(1, ["plane"]) { Elements = [new Element("plane", [0, 0, 10], [30, 20, 0], 600, [[0, 0, 1]])] }));
        Assert.NotNull(SelectorPlace.In(changed).Single().Selector.Expect);
        Assert.Equal(Mm(2), ((Call)changed.Arguments["plane"]).Arguments["distance"]);
        Assert.Same(mirror, SelectorPlace.With(mirror, "plane/nothing", selector => selector.Paid(new Expectation(1, ["plane"]) { Elements = [new Element("plane", [0, 0, 0], [0, 0, 0], 0, [[0, 0, 1]])] })));
    }

    // ----- What a step holds can be reached, and changed

    // A step that names a node for what it made (D5's made-by, F14), as far as a traversal can tell: enough to hold
    // the one rule that step will need, that a step taking another's place leaves the node it names alone (D2.3).
    private sealed record MadeBy(Argument By) : SelectorStep
    {
        public override string Write(Func<Argument, string> argument) => $"MadeBy({argument(By)})";

        public override IReadOnlyList<KeyValuePair<string, Argument>> Arguments => [new("node", By)];

        public override SelectorStep With(Func<Argument, Argument> map) => map(By) is var by && ReferenceEquals(by, By) ? this : new MadeBy(by);

        public override string Maker => "node";
    }

    [Fact]
    public void Everything_a_selector_holds_is_reached_and_a_step_taking_a_place_leaves_a_maker_alone()
    {
        var (plate, count, cut, fillet) = (new NodeReference(new NodeId("plate")), new NodeReference(new NodeId("count")),
            new NodeReference(new NodeId("cut")), new NodeReference(new NodeId("fillet")));
        var steps = SelectorSteps.Of([new MadeBy(cut), GroupStep.AlongAxis(SelectorStep.Axis("X"), count), new TypeStep(GeometryKind.Line)]);
        var selector = new Selector(Selects.Edges, cut, steps, null);

        // Its shape, then each argument each step holds: an axis and a place among them.
        Assert.Equal([cut, cut, SelectorStep.Axis("X"), count], selector.Arguments);

        // A rename, a copy, a delete: every reference is followed, the maker's included.
        Argument To(Argument a, NodeReference from, NodeReference to) => a.Equals(from) ? to : a;
        var copied = selector.Following(a => To(To(a, cut, fillet), count, plate));
        Assert.Equal([fillet, fillet, SelectorStep.Axis("X"), plate], copied.Arguments);

        // A step added that takes cut's place (D2, rule 3): the shape follows; the node the step names stays.
        var placed = selector.Following(a => To(a, cut, fillet), takingPlace: true);
        Assert.Equal([fillet, cut, SelectorStep.Axis("X"), count], placed.Arguments);

        // Nothing to change gives back the very same selector, so a caller can tell.
        Assert.Same(selector, selector.Following(a => a));
        Assert.Same(steps, steps.With(a => a));
    }

    // ----- What a selector is owed (D6)

    [Fact]
    public void What_a_selector_is_owed_follows_it_and_is_made_anew_when_it_becomes_another_selector()
    {
        var plate = new NodeReference(new NodeId("plate"));
        var cut = new NodeReference(new NodeId("cut"));
        var expect = new Expectation(4, ["line"]) { Elements = [.. Enumerable.Repeat(new Element("line", [0, 0, 5], [30, 0, 0], 30, [[0, -1, 0], [0, 0, 1]]), 4)] };
        var selector = new Selector(Selects.Edges, plate, SelectorSteps.Parse(Uprights), null);
        Assert.True(selector.IsOwed);

        // Kept by what keeps the selector: its shape's reference followed (a step taking plate's place), and being paid.
        var followed = selector.Following(a => a.Equals(plate) ? cut : a);
        Assert.Same(selector.Owed, followed.Owed);
        Assert.Equal(cut, followed.Of);
        var paid = followed.Paid(expect);
        Assert.Same(selector.Owed, paid.Owed);
        Assert.Equal(expect, paid.Expect);
        Assert.False(paid.IsOwed);

        // Made anew by what makes another selector of it: another shape chosen, another rule, what it remembers set by
        // hand; and by the constructor, always.
        Assert.NotSame(selector.Owed, (selector with { Of = cut }).Owed);
        Assert.NotSame(selector.Owed, (selector with { Steps = SelectorSteps.All }).Owed);
        Assert.NotSame(selector.Owed, (selector with { Expect = expect }).Owed);
        Assert.NotSame(selector.Owed, new Selector(Selects.Edges, plate, SelectorSteps.Parse(Uprights), null).Owed);

        // It is not part of what the selector is: two that differ only in it are equal, and hash alike.
        var twin = new Selector(Selects.Edges, plate, SelectorSteps.Parse(Uprights), null);
        Assert.Equal(selector, twin);
        Assert.Equal(selector.GetHashCode(), twin.GetHashCode());
        Assert.NotEqual(selector, paid);

        // With no rule there is nothing to be owed.
        Assert.False(new Selector(Selects.Edges, plate, null, null).IsOwed);
    }
}
