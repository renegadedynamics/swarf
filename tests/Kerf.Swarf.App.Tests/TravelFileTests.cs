using System.Security.Cryptography;
using System.Text;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A changed selection travelling (C14, C24, 2 December 2026) is said, never saved: what a file holds and what a model's
/// C# says are as they were before it travelled. The figures were taken on b79924bc, before the change, so a later change
/// that let a warning into the file, or moved what the export writes, fails here (no fix after 1.0 may change a saved
/// model's results, and none should change its file).
/// </summary>
public sealed class TravelFileTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // SHA-256 of the file as written and of the C# as exported with the results Swarf showed, each with its line endings
    // made "\n" first, so Windows' "\r\n" gives the same figure.
    // Written again on 3 December 2026 (fix/every-call-checked): the files are at draft 35, and the code that checks a
    // selection carries Swarf's Expectation, which no longer holds a pass (C14: each pass remembers its own); nothing of a
    // travelling warning reaches either, as before.
    private static readonly Dictionary<string, (string File, string Code)> AtB79924bc = new(StringComparer.Ordinal)
    {
        ["bracket"] = ("F5A950B3182674B4", "98120278E9E288F5"),
        ["constrained-link"] = ("EB935230BD69EC42", "D982E2093ABDFAF8"),
        ["enclosure, the box 30 → 40 tall"] = ("", "DEAAA10998B4C184"),
        ["flange, the bolt holes suppressed"] = ("", "FA7CAA84E74526C3"),
        ["hole-plate"] = ("72DDB46348FD0EC9", "686C2FE309547E92"),
        ["sketched-link"] = ("72BCE8951C0FF6E2", "578A847758B62ED2"),
        ["spacer"] = ("2AB42900D30C36D8", "B8780F5B1E8E2A52"),
    };

    [Fact]
    public async Task Nothing_of_a_travelling_warning_reaches_the_file_or_the_code()
    {
        var found = new SortedDictionary<string, (string File, string Code)>(StringComparer.Ordinal);
        foreach (var name in new[] { "bracket", "hole-plate", "spacer", "sketched-link", "constrained-link" })
        {
            var path = Path.Combine(Root(), name + ".swarf");
            var graph = GraphFile.Read(await File.ReadAllTextAsync(path, Token));
            found[name] = await Figures(graph);
        }

        // Models whose selection changed after an early edit, so warnings travel from it. Their nodes' ids are made afresh
        // each run, so their files can't be held to a figure: each is written as it was before it was worked out, holds
        // nothing of what was said, and its code, which names no id, is held to b79924bc's.
        foreach (var (model, label) in new (EarlyModel, string)[]
                 {
                     (new Enclosure(), "the box 30 → 40 tall"),
                     (new Flange(), "the bolt holes suppressed"),
                 })
        {
            var evaluator = new Evaluator();
            var start = await Selectors.Filled(model.Build(model.Start), evaluator, Token);
            var edit = model.Edits().Single(e => e.Label == label);
            var edited = await Selectors.Filled(edit.Apply(start), evaluator, Token);
            var before = GraphFile.Write(edited);
            var results = await evaluator.Evaluate(edited, Token);
            Assert.Contains(results.Values, v => v.Warnings.Any(w => w.Code == Core.Operations.BuiltIn.SelectionChanged));
            Assert.Equal(before, GraphFile.Write(edited));
            Assert.Equal(before, GraphFile.Write(GraphFile.Read(before)));
            Assert.DoesNotContain("selection changed", before, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("now selects", before, StringComparison.Ordinal);
            found[$"{model.Name}, {label}"] = ("", Hash(CSharpExport.Export(edited)));
        }

        var said = string.Join("\n", found.Select(f => $"[\"{f.Key}\"] = (\"{f.Value.File}\", \"{f.Value.Code}\"),"));
        Assert.True(AtB79924bc.Count == found.Count && found.All(f => AtB79924bc.TryGetValue(f.Key, out var was) && was == f.Value),
            $"The files or the code differ from b79924bc's:\n{said}");
    }

    private static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "files", "4");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("No tests/files/4 folder above the tests.");
    }

    private static async Task<(string File, string Code)> Figures(Graph graph)
    {
        var results = await new Evaluator().Evaluate(graph, Token);
        return (Hash(GraphFile.Write(graph)), Hash(CSharpExport.Export(graph, results: results)));
    }

    private static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n", StringComparison.Ordinal))))[..16];
}
