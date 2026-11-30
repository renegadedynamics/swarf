using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A solid turned from a spline, shelled (Kerf 0.10.0-offline.13, its decision 12101, task K-34). Kerf's offset makes the
/// inside wall of such a solid an offset of a B-spline whose circles are three rational arcs, and its size check read that
/// wall's loose box, whose poles reach twice the radius out on one side: so a right shell was refused (result.invalid,
/// "it reaches … past its input's box and more"), which Swarf said as "The shell couldn't be made". The check now bounds
/// such a face by its control hull, refined until it fits, so the shell builds, and a result whose proved enclosure does
/// reach past its input is still refused.
/// Each shell is checked against figures worked here apart from Kerf: its volume by Pappus on the wall's section,
/// π∮r² dz, the Bézier side and its offset in closed form integrated by Gauss–Legendre, where the offset crosses the floor
/// moved up or the opening's plane found by bisection; and its wall, points of the inside's offset face measured to the
/// Bézier side by a Newton foot, each the thickness. These are Kerf's own bowls (its RevolvedShellTests), drawn as a maker
/// draws them in Swarf: a spline of four control points (a cubic Bézier), closed by lines along the rim, the axis and the
/// floor, turned about the sketch's vertical.
/// </summary>
// The leaning bowl's cases take about 30 s each in a loaded run: Kerf's shell of it alone 5.5 to 8 s (its size check
// refining the inside's control hull), its volume integrated finely 6 to 8 s, and Swarf's evaluation beside it.
[Kerf.Swarf.Tests.RunsLong(35, "the leaning bowl's shell, about 30 s a case loaded: Kerf's shell 5.5 to 8 s alone, and its volume integrated to 1e-10")]
public sealed class RevolvedSplineShellTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The side's control points, (r, z): r out from the axis, z up it; each bowl is 60 high.
    private static readonly (double R, double Z)[] Leaning = [(20, 0), (35, 10), (30, 40), (40, 60)]; // floor of 20 out to a rim of 40
    private static readonly (double R, double Z)[] Waisted = [(30, 0), (20, 15), (25, 40), (40, 60)]; // foot of 30 in, then out to 40
    private const double Height = 60;

    private static Node Bowl((double R, double Z)[] side) => SketchNodes.Create(FormattableString.Invariant($"""
        spline side ({side[0].R}, {side[0].Z}) ({side[1].R}, {side[1].Z}) ({side[2].R}, {side[2].Z}) ({side[3].R}, {side[3].Z})
        line rim ({side[3].R}, {Height}) (0, {Height})
        line axis (0, {Height}) (0, 0)
        line floor (0, 0) ({side[0].R}, 0)
        coincident side.end rim.start
        coincident rim.end axis.start
        coincident axis.end floor.start
        coincident floor.end side.start
        fix side
        fix axis
        """));

    // The bowl turned and shelled: open at its rim alone (the leaning bowl) or at both ends (the waisted one).
    private static async Task<(Value Shell, PartValue Bowl)> Shelled((double R, double Z)[] side, bool bothEnds, double thickness, string walls = "inside")
    {
        var sketch = Bowl(side);
        var turned = Node("op.revolve", ("sketch", Up));
        var openings = Select("select.faces", Ref(turned), bothEnds ? ".Where(GeomType.Plane)" : ".GroupBy(Axis.Y).Last()");
        var shell = Node("op.shell", ("openings", openings), ("thickness", Mm(thickness)), ("side", Choice(walls)));
        var results = await new Evaluator().Evaluate(await Filled(Linked(sketch, turned, shell)), Token);
        return (results[shell.Id], Assert.IsType<PartValue>(results[turned.Id]));
    }

    [Theory]
    [InlineData(false, 0.5, 5, 6)]
    [InlineData(false, 2, 5, 6)]
    [InlineData(false, 5, 5, 6)]
    [InlineData(true, 0.5, 4, 6)]
    [InlineData(true, 2, 4, 6)]
    [InlineData(true, 5, 4, 6)]
    public async Task A_bowl_turned_from_a_spline_shells_to_its_independent_volume_and_wall(bool bothEnds, double t, int faces, int edges)
    {
        // Until Kerf 0.10.0-offline.13 every one of these was refused, result.invalid, "The thick solid is wrong: it reaches
        // 32.52 past its input's box and more" (34.02 at 2, 37.02 at 5), which Swarf said as "The shell couldn't be made with
        // walls … thick": right shells, refused by the size check's loose box. This changes a saved model's result: such a
        // shell was an error and is now a solid.
        var side = bothEnds ? Waisted : Leaning;
        var (value, bowl) = await Shelled(side, bothEnds, t);
        Say(value);
        var made = Assert.IsType<PartValue>(value);
        Assert.Empty(made.Warnings);
        var shell = made.Part;
        Assert.True(shell.IsValid);
        Assert.Single(shell.Solids());
        Assert.Equal(faces, shell.Faces().Count);
        Assert.Equal(edges, shell.Edges().Count);

        // The bowl itself is Pappus on its section, as a check on the meridian read here.
        var meridian = new Meridian(side);
        Assert.Equal(Math.PI * meridian.R2dZ(0, 0, 1), bowl.Part.Volume, 1e-6 * bowl.Part.Volume);

        // Integrated to 1e-10: Volume's default of 1e-6 reads an offset face's shell a few parts in 10^8 over (Kerf's
        // decision 12101), which is said as Swarf shows it, below.
        var expected = Shell(meridian, t, bothEnds);
        var volume = ((Kerf.Topology.Shape)shell).IntegrateVolume(new MassOptions { Tolerance = 1e-10 });
        TestContext.Current.TestOutputHelper?.WriteLine(FormattableString.Invariant(
            $"{(bothEnds ? "open both ends" : "open at the rim")}, {t}: Kerf {volume:R} (shown {shell.Volume:R}), independent {expected:R}, relative {(volume - expected) / expected:E2}"));
        Assert.InRange(volume, expected * (1 - 1e-8), expected * (1 + 1e-8));
        Assert.InRange(shell.Volume, expected * (1 - 2e-7), expected * (1 + 2e-7));

        // The wall: the inside's offset face, at a grid of points, each the thickness from the side (r = √(x² + z²) about Y).
        var inside = shell.Faces().Where(f => f.GeomType == GeomType.Offset).ToList();
        Assert.NotEmpty(inside);
        var worst = 0.0;
        foreach (var face in inside)
        {
            for (var i = 0; i <= 4; i++)
            {
                for (var j = 0; j <= 4; j++)
                {
                    var p = face.PositionAt(i / 4.0, j / 4.0);
                    worst = Math.Max(worst, Math.Abs(meridian.DistanceTo(Math.Sqrt(p.X * p.X + p.Z * p.Z), p.Y) - t));
                }
            }
        }

        Assert.True(worst < 1e-6, $"the wall is off its thickness of {t} by {worst}");
    }

    [Theory]
    [InlineData(false, 40, "offset.face-left-out", "The shell with walls 40 mm thick came out wrong: the offset of ")]
    [InlineData(true, 25, "modeling.offset-failed", "The shell couldn't be made with walls 25 mm thick.")]
    public async Task A_shell_too_thick_for_its_bowl_is_still_refused_in_Swarfs_words(bool bothEnds, double t, string code, string message)
    {
        // Inside the leaning bowl no point is 40 from its walls, so Kerf finds a face's offset left out; the waisted bowl's
        // walls 25 in meet across its waist, and Kerf's referee finds a point of the inside nearer the walls than that. On
        // offline.12 the size check refused both first, as it refused the right shells, so neither cause was said.
        var (value, _) = await Shelled(bothEnds ? Waisted : Leaning, bothEnds, t);
        Say(value);
        var refused = Assert.IsType<ErrorValue>(value);
        Assert.Contains(code, refused.KerfCodes.Append(refused.Code));
        Assert.StartsWith(message, refused.Message, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(refused.Try));
        Assert.False(string.IsNullOrWhiteSpace(refused.Detail));
    }

    [Fact]
    public void A_shell_Kerf_refuses_for_reaching_past_its_input_is_said_as_a_shell_that_couldnt_be_made_with_Kerfs_words_beneath()
    {
        // Kerf 0.10.0-offline.13's refusal of an offset whose proved enclosure reaches past its input (decision 12101) is
        // result.invalid, as before, in new words: "it reaches past its input's box grown by" the allowance. It carries no
        // value, so Swarf says it by its code alone, and keeps Kerf's words as the detail.
        const string kerf = "The thick solid is wrong: it reaches past its input's box grown by 1.234.";
        var inputs = new Operations.Inputs(new Dictionary<string, Value> { ["thickness"] = new NumberValue(2, Values.Dimension.Length) });
        var said = Explain.Error("op.shell", "Shell", inputs, ErrorValue.From(Kerf.Diagnostic.Error(Kerf.DiagnosticCode.InvalidResult, kerf)));
        Assert.Equal("The shell couldn't be made with walls 2 mm thick.", said.Message);
        Assert.StartsWith("Make the walls thinner", said.Try, StringComparison.Ordinal);
        Assert.Contains("reaches past its input's box grown by 1.234", said.Detail, StringComparison.Ordinal);
    }

    // What came of it, for the record.
    private static void Say(Value value)
    {
        var o = TestContext.Current.TestOutputHelper;
        if (value is ErrorValue e)
        {
            o?.WriteLine($"refused {e.Code} [{string.Join(", ", e.KerfCodes)}]: {e.Message} | {e.Try} | Kerf: {e.Detail}");
        }

        if (value is PartValue p)
        {
            o?.WriteLine(FormattableString.Invariant($"built: {p.Part.Faces().Count} faces, {p.Part.Edges().Count} edges, {p.Part.Volume:R} mm³, faces {string.Join(" ", p.Part.Faces().Select(f => f.GeomType))}"));
        }

        foreach (var w in value.Warnings)
        {
            o?.WriteLine($"warned {w.Code}: {w.Message} | Kerf: {w.Detail}");
        }
    }

    // ----- Worked apart from Kerf

    // The shell's volume by Pappus, π∮r² dz round the wall's section, anticlockwise: up the side, then down its offset by t
    // from where it crosses the rim's plane to where it crosses the floor moved up by t (closed at the floor; the corner is
    // convex there, so the two meet) or the floor's plane (open at both ends). The level rims and floors and the axis add
    // nothing.
    private static double Shell(Meridian side, double t, bool bothEnds)
    {
        double low = side.WhereZ(t, bothEnds ? 0 : t), high = side.WhereZ(t, Height);
        return Math.PI * (side.R2dZ(0, 0, 1) - side.R2dZ(t, low, high));
    }

    /// <summary>A cubic Bézier in (r, z), and its offset by d along its normal into the solid (towards the axis).</summary>
    private sealed class Meridian((double R, double Z)[] poles)
    {
        private (double R, double Z) At(double u, int derivative)
        {
            var p = poles;
            var v = 1 - u;
            return derivative switch
            {
                0 => (v * v * v * p[0].R + 3 * v * v * u * p[1].R + 3 * v * u * u * p[2].R + u * u * u * p[3].R,
                      v * v * v * p[0].Z + 3 * v * v * u * p[1].Z + 3 * v * u * u * p[2].Z + u * u * u * p[3].Z),
                1 => (3 * (v * v * (p[1].R - p[0].R) + 2 * v * u * (p[2].R - p[1].R) + u * u * (p[3].R - p[2].R)),
                      3 * (v * v * (p[1].Z - p[0].Z) + 2 * v * u * (p[2].Z - p[1].Z) + u * u * (p[3].Z - p[2].Z))),
                _ => (6 * (v * (p[2].R - 2 * p[1].R + p[0].R) + u * (p[3].R - 2 * p[2].R + p[1].R)),
                      6 * (v * (p[2].Z - 2 * p[1].Z + p[0].Z) + u * (p[3].Z - 2 * p[2].Z + p[1].Z))),
            };
        }

        // The point offset by d, and its derivative. The side runs up and out, the solid to its left, so the normal into it
        // is (−z′, r′)/|B′|; its derivative J(B″|B′|² − B′(B′·B″))/|B′|³, J turning a quarter anticlockwise.
        private ((double R, double Z) At, (double R, double Z) Along) Offset(double u, double d)
        {
            var (b, b1, b2) = (At(u, 0), At(u, 1), At(u, 2));
            var s2 = b1.R * b1.R + b1.Z * b1.Z;
            var s = Math.Sqrt(s2);
            var dot = b1.R * b2.R + b1.Z * b2.Z;
            var (wr, wz) = ((b2.R * s2 - b1.R * dot) / (s2 * s), (b2.Z * s2 - b1.Z * dot) / (s2 * s));
            return ((b.R - d * b1.Z / s, b.Z + d * b1.R / s), (b1.R - d * wz, b1.Z + d * wr));
        }

        /// <summary>∫ r² dz along the offset by d, from u0 to u1: 5-point Gauss–Legendre over 400 panels.</summary>
        public double R2dZ(double d, double u0, double u1)
        {
            double[] x = [0, -0.5384693101056831, 0.5384693101056831, -0.9061798459386640, 0.9061798459386640];
            double[] w = [0.5688888888888889, 0.4786286704993665, 0.4786286704993665, 0.2369268850561891, 0.2369268850561891];
            const int panels = 400;
            var h = (u1 - u0) / panels;
            var sum = 0.0;
            for (var k = 0; k < panels; k++)
            {
                var mid = u0 + (k + 0.5) * h;
                for (var i = 0; i < 5; i++)
                {
                    var (at, along) = Offset(mid + x[i] * h / 2, d);
                    sum += w[i] * at.R * at.R * along.Z * h / 2;
                }
            }

            return sum;
        }

        /// <summary>Where the offset by d crosses the height z, by bisection (each side here rises throughout).</summary>
        public double WhereZ(double d, double z)
        {
            double lo = 0, hi = 1;
            Assert.True(Offset(lo, d).At.Z < z && Offset(hi, d).At.Z > z, $"the offset by {d} doesn't cross {z}");
            for (var k = 0; k < 200 && hi - lo > 1e-16; k++)
            {
                var mid = (lo + hi) / 2;
                (lo, hi) = Offset(mid, d).At.Z < z ? (mid, hi) : (lo, mid);
            }

            return (lo + hi) / 2;
        }

        /// <summary>The distance from (r, z) to the side: the nearest of 2000 samples, its foot refined by Newton's method.</summary>
        public double DistanceTo(double r, double z)
        {
            double Squared(double u) => (At(u, 0).R - r) * (At(u, 0).R - r) + (At(u, 0).Z - z) * (At(u, 0).Z - z);
            var best = Enumerable.Range(0, 2001).Select(k => k / 2000.0).MinBy(Squared);
            for (var k = 0; k < 50; k++)
            {
                var (b, b1, b2) = (At(best, 0), At(best, 1), At(best, 2));
                var f = (b.R - r) * b1.R + (b.Z - z) * b1.Z;
                var df = b1.R * b1.R + b1.Z * b1.Z + (b.R - r) * b2.R + (b.Z - z) * b2.Z;
                best = Math.Clamp(best - f / df, 0, 1);
            }

            return Math.Sqrt(Squared(best));
        }
    }
}
