using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Xunit;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The thread's form and its construction (<see cref="Threads"/>), measured independently of the code that makes them:
/// figures worked by hand from the ISO 68-1 basic profile, the screw's volume by Pappus, and the three diameters of a cut
/// thread found by probing the result point by point.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(10, "Real threads cut and probed point by point: over a minute in all (26 December 2026).")]
public sealed class ThreadFormTests
{
    // ISO 68-1, for pitch P: H = √3/2 · P = 0.866025·P; D1 = D − 2 · 5H/8 = D − 1.082532·P; D2 = D − 2 · 3H/8 = D − 0.649519·P.
    [Theory]
    [InlineData(5, 0.8, 4.133975, 4.480385)] // M5: 5 − 0.866025 and 5 − 0.519615
    [InlineData(3, 0.5, 2.458734, 2.675240)] // M3: 3 − 0.541266 and 3 − 0.324760
    [InlineData(10, 1.5, 8.376202, 9.025722)] // M10: 10 − 1.623798 and 10 − 0.974279
    [InlineData(6.35, 1.27, 4.975184, 5.525111)] // 1/4-20: 0.25 in, 0.05 in
    public void The_minor_and_pitch_diameters_are_the_basic_profiles(double major, double pitch, double minor, double pitchDiameter)
    {
        Assert.Equal(minor, Threads.MinorOf(major, pitch), 1e-5);
        Assert.Equal(pitchDiameter, Threads.PitchDiameterOf(major, pitch), 1e-5);
    }

    [Fact]
    public void The_profile_has_the_standards_flats_and_thirty_degree_flanks()
    {
        // M5 with no allowance: flats of P/8 = 0.1 at the major radius, P/4 = 0.2 at the minor, flanks at 30° to the radial.
        var side = Threads.Side(2.5, Threads.MinorOf(5, 0.8) / 2, 0.8);
        Assert.Equal(0.1, side[3].Z - side[2].Z, 9);
        Assert.Equal(0.2, side[1].Z - side[0].Z + (side[5].Z - side[4].Z), 9);
        var flank = Math.Atan2(side[2].Z - side[1].Z, side[2].R - side[1].R) * 180 / Math.PI;
        Assert.Equal(30, flank, 6);
    }

    [Fact]
    public void A_screw_is_one_valid_solid_of_Pappuss_volume()
    {
        // M6, 10 turns, its wall at half the minor radius: a turn is 2π times the profile's first moment about the axis.
        var rMajor = 3.1;
        var rMinor = (Threads.MinorOf(6, 1) + 0.2) / 2;
        var screw = Threads.Screw(rMajor, rMinor, 1, rMinor / 2, 10, -5, leftHanded: false);
        var profile = new List<(double R, double Z)> { (rMinor / 2, -0.5) };
        profile.AddRange(Threads.Side(rMajor, rMinor, 1));
        profile.Add((rMinor / 2, 0.5));
        Assert.Equal(Threads.FirstMoment(profile) * 2 * Math.PI * 10, screw.Volume, 6);
        Assert.Single(screw.Solids());
        // Its height is a pitch more than its turns: it starts at -5 and ends at 6.
        var box = screw.Shape.Bounds().Value;
        Assert.Equal(-5, box.Minimum.Z, 3);
        Assert.Equal(6, box.Maximum.Z, 3);
    }

    [Fact]
    public void The_first_moment_of_a_rectangle_is_its_area_times_its_centres_radius()
    {
        // A 2 × 1 rectangle from r = 3 to 5: area 2, centre at r = 4, so 8.
        Assert.Equal(8, Threads.FirstMoment([(3, 0), (5, 0), (5, 1), (3, 1)]), 12);
    }

    [Theory]
    [InlineData(5, 0.8, 0.2)]
    [InlineData(5, 0.8, 0)]
    [InlineData(3, 0.5, 0.2)]
    [InlineData(10, 1.5, 0.3)]
    public void A_tapped_hole_measures_the_standards_diameters_and_the_allowance(double major, double pitch, double allowance)
    {
        // A 20 × 20 × 8 plate (30 wide for M10), its top at 0, tapped through at the origin, and sectioned by the XZ plane.
        // In the section, on the +X side, between 2 and 6 mm down: the nearest the thread's outline comes to the axis is the
        // minor radius, and the farthest the major; and each flank, a straight line in the section, crosses the pitch
        // radius half a pitch from the next, as the form's tooth and space are equal there.
        var side = major > 6 ? 30 : 20;
        var plate = new Box(side, side, 8, align: new Alignment(Align.Center, Align.Center, Align.Maximum));
        var said = new List<Threads.Finding>();
        var tapped = Threads.Tapped(plate, [Placement.Identity], "M", major, pitch, allowance, through: true, depth: 0, threadDepth: null, leftHanded: false, leadIn: true, said);
        Assert.Empty(said);
        var section = Kerf.Modeling.Operations.Section(tapped.Shape, Frame3D.XZ).Value;
        var edges = section.Edges().Where(e => e.Center().X > 0 && e.Center().X < major && e.Center().Z < -2 && e.Center().Z > -6).ToList();
        var points = edges.SelectMany(e => Enumerable.Range(0, 21).Select(k => e.PositionAt(k / 20.0))).ToList();
        Assert.Equal((Threads.MinorOf(major, pitch) + allowance) / 2, points.Min(p => p.X), 4);
        Assert.Equal((major + allowance) / 2, points.Max(p => p.X), 4);
        var pitchRadius = (Threads.PitchDiameterOf(major, pitch) + allowance) / 2;
        var crossings = edges.Select(e => (A: e.PositionAt(0), B: e.PositionAt(1)))
            .Where(l => Math.Abs(l.A.X - l.B.X) > pitch / 4 && (l.A.X - pitchRadius) * (l.B.X - pitchRadius) < 0)
            .Select(l => l.A.Z + (pitchRadius - l.A.X) / (l.B.X - l.A.X) * (l.B.Z - l.A.Z)).Order().ToList();
        Assert.True(crossings.Count >= 4, $"{crossings.Count} flanks crossed");
        foreach (var (a, b) in crossings.Zip(crossings.Skip(1)))
        {
            Assert.Equal(pitch / 2, b - a, 4);
        }

        // And its flanks lean 30° from the radial: rise over run is tan 30° on each.
        foreach (var (a, b) in edges.Select(e => (e.PositionAt(0), e.PositionAt(1))).Where(l => Math.Abs(l.Item1.X - l.Item2.X) > pitch / 4))
        {
            Assert.Equal(Math.Tan(Math.PI / 6), Math.Abs((b.Z - a.Z) / (b.X - a.X)), 4);
        }
    }

    [Fact]
    public void A_left_hand_thread_turns_the_other_way()
    {
        // At a quarter turn round from +X, a right-hand thread's crest has risen a quarter pitch; a left hand's has fallen.
        var plate = new Box(20, 20, 8, align: new Alignment(Align.Center, Align.Center, Align.Maximum));
        Part Tapped(bool left) => Threads.Tapped(plate, [Placement.Identity], "M5", 5, 0.8, 0.2, true, 0, null, left, false, []);
        var right = Tapped(false);
        var left = Tapped(true);
        // Somewhere round the quarter turn the two differ: the same point is in one and not the other.
        var differ = Enumerable.Range(0, 40).Any(k =>
        {
            var p = new Point3D(0, 2.45, -4 + 0.8 * k / 40);
            return right.IsInside(p) != left.IsInside(p);
        });
        Assert.True(differ);
    }

    [Fact]
    public void A_result_of_the_wrong_shape_is_refused_by_the_measure()
    {
        // The thread cut with an allowance of 0.2, measured as if it had none: every diameter is 0.1 mm off on the radius.
        var plate = new Box(20, 20, 8, align: new Alignment(Align.Center, Align.Center, Align.Maximum));
        var tapped = Threads.Tapped(plate, [Placement.Identity], "M5", 5, 0.8, 0.2, true, 0, null, false, false, []);
        var bottom = Threads.ScrewBottom(8, true, null, 0.8);
        var phase = Threads.Phase(Placement.Identity, 0.8, false, bottom);
        // Measured as it was cut, it passes.
        Threads.Measure(plate, tapped, Placement.Identity, 2.6, (Threads.MinorOf(5, 0.8) + 0.2) / 2, 0.8, bottom, -4, leftHanded: false, inside: true, hole: 1, phase: phase);
        var e = Assert.Throws<Refused>(() => Threads.Measure(plate, tapped, Placement.Identity, 2.5, Threads.MinorOf(5, 0.8) / 2, 0.8,
            bottom, -4, leftHanded: false, inside: true, hole: 1, phase: phase));
        Assert.Equal("swarf.thread-wrong", e.Code);
        // And the same, measured with the wrong hand.
        e = Assert.Throws<Refused>(() => Threads.Measure(plate, tapped, Placement.Identity, 2.6, (Threads.MinorOf(5, 0.8) + 0.2) / 2, 0.8,
            bottom, -4, leftHanded: true, inside: true, hole: 1, phase: Threads.Phase(Placement.Identity, 0.8, true, bottom)));
        Assert.Equal("swarf.thread-wrong", e.Code);
    }
}
