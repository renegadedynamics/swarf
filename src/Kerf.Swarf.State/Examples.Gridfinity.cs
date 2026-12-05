using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

public static partial class Examples
{
    /// <summary>
    /// A Gridfinity bin generator (the roadmap's sample models). Gridfinity is Zack Freedman's open modular storage system
    /// (MIT licence); its figures here are the published standard's, as the community's pages give them (each cited on the
    /// guide's examples page), and no model or code of anyone's was copied. The bin is built
    /// as a maker would: its size in grid units and its options at the top, the standard's figures in a group of their own,
    /// one function, Outline, giving every rounded rectangle the bin is made of (a foot's three slopes, the walls and the
    /// stacking lip's profile are each a ruled loft through them), and two loops: one spreading the dividers, one putting a
    /// foot under each cell of the grid and cutting that cell's magnet and screw holes.
    /// </summary>
    public static Graph GridfinityBin()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Literal Plain(double x) => new(new NumberValue(x, Dimension.None));
        static Literal Yes(bool yes) => new(new BooleanValue(yes));
        static Literal Choice(string key) => new(new ChoiceValue(key));
        static Node Node(string operation, params (string, Argument)[] arguments) => Core.Graphs.Node.Create(operation, 1, arguments);
        static Node Number(string name, Argument value) => Node("value.number", ("value", value)).WithName(name);
        static Node Group(string name, params Node[] nodes) => Node(Flow.Group).WithName(name).WithBlocks(Block.Of("nodes", nodes));
        static Node List(params Node[] items) => Node(Flow.List).WithBlocks(Block.Of("items", items));
        static Node Parameter(string name, double value) =>
            Node("value.number", ("value", Plain(value)), ("kind", Choice("number"))).WithName(name) with { IsParameter = true };
        static Argument Level(string distance) =>
            new Call("plane.offset", 1, Core.Graphs.Node.Args(("plane", new Literal(PlaneValue.Named("XY")!)), ("distance", Typed(distance))));
        static Argument Vector(string x, string y, string z) => Literals.Vector(Typed(x), Typed(y), Typed(z));

        // The function: a rounded rectangle of the bin's outline (or a cell's), brought in all round by an inset, its corner
        // brought in with it, and drawn on the level given. Brought in so, every corner of every section has the same
        // centre, so a ruled loft between two of them is exactly a slope at the angle their inset and level make: 45° for
        // each of the standard's slopes.
        var rectangle = SketchNodes.Create(Starters.RoundedRectangle(41.5, 41.5, 3.75)).WithArgument("plane", Level("level")).WithName("outline");
        rectangle = rectangle.WithBlock("nodes", Schematiq.Collections.SchematiqList.Create([.. rectangle.Block("nodes")!.Nodes.Select(n => n.Name switch
        {
            "width" => n.WithArgument("value", Typed("width - 2 * inset")),
            "height" => n.WithArgument("value", Typed("depth - 2 * inset")),
            "radius" => n.WithArgument("value", Typed("corner - inset")),
            _ => n,
        })]));
        var outline = new Function("fn.outline", "Outline",
        [
            new FunctionInput("width", ValueKind.Number, Dimension.Length, Mm(41.5)),
            new FunctionInput("depth", ValueKind.Number, Dimension.Length, Mm(41.5)),
            new FunctionInput("corner", ValueKind.Number, Dimension.Length, Mm(3.75)),
            new FunctionInput("inset", ValueKind.Number, Dimension.Length, Mm(0)),
            new FunctionInput("level", ValueKind.Number, Dimension.Length, Mm(0)),
        ], [rectangle]);
        static Node Outline(string width, string depth, string inset, string level) => Node("fn.outline",
            ("width", Typed(width)), ("depth", Typed(depth)), ("corner", Typed("gridfinity.corner")), ("inset", Typed(inset)), ("level", Typed(level)));
        static Node Cell(string inset, string level) => Outline("gridfinity.cell", "gridfinity.cell", inset, level);
        static Node Bin(string inset, string level) => Outline("size.width", "size.depth", inset, level);

        // What a maker sets: the bin's size in grid units, how many dividers, and what it has.
        var unitsWide = Parameter("units_wide", 2);
        var unitsDeep = Parameter("units_deep", 1);
        var unitsHigh = Parameter("units_high", 3);
        var dividers = Parameter("dividers", 1);
        var options = Group("options",
            Node("value.boolean", ("value", Yes(true))).WithName("stacking_lip"),
            Node("value.boolean", ("value", Yes(true))).WithName("magnet_holes"),
            Node("value.boolean", ("value", Yes(false))).WithName("screw_holes"),
            Node("value.boolean", ("value", Yes(true))).WithName("label_tab"));

        // The standard's figures. A cell is 42 mm, a bin 0.5 mm less, so neighbours have room; a height unit 7 mm. The foot's
        // profile, from the bed up: 0.8 mm at 45°, 1.8 mm upright, 2.15 mm at 45°. The stacking lip's, from its top down:
        // 0.7 mm at 45°, 1.8 mm upright, 1.9 mm at 45°. Magnets 6 × 2 mm in holes 6.5 mm across and 2.4 mm deep, M3 screws in
        // holes 3 mm across and 6 mm deep, at the corners of a 26 mm square in each cell.
        var gridfinity = Group("gridfinity",
            Number("pitch", Mm(42)),
            Number("clearance", Mm(0.5)),
            Number("cell", Typed("pitch - clearance", null)),
            Number("height_unit", Mm(7)),
            Number("corner", Mm(3.75)),
            Number("foot_lower_slope", Mm(0.8)),
            Number("foot_upright", Mm(1.8)),
            Number("foot_upper_slope", Mm(2.15)),
            Number("foot_height", Typed("foot_lower_slope + foot_upright + foot_upper_slope", null)),
            Number("floor", Mm(7)),
            Number("lip_upper_slope", Mm(0.7)),
            Number("lip_upright", Mm(1.8)),
            Number("lip_lower_slope", Mm(1.9)),
            Number("magnet", Mm(6.5)),
            Number("magnet_depth", Mm(2.4)),
            Number("screw", Mm(3)),
            Number("screw_depth", Mm(6)),
            Number("hole_spacing", Mm(26)));

        // The maker's own choices, which the standard leaves open. The lip's 45° top would come to a knife edge: cut flat at
        // 3.8 mm, it is 0.6 mm across, as many published bins have it. A bin stacked above rests its feet's lower slopes on
        // the lip's lower slope, its feet 0.35 mm below the walls' top (their 2.95 mm inset less the lip's 2.6 mm): the
        // dividers and the label tab stop 1 mm below the top, clear of them.
        var design = Group("design",
            Number("wall", Mm(1.2)),
            Number("divider", Mm(1.2)),
            Number("label", Mm(12)),
            Number("below_top", Mm(1)),
            Number("lip_height", Mm(3.8)));

        var size = Group("size",
            Number("width", Typed("gridfinity.pitch * units_wide - gridfinity.clearance", null)),
            Number("depth", Typed("gridfinity.pitch * units_deep - gridfinity.clearance", null)),
            Number("top", Typed("gridfinity.height_unit * units_high", null)),
            Number("inside_width", Typed("width - 2 * design.wall", null)),
            Number("inside_depth", Typed("depth - 2 * design.wall", null)));

        // One foot: a ruled loft up its profile, from 35.6 mm square on the bed to the cell's 41.5 mm at 4.75 mm.
        var footProfile = List(
            Cell("gridfinity.foot_lower_slope + gridfinity.foot_upper_slope", "0 mm"),
            Cell("gridfinity.foot_upper_slope", "gridfinity.foot_lower_slope"),
            Cell("gridfinity.foot_upper_slope", "gridfinity.foot_lower_slope + gridfinity.foot_upright"),
            Cell("0 mm", "gridfinity.foot_height")).WithName("foot_profile");
        var foot = Node("op.loft", ("sections", Ref(footProfile)), ("ruled", Yes(true))).WithName("foot");

        // The tools for one cell's holes: four, one at each corner of the 26 mm square. Each goes as far below the bed as
        // above it, so it cuts cleanly out of the foot's underside.
        var magnet = Node("part.cylinder", ("diameter", Typed("gridfinity.magnet")), ("height", Typed("2 * gridfinity.magnet_depth")), ("align", Centred));
        var magnetAt = Node("op.move", ("shape", Ref(magnet)), ("by", Vector("gridfinity.hole_spacing / 2", "gridfinity.hole_spacing / 2", "0 mm")));
        var magnets = Node("op.pattern-circle", ("shape", Ref(magnetAt)), ("count", Plain(4)), ("result", Choice("new"))).WithName("magnets");
        var screw = Node("part.cylinder", ("diameter", Typed("gridfinity.screw")), ("height", Typed("2 * gridfinity.screw_depth")), ("align", Centred));
        var screwAt = Node("op.move", ("shape", Ref(screw)), ("by", Vector("gridfinity.hole_spacing / 2", "gridfinity.hole_spacing / 2", "0 mm")));
        var screws = Node("op.pattern-circle", ("shape", Ref(screwAt)), ("count", Plain(4)), ("result", Choice("new"))).WithName("screws");
        var holeTools = Group("hole_tools", magnet, magnetAt, magnets, screw, screwAt, screws);

        // The body, from the top of the feet to the top of its walls, 7 mm a height unit from the bed.
        var outer = Bin("0 mm", "gridfinity.foot_height").WithName("outer");
        var body = Node("op.extrude", ("profile", Ref(outer)), ("distance", Typed("size.top - gridfinity.foot_height"))).WithName("body");

        // The stacking lip: the outline carried on above the walls, for the bin above to stand in.
        var lipped = Node(Flow.If, ("condition", Typed("options.stacking_lip", null)), ("from", Ref(body))).WithName("lipped");
        var rim = Bin("0 mm", "size.top");
        var raised = Node("op.extrude", ("profile", Ref(rim)), ("distance", Typed("design.lip_height")), ("result", Choice("join")), ("target", Ref(lipped)));
        lipped = lipped.WithBlocks(Block.Of("then", rim, raised), Block.Of("else"));

        // The inside: straight walls down to the floor; with the lip, the lip's profile above them, and under it a 45° slope
        // back out to the wall, so the lip prints without support.
        var inside = Node(Flow.If, ("condition", Typed("options.stacking_lip", null)), ("from", Ref(lipped))).WithName("inside");
        inside = inside.WithBlocks(
            Block.Of("then", List(
                Bin("design.wall", "gridfinity.floor"),
                Bin("design.wall", "size.top - (gridfinity.lip_upper_slope + gridfinity.lip_lower_slope - design.wall)"),
                Bin("gridfinity.lip_upper_slope + gridfinity.lip_lower_slope", "size.top"),
                Bin("gridfinity.lip_upper_slope", "size.top + gridfinity.lip_lower_slope"),
                Bin("gridfinity.lip_upper_slope", "size.top + gridfinity.lip_lower_slope + gridfinity.lip_upright"),
                Bin("0 mm", "size.top + gridfinity.lip_lower_slope + gridfinity.lip_upright + gridfinity.lip_upper_slope"))),
            Block.Of("else", List(
                Bin("design.wall", "gridfinity.floor"),
                Bin("design.wall", "size.top + 1 mm"))));
        var hollow = Node("op.loft", ("sections", Ref(inside)), ("ruled", Yes(true)), ("result", Choice("cut")), ("target", Ref(lipped))).WithName("hollow");

        // Dividers, spread evenly across the inside, each standing on the floor to just below the top of the walls. In an If,
        // so a bin of none runs no loop, which would say its nodes didn't run.
        var divided = Node(Flow.If, ("condition", Typed("dividers > 0", null)), ("from", Ref(hollow))).WithName("divided");
        var spread = Node(Flow.Repeat, ("count", Ref(dividers)), ("from", Ref(divided))).WithName("spread");
        var x = Number("x", Typed("(pass + 1) * size.inside_width / (dividers + 1) - size.inside_width / 2", null));
        var wall = Node("part.box", ("length", Typed("design.divider")), ("width", Typed("size.inside_depth")), ("height", Typed("size.top - design.below_top - gridfinity.floor")));
        var placed = Node("op.move", ("shape", Ref(wall)), ("by", Vector("x", "0 mm", "gridfinity.floor")));
        var joined = Node("op.join", ("target", Ref(spread)), ("tool", Ref(placed)));
        spread = spread.WithBlocks(Block.Of("body", x, wall, placed, joined));
        divided = divided.WithBlocks(Block.Of("then", spread), Block.Of("else"));

        // The label tab: a shelf along the back wall, as wide as the inside, just below the top of the walls, its underside
        // at 45° so it prints without support. A wedge, turned over and round so its upright face is against the wall.
        var labelled = Node(Flow.If, ("condition", Typed("options.label_tab", null)), ("from", Ref(divided))).WithName("labelled");
        var ramp = Node("part.wedge", ("length", Typed("design.label")), ("width", Typed("size.inside_width")), ("height", Typed("design.label")), ("top", Mm(0)));
        var over = Node("op.rotate", ("shape", Ref(ramp)), ("axis", new Literal(AxisValue.Named("X")!)), ("angle", new Literal(new NumberValue(180, Dimension.Angle))));
        var round = Node("op.rotate", ("shape", Ref(over)), ("axis", new Literal(AxisValue.Named("Z")!)), ("angle", new Literal(new NumberValue(-90, Dimension.Angle))));
        var shelf = Node("op.move", ("shape", Ref(round)), ("by", Vector("0 mm", "size.inside_depth / 2 - design.label / 2", "size.top - design.below_top")));
        var tab = Node("op.join", ("target", Ref(labelled)), ("tool", Ref(shelf)));
        labelled = labelled.WithBlocks(Block.Of("then", ramp, over, round, shelf, tab), Block.Of("else"));

        // The feet: one under each cell, a pass a cell, row by row; then that cell's holes, where the options have them.
        var bin = Node(Flow.Repeat, ("count", Count("units_wide * units_deep")), ("from", Ref(labelled))).WithName("bin");
        var column = Node("value.number", ("value", Typed("pass - floor(pass / units_wide) * units_wide", null)), ("kind", Choice("number"))).WithName("column");
        var row = Node("value.number", ("value", Typed("floor(pass / units_wide)", null)), ("kind", Choice("number"))).WithName("row");
        var at = Node("value.vector",
            ("x", Typed("(column - (units_wide - 1) / 2) * gridfinity.pitch")),
            ("y", Typed("(row - (units_deep - 1) / 2) * gridfinity.pitch")),
            ("z", Mm(0))).WithName("at");
        var footAt = Node("op.move", ("shape", Ref(foot)), ("by", Ref(at)));
        var standing = Node("op.join", ("target", Ref(bin)), ("tool", Ref(footAt)));
        var magnetHoles = Node(Flow.If, ("condition", Typed("options.magnet_holes", null)), ("from", Ref(standing))).WithName("magnet_cut");
        var magnetsAt = Node("op.move", ("shape", Of(holeTools, "magnets")), ("by", Ref(at)));
        magnetHoles = magnetHoles.WithBlocks(Block.Of("then", magnetsAt, Node("op.cut", ("target", Ref(magnetHoles)), ("tool", Ref(magnetsAt)))), Block.Of("else"));
        var screwHoles = Node(Flow.If, ("condition", Typed("options.screw_holes", null)), ("from", Ref(magnetHoles))).WithName("screw_cut");
        var screwsAt = Node("op.move", ("shape", Of(holeTools, "screws")), ("by", Ref(at)));
        screwHoles = screwHoles.WithBlocks(Block.Of("then", screwsAt, Node("op.cut", ("target", Ref(screwHoles)), ("tool", Ref(screwsAt)))), Block.Of("else"));
        bin = bin.WithBlocks(Block.Of("body", column, row, at, footAt, standing, magnetHoles, screwHoles));

        return Read(Graph.Of(unitsWide, unitsDeep, unitsHigh, dividers, options, gridfinity, design, size, footProfile, foot, holeTools,
            outer, body, lipped, inside, hollow, divided, labelled, bin) with { Functions = [outline] });
    }

    // A named node's result inside a group: group.name.
    private static Argument Of(Node owner, string name) =>
        new PathReference(new NodeReference(owner.Id), Schematiq.Collections.SchematiqList.Create<PathStep>(new NameStep(name)));
}
