using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>The starter sketches (docs/sketch-nodes.md, part 3): each fully constrained, centred, its sizes named
/// dimensions, and the area worked out by hand.</summary>
public sealed class StarterTests
{
    public static TheoryData<string, double> Starters() => new()
    {
        { Sketching.Starters.Rectangle(), 40 * 20 },
        { Sketching.Starters.Circle(), Math.PI * 10 * 10 },
        { Sketching.Starters.Polygon(6), 3 * Math.Sqrt(3) / 2 * 20 * 20 },
        { Sketching.Starters.Polygon(3), 3 * Math.Sqrt(3) / 4 * 20 * 20 },
        { Sketching.Starters.Polygon(8), 2 * Math.Sqrt(2) * 20 * 20 },
        { Sketching.Starters.Slot(), 40 * 16 + Math.PI * 8 * 8 },
        { Sketching.Starters.RoundedRectangle(), 40 * 20 - (4 - Math.PI) * 4 * 4 },
        { Sketching.Starters.Trapezoid(), (40 + 24) / 2.0 * 20 },
        { Sketching.Starters.Trapezoid(10, 35, 8), (10 + 35) / 2.0 * 8 },
        { Sketching.Starters.Trapezoid(30, 30, 12), 30 * 12 },
    };

    [Theory]
    [MemberData(nameof(Starters))]
    public async Task Each_starter_is_fully_constrained_centred_and_the_right_size(string drawing, double area)
    {
        var sketch = SketchNodes.Create(drawing);
        var results = await new Evaluator().Evaluate(Graph.Of(sketch), TestContext.Current.CancellationToken);
        var value = results[sketch.Id];
        Assert.True(value is SketchValue, value.ToString());
        Assert.Empty(value.Warnings);
        var k = ((SketchValue)value).Sketch;
        Assert.Equal(area, k.Area, 6);
        var box = k.Bounds().Value;
        Assert.Equal(0, (box.Minimum.X + box.Maximum.X) / 2, 6);
    }
}
