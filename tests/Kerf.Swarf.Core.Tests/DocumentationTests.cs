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
        static bool Of(string where, string operation) => where == operation || where.StartsWith(operation + ":", StringComparison.Ordinal);
        var citing = Shown().Where(d => Regex.IsMatch(d.Text, @"\bC\d+\b")).ToList();
        var cited = citing.Where(d => !pending.Any(p => Of(d.Where, p))).Select(d => $"{d.Where}: \"{d.Text}\"").ToList();
        Assert.True(cited.Count == 0, $"{cited.Count} cite a convention:\n" + string.Join("\n", cited));

        // An operation left out that no longer cites one must come off the list, so the list can't outlive its reason.
        var mended = pending.Where(p => !citing.Any(d => Of(d.Where, p))).ToList();
        Assert.True(mended.Count == 0, $"{string.Join(" and ", mended)} no longer cite a convention: take them out of the pending list.");
    }

    [Fact]
    public void No_text_a_maker_reads_names_an_operation_or_a_word_that_has_gone()
    {
        // An id written out (sketch.place) must be one the registry has: any word with an id's prefix, a dot and a
        // name is taken for one, as the prefixes are the registry's own (a group's path, bracket.width, has none).
        var ids = Registry.Default.All.Select(op => op.Id).ToHashSet(StringComparer.Ordinal);
        var prefixes = ids.Select(id => id.Split('.')[0]).ToHashSet(StringComparer.Ordinal);
        var unknown = Shown()
            .SelectMany(d => Regex.Matches(d.Text, @"\b(?<prefix>[a-z]+)\.[a-z][a-z-]*\b").Where(m => prefixes.Contains(m.Groups["prefix"].Value))
                .Where(m => !ids.Contains(m.Value)).Select(m => $"{d.Where}: {m.Value}, which isn't an operation"));

        // Display names can't be checked so: "Cut" and "Count" are words too. What can be is that no text uses a name or
        // a word the glossary at the top of docs/conventions.md has retired, once the names still in use that hold one
        // (Union all, Offset plane) are taken out.
        var names = Registry.Default.All.Select(op => op.DisplayName).OrderByDescending(n => n.Length).ToList();
        string[] retired =
        [
            @"\bunion\b", @"\bobjects?\b", @"\boutlines?\b", @"\bplace on\b", @"\bconstrained sketch\b", @"\boffset\b",
            @"\b(node|row) above\b", @"\bstarts from\b", @"\bsheets?\b", @"\bproperties\b", @"\bfingerprints?\b",
        ];
        var gone = Shown()
            .Select(d => (d.Where, d.Text, Left: names.Aggregate(d.Text, (t, n) => Regex.Replace(t, $@"\b{Regex.Escape(n)}\b", "", RegexOptions.IgnoreCase))))
            .SelectMany(d => retired.Where(r => Regex.IsMatch(d.Left, r, RegexOptions.IgnoreCase)).Select(r => $"{d.Where}: \"{d.Text}\" uses a retired word ({r})"));

        var wrong = unknown.Concat(gone).ToList();
        Assert.True(wrong.Count == 0, $"{wrong.Count} name what isn't there:\n" + string.Join("\n", wrong));
    }
}
