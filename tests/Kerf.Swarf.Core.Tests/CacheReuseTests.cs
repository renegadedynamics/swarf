using System.Collections.Concurrent;
using System.Globalization;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// An unchanged node is served from the cache, and gives a value what takes it recognises as the same (C12), for every
/// kind of node: so an edit works out what depends on it and nothing else, wherever it is and whatever comes before it (a
/// sketch's solve was worked out again at every run, and so was everything after it). Counted, never timed. And the
/// reverse, for safety: every edit gives exactly what an evaluator with an empty cache gives.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(48, "Every kept file with a sketch, worked out again after each edit: up to 48 s a file, 2 min 6 s in all on a loaded machine (25 December 2026).")]
public sealed class CacheReuseTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Node Extrude(Node profile, double distance = 5) => Node("op.extrude", ("profile", Ref(profile)), ("distance", Mm(distance)));

    private static Node Moved(Node shape, double x) => Node("op.move", ("shape", Ref(shape)), ("by", Vector(x, 0, 0)));

    private static Selector Edge(Node of, string steps) => new(Selection.Selects.Edges, Ref(of), Selection.SelectorSteps.Parse(steps), null);

    private static Selector Face(Node of, string steps) => new(Selection.Selects.Faces, Ref(of), Selection.SelectorSteps.Parse(steps), null);

    // A sketch on a plane, holding a circle 10 mm in from a solid's left top edge.
    private static Node HeldSketch(Node of, Argument plane, string name = "holes")
    {
        var sketch = Node(Flow.Sketch, ("plane", plane)).WithBlocks(Block.Of(SketchNodes.Nodes));
        sketch = ModelEdges.Add(sketch, Edge(of, ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()"), "left").Sketch;
        return SketchNodes.Add(sketch, ["circle a (-20, 0) 3", "da: distance a.center left = 10 mm", "diameter a = 6 mm"]).Sketch!.Named(name);
    }

    // ----- Each kind of node

    public static TheoryData<string> KindNames() => [.. Kinds().Select(k => k.Kind)];

    private static IEnumerable<(string Kind, Graph Graph, Node Measured)> Kinds()
    {
        {
            var s = Rect(20, 10);
            var e = Extrude(s);
            yield return ("sketch", Graph.Of(s, e, Moved(e, 1)), s);
        }
        {
            var box = Box(60, 40, 10);
            var s = HeldSketch(box, PlaneOf("XY", 10));
            var e = Extrude(s);
            yield return ("sketch held to a model edge", Graph.Of(box, s, e, Moved(e, 1)), s);
        }
        {
            var box = Box(60, 40, 10);
            var s = HeldSketch(box, Face(box, ".GroupBy(Axis.Z).Last()"));
            var e = Extrude(s);
            yield return ("sketch on a face", Graph.Of(box, s, e, Moved(e, 1)), s);
        }
        {
            var t = Node("sketch.text", ("text", new Literal(new TextValue("Hi"))), ("size", Mm(10)));
            var e = Extrude(t);
            yield return ("text", Graph.Of(t, e, Moved(e, 1)), t);
        }
        {
            var box = Box(60, 40, 10);
            var t = Node("sketch.text", ("text", new Literal(new TextValue("Hi"))), ("size", Mm(10)), ("plane", Face(box, ".GroupBy(Axis.Z).Last()")));
            var e = Extrude(t);
            yield return ("text on a face", Graph.Of(box, t, e, Moved(e, 1)), t);
        }
        {
            var s = Rect(20, 10);
            var p = Node("sketch.place", ("sketch", Ref(s)), ("plane", PlaneOf("XY", 5)));
            var e = Extrude(p);
            yield return ("place", Graph.Of(s, p, e, Moved(e, 1)), p);
        }
        {
            var s = Rect(20, 10);
            var p = Node("sketch.regions", ("curves", Ref(s)));
            var e = Extrude(p);
            yield return ("regions", Graph.Of(s, p, e, Moved(e, 1)), p);
        }
        {
            var s = Rect(20, 10);
            var p = Node("op.offset", ("shape", Ref(s)), ("distance", Mm(1)));
            var e = Extrude(p);
            yield return ("offset", Graph.Of(s, p, e, Moved(e, 1)), p);
        }
        {
            var s = Rect(20, 10);
            var p = Node("sketch.round-corners", ("sketch", Ref(s)), ("radius", Mm(1)));
            var e = Extrude(p);
            yield return ("round corners", Graph.Of(s, p, e, Moved(e, 1)), p);
        }
        foreach (var (operation, sizes) in new (string, (string, Argument)[])[]
                 {
                     ("sketch.chamfer-corners", [("length", Mm(1))]), ("sketch.hull", []), ("sketch.line-to-shape", [("width", Mm(1))]),
                 })
        {
            var s = Rect(20, 10);
            var p = Node(operation, [("sketch", Ref(s)), .. sizes]);
            var e = Extrude(p);
            yield return (operation, Graph.Of(s, p, e, Moved(e, 1)), p);
        }
        {
            var plane = Node("plane.offset", ("plane", PlaneOf("XZ")), ("distance", Mm(3)));
            var b = Box(10, 10, 10);
            var split = Node("op.split", ("shape", Ref(b)), ("plane", Ref(plane)));
            yield return ("plane", Graph.Of(plane, b, split, Moved(split, 1)), plane);
        }
        {
            // A block standing on the bed: its bottom left edge, along Y, lies in XY, where the square is drawn beside it.
            var b = Node("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)));
            var axis = Node("axis.of-edge", ("edge", Edge(b, ".ParallelTo(Axis.Y).GroupBy(Axis.X).First().GroupBy(Axis.Z).First()")), ("points", Choice("plus-y")));
            var s = Rect(4, 4);
            var placed = Node("op.move", ("shape", Ref(s)), ("by", Vector(10, 0, 0)));
            var turned = Node("op.revolve", ("sketch", Ref(placed)), ("axis", Ref(axis)), ("angle", Deg(90)));
            yield return ("axis", Graph.Of(b, axis, s, placed, turned, Moved(turned, 1)), axis);
        }
        {
            var b = Box(10, 10, 10);
            var sel = Selecting("select.edges", Ref(b), ".ParallelTo(Axis.Z)");
            var f = Node("op.fillet", ("edges", Ref(sel)), ("radius", Mm(1)));
            yield return ("selector node", Graph.Of(b, sel, f, Moved(f, 1)), sel);
        }
        {
            var b = Box(10, 10, 10);
            var f = Node("op.fillet", ("edges", Select("select.edges", Ref(b), ".GroupBy(Axis.X)[0]")), ("radius", Mm(1)));
            yield return ("a value with a warning (picked by number)", Graph.Of(b, f, Moved(f, 1)), f);
        }
        {
            var a = Box(10, 10, 10);
            var b = Box(5, 5, 20);
            var list = Node("value.list").WithBlocks(Block.Of("items", Moved(b, 1), Moved(b, -1)));
            var cut = Node("op.cut", ("target", Ref(a)), ("tool", Ref(list)));
            yield return ("list", Graph.Of(a, b, list, cut, Moved(cut, 1)), list);
        }
        {
            var b = Box(10, 10, 10);
            var group = Node("value.group").WithBlocks(Block.Of("nodes", Moved(b, 2).Named("m")));
            yield return ("group", Graph.Of(b, group, Moved(group, 1)), group);
        }
        {
            var body = Node("op.move", ("shape", new Input("shape")), ("by", Vector(1, 0, 0)));
            var function = new Function("fn.shift", "Shift", SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)), SchematiqList.Create(body));
            var b = Box(10, 10, 10);
            var call = Graphs.Node.Create("fn.shift", 1, ("shape", Ref(b)));
            yield return ("function call", Graph.Of(b, call, Moved(call, 1)) with { Functions = SchematiqList.Create(function) }, call);
        }
        {
            var b = Box(10, 10, 10);
            var loop = Node("flow.repeat", ("count", Plain(3)), ("from", Ref(b)));
            var m = Node("op.move", ("shape", Ref(loop)), ("by", Vector(1, 0, 0)));
            loop = loop.WithBlocks(Block.Of("body", m));
            yield return ("loop (marked made inside)", Graph.Of(b, loop, Moved(loop, 1)), loop);
        }
        {
            var b = Box(10, 10, 10);
            var choice = Node("flow.if", ("condition", new Literal(new BooleanValue(true))), ("from", Ref(b)));
            choice = choice.WithBlocks(Block.Of("then", Moved(b, 2)), Block.Of("else"));
            yield return ("if", Graph.Of(b, choice, Moved(choice, 1)), choice);
        }
        {
            var b = Box(10, 10, 10);
            var m = Moved(b, 3);
            yield return ("move (marked unrecorded)", Graph.Of(b, m, Moved(m, 1)), m);
        }
        {
            var helix = Node("curve.helix", ("pitch", Mm(5)), ("height", Mm(10)), ("diameter", Mm(20)));
            var circle = Disc(1);
            var swept = Node("op.sweep", ("sketch", Ref(circle)), ("path", Ref(helix)));
            yield return ("curve", Graph.Of(helix, circle, swept, Moved(swept, 1)), helix);
        }
    }

    [Theory]
    [MemberData(nameof(KindNames))]
    public async Task A_node_nothing_above_has_changed_is_served_from_the_cache_and_so_is_what_takes_it(string kind)
    {
        var (_, graph, measured) = Kinds().Single(k => k.Kind == kind);
        graph = await Filled(graph);
        var evaluator = new Evaluator();
        var first = await evaluator.Evaluate(graph, Token);
        Assert.IsNotType<ErrorValue>(first[graph.Nodes[^1].Id]);

        var again = await Evaluate(evaluator, graph);
        Assert.Equal(0, again.Computed);
        Assert.Empty(again.Worked);
        Assert.Equal(first[measured.Id], again.Values[measured.Id]);
        foreach (var node in graph.Nodes.SkipWhile(n => n.Id != measured.Id).Skip(1))
        {
            Assert.Same(Shape(first[node.Id]), Shape(again.Values[node.Id])); // the very solid or sketch, so what takes it is served too
        }
    }

    // ----- Edits: a sketch near the start, twenty features after it

    // A number at the top; a link drawn in a sketch, its centres that number, its radius a number in the sketch; extruded,
    // moved eighteen times and its upright edges rounded: twenty features after the sketch.
    private static (Graph Graph, Node Length, Node Sketch, Node Last) Link()
    {
        var length = Node("value.number", ("value", Mm(50))).Named("length");
        const string drawing = """
            line top (0, 8) (50, 8)
            arc right (50, 0) (50, -8) (50, 8)
            line bottom (50, -8) (0, -8)
            arc left (0, 0) (0, 8) (0, -8)
            coincident top.end right.end
            coincident right.start bottom.start
            coincident bottom.end left.end
            coincident left.start top.start
            tangent top right
            tangent bottom right
            tangent bottom left
            tangent top left
            horizontal top
            equal left right
            fix left.center
            distance left.center right.center = centres
            radius left = radius
            """;
        var outline = SketchNodes.Create(drawing,
            Node("value.number", ("value", Ref(length))).Named("centres"),
            Node("value.number", ("value", Mm(8))).Named("radius")).Named("outline");
        var nodes = new List<Node> { length, outline, Extrude(outline, 4).Named("link") };
        for (var i = 0; i < 18; i++)
        {
            nodes.Add(Moved(nodes[^1], 1));
        }

        var last = Node("op.fillet", ("edges", Select("select.edges", Ref(nodes[^1]), ".ParallelTo(Axis.Z)")), ("radius", Mm(1)));
        nodes.Add(last);
        return (Graph.Of([.. nodes]), length, outline, last);
    }

    private static Graph WithNumber(Graph graph, NodeId id, string argument, double value) =>
        graph.Replace(graph[id].WithArgument(argument, Mm(value)));

    private static Node Inner(Node sketch, string name) => SketchNodes.NodesOf(sketch).Single(n => n.Name == name);

    [Fact]
    public async Task An_edit_works_out_what_depends_on_it_and_nothing_else_after_a_sketch()
    {
        var (graph, length, sketch, last) = Link();
        graph = await Filled(graph);
        var evaluator = new Evaluator();
        await Evaluate(evaluator, graph);

        // The last node's number: the one fillet, and nothing else.
        var end = WithNumber(graph, last.Id, "radius", 1.5);
        var run = await Checked(evaluator, end);
        Assert.Equal(1, run.Computed);
        Assert.Equal([last.Id], run.Worked);

        // The number at the top: it, the solve, the extrude, the eighteen moves, the fillet's selection and the fillet, each
        // once. The sketch's number that takes it is the very same computation as the number's own (a Number of 55 mm), so
        // it is served from the cache. Every node at the top level is worked out again: each depends on the number.
        var top = WithNumber(end, length.Id, "value", 55);
        run = await Checked(evaluator, top);
        Assert.Equal(1 + 1 + 1 + 18 + 1 + 1, run.Computed);
        Assert.Equal(top.Nodes.Count, run.Worked.Count(id => top.Nodes.Any(n => n.Id == id)));

        // A number in the sketch: it, the solve and all that follows (twenty-three); not the number at the top.
        var inSketch = top.Replace(Inner(top[sketch.Id], "radius").WithArgument("value", Mm(7)));
        run = await Checked(evaluator, inSketch);
        Assert.Equal(1 + 1 + 1 + 18 + 1 + 1, run.Computed);
        Assert.DoesNotContain(length.Id, run.Worked);
        Assert.Contains(sketch.Id, run.Worked);

        // Undo, undo, undo, and redo them all: every one served from the cache.
        foreach (var state in new[] { top, end, graph, end, top, inSketch })
        {
            run = await Checked(evaluator, state);
            Assert.Equal(0, run.Computed);
            Assert.Empty(run.Worked);
        }
    }

    // ----- Edits: two sketches, the second held to a model edge of the solid made from the first

    private static async Task<(Graph Graph, Node First, Node Plate, Node Second, Node Last)> TwoSketches()
    {
        var first = Rect(60, 40).Named("outline");
        var plate = Extrude(first, 10).Named("plate");
        var second = HeldSketch(plate, Face(plate, ".GroupBy(Axis.Z).Last()"));
        var drilled = Node("op.extrude", ("profile", Ref(second)), ("distance", Mm(30)), ("extent", Choice("symmetric")), ("result", Choice("cut")),
            ("target", Ref(plate))).Named("drilled");
        var last = Node("op.fillet", ("edges", Select("select.edges", Ref(drilled), ".ParallelTo(Axis.Z).GroupBy(Axis.X).Last()")), ("radius", Mm(2)));
        var graph = await Filled(Graph.Of(first, plate, second, drilled, last));

        // As the app holds it once drawn: where its model edge is stored with it, so a change of the model is followed (D11).
        var snapshots = new ConcurrentDictionary<NodeId, Node>();
        await new Evaluator().Evaluate(graph, Token, onSnapshot: s => snapshots[s.Sketch] = s.Snapshot);
        graph = graph.Replace(Assert.Single(snapshots).Value);
        return (graph, first, plate, graph[second.Id], last);
    }

    [Fact]
    public async Task A_change_that_moves_a_model_edge_works_out_the_sketch_held_to_it_and_one_that_doesnt_doesnt()
    {
        var (graph, first, plate, second, last) = await TwoSketches();
        var evaluator = new Evaluator();
        var before = await Evaluate(evaluator, graph);
        var circle = Inner(second, "a").Id;

        // The last node's number: one operation.
        var end = WithNumber(graph, last.Id, "radius", 1);
        var run = await Checked(evaluator, end);
        Assert.Equal(1, run.Computed);
        Assert.Equal([last.Id], run.Worked);

        // The first sketch's width: the plate's left edge moves 5 mm, so the second sketch, held 10 mm in from it, is
        // solved again, and its circle moves with it.
        var wider = end.Replace(Inner(end[first.Id], "width").WithArgument("value", Mm(70)));
        run = await Checked(evaluator, wider);
        Assert.Contains(first.Id, run.Worked);
        Assert.Contains(plate.Id, run.Worked);
        Assert.Contains(second.Id, run.Worked);
        Assert.Contains(circle, run.Worked);
        var was = Assert.IsType<VectorValue>(Assert.IsType<GroupValue>(before.Values[circle]).Named["center"]);
        var now = Assert.IsType<VectorValue>(Assert.IsType<GroupValue>(run.Values[circle]).Named["center"]);
        Assert.Equal(was.X - 5, now.X, 9);

        // Its height only: the plate is another solid, but its left top edge is where it was on the sketch's plane... no:
        // the face is higher, so the edge seen on it is the same line. The sketch is worked out again (its model edge is
        // another edge) and gives the same drawing.
        var taller = wider.Replace(wider[plate.Id].WithArgument("distance", Mm(12)));
        run = await Checked(evaluator, taller);
        Assert.Contains(second.Id, run.Worked);
        Assert.DoesNotContain(first.Id, run.Worked);

        // A number in the second sketch: it, its solve and what follows; neither the first sketch nor the plate.
        var nearer = taller.Replace(Inner(taller[second.Id], "da").WithArgument("value", Mm(12)));
        run = await Checked(evaluator, nearer);
        Assert.DoesNotContain(first.Id, run.Worked);
        Assert.DoesNotContain(plate.Id, run.Worked);
        Assert.Contains(second.Id, run.Worked);
        Assert.Equal(4, run.Computed); // the solve (its dimension is part of it), the cut, the fillet's selection, the fillet

        foreach (var state in new[] { taller, wider, end, graph, end, wider, taller, nearer })
        {
            run = await Checked(evaluator, state);
            Assert.Equal(0, run.Computed);
        }
    }

    [Fact]
    public async Task A_sketch_that_did_change_is_never_taken_for_unchanged()
    {
        var (graph, first, plate, second, _) = await TwoSketches();
        var evaluator = new Evaluator();
        await Evaluate(evaluator, graph);
        var edits = new (string What, Graph Graph)[]
        {
            ("a dimension's value", graph.Replace(Inner(second, "da").WithArgument("value", Mm(11)))),
            ("the snapshot's fill: a geometry stored elsewhere", graph.Replace(second.WithBlock(SketchNodes.Nodes, SketchNodes.NodesOf(second)
                .Select(n => n.Name == "a" ? n.WithArgument("center", Vector(-21, 1, 0)) : n).ToSchematiqList()))),
            ("a constraint added", graph.Replace(SketchNodes.Add(second, ["horizontal a.center origin"]).Sketch!)),
            ("the plane", graph.Replace(second.WithArgument("plane", PlaneOf("XY", 3)))),
            ("a model edge moved", graph.Replace(graph[plate.Id].WithArgument("distance", Mm(14)))),
            ("the first sketch's width", graph.Replace(Inner(graph[first.Id], "width").WithArgument("value", Mm(64)))),
        };
        foreach (var (what, edited) in edits)
        {
            var run = await Checked(evaluator, edited, what);
            Assert.True(run.Worked.Contains(second.Id), $"{what}: the sketch wasn't worked out again");
        }
    }

    [Theory]
    [InlineData("sketch.text")]
    [InlineData(Flow.Sketch)]
    public async Task What_a_face_used_as_a_plane_says_is_never_stale_on_what_stands_on_it(string kind)
    {
        // A Text or a Sketch on a block's top face says what the face's selector says (BuiltIn.OnPlane): that it remembers
        // nothing yet, and once it is remembered, nothing. The Text's own work reads it, so it was a stale warning while
        // the face was the same.
        var box = Box(60, 40, 10);
        var top = Face(box, ".GroupBy(Axis.Z).Last()");
        var on = kind == Flow.Sketch
            ? Rect(20, 10).WithArgument("plane", top)
            : Node("sketch.text", ("text", new Literal(new TextValue("Hi"))), ("size", Mm(10)), ("plane", top));
        var graph = Graph.Of(box, on, Extrude(on));
        var evaluator = new Evaluator();
        var owed = await Checked(evaluator, graph);
        Assert.Contains(owed.Values[on.Id].Warnings, w => w.Code == BuiltIn.NotRemembered);

        var paid = await Checked(evaluator, await Filled(graph));
        Assert.DoesNotContain(paid.Values[on.Id].Warnings, w => w.Code == BuiltIn.NotRemembered);

        Assert.Equal(0, (await Checked(evaluator, graph)).Computed);
    }

    // ----- Warnings are in every key (the review of this branch)

    // A plate with one hole through it, or two: their top rims are what the selectors below select.
    private static Graph Drilled(int holes, out Node drilled)
    {
        var plate = Node("part.box", ("length", Mm(60)), ("width", Mm(40)), ("height", Mm(10))).Named("plate");
        var hole = Node("part.cylinder", ("diameter", Mm(10)), ("height", Mm(30)), ("align", Choice("centre"))).Named("hole");
        var nodes = new List<Node> { plate, hole };
        Argument tool = Ref(hole);
        if (holes == 2)
        {
            var other = Node("op.move", ("shape", Ref(hole)), ("by", Vector(20, 0, 0))).Named("other");
            var both = Node("value.list").WithBlocks(Block.Of("items", Node("op.move", ("shape", Ref(hole)), ("by", Vector(0, 0, 0))), other)).Named("holes");
            nodes.AddRange([both]);
            tool = Ref(both);
        }

        drilled = Node("op.cut", ("target", Ref(plate)), ("tool", tool)).Named("drilled");
        nodes.Add(drilled);
        return Graph.Of([.. nodes]);
    }

    private const string Rim = ".Where(GeomType.Circle).GroupBy(Axis.Z).Last()";

    // What the rim selector selected of the plate with two holes.
    private static async Task<Selection.Expectation> TwoRims()
    {
        var graph = Drilled(2, out var drilled);
        var part = Assert.IsType<PartValue>((await new Evaluator().Evaluate(graph, Token))[drilled.Id]).Part;
        return Expected(part, Selection.Selects.Edges, Selection.SelectorSteps.Parse(Rim))!;
    }

    // A sketch on the plate's top holding a ring concentric with a rim of a shape.
    private static Node Ring(Argument of, Selection.Expectation? remembered, Selection.CaseMap? cases = null)
    {
        var sketch = Node(Flow.Sketch, ("plane", PlaneOf("XY", 10))).WithBlocks(Block.Of(SketchNodes.Nodes));
        sketch = ModelEdges.Add(sketch, new Selector(Selection.Selects.Edges, of, Selection.SelectorSteps.Parse(Rim), remembered, cases), "rim").Sketch;
        return SketchNodes.Add(sketch, ["circle ring (0, 0) 9", "concentric ring rim", "diameter ring = 18 mm"]).Sketch!.Named("ring");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task A_loops_passes_that_solve_a_sketch_alike_each_say_what_their_own_selection_says(int rememberedAt)
    {
        // The review's case: a Repeat of two passes holding a sketch with a model edge on a hole's top rim, its selector
        // remembered for one pass when the plate had two holes (so it selected two rims); it has one now, and the other pass
        // remembers nothing (C14: each pass its own). Every pass sees the same edge, so the solve's inputs are the same at
        // each but for what the selector says, which differs by pass: the pass remembered says the selection changed, the
        // other that nothing is remembered. Served the first pass's solve, the second said only what the first did.
        var remembered = await TwoRims();
        var graph = Drilled(1, out var drilled);
        var loop = Node("flow.repeat", ("count", Plain(2)), ("from", Ref(drilled)));
        var ring = Ring(Ref(drilled), null, Selection.CaseMap.Of([new(Ways.Pass(null, loop.Id, rememberedAt), new Selection.CaseEntry(remembered))]));
        graph = Graph.Of([.. graph.Nodes, loop.WithBlocks(Block.Of("body", ring))]);

        var run = await Checked(new Evaluator(), graph);
        // The node shows the last pass's.
        Assert.Equal(rememberedAt == 1, run.Values[ring.Id].Warnings.Any(w => w.Code == BuiltIn.SelectionChanged));
        Assert.Equal(rememberedAt == 0, run.Values[ring.Id].Warnings.Any(w => w.Code == BuiltIn.NotRemembered));
    }

    [Fact]
    public async Task A_functions_body_previewed_with_two_calls_whose_selections_warn_differently_says_each_ones_own()
    {
        // A body holding the loop above, its count an input, its selector remembered for pass 2 previewed with the
        // defaults' way. Called for one pass, that pass remembers nothing; called for two, the second pass says the
        // selection changed. The edge is the same, so each pass's solve has the same inputs but for what is said.
        var remembered = await TwoRims();
        var plate = Drilled(1, out var drilled);
        var loop = Node("flow.repeat", ("count", new Input("count")), ("from", new Input("shape")));
        var ring = Ring(new Input("shape"), null, Selection.CaseMap.Of([new($"fn.ring/{Ways.Pass(null, loop.Id, 1)}", new Selection.CaseEntry(remembered))]));
        loop = loop.WithBlocks(Block.Of("body", ring));
        var function = new Function("fn.ring", "Ring",
            SchematiqList.Create(new FunctionInput("shape", ValueKind.Part), new FunctionInput("count", ValueKind.Number, Dimension.None)), SchematiqList.Create(loop));
        var graph = Graph.Of([.. plate.Nodes, Graphs.Node.Create("fn.ring", 1, ("shape", Ref(drilled)), ("count", Plain(1))),
                              Graphs.Node.Create("fn.ring", 1, ("shape", Ref(drilled)), ("count", Plain(2)))]) with { Functions = SchematiqList.Create(function) };
        var shape = (await new Evaluator().Evaluate(graph, Token))[drilled.Id];

        var evaluator = new Evaluator();
        foreach (var (count, changed) in new[] { (1, false), (2, true), (1, false) })
        {
            var given = new Dictionary<string, Value>(StringComparer.Ordinal) { ["shape"] = shape, ["count"] = new NumberValue(count, Dimension.None) };
            var warm = await evaluator.Preview(graph, function, given, Token);
            var cold = await Uncached().Preview(graph, function, given, Token);
            foreach (var node in new Graph(function.Body).AllNodes())
            {
                Assert.Equal(Said(cold.GetValueOrDefault(node.Id)), Said(warm.GetValueOrDefault(node.Id)));
            }

            Assert.Equal(changed, warm[ring.Id].Warnings.Any(w => w.Code == BuiltIn.SelectionChanged));
        }
    }

    [Fact]
    public async Task A_snapshot_a_loops_passes_give_alike_is_told_once()
    {
        // A sketch owing its snapshot (its model edge has no place stored) in a loop of three passes, each solving it alike:
        // told once, not again for each pass the cache serves.
        var box = Box(60, 40, 10);
        var loop = Node("flow.repeat", ("count", Plain(3)), ("from", Ref(box)));
        var sketch = HeldSketch(box, PlaneOf("XY", 5));
        var graph = Graph.Of(box, loop.WithBlocks(Block.Of("body", sketch)));
        var told = new ConcurrentBag<SnapshotResult>();
        await new Evaluator().Evaluate(graph, Token, onSnapshot: told.Add);
        Assert.Single(told);
    }

    [Fact]
    public async Task A_fault_in_a_solve_is_thrown_to_the_boundary_and_never_cached()
    {
        // C23: a fault in Swarf's own code reaches the store's fault boundary, said and logged there, never shown as the
        // maker's mistake nor kept: the next run tries again.
        var faults = 0;
        var evaluator = new Evaluator { SolveFault = _ => Interlocked.Increment(ref faults) == 1 ? new InvalidOperationException("A fault made for the test.") : null };
        var sketch = Rect(20, 10);
        var graph = Graph.Of(sketch, Extrude(sketch));
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => evaluator.Evaluate(graph, Token));
        Assert.Equal("A fault made for the test.", thrown.Message);
        Assert.Equal(0, evaluator.CachedResults);

        var again = await evaluator.Evaluate(graph, Token);
        Assert.IsType<PartValue>(again[graph.Nodes[1].Id]);
        Assert.Equal(2, faults);
    }

    [Fact]
    public async Task A_warning_is_on_the_node_that_owns_it_and_only_a_travelling_one_goes_on_with_what_takes_it()
    {
        // Value.Warnings: not passed on. A sketch's dimension that is redundant says so; a Number taking it, and one taking
        // that, don't (they once echoed it, being given their input as it was). A warning raised to travel (RaisedAt) goes
        // on with every node given a value that carries it.
        var sketch = SketchNodes.Add(Rect(20, 10), ["extra: length top = 20 mm"]).Sketch!.Named("sk");
        var n1 = Node("value.number", ("value", new PathReference(Ref(sketch), SchematiqList.Create<PathStep>(new NameStep("extra")))), ("kind", Choice("length")));
        var n2 = Node("value.number", ("value", Ref(n1)), ("kind", Choice("length")));
        var travelling = new Notice("swarf.test-travelling", "Raised to travel.") { RaisedAt = sketch.Id };
        var given = Node("value.number", ("value", new Literal(new NumberValue(5, Dimension.Length) { Warnings = [travelling] })), ("kind", Choice("length")));
        var n3 = Node("value.number", ("value", Ref(given)), ("kind", Choice("length")));
        var n4 = Node("value.number", ("value", Ref(n3)), ("kind", Choice("length")));
        var graph = Graph.Of(sketch, n1, n2, given, n3, n4);
        var run = await Checked(new Evaluator(), graph);

        var extra = Inner(sketch, "extra").Id;
        Assert.Contains(run.Values[extra].Warnings, w => w.Code == "sketching.redundant");
        Assert.Empty(run.Values[n1.Id].Warnings);
        Assert.Empty(run.Values[n2.Id].Warnings);
        foreach (var node in new[] { n3, n4 })
        {
            Assert.Equal(sketch.Id, Assert.Single(run.Values[node.Id].Warnings).RaisedAt);
        }
    }

    // ----- The shipped files that hold sketches

    public static TheoryData<string> SketchFiles() =>
    [
        .. Directory.GetFiles(KeptFiles(), "*.swarf", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f).Contains("\"sketch.", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(KeptFiles(), f).Replace('\\', '/'))
            .Order(StringComparer.Ordinal),
    ];

    [Theory]
    [MemberData(nameof(SketchFiles))]
    public async Task A_kept_file_with_a_sketch_works_out_only_what_an_edit_changes(string file)
    {
        var graph = GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(KeptFiles(), file), Token));
        var evaluator = new Evaluator();
        await Checked(evaluator, graph);
        Assert.Equal(0, (await Checked(evaluator, graph)).Computed);

        // The last node's first number written in: that node alone, or nothing where the node doesn't use it (a Hole's depth
        // where it goes through).
        var lastNode = graph.Nodes[^1];
        if (!Flow.HasBlocks(Registry.Default.Find(lastNode.Operation)!) &&
            lastNode.Arguments.OrderBy(a => a.Key, StringComparer.Ordinal).FirstOrDefault(a => a.Value is Literal { Value: NumberValue }) is { Key: { } name, Value: Literal { Value: NumberValue n } })
        {
            var edited = graph.Replace(lastNode.WithArgument(name, new Literal(n with { Number = n.Number * 0.9 })));
            var run = await Checked(evaluator, edited);
            Assert.True(run.Computed <= 1, $"{run.Computed} worked out"); // none where it fails before it runs (a Hole with no target)
            Assert.Subset(new HashSet<NodeId> { lastNode.Id }, run.Worked);
            Assert.Equal(0, (await Checked(evaluator, graph)).Computed); // undo
            Assert.Equal(0, (await Checked(evaluator, edited)).Computed); // redo
        }

        // Each sketch's first dimension written in: the sketch and what follows it, never a node before it that it doesn't
        // take; and undone, nothing.
        foreach (var sketch in graph.AllNodes().Where(n => n.Operation == Flow.Sketch).ToList())
        {
            if (SketchNodes.NodesOf(sketch).FirstOrDefault(n => SketchNodes.IsDimension(n) && n.Arguments.GetValueOrDefault("value") is Literal { Value: NumberValue })
                is not { } dimension)
            {
                continue;
            }

            var given = (NumberValue)((Literal)dimension.Arguments["value"]).Value;
            var edited = graph.Replace(dimension.WithArgument("value", new Literal(given with { Number = given.Number * 1.1 })));
            var run = await Checked(evaluator, edited, $"{sketch.Name}'s {dimension.Name}");
            Assert.Contains(sketch.Id, run.Worked);
            var at = graph.Nodes.ToList().FindIndex(n => n.Id == sketch.Id);
            foreach (var before in graph.Nodes.Take(Math.Max(at, 0)))
            {
                Assert.DoesNotContain(before.Id, run.Worked);
            }

            Assert.Equal(0, (await Checked(evaluator, graph)).Computed);
        }
    }

    // ----- Measuring, and the check against an evaluator with an empty cache

    private sealed record Counted(IReadOnlyDictionary<NodeId, Value> Values, long Computed, HashSet<NodeId> Worked);

    // An evaluation: its results, how many operations it worked out, and the nodes whose own work was done again (not a
    // group, a list, a loop, an if or a call, whose work is their nodes').
    private static async Task<Counted> Evaluate(Evaluator evaluator, Graph graph)
    {
        var before = evaluator.Computations;
        var worked = new ConcurrentBag<NodeId>();
        var values = await evaluator.Evaluate(graph, Token, r =>
        {
            if (!r.FromCache && graph.Find(r.Node)?.Node is { } node && OwnWork(node))
            {
                worked.Add(r.Node);
            }
        });
        return new Counted(values, evaluator.Computations - before, [.. worked]);
    }

    // A selector node's work is its selection, served from the cache when it can be, though its result never says so.
    private static bool OwnWork(Node node) =>
        !node.Operation.StartsWith(Function.Prefix, StringComparison.Ordinal) && !BuiltIn.IsSelectorNode(node.Operation) &&
        (node.Operation == Flow.Sketch || Registry.Default.Find(node.Operation) is not { } op || !Flow.HasBlocks(op));

    /// <summary>An evaluator that caches nothing at all: every operation, selection and solve worked out each time it
    /// is asked for, within a run too. What a cached result must be, to the bit.</summary>
    public static Evaluator Uncached() => new() { Caches = false };

    // The same, checked against what an evaluator that caches nothing gives: every node's result, to the bit.
    private static async Task<Counted> Checked(Evaluator evaluator, Graph graph, string what = "")
    {
        var warm = await Evaluate(evaluator, graph);
        var cold = await Uncached().Evaluate(graph, Token);
        foreach (var node in graph.AllNodes())
        {
            Assert.True(Said(cold.GetValueOrDefault(node.Id)) == Said(warm.Values.GetValueOrDefault(node.Id)),
                $"{what} {node.Name ?? node.Operation}: cold {Said(cold.GetValueOrDefault(node.Id))}, warm {Said(warm.Values.GetValueOrDefault(node.Id))}");
        }

        return warm;
    }

    /// <summary>What a result is, as the maker sees it and as what takes it reads it: its kind, its measures to the bit,
    /// its counts, its error and every warning, in order.</summary>
    public static string Said(Value? value)
    {
        static string R(double x) => x.ToString("R", CultureInfo.InvariantCulture);
        var what = value switch
        {
            null => "none",
            PartValue p => $"part {R(p.Part.Volume)} s{p.Part.Solids().Count} f{p.Part.Faces().Count} e{p.Part.Edges().Count}",
            SketchValue s => $"sketch {R(s.Sketch.Area)} f{s.Sketch.Faces().Count} e{s.Sketch.Edges().Count} on {s.Frame} parts " +
                             string.Join(" ", s.Parts.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}=[{Said(p.Value)}]")),
            ErrorValue e => $"error {e.Code}: {e.Message} | {e.Try} | {e.Detail} | {string.Join("; ", e.Where)}",
            NumberValue n => $"number {R(n.Number)} {n.Dimension}",
            VectorValue v => $"vector {R(v.X)} {R(v.Y)} {R(v.Z)}",
            GroupValue g => "group " + string.Join(" ", g.Named.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}=[{Said(p.Value)}]")) +
                            (g.Shape is null ? "" : $" shape=[{Said(g.Shape)}]"),
            ListValue l => "list " + string.Join(" ", l.Items.Select(i => $"[{Said(i)}]")),
            _ => $"{value.Kind} {value.Summary}",
        };
        return value is null || value.Warnings.Count == 0 ? what
            : what + " warns " + string.Join(" / ", value.Warnings.Select(w => $"{w.Code}: {w.Message} ({w.Try}) at {string.Join("; ", w.Where)} raised at {w.RaisedAt}"));
    }

    private static object? Shape(Value value) => value switch
    {
        PartValue p => p.Part,
        SketchValue s => s.Sketch,
        GroupValue { Shape: { } shape } => Shape(shape),
        _ => value,
    };

    private static string KeptFiles()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "files", GraphFile.Version.ToString(CultureInfo.InvariantCulture));
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("No tests/files folder above the tests.");
    }
}
