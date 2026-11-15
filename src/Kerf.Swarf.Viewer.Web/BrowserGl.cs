using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using Kerf.Swarf.Viewer.Drawing;

namespace Kerf.Swarf.Viewer.Web;

/// <summary>C#'s side of webgl.js: one import a WebGL call.</summary>
internal static partial class Js
{
    public const string Module = "SwarfGl";

    [JSImport("createCanvas", Module)]
    public static partial JSObject CreateCanvas(
        [JSMarshalAs<JSType.Function<JSType.Number, JSType.Number, JSType.Number>>] Action<int, double, double> onPointer,
        [JSMarshalAs<JSType.Function<JSType.Number, JSType.Number, JSType.Number>>] Action<double, double, double> onWheel);

    [JSImport("init", Module)] public static partial string Init(JSObject canvas);
    [JSImport("makeCurrent", Module)] public static partial void MakeCurrent(JSObject canvas);
    [JSImport("resize", Module)] public static partial int Resize(JSObject canvas);
    [JSImport("devicePixelRatio", Module)] public static partial double DevicePixelRatio();

    [JSImport("startLoop", Module)]
    public static partial void StartLoop(JSObject canvas, [JSMarshalAs<JSType.Function>] Action onFrame);

    [JSImport("program", Module)] public static partial int Program(string vs, string fs);
    [JSImport("uniformLocation", Module)] public static partial int UniformLocation(int program, string name);

    [JSImport("vertexArray", Module)]
    public static partial int VertexArray([JSMarshalAs<JSType.MemoryView>] Span<byte> vertices,
                                          [JSMarshalAs<JSType.MemoryView>] Span<byte> indices,
                                          [JSMarshalAs<JSType.Array<JSType.Number>>] int[] sizes);

    [JSImport("deleteVertexArray", Module)] public static partial void DeleteVertexArray(int vao);

    [JSImport("texture", Module)]
    public static partial int Texture([JSMarshalAs<JSType.MemoryView>] Span<byte> rgba, int width, int height);

    [JSImport("bindTexture", Module)] public static partial void BindTexture(int texture);
    [JSImport("useProgram", Module)] public static partial void UseProgram(int program);
    [JSImport("bindVertexArray", Module)] public static partial void BindVertexArray(int vao);
    [JSImport("viewport", Module)] public static partial void Viewport(int x, int y, int w, int h);
    [JSImport("clearColor", Module)] public static partial void ClearColor(double r, double g, double b, double a);
    [JSImport("clear", Module)] public static partial void Clear(int bits);
    [JSImport("enable", Module)] public static partial void Enable(int cap);
    [JSImport("disable", Module)] public static partial void Disable(int cap);
    [JSImport("depthFunc", Module)] public static partial void DepthFunc(int f);
    [JSImport("depthMask", Module)] public static partial void DepthMask(bool write);
    [JSImport("colorMask", Module)] public static partial void ColorMask(bool r, bool g, bool b, bool a);
    [JSImport("cullFace", Module)] public static partial void CullFace(int face);
    [JSImport("blendFunc", Module)] public static partial void BlendFunc(int source, int destination);
    [JSImport("stencilFunc", Module)] public static partial void StencilFunc(int func, int reference, int mask);
    [JSImport("stencilOp", Module)] public static partial void StencilOp(int fail, int depthFail, int pass);
    [JSImport("polygonOffset", Module)] public static partial void PolygonOffset(double factor, double units);
    [JSImport("uniform1f", Module)] public static partial void Uniform1f(int location, double x);
    [JSImport("uniform2f", Module)] public static partial void Uniform2f(int location, double x, double y);
    [JSImport("uniform3f", Module)] public static partial void Uniform3f(int location, double x, double y, double z);
    [JSImport("uniform4f", Module)] public static partial void Uniform4f(int location, double x, double y, double z, double w);

    [JSImport("uniformMatrix4fv", Module)]
    public static partial void UniformMatrix4fv(int location, [JSMarshalAs<JSType.MemoryView>] Span<byte> m);

    [JSImport("drawElements", Module)] public static partial void DrawElements(int mode, int count, int first);
    [JSImport("drawArrays", Module)] public static partial void DrawArrays(int mode, int first, int count);
    [JSImport("getError", Module)] public static partial int GetError();
}

/// <summary><see cref="IGl"/> over WebGL2, through webgl.js (C19, A2).</summary>
internal sealed class BrowserGl : IGl
{
    // The views are read during the call only (webgl.js copies them), so writable spans over read-only data are safe.
    private static Span<byte> Writable(ReadOnlySpan<byte> s) => MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(s), s.Length);

    public int Program(string vertexShader, string fragmentShader) => Js.Program(vertexShader, fragmentShader);
    public int Uniform(int program, string name) => Js.UniformLocation(program, name);

    public int VertexArray(ReadOnlySpan<byte> vertices, ReadOnlySpan<byte> indices, int[] floatSizes) =>
        Js.VertexArray(Writable(vertices), Writable(indices), floatSizes);

    public void DeleteVertexArray(int vertexArray) => Js.DeleteVertexArray(vertexArray);
    public int Texture(ReadOnlySpan<byte> rgba, int width, int height) => Js.Texture(Writable(rgba), width, height);
    public void BindTexture(int texture) => Js.BindTexture(texture);
    public void UseProgram(int program) => Js.UseProgram(program);
    public void BindVertexArray(int vertexArray) => Js.BindVertexArray(vertexArray);
    public void Viewport(int x, int y, int width, int height) => Js.Viewport(x, y, width, height);
    public void ClearColor(float r, float g, float b, float a) => Js.ClearColor(r, g, b, a);
    public void Clear(int bits) => Js.Clear(bits);
    public void Enable(int cap) => Js.Enable(cap);
    public void Disable(int cap) => Js.Disable(cap);
    public void DepthFunc(int func) => Js.DepthFunc(func);
    public void DepthMask(bool write) => Js.DepthMask(write);
    public void ColorMask(bool red, bool green, bool blue, bool alpha) => Js.ColorMask(red, green, blue, alpha);
    public void CullFace(int face) => Js.CullFace(face);
    public void BlendFunc(int source, int destination) => Js.BlendFunc(source, destination);
    public void StencilFunc(int func, int reference, int mask) => Js.StencilFunc(func, reference, mask);
    public void StencilOp(int fail, int depthFail, int pass) => Js.StencilOp(fail, depthFail, pass);
    public void PolygonOffset(float factor, float units) => Js.PolygonOffset(factor, units);
    public void Uniform1f(int location, float x) => Js.Uniform1f(location, x);
    public void Uniform2f(int location, float x, float y) => Js.Uniform2f(location, x, y);
    public void Uniform3f(int location, float x, float y, float z) => Js.Uniform3f(location, x, y, z);
    public void Uniform4f(int location, float x, float y, float z, float w) => Js.Uniform4f(location, x, y, z, w);

    public void UniformMatrix4(int location, ReadOnlySpan<float> columnMajor) =>
        Js.UniformMatrix4fv(location, Writable(MemoryMarshal.AsBytes(columnMajor)));

    public void DrawElements(int mode, int count, int first) => Js.DrawElements(mode, count, first);
    public void DrawArrays(int mode, int first, int count) => Js.DrawArrays(mode, first, count);
    public int GetError() => Js.GetError();
}
