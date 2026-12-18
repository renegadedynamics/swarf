using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// What the MCP server tells an assistant when a tool call fails past every other catch: a bug in Kerf as Kerf's, as the
/// store's boundary says it (C10; the second review of <c>kerf/offline-21</c>, N6), and anything else as Swarf failing.
/// </summary>
public sealed class McpFaultWordsTests
{
    [Fact]
    public void A_bug_in_Kerf_is_told_to_an_assistant_as_Kerfs_not_as_Swarf_failing()
    {
        const string Kerfs = "because of a fault in Kerf, the modelling library Swarf is built on (a bug in Kerf), not in the request";

        Assert.Contains(Kerfs, McpTools.Failed(new Core.KerfFaulted("a pick's box", [], asked: true)), StringComparison.Ordinal);
        // Raw, as Kerf marks it (a failed result holding kerf.engine-fault, read: from Kerf 0.12, its decision 3370), and in a
        // task's AggregateException.
        Assert.Contains(Kerfs, McpTools.Failed(Assert.ThrowsAny<Exception>(() => _ = Kerf.Result<int>.Failure(Kerf.Diagnostic.Error(Kerf.DiagnosticCode.EngineFault, "A planted fault.")).Value)), StringComparison.Ordinal);
        Assert.Contains(Kerfs, McpTools.Failed(new AggregateException(new Core.KerfFaulted("a pick's box", [], asked: true))), StringComparison.Ordinal);

        var ours = McpTools.Failed(new InvalidOperationException("Swarf's own."));
        Assert.StartsWith("Swarf failed: InvalidOperationException: Swarf's own.", ours, StringComparison.Ordinal);
        Assert.DoesNotContain("Kerf", ours, StringComparison.Ordinal);
    }
}
