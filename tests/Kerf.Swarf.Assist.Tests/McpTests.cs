using System.IO.Pipes;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>The MCP server (C21): Swarf's host on a real pipe, working on a live graph; and <c>swarf mcp</c> as a separate
/// process, relaying to the host or, with no Swarf running, serving files itself.</summary>
public sealed class McpTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("swarf-mcp-").FullName;
    private readonly string _pipe = $"swarf-test-{Guid.NewGuid():N}";

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string TextOf(CallToolResult result) => string.Concat(result.Content.OfType<TextContentBlock>().Select(t => t.Text));

    private async Task<McpClient> ConnectToHost()
    {
        var pipe = new NamedPipeClientStream(".", _pipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.ConnectAsync(5000, Token);
        return await McpClient.CreateAsync(new StreamClientTransport(pipe, pipe), cancellationToken: Token);
    }

    // `swarf mcp` as Claude Desktop starts it: a process speaking MCP on its standard input and output.
    private async Task<McpClient> StartSwarfMcp() =>
        await McpClient.CreateAsync(new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "swarf",
            Command = "dotnet",
            Arguments = [Path.Combine(AppContext.BaseDirectory, "swarf.dll"), "mcp"],
            // Its data folder this test's own, named as a maker would name it: never the maker's own preferences.
            EnvironmentVariables = new Dictionary<string, string?> { ["SWARF_ASSIST_PIPE"] = _pipe, [State.DataFolder.Variable] = Path.Combine(_folder, "data") },
        }), cancellationToken: Token);

    [Fact]
    public async Task An_assistant_on_the_pipe_edits_the_open_graph_live()
    {
        var live = new FileWorkspace(Graph.Empty);
        await using var host = new AssistHost(() => live, _pipe);
        host.Start();
        await using var client = await ConnectToHost();

        var tools = (await client.ListToolsAsync(cancellationToken: Token)).Select(t => t.Name).ToList();
        Assert.Contains("add", tools);
        Assert.Contains("picture", tools);
        Assert.Contains("selection", tools);
        Assert.Contains("sketch_dimension", tools);

        var added = await client.CallToolAsync("add", new Dictionary<string, object?>
        {
            ["operation"] = "Box", ["arguments"] = new Dictionary<string, string> { ["length"] = "40 mm" }, ["name"] = "plate",
        }, cancellationToken: Token);
        Assert.True(added.IsError is null or false, TextOf(added));
        Assert.Contains("Added 1 plate", TextOf(added));
        Assert.True(live.State.Graph.Nodes[0].ByAssistant); // the open graph changed, marked as the assistant's
        Assert.Equal(4000, Assert.IsType<PartValue>(live.ResultOf(live.State.Graph.Nodes[0].Id)).Part.Volume, 6);

        var picture = await client.CallToolAsync("picture", new Dictionary<string, object?>(), cancellationToken: Token);
        var image = Assert.IsType<ImageContentBlock>(Assert.Single(picture.Content));
        Assert.Equal("image/png", image.MimeType);

        var wrong = await client.CallToolAsync("set", new Dictionary<string, object?>
        {
            ["node"] = "plate", ["arguments"] = new Dictionary<string, string> { ["length"] = "long" },
        }, cancellationToken: Token);
        Assert.True(wrong.IsError is true);
        Assert.Contains("a length", TextOf(wrong));
        Assert.Equal(1, host.Connected);
    }

    [Fact]
    public async Task Sketch_remove_on_the_pipe_leaves_what_used_the_entity_missing_and_says_so()
    {
        // C7, D2: as a delete in sketch mode leaves it; an assistant can't be asked first, so the reply says it.
        var live = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(live);
        await tools.Add("sketch.drawn", new Dictionary<string, string> { ["drawing"] = "line top (0, 8) (50, 8)\nline bottom (0, 0) (50, 0)" }, name: "outline", cancellationToken: Token);
        await tools.Add("value.number", new Dictionary<string, string> { ["value"] = "@outline.top.length" }, name: "span", cancellationToken: Token);
        await using var host = new AssistHost(() => live, _pipe);
        host.Start();
        await using var client = await ConnectToHost();

        var reply = await client.CallToolAsync("sketch_remove", new Dictionary<string, object?> { ["node"] = "outline", ["id"] = "top" }, cancellationToken: Token);
        Assert.True(reply.IsError is null or false, TextOf(reply));
        Assert.Contains("Left missing (1 input): 2 (span)'s value was outline.top.length.", TextOf(reply), StringComparison.Ordinal);
        Assert.IsType<Missing>(live.State.Graph.Nodes[1].Arguments["value"]);
    }

    [Fact]
    public async Task The_import_tools_words_tell_an_assistant_never_to_guess_an_STLs_units()
    {
        // A guessed unit looks exactly like the maker's answer, with no warning: the tool says to ask, as swarf mcp lists it.
        await using var client = await StartSwarfMcp();
        var import = (await client.ListToolsAsync(cancellationToken: Token)).Single(t => t.Name == "import");
        var units = import.ProtocolTool.InputSchema.GetProperty("properties").GetProperty("units").GetProperty("description").GetString()!;
        foreach (var words in new[] { import.Description, units })
        {
            Assert.True(words.Contains("never guess", StringComparison.Ordinal) || words.Contains("never a guess", StringComparison.Ordinal), words);
            Assert.DoesNotContain("judge", words, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task The_import_tool_takes_units_for_an_STL_and_without_them_says_the_warning()
    {
        var stl = new System.Text.StringBuilder("solid t\n");
        double[][] v = [[0, 0, 0], [1, 0, 0], [0, 1, 0], [0, 0, 1]];
        foreach (var t in new[] { new[] { 0, 2, 1 }, new[] { 0, 1, 3 }, new[] { 0, 3, 2 }, new[] { 1, 2, 3 } })
        {
            stl.Append("facet normal 0 0 0\nouter loop\n");
            foreach (var c in t)
            {
                stl.Append(System.Globalization.CultureInfo.InvariantCulture, $"vertex {v[c][0]} {v[c][1]} {v[c][2]}\n");
            }

            stl.Append("endloop\nendfacet\n");
        }

        var part = Path.Combine(_folder, "tet.stl");
        await File.WriteAllTextAsync(part, stl.Append("endsolid t\n").ToString(), Token);
        var file = Path.Combine(_folder, "part.swarf");
        await using var client = await StartSwarfMcp();
        await client.CallToolAsync("new_graph", new Dictionary<string, object?> { ["file"] = file }, cancellationToken: Token);
        var given = TextOf(await client.CallToolAsync("import", new Dictionary<string, object?> { ["path"] = part, ["units"] = "in", ["file"] = file }, cancellationToken: Token));
        Assert.Contains("25.4 × 25.4 × 25.4 mm", given, StringComparison.Ordinal);
        Assert.DoesNotContain("swarf.mesh-unit-assumed", given, StringComparison.Ordinal);
        var none = TextOf(await client.CallToolAsync("import", new Dictionary<string, object?> { ["path"] = part, ["file"] = file }, cancellationToken: Token));
        Assert.Contains("1 × 1 × 1 mm", none, StringComparison.Ordinal);
        Assert.Contains("Give `units` to be sure. (swarf.mesh-unit-assumed)", none, StringComparison.Ordinal);
        var wrong = await client.CallToolAsync("import", new Dictionary<string, object?> { ["path"] = part, ["units"] = "feet", ["file"] = file }, cancellationToken: Token);
        Assert.True(wrong.IsError is true);
        Assert.Contains("swarf.mesh-unit-unknown", TextOf(wrong), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Swarf_mcp_without_Swarf_running_works_on_files()
    {
        var file = Path.Combine(_folder, "part.swarf");
        await using var client = await StartSwarfMcp();
        Assert.Contains("Made an empty graph", TextOf(await client.CallToolAsync("new_graph", new Dictionary<string, object?> { ["file"] = file }, cancellationToken: Token)));
        var added = await client.CallToolAsync("add", new Dictionary<string, object?> { ["operation"] = "Sphere", ["file"] = file }, cancellationToken: Token);
        Assert.Contains("Added 1", TextOf(added));

        var noFile = await client.CallToolAsync("show", new Dictionary<string, object?>(), cancellationToken: Token);
        Assert.True(noFile.IsError is true);
        Assert.Contains("Swarf isn't open", TextOf(noFile));
    }

    [Fact]
    public async Task A_tool_that_cant_keep_your_own_row_replies_that_it_failed()
    {
        var file = Path.Combine(_folder, "insert.swarf");
        await GraphFiles.Save(file, Graph.Empty, Token);
        File.WriteAllText(Path.Combine(_folder, "not-a-folder"), ""); // where the data folder would be is a file
        await using var host = new AssistHost(() => null, _pipe, dataFolder: Path.Combine(_folder, "not-a-folder", "data"));
        host.Start();
        await using var client = await ConnectToHost();
        Assert.True((await client.CallToolAsync("table", new Dictionary<string, object?> { ["size"] = "M3", ["file"] = file }, cancellationToken: Token)).IsError is null or false);

        var kept = await client.CallToolAsync("table", new Dictionary<string, object?> { ["size"] = "M3", ["mine"] = "keep", ["file"] = file }, cancellationToken: Token);

        Assert.True(kept.IsError is true);
        Assert.Contains("Your own rows weren't changed: Swarf's preferences couldn't be saved", TextOf(kept), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Swarf_mcp_relays_to_a_running_Swarf()
    {
        var live = new FileWorkspace(Graph.Empty);
        await using var host = new AssistHost(() => live, _pipe);
        host.Start();
        await using var client = await StartSwarfMcp();
        var added = await client.CallToolAsync("add", new Dictionary<string, object?> { ["operation"] = "Cylinder", ["name"] = "peg" }, cancellationToken: Token);
        Assert.True(added.IsError is null or false, TextOf(added));
        Assert.Contains("Added 1 peg", TextOf(added), StringComparison.Ordinal);
        Assert.Equal("peg", Assert.Single(live.State.Graph.Nodes).Name);
    }

    [Fact]
    public async Task Swarf_mcp_finds_a_Swarf_opened_after_it_and_still_works_on_files()
    {
        var file = Path.Combine(_folder, "part.swarf");
        // It has hung a few times in hundreds of runs (24 December 2026), never saying where: so each step has a limit, and says which it was.
        await using var client = await Step(StartSwarfMcp(), "starting swarf mcp");
        var before = await Step(client.CallToolAsync("show", new Dictionary<string, object?>(), cancellationToken: Token).AsTask(), "show, with no Swarf open");
        Assert.True(before.IsError is true);
        Assert.Contains("Swarf isn't open", TextOf(before), StringComparison.Ordinal);
        await Step(client.CallToolAsync("new_graph", new Dictionary<string, object?> { ["file"] = file }, cancellationToken: Token).AsTask(), "new_graph");

        // The open graph as the app has it: a store changed on one UI thread alone, so that calls at once are safe.
        using var ui = new UiThread();
        var live = new StoreWorkspace(new State.AppStore(ui.Post), ui.Invoke);
        await using var host = new AssistHost(() => live, _pipe);
        host.Start();
        // Several at once, as an assistant may send them: each lands once, over one connection.
        var added = await Step(Task.WhenAll(Enumerable.Range(1, 3).Select(i => client.CallToolAsync("add", new Dictionary<string, object?>
        {
            ["operation"] = "Cylinder", ["name"] = $"peg{i}", ["file"] = null,
        }, cancellationToken: Token).AsTask())), "three adds at once");
        Assert.All(added, a => Assert.True(a.IsError is null or false, TextOf(a)));
        Assert.Equal(["peg1", "peg2", "peg3"], live.State.Graph.Nodes.Select(n => n.Name).Order());
        Assert.Equal(1, host.Connected);
        Assert.Contains("No node is selected", TextOf(await Step(client.CallToolAsync("selection", new Dictionary<string, object?>(), cancellationToken: Token).AsTask(), "selection")), StringComparison.Ordinal);
        Assert.IsType<ImageContentBlock>((await Step(client.CallToolAsync("picture", new Dictionary<string, object?>(), cancellationToken: Token).AsTask(), "picture")).Content[0]);

        // A call that names a file is the file's, never the open graph's.
        var filed = await Step(client.CallToolAsync("add", new Dictionary<string, object?> { ["operation"] = "Sphere", ["file"] = file }, cancellationToken: Token).AsTask(), "add, to a file");
        Assert.Contains("Added 1", TextOf(filed), StringComparison.Ordinal);
        Assert.Equal(3, live.State.Graph.Nodes.Count);
        Assert.Single((await GraphFiles.Load(file, Token)).Nodes);
        await Step(host.DisposeAsync().AsTask(), "closing Swarf's door");
        await Step(client.DisposeAsync().AsTask(), "ending swarf mcp");
    }

    private static async Task<T> Step<T>(Task<T> task, string what)
    {
        await Step((Task)task, what);
        return await task;
    }

    private static async Task Step(Task task, string what)
    {
        var limit = TimeSpan.FromSeconds(90) * Machine.Slower;
        Assert.True(await Task.WhenAny(task, Task.Delay(limit, Token)) == task, $"stuck at: {what} (over {limit.TotalSeconds} s)");
        await task;
    }

    [Fact]
    public async Task Calls_waiting_at_once_share_one_look()
    {
        // A Swarf that lets an assistant in and never says hello. Each call looked in turn, so the fourth waited four times as long.
        var let = 0;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var held = new List<NamedPipeServerStream>();
        var silent = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                var pipe = new NamedPipeServerStream(_pipe, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
                                                     PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                held.Add(pipe);
                await pipe.WaitForConnectionAsync(stop.Token);
                Interlocked.Increment(ref let);
            }
        }, Token);
        await using var later = new LaterSwarf(_pipe, look: TimeSpan.FromSeconds(30) * Machine.Slower, answer: TimeSpan.FromSeconds(3) * Machine.Slower);
        var (there, back) = (new System.IO.Pipelines.Pipe(), new System.IO.Pipelines.Pipe());
        await using var server = McpServer.Create(new StreamServerTransport(there.Reader.AsStream(), back.Writer.AsStream(), "swarf"), later.Join(McpTools.Options(() => null, _folder)));
        var running = server.RunAsync(stop.Token);
        await using (var client = await McpClient.CreateAsync(new StreamClientTransport(there.Writer.AsStream(), back.Reader.AsStream()), cancellationToken: Token))
        {
            Task<CallToolResult> Show(CancellationToken token) => client.CallToolAsync("show", new Dictionary<string, object?>(), cancellationToken: token).AsTask();
            using var given = CancellationTokenSource.CreateLinkedTokenSource(Token);
            var first = Show(given.Token); // the one that began the look, given up on: the rest still have its answer
            while (Volatile.Read(ref let) == 0)
            {
                await Task.Delay(10, Token);
            }

            var rest = Enumerable.Range(0, 4).Select(_ => Show(Token)).ToList();
            await given.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
            Assert.All(await Task.WhenAll(rest), r => Assert.Contains("didn't answer, so nothing was done", TextOf(r), StringComparison.Ordinal));
            Assert.Equal(1, let);

            // And a call after it looks afresh.
            Assert.Contains("didn't answer, so nothing was done", TextOf(await Show(Token)), StringComparison.Ordinal);
            Assert.Equal(2, let);
        }

        await stop.CancelAsync();
        await ((Task)Task.WhenAll(silent, running)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        held.ForEach(p => p.Dispose());
    }

    [Fact]
    public async Task A_maker_who_disconnects_a_late_assistant_isnt_connected_to_again()
    {
        var live = new FileWorkspace(Graph.Empty);
        await using var client = await StartSwarfMcp();
        await client.CallToolAsync("show", new Dictionary<string, object?>(), cancellationToken: Token);
        await using var host = new AssistHost(() => live, _pipe);
        host.Start();
        Assert.True((await client.CallToolAsync("show", new Dictionary<string, object?>(), cancellationToken: Token)).IsError is null or false);

        host.DisconnectAll();
        var after = await client.CallToolAsync("add", new Dictionary<string, object?> { ["operation"] = "Box" }, cancellationToken: Token);

        Assert.True(after.IsError is true);
        Assert.Contains("the maker disconnected you", TextOf(after), StringComparison.Ordinal);
        Assert.Contains("reconnect the swarf server", TextOf(after), StringComparison.Ordinal);
        Assert.Empty(live.State.Graph.Nodes);
        Assert.Equal(0, host.Connected);
    }

    [Fact]
    public async Task A_call_cut_off_part_way_says_it_may_have_been_carried_out_and_is_sent_once()
    {
        var asked = 0;
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var hold = new ManualResetEventSlim();
        await using var client = await StartSwarfMcp();
        await client.CallToolAsync("show", new Dictionary<string, object?>(), cancellationToken: Token);
        await using var host = new AssistHost(() =>
        {
            Interlocked.Increment(ref asked);
            reached.TrySetResult();
            hold.Wait(Token);
            return new FileWorkspace(Graph.Empty);
        }, _pipe);
        host.Start();
        try
        {
            var call = client.CallToolAsync("add", new Dictionary<string, object?> { ["operation"] = "Box" }, cancellationToken: Token).AsTask();
            await reached.Task.WaitAsync(TimeSpan.FromSeconds(60) * Machine.Slower, Token);
            host.DisconnectAll();
            var reply = await call.WaitAsync(TimeSpan.FromSeconds(60) * Machine.Slower, Token);
            Assert.True(reply.IsError is true);
            Assert.Contains("may or may not have been carried out", TextOf(reply), StringComparison.Ordinal);
            await client.CallToolAsync("add", new Dictionary<string, object?> { ["operation"] = "Box" }, cancellationToken: Token);
            Assert.Equal(1, asked);
        }
        finally
        {
            hold.Set();
        }
    }
}

/// <summary>A thread that does what it's given in turn, as the app's UI thread does.</summary>
internal sealed class UiThread : IDisposable
{
    private readonly System.Collections.Concurrent.BlockingCollection<Action> _work = [];

    public UiThread() => new Thread(() =>
    {
        foreach (var action in _work.GetConsumingEnumerable())
        {
            action();
        }
    }) { IsBackground = true }.Start();

    /// <summary>Has it done later. Nothing is, once the thread is finished with.</summary>
    public void Post(Action action)
    {
        try
        {
            _work.Add(action);
        }
        catch (InvalidOperationException)
        {
        }
    }

    /// <summary>Has it done, and waits: what it throws is thrown here.</summary>
    public void Invoke(Action action)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _work.Add(() =>
        {
            try
            {
                action();
                done.SetResult();
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
        });
        done.Task.GetAwaiter().GetResult();
    }

    public void Dispose() => _work.CompleteAdding();
}

/// <summary>Setting up Claude's apps (C21): Swarf added to Claude Desktop's settings, everything else kept.</summary>
public sealed class ClaudeSetupTests
{
    [Fact]
    public void Swarf_is_added_to_Claude_Desktops_settings_keeping_the_rest()
    {
        const string existing = """{ "mcpServers": { "other": { "command": "other.exe" } }, "theme": "dark" }""";
        var json = System.Text.Json.Nodes.JsonNode.Parse(ClaudeSetup.WithSwarf(existing, @"C:\Swarf\cli\swarf.exe", ["mcp"]))!;
        Assert.Equal("other.exe", (string?)json["mcpServers"]!["other"]!["command"]);
        Assert.Equal("dark", (string?)json["theme"]);
        Assert.Equal(@"C:\Swarf\cli\swarf.exe", (string?)json["mcpServers"]!["swarf"]!["command"]);
        Assert.Equal("mcp", (string?)json["mcpServers"]!["swarf"]!["args"]![0]);

        var fresh = System.Text.Json.Nodes.JsonNode.Parse(ClaudeSetup.WithSwarf(null, "swarf", ["mcp"]))!;
        Assert.NotNull(fresh["mcpServers"]!["swarf"]);
        Assert.Throws<AssistException>(() => ClaudeSetup.WithSwarf("{ not json", "swarf", ["mcp"]));
        Assert.Throws<AssistException>(() => ClaudeSetup.WithSwarf("[1, 2]", "swarf", ["mcp"]));
    }

    [Fact]
    public async Task Swarf_is_removed_from_Claude_Desktops_settings_keeping_the_rest_and_the_first_copy()
    {
        var token = TestContext.Current.CancellationToken;
        var folder = Directory.CreateTempSubdirectory("swarf-desktop-").FullName;
        try
        {
            var path = Path.Combine(folder, "claude_desktop_config.json");
            const string original = """{ "mcpServers": { "other": { "command": "other.exe" } }, "theme": "dark" }""";
            await File.WriteAllTextAsync(path, original, token);

            await ClaudeSetup.AddToClaudeDesktop(path, "swarf", ["mcp"]);
            await ClaudeSetup.AddToClaudeDesktop(path, "swarf2", ["mcp"]); // again, moved: the copy stays the original
            Assert.Equal(original, await File.ReadAllTextAsync(path + ".before-swarf", token));
            Assert.True(ClaudeSetup.HasSwarf(await File.ReadAllTextAsync(path, token)));

            Assert.StartsWith("Removed Swarf", await ClaudeSetup.RemoveFromClaudeDesktop(path));
            var json = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(path, token))!;
            Assert.Null(json["mcpServers"]!["swarf"]);
            Assert.Equal("other.exe", (string?)json["mcpServers"]!["other"]!["command"]);
            Assert.Equal("dark", (string?)json["theme"]);
            Assert.Contains("nothing to remove", await ClaudeSetup.RemoveFromClaudeDesktop(path));

            // Swarf the only server: mcpServers goes with it.
            Assert.Equal("{}", ClaudeSetup.WithoutSwarf(ClaudeSetup.WithSwarf(null, "swarf", ["mcp"])));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void The_command_is_found_in_the_cli_folder_and_its_absence_said()
    {
        var folder = Directory.CreateTempSubdirectory("swarf-setup-").FullName;
        try
        {
            Assert.Throws<AssistException>(() => ClaudeSetup.McpCommand(folder));
            Directory.CreateDirectory(Path.Combine(folder, "cli"));
            File.WriteAllText(Path.Combine(folder, "cli", "swarf.dll"), "");
            var (command, arguments) = ClaudeSetup.McpCommand(folder);
            Assert.Equal("dotnet", command);
            Assert.Equal([Path.Combine(folder, "cli", "swarf.dll"), "mcp"], arguments);
            var program = Path.Combine(folder, "cli", OperatingSystem.IsWindows() ? "swarf.exe" : "swarf");
            File.WriteAllText(program, "");
            Assert.Equal(program, ClaudeSetup.McpCommand(folder).Command);
            Assert.Equal("claude mcp add swarf -- swarf mcp", ClaudeSetup.ClaudeCodeCommand("swarf", ["mcp"]));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
