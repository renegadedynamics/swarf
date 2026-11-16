using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>The example sheets the app opens and the guide's tutorials end with: each evaluates with no error or warning,
/// and the parametric spacer's volume, worked by hand, follows its inputs.</summary>
public sealed class ExampleTests
{
    public static TheoryData<string> Names => ["Bracket", "SketchedLink", "ConstrainedLink", "HolePlate", "Spacer"];

    private static Sheet Example(string name) => name switch
    {
        "Bracket" => Examples.Bracket(),
        "SketchedLink" => Examples.SketchedLink(),
        "ConstrainedLink" => Examples.ConstrainedLink(),
        "HolePlate" => Examples.HolePlate(),
        _ => Examples.Spacer(),
    };

    [Theory]
    [MemberData(nameof(Names))]
    public async Task An_example_evaluates_with_nothing_to_fix(string name)
    {
        var sheet = Example(name);
        var results = await new Evaluator().Evaluate(sheet, TestContext.Current.CancellationToken);
        foreach (var (id, value) in results)
        {
            Assert.False(value is ErrorValue, $"{name}, row {id.Value}: {value.Summary}");
            Assert.True(value.Warnings.Count == 0, $"{name}, row {id.Value}: {string.Join(" ", value.Warnings)}");
        }

        Assert.IsType<PartValue>(results[sheet.Rows[^1].Id]);
    }

    [Fact]
    public async Task The_spacer_follows_its_inputs()
    {
        // 60 × 30 × 5, its four upright corners rounded to 4 (each takes 16 − 4π mm² off the plan), an 8 mm hole (16π):
        // 9000 − 4 × (16 − 4π) × 5 − 16π × 5 = 9000 − 320 = 8680 mm³, the π terms cancelling.
        var s = AppState.Empty with { Sheet = Examples.Spacer() };
        var spacer = s.Sheet.Rows[^1].Id;
        var results = await new Evaluator().Evaluate(s.Sheet, TestContext.Current.CancellationToken);
        Assert.Equal(8680, Assert.IsType<PartValue>(results[spacer]).Part.Volume, 6);

        // The length 100: everything follows, 100 × 30 × 5 − 320.
        var length = s.Sheet.Rows[0].Block("properties")!.Rows.Single(r => r.Name == "length");
        s = Commands.SetArgument(s, length.Id, "value", new Literal(new NumberValue(100, Dimension.Length)));
        results = await new Evaluator().Evaluate(s.Sheet, TestContext.Current.CancellationToken);
        Assert.Equal(14680, Assert.IsType<PartValue>(results[spacer]).Part.Volume, 6);
    }
}
