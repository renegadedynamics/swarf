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

    /// <summary>Text on the hover colour: a hovered button's in the toolbar or the list under the cursor.</summary>
    public Vector3 HoverText { get; init; } = new(0.25f, 0.28f, 0.33f);

    /// <summary>A button in the toolbar near the selection or the list under the cursor, on its panel (CubeFace).</summary>
    public Vector3 Button { get; init; } = new(0.94f, 0.95f, 0.965f);

    public Vector3 Pivot { get; init; } = new(0.85f, 0.15f, 0.1f);
    public Vector3 CubeFace { get; init; } = new(0.88f, 0.9f, 0.93f);
    public Vector3 CubeText { get; init; } = new(0.25f, 0.28f, 0.33f);

    /// <summary>A section plane's caps, and their hatching.</summary>
    public Vector3 Cap { get; init; } = new(0.78f, 0.62f, 0.55f);
    public Vector3 Hatch { get; init; } = new(0.45f, 0.3f, 0.25f);

    /// <summary>The ground grid's lines, drawn translucent over the background.</summary>
    public Vector3 Grid { get; init; } = new(0.42f, 0.45f, 0.5f);

    /// <summary>The X, Y and Z axes: red, green and blue, told apart by their letters too, never by colour alone.</summary>
    public Vector3 AxisX { get; init; } = new(0.8f, 0.1f, 0.2f);
    public Vector3 AxisY { get; init; } = new(0.2f, 0.58f, 0.18f);
    public Vector3 AxisZ { get; init; } = new(0.15f, 0.4f, 0.85f);

    /// <summary>The printer's bed and build volume; and the warning colour, for a model that doesn't fit it.</summary>
    public Vector3 Bed { get; init; } = new(0.42f, 0.45f, 0.5f);
    public Vector3 Warning { get; init; } = new(0.66f, 0.42f, 0f);

    /// <summary>The error colour: why what's typed into an entry box can't be taken.</summary>
    public Vector3 Error { get; init; } = new(0.8f, 0.15f, 0.15f);

    /// <summary>The bodies' colours, where several are shown (<see cref="ItemBodies"/>), in turn; the first is
    /// <see cref="Face"/>, so the first body looks as a lone one does.</summary>
    public IReadOnlyList<Vector3> Bodies { get; init; } = BodyPalette.Colours;

    /// <summary>A body's colour by its place among those shown, the palette's in turn; <see cref="Face"/> for -1.</summary>
    public Vector3 Body(int colour) => colour < 0 || Bodies.Count == 0 ? Face : Bodies[colour % Bodies.Count];
}

/// <summary>
/// An item's bodies (a host command, C17): which body each face, edge and vertex is of, as the item numbers them, each
/// body's place in the palette (<see cref="ViewerColours.Body"/>; -1 for the plain face colour), and the bodies hidden,
/// which are neither drawn nor picked. The item stays one item, its numbering Kerf's.
/// </summary>
public sealed record ItemBodies(int[] FaceBody, int[] EdgeBody, int[] VertexBody, int[] Colours, IReadOnlySet<int> Hidden)
{
    /// <summary>A colour for every one of the item's bodies in place of the palette's: a part of an assembly with a colour of its own.</summary>
    public Vector3? Own { get; init; }

    /// <summary>The body an element is of (0 for a number past the end).</summary>
    public int Of(ElementKind kind, int index)
    {
        var of = kind switch
        {
            ElementKind.Face => FaceBody,
            ElementKind.Edge => EdgeBody,
            _ => VertexBody,
        };
        return index >= 0 && index < of.Length ? of[index] : 0;
    }

    /// <summary>Whether an element is of a hidden body.</summary>
    public bool Conceals(ElementKind kind, int index) => Hidden.Count > 0 && Hidden.Contains(Of(kind, index));

    /// <summary>A body's palette place.</summary>
    public int ColourOf(int body) => body >= 0 && body < Colours.Length ? Colours[body] : -1;
}

/// <summary>
/// How one ghosted item is drawn (a host command, C17): seen through at <paramref name="Opacity"/> (0 to 1), its faces in
/// <paramref name="Tint"/> mixed over their own colour by <paramref name="Mix"/>. A mix of 1 is the tint alone, as every
/// ghost was before the maker could choose; 0 keeps the item's own colours (each body's, where the host gives its
/// bodies), only faded. Its lines are drawn more strongly than its faces, in the same proportion as always, so a faint
/// ghost keeps its outline.
/// </summary>
public sealed record Ghost(Vector3 Tint, float Opacity = Ghost.Usual, float Mix = 1)
{
    /// <summary>How see-through a ghost was before the maker could choose (C17's "today's"): 28%.</summary>
    public const float Usual = 0.28f;

    // The lines' opacity at the usual: kept in that proportion to the faces', and never more than solid.
    private const float UsualLines = 0.6f;

    /// <summary>Drawn over the solids, whatever is in front of it, and with no lines of its own: a mark inside a part (a joint's axis down its hole).</summary>
    public bool Through { get; init; }

    /// <summary>A ghost in one tint, at the usual opacity: a Boolean's tool, focus's grey.</summary>
    public static implicit operator Ghost(Vector3 tint) => new(tint);

    /// <summary>The colour a face or line of its own colour <paramref name="own"/> is drawn.</summary>
    public Vector3 Over(Vector3 own) => Mix >= 1 ? Tint : Vector3.Lerp(own, Tint, Math.Clamp(Mix, 0, 1));

    /// <summary>The lines' opacity, in proportion to the faces'.</summary>
    public float LineOpacity => Math.Min(1, Opacity * UsualLines / Usual);
}

/// <summary>The toolbar near the selection, as one frame draws it: its buttons, where they are, which is hovered.</summary>
public sealed record ToolbarFrame(IReadOnlyList<ToolbarItem> Items, PixelRect Bar, PixelRect[] Buttons, int? Hovered);

/// <summary>The list of everything under the cursor, as one frame draws it: the entries' labels and rows, and which
/// is hovered.</summary>
public sealed record StackFrame(IReadOnlyList<string> Labels, PixelRect Panel, PixelRect[] Rows, int? Hovered);

/// <summary>A selection box being dragged: its rectangle, and whether it selects what is wholly inside (dragged left to
/// right) or what it crosses.</summary>
public sealed record BoxFrame(PixelRect Rect, bool Inside);

/// <summary>The keyboard pointer (pick by keys): where its crosshair is drawn, in pixels.</summary>
public sealed record PointerFrame(float X, float Y);

/// <summary>A section plane's handle: where it is on screen, the world points of its shaft, and whether it is held.</summary>
public sealed record HandleFrame(PixelRect Rect, Vector3 From, Vector3 To, bool Active);

/// <summary>The places a problem concerns, as one frame draws them: the marks, where each label points and its pill on
/// screen, which is hovered, and the legend.</summary>
/// <param name="Shown">For each mark, whether any of it can be seen: not on a hidden item, not all cut away by a section.
/// One that can't is neither labelled nor drawn as a point, and the legend says so.</param>
public sealed record ProblemFrame(IReadOnlyList<ProblemMark> Marks, IReadOnlyList<Vector3> Anchors, PixelRect?[] Labels, int? Hovered,
                                  IReadOnlyList<LegendLine> Legend, IReadOnlyList<bool> Shown);

/// <summary>Measurements, as one frame draws them: the marks, and each label's pill on screen (null: behind the camera).</summary>
public sealed record MeasureFrame(IReadOnlyList<MeasureMark> Marks, PixelRect?[] Labels);

/// <summary>
/// A picture laid in the scene to draw over (a reference image): its pixels, RGBA top row first, and its four corners in
/// the model (top left, top right, bottom right, bottom left), drawn as seen through at <paramref name="Opacity"/>. Never
/// an item: not picked, not measured, not a body. <paramref name="Key"/> names the pixels, so they are sent to the screen
/// once however often the frame is drawn.
/// </summary>
public sealed record PictureFrame(string Key, byte[] Rgba, int Width, int Height, IReadOnlyList<Vector3> Corners, float Opacity);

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
    public StackFrame? Stack { get; init; }
    public BoxFrame? Box { get; init; }
    /// <summary>The keyboard pointer's crosshair, while it's out.</summary>
    public PointerFrame? Pointer { get; init; }
    /// <summary>The section's handles: one for a plane, one on each face of a box.</summary>
    public IReadOnlyList<HandleFrame> Handles { get; init; } = [];

    /// <summary>Items drawn translucent (not picked), each as its <see cref="Ghost"/> says: a Boolean's tool, the rest of
    /// the model.</summary>
    public IReadOnlyDictionary<string, Ghost> Ghosts { get; init; } = new Dictionary<string, Ghost>();

    /// <summary>Items that are open surfaces, with no thickness: their backs are drawn darker and striped, so which side is
    /// which shows and none is taken for a solid; and a section fills no cap in them, as they have no inside.</summary>
    public IReadOnlySet<string> Surfaces { get; init; } = new HashSet<string>();

    /// <summary>Items drawn under everything else (the model behind a sketch): drawn first, solid or ghosted, with the
    /// surroundings; then the depth is cleared, so the other items and the marks are always drawn over them, never sharing
    /// a depth with them (no veil, no speckle, nothing hidden by a face it lies on, whichever side it is seen from).</summary>
    public IReadOnlySet<string> Underlay { get; init; } = new HashSet<string>();

    /// <summary>Faces not drawn (peeled), so what is behind them shows.</summary>
    public IReadOnlySet<ElementRef> Peeled { get; init; } = new HashSet<ElementRef>();

    /// <summary>Items' bodies, each its own colour, and those hidden (neither drawn nor picked), by item id.</summary>
    public IReadOnlyDictionary<string, ItemBodies> Bodies { get; init; } = new Dictionary<string, ItemBodies>();

    /// <summary>Lines in the host's colours, over the model.</summary>
    public IReadOnlyList<Mark> Marks { get; init; } = [];

    /// <summary>The host's handles' lines (C17): drawn over everything, in a pass of their own after the model and the
    /// other marks with the depth test off, so a handle is seen wherever it is, behind a part too, and what a press takes
    /// (its drawn pixels) is what is seen.</summary>
    public IReadOnlyList<Mark> Grips { get; init; } = [];

    /// <summary>Labels pinned to points in the scene.</summary>
    public IReadOnlyList<Note> Notes { get; init; } = [];

    /// <summary>The section: one plane, a box's six, or none. What's beyond any of them is cut away.</summary>
    public IReadOnlyList<SectionPlane> Sections { get; init; } = [];

    /// <summary>Whether edges hidden behind faces are drawn dashed.</summary>
    public bool HiddenEdges { get; init; }

    /// <summary>Whether the ground grid is drawn on Z = 0.</summary>
    public bool Grid { get; init; }

    /// <summary>Whether the origin and its axes are drawn.</summary>
    public bool Origin { get; init; }

    /// <summary>The printer's bed, or none.</summary>
    public PrinterBed? Bed { get; init; }

    /// <summary>A warning drawn in the view, such as why the model doesn't fit the bed.</summary>
    public string? Warning { get; init; }

    /// <summary>A quieter note drawn where a warning would be, such as that the model fits the bed only turned.</summary>
    public string? Remark { get; init; }

    /// <summary>The places the selected node's problems concern, or none.</summary>
    public ProblemFrame? Problems { get; init; }

    /// <summary>Regions tinted over the model (the print checks'), and the print bed's plane under it.</summary>
    public IReadOnlyList<Tint> Tints { get; init; } = [];

    /// <summary>The lines a loft's sections are joined along, or none.</summary>
    public JoinLines? Joins { get; init; }

    /// <summary>Measurements drawn over the model, or none.</summary>
    public MeasureFrame? Measures { get; init; }

    /// <summary>The level button under the view cube, shown only while the view is rolled, and whether the pointer is over
    /// it; or none.</summary>
    public (PixelRect Rect, bool Hovered)? Level { get; init; }

    /// <summary>A box of text being typed in the view (sketch mode's dimension or size), or none.</summary>
    public EntryBox? Entry { get; init; }

    /// <summary>Pictures to draw over (reference images): after the faces, before the edges and lines, so a sketch's lines
    /// are drawn over them and the model in front hides them.</summary>
    public IReadOnlyList<PictureFrame> Pictures { get; init; } = [];
}

/// <summary>
/// Draws frames through <see cref="IGl"/>: shaded faces cut by any section plane, its caps filled and hatched, edges
/// over them (and hidden ones dashed), the hovered and highlighted elements, ghosted items, the orbit's pivot, the view
/// cube and the viewer's own overlays (C17). GLSL ES 3.00 only, so the same shaders run on the desktop (OpenGL ES
/// through ANGLE) and in the browser (WebGL2). Keeps each scene item on the GPU until it leaves the scene.
/// </summary>
public sealed class Renderer
{
    // Every shader in world space cuts at the section's planes, up to six (a section box): "clips" are their equations,
    // (0, 0, 0, -1) for each unused one. An item's faces and edges are drawn moved by its offset (an exploded view's),
    // and cut where they're drawn.
    private const string MeshVs = """
        #version 300 es
        layout(location = 0) in vec3 position;
        layout(location = 1) in vec3 normal;
        uniform mat4 mvp;
        uniform mat4 view;
        uniform vec3 offset;
        out vec3 n;
        out vec3 world;
        void main() {
            world = position + offset;
            gl_Position = mvp * vec4(world, 1.0);
            n = mat3(view) * normal;
        }
        """;

    private const string MeshFs = """
        #version 300 es
        precision highp float;
        in vec3 n;
        in vec3 world;
        uniform vec3 colour;
        uniform vec4 clips[6];
        uniform float alpha;
        uniform float sided;     // more than 0: an open surface, its back darker and striped, so many pixels wide
        uniform float stripes;   // more than 0: drawn in stripes across the screen, so many pixels wide (a given place's tint)
        out vec4 o;
        void main() {
            for (int i = 0; i < 6; i++) { if (dot(vec4(world, 1.0), clips[i]) > 0.0) discard; }
            if (stripes > 0.0 && mod(gl_FragCoord.x - gl_FragCoord.y, 2.0 * stripes) < stripes) discard;
            // A light over the viewer's shoulder, in view space; both sides lit, so an open shell still reads.
            vec3 l = normalize(vec3(0.3, 0.5, 1.0));
            float d = abs(dot(normalize(n), l));
            float side = 1.0;
            if (sided > 0.0 && !gl_FrontFacing) side = mod(gl_FragCoord.x + gl_FragCoord.y, 2.0 * sided) < sided ? 0.6 : 0.75;
            o = vec4(colour * (0.35 + 0.65 * d) * side, alpha);
        }
        """;

    private const string LineVs = """
        #version 300 es
        layout(location = 0) in vec3 position;
        uniform mat4 mvp;
        uniform vec3 offset;
        out vec3 world;
        void main() { world = position + offset; gl_Position = mvp * vec4(world, 1.0); }
        """;

    private const string LineFs = """
        #version 300 es
        precision highp float;
        in vec3 world;
        uniform vec4 colour;
        uniform vec4 clips[6];
        uniform float dashed;
        out vec4 o;
        void main() {
            for (int i = 0; i < 6; i++) { if (dot(vec4(world, 1.0), clips[i]) > 0.0) discard; }
            if (dashed > 0.5 && mod(gl_FragCoord.x + gl_FragCoord.y, 10.0) < 5.0) discard;   // dashes across the screen
            o = colour;
        }
        """;

    // Lines of any width: WebGL draws GL lines one pixel wide, so each segment is a quad, widened across the screen.
    private const string ThickVs = """
        #version 300 es
        layout(location = 0) in vec3 a;
        layout(location = 1) in vec3 b;
        layout(location = 2) in vec2 corner;   // x: 0 at a, 1 at b; y: which side, -1 or 1
        layout(location = 3) in vec3 colour;
        layout(location = 4) in float start;   // how far along its edge a is, in the model's units: where a dash starts
        uniform mat4 mvp;
        uniform mat4 model;
        uniform vec2 viewport;
        uniform float width;
        uniform vec3 tint;
        out vec3 c;
        out vec3 world;
        out vec2 dash;   // pixels along the edge, times w, and w: divided in the fragment shader, so it's even on screen
        void main() {
            // Clipped to the near plane (z = -w) first: a segment passing behind the eye (the eye inside a printer's
            // build volume) would otherwise divide by a w of the wrong sign and swing across the screen. The same in C#,
            // tested: Renderer.ClipToNear.
            vec3 pa = a;
            vec3 pb = b;
            vec4 ca = mvp * vec4(pa, 1.0);
            vec4 cb = mvp * vec4(pb, 1.0);
            float da = ca.z + ca.w;
            float db = cb.z + cb.w;
            if (da < 0.0 && db < 0.0) { gl_Position = vec4(0.0, 0.0, 2.0, 1.0); c = vec3(0.0); world = a; dash = vec2(0.0, 1.0); return; }  // all behind: off
            if (da < 0.0) { pa = mix(a, b, da / (da - db)); ca = mvp * vec4(pa, 1.0); }
            if (db < 0.0) { pb = mix(b, a, db / (db - da)); cb = mvp * vec4(pb, 1.0); }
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
            // How far along the edge this corner is, in pixels: the segment's start (its distance along the edge, at the
            // segment's own pixels to the unit, so the dashes run on from one segment to the next) plus its length on
            // screen, and the half width the quad reaches past each end. By distance, not by the pixel's x + y, which
            // is the same all along a line at 45 degrees and drew a dashed edge there unbroken. The same in C#, tested:
            // Renderer.DashAlong.
            float units = length(pb - pa);
            float perUnit = units > 1e-9 ? len / units : 0.0;
            float from = (start + length(pa - a)) * perUnit;
            float along_ = corner.x < 0.5 ? from - width * 0.5 : from + len + width * 0.5;
            dash = vec2(along_ * p.w, p.w);
            c = colour * tint;
            world = (model * vec4(corner.x < 0.5 ? pa : pb, 1.0)).xyz;
        }
        """;

    private const string ColourFs = """
        #version 300 es
        precision highp float;
        in vec3 c;
        in vec3 world;
        in vec2 dash;
        uniform vec4 clips[6];
        uniform float alpha;
        uniform float dashed;    // more than 0: dashes along the edge, so many pixels long (a given place's edge)
        out vec4 o;
        // A gap between dashes: the last 0.8 of each dash's length. The same in C#: Renderer.InGap.
        bool Gap(float along, float d) { return mod(along, 2.0 * d) < d * 0.8; }
        void main() {
            for (int i = 0; i < 6; i++) { if (dot(vec4(world, 1.0), clips[i]) > 0.0) discard; }
            if (dashed > 0.0 && Gap(dash.x / dash.y, dashed)) discard;
            o = vec4(c, alpha);
        }
        """;

    private const string PointVs = """
        #version 300 es
        layout(location = 0) in vec3 position;
        layout(location = 1) in vec3 colour;
        uniform mat4 mvp;
        uniform float size;
        out vec3 c;
        out vec3 world;
        void main() {
            vec4 p = mvp * vec4(position, 1.0);
            p.z -= 0.001 * p.w;
            gl_Position = p;
            gl_PointSize = size;
            c = colour;
            world = position;
        }
        """;

    private const string PointFs = """
        #version 300 es
        precision highp float;
        in vec3 c;
        in vec3 world;
        uniform vec4 clips[6];
        out vec4 o;
        void main() {
            for (int i = 0; i < 6; i++) { if (dot(vec4(world, 1.0), clips[i]) > 0.0) discard; }
            if (length(gl_PointCoord - vec2(0.5)) > 0.5) discard;   // round dots
            o = vec4(c, 1.0);
        }
        """;

    // A section plane's cap: a square on the plane, drawn only where the stencil says the plane is inside a solid.
    private const string CapVs = """
        #version 300 es
        layout(location = 0) in vec2 corner;
        uniform mat4 mvp;
        uniform vec3 centre;
        uniform vec3 u;
        uniform vec3 v;
        out vec3 world;
        void main() {
            world = centre + (corner.x * 2.0 - 1.0) * u + (corner.y * 2.0 - 1.0) * v;
            gl_Position = mvp * vec4(world, 1.0);
        }
        """;

    private const string CapFs = """
        #version 300 es
        precision highp float;
        in vec3 world;
        uniform vec3 colour;
        uniform vec3 hatch;
        uniform vec3 across;   // the hatching's direction across its lines, in the plane, divided by their spacing
        uniform vec4 clips[6]; // a box's other faces, so its caps meet at its edges
        out vec4 o;
        void main() {
            for (int i = 0; i < 6; i++) { if (dot(vec4(world, 1.0), clips[i]) > 0.0) discard; }
            o = vec4(fract(dot(world, across)) < 0.2 ? hatch : colour, 1.0);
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

    // Flat rounded rectangles in pixels, optionally with a label from a texture, optionally translucent or dashed: the
    // toolbar, the list under the cursor, the selection box and the section handle.
    // A picture laid in the scene: its pixels on its corners, seen through as it says.
    private const string PictureVs = """
        #version 300 es
        layout(location = 0) in vec3 position;
        layout(location = 1) in vec2 corner;
        uniform mat4 mvp;
        out vec2 uv;
        void main() { uv = corner; gl_Position = mvp * vec4(position, 1.0); }
        """;

    private const string PictureFs = """
        #version 300 es
        precision highp float;
        in vec2 uv;
        uniform float alpha;
        uniform sampler2D picture;
        out vec4 o;
        void main() { vec4 t = texture(picture, uv); o = vec4(t.rgb, t.a * alpha); }
        """;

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
        uniform float alpha;
        uniform float dashed;
        uniform sampler2D labels;
        out vec4 o;
        void main() {
            vec2 half_ = rect.zw * 0.5;
            vec2 q = abs(local - half_) - (half_ - vec2(radius));
            if (length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - radius > 0.0) discard;   // outside the rounded corners
            if (dashed > 0.5 && mod(gl_FragCoord.x + gl_FragCoord.y, 12.0) < 6.0) discard;
            float a = textured > 0.5 ? texture(labels, uv).a : 0.0;
            o = vec4(mix(colour, text, a), alpha);
        }
        """;

    // The ground: one square on Z = 0, drawn with the grid's lines, the X and Y axes along it and the printer's bed
    // filled faintly. It reaches far beyond the scene, which the scene's own near and far planes would cut off, so it's
    // placed on screen by a projection wide enough to hold it ("mvp") but takes its depth from the scene's ("depthMvp"):
    // the model hides it where the model is in front, and it shows over the model where it's in front, and the scene's
    // depth keeps all its precision. Where it lies beyond the scene's far plane its depth is the far plane's, behind
    // everything; nothing of the scene is there to hide.
    private const string GroundVs = """
        #version 300 es
        layout(location = 0) in vec2 corner;
        uniform mat4 mvp;
        uniform vec4 area;   // the square's min x, min y, max x, max y
        out vec3 world;
        void main() {
            world = vec3(mix(area.xy, area.zw, corner), 0.0);
            gl_Position = mvp * vec4(world, 1.0);
        }
        """;

    // The spacing is the rule GroundGrid.At gives (its C# copy, which the tests check: change both together), worked out
    // per pixel from how long a pixel is there, so lines far off in perspective step up a decade rather than crowding
    // into a solid sheet. Its constants come in as uniforms ("rule", "alphas") from GroundGrid's, never written here.
    // Lines fade with distance from the eye (orthographically, from the view's middle across the plane) and as the plane
    // turns edge-on.
    internal const string GroundFs = """
        #version 300 es
        precision highp float;
        in vec3 world;
        uniform mat4 depthMvp;
        uniform vec3 eye;
        uniform vec3 forward;
        uniform float ortho;
        uniform vec3 fadeFrom;
        uniform float reach;
        uniform float scale;        // device pixels per device-independent pixel
        uniform float grid;         // 1: the grid's lines
        uniform float axes;         // 1: the X and Y axes along the plane
        uniform vec4 rule;          // the closest lines come in pixels, the finest and coarsest decades, unused
        uniform vec2 alphas;        // the finest lines' opacity, the heaviest's
        uniform vec3 colour;
        uniform vec3 xColour;
        uniform vec3 yColour;
        uniform vec3 bedColour;
        uniform vec4 bed;           // the bed's min x, min y, max x, max y; min above max for none
        uniform float bedAlpha;
        out vec4 o;

        const float LN10 = 2.302585093;

        // How much of a pixel lines of a spacing cover, each line a width in device pixels, smoothed over one pixel. The
        // derivative is the world's, taken once and divided by the spacing: the spacing changes from pixel to pixel where
        // it steps a decade, and fwidth of world / spacing there would be huge, a bright seam on GPUs with fine derivatives.
        float lines(vec2 fw, float spacing, float width) {
            vec2 c = world.xy / spacing;
            vec2 d = max(fw / spacing, vec2(1e-7));
            vec2 g = abs(fract(c - 0.5) - 0.5) / d;
            return clamp(width * 0.5 + 0.5 - min(g.x, g.y), 0.0, 1.0);
        }

        void main() {
            vec4 p = depthMvp * vec4(world, 1.0);
            gl_FragDepth = clamp(p.z / p.w * 0.5 + 0.5, 0.0, 1.0);

            float away = ortho > 0.5 ? length(world.xy - fadeFrom.xy) : length(world - eye);
            vec3 towards = ortho > 0.5 ? forward : normalize(world - eye);
            float fade = (1.0 - smoothstep(0.3 * reach, reach, away)) * smoothstep(0.02, 0.3, abs(towards.z));

            vec2 fw = fwidth(world.xy);
            // How long a device-independent pixel is here, along whichever of X and Y it's longer.
            vec2 dx = dFdx(world.xy);
            vec2 dy = dFdy(world.xy);
            float perPixel = max(length(vec2(dx.x, dy.x)), length(vec2(dx.y, dy.y))) * scale;

            float a = 0.0;
            vec3 c = colour;
            if (grid > 0.5) {
                float wanted = max(perPixel * rule.x, 1e-9);
                float level = clamp(ceil(log(wanted) / LN10), rule.y, rule.z);
                float s = pow(10.0, level);
                float t = clamp(log(s / wanted) / LN10, 0.0, 1.0);
                t = t * t * (3.0 - 2.0 * t);
                a = max(max(alphas.x * t * lines(fw, s, scale),
                            mix(alphas.x, alphas.y, t) * lines(fw, s * 10.0, scale * mix(1.0, 1.5, t))),
                        alphas.y * lines(fw, s * 100.0, scale * 1.5));
                a *= fade;
            }

            if (axes > 0.5) {
                // The X axis is the line y = 0, the Y axis x = 0, a little wider than the grid's heaviest lines.
                vec2 d = max(fw, vec2(1e-7));
                float w = 2.0 * scale;
                float ax = clamp(w * 0.5 + 0.5 - abs(world.y) / d.y, 0.0, 1.0) * 0.85 * fade;
                float ay = clamp(w * 0.5 + 0.5 - abs(world.x) / d.x, 0.0, 1.0) * 0.85 * fade;
                if (ax > a) { a = ax; c = xColour; }
                if (ay > a) { a = ay; c = yColour; }
            }

            float inBed = step(bed.x, world.x) * step(world.x, bed.z) * step(bed.y, world.y) * step(world.y, bed.w);
            float fill = inBed * bedAlpha;
            float total = a + fill * (1.0 - a);
            if (total < 0.003) discard;
            o = vec4((c * a + bedColour * fill * (1.0 - a)) / total, total);
        }
        """;

    // Lines in the scene that aren't the scene's (the bed's outline, the axes): the thick-line shader's quads, placed by
    // the wide projection and given the scene's depth, as the ground is, a little in front as edges are, translucent.
    private const string WorldFs = """
        #version 300 es
        precision highp float;
        in vec3 c;
        in vec3 world;
        uniform mat4 depthMvp;
        uniform float alpha;
        out vec4 o;
        void main() {
            vec4 p = depthMvp * vec4(world, 1.0);
            gl_FragDepth = clamp(p.z / p.w * 0.5 + 0.5 - 0.001, 0.0, 1.0);
            o = vec4(c, alpha);
        }
        """;

    /// <summary>The axes' length on screen, in device-independent pixels, and their lines' width.</summary>
    public const float AxisPixels = 64, AxisWidth = 2.5f;

    /// <summary>The bed's faint fill, its outline's opacity and its build volume's.</summary>
    private const float BedFill = 0.07f, BedOutline = 0.9f, BedVolume = 0.35f;

    /// <summary>How strongly the axes show through the model that hides them: a faint mark, so the origin is never lost.</summary>
    private const float HiddenAxes = 0.3f;

    /// <summary>Floats a vertex in a thick-line buffer: a, b, corner, colour, and how far along its edge a is.</summary>
    internal const int ThickStride = 12;

    /// <summary>A thick-line buffer's attributes' sizes, in floats.</summary>
    private static readonly int[] ThickLayout = [3, 3, 2, 3, 1];

    private static readonly Vector4 NoClip = new(0, 0, 0, -1);

    // Six unused planes: nothing cut.
    private static readonly Vector4[] NoClips = [NoClip, NoClip, NoClip, NoClip, NoClip, NoClip];

    // A program's six clip planes' locations.
    private static int[] Clips(IGl gl, int program) => [.. Enumerable.Range(0, 6).Select(i => gl.Uniform(program, $"clips[{i}]"))];

    // The section's planes as the shaders take them, unused ones not cutting; with one left out (a box's cap's own).
    private static Vector4[] ClipsOf(IReadOnlyList<SectionPlane> planes, int except = -1) =>
        [.. Enumerable.Range(0, 6).Select(i => i < planes.Count && i != except ? planes[i].Equation : NoClip)];

    private void SetClips(int[] locations, Vector4[] planes)
    {
        for (var i = 0; i < locations.Length; i++)
        {
            _gl.Uniform4f(locations[i], planes[i].X, planes[i].Y, planes[i].Z, planes[i].W);
        }
    }

    private sealed record GpuItem(SceneItem Item, int Faces, int Edges);

    private readonly IGl _gl;
    private readonly Dictionary<SceneItem, GpuItem> _items = new(ReferenceEqualityComparer.Instance);
    private readonly float[] _m = new float[16];
    private readonly int _mesh, _uMeshMvp, _uMeshView, _uMeshColour, _uMeshAlpha, _uMeshOffset, _uMeshStripes, _uMeshSided;
    private readonly int _line, _uLineMvp, _uLineColour, _uLineDashed, _uLineOffset;
    private SceneModel _drawing = SceneModel.Empty; // the scene being drawn, for its items' offsets
    private readonly int _thick, _uThickMvp, _uThickModel, _uThickViewport, _uThickWidth, _uThickTint, _uThickAlpha, _uThickDashed;
    private readonly int _point, _uPointMvp, _uPointSize;
    private readonly int _cap, _uCapMvp, _uCapCentre, _uCapU, _uCapV, _uCapColour, _uCapHatch, _uCapAcross;
    private readonly int[] _uMeshClip, _uLineClip, _uThickClip, _uPointClip, _uCapClip;
    private readonly int _cube, _uCubeMvp, _uCubeView, _uCubeHovered, _uCubeLabelled, _uCubeFace, _uCubeAccent, _uCubeText;
    private readonly int _cubeMesh, _cubeOutline, _cubeVertexCount, _cubeOutlineCount, _labels;
    private readonly int _marker, _shaft;
    private readonly int _picture, _uPictureMvp, _uPictureAlpha;

    // Each picture's pixels and corners on the screen's side, by its key, and the corners they were made for.
    private readonly Dictionary<string, (int Texture, int Quad, IReadOnlyList<Vector3> Corners)> _pictures = new(StringComparer.Ordinal);
    private readonly int _overlay, _uOverlayRect, _uOverlayUv, _uOverlayViewport, _uOverlayRadius, _uOverlayColour, _uOverlayText;
    private readonly int _uOverlayTextured, _uOverlayAlpha, _uOverlayDashed, _quad;
    private readonly LabelArtist? _labelArtist;
    private readonly FrameTextures _labelTextures, _problemTextures, _measureTextures; // the overlays' labels; the problems' labels and legend; the measurements'

    // The ground, and the lines round it (the bed's, the axes'), with their geometry, rebuilt when the bed or the colours
    // change.
    private readonly int _ground, _uGroundMvp, _uGroundArea, _uGroundDepth, _uGroundEye, _uGroundForward, _uGroundOrtho, _uGroundFadeFrom;
    private readonly int _uGroundReach, _uGroundScale, _uGroundGrid, _uGroundAxes, _uGroundRule, _uGroundAlphas, _uGroundColour;
    private readonly int _uGroundX, _uGroundY, _uGroundBedColour, _uGroundBed, _uGroundBedAlpha;
    private readonly int _world, _uWorldMvp, _uWorldModel, _uWorldViewport, _uWorldWidth, _uWorldTint, _uWorldDepth, _uWorldAlpha;
    private int _bedLines, _axisLines;
    private object? _bedKey, _axisKey;

    // The hovered and highlighted edges and vertices, rebuilt when what they show changes.
    private int _overlayLines, _overlayLineCount, _overlayPoints, _overlayPointCount;

    // The host's marks as thick-line triangles, and a run of them for each weight and dash.
    private int _markLines;
    private (float Width, float Dash, int First, int Count)[] _markRuns = [];
    private int _gripLines;
    private (float Width, float Dash, int First, int Count)[] _gripRuns = [];
    private object? _overlayKey;

    // The faces of hidden bodies, by the host's bodies of an item (a new set each time what's hidden changes).
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ItemBodies, HashSet<ElementRef>> _concealedFaces = new();

    /// <summary>Compiles the shaders and makes the fixed geometry. <paramref name="labels"/> draws the view cube's
    /// names and the overlays' labels (none: unlabelled).</summary>
    public Renderer(IGl gl, LabelArtist? labels)
    {
        _gl = gl;
        _labelArtist = labels;
        (_labelTextures, _problemTextures, _measureTextures) = (new FrameTextures(gl, labels), new FrameTextures(gl, labels), new FrameTextures(gl, labels));
        _mesh = gl.Program(MeshVs, MeshFs);
        (_uMeshMvp, _uMeshView, _uMeshColour, _uMeshAlpha) =
            (gl.Uniform(_mesh, "mvp"), gl.Uniform(_mesh, "view"), gl.Uniform(_mesh, "colour"), gl.Uniform(_mesh, "alpha"));
        _uMeshClip = Clips(gl, _mesh);
        _uMeshOffset = gl.Uniform(_mesh, "offset");
        _uMeshStripes = gl.Uniform(_mesh, "stripes");
        _uMeshSided = gl.Uniform(_mesh, "sided");
        _line = gl.Program(LineVs, LineFs);
        (_uLineMvp, _uLineColour, _uLineDashed) = (gl.Uniform(_line, "mvp"), gl.Uniform(_line, "colour"), gl.Uniform(_line, "dashed"));
        _uLineClip = Clips(gl, _line);
        _uLineOffset = gl.Uniform(_line, "offset");
        _thick = gl.Program(ThickVs, ColourFs);
        (_uThickMvp, _uThickModel, _uThickViewport, _uThickWidth, _uThickTint) =
            (gl.Uniform(_thick, "mvp"), gl.Uniform(_thick, "model"), gl.Uniform(_thick, "viewport"), gl.Uniform(_thick, "width"),
             gl.Uniform(_thick, "tint"));
        _uThickClip = Clips(gl, _thick);
        (_uThickAlpha, _uThickDashed) = (gl.Uniform(_thick, "alpha"), gl.Uniform(_thick, "dashed"));
        _point = gl.Program(PointVs, PointFs);
        (_uPointMvp, _uPointSize) = (gl.Uniform(_point, "mvp"), gl.Uniform(_point, "size"));
        _uPointClip = Clips(gl, _point);
        _cap = gl.Program(CapVs, CapFs);
        (_uCapMvp, _uCapCentre, _uCapU, _uCapV) = (gl.Uniform(_cap, "mvp"), gl.Uniform(_cap, "centre"), gl.Uniform(_cap, "u"), gl.Uniform(_cap, "v"));
        (_uCapColour, _uCapHatch, _uCapAcross) = (gl.Uniform(_cap, "colour"), gl.Uniform(_cap, "hatch"), gl.Uniform(_cap, "across"));
        _uCapClip = Clips(gl, _cap);
        _cube = gl.Program(CubeVs, CubeFs);
        (_uCubeMvp, _uCubeView, _uCubeHovered) = (gl.Uniform(_cube, "mvp"), gl.Uniform(_cube, "view"), gl.Uniform(_cube, "hovered"));
        (_uCubeLabelled, _uCubeFace, _uCubeAccent, _uCubeText) =
            (gl.Uniform(_cube, "labelled"), gl.Uniform(_cube, "face"), gl.Uniform(_cube, "accent"), gl.Uniform(_cube, "text"));
        _overlay = gl.Program(OverlayVs, OverlayFs);
        (_uOverlayRect, _uOverlayUv, _uOverlayViewport, _uOverlayRadius) =
            (gl.Uniform(_overlay, "rect"), gl.Uniform(_overlay, "uvRect"), gl.Uniform(_overlay, "viewport"), gl.Uniform(_overlay, "radius"));
        (_uOverlayColour, _uOverlayText, _uOverlayTextured, _uOverlayAlpha, _uOverlayDashed) =
            (gl.Uniform(_overlay, "colour"), gl.Uniform(_overlay, "text"), gl.Uniform(_overlay, "textured"), gl.Uniform(_overlay, "alpha"),
             gl.Uniform(_overlay, "dashed"));
        _picture = gl.Program(PictureVs, PictureFs);
        (_uPictureMvp, _uPictureAlpha) = (gl.Uniform(_picture, "mvp"), gl.Uniform(_picture, "alpha"));
        _ground = gl.Program(GroundVs, GroundFs);
        int G(string name) => gl.Uniform(_ground, name);
        (_uGroundMvp, _uGroundArea, _uGroundDepth, _uGroundEye, _uGroundForward, _uGroundOrtho, _uGroundFadeFrom) =
            (G("mvp"), G("area"), G("depthMvp"), G("eye"), G("forward"), G("ortho"), G("fadeFrom"));
        (_uGroundReach, _uGroundScale, _uGroundGrid, _uGroundAxes, _uGroundRule, _uGroundAlphas, _uGroundColour) =
            (G("reach"), G("scale"), G("grid"), G("axes"), G("rule"), G("alphas"), G("colour"));
        (_uGroundX, _uGroundY, _uGroundBedColour, _uGroundBed, _uGroundBedAlpha) = (G("xColour"), G("yColour"), G("bedColour"), G("bed"), G("bedAlpha"));
        _world = gl.Program(ThickVs, WorldFs);
        int W(string name) => gl.Uniform(_world, name);
        (_uWorldMvp, _uWorldModel, _uWorldViewport, _uWorldWidth, _uWorldTint, _uWorldDepth, _uWorldAlpha) =
            (W("mvp"), W("model"), W("viewport"), W("width"), W("tint"), W("depthMvp"), W("alpha"));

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

        // The pivot marker: three unit axis lines through the origin, white, then placed, sized and tinted each frame;
        // and the section handle's shaft, a unit segment along X, turned to the plane's normal.
        var marker = new List<float>();
        foreach (var axis in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
        {
            AddThick(marker, -axis, axis, Vector3.One);
        }

        _marker = gl.VertexArray(Bytes([.. marker]), [], ThickLayout);
        var shaft = new List<float>();
        AddThick(shaft, Vector3.Zero, Vector3.UnitX, Vector3.One);
        _shaft = gl.VertexArray(Bytes([.. shaft]), [], ThickLayout);
        _quad = gl.VertexArray(Bytes([0, 0, 1, 0, 1, 1, 0, 0, 1, 1, 0, 1]), [], [2]);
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
        _drawnPictures = null;
        Sync(s.Scene);
        _drawing = s.Scene;
        var c = s.Colours;
        _gl.Viewport(0, 0, s.Width, s.Height);
        _gl.ClearColor(c.Background.X, c.Background.Y, c.Background.Z, 1);
        _gl.Clear(Gl.ColorBufferBit | Gl.DepthBufferBit | Gl.StencilBufferBit);
        _gl.Enable(Gl.DepthTest);
        _gl.DepthFunc(Gl.LessOrEqual);
        _gl.DepthMask(true);

        var view = s.Camera.View();
        // The pictures lie in the scene too: its depth reaches them, so none is cut off by the near or far plane.
        var bounds = s.Scene.Bounds;
        foreach (var corner in s.Pictures.SelectMany(p => p.Corners))
        {
            bounds = bounds.Including(corner);
        }

        var mvp = view * s.Camera.Projection((float)s.Width / s.Height, bounds);
        var clip = ClipsOf(s.Sections);
        var shown = s.Scene.Items.Where(i => !s.Hidden.Contains(i.Id)).Select(i => _items[i]).ToList();
        // The model behind what the host draws on (a sketch's): drawn first, with the surroundings, then the depth cleared,
        // so nothing after it can be hidden by it or fight it for a depth.
        var under = shown.Where(g => s.Underlay.Contains(g.Item.Id)).ToList();
        var visible = s.Underlay.Count == 0 ? shown : shown.Where(g => !s.Underlay.Contains(g.Item.Id)).ToList();
        var underSolid = under.Where(g => !s.Ghosts.ContainsKey(g.Item.Id)).ToList();
        if (under.Count > 0)
        {
            DrawModel(s, underSolid, mvp, clip);
            DrawSurroundings(s, view, mvp);
            DrawGhosts(s, under, mvp, view, clip);
            _gl.Clear(Gl.DepthBufferBit);
        }

        var solid = visible.Where(g => !s.Ghosts.ContainsKey(g.Item.Id)).ToList();
        // Ghosts come after the solid faces they're seen through and before everything that says something: the solid
        // items' own edges, what's picked or hovered, the host's marks, the problems' marks and the measures (C17), so a
        // ghost never veils any of them or crosses them with its lines.
        DrawModel(s, solid, mvp, clip, () =>
        {
            DrawGhosts(s, visible, mvp, view, clip);
            DrawPictures(s, mvp);
        });

        // The ground (the grid, the bed, the origin's axes), see-through, after the model, its picked faces and edges, so
        // all of the model below it is tinted alike; and before the marks, picks' lines and measures, so none of what
        // says something is ever veiled by it.
        if (under.Count == 0)
        {
            DrawSurroundings(s, view, mvp);
        }
        // What is hovered and highlighted is drawn over both, the model behind included, so it can be picked on.
        solid = under.Count == 0 ? solid : [.. underSolid, .. solid];

        DrawJoins(s, mvp, clip);
        UpdateOverlay(s, solid);
        if (_overlayLineCount > 0)
        {
            ThickProgram(s, mvp, Matrix4x4.Identity, 3, Vector3.One, clip);
            _gl.BindVertexArray(_overlayLines);
            _gl.DrawArrays(Gl.Triangles, 0, _overlayLineCount);
        }

        // The host's marks, a run for each weight and dash, as each is drawn in its own (C16: never colour alone).
        if (_markLines != 0)
        {
            _gl.BindVertexArray(_markLines);
            foreach (var (width, dash, first, count) in _markRuns)
            {
                ThickProgram(s, mvp, Matrix4x4.Identity, width, Vector3.One, clip);
                _gl.Uniform1f(_uThickDashed, dash > 0 ? (float)Math.Round(dash * s.Scale) : 0);
                _gl.DrawArrays(Gl.Triangles, first, count);
            }

            _gl.Uniform1f(_uThickDashed, 0);
        }

        // The handles, over everything (C17): the depth test off, so no part hides a handle a press would take.
        if (_gripLines != 0)
        {
            _gl.Disable(Gl.DepthTest);
            _gl.BindVertexArray(_gripLines);
            foreach (var (width, dash, first, count) in _gripRuns)
            {
                ThickProgram(s, mvp, Matrix4x4.Identity, width, Vector3.One, clip);
                _gl.Uniform1f(_uThickDashed, dash > 0 ? (float)Math.Round(dash * s.Scale) : 0);
                _gl.DrawArrays(Gl.Triangles, first, count);
            }

            _gl.Uniform1f(_uThickDashed, 0);
            _gl.Enable(Gl.DepthTest);
        }

        if (_overlayPointCount > 0)
        {
            _gl.UseProgram(_point);
            _gl.UniformMatrix4(_uPointMvp, Columns(mvp));
            _gl.Uniform1f(_uPointSize, (float)(9 * s.Scale));
            SetClips(_uPointClip, clip);
            _gl.BindVertexArray(_overlayPoints);
            _gl.DrawArrays(Gl.Points, 0, _overlayPointCount);
        }

        if (s.Tints.Count > 0)
        {
            DrawTints(s, mvp, view, clip);
        }

        if (s.Problems is { } problems)
        {
            DrawProblems(s, problems, solid, mvp, view, clip);
        }

        if (s.Measures is { } measures)
        {
            DrawMeasures(s, measures, mvp);
        }
        else
        {
            FreeMeasureGeometry(); // the last marks have gone: their lines go with them, as their labels' textures do
        }

        if (s.Pivot is { } pivot)
        {
            // A constant size on screen (20 px each way), drawn over everything.
            var size = PixelSize(s, pivot) * (float)(20 * s.Scale);
            var model = Matrix4x4.CreateScale(size) * Matrix4x4.CreateTranslation(pivot);
            _gl.Disable(Gl.DepthTest);
            ThickProgram(s, model * mvp, model, 2, c.Pivot, NoClips);
            _gl.BindVertexArray(_marker);
            _gl.DrawArrays(Gl.Triangles, 0, 18);
            _gl.Enable(Gl.DepthTest);
        }

        foreach (var handle in s.Handles)
        {
            // The section handle's shaft: from the plane's centre along its normal, over everything.
            var d = handle.To - handle.From;
            var model = Basis(d) * Matrix4x4.CreateTranslation(handle.From);
            _gl.Disable(Gl.DepthTest);
            ThickProgram(s, model * mvp, model, 2, handle.Active ? c.Hover : c.Accent, NoClips);
            _gl.BindVertexArray(_shaft);
            _gl.DrawArrays(Gl.Triangles, 0, 6);
            _gl.Enable(Gl.DepthTest);
        }

        DrawCube(s, view);
        DrawOverlays(s);
        _gl.BindVertexArray(0);
        _labelTextures.Sweep();
        _problemTextures.Sweep();
        _measureTextures.Sweep();
    }

    /// <summary>
    /// The pictures to draw over: blended at their own opacity, hidden by what is in front of them, writing no depth, so
    /// whatever is drawn after them (the edges, a sketch's lines, the marks) is drawn over them. A picture's pixels are
    /// sent once, and let go of when it is no longer drawn.
    /// </summary>
    private void DrawPictures(FrameState s, Matrix4x4 mvp)
    {
        if (_drawnPictures == s.Pictures)
        {
            return;
        }

        _drawnPictures = s.Pictures;
        var keys = s.Pictures.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var gone in _pictures.Keys.Where(k => !keys.Contains(k)).ToList())
        {
            _gl.DeleteTexture(_pictures[gone].Texture);
            _gl.DeleteVertexArray(_pictures[gone].Quad);
            _pictures.Remove(gone);
        }

        if (s.Pictures.Count == 0)
        {
            return;
        }

        _gl.UseProgram(_picture);
        _gl.UniformMatrix4(_uPictureMvp, Columns(mvp));
        _gl.Enable(Gl.Blend);
        _gl.BlendFunc(Gl.SourceAlpha, Gl.OneMinusSourceAlpha);
        _gl.DepthMask(false);
        _gl.Disable(Gl.CullFace);
        foreach (var p in s.Pictures)
        {
            if (!_pictures.TryGetValue(p.Key, out var gpu) || !gpu.Corners.SequenceEqual(p.Corners))
            {
                if (gpu.Quad != 0)
                {
                    _gl.DeleteVertexArray(gpu.Quad);
                }

                var texture = gpu.Texture != 0 ? gpu.Texture : _gl.Texture(p.Rgba, p.Width, p.Height);
                var (a, b, c, d) = (p.Corners[0], p.Corners[1], p.Corners[2], p.Corners[3]);
                float[] quad =
                [
                    a.X, a.Y, a.Z, 0, 0, b.X, b.Y, b.Z, 1, 0, c.X, c.Y, c.Z, 1, 1,
                    a.X, a.Y, a.Z, 0, 0, c.X, c.Y, c.Z, 1, 1, d.X, d.Y, d.Z, 0, 1,
                ];
                gpu = (texture, _gl.VertexArray(Bytes(quad), [], [3, 2]), p.Corners);
                _pictures[p.Key] = gpu;
            }

            _gl.Uniform1f(_uPictureAlpha, Math.Clamp(p.Opacity, 0, 1));
            _gl.BindTexture(gpu.Texture);
            _gl.BindVertexArray(gpu.Quad);
            _gl.DrawArrays(Gl.Triangles, 0, 6);
        }

        _gl.DepthMask(true);
        _gl.Disable(Gl.Blend);
        Check("drawing the pictures");
    }

    // The pictures drawn this frame, so a frame never draws them twice.
    private IReadOnlyList<PictureFrame>? _drawnPictures;

    /// <summary>Solid items' faces, their sections' caps, then whatever is to come between (<paramref name="between"/>: the
    /// ghosts), then the hovered and highlighted faces and the edges (hidden ones dashed, if asked).</summary>
    private void DrawModel(FrameState s, List<GpuItem> solid, Matrix4x4 mvp, Vector4[] clip, Action? between = null)
    {
        var c = s.Colours;
        var view = s.Camera.View();

        // Faces, pushed back a little so the edges drawn over them win the depth test.
        MeshProgram(mvp, view, clip);
        foreach (var g in solid)
        {
            DrawSolidFaces(s, g);
        }

        _gl.Disable(Gl.PolygonOffsetFill);
        for (var i = 0; i < s.Sections.Count; i++)
        {
            DrawCaps(s, i, solid, mvp);
        }

        between?.Invoke();

        // The hovered and highlighted faces drawn again over themselves (the same triangles give the same depths) in
        // their colours.
        MeshProgram(mvp, view, clip);
        foreach (var (element, colour) in Emphasised(s, ElementKind.Face))
        {
            var g = solid.FirstOrDefault(x => x.Item.Id == element.Item);
            if (g is not null && element.Index < g.Item.FaceCount && !s.Peeled.Contains(element))
            {
                Colour3(_uMeshColour, colour);
                Offset(_uMeshOffset, g);
                _gl.BindVertexArray(g.Faces);
                var first = g.Item.FaceTriangles[element.Index];
                _gl.DrawElements(Gl.Triangles, (g.Item.FaceTriangles[element.Index + 1] - first) * 3, first * 3);
            }
        }

        _gl.Disable(Gl.PolygonOffsetFill);
        _gl.UseProgram(_line);
        _gl.UniformMatrix4(_uLineMvp, Columns(mvp));
        SetClips(_uLineClip, clip);
        _gl.Uniform1f(_uLineDashed, 0);
        _gl.Uniform4f(_uLineColour, c.Edge.X, c.Edge.Y, c.Edge.Z, 1);
        DrawEdges(solid, s.Bodies);
        if (s.HiddenEdges)
        {
            // Hidden edges: where an edge fails the depth test, dashed and fainter, not written to depth.
            var faint = Vector3.Lerp(c.Edge, c.Background, 0.45f);
            _gl.DepthFunc(Gl.Greater);
            _gl.DepthMask(false);
            _gl.Uniform1f(_uLineDashed, 1);
            _gl.Uniform4f(_uLineColour, faint.X, faint.Y, faint.Z, 1);
            DrawEdges(solid, s.Bodies);
            _gl.Uniform1f(_uLineDashed, 0);
            _gl.DepthMask(true);
            _gl.DepthFunc(Gl.LessOrEqual);
        }
    }

    /// <summary>The mesh program, opaque, its faces pushed back a little so edges drawn over them win the depth test.</summary>
    private void MeshProgram(Matrix4x4 mvp, Matrix4x4 view, Vector4[] clip)
    {
        _gl.Enable(Gl.PolygonOffsetFill);
        _gl.PolygonOffset(1, 1);
        _gl.UseProgram(_mesh);
        _gl.UniformMatrix4(_uMeshMvp, Columns(mvp));
        _gl.UniformMatrix4(_uMeshView, Columns(view));
        SetClips(_uMeshClip, clip);
        _gl.Uniform1f(_uMeshAlpha, 1);
        _gl.Uniform1f(_uMeshStripes, 0);
        _gl.Uniform1f(_uMeshSided, 0);
    }

    /// <summary>A matrix taking X to <paramref name="d"/> (its length too), with any perpendicular Y and Z.</summary>
    private static Matrix4x4 Basis(Vector3 d)
    {
        var x = d;
        var helper = MathF.Abs(Vector3.Normalize(d).Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitX;
        var y = Vector3.Normalize(Vector3.Cross(helper, d));
        var z = Vector3.Normalize(Vector3.Cross(d, y));
        return new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1);
    }

    private static float PixelSize(FrameState s, Vector3 at) => s.Camera.PerPixel(at, s.Height);

    private void ThickProgram(FrameState s, Matrix4x4 mvp, Matrix4x4 model, double width, Vector3 tint, Vector4[] clip)
    {
        _gl.UseProgram(_thick);
        _gl.UniformMatrix4(_uThickMvp, Columns(mvp));
        _gl.UniformMatrix4(_uThickModel, Columns(model));
        _gl.Uniform2f(_uThickViewport, s.Width, s.Height);
        _gl.Uniform1f(_uThickWidth, (float)(width * s.Scale));
        Colour3(_uThickTint, tint);
        SetClips(_uThickClip, clip);
        _gl.Uniform1f(_uThickAlpha, 1);
        _gl.Uniform1f(_uThickDashed, 0);
    }

    /// <summary>An item's faces, leaving out peeled ones: all in one call if none is, else in runs between them.</summary>
    private void DrawFaces(GpuItem g, IReadOnlySet<ElementRef> peeled, ItemBodies? bodies = null)
    {
        var item = g.Item;
        if (bodies is { Hidden.Count: > 0 })
        {
            // Hidden bodies' faces left out as peeled ones are: worked out once for each set of bodies the host gives.
            var concealed = _concealedFaces.GetValue(bodies, b => [.. Enumerable.Range(0, item.FaceCount).Where(f => b.Conceals(ElementKind.Face, f))
                                                                            .Select(f => new ElementRef(item.Id, ElementKind.Face, f))]);
            peeled = peeled.Count == 0 ? concealed : new HashSet<ElementRef>(peeled.Concat(concealed));
        }

        if (item.Indices.Length == 0)
        {
            // Nothing to draw (a curve has edges only), and WebGL 2 refuses drawElements with no index buffer bound,
            // even for no triangles.
            return;
        }

        Offset(_uMeshOffset, g); // faces are only ever drawn with the mesh program
        _gl.BindVertexArray(g.Faces);
        if (peeled.Count == 0 || !peeled.Any(p => p.Item == item.Id && p.Kind == ElementKind.Face))
        {
            _gl.DrawElements(Gl.Triangles, item.Indices.Length, 0);
            return;
        }

        var start = -1;
        for (var f = 0; f <= item.FaceCount; f++)
        {
            var drawn = f < item.FaceCount && !peeled.Contains(new ElementRef(item.Id, ElementKind.Face, f));
            if (drawn && start < 0)
            {
                start = f;
            }
            else if (!drawn && start >= 0)
            {
                var first = item.FaceTriangles[start];
                _gl.DrawElements(Gl.Triangles, (item.FaceTriangles[f] - first) * 3, first * 3);
                start = -1;
            }
        }
    }

    private void Offset(int uniform, GpuItem g)
    {
        var o = _drawing.OffsetOf(g.Item.Id);
        _gl.Uniform3f(uniform, o.X, o.Y, o.Z);
    }

    private void DrawEdges(List<GpuItem> items, IReadOnlyDictionary<string, ItemBodies>? bodies = null)
    {
        foreach (var g in items.Where(g => g.Edges != 0))
        {
            Offset(_uLineOffset, g); // and edges with the line program
            _gl.BindVertexArray(g.Edges);
            if (bodies?.GetValueOrDefault(g.Item.Id) is not { Hidden.Count: > 0 } of)
            {
                _gl.DrawArrays(Gl.Lines, 0, g.Item.SegmentCount * 2);
                continue;
            }

            // A hidden body's edges left out: the others in runs between them.
            var item = g.Item;
            var start = -1;
            for (var e = 0; e <= item.EdgeCount; e++)
            {
                var drawn = e < item.EdgeCount && !of.Conceals(ElementKind.Edge, e);
                if (drawn && start < 0)
                {
                    start = e;
                }
                else if (!drawn && start >= 0)
                {
                    var first = item.EdgeSegments[start];
                    _gl.DrawArrays(Gl.Lines, first * 2, (item.EdgeSegments[e] - first) * 2);
                    start = -1;
                }
            }
        }
    }

    /// <summary>
    /// A solid item's faces in the plain face colour, or, where the host says what bodies it has, each body's in its own
    /// colour and a hidden body's not at all: in runs of faces of one body, which Kerf lists body by body, so one or two
    /// calls a body. Peeled faces are left out either way.
    /// </summary>
    private void DrawSolidFaces(FrameState s, GpuItem g, Func<Vector3, Vector3>? look = null)
    {
        _gl.Uniform1f(_uMeshSided, s.Surfaces.Contains(g.Item.Id) ? (float)Math.Round(4 * s.Scale) : 0);
        SolidFaces(s, g, look);
        _gl.Uniform1f(_uMeshSided, 0);
    }

    private void SolidFaces(FrameState s, GpuItem g, Func<Vector3, Vector3>? look)
    {
        var c = s.Colours;
        look ??= own => own;
        if (s.Bodies.GetValueOrDefault(g.Item.Id) is not { } bodies || g.Item.Indices.Length == 0)
        {
            Colour3(_uMeshColour, look(c.Face));
            DrawFaces(g, s.Peeled);
            return;
        }

        var item = g.Item;
        var peeled = s.Peeled.Count > 0 && s.Peeled.Any(p => p.Item == item.Id && p.Kind == ElementKind.Face) ? s.Peeled : null;
        Offset(_uMeshOffset, g);
        _gl.BindVertexArray(g.Faces);
        var (start, body) = (-1, -1);
        for (var f = 0; f <= item.FaceCount; f++)
        {
            var of = f < item.FaceCount ? bodies.Of(ElementKind.Face, f) : -1;
            var drawn = f < item.FaceCount && !bodies.Hidden.Contains(of) && peeled?.Contains(new ElementRef(item.Id, ElementKind.Face, f)) != true;
            if (start >= 0 && (!drawn || of != body))
            {
                Colour3(_uMeshColour, look(bodies.Own ?? c.Body(bodies.ColourOf(body))));
                var first = item.FaceTriangles[start];
                _gl.DrawElements(Gl.Triangles, (item.FaceTriangles[f] - first) * 3, first * 3);
                start = -1;
            }

            if (drawn && start < 0)
            {
                (start, body) = (f, of);
            }
        }
    }

    /// <summary>
    /// The section's caps, where the plane is inside a solid. Counting in the stencil: each front face in front of a
    /// pixel counts down and each back face up, all of them cut by the plane; a closed solid leaves a non-zero count
    /// exactly where the plane lies inside it. A square on the plane is then drawn, hatched, where the count isn't
    /// zero, with the depth test, so a cap behind the model stays hidden. Peeled faces still count: a peeled solid is
    /// still a solid.
    /// </summary>
    private void DrawCaps(FrameState s, int index, List<GpuItem> solid, Matrix4x4 mvp)
    {
        // A box's caps one face at a time: counted with only that face's plane cutting, drawn within the other five.
        var plane = s.Sections[index];
        var c = s.Colours;
        _gl.Clear(Gl.StencilBufferBit);
        _gl.ColorMask(false, false, false, false);
        _gl.DepthMask(false);
        _gl.Disable(Gl.DepthTest);
        _gl.Enable(Gl.StencilTest);
        _gl.StencilFunc(Gl.Always, 0, 0xFF);
        _gl.Enable(Gl.CullFace);
        _gl.UseProgram(_mesh);
        SetClips(_uMeshClip, ClipsOf([plane]));
        foreach (var (cull, op) in new[] { (Gl.Back, Gl.DecrementWrap), (Gl.Front, Gl.IncrementWrap) })
        {
            _gl.CullFace(cull);
            _gl.StencilOp(Gl.Keep, Gl.Keep, op);
            foreach (var g in solid.Where(x => !s.Surfaces.Contains(x.Item.Id)))
            {
                DrawFaces(g, new HashSet<ElementRef>(), s.Bodies.GetValueOrDefault(g.Item.Id));
            }
        }

        _gl.Disable(Gl.CullFace);
        _gl.ColorMask(true, true, true, true);
        _gl.DepthMask(true);
        _gl.Enable(Gl.DepthTest);
        _gl.StencilFunc(Gl.NotEqual, 0, 0xFF);
        _gl.StencilOp(Gl.Keep, Gl.Keep, Gl.Keep);

        // A square on the plane covering the scene, with hatching at 45° to its sides, 2 mm apart (or finer for a small model).
        var bounds = s.Scene.Bounds;
        var extent = MathF.Max(bounds.IsEmpty ? 1 : bounds.Diagonal, 1e-3f);
        var n = Vector3.Normalize(plane.Normal);
        var centre = (bounds.IsEmpty ? Vector3.Zero : bounds.Centre);
        centre += n * (plane.Offset - Vector3.Dot(n, centre));
        var helper = MathF.Abs(n.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitX;
        var u = Vector3.Normalize(Vector3.Cross(helper, n));
        var v = Vector3.Cross(n, u);
        var spacing = MathF.Min(2, extent / 30);
        var across = Vector3.Normalize(u + v) / spacing;
        _gl.UseProgram(_cap);
        _gl.UniformMatrix4(_uCapMvp, Columns(mvp));
        _gl.Uniform3f(_uCapCentre, centre.X, centre.Y, centre.Z);
        _gl.Uniform3f(_uCapU, u.X * extent, u.Y * extent, u.Z * extent);
        _gl.Uniform3f(_uCapV, v.X * extent, v.Y * extent, v.Z * extent);
        Colour3(_uCapColour, c.Cap);
        Colour3(_uCapHatch, c.Hatch);
        _gl.Uniform3f(_uCapAcross, across.X, across.Y, across.Z);
        SetClips(_uCapClip, ClipsOf(s.Sections, except: index));
        _gl.BindVertexArray(_quad);
        _gl.DrawArrays(Gl.Triangles, 0, 6);
        _gl.Disable(Gl.StencilTest);
    }

    /// <summary>The axes' length in the scene, so they're <see cref="AxisPixels"/> long on screen however far the origin is.</summary>
    private static float AxisLength(FrameState s) => PixelSize(s, Vector3.Zero) * (float)(AxisPixels * s.Scale);

    /// <summary>
    /// What's drawn round the model and isn't the model: the ground (the grid, the X and Y axes along it, the bed's fill),
    /// the bed's outline and build volume, and the axes from the origin. All translucent, after the model's solid faces
    /// and edges and without writing depth, so they never hide each other or what's drawn after. The axes show faintly
    /// where the model hides them, so the origin is never lost inside a part centred on it.
    /// </summary>
    private void DrawSurroundings(FrameState s, Matrix4x4 view, Matrix4x4 depthMvp)
    {
        if (!s.Grid && !s.Origin && s.Bed is null)
        {
            return;
        }

        var c = s.Colours;
        var aspect = (float)s.Width / s.Height;
        var (centre, reach) = GroundGrid.Extent(s.Camera, s.Scene.Bounds, aspect);
        var reaching = new Vector3(reach, reach, 0);
        var area = s.Grid || s.Origin ? new Bounds(centre - reaching, centre + reaching) : Bounds.Empty;
        var bed = s.Bed?.Volume ?? Bounds.Empty;
        var axis = s.Origin ? AxisLength(s) : 0;
        var held = s.Scene.Bounds.Union(area).Union(bed).Union(new Bounds(Vector3.Zero, new Vector3(axis)));
        var wide = view * s.Camera.Projection(aspect, held);
        var plane = area.Union(bed);

        _gl.Enable(Gl.Blend);
        _gl.BlendFunc(Gl.SourceAlpha, Gl.OneMinusSourceAlpha);
        _gl.DepthMask(false);
        _gl.UseProgram(_ground);
        _gl.UniformMatrix4(_uGroundMvp, Columns(wide));
        _gl.UniformMatrix4(_uGroundDepth, Columns(depthMvp));
        _gl.Uniform4f(_uGroundArea, plane.Min.X, plane.Min.Y, plane.Max.X, plane.Max.Y);
        var eye = s.Camera.Eye;
        var forward = s.Camera.Forward;
        _gl.Uniform3f(_uGroundEye, eye.X, eye.Y, eye.Z);
        _gl.Uniform3f(_uGroundForward, forward.X, forward.Y, forward.Z);
        _gl.Uniform1f(_uGroundOrtho, s.Camera.Orthographic ? 1 : 0);
        _gl.Uniform3f(_uGroundFadeFrom, centre.X, centre.Y, centre.Z);
        _gl.Uniform1f(_uGroundReach, reach);
        _gl.Uniform1f(_uGroundScale, (float)s.Scale);
        _gl.Uniform1f(_uGroundGrid, s.Grid ? 1 : 0);
        _gl.Uniform1f(_uGroundAxes, s.Origin ? 1 : 0);
        _gl.Uniform4f(_uGroundRule, GroundGrid.MinPixels, MathF.Log10(GroundGrid.Finest), MathF.Log10(GroundGrid.Coarsest), 0);
        _gl.Uniform2f(_uGroundAlphas, GroundGrid.MinorAlpha, GroundGrid.MajorAlpha);
        Colour3(_uGroundColour, c.Grid);
        Colour3(_uGroundX, c.AxisX);
        Colour3(_uGroundY, c.AxisY);
        var bedColour = s.Warning is null ? c.Bed : c.Warning;
        Colour3(_uGroundBedColour, bedColour);
        _gl.Uniform4f(_uGroundBed, bed.Min.X, bed.Min.Y, bed.Max.X, bed.Max.Y);
        _gl.Uniform1f(_uGroundBedAlpha, s.Bed is null ? 0 : BedFill);
        _gl.BindVertexArray(_quad);
        _gl.DrawArrays(Gl.Triangles, 0, 6);

        if (s.Bed is { } printer)
        {
            UpdateBedLines(printer, bedColour, c.Bed);
            WorldProgram(s, wide, depthMvp, Matrix4x4.Identity, 1.5, BedOutline);
            _gl.BindVertexArray(_bedLines);
            _gl.DrawArrays(Gl.Triangles, 0, 4 * 6);
            _gl.Uniform1f(_uWorldAlpha, BedVolume);
            _gl.DrawArrays(Gl.Triangles, 4 * 6, 8 * 6);
        }

        if (s.Origin)
        {
            UpdateAxisLines(c);
            var model = Matrix4x4.CreateScale(axis);
            _gl.BindVertexArray(_axisLines);
            // Where the model hides them, faintly; then where it doesn't, fully.
            WorldProgram(s, model * wide, depthMvp, model, AxisWidth, HiddenAxes);
            _gl.DepthFunc(Gl.Greater);
            _gl.DrawArrays(Gl.Triangles, 0, 3 * 6);
            _gl.DepthFunc(Gl.LessOrEqual);
            _gl.Uniform1f(_uWorldAlpha, 1);
            _gl.DrawArrays(Gl.Triangles, 0, 3 * 6);
        }

        _gl.DepthMask(true);
        _gl.Disable(Gl.Blend);
    }

    private void WorldProgram(FrameState s, Matrix4x4 mvp, Matrix4x4 depthMvp, Matrix4x4 model, double width, float alpha)
    {
        _gl.UseProgram(_world);
        _gl.UniformMatrix4(_uWorldMvp, Columns(mvp));
        _gl.UniformMatrix4(_uWorldModel, Columns(model));
        _gl.UniformMatrix4(_uWorldDepth, Columns(depthMvp));
        _gl.Uniform2f(_uWorldViewport, s.Width, s.Height);
        _gl.Uniform1f(_uWorldWidth, (float)(width * s.Scale));
        Colour3(_uWorldTint, Vector3.One);
        _gl.Uniform1f(_uWorldAlpha, alpha);
    }

    /// <summary>The bed's outline on Z = 0 (four segments, in its colour, or the warning's), then its build volume (the
    /// top's four and the four uprights).</summary>
    private void UpdateBedLines(PrinterBed bed, Vector3 outline, Vector3 volume)
    {
        var key = (bed, outline, volume);
        if (Equals(key, _bedKey))
        {
            return;
        }

        _bedKey = key;
        if (_bedLines != 0)
        {
            _gl.DeleteVertexArray(_bedLines);
        }

        var b = bed.Volume;
        Vector3 At(int x, int y, int z) => new(x == 0 ? b.Min.X : b.Max.X, y == 0 ? b.Min.Y : b.Max.Y, z == 0 ? 0 : b.Max.Z);
        var data = new List<float>();
        (int, int)[] around = [(0, 0), (1, 0), (1, 1), (0, 1)];
        for (var i = 0; i < 4; i++)
        {
            var (x0, y0) = around[i];
            var (x1, y1) = around[(i + 1) % 4];
            AddThick(data, At(x0, y0, 0), At(x1, y1, 0), outline);
        }

        for (var i = 0; i < 4; i++)
        {
            var (x0, y0) = around[i];
            var (x1, y1) = around[(i + 1) % 4];
            AddThick(data, At(x0, y0, 1), At(x1, y1, 1), volume);
            AddThick(data, At(x0, y0, 0), At(x0, y0, 1), volume);
        }

        _bedLines = _gl.VertexArray(Bytes([.. data]), [], ThickLayout);
    }

    /// <summary>The axes from the origin, a unit long (scaled to their size on screen as they're drawn), in their colours.</summary>
    private void UpdateAxisLines(ViewerColours c)
    {
        var key = (c.AxisX, c.AxisY, c.AxisZ);
        if (Equals(key, _axisKey))
        {
            return;
        }

        _axisKey = key;
        if (_axisLines != 0)
        {
            _gl.DeleteVertexArray(_axisLines);
        }

        var data = new List<float>();
        AddThick(data, Vector3.Zero, Vector3.UnitX, c.AxisX);
        AddThick(data, Vector3.Zero, Vector3.UnitY, c.AxisY);
        AddThick(data, Vector3.Zero, Vector3.UnitZ, c.AxisZ);
        _axisLines = _gl.VertexArray(Bytes([.. data]), [], ThickLayout);
    }

    /// <summary>Ghosted items: translucent in their tint, without writing depth, their edges faint, after the rest.</summary>
    private void DrawGhosts(FrameState s, List<GpuItem> visible, Matrix4x4 mvp, Matrix4x4 view, Vector4[] clip)
    {
        var ghosts = visible.Where(g => s.Ghosts.ContainsKey(g.Item.Id)).ToList();
        if (ghosts.Count == 0)
        {
            return;
        }

        _gl.Enable(Gl.Blend);
        _gl.BlendFunc(Gl.SourceAlpha, Gl.OneMinusSourceAlpha);
        _gl.DepthMask(false);
        _gl.Enable(Gl.CullFace);
        _gl.CullFace(Gl.Back);   // only the near side, so overlapping layers don't muddy it
        _gl.UseProgram(_mesh);
        _gl.UniformMatrix4(_uMeshMvp, Columns(mvp));
        _gl.UniformMatrix4(_uMeshView, Columns(view));
        SetClips(_uMeshClip, clip);
        // Pushed back further than solid faces are, so where a ghost's face lies on a solid one (the rest of the model
        // round the step that made it, which shares its faces) the solid face wins and isn't veiled by its own ghost.
        _gl.Enable(Gl.PolygonOffsetFill);
        _gl.PolygonOffset(2, 2);
        foreach (var g in ghosts.OrderBy(g => s.Ghosts[g.Item.Id].Through))
        {
            var ghost = s.Ghosts[g.Item.Id];
            if (ghost.Through)
            {
                _gl.Disable(Gl.DepthTest);
            }

            _gl.Uniform1f(_uMeshAlpha, ghost.Opacity);
            if (ghost.Mix >= 1)
            {
                Colour3(_uMeshColour, ghost.Tint);
                DrawFaces(g, s.Peeled);
            }
            else
            {
                // Its own colours kept (each body's, where the host gives them), faded and mixed with the tint.
                DrawSolidFaces(s, g, ghost.Over);
            }
        }

        _gl.Enable(Gl.DepthTest);
        _gl.Disable(Gl.PolygonOffsetFill);
        _gl.Disable(Gl.CullFace);
        _gl.UseProgram(_line);
        _gl.UniformMatrix4(_uLineMvp, Columns(mvp));
        SetClips(_uLineClip, clip);
        foreach (var g in ghosts.Where(g => !s.Ghosts[g.Item.Id].Through))
        {
            var ghost = s.Ghosts[g.Item.Id];
            var tint = ghost.Over(s.Colours.Edge);
            _gl.Uniform4f(_uLineColour, tint.X, tint.Y, tint.Z, ghost.LineOpacity);
            DrawEdges([g]);
        }

        _gl.DepthMask(true);
        _gl.Disable(Gl.Blend);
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
        SetClips(_uLineClip, NoClips);
        _gl.Uniform1f(_uLineDashed, 0);
        _gl.Uniform4f(_uLineColour, c.CubeText.X, c.CubeText.Y, c.CubeText.Z, 1);
        _gl.Uniform3f(_uLineOffset, 0, 0, 0); // not an item's: left at the last item's, an exploded view moved it off the cube
        _gl.BindVertexArray(_cubeOutline);
        _gl.DrawArrays(Gl.Lines, 0, _cubeOutlineCount);
        _gl.Viewport(0, 0, s.Width, s.Height);
    }

    // ----- The viewer's own overlays, in pixels (C17)

    // The keyboard pointer: a crosshair of four arms round a gap, so what's under it shows, each arm a line in the accent
    // colour over a wider one in the cube's face colour, so it's seen on a light face and a dark one alike.
    private void DrawPointer(FrameState s, PointerFrame p)
    {
        var px = (float)s.Scale;
        float gap = 4 * px, arm = 10 * px, thin = MathF.Max(1, MathF.Round(px)), wide = thin + 2 * px;
        foreach (var (colour, width) in new[] { (s.Colours.CubeFace, wide), (s.Colours.Accent, thin) })
        {
            var half = width / 2;
            var grow = (width - thin) / 2;
            OverlayRect(s, new PixelRect(p.X - gap - arm - grow, p.Y - half, arm + 2 * grow, width), colour, 0);
            OverlayRect(s, new PixelRect(p.X + gap - grow, p.Y - half, arm + 2 * grow, width), colour, 0);
            OverlayRect(s, new PixelRect(p.X - half, p.Y - gap - arm - grow, width, arm + 2 * grow), colour, 0);
            OverlayRect(s, new PixelRect(p.X - half, p.Y + gap - grow, width, arm + 2 * grow), colour, 0);
        }
    }

    private void DrawOverlays(FrameState s)
    {
        if (s.Toolbar is null && s.Stack is null && s.Box is null && s.Handles.Count == 0 && s.Notes.Count == 0 && !s.Origin && s.Warning is null &&
            s.Remark is null && s.Problems is null && s.Measures is null && s.Entry is null && s.Level is null && s.Pointer is null)
        {
            return;
        }

        _gl.Disable(Gl.DepthTest);
        _gl.Enable(Gl.Blend);
        _gl.BlendFunc(Gl.SourceAlpha, Gl.OneMinusSourceAlpha);
        _gl.UseProgram(_overlay);
        _gl.Uniform2f(_uOverlayViewport, s.Width, s.Height);
        _gl.BindVertexArray(_quad);
        var c = s.Colours;
        var edge = Vector3.Lerp(c.CubeFace, c.CubeText, 0.35f);
        var button = c.Button;

        if (s.Origin)
        {
            DrawAxisLetters(s);
        }

        if ((s.Warning ?? s.Remark) is { } said)
        {
            DrawWarning(s, said, warning: s.Warning is not null);
        }

        if (s.Box is { } box)
        {
            // Wholly inside: a solid outline; crossing: a dashed one (AutoCAD's convention, vision.md).
            var colour = box.Inside ? c.Accent : c.Hover;
            OverlayRect(s, box.Rect, colour, 0, alpha: 0.12f);
            var px = (float)s.Scale;
            var r = box.Rect;
            foreach (var side in new[] { r with { Height = px }, r with { Y = r.Y + r.Height - px, Height = px }, r with { Width = px }, r with { X = r.X + r.Width - px, Width = px } })
            {
                OverlayRect(s, side, colour, 0, dashed: !box.Inside);
            }
        }

        if (s.Notes.Count > 0)
        {
            DrawNotes(s, edge);
        }

        if (s.Problems is { } problems)
        {
            DrawProblemLabels(s, problems);
            DrawLegend(s, problems.Legend);
        }

        if (s.Measures is { } measures)
        {
            DrawMeasureLabels(s, measures);
        }

        foreach (var handle in s.Handles)
        {
            OverlayRect(s, handle.Rect, handle.Active ? c.Hover : c.Accent, handle.Rect.Width / 2);
        }

        if (s.Stack is { } stack && stack.Rows.Length > 0)
        {
            // Each label drawn at exactly its row's size on screen, on whole pixels: a texel to a pixel, as sharp as the
            // app's own text.
            var rows = stack.Rows.Select(Snap).ToArray();
            var labels = LabelTexture(stack.Labels, (int)rows[0].Width, (int)rows[0].Height, TextSize * s.Scale);
            OverlayPanel(s, stack.Panel, edge, c.CubeFace);
            for (var i = 0; i < rows.Length; i++)
            {
                OverlayRect(s, rows[i], stack.Hovered == i ? c.Hover : button, (float)(4 * s.Scale), labels, i, rows.Length,
                            text: stack.Hovered == i ? c.HoverText : null);
            }
        }

        if (s.Toolbar is { } toolbar && toolbar.Buttons.Length > 0)
        {
            var buttons = toolbar.Buttons.Select(Snap).ToArray();
            var labels = LabelTexture(toolbar.Items.Select(i => i.Label).ToArray(), (int)buttons[0].Width, (int)buttons[0].Height, TextSize * s.Scale);
            OverlayPanel(s, toolbar.Bar, edge, c.CubeFace);
            for (var i = 0; i < buttons.Length; i++)
            {
                OverlayRect(s, buttons[i], toolbar.Hovered == i ? c.Hover : button, (float)(Toolbar.Radius * s.Scale), labels, i, buttons.Length,
                            text: toolbar.Hovered == i ? c.HoverText : null);
            }
        }

        if (s.Level is { } level)
        {
            var rect = Snap(level.Rect);
            var labels = LabelTexture([ViewCube.LevelLabel], (int)rect.Width, (int)rect.Height, TextSize * s.Scale);
            OverlayPanel(s, rect, edge, c.CubeFace);
            OverlayRect(s, rect, level.Hovered ? c.Hover : button, (float)(Toolbar.Radius * s.Scale), labels, 0, 1, text: level.Hovered ? c.HoverText : null);
        }

        if (s.Entry is { } entry)
        {
            DrawEntry(s, entry);
        }

        // Last, over every other overlay, so where the keyboard's focus is in the view is never hidden (WCAG 2.1's 2.4.7).
        if (s.Pointer is { } pointer)
        {
            DrawPointer(s, pointer);
        }

        _gl.Disable(Gl.Blend);
        _gl.Enable(Gl.DepthTest);
    }

    /// <summary>
    /// A box of text being typed (sketch mode's dimension, or a size while drawing), over everything else: its label
    /// muted, the text with a bar where the next key goes and what's selected on the accent's tint (all of it when it
    /// opens, so the next key replaces it), the unit after it, and under it, why it can't be taken in the error colour, or
    /// what's worth a look in the warning colour. Kept inside the view.
    /// </summary>
    private void DrawEntry(FrameState s, EntryBox box)
    {
        if (s.Camera.Project(box.At, s.Width, s.Height) is not { } at)
        {
            return; // behind the camera
        }

        var c = s.Colours;
        var px = (float)s.Scale;
        var rect = EntryLayout.Placed(box, at, s.Scale, s.Width, s.Height); // where a press in it is found, too (ViewerSession.EntryAt)
        var muted = Vector3.Lerp(c.CubeText, c.CubeFace, 0.45f);
        var edge = box.Problem is null ? c.Accent : c.Error;
        // A heavier edge than a note's, so it reads as the box being typed in.
        OverlayRect(s, rect with { X = rect.X - 2 * px, Y = rect.Y - 2 * px, Width = rect.Width + 4 * px, Height = rect.Height + 4 * px }, edge, 6 * px);
        OverlayRect(s, rect, c.CubeFace, 4 * px);
        var x = rect.X + MathF.Round(EntryLayout.Padding * px);
        void Part(string text, Vector3 colour, bool tinted = false)
        {
            var cell = new PixelRect(MathF.Round(x), rect.Y, MathF.Round(EntryLayout.Width(text) * px), rect.Height);
            var texture = _problemTextures.Get([text], (int)cell.Width, (int)cell.Height, NoteLayout.TextSize * s.Scale, left: true);
            OverlayRect(s, cell, tinted ? Vector3.Lerp(c.CubeFace, c.Accent, 0.35f) : c.CubeFace, tinted ? 3 * px : 0, texture, 0, 1, text: colour);
            x += cell.Width + EntryLayout.Gap * px;
        }

        if (box.Label is { } label)
        {
            Part(label, muted);
        }

        // The text in up to three runs, before, in and after what's selected, each at the typeface's own measure of what's
        // before it, so they read as one; the selected run on the accent's tint; and the caret, a bar where the next key
        // goes, when nothing is selected.
        var text = box.Text;
        var (from, to) = box.Selected ? (0, text.Length) : box.Selection is var (f, t) ? (Math.Clamp(f, 0, text.Length), Math.Clamp(t, 0, text.Length)) : (0, 0);
        (from, to) = (Math.Min(from, to), Math.Max(from, to));
        var start = EntryLayout.TextStart(box, rect, s.Scale); // x, as the label left it
        var whole = MathF.Round(EntryLayout.Width(text + "  ") * px);
        OverlayRect(s, new PixelRect(start, rect.Y, whole, rect.Height), c.CubeFace, 0);
        foreach (var (a, b, tinted) in new[] { (0, from, false), (from, to, true), (to, text.Length, false) })
        {
            if (b <= a)
            {
                continue;
            }

            var left = start + EntryLayout.Into(text, a, s.Scale);
            var width = MathF.Max(1, start + EntryLayout.Into(text, b, s.Scale) - left);
            var cell = new PixelRect(left, rect.Y + 2 * px, MathF.Round(width + (b == text.Length ? 2 * px : 0)), rect.Height - 4 * px);
            var texture = _problemTextures.Get([text[a..b]], (int)cell.Width, (int)cell.Height, NoteLayout.TextSize * s.Scale, left: true);
            OverlayRect(s, cell, tinted ? Vector3.Lerp(c.CubeFace, c.Accent, 0.35f) : c.CubeFace, 0, texture, 0, 1, text: c.CubeText);
        }

        if (from == to)
        {
            var caret = start + EntryLayout.Into(text, box.Caret ?? text.Length, s.Scale);
            OverlayRect(s, new PixelRect(caret, rect.Y + 4 * px, MathF.Max(1, MathF.Round(px)), rect.Height - 8 * px), c.CubeText, 0);
        }

        x = start + whole + EntryLayout.Gap * px;
        if (box.Suffix is { } suffix)
        {
            Part(suffix, muted);
        }

        if ((box.Problem ?? box.Warning) is { } problem)
        {
            var colour = box.Problem is null ? c.Warning : c.Error;
            var lines = EntryLayout.Lines(problem, 48);
            var line = MathF.Round(EntryLayout.ProblemLine * px);
            var width = MathF.Round(MathF.Min(EntryLayout.ProblemWidth, lines.Max(l => l.Length) * 6.4f + 16) * px);
            var panel = new PixelRect(rect.X, rect.Y + rect.Height + 6 * px, width, lines.Count * line + 6 * px);
            panel = panel with { X = MathF.Round(Math.Clamp(panel.X, 4 * px, Math.Max(4 * px, s.Width - panel.Width - 4 * px))) };
            if (panel.Y + panel.Height > s.Height - 4 * px)
            {
                panel = panel with { Y = rect.Y - panel.Height - 6 * px }; // above the box, near the view's foot
            }

            OverlayPanel(s, panel, colour, c.CubeFace, 4 * px);
            var cellWidth = (int)(panel.Width - 12 * px);
            var texture = _problemTextures.Get(lines, cellWidth, (int)line, NoteLayout.TextSize * s.Scale, left: true);
            for (var i = 0; i < lines.Count; i++)
            {
                OverlayRect(s, new PixelRect(panel.X + 6 * px, panel.Y + 3 * px + i * line, cellWidth, line), c.CubeFace, 0, texture, i, lines.Count, text: colour);
            }
        }
    }

    /// <summary>The labels' text size, in device-independent pixels: the app's body text (Tokens.TextBody).</summary>
    private const double TextSize = 13.5;

    /// <summary>A rectangle on whole pixels, so a label's texture lands a texel to a pixel.</summary>
    private static PixelRect Snap(PixelRect r) =>
        new(MathF.Round(r.X), MathF.Round(r.Y), MathF.Max(1, MathF.Round(r.Width)), MathF.Max(1, MathF.Round(r.Height)));

    /// <summary>Notes, centred on their points: a symbol in a small pill, longer text in a wider one.</summary>
    private void DrawNotes(FrameState s, Vector3 edge)
    {
        // Each pill on whole pixels, its texture's cells exactly its size and its text the app's small size, as #47 made
        // the toolbar's labels: a texel to a pixel, so the notes are as sharp as the app's own text.
        foreach (var group in s.Notes.GroupBy(n => NoteLayout.Width(n.Text)))
        {
            var notes = group.ToList();
            var texts = notes.Select(n => n.Text).Distinct().ToList();
            var (width, height) = NoteLayout.Size(notes[0].Text, s.Scale);
            var labels = LabelTexture(texts, width, height, NoteLayout.TextSize * s.Scale);
            foreach (var note in notes)
            {
                if (s.Camera.Project(note.At, s.Width, s.Height) is not { } at)
                {
                    continue; // behind the camera
                }

                var rect = NoteLayout.Rect(at, note.Text, s.Scale);
                OverlayPanel(s, rect, note.Colour == default ? edge : note.Colour, s.Colours.CubeFace, rect.Height / 2);
                OverlayRect(s, rect, s.Colours.CubeFace, rect.Height / 2, labels, texts.IndexOf(note.Text), texts.Count);
            }
        }
    }

    /// <summary>
    /// Each axis's letter just beyond its tip, in the background's colour on a small round pill of the axis's: the letter
    /// tells the axes apart as well as the colour does, for anyone who can't tell red from green. Over everything, as the
    /// view cube's names are, so it can always be read.
    /// </summary>
    private void DrawAxisLetters(FrameState s)
    {
        if (s.Camera.Project(Vector3.Zero, s.Width, s.Height) is not { } origin)
        {
            return; // behind the camera
        }

        var c = s.Colours;
        var size = MathF.Round((float)(16 * s.Scale));
        var labels = LabelTexture(["X", "Y", "Z"], (int)size, (int)size, NoteLayout.TextSize * s.Scale);
        var length = AxisLength(s);
        (Vector3 Axis, Vector3 Colour)[] axes = [(Vector3.UnitX, c.AxisX), (Vector3.UnitY, c.AxisY), (Vector3.UnitZ, c.AxisZ)];
        for (var i = 0; i < axes.Length; i++)
        {
            if (s.Camera.Project(axes[i].Axis * length, s.Width, s.Height) is not { } tip)
            {
                continue;
            }

            // Beyond the tip along the axis on screen; an axis pointing at the eye has no direction there, so up and right.
            var along = tip - origin;
            var direction = along.Length() > 4 * s.Scale ? Vector2.Normalize(along) : Vector2.Normalize(new Vector2(1, -1));
            var at = tip + direction * (float)(12 * s.Scale);
            var rect = Snap(new PixelRect(at.X - size / 2, at.Y - size / 2, size, size));
            OverlayRect(s, rect, axes[i].Colour, size / 2, labels, i, 3, text: c.Background);
        }
    }

    /// <summary>
    /// A warning in the view, top left (the view cube is top right), in the warning colour on a panel; or, in its place, a
    /// quieter remark in the panel's text colour. As many lines as it needs to fit beside the cube, broken after its colon
    /// and between its clauses. Laid out, and its text drawn into a texture, only when the text or the view's width
    /// changes; the texture before is deleted then, so changing numbers and resizing don't pile textures up.
    /// </summary>
    private void DrawWarning(FrameState s, string text, bool warning)
    {
        var c = s.Colours;
        var key = (text, s.Width, s.Scale);
        if (!Equals(key, _warningKey))
        {
            if (_warningTexture != 0)
            {
                _gl.DeleteTexture(_warningTexture);
                _warningTexture = 0;
            }

            _warningKey = key;
            var margin = (float)(12 * s.Scale);
            // About 6.2 pixels a character at the app's small size in Inter; the room is the view's width, clear of the cube.
            const double perCharacter = 6.2, padding = 24;
            var room = s.Width - 2 * margin - (float)(140 * s.Scale);
            _warningLines = WarningLines(text, (int)Math.Max(20, (room / s.Scale - padding) / perCharacter));
            var width = MathF.Round(MathF.Max(40, MathF.Min((float)((_warningLines.Max(l => l.Length) * perCharacter + padding) * s.Scale), room)));
            var line = MathF.Round((float)(18 * s.Scale));
            var pad = MathF.Round((float)(3 * s.Scale));
            _warningPanel = new PixelRect(MathF.Round(margin), MathF.Round(margin), width, _warningLines.Count * line + 2 * pad);
            if (_labelArtist is not null)
            {
                var (rgba, w, h) = _labelArtist(_warningLines, (int)width, (int)line, NoteLayout.TextSize * s.Scale);
                _warningTexture = _gl.Texture(rgba, w, h);
            }
        }

        var colour = warning ? c.Warning : c.CubeText;
        var edge = warning ? c.Warning : Vector3.Lerp(c.CubeFace, c.CubeText, 0.35f);
        var panel = _warningPanel;
        var rows = _warningLines.Count;
        var rowHeight = MathF.Round((float)(18 * s.Scale));
        var top = MathF.Round((float)(3 * s.Scale));
        OverlayPanel(s, panel, edge, c.CubeFace, (float)(Toolbar.Radius * s.Scale));
        for (var i = 0; i < rows; i++)
        {
            OverlayRect(s, new PixelRect(panel.X, panel.Y + top + i * rowHeight, panel.Width, rowHeight), c.CubeFace, 0, _warningTexture, i, rows, text: colour);
        }
    }

    // The warning or remark as last laid out: its text and the view's width and scale, its lines, its panel and texture.
    private object? _warningKey;
    private List<string> _warningLines = [];
    private PixelRect _warningPanel;
    private int _warningTexture;

    /// <summary>
    /// A segment's ends in clip space, clipped to the near plane (z = −w), as the thick-line shader (ThickVs) clips them
    /// before dividing by w: change one, change the other. Null if all of it is behind the near plane.
    /// </summary>
    internal static (Vector3 A, Vector3 B)? ClipToNear(Vector3 a, Vector3 b, Matrix4x4 mvp)
    {
        var ca = Vector4.Transform(new Vector4(a, 1), mvp);
        var cb = Vector4.Transform(new Vector4(b, 1), mvp);
        float da = ca.Z + ca.W, db = cb.Z + cb.W;
        if (da < 0 && db < 0)
        {
            return null;
        }

        var pa = da < 0 ? Vector3.Lerp(a, b, da / (da - db)) : a;
        var pb = db < 0 ? Vector3.Lerp(b, a, db / (db - da)) : b;
        return (pa, pb);
    }

    /// <summary>A warning in lines of at most about <paramref name="most"/> characters: its first line to its colon, then
    /// its clauses (between commas) packed onto as few lines as fit.</summary>
    internal static List<string> WarningLines(string warning, int most)
    {
        var colon = warning.IndexOf(": ", StringComparison.Ordinal);
        var lines = new List<string>();
        var rest = warning;
        if (colon > 0 && warning.Length > most)
        {
            lines.Add(warning[..(colon + 1)]);
            rest = warning[(colon + 2)..];
        }

        var current = "";
        foreach (var clause in rest.Split(", "))
        {
            var joined = current.Length == 0 ? clause : current + ", " + clause;
            if (joined.Length > most && current.Length > 0)
            {
                lines.Add(current + ",");
                current = clause;
            }
            else
            {
                current = joined;
            }
        }

        lines.Add(current);
        return lines;
    }

    /// <summary>A panel: a one-pixel edge, then the panel inside it.</summary>
    private void OverlayPanel(FrameState s, PixelRect r, Vector3 edge, Vector3 fill, float? rounded = null)
    {
        var px = (float)s.Scale;
        var radius = rounded ?? (float)(Toolbar.Radius * s.Scale);
        OverlayRect(s, r with { X = r.X - px, Y = r.Y - px, Width = r.Width + 2 * px, Height = r.Height + 2 * px }, edge, radius);
        OverlayRect(s, r, fill, radius);
    }

    private void OverlayRect(FrameState s, PixelRect r, Vector3 colour, float radius, int labels = 0, int cell = -1, int cells = 1,
                             float alpha = 1, bool dashed = false, Vector3? text = null)
    {
        _gl.Uniform4f(_uOverlayRect, r.X, r.Y, r.Width, r.Height);
        _gl.Uniform1f(_uOverlayRadius, Math.Min(radius, Math.Min(r.Width, r.Height) / 2));
        Colour3(_uOverlayColour, colour);
        Colour3(_uOverlayText, text ?? s.Colours.CubeText);
        var textured = cell >= 0 && labels != 0;
        _gl.Uniform1f(_uOverlayTextured, textured ? 1 : 0);
        _gl.Uniform1f(_uOverlayAlpha, alpha);
        _gl.Uniform1f(_uOverlayDashed, dashed ? 1 : 0);
        if (textured)
        {
            _gl.BindTexture(labels);
        }

        _gl.Uniform4f(_uOverlayUv, cell < 0 ? 0 : (float)cell / cells, 0, cell < 0 ? 0 : (float)(cell + 1) / cells, 1);
        _gl.DrawArrays(Gl.Triangles, 0, 6);
    }

    /// <summary>Labels as a texture, one cell a label (FrameTextures: made once, and deleted once a frame doesn't use it).</summary>
    private int LabelTexture(IReadOnlyList<string> labels, int cellWidth, int cellHeight, double? pixels = null) =>
        _labelTextures.Get(labels, cellWidth, cellHeight, pixels);

    /// <summary>How many textures of labels are alive now: the overlays', the problem labels' and the legend's (for tests).</summary>
    internal int LabelTextureCount => _labelTextures.Count + _problemTextures.Count + _measureTextures.Count;

    /// <summary>
    /// Textures of labels, each made once for the labels, cell size and text size it shows, and deleted after the first
    /// frame that doesn't draw it. Without that, every new set of labels (a mark's, a note's measurement as it changes)
    /// and every pixel of a resize (the legend's width follows the view's) made a texture that was never freed.
    /// </summary>
    private sealed class FrameTextures(IGl gl, LabelArtist? artist)
    {
        private readonly Dictionary<string, int> _live = [];
        private readonly HashSet<string> _used = [];

        public int Count => _live.Count;

        public int Get(IReadOnlyList<string> labels, int cellWidth, int cellHeight, double? pixels = null, bool left = false)
        {
            if (artist is null || labels.Count == 0)
            {
                return 0;
            }

            var key = $"{cellWidth}x{cellHeight}@{pixels}{(left ? "<" : "")}:" + string.Join("\u0001", labels);
            _used.Add(key);
            if (!_live.TryGetValue(key, out var texture))
            {
                var (rgba, width, height) = artist(labels, cellWidth, cellHeight, pixels, left);
                texture = gl.Texture(rgba, width, height);
                _live[key] = texture;
            }

            return texture;
        }

        /// <summary>At the end of a frame: deletes the textures it didn't draw.</summary>
        public void Sweep()
        {
            foreach (var key in _live.Keys.Where(k => !_used.Contains(k)).ToList())
            {
                gl.DeleteTexture(_live[key]);
                _live.Remove(key);
            }

            _used.Clear();
        }
    }

    /// <summary>The highlighted elements of a kind in the accent, then the hovered one (unless it is highlighted).</summary>
    private static IEnumerable<(ElementRef Element, Vector3 Colour)> Emphasised(FrameState s, ElementKind kind)
    {
        bool Concealed(ElementRef e) => s.Bodies.Count > 0 && s.Bodies.GetValueOrDefault(e.Item)?.Conceals(e.Kind, e.Index) == true;
        foreach (var e in s.Highlighted)
        {
            if (e.Kind == kind && !Concealed(e))
            {
                yield return (e, s.Colours.Accent);
            }
        }

        if (s.Hovered is { } h && h.Kind == kind && !s.Highlighted.Contains(h) && !Concealed(h))
        {
            yield return (h, s.Colours.Hover);
        }
    }

    // Lines in runs of one weight and dash, in one vertex array: none where there are no lines.
    private (int Lines, (float Width, float Dash, int First, int Count)[] Runs) Runs(IReadOnlyList<Mark> marks)
    {
        var marked = new List<float>();
        var runs = new List<(float, float, int, int)>();
        foreach (var style in marks.GroupBy(m => (m.Width, m.Dash)))
        {
            var first = marked.Count / ThickStride;
            foreach (var mark in style)
            {
                AddThick(marked, mark.From, mark.To, mark.Colour, mark.Along);
            }

            runs.Add((style.Key.Width, style.Key.Dash, first, marked.Count / ThickStride - first));
        }

        return marked.Count > 0 ? (_gl.VertexArray(Bytes([.. marked]), [], ThickLayout), [.. runs]) : (0, []);
    }

    private void UpdateOverlay(FrameState s, List<GpuItem> shown)
    {
        var key = (s.Scene, s.Highlighted, s.Hovered, s.Hidden, s.Colours, s.Ghosts, s.Marks, s.Bodies, s.Grips);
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

        if (_markLines != 0)
        {
            _gl.DeleteVertexArray(_markLines);
            (_markLines, _markRuns) = (0, []);
        }

        if (_gripLines != 0)
        {
            _gl.DeleteVertexArray(_gripLines);
            (_gripLines, _gripRuns) = (0, []);
        }

        // The marks, and the handles apart (drawn in a pass of their own), by how they're drawn, each run drawn at its own
        // weight and dash.
        (_markLines, _markRuns) = Runs(s.Marks);
        (_gripLines, _gripRuns) = Runs(s.Grips);

        var lines = new List<float>();

        foreach (var (e, colour) in Emphasised(s, ElementKind.Edge))
        {
            var item = shown.FirstOrDefault(g => g.Item.Id == e.Item)?.Item;
            if (item is not null && e.Index < item.EdgeCount)
            {
                var o = s.Scene.OffsetOf(item.Id);
                for (var seg = item.EdgeSegments[e.Index]; seg < item.EdgeSegments[e.Index + 1]; seg++)
                {
                    AddThick(lines, item.EdgePoint(2 * seg) + o, item.EdgePoint(2 * seg + 1) + o, colour);
                }
            }
        }

        var points = new List<float>();
        foreach (var (e, colour) in Emphasised(s, ElementKind.Vertex))
        {
            var item = shown.FirstOrDefault(g => g.Item.Id == e.Item)?.Item;
            if (item is not null && e.Index < item.VertexCount)
            {
                var p = item.Points[e.Index] + s.Scene.OffsetOf(item.Id);
                points.AddRange([p.X, p.Y, p.Z, colour.X, colour.Y, colour.Z]);
            }
        }

        if (lines.Count > 0)
        {
            _overlayLines = _gl.VertexArray(Bytes([.. lines]), [], ThickLayout);
            _overlayLineCount = lines.Count / ThickStride;
        }

        if (points.Count > 0)
        {
            _overlayPoints = _gl.VertexArray(Bytes([.. points]), [], [3, 3]);
            _overlayPointCount = points.Count / 6;
        }
    }

    // ----- The places a problem concerns

    /// <summary>A named edge's width, a given one's, and how much wider a hovered one is, in device-independent pixels;
    /// and how strongly a face is tinted, named or given.</summary>
    private const float NamedWidth = 5, GivenWidth = 3.5f, HoveredWider = 3, NamedTint = 0.55f, GivenTint = 0.45f, HoveredTint = 0.75f;

    // The marks' edges as thick lines, each mark's run of vertices, rebuilt when the marks or the scene change.
    private int _problemLines, _problemPoints;
    private (int First, int Count)[] _problemRuns = [];
    private int[] _problemPointOf = [];
    private object? _problemKey;

    /// <summary>
    /// The places a problem concerns, over the model: faces tinted over themselves (striped where only given), then edges
    /// heavier than the model's (dashed where only given), shown faintly where the model hides them so a failing edge at
    /// the back is still found, then points, over everything. Blended, writing no depth, so they hide nothing.
    /// </summary>
    private void DrawProblems(FrameState s, ProblemFrame p, List<GpuItem> solid, Matrix4x4 mvp, Matrix4x4 view, Vector4[] clip)
    {
        UpdateProblemGeometry(s, p, solid);
        _gl.Enable(Gl.Blend);
        _gl.BlendFunc(Gl.SourceAlpha, Gl.OneMinusSourceAlpha);
        _gl.DepthMask(false);

        // Faces, over themselves: the same triangles at the same offset give the same depths.
        _gl.Enable(Gl.PolygonOffsetFill);
        _gl.PolygonOffset(1, 1);
        _gl.UseProgram(_mesh);
        _gl.UniformMatrix4(_uMeshMvp, Columns(mvp));
        _gl.UniformMatrix4(_uMeshView, Columns(view));
        SetClips(_uMeshClip, clip);
        for (var i = 0; i < p.Marks.Count; i++)
        {
            var mark = p.Marks[i];
            if (!p.Shown[i] || mark.Element is not { Kind: ElementKind.Face } e || solid.FirstOrDefault(x => x.Item.Id == e.Item) is not { } g ||
                e.Index >= g.Item.FaceCount || s.Peeled.Contains(e))
            {
                continue;
            }

            _gl.Uniform1f(_uMeshAlpha, p.Hovered == i ? HoveredTint : mark.Given ? GivenTint : NamedTint);
            _gl.Uniform1f(_uMeshStripes, mark.Given ? (float)Math.Round(4 * s.Scale) : 0);
            Colour3(_uMeshColour, mark.Colour);
            Offset(_uMeshOffset, g);
            _gl.BindVertexArray(g.Faces);
            var first = g.Item.FaceTriangles[e.Index];
            _gl.DrawElements(Gl.Triangles, (g.Item.FaceTriangles[e.Index + 1] - first) * 3, first * 3);
        }

        _gl.Uniform1f(_uMeshStripes, 0);
        _gl.Uniform1f(_uMeshAlpha, 1);
        _gl.Disable(Gl.PolygonOffsetFill);

        // Edges: where the model hides them, thin and faint; where it doesn't, heavy.
        if (_problemLines != 0)
        {
            _gl.BindVertexArray(_problemLines);
            foreach (var hidden in new[] { true, false })
            {
                _gl.DepthFunc(hidden ? Gl.Greater : Gl.LessOrEqual);
                for (var i = 0; i < p.Marks.Count; i++)
                {
                    var (first, count) = _problemRuns[i];
                    if (count == 0)
                    {
                        continue;
                    }

                    var mark = p.Marks[i];
                    var width = (mark.Given ? GivenWidth : NamedWidth) + (p.Hovered == i ? HoveredWider : 0);
                    ThickProgram(s, mvp, Matrix4x4.Identity, hidden ? width * 0.5 : width, Vector3.One, clip);
                    _gl.Uniform1f(_uThickAlpha, hidden ? 0.4f : 1);
                    _gl.Uniform1f(_uThickDashed, mark.Given ? (float)Math.Round(5 * s.Scale) : 0);
                    _gl.DrawArrays(Gl.Triangles, first, count);
                }
            }

            _gl.Uniform1f(_uThickAlpha, 1);
            _gl.Uniform1f(_uThickDashed, 0);
            _gl.DepthFunc(Gl.LessOrEqual);
        }

        // Points (a vertex, or a place not in the scene, at its centre), over everything, so one inside is still seen.
        if (_problemPoints != 0)
        {
            _gl.Disable(Gl.DepthTest);
            _gl.UseProgram(_point);
            _gl.UniformMatrix4(_uPointMvp, Columns(mvp));
            SetClips(_uPointClip, clip);
            _gl.BindVertexArray(_problemPoints);
            for (var i = 0; i < p.Marks.Count; i++)
            {
                if (_problemPointOf[i] >= 0)
                {
                    var size = (p.Marks[i].Given ? 9 : 12) + (p.Hovered == i ? 4 : 0);
                    _gl.Uniform1f(_uPointSize, (float)(size * s.Scale));
                    _gl.DrawArrays(Gl.Points, _problemPointOf[i], 1);
                }
            }

            _gl.Enable(Gl.DepthTest);
        }

        _gl.DepthMask(true);
        _gl.Disable(Gl.Blend);
    }

    // The tints' triangles, each tint's run, made again only when the tints, the scene or what's hidden change.
    private int _tintTriangles;
    private (int First, int Count)[] _tintRuns = [];
    private object? _tintKey;

    /// <summary>
    /// Regions tinted over the model (the print checks' overhangs and thin walls) and the print bed's plane: blended,
    /// writing no depth, and drawn a little towards the eye, as their triangles lie on the model's own faces but are cut
    /// from them, so their depths can differ from the faces' by a rounding. A tint on an item that's hidden isn't drawn.
    /// </summary>
    private void DrawTints(FrameState s, Matrix4x4 mvp, Matrix4x4 view, Vector4[] clip)
    {
        var key = (s.Tints, s.Scene, s.Hidden);
        if (!Equals(key, _tintKey))
        {
            _tintKey = key;
            if (_tintTriangles != 0)
            {
                _gl.DeleteVertexArray(_tintTriangles);
                _tintTriangles = 0;
            }

            var all = new List<float>();
            _tintRuns = new (int, int)[s.Tints.Count];
            for (var i = 0; i < s.Tints.Count; i++)
            {
                var tint = s.Tints[i];
                var first = all.Count / 6;
                if (tint.Item is null || (s.Scene.Find(tint.Item) is not null && !s.Hidden.Contains(tint.Item)))
                {
                    var o = tint.Item is null ? Vector3.Zero : s.Scene.OffsetOf(tint.Item);
                    for (var k = 0; k + 5 < tint.Triangles.Length; k += 6)
                    {
                        all.AddRange([tint.Triangles[k] + o.X, tint.Triangles[k + 1] + o.Y, tint.Triangles[k + 2] + o.Z,
                                      tint.Triangles[k + 3], tint.Triangles[k + 4], tint.Triangles[k + 5]]);
                    }
                }

                _tintRuns[i] = (first, all.Count / 6 - first);
            }

            if (all.Count > 0)
            {
                _tintTriangles = _gl.VertexArray(Bytes([.. all]), [], [3, 3]);
            }
        }

        if (_tintTriangles == 0)
        {
            return;
        }

        _gl.Enable(Gl.Blend);
        _gl.BlendFunc(Gl.SourceAlpha, Gl.OneMinusSourceAlpha);
        _gl.DepthMask(false);
        _gl.Enable(Gl.PolygonOffsetFill);
        _gl.PolygonOffset(-1, -4);
        _gl.UseProgram(_mesh);
        _gl.UniformMatrix4(_uMeshMvp, Columns(mvp));
        _gl.UniformMatrix4(_uMeshView, Columns(view));
        SetClips(_uMeshClip, clip);
        _gl.Uniform3f(_uMeshOffset, 0, 0, 0);
        _gl.Uniform1f(_uMeshStripes, 0);
        _gl.BindVertexArray(_tintTriangles);
        for (var i = 0; i < s.Tints.Count; i++)
        {
            var (first, count) = _tintRuns[i];
            if (count == 0)
            {
                continue;
            }

            _gl.Uniform1f(_uMeshAlpha, s.Tints[i].Alpha);
            Colour3(_uMeshColour, s.Tints[i].Colour);
            _gl.DrawArrays(Gl.Triangles, first, count);
        }

        _gl.Uniform1f(_uMeshAlpha, 1);
        _gl.Disable(Gl.PolygonOffsetFill);
        _gl.DepthMask(true);
        _gl.Disable(Gl.Blend);
    }

    /// <summary>The marks' edges as thick-line triangles, a run for each mark (none for a face), and their points, made
    /// again only when the marks or the scene change, not every frame.</summary>
    private void UpdateProblemGeometry(FrameState s, ProblemFrame p, List<GpuItem> shown)
    {
        var key = (s.Scene, p.Marks, s.Hidden, p.Shown);
        if (Equals(key, _problemKey))
        {
            return;
        }

        _problemKey = key;
        foreach (var vao in new[] { _problemLines, _problemPoints }.Where(v => v != 0))
        {
            _gl.DeleteVertexArray(vao);
        }

        (_problemLines, _problemPoints) = (0, 0);
        var lines = new List<float>();
        var points = new List<float>();
        _problemRuns = new (int, int)[p.Marks.Count];
        _problemPointOf = new int[p.Marks.Count];
        for (var i = 0; i < p.Marks.Count; i++)
        {
            var mark = p.Marks[i];
            _problemPointOf[i] = -1;
            var item = mark.Element is { } e ? shown.FirstOrDefault(g => g.Item.Id == e.Item)?.Item : null;
            var first = lines.Count / ThickStride;
            if (mark.Element is { } inScene && item is null && s.Scene.Find(inScene.Item) is not null)
            {
                // On an item that's hidden: not drawn at all, rather than as a point that says it's somewhere else.
            }
            else if (!p.Shown[i])
            {
                // Cut away by the section, or behind what's hidden: the legend says so.
            }
            else if (mark.Element is { Kind: ElementKind.Edge } edge && item is not null && edge.Index < item.EdgeCount)
            {
                var o = s.Scene.OffsetOf(item.Id);
                var along = 0f; // how far along the edge each segment starts, so its dashes run on from the one before
                for (var seg = item.EdgeSegments[edge.Index]; seg < item.EdgeSegments[edge.Index + 1]; seg++)
                {
                    var (a, b) = (item.EdgePoint(2 * seg) + o, item.EdgePoint(2 * seg + 1) + o);
                    AddThick(lines, a, b, mark.Colour, along);
                    along += Vector3.Distance(a, b);
                }
            }
            else if (mark.Element is not { Kind: ElementKind.Face } || item is null)
            {
                // A vertex, or a place the scene hasn't got: a point where it is.
                _problemPointOf[i] = points.Count / 6;
                var at = p.Anchors[i];
                points.AddRange([at.X, at.Y, at.Z, mark.Colour.X, mark.Colour.Y, mark.Colour.Z]);
            }

            _problemRuns[i] = (first, lines.Count / ThickStride - first);
        }

        if (lines.Count > 0)
        {
            _problemLines = _gl.VertexArray(Bytes([.. lines]), [], ThickLayout);
        }

        if (points.Count > 0)
        {
            _problemPoints = _gl.VertexArray(Bytes([.. points]), [], [3, 3]);
        }
    }

    /// <summary>
    /// Each mark's label ("edge 9", as the message says it), in a pill edged in its colour (dashed where the place is only
    /// given), filled with it while hovered, so the picture and the sentence can be matched. Over everything, so a
    /// number at the back can still be read.
    /// </summary>
    private void DrawProblemLabels(FrameState s, ProblemFrame p)
    {
        var c = s.Colours;
        var labelled = Enumerable.Range(0, p.Marks.Count).Where(i => p.Labels[i] is not null && p.Marks[i].Label is not null && p.Shown[i]).ToList();
        foreach (var group in labelled.GroupBy(i => (int)p.Labels[i]!.Value.Width))
        {
            var indices = group.ToList();
            var texts = indices.Select(i => p.Marks[i].Label!).Distinct().ToList();
            var first = p.Labels[indices[0]]!.Value;
            var labels = _problemTextures.Get(texts, (int)first.Width, (int)first.Height, ProblemLayout.TextSize * s.Scale);
            foreach (var i in indices)
            {
                var rect = p.Labels[i]!.Value;
                var mark = p.Marks[i];
                var hovered = p.Hovered == i;
                var px = (float)s.Scale;
                var radius = rect.Height / 2;
                OverlayRect(s, rect with { X = rect.X - px, Y = rect.Y - px, Width = rect.Width + 2 * px, Height = rect.Height + 2 * px }, mark.Colour, radius,
                            dashed: mark.Given && !hovered);
                OverlayRect(s, rect, hovered ? mark.Colour : c.CubeFace, radius, labels, texts.IndexOf(mark.Label!), texts.Count,
                            text: hovered ? c.Background : c.CubeText);
            }
        }
    }

    /// <summary>
    /// What the marks mean, bottom left (the bed's warning is top left, the view cube top right): a line each, with a
    /// swatch drawn as the marks are, solid or dashed, so colour is never all that tells a named place from a given one.
    /// </summary>
    /// <summary>About how wide a character of the legend is at the app's small size in Inter, in device-independent pixels:
    /// a little generous, as the warning's is, so the text isn't shrunk to fit.</summary>
    private const double LegendPerCharacter = 6.2;

    private void DrawLegend(FrameState s, IReadOnlyList<LegendLine> legend)
    {
        if (legend.Count == 0)
        {
            return;
        }

        var c = s.Colours;
        var px = (float)s.Scale;
        var line = MathF.Round(18 * px);
        var pad = MathF.Round(6 * px);
        var swatch = MathF.Round(24 * px); // long enough to show two dashes, for a given place's
        var gap = MathF.Round(8 * px);
        var margin = MathF.Round(12 * px);
        // The lines' text, set from its left beside the swatch, in one texture made for the legend as it is (and the view's
        // width and scale): when any of those change it's made again, and the one before deleted (FrameTextures).
        var cellWidth = (int)MathF.Round(MathF.Max(8, MathF.Min((float)((legend.Max(l => l.Text.Length) * LegendPerCharacter + 8) * s.Scale),
                                                               s.Width - 2 * margin - swatch - gap - 2 * pad)));
        var texture = _problemTextures.Get([.. legend.Select(l => l.Text)], cellWidth, (int)line, NoteLayout.TextSize * s.Scale, left: true);
        var width = pad + swatch + gap + cellWidth + pad;
        var panel = new PixelRect(margin, s.Height - margin - legend.Count * line - 2 * pad, width, legend.Count * line + 2 * pad);
        OverlayPanel(s, panel, Vector3.Lerp(c.CubeFace, c.CubeText, 0.35f), c.CubeFace, (float)(Toolbar.Radius * s.Scale));
        for (var i = 0; i < legend.Count; i++)
        {
            var top = panel.Y + pad + i * line;
            var bar = new PixelRect(panel.X + pad, MathF.Round(top + line / 2 - 2 * px), swatch, MathF.Round(4 * px));
            if (legend[i].Swatch && legend[i].Width is { } weight)
            {
                // Drawn as the line it stands for is: its weight, its dashes, and grips at its ends if it has them.
                var h = MathF.Max(px, MathF.Round(weight * px));
                var y = MathF.Round(top + line / 2 - h / 2);
                var dash = legend[i].Dash * px;
                for (var x = bar.X; x < bar.X + swatch; x += dash > 0 ? dash * 1.8f : swatch)
                {
                    var length = MathF.Min(dash > 0 ? dash : swatch, bar.X + swatch - x);
                    OverlayRect(s, new PixelRect(MathF.Round(x), y, MathF.Max(px, MathF.Round(length)), h), legend[i].Colour, 0);
                }

                if (legend[i].Ends)
                {
                    var grip = MathF.Round(6 * px);
                    foreach (var x in new[] { bar.X, bar.X + swatch - grip })
                    {
                        OverlayRect(s, new PixelRect(MathF.Round(x), MathF.Round(top + line / 2 - grip / 2), grip, grip), legend[i].Colour, 0);
                    }
                }
            }
            else if (legend[i].Swatch)
            {
                OverlayRect(s, bar, legend[i].Colour, 0, dashed: legend[i].Given);
            }

            var cell = new PixelRect(panel.X + pad + swatch + gap, top, cellWidth, line);
            OverlayRect(s, cell, c.CubeFace, 0, texture, i, legend.Count, text: c.CubeText);
        }
    }

    // ----- A loft's joins

    private int _joinLines, _joinPoints, _joinLineCount;
    private JoinLines? _drawnJoins;

    /// <summary>
    /// The lines a loft's sections are joined along, with a halo as the measurements have, through the model but before what is
    /// hovered or picked, so an edge pointed at is still seen to be. Their geometry is made again only when they change.
    /// </summary>
    private void DrawJoins(FrameState s, Matrix4x4 mvp, Vector4[] clip)
    {
        if (!ReferenceEquals(s.Joins, _drawnJoins))
        {
            foreach (var vao in new[] { _joinLines, _joinPoints }.Where(v => v != 0))
            {
                _gl.DeleteVertexArray(vao);
            }

            (_joinLines, _joinPoints, _joinLineCount, _drawnJoins) = (0, 0, 0, s.Joins);
            if (s.Joins is { Lines.Count: > 0 } made)
            {
                var lines = new List<float>();
                foreach (var line in made.Lines)
                {
                    AddThick(lines, line.From, line.To, Vector3.One);
                }

                (_joinLines, _joinLineCount) = (_gl.VertexArray(Bytes([.. lines]), [], ThickLayout), lines.Count / ThickStride);
                var points = made.Points.SelectMany(p => new[] { p.X, p.Y, p.Z, made.Colour.X, made.Colour.Y, made.Colour.Z }).ToArray();
                _joinPoints = points.Length == 0 ? 0 : _gl.VertexArray(Bytes(points), [], [3, 3]);
            }
        }

        if (s.Joins is not { } joins || _joinLines == 0)
        {
            return;
        }

        _gl.Disable(Gl.DepthTest);
        _gl.DepthMask(false);
        _gl.BindVertexArray(_joinLines);
        foreach (var (width, colour) in new[] { (MeasureHalo, s.Colours.Background), (JoinLines.Width, joins.Colour) })
        {
            ThickProgram(s, mvp, Matrix4x4.Identity, width, colour, clip);
            _gl.DrawArrays(Gl.Triangles, 0, _joinLineCount);
        }

        if (_joinPoints != 0)
        {
            _gl.UseProgram(_point);
            _gl.UniformMatrix4(_uPointMvp, Columns(mvp));
            _gl.Uniform1f(_uPointSize, (float)(9 * s.Scale));
            SetClips(_uPointClip, clip);
            _gl.BindVertexArray(_joinPoints);
            _gl.DrawArrays(Gl.Points, 0, joins.Points.Count);
        }

        _gl.DepthMask(true);
        _gl.Enable(Gl.DepthTest);
    }

    // ----- Measurements

    /// <summary>A measurement's line, its halo (in the background's colour, so it reads over a face of any colour in
    /// either theme), and how long an arm's dashes are, in device-independent pixels.</summary>
    private const float MeasureWidth = 2, MeasureHalo = 5, MeasureDash = 5;

    // The measurements' lines as thick-line triangles in white (each draw tints them), each mark's solid run and dashed
    // run; and its points. Made again only when the marks change, not every frame.
    private int _measureLines, _measurePoints;
    private (int First, int Solid, int Dashed)[] _measureRuns = [];
    private (int First, int Count)[] _measurePointRuns = [];
    private object? _measureKey;

    /// <summary>
    /// Measurements, over everything (a distance through a solid is still seen): each line twice, a wide halo in the
    /// background's colour and then the line in its own, so it reads against the model and the background alike; an
    /// arm dashed; the points measured between as dots. Writes no depth, so it hides nothing.
    /// </summary>
    private void DrawMeasures(FrameState s, MeasureFrame m, Matrix4x4 mvp)
    {
        UpdateMeasureGeometry(m);
        _gl.Disable(Gl.DepthTest);
        _gl.DepthMask(false);
        if (_measureLines != 0)
        {
            _gl.BindVertexArray(_measureLines);
            foreach (var halo in new[] { true, false })
            {
                for (var i = 0; i < m.Marks.Count; i++)
                {
                    var (first, solid, dashed) = _measureRuns[i];
                    var tint = halo ? s.Colours.Background : m.Marks[i].Colour;
                    ThickProgram(s, mvp, Matrix4x4.Identity, halo ? MeasureHalo : MeasureWidth, tint, NoClips);
                    if (solid > 0)
                    {
                        _gl.DrawArrays(Gl.Triangles, first, solid);
                    }

                    if (dashed > 0)
                    {
                        // The halo unbroken under the dashes: dashed too, the two read as a ladder of light and dark.
                        _gl.Uniform1f(_uThickDashed, halo ? 0 : (float)Math.Round(MeasureDash * s.Scale));
                        _gl.DrawArrays(Gl.Triangles, first + solid, dashed);
                        _gl.Uniform1f(_uThickDashed, 0);
                    }
                }
            }
        }

        if (_measurePoints != 0)
        {
            _gl.UseProgram(_point);
            _gl.UniformMatrix4(_uPointMvp, Columns(mvp));
            SetClips(_uPointClip, NoClips);
            _gl.BindVertexArray(_measurePoints);
            _gl.Uniform1f(_uPointSize, (float)(7 * s.Scale));
            _gl.DrawArrays(Gl.Points, 0, _measurePointRuns.Sum(r => r.Count));
        }

        _gl.DepthMask(true);
        _gl.Enable(Gl.DepthTest);
    }

    private void UpdateMeasureGeometry(MeasureFrame m)
    {
        if (ReferenceEquals(m.Marks, _measureKey))
        {
            return;
        }

        FreeMeasureGeometry();
        _measureKey = m.Marks;
        var lines = new List<float>();
        var points = new List<float>();
        _measureRuns = new (int, int, int)[m.Marks.Count];
        _measurePointRuns = new (int, int)[m.Marks.Count];
        for (var i = 0; i < m.Marks.Count; i++)
        {
            var mark = m.Marks[i];
            var first = lines.Count / ThickStride;
            foreach (var line in mark.Lines.Where(l => !l.Dashed))
            {
                AddThick(lines, line.From, line.To, Vector3.One);
            }

            var solid = lines.Count / ThickStride - first;
            foreach (var line in mark.Lines.Where(l => l.Dashed))
            {
                AddThick(lines, line.From, line.To, Vector3.One);
            }

            _measureRuns[i] = (first, solid, lines.Count / ThickStride - first - solid);
            _measurePointRuns[i] = (points.Count / 6, mark.Points.Count);
            foreach (var p in mark.Points)
            {
                points.AddRange([p.X, p.Y, p.Z, mark.Colour.X, mark.Colour.Y, mark.Colour.Z]);
            }
        }

        if (lines.Count > 0)
        {
            _measureLines = _gl.VertexArray(Bytes([.. lines]), [], ThickLayout);
        }

        if (points.Count > 0)
        {
            _measurePoints = _gl.VertexArray(Bytes([.. points]), [], [3, 3]);
        }
    }

    private void FreeMeasureGeometry()
    {
        foreach (var vao in new[] { _measureLines, _measurePoints }.Where(v => v != 0))
        {
            _gl.DeleteVertexArray(vao);
        }

        (_measureLines, _measurePoints, _measureKey) = (0, 0, null);
    }

    /// <summary>Each measurement's value in a pill edged in its colour, over everything, so it can always be read. The
    /// text is drawn at exactly the pill's size on whole pixels (a texel to a pixel), in textures made once for the labels
    /// they show and deleted after the first frame that doesn't draw them (FrameTextures).</summary>
    private void DrawMeasureLabels(FrameState s, MeasureFrame m)
    {
        var c = s.Colours;
        var labelled = Enumerable.Range(0, m.Marks.Count).Where(i => m.Labels[i] is not null).ToList();
        foreach (var group in labelled.GroupBy(i => (int)m.Labels[i]!.Value.Width))
        {
            var indices = group.ToList();
            var texts = indices.Select(i => m.Marks[i].Label).Distinct().ToList();
            var first = m.Labels[indices[0]]!.Value;
            var labels = _measureTextures.Get(texts, (int)first.Width, (int)first.Height, MeasureLayout.TextSize * s.Scale);
            foreach (var i in indices)
            {
                var rect = m.Labels[i]!.Value;
                OverlayPanel(s, rect, m.Marks[i].Colour, c.CubeFace, rect.Height / 2);
                OverlayRect(s, rect, c.CubeFace, rect.Height / 2, labels, texts.IndexOf(m.Marks[i].Label), texts.Count, text: c.CubeText);
            }
        }
    }

    /// <summary>A segment as two triangles for the thick-line shader; <paramref name="start"/> is how far along its edge
    /// <paramref name="a"/> is, so a dashed edge's dashes run on from one segment to the next.</summary>
    internal static void AddThick(List<float> data, Vector3 a, Vector3 b, Vector3 colour, float start = 0)
    {
        foreach (var (along, side) in new[] { (0f, -1f), (1f, -1f), (1f, 1f), (0f, -1f), (1f, 1f), (0f, 1f) })
        {
            data.AddRange([a.X, a.Y, a.Z, b.X, b.Y, b.Z, along, side, colour.X, colour.Y, colour.Z, start]);
        }
    }

    /// <summary>
    /// How far along a dashed edge each end of a segment is, in pixels, as the thick-line shader (ThickVs) works it out
    /// for its corners (without the half width they reach past the ends): change one, change the other. By distance along
    /// the segment on screen, so the dashes are the same at every angle. Null if the segment is all behind the eye.
    /// </summary>
    internal static (float A, float B)? DashAlong(Vector3 a, Vector3 b, float start, Matrix4x4 mvp, Vector2 viewport)
    {
        if (ClipToNear(a, b, mvp) is not var (pa, pb))
        {
            return null;
        }

        var ca = Vector4.Transform(new Vector4(pa, 1), mvp);
        var cb = Vector4.Transform(new Vector4(pb, 1), mvp);
        var half = viewport * 0.5f;
        var d = new Vector2(cb.X, cb.Y) / cb.W * half - new Vector2(ca.X, ca.Y) / ca.W * half;
        var len = d.Length();
        var units = Vector3.Distance(pa, pb);
        var perUnit = units > 1e-9f ? len / units : 0;
        var from = (start + Vector3.Distance(pa, a)) * perUnit;
        return (from, from + len);
    }

    /// <summary>Whether a point so many pixels along a dashed edge is in a gap between dashes, as the shader says.</summary>
    internal static bool InGap(float along, float dash)
    {
        var m = along % (2 * dash);
        return (m < 0 ? m + 2 * dash : m) < dash * 0.8f;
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
/// With <paramref name="pixels"/>, the text is that size; without, the largest that fits.
/// With <paramref name="left"/>, each label starts at its cell's left rather than centred in it (the legend's lines, set
/// beside their swatches).
public delegate (byte[] Rgba, int Width, int Height) LabelArtist(IReadOnlyList<string> labels, int cellWidth, int cellHeight, double? pixels = null,
                                                                  bool left = false);
