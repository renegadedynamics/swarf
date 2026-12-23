using System.Numerics;
using Kerf.Modeling;
using Kerf.Swarf.Scene;
using Kerf.Swarf.Viewer.Drawing;
using Xunit;

namespace Kerf.Swarf.Viewer.Tests;

/// <summary>What the view draws round the model: the ground grid, the origin and its axes, and the printer's bed. None of
/// it is the scene's, so none of it is picked or fitted to.</summary>
public sealed class SurroundingsTests
{
    private const int W = 800, H = 600;

    private readonly RecordingGl _gl = new();
    private readonly ViewerSession _session;

    public SurroundingsTests()
    {
        _session = new ViewerSession(labels: null, time: new ManualTime());
        _session.Resize(W, H, 1);
        _session.GlReady(_gl);
        // 30 × 20 × 10, centred on the origin: half of it below the grid.
        _session.Scene = new SceneModel([SceneItem.FromShape("box", new Box(30, 20, 10))]);
    }

    // ----- The grid's spacing

    [Theory]
    [InlineData(0.01f, 1f)]    // close in: the finest is 1 mm, however close
    [InlineData(0.05f, 1f)]
    [InlineData(0.2f, 10f)]    // 1 mm lines would be 5 pixels apart: too close, so 10 mm
    [InlineData(1f, 10f)]
    [InlineData(1.3f, 100f)]
    [InlineData(10f, 100f)]
    [InlineData(20f, 1000f)]
    [InlineData(1000f, 1000f)] // far out: the coarsest is a metre
    public void The_grid_steps_in_decades_as_the_view_zooms(float perPixel, float spacing)
    {
        Assert.Equal(spacing, GroundGrid.At(perPixel).Spacing, 3);
    }

    [Fact]
    public void The_finest_lines_are_never_closer_than_the_least_spacing_so_the_grid_never_turns_solid()
    {
        for (var perPixel = 0.125f; perPixel < 100; perPixel *= 1.07f)
        {
            var (spacing, fade) = GroundGrid.At(perPixel);
            Assert.True(spacing / perPixel >= GroundGrid.MinPixels - 1e-3f, $"{spacing} mm lines {spacing / perPixel} pixels apart");
            Assert.True(spacing / perPixel < 10 * GroundGrid.MinPixels + 1e-3f, $"{spacing} mm lines {spacing / perPixel} pixels apart: a decade too coarse");
            Assert.InRange(fade, 0, 1);
        }
    }

    [Fact]
    public void Zooming_fades_lines_in_and_out_without_a_jump_as_the_spacing_steps_a_decade()
    {
        // Just either side of the step from 10 mm to 100 mm: every line's opacity is as it was.
        var (fineBefore, fadeBefore) = GroundGrid.At(1.2499f);
        var (fineAfter, fadeAfter) = GroundGrid.At(1.2501f);
        Assert.Equal((10f, 100f), (fineBefore, fineAfter));
        var before = GroundGrid.Alphas(fadeBefore); // 10, 100 and 1000 mm lines
        var after = GroundGrid.Alphas(fadeAfter);   // 100, 1000 and 10000 mm lines
        Assert.Equal(0, before.Fine, 2);                 // the 10 mm lines have faded out
        Assert.Equal(before.Tenth, after.Fine, 2);       // 100 mm lines: as faint as the finest get, either side
        Assert.Equal(before.Hundredth, after.Tenth, 2);  // 1 m lines: as heavy as any, either side

        // Midway through the decade, every tenth line is heavier than the rest.
        var middle = GroundGrid.Alphas(GroundGrid.At(0.35f).Fade);
        Assert.True(middle.Fine > 0 && middle.Fine < middle.Tenth && middle.Tenth < middle.Hundredth);
    }

    [Fact]
    public void The_grid_reaches_well_beyond_what_is_looked_at()
    {
        var (centre, radius) = GroundGrid.Extent(_session.Camera, _session.Scene.Bounds, (float)W / H);
        Assert.Equal(0, centre.Z);
        Assert.True(radius > 3 * Vector3.Distance(_session.Camera.Eye, Vector3.Zero));
        _session.Orthographic = true;
        (centre, radius) = GroundGrid.Extent(_session.Camera, _session.Scene.Bounds, (float)W / H);
        Assert.Equal(0, centre.Z);
        Assert.True(radius > 3 * _session.Camera.Pose.Half);
    }

    // ----- Never picked, never fitted to

    [Fact]
    public void The_grid_and_the_axes_are_never_picked()
    {
        _session.ShowGrid = true;
        _session.ShowOrigin = true;
        _session.Bed = PrinterBed.Common[0];
        var (yaw, pitch) = Camera.Looking(Camera.Isometric);
        _session.MoveTo(Camera.Fitting(new Bounds(new Vector3(-100), new Vector3(100)), yaw, pitch, (float)W / H), animate: false);
        // A point of the grid well clear of the box, and the X axis's tip.
        foreach (var point in new[] { new Vector3(60, -40, 0), new Vector3(_session.Camera.PerPixel(Vector3.Zero, H) * 60, 0, 0) })
        {
            var p = _session.Camera.Project(point, W, H)!.Value;
            Assert.True(p.X is > 0 and < W && p.Y is > 0 and < H);
            Assert.Null(_session.PickAt(p.X, p.Y, ElementKinds.All).Top);
        }

        var box = _session.InBox(new PixelRect(0, 0, W, H), inside: false);
        Assert.All(box, e => Assert.Equal("box", e.Item));
    }

    [Fact]
    public void Fitting_the_view_ignores_the_grid_the_origin_and_the_bed()
    {
        _session.FitAll(animate: false);
        var without = _session.Camera.Pose;
        _session.ShowGrid = true;
        _session.ShowOrigin = true;
        _session.Bed = PrinterBed.Common[3]; // 360 mm across, round a 30 mm box
        _session.FitAll(animate: false);
        Assert.Equal(without, _session.Camera.Pose);
        Assert.Equal(new SceneItem[] { _session.Scene.Find("box")! }, _session.Scene.Items);
    }

    // ----- Drawn

    [Fact]
    public void Nothing_is_drawn_round_the_model_until_the_host_asks()
    {
        _gl.Calls.Clear();
        _session.Render();
        Assert.DoesNotContain(_gl.Calls, c => c == "DrawArrays 4 0 6"); // no ground, no letters
        Assert.DoesNotContain(_gl.Calls, c => c == "DrawArrays 4 0 18");
    }

    [Fact]
    public void The_axes_stay_the_same_size_on_screen_at_any_zoom()
    {
        float Length()
        {
            var o = _session.Camera.Project(Vector3.Zero, W, H)!.Value;
            var tip = _session.Camera.Project(Vector3.UnitZ * _session.Camera.PerPixel(Vector3.Zero, H) * Drawing.Renderer.AxisPixels, W, H)!.Value;
            return (tip - o).Length();
        }

        var before = Length();
        _session.Wheel(W / 2.0, H / 2.0, 4);
        Assert.Equal(before, Length(), 0.5f);
    }


    [Fact]
    public void A_long_warning_is_broken_into_lines_after_its_colon_and_between_its_clauses()
    {
        var warning = "Doesn't fit the bed (Small, 100 × 100 × 100 mm): 20 mm past its right edge, 10 mm past its front";
        Assert.Equal([warning], Drawing.Renderer.WarningLines(warning, 200));
        Assert.Equal(["Doesn't fit the bed (Small, 100 × 100 × 100 mm):", "20 mm past its right edge,", "10 mm past its front"],
                     Drawing.Renderer.WarningLines(warning, 30));
        Assert.Equal(["Doesn't fit the bed (Small, 100 × 100 × 100 mm):", "20 mm past its right edge, 10 mm past its front"],
                     Drawing.Renderer.WarningLines(warning, 60));
    }


    [Fact]
    public void The_shaders_rule_takes_its_constants_from_the_grids_so_the_two_copies_cant_drift()
    {
        // The rule is written twice, GroundGrid.At in C# and the ground shader per pixel. Its numbers are only in C#: the
        // shader gets them as uniforms and has none of its own.
        _session.ShowGrid = true;
        _session.Render();
        Assert.Equal([GroundGrid.MinPixels, MathF.Log10(GroundGrid.Finest), MathF.Log10(GroundGrid.Coarsest), 0], _gl.UniformValue("rule"));
        Assert.Equal([GroundGrid.MinorAlpha, GroundGrid.MajorAlpha], _gl.UniformValue("alphas"));
        var shader = Drawing.Renderer.GroundFs;
        Assert.Contains("perPixel * rule.x", shader);
        Assert.Contains("clamp(ceil(log(wanted) / LN10), rule.y, rule.z)", shader);
        Assert.Contains("t = t * t * (3.0 - 2.0 * t)", shader); // the fade's smoothing, as At's
        Assert.DoesNotContain("8.0", shader);
        Assert.DoesNotContain("0.42", shader);
        // One derivative of the world, divided by each spacing: not fwidth of world / spacing, which seams where the
        // spacing steps a decade.
        Assert.Contains("vec2 fw = fwidth(world.xy)", shader);
        Assert.DoesNotContain("fwidth(c)", shader);
    }

    // ----- Depth and blending, pass by pass

    private (string Call, bool DepthTest, int DepthFunc, bool DepthWrite, bool Blend) Drawn(string call) => _gl.Draws.Single(d => d.Call == call);

    [Fact]
    public void The_ground_is_drawn_blended_and_depth_tested_without_writing_depth_and_the_state_is_put_back()
    {
        _gl.Draws.Clear();
        _session.Render();
        var without = (_gl.Enabled.ToHashSet(), _gl.DepthFunction, _gl.DepthWrite);

        _session.ShowGrid = true;
        _session.ShowOrigin = true;
        _session.Bed = PrinterBed.Common[0];
        _gl.Draws.Clear();
        _session.Render();
        var ground = _gl.Draws.First(d => d.Call == "DrawArrays 4 0 6");
        Assert.Equal((true, Drawing.Gl.LessOrEqual, false, true), (ground.DepthTest, ground.DepthFunc, ground.DepthWrite, ground.Blend));
        var outline = Drawn("DrawArrays 4 0 24");
        var volume = Drawn("DrawArrays 4 24 48");
        Assert.All(new[] { outline, volume }, d => Assert.Equal((true, Drawing.Gl.LessOrEqual, false, true), (d.DepthTest, d.DepthFunc, d.DepthWrite, d.Blend)));

        // The axes twice: where the model hides them (depth greater), then where it doesn't.
        var axes = _gl.Draws.Where(d => d.Call == "DrawArrays 4 0 18").ToList();
        Assert.Equal(2, axes.Count);
        Assert.Equal((true, Drawing.Gl.Greater, false, true), (axes[0].DepthTest, axes[0].DepthFunc, axes[0].DepthWrite, axes[0].Blend));
        Assert.Equal((true, Drawing.Gl.LessOrEqual, false, true), (axes[1].DepthTest, axes[1].DepthFunc, axes[1].DepthWrite, axes[1].Blend));

        // What's drawn after them (the view cube) sees the state as it was, and the frame ends as one without them does.
        var after = _gl.Draws.SkipWhile(d => d != axes[1]).Skip(1).First();
        Assert.Equal((Drawing.Gl.LessOrEqual, true, false), (after.DepthFunc, after.DepthWrite, after.Blend));
        Assert.Equal(without, (_gl.Enabled.ToHashSet(), _gl.DepthFunction, _gl.DepthWrite), new EnabledComparer());
    }

    private sealed class EnabledComparer : IEqualityComparer<(HashSet<int>, int, bool)>
    {
        public bool Equals((HashSet<int>, int, bool) a, (HashSet<int>, int, bool) b) => a.Item1.SetEquals(b.Item1) && a.Item2 == b.Item2 && a.Item3 == b.Item3;
        public int GetHashCode((HashSet<int>, int, bool) obj) => 0;
    }

    [Fact]
    public void Lines_through_the_eye_are_clipped_at_the_near_plane_so_they_dont_swing_across_the_view()
    {
        // The eye inside the build volume, in perspective: some of the bed's edges pass behind it.
        var bed = PrinterBed.Common[0];
        _session.Bed = bed;
        var volume = bed.Volume;
        _session.MoveTo(new CameraPose(volume.Centre, 0.3f, -0.2f), animate: false);
        var camera = _session.Camera;
        var mvp = camera.View() * camera.Projection((float)W / H, volume);
        var corners = volume.Corners();
        var behind = 0;
        foreach (var (i, j) in new[] { (0, 1), (1, 3), (3, 2), (2, 0), (4, 5), (5, 7), (7, 6), (6, 4), (0, 4), (1, 5), (2, 6), (3, 7) })
        {
            var (a, b) = (corners[i], corners[j]);
            var depthA = Vector3.Dot(a - camera.Eye, camera.Forward);
            var depthB = Vector3.Dot(b - camera.Eye, camera.Forward);
            behind += depthA < 0 || depthB < 0 ? 1 : 0;
            if (Drawing.Renderer.ClipToNear(a, b, mvp) is not { } clipped)
            {
                Assert.True(depthA < 0 && depthB < 0, "only a segment wholly behind the eye is dropped");
                continue;
            }

            // Both ends now in front of the eye and on the segment: drawn where the segment is, not mirrored through it.
            foreach (var p in new[] { clipped.A, clipped.B })
            {
                var clip = Vector4.Transform(new Vector4(p, 1), mvp);
                Assert.True(clip.Z + clip.W >= -1e-3f && clip.W > 0, $"{a}–{b} clipped to {p}, behind the eye");
                var along = Vector3.Cross(p - a, b - a).Length() / (b - a).Length();
                Assert.True(along < 1e-2f, $"{p} isn't on {a}–{b}");
            }
        }

        Assert.True(behind > 0, "the test's eye should have edges passing behind it");
        _session.Render(); // and drawing it doesn't fail
        Assert.Null(_session.Failure);
    }

    // ----- The bed's fit: by size alone

    private static readonly PrinterBed Mk4 = new("test-mk4", "Test MK4", 250, 210, 220);

    private static Bounds Box(float x, float y, float z, Vector3? at = null) =>
        new Bounds(-new Vector3(x, y, z) / 2, new Vector3(x, y, z) / 2).Moved(at ?? Vector3.Zero);

    [Fact]
    public void A_model_smaller_than_the_bed_fits_wherever_it_is()
    {
        Assert.Equal(BedFit.Fits, Mk4.Check(Box(60, 40, 30)));
        Assert.Equal(BedFit.Fits, Mk4.Check(Box(60, 40, 30, at: new Vector3(-500, 900, 40)))); // far off the bed: a slicer places it
        Assert.Equal(BedFit.Fits, Mk4.Check(Box(250, 210, 220)));                              // exactly the bed
    }

    [Fact]
    public void A_model_that_fits_only_turned_is_a_quiet_note_not_a_warning()
    {
        var fit = Mk4.Check(Box(200, 240, 50));
        Assert.Null(fit.Problem);
        Assert.Equal("Fits the bed (Test MK4, 250 × 210 × 220 mm) only turned a quarter turn", fit.Note);
    }

    [Fact]
    public void A_model_too_long_too_wide_or_too_tall_says_what_and_by_how_much()
    {
        Assert.Equal("Too big for the bed (Test MK4, 250 × 210 × 220 mm): 300 mm long (the bed is 250 mm)", Mk4.Check(Box(300, 100, 50)).Problem);
        Assert.Equal("Too big for the bed (Test MK4, 250 × 210 × 220 mm): 255 mm wide (the bed is 210 mm deep)", Mk4.Check(Box(220, 255, 50)).Problem);
        Assert.Equal("Too big for the bed (Test MK4, 250 × 210 × 220 mm): 240 mm tall (it prints up to 220 mm)", Mk4.Check(Box(50, 50, 240)).Problem);
        Assert.Equal("Too big for the bed (Test MK4, 250 × 210 × 220 mm): 300 mm long (the bed is 250 mm), 230 mm wide (the bed is 210 mm deep), " +
                     "240 mm tall (it prints up to 220 mm)", Mk4.Check(Box(300, 230, 240)).Problem);
        Assert.Null(Mk4.Check(Box(300, 100, 50)).Note);
    }

    [Fact]
    public void Partly_below_the_bed_its_own_height_counts()
    {
        Assert.Equal(BedFit.Fits, Mk4.Check(new Bounds(new Vector3(-10, -10, -150), new Vector3(10, 10, 50)))); // 200 mm tall
        Assert.NotNull(Mk4.Check(new Bounds(new Vector3(-10, -10, -150), new Vector3(10, 10, 100))).Problem); // 250 mm tall
    }

    [Fact]
    public void Where_the_bed_is_put_doesnt_change_the_verdict()
    {
        foreach (var model in new[] { Box(60, 40, 30), Box(200, 240, 50), Box(300, 100, 50), Box(50, 50, 240), Box(60, 40, 30, at: new Vector3(200, 0, 0)) })
        {
            Assert.Equal((Mk4 with { Origin = BedOrigin.Corner }).Check(model), (Mk4 with { Origin = BedOrigin.Centre }).Check(model));
        }
    }

    [Fact]
    public void Nothing_shown_a_failed_result_or_a_flat_shape_has_no_verdict()
    {
        Assert.Equal(BedFit.Fits, Mk4.Check(Bounds.Empty));
        Assert.Equal(BedFit.Fits, Mk4.Check(new Bounds(new Vector3(-500, -500, 0), new Vector3(500, 500, 0)))); // a flat sketch, however big

        _session.Bed = Mk4;
        _session.Scene = SceneModel.Empty; // a failed result shows nothing
        Assert.Equal(BedFit.Fits, _session.BedFit);
        _session.Render();
        Assert.Null(_session.Failure);
    }

    [Fact]
    public void Several_bodies_are_judged_together_and_only_what_is_printed()
    {
        _session.Bed = new PrinterBed("small", "Small", 60, 60, 60);
        var a = SceneItem.FromShape("a", new Box(20, 20, 20));
        var b = SceneItem.FromShape("b", new Box(20, 20, 20)); // the same place: together 20 mm across
        _session.Scene = new SceneModel([a, b]);
        Assert.Equal(BedFit.Fits, _session.BedFit);
        _session.Scene = _session.Scene.WithOffsets(new Dictionary<string, Vector3> { ["b"] = new(100, 0, 0) });
        Assert.Equal(BedFit.Fits, _session.BedFit); // exploded: only the view moved it

        var sketch = SceneItem.FromShape("sketch", new Box(500, 500, 500)); // stands in for a sketch the host says isn't printed
        _session.Scene = new SceneModel([a, sketch]);
        Assert.NotNull(_session.BedFit.Problem);
        _session.Printed = new HashSet<string> { "a" };
        Assert.Equal(BedFit.Fits, _session.BedFit);
        _session.Printed = new HashSet<string>();
        Assert.Equal(BedFit.Fits, _session.BedFit);
    }

    [Fact]
    public void The_fit_ignores_a_ghosted_tool_and_follows_the_bed()
    {
        _session.Bed = new PrinterBed("small", "Small", 40, 40, 40);
        Assert.Equal(BedFit.Fits, _session.BedFit);
        var tool = SceneItem.FromShape("tool", new Box(100, 5, 5));
        _session.Scene = new SceneModel([.. _session.Scene.Items, tool]);
        Assert.NotNull(_session.BedFit.Problem); // shown solid, it's part of the model
        _session.Ghosts = new Dictionary<string, Ghost> { ["tool"] = Vector3.One };
        Assert.Equal(BedFit.Fits, _session.BedFit); // ghosted, it isn't
        _session.Bed = new PrinterBed("tiny", "Tiny", 10, 10, 10);
        Assert.NotNull(_session.BedFit.Problem); // worked out again for the new bed
        _session.Bed = null;
        Assert.Equal(BedFit.Fits, _session.BedFit);
    }

    // ----- The list of printers

    [Fact]
    public void The_printers_come_from_the_shipped_list_each_with_a_lasting_key_a_size_an_origin_and_a_source()
    {
        Assert.True(PrinterBed.Common.Count >= 5);
        Assert.Equal(PrinterBed.Common.Count, PrinterBed.Common.Select(b => b.Key).Distinct().Count());
        Assert.All(PrinterBed.Common, b =>
        {
            Assert.Matches("^[a-z0-9-]+$", b.Key);
            Assert.NotEqual(PrinterBed.Custom, b.Key);
            Assert.True(b.Width > 0 && b.Depth > 0 && b.Height > 0);
            Assert.False(string.IsNullOrWhiteSpace(b.Source));
        });
        Assert.Equal(new PrinterBed("prusa-mk4", "Prusa MK4 or MK4S", 250, 210, 220, BedOrigin.Corner), PrinterBed.Find("prusa-mk4")! with { Source = null });
        Assert.Null(PrinterBed.Find("a-printer-since-withdrawn"));
    }

    // ----- Drawn in the view

    [Fact]
    public void The_warning_is_drawn_in_the_view_and_its_texture_replaced_not_kept_when_it_changes()
    {
        var gl = new RecordingGl();
        var session = new ViewerSession(labels: (labels, w, h, _, _) => (new byte[w * labels.Count * h * 4], w * labels.Count, h), time: new ManualTime());
        session.Resize(W, H, 1);
        session.GlReady(gl);
        session.Scene = _session.Scene;
        session.Bed = new PrinterBed("tiny", "Tiny", 10, 10, 10);
        gl.Calls.Clear();
        session.Render();
        var warning = session.Colours.Warning;
        Assert.Contains(gl.Calls, c => c == $"Colour {warning.X:F2} {warning.Y:F2} {warning.Z:F2}");
        var first = gl.LiveTextures.ToHashSet();

        session.Render(); // the same text: the same texture
        Assert.Equal(first, gl.LiveTextures);

        session.Bed = new PrinterBed("tinier", "Tinier", 5, 5, 5);
        session.Render();
        var deleted = gl.Calls.Where(c => c.StartsWith("DeleteTexture ", StringComparison.Ordinal)).Select(c => int.Parse(c[14..])).ToList();
        Assert.Single(deleted);
        Assert.Contains(deleted[0], first);
        Assert.Equal(first.Count, gl.LiveTextures.Count); // one out, one in

        session.Resize(W - 40, H, 1); // a narrower view: laid out again, the old texture let go
        session.Render();
        Assert.Equal(first.Count, gl.LiveTextures.Count);
    }
}
