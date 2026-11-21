using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A new node works with its defaults or says plainly what it needs (21 November 2026). A Revolve added straight after a
/// new Sketch was an error: its axis was Z, and a new sketch is on XY, so it turned only within its plane, and the node
/// said "Revolve made a solid with no volume", which reads like the maker's mistake. A new Revolve's axis is now the
/// sketch plane's own vertical, its Y through its origin, on every plane (the review of fix/small-loud-fixes: one rule,
/// never another axis chosen by where the sketch lies); a sketch that crosses it is said before Kerf is asked. And a new
/// pattern, with its defaults, makes copies that can be seen.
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
    private static readonly double Disc = Math.PI * 10 * 10 * 10; // the touching square turned about its Y

    private static async Task<AppState> Shown(AppState s) =>
        Commands.WithResults(s, s.Graph, await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken), evaluating: false);

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Selector Face(NodeId of, string steps) =>
        Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(steps), new NodeReference(of));

    // The planes the review tried: each with what comes before the sketch (a box for a face of it, turned for a slant).
    public static TheoryData<string> Planes() => ["XY", "XZ", "YZ", "XY + 15", "top", "bottom", "slant"];

    private static async Task<(AppState State, Value Result)> Revolved(string plane, string? drawing, double angle = 360)
    {
        var s = AppState.Empty;
        NodeId? solid = null;
        if (plane is "top" or "bottom" or "slant")
        {
            s = Commands.AddNode(s, Registry, "part.box");
            if (plane == "slant")
            {
                s = Commands.AddNode(s, Registry, "op.rotate");
                s = Commands.SetArgument(s, s.Selected!.Value, "axis", new Literal(AxisValue.Named("X")!));
                s = Commands.SetArgument(s, s.Selected!.Value, "angle", new Literal(new NumberValue(30, Dimension.Angle)));
            }

            solid = s.Selected;
        }

        s = Commands.AddNode(s, Registry, Flow.Sketch);
        var sketch = s.Selected!.Value;
        Argument on = plane switch
        {
            "XY" or "XZ" or "YZ" => new Literal(PlaneValue.Named(plane)!),
            "XY + 15" => PlaneArguments.Join(new Literal(PlaneValue.Named("XY")!), Mm(15)),
            "bottom" => Face(solid!.Value, ".GroupBy(Axis.Z).First()"),
            _ => Face(solid!.Value, ".GroupBy(Axis.Z).Last()"),
        };
        s = Commands.SetArgument(s, sketch, "plane", on, Registry);
        if (drawing is not null)
        {
            s = s with { Graph = s.Graph.Replace(SketchNodes.WithText(s.Graph[sketch], drawing).Sketch!) };
        }

        s = Commands.AddNode(await Shown(s), Registry, "op.revolve");
        // The revolution alone, to measure it: a new Revolve on a face joins the solid the face is of.
        s = Commands.SetArgument(s, s.Selected!.Value, "result", new Literal(new ChoiceValue("new")));
        s = angle == 360 ? s : Commands.SetArgument(s, s.Selected!.Value, "angle", new Literal(new NumberValue(angle, Dimension.Angle)));
        var results = await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken);
        return (s, results[s.Selected!.Value]);
    }

    private static string AxisText(AppState s) =>
        PlaneArguments.Text(s.Graph, Registry, s.Selected, s.Graph[s.Selected!.Value].Arguments["axis"], nameBefore: true)!;

    // The plane's own vertical as the axis is written: Y on XY and its offsets' own line, Z on XZ and YZ.
    private static string Vertical(string plane) => plane switch
    {
        "XY" or "bottom" => "Y",
        "XZ" or "YZ" => "Z",
        "XY + 15" => "Y through (0 mm, 0 mm, 15 mm)",
        "top" => "Y through (0 mm, 0 mm, 10 mm)",
        _ => "Z", // at a slant: no standard axis is its vertical, and the default stands
    };

    [Theory]
    [MemberData(nameof(Planes))]
    public async Task A_new_revolve_turns_its_sketch_about_the_planes_own_vertical(string plane)
    {
        var (s, result) = await Revolved(plane, Beside);
        Assert.Equal(Vertical(plane), AxisText(s));
        if (plane == "slant")
        {
            // Z is at a slant to the plane: never quiet.
            var made = Assert.IsType<PartValue>(result);
            Assert.Equal(BuiltIn.AxisAtASlant, Assert.Single(made.Warnings).Code);
            return;
        }

        var part = Assert.IsType<PartValue>(result);
        Assert.Equal(Ring, part.Part.Volume, 3);
        Assert.Empty(part.Warnings);

        // Saved, the axis is in the file as it was given, so what the file means never rests on a default.
        var saved = GraphFile.Read(GraphFile.Write(s.Graph));
        Assert.Equal(Vertical(plane), PlaneArguments.Text(saved, Registry, s.Selected, saved[s.Selected!.Value].Arguments["axis"], nameBefore: true));
    }

    [Theory]
    [MemberData(nameof(Planes))]
    public async Task Touching_the_axis_is_fine_and_a_stray_point_changes_nothing(string plane)
    {
        if (plane == "slant")
        {
            return;
        }

        var (s, touching) = await Revolved(plane, Touching);
        Assert.Equal(Disc, Assert.IsType<PartValue>(touching).Part.Volume, 3);
        var (t, stray) = await Revolved(plane, WithStrayPoint);
        Assert.Equal(Vertical(plane), AxisText(t));
        Assert.Equal(Ring, Assert.IsType<PartValue>(stray).Part.Volume, 3);
        Assert.Equal(AxisText(s), AxisText(t));
    }

    [Theory]
    [MemberData(nameof(Planes))]
    public async Task A_sketch_across_the_axis_is_said_before_kerf_is_asked(string plane)
    {
        if (plane == "slant")
        {
            return;
        }

        foreach (var drawing in new[] { AcrossY, AcrossBoth })
        {
            var (s, result) = await Revolved(plane, drawing);
            Assert.Equal(Vertical(plane), AxisText(s)); // never another axis, quietly
            var error = Assert.IsType<ErrorValue>(result);
            Assert.Equal(BuiltIn.AxisCrosses, error.Code);
            Assert.StartsWith("The sketch crosses the Axis, ", error.Message, StringComparison.Ordinal);
            Assert.EndsWith(": a shape can only be turned about an axis it lies to one side of.", error.Message, StringComparison.Ordinal);
            Assert.StartsWith("Move the sketch to one side of the axis (touching it is fine), or choose another Axis", error.Try, StringComparison.Ordinal);
        }

        // On XY, across Y alone: X is offered, by name, and not taken.
        if (plane == "XY")
        {
            var (_, across) = await Revolved(plane, AcrossY);
            Assert.Contains(": X, which lies in the sketch's plane", Assert.IsType<ErrorValue>(across).Try, StringComparison.Ordinal);
        }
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
    public async Task Faces_on_both_sides_of_the_axis_turned_past_half_a_turn_sweep_through_each_other_and_are_refused(string plane, bool mirrored)
    {
        // More than half a turn: each sweeps through the other (a full turn gave two coincident rings, twice the volume,
        // shown as right).
        foreach (var angle in new[] { 360.0, 270.0 })
        {
            var (_, result) = await Revolved(plane, TwoSides(mirrored), angle);
            var error = Assert.IsType<ErrorValue>(result);
            Assert.Equal(BuiltIn.AxisBothSides, error.Code);
            Assert.StartsWith("The sketch has faces on both sides of the Axis, ", error.Message, StringComparison.Ordinal);
            Assert.EndsWith(": turned more than half a turn, they sweep through each other.", error.Message, StringComparison.Ordinal);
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
        // A sketch on a box's bottom face, its axis set to Z: the plane is the face's, which has no name of its own.
        var (s, _) = await Revolved("bottom", Beside);
        s = Commands.SetArgument(s, s.Selected!.Value, "axis", new Literal(AxisValue.Named("Z")!));
        var error = Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken))[s.Selected!.Value]);
        Assert.Equal(BuiltIn.NoVolume, error.Code);
        Assert.Equal("The Axis, Z, is square to the sketch's plane, so turning the sketch about it makes no solid.", error.Message);
        Assert.DoesNotContain("a plane through", error.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_revolve_after_an_empty_sketch_starts_on_its_vertical_too()
    {
        var (s, result) = await Revolved("XY", null);
        Assert.Equal("Y", AxisText(s));
        Assert.Equal("swarf.no-faces", Assert.IsType<ErrorValue>(result).Code);
    }

    [Fact]
    public void Where_the_sketch_isnt_known_yet_the_default_stands()
    {
        var s = Commands.AddNode(Commands.AddNode(AppState.Empty, Registry, Flow.Sketch), Registry, "op.revolve");
        Assert.Equal(new Literal(AxisValue.Named("Z")!), s.Graph.Nodes[^1].Arguments["axis"]);
    }

    [Theory]
    [InlineData("op.pattern-line", 3000)] // three 10 mm boxes in a row, 10 apart: a bar three times as long
    [InlineData("op.pattern-circle", -1)] // six turned about Z through its middle: a star, more than the box
    public async Task A_new_pattern_after_a_new_box_makes_copies_that_show(string operation, double volume)
    {
        var s = await Shown(Commands.AddNode(AppState.Empty, Registry, "part.box"));
        s = Commands.AddNode(s, Registry, operation);
        var result = Assert.IsType<PartValue>((await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken))[s.Graph.Nodes[^1].Id]);
        Assert.Empty(result.Warnings);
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
