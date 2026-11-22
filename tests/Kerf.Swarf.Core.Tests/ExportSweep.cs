using System.Collections;
using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using Kerf.Geometry;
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

    /// <summary>The graph's result as the export's Build gives it: its last node not off with nothing, as what it hands
    /// on; a node not run is its cause's failure, which is what the code throws.</summary>
    public static Value? Expected(Graph graph, IReadOnlyDictionary<NodeId, Value> results)
    {
        if (graph.Nodes.LastOrDefault(n => results[n.Id] is not OffValue { Passed: null }) is not { } last)
        {
            return null;
        }

        var value = OffValue.Shown(results[last.Id]);
        return value is ErrorValue { IsNotRun: true, Cause: { } cause } && results.TryGetValue(cause, out var root) && OffValue.Shown(root) is ErrorValue failed
            ? failed
            : value;
    }

    /// <summary>What each program's Build gives: its value, or what it threw; one that doesn't compile is an
    /// <see cref="InvalidProgramException"/> saying why.</summary>
    public static List<object?> Build(IReadOnlyList<string> programs) => Build(programs, null);

    /// <summary>The same, and the codes of the warnings each program kept as it ran (its <c>Warnings.Said</c>, C9).</summary>
    public static List<object?> Build(IReadOnlyList<string> programs, List<IReadOnlyList<string>>? warned)
    {
        var trees = programs.Select((code, i) => CSharpSyntaxTree.ParseText(
            code.Replace("public static class Model", $"namespace Sweep{i}\n{{\npublic static class Model", StringComparison.Ordinal) + "\n}\n",
            new CSharpParseOptions(LanguageVersion.Latest))).ToList();
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(p => MetadataReference.CreateFromFile(p));
        var compilation = CSharpCompilation.Create($"Sweep{Guid.NewGuid():N}", trees, references,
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
                                                    string.Join("; ", emitted.Diagnostics.Take(3)));
            }
        }

        stream.Position = 0;
        var assembly = AssemblyLoadContext.Default.LoadFromStream(stream);
        var built = new List<object?>();
        for (var i = 0; i < programs.Count; i++)
        {
            if (broken.TryGetValue(i, out var fault))
            {
                built.Add(new InvalidProgramException(fault));
                warned?.Add([]);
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

            // What it kept as it ran, read before the next Build begins afresh.
            var said = assembly.GetType($"Sweep{i}.Model+Warnings")?.GetProperty("Said")?.GetValue(null) as System.Collections.IEnumerable;
            warned?.Add([.. (said?.Cast<object>() ?? []).Select(w => (string)w.GetType().GetProperty("Code")!.GetValue(w)!)]);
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
    public static bool Same(Value? expected, object? built, out string why, IReadOnlySet<string>? warned = null)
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
            return code == error.Code;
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
        SketchValue k => Flat(k.Sketch),
        NumberValue n => ["number", n.Number],
        BooleanValue b => ["yes or no", b.Boolean],
        TextValue t => ["text", t.Text],
        ChoiceValue c => ["text", c.Choice],
        VectorValue v => ["vector", v.X, v.Y, v.Z],
        PlaneValue p => Framed(p.Plane),
        AxisValue x => ["axis", .. Point(x.Axis.Position), .. Direction(x.Axis.Direction)],
        CurveValue c => Curved(c.Segments),
        EdgesValue e => ["edges", e.Edges.Count, e.Edges.Sum(x => x.Length)],
        FacesValue f => ["faces", f.Faces.Count, f.Faces.Sum(x => x.Area)],
        // An item or a member off with nothing to hand on is left out, as the code leaves it out.
        ListValue l => Listed([.. l.Items.Select(OffValue.Shown).OfType<Value>()]),
        GroupValue g => ["group", .. g.Named.Select(kv => (kv.Key, Value: OffValue.Shown(kv.Value))).Where(kv => kv.Value is not null)
            .OrderBy(kv => kv.Key, StringComparer.Ordinal).SelectMany(kv => (IEnumerable<object>)[kv.Key, .. Measure(kv.Value!)])],
        _ => ["a value of kind", value.Kind.ToString()],
    };

    private static List<object> Listed(List<Value> items) => ["list", items.Count, .. items.SelectMany(Measure)];

    // What the exported code gave, measured as the graph's value of the same kind is.
    private static List<object> Measure(object? built) => built switch
    {
        null => ["nothing"],
        Part p => Solid(p),
        Sketch k => Flat(k),
        double d => ["number", d],
        bool b => ["yes or no", b],
        string s => ["text", s],
        Vector3D v => ["vector", v.X, v.Y, v.Z],
        Plane p => Framed(p),
        Axis x => ["axis", .. Point(x.Position), .. Direction(x.Direction)],
        IEnumerable<Curve> c => Curved(c),
        ShapeList<Edge> e => ["edges", e.Count, e.Sum(x => x.Length)],
        ShapeList<Face> f => ["faces", f.Count, f.Sum(x => x.Area)],
        ITuple { Length: 2 } t when t[1] is ShapeList<Edge> or ShapeList<Face> => Measure(t[1]!),
        IImmutableDictionary<string, object> g => ["group", .. g.OrderBy(kv => kv.Key, StringComparer.Ordinal).SelectMany(kv => (IEnumerable<object>)[kv.Key, .. Measure(kv.Value)])],
        IList l => ["list", l.Count, .. l.Cast<object?>().SelectMany(Measure)],
        _ => ["a C# value of type", built.GetType().Name],
    };

    private static List<object> Solid(Part part)
    {
        var box = part.Shape.Bounds();
        return ["solid", part.Volume, part.Solids().Count, part.Faces().Count, .. Box(box)];
    }

    private static List<object> Flat(Sketch sketch) =>
        ["sketch", sketch.Area, sketch.Faces().Count, .. Box(sketch.Shape.Bounds())];

    // An empty shape (a sketch of nothing drawn, a solid that is empty) has no box, and is said so.
    private static object[] Box(BoundingBox box) => box.IsEmpty ? ["no box"] : [.. Point(box.Min), .. Point(box.Max)];

    private static List<object> Framed(Plane plane) => ["plane", .. Point(plane.Origin), .. Direction(plane.ZDir), .. Direction(plane.XDir)];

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
