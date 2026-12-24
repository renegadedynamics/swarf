using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

public static partial class Examples
{
    /// <summary>
    /// A mount for a circuit board (the roadmap's sample models): a plate with four standoffs, each with a pocket for an
    /// M3 brass heat-set insert, the board's screws going into them, and two countersunk holes to screw the plate down. The
    /// holes are Swarf's Hole, sized from the document's own tables (CNC Kitchen's inserts, ISO 10642's countersinks), so
    /// it warns where a pocket would be too shallow or its wall too thin.
    /// </summary>
    public static Graph InsertMount()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Literal Choice(string key) => new(new ChoiceValue(key));
        static Node Node(string operation, params (string, Argument)[] arguments) => Core.Graphs.Node.Create(operation, 1, arguments);
        static Node Number(string name, Argument value) => Node("value.number", ("value", value)).WithName(name);
        static Argument Level(string distance) =>
            new Call("plane.offset", 1, Core.Graphs.Node.Args(("plane", new Literal(PlaneValue.Named("XY")!)), ("distance", Typed(distance))));

        var inputs = Node(Flow.Group).WithName("inputs").WithBlocks(Block.Of("nodes",
            Number("length", Mm(80)), Number("width", Mm(64)), Number("thickness", Mm(3)), Number("corner", Mm(4)),
            Number("standoff", Mm(8)), Number("standoff_height", Mm(6)),
            Number("hole_spacing_x", Mm(58)), Number("hole_spacing_y", Mm(49)), Number("screw_spacing", Mm(68))));
        var plate = Node("part.box", ("length", Typed("inputs.length")), ("width", Typed("inputs.width")), ("height", Typed("inputs.thickness"))).WithName("plate");
        var corners = Node("op.fillet", ("edges", Edges(plate, Upright)), ("radius", Typed("inputs.corner")));
        // The standoffs drawn on the plate's top face, at the board's holes (58 × 49 mm apart, a common small board's, the
        // inputs' hole_spacing_x and hole_spacing_y), centred on the plate, and joined to it in the same node. Each sketch
        // is held by its sizes, not by fixed points, so a different board is a change to the inputs.
        var top = Node(BuiltIn.SelectFaces, ("select", Selectors.Make(Selects.Faces, Selectors.Top, Ref(corners))));
        var circles = SketchNodes.Create("""
            point centre (0, 0) construction
            coincident centre origin
            circle a (29, 24.5) 4
            circle b (-29, 24.5) 4
            circle c (-29, -24.5) 4
            circle d (29, -24.5) 4
            horizontal a.center b.center
            horizontal c.center d.center
            vertical a.center d.center
            vertical b.center c.center
            symmetric a.center c.center about centre
            across: hdistance b.center a.center = 58 mm
            along: vdistance d.center a.center = 49 mm
            equal a b
            equal a c
            equal a d
            diameter a = 8 mm
            """).WithArgument("plane", Ref(top)).WithName("standoffs");
        circles = Spaced(circles, "inputs.hole_spacing_x", "inputs.hole_spacing_y", "inputs.standoff");
        var raised = Node("op.extrude", ("profile", Ref(circles)), ("distance", Typed("inputs.standoff_height")), ("result", Choice("join")),
                          ("target", Ref(corners))).WithName("raised");
        // A point on each standoff's top, where each insert goes in. The pocket is CNC Kitchen's for an M3 insert, 4 mm
        // across, as deep as the table's blind depth (the insert's 5.7 mm and a millimetre for the plastic it pushes down).
        var points = SketchNodes.Create("""
            point centre (0, 0) construction
            coincident centre origin
            point a (29, 24.5)
            point b (-29, 24.5)
            point c (-29, -24.5)
            point d (29, -24.5)
            horizontal a b
            horizontal c d
            vertical a d
            vertical b c
            symmetric a c about centre
            across: hdistance b a = 58 mm
            along: vdistance d a = 49 mm
            """).WithArgument("plane", Level("inputs.thickness + inputs.standoff_height")).WithName("insert_points");
        points = Spaced(points, "inputs.hole_spacing_x", "inputs.hole_spacing_y", null);
        var inserts = Node("op.hole", ("at", Ref(points)), ("target", Ref(raised)), ("kind", Choice("insert")), ("insert", Choice("M3")),
                           ("extent", Choice("to-depth")), ("depth", Mm(6.7))).WithName("inserts");
        // Two countersunk holes for M3 screws, to screw the plate to whatever it goes on, their heads flush with its top,
        // screw_spacing apart across the plate's middle.
        var screwPoints = SketchNodes.Create("""
            point centre (0, 0) construction
            coincident centre origin
            point a (34, 0)
            point b (-34, 0)
            horizontal a b
            symmetric a b about centre
            across: hdistance b a = 68 mm
            """).WithArgument("plane", Level("inputs.thickness")).WithName("screw_points");
        screwPoints = Spaced(screwPoints, "inputs.screw_spacing", null, null);
        var mount = Node("op.hole", ("at", Ref(screwPoints)), ("target", Ref(inserts)), ("kind", Choice("countersunk")), ("size", Choice("M3"))).WithName("mount");

        var graph = Read(Graph.Of(inputs, plate, corners, top, circles, raised, points, inserts, screwPoints, mount));
        return Made(nameof(InsertMount), Rows.CopiedIn(Graph.Empty, graph, Core.Graphs.TableLibrary.Swarf, Registry.Default));
    }

    // A sketch's spacing dimensions (across, along) and its circles' diameter, each set to an expression as typed.
    private static Node Spaced(Node sketch, string across, string? along, string? diameter) =>
        sketch.WithBlock("nodes", Schematiq.Collections.SchematiqList.Create([.. sketch.Block("nodes")!.Nodes.Select(n => n.Name switch
        {
            "across" => n.WithArgument("value", Typed(across)),
            "along" when along is not null => n.WithArgument("value", Typed(along)),
            _ when n.Operation == "dimension.diameter" && diameter is not null => n.WithArgument("value", Typed(diameter)),
            _ => n,
        })]));

    /// <summary>
    /// A box with a lid that fits (the roadmap's sample models): a box shelled to its walls, and a lid whose plug goes
    /// inside the box's mouth with a clearance all round, a figure in the inputs. The lid is drawn the way up it prints,
    /// then put on the box with Place against, and the two are a List, so Check fit can say they touch at the rim and
    /// nowhere overlap; Measure gives the clearance between the plug and the walls.
    /// </summary>
    public static Graph LiddedBox()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Node Node(string operation, params (string, Argument)[] arguments) => Core.Graphs.Node.Create(operation, 1, arguments);
        static Node Number(string name, Argument value) => Node("value.number", ("value", value)).WithName(name);

        var inputs = Node(Flow.Group).WithName("inputs").WithBlocks(Block.Of("nodes",
            Number("length", Mm(60)), Number("width", Mm(40)), Number("height", Mm(30)), Number("wall", Mm(2)), Number("corner", Mm(5)),
            Number("lid_thickness", Mm(3)), Number("plug_depth", Mm(4)), Number("clearance", Mm(0.2))));
        // The plug fills the box's mouth less the clearance all round; its corners are the mouth's, brought in as far.
        var derived = Node(Flow.Group).WithName("derived").WithBlocks(Block.Of("nodes",
            Number("plug_length", Typed("inputs.length - 2 * (inputs.wall + inputs.clearance)", null)),
            Number("plug_width", Typed("inputs.width - 2 * (inputs.wall + inputs.clearance)", null)),
            Number("plug_corner", Typed("inputs.corner - inputs.wall - inputs.clearance", null))));

        // The lid, the way up it prints: its panel flat on the bed, the plug standing on it.
        var panel = Node("part.box", ("length", Typed("inputs.length")), ("width", Typed("inputs.width")), ("height", Typed("inputs.lid_thickness"))).WithName("panel");
        var panelCorners = Node("op.fillet", ("edges", Edges(panel, Upright)), ("radius", Typed("inputs.corner")));
        var plug = Node("part.box", ("length", Typed("derived.plug_length")), ("width", Typed("derived.plug_width")), ("height", Typed("inputs.plug_depth"))).WithName("plug");
        var plugCorners = Node("op.fillet", ("edges", Edges(plug, Upright)), ("radius", Typed("derived.plug_corner")));
        var onPanel = Node("op.move", ("shape", Ref(plugCorners)), ("by", Literals.Vector(Mm(0), Mm(0), Typed("inputs.lid_thickness"))));
        var joined = Node("op.join", ("target", Ref(panelCorners)), ("tool", Ref(onPanel)));
        var lid = Node(Flow.Group).WithName("lid").WithBlocks(Block.Of("nodes", panel, panelCorners, plug, plugCorners, onPanel, joined));

        // The box, and the lid put on it by its rim, the flat face round the plug, against the box's top: turned over and
        // centred, it stays there when the box changes.
        var block = Node("part.box", ("length", Typed("inputs.length")), ("width", Typed("inputs.width")), ("height", Typed("inputs.height"))).WithName("block");
        var blockCorners = Node("op.fillet", ("edges", Edges(block, Upright)), ("radius", Typed("inputs.corner")));
        var shell = Node("op.shell", ("openings", Selectors.Make(Selects.Faces, Selectors.Top, Ref(blockCorners))), ("thickness", Typed("inputs.wall"))).WithName("box_shell");
        var box = Node(Flow.Group).WithName("box").WithBlocks(Block.Of("nodes", block, blockCorners, shell));
        var rim = Selectors.Make(Selects.Faces, SelectorSteps.Parse(".ParallelTo(Axis.Z).GroupBy(Axis.Z)[1]"), Ref(lid));
        var closed = Node("op.place-against", ("face", rim), ("against", Selectors.Make(Selects.Faces, Selectors.Top, Ref(box)))).WithName("lid_on_box");
        var assembled = Node(Flow.List).WithName("assembled").WithBlocks(Block.Of("items", box, closed));

        return Made(nameof(LiddedBox), Read(Graph.Of(inputs, derived, lid, assembled)));
    }

    /// <summary>
    /// A box, its lid and two hinge pins put together as an Assembly by joints (docs/assemblies.md): the box grounded; the lid drawn with its hinge's
    /// axis on X, and held to the box by the holes through both, so the inputs' lid_angle opens it; and one pin placed twice, fixed in the box's holes.
    /// The hinges' halves are 0.3 mm apart and the pins loose in them, so Check fit finds nothing that overlaps, open or shut.
    /// </summary>
    public static Graph HingedBox()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Node Node(string operation, params (string, Argument)[] arguments) => Core.Graphs.Node.Create(operation, 1, arguments);
        static Node Number(string name, Argument value) => Node("value.number", ("value", value)).WithName(name);
        static Literal Along(string axis) => new(AxisValue.Named(axis)!);
        static Literal Deg(double x) => new(new NumberValue(x, Dimension.Angle));
        static Call At(string x, string y, string z) => Literals.Vector(Typed(x), Typed(y), Typed(z));

        var inputs = Node(Flow.Group).WithName("inputs").WithBlocks(Block.Of("nodes",
            Number("length", Mm(60)), Number("width", Mm(40)), Number("height", Mm(25)), Number("wall", Mm(2)), Number("lid_thickness", Mm(3)),
            Number("lid_angle", Deg(110)).WithArgument("kind", new Literal(new ChoiceValue("angle"))), Number("knuckle", Mm(6)), Number("knuckle_length", Mm(8)), Number("pin", Mm(3)), Number("clearance", Mm(0.3))));
        // The hinge's axis, behind the box's back wall at the height of its rim; and where the hinge begins along it, from the middle.
        var derived = Node(Flow.Group).WithName("derived").WithBlocks(Block.Of("nodes",
            Number("hinge_y", Typed("inputs.width / 2 + inputs.knuckle / 2 + inputs.clearance", null)),
            Number("hinge_x", Typed("inputs.length / 2 - 2.5 * inputs.knuckle_length", null)),
            Number("half", Typed("inputs.knuckle_length - inputs.clearance / 2", null)),
            Number("arm", Typed("inputs.knuckle / 2 + inputs.clearance + 1 mm", null)),
            Number("hole", Typed("inputs.pin + 0.4 mm", null))));

        // Half a hinge, on X: a knuckle round the axis, and the arm that joins it to the box or the lid, reaching 1 mm into it.
        Node[] Half(string x, string y, string z, string armY, string armZ)
        {
            var knuckle = Node("part.cylinder", ("diameter", Typed("inputs.knuckle")), ("height", Typed("derived.half")));
            var turned = Node("op.rotate", ("shape", Ref(knuckle)), ("axis", Along("Y")), ("angle", Deg(90)));
            var placed = Node("op.move", ("shape", Ref(turned)), ("by", At(x, y, z))).WithName("knuckle");
            var arm = Node("part.box", ("length", Typed("derived.half")), ("width", Typed("derived.arm")), ("height", Typed("inputs.lid_thickness")));
            var armPlaced = Node("op.move", ("shape", Ref(arm)), ("by", At($"{x} + derived.half / 2", armY, armZ))).WithName("arm");
            return [knuckle, turned, placed, arm, armPlaced, Node("op.join", ("target", Ref(placed)), ("tool", Ref(armPlaced))).WithName("hinge")];
        }

        // The hinge on both sides, joined to a body, and the pins' hole through it.
        Node[] Hinged(Node body, Node hinge, string y, string z)
        {
            var other = Node("op.mirror", ("shape", Ref(hinge)), ("plane", new Literal(PlaneValue.Named("YZ")!))).WithName("other_hinge");
            var one = Node("op.join", ("target", Ref(body)), ("tool", Ref(hinge)));
            var both = Node("op.join", ("target", Ref(one)), ("tool", Ref(other))).WithName("hinged");
            var drill = Node("part.cylinder", ("diameter", Typed("derived.hole")), ("height", Typed("inputs.length")));
            var turned = Node("op.rotate", ("shape", Ref(drill)), ("axis", Along("Y")), ("angle", Deg(90)));
            var through = Node("op.move", ("shape", Ref(turned)), ("by", At("-inputs.length / 2", y, z))).WithName("pin_hole");
            return [other, one, both, drill, turned, through, Node("op.cut", ("target", Ref(both)), ("tool", Ref(through)))];
        }

        var block = Node("part.box", ("length", Typed("inputs.length")), ("width", Typed("inputs.width")), ("height", Typed("inputs.height"))).WithName("block");
        var shell = Node("op.shell", ("openings", Selectors.Make(Selects.Faces, Selectors.Top, Ref(block))), ("thickness", Typed("inputs.wall"))).WithName("shell");
        var half = Half("derived.hinge_x + inputs.knuckle_length + inputs.clearance / 2", "derived.hinge_y", "inputs.height", "derived.hinge_y - derived.arm / 2", "inputs.height - inputs.lid_thickness");
        var tray = Node(Flow.Group).WithName("tray").WithBlocks(Block.Of("nodes", [block, shell, .. half, .. Hinged(shell, half[^1], "derived.hinge_y", "inputs.height")]));

        // The lid, its hinge's axis on X, where a turn about X turns it.
        var plate = Node("part.box", ("length", Typed("inputs.length")), ("width", Typed("inputs.width")), ("height", Typed("inputs.lid_thickness")));
        var panel = Node("op.move", ("shape", Ref(plate)), ("by", At("0 mm", "-derived.hinge_y", "0 mm"))).WithName("panel");
        half = Half("derived.hinge_x", "0 mm", "0 mm", "-derived.arm / 2", "0 mm");
        var lid = Node(Flow.Group).WithName("lid").WithBlocks(Block.Of("nodes", [plate, panel, .. half, .. Hinged(panel, half[^1], "0 mm", "0 mm")]));

        var pin = Node("part.cylinder", ("diameter", Typed("inputs.pin")), ("height", Typed("2 * inputs.knuckle_length"))).WithName("hinge_pin");
        // Everything is held by the box's two holes, whose frames point along −X, so that a positive angle opens the lid; each round thing's own
        // middle is where its frame is, so an offset along the hinge says how far one is from the other.
        static Literal Choice(string key) => new(new ChoiceValue(key));
        const string hole = ".Where(GeomType.Cylinder).GroupBy(ShapeKey.Radius).First()";
        Node Frame(string name, Node part, string rule, string points, string zero) =>
            Node(Flow.JointFrame, ("pick", Selectors.Make(Selects.Faces, SelectorSteps.Parse(rule), Ref(part))), ("points", Choice(points)), ("zero", Choice(zero))).WithName(name);
        Node Joint(string name, string type, Node move, Node against, string along, params (string, Argument)[] more) =>
            Node(Flow.Joint, [("type", Choice(type)), ("move", Ref(move)), ("against", Ref(against)), ("ways", Choice("same")), ("offset", At("0 mm", "0 mm", along)), .. more]).WithName(name);
        Node Held(string name, Node shape) => Node(Flow.Part, ("shape", Ref(shape)), ("placed-by", Choice("joints"))).WithName(name);
        var (@base, cover, pin1, pin2) = (Node(Flow.Part, ("shape", Ref(tray))).WithName("base"), Held("lid", lid), Held("pin 1", pin), Held("pin 2", pin));
        var right = Frame("right hole", @base, hole + ".GroupBy(Axis.X).Last()", "minus-x", "y");
        var left = Frame("left hole", @base, hole + ".GroupBy(Axis.X).First()", "minus-x", "y");
        var lidHole = Frame("lid hole", cover, hole + ".GroupBy(Axis.X).Last()", "minus-x", "y");
        var (side1, side2) = (Frame("pin 1 side", pin1, ".Where(GeomType.Cylinder)", "plus-z", "x"), Frame("pin 2 side", pin2, ".Where(GeomType.Cylinder)", "plus-z", "x"));
        var box = Node(Flow.Assembly).WithName("box").WithBlocks(Block.Of("nodes",
            @base, right, left, cover, lidHole, pin1, side1, pin2, side2,
            Joint("hinge", "revolute", lidHole, right, "inputs.knuckle_length + inputs.clearance / 2", ("angle", Typed("inputs.lid_angle", Dimension.Angle)), ("angle-least", Deg(0)), ("angle-most", Deg(180))),
            Joint("pin 1 in", "rigid", side1, right, "inputs.knuckle_length / 2 + inputs.clearance / 4"),
            Joint("pin 2 in", "rigid", side2, left, "-inputs.knuckle_length / 2 - inputs.clearance / 4")));
        return Made(nameof(HingedBox), Read(Graph.Of(inputs, derived, tray, lid, pin, box)));
    }
}
