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
/// A suppressed node (D2 of docs/format-4.md, "Suppress"): kept, but left out of the model as a delete would take it out.
/// What uses it is handed what a delete would hand it (its base, where the use takes it whole and the kind fits); where a
/// delete would leave it with nothing, the node using it is off with it, and hands on its own base by the same rule. Off
/// is the evaluator's third outcome: never an error, never run, and worked out, never stored.
/// </summary>
public sealed class SuppressTests
{
    private static readonly CancellationToken Token = TestContext.Current.CancellationToken;

    private static Node Off(Node node) => node with { Suppressed = true };

    private static Task<IReadOnlyDictionary<NodeId, Value>> Run(Graph graph, Evaluator? evaluator = null) => (evaluator ?? new Evaluator()).Evaluate(graph, Token);

    private static Node Cylinder() => Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(30)), ("align", Choice("centre")));

    private static Node Moved(Node of) => Node("op.move", ("shape", Ref(of)), ("by", Vector(5, 0, 0)));

    [Fact]
    public async Task A_suppressed_fillet_hands_on_the_very_value_its_base_gave()
    {
        var plate = Box(30, 20, 10).Named("plate");
        var round = Node("op.fillet", ("edges", TopOf("select.edges", Ref(plate))), ("radius", Mm(1))).Named("round");
        var moved = Moved(round);
        var results = await Run(Graph.Of(plate, Off(round), moved));

        var off = Assert.IsType<OffValue>(results[round.Id]);
        Assert.Equal(round.Id, off.Root);
        Assert.Same(results[plate.Id], off.Passed);
        // What used it works on the plate, as a delete would leave it.
        var deleted = await Run(Graph.Of(plate, moved.WithArgument("shape", Ref(plate))));
        Assert.Equal(PartOf(deleted[moved.Id]).Volume, PartOf(results[moved.Id]).Volume, 9);
        Assert.Equal(30 * 20 * 10, PartOf(results[moved.Id]).Volume, 6);
    }

    [Fact]
    public async Task What_uses_a_suppressed_box_is_off_with_it_and_never_an_error()
    {
        var box = Box(10, 10, 10).Named("box");
        var moved = Moved(box);
        var again = Moved(moved);
        var results = await Run(Graph.Of(Off(box), moved, again));

        Assert.Equal(new OffValue(box.Id, null), results[box.Id]);
        // A Move's base is its shape, itself off with nothing: off, naming the first suppressed node up the chain.
        Assert.Equal(new OffValue(box.Id, null), results[moved.Id]);
        Assert.Equal(new OffValue(box.Id, null), results[again.Id]);
        Assert.DoesNotContain(results.Values, v => v is ErrorValue);
    }

    [Fact]
    public async Task A_cut_whose_tool_is_off_hands_its_target_on()
    {
        var plate = Box(30, 20, 10).Named("plate");
        var hole = Off(Cylinder().Named("hole"));
        var cut = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(hole))).Named("drilled");
        var moved = Moved(cut);
        var results = await Run(Graph.Of(plate, hole, cut, moved));

        var off = Assert.IsType<OffValue>(results[cut.Id]);
        Assert.Equal(hole.Id, off.Root);
        Assert.Same(results[plate.Id], off.Passed);
        Assert.Equal(30 * 20 * 10, PartOf(results[moved.Id]).Volume, 6);
    }

    [Fact]
    public async Task An_extrusion_joined_to_a_plate_hands_the_plate_on_and_a_new_solid_gives_nothing()
    {
        var plate = Box(30, 20, 10).Named("plate");
        var sketch = Off(Rect(5, 5).Named("boss"));
        var joined = Node("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(4)), ("result", Choice("join")), ("target", Ref(plate)));
        var alone = Node("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(4)));
        var usesAlone = Moved(alone);
        var results = await Run(Graph.Of(plate, sketch, joined, alone, usesAlone));

        Assert.Equal(new OffValue(sketch.Id, results[plate.Id]), results[joined.Id]);
        Assert.Equal(new OffValue(sketch.Id, null), results[alone.Id]);
        Assert.Equal(new OffValue(sketch.Id, null), results[usesAlone.Id]);
    }

    [Fact]
    public async Task A_number_used_in_an_expression_is_lost_whole()
    {
        var size = Node("value.number", ("value", Mm(12))).Named("size");
        var box = Node("part.box", ("length", new Call("math.multiply", 1, Graphs.Node.Args(("a", Ref(size)), ("b", Plain(2))))), ("width", Mm(5)), ("height", Mm(5)));
        var direct = Node("part.box", ("length", Ref(size)), ("width", Mm(5)), ("height", Mm(5)));
        var results = await Run(Graph.Of(Off(size), box, direct));
        Assert.Equal(new OffValue(size.Id, null), results[box.Id]);
        Assert.Equal(new OffValue(size.Id, null), results[direct.Id]);
    }

    [Fact]
    public async Task A_path_into_a_suppressed_group_is_lost_and_one_through_a_group_to_an_off_step_is_handed_on()
    {
        var inner = Box(10, 10, 10).Named("body");
        var round = Off(Node("op.fillet", ("edges", TopOf("select.edges", Ref(inner))), ("radius", Mm(1))).Named("round"));
        var group = Node("value.group").Named("part").WithBlocks(Block.Of("nodes", inner, round));
        var through = Node("op.move", ("shape", new PathReference(Ref(group), Schematiq.Collections.SchematiqList.Create<PathStep>(new NameStep("round")))), ("by", Vector(1, 0, 0)));
        var results = await Run(Graph.Of(group, through));
        Assert.Equal(1000, PartOf(results[through.Id]).Volume, 6);
        // The group's shape is its last node that makes one and isn't off, as a delete would leave it.
        Assert.Equal(1000, PartOf(Assert.IsType<GroupValue>(results[group.Id]).Shape!).Volume, 6);

        var into = Node("op.move", ("shape", new PathReference(Ref(group), Schematiq.Collections.SchematiqList.Create<PathStep>(new NameStep("body")))), ("by", Vector(1, 0, 0)));
        var offGroup = Off(group);
        var lost = await Run(Graph.Of(offGroup, into));
        Assert.Equal(new OffValue(group.Id, null), lost[into.Id]);
        // What it holds is off with it.
        Assert.Equal(new OffValue(group.Id, null), lost[inner.Id]);
    }

    [Fact]
    public async Task A_move_of_a_group_whose_every_shape_is_off_is_off_with_the_step_not_an_error()
    {
        var body = Off(Box(10, 10, 10).Named("body"));
        var round = Node("op.fillet", ("edges", TopOf("select.edges", Ref(body))), ("radius", Mm(1))).Named("round");
        var group = Node("value.group").Named("part").WithBlocks(Block.Of("nodes", body, round));
        var moved = Moved(group);
        var results = await Run(Graph.Of(group, moved));
        Assert.Equal(new OffValue(body.Id, null), results[moved.Id]);
    }

    [Fact]
    public async Task A_block_gives_its_last_node_that_is_on()
    {
        var plate = Box(30, 20, 10).Named("plate");
        var round = Node("op.fillet", ("edges", TopOf("select.edges", Up)), ("radius", Mm(1)));
        var spare = Off(Box(5, 5, 5));
        var branch = Node("flow.if", ("condition", new Literal(new BooleanValue(true))))
            .WithBlocks(Block.Of("then", round, spare), Block.Of("else"));
        var graph = Linked(plate, branch);
        var results = await Run(graph);
        var rounded = PartOf(results[graph.Nodes[1].Blocks[0].Nodes[0].Id]).Volume;
        Assert.Equal(rounded, PartOf(results[branch.Id]).Volume, 9);

        // Every node of the branch off: it gives what it works on, as an empty branch does.
        var allOff = Linked(plate, branch.WithBlock("then", Schematiq.Collections.SchematiqList.Create(Off(round), spare)));
        var results2 = await Run(allOff);
        Assert.Equal(30 * 20 * 10, PartOf(results2[branch.Id]).Volume, 6);
    }

    [Fact]
    public async Task A_list_leaves_an_off_item_out_and_a_path_to_an_item_still_reaches_it()
    {
        var plate = Box(30, 20, 10).Named("plate");
        var a = Off(Cylinder());
        var b = Node("op.move", ("shape", Ref(plate)), ("by", Vector(0, 0, 50)));
        var list = Node("value.list").Named("tools").WithBlocks(Block.Of("items", a, b));
        var count = Node("list.count", ("list", Ref(list)));
        var second = Node("op.move", ("shape", new PathReference(Ref(list), Schematiq.Collections.SchematiqList.Create<PathStep>(new IndexStep(1)))), ("by", Vector(1, 0, 0)));
        var first = Node("op.move", ("shape", new PathReference(Ref(list), Schematiq.Collections.SchematiqList.Create<PathStep>(new IndexStep(0)))), ("by", Vector(1, 0, 0)));
        var results = await Run(Graph.Of(plate, list, count, second, first));
        Assert.Equal(1, Assert.IsType<NumberValue>(results[count.Id]).Number);
        Assert.Equal(30 * 20 * 10, PartOf(results[second.Id]).Volume, 6);
        Assert.Equal(new OffValue(a.Id, null), results[first.Id]);
    }

    [Fact]
    public async Task A_made_by_step_naming_an_off_step_is_lost_never_handed_on()
    {
        var plate = Box(30, 20, 10).Named("plate");
        var hole = Cylinder().Named("hole");
        var cut = Off(Node("op.cut", ("target", Ref(plate)), ("tool", Ref(hole))).Named("drilled"));
        var rim = new Selector(Selects.Edges, Ref(cut), SelectorSteps.Of([new MadeByStep(Ref(cut))]), null);
        var round = Node("op.fillet", ("edges", rim), ("radius", Mm(0.5)));
        var results = await Run(Graph.Of(plate, hole, cut, round));
        // The rim's fillet is off with the cut, and hands on what the cut hands on: the plate, not some edges of it.
        Assert.Equal(new OffValue(cut.Id, results[plate.Id]), results[round.Id]);
    }

    [Fact]
    public async Task Suppressing_a_late_step_works_nothing_out_and_switching_it_back_on_takes_it_from_the_cache()
    {
        var plate = Box(30, 20, 10).Named("plate");
        var hole = Cylinder().Named("hole");
        var cut = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(hole))).Named("drilled");
        var round = Node("op.fillet", ("edges", TopOf("select.edges", Ref(cut))), ("radius", Mm(1))).Named("round");
        var on = Graph.Of(plate, hole, cut, round);
        var evaluator = new Evaluator();
        var first = await Run(on, evaluator);
        var worked = evaluator.Computations;

        var off = on.Replace(Off(round));
        var suppressed = await Run(off, evaluator);
        Assert.Equal(worked, evaluator.Computations);
        Assert.Same(suppressed[cut.Id], ((OffValue)suppressed[round.Id]).Passed);

        var back = await Run(on, evaluator);
        Assert.Equal(worked, evaluator.Computations);
        Assert.Same(PartOf(first[round.Id]), PartOf(back[round.Id])); // the very solid, from the cache

        // And the uncached evaluator, the oracle, agrees with the cached one, off and on.
        var oracle = await Run(off, new Evaluator { Caches = false });
        Assert.Equal(PartOf(((OffValue)suppressed[round.Id]).Passed!).Volume, PartOf(((OffValue)oracle[round.Id]).Passed!).Volume, 9);
    }

    [Fact]
    public async Task A_suppressed_node_in_a_sketchs_drawing_is_refused_by_the_file_and_left_on_by_the_evaluator()
    {
        var sketch = Rect(20, 10);
        var nodes = sketch.Blocks[0].Nodes;
        var at = nodes.ToList().FindIndex(Sketching.SketchNodes.IsGeometry);
        var line = nodes[at];
        var withOff = sketch.WithBlock(sketch.Blocks[0].Name, nodes.SetItem(at, Off(line)));
        var graph = Graph.Of(withOff);
        Assert.False(HandingOn.CanSuppress(graph, line.Id));
        Assert.NotNull(HandingOn.WhyNot(graph, line.Id));
        Assert.Contains("only a step of the model can be suppressed", Assert.Throws<GraphFileException>(() => GraphFile.Read(GraphFile.Write(graph))).Message,
            StringComparison.Ordinal);
        var results = await Run(graph);
        Assert.Equal(200, Assert.IsType<SketchValue>(results[sketch.Id]).Sketch.Area, 6);
    }

    [Fact]
    public void No_node_of_a_sketchs_drawing_can_be_suppressed_an_ellipse_and_its_construction_lines_among_them()
    {
        var oval = Sketching.SketchNodes.Create("ellipse oval (0, 0) (20, 0) 5\nfix oval");
        var graph = Graph.Of(oval);
        var inside = Sketching.SketchNodes.NodesOf(oval);
        Assert.True(inside.Count > 1); // the ellipse, its axes, what holds it
        Assert.All(inside, n => Assert.False(HandingOn.CanSuppress(graph, n.Id)));
        foreach (var n in inside)
        {
            var off = oval.WithBlock(oval.Blocks[0].Name, oval.Blocks[0].Nodes.SetItem(oval.Blocks[0].Nodes.ToList().FindIndex(x => x.Id == n.Id), Off(n)));
            Assert.Throws<GraphFileException>(() => GraphFile.Read(GraphFile.Write(Graph.Of(off))));
        }
    }

    [Fact]
    public void Suppressed_is_written_only_when_it_is_so_and_read_back()
    {
        var plate = Box(30, 20, 10).Named("plate");
        var on = GraphFile.Write(Graph.Of(plate));
        Assert.DoesNotContain("suppressed", on, StringComparison.Ordinal);
        var off = GraphFile.Write(Graph.Of(Off(plate)));
        Assert.Contains("\"suppressed\": true", off, StringComparison.Ordinal);
        Assert.True(GraphFile.Read(off).Nodes[0].Suppressed);
        Assert.False(GraphFile.Read(on).Nodes[0].Suppressed);
    }

    [Fact]
    public void Downstream_is_every_node_whose_result_may_come_through_a_suppressed_one()
    {
        var plate = Box(30, 20, 10).Named("plate");
        var round = Node("op.fillet", ("edges", TopOf("select.edges", Ref(plate))), ("radius", Mm(1))).Named("round");
        var moved = Moved(round);
        var other = Box(5, 5, 5);
        var on = Graph.Of(plate, round, moved, other);
        Assert.Empty(HandingOn.Downstream(on));
        var off = on.Replace(Off(round));
        Assert.Equal(new HashSet<NodeId> { round.Id, moved.Id }, HandingOn.Downstream(off).ToHashSet());
        Assert.Equal([round.Id], HandingOn.Suppressed(off).Select(n => n.Id));
    }

    [Fact]
    public async Task An_extrusion_up_to_the_face_of_a_node_that_is_off_is_off_with_it_or_follows_what_it_hands_on()
    {
        // A boss on a plate, up to the underside of a slab above it: the slab's face is a use of the slab, by a selector.
        var plate = Box(40, 40, 4).Named("plate");
        var raw = Box(40, 40, 3).Named("raw");
        var slab = Node("op.move", ("shape", Ref(raw)), ("by", Vector(0, 0, 20))).Named("slab");
        var square = Rect(10, 10).WithArgument("plane", PlaneOf("XY", 4)).Named("square");
        var boss = Node("op.extrude", ("profile", Ref(square)), ("extent", Choice("up-to-face")),
            ("face", Select("select.faces", Ref(slab), ".GroupBy(Axis.Z).First()")), ("result", Choice("join")), ("target", Ref(plate))).Named("boss");
        var graph = Graph.Of(plate, raw, slab, square, boss);
        var on = await Run(graph);
        var reaching = PartOf(on[boss.Id]).Volume;

        // The raw box suppressed: the slab is off with it, handing nothing on, so the face is lost and the boss is off with
        // the box, handing the plate on.
        var noBox = await Run(graph.Replace(Off(raw)));
        Assert.Equal(new OffValue(raw.Id, noBox[plate.Id]), noBox[boss.Id]);

        // The slab's move suppressed: it hands the raw box on, at the bed, so the boss goes up to that box's underside,
        // which it starts above: said by the Extrude's own rule, as any face it can't reach is.
        var noMove = await Run(graph.Replace(Off(slab)));
        Assert.IsNotType<OffValue>(noMove[boss.Id]);
        Assert.NotEqual(reaching, noMove[boss.Id] is PartValue p ? p.Part.Volume : -1);
    }

    [Fact]
    public async Task A_call_of_a_function_whose_every_step_is_off_is_off_with_it_never_an_empty_block()
    {
        var spare = Off(Node("part.sphere", ("diameter", Mm(8))).Named("spare"));
        var function = new Function("fn.spare", "Spare", Schematiq.Collections.SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)),
            Schematiq.Collections.SchematiqList.Create(spare));
        var plate = Box(30, 20, 10).Named("plate");
        var call = Graphs.Node.Create("fn.spare", 1, ("shape", Ref(plate)));
        var graph = Graph.Of(plate, call) with { Functions = Schematiq.Collections.SchematiqList.Create(function) };
        var results = await Run(graph);
        // Off with the step, handing on its first input, its base: as the rule says before anything runs.
        Assert.Equal(new OffValue(spare.Id, results[plate.Id]), results[call.Id]);
        Assert.Equal(new Off(spare.Id, true), HandingOn.Offs(graph, Registry.Default)[call.Id]);
        var preview = await new Evaluator().Preview(graph, function, Token);
        Assert.IsType<OffValue>(preview[spare.Id]);
    }

    [Fact]
    public async Task The_exported_code_leaves_an_off_step_out_says_so_and_builds_what_is_shown()
    {
        var plate = Box(30, 20, 10).Named("plate");
        var hole = Cylinder().Named("hole");
        var cut = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(hole))).Named("drilled");
        var size = Node("value.number", ("value", Mm(3))).Named("size") with { IsParameter = true };
        var peg = Node("part.box", ("length", Ref(size)), ("width", Mm(3)), ("height", Mm(3))).Named("peg");
        var joined = Node("op.join", ("target", Ref(cut)), ("tool", Ref(peg))).Named("joined");
        var round = Node("op.fillet", ("edges", TopOf("select.edges", Ref(joined))), ("radius", Mm(1))).Named("round");
        var graph = await Filled(Graph.Of(plate, hole, cut, size, peg, joined, round));
        // The hole and the size suppressed: the cut hands the plate on, the peg and its join are off with the size, and
        // the fillet, the last node, rounds the plate.
        var off = graph.Replace(Off(graph[hole.Id])).Replace(Off(graph[size.Id]));
        var results = await Run(off);
        var code = CSharpExport.Export(off);
        Assert.Contains("// 2 steps were suppressed in Swarf, and left out here as the model is without them: hole, size.", code, StringComparison.Ordinal);
        Assert.Contains("// drilled is off with hole, which is suppressed: left out, handing on what it works on.", code, StringComparison.Ordinal);
        Assert.Contains("// peg is off with size, which is suppressed, and hands nothing on: left out.", code, StringComparison.Ordinal);
        // No longer a parameter of Build, as it is with nothing off (the code carried has a size of its own, given no value).
        Assert.Contains("double size = ", CSharpExport.Export(graph), StringComparison.Ordinal);
        Assert.DoesNotContain("double size = ", code, StringComparison.Ordinal);
        var built = Assert.IsAssignableFrom<Part>(ExportTests.Run(code));
        Assert.Equal(PartOf(results[round.Id]).Volume, built.Volume, 6);
    }

    [Fact]
    public async Task Every_suppressed_kept_files_code_compiles_and_builds_what_is_shown()
    {
        var folder = Path.Combine(KeptFiles(), "suppressed");
        foreach (var path in Directory.EnumerateFiles(folder, "*.swarf").Order(StringComparer.Ordinal))
        {
            var graph = GraphFile.Read(File.ReadAllText(path));
            var results = await Run(graph);
            if (graph.Nodes.LastOrDefault(n => results[n.Id] is not OffValue { Passed: null }) is not { } last)
            {
                // Every node off with nothing to hand on: nothing to export, and said so.
                Assert.Contains("every node here is off", Assert.Throws<ExportException>(() => CSharpExport.Export(graph)).Message, StringComparison.Ordinal);
                continue;
            }

            var code = CSharpExport.Export(graph);
            Assert.Contains("suppressed in Swarf", code, StringComparison.Ordinal);
            var built = ExportTests.Run(code);
            switch (OffValue.Shown(results[last.Id]))
            {
                case PartValue part:
                    Assert.Equal(part.Part.Volume, Assert.IsAssignableFrom<Part>(built).Volume, 6);
                    break;
                case var other:
                    Assert.NotNull(other);
                    break;
            }
        }
    }

    private static string KeptFiles()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "files", "4");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("No tests/files/4 folder above the tests.");
    }

    private static Part PartOf(Value value) => Assert.IsType<PartValue>(value).Part;
}
