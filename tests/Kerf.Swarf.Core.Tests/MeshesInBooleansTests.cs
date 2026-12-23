using System.Globalization;
using System.Text;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;
using static Kerf.Swarf.Core.Tests.ThreeMfImportTests;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A closed mesh in Booleans, as the solid it bounds (C28, the owner's ruling of 4 December 2026; Kerf request 38): a
/// Cut's tool or target, a Join's and an Intersect's inputs and a list of them, a Result's target, a pattern's and a
/// mirror's shape, a Hole's target, Mesh to solid and a STEP file, each made by Kerf's one conversion and said in Swarf's
/// words naming the mesh, its node and its file; and the mesh's volume as Kerf measures it.
/// </summary>
public sealed class MeshesInBooleansTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Graphs.Node Mesh(string name, byte[] bytes, string? unit = null, string? node = null)
    {
        var made = Graphs.Node.Create(BuiltIn.ImportMeshId, 1, [("file", new Literal(ImportFiles.Embedded(name, bytes))), .. unit is null ? Array.Empty<(string, Argument)>() : [("unit", Choice(unit))]]);
        return node is null ? made : made.WithName(node);
    }

    private static Graphs.Node Box(double l, double w, double h, string align = "centre") =>
        Graphs.Node.Create("part.box", Registry.Default.Find("part.box")!.Version, ("length", Mm(l)), ("width", Mm(w)), ("height", Mm(h)), ("align", Choice(align)));

    private static Graphs.Node Boolean(string id, Graphs.Node target, Argument tool) => Graphs.Node.Create(id, 1, ("target", Ref(target)), ("tool", tool));

    private static async Task<IReadOnlyDictionary<NodeId, Value>> Run(params Graphs.Node[] nodes) =>
        await new Evaluator { Caches = false }.Evaluate(Graph.Of(nodes), Token);

    // A 10 mm box with a 4 mm cavity in its middle: the cavity's triangles face in, as a hollow part's STL has them.
    private static byte[] Hollow()
    {
        var outer = Encoding.ASCII.GetString(ImportTests.BoxStl(10, 10, 10));
        var inner = Encoding.ASCII.GetString(ImportTests.BoxStl(4, 4, 4, inside: true));
        // The inner box moved to the middle: every corner's numbers 0 and 4 become 3 and 7.
        inner = string.Join("\r\n", inner.Split("\r\n").Select(line => line.TrimStart().StartsWith("vertex", StringComparison.Ordinal)
            ? "      vertex " + string.Join(' ', line.Trim()["vertex ".Length..].Split(' ').Select(x => (double.Parse(x, CultureInfo.InvariantCulture) + 3).ToString(CultureInfo.InvariantCulture)))
            : line));
        var body = inner[(inner.IndexOf('\n', StringComparison.Ordinal) + 1)..inner.IndexOf("endsolid", StringComparison.Ordinal)];
        return Encoding.ASCII.GetBytes(outer.Replace("endsolid box", body + "endsolid box", StringComparison.Ordinal));
    }

    // ----- Cut, Join, Intersect

    [Fact]
    public async Task A_closed_STL_cut_by_a_box_is_a_solid_with_the_box_taken_away()
    {
        var mesh = Mesh("box.stl", ImportTests.BoxStl(), node: "bracket");
        var box = Box(4, 4, 100);
        var cut = Boolean("op.cut", mesh, Ref(box));
        var results = await Run(mesh, box, cut);
        var part = Assert.IsType<PartValue>(results[cut.Id]);
        // The STL's box is 10 × 20 × 30 from the origin; the tool's 4 × 4 column at the origin takes a 2 × 2 corner.
        Assert.Equal(6000 - (2 * 2 * 30), part.Part.Volume, 6);
        Assert.IsType<MeshValue>(results[mesh.Id]); // the mesh itself is still a mesh, shown as its triangles

        // And the other way about: the mesh as the tool.
        var plate = Box(40, 40, 10, "base");
        var holed = Boolean("op.cut", plate, Ref(mesh));
        var after = await Run(mesh, plate, holed);
        Assert.Equal((40 * 40 * 10) - (10 * 20 * 10), Assert.IsType<PartValue>(after[holed.Id]).Part.Volume, 6);
    }

    [Fact]
    public async Task An_open_STL_as_a_Cut_tool_is_refused_on_the_Cut_naming_the_mesh_its_node_and_its_file()
    {
        var mesh = Mesh("holed.stl", ImportTests.BoxStl(without: 0), node: "broken");
        var plate = Box(40, 40, 10, "base");
        var cut = Boolean("op.cut", plate, Ref(mesh));
        var results = await Run(mesh, plate, cut);
        Assert.IsType<MeshValue>(results[mesh.Id]); // a fine mesh, with its hole warned of where it is imported
        var error = Assert.IsType<ErrorValue>(results[cut.Id]);
        Assert.Equal("swarf.mesh-open", error.Code);
        Assert.Equal("Cut can't take the mesh \"broken\" (holed.stl) as a solid: it isn't closed (3 open edges), so it bounds no inside.", error.Message);
        Assert.Equal("tool", error.Input);
        Assert.NotNull(error.Try);
        Assert.NotNull(error.Detail); // Kerf's words below, never in place of Swarf's
    }

    [Fact]
    public async Task An_STL_with_a_flipped_triangle_is_cut_with_it_turned_round_and_said_on_the_cut_and_beside_its_volume()
    {
        var mesh = Mesh("flipped.stl", ImportTests.BoxStl(flipped: 3), node: "lid");
        var box = Box(4, 4, 100);
        var cut = Boolean("op.cut", mesh, Ref(box));
        var results = await Run(mesh, box, cut);
        var part = Assert.IsType<PartValue>(results[cut.Id]);
        Assert.Equal(6000 - 120, part.Part.Volume, 6);
        var turned = Assert.Single(part.Warnings, w => w.Code == "swarf.mesh-flipped");
        Assert.Equal("1 triangle of the mesh \"lid\" (flipped.stl) faced against its neighbours; Cut took it turned round.", turned.Message);

        // The mesh's volume is Kerf's, with what Kerf turned round said beside it, never a bare figure (the owner, 4 December).
        var value = Assert.IsType<MeshValue>(results[mesh.Id]);
        Assert.Equal(6000, value.Health.Volume!.Value, 6);
        Assert.Equal("6,000 mm³ (1 triangle turned round to face out)", value.Health.VolumeSaid);
        Assert.Contains("6,000 mm³ (1 triangle turned round to face out)", value.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_inside_out_STL_is_taken_turned_round_and_said()
    {
        var mesh = Mesh("inside.stl", ImportTests.BoxStl(inside: true));
        var solid = Graphs.Node.Create(BuiltIn.MeshSolidId, 1, ("mesh", Ref(mesh)));
        var results = await Run(mesh, solid);
        var part = Assert.IsType<PartValue>(results[solid.Id]);
        Assert.Equal(6000, part.Part.Volume, 6);
        var said = Assert.Single(part.Warnings, w => w.Code == "swarf.mesh-inside-out");
        Assert.StartsWith("The mesh (inside.stl) was inside out", said.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_hollow_STL_is_a_solid_with_its_cavity()
    {
        var mesh = Mesh("hollow.stl", Hollow());
        var solid = Graphs.Node.Create(BuiltIn.MeshSolidId, 1, ("mesh", Ref(mesh)));
        var box = Box(4, 4, 100);
        var cut = Boolean("op.cut", mesh, Ref(box));
        var results = await Run(mesh, solid, box, cut);
        Assert.Equal(1000 - 64, Assert.IsType<PartValue>(results[solid.Id]).Part.Volume, 6);
        Assert.Equal(1000 - 64, Assert.IsType<MeshValue>(results[mesh.Id]).Health.Volume!.Value, 6);
        // The column at the origin takes a 2 × 2 × 10 corner, clear of the cavity.
        Assert.Equal(1000 - 64 - 40, Assert.IsType<PartValue>(results[cut.Id]).Part.Volume, 6);
    }

    [Fact]
    public async Task Two_STLs_touching_face_to_face_join_into_one_solid()
    {
        var a = Mesh("a.stl", ImportTests.BoxStl(10, 10, 10));
        var b = Mesh("b.stl", ImportTests.BoxStl(10, 10, 10));
        var moved = Graphs.Node.Create("op.move", 1, ("shape", Ref(b)), ("by", new Literal(new VectorValue(10, 0, 0))));
        var join = Boolean("op.join", a, Ref(moved));
        var results = await Run(a, b, moved, join);
        var part = Assert.IsType<PartValue>(results[join.Id]);
        Assert.Equal(2000, part.Part.Volume, 6);
        Assert.Single(part.Part.Solids());
    }

    [Fact]
    public async Task An_STL_in_inches_is_cut_at_its_true_size()
    {
        var mesh = Mesh("inch.stl", ImportTests.BoxStl(1, 1, 1), unit: "in");
        var box = Box(25.4, 25.4, 100);
        var intersect = Boolean("op.intersect", mesh, Ref(box));
        var results = await Run(mesh, box, intersect);
        // The column, centred on the origin, keeps the quarter of the inch cube that lies on its side.
        Assert.Equal(12.7 * 12.7 * 25.4, Assert.IsType<PartValue>(results[intersect.Id]).Part.Volume, 6);
    }

    [Fact]
    public async Task A_3MF_of_two_bodies_is_cut_and_Mesh_to_solid_names_each_solid_by_its_body()
    {
        var bytes = ThreeMf(Model(BoxObject(1, 10, 10, 10, "base") + BoxObject(2, 5, 5, 5, "peg"), "<item objectid=\"1\"/><item objectid=\"2\" transform=\"1 0 0 0 1 0 0 0 1 20 0 0\"/>"));
        var mesh = Mesh("pair.3mf", bytes);
        var solid = Graphs.Node.Create(BuiltIn.MeshSolidId, 1, ("mesh", Ref(mesh)));
        var box = Box(2, 2, 100);
        var cut = Boolean("op.cut", mesh, Ref(box));
        var results = await Run(mesh, solid, box, cut);
        var made = Assert.IsType<PartValue>(results[solid.Id]);
        Assert.Equal(1125, made.Part.Volume, 6);
        Assert.Equal(["base", "peg"], made.BodyNames.Order());
        Assert.Equal(1125 - 10, Assert.IsType<PartValue>(results[cut.Id]).Part.Volume, 6);

        // Bodies that overlap are each an object of its own to Kerf, so each is a solid and their volumes sum, as solids in
        // a part do (Kerf's decision 3807); taken as one object, their crossing triangles would refuse it.
        var overlapping = Mesh("overlap.3mf", ThreeMf(Model(BoxObject(1, 10, 10, 10, "a") + BoxObject(2, 10, 10, 10, "b"), "<item objectid=\"1\"/><item objectid=\"2\" transform=\"1 0 0 0 1 0 0 0 1 5 5 5\"/>")));
        var both = Graphs.Node.Create(BuiltIn.MeshSolidId, 1, ("mesh", Ref(overlapping)));
        var two = Assert.IsType<PartValue>((await Run(overlapping, both))[both.Id]);
        Assert.Equal(2, two.Part.Solids().Count);
        Assert.Equal(["a", "b"], two.BodyNames.Order());
    }

    [Fact]
    public async Task A_3MF_whose_cavity_is_an_object_of_its_own_facing_in_is_hollow_as_glTF_primitives_split_are()
    {
        // The cavity as its own object, its triangles facing in: Kerf gathers it with the body round it (its decision 3808),
        // as it does a glTF's primitives split; Swarf gives each 3MF body to Kerf as its own, so the same rule holds.
        var inward = BoxObject(2, 4, 4, 4, "cavity").Replace("v2=\"", "vX=\"", StringComparison.Ordinal).Replace("v3=\"", "v2=\"", StringComparison.Ordinal).Replace("vX=\"", "v3=\"", StringComparison.Ordinal);
        var bytes = ThreeMf(Model(BoxObject(1, 10, 10, 10, "shell") + inward, "<item objectid=\"1\"/><item objectid=\"2\" transform=\"1 0 0 0 1 0 0 0 1 3 3 3\"/>"));
        var mesh = Mesh("hollow.3mf", bytes);
        var solid = Graphs.Node.Create(BuiltIn.MeshSolidId, 1, ("mesh", Ref(mesh)));
        var results = await Run(mesh, solid);
        var made = Assert.IsType<PartValue>(results[solid.Id]);
        Assert.Equal(936, made.Part.Volume, 6);
        Assert.Single(made.Part.Solids());
        Assert.Equal(["shell"], made.BodyNames);
    }

    [Fact]
    public async Task A_list_of_tools_takes_each_mesh_as_its_solid_and_names_the_item_that_bounds_none()
    {
        var good = Mesh("good.stl", ImportTests.BoxStl(2, 2, 100));
        var bad = Mesh("bad.stl", ImportTests.BoxStl(without: 5));
        var plate = Box(40, 40, 10, "base");
        var both = Graphs.Node.Create(Flow.List, 1).WithName("pegs").WithBlocks(Block.Of("items", good, bad));
        var cut = Boolean("op.cut", plate, Ref(both));
        var error = Assert.IsType<ErrorValue>((await Run(plate, both, cut))[cut.Id]);
        Assert.Equal("swarf.mesh-open", error.Code);
        Assert.StartsWith("Cut can't take item 1 of \"pegs\" (numbered from 0), the mesh (bad.stl), as a solid", error.Message, StringComparison.Ordinal);

        var one = Graphs.Node.Create(Flow.List, 1).WithName("peg").WithBlocks(Block.Of("items", good));
        var made = await Run(plate, one, Boolean("op.cut", plate, Ref(one)) is var cutOne ? cutOne : null!);
        Assert.Equal((40 * 40 * 10) - (2 * 2 * 10), Assert.IsType<PartValue>(made[cutOne.Id]).Part.Volume, 6);
    }

    // ----- A Result's target, a pattern, a mirror, a Hole

    [Fact]
    public async Task A_mesh_in_a_pattern_is_copied_as_its_solid()
    {
        var mesh = Mesh("peg.stl", ImportTests.BoxStl(5, 5, 5));
        var row = Graphs.Node.Create("op.pattern-line", 1, ("shape", Ref(mesh)), ("count", Plain(3)), ("spacing", Mm(10)), ("result", Choice("new")));
        var results = await Run(mesh, row);
        var part = Assert.IsType<PartValue>(results[row.Id]);
        Assert.Equal(3 * 125, part.Part.Volume, 6);
        Assert.Equal(3, part.Part.Solids().Count);
    }

    [Fact]
    public async Task A_mesh_mirrored_is_mirrored_as_its_solid()
    {
        var mesh = Mesh("half.stl", ImportTests.BoxStl(5, 10, 10));
        var mirror = Graphs.Node.Create("op.mirror", 1, ("shape", Ref(mesh)), ("plane", PlaneOf("YZ")));
        var results = await Run(mesh, mirror);
        var part = Assert.IsType<PartValue>(results[mirror.Id]);
        Assert.Equal(500, part.Part.Volume, 6); // a new solid, by default here: the half mirrored across X
        Assert.Equal(-5, ((Kerf.Topology.Shape)part.Part).Bounds().Value.Minimum.X, 6);
    }

    [Fact]
    public async Task A_Hole_drills_an_STL_as_its_solid()
    {
        // A maker's commonest repair (the coordinator, 4 December 2026): a hole into a printed part's STL, from its top.
        var mesh = Mesh("box.stl", ImportTests.BoxStl(), node: "part");
        var hole = Graphs.Node.Create("op.hole", Registry.Default.Find("op.hole")!.Version, ("at", new Literal(new VectorValue(5, 10, 30))), ("target", Ref(mesh)),
            ("kind", Choice("plain")), ("size", Choice("custom")), ("diameter", Mm(4)));
        var results = await Run(mesh, hole);
        Assert.True(results[hole.Id] is PartValue, $"{results[hole.Id].Summary} {(results[hole.Id] as ErrorValue)?.Code} {(results[hole.Id] as ErrorValue)?.Detail}");
        var part = Assert.IsType<PartValue>(results[hole.Id]);
        output.WriteLine(part.Summary);
        // A 4 mm hole right through the 30 mm height.
        Assert.Equal(6000 - (Math.PI * 4 * 30), part.Part.Volume, 3);
        Assert.Single(part.Part.Solids());
    }

    [Fact]
    public void Inputs_that_cut_join_or_copy_take_a_mesh_and_those_that_work_on_a_solids_own_edges_do_not()
    {
        string[] taking = ["op.join/target", "op.join/tool", "op.cut/target", "op.cut/tool", "op.intersect/target", "op.intersect/tool", "op.extrude/target", "op.extrude/of", "op.revolve/target",
                           "op.loft/target", "op.sweep/target", "op.thicken/target", "op.enclose/target", "op.mirror/shape", "op.mirror/target", "op.pattern-line/shape", "op.pattern-circle/shape",
                           "op.pattern-path/shape", "op.pattern-line/target", "op.pattern-circle/target", "op.pattern-path/target", "op.hole/target",
                           "sketch.section/shape"];
        foreach (var path in taking)
        {
            var (op, name) = (path[..path.IndexOf('/', StringComparison.Ordinal)], path[(path.IndexOf('/', StringComparison.Ordinal) + 1)..]);
            Assert.True(Registry.Default[op].Parameter(name)!.Accepts(ValueKind.Mesh), path);
        }

        Assert.DoesNotContain(Registry.Default.All.SelectMany(o => o.Parameters.Where(p => p.MeshAsSolid).Select(p => $"{o.Id}/{p.Name}")), p => !taking.Contains(p));
        Assert.False(Registry.Default["op.scale"].Parameters.First(p => p.Kind == ValueKind.Part).Accepts(ValueKind.Mesh));
    }

    [Fact]
    public async Task An_extrusion_goes_up_to_the_next_face_of_a_mesh_given_for_Of()
    {
        // The box stands on the plane over (0, 0) to (10, 20): a 4 by 4 profile 50 below its middle goes 50 up to it.
        var mesh = Mesh("box.stl", ImportTests.BoxStl(), node: "part");
        var (square, below) = (Rect(4, 4), Vector(5, 10, -50));
        var profile = Node("op.move", ("shape", Ref(square)), ("by", below));
        var pillar = Node("op.extrude", ("profile", Ref(profile)), ("extent", Choice("up-to-next")), ("result", Choice("new")), ("of", Ref(mesh)));
        var made = Assert.IsType<PartValue>((await new Evaluator().Evaluate(Graph.Of(mesh, square, profile, pillar), Token))[pillar.Id]);
        Assert.Equal(4 * 4 * 50, made.Part.Volume, 6);
    }

    // ----- Kept once, never stale

    [Fact]
    public async Task A_mesh_taken_by_several_nodes_is_made_a_solid_once_and_a_changed_file_never_reuses_the_old_solid()
    {
        var mesh = Mesh("box.stl", ImportTests.BoxStl(), node: "part");
        var (a, b) = (Box(2, 2, 100), Box(4, 4, 100));
        var (one, two) = (Boolean("op.cut", mesh, Ref(a)), Boolean("op.cut", mesh, Ref(b)));
        var evaluator = new Evaluator();
        var results = await evaluator.Evaluate(Graph.Of(mesh, a, b, one, two), Token);
        Assert.Equal(6000 - 30, Assert.IsType<PartValue>(results[one.Id]).Part.Volume, 6);
        Assert.Equal(6000 - 120, Assert.IsType<PartValue>(results[two.Id]).Part.Volume, 6);
        Assert.Equal(1, MeshTaken.TimesMade(Assert.IsType<MeshValue>(results[mesh.Id]).Mesh));

        // The file taken again with new content (Take the new file, a reload): its triangles are new, so is its solid.
        var bigger = mesh.WithArgument("file", new Literal(ImportFiles.Embedded("box.stl", ImportTests.BoxStl(10, 20, 40))));
        var again = await evaluator.Evaluate(Graph.Of(bigger, a, b, one, two), Token);
        Assert.Equal(8000 - 40, Assert.IsType<PartValue>(again[one.Id]).Part.Volume, 6);
    }

    [Fact]
    public async Task A_cut_of_a_mesh_is_worked_out_once_however_often_the_graph_is_run_and_whatever_else_is_edited()
    {
        // The reviewer's probe: the Cut missed the evaluator's cache every run, as the mesh's solid was a new part each time,
        // so any edit anywhere made a long Boolean again. The same triangles now give the same part, and the cut is kept.
        var mesh = Mesh("box.stl", ImportTests.BoxStl(), node: "part");
        var column = Box(4, 4, 100);
        var cut = Boolean("op.cut", mesh, Ref(column));
        var other = Box(3, 3, 3);
        var evaluator = new Evaluator();
        var first = await evaluator.Evaluate(Graph.Of(mesh, column, cut, other), Token);
        var computed = evaluator.Computations;
        var again = await evaluator.Evaluate(Graph.Of(mesh, column, cut, other), Token);
        Assert.Equal(computed, evaluator.Computations);
        Assert.Same(Assert.IsType<PartValue>(first[cut.Id]).Part, Assert.IsType<PartValue>(again[cut.Id]).Part);

        // An edit to a box nothing of the cut's uses: that box alone is worked out again.
        var edited = await evaluator.Evaluate(Graph.Of(mesh, column, cut, other.WithArgument("length", Mm(5))), Token);
        Assert.Equal(computed + 1, evaluator.Computations);
        Assert.Same(Assert.IsType<PartValue>(first[cut.Id]).Part, Assert.IsType<PartValue>(edited[cut.Id]).Part);
        // And its warnings are the same each time: said by the node's work, kept with it.
        Assert.Equal(first[cut.Id].Warnings, edited[cut.Id].Warnings);

        // Every taker of one mesh, whatever it is, is given the one part: so whatever is worked out from it is found again.
        var value = Assert.IsType<MeshValue>(first[mesh.Id]);
        Assert.Same(Assert.IsType<PartValue>(MeshTaken.Of(value, "\"part\"", "Cut")).Part, Assert.IsType<PartValue>(MeshTaken.Of(value, null, "Mirror")).Part);
    }

    [Fact]
    public void A_triangle_numbered_across_a_3MF_s_bodies_is_placed_in_its_own_body()
    {
        // Kerf numbers from 1 across the bodies; each body's first triangle, from 0, is where it starts: 12 and 12 here.
        Assert.Equal(0, MeshTaken.BodyAt([0, 12], 1));
        Assert.Equal(0, MeshTaken.BodyAt([0, 12], 12));
        Assert.Equal(1, MeshTaken.BodyAt([0, 12], 13));
        Assert.Equal(1, MeshTaken.BodyAt([0, 12], 24));
    }

    [Fact]
    public async Task A_flipped_mesh_in_a_list_of_tools_is_said_on_the_cut()
    {
        var flipped = Mesh("flipped.stl", ImportTests.BoxStl(2, 2, 100, flipped: 3));
        var plate = Box(40, 40, 10, "base");
        var tools = Graphs.Node.Create(Flow.List, 1).WithName("pegs").WithBlocks(Block.Of("items", flipped));
        var cut = Boolean("op.cut", plate, Ref(tools));
        var part = Assert.IsType<PartValue>((await Run(plate, tools, cut))[cut.Id]);
        var said = Assert.Single(part.Warnings, w => w.Code == "swarf.mesh-flipped");
        Assert.Contains("item 0 of \"pegs\" (numbered from 0), the mesh (flipped.stl),", said.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_3MF_whose_cavity_is_a_body_of_its_own_measures_as_its_solid_and_says_it_is_hollow()
    {
        var inward = BoxObject(2, 4, 4, 4, "cavity").Replace("v2=\"", "vX=\"", StringComparison.Ordinal).Replace("v3=\"", "v2=\"", StringComparison.Ordinal).Replace("vX=\"", "v3=\"", StringComparison.Ordinal);
        var mesh = Mesh("hollow.3mf", ThreeMf(Model(BoxObject(1, 10, 10, 10, "shell") + inward, "<item objectid=\"1\"/><item objectid=\"2\" transform=\"1 0 0 0 1 0 0 0 1 3 3 3\"/>")));
        var value = Assert.IsType<MeshValue>((await Run(mesh))[mesh.Id]);
        // The mesh's own figure, measured as Kerf makes its solid: one figure for what is shown and what a Cut takes.
        Assert.Equal(936, value.Health.Volume!.Value, 6);
        Assert.Null(value.Health.VolumeTurned);
        Assert.Contains("hollow (1 cavity inside)", value.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("separate pieces", value.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain(value.Warnings, w => w.Code == "swarf.mesh-inside-out");

        // A 3MF with a flipped body: what Kerf turned round is said beside the bodies' figure.
        var flippedBody = BoxObject(1, 10, 10, 10, "lid").Replace("<triangle v1=\"0\" v2=\"2\" v3=\"1\"/>", "<triangle v1=\"0\" v2=\"1\" v3=\"2\"/>", StringComparison.Ordinal);
        var pair = Mesh("pair.3mf", ThreeMf(Model(flippedBody + BoxObject(2, 5, 5, 5, "peg"), "<item objectid=\"1\"/><item objectid=\"2\" transform=\"1 0 0 0 1 0 0 0 1 20 0 0\"/>")));
        var two = Assert.IsType<MeshValue>((await Run(pair))[pair.Id]);
        Assert.Equal(1125, two.Health.Volume!.Value, 6);
        Assert.Equal("1 triangle turned round to face out", two.Health.VolumeTurned);
    }

    [Fact]
    public async Task A_3MF_body_s_triangle_with_two_corners_at_one_point_is_left_out_of_its_solid_and_said()
    {
        // Kerf leaves it out as it takes the body (exchange.triangles-dropped): said, naming the body, never dropped quietly.
        var body = BoxObject(1, 10, 10, 10, "lid").Replace("</triangles>", "<triangle v1=\"0\" v2=\"0\" v3=\"1\"/></triangles>", StringComparison.Ordinal);
        var mesh = Mesh("lid.3mf", ThreeMf(Model(body + BoxObject(2, 5, 5, 5, "peg"), "<item objectid=\"1\"/><item objectid=\"2\" transform=\"1 0 0 0 1 0 0 0 1 20 0 0\"/>")));
        var solid = Graphs.Node.Create(BuiltIn.MeshSolidId, 1, ("mesh", Ref(mesh)));
        var results = await Run(mesh, solid);
        var made = results[solid.Id];
        output.WriteLine(made.Summary);
        var part = Assert.IsType<PartValue>(made);
        Assert.Equal(1125, part.Part.Volume, 6);
        var said = Assert.Single(part.Warnings, w => w.Code == "swarf.mesh-triangles-dropped");
        Assert.Contains("its body lid", said.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_hollow_STL_says_it_is_hollow_never_two_separate_pieces()
    {
        var value = Assert.IsType<MeshValue>((await Run(Mesh("hollow.stl", Hollow()) is var m ? m : null!))[m.Id]);
        Assert.Equal(1, value.Health.Cavities);
        Assert.Contains("hollow (1 cavity inside)", value.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("separate pieces", value.Summary, StringComparison.Ordinal);
        Assert.True(value.Health.Sound);
    }

    // ----- Named by the node it came from as the graph is now, never by what the cache remembers

    [Fact]
    public async Task A_refusal_a_warning_and_a_list_item_name_the_mesh_node_as_it_is_now_after_a_rename_and_for_each_of_two_imports()
    {
        // The re-review's probe: the cached work named the node it first met, so a rename, or a second import of the same
        // file with its own Cut, said the first node's name. The cut itself is never worked out again for a rename.
        var open = ImportTests.BoxStl(without: 0);
        var flipped = ImportTests.BoxStl(2, 2, 100, flipped: 3);
        var plate = Box(40, 40, 10, "base");
        var broken = Mesh("holed.stl", open, node: "broken");
        var turned = Mesh("flipped.stl", flipped, node: "peg");
        var pegs = Graphs.Node.Create(Flow.List, 1).WithName("pegs").WithBlocks(Block.Of("items", Mesh("flipped.stl", flipped, node: "inner")));
        var (refuse, warn, listed) = (Boolean("op.cut", plate, Ref(broken)), Boolean("op.cut", plate, Ref(turned)), Boolean("op.cut", plate, Ref(pegs)));
        var evaluator = new Evaluator();
        async Task<IReadOnlyDictionary<NodeId, Value>> Of(params Graphs.Node[] nodes) => await evaluator.Evaluate(Graph.Of(nodes), Token);

        var before = await Of(plate, broken, turned, pegs, refuse, warn, listed);
        Assert.StartsWith("Cut can't take the mesh \"broken\" (holed.stl)", Assert.IsType<ErrorValue>(before[refuse.Id]).Message, StringComparison.Ordinal);
        Assert.StartsWith("1 triangle of the mesh \"peg\" (flipped.stl)", Assert.Single(before[warn.Id].Warnings, w => w.Code == "swarf.mesh-flipped").Message, StringComparison.Ordinal);
        Assert.StartsWith("1 triangle of item 0 of \"pegs\" (numbered from 0)", Assert.Single(before[listed.Id].Warnings, w => w.Code == "swarf.mesh-flipped").Message, StringComparison.Ordinal);
        var computed = evaluator.Computations;

        // Renamed: the same triangles, so nothing is worked out again, and the words name each node as it is now.
        var after = await Of(plate, broken.WithName("lid"), turned.WithName("pin"), pegs.WithName("studs"), refuse, warn, listed);
        Assert.Equal(computed, evaluator.Computations);
        Assert.StartsWith("Cut can't take the mesh \"lid\" (holed.stl)", Assert.IsType<ErrorValue>(after[refuse.Id]).Message, StringComparison.Ordinal);
        Assert.StartsWith("1 triangle of the mesh \"pin\" (flipped.stl)", Assert.Single(after[warn.Id].Warnings, w => w.Code == "swarf.mesh-flipped").Message, StringComparison.Ordinal);
        Assert.StartsWith("1 triangle of item 0 of \"studs\" (numbered from 0)", Assert.Single(after[listed.Id].Warnings, w => w.Code == "swarf.mesh-flipped").Message, StringComparison.Ordinal);

        // Two imports of one file, each with its own Cut: each names its own node.
        var other = Mesh("holed.stl", open, node: "other");
        var second = Boolean("op.cut", plate, Ref(other));
        var both = await Of(plate, broken, other, refuse, second);
        Assert.Contains("the mesh \"broken\"", Assert.IsType<ErrorValue>(both[refuse.Id]).Message, StringComparison.Ordinal);
        Assert.Contains("the mesh \"other\"", Assert.IsType<ErrorValue>(both[second.Id]).Message, StringComparison.Ordinal);
        Assert.DoesNotContain(both.Values.SelectMany(v => v.Warnings.Select(w => w.Message).Append(v.Summary)), t => t.Contains('\u0001', StringComparison.Ordinal));
    }

    // A UV sphere of about 2 × rings × segments triangles, 20 mm across, as binary STL: slow enough to make a solid of to
    // be caught making it.
    private static byte[] Sphere(int rings, int segments)
    {
        var p = new List<(double X, double Y, double Z)> { (0, 0, 20) };
        for (var i = 1; i < rings; i++)
        {
            for (var j = 0; j < segments; j++)
            {
                var (th, ph) = (Math.PI * i / rings, 2 * Math.PI * j / segments);
                p.Add((20 * Math.Sin(th) * Math.Cos(ph), 20 * Math.Sin(th) * Math.Sin(ph), 20 * Math.Cos(th)));
            }
        }

        p.Add((0, 0, -20));
        int V(int i, int j) => 1 + ((i - 1) * segments) + (j % segments);
        var t = new List<(int, int, int)>();
        for (var j = 0; j < segments; j++)
        {
            t.Add((0, V(1, j), V(1, j + 1)));
            t.Add((p.Count - 1, V(rings - 1, j + 1), V(rings - 1, j)));
        }

        for (var i = 1; i < rings - 1; i++)
        {
            for (var j = 0; j < segments; j++)
            {
                t.Add((V(i, j), V(i + 1, j), V(i + 1, j + 1)));
                t.Add((V(i, j), V(i + 1, j + 1), V(i, j + 1)));
            }
        }

        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(new byte[80]);
        w.Write((uint)t.Count);
        foreach (var (a, b, c) in t)
        {
            w.Write(0f);
            w.Write(0f);
            w.Write(0f);
            foreach (var k in new[] { a, b, c })
            {
                w.Write((float)p[k].X);
                w.Write((float)p[k].Y);
                w.Write((float)p[k].Z);
            }

            w.Write((ushort)0);
        }

        w.Flush();
        return stream.ToArray();
    }

    [Fact]
    public async Task A_node_waiting_for_another_to_make_the_same_mesh_s_solid_stops_when_asked()
    {
        var mesh = Mesh("sphere.stl", Sphere(100, 250));
        var value = Assert.IsType<MeshValue>((await Run(mesh))[mesh.Id]);
        using var making = new CancellationTokenSource();
        var first = Task.Run(() =>
        {
            using (Kerf.Cancellation.Use(making.Token))
            {
                return MeshTaken.Of(value, null, "Cut");
            }
        }, Token);
        await Task.Delay(300, Token); // the first holds the mesh's gate, making its solid (about a second or more)

        using var waiting = new CancellationTokenSource(200);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var second = Task.Run(() =>
        {
            using (Kerf.Cancellation.Use(waiting.Token))
            {
                return MeshTaken.Of(value, null, "Join");
            }
        }, Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second);
        var stopped = clock.Elapsed;
        Assert.False(first.IsCompleted, "the first finished before the second was stopped, so this proves nothing: make the mesh larger");
        output.WriteLine($"stopped {stopped.TotalMilliseconds:0} ms after it began waiting");
        Assert.True(stopped < TimeSpan.FromSeconds(1 * Machine.Slower), $"{stopped.TotalMilliseconds:0} ms");
        await making.CancelAsync();
        try
        {
            await first;
        }
        catch (OperationCanceledException)
        {
        }

        Assert.Equal(1, MeshTaken.TimesMade(value.Mesh)); // the waiting node never made it a second time
    }

    // ----- The merging of flat triangles: past 0.001 mm a warning, below it a note whose figures are its detail

    [Theory]
    [InlineData(0.002, false)]
    [InlineData(0.0005, true)]
    public async Task Faces_merged_past_a_thousandth_are_warned_and_below_it_noted(double off, bool note)
    {
        // A box 10 m across, its top's corner raised: Kerf's planar tolerance there is 2^-22 of 10,000 mm, about 0.0024 mm,
        // so the corner's triangles are merged into the top, which then carries a tolerance of the corner's height.
        var stl = Encoding.ASCII.GetString(ImportTests.BoxStl(10_000, 10_000, 10_000)).Replace("vertex 10000 10000 10000",
            string.Create(CultureInfo.InvariantCulture, $"vertex 10000 10000 {10_000 + off}"), StringComparison.Ordinal);
        var mesh = Mesh("big.stl", Encoding.ASCII.GetBytes(stl), node: "slab");
        var solid = Graphs.Node.Create(BuiltIn.MeshSolidId, 1, ("mesh", Ref(mesh)));
        var results = await Run(mesh, solid);
        var part = Assert.IsType<PartValue>(results[solid.Id]);
        var merged = Assert.Single(part.Warnings, w => w.Code == "swarf.mesh-faces-merged");
        output.WriteLine($"{merged.Message} / {merged.Detail}");
        Assert.Equal(note, merged.Note);
        if (note)
        {
            Assert.Contains("within 0.001 mm", merged.Message, StringComparison.Ordinal);
            Assert.Contains("off its plane by up to", merged.Detail ?? "", StringComparison.Ordinal); // the figures, in the detail only
        }
        else
        {
            Assert.Contains("more than Swarf's 0.001 mm", merged.Message, StringComparison.Ordinal);
        }
    }

    // ----- STEP

    [Fact]
    public async Task A_closed_mesh_is_written_to_STEP_as_its_solid_and_an_open_one_refuses_the_file_naming_it()
    {
        var mesh = Mesh("box.stl", ImportTests.BoxStl(), node: "bracket");
        var graph = Graph.Of(mesh);
        var results = await new Evaluator { Caches = false }.Evaluate(graph, Token);
        var file = ShapeExport.Write(graph, results, ShapeFormat.Step, mesh.Id, Token);
        Assert.Equal(1, file.Bodies);
        var back = Importers.ImportStep(new MemoryStream(file.Data), cancellationToken: Token);
        Assert.Equal(6000, ((Kerf.Topology.Shape)back.Value).Volume, 6);

        var open = Mesh("holed.stl", ImportTests.BoxStl(without: 0), node: "broken");
        var openGraph = Graph.Of(open);
        var openResults = await new Evaluator { Caches = false }.Evaluate(openGraph, Token);
        // What Kerf turned round is said with the file.
        var flipped = Mesh("flipped.stl", ImportTests.BoxStl(flipped: 3), node: "lid");
        var flippedGraph = Graph.Of(flipped);
        var flippedFile = ShapeExport.Write(flippedGraph, await new Evaluator { Caches = false }.Evaluate(flippedGraph, Token), ShapeFormat.Step, flipped.Id, Token);
        Assert.Contains(flippedFile.Warnings, w => w.Code == "swarf.mesh-flipped");

        var refused = Assert.Throws<ShapeExportException>(() => ShapeExport.Write(openGraph, openResults, ShapeFormat.Step, open.Id, Token));
        output.WriteLine(refused.Message);
        Assert.Equal("swarf.mesh-open", refused.Code);
        Assert.Contains("A STEP file can't take the mesh \"broken\" (holed.stl) as a solid", refused.Message, StringComparison.Ordinal);
        Assert.StartsWith("Leave that node out of the export, or mend the mesh.", refused.Try, StringComparison.Ordinal);
    }

    // ----- The exported C#

    [Fact]
    public async Task The_exported_code_takes_a_mesh_as_its_solid_as_the_graph_does()
    {
        var cases = new List<(string What, Graph Graph, Value? Expected)>();
        async Task Add(string what, params Graphs.Node[] nodes)
        {
            var graph = Graph.Of(nodes);
            var results = await new Evaluator { Caches = false }.Evaluate(graph, Token);
            cases.Add((what, graph, ExportSweep.Expected(graph, results)));
        }

        var stl = Mesh("box.stl", ImportTests.BoxStl(), node: "bracket");
        var column = Box(4, 4, 100);
        await Add("an STL cut by a box", stl, column, Boolean("op.cut", stl, Ref(column)));
        var plate = Box(40, 40, 10, "base");
        await Add("a plate cut by an STL", stl, plate, Boolean("op.cut", plate, Ref(stl)));
        var open = Mesh("holed.stl", ImportTests.BoxStl(without: 0), node: "broken");
        await Add("an open STL as a tool", open, plate, Boolean("op.cut", plate, Ref(open)));
        var flipped = Mesh("flipped.stl", ImportTests.BoxStl(flipped: 3));
        await Add("a flipped STL cut", flipped, column, Boolean("op.cut", flipped, Ref(column)));
        var pair = Mesh("pair.3mf", ThreeMf(Model(BoxObject(1, 10, 10, 10, "base") + BoxObject(2, 5, 5, 5, "peg"), "<item objectid=\"1\"/><item objectid=\"2\" transform=\"1 0 0 0 1 0 0 0 1 20 0 0\"/>")));
        await Add("a 3MF of two bodies cut", pair, column, Boolean("op.cut", pair, Ref(column)));
        await Add("a 3MF made a solid", pair, Graphs.Node.Create(BuiltIn.MeshSolidId, 1, ("mesh", Ref(pair))));
        await Add("an STL in a pattern", stl, Graphs.Node.Create("op.pattern-line", 1, ("shape", Ref(stl)), ("count", Plain(3)), ("spacing", Mm(30)), ("result", Choice("new"))));
        var moved = Graphs.Node.Create("op.move", 1, ("shape", Ref(stl)), ("by", new Literal(new VectorValue(3, 0, 0))));
        await Add("an STL moved, then cut", stl, moved, column, Boolean("op.cut", moved, Ref(column)));

        var words = new List<IReadOnlyList<string>>();
        var built = ExportSweep.Build([.. cases.Select(c => CSharpExport.Export(c.Graph))], null, words: words);
        for (var i = 0; i < cases.Count; i++)
        {
            output.WriteLine($"{cases[i].What}: the graph gives {(cases[i].Expected is ErrorValue e ? e.Code : cases[i].Expected?.Summary)}");
            Assert.True(ExportSweep.Same(cases[i].Expected, built[i], out var why), $"{cases[i].What}: {why}");
        }

        // The words too, not only the codes: the code refuses and warns as the node does.
        var open0 = Assert.IsType<ErrorValue>(cases[2].Expected);
        Assert.Equal("swarf.mesh-open", open0.Code);
        Assert.Equal($"{open0.Code}: {open0.Message}", Refusal(built[2])?.Message);
        var turned = Assert.Single(cases[3].Expected!.Warnings, w => w.Code == "swarf.mesh-flipped");
        Assert.Contains($"{turned.Code}: {turned.Message}", words[3]);
    }

    // The program's own refusal (its Refused, written into it), however it was wrapped as it was thrown.
    private static Exception? Refusal(object? built)
    {
        for (var e = built as Exception; e is not null; e = e.InnerException)
        {
            if (e.GetType().Name == "Refused")
            {
                return e;
            }
        }

        return null;
    }
}
