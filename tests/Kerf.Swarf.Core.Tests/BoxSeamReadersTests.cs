using Kerf.Geometry;
using Kerf.Measurement;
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
    public void Kerfs_reason_for_an_unknown_box_says_its_lengths_are_in_millimetres()
    {
        var said = Boxed.Fallen(Diagnostic.Warning(new DiagnosticCode("measurement.box-fallback"), "Face 3 is held only by a box 0.5 larger."), coarse: true).Said;
        Assert.EndsWith("Kerf: " + InWords.InMillimetres + "Face 3 is held only by a box 0.5 larger.", InWords.In(said, NumberUnit.Inch), StringComparison.Ordinal);
        Assert.EndsWith("Kerf: Face 3 is held only by a box 0.5 larger.", InWords.Plain(said), StringComparison.Ordinal);
    }

    [Fact]
    public void The_seam_gives_a_damaged_parts_box_as_unknown_and_its_figure_refuses()
    {
        var bowl = Bowl();
        Assert.Equal("measurement.box-unknown", bowl.Shape.Bounds().Error!.Code.Value); // Kerf's own box: unknown (its decision 3036)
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
        Assert.Equal(box.Shape.Bounds().Value, b);
        Assert.Equal(box.Shape.Bounds(optimal: false).Value, Boxes.Loose(box).Box);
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
        // From Kerf 0.11 (its unit ERR) there is no capture for Kerf to raise a warning into: Kerf.Modeling's Bounds() is a
        // result, which for this bowl says the box isn't known itself. The seam reads Kerf's box as a value, and says Kerf's
        // word as its own (Boxed.Fallback), once, on the node.
        var bowl = Bowl();
        var kerfs = bowl.Bounds();
        Assert.True(kerfs.IsFailure || kerfs.Diagnostics.Any(d => d.Code.Value.StartsWith("measurement.box-", StringComparison.Ordinal)), string.Join("; ", kerfs.Diagnostics));

        Assert.False(Boxes.Of(bowl).IsKnown);
        Assert.False(Boxes.Loose(bowl).IsKnown);
        Assert.False(Boxes.ViewTolerances(bowl).Known);

        Assert.Equal(Kerf.Measurement.MeasurementDiagnostics.BoxFallback, Boxes.Of(bowl).Fallback?.Code);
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
        Assert.Equal(Kerf.Measurement.MeasurementDiagnostics.BoxFallback, boxed.Fallback?.Code);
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
        Assert.Equal(loose.Diagonal * 0.1 / 100, view.LinearDeflection!.Value, 12);
        // A box Kerf bounds says nothing.
        Assert.Null(Boxes.Of(new Box(10, 20, 30)).Fallback);
        Assert.Equal("", Boxes.Of(new Box(10, 20, 30)).Said);
    }

    // Kerf's own measured case (its MeasuredBoundsTests): an offset by 1 of a cone, a whole turn from its apex (a thickened
    // cone's tip). Its box can't prove the apex off the face, so the box asked falls back, and from Kerf 0.10.0-offline.24
    // (its decision 5501) is measured from a fine mesh: 1.414 by 1.414 by 0.2915 to within its tolerance, where the
    // enclosure was 2.58 by 2.58 by 2.29.
    private static Shape ApexOnItsEdge() =>
        (Shape)Kerf.Construction.ShapeFactory.FromSurface(
            new OffsetSurface(new RevolutionSurface(new LineCurve3D(new Point3D(0, 0, 0), new Direction3D(1, 0, -1)),
                                                    new Axis3D(new Point3D(0, 0, 0), new Direction3D(0, 0, 1))), 1),
            (new Interval(0, 2 * Math.PI), new Interval(0, 0.4123)), checkResult: false).Value;

    [Fact]
    public void A_box_Kerf_measured_from_a_mesh_is_a_size_and_its_note_is_carried_by_whatever_reads_it_as_one()
    {
        var face = ApexOnItsEdge();
        var kerfs = Boxes.Kerfs(face, optimal: true);
        Assert.Equal(ShapeBoxKind.Measured, kerfs.Kind);
        var boxed = Boxes.Of(face);
        Assert.True(boxed.IsKnown);
        Assert.True(boxed.IsMeasured);
        Assert.Null(boxed.Fallback);
        Assert.Equal("", boxed.Said);
        Assert.Equal(Kerf.Measurement.MeasurementDiagnostics.BoxMeasured, boxed.Note?.Code);
        Assert.Equal(kerfs.Tolerance, boxed.Tolerance);
        Assert.InRange(boxed.Tolerance, 1e-6, 1e-3);
        Assert.StartsWith(Boxes.MeasuredWords + " ", boxed.Noted, StringComparison.Ordinal);
        Assert.EndsWith(" mm on each side", boxed.Noted, StringComparison.Ordinal);

        // A size, and the face's own to within the tolerance: √2 across, and as tall as the offset reaches.
        double sqrt2 = Math.Sqrt(2), height = ((1 + 0.4123) / Math.Sqrt(2)) - Math.Sqrt(0.5);
        Assert.Equal(kerfs.Box, boxed.Box);
        Assert.InRange(boxed.Box.Size.X, sqrt2, sqrt2 + (2.5 * boxed.Tolerance));
        Assert.InRange(boxed.Box.Size.Z, height, height + (2.5 * boxed.Tolerance));

        // Read as a figure within a surface's taking (Check fit, the print face, an export, Measure), its note is said there,
        // once however often it is read; read only for a fineness to draw at, it isn't.
        var taken = KerfWarnings.Taken(() => (boxed.Box, boxed.Known, boxed.TryGet(out _)));
        Assert.NotEmpty(taken.Warnings);
        Assert.All(taken.Warnings, w => Assert.Same(boxed.Note, w));
        Assert.Equal("measurement.box-measured", Assert.Single(KerfWarnings.Said(taken.Warnings, "measure", "part")).Code);
        Assert.Empty(KerfWarnings.Taken(() => boxed.TryGetQuietly(out _)).Warnings);
        // Nor read only as how far is far enough (a through hole's reach): what is made doesn't depend on how closely.
        Assert.Empty(KerfWarnings.Taken(() => boxed.Holding).Warnings);
        Assert.Empty(KerfWarnings.Taken(() => Holes.ThroughDepth(new Part(face))).Warnings);
        Assert.Empty(KerfWarnings.Taken(() => Boxes.ViewTolerances(face)).Warnings);

        // In Swarf's words, with how closely and that Kerf's mesh is sampled, not proven, on an offset.
        var said = Assert.Single(KerfWarnings.Said([boxed.Note!], "measure", "part"));
        Assert.Equal("measurement.box-measured", said.Code);
        Assert.StartsWith("Kerf couldn't work out a part's box exactly, so it measured it from a fine mesh: its size and where it lies are sure to within ",
                          said.Message, StringComparison.Ordinal);
        Assert.EndsWith(" mm on each side, by points sampled on its faces rather than proven, and that measured box is what the part went by.", said.Message, StringComparison.Ordinal);
        Assert.Equal(boxed.Note!.Message, said.Detail);

        // A size, so the view draws it at Kerf's own fineness for that box, unmarked.
        var (view, known) = Boxes.ViewTolerances(face);
        Assert.True(known);
        Assert.Equal(boxed.Box.Diagonal * 0.1 / 100, view.LinearDeflection!.Value, 15);
        // A hole through it reaches past it, by a box that holds it.
        Assert.True(Holes.ThroughDepth(new Part(face)) > boxed.Box.Diagonal);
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
