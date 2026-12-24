using System.Collections;
using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What the export sweeps share (C9: the exported code compiles and gives the graph's result): every program compiled at
/// once, each in a namespace of its own, and run; and the graph's result measured against what the code gave, the same
/// way for every kind of value, a failure by its code.
/// </summary>
internal static partial class ExportSweep
{
    /// <summary>The kept files' folder, <c>tests/files/4</c>.</summary>
    public static string Root()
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

    /// <summary>Every kept file, by its path under the root with forward slashes, in ordinal order (never a directory
    /// listing's own order).</summary>
    public static List<string> KeptFiles(string root) =>
        [.. Directory.EnumerateFiles(root, "*.swarf", SearchOption.AllDirectories)
            .Select(p => Path.GetRelativePath(root, p).Replace(Path.DirectorySeparatorChar, '/'))
            .Order(StringComparer.Ordinal)];

    /// <summary>
    /// Whether a kept file cuts a thread (a Thread, or a threaded hole): the slow kind, as Kerf's Booleans and offsets of a
    /// thread's helical faces take seconds to a minute each, so a sweep makes each such file a case of its own (or more),
    /// keeping every case well under the run's two-minute hang limit. A file under problems/ is a refusal, no solid: it
    /// stays with the rest.
    /// </summary>
    public static bool Threaded(string root, string file) =>
        !file.StartsWith("problems/", StringComparison.Ordinal) && File.ReadAllText(Path.Combine(root, file)) is var text &&
        (text.Contains("\"op.thread\"", StringComparison.Ordinal) || text.Contains("\"threaded\"", StringComparison.Ordinal));

    /// <summary>The graph's result as the export's Build gives it: its last node not off with nothing (nor a reference image,
    /// never part of the model), as what it hands on; a node not run is its cause's failure, which is what the code throws.</summary>
    public static Value? Expected(Graph graph, IReadOnlyDictionary<NodeId, Value> results) => Failing(graph, results, out _);

    /// <summary>The same, and the node that failed, where the result is a failure: the cause of a "not run", else the last
    /// node itself.</summary>
    public static Value? Failing(Graph graph, IReadOnlyDictionary<NodeId, Value> results, out NodeId? failed)
    {
        failed = null;
        if (graph.Nodes.LastOrDefault(n => !Export.ShapeExport.SteppedOver(n, results[n.Id])) is not { } last)
        {
            return null;
        }

        // A group as the graph's result is its shape, as the view, the exports and the code take it.
        var value = OffValue.Shown(results[last.Id]) is GroupValue { Shape: { } shape } ? shape : OffValue.Shown(results[last.Id]);
        if (value is ErrorValue { IsNotRun: true, Cause: { } cause } && results.TryGetValue(cause, out var root) && OffValue.Shown(root) is ErrorValue rooted)
        {
            failed = cause;
            return rooted;
        }

        failed = value is ErrorValue error ? error.Cause ?? last.Id : null;
        return value;
    }

    /// <summary>
    /// Which of the code's statements a failure passed through, innermost first, by each node's name in the code: the
    /// sweep compiles each program with every statement of the model's own methods marked (<see cref="Marked"/>), so a
    /// refusal of the right code thrown at the wrong node is told apart. The program the maker reads is unchanged.
    /// </summary>
    public static IReadOnlyList<string> Through(Exception e) => e.Data[MarkKey] as List<string> ?? [];

    private const string MarkKey = "swarf.sweep.nodes";

    // The model's own methods with each statement's value worked out through a mark that names its node when a failure
    // passes through it; a helper added to the class, with a name no export writes.
    private static SyntaxTree Marked(SyntaxTree tree)
    {
        var root = (Microsoft.CodeAnalysis.CSharp.Syntax.CompilationUnitSyntax)tree.GetRoot();
        var model = root.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>().First(c => c.Identifier.Text == "Model");
        var marked = (Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax)new Marker().Visit(model);
        var helper = SyntaxFactory.ParseMemberDeclaration(
            "private static T SweepMarked<T>(System.Func<T> make, string node) { try { return make(); } catch (System.Exception e) { " +
            $"if (e.Data[\"{MarkKey}\"] is not System.Collections.Generic.List<string> through) {{ through = new System.Collections.Generic.List<string>(); e.Data[\"{MarkKey}\"] = through; }} " +
            "through.Add(node); throw; } }")!;
        var mark = SyntaxFactory.ParseMemberDeclaration(
            "private static bool SweepMark(System.Exception e, string node) { " +
            $"if (e.Data[\"{MarkKey}\"] is not System.Collections.Generic.List<string> through) {{ through = new System.Collections.Generic.List<string>(); e.Data[\"{MarkKey}\"] = through; }} " +
            "through.Add(node); return false; }")!;
        return tree.WithRootAndOptions(root.ReplaceNode(model, marked.AddMembers(helper, mark)), tree.Options);
    }

    private sealed class Marker : CSharpSyntaxRewriter
    {
        // Only the model's own methods: Swarf's helpers, nested classes and structs (the box seam's Boxed, C32), are left
        // as they are; a struct's members marked would be lambdas over its own fields, which C# refuses.
        public override SyntaxNode? VisitClassDeclaration(Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax node) =>
            node.Identifier.Text == "Model" ? base.VisitClassDeclaration(node) : node;

        public override SyntaxNode? VisitStructDeclaration(Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax node) => node;

        // A loop, a branch or a throw is marked by the node declared just before it, which holds its result: a loop's
        // count and limit, a branch's condition, a switch's case none matches.
        public override SyntaxNode? VisitBlock(Microsoft.CodeAnalysis.CSharp.Syntax.BlockSyntax node)
        {
            var statements = new List<Microsoft.CodeAnalysis.CSharp.Syntax.StatementSyntax>();
            string? last = null;
            foreach (var statement in node.Statements)
            {
                var visited = (Microsoft.CodeAnalysis.CSharp.Syntax.StatementSyntax)Visit(statement)!;
                if (statement is Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax declared)
                {
                    last = declared.Declaration.Variables[0].Identifier.Text;
                }
                else if (last is not null && statement is Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax or Microsoft.CodeAnalysis.CSharp.Syntax.ForEachStatementSyntax
                             or Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax or Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax
                             or Microsoft.CodeAnalysis.CSharp.Syntax.WhileStatementSyntax or Microsoft.CodeAnalysis.CSharp.Syntax.ThrowStatementSyntax)
                {
                    visited = SyntaxFactory.ParseStatement($"try {{ {visited} }} catch (System.Exception sweepFailure) when (SweepMark(sweepFailure, \"{last}\")) {{ throw; }}");
                }

                statements.Add(visited);
            }

            return node.WithStatements(SyntaxFactory.List(statements));
        }

        public override SyntaxNode? VisitLocalDeclarationStatement(Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax node)
        {
            var declaration = node.Declaration;
            var type = declaration.Type.IsVar ? "" : $"<{declaration.Type}>";
            var variables = declaration.Variables.Select(v => v.Initializer is null ? v
                : v.WithInitializer(v.Initializer.WithValue(SyntaxFactory.ParseExpression($"SweepMarked{type}(() => {v.Initializer.Value}, \"{v.Identifier.Text}\")"))));
            return node.WithDeclaration(declaration.WithVariables(SyntaxFactory.SeparatedList(variables)));
        }

        public override SyntaxNode? VisitExpressionStatement(Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax node) =>
            node.Expression is Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax { Left: Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax name } assignment &&
            assignment.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.SimpleAssignmentExpression)
                ? node.WithExpression(assignment.WithRight(SyntaxFactory.ParseExpression($"SweepMarked(() => {assignment.Right}, \"{name.Identifier.Text}\")")))
                : base.VisitExpressionStatement(node);
    }

    /// <summary>What each program's Build gives: its value, or what it threw; one that doesn't compile is an
    /// <see cref="InvalidProgramException"/> saying why.</summary>
    public static List<object?> Build(IReadOnlyList<string> programs) => Build(programs, null);

    // What the programs are compiled against, .NET and Kerf alone (Alone): read once, as reading them for
    // each build churned about 500 MB of memory a build.
    internal static readonly Lazy<MetadataReference[]> References = new(() =>
        [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Where(Alone).Select(p => MetadataReference.CreateFromFile(p))]);

    // Whether an exported program may use an assembly: .NET's own, and Kerf's packages. Never Swarf's, nor what else the tests
    // have loaded: a program that leaned on one would compile here and not on the machine it is exported for.
    private static bool Alone(string path) =>
        string.Equals(Path.GetDirectoryName(path), Path.GetDirectoryName(typeof(object).Assembly.Location), StringComparison.Ordinal) ||
        (Path.GetFileName(path) is var name && name.StartsWith("Kerf.", StringComparison.Ordinal) && !name.StartsWith("Kerf.Swarf", StringComparison.Ordinal));

    /// <summary>The programs compiled together, each in a namespace of its own as <see cref="Build(IReadOnlyList{string})"/>
    /// compiles them, but unmarked and not run, for what reads their code by type (<see cref="KeptResults"/>). One that
    /// doesn't compile is taken out, its place in <paramref name="broken"/> with why.</summary>
    public static CSharpCompilation Compiled(IReadOnlyList<string> programs, out List<SyntaxTree> trees, out Dictionary<int, string> broken)
    {
        List<SyntaxTree> parsed = [.. programs.Select((code, i) => CSharpSyntaxTree.ParseText(Namespaced(code, i), new CSharpParseOptions(LanguageVersion.Latest)))];
        trees = parsed;
        var compilation = CSharpCompilation.Create($"Sweep{Guid.NewGuid():N}", parsed, References.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        broken = [];
        foreach (var error in compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error))
        {
            var at = parsed.IndexOf(error.Location.SourceTree!);
            if (at < 0)
            {
                throw new InvalidOperationException("The programs don't compile, and no one program is to blame: " + error);
            }

            broken.TryAdd(at, error.GetMessage(CultureInfo.InvariantCulture));
        }

        return compilation.RemoveSyntaxTrees(broken.Keys.Select(k => parsed[k]));
    }

    /// <summary>A program in a namespace of its own, <c>Sweep</c> and its place, as the sweep compiles it.</summary>
    public static string Namespaced(string code, int i) =>
        code.Replace("public static class Model", $"namespace Sweep{i}\n{{\npublic static class Model", StringComparison.Ordinal) + "\n}\n";

    /// <summary>The same, and the codes of the warnings each program kept as it ran (its <c>Warned.Said</c>, C9); each
    /// Build given the arguments named (<paramref name="arguments"/>, by program), the rest its defaults.</summary>
    public static List<object?> Build(IReadOnlyList<string> programs, List<IReadOnlyList<string>>? warned, IReadOnlyList<IReadOnlyDictionary<string, object?>>? arguments = null,
                                      List<string>? strays = null, List<IReadOnlyList<string>>? words = null)
    {
        // So many at a time: one assembly holds only so much text of its programs' own (CS8103), and each carries Swarf's classes as text.
        const int Most = 200;
        if (programs.Count > Most)
        {
            var all = new List<object?>();
            for (var from = 0; from < programs.Count; from += Most)
            {
                all.AddRange(Build([.. programs.Skip(from).Take(Most)], warned, arguments is null ? null : [.. arguments.Skip(from).Take(Most)], strays, words));
            }

            return all;
        }

        var trees = programs.Select((code, i) => Marked(CSharpSyntaxTree.ParseText(Namespaced(code, i), new CSharpParseOptions(LanguageVersion.Latest)))).ToList();
        var compilation = CSharpCompilation.Create($"Sweep{Guid.NewGuid():N}", trees, References.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        // Code that doesn't compile is that program's answer, a fault of its own: taken out, and the rest compiled again.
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

            var progress = false;
            foreach (var error in emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error))
            {
                var tree = error.Location.SourceTree;
                var at = trees.FindIndex(t => ReferenceEquals(t, tree));
                if (at >= 0 && !broken.ContainsKey(at))
                {
                    broken[at] = $"doesn't compile: {error.GetMessage(CultureInfo.InvariantCulture)}";
                    compilation = compilation.RemoveSyntaxTrees(trees[at]);
                    progress = true;
                }
            }

            if (!progress)
            {
                throw new InvalidOperationException("The sweep's programs don't compile, and no one program is to blame: " +
                                                    string.Join("; ", emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(3)));
            }
        }

        stream.Position = 0;
        // Into the default load context, where it stays to the run's end. Not a collectible one, unloaded once nothing it
        // made is held: tried (24 November 2026), the App suite's process then crashed once in the collector's marking
        // (SIGSEGV in mark_through_cards_for_segments) while GroupTheseReviewTests was building programs, which no run
        // before had, and that wasn't settled.
        var assembly = AssemblyLoadContext.Default.LoadFromStream(stream);
        var built = new List<object?>();
        for (var i = 0; i < programs.Count; i++)
        {
            if (broken.TryGetValue(i, out var fault))
            {
                built.Add(new InvalidProgramException(fault));
                warned?.Add([]);
                words?.Add([]);
                continue;
            }

            var model = assembly.GetType($"Sweep{i}.Model")!;
            // Nothing of Swarf's is a bare member of the model's class, where its name could hide one the model names: only
            // Build and the maker's own methods (those declared before Swarf's checks), the rest nested classes.
            if (strays is not null)
            {
                var heading = programs[i].IndexOf(Kerf.Swarf.Core.Export.CSharpExport.HelpersHeading, StringComparison.Ordinal);
                var own = System.Text.RegularExpressions.Regex.Matches(heading < 0 ? programs[i] : programs[i][..heading], @"(?m)^    public static [^\n(]*?\b(\w+)\(")
                    .Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
                strays.AddRange(model.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly)
                    .Where(m => m is not Type && !m.Name.StartsWith("Sweep", StringComparison.Ordinal) && !m.Name.StartsWith('<') && !m.Name.StartsWith('.') && !own.Contains(m.Name))
                    .Select(m => $"program {i}: {m.MemberType} {m.Name}"));
            }

            var build = model.GetMethod("Build", BindingFlags.Public | BindingFlags.Static)!;
            try
            {
                var given = arguments?[i];
                built.Add(build.Invoke(null, BindingFlags.OptionalParamBinding, null,
                    [.. build.GetParameters().Select(p => given is not null && given.TryGetValue(p.Name!, out var v) ? v : Type.Missing)], null));
            }
            catch (TargetInvocationException e)
            {
                built.Add(e.InnerException ?? e);
            }

            // What it kept as it ran, read before the next Build begins afresh.
            var said = assembly.GetType($"Sweep{i}.Model+Warned")?.GetProperty("Said")?.GetValue(null) as System.Collections.IEnumerable;
            warned?.Add([.. (said?.Cast<object>() ?? []).Select(w => (string)w.GetType().GetProperty("Code")!.GetValue(w)!)]);
            // And their words, where asked for: "code: words".
            words?.Add([.. (said?.Cast<object>() ?? []).Select(w => $"{w.GetType().GetProperty("Code")!.GetValue(w)}: {w.GetType().GetProperty("Said")!.GetValue(w)}")]);
        }

        return built;
    }

    /// <summary>The code an exception from exported code carries: Swarf's refusal's own (<c>Refused.Code</c>), or Kerf's
    /// first error's (a <see cref="ModelingException"/>'s, or a failed result's value asked for, whose words Kerf documents
    /// to begin with that code); null where it has none, which never matches the graph's.</summary>
    public static string? CodeOf(Exception e)
    {
        if (e.GetType().GetProperty("Code", BindingFlags.Public | BindingFlags.Instance)?.GetValue(e) is string code)
        {
            return code;
        }

        if (e is ModelingException kerf)
        {
            return kerf.Diagnostics.FirstOrDefault(d => d.IsError)?.Code.Value ?? kerf.Error.Code.Value;
        }

        // Kerf's refusal as Swarf throws it (KerfRefused), whose type is the exported program's own copy.
        if (e.GetType().Name == nameof(KerfRefused) && e.GetType().GetProperty(nameof(KerfRefused.Error))?.GetValue(e) is Kerf.Diagnostic error)
        {
            return error.Code.Value;
        }

        return e is InvalidOperationException && KerfFailure().Match(e.Message) is { Success: true } m ? m.Groups[1].Value : null;
    }

    // Kerf's Result.Value of a failure: "the message gives the first error's code and message" (Kerf 0.9.0's own words).
    [GeneratedRegex(@"^The result is a failure, with no value: ([a-z0-9-]+(?:\.[a-z0-9-]+)+):")]
    private static partial Regex KerfFailure();

    /// <summary>The warnings the exported code throws where Swarf warns, by C9's decided rule for a sketch's model edges:
    /// following that changed a side or turned a part over, and a line edge's ends that can't be told or turned far.</summary>
    public static readonly IReadOnlySet<string> ThrownWarnings = new HashSet<string>(StringComparer.Ordinal)
    {
        "swarf.sketch-side-changed", "swarf.sketch-follow-flipped", "swarf.model-edge-ends-unclear", "swarf.model-edge-turned-far",
    };

    /// <summary>Every warning's code on any node's result.</summary>
    public static IReadOnlySet<string> Warned(IReadOnlyDictionary<NodeId, Value> results) =>
        results.Values.Select(OffValue.Shown).OfType<Value>().SelectMany(v => v.Warnings).Select(w => w.Code).ToHashSet(StringComparer.Ordinal);

    /// <summary>Whether what the code gave is the graph's result: a solid by its volume, solids, faces and box; a sketch by
    /// its area and box; a curve by its length and ends; a selection by how many and how much; a list or a group item by
    /// item; a plane by its origin and axes; a failure by its code. Why not, where it isn't.</summary>
    public static bool Same(Value? expected, object? built, out string why, IReadOnlySet<string>? warned = null) =>
        Same(expected, built, out why, warned, null);

    /// <summary>The same, a failure also by its node: where <paramref name="node"/> names the node that failed in the
    /// graph (or what holds it: a call, a loop, a branch), the code's failure must have passed through it.</summary>
    public static bool Same(Value? expected, object? built, out string why, IReadOnlySet<string>? warned, IReadOnlyCollection<string>? node)
    {
        if (built is InvalidProgramException notBuilt)
        {
            why = notBuilt.Message;
            return false;
        }

        if (expected is ErrorValue error)
        {
            var code = built is Exception e ? CodeOf(e) : null;
            why = built is Exception thrown
                ? $"the graph fails ({error.Code}), the code throws {thrown.GetType().Name} ({code ?? "no code"}): {Short(thrown.Message)}"
                : $"the graph fails ({error.Code}), the code gives {Describe(built)}";
            if (code != error.Code)
            {
                return false;
            }

            // By its node too: a failure thrown through a statement of the model, one of those that may hold the graph's.
            var through = built is Exception t ? Through(t) : [];
            // A node's own helper locals (a sketch's sketch1Solved, sketch1Was) are the node's.
            // With no statement on the failure's path, the node can't be told: that is a fault, not a pass.
            if (node is not null && built is Exception && through.Count == 0)
            {
                why = $"the graph fails ({error.Code}) at {string.Join(" or ", node)}, and the code's failure passed through no marked statement";
                return false;
            }

            if (node is not null && !through.Any(t => node.Any(n => t == n || t.StartsWith(n, StringComparison.Ordinal) && t.Length > n.Length && char.IsUpper(t[n.Length]))))
            {
                why = $"the graph fails ({error.Code}) at {string.Join(" or ", node)}, the code throws it at {string.Join(", then ", through)}";
                return false;
            }

            return true;
        }

        if (expected is null)
        {
            why = $"the graph gives nothing, the code {Describe(built)}";
            return built is null;
        }

        // Where Swarf warns and C9 has the code throw that warning (following a sketch's model edges), by its code.
        if (built is Exception thrownWarning && CodeOf(thrownWarning) is { } warning && ThrownWarnings.Contains(warning) && warned?.Contains(warning) == true)
        {
            why = "";
            return true;
        }

        if (built is Exception ex)
        {
            why = $"the graph gives {Short(expected.Summary)}, the code throws {ex.GetType().Name} ({CodeOf(ex) ?? "no code"}): {Short(ex.Message)}";
            return false;
        }

        var a = Measure(expected);
        var b = Measure(built);
        why = $"the graph gives {string.Join(' ', a)}; the code {string.Join(' ', b)}";
        return a.Count == b.Count && a.Zip(b).All(p => p.First is double x && p.Second is double y ? Close(x, y) : Equals(p.First, p.Second));
    }

    private static string Short(string text) => text.Length > 200 ? text[..200] + "…" : text;

    private static string Describe(object? built) => built switch
    {
        null => "nothing",
        Exception e => $"{e.GetType().Name}: {Short(e.Message)}",
        _ => string.Join(' ', Measure(built)),
    };

    private static bool Close(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)));

    // A value of the graph's as the list of what the sweep compares.
    private static List<object> Measure(Value value) => value switch
    {
        PartValue p => Solid(p.Part),
        // A mesh has no solid volume: its triangles' area and its box, as the code's face of triangles has them.
        MeshValue m => Meshed(m.Shape),
        SketchValue k => Flat(k.Sketch),
        SurfaceValue f => Sheet(f.Shown),
        // Every shape in it, by its whole name, so one inside another is compared where it comes to stand; and how many parts it has itself.
        AssemblyValue a => ["assembly", a.Parts.Count, .. a.Every.Select(l => l.Part).SelectMany(p => (IEnumerable<object>)[p.Name, p.Colour, .. p.Placed.Placed is MeshValue m ? Meshed(m.Shape) : Solid((Part)p.Placed.Shown)])],
        NumberValue n => ["number", n.Number],
        BooleanValue b => ["yes or no", b.Boolean],
        TextValue t => ["text", t.Text],
        BillValue bill => ["text", bill.Csv(NumberUnit.Millimetre)],
        ChoiceValue c => ["text", c.Choice],
        VectorValue v => ["vector", v.X, v.Y, v.Z],
        PlaneValue p => Framed(p.Plane),
        AxisValue x => ["axis", .. Point(x.Axis.Origin), .. Direction(x.Axis.Direction)],
        CurveValue c => Curved(c.Segments),
        EdgesValue e => ["edges", e.Edges.Count, e.Edges.Sum(x => x.Length)],
        FacesValue f => ["faces", f.Faces.Count, f.Faces.Sum(x => x.Area)],
        // An item or a member off with nothing to hand on is left out, as the code leaves it out.
        ListValue l => Listed([.. l.Items.Select(OffValue.Shown).OfType<Value>()]),
        GroupValue g => ["group", .. g.Named.Select(kv => (kv.Key, Value: OffValue.Shown(kv.Value))).Where(kv => kv.Value is not null)
            .OrderBy(kv => kv.Key, StringComparer.Ordinal).SelectMany(kv => (IEnumerable<object>)[kv.Key, .. Measure(kv.Value!)])],
        _ => ["a value of kind", value.Kind.ToString()],
    };

    // A surface by its area, faces, edges and box, and the way its first face faces, which is the side a Thicken grows.
    private static List<object> Sheet(Kerf.Modeling.Assembly f)
    {
        var (box, face) = (f.Bounds().Value, f.Faces()[0]);
        var way = face.NormalAt(0.5, 0.5);
        return ["surface", f.Area, f.Faces().Count, f.Edges().Count, .. Point(box.Minimum), .. Point(box.Maximum), way.X, way.Y, way.Z];
    }

    private static List<object> Listed(List<Value> items) => ["list", items.Count, .. items.SelectMany(Measure)];

    // What the exported code gave, measured as the graph's value of the same kind is.
    private static List<object> Measure(object? built) => built switch
    {
        null => ["nothing"],
        Part p => Solid(p),
        Face mesh => Meshed(mesh),
        // The code's mesh (SwarfMesh, written into it): its face of triangles.
        _ when built.GetType().Name == "SwarfMesh" => Meshed((Face)built.GetType().GetProperty("Face")!.GetValue(built)!),
        Sketch k => Flat(k),
        // Kerf's assembly is an assembly's parts, a surface, or a mesh among an assembly's parts (a face with nothing else).
        Kerf.Modeling.Assembly a when a.Children.Count > 0 || a.Faces().Count == 0 => ["assembly", a.Children.Count, .. Leaves(a, "").SelectMany(l => (IEnumerable<object>)
            [l.Name, l.Shape.Color is { } k ? $"#{(int)Math.Round(k.R * 255):x2}{(int)Math.Round(k.G * 255):x2}{(int)Math.Round(k.B * 255):x2}" : "none", .. l.Shape is Part p ? Solid(p) : Meshed(l.Shape.Faces()[0])])],
        Kerf.Modeling.Assembly f => Sheet(f),
        double d => ["number", d],
        bool b => ["yes or no", b],
        string s => ["text", s],
        Vector3D v => ["vector", v.X, v.Y, v.Z],
        Frame3D p => Framed(p),
        Axis3D x => ["axis", .. Point(x.Origin), .. Direction(x.Direction)],
        IEnumerable<Curve> c => Curved(c),
        ShapeList<Edge> e => ["edges", e.Count, e.Sum(x => x.Length)],
        ShapeList<Face> f => ["faces", f.Count, f.Sum(x => x.Area)],
        ITuple { Length: 2 } t when t[1] is ShapeList<Edge> or ShapeList<Face> => Measure(t[1]!),
        IImmutableDictionary<string, object> g => ["group", .. g.OrderBy(kv => kv.Key, StringComparer.Ordinal).SelectMany(kv => (IEnumerable<object>)[kv.Key, .. Measure(kv.Value)])],
        IList l => ["list", l.Count, .. l.Cast<object?>().SelectMany(Measure)],
        _ => ["a C# value of type", built.GetType().Name],
    };

    // A solid by its volume, solids, faces and box; each solid's volume and the middle of its box, and each face's area and
    // the middle of its box, both sorted. A part moved within its box, or mirrored in it, moves the box of some face (a hole's,
    // a step's), and a symmetric part mirrored onto itself is the same part; so these tell apart parts that differ in place.
    private static List<object> Solid(Part part)
    {
        var box = part.Shape.Bounds().Value;
        var solids = part.Solids().Select(s => (s.Volume, Centre: Middle(s.AsShape().Bounds().Value))).OrderBy(s => Round(s.Volume)).ThenBy(s => Key(s.Centre)).ToList();
        return ["solid", part.Volume, part.Solids().Count, part.Faces().Count, .. Box(box),
            .. solids.SelectMany(s => (IEnumerable<object>)[s.Volume, .. Point(s.Centre)]), .. Faces(part.Faces())];
    }

    // What is in Kerf's assembly, each where it is: a child is placed in what holds it.
    private static IEnumerable<(string Name, ModelShape Shape)> Leaves(Kerf.Modeling.Assembly assembly, string way) => assembly.Children.Cast<ModelShape>().SelectMany(c =>
        c is Kerf.Modeling.Assembly inner && (inner.Children.Count > 0 || inner.Faces().Count == 0) ? Leaves(inner, $"{way}{c.Label}.").Select(l => (l.Name, assembly.Placement * l.Shape)) : [($"{way}{c.Label}", assembly.Placement * c)]);

    private static List<object> Meshed(Face mesh) => ["mesh", mesh.Area, .. Box(mesh.AsShape().Bounds().Value)];

    private static List<object> Flat(Sketch sketch) =>
        ["sketch", sketch.Area, sketch.Faces().Count, .. Box(sketch.Shape.Bounds().Value), .. Faces(sketch.Faces())];

    // Each face's area and centre of area, in an order that doesn't hang on how the faces were made.
    private static IEnumerable<object> Faces(IEnumerable<Face> faces) =>
        faces.Select(f => (f.Area, Centre: Middle(f.AsShape().Bounds().Value))).OrderBy(f => Round(f.Area)).ThenBy(f => Key(f.Centre))
            .SelectMany(f => (IEnumerable<object>)["face", f.Area, .. Point(f.Centre)]);

    private static double Round(double x) => Math.Round(x, 4);

    private static Point3D Middle(BoundingBox box) => box.IsEmpty ? new Point3D(0, 0, 0) : new Point3D((box.Minimum.X + box.Maximum.X) / 2, (box.Minimum.Y + box.Maximum.Y) / 2, (box.Minimum.Z + box.Maximum.Z) / 2);

    private static string Key(Point3D p) => FormattableString.Invariant($"{Round(p.X):F4} {Round(p.Y):F4} {Round(p.Z):F4}");

    // An empty shape (a sketch of nothing drawn, a solid that is empty) has no box, and is said so.
    private static object[] Box(BoundingBox box) => box.IsEmpty ? ["no box"] : [.. Point(box.Minimum), .. Point(box.Maximum)];

    private static List<object> Framed(Frame3D plane) => ["plane", .. Point(plane.Origin), .. Direction(plane.ZDirection), .. Direction(plane.XDirection)];

    private static List<object> Curved(IEnumerable<Curve> segments)
    {
        var all = segments.ToList();
        return all.Count == 0
            ? ["curve", 0]
            : ["curve", all.Count, all.Sum(c => c.Edges().Sum(e => e.Length)), .. Point(all[0].PositionAt(0)), .. Point(all[^1].PositionAt(1))];
    }

    private static object[] Point(Point3D p) => [p.X, p.Y, p.Z];

    private static object[] Direction(Direction3D d) => [d.X, d.Y, d.Z];
}
