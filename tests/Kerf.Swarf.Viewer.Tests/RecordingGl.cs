using Kerf.Swarf.Viewer.Drawing;

namespace Kerf.Swarf.Viewer.Tests;

/// <summary>A drawing interface that draws nothing and remembers what it was asked: for testing the viewer without a
/// GPU. Handles count up from 1; <see cref="Error"/> is what GetError reports.</summary>
internal sealed class RecordingGl : IGl
{
    private int _next = 1;

    public List<string> Calls { get; } = [];
    public int Error { get; set; }
    public string? BadShader { get; set; }
    public HashSet<int> LiveVertexArrays { get; } = [];
    public List<string> Shaders { get; } = [];

    private int Next() => _next++;

    public int Program(string vertexShader, string fragmentShader)
    {
        if (BadShader is not null && (vertexShader.Contains(BadShader) || fragmentShader.Contains(BadShader)))
        {
            throw new InvalidOperationException("a fragment shader doesn't compile: ERROR: 0:1: syntax error");
        }

        Shaders.Add(vertexShader);
        Shaders.Add(fragmentShader);
        return Next();
    }

    public int Uniform(int program, string name) => Next();

    public int VertexArray(ReadOnlySpan<byte> vertices, ReadOnlySpan<byte> indices, int[] floatSizes)
    {
        var handle = Next();
        LiveVertexArrays.Add(handle);
        Calls.Add($"VertexArray {handle} {vertices.Length} {indices.Length}");
        return handle;
    }

    public void DeleteVertexArray(int vertexArray)
    {
        LiveVertexArrays.Remove(vertexArray);
        Calls.Add($"DeleteVertexArray {vertexArray}");
    }

    public int Texture(ReadOnlySpan<byte> rgba, int width, int height) => Next();
    public void BindTexture(int texture) { }
    public void UseProgram(int program) { }
    public void BindVertexArray(int vertexArray) { }
    public void Viewport(int x, int y, int width, int height) => Calls.Add($"Viewport {x} {y} {width} {height}");
    public void ClearColor(float r, float g, float b, float a) { }
    public void Clear(int bits) => Calls.Add($"Clear {bits}");
    public void Enable(int cap) => Calls.Add($"Enable {cap}");
    public void Disable(int cap) { }
    public void DepthFunc(int func) { }
    public void DepthMask(bool write) { }
    public void ColorMask(bool red, bool green, bool blue, bool alpha) { }
    public void CullFace(int face) { }
    public void BlendFunc(int source, int destination) { }
    public void StencilFunc(int func, int reference, int mask) => Calls.Add($"StencilFunc {func} {reference}");
    public void StencilOp(int fail, int depthFail, int pass) { }
    public void PolygonOffset(float factor, float units) { }
    public void Uniform1f(int location, float x) { }
    public Dictionary<int, float[]> Uniforms { get; } = [];
    public void Uniform2f(int location, float x, float y) { }
    public void Uniform3f(int location, float x, float y, float z) => Calls.Add($"Colour {x:F2} {y:F2} {z:F2}");
    public void Uniform4f(int location, float x, float y, float z, float w) { }
    public void UniformMatrix4(int location, ReadOnlySpan<float> columnMajor) { }
    public void DrawElements(int mode, int count, int first) => Calls.Add($"DrawElements {mode} {count} {first}");
    public void DrawArrays(int mode, int first, int count) => Calls.Add($"DrawArrays {mode} {first} {count}");
    public int GetError() => Error;
}

/// <summary>A clock a test moves by hand.</summary>
internal sealed class ManualTime : TimeProvider
{
    public long Ticks { get; set; }
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => Ticks;
    public void Advance(TimeSpan by) => Ticks += by.Ticks;
}
