using System.Numerics;
using Kerf.Modeling;
using Kerf.Swarf.Scene;
using Xunit;

namespace Kerf.Swarf.Viewer.Tests;

/// <summary>
/// Measurements drawn in the view (the roadmap's "Measure and context"): a line or an arc with its value, over the model
/// with a halo so it reads on any face in either theme; like the grid and a failure's marks, never picked, never fitted
/// to, never part of the scene; and their labels' textures freed as they change and as the view is resized.
/// </summary>
public sealed class MeasuresTests
{
    private const int W = 800, H = 600;
    private static readonly Vector3 Ink = new(0.1f, 0.1f, 0.15f);

    private readonly RecordingGl _gl = new();
    private readonly ViewerSession _session;

    public MeasuresTests()
    {
        _session = new ViewerSession(labels: null, time: new ManualTime());
        _session.Resize(W, H, 1);
        _session.GlReady(_gl);
        _session.Scene = new SceneModel([SceneItem.FromShape("box", new Box(30, 20, 10))]);
    }

    /// <summary>A distance across the box, top to bottom, and an angle's arc with its two dashed arms.</summary>
    private static IReadOnlyList<MeasureMark> Marks() =>
    [
        new("10 mm", new Vector3(0, 0, 0), Ink) { Lines = [new MeasureLine(new Vector3(0, 0, 5), new Vector3(0, 0, -5))], Points = [new Vector3(0, 0, 5), new Vector3(0, 0, -5)] },
        new("90°", new Vector3(10, 5, 5), Ink)
        {
            Lines = [new MeasureLine(new Vector3(15, 2, 5), new Vector3(13, 0, 5)), new MeasureLine(new Vector3(15, 10, 5), new Vector3(12, 10, 5), Dashed: true)],
        },
    ];

    [Fact]
    public void A_measurement_is_drawn_over_the_model_with_a_halo_its_arms_dashed()
    {
        _session.Measures = Marks();
        _gl.Draws.Clear();
        _gl.DrawUniforms.Clear();
        _session.Render();

        // Thick-line draws after the model: each mark twice, a wide halo first and then the line, with the depth test off
        // so a distance through the solid is still seen, and writing no depth, so it hides nothing.
        var thick = _gl.DrawUniforms.Select((u, i) => (u, i)).Where(x => x.u.ContainsKey("width") && !_gl.Draws[x.i].DepthTest).ToList();
        var halos = thick.Where(x => x.u["width"] == 5).ToList();
        var lines = thick.Where(x => x.u["width"] == 2).ToList();
        Assert.Equal(3, halos.Count); // the distance's line; the angle's solid run and its dashed arm
        Assert.Equal(3, lines.Count);
        Assert.All(thick, x => Assert.False(_gl.Draws[x.i].DepthWrite));
        Assert.Equal(1, thick.Count(x => x.u["dashed"] > 0)); // the arm: its line dashed over an unbroken halo
        Assert.True(halos.Max(h => h.i) < lines.Min(l => l.i)); // every halo under every line

        // The points measured between, as dots over everything.
        Assert.Contains(_gl.Draws, d => d.Call.StartsWith("DrawArrays 0", StringComparison.Ordinal) && !d.DepthTest);
    }

    [Fact]
    public void Measurements_are_never_picked_never_fitted_to_and_never_part_of_the_scene()
    {
        _session.FitAll(animate: false);
        var without = _session.Camera.Pose;
        var items = _session.Scene.Items;
        var bounds = _session.Scene.Bounds;

        // A measurement reaching far beyond the box.
        var far = new Vector3(0, 0, 60);
        _session.Measures = [new MeasureMark("55 mm", far, Ink) { Lines = [new MeasureLine(new Vector3(0, 0, 5), far)], Points = [far] }];
        _session.FitAll(animate: false);
        Assert.Equal(without, _session.Camera.Pose);
        Assert.Same(items, _session.Scene.Items);
        Assert.Equal(bounds, _session.Scene.Bounds);
        Assert.Equal(bounds, _session.ModelBounds);

        var p = _session.Camera.Project(far, W, H)!.Value;
        Assert.Null(_session.PickAt(p.X, p.Y, ElementKinds.All).Top);
        var picks = new List<PickResult>();
        _session.Picked += (pick, _) => picks.Add(pick);
        _session.PointerDown(p.X, p.Y, PointerButton.Left);
        _session.PointerUp(p.X, p.Y, PointerButton.Left, Modifiers.None);
        Assert.Null(Assert.Single(picks).Top);
    }

    [Fact]
    public void Lines_are_built_once_for_a_set_of_marks_not_every_frame()
    {
        _session.Measures = Marks();
        _session.Render();
        var built = _gl.Calls.Count(c => c.StartsWith("VertexArray", StringComparison.Ordinal));
        for (var i = 0; i < 10; i++)
        {
            _session.Render();
        }

        Assert.Equal(built, _gl.Calls.Count(c => c.StartsWith("VertexArray", StringComparison.Ordinal)));

        // New marks: the old lines are deleted with the new ones made, so they don't pile up.
        var live = _gl.LiveVertexArrays.Count;
        for (var i = 0; i < 20; i++)
        {
            _session.Measures = [.. Marks().Select(m => m with { Label = $"{i} mm" })];
            _session.Render();
        }

        Assert.Equal(live, _gl.LiveVertexArrays.Count);
    }

    [Fact]
    public void Their_lines_are_freed_when_the_last_marks_go()
    {
        _session.Render();
        var without = _gl.LiveVertexArrays.Count;
        _session.Measures = Marks();
        _session.Render();
        Assert.True(_gl.LiveVertexArrays.Count > without);

        _session.Measures = [];
        _session.Render();
        Assert.Equal(without, _gl.LiveVertexArrays.Count);

        // And made again when marks come back.
        _session.Measures = Marks();
        _session.Render();
        Assert.True(_gl.LiveVertexArrays.Count > without);
    }

    [Fact]
    public void A_label_is_kept_clear_of_the_toolbar_beside_the_picks()
    {
        IReadOnlyList<MeasureMark> marks = [new("25 mm", Vector3.Zero, Ink)];
        var toolbar = new PixelRect(60, 90, 300, 36);
        var free = MeasureLayout.Labels(marks, _ => new Vector2(100, 100), 1)[0]!.Value;
        Assert.True(Overlaps(free, toolbar)); // where it would be: under the toolbar
        var clear = MeasureLayout.Labels(marks, _ => new Vector2(100, 100), 1, [toolbar])[0]!.Value;
        Assert.False(Overlaps(clear, toolbar));
        Assert.Equal(free.X, clear.X); // moved down out of the way, as two labels are moved apart
    }

    private static bool Overlaps(PixelRect a, PixelRect b) => a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;

    [Fact]
    public void Two_labels_close_together_dont_cover_each_other()
    {
        IReadOnlyList<MeasureMark> marks = [new("25 mm", Vector3.Zero, Ink), new("1: 25 mm", new Vector3(0.01f, 0, 0), Ink)];
        var rects = MeasureLayout.Labels(marks, a => new Vector2(100 + a.X, 100), 1);
        var (a, b) = (rects[0]!.Value, rects[1]!.Value);
        Assert.False(a.Y < b.Y + b.Height && b.Y < a.Y + a.Height && a.X < b.X + b.Width && b.X < a.X + a.Width);
        Assert.Equal(MathF.Round(a.X), a.X); // on whole pixels, so the text is sharp
    }

    [Fact]
    public void A_mark_moves_with_its_shape_in_an_exploded_view()
    {
        var by = new Vector3(0, 0, 30);
        var moved = Marks()[0].Moved(by);
        Assert.Equal(new Vector3(0, 0, 35), moved.Lines[0].From);
        Assert.Equal(new Vector3(0, 0, 30), moved.LabelAt);
        Assert.Equal(new Vector3(0, 0, 25), moved.Points[1]);
        var still = Marks()[0];
        Assert.Same(still, still.Moved(Vector3.Zero)); // unmoved: the same mark, so nothing is built again
    }

    /// <summary>A label artist that draws nothing, so the renderer makes its textures as the app's does.</summary>
    private static (byte[] Rgba, int Width, int Height) Blank(IReadOnlyList<string> labels, int w, int h, double? pixels, bool left) =>
        (new byte[w * labels.Count * h * 4], w * labels.Count, h);

    [Fact]
    public void Label_textures_stay_bounded_across_resizes_and_changing_measurements()
    {
        var gl = new RecordingGl();
        var session = new ViewerSession(labels: Blank, time: new ManualTime());
        session.Resize(W, H, 1);
        session.GlReady(gl);
        session.Scene = new SceneModel([SceneItem.FromShape("box", new Box(30, 20, 10))]);
        session.Render();
        var without = gl.LiveTextures.Count; // the view cube's names
        session.Measures = Marks();
        session.Render();
        var settled = gl.LiveTextures.Count;
        Assert.True(settled > without);

        // Every pixel of a resize, and every scale a window moved between screens might have.
        for (var i = 0; i < 80; i++)
        {
            session.Resize(300 + 7 * i, 200 + 3 * i, 1 + i % 3 * 0.25);
            session.Render();
        }

        Assert.InRange(gl.LiveTextures.Count, 1, settled + 1);

        // A measurement that changes with every edit, kept and current, each a text of its own.
        session.Resize(W, H, 1);
        for (var i = 0; i < 60; i++)
        {
            session.Measures = [.. Marks().Select((m, k) => m with { Label = $"{k + 1}: {i}.{k} mm" })];
            session.Render();
        }

        Assert.InRange(gl.LiveTextures.Count, 1, settled + 1);

        // None left: every texture of theirs is deleted.
        session.Measures = [];
        session.Render();
        Assert.Equal(without, gl.LiveTextures.Count);
    }
}
