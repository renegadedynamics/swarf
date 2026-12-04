using System.Text.RegularExpressions;
using Kerf.Swarf.Cli;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// Every option a document shows a <c>swarf</c> command with is one that command takes: the command line refuses any
/// other (an ignored <c>--unit in</c> once read an STL in millimetres), so an example a maker or an assistant copies must
/// work. Read from the guide, docs/, the skill and the command line's own usage.
/// </summary>
public sealed partial class DocumentedOptionsTests
{
    private static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Swarf.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("The repository's root (Swarf.slnx) isn't above the tests.");
    }

    // A command as written: "swarf", its name, and what follows up to the end of its code span or line.
    [GeneratedRegex(@"\bswarf ([a-z][a-z-]*)\b([^`\r\n]*)")]
    private static partial Regex Example();

    [GeneratedRegex(@"(?<![\w-])--([a-z][a-z-]*)")]
    private static partial Regex Option();

    [Fact]
    public void Every_documented_option_is_one_its_command_takes()
    {
        var root = Root();
        var texts = new[] { "docs", "skills", Path.Combine("site", "src", "content", "docs") }
            .Select(d => Path.Combine(root, d)).Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*.md", SearchOption.AllDirectories))
            .Order(StringComparer.Ordinal)
            .Select(f => (Path.GetRelativePath(root, f), File.ReadAllText(f)))
            .Append(("the command line's usage", Program.Usage));
        var wrong = new List<string>();
        var checkedCount = 0;
        foreach (var (name, text) in texts)
        {
            foreach (Match m in Example().Matches(text))
            {
                var command = m.Groups[1].Value;
                foreach (Match o in Option().Matches(m.Groups[2].Value))
                {
                    if (Program.Takes(command, o.Groups[1].Value) is not { } takes)
                    {
                        continue; // not a command (swarf mcp, prose)
                    }

                    checkedCount++;
                    if (!takes)
                    {
                        wrong.Add($"{name}: swarf {command} … --{o.Groups[1].Value}");
                    }
                }
            }
        }

        Assert.True(checkedCount > 10, $"Only {checkedCount} documented options were found: the reading is broken.");
        Assert.True(wrong.Count == 0, "Documented options the command refuses:\n" + string.Join("\n", wrong.Distinct()));
    }
}
