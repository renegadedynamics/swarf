using Kerf.Geometry;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.Asm;
using static Kerf.Swarf.Core.Tests.Jointed;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Joints between the parts of an assembly (C35; docs/assemblies.md): which way each value goes, what is free and what is refused, and that
/// the parts run out from the fixed ones as a tree, by whatever order they are written in. <see cref="JointSweepTests"/> holds the places
/// themselves to sums of its own.
/// </summary>
public sealed class JointTests
{
    // A tray 40 × 30 × 20 and a lid 40 × 30 × 4, each standing on the origin's middle.
    private static readonly Node Tray = Node("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(20))).Named("tray");
    private static readonly Node Cover = Node("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(4))).Named("cover");

    private static readonly Node Base = Part("base", Ref(Tray), At(100, 0, 0)), Lid = Part("lid", Ref(Cover), ByJoints);
    private static readonly Node On = Frame("base top", Base, Top), Under = Frame("lid under", Lid, Bottom);

    private static Graph Model(params Node[] rest) => Linked(Tray, Cover, Assembly("box", [Base, Lid, On, Under, .. rest]));

    private static AssemblyValue Made(IReadOnlyDictionary<NodeId, Value> results) => Assert.Single(results.Values.OfType<AssemblyValue>());

    private static async Task<ErrorValue> Fails(Graph graph, string code)
    {
        var results = await Run(graph);
        var error = Assert.IsType<ErrorValue>(results[graph.Nodes[^1].Id]);
        Assert.Equal(code, error.Code);
        Assert.False(string.IsNullOrEmpty(error.Try));
        // And the code refuses it by the same code.
        try
        {
            var built = ExportSweep.Build([CSharpExport.Export(graph)])[0];
            Assert.True(ExportSweep.Same(error, built, out var why), why);
        }
        catch (ExportException refused)
        {
            Assert.Equal(code, refused.Code);
        }

        return error;
    }

    private static void Stands(Node part, IReadOnlyDictionary<NodeId, Value> results, M expected) =>
        Assert.InRange(expected.Off(Assert.IsType<PlacedValue>(results[part.Id]).Place.Frame), 0, 1e-9);

    [Fact]
    public async Task A_lid_fixed_to_a_box_sits_on_it_and_goes_where_the_box_goes()
    {
        var results = await Run(Model(Joint("seat", "rigid", Under, On)));
        // The lid's underside meets the top, facing it: neither turned nor tipped, as both were drawn the same way up.
        Stands(Lid, results, M.Move(100, 0, 20));
        Assert.Equal((100, 0, 22), Middle(Assert.IsType<PlacedValue>(results[Lid.Id]).Shown));
        Assert.Equal("seat", Assert.IsType<PlacedValue>(results[Lid.Id]).By);
        Assert.Equal("lid", Assert.IsType<JointValue>(results.Values.OfType<JointValue>().Single()).Places);
        Assert.Equal((100, 0, 20), Assert.IsType<JointFrameValue>(results[Under.Id]).Shown.Origin is var o ? (o.X, o.Y, Math.Round(o.Z, 9)) : default);
        Assert.Equal("assembly, 2 parts, 1 joint", Made(results).Summary);
    }

    [Theory]
    [InlineData("revolute", "angle", 30, 0, 0, 0)]
    [InlineData("slider", "along", 5, 0, 0, 5)]
    [InlineData("planar", "across-x", 5, 5, 0, 0)]
    [InlineData("planar", "across-y", 5, 0, 5, 0)]
    public async Task A_positive_value_goes_the_way_its_help_says(string type, string input, double value, double x, double y, double z)
    {
        var turns = input == "angle";
        var results = await Run(Model(Joint("j", type, Under, On, (input, turns ? Deg(value) : Mm(value)))));
        // Off the face is up; anticlockwise from above.
        Stands(Lid, results, M.Move(100 + x, y, 20 + z) * M.Turn('z', turns ? value : 0));
    }

    [Fact]
    public async Task Ways_the_same_turns_the_part_over_about_X()
    {
        Stands(Lid, await Run(Model(Joint("j", "rigid", Under, On, ("ways", Choice("same"))))), M.Move(100, 0, 20) * M.Turn('x', 180));
    }

    [Fact]
    public async Task An_empty_value_is_free_shown_at_nought_or_the_nearest_limit_or_where_it_is_told_and_is_said()
    {
        async Task Shown(double at, params (string, Argument)[] more)
        {
            var results = await Run(Model(Joint("hinge", "revolute", Under, On, more)));
            Stands(Lid, results, M.Move(100, 0, 20) * M.Turn('z', at));
            var assembly = Made(results);
            Assert.Equal(1, assembly.Freedom);
            Assert.Equal("assembly, 2 parts, 1 joint, 1 degree of freedom", assembly.Summary);
            Assert.Equal($"hinge's Angle, shown at {at}°", assembly.FreeWords());
        }

        await Shown(0);
        await Shown(0, ("angle-least", Deg(-10)), ("angle-most", Deg(90)));
        await Shown(15, ("angle-least", Deg(15)));
        await Shown(-15, ("angle-most", Deg(-15)));
        await Shown(40, ("angle-most", Deg(90)), ("angle-shown", Deg(40)));
        Assert.Equal(3, Made(await Run(Model(Joint("b", "ball", Under, On)))).Freedom);
        Assert.Equal(2, Made(await Run(Model(Joint("p", "planar", Under, On, ("across-y", Mm(3)))))).Freedom);
        Assert.Equal(0, Made(await Run(Model(Joint("r", "rigid", Under, On)))).Freedom);
    }

    [Fact]
    public async Task A_value_past_its_limit_is_refused_with_both_figures()
    {
        Graph Of(string type, params (string, Argument)[] more) => Model(Joint("hinge", type, Under, On, more));
        Assert.Contains("Its Angle is 120°, past the most it may be, 90°.", (await Fails(Of("revolute", ("angle", Deg(120)), ("angle-most", Deg(90))), Joints.PastLimit)).Message);
        Assert.Contains("Its Angle is 370°, past the most it may be, 360°.", (await Fails(Of("revolute", ("angle", Deg(370)), ("angle-most", Deg(360))), Joints.PastLimit)).Message);
        Assert.Contains("Its Along is -1 mm, under the least it may be, 0 mm.", (await Fails(Of("slider", ("along", Mm(-1)), ("along-least", Mm(0))), Joints.PastLimit)).Message);
        Assert.Contains("free, and shown at 95°, past the most it may be, 90°", (await Fails(Of("revolute", ("angle-shown", Deg(95)), ("angle-most", Deg(90))), Joints.PastLimit)).Message);
        Assert.Contains("90.00001°", (await Fails(Of("revolute", ("angle", Deg(90.00001)), ("angle-most", Deg(90))), Joints.PastLimit)).Message);
        Assert.Contains("at least 90° and at most 10°", (await Fails(Of("revolute", ("angle-least", Deg(90)), ("angle-most", Deg(10))), Joints.BadLimits)).Message);
        Assert.Contains("tilt it by 30°, past the most it may be, 20°", (await Fails(Of("ball", ("turn-x", Deg(-30)), ("tilt-most", Deg(20))), Joints.PastLimit)).Message);
        // Said in the document's own unit, and a turn is no length.
        var slid = await Fails(Of("slider", ("along", Mm(50.8)), ("along-most", Mm(25.4))), Joints.PastLimit);
        var inch = Settings.Default with { Length = NumberUnit.Inch };
        Assert.Contains("Its Along is 2 in, past the most it may be, 1 in.", InWords.In(slid.Carrying.Message, inch));
        Assert.Contains("Its Angle is 120°, past the most it may be, 90°.", InWords.In((await Fails(Of("revolute", ("angle", Deg(120)), ("angle-most", Deg(90))), Joints.PastLimit)).Carrying.Message, inch));
        // At a limit, it is within it; a turn about its own way tips nothing.
        Assert.IsType<AssemblyValue>((await Run(Of("revolute", ("angle", Deg(90)), ("angle-most", Deg(90))))).Values.Last(v => v is AssemblyValue));
        Assert.Single((await Run(Of("ball", ("turn-x", Deg(20)), ("turn-z", Deg(170)), ("tilt-most", Deg(20))))).Values.OfType<AssemblyValue>());
        Assert.Single((await Run(Of("ball", ("turn-z", Deg(170)), ("tilt-most", Deg(0))))).Values.OfType<AssemblyValue>());
    }

    [Fact]
    public async Task A_value_may_be_a_number_node_or_an_expression_of_one()
    {
        var angle = Node("value.number", ("kind", Choice("angle")), ("value", Deg(20))).Named("open");
        var hinge = Joint("hinge", "revolute", Under, On, ("angle", new Call("math.multiply", 1, Graphs.Node.Args(("a", Ref(angle)), ("b", Plain(2))))));
        Stands(Lid, await Run(Linked(Tray, Cover, Assembly("box", angle, Base, Lid, On, Under, hinge))), M.Move(100, 0, 20) * M.Turn('z', 40));
    }

    [Fact]
    public async Task What_joints_cant_place_is_refused_by_name_and_nothing_is_shown_where_it_was_drawn()
    {
        // Nothing reaches it.
        Assert.Contains("Nothing holds lid: no joint reaches it", (await Fails(Model(), Joints.NotHeld)).Message);
        var results = await Run(Model());
        Assert.True(Assert.IsType<ErrorValue>(results[Lid.Id]).IsNotRun);
        Assert.IsType<PlacedValue>(results[Base.Id]);

        // Its joint is suppressed, and its frame, and the part between.
        var seat = Joint("seat", "rigid", Under, On);
        Assert.Contains("as seat is suppressed", (await Fails(Model(seat with { Suppressed = true }), Joints.NotHeld)).Message);
        Assert.Contains("as seat is off with base top, which is suppressed", (await Fails(Linked(Tray, Cover, Assembly("box", Base, Lid, On with { Suppressed = true }, Under, seat)), Joints.NotHeld)).Message);
        Assert.Contains("as seat is off with base, which is suppressed", (await Fails(Linked(Tray, Cover, Assembly("box", Base with { Suppressed = true }, Lid, On, Under, seat)), Joints.NotHeld)).Message);

        // Both fixed.
        var still = Part("shelf", Ref(Cover));
        var its = Frame("shelf under", still, Bottom);
        Assert.Contains("base and shelf are both fixed", (await Fails(Model(seat, still, its, Joint("second", "rigid", On, its)), Joints.TwoFixed)).Message);

        // Every part by joints.
        var loose = Base.WithArgument("placed-by", Choice("joints"));
        Assert.Equal(Joints.NothingFixed, (await Fails(Linked(Tray, Cover, Assembly("box", loose, Lid, On, Under, seat)), Joints.NothingFixed)).Code);

        // A part grounded and placed by joints.
        Assert.Contains("stays still", (await Fails(Linked(Tray, Cover, Assembly("box", Base, Lid.WithArgument("grounded", new Literal(new BooleanValue(true))), On, Under, seat)), Joints.Grounded)).Message);
    }

    [Fact]
    public async Task A_loop_is_refused_naming_every_joint_in_it_and_no_other()
    {
        Node P(string name) => Part(name, Ref(Cover), ByJoints);
        var (a, b, c) = (P("a"), P("b"), P("c"));
        var (fa, fb, fc) = (Frame("fa", a, Top), Frame("fb", b, Top), Frame("fc", c, Top));
        Node J(string name, Node move, Node against) => Joint(name, "rigid", move, against);
        Graph Of(params Node[] joints) => Linked(Tray, Cover, Assembly("box", [Base, On, a, b, c, fa, fb, fc, .. joints]));
        // The stem from the base to a isn't in it.
        Assert.Contains("The joints two, three and four make a loop", (await Fails(Of(J("one", fa, On), J("two", fb, fa), J("three", fc, fb), J("four", fa, fc)), Joints.Loop)).Message);
        Assert.Contains("The joints two and three make a loop", (await Fails(Of(J("one", fa, On), J("two", fb, fa), J("three", fa, fb), J("four", fc, fa)), Joints.Loop)).Message);

        // Two between the same two parts, as two hinges on one lid are.
        Assert.Contains("one is enough to hold the part, as with two hinges on one lid", (await Fails(Of(J("one", fa, On), J("two", fa, On)), Joints.Loop)).Try);

        // From one fixed part to another.
        var shelf = Part("shelf", Ref(Cover));
        var fs = Frame("fs", shelf, Top);
        var between = await Fails(Linked(Tray, Cover, Assembly("box", Base, On, a, b, shelf, fa, fb, fs, J("one", fa, On), J("two", fb, fa), J("three", fs, fb))), Joints.Loop);
        Assert.Contains("The joints one, two and three run from one fixed part, base, to another, shelf", between.Message);
        // Several fixed parts, each with its own, are no loop.
        Assert.Equal(4, Made(await Run(Linked(Tray, Cover, Assembly("box", Base, On, a, b, shelf, fa, fb, fs, J("one", fa, On), J("two", fb, fs))))).Parts.Count);
    }

    [Fact]
    public async Task A_joint_of_no_frame_of_another_assemblys_or_of_one_part_twice_is_refused()
    {
        var twice = Frame("lid top", Lid, Top);
        Assert.Contains("both on lid", (await Fails(Model(twice, Joint("seat", "rigid", Under, twice)), BuiltIn.JointOfOnePart)).Message);
        var p = Part("p", Ref(Cover));
        var other = Assembly("other", p, Frame("f", p, Top));
        var stray = Node("asm.joint", ("type", Choice("rigid")), ("move", Ref(Under)), ("against", Path(other, "f"))).Named("seat");
        Assert.Contains("isn't a joint frame beside it", (await Fails(Linked(Tray, Cover, other, Assembly("box", Base, Lid, On, Under, stray)), BuiltIn.JointOfNoFrame)).Message);
        await Fails(Model(Node("asm.joint", ("move", Ref(Under))).Named("seat")), "swarf.missing-argument");
        await Fails(Model(Joint("seat", "rigid", Under, On), Joint("bad", "rigid", Under, Lid)), Parameter.PlacedNotTaken);
    }

    [Fact]
    public async Task Moving_one_joint_draws_again_only_the_parts_beyond_it()
    {
        Node P(string name) => Part(name, Ref(Cover), ByJoints);
        var (a, b, c) = (P("a"), P("b"), P("c"));
        var (fa, fb, fc) = (Frame("fa", a, Bottom), Frame("fb", b, Bottom), Frame("fc", c, Bottom));
        var (one, two, three) = (Joint("one", "slider", fa, On, ("along", Mm(1))), Joint("two", "slider", fb, fa, ("along", Mm(1))), Joint("three", "slider", fc, On, ("along", Mm(30))));
        var graph = Linked(Tray, Cover, Assembly("box", Base, On, a, b, c, fa, fb, fc, one, two, three));
        var evaluator = new Evaluator();
        var before = await evaluator.Evaluate(graph, TestContext.Current.CancellationToken);
        var after = await evaluator.Evaluate(graph.Replace(graph.Find(one.Id)!.Node.WithArgument("along", Mm(2))), TestContext.Current.CancellationToken);
        Assert.NotEqual(before[a.Id], after[a.Id]);
        Assert.NotEqual(before[b.Id], after[b.Id]);
        Assert.Equal(before[c.Id], after[c.Id]);
        Assert.Same(((PartValue)((PlacedValue)before[c.Id]).Placed).Part, ((PartValue)((PlacedValue)after[c.Id]).Placed).Part);
    }

    [Fact]
    public async Task What_a_frame_warns_of_is_the_assemblys_too()
    {
        var seat = Joint("seat", "rigid", Under, On);
        Assert.Empty(Made(await Run(Model(seat))).Warnings);
        // Its lid stood on its edge since its frame was taken, so its face is another: the frame says so, and all that stands on it.
        var taken = await Filled(Model(seat));
        var turned = Node("op.rotate", ("shape", Ref(Cover)), ("axis", AxisOf("X")), ("angle", Deg(90)));
        var graph = Linked(Tray, Cover, turned, taken.Nodes[^1]).Replace(Lid.WithArgument("shape", Ref(turned)));
        var results = await Run(graph);
        var picked = Under;
        Assert.Contains(results[picked.Id].Warnings, w => w.Code == BuiltIn.SelectionChanged);
        Assert.Contains(Made(results).Warnings, w => w.Code == BuiltIn.MadeFromChangedSelection && w.Message.Contains("lid under", StringComparison.Ordinal));
        Assert.Contains(results[seat.Id].Warnings, w => w.Code == BuiltIn.MadeFromChangedSelection);
    }

    [Fact]
    public async Task A_file_keeps_it_and_the_same_joints_open_again()
    {
        var graph = Model(Joint("hinge", "cylindrical", Under, On, ("along", Mm(3)), ("angle-least", Deg(-5)), ("angle-shown", Deg(10)), ("offset", Vector(1, 2, 3)), ("turn", Deg(45)), ("ways", Choice("same"))));
        var again = GraphFile.Read(GraphFile.Write(graph));
        Assert.Equal(GraphFile.Write(graph), GraphFile.Write(again));
        var (before, after) = (await Run(graph), await Run(again));
        Assert.Equal(((PlacedValue)before[Lid.Id]).Place.Frame, ((PlacedValue)after[Lid.Id]).Place.Frame);
    }

    [Fact]
    public async Task A_part_with_no_placed_by_means_what_it_did()
    {
        Stands(Base, await Run(Linked(Tray, Assembly("box", Base))), M.Move(100, 0, 0));
    }

    [Fact]
    public async Task An_unnamed_joint_that_fails_fails_the_assembly_by_its_place()
    {
        var error = await Fails(Model(Joint("seat", "rigid", Under, On), Joint(null, "revolute", Under, On, ("angle", Deg(9)), ("angle-most", Deg(5)))), Joints.PastLimit);
        Assert.StartsWith("Its joint \"joint 2\" failed:", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task In_a_function_and_in_a_loop_each_has_its_own_places()
    {
        var hinge = Joint("hinge", "revolute", Under, On, ("angle", Deg(30)));
        var function = new Function("fn.f", "F", [], [.. ((Graph)Linked(Tray, Cover, Assembly("box", Base, Lid, On, Under, hinge))).Nodes]);
        var called = Graph.Of(Node("fn.f").Named("one")) with { Functions = [function] };
        var made = Assert.IsType<AssemblyValue>((await Run(called)).Values.Single(v => v is AssemblyValue));
        Assert.InRange((M.Move(100, 0, 20) * M.Turn('z', 30)).Off(made.Parts[1].Placed.Place.Frame), 0, 1e-9);
        Assert.True(ExportSweep.Same(ExportSweep.Expected(called, await Run(called)), ExportSweep.Build([CSharpExport.Export(called)])[0], out var why), why);
        // A loop whose passes each turn it further, about a base each pass puts further along: each pass's lid is on its own base, turned its own way.
        var loop = Node(Flow.Repeat, ("count", Plain(4))).Named("again");
        Argument Times(Argument by) => new Call("math.multiply", 1, Graphs.Node.Args(("a", new LoopVariable(loop.Id)), ("b", by)));
        var (further, turn) = (Node("value.number", ("value", Times(Mm(50)))).Named("further"), Node("value.number", ("kind", Choice("angle")), ("value", Times(Deg(10)))).Named("open"));
        var moving = Base.WithArgument("offset", Literals.Vector(Ref(further), Mm(0), Mm(0)));
        var graph = Linked(Tray, Cover, loop.WithBlocks(Block.Of("body", further, turn, Assembly("box", moving, Lid, On, Under, hinge.WithArgument("angle", Ref(turn))))));
        var results = await Run(graph);
        var last = Assert.IsType<AssemblyValue>(results[loop.Id]);
        var x = last.Parts[0].Placed.Place.Frame.Origin.X;
        Assert.True(x >= 150);
        Assert.InRange((M.Move(x, 0, 20) * M.Turn('z', x / 5)).Off(last.Parts[1].Placed.Place.Frame), 0, 1e-9);
    }
}
