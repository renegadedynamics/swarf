using Kerf.Construction;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;
using static Kerf.Modeling.Operations;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What Kerf 0.13.0 takes away and says nothing of, said by Swarf (<see cref="Losses"/>): a pin in the way of a round, and the piece of a
/// sketch a hole closes round. The graph and its C# warn alike, and nothing right is doubted.
/// </summary>
public sealed class LossesTests
{
    // A box with one upright edge rounded, and a thin pin on top, `x` along from its middle.
    private static Part Pinned(double x, out List<Edge> top)
    {
        var box = new Part(new Box(20, 15, 10));
        var upright = box.Edges().Where(e => Math.Abs(e.PositionAt(0).Z - e.PositionAt(1).Z) > 9).OrderByDescending(e => e.Center().X + e.Center().Y).First();
        var pinned = Fillet(box, [upright], 5).Value.Add(new Part(new Cylinder(0.2, 1)).Moved(Placement.Translation(x, 0, 5.5))).Value;
        top = [.. pinned.Edges().Where(e => e.Radius is not 0.2 && new[] { 0, 0.5, 1 }.All(t => Math.Abs(e.PositionAt(t).Z - 5) < 1e-6))];
        return pinned;
    }

    [Fact]
    public void A_pin_a_round_takes_away_is_counted_and_said()
    {
        var pinned = Pinned(-9, out var top);
        var made = Fillet(pinned, top, 3).Value;
        Assert.Equal(2, Losses.Gone(pinned, top, made).Count); // its side and its end
        Core.Warned.Begin();
        Assert.Same(made, Losses.Cut(pinned, top, (_, _) => made));
        Assert.Equal(Losses.FacesGone, Assert.Single(Core.Warned.Said).Code);
    }

    [Theory]
    [InlineData(0, 3)] // clear of the round
    [InlineData(-9, 0.5)]
    public void A_pin_that_stays_is_not_said(double x, double radius)
    {
        var pinned = Pinned(x, out var top);
        Assert.Empty(Losses.Gone(pinned, top, Fillet(pinned, top, radius).Value));
        Assert.Empty(Losses.Gone(pinned, top, Chamfer(pinned, top, radius).Value));
    }

    [Fact]
    public void A_face_the_round_itself_uses_up_is_not_said()
    {
        // The narrow sides of a 2 mm plate, rounded by nearly half its thickness on both sides.
        var plate = new Part(new Box(20, 15, 2));
        var level = plate.Edges().Where(e => Math.Abs(e.PositionAt(0).Z - e.PositionAt(1).Z) < 1e-9).ToList();
        Assert.Empty(Losses.Gone(plate, level, Fillet(plate, level, 0.99).Value));
    }

    // A plate with a C cut through it, its mouth 6 wide: the disc inside the C is 28 across.
    private static Node[] Plate(double shrunk)
    {
        var (plate, outer, inner, slot) = (Rect(60, 60), Disc(20), Disc(14), Rect(30, 6));
        var ring = Node("op.cut", ("target", Ref(outer)), ("tool", Ref(inner)));
        var mouth = Node("op.move", ("shape", Ref(slot)), ("by", Vector(17, 0, 0)));
        var c = Node("op.cut", ("target", Ref(ring)), ("tool", Ref(mouth)));
        var cut = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(c)));
        return [plate, outer, inner, slot, ring, mouth, c, cut, Node("op.offset", ("shape", Ref(cut)), ("distance", Mm(shrunk)))];
    }

    [Theory]
    [InlineData(-4, true)] // the mouth, 6 wide, is shut by 4 each side, and the disc inside with it
    [InlineData(-1, false)]
    [InlineData(1, false)]
    public async Task A_piece_a_hole_closes_round_is_said_by_the_node_and_its_code(double distance, bool said)
    {
        var value = Assert.IsType<SketchValue>(await BothWays.Last(Plate(distance)));
        Assert.Equal(said ? [Losses.PieceLost] : [], value.Warnings.Select(w => w.Code));
    }

    [Fact]
    public async Task A_plate_with_a_round_and_a_square_hole_shrunk_warns_of_nothing()
    {
        var (plate, hole, square) = (Rect(60, 60), Disc(5), Rect(8, 8));
        var aside = Node("op.move", ("shape", Ref(square)), ("by", Vector(18, 0, 0)));
        var one = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(hole)));
        var both = Node("op.cut", ("target", Ref(one)), ("tool", Ref(aside)));
        var value = await BothWays.Last(plate, hole, square, aside, one, both, Node("op.offset", ("shape", Ref(both)), ("distance", Mm(-2))));
        Assert.Empty(value.Warnings);
    }
}
