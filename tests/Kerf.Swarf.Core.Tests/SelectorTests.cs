using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A selector is an argument that knows its shape (D4 to D7 of docs/format-4.md): its file form, read strictly; what it
/// gives, a selection that carries the shape it was selected of; the four operations that work from the selection alone;
/// a selector with no rule yet, and one that remembers nothing; its steps as data; and the C# written for it.
/// </summary>
public sealed class SelectorTests
{
    private const string Top = ".GroupBy(Axis.Z).Last()";
    private const string Sides = ".GroupBy(Axis.Z)[1]";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<IReadOnlyDictionary<NodeId, Value>> Run(params Node[] nodes) => await new Evaluator().Evaluate(Linked(nodes), Token);

    private static async Task<Value> Last(params Node[] nodes) => (await Run(nodes))[nodes[^1].Id];

    private static readonly Part Plate = new Box(30, 20, 10);

    // ----- The file

    [Fact]
    public void A_selector_survives_the_file_with_every_step_and_what_it_selected()
    {
        var box = Box(30, 20, 10);
        var steps = ".Where(GeomType.Line).ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(ShapeKey.Length)[1]";
        var every = Selecting("select.edges", Ref(box), steps, Expected(Plate, "select.edges", steps)).Named("every");
        var numbered = Selecting("select.faces", Ref(box), ".Numbered(3, 7)", Expected(Plate, "select.faces", ".Numbered(3, 7)")).Named("numbered");
        var top = Expected(Plate, "select.faces", Top)!;
        var framed = Selecting("select.faces", Ref(box), Top, top).Named("framed");
        var unset = Node("op.fillet", ("edges", Select("select.edges", Ref(box), null))).Named("unset");
        var forgotten = Node("op.chamfer", ("edges", Select("select.edges", Ref(box), Top))).Named("forgotten");
        var graph = Linked(box, every, numbered, framed, unset, forgotten);

        var json = GraphFile.Write(graph);
        var read = GraphFile.Read(json);
        Assert.Equal(json, GraphFile.Write(read));
        // What is read is the same selector, by value: its shape, its steps and what it remembers.
        foreach (var (written, back) in graph.Nodes.Zip(read.Nodes))
        {
            Assert.Equal(written.Arguments.OrderBy(a => a.Key, StringComparer.Ordinal), back.Arguments.OrderBy(a => a.Key, StringComparer.Ordinal));
        }

        // Each step as D5's table writes it; an axis as an argument; numbers alone; and neither field ever left out.
        Assert.Matches("\"step\": \"type\",\\s*\"is\": \"line\"", json);
        Assert.Matches("\"step\": \"parallel\",\\s*\"to\": \\{\\s*\"axis\": \"Z\"\\s*\\}", json);
        Assert.Matches("\"step\": \"group\",\\s*\"along\": \\{\\s*\"axis\": \"X\"\\s*\\},\\s*\"take\": \\{\\s*\"number\": -1\\s*\\}", json);
        Assert.Matches("\"step\": \"group\",\\s*\"by\": \"length\",\\s*\"take\": \\{\\s*\"number\": 1\\s*\\}", json);
        Assert.Matches("\"step\": \"numbered\",\\s*\"numbers\": \\[\\s*3,\\s*7\\s*\\]", json);
        Assert.Matches("\"steps\": \"unset\",\\s*\"expect\": \"unset\"", json);
        Assert.Matches("\"steps\": \\[[^\\]]*\\],\\s*\"expect\": \"unset\"", json);
        // One flat face's frame: both directions (#167), by name.
        Assert.NotNull(top.FrameX);
        Assert.Matches("\"frame\": \\{\\s*\"x\": \\[\\s*1,\\s*0,\\s*0\\s*\\],\\s*\"normal\": \\[\\s*0,\\s*0,\\s*1\\s*\\]\\s*\\}", json);
        Assert.DoesNotContain("GroupBy", json, StringComparison.Ordinal); // no text of Kerf's in the file
    }

    private static string File(string nodes) =>
        $$"""{ "format": "swarf", "version": 4, "draft": {{GraphFile.Draft}}, {{FileSettings.Json}} "nodes": [ { "id": "a", "operation": "part.box", "arguments": {} }, {{nodes}} ] }""";

    private static string Fillet(string edges) => $$"""{ "id": "b", "operation": "op.fillet", "arguments": { "edges": {{edges}} } }""";

    private const string Expect = """{ "count": 1, "types": [ "line" ], "shape": { "centre": [ 0, 0, 0 ], "size": [ 30, 20, 10 ], "mean": [ 0, 0, 0 ] }, "elements": [ { "type": "line", "at": [ 0, -10, 5 ], "size": [ 30, 0, 0 ], "measure": 30, "facing": [ [ 0, -1, 0 ], [ 0, 0, 1 ] ] } ] }""";

    public static TheoryData<string, string> Refused => new()
    {
        // Never absent (D6): each of the four fields is required.
        { Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [] }"""), "node 2, argument \"edges\": a selector needs \"expect\", what it selected when it was made, or \"unset\"" },
        { Fillet("""{ "select": "edges", "of": { "node": "a" }, "expect": "unset" }"""), "node 2, argument \"edges\": a selector needs \"steps\": a list of steps, or \"unset\"" },
        { Fillet("""{ "select": "edges", "steps": [], "expect": "unset" }"""), "node 2, argument \"edges\": a selector needs \"of\", the shape it selects of." },
        { Fillet("""{ "select": "vertices", "of": { "node": "a" }, "steps": [], "expect": "unset" }"""), "a selector selects \"edges\" or \"faces\", not \"vertices\"." },
        { Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": "", "expect": "unset" }"""), "a selector's \"steps\" is a list of steps, or \"unset\"" },
        { Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [], "expect": "" }"""), "a selector's \"expect\" is an object (what it selected when made), or \"unset\"." },
        // Nothing unknown is skipped: a field of an earlier draft, a step this Swarf hasn't, a type or a measure.
        { Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [], "expect": "unset", "fingerprint": "" }"""), "node 2, argument \"edges\": unknown field \"fingerprint\"." },
        { Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "twist" } ], "expect": "unset" }"""), "node 2, argument \"edges\", step 1: unknown step \"twist\"." },
        { Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "type", "is": "square" } ], "expect": "unset" }"""), "step 1: \"square\" isn't a geometry type (" },
        { Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "group", "by": "weight", "take": { "number": 0 } } ], "expect": "unset" }"""), "step 1: \"weight\" isn't a measure (" },
        { Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "type", "is": "line", "not": true } ], "expect": "unset" }"""), "step 1: unknown field \"not\"." },
        {
            Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "group", "along": { "axis": "Z" }, "by": "length", "take": { "number": 0 } } ], "expect": "unset" }"""),
            "a group is taken \"along\" an axis or \"by\" a measure: one of them, not both."
        },
        // Picking by number stands alone.
        {
            Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "type", "is": "line" }, { "step": "numbered", "numbers": [ 1 ] } ], "expect": "unset" }"""),
            "node 2, argument \"edges\": a \"numbered\" step stands alone: it is the selector's only step."
        },
        { Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "numbered", "numbers": [] } ], "expect": "unset" }"""), "a \"numbered\" step needs at least one number." },
        // No rule, so nothing was selected to remember.
        { Fillet($$"""{ "select": "edges", "of": { "node": "a" }, "steps": "unset", "expect": {{Expect}} }"""), "its \"expect\" must be \"unset\" too." },
        // A step's axis is an argument in the file: a standard axis written in, or an axis from a node (F7), never a
        // selection within the selector, nor an axis written in that isn't standard.
        {
            Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "parallel", "to": { "select": "edges", "of": { "node": "a" }, "steps": [], "expect": "unset" } } ], "expect": "unset" }"""),
            "node 2, argument \"edges\", step 1, its \"to\": a step's axis is X, Y or Z written in ({\"axis\": \"Z\"}), or an axis from a node ({\"node\": …})."
        },
        // Which group a step takes is an argument, written as one (D5), and checked as one: a plain whole number
        // written in, or something this node can see that gives one.
        {
            Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "group", "along": { "axis": "Z" }, "take": -1 } ], "expect": "unset" }"""),
            "step 1: a group step needs \"take\", which group, written as an argument: {\"number\": -1} is the last."
        },
        {
            Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "group", "along": { "axis": "Z" } } ], "expect": "unset" }"""),
            "step 1: a group step needs \"take\", which group, written as an argument"
        },
        {
            Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "group", "along": { "axis": "Z" }, "take": { "number": 2, "unit": "mm" } } ], "expect": "unset" }"""),
            "step 1, its \"take\": A group's place takes a plain number, not a length (2)."
        },
        {
            Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "group", "along": { "axis": "Z" }, "take": { "number": 1.5 } } ], "expect": "unset" }"""),
            "step 1, its \"take\": a group's place is a whole number (0 is the first, -1 the last)."
        },
        {
            Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "group", "along": { "axis": "Z" }, "take": { "text": "last" } } ], "expect": "unset" }"""),
            "step 1, its \"take\": A group's place takes"
        },
        {
            Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "group", "along": { "axis": "Z" }, "take": { "node": "zz" } } ], "expect": "unset" }"""),
            "step 1, its \"take\": it refers to a node, \"zz\", that isn't in the file."
        },
        {
            Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "group", "along": { "axis": "Z" }, "take": { "node": "b" } } ], "expect": "unset" }"""),
            "step 1, its \"take\": it refers to the node \"b\", which it can't see"
        },
        {
            Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "group", "along": { "axis": "Z" }, "take": { "loop": "a" } } ], "expect": "unset" }"""),
            "step 1, its \"take\": it takes the variable of a loop, \"a\", but that node isn't a loop."
        },
        {
            Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "group", "along": { "axis": "Z" }, "take": { "input": "n" } } ], "expect": "unset" }"""),
            "step 1, its \"take\": it takes a function's input, \"n\", and it isn't in a function."
        },
        // A selector selects of a reference, never of a value written in; and what it remembers is whole.
        { Fillet("""{ "select": "edges", "of": { "number": 1 }, "steps": [], "expect": "unset" }"""), "the selector's shape: a selector selects of another node's result, by reference" },
        { Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [], "expect": { "count": 0, "types": [ "line" ], "shape": { "centre": [ 0, 0, 0 ], "size": [ 30, 20, 10 ], "mean": [ 0, 0, 0 ] }, "elements": [] } }"""), "its count must be 1 or more" },
        { Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [], "expect": { "count": 1, "types": [ "Line" ], "shape": { "centre": [ 0, 0, 0 ], "size": [ 30, 20, 10 ], "mean": [ 0, 0, 0 ] }, "elements": [ { "type": "line", "at": [ 0, -10, 5 ], "size": [ 30, 0, 0 ], "measure": 30, "facing": [ [ 0, -1, 0 ], [ 0, 0, 1 ] ] } ] } }"""), "its types are geometry types (" },
        { Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [], "expect": { "count": 1, "types": [ "line" ], "shape": { "centre": [ 0, 0 ], "size": [ 30, 20, 10 ] }, "elements": [ { "type": "line", "at": [ 0, -10, 5 ], "size": [ 30, 0, 0 ], "measure": 30, "facing": [ [ 0, -1, 0 ], [ 0, 0, 1 ] ] } ] } }"""), "\"centre\" is three numbers, [x, y, z]." },
        { Fillet("""{ "select": "edges", "of": { "node": "a" }, "steps": [], "expect": { "count": 1, "types": [ "line" ], "shape": { "centre": [ 0, 0, 0 ], "size": [ 30, 20, 10 ], "mean": [ 0, 0, 0 ] }, "elements": [ { "type": "line", "at": [ 0, -10, 5 ], "size": [ 30, 0, 0 ], "measure": 30, "facing": [ [ 0, -1, 0 ], [ 0, 0, 1 ] ] } ], "frame": [ 1, 0, 0 ] } }"""), "\"frame\" must be an object, with the frame's x and normal." },
        // The one form: an inline call of a selector node's operation, as earlier drafts wrote one, is refused.
        {
            Fillet("""{ "call": "select.edges", "arguments": { "select": { "select": "edges", "of": { "node": "a" }, "steps": [], "expect": "unset" } } }"""),
            "node 2, argument \"edges\": a selector is written as a selector ({\"select\": …, \"of\": …, \"steps\": …, \"expect\": …}), not as a call of select.edges."
        },
        // An Edges node is a named selector: it holds one, not a reference to something else.
        { """{ "id": "b", "operation": "select.edges", "arguments": { "select": { "node": "a" } } }""", "node 2, argument \"select\": Edges holds a selector ({\"select\": …}), and this isn't one." },
        // And a selector goes only where edges or faces go (or a plane or an axis one stands for).
        {
            """{ "id": "b", "operation": "part.box", "arguments": { "length": { "select": "edges", "of": { "node": "a" }, "steps": [], "expect": "unset" } } }""",
            "node 2, argument \"length\": Length takes a number, not a selector of edges."
        },
        {
            Fillet("""{ "select": "faces", "of": { "node": "a" }, "steps": [], "expect": "unset" }"""),
            "node 2, argument \"edges\": Edges takes edges, not a selector of faces."
        },
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public void A_selector_the_app_and_the_tools_could_not_have_made_is_refused_saying_where(string nodes, string expected)
    {
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read(File(nodes)));
        Assert.Contains(expected, e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_selector_where_a_plane_or_an_axis_goes_is_read_as_the_face_or_edge_that_stands_for_it()
    {
        var graph = GraphFile.Read(File(
            """{ "id": "b", "operation": "op.mirror", "arguments": { "shape": { "node": "a" }, "plane": { "select": "faces", "of": { "node": "a" }, "steps": [ { "step": "group", "along": { "axis": "X" }, "take": { "number": -1 } } ], "expect": "unset" } } }, """ +
            """{ "id": "c", "operation": "op.rotate", "arguments": { "shape": { "node": "a" }, "axis": { "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "numbered", "numbers": [ 0 ] } ], "expect": "unset" } } }"""));
        Assert.Equal(Select("select.faces", new NodeReference(new NodeId("a")), ".GroupBy(Axis.X).Last()"), graph.Nodes[1].Arguments["plane"]);
        Assert.Equal(Select("select.edges", new NodeReference(new NodeId("a")), ".Numbered(0)"), graph.Nodes[2].Arguments["axis"]);
    }

    [Fact]
    public void A_graph_holding_a_selector_in_a_form_the_reader_refuses_is_never_written()
    {
        // Saving checks as reading does. A selector built in code with a step's axis a selection within the selector,
        // which no edit makes, isn't saved as a file that then won't open.
        var box = Box(30, 20, 10);
        var odd = new Selector(Selects.Edges, Ref(box), SelectorSteps.Of([new ParallelStep(Select("select.edges", Ref(box), ""))]), null);
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Write(Linked(box, Node("op.fillet", ("edges", odd)))));
        Assert.Contains("a step's axis is X, Y or Z written in", e.Message);
    }

    // ----- What a selector gives

    [Fact]
    public async Task A_selection_carries_the_shape_it_was_selected_of()
    {
        var box = Box(30, 20, 10);
        var edges = Selecting("select.edges", Up, Top);
        var faces = Selecting("select.faces", Ref(box), Top);
        var results = await Run(box, edges, faces);
        var solid = Assert.IsType<PartValue>(results[box.Id]).Part;
        var selectedEdges = Assert.IsType<EdgesValue>(results[edges.Id]);
        var selectedFaces = Assert.IsType<FacesValue>(results[faces.Id]);
        Assert.Same(solid, selectedEdges.Of);
        Assert.Same(solid, selectedFaces.Of);
        Assert.Equal((4, 1), (selectedEdges.Count, selectedFaces.Count));
        // And what it is now, as a selector would remember it.
        Assert.Equal(Expected(Plate, "select.edges", Top), selectedEdges.Now);
        Assert.False(selectedEdges.NoRule);
    }

    [Fact]
    public async Task A_selector_of_a_group_selects_of_the_groups_shape()
    {
        var group = Node("value.group").WithBlocks(Block.Of("nodes", Box(30, 20, 10))).Named("part");
        var edges = Assert.IsType<EdgesValue>(await Last(group, Selecting("select.edges", Up, "")));
        Assert.Equal(12, edges.Count);
        Assert.IsType<Part>(edges.Of, exactMatch: false);
    }

    public static TheoryData<string, string, string, string> TheFour => new()
    {
        { "op.fillet", "edges", "select.edges", Top },
        { "op.chamfer", "edges", "select.edges", Top },
        { "op.shell", "openings", "select.faces", Top },
        { "op.draft", "faces", "select.faces", Sides },
    };

    [Theory]
    [MemberData(nameof(TheFour))]
    public async Task Fillet_Chamfer_Shell_and_Draft_work_on_the_solid_their_selection_is_of_and_take_no_shape(string operation, string parameter, string selector, string steps)
    {
        Assert.Null(Registry.Default.Find(operation)!.Parameter("shape"));
        var box = Box(30, 20, 10);
        // The selector's shape named from two nodes further down: the selection alone says which solid.
        var other = Box(5, 5, 5);
        var node = Node(operation, (parameter, Select(selector, Ref(box), steps, Expected(Plate, selector, steps))));
        var value = Assert.IsType<PartValue>(await Last(box, other, node));
        Assert.True(value.Part.IsValid);
        Assert.NotEqual(Plate.Volume, value.Part.Volume, 3);
        Assert.InRange(value.Part.Volume, 500, 7000); // the plate reshaped, not the small box
        Assert.Empty(value.Warnings);
    }

    [Theory]
    [MemberData(nameof(TheFour))]
    public async Task With_no_rule_yet_each_of_the_four_gives_its_shape_unchanged_and_says_so_and_what_follows_still_works(
        string operation, string parameter, string selector, string steps)
    {
        _ = steps;
        var box = Box(30, 20, 10);
        var node = Node(operation, (parameter, Select(selector, Up, null)));
        var moved = Node("op.move", ("shape", Up), ("by", Vector(5, 0, 0)));
        var results = await Run(box, node, moved);

        // The solid itself, not a copy: so nothing below is worked out again when edges are picked elsewhere.
        var unchanged = Assert.IsType<PartValue>(results[node.Id]);
        Assert.Same(Assert.IsType<PartValue>(results[box.Id]).Part, unchanged.Part);
        var warning = Assert.Single(unchanged.Warnings);
        Assert.Equal(BuiltIn.NothingChosen, warning.Code);
        var what = selector == "select.edges" ? "edges" : "faces";
        Assert.StartsWith($"No {what} chosen yet: nothing is ", warning.Message);
        Assert.Equal("Pick them in the view, or choose a rule.", warning.Try);

        Assert.Equal(6000, Assert.IsType<PartValue>(results[moved.Id]).Part.Volume, 6);
    }

    [Fact]
    public async Task A_fillet_with_no_rule_says_nothing_is_rounded()
    {
        var value = await Last(Box(30, 20, 10), Node("op.fillet", ("edges", Select("select.edges", Up, null))));
        Assert.Equal("No edges chosen yet: nothing is rounded.", Assert.Single(value.Warnings).Message);
    }

    [Fact]
    public async Task Anywhere_else_a_selector_with_no_rule_is_a_missing_input()
    {
        var box = Box(30, 20, 10);
        var extrude = Node("op.extrude", ("profile", Select("select.faces", Ref(box), null)), ("distance", Mm(4)));
        var edges = Selecting("select.edges", Ref(box), null);
        var mirror = Node("op.mirror", ("shape", Ref(box)), ("plane", Select("select.faces", Ref(box), null)));
        var turned = Node("op.rotate", ("shape", Ref(box)), ("axis", Select("select.edges", Ref(box), null)));
        var results = await Run(box, extrude, edges, mirror, turned);

        static void Missing(Value value, string message)
        {
            var error = Assert.IsType<ErrorValue>(value);
            Assert.Equal("swarf.missing-argument", error.Code);
            Assert.Equal(message, error.Message);
            Assert.Equal("Pick them in the view, or choose a rule for the selector.", error.Try);
        }

        Missing(results[extrude.Id], "Extrude needs Profile: no faces are chosen yet.");
        Missing(results[edges.Id], "Edges needs Selector: no edges are chosen yet.");
        Missing(results[mirror.Id], "Mirror needs Plane: no faces are chosen yet.");
        Missing(results[turned.Id], "Rotate needs Axis: no edges are chosen yet.");
    }

    [Fact]
    public async Task A_selector_that_remembers_nothing_warns_until_it_does()
    {
        var box = Box(30, 20, 10);
        var forgotten = Selecting("select.edges", Ref(box), Top);
        var remembered = Selecting("select.edges", Ref(box), Top, Expected(Plate, "select.edges", Top));
        var inline = Node("op.fillet", ("edges", Select("select.edges", Ref(box), Top)), ("radius", Mm(2)));
        var results = await Run(box, forgotten, remembered, inline);

        var warning = Assert.Single(results[forgotten.Id].Warnings);
        Assert.Equal(BuiltIn.NotRemembered, warning.Code);
        Assert.Equal("What these edges were when the selector was made isn't recorded, so it can't warn if they change.", warning.Message);
        Assert.Empty(results[remembered.Id].Warnings);
        // Written into a node, it is that node's warning, saying which input.
        var onNode = Assert.Single(Assert.IsType<PartValue>(results[inline.Id]).Warnings);
        Assert.Equal(BuiltIn.NotRemembered, onNode.Code);
        Assert.StartsWith("Edges: What these edges were", onNode.Message);
    }

    [Fact]
    public async Task A_face_whose_frame_is_not_the_one_remembered_warns_on_its_node()
    {
        // The frame's two directions travel in "expect" (#167's fx and fn): a top face remembered as facing down has
        // flipped over, and one remembered with another X has turned in its plane.
        var top = Expected(Plate, "select.faces", Top)!;
        Assert.Equal([1, 0, 0], top.FrameX!);
        Assert.Equal([0, 0, 1], top.FrameNormal!);
        var box = Box(30, 20, 10);
        var same = Selecting("select.faces", Ref(box), Top, top);
        var flipped = Selecting("select.faces", Ref(box), Top, top with { FrameNormal = [0, 0, -1] });
        var turned = Selecting("select.faces", Ref(box), Top, top with { FrameX = [0, 1, 0] });
        var results = await Run(box, same, flipped, turned);

        Assert.Empty(results[same.Id].Warnings);
        var over = Assert.Single(results[flipped.Id].Warnings);
        Assert.Equal(BuiltIn.SelectionChanged, over.Code);
        Assert.Contains("faces another way, its normal turned by 180°", over.Message);
        var round = Assert.Single(results[turned.Id].Warnings);
        Assert.Equal(BuiltIn.SelectionChanged, round.Code);
        Assert.Contains("frame has turned by 90° in its plane", round.Message);
    }

    [Fact]
    public async Task A_selector_whose_shape_was_deleted_says_what_it_needs_and_what_went()
    {
        var gone = new Selector(Selects.Edges, new Missing("holes", "holes"), SelectorSteps.Parse(Top), null);
        var results = await Run(Node("select.edges", ("select", gone)), Node("op.fillet", ("edges", gone)));
        foreach (var value in results.Values)
        {
            var error = Assert.IsType<ErrorValue>(value);
            Assert.Equal(Evaluator.MissingInputCode, error.Code);
            Assert.Equal("The selector's shape needs a solid or a sketch: holes was deleted.", error.Message);
        }
    }

    [Fact]
    public async Task A_selector_whose_shape_failed_did_not_run_and_names_the_failure()
    {
        var box = Box(30, 20, 10);
        var failed = Node("op.fillet", ("edges", TopOf("select.edges", Up)), ("radius", Mm(50))).Named("rounded");
        var edges = Selecting("select.edges", Up, Top);
        var chamfer = Node("op.chamfer", ("edges", Select("select.edges", Ref(failed), Top)));
        var results = await Run(box, failed, edges, chamfer);
        foreach (var node in new[] { edges, chamfer })
        {
            var waiting = Assert.IsType<ErrorValue>(results[node.Id]);
            Assert.True(waiting.IsNotRun);
            Assert.Equal("Not run: \"rounded\" failed.", waiting.Message);
            Assert.Equal(failed.Id, waiting.Cause);
        }
    }

    [Fact]
    public async Task A_selector_of_something_that_is_not_a_shape_says_so()
    {
        var number = Node("value.number", ("value", Mm(3)));
        var error = Assert.IsType<ErrorValue>(await Last(number, Selecting("select.edges", Up, "")));
        Assert.Equal("swarf.wrong-argument", error.Code);
        Assert.Equal("The edges are selected of a solid or a sketch, not a number.", error.Message);
    }

    [Fact]
    public async Task A_fillet_of_a_sketchs_edges_is_an_error_naming_what_it_was_given()
    {
        // The selection knows its shape, and a fillet reshapes a solid: a sketch's edges are refused, never read as
        // some solid's.
        var sketch = Rect(20, 10);
        var edges = Selecting("select.edges", Up, "");
        Assert.Equal(4, Assert.IsType<EdgesValue>(await Last(sketch, edges)).Count);
        var error = Assert.IsType<ErrorValue>(await Last(sketch, Node("op.fillet", ("edges", Select("select.edges", Up, "")))));
        Assert.Equal("swarf.wrong-argument", error.Code);
        Assert.Equal("A fillet rounds a solid's edges, and these are a sketch's.", error.Message);
    }

    [Fact]
    public async Task Remembering_a_selection_anew_works_nothing_out_again()
    {
        // What a selector remembers isn't part of what it selects: filling it in (as the app does, from the graph's own evaluation) or
        // remembering it again must not make a new selection, or the fillet below would be made again for nothing.
        var box = Box(30, 20, 10);
        var fillet = Node("op.fillet", ("edges", Select("select.edges", Ref(box), Top)), ("radius", Mm(2)));
        var named = Selecting("select.edges", Ref(box), ".ParallelTo(Axis.Z)");
        var chamfer = Node("op.chamfer", ("edges", Ref(named)), ("length", Mm(1)));
        var evaluator = new Evaluator();
        var before = await evaluator.Evaluate(Linked(box, fillet, named, chamfer), Token);
        var computed = evaluator.Computations;
        Assert.Equal(BuiltIn.NotRemembered, Assert.Single(before[fillet.Id].Warnings).Code);

        var remembering = fillet.WithArgument("edges", Select("select.edges", Ref(box), Top, Expected(Plate, "select.edges", Top)));
        var namedRemembering = named.WithArgument("select", Select("select.edges", Ref(box), ".ParallelTo(Axis.Z)", Expected(Plate, "select.edges", ".ParallelTo(Axis.Z)")));
        var after = await evaluator.Evaluate(Linked(box, remembering, namedRemembering, chamfer), Token);
        Assert.Equal(computed, evaluator.Computations);
        Assert.Same(Assert.IsType<PartValue>(before[fillet.Id]).Part, Assert.IsType<PartValue>(after[fillet.Id]).Part);
        Assert.Same(Assert.IsType<PartValue>(before[chamfer.Id]).Part, Assert.IsType<PartValue>(after[chamfer.Id]).Part);
        Assert.Empty(after[fillet.Id].Warnings);
        Assert.Empty(after[named.Id].Warnings);

        // And one remembered wrongly warns at once, from the same selection.
        var wrong = named.WithArgument("select", Select("select.edges", Ref(box), ".ParallelTo(Axis.Z)", Expected(Plate, "select.edges", "")));
        var changed = await evaluator.Evaluate(Linked(box, remembering, wrong, chamfer), Token);
        Assert.Equal(computed, evaluator.Computations);
        Assert.Equal(BuiltIn.SelectionChanged, Assert.Single(changed[named.Id].Warnings).Code);
    }

    // ----- Steps, as data and as the tools' text

    [Theory]
    [InlineData("")]
    [InlineData(".Where(GeomType.Line)")]
    [InlineData(".Where(GeomType.BSpline)")]
    [InlineData(".ParallelTo(Axis.X)")]
    [InlineData(".GroupBy(Axis.Y).First()")]
    [InlineData(".GroupBy(Axis.Z).Last()")]
    [InlineData(".GroupBy(Axis.Z)[2]")]
    [InlineData(".GroupBy(Axis.Z)[^2]")]
    [InlineData(".GroupBy(ShapeKey.Length).First()")]
    [InlineData(".GroupBy(ShapeKey.Area)[3]")]
    [InlineData(".GroupBy(ShapeKey.Radius)[^3]")]
    [InlineData(".Where(GeomType.Plane).ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(ShapeKey.Area).First()")]
    [InlineData(".Numbered(0)")]
    [InlineData(".Numbered(3, 7, 11)")]
    public void Steps_text_reads_back_exactly_as_it_is_written(string text)
    {
        var steps = SelectorSteps.Parse(text);
        Assert.Equal(text, steps.ToString());
        Assert.Equal(steps, SelectorSteps.Parse(steps.ToString()));
    }

    [Theory]
    [InlineData(".Where(GeomType.Square)", "\"Square\" isn't a geometry type Kerf knows")]
    [InlineData(".Where(GeomType.3)", "\"3\" isn't a geometry type Kerf knows")]
    [InlineData(".GroupBy(ShapeKey.Weight).Last()", "\"Weight\" isn't a measure Kerf knows")]
    [InlineData(".ParallelTo(Axis.W)", "Can't read the selector from \".ParallelTo(Axis.W)\"")]
    [InlineData(".Where(GeomType.Line).Twist()", "Can't read the selector from \".Twist()\"")]
    [InlineData(".GroupBy(Axis.Z)", "Can't read the selector from \".GroupBy(Axis.Z)\"")]
    [InlineData(".GroupBy(Axis.Z)[^0]", "[^0] is past the last group")]
    [InlineData("GroupBy(Axis.Z).Last()", "Can't read the selector from \"GroupBy(Axis.Z).Last()\"")]
    [InlineData(".Numbered()", "Can't read the selector from \".Numbered()\"")]
    [InlineData(".Numbered(1).Where(GeomType.Line)", "Numbered(…) must be the selector's only step.")]
    public void Steps_text_that_names_what_doesnt_exist_or_cant_be_read_says_what_and_where(string text, string expected)
    {
        var e = Assert.Throws<SelectorException>(() => SelectorSteps.Parse(text));
        Assert.Contains(expected, e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Steps_and_selectors_are_equal_by_value()
    {
        Assert.Equal(new TypeStep(GeometryKind.Line), new TypeStep(GeometryKind.Line));
        Assert.Equal(new ParallelStep(SelectorStep.Axis("Z")), new ParallelStep(SelectorStep.Axis("Z")));
        Assert.NotEqual(new ParallelStep(SelectorStep.Axis("Z")), new ParallelStep(SelectorStep.Axis("X")));
        Assert.Equal(GroupStep.AlongAxis(SelectorStep.Axis("Z"), -1), GroupStep.AlongAxis(SelectorStep.Axis("Z"), -1));
        Assert.NotEqual(GroupStep.AlongAxis(SelectorStep.Axis("Z"), -1), GroupStep.AlongAxis(SelectorStep.Axis("Z"), 0));
        Assert.Equal(GroupStep.ByMeasure(ShapeKey.Length, 0), GroupStep.ByMeasure(ShapeKey.Length, 0));
        Assert.NotEqual<SelectorStep>(GroupStep.ByMeasure(ShapeKey.Length, 0), GroupStep.AlongAxis(SelectorStep.Axis("Z"), 0));
        Assert.Equal(SelectorSteps.Parse(Top), SelectorSteps.Of([GroupStep.AlongAxis(SelectorStep.Axis("Z"), -1)]));
        Assert.NotEqual(SelectorSteps.All, SelectorSteps.Numbered([0]));
        Assert.Equal(SelectorSteps.Numbered([7, 3, 3]), SelectorSteps.Numbered([3, 7]));

        // So a selector is the same argument when it says the same thing, which is how an edit that changes nothing is told.
        var of = new NodeReference(new NodeId("a"));
        var expect = Expected(Plate, "select.edges", Top);
        Assert.Equal(Select("select.edges", of, Top, expect), Select("select.edges", of, Top, Expected(Plate, "select.edges", Top)));
        Assert.NotEqual(Select("select.edges", of, Top, expect), Select("select.edges", of, Top));
        Assert.NotEqual(Select("select.edges", of, Top), Select("select.edges", of, null)); // no steps is not no rule
        Assert.NotEqual(Select("select.edges", of, Top), Select("select.faces", of, Top));
    }

    [Fact]
    public void Kerfs_suggested_steps_become_Swarfs_own_and_one_Swarf_cant_write_is_passed_over()
    {
        var kerf = new Kerf.Modeling.Selector.Stage[]
        {
            new Kerf.Modeling.Selector.OfGeometryKind(GeometryKind.Line), new Kerf.Modeling.Selector.ParallelTo(Axis3D.ZAxis),
            new Kerf.Modeling.Selector.GroupByAxis(Axis3D.XAxis, -1), new Kerf.Modeling.Selector.GroupByKey(ShapeKey.Length, 1),
        };
        Assert.Equal(SelectorSteps.Parse(".Where(GeomType.Line).ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(ShapeKey.Length)[1]"), SelectorSteps.From(kerf));
        // An axis that isn't X, Y or Z through the origin has no key to be stored by.
        Assert.Null(SelectorSteps.From([new Kerf.Modeling.Selector.ParallelTo(Axis3D.Through(new Point3D(0, 0, 0), new Vector3D(1, 1, 0)))]));
    }

    [Fact]
    public void The_keys_of_types_and_measures_are_lower_case_and_read_back()
    {
        foreach (var type in Enum.GetValues<GeometryKind>())
        {
            Assert.Equal(type, SelectorKeys.Type(SelectorKeys.Of(type)));
            Assert.Equal(SelectorKeys.Of(type), SelectorKeys.Of(type).ToLowerInvariant());
        }

        foreach (var measure in Enum.GetValues<ShapeKey>())
        {
            Assert.Equal(measure, SelectorKeys.Measure(SelectorKeys.Of(measure)));
        }

        Assert.Null(SelectorKeys.Type("Line")); // by key, exactly
    }

    // ----- The C# export (C9, D4)

    [Fact]
    public void Kerfs_call_is_written_as_before_where_the_selection_can_be_followed_to_its_shape()
    {
        var box = Box(30, 20, 10).Named("plate");
        var inline = Node("op.fillet", ("edges", Select("select.edges", Ref(box), ".ParallelTo(Axis.Z)")), ("radius", Mm(2))).Named("rounded");
        var top = Selecting("select.faces", Ref(inline), Top).Named("top");
        var shell = Node("op.shell", ("openings", Ref(top)), ("thickness", Mm(1))).Named("hollow");
        var sides = Selecting("select.faces", Ref(shell), ".Numbered(1, 2)").Named("sides");
        var draft = Node("op.draft", ("faces", Ref(sides)), ("angle", Deg(2))).Named("drafted");
        var chamfer = Node("op.chamfer", ("edges", Select("select.edges", Ref(draft), ".GroupBy(Axis.Z).First()")), ("length", Mm(0.5))).Named("eased");
        var code = CSharpExport.Export(Linked(box, inline, top, shell, sides, draft, chamfer));

        // Each selection here remembers nothing, so it warns as it runs, as Swarf does (C9): Kerf's call, as before, inside that.
        Assert.Contains("Part rounded = Losses.Said(plate, Instance.NothingRemembered(plate.Edges().ParallelTo(Axis3D.ZAxis), \"edges\"), Warned.Kept(Fillet(plate, Instance.NothingRemembered(plate.Edges().ParallelTo(Axis3D.ZAxis), \"edges\"), 2.0)).Value);", code);
        Assert.Contains("ShapeList<Face> top = Instance.NothingRemembered(rounded.Faces().GroupBy(Axis3D.ZAxis).Last(), \"faces\");", code);
        Assert.Contains("Part hollow = Warned.Kept(Offset(rounded, -1.0, new ModelOffsetOptions { Openings = [.. top] })).Value;", code);
        Assert.Contains("ShapeList<Face> sides = Instance.NothingRemembered(hollow.Faces().Where((_, i) => i is 1 or 2).ToShapeList(), \"faces\");", code);
        Assert.Contains("Part drafted = Checks.Draft(hollow, sides, Frame3D.XY, 2.0);", code);
        Assert.Contains("Part eased = Losses.Said(drafted, Instance.NothingRemembered(drafted.Edges().GroupBy(Axis3D.ZAxis).First(), \"edges\"), Warned.Kept(Chamfer(drafted, Instance.NothingRemembered(drafted.Edges().GroupBy(Axis3D.ZAxis).First(), \"edges\"), 0.5)).Value);", code);
        Assert.DoesNotContain("Items", code, StringComparison.Ordinal); // nothing needed carrying
    }

    public static TheoryData<string> Carried => new() { "into a function", "out of a function", "out of a function written later", "in a list", "in a group", "from an if's branch", "through a loop" };

    private static Graph Carrying(string name)
    {
        var box = Box(30, 20, 10).Named("plate");
        switch (name)
        {
            case "into a function":
            {
                // The function rounds whatever edges it is given: they arrive with their solid.
                var round = Node("op.fillet", ("edges", new Input("edges")), ("radius", new Input("radius")));
                var function = new Function("fn.round", "Round",
                    SchematiqList.Create(new FunctionInput("edges", ValueKind.Edges), new FunctionInput("radius", ValueKind.Number, Dimension.Length)), Body(round));
                var call = Graphs.Node.Create("fn.round", 1, ("edges", Select("select.edges", Ref(box), Top)), ("radius", Mm(2)));
                return Linked(box, call) with { Functions = SchematiqList.Create(function) };
            }

            case "out of a function":
            case "out of a function written later":
            {
                // The function chooses the edges; the graph rounds them, and so needs to know whose they are.
                var tops = Selecting("select.edges", new Input("shape"), Top);
                var function = new Function("fn.tops", "Tops", SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)), Body(tops));
                var chosen = Graphs.Node.Create("fn.tops", 1, ("shape", Ref(box))).Named("chosen");
                var fillet = Node("op.fillet", ("edges", Ref(chosen)), ("radius", Mm(2)));
                if (name == "out of a function")
                {
                    return Linked(box, chosen, fillet) with { Functions = SchematiqList.Create(function) };
                }

                // Called from a function written before it, where the exporter hasn't yet seen what it gives.
                var inner = Graphs.Node.Create("fn.tops", 1, ("shape", new Input("shape")));
                var rounding = Node("op.fillet", ("edges", Ref(inner)), ("radius", Mm(2)));
                var first = new Function("fn.rounded", "Rounded", SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)), Body(inner, rounding));
                return Linked(box, Graphs.Node.Create("fn.rounded", 1, ("shape", Ref(box)))) with { Functions = SchematiqList.Create(first, function) };
            }

            case "in a list":
            {
                var other = Box(10, 10, 10).Named("block");
                var list = Node("value.list").Named("picks").WithBlocks(Block.Of("items",
                    Selecting("select.edges", Ref(other), Top), Selecting("select.edges", Ref(box), Top)));
                var path = new PathReference(Ref(list), SchematiqList.Create<PathStep>(new IndexStep(1)));
                return Linked(box, other, list, Node("op.fillet", ("edges", path), ("radius", Mm(2))));
            }

            case "in a group":
            {
                var group = Node("value.group").Named("design").WithBlocks(Block.Of("nodes", Selecting("select.faces", Ref(box), Top).Named("lid")));
                var path = new PathReference(Ref(group), SchematiqList.Create<PathStep>(new NameStep("lid")));
                return Linked(box, group, Node("op.shell", ("openings", path), ("thickness", Mm(2))));
            }

            case "from an if's branch":
            {
                // Each branch selects of a different solid: only the selection itself can say which.
                var other = Box(10, 10, 10).Named("block");
                var test = Node("flow.if", ("condition", new Literal(new BooleanValue(false))))
                    .WithBlocks(Block.Of("then", Selecting("select.edges", Ref(other), Top)), Block.Of("else", Selecting("select.edges", Ref(box), Top)));
                return Linked(box, other, test, Node("op.chamfer", ("edges", Up), ("length", Mm(2))));
            }

            case "through a loop":
            {
                // A loop whose running result is a selection: each pass selects the top edges of a taller box.
                var start = Selecting("select.edges", Ref(box), Top).Named("start");
                var loop = Node("flow.repeat", ("count", Plain(2)), ("from", Ref(start)));
                var taller = Node("op.extrude", ("profile", Select("select.faces", Ref(box), Top)), ("distance", Mm(5)), ("result", Choice("join")), ("target", Ref(box)));
                var edges = Selecting("select.edges", Up, Top);
                loop = loop.WithBlocks(Block.Of("body", taller, edges));
                return Linked(box, start, loop, Node("op.fillet", ("edges", Ref(loop)), ("radius", Mm(2))));
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(name));
        }
    }

    [Theory]
    [MemberData(nameof(Carried))]
    public async Task A_selection_that_arrives_some_other_way_is_carried_with_its_shape_and_the_code_gives_the_graphs_result(string name)
    {
        var graph = Carrying(name);
        var expected = Assert.IsType<PartValue>((await new Evaluator().Evaluate(graph, Token))[graph.Nodes[^1].Id]);
        var code = CSharpExport.Export(graph);
        object actual;
        try
        {
            actual = ExportTests.Run(code);
        }
        catch (Exception e) when (e is not Xunit.Sdk.XunitException)
        {
            throw new Xunit.Sdk.XunitException($"{name}: the exported code threw {e}\n{code}");
        }

        var part = Assert.IsType<Part>(actual, exactMatch: false);
        Assert.True(Math.Abs(expected.Part.Volume - part.Volume) < 1e-6 * Math.Max(1, expected.Part.Volume), $"{name}: {expected.Part.Volume} vs {part.Volume}\n{code}");
        Assert.Equal(expected.Part.Faces().Count, part.Faces().Count);
        Assert.Contains("(ModelShape Of, ShapeList<", code); // carried as the tuple D4 names
    }

    [Fact]
    public void A_carried_selection_is_the_tuple_of_its_shape_and_its_items()
    {
        var code = CSharpExport.Export(Carrying("into a function"));
        Assert.Contains("public static Part Round((ModelShape Of, ShapeList<Edge> Items) edges, double radius)", code);
        Assert.Contains("Warned.Kept(Fillet((Part)edges.Of, edges.Items, Checks.Number(radius, \"Radius\", moreThan: 0, unit: \" mm\"))).Value", code);
        Assert.Contains("Round(((ModelShape)plate, Instance.NothingRemembered(plate.Edges().GroupBy(Axis3D.ZAxis).Last(), \"edges\")), 2.0)", code);

        var returned = CSharpExport.Export(Carrying("out of a function"));
        Assert.Contains("public static (ModelShape Of, ShapeList<Edge> Items) Tops(Part shape)", returned);
        // Tops' body selects, so its call runs as its own instance (C14), where that selection is checked.
        Assert.Matches(@"\(ModelShape Of, ShapeList<Edge> Items\) chosen = Instance\.Call\(""\w+"", ""chosen"", \(\) => Tops\(plate\)\);", returned);
        Assert.Contains("Warned.Kept(Fillet((Part)chosen.Of, chosen.Items, 2.0)).Value", returned);
    }

    [Fact]
    public async Task A_fillet_with_no_rule_exports_its_shape_unchanged_as_the_graph_gives_it()
    {
        var box = Box(30, 20, 10).Named("plate");
        var fillet = Node("op.fillet", ("edges", Select("select.edges", Ref(box), null)), ("radius", Mm(2))).Named("rounded");
        var graph = Linked(box, fillet, Node("op.move", ("shape", Up), ("by", Vector(1, 0, 0))));
        var code = CSharpExport.Export(graph);
        Assert.Contains("Part rounded = plate;", code);
        Assert.Contains("// No edges chosen yet: nothing is rounded.", code); // the node's warning, kept in the code
        var expected = Assert.IsType<PartValue>((await new Evaluator().Evaluate(graph, Token))[graph.Nodes[^1].Id]);
        Assert.Equal(expected.Part.Volume, Assert.IsType<Part>(ExportTests.Run(code), exactMatch: false).Volume, 9);

        // Anywhere else nothing was chosen for an input that needs something, in the code as in the graph.
        var extrude = Node("op.extrude", ("profile", Select("select.faces", Ref(box), null)), ("distance", Mm(4)));
        var e = Assert.Throws<ExportException>(() => CSharpExport.Export(Linked(box, extrude)));
        Assert.Contains("no faces are chosen yet", e.Message);
    }

    [Fact]
    public void A_selector_whose_shape_was_deleted_cant_be_exported_and_says_why()
    {
        var gone = new Selector(Selects.Edges, new Missing("plate", "plate"), SelectorSteps.Parse(Top), null);
        var e = Assert.Throws<ExportException>(() => CSharpExport.Export(Graph.Of(Node("op.fillet", ("edges", gone)))));
        Assert.Contains("plate was deleted", e.Message);
    }
}
