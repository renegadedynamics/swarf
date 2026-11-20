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
        await tools.Add("part.cylinder", Args(("radius", "2 mm"), ("height", "10 mm")), name: "bore", cancellationToken: Token);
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
        await tools.Add("op.extrude", Args(("faces", top), ("distance", "2 mm")), name: "raised", cancellationToken: Token);
        await tools.Add("op.thicken", Args(("faces", top), ("thickness", "1 mm")), name: "skin", cancellationToken: Token);
        await tools.Add("sketch.place", Args(("sketch", "@disc"), ("plane", top)), name: "placed", cancellationToken: Token);
        await tools.Add("op.split", Args(("shape", "@block"), ("plane", top + " - 2 mm")), name: "halved", cancellationToken: Token);
        await tools.Add("op.rotate", Args(("shape", "@block"), ("axis", "faces(@bore: .Where(GeomType.Cylinder))")), name: "turned", cancellationToken: Token);
        await tools.Add("op.sweep", Args(("profile", "@disc"), ("path", "edges(@block: .ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last())")),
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
        { "raised", "faces", "faces(@block: .GroupBy(Axis.X).Last())", "faces(@block: .GroupBy(Axis.X).Last())" },
        { "raised", "faces", "faces(@block: unset)", "faces(@block: unset)" },
        { "skin", "faces", "faces(@bore: .Where(GeomType.Cylinder))", "faces(@bore: .Where(GeomType.Cylinder))" },
        { "placed", "plane", "faces(@block: .GroupBy(Axis.Y).Last())", "faces(@block: .GroupBy(Axis.Y).Last())" },
        { "placed", "plane", "faces(@block: .GroupBy(Axis.Y).Last()) + 2 mm", "faces(@block: .GroupBy(Axis.Y).Last()) + 2 mm" },
        { "halved", "plane", "faces(@design.body: .GroupBy(Axis.Z).Last()) - 1 mm", "faces(@design.body: .GroupBy(Axis.Z).Last()) - 1 mm" },
        { "turned", "axis", "edges(@block: .ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last())", "edges(@block: .ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last())" },
        { "turned", "axis", "faces(@bore: .Where(GeomType.Cylinder)) through (3 mm, 4 mm, 0 mm)", "faces(@bore: .Where(GeomType.Cylinder)) through (3 mm, 4 mm, 0 mm)" },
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
        Assert.Equal(SelectorOf.Edges, selector.Selects);
        Assert.Equal(new NodeReference(Named(w, "block").Id), selector.Of);
        Assert.Equal(
            [new TypeStep(GeomType.Line), new ParallelStep(SelectorStep.Axis("Z")), GroupStep.ByMeasure(ShapeKey.Length, -2)],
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
        foreach (var (operation, input, word) in new[] { ("op.fillet", "edges", "edges"), ("op.chamfer", "edges", "edges"), ("op.shell", "openings", "faces"), ("op.draft", "faces", "faces") })
        {
            var added = await Assert.ThrowsAsync<AssistException>(() => tools.Add(operation, Args(("shape", "@block")), cancellationToken: Token));
            Assert.Contains("has no shape of its own", added.Message, StringComparison.Ordinal);
            Assert.Contains($"{input}={word}(@plate: .GroupBy(Axis.Z).Last())", added.Message, StringComparison.Ordinal);
        }

        var set = await Assert.ThrowsAsync<AssistException>(() => tools.Set("rounded", Args(("shape", "@bore")), Token));
        Assert.Equal("Fillet has no shape of its own: it works on the solid its edges are selected of. Name that solid in the selector, as " +
                     "edges=edges(@plate: .GroupBy(Axis.Z).Last()); its parameters are edges, radius.", set.Message);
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
        Assert.Same(before, w.State.Graph);
    }

    [Fact]
    public async Task A_selector_an_assistant_writes_holds_what_it_selects_and_setting_it_again_remembers_anew()
    {
        var (w, tools) = await Scene(NumberUnit.Millimetre);
        var said = await tools.Set("rounded", Args(("edges", "edges(@block: .ParallelTo(Axis.Z))")), Token);
        var made = Assert.IsType<Selector>(Stored(w, "rounded", "edges"));
        Assert.Equal(4, made.Expect!.Count);
        Assert.Equal(["line"], made.Expect.Types);
        Assert.DoesNotContain(BuiltIn.NotRemembered, said, StringComparison.Ordinal);
        Assert.DoesNotContain(BuiltIn.NotRemembered, await tools.Check(Token), StringComparison.Ordinal);

        // The block grows a hole down through it: the selector now selects the block's uprights still, but a selector of
        // every edge would select more, and says so until it is set again, which is how an assistant accepts the change.
        await tools.Set("rounded", Args(("edges", "edges(@block)")), Token);
        Assert.Equal(12, Assert.IsType<Selector>(Stored(w, "rounded", "edges")).Expect!.Count);
        await tools.Set("block", Args(("height", "200 mm")), Token); // the same edges, far larger: the box round them moved by more than its size
        var check = await tools.Check(Token);
        Assert.Contains($"WARNING at {Addresses.Of(w.State.Graph, Named(w, "rounded").Id)} (rounded): Edges: This selector now selects", check, StringComparison.Ordinal);
        Assert.Contains($"({BuiltIn.SelectionChanged})", check, StringComparison.Ordinal);

        await tools.Set("rounded", Args(("edges", await Printed(tools, "rounded", "edges"))), Token);
        Assert.DoesNotContain("(rounded): Edges: This selector now selects", await tools.Check(Token), StringComparison.Ordinal);
        Assert.Equal(200, Assert.IsType<Selector>(Stored(w, "rounded", "edges")).Expect!.Size[2], 6);

        // One undo step for the set, with what it remembered: back to the selector that warned.
        w.Apply(Commands.Undo);
        Assert.Equal(10, Assert.IsType<Selector>(Stored(w, "rounded", "edges")).Expect!.Size[2], 6);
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

        // The fillet mended: the chamfer's first good result fills it, with no call of its own, and nothing warns.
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
            ("edges", new Selector(SelectorOf.Edges, new NodeReference(box.Id), SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null)),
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

        // Anywhere else, nothing chosen is the missing input it would be with no selector at all.
        Assert.Contains("ERROR Extrude needs Faces: no faces are chosen yet. (swarf.missing-argument)",
            await tools.Set("raised", Args(("faces", "faces(@block: unset)")), Token), StringComparison.Ordinal);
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

        foreach (var needed in new[] { "edges(@plate: .ParallelTo(Axis.Z))", "no shape of their own", "unset", "swarf.nothing-chosen", "swarf.selection-changed", "select=" })
        {
            Assert.Contains(needed, McpTools.Instructions, StringComparison.Ordinal);
        }
    }
}
