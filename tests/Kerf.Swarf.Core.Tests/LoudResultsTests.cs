using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Results that were silent and wrong or empty when an operation was added after a new Box with no changes (F10's
/// review): each is now an error or a warning, with a code, saying what happened and what to do.
/// </summary>
public sealed class LoudResultsTests
{
    private static async Task<Value> Last(params Node[] nodes) =>
        (await new Evaluator().Evaluate(Graph.Of(nodes), TestContext.Current.CancellationToken))[nodes[^1].Id];

    // A Box as a new one is: 10 mm each way, standing on the bed, centred over the origin.
    private static Node NewBox() => Node("part.box");

    [Fact]
    public async Task A_revolve_with_no_volume_is_an_error()
    {
        // A circle on XY turned about Z only turns within its own plane: a solid of volume 0, shown as though it were one.
        var circle = Disc(10);
        var turned = Node("op.revolve", ("sketch", Ref(circle)), ("axis", AxisOf("Z")), ("angle", Deg(360)));
        var error = Assert.IsType<ErrorValue>(await Last(circle, turned));
        Assert.Equal(BuiltIn.NoVolume, error.Code);
        // Said before Kerf is asked, in the inspector's words, with the axes that would work: never a fault that reads
        // like the maker's mistake.
        Assert.Equal("The Axis, Z, is square to the sketch's plane (XY), so turning the sketch about it makes no solid.", error.Message);
        Assert.Equal("Choose another Axis in the inspector: the sketch's vertical, which lies in the sketch's plane, once the sketch is to one side of it.", error.Try);
    }

    [Theory]
    // The rounded-rectangle starter whose corners can't fit (the soak, 21 November 2026): 14 × 5 with a 3 mm radius, or
    // 14 × 10 with 6 mm. What Kerf 0.9.0 reports, by code: a solve that didn't converge, whose places are every
    // constraint still unmet, not the few that can't hold together, so Swarf can't say which values can't both be true.
    // A copy drawn otherwise (the tutorial's) is reported as solved with its tangents on the wrong side instead
    // (sketching.unsatisfied). Asked of Kerf (the soak's report, "Requests for Kerf"): when Kerf says more, this changes.
    [InlineData(14, 5, 3)]
    [InlineData(14, 10, 6)]
    public async Task A_rounded_rectangle_whose_corners_cant_fit_is_the_sketchs_error(double width, double height, double radius)
    {
        var sketch = Sketch(Sketching.Starters.RoundedRectangle(width, height, radius));
        var error = Assert.IsType<ErrorValue>(await Last(sketch));
        Assert.Equal("sketching.not-converged", error.Code);
        Assert.Equal("The sketch couldn't be solved from where it's drawn.", error.Message);
    }

    [Fact]
    public async Task A_mirror_onto_itself_warns()
    {
        // The box is centred over the origin, so YZ mirrors it onto itself: joined, it is the box, and nothing changed.
        var box = NewBox();
        var mirror = Node("op.mirror", ("shape", Ref(box)), ("plane", PlaneOf("YZ")), ("result", Choice("join")), ("target", Ref(box)));
        var result = Assert.IsType<PartValue>(await Last(box, mirror));
        Assert.Equal(1000, result.Part.Volume, 6);
        var warning = Assert.Single(result.Warnings);
        Assert.Equal(BuiltIn.MirrorSame, warning.Code);
        Assert.StartsWith("The mirror is the solid itself: the plane, YZ,", warning.Message, StringComparison.Ordinal);

        // About its side, half a part becomes the whole, and nothing is said.
        var aside = Node("op.mirror", ("shape", Ref(box)), ("plane", PlaneOf("YZ", 5)), ("result", Choice("join")), ("target", Ref(box)));
        var whole = Assert.IsType<PartValue>(await Last(box, aside));
        Assert.Equal(2000, whole.Part.Volume, 6);
        Assert.Empty(whole.Warnings);
    }

    [Fact]
    public async Task A_cut_that_leaves_the_target_in_pieces_says_so()
    {
        // A new Cylinder (10 across, standing on the bed) cut from a new Box: four corners left, apart.
        var box = NewBox();
        var cylinder = Node("part.cylinder");
        var cut = Node("op.cut", ("target", Ref(box)), ("tool", Ref(cylinder)));
        var result = Assert.IsType<PartValue>(await Last(box, cylinder, cut));
        Assert.Equal(4, result.Part.Solids().Count);
        var warning = Assert.Single(result.Warnings);
        Assert.Equal(BuiltIn.CutApart, warning.Code);
        Assert.Equal("Cutting the tool from the target leaves 4 separate solids, where the target was one.", warning.Message);

        // A hole that doesn't divide it says nothing.
        var pin = Node("part.cylinder", ("diameter", Mm(4)));
        var bored = Assert.IsType<PartValue>(await Last(box, pin, Node("op.cut", ("target", Ref(box)), ("tool", Ref(pin)))));
        Assert.Empty(bored.Warnings);
    }

    [Fact]
    public async Task An_intersection_that_leaves_pieces_says_so()
    {
        // A box 30 long, intersected with two blocks at its ends, held as one solid: two pieces, from one.
        var bar = Node("part.box", ("length", Mm(30)));
        var ends = Node("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(20)));
        var gap = Node("part.box", ("length", Mm(10)), ("width", Mm(30)), ("height", Mm(30)));
        var apart = Node("op.cut", ("target", Ref(ends)), ("tool", Ref(gap)));
        var common = Node("op.intersect", ("target", Ref(bar)), ("tool", Ref(apart)));
        var result = Assert.IsType<PartValue>(await Last(bar, ends, gap, apart, common));
        Assert.Equal(2, result.Part.Solids().Count);
        Assert.Equal(BuiltIn.IntersectApart, Assert.Single(result.Warnings).Code);
    }
}
