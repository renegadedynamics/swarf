using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.BothWays;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What a loft follows besides its sections (step 12b of docs/kerf-features.md): rails its sides run along, a centreline it is
/// kept square to, and a ring, whose last section runs on to its first. Each is worked out by the graph, by the graph saved and
/// reopened and by the C# it exports, and measured here on the solid itself, not from what Kerf reports of it.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(9, "Lofts along rails and centrelines, each worked out by the graph, by the file reopened and by its C#: about a minute in all (26 December 2026).")]
public sealed class LoftFollowTests
{
    private static Node At(Node sketch, double height, string plane = "XY") => Node("sketch.place", ("sketch", Ref(sketch)), ("plane", PlaneOf(plane, height)));

    private static Node List(params Node[] items) => Node("value.list").WithBlocks(Block.Of("items", items));

    private static Argument Refs(params Node[] nodes) => new ArgumentList([.. nodes.Select(n => (Argument)Ref(n))]);

    private static Node Tip(double x, double y, double z) => Node("value.vector", ("x", Mm(x)), ("y", Mm(y)), ("z", Mm(z)));

    private static Node Through(params (double X, double Y, double Z)[] points) =>
        Node("curve.spline", ("points", new ArgumentList([.. points.Select(p => (Argument)Vector(p.X, p.Y, p.Z))])));

    private static Node Bent(params (double X, double Y, double Z)[] points) =>
        Node("curve.polyline", ("points", new ArgumentList([.. points.Select(p => (Argument)Vector(p.X, p.Y, p.Z))])));

    private static Node Loft(params (string, Argument)[] given) => Node("op.loft", [("sections", Up), ("result", Choice("new")), .. given]);

    private static (string, Argument)[] Rails(params Node[] rails) => [("follow", Choice("rails")), ("rails", Refs(rails))];

    private static (string, Argument)[] Centreline(Node curve) => [("follow", Choice("centreline")), ("centreline", Ref(curve))];

    private static readonly (string, Argument) Ring = ("ends", Choice("ring"));

    private static Part PartOf(Value v) => v is PartValue p ? p.Part
        : throw new Xunit.Sdk.XunitException(v is ErrorValue e ? $"{e.Code}: {e.Message} / {e.Try} / {e.Detail}" : $"Not a solid: {v}");

    private static async Task<(Part Part, Value Value)> Made(params Node[] nodes)
    {
        var value = await Last(nodes);
        var part = PartOf(value);
        Assert.True(part.IsValid);
        return (part, value);
    }

    private static async Task<ErrorValue> Refused(string code, string? input, params Node[] nodes)
    {
        var error = ErrorOf(await Last(nodes));
        Assert.True(error.Code == code, $"{error.Code}: {error.Message} / {error.Detail}");
        Assert.Equal(input, error.Input);
        Assert.False(string.IsNullOrEmpty(error.Try), $"{error.Message} says nothing to try");
        return error;
    }

    // How far the furthest of these places is from the solid's faces.
    private static double Off(Part part, IEnumerable<Point3D> places)
    {
        var faces = part.Faces().Select(f => (Shape)f).ToList();
        return places.Max(p => faces.Min(f => f.DistanceTo(p)));
    }

    // Places on a curve through these points, worked out from the points as the node does.
    private static async Task<List<Point3D>> On(Node curve, params Node[] before)
    {
        var graph = Linked([.. before, curve]);
        var value = (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[curve.Id];
        return value is SketchValue sketch ? [.. sketch.Sketch.Edges().SelectMany(e => Enumerable.Range(0, 21).Select(k => e.PositionAt(k / 20.0)))]
            : [.. ((CurveValue)value).Segments.SelectMany(s => Enumerable.Range(0, 21).Select(k => s.PositionAt(k / 20.0)))];
    }

    private static Literal Bool(bool b) => new(new BooleanValue(b));

    private static readonly (double, double, double)[] Bow = [(10, 0, 0), (14, 0, 15), (10, 0, 30)];

    // ----- Rails

    [Theory]
    [InlineData("smooth")]
    [InlineData("no-bulge")]
    public async Task The_sides_run_along_a_rail_whichever_way_it_is_drawn(string between)
    {
        var square = Rect(20, 20);
        foreach (var points in new[] { Bow, [.. Bow.Reverse()] })
        {
            var rail = Through(points);
            var (part, _) = await Made(square, rail, List(At(square, 0), At(square, 30)), Loft([("between", Choice(between)), .. Rails(rail)]));
            Assert.True(Off(part, await On(rail)) < 1e-6);
            Assert.Equal(14, part.Bounds().Value.Maximum.X, 0.05);
            Assert.True(part.Volume > 12000);
        }
    }

    [Fact]
    public async Task Rails_on_every_side_shape_all_of_it_and_may_run_past_the_ends()
    {
        var disc = Disc(10);
        var rails = new[]
        {
            Through((8, 0, -10), (10, 0, 0), (14, 0, 15), (10, 0, 30), (8, 0, 40)),
            Through((0, 10, 0), (0, 12, 15), (0, 10, 30)),
            Through((-10, 0, 0), (-14, 0, 15), (-10, 0, 30)),
            Through((0, -10, 30), (0, -12, 15), (0, -10, 0)),
        };
        var (part, _) = await Made([disc, .. rails, List(At(disc, 0), At(disc, 30)), Loft(Rails(rails))]);
        foreach (var rail in rails)
        {
            Assert.True(Off(part, (await On(rail)).Where(p => p.Z is >= 0 and <= 30)) < 1e-6);
        }

        Assert.Equal((0, 30), (Math.Round(part.Bounds().Value.Minimum.Z, 6), Math.Round(part.Bounds().Value.Maximum.Z, 6)));
    }

    [Fact]
    public async Task A_rail_may_be_a_sketchs_curves_edges_of_a_solid_or_edges_as_one_curve()
    {
        var square = Rect(20, 20);
        // A line and an arc that join smoothly, drawn on XZ: straight up, then outwards.
        var drawn = Sketch(string.Join('\n', "line a (10, 0) (10, 10)", "arc r (30, 10) (13, 20.535653752852738) (10, 10)", "fix a", "fix r"));
        var side = Node("sketch.place", ("sketch", Ref(drawn)), ("plane", PlaneOf("XZ")));
        var wide = Rect(26, 20);
        var (part, _) = await Made(square, wide, drawn, side, List(At(square, 0), At(wide, 20.535653752852738)), Loft(Rails(side)));
        Assert.True(Off(part, await SketchOn(side, drawn)) < 1e-6);

        var box = Node("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(30)));
        var picked = Select("select.edges", Ref(box), ".ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()");
        foreach (var edge in new[] { Node("curve.of-edges", ("edges", picked)), Node("select.edges", ("select", picked)) })
        {
            var (straight, _) = await Made(square, box, edge, List(At(square, 0), At(square, 30)), Loft(Rails(edge)));
            Assert.Equal(12000, straight.Volume, 1e-6);
        }
    }

    [Fact]
    public async Task A_turned_solids_own_edges_are_rails_and_a_centreline_to_sections_turned_as_it_is()
    {
        // Every place on them is rounded, by the turn: near enough to each other for Kerf's 0.00000005 mm.
        var axis = Call("axis.along", ("point", Vector(3, -7, 11)), ("direction", Vector(1, 2, 3)));
        Node Turn(Node of) => Node("op.rotate", ("shape", Ref(of)), ("axis", axis), ("angle", Deg(33)));
        var box = Node("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(30)));
        var (square, turned) = (Rect(20, 20), Turn(box));
        var (low, high) = (At(square, 0), At(square, 30));
        Selector Side(string rule) => Select("select.edges", Ref(turned), rule);
        var graph = Linked(box, turned);
        var part = PartOf((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[turned.Id]);
        var number = part.Edges().Select((e, n) => (Length: e.PositionAt(0).DistanceTo(e.PositionAt(1)), n)).First(e => Math.Abs(e.Length - 30) < 1e-6).n;
        var edge = Node("curve.of-edges", ("edges", Side($".Numbered({number})")));
        Node[] sections = [low, high, List(Turn(low), Turn(high))];
        Assert.Equal(12000, (await Made([box, square, turned, edge, .. sections, Loft(Rails(edge))])).Part.Volume, 1e-6);
        Assert.Equal(12000, (await Made([box, square, turned, edge, .. sections, Loft(Centreline(edge))])).Part.Volume, 1e-6);
        // The centreline picked on the loft itself.
        Assert.Equal(12000, (await Made([box, square, turned, .. sections,
            Loft(("follow", Choice("centreline")), ("centreline", Side($".Numbered({number})")))])).Part.Volume, 1e-6);
    }

    [Fact]
    public async Task Rails_may_be_a_List_node_of_curves()
    {
        var (square, bow) = (Rect(20, 20), Through(Bow));
        var listed = List(bow);
        var (part, _) = await Made(square, listed, List(At(square, 0), At(square, 30)), Loft(("follow", Choice("rails")), ("rails", Ref(listed))));
        Assert.True(Off(part, await On(bow)) < 1e-6);
        var wrong = List(Tip(1, 2, 3));
        Assert.StartsWith("Rail 1 isn't a curve", (await Refused("swarf.wrong-argument", "rails", square, wrong, List(At(square, 0), At(square, 30)),
            Loft(("follow", Choice("rails")), ("rails", Ref(wrong))))).Message);
    }

    private static async Task<List<Point3D>> SketchOn(Node placed, Node drawn)
    {
        var value = (SketchValue)(await new Evaluator().Evaluate(Linked(drawn, placed), TestContext.Current.CancellationToken))[placed.Id];
        return [.. value.Sketch.Edges().SelectMany(e => Enumerable.Range(0, 11).Select(k => e.PositionAt(k / 10.0)))];
    }

    [Fact]
    public async Task Rails_go_with_ends_points_names_holes_and_straight_sides()
    {
        var square = Rect(20, 20);
        // To a sharp tip, by its corners: each rail passes through the point.
        var ribs = new[] { (1, 1), (-1, 1), (-1, -1), (1, -1) }.Select(c => Through((10 * c.Item1, 10 * c.Item2, 0), (8 * c.Item1, 8 * c.Item2, 15), (0, 0, 30))).ToArray();
        var (spire, _) = await Made([square, .. ribs, List(At(square, 0), Tip(0, 0, 30)), Loft(Rails(ribs))]);
        Assert.True(Off(spire, await On(ribs[0])) < 1e-6);
        Assert.True(spire.Volume > 6900); // a plain pyramid's is 4000
        // Up its side's middle, where a section between takes it.
        var (ogive, less) = (Through((10, 0, 0), (8, 0, 15), (0, 0, 30)), Rect(16, 16));
        Assert.True(Off((await Made(square, less, ogive, List(At(square, 0), At(less, 15), Tip(0, 0, 30)), Loft(Rails(ogive)))).Part, await On(ogive)) < 1e-6);
        // Straight sides, the rail a straight line up them; and bent at the section between.
        var line = Node("curve.line", ("start", Vector(10, 0, 0)), ("end", Vector(10, 0, 30)));
        Assert.Equal(12000, (await Made(square, line, List(At(square, 0), At(square, 30)), Loft([("between", Choice("straight")), .. Rails(line)]))).Part.Volume, 1e-6);
        var wide = Rect(28, 28);
        var kinked = Bent((10, 0, 0), (14, 0, 15), (10, 0, 30));
        Assert.True(Off((await Made(square, wide, kinked, List(At(square, 0), At(wide, 15), At(square, 30)), Loft([("between", Choice("straight")), .. Rails(kinked)]))).Part, await On(kinked)) < 1e-6);
        // Holes run through beside it.
        var hole = Disc(4);
        var holed = Node("op.cut", ("target", Ref(square)), ("tool", Ref(hole)));
        var bow = Through(Bow);
        var (tube, _) = await Made(square, hole, holed, bow, List(At(holed, 0), At(holed, 30)), Loft(Rails(bow)));
        Assert.True(Off(tube, await On(bow)) < 1e-6);
        Assert.True(tube.Volume < 12500);
        // And joined at a named corner.
        var named = Sketch("line l0 (-10, -10) (10, -10)\nline l1 (10, -10) (10, 10)\nline l2 (10, 10) (-10, 10)\nline l3 (-10, 10) (-10, -10)\na: name l2.start");
        var (joined, _) = await Made(named, bow, List(At(named, 0), At(named, 30)), Loft([("joins", Choice("named")), .. Rails(bow)]));
        Assert.True(Off(joined, await On(bow)) < 1e-6);
    }

    [Fact]
    public async Task What_no_rail_can_do_is_refused_by_the_rails_number()
    {
        var square = Rect(20, 20);
        var good = Through(Bow);
        async Task<ErrorValue> Refuses(string code, string? input, params Node[] rails) =>
            await Refused(code, input, [square, .. rails, List(At(square, 0), At(square, 30)), Loft(Rails(rails))]);

        Assert.StartsWith("Rail 2 misses section 1 by 0.01 mm", (await Refuses("modeling.loft-rail-off-section", null, good, Through((-10.01, 0, 0), (-14, 0, 15), (-10, 0, 30)))).Message);
        Assert.StartsWith("Rail 1 turns a corner of 29.9° between", (await Refuses("modeling.loft-rail-not-smooth", null, Bent(Bow))).Message);
        Assert.StartsWith("Rail 1 and rail 2 meet or cross", (await Refuses("modeling.loft-rails-cross", null,
            Node("curve.line", ("start", Vector(10, -5, 0)), ("end", Vector(10, 5, 30))), Node("curve.line", ("start", Vector(10, 5, 0)), ("end", Vector(10, -5, 30))))).Message);
        var box = Box(20, 20, 30);
        var corners = Node("select.edges", ("select", Select("select.edges", Ref(box), ".ParallelTo(Axis.Z)")));
        var apart = await Refused("swarf.not-one-curve", "rails", square, box, corners, List(At(square, -15), At(square, 15)), Loft(Rails(corners)));
        Assert.StartsWith("Rail 1 isn't one curve to follow. ", apart.Message);
        var none = await Refused("swarf.loft-no-rails", "rails", square, List(At(square, 0), At(square, 30)), Loft(("follow", Choice("rails")), ("rails", Refs())));
        Assert.Contains("has none in it", none.Message);
        // The one curve twice, whichever way it is drawn.
        var twice = await Refuses("swarf.loft-rail-twice", "rails", good, Through([.. Bow.Reverse()]));
        Assert.StartsWith("Rail 2 is the same curve as rail 1", twice.Message);
    }

    // A straight run from (foot, 0) up to (0, height) on XZ, with a smooth bead of three arcs on it, so far along.
    private static Node Beaded(double foot, double height, double radius, double degrees, double along)
    {
        var length = Math.Sqrt(foot * foot + height * height);
        string At(double s, double h) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"({foot - foot / length * s + height / length * h:R}, {height / length * s + foot / length * h:R})");
        var (sin, cos, mid) = (Math.Sin(degrees * Math.PI / 180), Math.Cos(degrees * Math.PI / 180), length * along);
        var (half, top) = (2 * radius * sin, 2 * radius * (1 - cos));
        var (a, b, c, d) = (At(mid - half, 0), At(mid - half / 2, top / 2), At(mid + half / 2, top / 2), At(mid + half, 0));
        return Sketch(string.Join('\n', $"line a {At(0, 0)} {a}", $"arc b {At(mid - half, radius)} {b} {a}", $"arc c {At(mid, top - radius)} {b} {c}", $"arc d {At(mid + half, radius)} {d} {c}",
            $"line e {d} {At(length, 0)}", "fix a", "fix b", "fix c", "fix d", "fix e"));
    }

    [Theory]
    [InlineData(200, 300, 6.9, 60, 0.5, "smooth")]
    [InlineData(200, 300, 6.9, 60, 0.5, "straight")]
    [InlineData(200, 300, 6.9, 60, 0.5, "no-bulge")]
    [InlineData(20, 30, 0.6, 30, 0.5, "smooth")]
    [InlineData(20, 30, 0.6, 30, 0.05, "smooth")]
    [InlineData(20, 30, 0.05, 30, 0.31, "smooth")]
    public async Task A_rail_to_a_point_is_followed_from_no_corner_however_short_its_bend(double width, double height, double radius, double degrees, double along, string between)
    {
        // Kerf 0.12.1 left such a rail out, made a plain pyramid, along the rail everywhere but at the bead, and reported the rail followed exactly.
        var (square, drawn) = (Rect(width, width), Beaded(width / 2, height, radius, degrees, along));
        var rail = Node("sketch.place", ("sketch", Ref(drawn)), ("plane", PlaneOf("XZ")));
        var (part, _) = await Made(square, drawn, rail, List(At(square, 0), Tip(0, 0, height)), Loft([("between", Choice(between)), .. Rails(rail)]));
        Assert.True(Off(part, await On(rail, drawn)) < 1e-5);
    }

    [Fact]
    public async Task A_rail_that_bends_where_the_loft_is_all_but_a_point_is_refused_as_not_proved()
    {
        // The bead is half as wide as the loft is there, and pushes the far side through it.
        var (square, drawn) = (Rect(20, 20), Beaded(10, 30, 0.6, 30, 0.945));
        var rail = Node("sketch.place", ("sketch", Ref(drawn)), ("plane", PlaneOf("XZ")));
        await Refused("modeling.loft-not-proved", null, square, drawn, rail, List(At(square, 0), Tip(0, 0, 30)), Loft(Rails(rail)));
    }

    [Fact]
    public async Task A_rail_up_the_middle_of_a_face_is_followed_too()
    {
        // Round a disc to a point Kerf makes two faces of four rails, so two of the rails are no edge of the solid.
        var disc = Disc(10);
        var ribs = new[] { (1, 0), (0, 1), (-1, 0), (0, -1) }.Select(c => Through((10 * c.Item1, 10 * c.Item2, 0), (8 * c.Item1, 8 * c.Item2, 15), (0, 0, 30))).ToArray();
        foreach (var sections in new[] { List(At(disc, 0), Tip(0, 0, 30)), List(Tip(0, 0, 30), At(disc, 0)) })
        {
            var (part, _) = await Made([disc, .. ribs, sections, Loft(Rails(ribs))]);
            foreach (var rib in ribs)
            {
                Assert.True(Off(part, await On(rib)) < 1e-6);
            }
        }
    }

    [Fact]
    public async Task A_shape_between_two_points_follows_a_rail_through_no_corner()
    {
        var square = Rect(20, 20);
        var side = Through((0, 0, 0), (7, 0, 6), (10, 0, 15), (0, 0, 30));
        var (part, _) = await Made(square, side, List(Tip(0, 0, 0), At(square, 15), Tip(0, 0, 30)), Loft(Rails(side)));
        Assert.True(Off(part, await On(side)) < 1e-6);
    }

    [Fact]
    public async Task A_rail_to_a_point_off_to_one_side_is_refused_in_words_that_help()
    {
        var square = Rect(20, 20);
        var rail = Through((10, 10, 0), (9, 7, 15), (3, 0, 30));
        var error = await Refused("modeling.loft-inexact", null, square, rail, List(At(square, 0), Tip(3, 0, 30)), Loft(Rails(rail)));
        Assert.StartsWith("The loft can't be made to follow its rails to a point that isn't over the middle", error.Message);
        Assert.StartsWith("End on a small section instead of the point", error.Try);
        // The small section, as it says.
        var small = Rect(1, 1);
        var raised = At(small, 30);
        var onto = Node("op.move", ("shape", Ref(raised)), ("by", Vector(3, 0, 0)));
        var ended = Through((10, 10, 0), (9, 7, 15), (3.5, 0.5, 30));
        var (part, _) = await Made(square, ended, small, raised, List(At(square, 0), onto), Loft(Rails(ended)));
        Assert.True(Off(part, await On(ended)) < 1e-6);
    }

    [Fact]
    public async Task An_item_that_is_off_in_a_List_is_said_on_the_loft_made_without_it()
    {
        var square = Rect(20, 20);
        var (bow, back) = (Through(Bow), Through((-10, 0, 0), (-14, 0, 15), (-10, 0, 30)));
        var token = TestContext.Current.CancellationToken;
        async Task Says(string words, params Node[] nodes)
        {
            var graph = Linked(nodes);
            var value = (await new Evaluator().Evaluate(graph, token))[graph.Nodes[^1].Id];
            PartOf(value);
            var said = Assert.Single(value.Warnings, w => w.Code == "swarf.loft-item-off");
            Assert.Equal(words, said.Message);
            var kept = new List<IReadOnlyList<string>>();
            Assert.IsAssignableFrom<Part>(Assert.Single(ExportSweep.Build([CSharpExport.Export(graph)], null, words: kept)));
            Assert.Contains(kept.Single(), w => w.Contains(words, StringComparison.Ordinal));
        }

        var away = Rect(20, 20) with { Suppressed = true };
        var listed = List(bow, back with { Suppressed = true });
        await Says("Item 2 of the list of rails is off, so the loft was made without it.", square, listed, List(At(square, 0), At(square, 30)), Loft(("follow", Choice("rails")), ("rails", Ref(listed))));
        await Says("Item 2 of the list of sections is off, so the loft was made without it.", square, away, List(At(square, 0), At(away, 10), At(square, 30)), Loft());
        await Says("Items 1 and 3 of the list of sections are off, so the loft was made without them.", square, away,
            List(At(away, -9), At(square, 0), At(away, 10), At(square, 30)), Loft());
        // A step that is off hands on what it works on, so nothing is left out of the list.
        var narrow = Rect(16, 16);
        var through = Linked(square, narrow, List(At(square, 0), At(square, 30), At(narrow, 60) with { Suppressed = true }), Loft());
        Assert.DoesNotContain((await new Evaluator().Evaluate(through, token))[through.Nodes[^1].Id].Warnings, w => w.Code == "swarf.loft-item-off");
        // All of them off is no rails at all.
        var none = List(bow with { Suppressed = true });
        Assert.Contains("none that is on", (await Refused("swarf.loft-no-rails", "rails", square, none, List(At(square, 0), At(square, 30)), Loft(("follow", Choice("rails")), ("rails", Ref(none))))).Message);
    }

    public static TheoryData<string> Routes => ["itself", "path", "nested path", "group", "nested group", "group of a path's", "push", "push twice", "push in a loop", "a loop's from", "loop", "if", "else", "from", "function",
                                                "function's input", "function's push", "function's group", "list in a list", "a push off", "group pushed onto"];

    /// <summary>What a List was made without goes with it by every way a list is handed on: the loft says the same, in the graph
    /// and in its code, whichever way the list came to it, and makes the same solid.</summary>
    [Theory]
    [MemberData(nameof(Routes))]
    public async Task What_a_list_was_made_without_goes_wherever_the_list_does(string route)
    {
        var (square, away) = (Rect(20, 20), Rect(9, 9) with { Suppressed = true });
        var functions = new List<Function>();
        Node Group(string name, params Node[] nodes) => Node(Flow.Group).Named(name).WithBlocks(Block.Of("nodes", nodes));
        Argument Path(Node root, params object[] steps) =>
            new PathReference(Ref(root), steps.Select(st => st is string name ? (PathStep)new NameStep(name) : new IndexStep((int)st)).ToSchematiqList());
        Node Push(Argument onto, Node item) => Node("list.push", ("list", onto), ("item", Ref(item)));
        Node Repeat(Argument? from, double count = 2) => Node(Flow.Repeat, [("count", Plain(count)), .. from is null ? Array.Empty<(string, Argument)>() : [("from", from)]]);
        Node Function(Node[] body, params (string, Argument)[] given)
        {
            functions.Add(new Function("fn.secs", "Secs", given.Select(g => new FunctionInput(g.Item1, ValueKind.List)).ToSchematiqList(), Body(body)));
            return Graphs.Node.Create("fn.secs", 1, given);
        }

        // Three items, the second off, and what more is pushed on after; each of 20 mm squares, so a prism whatever its height.
        var (low, high, more) = (At(square, 0), At(square, 30), At(square, 45));
        var list = List(low, away with { Id = NodeId.New() }, high).Named("secs");
        (Node[] Nodes, Argument Sections, double Height) Made()
        {
            switch (route)
            {
                case "itself": return ([list], Ref(list), 30);
                case "path": { var g = Group("grp", list); return ([g], Path(g, "secs"), 30); }
                case "nested path": { var g = Group("outer", Group("grp", list)); return ([g], Path(g, "grp", "secs"), 30); }
                case "group": { var g = Group("grp", list); return ([g], Ref(g), 30); }
                case "nested group": { var g = Group("outer", Group("grp", list)); return ([g], Ref(g), 30); }
                case "group of a path's": { var g = Group("outer", Group("grp", list)); return ([g], Path(g, "grp"), 30); }
                case "push": { var p = Push(Ref(list), more); return ([list, more, p], Ref(p), 45); }
                case "push twice": { var (p, top) = (Push(Ref(list), more), At(square, 60)); var q = Push(Ref(p), top); return ([list, more, p, top, q], Ref(q), 60); }
                case "group pushed onto": { var g = Group("grp", list); var p = Push(Ref(g), more); return ([g, more, p], Ref(p), 45); }
                case "a push off": { var p = Push(Ref(list), more) with { Suppressed = true }; return ([list, more, p], Ref(p), 30); }
                case "push in a loop":
                {
                    var loop = Repeat(Ref(list), 1);
                    loop = loop.WithBlocks(Block.Of("body", Push(Ref(loop), more)));
                    return ([list, more, loop], Ref(loop), 45);
                }

                case "a loop's from": { var loop = Repeat(Ref(list)); return ([list, loop.WithBlocks(Block.Of("body"))], Ref(loop), 30); }
                case "loop": { var first = List(At(square, 0), At(square, 9)); var loop = Repeat(Ref(first)).WithBlocks(Block.Of("body", list)); return ([first, loop], Ref(loop), 30); }
                case "if": { var f = Node(Flow.If, ("condition", Bool(true))).WithBlocks(Block.Of("then", list), Block.Of("else", List(At(square, 0), At(square, 9)))); return ([f], Ref(f), 30); }
                case "else": { var f = Node(Flow.If, ("condition", Bool(false))).WithBlocks(Block.Of("then", List(At(square, 0), At(square, 9))), Block.Of("else", list)); return ([f], Ref(f), 30); }
                case "from": { var f = Node(Flow.If, ("condition", Bool(false)), ("from", Ref(list))).WithBlocks(Block.Of("then", List(At(square, 0), At(square, 9)))); return ([list, f], Ref(f), 30); }
                case "function":
                {
                    var own = Rect(20, 20);
                    var f = Function([own, List(At(own, 0), Rect(9, 9) with { Suppressed = true }, At(own, 30))]);
                    return ([f], Ref(f), 30);
                }

                case "function's group":
                {
                    var own = Rect(20, 20);
                    var f = Function([own, Group("grp", List(At(own, 0), Rect(9, 9) with { Suppressed = true }, At(own, 30)).Named("secs"))]);
                    return ([f], Path(f, "secs"), 30);
                }

                case "function's input":
                {
                    var f = Function([Node(Flow.Group).WithBlocks(Block.Of("nodes", Node(Flow.If, ("condition", Bool(false)), ("from", new Input("all"))).WithBlocks(Block.Of("then")).Named("out")))], ("all", Ref(list)));
                    return ([list, f], Path(f, "out"), 30);
                }

                case "function's push":
                {
                    var own = Rect(20, 20);
                    var top = At(own, 45);
                    var f = Function([own, top, Push(new Input("all"), top)], ("all", Ref(list)));
                    return ([list, f], Ref(f), 45);
                }

                case "list in a list": { var outer = List(List(At(square, 0), At(square, 9)), list); return ([outer], Path(outer, 1), 30); }
                default: throw new ArgumentException(route);
            }
        }

        var token = TestContext.Current.CancellationToken;
        async Task Says(string words, double volume, Graph graph)
        {
            var value = (await new Evaluator().Evaluate(graph, token))[graph.Nodes[^1].Id];
            Assert.Equal(volume, PartOf(value).Volume, 1e-3);
            Assert.Equal(words, Assert.Single(value.Warnings, w => w.Code == Lofts.ItemOff).Message);
            var kept = new List<IReadOnlyList<string>>();
            var part = Assert.IsAssignableFrom<Part>(Assert.Single(ExportSweep.Build([CSharpExport.Export(graph)], null, words: kept)));
            Assert.Equal(volume, part.Volume, 1e-3);
            Assert.Contains(words, Assert.Single(kept.Single(), w => w.Contains(Lofts.ItemOff, StringComparison.Ordinal)));
        }

        var (nodes, sections, height) = Made();
        await Says("Item 2 of the list of sections is off, so the loft was made without it.", 400 * height,
            Linked([square, .. nodes, Node("op.loft", ("sections", sections), ("between", Choice("straight")), ("result", Choice("new")))]) with { Functions = functions.ToSchematiqList() });
    }

    [Fact]
    public async Task Rails_say_so_by_a_path_and_a_push_and_a_list_with_none_off_never_does()
    {
        var square = Rect(20, 20);
        var token = TestContext.Current.CancellationToken;
        var (bow, back) = (Through(Bow), Through((-10, 0, 0), (-14, 0, 15), (-10, 0, 30)));
        foreach (var off in new[] { true, false })
        {
            var ribs = List(back with { Suppressed = off }).Named("ribs");
            var side = Through((0, 10, 0), (0, 12, 15), (0, 10, 30));
            var some = List(side, Through((0, -10, 0), (0, -12, 15), (0, -10, 30)) with { Suppressed = off }).Named("ribs");
            var group = Node(Flow.Group).Named("grp").WithBlocks(Block.Of("nodes", some));
            var path = new PathReference(Ref(group), SchematiqList.Create<PathStep>(new NameStep("ribs")));
            var push = Node("list.push", ("list", path), ("item", Ref(bow)));
            Node[] start = [square, bow];
            Node[] sections = [List(At(square, 0), At(square, 30))];
            foreach (var graph in new[]
                     {
                         Linked([.. start, group, .. sections, Loft(("follow", Choice("rails")), ("rails", path))]),
                         Linked([.. start, group, push, .. sections, Loft(("follow", Choice("rails")), ("rails", Ref(push)))]),
                     })
            {
                var value = (await new Evaluator().Evaluate(graph, token))[graph.Nodes[^1].Id];
                PartOf(value);
                Assert.Equal(off ? ["Item 2 of the list of rails is off, so the loft was made without it."] : Array.Empty<string>(), value.Warnings.Where(w => w.Code == Lofts.ItemOff).Select(w => w.Message));
                var kept = new List<IReadOnlyList<string>>();
                var code = CSharpExport.Export(graph);
                Assert.IsAssignableFrom<Part>(Assert.Single(ExportSweep.Build([code], null, words: kept)));
                Assert.Equal(off ? 1 : 0, kept.Single().Count(w => w.Contains(Lofts.ItemOff, StringComparison.Ordinal)));
                Assert.Equal(off, code.Contains("Lists.", StringComparison.Ordinal)); // the rest read as they did
            }

            // A list with nothing left in it can't say so in the code once more is pushed on: refused, never left unsaid.
            var filled = Node("list.push", ("list", Ref(ribs)), ("item", Ref(bow)));
            var bare = Linked([.. start, ribs, filled, .. sections, Loft(("follow", Choice("rails")), ("rails", Ref(filled)))]);
            var told = (await new Evaluator().Evaluate(bare, token))[bare.Nodes[^1].Id].Warnings.Where(w => w.Code == Lofts.ItemOff).Select(w => w.Message);
            Assert.Equal(off ? ["Item 1 of the list of rails is off, so the loft was made without it."] : Array.Empty<string>(), told);
            if (off)
            {
                Assert.Contains("every item of this list is off", Assert.Throws<ExportException>(() => CSharpExport.Export(bare)).Message, StringComparison.Ordinal);
            }
            else
            {
                CSharpExport.Export(bare);
            }
        }
    }

    [Fact]
    public async Task Sections_are_looked_at_before_rails_in_the_graph_and_in_its_code()
    {
        var (square, box) = (Rect(20, 20), Box(20, 20, 30));
        var corners = Node("select.edges", ("select", Select("select.edges", Ref(box), ".ParallelTo(Axis.Z)")));
        // One section, and a rail that is four: Refused holds the code to the graph's.
        await Refused("swarf.loft", null, square, box, corners, List(At(square, 0)), Loft(Rails(corners)));
    }

    [Fact]
    public async Task A_rail_from_one_shape_to_a_point_is_followed_wherever_it_leaves_the_shape()
    {
        // Kerf 0.12.1 left out a rail that starts at no corner, and its report said it was followed.
        var (square, disc) = (Rect(20, 20), Disc(10));
        var (ogive, side) = (Through((10, 0, 0), (8, 0, 15), (0, 0, 30)), Through((0, 10, 0), (0, 8, 15), (0, 0, 30)));
        foreach (var (shape, rail) in new[] { (square, ogive), (disc, side) })
        {
            foreach (var sections in new[] { List(At(shape, 0), Tip(0, 0, 30)), List(Tip(0, 0, 30), At(shape, 0)) })
            {
                Assert.True(Off((await Made(shape, rail, sections, Loft(Rails(rail)))).Part, await On(rail)) < 1e-6);
            }
        }

        // And a disc's from where its outline starts, turned to start at the rail, and with a section between.
        var start = Through((10, 0, 0), (8, 0, 15), (0, 0, 30));
        var turned = Node("op.rotate", ("shape", Ref(disc)), ("axis", Call("axis.along", ("point", Vector(0, 0, 0)), ("direction", Vector(0, 0, 1)))), ("angle", Deg(90)));
        var less = Disc(8);
        foreach (var (rail, nodes) in new (Node, Node[])[]
                 {
                     (start, [disc, start, List(At(disc, 0), Tip(0, 0, 30)), Loft(Rails(start))]),
                     (side, [disc, turned, side, List(At(turned, 0), Tip(0, 0, 30)), Loft(Rails(side))]),
                     (side, [disc, less, side, List(At(disc, 0), At(less, 15), Tip(0, 0, 30)), Loft(Rails(side))]),
                 })
        {
            Assert.True(Off((await Made(nodes)).Part, await On(rail)) < 1e-6);
        }
    }

    [Fact]
    public async Task A_rail_that_pulls_a_ridge_is_made_and_said()
    {
        var square = Rect(20, 20);
        var bow = Through(Bow);
        var (_, value) = await Made(square, bow, List(At(square, 0), At(square, 30)), Loft(Rails(bow)));
        var said = Assert.Single(value.Warnings, w => w.Code == "modeling.loft-rail-strained");
        Assert.StartsWith("Rail 1 pulls the loft into a ridge beside it", said.Message);
    }

    // ----- A centreline

    // A quarter bend of radius 40 on XZ, from the origin upwards to (40, 0, 40) along X; then on, straight, if asked.
    private static Node Quarter() => Node("sketch.place", ("sketch", Up), ("plane", PlaneOf("XZ")));

    private static Node Drawn(double on = 0) => Sketch(string.Join('\n', new[] { "arc r (40, 0) (40, 40) (0, 0)", "fix r" }
        .Concat(on > 0 ? [$"line s (40, 40) ({40 + on}, 40)", "fix s"] : [])));

    // A sketch turned about the bend's middle, by so much of the quarter.
    private static Node Turned(Node sketch, double degrees) => Node("op.rotate", ("shape", Ref(sketch)),
        ("axis", Call("axis.through", ("axis", AxisOf("Y")), ("point", Vector(40, 0, 0)))), ("angle", Deg(degrees)));

    [Theory]
    [InlineData("smooth")]
    [InlineData("straight")]
    [InlineData("no-bulge")]
    public async Task A_loft_is_kept_square_to_its_centreline_all_the_way_round_a_bend(string between)
    {
        var (disc, drawn) = (Disc(6), Drawn());
        var path = Quarter();
        var (part, value) = await Made(drawn, path, disc, List(At(disc, 0), Turned(disc, 90)), Loft([("between", Choice(between)), .. Centreline(path)]));
        // Pappus: the disc's area by the way its middle goes.
        Assert.Equal(Math.PI * 36 * 20 * Math.PI, part.Volume, 1e-3);
        Assert.DoesNotContain(value.Warnings, w => w.Code == "swarf.loft-section-tilted");
    }

    [Fact]
    public async Task Named_corners_join_along_a_bend_and_the_straight_after_it()
    {
        var named = Sketch("line l0 (-5, -5) (5, -5)\nline l1 (5, -5) (5, 5)\nline l2 (5, 5) (-5, 5)\nline l3 (-5, 5) (-5, -5)\na: name l0.start\nb: name l1.start\nc: name l2.start\nd: name l3.start");
        var drawn = Drawn(30);
        var path = Quarter();
        var end = Turned(named, 90);
        var moved = Node("op.move", ("shape", Ref(end)), ("by", Vector(30, 0, 0)));
        var (part, _) = await Made(drawn, path, named, end, List(At(named, 0), moved), Loft([("joins", Choice("named")), .. Centreline(path)]));
        Assert.Equal(100 * (20 * Math.PI + 30), part.Volume, 1e-3);
    }

    [Fact]
    public async Task A_section_that_leans_from_the_centreline_is_warned_of_by_its_number()
    {
        var square = Rect(20, 20);
        var slanted = Node("curve.line", ("start", Vector(0, 0, 0)), ("end", Vector(10, 0, 30)));
        var (_, value) = await Made(square, slanted, List(At(square, 0), At(square, 30)), Loft(Centreline(slanted)));
        var said = Assert.Single(value.Warnings, w => w.Code == "swarf.loft-section-tilted");
        Assert.StartsWith("Section 1 isn't square to the centreline, by 18.43°, the most of the 2 sections that aren't.", said.Message);
        // Closing to a point, the point is in no plane, so only the section is told of.
        var (_, tip) = await Made(square, slanted, List(At(square, 0), Tip(10, 0, 30)), Loft(Centreline(slanted)));
        var one = Assert.Single(tip.Warnings, w => w.Code == "swarf.loft-section-tilted");
        Assert.StartsWith("Section 1 isn't square to the centreline, by 18.43°. The loft", one.Message);
    }

    [Fact]
    public async Task A_centreline_no_loft_can_keep_to_is_refused_in_words()
    {
        var square = Rect(20, 20);
        async Task<ErrorValue> Refuses(string code, Node curve, params (string, Argument)[] more) =>
            await Refused(code, null, [square, curve, List(At(square, 0), At(square, 30)), Loft([.. Centreline(curve), .. more])]);

        Assert.StartsWith("The centreline doesn't pass through the plane of section 2", (await Refuses("modeling.loft-centerline-misses", Node("curve.line", ("start", Vector(0, 0, 0)), ("end", Vector(0, 0, 25))))).Message);
        Assert.StartsWith("The centreline turns a corner of ", (await Refuses("modeling.loft-centerline-corner", Bent((0, 0, 0), (8, 0, 15), (0, 0, 30)))).Message);
        var drawn = Drawn();
        var path = Quarter();
        var wide = Rect(90, 90);
        Assert.StartsWith("The centreline bends too tightly", (await Refused("modeling.loft-centerline-too-tight", null, drawn, path, wide, List(At(wide, 0), Turned(wide, 90)), Loft(Centreline(path)))).Message);
        var up = Node("curve.line", ("start", Vector(0, 0, 0)), ("end", Vector(0, 0, 30)));
        Assert.StartsWith("A loft along a centreline can close to a point only as a sharp tip",
            (await Refused("modeling.loft-options-conflict", null, square, up, List(At(square, 0), Tip(0, 0, 30)), Loft([.. Centreline(up), ("end", Choice("square"))]))).Message);
        var box = Box(20, 20, 10);
        Assert.StartsWith("A loft that follows a centreline can't carry on the curvature",
            (await Refused("modeling.loft-options-conflict", null, box, square, up, List(At(square, 5), At(square, 25)),
                Loft([.. Centreline(up), ("start", Choice("curvature")), ("start-faces", Select("select.faces", Ref(box), ".GroupBy(Axis.Z)[1]"))]))).Message);
    }

    [Fact]
    public async Task Rails_and_a_centreline_go_together_where_the_sections_are_square_to_it()
    {
        var square = Rect(20, 20);
        var (bow, up) = (Through(Bow), Node("curve.line", ("start", Vector(0, 0, 0)), ("end", Vector(0, 0, 30))));
        (string, Argument)[] both = [("follow", Choice("both")), ("rails", Refs(bow)), ("centreline", Ref(up))];
        Assert.True(Off((await Made(square, bow, up, List(At(square, 0), At(square, 30)), Loft(both))).Part, await On(bow)) < 1e-6);
        var slanted = Node("curve.line", ("start", Vector(0, 0, 0)), ("end", Vector(10, 0, 30)));
        Assert.StartsWith("With rails and a centreline together, every section must be square",
            (await Refused("modeling.loft-options-conflict", null, square, bow, slanted, List(At(square, 0), At(square, 30)),
                Loft(("follow", Choice("both")), ("rails", Refs(bow)), ("centreline", Ref(slanted))))).Message);
    }

    // ----- A ring

    // Sections stood round Z at 40 mm from it, each turned on by an equal part of the turn.
    private static (Node[] Before, Node[] Round) Around(Node sketch, int count)
    {
        var stood = At(sketch, 0, "XZ");
        var out40 = Node("op.move", ("shape", Ref(stood)), ("by", Vector(40, 0, 0)));
        return ([sketch, stood, out40], [.. Enumerable.Range(0, count).Select(k => Node("op.rotate", ("shape", Ref(out40)), ("angle", Deg(360.0 * k / count))))]);
    }

    [Fact]
    public async Task A_ring_runs_on_from_its_last_section_to_its_first()
    {
        var (before, round) = Around(Rect(10, 10), 4);
        var (straight, _) = await Made([.. before, List(round), Loft(Ring, ("between", Choice("straight")))]);
        // A square frame, 45 mm from its middle to its outer corners and 35 to its inner ones.
        Assert.Equal((2 * 45 * 45 - 2 * 35 * 35) * 10, straight.Volume, 1e-6);
        var (discs, eight) = Around(Disc(5), 8);
        var (torus, value) = await Made([.. discs, List(eight), Loft(Ring)]);
        Assert.Equal(1, torus.Volume / (2 * Math.PI * Math.PI * 40 * 25), 0.01);
        Assert.Empty(value.Warnings);
        // No face closes an end: nothing of it is flat.
        Assert.DoesNotContain(torus.Faces(), f => (f.NormalAt(0.1, 0.1) - f.NormalAt(0.9, 0.9)).Magnitude < 1e-6);
        // A square hole goes round with it.
        var (outer, inner) = (Rect(10, 10), Rect(4, 4));
        var (tubes, four) = Around(Node("op.cut", ("target", Ref(outer)), ("tool", Ref(inner))), 4);
        Assert.Equal(16000 - (2 * 42 * 42 - 2 * 38 * 38) * 4, (await Made([outer, inner, .. tubes, List(four), Loft(Ring, ("between", Choice("straight")))])).Part.Volume, 1e-6);
        // It starts wherever the list does.
        var (turned, _) = await Made([.. discs, List([.. eight[3..], .. eight[..3]]), Loft(Ring)]);
        Assert.Equal(torus.Volume, turned.Volume, 1e-6);
    }

    [Fact]
    public async Task A_rings_named_corners_are_joined_all_the_way_round_and_held_to()
    {
        static Node Named(int first) => Sketch("line l0 (-5, -5) (5, -5)\nline l1 (5, -5) (5, 5)\nline l2 (5, 5) (-5, 5)\nline l3 (-5, 5) (-5, -5)\n" +
            string.Join('\n', Enumerable.Range(0, 4).Select(k => $"{"abcd"[k]}: name l{(k + first) % 4}.start")));
        var (before, round) = Around(Named(0), 4);
        var (part, _) = await Made([.. before, List(round), Loft(Ring, ("between", Choice("straight")), ("joins", Choice("named")))]);
        Assert.Equal(16000, part.Volume, 1e-6);
        // The last of the four with its names one corner on: twisted there and back again, and still a ring.
        var (other, onwards) = Around(Named(1), 4);
        var twisted = await Last([.. before, .. other, List([.. round[..3], onwards[3]]), Loft(Ring, ("joins", Choice("named")))]);
        Assert.True(twisted is PartValue || ErrorOf(twisted).Code is "modeling.loft-not-proved" or "construction.loft-folds", (twisted as ErrorValue)?.Code);
    }

    // The same ring, each section turned on in its own plane by an equal part of so much.
    private static (Node[] Before, Node[] Round) Twisting(Node[] drawn, int count, double degrees)
    {
        var stood = At(drawn[^1], 0, "XZ");
        var out40 = Node("op.move", ("shape", Ref(stood)), ("by", Vector(40, 0, 0)));
        var axis = Call("axis.along", ("point", Vector(40, 0, 0)), ("direction", Vector(0, 1, 0)));
        Node[] spun = [.. Enumerable.Range(0, count).Select(k => Node("op.rotate", ("shape", Ref(out40)), ("axis", axis), ("angle", Deg(degrees * k / count))))];
        return ([.. drawn, stood, out40, .. spun], [.. spun.Select((s, k) => Node("op.rotate", ("shape", Ref(s)), ("angle", Deg(360.0 * k / count))))]);
    }

    [Theory]
    [InlineData(4, 90)]
    [InlineData(8, 90)]
    [InlineData(12, 90)]
    [InlineData(8, 60)]
    [InlineData(4, 100)]
    [InlineData(8, 180)]
    [InlineData(4, -90)]
    public async Task A_ring_by_shape_that_comes_back_a_corner_on_is_refused(int count, double degrees)
    {
        var (before, round) = Twisting([Rect(8, 8)], count, degrees);
        // Smooth, eight sections turned 180 degrees are refused by Kerf first, as it can't show they don't fold.
        foreach (var between in degrees == 180 ? new[] { "straight" } : ["straight", "smooth"])
        {
            var error = await Refused("swarf.loft-ring-turned", null, [.. before, List(round), Loft(Ring, ("between", Choice(between)))]);
            Assert.Contains("their corners don't come back to where they started", error.Message);
            Assert.Contains("At named points", error.Try);
        }

        // Asked for in drawing order, it is made as drawn.
        await Made([.. before, List(round), Loft(Ring, ("between", Choice("straight")), ("joins", Choice("drawn")))]);
    }

    [Fact]
    public async Task A_ring_by_shape_that_Kerf_cant_close_is_said_of_the_shapes_and_what_it_says_to_try_works()
    {
        // A square, a 10 by 6 rectangle and a hexagon by turns, each with four corners named (or its first alone), turned on by so much in all.
        static string Outline(int names, params (double X, double Y)[] at) =>
            string.Join('\n', at.Select((p, k) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"line l{k} ({p.X}, {p.Y}) ({at[(k + 1) % at.Length].X}, {at[(k + 1) % at.Length].Y})"))) + string.Concat("abcd".Take(names).Select((n, k) => $"\n{n}: name l{k}.start"));
        var hexagon = Enumerable.Range(0, 6).Select(k => (Math.Round(5 * Math.Cos((k - 2) * Math.PI / 3), 4), Math.Round(5 * Math.Sin((k - 2) * Math.PI / 3), 4))).ToArray();
        Node[] Shapes(int names) => [Sketch(Outline(names, (-4, -4), (4, -4), (4, 4), (-4, 4))), Sketch(Outline(names, (-5, -3), (5, -3), (5, 3), (-5, 3))), Sketch(Outline(names, hexagon))];
        Node[] Of(double degrees, string joins, int names = 4)
        {
            var parts = Shapes(names).Select(shape => Twisting([shape], 6, degrees)).ToList();
            // One round of each shape is worked out, and every third section taken of it.
            var round = Enumerable.Range(0, 6).Select(k => parts[k % 3].Round[k]).ToArray();
            return [.. parts.SelectMany(p => p.Before), List(round), Loft(Ring, ("between", Choice("straight")), ("joins", Choice(joins)))];
        }

        var error = await Refused("modeling.loft-ring-twisted", null, Of(42, "shape"));
        Assert.StartsWith("The sections can't all be joined by shape: followed round the ring", error.Message);
        Assert.DoesNotContain("named", error.Message, StringComparison.Ordinal);
        await Made(Of(0, "shape"));
        await Made(Of(42, "named"));
        // One name alone is as much on every section, but the corners between aren't.
        var one = await Refused("modeling.loft-ring-twisted", null, Of(42, "named", 1));
        Assert.StartsWith("Followed round the ring, the corners between the named points", one.Message);
        Assert.StartsWith("Name more corners, alike on every section", one.Try);
    }

    [Fact]
    public async Task A_ring_is_held_to_its_shapes_in_its_holes_and_made_by_names_as_the_refusal_says()
    {
        var (disc, square) = (Disc(8), Rect(6, 6));
        var (holed, round) = Twisting([disc, square, Node("op.cut", ("target", Ref(disc)), ("tool", Ref(square)))], 4, 90);
        await Refused("swarf.loft-ring-turned", null, [.. holed, List(round), Loft(Ring, ("between", Choice("straight")))]);
        // Turned so little that every pair joins as it would alone.
        var (little, near) = Twisting([Rect(8, 8)], 8, 20);
        await Made([.. little, List(near), Loft(Ring, ("between", Choice("straight")))]);
        // A square to one turned 45 degrees goes either way as well, so there is a way round that suits every pair.
        var (tied, half) = Twisting([Rect(8, 8)], 4, 180);
        await Made([.. tied, List(half), Loft(Ring, ("between", Choice("straight")))]);
        // Discs have no corners to come back to, however far round their seams are turned.
        var (discs, spun) = Twisting([Disc(4)], 4, 90);
        await Made([.. discs, List(spun), Loft(Ring)]);
        // By names, a ring that comes back a corner on is made as it is named.
        var named = Sketch("line l0 (-4, -4) (4, -4)\nline l1 (4, -4) (4, 4)\nline l2 (4, 4) (-4, 4)\nline l3 (-4, 4) (-4, -4)\na: name l0.start");
        var (corners, four) = Twisting([named], 4, 90);
        await Made([.. corners, List(four), Loft(Ring, ("between", Choice("straight")), ("joins", Choice("named")))]);
    }

    [Fact]
    public async Task What_no_ring_can_go_round_is_refused_in_words()
    {
        var (before, round) = Around(Disc(5), 4);
        Assert.StartsWith("A ring needs at least three sections", (await Refused("swarf.loft-ring", null, [.. before, List(round[..2]), Loft(Ring)])).Message);
        Assert.StartsWith("The last section lies where the first does", (await Refused("swarf.loft-ring", null, [.. before, List([.. round, round[0] with { Id = NodeId.New() }]), Loft(Ring)])).Message);
        Assert.StartsWith("Section 4 is a point", (await Refused("swarf.loft-ring", null, [.. before, List([.. round[..3], Tip(0, -40, 0)]), Loft(Ring)])).Message);
        Assert.StartsWith("A ring can't be Don't bulge", (await Refused("modeling.loft-options-conflict", null, [.. before, List(round), Loft(Ring, ("between", Choice("no-bulge")))])).Message);
    }

    // ----- What a choice makes useless

    [Fact]
    public async Task A_ring_uses_no_ends_and_follows_nothing_and_each_curve_hangs_from_its_choice()
    {
        var op = Registry.Default.Find("op.loft")!;
        bool Uses(string input, params (string, string)[] chosen) => op.Uses(op.Parameter(input)!, Graphs.Node.Args([.. chosen.Select(c => (c.Item1, (Argument)Choice(c.Item2)))]));
        Assert.True(Uses("start"));
        Assert.False(Uses("rails"));
        Assert.False(Uses("centreline"));
        Assert.True(Uses("rails", ("follow", "rails")));
        Assert.True(Uses("rails", ("follow", "both")));
        Assert.True(Uses("centreline", ("follow", "both")));
        Assert.False(Uses("centreline", ("follow", "rails")));
        foreach (var input in new[] { "start", "end", "follow", "start-faces", "start-weight" })
        {
            Assert.False(Uses(input, ("ends", "ring"), ("start", "tangent")), input);
        }

        Assert.False(Uses("rails", ("ends", "ring"), ("follow", "rails")));
        Assert.False(Uses("start", ("between", "straight")));
        Assert.True(Uses("start-weight", ("start", "square"), ("follow", "rails")));
        Assert.False(Uses("start-weight", ("start", "square"), ("follow", "centreline")));
        // What is hidden is not asked for either: a ring with a rail left from before builds as if it weren't there.
        var (before, round) = Around(Rect(10, 10), 4);
        var stray = Through(Bow);
        Assert.Equal(16000, (await Made([.. before, stray, List(round), Loft([Ring, ("between", Choice("straight")), .. Rails(stray)])])).Part.Volume, 1e-6);
    }

    // ----- Off, picked, in a loop, moved

    [Fact]
    public async Task A_loft_is_off_with_a_rail_or_a_centreline_that_is_off_in_the_graph_and_in_its_code()
    {
        var square = Rect(20, 20);
        var (on, off) = (Through(Bow), Through((-10, 0, 0), (-14, 0, 15), (-10, 0, 30)) with { Suppressed = true });
        foreach (var loft in new[] { Loft(Rails(on, off)), Loft(Centreline(off)) })
        {
            var graph = Linked(square, on, off, List(At(square, 0), At(square, 30)), loft);
            Assert.IsType<OffValue>((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[loft.Id]);
            var code = CSharpExport.Export(graph);
            ExportTests.Compile(code);
            Assert.DoesNotContain("new ModelLoftOptions {", code);
        }
    }

    [Fact]
    public async Task A_rail_from_edges_that_changed_since_they_were_picked_is_said_on_the_loft()
    {
        var token = TestContext.Current.CancellationToken;
        var square = Rect(20, 20);
        var box = Node("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(30)));
        const string rule = ".ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()";
        // Two edges when it was picked, and one now.
        var before = PartOf((await new Evaluator().Evaluate(Linked(box), token)).Values.Single());
        var remembered = Expected(before, "select.edges", ".ParallelTo(Axis.Z).GroupBy(Axis.X).Last()");
        var picked = Select("select.edges", Ref(box), rule, remembered);
        foreach (var edge in new[] { Node("curve.of-edges", ("edges", picked)), Node("select.edges", ("select", picked)) })
        {
            foreach (var given in new[] { Rails(edge), Centreline(edge) })
            {
                var loft = Loft(given);
                var value = (await new Evaluator().Evaluate(Linked(square, box, edge, List(At(square, 0), At(square, 30)), loft), token))[loft.Id];
                PartOf(value);
                Assert.Contains(value.Warnings, w => w.Code == BuiltIn.MadeFromChangedSelection);
            }
        }

        // And edges picked on the loft itself.
        var direct = Loft(("follow", Choice("centreline")), ("centreline", picked));
        Assert.Contains((await new Evaluator().Evaluate(Linked(square, box, List(At(square, 0), At(square, 30)), direct), token))[direct.Id].Warnings, w => w.Code == BuiltIn.SelectionChanged);
    }

    [Fact]
    public async Task A_loft_follows_the_passs_own_rail_in_a_loop_in_a_group()
    {
        var square = Rect(20, 20);
        var loop = Node(Flow.Repeat, ("count", Plain(3))).Named("bows");
        var rail = Node("curve.spline", ("points", new ArgumentList([Vector(10, 0, 0), Call("value.vector", ("x", Expression(Mm(12), "+", Expression(new LoopVariable(loop.Id), "×", Mm(1)))), ("y", Mm(0)), ("z", Mm(15))), Vector(10, 0, 30)])));
        var loft = Loft(Rails(rail));
        var group = Node(Flow.Group).WithBlocks(Block.Of("nodes", square, Box(1, 1, 1), loop.WithBlocks(Block.Of("body", rail, List(At(square, 0), At(square, 30)), loft))));
        var graph = Graph.Of(Linked(group).Nodes[0]);
        var token = TestContext.Current.CancellationToken;
        async Task<Part> Built(Graph g) => PartOf((await new Evaluator().Evaluate(g, token))[group.Id] is GroupValue v ? v.Shape! : throw new Xunit.Sdk.XunitException("no group"));
        var part = await Built(graph);
        Assert.Equal(part.Volume, (await Built(Files.GraphFile.Read(Files.GraphFile.Write(graph)))).Volume, 12);
        Assert.Equal(part.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(CSharpExport.Export(graph))).Volume, 9);
        // The last pass's bow comes out to 14: each pass followed its own rail.
        Assert.True(Off(part, [new Point3D(14, 0, 15)]) < 1e-6);
    }

    [Theory]
    [InlineData(0.05)]
    [InlineData(40)]
    public async Task Small_and_large_and_moved_lofts_follow_their_rails(double scale)
    {
        var square = Rect(20 * scale, 20 * scale);
        var bow = Through((10 * scale, 0, 0), (14 * scale, 0, 15 * scale), (10 * scale, 0, 30 * scale));
        Assert.True(Off((await Made(square, bow, List(At(square, 0), At(square, 30 * scale)), Loft(Rails(bow)))).Part, await On(bow)) < 1e-6);
        // Far from the origin, below it, and upside down in the list.
        var far = Node("op.move", ("shape", Ref(square)), ("by", Vector(500, -300, -200)));
        var farther = Node("op.move", ("shape", Ref(square)), ("by", Vector(500, -300, -200 - 30 * scale)));
        var away = Through((500 + 10 * scale, -300, -200), (500 + 14 * scale, -300, -200 - 15 * scale), (500 + 10 * scale, -300, -200 - 30 * scale));
        Assert.True(Off((await Made(square, away, List(far, farther), Loft(Rails(away)))).Part, await On(away)) < 1e-6);
    }

    [Theory]
    [InlineData("join")]
    [InlineData("cut")]
    [InlineData("intersect")]
    public async Task A_railed_loft_is_worked_into_another_solid(string result)
    {
        var square = Rect(20, 20);
        var (bow, box) = (Through(Bow), Box(60, 60, 20));
        var alone = (await Made(square, bow, List(At(square, 0), At(square, 30)), Loft(Rails(bow)))).Part.Volume;
        var loft = Node("op.loft", [("sections", Up), ("result", Choice(result)), ("target", Ref(box)), .. Rails(bow)]);
        var volume = (await Made(box, square, bow, List(At(square, 0), At(square, 30)), loft)).Part.Volume;
        var shared = result switch { "join" => 72000 + alone - volume, "cut" => 72000 - volume, _ => volume };
        Assert.InRange(shared, 4000, 4900);
    }
}
