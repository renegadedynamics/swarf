using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A join in a node's work keeps its warnings (C10). By its name a join can't be told from a list's <c>Add</c>, so the text
/// net (<see cref="KerfEntryPointTests"/>) can't catch one; read by type it can: Swarf's core is compiled from its source
/// here, and every call of Kerf's <c>Add</c> that gives a <c>Kerf.Result</c> in the folders whose code runs as a node's work
/// must go to what keeps its warnings (<c>Warned.Kept</c>, <c>Checks.Ask</c>, <c>Results.From</c>), be given back by its
/// method (whose callers are then read the same way), or be tried (<c>Warned.Trying</c>), by <see cref="KeptResults"/>.
/// </summary>
public sealed class NodeJoinsTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The folders of Swarf's core whose code runs as a node's work: the text net's, and the imports' and the values', which
    // nodes run too.
    private static readonly string[] NodeFolders = ["Operations", "Sketching", "Evaluation", "Selection", "Imports", "Values"];

    // Where an unkept join, or a trial that gives back a result, is allowed, by its member, how many times, and why.
    private static readonly Dictionary<string, (int Count, string Why)> Allowed = new(StringComparer.Ordinal);

    // Swarf's core compiled from its source, with the usings the project has implicitly, against what the test process
    // loads but Swarf's own assemblies (the source is the core here).
    private static (CSharpCompilation Compilation, List<SyntaxTree> Read) Core()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src", "Kerf.Swarf.Core")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        var core = Path.Combine(root.FullName, "src", "Kerf.Swarf.Core");
        var options = new CSharpParseOptions(LanguageVersion.Latest);
        var trees = new List<SyntaxTree>();
        var read = new List<SyntaxTree>();
        var sep = Path.DirectorySeparatorChar;
        foreach (var path in Directory.EnumerateFiles(core, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var relative = Path.GetRelativePath(core, path);
            if (relative.StartsWith($"obj{sep}", StringComparison.Ordinal) || relative.StartsWith($"bin{sep}", StringComparison.Ordinal))
            {
                continue;
            }

            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(path), options, path);
            trees.Add(tree);
            if (NodeFolders.Any(f => relative.StartsWith(f + sep, StringComparison.Ordinal)))
            {
                read.Add(tree);
            }
        }

        // The box seam, linked into Core from Scene's folder (C32): Core's compilation holds it.
        var seam = Path.Combine(root.FullName, "src", "Kerf.Swarf.Scene", "Boxes.cs");
        trees.Add(CSharpSyntaxTree.ParseText(File.ReadAllText(seam), options, seam));
        trees.Add(CSharpSyntaxTree.ParseText(
            "global using System; global using System.Collections.Generic; global using System.IO; global using System.Linq; global using System.Net.Http; " +
            "global using System.Threading; global using System.Threading.Tasks;", options));
        var references = References.Value;
        var compilation = CSharpCompilation.Create("Kerf.Swarf.Core", trees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable, allowUnsafe: true));
        return (compilation, read);
    }

    // What Core is compiled against here: every assembly the tests have loaded but Swarf's own, as Core uses packages an
    // exported program may not (ExportSweep.References holds only .NET and Kerf).
    private static readonly Lazy<MetadataReference[]> References = new(() =>
        [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => !Path.GetFileName(p).StartsWith("Kerf.Swarf.", StringComparison.Ordinal)).Select(p => MetadataReference.CreateFromFile(p))]);

    [Fact]
    public void Every_join_in_a_nodes_work_keeps_its_warnings()
    {
        var (compilation, read) = Core();
        // Every Add in the code read is bound, so none is passed over as unknown: a call Roslyn can't bind (the source
        // generators' parts are missing here) is one whose join can't be told, and fails.
        var unbound = new List<string>();
        var joins = 0;
        foreach (var tree in read)
        {
            var model = compilation.GetSemanticModel(tree);
            foreach (var call in tree.GetRoot(Token).DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var name = call.Expression switch
                {
                    MemberAccessExpressionSyntax m => m.Name.Identifier.Text,
                    IdentifierNameSyntax i => i.Identifier.Text,
                    _ => null,
                };
                if (name != "Add")
                {
                    continue;
                }

                var info = model.GetSymbolInfo(call, Token);
                if (info.Symbol is IMethodSymbol bound)
                {
                    joins += bound.ContainingAssembly?.Name?.StartsWith("Kerf", StringComparison.Ordinal) == true && !bound.ContainingAssembly.Name.StartsWith("Kerf.Swarf", StringComparison.Ordinal) ? 1 : 0;
                    continue;
                }

                unbound.Add($"{Path.GetFileName(tree.FilePath)}:{call.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: {call}");
            }
        }

        output.WriteLine($"{read.Count} files read, {joins} of Kerf's Adds.");
        Assert.True(unbound.Count == 0, "Adds that can't be bound, so whether each is a join can't be told:\n" + string.Join("\n", unbound));
        // The net reads joins at all: Swarf's core has a good many.
        Assert.True(joins >= 10, $"Only {joins} of Kerf's Adds were found.");

        var sites = KeptResults.Find(compilation, KeptResults.Rules.Joins, read);
        var counted = sites.GroupBy(s => s.Member).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var problems = sites.Where(s => !Allowed.ContainsKey(s.Member))
            .Select(s => $"{Path.GetFileName(s.Tree.FilePath)}: {s}").ToList();
        Assert.True(problems.Count == 0, "Joins in a node's work whose warnings aren't kept:\n" + string.Join("\n", problems));
        var allowed = Allowed.OrderBy(a => a.Key, StringComparer.Ordinal).Select(a => $"{a.Key}: {a.Value.Count}").ToList();
        var found = counted.Where(c => Allowed.ContainsKey(c.Key)).OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => $"{c.Key}: {c.Value}").ToList();
        Assert.True(allowed.SequenceEqual(found), "The allowances and the joins found differ:\nallowed:\n" + string.Join("\n", allowed) + "\nfound:\n" + string.Join("\n", found));
    }

    [Fact]
    public void The_join_net_catches_a_join_left_unkept_and_passes_one_kept()
    {
        // A small source of Swarf's shape: a node's join kept, given back and kept by its caller, made the node's value, and
        // tried; and the ways round it, a join read bare, tested, held and dropped, given to the wrong parameter by name,
        // carried out of a trial, or taken as a delegate.
        const string source = """
            using Kerf; using Kerf.Modeling;
            namespace Kerf.Swarf.Core { public static class Warned { public static Result<T> Kept<T>(Result<T> r) => r; public static T Trying<T>(System.Func<T> w) => w(); } }
            namespace Kerf.Swarf.Core.Operations
            {
                public static class Results { public static object From(Result<Part> r) => r; }
                public static class Node
                {
                    public static Part Kept(Part a, Part b) => Warned.Kept(a.Add(b)).Value;
                    private static Result<Part> Passed(Part a, Part b) => a.Add(b);
                    public static Part PassedKept(Part a, Part b) => Warned.Kept(Passed(a, b)).Value;
                    public static object Value(Part a, Part b) => Results.From(a.Add(b));
                    public static bool Tried(Part a, Part b) => Warned.Trying(() => a.Add(b).IsSuccess);
                    public static Part Bare(Part a, Part b) => a.Add(b).Value;
                    public static bool Tested(Part a, Part b) => a.Add(b).TryGetValue(out _);
                    public static Part Held(Part a, Part b) { var j = a.Add(b); return j.Value; }
                    public static Part PassedDropped(Part a, Part b) => Passed(a, b).Value;
                    public static void List(System.Collections.Generic.List<int> l) => l.Add(1);
                    private static Part K(Result<Part> keep, Result<Part> drop) => Warned.Kept(keep).Value;
                    public static Part Named(Part a, Part b) => K(drop: a.Add(b), keep: a.Add(a));
                    public static Part NamedKept(Part a, Part b) => K(keep: a.Add(b), drop: default!);
                    public static Part TrialEscape(Part a, Part b) => Warned.Trying(() => a.Add(b)).Value;
                    public static Part Captured(Part a, Part b) { Result<Part> r = default!; Warned.Trying(() => r = a.Add(b)); return r.Value; }
                    public static Part TrialGivesAPart(Part a, Part b) => Warned.Trying(() => a.Add(b).Value);
                    public static double TrialUsedUp(Part a, Part b) => Warned.Trying(() => a.Add(b).Value.Volume);
                    public sealed record Holder(Result<Part> R);
                    public static Part InTuple(Part a, Part b) => Warned.Trying(() => (a.Add(b), 1)).Item1.Value;
                    public static Part InArray(Part a, Part b) => Warned.Trying(() => new[] { a.Add(b) })[0].Value;
                    public static Part InHolder(Part a, Part b) => Warned.Trying(() => new Holder(a.Add(b))).R.Value;
                    public static Part InList(Part a, Part b) { var l = new System.Collections.Generic.List<Result<Part>>(); Warned.Trying(() => { l.Add(a.Add(b)); return 0; }); return l[0].Value; }
                    public static object AsObject(Part a, Part b) => Warned.Trying<object>(() => a.Add(b));
                    public static object Grouped(Part a) { System.Func<System.Collections.Generic.IEnumerable<Kerf.Topology.IShape>, Result<Part>> f = a.Add; return f; }
                }
            }
            """;
        var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest), cancellationToken: Token);
        var compilation = CSharpCompilation.Create("Kerf.Swarf.Core", [tree], References.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Empty(compilation.GetDiagnostics(Token).Where(d => d.Severity == DiagnosticSeverity.Error));
        var sites = KeptResults.Find(compilation, KeptResults.Rules.Joins, [tree]);
        // A named argument is judged by its parameter, not its place; a trial that gives a result, or a variable from outside
        // it that takes one, carries it out unkept; a join used as a delegate can't be followed.
        // A trial gives back nothing that may hold a result or a shape (a result, a part, a tuple, an array or a type with one in
        // it, an object), and a
        // result given from inside it to a list from outside leaves it unkept.
        Assert.Equal(["Node.AsObject", "Node.Bare", "Node.Captured", "Node.Grouped", "Node.Held", "Node.InArray", "Node.InHolder", "Node.InList", "Node.InTuple", "Node.Named",
                      "Node.PassedDropped", "Node.Tested", "Node.TrialEscape", "Node.TrialGivesAPart"], sites.Select(s => s.Member).Distinct().Order(StringComparer.Ordinal));
    }
}
