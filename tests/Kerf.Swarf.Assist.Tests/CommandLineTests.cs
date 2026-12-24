using Kerf.Swarf.Cli;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Operations;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>The <c>swarf</c> command line on real files: a graph built command by command, saved after each, and the
/// mistakes that change nothing.</summary>
public sealed class CommandLineTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("swarf-cli-").FullName;

    // Swarf's data folder for this test alone (its preferences, with the maker's own rows): not made until something
    // writes there, and removed with the rest.
    private string Data => Path.Combine(_folder, "data");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string File(string name) => Path.Combine(_folder, name);

    [Fact]
    public async Task A_graph_is_built_command_by_command_and_opens_in_Swarf()
    {
        var graph = File("plate.swarf");
        Assert.StartsWith("Made an empty graph", await Program.Run(["new", graph], Data));
        await Program.Run(["add", graph, "Box", "length=80 mm", "width=50", "height=8", "--name", "plate"], Data);
        await Program.Run(["add", graph, "op.fillet", "edges=edges(.ParallelTo(Axis.Z))", "radius=6"], Data);
        await Program.Run(["add", graph, "Cylinder", "diameter=14", "height=60", "--name", "bore"], Data);
        var cut = await Program.Run(["add", graph, "Cut", "target=@2", "tool=@bore"], Data);
        Assert.Contains("No errors or warnings", cut);

        // The file is an ordinary graph, its nodes marked as the assistant's.
        var read = GraphFile.Read(await System.IO.File.ReadAllBytesAsync(graph, TestContext.Current.CancellationToken));
        Assert.Equal(4, read.Nodes.Count);
        Assert.All(read.Nodes, r => Assert.True(r.ByAssistant));

        var picture = File("plate.png");
        await Program.Run(["render", graph, "--view", "top", "--size", "200x150", "--out", picture], Data);
        Assert.True(new FileInfo(picture).Length > 1000);
        await Program.Run(["export", graph, "step", "--out", File("plate.step")], Data);
        Assert.StartsWith("ISO-10303-21;", await System.IO.File.ReadAllTextAsync(File("plate.step"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Delete_and_duplicate_say_what_they_change_and_a_file_with_a_byte_order_mark_opens()
    {
        // D2 of docs/format-4.md (F3b), from the command line: a Cut added with nothing given takes the node before as
        // its tool and the plate as its target; duplicating and deleting it say what they change; and the file is
        // written without a byte-order mark even when it was opened with one (some Windows editors write one).
        var graph = File("plate.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["add", graph, "Box", "length=40 mm", "width=30 mm", "height=10 mm", "--name", "plate"], Data);
        await Program.Run(["add", graph, "Cylinder", "diameter=6 mm", "height=20 mm", "--name", "pin"], Data);
        var bytes = await System.IO.File.ReadAllBytesAsync(graph, TestContext.Current.CancellationToken);
        await System.IO.File.WriteAllBytesAsync(graph, [0xEF, 0xBB, 0xBF, .. bytes], TestContext.Current.CancellationToken);

        var cut = await Program.Run(["add", graph, "Cut", "--name", "bored"], Data);
        Assert.Contains("Added 3 bored [yours, not yet looked over]: Cut: target plate, tool pin", cut);
        Assert.Equal((byte)'{', (await System.IO.File.ReadAllBytesAsync(graph, TestContext.Current.CancellationToken))[0]);
        await Program.Run(["add", graph, "op.fillet", "edges=edges(above: .GroupBy(Axis.Z).Last())", "radius=1 mm", "--name", "rounded"], Data);

        var copy = await Program.Run(["duplicate", graph, "bored"], Data);
        Assert.Contains("Duplicated, as 4 bored2", copy);
        Assert.Contains("Nothing uses 4 (bored2).", copy);

        var deleted = await Program.Run(["delete", graph, "bored"], Data);
        Assert.Contains("Now using something different (1 input), in place of bored: 4 (rounded)'s edges is edges(@plate: .GroupBy(Axis.Z).Last())", deleted);
        var read = GraphFile.Read(await System.IO.File.ReadAllBytesAsync(graph, TestContext.Current.CancellationToken));
        Assert.Equal(["plate", "pin", "bored2", "rounded"], read.Nodes.Select(n => n.Name));
        Assert.Contains("swarf duplicate FILE NODE", Program.Usage);
    }

    [Fact]
    public async Task A_selector_is_written_with_what_it_selected_and_a_file_holding_none_is_filled_by_an_edit_and_never_written_by_a_read()
    {
        // D6 of docs/format-4.md: a selector is never stored without what it selected when made, or the word that it
        // holds none; and the graph it is owed by fills that in. A fill is not an edit, so a command that only reads
        // never writes the file it read: it says the file still holds none, and that the next edit saves it filled.
        var graph = File("rounded.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["add", graph, "Box", "length=40 mm", "width=30 mm", "height=10 mm", "--name", "plate"], Data);
        var added = await Program.Run(["add", graph, "op.fillet", "edges=edges(@plate: .ParallelTo(Axis.Z))", "radius=2 mm", "--name", "rounded"], Data);
        Assert.Contains("Fillet: edges(@plate: .ParallelTo(Axis.Z)), 2 mm", added);
        var text = await System.IO.File.ReadAllTextAsync(graph, TestContext.Current.CancellationToken);
        Assert.Contains("\"select\": \"edges\"", text);
        Assert.Contains("\"count\": 4", text);
        Assert.DoesNotContain("unset", text);
        Assert.DoesNotContain("ParallelTo", text); // steps are data in the file; Kerf's spelling is the tools' text only

        // The same file as a hand might write it, with nothing remembered: checking it works it out and says so, and
        // leaves the file byte for byte as it was.
        var start = text.IndexOf("\"expect\": {", StringComparison.Ordinal);
        var end = text.IndexOf("\"radius\"", start, StringComparison.Ordinal);
        var close = text.LastIndexOf('}', text.LastIndexOf('}', end) - 1); // the expectation's own closing brace
        var unset = text[..start] + "\"expect\": \"unset\"" + text[(close + 1)..];
        // The shape it remembered goes with it: one no selector is of is refused, saying so.
        Assert.Contains("shape 1: no selector is of it", Assert.Throws<GraphFileException>(() => GraphFile.Read(unset)).Message);
        var held = System.Text.Json.Nodes.JsonNode.Parse(unset)!.AsObject();
        Assert.True(held.Remove("shapes"));
        unset = held.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        await System.IO.File.WriteAllTextAsync(graph, unset, TestContext.Current.CancellationToken);
        Assert.Null(Assert.IsType<Selector>(GraphFile.Read(unset).Nodes[1].Arguments["edges"]).Expect);
        foreach (var read in new[] { "check", "show" })
        {
            var said = await Program.Run([read, graph], Data);
            Assert.Contains("NOTE 1 selector in this file holds nothing of what it selected when made (\"expect\": \"unset\")", said);
            Assert.Contains("this command only reads, so the file still holds it unset", said);
            Assert.Contains("what it will remember once the file is next edited and saved", said);
            Assert.Equal(unset, await System.IO.File.ReadAllTextAsync(graph, TestContext.Current.CancellationToken));
        }

        Assert.Contains("No errors or warnings", await Program.Run(["check", graph], Data));

        // An edit saves the file, and with it what the selector selects.
        await Program.Run(["set", graph, "rounded", "radius=3 mm"], Data);
        var filled = GraphFile.Read(await System.IO.File.ReadAllBytesAsync(graph, TestContext.Current.CancellationToken));
        Assert.Equal(4, Assert.IsType<Selector>(filled.Nodes[1].Arguments["edges"]).Expect!.Count);
        Assert.DoesNotContain("NOTE", await Program.Run(["check", graph], Data));

        // One that can't be worked out is said to be just that: nothing was "worked out for this reply". Here the
        // fillet is far too large, so a chamfer of its edges has nothing to select of.
        await Program.Run(["set", graph, "rounded", "radius=50 mm"], Data);
        await Program.Run(["add", graph, "op.chamfer", "edges=edges(above: .GroupBy(Axis.Z).Last())", "length=1 mm", "--name", "eased"], Data);
        var failing = await System.IO.File.ReadAllTextAsync(graph, TestContext.Current.CancellationToken);
        Assert.Contains("\"expect\": \"unset\"", failing);
        var checkedFailing = await Program.Run(["check", graph], Data);
        Assert.Contains("NOTE 1 selector in this file holds nothing of what it selected when made, and what it selects can't be worked out as the graph stands", checkedFailing);
        Assert.DoesNotContain("worked out for this reply", checkedFailing);
        Assert.DoesNotContain("is in this reply", checkedFailing);
        Assert.Equal(failing, await System.IO.File.ReadAllTextAsync(graph, TestContext.Current.CancellationToken));
        await Program.Run(["delete", graph, "eased"], Data);
        await Program.Run(["set", graph, "rounded", "radius=3 mm"], Data);

        // Remembering anew has its own command, and says what changed.
        await Program.Run(["set", graph, "plate", "height=200 mm"], Data);
        // The same edges, only taller, don't warn (D6), but they are remembered anew all the same, and that is said.
        Assert.Contains("edges: remembered anew: 4 edges where it remembered the same, a little differently placed.", await Program.Run(["remember", graph, "rounded"], Data));
        Assert.Contains("swarf remember FILE NODE [PARAM]", Program.Usage);

        // A file with a selector that has no "expect" at all is refused, saying so.
        var none = System.Text.RegularExpressions.Regex.Replace(unset, ",\\s*\"expect\": \"unset\"", "");
        Assert.DoesNotContain("expect", none);
        await System.IO.File.WriteAllTextAsync(graph, none, TestContext.Current.CancellationToken);
        var refused = await Assert.ThrowsAsync<GraphFileException>(() => Program.Run(["check", graph], Data));
        Assert.Contains("a selector needs \"expect\"", refused.Message);
    }

    [Fact]
    public async Task What_a_point_took_of_the_places_a_line_meets_a_face_is_remembered_and_remembered_anew()
    {
        var graph = File("met.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["add", graph, "part.cylinder", "diameter=8 mm", "height=30 mm", "--name", "post"], Data);
        await Program.Run(["add", graph, "curve.line", "start=(-20 mm, 0 mm, 15 mm)", "end=(20 mm, 0 mm, 15 mm)", "--name", "through"], Data);
        await Program.Run(["add", graph, "point.meeting", "curve=@through", "face=faces(@post: .Where(GeomType.Cylinder))", "which=first", "--name", "met"], Data);
        Assert.DoesNotContain(BuiltIn.SelectionChanged, await Program.Run(["check", graph], Data));

        // The line now starts inside the post, so it meets it once, on the far side.
        await Program.Run(["set", graph, "through", "start=(0 mm, 0 mm, 15 mm)"], Data);
        Assert.Contains(BuiltIn.SelectionChanged, await Program.Run(["check", graph], Data));
        Assert.Contains("taken: remembered anew: place 1 of 1, at (4, 0, 15) mm, where it remembered place 1 of 2, at (-4, 0, 15) mm.",
            await Program.Run(["remember", graph, "met", "taken"], Data));
        Assert.DoesNotContain(BuiltIn.SelectionChanged, await Program.Run(["check", graph], Data));
        Assert.Contains("taken: nothing to remember anew", await Program.Run(["remember", graph, "met"], Data));
    }

    [Fact]
    public async Task A_mistake_leaves_the_file_as_it_was()
    {
        var graph = File("box.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["add", graph, "Box"], Data);
        var before = await System.IO.File.ReadAllTextAsync(graph, TestContext.Current.CancellationToken);

        var e = await Assert.ThrowsAsync<AssistException>(() => Program.Run(["set", graph, "1", "length=long"], Data));
        Assert.Contains("a length", e.Message);
        Assert.Equal(before, await System.IO.File.ReadAllTextAsync(graph, TestContext.Current.CancellationToken));

        await Assert.ThrowsAsync<UsageException>(() => Program.Run(["add", graph, "Box", "length"], Data));
        await Assert.ThrowsAsync<UsageException>(() => Program.Run(["new", graph], Data)); // won't overwrite
        await Assert.ThrowsAsync<FileNotFoundException>(() => Program.Run(["show", File("missing.swarf")], Data));
        Assert.Contains("swarf show FILE", await Program.Run([], Data));
    }

    [Fact]
    public async Task The_operations_are_listed_and_searched()
    {
        var all = await Program.Run(["ops"], Data);
        Assert.Contains("part.box (Box)", all);
        Assert.Contains("sketch.regions (Regions)", all, StringComparison.Ordinal);
        var fillet = await Program.Run(["ops", "fillet"], Data);
        Assert.Contains("op.fillet", fillet);
        Assert.DoesNotContain("part.box", fillet);
    }

    [Fact]
    public async Task The_command_line_copies_the_makers_own_rows_as_the_app_does_and_says_so()
    {
        // D18: on one machine the same edit writes the same figures, whichever way it comes. The maker's own M3.5, kept
        // in Swarf's preferences as the app keeps it (in this test's own data folder), is what the command line copies in.
        var own = new Core.Graphs.TableRow("M3.5", Core.Graphs.TableLibrary.Swarf.Row(Core.Graphs.TableKind.Screws, "M3")!.Values, "heat-set insert, my printer");
        var preferences = new State.FilePreferences(Data);
        State.MakersRows.Keep(preferences, Core.Graphs.TableLibrary.Swarf, Core.Graphs.TableKind.Screws, own);
        var graph = File("insert.swarf");
        await Program.Run(["new", graph], Data);
        var said = await Program.Run(["table", graph, "M3.5"], Data);
        Assert.Contains("Note: M3.5 was copied in from your own rows (kept in Swarf's preferences), not from Swarf's table: heat-set insert, my printer.", said);
        var read = GraphFile.Read(await System.IO.File.ReadAllBytesAsync(graph, TestContext.Current.CancellationToken));
        Assert.Equal(own, read.Row(Core.Graphs.TableKind.Screws, "M3.5"));
        // As the app would copy it, from the same preferences.
        Assert.Equal(own, State.MakersRows.Read(new State.FilePreferences(Data)).Library.Row(Core.Graphs.TableKind.Screws, "M3.5"));

        // Forgotten by the tool: later documents aren't offered it; this one keeps it.
        Assert.Contains("Forgot your own M3.5", await Program.Run(["table", graph, "M3.5", "mine=forget"], Data));
        Assert.Null(State.MakersRows.Read(new State.FilePreferences(Data)).Library.Row(Core.Graphs.TableKind.Screws, "M3.5"));
        Assert.NotNull(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(graph, TestContext.Current.CancellationToken)).Row(Core.Graphs.TableKind.Screws, "M3.5"));
    }

    // A data folder that can't be made, because where it would be is a file: every write to its preferences fails.
    private string Blocked()
    {
        System.IO.File.WriteAllText(File("not-a-folder"), "");
        return Path.Combine(File("not-a-folder"), "data");
    }

    [Fact]
    public async Task Keeping_or_forgetting_your_own_row_fails_saying_so_when_the_preferences_cant_be_written()
    {
        var graph = File("insert.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["table", graph, "M3"], Data); // Swarf's M3, copied into the document
        var before = await System.IO.File.ReadAllBytesAsync(graph, TestContext.Current.CancellationToken);
        var blocked = Blocked();

        var keep = await Assert.ThrowsAsync<AssistException>(() => Program.Run(["table", graph, "M3", "mine=keep"], blocked));
        Assert.StartsWith("Your own rows weren't changed: Swarf's preferences couldn't be saved to ", keep.Message, StringComparison.Ordinal);
        Assert.EndsWith("so M3 wasn't kept.", keep.Message, StringComparison.Ordinal);
        Assert.Equal(before, await System.IO.File.ReadAllBytesAsync(graph, TestContext.Current.CancellationToken));

        // Forgetting one: kept first where it can be, then forgotten where it can't.
        await Program.Run(["table", graph, "M3", "mine=keep"], Data);
        var forgetting = Path.Combine(_folder, "forgetting");
        Directory.CreateDirectory(forgetting);
        System.IO.File.Copy(Path.Combine(Data, "preferences.json"), Path.Combine(forgetting, "preferences.json"));
        System.IO.File.WriteAllText(Path.Combine(forgetting, "preferences.lock"), "");
        using (new FileStream(Path.Combine(forgetting, "preferences.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            // Another Swarf holding the lock past its wait: nothing is written.
            var forget = await Assert.ThrowsAsync<AssistException>(() => Program.Run(["table", graph, "M3", "mine=forget"], forgetting));
            Assert.EndsWith("so M3 wasn't forgotten.", forget.Message, StringComparison.Ordinal);
        }

        Assert.NotNull(State.MakersRows.Read(new State.FilePreferences(forgetting)).Library.Makers.FirstOrDefault()?.Row("M3"));
    }

    [Fact]
    public async Task The_command_exits_with_1_saying_so_when_your_own_row_cant_be_kept_with_SWARF_DATA_naming_the_folder()
    {
        // swarf as a maker or a script runs it, in a process of its own: the data folder named by SWARF_DATA, outermost.
        var graph = File("insert.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["table", graph, "M3"], Data);
        var start = new System.Diagnostics.ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            ArgumentList = { Path.Combine(AppContext.BaseDirectory, "swarf.dll"), "table", graph, "M3", "mine=keep" },
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
        };
        start.Environment[State.DataFolder.Variable] = Blocked();
        using var swarf = System.Diagnostics.Process.Start(start)!;
        // Both read as they come, so neither pipe can fill and stop it.
        var output = swarf.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = swarf.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromMinutes(2)); // only so a command that never ends fails rather than hangs
        try
        {
            await swarf.WaitForExitAsync(limit.Token);
        }
        finally
        {
            if (!swarf.HasExited)
            {
                swarf.Kill(entireProcessTree: true);
            }
        }

        Assert.Equal(1, swarf.ExitCode);
        Assert.Contains("Your own rows weren't changed", await error, StringComparison.Ordinal);
        Assert.Equal("", await output);
    }
}
