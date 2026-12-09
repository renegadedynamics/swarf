using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Kerf 0.10.0-offline.12's new warning in Swarf's words: a sweep through several sections that passes further from one
/// of them than its tolerance, or that couldn't be measured against them (<c>construction.sweep-misses-section</c>, its
/// decision 11801, with <c>largest</c>, <c>tolerance</c> and <c>section</c>), which Kerf.Modeling's Sweep carries as
/// <c>modeling.sweep-warning</c> with the same values. Swarf's Sweep takes one profile, which Kerf doesn't measure, so
/// these are said for any other way in; each is said, none dropped, and Kerf's words stay the detail.
/// </summary>
public sealed class KerfOffline12WordsTests
{
    private static Notice Said(string operation, string display, Diagnostic warning) =>
        Assert.Single(Explain.Notices(operation, display, null, [Notice.From(warning)]));

    private static Diagnostic Misses(DiagnosticCode code, double? largest, double tolerance, double? section)
    {
        var d = Diagnostic.Warning(code, "Kerf's words.").WithValue("tolerance", tolerance);
        d = largest is { } l ? d.WithValue("largest", l) : d;
        return section is { } s ? d.WithValue("section", s) : d;
    }

    [Fact]
    public void A_sweep_that_misses_a_section_says_how_far_and_which_under_either_code()
    {
        foreach (var code in new[] { Kerf.Construction.ConstructionDiagnostics.SweepMissesSection, ModelingDiagnostics.SweepFrameChanged })
        {
            var said = Said("op.sweep", "Sweep", Misses(code, 0.000123401, 1e-4, 3));
            // The figure is the furthest Kerf found where it sampled, cut up, and said as no bound: between the samples the
            // sweep may stray further.
            Assert.Equal("The sweep passes as far as 0.0001235 mm from its section 3 where Kerf sampled it (it may stray further between the samples), " +
                         "further than its tolerance of 0.0001 mm, so it doesn't pass through that section as drawn; Kerf kept it as made.", said.Message);
            Assert.Equal("Kerf's words.", said.Detail);
            Assert.Equal(code.Value, said.Code);
            Assert.NotNull(said.Try);
        }
    }

    [Fact]
    public void A_sweep_Kerf_couldnt_measure_against_its_sections_says_so()
    {
        var said = Said("op.sweep", "Sweep", Misses(Kerf.Construction.ConstructionDiagnostics.SweepMissesSection, null, 1e-4, null));
        Assert.Equal("Kerf couldn't measure the sweep against its sections, so whether it passes within 0.0001 mm of each isn't known; Kerf kept it as made.", said.Message);
    }

    [Theory]
    // Kerf.Modeling's Sweep gives every warning raised in it under its own code (Kerf request 59): a frame it fell back
    // on (no values), an approximation's figures (largest and tolerance), or the kernel's "couldn't be measured" (a
    // tolerance alone, which an approximation Kerf couldn't bound carries too). None is known to be a miss, so none is
    // said as one; each is said plainly, with Kerf's words.
    [InlineData(null, null)]
    [InlineData(0.0021, 1e-7)]
    [InlineData(null, 1e-4)]
    public void Another_sweep_warning_is_said_plainly_with_Kerfs_words(double? largest, double? tolerance)
    {
        var warning = Diagnostic.Warning(ModelingDiagnostics.SweepFrameChanged, "Kerf's words.");
        warning = tolerance is { } t ? warning.WithValue("tolerance", t) : warning;
        warning = largest is { } l ? warning.WithValue("largest", l) : warning;
        var said = Said("op.sweep", "Sweep", warning);
        Assert.Equal("Kerf warns about this sweep.", said.Message);
        Assert.Equal("Kerf's words.", said.Detail);
    }

    [Fact]
    public void Kerfs_own_miss_carries_the_values_Swarf_reads()
    {
        // Kerf's own case (its SweepThroughSectionsTests): five sections along a spline at a tolerance of 1e-8, under the
        // swept surface's own approximation, so the kernel's sweep warns with its figures.
        var line = new Spline([new Point3D(-10, 0, 0), new Point3D(0, 0, 5), new Point3D(10, 0, 0)],
                              tangents: [new Vector3D(0, 0, 1), new Vector3D(0, 0, -1)], tangentScalars: [1.5, 1.5]);
        Shape Section(int i)
        {
            var at = line.PlacementAt(i / 4.0);
            if (i % 2 == 0)
            {
                return (at * new Circle(1)).Faces()[0].OuterWire().Value;
            }

            Sketch rectangle = at * new Rectangle(1.25, 3);
            return ((Sketch)Kerf.Modeling.Operations.Fillet(rectangle, rectangle.Vertices(), 0.2).Value).Faces()[0].OuterWire().Value;
        }

        var swept = Kerf.Construction.Sweeps.Sweep([.. Enumerable.Range(0, 5).Select(Section)], global::Kerf.Construction.ShapeFactory.FromEdgesInAnyOrder(line.Edges()).Value,
                                                   new Kerf.Construction.SweepOptions { Tolerance = 1e-8 }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(swept.IsSuccess, swept.Error?.Message);
        var said = Said("op.sweep", "Sweep", Assert.Single(swept.Diagnostics, d => d.Code == Kerf.Construction.ConstructionDiagnostics.SweepMissesSection));
        Assert.StartsWith("The sweep passes as far as ", said.Message, StringComparison.Ordinal);
        Assert.Contains("where Kerf sampled it (it may stray further between the samples)", said.Message, StringComparison.Ordinal);
        Assert.Contains(", further than its tolerance of 0.00000001 mm", said.Message, StringComparison.Ordinal);
        Assert.Matches("from its section [1-5] where Kerf sampled it", said.Message);
    }

    [Fact]
    public void A_bound_is_said_rounded_to_its_safe_side_never_to_the_nearest()
    {
        // Kerf 0.10.0-offline.12 adds the edges' gaps to an allowance: two cubes 0.2 apart are proved to within 1.00004e-7,
        // which said to the nearest is "0.0000001", less than Kerf proved. An allowance is said rounded up, a least cut down.
        var cubes = new Core.Operations.Checks.Apart(0.2, 0.2 - 1.00004e-7, true, 1.00004e-7);
        Assert.Equal("Kerf proves a distance to within 0.000000101 mm", cubes.Said);
        Assert.DoesNotContain("0.0000001 mm", cubes.Said, StringComparison.Ordinal);
        Assert.Equal("0.000000101", Core.Operations.Checks.AtMost(1.00004e-7));
        // A least of 0.049251 to the nearest is 0.0493, more than it may be; cut down it is 0.0492.
        Assert.Equal("0.0492", Core.Operations.Checks.AtLeast(0.049251));
        Assert.Equal("the least may be as little as 0.0492 mm", new Core.Operations.Checks.Apart(0.05, 0.049251, false, 5e-5).Lowest);
        var warning = Diagnostic.Warning(Kerf.Measurement.MeasurementDiagnostics.DistanceUnproven, "Kerf's words.").WithValue("found", 0.05).WithValue("lower", 0.049251);
        Assert.Contains("the least may be as little as 0.0492 mm", Said("op.pattern-line", "Pattern", warning).Message, StringComparison.Ordinal);
        // Kerf's allowance is said, never the figure less the least: at 100 mm an allowance of 1e-7 comes back from the
        // subtraction as 9.9999994e-8, under what Kerf proved.
        Assert.True(100 - (100 - 1e-7) < 1e-7);
        Assert.Equal("Kerf proves a distance to within 0.0000001 mm", new Core.Operations.Checks.Apart(100, 100 - 1e-7, true, 1e-7).Said);
        Assert.Equal("Kerf measured the wall as 1 mm, proved only to within 0.0000001 mm", new Core.Operations.Checks.Apart(100, 100 - 1e-7, true, 1e-7).Figures("the wall", 99));
        // However near the next place, a bound never rounds across it: no slack but the double's own last units.
        Assert.Equal("99.9999", Core.Operations.Checks.AtLeast(100 - 1e-7));
        Assert.Equal("149.9999", Core.Operations.Checks.AtLeast(149.99999986));
        Assert.Equal("0.0999", Core.Operations.Checks.AtLeast(0.1 - 1e-10));
        Assert.Equal("0.000000201", Core.Operations.Checks.AtMost(2e-7 * (1 + 5e-10)));
        Assert.Equal("0.1001", Core.Operations.Checks.AtMost(0.1 + 1e-12));
        // A figure on the places but for the double's last units is said as it is: 3.6 × 0.001 is 0.0036000000000000003.
        Assert.Equal("0.0036", Core.Operations.Checks.AtMost(3.6 * 0.001));
        Assert.Equal("0.0036", Core.Operations.Checks.AtLeast(3.6 * 0.001));
        Assert.Equal("0.2", Core.Operations.Checks.AtMost(0.2));
        Assert.Equal("0.2", Core.Operations.Checks.AtLeast(0.2));
    }
}
