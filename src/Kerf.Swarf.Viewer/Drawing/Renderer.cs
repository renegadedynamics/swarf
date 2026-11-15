using System.Numerics;
using System.Runtime.InteropServices;
using Kerf.Swarf.Scene;

namespace Kerf.Swarf.Viewer.Drawing;

/// <summary>The viewer's colours, RGB from 0 to 1. Defaults until the app's design tokens (C16) set them.</summary>
public sealed record ViewerColours
{
    public Vector3 Background { get; init; } = new(0.96f, 0.965f, 0.97f);
    public Vector3 Face { get; init; } = new(0.62f, 0.68f, 0.76f);
    public Vector3 Edge { get; init; } = new(0.12f, 0.14f, 0.18f);

    /// <summary>The one accent (C16): what the host highlights, such as the selection.</summary>
    public Vector3 Accent { get; init; } = new(0.96f, 0.45f, 0.08f);

    /// <summary>What the cursor is over.</summary>
    public Vector3 Hover { get; init; } = new(1.0f, 0.72f, 0.42f);

    public Vector3 Pivot { get; init; } = new(0.85f, 0.15f, 0.1f);
    public Vector3 CubeFace { get; init; } = new(0.88f, 0.9f, 0.93f);
    public Vector3 CubeText { get; init; } = new(0.25f, 0.28f, 0.33f);
}

/// <summary>The toolbar near the selection, as one frame draws it: its buttons, where they are, which is hovered.</summary>
public sealed record ToolbarFrame(IReadOnlyList<ToolbarItem> Items, PixelRect Bar, PixelRect[] Buttons, int? Hovered);

/// <summary>Everything one frame shows.</summary>
public sealed record FrameState(
    SceneModel Scene,
    Camera Camera,
    int Width,
    int Height,
    double Scale,
    IReadOnlySet<ElementRef> Highlighted,
    ElementRef? Hovered,
    IReadOnlySet<string> Hidden,
    Vector3? Pivot,
    Vector3? CubeHover,
    ViewerColours Colours)
{
    public ToolbarFrame? Toolbar { get; init; }
}

/// <summary>
/// Draws frames through <see cref="IGl"/>: shaded faces, edges over them, the hovered and highlighted elements, the
/// orbit's pivot and the view cube. GLSL ES 3.00 only, so the same shaders run on the desktop (OpenGL ES through ANGLE)
/// and in the browser (WebGL2). Keeps each scene item on the GPU until it leaves the scene.
/// </summary>
public sealed class Renderer
{
    private const string MeshVs = """
        #version 300 es
        layout(location = 0) in vec3 position;
        layout(location = 1) in vec3 normal;
        uniform mat4 mvp;
        uniform mat4 view;
        out vec3 n;
        void main() {
            gl_Position = mvp * vec4(position, 1.0);
            n = mat3(view) * normal;
        }
        """;

    private const string MeshFs = """
        #version 300 es
        precision mediump float;
        in vec3 n;
        uniform vec3 colour;
        out vec4 o;
        void main() {
            // A light over the viewer's shoulder, in view space; both sides lit, so an open shell still reads.
            vec3 l = normalize(vec3(0.3, 0.5, 1.0));
            float d = abs(dot(normalize(n), l));
            o = vec4(colour * (0.35 + 0.65 * d), 1.0);
        }
        """;

    private const string LineVs = """
        #version 300 es
        layout(location = 0) in vec3 position;
        uniform mat4 mvp;
        void main() { gl_Position = mvp * vec4(position, 1.0); }
        """;

    private const string LineFs = """
        #version 300 es
        precision mediump float;
        uniform vec4 colour;
        out vec4 o;
        void main() { o = colour; }
        """;

    // Lines of any width: WebGL draws GL lines one pixel wide, so each segment is a quad, widened across the screen.
    private const string ThickVs = """
        #version 300 es
        layout(location = 0) in vec3 a;
        layout(location = 1) in vec3 b;
        layout(location = 2) in vec2 corner;   // x: 0 at a, 1 at b; y: which side, -1 or 1
        layout(location = 3) in vec3 colour;
        uniform mat4 mvp;
        uniform vec2 viewport;
        uniform float width;
        uniform vec3 tint;
        out vec3 c;
        void main() {
            vec4 ca = mvp * vec4(a, 1.0);
            vec4 cb = mvp * vec4(b, 1.0);
            vec2 half_ = viewport * 0.5;
            vec2 d = cb.xy / cb.w * half_ - ca.xy / ca.w * half_;
            float len = length(d);
            vec2 along = len > 1e-4 ? d / len : vec2(1.0, 0.0);
            vec2 across = vec2(-along.y, along.x);
            vec4 p = corner.x < 0.5 ? ca : cb;
            // Out to the side, and a little past each end so neighbouring segments join.
            p.xy += (across * corner.y + along * (corner.x * 2.0 - 1.0)) * width * 0.5 / half_ * p.w;
            p.z -= 0.002 * p.w;   // in front of the faces the edge lies on, and of its own thin line
            gl_Position = p;
            c = colour * tint;
        }
        """;

    private const string ColourFs = """
        #version 300 es
        precision mediump float;
        in vec3 c;
        out vec4 o;
        void main() { o = vec4(c, 1.0); }
        """;

    private const string PointVs = """
        #version 300 es
        layout(location = 0) in vec3 position;
        layout(location = 1) in vec3 colour;
        uniform mat4 mvp;
        uniform float size;
        out vec3 c;
        void main() {
            vec4 p = mvp * vec4(position, 1.0);
            p.z -= 0.001 * p.w;
            gl_Position = p;
            gl_PointSize = size;
            c = colour;
        }
        """;

    private const string PointFs = """
        #version 300 es
        precision mediump float;
        in vec3 c;
        out vec4 o;
        void main() {
            if (length(gl_PointCoord - vec2(0.5)) > 0.5) discard;   // round dots
            o = vec4(c, 1.0);
        }
        """;

    private const string CubeVs = """
        #version 300 es
        layout(location = 0) in vec3 position;
        layout(location = 1) in vec3 normal;
        layout(location = 2) in float region;
        layout(location = 3) in vec2 uv;
        uniform mat4 mvp;
        uniform mat4 view;
        uniform float hovered;
        out vec3 n;
        out float highlight;
        out vec2 t;
        void main() {
            gl_Position = mvp * vec4(position, 1.0);
            n = mat3(view) * normal;
            highlight = abs(region - hovered) < 0.5 ? 1.0 : 0.0;
            t = uv;
        }
        """;

    private const string CubeFs = """
        #version 300 es
        precision mediump float;
        in vec3 n;
        in float highlight;
        in vec2 t;
        uniform sampler2D labels;
        uniform float labelled;
        uniform vec3 face;
        uniform vec3 accent;
        uniform vec3 text;
        out vec4 o;
        void main() {
            float d = abs(dot(normalize(n), normalize(vec3(0.3, 0.5, 1.0))));
            vec3 c = mix(face, accent, highlight * 0.85) * (0.8 + 0.2 * d);
            c = mix(c, text, texture(labels, t).a * labelled);
            o = vec4(c, 1.0);
        }
        """;

    // Flat rounded rectangles in pixels, optionally with a label from a texture: the toolbar's bar and buttons.
    private const string OverlayVs = """
        #version 300 es
        layout(location = 0) in vec2 corner;
        uniform vec4 rect;      // x, y, width, height in pixels, origin top left
        uniform vec4 uvRect;    // the label's cell in the texture
        uniform vec2 viewport;
        out vec2 uv;
        out vec2 local;
        void main() {
            vec2 p = rect.xy + corner * rect.zw;
            local = corner * rect.zw;
            uv = mix(uvRect.xy, uvRect.zw, corner);
            gl_Position = vec4(p.x / viewport.x * 2.0 - 1.0, 1.0 - p.y / viewport.y * 2.0, 0.0, 1.0);
        }
        """;

    private const string OverlayFs = """
        #version 300 es
        precision highp float;   // "rect" is shared with the vertex shader, and WebGL insists the precisions match
        in vec2 uv;
        in vec2 local;
        uniform vec4 rect;
        uniform float radius;
        uniform vec3 colour;
        uniform vec3 text;
        uniform float textured;
        uniform sampler2D labels;
        out vec4 o;
        void main() {
            vec2 half_ = rect.zw * 0.5;
            vec2 q = abs(local - half_) - (half_ - vec2(radius));
            if (length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - radius > 0.0) discard;   // outside the rounded corners
            float a = textured > 0.5 ? texture(labels, uv).a : 0.0;
            o = vec4(mix(colour, text, a), 1.0);
        }
        """;

    /// <summary>Floats a vertex in a thick-line buffer: a, b, corner, colour.</summary>
    private const int ThickStride = 11;

    private sealed record GpuItem(SceneItem Item, int Faces, int Edges);

    private readonly IGl _gl;
    private readonly Dictionary<SceneItem, GpuItem> _items = new(ReferenceEqualityComparer.Instance);
    private readonly float[] _m = new float[16];
    private int _mesh, _uMeshMvp, _uMeshView, _uMeshColour;
    private int _line, _uLineMvp, _uLineColour;
    private int _thick, _uThickMvp, _uThickViewport, _uThickWidth, _uThickTint;
    private int _point, _uPointMvp, _uPointSize;
    private int _cube, _uCubeMvp, _uCubeView, _uCubeHovered, _uCubeLabelled, _uCubeFace, _uCubeAccent, _uCubeText;
    private int _cubeMesh, _cubeOutline, _cubeVertexCount, _cubeOutlineCount, _labels;
    private int _marker;
    private int _overlay, _uOverlayRect, _uOverlayUv, _uOverlayViewport, _uOverlayRadius, _uOverlayColour, _uOverlayText, _uOverlayTextured, _quad;
    private readonly LabelArtist? _labelArtist;
    private readonly Dictionary<string, int> _toolbarLabels = [];

    // The hovered and highlighted edges and vertices, rebuilt when what they show changes.
    private int _overlayLines, _overlayLineCount, _overlayPoints, _overlayPointCount;
    private object? _overlayKey;

    /// <summary>Compiles the shaders and makes the fixed geometry. <paramref name="labels"/> draws the view cube's
    /// names (none: an unlabelled cube).</summary>
    public Renderer(IGl gl, LabelArtist? labels)
    {
        _gl = gl;
        _mesh = gl.Program(MeshVs, MeshFs);
        (_uMeshMvp, _uMeshView, _uMeshColour) = (gl.Uniform(_mesh, "mvp"), gl.Uniform(_mesh, "view"), gl.Uniform(_mesh, "colour"));
        _line = gl.Program(LineVs, LineFs);
        (_uLineMvp, _uLineColour) = (gl.Uniform(_line, "mvp"), gl.Uniform(_line, "colour"));
        _thick = gl.Program(ThickVs, ColourFs);
        (_uThickMvp, _uThickViewport, _uThickWidth, _uThickTint) =
            (gl.Uniform(_thick, "mvp"), gl.Uniform(_thick, "viewport"), gl.Uniform(_thick, "width"), gl.Uniform(_thick, "tint"));
        _point = gl.Program(PointVs, PointFs);
        (_uPointMvp, _uPointSize) = (gl.Uniform(_point, "mvp"), gl.Uniform(_point, "size"));
        _cube = gl.Program(CubeVs, CubeFs);
        (_uCubeMvp, _uCubeView, _uCubeHovered) = (gl.Uniform(_cube, "mvp"), gl.Uniform(_cube, "view"), gl.Uniform(_cube, "hovered"));
        (_uCubeLabelled, _uCubeFace, _uCubeAccent, _uCubeText) =
            (gl.Uniform(_cube, "labelled"), gl.Uniform(_cube, "face"), gl.Uniform(_cube, "accent"), gl.Uniform(_cube, "text"));

        var cube = ViewCube.Mesh();
        _cubeMesh = gl.VertexArray(Bytes(cube), [], [3, 3, 1, 2]);
        _cubeVertexCount = cube.Length / ViewCube.MeshStride;
        var outline = ViewCube.Outline();
        _cubeOutline = gl.VertexArray(Bytes(outline), [], [3]);
        _cubeOutlineCount = outline.Length / 3;
        if (labels is not null)
        {
            var (rgba, width, height) = labels(ViewCube.Faces.Select(f => f.Name).ToArray(), 128, 128);
            _labels = gl.Texture(rgba, width, height);
        }

        // The pivot marker: three unit axis lines through the origin, white, then placed, sized and tinted each frame.
        var marker = new List<float>();
        foreach (var axis in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
        {
            AddThick(marker, -axis, axis, Vector3.One);
        }

        _marker = gl.VertexArray(Bytes([.. marker]), [], [3, 3, 2, 3]);

        _overlay = gl.Program(OverlayVs, OverlayFs);
        (_uOverlayRect, _uOverlayUv, _uOverlayViewport, _uOverlayRadius) =
            (gl.Uniform(_overlay, "rect"), gl.Uniform(_overlay, "uvRect"), gl.Uniform(_overlay, "viewport"), gl.Uniform(_overlay, "radius"));
        (_uOverlayColour, _uOverlayText, _uOverlayTextured) = (gl.Uniform(_overlay, "colour"), gl.Uniform(_overlay, "text"), gl.Uniform(_overlay, "textured"));
        _quad = gl.VertexArray(Bytes([0, 0, 1, 0, 1, 1, 0, 0, 1, 1, 0, 1]), [], [2]);
        _labelArtist = labels;
        Check("setting up");
    }

    /// <summary>Uploads the scene's new items and frees the ones it no longer has.</summary>
    public void Sync(SceneModel scene)
    {
        var current = scene.Items.ToHashSet(ReferenceEqualityComparer.Instance);
        foreach (var gone in _items.Keys.Where(k => !current.Contains(k)).ToList())
        {
            var g = _items[gone];
            _gl.DeleteVertexArray(g.Faces);
            if (g.Edges != 0)
            {
                _gl.DeleteVertexArray(g.Edges);
            }

            _items.Remove(gone);
        }

        var added = false;
        foreach (var item in scene.Items)
        {
            if (!_items.ContainsKey(item))
            {
                var faces = _gl.VertexArray(Bytes(item.Vertices), MemoryMarshal.AsBytes(item.Indices.AsSpan()), [3, 3]);
                var edges = item.SegmentCount > 0 ? _gl.VertexArray(Bytes(item.EdgePoints), [], [3]) : 0;
                _items[item] = new GpuItem(item, faces, edges);
                added = true;
            }
        }

        if (added)
        {
            Check("uploading the scene");
        }
    }

    public void Draw(FrameState s)
    {
        Sync(s.Scene);
        var c = s.Colours;
        _gl.Viewport(0, 0, s.Width, s.Height);
        _gl.ClearColor(c.Background.X, c.Background.Y, c.Background.Z, 1);
        _gl.Clear(Gl.ColorBufferBit | Gl.DepthBufferBit | Gl.StencilBufferBit);
        _gl.Enable(Gl.DepthTest);
        _gl.DepthFunc(Gl.LessOrEqual);
        _gl.DepthMask(true);

        var view = s.Camera.View();
        var mvp = view * s.Camera.Projection((float)s.Width / s.Height, s.Scene.Bounds);
        var shown = s.Scene.Items.Where(i => !s.Hidden.Contains(i.Id)).Select(i => _items[i]).ToList();

        // Faces, pushed back a little so the edges drawn over them win the depth test; then the hovered and highlighted
        // faces drawn again over themselves (the same triangles give the same depths) in their colours.
        _gl.Enable(Gl.PolygonOffsetFill);
        _gl.PolygonOffset(1, 1);
        _gl.UseProgram(_mesh);
        _gl.UniformMatrix4(_uMeshMvp, Columns(mvp));
        _gl.UniformMatrix4(_uMeshView, Columns(view));
        Colour3(_uMeshColour, c.Face);
        foreach (var g in shown)
        {
            _gl.BindVertexArray(g.Faces);
            _gl.DrawElements(Gl.Triangles, g.Item.Indices.Length, 0);
        }

        foreach (var (element, colour) in Emphasised(s, ElementKind.Face))
        {
            var g = shown.FirstOrDefault(x => x.Item.Id == element.Item);
            if (g is not null && element.Index < g.Item.FaceCount)
            {
                Colour3(_uMeshColour, colour);
                _gl.BindVertexArray(g.Faces);
                var first = g.Item.FaceTriangles[element.Index];
                _gl.DrawElements(Gl.Triangles, (g.Item.FaceTriangles[element.Index + 1] - first) * 3, first * 3);
            }
        }

        _gl.Disable(Gl.PolygonOffsetFill);

        _gl.UseProgram(_line);
        _gl.UniformMatrix4(_uLineMvp, Columns(mvp));
        _gl.Uniform4f(_uLineColour, c.Edge.X, c.Edge.Y, c.Edge.Z, 1);
        foreach (var g in shown.Where(g => g.Edges != 0))
        {
            _gl.BindVertexArray(g.Edges);
            _gl.DrawArrays(Gl.Lines, 0, g.Item.SegmentCount * 2);
        }

        UpdateOverlay(s, shown);
        if (_overlayLineCount > 0)
        {
            _gl.UseProgram(_thick);
            _gl.UniformMatrix4(_uThickMvp, Columns(mvp));
            _gl.Uniform2f(_uThickViewport, s.Width, s.Height);
            _gl.Uniform1f(_uThickWidth, (float)(3 * s.Scale));
            Colour3(_uThickTint, Vector3.One);
            _gl.BindVertexArray(_overlayLines);
            _gl.DrawArrays(Gl.Triangles, 0, _overlayLineCount);
        }

        if (_overlayPointCount > 0)
        {
            _gl.UseProgram(_point);
            _gl.UniformMatrix4(_uPointMvp, Columns(mvp));
            _gl.Uniform1f(_uPointSize, (float)(9 * s.Scale));
            _gl.BindVertexArray(_overlayPoints);
            _gl.DrawArrays(Gl.Points, 0, _overlayPointCount);
        }

        if (s.Pivot is { } pivot)
        {
            // A constant size on screen (20 px each way), drawn over everything.
            var size = Vector3.Dot(pivot - s.Camera.Eye, s.Camera.Forward) * 2 * MathF.Tan(Camera.FieldOfView / 2) / s.Height * (float)(20 * s.Scale);
            var model = Matrix4x4.CreateScale(size) * Matrix4x4.CreateTranslation(pivot);
            _gl.Disable(Gl.DepthTest);
            _gl.UseProgram(_thick);
            _gl.UniformMatrix4(_uThickMvp, Columns(model * mvp));
            _gl.Uniform2f(_uThickViewport, s.Width, s.Height);
            _gl.Uniform1f(_uThickWidth, (float)(2 * s.Scale));
            Colour3(_uThickTint, c.Pivot);
            _gl.BindVertexArray(_marker);
            _gl.DrawArrays(Gl.Triangles, 0, 18);
            _gl.Enable(Gl.DepthTest);
        }

        DrawCube(s, view);
        if (s.Toolbar is { } toolbar)
        {
            DrawToolbar(s, toolbar);
        }

        _gl.BindVertexArray(0);
    }

    private void DrawCube(FrameState s, Matrix4x4 view)
    {
        var (left, top, side) = ViewCube.Rect(s.Width, s.Scale);
        if (side < 8 || left < 0)
        {
            return; // no room
        }

        var c = s.Colours;
        _gl.Clear(Gl.DepthBufferBit);
        _gl.Viewport(left, s.Height - top - side, side, side);
        var mvp = ViewCube.ViewProjection(s.Camera);
        _gl.Enable(Gl.PolygonOffsetFill);
        _gl.PolygonOffset(1, 1);
        _gl.UseProgram(_cube);
        _gl.UniformMatrix4(_uCubeMvp, Columns(mvp));
        _gl.UniformMatrix4(_uCubeView, Columns(view));
        _gl.Uniform1f(_uCubeHovered, s.CubeHover is { } r ? ViewCube.Number(r) : -1);
        _gl.Uniform1f(_uCubeLabelled, _labels != 0 ? 1 : 0);
        Colour3(_uCubeFace, c.CubeFace);
        Colour3(_uCubeAccent, c.Hover);
        Colour3(_uCubeText, c.CubeText);
        _gl.BindTexture(_labels);
        _gl.BindVertexArray(_cubeMesh);
        _gl.DrawArrays(Gl.Triangles, 0, _cubeVertexCount);
        _gl.Disable(Gl.PolygonOffsetFill);
        _gl.UseProgram(_line);
        _gl.UniformMatrix4(_uLineMvp, Columns(mvp));
        _gl.Uniform4f(_uLineColour, c.CubeText.X, c.CubeText.Y, c.CubeText.Z, 1);
        _gl.BindVertexArray(_cubeOutline);
        _gl.DrawArrays(Gl.Lines, 0, _cubeOutlineCount);
        _gl.Viewport(0, 0, s.Width, s.Height);
    }

    private void DrawToolbar(FrameState s, ToolbarFrame toolbar)
    {
        var c = s.Colours;
        var labels = ToolbarLabels(toolbar.Items);
        _gl.Disable(Gl.DepthTest);
        _gl.UseProgram(_overlay);
        _gl.Uniform2f(_uOverlayViewport, s.Width, s.Height);
        _gl.BindVertexArray(_quad);
        _gl.BindTexture(labels);
        var radius = (float)(Viewer.Toolbar.Radius * s.Scale);

        void Rect(PixelRect r, Vector3 colour, int cell)
        {
            _gl.Uniform4f(_uOverlayRect, r.X, r.Y, r.Width, r.Height);
            _gl.Uniform1f(_uOverlayRadius, Math.Min(radius, Math.Min(r.Width, r.Height) / 2));
            Colour3(_uOverlayColour, colour);
            Colour3(_uOverlayText, c.CubeText);
            _gl.Uniform1f(_uOverlayTextured, cell >= 0 && labels != 0 ? 1 : 0);
            var n = toolbar.Items.Count;
            _gl.Uniform4f(_uOverlayUv, cell < 0 ? 0 : (float)cell / n, 0, cell < 0 ? 0 : (float)(cell + 1) / n, 1);
            _gl.DrawArrays(Gl.Triangles, 0, 6);
        }

        // A one-pixel edge, the bar, then the buttons.
        var bar = toolbar.Bar;
        var px = (float)s.Scale;
        Rect(bar with { X = bar.X - px, Y = bar.Y - px, Width = bar.Width + 2 * px, Height = bar.Height + 2 * px }, Vector3.Lerp(c.CubeFace, c.CubeText, 0.35f), -1);
        Rect(bar, c.CubeFace, -1);
        for (var i = 0; i < toolbar.Buttons.Length; i++)
        {
            Rect(toolbar.Buttons[i], toolbar.Hovered == i ? c.Hover : Vector3.Lerp(c.CubeFace, Vector3.One, 0.5f), i);
        }

        _gl.Enable(Gl.DepthTest);
    }

    /// <summary>The toolbar's labels as a texture, one cell a button, made once for each set of labels.</summary>
    private int ToolbarLabels(IReadOnlyList<ToolbarItem> items)
    {
        if (_labelArtist is null)
        {
            return 0;
        }

        var key = string.Join("\u0001", items.Select(i => i.Label));
        if (!_toolbarLabels.TryGetValue(key, out var texture))
        {
            var (rgba, width, height) = _labelArtist(items.Select(i => i.Label).ToArray(), 256, 72);
            texture = _gl.Texture(rgba, width, height);
            _toolbarLabels[key] = texture;
        }

        return texture;
    }

    /// <summary>The highlighted elements of a kind in the accent, then the hovered one (unless it is highlighted).</summary>
    private static IEnumerable<(ElementRef Element, Vector3 Colour)> Emphasised(FrameState s, ElementKind kind)
    {
        foreach (var e in s.Highlighted)
        {
            if (e.Kind == kind)
            {
                yield return (e, s.Colours.Accent);
            }
        }

        if (s.Hovered is { } h && h.Kind == kind && !s.Highlighted.Contains(h))
        {
            yield return (h, s.Colours.Hover);
        }
    }

    private void UpdateOverlay(FrameState s, List<GpuItem> shown)
    {
        var key = (s.Scene, s.Highlighted, s.Hovered, s.Hidden, s.Colours);
        if (Equals(key, _overlayKey))
        {
            return;
        }

        _overlayKey = key;
        if (_overlayLines != 0)
        {
            _gl.DeleteVertexArray(_overlayLines);
            (_overlayLines, _overlayLineCount) = (0, 0);
        }

        if (_overlayPoints != 0)
        {
            _gl.DeleteVertexArray(_overlayPoints);
            (_overlayPoints, _overlayPointCount) = (0, 0);
        }

        var lines = new List<float>();
        foreach (var (e, colour) in Emphasised(s, ElementKind.Edge))
        {
            var item = shown.FirstOrDefault(g => g.Item.Id == e.Item)?.Item;
            if (item is not null && e.Index < item.EdgeCount)
            {
                for (var seg = item.EdgeSegments[e.Index]; seg < item.EdgeSegments[e.Index + 1]; seg++)
                {
                    AddThick(lines, item.EdgePoint(2 * seg), item.EdgePoint(2 * seg + 1), colour);
                }
            }
        }

        var points = new List<float>();
        foreach (var (e, colour) in Emphasised(s, ElementKind.Vertex))
        {
            var item = shown.FirstOrDefault(g => g.Item.Id == e.Item)?.Item;
            if (item is not null && e.Index < item.VertexCount)
            {
                var p = item.Points[e.Index];
                points.AddRange([p.X, p.Y, p.Z, colour.X, colour.Y, colour.Z]);
            }
        }

        if (lines.Count > 0)
        {
            _overlayLines = _gl.VertexArray(Bytes([.. lines]), [], [3, 3, 2, 3]);
            _overlayLineCount = lines.Count / ThickStride;
        }

        if (points.Count > 0)
        {
            _overlayPoints = _gl.VertexArray(Bytes([.. points]), [], [3, 3]);
            _overlayPointCount = points.Count / 6;
        }
    }

    /// <summary>A segment as two triangles for the thick-line shader.</summary>
    private static void AddThick(List<float> data, Vector3 a, Vector3 b, Vector3 colour)
    {
        foreach (var (along, side) in new[] { (0f, -1f), (1f, -1f), (1f, 1f), (0f, -1f), (1f, 1f), (0f, 1f) })
        {
            data.AddRange([a.X, a.Y, a.Z, b.X, b.Y, b.Z, along, side, colour.X, colour.Y, colour.Z]);
        }
    }

    private void Colour3(int location, Vector3 c) => _gl.Uniform3f(location, c.X, c.Y, c.Z);

    private static ReadOnlySpan<byte> Bytes(float[] data) => MemoryMarshal.AsBytes(data.AsSpan());

    // System.Numerics uses row vectors (v * M), so its row-major storage is already OpenGL's column-major layout.
    private float[] Columns(Matrix4x4 m)
    {
        MemoryMarshal.Write(MemoryMarshal.AsBytes(_m.AsSpan()), in m);
        return _m;
    }

    /// <summary>Loud, not wrong: an OpenGL error after setting up or uploading is an exception.</summary>
    private void Check(string doing)
    {
        var error = _gl.GetError();
        if (error != 0)
        {
            throw new InvalidOperationException($"OpenGL error 0x{error:X} while {doing}.");
        }
    }
}

/// <summary>Draws text labels into one RGBA image, one cell each, side by side: the bytes (top row first, the text in
/// the alpha channel), and the image's width and height.</summary>
public delegate (byte[] Rgba, int Width, int Height) LabelArtist(IReadOnlyList<string> labels, int cellWidth, int cellHeight);
