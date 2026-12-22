using System.Globalization;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A surface given to every input of every operation there is (step 13 of docs/kerf-features.md): refused by name, or one of
/// the few written here. The list is written out so that an operation that comes to take one is a choice somebody made.
/// </summary>
public sealed class SurfaceSweepTests(ITestOutputHelper output)
{
    // What takes a surface, and may: the two that work with one, and what only passes a value on, keeps it or counts it.
    private static readonly string[] Taking =
    [
        "op.split.plane", "op.thicken.faces",
        "flow.if.from", "flow.repeat.from", "flow.switch.from", "flow.switch.value", "flow.until.from", "flow.while.from",
        "list.count.list", "list.push.item", "list.push.list", "value.is-error.value",
    ];

    // A sketch's own curves, given to its constraints and dimensions, are of any kind, and nothing outside the sketch goes there.
    private static bool InSketch(Operation operation) =>
        operation.Id.StartsWith("constraint.", StringComparison.Ordinal) || operation.Id.StartsWith("dimension.", StringComparison.Ordinal) || operation.Id.StartsWith("geometry.", StringComparison.Ordinal);

    private static Node[] Sheet() => [Node("value.list").WithBlocks(Block.Of("items",
        Node("curve.line", ("start", Vector(0, 0, 0)), ("end", Vector(10, 0, 0))), Node("curve.line", ("start", Vector(0, 0, 20)), ("end", Vector(10, 0, 20)))))];

    [Fact]
    public void Only_the_inputs_written_here_take_a_surface()
    {
        var taking = Registry.Default.All.Where(o => !InSketch(o)).SelectMany(o => o.Parameters.Where(p => p.TakesSurface).Select(p => $"{o.Id}.{p.Name}")).Order(StringComparer.Ordinal).ToList();
        output.WriteLine(string.Join("\n", taking));
        Assert.Equal(Taking.Order(StringComparer.Ordinal), taking);
    }

    [Theory]
    [InlineData("alone")]
    [InlineData("in a list")]
    [InlineData("in a list in a list")]
    [InlineData("in a group")]
    public async Task Every_other_input_refuses_a_surface_by_name(string how)
    {
        var wrong = new List<string>();
        var tried = 0;
        foreach (var (operation, parameter, node, graph) in Cases(how))
        {
            var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
            tried++;
            if (results[node.Id] is not ErrorValue { Code: Parameter.SurfaceNotTaken } error)
            {
                wrong.Add($"{operation.Id}.{parameter.Name} ({parameter.Kind}): {(results[node.Id] is ErrorValue e ? $"{e.Code}: {e.Message}" : results[node.Id].Summary)}");
            }
            else if (!error.Message.Contains("surface", StringComparison.Ordinal) || string.IsNullOrEmpty(error.Try) || (how == "alone" && !error.Message.Contains("skin", StringComparison.Ordinal)))
            {
                wrong.Add($"{operation.Id}.{parameter.Name}: its words are {error.Message} / {error.Try}");
            }
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{tried} inputs"));
        Assert.True(tried > 100);
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    // The code a graph is exported as refuses too: it never makes a solid that passes a surface over. Where what is given can only be
    // told as it runs (an item of a list, a group's shape), it is the code itself that must throw.
    // (A selector node holds a selector, never another node's result; a selector of a surface is SurfaceTests'.)
    [Theory]
    [InlineData("alone")]
    [InlineData("in a list")]
    [InlineData("in a group")]
    public void The_exported_code_of_every_input_of_shapes_refuses_it_too(string how)
    {
        var (names, programs) = (new List<string>(), new List<string>());
        foreach (var (operation, parameter, _, graph) in Cases(how).Where(c => !InSketch(c.Operation) && !BuiltIn.IsSelectorNode(c.Operation.Id) && c.Parameter.Kind is ValueKind.Part or ValueKind.Sketch or ValueKind.List or ValueKind.Curve or ValueKind.Faces or ValueKind.Edges or ValueKind.Mesh))
        {
            try
            {
                programs.Add(Export.CSharpExport.Export(graph));
                names.Add($"{operation.Id}.{parameter.Name}");
            }
            catch (Export.ExportException)
            {
                // Refused before there is any code.
            }
        }

        var built = ExportSweep.Build(programs);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{programs.Count} programs"));
        Assert.NotEmpty(built);
        var wrong = names.Zip(built).Where(b => b.Second is not Exception || b.Second is InvalidProgramException).Select(b => $"{b.First}: {(b.Second is InvalidProgramException e ? e.Message : b.Second?.GetType().Name)}").ToList();
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    // A graph for each input that doesn't take a surface, its last node given one, the rest of its inputs as they should be.
    private static IEnumerable<(Operation Operation, Parameter Parameter, Node Node, Graph Graph)> Cases(string how)
    {
        foreach (var operation in Registry.Default.All)
        {
            foreach (var parameter in operation.Parameters.Where(p => !p.TakesSurface))
            {
                var through = Sheet()[0];
                var surface = Node("op.surface-loft", ("sections", Ref(through))).Named("skin");
                Node[] given = how switch
                {
                    "alone" => [surface],
                    "in a list" => [Node("value.list").WithBlocks(Block.Of("items", surface))],
                    "in a list in a list" => [Node("value.list").WithBlocks(Block.Of("items", Node("value.list").WithBlocks(Block.Of("items", surface))))],
                    _ => [Node("value.group").WithBlocks(Block.Of("nodes", through, surface))],
                };
                var box = Box(5, 5, 5);
                var sketch = Rect(5, 5);
                var points = Node("value.list").WithBlocks(Block.Of("items", Node("value.vector"), Node("value.vector", ("x", Mm(5)))));
                var before = new List<Node> { box, sketch, points };
                before.AddRange(how == "in a group" ? given : [through, .. given]);
                var arguments = new Dictionary<string, Argument>(StringComparer.Ordinal);
                Used(operation, parameter, arguments);
                foreach (var other in operation.Parameters.Where(p => p != parameter && !p.HasDefault && !p.Optional && !arguments.ContainsKey(p.Name)))
                {
                    if (Filling(other, box, sketch, points) is { } filling)
                    {
                        arguments[other.Name] = filling;
                    }
                }

                arguments[parameter.Name] = Ref(given[^1]);
                var node = Node(operation.Id, [.. arguments.Select(a => (a.Key, a.Value))]);
                yield return (operation, parameter, node, Graph.Of([.. before, node]) with { Tables = TableLibrary.Swarf.Shipped.ToSchematiqList() });
            }
        }
    }

    // The choices set so that the input is used at all.
    private static void Used(Operation operation, Parameter parameter, Dictionary<string, Argument> arguments)
    {
        if (parameter.OnlyWhen is not { } when)
        {
            return;
        }

        var choice = operation.Parameter(when.Choice)!;
        if (choice.Kind == ValueKind.Choice)
        {
            var option = when.Unless ? choice.Choices!.Select(o => o.Key).FirstOrDefault(o => !when.Options.Contains(o)) : when.Options[0];
            if (option is not null)
            {
                arguments[choice.Name] = Choice(option);
            }
        }
        else
        {
            arguments[choice.Name] = choice.Default is NumberValue { Dimension: var dimension } ? new Literal(new NumberValue(1, dimension)) : Mm(1);
        }

        Used(operation, choice, arguments);
    }

    private static Argument? Filling(Parameter p, Node box, Node sketch, Node list) => p.Kind switch
    {
        ValueKind.Part or ValueKind.Any => Ref(box),
        ValueKind.Sketch => Ref(sketch),
        ValueKind.Edges => Select("select.edges", Ref(box)),
        ValueKind.Faces => Select("select.faces", Ref(box), ".GroupBy(Axis.Z).Last()"),
        ValueKind.Plane => PlaneOf("XY"),
        ValueKind.Axis => AxisOf("Z"),
        ValueKind.Number => p.Dimension == Dimension.Angle ? Deg(30) : p.Dimension == Dimension.None ? Plain(1) : Mm(1),
        ValueKind.Curve => Select("select.edges", Ref(box), ".GroupBy(Axis.Z).Last()"),
        ValueKind.List => Ref(list),
        ValueKind.Boolean => new Literal(new BooleanValue(true)),
        ValueKind.File => new Literal(Imports.ImportFiles.Embedded("a.stl", new byte[] { 1, 2, 3 })),
        ValueKind.Vector => Vector(1, 2, 3),
        _ => null,
    };
}
