using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.Agreed;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// An Extrude up to a solid's next or last face, and at a slant (step 2 of docs/kerf-features.md): where each stops, which
/// way it goes and which solid it reads, the volumes by hand, in the graph and in the C# it exports.
/// </summary>
public sealed class ExtrudeWaysTests
{
    private const string Next = BuiltIn.UpToNextFace, LastFace = BuiltIn.UpToLastFace;

    // A 10 × 10 square at a height.
    private static Node Square(double z, double size = 10) => Rect(size, size).WithArgument("plane", PlaneOf("XY", z));

    private static Node To(string extent, Node profile, string result = "new", Node? target = null, Node? of = null)
    {
        var node = Node("op.extrude", ("profile", Ref(profile)), ("extent", Choice(extent)), ("result", Choice(result)));
        node = target is null ? node : node.WithArgument("target", Ref(target));
        return of is null ? node : node.WithArgument("of", Ref(of));
    }

    // Two 40 × 40 × 4 shelves, one solid of two: z from -2 to 2, and from 18 to 22.
    private static Node[] Shelves()
    {
        var low = Box(40, 40, 4);
        var high = Node("op.move", ("shape", Ref(low)), ("by", Vector(0, 0, 20)));
        return [low, high, Node("op.join", ("target", Ref(low)), ("tool", Ref(high))).Named("shelves")];
    }

    private static async Task<(double Low, double High, double Volume)> Reach(params Node[] nodes)
    {
        var part = PartOf(await Last(nodes));
        var box = part.Shape.Bounds().Value;
        return (Math.Round(box.Minimum.Z, 6), Math.Round(box.Maximum.Z, 6), Math.Round(part.Volume, 5));
    }

    [Theory]
    // Below both: until the first begins; and to where the last ends.
    [InlineData(Next, -10, -10, -2, 800)]
    [InlineData(LastFace, -10, -10, 22, 3200)]
    // Between them.
    [InlineData(Next, 10, 10, 18, 800)]
    [InlineData(LastFace, 10, 10, 22, 1200)]
    // Inside the lower: until it comes out; and on to the end of the upper.
    [InlineData(Next, 0, 0, 2, 200)]
    [InlineData(LastFace, 0, 0, 22, 2200)]
    // Past both: they lie only the other way, so it goes back.
    [InlineData(Next, 30, 22, 30, 800)]
    [InlineData(LastFace, 30, -2, 30, 3200)]
    public async Task A_new_solid_goes_up_to_where_the_solid_begins_or_ends(string extent, double at, double low, double high, double volume)
    {
        var shelves = Shelves();
        var square = Square(at);
        Assert.Equal((low, high, volume), await Reach([.. shelves, square, To(extent, square, of: shelves[^1])]));
    }

    [Theory]
    // On the lower's top, facing up: the next is the upper's underside; the last the upper's top.
    [InlineData(Next, 2, 2, 18, 1600)]
    [InlineData(LastFace, 2, 2, 22, 2000)]
    // On its underside, facing up into it: through to where it comes out.
    [InlineData(Next, -2, -2, 2, 400)]
    public async Task A_profile_on_the_solids_own_face_goes_on_from_it(string extent, double at, double low, double high, double volume)
    {
        var shelves = Shelves();
        var square = Square(at);
        Assert.Equal((low, high, volume), await Reach([.. shelves, square, To(extent, square, of: shelves[^1])]));
    }

    [Fact]
    public async Task Joined_cut_or_intersected_it_reads_the_target_and_a_cut_goes_into_it()
    {
        // From the upper's top down: the next face ends the pocket at its underside, the last at the lower's.
        var shelves = Shelves();
        var square = Square(22);
        Assert.Equal(12800 - 400, PartOf(await Last([.. shelves, square, To(Next, square, "cut", shelves[^1])])).Volume, 5);
        Assert.Equal(12800 - 800, PartOf(await Last([.. shelves, square, To(LastFace, square, "cut", shelves[^1])])).Volume, 5);
        Assert.Equal(800, PartOf(await Last([.. shelves, square, To(LastFace, square, "intersect", shelves[^1])])).Volume, 5);
        // A post from the lower's top up to the upper's underside.
        var on = Square(2);
        Assert.Equal(12800 + 1600, PartOf(await Last([.. shelves, on, To(Next, on, "join", shelves[^1])])).Volume, 5);
    }

    [Fact]
    public async Task Another_solid_may_be_gone_up_to_and_the_target_still_combined_with()
    {
        // A post on a plate, up to a shelf that stays apart from it.
        var plate = Box(40, 40, 4);
        var shelf = Node("op.move", ("shape", Ref(plate)), ("by", Vector(0, 0, 20))).Named("shelf");
        var square = Square(2);
        Assert.Equal(6400 + 1600, PartOf(await Last(plate, shelf, square, To(Next, square, "join", plate, shelf))).Volume, 5);
    }

    [Fact]
    public async Task It_stops_where_each_part_of_the_face_is()
    {
        // A box with a boss 4 × 4 × 5 under its middle, narrower than the profile: the solid ends on both, with a dent for
        // the boss. A face wholly within the profile's path is met as any other is.
        var box = Box(40, 40, 10);
        var small = Box(4, 4, 5);
        var boss = Node("op.move", ("shape", Ref(small)), ("by", Vector(0, 0, -7.5)));
        var whole = Node("op.join", ("target", Ref(box)), ("tool", Ref(boss)));
        var square = Square(-20);
        Assert.Equal((-20.0, -5.0, 1500.0 - 80), await Reach(box, small, boss, whole, square, To(Next, square, of: whole)));
    }

    [Fact]
    public async Task What_it_cant_do_is_refused_saying_why()
    {
        var shelves = Shelves();
        var square = Square(-10);
        Assert.Equal(FeatureDepth.NextNeedsASolid, ErrorOf(await Last([.. shelves, square, To(Next, square)])).Code);
        // Wider than the solid: part of it goes past.
        var wide = Square(-10, 60);
        foreach (var extent in new[] { Next, LastFace })
        {
            Assert.Equal(BuiltIn.UpToPastTheFace, ErrorOf(await Last([.. shelves, wide, To(extent, wide, of: shelves[^1])])).Code);
        }

        // Nowhere near it.
        var aside = Node("op.move", ("shape", Ref(square)), ("by", Vector(100, 0, 0)));
        Assert.Equal(BuiltIn.UpToNotReached, ErrorOf(await Last([.. shelves, square, aside, To(Next, aside, of: shelves[^1])])).Code);

        // Upright through the lower shelf's top: half in, half out.
        var upright = Rect(10, 10).WithArgument("plane", PlaneOf("XZ"));
        Assert.Equal("swarf.starts-half-inside", ErrorOf(await Last([.. shelves, upright, To(Next, upright, of: shelves[^1])])).Code);
    }

    [Fact]
    public void Its_taper_is_hidden_and_an_old_one_not_used()
    {
        var op = Registry.Default.Find("op.extrude")!;
        foreach (var option in BuiltIn.Extents)
        {
            Assert.Equal(option.Key is not (Next or LastFace), op.Uses(op.Parameter("taper")!, Graphs.Node.Args(("extent", Choice(option.Key)))));
        }

        // The target a new node is filled with is the one it combines with, never the solid it goes up to.
        Assert.Equal("target", op.FilledTarget?.Name);
    }

    // ----- Slanted

    private static Node Slanted(Node profile, double distance, Argument along, string extent = "distance", string result = "new", Node? target = null)
    {
        var node = Node("op.extrude", ("profile", Ref(profile)), ("distance", Mm(distance)), ("extent", Choice(extent)), ("direction", Choice(BuiltIn.Slanted)),
            ("along", along), ("result", Choice(result)));
        return target is null ? node : node.WithArgument("target", Ref(target));
    }

    // The Z axis leant over towards X by an angle, by an edge of a turned box.
    private static (Node Box, Node Leaning, Call Edge) Lean(double degrees, bool flip = false)
    {
        var box = Box(2, 2, 10);
        var leaning = Node("op.rotate", ("shape", Ref(box)), ("axis", AxisOf("Y")), ("angle", Deg(flip ? degrees + 180 : degrees)));
        var x = Math.Cos(degrees * Math.PI / 180);
        var edge = Select("select.edges", Ref(leaning), string.Create(System.Globalization.CultureInfo.InvariantCulture, $".Near({x}, 1, {-Math.Sin(degrees * Math.PI / 180)})"));
        return (box, leaning, Pointing(edge, degrees > 80 ? "plus-x" : "plus-z"));
    }

    [Theory]
    [InlineData(30, 10)]
    [InlineData(60, 10)]
    [InlineData(30, -10)]
    [InlineData(-30, 10)]
    public async Task A_slanted_one_is_measured_along_the_slant_to_the_side_the_profile_faces(double lean, double distance)
    {
        foreach (var flip in new[] { false, true })
        {
            var (box, leaning, edge) = Lean(lean, flip);
            var square = Rect(10, 10);
            var part = PartOf(await Last(box, leaning, square, Slanted(square, distance, edge)));
            var (rise, across) = (distance * Math.Cos(lean * Math.PI / 180), distance * Math.Sin(lean * Math.PI / 180));
            Assert.Equal(100 * Math.Abs(rise), part.Volume, 6);
            // Its middle is halfway along the slant.
            Assert.Equal(rise / 2, part.Center().Z, 6);
            Assert.Equal(across / 2, part.Center().X, 6);
        }
    }

    [Fact]
    public async Task Slanted_symmetric_through_and_up_to_a_face()
    {
        var (box, leaning, edge) = Lean(30);
        var square = Rect(10, 10);
        var both = PartOf(await Last(box, leaning, square, Slanted(square, 10, edge, "symmetric")));
        Assert.Equal(1000 * Math.Cos(Math.PI / 6), both.Volume, 6);
        Assert.Equal(0, both.Center().Z, 6);

        // Through a plate 10 thick from its top: a slanted hole takes the square's area times the plate's thickness.
        var plate = Box(80, 80, 10).Named("plate");
        var top = Square(5);
        var hole = PartOf(await Last(box, leaning, plate, top, Slanted(top, 1, edge, "through", "cut", plate)));
        Assert.Equal(64000 - 1000, hole.Volume, 6);

        // Up to a face, and up to the next and the last: 20 up to the underside, 30 to the top.
        var shelf = Node("op.move", ("shape", Ref(plate)), ("by", Vector(0, 0, 25))).Named("shelf");
        var to = Slanted(square, 1, edge, BuiltIn.UpToFace).WithArgument("face", Select("select.faces", Ref(shelf), ".GroupBy(Axis.Z).First()"));
        Assert.Equal(2000, PartOf(await Last(box, leaning, plate, shelf, square, to)).Volume, 5);
        Assert.Equal(2000, PartOf(await Last(box, leaning, plate, shelf, square, Slanted(square, 1, edge, Next).WithArgument("of", Ref(shelf)))).Volume, 5);
        Assert.Equal(3000, PartOf(await Last(box, leaning, plate, shelf, square, Slanted(square, 1, edge, LastFace).WithArgument("of", Ref(shelf)))).Volume, 5);
    }

    [Fact]
    public async Task A_slant_in_the_profiles_plane_and_a_tapered_slant_are_refused()
    {
        var square = Rect(10, 10);
        Assert.Equal("swarf.direction-in-the-plane", ErrorOf(await Last(square, Slanted(square, 10, AxisOf("X")))).Code);
        var (box, leaning, edge) = Lean(89.5);
        Assert.Equal("swarf.direction-in-the-plane", ErrorOf(await Last(box, leaning, square, Slanted(square, 10, edge))).Code);
        var (a, b, slight) = Lean(20);
        foreach (var extent in new[] { "distance", "symmetric" })
        {
            Assert.Equal(FeatureDepth.TaperSlanted, ErrorOf(await Last(a, b, square, Slanted(square, 10, slight, extent).WithArgument("taper", Deg(5)))).Code);
        }
    }

    [Fact]
    public async Task Along_the_normal_it_is_the_straight_one_and_straight_is_written_as_it_was()
    {
        var square = Rect(10, 10);
        Assert.Equal(1000, PartOf(await Last(square, Slanted(square, 10, AxisOf("Z")))).Volume, 9);
        // Z is what a slanted one goes along until the maker says.
        Assert.Equal(1000, PartOf(await Last(square, Node("op.extrude", ("profile", Ref(square)), ("distance", Mm(10)), ("direction", Choice(BuiltIn.Slanted))))).Volume, 9);
        var plain = Node("op.extrude", ("profile", Ref(square)), ("distance", Mm(10)));
        var said = plain.WithArgument("direction", Choice("straight"));
        Assert.Equal(CSharpExport.Export(Linked(square, plain)), CSharpExport.Export(Linked(square, said)));
        Assert.DoesNotContain("FeatureDepth", CSharpExport.Export(Linked(square, plain)), StringComparison.Ordinal);
    }

    // ----- The siblings: turned, driven, several faces

    [Fact]
    public async Task Turned_and_moved_it_makes_the_same_solid()
    {
        // The shelves and the sketch turned the same way: the same volumes.
        var shelves = Shelves();
        Node Turned(Node of) => Node("op.rotate", ("shape", Ref(of)), ("axis", AxisOf("X")), ("angle", Deg(37)));
        var turned = Turned(shelves[^1]);
        var square = Square(-10);
        var facing = Turned(square);
        Assert.Equal(800, PartOf(await Last([.. shelves, turned, square, facing, To(Next, facing, of: turned)])).Volume, 5);
        Assert.Equal(3200, PartOf(await Last([.. shelves, turned, square, facing, To(LastFace, facing, of: turned)])).Volume, 5);
    }

    [Fact]
    public async Task It_stops_on_a_slanted_and_on_a_round_face()
    {
        // Up to a cylinder lying along Y, radius 10, its axis at z = 20: the area under it, by its slices.
        var upright = Node("part.cylinder", ("diameter", Mm(20)), ("height", Mm(40)), ("align", Choice("centre")));
        var lying = Node("op.rotate", ("shape", Ref(upright)), ("axis", AxisOf("X")), ("angle", Deg(90)));
        var log = Node("op.move", ("shape", Ref(lying)), ("by", Vector(0, 0, 20)));
        var square = Rect(10, 10);
        var under = 10 * (20 * 10 - 2 * (5 * Math.Sqrt(75) / 2 + 50 * Math.Asin(0.5)));
        Assert.Equal(under, PartOf(await Last(upright, lying, log, square, To(Next, square, of: log))).Volume, 4);
    }

    [Fact]
    public async Task Several_faces_of_a_profile_each_go_up_and_a_hole_in_one_stays()
    {
        var shelves = Shelves();
        var two = Sketch("circle a (-10, 0) 4\nfix a\ncircle b (10, 0) 4\nfix b").WithArgument("plane", PlaneOf("XY", -10));
        var made = PartOf(await Last([.. shelves, two, To(Next, two, of: shelves[^1])]));
        Assert.Equal(2 * Math.PI * 16 * 8, made.Volume, 5);
        Assert.Equal(2, made.Solids().Count);
    }

    [Fact]
    public async Task In_a_hollow_the_next_face_is_the_other_wall()
    {
        // A box 40 × 40 × 20 with a hollow 20 × 20 × 10: from the hollow's middle to its ceiling, and on to the outside.
        var (box, tool) = (Box(40, 40, 20), Box(20, 20, 10));
        var hollow = Node("op.cut", ("target", Ref(box)), ("tool", Ref(tool)));
        var square = Rect(10, 10);
        Assert.Equal((0.0, 5.0, 500.0), await Reach(box, tool, hollow, square, To(Next, square, of: hollow)));
        Assert.Equal((0.0, 10.0, 1000.0), await Reach(box, tool, hollow, square, To(LastFace, square, of: hollow)));
    }

    [Fact]
    public async Task A_huge_and_a_tiny_one_stop_as_well()
    {
        foreach (var k in new[] { 0.01, 100.0 })
        {
            var plate = Box(40 * k, 40 * k, 4 * k);
            var shelf = Node("op.move", ("shape", Ref(plate)), ("by", Vector(0, 0, 20 * k)));
            var square = Rect(10 * k, 10 * k);
            var made = PartOf(await Last(plate, shelf, square, To(Next, square, of: shelf)));
            Assert.Equal(1800 * k * k * k, made.Volume, 1800 * k * k * k * 1e-6);
        }
    }

    [Fact]
    public async Task Driven_by_a_choice_each_way_works()
    {
        static Node Chosen(string name, string choice, params string[] of) =>
            Node("value.choice", ("value", new Literal(new ChoiceValue(choice) { Of = of }))).Named(name);
        foreach (var (extent, volume) in new[] { (Next, 800.0), (LastFace, 3200), ("distance", 700) })
        {
            var shelves = Shelves();
            var (how, square) = (Chosen("how", extent, Next, LastFace, "distance"), Square(-10));
            var driven = To(Next, square, of: shelves[^1]).WithArgument("extent", Ref(how)).WithArgument("distance", Mm(7));
            Assert.Equal(volume, PartOf(await Last([.. shelves, how, square, driven])).Volume, 5);
        }

        foreach (var (direction, z) in new[] { ("straight", 10.0), (BuiltIn.Slanted, 10 * Math.Cos(Math.PI / 6)) })
        {
            var (box, leaning, edge) = Lean(30);
            var (way, square) = (Chosen("way", direction, "straight", BuiltIn.Slanted), Rect(10, 10));
            var driven = Slanted(square, 10, edge).WithArgument("direction", Ref(way));
            Assert.Equal(100 * z, PartOf(await Last(box, leaning, way, square, driven)).Volume, 5);
        }
    }

    [Fact]
    public async Task In_a_loop_each_pass_goes_up_to_the_running_result()
    {
        // Each pass cuts from the top to the next face of what is left: 4 × 4 pockets, through a 10 mm plate, 10 apart.
        var plate = Box(60, 20, 10).Named("plate");
        var loop = Node("flow.repeat", ("count", Plain(3)), ("from", Ref(plate)));
        var x = Calc(new LoopVariable(loop.Id), "×", Mm(10));
        var by = Node("value.vector", ("x", Ref(x)));
        var square = Rect(4, 4).WithArgument("plane", PlaneOf("XY", 5));
        var placed = Node("op.move", ("shape", Ref(square)), ("by", Ref(by)));
        var cut = Node("op.extrude", ("profile", Ref(placed)), ("extent", Choice(Next)), ("result", Choice("cut")), ("target", Ref(loop)));
        Assert.Equal(12000 - 3 * 160, PartOf(await Last(plate, loop.WithBlocks(Block.Of("body", x, by, square, placed, cut)))).Volume, 5);
    }
}
