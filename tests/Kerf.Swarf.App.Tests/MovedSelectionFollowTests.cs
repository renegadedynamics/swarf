using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What a selector remembers follows each quiet edit (C14), so that a selection which goes to another element after several edits is said
/// as it is after one; and what was said stands until it is answered. Each part's rim is chamfered, and edited through the app's store.
/// </summary>
public sealed class MovedSelectionFollowTests
{
    private const string Rims = ".Where(GeomType.Circle).GroupBy(Axis.Z).Last()";

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Literal Deg(double x) => new(new NumberValue(x, Dimension.Angle));

    private static Literal Plain(double x) => new(new NumberValue(x, Dimension.None));

    private static NodeReference Ref(Node node) => new(node.Id);

    private static readonly Literal Centre = new(new ChoiceValue("centre"));

    private static Node N(string name, string operation, params (string, Argument)[] arguments) => Node.Create(operation, Registry.Default.Find(operation)!.Version, arguments).WithName(name);

    private static Node Box(double l, double w, double h) => N("plate", "part.box", ("length", Mm(l)), ("width", Mm(w)), ("height", Mm(h)), ("align", Centre));

    private static Node Disc(double d, double h) => N("plate", "part.cylinder", ("diameter", Mm(d)), ("height", Mm(h)), ("align", Centre));

    private static Node There(string name, Node of, double x = 0, double y = 0, double z = 0) => N(name, "op.move", ("shape", Ref(of)), ("by", Literals.Vector(x, y, z)));

    private static Node Pin(string name, double d, double h) => N(name, "part.cylinder", ("diameter", Mm(d)), ("height", Mm(h)), ("align", Centre));

    // A plate with holes through it, which may be moved, and what is done to it last: made larger, then turned about Z.
    private static List<Node> Holed(Node plate, params (string Id, double X, double Y, double D)[] holes)
    {
        List<Node> nodes = [plate, There("plate there", plate)];
        foreach (var (id, x, y, d) in holes)
        {
            var drill = Pin("drill" + id, d, 100);
            var there = There("there" + id, drill, x, y);
            nodes.AddRange([drill, there, N("hole" + id, "op.cut", ("target", Ref(nodes[^1])), ("tool", Ref(there)))]);
        }

        return nodes;
    }

    private static List<Node> Turning(List<Node> nodes)
    {
        nodes.Add(N("scale", "op.scale", ("shape", Ref(nodes[^1])), ("factor", Plain(1))));
        nodes.Add(N("turn", "op.rotate", ("shape", Ref(nodes[^1])), ("axis", new Literal(AxisValue.Named("Z")!)), ("angle", Deg(0))));
        return nodes;
    }

    private static Func<Graph, Graph> Set(string name, string input, Argument value) => g => g.Replace(g.EveryNode().Single(n => n.Name == name).WithArgument(input, value));

    private static Func<Graph, Graph> Off(string name, bool off = true) => g => g.Replace(g.EveryNode().Single(n => n.Name == name) with { Suppressed = off });

    private static Func<Graph, Graph> Both(params Func<Graph, Graph>[] edits) => g => edits.Aggregate(g, (h, e) => e(h));

    private static async Task<PumpedStore> Opened(List<Node> nodes, string rule)
    {
        var store = new PumpedStore();
        var chamfer = N("chamfer", "op.chamfer", ("edges", Sel.Edges(Ref(nodes[^1]), rule)), ("length", Mm(0.4)));
        store.Dispatch(_ => Commands.Opened(Graph.Of([.. nodes, chamfer]), "part.swarf"));
        await store.Settle();
        Assert.Null(Said(store));
        return store;
    }

    private static NodeId Id(PumpedStore store, string name) => store.State.Graph.EveryNode().Single(n => n.Name == name).Id;

    private static string? Said(PumpedStore store, string name = "chamfer")
    {
        var value = store.State.ResultOf(Id(store, name));
        Assert.IsNotType<ErrorValue>(value);
        return value!.Warnings.FirstOrDefault(w => w.Code == BuiltIn.SelectionChanged)?.Message;
    }

    private static async Task Edit(PumpedStore store, Func<Graph, Graph> edit)
    {
        store.Dispatch(s => Commands.Edit(s, edit(s.Graph)));
        await store.Settle();
    }

    // Edits made one at a time, each saying nothing but the last, whose selection is of another edge.
    private static async Task<PumpedStore> OnlyTheLast(List<Node> nodes, string rule, params Func<Graph, Graph>[] edits)
    {
        var store = await Opened(nodes, rule);
        foreach (var (i, edit) in edits.Index())
        {
            await Edit(store, edit);
            var said = Said(store);
            Assert.True(i == edits.Length - 1 ? said is not null : said is null, $"edit {i + 1}: {said ?? "nothing said"}");
        }

        return store;
    }

    private static async Task Quiet(List<Node> nodes, string rule, params Func<Graph, Graph>[] edits)
    {
        var store = await Opened(nodes, rule);
        foreach (var edit in edits)
        {
            await Edit(store, edit);
            Assert.Null(Said(store));
        }
    }

    [Theory]
    [InlineData(".GroupBy(Axis.X).First()")]
    [InlineData(".GroupBy(Axis.Y).First()")]
    public async Task A_square_plate_made_longer_wider_and_its_holes_larger_then_turned(string which)
    {
        (string, double, double, double)[] holes = [("a", -20, -20, 6), ("b", 20, -20, 6), ("c", -20, 20, 6), ("d", 12, 20, 6)];
        await OnlyTheLast(Turning(Holed(Box(60, 60, 6), holes)), Rims + which + (which.Contains('X', StringComparison.Ordinal) ? ".GroupBy(Axis.Y).First()" : ".GroupBy(Axis.X).First()"),
            Set("plate", "length", Mm(80)), Both(Set("plate", "width", Mm(70)), Set("plate there", "by", Literals.Vector(0, 5, 0))),
            Both([.. holes.Select(h => Set("drill" + h.Item1, "diameter", Mm(7)))]), Set("turn", "angle", Deg(90)));
    }

    [Theory]
    [InlineData(".GroupBy(Axis.X).Last()")]
    [InlineData(".GroupBy(Axis.Y).Last()")]
    public async Task A_disc_made_larger_and_its_holes_moved_along_then_turned(string which)
    {
        (string Id, double X, double Y, double D)[] holes = [.. Enumerable.Range(0, 5).Select(i => ("r" + i, 28 * Math.Cos(i * Math.PI * .4), 28 * Math.Sin(i * Math.PI * .4), 6.0)), ("k", 10, 0, 4)];
        await OnlyTheLast(Turning(Holed(Disc(80, 8), holes)), Rims + which, Set("plate", "diameter", Mm(100)),
            Both([.. holes.Select(h => Set("there" + h.Id, "by", Literals.Vector(h.X + 3, h.Y, 0)))]), Set("turn", "angle", Deg(90)));
    }

    [Theory]
    [InlineData(90, ".GroupBy(Axis.X).Last().GroupBy(Axis.Y).First()")]
    [InlineData(90, ".GroupBy(Axis.X).First().GroupBy(Axis.Y).First()")]
    [InlineData(-90, ".GroupBy(Axis.X).First().GroupBy(Axis.Y).First()")]
    [InlineData(-90, ".GroupBy(Axis.X).Last().GroupBy(Axis.Y).First()")]
    [InlineData(180, ".GroupBy(Axis.X).First().GroupBy(Axis.Y).First()")]
    [InlineData(180, ".GroupBy(Axis.X).Last().GroupBy(Axis.Y).First()")]
    public async Task A_notched_plate_made_half_as_large_again_then_turned(double by, string which)
    {
        var plate = Holed(Box(80, 60, 6), ("a", -30, -20, 6), ("b", 0, -20, 6), ("c", -30, 20, 6), ("d", 30, -20, 6));
        var notch = N("notch", "part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(60)), ("align", Centre));
        var there = There("notch there", notch, 30, 20);
        plate.AddRange([notch, there, N("notched", "op.cut", ("target", Ref(plate[^1])), ("tool", Ref(there)))]);
        await OnlyTheLast(Turning(plate), Rims + which, Set("scale", "factor", Plain(1.5)), Set("turn", "angle", Deg(by)));
    }

    [Theory]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2)]
    [InlineData(0.5)]
    [InlineData(25.4)]
    public async Task Two_holes_made_larger_with_their_plate_then_turned_or_the_last_filled_in(double factor)
    {
        foreach (var last in new[] { Set("turn", "angle", Deg(180)), Off("holeb") })
        {
            await OnlyTheLast(Turning(Holed(Box(60, 40, 8), ("a", -20, 0, 6), ("b", -5, 0, 6))), Rims + ".GroupBy(Axis.X).Last()", Set("scale", "factor", Plain(factor)), last);
        }
    }

    // A counterbored hole: its bore through, and a wider one half way down.
    private static List<Node> Counterbored()
    {
        var nodes = Holed(Box(60, 40, 10), ("a", 0, 0, 6));
        var wide = Pin("wide", 12, 6);
        var there = There("wide there", wide, 0, 0, 5);
        nodes.AddRange([wide, there, N("counterbore", "op.cut", ("target", Ref(nodes[^1])), ("tool", Ref(there)))]);
        return nodes;
    }

    [Fact]
    public async Task A_counterbore_filled_in_the_rim_of_its_bore_is_not_its_own()
    {
        await OnlyTheLast(Counterbored(), Rims, Set("plate", "length", Mm(70)), Off("counterbore"));
        await Quiet(Counterbored(), Rims, Set("wide", "diameter", Mm(16)), Set("drilla", "diameter", Mm(8)), Set("plate", "height", Mm(12)));
    }

    [Fact]
    public async Task A_neighbours_countersink_filled_in_and_then_the_last_hole()
    {
        var nodes = Holed(Box(100, 40, 10), ("a", 0, 0, 6), ("b", 30, 0, 6));
        nodes.Add(N("sink", "op.chamfer", ("edges", Sel.Edges(Ref(nodes[^1]), Rims + ".GroupBy(Axis.X).First()")), ("length", Mm(2))));
        nodes.Add(There("tail", nodes[^1]));
        await OnlyTheLast(nodes, Rims + ".GroupBy(Axis.X).Last()", Off("sink"), Off("holeb"));
    }

    // Pins one on another, or in one another's holes, joined.
    private static List<Node> Joined(params (string Name, double D, double H, double Z)[] pins)
    {
        var nodes = new List<Node>();
        Node? all = null;
        foreach (var (name, d, h, z) in pins)
        {
            var pin = Pin(name, d, h);
            var there = There(name + " there", pin, 0, 0, z);
            nodes.AddRange([pin, there]);
            if (all is not null)
            {
                nodes.Add(N(name + " on", "op.join", ("target", Ref(all)), ("tool", Ref(there))));
            }

            all = nodes[^1];
        }

        return nodes;
    }

    [Fact]
    public async Task A_step_of_a_shaft_made_larger_is_still_that_step()
    {
        (string, double, double, double)[] shaft = [("wide", 40, 20, 0), ("middle", 28, 20, 20), ("thin", 16, 20, 40)];
        await Quiet(Joined(shaft), ".Where(GeomType.Circle).GroupBy(Axis.Z)[^2].GroupBy(ShapeKey.Length).Last()", Set("middle", "diameter", Mm(32)), Set("middle", "diameter", Mm(36)));
        await Quiet(Joined(shaft), ".Where(GeomType.Circle).GroupBy(Axis.Z)[1].GroupBy(ShapeKey.Length).Last()", Set("wide", "diameter", Mm(44)));
    }

    [Fact]
    public async Task A_groove_in_a_face_made_wider_is_still_that_groove()
    {
        // A ring cut into a disc's top: the outer of its two rims there, whose fellows have the same middle.
        List<Node> Grooved()
        {
            var plate = Disc(60, 12);
            var (outer, inner) = (Pin("outer", 40, 6), Pin("inner", 28, 20));
            var ring = N("ring", "op.cut", ("target", Ref(outer)), ("tool", Ref(inner)));
            var there = There("ring there", ring, 0, 0, 6);
            return [plate, outer, inner, ring, there, N("grooved", "op.cut", ("target", Ref(plate)), ("tool", Ref(there)))];
        }

        await Quiet(Grooved(), Rims + ".GroupBy(ShapeKey.Length)[1]", Set("outer", "diameter", Mm(44)), Set("inner", "diameter", Mm(30)));
        await Quiet(Grooved(), Rims + ".GroupBy(ShapeKey.Length)[0]", Set("inner", "diameter", Mm(24)), Set("outer", "diameter", Mm(46)));
    }

    [Fact]
    public async Task One_of_several_bodies_taken_away_is_nothing_to_the_others()
    {
        List<Node> Apart()
        {
            var nodes = new List<Node>();
            foreach (var (name, x) in new[] { ("a", -40.0), ("b", 0.0), ("c", 40.0) })
            {
                var pin = Pin(name, 12, 10);
                nodes.AddRange([pin, There(name + " there", pin, x)]);
            }

            var some = N("some", "op.join", ("target", Ref(nodes[1])), ("tool", Ref(nodes[3])));
            return [.. nodes, some, N("all", "op.join", ("target", Ref(some)), ("tool", Ref(nodes[5])))];
        }

        await Quiet(Apart(), Rims + ".GroupBy(Axis.X)[0]", Off("all"), Off("some"));
        await Quiet(Apart(), Rims + ".GroupBy(Axis.X)[1]", Off("all"));
        // The one that was chosen gone, the one taken in its place is another, and each is said where it is.
        var store = await OnlyTheLast(Apart(), Rims + ".GroupBy(Axis.X).Last()", Off("all"));
        Assert.Contains("(-6, 0, 5) mm", Said(store));
        Assert.Contains("(34, 0, 5) mm", Said(store));
    }

    [Fact]
    public async Task What_was_said_stands_until_it_is_answered_and_undo_takes_back_one_edit()
    {
        var nodes = Holed(Box(100, 40, 10), ("a", -30, 0, 8), ("b", 0, 0, 8), ("c", 30, 0, 8));
        var store = await OnlyTheLast(nodes, Rims + ".GroupBy(Axis.X).Last()", Set("plate", "length", Mm(110)), Off("holec"));
        var first = Said(store)!.Replace("Edges: ", "", StringComparison.Ordinal); // the node says which input it is of; what stands is the selector's own
        Expectation Held() => Sel.In(store.State.Graph[Id(store, "chamfer")]).Expect!;
        Assert.Null(Held().Doubt);

        // A later edit changes nothing of it: it is said again, and the hole that was chosen is still the one remembered.
        await Edit(store, Set("plate", "width", Mm(50)));
        Assert.NotNull(Said(store));
        Assert.Equal(Expectation.NotAnswered + first, InWords.Plain(Held().Doubt!));
        Assert.Equal(26, Assert.Single(Held().Elements!).At[0], 3);

        // The hole put back, on a part changed since: nothing of it differs now, and it still isn't answered.
        await Edit(store, Off("holec", false));
        Assert.Equal($"Edges: {Expectation.NotAnswered}{first}", Said(store));
        await Edit(store, Set("plate", "height", Mm(12)));
        Assert.Equal($"Edges: {Expectation.NotAnswered}{first}", Said(store));

        // Saved, opened and exported, it is said just so.
        var text = GraphFile.Write(store.State.Graph);
        var opened = new PumpedStore();
        opened.Dispatch(_ => Commands.Opened(GraphFile.Read(text), "part.swarf"));
        await opened.Settle();
        Assert.Equal(Said(store), Said(opened));
        Assert.Equal(text, GraphFile.Write(opened.State.Graph));
        Assert.Contains("Doubt = ", CSharpExport.Export(store.State.Graph));

        // Each undo takes back one edit, and what is remembered with it.
        store.Dispatch(Commands.Undo);
        store.Dispatch(Commands.Undo);
        store.Dispatch(Commands.Undo);
        await store.Settle();
        Assert.Equal($"Edges: {first}", Said(store));
        Assert.Null(Held().Doubt);

        // Put back on the part as it was: just as it was chosen, there is nothing to say, then or after.
        await Edit(store, Off("holec", false));
        Assert.Null(Said(store));
        await Edit(store, Set("plate", "height", Mm(14)));
        Assert.Null(Said(store));
        Assert.Null(Held().Doubt);
    }

    [Fact]
    public async Task Remembering_answers_it_and_the_next_edit_is_compared_with_that()
    {
        var store = await OnlyTheLast(Holed(Box(100, 40, 10), ("a", -30, 0, 8), ("b", 0, 0, 8), ("c", 30, 0, 8)), Rims + ".GroupBy(Axis.X).Last()", Off("holec"));
        await Edit(store, Set("plate", "width", Mm(50)));
        Assert.NotNull(Said(store));
        store.Dispatch(s => Commands.Remember(s, Id(store, "chamfer"), "edges"));
        await store.Settle();
        Assert.Null(Said(store));
        await Edit(store, Set("plate", "width", Mm(60)));
        Assert.Null(Said(store));
        await Edit(store, Off("holeb"));
        Assert.NotNull(Said(store));
    }

    [Fact]
    public async Task Small_tips_that_add_up_are_said()
    {
        // A wedge's slope a few degrees steeper each time: its face goes further than an element may turn and be the same.
        var plate = Box(80, 40, 10);
        var knife = N("knife", "part.box", ("length", Mm(200)), ("width", Mm(100)), ("height", Mm(40)), ("align", Centre));
        var up = There("knife up", knife, 0, 0, 24);
        var tipped = N("tipped", "op.rotate", ("shape", Ref(up)), ("axis", new Literal(AxisValue.Named("Y")!)), ("angle", Deg(2)));
        List<Node> nodes = [plate, knife, up, tipped, N("sloped", "op.cut", ("target", Ref(plate)), ("tool", Ref(tipped)))];
        var store = await Opened(nodes, ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last()");
        var steps = 0;
        for (var by = 4; by <= 20 && Said(store) is null; by += 2, steps++)
        {
            await Edit(store, Set("tipped", "angle", Deg(by)));
        }

        Assert.InRange(steps, 5, 7);
    }

    [Fact]
    public async Task An_edit_made_before_the_last_was_worked_out_is_compared_over_both()
    {
        var store = await Opened(Holed(Box(100, 40, 10), ("a", -30, 0, 8), ("b", 0, 0, 8), ("c", 30, 0, 8)), Rims + ".GroupBy(Axis.X).Last()");
        var then = Sel.In(store.State.Graph[Id(store, "chamfer")]).Expect;
        store.Dispatch(s => Commands.Edit(s, Off("holec")(s.Graph)));
        store.Dispatch(s => Commands.Edit(s, Set("plate", "height", Mm(14))(s.Graph)));
        Assert.Equal(then, Sel.In(store.State.Graph[Id(store, "chamfer")]).Expect);
        await store.Settle();
        Assert.NotNull(Said(store));
    }

    [Fact]
    public async Task A_copy_is_of_what_its_original_selects_and_one_whose_original_is_gone_says_so()
    {
        var registry = Registry.Default;
        var store = await Opened(Holed(Box(100, 40, 10), ("a", -30, 0, 8), ("b", 0, 0, 8), ("c", 30, 0, 8)), Rims + ".GroupBy(Axis.X).Last()");
        await Edit(store, Set("plate", "length", Mm(120)));
        var clip = Clip.Of(store.State, [Id(store, "chamfer")])!;
        store.Dispatch(s => Commands.Paste(s, registry, clip).State);
        await store.Settle();
        var copy = store.State.Graph.EveryNode().Last(n => n.Operation == "op.chamfer").Name!;
        Assert.Null(Said(store, copy));
        store.Dispatch(Commands.Undo);
        await store.Settle();

        // The original gone, and the part changed since it was copied.
        store.Dispatch(s => Commands.DeleteNode(s, Id(store, "chamfer"), registry));
        await store.Settle();
        store.Dispatch(s => Commands.Paste(s, registry, clip).State);
        await store.Settle();
        Assert.Null(Said(store));
        store.Dispatch(Commands.Undo);
        await store.Settle();
        await Edit(store, Set("plate", "length", Mm(140)));
        store.Dispatch(s => Commands.Paste(s, registry, clip).State);
        await store.Settle();
        Assert.Contains("pasted", Said(store));
    }
}
