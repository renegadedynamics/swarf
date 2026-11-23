using System.Reflection;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The review's own test of the exported code, kept (22 November 2026): to every kept file that gives a solid, a Cut, a
/// Join and an Intersect of a list of two cylinders, the same of one cylinder, and a tapered join of a small sketch are
/// appended in turn, each also with that step suppressed; every program compiles and gives what the graph gives, or the
/// export refuses with the graph's own code. Found so: a helper written as a bare member of the model's class (Unit) hid
/// Kerf's type of that name, which an STL import names. <c>SWARF_EXPORT_ALL=1</c> runs every kept file; the ordinary run
/// a fixed sample, every tenth. And no member of the model's class is Swarf's: only Build, the maker's own methods and
/// nested classes, whose names no type or static member a program can name shares.
/// </summary>
public sealed class ExportAppendedTests(ITestOutputHelper output)
{
    private static readonly CancellationToken Token = TestContext.Current.CancellationToken;

    // The steps appended to a solid's graph, each a name and the nodes it adds after the graph's last.
    private static IEnumerable<(string Label, Node[] Nodes)> Appended(Node last)
    {
        foreach (var op in new[] { "op.cut", "op.join", "op.intersect" })
        {
            var first = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(40)), ("align", Choice("centre")));
            var second = Node("op.move", ("shape", Ref(first)), ("by", Vector(5, 0, 0)));
            var both = Node("value.list").WithBlocks(Block.Of("items", first, second));
            yield return ($"{op} of two cylinders", [both, Node(op, ("target", Ref(last)), ("tool", Ref(both)))]);
            var one = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(40)), ("align", Choice("centre")));
            yield return ($"{op} of a cylinder", [one, Node(op, ("target", Ref(last)), ("tool", Ref(one)))]);
        }

        var boss = Rect(4, 4);
        yield return ("a tapered join", [boss, Node("op.extrude", ("profile", Ref(boss)), ("distance", Mm(5)), ("taper", Deg(5)), ("result", Choice("join")), ("target", Ref(last)))]);
    }

    // A kept file with a thread: each of its programs cuts the thread again (each carries its own Threads, so nothing is
    // shared between them), 3 to 4 s apiece compiled and run, as the app's own step takes, so each such file is a case for
    // each kind of step appended (four programs or two), every case well under the run's two-minute hang limit (23 November
    // 2026: the four in one case with the rest took six minutes; one case a file, 1 min 5 s to 3 min 30 s on a loaded machine).
    // A kept file of a refusal (under problems/) gives no solid, so nothing is appended to it: it stays with the rest.
    private static bool Threaded(string root, string file) =>
        !file.StartsWith("problems/", StringComparison.Ordinal) && File.ReadAllText(Path.Combine(root, file)) is var text &&
        (text.Contains("\"op.thread\"", StringComparison.Ordinal) || text.Contains("\"threaded\"", StringComparison.Ordinal));

    private static List<string> Files(string root)
    {
        var all = Environment.GetEnvironmentVariable(SuppressExportSweepTests.AllSwitch) == "1";
        var files = ExportSweep.KeptFiles(root).Where(f => !ExportSweepTests.KnownFaults.ContainsKey(f) && !ExportSweepTests.Unwritable.ContainsKey(f)).ToList();
        return all ? files : [.. files.Where((_, i) => i % 10 == 0)];
    }

    /// <summary>The cases: every kept file without a thread together, then each with one, for each kind of step appended.</summary>
    public static TheoryData<string, string> Groups()
    {
        var root = ExportSweep.Root();
        var data = new TheoryData<string, string>();
        foreach (var file in ExportSweep.KeptFiles(root).Where(f => Threaded(root, f)).Prepend(Unthreaded))
        {
            foreach (var step in new[] { "op.cut", "op.join", "op.intersect", "a tapered join" })
            {
                data.Add(file, step);
            }
        }

        return data;
    }

    private const string Unthreaded = "every kept file without a thread";

    [Theory]
    [MemberData(nameof(Groups))]
    public async Task Every_solid_with_Booleans_and_a_taper_appended_exports_code_that_agrees(string group, string step)
    {
        var root = ExportSweep.Root();
        var files = Files(root);
        if (group != Unthreaded && !files.Contains(group))
        {
            Assert.Skip($"{group} isn't in this run's sample of the kept files ({SuppressExportSweepTests.AllSwitch}=1 runs every one).");
        }

        files = group == Unthreaded ? [.. files.Where(f => !Threaded(root, f))] : [group];
        var cases = new List<(string Label, string Code, Value? Expected, IReadOnlySet<string> Warned, IReadOnlyCollection<string>? Node)>();
        var failures = new List<string>();
        foreach (var file in files)
        {
            var graph = GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(root, file), Token));
            var evaluator = new Evaluator();
            if (graph.Nodes.Count == 0 || ExportSweep.Expected(graph, await evaluator.Evaluate(graph, Token)) is not PartValue)
            {
                continue;
            }

            foreach (var (label, nodes) in Appended(graph.Nodes[^1]).Where(a => a.Label.StartsWith(step, StringComparison.Ordinal)))
            {
                foreach (var off in new[] { false, true })
                {
                    var added = off ? [.. nodes[..^1], nodes[^1] with { Suppressed = true }] : nodes;
                    var variant = graph with { Nodes = Schematiq.Collections.SchematiqList.Create<Node>([.. graph.Nodes, .. added]) };
                    var results = await evaluator.Evaluate(variant, Token);
                    var expected = ExportSweep.Failing(variant, results, out var failed);
                    var name = $"{file}, {label}{(off ? ", off" : "")}";
                    try
                    {
                        var code = CSharpExport.Export(variant, out var names, results: results);
                        var node = failed is { } f && variant.Find(f) is { } place
                            ? place.Owners.Select(o => o.Owner.Id).Append(f).Where(names.ContainsKey).Select(id => names[id]).ToList()
                            : null;
                        cases.Add((name, code, expected, ExportSweep.Warned(results), node));
                    }
                    catch (ExportException e) when (expected is ErrorValue error && error.Code == e.Code || expected is null && e.Code == ExportException.Nothing)
                    {
                        // Refused with the graph's own code: the graph's answer.
                    }
                    catch (ExportException e)
                    {
                        failures.Add($"{name}: refused ({e.Code}), where the graph gives {expected?.Summary ?? "nothing"}");
                    }
                }
            }
        }

        var strays = new List<string>();
        var built = ExportSweep.Build([.. cases.Select(c => c.Code)], null, null, strays);
        for (var i = 0; i < cases.Count; i++)
        {
            if (!ExportSweep.Same(cases[i].Expected, built[i], out var why, cases[i].Warned, cases[i].Node))
            {
                failures.Add($"{cases[i].Label}: {why}");
            }
        }

        output.WriteLine($"{files.Count} kept files, {cases.Count} programs built.");
        Assert.True(cases.Count > 0, "No program was built.");
        Assert.True(strays.Count == 0, $"Members of the model's class that are Swarf's:\n{string.Join("\n", strays.Distinct().Take(20))}");
        Assert.True(failures.Count == 0, $"{failures.Count} of {cases.Count}:\n{string.Join("\n", failures.Take(30))}");
    }

    [Fact]
    public void No_helper_class_shares_a_name_a_program_can_name()
    {
        // What a program's usings bring in: Kerf's namespaces, System's, and Kerf's static operations.
        string[] namespaces = ["Kerf", "Kerf.Geometry", "Kerf.Modeling", "Kerf.Sketching", "Kerf.Topology", "System", "System.Collections.Immutable", "System.Linq"];
        var types = AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic)
            .SelectMany(a => { try { return a.GetExportedTypes(); } catch (ReflectionTypeLoadException e) { return e.Types.OfType<Type>(); } })
            .Where(t => t.Namespace is { } n && namespaces.Contains(n)).Select(t => t.Name.Split('`')[0]);
        var statics = typeof(Kerf.Modeling.Operations).GetMembers(BindingFlags.Public | BindingFlags.Static).Select(m => m.Name);
        var taken = types.Concat(statics).ToHashSet(StringComparer.Ordinal);
        var shared = CSharpExport.HelperClasses.Where(taken.Contains).ToList();
        Assert.True(shared.Count == 0, $"Helper classes named as a type or member a program names: {string.Join(", ", shared)}");
    }
}
