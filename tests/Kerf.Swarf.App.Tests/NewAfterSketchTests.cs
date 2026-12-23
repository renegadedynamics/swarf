using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;
using Kerf.Geometry;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A new node works with its defaults or says plainly what it needs (21 November 2026). A Revolve added straight after a
/// new Sketch was an error: its axis was Z, and a new sketch is on XY. Since F9b (D10 of docs/format-4.md) a Revolve's
/// axis is, by default, its sketch's own vertical, <c>{"sketch": "y"}</c>: the Y of the plane of the sketch it takes,
/// through its origin, worked out when it runs, so it is right on every plane, a slanted one too, and follows the sketch
/// when its plane changes. Its horizontal is the other of the sketch's own axes. A sketch that crosses the axis is said
/// before Kerf is asked. And a new pattern, with its defaults, makes copies that can be seen.
/// </summary>
public sealed class NewAfterSketchTests
{
    private static readonly Registry Registry = Registry.Default;

    // A 10 mm square drawn in the sketch's own coordinates, x from 10 to 20 and y from 5 to 15: beside its Y, above its X.
    private const string Beside = """
        line bottom (10, 5) (20, 5)
        line right (20, 5) (20, 15)
        line top (20, 15) (10, 15)
        line left (10, 15) (10, 5)
        coincident bottom.end right.start
        coincident right.end top.start
        coincident top.end left.start
        coincident left.end bottom.start
        """;

    // Across its Y (x from -5 to 5), above its X.
    private static readonly string AcrossY = Beside.Replace("(10, ", "(-5, ", StringComparison.Ordinal).Replace("(20, ", "(5, ", StringComparison.Ordinal);

    // Across both (x and y from -5 to 5).
    private static readonly string AcrossBoth = AcrossY.Replace(", 5)", ", -5)", StringComparison.Ordinal).Replace(", 15)", ", 5)", StringComparison.Ordinal);

    // Touching its Y (x from 0 to 10).
    private static readonly string Touching = Beside.Replace("(10, ", "(0, ", StringComparison.Ordinal).Replace("(20, ", "(10, ", StringComparison.Ordinal);

    // Beside it, with a stray point on the far side, which is never turned.
    private static readonly string WithStrayPoint = Beside + "\npoint stray (-30, 10)";

    private static readonly double Ring = Math.PI * (20 * 20 - 10 * 10) * 10; // the square turned about its Y
    private static readonly double RingAboutX = Math.PI * (15 * 15 - 5 * 5) * 10; // the square turned about its X
    private static readonly double Disc = Math.PI * 10 * 10 * 10; // the touching square turned about its Y

    private static async Task<AppState> Shown(AppState s) =>
        Commands.WithResults(s, s.Graph, await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken), evaluating: false);

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Selector Face(NodeId of, string steps) =>
        Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(steps), new NodeReference(of));

    // The planes: each with what comes before the sketch (a box for a face of it, turned 30° about X for a slant).
    public static TheoryData<string> Planes() => ["XY", "XZ", "YZ", "XY + 15", "top", "bottom", "side", "slant"];

    // Each plane with each way of giving the axis: left out (the default), the sketch's vertical, its horizontal.
    public static TheoryData<string, string> PlanesAndAxes()
    {
        var data = new TheoryData<string, string>();
        foreach (var plane in new[] { "XY", "XZ", "YZ", "XY + 15", "top", "bottom", "side", "slant" })
        {
            foreach (var axis in new[] { "none", "vertical", "horizontal" })
            {
                data.Add(plane, axis);
            }
        }

        return data;
    }

    private static Argument PlaneArgument(string plane, NodeId? solid) => plane switch
    {
        "XY" or "XZ" or "YZ" => new Literal(PlaneValue.Named(plane)!),
        "XY + 15" => PlaneArguments.Join(new Literal(PlaneValue.Named("XY")!), Mm(15)),
        "bottom" => Face(solid!.Value, ".GroupBy(Axis.Z).First()"),
        "side" => Face(solid!.Value, ".GroupBy(Axis.X).Last()"),
        _ => Face(solid!.Value, ".GroupBy(Axis.Z).Last()"), // top; at a slant, the top of the turned box
    };

    private static async Task<(AppState State, Value Result)> Revolved(string plane, string? drawing, double angle = 360, string axis = "new node", bool box = false)
    {
        var s = AppState.Empty;
        NodeId? solid = null;
        if (box || plane is "top" or "bottom" or "side" or "slant")
        {
            s = Commands.AddNode(s, Registry, "part.box");
            if (plane == "slant")
            {
                // Turned 30°, the cube's top is still its highest face: a plane at 30° to XY.
                s = Commands.AddNode(s, Registry, "op.rotate");
                s = Commands.SetArgument(s, s.Selected!.Value, "axis", new Literal(AxisValue.Named("X")!));
                s = Commands.SetArgument(s, s.Selected!.Value, "angle", new Literal(new NumberValue(30, Dimension.Angle)));
            }

            solid = s.Selected;
        }

        s = Commands.AddNode(s, Registry, Flow.Sketch);
        var sketch = s.Selected!.Value;
        s = Commands.SetArgument(s, sketch, "plane", PlaneArgument(plane, solid), Registry);
        if (drawing is not null)
        {
            s = s with { Graph = s.Graph.Replace(SketchNodes.WithText(s.Graph[sketch], drawing).Sketch!) };
        }

        s = Commands.AddNode(await Shown(s), Registry, "op.revolve");
        var revolve = s.Selected!.Value;
        // The revolution alone, to measure it: a new Revolve on a face joins the solid the face is of.
        s = Commands.SetArgument(s, revolve, "result", new Literal(new ChoiceValue("new")));
        s = axis switch
        {
            "none" => Commands.SetArgument(s, revolve, "axis", null),
            "vertical" => Commands.SetArgument(s, revolve, "axis", SketchFrame.Vertical),
            "horizontal" => Commands.SetArgument(s, revolve, "axis", SketchFrame.Horizontal),
            _ => s,
        };
        s = angle == 360 ? s : Commands.SetArgument(s, revolve, "angle", new Literal(new NumberValue(angle, Dimension.Angle)));
        var results = await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken);
        return (s with { Selected = revolve }, results[revolve]);
    }

    private static string AxisText(AppState s) =>
        PlaneArguments.Text(s.Graph, Registry, s.Selected, s.Graph[s.Selected!.Value].Arguments["axis"], nameBefore: true)!;

    // The plane's own frame, as the sketch on it has it.
    private static Frame3D FrameOf(AppState s, IReadOnlyDictionary<NodeId, Value> results) =>
        Assert.IsType<SketchValue>(results[((NodeReference)s.Graph[s.Selected!.Value].Arguments["sketch"]).Node]).Frame!.Value;

    [Theory]
    [MemberData(nameof(PlanesAndAxes))]
    public async Task A_revolve_turns_its_sketch_about_the_sketchs_own_axis_on_every_plane(string plane, string axis)
    {
        var (s, result) = await Revolved(plane, Beside, axis: axis);
        var part = Assert.IsType<PartValue>(result);
        Assert.Equal(axis == "horizontal" ? RingAboutX : Ring, part.Part.Volume, 3);
        Assert.Empty(part.Warnings);
        Assert.Equal(axis == "none" ? null : axis == "horizontal" ? SketchFrame.Horizontal : SketchFrame.Vertical,
            s.Graph[s.Selected!.Value].Arguments.GetValueOrDefault("axis"));

        // The ring is about the plane's own line: along it, the square's own y (5 to 15) or x (10 to 20) from the origin.
        var results = await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken);
        var frame = FrameOf(s, results);
        var along = axis == "horizontal" ? frame.XDirection : frame.YDirection;
        var (lo, hi) = axis == "horizontal" ? (10.0, 20.0) : (5.0, 15.0);
        var span = Span(part.Part, frame.Origin, along);
        Assert.Equal(lo, span.Min, 6);
        Assert.Equal(hi, span.Max, 6);
    }

    // The least and most of a solid's vertices along a line, from a point on it.
    private static (double Min, double Max) Span(Part part, Kerf.Geometry.Point3D from, Kerf.Geometry.Direction3D along)
    {
        var at = part.Vertices().Select(v => v.Point).Select(p => (p.X - from.X) * along.X + (p.Y - from.Y) * along.Y + (p.Z - from.Z) * along.Z).ToList();
        return (at.Min(), at.Max());
    }

    [Theory]
    [MemberData(nameof(Planes))]
    public async Task A_new_revolve_holds_the_sketchs_vertical_in_its_file(string plane)
    {
        var (s, result) = await Revolved(plane, Beside);
        Assert.Equal("sketch vertical", AxisText(s));
        Assert.Equal(Ring, Assert.IsType<PartValue>(result).Part.Volume, 3);

        // Saved and read again, the axis is the same form, so what the file means is what the maker saw.
        var saved = GraphFile.Read(GraphFile.Write(s.Graph));
        Assert.Same(SketchFrame.Vertical, saved[s.Selected!.Value].Arguments["axis"]);
        Assert.Contains("\"sketch\": \"y\"", GraphFile.Write(s.Graph), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Planes))]
    public async Task Touching_the_axis_is_fine_and_a_stray_point_changes_nothing(string plane)
    {
        var (s, touching) = await Revolved(plane, Touching);
        Assert.Equal(Disc, Assert.IsType<PartValue>(touching).Part.Volume, 3);
        var (t, stray) = await Revolved(plane, WithStrayPoint);
        Assert.Equal(Ring, Assert.IsType<PartValue>(stray).Part.Volume, 3);
        Assert.Equal(AxisText(s), AxisText(t));
    }

    [Theory]
    [MemberData(nameof(Planes))]
    public async Task A_sketch_across_the_axis_is_said_before_kerf_is_asked(string plane)
    {
        foreach (var drawing in new[] { AcrossY, AcrossBoth })
        {
            var (s, result) = await Revolved(plane, drawing);
            Assert.Equal("sketch vertical", AxisText(s)); // never another axis, quietly
            var error = Assert.IsType<ErrorValue>(result);
            Assert.Equal(BuiltIn.AxisCrosses, error.Code);
            Assert.Equal("The sketch crosses the Axis, the sketch's vertical: a shape can only be turned about an axis it lies to one side of.", error.Message);
            Assert.StartsWith("Move the sketch to one side of the axis (touching it is fine where what touches it is a line or an arc), or choose another Axis", error.Try, StringComparison.Ordinal);
        }

        // Across its vertical alone: its horizontal is offered, by the inspector's name, and not taken.
        var (_, across) = await Revolved(plane, AcrossY);
        Assert.Contains(": the sketch's horizontal, which lies in the sketch's plane", Assert.IsType<ErrorValue>(across).Try, StringComparison.Ordinal);
    }

    // Two squares, one each side of the sketch's Y: as mirror images (x from 10 to 20 and from -20 to -10, y from 5 to 15),
    // or not (the left one x from -14 to -6, y from 0 to 8).
    private static string TwoSides(bool mirrored)
    {
        var (x0, x1, y0, y1) = mirrored ? (-20, -10, 5, 15) : (-14, -6, 0, 8);
        return Beside + "\n" + $"""
            line b1 ({x0}, {y0}) ({x1}, {y0})
            line b2 ({x1}, {y0}) ({x1}, {y1})
            line b3 ({x1}, {y1}) ({x0}, {y1})
            line b4 ({x0}, {y1}) ({x0}, {y0})
            coincident b1.end b2.start
            coincident b2.end b3.start
            coincident b3.end b4.start
            coincident b4.end b1.start
            """;
    }

    // The two squares' revolutions over an angle, worked by hand: each a share of the ring it sweeps all the way round.
    private static double BothTurned(bool mirrored, double angle) =>
        (Ring + (mirrored ? Ring : Math.PI * (14 * 14 - 6 * 6) * 8)) * angle / 360;

    [Theory]
    [InlineData("XY", true)]
    [InlineData("XY", false)]
    [InlineData("XZ", true)]
    [InlineData("XZ", false)]
    [InlineData("top", true)]
    [InlineData("top", false)]
    [InlineData("slant", true)]
    [InlineData("slant", false)]
    public async Task Faces_on_both_sides_of_the_axis_turned_past_half_a_turn_sweep_through_each_other_and_are_refused(string plane, bool mirrored)
    {
        // More than half a turn: each sweeps through the other (a full turn gave two coincident rings, twice the volume,
        // shown as right).
        foreach (var angle in new[] { 360.0, 270.0 })
        {
            var (_, result) = await Revolved(plane, TwoSides(mirrored), angle);
            var error = Assert.IsType<ErrorValue>(result);
            Assert.Equal(BuiltIn.AxisBothSides, error.Code);
            Assert.Equal("The sketch has faces on both sides of the Axis, the sketch's vertical: turned more than half a turn, they sweep through each other.", error.Message);
            Assert.StartsWith("Keep the faces to one side of the axis, turn half a turn (180°) or less, or choose another Axis", error.Try, StringComparison.Ordinal);
        }

        // Half a turn or less: the two sides sweep apart, two solids of the right volumes, and nothing is said.
        foreach (var angle in new[] { 180.0, 90.0 })
        {
            var (_, result) = await Revolved(plane, TwoSides(mirrored), angle);
            var part = Assert.IsType<PartValue>(result);
            Assert.Equal(BothTurned(mirrored, angle), part.Part.Volume, 3);
            Assert.Equal(2, part.Part.Solids().Count);
            Assert.Empty(part.Warnings);
        }
    }

    [Fact]
    public async Task Square_to_the_plane_names_it_only_as_the_inspector_does()
    {
        // A fixed axis still can be square to the plane (the sketch's own never is): a sketch on a box's bottom face, its axis
        // set to Z. The plane is the face's, which has no name of its own.
        var (s, _) = await Revolved("bottom", Beside);
        s = Commands.SetArgument(s, s.Selected!.Value, "axis", new Literal(AxisValue.Named("Z")!));
        var error = Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken))[s.Selected!.Value]);
        Assert.Equal(BuiltIn.NoVolume, error.Code);
        Assert.Equal("The Axis, Z, is square to the sketch's plane, so turning the sketch about it makes no solid.", error.Message);
        Assert.StartsWith("Choose another Axis in the inspector: the sketch's vertical or the sketch's horizontal, which lie", error.Try, StringComparison.Ordinal);
        Assert.DoesNotContain("a plane through", error.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_fixed_axis_is_written_as_before_and_stays_put()
    {
        // Y chosen on XY: the same ring as the sketch's vertical, written as Y; moved to XZ, it no longer lies in the plane.
        var (s, result) = await Revolved("XY", Beside);
        s = Commands.SetArgument(s, s.Selected!.Value, "axis", new Literal(AxisValue.Named("Y")!));
        Assert.Equal("Y", AxisText(s));
        Assert.Contains("\"axis\": \"Y\"", GraphFile.Write(s.Graph), StringComparison.Ordinal);
        var sketch = ((NodeReference)s.Graph[s.Selected!.Value].Arguments["sketch"]).Node;
        s = Commands.SetArgument(s, sketch, "plane", new Literal(PlaneValue.Named("XZ")!), Registry);
        var error = Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken))[s.Selected!.Value]);
        Assert.Equal(BuiltIn.NoVolume, error.Code); // Y is square to XZ
        Assert.IsType<PartValue>(result);
    }

    [Theory]
    [InlineData("XZ")]
    [InlineData("YZ")]
    [InlineData("top")]
    [InlineData("side")]
    public async Task The_sketch_put_on_another_plane_takes_its_revolve_with_it(string to)
    {
        // Drawn on XY (a box before it, for a face to go to) and revolved with no axis given; then the sketch is put on another
        // plane, and the revolve follows.
        var (s, before) = await Revolved("XY", Beside, axis: "none", box: true);
        Assert.Equal(Ring, Assert.IsType<PartValue>(before).Part.Volume, 3);
        var sketch = ((NodeReference)s.Graph[s.Selected!.Value].Arguments["sketch"]).Node;
        var box = s.Graph.Nodes[0].Id;
        s = Commands.SetArgument(s, sketch, "plane", PlaneArgument(to, box), Registry);
        s = s with { Selected = s.Graph.Nodes[^1].Id };
        var results = await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken);
        var part = Assert.IsType<PartValue>(results[s.Selected!.Value]);
        Assert.Equal(Ring, part.Part.Volume, 3);
        var frame = FrameOf(s, results);
        var span = Span(part.Part, frame.Origin, frame.YDirection);
        Assert.Equal(5, span.Min, 6);
        Assert.Equal(15, span.Max, 6);

        // Undone, it is back on XY about XY's vertical, Y; redone, on the new plane again.
        var undone = Commands.Undo(s);
        var back = Assert.IsType<PartValue>((await new Evaluator().Evaluate(undone.Graph, TestContext.Current.CancellationToken))[s.Selected!.Value]);
        Assert.Equal(Ring, back.Part.Volume, 3);
        var redone = Commands.Redo(undone);
        Assert.Equal(GraphFile.Write(s.Graph), GraphFile.Write(redone.Graph));
    }

    [Fact]
    public async Task Undo_and_redo_of_choosing_the_axis()
    {
        var (s, _) = await Revolved("XZ", Beside);
        var horizontal = Commands.SetArgument(s, s.Selected!.Value, "axis", SketchFrame.Horizontal);
        Assert.Same(SketchFrame.Horizontal, horizontal.Graph[s.Selected!.Value].Arguments["axis"]);
        var undone = Commands.Undo(horizontal);
        Assert.Same(SketchFrame.Vertical, undone.Graph[s.Selected!.Value].Arguments["axis"]);
        Assert.Same(SketchFrame.Horizontal, Commands.Redo(undone).Graph[s.Selected!.Value].Arguments["axis"]);
    }

    [Fact]
    public async Task Duplicated_or_pasted_the_axis_is_its_own_sketchs_still()
    {
        // The form is no reference, so a copy carries it as it is, and it means the copy's own sketch.
        var (s, _) = await Revolved("XZ", Beside);
        var revolve = s.Selected!.Value;
        var duplicated = Commands.Duplicate(s, Registry, revolve);
        var copy = duplicated.Graph.Nodes[^1];
        Assert.NotEqual(revolve, copy.Id);
        Assert.Same(SketchFrame.Vertical, copy.Arguments["axis"]);
        Assert.Equal(Ring, Assert.IsType<PartValue>((await new Evaluator().Evaluate(duplicated.Graph, TestContext.Current.CancellationToken))[copy.Id]).Part.Volume, 3);

        // Pasted, it keeps its sketch and the form with it; then given another sketch, it turns about that one's vertical.
        var (pasted, refused) = Commands.Paste(s, Registry, Clip.Of(s.Graph, revolve)!);
        Assert.Null(refused);
        var paste = pasted.Graph.Nodes[^1];
        Assert.Same(SketchFrame.Vertical, paste.Arguments["axis"]);
        GraphFile.Read(GraphFile.Write(pasted.Graph));
        // A second sketch, on YZ, added straight after the first, so above both revolves.
        var first = ((NodeReference)paste.Arguments["sketch"]).Node;
        var other = Commands.AddNode(pasted with { Selected = first }, Registry, Flow.Sketch);
        var yz = other.Selected!.Value;
        other = Commands.SetArgument(other, yz, "plane", new Literal(PlaneValue.Named("YZ")!), Registry);
        other = other with { Graph = other.Graph.Replace(SketchNodes.WithText(other.Graph[yz], Beside).Sketch!) };
        other = Commands.SetArgument(other, paste.Id, "sketch", new NodeReference(yz));
        var results = await new Evaluator().Evaluate(other.Graph, TestContext.Current.CancellationToken);
        var turned = Assert.IsType<PartValue>(results[paste.Id]);
        Assert.Equal(Ring, turned.Part.Volume, 3);
        Assert.Equal(15, turned.Part.Bounds().Value.Maximum.Z, 6); // about YZ's vertical, Z: the square's own y from 5 to 15
    }

    [Fact]
    public async Task A_new_revolve_after_an_empty_sketch_starts_on_its_vertical_too()
    {
        var (s, result) = await Revolved("XY", null);
        Assert.Equal("sketch vertical", AxisText(s));
        Assert.Equal("swarf.no-faces", Assert.IsType<ErrorValue>(result).Code);
    }

    [Fact]
    public void A_revolve_added_from_a_selection_is_given_the_sketchs_vertical_too()
    {
        // One way for every new Revolve: added from picked edges, it holds the form as the palette's does.
        var s = Commands.AddNode(AppState.Empty, Registry, "part.box");
        var box = s.Selected!.Value;
        s = Commands.AddForSelection(s, Registry, "op.revolve", Core.Selection.Selects.Edges, Core.Selection.SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null, box);
        Assert.Same(SketchFrame.Vertical, s.Graph.Nodes.Single(n => n.Operation == "op.revolve").Arguments["axis"]);
    }

    [Fact]
    public void Where_the_sketch_isnt_known_yet_it_is_the_sketchs_vertical_all_the_same()
    {
        // Nothing is worked out when the node is added: the form means "whatever the sketch's plane is when it runs".
        var s = Commands.AddNode(Commands.AddNode(AppState.Empty, Registry, Flow.Sketch), Registry, "op.revolve");
        Assert.Same(SketchFrame.Vertical, s.Graph.Nodes[^1].Arguments["axis"]);
    }

    [Theory]
    [InlineData("op.pattern-line", 3000)] // three 10 mm boxes in a row, 10 apart: a bar three times as long
    [InlineData("op.pattern-circle", -1)] // six turned about Z through its middle: a star, more than the box
    public async Task A_new_pattern_after_a_new_box_makes_copies_that_show(string operation, double volume)
    {
        var s = await Shown(Commands.AddNode(AppState.Empty, Registry, "part.box"));
        s = Commands.AddNode(s, Registry, operation);
        var result = Assert.IsType<PartValue>((await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken))[s.Graph.Nodes[^1].Id]);
        // The bar's boxes touch, and say nothing; the star's six overlap, and say so (the owner's ruling, 24 November 2026,
        // which replaced the settled line that a new pattern says nothing): that warning and no other.
        if (volume > 0)
        {
            Assert.Empty(result.Warnings);
        }
        else
        {
            Assert.Equal(BuiltIn.CopiesOverlap, Assert.Single(result.Warnings).Code);
        }

        if (volume > 0)
        {
            Assert.Equal(volume, result.Part.Volume, 6);
        }
        else
        {
            Assert.True(result.Part.Volume > 1000 + 1, $"The pattern added nothing: {result.Part.Volume} mm³.");
        }
    }
}
