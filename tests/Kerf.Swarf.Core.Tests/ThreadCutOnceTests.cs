using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Xunit;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Threads cut once (Kerf 0.10.0-offline.5, its decisions 9601 to 9603, Swarf's request 44): a threaded hole's screw, core,
/// bore and lead-in cone in one cut, and a bolt's screw in one, never tried again another way. Each case is one Swarf
/// tried again before Kerf cut it right: the inner wall moved (an M5 with no allowance through 10 mm; a left-hand blind
/// thread four diameters deep), the lead-in cut by a second cut (request 44's own box and cone), a bolt's outer wall moved
/// (a 1/4-20 with no allowance, right hand). Each is checked by the volume its form takes, worked by hand: Pappus for the
/// thread, and what the lead-in's cone takes besides worked here by slices, independent of <see cref="Threads.LeadInTakes"/>.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(23, "Real threads cut and measured: over a minute in all (26 December 2026).")]
public sealed class ThreadCutOnceTests
{
    // The volume a thread through a slab L thick takes, with no lead-in: Pappus over its form, a pitch at a time.
    private static double Removed(double major, double pitch, double allowance, double length)
    {
        var side = Threads.Side((major + allowance) / 2, (Threads.MinorOf(major, pitch) + allowance) / 2, pitch);
        var polygon = new List<(double R, double Z)> { (0, -pitch / 2) };
        polygon.AddRange(side);
        polygon.Add((0, pitch / 2));
        return 2 * Math.PI * Threads.FirstMoment(polygon) * length / pitch;
    }

    // What the lead-in's 90° cone (radius the mouth's and z) takes besides the thread, from a hole L long: by slices, 4000 down
    // the cone and 2000 round a pitch, each slice the disc of the larger of the cone's radius and the hole's, less the hole's.
    private static double ConeBySlices(double major, double pitch, double allowance, double length)
    {
        var (rMajor, rMinor) = ((major + allowance) / 2, (Threads.MinorOf(major, pitch) + allowance) / 2);
        var side = Threads.Side(rMajor, rMinor, pitch);
        double R(double u)
        {
            for (var k = 0; k + 1 < side.Length; k++)
            {
                if (u <= side[k + 1].Z)
                {
                    var t = (u - side[k].Z) / (side[k + 1].Z - side[k].Z);
                    return side[k].R + t * (side[k + 1].R - side[k].R);
                }
            }

            return side[^1].R;
        }

        var mouth = rMajor + pitch / 4;
        var depth = Math.Min(length, mouth - rMinor);
        const int down = 4000, round = 2000;
        var taken = 0.0;
        for (var i = 0; i < down; i++)
        {
            var c = mouth - (i + 0.5) * depth / down;
            var mean = 0.0;
            for (var j = 0; j < round; j++)
            {
                var r = R(-pitch / 2 + (j + 0.5) * pitch / round);
                mean += Math.Max(r, c) * Math.Max(r, c) - r * r;
            }

            taken += Math.PI * mean / round * depth / down;
        }

        return taken;
    }

    [Theory]
    [InlineData(3, 0.5, 0.2, 8)]
    [InlineData(5, 0.8, 0.2, 10)]
    [InlineData(10, 1.5, 0, 20)]
    public void What_the_lead_in_takes_besides_the_thread_is_the_slices_figure(double major, double pitch, double allowance, double length) =>
        Assert.Equal(ConeBySlices(major, pitch, allowance, length), Threads.LeadInTakes(major, pitch, allowance, length), 4);

    [Theory]
    // Request 44's own box and cone: M3 × 0.5, allowance 0.2, through 8 mm, the lead-in in the same cut.
    [InlineData(3, 0.5, 0.2, 8, true)]
    // The case the inner wall was moved for: an M5 with no allowance through 10 mm, with the lead-in and without.
    [InlineData(5, 0.8, 0, 10, true)]
    [InlineData(5, 0.8, 0, 10, false)]
    public void A_through_thread_is_cut_once_and_takes_its_forms_volume(double major, double pitch, double allowance, double length, bool leadIn)
    {
        // Cut into the part itself, not from a sleeve, so this is the one cut and its second of the ends.
        Threads.CutOnly.Value = true;
        try
        {
            var plate = new Part(new Box(20, 20, length, align: new Alignment(Align.Center, Align.Center, Align.Maximum)).Shape);
            var said = new List<Threads.Finding>();
            var cut = Threads.Tapped(plate, [Placement.Identity], "the size", major, pitch, allowance, true, 0, null, false, leadIn, said);
            Assert.True(((Kerf.Topology.Shape)cut.Shape).IsValid);
            Assert.Single(cut.Solids());
            // The thread, and the lead-in's cone or the mouth's plain bore at the top, and the far end's plain bore: each
            // bore a hair over the major radius for a sixteenth of a pitch, less what the form already takes there.
            var (rMajor, hair) = ((major + allowance) / 2, Threads.Hair);
            var bore = Math.PI * (rMajor + hair) * (rMajor + hair) * pitch / 16 - Removed(major, pitch, allowance, pitch / 16);
            var expected = 400 * length - Removed(major, pitch, allowance, length) - (leadIn ? ConeBySlices(major, pitch, allowance, length) : bore) - bore;
            Assert.Equal(expected, cut.Volume, 3);
        }
        finally
        {
            Threads.CutOnly.Value = false;
        }
    }

    [Fact]
    public void A_left_hand_blind_thread_four_diameters_deep_is_cut_once_and_measured_right()
    {
        // The other case the inner wall was moved for: M6, left hand, blind 24 mm, with its lead-in; cut into the part, and
        // made from its sleeve, whose through-and-blind checks (the form measured on the result) are Swarf's own.
        foreach (var cutOnly in new[] { true, false })
        {
            Threads.CutOnly.Value = cutOnly;
            try
            {
                var plate = new Part(new Box(30, 30, 30, align: new Alignment(Align.Center, Align.Center, Align.Maximum)).Shape);
                var said = new List<Threads.Finding>();
                var cut = Threads.Tapped(plate, [Placement.Identity], "M6", 6, 1, 0.2, false, 24, null, true, true, said);
                Assert.True(((Kerf.Topology.Shape)cut.Shape).IsValid);
                Assert.Single(cut.Solids());
            }
            finally
            {
                Threads.CutOnly.Value = false;
            }
        }
    }

    [Fact]
    public void A_through_sleeve_with_its_lead_in_passes_its_volume_check()
    {
        // A sleeve's volume is checked against Pappus less what the lead-in takes, in the same cut: a figure off by more
        // than a part in a million of the blank refuses the thread, so this passing is the check holding at M5.
        var sleeve = Threads.Sleeve(5, 0.8, 0.2, 10, true, null, false, true, "M5 lead-in");
        Assert.True(((Kerf.Topology.Shape)sleeve.Sleeve.Shape).IsValid);
    }

    [Fact]
    public void A_sleeve_Kerf_made_again_warns_at_every_hole_made_from_it_not_only_the_first()
    {
        // Request 44's M3 through a hair over 8 mm, with its lead-in: Kerf's first cut is proved wrong and made again with a
        // fuzzy value (its decision 9603), and warns. The sleeve is cut once and kept for every hole of its kind, so a later
        // hole must say the same, not only the hole that cut it.
        Warned.Begin();
        _ = Threads.Sleeve(3, 0.5, 0.2, 8.000001, true, null, false, true, "M3 a hair long");
        Assert.Contains(Warned.Said, w => w.Code == "boolean.retried-with-fuzzy-tolerance");
        Warned.Begin();
        _ = Threads.Sleeve(3, 0.5, 0.2, 8.000001, true, null, false, true, "M3 a hair long");
        Assert.Contains(Warned.Said, w => w.Code == "boolean.retried-with-fuzzy-tolerance");
    }

    [Fact]
    public void The_sweeps_volume_check_holds_a_right_blind_hole_and_bolt_and_fails_one_cut_a_little_more()
    {
        // The gated sweep (ThreadTableTests) checks a blind hole and a bolt by the tools' union worked independently
        // (ThreadVolumes.Judge): right cuts pass it, and the same with 0.125 mm³ more taken (a 0.5 mm cube) don't.
        const double major = 5, pitch = 0.8, allowance = 0.2, length = 10;
        var side = 3 * major + 10;
        var tall = length + 2 * major;
        var plate = new Part(new Box(side, side, tall, align: new Alignment(Align.Center, Align.Center, Align.Maximum)).Shape);
        var hole = Threads.Tapped(plate, [Placement.Identity], "M5", major, pitch, allowance, false, length, null, true, true, []);
        var (taken, allowed) = ThreadVolumes.Judge(finer => ThreadVolumes.Hole(major, pitch, allowance, length, false, null, leadIn: true, -tall, finer));
        Assert.True(Math.Abs(plate.Volume - hole.Volume - taken) <= allowed, $"took {plate.Volume - hole.Volume} against {taken}, give or take {allowed}");
        var more = hole.Subtract([new Box(0.5, 0.5, 0.5, align: new Alignment(Align.Center, Align.Center, Align.Maximum)).Moved(Placement.Translation(new Vector3D(side / 2 - 2, 0, 0))).Shape]).Value;
        Assert.False(Math.Abs(plate.Volume - more.Volume - taken) <= allowed, $"allowed {allowed}");

        var head = new Cylinder(major, major, align: new Alignment(Align.Center, Align.Center, Align.Minimum));
        var shank = new Cylinder(major / 2, 4 * major, align: new Alignment(Align.Center, Align.Center, Align.Minimum)).Moved(Placement.Translation(new Vector3D(0, 0, major)));
        var bolt = head.Add([shank.Shape]).Value;
        var face = bolt.Faces().Where(f => f.GeometryKind == GeometryKind.Cylinder && Math.Abs((f.Radius ?? 0) - major / 2) < 1e-9).ToShapeList();
        var threaded = Threads.Threaded(bolt, face, "M5", major, pitch, allowance, 2 * major, false, true, []);
        var (off, give) = ThreadVolumes.Judge(finer => ThreadVolumes.Bolt(major, pitch, allowance, major / 2, 4 * major, 2 * major, chamfer: true, finer));
        Assert.True(Math.Abs(bolt.Volume - threaded.Volume - off) <= give, $"took {bolt.Volume - threaded.Volume} against {off}, give or take {give}");
        var nicked = threaded.Subtract([new Box(0.5, 0.5, 0.5, align: new Alignment(Align.Center, Align.Center, Align.Minimum)).Moved(Placement.Translation(new Vector3D(major, 0, 0))).Shape]).Value;
        Assert.False(Math.Abs(bolt.Volume - nicked.Volume - off) <= give, $"allowed {give}");
    }

    [Fact]
    public void A_quarter_twenty_bolt_with_no_allowance_is_cut_once()
    {
        // The case the bolt's outer wall was moved for: 1/4-20, no allowance, right hand, its chamfer.
        var (major, pitch) = (6.35, 1.27);
        var head = new Cylinder(major, major, align: new Alignment(Align.Center, Align.Center, Align.Minimum));
        var shank = new Cylinder(major / 2, 4 * major, align: new Alignment(Align.Center, Align.Center, Align.Minimum)).Moved(Placement.Translation(new Vector3D(0, 0, major)));
        var bolt = head.Add([shank.Shape]).Value;
        var face = bolt.Faces().Where(f => f.GeometryKind == GeometryKind.Cylinder && Math.Abs((f.Radius ?? 0) - major / 2) < 1e-9).ToShapeList();
        var said = new List<Threads.Finding>();
        var cut = Threads.Threaded(bolt, face, "1/4-20", major, pitch, 0, null, false, true, said);
        Assert.True(((Kerf.Topology.Shape)cut.Shape).IsValid);
        Assert.Single(cut.Solids());
        Assert.True(cut.Volume < bolt.Volume);
    }
}
