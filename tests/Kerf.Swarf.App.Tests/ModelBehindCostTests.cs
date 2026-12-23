using System.Diagnostics;
using Kerf.Modeling;
using Kerf.Swarf.Assist;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What the rest of the model behind the selected node costs on the largest example, the bracket: nothing evaluated for
/// it (the graph's result is already a result), its scene item built once and kept by shape, and a frame's draws, which
/// are checked. The times are only reported, in model-behind-cost.txt in the test output: a busy machine's clock never
/// fails the test.
/// </summary>
public sealed class ModelBehindCostTests
{
    [Fact]
    public async Task The_rest_of_the_model_costs_no_evaluation_and_a_couple_of_draws_a_frame_on_the_largest_example()
    {
        var graph = Examples.Bracket();
        var w = new FileWorkspace(graph);
        await w.Settle(TestContext.Current.CancellationToken);
        var end = graph.Nodes[^1];
        var step = graph.Nodes.First(n => n.Name == "boss"); // a step in the middle: the boss, before it's joined and bored
        var s = Commands.Select(w.State, step.Id);
        var results = s.Results;

        // Showing it evaluates nothing: the state's results are those the graph already had, the end's among them.
        var shown = Assert.IsType<Shown>(Shown.For(s));
        Assert.Same(results, s.Results);
        var rest = Assert.Single(shown.Context);
        Assert.Same(Shown.ShapeOf(s.ResultOf(end.Id)), rest.Shape);

        // What working out what's shown costs, with and without the rest of the model (it walks what the result uses,
        // once a graph).
        static double Mean(Func<object?> work, int times = 200)
        {
            work();
            var clock = Stopwatch.StartNew();
            for (var i = 0; i < times; i++)
            {
                work();
            }

            return clock.Elapsed.TotalMilliseconds / times;
        }

        var off = Commands.View(s, v => v with { ModelBehind = false });
        var shownWithout = Mean(() => Shown.For(off));
        var shownWith = Mean(() => Shown.For(s));

        // The scene: the step's item, then the rest's, meshed and built once (the view keeps it by shape after).
        var clock = Stopwatch.StartNew();
        var item = SceneItem.FromMesh(step.Id.Value, shown.Shape.Triangulate());
        var stepMs = clock.Elapsed.TotalMilliseconds;
        clock.Restart();
        var ghost = SceneItem.FromMesh(rest.Id, rest.Shape.Triangulate());
        var restMs = clock.Elapsed.TotalMilliseconds;

        (double Ms, int Draws) Frames(SceneModel scene, IReadOnlyDictionary<string, Kerf.Swarf.Viewer.Drawing.Ghost> ghosts)
        {
            var gl = new MeasureFrameTimeTests.NullGl();
            var session = new ViewerSession();
            session.Resize(1280, 800, 2);
            session.GlReady(gl);
            session.Scene = scene;
            session.Ghosts = ghosts;
            for (var i = 0; i < 20; i++)
            {
                session.Render(); // warm: the first frame uploads the scene
            }

            var before = gl.Draws;
            const int frames = 300;
            var frameClock = Stopwatch.StartNew();
            for (var i = 0; i < frames; i++)
            {
                session.Render();
            }

            return (frameClock.Elapsed.TotalMilliseconds / frames, (gl.Draws - before) / frames);
        }

        var alone = Frames(new SceneModel([item]), new Dictionary<string, Kerf.Swarf.Viewer.Drawing.Ghost>());
        var behind = Frames(new SceneModel([item, ghost]), new Dictionary<string, Kerf.Swarf.Viewer.Drawing.Ghost> { [ghost.Id] = new System.Numerics.Vector3(0.6f, 0.6f, 0.6f) });
        var report =
            $"The bracket's result: {ghost.TriangleCount} triangles, {ghost.FaceCount} faces, {ghost.EdgeCount} edges; the boss, the step shown: {item.TriangleCount} triangles.\n" +
            $"Working out what's shown (Shown.For), mean of 200: {shownWithout:F3} ms without the rest of the model, {shownWith:F3} ms with it.\n" +
            $"Building the scene, once: the step's item {stepMs:F1} ms; the rest of the model's {restMs:F1} ms, once for the result, then kept by shape.\n" +
            $"Renderer's own time a frame (no GPU), 1280 × 800 at scale 2, mean of 300 (a report, not checked):\n" +
            $"  the step alone: {alone.Ms:F3} ms, {alone.Draws} draw calls\n" +
            $"  with the rest of the model ghosted behind it: {behind.Ms:F3} ms, {behind.Draws} draw calls\n";
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "model-behind-cost.txt"), report);
        TestContext.Current.TestOutputHelper?.WriteLine(report);

        // One ghost: its faces and its edges, whatever the clock says.
        Assert.InRange(behind.Draws - alone.Draws, 1, 3);
    }
}
