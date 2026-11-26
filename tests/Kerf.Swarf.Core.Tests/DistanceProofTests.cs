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
/// must say what decides where Kerf didn't prove it, and is given Kerf's figures to say it with. Figures by hand: two 10 mm cubes 10.2 apart centre to centre are 0.2 apart, proved to within 0.0002; a
/// Ø5.8 peg in a Ø6 hole is 0.1 off, and tilted by 1e-5 rad Kerf finds it 0.0999 off without proving the least.
/// </summary>
public sealed class DistanceProofTests(ITestOutputHelper output)
{
    private static readonly Part A = new Box(10, 10, 10);

    private static readonly Part B = new Box(10, 10, 10).Translate(new Vector3D(10.2, 0, 0));

    private static readonly Part Holed = new Box(20, 20, 10) - new Cylinder(3, 30);

    // Tilted by 1e-5 rad about the plate's middle.
    private static readonly Part Peg = new Cylinder(2.9, 20).Rotate(Kerf.Modeling.Axis.X, 0.000573);

    [Fact]
    public void A_proved_distance_is_its_figure_less_Kerfs_allowance_at_the_least()
    {
        var apart = Assert.NotNull(Checks.Proof(MeasureOperations.Distance(A.Shape, B.Shape, cancellationToken: TestContext.Current.CancellationToken)));
        Assert.True(apart.Proved);
        Assert.Equal(0.2, apart.Found, 9);
        Assert.Equal(0.2 - 0.0002, apart.Least, 9);
        Assert.Equal("Kerf proves a distance to within 0.0002 mm", apart.Said);
    }

    [Fact]
    public void Within_a_figure_is_answered_where_Kerf_proves_which_side_and_refused_where_it_doesnt()
    {
        Assert.True(Checks.Within(A.Shape, B.Shape, 0.3, "whether the cubes are near"));
        Assert.True(Checks.Within(A.Shape, B.Shape, 0.2, "whether the cubes are near")); // two real points 0.2 apart: within it
        Assert.False(Checks.Within(A.Shape, B.Shape, 0.1, "whether the cubes are near"));

        // 0.1999 lies between the least proved, 0.1998, and the figure, 0.2: never taken as near or as apart, and the
        // refusal says what was being checked.
        var refused = Assert.Throws<Refused>(() => Checks.Within(A.Shape, B.Shape, 0.1999, "whether the cubes are near"));
        Assert.Equal(Checks.DistanceUndecided, refused.Code);
        Assert.Equal("Kerf couldn't measure a distance closely enough to tell whether the cubes are near: " +
                     "it is 0.2 mm, within 0.0002 mm (as closely as Kerf proves it) of the 0.1999 mm that decides it.", refused.Said);

        // A check of its own is asked only where Kerf didn't prove it, and given Kerf's figures.
        Checks.Apart? asked = null;
        Assert.True(Checks.Near(A.Shape, B.Shape, 0.1999, a => (asked = a) is { }));
        Assert.Equal(0.2, asked!.Value.Found, 9);
        Assert.Equal("Kerf measured the gap as 0.2 mm, proved only to within 0.0002 mm", asked.Value.Figures("the gap"));
        Assert.False(Checks.Near(A.Shape, B.Shape, 0.1999, _ => false));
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
        Assert.Contains(measured.Diagnostics, d => d.Code == MeasureOperations.DistanceUnproven);
        Assert.InRange(apart.Least, 0.09, apart.Found);
        Assert.StartsWith("Kerf found them 0.0999", apart.Said);
        Assert.Contains("couldn't prove there is no nearer place: the least may be as little as 0.099", apart.Said);

        Assert.True(Checks.Within(Holed.Shape, Peg.Shape, apart.Found, "whether the peg is near"));
        Assert.False(Checks.Within(Holed.Shape, Peg.Shape, apart.Least / 2, "whether the peg is near"));
        var refused = Assert.Throws<Refused>(() => Checks.Within(Holed.Shape, Peg.Shape, (apart.Found + apart.Least) / 2, "whether the peg is near"));
        Assert.Equal(Checks.DistanceUndecided, refused.Code);
        Assert.StartsWith("Kerf couldn't measure a distance closely enough to tell whether the peg is near: Kerf found them 0.0999", refused.Said);
        Assert.Contains("couldn't prove there is no nearer place", refused.Said);
        Assert.False(Checks.Near(Holed.Shape, Peg.Shape, (apart.Found + apart.Least) / 2, _ => false));
        Assert.StartsWith("Kerf found the gap 0.0999", apart.Figures("the gap"));
        Assert.Contains("but couldn't prove there is no nearer place, and it may be as little as 0.099", apart.Figures("the gap"));
    }

    [Fact]
    public void A_distance_an_operation_used_unproved_is_said_in_Swarfs_words_with_its_figures()
    {
        var warning = Diagnostic.Warning(MeasureOperations.DistanceUnproven, "The distance 0.5 isn't proved the least.").WithValue("found", 0.5).WithValue("lower", 0.42);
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
    public void A_small_figure_keeps_three_significant_figures(double mm, string said) => Assert.Equal(said, Checks.Fine(mm));
}
