using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Tests;
using Kerf.Topology;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The box seam (<see cref="Boxes"/>, C32) and Core's readers of it, each with a part Kerf can't bound (the damaged bowl,
/// whose box is the whole space): every one decides what an unknown box means for it, never taking ±1e100 for a figure.
/// </summary>
public sealed class BoxSeamReadersTests
{
    private static Part Bowl() => new(DamagedShapes.UnboundedBowl().Solids().Select(s => (Shape)s));

    [Fact]
    public void The_seam_gives_a_damaged_parts_box_as_unknown_and_its_figure_refuses()
    {
        var bowl = Bowl();
        Assert.True(bowl.Shape.Bounds().IsInfinite); // Kerf's own box: the whole space, unsaid
        Assert.False(Boxes.Of(bowl).IsKnown);
        Assert.False(Boxes.Loose(bowl).IsKnown);
        Assert.Null(Boxes.Of(bowl).Known);
        var refused = Assert.Throws<Refused>(() => Boxes.Of(bowl).Box);
        Assert.Equal(Boxes.Code, refused.Code);
        Assert.Equal(Boxes.Words + ".", refused.Said);

        // A part Kerf bounds is its box, to the bit.
        Part box = new Box(10, 20, 30);
        Assert.True(Boxes.Of(box).TryGet(out var b));
        Assert.Equal(box.Shape.Bounds(), b);
        Assert.Equal(box.Shape.Bounds(optimal: false), Boxes.Loose(box).Box);
    }

    [Fact]
    public void A_nodes_value_holding_a_part_Kerf_cant_bound_says_so_once()
    {
        var said = Evaluator.Bounded(new PartValue(Bowl()));
        var warning = Assert.Single(said.Warnings);
        Assert.Equal(Boxes.Code, warning.Code);
        Assert.Equal(Boxes.Words + ".", warning.Message);
        Assert.Equal(Boxes.TryThis, warning.Try);
        Assert.Single(Evaluator.Bounded(said).Warnings);
        Assert.Empty(Evaluator.Bounded(new PartValue(new Box(10, 10, 10))).Warnings);
    }

    [Fact]
    public void A_hole_through_a_part_Kerf_cant_bound_is_refused_never_3e100_long()
    {
        var refused = Assert.Throws<Refused>(() => Holes.ThroughDepth(Bowl()));
        Assert.Equal(Boxes.Code, refused.Code);
    }

    [Fact]
    public void A_part_Kerf_cant_bound_has_no_handle_at_its_middle()
    {
        Assert.Null(GripsOf.CentreOf(new PartValue(Bowl())));
        Assert.NotNull(GripsOf.CentreOf(new PartValue(new Box(10, 10, 10))));
    }

    [Fact]
    public void A_selections_remembered_box_of_a_part_Kerf_cant_bound_is_none()
    {
        var bowl = Bowl();
        var expect = Expectation.Of(bowl.Faces(), bowl);
        Assert.Equal([0, 0, 0], expect.Shape!.Size); // held as none, never 2e100 across
        Assert.All(expect.Elements!, e => Assert.All(e.Size, x => Assert.True(double.IsFinite(x) && Math.Abs(x) < 1e6)));
    }

    [Fact]
    public void A_part_Kerf_cant_bound_turned_for_printing_is_set_down_by_its_mesh_as_STL_and_refused_as_STEP()
    {
        var bowl = Bowl();
        var target = new ExportTarget(new NodeId("bowl"), "The bowl", bowl, [new ExportBody(null, bowl.Solids().First())])
        {
            Turned = true,
            Turn = (new Vector3D(1, 0, 0), 90),
        };
        var stl = ShapeExport.Write(target, ShapeFormat.Stl, ExportSettings.Coarse, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains(stl.Warnings, w => w.Code == Boxes.Code && w.Message.Contains("by its mesh's lowest point", StringComparison.Ordinal));
        // Binary STL: 80 bytes of header, a count, then 50 bytes a triangle, its three corners after the normal.
        var lowest = Enumerable.Range(0, BitConverter.ToInt32(stl.Data, 80))
                               .SelectMany(t => new[] { 0, 1, 2 }.Select(c => BitConverter.ToSingle(stl.Data, 84 + 50 * t + 12 + 12 * c + 8)))
                               .Min();
        Assert.InRange(lowest, -1e-3f, 1e-3f); // on the bed: never 1e100 below or above it

        var step = Assert.Throws<ShapeExportException>(() => ShapeExport.Write(target, ShapeFormat.Step, ExportSettings.Coarse, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(Boxes.Code, step.Code);
    }
}
