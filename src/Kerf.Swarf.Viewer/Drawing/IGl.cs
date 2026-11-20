namespace Kerf.Swarf.Viewer.Drawing;

/// <summary>
/// The drawing calls the viewer needs (C19, A2), at the level both heads give cheaply: OpenGL ES 3.0 through Avalonia's
/// OpenGL control on the desktop, WebGL2 through a thin JavaScript layer in the browser. Only what WebGL2 has. Objects
/// are integer handles; 0 is none. Kept chunky (a vertex array in one call) so the browser makes few calls into
/// JavaScript.
/// </summary>
public interface IGl
{
    /// <summary>Compiles and links a program; a shader that doesn't compile is an exception with the driver's log.</summary>
    int Program(string vertexShader, string fragmentShader);

    int Uniform(int program, string name);

    /// <summary>A vertex array over one interleaved float buffer (attributes at locations 0, 1, … with these sizes in
    /// floats) and an optional 32-bit index buffer. The data is copied.</summary>
    int VertexArray(ReadOnlySpan<byte> vertices, ReadOnlySpan<byte> indices, int[] floatSizes);

    /// <summary>Deletes a vertex array and its buffers.</summary>
    void DeleteVertexArray(int vertexArray);

    /// <summary>A texture from RGBA bytes, top row first, smoothly filtered and mipmapped.</summary>
    int Texture(ReadOnlySpan<byte> rgba, int width, int height);

    /// <summary>Deletes a texture.</summary>
    void DeleteTexture(int texture);

    /// <summary>Binds a texture to unit 0, where every sampler in the viewer's shaders reads.</summary>
    void BindTexture(int texture);

    void UseProgram(int program);
    void BindVertexArray(int vertexArray);
    void Viewport(int x, int y, int width, int height);
    void ClearColor(float r, float g, float b, float a);
    void Clear(int bits);
    void Enable(int cap);
    void Disable(int cap);
    void DepthFunc(int func);
    void DepthMask(bool write);
    void ColorMask(bool red, bool green, bool blue, bool alpha);
    void CullFace(int face);
    void BlendFunc(int source, int destination);
    void StencilFunc(int func, int reference, int mask);
    void StencilOp(int fail, int depthFail, int pass);
    void PolygonOffset(float factor, float units);
    void Uniform1f(int location, float x);
    void Uniform2f(int location, float x, float y);
    void Uniform3f(int location, float x, float y, float z);
    void Uniform4f(int location, float x, float y, float z, float w);
    void UniformMatrix4(int location, ReadOnlySpan<float> columnMajor);

    /// <summary>Draws <paramref name="count"/> indices of the bound index buffer from index <paramref name="first"/>.</summary>
    void DrawElements(int mode, int count, int first);

    void DrawArrays(int mode, int first, int count);
    int GetError();
}

/// <summary>The OpenGL ES and WebGL2 constants the viewer uses (the same numbers in both).</summary>
public static class Gl
{
    public const int DepthBufferBit = 0x0100, StencilBufferBit = 0x0400, ColorBufferBit = 0x4000;
    public const int Points = 0x0000, Lines = 0x0001, Triangles = 0x0004;
    public const int DepthTest = 0x0B71, CullFace = 0x0B44, PolygonOffsetFill = 0x8037, Blend = 0x0BE2, StencilTest = 0x0B90;
    public const int Less = 0x0201, LessOrEqual = 0x0203, Greater = 0x0204, NotEqual = 0x0205, Always = 0x0207;
    public const int Front = 0x0404, Back = 0x0405;
    public const int Keep = 0x1E00, IncrementWrap = 0x8507, DecrementWrap = 0x8508;
    public const int SourceAlpha = 0x0302, OneMinusSourceAlpha = 0x0303;
}
