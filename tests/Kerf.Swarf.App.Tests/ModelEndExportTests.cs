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
            var said = Assert.Single(file.Warnings, w => w.Code == ModelTaken.Code);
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
        Assert.DoesNotContain(file.Warnings, w => w.Code == ModelTaken.Code);
        // A face by number, where the graph ends in no sketch, is the model's, said: a plane last is passed over.
        var datum = await Made(Box("plate"), Plane("datum"));
        var (top, of) = Exports.Outline(datum, face: 5);
        Assert.Equal(Id(datum, "plate"), of);
        Assert.Contains(top.Notes, n => n.Code == ModelTaken.Code);
    }

    [Fact]
    public async Task A_plane_last_is_passed_over_and_said()
    {
        var s = await Made(Box("plate"), Plane("datum"));
        var file = Exports.Write(s, ShapeFormat.Stl, cancellationToken: Token);
        Assert.Equal(Id(s, "plate"), file.Node);
        Assert.Contains("node 2 (datum), after it, gives no part", Assert.Single(file.Warnings, w => w.Code == ModelTaken.Code).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Several_nodes_after_the_end_are_each_named()
    {
        var s = await Made(Box("plate"), Plane("datum"), Sketch("next"));
        var said = Assert.Single(Exports.Write(s, ShapeFormat.Stl, cancellationToken: Token).Warnings, w => w.Code == ModelTaken.Code);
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
        Assert.DoesNotContain(file.Warnings, w => w.Code == ModelTaken.Code);
        Assert.Contains(file.Warnings, w => w.Code == HandingOn.SuppressedCode);
    }

    [Fact]
    public async Task A_selected_node_is_exported_as_before_and_nothing_is_said_of_the_end()
    {
        var s = await Made(Box("first"), Box("second", 10), Sketch("next"));
        var first = s with { Selected = Id(s, "first") };
        var file = Exports.Write(first, ShapeFormat.Stl, cancellationToken: Token);
        Assert.Equal(Id(s, "first"), file.Node);
        Assert.DoesNotContain(file.Warnings, w => w.Code == ModelTaken.Code);
        Assert.Null(PrintChecks.Run(first, Printer.Default, cancellationToken: Token).Taken);

        // A sketch selected, which an STL can't take: the model, said, never the sketch refused as the last node was.
        var sketch = s with { Selected = Id(s, "next") };
        var model = Exports.Write(sketch, ShapeFormat.Stl, cancellationToken: Token);
        Assert.Equal(Id(s, "second"), model.Node);
        Assert.Contains(model.Warnings, w => w.Code == ModelTaken.Code);
        // The sketch selected is what a STEP and an outline take.
        Assert.Equal(Id(s, "next"), Exports.Write(sketch, ShapeFormat.Step, cancellationToken: Token).Node);
    }

    [Fact]
    public async Task Of_several_top_level_parts_the_last_is_the_model_as_before()
    {
        var s = await Made(Box("first"), Box("second", 10));
        var file = Exports.Write(s, ShapeFormat.ThreeMf, cancellationToken: Token);
        Assert.Equal(Id(s, "second"), file.Node);
        Assert.DoesNotContain(file.Warnings, w => w.Code == ModelTaken.Code);
        Assert.Null(Problems.Of(s).Taken);

        // With a sketch after them: the last part, said.
        var more = await Made(Box("first"), Box("second", 10), Sketch("next"));
        var said = Exports.Write(more, ShapeFormat.ThreeMf, cancellationToken: Token);
        Assert.Equal(Id(more, "second"), said.Node);
        Assert.Contains("Took node 2 (second)", Assert.Single(said.Warnings, w => w.Code == ModelTaken.Code).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_body_of_the_end_hidden_in_the_view_is_left_out_though_the_view_shows_the_sketch()
    {
        // The plate's body hidden while it was selected; then nothing selected, the view showing the sketch after it. The
        // export takes the plate, and leaves its hidden body out, said, as it would with the plate selected: never the
        // earlier node, and never the hidden body written unsaid.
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
        Assert.Contains(with.Warnings, w => w.Code == ModelTaken.Code);
    }
}
