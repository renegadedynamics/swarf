using System.Text.RegularExpressions;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;
using Kerf.Geometry;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Errors and warnings as data (D17 of docs/format-4.md): a code, Swarf's message naming the operation and what it
/// concerns, what to try, where (Kerf's own shapes, numbered as the input solid numbers them), Kerf's words kept only as
/// the detail, and a "not run" naming the node whose failure is its cause. The standing set of hard cases is here, with
/// the failures makers hit most, each as Kerf 0.8.0 gives it.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(4, "Many failures of Kerf's, some with trials of other sizes: 4 s a case, 13 s in all alone and 78 s in a full run (25 December 2026).")]
public sealed class ErrorsAsDataTests
{
    private static async Task<IReadOnlyDictionary<NodeId, Value>> Run(params Node[] nodes) =>
        await new Evaluator().Evaluate(Graph.Of(nodes), TestContext.Current.CancellationToken);

    private static Selector Select(string selector, Node of, string steps) => S.Select(selector, Ref(of), steps);

    /// <summary>What every explained error must be: its code; Swarf's words naming the operation and what's given; Kerf's
    /// words, where there are any, only as the detail.</summary>
    private static ErrorValue Explained(Value value, string code, params string[] names)
    {
        var error = Assert.IsType<ErrorValue>(value);
        Assert.Equal(code, error.Code);
        Assert.NotEqual(Explain.General, error.Message);
        foreach (var name in names)
        {
            Assert.Contains(name, error.Message, StringComparison.Ordinal);
        }

        if (error.Detail is { } detail)
        {
            Assert.DoesNotContain(detail, error.Message, StringComparison.Ordinal);
        }

        Assert.NotNull(error.Try);
        return error;
    }

    // ----- The standing hard cases (D17)

    [Fact]
    public async Task A_fillet_of_half_a_faces_width_is_made_and_one_just_over_names_the_edges_too_large()
    {
        // The top face is 30 mm across: a 15 mm fillet on its long edges uses it all up, which Kerf makes.
        var box = Box(40, 30, 20);
        var top = S.Select("select.edges", Ref(box), ".GroupBy(Axis.Z).Last()", Expected(new Kerf.Modeling.Box(40, 30, 20), "select.edges", ".GroupBy(Axis.Z).Last()"));
        var half = Node("op.fillet", ("edges", top), ("radius", Mm(15)));
        var made = Assert.IsType<PartValue>((await Run(box, half))[half.Id]);
        Assert.True(made.Part.IsValid);
        Assert.Empty(made.Warnings);

        // At 16 mm the two long edges can't take it: Kerf names them, and they are the box's own edges 9 and 11.
        var over = Node("op.fillet", ("edges", Select("select.edges", box, ".GroupBy(Axis.Z).Last()")), ("radius", Mm(16)));
        var error = Explained((await Run(box, over))[over.Id], "modeling.fillet-failed", "fillet", "16 mm", "2 of its 4 edges", "edges 9 and 11");
        Assert.Equal([9, 11], error.Where.Select(p => p.Number!.Value));
        Assert.All(error.Where, p => Assert.Equal(PlaceSource.Named, p.Source));
        Assert.True(error.DetailCountsGiven); // Kerf's "[2] … [3]" count among the edges given, Swarf's in the solid
        Assert.All(error.Where, p => Assert.Equal("edge", p.Kind));
        Assert.All(error.Where, p => Assert.NotNull(p.Shape));
        Assert.Equal("edge 9, a 40 mm line at (0, -15, 10) mm", error.Where[0].Description);
        Assert.Contains("the most that fits is 15", error.Detail, StringComparison.Ordinal);

        // Kerf carries the most that fits as a number (its limit, Kerf 0.10.0), which Swarf says: never read from the words.
        Assert.Contains("a radius under 14.999 mm fits", error.Message, StringComparison.Ordinal);
        Assert.Equal("Make the radius 14.99 mm or less.", error.Try);
    }

    [Fact]
    public void A_shell_of_a_taper_whose_faces_meet_nearly_tangent_is_exact_and_a_failed_shell_still_names_that_cause()
    {
        // Kerf 0.10.0-offline.6's decision 3214: a line meeting an arc of radius 10 whose tangent turns from it by a
        // thousandth of a radian, tapered 5° over 4 mm, has exact sides, a plane and a cone, which Kerf's offset couldn't
        // shell 0.5 mm in (result.invalid), though its earlier lofted sides shelled. From offline.9 (K3f, its decisions 3221
        // to 3223) a taper's shell is its own sides moved by the thickness, so this one builds, holding the volume Kerf
        // worked by hand, 180.59661 mm³ (Kerf's changelog; the kernel's offset with the intersection join gave 180.59408).
        // This changes a saved model's result: such a shell was an error and is now a solid.
        const double theta = 1e-3;
        static Kerf.Geometry.Point3D P(double x, double y) => new(x, y, 0);
        Kerf.Geometry.Point3D On(double a) => P(-10 * Math.Sin(theta) + 10 * Math.Sin(a + theta), 10 * Math.Cos(theta) - 10 * Math.Cos(a + theta));
        var face = global::Kerf.Construction.ShapeFactory.FromWire(global::Kerf.Construction.ShapeFactory.FromEdgesInAnyOrder([
            global::Kerf.Construction.ShapeFactory.Line(P(-10, 0), P(0, 0)).Value, new ThreePointArc(On(0), On(Math.PI / 4), On(Math.PI / 2)).Edge,
            global::Kerf.Construction.ShapeFactory.Line(On(Math.PI / 2), P(-10, On(Math.PI / 2).Y)).Value, global::Kerf.Construction.ShapeFactory.Line(P(-10, On(Math.PI / 2).Y), P(-10, 0)).Value]).Value, planarOnly: true, fix: true).Value;
        var tapered = Kerf.Modeling.Operations.Extrude([face], 4, new Kerf.Modeling.ModelExtrudeOptions { Taper = Angle.FromDegrees(5) });
        Assert.True(tapered.IsSuccess);
        Assert.DoesNotContain(tapered.Diagnostics, d => d.Severity == Kerf.Severity.Warning);
        var top = tapered.Value.Faces().Where(f => f.GeometryKind == Kerf.Modeling.GeometryKind.Plane).MaxBy(f => f.Center().Z)!;
        var shelled = Kerf.Modeling.Operations.Offset(tapered.Value, -0.5, new Kerf.Modeling.ModelOffsetOptions { Openings = [top] });
        TestContext.Current.TestOutputHelper?.WriteLine(shelled.IsSuccess ? $"shelled {shelled.Value.Volume}" : $"{shelled.Error!.Code}: {shelled.Error.Message}");
        Assert.True(shelled.IsSuccess);
        Assert.True(shelled.Value.IsValid);
        Assert.Equal(180.59661, shelled.Value.Volume, 1e-5);

        // Kerf's offset of any other solid can still fail where two faces meet nearly tangent, so a shell that fails is
        // still said without blaming the walls alone: the walls may well fit.
        var inputs = new Operations.Inputs(new Dictionary<string, Value> { ["openings"] = new FacesValue([top], tapered.Value), ["thickness"] = new NumberValue(0.5, Dimension.Length) });
        var said = Explain.Error("op.shell", "Shell", inputs, ErrorValue.From(Diagnostic.Error(new DiagnosticCode("kerf.invalid-result"), "Kerf's words.")));
        Assert.Equal("The shell couldn't be made with walls 0.5 mm thick.", said.Message);
        Assert.EndsWith("Kerf's offset can also fail where two faces meet nearly tangent, at a very slight corner: make such a corner tangent, or clearly a corner.",
                        said.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_offset_Kerf_makes_near_its_distance_says_how_far_it_strays()
    {
        // Kerf 0.10.0-offline.6's decision 10202: an ellipse 20 × 2 drawn in by 0.705 mm, past the 0.2 mm its ends curve
        // about, is offset with short straight lines in place of its curve there, within 0.000691 mm of the distance. Built,
        // with the warning, in Swarf's words, Kerf's the detail.
        var oval = Kerf.Swarf.Core.Sketching.SketchNodes.Create("ellipse e (0, 0) (20, 0) 2\nfix e");
        var offset = Node("op.offset", ("shape", Ref(oval)), ("distance", Mm(-0.705)));
        var made = Assert.IsType<SketchValue>((await Run(oval, offset))[offset.Id]);
        var said = Assert.Single(made.Warnings);
        Assert.Equal("offset.approximated", said.Code);
        // Kerf's furthest sampled, 0.000691 and a little (decision 10202), rounded up.
        Assert.Equal("The offset is approximate: where a curve bends more tightly than the distance, Kerf offset short straight lines in its place, " +
                     "which stray from the true offset as far as 0.000692 mm where Kerf sampled them (they may stray further between the samples).", said.Message);
        Assert.StartsWith("If that is too far for this part", said.Try, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(said.Detail));

        // A taper checked against such an offset says so in a taper's words (Kerf raises it once, on the extrusion).
        var taper = Assert.Single(Explain.Notices("op.extrude", "Extrude", null,
            [Notice.From(Diagnostic.Warning(new DiagnosticCode("offset.approximated"), "Kerf's words.").WithValue("largest", 0.0006912))]));
        Assert.StartsWith("Kerf checked the taper against an offset of the profile's outline that isn't exact", taper.Message, StringComparison.Ordinal);
        // Kerf's 0.0006912, the furthest of the points it sampled, rounded up: never said nearer than Kerf found it.
        Assert.EndsWith("which stray from the true offset as far as 0.000692 mm where Kerf sampled them (they may stray further between the samples).", taper.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("op.loft", "construction.loft-folds", "The loft folds back through itself between its sections, so its solid would be wrong, and it was refused.")]
    [InlineData("op.loft", "construction.no-volume", "The loft encloses no volume, so there is no solid to give.")]
    [InlineData("op.loft", "modeling.not-planar", "The loft's first or last section doesn't lie in one plane, so it can't close that end of the solid with a flat face.")]
    [InlineData("op.sweep", "construction.sweep-folds", "The sweep folds back through itself, so its solid would be wrong, and it was refused: the profile may be too large for the path's bends, or the path may cross itself.")]
    public void A_loft_or_sweep_Kerf_refuses_as_folded_or_unclosed_is_said_so(string operation, string code, string message)
    {
        // Kerf 0.10.0-offline.6 refuses a loft or a sweep that folds back on itself or holds less than nothing (its
        // decisions 10203 and 10207), and a loft whose end section isn't flat (10204), where it gave them: said as that, not
        // as the general "can't be lofted", which blames the sections' edges and holes.
        var said = Explain.Error(operation, null, null, ErrorValue.From(Diagnostic.Error(new DiagnosticCode(code), "Kerf's words.")));
        Assert.Equal(message, said.Message);
        Assert.False(string.IsNullOrWhiteSpace(said.Try));
        Assert.Equal("Kerf's words.", said.Detail);
    }

    [Theory]
    [InlineData("op.thicken", "The face couldn't be thickened by 2 mm: a face comes to a point that Kerf can't offset across and be sure it is right, so it refused it rather than give a solid of the wrong size. Kerf's words below give the point.",
                "Round off or cut off the point first, or make the thick shape as one solid less another (Cut a smaller copy from a larger one).")]
    [InlineData("op.shell", "The shell couldn't be made with walls 2 mm thick: a face comes to a point that Kerf can't offset across and be sure it is right, so it refused it rather than give a solid of the wrong size. Kerf's words below give the point.",
                "Round off or cut off the point first, or make the hollow part as one solid less another (Cut a smaller copy from a larger one).")]
    public void A_point_Kerf_cant_offset_across_is_said_so_not_as_a_thickness_too_large(string operation, string message, string tryThis)
    {
        // Kerf 0.10.0-offline.21 (its decisions 6801 and 6805) refuses an offset or thickening across a point that isn't
        // round enough (an elliptic cone's, a crater's whose profile rises and falls) or across a cone's apex where even its
        // halves fail, with offset.cone-apex, where it gave a solid of the wrong size: said as that, before the general
        // words, which blame the thickness. Kerf.Modeling's thickening gives its own failure first.
        var box = new Box(1, 1, 1);
        var inputs = new Operations.Inputs(new Dictionary<string, Value> { ["thickness"] = new NumberValue(2, Dimension.Length), ["faces"] = new FacesValue([box.Faces()[0]], box) });
        var codes = operation == "op.thicken" ? new[] { "modeling.thicken-failed", "offset.cone-apex" } : ["offset.cone-apex"];
        var said = Explain.Error(operation, null, inputs, ErrorValue.From([.. codes.Select(c => Diagnostic.Error(new DiagnosticCode(c), "Kerf's words."))]));
        Assert.Equal(message, said.Message);
        Assert.Equal(tryThis, said.Try);
        Assert.Equal("Kerf's words.", said.Detail);
    }

    // Kerf 0.10.0-offline.24's new refusals, each said for what it is, before the general words, which blame the size.
    [Theory]
    // An edge with a face on one side only, which a fillet would leave as it was (its decision 5802).
    [InlineData("op.fillet", new[] { "modeling.fillet-failed", "fillet.not-rounded" }, "edges",
                "The fillet can't round its edge (edge 0): it has a face on one side only (the border of a sheet or an open shell), so there is nothing to round between two faces. Kerf refused it, where it once left such an edge sharp without a word.",
                "Leave that edge out of the fillet; to round it, make the shape a solid first (Thicken or Extrude it).")]
    [InlineData("op.chamfer", new[] { "modeling.chamfer-failed", "fillet.not-rounded" }, "edges",
                "The chamfer can't bevel its edge (edge 0): it has a face on one side only (the border of a sheet or an open shell), so there is nothing to bevel between two faces. Kerf refused it, where it once left such an edge sharp without a word.",
                "Leave that edge out of the chamfer; to bevel it, make the shape a solid first (Thicken or Extrude it).")]
    // A shell whose walls, glued together, leave a gap (its decision 6008).
    [InlineData("op.shell", new[] { "offset.shell-open" }, "faces",
                "The shell couldn't be made with walls 2 mm thick: its walls, joined together, leave a gap along 3 edges, so they don't close round a solid, and Kerf refused it. Kerf's words below say near where.",
                "Make the walls thinner, or shell it the other way; where a feature (a fillet, a taper, a small step) meets the opening, shell before adding it.")]
    // A sharp corner Kerf can't carry on straight exactly (its decision 5303).
    [InlineData("op.thicken", new[] { "modeling.thicken-failed", "offset.miter-not-straight" }, "faces",
                "The face couldn't be thickened by 2 mm: face 0 curves across an edge where its sharp corner must carry on straight, and Kerf can't build that exactly, so it refused it rather than build it approximately.",
                "Thicken it the other way (Out or In for the Direction), or thicken before the cut that made that slanted edge; or make the wall another way, as a Shell of the solid or one solid less another (Cut a smaller copy from a larger one), where that corner comes out rounded or stepped, not sharp.")]
    public void Kerfs_new_refusals_are_said_for_what_they_are(string operation, string[] codes, string picked, string message, string tryThis)
    {
        var box = new Box(1, 1, 1);
        var inputs = new Operations.Inputs(new Dictionary<string, Value>
        {
            ["thickness"] = new NumberValue(2, Dimension.Length),
            ["radius"] = new NumberValue(2, Dimension.Length),
            ["length"] = new NumberValue(2, Dimension.Length),
            [picked] = picked == "edges" ? new EdgesValue([box.Edges()[0]], box) : new FacesValue([box.Faces()[0]], box),
        });
        var said = Explain.Error(operation, null, inputs, ErrorValue.From([.. codes.Select(c =>
        {
            var d = Diagnostic.Error(new DiagnosticCode(c), "Kerf's words.");
            d = c == "offset.shell-open" ? d.WithValue("edges", 3) : d;
            return c is "fillet.not-rounded" ? d.WithShapes([(Kerf.Topology.Shape)box.Edges()[0]])
                : c is "offset.miter-not-straight" ? d.WithShapes([(Kerf.Topology.Shape)box.Faces()[0]]) : d;
        })]));
        Assert.Equal(message, said.Message);
        Assert.Equal(tryThis, said.Try);
        Assert.Equal("Kerf's words.", said.Detail);
    }

    [Theory]
    // A box Kerf can't measure to a usable size (its decision 5503), and a length past a curve's end (5411), wherever
    // Kerf's own operation meets them.
    [InlineData("modeling.box-not-known", "Kerf couldn't work out the size of a part the pattern reads: it can bound it only by a box larger than it by an amount it doesn't know, so its size and where it lies aren't known.")]
    [InlineData("measurement.length-past-end", "The pattern asked for a point further along a curve than the curve reaches, so Kerf refused it rather than stop short at its end. Kerf's words below give both lengths.")]
    public void Kerfs_new_refusals_of_a_size_are_said_in_Swarfs_words(string code, string message)
    {
        var said = Explain.Error("op.pattern-path", null, null, ErrorValue.From(Diagnostic.Error(new DiagnosticCode(code), "Kerf's words.")));
        Assert.Equal(message, said.Message);
        Assert.False(string.IsNullOrWhiteSpace(said.Try));
        Assert.Equal("Kerf's words.", said.Detail);
    }

    [Fact]
    public void Kerfs_new_warnings_are_said_in_Swarfs_words()
    {
        // A Boolean whose tolerance grew far past its inputs' (Kerf 0.10.0-offline.24, its decision 5605), and a part left
        // out of a mesh file (from 0.10.0-offline.22, its decision 5202).
        var grown = Assert.Single(KerfWarnings.Said([Diagnostic.Warning(new DiagnosticCode("boolean.tolerance-grown"), "Kerf's words.")], "op.cut"));
        Assert.Equal("The cut's solids nearly coincide, so Kerf had to loosen the tolerance its faces meet to, far past theirs: its faces meet, and its volume and area are sure, only to within that. Kerf's words below give the figures.", grown.Message);
        Assert.Equal("Kerf's words.", grown.Detail);
        var unwritten = Assert.Single(KerfWarnings.Said([Diagnostic.Warning(new DiagnosticCode("exchange.part-not-written"), "Kerf's words.")], "export"));
        Assert.StartsWith("Part of the export wasn't written to the file: a mesh file holds only solids' and faces' triangles", unwritten.Message, StringComparison.Ordinal);
        Assert.Equal("Kerf's words.", unwritten.Detail);
    }

    [Fact]
    public void A_sketch_that_cant_be_offset_is_told_what_to_do_by_the_way_it_was_asked_to_go()
    {
        string Try(double distance) => Explain.Error("op.offset", null, new Operations.Inputs(new Dictionary<string, Value> { ["distance"] = new NumberValue(distance, Dimension.Length) }),
            ErrorValue.From(Diagnostic.Error(new DiagnosticCode("modeling.offset-failed"), "Kerf's words."))).Try!;
        Assert.StartsWith("Offset by less: inwards, ", Try(-0.2), StringComparison.Ordinal);
        Assert.DoesNotContain("inwards", Try(0.2), StringComparison.Ordinal);
        Assert.Contains("a slightly different distance", Try(0.2), StringComparison.Ordinal);
    }

    [Fact]
    public void An_approximation_Kerf_refuses_to_keep_past_its_tolerance_is_said_as_refused_with_how_far()
    {
        // Kerf 0.10.0-offline.21 (its decision 5002): an approximation kept past its tolerance where no operation watched for
        // it is an error, where it was an unexpected exception. Said as Kerf's refusal, with its figures where it carries them.
        var off = Explain.Error("op.sweep", null, null, ErrorValue.From(Diagnostic.Error(new DiagnosticCode("geometry.conversion-inexact"), "Kerf's words.")
            .WithValue("largest", 0.0021).WithValue("tolerance", 1e-4)));
        Assert.Equal("Kerf couldn't make the sweep within its tolerance of 0.0001: an approximation it needed was off by up to 0.0021 " +
                     "(by its own measure, which may not be in millimetres), with no exact form to fall back on, so it refused it rather than keep it.", off.Message);
        Assert.StartsWith("Change a size a little", off.Try, StringComparison.Ordinal);
        var unbounded = Explain.Error("op.loft", null, null, ErrorValue.From(Diagnostic.Error(new DiagnosticCode("geometry.conversion-inexact"), "Kerf's words.")));
        Assert.Equal("Kerf couldn't make the loft within the tolerance asked: it couldn't prove how far an approximation it needed strays from the true shape, " +
                     "so it refused it rather than keep it.", unbounded.Message);
    }

    // Every limit message is literally true at a rounding boundary. A limit is said as what fits under a figure cut down
    // from it less a margin (a millionth of it or 0.00001 mm, clear of the band within which Kerf takes a size as the
    // limit and may refuse it), so every size under the figure fits; a bound (or a limit said as "no more than") as a
    // figure rounded up from it, so nothing over the figure fits. Limits on a three-place figure (10, 2.346, 5.08, 0.2 in,
    // 0.0105), a hair either side of one, near what to try's change of rule (0.002), and huge. Explain's words are in
    // millimetres whatever the document's unit, so an inch document's limit (5.08, 0.2 in) is said so too. What to try
    // stays strictly under the figure, by one rule.
    [Theory]
    [InlineData(10.0, "9.999 mm", "10 mm", "9.99 mm")]
    [InlineData(2.346, "2.345 mm", "2.346 mm", "2.34 mm")]
    [InlineData(2.3459999997, "2.345 mm", "2.346 mm", "2.34 mm")]
    [InlineData(2.3460000003, "2.345 mm", "2.347 mm", "2.34 mm")]
    [InlineData(2.3451, "2.345 mm", "2.346 mm", "2.34 mm")]
    [InlineData(5.08, "5.079 mm", "5.08 mm", "5.07 mm")]
    [InlineData(5.0799999997, "5.079 mm", "5.08 mm", "5.07 mm")]
    [InlineData(5.0800000003, "5.079 mm", "5.081 mm", "5.07 mm")]
    [InlineData(0.0105, "0.01049 mm", "0.0105 mm", "0.0095 mm")]
    [InlineData(0.0104999999997, "0.01048 mm", "0.0105 mm", "0.00949 mm")]
    [InlineData(0.0020001, "0.00199 mm", "0.002001 mm", "0.001 mm")]
    [InlineData(0.002, "0.00199 mm", "0.002 mm", "0.001 mm")]
    [InlineData(0.0019999, "0.001989 mm", "0.002 mm", "0.000999 mm")]
    [InlineData(1e6, "999999 mm", "1000000 mm", "999998.99 mm")]
    public void A_limit_is_said_so_that_what_is_under_the_figure_fits_and_a_bound_so_that_nothing_over_it_does(double most, string under, string over, string fits)
    {
        var said = Limits(most, thickness: 2 * most + 1);
        Assert.EndsWith($": a radius under {under} fits.", said.Fillet.Message, StringComparison.Ordinal);
        Assert.Equal($"Make the radius {fits} or less.", said.Fillet.Try);
        Assert.EndsWith($": a length under {under} fits.", said.Chamfer.Message, StringComparison.Ordinal);
        Assert.Equal($"Make the length {fits} or less.", said.Chamfer.Try);
        Assert.EndsWith($"meet, so walls thinner than {under} fit.", said.Shell.Message, StringComparison.Ordinal);
        Assert.Equal($"Make the walls {fits} thick or less.", said.Shell.Try);
        Assert.EndsWith($"so walls thinner than {under} keep its shape.", said.Taper.Message, StringComparison.Ordinal);
        Assert.Equal($"Make the walls {fits} thick or less.", said.Taper.Try);
        Assert.EndsWith($"so a thickness under {under} fits.", said.One.Message, StringComparison.Ordinal);
        Assert.Equal($"Thicken by {fits} or less.", said.One.Try);

        // Nothing over the figure fits: one of several faces' thickening (another face may take less, so no size is said
        // to fit), a shell's walls where Kerf's figure is a bound, a taper's extrusion past its bound.
        Assert.EndsWith($"so it takes no more than {over}.", said.Several.Message, StringComparison.Ordinal);
        Assert.StartsWith($"Thicken by less: that face takes no more than {over}, and another face may take less", said.Several.Try, StringComparison.Ordinal);
        Assert.EndsWith($"meet, so walls of {over} or more can't fit.", said.Bound.Message, StringComparison.Ordinal);
        Assert.Equal($"The taper changes the profile's shape before the extrusion's end: past {over} its sides would meet or turn over.", said.Extruded.Message);

        // Literally true of the numbers themselves, not only of the words: under the limit by its margin at least, over
        // it, and what to try strictly under the figure.
        double Figure(string text) => double.Parse(text[..^3], System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(Figure(under) <= most - Math.Max(most * 1e-6, 1e-5) && Figure(over) >= most && Figure(fits) < Figure(under) && Figure(fits) >= 1e-5,
                    $"{under} under {most:R} by its margin, {over} over it, {fits} under {under}");
    }

    // A limit of nought or less (Kerf's, where a face can't move that way at all), or one within the margin (1e-20), has
    // no figure that fits: said without one, never "under 0 mm" or "0 mm or less".
    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(1e-20)]
    [InlineData(5e-6)]
    public void A_limit_of_nought_or_within_its_margin_is_said_with_no_figure(double most)
    {
        var said = Limits(most, thickness: 1);
        var none = most > 0 ? "over 0.00001 mm fits" : "fits";
        Assert.EndsWith($": no radius {none}.", said.Fillet.Message, StringComparison.Ordinal);
        Assert.StartsWith("Round other edges", said.Fillet.Try, StringComparison.Ordinal);
        Assert.EndsWith($": no length {none}.", said.Chamfer.Message, StringComparison.Ordinal);
        Assert.EndsWith($"meet, so no wall {none}.", said.Shell.Message, StringComparison.Ordinal);
        Assert.EndsWith($"so no wall {none}.", said.Taper.Message, StringComparison.Ordinal);
        Assert.EndsWith($"so no thickness {none}.", said.One.Message, StringComparison.Ordinal);
        Assert.Equal("Thicken it the other way, away from the centre it curves about.", said.One.Try);
        if (most > 0)
        {
            // Rounded up, a bound is never nought: 1e-20 is "0.000000000000001", over it.
            Assert.DoesNotContain(" 0 mm", said.Several.Message + said.Bound.Message + said.Extruded.Message, StringComparison.Ordinal);
        }
        else
        {
            Assert.EndsWith("can't be thickened towards the centre it curves about at all.", said.Several.Message, StringComparison.Ordinal);
            Assert.EndsWith("faces 0 and 1 meet.", said.Bound.Message, StringComparison.Ordinal);
            Assert.Equal("The taper changes the profile's shape before the extrusion's end.", said.Extruded.Message);
        }

        foreach (var error in new[] { said.Fillet, said.Chamfer, said.Shell, said.Taper, said.One, said.Several, said.Bound, said.Extruded })
        {
            Assert.DoesNotContain(" 0 mm", error.Message + " " + error.Try, StringComparison.Ordinal);
        }
    }

    // The maker's own figure is said with places enough to differ from Kerf's: 9.9999999 against a limit of 10 read "10
    // mm", the limit itself. And a bound rounded up is said with places enough to stay at or under the size that failed:
    // walls of 2.3455 against a bound of 2.3451 read "walls of 2.346 mm or more can't fit", over the walls that failed.
    [Fact]
    public void The_makers_figure_and_a_bound_beside_it_keep_their_order()
    {
        var one = Limits(10, thickness: 9.9999999).One;
        Assert.Equal("The face couldn't be thickened by 9.9999999 mm: a curved face can't be thickened past the centre it curves about, so a thickness under 9.999 mm fits.", one.Message);
        var near = Limits(2.3451, thickness: 2.3455);
        Assert.EndsWith("walls 2.3455 mm thick: faces 0 and 1 meet, so walls of 2.3451 mm or more can't fit.", near.Bound.Message, StringComparison.Ordinal);
        Assert.Equal("The faces couldn't be thickened by 2.3455 mm: one of them can't be thickened past the centre it curves about, so it takes no more than 2.3451 mm.", near.Several.Message);
        // At the bound exactly, the figure is the bound's own.
        Assert.EndsWith("so walls of 2.3451 mm or more can't fit.", Limits(2.3451, thickness: 2.3451).Bound.Message, StringComparison.Ordinal);
        // Well over it, three places as ever.
        Assert.EndsWith("walls 16 mm thick: faces 0 and 1 meet, so walls of 2.346 mm or more can't fit.", Limits(2.3451, thickness: 16).Bound.Message, StringComparison.Ordinal);
    }

    // The sweep: limits on three-place and four-figure boundaries at every scale, a hair either side of them, and in
    // between; each figure said is checked against the limit itself, not against words (a figure rounded up may sit under
    // it by the last few units of the double, which Checks.Rounded takes as on the figure: 9.996e-5 for
    // 9.996000000000001e-5).
    [Fact]
    public void Every_figure_said_is_on_its_safe_side_across_the_rounding_boundaries()
    {
        static double Figure(Match m) => double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var checkedCount = 0;
        foreach (var scale in new[] { 1e-4, 1e-3, 0.01, 0.1, 1.0, 10.0, 100.0, 1e4, 1e6 })
        {
            foreach (var on in new[] { 1.0, 1.234, 2.346, 5.08, 9.999, 7.5 })
            {
                foreach (var hair in new[] { 0.0, 1e-12, -1e-12, 1e-9, -1e-9, 1e-7, -1e-7, 1e-5, -1e-5, 4e-4, -4e-4 })
                {
                    var most = on * scale * (1 + hair);
                    var said = Limits(most, thickness: most * 1.5);
                    var margin = Math.Max(most * 1e-6, 1e-5);
                    var under = Regex.Match(said.Fillet.Message, @"under ([0-9.]+) mm fits");
                    if (under.Success)
                    {
                        Assert.True(Figure(under) <= (most - margin) * (1 + 1e-14), $"{most:R}: {said.Fillet.Message}");
                        var fits = Regex.Match(said.Fillet.Try ?? "", @"radius ([0-9.]+) mm or less");
                        Assert.True(!fits.Success || Figure(fits) < Figure(under) && Figure(fits) >= 1e-5, $"{most:R}: {said.Fillet.Try}");
                    }
                    else
                    {
                        Assert.True(most <= margin, $"{most:R}: no figure in {said.Fillet.Message}");
                    }

                    var over = Regex.Match(said.Several.Message, @"no more than ([0-9.]+) mm");
                    Assert.True(over.Success && Figure(over) >= most * (1 - 1e-14) && Figure(over) <= most * 1.5, $"{most:R}: {said.Several.Message}");
                    var bound = Regex.Match(said.Bound.Message, @"walls of ([0-9.]+) mm or more");
                    Assert.True(bound.Success && Figure(bound) >= most * (1 - 1e-14) && Figure(bound) <= most * 1.5, $"{most:R}: {said.Bound.Message}");
                    checkedCount++;
                }
            }
        }

        Assert.Equal(9 * 6 * 11, checkedCount);
    }

    // The reviewer's sweep: 20,000 bounds from 1e-7 to 1e5, each beside a size that failed at it, a hair over it (within
    // 1e-12, 1e-9 or 1e-6 of it), well over it, or tiny. In every message the bound said is at or over the bound, at or
    // under the size said, and the size said is the size to four significant figures or better; where no precision of
    // fifteen significant figures can keep that order, the bound's figure is left out and the size itself said ("walls
    // this thick or more"). No size or bound is ever "0 mm".
    [Fact]
    public void A_bound_beside_the_size_that_failed_keeps_its_order_across_a_random_sweep()
    {
        var box = new Kerf.Modeling.Box(40, 30, 20);
        var faces = box.Faces();
        var two = new FacesValue([.. faces.Take(2)], box);
        var shapes = new[] { faces[0].AsShape(), faces[1].AsShape() };
        var random = new Random(30112026);
        static double Number(string text) => double.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
        var (ordered, dropped) = (0, 0);
        for (var n = 0; n < 20000; n++)
        {
            var bound = Math.Pow(10, -7 + 12 * random.NextDouble());
            var size = (n % 6) switch
            {
                0 => bound,
                1 => bound * (1 + random.NextDouble() * 1e-12),
                2 => bound * (1 + random.NextDouble() * 1e-9),
                3 => bound * (1 + random.NextDouble() * 1e-6),
                4 => bound * (1 + random.NextDouble()),
                _ => Math.Max(bound, 1e-7 * (1 + random.NextDouble())),
            };
            var walls = new Dictionary<string, Value> { ["openings"] = new FacesValue(faces, box), ["thickness"] = new NumberValue(size, Dimension.Length) };
            var thicken = new Dictionary<string, Value> { ["faces"] = two, ["thickness"] = new NumberValue(size, Dimension.Length) };
            var shell = Explain.Error("op.shell", null, new Operations.Inputs(walls),
                ErrorValue.From(Diagnostic.Error(new DiagnosticCode("offset.faces-meet"), "Its own words.").WithValue(DiagnosticValue.Bound, bound).WithShapes(shapes)));
            var thick = Explain.Error("op.thicken", null, new Operations.Inputs(thicken),
                ErrorValue.From(Diagnostic.Error(new DiagnosticCode("offset.too-large"), "Its own words.").WithValue(DiagnosticValue.Limit, bound)));
            foreach (var (message, pattern) in new[]
                     {
                         (shell.Message, @"^The shell couldn't be made with walls ([0-9.]+) mm thick: faces 0 and 1 meet, so walls (?:of ([0-9.]+) mm|this thick) or more can't fit\.$"),
                         (thick.Message, @"^The faces couldn't be thickened by ([0-9.]+) mm: one of them can't be thickened past the centre it curves about, so it takes no more than (?:([0-9.]+) mm|this thickness)\.$"),
                     })
            {
                var match = Regex.Match(message, pattern);
                Assert.True(match.Success, $"{bound:R} beside {size:R}: {message}");
                Assert.DoesNotMatch(@"(?<![0-9.])0 mm", message);
                var said = Number(match.Groups[1].Value);
                Assert.True(Math.Abs(said - size) <= size * 5e-4, $"{bound:R} beside {size:R}: {message}");
                if (match.Groups[2].Success)
                {
                    var over = Number(match.Groups[2].Value);
                    Assert.True(over >= bound * (1 - 1e-14) && over <= said, $"{bound:R} beside {size:R}: {message}");
                    ordered++;
                }
                else
                {
                    dropped++;
                }
            }
        }

        // Most keep a figure; the bound itself and a size a hair over it often can't.
        Assert.True(ordered > dropped && dropped > 0, $"{ordered} with the bound's figure, {dropped} without");
    }

    // The reviewer's three: a size 4e-17 over its bound read "walls 0.0118 mm thick … walls of 0.01180001 mm or more", the
    // bound over the size; a tiny size read "0 mm"; and a size equal to its bound read a bound under the true one.
    [Fact]
    public void The_reviewers_three_bounds_keep_their_order()
    {
        var hair = Limits(0.01180001, thickness: 0.011800010000000421).Bound.Message;
        // Both to eight places, where the bound is on its figure (but for the last units of the double) and the size reads it too.
        Assert.EndsWith("walls 0.01180001 mm thick: faces 0 and 1 meet, so walls of 0.01180001 mm or more can't fit.", hair, StringComparison.Ordinal);
        var tiny = Limits(3e-7, thickness: 3.229e-7).Bound.Message;
        Assert.EndsWith("walls 0.0000003229 mm thick: faces 0 and 1 meet, so walls of 0.0000003 mm or more can't fit.", tiny, StringComparison.Ordinal);
        var equal = Limits(312.8849268944114, thickness: 312.8849268944114);
        Assert.EndsWith("walls 312.8849 mm thick: faces 0 and 1 meet, so walls this thick or more can't fit.", equal.Bound.Message, StringComparison.Ordinal);
        Assert.EndsWith("so it takes no more than this thickness.", equal.Several.Message, StringComparison.Ordinal);
        // A size under the four places is never "0 mm", in any message that says it.
        Assert.Contains("walls 0.0000003229 mm thick", Limits(1, thickness: 3.229e-7).Shell.Message, StringComparison.Ordinal);
    }

    private sealed record Said(ErrorValue Fillet, ErrorValue Chamfer, ErrorValue Shell, ErrorValue Taper, ErrorValue One, ErrorValue Several, ErrorValue Bound, ErrorValue Extruded);

    // Each message kind for one of Kerf's figures, the node given the thickness it failed at.
    private static Said Limits(double most, double thickness)
    {
        var box = new Kerf.Modeling.Box(40, 30, 20);
        var faces = box.Faces();
        Diagnostic Kerf(string code, string kind) => Diagnostic.Error(new DiagnosticCode(code), "Its own words.").WithValue(kind, most);
        ErrorValue Of(string operation, Diagnostic kerf, Dictionary<string, Value>? inputs = null) =>
            Explain.Error(operation, null, inputs is null ? null : new Operations.Inputs(inputs), ErrorValue.From(kerf));
        Dictionary<string, Value> Thicken(int count) => new() { ["faces"] = new FacesValue([.. faces.Take(count)], box), ["thickness"] = new NumberValue(thickness, Dimension.Length) };
        Dictionary<string, Value> Walls() => new() { ["thickness"] = new NumberValue(thickness, Dimension.Length) };
        var named = Diagnostic.Error(new DiagnosticCode("offset.faces-meet"), "Its own words.").WithValue(DiagnosticValue.Bound, most).WithShapes([faces[0].AsShape(), faces[1].AsShape()]);
        return new Said(
            Of("op.fillet", Kerf("fillet.too-large", DiagnosticValue.Limit)),
            Of("op.chamfer", Kerf("fillet.too-large", DiagnosticValue.Limit)),
            Of("op.shell", Kerf("offset.faces-meet", DiagnosticValue.Limit), Walls()),
            Of("op.shell", Kerf("modeling.taper-changes-shape", DiagnosticValue.Limit), Walls()),
            Of("op.thicken", Kerf("offset.too-large", DiagnosticValue.Limit), Thicken(1)),
            Of("op.thicken", Kerf("offset.too-large", DiagnosticValue.Limit), Thicken(2)),
            Explain.Error("op.shell", null, new Operations.Inputs(new Dictionary<string, Value> { ["openings"] = new FacesValue(faces, box), ["thickness"] = new NumberValue(thickness, Dimension.Length) }), ErrorValue.From(named)),
            Of("op.extrude", Kerf("modeling.taper-changes-shape", DiagnosticValue.Bound)));
    }

    [Fact]
    public void Kerfs_numbers_are_said_by_name_not_read_from_its_words()
    {
        // Kerf's words say other numbers on purpose: the message's come from the values alone.
        var box = new Kerf.Modeling.Box(40, 30, 20);
        var faces = box.Faces();
        var inputs = new Operations.Inputs(new Dictionary<string, Value> { ["openings"] = new FacesValue(faces, box), ["thickness"] = new NumberValue(16, Dimension.Length) });
        ErrorValue Shell(Diagnostic kerf) => Explain.Error("op.shell", "Shell", inputs, ErrorValue.From(kerf.WithShapes([faces[0].AsShape(), faces[1].AsShape()])));

        var bound = Shell(Diagnostic.Error(new DiagnosticCode("offset.faces-meet"), "They meet at 99.").WithValue(DiagnosticValue.Bound, 15));
        Assert.Equal("offset.faces-meet", bound.Code);
        Assert.Equal("The shell couldn't be made with walls 16 mm thick: faces 0 and 1 meet, so walls of 15 mm or more can't fit.", bound.Message);
        // Walls a little under where the faces meet fail too, so what to try steps clear of it.
        Assert.StartsWith("Make the walls 14.9 mm thick or less, clear of where those faces meet", bound.Try, StringComparison.Ordinal);

        // A limit is what fits: a thousandth under it builds, so what to try is the hundredth below that.
        var limit = Shell(Diagnostic.Error(new DiagnosticCode("offset.faces-meet"), "They meet at 99.").WithValue(DiagnosticValue.Limit, 10));
        Assert.EndsWith("so walls thinner than 9.999 mm fit.", limit.Message, StringComparison.Ordinal);
        Assert.Equal("Make the walls 9.99 mm thick or less.", limit.Try);

        // A limit too small for hundredths keeps its figures, and what to try is never zero; a limit is never said above itself.
        ErrorValue Fillet(double most) => Explain.Error("op.fillet", "Fillet", null,
            ErrorValue.From(Diagnostic.Error(new DiagnosticCode("fillet.too-large"), "The most that fits is 99.").WithValue(DiagnosticValue.Limit, most)));
        Assert.Equal("Make the radius 0.0095 mm or less.", Fillet(0.0105).Try);
        Assert.EndsWith("a radius under 0.01049 mm fits.", Fillet(0.0105).Message, StringComparison.Ordinal);
        Assert.EndsWith("a radius under 4.995 mm fits.", Fillet(4.9955).Message, StringComparison.Ordinal);
        Assert.Equal("Make the radius 4.99 mm or less.", Fillet(4.9955).Try);

        // A face's offset left out: the result came back wrong, and the face is named.
        var left = Shell(Diagnostic.Error(new DiagnosticCode("offset.face-left-out"), "It keeps material 4.5 from a face."));
        Assert.Equal("The shell with walls 16 mm thick came out wrong: the offset of faces 0 and 1 was left out of it, so it was refused.", left.Message);
        Assert.DoesNotContain("4.5", left.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_result_Kerf_could_not_check_for_a_face_left_out_warns_in_Swarfs_words()
    {
        var notice = Notice.From(Diagnostic.Warning(new DiagnosticCode("offset.unverified"), "Too thin to check."));
        var said = Assert.Single(Explain.Notices("op.shell", "Shell", null, [notice]));
        Assert.Equal("The shell couldn't be checked for a face left out: the thickness is too small beside how closely the faces are made.", said.Message);
        Assert.Equal("Too thin to check.", said.Detail);
    }

    [Fact]
    public async Task Three_fillets_at_a_corner_the_third_fails_naming_its_edge()
    {
        // Each of the three edges at the box's top right corner rounded in its own node, largest first: the third, where
        // the first two's surfaces meet, is the one Kerf can't make. Kerf names no edge, so the edge given is the place.
        var box = Box(40, 30, 20);
        var first = Node("op.fillet", ("edges", Select("select.edges", box, ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()")), ("radius", Mm(8)));
        var second = Node("op.fillet", ("edges", Select("select.edges", first, ".Where(GeomType.Line).ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()")), ("radius", Mm(6)));
        var third = Node("op.fillet", ("edges", Select("select.edges", second, ".Where(GeomType.Line).ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()")), ("radius", Mm(4)));
        var results = await Run(box, first, second, third);
        Assert.True(Assert.IsType<PartValue>(results[second.Id]).Part.IsValid);
        var error = Explained(results[third.Id], "modeling.fillet-failed", "fillet", "4 mm", "the edge it was given (edge ", "Kerf didn't say which failed");
        var edge = Assert.Single(error.Where);
        Assert.Equal("edge", edge.Kind);
        Assert.NotNull(edge.Number);

        // Given, not named: the view mustn't draw it as the edge that failed, and the words say so.
        Assert.Equal(PlaceSource.Given, edge.Source);
        Assert.DoesNotContain("too large", error.Message, StringComparison.Ordinal);
        Assert.NotNull(error.Detail);
        Assert.Equal(third.Id, error.Cause);
    }

    [Fact]
    public async Task A_shell_of_a_filleted_body_thicker_than_its_fillets_fails_saying_so()
    {
        var box = Box(40, 30, 20);
        var rounded = Node("op.fillet", ("edges", Select("select.edges", box, "")), ("radius", Mm(3)));
        Node Shell(double thickness) => Node("op.shell", ("openings", Select("select.faces", rounded, ".GroupBy(Axis.Z).Last()")),
                                             ("thickness", Mm(thickness)), ("side", Choice("inside")));

        // Walls thinner than the fillets Kerf makes, but leaves closed over, as the top's own edges are rounded: refused by where the wall ends.
        var thin = Shell(2);
        Assert.Equal(Operations.Shells.Short, Assert.IsType<ErrorValue>((await Run(box, rounded, thin))[thin.Id]).Code);

        // Thicker, the rounded corners' inner walls pass their centres: Kerf finds the solid wrong, and from 0.13.0 says it as a
        // failed offset, as it is, where it said an invalid result.
        var thick = Shell(4);
        var error = Explained((await Run(box, rounded, thick))[thick.Id], "modeling.offset-failed");
        Assert.Equal("The shell couldn't be made with walls 4 mm thick.", error.Message);
        Assert.Contains("If the solid is filleted or curved, shell it before filleting", error.Try, StringComparison.Ordinal);
        Assert.Empty(error.Where); // Kerf names no face for it (kerf-requests.md, 14.4), and Swarf invents none
        Assert.Contains("The offset failed.", error.Detail, StringComparison.Ordinal); // Kerf's own words, whatever they say of why
    }

    [Fact]
    public async Task A_pattern_of_a_hundred_is_made_whole()
    {
        var pin = Node("part.cylinder", ("diameter", Mm(2)), ("height", Mm(5)), ("align", Choice("centre")));
        // 700 long, from -350 to 350, so all hundred, from 0 to 297, are on it: on a plate 400 long the last 33 cut
        // nothing, which since the soak (21 November 2026) is said.
        var plate = Box(700, 10, 2);
        var copies = Node("op.pattern-line", ("shape", Ref(pin)), Dir(3, 0, 0), Spacing(3, 0, 0), ("count", Plain(100)));
        var holes = Node("op.pattern-line", ("shape", Ref(pin)), Dir(3, 0, 0), Spacing(3, 0, 0), ("count", Plain(100)), ("result", Choice("cut")), ("target", Ref(plate)));
        var results = await Run(pin, plate, copies, holes);
        var made = Assert.IsType<PartValue>(results[copies.Id]);
        Assert.Equal(100, made.Part.Solids().Count);
        Assert.Equal(100 * Math.PI * 5, made.Part.Volume, 4);
        Assert.Empty(made.Warnings);
        var cut = Assert.IsType<PartValue>(results[holes.Id]);
        Assert.True(cut.Part.IsValid);
        Assert.Empty(cut.Warnings);
    }

    // ----- The failures makers hit, as Kerf 0.8.0 gives them

    [Fact]
    public async Task A_chamfer_too_large_names_every_edge_Kerf_names()
    {
        var box = Box(40, 30, 20);
        var chamfer = Node("op.chamfer", ("edges", Select("select.edges", box, "")), ("length", Mm(20)));
        var error = Explained((await Run(box, chamfer))[chamfer.Id], "modeling.chamfer-failed", "chamfer", "20 mm", "all 12 of its edges");
        Assert.Equal(Enumerable.Range(0, 12), error.Where.Select(p => p.Number!.Value));
        Assert.Contains("too large", error.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_shell_thicker_than_the_wall_says_the_thickness()
    {
        var box = Box(40, 30, 20);
        var shell = Node("op.shell", ("openings", Select("select.faces", box, ".GroupBy(Axis.Z).Last()")), ("thickness", Mm(16)), ("side", Choice("inside")));
        // Kerf 0.10.0 finds the two long sides, 30 apart, meet at 15 (offset.faces-meet, its bound), where it said only
        // that the volume was 24000 from 24000 (result.invalid, now the error after it).
        var error = Explained((await Run(box, shell))[shell.Id], "offset.faces-meet", "The shell couldn't be made with walls 16 mm thick",
                              "meet, so walls of 15 mm or more can't fit");
        Assert.Equal(2, error.Where.Count(p => p.Kind == "face" && p.Source == PlaceSource.Named));

        // Followed, what to try builds; and just under the bound, the message says the faces come too close, not that
        // they are past it.
        Assert.StartsWith("Make the walls 14.9 mm thick", error.Try, StringComparison.Ordinal);
        Node Shell(double t) => Node("op.shell", ("openings", Select("select.faces", box, ".GroupBy(Axis.Z).Last()")), ("thickness", Mm(t)), ("side", Choice("inside")));
        var advised = Shell(14.9);
        Assert.IsType<PartValue>((await Run(box, advised))[advised.Id]);
        var close = Shell(14.99);
        var near = Explained((await Run(box, close))[close.Id], "offset.faces-meet", "would come too close to make, 0.02 mm apart");
        Assert.DoesNotContain("or more can't fit", near.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_thickening_past_a_curved_faces_centre_says_a_number_only_for_the_face_alone_and_it_builds()
    {
        // One round face of radius 10, thickened in by 12: Kerf's limit is the face's radius, and what to try builds.
        var big = Node("part.cylinder", ("diameter", Mm(20)), ("height", Mm(10)));
        Node In(Node of, double by) => Node("op.thicken", ("faces", Select("select.faces", of, ".Where(GeomType.Cylinder)")), ("thickness", Mm(by)), ("direction", Choice("in")));
        var one = In(big, 12);
        var error = Assert.IsType<ErrorValue>((await Run(big, one))[one.Id]);
        Assert.Contains("so a thickness under 9.999 mm fits", error.Message, StringComparison.Ordinal);
        Assert.Equal("Thicken by 9.99 mm or less.", error.Try);
        var advised = In(big, 9.99);
        Assert.IsType<PartValue>((await Run(big, advised))[advised.Id]);

        // A hair under the limit, within Kerf's band: refused, and said with the maker's own figure and one under it that
        // builds (to "under 10 mm fits" it read "couldn't be thickened by 10 mm", and 9.9999999 is under 10 and doesn't fit).
        var hair = In(big, 9.9999999);
        var refused = Assert.IsType<ErrorValue>((await Run(big, hair))[hair.Id]);
        Assert.Equal("The face couldn't be thickened by 9.9999999 mm: a curved face can't be thickened past the centre it curves about, so a thickness under 9.999 mm fits.", refused.Message);
        foreach (var under in new[] { 9.999, 9.99899 })
        {
            var fits = In(big, under);
            Assert.IsType<PartValue>((await Run(big, fits))[fits.Id]);
        }

        // Two round faces, of radius 10 and 5: the limit Kerf gives is one face's, so it is said as that face's, with no
        // number to type that the other face would refuse.
        var small = Node("part.cylinder", ("diameter", Mm(10)), ("height", Mm(10)));
        var apart = Node("op.move", ("shape", Ref(small)), ("by", Vector(40, 0, 0)));
        var both = Node("op.join", ("target", Ref(big)), ("tool", Ref(apart)));
        var two = In(both, 12);
        var said = Assert.IsType<ErrorValue>((await Run(big, small, apart, both, two))[two.Id]);
        Assert.Contains("so it takes no more than 10 mm", said.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Thicken by 9.99", said.Try ?? "", StringComparison.Ordinal);
        Assert.Contains("another face may take less", said.Try ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Solids_that_dont_touch_are_a_warning_with_a_code_and_what_to_try()
    {
        var box = Box(40, 30, 20);
        var pin = Node("part.cylinder", ("diameter", Mm(2)), ("height", Mm(5)), ("align", Choice("centre")));
        var far = Node("op.move", ("shape", Ref(pin)), ("by", Vector(100, 0, 0)));
        var join = Node("op.join", ("target", Ref(box)), ("tool", Ref(far)));
        var warning = Assert.Single((await Run(box, pin, far, join))[join.Id].Warnings);
        Assert.Equal("swarf.join-apart", warning.Code);
        Assert.Equal("The tool doesn't touch the target: the result is 2 separate solids.", warning.Message);
        Assert.NotNull(warning.Try);
    }

    [Fact]
    public async Task A_draft_Kerf_refuses_names_the_face()
    {
        var box = Box(40, 30, 20);
        var draft = Node("op.draft", ("faces", Select("select.faces", box, ".GroupBy(Axis.Z).Last()")), ("angle", Deg(5)));
        var error = Explained((await Run(box, draft))[draft.Id], "modeling.draft-failed", "draft", "face 5", "5°");
        Assert.Equal("face 5, a flat face of 1200 mm² at (0, 0, 10) mm", Assert.Single(error.Where).Description);
    }

    [Fact]
    public async Task A_selector_Kerf_cant_reduce_names_the_step_and_keeps_Kerfs_words()
    {
        var box = Box(40, 30, 20);
        var select = Node("select.edges", ("select", Select("select.edges", box, ".GroupBy(ShapeKey.Radius).Last()")));
        var error = Explained((await Run(box, select))[select.Id], "swarf.bad-selector", ".GroupBy(ShapeKey.Radius).Last()", "edges");
        // Kerf names the step as a number (modeling.selector-not-applicable's step, Kerf 0.10.0); its words are the detail.
        Assert.Contains("GroupBy(ShapeKey.Radius)", error.Detail, StringComparison.Ordinal);
        Assert.Contains("GeomType.Circle", error.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_selector_that_selects_nothing_says_what_to_try()
    {
        var box = Box(40, 30, 20);
        var select = Node("select.edges", ("select", Select("select.edges", box, ".Where(GeomType.Circle)")));
        var error = Explained((await Run(box, select))[select.Id], "swarf.selects-nothing", "selects nothing");
        Assert.Null(error.Detail);
    }

    [Fact]
    public async Task A_sketch_with_freedom_left_is_a_warning_naming_whats_free()
    {
        var sketch = Sketch("line a (0, 0) (10, 0)\nline b (10, 0) (10, 10)\nline c (10, 10) (0, 0)");
        var warning = Assert.Single((await Run(sketch))[sketch.Id].Warnings);
        Assert.Equal("swarf.sketch-free", warning.Code);
        Assert.StartsWith("Not fully constrained: 12 degrees of freedom left.", warning.Message, StringComparison.Ordinal);
        Assert.Equal(["a", "b", "c"], warning.Where.Select(p => p.Description));
        Assert.NotNull(warning.Try);
    }

    // ----- Causes

    [Fact]
    public async Task Every_not_run_names_the_root_failure_however_far_down()
    {
        var box = Box(40, 30, 20);
        var fillet = Node("op.fillet", ("edges", Select("select.edges", box, "")), ("radius", Mm(20)));
        var moved = Node("op.move", ("shape", Ref(fillet)), ("by", Vector(1, 0, 0)));
        var turned = Node("op.rotate", ("shape", Ref(moved)), ("angle", Deg(90)));
        var results = await Run(box, fillet, moved, turned);
        Assert.Equal(fillet.Id, Assert.IsType<ErrorValue>(results[fillet.Id]).Cause);
        foreach (var after in new[] { moved, turned })
        {
            var notRun = Assert.IsType<ErrorValue>(results[after.Id]);
            Assert.True(notRun.IsNotRun);
            Assert.Equal(fillet.Id, notRun.Cause);
        }
    }

    [Fact]
    public async Task A_failure_deep_in_a_function_calling_itself_names_the_call_the_maker_can_see()
    {
        // Rec calls itself until it's too deep: the failure is inside the body, which isn't the graph's, so the cause is
        // the call in the graph, and the node after it waits on that call.
        var inner = Graphs.Node.Create("fn.rec", 1);
        var function = new Function("fn.rec", "Rec", Schematiq.Collections.SchematiqList.Empty<FunctionInput>(), Schematiq.Collections.SchematiqList.Create(inner));
        var call = Graphs.Node.Create("fn.rec", 1);
        var moved = Node("op.move", ("shape", Ref(call)), ("by", Vector(1, 0, 0)));
        var graph = Graph.Of(call, moved) with { Functions = Schematiq.Collections.SchematiqList.Create(function) };
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        var failed = Assert.IsType<ErrorValue>(results[call.Id]);
        Assert.Equal("swarf.too-deep", failed.Code);
        Assert.Equal(call.Id, failed.Cause);
        Assert.Equal(call.Id, Assert.IsType<ErrorValue>(results[moved.Id]).Cause);
    }

    // ----- Equality

    [Fact]
    public async Task An_error_worked_out_again_is_the_same_value()
    {
        // Kerf's shapes are new objects each time; what the maker sees is the same, so the errors are equal (and a cache
        // keyed by them, Is error's, finds them).
        Node[] Nodes()
        {
            var box = Box(40, 30, 20);
            return [box, Node("op.fillet", ("edges", Select("select.edges", box, "")), ("radius", Mm(20)))];
        }

        var nodes = Nodes();
        var first = (await new Evaluator().Evaluate(Graph.Of(nodes), TestContext.Current.CancellationToken))[nodes[1].Id];
        var again = (await new Evaluator().Evaluate(Graph.Of(nodes), TestContext.Current.CancellationToken))[nodes[1].Id];
        Assert.NotSame(first, again);
        Assert.Equal(first, again);
        Assert.Equal(first.GetHashCode(), again.GetHashCode());
        Assert.NotEqual(first, ((ErrorValue)first) with { Try = "something else" });
    }

    // ----- Places

    [Fact]
    public void A_place_in_an_operation_with_two_shapes_says_whose_it_is()
    {
        var target = new Kerf.Modeling.Box(10, 10, 10);
        var tool = new Kerf.Modeling.Box(5, 5, 20);
        var edge = tool.Edges()[7].AsShape();
        var kerf = ErrorValue.From(Diagnostic.Error(new DiagnosticCode("boolean.failed"), "Kerf's words.").WithShapes([edge]));
        var inputs = new Operations.Inputs(new Dictionary<string, Value> { ["target"] = new PartValue(target), ["tool"] = new PartValue(tool) });
        var said = Explain.Error("op.join", "Join", inputs, kerf);
        var place = Assert.Single(said.Where);
        Assert.Equal(7, place.Number);
        Assert.Equal("tool", place.Input);
        Assert.Equal("the tool's edge 7, a 5 mm line at (2.5, 0, -10) mm", place.Description);
    }

    [Fact]
    public void Kerf_saying_nothing_is_no_detail_not_an_empty_one()
    {
        Assert.Null(ErrorValue.From(Diagnostic.Error(new DiagnosticCode("engine.failure"), " ")).Detail);
    }

    // ----- Kerf's warnings

    [Fact]
    public void Kerfs_raised_warnings_are_kept_once_each_with_a_count_and_not_twice_when_the_result_has_them()
    {
        var result = new BooleanValue(true) { Warnings = [Notice.From(Diagnostic.Warning(new DiagnosticCode("fillet.creased"), "A crease."))] };
        static Diagnostic Raised(string code, string words) => Diagnostic.Warning(new DiagnosticCode(code), words);
        var kept = KerfWarnings.With(result,
            [Raised("fillet.creased", "A crease."), Raised("construction.frame", "The frame changed."), Raised("construction.frame", "The frame changed."),
             Raised("modeling.not-cleaned", "Another.")]);
        // Each keeps Kerf's code (Kerf 0.10.0's WarningScope.Diagnostics), so Explain says it in Swarf's words.
        Assert.Equal(["fillet.creased", "construction.frame", "modeling.not-cleaned"], kept.Warnings.Select(w => w.Code));
        Assert.Equal([1, 2, 1], kept.Warnings.Select(w => w.Count));
        Assert.Equal(["A crease.", "The frame changed.", "Another."], kept.Warnings.Select(w => w.Detail));
        var said = Explain.Notices("op.fillet", "Fillet", null, kept.Warnings);
        Assert.StartsWith("The fillet is kept as it was made, not tidied", said[2].Message, StringComparison.Ordinal);
        Assert.Equal("Kerf warns about this fillet.", said[1].Message);
    }

    [Fact]
    public void Kerfs_warnings_before_a_failure_are_kept_on_the_error()
    {
        var failed = Kerf.Result<Kerf.Modeling.Part>.Failure(
        [
            Diagnostic.Warning(new DiagnosticCode("offset.join-changed"), "Joins were mitred."),
            Diagnostic.Error(new DiagnosticCode("modeling.offset-failed"), "It failed."),
        ]);
        var error = ErrorValue.From(failed);
        Assert.Equal("modeling.offset-failed", error.Code);
        Assert.Equal("offset.join-changed", Assert.Single(error.Warnings).Code);
    }

    // ----- Kerf's words are never the message

    [Fact]
    public async Task Kerfs_words_reach_the_maker_only_as_the_detail()
    {
        // Every failure above, and a few more, at once: wherever an error or warning has Kerf's words as its detail, the
        // message is Swarf's and doesn't contain them; and an error with one of Kerf's codes always keeps Kerf's words.
        var box = Box(40, 30, 20);
        var ball = Node("part.sphere", ("diameter", Mm(10)));
        var nodes = new[]
        {
            box, ball,
            Node("op.fillet", ("edges", Select("select.edges", box, "")), ("radius", Mm(20))),
            Node("op.chamfer", ("edges", Select("select.edges", box, "")), ("length", Mm(20))),
            Node("op.shell", ("openings", Select("select.faces", box, ".GroupBy(Axis.Z).Last()")), ("thickness", Mm(16)), ("side", Choice("inside"))),
            Node("op.draft", ("faces", Select("select.faces", box, ".GroupBy(Axis.Z).Last()")), ("angle", Deg(5))),
            Node("op.draft", ("faces", Select("select.faces", ball, "")), ("angle", Deg(5))),
            Node("select.edges", ("select", Select("select.edges", box, ".GroupBy(ShapeKey.Radius).Last()"))),
            Sketch("line a (0, 0) (10, 0)\nline b (10, 0) (10, 10)\nline c (10, 10) (0, 0)\nangle a b = 80°\nperpendicular a b"),
        };
        var results = await Run(nodes);
        var said = 0;
        foreach (var value in results.Values)
        {
            if (value is ErrorValue e)
            {
                Assert.False(e.Message.StartsWith("Kerf couldn't do this", StringComparison.Ordinal), e.Message);
                if (!e.Code.StartsWith("swarf.", StringComparison.Ordinal))
                {
                    Assert.NotNull(e.Detail);
                }

                if (e.Detail is { } detail)
                {
                    Assert.DoesNotContain(detail, e.Message, StringComparison.Ordinal);
                    said++;
                }
            }

            foreach (var w in value.Warnings.Where(w => w.Detail is not null))
            {
                Assert.DoesNotContain(w.Detail!, w.Message, StringComparison.Ordinal);
            }
        }

        Assert.True(said >= 6, $"Only {said} of the failures kept Kerf's words.");
    }

    [Fact]
    public void A_code_the_table_doesnt_know_reads_plainly_with_Kerfs_words_as_the_detail()
    {
        var unknown = Explain.Error("op.revolve", "Revolve", null, ErrorValue.From(Diagnostic.Error(new DiagnosticCode("engine.something-new"), "Kerf's words.")));
        Assert.Equal("Kerf couldn't build this revolution.", unknown.Message);
        Assert.Equal("Kerf's words.", unknown.Detail);
        Assert.Equal("engine.something-new", unknown.Code);
    }

    [Fact]
    public void Kerf_offline_4s_codes_Swarf_has_no_words_for_read_plainly_and_loudly_with_Kerfs_words()
    {
        // Codes Kerf 0.10.0-offline.4 added that no Swarf node meets yet: Kerf's general words, its own as the detail, its
        // code kept, never quietly passed over.
        var projected = Explain.Error("op.extrude", "Extrude", null,
            ErrorValue.From(Diagnostic.Error(ModelingDiagnostics.NothingProjected, "Nothing projected.")));
        Assert.Equal("Kerf couldn't build this extrusion.", projected.Message);
        Assert.Equal("Nothing projected.", projected.Detail);
        Assert.Equal(ModelingDiagnostics.NothingProjected.Value, projected.Code);

        var shared = Explain.Notices("op.join", "Join", null, [Notice.From(Diagnostic.Warning(ModelingDiagnostics.MadeByShared, "Shared."))]);
        Assert.Equal("Kerf warns about this join.", Assert.Single(shared).Message);
        Assert.Equal("Shared.", shared[0].Detail);
    }

    [Fact]
    public void Kerf_offline_5s_warnings_read_in_Swarfs_words_with_their_figures()
    {
        // A taper Kerf lofted and built within the limit (its decision 3206): its figures by name, never its words, in
        // millimetres written out; the limit the one Swarf passes; Kerf's words the detail.
        var approximate = Diagnostic.Warning(ModelingDiagnostics.TaperApproximate, "Kerf's words.")
            .WithValue("largest", 2.24e-5).WithValue("mean", 7.96e-7).WithValue("tolerance", 1e-6).WithValue(DiagnosticValue.Limit, 0.05)
            .WithValue("volume-error", -4.45e-7).WithValue("wire", 0);
        var said = Assert.Single(Explain.Notices("op.extrude", "Extrude", null, [Notice.From(approximate)]));
        Assert.Equal(ModelingDiagnostics.TaperApproximate.Value, said.Code);
        Assert.Equal("The taper is approximate: Kerf couldn't build the profile's sides exactly, so it lofted them, and the loft of an outer outline strays from the taper's sides as far as " +
                     "0.0000224 mm (0.000000796 mm on average) where Kerf sampled it (it may stray further between the samples), within the 0.05 mm Swarf accepts; it holds 0.0000445% less than its taper's volume.", said.Message);
        Assert.StartsWith("If that is too far for this part", said.Try, StringComparison.Ordinal);
        Assert.Equal("Kerf's words.", said.Detail);

        // A Boolean Kerf made and couldn't show right (a thread of three starts, cut by its three screws): refused in
        // Swarf's words, Kerf's the detail.
        var invalid = Explain.Error("op.cut", "Cut", null, ErrorValue.From(Diagnostic.Error(DiagnosticCode.InvalidResult, "Kerf's words.")));
        Assert.Equal("Kerf couldn't cut these solids and be sure the result is right: what it made failed its own check, so it was refused rather than given wrong.", invalid.Message);
        Assert.Equal("Kerf's words.", invalid.Detail);

        // A Boolean proved wrong at its first try and made again: said, so the maker looks at it, never passed over.
        foreach (var code in new[] { "boolean.retried-with-fuzzy-tolerance", "boolean.retried-with-inputs-swapped" })
        {
            var again = Assert.Single(Explain.Notices("op.hole", "Hole", null, [Notice.From(Diagnostic.Warning(new DiagnosticCode(code), "Kerf's words."))]));
            Assert.StartsWith("Kerf's first try at the hole came out wrong, so it was made again", again.Message, StringComparison.Ordinal);
            Assert.Equal("Kerf's words.", again.Detail);
        }
    }

    [Fact]
    public void What_a_Booleans_builders_left_out_is_said_in_Swarfs_words_for_each_operation()
    {
        // Kerf's face and solid builders' warnings (a thread's cut can give them, made again and checked): never "Kerf warns
        // about this cut", always Swarf's words, Kerf's the detail, with what to try for what the maker can move.
        static Notice Said(string operation, string display, string code) =>
            Assert.Single(Explain.Notices(operation, display, null, [Notice.From(Diagnostic.Warning(new DiagnosticCode(code), "Kerf's words."))]));

        foreach (var (operation, display, noun, trying) in new[]
                 {
                     ("op.cut", "Cut", "cut", "moving the tool a little"), ("op.hole", "Hole", "hole", "A depth 0.01 mm different"),
                     ("op.thread", "Thread", "thread", "A length 0.01 mm different"),
                 })
        {
            var edges = Said(operation, display, "boolean.face-builder-unused-edges");
            Assert.Equal($"Kerf left some short pieces of edge out of the {noun}: where its faces cross, they bounded no face. Kerf's check finds the result right without them, " +
                         "but it happens where faces only just meet, so a face there may not be split where you expect.", edges.Message);
            Assert.Contains(trying, edges.Try, StringComparison.Ordinal);
            Assert.Equal("Kerf's words.", edges.Detail);
            Assert.False(edges.Unexplained);

            var faces = Said(operation, display, "boolean.solid-builder-unused-faces");
            Assert.Equal($"Kerf left some faces out of the {noun}: they closed no solid, so they bounded nothing. Kerf's check finds the result right without them, " +
                         "but it happens where faces only just meet, so a fine detail there may be missing.", faces.Message);
            Assert.Contains(trying, faces.Try, StringComparison.Ordinal);
            Assert.Equal("Kerf's words.", faces.Detail);
        }

        // Elsewhere (a shell, say) no check of Kerf's is claimed for the result.
        var shell = Said("op.shell", "Shell", "boolean.solid-builder-unused-faces");
        Assert.Equal("Kerf left some faces out of the shell: they closed no solid, so a fine detail there may be missing.", shell.Message);
        Assert.DoesNotContain("check", shell.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("check", Said("op.shell", "Shell", "boolean.face-builder-unused-edges").Message, StringComparison.Ordinal);

        // Their neighbour from the same retry, a Boolean made again with its crossings held apart.
        Assert.StartsWith("Kerf's first try at the thread came out wrong, so it was made again", Said("op.thread", "Thread", "boolean.retried-with-separate-crossing-vertices").Message, StringComparison.Ordinal);

        // No warning of a Boolean's falls back to the general words in any operation that cuts.
        foreach (var code in new[] { "boolean.face-builder-unused-edges", "boolean.solid-builder-unused-faces", "boolean.retried-with-separate-crossing-vertices", "boolean.retried-with-fuzzy-tolerance", "boolean.retried-with-inputs-swapped" })
        {
            foreach (var operation in new[] { "op.join", "op.cut", "op.intersect", "op.split", "op.hole", "op.thread", "op.mirror", "op.pattern-line", "op.extrude", "op.sweep" })
            {
                Assert.DoesNotContain("Kerf warns about this", Said(operation, operation, code).Message, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void Kerf_offline_4s_codes_read_in_Swarfs_words()
    {
        static string Error(string operation, string display, DiagnosticCode code) =>
            Explain.Error(operation, display, null, ErrorValue.From(Diagnostic.Error(code, "Kerf's words."))).Message;
        static string Warning(string operation, string display, DiagnosticCode code) =>
            Assert.Single(Explain.Notices(operation, display, null, [Notice.From(Diagnostic.Warning(code, "Kerf's words."))])).Message;

        Assert.StartsWith("The plane doesn't divide the solid", Error("op.split", "Split", ModelingDiagnostics.NotSplit), StringComparison.Ordinal);
        Assert.StartsWith("A solid of the part lies wholly on one side of the plane", Warning("op.split", "Split", ModelingDiagnostics.NotSplit), StringComparison.Ordinal);
        Assert.StartsWith("A shell hollows solids", Error("op.shell", "Shell", ModelingDiagnostics.MixedDimensions), StringComparison.Ordinal);
        Assert.StartsWith("The sweep's path isn't joined", Error("op.sweep", "Sweep", ModelingDiagnostics.PathNotJoined), StringComparison.Ordinal);
        Assert.StartsWith("An outline of the", Error("op.extrude", "Extrude", ModelingDiagnostics.NotPlanar), StringComparison.Ordinal);
        Assert.StartsWith("The taper changes the profile's shape", Error("op.extrude", "Extrude", ModelingDiagnostics.TaperChangesShape), StringComparison.Ordinal);
        Assert.StartsWith("These constraints may be what can't all hold together, though it isn't certain", Warning(Operations.Flow.Sketch, "Sketch", Kerf.Sketching.SketchingDiagnostics.SuspectedConflict), StringComparison.Ordinal);
        Assert.StartsWith("The sketch was drawn on neither side", Warning(Operations.Flow.Sketch, "Sketch", Kerf.Sketching.SketchingDiagnostics.SideChosen), StringComparison.Ordinal);
        Assert.StartsWith("The solve made a line much shorter", Warning(Operations.Flow.Sketch, "Sketch", Kerf.Sketching.SketchingDiagnostics.LineShrunk), StringComparison.Ordinal);
    }

    [Fact]
    public void A_warning_Kerf_gives_on_a_result_alone_reaches_the_nodes_value_once_unless_probed_tried_or_failed()
    {
        // Kerf 0.10.0-offline.4 gives a result's warning on the result alone, never to a capture scope as well: what Swarf
        // goes on with is given to Warned.Kept, and kept on the value; a probe's, a trial's and a failure's aren't.
        static Kerf.Result<int> Warned(string words) => Kerf.Result<int>.Success(1, [Diagnostic.Warning(ModelingDiagnostics.NotCleaned, words)]);
        var value = KerfWarnings.Around(() =>
        {
            Core.Warned.Kept(Warned("Kept."));
            Core.Warned.Kept(Warned("Kept."));
            KerfWarnings.Probe(() => Core.Warned.Kept(Warned("Probed.")));
            Core.Warned.Kept(Kerf.Result<int>.Failure(Diagnostic.Error(ModelingDiagnostics.FaceFailed, "Failed."), [Diagnostic.Warning(ModelingDiagnostics.NotCleaned, "Before failing.")]));
            Core.Warned.Trying(() => Core.Warned.Kept(Warned("Tried.")));
            return new BooleanValue(true);
        });

        var kept = Assert.Single(value.Warnings);
        Assert.Equal("Kept.", kept.Detail);
        Assert.Equal(2, kept.Count);

        // Outside a node's work, nothing is kept, and nothing throws.
        Core.Warned.Kept(Warned("Nowhere."));

        // In the exported program, within a Build: kept in Warned.Said under Kerf's code and words; a trial's, not.
        Core.Warned.Begin();
        Core.Warned.Kept(Warned("Said."));
        Core.Warned.Trying(() => Core.Warned.Kept(Warned("Tried.")));
        Assert.Equal([new Core.Warning(ModelingDiagnostics.NotCleaned.Value, "Said.")], Core.Warned.Said);
    }

    [Fact]
    public void A_trial_or_a_probe_of_asynchronous_work_doesnt_compile()
    {
        // A trial is marked on its thread for as long as its work runs (Warned.Trying), so work that goes on after it
        // returns would have its warnings kept: a task, a value task or an asynchronous sequence, given to a trial or a
        // probe, is refused where it is written. Synchronous work compiles as before.
        static IEnumerable<string> Errors(string call)
        {
            var code = $$"""
                using System.Threading.Tasks;
                using Kerf.Swarf.Core;
                using Kerf.Swarf.Core.Values;
                internal static class Trial
                {
                    private static async System.Collections.Generic.IAsyncEnumerable<int> Sequence() { await Task.Yield(); yield return 1; }
                    private static Value Bool() => new BooleanValue(true);
                    private static Task<int> Later() => Task.FromResult(1);
                    internal static void Run() { _ = Sequence(); _ = Bool(); _ = Later(); {{call}}; }
                }
                """;
            var compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create("Trial" + Guid.NewGuid().ToString("N"),
                [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(code)],
                ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(p => Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(p)),
                new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
            return compilation.GetDiagnostics().Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error).Select(d => d.Id + " " + d.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
        }

        foreach (var trial in new[] { "Warned.Trying", "KerfWarnings.Probe" })
        {
            foreach (var work in new[]
                     {
                         "async () => { await Task.Yield(); return 1; }", "() => Task.FromResult(1)", "async () => await Task.Yield()", "() => Task.CompletedTask",
                         "() => new ValueTask<int>(1)", "() => default(ValueTask)", "async () => { await Task.Yield(); return Bool(); }", "() => Sequence()", "Later",
                     })
            {
                Assert.True(Errors($"_ = {trial}({work})").Select(e => e[..6]).SequenceEqual(["CS0619"]), $"{trial}({work}) gave {string.Join(", ", Errors($"_ = {trial}({work})"))}");
            }

            Assert.Empty(Errors($"_ = {trial}(() => 1)"));
            Assert.Empty(Errors($"_ = {trial}(() => Bool())"));
        }
    }

    [Fact]
    public void A_trial_or_a_probe_whose_work_gives_a_task_as_a_wider_type_throws_in_every_build()
    {
        // What the overloads can't see (a task given as object, or with its type named outright) is refused as the answer
        // comes back, in Release too; synchronous answers, values and objects alike, come back as they were.
        var task = Task.FromResult(1);
        foreach (var trial in new Func<Func<object?>, object?>[] { w => Core.Warned.Trying(w), w => KerfWarnings.Probe(w) })
        {
            Assert.Throws<InvalidOperationException>(() => trial(() => task));
            Assert.Throws<InvalidOperationException>(() => trial(() => new ValueTask<int>(1)));
            Assert.Throws<InvalidOperationException>(() => trial(() => default(ValueTask)));
            Assert.Throws<InvalidOperationException>(() => trial(() => task.ConfigureAwait(false)));
            Assert.Throws<InvalidOperationException>(() => trial(() => task.GetAwaiter()));
            Assert.Equal(1, trial(() => 1));
            Assert.Null(trial(() => null));
        }

        Assert.Throws<InvalidOperationException>(() => { _ = Core.Warned.Trying<Task<int>>(() => task); });
        Assert.Throws<InvalidOperationException>(() => Core.Warned.Trying<ValueTask<int>>(() => new ValueTask<int>(1)));
        Assert.Throws<InvalidOperationException>(() => KerfWarnings.Probe<System.Runtime.CompilerServices.ConfiguredTaskAwaitable<int>>(() => task.ConfigureAwait(false)));
        Assert.Equal(2.5, Core.Warned.Trying(() => 2.5));

        // The trial ended with the throw: a warning met afterwards is kept again.
        Core.Warned.Begin();
        Core.Warned.Kept(Kerf.Result<int>.Success(1, [Diagnostic.Warning(ModelingDiagnostics.NotCleaned, "After.")]));
        Assert.Single(Core.Warned.Said);
    }

    [Fact]
    public void Kerf_090s_new_codes_read_well_already()
    {
        static ErrorValue Said(string operation, string code) =>
            Explain.Error(operation, null, null, ErrorValue.From(Diagnostic.Error(new DiagnosticCode(code), "Kerf's words.")));

        Assert.Equal("There's nothing to make the extrusion from: what it was given has no faces.", Said("op.extrude", "modeling.no-faces").Message);
        Assert.Equal("The fillet was given a shape that mixes faces with loose points or curves.", Said("op.fillet", "modeling.mixed-dimensions").Message);
        Assert.Equal("The fillet's edges aren't this solid's own: they were selected from another copy of it.", Said("op.fillet", "modeling.foreign-selection").Message);
        var history = Explain.Notices("op.fillet", null, null, [Notice.From(Diagnostic.Warning(new DiagnosticCode("modeling.no-history"), "Kerf's words."))]);
        Assert.StartsWith("Swarf can't tell which operation made this shape", Assert.Single(history).Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A cheap first line against new paths (the proof is at run time, in the app's tests: every kept file, example and
    /// provoked failure): no source in Swarf's projects puts the words of one of Kerf's diagnostics, a solver's issue or a
    /// caught exception into an error's or warning's message. They go in a <c>Detail</c>, or after Swarf's words marked
    /// "Kerf:". Statements are read whole, not line by line.
    /// </summary>
    [Fact]
    public void No_source_puts_Kerfs_words_in_a_message()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src", "Kerf.Swarf.Core")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);

        // Kerf's words anywhere: a result's error's, a diagnostic's, a solver issue's.
        // A sketch solution's list (Issues until Kerf 0.11.0, R1's Diagnostics) and the sketch codes' class (SketchCodes until
        // then, SketchingDiagnostics) are read as they were before the rename: a solution's words are carried as Kerf's (a
        // trouble's detail, "Kerf: …") where they are used.
        var kerfWords = new Regex(@"\b(Error!?|issue|diagnostic|d|i|x)\.Message\b|(?<![Ss]olution\.|Sketching)Diagnostics[^;]*\.Message\b|Select\(\w+ => \w+\.Message\)");
        // A statement that makes an error's or a warning's message, and any message it reads.
        var makes = new Regex(@"new (ErrorValue|Notice)\(|\bnew\(""swarf\.|with \{[^}]*\bMessage = ");
        var reads = new Regex(@"\b(\w+)(?:\.Carrying)?\.Message\b"); // its Carrying: the same words with their lengths (InWords)
        // Statements reading a message that is Swarf's own, each with why.
        var allowed = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["BuiltIn.cs"] = "Refused(SelectorException e): a SelectorException's message is Swarf's words; Kerf's are its Detail",
        };

        var problems = new List<string>();
        foreach (var project in new[] { "Kerf.Swarf.Core", "Kerf.Swarf.State", "Kerf.Swarf.App", "Kerf.Swarf.Assist", "Kerf.Swarf.Cli" })
        {
            foreach (var path in Directory.EnumerateFiles(Path.Combine(root.FullName, "src", project), "*.cs", SearchOption.AllDirectories))
            {
                var file = Path.GetFileName(path);
                if (path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
                    file is "Explain.cs" or "Value.cs" or "KerfWarnings.cs")
                {
                    continue; // where Kerf's words are made into the detail
                }

                foreach (var statement in Statements(File.ReadAllText(path)))
                {
                    var asDetail = statement.Contains("Detail = ", StringComparison.Ordinal) || statement.Contains("Kerf: {", StringComparison.Ordinal);
                    if (kerfWords.IsMatch(statement) && !asDetail)
                    {
                        problems.Add($"{file}: {Short(statement)}");
                        continue;
                    }

                    if (!makes.IsMatch(statement))
                    {
                        continue;
                    }

                    foreach (Match m in reads.Matches(statement))
                    {
                        var who = m.Groups[1].Value;
                        // Swarf's own message, wrapped in more of Swarf's words: e with { Message = $"Item 2 failed: {e.Message}" }.
                        var wrapped = Regex.IsMatch(statement, $@"\b{who} with \{{[^}}]*Message = [^;]*\b{who}(\.Carrying)?\.Message\b");
                        var detail = Regex.IsMatch(statement, $@"Detail = [^,}}]*\b{who}(\.Carrying)?\.Message\b");
                        var said = who is "said"; // Explain's table's words
                        if (!wrapped && !detail && !said && !(allowed.ContainsKey(file) && statement.Contains("SelectorException", StringComparison.Ordinal)))
                        {
                            problems.Add($"{file}: {Short(statement)}");
                        }
                    }
                }
            }
        }

        Assert.True(problems.Count == 0, "Kerf's words in a message, not a detail:\n" + string.Join("\n", problems));
    }

    // C#'s statements, roughly: the text between semicolons and braces that end a line, comments left out.
    private static IEnumerable<string> Statements(string source)
    {
        var text = Regex.Replace(source, @"^\s*//.*$", "", RegexOptions.Multiline);
        return Regex.Split(text, @";\s*\n|\{\s*\n|\}\s*\n").Select(s => Regex.Replace(s, @"\s+", " ").Trim()).Where(s => s.Length > 0);
    }

    private static string Short(string statement) => statement.Length > 200 ? statement[..200] + "…" : statement;
}
