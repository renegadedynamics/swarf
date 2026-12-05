using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Topology;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The sample models (the roadmap's "Sample models, among them a Gridfinity bin generator") are real parts: the Gridfinity
/// bin measured with Measure against the standard's published figures, two of it stacked by Check fit, its options and
/// sizes each changed with nothing to fix, and every sample's print checks and its STL and 3MF; the board mount's pockets
/// as its insert table has them; the box's lid fitting with its clearance.
/// </summary>
public sealed class SampleModelTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly Settings Mm = Settings.Default;

    private static async Task<AppState> Worked(Graph graph)
    {
        var results = await new Evaluator().Evaluate(graph, Token);
        foreach (var (id, value) in results)
        {
            Assert.False(value is ErrorValue { Code: not "swarf.not-taken" }, $"node {id.Value}: {value.Summary}");
            Assert.True(value.Warnings.Count == 0, $"node {id.Value}: {string.Join(" ", value.Warnings)}");
        }

        return Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
    }

    private static Node Named(Graph graph, string name, string? operation = null) =>
        graph.AllNodes().Single(n => n.Name == name && (operation is null || n.Operation == operation));

    // A node's part, or a group's, whose shape is its last part.
    private static Part PartOf(AppState s, string name) => s.ResultOf(Named(s.Graph, name).Id) switch
    {
        PartValue p => p.Part,
        GroupValue { Shape: PartValue p } => p.Part,
        var other => throw new InvalidOperationException($"{name} is {other?.Summary ?? "nothing"}, not a part."),
    };

    private static bool Near(double a, double b, double within = 1e-6) => Math.Abs(a - b) < within;

    private static ElementRef Face(Part part, Func<Face, bool> which) => Element(ElementKind.Face, part.Faces(), which);

    private static ElementRef Edge(Part part, Func<Edge, bool> which) => Element(ElementKind.Edge, part.Edges(), which);

    private static ElementRef Element<T>(ElementKind kind, IReadOnlyList<T> all, Func<T, bool> which)
    {
        for (var i = 0; i < all.Count; i++)
        {
            if (which(all[i]))
            {
                return new ElementRef("sample", kind, i);
            }
        }

        throw new InvalidOperationException("No such element on the sample.");
    }

    // A flat face facing straight up or down, at a height.
    private static Func<Face, bool> Flat(double z, double facing) =>
        f => f.GeomType == GeomType.Plane && f.NormalAt() is var n && Near(n.Z, facing) && Near(f.Center().Z, z);

    private static string Reading(Measurement m, string label) => string.Join(" × ", m.Readings.Single(r => r.Label == label).Figures.Select(f => f.Text));

    // ----- The Gridfinity bin: the standard's figures, by Measure

    [Fact]
    public async Task The_gridfinity_bin_measures_as_the_standard_says()
    {
        // The example as it opens: 2 × 1 units, 3 high, one divider, the stacking lip, magnet holes and a label tab.
        var s = await Worked(Examples.GridfinityBin());
        var bin = PartOf(s, "bin");
        string Apart(Func<Face, bool> a, Func<Face, bool> b) => Measuring.Picks(bin, [Face(bin, a), Face(bin, b)], Mm, "bin").Readings[0].Figures[0].Text;

        // 42 mm a unit less 0.5 mm, so a 2 × 1 bin is 83.5 × 41.5 mm across its outer walls.
        Func<Face, bool> Side(double x, double y) => f => f.GeomType == GeomType.Plane && f.NormalAt() is var n && Near(n.X, x) && Near(n.Y, y);
        Assert.Equal("83.5 mm", Apart(Side(1, 0), Side(-1, 0)));
        Assert.Equal("41.5 mm", Apart(Side(0, 1), Side(0, -1)));

        // Heights from the bed: the floor at 7 mm; the walls' top 7 mm a height unit, 21 mm for 3, where the lip's profile
        // starts, at the edge round its narrowest; the lip's flat top 3.8 mm above that, its 4.4 mm profile cut flat; the
        // label tab 1 mm below the walls' top.
        var bed = Flat(0, -1);
        Assert.Equal("7 mm", Apart(bed, Flat(7, 1)));
        var narrowest = Measuring.Picks(bin, [Face(bin, bed), Edge(bin, e => e.GeomType == GeomType.Line && Near(e.Center().Z, 21) && Near(e.Center().X, 0) &&
                                                                         Near(Math.Abs(e.Center().Y), 41.5 / 2 - 2.6))], Mm, "bin");
        Assert.Equal("21 mm", narrowest.Readings[0].Figures[0].Text);
        Assert.Equal("24.8 mm", Apart(bed, Flat(24.8, 1)));
        Assert.Equal("20 mm", Apart(bed, Flat(20, 1)));

        // The foot on the bed: 35.6 mm square with corners of 0.8 mm (41.5 less twice its two slopes, 0.8 and 2.15), so its
        // straight sides are 34 mm.
        var footSide = Measuring.Picks(bin, [Edge(bin, e => e.GeomType == GeomType.Line && Near(e.Center().Z, 0) && Near(e.Length, 34, 1e-4))], Mm, "bin");
        Assert.Equal("34 mm", Reading(footSide, "Length"));
        var footCorner = Measuring.Picks(bin, [Edge(bin, e => e.GeomType == GeomType.Circle && Near(e.Center().Z, 0) && Near(e.Length, 0.8 * Math.PI / 2))], Mm, "bin");
        Assert.Equal("0.8 mm", Reading(footCorner, "Radius"));

        // The magnet holes: 6.5 mm across, 2.4 mm deep, at the corners of a 26 mm square in each cell (the right-hand cell's
        // centre is at x = 21). A hole's round side may be two faces, each half of it: one is picked, as a click would.
        Face Magnet(double x, double y) => bin.Faces().First(f => f.GeomType == GeomType.Cylinder && f.Center().Z < 2.5 &&
                                                                   Math.Abs(f.Center().X - x) < 3.3 && Math.Abs(f.Center().Y - y) < 3.3);
        var hole = Face(bin, f => f.IsSame(Magnet(8, -13)));
        Assert.Equal("6.5 mm", Reading(Measuring.Picks(bin, [hole], Mm, "bin"), "Diameter"));
        Assert.Equal("2.4 mm", Apart(bed, Flat(2.4, -1)));
        foreach (var (x, y) in new[] { (34.0, -13.0), (8.0, 13.0) })
        {
            var spacing = Measuring.Picks(bin, [hole, Face(bin, f => f.IsSame(Magnet(x, y)))], Mm, "bin");
            Assert.Equal(Measuring.CentreToCentre, spacing.Readings[0].Label);
            Assert.Equal("26 mm", spacing.Readings[0].Figures[0].Text);
        }
    }

    [Fact]
    public async Task The_gridfinity_foot_is_the_standards_profile_to_the_cubic_millimetre()
    {
        // The foot is a ruled loft whose sections share their corners' centres, so each slope's area is a quadratic in its
        // height and Simpson's rule is exact: a rounded square of side 41.5 − 2i and corner 3.75 − i, i its inset.
        static double Area(double i) => (41.5 - 2 * i) * (41.5 - 2 * i) - (4 - Math.PI) * (3.75 - i) * (3.75 - i);
        static double Slope(double h, double from, double to) => h / 6 * (Area(from) + 4 * Area((from + to) / 2) + Area(to));
        var expected = Slope(0.8, 2.95, 2.15) + 1.8 * Area(2.15) + Slope(2.15, 2.15, 0);

        var s = await Worked(Examples.GridfinityBin());
        var foot = PartOf(s, "foot");
        Assert.Equal(expected, foot.Volume, 6);
        var box = foot.Shape.Bounds();
        Assert.Equal(4.75, box.Max.Z - box.Min.Z, 6);
    }

    [Fact]
    public async Task Two_gridfinity_bins_stack_the_upper_ones_feet_resting_on_the_lower_ones_lip()
    {
        // The bin above stands in the lip of the one below, the lower slope of each foot flat on the lip's lower slope, both
        // 45°: so its feet come 0.35 mm below the walls' top (the foot's 2.95 mm inset at the bed less the lip's narrowest,
        // 2.6), clear of the dividers and the label tab 1 mm below it, and nothing is shared.
        var graph = Examples.GridfinityBin();
        var bin = graph.Nodes[^1];
        var below = Node.Create("op.move", 1, ("shape", new NodeReference(bin.Id)), ("by", Literals.Vector(0, 0, 0)));
        var above = Node.Create("op.move", 1, ("shape", new NodeReference(bin.Id)), ("by", Literals.Vector(0, 0, 21 - 0.35)));
        var stack = Node.Create(Flow.List, 1).WithName("stack").WithBlocks(Block.Of("items", below, above));
        var s = await Worked(graph.Append(stack));

        var report = FitChecks.Run(s, 0.2, cancellationToken: Token);
        var pair = Assert.Single(report.Pairs);
        Assert.Equal(FitKind.Touching, pair.Kind);
        Assert.Contains("face to face", pair.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("units_wide", 3, null)]
    [InlineData("units_deep", 2, null)]
    [InlineData("units_high", 2, null)]
    [InlineData("units_high", 6, null)]
    [InlineData("dividers", 0, null)]
    [InlineData("dividers", 3, null)]
    [InlineData(null, 0, "stacking_lip")]
    [InlineData(null, 0, "magnet_holes")]
    [InlineData(null, 0, "label_tab")]
    public async Task The_gridfinity_bin_follows_its_sizes_and_options_with_nothing_to_fix(string? parameter, double value, string? option)
    {
        var s = AppState.Empty with { Graph = Examples.GridfinityBin() };
        if (parameter is not null)
        {
            var node = Named(s.Graph, parameter);
            s = Commands.SetArgument(s, node.Id, "value", new Literal(new NumberValue(value, Dimension.None)));
        }
        else
        {
            var node = Named(s.Graph, option!, "value.boolean");
            s = Commands.SetArgument(s, node.Id, "value", new Literal(new BooleanValue(false)));
        }

        var worked = await Worked(s.Graph);
        var bin = PartOf(worked, "bin").Shape.Bounds();
        // Across, 42 mm a unit less 0.5; up, 7 mm a unit and the lip's 3.8 where there is one.
        var wide = parameter == "units_wide" ? value : 2;
        var deep = parameter == "units_deep" ? value : 1;
        var high = parameter == "units_high" ? value : 3;
        Assert.Equal(42 * wide - 0.5, bin.Max.X - bin.Min.X, 5);
        Assert.Equal(42 * deep - 0.5, bin.Max.Y - bin.Min.Y, 5);
        Assert.Equal(7 * high + (option == "stacking_lip" ? 0 : 3.8), bin.Max.Z - bin.Min.Z, 5);
    }

    [Fact]
    public async Task A_gridfinity_bin_1_unit_high_has_no_inside_and_says_so()
    {
        // The floor is 7 mm up, a whole unit: the inside's loft would fold back on itself, and is refused, loudly.
        var s = AppState.Empty with { Graph = Examples.GridfinityBin() };
        s = Commands.SetArgument(s, Named(s.Graph, "units_high").Id, "value", new Literal(new NumberValue(1, Dimension.None)));
        var results = await new Evaluator().Evaluate(s.Graph, Token);
        Assert.Equal("construction.loft-folds", Assert.IsType<ErrorValue>(results[Named(s.Graph, "hollow").Id]).Code);
        Assert.IsType<ErrorValue>(results[s.Graph.Nodes[^1].Id]);
    }

    [Fact]
    public async Task The_gridfinity_bins_screw_holes_go_6_mm_up_behind_its_magnets()
    {
        // Screw holes beside the magnets: each 3 mm across, 6 mm deep, the first 2.4 mm inside the magnet's hole, so each
        // cell's four take 4 × π × 1.5² × 3.6 mm³ more.
        var with = await Worked(Examples.GridfinityBin());
        var s = AppState.Empty with { Graph = Examples.GridfinityBin() };
        s = Commands.SetArgument(s, Named(s.Graph, "screw_holes", "value.boolean").Id, "value", new Literal(new BooleanValue(true)));
        var screwed = await Worked(s.Graph);
        Assert.Equal(2 * 4 * Math.PI * 1.5 * 1.5 * 3.6, PartOf(with, "bin").Volume - PartOf(screwed, "bin").Volume, 4);
    }

    // ----- Every sample prints, and exports

    [Fact]
    public async Task The_gridfinity_bin_prints_with_one_thin_wall_the_stacking_lips_own()
    {
        // The standard's lip is 0.7 mm across where it stands upright, under two lines of a 0.4 mm nozzle: the checks say so,
        // and say it of the lip alone, above the walls' top. Nothing else is a warning: the foot's and the lip's slopes and
        // the label tab's underside are at 45°, which prints, and the magnet holes' ceilings are short bridges.
        var s = await Worked(Examples.GridfinityBin());
        var report = PrintChecks.Run(s, Printer.Default, cancellationToken: Token);
        var warnings = report.Findings.Where(f => !f.Note).ToList();
        var thin = Assert.Single(warnings, f => f.Code == "swarf.print-thin-wall");
        Assert.True(thin.Region!.Box.Min.Z >= 21 - 1e-3, $"The thin wall is below the lip: {thin.Region.Box}");
        // What the checks couldn't read, a few rays along a face of millions, is said too, and is the only other warning.
        Assert.All(warnings.Where(f => f != thin), f => Assert.Equal("swarf.print-unchecked", f.Code));
    }

    [Theory]
    [InlineData("insert mount", null)]
    [InlineData("lidded box", "lid")]
    [InlineData("lidded box", "box")]
    public async Task The_mount_and_each_part_of_the_box_print_with_nothing_to_look_at(string sample, string? part)
    {
        var s = await Worked(sample == "insert mount" ? Examples.InsertMount() : Examples.LiddedBox());
        var report = PrintChecks.Run(s, Printer.Default, part is null ? null : Named(s.Graph, part).Id, cancellationToken: Token);
        Assert.Empty(report.Findings.Where(f => !f.Note).Select(f => $"{f.Code}: {f.Message}"));
    }

    [Theory]
    [InlineData("gridfinity bin", null, 1)]
    [InlineData("insert mount", null, 1)]
    [InlineData("lidded box", "lid", 1)]
    [InlineData("lidded box", "box", 1)]
    public async Task Each_sample_exports_to_stl_and_3mf_saying_nothing(string sample, string? part, int bodies)
    {
        var graph = sample switch
        {
            "gridfinity bin" => Examples.GridfinityBin(),
            "insert mount" => Examples.InsertMount(),
            _ => Examples.LiddedBox(),
        };
        var s = await Worked(graph);
        var node = part is null ? (NodeId?)null : Named(s.Graph, part).Id;
        foreach (var format in new[] { ShapeFormat.Stl, ShapeFormat.ThreeMf })
        {
            var file = Exports.Write(s, format, node, cancellationToken: Token);
            Assert.NotEmpty(file.Data);
            Assert.True(file.Triangles > 0, $"{sample} as {format}: no triangles");
            Assert.Equal(bodies, file.Bodies);
            Assert.Empty(file.Warnings.Select(w => $"{w.Code}: {w.Message}"));
        }
    }

    [Fact]
    public async Task The_box_with_its_lid_on_exports_as_3mf_and_an_stl_of_both_says_they_meet()
    {
        // The two parts as they go together: a 3MF writes each as an object of its own, and says nothing; an STL holds them
        // in one list of triangles, touching at the rim, which it says, as it is no sound mesh. Each part alone is above.
        var s = await Worked(Examples.LiddedBox());
        var both = Exports.Write(s, ShapeFormat.ThreeMf, cancellationToken: Token);
        Assert.Equal(2, both.Bodies);
        Assert.Empty(both.Warnings.Select(w => $"{w.Code}: {w.Message}"));
        var stl = Exports.Write(s, ShapeFormat.Stl, cancellationToken: Token);
        Assert.Equal("swarf.export-stl-bodies-meet", Assert.Single(stl.Warnings).Code);
    }

    // ----- The board mount's pockets, and the box's lid

    [Fact]
    public async Task The_board_mounts_pockets_are_its_insert_tables_and_its_countersinks_flush()
    {
        var s = await Worked(Examples.InsertMount());
        var mount = PartOf(s, "mount");
        var row = s.Graph.Row(Core.Graphs.TableKind.Inserts, "M3")!;
        Assert.Equal(4, row.Number("diameter"), 6);
        Assert.Equal(6.7, row.Number("depth"), 6);

        // Four pockets 4 mm across, from the standoffs' tops 6.7 mm down: their floors 2.3 mm above the bed.
        var pockets = mount.Faces().Where(f => f.GeomType == GeomType.Cylinder && Near(f.Center().Z, 9 - 6.7 / 2, 1e-4)).ToList();
        Assert.Equal(4, pockets.Count);
        Assert.Equal("4 mm", Reading(Measuring.Picks(mount, [Face(mount, f => f.IsSame(pockets[0]))], Mm, "mount"), "Diameter"));
        Assert.Equal("6.7 mm", Measuring.Picks(mount, [Face(mount, Flat(9, 1)), Face(mount, Flat(2.3, 1))], Mm, "mount").Readings[0].Figures[0].Text);
        // The board's holes, 58 × 49 mm apart, centre to centre.
        var corner = pockets.Single(p => p.Center().X > 0 && p.Center().Y > 0);
        var across = pockets.Single(p => p.Center().X < 0 && p.Center().Y > 0);
        Assert.Equal("58 mm", Measuring.Picks(mount, [Face(mount, f => f.IsSame(corner)), Face(mount, f => f.IsSame(across))], Mm, "mount").Readings[0].Figures[0].Text);
        // Two countersinks, cones, opening in the plate's top.
        Assert.Equal(2, mount.Faces().Count(f => f.GeomType == GeomType.Cone));
    }

    [Theory]
    [InlineData(7.2, false)]
    [InlineData(7, true)]
    public async Task The_board_mount_warns_when_a_standoff_leaves_its_insert_too_thin_a_wall(double standoff, bool warns)
    {
        // The datasheet's least wall for an M3 insert is 1.6 mm, round a 4 mm pocket: a standoff of 7.2 mm is just enough,
        // as the examples page says, and a thinner one is warned of by the Hole.
        var s = AppState.Empty with { Graph = Examples.InsertMount() };
        s = Commands.SetArgument(s, Named(s.Graph, "standoff").Id, "value", new Literal(new NumberValue(standoff, Dimension.Length)));
        var results = await new Evaluator().Evaluate(s.Graph, Token);
        var inserts = results[Named(s.Graph, "inserts").Id];
        Assert.IsType<PartValue>(inserts);
        Assert.Equal(warns, inserts.Warnings.Count > 0);
    }

    [Fact]
    public async Task The_boxs_lid_sits_on_its_rim_with_the_clearance_all_round_its_plug()
    {
        var s = await Worked(Examples.LiddedBox());

        // Check fit: the lid touches the box at the rim alone, the rim's whole area (a 60 × 40 rounded rectangle of corner
        // 5 less the mouth, 56 × 36 of corner 3), and nothing overlaps.
        var report = FitChecks.Run(s, 0.2, cancellationToken: Token);
        var pair = Assert.Single(report.Pairs);
        Assert.Equal(FitKind.Touching, pair.Kind);
        var rim = 60 * 40 - (4 - Math.PI) * 25 - (56 * 36 - (4 - Math.PI) * 9);
        Assert.Contains($"{Math.Round(rim, 1).ToString(System.Globalization.CultureInfo.InvariantCulture)} mm²", pair.Message, StringComparison.Ordinal);

        // Measure: the plug's side 0.2 mm inside the box's wall, at each end and each side.
        var box = PartOf(s, "box");
        var lid = PartOf(s, "lid_on_box");
        foreach (var (x, y) in new[] { (1.0, 0.0), (-1.0, 0.0), (0.0, 1.0), (0.0, -1.0) })
        {
            var wall = box.Faces().Single(f => f.GeomType == GeomType.Plane && f.NormalAt() is var n && Near(n.X, -x) && Near(n.Y, -y) &&
                                                  x * f.Center().X + y * f.Center().Y > 0);
            var plug = lid.Faces().Single(f => f.GeomType == GeomType.Plane && f.NormalAt() is var n && Near(n.X, x) && Near(n.Y, y) && f.Center().Z < 30);
            var gap = Math.Abs(x * (wall.Center().X - plug.Center().X) + y * (wall.Center().Y - plug.Center().Y));
            Assert.Equal(0.2, gap, 6);
        }

        // Held to the box's top, the lid follows the box when it is made taller: 50 mm, the lid's top at 53.
        var taller = Commands.SetArgument(s, Named(s.Graph, "height").Id, "value", new Literal(new NumberValue(50, Dimension.Length)));
        var moved = await Worked(taller.Graph);
        Assert.Equal(53, PartOf(moved, "lid_on_box").Shape.Bounds().Max.Z, 6);
        Assert.Equal(FitKind.Touching, Assert.Single(FitChecks.Run(moved, 0.2, cancellationToken: Token).Pairs).Kind);
    }
}
