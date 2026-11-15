using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>Close with an outline that isn't one loop (C20): Kerf's MakeFace would quietly leave segments out (Kerf
/// request 8), so Close must say so rather than show a smaller face as right.</summary>
public sealed class CloseTailTests
{
    [Fact]
    public async Task An_outline_with_a_tail_is_an_error_not_a_smaller_face()
    {
        // A triangle that comes back to its start, then carries on: Kerf alone gives the triangle, 100 mm², and no word.
        var sheet = Sheet.Of(
            Row("outline.line", ("from", Vector(0, 0, 0)), ("to", Vector(20, 0, 0))),
            Row("outline.line-to", ("outline", Up), ("to", Vector(20, 10, 0))),
            Row("outline.line-to", ("outline", Up), ("to", Vector(0, 0, 0))),
            Row("outline.line-to", ("outline", Up), ("to", Vector(-5, 0, 0))),
            Row("outline.close", ("outline", Up)));
        var result = (await new Evaluator().Evaluate(sheet, TestContext.Current.CancellationToken))[sheet.Rows[^1].Id];
        var error = Assert.IsType<ErrorValue>(result);
        Assert.Equal("swarf.segments-left-out", error.Code);
        Assert.Contains("2 of its 5 segments", error.Message);
    }
}
