using System.Diagnostics;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The made-by step (D5 of docs/format-4.md; F14): of the edges or faces so far, those the named node's operation made,
/// by Kerf's record of it. Hand-worked cases: what a boss extruded onto a plate made, a fillet's faces, a hole's wall and
/// rim, a cut's new faces, a pattern's; what it gives once a later step has worked on them; the rule surviving a change
/// that breaks a rule of position; every error; the file, the text and the export; and the rule finder's suggestion.
/// </summary>
public sealed class MadeByTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // With Swarf's screw table, as a new document has it, for the holes.
    private static async Task<IReadOnlyDictionary<NodeId, Value>> Run(Graph graph) =>
        await new Evaluator().Evaluate(graph.Tables.Count > 0 ? graph : graph with { Tables = Schematiq.Collections.SchematiqList.ToSchematiqList(TableLibrary.Swarf.Shipped) }, Token);

    private static async Task<Value> Last(Graph graph) => (await Run(graph))[graph.Nodes[^1].Id];

    // A 60 × 40 plate, centred on the origin, so its top is at half its height.
    private static Node Plate(double height = 10) => Box(60, 40, height).Named("plate");

    // A 20 × 10 rectangle drawn on the plate's top, extruded 8 mm and joined to the plate: a boss.
    private static (Node Sketch, Node Boss) Boss(Node plate)
    {
        var sketch = Rect(20, 10).WithArgument("plane", TopOf("select.faces", Ref(plate))).Named("outline");
        var boss = Node("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(8)), ("result", Choice("join")), ("target", Ref(plate))).Named("boss");
        return (sketch, boss);
    }

    // A selector of a node's edges or faces made by a node, then any steps after it; its own reference objects.
    private static Selector MadeBy(Selects selects, Node of, Node maker, string after = "") =>
        new(selects, Ref(of), SelectorSteps.Of([new MadeByStep(Ref(maker)), .. SelectorSteps.Parse(after).Steps]), null);

    private static Node Selecting(Selector selector) => Node(selector.Selects == Selects.Edges ? "select.edges" : "select.faces", ("select", selector));

    private static async Task<SelectionValue> Selected(params Node[] nodes)
    {
        var value = await Last(Graph.Of(nodes));
        return value as SelectionValue ?? throw new Xunit.Sdk.XunitException($"Expected a selection, got {value}.");
    }

    private static async Task<ErrorValue> Failed(params Node[] nodes)
    {
        var value = await Last(Graph.Of(nodes));
        return value as ErrorValue ?? throw new Xunit.Sdk.XunitException($"Expected an error, got {value}.");
    }

    private static IEnumerable<Shape> Of(SelectionValue selection) => selection is FacesValue f ? f.Faces.Select(x => x.AsShape()) : ((EdgesValue)selection).Edges.Select(x => x.AsShape());

    // ----- What each operation made

    [Fact]
    public async Task A_boss_extruded_onto_a_plate_made_its_four_walls_and_its_top_and_twelve_edges()
    {
        // The rectangle's face became the boss's bottom, which the join merged into the plate's top: what was there
        // before. The walls and the top are new; every edge of the boss is the boss's, the four round its foot too
        // (they are its walls' edges). The plate's six faces and twelve edges are the plate's.
        var plate = Plate();
        var (sketch, boss) = Boss(plate);
        var faces = Assert.IsType<FacesValue>(await Selected(plate, sketch, boss, Selecting(MadeBy(Selects.Faces, boss, boss))));
        Assert.Equal(5, faces.Count);
        Assert.All(faces.Faces, f => Assert.Equal(GeomType.Plane, f.GeomType));
        Assert.Single(faces.Faces, f => Math.Abs(f.Center().Z - 13) < 1e-6);
        Assert.Equal(4, faces.Faces.Count(f => Math.Abs(f.Center().Z - 9) < 1e-6));

        var edges = Assert.IsType<EdgesValue>(await Selected(plate, sketch, boss, Selecting(MadeBy(Selects.Edges, boss, boss))));
        Assert.Equal(12, edges.Count);
        Assert.All(edges.Edges, e => Assert.True(e.Center().Z > 5 - 1e-6 && Math.Abs(e.Center().X) <= 10 + 1e-6));
    }

    [Fact]
    public async Task A_fillet_made_its_rounded_faces_and_not_the_faces_it_trimmed()
    {
        // The plate's top four edges rounded: four cylinders. The top and the sides it trimmed were there before.
        var plate = Plate();
        var rounded = Node("op.fillet", ("edges", TopOf("select.edges", Ref(plate))), ("radius", Mm(2))).Named("rounded");
        var faces = Assert.IsType<FacesValue>(await Selected(plate, rounded, Selecting(MadeBy(Selects.Faces, rounded, rounded))));
        Assert.Equal(4, faces.Count);
        Assert.All(faces.Faces, f => Assert.Equal(GeomType.Cylinder, f.GeomType));
    }

    private static Node[] Drilled(Node plate)
    {
        // A point at the origin, placed on the plate's top, as the hole tests place theirs.
        var point = Sketch("point a (0, 0)\nfix a").Named("point");
        var at = Node("sketch.place", ("sketch", Ref(point)), ("plane", TopOf("select.faces", Ref(plate)))).Named("at");
        return [plate, point, at, Node("op.hole", ("at", Ref(at)), ("target", Ref(plate)), ("size", Choice("M4"))).Named("drilled")];
    }

    [Fact]
    public async Task A_hole_made_its_wall_and_its_rims_and_the_wall_s_seam()
    {
        // A plain through hole: one wall; its two rims, top and bottom, and the seam down the wall.
        var nodes = Drilled(Plate());
        var drilled = nodes[^1];
        var wall = Assert.IsType<FacesValue>(await Selected([.. nodes, Selecting(MadeBy(Selects.Faces, drilled, drilled))]));
        Assert.Equal(GeomType.Cylinder, Assert.Single(wall.Faces).GeomType);
        var edges = await Selected([.. nodes, Selecting(MadeBy(Selects.Edges, drilled, drilled))]);
        Assert.Equal(3, edges.Count);
        var rims = Assert.IsType<EdgesValue>(await Selected([.. nodes, Selecting(MadeBy(Selects.Edges, drilled, drilled, ".Where(GeomType.Circle)"))]));
        Assert.Equal(2, rims.Count);
        Assert.Equal([-5.0, 5.0], rims.Edges.Select(e => Math.Round(e.Center().Z, 6)).Order());
    }

    [Fact]
    public async Task A_cut_made_the_pocket_s_floor_and_walls_from_its_tool()
    {
        // A 20 × 10 × 4 box moved up 5 mm cuts a pocket 2 mm deep in the 10 mm plate's top: its floor at z = 3 and its
        // four walls are the tool's, kept where they are inside the plate; their twelve edges too.
        var plate = Plate();
        var tool = Box(20, 10, 4).Named("tool");
        var up = Node("op.move", ("shape", Ref(tool)), ("by", Vector(0, 0, 5))).Named("up");
        var pocket = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(up))).Named("pocket");
        var faces = Assert.IsType<FacesValue>(await Selected(plate, tool, up, pocket, Selecting(MadeBy(Selects.Faces, pocket, pocket))));
        Assert.Equal(5, faces.Count);
        Assert.Single(faces.Faces, f => Math.Abs(f.Center().Z - 3) < 1e-6);
        Assert.Equal(12, (await Selected(plate, tool, up, pocket, Selecting(MadeBy(Selects.Edges, pocket, pocket)))).Count);
    }

    [Fact]
    public async Task A_pattern_cut_from_a_plate_made_every_hole_s_wall()
    {
        // Three pins 10 mm apart cut from the plate: three walls, the first pin's too, as the whole pattern is the tool.
        var plate = Plate();
        var pin = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(20)), ("align", Choice("centre"))).Named("pin");
        var holes = Node("op.pattern-line", ("shape", Ref(pin)), ("step", Vector(10, 0, 0)), ("count", Plain(3)), ("result", Choice("cut")), ("target", Ref(plate))).Named("holes");
        var walls = Assert.IsType<FacesValue>(await Selected(plate, pin, holes, Selecting(MadeBy(Selects.Faces, holes, holes))));
        Assert.Equal(3, walls.Count);
        Assert.All(walls.Faces, f => Assert.Equal(GeomType.Cylinder, f.GeomType));
        // Each wall's middle, by the box round it: 0, 10 and 20 along X.
        Assert.Equal([0.0, 10.0, 20.0], walls.Faces.Select(f => Math.Round((f.Bounds().Min.X + f.Bounds().Max.X) / 2, 6)).Order());
    }

    [Fact]
    public async Task A_thickening_joined_to_a_target_made_what_the_slab_brought()
    {
        // Kerf keeps no record of a thickening, but the join's says what its tool brought: the slab's top and its four
        // sides, its foot merged into the plate's top, which was there.
        var plate = Plate();
        var slab = Node("op.thicken", ("faces", TopOf("select.faces", Ref(plate))), ("thickness", Mm(2)), ("result", Choice("join")), ("target", Ref(plate))).Named("slab");
        var faces = Assert.IsType<FacesValue>(await Selected(plate, slab, Selecting(MadeBy(Selects.Faces, slab, slab))));
        Assert.Equal(5, faces.Count);
        Assert.Single(faces.Faces, f => Math.Abs(f.Center().Z - 7) < 1e-6);

        // Made a new solid, it has no record at all, which is said.
        var alone = Node("op.thicken", ("faces", TopOf("select.faces", Ref(plate))), ("thickness", Mm(2))).Named("alone");
        Assert.Equal(SwarfSteps.MadeByUnrecorded, (await Failed(plate, alone, Selecting(MadeBy(Selects.Faces, alone, alone)))).Code);
    }

    [Fact]
    public async Task A_pattern_of_one_gives_back_what_it_copies_and_made_nothing()
    {
        var plate = Plate();
        var (sketch, boss) = Boss(plate);
        var one = Node("op.pattern-line", ("shape", Ref(boss)), ("step", Vector(10, 0, 0)), ("count", Plain(1))).Named("one");
        Assert.Equal(SwarfSteps.MadeByUnrecorded, (await Failed(plate, sketch, boss, one, Selecting(MadeBy(Selects.Faces, one, one)))).Code);
    }

    [Fact]
    public async Task A_primitive_made_everything_of_itself()
    {
        var plate = Plate();
        Assert.Equal(6, (await Selected(plate, Selecting(MadeBy(Selects.Faces, plate, plate)))).Count);
    }

    // ----- After a later step

    [Fact]
    public async Task After_a_later_fillet_the_boss_s_faces_are_not_followed_and_the_fillet_s_own_are_its()
    {
        // Rounding the boss's top edges rebuilds its top and walls: Kerf 0.9.0 keeps one operation's record, so what the
        // boss made, seen through the fillet, is said to be out of reach (D5), never shown as the fillet's or as nothing.
        var plate = Plate();
        var (sketch, boss) = Boss(plate);
        var rounded = Node("op.fillet", ("edges", MadeBy(Selects.Edges, boss, boss, ".GroupBy(Axis.Z).Last()")), ("radius", Mm(1))).Named("rounded");
        var through = await Failed(plate, sketch, boss, rounded, Selecting(MadeBy(Selects.Faces, rounded, boss)));
        Assert.Equal(SwarfSteps.MadeByElsewhere, through.Code);
        Assert.Equal("Swarf can't yet follow the faces boss made through the steps after it: this selector selects of another shape.", through.Message);
        Assert.Contains("Select of boss itself", through.Try, StringComparison.Ordinal);

        var own = Assert.IsType<FacesValue>(await Selected(plate, sketch, boss, rounded, Selecting(MadeBy(Selects.Faces, rounded, rounded))));
        Assert.Equal(4, own.Count);
        Assert.All(own.Faces, f => Assert.Equal(GeomType.Cylinder, f.GeomType));
    }

    [Fact]
    public async Task After_a_later_chamfer_or_cut_through_them_the_same_is_said()
    {
        var plate = Plate();
        var (sketch, boss) = Boss(plate);
        var bevelled = Node("op.chamfer", ("edges", MadeBy(Selects.Edges, boss, boss, ".GroupBy(Axis.Z).Last()")), ("length", Mm(1))).Named("bevelled");
        Assert.Equal(SwarfSteps.MadeByElsewhere, (await Failed(plate, sketch, boss, bevelled, Selecting(MadeBy(Selects.Faces, bevelled, boss)))).Code);
        Assert.Equal(4, (await Selected(plate, sketch, boss, bevelled, Selecting(MadeBy(Selects.Faces, bevelled, bevelled)))).Count);

        var bore = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(40)), ("align", Choice("centre"))).Named("bore");
        var bored = Node("op.cut", ("target", Ref(boss)), ("tool", Ref(bore))).Named("bored");
        Assert.Equal(SwarfSteps.MadeByElsewhere, (await Failed(plate, sketch, boss, bore, bored, Selecting(MadeBy(Selects.Faces, bored, boss)))).Code);
        // The cut's own: the bore's wall, through the boss and the plate, one face.
        Assert.Equal(GeomType.Cylinder, Assert.Single(((FacesValue)await Selected(plate, sketch, boss, bore, bored, Selecting(MadeBy(Selects.Faces, bored, bored)))).Faces).GeomType);
    }

    [Fact]
    public async Task A_move_made_nothing_and_the_boss_it_moved_is_not_followed()
    {
        // A move's copy carries the record of what it moved, which would call the boss's faces the move's: said instead.
        var plate = Plate();
        var (sketch, boss) = Boss(plate);
        var moved = Node("op.move", ("shape", Ref(boss)), ("by", Vector(0, 0, 3))).Named("moved");
        var own = await Failed(plate, sketch, boss, moved, Selecting(MadeBy(Selects.Faces, moved, moved)));
        Assert.Equal(SwarfSteps.MadeByUnrecorded, own.Code);
        Assert.Equal("Swarf can't say which faces moved made: a Move gives back the shape it was given, moved, so it made nothing of its own.", own.Message);
        Assert.Equal(SwarfSteps.MadeByElsewhere, (await Failed(plate, sketch, boss, moved, Selecting(MadeBy(Selects.Faces, moved, boss)))).Code);
    }

    // ----- Surviving a change that breaks a rule of position

    [Theory]
    [InlineData(10)]
    [InlineData(6)]
    public async Task Rounding_the_boss_s_upright_edges_by_what_it_made_survives_a_thinner_plate_where_a_rule_of_length_doesn_t(double height)
    {
        // The boss's four upright edges are 8 mm long; the plate's, its height. With a 10 mm plate, "the shortest upright
        // edges" are the boss's, so both rules round the same four. Made 6 mm thick, the plate's are the shortest: the
        // rule of length rounds the plate's corners instead (and warns, as what it selected changed), while made by the
        // boss still rounds the boss's. A fillet of r = 1 on an edge L long takes (1 − π/4)·L.
        var plate = Plate(height);
        var (sketch, boss) = Boss(plate);
        var byLength = Select("select.edges", Ref(boss), ".ParallelTo(Axis.Z).GroupBy(ShapeKey.Length).First()");
        var byMaker = MadeBy(Selects.Edges, boss, boss, ".ParallelTo(Axis.Z)");
        var whole = 60 * 40 * height + 20 * 10 * 8;
        var boss4 = 4 * (1 - Math.PI / 4) * 8;
        var plate4 = 4 * (1 - Math.PI / 4) * height;

        var made = Assert.IsType<PartValue>(await Last(Graph.Of(plate, sketch, boss, Node("op.fillet", ("edges", byMaker), ("radius", Mm(1))))));
        var long_ = Assert.IsType<PartValue>(await Last(Graph.Of(plate, sketch, boss, Node("op.fillet", ("edges", byLength), ("radius", Mm(1))))));
        Assert.Equal(whole - boss4, made.Part.Volume, 6);
        Assert.Equal(height > 8 ? whole - boss4 : whole - plate4, long_.Part.Volume, 6);
    }

    // ----- Errors

    [Fact]
    public async Task An_operation_Kerf_records_nothing_of_is_said_and_what_to_do()
    {
        // A shell's record is Kerf's to keep, and Kerf 0.9.0 keeps none.
        var plate = Plate();
        var hollow = Node("op.shell", ("openings", TopOf("select.faces", Ref(plate))), ("thickness", Mm(2))).Named("hollow");
        var shell = await Failed(plate, hollow, Selecting(MadeBy(Selects.Faces, hollow, hollow)));
        Assert.Equal(SwarfSteps.MadeByUnrecorded, shell.Code);
        Assert.Equal("Swarf can't say which faces hollow made: Kerf keeps no record of what that operation makes.", shell.Message);
        Assert.Contains("not shells, splits", shell.Try, StringComparison.Ordinal);

        var halved = Node("op.split", ("shape", Ref(plate)), ("plane", PlaneOf("YZ")), ("keep", Choice("bottom"))).Named("halved");
        Assert.Equal(SwarfSteps.MadeByUnrecorded, (await Failed(plate, halved, Selecting(MadeBy(Selects.Faces, halved, halved)))).Code);
    }

    [Fact]
    public async Task A_cut_with_a_list_of_tools_is_said_as_Kerf_s_record_is_of_its_last()
    {
        var plate = Plate();
        var pin = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(20)), ("align", Choice("centre"))).Named("pin");
        var a = Node("op.move", ("shape", Ref(pin)), ("by", Vector(-10, 0, 0))).Named("a");
        var b = Node("op.move", ("shape", Ref(pin)), ("by", Vector(10, 0, 0))).Named("b");
        var tools = Node("value.list").WithBlocks(Block.Of("items", a, b)).Named("tools");
        var cut = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(tools))).Named("drilled");
        var error = await Failed(plate, pin, tools, cut, Selecting(MadeBy(Selects.Faces, cut, cut)));
        Assert.Equal(SwarfSteps.MadeByUnrecorded, error.Code);
        Assert.Equal("Swarf can't say which faces drilled made: its tool is a list, taken one item at a time, and Kerf's record is of the last item's cut alone.", error.Message);
    }

    [Fact]
    public async Task A_loop_s_result_is_made_by_the_nodes_inside_it_which_is_said()
    {
        var plate = Plate();
        var bore = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(20)), ("align", Choice("centre"))).Named("bore");
        var repeat = Node("flow.repeat", ("count", Plain(2)), ("from", Ref(plate))).Named("drilled");
        var cut = Node("op.cut", ("target", Ref(repeat)), ("tool", Ref(bore)));
        repeat = repeat.WithBlocks(Block.Of("body", cut));
        var error = await Failed(plate, bore, repeat, Selecting(MadeBy(Selects.Faces, repeat, repeat)));
        Assert.Equal(SwarfSteps.MadeByUnrecorded, error.Code);
        Assert.Equal("Swarf can't say which faces drilled made: it is a Repeat, whose result the nodes inside it made, and Kerf's record is of one operation.", error.Message);
    }

    [Fact]
    public async Task A_fillet_with_nothing_chosen_made_nothing_of_its_own()
    {
        var plate = Plate();
        var rounded = Node("op.fillet", ("edges", Select("select.edges", Ref(plate), null)), ("radius", Mm(2))).Named("rounded");
        var error = await Failed(plate, rounded, Selecting(MadeBy(Selects.Faces, rounded, rounded)));
        Assert.Equal(SwarfSteps.MadeByUnrecorded, error.Code);
        Assert.Contains("gives back the shape it was given, so it made nothing of its own", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_join_that_adds_nothing_made_no_faces_which_is_said()
    {
        // A small box wholly inside the plate: joining it adds nothing, so every face of the result was the plate's.
        var plate = Plate();
        var inside = Box(4, 4, 4).Named("inside");
        var joined = Node("op.join", ("target", Ref(plate)), ("tool", Ref(inside))).Named("joined");
        var error = await Failed(plate, inside, joined, Selecting(MadeBy(Selects.Faces, joined, joined)));
        Assert.Equal(SwarfSteps.MadeByNothing, error.Code);
        Assert.Equal("Joined made no faces: everything of its result was there before it.", error.Message);
    }

    [Fact]
    public async Task A_maker_below_the_selector_or_deleted_is_its_missing_input()
    {
        var plate = Plate();
        var later = Box(4, 4, 4).Named("later");
        var selecting = Selecting(new Selector(Selects.Faces, Ref(plate), SelectorSteps.Of([new MadeByStep(Ref(later))]), null));
        var below = Assert.IsType<ErrorValue>((await Run(Graph.Of(plate, selecting, later)))[selecting.Id]);
        Assert.Equal("swarf.node-below", below.Code);

        var gone = Selecting(new Selector(Selects.Faces, Ref(plate), SelectorSteps.Of([new MadeByStep(new Missing("@cut1", "the Cut it used"))]), null));
        var missing = await Failed(plate, gone);
        Assert.Equal("swarf.missing-input", missing.Code);
    }

    // ----- The file

    [Fact]
    public async Task The_file_writes_the_step_as_made_by_and_its_node_and_reads_it_back()
    {
        var plate = Plate();
        var (sketch, boss) = Boss(plate);
        var graph = Graph.Of(plate, sketch, boss, Node("op.fillet", ("edges", MadeBy(Selects.Edges, boss, boss, ".ParallelTo(Axis.Z)")), ("radius", Mm(1))));
        var json = GraphFile.Write(graph);
        // Whatever line endings the writer uses where it runs.
        var lines = json.Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.Contains("\"step\": \"made-by\",\n", lines, StringComparison.Ordinal);
        Assert.Contains("\"node\": {\n", lines, StringComparison.Ordinal);
        var read = GraphFile.Read(json);
        Assert.Equal(json, GraphFile.Write(read));
        Assert.Equal(((PartValue)await Last(graph)).Part.Volume, ((PartValue)await Last(read)).Part.Volume, 9);
    }

    [Theory]
    [InlineData("""{"step": "made-by"}""", "\"node\" is missing")]
    [InlineData("""{"step": "made-by", "node": {"node": "plate"}, "faces": 1}""", "\"faces\"")]
    [InlineData("""{"step": "made-by", "node": {"number": 1}}""", "names a node by reference")]
    [InlineData("""{"step": "made-by", "node": {"node": "nobody"}}""", "nobody")]
    public void The_reader_refuses_a_made_by_step_that_isn_t_one(string step, string said)
    {
        var plate = Plate();
        var json = GraphFile.Write(Graph.Of(plate, Selecting(new Selector(Selects.Faces, Ref(plate), SelectorSteps.Of([new MadeByStep(Ref(plate))]), null))));
        // The step's own object: from the brace before its kind to the brace that closes its node's reference, and its own.
        var start = json.LastIndexOf('{', json.IndexOf("\"made-by\"", StringComparison.Ordinal));
        var end = json.IndexOf('}', json.IndexOf('}', start) + 1) + 1;
        var broken = json[..start] + step.Replace("plate", plate.Id.Value, StringComparison.Ordinal) + json[end..];
        var refused = Assert.Throws<GraphFileException>(() => GraphFile.Read(broken));
        Assert.Contains(said, refused.Message, StringComparison.Ordinal);
    }

    // ----- The text

    [Fact]
    public void The_text_writes_and_reads_made_by_with_its_node()
    {
        var boss = new NodeReference(new NodeId("b"));
        var steps = SelectorSteps.Parse(".MadeBy(@boss).ParallelTo(Axis.Z)", (text, parameter) =>
        {
            Assert.Same(SelectorStep.MakerParameter, parameter);
            Assert.Equal("@boss", text);
            return boss;
        });
        Assert.Equal(".MadeBy(@boss).ParallelTo(Axis.Z)", steps.Write(a => a is NodeReference ? "@boss" : "?"));
        Assert.Equal(".MadeBy(…).ParallelTo(Axis.Z)", steps.ToString());
        Assert.Equal("The step .MadeBy(…) names a node, read from the node it is written in, not \"@boss\".",
            Assert.Throws<SelectorException>(() => SelectorSteps.Parse(".MadeBy(@boss)")).Message);
        Assert.Throws<SelectorException>(() => SelectorSteps.Parse(".MadeBy()"));
    }

    // ----- The export

    [Fact]
    public async Task The_export_asks_Kerf_what_the_node_made_and_gives_the_graph_s_result()
    {
        var plate = Plate();
        var (sketch, boss) = Boss(plate);
        var graph = Graph.Of(plate, sketch, boss, Node("op.fillet", ("edges", MadeBy(Selects.Edges, boss, boss, ".ParallelTo(Axis.Z)")), ("radius", Mm(1))));
        var code = CSharpExport.Export(graph);
        Assert.Contains("boss.Edges(Select.Last).ParallelTo(Axis.Z)", code, StringComparison.Ordinal);
        var part = Assert.IsAssignableFrom<Part>(ExportTests.Run(code));
        Assert.Equal(((PartValue)await Last(graph)).Part.Volume, part.Volume, 6);

        // After another step, through the helper written into the class.
        var later = Graph.Of(plate, sketch, boss, Node("op.fillet", ("edges", new Selector(Selects.Edges, Ref(boss),
            SelectorSteps.Of([new ParallelStep(SelectorStep.Axis("Z")), new MadeByStep(Ref(boss))]), null)), ("radius", Mm(1))));
        var helped = CSharpExport.Export(later);
        Assert.Contains("MadeBy(boss.Edges().ParallelTo(Axis.Z), boss.Edges(Select.Last))", helped, StringComparison.Ordinal);
        Assert.Equal(part.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(helped)).Volume, 6);
    }

    [Fact]
    public void The_export_refuses_what_the_graph_refuses_rather_than_select_what_another_operation_made()
    {
        var plate = Plate();
        var (sketch, boss) = Boss(plate);
        var moved = Node("op.move", ("shape", Ref(boss)), ("by", Vector(0, 0, 3))).Named("moved");
        var elsewhere = Assert.Throws<ExportException>(() => CSharpExport.Export(Graph.Of(plate, sketch, boss, moved,
            Node("op.fillet", ("edges", MadeBy(Selects.Edges, moved, boss)), ("radius", Mm(1))))));
        Assert.Contains("names another node than the one it selects of", elsewhere.Message, StringComparison.Ordinal);
        var move = Assert.Throws<ExportException>(() => CSharpExport.Export(Graph.Of(plate, sketch, boss, moved,
            Node("op.fillet", ("edges", MadeBy(Selects.Edges, moved, moved)), ("radius", Mm(1))))));
        Assert.Contains("names moved, which makes nothing of its own", move.Message, StringComparison.Ordinal);

        var pin = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(20)), ("align", Choice("centre"))).Named("pin");
        var tools = Node("value.list").WithBlocks(Block.Of("items", Node("op.move", ("shape", Ref(pin)), ("by", Vector(-10, 0, 0))), Node("op.move", ("shape", Ref(pin)), ("by", Vector(10, 0, 0))))).Named("tools");
        var drilled = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(tools))).Named("drilled");
        var listed = Assert.Throws<ExportException>(() => CSharpExport.Export(Graph.Of(plate, pin, tools, drilled,
            Node("op.fillet", ("edges", MadeBy(Selects.Edges, drilled, drilled)), ("radius", Mm(1))))));
        Assert.Contains("whose tool is a list, taken one item at a time", listed.Message, StringComparison.Ordinal);
    }

    // ----- The rule finder

    private static int[] Numbers(ModelShape part, Selects of, IEnumerable<Shape> shapes)
    {
        var all = of == Selects.Edges ? part.Edges().Select(e => e.AsShape()).ToList() : part.Faces().Select(f => f.AsShape()).ToList();
        return [.. shapes.Select(s => all.FindIndex(a => a.IsSame(s))).Order()];
    }

    [Fact]
    public async Task Picks_that_are_exactly_what_the_boss_made_are_offered_made_by_and_others_are_not()
    {
        var plate = Plate();
        var (sketch, boss) = Boss(plate);
        var results = await Run(Graph.Of(plate, sketch, boss));
        var part = ((PartValue)results[boss.Id]).Part;
        var made = Numbers(part, Selects.Faces, part.Faces(Kerf.Modeling.Select.Last).Select(f => f.AsShape()));

        var offered = SelectorSearch.MadeBy(part, Selects.Faces, made);
        Assert.Equal(".MadeBy(…)", Assert.Single(offered).ToString());
        // Bound to the node it is written of, its node is that node, as its own object.
        var of = Ref(boss);
        var bound = offered[0].Bound(of);
        var step = Assert.IsType<MadeByStep>(Assert.Single(bound.Steps));
        Assert.Equal(of, step.Node);
        Assert.NotSame(of, step.Node);

        // The boss's top alone: made by it, then the last along Z.
        var top = Numbers(part, Selects.Faces, part.Faces(Kerf.Modeling.Select.Last).Where(f => Math.Abs(f.Center().Z - 13) < 1e-6).Select(f => f.AsShape()));
        Assert.Equal(".MadeBy(…).GroupBy(Axis.Z).Last()", SelectorSearch.MadeBy(part, Selects.Faces, top)[0].ToString());

        // A face of the plate is no part of what the boss made; nor is everything of a primitive offered (all is simpler).
        Assert.Empty(SelectorSearch.MadeBy(part, Selects.Faces, [.. made, Numbers(part, Selects.Faces, [part.Faces().First(f => Math.Abs(f.Center().Z + 5) < 1e-6).AsShape()])[0]]));
        var box = ((PartValue)results[plate.Id]).Part;
        Assert.Empty(SelectorSearch.MadeBy(box, Selects.Faces, [0, 1, 2, 3, 4, 5]));
    }

    [Fact]
    public async Task A_hole_s_rims_are_offered_made_by_the_hole_narrowed_to_circles()
    {
        var nodes = Drilled(Plate());
        var part = ((PartValue)(await Run(Graph.Of(nodes)))[nodes[^1].Id]).Part;
        var rims = Numbers(part, Selects.Edges, part.Edges(Kerf.Modeling.Select.Last).Where(e => e.GeomType == GeomType.Circle).Select(e => e.AsShape()));
        Assert.Equal(".MadeBy(…).Where(GeomType.Circle)", SelectorSearch.MadeBy(part, Selects.Edges, rims)[0].ToString());
    }

    [Fact]
    public async Task What_offering_made_by_costs_a_pick_is_measured_on_every_kept_example()
    {
        // Measured, not asserted (no test hangs on the machine's speed): the first asking of a result's record, which
        // indexes it, and then a pick's, on each example's last solid, for picks it fits and picks it doesn't.
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "files", "4"));
        foreach (var file in Directory.GetFiles(root, "*.swarf").Order(StringComparer.Ordinal))
        {
            var graph = GraphFile.Read(await File.ReadAllTextAsync(file, Token));
            var results = await Run(graph);
            foreach (var node in graph.Nodes.Reverse())
            {
                if (results.GetValueOrDefault(node.Id) is not PartValue { Part: var part })
                {
                    continue;
                }

                foreach (var of in new[] { Selects.Edges, Selects.Faces })
                {
                    // The first asking, cold (edges first, so the record is indexed here), then picks it fits.
                    var clock = Stopwatch.StartNew();
                    SelectorSearch.MadeBy(part, of, [0]);
                    var cold = clock.Elapsed.TotalMilliseconds;
                    var made = part.History is null ? [] : Numbers(part, of, (of == Selects.Edges ? part.Edges(Kerf.Modeling.Select.Last).Upcast() : part.Faces(Kerf.Modeling.Select.Last).Upcast()).Select(s => s));
                    clock.Restart();
                    var fits = SelectorSearch.MadeBy(part, of, made.Length > 0 ? made : [0]);
                    var then = clock.Elapsed.TotalMilliseconds;
                    // One of what it made: every narrowing is tried, the dearest case.
                    clock.Restart();
                    var one = SelectorSearch.MadeBy(part, of, made.Length > 0 ? [made[0]] : [0]);
                    var some = clock.Elapsed.TotalMilliseconds;
                    output.WriteLine($"{Path.GetFileName(file)} {node.Name ?? node.Operation} {of}: {part.Edges().Count} edges, {part.Faces().Count} faces; " +
                                     $"made {made.Length}; a pick it doesn't fit, first asked, {cold:F2} ms; the picks it fits, offered {fits.Count}, {then:F2} ms; " +
                                     $"one of them, offered {one.Count}, {some:F2} ms");
                    Assert.True(made.Length == 0 || made.Length == (of == Selects.Edges ? part.Edges().Count : part.Faces().Count) || fits.Count > 0);
                }

                break;
            }
        }
    }
}
