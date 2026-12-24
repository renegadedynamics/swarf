using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Swarf's checks that turn on a distance ask what Kerf proves of it (Kerf 0.10.0-offline.7, its decisions 10602 and
/// 10709), never the figure alone: within a figure (<see cref="Checks.Within(Kerf.Topology.Shape, Kerf.Topology.Shape, double, string)"/>)
/// is answered only where Kerf's figure and the least it proves lie on one side of it, and refused in Swarf's words where
/// they don't; a check of its own (<see cref="Checks.Near(Kerf.Topology.Shape, Kerf.Topology.Shape, double, System.Func{Checks.Apart, bool})"/>)
/// must say what decides where Kerf didn't prove it, and is given Kerf's figures to say it with. Figures by hand: two 10 mm
/// cubes 10.2 apart centre to centre are 0.2 apart, proved to within 1e-7 from Kerf 0.10.0-offline.8 (its decision 11305: in
/// closed form; it was a thousandth, 0.0002), and from offline.12 to 1.00004e-7, as the gaps Kerf proves between the faces'
/// edges and their pcurves are added (its decision 11601), and from 0.13.0 to 2e-7 exactly, as a part is
/// measured as the solid it holds (its decision 3471); a cone of radius 5 on its base beside a cube is 0.2 off at its
/// base's rim, and keeps about a thousandth, as Kerf searches a cone against a face that faces it (from offline.12 what the
/// search proved, 0.000198787, where it was the share, 0.0002: its decisions 11901 to 11906, whose search along a core is
/// first order against a cone); a Ø5.8 peg in a Ø6 hole is 0.1 off, and tilted by 1e-5 rad Kerf finds it 0.0999 off
/// without proving the least.
/// </summary>
public sealed class DistanceProofTests(ITestOutputHelper output)
{
    private static readonly Part A = new Box(10, 10, 10);

    private static readonly Part B = new Box(10, 10, 10).Translated(new Vector3D(10.2, 0, 0));

    private static readonly Part Cone = new Kerf.Modeling.Cone(5, 0, 10);

    private static readonly Part Holed = new Box(20, 20, 10) - new Cylinder(3, 30);

    // Tilted by 1e-5 rad about the plate's middle.
    private static readonly Part Peg = new Cylinder(2.9, 20).Rotated(Axis3D.XAxis, Angle.FromDegrees(0.000573));

    [Fact]
    public void A_proved_distance_is_its_figure_less_Kerfs_allowance_at_the_least()
    {
        var apart = Assert.NotNull(Checks.Proof(MeasureOperations.Distance(A.Shape, B.Shape, cancellationToken: TestContext.Current.CancellationToken)));
        Assert.True(apart.Proved);
        Assert.Equal(0.2, apart.Found, 9);
        // The truth is 0.2 exactly: the least proved is under it, and within 2e-7 of it.
        Assert.InRange(apart.Least, 0.2 - 2.0001e-7, 0.2 - 2e-7);
        // The allowance is 2e-7 (1.00004e-7 until Kerf 0.13.0), and is said as it is; one a hair over would be said rounded up.
        Assert.Equal("Kerf proves a distance to within 0.0000002 mm", InWords.Plain(apart.Said));

        // Searched, a cone against a face it faces is proved only to about a thousandth of the figure: the least proved is
        // under the truth, 0.2, by 0.000198787.
        var searched = Assert.NotNull(Checks.Proof(MeasureOperations.Distance(Cone.Shape, B.Shape, cancellationToken: TestContext.Current.CancellationToken)));
        Assert.True(searched.Proved);
        Assert.Equal(0.2, searched.Found, 9);
        Assert.Equal(0.2 - 0.000198787, searched.Least, 9);
        Assert.True(searched.Least < 0.2);
        // The allowance is 0.000198787, said rounded up.
        Assert.Equal("Kerf proves a distance to within 0.000199 mm", InWords.Plain(searched.Said));
    }

    [Fact]
    public void A_line_drawn_exactly_where_Kerf_proves_a_distance_in_closed_form_is_settled_by_Kerf_alone()
    {
        // A plate's side 3.6 from an axis (a least wall of 1 mm beyond M5's 2.6), a boss's cylinder of radius 3.6 round it, and
        // two cubes 0.2 apart (the least gap): each proved to 1e-7, or 2e-7 against a solid, inside Checks.AtTheLine, so a check at the line is
        // settled by Kerf's proof, never sent to a check of its own.
        var axis = (Kerf.Topology.Shape)global::Kerf.Construction.ShapeFactory.Line(new Point3D(0, 0, 0), new Point3D(0, 0, 10)).Value;
        var side = new Box(7.2, 20, 10).Shape.Faces().Single(f => f.GeometryKind == GeometryKind.Plane && Math.Abs(f.Center().X - 3.6) < 1e-9);
        var round = new Cylinder(3.6, 10).Shape.Faces().Single(f => f.GeometryKind == GeometryKind.Cylinder);
        foreach (var (a, b, line) in new[] { ((Kerf.Topology.Shape)side, axis, 3.6), (round, axis, 3.6), (A.Shape, B.Shape, 0.2) })
        {
            var apart = Checks.Measured(a, b);
            Assert.True(apart.Proved);
            Assert.True(apart.Found - apart.Least <= 2.0001e-7, $"proved to within {apart.Found - apart.Least}");
            Assert.True(apart.Settles(line - Checks.AtTheLine));
            Assert.False(Checks.Near(a, b, line - Checks.AtTheLine, _ => throw new InvalidOperationException("settled by Kerf: never asked")));
        }

        // The cone, proved only to a thousandth, is still asked at its line.
        Assert.False(Checks.Measured(Cone.Shape, B.Shape).Settles(0.2 - Checks.AtTheLine));
    }

    [Fact]
    public void Within_a_figure_is_answered_where_Kerf_proves_which_side_and_refused_where_it_doesnt()
    {
        Assert.True(Checks.Within(A.Shape, B.Shape, 0.3, "whether the cubes are near"));
        Assert.True(Checks.Within(A.Shape, B.Shape, 0.2, "whether the cubes are near")); // two real points 0.2 apart: within it
        Assert.False(Checks.Within(A.Shape, B.Shape, 0.1, "whether the cubes are near"));
        // Proved to 1e-7, the cubes are settled 0.0001 short of their figure (with a thousandth they weren't).
        Assert.False(Checks.Within(A.Shape, B.Shape, 0.1999, "whether the cubes are near"));

        // For the cone, 0.1999 lies between the least proved, 0.1998, and the figure, 0.2: never taken as near or as apart,
        // and the refusal says what was being checked.
        var refused = Assert.Throws<Refused>(() => Checks.Within(Cone.Shape, B.Shape, 0.1999, "whether the cone is near"));
        Assert.Equal(Checks.DistanceUndecided, refused.Code);
        Assert.Equal("Kerf couldn't measure a distance closely enough to tell whether the cone is near: " +
                     "it is 0.2 mm, within 0.000199 mm (as closely as Kerf proves it) of the 0.1999 mm that decides it.", refused.Said);

        // A check of its own is asked only where Kerf didn't prove it, and given Kerf's figures.
        Checks.Apart? asked = null;
        Assert.True(Checks.Near(Cone.Shape, B.Shape, 0.1999, a => (asked = a) is { }));
        Assert.Equal(0.2, asked!.Value.Found, 9);
        Assert.Equal("Kerf measured the gap as 0.2 mm, proved only to within 0.000199 mm", InWords.Plain(asked.Value.Figures("the gap")));
        Assert.False(Checks.Near(Cone.Shape, B.Shape, 0.1999, _ => false));
        Assert.True(Checks.Near(A.Shape, B.Shape, 0.3, _ => throw new InvalidOperationException("proved: never asked")));
        Assert.False(Checks.Near(A.Shape, B.Shape, 0.1, _ => throw new InvalidOperationException("proved: never asked")));
        Assert.NotEmpty(refused.Try);
    }

    [Fact]
    public void A_point_is_measured_as_a_shape_is()
    {
        Assert.True(Checks.Within(A.Shape, new Point3D(5.1, 0, 0), 0.1, "whether the point is near"));
        Assert.False(Checks.Within(A.Shape, new Point3D(5.1, 0, 0), 0.09, "whether the point is near"));
        // On an edge by its end, the point is on it (Kerf's decision 10715: the foot's, not the vertex's).
        Assert.True(Checks.Near(A.Shape.Edges()[0], A.Shape.Edges()[0].PositionAt(1 - 1e-9), 1e-9, _ => throw new InvalidOperationException("proved: never asked")));
    }

    [Fact]
    public void A_distance_Kerf_couldnt_prove_answers_only_where_its_least_and_figure_agree()
    {
        var measured = MeasureOperations.Distance(Holed.Shape, Peg.Shape, cancellationToken: TestContext.Current.CancellationToken);
        var apart = Assert.NotNull(Checks.Proof(measured));
        output.WriteLine($"found {apart.Found:R}, least {apart.Least:R}, proved {apart.Proved}");
        Assert.False(apart.Proved);
        Assert.Contains(measured.Diagnostics, d => d.Code == MeasurementDiagnostics.DistanceUnproven);
        Assert.InRange(apart.Least, 0.09, apart.Found);
        Assert.StartsWith("Kerf found them 0.0999", InWords.Plain(apart.Said));
        Assert.Contains("couldn't prove there is no nearer place: the least may be as little as 0.099", InWords.Plain(apart.Said));

        Assert.True(Checks.Within(Holed.Shape, Peg.Shape, apart.Found, "whether the peg is near"));
        Assert.False(Checks.Within(Holed.Shape, Peg.Shape, apart.Least / 2, "whether the peg is near"));
        var refused = Assert.Throws<Refused>(() => Checks.Within(Holed.Shape, Peg.Shape, (apart.Found + apart.Least) / 2, "whether the peg is near"));
        Assert.Equal(Checks.DistanceUndecided, refused.Code);
        Assert.StartsWith("Kerf couldn't measure a distance closely enough to tell whether the peg is near: Kerf found them 0.0999", refused.Said);
        Assert.Contains("couldn't prove there is no nearer place", refused.Said);
        Assert.False(Checks.Near(Holed.Shape, Peg.Shape, (apart.Found + apart.Least) / 2, _ => false));
        Assert.StartsWith("Kerf found the gap 0.0999", InWords.Plain(apart.Figures("the gap")));
        Assert.Contains("but couldn't prove there is no nearer place, and it may be as little as 0.099", InWords.Plain(apart.Figures("the gap")));
    }

    [Fact]
    public void A_distance_an_operation_used_unproved_is_said_in_Swarfs_words_with_its_figures()
    {
        var warning = Diagnostic.Warning(MeasurementDiagnostics.DistanceUnproven, "The distance 0.5 isn't proved the least.").WithValue("found", 0.5).WithValue("lower", 0.42);
        var said = Assert.Single(Explain.Notices("op.pattern-line", "Pattern", null, [Notice.From(warning)]));
        Assert.Equal("Kerf couldn't prove a distance it measured making the pattern is the least: it found 0.5 mm, and the least may be as little as 0.42 mm, " +
                     "so what was chosen by that distance (a selector's nearest step, say) may not be what is nearest.", said.Message);
        Assert.Equal("The distance 0.5 isn't proved the least.", said.Detail);
        Assert.NotNull(said.Try);
    }

    [Theory]
    [InlineData(0.2, "0.2")]
    [InlineData(0.000123456, "0.000123")]
    [InlineData(1e-6, "0.000001")]
    [InlineData(0.09934, "0.0993")]
    [InlineData(0, "0")]
    public void A_small_figure_keeps_three_significant_figures(double mm, string said) => Assert.Equal(said, InWords.Plain(Checks.Fine(mm)));
}
