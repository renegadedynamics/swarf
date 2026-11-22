using System.Reflection;
using System.Runtime.Loader;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The exported C# with a step off builds what the graph gives (D2 of docs/format-4.md, "Suppress"), for every kept file
/// and every node in it that can be suppressed: the same solid (volume and solids), the same sketch, the same number, or
/// a refusal where the graph fails. All of one run's code is compiled at once, each in a namespace of its own. The
/// ordinary run takes the kept files of suppressed forms and every eighth of the rest; <c>SWARF_EXPORT_ALL=1</c> takes
/// every kept file. A file whose own export can't be written, or whose export with nothing off already differs from its
/// graph, is passed over: that is the export's own fault, not a step off.
/// </summary>
public sealed class SuppressExportSweepTests(ITestOutputHelper output)
{
    public const string AllSwitch = "SWARF_EXPORT_ALL";

    private static readonly CancellationToken Token = TestContext.Current.CancellationToken;

    private sealed record Case(string File, string Off, string Code, Value? Expected);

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

    // The graph's result as the export's Build gives it: its last node not off with nothing, as what it hands on.
    private static Value? Expected(Graph graph, IReadOnlyDictionary<NodeId, Value> results) =>
        graph.Nodes.LastOrDefault(n => results[n.Id] is not OffValue { Passed: null }) is { } last ? OffValue.Shown(results[last.Id]) : null;

    [Fact]
    public async Task Each_step_off_the_exported_code_builds_what_the_graph_gives()
    {
        var root = Root();
        var all = Environment.GetEnvironmentVariable(AllSwitch) == "1";
        var files = Directory.EnumerateFiles(root, "*.swarf", SearchOption.AllDirectories)
            .Select(p => Path.GetRelativePath(root, p).Replace(Path.DirectorySeparatorChar, '/'))
            .Order(StringComparer.Ordinal).ToList();
        files = all ? files : [.. files.Where((f, i) => f.StartsWith("suppressed/", StringComparison.Ordinal) || i % 8 == 0)];

        var cases = new List<Case>();
        var refusals = new List<string>();
        foreach (var file in files)
        {
            var graph = GraphFile.Read(File.ReadAllText(Path.Combine(root, file)));
            var evaluator = new Evaluator();
            string code;
            try
            {
                code = CSharpExport.Export(graph);
            }
            catch (ExportException)
            {
                continue; // the export can't follow this file at all
            }

            cases.Add(new Case(file, "nothing", code, Expected(graph, await evaluator.Evaluate(graph, Token))));
            foreach (var node in graph.EveryNode().Where(n => HandingOn.CanSuppress(graph, n.Id)).ToList())
            {
                var off = graph.Replace(node with { Suppressed = !node.Suppressed });
                var results = await evaluator.Evaluate(off, Token);
                var label = $"{node.Name ?? node.Operation} {(node.Suppressed ? "on" : "off")}";
                var expected = Expected(off, results);
                try
                {
                    cases.Add(new Case(file, label, CSharpExport.Export(off), expected));
                }
                catch (ExportException e)
                {
                    // Every node off with nothing is said, by the export and the graph alike; anything else is a refusal
                    // that only the step off brought on.
                    // A refusal where the graph fails too (a Move of a group whose every shape is off) is the same answer.
                    if (expected is not (null or ErrorValue) || (expected is null && !e.Message.Contains("every node here is off", StringComparison.Ordinal)))
                    {
                        refusals.Add($"{file}, {label}: refused: {e.Message}");
                    }
                }
            }
        }

        var built = Build(cases);
        var baseline = new Dictionary<string, bool>(StringComparer.Ordinal);
        var failures = new List<string>(refusals);
        var compared = 0;
        var knownOpen = 0;
        for (var i = 0; i < cases.Count; i++)
        {
            var c = cases[i];
            var same = Same(c.Expected, built[i], out var why) && built[i] is not InvalidProgramException;
            why = built[i] is InvalidProgramException notBuilt ? notBuilt.Message : why;
            if (c.Off == "nothing")
            {
                baseline[c.File] = same;
                continue;
            }

            if (!baseline.GetValueOrDefault(c.File))
            {
                continue; // its export differs from its graph with nothing off: the export's own fault
            }

            compared++;
            // An Intersect Swarf calls empty is a Part in the exported code (an older fault of the export's Booleans,
            // recorded under the roadmap's known faults): counted, and left to its own lane.
            if (!same && c.Expected is ErrorValue { Code: Operations.BuiltIn.EmptyIntersection })
            {
                knownOpen++;
                continue;
            }

            if (!same)
            {
                failures.Add($"{c.File}, {c.Off}: {why}");
            }
        }

        output.WriteLine($"{files.Count} kept files, {compared} steps off compared by building their exported code; " +
                         $"{knownOpen} an empty intersection the code doesn't refuse; {failures.Count} failures.");
        Assert.True(failures.Count == 0, $"{failures.Count} of {compared}:\n{string.Join("\n", failures.Take(20))}");
    }

    // What each case's Build gives: its value, or what it threw, in one compilation of all of them.
    private static List<object?> Build(List<Case> cases)
    {
        var trees = cases.Select((c, i) => CSharpSyntaxTree.ParseText(
            c.Code.Replace("public static class Model", $"namespace Sweep{i}\n{{\npublic static class Model", StringComparison.Ordinal) + "\n}\n",
            new CSharpParseOptions(LanguageVersion.Latest))).ToList();
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(p => MetadataReference.CreateFromFile(p));
        var compilation = CSharpCompilation.Create($"Sweep{Guid.NewGuid():N}", trees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        // Code that doesn't compile is that case's answer, a fault of its own: taken out, and the rest compiled again.
        var broken = new Dictionary<int, string>();
        using var stream = new MemoryStream();
        while (true)
        {
            stream.SetLength(0);
            var emitted = compilation.Emit(stream);
            if (emitted.Success)
            {
                break;
            }

            foreach (var error in emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error))
            {
                var tree = error.Location.SourceTree;
                var at = trees.FindIndex(t => ReferenceEquals(t, tree));
                if (at >= 0 && !broken.ContainsKey(at))
                {
                    broken[at] = $"doesn't compile: {error.GetMessage(System.Globalization.CultureInfo.InvariantCulture)}";
                    compilation = compilation.RemoveSyntaxTrees(trees[at]);
                }
            }
        }

        stream.Position = 0;
        var assembly = AssemblyLoadContext.Default.LoadFromStream(stream);
        var built = new List<object?>();
        for (var i = 0; i < cases.Count; i++)
        {
            if (broken.TryGetValue(i, out var fault))
            {
                built.Add(new InvalidProgramException(fault));
                continue;
            }

            var build = assembly.GetType($"Sweep{i}.Model")!.GetMethod("Build", BindingFlags.Public | BindingFlags.Static)!;
            try
            {
                built.Add(build.Invoke(null, BindingFlags.OptionalParamBinding, null, [.. build.GetParameters().Select(_ => Type.Missing)], null));
            }
            catch (TargetInvocationException e)
            {
                built.Add(e.InnerException ?? e);
            }
        }

        return built;
    }

    private static bool Same(Value? expected, object? built, out string why)
    {
        static bool Close(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)));
        why = "";
        switch (expected)
        {
            case PartValue p when built is Part part:
                why = $"the graph gives {p.Part.Volume} mm³ in {p.Part.Solids().Count} solids, the code {part.Volume} in {part.Solids().Count}";
                return Close(p.Part.Volume, part.Volume) && p.Part.Solids().Count == part.Solids().Count;
            case SketchValue k when built is Sketch sketch:
                why = $"the graph gives a sketch of {k.Sketch.Area} mm², the code {sketch.Area}";
                return Close(k.Sketch.Area, sketch.Area);
            case NumberValue n when built is double d:
                why = $"the graph gives {n.Number}, the code {d}";
                return Close(n.Number, d);
            case ErrorValue e:
                why = $"the graph fails ({e.Code}), the code gives {built}";
                return built is Exception;
            case null:
                why = "the graph gives nothing";
                return built is null or Exception;
            case PartValue or SketchValue or NumberValue:
                why = $"the graph gives {expected.Summary}, the code {built}";
                return false;
            default:
                return built is not Exception; // a value the sweep doesn't measure: built at all
        }
    }
}
