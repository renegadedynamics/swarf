using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Tests;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A closed mesh in Booleans as the app has it (C28, the owner's ruling of 4 December 2026): an undo of an edit to a cut of
/// an STL gives back what it was without making the mesh's solid again; Measure says the mesh's volume with what Kerf
/// turned round beside it, never a bare figure; and, asked for with <c>SWARF_MESH_COST=1</c>, what a 100,000-triangle STL
/// cut by a box costs through the store, the app's thread kept free.
/// </summary>
[RunsLong(90, "asked for with SWARF_MESH_COST=1 only: a 100,000-triangle STL imported, made a solid and cut three times through the store")]
public sealed class MeshesInBooleansAppTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    // A box's 12 triangles as ASCII STL, one turned against its neighbours where asked.
    private static byte[] BoxStl(double x, double y, double z, bool flipOne = false)
    {
        double[][] v = [[0, 0, 0], [x, 0, 0], [x, y, 0], [0, y, 0], [0, 0, z], [x, 0, z], [x, y, z], [0, y, z]];
        int[][] quads = [[0, 3, 2, 1], [4, 5, 6, 7], [0, 1, 5, 4], [2, 3, 7, 6], [1, 2, 6, 5], [3, 0, 4, 7]];
        var s = new StringBuilder("solid box\r\n");
        var n = 0;
        foreach (var q in quads)
        {
            foreach (var t in new[] { new[] { q[0], q[1], q[2] }, new[] { q[0], q[2], q[3] } })
            {
                var corners = flipOne && n++ == 3 ? new[] { t[0], t[2], t[1] } : t;
                s.Append("facet normal 0 0 0\r\nouter loop\r\n");
                foreach (var c in corners)
                {
                    s.Append(CultureInfo.InvariantCulture, $"vertex {v[c][0]} {v[c][1]} {v[c][2]}\r\n");
                }

                s.Append("endloop\r\nendfacet\r\n");
            }
        }

        return Encoding.ASCII.GetBytes(s.Append("endsolid box\r\n").ToString());
    }

    private static Node Box(double size) =>
        Node.Create("part.box", Registry.Default.Find("part.box")!.Version, ("length", Mm(size)), ("width", Mm(size)), ("height", Mm(100)), ("align", new Literal(new ChoiceValue("centre"))));

    [Fact]
    public async Task An_edit_to_a_cut_of_an_STL_undone_gives_back_the_cut_and_makes_the_mesh_s_solid_once()
    {
        var mesh = Node.Create(BuiltIn.ImportMeshId, 1, ("file", new Literal(ImportFiles.Embedded("box.stl", BoxStl(10, 20, 30))))).WithName("part");
        var box = Box(4);
        var cut = Node.Create("op.cut", 1, ("target", new NodeReference(mesh.Id)), ("tool", new NodeReference(box.Id)));
        var graph = Graph.Of(mesh, box, cut);
        var evaluator = new Evaluator();
        var s = Commands.WithResults(AppState.Empty with { Graph = graph }, graph, await evaluator.Evaluate(graph, Token), evaluating: false);
        Assert.Equal(6000 - 120, Assert.IsType<PartValue>(s.ResultOf(cut.Id)).Part.Volume, 6);

        var edited = Commands.SetArgument(s, box.Id, "length", Mm(2));
        edited = Commands.WithResults(edited, edited.Graph, await evaluator.Evaluate(edited.Graph, Token), evaluating: false);
        Assert.Equal(6000 - 60, Assert.IsType<PartValue>(edited.ResultOf(cut.Id)).Part.Volume, 6);

        var undone = Commands.Undo(edited);
        Assert.Equal(graph, undone.Graph);
        undone = Commands.WithResults(undone, undone.Graph, await evaluator.Evaluate(undone.Graph, Token), evaluating: false);
        Assert.Equal(6000 - 120, Assert.IsType<PartValue>(undone.ResultOf(cut.Id)).Part.Volume, 6);
        Assert.Equal(1, MeshTaken.TimesMade(Assert.IsType<MeshValue>(undone.ResultOf(mesh.Id)).Mesh));
    }

    [Fact]
    public async Task Measure_says_a_mesh_s_volume_with_what_Kerf_turned_round_beside_it()
    {
        var mesh = Node.Create(BuiltIn.ImportMeshId, 1, ("file", new Literal(ImportFiles.Embedded("lid.stl", BoxStl(10, 20, 30, flipOne: true)))));
        var results = await new Evaluator { Caches = false }.Evaluate(Graph.Of(mesh), Token);
        var value = Assert.IsType<MeshValue>(results[mesh.Id]);
        var measured = Measuring.Overall(value.Shown, Settings.Default, "lid");
        var volume = Assert.Single(measured.Readings, r => r.Label == "Volume");
        output.WriteLine($"{string.Join(" ", volume.Figures.Select(f => f.Text))} / {volume.Note}");
        Assert.Equal("6000 mm³", Assert.Single(volume.Figures).Text);
        Assert.Contains("1 triangle turned round to face out", volume.Note, StringComparison.Ordinal);
        // The inspector's line is the mesh's summary: the figure with the same words beside it.
        Assert.Contains("6,000 mm³ (1 triangle turned round to face out)", value.Summary, StringComparison.Ordinal);

        // Among other shapes (a list's), the meshes' share says what Kerf turned round too.
        var box = Node.Create("part.box", Registry.Default.Find("part.box")!.Version).WithName("block");
        var list = Node.Create(Flow.List, Registry.Default.Find(Flow.List)!.Version).WithName("parts").WithBlocks(Block.Of("items", mesh.WithName("lid"), box));
        var listGraph = Graph.Of(list);
        var s = Commands.WithResults(AppState.Empty with { Graph = listGraph }, listGraph, await new Evaluator().Evaluate(listGraph, Token), evaluating: false);
        var together = Assert.Single(Measuring.Overall(Shown.For(s)!.Shape, Settings.Default, "parts").Readings, r => r.Label == "Volume");
        Assert.Contains("1 triangle turned round to face out", together.Note, StringComparison.Ordinal);

        var open = Node.Create(BuiltIn.ImportMeshId, 1, ("file", new Literal(ImportFiles.Embedded("open.stl", Encoding.ASCII.GetBytes(
            Encoding.ASCII.GetString(BoxStl(10, 20, 30)).Replace("facet normal 0 0 0\r\nouter loop\r\nvertex 0 0 0\r\nvertex 0 20 0\r\nvertex 10 20 0\r\nendloop\r\nendfacet\r\n", "", StringComparison.Ordinal))))));
        var openValue = Assert.IsType<MeshValue>((await new Evaluator { Caches = false }.Evaluate(Graph.Of(open), Token))[open.Id]);
        var none = Assert.Single(Measuring.Overall(openValue.Shown, Settings.Default, "open").Readings, r => r.Label == "Volume");
        Assert.Equal("not given", Assert.Single(none.Figures).Text);
        Assert.Contains("it isn't closed", none.Note, StringComparison.Ordinal);
    }

    // ----- What it costs, through the store: off unless asked for

    // A UV sphere of rings × segments, as binary STL, about 2 × rings × segments triangles, 20 mm across.
    private static byte[] Sphere(int rings, int segments)
    {
        var p = new List<(double, double, double)> { (0, 0, 20) };
        for (var i = 1; i < rings; i++)
        {
            for (var j = 0; j < segments; j++)
            {
                var (th, ph) = (Math.PI * i / rings, 2 * Math.PI * j / segments);
                p.Add((20 * Math.Sin(th) * Math.Cos(ph), 20 * Math.Sin(th) * Math.Sin(ph), 20 * Math.Cos(th)));
            }
        }

        p.Add((0, 0, -20));
        int V(int i, int j) => 1 + ((i - 1) * segments) + (j % segments);
        var t = new List<(int, int, int)>();
        for (var j = 0; j < segments; j++)
        {
            t.Add((0, V(1, j), V(1, j + 1)));
            t.Add((p.Count - 1, V(rings - 1, j + 1), V(rings - 1, j)));
        }

        for (var i = 1; i < rings - 1; i++)
        {
            for (var j = 0; j < segments; j++)
            {
                t.Add((V(i, j), V(i + 1, j), V(i + 1, j + 1)));
                t.Add((V(i, j), V(i + 1, j + 1), V(i, j + 1)));
            }
        }

        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(new byte[80]);
        w.Write((uint)t.Count);
        foreach (var (a, b, c) in t)
        {
            w.Write(0f);
            w.Write(0f);
            w.Write(0f);
            foreach (var k in new[] { a, b, c })
            {
                w.Write((float)p[k].Item1);
                w.Write((float)p[k].Item2);
                w.Write((float)p[k].Item3);
            }

            w.Write((ushort)0);
        }

        w.Flush();
        return stream.ToArray();
    }

    [Fact]
    public async Task A_100k_triangle_STL_cut_by_a_box_costs_this_through_the_store_and_the_app_s_thread_stays_free()
    {
        if (Environment.GetEnvironmentVariable("SWARF_MESH_COST") != "1")
        {
            return;
        }

        // The app's thread: one thread running what the store posts, timing the longest it is ever kept from its next turn.
        using var queue = new BlockingCollection<Action>();
        try
        {
            await Costs(queue);
        }
        finally
        {
            queue.CompleteAdding();
        }
    }

    // How many cores this process kept busy over a while: whether Kerf's work goes on after it was asked to stop.
    private static async Task<double> Busy(TimeSpan over)
    {
        using var process = Process.GetCurrentProcess();
        var (cpu, wall) = (process.TotalProcessorTime, Stopwatch.StartNew());
        await Task.Delay(over);
        process.Refresh();
        return (process.TotalProcessorTime - cpu).TotalSeconds / wall.Elapsed.TotalSeconds;
    }

    private async Task Costs(BlockingCollection<Action> queue)
    {
        var longest = TimeSpan.Zero;
        var ui = new Thread(() =>
        {
            var clock = Stopwatch.StartNew();
            while (!queue.IsCompleted)
            {
                var turn = clock.Elapsed;
                if (queue.TryTake(out var work, 10, CancellationToken.None))
                {
                    work();
                }

                var gap = clock.Elapsed - turn;
                longest = gap > longest ? gap : longest;
            }
        }) { IsBackground = true };
        ui.Start();
        try
        {
            Task OnUi(Action work)
            {
                var done = new TaskCompletionSource();
                queue.Add(() =>
                {
                    work();
                    done.SetResult();
                }, Token);
                return done.Task;
            }

            var store = new AppStore(a => queue.Add(a, Token)) { Strict = true };
            var stl = Sphere(160, 320);
            var mesh = Node.Create(BuiltIn.ImportMeshId, 1, ("file", new Literal(ImportFiles.Embedded("sphere.stl", stl))), ("unit", new Literal(new ChoiceValue("mm")))).WithName("sphere");
            var box = Box(10);
            var cut = Node.Create("op.cut", 1, ("target", new NodeReference(mesh.Id)), ("tool", new NodeReference(box.Id)));
            var clock = Stopwatch.StartNew();
            await OnUi(() => store.Dispatch(s => Commands.Edit(s, Graph.Of(mesh, box, cut))));
            await store.Idle.WaitAsync(TimeSpan.FromMinutes(5), Token);
            var first = clock.Elapsed;
            var result = store.State.ResultOf(cut.Id);
            output.WriteLine($"Import, solid and cut of {stl.Length / 50:N0} triangles: {first.TotalSeconds:0.0} s; the app's thread kept at most {longest.TotalMilliseconds:0} ms; {result?.Summary}");

            // An edit to the box: the mesh's solid is kept, so only the Boolean is made again.
            longest = TimeSpan.Zero;
            clock.Restart();
            await OnUi(() => store.Dispatch(s => Commands.SetArgument(s, box.Id, "length", Mm(6))));
            await Task.Delay(3000, Token);
            var alone = await Busy(TimeSpan.FromSeconds(2));
            await store.Idle.WaitAsync(TimeSpan.FromMinutes(5), Token);
            output.WriteLine($"The box edited, the cut made again: {clock.Elapsed.TotalSeconds:0.0} s, {alone:0.0} cores busy 3 to 5 s in; the app's thread kept at most {longest.TotalMilliseconds:0} ms");

            // An edit while the cut is being made: it is stopped, and the new one made.
            longest = TimeSpan.Zero;
            clock.Restart();
            await OnUi(() => store.Dispatch(s => Commands.SetArgument(s, box.Id, "length", Mm(8))));
            await Task.Delay(2000, Token);
            var stopping = clock.Elapsed;
            await OnUi(() => store.Dispatch(s => Commands.SetArgument(s, box.Id, "length", Mm(9))));
            await Task.Delay(3000, Token);
            var both = await Busy(TimeSpan.FromSeconds(2));
            await store.Idle.WaitAsync(TimeSpan.FromMinutes(5), Token);
            output.WriteLine($"An edit 2 s into a cut, then another: done {(clock.Elapsed - stopping).TotalSeconds:0.0} s after the second, {both:0.0} cores busy 3 to 5 s after it " +
                             $"(one cut alone: {alone:0.0}); the app's thread kept at most {longest.TotalMilliseconds:0} ms");
            Assert.IsType<PartValue>(store.State.ResultOf(cut.Id));

            // How soon Kerf itself stops when asked, not only the await: an evaluator's run cancelled 1 s into the mesh's
            // conversion, and another 4 s into the cut, the cores still busy measured each half second after.
            foreach (var (what, wait, warm) in new[] { ("the conversion", 1000, false), ("the cut", 4000, true) })
            {
                using var stop = new CancellationTokenSource();
                var evaluator = new Evaluator();
                var graph = Graph.Of(mesh, box.WithArgument("length", Mm(7)), cut);
                if (warm)
                {
                    await evaluator.Evaluate(Graph.Of(mesh, Node.Create("mesh.solid", 1, ("mesh", new NodeReference(mesh.Id)))), Token);
                }
                else
                {
                    await evaluator.Evaluate(Graph.Of(mesh), Token);
                }

                var run = evaluator.Evaluate(graph, stop.Token);
                await Task.Delay(wait, Token);
                await stop.CancelAsync();
                try
                {
                    await run;
                }
                catch (OperationCanceledException)
                {
                }

                var after = new List<string>();
                for (var i = 0; i < 6; i++)
                {
                    after.Add((await Busy(TimeSpan.FromMilliseconds(500))).ToString("0.0", CultureInfo.InvariantCulture));
                }

                output.WriteLine($"{what} asked to stop: cores busy each half second after: {string.Join(", ", after)}");
            }

            Assert.True(longest < TimeSpan.FromSeconds(1 * Machine.Slower), $"the app's thread was kept {longest.TotalMilliseconds:0} ms");
        }
        finally
        {
            // The thread ends before the queue it reads goes.
            queue.CompleteAdding();
            ui.Join();
        }
    }
}
