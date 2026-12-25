using Kerf.Meshing;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Kerf 0.10.0-offline.8's new codes and values in Swarf's words, read by their codes and named values, never Kerf's
/// sentences (which stay the detail): an approximation kept past its tolerance (<c>geometry.conversion-inexact</c>, its
/// decisions 11303 and 11306, with <c>largest</c> and <c>tolerance</c>, or with no <c>largest</c> where no bound was
/// proved), a fillet's corner filling of the same code, a mesh "is" off only where Kerf says <c>proven</c> (11301), a
/// distance whose least is nought (11302), and a taper's corner whose sides part (3216). Each is said, none dropped.
/// </summary>
public sealed class KerfOffline8WordsTests
{
    private static Notice Said(string operation, string display, Diagnostic warning) =>
        Assert.Single(Explain.Notices(operation, display, null, [Notice.From(warning)]));

    private static Diagnostic Inexact(double? largest, double tolerance)
    {
        var d = Diagnostic.Warning(Kerf.Geometry.GeometryDiagnostics.ConversionInexact, "Kerf's words.").WithValue("tolerance", tolerance);
        return largest is { } l ? d.WithValue("largest", l) : d;
    }

    [Fact]
    public void An_approximation_kept_past_its_tolerance_gives_the_largest_figure_and_the_tolerance()
    {
        var said = Said("op.loft", "Loft", Inexact(0.000123401, 1e-7));
        // The figure is cut up, never down, and given with no unit: Kerf's `largest` is its approximation's own measure,
        // which may be in a surface's parameters, not millimetres (Kerf request 57).
        Assert.Equal("Kerf kept an approximation in the loft further from the true shape than its tolerance of 0.0000001: Kerf's approximation was off by up to 0.0001235 " +
                     "(by its own measure, which may not be in millimetres), and there is no exact form for it.", said.Message);
        Assert.DoesNotContain(" mm", said.Message, StringComparison.Ordinal);
        Assert.Equal("Kerf's words.", said.Detail);
        Assert.NotNull(said.Try);
    }

    // As NearSweep marks what Kerf said of the sweep itself.
    private static Diagnostic OfTheSweep(Diagnostic warning)
    {
        Explain.IsSweeps([warning]);
        return warning;
    }

    [Fact]
    public void A_sweeps_is_said_to_be_likely_wrong()
    {
        // Measured (SweepNearnessTests): a sweep's mesh and cuts are out by far more than Kerf's figure says.
        var past = Said("op.sweep", "Sweep", OfTheSweep(Inexact(0.262, 3e-4)));
        Assert.Equal("This sweep is likely wrong: Kerf couldn't keep to the path, and was off by up to 0.262 (by its own measure, which may not be in millimetres) where it was asked for 0.0003. " +
                     "Its sides may be out of place, and its volume, its exported mesh, and anything cut from it or joined to it may be out by far more.", past.Message);
        Assert.StartsWith("Make the path in two or more pieces", past.Try, StringComparison.Ordinal);
        Assert.StartsWith("This sweep is likely wrong: Kerf couldn't keep to the path, or prove how far off it is. Its sides", Said("op.sweep", "Sweep", OfTheSweep(Inexact(null, 3e-4))).Message, StringComparison.Ordinal);

        // The same from the node's Join or Cut, which Swarf didn't mark as the sweep's, is an approximation of theirs.
        Assert.StartsWith("Kerf kept an approximation in the sweep", Said("op.sweep", "Sweep", Inexact(0.262, 3e-4)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_approximation_Kerf_couldnt_bound_is_said_as_not_confirmed()
    {
        var said = Said("export", "Export", Inexact(null, 1e-4));
        Assert.Equal("Kerf kept an approximation in the export that couldn't be confirmed within its tolerance of 0.0001: Kerf couldn't prove how far it strays from the true shape.", said.Message);
    }

    [Fact]
    public void A_fillets_corner_filling_past_its_edges_tolerance_is_said_as_the_fillets()
    {
        var past = Said("op.fillet", "Fillet", Inexact(0.0021, 1e-7));
        Assert.Equal("Part of the fillet's surface, such as its filling of a corner where several edges meet, was kept past its tolerance of 0.0000001: " +
                     "Kerf's approximation was off by up to 0.0021 (by its own measure, which may not be in millimetres), and there is no exact form.", past.Message);
        var unconfirmed = Said("op.chamfer", "Chamfer", Inexact(null, 1e-7));
        Assert.StartsWith("Part of the chamfer's surface, such as its filling of a corner where several edges meet, couldn't be confirmed within its tolerance of 0.0000001",
                          unconfirmed.Message, StringComparison.Ordinal);
        Assert.Contains("three or more rounded edges meet", unconfirmed.Try, StringComparison.Ordinal);
    }

    [Fact]
    public void A_meshs_warning_on_a_node_is_off_only_where_Kerf_proves_it()
    {
        static Diagnostic Mesh(double proven) => Diagnostic.Warning(MeshDiagnostics.DeflectionExceeded, "Kerf's words.")
            .WithValue("largest", 0.0106101).WithValue("measured", 0.0103699).WithValue("tolerance", 0.01).WithValue("proven", proven);
        Assert.Equal("Some of the loft's faces are meshed further off the true surface than the tolerance of 0.01 mm: " +
                     "a point of the mesh is at least 0.01036 mm off it, and Kerf bounds it at about 0.01062 mm.", Said("op.loft", "Loft", Mesh(1)).Message);
        Assert.StartsWith("Some of the loft's faces may be meshed further off the true surface than the tolerance of 0.01 mm: Kerf couldn't confirm they're within it.",
                          Said("op.loft", "Loft", Mesh(0)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_distance_whose_least_is_nought_may_even_meet()
    {
        var warning = Diagnostic.Warning(Kerf.Measurement.MeasurementDiagnostics.DistanceUnproven, "Kerf's words.").WithValue("found", 0.0004).WithValue("lower", 0);
        Assert.Contains("it found 0.0004 mm, and they may even touch or overlap, so what was chosen", Said("op.pattern-line", "Pattern", warning).Message, StringComparison.Ordinal);
        Assert.Equal("they may even touch or overlap", new Core.Operations.Checks.Apart(0.0004, 0, false, 0.0004).Lowest);
    }

    [Fact]
    public void A_taper_corner_Kerf_refused_outside_Swarfs_own_judge_is_said_with_how_far_along()
    {
        var refused = ErrorValue.From([Diagnostic.Error(Kerf.Modeling.ModelingDiagnostics.TaperCornerGap, "Kerf's words, naming the corner.").WithValue(DiagnosticValue.Bound, 0.0585741)]);
        var said = Explain.Error("op.extrude", "Extrude", null, refused);
        Assert.StartsWith("The taper opens out a sharp corner of the profile where a curve meets another side", said.Message, StringComparison.Ordinal);
        // The bound is 0.0585741, said cut down: the sides part no sooner than that.
        Assert.Contains("curve away from each other 0.0585 mm along", said.Message, StringComparison.Ordinal);
        Assert.Contains("Beside a side curved as tightly as this, a sharp corner parts almost at once.", said.Message, StringComparison.Ordinal);
        Assert.Equal("Kerf's words, naming the corner.", said.Detail);
    }
}
