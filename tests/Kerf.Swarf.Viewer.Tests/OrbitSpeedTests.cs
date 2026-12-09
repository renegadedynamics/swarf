using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Scene;
using Xunit;

namespace Kerf.Swarf.Viewer.Tests;

/// <summary>
/// How long a frame of orbiting a large model takes, for the speed budgets the owner will set (roadmap, "The tests a
/// reviewer would run"). Off unless asked for, with <c>SWARF_SPEED=1</c>; it reports and asserts nothing, as no budget is
/// set yet. Headless: the viewer draws through <see cref="RecordingGl"/>, which draws nothing, so this is the viewer's own
/// work for a frame (the camera, the scene's state, every draw call made), not the GPU's. The model is the NASA wing's
/// STEP file (<c>SWARF_WING_STEP</c>, its path), else a plate of many holes Kerf makes here, as said in the output.
/// </summary>
public sealed class OrbitSpeedTests
{
    public const string Switch = "SWARF_SPEED";
    public const string WingSwitch = "SWARF_WING_STEP";
    private const int Runs = 5, Frames = 60, W = 1600, H = 1000;

    [DllImport("libc", EntryPoint = "getloadavg")]
    private static extern int GetLoadAverage([Out] double[] loads, int count);

    /// <summary>The machine's load over the last minute, where the system says it; null where it doesn't.</summary>
    internal static double? Load()
    {
        try
        {
            var loads = new double[1];
            return GetLoadAverage(loads, 1) == 1 ? loads[0] : null;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    [Fact]
    public void A_frame_of_orbiting_a_large_model()
    {
        if (Environment.GetEnvironmentVariable(Switch) != "1")
        {
            Assert.Skip("Set SWARF_SPEED=1 to measure a frame of orbiting (it reports figures without asserting).");
        }

        var output = TestContext.Current.TestOutputHelper!;
        var (what, shape) = Model();
        var clock = Stopwatch.StartNew();
        var item = SceneItem.FromShape("model", shape);
        var meshed = clock.Elapsed.TotalMilliseconds;
        var medians = new List<double>();
        var worst = new List<double>();
        var loads = new List<string>();
        var calls = 0;
        var orbited = true;
        for (var run = 0; run < Runs; run++)
        {
            var session = new ViewerSession(labels: null, time: new ManualTime());
            var gl = new RecordingGl();
            session.Resize(W, H, 1);
            session.GlReady(gl);
            session.Scene = new SceneModel([item]);
            session.Render(); // the first frame uploads the mesh: not an orbit's frame

            // A drag from the view's corner, away from the model, so it orbits and picks nothing.
            session.PointerDown(20, 20, PointerButton.Right);
            var before = session.Camera.Pose;
            var drawn = gl.Calls.Count;
            var frames = new List<double>();
            for (var f = 1; f <= Frames; f++)
            {
                session.PointerMove(20 + f * 5, 20 + f * 2);
                var frame = Stopwatch.StartNew();
                session.Render();
                frames.Add(frame.Elapsed.TotalMilliseconds);
            }

            // That it did orbit and draw, or the figure would be of nothing.
            orbited &= !session.Camera.Pose.Equals(before);
            calls = (gl.Calls.Count - drawn) / Frames;
            session.PointerUp(20 + Frames * 5, 20 + Frames * 2, PointerButton.Right, Modifiers.None);
            frames.Sort();
            medians.Add(frames[frames.Count / 2]);
            worst.Add(frames[^1]);
            loads.Add(Load() is { } l ? l.ToString("0.0", CultureInfo.InvariantCulture) : "n/a");
        }

        medians.Sort();
        static string Ms(double x) => x.ToString("0.###", CultureInfo.InvariantCulture);
        output.WriteLine($"SPEED | orbit, a frame's own work (no GPU) | {what}, {item.Vertices.Length / SceneItem.VertexStride} vertices, meshed once in {Ms(meshed)} ms | " +
                         $"median {Ms(medians[Runs / 2])} ms | {Ms(medians[0])} to {Ms(medians[^1])} ms over {Runs} runs of {Frames} frames (each run's median); " +
                         $"slowest frame {Ms(worst.Max())} ms | {calls} drawing calls a frame{(orbited ? "" : ", BUT THE CAMERA DIDN'T MOVE")} | load {string.Join(", ", loads)}");
    }

    private static (string What, IShape Shape) Model()
    {
        if (Environment.GetEnvironmentVariable(WingSwitch) is { Length: > 0 } path && File.Exists(path))
        {
            var read = Importers.ImportStep(path, cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(read.TryGetValue(out var wing), $"The wing didn't read: {read.Error?.Message}");
            return ($"the wing ({Path.GetFileName(path)})", wing!);
        }

        // A plate of 20 × 20 holes, as large a model as a maker's part gets.
        var plate = new Box(200, 200, 5);
        var holes = new List<Shape>();
        for (var i = 0; i < 20; i++)
        {
            for (var j = 0; j < 20; j++)
            {
                holes.Add((Placement.Translation(new Kerf.Geometry.Vector3D(-95 + i * 10, -95 + j * 10, 0)) * new Cylinder(3, 20)).Shape);
            }
        }

        return ($"a 200 mm plate of 400 holes (no {WingSwitch} given)", plate.Cut([.. holes]));
    }
}
