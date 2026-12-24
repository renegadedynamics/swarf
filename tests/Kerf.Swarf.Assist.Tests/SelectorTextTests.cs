using Kerf.Modeling;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// Selectors in the tools' text (D4 to D7, D19 and D20 of docs/format-4.md): a selector is an argument that knows its
/// shape, written <c>edges(@plate: .ParallelTo(Axis.Z))</c>, and what the tools print of one they read back to the
/// same selector, for every input that takes one and for the Edges and Faces nodes. The four operations that work on a
/// selection have no shape of their own; what a selector selected when made is worked out, never written; and a
/// selector with no rule says so.
/// </summary>
public sealed class SelectorTextTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Args(params (string Name, string Text)[] args) => args.ToDictionary(a => a.Name, a => a.Text);

    // A block and a bore; a group and a list to reach into; a sketch; then a node for every input that takes a selector,
    // each set to something to start with; a loop and a function, each with a fillet inside; and a fillet whose solid
    // was deleted.
    private static async Task<(FileWorkspace Workspace, AssistantTools Tools)> Scene(NumberUnit unit)
    {
        var w = new FileWorkspace(Graph.Empty with { Settings = new Settings(unit) });
        var tools = new AssistantTools(w);
        await tools.Add("Box", Args(("length", "30 mm"), ("width", "20 mm"), ("height", "10 mm")), name: "block", cancellationToken: Token);
        await tools.Add("part.cylinder", Args(("diameter", "4 mm"), ("height", "10 mm")), name: "bore", cancellationToken: Token);
        await tools.Add("value.group", name: "design", cancellationToken: Token);
        await tools.Add("Box", Args(("length", "12 mm"), ("width", "8 mm"), ("height", "4 mm")), into: "design.nodes", name: "body", cancellationToken: Token);
        await tools.Add("value.list", name: "parts", cancellationToken: Token);
        await tools.Add("Box", Args(("length", "6 mm"), ("width", "6 mm"), ("height", "6 mm")), into: "parts.items", cancellationToken: Token);
        await tools.Add("Circle", Args(("diameter", "4 mm")), name: "disc", cancellationToken: Token);

        const string top = "faces(@block: .GroupBy(Axis.Z).Last())";
        const string upright = "edges(@block: .ParallelTo(Axis.Z))";
        await tools.Add("op.fillet", Args(("edges", upright), ("radius", "1 mm")), name: "rounded", cancellationToken: Token);
        await tools.Add("op.chamfer", Args(("edges", upright), ("length", "1 mm")), name: "bevelled", cancellationToken: Token);
        await tools.Add("op.shell", Args(("openings", top), ("thickness", "1 mm")), name: "hollow", cancellationToken: Token);
        await tools.Add("op.draft", Args(("faces", "faces(@block: .GroupBy(Axis.Z)[1])")), name: "drafted", cancellationToken: Token);
        await tools.Add("op.extrude", Args(("profile", top), ("distance", "2 mm")), name: "raised", cancellationToken: Token);
        await tools.Add("op.thicken", Args(("faces", top), ("thickness", "1 mm")), name: "skin", cancellationToken: Token);
        await tools.Add("sketch.place", Args(("sketch", "@disc"), ("plane", top)), name: "placed", cancellationToken: Token);
        await tools.Add("op.split", Args(("shape", "@block"), ("plane", top + " - 2 mm")), name: "halved", cancellationToken: Token);
        await tools.Add("op.rotate", Args(("shape", "@block"), ("axis", "faces(@bore: .Where(GeomType.Cylinder))")), name: "turned", cancellationToken: Token);
        Assert.IsType<PartValue>(w.ResultOf(Named(w, "turned").Id)); // added with its edge or face given at once, its way is written in with it
        await tools.Add("op.sweep", Args(("sketch", "@disc"), ("path", "edges(@block: .ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last())")),
            name: "swept", cancellationToken: Token);
        await tools.Add("select.edges", Args(("select", upright)), name: "uprights", cancellationToken: Token);
        await tools.Add("select.faces", Args(("select", top)), name: "lid", cancellationToken: Token);
        await tools.Add("plane.of-face", Args(("face", top)), name: "work", cancellationToken: Token);
        await tools.Add("axis.of-edge", Args(("edge", "edges(@block: .ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last())")), name: "pivot", cancellationToken: Token);

        // In a loop's body, of the loop: its running result. In a function's body, of the function's input.
        await tools.Add("flow.repeat", Args(("count", "2"), ("from", "@block")), name: "stepped", cancellationToken: Token);
        await tools.Add("op.chamfer", Args(("edges", "edges(@stepped: .GroupBy(Axis.Z).Last())"), ("length", "0.5 mm")), into: "stepped.body", name: "eased", cancellationToken: Token);
        tools.NewFunction("soften", ["shape:solid"]);
        await tools.Add("op.fillet", Args(("edges", "edges(input(shape): .ParallelTo(Axis.Z))"), ("radius", "1 mm")), into: "soften:", name: "softened", cancellationToken: Token);
        await tools.Add("soften", Args(("shape", "@block")), name: "soft", cancellationToken: Token);

        // A fillet whose solid was deleted: it keeps its steps, and its shape is a missing input saying what it was.
        await tools.Add("Box", Args(("length", "9 mm"), ("width", "9 mm"), ("height", "9 mm")), name: "spare", cancellationToken: Token);
        await tools.Add("op.fillet", Args(("edges", "edges(@spare: .ParallelTo(Axis.Z))"), ("radius", "1 mm")), name: "lost", cancellationToken: Token);
        await tools.Delete("spare", Token);
        return (w, tools);
    }

    private static Node Named(FileWorkspace w, string node) => w.State.Graph.EveryNode().Single(n => n.Name == node);

    private static Argument Stored(FileWorkspace w, string node, string parameter) => Named(w, node).Arguments[parameter];

    // What the tools' description of the node says the parameter is given.
    private static async Task<string> Printed(AssistantTools tools, string node, string parameter)
    {
        var line = (await tools.Describe(node, Token)).Split('\n').First(l => l.TrimStart().StartsWith($"{parameter} = ", StringComparison.Ordinal));
        var given = line.TrimStart()[$"{parameter} = ".Length..];
        return given[..given.IndexOf("   (", StringComparison.Ordinal)];
    }

    // Typed, it is stored and printed; what is printed, set again, is the same argument (its shape, its steps and what
    // it selects), and prints the same; and the node's row in the graph writes it the same way.
    private static async Task RoundTrip(FileWorkspace w, AssistantTools tools, string node, string parameter, string typed, string expected)
    {
        await tools.Set(node, Args((parameter, typed)), Token);
        var first = Stored(w, node, parameter);
        var printed = await Printed(tools, node, parameter);
        Assert.Equal(expected, printed);

        await tools.Set(node, Args((parameter, printed)), Token);
        Assert.True(Literals.Same(first, Stored(w, node, parameter)), $"\"{typed}\" printed as \"{printed}\", which read back as another argument.");
        Assert.Equal(printed, await Printed(tools, node, parameter));
        Assert.Contains(printed, (await tools.Show(Token)).Split('\n').First(l => l.Contains($" {node}", StringComparison.Ordinal) && l.Contains(':', StringComparison.Ordinal)),
            StringComparison.Ordinal);
        GraphFile.Read(GraphFile.Write(w.State.Graph)); // and the graph still saves and opens
    }

    public static TheoryData<string, string, string, string> Rows => new()
    {
        // Every kind of step, on a Fillet's edges.
        { "rounded", "edges", "edges(@block: .ParallelTo(Axis.Z))", "edges(@block: .ParallelTo(Axis.Z))" },
        { "rounded", "edges", "edges(@block: .Where(GeomType.Line))", "edges(@block: .Where(GeomType.Line))" },
        { "rounded", "edges", "edges(@block: .Where(GeomType.Line).ParallelTo(Axis.Y).GroupBy(Axis.Z).Last())", "edges(@block: .Where(GeomType.Line).ParallelTo(Axis.Y).GroupBy(Axis.Z).Last())" },
        { "rounded", "edges", "edges(@block: .GroupBy(Axis.Z).First())", "edges(@block: .GroupBy(Axis.Z).First())" },
        { "rounded", "edges", "edges(@block: .GroupBy(Axis.Z)[0])", "edges(@block: .GroupBy(Axis.Z).First())" },
        { "rounded", "edges", "edges(@block: .GroupBy(Axis.X)[2])", "edges(@block: .GroupBy(Axis.X)[2])" },
        { "rounded", "edges", "edges(@block: .GroupBy(Axis.Y)[^2])", "edges(@block: .GroupBy(Axis.Y)[^2])" },
        { "rounded", "edges", "edges(@block: .GroupBy(Axis.Y)[^1])", "edges(@block: .GroupBy(Axis.Y).Last())" },
        { "rounded", "edges", "edges(@block: .GroupBy(ShapeKey.Length).Last())", "edges(@block: .GroupBy(ShapeKey.Length).Last())" },
        { "rounded", "edges", "edges(@block: .GroupBy(ShapeKey.Length)[1])", "edges(@block: .GroupBy(ShapeKey.Length)[1])" },
        { "rounded", "edges", "edges(@block: .Numbered(7, 3))", "edges(@block: .Numbered(3, 7))" },
        { "rounded", "edges", "edges( @block : .ParallelTo( Axis.Z ) )", "edges(@block: .ParallelTo(Axis.Z))" },
        // Swarf's own steps (D5, F7): the edges round faces, a chain, the nearest; and an axis from a node.
        { "rounded", "edges", "edges(@block: .OuterEdgesOf(faces(@block: .GroupBy(Axis.Z).Last())))", "edges(@block: .OuterEdgesOf(faces(@block: .GroupBy(Axis.Z).Last())))" },
        { "rounded", "edges", "edges(@block: .EdgesOf(faces(@block: .GroupBy(Axis.X).First())).ParallelTo(Axis.Y))", "edges(@block: .EdgesOf(faces(@block: .GroupBy(Axis.X).First())).ParallelTo(Axis.Y))" },
        { "rounded", "edges", "edges(@block: .GroupBy(Axis.Z).Last().Chain())", "edges(@block: .GroupBy(Axis.Z).Last().Chain())" },
        { "rounded", "edges", "edges(@block: .Near(15, 0, 5))", "edges(@block: .Near(15 mm, 0 mm, 5 mm))" },
        { "rounded", "edges", "edges(@block: .Near(0 mm, 0 mm, 5 mm, 2))", "edges(@block: .Near(0 mm, 0 mm, 5 mm, 2))" },
        { "eased", "edges", "edges(@stepped: .ParallelTo(@pivot))", "edges(@stepped: .ParallelTo(@pivot))" },
        // What a node made (F14), the node by name, before another step and after one.
        { "rounded", "edges", "edges(@block: .MadeBy(@block))", "edges(@block: .MadeBy(@block))" },
        { "rounded", "edges", "edges(@block: .MadeBy( @block ).ParallelTo(Axis.Z))", "edges(@block: .MadeBy(@block).ParallelTo(Axis.Z))" },
        { "hollow", "openings", "faces(@block: .GroupBy(Axis.Z).Last().MadeBy(@block))", "faces(@block: .GroupBy(Axis.Z).Last().MadeBy(@block))" },
        // In whatever form the shape takes: a path into a group, a function's input.
        { "rounded", "edges", "edges(@design.body: .MadeBy(@design.body))", "edges(@design.body: .MadeBy(@design.body))" },
        { "softened", "edges", "edges(input(shape): .MadeBy(input(shape)))", "edges(input(shape): .MadeBy(input(shape)))" },
        // No steps, which is all of them; and no rule yet, which is none, and never the same thing.
        { "rounded", "edges", "edges(@block)", "edges(@block)" },
        { "rounded", "edges", "edges(@block:)", "edges(@block)" },
        { "rounded", "edges", "edges(@block: unset)", "edges(@block: unset)" },
        // A shape that is a path into a group or a list.
        { "rounded", "edges", "edges(@design.body: .ParallelTo(Axis.Z))", "edges(@design.body: .ParallelTo(Axis.Z))" },
        { "rounded", "edges", "edges(@parts[0]: .ParallelTo(Axis.Z))", "edges(@parts[0]: .ParallelTo(Axis.Z))" },
        // Every other input that takes a selector.
        { "bevelled", "edges", "edges(@block: .GroupBy(Axis.Z).Last())", "edges(@block: .GroupBy(Axis.Z).Last())" },
        { "hollow", "openings", "faces(@block: .GroupBy(Axis.Z).First())", "faces(@block: .GroupBy(Axis.Z).First())" },
        { "hollow", "openings", "faces(@block: unset)", "faces(@block: unset)" },
        { "drafted", "faces", "faces(@block: .Where(GeomType.Plane).GroupBy(Axis.Z)[1])", "faces(@block: .Where(GeomType.Plane).GroupBy(Axis.Z)[1])" },
        { "raised", "profile", "faces(@block: .GroupBy(Axis.X).Last())", "faces(@block: .GroupBy(Axis.X).Last())" },
        { "raised", "profile", "faces(@block: unset)", "faces(@block: unset)" },
        { "skin", "faces", "faces(@bore: .Where(GeomType.Cylinder))", "faces(@bore: .Where(GeomType.Cylinder))" },
        { "placed", "plane", "faces(@block: .GroupBy(Axis.Y).Last())", "faces(@block: .GroupBy(Axis.Y).Last())" },
        { "placed", "plane", "faces(@block: .GroupBy(Axis.Y).Last()) + 2 mm", "faces(@block: .GroupBy(Axis.Y).Last()) + 2 mm" },
        { "halved", "plane", "faces(@design.body: .GroupBy(Axis.Z).Last()) - 1 mm", "faces(@design.body: .GroupBy(Axis.Z).Last()) - 1 mm" },
        { "turned", "axis", "edges(@block: .ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last())", "edges(@block: .ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()) towards +Y" },
        { "turned", "axis", "faces(@bore: .Where(GeomType.Cylinder)) through (3 mm, 4 mm, 0 mm)", "faces(@bore: .Where(GeomType.Cylinder)) towards +Z through (3 mm, 4 mm, 0 mm)" },
        { "swept", "path", "edges(@block: .ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last())", "edges(@block: .ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last())" },
        { "work", "face", "faces(@block: .GroupBy(Axis.X).First())", "faces(@block: .GroupBy(Axis.X).First())" },
        { "pivot", "edge", "edges(@block: .ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last())", "edges(@block: .ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last())" },
        // The Edges and Faces nodes' own selector.
        { "uprights", "select", "edges(@block: .ParallelTo(Axis.X))", "edges(@block: .ParallelTo(Axis.X))" },
        { "uprights", "select", "edges(@block)", "edges(@block)" },
        { "uprights", "select", "edges(@block: unset)", "edges(@block: unset)" },
        { "lid", "select", "faces(@bore: .Where(GeomType.Cylinder))", "faces(@bore: .Where(GeomType.Cylinder))" },
        // What a block works on, and a function's input.
        { "eased", "edges", "edges(@stepped: .ParallelTo(Axis.Z))", "edges(@stepped: .ParallelTo(Axis.Z))" },
        { "softened", "edges", "edges(input(shape): .GroupBy(Axis.Z).Last())", "edges(input(shape): .GroupBy(Axis.Z).Last())" },
        { "softened", "edges", "edges(input(shape))", "edges(input(shape))" },
        // A shape that was deleted: read back as printed, it is the missing shape the selector has; its steps can change.
        { "lost", "edges", "edges((missing: was spare): .ParallelTo(Axis.Z))", "edges((missing: was spare): .ParallelTo(Axis.Z))" },
        { "lost", "edges", "edges((missing: was spare): .GroupBy(Axis.Z).Last())", "edges((missing: was spare): .GroupBy(Axis.Z).Last())" },
        { "lost", "edges", "edges((missing: was spare): unset)", "edges((missing: was spare): unset)" },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public async Task A_selector_the_tools_print_reads_back_as_the_same_selector(string node, string parameter, string typed, string printed)
    {
        var (w, tools) = await Scene(NumberUnit.Millimetre);
        await RoundTrip(w, tools, node, parameter, typed, printed);
    }

    [Theory]
    [InlineData("rounded", "edges", "edges(@block: .ParallelTo(Axis.Z))", "edges(@block: .ParallelTo(Axis.Z))")]
    [InlineData("hollow", "openings", "faces(@block: .GroupBy(Axis.Z).Last())", "faces(@block: .GroupBy(Axis.Z).Last())")]
    [InlineData("placed", "plane", "faces(@block: .GroupBy(Axis.Z).Last()) + 0.5 in", "faces(@block: .GroupBy(Axis.Z).Last()) + 0.5 in")]
    [InlineData("uprights", "select", "edges(@block: unset)", "edges(@block: unset)")]
    [InlineData("lost", "edges", "edges((missing: was spare): .ParallelTo(Axis.Z))", "edges((missing: was spare): .ParallelTo(Axis.Z))")]
    public async Task In_an_inch_document_too(string node, string parameter, string typed, string printed)
    {
        var (w, tools) = await Scene(NumberUnit.Inch);
        await RoundTrip(w, tools, node, parameter, typed, printed);
    }

    [Fact]
    public async Task What_is_read_is_the_selector_written_as_data_with_its_shape_by_id()
    {
        var (w, tools) = await Scene(NumberUnit.Millimetre);
        await tools.Set("rounded", Args(("edges", "edges(@block: .Where(GeomType.Line).ParallelTo(Axis.Z).GroupBy(ShapeKey.Length)[^2])")), Token);
        var selector = Assert.IsType<Selector>(Stored(w, "rounded", "edges"));
        Assert.Equal(Selects.Edges, selector.Selects);
        Assert.Equal(new NodeReference(Named(w, "block").Id), selector.Of);
        Assert.Equal(
            [new TypeStep(GeometryKind.Line), new ParallelStep(SelectorStep.Axis("Z")), GroupStep.ByMeasure(ShapeKey.Length, -2)],
            selector.Steps!.Steps);

        // A path, a loop from inside it, a function's input and a selector node's own: each the argument it says.
        await tools.Set("rounded", Args(("edges", "edges(@parts[0]: .ParallelTo(Axis.Z))")), Token);
        var path = Assert.IsType<PathReference>(Assert.IsType<Selector>(Stored(w, "rounded", "edges")).Of);
        Assert.Equal(new NodeReference(Named(w, "parts").Id), path.Root);
        Assert.Equal([new IndexStep(0)], path.Steps);
        Assert.Equal(new NodeReference(Named(w, "stepped").Id), Assert.IsType<Selector>(Stored(w, "eased", "edges")).Of);
        Assert.Equal(new Input("shape"), Assert.IsType<Selector>(Stored(w, "softened", "edges")).Of);
        Assert.Equal(new Missing("spare", "spare"), Assert.IsType<Selector>(Stored(w, "lost", "edges")).Of);
        Assert.IsType<Selector>(Stored(w, "uprights", "select"));

        // The file holds the selector as data, never the text.
        var file = GraphFile.Write(w.State.Graph);
        Assert.DoesNotContain("ParallelTo", file, StringComparison.Ordinal);
        Assert.Contains("\"select\": \"edges\"", file, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_node_before_with_no_name_is_written_above_and_read_back_as_that_node()
    {
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("Box", Args(("length", "30 mm"), ("width", "20 mm"), ("height", "10 mm")), cancellationToken: Token);
        await tools.Add("op.fillet", Args(("edges", "edges(.ParallelTo(Axis.Z))"), ("radius", "1 mm")), name: "rounded", cancellationToken: Token);
        var box = w.State.Graph.Nodes[0];
        Assert.Null(box.Name); // the node before, which the fillet's row needn't name
        await RoundTrip(w, tools, "rounded", "edges", "edges(.GroupBy(Axis.Z).Last())", "edges(above: .GroupBy(Axis.Z).Last())");
        await RoundTrip(w, tools, "rounded", "edges", "edges()", "edges(above)");
        await RoundTrip(w, tools, "rounded", "edges", "edges(unset)", "edges(above: unset)");
        Assert.Equal(new NodeReference(box.Id), Assert.IsType<Selector>(Stored(w, "rounded", "edges")).Of);

        // By its place, as any reference can be given: the same node, so it is printed the same way.
        await RoundTrip(w, tools, "rounded", "edges", "edges(@1: .ParallelTo(Axis.Z))", "edges(above: .ParallelTo(Axis.Z))");
    }

    [Fact]
    public async Task A_shape_given_to_a_fillet_a_chamfer_a_shell_or_a_draft_is_refused_saying_where_the_solid_goes()
    {
        var (w, tools) = await Scene(NumberUnit.Millimetre);
        var before = w.State.Graph;
        foreach (var (operation, input, word) in new[] { ("op.fillet", "edges", "edges"), ("op.chamfer", "edges", "edges"), ("op.shell", "openings", "faces"), ("op.draft", "faces", "faces"), ("op.move-faces", "faces", "faces") })
        {
            var added = await Assert.ThrowsAsync<AssistException>(() => tools.Add(operation, Args(("shape", "@block")), cancellationToken: Token));
            Assert.Contains("has no shape of its own", added.Message, StringComparison.Ordinal);
            // The habit it teaches is the step before; an earlier solid is the exception, and it says what that costs.
            Assert.Contains($"{input}={word}(above: .GroupBy(Axis.Z).Last())", added.Message, StringComparison.Ordinal);
        }

        var set = await Assert.ThrowsAsync<AssistException>(() => tools.Set("rounded", Args(("shape", "@bore")), Token));
        Assert.Equal("Fillet has no shape of its own: it works on the solid its edges are selected of, which is the step before unless you say " +
                     "otherwise: edges=edges(above: .GroupBy(Axis.Z).Last()), or leave edges out. Naming an earlier solid (edges(@plate: …)) works " +
                     "on that one, and leaves every step after it out of the result; its parameters are edges, radius.", set.Message);
        Assert.Same(before, w.State.Graph); // nothing dropped quietly, nothing changed

        // An operation that does have a shape still takes one; and an unknown parameter is still said plainly.
        var other = await Assert.ThrowsAsync<AssistException>(() => tools.Set("rounded", Args(("nope", "1 mm")), Token));
        Assert.Equal("Fillet has no parameter \"nope\"; its parameters are edges, radius.", other.Message);
    }

    [Fact]
    public async Task What_cant_be_read_as_a_selector_is_refused_saying_how_one_is_written()
    {
        var (w, tools) = await Scene(NumberUnit.Millimetre);
        var before = w.State.Graph;
        async Task<string> Refused(string node, string parameter, string text) =>
            (await Assert.ThrowsAsync<AssistException>(() => tools.Set(node, Args((parameter, text)), Token))).Message;

        Assert.Contains("These steps can't be read", await Refused("rounded", "edges", "edges(@block: .Sideways())"));
        Assert.Contains("isn't a geometry type", await Refused("rounded", "edges", "edges(@block: .Where(GeomType.Wobbly))"));
        Assert.Contains("a selector's shape is a node", await Refused("rounded", "edges", "edges(block: .ParallelTo(Axis.Z))"));
        Assert.Contains("Its steps come after the shape and a colon", await Refused("rounded", "edges", "edges(GroupBy(Axis.Z))"));
        Assert.Contains("isn't a node", await Refused("rounded", "edges", "edges(@gone: .ParallelTo(Axis.Z))"));
        Assert.Contains("isn't in one", await Refused("rounded", "edges", "edges(input(shape): .ParallelTo(Axis.Z))"));
        Assert.Contains("has no input called nope", await Refused("softened", "edges", "edges(input(nope): .ParallelTo(Axis.Z))"));
        // A missing shape can't be written where there isn't one, nor a different one where there is.
        Assert.Contains("a shape that was deleted, which can't be given", await Refused("rounded", "edges", "edges((missing: was spare): .ParallelTo(Axis.Z))"));
        Assert.Contains("a shape that was deleted, which can't be given", await Refused("lost", "edges", "edges((missing: was other): .ParallelTo(Axis.Z))"));
        // Faces where edges go, and a selector where a number goes.
        Assert.Contains("not faces", await Refused("rounded", "edges", "faces(@block: .GroupBy(Axis.Z).Last())"));
        Assert.Contains("Radius", await Refused("rounded", "radius", "edges(@block: .ParallelTo(Axis.Z))"));
        // An Edges node holds a selector, not another node's selection.
        Assert.Contains("holds a selector", await Refused("uprights", "select", "@block"));
        // A made-by step names what made them as the selector names its shape (F14): never a value.
        Assert.Contains("Made by takes a solid", await Refused("rounded", "edges", "edges(@block: .MadeBy(5 mm))"));
        Assert.Same(before, w.State.Graph);
    }

    [Fact]
    public async Task What_a_made_by_step_can_t_say_is_the_node_s_error_in_the_tools_reply()
    {
        // Of the block, naming the bore: another shape, which Swarf can't yet follow, said as the node's error.
        var (_, tools) = await Scene(NumberUnit.Millimetre);
        var said = await tools.Set("rounded", Args(("edges", "edges(@block: .MadeBy(@bore))")), Token);
        Assert.Contains("swarf.made-by-elsewhere", await tools.Check(Token), StringComparison.Ordinal);
        Assert.Contains("Swarf can't yet follow the edges bore made", said + await tools.Check(Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_selector_set_again_as_printed_keeps_what_it_remembers_and_remember_is_how_a_changed_selection_is_accepted()
    {
        var (w, tools) = await Scene(NumberUnit.Millimetre);
        // Another rule is another selector: the reply says what it selects, and it remembers that, and what the one it
        // replaced remembered (the third review of F5).
        var said = await tools.Set("rounded", Args(("edges", "edges(@block)")), Token);
        Assert.Contains("edges selects 12 edges, and remembers them, where it remembered 4.", said, StringComparison.Ordinal);
        Assert.Equal(12, Assert.IsType<Selector>(Stored(w, "rounded", "edges")).Expect!.Count);
        Assert.DoesNotContain(BuiltIn.NotRemembered, said, StringComparison.Ordinal);
        Assert.DoesNotContain(BuiltIn.NotRemembered, await tools.Check(Token), StringComparison.Ordinal);

        // The longest edges, then the block made far taller: the longest are now the upright ones, the same count of
        // lines elsewhere, and the node warns (D6: element by element; the same edges, only taller, wouldn't).
        await tools.Set("rounded", Args(("edges", "edges(@block: .GroupBy(ShapeKey.Length).Last())")), Token);
        Assert.DoesNotContain(BuiltIn.SelectionChanged, await tools.Check(Token), StringComparison.Ordinal);
        await tools.Set("block", Args(("height", "200 mm")), Token);
        var warning = $"WARNING at {Addresses.Of(w.State.Graph, Named(w, "rounded").Id)} (rounded): Edges: This selector now selects";
        Assert.Contains(warning, await tools.Check(Token), StringComparison.Ordinal);

        // Sent again exactly as it is printed, to change the radius beside it: the selector is the one it was, and keeps
        // what it remembers. Before the review of F5 this accepted the changed selection without a word.
        var again = await tools.Set("rounded", Args(("edges", await Printed(tools, "rounded", "edges")), ("radius", "2 mm")), Token);
        Assert.DoesNotContain("edges selects", again, StringComparison.Ordinal); // it wasn't set: nothing to say of it
        Assert.Contains(warning, await tools.Check(Token), StringComparison.Ordinal);
        Assert.Equal(10, Assert.IsType<Selector>(Stored(w, "rounded", "edges")).Expect!.Around.Size[2], 6);

        // Remembering anew is its own act, and says what changed.
        var remembered = await tools.Remember("rounded", cancellationToken: Token);
        // What is selected in place of what (D6, as changed with the review of F7): never that an edge moved.
        Assert.Contains("edges: remembered anew: 4 edges where it remembered the same number, the line of 0 × 0 × 200 mm through", remembered, StringComparison.Ordinal);
        Assert.Contains("in place of the one of 30 × 0 × 0 mm through", remembered, StringComparison.Ordinal);
        Assert.DoesNotContain(warning, await tools.Check(Token), StringComparison.Ordinal);
        Assert.Equal(200, Assert.IsType<Selector>(Stored(w, "rounded", "edges")).Expect!.Around.Size[2], 6);
        // Again, there is nothing to do, and it says so; no undo step is made of nothing.
        var undos = w.State.History.Undo.Count;
        Assert.Contains("edges: nothing to remember anew: it remembers exactly what it selects, 4 edges.", await tools.Remember("rounded", "edges", Token), StringComparison.Ordinal);
        Assert.Equal(undos, w.State.History.Undo.Count);

        // One undo step for the remembering: back to the selector that warned.
        w.Apply(Commands.Undo);
        Assert.Equal(10, Assert.IsType<Selector>(Stored(w, "rounded", "edges")).Expect!.Around.Size[2], 6);

        // What can't be remembered says why; an input that holds no selector, and a node with none, are refused.
        Assert.Contains("edges: nothing is chosen yet (edges(…: unset)), so there is nothing to remember.",
            await Then(() => tools.Set("bevelled", Args(("edges", "edges(@block: unset)")), Token), () => tools.Remember("bevelled", cancellationToken: Token)), StringComparison.Ordinal);
        Assert.Contains("isn't a selector; its selectors are edges", (await Assert.ThrowsAsync<AssistException>(() => tools.Remember("rounded", "radius", Token))).Message, StringComparison.Ordinal);
        Assert.Contains("holds no selector to remember", (await Assert.ThrowsAsync<AssistException>(() => tools.Remember("block", cancellationToken: Token))).Message, StringComparison.Ordinal);

        static async Task<string> Then(Func<Task<string>> first, Func<Task<string>> second)
        {
            await first();
            return await second();
        }
    }

    [Fact]
    public async Task A_fill_belongs_to_the_graph_it_was_owed_by_so_a_cut_added_before_the_results_warns_and_isnt_remembered()
    {
        // The confirmed fault (the review of F5). A block, a bore, and a fillet of the block's top edges whose file holds
        // nothing remembered. A Cut added after the bore takes the block's place (D2, rule 3), so the fillet now rounds
        // the cut and selects five edges: the four it selected, and the hole's rim. The four are what it is owed, by the
        // graph as it was opened, however soon the edit comes. Before, the reply said "No errors or warnings" and the
        // file was saved remembering five.
        var block = Node.Create("part.box", 1, ("length", Literal.Number(30, NumberUnit.Millimetre)), ("width", Literal.Number(20, NumberUnit.Millimetre)),
            ("height", Literal.Number(10, NumberUnit.Millimetre))).WithName("block");
        var bore = Node.Create("part.cylinder", 1, ("diameter", Literal.Number(4, NumberUnit.Millimetre)), ("height", Literal.Number(30, NumberUnit.Millimetre))).WithName("bore");
        var rounded = Node.Create("op.fillet", 1,
            ("edges", new Selector(Selects.Edges, new NodeReference(block.Id), SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null)),
            ("radius", Literal.Number(1, NumberUnit.Millimetre))).WithName("rounded");
        var w = new FileWorkspace(GraphFile.Read(GraphFile.Write(Graph.Of(block, bore, rounded))));
        var tools = new AssistantTools(w);

        // The very first call is the edit: nothing has been worked out yet.
        var said = await tools.Add("op.cut", Args(("tool", "@bore"), ("target", "@block")), after: "bore", cancellationToken: Token);
        Assert.Contains("4 (rounded)'s edges was edges(@block: .GroupBy(Axis.Z).Last()), is edges(@cut1: .GroupBy(Axis.Z).Last())", said, StringComparison.Ordinal);
        Assert.Contains("5 edges instead of 4", said, StringComparison.Ordinal);
        Assert.Contains($"({BuiltIn.SelectionChanged})", await tools.Check(Token), StringComparison.Ordinal);
        Assert.Equal(4, Assert.IsType<Selector>(Stored(w, "rounded", "edges")).Expect!.Count);
        // And in the file as it would be saved: four, never five.
        Assert.Equal(4, Assert.IsType<Selector>(GraphFile.Read(GraphFile.Write(w.State.Graph)).Nodes[3].Arguments["edges"]).Expect!.Count);

        // Undo takes back the cut and leaves the fillet remembering: the fill belongs to the graph before the edit too,
        // so nothing is there to be filled again from another graph.
        w.Apply(Commands.Undo);
        Assert.Equal(4, Assert.IsType<Selector>(Stored(w, "rounded", "edges")).Expect!.Count);
        Assert.Equal(new NodeReference(block.Id), Assert.IsType<Selector>(Stored(w, "rounded", "edges")).Of);

        // The assistant looked, and five is right: it says so, and is told what changed.
        w.Apply(Commands.Redo);
        var remembered = await tools.Remember("rounded", cancellationToken: Token);
        Assert.Contains("edges: remembered anew: 5 edges where it remembered 4.", remembered, StringComparison.Ordinal);
        Assert.Contains("No errors or warnings", remembered, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_set_that_replaces_a_selector_which_remembered_something_else_says_what_it_remembered()
    {
        // A fillet remembering the block's four top edges, then a Cut put under it: it selects five, and warns. Given a
        // rule that differs only in how it is written (a second group along Z, which changes nothing), it is another
        // selector, which remembers the five: the reply said "selects 5 edges, and remembers them", and nothing of the
        // four, so an assistant could accept a changed selection without being told.
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("Box", Args(("length", "30 mm"), ("width", "20 mm"), ("height", "10 mm")), name: "block", cancellationToken: Token);
        await tools.Add("op.fillet", Args(("edges", "edges(@block: .GroupBy(Axis.Z).Last())"), ("radius", "1 mm")), name: "rounded", cancellationToken: Token);
        await tools.Add("part.cylinder", Args(("diameter", "4 mm"), ("height", "30 mm")), name: "bore", after: "block", cancellationToken: Token);
        await tools.Add("op.cut", Args(("tool", "@bore"), ("target", "@block")), name: "drilled", after: "bore", cancellationToken: Token);
        Assert.Equal(4, Assert.IsType<Selector>(Stored(w, "rounded", "edges")).Expect!.Count);

        var said = await tools.Set("rounded", Args(("edges", "edges(@drilled: .GroupBy(Axis.Z).Last().GroupBy(Axis.Z).Last())")), Token);
        Assert.Contains("edges selects 5 edges, and remembers them, where it remembered 4.", said, StringComparison.Ordinal);

        // A selector given where none was, or one that remembered what it now does, says nothing of the kind.
        said = await tools.Set("rounded", Args(("edges", "edges(@drilled: .GroupBy(Axis.Z).Last())")), Token);
        Assert.Contains("edges selects 5 edges, and remembers them.", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Remember_on_a_node_with_two_changed_selectors_remembers_both_in_one_step_and_says_what_it_did()
    {
        // Confirmed by running (the third review of F5): a Draft whose faces and plane both warn once the plate is made
        // far larger. Remembered one place after another, the second read results that were the first edit's graph's
        // to come, so it remembered nothing, while the reply said it had.
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("Box", Args(("length", "30 mm"), ("width", "20 mm"), ("height", "10 mm")), name: "plate", cancellationToken: Token);
        await tools.Add("op.draft", Args(("faces", "faces(@plate: .GroupBy(Axis.Z)[1])"), ("plane", "faces(@plate: .GroupBy(Axis.Z).First())")), name: "drafted", cancellationToken: Token);
        // A post joined under the plate, put in before the draft, takes the plate's place (D2, rule 3): the middle group
        // along Z is now the plate's underside alone, and the bottom face is the post's, far smaller than the plate's.
        await tools.Add("Box", Args(("length", "10 mm"), ("width", "10 mm"), ("height", "30 mm"), ("align", "centre")), after: "plate", name: "post", cancellationToken: Token);
        await tools.Add("op.join", Args(("target", "@plate"), ("tool", "@post")), after: "post", name: "joined", cancellationToken: Token);
        Selector Held(string parameter) => Selectors.In(Named(w, "drafted"), parameter)!;
        var before = (Faces: Held("faces").Expect, Plane: Held("plane").Expect);
        Assert.Contains(BuiltIn.SelectionChanged, await tools.Check(Token), StringComparison.Ordinal);
        var steps = w.State.History.Undo.Count;

        var said = await tools.Remember("drafted", cancellationToken: Token);
        Assert.Contains("faces: remembered anew: 4 faces where it remembered the same number", said, StringComparison.Ordinal);
        Assert.Contains("plane: remembered anew: 1 face where it remembered the same number", said, StringComparison.Ordinal);
        Assert.NotEqual(before.Faces, Held("faces").Expect);
        Assert.NotEqual(before.Plane, Held("plane").Expect); // the second remembered too, not only said to be
        Assert.Equal(steps + 1, w.State.History.Undo.Count); // one step, undone as one
        Assert.DoesNotContain(BuiltIn.SelectionChanged, await tools.Check(Token), StringComparison.Ordinal);
        w.Apply(Commands.Undo);
        Assert.Equal(before, (Held("faces").Expect, Held("plane").Expect));

        // In the app the command runs on the UI thread, after whatever the maker did meanwhile: there, an edit made
        // between the tool's look and its command leaves nothing worked out to remember, and the reply says so rather
        // than what it meant to do.
        var meddled = new Meddling(w, s => Commands.SetArgument(s, Named(w, "plate").Id, "height", Literal.Number(12, NumberUnit.Millimetre)));
        said = await new AssistantTools(meddled).Remember("drafted", cancellationToken: Token);
        Assert.DoesNotContain("remembered anew", said, StringComparison.Ordinal);
        Assert.Contains("faces: not remembered: what it selects isn't worked out", said, StringComparison.Ordinal);
        // As they were, with what the edit between found said of them and not answered, which stands beside them (C14).
        Assert.NotNull(Held("faces").Expect!.Doubt);
        Assert.NotNull(Held("plane").Expect!.Doubt);
        Assert.Equal(before, (Held("faces").Expect! with { Doubt = null }, Held("plane").Expect! with { Doubt = null }));
    }

    // A workspace whose first command is preceded by another edit, as the maker's might be in the app.
    private sealed class Meddling(FileWorkspace inner, Func<AppState, AppState> meddle) : IWorkspace
    {
        private bool _done;

        public Registry Registry => inner.Registry;

        public AppState State => inner.State;

        public IPreferences? Makers => inner.Makers;

        public void Apply(Func<AppState, AppState> command)
        {
            if (!_done)
            {
                _done = true;
                inner.Apply(meddle);
            }

            inner.Apply(command);
        }

        public Task Settle(CancellationToken cancellationToken = default) => inner.Settle(cancellationToken);
    }

    [Fact]
    public async Task A_step_that_works_on_an_earlier_solid_says_what_it_left_with_nothing_using_it()
    {
        // The confirmed fault: a plate, a bore, and the bore cut from the plate; then a fillet of the plate's edges. The
        // result is the plate rounded, with no hole, and the reply used to say only "No errors or warnings".
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("Box", Args(("length", "30 mm"), ("width", "20 mm"), ("height", "10 mm")), name: "plate", cancellationToken: Token);
        var bored = await tools.Add("part.cylinder", Args(("diameter", "4 mm"), ("height", "30 mm")), name: "bore", cancellationToken: Token);
        Assert.DoesNotContain("Nothing uses", bored, StringComparison.Ordinal); // a new solid begun: nothing was passed over
        await tools.Add("op.cut", Args(("tool", "@bore"), ("target", "@plate")), name: "drilled", cancellationToken: Token);

        var said = await tools.Add("op.fillet", Args(("edges", "edges(@plate: .ParallelTo(Axis.Z))"), ("radius", "1 mm")), name: "rounded", cancellationToken: Token);
        Assert.Contains("Nothing uses 3 (drilled) now: 4 (rounded) works on 1 (plate), the step before it.", said, StringComparison.Ordinal);

        // Set to the step before, as a new node's is, nothing is left out and nothing is said.
        var mended = await tools.Set("rounded", Args(("edges", "edges(above: .ParallelTo(Axis.Z))")), Token);
        Assert.DoesNotContain("Nothing uses", mended, StringComparison.Ordinal);
        Assert.Equal(new NodeReference(Named(w, "drilled").Id), Assert.IsType<Selector>(Stored(w, "rounded", "edges")).Of);

        // A fillet given no edges takes the step before, with no rule chosen for it (D7), and says nothing of the kind.
        var plain = await tools.Add("op.fillet", Args(("radius", "0.5 mm")), name: "eased", cancellationToken: Token);
        Assert.Equal(new NodeReference(Named(w, "rounded").Id), Assert.IsType<Selector>(Stored(w, "eased", "edges")).Of);
        Assert.Null(Assert.IsType<Selector>(Stored(w, "eased", "edges")).Steps);
        Assert.DoesNotContain("Nothing uses", plain, StringComparison.Ordinal);

        // And set back to the plate, an input set to something else, it is said again, with what to look at.
        var back = await tools.Set("rounded", Args(("edges", "edges(@plate: .ParallelTo(Axis.Z))")), Token);
        Assert.Contains("Nothing uses 3 (drilled) now: 4 (rounded) works on 1 (plate), the step before it.", back, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_step_made_to_work_on_an_earlier_solid_says_so_though_what_it_passes_over_was_already_unused()
    {
        // The confirmed neighbour of the fault above (the third review of F5). A plate, a bore, and the bore cut from the
        // plate; then a new box, which rightly says nothing: a new solid begins something else. The cut is now unused
        // already, so "was it in use before?" can't be what decides whether the next step passed it over: a Join of
        // the peg to the plate gives the plate with no hole, and the reply used to say only "No errors or warnings".
        async Task<AssistantTools> Drilled(string then, Dictionary<string, string> sized)
        {
            var tools = new AssistantTools(new FileWorkspace(Graph.Empty));
            await tools.Add("Box", Args(("length", "30 mm"), ("width", "20 mm"), ("height", "10 mm")), name: "plate", cancellationToken: Token);
            await tools.Add("part.cylinder", Args(("diameter", "4 mm"), ("height", "30 mm")), name: "bore", cancellationToken: Token);
            await tools.Add("op.cut", Args(("tool", "@bore"), ("target", "@plate")), name: "drilled", cancellationToken: Token);
            var begun = await tools.Add(then, sized, name: "peg", cancellationToken: Token);
            Assert.DoesNotContain("Nothing uses", begun, StringComparison.Ordinal); // a new solid or sketch: nothing was taken from the cut
            return tools;
        }

        var box = Args(("length", "5 mm"), ("width", "5 mm"), ("height", "20 mm"));
        var tools = await Drilled("Box", box);
        var joined = await tools.Add("op.join", Args(("tool", "@peg"), ("target", "@plate")), name: "joined", cancellationToken: Token);
        Assert.Contains("Nothing uses 3 (drilled) now: 5 (joined) works on 1 (plate), the step before it.", joined, StringComparison.Ordinal);

        // What the edit didn't do isn't said again: a setting that leaves the join's base alone, and another new solid.
        Assert.DoesNotContain("Nothing uses", await tools.Set("peg", Args(("height", "25 mm")), Token), StringComparison.Ordinal);
        Assert.DoesNotContain("Nothing uses 3 (drilled)", await tools.Add("Box", box, name: "spare", cancellationToken: Token), StringComparison.Ordinal);
        // A second step made to work on the plate is its own edit, and is the step named: for the cut, and for the join
        // it passes over in its turn.
        var bevelled = await tools.Add("op.chamfer", Args(("edges", "edges(@plate: .ParallelTo(Axis.Z))"), ("length", "1 mm")), name: "bevelled", cancellationToken: Token);
        Assert.Contains("Nothing uses 3 (drilled) and 5 (joined) now: 7 (bevelled) works on 1 (plate), the step before them.", bevelled, StringComparison.Ordinal);

        // The same with a fillet of the plate, after a new solid and after a new sketch.
        tools = await Drilled("Box", box);
        var rounded = await tools.Add("op.fillet", Args(("edges", "edges(@plate: .ParallelTo(Axis.Z))"), ("radius", "1 mm")), name: "rounded", cancellationToken: Token);
        Assert.Contains("Nothing uses 3 (drilled) now: 5 (rounded) works on 1 (plate), the step before it.", rounded, StringComparison.Ordinal);
        tools = await Drilled("Circle", Args(("diameter", "4 mm")));
        rounded = await tools.Add("op.fillet", Args(("edges", "edges(@plate: .ParallelTo(Axis.Z))"), ("radius", "1 mm")), name: "rounded", cancellationToken: Token);
        Assert.Contains("Nothing uses 3 (drilled) now: 5 (rounded) works on 1 (plate), the step before it.", rounded, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Remember_on_a_loop_accepts_only_the_changes_it_said_and_says_again_where_an_edit_came_between()
    {
        // The re-review's SHOULD 3: case "all" accepts what was said; an edit between makes what changed another set, said.
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("Box", Args(("length", "30 mm"), ("width", "20 mm"), ("height", "10 mm")), name: "block", cancellationToken: Token);
        await tools.Add("flow.repeat", Args(("count", "3"), ("from", "@block")), name: "stepped", cancellationToken: Token);
        await tools.Add("op.fillet", Args(("edges", "edges(@block: .GroupBy(ShapeKey.Length).Last())"), ("radius", "1 mm")), into: "stepped.body", name: "eased", cancellationToken: Token);
        await tools.Remember("stepped", cancellationToken: Token);
        await tools.Set("block", Args(("width", "40 mm")), Token); // every pass's longest edges another set
        var first = await Assert.ThrowsAsync<AssistException>(() => tools.Remember("stepped", cancellationToken: Token));
        Assert.Contains("3 of 3 changed", first.Message, StringComparison.Ordinal);
        await tools.Set("stepped", Args(("count", "4")), Token); // an edit between: four passes now, the fourth new
        var again = await Assert.ThrowsAsync<AssistException>(() => tools.Remember("stepped", @case: "all", cancellationToken: Token));
        Assert.Contains("of 4", again.Message, StringComparison.Ordinal);
        Assert.Contains("remembered anew under it", await tools.Remember("stepped", @case: "all", cancellationToken: Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task In_a_loops_body_each_pass_is_filled_and_remembered_as_its_own()
    {
        // Each pass remembers its own (C14, 3 December 2026). Here each pass bevels the top edges, so the top face is 2 mm
        // smaller each way every pass: 30 × 20 before the first, 28 × 18 before the second, 26 × 16 before a third.
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("Box", Args(("length", "30 mm"), ("width", "20 mm"), ("height", "10 mm")), name: "block", cancellationToken: Token);
        await tools.Add("flow.repeat", Args(("count", "2"), ("from", "@block")), name: "stepped", cancellationToken: Token);
        var said = await tools.Add("op.chamfer", Args(("edges", "edges(@stepped: .GroupBy(Axis.Z).Last())"), ("length", "1 mm")), into: "stepped.body", name: "eased", cancellationToken: Token);
        Assert.Contains("No errors or warnings", said, StringComparison.Ordinal);
        Selector Eased() => Assert.IsType<Selector>(Stored(w, "eased", "edges"));
        var loop = w.State.Graph.Named("stepped")!.Id;
        string Pass(int n) => Ways.Pass(null, loop, n);
        Assert.Null(Eased().Expect);
        Assert.Equal([Pass(0), Pass(1)], Eased().Cases.Ways);
        Assert.Equal([30, 20, 0], Eased().Cases[Pass(0)]!.Expect.Around.Size);
        Assert.Equal([28, 18, 0], Eased().Cases[Pass(1)]!.Expect.Around.Size);
        Assert.Contains("not checked yet", said, StringComparison.Ordinal);
        Assert.DoesNotContain("nothing wrong", said, StringComparison.Ordinal);
        Assert.Contains("NOTES", said, StringComparison.Ordinal); // remembered as made: not checked yet, a note

        // One more pass, the commonest edit a loop has: the new pass is its own, filled, and nothing warns.
        var more = await tools.Set("stepped", Args(("count", "3")), Token);
        Assert.Contains("No errors or warnings", more, StringComparison.Ordinal);
        Assert.Equal([26, 16, 0], Eased().Cases[Pass(2)]!.Expect.Around.Size);

        // Fewer passes: each that runs is checked against its own, and nothing is said (the soak's case, by construction).
        Assert.Contains("No errors or warnings", await tools.Set("stepped", Args(("count", "1")), Token), StringComparison.Ordinal);
        Assert.Contains("No errors or warnings", await tools.Set("stepped", Args(("count", "3")), Token), StringComparison.Ordinal);

        // Inside a loop, remember names its case, or is refused saying so; the loop's own node remembers them all.
        await Assert.ThrowsAsync<AssistException>(() => tools.Remember("eased", cancellationToken: Token));
        Assert.Contains("remembered anew under it", await tools.Remember("stepped", cancellationToken: Token), StringComparison.Ordinal);
        Assert.All(Eased().Cases.Entries, e => Assert.False(e.Value.AsMade));
        Assert.DoesNotContain("NOTES", await tools.Check(Token), StringComparison.Ordinal);

        // A change that alters what every pass selects: a hole through the block, whose rim joins the top edges at every
        // pass. Each pass warns of its own, and what is made from the loop says it once.
        await tools.Add("part.cylinder", Args(("diameter", "4 mm"), ("height", "30 mm")), name: "bore", after: "block", cancellationToken: Token);
        await tools.Add("op.cut", Args(("tool", "@bore"), ("target", "@block")), name: "drilled", after: "bore", cancellationToken: Token);
        Assert.Contains("selector now selects 5 edges instead of 4", await tools.Check(Token), StringComparison.Ordinal);
        var one = await tools.Remember("eased", @case: "stepped", cancellationToken: Token);
        Assert.Contains("remembered anew in pass 1 of stepped", one, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Which_group_a_step_takes_is_written_and_read_as_a_number_is_anywhere()
    {
        var (w, tools) = await Scene(NumberUnit.Millimetre);
        await tools.Add("value.number", Args(("kind", "number"), ("value", "1")), after: "bore", name: "which", cancellationToken: Token);

        // A number node, an expression of it, and in a loop's body the loop's pass: each read, stored as the argument it
        // is, and printed so that it reads back to the same.
        await RoundTrip(w, tools, "uprights", "select", "edges(@block: .ParallelTo(Axis.Z).GroupBy(Axis.X)[@which])", "edges(@block: .ParallelTo(Axis.Z).GroupBy(Axis.X)[@which])");
        var group = Assert.IsType<GroupStep>(Assert.IsType<Selector>(Stored(w, "uprights", "select")).Steps!.Steps[^1]);
        Assert.Equal(new NodeReference(Named(w, "which").Id), group.Take);
        Assert.Equal(2, Assert.IsAssignableFrom<SelectionValue>(w.ResultOf(Named(w, "uprights").Id)).Count);

        // An expression is printed as the graph shows one anywhere (a true minus sign), and reads back.
        await RoundTrip(w, tools, "uprights", "select", "edges(@block: .ParallelTo(Axis.Z).GroupBy(Axis.X)[which - 1])", "edges(@block: .ParallelTo(Axis.Z).GroupBy(Axis.X)[which − 1])");
        await RoundTrip(w, tools, "eased", "edges", "edges(@stepped: .ParallelTo(Axis.Z).GroupBy(Axis.Z)[pass(@stepped)])", "edges(@stepped: .ParallelTo(Axis.Z).GroupBy(Axis.Z)[pass(@stepped)])");
        Assert.Equal(new LoopVariable(Named(w, "stepped").Id), Assert.IsType<GroupStep>(Assert.IsType<Selector>(Stored(w, "eased", "edges")).Steps!.Steps[^1]).Take);

        // What can't be a place is refused where it is read, saying what one is.
        async Task<string> Refused(string text) =>
            (await Assert.ThrowsAsync<AssistException>(() => tools.Set("uprights", Args(("select", text)), Token))).Message;
        Assert.Contains("A group's place", await Refused("edges(@block: .GroupBy(Axis.X)[2 mm])"), StringComparison.Ordinal);
        Assert.Contains("isn't a node", await Refused("edges(@block: .GroupBy(Axis.X)[@nowhere])"), StringComparison.Ordinal);
        Assert.Contains("isn't a loop", await Refused("edges(@block: .GroupBy(Axis.X)[pass(@block)])"), StringComparison.Ordinal);

        // Deleting the number leaves the step saying what it was, the selector kept; printed, it reads back as it is.
        await tools.Set("uprights", Args(("select", "edges(@block: .ParallelTo(Axis.Z).GroupBy(Axis.X)[@which])")), Token);
        var deleted = await tools.Delete("which", Token);
        Assert.Contains("Left missing (1 input)", deleted, StringComparison.Ordinal);
        Assert.Equal("edges(@block: .ParallelTo(Axis.Z).GroupBy(Axis.X)[(missing: was which)])", await Printed(tools, "uprights", "select"));
        Assert.Contains("A group's place needs a plain number: which was deleted.", await tools.Check(Token), StringComparison.Ordinal);
        var before = w.State.Graph;
        await tools.Set("uprights", Args(("select", await Printed(tools, "uprights", "select"))), Token);
        Assert.Same(before, w.State.Graph);
        GraphFile.Read(GraphFile.Write(w.State.Graph));
    }

    [Fact]
    public async Task A_selector_whose_shape_failed_holds_nothing_until_the_first_good_result_fills_it()
    {
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("Box", Args(("length", "30 mm"), ("width", "20 mm"), ("height", "10 mm")), name: "block", cancellationToken: Token);
        await tools.Add("op.fillet", Args(("edges", "edges(@block: .ParallelTo(Axis.Z))"), ("radius", "50 mm")), name: "tooLarge", cancellationToken: Token);
        var said = await tools.Add("op.chamfer", Args(("edges", "edges(@tooLarge: .GroupBy(Axis.Z).Last())"), ("length", "1 mm")), name: "eased", cancellationToken: Token);

        // The fillet failed, so there is nothing to select of: the selector is stored saying it holds nothing ("unset" in
        // the file), and its node didn't run.
        Assert.Null(Assert.IsType<Selector>(Stored(w, "eased", "edges")).Expect);
        Assert.Contains("\"expect\": \"unset\"", GraphFile.Write(w.State.Graph), StringComparison.Ordinal);
        Assert.Contains("Not run", said, StringComparison.Ordinal);

        // The fillet mended: the graph that first gives the chamfer a good selection pays it, with no call of its own,
        // and nothing warns.
        var mended = await tools.Set("tooLarge", Args(("radius", "2 mm")), Token);
        var filled = Assert.IsType<Selector>(Stored(w, "eased", "edges")).Expect;
        Assert.NotNull(filled);
        Assert.True(filled.Count > 0);
        Assert.Contains("No errors or warnings", mended, StringComparison.Ordinal);
        Assert.DoesNotContain("unset", GraphFile.Write(w.State.Graph), StringComparison.Ordinal);

        // The filling isn't an undo step of its own: one undo takes back the set, and the graph before it.
        w.Apply(Commands.Undo);
        Assert.Equal(50, ((NumberValue)((Literal)Stored(w, "tooLarge", "radius")).Value).Number);
    }

    [Fact]
    public async Task A_graph_opened_with_nothing_remembered_is_filled_when_first_worked_out()
    {
        // As a file written by hand might be: a selector with "expect": "unset" over a good solid.
        var box = Node.Create("part.box", 1).WithName("block");
        var fillet = Node.Create("op.fillet", 1,
            ("edges", new Selector(Selects.Edges, new NodeReference(box.Id), SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null)),
            ("radius", Literal.Number(1, NumberUnit.Millimetre))).WithName("rounded");
        var w = new FileWorkspace(GraphFile.Read(GraphFile.Write(Graph.Of(box, fillet))));
        var tools = new AssistantTools(w);
        var check = await tools.Check(Token);
        Assert.Contains("No errors or warnings", check, StringComparison.Ordinal);
        Assert.Equal(4, Assert.IsType<Selector>(Stored(w, "rounded", "edges")).Expect!.Count);
        Assert.False(w.State.CanUndo); // filled, not edited
    }

    [Fact]
    public async Task With_no_rule_the_four_operations_give_their_shape_unchanged_and_say_so_and_anything_else_says_what_it_needs()
    {
        var (w, tools) = await Scene(NumberUnit.Millimetre);
        foreach (var (node, input, word, doing) in new[]
                 {
                     ("rounded", "edges", "edges", "rounded"), ("bevelled", "edges", "edges", "bevelled"),
                     ("hollow", "openings", "faces", "hollowed"), ("drafted", "faces", "faces", "drafted"),
                 })
        {
            var said = await tools.Set(node, Args((input, $"{word}(@block: unset)")), Token);
            Assert.Contains($"WARNING No {word} chosen yet: nothing is {doing}.", said, StringComparison.Ordinal);
            var block = Assert.IsType<PartValue>(w.ResultOf(Named(w, "block").Id)).Part;
            Assert.Same(block, Assert.IsType<PartValue>(w.ResultOf(Named(w, node).Id)).Part); // the shape itself, unchanged
            Assert.Null(Assert.IsType<Selector>(Stored(w, node, input)).Expect);
        }

        var check = await tools.Check(Token);
        Assert.Contains($"({BuiltIn.NothingChosen})", check, StringComparison.Ordinal);
        Assert.Contains("Try: Pick them in the view, or choose a rule.", check, StringComparison.Ordinal);

        // An Extrude joined to its target carries that on unchanged, and says so, as a Fillet does (D7, with F10's one
        // Extrude); anywhere else nothing chosen is the missing input it would be with no selector at all.
        Assert.Contains("WARNING No faces chosen yet: nothing is extruded.",
            await tools.Set("raised", Args(("profile", "faces(@block: unset)")), Token), StringComparison.Ordinal);
        Assert.Contains("ERROR Edges needs Selector: no edges are chosen yet. (swarf.missing-argument)",
            await tools.Set("uprights", Args(("select", "edges(@block: unset)")), Token), StringComparison.Ordinal);
        Assert.Contains("(swarf.missing-argument)", await tools.Set("halved", Args(("plane", "faces(@block: unset)")), Token), StringComparison.Ordinal);
        GraphFile.Read(GraphFile.Write(w.State.Graph));
    }

    [Fact]
    public async Task A_selector_node_is_used_by_its_name_and_the_fillet_works_on_the_solid_it_selects_of()
    {
        var (w, tools) = await Scene(NumberUnit.Millimetre);
        var said = await tools.Add("op.fillet", Args(("edges", "@uprights"), ("radius", "1 mm")), name: "again", cancellationToken: Token);
        Assert.Equal(new NodeReference(Named(w, "uprights").Id), Stored(w, "again", "edges"));
        Assert.Contains("Fillet: uprights, 1 mm", said, StringComparison.Ordinal);
        var block = Assert.IsType<PartValue>(w.ResultOf(Named(w, "block").Id)).Part;
        Assert.True(Assert.IsType<PartValue>(w.ResultOf(Named(w, "again").Id)).Part.Volume < block.Volume); // the block, rounded
        var shown = await tools.Show(Token);
        Assert.Contains("uprights [yours, not yet looked over]: Edges: edges(@block: .ParallelTo(Axis.Z)) -> 4 edges", shown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_operations_list_and_the_instructions_say_how_a_selector_is_written()
    {
        var tools = new AssistantTools(new FileWorkspace(Graph.Empty));
        var fillet = tools.Operations("fillet");
        Assert.DoesNotContain("    shape:", fillet, StringComparison.Ordinal);
        Assert.Contains("    edges: edges;", fillet, StringComparison.Ordinal);
        Assert.Contains("edges(@plate:", fillet, StringComparison.Ordinal);
        var edges = tools.Operations("select.edges");
        Assert.Contains("    select: edges;", edges, StringComparison.Ordinal);

        foreach (var needed in new[]
                 {
                     "edges(@plate: .ParallelTo(Axis.Z))", "no shape of their own", "unset", "swarf.nothing-chosen", "swarf.selection-changed", "select=",
                     // The habit is the step before; remembering is its own tool; a group's place may come from elsewhere.
                     "edges(above: .ParallelTo(Axis.Z))", "`remember`", "remembered anew: 5 edges where", "[pass(@holes)]", "can't be spliced",
                 })
        {
            Assert.Contains(needed, McpTools.Instructions, StringComparison.Ordinal);
        }

        // Nothing still says that setting a selector again accepts a changed selection: it doesn't.
        Assert.DoesNotContain("which remembers it anew", McpTools.Instructions, StringComparison.Ordinal);
    }
}
