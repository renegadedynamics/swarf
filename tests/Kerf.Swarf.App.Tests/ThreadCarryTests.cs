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
public sealed class ThreadCarryTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    /// <summary>The operations whose result, added after a tapped plate with their defaults, isn't the plate or made of it,
    /// and why: so a Mirror after them has no thread to speak of.</summary>
    private static readonly IReadOnlyDictionary<string, string> NoPartOfIt = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["op.thicken"] = "a face of the plate thickened into a new solid of its own (not joined), which holds none of the plate's threads",
    };

    [Fact]
    public async Task Every_operation_taking_a_solid_carries_its_threads_to_a_mirror_after_it()
    {
        var token = TestContext.Current.CancellationToken;
        var failures = new List<string>();
        var none = new List<string>();
        foreach (var op in Registry.All.Where(o => o.Category != BuiltIn.ExpressionCategory && !Core.Sketching.SketchNodes.InSketchOnly(o.Id) &&
                                                   o.Parameters.Any(p => p.Kind is ValueKind.Part or ValueKind.Faces or ValueKind.Edges || p.AlsoAccepts.Contains(ValueKind.Part)))
                                        .OrderBy(o => o.Id, StringComparer.Ordinal))
        {
            var plate = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10))).WithName("plate");
            var tapped = Node.Create("op.hole", Registry.Find("op.hole")!.Version, ("at", Literals.Vector(5, 0, 10)), ("target", new NodeReference(plate.Id)),
                ("kind", new Literal(new ChoiceValue("threaded"))), ("thread", new Literal(new ChoiceValue("M3")))).WithName("tapped");
            var block = Node.Create("part.box", 1, ("length", Mm(4)), ("width", Mm(4)), ("height", Mm(4))).WithName("block");
            var graph = Graph.Of(plate, block, tapped).WithRow(TableKind.Threads, TableLibrary.Swarf.Row(TableKind.Threads, "M3")!)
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
            foreach (var (name, argument) in Given(op.Id, block, tapped))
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
                    "op.draft" => ".GroupBy(Axis.X).Last()",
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
                failures.Add($"{op.Id}: listed as holding no part of the plate, yet the Mirror warns");
            }
        }

        Assert.True(failures.Count == 0, string.Join("\n", failures) + "\n(no solid with defaults: " + string.Join("; ", none) + ")");
    }

    private static IEnumerable<(string Name, Argument Argument)> Given(string op, Node block, Node tapped) => op switch
    {
        "op.cut" or "op.join" or "op.intersect" => [("target", new NodeReference(tapped.Id)), ("tool", new NodeReference(block.Id))],
        "op.hole" => [("target", new NodeReference(tapped.Id)), ("at", Literals.Vector(-12, 0, 10))],
        _ => [],
    };

    private static string Describe(Value v) => v switch
    {
        ErrorValue e => $"error {e.Code}",
        PartValue p => $"a solid, warnings {string.Join(", ", p.Warnings.Select(w => w.Code))}",
        _ => v.Kind.ToString(),
    };
}
