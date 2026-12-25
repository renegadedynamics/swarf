using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The exported program keeps every warning Kerf gives on a result it takes (C10), as the app says them on the node: read by
/// type over every kept file's program, each with every choice of every node in turn (so each kind of a chamfer, a hole, a
/// result's combining is written), and the sweep's own models (<see cref="KeptResults"/>); and shown by running programs
/// with a warning forced on every Kerf result their own steps take, each of which the program must say.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(232, "Every kept file exported with each choice of each node, 1,898 programs, compiled and read by type, a quarter of them in each part: 3 min 52 s for the first, which exports them all, on a loaded machine (24 December 2026).")]
public sealed class ExportedWarningsTests(ITestOutputHelper output)
{
    // The programs: every kept file as it is and with each choice of each of its nodes in turn, and the sweep's models,
    // each once by its text.
    // Made once for both tests: exporting them all takes most of a minute.
    private static readonly Lazy<Task<List<(string Label, string Code)>>> Made = new(Make);

    private static Task<List<(string Label, string Code)>> Programs() => Made.Value;

    private static async Task<List<(string Label, string Code)>> Make()
    {
        var root = ExportSweep.Root();
        var graphs = new List<(string Label, Graph Graph)>();
        foreach (var file in ExportSweep.KeptFiles(root))
        {
            var graph = GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(root, file), CancellationToken.None));
            graphs.Add((file, graph));
            foreach (var node in graph.AllNodes())
            {
                if (Registry.Default.Find(node.Operation) is not { } operation)
                {
                    continue;
                }

                foreach (var parameter in operation.Parameters.Where(p => p.Choices is { Count: > 1 }))
                {
                    var now = (node.Arguments.GetValueOrDefault(parameter.Name) as Literal)?.Value as ChoiceValue;
                    foreach (var option in parameter.Choices!.Where(o => o.Key != now?.Choice))
                    {
                        graphs.Add(($"{file}, {node.Name ?? node.Operation} {parameter.Name} = {option.Key}",
                                    graph.Replace(node.WithArgument(parameter.Name, new Literal(new ChoiceValue(option.Key))))));
                    }
                }
            }
        }

        graphs.AddRange(SweepModels.All());
        var programs = new List<(string, string)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (label, graph) in graphs)
        {
            string code;
            try
            {
                code = CSharpExport.Export(graph);
            }
            catch (ExportException)
            {
                continue;
            }

            if (seen.Add(code))
            {
                programs.Add((label, code));
            }
        }

        return programs;
    }

    // Where a result is kept further off than the net reads (a record carries it out of its method), by the site as the net
    // says it, and why; each must still be found, so none outlives its reason.
    private static readonly Dictionary<string, string> Allowed = new(StringComparer.Ordinal)
    {
        ["SpaceCurves.Smooth: its warnings aren't kept: Kerf.Modeling.Spline.Make(through, false)"] =
            "a trial spline between two points, made only to ask how fast Kerf leaves the end given a way, and thrown away: the curve the program goes on " +
            "with is made after it, through the same two points, and its warnings are kept",
        ["SketchDerived.Solve: its warnings aren't kept: built.Solve()"] =
            "a sketch with patterns or offsets solved in one go (request 36): carried out in Solving.Result and kept by SketchDerived.Value, the exported " +
            "code's one taker of it (the node says its solution's issues)",
        ["SketchDerived.Solve: its warnings aren't kept: sketch.Solve()"] =
            "the sketch solved without a pattern or offset that can't be made, only to be shown: SketchDerived.Value throws the rule's refusal instead",
        ["SketchDerived.Checked: its warnings aren't kept: rebuilt.Solve(options)"] =
            "the second solve where an offset's structure changed, asked of another answer near as the first was (request 24): given back as the solution, " +
            "its issues carried in Solving.Result, kept by SketchDerived.Value",
        ["SketchDerived.Checked: its warnings aren't kept: rebuilt.Solve()"] =
            "the second solve where an offset's structure changed as the sketch solved: given back as the solution, its issues carried in Solving.Result, " +
            "kept by SketchDerived.Value",
        ["SketchFollow.Follow: its warnings aren't kept: sketch.Solve()"] =
            "following's solve of the sketch as it is: given back in Followed.Solved where following ends on it, kept by SketchFollow.Solve, else a step superseded",
        ["SketchFollow.Follow: its warnings aren't kept: Placed(sketch, null, paths, 0, _ => null).Solve()"] =
            "following's measuring of the drawing as stored, the start of its search, which the solve it ends on supersedes",
        ["FaceMoves.Couldnt: its warnings aren't kept: global::Kerf.Modeling.Operations.OffsetFaces(solid, faces, distance / 100)"] =
            "a hundredth of a move Kerf refused, tried only to tell faces moved too far from ones that can't be moved at all, and thrown away: a refusal follows either way",
        ["Clashes.OfTwo: its warnings aren't kept: Kerf.Booleans.BooleanOperations.Intersect([a], [b], null, null, default)"] =
            "what two parts of an assembly share: every warning is kept (Warned.KeepOnce) but that they share nothing, which is the answer hoped for; one that " +
            "leaves the answer in doubt, or a failure, is said of the pair as not known",
        ["Clashes.Finer: its warnings aren't kept: Kerf.Meshing.Mesher.Mesh(solid, options)"] =
            "a solid's triangles once more, finer, where the first are too far off it: used only where Kerf warns of nothing in them but how far off they are, which " +
            "the program measures itself; the first's warnings are kept either way (Clashes.Meshed)",
        ["MeshSolids.Body: its warnings aren't kept: global::Kerf.Meshing.TriangleMesh.Make(p, t)"] =
            "a 3MF body's triangles as Kerf holds them: their diagnostics are given back beside the mesh, and MeshSolids.BodyWords says each " +
            "in Swarf's words, which the program's MeshShape keeps (Warned.Add) or throws, as the node's MeshTaken does",
        ["MeshSolids.Make: its warnings aren't kept: Solids(mesh)"] =
            "Kerf's solids of a mesh, handed whole to Make(Result), which says every diagnostic by its code (MeshSolids.Words), the figures " +
            "of what merging did besides; MeshSolids.Solid, the program's one taker, keeps each warning (Warned.Add) and throws the error",
        ["SketchFollow.Follow: its warnings aren't kept: sketch.Solve(Nearness)"] =
            "following's solve of a sketch whose model edges didn't move, asked whether another answer lies near (request 24): given back in Followed.Solved, " +
            "kept by SketchFollow.Solve",
        ["SketchFollow.Follow: its warnings aren't kept: trial.Solve(Nearness)"] =
            "following's last step, asked whether another answer lies near (request 24): given back in Followed.Solved where following ends on it, kept by SketchFollow.Solve",
        ["Lettering.Letters: its warnings aren't kept: font.Outline(font.GlyphIndex(c))"] =
            "asked only whether a character draws anything, to tell which shape is which character's: the shapes, and what Kerf warned of them, are TextShapes.Make's, kept",
        ["Sweeping.Several: its warnings aren't kept: global::Kerf.Modeling.Operations.Sweep([drawn[0][0]], route.Path, options with { Multisection = false })"] =
            "the first section alone swept only to read how far the profile turns and tilts along the whole path, and thrown away: the solid is the stretches', " +
            "whose warnings are kept",
        ["Sweeping.Tried: its warnings aren't kept: global::Kerf.Modeling.Operations.Sweep(sections, route.Path, options)"] =
            "one way of several to make a sweep, given back with what Kerf warned of it: Several keeps those of the way it ends on, and of none put aside",
        ["Sweeping.Tried: its warnings aren't kept: NearSweep.Through(sections, route.Path, options)"] =
            "the same, asked for again where Kerf says it folds: given back with the part in the same way",
        ["SketchFollow.Follow: its warnings aren't kept: trial.Solve()"] =
            "a step of following's search, given back in Followed.Solved only where it is the one following ends on, kept by SketchFollow.Solve",
    };

    // The same, wherever in a program the site is (a step of the model's, or of a function's method): by why and the call.
    private static readonly Dictionary<string, string> AllowedAnywhere = new(StringComparer.Ordinal);

    // In parts, each well inside the ten minutes a test may take: all at once it came to 9 min 33 s on a busy machine
    // (24 December 2026, 1,898 programs).
    private const int Parts = 4;

    // What each part found, for the allowances: only all of them together can say that one is no longer needed.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, List<(string Site, string Anywhere, string Label)>> FoundBy = new();

    public static TheoryData<int> EveryPart => [.. Enumerable.Range(0, Parts)];

    [Theory]
    [MemberData(nameof(EveryPart))]
    public async Task Every_Kerf_result_an_exported_program_takes_keeps_its_warnings(int part)
    {
        var all = await Programs();
        Assert.True(all.Count > 300, $"Only {all.Count} programs were made.");
        // Every fourth, so each part has some of each file's.
        var programs = all.Where((_, i) => i % Parts == part).ToList();
        // Compiled and read sixty at a time, each batch let go before the next: all at once, 850 programs and what the
        // compiler works out of them took more than 6 GB. No program reads another, so the batches find what one reading would.
        // Two batches side by side, for its time and no more, for its memory: what is read by is each thread's
        // own (KeptResults), and what each found is put together in the programs' order, so the words said are the same every run.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var batches = programs.Chunk(60).Select(batch => (Programs: batch, Found: new List<(string Site, string Anywhere, string Label)>(), Uncompiled: new List<string>())).ToList();
        Parallel.ForEach(batches, new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = TestContext.Current.CancellationToken },
            batch => Read(batch.Programs, batch.Found, batch.Uncompiled));
        var found = batches.SelectMany(b => b.Found).ToList();
        var uncompiled = batches.SelectMany(b => b.Uncompiled).ToList();

        // A helper Swarf writes into every program that uses it is said once, with the programs it is in; a step of the model's
        // own, with the first program it is in.
        var said = found.Where(s => !Allowed.ContainsKey(s.Site) && !AllowedAnywhere.ContainsKey(s.Anywhere)).GroupBy(s => s.Site).Select(g =>
        {
            var labels = g.Select(s => s.Label).Distinct().ToList();
            return $"{g.Key}\n    in {labels[0]}{(labels.Count > 1 ? $" and {labels.Count - 1} more" : "")}";
        }).Order(StringComparer.Ordinal).ToList();
        output.WriteLine($"{programs.Count} of {all.Count} programs read in {clock.Elapsed.TotalSeconds:0} s.");
        // A program that doesn't compile can't be read, and is a fault of its own.
        Assert.True(uncompiled.Count == 0, $"{uncompiled.Count} exported programs don't compile:\n{string.Join("\n", uncompiled)}");
        Assert.True(said.Count == 0, $"{said.Count} Kerf results an exported program takes without keeping their warnings:\n{string.Join("\n", said)}");

        // The part that ends last asks whether each allowance is still needed. (A part run by itself can't tell.)
        FoundBy[part] = found;
        if (FoundBy.Count == Parts)
        {
            var every = FoundBy.Values.SelectMany(f => f).ToList();
            var gone = Allowed.Keys.Where(k => every.All(s => s.Site != k)).Concat(AllowedAnywhere.Keys.Where(k => every.All(s => s.Anywhere != k))).ToList();
            output.WriteLine($"{Allowed.Count + AllowedAnywhere.Count} allowances asked after.");
            Assert.True(gone.Count == 0, $"Allowances no longer needed: take them off:\n{string.Join("\n", gone)}");
        }
    }

    // A batch of programs compiled and read, nothing of the compiler's kept: a site by its words.
    private static void Read((string Label, string Code)[] batch, List<(string Site, string Anywhere, string Label)> found, List<string> uncompiled)
    {
        var compilation = ExportSweep.Compiled([.. batch.Select(p => p.Code)], out var trees, out var broken);
        uncompiled.AddRange(broken.Select(b => $"{batch[b.Key].Label}: {b.Value}"));
        found.AddRange(KeptResults.Find(compilation).Select(s => (s.ToString(), $"{s.Why}: {s.Call}", batch[trees.IndexOf(s.Tree)].Label)));
    }

    /// <summary>
    /// Every operation's kept file (but those that cut a thread, which take minutes, and the problems, which refuse), with
    /// each choice of its nodes in turn, run with a warning forced on every Kerf result the model's own steps take: each one
    /// that Kerf made must be said in <c>Warned.Said</c>, by its own words, so a step that drops it is shown.
    /// </summary>
    [Fact]
    public async Task Exported_programs_say_a_warning_forced_on_each_Kerf_result_their_steps_take()
    {
        var root = ExportSweep.Root();
        var programs = (await Programs()).Where(p => p.Label.StartsWith("operations/", StringComparison.Ordinal) &&
                                                    !ExportSweep.Threaded(root, p.Label.Split(", ")[0])).ToList();
        var compilation = ExportSweep.Compiled([.. programs.Select(p => p.Code)], out var trees, out var broken);
        var forcedCode = new List<string>();
        var labels = new List<string>();
        var sites = 0;
        for (var i = 0; i < programs.Count; i++)
        {
            if (broken.ContainsKey(i))
            {
                continue;
            }

            var (code, count) = Forced(trees[i], compilation.GetSemanticModel(trees[i]), i);
            if (count == 0)
            {
                continue;
            }

            sites += count;
            forcedCode.Add(code);
            labels.Add(programs[i].Label);
        }

        var forced = new System.Collections.Concurrent.ConcurrentQueue<string>();
        AppContext.SetData(ForcedKey, forced);
        var words = new List<IReadOnlyList<string>>();
        try
        {
            // A program that doesn't compile is a fault of the rewriting, so none may.
            var built = ExportSweep.Build(forcedCode, null, words: words);
            var broke = built.Select((b, i) => (b, i)).Where(x => x.b is InvalidProgramException).Select(x => $"{labels[x.i]}: {((Exception)x.b!).Message}").ToList();
            Assert.True(broke.Count == 0, $"Forced programs that don't compile:\n{string.Join("\n", broke.Take(5))}");
        }
        finally
        {
            AppContext.SetData(ForcedKey, null);
        }

        // Each forced site Kerf made a result at, by its program and its place: said by that program, in its own words.
        var made = forced.Select(f => f.Split(':')).Select(f => (Program: int.Parse(f[0]["Sweep".Length..], System.Globalization.CultureInfo.InvariantCulture), Site: f[1])).Distinct().ToList();
        var unsaid = made.Where(m => !words[m.Program].Contains($"geometry.conversion-inexact: {Words(m.Site)}"))
            .Select(m => $"{labels[m.Program]}: {Words(m.Site)}, not said").Distinct().ToList();
        output.WriteLine($"{forcedCode.Count} programs run, {sites} Kerf results forced, {made.Count} made as they ran.");
        Assert.True(made.Count >= 40, $"Only {made.Count} forced results were made.");
        Assert.True(unsaid.Count == 0, $"{unsaid.Count} forced warnings an exported program didn't say:\n{string.Join("\n", unsaid)}");
    }

    private const string ForcedKey = "swarf.sweep.forced";

    private static string Words(string site) => $"forced at {site}";

    // The program with every call of Kerf's that gives a result, in the model's own methods (not Swarf's helpers, which
    // the tests of Swarf's own code force), given a warning as it is made: wrapped in SweepForced, which says the site was
    // made (to ForcedKey) and adds geometry.conversion-inexact with its place as Kerf's words. The program's text without its
    // namespace, and how many sites.
    private static (string Code, int Count) Forced(SyntaxTree tree, SemanticModel model, int program)
    {
        var root = tree.GetRoot();
        var modelClass = root.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>().First(c => c.Identifier.Text == "Model");
        var calls = modelClass.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax>()
            .Where(c => c.Ancestors().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>().First() == modelClass)
            .Where(c => model.GetSymbolInfo(c).Symbol is IMethodSymbol m && m.ReturnType is INamedTypeSymbol { Name: "Result", ContainingNamespace.Name: "Kerf" } &&
                        m.ContainingAssembly.Name.StartsWith("Kerf", StringComparison.Ordinal) && m.ContainingType.Name != "Result")
            .ToList();
        var site = 0;
        var rewritten = root.ReplaceNodes(calls, (original, call) => SyntaxFactory.ParseExpression($"SweepForced({call}, {++site})").WithTriviaFrom(call));
        var helper = SyntaxFactory.ParseMemberDeclaration(
            "private static Kerf.Result<T> SweepForced<T>(Kerf.Result<T> made, int site) => !made.TryGetValue(out var value) ? made : " +
            $"Kerf.Result<T>.Success(value, System.Collections.Immutable.ImmutableArray.ToImmutableArray(System.Linq.Enumerable.Append(made.Diagnostics, Kerf.Diagnostic.Warning(Kerf.Geometry.GeometryDiagnostics.ConversionInexact, " +
            $"SweepMade(\"forced at \" + site)))));")!;
        var made = SyntaxFactory.ParseMemberDeclaration(
            $"private static string SweepMade(string words) {{ ((System.Collections.Concurrent.ConcurrentQueue<string>)System.AppContext.GetData(\"{ForcedKey}\")!).Enqueue(typeof(Model).Namespace + \":\" + words[\"forced at \".Length..]); return words; }}")!;
        var withHelper = rewritten.ReplaceNode(rewritten.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>().First(c => c.Identifier.Text == "Model"),
            rewritten.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>().First(c => c.Identifier.Text == "Model").AddMembers(helper, made));
        var text = withHelper.ToFullString();
        var head = $"namespace Sweep{program}\n{{\npublic static class Model";
        text = text.Replace(head, "public static class Model", StringComparison.Ordinal);
        text = text[..text.LastIndexOf("\n}\n", StringComparison.Ordinal)] + "\n";
        return (text, site);
    }
}
