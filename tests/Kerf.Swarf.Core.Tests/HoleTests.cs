using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Holes for screws (release 0.1.0, B11; D12, D15 and D18 of docs/format-4.md): plain, counterbored and countersunk holes
/// at points, cut into a target, sized by a row of the document's screw table or by numbers typed in; their volumes
/// checked against figures worked by hand from the rows; every way they can be wrong refused with a reason; and exported
/// as Kerf's calls that give the graph's result.
/// </summary>
public sealed class HoleTests
{
    private static Node Sketch(string drawing) => Core.Sketching.SketchNodes.Create(drawing);

    // Two points 20 mm apart, held where they are.
    private const string TwoPoints = "point a (-10, 0)\npoint b (10, 0)\nfix a\nfix b";

    /// <summary>A graph whose document holds every row of Swarf's screw table, as one would once each size was chosen.</summary>
    private static Graph Screwed(Graph graph) => graph with { Tables = TableLibrary.Swarf.Shipped.ToSchematiqList() };

    private static async Task<Value> Last(params Node[] nodes) => await Last(Screwed(Linked(nodes)));

    private static async Task<Value> Last(Graph graph)
    {
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        return results[graph.Nodes[^1].Id];
    }

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    private const double Plate = 40 * 20 * 5;

    /// <summary>A 40 × 20 × 5 plate centred on the origin, two points placed on its top face, and a hole node there.</summary>
    private static Node[] Drilled(string drawing, params (string, Argument)[] hole)
    {
        var plate = Box(40, 20, 5);
        var points = Sketch(drawing);
        var placed = Node("sketch.place", ("sketch", Up), ("plane", TopOf("select.faces", Ref(plate))));
        return [plate, points, placed, Node("op.hole", [("at", Up), ("target", Ref(plate)), .. hole])];
    }

    private static double Cylinder(double diameter, double length) => Math.PI * diameter * diameter / 4 * length;

    [Fact]
    public void How_far_a_feature_goes_is_its_Extent_in_every_operation_and_each_option_has_one_name()
    {
        // One word per idea (D14): the Hole's choice of how far it goes was "Ends" beside the Extrude's "Extent". Any choice
        // offering Through is that idea, so it is the Extent, and a key two operations offer is shown the same in both.
        var extents = Registry.Default.All.SelectMany(o => o.Parameters.Select(p => (Operation: o.Id, Parameter: p)))
                              .Where(x => x.Parameter.Choices?.Any(c => c.Key == "through") == true).ToList();
        Assert.Equal(["op.extrude", "op.hole"], extents.Select(x => x.Operation).Order(StringComparer.Ordinal));
        Assert.All(extents, x => Assert.Equal(("extent", "Extent"), (x.Parameter.Name, x.Parameter.DisplayName)));
        var shown = extents.SelectMany(x => x.Parameter.Choices!).GroupBy(c => c.Key, StringComparer.Ordinal);
        Assert.All(shown, g => Assert.Single(g.Select(c => c.Name).Distinct(StringComparer.Ordinal)));
        Assert.Equal(["through", "to-depth"], Registry.Default["op.hole"].Parameters.Single(p => p.Name == "extent").Choices!.Select(c => c.Key));
        Assert.Equal(new UsedWhen("extent", ["to-depth"]).Choice, Registry.Default["op.hole"].Parameters.Single(p => p.Name == "depth").OnlyWhen!.Choice);
    }

    [Fact]
    public async Task Plain_through_holes_for_M3_screws_are_ISO_273s_clearance()
    {
        // Two 3.4 mm holes through 5 mm: 2 × π × 1.7² × 5 = 90.79 mm³ taken from 4,000.
        var part = PartOf(await Last(Drilled(TwoPoints)));
        Assert.Equal(Plate - 2 * Cylinder(3.4, 5), part.Volume, 6);
    }

    [Theory]
    [InlineData("M4", 4.5, 8, 4.4)]
    [InlineData("M6", 6.6, 11, 6.4)]
    public async Task Counterbored_holes_fit_a_socket_head_cap_screw(string size, double clearance, double bore, double boreDepth)
    {
        var plate = Box(40, 20, 10);
        var placed = Node("sketch.place", ("sketch", Up), ("plane", TopOf("select.faces", Ref(plate))));
        var part = PartOf(await Last(plate, Sketch(TwoPoints), placed,
            Node("op.hole", ("at", Up), ("target", Ref(plate)), ("kind", Choice("counterbored")), ("size", Choice(size)))));
        Assert.Equal(40 * 20 * 10 - 2 * (Cylinder(clearance, 10 - boreDepth) + Cylinder(bore, boreDepth)), part.Volume, 6);
    }

    [Theory]
    [InlineData("M3", 3.4, 6.72)]
    [InlineData("M5", 5.5, 11.2)]
    public async Task Countersunk_holes_are_90_degrees_to_an_ISO_10642_head(string size, double clearance, double head)
    {
        var part = PartOf(await Last(Drilled(TwoPoints, ("kind", Choice("countersunk")), ("size", Choice(size)))));
        // At 90°, the cone narrows from the head's radius to the hole's over the difference of the two.
        var (big, small) = (head / 2, clearance / 2);
        var cone = big - small;
        var frustum = Math.PI * cone * (big * big + big * small + small * small) / 3;
        Assert.Equal(Plate - 2 * (frustum + Cylinder(clearance, 5 - cone)), part.Volume, 6);
    }

    [Fact]
    public async Task A_tapping_hole_is_the_rows_tap_drill()
    {
        // M5's tapping drill is 4.2 mm (ISO 2306): 2 × π × 2.1² × 5 = 138.54 mm³.
        var part = PartOf(await Last(Drilled(TwoPoints, ("size", Choice("M5")), ("fit", Choice("tap")))));
        Assert.Equal(Plate - 2 * Cylinder(4.2, 5), part.Volume, 6);
    }

    [Fact]
    public async Task An_imperial_rows_figures_keep_their_inches()
    {
        // 1/4-20's free-fit clearance is 0.266 in, 6.7564 mm, and the plate 5 mm: 2 × π × 3.3782² × 5 = 358.50 mm³.
        var part = PartOf(await Last(Drilled(TwoPoints, ("size", Choice("1/4-20")))));
        Assert.Equal(Plate - 2 * Cylinder(0.266 * 25.4, 5), part.Volume, 6);
    }

    [Fact]
    public async Task The_documents_own_row_is_read_and_one_edit_to_it_opens_every_hole_that_uses_it()
    {
        // The maker's printer prints tight: M3 opened by a tenth, to 3.5 mm, in the document. 2 × π × 1.75² × 5 = 96.21 mm³.
        var graph = Screwed(Linked(Drilled(TwoPoints)));
        var opened = TableLibrary.Swarf.Row(TableKind.Screws, "M3")!.With("clearance", Mm(3.5));
        var part = PartOf(await Last(graph.WithRow(TableKind.Screws, opened)));
        Assert.Equal(Plate - 2 * Cylinder(3.5, 5), part.Volume, 6);
    }

    [Fact]
    public async Task A_row_whose_figures_look_like_a_slip_drills_as_written_and_warns()
    {
        // 34 typed for 3.4 in the document's M3: drilled at 34 mm as the row says (it may be meant), and said, naming it.
        var graph = Screwed(Linked(Drilled("point a (0, 0)\nfix a", ("extent", Choice("to-depth")), ("depth", Mm(1)))));
        var slip = TableLibrary.Swarf.Row(TableKind.Screws, "M3")!.With("clearance", Mm(34));
        var value = await Last(graph.WithRow(TableKind.Screws, slip));
        var warning = Assert.Single(value.Warnings, w => w.Code == BuiltIn.RowFigures);
        Assert.StartsWith("M3's counterbore, 6.5 mm, isn't wider than its clearance hole, 34 mm.", warning.Message);
        Assert.DoesNotContain((await Last(graph)).Warnings, w => w.Code == BuiltIn.RowFigures);
    }

    [Fact]
    public async Task A_size_the_document_has_no_row_for_is_an_error_naming_it()
    {
        // The document has M3 only; M5 is Swarf's, so the error says where to find it, and Swarf's row isn't read in its place.
        var graph = Linked(Drilled(TwoPoints, ("size", Choice("M5")))) with { Tables = [] };
        graph = graph.WithRow(TableKind.Screws, TableLibrary.Swarf.Row(TableKind.Screws, "M3")!);
        var error = Assert.IsType<ErrorValue>(await Last(graph));
        Assert.Equal(BuiltIn.NoRow, error.Code);
        Assert.Equal("Size is M5, which isn't a row of this document's screw table.", error.Message);
        Assert.Equal("Add M5 from Swarf's table: the button under the error in the inspector does it (an assistant: the table tool, given the size M5 " +
                     "alone). Or choose a size the document has.", error.Try);

        var none = Assert.IsType<ErrorValue>(await Last(Linked(Drilled(TwoPoints, ("size", Choice("M7"))))));
        Assert.Equal("Size is M7, and this document has no screw table.", none.Message);
        Assert.StartsWith("Add a row for M7", none.Try);
    }

    [Fact]
    public async Task Custom_sizes_and_a_depth_are_given_by_hand()
    {
        var part = PartOf(await Last(Drilled(TwoPoints, ("size", Choice("custom")), ("diameter", Mm(6)), ("extent", Choice("to-depth")), ("depth", Mm(3)))));
        Assert.Equal(Plate - 2 * Cylinder(6, 3), part.Volume, 6);

        var bored = PartOf(await Last(Drilled(TwoPoints, ("kind", Choice("counterbored")), ("size", Choice("custom")), ("diameter", Mm(3)),
            ("head", Mm(7)), ("bore", Mm(2)), ("extent", Choice("to-depth")), ("depth", Mm(4)))));
        Assert.Equal(Plate - 2 * (Cylinder(3, 2) + Cylinder(7, 2)), bored.Volume, 6);
    }

    [Fact]
    public async Task Points_where_the_solid_starts_drill_into_it_from_there()
    {
        // The plate from z = 0 to 5, and the points drawn on XY, on its bottom face: the blind holes go up into it.
        var plate = Node("op.move", ("shape", Up), ("by", Vector(0, 0, 2.5)));
        var part = PartOf(await Last(Box(40, 20, 5), plate, Sketch(TwoPoints),
            Node("op.hole", ("at", Up), ("target", Ref(plate)), ("size", Choice("M8")), ("extent", Choice("to-depth")), ("depth", Mm(3)))));
        Assert.Equal(Plate - 2 * Cylinder(9, 3), part.Volume, 6);
        var solid = Assert.Single(part.Solids());
        Assert.False(solid.IsInside(new Point3D(10, 0, 1)));
        Assert.True(solid.IsInside(new Point3D(10, 0, 4)));
    }

    [Fact]
    public async Task A_point_or_a_list_of_points_takes_holes_as_a_sketchs_points_do()
    {
        // On the plate's top face, z = 2.5: one M3 hole, then three. π × 1.7² × 5 = 45.40 mm³ each.
        var plate = Box(40, 20, 5);
        var one = PartOf(await Last(plate, Node("op.hole", ("at", Vector(0, 0, 2.5)), ("target", Ref(plate)))));
        Assert.Equal(Plate - Cylinder(3.4, 5), one.Volume, 6);

        var three = Node("value.list").WithBlocks(Block.Of("items", Node("value.vector", ("x", Mm(-10)), ("z", Mm(2.5))),
            Node("value.vector", ("z", Mm(2.5))), Node("value.vector", ("x", Mm(10)), ("z", Mm(2.5)))));
        var part = PartOf(await Last(plate, three, Node("op.hole", ("at", Ref(three)), ("target", Ref(plate)))));
        Assert.Equal(Plate - 3 * Cylinder(3.4, 5), part.Volume, 6);
    }

    [Fact]
    public async Task A_sketch_without_points_is_refused()
    {
        var plate = Box(40, 20, 5);
        var error = Assert.IsType<ErrorValue>(await Last(plate, Rect(40, 20), Node("op.hole", ("at", Up), ("target", Ref(plate)))));
        Assert.Equal("swarf.no-points", error.Code);
        Assert.Contains("no points to put holes at", error.Message);
        // Said once, in the words on screen: no Place, which a maker drawing points on a face needn't meet.
        Assert.Equal("Draw them in the sketch with the Point tool (points that aren't construction).", error.Try);
        Assert.DoesNotContain("Place", error.Message + error.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_point_off_the_solid_or_on_an_edge_is_refused_naming_it()
    {
        // Drawn on XY, the points are in the middle of a plate centred on the origin, not on its surface.
        var plate = Box(40, 20, 5);
        var inside = Assert.IsType<ErrorValue>(await Last(plate, Sketch(TwoPoints), Node("op.hole", ("at", Up), ("target", Ref(plate)))));
        Assert.Equal("swarf.hole-point", inside.Code);
        Assert.Equal("Point 1, at (-10, 0, 0) mm, isn't on the target's surface, so it can't take a hole.", inside.Message);
        Assert.Contains("choose the new Faces node in its Plane list", inside.Try, StringComparison.Ordinal); // followed in HoleAdviceUiTests
        Assert.DoesNotContain("Place", inside.Message + inside.Try, StringComparison.Ordinal);

        var edge = Assert.IsType<ErrorValue>(await Last(Drilled("point a (0, 0)\npoint b (20, 0)\nfix a\nfix b")));
        Assert.Equal("swarf.hole-point", edge.Code);
        Assert.Contains("Point 2, at (20, 0, 2.5) mm, is on an edge between faces", edge.Message);
        Assert.Equal("Move it onto one face, clear of the edge.", edge.Try);

        // At a point or a list there is no sketch to put on a face: the advice fits what At is.
        var point = Assert.IsType<ErrorValue>(await Last(plate, Node("op.hole", ("at", Vector(0, 0, 0)), ("target", Ref(plate)))));
        Assert.Equal("Give At a point on the target's surface, on the face to drill.", point.Try);
        var two = Node("value.list").WithBlocks(Block.Of("items", Node("value.vector", ("z", Mm(2.5))), Node("value.vector")));
        var listed = Assert.IsType<ErrorValue>(await Last(plate, two, Node("op.hole", ("at", Ref(two)), ("target", Ref(plate)))));
        Assert.Equal("Point 2, at (0, 0, 0) mm, isn't on the target's surface, so it can't take a hole.", listed.Message);
        Assert.Equal("Check item 2 of At, and what makes the list: each point must be on the target's surface.", listed.Try);
    }

    [Theory]
    // The top face, z = 2.5, flat: the sketch's X is the model's, its origin (0, 0, 2.5); (12, 4) is (12, 4, 2.5), drilled
    // down. Neither coordinate is 0 and they differ, so a point read in the sketch's own coordinates, or with its axes
    // swapped or turned, misses.
    [InlineData("top", 12, 4, 0, 0, -1)]
    // The end face, x = 20, upright (normal +X): the sketch's Y is the model's Z and its X = Y × n the model's Y, its origin
    // (20, 0, 0); (4, 1) is (20, 4, 1), drilled along −X.
    [InlineData("end", 4, 1, -1, 0, 0)]
    // XZ moved 10 mm along its normal, −Y, is the front face's plane, y = −10: the sketch's X is the model's X and its Y the
    // model's Z; (6, 1) is (6, −10, 1), drilled along +Y.
    [InlineData("XZ moved", 6, 1, 0, 1, 0)]
    public async Task A_sketch_on_a_face_or_a_moved_plane_has_its_holes_where_its_points_are_in_the_model(string on, double u, double v,
                                                                                                         double dx, double dy, double dz)
    {
        var plate = Box(40, 20, 5);
        var plane = on switch
        {
            "top" => (Argument)TopOf("select.faces", Ref(plate)),
            "end" => Select("select.faces", Ref(plate), ".GroupBy(Axis.X).Last()"),
            _ => PlaneOf("XZ", 10),
        };
        var points = Sketch($"point a ({u}, {v})\nfix a").WithArgument("plane", plane);
        var part = PartOf(await Last(plate, points,
            Node("op.hole", ("at", Up), ("target", Ref(plate)), ("size", Choice("custom")), ("diameter", Mm(1)), ("extent", Choice("to-depth")),
                 ("depth", Mm(3)))));

        // One hole 1 mm across and 3 deep, small enough to stay inside the 5 mm plate on any of its faces: π × 0.5² × 3 = 2.36 mm³.
        Assert.Equal(Plate - Cylinder(1, 3), part.Volume, 6);
        var (x, y, z) = on switch
        {
            "top" => (u, v, 2.5),
            "end" => (20, u, v),
            _ => (u, -10.0, v),
        };
        var solid = Assert.Single(part.Solids());
        // Halfway down the hole is empty; the same depth at the point mirrored in the sketch's X or Y, which is where
        // its own coordinates read in the model would be, is solid; and so is a millimetre past the hole's bottom.
        Point3D Along(double depth, double sx = 1, double sy = 1) => on switch
        {
            "top" => new Point3D(sx * x, sy * y, z + dz * depth),
            "end" => new Point3D(x + dx * depth, sx * y, sy * z),
            _ => new Point3D(sx * x, y + dy * depth, sy * z),
        };
        Assert.False(solid.IsInside(Along(1.5)), $"No hole at ({x}, {y}, {z}).");
        Assert.True(solid.IsInside(Along(1.5, sx: -1)));
        Assert.True(solid.IsInside(Along(1.5, sy: -1)));
        Assert.True(solid.IsInside(Along(4)));
    }

    [Theory]
    [InlineData("counterbored", 3, 3, 2, "through", 10, "The Head diameter must be more than the Diameter: it is 3 mm, and the Diameter 3 mm.",
                "Make the Head diameter (the counterbore's diameter, at the surface) more than the Diameter, or choose Plain for Kind, for a hole with no counterbore.")]
    [InlineData("countersunk", 4, 3, 2, "through", 10, "The Head diameter must be more than the Diameter: it is 3 mm, and the Diameter 4 mm.",
                "Make the Head diameter (the countersink's diameter, at the surface) more than the Diameter, or choose Plain for Kind, for a hole with no countersink.")]
    [InlineData("counterbored", 3, 6, 2, "to-depth", 2, "The Depth must be more than the Counterbore depth: it is 2 mm, and the Counterbore depth 2 mm.",
                "Make the Depth more than 2 mm, or choose Through for Extent.")]
    [InlineData("countersunk", 3, 6, 2, "to-depth", 2.5, "The Depth must be at least 3 mm, the depth of the countersink's cone to its tip, or the tip would " +
                "poke out below the hole's floor: it is 2.5 mm.", "Make the Depth at least 3 mm, or choose Through for Extent.")]
    public async Task Sizes_that_would_make_another_hole_are_refused_in_the_inspectors_words_saying_what_to_change(string kind, double diameter, double head,
        double bore, string ends, double depth, string expected, string advice)
    {
        // Every message under swarf.hole-size names the figures as the inspector labels them, with Custom: Diameter, Head
        // diameter, Counterbore depth, Depth; and the choices by their names: Plain, Through.
        var error = Assert.IsType<ErrorValue>(await Last(Drilled(TwoPoints, ("kind", Choice(kind)), ("size", Choice("custom")), ("diameter", Mm(diameter)),
            ("head", Mm(head)), ("bore", Mm(bore)), ("extent", Choice(ends)), ("depth", Mm(depth)))));
        Assert.Equal("swarf.hole-size", error.Code);
        Assert.Equal(expected, error.Message);
        Assert.Equal(advice, error.Try);
    }

    [Theory]
    [InlineData("countersunk", 6.5, 90.0, 1.0)] // the cone 3.25 to its tip, worked out as 3.2500000000000004
    [InlineData("countersunk", 6.0, 82.0, 1.0)] // 3.45110…, which "0.####" rounds down to 3.4511
    [InlineData("countersunk", 6.5, 82.0, 1.0)]
    [InlineData("counterbored", 6.5, 90.0, 2.0)]
    [InlineData("counterbored", 6.5, 82.0, 2.0)]
    public async Task The_depth_a_hole_size_message_gives_is_accepted_when_typed(string kind, double head, double angle, double depth)
    {
        // The advice's own figure, typed as it reads, makes the hole: a least figure is rounded up when put in words, and
        // compared within a tolerance, so "at least 3.25 mm" never refuses 3.25. "More than" a figure is followed by the
        // next figure the inspector shows (four places).
        (string, Argument)[] Sized(double d) =>
            [("kind", Choice(kind)), ("size", Choice("custom")), ("diameter", Mm(3)), ("head", Mm(head)), ("bore", Mm(3.3333333)),
             ("angle", Deg(angle)), ("extent", Choice("to-depth")), ("depth", Mm(d))];
        var refused = Assert.IsType<ErrorValue>(await Last(Drilled("point a (0, 0)\nfix a", Sized(depth))));
        var match = System.Text.RegularExpressions.Regex.Match(refused.Try!, @"Make the Depth (at least|more than) ([0-9.]+) mm");
        Assert.True(match.Success, refused.Try);
        var figure = double.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        var typed = match.Groups[1].Value == "at least" ? figure : figure + 0.0001;
        Assert.IsType<PartValue>(await Last(Drilled("point a (0, 0)\nfix a", Sized(typed))));
    }

    [Fact]
    public async Task A_screw_rows_head_no_wider_than_its_hole_names_the_rows_figures_as_the_inspector_shows_them()
    {
        // A row's figures are shown under Size by its columns' names (Clearance hole, Counterbore), and mended there.
        var graph = Screwed(Linked(Drilled(TwoPoints, ("kind", Choice("counterbored")), ("size", Choice("M3")))));
        var narrow = TableLibrary.Swarf.Row(TableKind.Screws, "M3")!.With("counterbore", Mm(3));
        var error = Assert.IsType<ErrorValue>(await Last(graph.WithRow(TableKind.Screws, narrow)));
        Assert.Equal("swarf.hole-size", error.Code);
        Assert.Equal("M3's Counterbore must be more than its Clearance hole: it is 3 mm, and the Clearance hole 3.4 mm.", error.Message);
        Assert.StartsWith("Mend M3's figures in the inspector, under Size", error.Try, StringComparison.Ordinal);
    }

    // ----- A shoulder for the head (the soak, 21 November 2026)

    /// <summary>A plate of the thickness, two points on its top, and a Hole of the kind and size there.</summary>
    private static Node[] Thin(double thickness, string kind, string size, params (string, Argument)[] more)
    {
        var plate = Box(40, 20, thickness);
        var placed = Node("sketch.place", ("sketch", Up), ("plane", TopOf("select.faces", Ref(plate))));
        return [plate, Sketch(TwoPoints), placed, Node("op.hole", [("at", Up), ("target", Ref(plate)), ("kind", Choice(kind)), ("size", Choice(size)), .. more])];
    }

    [Fact]
    public async Task A_counterbore_from_the_table_that_reaches_the_far_side_is_an_error_not_a_plain_hole_as_wide_as_the_head()
    {
        // The guide's screw holes with the plate made 4 mm thick: M5's counterbore is 5.4 mm deep, so it cut right through
        // and left plain 10 mm holes, said nowhere.
        var error = Assert.IsType<ErrorValue>(await Last(Thin(4, "counterbored", "M5")));
        Assert.Equal("swarf.hole-size", error.Code);
        Assert.Equal("The counterbore is 5.4 mm deep, and reaches the far side of the target at holes 1 and 2, so it leaves no shoulder for the screw's " +
                     "head to sit on: each would be a plain hole as wide as the head, not the one asked for.", error.Message);
        Assert.Equal("To keep the counterbore, make the target at least 6.4 mm thick there; or choose Custom for Size and a shallower Counterbore depth, " +
                     "for a screw with a lower head; or choose a smaller Size; or choose Plain for Kind.", error.Try);

        // Blind, and custom, alike: a 3 mm counterbore in a 2.5 mm plate, the hole 2.8 mm deep.
        var blind = Assert.IsType<ErrorValue>(await Last(Thin(2.5, "counterbored", "custom", ("diameter", Mm(3)), ("head", Mm(6)), ("bore", Mm(3)),
            ("extent", Choice("to-depth")), ("depth", Mm(3.5)))));
        Assert.StartsWith("The counterbore is 3 mm deep, and reaches the far side", blind.Message);
    }

    [Fact]
    public async Task A_shoulder_thinner_than_a_millimetre_drills_and_warns()
    {
        // 6 mm of plate under a 5.4 mm counterbore leaves 0.6 mm.
        var value = await Last(Thin(6, "counterbored", "M5"));
        Assert.IsType<PartValue>(value);
        var warning = Assert.Single(value.Warnings);
        Assert.Equal(BuiltIn.HoleShoulder, warning.Code);
        Assert.Equal("Holes 1 and 2 leave less than 1 mm of the target under the screw's head, as the counterbore is 5.4 mm deep: a shoulder that thin " +
                     "may break when the screw is tightened.", warning.Message);

        // A countersink's seat ends where its cone narrows to the hole: for M5, (11.2 − 5.5) / 2 = 2.85 mm down.
        var sunk = await Last(Thin(3.5, "countersunk", "M5"));
        Assert.Equal("Holes 1 and 2 leave less than 1 mm of the target under the screw's head, as the countersink is 2.85 mm deep to where it narrows " +
                     "to the hole: a shoulder that thin may break when the screw is tightened.", Assert.Single(sunk.Warnings).Message);
        Assert.StartsWith("The countersink is 2.85 mm deep to where it narrows to the hole, and reaches the far side of the target at holes 1 and 2",
            Assert.IsType<ErrorValue>(await Last(Thin(2.5, "countersunk", "M5"))).Message);
    }

    public static TheoryData<string, string> EveryRow() =>
        [.. TableLibrary.Swarf.Shipped.Single(t => t.Kind == TableKind.Screws).Rows.SelectMany(r => new[] { (r.Key, "counterbored"), (r.Key, "countersunk") })];

    [Theory]
    [MemberData(nameof(EveryRow))]
    public async Task Every_row_of_the_table_says_when_a_plate_is_too_thin_for_its_head(string size, string kind)
    {
        // Each row's seat, worked from its figures: half a millimetre under it is a thin shoulder, half a millimetre short
        // of it none, two millimetres under it a good one.
        // One hole in the middle of a plate wide enough for M12's head.
        var row = TableLibrary.Swarf.Row(TableKind.Screws, size)!;
        var seat = kind == "counterbored" ? row.Number("counterbore-depth")
            : (row.Number("countersink") - row.Number("clearance")) / 2 / Math.Tan(row.Number("countersink-angle") / 2 * Math.PI / 180);
        Node[] One(double thickness)
        {
            var plate = Box(60, 60, thickness);
            var placed = Node("sketch.place", ("sketch", Up), ("plane", TopOf("select.faces", Ref(plate))));
            return [plate, Sketch("point a (0, 0)\nfix a"), placed,
                    Node("op.hole", ("at", Up), ("target", Ref(plate)), ("kind", Choice(kind)), ("size", Choice(size)))];
        }

        Assert.Empty((await Last(One(seat + 2))).Warnings);
        Assert.Equal(BuiltIn.HoleShoulder, Assert.Single((await Last(One(seat + 0.5))).Warnings).Code);
        Assert.Equal("swarf.hole-size", Assert.IsType<ErrorValue>(await Last(One(Math.Max(seat - 0.5, seat / 2)))).Code);
    }

    [Theory]
    [MemberData(nameof(EveryRow))]
    public async Task The_thickness_an_error_advises_is_accepted_when_typed(string size, string kind)
    {
        // A least figure in words is rounded up (the review: #4-40's seat is 3.2512 mm, and 4.25 mm, rounded down, was
        // advised and warned when typed). For every row: the advice of a plate too thin, typed, drills quietly.
        Node[] One(double thickness)
        {
            var plate = Box(60, 60, thickness);
            var placed = Node("sketch.place", ("sketch", Up), ("plane", TopOf("select.faces", Ref(plate))));
            return [plate, Sketch("point a (0, 0)\nfix a"), placed,
                    Node("op.hole", ("at", Up), ("target", Ref(plate)), ("kind", Choice(kind)), ("size", Choice(size)))];
        }

        var error = Assert.IsType<ErrorValue>(await Last(One(1)));
        var advised = System.Text.RegularExpressions.Regex.Match(error.Try!, @"at least ([0-9.]+) mm thick");
        Assert.True(advised.Success, error.Try);
        var typed = double.Parse(advised.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Empty(Assert.IsType<PartValue>(await Last(One(typed))).Warnings);
    }

    [Fact]
    public async Task A_least_figure_is_rounded_up_to_the_hundredth_beside_figures_to_the_hundredth()
    {
        // #4-40's counterbore is 0.128 in, 3.2512 mm: the message says 3.25, and the least thickness, 4.2512, as 4.26.
        var error = Assert.IsType<ErrorValue>(await Last(Thin(2, "counterbored", "#4-40")));
        Assert.StartsWith("The counterbore is 3.25 mm deep", error.Message, StringComparison.Ordinal);
        Assert.Contains("make the target at least 4.26 mm thick there", error.Try, StringComparison.Ordinal);
    }

    /// <summary>One M5 counterbored hole, or several, on the top of a plate of this size, 8 mm thick.</summary>
    private static Node[] Bored(double length, double width, string points)
    {
        var plate = Box(length, width, 8);
        var placed = Node("sketch.place", ("sketch", Up), ("plane", TopOf("select.faces", Ref(plate))));
        return [plate, Sketch(points), placed,
                Node("op.hole", ("at", Up), ("target", Ref(plate)), ("kind", Choice("counterbored")), ("size", Choice("M5")))];
    }

    private const string FourHoles = "point a (-20, -7)\npoint b (20, -7)\npoint c (-20, 7)\npoint d (20, 7)\nfix a\nfix b\nfix c\nfix d";

    // ----- Judged against the seat, along the hole's axis, never the plane it starts on (the re-review)

    private static Node Centred(double diameter, double height) => Node("part.cylinder", ("diameter", Mm(diameter)), ("height", Mm(height)), ("align", Choice("centre")));

    private static Node Ball(double diameter) => Node("part.sphere", ("diameter", Mm(diameter)), ("align", Choice("centre")));

    private static Node Less(Node target, Node tool) => Node("op.cut", ("target", Ref(target)), ("tool", Ref(tool)));

    private static Node Drill(Node target, (double X, double Y, double Z) at, string kind, string size) =>
        Node("op.hole", ("at", Vector(at.X, at.Y, at.Z)), ("target", Ref(target)), ("kind", Choice(kind)), ("size", Choice(size)));

    // Each case: the solid, the nodes it is made of, and where its hole goes. Kerf's boxes, cylinders and spheres are
    // centred, so a plate 8 thick has its top at z = 4.
    private static Node[] Case(string name, string kind, string size)
    {
        Node[] On(Node[] made, (double, double, double) at) => [.. made, Drill(made[^1], at, kind, size)];
        Node[] Plate(double length, double width, (double, double, double) at) => On([Box(length, width, 8)], at);
        Node[] Edged(string op, (string, Argument) amount, (double, double, double) at)
        {
            var plate = Box(60, 20, 8);
            var edge = Select("select.edges", Ref(plate), ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()");
            return On([plate, Node(op, ("edges", edge), amount)], at);
        }

        Node[] Pocketed(double from)
        {
            var plate = Box(60, 40, 8);
            var pocket = Box(10, 10, 12);
            var placed = Node("op.move", ("shape", Up), ("by", Vector(from + 5, 0, 4)));
            return On([plate, pocket, placed, Less(plate, placed)], (0, 0, 4));
        }

        switch (name)
        {
            case "cylinder d20": return On([Centred(20, 40)], (10, 0, 0));
            case "cylinder d60": return On([Centred(60, 40)], (30, 0, 0));
            case "tube, 5 mm wall": { var (o, i) = (Centred(40, 40), Centred(30, 50)); return On([o, i, Less(o, i)], (20, 0, 0)); }
            case "tube, 3 mm wall": { var (o, i) = (Centred(40, 40), Centred(34, 50)); return On([o, i, Less(o, i)], (20, 0, 0)); }
            case "sphere d40": return On([Ball(40)], (0, 0, 20));
            case "dome shell, 4 mm": { var (o, i) = (Ball(40), Ball(32)); return On([o, i, Less(o, i)], (0, 0, 20)); }
            case "tilted plate":
            {
                var plate = Box(40, 40, 8);
                var tilted = Node("op.rotate", ("shape", Up), ("axis", AxisOf("X")), ("angle", Deg(30)));
                return On([plate, tilted], (0, -4 * Math.Sin(Math.PI / 6), 4 * Math.Cos(Math.PI / 6)));
            }

            case "boss d11": { var boss = Centred(11, 10); return On([boss], (0, 0, 5)); }
            case "boss d10.2": { var boss = Centred(10.2, 10); return On([boss], (0, 0, 5)); }
            case "flush at y = 5": return Plate(40, 20, (0, 5, 4));
            case "y = 7": return Plate(40, 20, (0, 7, 4));
            case "y = 5.01": return Plate(40, 20, (0, 5.01, 4));
            case "a corner": return Plate(40, 40, (17, 17, 4));
            case "rib 6": return Plate(60, 6, (0, 0, 4));
            case "rib 7.5": return Plate(60, 7.5, (0, 0, 4));
            case "rib 8": return Plate(60, 8, (0, 0, 4));
            case "rib 10": return Plate(60, 10, (0, 0, 4));
            case "a fillet r3, the hole at y = 4": return Edged("op.fillet", ("radius", Mm(3)), (0, 4, 4));
            case "a chamfer of 1 mm, the hole at y = 4.5": return Edged("op.chamfer", ("length", Mm(1)), (0, 4.5, 4));
            case "a chamfer of 1 mm, the hole at y = 3.5": return Edged("op.chamfer", ("length", Mm(1)), (0, 3.5, 4));
            case "a pocket 3 mm from the hole's wall": return Pocketed(2.75 + 3);
            case "a pocket under the head, deeper than the seat": return Pocketed(4);
            default: throw new ArgumentException(name);
        }
    }

    [Theory]
    // A sound hole on a curved or sloping face is no hole past a side (the re-review: each warned "would overhang its
    // edge … at least 5 mm from every edge of the face", where the face has none).
    [InlineData("cylinder d20", "counterbored", "M3", null)]
    [InlineData("cylinder d20", "counterbored", "M5", null)]
    [InlineData("cylinder d20", "countersunk", "M3", null)]
    [InlineData("cylinder d60", "counterbored", "M5", null)]
    [InlineData("tube, 5 mm wall", "counterbored", "M3", null)]
    [InlineData("sphere d40", "counterbored", "M5", null)]
    [InlineData("sphere d40", "countersunk", "M3", null)]
    [InlineData("tilted plate", "counterbored", "M5", null)]
    [InlineData("boss d11", "counterbored", "M5", null)]
    [InlineData("boss d10.2", "counterbored", "M5", null)]
    [InlineData("flush at y = 5", "counterbored", "M5", null)]
    // No shoulder, and a thin one, judged under the seat however the face curves (the re-review: the dome shell drilled
    // a plain hole through, said only as past the side).
    [InlineData("dome shell, 4 mm", "counterbored", "M5", "swarf.hole-size")]
    [InlineData("tube, 3 mm wall", "counterbored", "M5", "swarf.hole-size")]
    [InlineData("dome shell, 4 mm", "counterbored", "M3", BuiltIn.HoleShoulder)]
    // The part ending sideways before the head does.
    [InlineData("y = 7", "counterbored", "M5", BuiltIn.HolePastSide)]
    [InlineData("y = 5.01", "counterbored", "M5", BuiltIn.HolePastSide)]
    [InlineData("a corner", "counterbored", "M5", BuiltIn.HolePastSide)]
    [InlineData("rib 6", "counterbored", "M5", BuiltIn.HolePastSide)]
    [InlineData("rib 7.5", "counterbored", "M5", BuiltIn.HolePastSide)]
    [InlineData("rib 8", "counterbored", "M5", BuiltIn.HolePastSide)]
    [InlineData("rib 10", "countersunk", "M5", BuiltIn.HolePastSide)]
    // The arguable ones, as the rule gives them (C22): a seat with material under it all round is not past the side,
    // even where the surface's edge is rounded or chamfered away above it; a pocket is a side where it is under the head
    // at the seat's depth.
    [InlineData("a fillet r3, the hole at y = 4", "counterbored", "M5", null)]
    [InlineData("a chamfer of 1 mm, the hole at y = 4.5", "counterbored", "M5", null)]
    [InlineData("a chamfer of 1 mm, the hole at y = 3.5", "countersunk", "M5", null)]
    [InlineData("a pocket 3 mm from the hole's wall", "counterbored", "M5", null)]
    [InlineData("a pocket under the head, deeper than the seat", "counterbored", "M5", BuiltIn.HolePastSide)]
    public async Task Where_the_material_is_is_judged_along_the_holes_axis_from_its_seat(string name, string kind, string size, string? expected)
    {
        var value = await Last(Case(name, kind, size));
        if (expected == "swarf.hole-size")
        {
            Assert.Equal(expected, Assert.IsType<ErrorValue>(value).Code);
            return;
        }

        var part = Assert.IsType<PartValue>(value);
        if (expected is null)
        {
            Assert.Empty(part.Warnings);
            return;
        }

        var warning = Assert.Single(part.Warnings);
        Assert.Equal(expected, warning.Code);
        Assert.DoesNotContain("every edge of the face", warning.Try, StringComparison.Ordinal);
        Assert.DoesNotContain("thick", expected == BuiltIn.HolePastSide ? warning.Try : "", StringComparison.Ordinal);
    }

    [Theory]
    // The guide's screw holes with the plate 15 wide (holes at y = ±7, the edge at 7.5, M5's head 10 across): the head
    // overhangs by 4.5 mm; 48 long, it overhangs the ends by 1 mm. A rib 8 wide, and a hole near a corner.
    [InlineData(60, 15, FourHoles, "The counterbores of holes 1 to 4 reach past the side of the target: at the counterbore's depth, 5.4 mm, the part ends before the screw's head, 10 mm across, does, so the head would overhang it.")]
    [InlineData(48, 30, FourHoles, "The counterbores of holes 1 to 4 reach past the side of the target: at the counterbore's depth, 5.4 mm, the part ends before the screw's head, 10 mm across, does, so the head would overhang it.")]
    [InlineData(60, 8, "point a (0, 0)\nfix a", "The counterbore of hole 1 reaches past the side of the target: at the counterbore's depth, 5.4 mm, the part ends before the screw's head, 10 mm across, does, so the head would overhang it.")]
    [InlineData(40, 40, "point a (17, 17)\nfix a", "The counterbore of hole 1 reaches past the side of the target: at the counterbore's depth, 5.4 mm, the part ends before the screw's head, 10 mm across, does, so the head would overhang it.")]
    public async Task A_head_that_reaches_past_the_side_is_said_as_that_and_never_told_to_thicken_the_part(double length, double width, string points, string expected)
    {
        // The plate is 8 thick, and the seat 5.4 deep: the shoulder is whole wherever the seat is over the part.
        var value = await Last(Bored(length, width, points));
        var warning = Assert.Single(Assert.IsType<PartValue>(value).Warnings);
        Assert.Equal(BuiltIn.HolePastSide, warning.Code);
        Assert.Equal(expected, warning.Message);
        Assert.Equal("Move the hole away from where the part ends beside it, until the head's rim, 5 mm from the hole's centre, is over the part at the " +
                     "counterbore's depth; or choose a smaller Size; or choose Plain for Kind.", warning.Try);
        Assert.DoesNotContain("thick", warning.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_narrow_slot_or_a_thin_void_under_the_seat_is_seen()
    {
        // An M5 counterbore in a 60 × 60 × 8 plate (z from -4 to 4): the seat is at z = -1.4, 2.6 mm of plate under it.
        // A slot 1 mm wide from the bottom up to 0.2 mm under the seat, at 22.5° (between two of the eight probes there
        // were); and a void 0.5 mm high, 0.25 mm under the seat, round the hole (between the two depths there were).
        async Task<Value> With(params Node[] cutter)
        {
            var plate = Box(60, 60, 8);
            var cut = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(cutter[^1])));
            var placed = Node("sketch.place", ("sketch", Up), ("plane", TopOf("select.faces", Ref(plate))));
            return await Last([plate, .. cutter, cut, Sketch("point a (0, 0)\nfix a"), placed,
                               Node("op.hole", ("at", Up), ("target", Ref(cut)), ("kind", Choice("counterbored")), ("size", Choice("M5")))]);
        }

        var bar = Box(10, 1, 2.4);
        var under = Node("op.move", ("shape", Up), ("by", Vector(5, 0, -2.8)));
        var slot = await With(bar, under, Node("op.rotate", ("shape", Up), ("axis", AxisOf("Z")), ("angle", Deg(22.5))));
        Assert.Equal(BuiltIn.HoleShoulder, Assert.Single(Assert.IsType<PartValue>(slot).Warnings).Code);

        var outer = Node("part.cylinder", ("diameter", Mm(9.5)), ("height", Mm(0.5)), ("align", Choice("centre")));
        var inner = Node("part.cylinder", ("diameter", Mm(6)), ("height", Mm(2)), ("align", Choice("centre")));
        var annulus = Node("op.cut", ("target", Ref(outer)), ("tool", Ref(inner)));
        var low = Node("op.move", ("shape", Up), ("by", Vector(0, 0, -1.9)));
        var hollow = await With(outer, inner, annulus, low);
        Assert.Equal(BuiltIn.HoleShoulder, Assert.Single(Assert.IsType<PartValue>(hollow).Warnings).Code);
    }

    // ----- Choices driven by a Choice node (D15)

    [Fact]
    public async Task A_Choice_node_drives_a_holes_kind_and_size()
    {
        // countersunk M5, as the Countersunk theory above works it out, but chosen by two Choice nodes.
        var kind = Node("value.choice", ("value", new Literal(new ChoiceValue("countersunk") { Of = ["plain", "countersunk"] }))).Named("finish");
        var size = Node("value.choice", ("value", new Literal(new ChoiceValue("M5") { Of = ["M3", "M5"] }))).Named("screw");
        var nodes = Drilled(TwoPoints, ("kind", Ref(kind)), ("size", Ref(size)));
        var part = PartOf(await Last([kind, size, .. nodes]));
        var (big, small) = (11.2 / 2, 5.5 / 2);
        var frustum = Math.PI * (big - small) * (big * big + big * small + small * small) / 3;
        Assert.Equal(Plate - 2 * (frustum + Cylinder(5.5, 5 - (big - small))), part.Volume, 6);
    }

    [Fact]
    public async Task A_driven_choice_decides_which_parameters_are_used_once_its_value_is_known()
    {
        // Custom, chosen by a Choice node: the hole reads its Diameter, 6 mm, and not the Fit, which only a row has.
        var size = Node("value.choice", ("value", new Literal(new ChoiceValue("custom") { Of = ["M3", "custom"] })));
        var part = PartOf(await Last([size, .. Drilled(TwoPoints, ("size", Ref(size)), ("diameter", Mm(6)))]));
        Assert.Equal(Plate - 2 * Cylinder(6, 5), part.Volume, 6);
    }

    [Fact]
    public async Task A_choice_that_arrives_not_among_the_parameters_options_is_the_nodes_error()
    {
        // A function's input of kind choice can carry any key; the Hole says which it can take when it runs.
        var hole = Node("op.hole", ("at", Vector(0, 0, 2.5)), ("target", new Input("shape")), ("kind", new Input("kind")));
        var function = new Function("fn.drill", "Drill",
            [new FunctionInput("shape", ValueKind.Part), new FunctionInput("kind", ValueKind.Choice)], [hole]);
        var plate = Box(40, 20, 5);
        var call = Node("fn.drill", ("shape", Ref(plate)), ("kind", Choice("drilled")));
        var graph = Screwed(Linked(plate, call)) with { Functions = [function] };
        var error = Assert.IsType<ErrorValue>(await Last(graph));
        Assert.Contains("Kind must be Plain, Counterbored, Countersunk, Threaded, Heat-set insert or Nut trap; it is \"drilled\".", error.Message);
    }

    [Fact]
    public async Task A_driven_choice_exports_as_a_switch_over_its_cases_that_gives_the_graphs_result()
    {
        var size = Node("value.choice", ("value", new Literal(new ChoiceValue("M4") { Of = ["M3", "M4"] }))).Named("screw") with { IsParameter = true };
        var kind = Node("value.choice", ("value", new Literal(new ChoiceValue("counterbored") { Of = ["plain", "counterbored"] }))).Named("finish");
        var plate = Box(40, 20, 10);
        var placed = Node("sketch.place", ("sketch", Up), ("plane", TopOf("select.faces", Ref(plate))));
        var graph = Screwed(Linked(size, kind, plate, Sketch(TwoPoints), placed,
            Node("op.hole", ("at", Up), ("target", Ref(plate)), ("kind", Ref(kind)), ("size", Ref(size)))));
        var expected = PartOf(await Last(graph));
        Assert.Equal(40 * 20 * 10 - 2 * (Cylinder(4.5, 10 - 4.4) + Cylinder(8, 4.4)), expected.Volume, 6);
        var code = CSharpExport.Export(graph);
        Assert.Contains("string screw = \"M4\"", code);
        Assert.Contains("switch {", code);
        var part = Assert.IsAssignableFrom<Part>(ExportTests.Run(code));
        Assert.Equal(expected.Volume, part.Volume, 9);
    }

    // ----- Kerf's hole shape cuts both ways (made loud until Swarf cuts with CutHole)

    [Fact]
    public async Task A_through_hole_into_the_inside_of_one_arm_that_cuts_the_other_too_says_so()
    {
        // Into the left wall's inside face, x = −10, at (−10, 0, 12): Z out of the wall is +X, so the hole goes −X through
        // the 5 mm wall. Kerf 0.9.0's tool goes as far +X, across the gap and through the right wall too: two holes of
        // π × 1.7² × 5 = 45.40 mm³ each where one was meant. The result is that, and it warns.
        var outer = Node("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(20)));
        var inner = Node("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(20)));
        var raised = Node("op.move", ("shape", Ref(inner)), ("by", Vector(0, 0, 5)));
        var channel = Node("op.cut", ("target", Ref(outer)), ("tool", Ref(raised)));
        var hole = Node("op.hole", ("at", Vector(-10, 0, 12)), ("target", Ref(channel)));
        var value = await Last(outer, inner, raised, channel, hole);
        var part = PartOf(value);
        var u = 30 * 20 * 20 - 20 * 20 * 15;
        Assert.Equal(u - 2 * Cylinder(3.4, 5), part.Volume, 6);
        var warning = Assert.Single(value.Warnings, w => w.Code == BuiltIn.HoleCutsBehind);
        Assert.StartsWith("Hole 1 also cuts away 45.3", warning.Message);
        Assert.Contains("A later Swarf will cut one way", warning.Message);
    }

    [Fact]
    public async Task A_hole_into_a_plate_with_nothing_behind_its_face_says_nothing_of_it()
    {
        var value = await Last(Drilled(TwoPoints, ("extent", Choice("to-depth")), ("depth", Mm(3))));
        Assert.DoesNotContain(value.Warnings, w => w.Code == BuiltIn.HoleCutsBehind);
    }

    [Fact]
    public async Task A_blind_hole_into_the_floor_of_a_slot_cuts_into_the_roof_too_and_says_so()
    {
        // A 30 × 20 × 20 block standing on XY with a slot 2 mm high right through it at z = 5..7. A hole 3 mm deep into
        // the slot's floor, at (0, 0, 5), goes down π × 1.7² × 3 = 27.24 mm³; Kerf 0.9.0's tool reaches as far up, to
        // z = 8, and so takes π × 1.7² × 1 = 9.08 mm³ from the roof above the slot, which a hole into the floor should
        // never touch. The result is that, and it warns.
        var block = Node("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(20)));
        var gap = Node("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(2)));
        var raised = Node("op.move", ("shape", Ref(gap)), ("by", Vector(0, 0, 5)));
        var slot = Node("op.cut", ("target", Ref(block)), ("tool", Ref(raised)));
        var hole = Node("op.hole", ("at", Vector(0, 0, 5)), ("target", Ref(slot)), ("extent", Choice("to-depth")), ("depth", Mm(3)));
        var value = await Last(block, gap, raised, slot, hole);
        Assert.Equal(30 * 20 * 20 - 30 * 20 * 2 - Cylinder(3.4, 3) - Cylinder(3.4, 1), PartOf(value).Volume, 6);
        var warning = Assert.Single(value.Warnings, w => w.Code == BuiltIn.HoleCutsBehind);
        Assert.StartsWith("Hole 1 also cuts away 9.0", warning.Message);
    }

    // The figure a cuts-behind warning says, in mm³.
    private static double Said(Notice warning) =>
        double.Parse(warning.Message.Split(" away ")[1].Split(" mm³")[0], System.Globalization.CultureInfo.InvariantCulture);

    private static Node Cyl(double diameter, double height) => Node("part.cylinder", ("diameter", Mm(diameter)), ("height", Mm(height)));

    [Fact]
    public async Task A_cross_hole_beside_a_shoulder_says_what_it_cut_from_the_shoulder()
    {
        // A Ø20 shaft from z = 0 to 20 and a Ø30 shoulder from z = 20 to 30. An M3 through hole into the shaft's side at
        // (10, 0, 19): its start face is the shaft's, x = 10 at y = 0, and its axis X. Its mouth, radius 1.7 about z = 19,
        // reaches up to z = 20.7, past the shoulder's underside at z = 20; Kerf 0.9.0's tool reaches back out along +X and
        // notches the shoulder there: the segment of the mouth above z = 20 (1.7² acos(1/1.7) − 1 × √(1.7² − 1) =
        // 1.3474 mm²), each strip of it from x = 10 out to the shoulder's rim at √(15² − y²), a little under 5 mm. Worked
        // by integrating ∫∫ (√(225 − y²) − 10) dy dz over the segment: 6.7189 mm³, a little under 5 × 1.3474 = 6.737. An
        // earlier rule left out every piece touching the start plane, and said nothing of this.
        var shaft = Cyl(20, 20);
        var body = Cyl(30, 10);
        var raised = Node("op.move", ("shape", Ref(body)), ("by", Vector(0, 0, 20)));
        var joined = Node("op.join", ("target", Ref(shaft)), ("tool", Ref(raised)));
        var hole = Node("op.hole", ("at", Vector(10, 0, 19)), ("target", Ref(joined)));
        var value = await Last(shaft, body, raised, joined, hole);
        Assert.IsType<PartValue>(value);
        var warning = Assert.Single(value.Warnings, w => w.Code == BuiltIn.HoleCutsBehind);
        Assert.Equal(6.7189, Said(warning), 1);
    }

    [Fact]
    public async Task A_hole_into_a_shafts_side_or_into_the_inside_of_a_bore_with_nothing_behind_says_nothing_of_it()
    {
        // Into a Ø20 shaft's side: the face falls away from the hole's tangent plane, so nothing is behind.
        var shaft = Cyl(20, 20);
        var plain = await Last(shaft, Node("op.hole", ("at", Vector(10, 0, 10)), ("target", Ref(shaft)), ("extent", Choice("to-depth")), ("depth", Mm(3))));
        Assert.DoesNotContain(plain.Warnings, w => w.Code == BuiltIn.HoleCutsBehind);

        // From the inside of a Ø20 bore through a 40 × 40 × 20 block, 3 mm deep into the wall at (10, 0, 10): the bore's
        // surface rises above the hole's tangent plane inside the mouth (by 10 − √(100 − 1.7²) = 0.145 mm at its edge),
        // and that sliver is the hole's own; the tool's 3 mm back into the bore reaches nothing else.
        var block = Box(40, 40, 20);
        var bore = Cyl(20, 20);
        var lowered = Node("op.move", ("shape", Ref(bore)), ("by", Vector(0, 0, -10)));
        var bored = Node("op.cut", ("target", Ref(block)), ("tool", Ref(lowered)));
        var into = await Last(block, bore, lowered, bored,
            Node("op.hole", ("at", Vector(10, 0, 0)), ("target", Ref(bored)), ("extent", Choice("to-depth")), ("depth", Mm(3))));
        Assert.IsType<PartValue>(into);
        Assert.DoesNotContain(into.Warnings, w => w.Code == BuiltIn.HoleCutsBehind);
    }

    [Fact]
    public async Task Two_overlapping_holes_through_the_far_arm_count_what_they_share_once()
    {
        // The U of the first test, with two holes 2 mm apart at (−10, ±1, 12). Behind, each takes a Ø3.4 disc out of the
        // 5 mm far arm, and the two discs overlap in a lens of 2 × 1.7² acos(1/1.7) − 1 × √(4 × 1.7² − 4) = 2.6948 mm²:
        // together (2π × 1.7² − 2.6948) × 5 = 77.32 mm³, not the 90.79 of counting each whole.
        var outer = Node("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(20)));
        var inner = Node("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(20)));
        var raised = Node("op.move", ("shape", Ref(inner)), ("by", Vector(0, 0, 5)));
        var channel = Node("op.cut", ("target", Ref(outer)), ("tool", Ref(raised)));
        var two = Node("value.list").WithBlocks(Block.Of("items", Node("value.vector", ("x", Mm(-10)), ("y", Mm(-1)), ("z", Mm(12))),
            Node("value.vector", ("x", Mm(-10)), ("y", Mm(1)), ("z", Mm(12)))));
        var value = await Last(outer, inner, raised, channel, two, Node("op.hole", ("at", Ref(two)), ("target", Ref(channel))));
        var warning = Assert.Single(value.Warnings, w => w.Code == BuiltIn.HoleCutsBehind);
        Assert.StartsWith("Holes 1 and 2 also cut away", warning.Message);
        Assert.Equal(77.32, Said(warning), 0);
    }

    // ----- Sketches and the export

    [Fact]
    public async Task A_constrained_sketchs_points_go_with_its_faces_and_construction_points_dont()
    {
        // A 40 × 20 rectangle with a point in it: one face, and the point beside it; extruding takes the face alone.
        var drawing = Core.Sketching.Drawing.Rectangle;
        var sketch = Assert.IsType<SketchValue>(await Last(Sketch(drawing + "\npoint p (20, 10)\nfix p\npoint q (5, 5) construction\nfix q")));
        Assert.Equal(800, sketch.Sketch.Area, 9);
        Assert.Equal(new Point3D(20, 10, 0), Assert.Single(Holes.PointsOf(sketch.Sketch)));
        Assert.EndsWith("1 point", sketch.Summary);

        var plate = PartOf(await Last(Sketch(drawing + "\npoint p (20, 10)\nfix p"), Node("op.extrude", ("profile", Up), ("distance", Mm(5)))));
        Assert.Equal(4000, plate.Volume, 9);
    }

    [Fact]
    public async Task A_sketch_of_points_alone_extrudes_to_nothing_and_says_so()
    {
        var points = Assert.IsType<SketchValue>(await Last(Sketch(TwoPoints)));
        Assert.Equal(2, Holes.PointsOf(points.Sketch).Count);

        var extruded = Assert.IsType<ErrorValue>(await Last(Sketch(TwoPoints), Node("op.extrude", ("profile", Up), ("distance", Mm(5)))));
        Assert.Equal("swarf.no-faces", extruded.Code);
        Assert.Contains("only points (where holes go)", extruded.Message);

        var rounded = Assert.IsType<ErrorValue>(await Last(Sketch(TwoPoints), Node("sketch.round-corners", ("sketch", Up))));
        Assert.Equal("swarf.sketch-points", rounded.Code);
    }

    [Fact]
    public async Task Each_kind_exports_as_Kerfs_calls_and_gives_the_graphs_result()
    {
        var graphs = new[]
        {
            Screwed(Linked(Drilled(TwoPoints))),
            // M3, not M5, whose 5.4 mm counterbore goes right through this 5 mm plate, now an error (the soak, 21 November 2026).
            Screwed(Linked(Drilled(TwoPoints, ("kind", Choice("counterbored")), ("size", Choice("M3"))))),
            Screwed(Linked(Drilled(TwoPoints, ("kind", Choice("countersunk")), ("size", Choice("M4")), ("extent", Choice("to-depth")), ("depth", Mm(4.5))))),
            Screwed(Linked(Drilled(TwoPoints, ("kind", Choice("countersunk")), ("size", Choice("custom")), ("diameter", Mm(3)), ("head", Mm(6)),
                ("angle", Deg(82))))),
            Screwed(Linked(Drilled(TwoPoints, ("size", Choice("#8-32")), ("fit", Choice("tap"))))),
        };
        foreach (var graph in graphs)
        {
            var expected = PartOf(await Last(graph));
            var code = CSharpExport.Export(graph);
            Assert.Contains("HoleLocations(", code);
            var part = Assert.IsAssignableFrom<Part>(ExportTests.Run(code));
            Assert.Equal(expected.Volume, part.Volume, 9);
        }
    }

    [Fact]
    public async Task A_sketch_with_faces_and_points_exports_both()
    {
        // The plate's outline and its hole points in one sketch, as Fusion makes them: extruded up from XY, then drilled
        // from the bottom face, where the points are.
        var drawing = Core.Sketching.Drawing.Rectangle;
        var sketch = Sketch(drawing + "\npoint p (10, 10)\npoint q (30, 10)\nfix p\nfix q");
        var plate = Node("op.extrude", ("profile", Up), ("distance", Mm(5)));
        var graph = Screwed(Linked(sketch, plate, Node("op.hole", ("at", Ref(sketch)), ("target", Ref(plate)), ("size", Choice("M4")))));
        var expected = PartOf(await Last(graph));
        Assert.Equal(4000 - 2 * Cylinder(4.5, 5), expected.Volume, 6);
        var code = CSharpExport.Export(graph);
        var part = Assert.IsAssignableFrom<Part>(ExportTests.Run(code));
        Assert.Equal(expected.Volume, part.Volume, 9);
    }
}
