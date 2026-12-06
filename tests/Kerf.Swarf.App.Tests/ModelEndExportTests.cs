using Kerf.Swarf.Assist;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The owner's ruling of 6 December 2026 (C17, C27, C29; the conventions triage's choice 3 (b)): with nothing selected,
/// export, the print checks, Check fit and <c>check</c> take the model's end, as the view shows it, and say which node
/// they took where it isn't the last (<c>swarf.model-end-taken</c>); a selected node is exported as before. Through the
/// app's state: the same node as the view's ghost (<see cref="Shown.End"/>), for a graph ending in a sketch, a plane or a
/// node switched off, a selection, several top-level parts, and a body of the end hidden in the view.
/// </summary>
public sealed class ModelEndExportTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static IReadOnlyDictionary<string, string> Args(params (string Name, string Value)[] pairs) => pairs.ToDictionary(p => p.Name, p => p.Value);

    // A graph made as an assistant makes it, worked out; nothing selected.
    private static async Task<AppState> Made(params Func<AssistantTools, Task>[] steps)
    {
        var workspace = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(workspace);
        foreach (var step in steps)
        {
            await step(tools);
        }

        await workspace.Settle(Token);
        return workspace.State with { Selected = null };
    }

    private static Func<AssistantTools, Task> Box(string name, double size = 20) =>
        t => t.Add("Box", Args(("length", $"{size} mm"), ("width", $"{size} mm"), ("height", "5 mm")), name: name, cancellationToken: Token);

    private static Func<AssistantTools, Task> Sketch(string name) => t => t.Add("Rectangle", name: name, cancellationToken: Token);

    private static Func<AssistantTools, Task> Plane(string name) =>
        t => t.Add("plane.offset", Args(("plane", "XY"), ("distance", "12 mm")), name: name, cancellationToken: Token);

    private static NodeId Id(AppState s, string name) => s.Graph.Nodes.Single(n => n.Name == name).Id;

    [Fact]
    public async Task A_graph_ending_in_a_sketch_exports_the_part_the_view_shows_and_says_which()
    {
        var s = await Made(Box("plate"), Sketch("next"));
        var plate = Id(s, "plate");
        // The view ghosts the plate behind the sketch it shows: the model's end.
        Assert.Equal(plate, Shown.End(s, s.Graph.Nodes)!.Id);
        Assert.Equal(plate, Shown.For(s)!.ContextOf);
        foreach (var format in new[] { ShapeFormat.Stl, ShapeFormat.ThreeMf, ShapeFormat.Step })
        {
            Assert.Equal(plate, Exports.NodeFor(s, format));
            var file = Exports.Write(s, format, cancellationToken: Token);
            Assert.Equal(plate, file.Node);
            var said = Assert.Single(file.Noted);
            Assert.Equal(ModelTaken.Code, said.Code);
            Assert.DoesNotContain(file.Warnings, w => w.Code == ModelTaken.Code); // a note, never a warning
            Assert.Equal("Took node 1 (plate), the model's end, as the view shows it: node 2 (next), after it, gives no part, so isn't part of the model.", said.Message);
            // The same bytes as the plate named: only the words differ.
            Assert.Equal(Exports.Write(s, format, plate, cancellationToken: Token).Data, file.Data);
        }

        // The print checks, Check fit and check take it too, and say it in the same words.
        var printed = PrintChecks.Run(s, Printer.Default, cancellationToken: Token);
        Assert.Equal(plate, printed.Node);
        Assert.Equal(ModelTaken.Code, printed.Taken?.Code);
        Assert.Contains($"NOTE Took node 1 (plate), the model's end", PrintChecks.Text(printed, id => id.Value), StringComparison.Ordinal);
        var fit = FitChecks.Run(s, 0.2, cancellationToken: Token);
        Assert.Equal(plate, fit.Node);
        Assert.Equal(ModelTaken.Code, fit.Taken?.Code);
        var problems = Problems.Of(s);
        Assert.Equal(Id(s, "next"), problems.ResultNode);
        Assert.Equal(plate, problems.Model);
        Assert.Equal(ModelTaken.Code, problems.Taken?.Code);
        Assert.Equal(plate, PrintFace.Printed(s)!.Value.Node);
    }

    [Fact]
    public async Task A_sketch_drawn_last_is_still_what_an_outline_takes()
    {
        // SVG and DXF are written from a sketch: one drawn last is taken, as before, and nothing need be said.
        var s = await Made(Box("plate"), Sketch("cut"));
        var file = Exports.Write(s, ShapeFormat.Svg, cancellationToken: Token);
        Assert.Equal(Id(s, "cut"), file.Node);
        Assert.Empty(file.Noted);
        // A face by number, where the graph ends in no sketch, is the model's, said: a plane last is passed over.
        var datum = await Made(Box("plate"), Plane("datum"));
        var top = Exports.Write(datum, ShapeFormat.Svg, face: 5, cancellationToken: Token);
        Assert.Equal(Id(datum, "plate"), top.Node);
        Assert.Equal(ModelTaken.Code, Assert.Single(top.Noted).Code);
    }

    [Fact]
    public async Task A_plane_last_is_passed_over_and_said()
    {
        var s = await Made(Box("plate"), Plane("datum"));
        var file = Exports.Write(s, ShapeFormat.Stl, cancellationToken: Token);
        Assert.Equal(Id(s, "plate"), file.Node);
        Assert.Contains("node 2 (datum), after it, gives no part", Assert.Single(file.Noted, w => w.Code == ModelTaken.Code).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Several_nodes_after_the_end_are_each_named()
    {
        var s = await Made(Box("plate"), Plane("datum"), Sketch("next"));
        var said = Assert.Single(Exports.Write(s, ShapeFormat.Stl, cancellationToken: Token).Noted);
        Assert.Contains("the 2 nodes after it (node 2 (datum), node 3 (next)) give no part, so aren't part of the model", said.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_last_node_switched_off_is_passed_over_as_before_and_nothing_more_is_said()
    {
        // A part switched off with nothing to hand on is stepped over, as the graph's result always did: the end is the
        // last node then, so only what is suppressed is said.
        var workspace = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(workspace);
        await Box("plate")(tools);
        await Box("spare", 10)(tools);
        await tools.Suppress("spare", true, Token);
        await workspace.Settle(Token);
        var s = workspace.State with { Selected = null };
        var file = Exports.Write(s, ShapeFormat.Stl, cancellationToken: Token);
        Assert.Equal(Id(s, "plate"), file.Node);
        Assert.Empty(file.Noted);
        Assert.Contains(file.Warnings, w => w.Code == HandingOn.SuppressedCode);
    }

    [Fact]
    public async Task A_selected_node_the_format_takes_is_exported_as_before_and_nothing_is_said_of_the_end()
    {
        var s = await Made(Box("first"), Box("second", 10), Sketch("next"));
        var first = s with { Selected = Id(s, "first") };
        var file = Exports.Write(first, ShapeFormat.Stl, cancellationToken: Token);
        Assert.Equal(Id(s, "first"), file.Node);
        Assert.Empty(file.Noted);
        Assert.Null(PrintChecks.Run(first, Printer.Default, cancellationToken: Token).Taken);
        // The sketch selected is what a STEP and an outline take.
        var sketch = s with { Selected = Id(s, "next") };
        Assert.Equal(Id(s, "next"), Exports.Write(sketch, ShapeFormat.Step, cancellationToken: Token).Node);
        Assert.Equal(Id(s, "next"), Exports.Write(sketch, ShapeFormat.Svg, cancellationToken: Token).Node);
    }

    [Fact]
    public async Task A_selected_node_the_format_cant_take_is_refused_naming_it_never_another_written()
    {
        // The owner's ruling of 6 December 2026: refused, saying why and how to export the model, wherever the sketch is.
        foreach (var s in new[] { await Made(Box("first"), Box("second", 10), Sketch("next")), await Made(Box("first"), Sketch("next"), Box("second", 10)) })
        {
            var sketch = s with { Selected = Id(s, "next") };
            var place = Tree.Label(s.Graph, Id(s, "next"));
            foreach (var format in new[] { ShapeFormat.Stl, ShapeFormat.ThreeMf })
            {
                var refused = Assert.Throws<ShapeExportException>(() => Exports.Write(sketch, format, cancellationToken: Token));
                Assert.Equal("swarf.export-not-a-solid", refused.Code);
                Assert.Equal($"The selected node, {place} (next), is a sketch; {ShapeExport.TypeName(format)} needs a solid.", refused.Message);
                Assert.Equal("Select a part, or clear the selection (Esc) to export the model.", refused.Try);
            }

            // The checks of what is exported refuse it too, in their own words.
            var printed = Assert.Throws<ShapeExportException>(() => PrintChecks.Run(sketch, Printer.Default, cancellationToken: Token));
            Assert.Equal($"The selected node, {place} (next), is a sketch; the print checks need a solid.", printed.Message);
            Assert.Equal("swarf.export-not-a-solid", Assert.Throws<ShapeExportException>(() => FitChecks.Run(sketch, 0.2, cancellationToken: Token)).Code);
        }

        // A part selected for an outline, with no face picked: refused, never a sketch drawn last in its place.
        var plate = await Made(Box("plate"), Sketch("cut"));
        var outline = Assert.Throws<ShapeExportException>(() => Exports.Write(plate with { Selected = Id(plate, "plate") }, ShapeFormat.Svg, cancellationToken: Token));
        Assert.Equal("swarf.export-not-a-sketch", outline.Code);
        Assert.StartsWith("The selected node, node 1 (plate), is a solid; an SVG outline is written from a sketch or a flat face.", outline.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Of_several_top_level_parts_the_last_is_the_model_as_before()
    {
        var s = await Made(Box("first"), Box("second", 10));
        var file = Exports.Write(s, ShapeFormat.ThreeMf, cancellationToken: Token);
        Assert.Equal(Id(s, "second"), file.Node);
        Assert.Empty(file.Noted);
        Assert.Null(Problems.Of(s).Taken);

        // With a sketch after them: the last part, said.
        var more = await Made(Box("first"), Box("second", 10), Sketch("next"));
        var said = Exports.Write(more, ShapeFormat.ThreeMf, cancellationToken: Token);
        Assert.Equal(Id(more, "second"), said.Node);
        Assert.Contains("Took node 2 (second)", Assert.Single(said.Noted).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_graph_of_sketches_alone_takes_its_last_node_as_before()
    {
        // No node gives a part: the graph's result, as it always was. A STEP writes the sketch, nothing said; an STL refuses
        // it as no solid, which is true of the whole graph.
        var s = await Made(Sketch("a"), Sketch("b"));
        Assert.Null(Shown.End(s, s.Graph.Nodes));
        var step = Exports.Write(s, ShapeFormat.Step, cancellationToken: Token);
        Assert.Equal(Id(s, "b"), step.Node);
        Assert.Empty(step.Noted);
        Assert.Equal("swarf.export-not-a-solid", Assert.Throws<ShapeExportException>(() => Exports.Write(s, ShapeFormat.Stl, cancellationToken: Token)).Code);
        Assert.Null(Problems.Of(s).Taken);
    }

    [Fact]
    public async Task A_body_of_the_end_hidden_in_the_view_is_left_out_though_the_view_shows_the_sketch()
    {
        // The plate's body hidden while it was selected; then nothing selected, the view showing the sketch after it. The
        // export takes the plate and leaves its hidden body out, as it would with the plate selected: here every body, so
        // refused; never the earlier node, and never the hidden body written unsaid.
        var s = await Made(Box("plate"), Sketch("next"));
        var plate = s with { Selected = Id(s, "plate") };
        var body = Assert.Single(Bodies.Of(plate, Shown.For(plate)).Bodies);
        var hidden = Bodies.Show(plate, body, shown: false) with { Selected = null };
        var refused = Assert.Throws<ShapeExportException>(() => Exports.Write(hidden, ShapeFormat.Stl, cancellationToken: Token));
        Assert.Equal("swarf.export-all-hidden", refused.Code);
        Assert.Equal("swarf.export-all-hidden", Assert.Throws<ShapeExportException>(() => PrintChecks.Run(hidden, Printer.Default, cancellationToken: Token)).Code);
        // With it, asked for: the plate, said.
        var with = Exports.Write(hidden, ShapeFormat.Stl, withHidden: true, cancellationToken: Token);
        Assert.Equal(Id(s, "plate"), with.Node);
        Assert.Equal(ModelTaken.Code, Assert.Single(with.Noted).Code);
    }

    [Fact]
    public async Task One_body_of_several_hidden_is_left_out_and_said_whichever_node_the_view_shows()
    {
        // A list of a lid and a base, then a sketch: the list is the model's end. The lid hidden while the list was
        // selected is left out, said, with nothing selected; and with a node selected that is the end too.
        static Literal Mm(double x) => new(new Core.Values.NumberValue(x, Core.Values.Dimension.Length));
        static Node Part(string name, double size) =>
            Node.Create("part.box", 1, ("length", Mm(size)), ("width", Mm(size)), ("height", Mm(4))).WithName(name);
        var list = Node.Create(Core.Operations.Flow.List, 1).WithName("parts").WithBlocks(Block.Of("items", Part("lid", 10), Part("base", 20)));
        var workspace = new FileWorkspace(Graph.Of(list));
        await Sketch("next")(new AssistantTools(workspace));
        await workspace.Settle(Token);
        var s = workspace.State with { Selected = list.Id };
        var lid = Bodies.Of(s, Shown.For(s)).Bodies.Single(b => b.Name == "lid");
        var hidden = Bodies.Show(s, lid, shown: false) with { Selected = null };
        var file = Exports.Write(hidden, ShapeFormat.ThreeMf, cancellationToken: Token);
        Assert.Equal(list.Id, file.Node);
        Assert.Equal(["base"], file.BodyNames);
        Assert.Contains(file.Warnings, w => w.Code == "swarf.export-hidden-left-out");
        Assert.Equal(ModelTaken.Code, Assert.Single(file.Noted).Code);
        Assert.Equal(["lid"], Exports.Hidden(hidden, ShapeFormat.ThreeMf).Select(b => b.Name));
    }

    // ----- Imported meshes count as parts (the owner's ruling of 6 December 2026)

    private static Node MeshNode(string name)
    {
        // A closed tetrahedron, 10 mm along each axis, as a binary STL.
        float[][] corners = [[0, 0, 0], [10, 0, 0], [0, 10, 0], [0, 0, 10]];
        int[][] faces = [[0, 2, 1], [0, 1, 3], [0, 3, 2], [1, 2, 3]];
        var data = new byte[84 + 50 * 4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(80), 4);
        for (var f = 0; f < 4; f++)
        {
            for (var k = 0; k < 3; k++)
            {
                for (var c = 0; c < 3; c++)
                {
                    System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(84 + 50 * f + 12 + 12 * k + 4 * c), corners[faces[f][k]][c]);
                }
            }
        }

        return Node.Create(Core.Operations.BuiltIn.ImportMeshId, 1, ("file", new Literal(Core.Imports.ImportFiles.Embedded(name + ".stl", data)))).WithName(name);
    }

    private static Node BoxNode(string name) =>
        Node.Create("part.box", 1, ("length", Length(20)), ("width", Length(20)), ("height", Length(5))).WithName(name);

    private static Literal Length(double x) => new(new Core.Values.NumberValue(x, Core.Values.Dimension.Length));

    private static async Task<AppState> MadeWith(Node[] first, params Func<AssistantTools, Task>[] steps)
    {
        var workspace = new FileWorkspace(Graph.Of(first));
        var tools = new AssistantTools(workspace);
        foreach (var step in steps)
        {
            await step(tools);
        }

        await workspace.Settle(Token);
        return workspace.State with { Selected = null };
    }

    [Fact]
    public async Task A_mesh_last_is_the_model_the_view_shows_and_the_export_writes()
    {
        // A box, then a mesh: the view's end is the mesh, and the STL is the mesh; the end is the last node, so nothing said.
        var both = await MadeWith([BoxNode("block"), MeshNode("tet")]);
        var tet = Id(both, "tet");
        Assert.Equal(tet, Shown.End(both, both.Graph.Nodes)!.Id);
        var file = Exports.Write(both, ShapeFormat.Stl, cancellationToken: Token);
        Assert.Equal(tet, file.Node);
        Assert.Empty(file.Noted);
        Assert.Null(Problems.Of(both).Taken);
    }

    [Fact]
    public async Task A_mesh_then_a_sketch_exports_the_mesh_said_never_needs_a_solid()
    {
        // The ruling's own case with a mesh as the end: the sketch begun after it is passed over, and said (review 1's
        // finding 6: a box, a mesh and a sketch said "needs a solid" while the mesh was no part to the view).
        var s = await MadeWith([BoxNode("block"), MeshNode("tet")], Sketch("next"));
        var tet = Id(s, "tet");
        Assert.Equal(tet, Shown.End(s, s.Graph.Nodes)!.Id);
        Assert.Equal(tet, Shown.For(s)!.ContextOf);
        var file = Exports.Write(s, ShapeFormat.Stl, cancellationToken: Token);
        Assert.Equal(tet, file.Node);
        Assert.Equal("Took node 2 (tet), the model's end, as the view shows it: node 3 (next), after it, gives no part, so isn't part of the model.",
                     Assert.Single(file.Noted).Message);
    }
}
