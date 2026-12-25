using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;
using Kerf.Geometry;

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
// The leaning bowl's cases take up to 49.3 s each in a loaded full run: Kerf's shell of it alone 5.5 to 8 s (its size
// check refining the inside's control hull), Swarf's check of its volume (OffsetChecks) and the test's own integration to
// 1e-10 some seconds more each.
[Kerf.Swarf.Tests.RunsLong(50, "the leaning bowl's shell, 49.3 s at most in a full run: Kerf's shell 5.5 to 8 s alone, its volume checked and integrated to 1e-10")]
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
        // From Kerf 0.12.0 (its decision 3170) the box of an offset face over a revolution whose extremes lie on its edges
        // isn't called known, so the shell's size check says it measured its box or held a face loosely: right, and said,
        // but asked of Kerf to prove (Swarf's request 83). Nothing else may be said.
        Assert.All(made.Warnings, w => Assert.Contains(w.Code, (string[])["measurement.box-measured", "measurement.box-fallback"]));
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
        var volume = ((Kerf.Topology.Shape)shell).IntegrateVolume(new MassOptions { Tolerance = 1e-10 }).Value;
        TestContext.Current.TestOutputHelper?.WriteLine(FormattableString.Invariant(
            $"{(bothEnds ? "open both ends" : "open at the rim")}, {t}: Kerf {volume:R} (shown {shell.Volume:R}), independent {expected:R}, relative {(volume - expected) / expected:E2}"));
        Assert.InRange(volume, expected * (1 - 1e-8), expected * (1 + 1e-8));
        Assert.InRange(shell.Volume, expected * (1 - 2e-7), expected * (1 + 2e-7));

        // The wall: the inside's offset face, at a grid of points, each the thickness from the side (r = √(x² + z²) about Y).
        var inside = shell.Faces().Where(f => f.GeometryKind == GeometryKind.Offset).ToList();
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

    [Theory]
    [InlineData(0.5)]
    [InlineData(2)]
    [InlineData(8)]
    [InlineData(20)]
    public async Task A_bowl_shelled_outside_is_built_right_to_its_rim_and_shows_its_volume_finely(double t)
    {
        // Kerf extended the outside wall's offset of the spline up to the open rim by an approximation (at 2 mm the rim was a
        // B-spline 0.003 mm out of round), which Swarf warned of; Kerf 0.13.0's rim is right, and nothing is said. And its usual measure of the volume (1e-6) could be well out on such a solid: the
        // leaning bowl at 0.5 mm read 7115.37 mm³ where it is 7126.21 (0.15% low), and at 2 mm 29478.07 where it is
        // 29478.36 measured to 1e-10. So the volume is shown finer (Volumes).
        var (value, _) = await Shelled(Leaning, false, t, "outside");
        Say(value);
        var made = Assert.IsType<PartValue>(value);
        Assert.True(made.Part.IsValid);
        Assert.Single(made.Part.Solids());
        Assert.DoesNotContain(made.Warnings, w => w.Code == Operations.OffsetChecks.RimApproximate);
        // The rim's outer edge is as far out as the side's own tangent carried on, all the way round.
        var rim = made.Part.Edges().Where(e => Math.Abs(e.PositionAt(0.3).Y - Height) < 1e-6)
            .SelectMany(e => Enumerable.Range(0, 200).Select(i => e.PositionAt(i / 200.0))).Select(p => Math.Sqrt((p.X * p.X) + (p.Z * p.Z))).Where(r => r > 40 + (t / 2)).ToList();
        Assert.True(rim.Count >= 200);
        // At the rim the side runs from (30, 40) to (40, 60): 1 out for 2 up.
        Assert.All(rim, r => Assert.Equal(40 + (t * Math.Sqrt(5) / 2), r, 1e-5));

        // Kerf 0.12 couldn't confirm the walls past about 5 mm and refused 8 and 20 (modeling.offset-failed); Kerf 0.13.0 builds
        // them, within 2e-10 of the figure below. The outside bends no tighter than 17.6 mm away from the wall, so 20 is no fold.
        // By Pappus, worked apart from Kerf: the bowl's side offset outwards, joined to the floor moved down by an arc about
        // the foot, and carried on along the side's tangent at the rim up to the rim's plane, as Kerf extends it.
        var expected = Outside(new Meridian(Leaning), t);
        var finer = ((Kerf.Topology.Shape)made.Part).IntegrateVolume(new MassOptions { Tolerance = 1e-10 }).Value;
        TestContext.Current.TestOutputHelper?.WriteLine(FormattableString.Invariant(
            $"outside {t}: shown {made.Part.Volume:R}, to 1e-10 {finer:R}, independent {expected:R}, relative {(finer - expected) / expected:E2}"));
        // Until Kerf 0.13.0 its extension was only near the tangent carried on (2 mm: 4.2e-6 under).
        Assert.InRange(finer, expected * (1 - 1e-8), expected * (1 + 1e-8));

        // Kerf's usual measure was further out than that (0.15% low at 0.5 mm) until Kerf 0.10.0-offline.24 (its decisions
        // 5401 to 5405, answering Swarf's request 60 (a)): it is now right to its own tolerance (7126.212768 against
        // 7126.212692 to 1e-10). Swarf still shows the finer figure (Volumes), never the usual one.
        // On Windows this is checked at 0.5 mm only: at 2 mm the shell is refused first there (the known Windows failure,
        // its IsType above), so the 2 mm figure rests on the other platforms' runs.
        Assert.InRange(made.Part.Volume, finer * (1 - 1e-6), finer * (1 + 1e-6));
        var shown = Operations.Volumes.Of(made.Part);
        Assert.True(shown.Confirmed);
        Assert.Equal(finer, shown.Value);
        Assert.Equal($"solid, {NumberValue.Format(finer)} mm³", made.Summary);
    }

    // The leaning bowl shelled outside 0.5 mm, then one step more: whatever comes after shows the volume as finely, as the
    // volume is measured where it is read (a warning on the shell, as round 2 had it, was lost at the next node).
    [Theory]
    [InlineData("move")]
    [InlineData("join")]
    [InlineData("fillet")]
    public async Task A_shell_moved_joined_or_filleted_shows_its_volume_as_finely_as_the_shell(string then)
    {
        var sketch = Bowl(Leaning);
        var turned = Node("op.revolve", ("sketch", Up));
        var shell = Node("op.shell", ("openings", Select("select.faces", Ref(turned), ".GroupBy(Axis.Y).Last()")), ("thickness", Mm(0.5)), ("side", Choice("outside")));
        var box = Box(10, 10, 10);
        var away = Node("op.move", ("shape", Ref(box)), ("by", Vector(200, 0, 0)));
        Node[] after = then switch
        {
            "move" => [Node("op.move", ("shape", Ref(shell)), ("by", Vector(10, 0, 0)))],
            "join" => [box, away, Node("op.join", ("target", Ref(shell)), ("tool", Ref(away)))],
            // The bowl's own rim, a circle where the rim's ring meets its inside, rounded a little.
            _ => [Node("op.fillet", ("edges", Select("select.edges", Ref(shell), ".Where(GeomType.Circle).GroupBy(Axis.Y).Last()")), ("radius", Mm(0.1)))],
        };
        var nodes = (Node[])[sketch, turned, shell, .. after];
        var results = await new Evaluator().Evaluate(await Filled(Linked(nodes)), Token);
        var last = results[nodes[^1].Id];
        Say(last);
        var made = Assert.IsType<PartValue>(last);
        Assert.Contains(made.Part.Faces(), f => f.GeometryKind == GeometryKind.Offset);
        // The figure shown is the fine one: the whole integrated to 1e-10, or, joined to a box apart (two bodies), the sum of
        // each's (Volumes): the shell's own 7126.212684 and the box's 1000, where the two integrated as one read 8126.212630
        // (6.6e-9 apart, both 2.6e-7 from Pappus; the sum is the shell's figure exactly).
        var finer = ((Kerf.Topology.Shape)made.Part).IntegrateVolume(new MassOptions { Tolerance = 1e-10 }).Value;
        var shown = Operations.Volumes.Of(made.Part);
        Assert.Equal(finer, shown.Value, 1e-8 * finer);
        Assert.Equal($"solid, {NumberValue.Format(shown.Value)} mm³", made.Summary);
        var inches = new Settings(NumberUnit.Inch);
        Assert.Equal($"solid, {inches.Volume(shown.Value)}", inches.Show(made));
        if (then != "fillet")
        {
            // Moved, or joined to a box well apart, it holds what the shell holds by Pappus (and the box). Kerf's usual measure
            // gave 0.15% less until Kerf 0.10.0-offline.24 (its decisions 5401 to 5405, Swarf's request 60 (a)), and is now
            // right to its own tolerance too.
            var expected = Outside(new Meridian(Leaning), 0.5) + (then == "join" ? 1000 : 0);
            Assert.InRange(Operations.Volumes.Of(made.Part).Value, expected * (1 - 5e-6), expected * (1 + 5e-6));
            Assert.InRange(made.Part.Volume, expected * (1 - 1e-6), expected * (1 + 1e-6));
        }
    }

    [Fact]
    public async Task A_part_placed_into_the_shell_says_the_overlap_measured_finely()
    {
        // A box 100 × 100 × 62 put on the floor of the leaning bowl shelled outside 0.5 mm and pushed up 62 mm (a gap of
        // −62): its face lies in the floor's plane, and the whole shell (7126.2 mm³) is inside it. The overlap is said
        // measured finely, never by Kerf's usual measure, which was off on the shell's offset faces (Placing.Overlap, as Swarf
        // shows every volume: Volumes). Until Kerf 0.12 this test pushed it up 50 mm, as Kerf's Boolean at 62 came out
        // 71.4 mm³ short, warned only that some edges were too small; Kerf 0.12 gives the whole shell, unwarned, and at 50
        // it now warns its own result may have gaps (the next test).
        var (placed, bowl) = await PlacedIntoShell(-62);
        var overlap = Assert.Single(placed.Warnings, w => w.Code == Operations.Placing.Overlaps);
        // The overlap worked here: the placed box's common part with the shell, measured to 1e-10, and Kerf's usual figure.
        var shared = placed.Part.Intersect(bowl).Value;
        var finer = ((Kerf.Topology.Shape)shared).IntegrateVolume(new MassOptions { Tolerance = 1e-10 }).Value;
        static string F(double x) => Math.Round(x, 3).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        TestContext.Current.TestOutputHelper?.WriteLine($"overlap: to 1e-10 {finer}, Kerf's usual {shared.Volume}");
        Assert.InRange(finer, 7126.2, 7126.3); // the whole shell
        // Kerf's usual figure was off on the shell's offset faces until Kerf 0.10.0-offline.24 (its decisions 5401 to 5405,
        // Swarf's request 60 (a)); now the two agree to the three places the message gives, so
        // this test can no longer tell which figure the message took: it holds the usual figure right, and the message's
        // figure the fine one's at those places, and no more.
        Assert.InRange(shared.Volume, finer * (1 - 1e-6), finer * (1 + 1e-6));
        Assert.Contains($"overlaps the part it is placed against by {F(finer)} mm³", overlap.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_part_placed_where_Kerfs_Boolean_leaves_gaps_is_said_as_an_overlap_not_known()
    {
        // Pushed up 50 mm, the box takes in most of the shell. Kerf 0.12's Boolean that finds what they share finds 2 gaps
        // in its first result's faces where its inputs had none, makes it again four ways, closes none, and keeps the first
        // (boolean.made-again-closed, its value exact 0, gaps-left 2; Kerf 0.11 gave the same figure, 5781.83 mm³, without
        // a word). A result Kerf doesn't vouch for is in doubt (Checks.Doubts), so the overlap is said as not known, with
        // Kerf's warning, never as a figure. (Until Kerf 0.12 this test held the box pushed up 62 mm, where Kerf's Boolean
        // came out 71.4 mm³ short, warned only boolean.too-small-edge: right now, the test before.)
        var (placed, _) = await PlacedIntoShell(-50);
        var overlap = Assert.Single(placed.Warnings, w => w.Code == Operations.Placing.Overlaps);
        Assert.StartsWith("Whether the placed part goes into the part it is placed against isn't known", overlap.Message, StringComparison.Ordinal);
        Assert.Contains(placed.Warnings, w => w.Code == "boolean.made-again-closed");
        Assert.DoesNotContain("mm³", overlap.Message, StringComparison.Ordinal);
    }

    // The leaning bowl shelled outside 0.5 mm, and a box 100 × 100 × 62 put on its floor and pushed up by the gap's negative.
    private static async Task<(PartValue Placed, Part Shell)> PlacedIntoShell(double gap)
    {
        var sketch = Bowl(Leaning);
        var turned = Node("op.revolve", ("sketch", Up));
        var shell = Node("op.shell", ("openings", Select("select.faces", Ref(turned), ".GroupBy(Axis.Y).Last()")), ("thickness", Mm(0.5)), ("side", Choice("outside")));
        var box = Box(100, 100, 62);
        var place = Node(Operations.BuiltIn.PlaceAgainst, ("face", Select("select.faces", Ref(box), ".GroupBy(Axis.Z).Last()")),
                         ("against", Select("select.faces", Ref(shell), ".Where(GeomType.Plane).GroupBy(Axis.Y).First()")), ("gap", Mm(gap)));
        var results = await new Evaluator().Evaluate(await Filled(Linked(sketch, turned, shell, box, place)), Token);
        var placed = Assert.IsType<PartValue>(results[place.Id]);
        Say(placed);
        return (placed, ((PartValue)results[shell.Id]).Part);
    }

    [Fact]
    public async Task A_solid_not_yet_measured_is_shown_working_asked_for_and_shown_once_it_lands()
    {
        // Made outside the evaluator, the leaning bowl shelled outside 0.5 mm hasn't had its volume measured finely: what the
        // app reads (a summary, the inspector, the graph) says it is working, never Kerf's usual figure, and asks for the
        // measure without waiting for it; the figure lands by itself.
        var shell = KerfBowlShell(0.5);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal($"solid, {Operations.Volumes.Working}", new PartValue(shell).Summary);
        Assert.True(clock.ElapsedMilliseconds < 500 * Machine.Slower, $"reading it took {clock.ElapsedMilliseconds} ms: it waited for the measure");
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (Operations.Volumes.Shown(shell) is null && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50, Token);
        }

        var figure = Assert.NotNull(Operations.Volumes.Shown(shell));
        Assert.True(figure.Value > 7126 && figure.Value < 7126.5, $"{figure.Value}");
        Assert.Equal($"solid, {NumberValue.Format(figure.Value)} mm³", new PartValue(shell).Summary);
        Assert.Equal($"solid, {new Settings(NumberUnit.Inch).Volume(figure.Value)}", new Settings(NumberUnit.Inch).Show(new PartValue(shell)));
    }

    [Fact]
    public async Task A_cancelled_warm_stops_waiting_at_once_and_the_measure_is_kept_for_the_next()
    {
        // The leaning bowl shelled inside 2 mm takes some seconds to measure finely. Cancelled a moment in (the evaluator's
        // cancellation, for a node superseded), the warm stops at once, nothing shown yet, never a wrong figure. Kerf's
        // integration of a face doesn't stop when cancelled (Kerf request 61; it ran its full 11 s when this test first
        // cancelled it directly), so the measure runs on to its end on its own task, and is kept for whoever asks next.
        // Kerf 0.11 measures it in a quarter of a second (7.6 s before), so it is made as slow as it was, by a stand-in that
        // doesn't stop when cancelled either.
        var shell = KerfBowlShell(-2);
        Operations.Volumes.StandIns.Add(shell, () =>
        {
            Thread.Sleep(8000);
            return ((Kerf.Topology.Shape)shell).IntegrateVolume(new MassOptions { Tolerance = 1e-10 }).Value;
        });
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.ThrowsAny<OperationCanceledException>(() => Operations.Volumes.Warm(shell, cancel.Token));
        TestContext.Current.TestOutputHelper?.WriteLine($"stopped waiting after {clock.ElapsedMilliseconds} ms");
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(2 * Machine.Slower), $"the warm waited {clock.ElapsedMilliseconds} ms after it was cancelled at 200");

        // Begun, it runs on and is kept; not yet begun, it was dropped, and the app's asking (Shown, below) queues it again:
        // either way the figure comes (bounded: a minute and a half on a loaded machine).
        var deadline = DateTime.UtcNow.AddSeconds(90);
        while (Operations.Volumes.Shown(shell) is null && DateTime.UtcNow < deadline)
        {
            await Task.Delay(100, Token);
        }

        var kept = Assert.NotNull(Operations.Volumes.Shown(shell));
        Assert.True(kept.Confirmed);
        Assert.Equal(((Kerf.Topology.Shape)shell).IntegrateVolume(new MassOptions { Tolerance = 1e-10 }).Value, kept.Value);
    }

    // The leaning bowl turned and shelled by Kerf alone, outside the evaluator: by t outward, or −t inward.
    private static Part KerfBowlShell(double t)
    {
        static Kerf.Geometry.Point3D P(double x, double y) => new(x, y, 0);
        var side = Leaning.Select(p => P(p.R, p.Z)).ToList();
        var outline = new Curve().Add([new Bezier(side), new Polyline(side[^1], P(0, Height), P(0, 0), side[0])]).Value;
        var bowl = Kerf.Modeling.Operations.Revolve(Kerf.Modeling.Operations.FillOutline(outline).Value, Axis3D.YAxis, Angle.FromDegrees(360)).Value;
        var top = bowl.Faces().Where(f => f.GeometryKind == GeometryKind.Plane).MaxBy(f => f.Center().Y)!;
        return Kerf.Modeling.Operations.Offset(bowl, t, new Kerf.Modeling.ModelOffsetOptions { Openings = [top] }).Value;
    }

    [Fact]
    public async Task A_solid_with_no_offset_face_shows_Kerfs_usual_volume_to_the_bit()
    {
        // A box, its upright edges filleted, and shelled inside: its faces are planes and cylinders, measured in closed
        // form, so the figure shown is Kerf's usual one, bit for bit, and no finer measure is made. (Until 24 December 2026 every edge
        // was rounded: a shell Kerf leaves closed over, which is refused now, below.)
        var box = Box(40, 30, 20);
        var round = Node("op.fillet", ("edges", Select("select.edges", Ref(box), ".ParallelTo(Axis.Z)")), ("radius", Mm(3)));
        var shell = Node("op.shell", ("openings", Select("select.faces", Ref(round), ".GroupBy(Axis.Z).Last()")), ("thickness", Mm(2)), ("side", Choice("inside")));
        var results = await new Evaluator().Evaluate(await Filled(Graph.Of(box, round, shell)), Token);
        var made = Assert.IsType<PartValue>(results[shell.Id]);
        Assert.DoesNotContain(made.Part.Faces(), f => f.GeometryKind == GeometryKind.Offset);
        var shown = Operations.Volumes.Of(made.Part);
        Assert.True(shown.Confirmed);
        Assert.Equal(made.Part.Volume, shown.Value);
        Assert.Equal($"solid, {NumberValue.Format(made.Part.Volume)} mm³", made.Summary);
        // Where the finer measure fails, Kerf's usual figure is shown, marked so wherever it is shown.
        Assert.Equal("7 mm³ (unconfirmed)", new Operations.Volumes.Figure(7, false).Said("7 mm³"));
    }

    [Fact]
    public async Task A_bowl_shelled_5_mm_outside_is_built_by_Kerf_0_12()
    {
        // Kerf 0.11 refused it (modeling.offset-failed); Kerf 0.12 builds outward offsets of turned Bézier profiles right
        // (its changes, 5). Checked on 15 December 2026: one valid solid, 5 mm below the floor and about 45.6 mm round at
        // the rim (40 mm, and the wall square to the leaning side), its volume confirmed by the finer measure. This changes a saved model's result: such
        // a shell was an error and is now a solid.
        var (value, _) = await Shelled(Leaning, false, 5, "outside");
        Say(value);
        var made = Assert.IsType<PartValue>(value);
        Assert.True(made.Part.IsValid);
        Assert.Single(made.Part.Solids());
        Assert.True(Operations.Volumes.Of(made.Part).Confirmed);
        Assert.Equal(78713.6, made.Part.Volume, 0);
        var box = made.Part.Shape.Bounds().Value;
        Assert.Equal(-5, box.Minimum.Y, 3);
        Assert.InRange(box.Maximum.X, 45, 46);
        Assert.DoesNotContain(made.Warnings, w => w.Code == "swarf.shell-rim-approximate");
    }

    [Fact]
    public async Task A_bowl_too_thick_to_shell_outside_is_told_to_turn_round_its_hollows_not_to_fit_inside()
    {
        // At 60 mm outside Kerf's offset fails (at 8 mm too until Kerf 0.13.0, and at 5 until 0.12); what to try is an outward wall's, never "fit
        // inside the solid's thinnest part".
        var (value, _) = await Shelled(Leaning, false, 60, "outside");
        Say(value);
        var refused = Assert.IsType<ErrorValue>(value);
        Assert.Equal("The shell couldn't be made with walls 60 mm thick.", refused.Message);
        Assert.StartsWith("Make the walls thinner: outside, they must turn round the solid's hollows and inside corners", refused.Try, StringComparison.Ordinal);
        Assert.DoesNotContain("thinnest part", refused.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_shell_whose_wall_stops_short_of_the_rim_is_an_error_in_the_node_and_in_its_exported_code()
    {
        // At 40 mm outside Kerf (0.12.1 and 0.13.0 alike) stops the wall at the end of the side's own offset, 75.777 out and
        // 17.9 below the rim, and closes it by a tolerance of 18.8 mm: a valid solid, 3.3% short of its volume. Kerf warns;
        // Swarf refuses it (Shells), as does the C# it writes. At 30 mm the wall reaches, within 3e-6 of its volume.
        var nodes = new[] { Bowl(Leaning), Node("op.revolve", ("sketch", Up)) };
        var shell = Node("op.shell", ("openings", Select("select.faces", Ref(nodes[1]), ".GroupBy(Axis.Y).Last()")), ("thickness", Mm(40)), ("side", Choice("outside")));
        var graph = await Filled(Linked([.. nodes, shell]));
        var refused = Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(graph, Token))[shell.Id]);
        Say(refused);
        Assert.Equal(Operations.Shells.Short, refused.Code);
        Assert.Equal("The shell doesn't close: its wall, 40 mm thick, stops up to 17.889 mm short of an open face.", refused.Message);
        Assert.StartsWith("Use thinner walls.", refused.Try, StringComparison.Ordinal);
        Assert.Equal("The shell doesn't close: its wall, 1.5748 in thick, stops up to 0.70427 in short of an open face.", InWords.In(refused.Carrying.Message, NumberUnit.Inch));

        var thrown = Assert.ThrowsAny<Exception>(() => ExportTests.Run(Export.CSharpExport.Export(graph)));
        Assert.Contains(refused.Message, (thrown.InnerException ?? thrown).Message, StringComparison.Ordinal);

        var (reaches, _) = await Shelled(Leaning, false, 30, "outside");
        var expected = Outside(new Meridian(Leaning), 30);
        Assert.InRange(((Kerf.Topology.Shape)Assert.IsType<PartValue>(reaches).Part).IntegrateVolume(new MassOptions { Tolerance = 1e-8 }).Value, expected * (1 - 1e-5), expected * (1 + 1e-5));
    }

    // Circles lofted in turn, (radius, height), and shelled through their top: Kerf's own calls, as the line was measured on them.
    // The volumes are by Pappus on the side's meridian in 20,000 strips, apart from Kerf's offset. How loosely Kerf held the
    // shell doesn't tell the right from the wrong: the vase 3 mm inside is right with a tolerance a quarter of its wall, where a
    // bowl leaning 7° out is wrong with an eighth; where the wall ends does.
    [Theory]
    [InlineData(new double[] { 20, 0, 20, 20, 24, 40 }, -2, 12013.402)] // the tolerance grown to 0.076 mm
    [InlineData(new double[] { 20, 0, 20, 20, 22, 40 }, 30, 450764.737)] // 0.70 mm
    [InlineData(new double[] { 22, 0, 23.5, 7, 16, 18 }, -3, 11560.033)] // 0.75 mm
    [InlineData(new double[] { 22, 0, 23.5, 7, 16, 18 }, -4, null)] // 3.47 mm, 4% short
    [InlineData(new double[] { 15, 0, 20, 20, 35, 40 }, 15, null)]
    public void A_shell_is_refused_by_where_its_wall_ends_not_by_how_loosely_Kerf_holds_it(double[] circles, double thickness, double? volume)
    {
        var made = Kerf.Modeling.Operations.Loft([.. circles.Chunk(2).Select(c => Kerf.Topology.Placement.Translation(0, 0, c[1]) * new Circle(c[0]))]).Value.Part;
        var top = made.Faces().Where(f => f.GeometryKind == GeometryKind.Plane).MaxBy(f => f.Center().Z)!;
        var shelled = Kerf.Modeling.Operations.Offset(made, thickness, new Kerf.Modeling.ModelOffsetOptions { Openings = [top] });
        Assert.Contains(shelled.Diagnostics, d => d.Code.Value == "offset.tolerance-grown");
        var refused = Operations.Shells.StopsShort(shelled, made, [top], thickness);
        TestContext.Current.TestOutputHelper?.WriteLine(refused?.Message ?? "reaches");
        Assert.Equal(volume is null, refused is not null);
        if (volume is { } expected)
        {
            Assert.InRange(((Kerf.Topology.Shape)shelled.Value).IntegrateVolume(new MassOptions { Tolerance = 1e-8 }).Value, expected * (1 - 2e-4), expected * (1 + 2e-4));
        }
    }

    [Theory]
    [InlineData("", 3, 2)] // every edge
    [InlineData("", 5, 4)]
    [InlineData(".GroupBy(Axis.Z).Last()", 3, 1)] // the top's alone
    public async Task A_shell_whose_openings_edges_were_rounded_first_is_refused_as_Kerf_leaves_it_closed_over(string edges, double radius, double wall)
    {
        // Kerf 0.12.1 and 0.13.0 give a valid solid, with no warning and the right volume (of 3 and 2: 6798.47, by hand), whose top is still there: the
        // opening's own face, whole, and one of the inside's, edges 2 mm below, lying on it. In the view, a box with its lid on.
        var box = Box(40, 30, 20);
        var round = Node("op.fillet", ("edges", Select("select.edges", Ref(box), edges)), ("radius", Mm(radius)));
        var shell = Node("op.shell", ("openings", Select("select.faces", Ref(round), ".GroupBy(Axis.Z).Last()")), ("thickness", Mm(wall)), ("side", Choice("inside")));
        var results = await new Evaluator().Evaluate(await Filled(Graph.Of(box, round, shell)), Token);
        var refused = Assert.IsType<ErrorValue>(results[shell.Id]);
        Assert.Equal(Operations.Shells.Short, refused.Code);
        Assert.StartsWith("The shell doesn't open: the solid curves smoothly into an open face", refused.Message, StringComparison.Ordinal);
        Assert.StartsWith("Round those edges after the shell", refused.Try, StringComparison.Ordinal);

        var solid = Assert.IsType<PartValue>(results[round.Id]).Part;
        var top = solid.Faces().Where(f => f.GeometryKind == GeometryKind.Plane).MaxBy(f => f.Center().Z)!;
        var kerfs = Kerf.Modeling.Operations.Offset(solid, -wall, new Kerf.Modeling.ModelOffsetOptions { Openings = [top] }).Value;
        Assert.True(kerfs.IsValid);
        Assert.Equal(2, kerfs.Faces().Count(f => ((Kerf.Topology.Shape)f).DistanceTo(new Point3D(0, 0, 10)) < 1e-6)); // where there should be none
    }

    [Fact]
    public void A_shell_that_reaches_its_openings_but_is_loosely_held_says_so_without_calling_it_wrong()
    {
        var circles = new[] { (20.0, 0.0), (20, 20), (24, 40) }.Select(c => Kerf.Topology.Placement.Translation(0, 0, c.Item2) * new Circle(c.Item1));
        var made = Kerf.Modeling.Operations.Loft([.. circles]).Value.Part;
        var top = made.Faces().Where(f => f.GeometryKind == GeometryKind.Plane).MaxBy(f => f.Center().Z)!;
        var shelled = Kerf.Modeling.Operations.Offset(made, -2, new Kerf.Modeling.ModelOffsetOptions { Openings = [top] });
        var said = Assert.Single(KerfWarnings.Said(shelled.Diagnostics, "op.shell"), w => w.Code == "offset.tolerance-grown");
        Assert.StartsWith("The shell's faces meet only to within 0.0755 mm in places, though its walls reach its flat openings", said.Message, StringComparison.Ordinal);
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
            o?.WriteLine(FormattableString.Invariant($"built: {p.Part.Faces().Count} faces, {p.Part.Edges().Count} edges, {p.Part.Volume:R} mm³, faces {string.Join(" ", p.Part.Faces().Select(f => f.GeometryKind))}"));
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
    private static double Outside(Meridian side, double t) => side.Outside(t);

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

        /// <summary>
        /// The bowl shelled t outside, open at its rim, by Pappus: up the arc of radius t about the foot from straight down to the
        /// side's outward normal there, the side's offset by t outwards, and on along the side's tangent at its end to the rim's
        /// plane (as Kerf extends the offset); then back down the side. The level floor, moved down, and the rim add nothing.
        /// </summary>
        public double Outside(double t)
        {
            var foot = At(0, 0);
            var start = Offset(0, -t).At;
            var to = Math.Atan2(start.Z - foot.Z, start.R - foot.R);
            double arc = 0;
            const int steps = 400;
            for (var k = 0; k < steps; k++)
            {
                // Simpson's rule over each step, exact enough for a polynomial in cos a of degree 3.
                double a0 = -Math.PI / 2 + (to + Math.PI / 2) * k / steps, a1 = -Math.PI / 2 + (to + Math.PI / 2) * (k + 1) / steps;
                double F(double a) => (foot.R + t * Math.Cos(a)) * (foot.R + t * Math.Cos(a)) * t * Math.Cos(a);
                arc += (a1 - a0) / 6 * (F(a0) + 4 * F((a0 + a1) / 2) + F(a1));
            }

            var end = Offset(1, -t).At;
            var tangent = At(1, 1);
            var length = Math.Sqrt(tangent.R * tangent.R + tangent.Z * tangent.Z);
            var (dr, dz) = (tangent.R / length, tangent.Z / length);
            var along = (Height - end.Z) / dz;
            var extension = dz * (Math.Pow(end.R + along * dr, 3) - Math.Pow(end.R, 3)) / (3 * dr);
            return Math.PI * (arc + R2dZ(-t, 0, 1) + extension - R2dZ(0, 0, 1));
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
