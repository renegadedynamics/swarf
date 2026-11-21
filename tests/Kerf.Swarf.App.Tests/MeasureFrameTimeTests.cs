using System.Diagnostics;
using System.Numerics;
using Kerf.Modeling;
using Kerf.Swarf.Assist;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;
using Kerf.Swarf.Viewer.Drawing;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What measurements cost a frame on the largest example, the bracket: the draws they add, which is checked, and the
/// renderer's own time (everything but the GPU's) with none and with three kept on screen (two distances and an angle's
/// arc, labelled), measured from the model by Measuring as the app does. The time is only reported, in
/// measure-frame-time.txt in the test output: the clock of a busy machine never fails the test.
/// </summary>
public sealed class MeasureFrameTimeTests
{
    /// <summary>A drawing interface that does nothing, so a frame's time is the renderer's work alone.</summary>
    internal sealed class NullGl : IGl
    {
        private int _next = 1;
        public int Program(string vertexShader, string fragmentShader) => _next++;
        public int Uniform(int program, string name) => _next++;
        public int VertexArray(ReadOnlySpan<byte> vertices, ReadOnlySpan<byte> indices, int[] floatSizes) => _next++;
        public void DeleteVertexArray(int vertexArray) { }
        public int Texture(ReadOnlySpan<byte> rgba, int width, int height) => _next++;
        public void DeleteTexture(int texture) { }
        public void BindTexture(int texture) { }
        public void UseProgram(int program) { }
        public void BindVertexArray(int vertexArray) { }
        public void Viewport(int x, int y, int width, int height) { }
        public void ClearColor(float r, float g, float b, float a) { }
        public void Clear(int bits) { }
        public void Enable(int cap) { }
        public void Disable(int cap) { }
        public void DepthFunc(int func) { }
        public void DepthMask(bool write) { }
        public void ColorMask(bool red, bool green, bool blue, bool alpha) { }
        public void CullFace(int face) { }
        public void BlendFunc(int source, int destination) { }
        public void StencilFunc(int func, int reference, int mask) { }
        public void StencilOp(int fail, int depthFail, int pass) { }
        public void PolygonOffset(float factor, float units) { }
        public void Uniform1f(int location, float x) { }
        public void Uniform2f(int location, float x, float y) { }
        public void Uniform3f(int location, float x, float y, float z) { }
        public void Uniform4f(int location, float x, float y, float z, float w) { }
        public void UniformMatrix4(int location, ReadOnlySpan<float> columnMajor) { }
        public int Draws { get; private set; }
        public void DrawElements(int mode, int count, int first) => Draws++;
        public void DrawArrays(int mode, int first, int count) => Draws++;
        public int GetError() => 0;
    }

    /// <summary>A label artist that makes blank images of the right size, as the app's makes real ones.</summary>
    private static (byte[] Rgba, int Width, int Height) Blank(IReadOnlyList<string> labels, int w, int h, double? pixels, bool left) =>
        (new byte[w * labels.Count * h * 4], w * labels.Count, h);

    [Fact]
    public async Task Three_kept_measurements_add_a_handful_of_draws_to_a_frame_on_the_largest_example()
    {
        // The bracket, the largest example: only it is built.
        var graph = Examples.Bracket();
        var w = new FileWorkspace(graph);
        await w.Settle(TestContext.Current.CancellationToken);
        var model = Shown.ShapeOf(w.State.ResultOf(graph.Nodes[^1].Id)) ?? throw new InvalidOperationException("The bracket has no shape.");
        var item = SceneItem.FromMesh("model", model.Triangulate());

        // Three measurements of the model, as kept ones are: pairs of its faces, the first pairs that draw something.
        var ink = new Vector3(0.1f, 0.1f, 0.15f);
        var faces = model.Faces().Count;
        var kept = new List<MeasureMark>();
        for (var a = 0; a < faces && kept.Count < 3; a++)
        {
            for (var b = a + 1; b < faces && kept.Count < 3; b++)
            {
                var m = Measuring.Picks(model, [new ElementRef("model", ElementKind.Face, a), new ElementRef("model", ElementKind.Face, b)],
                                        Core.Values.Settings.Default, "model");
                if (m.Mark is { } mark && (kept.Count < 2 || mark.Lines.Count > 2))
                {
                    kept.Add(mark with { Colour = ink, Label = $"{kept.Count + 1}: {mark.Label}" });
                }
            }
        }

        Assert.Equal(3, kept.Count);

        (double Ms, int Draws) Frames(IReadOnlyList<MeasureMark> marks)
        {
            var gl = new NullGl();
            var session = new ViewerSession(labels: Blank);
            session.Resize(1280, 800, 2);
            session.GlReady(gl);
            session.Scene = new SceneModel([item]);
            session.Measures = marks;
            for (var i = 0; i < 20; i++)
            {
                session.Render(); // warm: the first frame uploads the scene and builds the lines and labels
            }

            var before = gl.Draws;
            const int frames = 300;
            var clock = Stopwatch.StartNew();
            for (var i = 0; i < frames; i++)
            {
                session.Render();
            }

            return (clock.Elapsed.TotalMilliseconds / frames, (gl.Draws - before) / frames);
        }

        var none = Frames([]);
        var three = Frames(kept);
        // The times are a report for whoever reads the output, never asserted: a busy machine mustn't fail the test.
        var report =
            $"The bracket: {item.TriangleCount} triangles, {item.FaceCount} faces, {item.EdgeCount} edges.\n" +
            $"Renderer's own time a frame (no GPU), 1280 × 800 at scale 2, mean of 300 (a report, not checked):\n" +
            $"  no measurements: {none.Ms:F3} ms, {none.Draws} draw calls\n" +
            $"  three kept ({string.Join(", ", kept.Select(k => $"{k.Label}, {k.Lines.Count} lines"))}): {three.Ms:F3} ms, {three.Draws} draw calls\n";
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "measure-frame-time.txt"), report);
        TestContext.Current.TestOutputHelper?.WriteLine(report);

        // A handful of draws each (halo and line, a dashed arm, the dots, the label), whatever the clock says.
        Assert.InRange(three.Draws - none.Draws, 3, 40);
    }
}
