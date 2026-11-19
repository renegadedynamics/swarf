using Avalonia.OpenGL;
using Kerf.Swarf.Viewer.Drawing;
using static Avalonia.OpenGL.GlConsts;

namespace Kerf.Swarf.Viewer.Desktop;

/// <summary>
/// <see cref="IGl"/> over Avalonia's OpenGL interface: OpenGL ES 3.0 through ANGLE on Windows (C4), desktop OpenGL 3.3
/// or later on a Mac (4.1 core) and wherever else the platform gives desktop OpenGL. What <see cref="GlInterface"/>
/// lacks is loaded with GetProcAddress, as GlInterface loads its own.
/// </summary>
internal sealed unsafe class DesktopGl : IGl
{
    private const int UnsignedInt = 0x1405, Rgba8 = 0x8058, TextureMinFilter = 0x2801, TextureMagFilter = 0x2800;
    private const int TextureWrapS = 0x2802, TextureWrapT = 0x2803, ClampToEdge = 0x812F, Linear = 0x2601, LinearMipmapLinear = 0x2703;

    // GLSL ES 3.00's version line, and desktop GLSL's equivalent: the renderer's shaders are written for ES (C4, and
    // WebGL2), and desktop OpenGL refuses ES shaders on a Mac. Everything else in them is valid GLSL 3.30 too.
    private const string EsVersion = "#version 300 es", DesktopVersion = "#version 330 core";

    /// <summary>GL_PROGRAM_POINT_SIZE: desktop OpenGL ignores a shader's gl_PointSize without it (ES always obeys).</summary>
    private const int ProgramPointSize = 0x8642;

    private readonly GlInterface _gl;
    private readonly delegate* unmanaged<float, float, void> _polygonOffset;
    private readonly delegate* unmanaged<int, float, float, void> _uniform2f;
    private readonly delegate* unmanaged<int, float, float, float, void> _uniform3f;
    private readonly delegate* unmanaged<int, float, float, float, float, void> _uniform4f;
    private readonly delegate* unmanaged<int> _getError;
    private readonly delegate* unmanaged<int, void> _generateMipmap;
    private readonly delegate* unmanaged<byte, byte, byte, byte, void> _colorMask;
    private readonly delegate* unmanaged<int, void> _cullFace;
    private readonly delegate* unmanaged<int, int, void> _blendFunc;
    private readonly delegate* unmanaged<int, int, uint, void> _stencilFunc;
    private readonly delegate* unmanaged<int, int, int, void> _stencilOp;
    private readonly delegate* unmanaged<int, int, int, int, int, void> _renderbufferStorageMultisample;
    private readonly Dictionary<int, (int Vertices, int Indices)> _buffers = [];

    public DesktopGl(GlInterface gl)
    {
        _gl = gl;
        IsDesktopGl = gl.ContextInfo.Version.Type == GlProfileType.OpenGL;
        _polygonOffset = (delegate* unmanaged<float, float, void>)Load("glPolygonOffset");
        _uniform2f = (delegate* unmanaged<int, float, float, void>)Load("glUniform2f");
        _uniform3f = (delegate* unmanaged<int, float, float, float, void>)Load("glUniform3f");
        _uniform4f = (delegate* unmanaged<int, float, float, float, float, void>)Load("glUniform4f");
        _getError = (delegate* unmanaged<int>)Load("glGetError");
        _generateMipmap = (delegate* unmanaged<int, void>)Load("glGenerateMipmap");
        _colorMask = (delegate* unmanaged<byte, byte, byte, byte, void>)Load("glColorMask");
        _cullFace = (delegate* unmanaged<int, void>)Load("glCullFace");
        _blendFunc = (delegate* unmanaged<int, int, void>)Load("glBlendFunc");
        _stencilFunc = (delegate* unmanaged<int, int, uint, void>)Load("glStencilFunc");
        _stencilOp = (delegate* unmanaged<int, int, int, void>)Load("glStencilOp");
        _renderbufferStorageMultisample = (delegate* unmanaged<int, int, int, int, int, void>)Load("glRenderbufferStorageMultisample");
    }

    /// <summary>True for desktop OpenGL, false for OpenGL ES (ANGLE's, for one).</summary>
    public bool IsDesktopGl { get; }

    /// <summary>State every frame needs that the shared renderer can't set, being the same for ES and WebGL2.</summary>
    public void BeginFrame()
    {
        if (IsDesktopGl)
        {
            _gl.Enable(ProgramPointSize);
        }
    }

    private string ForThisGl(string shader) => IsDesktopGl ? ToDesktopGlsl(shader) : shader;

    /// <summary>A GLSL ES 3.00 shader as desktop GLSL 3.30. Loud if a shader ever starts differently: one silently left
    /// unconverted would fail later with a stranger message.</summary>
    internal static string ToDesktopGlsl(string shader)
    {
        var s = shader.TrimStart();
        return s.StartsWith(EsVersion, StringComparison.Ordinal)
            ? DesktopVersion + s[EsVersion.Length..]
            : throw new InvalidOperationException($"A shader doesn't start with \"{EsVersion}\", so it can't be made desktop GLSL.");
    }

    private IntPtr Load(string name)
    {
        var p = _gl.GetProcAddress(name);
        return p != IntPtr.Zero ? p : throw new InvalidOperationException($"OpenGL has no {name}.");
    }

    public int Program(string vertexShader, string fragmentShader)
    {
        var v = _gl.CreateShader(GL_VERTEX_SHADER);
        Check(_gl.CompileShaderAndGetError(v, ForThisGl(vertexShader)), "a vertex shader doesn't compile");
        var f = _gl.CreateShader(GL_FRAGMENT_SHADER);
        Check(_gl.CompileShaderAndGetError(f, ForThisGl(fragmentShader)), "a fragment shader doesn't compile");
        var p = _gl.CreateProgram();
        _gl.AttachShader(p, v);
        _gl.AttachShader(p, f);
        Check(_gl.LinkProgramAndGetError(p), "a program doesn't link");
        _gl.DeleteShader(v);
        _gl.DeleteShader(f);
        return p;
    }

    public int Uniform(int program, string name) => _gl.GetUniformLocationString(program, name);

    public int VertexArray(ReadOnlySpan<byte> vertices, ReadOnlySpan<byte> indices, int[] floatSizes)
    {
        var vao = _gl.GenVertexArray();
        _gl.BindVertexArray(vao);
        var vbo = _gl.GenBuffer();
        _gl.BindBuffer(GL_ARRAY_BUFFER, vbo);
        fixed (byte* p = vertices)
        {
            _gl.BufferData(GL_ARRAY_BUFFER, vertices.Length, (IntPtr)p, GL_STATIC_DRAW);
        }

        var ibo = 0;
        if (!indices.IsEmpty)
        {
            ibo = _gl.GenBuffer();
            _gl.BindBuffer(GL_ELEMENT_ARRAY_BUFFER, ibo);
            fixed (byte* p = indices)
            {
                _gl.BufferData(GL_ELEMENT_ARRAY_BUFFER, indices.Length, (IntPtr)p, GL_STATIC_DRAW);
            }
        }

        var stride = floatSizes.Sum() * 4;
        var offset = 0;
        for (var i = 0; i < floatSizes.Length; i++)
        {
            _gl.EnableVertexAttribArray(i);
            _gl.VertexAttribPointer(i, floatSizes[i], GL_FLOAT, 0, stride, offset);
            offset += floatSizes[i] * 4;
        }

        _gl.BindVertexArray(0);
        _buffers[vao] = (vbo, ibo);
        return vao;
    }

    public void DeleteVertexArray(int vertexArray)
    {
        _gl.DeleteVertexArray(vertexArray);
        if (_buffers.Remove(vertexArray, out var b))
        {
            _gl.DeleteBuffer(b.Vertices);
            if (b.Indices != 0)
            {
                _gl.DeleteBuffer(b.Indices);
            }
        }
    }

    public int Texture(ReadOnlySpan<byte> rgba, int width, int height)
    {
        var texture = _gl.GenTexture();
        _gl.BindTexture(GL_TEXTURE_2D, texture);
        fixed (byte* p = rgba)
        {
            _gl.TexImage2D(GL_TEXTURE_2D, 0, Rgba8, width, height, 0, GL_RGBA, GL_UNSIGNED_BYTE, (IntPtr)p);
        }

        _generateMipmap(GL_TEXTURE_2D);
        _gl.TexParameteri(GL_TEXTURE_2D, TextureMinFilter, LinearMipmapLinear);
        _gl.TexParameteri(GL_TEXTURE_2D, TextureMagFilter, Linear);
        _gl.TexParameteri(GL_TEXTURE_2D, TextureWrapS, ClampToEdge);
        _gl.TexParameteri(GL_TEXTURE_2D, TextureWrapT, ClampToEdge);
        return texture;
    }

    public void DeleteTexture(int texture) => _gl.DeleteTexture(texture);

    public void BindTexture(int texture)
    {
        _gl.ActiveTexture(GL_TEXTURE0);
        _gl.BindTexture(GL_TEXTURE_2D, texture);
    }

    public void UseProgram(int program) => _gl.UseProgram(program);
    public void BindVertexArray(int vertexArray) => _gl.BindVertexArray(vertexArray);
    public void Viewport(int x, int y, int width, int height) => _gl.Viewport(x, y, width, height);
    public void ClearColor(float r, float g, float b, float a) => _gl.ClearColor(r, g, b, a);
    public void Clear(int bits) => _gl.Clear(bits);
    public void Enable(int cap) => _gl.Enable(cap);
    public void Disable(int cap) => _gl.Disable(cap);
    public void DepthFunc(int func) => _gl.DepthFunc(func);
    public void DepthMask(bool write) => _gl.DepthMask(write ? 1 : 0);
    public void ColorMask(bool red, bool green, bool blue, bool alpha) => _colorMask(B(red), B(green), B(blue), B(alpha));
    public void CullFace(int face) => _cullFace(face);
    public void BlendFunc(int source, int destination) => _blendFunc(source, destination);
    public void StencilFunc(int func, int reference, int mask) => _stencilFunc(func, reference, (uint)mask);
    public void StencilOp(int fail, int depthFail, int pass) => _stencilOp(fail, depthFail, pass);
    private static byte B(bool b) => b ? (byte)1 : (byte)0;
    public void PolygonOffset(float factor, float units) => _polygonOffset(factor, units);
    public void Uniform1f(int location, float x) => _gl.Uniform1f(location, x);
    public void Uniform2f(int location, float x, float y) => _uniform2f(location, x, y);
    public void Uniform3f(int location, float x, float y, float z) => _uniform3f(location, x, y, z);
    public void Uniform4f(int location, float x, float y, float z, float w) => _uniform4f(location, x, y, z, w);

    public void UniformMatrix4(int location, ReadOnlySpan<float> columnMajor)
    {
        fixed (float* m = columnMajor)
        {
            _gl.UniformMatrix4fv(location, 1, false, m);
        }
    }

    // 32-bit indices: OpenGL ES 3.0 and WebGL2 have them without an extension.
    public void DrawElements(int mode, int count, int first) => _gl.DrawElements(mode, count, UnsignedInt, (IntPtr)(first * 4));
    public void DrawArrays(int mode, int first, int count) => _gl.DrawArrays(mode, first, count);
    public int GetError() => _getError();

    /// <summary>Multisampled storage for the bound renderbuffer (the viewer's own framebuffer).</summary>
    public void RenderbufferStorageMultisample(int samples, int format, int width, int height) =>
        _renderbufferStorageMultisample(GL_RENDERBUFFER, samples, format, width, height);

    public static int ColourFormat => Rgba8;

    private static void Check(string? error, string what)
    {
        if (!string.IsNullOrEmpty(error))
        {
            throw new InvalidOperationException($"{what}: {error}");
        }
    }
}
