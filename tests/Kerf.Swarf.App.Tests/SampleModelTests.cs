using Kerf.Geometry;
using Kerf.Measurement;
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
using Dimension = Kerf.Swarf.Core.Values.Dimension;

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
            // A note is said quietly and asks nothing of the maker (C24), so "nothing to fix" allows one.
            var warnings = value.Warnings.Where(w => !w.Note).ToList();
            Assert.True(warnings.Count == 0, $"node {id.Value}: {string.Join(" ", warnings)}");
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

    // How far the Gridfinity bin's dividers and label shelf stand below its walls' top: at the foot of the 45° slope under
    // the stacking lip, the lip's 0.7 and 1.9 mm less the 1.2 mm wall (more than design.below_top's 1 mm).
    private const double ShelfBelowTop = 1.4;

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
        f => f.GeometryKind == GeometryKind.Plane && f.NormalAt() is var n && Near(n.Z, facing) && Near(f.Center().Z, z);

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
        Func<Face, bool> Side(double x, double y) => f => f.GeometryKind == GeometryKind.Plane && f.NormalAt() is var n && Near(n.X, x) && Near(n.Y, y);
        Assert.Equal("83.5 mm", Apart(Side(1, 0), Side(-1, 0)));
        Assert.Equal("41.5 mm", Apart(Side(0, 1), Side(0, -1)));

        // Heights from the bed: the floor at 7 mm; the walls' top 7 mm a height unit, 21 mm for 3, where the lip's profile
        // starts, at the edge round its narrowest; the lip's flat top 3.8 mm above that, its 4.4 mm profile cut flat; the
        // label tab 1.4 mm below the walls' top, at the foot of the slope under the lip.
        var bed = Flat(0, -1);
        Assert.Equal("7 mm", Apart(bed, Flat(7, 1)));
        var narrowest = Measuring.Picks(bin, [Face(bin, bed), Edge(bin, e => e.GeometryKind == GeometryKind.Line && Near(e.Center().Z, 21) && Near(e.Center().X, 0) &&
                                                                         Near(Math.Abs(e.Center().Y), 41.5 / 2 - 2.6))], Mm, "bin");
        Assert.Equal("21 mm", narrowest.Readings[0].Figures[0].Text);
        Assert.Equal("24.8 mm", Apart(bed, Flat(24.8, 1)));
        Assert.Equal("19.6 mm", Apart(bed, Flat(19.6, 1)));

        // The foot on the bed: 35.6 mm square with corners of 0.8 mm (41.5 less twice its two slopes, 0.8 and 2.15), so its
        // straight sides are 34 mm.
        var footSide = Measuring.Picks(bin, [Edge(bin, e => e.GeometryKind == GeometryKind.Line && Near(e.Center().Z, 0) && Near(e.Length, 34, 1e-4))], Mm, "bin");
        Assert.Equal("34 mm", Reading(footSide, "Length"));
        var footCorner = Measuring.Picks(bin, [Edge(bin, e => e.GeometryKind == GeometryKind.Circle && Near(e.Center().Z, 0) && Near(e.Length, 0.8 * Math.PI / 2))], Mm, "bin");
        Assert.Equal("0.8 mm", Reading(footCorner, "Radius"));

        // The magnet holes: 6.5 mm across, 2.4 mm deep, at the corners of a 26 mm square in each cell (the right-hand cell's
        // centre is at x = 21). A hole's round side may be two faces, each half of it: one is picked, as a click would.
        Face Magnet(double x, double y) => bin.Faces().First(f => f.GeometryKind == GeometryKind.Cylinder && f.Center().Z < 2.5 &&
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
        var box = foot.Shape.Bounds().Value;
        Assert.Equal(4.75, box.Maximum.Z - box.Minimum.Z, 6);
    }

    [Fact]
    public async Task Two_gridfinity_bins_stack_the_upper_ones_feet_resting_on_the_lower_ones_lip()
    {
        // The bin above stands in the lip of the one below, the lower slope of each foot flat on the lip's lower slope, both
        // 45°: so its feet come 0.35 mm below the walls' top (the foot's 2.95 mm inset at the bed less the lip's narrowest,
        // 2.6), clear of the dividers and the label tab 1.4 mm below it, and nothing is shared.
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
        var bin = PartOf(worked, "bin").Shape.Bounds().Value;
        // Across, 42 mm a unit less 0.5; up, 7 mm a unit and the lip's 3.8 where there is one.
        var wide = parameter == "units_wide" ? value : 2;
        var deep = parameter == "units_deep" ? value : 1;
        var high = parameter == "units_high" ? value : 3;
        Assert.Equal(42 * wide - 0.5, bin.Maximum.X - bin.Minimum.X, 5);
        Assert.Equal(42 * deep - 0.5, bin.Maximum.Y - bin.Minimum.Y, 5);
        Assert.Equal(7 * high + (option == "stacking_lip" ? 0 : 3.8), bin.Maximum.Z - bin.Minimum.Z, 5);
    }

    [Fact]
    public async Task A_gridfinity_bin_1_unit_high_has_no_inside_and_says_so()
    {
        // The floor is 7 mm up, a whole unit, level with the walls' top: the inside's loft has sections on one plane, and is
        // refused, loudly. Kerf 0.12 says a section lies edge on to it (modeling.loft-section-edge-on); 0.11 said it folded
        // back on itself (construction.loft-folds).
        var s = AppState.Empty with { Graph = Examples.GridfinityBin() };
        s = Commands.SetArgument(s, Named(s.Graph, "units_high").Id, "value", new Literal(new NumberValue(1, Dimension.None)));
        var results = await new Evaluator().Evaluate(s.Graph, Token);
        Assert.Equal("modeling.loft-section-edge-on", Assert.IsType<ErrorValue>(results[Named(s.Graph, "space").Id]).Code);
        Assert.IsType<ErrorValue>(results[s.Graph.Nodes[^1].Id]);
    }

    private static Graph Set(Graph graph, params (string Name, double Value, Dimension Unit)[] values)
    {
        var s = AppState.Empty with { Graph = graph };
        foreach (var (name, value, unit) in values)
        {
            s = Commands.SetArgument(s, Named(s.Graph, name, "value.number").Id, "value", new Literal(new NumberValue(value, unit)));
        }

        return s.Graph;
    }

    [Theory]
    [InlineData(1.5, 2)]
    [InlineData(0.5, 2)]
    [InlineData(2.5, 2)]
    [InlineData(1.5, 1)]
    [InlineData(2, 1.5)]
    [InlineData(4, 0.5)]
    public async Task A_gridfinity_bin_of_part_of_a_unit_either_way_is_refused(double wide, double deep)
    {
        // The feet are a loop of rows, each a loop of the row's cells, so each count is taken as a whole number of passes by
        // its own loop: half a unit either way is refused with the loop's code, even where the two multiply to a whole
        // number (1.5 × 2, 4 × 0.5), which a single loop of every cell would have taken, giving feet out past the walls.
        var graph = Set(Examples.GridfinityBin(), ("units_wide", wide, Dimension.None), ("units_deep", deep, Dimension.None));
        var results = await new Evaluator().Evaluate(graph, Token);
        Assert.IsType<ErrorValue>(results[graph.Nodes[^1].Id]);
        var refused = Assert.IsType<ErrorValue>(results[Named(graph, Math.Abs(deep - Math.Round(deep)) > 1e-9 ? "bin" : "cells").Id]);
        Assert.Equal("swarf.bad-count", refused.Code);
        Assert.Contains(Math.Abs(deep - Math.Round(deep)) > 1e-9 ? deep.ToString(System.Globalization.CultureInfo.InvariantCulture) : wide.ToString(System.Globalization.CultureInfo.InvariantCulture), refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 2)]
    [InlineData(1, 3)]
    public async Task A_gridfinity_bin_of_whole_units_has_a_foot_under_each_cell(int wide, int deep)
    {
        var graph = Set(Examples.GridfinityBin(), ("units_wide", wide, Dimension.None), ("units_deep", deep, Dimension.None));
        var bin = PartOf(await Worked(graph), "bin");
        var box = bin.Shape.Bounds().Value;
        Assert.Equal(42 * wide - 0.5, box.Maximum.X - box.Minimum.X, 5);
        Assert.Equal(42 * deep - 0.5, box.Maximum.Y - box.Minimum.Y, 5);
        // Each foot's 34 mm straight sides on the bed, four a foot.
        Assert.Equal(4 * wide * deep, bin.Edges().Count(e => e.GeometryKind == GeometryKind.Line && Near(e.Center().Z, 0) && Near(e.Length, 34, 1e-4)));
    }

    [Theory]
    [InlineData(1.5, 12)]
    [InlineData(1.5, 30)]
    [InlineData(1.5, 45)]
    [InlineData(2, 12)]
    [InlineData(2, 30)]
    [InlineData(2, 45)]
    [InlineData(3, 12)]
    [InlineData(3, 30)]
    [InlineData(3, 45)]
    [InlineData(6, 12)]
    [InlineData(6, 30)]
    [InlineData(6, 45)]
    public async Task The_gridfinity_bins_label_tab_stays_inside_it_at_any_height_and_depth(double high, double label)
    {
        // The label shelf is as deep as asked where the bin has the room, never below the floor nor past the inside, and is
        // cut to the space inside the walls: so at every height and label depth the bin stands on the bed at z = 0, nothing
        // is under its floor but its feet (what's below the floor is the same with the label and dividers as without), and
        // nothing comes out through a wall or a corner (nothing outside the bin's outline carried straight up). One unit
        // deep, where a deep label has the least room.
        var graph = Set(Examples.GridfinityBin(), ("units_high", high, Dimension.None), ("label", label, Dimension.Length));
        var (lowest, outside, under) = await Reach(graph);
        var (_, _, bareUnder) = await Reach(Set(graph, ("dividers", 0, Dimension.None)), labelTab: false);
        Assert.Equal(0, lowest, 6);
        Assert.Equal(0, outside, 6);
        Assert.Equal(bareUnder, under, 4);

        // The shelf: as deep as asked, or the room from its top (1 mm below the walls' top) down to the 7 mm floor, or the
        // inside's 39.1 mm depth, whichever is least.
        var results = await new Evaluator().Evaluate(graph, Token);
        var depth = Assert.IsType<NumberValue>(Assert.IsType<GroupValue>(results[Named(graph, "size").Id]).Named["label_depth"]).Number;
        Assert.Equal(Math.Min(label, Math.Min(7 * high - ShelfBelowTop - 7, 41.5 - 2.4)), depth, 9);
    }

    // What a bin has where it shouldn't, each by nodes added after it: its lowest point; the volume of it outside its own
    // outline carried straight up from below the bed (through a wall, or a corner); and the volume of it below the 7 mm
    // floor, between and beside the feet as well as the feet.
    private static async Task<(double Lowest, double Outside, double Under)> Reach(Graph graph, bool labelTab = true)
    {
        if (!labelTab)
        {
            var s = AppState.Empty with { Graph = graph };
            graph = Commands.SetArgument(s, Named(graph, "label_tab", "value.boolean").Id, "value", new Literal(new BooleanValue(false))).Graph;
        }

        static Literal Length(double x) => new(new NumberValue(x, Dimension.Length));
        Argument Of(string group, string name) => new PathReference(new NodeReference(Named(graph, group).Id), Schematiq.Collections.SchematiqList.Create<PathStep>(new NameStep(name)));
        var bin = graph.Nodes[^1];
        var outline = Node.Create("fn.outline", 1, ("width", Of("size", "width")), ("depth", Of("size", "depth")), ("corner", Of("gridfinity", "corner")),
            ("inset", Length(0)), ("level", Length(-1)));
        var envelope = Node.Create("op.extrude", 1, ("profile", new NodeReference(outline.Id)), ("distance", Length(200)));
        var everywhere = Node.Create("part.box", 1, ("length", Length(1000)), ("width", Length(1000)), ("height", Length(300)), ("align", new Literal(new ChoiceValue(BuiltIn.Centre))));
        var beyond = Node.Create("op.cut", 1, ("target", new NodeReference(everywhere.Id)), ("tool", new NodeReference(envelope.Id)));
        var outside = Node.Create("op.intersect", 1, ("target", new NodeReference(bin.Id)), ("tool", new NodeReference(beyond.Id)));
        var low = Node.Create("part.box", 1, ("length", Length(1000)), ("width", Length(1000)), ("height", Length(107)));
        var lowAt = Node.Create("op.move", 1, ("shape", new NodeReference(low.Id)), ("by", Literals.Vector(-500, -500, -100)));
        var under = Node.Create("op.intersect", 1, ("target", new NodeReference(bin.Id)), ("tool", new NodeReference(lowAt.Id)));
        var whole = graph.Append(outline).Append(envelope).Append(everywhere).Append(beyond).Append(outside).Append(low).Append(lowAt).Append(under);
        var results = await new Evaluator().Evaluate(whole, Token);
        foreach (var id in graph.Nodes.Select(n => n.Id))
        {
            Assert.False(results[id] is ErrorValue { Code: not "swarf.not-taken" }, $"node {id.Value}: {results[id].Summary}");
            Assert.True(results[id].Warnings.Count == 0, $"node {id.Value}: {string.Join(" ", results[id].Warnings)}");
        }

        // An intersection with nothing in common is refused as empty: nothing there.
        double Volume(Node node) => results[node.Id] switch
        {
            PartValue p => p.Part.Volume,
            ErrorValue { Code: "swarf.empty-intersection" } => 0,
            var other => throw new InvalidOperationException($"{node.Operation}: {other.Summary}"),
        };
        var lowest = Assert.IsType<PartValue>(results[bin.Id]).Part.Shape.Bounds().Value.Minimum.Z;
        return (lowest, Volume(outside), Volume(under));
    }

    [Theory]
    [InlineData(-1, "swarf.wrong-argument")]
    [InlineData(-2, "swarf.wrong-argument")]
    [InlineData(1.5, "swarf.bad-count")]
    public async Task A_gridfinity_bin_of_a_negative_or_part_divider_count_is_refused(double dividers, string code)
    {
        // Only 0 dividers passes the loop by: any other count reaches it, and it takes a whole number, 0 or more, alone.
        var graph = Set(Examples.GridfinityBin(), ("dividers", dividers, Dimension.None));
        var results = await new Evaluator().Evaluate(graph, Token);
        Assert.Equal(code, Assert.IsType<ErrorValue>(results[Named(graph, "spread").Id]).Code);
        Assert.IsType<ErrorValue>(results[graph.Nodes[^1].Id]);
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
        var thin = Assert.Single(report.Warnings);
        Assert.Equal("swarf.print-thin-wall", thin.Code);
        Assert.True(thin.Region!.Box.Min.Z >= 21 - 1e-3, $"The thin wall is below the lip: {thin.Region.Box}");

        // What the checks couldn't read isn't a finding but a line of its own beside them (said as swarf.print-unchecked):
        // here a few dozen of the walls' 159,000 points, whose rays left along a face. At most that one line, and held to a
        // thousandth of the points measured, so a change that leaves much of the bin unread fails here.
        Assert.True(report.Unchecked.Count <= 1, string.Join(" ", report.Unchecked));
        foreach (var line in report.Unchecked)
        {
            var said = System.Text.RegularExpressions.Regex.Match(line, @"^([0-9,]+) of ([0-9,]+) points measured for walls couldn't be read");
            Assert.True(said.Success, line);
            static long Count(string text) => long.Parse(text, System.Globalization.NumberStyles.AllowThousands, System.Globalization.CultureInfo.InvariantCulture);
            Assert.True(Count(said.Groups[1].Value) * 1000 <= Count(said.Groups[2].Value), line);
        }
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
        var pockets = mount.Faces().Where(f => f.GeometryKind == GeometryKind.Cylinder && Near(f.Center().Z, 9 - 6.7 / 2, 1e-4)).ToList();
        Assert.Equal(4, pockets.Count);
        Assert.Equal("4 mm", Reading(Measuring.Picks(mount, [Face(mount, f => f.IsSame(pockets[0]))], Mm, "mount"), "Diameter"));
        Assert.Equal("6.7 mm", Measuring.Picks(mount, [Face(mount, Flat(9, 1)), Face(mount, Flat(2.3, 1))], Mm, "mount").Readings[0].Figures[0].Text);
        // The board's holes, 58 × 49 mm apart, centre to centre.
        var corner = pockets.Single(p => p.Center().X > 0 && p.Center().Y > 0);
        var across = pockets.Single(p => p.Center().X < 0 && p.Center().Y > 0);
        Assert.Equal("58 mm", Measuring.Picks(mount, [Face(mount, f => f.IsSame(corner)), Face(mount, f => f.IsSame(across))], Mm, "mount").Readings[0].Figures[0].Text);
        // Two countersinks, cones, opening in the plate's top.
        Assert.Equal(2, mount.Faces().Count(f => f.GeometryKind == GeometryKind.Cone));
    }

    [Fact]
    public async Task The_board_mounts_hole_spacing_is_its_inputs_so_another_board_is_a_change_there()
    {
        // A different board: its holes 50 × 40 mm apart, and the plate's screws 60 mm apart. The standoffs, their pockets and
        // the countersinks move with the inputs, each sketch held by its spacing, centred on the plate.
        var graph = Set(Examples.InsertMount(), ("hole_spacing_x", 50, Dimension.Length), ("hole_spacing_y", 40, Dimension.Length),
            ("screw_spacing", 60, Dimension.Length));
        var mount = PartOf(await Worked(graph), "mount");
        string Apart(Face a, Face b) => Measuring.Picks(mount, [Face(mount, f => f.IsSame(a)), Face(mount, f => f.IsSame(b))], Mm, "mount").Readings[0].Figures[0].Text;

        // The pockets, centre to centre, across and along; and the standoffs round them, the same.
        foreach (var height in new[] { 9 - 6.7 / 2, 3 + 6 / 2.0 })
        {
            var round = mount.Faces().Where(f => f.GeometryKind == GeometryKind.Cylinder && Near(f.Center().Z, height, 1e-4)).ToList();
            Assert.Equal(4, round.Count);
            var corner = round.Single(p => p.Center().X > 0 && p.Center().Y > 0);
            Assert.Equal("50 mm", Apart(corner, round.Single(p => p.Center().X < 0 && p.Center().Y > 0)));
            Assert.Equal("40 mm", Apart(corner, round.Single(p => p.Center().X > 0 && p.Center().Y < 0)));
        }

        // The two countersinks, each a cone round its hole's axis, 60 mm apart across the plate's middle: the middles of their
        // boxes at (±30, 0).
        var countersinks = mount.Faces().Where(f => f.GeometryKind == GeometryKind.Cone).Select(f => f.Bounds().Value).OrderBy(b => b.Minimum.X).ToList();
        Assert.Equal(2, countersinks.Count);
        Assert.Equal(-30, (countersinks[0].Minimum.X + countersinks[0].Maximum.X) / 2, 6);
        Assert.Equal(30, (countersinks[1].Minimum.X + countersinks[1].Maximum.X) / 2, 6);
        Assert.All(countersinks, b => Assert.Equal(0, (b.Minimum.Y + b.Maximum.Y) / 2, 6));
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
            var wall = box.Faces().Single(f => f.GeometryKind == GeometryKind.Plane && f.NormalAt() is var n && Near(n.X, -x) && Near(n.Y, -y) &&
                                                  x * f.Center().X + y * f.Center().Y > 0);
            var plug = lid.Faces().Single(f => f.GeometryKind == GeometryKind.Plane && f.NormalAt() is var n && Near(n.X, x) && Near(n.Y, y) && f.Center().Z < 30);
            var gap = Math.Abs(x * (wall.Center().X - plug.Center().X) + y * (wall.Center().Y - plug.Center().Y));
            Assert.Equal(0.2, gap, 6);
        }

        // Held to the box's top, the lid follows the box when it is made taller: 50 mm, the lid's top at 53.
        // Through the app's own store: an edit is followed from what the graph before it was worked out as (C14), which is the store's to know.
        var store = new AppStore(run => run());
        store.Dispatch(_ => Commands.Opened(Examples.LiddedBox(), "box.swarf"));
        await FrameSweepTests.Settled(store);
        store.Dispatch(o => Commands.SetArgument(o, Named(o.Graph, "height").Id, "value", new Literal(new NumberValue(50, Dimension.Length))));
        await FrameSweepTests.Settled(store);
        var moved = await Worked(store.State.Graph);
        Assert.Equal(53, PartOf(moved, "lid_on_box").Shape.Bounds().Value.Maximum.Z, 6);
        Assert.Equal(FitKind.Touching, Assert.Single(FitChecks.Run(moved, 0.2, cancellationToken: Token).Pairs).Kind);
    }
}
