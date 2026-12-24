using System.Globalization;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.Asm;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// An assembly, and one of its parts, given to every input of every operation there is (step 16 of docs/kerf-features.md): refused by
/// name, or one of the few written here, so that an operation that comes to take one is a choice somebody made.
/// </summary>
public sealed class AssemblySweepTests(ITestOutputHelper output)
{
    // What takes an assembly: what only passes a value on, keeps it or counts it, a Part, which places it, a bill of its parts, and what asks whether it failed.
    private static readonly string[] Taking =
    [
        "asm.bom.assembly", "asm.part.shape", "flow.if.from", "flow.repeat.from", "flow.switch.from", "flow.until.from", "flow.while.from",
        "list.count.list", "list.push.item", "list.push.list", "value.is-error.value",
    ];

    // Nothing outside a sketch is given to its own constraints and dimensions.
    private static bool InSketch(Operation operation) => Sketching.SketchNodes.InSketchOnly(operation.Id);

    [Fact]
    public void Only_the_inputs_written_here_take_an_assembly()
    {
        var all = Registry.Default.All.Where(o => !InSketch(o)).SelectMany(o => o.Parameters.Select(p => (o, p))).ToList();
        Assert.Equal(Taking.Order(StringComparer.Ordinal), all.Where(x => x.p.TakesAssembly).Select(x => $"{x.o.Id}.{x.p.Name}").Order(StringComparer.Ordinal));
        Assert.Equal(["value.is-error.value"], all.Where(x => x.p.TakesPlaced).Select(x => $"{x.o.Id}.{x.p.Name}"));
    }

    [Theory]
    [InlineData("alone")]
    [InlineData("in a list")]
    [InlineData("in a list in a list")]
    [InlineData("an item of a mixed list")]
    [InlineData("in a group")]
    [InlineData("through a function")]
    public async Task Every_other_input_refuses_an_assembly_by_name(string how)
    {
        var wrong = new List<string>();
        var tried = 0;
        foreach (var operation in Registry.Default.All)
        {
            foreach (var parameter in operation.Parameters.Where(p => !p.TakesAssembly))
            {
                var pin = Box(2, 2, 10).Named("pin");
                var (node, graph) = SurfaceSweepTests.Case(operation, parameter, how, pin, Assembly("box", Part("a", Ref(pin)), Part("b", Ref(pin), At(5, 0, 0))));
                await Refused($"{operation.Id}.{parameter.Name}", graph, node, Parameter.AssemblyNotTaken, "assembly", wrong);
                tried++;
            }
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{tried} inputs"));
        Assert.True(tried > 100);
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public async Task Every_input_refuses_one_of_its_parts_by_name()
    {
        var wrong = new List<string>();
        foreach (var operation in Registry.Default.All)
        {
            foreach (var parameter in operation.Parameters.Where(p => !p.TakesPlaced))
            {
                var pin = Box(2, 2, 10).Named("pin");
                var box = Assembly("box", Part("a", Ref(pin)));
                var (node, graph) = SurfaceSweepTests.Case(operation, parameter, "alone", pin, box, _ => Path(box, "a"));
                if (parameter.Name == Flow.From)
                {
                    // Looked at by what uses it: an empty block, which gives it.
                    node = node.WithBlocks([.. Flow.BlocksOf(operation.Id).Select(b => b == "condition"
                        ? Block.Of(b, Node("value.boolean", ("value", new Literal(new BooleanValue(operation.Id == Flow.Until)))))
                        : Block.Of(b))]);
                    graph = graph.Replace(node);
                }

                await Refused($"{operation.Id}.{parameter.Name}", graph, node, Parameter.PlacedNotTaken, "part of an assembly", wrong);
            }
        }

        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    // Edges or faces selected of one, wherever a selection goes.
    [Fact]
    public async Task Every_input_a_selection_goes_in_refuses_one_of_an_assembly()
    {
        var wrong = new List<string>();
        foreach (var operation in Registry.Default.All.Where(o => !InSketch(o)))
        {
            foreach (var parameter in operation.Parameters.Where(p => p.Kind is ValueKind.Edges or ValueKind.Faces or ValueKind.Curve or ValueKind.Plane or ValueKind.Axis))
            {
                foreach (var part in new[] { false, true })
                {
                    var pin = Box(2, 2, 10).Named("pin");
                    var box = Assembly("box", Part("a", Ref(pin)));
                    var (node, graph) = SurfaceSweepTests.Case(operation, parameter, "alone", pin, box,
                        of => Select(parameter.Kind is ValueKind.Faces or ValueKind.Plane ? "select.faces" : "select.edges", part ? Path(box, "a") : of));
                    // A joint's frame is of a part beside it in the assembly, and says so of anything else.
                    await Refused($"{operation.Id}.{parameter.Name}", graph, node, operation.Id == Flow.JointFrame ? BuiltIn.FrameOfNoPart : part ? Parameter.PlacedNotTaken : Parameter.AssemblyNotTaken, "assembly", wrong);
                }
            }
        }

        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    private static async Task Refused(string name, Graph graph, Node node, string code, string says, List<string> wrong)
    {
        var value = (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[node.Id];
        if (value is not ErrorValue error || error.Code != code || !error.Message.Contains(says, StringComparison.Ordinal) || string.IsNullOrEmpty(error.Try))
        {
            wrong.Add($"{name}: {(value is ErrorValue e ? $"{e.Code}: {e.Message} / {e.Try}" : value.Summary)}");
        }
    }
}
