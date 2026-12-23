using System.Diagnostics;
using Kerf.Measurement;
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
        Assert.All(faces.Faces, f => Assert.Equal(GeometryKind.Plane, f.GeometryKind));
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
        Assert.All(faces.Faces, f => Assert.Equal(GeometryKind.Cylinder, f.GeometryKind));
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
        Assert.Equal(GeometryKind.Cylinder, Assert.Single(wall.Faces).GeometryKind);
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
        var holes = Node("op.pattern-line", ("shape", Ref(pin)), Dir(10, 0, 0), Spacing(10, 0, 0), ("count", Plain(3)), ("result", Choice("cut")), ("target", Ref(plate))).Named("holes");
        var walls = Assert.IsType<FacesValue>(await Selected(plate, pin, holes, Selecting(MadeBy(Selects.Faces, holes, holes))));
        Assert.Equal(3, walls.Count);
        Assert.All(walls.Faces, f => Assert.Equal(GeometryKind.Cylinder, f.GeometryKind));
        // Each wall's middle, by the box round it: 0, 10 and 20 along X.
        Assert.Equal([0.0, 10.0, 20.0], walls.Faces.Select(f => Math.Round((f.Bounds().Value.Minimum.X + f.Bounds().Value.Maximum.X) / 2, 6)).Order());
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

        // Made a new solid, Kerf 0.10.0-offline.5 keeps its record (its decision 32710; it kept none): made from faces, a
        // solid from what held none, so all six of the slab's faces are its own.
        var alone = Node("op.thicken", ("faces", TopOf("select.faces", Ref(plate))), ("thickness", Mm(2))).Named("alone");
        var slabFaces = Assert.IsType<FacesValue>(await Selected(plate, alone, Selecting(MadeBy(Selects.Faces, alone, alone))));
        Assert.Equal(6, slabFaces.Count);
        Assert.Single(slabFaces.Faces, f => Math.Abs(f.Center().Z - 7) < 1e-6);

        // Thickened each side, the face goes inside and Kerf drops the record: still none, which is said.
        var both = Node("op.thicken", ("faces", TopOf("select.faces", Ref(plate))), ("thickness", Mm(2)), ("direction", Choice("each-side"))).Named("both");
        Assert.Equal(SwarfSteps.MadeByUnrecorded, (await Failed(plate, both, Selecting(MadeBy(Selects.Faces, both, both)))).Code);
    }

    [Fact]
    public async Task A_pattern_of_one_gives_back_what_it_copies_and_made_nothing()
    {
        var plate = Plate();
        var (sketch, boss) = Boss(plate);
        var one = Node("op.pattern-line", ("shape", Ref(boss)), Dir(10, 0, 0), Spacing(10, 0, 0), ("count", Plain(1))).Named("one");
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
        Assert.Equal("Swarf can't yet follow the faces boss made through the steps after it: these faces are selected of rounded.", through.Message);
        // The advice that works, in words on the screen: splice this node to straight after the boss.
        Assert.Contains("splice this node up to straight after boss (Alt+Shift+Up, or Shift as you drag)", through.Try, StringComparison.Ordinal);
        Assert.DoesNotContain(".MadeBy", through.Message + through.Try, StringComparison.Ordinal);

        var own = Assert.IsType<FacesValue>(await Selected(plate, sketch, boss, rounded, Selecting(MadeBy(Selects.Faces, rounded, rounded))));
        Assert.Equal(4, own.Count);
        Assert.All(own.Faces, f => Assert.Equal(GeometryKind.Cylinder, f.GeometryKind));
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
        Assert.Equal(GeometryKind.Cylinder, Assert.Single(((FacesValue)await Selected(plate, sketch, boss, bore, bored, Selecting(MadeBy(Selects.Faces, bored, bored)))).Faces).GeometryKind);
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
        // A split's record is Kerf's to keep, and Kerf keeps none.
        var plate = Plate();
        var halved = Node("op.split", ("shape", Ref(plate)), ("plane", PlaneOf("YZ")), ("keep", Choice("bottom"))).Named("halved");
        var split = await Failed(plate, halved, Selecting(MadeBy(Selects.Faces, halved, halved)));
        Assert.Equal(SwarfSteps.MadeByUnrecorded, split.Code);
        Assert.Equal("Swarf can't say which faces halved made: Kerf keeps no record of what that operation makes.", split.Message);
        Assert.Contains("a Sweep, a Shell, a Thicken one way", split.Try, StringComparison.Ordinal);
        Assert.Contains("not a Split, a Scale", split.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_shell_made_its_inside_walls_and_floor()
    {
        // Kerf 0.10.0-offline.5 keeps a shell's record (its decision 32710; it kept none). The made-by step reads it as it
        // reads any (Select.Last): what the shell brought, its five inside faces, the four walls and the floor 2 mm in; the
        // plate's outside faces are the plate's. (From offline.10 Kerf's own made-by agrees, by the owner's rule B, its
        // decision 32715: FacesMadeBy(shell) gives the same five, where it credited them to the plate.)
        var plate = Plate();
        var hollow = Node("op.shell", ("openings", TopOf("select.faces", Ref(plate))), ("thickness", Mm(2))).Named("hollow");
        var inside = Assert.IsType<FacesValue>(await Selected(plate, hollow, Selecting(MadeBy(Selects.Faces, hollow, hollow))));
        Assert.Equal(5, inside.Count);
        Assert.Single(inside.Faces, f => Math.Abs(f.Center().Z + 3) < 1e-6); // the floor, 2 mm above the plate's bottom at -5
        Assert.Equal(4, inside.Faces.Count(f => Math.Abs(Math.Abs(f.Center().X) - 28) < 1e-6 || Math.Abs(Math.Abs(f.Center().Y) - 18) < 1e-6));
    }

    // An outward shell of the plate, its top open: the walls go 2 mm out from its faces.
    private static (Node Plate, Node Shell) Outward()
    {
        var plate = Plate();
        return (plate, Node("op.shell", ("openings", TopOf("select.faces", Ref(plate))), ("thickness", Mm(2)), ("side", Choice("outside"))).Named("hollow"));
    }

    // The rim round the opening: the one flat face at the plate's top (5), between the kept walls and the outer ones.
    private static bool Rim(Face f) => f.GeometryKind == GeometryKind.Plane && Math.Abs(f.Center().Z - 5) < 1e-6;

    [Fact]
    public async Task An_outward_shell_made_its_outer_walls_its_rounds_and_the_rim_round_its_opening()
    {
        // From Kerf 0.10.0-offline.10 (its decision 32715, the owner's exception to rule B for outward shells) the rim round
        // an opening, which lies beside the opening rather than being it trimmed, is generated from it and so the shell's:
        // 18 faces, where offline.9 gave the 17 without the rim. The edges are the same 36 either way.
        var (plate, hollow) = Outward();
        var faces = Assert.IsType<FacesValue>(await Selected(plate, hollow, Selecting(MadeBy(Selects.Faces, hollow, hollow))));
        Assert.Equal(18, faces.Count);
        Assert.Single(faces.Faces, Rim);
        Assert.Equal(36, (await Selected(plate, hollow, Selecting(MadeBy(Selects.Edges, hollow, hollow)))).Count);
    }

    [Fact]
    public async Task A_saved_selector_made_by_an_outward_shell_that_offline_9_answered_warns_that_its_selection_changed()
    {
        // A file saved on offline.9 remembers the 17 faces its made-by step gave then (C14, D6). On offline.10 the rim is the
        // shell's too, so the same rule gives 18: never quietly, the node warns that what it selects isn't what it did.
        var (plate, hollow) = Outward();
        var shell = Assert.IsType<PartValue>(await Last(Graph.Of(plate, hollow))).Part;
        var then = Expectation.Of(shell.Faces(Kerf.Modeling.Select.Last).Value.Where(f => !Rim(f)).ToShapeList(), shell);
        Assert.Equal(17, then.Count);
        var saved = Node("select.faces", ("select", new Selector(Selects.Faces, Ref(hollow), SelectorSteps.Of([new MadeByStep(Ref(hollow))]), then)));
        var results = await Run(Graph.Of(plate, hollow, saved));
        var warned = Assert.Single(results[saved.Id].Warnings, w => w.Code == Expectation.SelectionChanged);
        output.WriteLine(warned.Message);
        Assert.Equal(18, Assert.IsType<FacesValue>(results[saved.Id]).Count);
    }

    // A 20 mm square less a Ø8 disc, placed at 0 and 10 mm up and lofted: a square tube with a round bore.
    private static Node[] HollowLoft()
    {
        var square = Rect(20, 20).Named("square");
        var disc = Disc(4).Named("disc");
        var ring = Node("op.cut", ("target", Ref(square)), ("tool", Ref(disc))).Named("ring");
        Node At(double height) => Node("sketch.place", ("sketch", Ref(ring)), ("plane", PlaneOf("XY", height)));
        var sections = Node("value.list").WithBlocks(Block.Of("items", [At(0), At(10)])).Named("sections");
        return [square, disc, ring, sections, Node("op.loft", ("sections", Ref(sections))).Named("tube")];
    }

    // The bore: the faces of the tube lying wholly within the disc's 4 mm of its axis and running its length (an end is
    // flat, and reaches out to the square's corners). Two from Kerf 0.12, whose loft makes a face for each pair of joined
    // points: a circle's two, each half-way round.
    private static bool Bore(Face f) =>
        ((Kerf.Topology.Shape)f).Bounds().Value is var box && box.Maximum.X - box.Minimum.X < 8.01 && box.Maximum.Y - box.Minimum.Y < 8.01 && box.Maximum.Z - box.Minimum.Z > 9.99;

    [Fact]
    public async Task A_loft_of_sections_with_holes_made_all_of_itself_where_offline_9_gave_only_its_bore()
    {
        // Kerf 0.10.0-offline.9 recorded such a loft as made only of its bore (1 face, 3 edges): quietly wrong, as the loft
        // made a new solid of sketches. From offline.10 (its decision 32719) a loft of faces with holes keeps a record from
        // nothing it had, and Swarf's rule for a new solid gives all of it: the four sides, the bore (two faces from Kerf
        // 0.12) and both ends.
        var nodes = HollowLoft();
        var tube = nodes[^1];
        var faces = Assert.IsType<FacesValue>(await Selected([.. nodes, Selecting(MadeBy(Selects.Faces, tube, tube))]));
        Assert.Equal(8, faces.Count);
        Assert.Equal(2, faces.Faces.Count(Bore));
        Assert.Equal(18, (await Selected([.. nodes, Selecting(MadeBy(Selects.Edges, tube, tube))])).Count); // the bore two seams and two arcs at each end, from 0.12
    }

    [Fact]
    public async Task A_saved_selector_made_by_a_loft_with_holes_that_offline_9_answered_with_its_bore_warns()
    {
        // A file saved on offline.9 remembers the bore alone; on offline.10 the same rule gives the loft's 7 faces (8 from
        // Kerf 0.12, its bore two), and the node says so (C14, D6), never quietly.
        var nodes = HollowLoft();
        var tube = nodes[^1];
        var part = Assert.IsType<PartValue>(await Last(Graph.Of(nodes))).Part;
        var then = Expectation.Of(part.Faces().Where(Bore).ToShapeList(), part);
        Assert.Equal(2, then.Count);
        var saved = Node("select.faces", ("select", new Selector(Selects.Faces, Ref(tube), SelectorSteps.Of([new MadeByStep(Ref(tube))]), then)));
        var results = await Run(Graph.Of([.. nodes, saved]));
        var warned = Assert.Single(results[saved.Id].Warnings, w => w.Code == Expectation.SelectionChanged);
        output.WriteLine(warned.Message);
        Assert.Equal(8, Assert.IsType<FacesValue>(results[saved.Id]).Count);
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
        Assert.Equal("Make the selection inside drilled's block, of the node there that made them, or choose another rule for them.", error.Try);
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
        Assert.StartsWith("Joined made no faces", error.Message, StringComparison.Ordinal);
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

    // ----- What "made" gives, operation by operation (the review's cases)

    [Fact]
    public async Task An_extrusion_made_a_new_solid_made_all_of_it_the_profile_s_own_face_too()
    {
        // Kerf's Select.Last leaves out the face the sketch became (5 of 6): what it was given held no solid, so all of it
        // is the extrusion's.
        var outline = Rect(20, 10).Named("outline");
        var block = Node("op.extrude", ("profile", Ref(outline)), ("distance", Mm(8))).Named("block");
        Assert.Equal(6, (await Selected(outline, block, Selecting(MadeBy(Selects.Faces, block, block)))).Count);
        Assert.Equal(12, (await Selected(outline, block, Selecting(MadeBy(Selects.Edges, block, block)))).Count);
    }

    [Fact]
    public async Task A_mirror_made_a_new_solid_can_t_be_named_and_says_why_and_joined_it_names_its_copy()
    {
        // Kerf records a new mirror's every face as one of the solid it was given, rebuilt: nothing is "last". Not "made
        // nothing", which would be untrue: the record can't say, and that is said.
        var plate = Plate();
        var apart = Node("op.move", ("shape", Ref(plate)), ("by", Vector(40, 0, 0))).Named("apart");
        var copy = Node("op.mirror", ("shape", Ref(apart)), ("plane", PlaneOf("YZ"))).Named("copy");
        var alone = await Failed(plate, apart, copy, Selecting(MadeBy(Selects.Faces, copy, copy)));
        Assert.Equal(SwarfSteps.MadeByUnrecorded, alone.Code);
        Assert.Contains("can't tell what it made from what it was given", alone.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("made no faces", alone.Message, StringComparison.Ordinal);

        // Joined to the solid it copies (apart, the Mirror's own target), the copy's six faces are what it brought.
        var joined = Node("op.mirror", ("shape", Ref(apart)), ("plane", PlaneOf("YZ")), ("result", Choice("join")), ("target", Ref(apart))).Named("joined");
        Assert.Equal(6, (await Selected(plate, apart, joined, Selecting(MadeBy(Selects.Faces, joined, joined)))).Count);
    }

    [Fact]
    public async Task A_cut_that_cuts_nothing_made_nothing_whatever_its_tool_touched()
    {
        // A tool beside the plate, touching its top only along an edge: the cut changes nothing, and says so.
        var plate = Plate();
        var beside = Node("op.move", ("shape", Ref(Box(10, 10, 10).Named("tool"))), ("by", Vector(0, 0, 50))).Named("beside");
        var tool = Box(10, 10, 10).Named("tool");
        beside = Node("op.move", ("shape", Ref(tool)), ("by", Vector(0, 0, 50))).Named("beside");
        var idle = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(beside))).Named("idle");
        var error = await Failed(plate, tool, beside, idle, Selecting(MadeBy(Selects.Faces, idle, idle)));
        Assert.Equal(SwarfSteps.MadeByNothing, error.Code);
        Assert.StartsWith("Idle made no faces", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_join_s_made_faces_are_its_tool_s_so_the_order_of_its_operands_decides()
    {
        // Join(plate, block): the block's five faces (its foot is inside the plate's top). Join(block, plate): the plate's.
        var plate = Plate();
        var block = Node("op.move", ("shape", Ref(Box(10, 10, 10).Named("b"))), ("by", Vector(0, 0, 10))).Named("block");
        var b = Box(10, 10, 10).Named("b");
        block = Node("op.move", ("shape", Ref(b)), ("by", Vector(0, 0, 10))).Named("block");
        var onto = Node("op.join", ("target", Ref(plate)), ("tool", Ref(block))).Named("onto");
        var faces = Assert.IsType<FacesValue>(await Selected(plate, b, block, onto, Selecting(MadeBy(Selects.Faces, onto, onto))));
        Assert.Equal(5, faces.Count);
        Assert.All(faces.Faces, f => Assert.True(f.Center().Z > 5 - 1e-6));
        var under = Node("op.join", ("target", Ref(block)), ("tool", Ref(plate))).Named("under");
        var other = Assert.IsType<FacesValue>(await Selected(plate, b, block, under, Selecting(MadeBy(Selects.Faces, under, under))));
        Assert.Contains(other.Faces, f => Math.Abs(f.Center().Z + 5) < 1e-6); // the plate's bottom
    }

    // ----- A pattern some of whose copies miss (N1): what happened decides, never a warning's code

    // A pin 4 mm across, from x = −20 in steps of 12, cut from the 60 × 40 plate: the copies at −20, −8, 4, 16 and 28 cut
    // (28 + 2 is the plate's edge, 30), any at 40 and after miss.
    private static async Task<Value> Row(int count, double from = -20, string result = "cut")
    {
        var plate = Plate();
        var pin = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(20)), ("align", Choice("centre"))).Named("pin");
        var start = Node("op.move", ("shape", Ref(pin)), ("by", Vector(from, 0, 0))).Named("start");
        var row = Node("op.pattern-line", ("shape", Ref(start)), Dir(12, 0, 0), Spacing(12, 0, 0), ("count", Plain(count)), ("result", Choice(result)), ("target", Ref(plate))).Named("row");
        var walls = Selecting(MadeBy(Selects.Faces, row, row));
        return (await Run(Graph.Of(plate, pin, start, row, walls)))[walls.Id];
    }

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public async Task A_pattern_with_copies_off_its_target_made_the_walls_of_the_holes_it_cut(int count)
    {
        // Five cut; the copies off the plate contribute nothing, and the five walls are what the row made.
        var walls = Assert.IsType<FacesValue>(await Row(count));
        Assert.Equal(5, walls.Count);
        Assert.All(walls.Faces, f => Assert.Equal(GeometryKind.Cylinder, f.GeometryKind));
    }

    [Fact]
    public async Task A_pattern_none_of_whose_copies_meets_its_target_made_nothing()
    {
        var error = Assert.IsType<ErrorValue>(await Row(3, from: 100));
        Assert.Equal(SwarfSteps.MadeByNothing, error.Code);
    }

    [Fact]
    public async Task A_joined_pattern_one_of_whose_copies_lies_inside_its_target_made_the_others()
    {
        // Two 4 mm cubes joined to the plate (its top at z = 5): the first at (−20, 0, 0), wholly inside, adds nothing; the
        // second, 20 along and 4 up, stands 1 mm proud. What the row made is the second's: its top and the parts of its
        // sides above the plate's top.
        var plate = Plate();
        var cube = Box(4, 4, 4).Named("cube");
        var start = Node("op.move", ("shape", Ref(cube)), ("by", Vector(-20, 0, 0))).Named("start");
        var row = Node("op.pattern-line", ("shape", Ref(start)), Dir(20, 0, 4), Spacing(20, 0, 4), ("count", Plain(2)), ("result", Choice("join")), ("target", Ref(plate))).Named("row");
        var made = Assert.IsType<FacesValue>(await Selected(plate, cube, start, row, Selecting(MadeBy(Selects.Faces, row, row))));
        Assert.Equal(5, made.Count);
        Assert.All(made.Faces, f => Assert.True(f.Center().Z > 5 - 1e-6));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(8)]
    public async Task The_soak_s_row_of_holes_with_a_made_by_selector_says_truly_at_every_count(int count)
    {
        // The soak's plate-row-of-holes (80 × 20 × 4, a 4 mm pin from x = −30, steps of 20, cut): its walls made by the
        // row, at the soak's counts. One copy is the pin alone: the pattern gives the cut of one, which made one wall;
        // past four the copies leave the plate, cutting nothing, and the walls are still those cut.
        var plate = Node("part.box", ("length", Mm(80)), ("width", Mm(20)), ("height", Mm(4))).Named("plate");
        var pin = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(10)), ("align", Choice("centre"))).Named("pin");
        var start = Node("op.move", ("shape", Ref(pin)), ("by", Vector(-30, 0, 0))).Named("start");
        var row = Node("op.pattern-line", ("shape", Ref(start)), Dir(20, 0, 0), Spacing(20, 0, 0), ("count", Plain(count)), ("result", Choice("cut")), ("target", Ref(plate))).Named("row");
        var walls = Selecting(MadeBy(Selects.Faces, row, row));
        var value = (await Run(Graph.Of(plate, pin, start, row, walls)))[walls.Id];
        var cut = Math.Min(count, 4);
        Assert.Equal(cut, Assert.IsType<FacesValue>(value).Count);
    }

    [Fact]
    public async Task A_sketch_s_round_corners_made_its_four_arcs_alone()
    {
        // Kerf recorded the sketch Round corners gives as made from nothing, so its four straight lines, only trimmed,
        // would have counted as made with its four arcs, and that was said instead (swarf.made-by-unrecorded). From Kerf
        // 0.10.0-offline.4 (K7's third round) the record starts from the sketch it was given: the trimmed lines are the
        // rectangle's, and what Round corners made is its four arcs.
        var outline = Rect(20, 10).Named("outline");
        var rounded = Node("sketch.round-corners", ("sketch", Ref(outline)), ("radius", Mm(2))).Named("rounded");
        var made = Assert.IsType<EdgesValue>(await Selected(outline, rounded, Selecting(MadeBy(Selects.Edges, rounded, rounded))));
        Assert.Equal(4, made.Edges.Count);
        Assert.All(made.Edges, e => Assert.Equal(GeometryKind.Circle, e.GeometryKind));
    }

    [Fact]
    public async Task A_pattern_s_table_rows_are_true_joined_to_a_target_the_first_copy_too_made_new_the_copies_only()
    {
        // Three 4 mm cubes 10 apart standing on the plate's top. Joined to the plate: the whole pattern is the tool, so
        // each cube's five faces above the top, the first's too: 15. Made new (the cubes joined to each other only): the
        // two copies' six faces each, not the first cube's, which was given: 12.
        var plate = Plate();
        var cube = Box(4, 4, 4).Named("cube");
        var lifted = Node("op.move", ("shape", Ref(cube)), ("by", Vector(-10, 0, 7))).Named("lifted");
        var joined = Node("op.pattern-line", ("shape", Ref(lifted)), Dir(10, 0, 0), Spacing(10, 0, 0), ("count", Plain(3)), ("result", Choice("join")), ("target", Ref(plate))).Named("joined");
        Assert.Equal(15, (await Selected(plate, cube, lifted, joined, Selecting(MadeBy(Selects.Faces, joined, joined)))).Count);
        var alone = Node("op.pattern-line", ("shape", Ref(lifted)), Dir(10, 0, 0), Spacing(10, 0, 0), ("count", Plain(3))).Named("alone");
        Assert.Equal(12, (await Selected(plate, cube, lifted, alone, Selecting(MadeBy(Selects.Faces, alone, alone)))).Count);
    }

    // ----- Through a function's input, and anywhere else a value goes (N3): the mark travels with the value

    // A function "Round rims": a fillet of 1 mm on the edges its input shape made, narrowed to circles.
    private static Function RoundRims() =>
        new("fn.round-rims", "Round rims", Schematiq.Collections.SchematiqList.ToSchematiqList(new[] { new FunctionInput("shape", ValueKind.Part) }),
            Schematiq.Collections.SchematiqList.ToSchematiqList(new[]
            {
                Node("op.fillet", ("edges", new Selector(Selects.Edges, new Input("shape"),
                    SelectorSteps.Of([new MadeByStep(new Input("shape")), new TypeStep(GeometryKind.Circle)]), null)), ("radius", Mm(1))),
            }));

    private static Node Bore() => Node("part.cylinder", ("diameter", Mm(6)), ("height", Mm(40)), ("align", Choice("centre"))).Named("bore");

    // A 40 × 30 × 10 box (centred) drilled at x = −8 and +8 by a Repeat: each pass moves the bore 16 along and cuts.
    private static (Node Box, Node Bore, Node Holes) Drilled2()
    {
        var box = Box(40, 30, 10).Named("box");
        var bore = Bore();
        var holes = Node("flow.repeat", ("count", Plain(2)), ("from", Ref(box))).Named("holes");
        var step = Node("op.move", ("shape", Ref(bore)), ("by", Operations.Literals.Vector(Expression(Mm(-8), "+", Expression(new LoopVariable(holes.Id), "×", Mm(16))), Mm(0), Mm(0))));
        holes = holes.WithBlocks(Block.Of("body", step, Node("op.cut", ("target", Ref(holes)), ("tool", Ref(step)))));
        return (box, bore, holes);
    }

    private static Node Call(Argument shape) => Node("fn.round-rims", ("shape", shape)).Named("rounded");

    private static async Task<Value> Called(params Node[] nodes)
    {
        var graph = Graph.Of(nodes) with { Functions = Schematiq.Collections.SchematiqList.ToSchematiqList(new[] { RoundRims() }) };
        return (await Run(graph))[nodes[^1].Id];
    }

    [Fact]
    public async Task A_loop_s_result_given_to_a_function_is_the_same_error_as_naming_it_never_its_last_pass()
    {
        // Two holes; the same Repeat named directly says it can't be named; given through the function's input, the same
        // words, naming the Repeat: never the last pass's one hole rounded (11,425.8 mm³) as if it were both.
        var (box, bore, holes) = Drilled2();
        var drilledTwice = (await Run(Graph.Of(box, bore, holes)))[holes.Id];
        Assert.True(drilledTwice is PartValue, drilledTwice.ToString());
        Assert.Equal(40 * 30 * 10 - 2 * Math.PI * 9 * 10, ((PartValue)drilledTwice).Part.Volume, 6);
        var direct = await Failed(box, bore, holes, Selecting(MadeBy(Selects.Edges, holes, holes)));
        var given = Assert.IsType<ErrorValue>(await Called(box, bore, holes, Call(Ref(holes))));
        Assert.Equal(SwarfSteps.MadeByUnrecorded, direct.Code);
        Assert.Contains(SwarfSteps.MadeByUnrecorded, given.Code + given.Message + (given.Detail ?? ""), StringComparison.Ordinal);
        Assert.Contains("Swarf can't say which edges holes made: it is a Repeat, whose result the nodes inside it made", given.Message, StringComparison.Ordinal);
        Assert.Contains(direct.Message, given.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_if_s_a_switch_s_and_a_call_s_result_passed_in_can_t_be_named_either()
    {
        var plate = Plate();
        var bore = Bore();
        var cut = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(bore))).Named("drilled");
        var choice = Node("flow.if", ("condition", new Literal(new BooleanValue(true))), ("from", Ref(plate))).Named("choice");
        var inIf = Node("op.cut", ("target", Ref(choice)), ("tool", Ref(bore)));
        choice = choice.WithBlocks(Block.Of("then", inIf), Block.Of("else"));
        Assert.Contains("choice made: it is an If", (await Called(plate, bore, choice, Call(Ref(choice)))) is ErrorValue e1 ? e1.Message : "worked", StringComparison.Ordinal);

        var pick = Node("flow.switch", ("value", new Literal(new TextValue("a"))), ("from", Ref(plate))).Named("pick");
        var inCase = Node("op.cut", ("target", Ref(pick)), ("tool", Ref(bore)));
        pick = pick.WithBlocks(Block.Of(Operations.Flow.CasePrefix + "a", inCase), Block.Of(Operations.Flow.Default));
        Assert.Contains("pick made: it is a Switch", (await Called(plate, bore, pick, Call(Ref(pick)))) is ErrorValue e2 ? e2.Message : "worked", StringComparison.Ordinal);

        // A call's result given to another call: made by the nodes in the first call's body.
        var first = Node("fn.round-rims", ("shape", Ref(cut))).Named("first");
        Assert.Contains("first made: it is a call of the function Round rims", (await Called(plate, bore, cut, first, Call(Ref(first)))) is ErrorValue e3 ? e3.Message : "worked",
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_loop_s_result_by_a_path_or_as_a_list_s_item_says_the_same()
    {
        var (box, bore, holes) = Drilled2();
        var parts = Node("value.list").WithBlocks(Block.Of("items", Node("op.move", ("shape", Ref(holes)), ("by", Vector(0, 0, 0))))).Named("parts");
        // Through a path to the list's item: the move of the Repeat's result gives back what it moved, which says so.
        var item = new PathReference(Ref(parts), Schematiq.Collections.SchematiqList.ToSchematiqList(new PathStep[] { new IndexStep(0) }));
        Assert.IsType<ErrorValue>(await Called(box, bore, holes, parts, Call(item)));

        // The Repeat itself as the list's item, reached by a path: the Repeat's own words.
        var direct = Node("value.list").WithBlocks(Block.Of("items", Node("value.group").WithBlocks(Block.Of("nodes", holes)).Named("g"))).Named("direct");
        var group = Node("value.group").WithBlocks(Block.Of("nodes", holes)).Named("feature");
        var path = new PathReference(Ref(group), Schematiq.Collections.SchematiqList.ToSchematiqList(new PathStep[] { new NameStep("holes") }));
        var byPath = Assert.IsType<ErrorValue>(await Called(box, bore, group, Call(path)));
        Assert.Contains("holes made: it is a Repeat", byPath.Message, StringComparison.Ordinal);
        _ = direct;
    }

    [Fact]
    public async Task A_cut_s_a_hole_s_or_a_fillet_s_result_passed_in_still_gives_its_own()
    {
        // A cut's: the two rims rounded, 2 × (1 − π/4)·π·6 mm of ring cross-section... checked by the selection's count
        // through a second function's selection: the fillet works, and rounds two circles.
        var plate = Plate();
        var bore = Bore();
        var cut = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(bore))).Named("drilled");
        var worked = Assert.IsType<PartValue>(await Called(plate, bore, cut, Call(Ref(cut))));
        var direct = Assert.IsType<PartValue>(await Last(Graph.Of(plate, bore, cut,
            Node("op.fillet", ("edges", MadeBy(Selects.Edges, cut, cut, ".Where(GeomType.Circle)")), ("radius", Mm(1))))));
        Assert.Equal(direct.Part.Volume, worked.Part.Volume, 6);

        var nodes = Drilled(Plate());
        Assert.IsType<PartValue>(await Called([.. nodes, Call(Ref(nodes[^1]))]));

        // A group that ends in the cut stands for the cut's own result: still works.
        var feature = Node("value.group").WithBlocks(Block.Of("nodes", cut)).Named("feature");
        Assert.IsType<PartValue>(await Called(plate, bore, feature, Call(Ref(feature))));
    }

    // ----- One evaluator, two selectors, one shape: never sharing an answer (B1)

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Two_selectors_of_one_shape_made_by_different_nodes_never_share_an_answer(bool boxFirst)
    {
        // A box, then a Fillet with nothing chosen: its result is the very box. "Faces made by box" is the box's six;
        // "faces made by rounded" is rounded's error: it made nothing of its own. On one evaluator, in both orders,
        // again and again, as the app's one evaluator works out graph after graph.
        var box = Box(10, 10, 10).Named("box");
        var rounded = Node("op.fillet", ("edges", Select("select.edges", Ref(box), null)), ("radius", Mm(1))).Named("rounded");
        var ofBox = Selecting(MadeBy(Selects.Faces, box, box));
        var ofRounded = Selecting(MadeBy(Selects.Faces, rounded, rounded));
        var graph = Graph.Of(boxFirst ? [box, rounded, ofBox, ofRounded] : [box, rounded, ofRounded, ofBox]);
        var evaluator = new Evaluator();
        for (var run = 0; run < 6; run++)
        {
            var results = await evaluator.Evaluate(run % 2 == 0 ? graph : graph with { Nodes = graph.Nodes }, Token);
            Assert.Equal(6, Assert.IsType<FacesValue>(results[ofBox.Id]).Count);
            var error = Assert.IsType<ErrorValue>(results[ofRounded.Id]);
            Assert.Equal(SwarfSteps.MadeByUnrecorded, error.Code);
            Assert.Contains("rounded made", error.Message, StringComparison.Ordinal);

            // Each graph alone, on the same evaluator, after the other: still its own answer.
            Assert.Equal(6, Assert.IsType<FacesValue>((await evaluator.Evaluate(Graph.Of(box, rounded, ofBox), Token))[ofBox.Id]).Count);
            Assert.IsType<ErrorValue>((await evaluator.Evaluate(Graph.Of(box, rounded, ofRounded), Token))[ofRounded.Id]);
        }
    }

    [Fact]
    public async Task A_selection_made_nothing_is_said_in_its_own_maker_s_name_on_a_shared_evaluator()
    {
        // Two joins of the same inside box, of the same plate: one cache key for the shape and the step's value, two
        // names. Each says its own.
        var plate = Plate();
        var small = Box(4, 4, 4).Named("small");
        var first = Node("op.join", ("target", Ref(plate)), ("tool", Ref(small))).Named("first");
        var second = Node("op.join", ("target", Ref(plate)), ("tool", Ref(small))).Named("second");
        var evaluator = new Evaluator();
        var a = Selecting(MadeBy(Selects.Faces, first, first));
        var b = Selecting(MadeBy(Selects.Faces, second, second));
        var results = await evaluator.Evaluate(Graph.Of(plate, small, first, second, a, b), Token);
        Assert.StartsWith("First made no faces", ((ErrorValue)results[a.Id]).Message, StringComparison.Ordinal);
        Assert.StartsWith("Second made no faces", ((ErrorValue)results[b.Id]).Message, StringComparison.Ordinal);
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
    [InlineData("""{"step": "made-by", "node": {"number": 1}}""", "names what made them as a selector names its shape")]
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
        Assert.Contains("Steps.MadeEdges(Steps.Maker(boss, plate, \"boss\")).ParallelTo(Axis3D.ZAxis)", code, StringComparison.Ordinal);
        var part = Assert.IsAssignableFrom<Part>(ExportTests.Run(code));
        Assert.Equal(((PartValue)await Last(graph)).Part.Volume, part.Volume, 6);

        // After another step, through the helper written into the class.
        var later = Graph.Of(plate, sketch, boss, Node("op.fillet", ("edges", new Selector(Selects.Edges, Ref(boss),
            SelectorSteps.Of([new ParallelStep(SelectorStep.Axis("Z")), new MadeByStep(Ref(boss))]), null)), ("radius", Mm(1))));
        var helped = CSharpExport.Export(later);
        Assert.Contains("Steps.MadeBy(boss.Edges().ParallelTo(Axis3D.ZAxis), Steps.MadeEdges(Steps.Maker(boss, plate, \"boss\")))", helped, StringComparison.Ordinal);
        Assert.Equal(part.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(helped)).Volume, 6);
    }

    [Fact]
    public async Task Exported_code_throws_where_the_graph_refuses_a_pattern_of_one_set_from_elsewhere()
    {
        // A pattern made as a new solid, its count a Number node set to 1: the graph says the pattern made nothing of its
        // own; the code, which can't know the count until it runs, checks when it runs and throws, saying the same.
        var plate = Plate();
        var count = Node("value.number", ("kind", Choice("number")), ("value", Plain(1))).Named("count");
        var row = Node("op.pattern-line", ("shape", Ref(plate)), Dir(70, 0, 0), Spacing(70, 0, 0), ("count", Ref(count))).Named("row");
        var graph = Graph.Of(plate, count, row, Node("op.chamfer", ("edges", MadeBy(Selects.Edges, row, row)), ("length", Mm(1))));
        Assert.Equal(SwarfSteps.MadeByUnrecorded, ((ErrorValue)(await Run(graph))[graph.Nodes[^1].Id]) is { IsNotRun: false } e ? e.Code : "not run");
        var thrown = Assert.Throws<System.Reflection.TargetInvocationException>(() => ExportTests.Run(CSharpExport.Export(graph)));
        Assert.Contains("it gives back the shape it was given, so it made nothing of its own", thrown.InnerException!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Exported_code_throws_for_the_faces_a_cut_that_only_touches_made_as_the_graph_refuses_them()
    {
        // A tool standing on the plate's top, touching it only: the graph says the cut made no faces of its own; the
        // code, asked for the faces, throws the same rather than give the plate's top.
        var plate = Plate();
        var tool = Box(10, 10, 10).Named("tool");
        var onTop = Node("op.move", ("shape", Ref(tool)), ("by", Vector(0, 0, 10))).Named("onTop");
        var idle = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(onTop))).Named("idle");
        var graph = Graph.Of(plate, tool, onTop, idle, Node("op.shell", ("openings", MadeBy(Selects.Faces, idle, idle)), ("thickness", Mm(1))));
        var error = Assert.IsType<ErrorValue>((await Run(graph))[graph.Nodes[^1].Id]);
        Assert.Equal(SwarfSteps.MadeByNothing, error.Code);
        var thrown = Assert.Throws<System.Reflection.TargetInvocationException>(() => ExportTests.Run(CSharpExport.Export(graph)));
        Assert.Contains("It made none of its own", thrown.InnerException!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_export_refuses_what_the_graph_refuses_rather_than_select_what_another_operation_made()
    {
        var plate = Plate();
        var (sketch, boss) = Boss(plate);
        var moved = Node("op.move", ("shape", Ref(boss)), ("by", Vector(0, 0, 3))).Named("moved");
        var elsewhere = Assert.Throws<ExportException>(() => CSharpExport.Export(Graph.Of(plate, sketch, boss, moved,
            Node("op.fillet", ("edges", MadeBy(Selects.Edges, moved, boss)), ("radius", Mm(1))))));
        Assert.Contains("it selects what one node made of another, later shape", elsewhere.Message, StringComparison.Ordinal);
        var move = Assert.Throws<ExportException>(() => CSharpExport.Export(Graph.Of(plate, sketch, boss, moved,
            Node("op.fillet", ("edges", MadeBy(Selects.Edges, moved, moved)), ("radius", Mm(1))))));
        Assert.Contains("it selects what moved made, which makes nothing of its own", move.Message, StringComparison.Ordinal);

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
        var made = Numbers(part, Selects.Faces, part.Faces(Kerf.Modeling.Select.Last).Value.Select(f => f.AsShape()));

        var offered = SelectorSearch.MadeBy(part, Selects.Faces, made)!;
        Assert.Equal(".MadeBy(…)", offered.ToString());
        // Bound to the node it is written of, its node is that node, as its own object.
        var of = Ref(boss);
        var bound = offered.Bound(of);
        var step = Assert.IsType<MadeByStep>(Assert.Single(bound.Steps));
        Assert.Equal(of, step.Node);
        Assert.NotSame(of, step.Node);

        // The boss's top alone: made by it, then the last along Z.
        var top = Numbers(part, Selects.Faces, part.Faces(Kerf.Modeling.Select.Last).Value.Where(f => Math.Abs(f.Center().Z - 13) < 1e-6).Select(f => f.AsShape()));
        Assert.Equal(".MadeBy(…).GroupBy(Axis.Z).Last()", SelectorSearch.MadeBy(part, Selects.Faces, top)!.ToString());

        // The boss's four upright edges, the guide's own case: made by it, upright.
        var uprights = Numbers(part, Selects.Edges, part.Edges(Kerf.Modeling.Select.Last).Value.Where(e => Math.Abs(e.Center().Z - 9) < 1e-6).Select(e => e.AsShape()));
        Assert.Equal(4, uprights.Length);
        Assert.Equal(".MadeBy(…).ParallelTo(Axis.Z)", SelectorSearch.MadeBy(part, Selects.Edges, uprights)!.ToString());

        // Two of the boss's four walls, those facing ±Y: neither a kind nor an end group tells them apart; nothing.
        // One wall: the first along X.
        var wall = Numbers(part, Selects.Faces, part.Faces(Kerf.Modeling.Select.Last).Value.Where(f => Math.Abs(f.Center().X + 10) < 1e-6).Select(f => f.AsShape()));
        Assert.Equal(".MadeBy(…).GroupBy(Axis.X).First()", SelectorSearch.MadeBy(part, Selects.Faces, wall)!.ToString());

        // A face of the plate is no part of what the boss made; nor is everything of a primitive offered (all is simpler).
        Assert.Null(SelectorSearch.MadeBy(part, Selects.Faces, [.. made, Numbers(part, Selects.Faces, [part.Faces().First(f => Math.Abs(f.Center().Z + 5) < 1e-6).AsShape()])[0]]));
        var box = ((PartValue)results[plate.Id]).Part;
        Assert.Null(SelectorSearch.MadeBy(box, Selects.Faces, [0, 1, 2, 3, 4, 5]));
    }

    [Fact]
    public async Task A_hole_s_rims_are_offered_made_by_the_hole_narrowed_to_circles()
    {
        var nodes = Drilled(Plate());
        var part = ((PartValue)(await Run(Graph.Of(nodes)))[nodes[^1].Id]).Part;
        var rims = Numbers(part, Selects.Edges, part.Edges(Kerf.Modeling.Select.Last).Value.Where(e => e.GeometryKind == GeometryKind.Circle).Select(e => e.AsShape()));
        Assert.Equal(".MadeBy(…).Where(GeomType.Circle)", SelectorSearch.MadeBy(part, Selects.Edges, rims)!.ToString());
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
                    var made = part.History is null ? [] : Numbers(part, of, SwarfSteps.Made(part, of));
                    clock.Restart();
                    var fits = SelectorSearch.MadeBy(part, of, made.Length > 0 ? made : [0]);
                    var then = clock.Elapsed.TotalMilliseconds;
                    // One of what it made: every narrowing is tried, the dearest case.
                    clock.Restart();
                    var one = SelectorSearch.MadeBy(part, of, made.Length > 0 ? [made[0]] : [0]);
                    var some = clock.Elapsed.TotalMilliseconds;
                    output.WriteLine($"{Path.GetFileName(file)} {node.Name ?? node.Operation} {of}: {part.Edges().Count} edges, {part.Faces().Count} faces; " +
                                     $"made {made.Length}; a pick it doesn't fit, first asked, {cold:F2} ms; the picks it fits, offered {fits is not null}, {then:F2} ms; " +
                                     $"one of them, offered {one is not null}, {some:F2} ms");
                    Assert.True(made.Length == 0 || made.Length == (of == Selects.Edges ? part.Edges().Count : part.Faces().Count) || fits is not null);
                }

                break;
            }
        }
    }
}
