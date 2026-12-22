using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.Agreed;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Part of a turn of the round primitives (step 4 of docs/kerf-features.md): each a fraction of the whole, its axis left on
/// Z whatever the angle, standing or centred as the whole one is; and a sphere between two latitudes.
/// </summary>
public sealed class PartTurnTests
{
    // Each primitive, its volume whole, and its radius across.
    public static TheoryData<string, double, double> Round => new()
    {
        { "part.cylinder", Math.PI * 100 * 10, 10 },
        { "part.cone", Math.PI * 100 * 10 / 3, 10 },
        { "part.sphere", 4 * Math.PI * 1000 / 3, 10 },
        { "part.torus", 2 * Math.PI * Math.PI * 8 * 4, 10 },
    };

    private static Node Of(string operation, double? angle, bool centred = false)
    {
        var node = Node(operation, ("diameter", Mm(20)));
        node = operation is "part.cylinder" or "part.cone" ? node.WithArgument("height", Mm(10)) : operation == "part.torus" ? node.WithArgument("tube", Mm(4)) : node;
        node = centred ? node.WithArgument("align", Choice("centre")) : node;
        return angle is { } a ? node.WithArgument("angle", Deg(a)) : node;
    }

    [Theory]
    [MemberData(nameof(Round))]
    public async Task Part_of_one_is_that_fraction_with_its_axis_on_Z(string operation, double whole, double radius)
    {
        foreach (var centred in new[] { false, true })
        {
            var full = PartOf(await Last(Of(operation, null, centred))).Shape.Bounds().Value;
            foreach (var angle in new[] { 90.0, 180, 200, 270, 1, 359 })
            {
                var part = PartOf(await Last(Of(operation, angle, centred)));
                Assert.Equal(whole * angle / 360, part.Volume, 5);
                var box = part.Shape.Bounds().Value;
                // Anticlockwise from +X, and up and down where the whole one is.
                Assert.Equal(radius, box.Maximum.X, 5);
                Assert.Equal(full.Minimum.Z, box.Minimum.Z, 5);
                Assert.Equal(full.Maximum.Z, box.Maximum.Z, 5);
                if (angle == 90)
                {
                    Assert.Equal(radius, box.Maximum.Y, 5);
                    Assert.True(box.Minimum.X > -1e-6 && box.Minimum.Y > -1e-6, $"{box}");
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(Round))]
    public async Task Whole_is_what_it_always_was(string operation, double whole, double radius)
    {
        _ = radius;
        Assert.Equal(whole, PartOf(await Last(Of(operation, 360))).Volume, 6);
        Assert.Equal(CSharpExport.Export(Linked(Of(operation, null))), CSharpExport.Export(Linked(Of(operation, 360))));
        Assert.DoesNotContain("FromDegrees", CSharpExport.Export(Linked(Of(operation, null))), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Round))]
    public async Task No_turn_and_more_than_one_are_refused(string operation, double whole, double radius)
    {
        _ = (whole, radius);
        foreach (var angle in new[] { 0.0, -90, 361 })
        {
            Assert.Equal("swarf.wrong-argument", ErrorOf(await Last(Of(operation, angle))).Code);
        }
    }

    // A ball's volume between two heights, by its slices: π (r² z − z³/3).
    private static double Between(double r, double from, double to)
    {
        double At(double z) => Math.PI * (r * r * z - z * z * z / 3);
        return At(r * Math.Sin(to * Math.PI / 180)) - At(r * Math.Sin(from * Math.PI / 180));
    }

    [Theory]
    [InlineData(0, 90)]
    [InlineData(-90, 0)]
    [InlineData(-30, 45)]
    [InlineData(10, 20)]
    [InlineData(-90, 60)]
    public async Task A_sphere_between_latitudes_stands_by_its_lowest_point_or_keeps_the_balls_middle(double from, double to)
    {
        foreach (var angle in new[] { 360.0, 90 })
        {
            Node Ball(bool centred) => Of("part.sphere", angle, centred).WithArgument("from-latitude", Deg(from)).WithArgument("to-latitude", Deg(to));
            var (standing, centred) = (PartOf(await Last(Ball(false))), PartOf(await Last(Ball(true))));
            Assert.Equal(Between(10, from, to) * angle / 360, standing.Volume, 5);
            Assert.Equal(standing.Volume, centred.Volume, 9);
            Assert.Equal(0, standing.Shape.Bounds().Value.Minimum.Z, 5);
            Assert.Equal(10 * Math.Sin(from * Math.PI / 180), centred.Shape.Bounds().Value.Minimum.Z, 5);
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(45, 10)]
    [InlineData(90, 90)]
    [InlineData(20, 20.000000001)]
    // Near a pole the ball is all but flat: 17 millionths of a millimetre along it, and next to no height.
    [InlineData(89.9999, 90)]
    [InlineData(-90, -89.9999)]
    // Just over a millionth of a millimetre high, and of no volume the graph takes for one: the code refuses it too.
    [InlineData(89.97, 90)]
    public async Task Latitudes_with_nothing_between_them_are_refused(double from, double to)
    {
        var error = ErrorOf(await Last(Of("part.sphere", null).WithArgument("from-latitude", Deg(from)).WithArgument("to-latitude", Deg(to))));
        Assert.Equal("swarf.sphere-latitudes", error.Code);
    }

    [Theory]
    [InlineData(89.92, 90)]
    [InlineData(-90, -89.92)]
    public async Task A_cap_only_just_thick_enough_is_made_right(double from, double to)
    {
        // 0.0000097 mm high on a 20 mm ball: a cap's volume is π h² (3r - h) / 3.
        var h = 10 * (1 - Math.Sin(89.92 * Math.PI / 180));
        var cap = PartOf(await Last(Of("part.sphere", null).WithArgument("from-latitude", Deg(from)).WithArgument("to-latitude", Deg(to))));
        Assert.Equal(1, cap.Volume / (Math.PI * h * h * (30 - h) / 3), 6);
    }

    [Fact]
    public async Task An_angle_worked_out_makes_the_same_part_in_the_code()
    {
        // Not a figure the code can see is whole: written with its angle, and the same part either way.
        foreach (var angle in new[] { 360.0, 120 })
        {
            var turn = Node("value.number", ("kind", Choice("angle")), ("value", Deg(angle))).Named("turn");
            Assert.Equal(Math.PI * 1000 * angle / 360, PartOf(await Last(turn, Of("part.cylinder", null).WithArgument("angle", Ref(turn)))).Volume, 6);
            Assert.Equal(4000 * Math.PI / 3 * angle / 360, PartOf(await Last(turn, Of("part.sphere", null).WithArgument("angle", Ref(turn)))).Volume, 6);
        }
    }
}
