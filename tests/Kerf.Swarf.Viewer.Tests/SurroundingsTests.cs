using System.Numerics;
using Kerf.Modeling;
using Kerf.Swarf.Scene;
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
    public void The_grid_takes_the_scenes_depth_so_the_model_hides_it_and_it_never_shows_through()
    {
        // The ground is placed on screen by a projection wide enough to hold it, but its depth is the scene's, so it's
        // tested against the model's faces as they are.
        var ground = _gl.Shaders.Single(sh => sh.Contains("uniform vec4 rule"));
        Assert.Contains("gl_FragDepth", ground);
        Assert.Contains("depthMvp", ground);
        Assert.Contains("fwidth", ground); // the spacing per pixel, so far lines step up rather than crowd

        _session.ShowGrid = true;
        _gl.Calls.Clear();
        _session.Render();
        Assert.Contains(_gl.Calls, c => c == "DrawArrays 4 0 6"); // the ground
        Assert.DoesNotContain(_gl.Calls, c => c == "DrawArrays 4 0 18"); // no axes
    }

    [Fact]
    public void The_axes_are_drawn_faintly_where_the_model_hides_them_then_fully_where_it_doesnt()
    {
        _session.ShowOrigin = true;
        _gl.Calls.Clear();
        _session.Render();
        Assert.Equal(2, _gl.Calls.Count(c => c == "DrawArrays 4 0 18")); // three axes, twice
        // Red, green and blue, from the default colours (the app sets the theme's).
        var c = _session.Colours;
        Assert.True(c.AxisX.X > c.AxisX.Y && c.AxisY.Y > c.AxisY.X && c.AxisZ.Z > c.AxisZ.X);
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
    public void The_bed_is_drawn_with_its_build_volume()
    {
        _session.Bed = PrinterBed.Common[0];
        _gl.Calls.Clear();
        _session.Render();
        Assert.Contains(_gl.Calls, c => c == "DrawArrays 4 0 24");  // the outline
        Assert.Contains(_gl.Calls, c => c == "DrawArrays 4 24 48"); // the build volume
    }

    // ----- The bed's fit

    [Fact]
    public void A_model_inside_the_bed_fits()
    {
        _session.Bed = new PrinterBed("Prusa MK4", 250, 210, 220);
        Assert.Null(_session.BedProblem);
        Assert.Null(new PrinterBed("Exact", 30, 20, 10).Check(_session.ModelBounds)); // exactly its size
    }

    [Fact]
    public void A_model_off_the_bed_says_by_how_much_and_where()
    {
        var bed = new PrinterBed("Small", 100, 100, 100);
        var problem = bed.Check(new Bounds(new Vector3(30, -60, 0), new Vector3(70, 0, 20)));
        Assert.Equal("Doesn't fit the bed (Small, 100 × 100 × 100 mm): 20 mm past its right edge, 10 mm past its front", problem);

        // With the bed's corner at the origin, a part centred on it hangs off the left and the front.
        var corner = (bed with { Origin = BedOrigin.Corner }).Check(new Bounds(new Vector3(-5, -5, 0), new Vector3(5, 5, 5)));
        Assert.Contains("5 mm past its left edge", corner);
        Assert.Contains("5 mm past its front", corner);
    }

    [Fact]
    public void A_model_too_tall_for_the_bed_says_so_whatever_its_height_off_the_bed()
    {
        var bed = new PrinterBed("Short", 200, 200, 50);
        Assert.Equal("Doesn't fit the bed (Short, 200 × 200 × 50 mm): 10 mm taller than it can print",
                     bed.Check(new Bounds(new Vector3(-5, -5, -30), new Vector3(5, 5, 30))));
        // Centred on Z = 0, as models often are, but short enough: a slicer sets it on the bed.
        Assert.Null(bed.Check(new Bounds(new Vector3(-5, -5, -20), new Vector3(5, 5, 20))));
    }

    [Fact]
    public void The_fit_is_of_the_model_as_modelled_not_a_ghosted_tool_or_an_exploded_view()
    {
        _session.Bed = new PrinterBed("Small", 40, 40, 40);
        Assert.Null(_session.BedProblem);
        var tool = SceneItem.FromShape("tool", new Box(100, 5, 5));
        _session.Scene = new SceneModel([.. _session.Scene.Items, tool]);
        Assert.NotNull(_session.BedProblem); // shown solid, it's part of the model
        _session.Ghosts = new Dictionary<string, Vector3> { ["tool"] = Vector3.One };
        Assert.Null(_session.BedProblem); // ghosted, it isn't

        _session.Scene = _session.Scene.WithOffsets(new Dictionary<string, Vector3> { ["box"] = new(500, 0, 0) });
        Assert.Null(_session.BedProblem); // only the view moved it

        _session.Bed = null;
        Assert.Null(_session.BedProblem);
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
    public void The_warning_is_drawn_in_the_view_while_the_model_doesnt_fit()
    {
        _session.Bed = new PrinterBed("Tiny", 10, 10, 10);
        Assert.NotNull(_session.BedProblem);
        _gl.Calls.Clear();
        _session.Render();
        var warning = _session.Colours.Warning;
        Assert.Contains(_gl.Calls, c => c == $"Colour {warning.X:F2} {warning.Y:F2} {warning.Z:F2}");
    }
}
