using Kerf.Swarf.Cli;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// The owner's ruling of 6 December 2026 (C17, C27, C29; the conventions triage's choice 3 (b)) on the command line and
/// in the assistants' tools: with no node named, <c>export</c>, <c>print-check</c>, <c>fit-check</c> and <c>check</c> take
/// the model's end, as Swarf's view shows it, and say which node they took where it isn't the last, with its code
/// (<c>swarf.model-end-taken</c>), in the same words as the app; a node named is taken as before.
/// </summary>
public sealed class ModelEndCommandTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("swarf-model-end-").FullName;

    private string Data => Path.Combine(_folder, "data");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string File(string name) => Path.Combine(_folder, name);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private const string Code = "(swarf.model-end-taken)";

    // A file made on the command line: each step "Op arg=value … --name NAME".
    private async Task<string> Made(string name, params string[][] steps)
    {
        var path = File($"{name}.swarf");
        await Program.Run(["new", path], Data);
        foreach (var step in steps)
        {
            await Program.Run(["add", path, .. step], Data);
        }

        return path;
    }

    private static readonly string[] Plate = ["Box", "length=40 mm", "width=20 mm", "height=5 mm", "--name", "plate"];
    private static readonly string[] Spare = ["Box", "length=10 mm", "width=10 mm", "height=10 mm", "--name", "spare"];
    private static readonly string[] Next = ["Rectangle", "--name", "next"];
    private static readonly string[] Datum = ["plane.offset", "plane=XY", "distance=12 mm", "--name", "datum"];

    // The same file's export by the app's one rule, of a state with nothing selected.
    private static async Task<(byte[] Data, Core.Graphs.NodeId Node)> AppExport(string path, Core.Export.ShapeFormat format, string? node = null)
    {
        var workspace = new FileWorkspace(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(path, Token)));
        await workspace.Settle(Token);
        var s = workspace.State with { Selected = null };
        var file = Exports.Write(s, format, node is null ? null : s.Graph.Nodes.Single(n => n.Name == node).Id, cancellationToken: Token);
        return (file.Data, file.Node);
    }

    [Fact]
    public async Task A_graph_ending_in_a_sketch_exports_its_part_said_the_same_by_the_command_line_the_tool_and_the_app()
    {
        var path = await Made("plate", Plate, Next);
        foreach (var format in new[] { "stl", "3mf", "step" })
        {
            var said = await Program.Run(["export", path, format, "--out", File($"cli.{format}")], Data);
            Assert.Contains("Wrote node 1's result", said, StringComparison.Ordinal);
            // A note, never a warning, the same level as the checks say it.
            Assert.Contains($"NOTE Took node 1 (plate), the model's end, as the view shows it: node 2 (next), after it, gives no part, so isn't part of the model. {Code}", said, StringComparison.Ordinal);
            Assert.DoesNotContain("WARNING Took", said, StringComparison.Ordinal);
            var tool = File($"tool.{format}");
            var replied = await new AssistantTools(new FileWorkspace(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(path, Token)))).Export(format, tool, cancellationToken: Token);
            Assert.Equal(said.Replace(File($"cli.{format}"), tool, StringComparison.Ordinal), replied);
            var app = await AppExport(path, AssistantTools.Format(format)!.Value);
            Assert.Equal(app.Data, await System.IO.File.ReadAllBytesAsync(File($"cli.{format}"), Token));
            Assert.Equal(app.Data, await System.IO.File.ReadAllBytesAsync(tool, Token));
            // The same bytes as the plate named, which says nothing of the end.
            var named = await Program.Run(["export", path, format, "--node", "plate", "--out", File($"named.{format}")], Data);
            Assert.DoesNotContain(Code, named, StringComparison.Ordinal);
            Assert.Equal(app.Data, await System.IO.File.ReadAllBytesAsync(File($"named.{format}"), Token));
        }

        // An outline still takes the sketch drawn last, as before.
        Assert.DoesNotContain(Code, await Program.Run(["export", path, "svg", "--out", File("next.svg")], Data), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Check_print_check_and_fit_check_take_the_model_and_say_which()
    {
        var path = await Made("plate", Plate, Next);
        var check = await Program.Run(["check", path], Data);
        Assert.Contains($"The model (1) is", check, StringComparison.Ordinal);
        Assert.Contains($"mm³. Took node 1 (plate), the model's end", check, StringComparison.Ordinal);
        Assert.Contains(Code, check, StringComparison.Ordinal);
        var printed = await Program.Run(["print-check", path], Data);
        Assert.Contains("Print checks of 1 (plate)", printed, StringComparison.Ordinal);
        Assert.Contains($"NOTE Took node 1 (plate), the model's end", printed, StringComparison.Ordinal);
        var fit = await Program.Run(["fit-check", path], Data);
        Assert.Contains("Check fit of 1 (plate)", fit, StringComparison.Ordinal);
        Assert.Contains(Code, fit, StringComparison.Ordinal);

        // Where the end is the last node, check says the graph's result, as it always did, and nothing more.
        var plain = await Made("plain", Plate);
        var said = await Program.Run(["check", plain], Data);
        Assert.Contains("The graph's result (1) is", said, StringComparison.Ordinal);
        Assert.DoesNotContain(Code, said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_plane_or_a_node_switched_off_last_leaves_the_part_before_it_the_model()
    {
        // A plane, construction for what comes next: passed over, said.
        var datum = await Made("datum", Plate, Datum);
        var said = await Program.Run(["export", datum, "stl", "--out", File("datum.stl")], Data);
        Assert.Contains("Wrote node 1's result", said, StringComparison.Ordinal);
        Assert.Contains($"node 2 (datum), after it, gives no part, so isn't part of the model. {Code}", said, StringComparison.Ordinal);

        // A part switched off with nothing to hand on: stepped over, as the graph's result always did; only the suppress said.
        var off = await Made("off", Plate, Spare);
        await Program.Run(["suppress", off, "spare", "on"], Data);
        var written = await Program.Run(["export", off, "stl", "--out", File("off.stl")], Data);
        Assert.Contains("Wrote node 1's result", written, StringComparison.Ordinal);
        Assert.DoesNotContain(Code, written, StringComparison.Ordinal);
        Assert.Contains("(swarf.suppressed)", written, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Of_several_top_level_parts_the_last_is_the_model_and_a_node_named_is_taken_as_before()
    {
        var path = await Made("two", Plate, Spare);
        var said = await Program.Run(["export", path, "3mf", "--out", File("two.3mf")], Data);
        Assert.Contains("Wrote node 2's result", said, StringComparison.Ordinal);
        Assert.DoesNotContain(Code, said, StringComparison.Ordinal);

        // With a sketch after them: the last part, said; the first, named, is taken without a word of the end.
        var more = await Made("more", Plate, Spare, Next);
        var tools = new AssistantTools(new FileWorkspace(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(more, Token))));
        var taken = await tools.Export("3mf", File("more.3mf"), cancellationToken: Token);
        Assert.Contains("Wrote node 2's result", taken, StringComparison.Ordinal);
        Assert.Contains($"Took node 2 (spare), the model's end", taken, StringComparison.Ordinal);
        var named = await tools.Export("3mf", File("first.3mf"), node: "plate", cancellationToken: Token);
        Assert.Contains("Wrote node 1's result", named, StringComparison.Ordinal);
        Assert.DoesNotContain(Code, named, StringComparison.Ordinal);
    }

    // A closed tetrahedron, 10 mm along each axis, as a binary STL file.
    private string Tetrahedron(string name)
    {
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

        var path = File(name);
        System.IO.File.WriteAllBytes(path, data);
        return path;
    }

    [Fact]
    public async Task An_imported_mesh_is_a_part_of_the_model_a_mesh_last_written_and_a_sketch_after_it_said()
    {
        // The owner's ruling of 6 December 2026: an imported mesh counts as a part, as the view shows it.
        var path = await Made("mesh", Plate);
        await Program.Run(["import", path, Tetrahedron("tet.stl"), "--name", "tet"], Data);
        var last = await Program.Run(["export", path, "stl", "--out", File("last.stl")], Data);
        Assert.Contains("Wrote node 2's result", last, StringComparison.Ordinal);
        Assert.DoesNotContain(Code, last, StringComparison.Ordinal);

        // A sketch after it: the mesh, said; never "needs a solid".
        await Program.Run(["add", path, .. Next], Data);
        var said = await Program.Run(["export", path, "stl", "--out", File("tet.stl.out.stl")], Data);
        Assert.Contains("Wrote node 2's result", said, StringComparison.Ordinal);
        Assert.Contains($"NOTE Took node 2 (tet), the model's end, as the view shows it: node 3 (next), after it, gives no part, so isn't part of the model. {Code}", said, StringComparison.Ordinal);
        var tool = await new AssistantTools(new FileWorkspace(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(path, Token)))).Export("stl", File("tool.stl"), cancellationToken: Token);
        Assert.Equal(said.Replace(File("tet.stl.out.stl"), File("tool.stl"), StringComparison.Ordinal), tool);
        Assert.Equal((await AppExport(path, Core.Export.ShapeFormat.Stl)).Data, await System.IO.File.ReadAllBytesAsync(File("tool.stl"), Token));
    }

    [Fact]
    public async Task A_graph_of_sketches_alone_is_exported_as_its_last_node_as_before()
    {
        var path = await Made("sketches", ["Rectangle", "--name", "a"], Next);
        var step = await Program.Run(["export", path, "step", "--out", File("sketches.step")], Data);
        Assert.Contains("Wrote node 2's result", step, StringComparison.Ordinal);
        Assert.DoesNotContain(Code, step, StringComparison.Ordinal);
        var refused = await Assert.ThrowsAsync<AssistException>(() => Program.Run(["export", path, "stl", "--out", File("sketches.stl")], Data));
        Assert.Contains("(swarf.export-not-a-solid)", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_tool_says_a_body_the_maker_hid_on_the_end_though_the_view_shows_the_sketch_after_it()
    {
        // Review 1's finding 5: the hidden bodies are of the node written (Exports.Hidden), not of what the view shows.
        var path = await Made("hid", Plate, Next);
        var workspace = new FileWorkspace(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(path, Token)));
        await workspace.Settle(Token);
        var s = workspace.State;
        var plate = s.Graph.Nodes.Single(n => n.Name == "plate").Id;
        var body = Assert.Single(Bodies.Of(s with { Selected = plate }, Shown.For(s with { Selected = plate })).Bodies);
        workspace.Apply(st => Bodies.Show(st with { Selected = plate }, body, shown: false) with { Selected = null });
        var said = await new AssistantTools(workspace).Export("stl", File("hid.stl"), cancellationToken: Token);
        Assert.Contains("the body the maker has hidden in Swarf's view included (plate)", said, StringComparison.Ordinal);
    }
}
