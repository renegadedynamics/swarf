using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Schematiq.Collections;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Every operation that takes a solid carries its threads on (the review, 22 November 2026: a Fillet, a Chamfer and a
/// Shell dropped them, and a Mirror after made a left-hand thread in silence). Each operation of the registry is added after
/// a tapped plate as a maker adds it (its selection given a rule where it starts with none), and a Mirror after it: the
/// Mirror warns, naming the thread, or the operation is one of a short list whose result holds no part of the plate, each
/// with its reason.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(183, "A Shell of a tapped plate: 3 minutes on a loaded machine (24 November 2026).")]
public sealed class ThreadCarryTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    /// <summary>The operations whose result, added after a tapped plate with their defaults, isn't the plate or made of it,
    /// and why: so a Mirror after them has no thread to speak of.</summary>
    private static readonly IReadOnlyDictionary<string, string> NoPartOfIt = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // None now: a Thicken of the plate's face is added joined to the plate (its Result Join, its Target the plate), so it
        // holds the thread and the Mirror rightly warns.
    };

    /// <summary>The cases of the slow suite (<see cref="SlowSuite"/>), and the faster test that holds each in the ordinary
    /// run: 2 min 25 s, 1 min 13 s and 1 min of the whole run's 15 minutes (25 November 2026), where every other case
    /// takes 15 s or less.</summary>
    private static readonly IReadOnlyDictionary<string, string> Slow = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["op.shell"] = "Core's ThreadMarkTests: a Shell of a tapped part keeps its thread, and the Mirror after it says so",
        ["op.move-faces"] = "none, as there is nothing to hold: Kerf 0.13.0 moves no face of a solid with a modelled thread, and takes minutes to refuse",
        ["op.pattern-circle"] = "Core's ThreadMarkTests: a mirrored circular pattern of tapped bosses counts their threads",
        ["op.pattern-line"] = "Core's ThreadMarkTests: a list of tapped parts patterned in a line and mirrored names each copy",
    };

    /// <summary>Every operation of the registry that takes a solid, its edges or its faces: one case each, so no one case
    /// runs near the run's two-minute hang limit (all together took three minutes, 23 November 2026). The slow ones only
    /// with the slow suite.</summary>
    public static TheoryData<string> Operations() =>
    [
        .. Registry.All.Where(o => o.Category != BuiltIn.ExpressionCategory && !Core.Sketching.SketchNodes.InSketchOnly(o.Id) &&
                                   o.Id is not (Flow.Part or Flow.JointFrame) && // they go only in an assembly, and no solid comes of them: a part's threads are read by Check fit alone (AssemblyExportTests)
                                   o.Parameters.Any(p => p.Kind is ValueKind.Part or ValueKind.Faces or ValueKind.Edges || p.AlsoAccepts.Contains(ValueKind.Part)))
            .Select(o => o.Id).Where(id => SlowSuite.On || !Slow.ContainsKey(id)).Order(StringComparer.Ordinal),
    ];

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task Every_operation_taking_a_solid_carries_its_threads_to_a_mirror_after_it(string id)
    {
        var token = TestContext.Current.CancellationToken;
        var failures = new List<string>();
        var none = new List<string>();
        foreach (var op in new[] { Registry.Find(id)! })
        {
            var plate = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10))).WithName("plate");
            var tapped = Node.Create("op.hole", Registry.Find("op.hole")!.Version, ("at", Literals.Vector(5, 0, 10)), ("target", new NodeReference(plate.Id)),
                ("kind", new Literal(new ChoiceValue("threaded"))), ("thread", new Literal(new ChoiceValue("M3")))).WithName("tapped");
            var block = Node.Create("part.box", 1, ("length", Mm(4)), ("width", Mm(4)), ("height", Mm(4))).WithName("block");
            // Two small sketches, one 20 mm above the other, for the operations that make a solid of sketches and join it on.
            var low = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(4, 4)).WithName("low");
            var high = Node.Create("value.list", 1).WithName("sections").WithBlocks(Block.Of("items",
                Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(4, 4)),
                Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(4, 4))
                    .WithArgument("plane", new Call("plane.offset", 1, Node.Args(("plane", new Literal(PlaneValue.Named("XY")!)), ("distance", Mm(20)))))));
            var graph = Graph.Of(plate, block, low, high, tapped).WithRow(TableKind.Threads, TableLibrary.Swarf.Row(TableKind.Threads, "M3")!)
                .WithRow(TableKind.Screws, TableLibrary.Swarf.Row(TableKind.Screws, "M3")!);
            var s = AppState.Empty with { Graph = graph };
            s = Commands.WithResults(s, s.Graph, await new Evaluator().Evaluate(s.Graph, token), evaluating: false) with { Selection = NodeSelection.Of(tapped.Id) };
            s = Commands.AddNode(s, Registry, op.Id);
            var added = s.Graph.Nodes[^1];
            if (added.Operation != op.Id)
            {
                failures.Add($"{op.Id}: not added after the plate");
                continue;
            }

            // What a maker gives the operations that need more than the plate: a tool, a point, a face to open or draft.
            foreach (var (name, argument) in Given(op.Id, block, tapped, low, high, plate))
            {
                s = Commands.SetArgument(s, added.Id, name, argument, Registry);
                added = s.Graph.Find(added.Id)!.Node;
            }

            // A selection that starts with nothing chosen (D7) is given a rule, as a maker picks one.
            foreach (var p in op.Parameters.Where(p => p.Kind is ValueKind.Faces or ValueKind.Edges && added.Arguments.GetValueOrDefault(p.Name) is Selector { Steps: null }))
            {
                var rule = SelectorSteps.Parse(op.Id switch
                {
                    "op.shell" => ".GroupBy(Axis.Z).Last()",
                    "op.draft" or "op.move-faces" => ".GroupBy(Axis.X).Last()", // not a face the thread runs out through, which Kerf can't carry on
                    _ => p.Kind == ValueKind.Edges ? ".ParallelTo(Axis.Z)" : ".GroupBy(Axis.Z).First()",
                });
                s = Commands.SetSteps(s, added.Id, p.Name, rule);
                added = s.Graph.Find(added.Id)!.Node;
            }

            var mirror = Node.Create("op.mirror", 1, ("shape", new NodeReference(added.Id)), ("plane", new Call("plane.offset", 1, Node.Args(("plane", new Literal(PlaneValue.Named("YZ")!)), ("distance", Mm(100))))));
            var results = await new Evaluator().Evaluate(s.Graph.InsertAfter(added.Id, mirror), token);
            if (results[added.Id] is not PartValue)
            {
                none.Add($"{op.Id}: {Describe(results[added.Id])}");
                continue;
            }

            var mirrored = results[mirror.Id];
            var warned = mirrored is PartValue p2 && p2.Warnings.Any(w => w.Code == BuiltIn.MirrorThread && w.Message.Contains("tapped", StringComparison.Ordinal));
            if (!warned && !NoPartOfIt.ContainsKey(op.Id))
            {
                failures.Add($"{op.Id}: the Mirror after it says nothing of the thread ({Describe(mirrored)})");
            }
            else if (warned && NoPartOfIt.ContainsKey(op.Id))
            {
                failures.Add($"{op.Id}: listed as holding no part of the plate, yet the Mirror warns ({Describe(mirrored)})");
            }
        }

        Assert.True(failures.Count == 0, string.Join("\n", failures));
        // Only these give no solid, each by what it is; any other that gives none here fails (round 5 of the review: a skip
        // for any error would let an operation that broke on a tapped plate pass).
        if (none.Count > 0)
        {
            Assert.True(NoSolid.ContainsKey(id), $"{none[0]}: gives no solid after the tapped plate, and isn't one that gives none");
            Assert.Skip($"{id} gives no solid: {NoSolid[id]}");
        }

        Assert.False(NoSolid.ContainsKey(id), $"{id} is listed as giving no solid, yet gave one");
    }

    /// <summary>The operations that take a solid's faces or edges but give no solid, so have no thread to carry; and Thread,
    /// which can hold a tapped solid but not this one: it cuts on a round outer face, which the plate hasn't (its own test
    /// threads a tapped plate's boss, ThreadMarkTests).</summary>
    private static readonly IReadOnlyDictionary<string, string> NoSolid = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["axis.of-edge"] = "an axis", ["axis.of-face"] = "an axis", ["plane.between"] = "a plane", ["plane.of-face"] = "a plane",
        ["point.along"] = "a point", ["point.meeting"] = "a point", ["curve.of-edges"] = "a curve",
        ["curve.opening"] = "a curve", ["curve.bridge"] = "a curve", ["curve.on-faces"] = "a curve", ["curve.where-faces-meet"] = "a curve", ["curve.from-views"] = "a curve",
        ["select.edges"] = "a selection", ["select.faces"] = "a selection",
        ["sketch.project"] = "a sketch", ["sketch.section"] = "a sketch", ["op.surface-loft"] = "a surface", ["op.patch"] = "a surface",
        ["sketch.name-point"] = "a sketch, of a sketch's edges and not the plate's", ["sketch.full-round"] = "a sketch, of a sketch's edges and not the plate's",
        ["op.move-faces"] = "Kerf 0.13.0 moves no face of a solid with a modelled thread (MoveFacesTests holds the words)",
        ["op.thread"] = "the tapped plate has no round outer face to thread (a tapped part with a boss is threaded in ThreadMarkTests)",
    };

    private static IEnumerable<(string Name, Argument Argument)> Given(string op, Node block, Node tapped, Node low, Node high, Node plate) => op switch
    {
        // Solids of sketches, each joined to the tapped plate clear of its hole: a revolve about a line 30 mm off, a loft of the
        // two sketches, a sweep along the block's upright edge.
        "op.revolve" =>
        [
            ("sketch", new NodeReference(low.Id)),
            ("axis", new Literal(new AxisValue(Axis3D.Through(new Kerf.Geometry.Point3D(-30, 0, 0), new Kerf.Geometry.Vector3D(0, 1, 0))))),
            ("result", new Literal(new ChoiceValue("join"))), ("target", new NodeReference(tapped.Id)),
        ],
        "op.loft" =>
        [
            ("sections", new NodeReference(high.Id)),
            ("result", new Literal(new ChoiceValue("join"))), ("target", new NodeReference(tapped.Id)),
        ],
        "op.sweep" =>
        [
            ("sketch", new NodeReference(low.Id)), ("path", new Selector(Selects.Edges, new NodeReference(block.Id), SelectorSteps.Parse(".ParallelTo(Axis.Z).GroupBy(Axis.X).First().GroupBy(Axis.Y).First()"), null)),
            ("result", new Literal(new ChoiceValue("join"))), ("target", new NodeReference(tapped.Id)),
        ],
        // The block built again from its own faces, joined to the plate drilled in it.
        "op.enclose" =>
        [
            ("faces", new Selector(Selects.Faces, new NodeReference(block.Id), SelectorSteps.Parse(""), null)),
            ("result", new Literal(new ChoiceValue("join"))), ("target", new NodeReference(tapped.Id)),
        ],
        // Two of the plate along its own 40 mm top edge, at its ends: the copies 40 mm apart, so neither fills the other's hole.
        "op.pattern-path" =>
        [
            ("path", new Selector(Selects.Edges, new NodeReference(plate.Id), SelectorSteps.Parse(".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()"), null)),
            ("spacing-is", new Literal(new ChoiceValue("whole"))), ("count", Mm(2) with { Value = new NumberValue(2, Dimension.None) }),
        ],
        "op.cut" or "op.join" => [("target", new NodeReference(tapped.Id)), ("tool", new NodeReference(block.Id))],
        // Each kept clear of the hole, as the thread is judged on the result (round 5): copies that overlap the plate fill its
        // hole, and an intersection with the block alone leaves no hole; so the copies go apart, and the intersection keeps it.
        "op.intersect" => [("target", new NodeReference(tapped.Id)), ("tool", new NodeReference(tapped.Id))],
        "op.mirror" => [("plane", new Call("plane.offset", 1, Node.Args(("plane", new Literal(PlaneValue.Named("YZ")!)), ("distance", Mm(30)))))],
        "op.pattern-line" => [("spacing", Mm(50))],
        "op.pattern-circle" => [("axis", new Literal(new AxisValue(Axis3D.Through(new Kerf.Geometry.Point3D(-100, 0, 0), new Kerf.Geometry.Vector3D(0, 0, 1)))))],
        "op.hole" => [("target", new NodeReference(tapped.Id)), ("at", Literals.Vector(-12, 0, 10))],
        // The tapped plate by its bottom on the block's top: a rigid step, carried by the one rule as a Move is.
        BuiltIn.PlaceAgainst =>
        [
            ("face", new Selector(Selects.Faces, new NodeReference(tapped.Id), SelectorSteps.Parse(".GroupBy(Axis.Z).First()"), null)),
            ("against", new Selector(Selects.Faces, new NodeReference(block.Id), SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null)),
        ],
        _ => [],
    };

    private static string Describe(Value v) => v switch
    {
        ErrorValue e => $"error {e.Code}",
        PartValue p => $"a solid, warnings {string.Join(", ", p.Warnings.Select(w => w.Code))}",
        _ => v.Kind.ToString(),
    };
}
