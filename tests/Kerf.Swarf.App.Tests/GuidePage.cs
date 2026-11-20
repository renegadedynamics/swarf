using System.Globalization;
using System.Text.RegularExpressions;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A page of the user guide (site/src/content/docs), read as a test follows it, so that the page and the code are checked
/// against each other rather than against a copy of the page typed into a test. What can be found mechanically is: every
/// area and volume the page states (a number followed by mm² or mm³), every node it points to by number ("(node 2)"),
/// and every degree of freedom it quotes ("Not fully constrained: 1 degree of freedom left"). A test reaches each, in
/// order, from what Swarf works out, and <see cref="Done"/> fails if the page states one the test didn't reach, or the
/// test reached one the page doesn't state. A claim in prose can't be found that way, so the test names its sentence
/// (<see cref="States"/>), built where it can be from what Swarf works out, and fails if the sentence is no longer on
/// the page.
/// </summary>
internal sealed partial class GuidePage
{
    private readonly List<string> _figures = [], _nodes = [], _freedoms = [];

    public GuidePage(string path)
    {
        Path = path;
        Markdown = File.ReadAllText(System.IO.Path.Combine(Root, "site", "src", "content", "docs", path + ".md"));
        // The words as a reader reads them: no bold, italics or code marks, and one space wherever the source wraps.
        Text = Spaces().Replace(Markdown.Replace("**", "", StringComparison.Ordinal).Replace("`", "", StringComparison.Ordinal).Replace("*", "", StringComparison.Ordinal), " ");
    }

    /// <summary>The page's path under the guide's docs, without .md: "tutorials/a-bracket".</summary>
    public string Path { get; }

    public string Markdown { get; }

    /// <summary>The page as plain words, on one line.</summary>
    public string Text { get; }

    /// <summary>The repository's root: the folder holding Swarf.slnx, above the tests' build output.</summary>
    public static string Root { get; } = FindRoot();

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(System.IO.Path.Combine(dir.FullName, "Swarf.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("The repository's root (Swarf.slnx) isn't above the tests.");
    }

    /// <summary>An area or a volume Swarf worked out, as the page writes it: rounded, with a thousands comma.</summary>
    public void Figure(double value, string unit) =>
        _figures.Add($"{Math.Round(value).ToString("N0", CultureInfo.InvariantCulture)} {unit}");

    /// <summary>The node, by its place in the graph from 1, that the page points to next.</summary>
    public void Node(int number) => _nodes.Add(number.ToString(CultureInfo.InvariantCulture));

    /// <summary>A sketch's warning, which the page quotes as far as "left".</summary>
    public void Freedom(string warning)
    {
        var m = FreedomText().Match(warning);
        Assert.True(m.Success, $"Swarf's warning \"{warning}\" doesn't say how many degrees of freedom are left.");
        _freedoms.Add(m.Value);
    }

    /// <summary>A sentence the page says, which the caller has just checked; fails if the page no longer says it.</summary>
    public void States(string sentence) =>
        Assert.True(Text.Contains(sentence, StringComparison.Ordinal), $"{Path} no longer says \"{sentence}\", which the test checks.");

    /// <summary>Fails unless the test reached exactly the figures, node numbers and degrees of freedom the page states, in
    /// the page's order.</summary>
    public void Done()
    {
        Same("area or volume", [.. Figures().Matches(Text).Select(m => m.Value)], _figures);
        Same("node number", [.. Nodes().Matches(Text).Select(m => m.Groups[1].Value)], _nodes);
        Same("degrees of freedom", [.. FreedomText().Matches(Text).Select(m => m.Value)], _freedoms);
    }

    private void Same(string what, List<string> stated, List<string> reached) =>
        Assert.True(stated.SequenceEqual(reached, StringComparer.Ordinal),
            $"{Path} states each {what} [{string.Join("; ", stated)}], and following it reaches [{string.Join("; ", reached)}].");

    /// <summary>
    /// The page's pictures of Swarf's screen (assets/generated/screens), each with the point in the page it shows: the
    /// numbered step it follows ("5"), or "example" where the page has opened one of the palette's examples since its
    /// last step.
    /// </summary>
    public IReadOnlyList<(string Scene, string After)> Pictures()
    {
        var pictures = new List<(string, string)>();
        string? after = null;
        foreach (var line in Markdown.Split('\n'))
        {
            if (Step().Match(line) is { Success: true } step)
            {
                after = step.Groups[1].Value;
            }
            else if (line.StartsWith("Open the palette's **Example", StringComparison.Ordinal))
            {
                after = "example";
            }
            else if (Picture().Match(line) is { Success: true } picture)
            {
                pictures.Add((picture.Groups[1].Value, after ?? throw new Xunit.Sdk.XunitException($"{Path} has the picture {picture.Groups[1].Value} before any step.")));
            }
        }

        return pictures;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    // A number straight before mm² or mm³, as the pages write areas and volumes ("32,000 mm³", "1,314 mm²").
    [GeneratedRegex(@"(?<![\d,.])\d{1,3}(?:,\d{3})*(?:\.\d+)? mm[²³]")]
    private static partial Regex Figures();

    [GeneratedRegex(@"\(node (\d+)\)")]
    private static partial Regex Nodes();

    [GeneratedRegex(@"Not fully constrained: \d+ degrees? of freedom left")]
    private static partial Regex FreedomText();

    [GeneratedRegex(@"^\s*(\d+)\.\s")]
    private static partial Regex Step();

    [GeneratedRegex(@"!\[[^\]]*\]\([^)]*screens/([a-z0-9-]+)\.png\)")]
    private static partial Regex Picture();
}
