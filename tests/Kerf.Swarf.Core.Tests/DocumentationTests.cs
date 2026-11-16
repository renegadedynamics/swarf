using Kerf.Swarf.Core.Operations;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Every operation and every parameter says what it is (docs/user-guide.md: one source for each fact). The palette, the
/// inspector, the command line, the assistants and the guide's reference pages all read these descriptions, so a new
/// operation or parameter without one fails here rather than leaving a gap in each.
/// </summary>
public sealed class DocumentationTests
{
    private static IEnumerable<(Operation Op, Parameter? Parameter)> Described() =>
        Registry.Default.All.SelectMany(op => op.Parameters.Select(p => (op, (Parameter?)p)).Prepend((op, null)));

    [Fact]
    public void Every_operation_and_parameter_has_a_description()
    {
        var missing = Described()
            .Where(d => string.IsNullOrWhiteSpace(d.Parameter is null ? d.Op.Documentation : d.Parameter.Documentation))
            .Select(d => d.Parameter is null ? d.Op.Id : $"{d.Op.Id}: {d.Parameter.Name}")
            .ToList();
        Assert.True(missing.Count == 0, $"{missing.Count} without a description:\n" + string.Join("\n", missing));
    }

    [Fact]
    public void Descriptions_are_sentences()
    {
        // A capital at the start and a full stop at the end: they're shown as text, and read aloud by screen readers.
        var unfinished = Described()
            .Select(d => (Where: d.Parameter is null ? d.Op.Id : $"{d.Op.Id}: {d.Parameter.Name}",
                          Text: (d.Parameter is null ? d.Op.Documentation : d.Parameter.Documentation).Trim()))
            .Where(d => d.Text.Length > 0 && (!char.IsUpper(d.Text[0]) || !(d.Text.EndsWith('.') || d.Text.EndsWith(')'))))
            .Select(d => $"{d.Where}: \"{d.Text}\"")
            .ToList();
        Assert.True(unfinished.Count == 0, $"{unfinished.Count} not a sentence:\n" + string.Join("\n", unfinished));
    }
}
