using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using Kerf.Swarf.Viewer.Drawing;

namespace Kerf.Swarf.Viewer.Web;

/// <summary>C#'s side of webgl.js: one import a WebGL call.</summary>
internal static partial class Js
{
    public const string Module = "SwarfGl";

    [JSImport("createCanvas", Module)] public static partial JSObject CreateCanvas();

    [JSImport("init", Module)] public static partial string Init(JSObject canvas);
    [JSImport("makeCurrent", Module)] public static partial void MakeCurrent(JSObject canvas);
    [JSImport("resize", Module)] public static partial int Resize(JSObject canvas);
    [JSImport("devicePixelRatio", Module)] public static partial double DevicePixelRatio();

    [JSImport("nextFrame", Module)]
    [return: JSMarshalAs<JSType.Promise<JSType.Number>>]
    public static partial Task<int> NextFrame(JSObject canvas);

    [JSImport("takeEvents", Module)]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    public static partial double[] TakeEvents(JSObject canvas);

    [JSImport("program", Module)] public static partial int Program(string vs, string fs);
    [JSImport("uniformLocation", Module)] public static partial int UniformLocation(int program, string name);

    [JSImport("vertexArray", Module)]
    public static partial int VertexArray([JSMarshalAs<JSType.MemoryView>] Span<byte> vertices,
                                          [JSMarshalAs<JSType.MemoryView>] Span<byte> indices,
                                          [JSMarshalAs<JSType.Array<JSType.Number>>] int[] sizes);


    [JSImport("texture", Module)]
    public static partial int Texture([JSMarshalAs<JSType.MemoryView>] Span<byte> rgba, int width, int height);



    [JSImport("getError", Module)] public static partial int GetError();

    [JSImport("replay", Module)]
    public static partial void Replay(JSObject canvas, [JSMarshalAs<JSType.MemoryView>] Span<byte> commands);
}

/// <summary>
/// <see cref="IGl"/> over WebGL2, through webgl.js (C19, A2). The calls that return nothing are recorded and replayed
/// by webgl.js in one call when the frame ends (<see cref="Flush"/>). In the multithreaded build each call to JavaScript
/// is a round trip to the page's main thread, run there as a task of its own, and the browser may show the canvas
/// between any two: a frame drawn call by call was sometimes shown half drawn (black, once). Replayed in one call, a
/// frame is shown whole, and it's one round trip, not thirty. The calls that return something (made when a mesh or a
/// label is new) flush what was recorded first, so the order is kept.
/// </summary>
internal sealed class BrowserGl(JSObject canvas) : IGl
{
    // The record: an operation's number, then its arguments, as doubles (WebGL's numbers are doubles anyway).
    private double[] _record = new double[4096];
    private int _count;

    private enum Op
    {
        BindTexture = 1, UseProgram, BindVertexArray, Viewport, ClearColor, Clear, Enable, Disable, DepthFunc, DepthMask,
        ColorMask, CullFace, BlendFunc, StencilFunc, StencilOp, PolygonOffset, Uniform1f, Uniform2f, Uniform3f, Uniform4f,
        UniformMatrix4, DrawElements, DrawArrays, DeleteVertexArray, DeleteTexture,
    }

    private void Record(Op op, ReadOnlySpan<double> arguments)
    {
        if (_count + 1 + arguments.Length > _record.Length)
        {
            Array.Resize(ref _record, _record.Length * 2);
        }

        _record[_count++] = (double)op;
        arguments.CopyTo(_record.AsSpan(_count));
        _count += arguments.Length;
    }

    private static double B(bool b) => b ? 1 : 0;

    /// <summary>Replays what was recorded, in one call to webgl.js.</summary>
    public void Flush()
    {
        if (_count > 0)
        {
            Js.Replay(canvas, MemoryMarshal.AsBytes(_record.AsSpan(0, _count)));
            _count = 0;
        }
    }

    // The views are read during the call only (webgl.js copies them), so writable spans over read-only data are safe.
    private static Span<byte> Writable(ReadOnlySpan<byte> s) => MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(s), s.Length);

    public int Program(string vertexShader, string fragmentShader)
    {
        Flush();
        return Js.Program(vertexShader, fragmentShader);
    }

    public int Uniform(int program, string name)
    {
        Flush();
        return Js.UniformLocation(program, name);
    }

    public int VertexArray(ReadOnlySpan<byte> vertices, ReadOnlySpan<byte> indices, int[] floatSizes)
    {
        Flush();
        return Js.VertexArray(Writable(vertices), Writable(indices), floatSizes);
    }

    public int Texture(ReadOnlySpan<byte> rgba, int width, int height)
    {
        Flush();
        return Js.Texture(Writable(rgba), width, height);
    }

    public int GetError()
    {
        Flush();
        return Js.GetError();
    }

    public void DeleteVertexArray(int vertexArray) => Record(Op.DeleteVertexArray, [vertexArray]);
    public void DeleteTexture(int texture) => Record(Op.DeleteTexture, [texture]);
    public void BindTexture(int texture) => Record(Op.BindTexture, [texture]);
    public void UseProgram(int program) => Record(Op.UseProgram, [program]);
    public void BindVertexArray(int vertexArray) => Record(Op.BindVertexArray, [vertexArray]);
    public void Viewport(int x, int y, int width, int height) => Record(Op.Viewport, [x, y, width, height]);
    public void ClearColor(float r, float g, float b, float a) => Record(Op.ClearColor, [r, g, b, a]);
    public void Clear(int bits) => Record(Op.Clear, [bits]);
    public void Enable(int cap) => Record(Op.Enable, [cap]);
    public void Disable(int cap) => Record(Op.Disable, [cap]);
    public void DepthFunc(int func) => Record(Op.DepthFunc, [func]);
    public void DepthMask(bool write) => Record(Op.DepthMask, [B(write)]);
    public void ColorMask(bool red, bool green, bool blue, bool alpha) => Record(Op.ColorMask, [B(red), B(green), B(blue), B(alpha)]);
    public void CullFace(int face) => Record(Op.CullFace, [face]);
    public void BlendFunc(int source, int destination) => Record(Op.BlendFunc, [source, destination]);
    public void StencilFunc(int func, int reference, int mask) => Record(Op.StencilFunc, [func, reference, mask]);
    public void StencilOp(int fail, int depthFail, int pass) => Record(Op.StencilOp, [fail, depthFail, pass]);
    public void PolygonOffset(float factor, float units) => Record(Op.PolygonOffset, [factor, units]);
    public void Uniform1f(int location, float x) => Record(Op.Uniform1f, [location, x]);
    public void Uniform2f(int location, float x, float y) => Record(Op.Uniform2f, [location, x, y]);
    public void Uniform3f(int location, float x, float y, float z) => Record(Op.Uniform3f, [location, x, y, z]);
    public void Uniform4f(int location, float x, float y, float z, float w) => Record(Op.Uniform4f, [location, x, y, z, w]);

    public void UniformMatrix4(int location, ReadOnlySpan<float> columnMajor)
    {
        if (columnMajor.Length != 16)
        {
            throw new ArgumentException($"A 4 × 4 matrix has 16 numbers, not {columnMajor.Length}.", nameof(columnMajor));
        }

        Span<double> arguments = stackalloc double[17];
        arguments[0] = location;
        for (var i = 0; i < 16; i++)
        {
            arguments[i + 1] = columnMajor[i];
        }

        Record(Op.UniformMatrix4, arguments);
    }

    public void DrawElements(int mode, int count, int first) => Record(Op.DrawElements, [mode, count, first]);
    public void DrawArrays(int mode, int first, int count) => Record(Op.DrawArrays, [mode, first, count]);
}
