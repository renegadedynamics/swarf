using System.Diagnostics;
using System.Numerics;
using Kerf.Modeling;
using Kerf.Swarf.Assist;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;
using Kerf.Swarf.Viewer.Drawing;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What drawing a failure's places costs a frame: the renderer's own work (everything but the GPU's), on the largest
/// example, with no marks, with two named edges, and with every edge and face marked. Written to frame-time.txt in the
/// test output for the pull request; the test fails only if the marks make a frame grossly slower, not on the noise of
/// a busy machine.
/// </summary>
public sealed class ProblemMarksFrameTimeTests
{
    /// <summary>A drawing interface that does nothing, so a frame's time is the renderer's work alone.</summary>
    private sealed class NullGl : IGl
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

    [Fact]
    public async Task The_marks_cost_a_frame_little_on_the_largest_example()
    {
        // The examples' results, and the one with the most triangles.
        var shapes = new List<(string Name, ModelShape Shape)>();
        foreach (var (name, graph) in new[] { ("bracket", Examples.Bracket()), ("hole plate", Examples.HolePlate()), ("spacer", Examples.Spacer()),
                                              ("sketched link", Examples.SketchedLink()), ("constrained link", Examples.ConstrainedLink()) })
        {
            var w = new FileWorkspace(graph);
            await w.Settle(TestContext.Current.CancellationToken);
            if (Shown.ShapeOf(w.State.ResultOf(graph.Nodes[^1].Id)) is { } shape)
            {
                shapes.Add((name, shape));
            }
        }

        var meshes = shapes.Select(s => (s.Name, Item: SceneItem.FromMesh("model", s.Shape.Triangulate()))).ToList();
        var (largest, item) = meshes.MaxBy(m => m.Item.TriangleCount);
        var red = new Vector3(0.8f, 0.15f, 0.2f);
        IReadOnlyList<ProblemMark> two =
        [
            new(Vector3.Zero, red, false) { Element = new ElementRef("model", ElementKind.Edge, 0), Label = "edge 0" },
            new(Vector3.Zero, red, false) { Element = new ElementRef("model", ElementKind.Edge, 1), Label = "edge 1" },
        ];
        IReadOnlyList<ProblemMark> every =
        [
            .. Enumerable.Range(0, item.EdgeCount).Select(e => new ProblemMark(Vector3.Zero, red, true) { Element = new ElementRef("model", ElementKind.Edge, e) }),
            .. Enumerable.Range(0, item.FaceCount).Select(f => new ProblemMark(Vector3.Zero, red, true) { Element = new ElementRef("model", ElementKind.Face, f) }),
        ];

        (double Ms, int Draws) Time(IReadOnlyList<ProblemMark> marks)
        {
            var gl = new NullGl();
            var session = new ViewerSession(labels: null);
            session.Resize(1280, 800, 2);
            session.GlReady(gl);
            session.Scene = new SceneModel([item]);
            session.ProblemMarks = marks;
            session.Legend = marks.Count == 0 ? [] : [new LegendLine("Edges: where Kerf says it failed", red, false)];
            for (var i = 0; i < 20; i++)
            {
                session.Render(); // warm: the first frame uploads the scene and builds the marks' lines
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

        var none = Time([]);
        var named = Time(two);
        var all = Time(every);
        var report =
            $"Largest example: {largest}, {item.TriangleCount} triangles, {item.FaceCount} faces, {item.EdgeCount} edges.\n" +
            $"Renderer's own time a frame (no GPU), mean of 300:\n" +
            $"  no marks: {none.Ms:F3} ms, {none.Draws} draw calls\n" +
            $"  two named edges, labelled: {named.Ms:F3} ms, {named.Draws} draw calls\n" +
            $"  every edge and face, given: {all.Ms:F3} ms, {all.Draws} draw calls\n";
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "frame-time.txt"), report);
        TestContext.Current.TestOutputHelper?.WriteLine(report);

        // Two marks add a handful of draws, and nothing near a frame's budget; every place marked stays within a frame too.
        Assert.InRange(named.Draws - none.Draws, 1, 20);
        Assert.True(named.Ms < none.Ms + 2, report);
        Assert.True(all.Ms < 16, report);
    }
}
