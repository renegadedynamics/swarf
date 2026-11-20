using System.Text.RegularExpressions;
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

    /// <summary>Every text a maker reads about an operation, with where it is: its name and description, and each
    /// parameter's name, description and choices.</summary>
    private static IEnumerable<(string Where, string Text)> Shown() =>
        Registry.Default.All.SelectMany(op =>
            new[] { (op.Id, op.DisplayName), (op.Id, op.Documentation) }.Concat(op.Parameters.SelectMany(p =>
                new[] { ($"{op.Id}: {p.Name}", p.DisplayName), ($"{op.Id}: {p.Name}", p.Documentation) }
                    .Concat((p.Choices ?? []).Select(c => ($"{op.Id}: {p.Name}: {c.Key}", c.Name))))));

    [Fact]
    public void No_text_a_maker_reads_cites_a_convention()
    {
        // "(C8)" points into docs/conventions.md, which only someone working on Swarf reads: to a maker it's noise. The
        // code's comments keep the codes, where they help.
        // For now the Edges and Faces selectors are left out: their "Selected when made" still says "(C14)", and they are
        // being rewritten in a change of their own, which is to fix that and take them out of this list.
        string[] pending = ["select.edges", "select.faces"];
        var cited = Shown().Where(d => !pending.Any(p => d.Where == p || d.Where.StartsWith(p + ":", StringComparison.Ordinal)))
            .Where(d => Regex.IsMatch(d.Text, @"\bC\d+\b")).Select(d => $"{d.Where}: \"{d.Text}\"").ToList();
        Assert.True(cited.Count == 0, $"{cited.Count} cite a convention:\n" + string.Join("\n", cited));
    }
}
