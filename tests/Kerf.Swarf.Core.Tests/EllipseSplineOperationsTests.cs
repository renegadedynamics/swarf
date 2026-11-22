using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Sketching;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What the operations that take a sketch do with ellipses and splines (C20, 22 November 2026): each worked by hand, by a
/// theorem that needs no curve to be integrated by Kerf (Pappus for a revolution and a sweep, Steiner for an offset, a
/// prism for a loft), or, where Kerf refuses, said loudly in Swarf's words.
/// </summary>
public sealed class EllipseSplineOperationsTests
{
    private static async Task<Value> Last(params Node[] nodes)
    {
        var results = await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken);
        return results[nodes[^1].Id];
    }

    // An ellipse of radii a = 5 (along X) and b = 3, its centre at (cx, 0), held there.
    private static Node Ellipse(double cx, double a = 5, double b = 3) => SketchNodes.Create(FormattableString.Invariant($"""
        ellipse oval ({cx}, 0) ({cx + a}, 0) {b}
        fix oval
        """));

    [Fact]
    public async Task An_ellipse_revolved_about_the_sketchs_vertical_is_Pappus_volume()
    {
        // Pappus: V = 2π · R · A, R = 30 the centre's distance from the axis, A = π · 5 · 3.
        var part = Assert.IsType<PartValue>(await Last(Ellipse(30), Node("op.revolve", ("sketch", Up))));
        Assert.Equal(2 * Math.PI * 30 * Math.PI * 5 * 3, part.Part.Volume, 3);
    }

    [Fact]
    public async Task A_tapered_extrude_of_an_ellipse_or_a_spline_is_made_right_or_refused_truly()
    {
        // FeatureDepth.Judge tries the taper: either Kerf builds it (then smaller than the straight prism, a leaning-in
        // taper) or it's refused with swarf.taper-not-built, its sides free-form curves. Never a wrong solid quietly.
        var arch = SketchNodes.Create("spline arch (0, 0) (10, 20) (30, 20) (40, 0)\nline floor (40, 0) (0, 0)\ncoincident arch.end floor.start\n" +
                                      "coincident floor.end arch.start\nfix arch");
        foreach (var (sketch, straight) in new[] { (Ellipse(0, 20, 5), Math.PI * 100 * 4), (arch, 420.0 * 4) })
        {
            var value = await Last(sketch, Node("op.extrude", ("profile", Up), ("distance", Mm(4)), ("taper", Deg(5))));
            TestContext.Current.TestOutputHelper?.WriteLine(value is PartValue p ? $"made: {p.Part.Volume}" : $"refused: {((ErrorValue)value).Code}");
            switch (value)
            {
                case PartValue part:
                    Assert.True(part.Part.IsValid);
                    Assert.InRange(part.Part.Volume, straight * 0.5, straight * (1 - 1e-6));
                    if (straight == Math.PI * 100 * 4)
                    {
                        // Its section z up is the ellipse drawn in by d = z·tan 5°: by Steiner, A − P·d + π·d² (d below b²/a =
                        // 1.25 all the way), so V = 4A − P·tan 5°·8 + π·tan² 5°·64/3, P by Ramanujan: 1197.11 mm³.
                        var (a, b, t) = (20.0, 5.0, Math.Tan(5 * Math.PI / 180));
                        var h = Math.Pow((a - b) / (a + b), 2);
                        var perimeter = Math.PI * (a + b) * (1 + 3 * h / (10 + Math.Sqrt(4 - 3 * h)));
                        Assert.Equal(4 * Math.PI * a * b - perimeter * t * 8 + Math.PI * t * t * 64 / 3, part.Part.Volume, 2);
                    }

                    break;
                default:
                    var error = Assert.IsType<ErrorValue>(value);
                    Assert.Equal("swarf.taper-not-built", error.Code);
                    Assert.Contains("free-form curves", error.Message, StringComparison.Ordinal);
                    break;
            }
        }
    }

    [Fact]
    public async Task An_ellipse_offset_outwards_has_Steiners_area_and_inwards_too()
    {
        // Steiner: the area d outside a convex region is A + P·d + π·d², P its perimeter; d inside, A − P·d + π·d² so long as
        // d is less than the least radius of curvature (b²/a = 1.8 here). P by Ramanujan's second formula, good to 1e-9 for
        // so round an ellipse: π (a + b)(1 + 3h / (10 + √(4 − 3h))), h = ((a − b)/(a + b))².
        var (a, b) = (5.0, 3.0);
        var h = Math.Pow((a - b) / (a + b), 2);
        var perimeter = Math.PI * (a + b) * (1 + 3 * h / (10 + Math.Sqrt(4 - 3 * h)));
        var area = Math.PI * a * b;
        var grown = Assert.IsType<SketchValue>(await Last(Ellipse(0), Node("op.offset", ("shape", Up), ("distance", Mm(2)))));
        Assert.Equal(area + perimeter * 2 + Math.PI * 4, grown.Sketch.Area, 2);
        var shrunk = Assert.IsType<SketchValue>(await Last(Ellipse(0), Node("op.offset", ("shape", Up), ("distance", Mm(-1)))));
        Assert.Equal(area - perimeter + Math.PI, shrunk.Sketch.Area, 2);
    }

    [Fact]
    public async Task A_circle_swept_along_an_open_spline_is_its_area_times_the_splines_length()
    {
        // Pappus again, for a sweep: a disc of radius 1 kept square to a smooth path (its curvature far below 1/1 mm) sweeps
        // π · 1² · L, L the path's length, measured here along Kerf's own spline by fine steps.
        var path = SketchNodes.Create("spline path (0, 0) (20, 10) (40, -10) (60, 0)\nfix path");
        var solved = SketchInput.Of(path).Input!.Solve(new Dictionary<string, Value>()).Solved!.Value.Value;
        var spline = Assert.IsType<SketchSpline>(solved.Entity("path"));
        var length = 0.0;
        const int steps = 200_000;
        for (var k = 0; k < steps; k++)
        {
            var (p, q) = (spline.Evaluate(1.0 * k / steps), spline.Evaluate(1.0 * (k + 1) / steps));
            length += Math.Sqrt((q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y));
        }

        var disc = Disc(1);
        var swept = Assert.IsType<PartValue>(await Last(path, disc, Node("op.sweep", ("path", Ref(path)), ("sketch", Ref(disc)))));
        Assert.Equal(Math.PI * length, swept.Part.Volume, 2);
    }

    [Fact]
    public async Task An_ellipse_lofted_ruled_to_itself_ten_millimetres_up_is_its_prism()
    {
        // π · 20 · 5 · 10.
        var oval = Ellipse(0, 20, 5);
        Node At(double height) => Node("sketch.place", ("sketch", Ref(oval)), ("plane", PlaneOf("XY", height)));
        var sections = Node("value.list").WithBlocks(Block.Of("items", [At(0), At(10)]));
        var part = Assert.IsType<PartValue>(await Last(oval, sections, Node("op.loft", ("sections", Up), ("ruled", new Literal(new BooleanValue(true))), ("result", Choice("new")))));
        Assert.Equal(Math.PI * 100 * 10, part.Part.Volume, 3);
    }

    [Fact]
    public async Task Round_corners_rounds_where_a_spline_meets_a_line()
    {
        var arch = SketchNodes.Create("""
            spline arch (0, 0) (10, 20) (30, 20) (40, 0)
            line floor (40, 0) (0, 0)
            coincident arch.end floor.start
            coincident floor.end arch.start
            fix arch
            """);
        var value = await Last(arch, Node("sketch.round-corners", ("sketch", Up), ("radius", Mm(2))));
        // Each corner is the floor and the arch leaving along its first leg, (10, 20), at θ = atan 2 = 63.43° to it. Were the
        // arch straight there, a radius r would take r² (cot(θ/2) − (π − θ)/2) = 4 × 0.6008 = 2.403 mm² from each, 415.19 mm²
        // left of the 420 under it. The arch curves away from its first leg, so the corner isn't quite that: Kerf leaves
        // 414.547, 2.73 mm² taken from each, within a third of a square millimetre of the straight-sided figure.
        var rounded = Assert.IsType<SketchValue>(value);
        Assert.InRange(rounded.Sketch.Area, 414, 415.19);
    }

    [Fact]
    public async Task An_ellipse_sketch_joined_to_a_circle_sketch_is_their_union()
    {
        // The disc of radius 2 about the origin lies inside the ellipse (b = 3), so the join is the ellipse, π · 5 · 3; the
        // ellipse cut from a disc of radius 10 about the origin, π · 100 − π · 15.
        var oval = Ellipse(0);
        var small = Disc(2);
        var joined = Assert.IsType<SketchValue>(await Last(oval, small, Node("op.join", ("target", Ref(oval)), ("tool", Ref(small)))));
        Assert.Equal(Math.PI * 15, joined.Sketch.Area, 4);
        var big = Disc(10);
        var cut = Assert.IsType<SketchValue>(await Last(oval, big, Node("op.cut", ("target", Ref(big)), ("tool", Ref(oval)))));
        Assert.Equal(Math.PI * (100 - 15), cut.Sketch.Area, 4);
    }
}
