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
        // Kerf 0.12 gives it under the kernel's code alone: Kerf.Modeling's sweep-frame-changed is gone.
        foreach (var code in new[] { Kerf.Construction.ConstructionDiagnostics.SweepMissesSection })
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

    [Fact]
    public void Kerfs_own_miss_carries_the_values_Swarf_reads()
    {
        // Kerf's own case (its SweepThroughSectionsTests): five sections along a spline at a tolerance of 1e-8, under the
        // swept surface's own approximation, so the kernel's sweep warns with its figures.
        var line = new Spline([new SplinePoint(new Point3D(-10, 0, 0)) { Tangents = [new SplineTangent.Along(new Vector3D(0, 0, 1))], Weight = 1.5 },
                               new Point3D(0, 0, 5),
                               new SplinePoint(new Point3D(10, 0, 0)) { Tangents = [new SplineTangent.Along(new Vector3D(0, 0, -1))], Weight = 1.5 }]);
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
        Assert.Equal("Kerf proves a distance to within 0.000000101 mm", InWords.Plain(cubes.Said));
        Assert.DoesNotContain("0.0000001 mm", InWords.Plain(cubes.Said), StringComparison.Ordinal);
        Assert.Equal("0.000000101", InWords.Plain(Core.Operations.Checks.AtMost(1.00004e-7)));
        // A least of 0.049251 to the nearest is 0.0493, more than it may be; cut down it is 0.0492.
        Assert.Equal("0.0492", InWords.Plain(Core.Operations.Checks.AtLeast(0.049251)));
        Assert.Equal("the least may be as little as 0.0492 mm", InWords.Plain(new Core.Operations.Checks.Apart(0.05, 0.049251, false, 5e-5).Lowest));
        var warning = Diagnostic.Warning(Kerf.Measurement.MeasurementDiagnostics.DistanceUnproven, "Kerf's words.").WithValue("found", 0.05).WithValue("lower", 0.049251);
        Assert.Contains("the least may be as little as 0.0492 mm", Said("op.pattern-line", "Pattern", warning).Message, StringComparison.Ordinal);
        // Kerf's allowance is said, never the figure less the least: at 100 mm an allowance of 1e-7 comes back from the
        // subtraction as 9.9999994e-8, under what Kerf proved.
        Assert.True(100 - (100 - 1e-7) < 1e-7);
        Assert.Equal("Kerf proves a distance to within 0.0000001 mm", InWords.Plain(new Core.Operations.Checks.Apart(100, 100 - 1e-7, true, 1e-7).Said));
        Assert.Equal("Kerf measured the wall as 1 mm, proved only to within 0.0000001 mm", InWords.Plain(new Core.Operations.Checks.Apart(100, 100 - 1e-7, true, 1e-7).Figures("the wall", 99)));
        // However near the next place, a bound never rounds across it: no slack but the double's own last units.
        Assert.Equal("99.9999", InWords.Plain(Core.Operations.Checks.AtLeast(100 - 1e-7)));
        Assert.Equal("149.9999", InWords.Plain(Core.Operations.Checks.AtLeast(149.99999986)));
        Assert.Equal("0.0999", InWords.Plain(Core.Operations.Checks.AtLeast(0.1 - 1e-10)));
        Assert.Equal("0.000000201", InWords.Plain(Core.Operations.Checks.AtMost(2e-7 * (1 + 5e-10))));
        Assert.Equal("0.1001", InWords.Plain(Core.Operations.Checks.AtMost(0.1 + 1e-12)));
        // A figure on the places but for the double's last units is said as it is: 3.6 × 0.001 is 0.0036000000000000003.
        Assert.Equal("0.0036", InWords.Plain(Core.Operations.Checks.AtMost(3.6 * 0.001)));
        Assert.Equal("0.0036", InWords.Plain(Core.Operations.Checks.AtLeast(3.6 * 0.001)));
        Assert.Equal("0.2", InWords.Plain(Core.Operations.Checks.AtMost(0.2)));
        Assert.Equal("0.2", InWords.Plain(Core.Operations.Checks.AtLeast(0.2)));
    }

    [Fact]
    public void A_Boolean_Kerf_made_again_and_checked_sound_is_a_note_and_one_with_gaps_left_a_warning()
    {
        // The owner, 15 December 2026: with `exact` 1 Kerf made it valid, checked and with no gap, "as sure as a Boolean
        // never made again", so it is a note, never counted as a warning; with 0, or no value, gaps may remain. From Kerf
        // 0.12.0 Kerf gives it as an info (its decision 3371), which is what makes it a note, and so too where every gap
        // left is within tolerance (decision 3373).
        var code = new DiagnosticCode("boolean.made-again-closed");
        var exact = Said("op.intersect", "Intersect", Diagnostic.Info(code, "Kerf's words.").WithValue("exact", 1).WithValue("gaps", 2).WithValue("gaps-left", 0));
        Assert.True(exact.Note);
        Assert.Equal("Kerf made this intersection a second way, to close tiny gaps where faces met, and checked it: it is exact.", exact.Message);
        Assert.Equal("Kerf's words.", exact.Detail);

        var within = Said("op.intersect", "Intersect", Diagnostic.Info(code, "Kerf's words.").WithValue("exact", 0).WithValue("gaps", 2).WithValue("gaps-left", 2).WithValue("gaps-left-within-tolerance", 2));
        Assert.True(within.Note);
        Assert.Equal("Kerf made this intersection a second way, to close tiny gaps where faces met, and checked it: it is sound, the 2 it left each well within the tolerance its corners are held to.", within.Message);

        var gaps = Said("op.intersect", "Intersect", Diagnostic.Warning(code, "Kerf's words.").WithValue("exact", 0).WithValue("gaps", 2).WithValue("gaps-left", 2).WithValue("gaps-left-within-tolerance", 1));
        Assert.False(gaps.Note);
        Assert.Equal("This intersection may have tiny gaps where its faces meet (2 that Kerf couldn't close), so it may not be sound.", gaps.Message);
        Assert.StartsWith("Move the tool", gaps.Try, StringComparison.Ordinal);

        // A node that makes a sketch has no tool: a size of its own to change. And several steps of one node say it once, the most of them.
        var band = Diagnostic.Warning(code, "Left 2.").WithValue("gaps-left", 2);
        var more = Diagnostic.Warning(code, "Left 5.").WithValue("gaps-left", 5);
        Assert.DoesNotContain("tool", Said("sketch.hull", "Hull", band).Try, StringComparison.Ordinal);
        var once = KerfWarnings.With(new NumberValue(1, Dimension.None), [band, more, Diagnostic.Warning(code, "Left 1.").WithValue("gaps-left", 1)]);
        Assert.Equal("Left 5.", Assert.Single(once.Warnings).Detail);

        Assert.False(Said("op.intersect", "Intersect", Diagnostic.Warning(code, "Kerf's words.")).Note);
    }
}
