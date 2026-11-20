using Kerf.Swarf.Cli;
using Kerf.Swarf.Core.Files;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>The <c>swarf</c> command line on real files: a graph built command by command, saved after each, and the
/// mistakes that change nothing.</summary>
public sealed class CommandLineTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("swarf-cli-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string File(string name) => Path.Combine(_folder, name);

    [Fact]
    public async Task A_graph_is_built_command_by_command_and_opens_in_Swarf()
    {
        var graph = File("plate.swarf");
        Assert.StartsWith("Made an empty graph", await Program.Run(["new", graph]));
        await Program.Run(["add", graph, "Box", "length=80 mm", "width=50", "height=8", "--name", "plate"]);
        await Program.Run(["add", graph, "op.fillet", "edges=edges(.ParallelTo(Axis.Z))", "radius=6"]);
        await Program.Run(["add", graph, "Cylinder", "radius=7", "height=60", "--name", "bore"]);
        var cut = await Program.Run(["add", graph, "Cut", "target=@2", "tool=@bore"]);
        Assert.Contains("No errors or warnings", cut);

        // The file is an ordinary graph, its nodes marked as the assistant's.
        var read = GraphFile.Read(await System.IO.File.ReadAllBytesAsync(graph, TestContext.Current.CancellationToken));
        Assert.Equal(4, read.Nodes.Count);
        Assert.All(read.Nodes, r => Assert.True(r.ByAssistant));

        var picture = File("plate.png");
        await Program.Run(["render", graph, "--view", "top", "--size", "200x150", "--out", picture]);
        Assert.True(new FileInfo(picture).Length > 1000);
        await Program.Run(["export", graph, "step", "--out", File("plate.step")]);
        Assert.StartsWith("ISO-10303-21;", await System.IO.File.ReadAllTextAsync(File("plate.step"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Delete_and_duplicate_say_what_they_change_and_a_file_with_a_byte_order_mark_opens()
    {
        // D2 of docs/format-4.md (F3b), from the command line: a Cut added with nothing given takes the node before as
        // its tool and the plate as its target; duplicating and deleting it say what they change; and the file is
        // written without a byte-order mark even when it was opened with one (some Windows editors write one).
        var graph = File("plate.swarf");
        await Program.Run(["new", graph]);
        await Program.Run(["add", graph, "Box", "length=40 mm", "width=30 mm", "height=10 mm", "--name", "plate"]);
        await Program.Run(["add", graph, "Cylinder", "radius=3 mm", "height=20 mm", "--name", "pin"]);
        var bytes = await System.IO.File.ReadAllBytesAsync(graph, TestContext.Current.CancellationToken);
        await System.IO.File.WriteAllBytesAsync(graph, [0xEF, 0xBB, 0xBF, .. bytes], TestContext.Current.CancellationToken);

        var cut = await Program.Run(["add", graph, "Cut", "--name", "bored"]);
        Assert.Contains("Added 3 bored [yours, not yet looked over]: Cut: target plate, tool pin", cut);
        Assert.Equal((byte)'{', (await System.IO.File.ReadAllBytesAsync(graph, TestContext.Current.CancellationToken))[0]);
        await Program.Run(["add", graph, "op.fillet", "radius=1 mm", "--name", "rounded"]);

        var copy = await Program.Run(["duplicate", graph, "bored"]);
        Assert.Contains("Duplicated, as 4 bored2", copy);
        Assert.Contains("Nothing uses 4 (bored2).", copy);

        var deleted = await Program.Run(["delete", graph, "bored"]);
        Assert.Contains("Now using something different (2 inputs), in place of bored: 4 (rounded)'s shape is plate", deleted);
        var read = GraphFile.Read(await System.IO.File.ReadAllBytesAsync(graph, TestContext.Current.CancellationToken));
        Assert.Equal(["plate", "pin", "bored2", "rounded"], read.Nodes.Select(n => n.Name));
        Assert.Contains("swarf duplicate FILE NODE", Program.Usage);
    }

    [Fact]
    public async Task A_mistake_leaves_the_file_as_it_was()
    {
        var graph = File("box.swarf");
        await Program.Run(["new", graph]);
        await Program.Run(["add", graph, "Box"]);
        var before = await System.IO.File.ReadAllTextAsync(graph, TestContext.Current.CancellationToken);

        var e = await Assert.ThrowsAsync<AssistException>(() => Program.Run(["set", graph, "1", "length=long"]));
        Assert.Contains("a length", e.Message);
        Assert.Equal(before, await System.IO.File.ReadAllTextAsync(graph, TestContext.Current.CancellationToken));

        await Assert.ThrowsAsync<UsageException>(() => Program.Run(["add", graph, "Box", "length"]));
        await Assert.ThrowsAsync<UsageException>(() => Program.Run(["new", graph])); // won't overwrite
        await Assert.ThrowsAsync<FileNotFoundException>(() => Program.Run(["show", File("missing.swarf")]));
        Assert.Contains("swarf show FILE", await Program.Run([]));
    }

    [Fact]
    public async Task The_operations_are_listed_and_searched()
    {
        var all = await Program.Run(["ops"]);
        Assert.Contains("part.box (Box)", all);
        Assert.Contains("sketch.regions (Regions)", all, StringComparison.Ordinal);
        var fillet = await Program.Run(["ops", "fillet"]);
        Assert.Contains("op.fillet", fillet);
        Assert.DoesNotContain("part.box", fillet);
    }
}
