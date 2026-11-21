using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A new node works with its defaults or says plainly what it needs (21 November 2026). A Revolve added straight after a
/// new Sketch was an error: its axis was Z, and a new sketch is on XY, so it turned only within its plane, and the
/// node said "Revolve made a solid with no volume", which reads like the maker's mistake. It now starts with an axis in
/// the sketch's plane, the sketch to one side of it, as a new Split's plane starts through the middle of its solid.
/// And a new pattern, with its defaults, makes copies that can be seen.
/// </summary>
public sealed class NewAfterSketchTests
{
    private static readonly Registry Registry = Registry.Default;

    // A 10 mm square drawn on XY to the right of Y and above X: off both axes.
    private const string OffAxis = """
        line bottom (10, 5) (20, 5)
        line right (20, 5) (20, 15)
        line top (20, 15) (10, 15)
        line left (10, 15) (10, 5)
        coincident bottom.end right.start
        coincident right.end top.start
        coincident top.end left.start
        coincident left.end bottom.start
        """;

    private static async Task<AppState> Shown(AppState s) =>
        Commands.WithResults(s, s.Graph, await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken), evaluating: false);

    // A new document, a new Sketch with a drawing (or none), shown as the app shows it, then a new node of the operation.
    private static async Task<(AppState State, Value Result)> AfterSketch(string? drawing, string operation)
    {
        var s = Commands.AddNode(AppState.Empty, Registry, Flow.Sketch);
        if (drawing is not null)
        {
            s = s with { Graph = s.Graph.Replace(SketchNodes.WithText(s.Graph.Nodes[0], drawing).Sketch!) };
        }

        s = Commands.AddNode(await Shown(s), Registry, operation);
        var results = await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken);
        return (s, results[s.Graph.Nodes[^1].Id]);
    }

    private static Literal Axis(AppState s) => Assert.IsType<Literal>(s.Graph.Nodes[^1].Arguments["axis"]);

    [Fact]
    public async Task A_new_revolve_after_a_new_sketch_turns_it_about_an_axis_in_its_plane()
    {
        var (s, result) = await AfterSketch(OffAxis, "op.revolve");

        // An ordinary standard axis the maker sees and can change: Y, the sketch's own up, which it is to one side of.
        Assert.Equal(AxisValue.Named("Y"), Axis(s).Value);
        var part = Assert.IsType<PartValue>(result);
        Assert.Equal(Math.PI * (20 * 20 - 10 * 10) * 10, part.Part.Volume, 3); // a ring, 10 to 20 out, 10 high
        Assert.Empty(part.Warnings);
    }

    [Fact]
    public async Task A_sketch_across_Y_is_turned_about_X()
    {
        // Across Y, but above X: X is the axis it lies to one side of.
        var across = OffAxis.Replace("(10, ", "(-5, ", StringComparison.Ordinal).Replace("(20, ", "(5, ", StringComparison.Ordinal);
        var (s, result) = await AfterSketch(across, "op.revolve");
        Assert.Equal(AxisValue.Named("X"), Axis(s).Value);
        Assert.Equal(Math.PI * (15 * 15 - 5 * 5) * 10, Assert.IsType<PartValue>(result).Part.Volume, 3);
    }

    [Fact]
    public async Task A_sketch_across_both_keeps_the_default_and_says_which_axis_to_choose()
    {
        // Across X and Y: no standard axis it is to one side of, so none is guessed; the node says what it needs.
        var both = OffAxis.Replace("(10, ", "(-5, ", StringComparison.Ordinal).Replace("(20, ", "(5, ", StringComparison.Ordinal)
                          .Replace(", 5)", ", -5)", StringComparison.Ordinal).Replace(", 15)", ", 5)", StringComparison.Ordinal);
        var (s, result) = await AfterSketch(both, "op.revolve");
        Assert.Equal(AxisValue.Named("Z"), Axis(s).Value);
        var error = Assert.IsType<ErrorValue>(result);
        Assert.Equal(BuiltIn.NoVolume, error.Code);
        Assert.Equal("The Axis, Z, is square to the sketch's plane, XY, so turning the sketch about it makes no solid.", error.Message);
        Assert.StartsWith("Choose the axis to turn round in the inspector: Y or X", error.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_revolve_after_an_empty_sketch_starts_in_its_plane_too()
    {
        // Nothing drawn yet: the sketch's own up, so that once it is drawn the revolve works; for now it says to draw.
        var (s, result) = await AfterSketch(null, "op.revolve");
        Assert.Equal(AxisValue.Named("Y"), Axis(s).Value);
        Assert.Equal("swarf.no-faces", Assert.IsType<ErrorValue>(result).Code);
    }

    [Fact]
    public void Where_the_sketch_isnt_known_yet_the_default_stands()
    {
        var s = Commands.AddNode(Commands.AddNode(AppState.Empty, Registry, Flow.Sketch), Registry, "op.revolve");
        Assert.Equal(AxisValue.Named("Z"), Axis(s).Value);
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
