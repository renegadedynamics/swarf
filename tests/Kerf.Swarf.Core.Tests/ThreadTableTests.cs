using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Xunit;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Swarf's thread and insert tables (proposed, 22 November 2026): each figure pinned to the standard it was read from, and
/// every row of the thread table cut into a plate, so a size Kerf can't make is found here and not by a maker. With
/// <c>SWARF_THREAD_SWEEP=1</c>, every row at three lengths, three allowances and both hands, timed (the limits in
/// docs/kerf-requests.md and the pull request were found so).
/// </summary>
[Kerf.Swarf.Tests.RunsLong(21, "Every row of the thread table cut: 3 min 20 s in all on a loaded machine (24 November 2026).")]
public sealed class ThreadTableTests(ITestOutputHelper output)
{
    // ISO 261's coarse pitches for M2 to M12, and the unified threads' pitches as 1/TPI inch.
    [Theory]
    [InlineData("M2", 2, 0.4)]
    [InlineData("M2.5", 2.5, 0.45)]
    [InlineData("M3", 3, 0.5)]
    [InlineData("M4", 4, 0.7)]
    [InlineData("M5", 5, 0.8)]
    [InlineData("M6", 6, 1)]
    [InlineData("M8", 8, 1.25)]
    [InlineData("M10", 10, 1.5)]
    [InlineData("M12", 12, 1.75)]
    [InlineData("M8x1", 8, 1)]
    [InlineData("1/4-20", 6.35, 1.27)]
    [InlineData("#10-24", 4.826, 1.0583333333333333)]
    [InlineData("#4-40", 2.8448, 0.635)]
    public void A_thread_rows_figures_are_the_standards(string key, double major, double pitch)
    {
        var row = TableLibrary.Swarf.Row(TableKind.Threads, key)!;
        Assert.Equal(major, row.Number("major"), 9);
        Assert.Equal(pitch, row.Number("pitch"), 9);
        Assert.Empty(TableKind.Threads.Doubts(row));
    }

    /// <summary>
    /// CNC Kitchen's standard heat-set inserts (owner, 24 November 2026), as its datasheet "Heat-Set Insert Dimensions &amp;
    /// Design Guidelines" (cnckitchen.com, the edition of June 2025, read 24 November 2026) gives them: each size's standard
    /// insert by its length (L), its hole (D2) and its least wall (W). The pocket's depth is L and 1 mm, the datasheet's
    /// least for a blind hole. docs/tables/inserts-cnc-kitchen.md records where each came from. M8, M10 and the unified
    /// sizes were added on 26 November 2026 from the same datasheet (SHA-256 899ae9ae…c706), whose unified inserts'
    /// figures are in millimetres, as here.
    /// </summary>
    public static IReadOnlyList<(string Key, double Length, double Diameter, double Wall)> CncKitchens { get; } =
    [
        ("M2", 3, 3.2, 1.3),
        ("M2.5", 4, 4.0, 1.6),
        ("M3", 5.7, 4.0, 1.6),
        ("M4", 8.1, 5.7, 2.1),
        ("M5", 9.5, 6.5, 2.6),
        ("M6", 12.7, 8.1, 3.3),
        ("M8", 12.7, 9.7, 4.5),
        ("M10", 12.7, 12.0, 6.0),
        ("#4-40", 5.7, 4.0, 1.6),
        ("#6-32", 7.1, 4.8, 1.8),
        ("#8-32", 8.2, 5.7, 2.1),
        ("#10-24", 9.5, 6.5, 2.6),
        ("1/4-20", 12.7, 8.1, 3.3),
        ("5/16-18", 12.7, 9.7, 4.5),
        ("3/8-16", 12.7, 12.0, 6.0),
        ("#10-32", 9.5, 6.5, 2.6),
    ];

    /// <summary>CNC Kitchen's figures as a theory's cases.</summary>
    public static TheoryData<string, double, double, double> CncKitchensInserts()
    {
        var data = new TheoryData<string, double, double, double>();
        foreach (var (key, length, diameter, wall) in CncKitchens)
        {
            data.Add(key, length, diameter, wall);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(CncKitchensInserts))]
    public void An_insert_rows_figures_are_cnc_kitchens_datasheets(string key, double length, double diameter, double wall)
    {
        var row = TableLibrary.Swarf.Row(TableKind.Inserts, key)!;
        Assert.Equal(diameter, row.Number("diameter"), 9);
        Assert.Equal(length + 1, row.Number("depth"), 9);
        Assert.Equal(wall, row.Number("wall"), 9);
        // The source names the brand, the part and the datasheet, so a maker with another brand's inserts knows to edit it.
        Assert.Contains($"CNC Kitchen's standard {key} × {length.ToString(System.Globalization.CultureInfo.InvariantCulture)} heat-set insert", row.Source);
        Assert.Contains("Heat-Set Insert Dimensions & Design Guidelines", row.Source);
        Assert.Empty(TableKind.Inserts.Doubts(row));
    }

    [Fact]
    public void The_insert_table_is_cnc_kitchens_sizes_and_no_others()
    {
        // A row added without its figures checked against a datasheet would be caught here, not by a maker's split part.
        Assert.Equal(
            CncKitchens.Select(r => r.Key).Order(StringComparer.Ordinal),
            TableLibrary.Swarf.Rows(TableKind.Inserts).Select(r => r.Key).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Every_insert_row_is_keyed_as_a_thread_of_the_thread_table()
    {
        // An insert is named by its thread, so its key is the thread table's (1/4-20, not 1/4"-20 UNC as the datasheet
        // writes it): a maker who taps #6-32 finds the insert of the same name. CNC Kitchen's #2-56 and G1/8"-28 inserts
        // are left out because Swarf has no such thread.
        Assert.All(TableLibrary.Swarf.Rows(TableKind.Inserts), r => Assert.NotNull(TableLibrary.Swarf.Row(TableKind.Threads, r.Key)));
    }

    [Fact]
    public void A_pitch_typed_ten_times_too_large_is_doubted()
    {
        var row = TableLibrary.Swarf.Row(TableKind.Threads, "M5")!;
        var slip = row.With("pitch", new Literal(new Values.NumberValue(8, Values.Dimension.Length)));
        Assert.Single(TableKind.Threads.Doubts(slip));
    }

    // A thread cut through a plate twice its diameter thick, or blind to a depth, checked by Threads' own measures.
    private static (Part Part, List<Threads.Finding> Said) Cut(double major, double pitch, double allowance, double length, bool through, bool left)
    {
        var side = 3 * major + 10;
        var plate = new Box(side, side, through ? length : length + 2 * major, align: new Alignment(Align.Center, Align.Center, Align.Maximum));
        var said = new List<Threads.Finding>();
        var part = Threads.Tapped(plate, [Placement.Identity], "the size", major, pitch, allowance, through, through ? 0 : length, null, left, leadIn: true, said);
        return (part, said);
    }

    /// <summary>The keys of Swarf's thread table's rows: a case each, as every row in one test took two minutes, past the
    /// run's two-minute hang limit when it was the last test running (24 November 2026).</summary>
    public static TheoryData<string> ThreadRows() => [.. TableLibrary.Swarf.Rows(TableKind.Threads).Select(r => r.Key)];

    [Theory]
    [MemberData(nameof(ThreadRows))]
    public void Every_row_of_Swarfs_thread_table_cuts_a_sound_thread(string key)
    {
        var row = TableLibrary.Swarf.Rows(TableKind.Threads).Single(r => r.Key == key);
        try
        {
            var (part, said) = Cut(row.Number("major"), row.Number("pitch"), Operations.BuiltIn.FirstAllowance, 2 * row.Number("major"), through: true, left: false);
            Assert.True(((Kerf.Topology.Shape)part.Shape).IsValid);
            // A fine pitch is shallow: 0.2 mm is more than half of M3x0.35's thread, and that alone is said.
            Assert.All(said, s => Assert.Equal("swarf.thread-shallow", s.Code));
        }
        catch (Refused refused)
        {
            Assert.Fail($"{row.Key}: {refused.Said} {refused.Detail}");
        }
    }

    // The gated sweeps' cases (SWARF_THREAD_SWEEP=1, or the slow suite's SWARF_SLOW_SUITE=1, as the App tests' SlowSuite
    // reads it; SWARF_THREAD_SWEEP_ONLY to name rows): every row of the thread table at three lengths, three allowances and
    // both hands, a case each, so each is judged and named on its own and none runs silent past the hang limit. Without
    // either switch, one case that does nothing, so the ordinary run's count is what it was.
    private static IEnumerable<(string Key, double Major, double Pitch)> SweptRows()
    {
        var only = Environment.GetEnvironmentVariable("SWARF_THREAD_SWEEP_ONLY");
        return TableLibrary.Swarf.Rows(TableKind.Threads).Where(r => only is null || only.Split(',').Contains(r.Key))
                           .Select(r => (r.Key, r.Number("major"), r.Number("pitch")));
    }

    private static bool Sweeping =>
        Environment.GetEnvironmentVariable("SWARF_THREAD_SWEEP") == "1" || Environment.GetEnvironmentVariable("SWARF_SLOW_SUITE") == "1";

    public static TheoryData<string, double, bool, double, bool> SweptHoles()
    {
        var data = new TheoryData<string, double, bool, double, bool>();
        if (!Sweeping)
        {
            data.Add("off", 0, false, 0, false);
            return data;
        }

        foreach (var (key, major, pitch) in SweptRows())
        {
            foreach (var (length, through) in new[] { (3 * pitch, false), (2 * major, true), (4 * major, false) })
            {
                foreach (var allowance in new[] { 0, 0.2, 0.4 })
                {
                    foreach (var left in new[] { false, true })
                    {
                        data.Add(key, length, through, allowance, left);
                    }
                }
            }
        }

        return data;
    }

    public static TheoryData<string, double, double, bool> SweptBolts()
    {
        var data = new TheoryData<string, double, double, bool>();
        if (!Sweeping)
        {
            data.Add("off", 0, 0, false);
            return data;
        }

        foreach (var (key, major, pitch) in SweptRows())
        {
            // A length of 0 is the whole face.
            foreach (var length in new[] { 3 * pitch, 2 * major, 0 })
            {
                foreach (var allowance in new[] { 0, 0.2, 0.4 })
                {
                    foreach (var left in new[] { false, true })
                    {
                        data.Add(key, length, allowance, left);
                    }
                }
            }
        }

        return data;
    }

    // The one refusal a swept case may give: an allowance the size's thread can't take, which is the rule, not a fault.
    private static void OnlyTheAllowanceRule(Refused refused, string what) =>
        Assert.True(refused.Code == "swarf.thread-allowance", $"{what}: {refused.Code}: {refused.Said} {refused.Detail}");

    [Theory]
    [MemberData(nameof(SweptBolts))]
    public void Every_bolt_of_the_table_at_every_length_allowance_and_hand(string key, double length, double allowance, bool left)
    {
        if (key == "off")
        {
            return;
        }

        // A head twice the thread's size and a shank of it on top, threaded from the shank's free end: three turns, two
        // diameters, the whole four diameters. Cut once (Kerf 0.10.0-offline.5): valid, one solid, never thread-wrong.
        var row = TableLibrary.Swarf.Rows(TableKind.Threads).Single(r => r.Key == key);
        var (major, pitch) = (row.Number("major"), row.Number("pitch"));
        var head = new Cylinder(major, major, align: new Alignment(Align.Center, Align.Center, Align.Minimum));
        var shank = new Cylinder(major / 2, 4 * major, align: new Alignment(Align.Center, Align.Center, Align.Minimum)).Moved(Placement.Translation(new Vector3D(0, 0, major)));
        var bolt = head.Add([shank.Shape]).Value;
        var face = bolt.Faces().Where(f => f.GeometryKind == GeometryKind.Cylinder && Math.Abs((f.Radius ?? 0) - major / 2) < 1e-9).ToShapeList();
        var what = $"bolt {key} {(length > 0 ? $"{length:0.##} mm" : "whole")}, allowance {allowance}, {(left ? "left" : "right")}";
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var said = new List<Threads.Finding>();
            var part = Threads.Threaded(bolt, face, "the size", major, pitch, allowance, length > 0 ? length : null, left, chamfer: true, said);
            Assert.True(((Kerf.Topology.Shape)part.Shape).IsValid, $"{what}: not valid");
            Assert.Single(part.Solids());
            // What it took, against the tools' union worked independently (ThreadVolumes.Judge: a part in a million and the
            // working's own error).
            var (taken, allowed) = ThreadVolumes.Judge(finer => ThreadVolumes.Bolt(major, pitch, allowance, major / 2, 4 * major, length > 0 ? length : null, chamfer: true, finer));
            Assert.True(Math.Abs(bolt.Volume - part.Volume - taken) <= allowed, $"{what}: took {bolt.Volume - part.Volume} against {taken}, give or take {allowed}");
            output.WriteLine($"{what}: ok, {part.Faces().Count} faces ({clock.ElapsedMilliseconds} ms)");
        }
        catch (Refused refused)
        {
            OnlyTheAllowanceRule(refused, what);
        }
    }

    [Theory]
    [MemberData(nameof(SweptHoles))]
    public void The_whole_table_at_every_length_allowance_and_hand(string key, double length, bool through, double allowance, bool left)
    {
        if (key == "off")
        {
            return;
        }

        // Cut once (Kerf 0.10.0-offline.5): valid, one solid, never thread-wrong; through, the volume its form and lead-in
        // take (Pappus, the lead-in's cone, the far end's plain bore), to a part in a million of the plate; blind, the tools'
        // union worked independently (ThreadVolumes.Judge: a part in a million and the working's own error).
        var row = TableLibrary.Swarf.Rows(TableKind.Threads).Single(r => r.Key == key);
        var (major, pitch) = (row.Number("major"), row.Number("pitch"));
        var what = $"{key} {(through ? "through" : "blind")} {length:0.##} mm, allowance {allowance}, {(left ? "left" : "right")}";
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var (part, _) = Cut(major, pitch, allowance, length, through, left);
            Assert.True(((Kerf.Topology.Shape)part.Shape).IsValid, $"{what}: not valid");
            Assert.Single(part.Solids());
            if (through)
            {
                var side = 3 * major + 10;
                var rMajor = (major + allowance) / 2;
                var exit = Math.PI * (rMajor + Threads.Hair) * (rMajor + Threads.Hair) * pitch / 16 - Removed(major, pitch, allowance, pitch / 16);
                var expected = side * side * length - Removed(major, pitch, allowance, length) - Threads.LeadInTakes(major, pitch, allowance, length) - exit;
                Assert.True(Math.Abs(part.Volume - expected) <= 1e-6 * side * side * length, $"{what}: {part.Volume} against {expected}");
            }
            else
            {
                var side = 3 * major + 10;
                var tall = length + 2 * major;
                var (taken, allowed) = ThreadVolumes.Judge(finer => ThreadVolumes.Hole(major, pitch, allowance, length, false, null, leadIn: true, -tall, finer));
                Assert.True(Math.Abs(side * side * tall - part.Volume - taken) <= allowed, $"{what}: took {side * side * tall - part.Volume} against {taken}, give or take {allowed}");
            }

            output.WriteLine($"{what}: ok, {part.Faces().Count} faces ({clock.ElapsedMilliseconds} ms)");
        }
        catch (Refused refused)
        {
            OnlyTheAllowanceRule(refused, what);
        }
    }

    // The volume a thread through a slab L thick takes, with no lead-in: Pappus over its form, a pitch at a time.
    private static double Removed(double major, double pitch, double allowance, double length)
    {
        var side = Threads.Side((major + allowance) / 2, (Threads.MinorOf(major, pitch) + allowance) / 2, pitch);
        var polygon = new List<(double R, double Z)> { (0, -pitch / 2) };
        polygon.AddRange(side);
        polygon.Add((0, pitch / 2));
        return 2 * Math.PI * Threads.FirstMoment(polygon) * length / pitch;
    }
}
