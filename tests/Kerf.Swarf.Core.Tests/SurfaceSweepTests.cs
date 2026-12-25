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
[Kerf.Swarf.Tests.RunsLong(45, "Every input there is, given a surface in the graph and in 90 programs compiled at once (22 December 2026).")]
public sealed class SurfaceSweepTests(ITestOutputHelper output)
{
    // What takes a surface, and may: those that work with one, the three that place one, and what only passes a value on, keeps it or counts it.
    private static readonly string[] Taking =
    [
        "op.split.plane", "op.thicken.faces", "op.move.shape", "op.rotate.shape", "op.mirror.shape",
        "op.patch.edges", "op.patch.faces", "op.enclose.faces", "curve.opening.faces", "curve.on-faces.faces", "curve.where-faces-meet.first", "curve.where-faces-meet.second",
        "flow.if.from", "flow.repeat.from", "flow.switch.from", "flow.switch.value", "flow.until.from", "flow.while.from",
        "list.count.list", "list.push.item", "list.push.list", "value.is-error.value",
    ];

    // A sketch's own curves, given to its constraints and dimensions, are of any kind, and nothing outside the sketch goes there.
    // Nor is there any code of what hands nothing on, a picture to draw over.
    private static bool InSketch(Operation operation) => operation.HandsNothingOn ||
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

    // The code a graph is exported as refuses too, with the node's own code: it never makes a solid that passes a surface over, and
    // never says something else is wrong. Where what is given can only be told as it runs (an item of a list, a branch's), it is
    // the code itself that must throw. (A selector node holds a selector, never another node's result: the next test's.)
    [Theory]
    [InlineData("alone")]
    [InlineData("in a list")]
    [InlineData("in a list in a list")]
    [InlineData("in a group")]
    [InlineData("an item of a mixed list")]
    [InlineData("through a function")]
    public async Task The_exported_code_of_every_input_of_shapes_refuses_it_by_the_same_code(string how) =>
        await Alike(Cases(how).Where(c => !InSketch(c.Operation) && !BuiltIn.IsSelectorNode(c.Operation.Id) && Shapes.Contains(c.Parameter.Kind)).Select(c => ($"{c.Operation.Id}.{c.Parameter.Name}", c.Node, c.Graph)));

    // Edges or faces selected of a surface, written in the input itself, wherever a selection goes.
    [Theory]
    [InlineData("alone")]
    [InlineData("an item of a mixed list")]
    [InlineData("through a function")]
    [InlineData("in a group")]
    public async Task Every_input_a_selection_goes_in_refuses_one_of_a_surface_in_the_code_as_in_the_graph(string how) =>
        await Alike(Registry.Default.All.Where(o => !InSketch(o)).SelectMany(o => o.Parameters.Where(p => p.Kind is ValueKind.Edges or ValueKind.Faces or ValueKind.Curve or ValueKind.Plane or ValueKind.Axis).Select(p => (o, p)))
            .Select(c => (Name: $"{c.o.Id}.{c.p.Name}", Case: Case(c.o, c.p, how, of => Select(c.p.Kind is ValueKind.Faces or ValueKind.Plane ? "select.faces" : "select.edges", of))))
            .Select(c => (c.Name, c.Case.Node, c.Case.Graph)));

    // The same with no rule chosen yet, when a Fillet gives its solid as it is: a surface is no solid to give.
    [Theory]
    [InlineData("alone")]
    [InlineData("an item of a mixed list")]
    [InlineData("in a group")]
    public async Task So_does_one_with_no_rule_chosen_yet(string how) =>
        await Alike(Registry.Default.All.Where(o => !InSketch(o)).SelectMany(o => o.Parameters.Where(p => p.Lead && p.Kind is (ValueKind.Edges or ValueKind.Faces) && !BuiltIn.IsSelectorNode(o.Id)).Select(p => (o, p)))
            .Select(c => (Name: $"{c.o.Id}.{c.p.Name}", Case: Case(c.o, c.p, how, of => Select(c.p.Kind is ValueKind.Faces ? "select.faces" : "select.edges", of, null))))
            .Select(c => (c.Name, c.Case.Node, c.Case.Graph)));

    private static readonly ValueKind[] Shapes = [ValueKind.Part, ValueKind.Sketch, ValueKind.List, ValueKind.Curve, ValueKind.Faces, ValueKind.Edges, ValueKind.Mesh, ValueKind.Plane, ValueKind.Axis];

    private async Task Alike(IEnumerable<(string Name, Node Node, Graph Graph)> cases)
    {
        var (names, programs, wrong) = (new List<string>(), new List<string>(), new List<string>());
        foreach (var (name, node, graph) in cases)
        {
            var value = (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[node.Id];
            if (value is not ErrorValue { Code: Parameter.SurfaceNotTaken })
            {
                wrong.Add($"{name}: the graph doesn't refuse it by name: {(value is ErrorValue e ? $"{e.Code} {e.Message}" : value.Summary)}");
            }

            try
            {
                programs.Add(Export.CSharpExport.Export(graph));
                names.Add(name);
            }
            catch (Export.ExportException e)
            {
                // Refused before there is any code.
                output.WriteLine($"{name}: no code: {e.Message}");
            }
        }

        var built = ExportSweep.Build(programs);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{programs.Count} programs"));
        Assert.NotEmpty(built);
        wrong.AddRange(names.Zip(built).Where(b => b.Second is not Exception thrown || ExportSweep.CodeOf(thrown) != Parameter.SurfaceNotTaken)
            .Select(b => $"{b.First}: {(b.Second is Exception e ? $"{ExportSweep.CodeOf(e)} {e.GetType().Name} {e.Message}" : b.Second?.GetType().Name)}"));
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    // A graph for each input that doesn't take a surface, its last node given one, the rest of its inputs as they should be.
    private static IEnumerable<(Operation Operation, Parameter Parameter, Node Node, Graph Graph)> Cases(string how)
    {
        foreach (var operation in Registry.Default.All)
        {
            foreach (var parameter in operation.Parameters.Where(p => !p.TakesSurface))
            {
                var made = Case(operation, parameter, how);
                yield return (operation, parameter, made.Node, made.Graph);
            }
        }
    }

    private static (Node Node, Graph Graph) Case(Operation operation, Parameter parameter, string how, Func<Argument, Argument>? selected = null)
    {
        var through = Sheet()[0];
        return Case(operation, parameter, how, through, Node("op.surface-loft", ("sections", Ref(through))).Named("skin"), selected);
    }

    // The same, given any node to give it, and the one that is made from.
    internal static (Node Node, Graph Graph) Case(Operation operation, Parameter parameter, string how, Node through, Node surface, Func<Argument, Argument>? selected = null)
    {
        var functions = new List<Function>();
        Argument? reached = null;
        Node[] given;
        switch (how)
        {
            case "alone":
                given = [surface];
                break;
            case "in a list":
                given = [Node("value.list").WithBlocks(Block.Of("items", surface))];
                break;
            case "in a list in a list":
                given = [Node("value.list").WithBlocks(Block.Of("items", Node("value.list").WithBlocks(Block.Of("items", surface))))];
                break;
            case "an item of a mixed list":
                given = [Node("value.list").WithBlocks(Block.Of("items", Box(2, 2, 2), surface))];
                reached = new PathReference(Ref(given[0]), SchematiqList.Create<PathStep>(new IndexStep(1)));
                break;
            case "through a function":
                // Handed straight on by a function whose input is anything, so the code can't tell what comes out.
                var hand = Node("flow.if", ("condition", new Literal(new BooleanValue(true))), ("from", new Input("x"))).WithBlocks(Block.Of("then"), Block.Of("else"));
                functions.Add(new Function("fn.hand-on", "Hand on", SchematiqList.Create(new FunctionInput("x", ValueKind.Any)), SchematiqList.Create(hand)));
                given = [surface, Node("fn.hand-on", ("x", Ref(surface)))];
                break;
            default:
                given = [Node("value.group").WithBlocks(Block.Of("nodes", through, surface))];
                break;
        }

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

        if (operation.Id == Flow.Joint)
        {
            // A joint's frames, by the only way out of an assembly there is: taken as frames, so what is given is what is refused.
            var held = Asm.Part("held", Ref(box));
            var frames = Asm.Assembly("frames", held, Jointed.Frame("on it", held, Jointed.Top));
            before.Add(frames);
            foreach (var input in new[] { "move", "against" })
            {
                arguments[input] = Asm.Path(frames, "on it");
            }
        }

        reached ??= Ref(given[^1]);
        arguments[parameter.Name] = selected is null ? reached : selected(reached);
        var node = Node(operation.Id, [.. arguments.Select(a => (a.Key, a.Value))]);
        return (node, Graph.Of([.. before, node]) with { Tables = TableLibrary.Swarf.Shipped.ToSchematiqList(), Functions = functions.ToSchematiqList() });
    }

    // The choices set so that the input is used at all.
    private static void Used(Operation operation, Parameter parameter, Dictionary<string, Argument> arguments)
    {
        // One used while another input is left out needs nothing of it.
        foreach (var when in (parameter.OnlyWhen?.All ?? []).Where(w => !w.Without))
        {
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
