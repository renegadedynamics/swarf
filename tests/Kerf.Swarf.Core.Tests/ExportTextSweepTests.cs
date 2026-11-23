using System.Text.Json.Nodes;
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
/// The guard against a document's text becoming code (C9's <c>CodeText</c>): every string of every kept file in turn is
/// given a hostile tail (every line ending C# knows, a comment's end, a quote, a brace, a directive), and each file Swarf
/// still reads and exports is exported, with its results where it is worked out, so the warnings' words are in it too.
/// The program must parse with no error and no token or directive of the hostile text. A place the export writes text
/// from a document that doesn't go through <c>CodeText</c> fails here, whether or not anyone has listed it. The ordinary
/// run takes every tenth string; <c>SWARF_EXPORT_ALL=1</c> takes every one.
/// </summary>
public sealed class ExportTextSweepTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private const string Hostile = "a\u2028QZQZ();\u2029int QZQZ = 1;\u0085*/ static void QZQZ() { } /* \"); class QZQZ { } // {QZQZ}\r\n#error QZQZ\n";

    // Fields that name, rather than say: an id, an operation, a reference. A hostile one is never read, so none is tried.
    private static readonly HashSet<string> Names = new(StringComparer.Ordinal) { "id", "node", "operation", "format", "call", "hash", "base64", "text" };

    [Fact]
    public async Task No_string_of_any_kept_file_becomes_code_in_its_exported_program()
    {
        var root = ExportSweep.Root();
        var all = Environment.GetEnvironmentVariable(SuppressExportSweepTests.AllSwitch) == "1";
        int tried = 0, read = 0, exported = 0;
        var failures = new List<string>();
        var index = 0;
        foreach (var file in ExportSweep.KeptFiles(root))
        {
            var text = await File.ReadAllTextAsync(Path.Combine(root, file), Token);
            foreach (var path in Strings(JsonNode.Parse(text)!))
            {
                if (!all && index++ % 10 != 0)
                {
                    continue;
                }

                tried++;
                var copy = JsonNode.Parse(text)!;
                Set(copy, path, s => s + Hostile);
                Graph graph;
                try
                {
                    graph = GraphFile.Read(copy.ToJsonString());
                }
                catch (Exception e) when (e is GraphFileException or System.Text.Json.JsonException or FormatException)
                {
                    continue; // refused as it is read: no program is made
                }

                read++;
                string code;
                try
                {
                    _ = CSharpExport.Export(graph);
                    code = CSharpExport.Export(graph, results: await new Evaluator().Evaluate(graph, Token));
                }
                catch (ExportException)
                {
                    continue; // refused by the export, with its code
                }

                exported++;
                var tree = CSharpSyntaxTree.ParseText(code, cancellationToken: Token);
                var rootNode = tree.GetRoot(Token);
                var errors = tree.GetDiagnostics(Token).Count(d => d.Severity == DiagnosticSeverity.Error);
                // A token that is the hostile text's own word (a name made of the text, letters and digits only, is an identifier
                // Swarf made, and harmless).
                var tokens = rootNode.DescendantTokens().Count(t => t.ValueText == "QZQZ" && !t.IsKind(SyntaxKind.StringLiteralToken));
                var directives = rootNode.DescendantTrivia().Count(t => t.IsDirective && t.ToFullString().Contains("QZQZ", StringComparison.Ordinal));
                if (errors > 0 || tokens > 0 || directives > 0)
                {
                    failures.Add($"{file} {string.Join(".", path)}: {errors} errors, {tokens} tokens of the text, {directives} directives");
                }
            }
        }

        output.WriteLine($"{tried} strings tried; {read} read back; {exported} exported and parsed.");
        Assert.True(failures.Count == 0, $"{failures.Count} programs hold the document's text as code:\n{string.Join("\n", failures.Take(30))}");
        Assert.True(exported > 0);
    }

    // Every string value in a file, by its path from the root: object members by name, array items by place.
    private static List<List<object>> Strings(JsonNode root)
    {
        var found = new List<List<object>>();
        void Walk(JsonNode? node, List<object> path)
        {
            switch (node)
            {
                case JsonObject o:
                    foreach (var (key, value) in o)
                    {
                        if (value is JsonValue v && v.TryGetValue<string>(out _))
                        {
                            if (!Names.Contains(key))
                            {
                                found.Add([.. path, key]);
                            }
                        }
                        else
                        {
                            Walk(value, [.. path, key]);
                        }
                    }

                    break;
                case JsonArray a:
                    for (var i = 0; i < a.Count; i++)
                    {
                        if (a[i] is JsonValue v && v.TryGetValue<string>(out _))
                        {
                            found.Add([.. path, i]);
                        }
                        else
                        {
                            Walk(a[i], [.. path, i]);
                        }
                    }

                    break;
            }
        }

        Walk(root, []);
        return found;
    }

    private static void Set(JsonNode root, List<object> path, Func<string, string> change)
    {
        var at = root;
        foreach (var step in path[..^1])
        {
            at = step is int i ? at[i]! : at[(string)step]!;
        }

        switch (path[^1])
        {
            case int i:
                at[i] = change(at[i]!.GetValue<string>());
                break;
            case string key:
                at[key] = change(at[key]!.GetValue<string>());
                break;
        }
    }
}
