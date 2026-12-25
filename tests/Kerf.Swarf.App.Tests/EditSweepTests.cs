using System.Globalization;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Wrong must be loud: after any add, delete or duplicate, no node may use something different without the maker
/// having been told or asked (D2 of docs/format-4.md; pull request F3b). Proved the way the review of F3a found the
/// faults it found: every built-in example, and a graph with an if, a group, a loop, a list and a function, and for
/// each node in them it is deleted, duplicated, and has each of ten kinds of node added after it and into each of its
/// blocks. After every one of those edits:
/// <list type="number">
/// <item>the graph saves and opens again: nothing refers to a node, an input or a loop that isn't there;</item>
/// <item>every node that now uses something different (<see cref="References.Uses"/>: its inputs, resolved through
/// paths, and for a node with blocks what makes its result) is one the edit reported by name: an input changed or left
/// missing, or an owner whose result changed;</item>
/// <item>every node whose result changed is one the edit reported, or follows from one: it uses one, holds one, or
/// calls a function the edit reported.</item>
/// </list>
/// What is reported is what the app says after an add or a duplicate and asks before a delete, and what the assistants'
/// tools reply: one record, <see cref="Told"/>. And what it says is true: each input it names is what it says it now is.
/// <para>
/// Since the review of F3b the sweep covers the other edits that can change what a node uses: a switch's case removed
/// and added; each function's input removed; a node deleted that a sketch's dimension or constraint uses (the switched
/// graph's sketch is driven by a number); Swap on every Boolean; each input an add said it changed, put back; the
/// assistants' add, delete, duplicate and set on every node; and every edit undone and redone, the graph returning
/// exactly, with what was said of it.
/// </para>
/// <para>
/// Since F4 it covers moves and paste too: every node moved to every place it can reach (every index of every block of
/// the graph or the function it is in, up, down, into and out of each block, to the top and to the bottom), plainly and
/// spliced, and by the keys' one step up, down, in and out; the assistants' move up, down, in and out; and every node
/// pasted after every node and at the end. A plain move must change no input at all; what any move changes (a splice's
/// inputs, what a block's owner gives) must be asked first, and named in the question; a paste must say each input it
/// took away. And a refused move must be refused saying why.
/// </para>
/// <para>
/// Since the review of F4: a duplicate's and a paste's own nodes are compared too, each with its original, as the
/// results above are only of nodes there before the edit; and a refused plain move must have had a reason, found apart
/// from the move's code: the node moved there alone would lose a reference, leave one its node can't see, change an
/// input or what a block gives, or break a sketch's rules.
/// </para>
/// <para>
/// What this can't prove, said plainly. What excuses a changed result (<see cref="Follows"/>) is built from the product's
/// own account: a node is excused for following from one the edit reported, so an account that reported too much would
/// excuse too much; the checks that what is said is true (<see cref="Untrue"/>) narrow this, but don't close it. And a
/// refusal is checked for having a reason, not for being the only answer: where moving the node alone would do harm but
/// carrying something with it wouldn't, a refusal is not caught.
/// </para>
/// <para>
/// Its time: each result is measured once (the evaluator's cache gives a result it already worked out as the same
/// object), and the assistants' tools share the sweep's evaluator. About 55 seconds for the eight graphs on the owner's
/// machine, where it took about four minutes before.
/// </para>
/// </summary>
[Kerf.Swarf.Tests.RunsLong(59, "Every edit of every kept file: 3 minutes in all, up to a minute a case (24 November 2026).")]
public sealed class EditSweepTests
{
    private static readonly Registry Registry = Registry.Default;

    /// <summary>The kinds of node added after every node and into every block: a value, a source, steps that carry a
    /// shape on, a Boolean, a feature that joins, a selector node, flow, a group, a plane and an axis (D10), and steps
    /// that take one; and, since F5, each of the four whose base is the shape its selection is of (D4): Fillet, Chamfer,
    /// Shell and Draft, the last two by faces; and, since F10's review, Join, Intersect and Offset, whose result's kind
    /// follows what they are given; and, since F12, a Hole, whose lead is where it goes and whose base is its target, and
    /// a Choice node.</summary>
    private static readonly string[] Kinds =
    [
        "value.number", "part.cylinder", "op.fillet", "op.move", "op.cut", "op.extrude", "select.edges", "flow.if", "flow.repeat", "value.group",
        "plane.offset", "axis.of-face", "op.mirror", "op.rotate", "op.chamfer", "op.shell", "op.draft", "op.join", "op.intersect", "op.offset",
        "op.hole", "value.choice", "op.move-faces",
    ];

    /// <summary>The graphs whose runs can't move, and why: the sweep says so of them rather than pass by counting moves
    /// that were refused (the review of #186). <c>Middle</c> is where only the runs long enough to have a middle can't.</summary>
    private static readonly Dictionary<string, (bool Middle, string Why)> RunsStayPut = new()
    {
        ["constrained-link"] = (false, "its one run, the outline and its extrusion, needs the length above it and is last"),
        ["hole-plate"] = (false, "the plate and its loop need every number above them and are last, and the hole's body is one run filling its function"),
        ["sketched-link"] = (false, "the profile's run, from the circle to the link's top face, needs the outline above it and the boss drawn on that face below it; the boss and its extrusion need the face above them and are last"),
        ["driven"] = (true, "plate, corners, eased needs which above it and everything below needs it; the run from the loop on needs everything above it and is last"),
    };

    public static TheoryData<string> Graphs => ["bracket", "sketched-link", "constrained-link", "hole-plate", "spacer", "program", "switched", "planed", "derived", "selected", "driven", "ruled", "merged", "sketched",
                                                "holed", "insert-mount", "curved", "bridged", "lofted", "joined", "railed"];

    private static Graph GraphOf(string name) => name switch
    {
        "holed" => Holed(),
        "lofted" => Lofted(),
        "joined" => Joined(),
        "railed" => Railed(),
        "planed" => Planed(),
        "derived" => Derived(),
        "curved" => Curved(),
        "bridged" => Bridged(),
        "sketched" => Sketched(),
        "merged" => Merged(),
        "selected" => Selected(),
        "driven" => Driven(),
        "ruled" => Ruled(),
        "bracket" => Examples.Bracket(),
        "sketched-link" => Examples.SketchedLink(),
        "constrained-link" => Examples.ConstrainedLink(),
        "hole-plate" => Examples.HolePlate(),
        "spacer" => Examples.Spacer(),
        // Of the sample models, the board mount. The Gridfinity bin is too large to sweep (its hundred nodes, each edited
        // two dozen ways, each a few seconds' work); the lidded box's edits found moves and pastes into a List holding a
        // group that don't say the swarf.part-again they raise (5 December 2026), which is to be mended before it joins.
        "insert-mount" => Examples.InsertMount(),
        "switched" => Switched(),
        _ => Program(),
    };

    /// <summary>
    /// The program graph and two more things the review of F3b found edits could change in silence: a switch on a text
    /// whose case "a" holds a pin and a Cut, beside a default that lifts what it is given; and a sketch, a circle, whose
    /// radius dimension is driven by the plate's height number.
    /// </summary>
    public static Graph Switched()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        var s = AppState.Empty with { Graph = Program() };
        var size = s.Graph.Nodes[0].Id;
        var plate = s.Graph.Nodes[1].Id;
        s = Commands.AddNode(s with { Selected = s.Graph.Nodes[^1].Id }, Registry, Flow.Switch);
        var choice = s.Selected!.Value;
        s = Commands.Rename(Commands.SetArgument(s, choice, "value", new Literal(new TextValue("a"))), choice, "chosen");
        s = Commands.AddCase(s, choice, "a");
        s = Commands.AddInto(s, Registry, "part.cylinder", choice, Flow.CasePrefix + "a");
        s = Commands.SetArgument(Commands.SetArgument(s, s.Selected!.Value, "diameter", Mm(4)), s.Selected!.Value, "height", Mm(60));
        s = Commands.AddInto(s, Registry, "op.cut", choice, Flow.CasePrefix + "a");
        s = Commands.AddInto(s, Registry, "op.move", choice, Flow.Default);
        s = Commands.SetArgument(s, s.Selected!.Value, "by", Literals.Vector(0, 0, 2));
        s = Commands.AddStarter(s with { Selected = plate }, Registry, "Circle");
        var dimension = s.Graph.EveryNode().Single(n => Core.Sketching.SketchNodes.IsDimension(n));
        s = Commands.SetArgument(s, dimension.Id, "value", new NodeReference(size));
        return s.Graph;
    }

    /// <summary>
    /// A graph with an if, a group, a loop, a list and a function, each used by what follows it, and each block's last
    /// node deciding something: the if's branch rounds the plate; the loop bores it twice, by its variable; the function
    /// bores what it is given; the group's shape is a rounded lid, also reached by name; the list holds two solids, one
    /// reached by its place.
    /// </summary>
    public static Graph Program()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Literal Plain(double x) => new(new NumberValue(x, Dimension.None));
        static NodeReference Ref(Node node) => new(node.Id);
        static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);
        static Selector Edges(Argument of, string steps) => Sel.Edges(of, steps);
        static Argument Path(Node root, PathStep step) => new PathReference(Ref(root), [step]);

        // The function: bore a hole of a radius through a shape.
        var drill = N("part.cylinder", ("diameter", new Input("diameter")), ("height", Mm(40)));
        var bore = N("op.cut", ("target", new Input("shape")), ("tool", Ref(drill)));
        var hole = new Function("fn.hole", "Hole",
            [new FunctionInput("shape", ValueKind.Part), new FunctionInput("diameter", ValueKind.Number, Dimension.Length, Mm(4))], [drill, bore]);

        var size = N("value.number", ("value", Mm(8))).WithName("size");
        var plate = N("part.box", ("length", Mm(60)), ("width", Mm(40)), ("height", Ref(size))).WithName("plate");

        var choice = N(Flow.If, ("condition", new Literal(new BooleanValue(true))), ("from", Ref(plate))).WithName("eased");
        var ease = N("op.fillet", ("edges", Edges(Ref(choice), ".ParallelTo(Axis.Z)")), ("radius", Mm(3)));
        choice = choice.WithBlocks(Block.Of("then", ease), Block.Of("else"));

        var loop = N(Flow.Repeat, ("count", Plain(2)), ("from", Ref(choice))).WithName("drilled");
        var at = N("value.vector", ("x", new Call("math.multiply", 1, Node.Args(("a", new LoopVariable(loop.Id)), ("b", Mm(12)))))).WithName("at");
        var pin = N("part.cylinder", ("diameter", Mm(4)), ("height", Mm(40)));
        var placed = N("op.move", ("shape", Ref(pin)), ("by", Ref(at)));
        var pass = N("op.cut", ("target", Ref(loop)), ("tool", Ref(placed))).WithName("pass");
        loop = loop.WithBlocks(Block.Of("body", at, pin, placed, pass));

        var bored = N("fn.hole", ("shape", Ref(loop)), ("diameter", Mm(6))).WithName("bored");

        var blank = N("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(4))).WithName("blank");
        var rounded = N("op.fillet", ("edges", Edges(Ref(blank), ".ParallelTo(Axis.Z)")), ("radius", Mm(2)));
        var lid = N(Flow.Group).WithName("lid").WithBlocks(Block.Of("nodes", blank, rounded));

        var raised = N("op.move", ("shape", Ref(lid)), ("by", Literals.Vector(0, 0, 6))).WithName("raised");
        var post = N("part.cylinder", ("diameter", Mm(3)), ("height", Mm(30)));
        var spare = N("op.move", ("shape", Path(lid, new NameStep("blank"))), ("by", Literals.Vector(0, 30, 0)));
        var parts = N(Flow.List).WithName("parts").WithBlocks(Block.Of("items", post, spare));

        var body = N("op.join", ("target", Ref(bored)), ("tool", Ref(raised))).WithName("body");
        var pegged = N("op.join", ("target", Ref(body)), ("tool", Path(parts, new IndexStep(0)))).WithName("pegged");
        var last = N("op.move", ("shape", Ref(pegged)), ("by", Literals.Vector(0, 0, 1)));
        return Graph.Of(size, plate, choice, loop, bored, lid, raised, parts, body, pegged, last) with { Functions = [hole] };
    }

    /// <summary>
    /// The merged operations (D12; pull request F10) in each of their forms: a circle moved and turned, both sketches; a
    /// Cut of sketches, and its Offset; an Extrude of that, symmetric; a plate standing on the bed, and pins centred on
    /// the origin in a list, cut from it at once; an Intersect of the plate with the extrusion; and an Extrude of the
    /// result's top faces, joined. So every edit is swept over a node whose result's kind follows its input, and over a
    /// tool that is a list.
    /// </summary>
    public static Graph Merged()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static NodeReference Ref(Node node) => new(node.Id);
        static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);
        static Literal Choice(string key) => new(new ChoiceValue(key));

        var outline = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(40, 20)).WithName("outline");
        var circle = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(8)).WithName("circle");
        var moved = N("op.move", ("shape", Ref(circle)), ("by", Literals.Vector(12, 0, 0))).WithName("moved");
        var turned = N("op.rotate", ("shape", Ref(moved)), ("axis", new Literal(AxisValue.Named("Z")!)), ("angle", new Literal(new NumberValue(180, Dimension.Angle))));
        var profile = N("op.cut", ("target", Ref(outline)), ("tool", Ref(turned))).WithName("profile");
        var grown = N("op.offset", ("shape", Ref(profile)), ("distance", Mm(1))).WithName("grown");
        var slab = N("op.extrude", ("profile", Ref(grown)), ("distance", Mm(30)), ("extent", Choice("symmetric"))).WithName("slab");
        var plate = N("part.box", ("length", Mm(60)), ("width", Mm(30)), ("height", Mm(8))).WithName("plate");
        var pin = N("part.cylinder", ("diameter", Mm(4)), ("height", Mm(30)), ("align", Choice("centre"))).WithName("pin");
        var pins = N(Flow.List).WithName("pins").WithBlocks(Block.Of("items", N("op.move", ("shape", Ref(pin)), ("by", Literals.Vector(-20, 0, 0))),
                                                                         N("op.move", ("shape", Ref(pin)), ("by", Literals.Vector(20, 0, 0)))));
        var drilled = N("op.cut", ("target", Ref(plate)), ("tool", Ref(pins))).WithName("drilled");
        var common = N("op.intersect", ("target", Ref(drilled)), ("tool", Ref(slab))).WithName("common");
        var top = Sel.Faces(Ref(common), ".GroupBy(Axis.Z).Last()");
        var raised = N("op.extrude", ("profile", top), ("distance", Mm(2)), ("result", Choice("join")), ("target", Ref(common))).WithName("raised");

        // Since F10's review: a list of tools for each Boolean, and of sketches. The pins joined to the plate as studs;
        // the plate kept inside a block and a disc, both at once; two circles cut from the outline at once.
        var studded = N("op.join", ("target", Ref(plate)), ("tool", Ref(pins))).WithName("studded");
        var bounds = N(Flow.List).WithName("bounds").WithBlocks(Block.Of("items",
            N("part.box", ("length", Mm(50)), ("width", Mm(40)), ("height", Mm(40)), ("align", Choice("centre"))),
            N("part.cylinder", ("diameter", Mm(50)), ("height", Mm(40)), ("align", Choice("centre")))));
        var trimmed = N("op.intersect", ("target", Ref(studded)), ("tool", Ref(bounds))).WithName("trimmed");
        var holes = N(Flow.List).WithName("holes").WithBlocks(Block.Of("items", N("op.move", ("shape", Ref(circle)), ("by", Literals.Vector(-6, 0, 0))),
                                                                           N("op.move", ("shape", Ref(circle)), ("by", Literals.Vector(6, 0, 0)))));
        var perforated = N("op.cut", ("target", Ref(outline)), ("tool", Ref(holes))).WithName("perforated");
        return Graph.Of(outline, circle, moved, turned, profile, grown, slab, plate, pin, pins, drilled, common, raised, studded, bounds, trimmed, holes, perforated);
    }

    /// <summary>
    /// Holes and driven choices (D12, D15, D18; pull request F12): a Hole in each form, at a point sized by a row of the
    /// document's table, at a placed sketch's points by numbers typed in, and at a list of points with its kind and size
    /// driven by two Choice nodes, the graph's parameters; and an extrusion whose Result a third Choice node drives, so its
    /// base is decided by a value. Each Hole works on the one before it, its target the chain.
    /// </summary>
    public static Graph Holed()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static NodeReference Ref(Node node) => new(node.Id);
        static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);
        static Literal Choice(string key) => new(new ChoiceValue(key));
        static Literal Offering(string key, params string[] of) => new(new ChoiceValue(key) { Of = of });

        var finish = N(BuiltIn.ChoiceNode, ("value", Offering("counterbored", "plain", "counterbored"))).WithName("finish") with { IsParameter = true };
        var screw = N(BuiltIn.ChoiceNode, ("value", Offering("M4", "M3", "M4"))).WithName("screw") with { IsParameter = true };
        var how = N(BuiltIn.ChoiceNode, ("value", Offering("join", "join", "new"))).WithName("how");
        var plate = N("part.box", ("length", Mm(60)), ("width", Mm(30)), ("height", Mm(8))).WithName("plate");
        var first = N("op.hole", ("at", Literals.Vector(-20, 0, 8)), ("target", Ref(plate)), ("size", Choice("M3"))).WithName("first");
        var points = Core.Sketching.SketchNodes.Create("point a (-5, 0)\npoint b (5, 0)\nfix a\nfix b").WithName("points");
        var top = Sel.Faces(Ref(first), ".GroupBy(Axis.Z).Last()");
        var placed = N("sketch.place", ("sketch", Ref(points)), ("plane", top)).WithName("placed");
        var second = N("op.hole", ("at", Ref(placed)), ("target", Ref(first)), ("size", Choice("custom")), ("diameter", Mm(2)), ("extent", Choice("to-depth")),
                       ("depth", Mm(3))).WithName("second");
        var spots = N(Flow.List).WithName("spots").WithBlocks(Block.Of("items", N("value.vector", ("x", Mm(18)), ("z", Mm(8))),
                                                                       N("value.vector", ("x", Mm(24)), ("z", Mm(8)))));
        var third = N("op.hole", ("at", Ref(spots)), ("target", Ref(second)), ("kind", Ref(finish)), ("size", Ref(screw))).WithName("third");
        var disc = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(10)).WithName("disc");
        var boss = N("op.extrude", ("profile", Ref(disc)), ("distance", Mm(12)), ("result", Ref(how)), ("target", Ref(third))).WithName("boss");
        var graph = Graph.Of(finish, screw, how, plate, first, points, placed, second, spots, third, disc, boss);
        foreach (var key in new[] { "M3", "M4" })
        {
            graph = graph.WithRow(TableKind.Screws, TableLibrary.Swarf.Row(TableKind.Screws, key)!);
        }

        return graph;
    }

    /// <summary>
    /// Planes and axes (D10; pull request F9): a bored plate; a work plane, its top face's, at the face's centre; a sketch
    /// placed on the work plane moved up, extruded and joined; the plate mirrored about its own side face; and the result
    /// turned about the bore's axis, an axis node. So deleting, duplicating and adding beside plane and axis nodes, and
    /// the faces they are made of, are swept too.
    /// </summary>
    public static Graph Planed()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static NodeReference Ref(Node node) => new(node.Id);
        static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);
        static Selector Faces(Argument of, string steps) => Sel.Faces(of, steps);

        var plate = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(6))).WithName("plate");
        var drill = N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(20)));
        var placed = N("op.move", ("shape", Ref(drill)), ("by", Literals.Vector(10, 0, 0)));
        var bored = N("op.cut", ("target", Ref(plate)), ("tool", Ref(placed))).WithName("bored");
        var work = N("plane.of-face", ("face", Faces(Ref(bored), ".GroupBy(Axis.Z).Last()")), ("origin", new Literal(new ChoiceValue("centre")))).WithName("work");
        var boss = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(6)).WithName("boss");
        var onTop = N("sketch.place", ("sketch", Ref(boss)),
            ("plane", new Call("plane.offset", 1, Node.Args(("plane", Ref(work)), ("distance", Mm(-1))))));
        var raised = N("op.extrude", ("profile", Ref(onTop)), ("distance", Mm(4)), ("result", new Literal(new ChoiceValue("join"))), ("target", Ref(bored)));
        var mirrored = N("op.mirror", ("shape", Ref(raised)), ("plane", Faces(Ref(raised), ".GroupBy(Axis.X).First()")),
            ("result", new Literal(new ChoiceValue("join"))), ("target", Ref(raised))).WithName("doubled");
        var axis = N("axis.of-face", ("face", Faces(Ref(bored), ".Where(GeomType.Cylinder)")), ("points", AxisWays.Way("plus-z"))).WithName("bore");
        var turned = N("op.rotate", ("shape", Ref(mirrored)), ("axis", Ref(axis)), ("angle", new Literal(new NumberValue(30, Dimension.Angle))));
        return Graph.Of(plate, drill, placed, bored, work, boss, onTop, raised, mirrored, axis, turned);
    }

    /// <summary>
    /// Points and curves in space (docs/kerf-features.md, steps 10 and 11): a polyline whose list of points holds figures, a
    /// number by name, a point taken from an edge and one from where a line meets a face; a rod swept along it; and a curve
    /// of the block's own edges with a point along it, where a boss is moved. So a step added before the points re-points
    /// their selectors, and deleting or moving a point the list names is swept.
    /// </summary>
    public static Graph Curved()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static NodeReference Ref(Node n) => new(n.Id);
        static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

        var reach = N("value.number", ("value", Mm(30))).WithName("reach");
        var block = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName("block");
        var corner = N("point.along", ("curve", Sel.Edges(Ref(block), ".ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()")),
            ("measured", new Literal(new ChoiceValue("part"))), ("part", new Literal(new NumberValue(1, Dimension.None)))).WithName("corner");
        var line = N("curve.line", ("start", Literals.Vector(5, 0, -5)), ("end", Literals.Vector(5, 0, 40)));
        var out_ = N("point.meeting", ("curve", Ref(line)), ("face", Sel.Faces(Ref(block), ".GroupBy(Axis.Z).Last()"))).WithName("out");
        var path = N("curve.polyline", ("points", new ArgumentList([Ref(out_), Literals.Vector(Mm(5), Mm(0), Ref(reach)), Literals.Vector(20, 10, 30), Ref(corner)]))).WithName("path");
        var disc = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(2));
        var rod = N("op.sweep", ("path", Ref(path)), ("sketch", Ref(disc)), ("corners", new Literal(new ChoiceValue("mitred"))), ("result", new Literal(new ChoiceValue("new"))));
        var rail = N("curve.of-edges", ("edges", Sel.Edges(Ref(block), ".GroupBy(Axis.Z).Last()"))).WithName("rail");
        var half = N("point.along", ("curve", Ref(rail)), ("measured", new Literal(new ChoiceValue("distance"))), ("distance", Mm(20))).WithName("half");
        var pin = N("part.cylinder", ("diameter", Mm(4)), ("height", Mm(6)));
        var placed = N("op.move", ("shape", Ref(pin)), ("by", Ref(half)));
        // Through a second section, beside a rail (step 15): the list, its sketch and the rail are each deleted and moved.
        var level = N("curve.line", ("start", Literals.Vector(15, 0, -5)), ("end", Literals.Vector(15, 0, 40))).WithName("level");
        var tapers = N("value.list").WithBlocks(Block.Of("items", Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(1)))).WithName("tapers");
        var spike = N("op.sweep", ("path", Ref(line)), ("sketch", Ref(disc)), ("sections", Ref(tapers)), ("rail", Ref(level)), ("result", new Literal(new ChoiceValue("new"))));
        return Graph.Of(reach, block, corner, line, out_, path, disc, rod, rail, half, pin, placed, level, tapers, spike);
    }

    /// <summary>
    /// Curves from other curves and from faces (docs/kerf-features.md, steps 25 to 27): a bridge between two lines, an edge of a block laid on
    /// its underside and chosen by one of its corners, where a pin meets the block, a face's opening patched, and a curve from two views. So each curve,
    /// face and point they are made of is deleted, moved and has steps added before it.
    /// </summary>
    public static Graph Bridged()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static NodeReference Ref(Node n) => new(n.Id);
        static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

        var raw = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName("raw");
        var block = N("op.move", ("shape", Ref(raw)), ("by", Literals.Vector(0, 0, 2))).WithName("block");
        var corner = N("point.along", ("curve", Sel.Edges(Ref(block), ".ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()")),
            ("measured", new Literal(new ChoiceValue("part"))), ("part", new Literal(new NumberValue(0, Dimension.None)))).WithName("corner");
        var line = N("curve.line", ("start", Literals.Vector(5, 0, -5)), ("end", Literals.Vector(5, 0, 40))).WithName("line");
        var level = N("curve.line", ("start", Literals.Vector(15, 0, -5)), ("end", Literals.Vector(15, 0, 40))).WithName("level");
        var pin = N("part.cylinder", ("diameter", Mm(4)), ("height", Mm(30))).WithName("pin");
        // From other curves and from faces (steps 25 to 27): each curve, face and point they are made of is deleted and moved.
        var bridge = N("curve.bridge", ("from", Ref(line)), ("from-where", new Literal(new ChoiceValue("end"))), ("to", Ref(level)), ("to-where", new Literal(new ChoiceValue("end")))).WithName("bridge");
        var laid = N("curve.on-faces", ("curve", Sel.Edges(Ref(block), ".GroupBy(Axis.Z).Last().ParallelTo(Axis.X).GroupBy(Axis.Y).Last()")), ("faces", Sel.Faces(Ref(block), ".GroupBy(Axis.Z).First()")),
            ("which", new Literal(new ChoiceValue("near"))), ("near", Ref(corner))).WithName("laid");
        var meets = N("curve.where-faces-meet", ("first", Sel.Faces(Ref(pin), ".Where(GeomType.Cylinder)")), ("second", Sel.Faces(Ref(block), ".GroupBy(Axis.Z).Last()"))).WithName("meets");
        var hole = N("curve.opening", ("faces", Sel.Faces(Ref(block), ".GroupBy(Axis.Z).Last()"))).WithName("hole");
        var filled = N("op.patch", ("edges", Ref(hole))).WithName("filled");
        var views = N("curve.from-views", ("first", Ref(line)), ("first-along", Literals.Vector(1, 0, 0)), ("second", Ref(level)), ("second-along", Literals.Vector(0, 1, 0))).WithName("views");
        return Graph.Of(raw, block, corner, line, level, pin, bridge, laid, meets, hole, filled, views);
    }

    /// <summary>
    /// What a Sketch takes (D11; pull request F11): a sketch drawn on the plate's top face by a selector of it, held to its
    /// own origin, extruded and joined; and a sketch on a plane of the plate's end face with its origin at the face's
    /// centre, a circle held to that origin, cut in. So a step added before the sketches re-points their planes (D2 rule
    /// 3), and deleting, duplicating and moving a sketch whose constraints hold things to its origin are swept; and Text on
    /// the plate's front face, engraved. The boss's sketch holds a reference to the plate's left top edge (F11b), so a step
    /// added before it re-points that selector too, and deleting the plate leaves it missing.
    /// The hole's depth is a number at the top, so the plate, the boss drawn on it and its extrusion, a run of three, can
    /// be moved above it, by its head, its middle and its tail: a run with a sketch on a face in its middle.
    /// </summary>
    public static Graph Sketched()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static NodeReference Ref(Node node) => new(node.Id);
        static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

        var depth = N("value.number", ("value", Mm(10))).WithName("depth");
        var plate = N("part.box", ("length", Mm(60)), ("width", Mm(30)), ("height", Mm(6))).WithName("plate");
        var boss = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Slot(20, 4))
            .WithArgument("plane", Sel.Faces(Ref(plate), ".GroupBy(Axis.Z).Last()")).WithName("boss");
        // A reference to the plate's left top edge (F11b), a selector of the plate inside the sketch, which every edit
        // that walks references must reach: held to nothing, so the slot is as it was.
        boss = Core.Sketching.ModelEdges.Add(boss, Sel.Edges(Ref(plate), ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()"), "left").Sketch;
        var raised = N("op.extrude", ("profile", Ref(boss)), ("distance", Mm(3)), ("result", new Literal(new ChoiceValue("join"))), ("target", Ref(plate))).WithName("raised");
        var side = N("plane.of-face", ("face", Sel.Faces(Ref(plate), ".GroupBy(Axis.X).Last()")), ("origin", new Literal(new ChoiceValue("centre")))).WithName("side");
        var hole = Core.Sketching.SketchNodes.Create("circle c (1, 1) 2\ncoincident c.center origin\ndiameter c = 4 mm").WithArgument("plane", Ref(side)).WithName("hole");
        var cut = N("op.extrude", ("profile", Ref(hole)), ("distance", Ref(depth)), ("result", new Literal(new ChoiceValue("cut"))), ("target", Ref(raised)));
        // Text on the plate's front face by a selector of it, engraved: a Text's plane is followed as a Sketch's is.
        var label = N("sketch.text", ("text", new Literal(new TextValue("F11"))), ("size", Mm(4)),
            ("plane", Sel.Faces(Ref(plate), ".GroupBy(Axis.Y).First()"))).WithName("label");
        var engraved = N("op.extrude", ("profile", Ref(label)), ("distance", Mm(0.5)), ("result", new Literal(new ChoiceValue("cut"))), ("target", Ref(cut)));
        return Graph.Of(depth, plate, boss, raised, side, hole, cut, label, engraved);
    }

    /// <summary>
    /// Sketches made of solids and of sketches (docs/kerf-features.md, steps 9, 8 and 5): a bored plate's top face projected,
    /// its hull with one end rounded right across and its other corners cut, extruded; the plate's section, given a width along its lines;
    /// and text round a circle. So every edit beside, before and to each is swept: their inputs are followed by reference
    /// and by selector, of a solid and of a sketch.
    /// </summary>
    public static Graph Derived()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static NodeReference Ref(Node node) => new(node.Id);
        static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);
        static Literal Choice(string key) => new(new ChoiceValue(key));

        var plate = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(6))).WithName("plate");
        var drill = N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(20)));
        var bored = N("op.cut", ("target", Ref(plate)), ("tool", Ref(drill))).WithName("bored");
        var seen = N("sketch.project", ("of", Choice("faces")), ("faces", Sel.Faces(Ref(bored), ".GroupBy(Axis.Z).Last()"))).WithName("seen");
        var hull = N("sketch.hull", ("sketch", Ref(seen))).WithName("hull");
        var end = N("sketch.full-round", ("edge", Sel.Edges(Ref(hull), ".GroupBy(Axis.X).Last()"))).WithName("end");
        var trimmed = N("sketch.chamfer-corners", ("sketch", Ref(end)), ("length", Mm(3))).WithName("trimmed");
        var tab = N("op.extrude", ("profile", Ref(trimmed)), ("distance", Mm(2)), ("result", Choice("join")), ("target", Ref(bored))).WithName("tab");
        var through = N("sketch.section", ("shape", Ref(bored)), ("plane", new Literal(PlaneValue.Named("YZ")!))).WithName("through");
        var band = N("sketch.line-to-shape", ("sketch", Ref(through)), ("width", Mm(1))).WithName("band");
        var ring = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(24)).WithName("ring");
        var words = N("sketch.text", ("text", new Literal(new TextValue("F11"))), ("size", Mm(4)), ("lies", Choice("path")), ("path", Ref(ring))).WithName("words");
        return Graph.Of(plate, drill, bored, seen, hull, end, trimmed, tab, through, band, ring, words);
    }

    /// <summary>
    /// Selections and the four operations that work on one (D4; pull request F5): a plate whose upright edges are a
    /// named selection, an Edges node, which a Fillet takes by name, so its solid is the one that node selects of; a
    /// Chamfer of that, by a selector written into it; a second solid shelled, and moved aside; a third drafted; and a
    /// Faces node of the drafted solid's top, which an Extrude takes and joins to it. So deleting, duplicating, moving,
    /// splicing and pasting each of them, and adding beside them, are swept.
    /// </summary>
    public static Graph Selected()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static NodeReference Ref(Node node) => new(node.Id);
        static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

        var plate = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10))).WithName("plate");
        var corners = N("select.edges", ("select", Sel.Edges(Ref(plate), ".ParallelTo(Axis.Z)"))).WithName("corners");
        var eased = N("op.fillet", ("edges", Ref(corners)), ("radius", Mm(3))).WithName("eased");
        var bevelled = N("op.chamfer", ("edges", Sel.Edges(Ref(eased), ".GroupBy(Axis.Z).Last()")), ("length", Mm(1))).WithName("bevelled");
        var tray = N("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10))).WithName("tray");
        var hollow = N("op.shell", ("openings", Sel.Faces(Ref(tray), ".GroupBy(Axis.Z).Last()")), ("thickness", Mm(2)),
                       ("side", new Literal(new ChoiceValue("inside")))).WithName("hollow");
        var aside = N("op.move", ("shape", Ref(hollow)), ("by", Literals.Vector(60, 0, 0))).WithName("aside");
        var block = N("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(10))).WithName("block");
        var drafted = N("op.draft", ("faces", Sel.Faces(Ref(block), ".GroupBy(Axis.Z)[1]")), ("angle", new Literal(new NumberValue(3, Dimension.Angle)))).WithName("drafted");
        var top = N("select.faces", ("select", Sel.Faces(Ref(drafted), ".GroupBy(Axis.Z).Last()"))).WithName("top");
        var raised = N("op.extrude", ("profile", Ref(top)), ("distance", Mm(2)), ("result", new Literal(new ChoiceValue("join"))), ("target", Ref(drafted))).WithName("raised");
        var lifted = N("op.move", ("shape", Ref(raised)), ("by", Literals.Vector(0, 0, 20)));
        var stacked = N("op.join", ("target", Ref(bevelled)), ("tool", Ref(lifted))).WithName("stacked");
        var whole = N("op.join", ("target", Ref(stacked)), ("tool", Ref(aside))).WithName("whole");
        return Graph.Of(plate, corners, eased, bevelled, tray, hollow, aside, block, drafted, top, raised, lifted, stacked, whole);
    }

    /// <summary>
    /// What the review of F5 found no graph here held: a selector whose step takes a reference (which group, from a
    /// number node); an Edges node used by two operations, one of them a branch; a selector in a loop's body, of the
    /// loop's running result; and a selector in a function's body, of the function's input. So every edit is swept
    /// over references inside a selector's steps, over a selection shared by two nodes, and over selectors whose
    /// shape is what a block works on.
    /// </summary>
    public static Graph Driven()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Literal Plain(double x) => new(new NumberValue(x, Dimension.None));
        static NodeReference Ref(Node node) => new(node.Id);
        static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

        // The function: round the bottom edges of what it is given.
        var soften = new Function("fn.soften", "Soften", [new FunctionInput("shape", ValueKind.Part)],
            [N("op.fillet", ("edges", Sel.Edges(new Input("shape"), ".GroupBy(Axis.Z).First()")), ("radius", Mm(0.5)))]);

        var which = N("value.number", ("kind", new Literal(new ChoiceValue("number"))), ("value", Plain(1))).WithName("which");
        var plate = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10))).WithName("plate");
        // One end's upright edges, the end the number says: a step that takes a reference.
        var uprights = new Selector(Core.Selection.Selects.Edges, Ref(plate),
            Core.Selection.SelectorSteps.Of([new Core.Selection.ParallelStep(Core.Selection.SelectorStep.Axis("Z")),
                                             Core.Selection.GroupStep.AlongAxis(Core.Selection.SelectorStep.Axis("X"), Ref(which))]), null);
        var corners = N("select.edges", ("select", uprights)).WithName("corners");
        // Two operations take the one selection: the chain's fillet, and a lighter one that branches off and is moved aside.
        var eased = N("op.fillet", ("edges", Ref(corners)), ("radius", Mm(3))).WithName("eased");
        var lighter = N("op.fillet", ("edges", Ref(corners)), ("radius", Mm(1))).WithName("lighter");
        var aside = N("op.move", ("shape", Ref(lighter)), ("by", Literals.Vector(0, 50, 0))).WithName("aside");
        // Each pass raises the top face of the running result by a millimetre.
        var loop = N(Flow.Repeat, ("count", Plain(2)), ("from", Ref(eased))).WithName("stepped");
        loop = loop.WithBlocks(Block.Of("body", N("op.extrude", ("profile", Sel.Faces(Ref(loop), ".GroupBy(Axis.Z).Last()")), ("distance", Mm(1)),
            ("result", new Literal(new ChoiceValue("join"))), ("target", Ref(loop))).WithName("pass")));
        var soft = N("fn.soften", ("shape", Ref(loop))).WithName("soft");
        var whole = N("op.join", ("target", Ref(soft)), ("tool", Ref(aside))).WithName("whole");
        var last = N("op.move", ("shape", Ref(whole)), ("by", Literals.Vector(0, 0, 1)));
        return Graph.Of(which, plate, corners, eased, lighter, aside, loop, soft, whole, last) with { Functions = [soften] };
    }

    /// <summary>A loft that carries on the sides of the box it is joined to and ends at a point, by its faces' selector: what
    /// an edit does to those faces must be said on it (step 12a of docs/kerf-features.md).</summary>
    public static Graph Lofted()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Literal Choice(string key) => new(new ChoiceValue(key));
        static NodeReference Ref(Node node) => new(node.Id);
        static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

        var tall = N("value.number", ("value", Mm(10))).WithName("tall");
        var post = N("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Ref(tall))).WithName("post");
        var square = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(20, 20)).WithName("square");
        var foot = N("op.move", ("shape", Ref(square)), ("by", new Call("value.vector", 1, Node.Args(("x", Mm(0)), ("y", Mm(0)), ("z", Ref(tall)))))).WithName("foot");
        var tip = N("value.vector", ("x", Mm(0)), ("y", Mm(0)), ("z", Mm(40))).WithName("tip");
        var through = N("value.list").WithName("through").WithBlocks(Block.Of("items", foot, tip));
        var spire = N("op.loft", ("sections", Ref(through)), ("start", Choice("tangent")), ("start-faces", Sel.Faces(Ref(post), ".GroupBy(Axis.Z)[1]")),
            ("result", Choice("join")), ("target", Ref(post))).WithName("spire");
        // A run of its own that nothing else needs, so that runs can move past the loft.
        var cap = N("part.box", ("length", Mm(6)), ("width", Mm(6)), ("height", Mm(2))).WithName("cap");
        var eased = N("op.fillet", ("edges", Sel.Edges(Ref(cap), ".GroupBy(Axis.Z).Last()")), ("radius", Mm(0.5))).WithName("eased");
        var aside = N("op.move", ("shape", Ref(eased)), ("by", Literals.Vector(40, 0, 0))).WithName("aside");
        return Graph.Of(tall, post, square, through, spire, cap, eased, aside);
    }

    /// <summary>A loft joined at named points: a corner named in its sketch, and one named by picked edges on a scaled one,
    /// so what an edit does to a name, or to the edges it was picked by, must be said (step 12c of docs/kerf-features.md).</summary>
    public static Graph Joined()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Literal Choice(string key) => new(new ChoiceValue(key));
        static NodeReference Ref(Node node) => new(node.Id);
        static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

        var foot = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle + "\na: name bottom.start").WithName("foot");
        var other = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle + "\na: name bottom.end").WithName("other");
        var larger = N("op.scale", ("shape", Ref(other)), ("factor", new Literal(new NumberValue(2, Dimension.None)))).WithName("larger");
        var corner = N("sketch.name-point", ("sketch", Ref(larger)), ("corner", Sel.Edges(Ref(larger), ".Numbered(0, 1)")), ("name", new Literal(new TextValue("a")))).WithName("corner");
        var raised = N("op.move", ("shape", Ref(corner)), ("by", Literals.Vector(0, 0, 30))).WithName("raised");
        var through = N("value.list").WithName("through").WithBlocks(Block.Of("items", N("op.move", ("shape", Ref(foot)), ("by", Literals.Vector(0, 0, 0))), raised));
        var tower = N("op.loft", ("sections", Ref(through)), ("joins", Choice("named"))).WithName("tower");
        var cap = N("part.box", ("length", Mm(6)), ("width", Mm(6)), ("height", Mm(2))).WithName("cap");
        var eased = N("op.fillet", ("edges", Sel.Edges(Ref(cap), ".GroupBy(Axis.Z).Last()")), ("radius", Mm(0.5))).WithName("eased");
        var aside = N("op.move", ("shape", Ref(eased)), ("by", Literals.Vector(80, 0, 0))).WithName("aside");
        return Graph.Of(foot, other, larger, corner, through, tower, cap, eased, aside);
    }

    /// <summary>A loft along two rails, one a curve through points and one an edge picked on a box, and one kept square to a
    /// line: what an edit does to a rail, or to the edge it was picked from, must be said on the loft, and a rail turned off
    /// turns it off (step 12b of docs/kerf-features.md).</summary>
    public static Graph Railed()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Literal Choice(string key) => new(new ChoiceValue(key));
        static NodeReference Ref(Node node) => new(node.Id);
        static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

        var tall = N("value.number", ("value", Mm(30))).WithName("tall");
        var post = N("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Ref(tall))).WithName("post");
        var square = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(20, 20)).WithName("square");
        Node At(Argument z) => N("op.move", ("shape", Ref(square)), ("by", new Call("value.vector", 1, Node.Args(("x", Mm(0)), ("y", Mm(0)), ("z", z)))));
        var through = N("value.list").WithName("through").WithBlocks(Block.Of("items", At(Mm(0)), At(Ref(tall))));
        var bow = N("curve.spline", ("points", new ArgumentList([Literals.Vector(10, 10, 0), Literals.Vector(14, 14, 15), Literals.Vector(10, 10, 30)]))).WithName("bow");
        var side = N("curve.of-edges", ("edges", Sel.Edges(Ref(post), ".ParallelTo(Axis.Z).GroupBy(Axis.X)[0].GroupBy(Axis.Y)[0]"))).WithName("side");
        var hull = N("op.loft", ("sections", Ref(through)), ("follow", Choice("rails")), ("rails", new ArgumentList([Ref(bow), Ref(side)]))).WithName("hull");
        var middle = N("curve.line", ("start", Literals.Vector(0, 0, 0)), ("end", Literals.Vector(0, 0, 40))).WithName("middle");
        var pipe = N("op.loft", ("sections", Ref(through)), ("follow", Choice("centreline")), ("centreline", Ref(middle))).WithName("pipe");
        return Graph.Of(tall, post, square, through, bow, side, hull, middle, pipe);
    }

    /// <summary>
    /// Swarf's own steps (D5; pull request F7), so every edit is swept over them: a drilled plate whose top's outer
    /// edges are rounded, by a step whose faces are a selector of their own (so a reference inside a selector inside a
    /// selector); a chain along the rounded top, a named selection; the edge nearest a point, from a Vector node, filleted;
    /// and the edges parallel to an axis node, by reference.
    /// </summary>
    public static Graph Ruled()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static NodeReference Ref(Node node) => new(node.Id);
        static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);
        static Core.Selection.SelectorSteps Steps(params Core.Selection.SelectorStep[] steps) => Core.Selection.SelectorSteps.Of(steps);

        var plate = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10))).WithName("plate");
        var bore = N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(40)), ("align", new Literal(new ChoiceValue("centre")))).WithName("bore");
        var drilled = N("op.cut", ("target", Ref(plate)), ("tool", Ref(bore))).WithName("drilled");
        var outer = new Selector(Core.Selection.Selects.Edges, Ref(drilled),
            Steps(new Core.Selection.OfStep(Sel.Faces(Ref(drilled), ".GroupBy(Axis.Z).Last()"), Core.Selection.EdgeLoop.Outer)), null);
        var rounded = N("op.fillet", ("edges", outer), ("radius", Mm(2))).WithName("rounded");
        var chained = N("select.edges", ("select", Sel.Edges(Ref(rounded), ".GroupBy(Axis.Z).Last().Where(GeomType.Line).GroupBy(Axis.X).Last().Chain()"))).WithName("chained");
        var spot = N("value.vector", ("x", Mm(20)), ("y", Mm(0)), ("z", Mm(-5))).WithName("spot");
        var nearest = new Selector(Core.Selection.Selects.Edges, Ref(rounded), Steps(new Core.Selection.NearStep(Ref(spot), Core.Selection.SelectorStep.Plain(1))), null);
        var touched = N("op.fillet", ("edges", nearest), ("radius", Mm(1))).WithName("touched");
        var upright = N("axis.through", ("axis", new Literal(AxisValue.Named("Z")!)), ("point", Literals.Vector(0, 0, 0))).WithName("upright");
        var along = new Selector(Core.Selection.Selects.Edges, Ref(touched), Steps(new Core.Selection.ParallelStep(Ref(upright))), null);
        var uprights = N("select.edges", ("select", along)).WithName("uprights");
        // A function whose body rounds the outer edges of the top of what it is given: a selector inside a selector, both
        // of the function's input, so removing the input (and every other edit) is swept over one (the review of F7 found
        // that removing it left the inner selector a missing input, and the document couldn't be saved).
        var shape = new Input("shape");
        var softened = N("op.fillet", ("edges", new Selector(Core.Selection.Selects.Edges, shape,
            Steps(new Core.Selection.OfStep(Sel.Faces(shape, ".GroupBy(Axis.Z).Last()"), Core.Selection.EdgeLoop.Outer)), null)), ("radius", Mm(0.5)));
        var soften = new Function("fn.soften-top", "Soften top", [new FunctionInput("shape", ValueKind.Part)], [softened]);
        var blank = N("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(5))).WithName("blank");
        var soft = N("fn.soften-top", ("shape", Ref(blank))).WithName("soft");
        return Graph.Of(plate, bore, drilled, rounded, chained, spot, touched, upright, uprights, blank, soft) with { Functions = [soften] };
    }

    [Fact]
    public async Task The_ruled_graph_works_and_every_selector_in_it_remembers_what_it_selects()
    {
        var graph = await Sel.Filled(Ruled());
        Assert.Equal(graph, GraphFile.Read(GraphFile.Write(graph)), new GraphComparer());
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        Assert.All(graph.Nodes, n => Assert.False(results[n.Id] is ErrorValue, $"{n.Name ?? n.Operation}: {results[n.Id].Summary}"));
        Assert.All(graph.Nodes, n => Assert.Empty(results[n.Id].Warnings));
        // Seven selectors, the faces inside each "of" step among them (one in the function's body), each paid what it selects.
        Assert.Equal(7, Selectors.All(graph).Count());
        // Each remembers: outside every block its expect, inside a loop or a function a case for each pass and call (C14).
        Assert.All(Selectors.All(graph), found => Assert.True(found.Selector.Expect is not null || !found.Selector.Cases.IsEmpty, $"{found.Place} remembers nothing"));
        Assert.Contains(Selectors.All(graph), found => found.Place.Path == "edges/steps/0/faces");
    }

    [Fact]
    public async Task A_splice_and_an_input_taken_away_reach_the_selector_inside_an_of_step()
    {
        // Both found by the review of F7, by running them. Spliced to just after the plate, the rounded fillet's base is
        // the plate: so are the faces its "of" step takes, or the node fails, selecting of two solids.
        var graph = await Sel.Filled(Ruled());
        var at = AppState.Empty with { Graph = graph };
        var rounded = graph.Nodes.Single(n => n.Name == "rounded");
        var plate = graph.Nodes.Single(n => n.Name == "plate");
        var spliced = Moves.Into(at, rounded.Id, new Slot(null, null, 1), MoveMode.Splice);
        Assert.True(spliced.Moved, spliced.Refused);
        var outer = Assert.IsType<Selector>(spliced.State.Graph[rounded.Id].Arguments["edges"]);
        var inner = Assert.IsType<Selector>(Assert.IsType<Core.Selection.OfStep>(outer.Steps!.Steps[0]).Faces);
        Assert.Equal(new NodeReference(plate.Id), outer.Of);
        Assert.Equal(new NodeReference(plate.Id), inner.Of);
        var results = await new Evaluator().Evaluate(spliced.State.Graph, TestContext.Current.CancellationToken);
        Assert.False(results[rounded.Id] is ErrorValue, results[rounded.Id].Summary);

        // The function's input taken away: what the selector and the one inside it took from it says what it was, and the
        // document can still be saved and opened.
        var function = graph.Functions.Single();
        var without = Commands.SetFunction(at, function with { Inputs = [] }, Registry);
        var read = GraphFile.Read(GraphFile.Write(without.Graph));
        var body = Assert.IsType<Selector>(read.Functions[0].Body[0].Arguments["edges"]);
        Assert.IsType<Missing>(body.Of);
        Assert.IsType<Missing>(Assert.IsType<Selector>(Assert.IsType<Core.Selection.OfStep>(body.Steps!.Steps[0]).Faces).Of);

        // And the Of chosen in the inspector: the faces inside are of the shape chosen, both owed anew.
        var chosen = Commands.SelectOf(at, Registry, rounded.Id, "edges", plate.Id);
        var now = Assert.IsType<Selector>(chosen.Graph[rounded.Id].Arguments["edges"]);
        Assert.Equal(new NodeReference(plate.Id), Assert.IsType<Selector>(Assert.IsType<Core.Selection.OfStep>(now.Steps!.Steps[0]).Faces).Of);
        Assert.True(Assert.IsType<Selector>(Assert.IsType<Core.Selection.OfStep>(now.Steps!.Steps[0]).Faces).IsOwed);
    }

    private sealed class GraphComparer : IEqualityComparer<Graph>
    {
        public bool Equals(Graph? x, Graph? y) => GraphFile.Write(x!) == GraphFile.Write(y!);

        public int GetHashCode(Graph obj) => 0;
    }

    [Fact]
    public async Task The_driven_graph_works_and_every_selector_in_it_remembers_what_it_selects()
    {
        var graph = await Sel.Filled(Driven());
        GraphFile.Read(GraphFile.Write(graph));
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        Assert.All(graph.Nodes, n => Assert.False(results[n.Id] is ErrorValue, $"{n.Name ?? n.Operation}: {results[n.Id].Summary}"));
        Assert.All(graph.Nodes.Where(n => n.Operation != "op.join"), n => Assert.Empty(results[n.Id].Warnings));
        // In the graph, in the loop's body and in the function's body: none is left owed.
        Assert.Equal(3, Selectors.All(graph).Count());
        // Each remembers: outside every block its expect, inside a loop or a function a case for each pass and call (C14).
        Assert.All(Selectors.All(graph), found => Assert.True(found.Selector.Expect is not null || !found.Selector.Cases.IsEmpty, $"{found.Place} remembers nothing"));
        // The loop's last pass's case: the top after one pass has raised it a millimetre, at 11, not the plate's 10. (Where along it is the
        // middle of its outline, which its rounded corners put a little off the plate's.)
        Assert.Equal(11, Selectors.All(graph).Single(found => graph.Find(found.Place.Node)!.Node.Name == "pass").Selector.Cases.Entries.Last().Value.Expect.Around.Centre[2]);
    }

    [Fact]
    public async Task The_merged_graph_works_and_each_merged_operation_gives_what_it_was_given()
    {
        var graph = await Sel.Filled(Merged());
        GraphFile.Read(GraphFile.Write(graph));
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        foreach (var node in graph.Nodes)
        {
            Assert.False(results[node.Id] is ErrorValue, $"{node.Name ?? node.Operation}: {results[node.Id].Summary}");
            Assert.Empty(results[node.Id].Warnings);
        }

        ValueKind Kind(string name) => results[graph.Nodes.Single(n => n.Name == name).Id].Kind;
        Assert.Equal(ValueKind.Sketch, Kind("moved"));
        Assert.Equal(ValueKind.Sketch, Kind("profile"));
        Assert.Equal(ValueKind.Sketch, Kind("grown"));
        Assert.Equal(ValueKind.Part, Kind("drilled"));
        Assert.Equal(ValueKind.Part, Kind("raised"));
        Assert.Equal(ValueKind.Part, Kind("trimmed"));
        Assert.Equal(ValueKind.Sketch, Kind("perforated"));
    }

    [Fact]
    public async Task The_selected_graph_works_and_has_each_of_the_four_operations_and_both_selector_nodes()
    {
        var graph = await Sel.Filled(Selected());
        GraphFile.Read(GraphFile.Write(graph));
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        Assert.All(graph.Nodes, n => Assert.False(results[n.Id] is ErrorValue, $"{n.Name ?? n.Operation}: {results[n.Id].Summary}"));
        // The solids are joined apart, which is said; no selector warns: each remembers what it selected.
        Assert.All(graph.Nodes.Where(n => n.Operation != "op.join"), n => Assert.Empty(results[n.Id].Warnings));
        Assert.Subset(graph.Nodes.Select(n => n.Operation).ToHashSet(), new HashSet<string> { "op.fillet", "op.chamfer", "op.shell", "op.draft", "select.edges", "select.faces" });
    }

    [Fact]
    public async Task The_planed_graph_works()
    {
        var graph = Planed();
        GraphFile.Read(GraphFile.Write(graph));
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        Assert.All(graph.Nodes, n => Assert.False(results[n.Id] is ErrorValue, $"{n.Name ?? n.Operation}: {results[n.Id].Summary}"));
    }

    [Fact]
    public async Task The_derived_graph_works()
    {
        var graph = await Sel.Filled(Derived());
        GraphFile.Read(GraphFile.Write(graph));
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        Assert.All(graph.Nodes, n => Assert.False(results[n.Id] is ErrorValue, $"{n.Name ?? n.Operation}: {results[n.Id].Summary}"));
    }

    [Fact]
    public async Task The_program_graph_works_and_has_an_if_a_group_a_loop_a_list_and_a_function()
    {
        var graph = Program();
        GraphFile.Read(GraphFile.Write(graph));
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        Assert.All(graph.Nodes, n => Assert.False(results[n.Id] is ErrorValue, $"{n.Name ?? n.Operation}: {results[n.Id].Summary}"));
        var operations = graph.EveryNode().Select(n => n.Operation).ToHashSet();
        Assert.Subset(operations, new HashSet<string> { Flow.If, Flow.Group, Flow.Repeat, Flow.List, "fn.hole" });
    }

    [Theory]
    [MemberData(nameof(Graphs))]
    public async Task After_any_add_delete_duplicate_move_or_paste_no_node_uses_something_different_unsaid(string name)
    {
        // Each graph as the app holds one: every selector with what it selected when made (D6), which the store fills
        // at the first good result. Without it every selector would warn that it remembers nothing, and the first tool
        // to settle the graph would fill them all, which is no edit's doing.
        var evaluator = new Evaluator();
        var graph = await Sel.Filled(GraphOf(name), evaluator);
        var before = await evaluator.Evaluate(graph, TestContext.Current.CancellationToken);
        var start = AppState.Empty with { Graph = graph };
        var (edits, compared, undos, putBacks, tooled) = (0, 0, 0, 0, 0);
        var (moved, spliced, pasted, refused, reasoned) = (0, 0, 0, 0, 0);
        var (heads, middles, tails) = (0, 0, 0); // runs moved whole, by the node held
        var failures = new List<string>();

        // Every node, in the graph and its functions' bodies. What is inside a sketch is its drawing, edited in sketch
        // mode: only what something else in it uses is deleted here (a point a constraint holds, a dimension another names).
        var uses = new Dependencies(graph);
        foreach (var node in Tree.AllNodes(graph))
        {
            var place = graph.Find(node.Id)!;
            var at = start with { Selected = node.Id, Editing = place.Function?.Id };
            var label = $"{name}, {node.Name ?? Tree.Label(graph, node.Id)} ({node.Operation})";
            var sketch = Tree.SketchOf(graph, node.Id);
            var inSketch = sketch is not null;
            if (inSketch && !uses.UsedBy(node.Id).Any(u => u != sketch))
            {
                continue;
            }

            // A delete is asked about first, when it changes anything else: the question is where it is said.
            var plan = Deleting.Plan(graph, Registry, node.Id)!;
            await Check($"delete {label}", Commands.DeleteNode(at, node.Id, Registry), deleted: node.Id,
                        question: plan.Asks ? Deleting.Question(graph, Registry, plan) : "");
            if (inSketch)
            {
                continue;
            }

            await Check($"duplicate {label}", Commands.Duplicate(at, Registry, node.Id), copied: node.Id);
            foreach (var kind in Kinds)
            {
                var added = Commands.AddNode(at, Registry, kind);
                await Check($"add {kind} after {label}", added);
                await PutBacks($"add {kind} after {label}", added);
                if (node.Operation != Flow.Sketch)
                {
                    foreach (var block in node.Blocks)
                    {
                        await Check($"add {kind} into {block.Name} of {label}", Commands.AddInto(at, Registry, kind, node.Id, block.Name));
                    }
                }
            }

            // A Boolean's Swap, from the graph as it is (what took the old target's place, if anything, is found by
            // rule 3's account; here there is none, so only the new target's place is taken).
            if (Commands.Swappable(Commands.OperationOf(graph, Registry, node.Operation)) is not null)
            {
                await Check($"swap {label}", Commands.Swap(at, Registry, node.Id), about: [node.Id]);
            }

            // A switch's cases, removed and added: removing is asked, adding said.
            if (node.Operation == Flow.Switch)
            {
                foreach (var block in node.Blocks.Where(b => b.Name.StartsWith(Flow.CasePrefix, StringComparison.Ordinal)))
                {
                    var removal = Deleting.PlanCase(graph, Registry, node.Id, block.Name)!;
                    await Check($"remove {block.Name} of {label}", Commands.RemoveBlock(at, node.Id, block.Name, Registry), gone: block.Nodes.SelectMany(Deleting.Inside).ToHashSet(),
                                question: removal.Asks ? Deleting.Question(graph, Registry, removal) : "");
                }

                await Check($"add a case to {label}", Commands.AddCase(at, node.Id, "new"));
            }

            // The assistants' tools, on a workspace of their own: what they reply is what is said.
            await Tools(label, node);

            // Moved everywhere it can go, both ways; and pasted after every node.
            await Moving(label, node, at);
            await Pasting(label, node);
        }

        // Each function's inputs, removed one at a time: asked where a call gives it, said always.
        foreach (var function in graph.Functions)
        {
            foreach (var input in function.Inputs)
            {
                var without = function with { Inputs = [.. function.Inputs.Where(i => i != input)] };
                var removal = Commands.PlanFunction(graph, Registry, without)!;
                await Check($"remove {function.Name}'s input {input.Name}", Commands.SetFunction(start, without, Registry),
                            question: removal.Asks ? Deleting.Question(graph, Registry, removal) : null);
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} of {edits} edits changed something unsaid:\n{string.Join("\n", failures.Take(40))}");
        Assert.True(edits > 30 && compared > edits, $"{name}: only {edits} edits, {compared} nodes compared.");
        // How much was covered, in the test's output (dotnet test --logger "console;verbosity=detailed").
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{name}: {edits} edits ({tooled} by the assistants' tools; {moved} plain moves, {spliced} splices, {pasted} pastes, {refused} moves refused, {reasoned} plain ones checked for a reason), " +
            $"{compared} node results compared, {undos} undone and redone, {putBacks} put back.");
        // The constrained link has nothing to splice: its sketch and its extrusion each make something of their own.
        Assert.True(moved > 0 && pasted > 0 && (spliced > 0 || name == "constrained-link"), $"{name}: {moved} moves, {spliced} splices, {pasted} pastes.");
        TestContext.Current.TestOutputHelper?.WriteLine($"{name}: runs moved whole by their head {heads}, middle {middles} and tail {tails} times.");
        // Every graph with a run of two or more has it moved, not just tried, by its head and its tail, and one of three or
        // more by its middle: a move counts once it has happened. A graph whose runs have nowhere to go is named, with
        // why, and held to that: none of them moves, so the list can't outlive its reason.
        var runs = Tree.AllNodes(graph).Where(n => Tree.SketchOf(graph, n.Id) is null).Select(n => Moves.Run(graph, n.Id).Count).DefaultIfEmpty(1).Max();
        if (RunsStayPut.TryGetValue(name, out var stay) && !stay.Middle)
        {
            Assert.True(heads + middles + tails == 0, $"{name} is said to have no run that can move ({stay.Why}), but runs moved by their head {heads}, middle {middles}, tail {tails} times.");
        }
        else if (stay.Middle)
        {
            Assert.True(heads > 0 && tails > 0 && middles == 0, $"{name} is said to have no run with a middle that can move ({stay.Why}), but runs moved by their head {heads}, middle {middles}, tail {tails} times.");
        }
        else
        {
            Assert.True(runs < 2 || (heads > 0 && tails > 0 && (runs < 3 || middles > 0)),
                        $"{name}: runs of up to {runs}, moved by their head {heads}, middle {middles}, tail {tails} times.");
        }

        async Task Check(string edit, AppState after, NodeId? deleted = null, string? question = null, string? words = null,
                         IReadOnlyCollection<NodeId>? about = null, IReadOnlySet<NodeId>? gone = null, AppState? from = null,
                         IReadOnlyCollection<NodeId>? moved = null, NodeId? copied = null)
        {
            edits++;
            Assert.NotSame(graph, after.Graph);
            IReadOnlyList<string> problems;
            int nodes;
            try
            {
                (problems, nodes) = await Problems(graph, before, evaluator, after, deleted, question, words, about, gone, moved, copied);
            }
            catch (Exception e) when (e is not Xunit.Sdk.XunitException)
            {
                // What the sweep was doing when it couldn't go on, so a failure deep in a measure names its edit.
                throw new Xunit.Sdk.XunitException($"{name}, {edit}: {e.Message}");
            }

            compared += nodes;
            failures.AddRange(problems.Select(p => $"{edit}: {p}"));

            // Undone, the graph is exactly as it was, with what was said of it; redone, exactly as the edit left it, and
            // what it said is said again.
            var undone = Commands.Undo(after);
            var origin = from ?? start;
            if (!ReferenceEquals(undone.Graph, origin.Graph) || !ReferenceEquals(undone.Told, origin.Told))
            {
                failures.Add($"{edit}: undo doesn't bring back the graph before, with what was said of it.");
            }

            var redone = Commands.Redo(undone);
            if (!ReferenceEquals(redone.Graph, after.Graph) || !ReferenceEquals(redone.Told, after.Told))
            {
                failures.Add($"{edit}: redo doesn't bring back the graph the edit made, with what it said.");
            }

            undos++;
        }

        // Each input an add said it changed, put back from what was said: only that input changes, and what is left said
        // is still true.
        async Task PutBacks(string edit, AppState added)
        {
            if (added.Told is not { Node: not null, Copy: false } told)
            {
                return;
            }

            foreach (var (label, changes) in Telling.Labels(added.Graph, Registry, told.Changes))
            {
                var back = Commands.PutBack(added, Registry, changes[0].Node, [.. changes.Select(c => c.Parameter)]);
                var wrong = changes.Where(c => !Equals(back.Graph[c.Node].Arguments.GetValueOrDefault(c.Parameter), c.Was)).ToList();
                if (wrong.Count > 0)
                {
                    failures.Add($"{edit}, put back {label}: {Called(back.Graph, wrong[0].Node)}'s {wrong[0].Parameter} isn't what it was.");
                }

                var others = References.Changed(added.Graph, back.Graph).Where(n => n != changes[0].Node).ToList();
                if (others.Count > 0)
                {
                    failures.Add($"{edit}, put back {label}: {Called(back.Graph, others[0])} changed too.");
                }

                failures.AddRange(Untrue(back).Select(p => $"{edit}, put back {label}: {p}"));
                try
                {
                    GraphFile.Read(GraphFile.Write(back.Graph));
                }
                catch (GraphFileException e)
                {
                    failures.Add($"{edit}, put back {label}: the graph can't be saved: {e.Message}");
                }

                if (!ReferenceEquals(Commands.Undo(back).Graph, added.Graph))
                {
                    failures.Add($"{edit}, put back {label}: undo doesn't bring back the graph before.");
                }

                putBacks++;
            }
        }

        // Every place a node can be moved to, plainly and spliced, and the keys' steps (F4).
        async Task Moving(string label, Node node, AppState at)
        {
            var place = graph.Find(node.Id)!;
            // A run moves whole (owner, 20 November 2026): each node of one moved with its run, by its head, its middle
            // or its tail, as well as alone, as the assistants' move takes it. A node in no run is moved both ways too:
            // the app's step takes it past the whole of a run in its way, the assistants' past one node.
            var run = Moves.Run(graph, node.Id);
            foreach (var mode in new[] { MoveMode.Carry, MoveMode.Run, MoveMode.Splice })
            {
                // Each with where the node alone would go (null where there is nowhere: first already, no block above).
                var outcomes = new List<(string What, MoveOutcome Outcome, Slot? Alone)>();
                foreach (var slot in Slots(graph, node.Id))
                {
                    outcomes.Add(($"to {Where(slot)}", Moves.Into(at, node.Id, slot, mode), slot));
                }

                var (owner, block) = place.Owners.Count > 0 ? ((NodeId?)place.Owners[^1].Owner.Id, place.Owners[^1].Block) : (null, null);
                var above = place.Index > 0 && place.Nodes[place.Index - 1].Blocks.Count > 0 ? place.Nodes[place.Index - 1] : null;
                var outer = owner is { } o ? graph.Find(o) : null;
                outcomes.Add(("one up", Moves.Step(at, node.Id, -1, mode), place.Index > 0 ? new Slot(owner, block, place.Index - 1) : null));
                outcomes.Add(("one down", Moves.Step(at, node.Id, 1, mode), place.Index + 1 < place.Nodes.Count ? new Slot(owner, block, place.Index + 2) : null));
                outcomes.Add(("in", Moves.In(at, node.Id, mode), above is null ? null : new Slot(above.Id, above.Blocks[^1].Name, above.Blocks[^1].Nodes.Count)));
                outcomes.Add(("out", Moves.Out(at, node.Id, mode),
                    outer is null ? null : new Slot(outer.Owners.Count > 0 ? outer.Owners[^1].Owner.Id : null, outer.Owners.Count > 0 ? outer.Owners[^1].Block : null, outer.Index + 1)));
                foreach (var (what, outcome, alone) in outcomes)
                {
                    var edit = $"{mode switch { MoveMode.Carry => "move", MoveMode.Run => "move the run of", _ => "splice" }} {label} {what}";
                    if (!outcome.Moved || ReferenceEquals(outcome.State.Graph, at.Graph))
                    {
                        refused++;
                        if (!outcome.Moved && string.IsNullOrWhiteSpace(outcome.Refused))
                        {
                            failures.Add($"{edit}: refused without saying why.");
                        }

                        // A refused plain move must have had a reason: the node moved there alone, every reference kept
                        // meaning what it meant where a path can say it, would lose a reference, leave one its node can't
                        // see (above all, a node above what it uses), change an input or what a block gives, or break a
                        // sketch's rules. Moved alone and harmless, nothing needed carrying and the refusal was wrong.
                        if (mode == MoveMode.Carry && !outcome.Moved && alone is { } to)
                        {
                            reasoned++;
                            if (Harmless(graph, node.Id, to) is { } why)
                            {
                                failures.Add($"{edit}: refused (\"{outcome.Refused}\"), though {why}.");
                            }
                        }

                        continue;
                    }

                    // A plain move changes no input, ever, whether of the node or of its run; what any move changes is
                    // asked first.
                    if (mode != MoveMode.Splice && References.InputsChanged(graph, outcome.State.Graph) is { Count: > 0 } inputs)
                    {
                        failures.Add($"{edit}: a plain move changed what {Called(outcome.State.Graph, inputs[0])} uses.");
                    }

                    // A run moved stays whole and in its order, and every node of it is said to have moved with it.
                    if (mode == MoveMode.Run)
                    {
                        var landed = outcome.State.Graph.Find(run[0]) is { } head
                            ? head.Nodes.Skip(head.Index).Take(run.Count).Select(n => n.Id).ToList() : [];
                        if (!landed.SequenceEqual(run))
                        {
                            failures.Add($"{edit}: its run didn't move whole, in its order.");
                        }

                        if (run.Any(r => r != node.Id && !outcome.Carried.Contains(r)))
                        {
                            failures.Add($"{edit}: not every node of its run is said to have moved.");
                        }

                        if (run.Count > 1)
                        {
                            _ = run[0] == node.Id ? heads++ : run[^1] == node.Id ? tails++ : middles++;
                        }
                    }

                    if (References.Changed(graph, outcome.State.Graph).Count > 0 && outcome.Question is null)
                    {
                        failures.Add($"{edit}: it changes what a node uses, or what a block gives, and isn't asked.");
                    }

                    await Check(edit, outcome.State, words: outcome.Question ?? "", from: at, moved: [node.Id, .. outcome.Carried]);
                    _ = mode != MoveMode.Splice ? moved++ : spliced++;
                }
            }
        }

        // The node copied, and pasted after every node, and at the end of the graph (F4).
        async Task Pasting(string label, Node node)
        {
            if (Clip.Of(graph, node.Id) is not { } clip)
            {
                return;
            }

            var targets = Tree.AllNodes(graph).Where(t => Tree.SketchOf(graph, t.Id) is null).Select(t => (NodeId?)t.Id).Append(null);
            foreach (var target in targets)
            {
                var at = start with { Selected = target, Editing = target is { } t ? graph.Find(t)!.Function?.Id : null };
                var (after, why) = Commands.Paste(at, Registry, clip);
                if (why is not null)
                {
                    refused++;
                    continue;
                }

                await Check($"paste {label} after {(target is { } x ? Called(graph, x) : "the end")}", after, from: at, copied: node.Id);
                pasted++;
            }
        }

        // The assistants' add, delete, duplicate and set on a node, each on its own copy of the graph: no question is
        // asked, and the reply is where what changed is said.
        async Task Tools(string label, Node node)
        {
            if (graph.Find(node.Id)!.Owners.Any(o => o.Owner.Operation == Flow.Sketch))
            {
                return;
            }

            var address = Assist.Addresses.Of(graph, node.Id);
            async Task Call(string what, Func<Assist.AssistantTools, Task<string>> call, NodeId? deleted = null, IReadOnlyCollection<NodeId>? about = null,
                            NodeId? copied = null)
            {
                // The sweep's evaluator, shared: a workspace of its own would work the whole graph out again from nothing, twice
                // for every call, which was most of the tools' time.
                var w = new Assist.FileWorkspace(graph, evaluator: evaluator);
                var tools = new Assist.AssistantTools(w);
                var at = w.State;
                string reply;
                try
                {
                    reply = await call(tools);
                }
                catch (Assist.AssistException)
                {
                    Assert.Same(graph, w.State.Graph); // refused: nothing changed
                    return;
                }

                if (!ReferenceEquals(graph, w.State.Graph))
                {
                    await Check($"the tools' {what} {label}", w.State, deleted, question: "", words: reply, about: about, from: at, copied: copied);
                    tooled++;
                }
            }

            await Call("delete", t => t.Delete(address, TestContext.Current.CancellationToken), deleted: node.Id);
            foreach (var how in new[] { "up", "down", "in", "out" })
            {
                // The assistants' move is the plain move: it never changes an input, and its reply says what moved with it.
                await Call($"move {how}", t => t.Move(address, how, TestContext.Current.CancellationToken));
            }

            await Call("duplicate", t => t.Duplicate(address, TestContext.Current.CancellationToken), copied: node.Id);
            foreach (var kind in new[] { "op.fillet", "op.cut", "part.cylinder" })
            {
                await Call($"add {kind} after", t => t.Add(kind, after: address, cancellationToken: TestContext.Current.CancellationToken));
            }

            // set: an input of the node given the node before it, where it takes one (a plain reference: rule 3 doesn't run).
            var operation = Commands.OperationOf(graph, Registry, node.Operation);
            if (operation?.Lead is { } lead && Tree.Before(graph, node.Id) is { } before)
            {
                await Call($"set {lead.Name} of", t => t.Set(address, new Dictionary<string, string> { [lead.Name] = "@" + Assist.Addresses.Of(graph, before) }, TestContext.Current.CancellationToken),
                           about: [node.Id]);
            }
        }
    }

    /// <summary>Every place a node could be moved to among the nodes it is with (the graph's, or its function's): every
    /// index of the top block and of every block in it, but its own blocks.</summary>
    private static IEnumerable<Slot> Slots(Graph graph, NodeId id)
    {
        var place = graph.Find(id)!;
        var top = place.Function?.Body ?? graph.Nodes;
        var own = Deleting.Inside(place.Node);
        for (var i = 0; i <= top.Count; i++)
        {
            yield return new Slot(null, null, i);
        }

        foreach (var owner in new Graph(top).AllNodes().Where(n => !own.Contains(n.Id)))
        {
            foreach (var block in owner.Blocks)
            {
                for (var i = 0; i <= block.Nodes.Count; i++)
                {
                    yield return new Slot(owner.Id, block.Name, i);
                }
            }
        }
    }

    /// <summary>
    /// Null if moving a node alone to a slot (its index as among the nodes there now) would do harm a plain move must
    /// refuse; else what shows it wouldn't. Harm: a reference that can't be written to reach what it reached, one its
    /// node couldn't see (one below it among them), an input that would mean something else, a block giving something
    /// else, or a sketch's rules broken. Worked out here, apart from the move's own code, by the graph's plainest edits.
    /// </summary>
    private static string? Harmless(Graph graph, NodeId id, Slot slot)
    {
        var place = graph.Find(id)!;
        var node = place.Node;
        var owner = place.Owners.Count > 0 ? place.Owners[^1].Owner.Id : (NodeId?)null;
        var block = place.Owners.Count > 0 ? place.Owners[^1].Block : null;
        var index = slot.Owner == owner && slot.Block == block && slot.Index > place.Index ? slot.Index - 1 : slot.Index;
        if (slot.Owner == owner && slot.Block == block && index == place.Index)
        {
            return null; // where it is already
        }

        var without = graph.Remove(id);
        var alone = slot.Owner is { } o ? without.InsertInto(o, slot.Block!, index, node)
            : place.Function is { } f ? without.InsertIntoFunction(f.Id, index, node) : without.Insert(index, node);
        var (moved, lost) = References.Rewrite(graph, alone);
        if (lost.Count > 0 || Moves.Invalid(moved) is not null || References.InputsChanged(graph, moved).Count > 0 || Moves.Owners(graph, moved, Registry).Count > 0)
        {
            return null;
        }

        return "moved there alone it keeps every input, every block's result, and every node below what it uses";
    }

    private static string Where(Slot slot) => slot.Owner is null ? $"the top, at {slot.Index}" : $"{slot.Block} of {slot.Owner.Value.Value}, at {slot.Index}";

    [Fact]
    public async Task The_checks_catch_an_edit_that_changes_something_and_says_nothing()
    {
        // The same checks, turned on edits that are wrong on purpose. Each must be caught, or the sweep proves nothing.
        var graph = Examples.Bracket();
        var evaluator = new Evaluator();
        var before = await evaluator.Evaluate(graph, TestContext.Current.CancellationToken);
        var (plate, corners) = (graph.Nodes[0], graph.Nodes[1]);
        var at = AppState.Empty with { Graph = graph, Selected = plate.Id };
        async Task<List<string>> Of(AppState after, NodeId? deleted = null, string? question = null) =>
            (await Problems(graph, before, evaluator, after, deleted, question)).Problems;

        // A step added under the plate takes its place for the corners' fillet: said, it passes; unsaid, it is caught twice
        // over, by what the fillet uses and by every result that changed down the chain.
        var added = Sel.Ruled(Commands.AddNode(at, Registry, "op.chamfer")); // its top edges chosen (D7 chooses none)
        Assert.Empty(await Of(added));
        var unsaid = await Of(added with { Told = null });
        Assert.Contains(unsaid, p => p.EndsWith("uses something different, and it wasn't said.", StringComparison.Ordinal));
        Assert.Contains(unsaid, p => p.EndsWith("and nothing said so.", StringComparison.Ordinal));

        // "The node above", as it once was: a node put between two others hands the one below something else, in silence.
        var cylinder = Node.Create("part.cylinder", 1);
        var arguments = corners.Arguments.SetItem("edges", Sel.In(corners) with { Of = new NodeReference(cylinder.Id) });
        var relinked = graph.InsertAfter(plate.Id, cylinder).Replace(corners with { Arguments = arguments });
        Assert.Contains(await Of(at with { Graph = relinked }), p => p.EndsWith("uses something different, and it wasn't said.", StringComparison.Ordinal));

        // The last node of a block changed in silence: the review's find. A hole plate's loop given another last node.
        var program = Program();
        var programBefore = await evaluator.Evaluate(program, TestContext.Current.CancellationToken);
        var loop = program.Nodes[3];
        var grown = program.InsertInto(loop.Id, "body", loop.Blocks[0].Nodes.Count, Node.Create("part.box", 1));
        var silent = (await Problems(program, programBefore, evaluator, AppState.Empty with { Graph = grown }, null, null)).Problems;
        Assert.Contains(silent, p => p.StartsWith("drilled uses something different", StringComparison.Ordinal));
        Assert.Contains(silent, p => p.StartsWith("drilled changed from", StringComparison.Ordinal));

        // A delete that leaves a reference to what it deleted: such a graph can't be saved.
        Assert.Contains(await Of(at with { Graph = graph.Remove(plate.Id) }, plate.Id, ""), p => p.StartsWith("the graph can't be saved", StringComparison.Ordinal));

        // A delete that hands its users on without a question.
        var deleted = Commands.DeleteNode(at with { Selected = corners.Id }, corners.Id, Registry);
        Assert.Contains(await Of(deleted, corners.Id, ""), p => p.StartsWith("not asked, though it changes something", StringComparison.Ordinal));
        // And a question that names none of them.
        Assert.Contains(await Of(deleted, corners.Id, "Delete it?"), p => p.Contains("doesn't name it", StringComparison.Ordinal));

        // What is said must be true: an account naming the fillet as now using the chamfer, where it doesn't.
        var untrue = added with { Graph = added.Graph.Replace(added.Graph[corners.Id].WithArgument("edges", Sel.In(added.Graph[corners.Id]) with { Of = new NodeReference(plate.Id) })) };
        Assert.Contains(await Of(untrue), p => p.StartsWith("it says corners's edges is now", StringComparison.Ordinal) || p.Contains("and it isn't.", StringComparison.Ordinal));

        // A plain move refused for no reason: moved alone, a node nothing uses and that uses nothing harms nothing, and the
        // check says so; one moved below what uses it is harm, and the check finds the reason.
        var (a, b) = (Node.Create("part.box", 1), Node.Create("part.box", 1));
        Assert.NotNull(Harmless(Graph.Of(a, b), b.Id, new Slot(null, null, 0)));
        Assert.Null(Harmless(graph, plate.Id, new Slot(null, null, 2)));

        // A switch's case removed in silence: the review of F3b's find.
        var switched = Switched();
        var switchedBefore = await evaluator.Evaluate(switched, TestContext.Current.CancellationToken);
        var choice = switched.EveryNode().Single(n => n.Name == "chosen");
        var removed = Commands.RemoveBlock(AppState.Empty with { Graph = switched }, choice.Id, Flow.CasePrefix + "a", Registry) with { Told = null };
        var quiet = (await Problems(switched, switchedBefore, evaluator, removed, null, null, gone: choice.Blocks[0].Nodes.SelectMany(Deleting.Inside).ToHashSet())).Problems;
        Assert.Contains(quiet, p => p.StartsWith("chosen changed from", StringComparison.Ordinal));
    }

    /// <summary>
    /// What an edit changed without saying, and how many nodes' results were compared: the three checks of this class,
    /// and that what was said is true of the graph the edit left.
    /// </summary>
    /// <param name="graph">The graph before the edit.</param>
    /// <param name="before">Its results.</param>
    /// <param name="evaluator">What works the results out (kept across edits, for its cache).</param>
    /// <param name="after">The state after the edit, with what it reported.</param>
    /// <param name="deleted">The node deleted, if the edit was a delete.</param>
    /// <param name="question">For a delete: the question asked first, or "" if none was; for an assistant's tool, "".</param>
    /// <param name="words">What the maker or the assistant reads afterwards, where it isn't what the app says (a tool's
    /// reply).</param>
    /// <param name="about">Nodes the edit was about, which may use something else unsaid (the node set, swapped or put
    /// back).</param>
    /// <param name="gone">Every node the edit removed (a case's nodes), as well as <paramref name="deleted"/>.</param>
    /// <param name="moved">The nodes a move moved.</param>
    /// <param name="copied">For a duplicate or a paste: the node copied, whose copy is the edit's new node.</param>
    private static async Task<(List<string> Problems, int Compared)> Problems(Graph graph, IReadOnlyDictionary<NodeId, Value> before, Evaluator evaluator, AppState after,
                                                                              NodeId? deleted, string? question, string? words = null,
                                                                              IReadOnlyCollection<NodeId>? about = null, IReadOnlySet<NodeId>? gone = null,
                                                                              IReadOnlyCollection<NodeId>? moved = null, NodeId? copied = null)
    {
        var failures = new List<string>();

        // 1. It saves, and opens again.
        try
        {
            GraphFile.Read(GraphFile.Write(after.Graph));
        }
        catch (GraphFileException e)
        {
            return ([$"the graph can't be saved: {e.Message}"], 0);
        }

        // 1a. Every selector written inside another's step (an "of" step's faces) still selects of the outer one's shape:
        // an edit that follows or replaces references reaches them at any depth (the review of F7 found a splice that
        // moved only the outer one, so the node failed).
        foreach (var (node, outer, inner) in Nests(after.Graph))
        {
            if (!Core.Operations.Literals.Same(outer.Of, inner.Of) && !(outer.Of is Missing && inner.Of is Missing))
            {
                failures.Add($"{Called(after.Graph, node)}'s selector selects of {outer.Of}, but the faces inside its step of {inner.Of}.");
            }
        }

        // 1b. A selector outside every loop and function that remembered what it selected before the edit (the maker's,
        // not only as made: C14) still does: an edit keeps it, or the maker would see a selection the graph never checked.
        // Inside a block a selector that just entered one remembers nothing until the run reaching each pass or call pays
        // it, noted as not checked yet (C14, the code review of 3 December 2026), so that is what the results below are
        // judged by: the graph as the store pays it.
        var remembered = Selectors.All(graph).Where(found => found.Selector.Expect is not null || found.Selector.Cases.Entries.Any(e => !e.Value.AsMade))
                                  .Select(found => found.Place.Written).ToHashSet();
        // A copy's node is checked as its original: a copy keeps what its original remembered (C14).
        var originals = copied is { } of && after.Told?.Node is { } copyOf && graph.Find(of) is { } originalAt && after.Graph.Find(copyOf) is { } copyAt
            ? Deleting.Inside(copyAt.Node).Zip(Deleting.Inside(originalAt.Node)).ToDictionary(p => p.First, p => p.Second)
            : new Dictionary<NodeId, NodeId>();
        foreach (var found in Selectors.All(after.Graph))
        {
            var was = found.Place.Written with { Node = originals.GetValueOrDefault(found.Place.Node, found.Place.Node) };
            if (Selectors.Outside(after.Graph, found.Place, found.Selector) && remembered.Contains(was))
            {
                failures.Add($"{Called(after.Graph, found.Place.Node)}'s {found.Place.Path} remembered what it selected, and the edit left it owed.");
            }
        }

        // What the edit reported by name: an input changed or left missing, an owner whose result changed, a switch
        // whose case was added or removed. An account kept from before the edit isn't this edit's.
        var told = after.Told;
        var reported = new HashSet<NodeId>();
        foreach (var change in told?.Inputs ?? [])
        {
            reported.Add(change.Node);
        }

        foreach (var owner in told?.Owners.Select(o => o.Owner).OfType<NodeId>() ?? [])
        {
            reported.Add(owner);
        }

        if (told?.Case?.Switch is { } @switch)
        {
            reported.Add(@switch);
        }

        // Reported in words: each is named in what the maker reads, the question before a delete or the message after an
        // add or a duplicate, or the tool's reply. (A node with no name is called by its place, as it was before a delete.)
        var said = words ?? (question is { Length: > 0 } ? question : told is null ? "" : Telling.Text(after.Graph, Registry, told) ?? "");
        foreach (var node in reported)
        {
            var called = Called(question is { Length: > 0 } ? graph : after.Graph, node);
            // A tool's reply names a node by its address, with its name ("4 (rounded)"), and may start a sentence with it; so may
            // a question, with a sketch's node as the sketch calls it ("The length of left's value will be missing").
            var address = words is null || after.Graph.Find(node) is null ? null : Assist.Addresses.Of(after.Graph, node);
            var capital = char.ToUpperInvariant(called[0]) + called[1..];
            if (!said.Contains(called, StringComparison.Ordinal) &&
                !((words is not null || question is { Length: > 0 }) && said.Contains(capital, StringComparison.Ordinal)) &&
                !(words is not null && address is not null && said.Contains(address, StringComparison.Ordinal)))
            {
                failures.Add($"{called} is changed, and \"{said}\" doesn't name it.");
            }
        }

        // A function isn't a node: one whose result changed is reported by its name.
        foreach (var function in told?.Owners.Select(o => o.Function).OfType<string>() ?? [])
        {
            if (!said.Contains(graph.Function(function)!.Name, StringComparison.Ordinal))
            {
                failures.Add($"the function {function} gives something else, and \"{said}\" doesn't name it.");
            }
        }

        if (question is not null && words is null && (question.Length > 0) != (reported.Count > 0 || told?.Owners.Count > 0))
        {
            failures.Add($"{(question.Length > 0 ? "asked, with nothing to ask about" : "not asked, though it changes something")}: \"{question}\".");
        }

        // What was said is true: each input it names is what it says it now is.
        failures.AddRange(Untrue(after));

        // 2. Every node that uses something different is one of those, or one the edit was about.
        foreach (var changed in References.Changed(graph, after.Graph))
        {
            if (!reported.Contains(changed) && about?.Contains(changed) != true)
            {
                failures.Add($"{Called(after.Graph, changed)} uses something different, and it wasn't said.");
            }
        }

        // 3. Every node whose result changed is one of those, or follows from one.
        // A node moved, and what is in it, gives what it gives where it now is (in a branch not taken, nothing): that is
        // the move itself, which the maker made, not a change to another node.
        var follows = Follows(after.Graph, [.. reported, .. about ?? [], .. (moved ?? []).SelectMany(m => after.Graph.Find(m) is { } p ? Deleting.Inside(p.Node) : [])], told?.Node, told?.Owners.Select(o => o.Function).OfType<string>().ToList() ?? []);
        // As the store pays it (1b): a pass or call's selection is checked once it remembers one.
        var results = await evaluator.Evaluate(await Sel.Filled(after.Graph, evaluator), TestContext.Current.CancellationToken);
        var compared = 0;
        foreach (var (id, was) in before)
        {
            if (id == deleted || gone?.Contains(id) == true || !results.TryGetValue(id, out var now) || graph.Find(id) is not { Function: null })
            {
                continue; // gone with the delete (a node inside it), or not a node of the graph itself
            }

            compared++;
            if (Measure(was) != Measure(now) && !follows.Contains(id))
            {
                failures.Add($"{Called(after.Graph, id)} changed from {Measure(was)} to {Measure(now)}, and nothing said so.");
            }
        }

        // 4. A copy (a duplicate or a paste) gives what its original gave, node for node, unless what makes the difference
        // was said: an input of the copy taken away (a missing input, which says why) and what follows from it. The nodes
        // above compare only what was there before the edit, so without this a copy whose reference was kept but came to
        // mean something else where it landed (the review of F4's find: a node pasted out of the if it worked inside)
        // would give another result in silence.
        if (copied is { } source && told?.Node is { } made && graph.Find(source) is { } original && after.Graph.Find(made) is { } copy)
        {
            var pairs = Deleting.Inside(original.Node).Zip(Deleting.Inside(copy.Node)).ToList();
            var explained = Follows(after.Graph, [.. told.Missing.Select(c => c.Node).Where(n => pairs.Any(p => p.Second == n))], null, []);
            // A block whose owner fails for what was taken away doesn't run what is in it.
            explained.UnionWith([.. explained.SelectMany(n => after.Graph.Find(n) is { } p ? Deleting.Inside(p.Node) : [])]);
            foreach (var (from, to) in pairs)
            {
                // In a branch not taken a node gives nothing, as a node moved there does: where the maker put it (or the
                // original), not a change, and nothing to compare.
                if (!before.TryGetValue(from, out var was) || !results.TryGetValue(to, out var now) || explained.Contains(to) ||
                    now is ErrorValue { Code: "swarf.not-taken" } || was is ErrorValue { Code: "swarf.not-taken" })
                {
                    continue;
                }

                compared++;
                // An error's cause is a node inside the copy where it was one inside the original: the same cause.
                var gives = pairs.Aggregate(Measure(now), (text, p) => text.Replace(p.Second.Value, p.First.Value, StringComparison.Ordinal));
                if (gives != Measure(was))
                {
                    failures.Add($"the copy {Called(after.Graph, to)} gives {gives} where {Called(graph, from)} gives {Measure(was)}, and nothing said why.");
                }
            }
        }

        return (failures, compared);
    }

    /// <summary>
    /// What an account says that isn't so in the graph it is of: an input it names that isn't what it says it now is
    /// ("fillet1 will round plate instead" where fillet1 doesn't), an added node's input that doesn't now use it, or a
    /// block's owner that doesn't give what it says.
    /// </summary>
    // Each selector inside another's step, with the one it is inside and the node they are in, at any depth.
    private static IEnumerable<(NodeId Node, Selector Outer, Selector Inner)> Nests(Graph graph)
    {
        IEnumerable<(Selector, Selector)> In(Argument argument) => argument switch
        {
            Selector outer => Nested.In(outer).SelectMany(a => a is Selector inner ? [(outer, inner), .. In(inner)] : In(a)),
            Call call => Nested.In(call).SelectMany(In),
            _ => [],
        };

        return graph.EveryNode().SelectMany(n => n.Arguments.Values.SelectMany(In).Select(pair => (n.Id, pair.Item1, pair.Item2)));
    }

    private static IEnumerable<string> Untrue(AppState s)
    {
        if (s.Told is not { } told)
        {
            yield break;
        }

        foreach (var change in told.Inputs.Where(c => !Commands.Applies(s.Graph, c)))
        {
            yield return $"it says {Called(s.Graph, change.Node)}'s {change.Parameter} is now {change.Now?.ToString() ?? "nothing"}, and it isn't.";
        }

        // After an add (not a swap's going back): each input said to use the new node does, plainly or by a selector of it.
        var added = told.Node ?? default;
        foreach (var change in told.Node is null ? [] : told.Changes)
        {
            bool Uses(Argument? now) => now switch
            {
                NodeReference r => r.Node == added,
                Selector selector => selector.Of is NodeReference { } r && r.Node == added,
                ArgumentList list => list.Items.Any(Uses), // a loft's rails, one of which now is it
                _ => false,
            };
            if (!Uses(change.Now))
            {
                yield return $"it says {Called(s.Graph, change.Node)}'s {change.Parameter} now uses {Called(s.Graph, added)}, and it doesn't.";
            }
        }

        foreach (var change in told.Owners)
        {
            if (change is not { Owner: { } owner, Now: var now, Gives: var gives, Block: var block } || s.Graph.Find(owner)?.Node.Block(block) is not { } inside)
            {
                continue;
            }

            var gave = gives switch
            {
                OwnerGives.Items => (NodeId?)null,
                OwnerGives.Shape => Flow.ShapeOf(s.Graph[owner], Registry.Find)?.Id,
                _ => inside.Nodes.Count > 0 ? inside.Nodes[^1].Id : null,
            };
            if (gives == OwnerGives.Items ? inside.Nodes.Count != change.Items : gave != now)
            {
                yield return $"it says what {Called(s.Graph, owner)} gives, and it doesn't.";
            }
        }
    }

    private static string Called(Graph graph, NodeId id) => graph.Find(id)?.Node.Name ?? Tree.Label(graph, id);

    /// <summary>
    /// The nodes whose results may follow from what an edit reported: the nodes reported and the node made, every node
    /// that uses one of those (so on down the chain), every node that holds one in its blocks, every node of a sketch
    /// that does (a sketch is solved as one), and every call of a function the edit reported or whose body holds one.
    /// </summary>
    private static HashSet<NodeId> Follows(Graph graph, HashSet<NodeId> reported, NodeId? made, IReadOnlyList<string> reportedFunctions)
    {
        var follows = new HashSet<NodeId>(reported);
        if (made is { } node && graph.Find(node) is { } place)
        {
            follows.UnionWith(Deleting.Inside(place.Node));
        }

        var uses = new Dependencies(graph);
        var functions = new HashSet<string>(reportedFunctions, StringComparer.Ordinal);

        var all = Tree.AllNodes(graph);
        for (var grew = true; grew;)
        {
            grew = false;
            foreach (var f in graph.Functions.Where(f => !functions.Contains(f.Id) && new Graph(f.Body).AllNodes().Any(n => follows.Contains(n.Id))))
            {
                grew |= functions.Add(f.Id);
            }

            foreach (var n in all.Where(n => !follows.Contains(n.Id)))
            {
                // A sketch is solved as one: what changes it changes every node drawn in it.
                if (uses.Uses(n.Id).Any(follows.Contains) || functions.Contains(n.Operation) ||
                    n.Blocks.SelectMany(b => b.Nodes).Any(inner => follows.Contains(inner.Id)) ||
                    (Tree.SketchOf(graph, n.Id) is { } sketch && follows.Contains(sketch)))
                {
                    grew |= follows.Add(n.Id);
                }
            }
        }

        return follows;
    }

    /// <summary>A result as what it measures (D16's "the same model"): a solid's or a sketch's counts, volume, area and
    /// bounds; a number; a list's items; a group's shape (its named nodes are reached by name, which is a use); an
    /// error's code and the node that is its cause (its words name nodes by their places, which an edit moves); and
    /// every warning's code.</summary>
    /// <remarks>Measured once for each result: the evaluator serves a result its cache holds as the same object, so most
    /// of the thousands of comparisons are of results already measured. Measuring them again, with a shape's bounds
    /// worked out six times over, was three quarters of the sweep's time.</remarks>
    private static string Measure(Value value) => Measured.GetValue(value, MeasureOf);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Value, string> Measured = new();

    private static string MeasureOf(Value value)
    {
        static string F(double x) => Math.Round(x, 4).ToString("0.####", CultureInfo.InvariantCulture);
        static string Shape(ModelShape shape)
        {
            var (faces, edges) = (shape.Faces().Count, shape.Edges().Count);
            var bounds = shape.Bounds().Value;
            return faces == 0 && edges == 0 ? "empty"
                : $"{faces}f {edges}e area {F(shape.Area)} from {F(bounds.Minimum.X)},{F(bounds.Minimum.Y)},{F(bounds.Minimum.Z)} " +
                  $"to {F(bounds.Maximum.X)},{F(bounds.Maximum.Y)},{F(bounds.Maximum.Z)}";
        }

        var said = value switch
        {
            PartValue p => $"solid {p.Part.Solids().Count}s volume {F(p.Part.Volume)} {Shape(p.Part)}",
            SketchValue k => $"sketch {Shape(k.Sketch)}",
            NumberValue n => $"{F(n.Number)} {n.Dimension}",
            ListValue l => $"list [{string.Join("; ", l.Items.Select(Measure))}]",
            GroupValue g => $"group {(g.Shape is null ? "with no shape" : Measure(g.Shape))}",
            EdgesValue e => $"{e.Edges.Count} edges",
            FacesValue f => $"{f.Faces.Count} faces",
            ErrorValue e => $"error {e.Code} caused by {e.Cause?.Value ?? "nothing"}",
            _ => value.Summary,
        };
        return value.Warnings.Count == 0 ? said : $"{said} warning {string.Join(",", value.Warnings.Select(w => w.Code))}";
    }
}
