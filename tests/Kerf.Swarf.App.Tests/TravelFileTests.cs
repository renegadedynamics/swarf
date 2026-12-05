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
    // travelling warning reaches either, as before. The code's figures moved again that day (kerf/offline-18) as the
    // exported code gained the box seam (C32), its text only: what each program builds is as it was.
    // constrained-link's code figure moved again on 3 December 2026 (feat/export-checks-each-call): its header lost the
    // blanket line "None of its selections remembers …" (it has no selector; its sketch's model edges read Edges()), as a
    // selection that remembers nothing is now said beside its own statement and warned as the program runs (C9). Its
    // text only: the program is otherwise as it was.
    // Every code figure moved again in that branch's review: Warned keeps what it is told with the flow of the work, not per
    // thread, and Expectation.Checked refuses a selection of nothing as the node does (swarf.selects-nothing, C9). The files
    // are as they were. The file figures moved on 4 December 2026 (feat/stl-units) with the draft alone, 35 to 36: no
    // example holds an Import mesh, and every code figure is as it was. Again with the draft alone, 36 to 37
    // (feat/pick-by-keys-d, a sketch's own axes): no example names one. Five code figures moved on 4 December 2026
    // (kerf/offline-19), the programs carrying the box seam, which reads Kerf's box as a result and says what is known
    // (C32, amended); the files are as they were. Text only. The file figures moved again with the draft alone, 37 to 38
    // (feat/sketch-copies-in-the-solve, a line pattern's driven spacing): no example holds a pattern in a sketch, and every
    // code figure is as it was. The enclosure's code figure moved on 4 December 2026 (fix/trimmed-browser-publish): its
    // program carries KerfFaults, whose text gained how it reads the frames in a trimmed or ahead-of-time build
    // (DiagnosticMethodInfo, "whose fault can't be told"); a desktop's answers, and what the program builds, are as they
    // were. Text only. The file figures moved again with the draft alone, 38 to 39 (feat/freecad-documents, Import
    // FreeCAD): no example imports a FreeCAD document, and every code figure is as it was.
    private static readonly Dictionary<string, (string File, string Code)> AtB79924bc = new(StringComparer.Ordinal)
    {
        ["bracket"] = ("2E19878A856A0BB7", "D14034C1C5146E7E"),
        ["constrained-link"] = ("4868D5322838EC2D", "6D91571227FF63A6"),
        ["enclosure, the box 30 → 40 tall"] = ("", "3741411D707B9E17"),
        ["flange, the bolt holes suppressed"] = ("", "425EDB2087F96C05"),
        ["hole-plate"] = ("271681622E0CE613", "FFDDF1FEB57D9726"),
        ["sketched-link"] = ("D594243C5B0E3BD1", "EC8C909298452E5B"),
        ["spacer"] = ("1318EA51B1C2CAD3", "B4C7B420BB7579D8"),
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

        // Shown apart from the figures written again (the code review): each file is b79924bc's but for its draft, and each
        // code is b79924bc's but for Swarf's Expectation it carries (checked once on 3 December 2026 with Expectation as
        // it was: every code figure that carries it came back as b79924bc's, and those that don't are b79924bc's as they
        // stand), so the code without it is held to its own figure.
        var stripped = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in new[] { "bracket", "hole-plate", "spacer", "sketched-link", "constrained-link" })
        {
            var graph = GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(Root(), name + ".swarf"), Token));
            Assert.Equal(Before[name], Hash(GraphFile.Write(graph).Replace($"\"draft\": {GraphFile.Draft}", "\"draft\": 34", StringComparison.Ordinal)));
            var results = await new Evaluator().Evaluate(graph, Token);
            var code = CSharpExport.Export(graph, results: results);
            stripped[name] = Hash(Without(code));
        }

        Assert.True(stripped.All(p => WithoutExpectation[p.Key] == p.Value), "Without Expectation: " + string.Join(", ", stripped.Select(p => $"[\"{p.Key}\"] = \"{p.Value}\"")));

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

    // b79924bc's file figures, before draft 35.
    private static readonly Dictionary<string, string> Before = new(StringComparer.Ordinal)
    {
        ["bracket"] = "9D6A693830B39A23", ["constrained-link"] = "FCBE76D46F4B174D", ["hole-plate"] = "F8E0870B79A89C13",
        ["sketched-link"] = "00900CAB37BE3D21", ["spacer"] = "B56A11F5D0A6F600",
    };

    // The code's figures without the Expectation class it carries (Without). After kerf/offline-18 (the box seam, C32),
    // 64f5cedf's code without it, worked out there on 3 December 2026: equal, figure for figure. All five moved again that
    // day (feat/export-checks-each-call, its review): Warned, which every program here carries, keeps what it is told with
    // the flow of the work rather than per thread (C9), and constrained-link's header lost a line (above). Text only.
    // Bracket, sketched-link and spacer moved again on 4 December 2026 (kerf/offline-19): the box seam their programs
    // carry reads Kerf's box as a result and says what is known (C32, amended). Text only.
    private static readonly Dictionary<string, string> WithoutExpectation = new(StringComparer.Ordinal)
    {
        ["bracket"] = "B8C1E70478FA8D02", ["constrained-link"] = "6D91571227FF63A6", ["hole-plate"] = "FFDDF1FEB57D9726",
        ["sketched-link"] = "2B6310DB445CB43D", ["spacer"] = "A50B6C73507FE290",
    };

    // The exported code without the class that carries Swarf's Expectation (ExportedSource.Nested's "Selections"), where it
    // has one.
    private static string Without(string code)
    {
        var at = code.IndexOf("    private static class Selections", StringComparison.Ordinal);
        if (at < 0)
        {
            return code;
        }

        var from = code.LastIndexOf("\n    /// <summary>", at, StringComparison.Ordinal);
        var to = code.IndexOf("\n    }\n", at, StringComparison.Ordinal) + "\n    }\n".Length;
        return code[..from] + code[to..];
    }

    private static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n", StringComparison.Ordinal))))[..16];
}
