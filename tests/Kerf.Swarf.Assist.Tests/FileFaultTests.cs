using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// A fault in Swarf's own code while a tool works on a file (the command line, and <c>swarf mcp</c> without the app; C21,
/// C23). Nobody watches that store but the tool: every fault it raises is the tool's reply, saying the file wasn't
/// written, and the maker's file is left byte for byte as it was. Each test makes one workspace that isn't strict, as the
/// command line's is, leaving every other test's strict; every throw here is a seam (made to throw), not a bug.
/// </summary>
public sealed class FileFaultTests : IDisposable
{
    private const string Seam = "a seam made to throw";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "swarf-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    // A file holding one box, as a maker would have saved it; and its bytes.
    private async Task<(string Path, byte[] Bytes)> AFile()
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, "part.swarf");
        var w = new FileWorkspace(Graph.Empty);
        await new AssistantTools(w).Add("Box", name: "plate", cancellationToken: Token);
        await GraphFiles.Save(path, w.State.Graph, Token);
        return (path, await File.ReadAllBytesAsync(path, Token));
    }

    // An edit, as the command line's `add` and the MCP tool make it.
    private static Func<FileWorkspace, Task<string>> AnotherBox => w => new AssistantTools(w).Add("Box", cancellationToken: Token);

    private static FileWorkspace NotStrict(Graph graph, string name, Func<AppState, AppState>? open = null) =>
        new(graph, name, null, null, strict: false, open);

    private static async Task<SwarfFaultException> Faulted(string path, Func<Graph, string, FileWorkspace> open)
    {
        var thrown = await Assert.ThrowsAsync<SwarfFaultException>(() => GraphFiles.Work(path, AnotherBox, open, Token));
        // What is so of the file, whatever the fault left in memory: it wasn't written.
        Assert.Equal(Path.GetFullPath(path), thrown.File);
        Assert.Contains($"so nothing was saved: {Path.GetFullPath(path)} was not written, and is exactly as it was before this call.", thrown.Message, StringComparison.Ordinal);
        Assert.Contains("a fault in Swarf itself, not in the request", thrown.Message, StringComparison.Ordinal);
        Assert.Contains($"{typeof(InvalidOperationException).FullName}: {Seam}", thrown.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("the change was made", thrown.Message, StringComparison.Ordinal);
        return thrown;
    }

    [Fact]
    public async Task A_graph_whose_opening_faults_is_never_an_empty_one_saved_over_the_file()
    {
        var (path, bytes) = await AFile();

        // Before, the workspace held the empty state, the edit added its node to it, and the file became that one node.
        await Faulted(path, (graph, name) => NotStrict(graph, name, open: _ => throw new InvalidOperationException(Seam)));

        Assert.Equal(bytes, await File.ReadAllBytesAsync(path, Token));
    }

    [Fact]
    public async Task A_fault_in_the_work_settling_pumps_is_the_reply_and_nothing_is_saved()
    {
        var (path, bytes) = await AFile();

        // Results arriving for the edited graph (two nodes, the graph itself unchanged by them) meet a fault.
        var thrown = await Faulted(path, (graph, name) =>
        {
            var w = NotStrict(graph, name);
            w.Store.Changed += (before, after) =>
            {
                if (ReferenceEquals(before.Graph, after.Graph) && after.Graph.Nodes.Count == 2)
                {
                    throw new InvalidOperationException(Seam);
                }
            };
            return w;
        });

        Assert.Equal(FaultDuring.Results, thrown.Fault.During);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path, Token));
    }

    [Fact]
    public async Task A_fault_just_after_the_change_says_the_file_was_not_written()
    {
        var (path, bytes) = await AFile();

        // The edit is made in memory, and what shows it throws: the store's words would be "the change was made", which
        // of a file is untrue, as nothing reaches it.
        var thrown = await Faulted(path, (graph, name) =>
        {
            var w = NotStrict(graph, name);
            w.Store.Changed += (before, after) =>
            {
                if (!ReferenceEquals(before.Graph, after.Graph) && after.Graph.Nodes.Count == 2)
                {
                    throw new InvalidOperationException(Seam);
                }
            };
            return w;
        });

        Assert.Equal(FaultDuring.AfterChange, thrown.Fault.During);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path, Token));
    }

    [Fact]
    public async Task A_workspace_that_met_a_fault_is_never_saved_and_says_it_again()
    {
        var (path, bytes) = await AFile();
        var w = NotStrict(Read(bytes), "part.swarf");
        var before = w.State.Graph;
        var faulted = Assert.Throws<SwarfFaultException>(() => w.Apply(_ => throw new InvalidOperationException(Seam)));

        // Its state can't be trusted: every later call says the same fault, and saving it is refused.
        Assert.Same(faulted.Fault, Assert.Throws<SwarfFaultException>(() => w.Apply(s => s)).Fault);
        Assert.Same(faulted.Fault, (await Assert.ThrowsAsync<SwarfFaultException>(() => w.Settle(Token))).Fault);
        await Assert.ThrowsAsync<SwarfFaultException>(() => GraphFiles.SaveIfEdited(path, w, before, Token));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path, Token));
    }

    [Fact]
    public void In_the_tests_a_file_workspace_is_strict_and_a_throw_fails_the_test()
    {
        // The tests' workspaces are strict (StrictStore): the command's own exception, not a fault said in its place.
        var w = new FileWorkspace(Graph.Empty);
        Assert.Equal(Seam, Assert.Throws<InvalidOperationException>(() => w.Apply(_ => throw new InvalidOperationException(Seam))).Message);
        Assert.Empty(w.Faults);
    }

    private static Graph Read(byte[] bytes) => Core.Files.GraphFile.Read(bytes);
}
