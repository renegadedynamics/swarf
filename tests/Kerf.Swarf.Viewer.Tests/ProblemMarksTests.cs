using System.Numerics;
using Kerf.Modeling;
using Kerf.Swarf.Scene;
using Xunit;

namespace Kerf.Swarf.Viewer.Tests;

/// <summary>
/// The places a problem concerns, drawn over the model (the roadmap's "Legible failure"): a named place and a given one
/// drawn differently, labelled, hovered from either side, framed on request, and like the grid never picked, never
/// fitted to and never part of the scene.
/// </summary>
public sealed class ProblemMarksTests
{
    private const int W = 800, H = 600;
    private static readonly Vector3 Red = new(0.8f, 0.1f, 0.1f), Quiet = new(0.6f, 0.4f, 0.4f);

    private readonly RecordingGl _gl = new();
    private readonly ViewerSession _session;

    public ProblemMarksTests()
    {
        _session = new ViewerSession(labels: null, time: new ManualTime());
        _session.Resize(W, H, 1);
        _session.GlReady(_gl);
        _session.Scene = new SceneModel([SceneItem.FromShape("box", new Box(30, 20, 10))]);
    }

    private SceneItem Box => _session.Scene.Find("box")!;

    private static ElementRef Edge(int i) => new("box", ElementKind.Edge, i);

    private static ElementRef Face(int i) => new("box", ElementKind.Face, i);

    /// <summary>Two edges Kerf named, one given, and a face given.</summary>
    private IReadOnlyList<ProblemMark> Marks() =>
    [
        new(Vector3.Zero, Red, Given: false) { Element = Edge(0), Label = "edge 0" },
        new(Vector3.Zero, Red, Given: false) { Element = Edge(2), Label = "edge 2" },
        new(Vector3.Zero, Quiet, Given: true) { Element = Edge(5), Label = "edge 5" },
        new(Vector3.Zero, Quiet, Given: true) { Element = Face(1), Label = "face 1" },
    ];

    [Fact]
    public void A_named_edge_is_drawn_solid_and_heavier_a_given_one_dashed_and_thinner_and_a_given_face_striped()
    {
        _session.ProblemMarks = Marks();
        _gl.Draws.Clear();
        _gl.DrawUniforms.Clear();
        _session.Render();

        // The marks' edges: thick-line draws with a width, after the model's own lines. Each is drawn twice, faintly
        // where the model hides it and then fully; the full ones are the last of each.
        var thick = _gl.DrawUniforms.Select((u, i) => (u, i)).Where(x => x.u.ContainsKey("width") && x.u.ContainsKey("dashed")).ToList();
        var full = thick.Where(x => _gl.Draws[x.i].DepthFunc == Drawing.Gl.LessOrEqual && x.u["alpha"] == 1).Select(x => x.u).ToList();
        var named = full.Where(u => u["dashed"] == 0 && u["width"] == 5).ToList();
        var given = full.Where(u => u["dashed"] > 0 && u["width"] == 3.5f).ToList();
        Assert.Equal(2, named.Count);
        Assert.Single(given);
        var hidden = thick.Where(x => _gl.Draws[x.i].DepthFunc == Drawing.Gl.Greater).ToList();
        Assert.Equal(3, hidden.Count);
        Assert.All(hidden, x => Assert.True(x.u["alpha"] < 1));

        // The given face: tinted, striped, blended, and writing no depth, so it hides nothing.
        var faceDraws = _gl.DrawUniforms.Select((u, i) => (u, i)).Where(x => x.u.GetValueOrDefault("stripes") > 0).ToList();
        var face = Assert.Single(faceDraws);
        Assert.True(face.u["alpha"] < 1);
        Assert.Equal((true, false, true), (_gl.Draws[face.i].DepthTest, _gl.Draws[face.i].DepthWrite, _gl.Draws[face.i].Blend));

        // The model's own faces and lines aren't dashed or striped.
        Assert.All(_gl.DrawUniforms.Where(u => u.ContainsKey("stripes") && !ReferenceEquals(u, face.u)), u => Assert.Equal(0, u["stripes"]));
    }

    [Fact]
    public void Marks_are_never_picked_never_fitted_to_and_never_part_of_the_scene()
    {
        _session.FitAll(animate: false);
        var without = _session.Camera.Pose;
        var items = _session.Scene.Items;

        // A point mark far from the box: where it's drawn, nothing is picked.
        var far = new Vector3(0, 0, 40);
        _session.ProblemMarks = [.. Marks(), new ProblemMark(far, Red, Given: false) { Label = "a point" }];
        _session.FitAll(animate: false);
        Assert.Equal(without, _session.Camera.Pose);
        Assert.Same(items, _session.Scene.Items);
        Assert.Equal(new Bounds(new Vector3(-15, -10, -5), new Vector3(15, 10, 5)).Max, _session.Scene.Bounds.Max);

        var p = _session.Camera.Project(far, W, H)!.Value;
        Assert.Null(_session.PickAt(p.X, p.Y, ElementKinds.All).Top);
        var picks = new List<PickResult>();
        _session.Picked += (pick, _) => picks.Add(pick);
        _session.PointerDown(p.X, p.Y, PointerButton.Left);
        _session.PointerUp(p.X, p.Y, PointerButton.Left, Modifiers.None);
        Assert.Null(Assert.Single(picks).Top);
    }

    [Fact]
    public void Hovering_a_mark_or_its_label_says_which_and_the_host_can_hover_one_without_an_echo()
    {
        // An edge in sight, as the second mark, pointed at by its middle.
        Vector2 Middle(int e) => _session.Camera.Project((Box.BoundsOf(ElementKind.Edge, e).Min + Box.BoundsOf(ElementKind.Edge, e).Max) / 2, W, H)!.Value;
        var seen = Enumerable.Range(0, Box.EdgeCount).First(e => _session.PickAt(Middle(e).X, Middle(e).Y, ElementKinds.All).Top?.Element == Edge(e));
        var marks = Marks().ToList();
        marks[1] = marks[1] with { Element = Edge(seen), Label = $"edge {seen}" };
        marks[0] = marks[0] with { Element = Edge(seen == 0 ? 1 : 0) };
        _session.ProblemMarks = marks;
        var heard = new List<int?>();
        _session.MarkHovered += i => heard.Add(i);
        var p = Middle(seen);
        _session.PointerMove(p.X, p.Y);
        Assert.Equal(1, _session.HoveredMark);
        Assert.Equal([1], heard);

        _session.PointerLeave();
        Assert.Null(_session.HoveredMark);
        Assert.Equal([1, null], heard);

        // From the host (its mention hovered in the inspector): shown hovered, with no event back.
        _session.HoveredMark = 3;
        Assert.Equal(3, _session.HoveredMark);
        Assert.Equal(2, heard.Count);
    }

    [Fact]
    public void Each_label_points_at_its_place_and_two_close_labels_dont_cover_each_other()
    {
        var anchors = new[] { new Vector3(0, 0, 0), new Vector3(0.01f, 0, 0) };
        IReadOnlyList<ProblemMark> marks = [new(anchors[0], Red, false) { Label = "edge 1" }, new(anchors[1], Red, false) { Label = "edge 2" }];
        var rects = ProblemLayout.Labels(marks, anchors, a => new Vector2(100 + a.X, 100), 1);
        var (a, b) = (rects[0]!.Value, rects[1]!.Value);
        Assert.True(a.Y + a.Height <= b.Y || b.Y + b.Height <= a.Y);

        // An edge's label points at the middle of the edge itself, so an arc's sits on the arc.
        var edge = ProblemLayout.Anchor(_session.Scene, new ProblemMark(Vector3.Zero, Red, false) { Element = Edge(0) });
        Assert.InRange(Vector3.Distance(edge, (Box.BoundsOf(ElementKind.Edge, 0).Min + Box.BoundsOf(ElementKind.Edge, 0).Max) / 2), 0, 1e-3f);
    }

    [Fact]
    public void Framing_the_marks_looks_at_them_closer_than_the_whole_model()
    {
        _session.FitAll(animate: false);
        var whole = _session.Camera.Pose;
        Assert.False(_session.FitMarks(animate: false)); // nothing to frame: the view is left alone
        Assert.Equal(whole, _session.Camera.Pose);

        _session.ProblemMarks = [new ProblemMark(Vector3.Zero, Red, false) { Element = Edge(0), Label = "edge 0" }];
        Assert.True(_session.FitMarks(animate: false));
        Assert.NotEqual(whole, _session.Camera.Pose);
        var bounds = Box.BoundsOf(ElementKind.Edge, 0);
        foreach (var corner in bounds.Corners())
        {
            var p = _session.Camera.Project(corner, W, H)!.Value;
            Assert.InRange(p.X, 0, W);
            Assert.InRange(p.Y, 0, H);
        }
    }

    [Fact]
    public void A_legend_with_no_marks_is_still_drawn_so_saying_nothing_is_marked_is_seen()
    {
        _gl.Draws.Clear();
        _session.Render();
        var without = _gl.Draws.Count;

        _session.Legend = [new LegendLine("Kerf didn't say where this failed, so nothing is marked", Quiet, false) { Swatch = false }];
        _gl.Draws.Clear();
        _session.Render();
        Assert.Equal(without + 3, _gl.Draws.Count); // the panel's edge and fill, and the line's text: no swatch
    }

    [Fact]
    public void The_legend_is_drawn_and_marks_gone_are_drawn_no_more()
    {
        _session.ProblemMarks = Marks();
        _session.Legend = [new LegendLine("Edges 0 and 2: Kerf says the fillet fails here", Red, false),
                           new LegendLine("Edge 5 and face 1: what the fillet was given", Quiet, true)];
        _gl.DrawUniforms.Clear();
        _session.Render();
        Assert.Contains(_gl.DrawUniforms, u => u.GetValueOrDefault("stripes") > 0);

        _session.ProblemMarks = [];
        _session.Legend = [];
        _gl.DrawUniforms.Clear();
        _gl.Draws.Clear();
        _session.Render();
        Assert.DoesNotContain(_gl.DrawUniforms, u => u.GetValueOrDefault("stripes") > 0 || u.GetValueOrDefault("dashed") > 0);
    }

    // ----- What the review found (pull request 165)

    /// <summary>A label artist that draws nothing, so the renderer makes its textures as the app's does.</summary>
    private static (byte[] Rgba, int Width, int Height) Blank(IReadOnlyList<string> labels, int w, int h, double? pixels, bool left) =>
        (new byte[w * labels.Count * h * 4], w * labels.Count, h);

    [Fact]
    public void Label_textures_stay_bounded_across_resizes_new_marks_and_changing_notes()
    {
        var gl = new RecordingGl();
        var session = new ViewerSession(labels: Blank, time: new ManualTime());
        session.Resize(W, H, 1);
        session.GlReady(gl);
        session.Scene = new SceneModel([SceneItem.FromShape("box", new Box(30, 20, 10))]);
        session.ProblemMarks = Marks();
        session.Legend = [new LegendLine("Edges 0 and 2: where Kerf says the fillet failed", Red, false),
                          new LegendLine("Edge 5 and face 1: given to the fillet; Kerf didn't say which failed", Quiet, true)];
        session.Render();
        var settled = gl.LiveTextures.Count;

        // Every pixel of a resize changes the legend's width once it's clamped to the view's: a narrow view, widening.
        for (var i = 0; i < 60; i++)
        {
            session.Resize(200 + i, H, 1);
            session.Render();
        }

        Assert.InRange(gl.LiveTextures.Count, 1, settled + 1);

        // Every new set of marks has labels of its own.
        session.Resize(W, H, 1);
        for (var i = 0; i < 30; i++)
        {
            session.ProblemMarks = [new ProblemMark(Vector3.Zero, Red, false) { Element = Edge(i % 12), Label = $"edge {i}" },
                                    new ProblemMark(Vector3.Zero, Red, false) { Element = Edge((i + 1) % 12), Label = $"edge {i + 100}" }];
            session.Legend = [new LegendLine($"Edges {i} and {i + 100}: where Kerf says the fillet failed", Red, false)];
            session.Render();
        }

        Assert.InRange(gl.LiveTextures.Count, 1, settled + 1);

        // Another user of the same textures: a note whose text changes, as a measurement does while it's dragged.
        session.ProblemMarks = [];
        session.Legend = [];
        for (var i = 0; i < 30; i++)
        {
            session.Notes = [new Note(Vector3.Zero, $"{i} mm", Red)];
            session.Render();
        }

        Assert.InRange(gl.LiveTextures.Count, 1, settled);
        Assert.Contains(gl.Calls, c => c.StartsWith("DeleteTexture", StringComparison.Ordinal));
    }

    /// <summary>Pixels along a segment of a dashed edge, from one end, and whether each is in a gap.</summary>
    private static bool[] Pattern(Vector2 direction, float pixels)
    {
        // Clip space straight onto the viewport: world (x, y) is clip (x, y), so a pixel is 2 / width of x.
        var viewport = new Vector2(W, H);
        var a = Vector3.Zero;
        var b = new Vector3(direction.X * pixels * 2 / W, direction.Y * pixels * 2 / H, 0);
        var (from, to) = Drawing.Renderer.DashAlong(a, b, 0, Matrix4x4.Identity, viewport)!.Value;
        Assert.Equal(0, from, 3);
        Assert.Equal(pixels, to, 2); // its length on screen, at any angle
        return [.. Enumerable.Range(0, (int)pixels).Select(t => Drawing.Renderer.InGap(from + (to - from) * t / pixels, 5))];
    }

    [Theory]
    [InlineData(0)]
    [InlineData(45)]
    [InlineData(90)]
    [InlineData(135)]
    [InlineData(-45)]
    public void A_given_edge_is_dashed_the_same_at_every_angle_on_screen(double degrees)
    {
        var r = degrees * Math.PI / 180;
        var pattern = Pattern(new Vector2((float)Math.Cos(r), (float)Math.Sin(r)), 100);
        Assert.Equal(Pattern(Vector2.UnitX, 100), pattern);
        Assert.Contains(true, pattern);
        Assert.Contains(false, pattern);

        // The shader dashes by that distance, not by the pixel's x + y, which is the same all along a line at 45°.
        _session.ProblemMarks = Marks();
        _session.Render();
        var thickLines = Assert.Single(_gl.Shaders.Distinct(), sh => sh.Contains("in vec2 dash;", StringComparison.Ordinal));
        Assert.DoesNotContain("gl_FragCoord", thickLines, StringComparison.Ordinal);
        Assert.Contains(_gl.Shaders, sh => sh.Contains("layout(location = 4) in float start;", StringComparison.Ordinal));
    }

    [Fact]
    public void A_dashed_edge_s_segments_carry_how_far_along_it_each_starts_so_the_dashes_run_on()
    {
        _session.Scene = new SceneModel([SceneItem.FromShape("disc", new Cylinder(10, 4))]);
        var disc = _session.Scene.Find("disc")!;
        var circle = Enumerable.Range(0, disc.EdgeCount).First(e => disc.EdgeSegments[e + 1] - disc.EdgeSegments[e] > 4);
        _session.ProblemMarks = [new ProblemMark(Vector3.Zero, Quiet, true) { Element = new ElementRef("disc", ElementKind.Edge, circle) }];
        _gl.DrawUniforms.Clear();
        _gl.DrawnArrays.Clear();
        _session.Render();
        var dashed = _gl.DrawUniforms.Select((u, i) => (u, i)).First(x => x.u.GetValueOrDefault("dashed") > 0);
        var (data, sizes) = _gl.VertexData[_gl.DrawnArrays[dashed.i]];
        Assert.Equal([3, 3, 2, 3, 1], sizes);
        var starts = Enumerable.Range(0, data.Length / 12).Where(v => v % 6 == 0).Select(v => data[v * 12 + 11]).ToList();
        Assert.Equal(0, starts[0]);
        Assert.True(starts.Zip(starts.Skip(1)).All(p => p.Second > p.First), "each segment starts further along than the one before");
        Assert.InRange(starts[^1], 2 * MathF.PI * 10 * 0.8f, 2 * MathF.PI * 10);
    }

    [Fact]
    public void A_place_cut_away_by_the_section_isnt_labelled_and_the_legend_says_how_many_are_shown()
    {
        // Edges on the box's top and its bottom; the section box keeps only the lower half.
        Vector3 Middle(int e) => (Box.BoundsOf(ElementKind.Edge, e).Min + Box.BoundsOf(ElementKind.Edge, e).Max) / 2;
        var top = Enumerable.Range(0, Box.EdgeCount).First(e => Middle(e).Z > 4 && MathF.Abs(Middle(e).X) < 1);
        var bottom = Enumerable.Range(0, Box.EdgeCount).First(e => Middle(e).Z < -4 && MathF.Abs(Middle(e).X) < 1);
        _session.ProblemMarks = [new ProblemMark(Vector3.Zero, Red, false) { Element = Edge(top), Label = $"edge {top}" },
                                 new ProblemMark(Vector3.Zero, Red, false) { Element = Edge(bottom), Label = $"edge {bottom}" }];
        _session.Legend = [new LegendLine($"Edges {top} and {bottom}: where Kerf says the fillet failed", Red, false)];
        Assert.Equal([true, true], _session.MarksShown);

        _session.SectionBox = new SectionBox(new Vector3(-20, -20, -20), new Vector3(20, 20, 0));
        Assert.Equal([false, true], _session.MarksShown);
        var labels = ProblemLayout.Labels(_session.ProblemMarks, _session.MarkAnchors, p => _session.Camera.Project(p, W, H), 1, _session.MarksShown);
        Assert.Null(labels[0]);
        Assert.NotNull(labels[1]);
        var said = _session.LegendShown[^1];
        Assert.Equal($"1 of 2 shown: edge {top} is cut away by the section", said.Text);
        Assert.False(said.Swatch);

        _session.SectionBox = null;
        Assert.Equal([true, true], _session.MarksShown);
        Assert.Single(_session.LegendShown);
    }

    [Fact]
    public void A_marked_edge_on_a_hidden_shape_isnt_drawn_as_a_point_and_the_legend_says_it_is_hidden()
    {
        _session.ProblemMarks = [new ProblemMark(Vector3.Zero, Red, false) { Element = Edge(0), Label = "edge 0" }];
        _session.Legend = [new LegendLine("Edge 0: where Kerf says the fillet failed", Red, false)];
        _session.Hidden = new HashSet<string> { "box" };
        _gl.DrawUniforms.Clear();
        _gl.Calls.Clear();
        _session.Render();
        Assert.DoesNotContain(_gl.DrawUniforms, u => u.ContainsKey("size") && u.GetValueOrDefault("size") >= 9); // no point mark
        Assert.DoesNotContain(_gl.DrawUniforms, u => u.GetValueOrDefault("width") >= 3.5f);
        Assert.Equal([false], _session.MarksShown);
        Assert.Equal("0 of 1 shown: edge 0 is on a hidden shape", _session.LegendShown[^1].Text);
    }
}
