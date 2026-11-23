using System.Globalization;
using System.Text;
using Kerf.Modeling;
using Kerf.Swarf.Assist;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A soak of Swarf's models before the file format is frozen: every model the app, the guide and the kept files ship,
/// each number a maker would ordinarily change changed one at a time by ordinary amounts, and what happened sorted (quiet,
/// a selector's warning, a sketch's following, another warning, an error, a fault). Off unless asked for, with
/// <c>SWARF_SOAK=1</c>, so ordinary runs and CI aren't slowed; it writes its tables to <c>SWARF_SOAK_OUT</c> (a folder; a
/// folder of its own under the temporary folder if unset). <c>SWARF_SOAK_ONLY</c>, if set, soaks only the models whose
/// names contain it.
/// <para>
/// At every change, the model's evaluator, which has seen every change before it, is checked against one that caches
/// nothing at all: every node's result, and every function body's for each call, must be the same to the bit, warnings and
/// where they were raised included (C12), or the soak fails, naming where.
/// </para>
/// <para>
/// Deterministic: models in a fixed order, numbers in the order the graph holds them and arguments by name, every number
/// written in the invariant culture, and one evaluator on one thread a model. Only the time limit on an evaluation and the
/// times in the summary read the clock; neither decides anything else.
/// </para>
/// </summary>
public sealed class SoakTests
{
    public const string Switch = "SWARF_SOAK";
    public const string OutputSwitch = "SWARF_SOAK_OUT";
    public const string OnlySwitch = "SWARF_SOAK_ONLY";

    /// <summary>The longest one evaluation may run before it is given up and recorded as a finding.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    /// <summary>The most numbers changed in one model; beyond this, every k-th in the graph's order, as stated.</summary>
    private const int MostNumbers = 40;

    // The most steps of one model suppressed in turn (D2, "Suppress"), sampled evenly beyond it.
    private const int MostSuppressed = 25;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly HashSet<string> SelectorCodes = new(StringComparer.Ordinal)
    {
        "swarf.selection-changed", "swarf.selection-not-remembered", "swarf.selects-nothing", "swarf.picked-by-number",
        "swarf.nothing-chosen", "swarf.bad-selector",
    };

    private static readonly HashSet<string> FaultCodes = new(StringComparer.Ordinal) { "swarf.operation-failed", "swarf.internal", "swarf.evaluator-failed" };

    private static bool IsFollowing(string code) =>
        code.StartsWith("swarf.sketch-follow", StringComparison.Ordinal) || code is "swarf.sketch-not-followed" or "swarf.sketch-side-changed" ||
        code.StartsWith("swarf.model-edge-", StringComparison.Ordinal);

    // ----- The models

    /// <summary>A model to soak: where it came from, its graph as saved, and what its sketches are held to, to check where
    /// their geometry lands (only the soak's own models say).</summary>
    private sealed record Model(string Name, string Source, Graph Graph, Held[]? Holds = null, bool Draw = false)
    {
        /// <summary>The nodes whose numbers are changed, by name; all, where null. A thread costs seconds, so a threaded model
        /// runs the thread's own figures through values, not every dimension of the part round it.</summary>
        public IReadOnlySet<string>? Only { get; init; }
    }

    /// <summary>A point of a sketch held to a model edge: its distance from the edge must be the dimension's value now (or,
    /// with no dimension, the point at the edge's centre), and the point within the xy bounds of a solid.</summary>
    private sealed record Held(string Sketch, string Entity, string Point, string Edge, string? Dimension, string Within);

    private static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "tests", "files")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("No tests/files folder above the tests.");
    }

    // The kept files taken, by folder: the whole models. Left: the primitives each in its Align, an operation alone as a new
    // node makes it, and problems/, which fail or warn on purpose.
    private static readonly string[] KeptForms =
    [
        "chamfer-length-and-angle", "chamfer-two-lengths", "cut-a-list-of-tools", "cut-two-sketches", "extrude-faces", "extrude-tapered", "extrude-through", "extrude-up-to-a-face",
        "intersect-a-list-of-tools", "intersect-two-sketches",
        "join-a-list-of-tools", "join-two-sketches", "scale-a-sketch", "scale-a-solid", "sketch-on-a-face", "sketch-with-a-circle-held-to-a-model-edge",
        "sketch-with-its-origin-moved", "sketch-with-model-edges", "text-on-a-face", "sketch-with-an-ellipse-extruded", "sketch-with-a-spline-extruded",
        // Place against: a lid on a box whose sizes run through many values, and a peg in a hole that moves.
        "place-a-lid-on-a-box", "place-a-peg-in-a-hole",
    ];

    private static IEnumerable<(string Name, string Path)> KeptFiles(string root)
    {
        var four = Path.Combine(root, "tests", "files", "4");
        foreach (var name in new[] { "bracket", "constrained-link", "hole-plate", "sketched-link", "spacer" })
        {
            yield return ($"kept/{name}", Path.Combine(four, name + ".swarf"));
        }

        foreach (var folder in new[] { "selectors", "holes" })
        {
            foreach (var path in Directory.GetFiles(Path.Combine(four, folder), "*.swarf").Order(StringComparer.Ordinal))
            {
                var name = Path.GetFileNameWithoutExtension(path);
                // A plate alone; and the threads' kept forms, costly, which the soak's own threaded models stand for.
                if (name != "export-settings" && !(folder == "holes" && name.StartsWith("thread", StringComparison.Ordinal)))
                {
                    yield return ($"kept/{folder}/{name}", path);
                }
            }
        }

        foreach (var name in KeptForms)
        {
            yield return ($"kept/forms/{name}", Path.Combine(four, "forms", name + ".swarf"));
        }

        foreach (var id in FileCompatibilityTests.SelectionOperations)
        {
            yield return ($"kept/operations/{id}.with-a-rule", Path.Combine(four, "operations", id + ".with-a-rule.swarf"));
        }
    }

    // The guide's how-to recipes, as DocScenes builds them (copied here: its scenes are private and need a window), in the
    // assistants' words: "operation | name=value; … | name | where".
    private static readonly (string Name, string[] Steps)[] Recipes =
    [
        ("shell-open-box", ["part.box | length=60 mm; width=40 mm; height=25 mm", "op.shell | openings=faces(.GroupBy(Axis.Z).Last()); thickness=2 mm"]),
        ("engraved-plate", ["part.box | length=60 mm; width=20 mm; height=5 mm | plate", "select.faces | select=faces(.GroupBy(Axis.Z).Last())",
                            "sketch.text | text=\"Swarf\"; size=10 mm; plane=@2", "op.extrude | distance=1 mm; result=Cut; target=@plate"]),
        ("swept-pipe", ["Circle | diameter=6 mm | rod",
                        "sketch.drawn | drawing=\"line a (0, 0) (40, 0)\narc b (40, 20) (40, 0) (60, 20)\nline c (60, 20) (60, 60)\ncoincident a.end b.start\ncoincident b.end c.start\ntangent a b\ntangent b c\nfix a.start\nhorizontal a\nvertical c\nlength a = 40 mm\nradius b = 20 mm\nlength c = 40 mm\" | path",
                        "op.sweep | sketch=@rod"]),
        ("loft-square-to-round", ["part:Rectangle | width=20 mm; height=20 mm | square", "Circle | diameter=10 mm | round", "value.list",
                                  "sketch.place | sketch=@square; plane=XY | | 3.items", "sketch.place | sketch=@round; plane=XY + 15 mm | | 3.items", "op.loft | | | after:3"]),
        ("thickened-skin", ["part.cylinder | diameter=10 mm; height=10 mm", "op.thicken | faces=faces(.Where(GeomType.Cylinder)); thickness=1 mm; direction=Out; result=New solid"]),
        ("drafted-block", ["part.box | length=20 mm; width=20 mm; height=10 mm", "op.draft | faces=faces(.GroupBy(Axis.Z)[1]); angle=3°; plane=XY"]),
        ("split-box-both", ["part.box | length=20 mm; width=20 mm; height=10 mm", "op.split | plane=XY + 7 mm; keep=Both"]),
        ("mirrored-half", ["part.box | length=10 mm; width=20 mm; height=8 mm", "op.move | by=(5, 0, 0)", "op.mirror | plane=YZ"]),
        ("plate-row-of-holes", ["part.box | length=80 mm; width=20 mm; height=4 mm | plate", "part.cylinder | diameter=4 mm; height=10 mm; align=Centre",
                                "op.move | by=(-30, 0, 0)", "op.pattern-line | direction=X; spacing=20 mm; count=4; result=Cut; target=@plate"]),
        ("disc-ring-of-holes", ["part.cylinder | diameter=60 mm; height=4 mm | disc", "part.cylinder | diameter=5 mm; height=10 mm; align=Centre",
                                "op.move | by=(20, 0, 0)", "op.pattern-circle | count=6; result=Cut; target=@disc"]),
        ("plate-screw-holes", ["part.box | length=60 mm; width=30 mm; height=8 mm | plate", "select.faces | select=faces(.GroupBy(Axis.Z).Last())",
                               "sketch.drawn | drawing=\"point a (-20, -7)\npoint b (20, -7)\npoint c (-20, 7)\npoint d (20, 7)\nfix a\nfix b\nfix c\nfix d\" | points",
                               "sketch.place | plane=@2", "op.hole | kind=Counterbored; size=M5"]),
        ("filleted-box", ["part.box | length=30 mm; width=20 mm; height=10 mm", "op.fillet | edges=edges(.ParallelTo(Axis.Z)); radius=3 mm",
                          "op.chamfer | edges=edges(.GroupBy(Axis.Z).Last()); length=1 mm"]),
        ("list-shown-together", ["value.list | | parts", "part.box | length=40 mm; width=30 mm; height=6 mm | plate | 1.items",
                                 "part.cylinder | diameter=10 mm; height=24 mm | peg | 1.items"]),
        ("assistant-marks", ["part.box | length=60 mm; width=40 mm; height=6 mm | plate", "op.fillet | edges=edges(.ParallelTo(Axis.Z)); radius=5 mm",
                             "op.chamfer | edges=edges(.GroupBy(Axis.Z).Last()); length=1 mm"]),
    ];

    private static async Task<Graph> Recipe(IEnumerable<string> steps)
    {
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        foreach (var step in steps)
        {
            var parts = step.Split('|').Select(p => p.Trim()).ToArray();
            var op = parts[0].StartsWith("part:", StringComparison.Ordinal) ? parts[0]["part:".Length..] : parts[0];
            var arguments = parts.Length > 1 && parts[1].Length > 0
                ? parts[1].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(a => a.Split('=', 2)).ToDictionary(a => a[0].Trim(), a => a[1].Trim(), StringComparer.Ordinal)
                : null;
            var name = parts.Length > 2 && parts[2].Length > 0 ? parts[2] : null;
            var where = parts.Length > 3 && parts[3].Length > 0 ? parts[3] : null;
            var after = where?.StartsWith("after:", StringComparison.Ordinal) == true ? where["after:".Length..] : null;
            var into = where is not null && after is null ? where : null;
            await tools.Add(op, arguments, after: after, into: into, name: name, cancellationToken: TestContext.Current.CancellationToken);
        }

        return w.State.Graph;
    }

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Literal Choice(string key) => new(new ChoiceValue(key));

    private static NodeReference Ref(Node n) => new(n.Id);

    private static Node N(string op, params (string, Argument)[] a) => Node.Create(op, Registry.Default.Find(op)!.Version, a);

    private static Selector Edges(Node of, string steps) => new(Selects.Edges, Ref(of), SelectorSteps.Parse(steps), null);

    private static Node HeldSketch(Argument? plane, (string Name, Node Of, string Steps)[] edges, params string[] lines)
    {
        var sketch = (plane is null ? N(Flow.Sketch) : N(Flow.Sketch, ("plane", plane))).WithBlocks(Block.Of(SketchNodes.Nodes));
        foreach (var (name, of, steps) in edges)
        {
            sketch = ModelEdges.Add(sketch, Edges(of, steps), name).Sketch;
        }

        return SketchNodes.Add(sketch, lines).Sketch ?? throw new InvalidOperationException("The sketch's lines don't read.");
    }

    /// <summary>The guide's picture of model edges (DocScenes.ModelEdgeScene, copied: it needs a window): a plate, a boss
    /// joined on it if asked, a sketch on its top or bottom face holding its left and front edges, a hole 10 mm in from each
    /// and a line 25 mm from the left.</summary>
    private static Graph ModelEdgeScene(bool boss, bool bottom)
    {
        var plate = N("part.box", ("length", Mm(60)), ("width", Mm(40)), ("height", Mm(10))).WithName("plate");
        var block = N("part.box", ("length", Mm(16)), ("width", Mm(16)), ("height", Mm(12))).WithName("block");
        var placed = N("op.move", ("shape", Ref(block)), ("by", Literals.Vector(12, 4, 10))).WithName("placed");
        var body = N("op.join", ("target", Ref(plate)), ("tool", Ref(placed))).WithName("body");
        var of = boss ? body : plate;
        var z = bottom ? "First" : "Last";
        var sketch = HeldSketch(new Selector(Selects.Faces, Ref(plate), SelectorSteps.Parse($".GroupBy(Axis.Z).{z}()"), null),
            [("left", of, $".ParallelTo(Axis.Y).GroupBy(Axis.Z).{z}().GroupBy(Axis.X).First()"), ("front", of, $".ParallelTo(Axis.X).GroupBy(Axis.Z).{z}().GroupBy(Axis.Y).First()")],
            "circle hole (-20, -10) 4", "distance hole.center left = 10 mm", "distance hole.center front = 10 mm",
            "radius hole = 4 mm", "line slot (-5, 12) (20, 12)", "horizontal slot", "distance slot.start left = 25 mm").WithName("holes");
        return boss ? Graph.Of(plate, block, placed, body, sketch) : Graph.Of(plate, sketch);
    }

    /// <summary>The soak's own models with sketches held to model edges, as no shipped model holds a feature to them.</summary>
    private static IEnumerable<Model> Own()
    {
        {
            // A plate with two holes, each 10 mm in from an end and from the front, cut through.
            var plate = N("part.box", ("length", Mm(80)), ("width", Mm(50)), ("height", Mm(6))).WithName("plate");
            var top = new Selector(Selects.Faces, Ref(plate), SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null);
            var holes = HeldSketch(top,
                [("left", plate, ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()"),
                 ("right", plate, ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()"),
                 ("front", plate, ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).First()")],
                "circle a (-29, -14) 3", "al: distance a.center left = 10 mm", "af: distance a.center front = 10 mm", "diameter a = 6 mm",
                "circle b (29, -14) 3", "br: distance b.center right = 10 mm", "bf: distance b.center front = 10 mm", "diameter b = 6 mm").WithName("holes");
            var cut = N("op.extrude", ("profile", Ref(holes)), ("distance", Mm(20)), ("extent", Choice("symmetric")), ("result", Choice("cut")), ("target", Ref(plate))).WithName("drilled");
            yield return new Model("own/plate-with-holes-held", "the soak's own", Graph.Of(plate, holes, cut),
            [
                new("holes", "a", "center", "left", "al", "plate"), new("holes", "a", "center", "front", "af", "plate"),
                new("holes", "b", "center", "right", "br", "plate"), new("holes", "b", "center", "front", "bf", "plate"),
            ], Draw: true);
        }

        {
            // An L bracket, a base and a wall at its back, with a slot through the base, drawn on the bed (XY) and held
            // 15 mm from the base's left edge and 12 mm from its front edge, its centres 16 mm apart, its radius 3.
            var base_ = N("part.box", ("length", Mm(60)), ("width", Mm(40)), ("height", Mm(5))).WithName("base");
            var wall = N("part.box", ("length", Mm(60)), ("width", Mm(5)), ("height", Mm(30))).WithName("wall");
            var back = N("op.move", ("shape", Ref(wall)), ("by", Literals.Vector(0, 17.5, 0))).WithName("back");
            var body = N("op.join", ("target", Ref(base_)), ("tool", Ref(back))).WithName("body");
            var slot = HeldSketch(null,
                [("edge", body, ".ParallelTo(Axis.Y).GroupBy(Axis.Z).First().GroupBy(Axis.X).First()"),
                 ("front", body, ".ParallelTo(Axis.X).GroupBy(Axis.Z).First().GroupBy(Axis.Y).First()")],
                "line top (-15, -5) (1, -5)", "arc right (1, -8) (1, -11) (1, -5)", "line bottom (1, -11) (-15, -11)", "arc left (-15, -8) (-15, -5) (-15, -11)",
                "coincident top.end right.end", "coincident right.start bottom.start", "coincident bottom.end left.end", "coincident left.start top.start",
                "tangent top right", "tangent bottom right", "tangent bottom left", "tangent top left", "equal left right", "horizontal top",
                "distance left.center right.center = 16 mm", "radius left = 3 mm",
                "sl: distance left.center edge = 15 mm", "sf: distance left.center front = 12 mm").WithName("slot");
            var cut = N("op.extrude", ("profile", Ref(slot)), ("distance", Mm(20)), ("extent", Choice("symmetric")), ("result", Choice("cut")), ("target", Ref(body))).WithName("bracket");
            yield return new Model("own/bracket-with-slot-held", "the soak's own", Graph.Of(base_, wall, back, body, slot, cut),
                [new("slot", "left", "center", "edge", "sl", "body"), new("slot", "left", "center", "front", "sf", "body")], Draw: true);
        }

        {
            // A block with its upright edges rounded, a sketch on its top face: one hole 20 mm from the top's left straight
            // edge and 10 from its front one, another concentric with the rounded front-left corner's arc.
            var box = N("part.box", ("length", Mm(60)), ("width", Mm(40)), ("height", Mm(10))).WithName("block");
            var round = N("op.fillet", ("edges", Edges(box, ".ParallelTo(Axis.Z)")), ("radius", Mm(6))).WithName("rounded");
            var top = new Selector(Selects.Faces, Ref(round), SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null);
            var holes = HeldSketch(top,
                [("left", round, ".Where(GeomType.Line).ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()"),
                 ("front", round, ".Where(GeomType.Line).ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).First()"),
                 ("corner", round, ".Where(GeomType.Circle).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First().GroupBy(Axis.Y).First()")],
                "circle a (-11, -9) 2", "al: distance a.center left = 20 mm", "af: distance a.center front = 10 mm", "diameter a = 4 mm",
                "circle c (-23, -13) 1.5", "concentric c corner", "diameter c = 3 mm").WithName("holes");
            var cut = N("op.extrude", ("profile", Ref(holes)), ("distance", Mm(30)), ("extent", Choice("symmetric")), ("result", Choice("cut")), ("target", Ref(round))).WithName("drilled");
            yield return new Model("own/filleted-block-with-holes-held", "the soak's own", Graph.Of(box, round, holes, cut),
            [
                new("holes", "a", "center", "left", "al", "rounded"), new("holes", "a", "center", "front", "af", "rounded"),
                new("holes", "c", "center", "corner", null, "rounded"),
            ], Draw: true);
        }

        {
            // A plate with a boss; a ring drawn on the plate's top, held concentric with the boss's top rim (a circle seen from
            // above), its diameter 30, raised 2 mm: a model edge on another feature than the face drawn on.
            var plate = N("part.box", ("length", Mm(70)), ("width", Mm(50)), ("height", Mm(6))).WithName("plate");
            var post = N("part.cylinder", ("diameter", Mm(16)), ("height", Mm(20))).WithName("post");
            var placed = N("op.move", ("shape", Ref(post)), ("by", Literals.Vector(12, 5, 0))).WithName("placed");
            var body = N("op.join", ("target", Ref(plate)), ("tool", Ref(placed))).WithName("body");
            var top = new Selector(Selects.Faces, Ref(plate), SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null);
            var ring = HeldSketch(top, [("rim", body, ".Where(GeomType.Circle).GroupBy(Axis.Z).Last()")],
                "circle r (10, 3) 14", "concentric r rim", "diameter r = 30 mm").WithName("ring");
            var raised = N("op.extrude", ("profile", Ref(ring)), ("distance", Mm(2)), ("result", Choice("join")), ("target", Ref(body))).WithName("collar");
            yield return new Model("own/collar-held-to-a-boss-rim", "the soak's own", Graph.Of(plate, post, placed, body, ring, raised),
                [new("ring", "r", "center", "rim", null, "plate")], Draw: true);
        }

        {
            // An oval boss on a plate (C20, 22 November 2026): an ellipse held by its radii, its centre's distances from the
            // sketch's origin and its axis's angle to a fixed construction line, raised 4 mm and joined.
            var plate = N("part.box", ("length", Mm(80)), ("width", Mm(50)), ("height", Mm(6))).WithName("plate");
            var top = new Selector(Selects.Faces, Ref(plate), SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null);
            var oval = HeldSketch(top, [],
                "ellipse e (5, 3) (20, 6) 7", "line guide (0, 0) (10, 0) construction", "fix guide",
                "ex: hdistance origin e.center = 5 mm", "ey: vdistance origin e.center = 3 mm",
                "ea: major-radius e = 15 mm", "eb: minor-radius e = 7 mm", "turn: angle guide e = 12°").WithName("oval");
            var boss = N("op.extrude", ("profile", Ref(oval)), ("distance", Mm(4)), ("result", Choice("join")), ("target", Ref(plate))).WithName("boss");
            yield return new Model("own/oval-boss", "the soak's own", Graph.Of(plate, oval, boss));
        }

        {
            // A handle's profile: a spline over a floor line, each control point held by its distances from the sketch's
            // origin, so every number moves a point; extruded 5 mm.
            var handle = SketchNodes.Create("""
                spline arch (0, 0) (10, 20) (30, 20) (40, 0)
                line floor (40, 0) (0, 0)
                coincident arch.end floor.start
                coincident floor.end arch.start
                coincident arch.start origin
                horizontal floor
                p1x: hdistance origin arch.p1 = 10 mm
                p1y: vdistance origin arch.p1 = 20 mm
                p2x: hdistance origin arch.p2 = 30 mm
                p2y: vdistance origin arch.p2 = 20 mm
                span: hdistance origin arch.end = 40 mm
                """).WithName("handle");
            var solid = N("op.extrude", ("profile", Ref(handle)), ("distance", Mm(5))).WithName("grip");
            yield return new Model("own/spline-handle", "the soak's own", Graph.Of(handle, solid));
        }

        // A sketch's patterns and offsets (C20, 22 November 2026): a count run from 1 to 12 and back, a spacing and a distance
        // through values some of which are refused (copies off the plate, an offset that collapses inside).
        {
            var plate = SketchNodes.Create(string.Join('\n',
                "line bottom (0, 0) (100, 0)", "line right (100, 0) (100, 30)", "line top (100, 30) (0, 30)", "line left (0, 30) (0, 0)",
                "coincident bottom.end right.start", "coincident right.end top.start", "coincident top.end left.start", "coincident left.end bottom.start",
                "coincident bottom.start origin", "horizontal bottom", "horizontal top", "vertical left", "vertical right",
                "length: length bottom = 100 mm", "height: length left = 30 mm",
                "circle hole (8, 15) 2", "radius hole = 2 mm", "hdistance left.start hole.center = 8 mm", "vdistance bottom.start hole.center = 15 mm",
                "pattern-line row of hole count 5 spacing 8 mm",
                "line post (50, 5) (50, 25) construction", "vertical post", "vdistance bottom.start post.start = 5 mm", "length post = 20 mm",
                "tangent post row[1]/hole")).WithName("slots");
            yield return new Model("own/line-pattern-plate", "the soak's own", Graph.Of(plate, N("op.extrude", ("profile", Ref(plate)), ("distance", Mm(3))).WithName("plate")));
        }

        {
            var flange = SketchNodes.Create(string.Join('\n',
                "circle rim (0, 0) 30", "coincident rim.center origin", "radius rim = 30 mm",
                "circle bolt (20, 0) 2.5", "radius bolt = 2.5 mm", "distance rim.center bolt.center = 20 mm", "horizontal rim.center bolt.center",
                "pattern-circle ring of bolt count 6 angle 360°")).WithName("flange");
            yield return new Model("own/circle-pattern-flange", "the soak's own", Graph.Of(flange, N("op.extrude", ("profile", Ref(flange)), ("distance", Mm(5))).WithName("disc")));
        }

        {
            var box = SketchNodes.Create(string.Join('\n',
                "line bottom (0, 0) (40, 0)", "line right (40, 0) (40, 20)", "line top (40, 20) (0, 20)", "line left (0, 20) (0, 0)",
                "coincident bottom.end right.start", "coincident right.end top.start", "coincident top.end left.start", "coincident left.end bottom.start",
                "coincident bottom.start origin", "horizontal bottom", "horizontal top", "vertical left", "vertical right",
                "length bottom = 40 mm", "length left = 20 mm",
                "offset wall of bottom right top left distance 2 mm inside")).WithName("walls");
            yield return new Model("own/offset-wall", "the soak's own", Graph.Of(box, N("op.extrude", ("profile", Ref(box)), ("distance", Mm(15))).WithName("tray")));
        }

        // Threads (22 November 2026), each costly, so each runs its own figures through values, not the part's: an M3 through a
        // thin plate and one blind, their allowance, depths and thread depth (halved, the thread depth goes under three turns;
        // doubled, past the hole); and a printed M8 bolt, its allowance and length.
        static Graph Rows(Graph graph, TableKind kind, params string[] keys) =>
            keys.Aggregate(graph, (g, k) => g.WithRow(kind, TableLibrary.Swarf.Row(kind, k)!));
        {
            var plate = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(3))).WithName("plate");
            var through = N("op.hole", ("at", Literals.Vector(-10, 0, 3)), ("target", Ref(plate)), ("kind", Choice("threaded")), ("thread", Choice("M3")),
                ("allowance", Mm(0.2))).WithName("tapped");
            yield return new Model("own/threaded-m3-through", "the soak's own", Rows(Graph.Of(plate, through), TableKind.Threads, "M3")) { Only = new HashSet<string> { "tapped" } };
        }

        {
            var plate = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName("plate");
            var blind = N("op.hole", ("at", Literals.Vector(0, 0, 10)), ("target", Ref(plate)), ("kind", Choice("threaded")), ("thread", Choice("M3")),
                ("allowance", Mm(0.2)), ("extent", Choice("to-depth")), ("depth", Mm(6)), ("thread-extent", Choice("to-depth")), ("thread-depth", Mm(3))).WithName("blind");
            yield return new Model("own/threaded-m3-blind", "the soak's own", Rows(Graph.Of(plate, blind), TableKind.Threads, "M3")) { Only = new HashSet<string> { "blind" } };
        }

        {
            var head = N("part.cylinder", ("diameter", Mm(13)), ("height", Mm(5))).WithName("head");
            var shank = N("part.cylinder", ("diameter", Mm(8)), ("height", Mm(16))).WithName("shank");
            var moved = N("op.move", ("shape", Ref(shank)), ("by", Literals.Vector(0, 0, 5))).WithName("raised");
            var bolt = N("op.join", ("target", Ref(head)), ("tool", Ref(moved))).WithName("blank");
            var face = new Selector(Selects.Faces, Ref(bolt), SelectorSteps.Parse(".Where(GeomType.Cylinder).GroupBy(Axis.Z).Last()"), null);
            var thread = N("op.thread", ("face", face), ("thread", Choice("M8")), ("allowance", Mm(0.2)), ("extent", Choice("to-length")), ("length", Mm(12))).WithName("bolt");
            yield return new Model("own/printed-m8-bolt", "the soak's own", Rows(Graph.Of(head, shank, moved, bolt, thread), TableKind.Threads, "M8")) { Only = new HashSet<string> { "bolt" } };
        }

        // Patterns and mirrors about the model (22 November 2026): a mirror about a face that moves as the part is resized;
        // a ring about a bore's axis that moves with the bore; pegs cut along a path, the count and spacing run through many
        // values, some of which the path is too short for.
        {
            var half = N("part.box", ("length", Mm(20)), ("width", Mm(16)), ("height", Mm(6))).WithName("half");
            var placed = N("op.move", ("shape", Ref(half)), ("by", Literals.Vector(10, 0, 0))).WithName("placed");
            var side = new Selector(Selects.Faces, Ref(placed), SelectorSteps.Parse(".GroupBy(Axis.X).Last()"), null);
            var whole = N("op.mirror", ("shape", Ref(placed)), ("plane", side), ("result", Choice("join")), ("target", Ref(placed))).WithName("whole");
            yield return new Model("own/mirror-about-a-moving-face", "the soak's own", Graph.Of(half, placed, whole));
        }

        {
            var plate = N("part.box", ("length", Mm(80)), ("width", Mm(60)), ("height", Mm(5))).WithName("plate");
            var bore = N("part.cylinder", ("diameter", Mm(8)), ("height", Mm(20)), ("align", Choice("centre"))).WithName("bore");
            var at = N("op.move", ("shape", Ref(bore)), ("by", Literals.Vector(10, 5, 0))).WithName("at");
            var drilled = N("op.cut", ("target", Ref(plate)), ("tool", Ref(at))).WithName("drilled");
            var pin = N("part.cylinder", ("diameter", Mm(3)), ("height", Mm(20)), ("align", Choice("centre"))).WithName("pin");
            var out_ = N("op.move", ("shape", Ref(pin)), ("by", Literals.Vector(22, 5, 0))).WithName("out");
            var axis = new Selector(Selects.Faces, Ref(drilled), SelectorSteps.Parse(".Where(GeomType.Cylinder)"), null);
            var ring = N("op.pattern-circle", ("shape", Ref(out_)), ("count", new Literal(new NumberValue(6, Dimension.None))), ("axis", axis),
                ("result", Choice("cut")), ("target", Ref(drilled))).WithName("ring");
            yield return new Model("own/ring-about-a-moving-bore", "the soak's own", Graph.Of(plate, bore, at, drilled, pin, out_, ring));
        }

        {
            var plate = N("part.box", ("length", Mm(80)), ("width", Mm(60)), ("height", Mm(4))).WithName("plate");
            var path = SketchNodes.Create(string.Join('\n', "line a (-30, -20) (0, -20)", "arc r (0, 0) (0, -20) (20, 0)", "fix a", "fix r")).WithName("path");
            var peg = N("part.cylinder", ("diameter", Mm(3)), ("height", Mm(20)), ("align", Choice("centre"))).WithName("peg");
            var start = N("op.move", ("shape", Ref(peg)), ("by", Literals.Vector(-30, -20, 0))).WithName("start");
            var row = N("op.pattern-path", ("shape", Ref(start)), ("path", Ref(path)), ("spacing-is", Choice("between")),
                ("count", new Literal(new NumberValue(5, Dimension.None))), ("spacing", Mm(8)), ("result", Choice("cut")), ("target", Ref(plate))).WithName("row");
            yield return new Model("own/pegs-along-a-path", "the soak's own", Graph.Of(plate, path, peg, start, row));
        }
    }

    private static async Task<List<(Model Model, string? Problem)>> Models(string root)
    {
        var models = new List<(Model, string?)>();
        foreach (var (name, path) in KeptFiles(root))
        {
            try
            {
                models.Add((new Model(name, "kept file", GraphFile.Read(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken))), null));
            }
            catch (Exception e) when (e is GraphFileException or IOException)
            {
                models.Add((new Model(name, "kept file", Graph.Empty), $"doesn't open: {e.Message}"));
            }
        }

        foreach (var (path, follow) in Tutorials.Followed.OrderBy(t => t.Key, StringComparer.Ordinal))
        {
            var name = $"tutorial/{path["tutorials/".Length..]}";
            try
            {
                var states = await follow(new GuidePage(path));
                var last = states.Where(s => int.TryParse(s.Key, NumberStyles.None, Invariant, out _)).MaxBy(s => int.Parse(s.Key, Invariant)).Value;
                models.Add((new Model(name, "guide tutorial, as followed", last.Graph), null));
            }
            catch (Exception e)
            {
                models.Add((new Model(name, "guide tutorial, as followed", Graph.Empty), $"its follower failed: {e.GetType().Name}: {e.Message}"));
            }
        }

        var recipes = Recipes.Concat([("failure-none", DocScenes.Failures["failure-none"].Steps), ("measure-holes", DocScenes.Measures["measure-holes"].Steps)]);
        foreach (var (name, steps) in recipes)
        {
            try
            {
                models.Add((new Model($"guide/{name}", "guide recipe", await Recipe(steps)), null));
            }
            catch (Exception e)
            {
                models.Add((new Model($"guide/{name}", "guide recipe", Graph.Empty), $"its recipe failed: {e.GetType().Name}: {e.Message}"));
            }
        }

        models.Add((new Model("guide/model-edges", "guide picture (DocScenes)", ModelEdgeScene(boss: false, bottom: false)), null));
        models.Add((new Model("guide/model-edges-boss", "guide picture (DocScenes)", ModelEdgeScene(boss: true, bottom: false)), null));
        models.Add((new Model("guide/model-edges-bottom", "guide picture (DocScenes)", ModelEdgeScene(boss: false, bottom: true)), null));
        models.AddRange(Own().Select(m => (m, (string?)null)));
        return models;
    }

    // ----- What an evaluation gives

    private sealed record Outcome(
        string? Fault,
        List<(string Key, string Summary)> Nodes,
        Dictionary<string, string> Codes, // "node|error|code" or "node|warning|code" → what it said
        Dictionary<string, (int Count, string Summary)> Selections,
        Dictionary<string, (int Solids, int Faces, int Edges, double Volume)> Parts,
        IReadOnlyDictionary<NodeId, Value> Values,
        double Milliseconds)
    {
        /// <summary>Each call's inputs, for previewing its function's body with them.</summary>
        public IReadOnlyDictionary<NodeId, CallInputs> Calls { get; init; } = new Dictionary<NodeId, CallInputs>();
    }

    private static string F(double x) => (Math.Round(x, 3) + 0.0).ToString("0.###", Invariant);

    private static string G(double x) => x.ToString("G6", Invariant);

    private static string V(VectorValue v) => $"({F(v.X)}, {F(v.Y)}, {F(v.Z)})";

    private static string P(Kerf.Geometry.Point3D p) => $"({F(p.X)}, {F(p.Y)}, {F(p.Z)})";

    private static string Extent(ModelShape shape)
    {
        if (shape.Faces().Count == 0 && shape.Edges().Count == 0)
        {
            return "[]";
        }

        var b = shape.Bounds();
        return $"[{P(b.Min)}..{P(b.Max)}]";
    }

    private static string Summary(Value value)
    {
        var s = value switch
        {
            PartValue p => $"part s={p.Part.Solids().Count} f={p.Part.Faces().Count} e={p.Part.Edges().Count} v={G(p.Part.Volume)} b={Extent(p.Part)}" + Holes(p.Part) + Pieces(p.Part),
            SketchValue k => $"sketch f={k.Sketch.Faces().Count} e={k.Sketch.Edges().Count} a={G(k.Sketch.Area)} b={Extent(k.Sketch)}",
            NumberValue n => $"number {G(n.Number)}",
            VectorValue v => $"vector {V(v)}",
            GroupValue g => "group " + string.Join(" ", g.Named.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Value switch
            {
                VectorValue v => $"{kv.Key}={V(v)}",
                NumberValue n => $"{kv.Key}={G(n.Number)}",
                _ => $"{kv.Key}:{kv.Value.Kind}",
            })),
            EdgesValue e => $"edges n={e.Edges.Count}",
            FacesValue f => $"faces n={f.Faces.Count}",
            ErrorValue e => $"error {e.Code}",
            ListValue l => $"list n={l.Items.Count}",
            OffValue o => o.Passed is { } passed ? $"off, handing on {Summary(passed)}" : "off, handing on nothing",
            _ => value.Kind.ToString().ToLowerInvariant(),
        };
        return value.Warnings.Count == 0 ? s : s + " w=[" + string.Join(",", value.Warnings.Select(w => w.Code)) + "]";
    }

    // A part of several solids: each one's volume, smallest first, so a split moved is seen though the whole is the same.
    private static string Pieces(Kerf.Modeling.Part part) =>
        part.Solids().Count < 2 ? "" : " pieces=[" + string.Join(" ", part.Solids().Select(s => s.Volume).Order().Select(G)) + "]";

    // Where a part's holes and bosses are: the centres of its cylindrical faces' boxes, the first eight in order.
    private static string Holes(Kerf.Modeling.Part part)
    {
        var round = part.Faces().Where(f => f.GeomType == GeomType.Cylinder).Select(f => P(f.Bounds().Center())).ToList();
        return round.Count == 0 ? "" : $" cyl={round.Count}[{string.Join(" ", round.Take(8))}]";
    }

    /// <summary>A result to the bit, as the maker sees it and what takes it reads it: its kind, measures, counts, error and
    /// every warning in order, for comparing a warm evaluator's with a cold one's.</summary>
    private static string Exactly(Value? value)
    {
        static string R(double x) => x.ToString("R", Invariant);
        var what = value switch
        {
            null => "none",
            PartValue p => $"part {R(p.Part.Volume)} s{p.Part.Solids().Count} f{p.Part.Faces().Count} e{p.Part.Edges().Count} b={Extent(p.Part)}",
            SketchValue k => $"sketch {R(k.Sketch.Area)} f{k.Sketch.Faces().Count} e{k.Sketch.Edges().Count} b={Extent(k.Sketch)} on {k.Frame} parts " +
                             string.Join(" ", k.Parts.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}=[{Exactly(kv.Value)}]")),
            ErrorValue e => $"error {e.Code}: {e.Message} | {e.Try} | {e.Detail} | {string.Join("; ", e.Where)}",
            NumberValue n => $"number {R(n.Number)} {n.Dimension}",
            VectorValue v => $"vector {R(v.X)} {R(v.Y)} {R(v.Z)}",
            GroupValue g => "group " + string.Join(" ", g.Named.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}=[{Exactly(kv.Value)}]")) +
                            (g.Shape is null ? "" : $" shape=[{Exactly(g.Shape)}]"),
            ListValue l => "list " + string.Join(" ", l.Items.Select(i => $"[{Exactly(i)}]")),
            OffValue o => $"off with {o.Root} handing on [{Exactly(o.Passed)}]",
            _ => $"{value.Kind} {value.Summary}",
        };
        return value is null || value.Warnings.Count == 0 ? what
            : what + " warns " + string.Join(" / ", value.Warnings.Select(w => $"{w.Code}: {w.Message} ({w.Try}) at {string.Join("; ", w.Where)} raised at {w.RaisedAt}"));
    }

    private static string Selection(Value value)
    {
        IEnumerable<string> elements = value switch
        {
            EdgesValue e => e.Edges.Select(x => P(x.Bounds().Center())),
            FacesValue f => f.Faces.Select(x => P(x.Bounds().Center())),
            _ => [],
        };
        var list = elements.Order(StringComparer.Ordinal).ToList();
        var count = value is SelectionValue sv ? sv.Count : -1;
        var head = value is SelectionValue ? $"n={count}" : Summary(value);
        return list.Count == 0 ? head : $"{head} [{string.Join(" ", list.Take(12))}{(list.Count > 12 ? " …" : "")}]";
    }

    /// <summary>Each node's key: its place in the walk of the graph, and its name or operation, the same for every change
    /// of a model, since a change touches only a number.</summary>
    private static Dictionary<NodeId, string> Keys(Graph graph)
    {
        var keys = new Dictionary<NodeId, string>();
        var i = 0;
        foreach (var node in graph.AllNodes())
        {
            keys[node.Id] = $"{++i}:{node.Name ?? node.Operation}";
        }

        return keys;
    }

    private static async Task<Outcome> Evaluate(Evaluator evaluator, Graph graph, List<Task> abandoned)
    {
        var keys = Keys(graph);
        var selections = new System.Collections.Concurrent.ConcurrentDictionary<SelectorPlace, Value>();
        var started = System.Diagnostics.Stopwatch.StartNew();
        var calls = new System.Collections.Concurrent.ConcurrentDictionary<NodeId, CallInputs>();
        var work = Task.Run(() => evaluator.Evaluate(graph, CancellationToken.None, onSelection: r => selections[r.Place] = r.Value, onCall: c => calls[c.Node] = c));
        var first = await Task.WhenAny(work, Task.Delay(Limit, TestContext.Current.CancellationToken));
        if (first != work)
        {
            abandoned.Add(work);
            return new Outcome($"timeout: still running after {Limit.TotalSeconds.ToString(Invariant)} s", [], [], [], [], new Dictionary<NodeId, Value>(), started.Elapsed.TotalMilliseconds);
        }

        IReadOnlyDictionary<NodeId, Value> values;
        try
        {
            values = await work;
        }
        catch (Exception e)
        {
            return new Outcome($"exception: {e.GetType().Name}: {e.Message}", [], [], [], [], new Dictionary<NodeId, Value>(), started.Elapsed.TotalMilliseconds);
        }

        var nodes = new List<(string, string)>();
        var codes = new Dictionary<string, string>(StringComparer.Ordinal);
        var parts = new Dictionary<string, (int, int, int, double)>(StringComparer.Ordinal);
        foreach (var node in graph.AllNodes())
        {
            var key = keys[node.Id];
            if (!values.TryGetValue(node.Id, out var value))
            {
                nodes.Add((key, "no result"));
                continue;
            }

            nodes.Add((key, Summary(value)));
            if (value is ErrorValue { IsNotRun: false } e)
            {
                codes.TryAdd($"{key}|error|{e.Code}", e.Message + (e.Detail is null ? "" : $" [detail: {e.Detail}]"));
            }

            foreach (var w in value.Warnings)
            {
                codes.TryAdd($"{key}|warning|{w.Code}", w.Message + (w.Detail is null ? "" : $" [detail: {w.Detail}]"));
            }

            if (value is PartValue p)
            {
                parts[key] = (p.Part.Solids().Count, p.Part.Faces().Count, p.Part.Edges().Count, p.Part.Volume);
            }
        }

        var chosen = selections.Where(s => keys.ContainsKey(s.Key.Node))
            .ToDictionary(s => $"{keys[s.Key.Node]}|{s.Key.Path}", s => (s.Value is SelectionValue sv ? sv.Count : -1, Selection(s.Value)), StringComparer.Ordinal);
        return new Outcome(null, nodes, codes, chosen, parts, values, started.Elapsed.TotalMilliseconds) { Calls = calls };
    }

    // ----- The numbers a maker would change

    private sealed record Number(NodeId Node, string Label, string[] Path, Literal Literal, string Kind);

    private static IEnumerable<Number> Numbers(Graph graph)
    {
        var keys = Keys(graph);
        foreach (var node in graph.AllNodes())
        {
            // A sketch's geometry and relations hold where the maker drew (positions, a model edge's stored place), which
            // the solve moves: never typed. Its dimensions and Number nodes are.
            if (SketchNodes.IsGeometry(node) && !SketchNodes.IsDerived(node) || (SketchNodes.IsConstraint(node) && !SketchNodes.IsDimension(node)))
            {
                continue;
            }

            var label = keys[node.Id];
            if (SketchNodes.IsDimension(node) && graph.AllNodes().FirstOrDefault(n => n.Operation == Flow.Sketch && SketchNodes.NodesOf(n).Any(c => c.Id == node.Id)) is { } sketch)
            {
                var written = SketchNodes.Text(sketch);
                var at = written.Lines.ToList().IndexOf(node.Id);
                if (at >= 0)
                {
                    label += $" «{written.Text.Split('\n')[at].Trim()}»";
                }
            }

            foreach (var (name, argument) in node.Arguments.OrderBy(a => a.Key, StringComparer.Ordinal))
            {
                foreach (var (path, literal, inCall) in NumbersIn(argument, [name], false))
                {
                    var n = (NumberValue)literal.Value;
                    var kind = n.Dimension switch
                    {
                        // A sketch's offset's distance and a pattern's count (C20) through many values, some refused.
                        Dimension.Length when SketchNodes.IsDerived(node) && name == "distance" => "offset",
                        Dimension.Length when n.Number != 0 => "length",
                        Dimension.Angle when n.Number != 0 => "angle",
                        Dimension.None when !inCall && n.Number >= 1 && n.Number == Math.Floor(n.Number) => SketchNodes.IsDerived(node) ? "copies" : "count",
                        _ => null,
                    };
                    if (kind is not null)
                    {
                        yield return new Number(node.Id, $"{label}.{string.Join(".", path)}", path, literal, kind);
                    }
                }
            }
        }
    }

    private static IEnumerable<(string[] Path, Literal Literal, bool InCall)> NumbersIn(Argument argument, string[] path, bool inCall)
    {
        switch (argument)
        {
            case Literal { Value: NumberValue } literal:
                yield return (path, literal, inCall);
                break;
            case Call call:
                foreach (var (name, inner) in call.Arguments.OrderBy(a => a.Key, StringComparer.Ordinal))
                {
                    foreach (var found in NumbersIn(inner, [.. path, name], true))
                    {
                        yield return found;
                    }
                }

                break;
        }
    }

    private static Argument With(Argument argument, string[] path, int at, Literal literal) =>
        at == path.Length ? literal
        : argument is Call call ? call with { Arguments = call.Arguments.SetItem(path[at], With(call.Arguments[path[at]], path, at + 1, literal)) }
        : throw new InvalidOperationException($"No {string.Join(".", path)} to change.");

    private static Graph Changed(Graph graph, Number number, double value)
    {
        var node = graph[number.Node];
        var n = (NumberValue)number.Literal.Value;
        var literal = new Literal(new NumberValue(value, n.Dimension));
        return graph.Replace(node.WithArgument(number.Path[0], With(node.Arguments[number.Path[0]], number.Path, 1, literal)));
    }

    private static IEnumerable<(string Label, double Value)> Changes(Number number)
    {
        var x = ((NumberValue)number.Literal.Value).Number;
        switch (number.Kind)
        {
            case "length":
                yield return ("×0.5", x * 0.5);
                yield return ("×0.8", x * 0.8);
                yield return ("×1.25", x * 1.25);
                yield return ("×2", x * 2);
                yield return ("+1 mm", x + 1);
                break;
            case "count":
                yield return ("+1", x + 1);
                if (x - 1 >= 1)
                {
                    yield return ("−1", x - 1);
                }

                break;
            case "angle":
                yield return ("+15°", x + 15);
                yield return ("−15°", x - 15);
                break;
            case "copies":
                // A pattern's count from 1 to 12 and back, each from the model as saved.
                foreach (var k in Enumerable.Range(1, 12).Concat(Enumerable.Range(1, 11).Reverse()))
                {
                    yield return ($"={k.ToString(Invariant)}", k);
                }

                break;
            case "offset":
                foreach (var factor in new[] { 0.25, 0.5, 2, 3, 4, 5, 8 })
                {
                    yield return ($"×{factor.ToString(Invariant)}", x * factor);
                }

                break;
        }
    }

    // ----- Where a held sketch's geometry lands

    private static string? Check(Graph graph, Outcome outcome, Held[]? holds)
    {
        if (holds is null || outcome.Fault is not null)
        {
            return null;
        }

        var problems = new List<string>();
        foreach (var held in holds)
        {
            var sketch = graph.AllNodes().FirstOrDefault(n => n.Name == held.Sketch && n.Operation == Flow.Sketch);
            var inner = sketch is null ? [] : SketchNodes.NodesOf(sketch).ToList();
            var entity = inner.FirstOrDefault(n => n.Name == held.Entity);
            var edge = inner.FirstOrDefault(n => n.Name == held.Edge);
            if (entity is null || edge is null || outcome.Values.GetValueOrDefault(entity.Id) is not GroupValue e || outcome.Values.GetValueOrDefault(edge.Id) is not GroupValue m)
            {
                problems.Add($"{held.Entity}/{held.Edge}: not solved");
                continue;
            }

            if (e.Named.GetValueOrDefault(held.Point) is not VectorValue p)
            {
                problems.Add($"{held.Entity}.{held.Point}: none");
                continue;
            }

            if (held.Dimension is null)
            {
                var c = m.Named.GetValueOrDefault("center") as VectorValue;
                var off = c is null ? double.NaN : Math.Sqrt(Math.Pow(p.X - c.X, 2) + Math.Pow(p.Y - c.Y, 2));
                if (!(off < 1e-6))
                {
                    problems.Add($"{held.Entity}.{held.Point} {F(off)} from {held.Edge}'s centre");
                }
            }
            else
            {
                var dimension = inner.First(n => n.Name == held.Dimension);
                var want = dimension.Arguments.GetValueOrDefault("value") is Literal { Value: NumberValue w } ? w.Number : double.NaN;
                if (m.Named.GetValueOrDefault("start") is not VectorValue a || m.Named.GetValueOrDefault("end") is not VectorValue b)
                {
                    problems.Add($"{held.Edge}: no ends");
                    continue;
                }

                var (dx, dy) = (b.X - a.X, b.Y - a.Y);
                var d = Math.Abs((p.X - a.X) * dy - (p.Y - a.Y) * dx) / Math.Sqrt(dx * dx + dy * dy);
                if (!(Math.Abs(d - want) < 1e-6))
                {
                    problems.Add($"{held.Entity}.{held.Point} {F(d)} from {held.Edge}, not {F(want)}");
                }
            }

            // On the solid: within its box seen from above (the soak's sketches are on its top, bottom or the bed, with the
            // sketch's x and y the model's).
            var within = graph.AllNodes().FirstOrDefault(n => n.Name == held.Within);
            if (within is not null && outcome.Values.GetValueOrDefault(within.Id) is PartValue part)
            {
                var box = part.Part.Bounds();
                if (p.X < box.Min.X || p.X > box.Max.X || p.Y < box.Min.Y || p.Y > box.Max.Y)
                {
                    problems.Add($"{held.Entity}.{held.Point} at ({F(p.X)}, {F(p.Y)}) is off {held.Within}");
                }
            }
        }

        return problems.Count == 0 ? "held" : "HELD WRONG: " + string.Join("; ", problems);
    }

    // ----- Drawing, as the app stores a sketch: its model edges' places where they are

    private static async Task<(Graph Graph, string? Problem)> Drawn(Graph graph, Evaluator evaluator)
    {
        var results = await evaluator.Evaluate(graph, TestContext.Current.CancellationToken);
        var s = Commands.Opened(graph, "soak.swarf");
        s = Commands.WithResults(s, s.Graph, results, evaluating: false);
        var drawn = s.Graph;
        foreach (var sketch in s.Graph.AllNodes().Where(n => n.Operation == Flow.Sketch && SketchNodes.NodesOf(n).Any(ModelEdges.Is)).ToList())
        {
            if (SketchCommands.Snapshot(s, sketch.Id) is not { } snapshot)
            {
                return (graph, $"{sketch.Name ?? "a sketch"}: no snapshot (its model edges' places aren't known)");
            }

            drawn = drawn.Replace(snapshot);
        }

        return (drawn, null);
    }

    // ----- The soak

    private sealed record Row(
        string Model, string Number, string Kind, double From, double To, string Change, string Class, string New, string Gone, string Flags,
        string Result, string Held);

    [Fact]
    public async Task Soak()
    {
        if (Environment.GetEnvironmentVariable(Switch) != "1")
        {
            return; // off unless asked for
        }

        var root = Root();
        var output = Environment.GetEnvironmentVariable(OutputSwitch) is { Length: > 0 } o ? o : Path.Combine(Path.GetTempPath(), "swarf-soak");
        Directory.CreateDirectory(output);
        var only = Environment.GetEnvironmentVariable(OnlySwitch);
        var clock = System.Diagnostics.Stopwatch.StartNew();

        var rows = new List<Row>();
        var details = new StringBuilder();
        var baseline = new StringBuilder();
        var inventory = new StringBuilder();
        var findings = new List<string>();
        var abandoned = new List<Task>();
        var slowest = new List<(double Ms, string What)>();
        var counted = new Dictionary<string, int>(StringComparer.Ordinal);
        var disagreements = new List<string>();
        var compared = 0;
        var suppressCompared = 0;
        var suppressRows = new List<(string Model, string Step, int Off, string Errors, bool Back)>();
        void Count(string what, int by = 1) => counted[what] = counted.GetValueOrDefault(what) + by;

        var sources = await Models(root);
        var models = new List<Model>();
        foreach (var (model, problem) in sources)
        {
            if (only is { Length: > 0 } && !model.Name.Contains(only, StringComparison.Ordinal))
            {
                continue;
            }

            if (problem is not null)
            {
                findings.Add($"{model.Name}: {problem}");
                continue;
            }

            models.Add(model);
        }

        // The models whose sketches hold model edges with no place stored are soaked as saved and again as drawn in the
        // app (each place stored where the model now puts it): only then does a change make the sketch follow.
        var all = new List<Model>();
        foreach (var model in models)
        {
            all.Add(model);
            var sketches = model.Graph.AllNodes().Where(n => n.Operation == Flow.Sketch && SketchNodes.NodesOf(n).Any(ModelEdges.Is)).ToList();
            if (!model.Draw && sketches.Count > 0 && sketches.SelectMany(SketchNodes.NodesOf).Where(ModelEdges.Is).Any(e => ModelEdges.Projection.Stored(e) is null))
            {
                all.Add(model with { Name = model.Name + " +drawn", Draw = true });
            }
        }

        foreach (var model in all)
        {
            var evaluator = new Evaluator(scheduler: Evaluator.OneThread);
            var graph = model.Graph;

            // What it holds, for what the soak can and can't speak to.
            var selectors = Selectors.All(graph).ToList();
            var owed = selectors.Count(s => s.Selector.IsOwed);
            var numbered = selectors.Count(s => s.Selector.Steps?.Numbers is not null);
            var noRule = selectors.Count(s => s.Selector.Steps is null);
            var edges = graph.AllNodes().Where(ModelEdges.Is).ToList();
            var sketches = graph.AllNodes().Count(n => n.Operation == Flow.Sketch);
            var held = graph.AllNodes().Count(n => n.Operation == Flow.Sketch && SketchNodes.NodesOf(n).Any(ModelEdges.Is));
            Count("selectors", selectors.Count);
            Count("selectors numbered", numbered);
            Count("selectors with no rule", noRule);
            Count("selectors owed as saved", owed);
            Count("selectors in a model edge", selectors.Count(s => graph.Find(s.Place.Node)?.Node is { } n && ModelEdges.Is(n)));
            Count("sketches", sketches);
            Count("sketches holding model edges", held);
            Count("model edges", edges.Count);
            Count("model edges with a place stored as saved", edges.Count(e => ModelEdges.Projection.Stored(e) is not null));

            // As the app holds it: each selector filled with what it selects, at the first evaluation (D6).
            graph = await Selectors.Filled(graph, evaluator, TestContext.Current.CancellationToken);
            if (model.Draw)
            {
                var (drawn, problem) = await Drawn(graph, evaluator);
                if (problem is not null)
                {
                    findings.Add($"{model.Name}: {problem}");
                }

                graph = drawn;
                Count("model edges with a place stored once drawn", graph.AllNodes().Where(ModelEdges.Is).Count(e => ModelEdges.Projection.Stored(e) is not null));
            }

            var before = await Evaluate(evaluator, graph, abandoned);
            slowest.Add((before.Milliseconds, $"{model.Name}, as saved"));
            var numbers = Numbers(graph).Where(n => model.Only is null || graph.Find(n.Node)?.Node.Name is { } named && model.Only.Contains(named) && n.Path[0] != "at").ToList();
            var taken = numbers;
            var sampled = "";
            if (numbers.Count > MostNumbers)
            {
                var k = (numbers.Count + MostNumbers - 1) / MostNumbers;
                taken = [.. numbers.Where((_, i) => i % k == 0)];
                sampled = $" (sampled: every {k.ToString(Invariant)}th of {numbers.Count.ToString(Invariant)} in the graph's order)";
            }

            inventory.Append(Invariant, $"| {model.Name} | {model.Source} | {graph.AllNodes().Count()} | {selectors.Count} ({numbered} numbered, {noRule} no rule, {owed} owed as saved) | {sketches} | {held} | {edges.Count} ({edges.Count(e => ModelEdges.Projection.Stored(e) is not null)} stored) | {taken.Count}{sampled} |\n");

            baseline.Append(Invariant, $"## {model.Name}\n\n");
            if (before.Fault is not null)
            {
                findings.Add($"{model.Name}: as saved, {before.Fault}");
                baseline.Append(Invariant, $"FAULT {before.Fault}\n\n");
                continue;
            }

            foreach (var (key, summary) in before.Nodes)
            {
                baseline.Append(Invariant, $"- {key}: {summary}\n");
            }

            foreach (var (place, (_, summary)) in before.Selections.OrderBy(s => s.Key, StringComparer.Ordinal))
            {
                baseline.Append(Invariant, $"- selector {place}: {summary}\n");
            }

            var heldBefore = Check(graph, before, model.Holds);
            if (heldBefore is not null)
            {
                baseline.Append(Invariant, $"- held: {heldBefore}\n");
            }

            baseline.Append('\n');
            if (before.Codes.Count > 0)
            {
                findings.Add($"{model.Name}: not clean as saved: {string.Join("; ", before.Codes.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => $"{c.Key}: {c.Value}"))}");
            }

            var result = before.Nodes[^1].Key; // the model's result: its last node
            var timedOut = false;
            foreach (var number in taken)
            {
                foreach (var (label, value) in Changes(number))
                {
                    if (timedOut)
                    {
                        break;
                    }

                    var changed = Changed(graph, number, value);
                    var now = await Evaluate(evaluator, changed, abandoned);
                    slowest.Add((now.Milliseconds, $"{model.Name}, {number.Label} {label}"));

                    // The evaluator that has seen every change before this one, and one that caches nothing at all (not even
                    // within its run), must agree on every node to the bit (C12): a result served from the cache is the one
                    // it would work out. And so must each function's body, previewed with each call's inputs.
                    if (now.Fault is null)
                    {
                        var uncached = new Evaluator(scheduler: Evaluator.OneThread) { Caches = false };
                        var cold = await Evaluate(uncached, changed, abandoned);
                        foreach (var call in now.Calls.Values.OrderBy(c => c.Node.Value, StringComparer.Ordinal))
                        {
                            if (changed.Function(call.Function) is not { } function)
                            {
                                continue;
                            }

                            var warmBody = await evaluator.Preview(changed, function, call.Inputs, TestContext.Current.CancellationToken);
                            var coldBody = await uncached.Preview(changed, function, call.Inputs, TestContext.Current.CancellationToken);
                            foreach (var node in new Graph(function.Body).AllNodes())
                            {
                                var (w, c) = (Exactly(warmBody.GetValueOrDefault(node.Id)), Exactly(coldBody.GetValueOrDefault(node.Id)));
                                if (w != c)
                                {
                                    disagreements.Add($"{model.Name}: {number.Label} {label}: {function.Name}'s {node.Name ?? node.Operation}, called at {call.Node}: warm {w}; cold {c}");
                                }
                            }
                        }

                        compared++;
                        foreach (var node in changed.AllNodes())
                        {
                            var (w, c) = (Exactly(now.Values.GetValueOrDefault(node.Id)), Exactly(cold.Values.GetValueOrDefault(node.Id)));
                            if (w != c)
                            {
                                disagreements.Add($"{model.Name}: {number.Label} {label}: {node.Name ?? node.Operation}: warm {w}; cold {c}");
                            }
                        }

                        foreach (var (place, (_, summary)) in cold.Selections)
                        {
                            if (!now.Selections.TryGetValue(place, out var warm) || warm.Summary != summary)
                            {
                                disagreements.Add($"{model.Name}: {number.Label} {label}: selector {place}: warm {(now.Selections.ContainsKey(place) ? warm.Summary : "(none)")}; cold {summary}");
                            }
                        }
                    }
                    var from = ((NumberValue)number.Literal.Value).Number;
                    string cls, fresh = "", gone = "", flags = "", outcome = "";
                    var heldNow = "";
                    if (now.Fault is not null)
                    {
                        cls = now.Fault.StartsWith("timeout", StringComparison.Ordinal) ? "timeout" : "fault";
                        fresh = now.Fault;
                        timedOut = cls == "timeout";
                        findings.Add($"{model.Name}: {number.Label} {F(from)} → {F(value)} ({label}): {now.Fault}");
                    }
                    else
                    {
                        var added = now.Codes.Keys.Where(k => !before.Codes.ContainsKey(k)).Order(StringComparer.Ordinal).ToList();
                        var lost = before.Codes.Keys.Where(k => !now.Codes.ContainsKey(k)).Order(StringComparer.Ordinal).ToList();
                        var codes = added.Select(k => k.Split('|')[2]).Distinct(StringComparer.Ordinal).ToList();
                        var newErrors = added.Any(k => k.Split('|')[1] == "error");
                        cls = codes.Any(FaultCodes.Contains) ? "fault"
                            : codes.Any(IsFollowing) ? "following"
                            : codes.Any(SelectorCodes.Contains) ? "selector"
                            : newErrors ? "error"
                            : codes.Count > 0 ? "warning"
                            : "quiet";
                        fresh = string.Join(" ", added.Select(k => k.Split('|') is var p ? $"{p[1]}:{p[2]}@{p[0]}" : k));
                        gone = string.Join(" ", lost.Select(k => k.Split('|') is var p ? $"{p[1]}:{p[2]}@{p[0]}" : k));

                        var f = new List<string>();
                        var nodesSame = now.Nodes.Select(n => n.Summary).SequenceEqual(before.Nodes.Select(n => n.Summary));
                        var selectionsSame = now.Selections.Count == before.Selections.Count &&
                                             now.Selections.All(s => before.Selections.TryGetValue(s.Key, out var b) && b.Summary == s.Value.Summary);
                        if (nodesSame && selectionsSame)
                        {
                            f.Add("no-effect");
                        }

                        foreach (var (key, part) in now.Parts.OrderBy(p => p.Key, StringComparer.Ordinal))
                        {
                            if (before.Parts.TryGetValue(key, out var was))
                            {
                                if (was.Solids != part.Solids)
                                {
                                    f.Add($"solids:{key}:{was.Solids}→{part.Solids}");
                                }
                                else if (was.Faces != part.Faces || was.Edges != part.Edges)
                                {
                                    f.Add($"topology:{key}");
                                }
                            }
                            else
                            {
                                f.Add($"part-appeared:{key}");
                            }
                        }

                        foreach (var key in before.Parts.Keys.Where(k => !now.Parts.ContainsKey(k)).Order(StringComparer.Ordinal))
                        {
                            f.Add($"part-lost:{key}");
                        }

                        foreach (var (place, (count, _)) in now.Selections.OrderBy(s => s.Key, StringComparer.Ordinal))
                        {
                            if (before.Selections.TryGetValue(place, out var was) && was.Count != count)
                            {
                                f.Add($"selection-count:{place}:{was.Count}→{count}");
                            }
                        }

                        heldNow = Check(changed, now, model.Holds) ?? "";
                        if (heldNow.StartsWith("HELD WRONG", StringComparison.Ordinal))
                        {
                            f.Add("held-wrong");
                        }

                        flags = string.Join(" ", f);
                        outcome = now.Parts.TryGetValue(result, out var r) && before.Parts.TryGetValue(result, out var w0)
                            ? $"v {G(w0.Volume)}→{G(r.Volume)} f {w0.Faces}→{r.Faces} e {w0.Edges}→{r.Edges}"
                            : now.Nodes[^1].Summary;

                        // Written out for looking at by hand: everything not quiet, every quiet one with a flag, and a fifth of
                        // the rest, by their place in the table.
                        if (cls != "quiet" || flags.Length > 0 || rows.Count % 5 == 0)
                        {
                            details.Append(Invariant, $"### row {rows.Count + 2}: {model.Name} | {number.Label} {F(from)} → {F(value)} ({label}) | {cls} | {flags}\n");
                            foreach (var k in added)
                            {
                                details.Append(Invariant, $"  + {k}: {now.Codes[k]}\n");
                            }

                            foreach (var k in lost)
                            {
                                details.Append(Invariant, $"  - {k}: {before.Codes[k]}\n");
                            }

                            for (var i = 0; i < now.Nodes.Count && i < before.Nodes.Count; i++)
                            {
                                if (now.Nodes[i].Summary != before.Nodes[i].Summary)
                                {
                                    details.Append(Invariant, $"  node {now.Nodes[i].Key}\n    was {before.Nodes[i].Summary}\n    now {now.Nodes[i].Summary}\n");
                                }
                            }

                            foreach (var (place, (_, summary)) in now.Selections.OrderBy(s => s.Key, StringComparer.Ordinal))
                            {
                                var was = before.Selections.TryGetValue(place, out var b) ? b.Summary : "(none)";
                                if (was != summary)
                                {
                                    details.Append(Invariant, $"  selector {place}\n    was {was}\n    now {summary}\n");
                                }
                            }

                            if (heldNow.Length > 0)
                            {
                                details.Append(Invariant, $"  {heldNow}\n");
                            }

                            details.Append('\n');
                        }
                    }

                    rows.Add(new Row(model.Name, number.Label, number.Kind, from, value, label, cls, fresh, gone, flags, outcome, heldNow));
                }
            }

            // ----- Suppress and back (D2 of docs/format-4.md, "Suppress"), after the numbers, so their rows are as they
            // were: each step the model can switch off, suppressed, against an evaluator that caches nothing; and back on,
            // where every node must give what it gave as saved. Sampled evenly where a model has many.
            var steps = graph.EveryNode().Where(n => !n.Suppressed && HandingOn.CanSuppress(graph, n.Id)).ToList();
            if (steps.Count > MostSuppressed)
            {
                var k = (steps.Count + MostSuppressed - 1) / MostSuppressed;
                steps = [.. steps.Where((_, i) => i % k == 0)];
            }

            foreach (var step in steps)
            {
                var label = $"{step.Name ?? step.Operation} off";
                var off = graph.Replace(step with { Suppressed = true });
                var offNow = await Evaluate(evaluator, off, abandoned);
                slowest.Add((offNow.Milliseconds, $"{model.Name}, {label}"));
                if (offNow.Fault is not null)
                {
                    findings.Add($"{model.Name}: {label}: {offNow.Fault}");
                    continue;
                }

                var cold = await Evaluate(new Evaluator(scheduler: Evaluator.OneThread) { Caches = false }, off, abandoned);
                suppressCompared++;
                foreach (var node in off.AllNodes())
                {
                    var (w, c) = (Exactly(offNow.Values.GetValueOrDefault(node.Id)), Exactly(cold.Values.GetValueOrDefault(node.Id)));
                    if (w != c)
                    {
                        disagreements.Add($"{model.Name}: {label}: {node.Name ?? node.Operation}: warm {w}; cold {c}");
                    }
                }

                var offCount = offNow.Values.Values.Count(v => v is OffValue);
                var newErrors = offNow.Codes.Keys.Where(k => k.Split('|')[1] == "error" && !before.Codes.ContainsKey(k)).Order(StringComparer.Ordinal).ToList();
                var back = await Evaluate(evaluator, graph, abandoned);
                var same = back.Fault is null && back.Nodes.Select(n => n.Summary).SequenceEqual(before.Nodes.Select(n => n.Summary)) &&
                           back.Selections.Count == before.Selections.Count &&
                           back.Selections.All(s => before.Selections.TryGetValue(s.Key, out var b) && b.Summary == s.Value.Summary);
                if (!same)
                {
                    disagreements.Add($"{model.Name}: {label}, then back on: not as saved");
                }

                suppressRows.Add((model.Name, label, offCount, string.Join(" ", newErrors.Select(k => k.Split('|') is var p ? $"{p[2]}@{p[0]}" : k)), same));
            }
        }

        // ----- Written out

        static string Csv(string x) => x.Contains(',') || x.Contains('"') || x.Contains('\n') ? "\"" + x.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : x;
        var table = new StringBuilder("model,number,kind,from,to,change,class,new,gone,flags,result,held\n");
        foreach (var r in rows)
        {
            table.Append(string.Join(",", new[] { r.Model, r.Number, r.Kind, F(r.From), F(r.To), r.Change, r.Class, r.New, r.Gone, r.Flags, r.Result, r.Held }.Select(Csv))).Append('\n');
        }

        await File.WriteAllTextAsync(Path.Combine(output, "soak-results.csv"), table.ToString(), TestContext.Current.CancellationToken);
        var suppressed = new StringBuilder("model,step,off,new errors,back on as saved\n");
        foreach (var r in suppressRows)
        {
            suppressed.Append(string.Join(",", new[] { r.Model, r.Step, r.Off.ToString(Invariant), r.Errors, r.Back ? "yes" : "NO" }.Select(Csv))).Append('\n');
        }

        await File.WriteAllTextAsync(Path.Combine(output, "soak-suppress.csv"), suppressed.ToString(), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(output, "soak-details.md"), details.ToString(), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(output, "soak-baseline.md"), baseline.ToString(), TestContext.Current.CancellationToken);

        string[] classes = ["quiet", "selector", "following", "warning", "error", "fault", "timeout"];
        var report = new StringBuilder();
        report.Append(Invariant, $"# Soak\n\n{all.Count} models soaked, {rows.Count} changes. Took {clock.Elapsed.TotalSeconds:0} s (the only figure here that depends on the machine).\n\n");
        report.Append("## By class\n\n| class | changes |\n|---|---|\n");
        foreach (var c in classes)
        {
            report.Append(Invariant, $"| {c} | {rows.Count(r => r.Class == c)} |\n");
        }

        report.Append(Invariant, $"\nQuiet with a flag: {rows.Count(r => r.Class == "quiet" && r.Flags.Length > 0)}; ");
        foreach (var flag in new[] { "no-effect", "topology", "solids", "selection-count", "part-lost", "part-appeared", "held-wrong" })
        {
            report.Append(Invariant, $"{flag} {rows.Count(r => r.Class == "quiet" && r.Flags.Split(' ').Any(f => f.StartsWith(flag, StringComparison.Ordinal)))}; ");
        }

        // Whether every held point was at its dimension from its edge and on the part, at every change (the soak's own
        // models, which say what they hold): a change can be quiet while a point lands on the wrong side, so it is shown
        // beside the classes, not only in the details.
        report.Append("\n\n## By model\n\n| model | " + string.Join(" | ", classes) + " | held |\n|---|" + string.Concat(classes.Select(_ => "---|")) + "---|\n");
        foreach (var model in all)
        {
            var holding = rows.Where(r => r.Model == model.Name && r.Held.Length > 0).ToList();
            // A sketch that didn't solve holds nothing anywhere: counted apart, as its error already says so.
            var unsolved = holding.Count(r => r.Held != "held" && r.Held.Contains("not solved", StringComparison.Ordinal));
            var wrong = holding.Count(r => r.Held != "held") - unsolved;
            var held = holding.Count == 0 ? "—"
                : (wrong == 0 ? $"right at all {holding.Count - unsolved} solved" : $"WRONG at {wrong} of {holding.Count - unsolved} solved") +
                  (unsolved > 0 ? $", {unsolved} not solved" : "");
            report.Append(Invariant, $"| {model.Name} | {string.Join(" | ", classes.Select(c => rows.Count(r => r.Model == model.Name && r.Class == c)))} | {held} |\n");
        }

        report.Append("\n## By code (changes in which the code newly appeared, by class)\n\n| code | changes | classes |\n|---|---|---|\n");
        var byCode = rows.SelectMany(r => r.New.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(t => (Code: t.Split('@')[0], Row: r)).DistinctBy(x => x.Code))
            .GroupBy(x => x.Code, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal);
        foreach (var g in byCode)
        {
            report.Append(Invariant, $"| {g.Key} | {g.Count()} | {string.Join(", ", g.GroupBy(x => x.Row.Class).Select(c => $"{c.Key} {c.Count()}"))} |\n");
        }

        report.Append("\n## What the models hold\n\n");
        foreach (var (what, n) in counted.OrderBy(c => c.Key, StringComparer.Ordinal))
        {
            report.Append(Invariant, $"- {what}: {n}\n");
        }

        report.Append("\n| model | source | nodes | selectors | sketches | holding model edges | model edges | numbers changed |\n|---|---|---|---|---|---|---|---|\n");
        report.Append(inventory);
        report.Append("\n## Findings (baseline, faults, timeouts)\n\n");
        foreach (var f in findings)
        {
            report.Append(Invariant, $"- {f}\n");
        }

        report.Append(Invariant, $"\n## Warm against cold\n\nAt each of {compared} changes, the evaluator that had seen the changes before it and one that caches nothing: {disagreements.Count} disagreements.\n\n");
        foreach (var d in disagreements)
        {
            report.Append(Invariant, $"- {d}\n");
        }

        report.Append(Invariant, $"\n## Suppress and back\n\n{suppressRows.Count} steps suppressed, each compared with an evaluator that caches nothing ({suppressCompared} compared), and switched back on: {suppressRows.Count(r => !r.Back)} not as saved after; {suppressRows.Count(r => r.Errors.Length > 0)} with a new error (a node given what a step hands on, of a kind it doesn't take, says so: soak-suppress.csv names each).\n");
        report.Append("\n## Slowest evaluations\n\n");
        foreach (var (ms, what) in slowest.OrderByDescending(s => s.Ms).Take(10))
        {
            report.Append(Invariant, $"- {ms:0} ms: {what}\n");
        }

        await File.WriteAllTextAsync(Path.Combine(output, "soak-summary.md"), report.ToString(), TestContext.Current.CancellationToken);
        TestContext.Current.TestOutputHelper?.WriteLine($"Soak: {rows.Count} changes of {all.Count} models in {clock.Elapsed.TotalSeconds:0} s, written to {output}.");
        Assert.True(abandoned.Count == 0, $"{abandoned.Count} evaluations ran past {Limit.TotalSeconds} s: see soak-summary.md in {output}.");
        Assert.True(disagreements.Count == 0, $"A warm evaluator and a cold one disagreed {disagreements.Count} times: see soak-summary.md in {output}. The first: {disagreements.FirstOrDefault()}");
    }
}
