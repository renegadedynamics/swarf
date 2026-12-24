using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.Asm;
using static Kerf.Swarf.Core.Tests.Jointed;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// An assembly as a part of another (C36; step 19 of docs/kerf-features.md): one rigid thing, held together by its own joints and moved whole by
/// the outer's. Where each shape comes to is held to the tests' own sums, and the exported code to the graph.
/// </summary>
public sealed class SubAssemblyTests
{
    // A hinge: a leaf 20 × 10 × 2 standing on the origin, and a flap 20 × 10 × 2 on top of it, turned about the leaf's top by a joint.
    private static readonly Node Plate = Node("part.box", ("length", Mm(20)), ("width", Mm(10)), ("height", Mm(2))).Named("plate");
    private static readonly Node Door = Node("part.box", ("length", Mm(8)), ("width", Mm(8)), ("height", Mm(3))).Named("door panel");
    private static readonly Node Leaf = Part("leaf", Ref(Plate)), Flap = Part("flap", Ref(Plate), ByJoints);
    private static readonly Node LeafTop = Frame("leaf top", Leaf, Top), FlapUnder = Frame("flap under", Flap, Bottom);

    private static Node Hinge(params (string, Argument)[] turn) => Assembly("hinge", Leaf, Flap, LeafTop, FlapUnder, Joint("turn", "revolute", FlapUnder, LeafTop, turn));

    private static AssemblyValue Of(IReadOnlyDictionary<NodeId, Value> results, Node assembly) => Assert.IsType<AssemblyValue>(results[assembly.Id]);

    private static AssemblyLeaf Leafed(AssemblyValue assembly, string name) => Assert.Single(assembly.Every, l => l.Part.Name == name);

    private static void Stands(AssemblyValue assembly, string name, M expected) => Assert.InRange(expected.Off(Leafed(assembly, name).Part.Placed.Place.Frame), 0, 1e-9);

    private static async Task<IReadOnlyDictionary<NodeId, Value>> Same(Graph graph, bool withResults = true)
    {
        // As it is saved and opened again.
        graph = GraphFile.Read(GraphFile.Write(graph));
        var results = await Run(graph);
        var code = CSharpExport.Export(graph, results: withResults ? results : null);
        Assert.True(ExportSweep.Same(ExportSweep.Expected(graph, results), ExportSweep.Build([code])[0], out var why, ExportSweep.Warned(results)), why + "\n" + code);
        return results;
    }

    [Fact]
    public async Task One_used_twice_is_placed_whole_each_time_and_its_joint_holds_it_inside()
    {
        var hinge = Hinge(("angle", Deg(30)));
        var (left, right) = (Part("left hinge", Ref(hinge), At(0, 50, 0)), Part("right hinge", Ref(hinge), At(5, -50, 1), Turn(90), About("X")));
        var box = Assembly("box", Part("panel", Ref(Plate), At(0, 0, -9)), left, right);
        var made = Of(await Same(Linked(Plate, hinge, box)), box);
        Assert.Equal(["panel", "left hinge.leaf", "left hinge.flap", "right hinge.leaf", "right hinge.flap"], made.Every.Select(l => l.Part.Name));
        var flap = M.Move(0, 0, 2) * M.Turn('z', 30);
        Stands(made, "left hinge.leaf", M.Move(0, 50, 0));
        Stands(made, "left hinge.flap", M.Move(0, 50, 0) * flap);
        Stands(made, "right hinge.flap", M.Move(5, -50, 1) * M.Turn('x', 90) * flap);
        // One Part node on two ways, told apart by the way; every shape one colour, as all are the plate.
        Assert.Equal([$"{left.Id.Value}/{Flap.Id.Value}", $"{right.Id.Value}/{Flap.Id.Value}"], made.Every.Where(l => l.Part.Node == Flap.Id).Select(l => l.Id));
        Assert.Single(made.Every.Select(l => l.Part.Colour).Distinct());
        Assert.Equal("assembly, 5 parts", made.Summary);
        Assert.Equal((5 * 20 * 10 * 2.0, true), made.AddedUp(p => new Volumes.Figure(((Kerf.Modeling.Part)p).Volume, true), out _) is { } f ? (Math.Round(f.Value, 6), f.Confirmed) : default);
        // The turned flap's corner is the furthest out.
        Assert.Equal((-9, Math.Round(5 + 10 * Math.Cos(Math.PI / 6) + 5 * Math.Sin(Math.PI / 6), 5)), (Math.Round(made.Box.Box.Minimum.Z, 5), Math.Round(made.Box.Box.Maximum.X, 5)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(37)]
    [InlineData(-120)]
    public async Task An_outer_joint_holds_by_a_frame_on_a_part_inside_and_follows_it_as_the_inner_joint_changes(double angle)
    {
        var hinge = Hinge(("angle", Deg(angle)));
        var mount = Part("mount", Ref(hinge), At(10, 20, 30), Turn(90), About("Y"));
        var door = Part("door", Ref(Door), ByJoints);
        var on = Frame("flap end", Inside(mount, "flap"), Right, zero: "z");
        var to = Frame("door side", door, Right, zero: "z");
        var box = Assembly("box", mount, door, on, to, Joint("held", "slider", to, on, ("along", Mm(4))));
        var results = await Same(Linked(Plate, Door, hinge, box));
        var made = Of(results, box);
        // The flap's end, its Z out along the flap's X, and the door's against it 4 mm off.
        var end = M.Move(10, 20, 30) * M.Turn('y', 90) * M.Move(0, 0, 2) * M.Turn('z', angle) * M.Move(10, 0, 1);
        Assert.Equal("mount.flap", Assert.IsType<JointFrameValue>(results[on.Id]).PartName);
        var shown = Assert.IsType<JointFrameValue>(results[on.Id]).Shown.Origin;
        Assert.Equal(end.O.Select(v => Math.Round(v, 6)), new[] { shown.X, shown.Y, shown.Z }.Select(v => Math.Round(v, 6)));
        var side = Assert.IsType<JointFrameValue>(results[to.Id]).Shown.Origin;
        var off = end.At([4, 0, 0]);
        Assert.Equal(off.Select(v => Math.Round(v, 6)), new[] { side.X, side.Y, side.Z }.Select(v => Math.Round(v, 6)));
        Assert.Equal("held", made.Parts[1].Placed.By);
    }

    [Fact]
    public async Task An_outer_joint_moves_the_inner_assembly_whole_by_any_part_of_it()
    {
        var hinge = Hinge(("angle", Deg(25)));
        var wall = Part("wall", Ref(Door), At(3, 0, 0));
        var (one, two) = (Part("one", Ref(hinge), ByJoints), Part("two", Ref(hinge), ByJoints));
        var top = Frame("wall top", wall, Top);
        var (byLeaf, byFlap) = (Frame("one leaf", Inside(one, "leaf"), Bottom), Frame("two flap", Inside(two, "flap"), Bottom));
        var oneTop = Frame("one flap top", Inside(one, "flap"), Top);
        var box = Assembly("box", wall, one, two, top, byLeaf, byFlap, oneTop, Joint("a", "rigid", byLeaf, top), Joint("b", "rigid", byFlap, oneTop));
        var made = Of(await Same(Linked(Plate, Door, hinge, box)), box);
        var first = M.Move(3, 0, 3);
        var flap = M.Move(0, 0, 2) * M.Turn('z', 25);
        Stands(made, "one.leaf", first);
        Stands(made, "one.flap", first * flap);
        // The second's flap sits on the first's flap, and its leaf is where that puts it: as rigid as a solid.
        Stands(made, "two.flap", first * flap * M.Move(0, 0, 2));
        Stands(made, "two.leaf", first * flap * M.Move(0, 0, 2) * flap.Inverse());
    }

    [Fact]
    public async Task One_in_one_in_one_goes_as_deep_as_it_is_made_and_each_shape_is_placed_once()
    {
        var hinge = Hinge(("angle", Deg(10)));
        var pair = Assembly("pair", Part("left", Ref(hinge)), Part("right", Ref(hinge), At(0, 30, 0)));
        var wing = Part("near", Ref(pair), At(100, 0, 0), Turn(180));
        var peg = Part("peg", Ref(Door), ByJoints);
        var on = Frame("on", Inside(wing, "right", "flap"), Top);
        var under = Frame("under", peg, Bottom);
        var frame = Assembly("frame", wing, Part("far", Ref(pair)), peg, on, under, Joint("hold", "rigid", under, on));
        var made = Of(await Same(Linked(Plate, Door, hinge, pair, frame)), frame);
        Assert.Equal(9, made.Every.Count);
        Stands(made, "near.right.flap", M.Move(100, 0, 0) * M.Turn('z', 180) * M.Move(0, 30, 2) * M.Turn('z', 10));
        Stands(made, "peg", M.Move(100, 0, 0) * M.Turn('z', 180) * M.Move(0, 30, 4) * M.Turn('z', 10));
        Assert.Equal(["near", "near.left", "near.right", "far", "far.left", "far.right"], made.Inners.Select(i => i.Name));

        // Thirty deep, moved at each: placed, compared and hashed in no time, as nothing is gone through twice a level.
        var nodes = new List<Node> { Plate, Assembly("a0", Part("p", Ref(Plate))) };
        for (var i = 1; i <= 30; i++)
        {
            nodes.Add(Assembly($"a{i}", Part("p", Ref(nodes[^1]), At(1, 0, 0))));
        }

        var (first, second) = (Of(await Run([.. nodes]), nodes[^1]), Of(await Run([.. nodes]), nodes[^1]));
        Stands(first, string.Join(".", Enumerable.Repeat("p", 31)), M.Move(30, 0, 0));
        Assert.Equal(first.GetHashCode(), first.GetHashCode());
        Assert.NotNull(second);
    }

    [Fact]
    public async Task A_colour_on_the_part_paints_all_of_it_and_else_one_shape_has_one_colour_throughout()
    {
        var hinge = Hinge(("angle", Deg(10)));
        var box = Assembly("box", Part("door", Ref(Door)), Part("own", Ref(hinge), At(0, 40, 0)), Part("red", Ref(hinge), [At(0, 80, 0), .. Coloured("#aa0000")]), Part("plate", Ref(Plate), At(0, -50, 0)));
        var made = Of(await Same(Linked(Plate, Door, hinge, box)), box);
        Assert.Equal([PartColours.Of(0), PartColours.Of(1), PartColours.Of(1), "#aa0000", "#aa0000", PartColours.Of(1)], made.Every.Select(l => l.Part.Colour));
        // Without results the code keeps the inner's own colours; it still builds the same shapes.
        Assert.NotNull(ExportSweep.Build([CSharpExport.Export(Linked(Plate, Door, hinge, box))])[0]);
    }

    [Fact]
    public async Task It_comes_through_a_group_a_list_a_function_and_an_if()
    {
        var hinge = Hinge(("angle", Deg(10)));
        var group = Node(Flow.Group).Named("design").WithBlocks(Block.Of("nodes", Plate, hinge));
        var list = Node(Flow.List).Named("all").WithBlocks(Block.Of("items", hinge, Pin()));
        var either = Node(Flow.If, ("condition", new Literal(new BooleanValue(true)))).Named("either").WithBlocks(Block.Of("then", hinge), Block.Of("else", Assembly("other", Part("flap", Ref(Plate)))));
        foreach (var (nodes, given) in new (Node[], Argument)[]
                 {
                     ([group], Ref(group)), ([group], Path(group, "hinge")), ([Plate, list], new PathReference(Ref(list), SchematiqList.Create<PathStep>(new IndexStep(0)))), ([Plate, either], Ref(either)),
                 })
        {
            var (mount, door) = (Part("mount", given, At(0, 0, 7)), Part("door", Ref(Door), ByJoints));
            var (on, under) = (Frame("on", Inside(mount, "flap"), Top), Frame("under", door, Bottom));
            var box = Assembly("box", mount, door, on, under, Joint("hold", "rigid", under, on));
            Stands(Of(await Same(Linked([.. nodes, Door, box])), box), "door", M.Move(0, 0, 11) * M.Turn('z', 10));
        }
    }

    [Fact]
    public async Task A_loop_can_wrap_one_in_another_each_pass_and_the_same_part_is_on_every_way()
    {
        var hinge = Hinge(("angle", Deg(10)));
        var loop = Node(Flow.Repeat, ("count", Plain(3)), ("from", Ref(hinge))).Named("again");
        var (was, more) = (Part("was", Ref(loop), At(0, 0, 10), Turn(90), About("Z")), Part("more", Ref(Door)));
        loop = loop.WithBlocks(Block.Of("body", Assembly("ring", was, more)));
        var made = Of(await Same(Linked(Plate, Door, hinge, loop)), loop);
        Assert.Equal(["was.was.was.leaf", "was.was.was.flap", "was.was.more", "was.more", "more"], made.Every.Select(l => l.Part.Name));
        Assert.Equal(5, made.Every.Select(l => l.Id).Distinct().Count());
        var once = M.Move(0, 0, 10) * M.Turn('z', 90);
        Stands(made, "was.was.more", once * once);
        Stands(made, "was.was.was.leaf", once * once * once);
    }

    [Fact]
    public async Task A_mesh_and_a_solid_of_two_bodies_inside_one_are_placed_as_any_are()
    {
        var mesh = Node(BuiltIn.ImportMeshId, ("file", new Literal(ImportFiles.Embedded("box.stl", ImportTests.BoxStl(2, 3, 4))))).Named("scan");
        var away = Node("op.move", ("shape", Ref(Door)), ("by", Literals.Vector(20, 0, 0))).Named("away");
        var both = Node("op.join", ("target", Ref(Door)), ("tool", Ref(away))).Named("both");
        var inner = Assembly("inner", Part("scan part", Ref(mesh), At(1, 2, 3)), Part("pair", Ref(both), Turn(90), About("Z")));
        var box = Assembly("box", Part("one", Ref(inner), Turn(90), About("X")), Part("two", Ref(inner), At(0, 0, 40)));
        var graph = GraphFile.Read(GraphFile.Write(Linked(mesh, Door, away, both, inner, box)));
        var made = Of(await Run(graph), box);
        Assert.Equal([0, 1, 0, 1], made.Every.Select(l => l.Part.Kind));
        Stands(made, "one.scan part", M.Turn('x', 90) * M.Move(1, 2, 3));
        Assert.Equal((43, 47), (Math.Round(((MeshValue)Leafed(made, "two.scan part").Part.Placed.Placed).Mesh.Box.Min.Z, 6), Math.Round(((MeshValue)Leafed(made, "two.scan part").Part.Placed.Placed).Mesh.Box.Max.Z, 6)));
        Assert.Equal(2, Leafed(made, "two.pair").Part.Placed.Shown.Solids().Count);
        Assert.Equal(2 * (2 * 3 * 4 + 2 * 8 * 8 * 3.0), made.AddedUp(p => new Volumes.Figure(((Kerf.Modeling.Part)p).Volume, true), out var without)!.Value.Value, 6);
        Assert.Null(without);
    }

    [Fact]
    public async Task A_part_of_the_assembly_it_is_in_is_refused_by_name()
    {
        var box = Assembly("box", Part("a", Ref(Plate)));
        box = box.WithBlocks(Block.Of("nodes", Part("a", Ref(Plate)), Part("again", Ref(box))));
        var results = await Run(Linked(Plate, box));
        var error = Assert.IsType<ErrorValue>(results[box.Id]);
        Assert.Equal(BuiltIn.InItself, error.Code);
        Assert.Contains("box", error.Message);
        Assert.Contains("again", error.Message);
    }

    [Fact]
    public async Task What_fails_inside_fails_the_outer_by_the_way_to_it()
    {
        var hinge = Hinge(("angle", Deg(99)), ("angle-most", Deg(90)));
        var box = Assembly("box", Part("left hinge", Ref(hinge)));
        var results = await Run(Linked(Plate, hinge, box));
        var error = Assert.IsType<ErrorValue>(results[box.Id]);
        Assert.Contains("\"left hinge\"", error.Message);
        Assert.Contains("hinge", error.Message);
        Assert.IsType<ErrorValue>(results[hinge.Id]);
    }

    [Fact]
    public async Task What_is_free_inside_is_held_where_it_is_shown_and_said()
    {
        var hinge = Hinge(("angle-shown", Deg(45)));
        var pair = Assembly("pair", Part("one", Ref(hinge)));
        var box = Assembly("box", Part("left", Ref(pair)));
        var made = Of(await Same(Linked(Plate, hinge, pair, box)), box);
        Assert.Equal(0, made.Freedom);
        Assert.Equal("left.one.turn's Angle, shown at 45°", made.HeldWords());
    }

    [Fact]
    public async Task What_is_suppressed_inside_is_left_out_by_its_whole_name_and_a_joint_on_it_is_off_with_it()
    {
        var hinge = Assembly("hinge", Part("leaf", Ref(Plate)), Part("cap", Ref(Plate), At(0, 0, 9)) with { Suppressed = true });
        var mount = Part("mount", Ref(hinge));
        var box = Assembly("box", mount);
        Assert.Equal(["mount.cap"], Of(await Same(Linked(Plate, hinge, box)), box).LeftOut);

        var door = Part("door", Ref(Door), ByJoints);
        var (on, under) = (Frame("on", Inside(mount, "cap"), Top), Frame("under", door, Bottom));
        var held = Assembly("box", mount, door, on, under, Joint("hold", "rigid", under, on));
        var error = Assert.IsType<ErrorValue>((await Run(Linked(Plate, Door, hinge, held)))[held.Id]);
        Assert.Equal(Joints.NotHeld, error.Code);
        Assert.Contains("hold is off with cap, which is suppressed", error.Message);

        var none = Assembly("hinge", Part("cap", Ref(Plate)) with { Suppressed = true });
        var empty = Assembly("box", Part("mount", Ref(none)));
        var warned = Of(await Run(Linked(Plate, none, empty)), empty).Warnings;
        Assert.Contains(warned, w => w.Code == BuiltIn.EmptyAssembly);
    }

    [Fact]
    public async Task What_an_inner_assembly_warns_of_the_outer_says_too_with_whose_it_is()
    {
        var hinge = Assembly("hinge", Part("a", Ref(Plate)), Part("b", Ref(Plate)));
        var box = Assembly("box", Part("left", Ref(hinge)), Part("right", Ref(hinge), At(0, 40, 0)));
        var warned = Assert.Single(Of(await Run(Linked(Plate, hinge, box)), box).Warnings);
        Assert.Equal((BuiltIn.SamePlace, hinge.Id), (warned.Code, warned.RaisedAt));
        Assert.StartsWith("In hinge, a and b are both plate", warned.Message);

        // A shape changed after it was placed, in the one inside.
        var drilled = Node("op.fillet", ("edges", new Selector(Selection.Selects.Edges, Ref(Plate), Selection.SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null)), ("radius", Mm(1))).Named("rounded");
        var inner = Assembly("hinge", Part("a", Ref(Plate)));
        var outer = Assembly("box", Part("left", Ref(inner)));
        var later = Assert.Single(Of(await Run(Linked(Plate, drilled, inner, outer)), outer).Warnings);
        Assert.Equal(BuiltIn.LaterShape, later.Code);
        Assert.StartsWith("a places plate as it was before a later step, rounded", later.Message);
    }

    [Fact]
    public async Task Two_in_one_place_are_said_whole_or_shape_by_shape_across_assemblies_and_once()
    {
        var hinge = Hinge(("angle", Deg(10)));
        var twice = Assembly("box", Part("one", Ref(hinge)), Part("two", Ref(hinge)));
        Assert.StartsWith("one and two are both hinge in the same place", Assert.Single(Of(await Run(Linked(Plate, hinge, twice)), twice).Warnings).Message);
        var across = Assembly("box", Part("one", Ref(hinge), At(0, 0, 5)), Part("loose", Ref(Plate), At(0, 0, 5)));
        Assert.StartsWith("one.leaf and loose are both plate in the same place", Assert.Single(Of(await Run(Linked(Plate, hinge, across)), across).Warnings).Message);
        var apart = Assembly("box", Part("one", Ref(hinge)), Part("two", Ref(hinge), Turn(5)));
        // Turned, they are in two places, and overlap as any two do.
        Assert.All(Of(await Run(Linked(Plate, hinge, apart)), apart).Warnings, w => Assert.Equal(Clashes.Clash, w.Code));
    }

    [Fact]
    public async Task A_frame_on_the_assembly_itself_or_on_nothing_in_it_is_refused_with_what_to_do_and_two_on_one_are_on_one_part()
    {
        var hinge = Hinge(("angle", Deg(10)));
        var (mount, door) = (Part("mount", Ref(hinge)), Part("door", Ref(Door), ByJoints));
        async Task<string> Fails(Node on, Node to) =>
            string.Join(" ", (await Run(Linked(Plate, Door, hinge, Assembly("box", mount, door, on, to, Joint("hold", "rigid", to, on))))).Values.OfType<ErrorValue>().Select(e => e.Message));
        var whole = Frame("on", mount, Top);
        var results = await Run(Linked(Plate, Door, hinge, Assembly("box", mount, whole)));
        Assert.Contains("mount is an assembly", Assert.IsType<ErrorValue>(results[whole.Id]).Message);
        Assert.Contains("nothing named \"gone\"", (await Fails(Frame("on", Inside(mount, "gone"), Top), Frame("under", door, Bottom))));
        Assert.Contains("both on mount", (await Fails(Frame("on", Inside(mount, "leaf"), Top), Frame("to", Inside(mount, "flap"), Bottom))));
        // Its zero from another part of the same assembly, which a joint in there would turn against it.
        var zero = Frame("on", Inside(mount, "leaf"), Top, zero: "pick", more: [("zero-pick", Select("select.faces", Inside(mount, "flap"), Right)), ("zero-points", Choice("out"))]);
        results = await Run(Linked(Plate, Door, hinge, Assembly("box", mount, zero)));
        Assert.Equal(BuiltIn.FrameOfTwoParts, Assert.IsType<ErrorValue>(results[zero.Id]).Code);
    }

    [Fact]
    public async Task An_outer_part_that_hasnt_moved_is_the_same_value_when_another_does()
    {
        var evaluator = new Evaluator();
        var hinge = Hinge(("angle", Deg(10)));
        var still = Part("still", Ref(hinge), At(0, 50, 0));
        var other = Part("other", Ref(hinge), At(0, -50, 0));
        var before = await evaluator.Evaluate(Linked(Plate, hinge, Assembly("box", still, other)), TestContext.Current.CancellationToken);
        var after = await evaluator.Evaluate(Linked(Plate, hinge, Assembly("box", still, other.WithArgument("offset", Vector(0, -60, 0)))), TestContext.Current.CancellationToken);
        Assert.Equal(before[still.Id], after[still.Id]);
        Assert.NotEqual(before[other.Id], after[other.Id]);
        var (a, b) = ((PlacedValue)before[still.Id], (PlacedValue)after[still.Id]);
        Assert.All(((AssemblyValue)a.Placed).Every.Zip(((AssemblyValue)b.Placed).Every), p => Assert.Same(p.First.Part.Placed.Shown, p.Second.Part.Placed.Shown));
    }

    // A part no maker named, first, and one named what a list would call that; a third nobody named either.
    private static (Node Inner, Node First, Node Second, Node Third) Muddled()
    {
        var (first, second, third) = (Part(null, Ref(Door), At(0, 40, 0)), Part("part 1", Ref(Plate)), Part(null, Ref(Plate), At(0, -40, 0)));
        return (Assembly("inner", first, second, third), first, second, third);
    }

    private static Graph Pegged(Node inner, Argument given, string way, out Node box, out Node on)
    {
        var (mount, peg) = (Part("mount", given, At(0, 0, 100)), Part("peg", Ref(Door), ByJoints));
        (on, var under) = (Frame("on", Inside(mount, way.Split('/')), Top), Frame("under", peg, Bottom));
        box = Assembly("box", mount, peg, on, under, Joint("hold", "rigid", under, on));
        return Linked(Plate, Door, inner, box);
    }

    // The graph refuses it, and so does the program, with one code.
    private static async Task<ErrorValue> Refuses(Graph graph, Node at, Node whole)
    {
        var results = await Run(graph);
        Assert.IsType<ErrorValue>(results[whole.Id]);
        var error = Assert.IsType<ErrorValue>(results[at.Id]);
        Assert.StartsWith(error.Code + ":", Assert.IsAssignableFrom<Exception>(ExportSweep.Build([CSharpExport.Export(graph)])[0]).Message);
        return error;
    }

    [Fact]
    public async Task A_part_inside_is_reached_by_its_own_name_and_never_by_what_one_with_none_is_called()
    {
        var (inner, _, _, _) = Muddled();
        var made = Of(await Same(Pegged(inner, Ref(inner), "part 1", out var box, out _)), box);
        // On the plate named so, 2 mm up; not on the door panel nobody named, 40 mm off.
        Stands(made, "peg", M.Move(0, 0, 102));
        // No two read alike, and each says which has no name.
        Assert.Equal(["mount.unnamed part 1", "mount.part 1", "mount.part 3", "peg"], made.Every.Select(l => l.Part.Name));

        // "part 3" only says where that one comes, so it is no way to it: a part put before it would take its place unsaid.
        var error = await Refuses(Pegged(inner, Ref(inner), "part 3", out box, out var on), on, box);
        Assert.Equal("swarf.no-property", error.Code);
        Assert.Contains("part 3 of inner has no name", error.Message);
        Assert.Contains("Give it a name", error.Try);
        Assert.IsType<ErrorValue>((await Run(Pegged(inner, Ref(inner), "unnamed part 1", out _, out on)))[on.Id]);
    }

    [Fact]
    public async Task Through_a_function_too_a_part_is_reached_by_its_own_name()
    {
        var (inner, _, _, _) = Muddled();
        var f = new Function("fn.made", "Made", [], SchematiqList.Create(Plate, Door, inner));
        var call = Node(f.Id).Named("call");
        async Task<(AssemblyValue? Made, Value On)> Held(string way)
        {
            var peg = Node("part.box", ("length", Mm(8)), ("width", Mm(8)), ("height", Mm(3))).Named("peg shape");
            var (mount, held) = (Part("mount", Ref(call), At(0, 0, 100)), Part("peg", Ref(peg), ByJoints));
            var (on, under) = (Frame("on", Inside(mount, way), Top), Frame("under", held, Bottom));
            var box = Assembly("box", mount, held, on, under, Joint("hold", "rigid", under, on));
            var results = await Run(Linked(call, peg, box) with { Functions = [f] });
            return (results[box.Id] as AssemblyValue, results[on.Id]);
        }

        Stands((await Held("part 1")).Made!, "peg", M.Move(0, 0, 102));
        Assert.Contains("part 3 of inner has no name", Assert.IsType<ErrorValue>((await Held("part 3")).On).Message);
    }

    [Theory]
    [InlineData("a.b", "a", "\"a.b\" has a dot")]
    [InlineData("row[2]", "a", "a bracket")]
    [InlineData("a/b", "a", "a /")]
    [InlineData("lid", "lid", "two of them are called \"lid\"")]
    [InlineData("Lid", "lid", "\"lid\"")]
    public async Task A_name_that_isnt_one_way_to_one_part_is_refused_when_a_file_is_read_and_by_every_other_route(string one, string other, string says)
    {
        var bad = Assembly("inner", Part(one, Ref(Plate)), Part(other, Ref(Plate), At(0, 40, 0)));
        // As a hand would edit it: written right, and then changed in the text.
        var text = GraphFile.Write(Linked(Plate, Assembly("inner", Part("first", Ref(Plate)), Part("second", Ref(Plate), At(0, 40, 0)))));
        var edited = text.Replace("\"first\"", $"\"{one}\"", StringComparison.Ordinal).Replace("\"second\"", $"\"{other}\"", StringComparison.Ordinal);
        Assert.NotEqual(text, edited);
        Assert.Contains(says, Assert.Throws<GraphFileException>(() => GraphFile.Read(edited)).Message);

        // One made in code gets no further: not into a value, a file or a program.
        var graph = Linked(Plate, bad);
        var error = Assert.IsType<ErrorValue>((await Run(graph))[bad.Id]);
        Assert.Equal("swarf.assembly-names", error.Code);
        Assert.Contains(says, error.Message);
        Assert.Equal("swarf.assembly-names", Assert.Throws<ExportException>(() => CSharpExport.Export(graph)).Code);
        Assert.Throws<GraphFileException>(() => GraphFile.Write(graph));
    }

    [Fact]
    public async Task A_part_whose_shape_is_no_longer_an_assembly_says_so_and_what_to_do()
    {
        var hinge = Hinge(("angle", Deg(10)));
        // It held while it was one.
        Stands(Of(await Same(Pegged(hinge, Ref(hinge), "flap", out var was, out _)), was), "peg", M.Move(0, 0, 104) * M.Turn('z', 10));
        var pair = Assembly("pair", Part("near", Ref(Plate)));
        foreach (var (given, way, whole) in new[] { (Plate, "flap", "mount"), (pair, "near/flap", "mount.near") })
        {
            var error = await Refuses(Pegged(pair, Ref(given), way, out var box, out var on), on, box);
            Assert.Equal("swarf.no-property", error.Code);
            Assert.Contains($"{whole}'s shape is no longer an assembly, so it has no part \"flap\"", error.Message);
            Assert.Contains($"pick a face or an edge on {whole}", error.Try);
        }
    }

    [Fact]
    public async Task One_made_inside_a_loop_is_another_each_pass_though_its_parts_are_the_same_nodes()
    {
        // Each pass makes a hinge of its own, opened further, and puts it beside the ones so far.
        var loop = Node(Flow.Repeat, ("count", Plain(3))).Named("again");
        var hinge = Hinge(("angle", new Call("math.multiply", 1, Graphs.Node.Args(("a", new LoopVariable(loop.Id)), ("b", Deg(20))))));
        var more = Part("more", Ref(hinge), At(0, 30, 0));
        var stand = Assembly("stand", Part("was", Ref(loop), At(0, 0, 10)), more);
        var start = Assembly("start", Part("foot", Ref(Door)));
        loop = loop.WithArgument("from", Ref(start)).WithBlocks(Block.Of("body", hinge, stand));
        var peg = Part("peg", Ref(Door), ByJoints);
        var all = Part("all", Ref(loop));
        // One of the hinges by the way to it: the first pass's, two assemblies in.
        var (on, under) = (Frame("on", Inside(all, "was", "was", "more", "flap"), Top), Frame("under", peg, Bottom));
        var box = Assembly("box", all, peg, on, under, Joint("hold", "rigid", under, on));
        var made = Of(await Same(Linked(Plate, Door, start, loop, box)), box);
        Assert.Equal(made.Every.Count, made.Every.Select(l => l.Id).Distinct().Count());
        for (var pass = 0; pass < 3; pass++)
        {
            var way = $"all.{string.Concat(Enumerable.Repeat("was.", 2 - pass))}more";
            Stands(made, $"{way}.leaf", M.Move(0, 30, 10 * (2 - pass)));
            Stands(made, $"{way}.flap", M.Move(0, 30, 10 * (2 - pass) + 2) * M.Turn('z', 20 * pass));
        }

        Stands(made, "peg", M.Move(0, 30, 24));
    }
}
