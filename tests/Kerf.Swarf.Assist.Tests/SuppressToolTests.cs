using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// The assistants' suppress (D2 of docs/format-4.md, "Suppress"): the tool switches a node off and back on; show,
/// describe and check say truthfully what is suppressed and what is off with it, never as an error; a sketch's own
/// line is refused, saying why.
/// </summary>
public sealed class SuppressToolTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Args(params (string Name, string Text)[] args) => args.ToDictionary(a => a.Name, a => a.Text);

    [Fact]
    public async Task Suppress_says_what_is_off_with_it_and_show_and_check_say_so_truthfully()
    {
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("Box", Args(("length", "40 mm"), ("width", "30 mm"), ("height", "10 mm")), name: "plate", cancellationToken: Token);
        await tools.Add("part.cylinder", Args(("diameter", "6 mm"), ("height", "20 mm")), name: "pin", cancellationToken: Token);
        await tools.Add("op.cut", Args(("target", "@plate"), ("tool", "@pin")), name: "drilled", cancellationToken: Token);

        var reply = await tools.Suppress("pin", true, Token);
        Assert.StartsWith("Suppressed, and 1 node is off with it (3):", reply, StringComparison.Ordinal);
        Assert.True(w.State.Graph.Nodes[1].Suppressed);
        Assert.Contains("[suppressed]", await tools.Show(Token), StringComparison.Ordinal);
        Assert.Contains("[off with pin]", await tools.Show(Token), StringComparison.Ordinal);
        Assert.Contains("Result: off, handing on ", await tools.Describe("drilled", Token), StringComparison.Ordinal);
        var check = await tools.Check(Token);
        Assert.Contains("No errors or warnings.", check, StringComparison.Ordinal);
        Assert.Contains("SUPPRESSED 2 (pin); 1 node is off with it: 3.", check, StringComparison.Ordinal);
        Assert.IsType<OffValue>(w.ResultOf(w.State.Graph.Nodes[2].Id));

        var on = await tools.Suppress("pin", false, Token);
        Assert.StartsWith("Switched back on:", on, StringComparison.Ordinal);
        Assert.DoesNotContain("SUPPRESSED", await tools.Check(Token), StringComparison.Ordinal);
        Assert.IsType<PartValue>(w.ResultOf(w.State.Graph.Nodes[2].Id));
    }

    [Fact]
    public async Task A_sketchs_own_line_is_refused_saying_why()
    {
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await tools.Add("sketch.drawn", name: "outline", cancellationToken: Token);
        await tools.SketchAdd("outline", "line edge (0, 0) (10, 0)", Token);
        var refused = await Assert.ThrowsAsync<AssistException>(() => tools.Suppress("1.nodes.1", true, Token));
        Assert.Contains("suppress the sketch", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_tools_export_and_the_command_lines_say_what_is_suppressed()
    {
        var folder = Directory.CreateTempSubdirectory("swarf-suppress-").FullName;
        try
        {
            var w = new FileWorkspace(Graph.Empty);
            var tools = new AssistantTools(w);
            await tools.Add("Box", Args(("length", "40 mm"), ("width", "30 mm"), ("height", "10 mm")), name: "plate", cancellationToken: Token);
            await tools.Add("op.fillet", Args(("edges", "edges(above: .GroupBy(Axis.Z).Last())"), ("radius", "1 mm")), name: "round", cancellationToken: Token);
            await tools.Suppress("round", true, Token);
            foreach (var format in new[] { "stl", "3mf", "step" })
            {
                var said = await tools.Export(format, Path.Combine(folder, $"plate.{format}"), cancellationToken: Token);
                Assert.Contains(HandingOn.SuppressedCode, said, StringComparison.Ordinal);
            }

            // The command line, on the file: a mesh and the C#.
            var file = Path.Combine(folder, "plate.swarf");
            await File.WriteAllTextAsync(file, Core.Files.GraphFile.Write(w.State.Graph), Token);
            var stl = await Kerf.Swarf.Cli.Program.Run(["export", file, "stl", "--out", Path.Combine(folder, "cli.stl")], Path.Combine(folder, "data"));
            Assert.Contains(HandingOn.SuppressedCode, stl, StringComparison.Ordinal);
            var cs = await Kerf.Swarf.Cli.Program.Run(["export", file, "csharp", "--out", Path.Combine(folder, "Plate.cs")], Path.Combine(folder, "data"));
            Assert.Contains(HandingOn.SuppressedCode, cs, StringComparison.Ordinal);
            Assert.Contains("suppressed in Swarf", await File.ReadAllTextAsync(Path.Combine(folder, "Plate.cs"), Token), StringComparison.Ordinal);
            var unknown = await Assert.ThrowsAnyAsync<Exception>(() => Kerf.Swarf.Cli.Program.Run(["suppress", file, "round", "maybe"], Path.Combine(folder, "data")));
            Assert.Contains("Say on or off, not \"maybe\"", unknown.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
