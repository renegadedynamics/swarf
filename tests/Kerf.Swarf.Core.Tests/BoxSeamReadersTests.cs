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
        Assert.True(bowl.Shape.Bounds().IsInfinite); // Kerf's own box: the whole space
        Assert.False(Boxes.Of(bowl).IsKnown);
        Assert.False(Boxes.Loose(bowl).IsKnown);
        Assert.Null(Boxes.Of(bowl).Known);
        var refused = Assert.Throws<Refused>(() => Boxes.Of(bowl).Box);
        Assert.Equal(Boxes.Code, refused.Code);
        // Swarf's words, saying what is known, and Kerf's reason after (from Kerf 0.10.0-offline.19).
        Assert.Equal(Boxes.Of(bowl).Said, refused.Said);
        Assert.StartsWith(Boxes.Words + ". Kerf: The box may be larger than the shape", refused.Said, StringComparison.Ordinal);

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
        // Kerf says why from 0.10.0-offline.19 (Swarf's request 66): its words are the detail. It counts the faces (its value
        // "faces") but names none, so there is no place to give; one it named would be where.
        Assert.StartsWith("The box may be larger than the shape", warning.Detail, StringComparison.Ordinal);
        Assert.Contains("a face with an edge it can't read", warning.Detail, StringComparison.Ordinal);
        Assert.Single(Evaluator.Bounded(said).Warnings);
        Assert.Empty(Evaluator.Bounded(new PartValue(new Box(10, 10, 10))).Warnings);
    }

    [Fact]
    public void The_seam_raises_nothing_of_its_own_so_Kerfs_word_is_said_once_on_the_node()
    {
        // Kerf's Bounds() raises measurement.box-fallback into whatever capture is open; a part's box is worked out once and
        // kept, so read that way it would land on whichever node or surface asked first. The seam reads it as a result.
        var bowl = Bowl();
        using (var raised = Kerf.Modeling.Warnings.Capture())
        {
            _ = bowl.Shape.Bounds();
            Assert.Equal("measurement.box-fallback", Assert.Single(raised.Diagnostics).Code.Value);
        }

        using (var raised = Kerf.Modeling.Warnings.Capture())
        {
            Assert.False(Boxes.Of(bowl).IsKnown);
            Assert.False(Boxes.Loose(bowl).IsKnown);
            Assert.False(Boxes.ViewTolerances(bowl).Known);
            Assert.Empty(raised.Diagnostics);
        }

        Assert.Equal(Kerf.Measurement.MeasureOperations.BoxFallback, Boxes.Of(bowl).Fallback?.Code);
    }

    [Fact]
    public void A_tight_box_Kerf_held_only_by_the_loose_one_is_unknown_and_the_loose_one_known()
    {
        // Kerf's own case (its BoxFallbackTests): an offset of a turned line, across the apex, where its normal isn't
        // defined. Kerf's tight box is the loose one, finite and holding the face, but larger than it by an amount nobody
        // knows, and said: no size, so unknown; the loose box was asked for as loose, and is known.
        var surface = new OffsetSurface(new RevolutionSurface(new LineCurve3D(new Point3D(0, 0, 0), new Direction3D(1, 0, -1)),
                                                              new Axis3D(new Point3D(0, 0, 0), new Direction3D(0, 0, 1))), 1);
        var face = (Shape)Kerf.Construction.ShapeFactory.FromSurface(surface, (new Interval(-0.5, 0.5), new Interval(-0.5877, 0.4123)), checkResult: false).Value;
        // Kerf says so itself from 0.10.0-offline.22 (its decision 5051): an enclosure, with its reason.
        var kerfs = Boxes.Kerfs(face, optimal: true);
        Assert.Equal(ShapeBoxKind.Enclosure, kerfs.Kind);
        var tight = kerfs.Enclosure;
        Assert.False(tight.IsInfinite);
        Assert.NotNull(kerfs.Reason);
        var boxed = Boxes.Of(face);
        Assert.False(boxed.IsKnown);
        Assert.Equal(Kerf.Measurement.MeasureOperations.BoxFallback, boxed.Fallback?.Code);
        Assert.Equal(Boxes.Code, Assert.Throws<Refused>(() => boxed.Box).Code);
        Assert.True(Boxes.Loose(face).TryGet(out var loose));
        Assert.Equal(tight, loose);
        Assert.Null(Boxes.Loose(face).Fallback);
        // Said for what it is: a box larger than the part by an amount Kerf doesn't know, with Kerf's reason.
        Assert.Equal(Boxes.CoarseWords, boxed.Words);
        Assert.StartsWith(Boxes.CoarseWords + ". Kerf: ", Assert.Throws<Refused>(() => boxed.Box).Said, StringComparison.Ordinal);
        // An enclosure is had: a hole through it reaches as far as the loose box's diagonal, and the view meshes it a
        // thousandth of that box, not by its edges' extent; but marks it all the same, as its size isn't known.
        Assert.True(Boxes.Enclosure(face).TryGet(out var enclosure));
        Assert.Equal(loose, enclosure);
        Assert.Equal(loose.Diagonal + 1, Holes.ThroughDepth(new Part(face)));
        var (view, known) = Boxes.ViewTolerances(face);
        Assert.False(known);
        Assert.Equal(loose.Diagonal * 0.1 / 100, view.Linear, 12);
        // A box Kerf bounds says nothing.
        Assert.Null(Boxes.Of(new Box(10, 20, 30)).Fallback);
        Assert.Equal("", Boxes.Of(new Box(10, 20, 30)).Said);
    }

    [Fact]
    public void A_hole_through_a_part_Kerf_cant_bound_is_refused_never_3e100_long()
    {
        // Not even an enclosure: the bowl's loose box is the whole space too.
        var refused = Assert.Throws<Refused>(() => Holes.ThroughDepth(Bowl()));
        Assert.Equal(Boxes.Code, refused.Code);
        Assert.False(Boxes.Enclosure(Bowl()).IsKnown);
    }

    [Fact]
    public void Kerfs_box_fallback_on_a_result_is_said_in_Swarfs_words()
    {
        var fallback = Boxes.Of(Bowl()).Fallback;
        Assert.NotNull(fallback);
        var said = Assert.Single(KerfWarnings.Said([fallback], "measure", "part"));
        Assert.Equal("measurement.box-fallback", said.Code);
        Assert.StartsWith("Kerf couldn't bound a face of the part closely", said.Message, StringComparison.Ordinal);
        Assert.Equal(fallback.Message, said.Detail);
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
