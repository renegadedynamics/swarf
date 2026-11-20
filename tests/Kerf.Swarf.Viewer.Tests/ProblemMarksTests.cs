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
}
