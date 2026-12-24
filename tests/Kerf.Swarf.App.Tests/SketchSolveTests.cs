using System.Globalization;
using System.Text;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A sketch is solved from its nodes, not through its text (docs/format-4.md, D11, work item S1). Every sketch Swarf
/// has (each starter, each example's, each kept file's) and a set of hard ones were solved both ways, through the text
/// form as before and from the nodes, and agreed to the last bit: every node's result and the sketch's, errors and
/// warnings by code, words, places and cause. The solves through the text were recorded then, and the solve from the
/// nodes must still give them. The text form must describe the same sketch: nodes to text to nodes gives the same nodes,
/// and Kerf's ids from the text are the solve's.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(25, "Every sketch of the examples and kept files solved several ways: 37 s in all on a quiet machine, 65 s on a loaded one, up to 25 s a case (24 November 2026).")]
public sealed partial class SketchSolveTests
{
    private static readonly CancellationToken Token = TestContext.Current.CancellationToken;

    // ----- What's solved

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Number(string name, Argument value) => Node.Create("value.number", 1, ("value", value)).WithName(name);

    // A sketch from the text form, its geometry given fixed ids, so what's recorded doesn't change from run to run.
    private static Node Sketch(string text, params Node[] numbers) => Fixed(SketchNodes.Create(text, numbers));

    private static Node Fixed(Node sketch)
    {
        var nodes = SketchNodes.NodesOf(sketch);
        var ids = nodes.Select((n, i) => (n.Id, New: new NodeId($"id-{i:D3}"))).ToDictionary(x => x.Id, x => x.New);
        ids[sketch.Id] = new NodeId("id-sketch"); // its origin (D11) is a reference to the sketch itself
        Argument Map(Argument a) => a switch
        {
            NodeReference r when ids.TryGetValue(r.Node, out var to) => new NodeReference(to),
            PathReference { Root: NodeReference r } p when ids.TryGetValue(r.Node, out var to) => p with { Root = new NodeReference(to) },
            _ => a,
        };
        return sketch.WithBlocks(Block.Of(SketchNodes.Nodes, [.. nodes.Select(n => n with
        {
            Id = ids[n.Id],
            Arguments = n.Arguments.Aggregate(n.Arguments, (d, kv) => d.SetItem(kv.Key, Map(kv.Value))),
        })])) with { Id = new NodeId("id-sketch") };
    }

    private const string Rectangle = """
        line bottom (0, 0) (40, 0)
        line right (40, 0) (40, 20)
        line top (40, 20) (0, 20)
        line left (0, 20) (0, 0)
        coincident bottom.end right.start
        coincident right.end top.start
        coincident top.end left.start
        coincident left.end bottom.start
        horizontal bottom
        horizontal top
        vertical left
        vertical right
        fix bottom.start
        """;

    /// <summary>The hard ones: each a graph whose last node is the sketch.</summary>
    private static IEnumerable<(string Name, Graph Graph)> Hard()
    {
        Graph One(Node sketch) => Graph.Of(sketch);

        yield return ("under-constrained", One(Sketch("""
            line a (0, 0) (10, 1)
            line b (10, 1) (12, 8)
            line c (12, 8) (0, 0)
            coincident a.end b.start
            coincident b.end c.start
            length a = 10 mm
            """)));
        yield return ("over-constrained", One(Sketch(Rectangle + "\nlength bottom = 40 mm\nlength left = 20 mm\nhorizontal bottom\ndistance bottom.start bottom.end = 40 mm")));
        yield return ("conflicting", One(Sketch(Rectangle + "\nlength bottom = 40 mm\nlength top = 30 mm\nlength left = 20 mm")));
        yield return ("construction", One(Sketch("""
            circle guide (0, 0) 10 construction
            point centre (0, 0) construction
            line a (10, 0) (-5, 8.66)
            line b (-5, 8.66) (-5, -8.66)
            line c (-5, -8.66) (10, 0)
            coincident a.end b.start
            coincident b.end c.start
            coincident c.end a.start
            on a.start guide
            on b.start guide
            on c.start guide
            equal a b
            equal b c
            fix centre at (0, 0)
            concentric guide centre
            radius guide = 10 mm
            horizontal centre a.start
            """)));
        yield return ("arcs and tangents", One(Sketch("""
            line base (0, 0) (30, 0)
            arc round (30, 10) (30, 0) (40, 10)
            line up (40, 10) (40, 30)
            line top (40, 30) (0, 30)
            line back (0, 30) (0, 0)
            coincident base.end round.start
            coincident round.end up.start
            coincident up.end top.start
            coincident top.end back.start
            coincident back.end base.start
            tangent base round
            tangent round up
            horizontal base
            vertical back
            fix base.start
            radius round = 10 mm
            length back = 30 mm
            hdistance base.start up.start = 40 mm
            arc-angle round
            """)));
        yield return ("symmetric line ends", One(Sketch("""
            line axis (0, -5) (0, 25) construction
            line a (-12, 0) (11, 1)
            line b (11, 1) (0, 20)
            line c (0, 20) (-12, 0)
            coincident a.end b.start
            coincident b.end c.start
            coincident c.end a.start
            vertical axis
            fix axis.start
            symmetric a.start a.end about axis
            on c.start axis
            horizontal a
            length a = 24 mm
            vdistance a.start c.start = 20 mm
            length axis = 30 mm
            """)));
        yield return ("horizontal and vertical distances", One(Sketch("""
            point p (1, 2)
            point q (11, 7)
            line l (0, 0) (5, 5)
            fix p at (0, 0)
            hdistance p q = 12 mm
            vdistance p q = 0.5 in
            coincident l.start p
            coincident l.end q
            """)));
        yield return ("fixed point", One(Sketch("""
            point p (3, 4) construction
            point hole (10, 10)
            fix p at (5, 6)
            distance p hole = 8 mm
            horizontal p hole
            circle c (5, 6) 3
            concentric c p
            diameter c = 6 mm
            """)));
        yield return ("angles", One(Sketch("""
            line a (0, 0) (20, 0)
            line b (20, 0) (30, 15)
            line c (30, 15) (0, 0)
            coincident a.end b.start
            coincident b.end c.start
            coincident c.end a.start
            horizontal a
            fix a.start
            length a = 20 mm
            angle a b = 60°
            angle b c = 30 deg
            angle a c
            """)));
        yield return ("mixed units", One(Sketch("""
            line bottom (0, 0) (25, 0)
            line right (25, 0) (25, 20)
            line top (25, 20) (0, 20)
            line left (0, 20) (0, 0)
            circle hole (12, 10) 0.1 in
            coincident bottom.end right.start
            coincident right.end top.start
            coincident top.end left.start
            coincident left.end bottom.start
            horizontal bottom
            horizontal top
            vertical left
            vertical right
            fix bottom.start
            length bottom = 1 in
            length left = 2 cm
            radius hole = 3 mm
            hdistance bottom.start hole.center = 0.5 in
            vdistance bottom.start hole.center = 10 mm
            """)));
        yield return ("many relations", One(Sketch("""
            line a (0, 0) (20, 0)
            line b (0, 10) (20, 11)
            line c (0, 20) (20, 19)
            line d (5, -5) (5, 30) construction
            point m (10, 0)
            circle e (40, 5) 4
            circle f (40, 20) 5
            arc g (60, 0) (65, 0) (60, 5)
            parallel a b
            perpendicular a d
            collinear a c
            equal e f
            midpoint m a
            on m a within
            fix a.start
            fix d
            """)));
        yield return ("points only", One(Sketch("""
            point p (1, 2)
            point q (5, 5)
            fix p
            fix q
            """)));
        yield return ("a path", One(Sketch("""
            line a (0, 0) (10, 0)
            arc b (10, 5) (10, 0) (15, 5)
            line c (15, 5) (15, 20)
            coincident a.end b.start
            coincident b.end c.start
            tangent a b
            tangent b c
            fix a.start
            horizontal a
            """)));
        yield return ("path beside a face", One(Sketch(Rectangle + "\nline tail (50, 0) (60, 5)\nlength bottom = 40 mm\nlength left = 20 mm")));
        yield return ("nothing drawn", One(Sketch("line a (0, 0) (10, 0) construction\nfix a")));
        yield return ("empty", One(Fixed(Node.Create(Flow.Sketch, 1).WithBlocks(Block.Of(SketchNodes.Nodes))) with { Id = new NodeId("id-sketch") }));
        yield return ("Kerf refuses a point", One(Sketch("line a (0, 0) (10, 0)\nline b (10, 0) (10, 10)\ncoincident a.middle b.start")));
        yield return ("a line of no length", One(Sketch("line a (0, 0) (0, 0)\nline b (0, 0) (10, 10)\ncoincident a.end b.start")));
        yield return ("driven only", One(Sketch(Rectangle + "\ncircle r (20, 10) 4\nlength bottom\nlength left\nradius r")));

        // Values: named dimensions, numbers in the sketch, a number above it, an inch number, and values of the wrong kind.
        yield return ("named dimensions", One(Sketch(Rectangle + "\nwidth: length bottom = 40 mm\nheight: length left = width\nlength top = width")));
        yield return ("values from numbers", One(Sketch(Rectangle + "\nlength bottom = w\nlength left = h", Number("w", Mm(45)), Number("h", Literal.Number(1, NumberUnit.Inch)))));
        var outside = Number("outside", Literal.Number(2, NumberUnit.Inch)) with { Id = new NodeId("id-outside") };
        yield return ("a value from above", Graph.Of(outside, Fixed(SketchNodes.WithText(Node.Create(Flow.Sketch, 1).WithBlocks(Block.Of(SketchNodes.Nodes)),
            Rectangle + "\nlength bottom = outside\nlength left = 20 mm", (name, _) => name == "outside" ? new NodeReference(outside.Id) : null).Sketch!)));
        yield return ("an angle for a length", One(Sketch(Rectangle + "\nturn: angle bottom right = 90°\nlength bottom = turn\nlength left = 20 mm")));
        var lengthForAngle = Sketch("line a (0, 0) (20, 0)\nline b (20, 0) (30, 15)\ncoincident a.end b.start\nfix a.start\nhorizontal a\nangle a b = 45°");
        yield return ("a length for an angle", One(SketchNodes.With(lengthForAngle, SketchNodes.NodesOf(lengthForAngle)[^1].Id, n => n.WithArgument("value", Mm(5)))));
        var plain = Sketch(Rectangle + "\nlength bottom = 40 mm\nangle bottom right = 90°");
        yield return ("plain numbers", One(SketchNodes.With(SketchNodes.With(plain, SketchNodes.NodesOf(plain)[^2].Id, n => n.WithArgument("value", Literal.Number(40, null))),
            SketchNodes.NodesOf(plain)[^1].Id, n => n.WithArgument("value", Literal.Number(90, null)))));

        // Unnamed geometry, as sketch mode might leave it: named by its id in Kerf's sketch.
        var unnamed = Sketch(Rectangle);
        yield return ("unnamed geometry", One(SketchNodes.With(unnamed, SketchNodes.NodesOf(unnamed)[0].Id, n => n.WithName(null))));

        // A node that can't be read: a line without its end.
        var broken = Sketch(Rectangle);
        yield return ("a node that can't be read", One(SketchNodes.With(broken, SketchNodes.NodesOf(broken)[1].Id, n => n with { Arguments = n.Arguments.Remove("end") })));

        // Every starter, the polygon with a few counts of sides too.
        foreach (var kind in Starters.Kinds)
        {
            yield return ($"starter {kind}", One(Sketch(Starters.Of(kind))));
        }

        foreach (var sides in new[] { 3, 5, 8, 12 })
        {
            yield return ($"starter Polygon, {sides} sides", One(Sketch(Starters.Of("Polygon", sides))));
        }
    }

    private static IEnumerable<(string Name, Graph Graph)> Examples() =>
    [
        ("example bracket", State.Examples.Bracket()), ("example sketched-link", State.Examples.SketchedLink()),
        ("example constrained-link", State.Examples.ConstrainedLink()), ("example hole-plate", State.Examples.HolePlate()),
        ("example spacer", State.Examples.Spacer()), ("example gridfinity-bin", State.Examples.GridfinityBin()),
        ("example insert-mount", State.Examples.InsertMount()),
    ];

    private static IEnumerable<(string Name, Graph Graph)> KeptFiles()
    {
        var root = FilesRoot();
        foreach (var path in Directory.EnumerateFiles(root, "*.swarf", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            yield return ("kept " + Path.GetRelativePath(root, path).Replace('\\', '/'), GraphFile.Read(File.ReadAllText(path)));
        }
    }

    private static string FilesRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "files");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("No tests/files folder above the tests.");
    }

    private static IEnumerable<(string Name, Graph Graph)> Everything() => Hard().Concat(Examples()).Concat(KeptFiles());

    // ----- Solving one sketch as the evaluator does, given what its dimensions' values came to

    // References (F11b): each reference's edge where the evaluation put it, as the evaluator gives the solve.
    private sealed record Case(string Name, Graph Graph, Node Sketch, IReadOnlyDictionary<NodeId, Value> Given, IReadOnlyDictionary<NodeId, Value> References);

    private static async Task<List<Case>> Cases()
    {
        var cases = new List<Case>();
        foreach (var (name, graph) in Everything())
        {
            var results = await new Evaluator().Evaluate(graph, Token);
            var k = 0;
            foreach (var sketch in graph.EveryNode().Where(n => n.Operation == Flow.Sketch))
            {
                // A sketch in a function's body (the Gridfinity bin's Outline) has no one set of values: its dimensions are
                // sums of the function's inputs, solved anew at each call, whose results the kept files hold. Only the
                // graph's own sketches have values here to solve them with.
                if (graph.Find(sketch.Id)?.Function is not null)
                {
                    continue;
                }

                k++;
                var given = new Dictionary<NodeId, Value>();
                foreach (var (id, (argument, problem)) in SketchNodes.Values(sketch))
                {
                    given[id] = problem is not null
                        ? new ErrorValue("swarf.sketch-value", $"It can't take its value: {problem}")
                        : Of(results, argument!) ?? throw new Xunit.Sdk.XunitException($"{name}: the value of a dimension in {sketch.Name} wasn't worked out.");
                }

                var references = SketchNodes.NodesOf(sketch).Where(ModelEdges.Is)
                    .ToDictionary(n => n.Id, n => results.GetValueOrDefault(n.Id) ?? throw new Xunit.Sdk.XunitException($"{name}: a reference wasn't worked out."));
                cases.Add(new Case($"{name}: {sketch.Name ?? $"sketch {k}"}", graph, sketch, given, references));
            }
        }

        return cases;
    }

    // What an argument came to: a node's result, or a step into it.
    private static Value? Of(IReadOnlyDictionary<NodeId, Value> results, Argument argument)
    {
        switch (argument)
        {
            case Literal l:
                return l.Value; // another dimension's typed value
            case NodeReference r:
                return results.GetValueOrDefault(r.Node);
            case PathReference { Root: NodeReference root } p:
                var value = results.GetValueOrDefault(root.Node);
                foreach (var step in p.Steps)
                {
                    value = (step, value) switch
                    {
                        (NameStep n, GroupValue g) => g.Named.GetValueOrDefault(n.Name),
                        (NameStep n, SketchValue k) => k.Parts.GetValueOrDefault(n.Name),
                        _ => null,
                    };
                }

                return value;
            default:
                return null;
        }
    }

    private static SketchNodes.Solved FromNodes(Case c) => SketchNodes.Evaluate(c.Sketch, c.Given, id => c.Graph.Find(id)?.Node.Name, c.References);

    // ----- The comparison

    // The solves through the text form, recorded while both ways were in the code and agreed to the last bit on every
    // sketch here (S1): what solving from the nodes must give. Never written again; a new case is added to it by hand,
    // from a solve checked by hand. (F11 changed the starters, which hold themselves to the sketch's origin where they
    // fixed a point, and the empty sketch: those cases, and the kept files and example drawn from them, were written
    // again, each checked by hand to differ only in how it is held. The geometry is the same to the bit but for the
    // polygons: held to the origin by coincident, the solver lands their corners a few units in the last place away,
    // so the triangle's area is 519.6152422706632 where it was 519.6152422706633 and a corner at y = -10 is
    // -10.000000000000002. Well within what the kept files are held to, and recorded as it is now.)
    // (F11b added the kept files with model edges, which the text form can't solve: each recorded from the nodes, its
    // model edge given as the evaluator gives it (renamed from references before the format froze, and two added: a rim
    // gone that nothing is held to, and a hole left on the other side of an edge, at (-30, 0) with the edge at x = -20), and checked by hand: the hole 10 mm in from a 60 × 30 plate's left and
    // front edges at (-20, -5); the ring about the boss's rim at (5, 3); the circle 10 mm from the box's left bottom edge
    // at x = -10; and each failure by its code.)
    // (21 November 2026: Kerf's warning that curves enclose nothing, in a drawn sketch, is said in Swarf's words with what
    // to do; the three cases holding it were given those words by hand, nothing else changed.)
    // (22 November 2026, ellipses and splines: four kept files added, each checked by hand: the ellipse of radii 20 and 5,
    // area π · 100; the closed spline, area 260 as an independent integration of its B-spline gives (Kerf.Swarf.Core.Tests);
    // an ellipse with no axis and a spline of two points, each by its words. The words of "nothing drawn" and of a model
    // edge that is an ellipse were changed by hand, as sketches now hold ellipses and splines.)
    // (22 November 2026, patterns and offsets: nine kept files added, recorded from the nodes, each checked by hand: the
    // plate of 60 × 20 and its five holes, seven faces of a rim and six holes, area 900π; the rectangle and its offset,
    // 44 × 24 in all; and the six refusals, each by its words.)
    // (22 November 2026, patterns and mirrors about anything: eleven kept files added, recorded from the nodes, each checked by
    // hand: a 40 × 20 rectangle, 800 mm²; circles of radius 20 (400π) and 5 (25π); two circles of 10 and 5 (125π); a 20 mm
    // square about the origin, 400 mm²; and the path of a 20 mm line and a quarter arc of radius 10 about (20, 10), open.)
    // (25 November 2026, Kerf 0.10.0-offline.4's K4: the two solves that don't converge, "conflicting" and "angles",
    // recorded again from the nodes, each checked by hand: still not converged, with the same code and Swarf's words; Kerf's
    // detail no longer names the fewest constraints it suspects can't hold together, which are its warning beside the
    // error now (sketching.suspected-conflict, in Swarf's words, saying it isn't certain), each of them given the failure
    // as its error naming those suspected alone (the review: one named only by the warning had named five unmet others);
    // and "angles" retried from the drawing, as K4's solve does where an angle was drawn far from holding, so more steps
    // are counted.)
    // (4 December 2026, a sketch's copies in the solve, Kerf request 36, draft 38: the kept file of a copy held to its own
    // source moved from problems to forms, as it now solves, recorded again from the nodes and checked by hand: the hole's x
    // still free (one freedom, the distance to its copy always true, said to repeat); and three kept files added: a row of
    // five holes of radius 3 dimensioned from both edges of a 100 × 40 plate, its spacing driven, solved to 20 (the plate's
    // 4000 mm² in six faces); a ring's copy held where the ring's angle would have to move, a conflict naming the ring; and a
    // circle's offset past its centre as it solves, said naming the copy.)
    // (5 December 2026, the sample models: the board mount's three sketches, as an example and as a kept file, recorded from
    // the nodes and checked by hand: four circles of diameter 8 fixed at (±29, ±24.5), four points there, and two at
    // (±34, 0). The Gridfinity bin's one sketch is in its function's body, solved per call, and not among these.)
    // (5 December 2026, the samples' first review: the board mount's three sketches held by their spacing, not fixed points, so
    // a different board is a change to its inputs: each centred on the origin by a construction point and symmetric about
    // it, level and upright, its spacing an hdistance and a vdistance driven by the inputs. Recorded again from the nodes and
    // checked by hand: the same circles and points to the last digit, (±29, ±24.5) and (±34, 0), 58, 49 and 68 mm apart.)
    // (22 December 2026, the sketch shapes and text: eight sketches added, recorded from the nodes and checked by hand: five
    // kept files' 40 × 20 plates, of 800 mm² or drawn as open lines, circles of radius 4 and 20 (50.27 and 1256.64 mm²), and
    // the Trapezoid starter, 40 along the bottom and 24 along the top, 20 high (640 mm²).)
    // (22 December 2026, a sweep's sections and rail, step 15: nineteen sketches of the kept sweeps added, recorded from the
    // nodes and checked by hand: discs about the origin, πr² each, and two rectangles of 8 × 4, 32 mm².)
    // (22 December 2026, a taper's corners and holes: two kept files added, recorded from the nodes and checked by hand: in
    // each, a 20 mm square about the origin, 400 mm², and the 8 mm one cut from it, 64 mm².)
    // (22 December 2026, surfaces: three kept files added, recorded from the nodes and checked by hand: a half circle of radius 10
    // about the origin, open, and a circle of diameter 10, 78.54 mm².)
    // (22 December 2026, what a loft follows: ten sketches of eight kept files added, recorded from the nodes and checked by
    // hand: squares of 20 mm, 400 mm²; circles of radius 5, 6 and 4, 25π, 36π and 16π; and a quarter arc of radius 40, open.)
    // (23 December 2026, messages in the document's unit: a place in a warning says its unit, "at (5.01, 0.5, 0) mm": those words
    // alone added to 22 places of 8 sketches, and "0.001 mm" for "a thousandth of a millimetre" in another; no figure moved.)
    private static string RecordPath() => Path.Combine(FilesRoot(), "..", "Kerf.Swarf.App.Tests", "SketchSolves.recorded.txt");

    private static Dictionary<string, string> Recorded() =>
        ("\n" + File.ReadAllText(RecordPath()).Replace("\r\n", "\n", StringComparison.Ordinal)).Split("\n== ", StringSplitOptions.RemoveEmptyEntries)
            .Select(b => b.Split('\n', 2)).ToDictionary(b => b[0], b => b[1], StringComparer.Ordinal);

    [Fact]
    public async Task Every_sketch_solves_from_its_nodes_as_it_did_through_its_text()
    {
        var cases = await Cases();
        var recorded = Recorded();
        var differences = new List<string>();
        foreach (var c in cases)
        {
            // The record was made on one machine: the same in every word and count here, and each number to a part in a
            // thousand million, as another platform's maths library may round the solver's sines and cosines differently
            // in the last bit. (On the machine that made it, both ways agreed to the last bit.) That's still a thousand
            // times closer than the kept files are held to.
            var after = Print(c, FromNodes(c));
            if (!recorded.TryGetValue(c.Name, out var want))
            {
                differences.Add($"{c.Name}: not recorded; from the nodes:\n== {c.Name}\n{after}");
            }
            else if (!Close(want, after))
            {
                differences.Add($"{c.Name}:\n--- recorded through the text\n{want}\n--- from the nodes\n{after}");
            }
        }

        Assert.True(differences.Count == 0, $"{differences.Count} of {cases.Count} sketches solve differently:\n{string.Join("\n", differences)}");
        Assert.Equal(recorded.Keys.Order(StringComparer.Ordinal), cases.Select(c => c.Name).Order(StringComparer.Ordinal)); // none lost
    }

    // Two printed solves the same but for each number's last bits.
    private static bool Close(string want, string got)
    {
        (want, got) = (want.TrimEnd('\n'), got.TrimEnd('\n'));
        var (a, b) = (Numbers().Split(want), Numbers().Split(got));
        var (x, y) = (Numbers().Matches(want), Numbers().Matches(got));
        if (!a.SequenceEqual(b, StringComparer.Ordinal) || x.Count != y.Count)
        {
            return false;
        }

        for (var i = 0; i < x.Count; i++)
        {
            var (p, q) = (double.Parse(x[i].Value, CultureInfo.InvariantCulture), double.Parse(y[i].Value, CultureInfo.InvariantCulture));
            if (Math.Abs(p - q) > 1e-9 * Math.Max(1, Math.Abs(p)))
            {
                return false;
            }
        }

        return true;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"-?\d+(?:\.\d+)?(?:E[-+]?\d+)?")]
    private static partial System.Text.RegularExpressions.Regex Numbers();

    [Fact]
    public async Task Kerfs_ids_from_the_text_are_the_solves()
    {
        // The view draws its marks from the text form and finds them in the solve by Kerf's ids: the two must agree.
        foreach (var c in await Cases())
        {
            var written = SketchText.Of(c.Graph, c.Sketch);
            var fromText = new Dictionary<string, NodeId>(StringComparer.Ordinal);
            if (written.Problem is null && Core.Sketching.Drawing.Read(written.Text) is ({ } drawing, _))
            {
                for (var i = 0; i < drawing.Lines.Count; i++)
                {
                    var line = drawing.Lines[i];
                    fromText[Core.Sketching.Drawing.Named(line.Kind) ? line.Words[0] : drawing.IdOf(line)] = written.Lines[i];
                }
            }

            Assert.Equal(fromText.OrderBy(kv => kv.Key, StringComparer.Ordinal), SketchText.Ids(c.Graph, c.Sketch).OrderBy(kv => kv.Key, StringComparer.Ordinal));
        }
    }

    [Fact]
    public async Task Nodes_to_text_to_nodes_gives_the_same_nodes()
    {
        var (count, failures) = (0, new List<string>());
        foreach (var c in await Cases())
        {
            var written = SketchText.Of(c.Graph, c.Sketch);
            if (written.Problem is not null || !Saves(c.Graph))
            {
                continue; // a node that can't be written, shown as the problem; or a graph Swarf wouldn't save
            }

            count++;
            var (read, problem) = SketchNodes.WithText(c.Sketch, written.Text, SketchText.Reader(c.Graph, c.Sketch.Id), c.Graph.Settings.Length);
            if (problem is not null)
            {
                failures.Add($"{c.Name}: {problem}");
                continue;
            }

            // The same nodes as the file writes them: ids, names, operations and every argument, units and all.
            var (before, after) = (GraphFile.Write(c.Graph.Replace(c.Sketch)), GraphFile.Write(c.Graph.Replace(read!)));
            if (before != after)
            {
                failures.Add($"{c.Name}: the nodes read back from\n{written.Text}\ndiffer:\n{before}\n---\n{after}");
            }
        }

        Assert.True(count > 0);
        Assert.True(failures.Count == 0, $"{failures.Count} of {count}:\n{string.Join("\n", failures)}");
    }

    [Fact]
    public void A_name_the_text_form_cant_write_fails_at_its_node_saying_so()
    {
        // A space in a line's name: the text form, which the view and the tools read, would split it in two. Solving it
        // regardless would give a sketch nothing else could show, so it's refused, at the node, saying why.
        var sketch = Sketch(Rectangle + "\nlength bottom = 40 mm\nlength left = 20 mm");
        var named = SketchNodes.With(sketch, SketchNodes.NodesOf(sketch)[0].Id, n => n.WithName("the bottom"));
        var solved = SketchNodes.Evaluate(named, new Dictionary<NodeId, Value>(), _ => null);
        var error = Assert.IsType<ErrorValue>(solved.Nodes[SketchNodes.NodesOf(named)[0].Id]);
        Assert.Equal("swarf.drawing", error.Code);
        Assert.Contains("\"the bottom\" can't be written in the sketch's text form", error.Message, StringComparison.Ordinal);
        Assert.StartsWith("the bottom: \"the bottom\" can't be written", Assert.IsType<ErrorValue>(solved.Result).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("mm")]
    [InlineData("in")]
    public void A_dimension_typed_in_inches_comes_back_from_the_text_in_inches(string unit)
    {
        // D8: the text form writes a value in the unit it was typed in, whatever the document's unit, and reads it back so.
        var sketch = Sketch(Rectangle + "\nlength bottom = 1 in\nlength left = 20 mm");
        var graph = Graph.Of(sketch) with { Settings = new Settings(NumberUnit.Find(unit)!) };
        var text = SketchText.Of(graph, sketch).Text;
        Assert.EndsWith("length bottom = 1 in\nlength left = 20 mm", text, StringComparison.Ordinal);

        var (read, problem) = SketchNodes.WithText(sketch, text, SketchText.Reader(graph, sketch.Id), graph.Settings.Length);
        Assert.Null(problem);
        var typed = (Literal)SketchNodes.NodesOf(read!)[^2].Arguments["value"];
        Assert.Equal((1.0, NumberUnit.Inch), (typed.Written.Number, typed.Written.Unit));
        Assert.Equal(25.4, ((NumberValue)typed.Value).Number);
        var millimetres = (Literal)SketchNodes.NodesOf(read!)[^1].Arguments["value"];
        Assert.Equal((20.0, NumberUnit.Millimetre), (millimetres.Written.Number, millimetres.Written.Unit));

        // Solved, it is an inch: the bottom is 25.4 mm long.
        var solved = SketchNodes.Evaluate(read!, new Dictionary<NodeId, Value>(), _ => null);
        var bottom = (GroupValue)solved.Nodes[SketchNodes.NodesOf(read!)[0].Id];
        Assert.Equal(25.4, ((NumberValue)bottom.Named["length"]).Number, 9);
    }

    private static bool Saves(Graph graph)
    {
        try
        {
            GraphFile.Write(graph);
            return true;
        }
        catch (GraphFileException)
        {
            return false;
        }
    }

    // ----- A solve, printed: every node's result and the sketch's, coordinates to the last bit ("R"), errors and warnings
    // with every part of them. Node ids, which differ from run to run in the examples, are given as their place.

    private static string Print(Case c, SketchNodes.Solved solved)
    {
        var nodes = SketchNodes.NodesOf(c.Sketch);
        var text = new StringBuilder();
        text.Append("sketch: ").Append(Describe(solved.Result)).Append('\n'); // \n, not the platform's line end, to match the record
        foreach (var node in nodes.Where(n => SketchNodes.InSketchOnly(n.Operation)))
        {
            text.Append(node.Name ?? "-").Append(' ').Append(node.Operation).Append(": ")
                .Append(solved.Nodes.TryGetValue(node.Id, out var value) ? Describe(value) : "(nothing)").Append('\n');
        }

        text.Append("results for ").Append(solved.Nodes.Count).Append(" nodes\n");
        var printed = text.ToString();
        for (var i = 0; i < nodes.Count; i++)
        {
            printed = printed.Replace(nodes[i].Id.Value, $"#{i}", StringComparison.Ordinal);
        }

        return printed.Replace(c.Sketch.Id.Value, "#sketch", StringComparison.Ordinal);
    }

    private static string R(double x) => x.ToString("R", CultureInfo.InvariantCulture);

    private static string Describe(Value value) => value switch
    {
        ErrorValue e => $"error {e.Code} \"{e.Message}\" try \"{e.Try}\" detail \"{e.Detail}\" cause {e.Cause?.Value} where [{Places(e.Where)}]{Warned(e)}",
        SketchValue k => $"sketch {k.Sketch.Faces().Count} faces, {k.Sketch.Edges().Count} edges, area {R(k.Sketch.Area)}, \"{k.Summary}\" " +
                         $"parts [{string.Join(", ", k.Parts.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={Describe(p.Value)}"))}]{Warned(k)}",
        GroupValue g => $"{{{string.Join(", ", g.Named.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={Describe(p.Value)}"))}}}{Warned(g)}",
        NumberValue n => $"{R(n.Number)} {n.Dimension}{Warned(n)}",
        VectorValue v => $"({R(v.X)}, {R(v.Y)}, {R(v.Z)}){Warned(v)}",
        BooleanValue b => $"{b.Boolean}{Warned(b)}",
        TextValue t => $"\"{t.Text}\"{Warned(t)}",
        _ => $"{value.GetType().Name} {value.Summary}{Warned(value)}",
    };

    private static string Places(IEnumerable<Place> places) => string.Join(", ", places.Select(p => $"{p.Kind} {p.Description}"));

    private static string Warned(Value value) => value.Warnings.Count == 0 ? ""
        : $" warnings [{string.Join("; ", value.Warnings.Select(w => $"{w.Code} \"{w.Message}\" try \"{w.Try}\" detail \"{w.Detail}\" where [{Places(w.Where)}] ×{w.Count}"))}]";
}
