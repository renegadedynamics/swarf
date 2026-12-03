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

    /// <summary>Each uniform's name, by the location handed out for it.</summary>
    public Dictionary<int, string> UniformNames { get; } = [];

    public int Uniform(int program, string name)
    {
        var location = Next();
        UniformNames[location] = name;
        _programOf[location] = program;
        return location;
    }

    /// <summary>The last values set for each uniform of one to four numbers, by name.</summary>
    public float[] UniformValue(string name) => Uniforms[UniformNames.Single(u => u.Value == name).Key];

    // The state drawing depends on, as last set: what's enabled, the depth test's function and whether depth is written.
    public HashSet<int> Enabled { get; } = [];
    public int DepthFunction { get; private set; } = Drawing.Gl.Less;
    public bool DepthWrite { get; private set; } = true;

    /// <summary>Each draw call, with the depth and blending state it was drawn in.</summary>
    public List<(string Call, bool DepthTest, int DepthFunc, bool DepthWrite, bool Blend)> Draws { get; } = [];

    private readonly Dictionary<int, int> _programOf = [];
    private int _program;

    /// <summary>For each draw, the current program's uniforms of one number, by name, as they stood then.</summary>
    public List<Dictionary<string, float>> DrawUniforms { get; } = [];

    private int _bound;

    /// <summary>For each draw, the vertex array bound for it.</summary>
    public List<int> DrawnArrays { get; } = [];

    /// <summary>For each draw, the current program's three-number "colour" uniform as it stood then, or null.</summary>
    public List<float[]?> DrawColours { get; } = [];

    private void Drew(string call)
    {
        DrawColours.Add(Uniforms.Where(u => _programOf.GetValueOrDefault(u.Key) == _program && UniformNames[u.Key] == "colour" && u.Value.Length == 3)
                                .Select(u => u.Value).FirstOrDefault());
        DrawnArrays.Add(_bound);
        DrawUniforms.Add(Uniforms.Where(u => _programOf.GetValueOrDefault(u.Key) == _program && u.Value.Length == 1)
                                 .ToDictionary(u => UniformNames[u.Key], u => u.Value[0]));
        Calls.Add(call);
        Draws.Add((call, Enabled.Contains(Drawing.Gl.DepthTest), DepthFunction, DepthWrite, Enabled.Contains(Drawing.Gl.Blend)));
    }

    /// <summary>Each vertex array's floats and its attributes' sizes, by its handle.</summary>
    public Dictionary<int, (float[] Data, int[] Sizes)> VertexData { get; } = [];

    public int VertexArray(ReadOnlySpan<byte> vertices, ReadOnlySpan<byte> indices, int[] floatSizes)
    {
        var handle = Next();
        LiveVertexArrays.Add(handle);
        VertexData[handle] = (System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(vertices).ToArray(), floatSizes);
        Calls.Add($"VertexArray {handle} {vertices.Length} {indices.Length}");
        return handle;
    }

    public void DeleteVertexArray(int vertexArray)
    {
        LiveVertexArrays.Remove(vertexArray);
        Calls.Add($"DeleteVertexArray {vertexArray}");
    }

    public HashSet<int> LiveTextures { get; } = [];

    public int Texture(ReadOnlySpan<byte> rgba, int width, int height)
    {
        var handle = Next();
        LiveTextures.Add(handle);
        Calls.Add($"Texture {handle} {width}x{height}");
        return handle;
    }

    public void DeleteTexture(int texture)
    {
        LiveTextures.Remove(texture);
        Calls.Add($"DeleteTexture {texture}");
    }

    public void BindTexture(int texture) { }
    public void UseProgram(int program) => _program = program;
    public void BindVertexArray(int vertexArray) => _bound = vertexArray;
    public void Viewport(int x, int y, int width, int height) => Calls.Add($"Viewport {x} {y} {width} {height}");
    public void ClearColor(float r, float g, float b, float a) { }
    public void Clear(int bits) => Calls.Add($"Clear {bits}");
    public void Enable(int cap)
    {
        Enabled.Add(cap);
        Calls.Add($"Enable {cap}");
    }

    public void Disable(int cap)
    {
        Enabled.Remove(cap);
        Calls.Add($"Disable {cap}");
    }

    public void DepthFunc(int func)
    {
        DepthFunction = func;
        Calls.Add($"DepthFunc {func}");
    }

    public void DepthMask(bool write)
    {
        DepthWrite = write;
        Calls.Add($"DepthMask {write}");
    }
    public void ColorMask(bool red, bool green, bool blue, bool alpha) { }
    public void CullFace(int face) { }
    public void BlendFunc(int source, int destination) { }
    public void StencilFunc(int func, int reference, int mask) => Calls.Add($"StencilFunc {func} {reference}");
    public void StencilOp(int fail, int depthFail, int pass) { }
    public void PolygonOffset(float factor, float units) { }
    public void Uniform1f(int location, float x) => Uniforms[location] = [x];
    public Dictionary<int, float[]> Uniforms { get; } = [];
    public void Uniform2f(int location, float x, float y) => Uniforms[location] = [x, y];
    public void Uniform3f(int location, float x, float y, float z)
    {
        Uniforms[location] = [x, y, z];
        Calls.Add($"Colour {x:F2} {y:F2} {z:F2}");
    }

    public void Uniform4f(int location, float x, float y, float z, float w) => Uniforms[location] = [x, y, z, w];
    public void UniformMatrix4(int location, ReadOnlySpan<float> columnMajor) { }
    public void DrawElements(int mode, int count, int first) => Drew($"DrawElements {mode} {count} {first}");
    public void DrawArrays(int mode, int first, int count) => Drew($"DrawArrays {mode} {first} {count}");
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
